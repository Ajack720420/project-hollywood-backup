#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  static Light LuxuryLight(Transform parent,string label,Vector3 point,float intensity,float range,bool spot=false,bool shadow=false)
  {
   var t=Group(parent,label);t.localPosition=point;var light=t.gameObject.AddComponent<Light>();light.color=new Color(1,.87f,.72f);light.intensity=intensity;light.range=range;
   light.type=spot?LightType.Spot:LightType.Point;if(spot){t.localRotation=Quaternion.Euler(90,0,0);light.spotAngle=105;light.innerSpotAngle=75;}
   light.shadows=shadow?LightShadows.Soft:LightShadows.None;light.shadowCustomResolution=256;light.shadowBias=.03f;light.shadowNormalBias=.08f;return light;
  }
  static void QuietCeiling(string label,float x0,float x1,float z0,float z1,float top)
  {
   var t=Group(luxury,label+" architectural ceiling");float x=(x0+x1)/2,z=(z0+z1)/2,w=x1-x0,d=z1-z0;
   Box(t,"Quiet plaster ceiling",V(x,top,z),V(w,.055f,d),luxeCeiling,false);
   foreach(float end in new[]{x0+.20f,x1-.20f})
   {Box(t,"Recessed perimeter plaster",V(end,top-.10f,z),V(.40f,.14f,d),luxeCeiling,false);Box(t,"Warm cove seam",V(end+(end<x?.205f:-.205f),top-.058f,z),V(.018f,.012f,d-.40f),luxeGlow,false);}
   foreach(float end in new[]{z0+.20f,z1-.20f})
   {Box(t,"Recessed perimeter plaster",V(x,top-.10f,end),V(w-.80f,.14f,.4f),luxeCeiling,false);Box(t,"Warm cove seam",V(x,top-.058f,end+(end<z?.205f:-.205f)),V(w-.8f,.012f,.018f),luxeGlow,false);}
   LuxuryLight(t,"Concealed ceiling bounce",V(x,top-.40f,z),1.65f,Mathf.Min(8,Mathf.Max(w,d)*.6f));luxuryReport.ceilingRooms++;
  }
  static Mesh OvalRing(float xRadius,float zRadius,float radial,float vertical)
  {
   string name=$"Oval_{xRadius:F3}_{zRadius:F3}_{radial:F3}_{vertical:F3}";string path=LuxuryRoot+"/Meshes/"+name+".asset";var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(existing)return existing;
   const int count=64,tube=8;var vertices=new Vector3[(count+1)*(tube+1)];var normals=new Vector3[vertices.Length];var uv=new Vector2[vertices.Length];var triangles=new int[count*tube*6];int at=0;
   for(int i=0;i<=count;i++)for(int j=0;j<=tube;j++)
   {float a=i*2*Mathf.PI/count,b=j*2*Mathf.PI/tube;var outwards=V(Mathf.Cos(a)/xRadius,0,Mathf.Sin(a)/zRadius).normalized;int n=i*(tube+1)+j;vertices[n]=V(xRadius*Mathf.Cos(a),0,zRadius*Mathf.Sin(a))+outwards*radial*Mathf.Cos(b)+Vector3.up*vertical*Mathf.Sin(b);normals[n]=(outwards*Mathf.Cos(b)+Vector3.up*Mathf.Sin(b)).normalized;uv[n]=new Vector2((float)i/count,(float)j/tube);}
   for(int i=0;i<count;i++)for(int j=0;j<tube;j++){int a=i*(tube+1)+j,b=a+tube+1;triangles[at++]=a;triangles[at++]=a+1;triangles[at++]=b;triangles[at++]=a+1;triangles[at++]=b+1;triangles[at++]=b;}
   var mesh=new Mesh{name=name,vertices=vertices,normals=normals,uv=uv,triangles=triangles};mesh.RecalculateBounds();mesh.RecalculateTangents();AssetDatabase.CreateAsset(mesh,path);return mesh;
  }
  static Transform Oval(Transform parent,string label,Vector3 position,float width,float depth,Material material,float thickness=.025f)
  {
   var go=Group(parent,label);go.localPosition=position;go.gameObject.AddComponent<MeshFilter>().sharedMesh=OvalRing(width/2,depth/2,thickness,thickness*.65f);go.gameObject.AddComponent<MeshRenderer>().sharedMaterial=material;go.gameObject.isStatic=true;return go;
  }
  static void StatementFixture(string label,float x,float z,float floor,float ceilingY,float width,float depth,bool doubleRing=false,bool shadow=false)
  {
   var t=Group(luxury,label+" statement pendant");float y=floor+3.2f;
   Oval(t,"Brushed bronze suspended halo",V(x,y,z),width,depth,luxeBronze,.035f);Oval(t,"Recessed warm halo diffuser",V(x,y-.025f,z),width-.08f,depth-.08f,luxeGlow,.012f);
   if(doubleRing){Oval(t,"Second suspended bronze halo",V(x,y+.23f,z),width*.73f,depth*.73f,luxeBronze,.028f);Oval(t,"Second warm halo diffuser",V(x,y+.21f,z),width*.73f-.07f,depth*.73f-.07f,luxeGlow,.012f);}
   foreach(float off in new[]{-.33f,.33f})Box(t,"Fine suspension cable",V(x+off*width,(y+ceilingY)/2,z),V(.012f,ceilingY-y,.012f),luxeBronze,false);
   LuxuryLight(t,"Pendant warm pool",V(x,y-.10f,z),15,8.5f,true,shadow);luxuryReport.statementFixtures++;
  }
  static void ArchitecturalCeilingsAndLighting()
  {
   foreach(var r in new[]{
    ("Living room",-60f,-39f,6.5f,18.5f),("Formal dining",-60f,-45f,22f,28.6f),("Morning room",-27.8f,-12.1f,14.2f,28.6f),
    ("Arrival hall",-20.8f,-12.1f,28.6f,37.8f),("Kitchen",-44.1f,-28.4f,36.3f,45.7f),("West reading room",-68.1f,-60f,6.6f,19.4f),
    ("Breakfast room",-28.25f,-19.9f,38.2f,45.7f),("Home gym",-83.9f,-68.5f,17.8f,33.2f),("Rear lounge",-60.6f,-52.6f,33.2f,45.6f),
    ("West lower lounge",-68.1f,-60.9f,-13.4f,2f)})QuietCeiling(r.Item1,r.Item2,r.Item3,r.Item4,r.Item5,.76f);
   foreach(var r in new[]{
    ("Master suite",-51.9f,-44.7f,13.4f,21.2f),("Master walk-in",-51.85f,-44.7f,5.6f,13.4f),("Guest suite",-41.8f,-36.35f,5.6f,13.4f),
    ("Library",-41.8f,-36.35f,13.4f,21.2f),("Music studio",-44.7f,-36.35f,21.5f,29.2f),("Central gallery",-44.7f,-41.8f,5.6f,21.2f),
    ("Gallery lounge",-36.3f,-28.4f,13.45f,21f),("Conservatory",-36.3f,-28.3f,5.4f,13.35f)})QuietCeiling(r.Item1,r.Item2,r.Item3,r.Item4,r.Item5,5.69f);
   StatementFixture("Living room",-48.5f,13,MainY,.76f,3.6f,2.0f,true,true);
   StatementFixture("Dining room",-52.5f,25.3f,MainY,.76f,3.25f,1.0f);
   StatementFixture("Arrival hall",-16.5f,33.5f,MainY,.76f,1.8f,1.8f,true);
   StatementFixture("Morning room",-19.5f,21.2f,MainY,.76f,2.5f,1.4f);
   StatementFixture("Kitchen island",-37f,40.2f,MainY,.76f,3.0f,1.0f);
   StatementFixture("Master suite",-48.6f,17.2f,UpperFloor,5.69f,2.6f,1.8f,true,true);
   StatementFixture("Library",-39.1f,17.6f,UpperFloor,5.69f,1.8f,1.2f);
   StatementFixture("Gallery lounge",-32.2f,17.2f,UpperFloor,5.69f,2.0f,1.4f);
   StatementFixture("Music studio",-40.3f,25.5f,UpperFloor,5.69f,2.5f,1.2f);
   // Light the long circulation spine without adding any floor obstructions.
   foreach(float z in new[]{9f,17.8f})LuxuryLight(luxury,"Gallery recessed downlight",V(-43.25f,5.36f,z),9,6,true);
   LuxuryLight(luxury,"Guest room recessed downlight",V(-39.1f,5.2f,9.5f),10,7,true);
   LuxuryLight(luxury,"Dressing room recessed downlight",V(-48.2f,5.2f,9.4f),9,7,true);
  }
  static void OriginalCanvas(Transform parent,string label,Vector3 center,float yaw,float width,float height)
  {
   var t=Group(parent,label);t.localPosition=center;t.localRotation=Quaternion.Euler(0,yaw,0);
   Box(t,"Slim bronze art frame",Vector3.zero,V(width+.07f,height+.07f,.065f),luxeBronze,false);
   var mesh=new Mesh{name="Full canvas UV plane",vertices=new[]{V(-width/2,-height/2,0),V(width/2,-height/2,0),V(width/2,height/2,0),V(-width/2,height/2,0)},normals=new[]{Vector3.forward,Vector3.forward,Vector3.forward,Vector3.forward},uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up},triangles=new[]{0,1,2,0,2,3}};mesh.RecalculateBounds();mesh.RecalculateTangents();
   string path=LuxuryRoot+"/Meshes/Canvas_"+label.Replace(" ","_")+".asset";AssetDatabase.CreateAsset(mesh,path);
   var canvas=Group(t,"Original generated abstract canvas");canvas.localPosition=V(0,0,.038f);canvas.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;canvas.gameObject.AddComponent<MeshRenderer>().sharedMaterial=luxeArt;canvas.gameObject.isStatic=true;
  }
 }
}
#endif
