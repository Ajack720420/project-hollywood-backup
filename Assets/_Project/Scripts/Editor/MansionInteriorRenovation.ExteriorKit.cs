#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor
{
 // Shared construction kit for the mansion estate exterior: Flint PBR materials, world-aligned paving,
 // revolved (lathe) forms, boulders and placement helpers. Meshes are metric and game-ready.
 public static partial class MansionInteriorRenovation
 {
  const string ExtRoot="Assets/_Project/MansionExterior20261019";
  static Transform ext;
  static readonly Dictionary<string,Material> extMats=new Dictionary<string,Material>();

  static Mesh ExtMesh(string key,Func<Mesh> build)
  {
   key="Ext_"+key;if(modelMeshes.TryGetValue(key,out var found))return found;
   string path=ExtRoot+"/Meshes/"+key+".asset";var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
   if(!mesh){mesh=build();mesh.name=key;if(mesh.GetIndexCount(0)>0)mesh.RecalculateTangents();AssetDatabase.CreateAsset(mesh,path);}
   modelMeshes[key]=mesh;return mesh;
  }
  static Texture2D ExtTexture(string set,string kind)
  {
   var file=Directory.GetFiles(ExtRoot+"/Textures/"+set).FirstOrDefault(f=>!f.EndsWith(".meta")&&Path.GetFileName(f).Contains(kind));if(file==null)return null;file=file.Replace('\\','/');
   var ti=(TextureImporter)AssetImporter.GetAtPath(file);bool normal=kind=="NormalGL",mask=kind=="MetallicSmoothness";
   var type=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
   if(ti.textureType!=type||ti.sRGBTexture!=(!normal&&!mask)||ti.anisoLevel!=8)
   {ti.textureType=type;ti.sRGBTexture=!normal&&!mask;ti.mipmapEnabled=true;ti.wrapMode=TextureWrapMode.Repeat;ti.anisoLevel=8;ti.maxTextureSize=1024;ti.textureCompression=TextureImporterCompression.CompressedHQ;ti.SaveAndReimport();}
   return AssetDatabase.LoadAssetAtPath<Texture2D>(file);
  }
  // URP Lit material from a Flint set: colour (sRGB), OpenGL normal, metallic/smoothness from roughness.
  static Material ExtMat(string name,string set,Color tint,float bump,float smooth,bool albedo=true)
  {
   if(extMats.TryGetValue(name,out var cached))return cached;
   string path=ExtRoot+"/Materials/"+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
   if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,path);}
   m.SetTexture("_BaseMap",albedo&&set!=null?ExtTexture(set,"_Color"):null);m.SetColor("_BaseColor",tint);
   var n=set!=null?ExtTexture(set,"NormalGL"):null;m.SetTexture("_BumpMap",n);m.SetFloat("_BumpScale",bump);if(n)m.EnableKeyword("_NORMALMAP");else m.DisableKeyword("_NORMALMAP");
   var ms=set!=null?ExtTexture(set,"MetallicSmoothness"):null;m.SetTexture("_MetallicGlossMap",ms);if(ms)m.EnableKeyword("_METALLICSPECGLOSSMAP");else m.DisableKeyword("_METALLICSPECGLOSSMAP");
   m.SetFloat("_Metallic",0);m.SetFloat("_Smoothness",smooth);m.enableInstancing=true;m.DisableKeyword("_EMISSION");m.SetColor("_EmissionColor",Color.black);
   EditorUtility.SetDirty(m);extMats[name]=m;return m;
  }
  static Material ExtSolid(string name,Color color,float metal,float smooth,Color? emission=null)
  {
   var m=ExtMat(name,null,color,0,smooth);m.SetFloat("_Metallic",metal);
   // URP keeps _EMISSION only when the GI flags mark the material emissive; None silently strips it on save.
   if(emission.HasValue){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",emission.Value);m.globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeEmissive;}
   EditorUtility.SetDirty(m);return m;
  }
  static Material Transparent(Material m,float alpha,bool cull=true)
  {
   var c=m.GetColor("_BaseColor");c.a=alpha;m.SetColor("_BaseColor",c);
   m.SetFloat("_Surface",1);m.SetFloat("_Blend",0);m.SetFloat("_ZWrite",0);m.SetFloat("_Cull",cull?2:0);
   m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
   m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");m.renderQueue=3000;m.SetOverrideTag("RenderType","Transparent");m.SetShaderPassEnabled("ShadowCaster",false);
   EditorUtility.SetDirty(m);return m;
  }

  static GameObject Place(Transform parent,string name,Mesh mesh,Material[] mats,Vector3 world,float yaw=0,bool shadows=true)
  {
   var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.SetPositionAndRotation(world,Quaternion.Euler(0,yaw,0));
   go.AddComponent<MeshFilter>().sharedMesh=mesh;var r=go.AddComponent<MeshRenderer>();r.sharedMaterials=mats;r.shadowCastingMode=shadows?ShadowCastingMode.On:ShadowCastingMode.Off;go.isStatic=true;return go;
  }
  static GameObject Place(Transform parent,string name,Mesh mesh,Material mat,Vector3 world,float yaw=0,bool shadows=true)=>Place(parent,name,mesh,new[]{mat},world,yaw,shadows);
  static BoxCollider Hull(Transform parent,string name,Vector3 center,Vector3 size,float yaw=0)
  {var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.SetPositionAndRotation(center,Quaternion.Euler(0,yaw,0));var b=go.AddComponent<BoxCollider>();b.size=size;go.isStatic=true;return b;}
  static Light ExtLight(Transform parent,string name,Vector3 world,Color color,float intensity,float range,Vector3? aim=null,float angle=90)
  {
   var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.position=world;var l=go.AddComponent<Light>();l.color=color;l.intensity=intensity;l.range=range;l.shadows=LightShadows.None;
   if(aim.HasValue){l.type=LightType.Spot;go.transform.rotation=Quaternion.LookRotation(aim.Value);l.spotAngle=angle;l.innerSpotAngle=angle*.6f;}else l.type=LightType.Point;
   return l;
  }
  static readonly Color Warm2700=new Color(1f,.78f,.55f),Warm3000=new Color(1f,.84f,.66f),PoolCyan=new Color(.35f,.85f,1f);

  // Rotation/translation of the vertices added since `start`.
  static void Xform(MeshBuild b,int start,Vector3 pos,Quaternion rot)
  {for(int i=start;i<b.v.Count;i++){b.v[i]=rot*b.v[i]+pos;b.n[i]=rot*b.n[i];}}
  static Mesh Combine(params MeshBuild[] parts)
  {
   var m=new Mesh();var vs=new List<Vector3>();var ns=new List<Vector3>();var uv=new List<Vector2>();
   foreach(var p in parts){vs.AddRange(p.v);ns.AddRange(p.n);uv.AddRange(p.uv);}
   if(vs.Count>65000)m.indexFormat=IndexFormat.UInt32;m.SetVertices(vs);m.SetNormals(ns);m.SetUVs(0,uv);m.subMeshCount=parts.Length;int offset=0;
   for(int i=0;i<parts.Length;i++){m.SetTriangles(parts[i].t.Select(x=>x+offset).ToList(),i);offset+=parts[i].v.Count;}
   m.RecalculateBounds();return m;
  }
  static void Box(MeshBuild b,Vector3 size,Vector3 pos,float r,UvRule rule,Quaternion? rot=null,int seg=2)
  {int s=b.v.Count;AddRoundedBox(b,size,r,seg,rule,Vector3.zero);Xform(b,s,pos,rot??Quaternion.identity);}

  // Flush paving tile with world-aligned UVs, so neighbouring tiles continue the pattern seamlessly.
  static Mesh PaveTile(Rect r,float top,float thick,UvRule rule)
  {
   string key=$"Pave_{r.xMin:F2}_{r.yMin:F2}_{r.xMax:F2}_{r.yMax:F2}_{top:F3}_{thick:F2}_{rule.Key}";
   return ExtMesh(key,()=>
   {
    var b=new MeshBuild();var c=new Vector3(r.center.x,top-thick/2,r.center.y);float hx=r.width/2,hz=r.height/2,hy=thick/2;
    Vector2 U(float x,float z)=>rule.grain==2?new Vector2(z/rule.span,x*rule.aspect/rule.span):new Vector2(x/rule.span,z*rule.aspect/rule.span);
    int a=b.Add(new Vector3(-hx,hy,-hz),Vector3.up,U(r.xMin,r.yMin)),bb=b.Add(new Vector3(hx,hy,-hz),Vector3.up,U(r.xMax,r.yMin)),cc=b.Add(new Vector3(hx,hy,hz),Vector3.up,U(r.xMax,r.yMax)),d=b.Add(new Vector3(-hx,hy,hz),Vector3.up,U(r.xMin,r.yMax));
    b.Quad(a,bb,cc,d);
    foreach(var (n,p0,p1) in new[]{(Vector3.back,new Vector3(-hx,0,-hz),new Vector3(hx,0,-hz)),(Vector3.forward,new Vector3(hx,0,hz),new Vector3(-hx,0,hz)),(Vector3.left,new Vector3(-hx,0,hz),new Vector3(-hx,0,-hz)),(Vector3.right,new Vector3(hx,0,-hz),new Vector3(hx,0,hz))})
    {int i0=b.Add(p0+Vector3.down*hy,n,Vector2.zero),i1=b.Add(p1+Vector3.down*hy,n,new Vector2(1,0)),i2=b.Add(p1+Vector3.up*hy,n,new Vector2(1,thick)),i3=b.Add(p0+Vector3.up*hy,n,new Vector2(0,thick));b.Quad(i0,i1,i2,i3);}
    return b.ToMesh();
   });
  }
  // Tiles a rectangle in ~`tile` metre pieces so each piece takes its own nearby lights (forward, 4 per object).
  static void Pave(Transform parent,string name,Rect area,float top,Material m,UvRule rule,float tile=4,float thick=.06f)
  {
   int nx=Mathf.Max(1,Mathf.RoundToInt(area.width/tile)),nz=Mathf.Max(1,Mathf.RoundToInt(area.height/tile));
   for(int i=0;i<nx;i++)for(int j=0;j<nz;j++)
   {
    var r=Rect.MinMaxRect(area.xMin+area.width*i/nx,area.yMin+area.height*j/nz,area.xMin+area.width*(i+1)/nx,area.yMin+area.height*(j+1)/nz);
    var go=Place(parent,name,PaveTile(r,top,thick,rule),m,new Vector3(r.center.x,top-thick/2,r.center.y),0,false);go.GetComponent<MeshRenderer>().receiveShadows=true;
   }
  }
  // Revolves a (radius, height) profile. Repeat a point to make a crisp edge there.
  static Mesh Lathe(string key,Vector2[] profile,int seg,UvRule rule)
  {
   return ExtMesh("Lathe_"+key,()=>
   {
    var b=new MeshBuild();int n=profile.Length;var normals=new Vector2[n];
    Vector2 SegN(int i){var d=profile[i+1]-profile[i];return d.sqrMagnitude<1e-10f?Vector2.zero:new Vector2(d.y,-d.x).normalized;}
    for(int i=0;i<n;i++)
    {
     var a=i>0?SegN(i-1):Vector2.zero;var c=i<n-1?SegN(i):Vector2.zero;
     bool dupPrev=i>0&&(profile[i]-profile[i-1]).sqrMagnitude<1e-10f,dupNext=i<n-1&&(profile[i+1]-profile[i]).sqrMagnitude<1e-10f;
     normals[i]=(dupPrev?c:dupNext?a:(a+c)).normalized;if(normals[i]==Vector2.zero)normals[i]=(a+c).normalized;
    }
    float maxR=profile.Max(p=>p.x);var along=new float[n];for(int i=1;i<n;i++)along[i]=along[i-1]+Vector2.Distance(profile[i],profile[i-1]);
    for(int i=0;i<n;i++)for(int s=0;s<=seg;s++)
    {
     float ang=s*Mathf.PI*2/seg;var dir=new Vector3(Mathf.Cos(ang),0,Mathf.Sin(ang));
     b.Add(dir*profile[i].x+Vector3.up*profile[i].y,(dir*normals[i].x+Vector3.up*normals[i].y).normalized,new Vector2(s*Mathf.PI*2*maxR/seg/rule.span,along[i]/rule.span));
    }
    for(int i=0;i<n-1;i++){if((profile[i+1]-profile[i]).sqrMagnitude<1e-10f)continue;for(int s=0;s<seg;s++){int a=i*(seg+1)+s,c=(i+1)*(seg+1)+s;b.Quad(a,a+1,c+1,c);}}
    return b.ToMesh();
   });
  }
  static float Fbm(Vector3 p,int oct=4)
  {float sum=0,amp=.5f,f=1;for(int i=0;i<oct;i++){sum+=amp*((Mathf.PerlinNoise(p.x*f+31.7f,p.y*f+7.1f)+Mathf.PerlinNoise(p.y*f+13.3f,p.z*f+71.9f)+Mathf.PerlinNoise(p.z*f+3.9f,p.x*f+47.3f))/1.5f-1);amp*=.5f;f*=2.1f;}return sum;}
  // Icosphere boulder: layered noise, slightly flattened base, box-projected UVs for the rock maps.
  static Mesh Boulder(int seed,Vector3 size,float rough=.22f)
  {
   string key=$"Boulder_v3_{seed}_{size.x:F2}_{size.y:F2}_{size.z:F2}_{rough:F2}";
   return ExtMesh(key,()=>
   {
    var verts=new List<Vector3>();var tris=new List<int>();float t=(1+Mathf.Sqrt(5))/2;
    foreach(var v in new[]{new Vector3(-1,t,0),new Vector3(1,t,0),new Vector3(-1,-t,0),new Vector3(1,-t,0),new Vector3(0,-1,t),new Vector3(0,1,t),new Vector3(0,-1,-t),new Vector3(0,1,-t),new Vector3(t,0,-1),new Vector3(t,0,1),new Vector3(-t,0,-1),new Vector3(-t,0,1)})verts.Add(v.normalized);
    tris.AddRange(new[]{0,11,5,0,5,1,0,1,7,0,7,10,0,10,11,1,5,9,5,11,4,11,10,2,10,7,6,7,1,8,3,9,4,3,4,2,3,2,6,3,6,8,3,8,9,4,9,5,2,4,11,6,2,10,8,6,7,9,8,1});
    for(int level=0;level<(rough>.15f?2:3);level++)
    {
     var mid=new Dictionary<long,int>();var next=new List<int>();
     int Mid(int a,int c){long k=a<c?(long)a<<32|(uint)c:(long)c<<32|(uint)a;if(mid.TryGetValue(k,out var i))return i;verts.Add(((verts[a]+verts[c])*.5f).normalized);mid[k]=verts.Count-1;return verts.Count-1;}
     for(int i=0;i<tris.Count;i+=3){int a=tris[i],b2=tris[i+1],c=tris[i+2],ab=Mid(a,b2),bc=Mid(b2,c),ca=Mid(c,a);next.AddRange(new[]{a,ab,ca,b2,bc,ab,c,ca,bc,ab,bc,ca});}
     tris=next;
    }
    var o=new Vector3(seed*1.37f,seed*2.11f,seed*.73f);var pos=new Vector3[verts.Count];
    for(int i=0;i<verts.Count;i++)
    {
     var d=verts[i];float n=1+rough*Fbm(d*1.6f+o)+rough*.35f*Fbm(d*4.5f+o*2);if(rough>.15f)n+=rough*.55f*(Mathf.Abs(Fbm(d*2.6f+o*3,3))-.2f);
     var p=Vector3.Scale(d*n,size*.5f);if(p.y<-size.y*.32f)p.y=-size.y*.32f+(p.y+size.y*.32f)*.25f;
     // Sedimentary strata: heights drift toward stepped ledges and the crown flattens, so stones read as layered rock, not eggs.
     if(rough>.15f){float step=Mathf.Max(.12f,size.y*.16f),q=Mathf.Round((p.y+o.x*.37f)/step)*step-o.x*.37f;p.y=Mathf.Lerp(p.y,q,.42f);if(p.y>size.y*.3f)p.y=size.y*.3f+(p.y-size.y*.3f)*.45f;}
     pos[i]=p;
    }
    var m=new Mesh();m.SetVertices(pos);m.SetTriangles(tris,0);m.RecalculateNormals();
    var ns=m.normals;var uv=new Vector2[pos.Length];
    for(int i=0;i<pos.Length;i++){var a=new Vector3(Mathf.Abs(ns[i].x),Mathf.Abs(ns[i].y),Mathf.Abs(ns[i].z));uv[i]=(a.y>=a.x&&a.y>=a.z?new Vector2(pos[i].x,pos[i].z):a.x>=a.z?new Vector2(pos[i].z,pos[i].y):new Vector2(pos[i].x,pos[i].y))/1.6f;}
    m.uv=uv;m.RecalculateBounds();
    // Fractured rock: crisp edges where faces turn sharply, smooth across gentle curvature.
    if(rough>.15f){var faceted=AutoSmoothMesh(m,38,out _);UnityEngine.Object.DestroyImmediate(m);m=faceted;}
    return m;
   });
  }
  // Manicured boxwood/yew: a soft block with leafy surface noise, sized in metres.
  static Mesh HedgeMesh(Vector3 size,int seed)
  {
   string key=$"Hedge_v3_{size.x:F2}_{size.y:F2}_{size.z:F2}_{seed}";
   return ExtMesh(key,()=>
   {
    var b=new MeshBuild();var rule=new UvRule(.5f,1,0);int interior=Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(size.x,size.z)/.2f),4,30);
    AddRoundedBox(b,size,Mathf.Min(.22f,Mathf.Min(size.x,Mathf.Min(size.y,size.z))*.35f),3,rule,new Vector3(0,size.y/2,0),interior,.02f,1);
    var o=new Vector3(seed*3.1f,seed*1.7f,seed*.9f);
    for(int i=0;i<b.v.Count;i++){var p=b.v[i];if(p.y<.02f)continue;b.v[i]=p+b.n[i]*(.03f*Fbm(p*2.2f+o,3)+.018f*Fbm(p*7f+o,2));}
    var m=b.ToMesh();WeldNormals(m);return WithLeafShell(m,seed);
   });
  }
  // Alpha-cut boxwood leaf cards scattered over a clipped body so hedges get a soft, leafy silhouette.
  // Submesh 0 is the body, submesh 1 the cards (double-sided cutout material).
  static Mesh WithLeafShell(Mesh body,int seed,float density=42f)
  {
   var v=body.vertices;var n=body.normals;var t=body.triangles;var rnd=new System.Random(seed*7+3);
   var core=new MeshBuild();var uv0=body.uv;for(int i=0;i<v.Length;i++)core.Add(v[i],n[i],uv0.Length>i?uv0[i]:Vector2.zero);core.t.AddRange(t);
   var leaves=new MeshBuild();
   for(int i=0;i<t.Length;i+=3)
   {
    Vector3 a=v[t[i]],b=v[t[i+1]],c=v[t[i+2]];var fn=(n[t[i]]+n[t[i+1]]+n[t[i+2]]).normalized;if(fn.y<-.3f)continue;
    float expect=Vector3.Cross(b-a,c-a).magnitude*.5f*density;int count=(int)expect+(rnd.NextDouble()<expect-(int)expect?1:0);
    for(int k=0;k<count;k++)
    {
     float r1=(float)rnd.NextDouble(),r2=(float)rnd.NextDouble();if(r1+r2>1){r1=1-r1;r2=1-r2;}
     var p=a+(b-a)*r1+(c-a)*r2+fn*(.02f+.03f*(float)rnd.NextDouble());
     var jitter=new Vector3((float)rnd.NextDouble()-.5f,(float)rnd.NextDouble()-.5f,(float)rnd.NextDouble()-.5f);var cn=(fn+jitter*1.2f).normalized;
     var u=Vector3.Cross(cn,Mathf.Abs(cn.y)<.9f?Vector3.up:Vector3.right).normalized;u=Quaternion.AngleAxis((float)rnd.NextDouble()*360,cn)*u;var w=Vector3.Cross(cn,u);
     float s=.13f+.05f*(float)rnd.NextDouble();int q=leaves.v.Count;
     leaves.Add(p-u*s-w*s,fn,new Vector2(0,0));leaves.Add(p+u*s-w*s,fn,new Vector2(1,0));leaves.Add(p+u*s+w*s,fn,new Vector2(1,1));leaves.Add(p-u*s+w*s,fn,new Vector2(0,1));
     leaves.Tri(q,q+1,q+2,cn);leaves.Tri(q,q+2,q+3,cn);
    }
   }
   return Combine(core,leaves);
  }
  static Material extLeaf;
  static Material LeafMaterial()
  {
   if(extLeaf)return extLeaf;var m=ExtMat("Boxwood leaf cards - generated",null,Color.white,0,.22f);
   m.SetTexture("_BaseMap",Generated("BoxwoodLeaves_Cluster.png"));m.SetFloat("_AlphaClip",1);m.SetFloat("_Cutoff",.45f);m.EnableKeyword("_ALPHATEST_ON");m.SetFloat("_Cull",0);
   m.renderQueue=2450;m.SetOverrideTag("RenderType","TransparentCutout");EditorUtility.SetDirty(m);return extLeaf=m;
  }
  static Mesh TopiaryBall(float radius,int seed)
  {
   return ExtMesh($"Topiary_v3_{radius:F2}_{seed}",()=>
   {
    var src=Boulder(1000+seed,Vector3.one*radius*2,.07f);var m=UnityEngine.Object.Instantiate(src);var v=m.vertices;
    for(int i=0;i<v.Length;i++)v[i]=v[i].normalized*radius*(1+.06f*Fbm(v[i]*6+Vector3.one*seed,3));
    m.vertices=v;m.RecalculateNormals();m.RecalculateBounds();return WithLeafShell(m,seed);
   });
  }
 }
}
#endif
