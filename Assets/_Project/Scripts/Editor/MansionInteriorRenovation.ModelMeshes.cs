#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor
{
 // Game-ready replacement meshes for the mansion's generated joinery, soft goods and drapery.
 // All generators work in metres, keep the source object's pivot and footprint, and write
 // metric UVs so texel density matches across pieces that share a material.
 public static partial class MansionInteriorRenovation
 {
  const string ModelRoot="Assets/_Project/MansionModelPolish20261019";
  static readonly Dictionary<string,Mesh> modelMeshes=new Dictionary<string,Mesh>();
  // span: metres per U repeat; aspect: texture width/height; grain 0 none, 1 U along the longest face edge, 2 V along it.
  struct UvRule{public float span,aspect;public int grain;public UvRule(float s,float a,int g){span=s;aspect=a;grain=g;}public string Key=>$"{span:F2}{aspect:F1}{grain}";}
  class MeshBuild
  {
   public readonly List<Vector3> v=new List<Vector3>();public readonly List<Vector3> n=new List<Vector3>();public readonly List<Vector2> uv=new List<Vector2>();public readonly List<int> t=new List<int>();
   public int Add(Vector3 p,Vector3 normal,Vector2 u){v.Add(p);n.Add(normal);uv.Add(u);return v.Count-1;}
   // Triangle wound so it faces along the expected outward direction.
   public void Tri(int a,int b,int c,Vector3 outward){if(Vector3.Dot(Vector3.Cross(v[b]-v[a],v[c]-v[a]),outward)<0){t.Add(a);t.Add(c);t.Add(b);}else{t.Add(a);t.Add(b);t.Add(c);}}
   public void Quad(int a,int b,int c,int d){var o=n[a]+n[b]+n[c]+n[d];Tri(a,b,c,o);Tri(a,c,d,o);}
   public Mesh ToMesh(){var m=new Mesh();if(v.Count>65000)m.indexFormat=IndexFormat.UInt32;m.SetVertices(v);m.SetNormals(n);m.SetUVs(0,uv);m.SetTriangles(t,0);m.RecalculateBounds();return m;}
  }
  static Mesh ModelMesh(string key,Func<Mesh> build)
  {
   if(modelMeshes.TryGetValue(key,out var found))return found;
   string path=ModelRoot+"/Meshes/"+key+".asset";var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
   if(!mesh){mesh=build();mesh.name=key;mesh.RecalculateTangents();mesh.UploadMeshData(false);AssetDatabase.CreateAsset(mesh,path);}
   modelMeshes[key]=mesh;return mesh;
  }
  // Averages normals across coincident vertices, so separately built panels close without shading seams.
  static void WeldNormals(Mesh m,bool recalc=true)
  {
   if(recalc)m.RecalculateNormals();var vs=m.vertices;var ns=m.normals;var sum=new Dictionary<Vector3Int,Vector3>();
   Vector3Int K(Vector3 p)=>new Vector3Int(Mathf.RoundToInt(p.x*50000),Mathf.RoundToInt(p.y*50000),Mathf.RoundToInt(p.z*50000));
   for(int i=0;i<vs.Length;i++){var k=K(vs[i]);sum.TryGetValue(k,out var s);sum[k]=s+ns[i];}
   for(int i=0;i<vs.Length;i++)ns[i]=sum[K(vs[i])].normalized;m.normals=ns;
  }
  static Vector2 FaceUv(Vector3 p,int a,Vector3 size,UvRule rule)
  {
   int u=(a+1)%3,w=(a+2)%3;if(u>w){var x=u;u=w;w=x;}
   if(rule.grain==1&&size[w]>size[u]||rule.grain==2&&size[u]>size[w]){var x=u;u=w;w=x;}
   return new Vector2(p[u]/rule.span,p[w]*rule.aspect/rule.span);
  }
  // Box with every edge rounded by radius r: cylindrical edges, spherical corners, analytic normals.
  // Bevel rows are spaced by equal angle, so a two-row bevel already reads as a smooth highlight.
  static void AddRoundedBox(MeshBuild b,Vector3 size,float r,int seg,UvRule rule,Vector3 offset,int interior=0,float crown=0,int crownAxis=-1)
  {
   var h=size*.5f;r=Mathf.Min(r,Mathf.Min(h.x,Mathf.Min(h.y,h.z))*.96f);
   var inner=new Vector3(h.x-r,h.y-r,h.z-r);
   List<float> Coords(int axis)
   {
    var c=new List<float>();float e=inner[axis];
    for(int k=seg;k>=0;k--)c.Add(-e-r*Mathf.Tan(k*Mathf.PI/4/seg));
    for(int k=1;k<=interior;k++)c.Add(-e+2*e*k/(interior+1));
    for(int k=0;k<=seg;k++)c.Add(e+r*Mathf.Tan(k*Mathf.PI/4/seg));
    return c;
   }
   for(int a=0;a<3;a++)for(int s=-1;s<=1;s+=2)
   {
    int u=(a+1)%3,w=(a+2)%3;var cu=Coords(u);var cw=Coords(w);int start=b.v.Count;var face=Vector3.zero;face[a]=s;
    foreach(float pu in cu)foreach(float pw in cw)
    {
     var p=Vector3.zero;p[a]=s*h[a];p[u]=pu;p[w]=pw;
     var q=new Vector3(Mathf.Clamp(p.x,-inner.x,inner.x),Mathf.Clamp(p.y,-inner.y,inner.y),Mathf.Clamp(p.z,-inner.z,inner.z));
     var nrm=(p-q).normalized;var pos=q+nrm*r;
     if(crown>0&&crownAxis>=0)
     {
      // Upholstered crown: the panel swells toward its middle and stays flat at its seams.
      int i1=(crownAxis+1)%3,i2=(crownAxis+2)%3;float f1=1-Mathf.Pow(pos[i1]/h[i1],2),f2=1-Mathf.Pow(pos[i2]/h[i2],2);
      pos[crownAxis]+=Mathf.Sign(pos[crownAxis])*crown*Mathf.Max(0,f1)*Mathf.Max(0,f2);
     }
     b.Add(pos+offset,nrm,FaceUv(pos+offset,a,size,rule));
    }
    int cols=cw.Count;
    for(int i=0;i<cu.Count-1;i++)for(int j=0;j<cols-1;j++)
    {int i00=start+i*cols+j,i10=start+(i+1)*cols+j,i11=i10+1,i01=i00+1;b.Tri(i00,i10,i11,face);b.Tri(i00,i11,i01,face);}
   }
  }
  static Mesh RoundedBoxMesh(Vector3 size,Vector3 scale,float r,int seg,UvRule rule,int interior=0,float crown=0,int crownAxis=-1)
  {
   string key=$"RBox_{size.x:F4}_{size.y:F4}_{size.z:F4}_s{scale.x:F3}_{scale.y:F3}_{scale.z:F3}_r{r:F4}_{seg}_{interior}_c{crown:F4}{crownAxis}_{rule.Key}";
   return ModelMesh(key,()=>
   {
    // Built at true world size so bevel radius and UV density are physical, then unscaled.
    var world=Vector3.Scale(size,scale);var b=new MeshBuild();AddRoundedBox(b,world,r,seg,rule,Vector3.zero,interior,crown,crownAxis);
    if(crownAxis>=0)for(int i=0;i<b.v.Count;i++){var p=b.v[i];p[crownAxis]*=world[crownAxis]/(world[crownAxis]+2*crown);b.v[i]=p;}
    for(int i=0;i<b.v.Count;i++){b.v[i]=new Vector3(b.v[i].x/scale.x,b.v[i].y/scale.y,b.v[i].z/scale.z);b.n[i]=new Vector3(b.n[i].x*scale.x,b.n[i].y*scale.y,b.n[i].z*scale.z).normalized;}
    var m=b.ToMesh();if(crown>0)WeldNormals(m);return m;
   });
  }
  // Folded textiles: a few soft, slightly offset layers with rounded fold edges instead of one block.
  static Mesh FoldedStackMesh(Vector3 size,int layers,int variant,UvRule rule)
  {
   string key=$"Folded_{size.x:F3}_{size.y:F3}_{size.z:F3}_{layers}_{variant}_{rule.Key}";
   return ModelMesh(key,()=>
   {
    var b=new MeshBuild();float lh=size.y/layers;var rnd=new System.Random(variant*31+layers);
    for(int i=0;i<layers;i++)
    {
     float shrink=.012f*(float)rnd.NextDouble(),dx=(float)(rnd.NextDouble()-.5)*.010f,dz=(float)(rnd.NextDouble()-.5)*.010f;
     var layer=new Vector3(size.x-.012f-shrink,lh-.0065f,size.z-.012f-shrink);
     AddRoundedBox(b,layer,lh*.46f,2,rule,new Vector3(dx,-size.y/2+lh*(i+.5f),dz),1,.0025f,1);
    }
    var m=b.ToMesh();WeldNormals(m);return m;
   });
  }
  // Rounded-rectangle slab with a real edge profile: eased top arris, straight edge band and
  // either a shadow-line undercut or a matching eased bottom arris.
  static Mesh ProfiledSlabMesh(float w,float d,float h,float corner,float ease,float under,bool bottomEase,UvRule rule)
  {
   corner=Mathf.Min(corner,Mathf.Min(w,d)*.42f);ease=Mathf.Min(ease,h*.45f);under=Mathf.Min(under,h*.45f);corner=Mathf.Max(corner,Mathf.Max(ease,under)+.002f);
   string key=$"Slab_{w:F3}_{d:F3}_{h:F4}_c{corner:F3}_e{ease:F4}_u{under:F4}_{(bottomEase?1:0)}_{rule.Key}";
   return ModelMesh(key,()=>
   {
    const int cs=12;var outline=new List<(Vector2 p,Vector2 n)>();
    for(int c=0;c<4;c++)for(int k=0;k<=cs;k++)
    {
     float ang=(c*90f+k*90f/cs)*Mathf.Deg2Rad;var n=new Vector2(Mathf.Cos(ang),Mathf.Sin(ang));
     var center=new Vector2((c==0||c==3?1:-1)*(w/2-corner),(c<2?1:-1)*(d/2-corner));outline.Add((center+n*corner,n));
    }
    // Profile rings: (inset, y, outward weight, up weight, hard break before this ring).
    var prof=new List<(float inset,float y,Vector2 nrm,bool hard)>();const int es=4;
    for(int k=0;k<=es;k++){float a=k*90f/es*Mathf.Deg2Rad;prof.Add((ease-ease*Mathf.Sin(a),h/2-ease+ease*Mathf.Cos(a),new Vector2(Mathf.Sin(a),Mathf.Cos(a)),false));}
    if(bottomEase)for(int k=0;k<=es;k++){float a=k*90f/es*Mathf.Deg2Rad;prof.Add((ease-ease*Mathf.Cos(a),-h/2+ease-ease*Mathf.Sin(a),new Vector2(Mathf.Cos(a),-Mathf.Sin(a)),false));}
    else if(under>0){prof.Add((0,-h/2+under,new Vector2(1,0),false));var cn=new Vector2(1,-1).normalized;prof.Add((0,-h/2+under,cn,true));prof.Add((under,-h/2,cn,false));}
    else prof.Add((0,-h/2,new Vector2(1,0),false));
    float bottomInset=prof[prof.Count-1].inset;
    var b=new MeshBuild();var perim=new float[outline.Count+1];for(int i=1;i<=outline.Count;i++)perim[i]=perim[i-1]+Vector2.Distance(outline[i-1].p,outline[i%outline.Count].p);
    float along=0;var rings=new List<int>();
    for(int k=0;k<prof.Count;k++)
    {
     if(k>0)along+=Vector2.Distance(new Vector2(prof[k].inset,prof[k].y),new Vector2(prof[k-1].inset,prof[k-1].y));
     rings.Add(b.v.Count);
     for(int i=0;i<=outline.Count;i++)
     {
      var o=outline[i%outline.Count];var p=o.p-o.n*prof[k].inset;var nrm=new Vector3(o.n.x*prof[k].nrm.x,prof[k].nrm.y,o.n.y*prof[k].nrm.x).normalized;
      b.Add(new Vector3(p.x,prof[k].y,p.y),nrm,new Vector2(perim[i]/rule.span,along/rule.span));
     }
    }
    int count=outline.Count+1;
    for(int k=0;k<prof.Count-1;k++){if(prof[k+1].hard)continue;for(int i=0;i<outline.Count;i++){int a=rings[k]+i,c=rings[k+1]+i;b.Quad(a,a+1,c+1,c);}}
    void Cap(float inset,float y,Vector3 up)
    {
     int center=b.Add(new Vector3(0,y,0),up,Vector2.zero);int first=b.v.Count;
     for(int i=0;i<outline.Count;i++){var o=outline[i];var p=o.p-o.n*inset;var q=new Vector3(p.x,y,p.y);b.Add(q,up,FaceUv(q,1,new Vector3(w,h,d),rule));}
     for(int i=0;i<outline.Count;i++)b.Tri(center,first+i,first+(i+1)%outline.Count,up);
    }
    Cap(ease,h/2,Vector3.up);Cap(bottomInset,-h/2,Vector3.down);
    return b.ToMesh();
   });
  }
  // Floor-length drapery with real thickness: irregular soft folds, a pleated heading, side hems and a weighted hem.
  static Mesh DraperyMesh(float width,float height)
  {
   string key=$"Drapery_{width:F3}_{height:F3}_v3";
   return ModelMesh(key,()=>
   {
    const int nx=110,ny=44;var b=new MeshBuild();var rule=new UvRule(.42f,1,2);
    float Fold(float t,float y)
    {
     float yy=y/height;float warp=t+.025f*Mathf.Sin(t*Mathf.PI*2*1.7f+yy*1.3f);
     float amp=Mathf.Lerp(.050f,.038f,yy);if(yy>.965f)amp*=Mathf.Lerp(1,.55f,(yy-.965f)/.035f);
     float edge=Mathf.SmoothStep(0,1,Mathf.Min(t,1-t)/.035f);
     return edge*(amp*Mathf.Cos(warp*Mathf.PI*2*5.5f)+.009f*Mathf.Sin(warp*Mathf.PI*2*13.3f+1.1f)*(1-yy*.6f));
    }
    float Y(int j){float s=(float)j/ny;return height*(s<.1f?s*.6f/.1f*.1f:.06f+(s-.1f)/.9f*(1-.06f));}
    float Thick(float y)=>y<.07f?.0065f:.0032f;
    int[,] front=new int[nx+1,ny+1],back=new int[nx+1,ny+1];
    for(int j=0;j<=ny;j++)
    {
     float y=Y(j),u=0;Vector3 prev=Vector3.zero;
     for(int i=0;i<=nx;i++)
     {
      float t=(float)i/nx;var p=new Vector3((t-.5f)*width,y,Fold(t,y));if(i>0)u+=Vector3.Distance(p,prev);prev=p;
      float dz=(Fold(Mathf.Min(1,t+.002f),y)-Fold(Mathf.Max(0,t-.002f),y))/(.004f*width);var side=new Vector3(-dz,0,1).normalized;float th=Thick(y);
      front[i,j]=b.Add(p+side*th,side,new Vector2(u/rule.span,y/rule.span));back[i,j]=b.Add(p-side*th,-side,new Vector2(u/rule.span,y/rule.span));
     }
    }
    for(int i=0;i<nx;i++)for(int j=0;j<ny;j++){b.Quad(front[i,j],front[i+1,j],front[i+1,j+1],front[i,j+1]);b.Quad(back[i,j],back[i+1,j],back[i+1,j+1],back[i,j+1]);}
    void Strip(Func<int,int> fa,Func<int,int> fb,int count,Vector3 outward)
    {
     for(int k=0;k<count;k++)
     {
      int a0=fa(k),a1=fa(k+1),b0=fb(k),b1=fb(k+1);int s=b.v.Count;
      foreach(int src in new[]{a0,a1,b1,b0})b.Add(b.v[src],outward,b.uv[src]);
      b.Tri(s,s+1,s+2,outward);b.Tri(s,s+2,s+3,outward);
     }
    }
    Strip(j=>front[0,j],j=>back[0,j],ny,Vector3.left);Strip(j=>front[nx,j],j=>back[nx,j],ny,Vector3.right);
    Strip(i=>front[i,0],i=>back[i,0],nx,Vector3.down);Strip(i=>front[i,ny],i=>back[i,ny],nx,Vector3.up);
    var m=b.ToMesh();
    // Front and back sheets smooth within themselves; the thin edge strips stay crisp.
    var normals=m.normals;m.RecalculateNormals();var smooth=m.normals;int sheet=(nx+1)*(ny+1)*2;for(int i=sheet;i<normals.Length;i++)smooth[i]=normals[i];m.normals=smooth;return m;
   });
  }
  // Soft inflated silhouette (front and back sheets meeting in a rounded edge), used for garments.
  static void AddInflated(MeshBuild b,List<Vector2> outline,Vector2 center,float depth,float x0,UvRule rule,Func<Vector2,float,float> fold=null)
  {
   const int rings=6;
   for(int s=-1;s<=1;s+=2)
   {
    var dir=new Vector3(s,0,0);int c=b.Add(new Vector3(x0+s*depth,center.y,center.x),dir,new Vector2(center.x/rule.span,center.y/rule.span));
    var ringStart=new int[rings+1];
    for(int k=1;k<=rings;k++)
    {
     float rho=(float)k/rings;ringStart[k]=b.v.Count;
     foreach(var o in outline)
     {
      var q=center+(o-center)*rho;float x=depth*Mathf.Sqrt(Mathf.Max(0,1-rho*rho));if(fold!=null&&s>0)x+=fold(q,rho)*(1-rho*rho);
      b.Add(new Vector3(x0+s*x,q.y,q.x),dir,new Vector2(q.x/rule.span,q.y/rule.span));
     }
    }
    int n=outline.Count;
    for(int i=0;i<n;i++)b.Tri(c,ringStart[1]+i,ringStart[1]+(i+1)%n,dir);
    for(int k=1;k<rings;k++)for(int i=0;i<n;i++){int a=ringStart[k]+i,a1=ringStart[k]+(i+1)%n,d=ringStart[k+1]+i,d1=ringStart[k+1]+(i+1)%n;b.Tri(a,d,d1,dir);b.Tri(a,d1,a1,dir);}
   }
  }
  static List<Vector2> SmoothOutline(Vector2[] control,int perSpan)
  {
   var o=new List<Vector2>();int n=control.Length;
   for(int i=0;i<n;i++){var p0=control[(i-1+n)%n];var p1=control[i];var p2=control[(i+1)%n];var p3=control[(i+2)%n];
    for(int k=0;k<perSpan;k++){float t=(float)k/perSpan,t2=t*t,t3=t2*t;o.Add(.5f*(2*p1+(-p0+p2)*t+(2*p0-5*p1+4*p2-p3)*t2+(-p0+3*p1-3*p2+p3)*t3));}}
   return o;
  }
  // A shirt hung side-on from the rail: shaped torso, sleeves falling beside it, collar band and soft folds.
  static Mesh GarmentMesh(int variant,float railOffset)
  {
   string key=$"Garment_{variant}_{railOffset:F3}_v2";
   return ModelMesh(key,()=>
   {
    var rule=new UvRule(.35f,1,0);var b=new MeshBuild();
    var half=new[]{new Vector2(0,-.38f),new Vector2(.095f,-.377f),new Vector2(.128f,-.36f),new Vector2(.132f,-.12f),new Vector2(.136f,.16f),new Vector2(.142f,.275f),new Vector2(.128f,.318f),new Vector2(.075f,.352f),new Vector2(.04f,.362f)};
    var ctrl=new List<Vector2>(half){new Vector2(0,.352f)};for(int i=half.Length-1;i>=1;i--)ctrl.Add(new Vector2(-half[i].x,half[i].y));
    float phase=variant*1.7f;
    AddInflated(b,SmoothOutline(ctrl.ToArray(),4),new Vector2(0,0),.024f+variant*.002f,0,rule,(q,rho)=>.0045f*Mathf.Sin(q.x*42+phase)+.006f*Mathf.Sin(q.x*27+phase*2)*Mathf.Clamp01(-q.y/.38f));
    foreach(float side in new[]{-1f,1f})
    {
     var top=new Vector2(side*.118f,.285f);var down=new Vector2(side*Mathf.Sin(7*Mathf.Deg2Rad),-Mathf.Cos(7*Mathf.Deg2Rad));var across=new Vector2(-down.y,down.x);
     var sleeve=new List<Vector2>();const int steps=10;
     for(int k=0;k<=steps;k++){float s=(float)k/steps;sleeve.Add(top+down*(s*.31f)+across*Mathf.Lerp(.046f,.037f,s));}
     for(int k=0;k<=6;k++){float a=k*Mathf.PI/6;sleeve.Add(top+down*(.31f+Mathf.Sin(a)*.012f)+across*(.037f*Mathf.Cos(a)));}
     for(int k=steps;k>=0;k--){float s=(float)k/steps;sleeve.Add(top+down*(s*.31f)-across*Mathf.Lerp(.046f,.037f,s));}
     for(int k=1;k<6;k++){float a=k*Mathf.PI/6;sleeve.Add(top-down*Mathf.Sin(a)*.03f-across*(.046f*Mathf.Cos(a)));}
     AddInflated(b,sleeve,top+down*.15f,.017f,side*.0015f,rule,(q,rho)=>.002f*Mathf.Sin(q.y*60+phase));
    }
    var collar=new List<Vector2>();for(int k=0;k<24;k++){float a=k*Mathf.PI*2/24;collar.Add(new Vector2(Mathf.Cos(a)*.052f,.358f+Mathf.Sin(a)*.018f));}
    AddInflated(b,collar,new Vector2(0,.358f),.029f,0,rule);
    for(int i=0;i<b.v.Count;i++)b.v[i]+=new Vector3(0,0,railOffset);
    var m=b.ToMesh();WeldNormals(m);return m;
   });
  }
  // Hardback book: two cover boards, a rounded spine and an inset page block (second material slot).
  // Built in a canonical frame (x thickness, y height, z depth with the spine at +z), then mapped to
  // the source box's local axes so the pivot, footprint and spine side are unchanged.
  static Mesh BookMesh(Vector3 size,Vector3 scale,int thicknessAxis,int depthAxis,int spineSign)
  {
   string key=$"Book_{size.x:F4}_{size.y:F4}_{size.z:F4}_s{scale.x:F3}_{scale.y:F3}_{scale.z:F3}_{thicknessAxis}{depthAxis}{spineSign}";
   return ModelMesh(key,()=>
   {
    var world=Vector3.Scale(size,scale);float T=world[thicknessAxis],H=world.y,D=world[depthAxis];
    float c=Mathf.Clamp(T*.08f,.0018f,.0032f),spine=Mathf.Min(.012f,T*.5f);
    var cover=new MeshBuild();var pages=new MeshBuild();var bind=new UvRule(.25f,1,2);var paper=new UvRule(.08f,1,1);
    foreach(float side in new[]{-1f,1f})AddRoundedBox(cover,new Vector3(c,H,D-spine*.5f),c*.45f,1,bind,new Vector3(side*(T/2-c/2),0,-spine*.25f));
    AddRoundedBox(cover,new Vector3(T,H,spine),Mathf.Min(spine,T)*.46f,1,bind,new Vector3(0,0,D/2-spine/2));
    float pageDepth=D-spine*.5f-.004f;AddRoundedBox(pages,new Vector3(T-2*c+.0004f,H-.008f,pageDepth),.0008f,1,paper,new Vector3(0,0,D/2-spine*.5f-pageDepth/2));
    Vector3 Map(Vector3 p,bool normal)
    {
     var o=Vector3.zero;o[thicknessAxis]=p.x;o.y=p.y;o[depthAxis]=p.z*spineSign;
     return normal?new Vector3(o.x*scale.x,o.y*scale.y,o.z*scale.z).normalized:new Vector3(o.x/scale.x,o.y/scale.y,o.z/scale.z);
    }
    var m=new Mesh();var vs=new List<Vector3>();var ns=new List<Vector3>();var uv=new List<Vector2>();
    foreach(var b in new[]{cover,pages}){for(int i=0;i<b.v.Count;i++){vs.Add(Map(b.v[i],false));ns.Add(Map(b.n[i],true));uv.Add(b.uv[i]);}}
    m.SetVertices(vs);m.SetNormals(ns);m.SetUVs(0,uv);m.subMeshCount=2;
    // The axis remap can mirror the frame; keep every triangle facing along its normals.
    bool flip=Vector3.Dot(Vector3.Cross(Map(Vector3.right,true),Map(Vector3.up,true)),Map(Vector3.forward,true))<0;
    List<int> Tris(List<int> t,int offset){var r=new List<int>(t.Count);for(int i=0;i<t.Count;i+=3){if(flip){r.Add(t[i]+offset);r.Add(t[i+2]+offset);r.Add(t[i+1]+offset);}else{r.Add(t[i]+offset);r.Add(t[i+1]+offset);r.Add(t[i+2]+offset);}}return r;}
    m.SetTriangles(Tris(cover.t,0),0);m.SetTriangles(Tris(pages.t,cover.v.Count),1);m.RecalculateBounds();return m;
   });
  }
  static Vector3Int PosKey(Vector3 p)=>new Vector3Int(Mathf.RoundToInt(p.x*10000),Mathf.RoundToInt(p.y*10000),Mathf.RoundToInt(p.z*10000));
  // Re-shades a flat-shaded source mesh: corners sharing a position average the normals of faces
  // within `angle` of their own, so round columns read round while 90-degree edges stay crisp.
  static Mesh AutoSmoothMesh(Mesh src,float angle,out float changed)
  {
   var v=src.vertices;var uv=src.uv;var subs=Enumerable.Range(0,src.subMeshCount).Select(s=>src.GetTriangles(s)).ToArray();
   var faceN=new Dictionary<(int,int),Vector3>();var groups=new Dictionary<Vector3Int,List<Vector3>>();
   for(int s=0;s<subs.Length;s++)for(int i=0;i<subs[s].Length;i+=3)
   {
    var t=subs[s];var n=Vector3.Cross(v[t[i+1]]-v[t[i]],v[t[i+2]]-v[t[i]]);if(n.sqrMagnitude<1e-14f)continue;faceN[(s,i)]=n;
    for(int k=0;k<3;k++){var key=PosKey(v[t[i+k]]);if(!groups.TryGetValue(key,out var l))groups[key]=l=new List<Vector3>();l.Add(n);}
   }
   float cos=Mathf.Cos(angle*Mathf.Deg2Rad);var outV=new List<Vector3>();var outN=new List<Vector3>();var outUv=new List<Vector2>();var dedup=new Dictionary<(Vector3Int,Vector3Int,Vector2),int>();
   var outSubs=new List<int>[subs.Length];double moved=0;int corners=0;var srcN=src.normals;
   for(int s=0;s<subs.Length;s++)
   {
    outSubs[s]=new List<int>();var t=subs[s];
    for(int i=0;i<t.Length;i+=3)
    {
     if(!faceN.TryGetValue((s,i),out var fn))continue;var fu=fn.normalized;
     for(int k=0;k<3;k++)
     {
      int idx=t[i+k];var sum=Vector3.zero;foreach(var g in groups[PosKey(v[idx])])if(Vector3.Dot(g.normalized,fu)>=cos)sum+=g;var n=sum.normalized;
      var u=uv.Length>idx?uv[idx]:Vector2.zero;var nk=new Vector3Int(Mathf.RoundToInt(n.x*1000),Mathf.RoundToInt(n.y*1000),Mathf.RoundToInt(n.z*1000));
      if(!dedup.TryGetValue((PosKey(v[idx]),nk,u),out var o)){o=outV.Count;outV.Add(v[idx]);outN.Add(n);outUv.Add(u);dedup[(PosKey(v[idx]),nk,u)]=o;}
      outSubs[s].Add(o);moved+=srcN.Length>idx?Vector3.Angle(srcN[idx],n):0;corners++;
     }
    }
   }
   changed=corners>0?(float)(moved/corners):0;
   var m=new Mesh();if(outV.Count>65000)m.indexFormat=IndexFormat.UInt32;m.SetVertices(outV);m.SetNormals(outN);m.SetUVs(0,outUv);m.subMeshCount=subs.Length;
   for(int s=0;s<subs.Length;s++)m.SetTriangles(outSubs[s],s);m.RecalculateBounds();return m;
  }
  // One level of curved (PN-triangle) subdivision. Smooth edges bulge along the cubic patch that
  // the vertex normals imply; edges whose normals split stay straight, so creases and seams survive.
  // Edge midpoints are shared by position, so the result is crack-free.
  static Mesh CurvedSubdivide(Mesh src)
  {
   var v=src.vertices;var n=src.normals;var uv=src.uv;var subs=Enumerable.Range(0,src.subMeshCount).Select(s=>src.GetTriangles(s)).ToArray();
   var normalsAt=new Dictionary<Vector3Int,List<Vector3>>();for(int i=0;i<v.Length;i++){var k=PosKey(v[i]);if(!normalsAt.TryGetValue(k,out var l))normalsAt[k]=l=new List<Vector3>();l.Add(n[i]);}
   bool Smooth(int a)=>normalsAt[PosKey(v[a])].All(x=>Vector3.Angle(x,n[a])<2);
   var mids=new Dictionary<(Vector3Int,Vector3Int),Vector3>();
   Vector3 Mid(int a,int b)
   {
    var ka=PosKey(v[a]);var kb=PosKey(v[b]);var key=(ka.x,ka.y,ka.z).CompareTo((kb.x,kb.y,kb.z))<0?(ka,kb):(kb,ka);
    if(mids.TryGetValue(key,out var m))return m;
    var lin=(v[a]+v[b])*.5f;
    if(Smooth(a)&&Smooth(b)){float w01=Vector3.Dot(v[b]-v[a],n[a]),w10=Vector3.Dot(v[a]-v[b],n[b]);lin-= (w01*n[a]+w10*n[b])/8;}
    mids[key]=lin;return lin;
   }
   var outV=new List<Vector3>();var outN=new List<Vector3>();var outUv=new List<Vector2>();var outSubs=new List<int>[subs.Length];
   int Add(Vector3 p,Vector3 nn,Vector2 u){outV.Add(p);outN.Add(nn.normalized);outUv.Add(u);return outV.Count-1;}
   for(int s=0;s<subs.Length;s++)
   {
    outSubs[s]=new List<int>();var t=subs[s];
    for(int i=0;i<t.Length;i+=3)
    {
     int a=t[i],b=t[i+1],c=t[i+2];Vector2 U(int x)=>uv.Length>x?uv[x]:Vector2.zero;
     int A=Add(v[a],n[a],U(a)),B=Add(v[b],n[b],U(b)),C=Add(v[c],n[c],U(c));
     int AB=Add(Mid(a,b),n[a]+n[b],(U(a)+U(b))*.5f),BC=Add(Mid(b,c),n[b]+n[c],(U(b)+U(c))*.5f),CA=Add(Mid(c,a),n[c]+n[a],(U(c)+U(a))*.5f);
     outSubs[s].AddRange(new[]{A,AB,CA,AB,B,BC,CA,BC,C,AB,BC,CA});
    }
   }
   var mesh=new Mesh();if(outV.Count>65000)mesh.indexFormat=IndexFormat.UInt32;mesh.SetVertices(outV);mesh.SetNormals(outN);mesh.SetUVs(0,outUv);mesh.subMeshCount=subs.Length;
   for(int s=0;s<subs.Length;s++)mesh.SetTriangles(outSubs[s],s);mesh.RecalculateBounds();return mesh;
  }
  static void AddTube(MeshBuild b,List<Vector3> path,float radius,int sides)
  {
   var rule=new UvRule(.2f,1,0);Vector3 up=Vector3.right;int prev=-1;float along=0;
   for(int i=0;i<path.Count;i++)
   {
    var tangent=(path[Mathf.Min(i+1,path.Count-1)]-path[Mathf.Max(i-1,0)]).normalized;var side=Vector3.Cross(tangent,up).normalized;up=Vector3.Cross(side,tangent).normalized;
    if(i>0)along+=Vector3.Distance(path[i],path[i-1]);int start=b.v.Count;
    for(int k=0;k<=sides;k++){float a=k*Mathf.PI*2/sides;var n=side*Mathf.Cos(a)+up*Mathf.Sin(a);b.Add(path[i]+n*radius,n,new Vector2((float)k/sides,along/rule.span));}
    if(prev>=0)for(int k=0;k<sides;k++)b.Quad(prev+k,prev+k+1,start+k+1,start+k);
    prev=start;
    if(i==0||i==path.Count-1)
    {
     var cap=i==0?-tangent:tangent;int c=b.Add(path[i]+cap*radius*.6f,cap,Vector2.zero);int ring=b.v.Count;
     for(int k=0;k<sides;k++){float a=k*Mathf.PI*2/sides;var n=side*Mathf.Cos(a)+up*Mathf.Sin(a);b.Add(path[i]+n*radius,(n+cap).normalized,Vector2.zero);}
     for(int k=0;k<sides;k++)b.Tri(c,ring+k,ring+(k+1)%sides,cap);
    }
   }
  }
  // Slim metal hanger in the rail's plane: hook wrapping the rail, neck and sloped shoulder arms.
  static Mesh HangerMesh(float railY,float railZ,float railRadius,float shirtTop)
  {
   string key=$"Hanger_{railY:F3}_{railZ:F3}_{railRadius:F3}_{shirtTop:F3}";
   return ModelMesh(key,()=>
   {
    var b=new MeshBuild();float hook=railRadius+.0045f;float neck=shirtTop+.012f;
    var path=new List<Vector3>{new Vector3(0,neck,railZ),new Vector3(0,neck+.03f,railZ-hook*.55f),new Vector3(0,railY-.025f,railZ-hook),new Vector3(0,railY,railZ-hook)};
    for(int k=1;k<=10;k++){float a=Mathf.PI+k*(Mathf.PI*1.15f)/10;path.Add(new Vector3(0,railY+Mathf.Sin(a)*-hook,railZ+Mathf.Cos(a)*hook));}
    AddTube(b,path,.0022f,8);
    foreach(float side in new[]{-1f,1f})
    {
     var arm=new List<Vector3>();for(int k=0;k<=8;k++){float s=k/8f;arm.Add(new Vector3(0,neck-.002f-.075f*s*s*.6f-.03f*s,railZ+side*.128f*s));}
     AddTube(b,arm,.0034f,8);
    }
    return b.ToMesh();
   });
  }
 }
}
#endif
