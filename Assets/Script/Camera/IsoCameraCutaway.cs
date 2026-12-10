using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Cutaway untuk kamera isometrik (ramah Android).
/// Objek yang menutupi pemain dari arah kamera disembunyikan sementara dengan ShadowsOnly:
/// mesh hilang, bayangannya tetap ada. Pohon/props kecil hilang utuh; rumah dan kios hanya
/// "dilubangi" di sekitar garis pandang, jadi dinding dan pintu di depan pemain tetap terlihat. Tidak ada material
/// transparan, tidak ada alokasi memori per frame, dan pengecekan dijalankan tiap
/// <see cref="checkInterval"/> detik, bukan tiap frame.
///
/// Pohon terrain tidak bisa disembunyikan satu per satu, jadi saat Play pohon terrain
/// diganti salinan GameObject (sekali saja, di Start). Collider asli di TerrainCollider tetap
/// dipakai; data terrain tidak diubah.
///
/// Pasang pada PlayerFollowCamera (atau GameObject mana saja di scene).
/// Near clip kamera diatur di CinemachineCamera (nilai negatif = tanah tidak terpotong).
/// </summary>
[DisallowMultipleComponent]
public class IsoCameraCutaway : MonoBehaviour
{
    [Header("Target")]
    [Tooltip("Titik dada pemain (PlayerCameraRoot). Kosong = cari otomatis.")]
    [SerializeField] private Transform target;
    [Tooltip("Root pemain (kaki). Kosong = parent dari target / CharacterController.")]
    [SerializeField] private Transform playerRoot;
    [Tooltip("Kamera output (yang punya CinemachineBrain). Kosong = Camera.main.")]
    [SerializeField] private Camera viewCamera;

    [Header("Deteksi")]
    [Tooltip("Interval pengecekan (detik). 0.1 = 10x per detik, cukup halus dan murah.")]
    [SerializeField, Range(0.02f, 0.5f)] private float checkInterval = 0.1f;
    [Tooltip("Radius sphere cast di sekitar tubuh pemain.")]
    [SerializeField] private float castRadius = 0.45f;
    [Tooltip("Jarak maksimum pengecekan dari pemain ke arah kamera.")]
    [SerializeField] private float maxCheckDistance = 50f;
    [Tooltip("Layer yang bisa menjadi penghalang. Layer pemain otomatis dikecualikan.")]
    [SerializeField] private LayerMask occluderLayers = ~0;
    [Tooltip("Nama layer yang tidak pernah disembunyikan.")]
    [SerializeField] private string[] ignoredLayerNames = { "Enemy", "UI", "Water", "Ignore Raycast", "TransparentFX" };

    [Header("Penyembunyian")]
    [Tooltip("Mesh yang puncaknya di bawah (kaki + nilai ini) tetap tampil, misal lantai/pavement rumah.")]
    [SerializeField] private float keepBelowHeight = 1.0f;
    [Tooltip("Radius 'lubang' di bangunan besar di sekitar garis pandang ke pemain.")]
    [SerializeField] private float cutRadius = 1.2f;
    [Tooltip("Lama objek tetap tersembunyi setelah tidak lagi menghalangi (mencegah kedip).")]
    [SerializeField] private float unhideDelay = 0.35f;
    [Tooltip("Parent yang lebarnya melebihi ini dianggap folder pengelompok, bukan satu objek.")]
    [SerializeField] private float maxUnitSize = 22f;
    [Tooltip("Objek yang lebih lebar dari ini tidak pernah disembunyikan (tebing, terrain mesh, dll).")]
    [SerializeField] private float maxHideSize = 40f;

    [Header("Skala")]
    [Tooltip("Kalikan semua jarak di atas dengan skala pemain (pemain di scene ini diskalakan ~5x). " +
             "Isi nilai di atas dalam ukuran manusia normal (skala 1).")]
    [SerializeField] private bool scaleWithPlayer = true;

    [Header("Pohon Terrain")]
    [Tooltip("Ganti pohon terrain dengan GameObject saat Play agar bisa disembunyikan per pohon.")]
    [SerializeField] private bool convertTerrainTrees = true;
    [SerializeField] private float treeCellSize = 10f;

    private sealed class Unit
    {
        public Renderer[] renderers;
        public bool[] changed;
        public bool hidden;
        public float lastSeen;
    }

    private struct TreeEntry
    {
        public Vector2 xz;
        public float topY;
        public float radius;
        public Unit unit;
    }

    private readonly RaycastHit[] hits = new RaycastHit[24];
    private readonly Dictionary<Collider, Unit> colliderUnits = new Dictionary<Collider, Unit>(128);
    private readonly Dictionary<Transform, Unit> rootUnits = new Dictionary<Transform, Unit>(128);
    private readonly Dictionary<Transform, bool> containerCache = new Dictionary<Transform, bool>(64);
    private readonly List<Unit> hiddenUnits = new List<Unit>(32);
    private readonly List<Renderer> rendererBuffer = new List<Renderer>(64);

    private readonly List<TreeEntry> trees = new List<TreeEntry>(512);
    private readonly Dictionary<long, List<int>> treeGrid = new Dictionary<long, List<int>>(256);
    private int[] treeStamp;
    private int stamp;
    private float maxTreeTop = float.NegativeInfinity;

    private readonly List<Terrain> convertedTerrains = new List<Terrain>(2);
    private readonly List<float> originalTreeDistances = new List<float>(2);
    private readonly List<GameObject> treeParents = new List<GameObject>(2);

    private int castMask;
    private float nextCheck;

    // Nilai efektif setelah dikali skala pemain.
    private float radius, cut, checkDistance, keepBelow, unitSize, hideSize;

    private void Start()
    {
        ResolveReferences();
        BuildMask();
        float s = scaleWithPlayer && playerRoot != null ? Mathf.Max(0.01f, playerRoot.lossyScale.y) : 1f;
        radius = castRadius * s;
        cut = cutRadius * s;
        checkDistance = maxCheckDistance * s;
        keepBelow = keepBelowHeight * s;
        unitSize = maxUnitSize * s;
        hideSize = maxHideSize * s;
        if (convertTerrainTrees) ConvertTerrainTrees();
    }

    private void OnDisable()
    {
        for (int i = hiddenUnits.Count - 1; i >= 0; i--) Show(hiddenUnits[i]);
        hiddenUnits.Clear();
    }

    private void OnDestroy()
    {
        for (int i = 0; i < convertedTerrains.Count; i++)
            if (convertedTerrains[i] != null) convertedTerrains[i].treeDistance = originalTreeDistances[i];
        for (int i = 0; i < treeParents.Count; i++)
            if (treeParents[i] != null) Destroy(treeParents[i]);
    }

    private void LateUpdate()
    {
        if (Time.time < nextCheck) return;
        nextCheck = Time.time + checkInterval;

        if (target == null || playerRoot == null || viewCamera == null)
        {
            ResolveReferences();
            if (target == null || playerRoot == null || viewCamera == null) return;
        }

        float now = Time.time;
        Vector3 toCamera = -viewCamera.transform.forward;
        Vector3 chest = target.position;
        Vector3 lowPoint = playerRoot.position + Vector3.up * (radius * 1.3f);

        CastFrom(chest, toCamera, now);
        CastFrom(lowPoint, toCamera, now);
        if (trees.Count > 0) CheckTrees(chest, lowPoint.y, toCamera, now);

        var sightHigh = new Ray(chest, toCamera);
        var sightLow = new Ray(lowPoint, toCamera);
        float keepTop = playerRoot.position.y + keepBelow;
        for (int i = hiddenUnits.Count - 1; i >= 0; i--)
        {
            Unit u = hiddenUnits[i];
            if (now - u.lastSeen > unhideDelay)
            {
                Show(u);
                hiddenUnits.RemoveAt(i);
            }
            else UpdateUnit(u, sightHigh, sightLow, keepTop);
        }
    }

    // ---------------------------------------------------------------- deteksi

    private void CastFrom(Vector3 origin, Vector3 dir, float now)
    {
        int n = Physics.SphereCastNonAlloc(origin, radius, dir, hits, checkDistance, castMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || col is TerrainCollider) continue;
            Unit u = GetUnit(col);
            if (u != null) Mark(u, now);
        }
    }

    private void CheckTrees(Vector3 chest, float lowY, Vector3 toCamera, float now)
    {
        Vector2 dir = new Vector2(toCamera.x, toCamera.z);
        float horiz = dir.magnitude;
        if (horiz < 0.001f) return;
        dir /= horiz;
        float slope = toCamera.y / horiz; // naik per meter horizontal
        if (slope <= 0.001f) return;

        float maxH = Mathf.Min(checkDistance, (maxTreeTop - lowY) / slope);
        if (maxH <= 0f) return;

        stamp++;
        Vector2 origin = new Vector2(chest.x, chest.z);
        Vector2 side = new Vector2(-dir.y, dir.x) * treeCellSize;
        float step = treeCellSize * 0.5f;

        for (float h = 0f; h <= maxH + step; h += step)
        {
            Vector2 p = origin + dir * h;
            VisitCell(p - side, origin, dir, lowY, slope, now);
            VisitCell(p, origin, dir, lowY, slope, now);
            VisitCell(p + side, origin, dir, lowY, slope, now);
        }
    }

    private void VisitCell(Vector2 p, Vector2 origin, Vector2 dir, float lowY, float slope, float now)
    {
        if (!treeGrid.TryGetValue(CellKey(p), out List<int> list)) return;
        for (int k = 0; k < list.Count; k++)
        {
            int idx = list[k];
            if (treeStamp[idx] == stamp) continue;
            treeStamp[idx] = stamp;

            TreeEntry t = trees[idx];
            Vector2 rel = t.xz - origin;
            float along = rel.x * dir.x + rel.y * dir.y;
            if (along < -t.radius) continue;
            float lateral = Mathf.Abs(rel.x * dir.y - rel.y * dir.x);
            if (lateral > t.radius + radius) continue;
            // Garis pandang terendah (kaki) di posisi pohon: kalau puncak pohon di atasnya, pohon menutupi pemain.
            float sightY = lowY + slope * Mathf.Max(0f, along - t.radius);
            if (t.topY > sightY) Mark(t.unit, now);
        }
    }

    private void Mark(Unit u, float now)
    {
        u.lastSeen = now;
        if (u.hidden) return;
        u.hidden = true;
        hiddenUnits.Add(u);
    }

    // ---------------------------------------------------------------- hide / show

    // Satu renderer bisa termasuk lebih dari satu unit: hitung berapa unit yang sedang
    // menyembunyikannya, dan simpan mode aslinya hanya saat pertama kali disembunyikan.
    private struct HideState
    {
        public int count;
        public ShadowCastingMode original;
    }

    private readonly Dictionary<Renderer, HideState> hideStates = new Dictionary<Renderer, HideState>(256);

    /// <summary>
    /// Objek kecil (pohon, tong, lampu) disembunyikan utuh. Objek besar (rumah, kios) hanya
    /// dilubangi: yang disembunyikan hanya potongan yang benar-benar memotong garis pandang
    /// kamera->pemain (atap, dinding depan). Dinding di belakang pemain, termasuk pintu yang
    /// sedang dituju, tetap terlihat.
    /// </summary>
    private void UpdateUnit(Unit u, Ray sightHigh, Ray sightLow, float keepTop)
    {
        bool whole = u.renderers.Length <= 4;
        for (int i = 0; i < u.renderers.Length; i++)
        {
            Renderer r = u.renderers[i];
            if (r == null) continue;
            Bounds b = r.bounds;
            bool want = b.max.y >= keepTop && (whole || Blocks(b, sightHigh, sightLow));
            if (want == u.changed[i]) continue;
            if (want) HideRenderer(r); else ShowRenderer(r);
            u.changed[i] = want;
        }
    }

    private bool Blocks(Bounds b, Ray high, Ray low)
    {
        b.Expand(cut * 2f);
        return Hits(b, high) || Hits(b, low);
    }

    private bool Hits(Bounds b, Ray ray)
    {
        // Pemain berdiri di dalam kotak: hanya menghalangi jika kotaknya ada di sisi kamera.
        if (b.Contains(ray.origin)) return Vector3.Dot(b.center - ray.origin, ray.direction) > 0f;
        return b.IntersectRay(ray, out float d) && d <= checkDistance;
    }

    private void HideRenderer(Renderer r)
    {
        if (hideStates.TryGetValue(r, out HideState st) && st.count > 0)
        {
            st.count++;
            hideStates[r] = st;
            return;
        }
        st.count = 1;
        st.original = r.shadowCastingMode;
        hideStates[r] = st;
        if (st.original == ShadowCastingMode.Off) r.forceRenderingOff = true;
        else r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
    }

    private void ShowRenderer(Renderer r)
    {
        if (!hideStates.TryGetValue(r, out HideState st) || st.count <= 0) return;
        st.count--;
        hideStates[r] = st;
        if (st.count > 0) return;
        if (st.original == ShadowCastingMode.Off) r.forceRenderingOff = false;
        else r.shadowCastingMode = st.original;
    }

    private void Show(Unit u)
    {
        for (int i = 0; i < u.renderers.Length; i++)
        {
            if (!u.changed[i]) continue;
            u.changed[i] = false;
            if (u.renderers[i] != null) ShowRenderer(u.renderers[i]);
        }
        u.hidden = false;
    }

    // ---------------------------------------------------------------- unit lookup (hanya sekali per collider)

    private Unit GetUnit(Collider col)
    {
        if (colliderUnits.TryGetValue(col, out Unit cached)) return cached;
        Unit u = null;
        if (!col.transform.IsChildOf(playerRoot))
        {
            Transform root = FindUnitRoot(col.transform);
            if (!rootUnits.TryGetValue(root, out u))
            {
                u = CreateUnit(root);
                rootUnits[root] = u;
            }
        }
        colliderUnits[col] = u; // null = jangan pernah disembunyikan
        return u;
    }

    private Transform FindUnitRoot(Transform t)
    {
        Transform cur = t;
        while (cur.parent != null && !IsContainer(cur.parent)) cur = cur.parent;
        return cur;
    }

    /// <summary>
    /// Parent dianggap "folder pengelompok" (misal Village/Market) jika terlalu lebar, atau jika
    /// anak-anaknya berdiri terpisah (kios-kios pasar). Potongan yang saling menempel
    /// (potongan atap, FirstFloor + Roof) tetap dianggap satu objek. Dihitung sekali per parent.
    /// </summary>
    private bool IsContainer(Transform p)
    {
        if (containerCache.TryGetValue(p, out bool c)) return c;
        if (!TryGetBounds(p, out Bounds b)) c = false; // folder tanpa mesh (misal "Colliders"): naik terus
        else
        {
            c = Mathf.Max(b.size.x, b.size.z) > unitSize;
            // Grup kecil (sepasang daun jendela, dll) tidak dianggap folder.
            if (!c && p.childCount >= 2 && Mathf.Max(b.size.x, b.size.z) > radius * 6f)
            {
                childBounds.Clear();
                for (int i = 0; i < p.childCount; i++)
                    if (TryGetBounds(p.GetChild(i), out Bounds cb)) childBounds.Add(cb);

                if (childBounds.Count >= 2)
                {
                    int touching = 0;
                    for (int i = 0; i < childBounds.Count; i++)
                    {
                        Bounds a = childBounds[i];
                        a.Expand(radius * 0.5f);
                        for (int j = 0; j < childBounds.Count; j++)
                            if (i != j && a.Intersects(childBounds[j])) { touching++; break; }
                    }
                    c = touching < childBounds.Count * 0.5f;
                }
            }
        }
        containerCache[p] = c;
        return c;
    }

    private readonly List<Bounds> childBounds = new List<Bounds>(32);

    private Unit CreateUnit(Transform root)
    {
        if (!TryGetBounds(root, out Bounds b) || Mathf.Max(b.size.x, b.size.z) > hideSize) return null;
        root.GetComponentsInChildren(true, rendererBuffer);
        return MakeUnit(rendererBuffer);
    }

    private static Unit MakeUnit(List<Renderer> rs)
    {
        if (rs.Count == 0) return null;
        return new Unit
        {
            renderers = rs.ToArray(),
            changed = new bool[rs.Count],
        };
    }

    private bool TryGetBounds(Transform root, out Bounds bounds)
    {
        root.GetComponentsInChildren(false, rendererBuffer);
        bounds = default;
        bool any = false;
        for (int i = 0; i < rendererBuffer.Count; i++)
        {
            Renderer r = rendererBuffer[i];
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            if (!any) { bounds = r.bounds; any = true; }
            else bounds.Encapsulate(r.bounds);
        }
        return any;
    }

    // ---------------------------------------------------------------- setup

    private void ResolveReferences()
    {
        if (target == null)
        {
            GameObject go = GameObject.Find("PlayerCameraRoot");
            if (go == null) { try { go = GameObject.FindGameObjectWithTag("CinemachineTarget"); } catch { } }
            if (go != null) target = go.transform;
        }
        if (playerRoot == null)
        {
            CharacterController cc = target != null ? target.GetComponentInParent<CharacterController>() : null;
            if (cc == null) cc = FindFirstObjectByType<CharacterController>();
            if (cc != null) playerRoot = cc.transform;
            else if (target != null) playerRoot = target.parent != null ? target.parent : target;
        }
        if (viewCamera == null) viewCamera = Camera.main;
    }

    private void BuildMask()
    {
        castMask = occluderLayers.value;
        if (playerRoot != null) castMask &= ~(1 << playerRoot.gameObject.layer);
        for (int i = 0; i < ignoredLayerNames.Length; i++)
        {
            int l = LayerMask.NameToLayer(ignoredLayerNames[i]);
            if (l >= 0) castMask &= ~(1 << l);
        }
    }

    private void ConvertTerrainTrees()
    {
        Terrain[] terrains = Terrain.activeTerrains;
        for (int ti = 0; ti < terrains.Length; ti++)
        {
            Terrain terrain = terrains[ti];
            TerrainData td = terrain.terrainData;
            if (td == null || td.treeInstanceCount == 0 || terrain.treeDistance <= 0f) continue;

            TreePrototype[] protos = td.treePrototypes;
            TreeInstance[] instances = td.treeInstances;
            Vector3 size = td.size;
            Vector3 origin = terrain.transform.position;

            var parent = new GameObject("__CutawayTrees_" + terrain.name);
            parent.transform.SetParent(terrain.transform.parent, false);
            treeParents.Add(parent);

            for (int i = 0; i < instances.Length; i++)
            {
                TreeInstance inst = instances[i];
                if (inst.prototypeIndex < 0 || inst.prototypeIndex >= protos.Length) continue;
                GameObject prefab = protos[inst.prototypeIndex].prefab;
                if (prefab == null) continue;

                Vector3 pos = origin + Vector3.Scale(inst.position, size);
                Quaternion rot = Quaternion.Euler(0f, inst.rotation * Mathf.Rad2Deg, 0f);
                GameObject tree = Instantiate(prefab, pos, rot, parent.transform);
                Vector3 s = prefab.transform.localScale;
                tree.transform.localScale = new Vector3(s.x * inst.widthScale, s.y * inst.heightScale, s.z * inst.widthScale);
                tree.isStatic = false;

                // Fisika pohon tetap ditangani TerrainCollider; salinan tidak perlu collider.
                Collider[] cols = tree.GetComponentsInChildren<Collider>(true);
                for (int c = 0; c < cols.Length; c++) Destroy(cols[c]);

                RegisterTree(tree.transform);
            }

            convertedTerrains.Add(terrain);
            originalTreeDistances.Add(terrain.treeDistance);
            terrain.treeDistance = 0f; // hanya runtime, kembali normal saat keluar Play
        }
        treeStamp = new int[trees.Count];
    }

    private void RegisterTree(Transform tree)
    {
        if (!TryGetBounds(tree, out Bounds b)) return;
        tree.GetComponentsInChildren(true, rendererBuffer);
        Unit u = MakeUnit(rendererBuffer);
        if (u == null) return;

        // Radius kanopi sedikit diperkecil supaya pohon di samping pemain tidak ikut hilang.
        float radius = Mathf.Max(b.extents.x, b.extents.z) * 0.8f;
        var entry = new TreeEntry
        {
            xz = new Vector2(b.center.x, b.center.z),
            topY = b.max.y,
            radius = radius,
            unit = u,
        };
        int idx = trees.Count;
        trees.Add(entry);
        if (entry.topY > maxTreeTop) maxTreeTop = entry.topY;

        // Daftarkan ke semua sel yang tersentuh kanopi.
        Vector2 min = entry.xz - Vector2.one * radius;
        Vector2 max = entry.xz + Vector2.one * radius;
        for (float x = Mathf.Floor(min.x / treeCellSize) * treeCellSize; x <= max.x; x += treeCellSize)
        for (float z = Mathf.Floor(min.y / treeCellSize) * treeCellSize; z <= max.y; z += treeCellSize)
        {
            long key = CellKey(new Vector2(x + 0.01f, z + 0.01f));
            if (!treeGrid.TryGetValue(key, out List<int> list))
            {
                list = new List<int>(8);
                treeGrid[key] = list;
            }
            list.Add(idx);
        }
    }

    private long CellKey(Vector2 p)
    {
        long cx = Mathf.FloorToInt(p.x / treeCellSize);
        long cz = Mathf.FloorToInt(p.y / treeCellSize);
        return (cx << 32) ^ (cz & 0xffffffffL);
    }
}
