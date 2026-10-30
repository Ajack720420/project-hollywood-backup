#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitGroundFinish
    {
        sealed class Pavement
        {
            public MeshRenderer source;
            public Mesh mesh;
            public Vector3[] vertices;
            public Vector2[] outline;
            public Bounds bounds;
            public Plane plane;
            public bool replace,asphalt,longPath,edgeOnly,fitted;
            public string label;
            public float Height(Vector3 p)=>-(plane.normal.x*p.x+plane.normal.z*p.z+plane.distance)/plane.normal.y;
        }
        sealed class GroundTriangle
        {
            public VertexData a,b,c;
            public Material material;
            public float denominator;
            public bool Sample(Vector3 p,out VertexData v)
            {
                float u=((b.p.z-c.p.z)*(p.x-c.p.x)+(c.p.x-b.p.x)*(p.z-c.p.z))/denominator;
                float w=((c.p.z-a.p.z)*(p.x-c.p.x)+(a.p.x-c.p.x)*(p.z-c.p.z))/denominator;
                float t=1-u-w;v=default;
                if(u<-.0001f||w<-.0001f||t<-.0001f) return false;
                v.p=a.p*u+b.p*w+c.p*t;v.n=(a.n*u+b.n*w+c.n*t).normalized;v.uv=a.uv*u+b.uv*w+c.uv*t;
                v.tangent=a.tangent;v.color=Color.clear;return true;
            }
        }
        struct Edge {public Vector3 a,b,outward;public Pavement pavement;}

        static bool Has(string value,string word)=>value.IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0;
        static bool IsPaving(Material m)=>m && (Has(m.name,"Concrete")||Has(m.name,"Asphalt"));
        static bool IsLawn(Material m)=>m && Has(m.name,"Lawn");
        static IEnumerable<Vector2Int> Cells(Bounds b)
        {
            var lo=Cell(b.min);var hi=Cell(b.max);
            for(int x=lo.x;x<=hi.x;x++) for(int z=lo.y;z<=hi.y;z++) yield return new Vector2Int(x,z);
        }
        static Bounds BoundsOf(IEnumerable<Vector3> points)
        {var list=points.ToArray();var b=new Bounds(list[0],Vector3.zero);foreach(var p in list) b.Encapsulate(p);return b;}
        static float Cross(Vector2 a,Vector2 b,Vector2 c)=>(b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x);
        static Vector2[] Hull(IEnumerable<Vector3> points)
        {
            var list=points.Select(p=>new Vector2(p.x,p.z)).Distinct().OrderBy(p=>p.x).ThenBy(p=>p.y).ToArray();
            var h=new List<Vector2>();
            foreach(var p in list) {while(h.Count>1&&Cross(h[h.Count-2],h[h.Count-1],p)<=.000001f) h.RemoveAt(h.Count-1);h.Add(p);}
            int lower=h.Count;
            for(int i=list.Length-2;i>=0;i--) {var p=list[i];while(h.Count>lower&&Cross(h[h.Count-2],h[h.Count-1],p)<=.000001f) h.RemoveAt(h.Count-1);h.Add(p);}
            if(h.Count>1) h.RemoveAt(h.Count-1);return h.ToArray();
        }
        static bool Inside(Pavement p,Vector3 point,float margin=0)
        {
            var q=new Vector2(point.x,point.z);var polygon=p.outline;
            for(int i=0;i<polygon.Length;i++)
            {
                var a=polygon[i];var b=polygon[(i+1)%polygon.Length];
                if(Cross(a,b,q)<-margin*Vector2.Distance(a,b)-.00001f) return false;
            }
            return true;
        }
        static bool OnPavement(Vector3 point,float margin=0,Pavement except=null)
        {
            // A margin query includes adjacent cells so a footprint cannot leak across a cell boundary.
            var bounds=new Bounds(point,new Vector3(margin*2+.001f,.1f,margin*2+.001f));
            foreach(var cell in Cells(bounds)) if(coverage.TryGetValue(cell,out var list))
                foreach(var p in list) if(p!=except&&Inside(p,point,margin)) return true;
            return false;
        }
        static void Register(Pavement p)
        {
            if(p.outline.Length<3) return;paving.Add(p);
            foreach(var cell in Cells(p.bounds))
            {if(!coverage.TryGetValue(cell,out var list)) coverage[cell]=list=new List<Pavement>();list.Add(p);}
        }
        static Pavement FromRenderer(MeshRenderer r,bool replace)
        {
            var mesh=r.GetComponent<MeshFilter>().sharedMesh;var vertices=mesh.vertices.Select(r.transform.TransformPoint).ToArray();
            var p=new Pavement {source=r,mesh=mesh,vertices=vertices,outline=Hull(vertices),bounds=r.bounds,replace=replace,
                asphalt=Has(mesh.name,"Asphalt"),longPath=r.name=="Side pedestrian connection"||r.name=="Central pedestrian cut through"};
            float best=-1;var ii=mesh.triangles;
            for(int i=0;i<ii.Length;i+=3)
            {
                var a=vertices[ii[i]];var b=vertices[ii[i+1]];var c=vertices[ii[i+2]];var normal=Vector3.Cross(b-a,c-a).normalized;
                if(normal.y>best) {best=normal.y;p.plane=new Plane(normal,a);}
            }
            if(best<.8f) throw new InvalidOperationException("No valid pavement top: "+r.name);
            if(p.longPath) p.plane=new Plane(Vector3.up,V(0,r.bounds.max.y+.003f,0));
            return p;
        }
        static void BuildRegistry(MeshRenderer[] all)
        {
            var selected=all.Where(r=>r.enabled&&r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh&&
                (f.sharedMesh.name.StartsWith("DHB_Walk_")||f.sharedMesh.name.StartsWith("DHB_Drive_")||r.name=="Side pedestrian connection"||r.name=="Central pedestrian cut through"))
                .OrderBy(r=>r.bounds.center.x).ThenBy(r=>r.bounds.center.z).ThenBy(r=>r.name).ToArray();
            foreach(var r in selected) Register(FromRenderer(r,true));
            // Narrow aggregate front walks were combined by the older draw pass. Their original renderers are
            // disabled, but they are still visible. Keep that private-walk finish and treat its actual boundaries.
            var mergeRoot=GameObject.Find(StaticDrawMerge.RootName);
            var drawCells=mergeRoot?mergeRoot.GetComponentsInChildren<MeshRenderer>():Array.Empty<MeshRenderer>();
            int retained=0;
            foreach(var r in ReadIds<MeshRenderer>(StaticDrawMerge.SourcesFile).Where(r=>!r.enabled&&r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh&&f.sharedMesh.name=="DHB_Walk_Front_090"))
            {
                if(!MergedTopExists(r,drawCells)) continue;
                var p=FromRenderer(r,false);p.edgeOnly=true;Register(p);retained++;
            }
            report.Add($"{retained} existing aggregate front-walk segments verified in the draw batches and included in clearance/shoulder treatment.");
            // Remove the old coplanar visual overlays above the three original collider-backed footpaths.
            foreach(var p in paving.Where(p=>p.longPath)) foreach(var r in all.Where(r=>r.enabled&&r.name.StartsWith("Surface_")&&r.bounds.size.y<.005f))
                if(Mathf.Abs(r.bounds.center.x-p.bounds.center.x)<.01f&&Mathf.Abs(r.bounds.center.z-p.bounds.center.z)<.01f&&
                    Mathf.Abs(r.bounds.size.x-p.bounds.size.x)<.01f&&Mathf.Abs(r.bounds.size.z-p.bounds.size.z)<.01f) Hide(r);

            foreach(var r in all.Where(r=>r.enabled&&r.bounds.max.y<.25f&&r.bounds.size.x>.5f&&r.bounds.size.z>.5f))
            {
                if(!r.TryGetComponent<MeshFilter>(out var filter)||!filter.sharedMesh) continue;
                var mesh=filter.sharedMesh;var materials=r.sharedMaterials;
                if(!materials.Any(IsLawn)&&(!materials.Any(IsPaving)||selected.Contains(r)||r.bounds.size.y>.35f)) continue;
                var local=mesh.vertices;var vertices=local.Select(r.transform.TransformPoint).ToArray();var uv=mesh.uv;var nn=mesh.normals;var tt=mesh.tangents;
                var normalMatrix=r.localToWorldMatrix.inverse.transpose;
                VertexData Vertex(int i,Vector3 face)
                {
                    var n=nn.Length==local.Length?normalMatrix.MultiplyVector(nn[i]).normalized:face;
                    var tangent=tt.Length==local.Length?r.transform.TransformVector(new Vector3(tt[i].x,tt[i].y,tt[i].z)).normalized:Vector3.right;
                    return new VertexData {p=vertices[i],n=n,uv=uv.Length==local.Length?uv[i]:new Vector2(vertices[i].x,vertices[i].z),
                        tangent=new Vector4(tangent.x,tangent.y,tangent.z,tt.Length==local.Length?tt[i].w:-1),color=Color.clear};
                }
                for(int sub=0;sub<mesh.subMeshCount&&sub<materials.Length;sub++)
                {
                    var material=materials[sub];bool lawn=IsLawn(material),block=IsPaving(material);
                    if(!lawn&&!block) continue;var indices=mesh.GetTriangles(sub);
                    for(int j=0;j<indices.Length;j+=3)
                    {
                        int ia=indices[j],ib=indices[j+1],ic=indices[j+2];var a=vertices[ia];var b=vertices[ib];var c=vertices[ic];
                        var n=Vector3.Cross(b-a,c-a).normalized;if(n.y<.7f) continue;var bound=BoundsOf(new[]{a,b,c});
                        if(lawn)
                        {
                            float d=(b.z-c.z)*(a.x-c.x)+(c.x-b.x)*(a.z-c.z);if(Mathf.Abs(d)<.000001f) continue;
                            var triangle=new GroundTriangle {a=Vertex(ia,n),b=Vertex(ib,n),c=Vertex(ic,n),material=material,denominator=d};
                            foreach(var cell in Cells(bound)) {if(!ground.TryGetValue(cell,out var list)) ground[cell]=list=new List<GroundTriangle>();list.Add(triangle);}
                        }
                        else Register(new Pavement {source=r,outline=Hull(new[]{a,b,c}),bounds=bound,plane=new Plane(n,a)});
                    }
                }
            }
            report.Add($"Registry: {selected.Length} authored paved surfaces, {ground.Values.SelectMany(x=>x).Distinct().Count()} support triangles.");
        }
        static bool MergedTopExists(MeshRenderer source,MeshRenderer[] cells)
        {
            const float tolerance=.006f;
            var mesh=source.GetComponent<MeshFilter>().sharedMesh;var points=mesh.vertices.Select(source.transform.TransformPoint).ToArray();
            var bound=source.bounds;bound.Expand(.03f);int found=0;
            bool Matches(Vector3 p)=>points.Any(q=>(p-q).sqrMagnitude<tolerance*tolerance);
            foreach(var r in cells.Where(r=>r.enabled&&r.bounds.Intersects(bound)&&source.sharedMaterials.Contains(r.sharedMaterial)))
            {
                var cell=r.GetComponent<MeshFilter>().sharedMesh;var vertices=cell.vertices.Select(r.transform.TransformPoint).ToArray();var indices=cell.triangles;
                for(int i=0;i<indices.Length;i+=3)
                {
                    var a=vertices[indices[i]];var b=vertices[indices[i+1]];var c=vertices[indices[i+2]];
                    if(!bound.Contains((a+b+c)/3)||Vector3.Cross(b-a,c-a).normalized.y<.99f) continue;
                    if(Matches(a)&&Matches(b)&&Matches(c)&&++found>=2) return true;
                }
            }
            return false;
        }
        static bool Probe(Vector3 p,out VertexData vertex,out Material material)
        {
            vertex=default;material=null;float y=-1000;
            if(ground.TryGetValue(Cell(p),out var list)) foreach(var tri in list)
                if(tri.Sample(p,out var v)&&v.p.y>y) {vertex=v;material=tri.material;y=v.p.y;}
            return material;
        }
        static void RegisterShoulderSupport(VertexData a,VertexData b,VertexData c,Material material)
        {
            float denominator=(b.p.z-c.p.z)*(a.p.x-c.p.x)+(c.p.x-b.p.x)*(a.p.z-c.p.z);
            if(Mathf.Abs(denominator)<.000001f) return;
            var triangle=new GroundTriangle {a=a,b=b,c=c,material=material,denominator=denominator};
            foreach(var cell in Cells(BoundsOf(new[]{a.p,b.p,c.p})))
            {if(!ground.TryGetValue(cell,out var list)) ground[cell]=list=new List<GroundTriangle>();list.Add(triangle);}
        }
        static void Hide(MeshRenderer r)
        {if(!r.enabled) return;r.enabled=false;hidden.Add(r);}
        static float Noise(Vector3 p,float seed=0)=>Mathf.PerlinNoise(p.x*1.73f+17.1f+seed,p.z*1.73f+43.7f-seed);
        static void FindExposedEdges()
        {
            foreach(var p in paving.Where(p=>p.replace||p.edgeOnly))
                for(int i=0;i<p.outline.Length;i++)
                {
                    var a=p.outline[i];var b=p.outline[(i+1)%p.outline.Length];var delta=b-a;var n=new Vector3(delta.y,0,-delta.x).normalized;
                    int count=Mathf.CeilToInt(delta.magnitude/.20f);
                    for(int j=0;j<count;j++)
                    {
                        var aa=Vector2.Lerp(a,b,j/(float)count);var bb=Vector2.Lerp(a,b,(j+1f)/count);var start=V(aa.x,0,aa.y);var end=V(bb.x,0,bb.y);
                        var mid=(start+end)*.5f+n*.035f;
                        if(OnPavement(mid,0,p)||!Probe(mid,out var g,out _)||Mathf.Abs(g.p.y-p.Height(mid))>.15f) continue;
                        start.y=p.Height(start);end.y=p.Height(end);
                        exposed.Add(new Edge {a=start,b=end,outward=n,pavement=p});edgeLength+=Vector3.Distance(start,end);
                    }
                }
            if(edgeLength<100) throw new InvalidOperationException("Pavement edge registry incomplete: "+edgeLength);
        }
    }
}
#endif
