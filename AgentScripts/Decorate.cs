using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Builder: dekorasi terrain LV 1 memakai aset Valley pack + Handpainted textures.
// Jalankan: unity command script run --file AgentScripts/Decorate.cs --entry Decorate.All
public static class Decorate
{
    const string Models = "Assets/ASSET/LV1/LV1/Valley-Models/Models-Forest-Textured/";
    const string Mats = "Assets/ASSET/LV1/LV1/Valley-Materials/";
    const string TexRoot = "Assets/Textures/Handpainted_Grass_and_Ground_Textures_Free/";
    const string PrefabDir = "Assets/Prefabs/Environment";
    const string RockLayerPath = "Assets/Rocks.terrainlayer";
    const string RockParentName = "Decor_Rocks";
    const int Seed = 1337;

    static readonly Vector2[] Exclusion = { new Vector2(383.3f, 210.9f), new Vector2(499.75f, 357.6f) };
    const float ExclusionRadius = 18f;

    static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }

    public static string All()
    {
        var log = new StringBuilder();
        FixLeafMaterials(log);
        var trees = BuildTreePrefabs(log);
        var rocks = BuildRockPrefabs(log);
        var t = Terrain.activeTerrain;
        Paint(t, log);
        PlaceTrees(t, trees, log);
        PlaceRocks(t, rocks, log);
        PaintGrass(t, log);
        EditorUtility.SetDirty(t.terrainData);
        AssetDatabase.SaveAssetIfDirty(t.terrainData);
        EditorSceneManager.MarkSceneDirty(t.gameObject.scene);
        return log.ToString();
    }

    // ---------- 1. Material daun yang shader-nya hilang ----------
    static void FixLeafMaterials(StringBuilder log)
    {
        var sh = Shader.Find("FlatKit/Stylized Surface");
        foreach (var n in new[] { "Pine01-Leaves01", "Pine01-Leaves02", "Pine01-Leaves03" })
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(Mats + n + ".mat");
            if (m && m.shader.name == "Hidden/InternalErrorShader")
            {
                var col = m.GetColor("_BaseColor"); var dim = m.GetColor("_ColorDim");
                m.shader = sh;
                m.SetColor("_BaseColor", col); m.SetColor("_ColorDim", dim);
                EditorUtility.SetDirty(m);
                log.AppendLine($"fixed shader: {n}");
            }
        }
    }

    static void EnsureFolder(string path)
    {
        var parts = path.Split('/');
        var cur = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            var next = cur + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
            cur = next;
        }
    }

    // ---------- 2. Prefab pohon (LODGroup di root agar valid untuk Terrain Trees) ----------
    static List<GameObject> BuildTreePrefabs(StringBuilder log)
    {
        EnsureFolder(PrefabDir + "/Trees");
        var trunk = AssetDatabase.LoadAssetAtPath<Material>(Mats + "Pine01-Trunk01.mat");
        var leaves = new[] { "Pine01-Leaves01", "Pine01-Leaves03", "Pine01-Leaves02" }
            .Select(n => AssetDatabase.LoadAssetAtPath<Material>(Mats + n + ".mat")).ToArray();
        var list = new List<GameObject>();
        int[] ids = { 1, 2, 3, 4, 5, 6 };
        for (int k = 0; k < ids.Length; k++)
        {
            var path = $"{PrefabDir}/Trees/Pine0{ids[k]}_Tree.prefab";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{Models}Pine0{ids[k]}.fbx");
            var go = (GameObject)Object.Instantiate(model);
            go.name = $"Pine0{ids[k]}_Tree";
            var rends = go.GetComponentsInChildren<MeshRenderer>();
            // Pine02 & Pine05 memakai daun ungu sebagai aksen; sisanya biru/teal.
            var leaf = (ids[k] == 2 || ids[k] == 5) ? leaves[2] : leaves[k % 2];
            foreach (var r in rends)
                r.sharedMaterial = r.name.Contains("Leaves") ? leaf : trunk;
            var lod = go.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(0.015f, rends) });
            lod.RecalculateBounds();
            var col = go.AddComponent<CapsuleCollider>();
            var b = rends.First(r => r.name.Contains("Trunk")).bounds;
            col.center = new Vector3(0, 3f, 0); col.height = 6f; col.radius = Mathf.Clamp(b.size.x * 0.12f, 0.4f, 1.2f);
            list.Add(PrefabUtility.SaveAsPrefabAsset(go, path));
            Object.DestroyImmediate(go);
        }
        log.AppendLine($"tree prefabs: {list.Count}");
        return list;
    }

    // ---------- 3. Prefab batu ----------
    static List<GameObject> BuildRockPrefabs(StringBuilder log)
    {
        EnsureFolder(PrefabDir + "/Rocks");
        var mats = new[] { "Rock01", "Rock02", "Rock03", "Rock01" }
            .Select(n => AssetDatabase.LoadAssetAtPath<Material>(Mats + n + ".mat")).ToArray();
        var list = new List<GameObject>();
        for (int i = 1; i <= 4; i++)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{Models}Rock0{i}.fbx");
            var go = (GameObject)Object.Instantiate(model);
            go.name = $"Rock0{i}";
            go.GetComponent<MeshRenderer>().sharedMaterial = mats[i - 1];
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            list.Add(PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/Rocks/Rock0{i}.prefab"));
            Object.DestroyImmediate(go);
        }
        log.AppendLine($"rock prefabs: {list.Count}");
        return list;
    }

    // ---------- 4. Splatmap: Grass / Corrupted / Dirt / Rocks ----------
    static TerrainLayer EnsureRockLayer()
    {
        var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(RockLayerPath);
        if (l) return l;
        l = new TerrainLayer
        {
            diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexRoot + "Rocks/dirt_desatured_rocks.png"),
            tileSize = new Vector2(4, 4)
        };
        AssetDatabase.CreateAsset(l, RockLayerPath);
        return l;
    }

    static void Paint(Terrain t, StringBuilder log)
    {
        var d = t.terrainData;
        var grass = AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/Grass.terrainlayer");
        var corrupt = AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/Grass 2.terrainlayer");
        var dirt = AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/Dirt.terrainlayer");
        var rock = EnsureRockLayer();
        d.terrainLayers = new[] { grass, corrupt, dirt, rock };

        int w = d.alphamapWidth, h = d.alphamapHeight;
        float maxH = 0; var hm = d.GetHeights(0, 0, d.heightmapResolution, d.heightmapResolution);
        foreach (var v in hm) maxH = Mathf.Max(maxH, v);
        var map = new float[h, w, 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float nx = (x + 0.5f) / w, ny = (y + 0.5f) / h;
                float steep = d.GetSteepness(nx, ny);
                float hN = d.GetInterpolatedHeight(nx, ny) / (maxH * d.size.y);
                Weights(nx, ny, steep, hN, out var wg, out var wc, out var wd, out var wr);
                map[y, x, 0] = wg; map[y, x, 1] = wc; map[y, x, 2] = wd; map[y, x, 3] = wr;
            }
        d.SetAlphamaps(0, 0, map);
        log.AppendLine($"painted splatmap {w}x{h}, layers: Grass, Grass 2, Dirt, Rocks");
    }

    // dipakai juga oleh penempatan pohon/batu/rumput agar konsisten
    static void Weights(float nx, float ny, float steep, float hN, out float wg, out float wc, out float wd, out float wr)
    {
        wr = Mathf.Clamp01(Smooth(30, 42, steep) + Smooth(0.78f, 0.92f, hN) * 0.7f);
        float ridge = 1 - Mathf.Abs(2 * Mathf.PerlinNoise(nx * 3.2f + 7.1f, ny * 3.2f + 3.3f) - 1);
        float path = Smooth(0.955f, 0.985f, ridge) * (1 - Smooth(15, 25, steep));
        float speck = Smooth(0.68f, 0.8f, Mathf.PerlinNoise(nx * 40f + 11f, ny * 40f + 5f)) * 0.6f;
        wd = Mathf.Clamp01(Smooth(18, 30, steep) + path + speck) * (1 - wr);
        float cn = Mathf.PerlinNoise(nx * 5f + 50f, ny * 5f + 50f);
        wc = Smooth(0.66f, 0.78f, cn) * (1 - Smooth(0.45f, 0.6f, hN)) * (1 - wr) * (1 - wd);
        wg = Mathf.Max(0, 1 - wr - wd - wc);
        float s = wg + wc + wd + wr; wg /= s; wc /= s; wd /= s; wr /= s;
    }

    static bool Excluded(Vector3 world)
    {
        foreach (var e in Exclusion)
            if (Vector2.Distance(new Vector2(world.x, world.z), e) < ExclusionRadius) return true;
        return false;
    }

    static float MaxHeightN(TerrainData d)
    {
        float m = 0; foreach (var v in d.GetHeights(0, 0, d.heightmapResolution, d.heightmapResolution)) m = Mathf.Max(m, v); return m;
    }

    // ---------- 5. Pohon sebagai Terrain Trees ----------
    static void PlaceTrees(Terrain t, List<GameObject> prefabs, StringBuilder log)
    {
        var d = t.terrainData; var rng = new System.Random(Seed); float maxH = MaxHeightN(d);
        d.treePrototypes = prefabs.Select(p => new TreePrototype { prefab = p }).ToArray();
        var list = new List<TreeInstance>();
        float cell = 5.0f;
        for (float z = cell * 0.5f; z < d.size.z; z += cell)
            for (float x = cell * 0.5f; x < d.size.x; x += cell)
            {
                float px = x + (float)(rng.NextDouble() - 0.5) * cell * 0.9f;
                float pz = z + (float)(rng.NextDouble() - 0.5) * cell * 0.9f;
                float nx = Mathf.Clamp01(px / d.size.x), ny = Mathf.Clamp01(pz / d.size.z);
                float steep = d.GetSteepness(nx, ny);
                float hgt = d.GetInterpolatedHeight(nx, ny);
                float hN = hgt / (maxH * d.size.y);
                Weights(nx, ny, steep, hN, out var wg, out var wc, out var wd, out var wr);
                var world = t.transform.position + new Vector3(px, hgt, pz);
                if (steep > 28 || wr > 0.25f || wd > 0.5f || Excluded(world)) continue;
                float forest = Mathf.PerlinNoise(nx * 6f + 200f, ny * 6f + 200f);
                float p = Smooth(0.38f, 0.62f, forest) * 0.85f + 0.04f;
                if (wc > 0.5f) p *= 0.35f;
                if (rng.NextDouble() > p) continue;
                int proto = PickTree(rng, forest);
                float s = Mathf.Lerp(0.55f, 0.95f, (float)rng.NextDouble());
                list.Add(new TreeInstance
                {
                    position = new Vector3(nx, 0, ny),
                    prototypeIndex = proto,
                    widthScale = s, heightScale = s * Mathf.Lerp(0.9f, 1.1f, (float)rng.NextDouble()),
                    rotation = (float)(rng.NextDouble() * Mathf.PI * 2),
                    color = Color.Lerp(Color.white, new Color(0.85f, 0.85f, 0.85f), (float)rng.NextDouble()),
                    lightmapColor = Color.white
                });
            }
        d.SetTreeInstances(list.ToArray(), true);
        log.AppendLine($"trees placed: {list.Count}");
    }

    // index prototipe: 0=Pine01 1=Pine02 2=Pine03 3=Pine04 4=Pine05 5=Pine06
    static int PickTree(System.Random rng, float forest)
    {
        double r = rng.NextDouble();
        if (forest < 0.5f) return r < 0.5 ? 4 : (r < 0.8 ? 3 : 1); // tepi hutan: pohon kecil
        if (r < 0.22) return 0; if (r < 0.40) return 2; if (r < 0.58) return 5;
        if (r < 0.78) return 3; if (r < 0.90) return 1; return 4;
    }

    // ---------- 6. Batu sebagai GameObject (dengan MeshCollider) ----------
    static void PlaceRocks(Terrain t, List<GameObject> prefabs, StringBuilder log)
    {
        var d = t.terrainData; var rng = new System.Random(Seed + 1); float maxH = MaxHeightN(d);
        var scenery = GameObject.Find("Scenery");
        var old = scenery ? scenery.transform.Find(RockParentName) : null;
        if (old) Object.DestroyImmediate(old.gameObject);
        var parent = new GameObject(RockParentName);
        if (scenery) parent.transform.SetParent(scenery.transform, false);
        parent.transform.position = Vector3.zero;
        int placed = 0, tries = 0;
        while (placed < 170 && tries < 20000)
        {
            tries++;
            float nx = (float)rng.NextDouble(), ny = (float)rng.NextDouble();
            float steep = d.GetSteepness(nx, ny);
            float hgt = d.GetInterpolatedHeight(nx, ny);
            float hN = hgt / (maxH * d.size.y);
            Weights(nx, ny, steep, hN, out var wg, out var wc, out var wd, out var wr);
            var world = t.transform.position + new Vector3(nx * d.size.x, hgt, ny * d.size.z);
            if (Excluded(world) || steep > 45 || hN > 0.9f) continue;
            // lebih banyak batu di lereng/tanah, sedikit tersebar di padang rumput
            float p = 0.05f + Smooth(12, 30, steep) * 0.6f + wd * 0.3f;
            if (rng.NextDouble() > p) continue;
            int idx = rng.Next(prefabs.Count);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[idx], parent.transform);
            bool big = steep > 18 && rng.NextDouble() < 0.35;
            float s = big ? Mathf.Lerp(1.0f, 1.8f, (float)rng.NextDouble()) : Mathf.Lerp(0.25f, 0.8f, (float)rng.NextDouble());
            var n = d.GetInterpolatedNormal(nx, ny);
            go.transform.rotation = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, n, 0.6f))
                                    * Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0);
            go.transform.localScale = Vector3.one * s;
            var height = go.GetComponent<Renderer>().bounds.size.y;
            go.transform.position = world - Vector3.up * height * 0.25f;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            placed++;
        }
        log.AppendLine($"rocks placed: {placed}");
    }

    // ---------- 7. Rumput (Detail) di area Grass, tanpa menghapus yang sudah ada ----------
    static void PaintGrass(Terrain t, StringBuilder log)
    {
        var d = t.terrainData; var rng = new System.Random(Seed + 2); float maxH = MaxHeightN(d);
        int W = d.detailWidth, H = d.detailHeight;
        // prototipe: 1 = rumput kuning tinggi, 0 = rumput oranye pendek, 2 = rumput datar, 6 = aksen biru
        var layers = new Dictionary<int, int[,]>();
        foreach (var i in new[] { 0, 1, 2, 6 }) layers[i] = d.GetDetailLayer(0, 0, W, H, i);
        int added = 0;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float nx = (x + 0.5f) / W, ny = (y + 0.5f) / H;
                float patch = Mathf.PerlinNoise(nx * 18f + 300f, ny * 18f + 300f);
                if (patch < 0.58f) continue;
                float steep = d.GetSteepness(nx, ny);
                if (steep > 22) continue;
                float hN = d.GetInterpolatedHeight(nx, ny) / (maxH * d.size.y);
                Weights(nx, ny, steep, hN, out var wg, out var wc, out var wd, out var wr);
                if (wg < 0.6f) continue;
                var world = t.transform.position + new Vector3(nx * d.size.x, 0, ny * d.size.z);
                if (Excluded(world)) continue;
                if (rng.NextDouble() > Smooth(0.58f, 0.75f, patch) * 0.7f) continue;
                double r = rng.NextDouble();
                int proto = r < 0.5 ? 1 : (r < 0.8 ? 0 : (r < 0.96 ? 2 : 6));
                var m = layers[proto];
                if (m[y, x] == 0) { m[y, x] = proto == 1 ? 1 + rng.Next(2) : 1; added++; }
            }
        foreach (var kv in layers) d.SetDetailLayer(0, 0, kv.Key, kv.Value);
        log.AppendLine($"grass cells added: {added}");
    }
}
