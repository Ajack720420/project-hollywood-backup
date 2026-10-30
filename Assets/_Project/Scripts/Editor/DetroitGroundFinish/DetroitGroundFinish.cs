#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Editor.WhiteParty;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitGroundFinish
    {
        const string HiddenFile=AssetRoot+"/hidden-renderers.txt";
        const string LawnFile=AssetRoot+"/lawn-originals.json";
        static Transform generated;
        static readonly List<MeshRenderer> hidden=new List<MeshRenderer>();
        static readonly List<string> report=new List<string>();
        static readonly Dictionary<string,Material> mats=new Dictionary<string,Material>();
        static readonly Dictionary<(Vector2Int,Material),GroundMesh> batches=new Dictionary<(Vector2Int,Material),GroundMesh>();
        static readonly List<Pavement> paving=new List<Pavement>();
        static readonly Dictionary<Vector2Int,List<Pavement>> coverage=new Dictionary<Vector2Int,List<Pavement>>();
        static readonly Dictionary<Vector2Int,List<GroundTriangle>> ground=new Dictionary<Vector2Int,List<GroundTriangle>>();
        static readonly List<Edge> exposed=new List<Edge>();
        static int slabCount,grassCount,oldTufts;
        static float edgeLength;

        [Serializable] sealed class LawnRecord {public string renderer;public string[] materials;}
        [Serializable] sealed class LawnRecords {public List<LawnRecord> items=new List<LawnRecord>();}
        public static HashSet<MeshRenderer> ReplacedRenderers()=>new HashSet<MeshRenderer>(ReadIds<MeshRenderer>(HiddenFile));
        static T Resolve<T>(string id) where T:Object=>GlobalObjectId.TryParse(id,out var key)?GlobalObjectId.GlobalObjectIdentifierToObjectSlow(key) as T:null;
        static IEnumerable<T> ReadIds<T>(string path) where T:Object
        {
            if(!File.Exists(path)) return Array.Empty<T>();
            var ids=File.ReadAllLines(path).Select(s=>GlobalObjectId.TryParse(s,out var id)?id:default).ToArray();
            var found=new Object[ids.Length];GlobalObjectId.GlobalObjectIdentifiersToObjectsSlow(ids,found);return found.OfType<T>();
        }

        public static void Preview()=>Run(false);
        [MenuItem("ProjectHollywood/Detroit/Finish pavement and lawn transitions")]
        public static void ApplyAndVerify()=>Run(true);
        static void Run(bool final)
        {
            Directory.CreateDirectory(Output);
            string validation=Expansion.ExpansionBuilder.Report+"/validation.txt";string[] baseline=Array.Empty<string>();
            if(final)
            {
                Expansion.ExpansionValidation.Run();File.Copy(validation,Output+"/validation-before.txt",true);
                baseline=File.ReadAllLines(validation).Where(s=>s.StartsWith("FAIL ")).OrderBy(s=>s).ToArray();
            }
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            if(!File.Exists(Output+"/DetroitNeighborhood.before.unity")) File.Copy(ScenePath,Output+"/DetroitNeighborhood.before.unity");
            string signature=ProtectedGameplaySignature();int lights=Object.FindObjectsByType<Light>().Length;
            ApplyToOpenScene();long first=DetroitVisualPolish.VisibleTriangles();string counts=Counts();
            if(signature!=ProtectedGameplaySignature()) throw new InvalidOperationException("Ground pass changed protected gameplay/collision.");
            ApplyToOpenScene();
            if(first!=DetroitVisualPolish.VisibleTriangles() || counts!=Counts()) throw new InvalidOperationException("Ground pass accumulates on repeat: "+counts+" -> "+Counts());
            if(signature!=ProtectedGameplaySignature() || lights!=Object.FindObjectsByType<Light>().Length) throw new InvalidOperationException("Ground repeat changed protected gameplay or lights.");
            AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            if(final)
            {
                Expansion.ExpansionValidation.Run();File.Copy(validation,Output+"/validation-after.txt",true);
                var after=File.ReadAllLines(validation).Where(s=>s.StartsWith("FAIL ")).OrderBy(s=>s).ToArray();
                if(after.Except(baseline).Any()) throw new InvalidOperationException("Ground pass introduced a traversal regression.");
                OcclusionCullingBake.BakeDetroit();EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
                if(signature!=ProtectedGameplaySignature()) throw new InvalidOperationException("Saved ground protected gameplay signature differs.");
            }
            Audit();DetroitVisualPolish.Inventory("after",Output);Capture("after",true);if(final) Capture("after",false);
            report.Add("PASS stable repeat: "+Counts());report.Add("PASS serialized gameplay and collision outside the explicitly rebuilt pavement/curbs: "+signature);
            report.Add($"Lights unchanged: {lights}; visible mesh inventory {DetroitVisualPolish.VisibleTriangles():N0} triangles.");
            if(final) report.Add($"PASS occlusion bake; existing traversal findings unchanged ({baseline.Length}).");
            File.WriteAllLines(Output+(final?"/report.txt":"/preview-report.txt"),report);Debug.Log("[DetroitGroundFinish] "+string.Join(" | ",report));
        }
        static string Counts()=>$"{slabCount} pavement pieces; {hidden.Count} originals; {grassCount} lawn grass clumps; {oldTufts} isolated tufts replaced; {exposed.Count} boundary samples; {batches.Count} surface batches; {GameObject.Find(RootName).GetComponentsInChildren<Collider>().Length} pavement supports";

        static void Restore()
        {
            RestorePavementDrawCells();
            foreach(var c in ReadIds<Collider>(CurbColliderFile)) c.enabled=true;
            foreach(var r in ReplacedRenderers()) r.enabled=true;
            if(File.Exists(LawnFile)) foreach(var item in JsonUtility.FromJson<LawnRecords>(File.ReadAllText(LawnFile)).items)
            {var r=Resolve<MeshRenderer>(item.renderer);if(r) r.sharedMaterials=item.materials.Select(Resolve<Material>).ToArray();}
            var previous=GameObject.Find(RootName);if(previous) Object.DestroyImmediate(previous);
        }
        public static void ApplyToOpenScene()
        {
            EnsureFolder(AssetRoot+"/Meshes");EnsureFolder(AssetRoot+"/Materials");Restore();
            AssetDatabase.StartAssetEditing();
            try
            {
                generated=new GameObject(RootName).transform;hidden.Clear();report.Clear();mats.Clear();batches.Clear();paving.Clear();coverage.Clear();ground.Clear();exposed.Clear();
                slabCount=grassCount=oldTufts=0;edgeLength=0;
                var all=Object.FindObjectsByType<MeshRenderer>().Where(r=>r.transform.root!=generated).ToArray();
                FinishLawns(all);PrepareConnectedLayout(all);BuildRegistry(all);BuildConnectedPavement(all);
                foreach(var p in paving.Where(p=>p.replace)) BuildPavement(p);
                BuildConnectedCurbs(all);
                FindExposedEdges();BuildShoulders();BuildEdgeGrass(all);
                EmitBatches();
                File.WriteAllLines(HiddenFile,hidden.Distinct().Select(r=>GlobalObjectId.GetGlobalObjectIdSlow(r).ToString()));
                report.Add($"Pavement/lawn boundary treated: {edgeLength:F1} m. Kept intersection interiors clear.");
            }
            finally {AssetDatabase.StopAssetEditing();}
        }

        static void EnsureFolder(string path)
        {
            if(AssetDatabase.IsValidFolder(path)) return;
            string parent=Path.GetDirectoryName(path).Replace('\\','/');EnsureFolder(parent);AssetDatabase.CreateFolder(parent,Path.GetFileName(path));
        }
        static string Safe(string s)=>new string(s.Select(c=>char.IsLetterOrDigit(c)?c:'_').ToArray());
        static Mesh SaveMesh(Mesh fresh,string key,bool compact=false)
        {
            string path=AssetRoot+"/Meshes/"+key+".asset";var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(!old) {AssetDatabase.CreateAsset(fresh,path);return fresh;}
            old.Clear();old.indexFormat=fresh.indexFormat;old.SetVertices(fresh.vertices);old.SetNormals(fresh.normals);old.SetUVs(0,fresh.uv);old.SetUVs(1,fresh.uv2);
            if(compact) old.SetColors(fresh.colors32);else old.SetColors(fresh.colors);old.SetTangents(fresh.tangents);
            old.subMeshCount=fresh.subMeshCount;for(int i=0;i<fresh.subMeshCount;i++) old.SetTriangles(fresh.GetTriangles(i),i);old.bounds=fresh.bounds;EditorUtility.SetDirty(old);Object.DestroyImmediate(fresh);return old;
        }
        static GroundMesh Batch(Material material,Vector3 position)
        {
            var cell=Cell(position);var key=(cell,material);
            if(!batches.TryGetValue(key,out var b)) batches[key]=b=new GroundMesh(V(cell.x*8,0,cell.y*8));return b;
        }
        static Vector2Int Cell(Vector3 p)=>new Vector2Int(Mathf.FloorToInt(p.x/8),Mathf.FloorToInt(p.z/8));
        static void EmitBatches()
        {
            foreach(var kv in batches)
            {
                var (cell,mat)=kv.Key;string key=$"Surface_{cell.x}_{cell.y}_{Safe(mat.name)}";
                var go=new GameObject(key);go.transform.SetParent(generated,false);go.transform.position=kv.Value.origin;
                go.AddComponent<MeshFilter>().sharedMesh=SaveMesh(kv.Value.Mesh(key),key);var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=mat;r.shadowCastingMode=ShadowCastingMode.Off;
                GameObjectUtility.SetStaticEditorFlags(go,StaticEditorFlags.OccludeeStatic|StaticEditorFlags.BatchingStatic|StaticEditorFlags.ReflectionProbeStatic);
            }
        }

        sealed class GroundMesh
        {
            public readonly Vector3 origin;readonly List<Vector3> vertices=new List<Vector3>(),normals=new List<Vector3>();readonly List<Vector2> uv=new List<Vector2>(),uv2=new List<Vector2>();
            readonly List<Vector4> tangents=new List<Vector4>();readonly List<Color> colors=new List<Color>();readonly List<int> indices=new List<int>();
            public GroundMesh(Vector3 origin){this.origin=origin;}
            public int Vertex(Vector3 p,Vector3 n,Vector2 u,Color color,Vector4? tangent=null)
            {int at=vertices.Count;vertices.Add(p-origin);normals.Add(n);uv.Add(u);uv2.Add(new Vector2(p.x,p.z)*3);colors.Add(color);tangents.Add(tangent??new Vector4(1,0,0,-1));return at;}
            public void Face(Vector3 a,Vector3 b,Vector3 c,Color color,float tiling=1)
            {
                var cross=Vector3.Cross(b-a,c-a);var n=cross.sqrMagnitude>1e-26f?cross/Mathf.Sqrt(cross.sqrMagnitude):Vector3.up;
                Vector2 UV(Vector3 p)=>Mathf.Abs(n.y)>.6f?new Vector2(p.x,p.z)*tiling:Mathf.Abs(n.x)>.6f?new Vector2(p.z,p.y)*tiling:new Vector2(p.x,p.y)*tiling;
                Vector3 t=Mathf.Abs(n.x)>.6f?Vector3.forward:Vector3.right;
                t=Vector3.ProjectOnPlane(t,n).normalized;
                var v=Mathf.Abs(n.y)>.6f?Vector3.forward:Vector3.up;
                var tangent=new Vector4(t.x,t.y,t.z,Vector3.Dot(Vector3.Cross(n,t),v)<0?-1:1);
                int i=Vertex(a,n,UV(a),color,tangent);Vertex(b,n,UV(b),color,tangent);Vertex(c,n,UV(c),color,tangent);indices.AddRange(new[]{i,i+1,i+2});
            }
            public void Triangle(VertexData a,VertexData b,VertexData c)
            {int i=Vertex(a.p,a.n,a.uv,a.color,a.tangent);Vertex(b.p,b.n,b.uv,b.color,b.tangent);Vertex(c.p,c.n,c.uv,c.color,c.tangent);indices.AddRange(new[]{i,i+1,i+2});}
            public Mesh Mesh(string name)
            {var m=new Mesh{name=name,indexFormat=vertices.Count>65000?IndexFormat.UInt32:IndexFormat.UInt16};m.SetVertices(vertices);m.SetNormals(normals);m.SetUVs(0,uv);m.SetUVs(1,uv2);m.SetColors(colors);m.SetTangents(tangents);m.SetTriangles(indices,0);m.RecalculateBounds();return m;}
        }
        struct VertexData {public Vector3 p,n;public Vector2 uv;public Color color;public Vector4 tangent;}
        static void Audit()
        {
            var root=GameObject.Find(RootName);if(!root) throw new InvalidOperationException("Saved ground root missing.");
            if(root.GetComponentsInChildren<MonoBehaviour>(true).Length>0 || root.GetComponentsInChildren<Light>(true).Length>0) throw new InvalidOperationException("Ground art contains gameplay scripts or lights.");
            foreach(var c in root.GetComponentsInChildren<Collider>(true))
                if(!(c is MeshCollider mc)||!mc.sharedMesh||!c.name.StartsWith("Pavement support ")) throw new InvalidOperationException("Unrecognized pavement collider.");
            AuditConnections();
            foreach(var r in ReplacedRenderers()) if(r.enabled) throw new InvalidOperationException("Replaced surface/tuft remains visible: "+r.name);
            foreach(var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                var m=r.GetComponent<MeshFilter>().sharedMesh;if(!m || r.sharedMaterials.Any(x=>!x || !x.shader || x.shader.name.Contains("InternalError"))) throw new InvalidOperationException("Missing ground asset.");
                foreach(var p in m.vertices) if(!float.IsFinite(p.x)||!float.IsFinite(p.y)||!float.IsFinite(p.z)) throw new InvalidOperationException("Nonfinite ground mesh.");
                foreach(var n in m.normals) if(!float.IsFinite(n.x)||!float.IsFinite(n.y)||!float.IsFinite(n.z)||n.sqrMagnitude<.25f) throw new InvalidOperationException("Bad ground normal.");
                if((GameObjectUtility.GetStaticEditorFlags(r.gameObject)&StaticEditorFlags.OccluderStatic)!=0) throw new InvalidOperationException("Ground fragments must not be occluders.");
            }
            foreach(var shader in new[]{Shader.Find("ProjectHollywood/Detroit Ground Surface"),Shader.Find("ProjectHollywood/Detroit Lawn Blades")})
                if(!shader || ShaderUtil.GetShaderMessages(shader).Any(m=>m.severity==UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)) throw new InvalidOperationException("Ground shader has compilation errors.");
        }
    }
}
#endif
