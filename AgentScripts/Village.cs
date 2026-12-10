// Agent helper (outside Assets/): plans and builds the riverside village in Level 1.
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Text;
using System.Linq;
using System.Collections.Generic;

public static class VillagePlanner {
  public const float S = 5.07f; // matches PlayerArmature scale so doors fit the character
  const string K = "Assets/StylizedLowPolyVillageNature/ModularVillageKit/Prefabs/";
  public class Item { public string prefab; public Vector2 c; public Vector2 face; public float yawOverride = float.NaN; public bool building; public string label; }
  static readonly Dictionary<string, Vector3> Front = new() {
    {"House_01", new Vector3(-1,0,0)}, {"House_02", new Vector3(1,0,0)}, {"House_03", new Vector3(1,0,0)},
    {"House_04", new Vector3(0,0,-1)}, {"House_05", new Vector3(0,0,-1)}, {"House_06", new Vector3(0,0,-1)},
    {"House_07", new Vector3(0,0,-1)}, {"Church", new Vector3(0,0,1)} };

  // ---- the plan -------------------------------------------------------------
  public static Vector2[] Road = { new(330,136), new(412,136), new(455,128), new(500,118), new(545,112), new(600,114), new(650,120), new(684,124) };
  public static Vector2[] Trail = { new(408,140), new(398,160), new(408,182), new(432,190), new(462,192) };   // side path around the river head to the landmark house
  public static Vector2 Plaza = new(540, 94);
  // Rows swapped (camera looks SW->NE, so doors must face south or west to be seen):
  // H07 <-> H01 and H05 <-> H02. North-row doors face south, south-row doors face west.
  public static List<Item> Buildings() => new() {
    new Item{ prefab="Structure/Houses/House_07", c=new(465, 230), face=new(465, 100), building=true, label="H07" },
    new Item{ prefab="Structure/Houses/House_04", c=new(540, 44), face=new(540,120), building=true, label="H04" },
    new Item{ prefab="Structure/Houses/House_05", c=new(632, 196), face=new(632, 100), building=true, label="H05" },
    new Item{ prefab="Structure/Houses/House_02", c=new(641, 50), face=new(500, 50), building=true, label="H02" },
    new Item{ prefab="Structure/Houses/House_01", c=new(461, 48), face=new(300, 48), building=true, label="H01" },
    new Item{ prefab="Structure/Markets/MarketStall_Canopy_8x4", c=new(493, 96), face=Plaza, yawOverride=90, label="M1" },
    new Item{ prefab="Structure/Markets/MarketStall_Wood_8x4", c=new(580, 94), face=Plaza, yawOverride=90, label="M2" },
  };
  // ---- helpers --------------------------------------------------------------
  public static Vector3 FrontOf(string prefab) => Front.TryGetValue(prefab.Split('/').Last(), out var v) ? v : Vector3.forward;
  public static GameObject Load(string p) => AssetDatabase.LoadAssetAtPath<GameObject>(K + p + ".prefab");
  public static Bounds LocalBounds(GameObject go) { var rs = go.GetComponentsInChildren<Renderer>(); var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b; }
  public static float YawFor(Item it) {
    if (!float.IsNaN(it.yawOverride)) return it.yawOverride;
    var name = it.prefab.Split('/').Last(); var f = Front.TryGetValue(name, out var v) ? v : Vector3.forward;
    var dir = it.face - it.c; return Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg - Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
  }
  // world pivot so that the footprint centre lands on it.c
  public static Vector3 PivotFor(Item it, Bounds lb, float yaw) {
    var lc = new Vector3(lb.center.x, 0, lb.center.z) * S; var off = Quaternion.Euler(0, yaw, 0) * lc;
    return new Vector3(it.c.x - off.x, 0, it.c.y - off.z);
  }
  public static Vector2[] Corners(Item it, Bounds lb, float yaw, float margin = 0) {
    var pv = PivotFor(it, lb, yaw); var q = Quaternion.Euler(0, yaw, 0);
    var mn = lb.min * S - new Vector3(margin, 0, margin); var mx = lb.max * S + new Vector3(margin, 0, margin);
    return new[]{ new Vector3(mn.x,0,mn.z), new Vector3(mx.x,0,mn.z), new Vector3(mx.x,0,mx.z), new Vector3(mn.x,0,mx.z) }
      .Select(p => { var w = pv + q * p; return new Vector2(w.x, w.z); }).ToArray();
  }
  public static bool InPoly(Vector2 p, Vector2[] poly) { bool c = false; for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++) if (((poly[i].y > p.y) != (poly[j].y > p.y)) && (p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)) c = !c; return c; }
  public static float DistToRoad(Vector2 p) { float best = 1e9f; for (int i = 0; i < Road.Length - 1; i++) { var a = Road[i]; var b = Road[i+1]; var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude); best = Mathf.Min(best, Vector2.Distance(p, a + ab * t)); } return best; }

  public static string Check() {
    var t = Terrain.activeTerrain; var d = t.terrainData; var holes = d.GetHoles(0, 0, d.holesResolution, d.holesResolution);
    bool Hole(float x, float z) { if (x < 0 || z < 0 || x >= d.size.x || z >= d.size.z) return true; int hx = (int)(x / d.size.x * d.holesResolution), hz = (int)(z / d.size.z * d.holesResolution); return !holes[Mathf.Min(hz, d.holesResolution - 1), Mathf.Min(hx, d.holesResolution - 1)]; }
    var sb = new StringBuilder(); var items = Buildings(); var polys = new List<Vector2[]>();
    var trees = d.treeInstances.Select(ti => new Vector2(ti.position.x * d.size.x, ti.position.z * d.size.z)).ToArray();
    foreach (var it in items) {
      var go = Load(it.prefab); var lb = LocalBounds(go); float yaw = YawFor(it);
      var poly = Corners(it, lb, yaw); var polyM = Corners(it, lb, yaw, 8f); polys.Add(poly);
      float hmin = 999, hmax = -999; int holeHits = 0, roadHits = 0, samples = 0;
      var mnx = polyM.Min(p => p.x); var mxx = polyM.Max(p => p.x); var mnz = polyM.Min(p => p.y); var mxz = polyM.Max(p => p.y);
      for (float x = mnx; x <= mxx; x += 2) for (float z = mnz; z <= mxz; z += 2) {
        var p = new Vector2(x, z); bool inner = InPoly(p, poly), outer = InPoly(p, polyM); if (!outer) continue;
        if (Hole(x, z)) holeHits++;
        if (inner) { samples++; float h = d.GetInterpolatedHeight(x / d.size.x, z / d.size.z); hmin = Mathf.Min(hmin, h); hmax = Mathf.Max(hmax, h); if (DistToRoad(p) < 7) roadHits++; }
      }
      int treeHits = trees.Count(tp => InPoly(tp, Corners(it, lb, yaw, 3f)));
      sb.AppendLine($"{it.label} {it.prefab.Split('/').Last()} c={it.c} yaw={yaw:F0} size={lb.size.x * S:F0}x{lb.size.z * S:F0} h={lb.size.y * S:F0} | height {hmin:F1}..{hmax:F1} (range {hmax - hmin:F1}) holes/river(8m)={holeHits} road={roadHits} trees={treeHits}");
    }
    for (int i = 0; i < polys.Count; i++) for (int j = i + 1; j < polys.Count; j++)
      if (polys[i].Any(p => InPoly(p, polys[j])) || polys[j].Any(p => InPoly(p, polys[i]))) sb.AppendLine($"OVERLAP {items[i].label} x {items[j].label}");
    return sb.ToString();
  }

  public static string DrawPlan(string basePng, string outPng) {
    var tex = new Texture2D(2, 2); tex.LoadImage(System.IO.File.ReadAllBytes(basePng));
    void Px(float x, float z, Color c) { int px = (int)(x * 2), pz = (int)(z * 2); if (px >= 0 && pz >= 0 && px < tex.width && pz < tex.height) tex.SetPixel(px, pz, c); }
    void Line(Vector2 a, Vector2 b, Color c, float w) { float len = Vector2.Distance(a, b); for (float s = 0; s <= len; s += 0.25f) { var p = Vector2.Lerp(a, b, s / len); for (float dx = -w; dx <= w; dx += 0.5f) for (float dz = -w; dz <= w; dz += 0.5f) Px(p.x + dx, p.y + dz, c); } }
    for (int i = 0; i < Road.Length - 1; i++) Line(Road[i], Road[i+1], new Color(0.95f, 0.85f, 0.55f), 3f);
    for (int i = 0; i < Trail.Length - 1; i++) Line(Trail[i], Trail[i+1], new Color(0.95f, 0.85f, 0.55f), 1.5f);
    for (float a = 0; a < 360; a += 2) Px(Plaza.x + Mathf.Cos(a * Mathf.Deg2Rad) * 22, Plaza.y + Mathf.Sin(a * Mathf.Deg2Rad) * 22, Color.yellow);
    foreach (var it in Buildings()) {
      var go = Load(it.prefab); var lb = LocalBounds(go); float yaw = YawFor(it); var poly = Corners(it, lb, yaw);
      for (int i = 0; i < 4; i++) Line(poly[i], poly[(i + 1) % 4], Color.white, 0.8f);
      var name = it.prefab.Split('/').Last(); var f = Front.TryGetValue(name, out var v) ? v : Vector3.forward;
      var wf = Quaternion.Euler(0, yaw, 0) * f; Line(it.c, it.c + new Vector2(wf.x, wf.z) * 30, Color.red, 1f);
    }
    Line(Plaza + new Vector2(-4, 0), Plaza + new Vector2(4, 0), Color.yellow, 3f);
    tex.Apply(); System.IO.File.WriteAllBytes(outPng, tex.EncodeToPNG()); return "ok";
  }
}


public static partial class VillageBuilder {
  const float S = VillagePlanner.S;
  const string V = "Assets/StylizedLowPolyVillageNature/";
  static Terrain T; static TerrainData D; static bool[,] Holes;
  static readonly List<Vector2[]> Blocked = new();   // footprints (with small margin) that props must avoid
  static readonly List<Vector2[]> PathSegs = new();  // door paths that props must keep clear
  static System.Random R = new(1234);
  static StringBuilder Log;
  static float Rnd(float a, float b) => a + (float)R.NextDouble() * (b - a);

  static GameObject P(string path) { var g = AssetDatabase.LoadAssetAtPath<GameObject>(V + path + ".prefab"); if (!g) Log.AppendLine("MISSING prefab " + path); return g; }
  static bool Hole(float x, float z) { if (x < 1 || z < 1 || x >= D.size.x - 1 || z >= D.size.z - 1) return true; int hx = (int)(x / D.size.x * D.holesResolution), hz = (int)(z / D.size.z * D.holesResolution); return !Holes[Mathf.Min(hz, D.holesResolution - 1), Mathf.Min(hx, D.holesResolution - 1)]; }
  static bool NearHole(Vector2 p, float r) { for (float a = 0; a < 360; a += 30) for (float d = 0; d <= r; d += r / 3f) if (Hole(p.x + Mathf.Cos(a * Mathf.Deg2Rad) * d, p.y + Mathf.Sin(a * Mathf.Deg2Rad) * d)) return true; return false; }
  static float H(Vector2 p) => T.SampleHeight(new Vector3(p.x, 0, p.y)) + T.transform.position.y;
  static bool InBlocked(Vector2 p) => Blocked.Any(poly => VillagePlanner.InPoly(p, poly));
  static float DistSeg(Vector2 p, Vector2 a, Vector2 b) { var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f)); return Vector2.Distance(p, a + ab * t); }
  static float DistLine(Vector2 p, Vector2[] line) { float best = 1e9f; for (int i = 0; i < line.Length - 1; i++) best = Mathf.Min(best, DistSeg(p, line[i], line[i + 1])); return best; }
  static float DistPolyEdge(Vector2 p, Vector2[] poly) { float best = 1e9f; for (int i = 0; i < poly.Length; i++) best = Mathf.Min(best, DistSeg(p, poly[i], poly[(i + 1) % poly.Length])); return best; }
  static Vector2 V2(Vector3 v) => new(v.x, v.z);

  static GameObject Place(string prefab, Vector2 p, float yaw, float scale, Transform parent, float yOffset = 0, bool check = true, string name = null) {
    if (check && (Hole(p.x, p.y) || InBlocked(p) || PathSegs.Any(s => DistSeg(p, s[0], s[1]) < 6.5f))) return null;
    var src = P(prefab); if (!src) return null;
    var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
    go.transform.SetPositionAndRotation(new Vector3(p.x, H(p) + yOffset, p.y), Quaternion.Euler(0, yaw, 0));
    go.transform.localScale = Vector3.one * scale;
    if (name != null) go.name = name;
    Undo.RegisterCreatedObjectUndo(go, "Village");
    return go;
  }
  static Transform Group(Transform root, string n) { var g = new GameObject(n); g.transform.SetParent(root, false); return g.transform; }

  public static string Build() {
    Log = new StringBuilder(); R = new System.Random(1234); Blocked.Clear();
    T = Terrain.activeTerrain; D = T.terrainData; Holes = D.GetHoles(0, 0, D.holesResolution, D.holesResolution);
    if (GameObject.Find("Village")) return "ABORT: a 'Village' object already exists. Remove it first.";
    Log.AppendLine("terrainData had unsaved edits before build: " + EditorUtility.IsDirty(D));
    Undo.IncrementCurrentGroup(); int undoGroup = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Build Village");
    Undo.RegisterCompleteObjectUndo(D, "Build Village terrain");

    var plan = VillagePlanner.Buildings();
    var root = new GameObject("Village"); Undo.RegisterCreatedObjectUndo(root, "Build Village");
    var gB = Group(root.transform, "Buildings"); var gM = Group(root.transform, "Market"); var gPl = Group(root.transform, "Plaza");
    var gL = Group(root.transform, "Lighting"); var gP = Group(root.transform, "Props"); var gN = Group(root.transform, "Nature");
    var gC = Group(root.transform, "CampfireSpot"); var gW = Group(root.transform, "Workshop");

    // ---------- footprints & flatten targets ----------
    var fps = new List<(VillagePlanner.Item it, Bounds lb, float yaw, Vector2[] poly, float target)>();
    foreach (var it in plan) {
      var lb = VillagePlanner.LocalBounds(VillagePlanner.Load(it.prefab)); float yaw = VillagePlanner.YawFor(it);
      var poly = VillagePlanner.Corners(it, lb, yaw);
      var hs = new List<float>(); var mnx = poly.Min(p => p.x); var mxx = poly.Max(p => p.x); var mnz = poly.Min(p => p.y); var mxz = poly.Max(p => p.y);
      for (float x = mnx; x <= mxx; x += 2) for (float z = mnz; z <= mxz; z += 2) if (VillagePlanner.InPoly(new(x, z), poly)) hs.Add(H(new(x, z)));
      hs.Sort(); float target = hs.Count > 0 ? hs[hs.Count / 2] : 0;
      fps.Add((it, lb, yaw, poly, target));
      Blocked.Add(VillagePlanner.Corners(it, lb, yaw, 1.5f));
    }

    // ---------- terrain: flatten under buildings ----------
    int res = D.heightmapResolution; var heights = D.GetHeights(0, 0, res, res); const float blend = 10f;
    foreach (var f in fps) {
      var polyM = VillagePlanner.Corners(f.it, f.lb, f.yaw, blend);
      int x0 = Mathf.Max(0, (int)(polyM.Min(p => p.x) / D.size.x * (res - 1))), x1 = Mathf.Min(res - 1, (int)(polyM.Max(p => p.x) / D.size.x * (res - 1)) + 1);
      int z0 = Mathf.Max(0, (int)(polyM.Min(p => p.y) / D.size.z * (res - 1))), z1 = Mathf.Min(res - 1, (int)(polyM.Max(p => p.y) / D.size.z * (res - 1)) + 1);
      float tn = (f.target - T.transform.position.y) / D.size.y;
      for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) {
        var w = new Vector2(x / (float)(res - 1) * D.size.x, z / (float)(res - 1) * D.size.z);
        if (VillagePlanner.InPoly(w, f.poly)) heights[z, x] = tn;
        else if (VillagePlanner.InPoly(w, polyM)) { float t = Mathf.SmoothStep(0, 1, DistPolyEdge(w, f.poly) / blend); heights[z, x] = Mathf.Lerp(tn, heights[z, x], t); }
      }
    }
    D.SetHeights(0, 0, heights);

    // ---------- buildings ----------
    var doors = new Dictionary<string, (Vector2 door, Vector2 front, Vector2[] poly)>();
    foreach (var f in fps) {
      var src = VillagePlanner.Load(f.it.prefab);
      var go = (GameObject)PrefabUtility.InstantiatePrefab(src, f.it.building ? gB : gM);
      var pv = VillagePlanner.PivotFor(f.it, f.lb, f.yaw);
      go.transform.SetPositionAndRotation(new Vector3(pv.x, f.target, pv.z), Quaternion.Euler(0, f.yaw, 0));
      go.transform.localScale = Vector3.one * S;
      Log.AppendLine($"placed {f.it.label} {go.name} at {go.transform.position:F1} yaw={f.yaw:F0} base={f.target:F2}");
      if (f.it.building) {
        var fwd = Quaternion.Euler(0, f.yaw, 0) * (f.it.label == "H01" ? Vector3.left : f.it.prefab.Contains("House_02") ? Vector3.right : Vector3.back);
        var front = new Vector2(fwd.x, fwd.z).normalized; var center = f.it.c;
        var steps = go.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("DoorStep")).Select(t => V2(t.position)).ToList();
        var door = steps.Count > 0 ? steps.OrderByDescending(s => Vector2.Dot(s - center, front)).First() : center + front * 20;
        doors[f.it.label] = (door, front, f.poly);
      }
    }

    // ---------- terrain paint: road, trail, plaza, door paths ----------
    var road = VillagePlanner.Road; var trail = VillagePlanner.Trail; var plaza = VillagePlanner.Plaza;
    var doorPaths = new List<Vector2[]>();
    foreach (var kv in doors) {
      var start = kv.Value.door + kv.Value.front * 3f;
      Vector2 end;
      if (kv.Key == "H01") end = trail[trail.Length - 1];
      else { end = road[0]; float best = 1e9f; for (int i = 0; i < road.Length - 1; i++) { var ab = road[i + 1] - road[i]; float t = Mathf.Clamp01(Vector2.Dot(start - road[i], ab) / ab.sqrMagnitude); var q = road[i] + ab * t; if (Vector2.Distance(start, q) < best) { best = Vector2.Distance(start, q); end = q; } } }
      doorPaths.Add(new[]{ start, end });
    }
    int aw = D.alphamapWidth, ah = D.alphamapHeight, layers = D.alphamapLayers; var am = D.GetAlphamaps(0, 0, aw, ah);
    var mix = new float[layers]; float[] want = { 0.10f, 0.35f, 0.10f, 0.45f, 0f }; for (int l = 0; l < layers && l < want.Length; l++) mix[l] = want[l];
    for (int z = 0; z < ah; z++) for (int x = 0; x < aw; x++) {
      var w = new Vector2((x + 0.5f) / aw * D.size.x, (z + 0.5f) / ah * D.size.z);
      if (w.x < 320) continue; // leave the canyon path as the user painted it
      float k = 0;
      k = Mathf.Max(k, 1 - Mathf.Clamp01((DistLine(w, road) - 8f) / 4f));
      k = Mathf.Max(k, 1 - Mathf.Clamp01((DistLine(w, trail) - 4.5f) / 3f));
      k = Mathf.Max(k, 1 - Mathf.Clamp01((Vector2.Distance(w, plaza) - 24f) / 5f));
      foreach (var dp in doorPaths) k = Mathf.Max(k, 1 - Mathf.Clamp01((DistSeg(w, dp[0], dp[1]) - 4f) / 2.5f));
      if (k <= 0) continue;
      float sum = 0; for (int l = 0; l < layers; l++) { am[z, x, l] = Mathf.Lerp(am[z, x, l], mix[l], k); sum += am[z, x, l]; }
      for (int l = 0; l < layers; l++) am[z, x, l] /= Mathf.Max(sum, 1e-4f);
    }
    D.SetAlphamaps(0, 0, am);

    // ---------- campfire & workshop spots (validated) ----------
    Vector2? campfire = null;
    foreach (var c in new[]{ new Vector2(560, 152), new Vector2(585, 148), new Vector2(530, 160), new Vector2(600, 140) }) {
      float mn = 999, mx = -999; for (float a = 0; a < 360; a += 30) for (float r = 0; r <= 18; r += 6) { var h = H(c + new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad)) * r); mn = Mathf.Min(mn, h); mx = Mathf.Max(mx, h); }
      bool ok = mx - mn < 1.5f && !NearHole(c, 20) && DistLine(c, road) > 22 && !Blocked.Any(poly => DistPolyEdge(c, poly) < 22 || VillagePlanner.InPoly(c, poly));
      Log.AppendLine($"campfire candidate {c}: range {mx - mn:F1} ok={ok}"); if (ok) { campfire = c; break; }
    }
    Vector2? workshop = null;
    foreach (var c in new[]{ new Vector2(405, 52), new Vector2(408, 30), new Vector2(590, 190) }) {
      float mn = 999, mx = -999; for (float a = 0; a < 360; a += 30) for (float r = 0; r <= 14; r += 7) { var h = H(c + new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad)) * r); mn = Mathf.Min(mn, h); mx = Mathf.Max(mx, h); }
      bool ok = mx - mn < 1.5f && !NearHole(c, 16) && !Blocked.Any(poly => DistPolyEdge(c, poly) < 14 || VillagePlanner.InPoly(c, poly));
      Log.AppendLine($"workshop candidate {c}: range {mx - mn:F1} ok={ok}"); if (ok) { workshop = c; break; }
    }

    // ---------- trees & grass clearing ----------
    bool Clear(Vector2 w, float extra) =>
      fps.Any(f => VillagePlanner.InPoly(w, f.poly) || DistPolyEdge(w, f.poly) < extra) || DistLine(w, road) < 9 + extra * 0.3f || DistLine(w, trail) < 5.5f ||
      Vector2.Distance(w, plaza) < 27 || doorPaths.Any(dp => DistSeg(w, dp[0], dp[1]) < 5) ||
      (campfire.HasValue && Vector2.Distance(w, campfire.Value) < 20) || (workshop.HasValue && Vector2.Distance(w, workshop.Value) < 16);
    var before = D.treeInstanceCount;
    D.treeInstances = D.treeInstances.Where(ti => !Clear(new Vector2(ti.position.x * D.size.x, ti.position.z * D.size.z), 4f)).ToArray();
    Log.AppendLine($"trees removed: {before - D.treeInstanceCount} (left {D.treeInstanceCount})");
    int dw = D.detailWidth, dh = D.detailHeight; int clearedDetail = 0;
    var clearMask = new bool[dh, dw];
    for (int z = 0; z < dh; z++) for (int x = 0; x < dw; x++) { var w = new Vector2((x + 0.5f) / dw * D.size.x, (z + 0.5f) / dh * D.size.z); if (w.x > 320 && Clear(w, 1.5f)) clearMask[z, x] = true; }
    for (int l = 0; l < D.detailPrototypes.Length; l++) { var layer = D.GetDetailLayer(0, 0, dw, dh, l); for (int z = 0; z < dh; z++) for (int x = 0; x < dw; x++) if (clearMask[z, x] && layer[z, x] != 0) { layer[z, x] = 0; clearedDetail++; } D.SetDetailLayer(0, 0, l, layer); }
    Log.AppendLine($"grass/detail cells cleared: {clearedDetail}");

    // ---------- plaza ----------
    Place("ModularVillageKit/Prefabs/Structure/Well/Well", plaza, 20, S, gPl, 0, false);
    Blocked.Add(new[]{ plaza + new Vector2(-8, -7), plaza + new Vector2(8, -7), plaza + new Vector2(8, 7), plaza + new Vector2(-8, 7) });
    foreach (var a in new[]{ 30f, 150f, 210f, 330f }) {   // benches around the well, facing it
      var p = plaza + new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad)) * 17f; var dir = plaza - p;
      Place("ModularVillageKit/Prefabs/Props/Furniture/Seats/Bench", p, Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg, S, gPl);
    }

    // ---------- lighting along road / trail / plaza ----------
    int lamps = 0;
    GameObject Lamp(Vector2 p, Vector2 lookAt) { var dir = lookAt - p; var go = Place("ModularVillageKit/Prefabs/Props/LightningSources/OilLamp_GroundPost_1Arm", p, Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg + 90f, S, gL); if (go) lamps++; return go; }
    { float total = 0; var segLen = new List<float>(); for (int i = 0; i < road.Length - 1; i++) { segLen.Add(Vector2.Distance(road[i], road[i + 1])); total += segLen[i]; }
      int side = 1;
      for (float s = 100; s < total - 10; s += 46) {
        float acc = 0; int i = 0; while (i < segLen.Count - 1 && acc + segLen[i] < s) { acc += segLen[i]; i++; }
        var a = road[i]; var b = road[i + 1]; var p = Vector2.Lerp(a, b, (s - acc) / segLen[i]); var dir = (b - a).normalized; var n = new Vector2(-dir.y, dir.x) * side;
        var lp = p + n * 13f; if (!NearHole(lp, 5) && Vector2.Distance(lp, plaza) > 30) Lamp(lp, p); side = -side;
      } }
    Lamp(trail[1] + new Vector2(-10, 0), trail[1]);
    if (doors.TryGetValue("H01", out var h01)) Lamp(h01.door + h01.front * 10 + new Vector2(h01.front.y, -h01.front.x) * 14, h01.door + h01.front * 10);
    Lamp(plaza + new Vector2(-26, 18), plaza); Lamp(plaza + new Vector2(26, 18), plaza);

    // ---------- market props ----------
    var crates = new[]{ "Containers/Crates/CrateSquare", "Containers/Crates/CrateRect", "Containers/Barrels/Barrel", "Containers/Sacks/SackClosed", "Containers/Sacks/SackOpen", "Containers/Baskets/BasketWithHandle", "Containers/Vases/PotFilled", "Containers/Buckets/BucketWithHandle" };
    foreach (var f in fps.Where(f => !f.it.building)) {
      var q = Quaternion.Euler(0, f.yaw, 0); var A = V2(q * Vector3.forward); var B = V2(q * Vector3.right); if (Vector2.Dot(plaza - f.it.c, B) < 0) B = -B;
      var spots = new[]{ f.it.c + A * 25f, f.it.c + A * 25f + B * 5f, f.it.c - A * 25f, f.it.c - A * 25f - B * 4f, f.it.c + B * 15f + A * 13f, f.it.c + B * 15f - A * 13f, f.it.c + B * 14.5f };
      foreach (var sp in spots) { var pick = crates[R.Next(crates.Length)]; Place("ModularVillageKit/Prefabs/Props/" + pick, sp + new Vector2(Rnd(-1.5f, 1.5f), Rnd(-1.5f, 1.5f)), Rnd(0, 360), S, gM); }
    }

    // ---------- house dressing ----------
    var flowers = new[]{ "NaturePack/Prefabs/Flowers/Flower_01_Red", "NaturePack/Prefabs/Flowers/Flower_01_White", "NaturePack/Prefabs/Flowers/Flower_01_Yellow", "NaturePack/Prefabs/Flowers/Flower_02_Red", "NaturePack/Prefabs/Flowers/Flower_02_Yellow", "Shared/Prefabs/Nature/Flowers/FlowerClump_White" };
    var bushes = Enumerable.Range(1, 7).Select(i => $"NaturePack/Prefabs/Bushes/Bush_0{i}").ToArray();
    foreach (var kv in doors) {
      var (door, F, poly) = kv.Value; var Tn = new Vector2(F.y, -F.x);
      var ts = poly.Select(c => Vector2.Dot(c - door, Tn)).ToArray(); float minT = ts.Min(), maxT = ts.Max();
      var fs = poly.Select(c => Vector2.Dot(c - door, F)).ToArray(); float back = fs.Min();
      float tanYaw = Mathf.Atan2(Tn.x, Tn.y) * Mathf.Rad2Deg, fYaw = Mathf.Atan2(F.x, F.y) * Mathf.Rad2Deg;
      Place("ModularVillageKit/Prefabs/Props/Village_Nature/FlowerVases/FlowerPlanter_Flowers", door + F * 4.5f + Tn * 9f, tanYaw, S, gP);
      Place("ModularVillageKit/Prefabs/Props/Village_Nature/FlowerVases/FlowerPlanter_Flowers", door + F * 4.5f - Tn * 9f, tanYaw, S, gP);
      var corner = door + F * 7f + Tn * (maxT - 7f);
      Place("ModularVillageKit/Prefabs/Props/Containers/Barrels/Barrel", corner, Rnd(0, 360), S, gP);
      Place("ModularVillageKit/Prefabs/Props/Containers/Barrels/Barrel", corner + Tn * -5.5f + F * 1f, Rnd(0, 360), S, gP);
      Place("ModularVillageKit/Prefabs/Props/Containers/Crates/CrateSquare", corner + F * 5.5f, Rnd(0, 360), S, gP);
      Place("ModularVillageKit/Prefabs/Props/Furniture/Seats/Bench", door + F * 7f + Tn * (minT + 12f), fYaw, S, gP);
      for (float u = minT + 4; u <= maxT - 4; u += Rnd(5, 8)) { if (Mathf.Abs(u) < 7) continue; Place(flowers[R.Next(flowers.Length)], door + F * Rnd(2.5f, 4f) + Tn * u, Rnd(0, 360), S * Rnd(0.8f, 1.2f), gN); }
      foreach (var c in new[]{ door + F * back + Tn * minT, door + F * back + Tn * maxT, door + F * (back * 0.5f) + Tn * (minT - 1f), door + F * (back * 0.5f) + Tn * (maxT + 1f) }) {
        var outward = (c - (door + F * (back * 0.5f) + Tn * ((minT + maxT) * 0.5f))).normalized;
        Place(bushes[R.Next(bushes.Length)], c + outward * 6f, Rnd(0, 360), Rnd(1.0f, 1.35f), gN);
      }
    }

    // ---------- campfire spot ----------
    if (campfire.HasValue) {
      var c = campfire.Value; var fire = Place("NaturePack/Prefabs/Fire/Campfire_01", c, 0, S, gC, 0, false);
      if (fire) foreach (var l in fire.GetComponentsInChildren<Light>()) { Undo.RecordObject(l, "light"); l.range *= S * 2f; l.intensity = 1.5f; }
      foreach (var a in new[]{ 20f, 140f, 260f }) { var p = c + new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad)) * 15f; var dir = c - p; Place("ModularVillageKit/Prefabs/Props/Furniture/Seats/Bench", p, Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg, S, gC); }
      Place("Shared/Prefabs/Fire/FirewoodStack_Unlit", c + new Vector2(10, -9), 30, S, gC);
      Place("Shared/Prefabs/Fire/FirewoodStack_Unlit", c + new Vector2(12, -6), 75, S, gC);
      Place("ModularVillageKit/Prefabs/Props/Containers/Buckets/BucketWithHandle", c + new Vector2(-11, -8), 0, S, gC);
      Lamp(c + new Vector2(-16, 12), c);
    }
    // ---------- workshop shelter ----------
    if (workshop.HasValue) {
      var c = workshop.Value; var lb = VillagePlanner.LocalBounds(P("ModularVillageKit/Prefabs/Structure/Houses/WoodenCanopy_4Posts"));
      var off = new Vector3(lb.center.x, 0, lb.center.z) * S; var shelter = Place("ModularVillageKit/Prefabs/Structure/Houses/WoodenCanopy_4Posts", c - new Vector2(off.x, off.z), 0, S, gW, 0, false);
      foreach (var (o, pf) in new[]{ (new Vector2(-4, -4), "Containers/Crates/CrateRect"), (new Vector2(4, -3), "Containers/Barrels/Barrel"), (new Vector2(-3, 4), "Containers/Sacks/SackClosed"), (new Vector2(5, 5), "Containers/Crates/CrateSquare") })
        Place("ModularVillageKit/Prefabs/Props/" + pf, c + o, Rnd(0, 360), S, gW, 0, false);
      Place("Shared/Prefabs/Fire/FirewoodStack_Unlit", c + new Vector2(14, 0), 0, S, gW);
      Place("Shared/Prefabs/Fire/FirewoodStack_Unlit", c + new Vector2(14, 5), 40, S, gW);
    }

    // ---------- nature along road & plaza ----------
    int grass = 0;
    for (int i = 0; i < road.Length - 1; i++) { var a = road[i]; var b = road[i + 1]; if (b.x < 405) continue; var len = Vector2.Distance(a, b); var dir = (b - a) / len; var n = new Vector2(-dir.y, dir.x);
      for (float s = 0; s < len; s += Rnd(9, 15)) { var side = R.NextDouble() < 0.5 ? 1 : -1; var p = a + dir * s + n * side * Rnd(11, 14); if (NearHole(p, 3)) continue;
        if (Place(R.NextDouble() < 0.6 ? "NaturePack/Prefabs/Grass/Grass_Patch_01_Green" : flowers[R.Next(flowers.Length)], p, Rnd(0, 360), S * Rnd(0.8f, 1.3f), gN)) grass++; } }
    for (float a = 0; a < 360; a += Rnd(20, 35)) { var p = plaza + new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad)) * Rnd(26, 30); if (DistLine(p, road) < 11) continue; Place(flowers[R.Next(flowers.Length)], p, Rnd(0, 360), S, gN); }
    Place("NaturePack/Prefabs/Effects/VFX_Leaves_Green_Fall", plaza + new Vector2(0, -20), 0, S, gN, 25f, false);
    if (doors.TryGetValue("H01", out var hh)) Place("NaturePack/Prefabs/Effects/VFX_Leaves_PinkGreen_Fall", hh.door + hh.front * 15f, 0, S, gN, 25f, false);

    Undo.CollapseUndoOperations(undoGroup);
    EditorSceneManager.MarkSceneDirty(root.scene);
    T.Flush();
    Log.AppendLine($"lamps={lamps} roadside grass/flowers={grass} total objects under Village={root.GetComponentsInChildren<Transform>().Count(t => t.parent != null && t.parent.parent == root.transform)}");
    foreach (Transform g in root.transform) Log.AppendLine($"  {g.name}: {g.childCount}");
    return Log.ToString();
  }

  // Second pass: front-of-house dressing (offset past the roof overhang), plaza tidy-up, workshop via grid search.
  public static string Fixup() => FixupImpl(true);
  public static string FixupWorkshopOnly() => FixupImpl(false);
  static string FixupImpl(bool dress) {
    Log = new StringBuilder(); R = new System.Random(4321); Blocked.Clear();
    T = Terrain.activeTerrain; D = T.terrainData; Holes = D.GetHoles(0, 0, D.holesResolution, D.holesResolution);
    var root = GameObject.Find("Village"); if (!root) return "no Village";
    Undo.IncrementCurrentGroup(); int undoGroup = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Village fixup");
    var gP = root.transform.Find("Props"); var gN = root.transform.Find("Nature"); var gW = root.transform.Find("Workshop"); var gM = root.transform.Find("Market");
    var plaza = VillagePlanner.Plaza; var road = VillagePlanner.Road;
    // 1) market props that drifted into the plaza
    int removed = 0;
    foreach (Transform c in gM.Cast<Transform>().ToArray()) if (!c.name.StartsWith("MarketStall") && Vector2.Distance(V2(c.position), plaza) < 16f) { Undo.DestroyObjectImmediate(c.gameObject); removed++; }
    Log.AppendLine("plaza clutter removed: " + removed);
    // rebuild blocked footprints + doors from the plan
    var fps = new List<(VillagePlanner.Item it, Vector2[] poly, float yaw)>();
    foreach (var it in VillagePlanner.Buildings()) { var lb = VillagePlanner.LocalBounds(VillagePlanner.Load(it.prefab)); var yaw = VillagePlanner.YawFor(it); fps.Add((it, VillagePlanner.Corners(it, lb, yaw), yaw)); Blocked.Add(VillagePlanner.Corners(it, lb, yaw, 1.5f)); }
    Blocked.Add(new[]{ plaza + new Vector2(-8, -7), plaza + new Vector2(8, -7), plaza + new Vector2(8, 7), plaza + new Vector2(-8, 7) });
    var houses = root.transform.Find("Buildings").Cast<Transform>().ToArray();
    var flowers = new[]{ "NaturePack/Prefabs/Flowers/Flower_01_Red", "NaturePack/Prefabs/Flowers/Flower_01_White", "NaturePack/Prefabs/Flowers/Flower_01_Yellow", "NaturePack/Prefabs/Flowers/Flower_02_Red", "NaturePack/Prefabs/Flowers/Flower_02_Yellow", "Shared/Prefabs/Nature/Flowers/FlowerClump_White" };
    var bushes = Enumerable.Range(1, 7).Select(i => $"NaturePack/Prefabs/Bushes/Bush_0{i}").ToArray();
    int placed = 0;
    void Cnt(GameObject g) { if (g) placed++; }
    foreach (var f in fps.Where(f => dress && f.it.building)) {
      var house = houses.OrderBy(h => Vector2.Distance(V2(h.position), f.it.c)).First();
      var fwd = Quaternion.Euler(0, f.yaw, 0) * (f.it.label == "H01" ? Vector3.left : f.it.prefab.Contains("House_02") ? Vector3.right : Vector3.back);
      var F = new Vector2(fwd.x, fwd.z).normalized; var Tn = new Vector2(F.y, -F.x);
      var steps = house.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("DoorStep")).Select(t => V2(t.position)).ToList();
      var door = steps.OrderByDescending(s => Vector2.Dot(s - f.it.c, F)).First();
      var poly = f.poly; float edge = poly.Max(c => Vector2.Dot(c - door, F)); float back = poly.Min(c => Vector2.Dot(c - door, F));
      float minT = poly.Min(c => Vector2.Dot(c - door, Tn)), maxT = poly.Max(c => Vector2.Dot(c - door, Tn));
      var front0 = door + F * (edge + 3.5f);   // just outside the overhang, in line with the door
      float tanYaw = Mathf.Atan2(Tn.x, Tn.y) * Mathf.Rad2Deg, fYaw = Mathf.Atan2(F.x, F.y) * Mathf.Rad2Deg;
      Cnt(Place("ModularVillageKit/Prefabs/Props/Village_Nature/FlowerVases/FlowerPlanter_Flowers", front0 + Tn * 9f, fYaw + 90, S, gP));
      Cnt(Place("ModularVillageKit/Prefabs/Props/Village_Nature/FlowerVases/FlowerPlanter_Flowers", front0 - Tn * 9f, fYaw + 90, S, gP));
      var corner = door + F * (edge + 5f) + Tn * (maxT - 7f);
      Cnt(Place("ModularVillageKit/Prefabs/Props/Containers/Barrels/Barrel", corner, Rnd(0, 360), S, gP));
      Cnt(Place("ModularVillageKit/Prefabs/Props/Containers/Barrels/Barrel", corner - Tn * 5.5f, Rnd(0, 360), S, gP));
      Cnt(Place("ModularVillageKit/Prefabs/Props/Containers/Crates/CrateSquare", corner + F * 5.5f - Tn * 2f, Rnd(0, 360), S, gP));
      Cnt(Place("ModularVillageKit/Prefabs/Props/Furniture/Seats/Bench", door + F * (edge + 6f) + Tn * (minT + 12f), fYaw, S, gP));
      for (float u = minT + 3; u <= maxT - 3; u += Rnd(5, 8)) { if (Mathf.Abs(u) < 7) continue; Cnt(Place(flowers[R.Next(flowers.Length)], door + F * (edge + Rnd(1.5f, 3f)) + Tn * u, Rnd(0, 360), S * Rnd(0.8f, 1.2f), gN)); }
      var mid = door + F * ((edge + back) * 0.5f) + Tn * ((minT + maxT) * 0.5f);
      foreach (var c in new[]{ door + F * back + Tn * minT, door + F * back + Tn * maxT, door + F * back + Tn * ((minT + maxT) * 0.5f) }) {
        var outward = (c - mid).normalized; Cnt(Place(bushes[R.Next(bushes.Length)], c + outward * 7f, Rnd(0, 360), Rnd(1.0f, 1.35f), gN)); }
      Log.AppendLine($"{f.it.label}: door={door:F0} front={F:F2}");
    }
    Log.AppendLine("house dressing placed: " + placed);
    // door->road lines, so the shelter never blocks a front door
    var doorLines = new List<Vector2[]>();
    foreach (var f in fps.Where(f => f.it.building)) {
      var house = houses.OrderBy(h => Vector2.Distance(V2(h.position), f.it.c)).First();
      var fwd = Quaternion.Euler(0, f.yaw, 0) * (f.it.label == "H01" ? Vector3.left : f.it.prefab.Contains("House_02") ? Vector3.right : Vector3.back);
      var F = new Vector2(fwd.x, fwd.z).normalized;
      var door = house.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("DoorStep")).Select(t => V2(t.position)).OrderByDescending(q => Vector2.Dot(q - f.it.c, F)).First();
      var end = f.it.label == "H01" ? VillagePlanner.Trail.Last() : door + F * 200f;
      doorLines.Add(new[]{ door, f.it.label == "H01" ? end : new Vector2(door.x + F.x * Mathf.Max(0, DistLine(door, road)), door.y + F.y * Mathf.Max(0, DistLine(door, road))) });
    }
    // 3) workshop: grid search for a flat, open spot near (but not on) a house, off the road
    foreach (Transform c in gW.Cast<Transform>().ToArray()) Undo.DestroyObjectImmediate(c.gameObject);
    int dup = 0;
    foreach (var grp in new[]{ gP, gN }) {
      var items = grp.Cast<Transform>().ToList();
      for (int i = 0; i < items.Count; i++) for (int j = i + 1; j < items.Count; j++) {
        if (items[i] == null || items[j] == null) continue;
        string ni = items[i].name.Split(' ')[0], nj = items[j].name.Split(' ')[0];
        bool bushPair = ni.StartsWith("Bush") && nj.StartsWith("Bush");
        if ((ni == nj || bushPair) && Vector2.Distance(V2(items[i].position), V2(items[j].position)) < (bushPair ? 6f : 2.5f)) { Undo.DestroyObjectImmediate(items[i].gameObject); items[i] = null; dup++; }
      }
    }
    Log.AppendLine("near-duplicate props removed: " + dup);
    if (gW.childCount == 0) {
      var campfire = root.transform.Find("CampfireSpot").Cast<Transform>().Select(t => V2(t.position)).DefaultIfEmpty(new Vector2(-999, -999)).First();
      Vector2? best = null; float bestScore = 1e9f;
      for (float x = 405; x <= 675; x += 6) for (float z = 12; z <= 250; z += 6) {
        var c = new Vector2(x, z);
        if (NearHole(c, 16) || Blocked.Any(poly => VillagePlanner.InPoly(c, poly) || DistPolyEdge(c, poly) < 12)) continue;
        if (doorLines.Any(dl => DistSeg(c, dl[0], dl[1]) < 16)) continue;
        if (DistLine(c, road) < 16 || Vector2.Distance(c, plaza) < 40 || Vector2.Distance(c, campfire) < 40 || DistLine(c, VillagePlanner.Trail) < 10) continue;
        float mn = 999, mx = -999; for (float a = 0; a < 360; a += 45) for (float r = 0; r <= 14; r += 7) { var h = H(c + new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad)) * r); mn = Mathf.Min(mn, h); mx = Mathf.Max(mx, h); }
        if (mx - mn > 1.2f) continue;
        float nearHouse = fps.Where(f => f.it.building).Min(f => DistPolyEdge(c, f.poly));
        float score = Mathf.Abs(nearHouse - 18f) + DistLine(c, road) * 0.15f;
        if (score < bestScore) { bestScore = score; best = c; }
      }
      if (best.HasValue) {
        var c = best.Value;
        // clear trees right under the shelter
        int tb = D.treeInstanceCount; Undo.RegisterCompleteObjectUndo(D, "workshop trees");
        D.treeInstances = D.treeInstances.Where(ti => Vector2.Distance(new Vector2(ti.position.x * D.size.x, ti.position.z * D.size.z), c) > 17f).ToArray();
        var lb = VillagePlanner.LocalBounds(P("ModularVillageKit/Prefabs/Structure/Houses/WoodenCanopy_4Posts")); var off = new Vector3(lb.center.x, 0, lb.center.z) * S;
        var nearestRoad = road.Select((p, i) => i < road.Length - 1 ? (road[i], road[i + 1]) : (p, p)).Select(seg => { var ab = seg.Item2 - seg.Item1; float t = ab.sqrMagnitude < 1e-3f ? 0 : Mathf.Clamp01(Vector2.Dot(c - seg.Item1, ab) / ab.sqrMagnitude); return seg.Item1 + ab * t; }).OrderBy(q => Vector2.Distance(q, c)).First();
        var dir = nearestRoad - c; float yaw = Mathf.Round(Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg / 90f) * 90f;
        var q2 = Quaternion.Euler(0, yaw, 0); var o2 = q2 * off;
        Place("ModularVillageKit/Prefabs/Structure/Houses/WoodenCanopy_4Posts", c - new Vector2(o2.x, o2.z), yaw, S, gW, 0, false);
        foreach (var (o, pf) in new[]{ (new Vector2(-4, -4), "ModularVillageKit/Prefabs/Props/Containers/Crates/CrateRect"), (new Vector2(4, -3), "ModularVillageKit/Prefabs/Props/Containers/Barrels/Barrel"), (new Vector2(-3, 4), "ModularVillageKit/Prefabs/Props/Containers/Sacks/SackClosed"), (new Vector2(4, 4), "ModularVillageKit/Prefabs/Props/Furniture/Tables/Table") })
          Place(pf, c + o, Rnd(0, 360), S, gW, 0, false);
        Place("Shared/Prefabs/Fire/FirewoodStack_Unlit", c + new Vector2(14, 0), 0, S, gW, 0, false);
        Place("Shared/Prefabs/Fire/FirewoodStack_Unlit", c + new Vector2(14, 5), 40, S, gW, 0, false);
        Place("ModularVillageKit/Prefabs/Props/Containers/Crates/CrateSquare", c + new Vector2(-14, 2), 15, S, gW, 0, false);
        Log.AppendLine($"workshop at {c} yaw={yaw} (trees cleared {tb - D.treeInstanceCount})");
      } else Log.AppendLine("workshop: no valid spot found");
    }
    Undo.CollapseUndoOperations(undoGroup); EditorSceneManager.MarkSceneDirty(root.scene); T.Flush();
    foreach (Transform g in root.transform) Log.AppendLine($"  {g.name}: {g.childCount}");
    return Log.ToString();
  }
}

// ============ Row swap (Dec 2026): H07<->H01, H05<->H02 so every door faces the iso camera ============
public static partial class VillageBuilder {
  static readonly Dictionary<string, string> SwapOld = new() { {"H07","House_07"}, {"H05","House_05"}, {"H01","House_01"}, {"H02","House_02"} };
  class NH { public VillagePlanner.Item it; public Bounds lb; public float yaw; public Vector2[] poly; public float target; public Vector2 door, F; public List<Vector2[]> path = new(); }

  static void InitTerrain() { T = Terrain.activeTerrain; D = T.terrainData; Holes = D.GetHoles(0, 0, D.holesResolution, D.holesResolution); }
  static Vector2 NearestOn(Vector2[] line, Vector2 p) { Vector2 best = line[0]; float bd = 1e9f; for (int i = 0; i < line.Length - 1; i++) { var a = line[i]; var ab = line[i + 1] - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude); var q = a + ab * t; float d = Vector2.Distance(p, q); if (d < bd) { bd = d; best = q; } } return best; }
  static float RoadZAt(float x) { var r = VillagePlanner.Road; for (int i = 0; i < r.Length - 1; i++) if (x >= r[i].x && x <= r[i + 1].x) return Mathf.Lerp(r[i].y, r[i + 1].y, (x - r[i].x) / (r[i + 1].x - r[i].x)); return r[0].y; }

  static List<NH> PlanSwap() {
    var list = new List<NH>();
    foreach (var it in VillagePlanner.Buildings().Where(i => SwapOld.ContainsKey(i.label))) {
      var src = VillagePlanner.Load(it.prefab); var lb = VillagePlanner.LocalBounds(src); float yaw = VillagePlanner.YawFor(it);
      var nh = new NH { it = it, lb = lb, yaw = yaw, poly = VillagePlanner.Corners(it, lb, yaw) };
      var hs = new List<float>(); var pl = nh.poly;
      for (float x = pl.Min(p => p.x); x <= pl.Max(p => p.x); x += 2) for (float z = pl.Min(p => p.y); z <= pl.Max(p => p.y); z += 2) if (VillagePlanner.InPoly(new(x, z), pl)) hs.Add(H(new(x, z)));
      hs.Sort(); nh.target = hs.Count > 0 ? hs[hs.Count / 2] : 0;
      var q = Quaternion.Euler(0, yaw, 0); var pv = VillagePlanner.PivotFor(it, lb, yaw);
      var fw = q * VillagePlanner.FrontOf(it.prefab); nh.F = new Vector2(fw.x, fw.z).normalized;
      var steps = src.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("DoorStep")).Select(t => { var w = pv + q * (t.position * S); return new Vector2(w.x, w.z); }).ToList();
      float maxF = steps.Max(s => Vector2.Dot(s - it.c, nh.F));
      nh.door = steps.Where(s => Vector2.Dot(s - it.c, nh.F) > maxF - 1f).OrderBy(s => VillagePlanner.DistToRoad(s)).First();
      var start = nh.door + nh.F * 3f; float edge = pl.Max(c => Vector2.Dot(c - nh.door, nh.F));
      if (it.label == "H07") nh.path.Add(new[]{ start, NearestOn(VillagePlanner.Trail, start) });                // south door -> trail around the river head
      else if (Mathf.Abs(nh.F.y) > 0.7f) nh.path.Add(new[]{ start, new Vector2(start.x, RoadZAt(start.x)) });  // south door straight down to the road
      else { var elbow = nh.door + nh.F * (edge + 10f); nh.path.Add(new[]{ start, elbow }); nh.path.Add(new[]{ elbow, new Vector2(elbow.x, RoadZAt(elbow.x)) }); } // west door, then north to the road
      list.Add(nh);
    }
    return list;
  }

  public static string SwapDryRun() {
    InitTerrain(); var sb = new StringBuilder(); var plan = PlanSwap();
    var others = VillagePlanner.Buildings().Where(i => !SwapOld.ContainsKey(i.label)).Select(i => (i.label, VillagePlanner.Corners(i, VillagePlanner.LocalBounds(VillagePlanner.Load(i.prefab)), VillagePlanner.YawFor(i)))).ToList();
    var trees = D.treeInstances.Select(ti => new Vector2(ti.position.x * D.size.x, ti.position.z * D.size.z)).ToArray();
    var root = GameObject.Find("Village").transform;
    foreach (var nh in plan) {
      var pl = nh.poly; float mn = 999, mx = -999; int holes = 0;
      var big = VillagePlanner.Corners(nh.it, nh.lb, nh.yaw, 8f);
      for (float x = big.Min(p => p.x); x <= big.Max(p => p.x); x += 2) for (float z = big.Min(p => p.y); z <= big.Max(p => p.y); z += 2) { var p = new Vector2(x, z); if (!VillagePlanner.InPoly(p, big)) continue; if (Hole(x, z)) holes++; if (VillagePlanner.InPoly(p, pl)) { float h = H(p); mn = Mathf.Min(mn, h); mx = Mathf.Max(mx, h); } }
      int pathHoles = 0; foreach (var s in nh.path) for (float t = 0; t <= 1; t += 0.02f) { var p = Vector2.Lerp(s[0], s[1], t); if (NearHole(p, 5)) pathHoles++; }
      sb.AppendLine($"{nh.it.label} {nh.it.prefab.Split('/').Last()} yaw={nh.yaw:F0} x[{pl.Min(p => p.x):F0},{pl.Max(p => p.x):F0}] z[{pl.Min(p => p.y):F0},{pl.Max(p => p.y):F0}] height {mn:F1}..{mx:F1} holes(8m)={holes} trees={trees.Count(t => VillagePlanner.InPoly(t, VillagePlanner.Corners(nh.it, nh.lb, nh.yaw, 4f)))} door={nh.door:F0} F={nh.F:F0} path={string.Join(" -> ", nh.path.Select(s => s[0].ToString("F0")).Append(nh.path.Last()[1].ToString("F0")))} pathNearRiver={pathHoles}");
      foreach (var o in others) if (o.Item2.Any(c => VillagePlanner.InPoly(c, pl)) || pl.Any(c => VillagePlanner.InPoly(c, o.Item2))) sb.AppendLine($"   OVERLAP with {o.label}");
      foreach (var g in new[]{ "Market", "Plaza", "Workshop", "CampfireSpot", "Lighting" }) foreach (Transform c in root.Find(g)) {
        var p = V2(c.position); if (VillagePlanner.InPoly(p, VillagePlanner.Corners(nh.it, nh.lb, nh.yaw, 3f))) sb.AppendLine($"   conflicts with {g}/{c.name} at {p:F0}");
        foreach (var s in nh.path) if (DistSeg(p, s[0], s[1]) < 6f) sb.AppendLine($"   path passes {g}/{c.name} at {p:F0}");
      }
      if (pl.Min(p => p.y) < 209.9f && pl.Max(p => p.y) > 209.9f) sb.AppendLine($"   crosses the Fog curtain (z=209.9); door z={nh.door.y:F0}");
    }
    for (int i = 0; i < plan.Count; i++) for (int j = i + 1; j < plan.Count; j++) if (plan[i].poly.Any(c => VillagePlanner.InPoly(c, plan[j].poly)) || plan[j].poly.Any(c => VillagePlanner.InPoly(c, plan[i].poly))) sb.AppendLine($"OVERLAP {plan[i].it.label} x {plan[j].it.label}");
    // overlay onto the earlier top-down shot (x0=330, z0=0, 2px per m)
    var png = "C:/Users/ASUS/AppData/Local/Temp/claude/s/057156044856/scratchpad/top.png"; var tex = new Texture2D(2, 2); tex.LoadImage(System.IO.File.ReadAllBytes(png));
    void Px(float x, float z, Color c) { int ix = (int)((x - 330) * 2), iz = (int)(z * 2); if (ix >= 0 && iz >= 0 && ix < tex.width && iz < tex.height) tex.SetPixel(ix, iz, c); }
    void Ln(Vector2 a, Vector2 b, Color c, float w) { float len = Mathf.Max(0.1f, Vector2.Distance(a, b)); for (float s = 0; s <= len; s += 0.25f) { var p = Vector2.Lerp(a, b, s / len); for (float dx = -w; dx <= w; dx += 0.5f) for (float dz = -w; dz <= w; dz += 0.5f) Px(p.x + dx, p.y + dz, c); } }
    foreach (var nh in plan) { for (int i = 0; i < 4; i++) Ln(nh.poly[i], nh.poly[(i + 1) % 4], Color.green, 0.6f); foreach (var s in nh.path) Ln(s[0], s[1], Color.yellow, 1f); Ln(nh.door, nh.door + nh.F * 12, Color.red, 1.2f); }
    tex.Apply(); System.IO.File.WriteAllBytes(png.Replace("top.png", "swap_plan.png"), tex.EncodeToPNG());
    return sb.ToString();
  }
}

public static partial class VillageBuilder {
  public static string SwapApply() {
    Log = new StringBuilder(); R = new System.Random(777); Blocked.Clear(); PathSegs.Clear(); InitTerrain();
    var root = GameObject.Find("Village").transform; var gB = root.Find("Buildings"); var gP = root.Find("Props"); var gN = root.Find("Nature"); var gL = root.Find("Lighting"); var gM = root.Find("Market");
    if (gB.Find("House_01") == null || gB.Find("House_01").position.z < 150) return "ABORT: rows already swapped?";
    Undo.IncrementCurrentGroup(); int ug = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Swap village rows");
    Undo.RegisterCompleteObjectUndo(D, "Swap village rows terrain");
    var plan = PlanSwap();

    // 1) old dressing (props/flowers/bushes/lamp) whose nearest house is one being moved, then the houses
    var houses = gB.Cast<Transform>().ToList();
    Vector2[] Box(Transform h) { var rs = h.GetComponentsInChildren<Renderer>(); var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return new[]{ new Vector2(b.min.x, b.min.z), new Vector2(b.max.x, b.min.z), new Vector2(b.max.x, b.max.z), new Vector2(b.min.x, b.max.z) }; }
    var boxes = houses.ToDictionary(h => h, Box);
    float DB(Vector2 p, Vector2[] bx) => VillagePlanner.InPoly(p, bx) ? 0 : DistPolyEdge(p, bx);
    var old = houses.Where(h => SwapOld.Values.Contains(h.name)).ToList();
    int del = 0;
    foreach (var g in new[]{ gP, gN, gL }) foreach (Transform c in g.Cast<Transform>().ToArray()) {
      var p = V2(c.position); var near = houses.OrderBy(h => DB(p, boxes[h])).First();
      if (old.Contains(near) && DB(p, boxes[near]) < 16f) { Undo.DestroyObjectImmediate(c.gameObject); del++; }
    }
    foreach (var h in old) Undo.DestroyObjectImmediate(h.gameObject);
    // market props standing in a new footprint or on a new path
    int mdel = 0;
    foreach (Transform c in gM.Cast<Transform>().ToArray()) {
      if (c.name.StartsWith("MarketStall")) continue; var p = V2(c.position);
      if (plan.Any(nh => VillagePlanner.InPoly(p, VillagePlanner.Corners(nh.it, nh.lb, nh.yaw, 3f)) || nh.path.Any(s => DistSeg(p, s[0], s[1]) < 6f))) { Undo.DestroyObjectImmediate(c.gameObject); mdel++; }
    }
    Log.AppendLine($"removed: {old.Count} houses, {del} props/nature/lamps around them, {mdel} market props in the way");

    // 2) blocked areas for new dressing
    foreach (var it in VillagePlanner.Buildings()) { var lb = VillagePlanner.LocalBounds(VillagePlanner.Load(it.prefab)); Blocked.Add(VillagePlanner.Corners(it, lb, VillagePlanner.YawFor(it), 1.5f)); }
    var plaza = VillagePlanner.Plaza; Blocked.Add(new[]{ plaza + new Vector2(-8, -7), plaza + new Vector2(8, -7), plaza + new Vector2(8, 7), plaza + new Vector2(-8, 7) });
    foreach (var g in new[]{ "Workshop", "CampfireSpot" }) foreach (Transform c in root.Find(g)) { var p = V2(c.position); Blocked.Add(new[]{ p + new Vector2(-5, -5), p + new Vector2(5, -5), p + new Vector2(5, 5), p + new Vector2(-5, 5) }); }
    foreach (var nh in plan) PathSegs.AddRange(nh.path);

    // 3) flatten under the new footprints
    int res = D.heightmapResolution; var heights = D.GetHeights(0, 0, res, res); const float blend = 10f;
    foreach (var f in plan) {
      var polyM = VillagePlanner.Corners(f.it, f.lb, f.yaw, blend);
      int x0 = Mathf.Max(0, (int)(polyM.Min(p => p.x) / D.size.x * (res - 1))), x1 = Mathf.Min(res - 1, (int)(polyM.Max(p => p.x) / D.size.x * (res - 1)) + 1);
      int z0 = Mathf.Max(0, (int)(polyM.Min(p => p.y) / D.size.z * (res - 1))), z1 = Mathf.Min(res - 1, (int)(polyM.Max(p => p.y) / D.size.z * (res - 1)) + 1);
      float tn = (f.target - T.transform.position.y) / D.size.y;
      for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) {
        var w = new Vector2(x / (float)(res - 1) * D.size.x, z / (float)(res - 1) * D.size.z);
        if (VillagePlanner.InPoly(w, f.poly)) heights[z, x] = tn;
        else if (VillagePlanner.InPoly(w, polyM)) { float t = Mathf.SmoothStep(0, 1, DistPolyEdge(w, f.poly) / blend); heights[z, x] = Mathf.Lerp(tn, heights[z, x], t); }
      }
    }
    D.SetHeights(0, 0, heights);

    // 4) the houses
    foreach (var f in plan) {
      var go = (GameObject)PrefabUtility.InstantiatePrefab(VillagePlanner.Load(f.it.prefab), gB);
      var pv = VillagePlanner.PivotFor(f.it, f.lb, f.yaw);
      go.transform.SetPositionAndRotation(new Vector3(pv.x, f.target, pv.z), Quaternion.Euler(0, f.yaw, 0)); go.transform.localScale = Vector3.one * S;
      Undo.RegisterCreatedObjectUndo(go, "Swap village rows");
      Log.AppendLine($"placed {f.it.label} {go.name} at {go.transform.position:F1} yaw={f.yaw:F0}, door {f.door:F0} facing {(f.F.y < -0.7f ? "south" : "west")}");
    }

    // 5) paint the new door paths
    int aw = D.alphamapWidth, ah = D.alphamapHeight, layers = D.alphamapLayers; var am = D.GetAlphamaps(0, 0, aw, ah);
    var mix = new float[layers]; float[] want = { 0.10f, 0.35f, 0.10f, 0.45f, 0f }; for (int l = 0; l < layers && l < want.Length; l++) mix[l] = want[l];
    for (int z = 0; z < ah; z++) for (int x = 0; x < aw; x++) {
      var w = new Vector2((x + 0.5f) / aw * D.size.x, (z + 0.5f) / ah * D.size.z); float k = 0;
      foreach (var s in PathSegs) k = Mathf.Max(k, 1 - Mathf.Clamp01((DistSeg(w, s[0], s[1]) - 4f) / 2.5f));
      if (k <= 0) continue;
      float sum = 0; for (int l = 0; l < layers; l++) { am[z, x, l] = Mathf.Lerp(am[z, x, l], mix[l], k); sum += am[z, x, l]; }
      for (int l = 0; l < layers; l++) am[z, x, l] /= Mathf.Max(sum, 1e-4f);
    }
    D.SetAlphamaps(0, 0, am);

    // 6) trees and grass out of the footprints and paths
    bool Clear(Vector2 w, float extra) => plan.Any(f => VillagePlanner.InPoly(w, f.poly) || DistPolyEdge(w, f.poly) < extra) || PathSegs.Any(s => DistSeg(w, s[0], s[1]) < 5f);
    int tb = D.treeInstanceCount; D.treeInstances = D.treeInstances.Where(ti => !Clear(new Vector2(ti.position.x * D.size.x, ti.position.z * D.size.z), 4f)).ToArray();
    int dw = D.detailWidth, dh = D.detailHeight, cleared = 0; var mask = new bool[dh, dw];
    for (int z = 0; z < dh; z++) for (int x = 0; x < dw; x++) mask[z, x] = Clear(new Vector2((x + 0.5f) / dw * D.size.x, (z + 0.5f) / dh * D.size.z), 1.5f);
    for (int l = 0; l < D.detailPrototypes.Length; l++) { var layer = D.GetDetailLayer(0, 0, dw, dh, l); for (int z = 0; z < dh; z++) for (int x = 0; x < dw; x++) if (mask[z, x] && layer[z, x] != 0) { layer[z, x] = 0; cleared++; } D.SetDetailLayer(0, 0, l, layer); }
    Log.AppendLine($"trees removed {tb - D.treeInstanceCount} (left {D.treeInstanceCount}), grass cells cleared {cleared}");

    // 7) front-of-house dressing at the new doors
    var flowers = new[]{ "NaturePack/Prefabs/Flowers/Flower_01_Red", "NaturePack/Prefabs/Flowers/Flower_01_White", "NaturePack/Prefabs/Flowers/Flower_01_Yellow", "NaturePack/Prefabs/Flowers/Flower_02_Red", "NaturePack/Prefabs/Flowers/Flower_02_Yellow", "Shared/Prefabs/Nature/Flowers/FlowerClump_White" };
    var bushes = Enumerable.Range(1, 7).Select(i => $"NaturePack/Prefabs/Bushes/Bush_0{i}").ToArray();
    int placed = 0; void Cnt(GameObject g) { if (g) placed++; }
    foreach (var f in plan) {
      var door = f.door; var F = f.F; var Tn = new Vector2(F.y, -F.x); var poly = f.poly;
      float edge = poly.Max(c => Vector2.Dot(c - door, F)), back = poly.Min(c => Vector2.Dot(c - door, F));
      float minT = poly.Min(c => Vector2.Dot(c - door, Tn)), maxT = poly.Max(c => Vector2.Dot(c - door, Tn));
      var front0 = door + F * (edge + 3.5f); float fYaw = Mathf.Atan2(F.x, F.y) * Mathf.Rad2Deg;
      Cnt(Place("ModularVillageKit/Prefabs/Props/Village_Nature/FlowerVases/FlowerPlanter_Flowers", front0 + Tn * 9f, fYaw + 90, S, gP));
      Cnt(Place("ModularVillageKit/Prefabs/Props/Village_Nature/FlowerVases/FlowerPlanter_Flowers", front0 - Tn * 9f, fYaw + 90, S, gP));
      var corner = door + F * (edge + 5f) + Tn * (maxT - 7f);
      Cnt(Place("ModularVillageKit/Prefabs/Props/Containers/Barrels/Barrel", corner, Rnd(0, 360), S, gP));
      Cnt(Place("ModularVillageKit/Prefabs/Props/Containers/Barrels/Barrel", corner - Tn * 5.5f, Rnd(0, 360), S, gP));
      Cnt(Place("ModularVillageKit/Prefabs/Props/Containers/Crates/CrateSquare", corner + F * 5.5f - Tn * 2f, Rnd(0, 360), S, gP));
      Cnt(Place("ModularVillageKit/Prefabs/Props/Furniture/Seats/Bench", door + F * (edge + 6f) + Tn * (minT + 12f), fYaw, S, gP));
      for (float u = minT + 3; u <= maxT - 3; u += Rnd(5, 8)) { if (Mathf.Abs(u) < 7) continue; Cnt(Place(flowers[R.Next(flowers.Length)], door + F * (edge + Rnd(1.5f, 3f)) + Tn * u, Rnd(0, 360), S * Rnd(0.8f, 1.2f), gN)); }
      var mid = door + F * ((edge + back) * 0.5f) + Tn * ((minT + maxT) * 0.5f);
      foreach (var c in new[]{ door + F * back + Tn * minT, door + F * back + Tn * maxT, door + F * back + Tn * ((minT + maxT) * 0.5f) }) { var outward = (c - mid).normalized; Cnt(Place(bushes[R.Next(bushes.Length)], c + outward * 7f, Rnd(0, 360), Rnd(1.0f, 1.35f), gN)); }
      // a lamp beside every door so it reads at night too
      var lp = door + F * (edge + 8f) + Tn * (maxT > 14 ? 13f : -13f); var ld = (door + F * (edge + 8f)) - lp;
      Cnt(Place("ModularVillageKit/Prefabs/Props/LightningSources/OilLamp_GroundPost_1Arm", lp, Mathf.Atan2(ld.x, ld.y) * Mathf.Rad2Deg + 90f, S, gL));
      if (f.it.label == "H07") Cnt(Place("NaturePack/Prefabs/Effects/VFX_Leaves_PinkGreen_Fall", door + F * 15f, 0, S, gN, 25f, false));
    }
    Log.AppendLine("new dressing placed: " + placed);
    Undo.CollapseUndoOperations(ug); EditorSceneManager.MarkSceneDirty(root.gameObject.scene); T.Flush();
    foreach (Transform g in root) Log.AppendLine($"  {g.name}: {g.childCount}");
    return Log.ToString();
  }
}
