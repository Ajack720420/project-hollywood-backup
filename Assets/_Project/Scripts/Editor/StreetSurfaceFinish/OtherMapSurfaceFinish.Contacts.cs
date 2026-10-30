#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.SurfaceArt
{
    public static partial class OtherMapSurfaceFinish
    {
        sealed class Triangle
        {
            public Vector3 a,b,c;public Material material;public bool contact;
            public float Cross(Vector3 p,Vector3 q,Vector3 r)=>(q.x-p.x)*(r.z-p.z)-(q.z-p.z)*(r.x-p.x);
            public bool Inside(Vector3 p,float margin=0)
            {
                float sign=Mathf.Sign(Cross(a,b,c));
                return Cross(a,b,p)*sign>=-margin*Vector3.Distance(a,b)-.000001f&&Cross(b,c,p)*sign>=-margin*Vector3.Distance(b,c)-.000001f&&Cross(c,a,p)*sign>=-margin*Vector3.Distance(c,a)-.000001f;
            }
            public float Height(Vector3 p)
            {
                var n=Vector3.Cross(b-a,c-a);return a.y-(n.x*(p.x-a.x)+n.z*(p.z-a.z))/n.y;
            }
        }
        static readonly Dictionary<Vector2Int,List<Triangle>> pavement=new Dictionary<Vector2Int,List<Triangle>>(),terrain=new Dictionary<Vector2Int,List<Triangle>>();
        static Vector2Int Cell(Vector3 p)=>new Vector2Int(Mathf.FloorToInt(p.x/8),Mathf.FloorToInt(p.z/8));
        static void Register(Dictionary<Vector2Int,List<Triangle>> grid,Triangle tri)
        {
            var lo=Cell(Vector3.Min(tri.a,Vector3.Min(tri.b,tri.c)));var hi=Cell(Vector3.Max(tri.a,Vector3.Max(tri.b,tri.c)));
            for(int x=lo.x;x<=hi.x;x++) for(int z=lo.y;z<=hi.y;z++)
            {var k=new Vector2Int(x,z);if(!grid.TryGetValue(k,out var list)) grid[k]=list=new List<Triangle>();list.Add(tri);}
        }
        static bool OnPavement(Vector3 p,float margin=0)
        {
            var lo=Cell(p-V(margin,0,margin));var hi=Cell(p+V(margin,0,margin));
            for(int x=lo.x;x<=hi.x;x++) for(int z=lo.y;z<=hi.y;z++) if(pavement.TryGetValue(new Vector2Int(x,z),out var list)) foreach(var t in list) if(t.Inside(p,margin)) return true;
            return false;
        }
        static bool Ground(Vector3 p,out float y)
        {
            y=-1000;if(terrain.TryGetValue(Cell(p),out var list)) foreach(var t in list) if(t.Inside(p)) y=Mathf.Max(y,t.Height(p));return y>-999;
        }
        static bool Paved(Material m)=>m&&(m.name.IndexOf("Concrete",StringComparison.OrdinalIgnoreCase)>=0||m.name.IndexOf("Asphalt",StringComparison.OrdinalIgnoreCase)>=0||
            m.name.IndexOf("Paving",StringComparison.OrdinalIgnoreCase)>=0||m.name.IndexOf("Pavers",StringComparison.OrdinalIgnoreCase)>=0||m.name.IndexOf("Cobbles",StringComparison.OrdinalIgnoreCase)>=0||
            m.name.IndexOf("Gravel",StringComparison.OrdinalIgnoreCase)>=0||m.name.IndexOf("SnowPacked",StringComparison.OrdinalIgnoreCase)>=0);
        static bool GroundMaterial(Material m)
        {
            if(!m) return false;
            if(activeMap=="AfterParty") return m.name.IndexOf("Lawn",StringComparison.OrdinalIgnoreCase)>=0||m.name=="AP_DryGround";
            return m.name.IndexOf("Snow",StringComparison.OrdinalIgnoreCase)>=0&&!Paved(m)&&m.name.IndexOf("slush",StringComparison.OrdinalIgnoreCase)<0;
        }
        static void CollectGround()
        {
            pavement.Clear();terrain.Clear();
            foreach(var r in Object.FindObjectsByType<MeshRenderer>().Where(r=>r.enabled&&(r.bounds.max.y<.39f||r.transform.root.name==RootName&&r.bounds.max.y<1.2f)&&r.bounds.min.y>-.6f&&r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh)
                .OrderBy(r=>PathOf(r.transform),StringComparer.Ordinal).ThenBy(r=>r.bounds.center.x).ThenBy(r=>r.bounds.center.z))
            {
                var m=r.GetComponent<MeshFilter>().sharedMesh;var vv=m.vertices.Select(r.transform.TransformPoint).ToArray();var mm=r.sharedMaterials;
                for(int sub=0;sub<Mathf.Min(mm.Length,m.subMeshCount);sub++)
                {
                    bool paved=Paved(mm[sub])||r.name.StartsWith("Winter_route_",StringComparison.Ordinal);bool support=GroundMaterial(mm[sub]);
                    if(!paved&&!support) continue;
                    bool contact=activeMap=="AfterParty"||r.name.StartsWith("Winter_route_",StringComparison.Ordinal);
                    var ii=m.GetTriangles(sub);
                    for(int i=0;i<ii.Length;i+=3)
                    {
                        var a=vv[ii[i]];var b=vv[ii[i+1]];var c=vv[ii[i+2]];
                        if(Vector3.Cross(b-a,c-a).normalized.y<.8f) continue;
                        var t=new Triangle{a=a,b=b,c=c,material=mm[sub],contact=contact};Register(paved?pavement:terrain,t);
                    }
                }
            }
        }
        static Material Soil()
        {
            var m=Clone("Soil_contact",Concrete());m.SetColor("_FlatColor",new Color(.10f,.075f,.040f));m.SetFloat("_TextureContrast",0);m.SetFloat("_LawnMix",0);m.SetFloat("_Broom",0);m.SetFloat("_SoilMix",0);m.SetTexture("_BumpMap",null);return m;
        }
        static void FinishContacts()
        {
            CollectGround();
            var surfaces=pavement.Values.SelectMany(x=>x).Distinct().Where(t=>t.contact).OrderBy(t=>(t.a.x+t.b.x+t.c.x)/3).ThenBy(t=>(t.a.z+t.b.z+t.c.z)/3).ThenBy(t=>t.a.x).ThenBy(t=>t.a.z).ToArray();
            var edges=new List<(Vector3 a,Vector3 b,Vector3 n)>();float length=0;
            foreach(var t in surfaces) foreach(var pair in new[]{(t.a,t.b),(t.b,t.c),(t.c,t.a)})
            {
                var delta=pair.Item2-pair.Item1;var n=Vector3.Cross(delta,Vector3.up).normalized;int steps=Mathf.Max(1,Mathf.CeilToInt(delta.magnitude/.25f));
                for(int i=0;i<steps;i++)
                {
                    var a=Vector3.Lerp(pair.Item1,pair.Item2,i/(float)steps);var b=Vector3.Lerp(pair.Item1,pair.Item2,(i+1f)/steps);var outside=(a+b)*.5f+n*.025f;
                    if(OnPavement(outside)||!Ground(outside,out var y)||Mathf.Abs(y-(a.y+b.y)*.5f)>.16f) continue;
                    edges.Add((a,b,n));length+=Vector3.Distance(a,b);
                }
            }
            var obstacles=Object.FindObjectsByType<Collider>().Where(c=>c.enabled&&!c.isTrigger&&c.transform.root.name!=RootName&&c.bounds.max.y>.4f&&c.bounds.min.y<.35f&&c.bounds.size.x<30&&c.bounds.size.z<30).Select(c=>c.bounds).ToArray();
            bool Blocked(Vector3 p)=>obstacles.Any(b=>p.x>b.min.x-.02f&&p.x<b.max.x+.02f&&p.z>b.min.z-.02f&&p.z<b.max.z+.02f);
            int count=0;
            if(activeMap=="AfterParty")
            {
                var original=Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include).Where(r=>r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh&&f.sharedMesh.name.StartsWith("DHB_Grass_Clump_"))
                    .OrderBy(r=>r.GetComponent<MeshFilter>().sharedMesh.name,StringComparer.Ordinal).ThenBy(r=>PathOf(r.transform),StringComparer.Ordinal).ToArray();
                if(original.Length==0) throw new InvalidOperationException("Existing lawn tuft assets unavailable.");
                var source=original[0].GetComponent<MeshFilter>().sharedMesh;var grass=Clone("Clipped_dry_turf",original[0].sharedMaterial);grass.SetColor("_BaseColor",new Color(.90f,.97f,.70f));
                var batch=Batch(grass);var soil=Batch(Soil());var used=new HashSet<Vector2Int>();var random=new System.Random(291039);
                float Rand()=>(float)random.NextDouble();
                foreach(var r in original.Where(r=>r.enabled)) if(OnPavement(r.bounds.center,Mathf.Min(r.bounds.size.x,r.bounds.size.z)*.25f)) Remember(r,true);
                foreach(var edge in edges)
                {
                    var s=new Vector3[2,2];bool valid=true;
                    for(int end=0;end<2;end++) for(int ring=0;ring<2;ring++)
                    {
                        var p=(end==0?edge.a:edge.b)+edge.n*(ring==0?.002f:.018f);
                        if(OnPavement(p)||!Ground(p,out var y)||Blocked(p)) {valid=false;continue;}p.y=y+.0008f;s[end,ring]=p;
                    }
                    if(valid) soil.Quad(s[0,0],s[1,0],s[1,1],s[0,1]);
                    for(int row=0;row<3;row++) for(int j=0;j<3;j++)
                    {
                        var p=Vector3.Lerp(edge.a,edge.b,(j+.15f+Rand()*.7f)/3)+edge.n*(.038f+row*.052f+Rand()*.014f);
                        var key=new Vector2Int(Mathf.RoundToInt(p.x/.035f),Mathf.RoundToInt(p.z/.035f));if(used.Contains(key)) continue;
                        float width=.043f+row*.028f+Rand()*.015f,height=.027f+row*.012f+Rand()*.016f;
                        var scale=new Vector3(width/source.bounds.size.x,height/source.bounds.size.y,width/source.bounds.size.z);var rotation=Quaternion.Euler(0,Rand()*360,0);var rs=Matrix4x4.TRS(Vector3.zero,rotation,scale);
                        var vv=source.vertices.Select(rs.MultiplyPoint3x4).ToArray();float minY=vv.Min(v=>v.y),radius=vv.Max(v=>Mathf.Max(Mathf.Abs(v.x),Mathf.Abs(v.z)))+.003f;
                        if(OnPavement(p,radius)||!Ground(p,out var y)||Blocked(p)) continue;
                        bool supported=true;foreach(var offset in new[]{V(-radius,0,-radius),V(radius,0,-radius),V(radius,0,radius),V(-radius,0,radius)})
                            if(!Ground(p+offset,out var gy)||Mathf.Abs(gy-y)>.025f) supported=false;
                        if(!supported) continue;
                        batch.Instance(source,Matrix4x4.TRS(V(p.x,y-minY-.001f,p.z),rotation,scale));used.Add(key);count++;
                    }
                }
                report.Add($"{length:F1} m of pavement/lawn boundaries finished with flush soil contact and {count:N0} short, grounded turf clumps. Full tuft footprints exclude concrete, driveways and low obstacles.");
            }
            else
            {
                var source=SourceMaterial(Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include),"Garden snow");var snow=Clone("Shovelled_edge_snow",source);var b=Batch(snow);
                foreach(var edge in edges)
                {
                    var s=new Vector3[2,5];bool valid=true;
                    for(int end=0;end<2;end++) for(int ring=0;ring<5;ring++)
                    {
                        var at=end==0?edge.a:edge.b;float noise=Mathf.PerlinNoise(at.x*1.3f+17,at.z*1.3f+39);float width=.20f+noise*.12f;
                        float offset=new[]{.002f,.035f,.085f,.145f,width}[ring];var p=at+edge.n*offset;
                        if(OnPavement(p)||!Ground(p,out var y)||Blocked(p)) {valid=false;continue;}
                        float rise=new[]{.012f,.047f,.060f,.029f,0}[ring]*(.75f+noise*.40f);p.y=y+.0012f+rise;
                        if(ring==0) p.y=Mathf.Max(p.y,at.y-.002f);s[end,ring]=p;
                    }
                    if(!valid) continue;
                    for(int ring=0;ring<4;ring++) b.Quad(s[0,ring],s[1,ring],s[1,ring+1],s[0,ring+1]);count++;
                }
                report.Add($"{length:F1} m of actual exposed winter-route edges inspected; {count} irregular, low shovelled snow shoulders meet the route and surrounding snow. Interior junctions and obstacles remain clear.");
            }
        }
        static void BuildSidewalkSnow(MeshRenderer[] all)
        {
            var snow=Clone("Soft_sidewalk_snow",SourceMaterial(all,"Sidewalk snow"));var b=new Builder();
            void Bank(Vector3 a,Vector3 e,Vector3 outward)
            {
                int steps=Mathf.CeilToInt(Vector3.Distance(a,e)/.35f);
                for(int i=0;i<steps;i++)
                {
                    var aa=Vector3.Lerp(a,e,i/(float)steps);var bb=Vector3.Lerp(a,e,(i+1f)/steps);
                    if(a.x>10&&a.x<12&&aa.z<59&&bb.z>53) continue;
                    var section=new Vector3[2,5];
                    for(int end=0;end<2;end++) for(int ring=0;ring<5;ring++)
                    {
                        var p=end==0?aa:bb;float noise=Mathf.PerlinNoise(p.x*.6f+17,p.z*.6f+53);
                        float offset=ring*.55f/4;p+=outward*offset;p.y=.11f+new[]{.001f,.028f,.052f,.047f,.031f}[ring]*(.8f+noise*.4f);section[end,ring]=p;
                    }
                    for(int ring=0;ring<4;ring++) b.Quad(section[0,ring],section[1,ring],section[1,ring+1],section[0,ring+1]);
                }
            }
            foreach(float s in new[]{-1f,1f}) foreach(float e in new[]{-1f,1f})
            {
                Bank(V(e*23,0,s*8.95f),V(e*100,0,s*8.95f),V(0,0,s));
                Bank(V(e*10.95f,0,s*10.5f),V(e*10.95f,0,s*100),V(e,0,0));
            }
            Emit("Soft_building_line_snow",b.Mesh("Soft sidewalk snow"),snow);
        }
    }
}
#endif
