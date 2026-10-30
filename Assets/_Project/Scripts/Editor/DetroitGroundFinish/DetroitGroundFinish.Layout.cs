#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitGroundFinish
    {
        const string PavementCutFile=AssetRoot+"/pavement-draw-originals.txt";
        const string CurbColliderFile=AssetRoot+"/curb-collider-originals.txt";
        const float RoadJoin=5.13f,WalkStreet=7.5f,WalkLot=9f;
        sealed class DriveConnection
        {
            public float x,width,side;
            public string name;
            public float Left=>x-width*.5f;
            public float Right=>x+width*.5f;
            public float MouthLeft=>Left-.50f;
            public float MouthRight=>Right+.50f;
        }
        static readonly List<DriveConnection> connections=new List<DriveConnection>();
        static bool OriginalCurb(Collider c)=>c.name=="Low weathered curb"||
            (LotOf(c.transform)&&c.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh&&f.sharedMesh.name.StartsWith("DHB_Curb_"));
        static string ProtectedGameplaySignature()
        {
            // Only the pavement supports and the old continuous curb collision are allowed to change.
            // Every other collider, interactable, script and transform is still compared byte for byte.
            var lines=new List<string>();
            foreach(var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Include))
                if(c.transform.root.name!=RootName&&!OriginalCurb(c))
                    lines.Add(Hierarchy(c.transform)+"|"+c.transform.localToWorldMatrix.ToString("F6",System.Globalization.CultureInfo.InvariantCulture)+"|"+EditorJsonUtility.ToJson(c));
            foreach(var c in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
                if(c&&c.gameObject.scene.IsValid()) lines.Add(Hierarchy(c.transform)+"|"+c.transform.localToWorldMatrix.ToString("F6",System.Globalization.CultureInfo.InvariantCulture)+"|"+c.GetType().FullName+"|"+EditorJsonUtility.ToJson(c));
            lines.Sort(StringComparer.Ordinal);
            using(var hash=System.Security.Cryptography.SHA256.Create()) return Convert.ToBase64String(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(string.Join("\n",lines))));
        }
        static void RestorePavementDrawCells()
        {
            if(!File.Exists(PavementCutFile)) return;
            foreach(var line in File.ReadAllLines(PavementCutFile))
            {
                var parts=line.Split('\t');if(parts.Length!=2) continue;
                var r=Resolve<MeshRenderer>(parts[0]);var mesh=Resolve<Mesh>(parts[1]);
                if(r&&mesh) r.GetComponent<MeshFilter>().sharedMesh=mesh;
            }
        }
        static bool LegacyCurb(MeshRenderer r)=>r.name=="Low weathered curb"||(LotOf(r.transform)&&r.GetComponent<MeshFilter>().sharedMesh.name.StartsWith("DHB_Curb_"));
        static void PrepareConnectedLayout(MeshRenderer[] all)
        {
            var merged=new HashSet<MeshRenderer>(ReadIds<MeshRenderer>(StaticDrawMerge.SourcesFile));
            var cutSources=all.Where(r=>r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh&&
                (LegacyCurb(r)||f.sharedMesh.name=="DHB_Walk_Front_090")&&merged.Contains(r)).ToArray();
            CutPavementSources(cutSources);
            foreach(var r in cutSources.Where(r=>!LegacyCurb(r))) r.enabled=true;
            foreach(var r in all.Where(r=>r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh&&
                (LegacyCurb(r)||f.sharedMesh.name=="DHB_Walk_Public_150"||f.sharedMesh.name=="DHB_Drive_Apron")))
            {
                if(r.enabled) Hide(r);
                else if(!hidden.Contains(r)) hidden.Add(r);
                // The hidden public slabs and aprons are replaced by the fitted continuous layout below.
            }
            var oldCollision=Object.FindObjectsByType<Collider>(FindObjectsInactive.Include).Where(c=>c.enabled&&OriginalCurb(c)).ToArray();
            foreach(var c in oldCollision) c.enabled=false;
            File.WriteAllLines(CurbColliderFile,oldCollision.Select(c=>GlobalObjectId.GetGlobalObjectIdSlow(c).ToString()));
        }
        static void CutPavementSources(MeshRenderer[] sources)
        {
            var root=GameObject.Find(StaticDrawMerge.RootName);var records=new List<string>();int removed=0;
            if(!root) return;
            foreach(var cell in root.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled))
            {
                var filter=cell.GetComponent<MeshFilter>();var original=filter.sharedMesh;
                var candidates=sources.Where(r=>r.bounds.Intersects(cell.bounds)&&r.sharedMaterials.Contains(cell.sharedMaterial)).ToArray();
                if(candidates.Length==0) continue;
                var pointSets=candidates.Select(r=>r.GetComponent<MeshFilter>().sharedMesh.vertices.Select(r.transform.TransformPoint).ToArray()).ToArray();
                var vertices=original.vertices;var world=vertices.Select(cell.transform.TransformPoint).ToArray();var indices=original.triangles;
                var keep=new List<int>();int count=0;
                for(int i=0;i<indices.Length;i+=3)
                {
                    bool match=pointSets.Any(points=>points.Any(p=>(p-world[indices[i]]).sqrMagnitude<.000036f)&&
                        points.Any(p=>(p-world[indices[i+1]]).sqrMagnitude<.000036f)&&points.Any(p=>(p-world[indices[i+2]]).sqrMagnitude<.000036f));
                    if(match) count++;else {keep.Add(indices[i]);keep.Add(indices[i+1]);keep.Add(indices[i+2]);}
                }
                if(count==0) continue;
                string id=GlobalObjectId.GetGlobalObjectIdSlow(cell).ToString();
                var fresh=Object.Instantiate(original);fresh.name=original.name+" — fitted pavement originals removed";fresh.SetTriangles(keep,0);fresh.RecalculateBounds();
                string key="PavementCut_"+Safe(id);
                filter.sharedMesh=SaveMesh(fresh,key);
                records.Add(id+"\t"+GlobalObjectId.GetGlobalObjectIdSlow(original));removed+=count;
            }
            File.WriteAllLines(PavementCutFile,records);
            report.Add($"Removed {removed} exact legacy curb/private-walk triangles from {records.Count} draw cells; private walks rebuilt with matching concrete.");
        }
        static Transform LotOf(Transform t)
        {
            while(t&&!t.name.StartsWith("Lot_",StringComparison.Ordinal)) t=t.parent;
            return t;
        }
        static void ReadConnections(MeshRenderer[] all)
        {
            connections.Clear();
            foreach(var apron in all.Where(r=>r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh&&f.sharedMesh.name=="DHB_Drive_Apron").OrderBy(r=>Hierarchy(r.transform),StringComparer.Ordinal))
            {
                var lot=LotOf(apron.transform);if(!lot) continue;
                var lane=lot.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r=>r.name.StartsWith("Drive_")&&r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh);
                if(!lane) throw new InvalidOperationException("Apron has no driveway: "+lot.name);
                connections.Add(new DriveConnection {x=lane.bounds.center.x,width=lane.bounds.size.x,side=Mathf.Sign(lot.position.z),name=lot.name});
            }
            if(connections.Count!=8) throw new InvalidOperationException("Expected eight connected residential drives, got "+connections.Count);
        }
        static float WalkHeight(float z)=>Mathf.Lerp(.0175f,.04f,Mathf.InverseLerp(WalkStreet,WalkLot,Mathf.Abs(z)));
        static void BuildConnectedPavement(MeshRenderer[] all)
        {
            ReadConnections(all);
            foreach(float side in new[]{-1f,1f})
            {
                // Collision bridges the narrow visible contraction joints, as the slab base does.
                var support=new GroundMesh(Vector3.zero);
                var a=V(-42.5f,.0175f,side*WalkStreet);var b=V(42.5f,.0175f,side*WalkStreet);
                var c=V(42.5f,.04f,side*WalkLot);var e=V(-42.5f,.04f,side*WalkLot);
                if(side>0) {support.Face(a,c,b,Color.clear);support.Face(a,e,c,Color.clear);}
                else {support.Face(a,b,c,Color.clear);support.Face(a,c,e,Color.clear);}
                string supportName="Continuous_sidewalk_"+side;
                AddPavementSupport(SaveMesh(support.Mesh(supportName),"Support_"+Safe(supportName)),supportName);
                // Sidewalks reach both side routes, and the central through route. Every private walk and
                // drive meets this single alignment rather than eight disconnected property-length strips.
                var breaks=new SortedSet<float>{-42.5f,-1f,1f,42.5f};
                foreach(var d in connections.Where(d=>d.side==side)) {breaks.Add(d.Left);breaks.Add(d.Right);}
                foreach(var r in all.Where(r=>r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh&&f.sharedMesh.name.StartsWith("DHB_Walk_Front_")&&Mathf.Sign(r.bounds.center.z)==side))
                    if(Mathf.Abs(Mathf.Abs(r.bounds.min.z)-WalkLot)<.04f||Mathf.Abs(Mathf.Abs(r.bounds.max.z)-WalkLot)<.04f)
                    {breaks.Add(r.bounds.min.x);breaks.Add(r.bounds.max.x);}
                var anchors=breaks.Where(x=>x>=-42.5f&&x<=42.5f).ToArray();
                for(int i=0;i<anchors.Length-1;i++)
                {
                    float length=anchors[i+1]-anchors[i];
                    if(anchors[i]>=-1.001f&&anchors[i+1]<=1.001f) continue;
                    int tiles=Mathf.Max(1,Mathf.RoundToInt(length/1.5f));
                    for(int j=1;j<tiles;j++) breaks.Add(anchors[i]+length*j/tiles);
                }
                var xx=breaks.Where(x=>x>=-42.5f&&x<=42.5f).ToArray();int part=0;
                for(int i=0;i<xx.Length-1;i++)
                {
                    float x0=xx[i],x1=xx[i+1];if(x1-x0<.012f||(x0>=-1.001f&&x1<=1.001f)) continue;
                    float inset=.0012f;
                    FittedSurface($"Sidewalk_{side}_{part++:000}",new[]{
                        V(x0+inset,WalkHeight(side*WalkStreet),side*WalkStreet),V(x1-inset,WalkHeight(side*WalkStreet),side*WalkStreet),
                        V(x1-inset,.04f,side*WalkLot),V(x0+inset,.04f,side*WalkLot)});
                }
            }
            foreach(var d in connections)
            {
                // The former kit apron was three metres long and fell below the lawn before the
                // actual street. Fit its throat and positive drainage slope to this street instead.
                FittedSurface("Driveway_apron_"+d.name,new[]{V(d.MouthLeft,.002f,d.side*RoadJoin),V(d.MouthRight,.002f,d.side*RoadJoin),
                    V(d.Right,.0175f,d.side*WalkStreet),V(d.Left,.0175f,d.side*WalkStreet)});
            }
            report.Add("Eight full-width, concrete driveway aprons connect lane → continuous sidewalk crossing → dropped curb → asphalt. No grass medians or submerged apron triangles.");
            report.Add("Both 85 m sidewalk runs connect to the central and side pedestrian routes; 1.5% sidewalk crossfall, fitted joints and separate private entrance walks.");
        }
        static void FittedSurface(string name,Vector3[] polygon)
        {
            // Hull gives consistent XZ winding on the north and south sides of the street.
            var outline=Hull(polygon);var plane=new Plane(polygon[0],polygon[1],polygon[2]);if(plane.normal.y<0) plane=new Plane(-plane.normal,-plane.distance);
            float Height(Vector2 p)=>-(plane.normal.x*p.x+plane.normal.z*p.y+plane.distance)/plane.normal.y;
            var outer=outline.Select(p=>V(p.x,Height(p)-.0025f,p.y)).ToArray();
            var top=new Vector3[outline.Length];
            for(int i=0;i<outline.Length;i++)
            {
                var previous=outline[(i+outline.Length-1)%outline.Length];var current=outline[i];var next=outline[(i+1)%outline.Length];
                var d0=(current-previous).normalized;var d1=(next-current).normalized;
                var n0=new Vector2(d0.y,-d0.x);var n1=new Vector2(d1.y,-d1.x);
                var inner=current-(n0+n1)*(.0025f/Mathf.Max(.15f,1+Vector2.Dot(n0,n1)));
                top[i]=V(inner.x,Height(inner),inner.y);
            }
            var center=top.Aggregate(Vector3.zero,(a,b)=>a+b)/top.Length;
            var builder=new GroundMesh(Vector3.zero);
            for(int i=0;i<top.Length;i++)
            {
                int next=(i+1)%top.Length;var a=top[i];var b=top[next];var oa=outer[i];var ob=outer[next];
                builder.Face(center,b,a,Color.clear);
                builder.Face(a,b,ob,Color.clear);builder.Face(a,ob,oa,Color.clear);
                var ab=oa-Vector3.up*.09f;var bb=ob-Vector3.up*.09f;
                builder.Face(oa,ob,bb,Color.clear);builder.Face(oa,bb,ab,Color.clear);
            }
            var mesh=builder.Mesh(name);
            Register(new Pavement {fitted=true,replace=true,label=name,mesh=mesh,vertices=mesh.vertices,outline=outline,bounds=mesh.bounds,plane=plane});
        }
        static void AddPavementSupport(Mesh mesh,string name)
        {
            var go=new GameObject("Pavement support "+name);go.transform.SetParent(generated,false);
            go.AddComponent<MeshCollider>().sharedMesh=mesh;go.isStatic=true;
        }
        static void BuildConnectedCurbs(MeshRenderer[] all)
        {
            int count=0;
            foreach(float side in new[]{-1f,1f})
            {
                var drives=connections.Where(d=>d.side==side).ToArray();
                float Height(float x)
                {
                    float h=.11f;
                    foreach(var d in drives)
                    {
                        float distance=x<d.MouthLeft?d.MouthLeft-x:x>d.MouthRight?x-d.MouthRight:0;
                        h=Mathf.Min(h,Mathf.Lerp(.009f,.11f,Mathf.SmoothStep(0,1,distance/.70f)));
                    }
                    return h;
                }
                var breaks=new SortedSet<float>{-46,-1.8f,1.8f,46};
                for(float x=-46;x<46;x+=1.5f) breaks.Add(x);
                foreach(var d in drives) foreach(float x in new[]{d.MouthLeft-.70f,d.MouthLeft,d.MouthRight,d.MouthRight+.70f}) breaks.Add(x);
                var xx=breaks.ToArray();
                for(int i=0;i<xx.Length-1;i++)
                {
                    float x0=xx[i],x1=xx[i+1],mid=(x0+x1)*.5f;
                    if(x1-x0<.01f||Mathf.Abs(mid)<1.8f||drives.Any(d=>mid>d.MouthLeft&&mid<d.MouthRight)) continue;
                    var builder=new GroundMesh(Vector3.zero);int steps=Mathf.Max(1,Mathf.CeilToInt((x1-x0)/.15f));
                    Vector3[] Section(float x)
                    {
                        float h=Height(x);return new[]{V(x,-.005f,side*5.13f),V(x,.003f,side*5.34f),V(x,Mathf.Max(.005f,h-.018f),side*5.35f),
                            V(x,h-.004f,side*5.365f),V(x,h,side*5.385f),V(x,h,side*5.52f),V(x,Mathf.Max(0,h-.013f),side*5.54f),V(x,-.025f,side*5.54f)};
                    }
                    for(int j=0;j<steps;j++)
                    {
                        var aa=Section(Mathf.Lerp(x0,x1,j/(float)steps));var bb=Section(Mathf.Lerp(x0,x1,(j+1f)/steps));
                        for(int k=0;k<aa.Length-1;k++)
                        {
                            if(side>0) {builder.Face(aa[k],bb[k+1],bb[k],Color.clear);builder.Face(aa[k],aa[k+1],bb[k+1],Color.clear);}
                            else {builder.Face(aa[k],bb[k],bb[k+1],Color.clear);builder.Face(aa[k],bb[k+1],aa[k+1],Color.clear);}
                        }
                    }
                    string key=$"Curb_{side}_{i:000}";var mesh=SaveMesh(builder.Mesh(key),"Support_"+Safe(key));
                    AppendMetric(mesh,Matrix4x4.identity,PavementMaterial(false,i%4),V(mid,0,side*5.4f));AddPavementSupport(mesh,key);
                    Register(new Pavement {outline=Hull(mesh.vertices),bounds=mesh.bounds,plane=new Plane(Vector3.up,V(0,.003f,0))});count++;
                }
            }
            report.Add($"{count} fitted curb/gutter pours with rounded noses and 70 cm tapered driveway returns; obsolete continuous curb colliders disabled.");
        }
        static void AuditConnections()
        {
            ReadConnections(Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include));Physics.SyncTransforms();int samples=0;
            foreach(var d in connections)
                foreach(float across in new[]{-.36f,0f,.36f}) for(float z=5.2f;z<=9.02f;z+=.12f)
                {
                    var at=V(d.x+across*d.width,1,d.side*z);
                    if(!Physics.Raycast(at,Vector3.down,out var hit,1.1f,~0,QueryTriggerInteraction.Ignore)||hit.point.y<-.006f||hit.point.y>.065f)
                        throw new InvalidOperationException($"Driveway surface/collision gap at {at:F3}: {(hit.collider?hit.collider.name:"no hit")} y={hit.point.y:F4}");
                    samples++;
                }
            foreach(float side in new[]{-1f,1f}) for(float x=-42.4f;x<42.4f;x+=.22f)
            {
                var at=V(x,1,side*8.25f);
                if(!Physics.Raycast(at,Vector3.down,out var hit,1.1f,~0,QueryTriggerInteraction.Ignore)||hit.point.y<.014f||hit.point.y>.09f)
                    throw new InvalidOperationException("Disconnected sidewalk support at "+at.ToString("F3"));
                samples++;
            }
            foreach(var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Include).Where(OriginalCurb))
                if(c.enabled) throw new InvalidOperationException("Continuous legacy curb collision still enabled.");
            report.Add($"PASS {samples} pavement height/collision probes: eight traversable road-to-drive connections and both continuous sidewalks; no raised curb across a driveway.");
        }
        static string Hierarchy(Transform t)=>t.parent?Hierarchy(t.parent)+"/"+t.name:t.name;
        public static void SurveyConnections()
        {
            Directory.CreateDirectory(Output);
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            if(!File.Exists(Output+"/DetroitNeighborhood.before.unity")) File.Copy(ScenePath,Output+"/DetroitNeighborhood.before.unity");
            Capture("before",true);
            Restore();
            var lines=new List<string>();
            foreach(var r in Object.FindObjectsByType<MeshRenderer>().Where(r=>r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh&&
                (f.sharedMesh.name.StartsWith("DHB_Drive_")||f.sharedMesh.name.StartsWith("DHB_Walk_")||f.sharedMesh.name.StartsWith("DHB_Curb_")||r.name=="Low weathered curb"))
                .OrderBy(r=>Hierarchy(r.transform),StringComparer.Ordinal))
            {
                var m=r.GetComponent<MeshFilter>().sharedMesh;
                lines.Add($"{Hierarchy(r.transform)} | enabled={r.enabled} | mesh={m.name} | center={r.bounds.center:F4} size={r.bounds.size:F4} | local={r.transform.localPosition:F4} scale={r.transform.localScale:F4}");
                if(m.name=="DHB_Drive_Apron") lines.Add("  LOCAL HULL "+string.Join(" ",Hull(m.vertices).Select(p=>p.ToString("F4")))+" y="+m.bounds.min.y+".."+m.bounds.max.y);
            }
            File.WriteAllLines(Output+"/source-layout.txt",lines);
            Debug.Log("[DetroitGroundFinish] Connection survey written: "+Output);
        }
    }
}
#endif
