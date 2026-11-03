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
    // 2026-10-30 model upgrade, round 4: the mansion's white masses. The recovered shell's white render is the interior
    // "Warm gallery plaster" (no albedo, a 0.08 normal), shared with the indoor walls inside the same meshes, so outside
    // it read as flat white boxes and the 2026-10-19 shell re-skin left it alone. Here each plaster triangle is classed
    // by rays against the mansion's own geometry (temporary mesh colliders on layer 31, back faces hit): one along its
    // normal and one tilted 45 degrees up, from four points on it. A triangle that reaches open air is exterior and moves
    // to a new submesh with world-metre UVs and a textured exterior render (Flint Plaster001 albedo + normal); interior
    // faces keep the gallery plaster. Per-renderer mesh copies; the originals (mesh and materials) are recorded and put
    // back first on every run. Colliders and gameplay are untouched.
    public static partial class DetroitVisualPolish
    {
        const string RenderRecord=AssetRoot+"/mansion-render-originals.txt";
        const string MansionRoot="10 Original mansion";
        public const string MansionOutput=ModelUpgradeReview.Output+"/Detroit";
        static Material GalleryPlaster=>AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/MansionLuxury20261019/Materials/Warm gallery plaster - Flint Plaster001.mat")
            ??throw new InvalidOperationException("Missing gallery plaster material.");

        static Material ExteriorRender
        {
            get
            {
                var m=Mat("Mansion exterior render",new Color(.93f,.92f,.89f),.14f);
                const string set="Assets/_Project/WhiteParty/Textures/Plaster001/Plaster001_1K-JPG_";
                var albedo=AssetDatabase.LoadAssetAtPath<Texture2D>(set+"Color.jpg");var normal=AssetDatabase.LoadAssetAtPath<Texture2D>(set+"NormalGL.jpg");
                if(!albedo||!normal) throw new InvalidOperationException("Missing Plaster001 textures.");
                m.SetTexture("_BaseMap",albedo);m.SetTextureScale("_BaseMap",Vector2.one);
                m.SetTexture("_BumpMap",normal);m.SetFloat("_BumpScale",.6f);m.EnableKeyword("_NORMALMAP");
                EditorUtility.SetDirty(m);return m;
            }
        }

        static void RestoreMansionRender()
        {
            if(!File.Exists(RenderRecord)) return;
            foreach(var line in File.ReadAllLines(RenderRecord))
            {
                var parts=line.Split('\t');if(parts.Length!=3) continue;
                var r=Resolve<MeshRenderer>(parts[0]);var mesh=Resolve<Mesh>(parts[1]);
                var mats=parts[2].Split(';').Select(Resolve<Material>).ToArray();
                if(!r||!mesh||mats.Any(m=>!m)) continue;
                r.GetComponent<MeshFilter>().sharedMesh=mesh;r.sharedMaterials=mats;
            }
        }

        static IEnumerable<MeshRenderer> MansionPlasterRenderers(){var plaster=GalleryPlaster;return Object.FindObjectsByType<MeshRenderer>()
            .Where(r=>r.enabled&&r.transform.root.name.StartsWith(MansionRoot,StringComparison.Ordinal)&&r.sharedMaterials.Contains(plaster)
                &&r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh)
            .OrderBy(r=>PathOf(r.transform),StringComparer.Ordinal);}

        static void ApplyMansionRender()
        {
            var plaster=GalleryPlaster;var exterior=ExteriorRender;
            var record=new List<string>();
            var blockers=new List<GameObject>();
            bool backfaces=Physics.queriesHitBackfaces;
            try
            {
                foreach(var r in Object.FindObjectsByType<MeshRenderer>().Where(r=>r.enabled&&(r.transform.root.name.StartsWith(MansionRoot,StringComparison.Ordinal)
                    ||r.transform.root.name.StartsWith("25 Layout fix",StringComparison.Ordinal)||r.transform.root.name.StartsWith("26 Mansion interior",StringComparison.Ordinal))))
                {
                    if(!r.TryGetComponent<MeshFilter>(out var f)||!f.sharedMesh) continue;
                    var go=new GameObject("Temporary render-class blocker"){layer=31};
                    go.transform.SetPositionAndRotation(r.transform.position,r.transform.rotation);go.transform.localScale=r.transform.lossyScale;
                    go.AddComponent<MeshCollider>().sharedMesh=f.sharedMesh;blockers.Add(go);
                }
                Physics.SyncTransforms();Physics.queriesHitBackfaces=true;
                int changed=0,outside=0,inside=0;var tops=new List<(int owner,Vector3 a,Vector3 b,Vector3 c)>();int piece=0;
                foreach(var r in MansionPlasterRenderers().ToList())
                {
                    piece++;
                    if(r.sharedMaterials.Contains(exterior)) throw new InvalidOperationException(PathOf(r.transform)+" still carries the exterior render: its original was not restored.");
                    var filter=r.GetComponent<MeshFilter>();var source=filter.sharedMesh;var T=r.transform.localToWorldMatrix;
                    var verts=source.vertices;var normals=source.normals;
                    var outsideTris=new List<int>[source.subMeshCount];
                    for(int s=0;s<source.subMeshCount&&s<r.sharedMaterials.Length;s++)
                    {
                        outsideTris[s]=new List<int>();
                        if(r.sharedMaterials[s]!=plaster) continue;
                        var t=source.GetTriangles(s);
                        for(int k=0;k<t.Length;k+=3)
                        {
                            Vector3 a=T.MultiplyPoint3x4(verts[t[k]]),b=T.MultiplyPoint3x4(verts[t[k+1]]),c=T.MultiplyPoint3x4(verts[t[k+2]]);
                            var n=normals.Length==verts.Length?T.MultiplyVector(normals[t[k]]+normals[t[k+1]]+normals[t[k+2]]).normalized:Vector3.Cross(b-a,c-a).normalized;
                            if(n.sqrMagnitude<.5f) continue;
                            var centre=(a+b+c)/3f;int open=0;
                            foreach(var p in new[]{centre,Vector3.Lerp(centre,a,.6f),Vector3.Lerp(centre,b,.6f),Vector3.Lerp(centre,c,.6f)})
                            {
                                var o=p+n*.03f;var up=(n+Vector3.up).normalized;
                                if(!Physics.Raycast(o,n,40f,1<<31,QueryTriggerInteraction.Ignore)||(up.sqrMagnitude>.5f&&n.y>-.5f&&!Physics.Raycast(o,up,40f,1<<31,QueryTriggerInteraction.Ignore))) open++;
                            }
                            if(open>=3)
                            {
                                outsideTris[s].AddRange(new[]{t[k],t[k+1],t[k+2]});outside++;
                                if(Vector3.Cross(b-a,c-a).normalized.y>.9f) tops.Add((piece,a,b,c));
                            }
                            else inside++;
                        }
                    }
                    if(outsideTris.All(l=>l.Count==0)) continue;
                    record.Add(GlobalObjectId.GetGlobalObjectIdSlow(r)+"\t"+GlobalObjectId.GetGlobalObjectIdSlow(source)+"\t"+string.Join(";",r.sharedMaterials.Select(m=>GlobalObjectId.GetGlobalObjectIdSlow(m).ToString())));
                    filter.sharedMesh=SplitExterior(r,source,outsideTris);
                    r.sharedMaterials=r.sharedMaterials.Concat(new[]{exterior}).ToArray();
                    changed++;
                }
                File.WriteAllLines(RenderRecord,record);
                AddMansionCopings(tops);
                counts["Mansion shell pieces with an exterior render"]=changed;
                report.Add($"Mansion render: {outside} plaster triangles face open air ({inside} stay interior) across {changed} shell renderers; textured exterior render on its own submesh.");
            }
            finally
            {
                Physics.queriesHitBackfaces=backfaces;
                foreach(var b in blockers) Object.DestroyImmediate(b);
            }
        }

        static Material MansionCoping=>Mat("Mansion coping dark bronze",new Color(.16f,.13f,.10f),.42f,.55f);

        // Metal copings where an exterior top face stops: boundary edges of each piece's welded up-facing exterior
        // triangles, kept only where nothing rises just outboard (a wall going on up) and the surface drops away beyond
        // (not a seam with the next piece). Called while the layer-31 blockers exist.
        static void AddMansionCopings(List<(int owner,Vector3 a,Vector3 b,Vector3 c)> tops)
        {
            Vector3Int K(Vector3 p)=>new Vector3Int(Mathf.RoundToInt(p.x*100),Mathf.RoundToInt(p.y*100),Mathf.RoundToInt(p.z*100));
            int pieces=0;float metres=0;
            foreach(var group in tops.GroupBy(t=>t.owner))
            {
                var edges=new Dictionary<(Vector3Int,Vector3Int),(Vector3 a,Vector3 b,Vector3 centre,int count)>();
                foreach(var (_,a,b,c) in group)
                {
                    var centre=(a+b+c)/3f;
                    foreach(var (p,q) in new[]{(a,b),(b,c),(c,a)})
                    {
                        var ka=K(p);var kb=K(q);bool first=ka.x!=kb.x?ka.x<kb.x:ka.y!=kb.y?ka.y<kb.y:ka.z<kb.z;var key=first?(ka,kb):(kb,ka);
                        edges[key]=edges.TryGetValue(key,out var e)?(e.a,e.b,e.centre,e.count+1):(p,q,centre,1);
                    }
                }
                foreach(var e in edges.Values.Where(e=>e.count==1))
                {
                    var along=e.b-e.a;float len=along.magnitude;if(len<.4f) continue;
                    var mid=(e.a+e.b)*.5f;var dir=along/len;
                    var outward=Vector3.Cross(Vector3.up,dir);if(Vector3.Dot(outward,mid-e.centre)<0) outward=-outward;
                    if(Physics.Raycast(mid+Vector3.up*.25f-outward*.05f,outward,.3f,1<<31,QueryTriggerInteraction.Ignore)) continue;   // a wall rises here
                    if(Physics.Raycast(mid+outward*.12f+Vector3.up*.05f,Vector3.down,.35f,1<<31,QueryTriggerInteraction.Ignore)) continue;   // flush with the next surface
                    var q=Quaternion.LookRotation(dir,Vector3.up);
                    void Put(Vector3 centre,Vector3 size){var cell=CellMesh(mid,MansionCoping);cell.mesh.SoftBox(centre-cell.origin,size,.006f,q);}
                    // Cap over the edge (0.09 inboard to 0.05 proud), then a fascia turned down the face.
                    Put(mid+Vector3.up*.025f+outward*-.02f,new Vector3(.14f,.05f,len+.1f));
                    Put(mid+Vector3.up*-.045f+outward*.043f,new Vector3(.014f,.15f,len+.1f));
                    pieces++;metres+=len;
                }
            }
            counts["Mansion copings"]=pieces;
            report.Add($"Mansion copings: {pieces} runs, {metres:F0} m of dark bronze cap and fascia on exposed top edges.");
        }

        // The source mesh plus one submesh: the exterior triangles leave their old submesh and are re-emitted with their own
        // vertices, UVs projected from world metres (2 m per texture repeat) on the face's dominant axis.
        static Mesh SplitExterior(MeshRenderer r,Mesh source,List<int>[] outsideTris)
        {
            var T=r.transform.localToWorldMatrix;
            var v=new List<Vector3>(source.vertices);var n=new List<Vector3>(source.normals);var tg=new List<Vector4>(source.tangents);
            var uv=new List<Vector2>(source.uv);var uv2=new List<Vector2>(source.uv2);var col=new List<Color>(source.colors);
            int count=v.Count;bool hasN=n.Count==count,hasT=tg.Count==count,hasUv=uv.Count==count,hasUv2=uv2.Count==count,hasC=col.Count==count;
            if(!hasUv){uv=Enumerable.Repeat(Vector2.zero,count).ToList();hasUv=true;}
            var subs=new List<int[]>();var added=new List<int>();
            for(int s=0;s<source.subMeshCount;s++)
            {
                var t=source.GetTriangles(s);var drop=outsideTris[s];
                if(drop==null||drop.Count==0){subs.Add(t);continue;}
                var set=new HashSet<(int,int,int)>();for(int k=0;k<drop.Count;k+=3) set.Add((drop[k],drop[k+1],drop[k+2]));
                var keep=new List<int>();
                for(int k=0;k<t.Length;k+=3)
                {
                    if(!set.Contains((t[k],t[k+1],t[k+2]))){keep.Add(t[k]);keep.Add(t[k+1]);keep.Add(t[k+2]);continue;}
                    var w=T.MultiplyVector(Vector3.Cross(v[t[k+1]]-v[t[k]],v[t[k+2]]-v[t[k]]));
                    var axis=new Vector3(Mathf.Abs(w.x),Mathf.Abs(w.y),Mathf.Abs(w.z));
                    for(int j=0;j<3;j++)
                    {
                        int i=t[k+j];var p=T.MultiplyPoint3x4(v[i]);
                        Vector2 q=axis.y>=axis.x&&axis.y>=axis.z?new Vector2(p.x,p.z):axis.x>=axis.z?new Vector2(p.z,p.y):new Vector2(p.x,p.y);
                        added.Add(v.Count);v.Add(v[i]);uv.Add(q/2f);
                        if(hasN) n.Add(n[i]);if(hasT) tg.Add(tg[i]);if(hasUv2) uv2.Add(uv2[i]);if(hasC) col.Add(col[i]);
                    }
                }
                subs.Add(keep.ToArray());
            }
            subs.Add(added.ToArray());
            var mesh=new Mesh{name=source.name+" exterior render",indexFormat=v.Count>65000?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16};
            mesh.SetVertices(v);if(hasN) mesh.SetNormals(n);mesh.SetUVs(0,uv);if(hasUv2) mesh.SetUVs(1,uv2);if(hasC) mesh.SetColors(col);
            mesh.subMeshCount=subs.Count;for(int s=0;s<subs.Count;s++) mesh.SetTriangles(subs[s],s,false);
            mesh.RecalculateBounds();
            if(hasT) mesh.SetTangents(tg); else mesh.RecalculateTangents();
            string id=GlobalObjectId.GetGlobalObjectIdSlow(r).ToString();string hash;
            using(var sha=System.Security.Cryptography.SHA256.Create()) hash=BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(id))).Replace("-","").Substring(0,16);
            return SaveMesh(mesh,"Render_"+hash);
        }

        [MenuItem("ProjectHollywood/Detroit/Give the mansion an exterior render and verify")]
        public static void ImproveMansionRender()=>VerifyNeighborhoodPass("mansion",CaptureMansion);

        // The stoop pass's verify, generalised: validation baseline, before shots, apply twice, save, validation, occlusion, after shots.
        static void VerifyNeighborhoodPass(string name,Action<string> capture)
        {
            Directory.CreateDirectory(StoopOutput);
            if(!File.Exists(StoopOutput+"/DetroitNeighborhood.before-"+name+".unity"))File.Copy(ScenePath,StoopOutput+"/DetroitNeighborhood.before-"+name+".unity");
            Expansion.ExpansionValidation.Run();string validation=Expansion.ExpansionBuilder.Report+"/validation.txt";
            File.Copy(validation,StoopOutput+"/validation-before-"+name+".txt",true);var baseline=Failures(validation);
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            if(!Directory.Exists(StoopOutput+"/"+name+"_before_inspection"))capture(name+"_before");
            string signature=GameplaySignature();int lights=Object.FindObjectsByType<Light>().Length;long before=VisibleTriangles();
            ApplyToOpenScene();long triangles=VisibleTriangles();int nodes=root.GetComponentsInChildren<MeshRenderer>().Length;
            if(signature!=GameplaySignature())throw new InvalidOperationException(name+" pass changed gameplay.");
            ApplyToOpenScene();
            if(triangles!=VisibleTriangles()||nodes!=root.GetComponentsInChildren<MeshRenderer>().Length)throw new InvalidOperationException(name+" pass repeat accumulates or loses geometry.");
            if(signature!=GameplaySignature()||lights!=Object.FindObjectsByType<Light>().Length)throw new InvalidOperationException(name+" pass changed gameplay or lights.");
            AuditAssets();
            report.Add($"PASS stable repeat. Visible triangles {before:N0} -> {VisibleTriangles():N0} ({VisibleTriangles()-before:+#,0;-#,0;0}).");
            AssetDatabase.SaveAssets();var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            Expansion.ExpansionValidation.Run();File.Copy(validation,StoopOutput+"/validation-after-"+name+".txt",true);
            if(!baseline.SequenceEqual(Failures(validation)))throw new InvalidOperationException(name+" pass changed traversal findings.");
            OcclusionCullingBake.BakeDetroit();EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            if(signature!=GameplaySignature())throw new InvalidOperationException("Saved "+name+" pass changed gameplay.");
            AuditAssets();capture(name+"_after");
            report.Add($"PASS saved/baked gameplay signature {signature}; {lights} lights unchanged; traversal findings unchanged ({baseline.Length} existing).");
            File.WriteAllLines(StoopOutput+"/report-"+name+".txt",report);Debug.Log("[DetroitPolish "+name+"] "+string.Join(" | ",report.TakeLast(6)));
        }

        // Matched pairs in one process: the largest exterior-render wall faces (12 m apart) framed square on, first with
        // the recorded original meshes and materials put back in memory, then from the saved scene. Nothing is saved.
        [MenuItem("ProjectHollywood/Detroit/Capture mansion render before and after")]
        public static void CaptureMansionPair()
        {
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);Physics.SyncTransforms();
            var faces=new List<(Vector3 c,Vector3 n,float area)>();
            foreach(var r in MansionPlasterRenderers())
            {
                var mesh=r.GetComponent<MeshFilter>().sharedMesh;var mats=r.sharedMaterials;
                if(mats.Length==0||mats[mats.Length-1].name!="Mansion exterior render"||mesh.subMeshCount!=mats.Length) continue;
                var T=r.transform.localToWorldMatrix;var v=mesh.vertices;var t=mesh.GetTriangles(mesh.subMeshCount-1);
                for(int k=0;k<t.Length;k+=3)
                {
                    Vector3 a=T.MultiplyPoint3x4(v[t[k]]),b=T.MultiplyPoint3x4(v[t[k+1]]),c=T.MultiplyPoint3x4(v[t[k+2]]);var x=Vector3.Cross(b-a,c-a);
                    var n=x.normalized;if(Mathf.Abs(n.y)>.5f) continue;
                    faces.Add(((a+b+c)/3f,n,x.magnitude*.5f));
                }
            }
            float Ground(Vector3 p)=>Physics.Raycast(p+Vector3.up*30f,Vector3.down,out var hit,60f,~(1<<31),QueryTriggerInteraction.Ignore)?hit.point.y:0f;
            var picked=new List<(Vector3 c,Vector3 n)>();
            foreach(var f in faces.OrderByDescending(f=>f.area))
            {
                if(picked.Count>=8) break;
                if(picked.Any(p=>Vector3.Distance(p.c,f.c)<12f)) continue;
                // The camera must stand outside: the face's normal can point either way on thin walls, so test both.
                foreach(var dir in new[]{f.n,-f.n})
                {
                    var flat=new Vector3(dir.x,0,dir.z).normalized;
                    var candidates=new[]{9f,13f,18f,6f}.Select(d=>{var p=f.c+flat*d;p.y=Ground(p)+1.7f;return p;}).ToArray();
                    var eye=ModelUpgradeReview.ClearEye(f.c,1.5f,candidates);
                    if(Physics.CheckSphere(eye,.3f)||Physics.Raycast(eye,(f.c-eye).normalized,Vector3.Distance(eye,f.c)-1.5f)) continue;
                    picked.Add((f.c,flat));break;
                }
            }
            var shots=picked.Select((p,i)=>{var eye=p.c+p.n*11f;eye.y=Ground(eye)+1.7f;
                eye=ModelUpgradeReview.ClearEye(p.c,1.5f,new[]{9f,13f,18f,6f}.Select(d=>{var q=p.c+p.n*d;q.y=Ground(q)+1.7f;return q;}).ToArray());
                return ($"{i+1:00}_render_wall",eye,new Vector3(p.c.x,Mathf.Max(p.c.y,Ground(p.c)+2.5f),p.c.z));}).ToList();
            var all=MansionPlasterRenderers().Select(r=>r.bounds).ToList();var bb=all[0];foreach(var x in all)bb.Encapsulate(x);
            shots.Add(("09_mansion_aerial_south",bb.center+new Vector3(-28f,32f,-48f),bb.center));
            shots.Add(("10_mansion_aerial_north",bb.center+new Vector3(30f,30f,50f),bb.center));
            RestoreMansionRender();
            foreach(var r in Object.FindObjectsByType<MeshRenderer>().Where(r=>r.sharedMaterial&&r.sharedMaterial.name=="Mansion coping dark bronze")) r.enabled=false;
            ModelUpgradeReview.Shoot("Detroit","mansion2_before",shots,1f);
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            ModelUpgradeReview.Shoot("Detroit","mansion2_after",shots,1f);
        }

        [MenuItem("ProjectHollywood/Detroit/Capture mansion exterior views")]
        public static void CaptureSavedMansion(){EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);CaptureMansion(Environment.GetEnvironmentVariable("MU_LABEL") is {Length:>0} l?l:"mansion_after");}

        // Eight standing views round the mansion shell and two raised three-quarter views; a clear line picked per view.
        static void CaptureMansion(string label)
        {
            var shell=MansionPlasterRenderers().Where(r=>PathOf(r.transform).Contains("Recovered mansion pieces")).Select(r=>r.bounds).ToList();
            if(shell.Count==0) throw new InvalidOperationException("No mansion shell.");
            var b=shell[0];foreach(var x in shell)b.Encapsulate(x);
            var shots=new List<(string,Vector3,Vector3)>();
            Physics.SyncTransforms();
            float Ground(Vector3 p)=>Physics.Raycast(p+Vector3.up*30f,Vector3.down,out var hit,60f,~(1<<31),QueryTriggerInteraction.Ignore)?hit.point.y:0f;
            for(int i=0;i<8;i++)
            {
                var dir=Quaternion.Euler(0,i*45f+20f,0)*Vector3.forward;
                var edge=b.center+Vector3.Scale(dir,b.extents);var at=new Vector3(edge.x,b.min.y+4.5f,edge.z);
                var candidates=new[]{10f,16f,22f,7f}.Select(d=>{var p=edge+dir*d;p.y=Ground(p)+1.7f;return p;}).ToArray();
                shots.Add(($"{i+1:00}_mansion_{Mathf.RoundToInt(i*45f+20f):000}deg",ModelUpgradeReview.ClearEye(at,4f,candidates),at));
            }
            shots.Add(("09_mansion_aerial_south",b.center+new Vector3(-28f,32f,-48f),b.center));
            shots.Add(("10_mansion_aerial_north",b.center+new Vector3(30f,30f,50f),b.center));
            ModelUpgradeReview.Shoot("Detroit",label,shots,1f);
        }
    }
}
#endif
