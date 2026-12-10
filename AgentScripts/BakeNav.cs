using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using Unity.AI.Navigation;
using Unity.AI.Navigation.Editor;
public static class BakeNav {
  public static async Task<string> Run() {
    var s = Object.FindFirstObjectByType<NavMeshSurface>();
    NavMeshAssetManager.instance.StartBakingSurfaces(new Object[]{ s });
    var t0 = EditorApplication.timeSinceStartup;
    while (NavMeshAssetManager.instance.IsSurfaceBaking(s) && EditorApplication.timeSinceStartup - t0 < 240) await Task.Delay(500);
    var tri = UnityEngine.AI.NavMesh.CalculateTriangulation();
    return $"baking={NavMeshAssetManager.instance.IsSurfaceBaking(s)} data={AssetDatabase.GetAssetPath(s.navMeshData)} verts={tri.vertices.Length} secs={(EditorApplication.timeSinceStartup - t0):F1}";
  }
}
