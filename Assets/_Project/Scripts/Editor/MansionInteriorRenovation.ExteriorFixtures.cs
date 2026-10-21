#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ProjectHollywood.Editor
{
 // Authored estate fixtures. Every mesh is built around its own pivot (centre of footprint at ground
 // level unless noted) in metres, with bevelled edges and metric UVs.
 public static partial class MansionInteriorRenovation
 {
  // Pool shell around its centre: sloped floor (shallow south, deep north), glass-mosaic waterline band,
  // tiled walls and a corner entry stair. Submesh 0 = waterline band, 1 = pool tile.
  static Mesh PoolShell(float w,float l,float shallow,float deep,Vector3 worldCentre)
  {
   return ExtMesh($"PoolShell_{w:F2}_{l:F2}_{shallow:F2}_{deep:F2}",()=>
   {
    var band=new MeshBuild();var tile=new MeshBuild();float hx=w/2,hz=l/2,bandDepth=.22f;
    float Depth(float z)=>-Mathf.Lerp(shallow,deep,Mathf.SmoothStep(0,1,(z+hz)/l));
    Vector2 WallUv(float along,float y,float span)=>new Vector2(along/span,y/span);
    // Walls: four sides, subdivided every metre so the long walls follow the sloping floor.
    void Wall(Vector3 a,Vector3 b,Vector3 inward)
    {
     float len=Vector3.Distance(a,b);int steps=Mathf.Max(1,Mathf.CeilToInt(len));
     for(int i=0;i<steps;i++)
     {
      var p0=Vector3.Lerp(a,b,(float)i/steps);var p1=Vector3.Lerp(a,b,(float)(i+1)/steps);float u0=len*i/steps,u1=len*(i+1)/steps;
      float d0=Depth(p0.z),d1=Depth(p1.z);
      int s=band.v.Count;band.Add(new Vector3(p0.x,0,p0.z),inward,WallUv(u0,0,.2f));band.Add(new Vector3(p1.x,0,p1.z),inward,WallUv(u1,0,.2f));band.Add(new Vector3(p1.x,-bandDepth,p1.z),inward,WallUv(u1,-bandDepth,.2f));band.Add(new Vector3(p0.x,-bandDepth,p0.z),inward,WallUv(u0,-bandDepth,.2f));band.Quad(s,s+1,s+2,s+3);
      s=tile.v.Count;tile.Add(new Vector3(p0.x,-bandDepth,p0.z),inward,WallUv(u0,-bandDepth,.5f));tile.Add(new Vector3(p1.x,-bandDepth,p1.z),inward,WallUv(u1,-bandDepth,.5f));tile.Add(new Vector3(p1.x,d1,p1.z),inward,WallUv(u1,d1,.5f));tile.Add(new Vector3(p0.x,d0,p0.z),inward,WallUv(u0,d0,.5f));tile.Quad(s,s+1,s+2,s+3);
     }
    }
    Wall(new Vector3(-hx,0,-hz),new Vector3(hx,0,-hz),Vector3.forward);Wall(new Vector3(hx,0,hz),new Vector3(-hx,0,hz),Vector3.back);
    Wall(new Vector3(hx,0,-hz),new Vector3(hx,0,hz),Vector3.left);Wall(new Vector3(-hx,0,hz),new Vector3(-hx,0,-hz),Vector3.right);
    int nz=Mathf.CeilToInt(l),nx=Mathf.CeilToInt(w);int f0=tile.v.Count;
    for(int j=0;j<=nz;j++)for(int i=0;i<=nx;i++){float x=-hx+w*i/nx,z=-hz+l*j/nz;tile.Add(new Vector3(x,Depth(z),z),Vector3.up,new Vector2((x+worldCentre.x)/.5f,(z+worldCentre.z)/.5f));}
    for(int j=0;j<nz;j++)for(int i=0;i<nx;i++){int a=f0+j*(nx+1)+i;tile.Quad(a,a+1,a+nx+2,a+nx+1);}
    // Entry stair in the south-west corner: three treads stepping down into the shallow end.
    var rule=new UvRule(.5f,1,0);
    for(int k=0;k<3;k++){float top=-.3f*(k+1)+.02f,depth=.45f*(3-k);float bottom=-shallow-.02f;Box(tile,new Vector3(2.4f,top-bottom,depth),new Vector3(-hx+1.2f,(top+bottom)/2,-hz+depth/2),.02f,rule);}
    var m=Combine(band,tile);m.RecalculateNormals();return m;
   });
  }
  static Mesh WaterPlane(string key,float w,float l,Vector3 worldCentre,float span=3)
  {
   return ExtMesh("Water_"+key,()=>
   {
    var b=new MeshBuild();int nx=Mathf.Max(1,Mathf.CeilToInt(w/2)),nz=Mathf.Max(1,Mathf.CeilToInt(l/2));
    for(int j=0;j<=nz;j++)for(int i=0;i<=nx;i++){float x=-w/2+w*i/nx,z=-l/2+l*j/nz;b.Add(new Vector3(x,0,z),Vector3.up,new Vector2((x+worldCentre.x)/span,(z+worldCentre.z)/span));}
    for(int j=0;j<nz;j++)for(int i=0;i<nx;i++){int a=j*(nx+1)+i;b.Quad(a,a+1,a+nx+2,a+nx+1);}
    return b.ToMesh();
   });
  }
  // A falling water sheet: `width` wide, from `top` down to `bottom`, bowing outward by `bow` (local +z).
  static Mesh FallSheet(float width,float top,float bottom,float bow)
  {
   return ExtMesh($"Fall_{width:F2}_{top:F2}_{bottom:F2}_{bow:F2}",()=>
   {
    var b=new MeshBuild();const int nx=10,ny=12;
    for(int j=0;j<=ny;j++)for(int i=0;i<=nx;i++)
    {
     float t=(float)j/ny,x=-width/2+width*i/nx,y=Mathf.Lerp(top,bottom,t);float z=bow*Mathf.Sqrt(t)+.03f*Mathf.Sin(x*7+t*5);
     b.Add(new Vector3(x,y,z),new Vector3(0,.25f,1).normalized,new Vector2((float)i/nx,t*(top-bottom)/2.2f));
    }
    for(int j=0;j<ny;j++)for(int i=0;i<nx;i++){int a=j*(nx+1)+i;b.Quad(a,a+1,a+nx+2,a+nx+1);}
    var m=b.ToMesh();m.RecalculateNormals();return m;
   });
  }
  // Raised spa: stone-clad drum with bullnose rim, tiled shell with a bench, and a spillover sheet on +z.
  static (Mesh body,Mesh shell,Mesh water,Mesh spill) Spa(float r,float rim)
  {
   var stone=new UvRule(1.2f,1,0);var tile=new UvRule(.5f,1,0);
   var body=Lathe($"SpaBody_{r:F2}",new[]{new Vector2(r,-.02f),new Vector2(r,rim-.04f),new Vector2(r,rim-.04f),new Vector2(r+.06f,rim-.01f),new Vector2(r+.06f,rim+.04f),new Vector2(r+.06f,rim+.04f),new Vector2(r-.3f,rim+.04f),new Vector2(r-.3f,rim+.04f),new Vector2(r-.32f,rim)},64,stone);
   float ir=r-.32f;
   var shell=Lathe($"SpaShell_{r:F2}",new[]{new Vector2(ir,rim),new Vector2(ir,.02f),new Vector2(ir,.02f),new Vector2(ir-.36f,.02f),new Vector2(ir-.36f,.02f),new Vector2(ir-.36f,-.38f),new Vector2(ir-.36f,-.38f),new Vector2(0,-.38f)},64,tile);
   var water=Lathe($"SpaWater_{r:F2}",new[]{new Vector2(ir,rim-.05f),new Vector2(0,rim-.05f)},64,new UvRule(1.5f,1,0));
   var spill=ExtMesh($"SpaSpill_{r:F2}_{rim:F2}",()=>
   {
    var b=new MeshBuild();const int na=12,ny=8;
    for(int j=0;j<=ny;j++)for(int i=0;i<=na;i++)
    {
     float t=(float)j/ny,a=Mathf.Lerp(62,118,(float)i/na)*Mathf.Deg2Rad;float rad=r+.08f+.22f*t*t,y=Mathf.Lerp(rim+.03f,-.08f,t);
     var dir=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));b.Add(dir*rad+Vector3.up*y,(dir+Vector3.up*.3f).normalized,new Vector2((float)i/na,t*.5f));
    }
    for(int j=0;j<ny;j++)for(int i=0;i<na;i++){int a=j*(na+1)+i;b.Quad(a,a+1,a+na+2,a+na+1);}
    var m=b.ToMesh();m.RecalculateNormals();return m;
   });
   return (body,shell,water,spill);
  }
  // Tiered limestone fountain. Returns stone body, water discs and falling curtains.
  static (Mesh stone,Mesh water,Mesh falls) Fountain(float r)
  {
   var rule=new UvRule(1.2f,1,0);
   var basin=new[]{new Vector2(r,0),new Vector2(r,.42f),new Vector2(r,.42f),new Vector2(r+.12f,.45f),new Vector2(r+.12f,.53f),new Vector2(r+.12f,.53f),new Vector2(r-.2f,.53f),new Vector2(r-.2f,.53f),new Vector2(r-.22f,.49f),new Vector2(r-.22f,.06f),new Vector2(r-.22f,.06f),new Vector2(.48f,.06f),
    new Vector2(.48f,.06f),new Vector2(.48f,.18f),new Vector2(.34f,.28f),new Vector2(.24f,.55f),new Vector2(.2f,.9f),new Vector2(.28f,1.0f),new Vector2(.28f,1.0f),new Vector2(1.08f,1.14f),new Vector2(1.14f,1.21f),new Vector2(1.14f,1.21f),new Vector2(1.04f,1.22f),new Vector2(1.04f,1.22f),new Vector2(.2f,1.12f),
    new Vector2(.14f,1.24f),new Vector2(.11f,1.75f),new Vector2(.18f,1.84f),new Vector2(.18f,1.84f),new Vector2(.58f,1.94f),new Vector2(.62f,2.0f),new Vector2(.62f,2.0f),new Vector2(.54f,2.01f),new Vector2(.54f,2.01f),new Vector2(.12f,1.95f),new Vector2(.1f,2.08f),new Vector2(.16f,2.16f),new Vector2(.12f,2.26f),new Vector2(0,2.3f)};
   var stone=Lathe($"Fountain_{r:F2}",basin,64,rule);
   var water=ExtMesh($"FountainWater_{r:F2}",()=>
   {
    var b=new MeshBuild();
    foreach(var (rad,y) in new[]{(r-.22f,.4f),(1.04f,1.18f),(.54f,1.98f)})
    {int c=b.Add(new Vector3(0,y,0),Vector3.up,new Vector2(.5f,.5f));int s=b.v.Count;for(int i=0;i<48;i++){float a=i*Mathf.PI*2/48;b.Add(new Vector3(Mathf.Cos(a)*rad,y,Mathf.Sin(a)*rad),Vector3.up,new Vector2(Mathf.Cos(a)*rad/1.5f,Mathf.Sin(a)*rad/1.5f));}for(int i=0;i<48;i++)b.Tri(c,s+i,s+(i+1)%48,Vector3.up);}
    return b.ToMesh();
   });
   var falls=ExtMesh($"FountainFalls_{r:F2}",()=>
   {
    var b=new MeshBuild();
    foreach(var (r0,y0,r1,y1) in new[]{(1.15f,1.2f,1.42f,.42f),(.63f,1.99f,.8f,1.2f)})
    {
     int s=b.v.Count;const int seg=48,ny=6;
     for(int j=0;j<=ny;j++)for(int i=0;i<=seg;i++){float t=(float)j/ny,a=i*Mathf.PI*2/seg;float rad=Mathf.Lerp(r0,r1,Mathf.Sqrt(t)),y=Mathf.Lerp(y0,y1,t);var d=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));b.Add(d*rad+Vector3.up*y,(d+Vector3.up*.2f).normalized,new Vector2(a*r0/1.2f,t));}
     for(int j=0;j<ny;j++)for(int i=0;i<seg;i++){int a=s+j*(seg+1)+i;b.Quad(a,a+1,a+seg+2,a+seg+1);}
    }
    var m=b.ToMesh();m.RecalculateNormals();return m;
   });
   return (stone,water,falls);
  }
  // Chaise longue along local +x (backrest at -x): teak platform, flat and raised cushions. Submeshes teak, cushion.
  static Mesh Lounger()
  {
   return ExtMesh("Lounger_v1",()=>
   {
    var teak=new MeshBuild();var cushion=new MeshBuild();var wood=new UvRule(1,2,1);var fabric=new UvRule(.35f,1,2);
    Box(teak,new Vector3(2.0f,.26f,.72f),new Vector3(0,.19f,0),.012f,wood);
    foreach(float x in new[]{-.88f,.88f})foreach(float z in new[]{-.3f,.3f})Box(teak,new Vector3(.07f,.07f,.07f),new Vector3(x,.035f,z),.01f,wood);
    var back=Quaternion.Euler(0,0,-38);Box(teak,new Vector3(.78f,.04f,.7f),new Vector3(-.6f,.55f,0)+back*new Vector3(0,-.06f,0),.01f,wood,back);
    int s=cushion.v.Count;AddRoundedBox(cushion,new Vector3(1.3f,.1f,.66f),.04f,2,fabric,Vector3.zero,3,.012f,1);Xform(cushion,s,new Vector3(.32f,.37f,0),Quaternion.identity);
    s=cushion.v.Count;AddRoundedBox(cushion,new Vector3(.76f,.1f,.66f),.04f,2,fabric,Vector3.zero,3,.012f,1);Xform(cushion,s,new Vector3(-.6f,.57f,0),back);
    s=cushion.v.Count;AddRoundedBox(cushion,new Vector3(.18f,.14f,.5f),.06f,2,fabric,Vector3.zero,2,.01f,0);Xform(cushion,s,new Vector3(-.84f,.86f,0),back);
    var m=Combine(teak,cushion);return m;
   });
  }
  // Outdoor sofa along local x (length), facing +z. Submeshes teak, cushions, accent pillows.
  static Mesh OutdoorSofa(float length)
  {
   return ExtMesh($"OutdoorSofa_{length:F2}",()=>
   {
    var teak=new MeshBuild();var cushion=new MeshBuild();var accent=new MeshBuild();var wood=new UvRule(1,2,1);var fabric=new UvRule(.35f,1,2);
    Box(teak,new Vector3(length,.3f,.92f),new Vector3(0,.17f,0),.015f,wood);
    foreach(float x in new[]{-length/2+.08f,length/2-.08f})Box(teak,new Vector3(.16f,.62f,.92f),new Vector3(x,.31f,0),.02f,wood);
    Box(teak,new Vector3(length,.5f,.1f),new Vector3(0,.55f,-.41f),.015f,wood);
    int seats=Mathf.Max(2,Mathf.RoundToInt((length-.32f)/.8f));float sw=(length-.32f)/seats;
    for(int i=0;i<seats;i++)
    {
     float x=-length/2+.16f+sw*(i+.5f);int s=cushion.v.Count;AddRoundedBox(cushion,new Vector3(sw-.02f,.17f,.78f),.06f,2,fabric,Vector3.zero,3,.015f,1);Xform(cushion,s,new Vector3(x,.405f,.04f),Quaternion.identity);
     s=cushion.v.Count;AddRoundedBox(cushion,new Vector3(sw-.02f,.5f,.18f),.07f,2,fabric,Vector3.zero,3,.02f,2);Xform(cushion,s,new Vector3(x,.74f,-.28f),Quaternion.Euler(-8,0,0));
    }
    foreach(float x in new[]{-length/2+.42f,length/2-.42f}){int s=accent.v.Count;AddRoundedBox(accent,new Vector3(.44f,.42f,.13f),.06f,2,fabric,Vector3.zero,3,.03f,2);Xform(accent,s,new Vector3(x,.68f,-.14f),Quaternion.Euler(-14,x<0?12:-12,0));}
    return Combine(teak,cushion,accent);
   });
  }
  // Linear fire table: honed black granite body, dark glass burner bed and crossed flame cards.
  static (Mesh body,Mesh bed,Mesh flames) FireTable(float len,float depth)
  {
   var body=ExtMesh($"FireBody_{len:F2}_{depth:F2}",()=>{var b=new MeshBuild();Box(b,new Vector3(len,.38f,depth),new Vector3(0,.19f,0),.012f,new UvRule(1.2f,1,1));return b.ToMesh();});
   var bed=ExtMesh($"FireBed_{len:F2}_{depth:F2}",()=>{var b=new MeshBuild();Box(b,new Vector3(len-.4f,.025f,depth*.42f),new Vector3(0,.385f,0),.006f,new UvRule(.5f,1,0),null,1);return b.ToMesh();});
   var flames=ExtMesh($"Flames_v2_{len:F2}",()=>
   {
    var b=new MeshBuild();var rnd=new System.Random(7);int count=Mathf.RoundToInt(len/.12f);
    for(int i=0;i<count;i++)
    {
     float x=-len/2+.3f+(len-.6f)*i/(count-1),h=.36f+(float)rnd.NextDouble()*.24f,w=.14f+(float)rnd.NextDouble()*.05f;
     foreach(float yaw in new[]{0f,90f})
     {
      var q=Quaternion.Euler(0,yaw+(float)rnd.NextDouble()*20,0);int s=b.v.Count;var n=q*Vector3.forward;
      b.Add(q*new Vector3(-w/2,0,0)+new Vector3(x,.4f,0),n,new Vector2(0,0));b.Add(q*new Vector3(w/2,0,0)+new Vector3(x,.4f,0),n,new Vector2(1,0));
      b.Add(q*new Vector3(w/2,h,0)+new Vector3(x,.4f,0),n,new Vector2(1,1));b.Add(q*new Vector3(-w/2,h,0)+new Vector3(x,.4f,0),n,new Vector2(0,1));b.Quad(s,s+1,s+2,s+3);
     }
    }
    return b.ToMesh();
   });
   return (body,bed,flames);
  }
  // Black-steel pergola with an oak slat roof over a w x d footprint. Submeshes steel, teak.
  static Mesh Pergola(float w,float d,float h)
  {
   return ExtMesh($"Pergola_{w:F2}_{d:F2}_{h:F2}",()=>
   {
    var steel=new MeshBuild();var teak=new MeshBuild();var metal=new UvRule(1,1,0);var wood=new UvRule(1,2,1);
    foreach(float x in new[]{-w/2,w/2})foreach(float z in new[]{-d/2,d/2})Box(steel,new Vector3(.14f,h,.14f),new Vector3(x,h/2,z),.008f,metal);
    foreach(float z in new[]{-d/2,d/2})Box(steel,new Vector3(w+.14f,.24f,.14f),new Vector3(0,h-.12f,z),.008f,metal);
    foreach(float x in new[]{-w/2,w/2})Box(steel,new Vector3(.14f,.24f,d),new Vector3(x,h-.12f,0),.008f,metal);
    int slats=Mathf.RoundToInt(w/.3f);for(int i=0;i<=slats;i++)Box(teak,new Vector3(.06f,.16f,d+.4f),new Vector3(-w/2+w*i/slats,h+.08f,0),.008f,wood,null,1);
    return Combine(steel,teak);
   });
  }
  // Brick pier with limestone plinth and cap, crowned by a black lantern. Submeshes brick, stone, iron, glow.
  static Mesh Pier(float h,bool lantern)
  {
   return ExtMesh($"Pier_{h:F2}_{(lantern?1:0)}",()=>
   {
    var brick=new MeshBuild();var stone=new MeshBuild();var iron=new MeshBuild();var glow=new MeshBuild();
    Box(stone,new Vector3(.86f,.3f,.86f),new Vector3(0,.15f,0),.015f,new UvRule(1.2f,1,0));
    Box(brick,new Vector3(.72f,h-.42f,.72f),new Vector3(0,.3f+(h-.42f)/2,0),.006f,new UvRule(1.2f,1.31f,0),null,1);
    Box(stone,new Vector3(.88f,.12f,.88f),new Vector3(0,h-.06f,0),.02f,new UvRule(1.2f,1,0));
    Box(stone,new Vector3(.62f,.06f,.62f),new Vector3(0,h+.03f,0),.015f,new UvRule(1.2f,1,0));
    if(lantern)
    {
     float b0=h+.06f;Box(iron,new Vector3(.3f,.04f,.3f),new Vector3(0,b0+.02f,0),.008f,new UvRule(1,1,0));
     foreach(float x in new[]{-.13f,.13f})foreach(float z in new[]{-.13f,.13f})Box(iron,new Vector3(.03f,.44f,.03f),new Vector3(x,b0+.26f,z),.006f,new UvRule(1,1,0));
     Box(iron,new Vector3(.34f,.05f,.34f),new Vector3(0,b0+.5f,0),.01f,new UvRule(1,1,0));Box(iron,new Vector3(.18f,.08f,.18f),new Vector3(0,b0+.565f,0),.01f,new UvRule(1,1,0));
     Box(glow,new Vector3(.22f,.38f,.22f),new Vector3(0,b0+.25f,0),.01f,new UvRule(1,1,0),null,1);
    }
    return Combine(brick,stone,iron,glow);
   });
  }
  // Estate wall bay along local x: brick plinth wall, limestone coping, iron rails and pickets with spear tops.
  static Mesh WallBay(float len)
  {
   return ExtMesh($"WallBay_{len:F2}",()=>
   {
    var brick=new MeshBuild();var stone=new MeshBuild();var iron=new MeshBuild();var metal=new UvRule(1,1,0);
    Box(brick,new Vector3(len,1.0f,.4f),new Vector3(0,.5f,0),.006f,new UvRule(1.2f,1.31f,0),null,1);
    Box(stone,new Vector3(len,.08f,.5f),new Vector3(0,1.04f,0),.015f,new UvRule(1.2f,1,1));
    foreach(float y in new[]{1.2f,2.3f})Box(iron,new Vector3(len,.04f,.04f),new Vector3(0,y,0),.008f,metal,null,1);
    int n=Mathf.RoundToInt(len/.14f);
    for(int i=0;i<n;i++)
    {
     float x=-len/2+len*(i+.5f)/n;Box(iron,new Vector3(.022f,1.42f,.022f),new Vector3(x,1.79f,0),.006f,metal,null,1);
     Box(iron,new Vector3(.035f,.035f,.035f),new Vector3(x,2.52f,0),.004f,metal,Quaternion.Euler(45,0,45),1);
    }
    return Combine(brick,stone,iron);
   });
  }
  // Carriage lantern post (iron base, fluted pole, glazed lantern). Submeshes iron, glow.
  static Mesh LanternPost(float h)
  {
   return ExtMesh($"LanternPost_{h:F2}",()=>
   {
    var iron=new MeshBuild();var glow=new MeshBuild();var metal=new UvRule(1,1,0);
    var pole=Lathe($"LanternPole_{h:F2}",new[]{new Vector2(.17f,0),new Vector2(.17f,.22f),new Vector2(.17f,.22f),new Vector2(.12f,.3f),new Vector2(.07f,.42f),new Vector2(.055f,.5f),new Vector2(.05f,h-.12f),new Vector2(.08f,h-.06f),new Vector2(.08f,h)},24,metal);
    foreach(var(p,n,u) in Enumerable.Range(0,pole.vertexCount).Select(i=>(pole.vertices[i],pole.normals[i],pole.uv[i])))iron.Add(p,n,u);
    var tri=pole.triangles;for(int i=0;i<tri.Length;i+=3){iron.t.Add(tri[i]);iron.t.Add(tri[i+1]);iron.t.Add(tri[i+2]);}
    float y=h;Box(iron,new Vector3(.26f,.04f,.26f),new Vector3(0,y+.02f,0),.008f,metal);
    foreach(float x in new[]{-.15f,.15f})foreach(float z in new[]{-.15f,.15f})Box(iron,new Vector3(.03f,.5f,.03f),new Vector3(x,y+.29f,z),.006f,metal,null,1);
    Box(iron,new Vector3(.4f,.05f,.4f),new Vector3(0,y+.56f,0),.01f,metal);Box(iron,new Vector3(.24f,.1f,.24f),new Vector3(0,y+.635f,0),.01f,metal);Box(iron,new Vector3(.08f,.08f,.08f),new Vector3(0,y+.72f,0),.01f,metal);
    Box(glow,new Vector3(.26f,.44f,.26f),new Vector3(0,y+.28f,0),.01f,metal,null,1);
    return Combine(iron,glow);
   });
  }
  // Low LED path bollard and ground uplight. Submeshes iron, glow.
  static Mesh Bollard()
  {
   return ExtMesh("Bollard_v1",()=>
   {
    var iron=new MeshBuild();var glow=new MeshBuild();var metal=new UvRule(1,1,0);
    Box(iron,new Vector3(.14f,.5f,.14f),new Vector3(0,.25f,0),.02f,metal);Box(iron,new Vector3(.16f,.05f,.16f),new Vector3(0,.66f,0),.015f,metal);
    Box(glow,new Vector3(.12f,.1f,.12f),new Vector3(0,.57f,0),.01f,metal,null,1);return Combine(iron,glow);
   });
  }
  static Mesh Uplight()
  {
   return ExtMesh("Uplight_v1",()=>
   {
    var iron=new MeshBuild();var glow=new MeshBuild();var metal=new UvRule(1,1,0);
    Box(iron,new Vector3(.16f,.07f,.16f),new Vector3(0,.035f,0),.02f,metal);Box(glow,new Vector3(.1f,.012f,.1f),new Vector3(0,.07f,0),.004f,metal,null,1);return Combine(iron,glow);
   });
  }
  // Satin graphite cube planter with dark soil; topiary is placed separately.
  static Mesh CubePlanter(float w,float h,bool stone)
  {
   // Plinth, eased body and an overhanging rim ring around a recessed mulch bed; same footprint and height as before.
   return ExtMesh($"Planter_v2_{w:F2}_{h:F2}_{(stone?1:0)}",()=>
   {
    var body=new MeshBuild();var soil=new MeshBuild();var rule=new UvRule(1.2f,1,0);
    Box(body,new Vector3(w-.02f,.06f,w-.02f),new Vector3(0,.03f,0),.01f,rule);
    Box(body,new Vector3(w-.1f,h-.14f,w-.1f),new Vector3(0,.06f+(h-.14f)/2,0),.012f,rule);
    float rimW=.11f,outer=w+.02f;
    foreach(float s in new[]{-1f,1f})
    {
     Box(body,new Vector3(outer,.08f,rimW),new Vector3(0,h-.04f,s*(outer/2-rimW/2)),.018f,rule);
     Box(body,new Vector3(rimW,.08f,outer-2*rimW+.002f),new Vector3(s*(outer/2-rimW/2),h-.04f,0),.018f,rule);
    }
    Box(soil,new Vector3(outer-2*rimW+.01f,.03f,outer-2*rimW+.01f),new Vector3(0,h-.05f,0),.006f,new UvRule(.4f,1,0),null,1);
    return Combine(body,soil);
   });
  }
  static Mesh Umbrella()
  {
   // Eight-rib market umbrella: fabric panels sag between ribs, a scalloped valance hangs from the rim,
   // ribs, stretchers and finial in iron. Submeshes stone, iron, canopy (double-sided fabric).
   return ExtMesh("Umbrella_v2",()=>
   {
    var stone=new MeshBuild();var iron=new MeshBuild();var canopy=new MeshBuild();
    Box(stone,new Vector3(.5f,.12f,.5f),new Vector3(0,.06f,0),.02f,new UvRule(1.2f,1,0));
    Box(iron,new Vector3(.045f,2.56f,.045f),new Vector3(0,1.4f,0),.018f,new UvRule(1,1,0));
    const int ribs=8,seg=48,rings=10;const float R=1.45f,apex=2.66f,drop=.5f,sag=.06f;
    Vector3 P(float t,float phi){float k=phi*ribs/(Mathf.PI*2);float f=Mathf.Sin(Mathf.PI*(k-Mathf.Floor(k)));float r=R*t*(1-sag*f*t);return new Vector3(Mathf.Cos(phi)*r,apex-drop*Mathf.Pow(t,1.25f)+.04f*f*t*t,Mathf.Sin(phi)*r);}
    for(int side=0;side<2;side++)
    {
     int start=canopy.v.Count;
     for(int i=0;i<=rings;i++)for(int k=0;k<=seg;k++){float t=Mathf.Max(.02f,(float)i/rings),phi=k*Mathf.PI*2/seg;var pt=P(t,phi);canopy.Add(pt+(side==1?Vector3.down*.006f:Vector3.zero),side==0?Vector3.up:Vector3.down,new Vector2(phi*R/1.2f,t*R/1.2f));}
     for(int i=0;i<rings;i++)for(int k=0;k<seg;k++){int a=start+i*(seg+1)+k,c=a+seg+1;canopy.Tri(a,c,c+1,side==0?Vector3.up:Vector3.down);canopy.Tri(a,c+1,a+1,side==0?Vector3.up:Vector3.down);}
    }
    // Valance: one scalloped flap per panel, hanging from the rim.
    for(int side=0;side<2;side++)
    {
     int start=canopy.v.Count;const int vs=6;
     for(int k=0;k<=seg;k++)
     {
      float phi=k*Mathf.PI*2/seg;var top=P(1,phi);float kk=phi*ribs/(Mathf.PI*2);float f=Mathf.Sin(Mathf.PI*(kk-Mathf.Floor(kk)));float depth=.1f+.08f*f;
      var outN=new Vector3(Mathf.Cos(phi),0,Mathf.Sin(phi));
      for(int j=0;j<=vs;j++){float u=(float)j/vs;var pt=top+Vector3.down*depth*u+outN*(.015f*u+(side==1?-.006f:0));canopy.Add(pt,side==0?outN:-outN,new Vector2(phi*R/1.2f,-u*depth/1.2f));}
     }
     for(int k=0;k<seg;k++)for(int j=0;j<vs;j++){int a=start+k*(vs+1)+j,c=a+vs+1;var mid=(canopy.v[a]+canopy.v[c+1])*.5f;var o=new Vector3(mid.x,0,mid.z).normalized*(side==0?1:-1);canopy.Tri(a,c,c+1,o);canopy.Tri(a,c+1,a+1,o);}
    }
    for(int r=0;r<ribs;r++)
    {
     float phi=r*Mathf.PI*2/ribs;var path=new List<Vector3>();for(int i=1;i<=8;i++)path.Add(P(i/8f,phi)+Vector3.down*.02f);AddTube(iron,path,.008f,6);
     AddTube(iron,new List<Vector3>{new Vector3(0,2.05f,0),P(.55f,phi)+Vector3.down*.03f},.006f,6);
    }
    var fin=Lathe("UmbrellaFinial",new[]{new Vector2(.05f,0),new Vector2(.05f,.03f),new Vector2(.035f,.05f),new Vector2(.025f,.09f),new Vector2(0,.12f)},16,new UvRule(1,1,0));
    int f0=iron.v.Count;for(int i=0;i<fin.vertexCount;i++)iron.Add(fin.vertices[i]+Vector3.up*(apex-.01f),fin.normals[i],fin.uv[i]);foreach(var x in fin.triangles)iron.t.Add(x+f0);
    return Combine(stone,iron,canopy);
   });
  }

 }
}
#endif
