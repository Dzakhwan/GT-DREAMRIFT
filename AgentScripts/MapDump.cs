using UnityEngine;
public static class MapDump {
  public static string Run(string file) {
    var t = Terrain.activeTerrain; var d = t.terrainData; int w=d.alphamapWidth, h=d.alphamapHeight;
    var a = d.GetAlphamaps(0,0,w,h);
    Color[] lc = { new Color(0.35f,0.6f,0.2f), new Color(0.4f,0.25f,0.6f), new Color(0.8f,0.6f,0.4f), new Color(0.5f,0.5f,0.5f) };
    var tex = new Texture2D(w,h);
    for(int y=0;y<h;y++) for(int x=0;x<w;x++){ Color c=Color.black; for(int l=0;l<4;l++) c+=lc[l]*a[y,x,l]; float sh = 0.6f+0.4f*(d.GetInterpolatedHeight((x+.5f)/w,(y+.5f)/h)/d.size.y*1.8f); tex.SetPixel(x,y,c*sh); }
    foreach (var ti in d.treeInstances){ int x=(int)(ti.position.x*w), y=(int)(ti.position.z*h); for(int i=-1;i<=1;i++)for(int j=-1;j<=1;j++) tex.SetPixel(x+i,y+j,new Color(0,0.3f,0.1f)); }
    var rp = GameObject.Find("Scenery/Decor_Rocks").transform;
    foreach (Transform r in rp){ int x=(int)(r.position.x/d.size.x*w), y=(int)(r.position.z/d.size.z*h); for(int i=-1;i<=1;i++)for(int j=-1;j<=1;j++) tex.SetPixel(x+i,y+j,Color.white); }
    var p = GameObject.Find("PlayerArmature").transform.position; for(int i=-3;i<=3;i++)for(int j=-3;j<=3;j++) tex.SetPixel((int)(p.x/d.size.x*w)+i,(int)(p.z/d.size.z*h)+j,Color.red);
    tex.Apply(); System.IO.File.WriteAllBytes(file, tex.EncodeToPNG()); Object.DestroyImmediate(tex); return file;
  }
}
