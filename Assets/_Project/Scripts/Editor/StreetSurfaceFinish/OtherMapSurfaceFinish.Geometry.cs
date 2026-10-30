#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.SurfaceArt
{
    public static partial class OtherMapSurfaceFinish
    {
        [Serializable] sealed class SourceState {public string id;public bool enabled;public string[] materials;public string[] colliders;}
        [Serializable] sealed class SourceStates {public List<SourceState> items=new List<SourceState>();}
        static string activeMap;
        static Transform generated;
        static SourceStates states;
        static readonly List<string> report=new List<string>();
        static readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();
        static readonly List<(Vector3 p,float min,float max,string label)> probes=new List<(Vector3,float,float,string)>();
        static readonly Dictionary<Material,Builder> edgeBatches=new Dictionary<Material,Builder>();
        static string Folder=>AssetRoot+"/"+activeMap;
        static string StateFile=>Folder+"/source-state.json";
        static string Id(Object o)=>GlobalObjectId.GetGlobalObjectIdSlow(o).ToString();
        static T Resolve<T>(string id) where T:Object=>GlobalObjectId.TryParse(id,out var key)?GlobalObjectId.GlobalObjectIdentifierToObjectSlow(key) as T:null;
        static void Ensure(string path)
        {
            if(AssetDatabase.IsValidFolder(path)) return;
            Ensure(Path.GetDirectoryName(path).Replace('\\','/'));AssetDatabase.CreateFolder(Path.GetDirectoryName(path).Replace('\\','/'),Path.GetFileName(path));
        }
        static void Restore()
        {
            if(File.Exists(StateFile)) foreach(var s in JsonUtility.FromJson<SourceStates>(File.ReadAllText(StateFile)).items)
            {
                var r=Resolve<MeshRenderer>(s.id);if(!r) continue;r.enabled=s.enabled;r.sharedMaterials=s.materials.Select(Resolve<Material>).ToArray();
                foreach(var id in s.colliders??Array.Empty<string>()) {var c=Resolve<Collider>(id);if(c) c.enabled=true;}
            }
            var previous=GameObject.Find(RootName);if(previous) Object.DestroyImmediate(previous);
        }
        static void Remember(MeshRenderer r,bool hide=false,bool collision=false)
        {
            string id=Id(r);var s=states.items.FirstOrDefault(s=>s.id==id);
            if(s==null) {s=new SourceState{id=id,enabled=r.enabled,materials=r.sharedMaterials.Select(Id).ToArray(),colliders=Array.Empty<string>()};states.items.Add(s);}
            if(hide) r.enabled=false;
            if(collision)
            {
                var cc=r.GetComponents<Collider>().Where(c=>c.enabled).ToArray();s.colliders=s.colliders.Concat(cc.Select(Id)).Distinct().ToArray();
                foreach(var c in cc) c.enabled=false;
            }
        }
        static bool AllowedCollision(Collider c)
        {
            if(c.transform.root.name==RootName) return true;
            if(activeMap=="AfterParty") return c.name=="Ave sidewalk north"||c.name=="Ave sidewalk south";
            if(c.name!="Sidewalk") return false;
            var b=c.TryGetComponent<MeshRenderer>(out var renderer)?renderer.bounds:c.bounds;
            return Mathf.Abs(Mathf.Abs(b.center.x)-9.75f)<.03f&&Mathf.Abs(Mathf.Abs(b.center.z)-7.25f)<.03f ||
                b.center.x>9.2f&&b.center.x<9.3f&&b.center.z>50&&b.size.z>85;
        }
        static Mesh Save(Mesh fresh,string name)
        {
            string key=new string(name.Select(c=>char.IsLetterOrDigit(c)||c=='_'?c:'_').ToArray());string path=Folder+"/Meshes/"+key+".asset";
            var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(!old) {AssetDatabase.CreateAsset(fresh,path);return fresh;}
            EditorUtility.CopySerialized(fresh,old);old.name=key;EditorUtility.SetDirty(old);Object.DestroyImmediate(fresh);return old;
        }
        static Material Clone(string key,Material source)
        {
            if(materials.TryGetValue(key,out var m)) return m;
            string path=Folder+"/Materials/"+key+".mat";m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m) {m=new Material(source);AssetDatabase.CreateAsset(m,path);}else {m.shader=source.shader;m.CopyPropertiesFromMaterial(source);}
            m.name=activeMap+" "+key;m.enableInstancing=true;EditorUtility.SetDirty(m);return materials[key]=m;
        }
        static Material Concrete()
        {
            var source=AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/DetroitGroundFinish/Materials/Broom_concrete_1.mat");
            if(!source) throw new InvalidOperationException("Existing broom concrete finish missing.");
            return Clone("Broom_concrete",source);
        }
        static Material Joint()
        {
            var m=Clone("Concrete_score",Concrete());m.SetColor("_BaseColor",new Color(.32f,.31f,.29f));m.SetColor("_FlatColor",new Color(.11f,.10f,.09f));return m;
        }
        static Material SourceMaterial(MeshRenderer[] all,string name)
        {var r=all.FirstOrDefault(r=>r.name==name&&r.sharedMaterial);if(!r) throw new InvalidOperationException("Missing surface material: "+name);return r.sharedMaterial;}
        sealed class Builder
        {
            public readonly List<Vector3> v=new List<Vector3>();public readonly List<Vector2> uv=new List<Vector2>();public readonly List<int> ii=new List<int>();
            readonly List<Color> colors=new List<Color>();
            readonly List<(int index,Vector3 normal)> sourceNormals=new List<(int,Vector3)>();
            public void Face(Vector3 a,Vector3 b,Vector3 c)
            {int i=v.Count;v.AddRange(new[]{a,b,c});uv.AddRange(new[]{new Vector2(a.x,a.z),new Vector2(b.x,b.z),new Vector2(c.x,c.z)});colors.AddRange(new[]{Color.clear,Color.clear,Color.clear});ii.AddRange(new[]{i,i+1,i+2});}
            public void Up(Vector3 a,Vector3 b,Vector3 c) {if(Vector3.Cross(b-a,c-a).y<0) Face(a,c,b);else Face(a,b,c);}
            public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d) {Up(a,b,c);Up(a,c,d);}
            public void Instance(Mesh mesh,Matrix4x4 matrix)
            {
                int start=v.Count;var points=mesh.vertices;var sourceUV=mesh.uv;var nn=mesh.normals;var sourceColors=mesh.colors;var normalMatrix=matrix.inverse.transpose;
                for(int i=0;i<points.Length;i++) {v.Add(matrix.MultiplyPoint3x4(points[i]));uv.Add(sourceUV.Length==points.Length?sourceUV[i]:Vector2.zero);colors.Add(sourceColors.Length==points.Length?sourceColors[i]:Color.white);sourceNormals.Add((start+i,nn.Length==points.Length?normalMatrix.MultiplyVector(nn[i]).normalized:Vector3.up));}
                ii.AddRange(mesh.triangles.Select(i=>start+i));
            }
            public Mesh Mesh(string name)
            {
                var m=new Mesh{name=name,indexFormat=v.Count>65000?IndexFormat.UInt32:IndexFormat.UInt16};m.SetVertices(v);m.SetUVs(0,uv);m.SetColors(colors);m.SetTriangles(ii,0);m.RecalculateNormals();
                if(sourceNormals.Count>0) {var normals=m.normals;foreach(var item in sourceNormals) normals[item.index]=item.normal.sqrMagnitude>.5f?item.normal:Vector3.up;m.normals=normals;}
                m.RecalculateTangents();m.RecalculateBounds();return m;
            }
        }
        static Builder Batch(Material m)
        {if(!edgeBatches.TryGetValue(m,out var b)) edgeBatches[m]=b=new Builder();return b;}
        static Mesh Emit(string name,Mesh mesh,Material material,bool collision=false)
        {
            mesh=Save(mesh,name);var go=new GameObject(name);go.transform.SetParent(generated,false);
            if(material) {go.AddComponent<MeshFilter>().sharedMesh=mesh;var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=material;r.shadowCastingMode=ShadowCastingMode.Off;GameObjectUtility.SetStaticEditorFlags(go,StaticEditorFlags.BatchingStatic|StaticEditorFlags.OccludeeStatic|StaticEditorFlags.ReflectionProbeStatic);}
            if(collision) go.AddComponent<MeshCollider>().sharedMesh=mesh;
            return mesh;
        }
        static void Rectangle(string name,float x0,float z0,float x1,float z1,Func<float,float,float> height,Material material,bool collision=true,bool joints=true,float step=.35f)
        {
            int nx=Mathf.Max(1,Mathf.CeilToInt((x1-x0)/step)),nz=Mathf.Max(1,Mathf.CeilToInt((z1-z0)/step));var b=new Builder();
            Vector3 P(float x,float z)=>V(x,height(x,z),z);
            for(int i=0;i<nx;i++) for(int j=0;j<nz;j++)
            {
                float xa=Mathf.Lerp(x0,x1,i/(float)nx),xb=Mathf.Lerp(x0,x1,(i+1f)/nx),za=Mathf.Lerp(z0,z1,j/(float)nz),zb=Mathf.Lerp(z0,z1,(j+1f)/nz);
                b.Quad(P(xa,za),P(xb,za),P(xb,zb),P(xa,zb));
            }
            void Side(Vector3 a,Vector3 e)
            {b.Face(a,e,e-Vector3.up*.10f);b.Face(a,e-Vector3.up*.10f,a-Vector3.up*.10f);}
            Side(P(x0,z0),P(x0,z1));Side(P(x0,z1),P(x1,z1));Side(P(x1,z1),P(x1,z0));Side(P(x1,z0),P(x0,z0));
            Emit(name,b.Mesh(name),material,collision);
            if(!joints) return;
            bool alongX=x1-x0>z1-z0;float length=alongX?x1-x0:z1-z0;int tiles=Mathf.Max(1,Mathf.RoundToInt(length/1.5f));
            var score=Batch(Joint());
            for(int i=1;i<tiles;i++)
            {
                float t=i/(float)tiles;
                if(alongX) {float x=Mathf.Lerp(x0,x1,t);for(float z=z0;z<z1;z+=.18f) {float end=Mathf.Min(z1,z+.18f);score.Quad(P(x-.0012f,z)+Vector3.up*.0006f,P(x+.0012f,z)+Vector3.up*.0006f,P(x+.0012f,end)+Vector3.up*.0006f,P(x-.0012f,end)+Vector3.up*.0006f);}}
                else {float z=Mathf.Lerp(z0,z1,t);for(float x=x0;x<x1;x+=.18f) {float end=Mathf.Min(x1,x+.18f);score.Quad(P(x,z-.0012f)+Vector3.up*.0006f,P(end,z-.0012f)+Vector3.up*.0006f,P(end,z+.0012f)+Vector3.up*.0006f,P(x,z+.0012f)+Vector3.up*.0006f);}}
            }
        }
        static void CopyMetric(MeshRenderer r,Material material,string name,bool collision=false)
        {
            Remember(r,true);var m=Object.Instantiate(r.GetComponent<MeshFilter>().sharedMesh);var matrix=r.localToWorldMatrix;var points=m.vertices.Select(matrix.MultiplyPoint3x4).ToArray();
            m.vertices=points;m.uv=points.Select(p=>new Vector2(p.x,p.z)).ToArray();m.colors=new Color[points.Length];m.RecalculateNormals();m.RecalculateTangents();m.RecalculateBounds();Emit(name,m,material,collision);
        }
        static void Fan(string name,Vector3[] p,Material material)
        {
            var b=new Builder();var center=p.Aggregate(Vector3.zero,(a,c)=>a+c)/p.Length;
            for(int i=0;i<p.Length;i++) {var a=p[i];var c=p[(i+1)%p.Length];b.Up(center,a,c);b.Face(a,c,c-Vector3.up*.09f);b.Face(a,c-Vector3.up*.09f,a-Vector3.up*.09f);}
            Emit(name,b.Mesh(name),material,true);
        }
        static void Curb(string name,Vector3 a,Vector3 e,Vector3 outward,Func<float,float> height,Material material,bool collision=true)
        {
            var b=new Builder();float len=Vector3.Distance(a,e);int steps=Mathf.CeilToInt(len/.25f);
            Vector3[] Section(float t)
            {
                var p=Vector3.Lerp(a,e,t);float h=height(t);
                return new[]{p+outward*.19f+Vector3.up*.012f,p+outward*.085f+Vector3.up*.012f,p+outward*.080f+Vector3.up*Mathf.Max(.012f,h-.018f),
                    p+outward*.060f+Vector3.up*(h-.004f),p+outward*.04f+Vector3.up*h,p-outward*.08f+Vector3.up*h,p-outward*.10f-Vector3.up*.015f};
            }
            for(int i=0;i<steps;i++)
            {
                var aa=Section(i/(float)steps);var bb=Section((i+1f)/steps);
                for(int j=0;j<aa.Length-1;j++)
                {
                    bool reverse=Vector3.Cross(e-a,outward).y>0;
                    if(reverse) {b.Face(aa[j],bb[j+1],bb[j]);b.Face(aa[j],aa[j+1],bb[j+1]);}
                    else {b.Face(aa[j],bb[j],bb[j+1]);b.Face(aa[j],bb[j+1],aa[j+1]);}
                }
            }
            Emit(name,b.Mesh(name),material,collision);
        }
        static void CheckSurfaces()
        {
            Physics.SyncTransforms();var failures=new List<string>();
            foreach(var probe in probes)
                if(!Physics.Raycast(probe.p+Vector3.up*1.2f,Vector3.down,out var hit,1.5f,~0,QueryTriggerInteraction.Ignore)||hit.point.y<probe.min||hit.point.y>probe.max)
                    failures.Add($"Surface support {probe.label} at {probe.p:F3}: {(hit.collider?hit.collider.name:"no hit")} y={hit.point.y:F4} expected {probe.min}..{probe.max}");
            File.WriteAllLines(Output+"/"+activeMap+"/surface-probes.txt",new[]{$"{probes.Count} samples; {failures.Count} failures"}.Concat(failures));
            if(failures.Count>0) throw new InvalidOperationException(string.Join(" | ",failures.Take(12)));
            report.Add($"PASS {probes.Count} height and collision samples across sidewalks, driveways, thresholds and path junctions.");
            foreach(var r in GameObject.Find(RootName).GetComponentsInChildren<MeshRenderer>())
            {
                if(!r.sharedMaterial||!r.sharedMaterial.shader||r.sharedMaterial.shader.name.Contains("InternalError")) throw new InvalidOperationException("Invalid local surface material.");
                var m=r.GetComponent<MeshFilter>().sharedMesh;
                foreach(var p in m.vertices) if(!float.IsFinite(p.x)||!float.IsFinite(p.y)||!float.IsFinite(p.z)) throw new InvalidOperationException("Invalid surface vertex.");
                foreach(var n in m.normals) if(!float.IsFinite(n.x)||!float.IsFinite(n.y)||!float.IsFinite(n.z)||n.sqrMagnitude<.5f) throw new InvalidOperationException("Invalid surface normal.");
            }
        }
        public static void PreviewBoth()=>Run(false);
        public static void ApplyAndVerifyBoth()=>Run(true);
        static void Run(bool final)
        {
            ProtectMansion();var previewErrors=new List<string>();
            foreach(var map in Maps)
            {
                try
                {
                activeMap=map;string dir=Output+"/"+map;Directory.CreateDirectory(dir);Ensure(Folder+"/Meshes");Ensure(Folder+"/Materials");
                if(final) Validate(map,dir+"/validation-before.txt");
                var scene=EditorSceneManager.OpenScene(MapPath(map),OpenSceneMode.Single);string signature=Signature();int lights=Object.FindObjectsByType<Light>().Length;
                ApplyOpen();string first=Inventory();File.WriteAllLines(dir+"/first-application.txt",report);ApplyOpen();string second=Inventory();
                if(first!=second) {File.WriteAllLines(dir+"/repeat-application.txt",report);throw new InvalidOperationException(map+" surface pass differs on repeat: "+first+" → "+second);}
                if(signature!=Signature()||lights!=Object.FindObjectsByType<Light>().Length) throw new InvalidOperationException(map+" protected gameplay/collision or lights changed.");
                CheckSurfaces();AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssertMansion();
                if(final)
                {
                    Validate(map,dir+"/validation-after.txt");
                    var before=File.ReadAllLines(dir+"/validation-before.txt").Where(s=>s.Contains("FAIL")).ToArray();var after=File.ReadAllLines(dir+"/validation-after.txt").Where(s=>s.Contains("FAIL")).ToArray();
                    if(after.Except(before).Any()) throw new InvalidOperationException(map+" introduced traversal findings: "+string.Join(" | ",after.Except(before)));
                    if(map=="AfterParty") AfterParty.AfterPartyValidation.BakeNavigation();else WhiteParty.WhitePartyValidation.BakeNavigation();
                    if(map=="WhiteParty") OcclusionCullingBake.BakeWhiteParty();else BakeAfterPartyOnly();
                    EditorSceneManager.OpenScene(MapPath(map),OpenSceneMode.Single);
                    if(signature!=Signature()) throw new InvalidOperationException(map+" saved protected gameplay signature differs.");
                    CheckSurfaces();
                }
                Capture(map,"after");AssertMansion();
                report.Add("PASS stable repeat: "+first);report.Add("PASS protected gameplay and collision: "+signature);report.Add("PASS saved local meshes/materials; existing lights unchanged: "+lights);
                if(final) report.Add("PASS paired traversal, rebuilt navigation and map-specific occlusion bake.");
                File.WriteAllLines(dir+(final?"/report.txt":"/preview-report.txt"),report);Debug.Log("[OtherMapSurface] "+map+": "+string.Join(" | ",report));
                }
                catch(Exception e) {if(final) throw;previewErrors.Add(map+": "+e.Message);Debug.LogException(e);}
            }
            AssertMansion();File.WriteAllText(Output+"/mansion-verification.txt","PASS Mansion scene and all 1,223 protected scene dependencies are byte-identical.\nScene SHA256 "+Hash(Mansion)+"\nMansion was never opened or saved by this tool.\n");
            if(previewErrors.Count>0) throw new InvalidOperationException(string.Join(" | ",previewErrors));
        }
        static void Validate(string map,string destination)
        {
            if(map=="AfterParty") AfterParty.AfterPartyValidation.Run();else WhiteParty.WhitePartyValidation.Run();
            string source=map=="AfterParty"?AfterParty.AfterPartyBuilder.Output:WhiteParty.WhitePartyBuilder.Output;
            File.Copy(source+"/validation.txt",destination,true);
        }
        static void BakeAfterPartyOnly()
        {
            OcclusionCullingBake.BakeAfterParty();
        }
        static string Inventory()
        {
            var root=GameObject.Find(RootName);var rr=root.GetComponentsInChildren<MeshRenderer>();
            return $"{rr.Length} renderers; {rr.Sum(r=>(long)r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3)} triangles; {root.GetComponentsInChildren<Collider>().Length} surface colliders; {states.items.Count} originals";
        }
        static void ApplyOpen()
        {
            Restore();states=new SourceStates();materials.Clear();report.Clear();probes.Clear();edgeBatches.Clear();
            generated=new GameObject(RootName).transform;var all=Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include).Where(r=>r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh).ToArray();
            if(activeMap=="AfterParty") BuildAfterParty(all);else BuildWhiteParty(all);
            FinishContacts();
            int index=0;foreach(var item in edgeBatches.Where(kv=>kv.Value.v.Count>0)) Emit("Contact_detail_"+index++,item.Value.Mesh("Contact detail"),item.Key);
            File.WriteAllText(StateFile,JsonUtility.ToJson(states,true));
        }
    }
}
#endif
