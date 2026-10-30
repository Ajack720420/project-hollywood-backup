#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using ProjectHollywood.Editor.WhiteParty;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    /// <summary>In-place, repeatable visual replacements. Original collision and interactable objects stay intact.
    /// Small props already in draw cells are removed from those cells by matching their original vertices, never by
    /// deleting a region of the scene. Generated detail is collected in spatial material batches.</summary>
    public static partial class DetroitVisualPolish
    {
        public const string AssetRoot = "Assets/_Project/DetroitVisualPolish";
        const string HiddenFile = AssetRoot + "/hidden-renderers.txt";
        const string CutFile = AssetRoot + "/cut-cell-originals.txt";
        static readonly List<string> report = new List<string>();
        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        static readonly Dictionary<string, Model> models = new Dictionary<string, Model>();
        static readonly Dictionary<(Vector3Int, Material), PropMesh> cells = new Dictionary<(Vector3Int, Material), PropMesh>();
        static Transform root;
        static readonly List<MeshRenderer> hidden = new List<MeshRenderer>();
        static readonly Dictionary<string,int> counts = new Dictionary<string,int>();

        public static void ApplyPreview()
        {
            Directory.CreateDirectory(Output);
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string signature=GameplaySignature();
            ApplyToOpenScene(); long first=VisibleTriangles();int count=root.GetComponentsInChildren<MeshRenderer>().Length;
            ApplyToOpenScene();
            if(first!=VisibleTriangles() || count!=root.GetComponentsInChildren<MeshRenderer>().Length || signature!=GameplaySignature())
                throw new InvalidOperationException($"Preview repeat differs: {first}->{VisibleTriangles()} triangles, {count}->{root.GetComponentsInChildren<MeshRenderer>().Length} batches.");
            AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            AuditAssets();Inventory("after");Capture("inspection-after",true);
            File.WriteAllLines(Output+"/preview-report.txt",report);
        }

        [MenuItem("ProjectHollywood/Detroit/Improve neighborhood props and verify")]
        public static void ApplyAndVerify()
        {
            Directory.CreateDirectory(Output);
            // The current level has known traversal issues from earlier layout changes. Compare the same checks before
            // and after this render-only pass, while separately requiring byte-identical serialized gameplay/collision.
            Expansion.ExpansionValidation.Run();
            string validationPath = Expansion.ExpansionBuilder.Report + "/validation.txt";
            File.Copy(validationPath, Output + "/validation-before.txt", true);
            var baseline = File.ReadAllLines(validationPath).Where(s => s.StartsWith("FAIL ", StringComparison.Ordinal)).OrderBy(s => s).ToArray();
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!File.Exists(Output + "/DetroitNeighborhood.before.unity")) File.Copy(ScenePath, Output + "/DetroitNeighborhood.before.unity");
            string signature = GameplaySignature(); long triangles = VisibleTriangles();
            if(File.Exists(Output+"/before-roots.txt"))
                triangles=long.Parse(File.ReadAllLines(Output+"/before-roots.txt").Last(s=>s.StartsWith("Visible triangles ",StringComparison.Ordinal)).Split(' ').Last().Replace(",",""),CultureInfo.InvariantCulture);
            int lights = Object.FindObjectsByType<Light>().Length;
            ApplyToOpenScene();
            long first = VisibleTriangles(); int firstCount = root.GetComponentsInChildren<MeshRenderer>().Length;
            var firstCounts = string.Join(";",counts.OrderBy(k=>k.Key).Select(k=>$"{k.Key}:{k.Value}"));
            if (signature != GameplaySignature()) throw new InvalidOperationException("Prop pass changed collision or gameplay.");
            ApplyToOpenScene();
            if (first != VisibleTriangles() || firstCount != root.GetComponentsInChildren<MeshRenderer>().Length
                || firstCounts != string.Join(";",counts.OrderBy(k=>k.Key).Select(k=>$"{k.Key}:{k.Value}")))
                throw new InvalidOperationException($"Prop pass repeat differs: {first}->{VisibleTriangles()} triangles, {firstCount}->{root.GetComponentsInChildren<MeshRenderer>().Length} batches; {firstCounts} -> {string.Join(";",counts.OrderBy(k=>k.Key).Select(k=>$"{k.Key}:{k.Value}"))}");
            if (signature != GameplaySignature() || lights != Object.FindObjectsByType<Light>().Length)
                throw new InvalidOperationException("Prop pass changed gameplay or lights on reapplication.");
            AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            Expansion.ExpansionValidation.Run();
            File.Copy(validationPath, Output + "/validation-after.txt", true);
            var after = File.ReadAllLines(validationPath).Where(s => s.StartsWith("FAIL ", StringComparison.Ordinal)).OrderBy(s=>s).ToArray();
            if (!baseline.SequenceEqual(after)) throw new InvalidOperationException("Saved level traversal differs from baseline.");
            OcclusionCullingBake.BakeDetroit();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (signature != GameplaySignature()) throw new InvalidOperationException("Saved/baked scene changed gameplay identity.");
            AuditAssets(); Inventory("after"); Capture("after"); Capture("inspection-after",true);
            report.Add($"PASS repeat application: {firstCount} spatial material batches; original source counts stable.");
            report.Add($"Visible scene triangles {VisibleTriangles():N0}; change {VisibleTriangles()-triangles:+#,0;-#,0;0}. Lights unchanged: {lights}.");
            report.Add($"PASS serialized collider/gameplay and transform signature: {signature}");
            report.Add($"PASS traversal results match the existing baseline ({baseline.Length} pre-existing failures); see paired validation reports.");
            report.Add("PASS saved meshes, replacement visibility, occlusion bake, no added colliders or gameplay scripts.");
            File.WriteAllLines(Output + "/report.txt",report); Debug.Log("[DetroitVisualPolish] Complete. " + string.Join(" | ",report));
        }

        public static HashSet<MeshRenderer> ReplacedRenderers() => new HashSet<MeshRenderer>(ReadObjects<MeshRenderer>(HiddenFile));

        static T Resolve<T>(string id) where T : Object => GlobalObjectId.TryParse(id,out var parsed)
            ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(parsed) as T : null;

        static IEnumerable<T> ReadObjects<T>(string path) where T : Object
        {
            if (!File.Exists(path)) return Array.Empty<T>();
            var ids=File.ReadAllLines(path).Select(s=>GlobalObjectId.TryParse(s,out var id)?id:default).ToArray();
            var objects=new Object[ids.Length]; GlobalObjectId.GlobalObjectIdentifiersToObjectsSlow(ids,objects);
            return objects.OfType<T>();
        }

        public static void ApplyToOpenScene()
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!=ScenePath) throw new InvalidOperationException("Open Detroit first.");
            EnsureFolder(AssetRoot + "/Materials"); EnsureFolder(AssetRoot + "/Meshes");
            RestoreServiceLods();
            foreach (var r in ReplacedRenderers()) r.enabled=true;
            RestoreDrawCells();
            RestoreMansionRender();
            var old=GameObject.Find(RootName); if(old) Object.DestroyImmediate(old);
            root=new GameObject(RootName).transform;
            materials.Clear(); models.Clear(); cells.Clear(); hidden.Clear(); report.Clear(); counts.Clear();streetInstances=0;fixtureInstances=0;exteriorInstances=0;utilityInstances=0;staffInstances=0;
            var mergedSources=new HashSet<MeshRenderer>(StaticDrawMerge.Sources().Where(r=>r));
            var sources=Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude)
                .Where(r=>r.transform.root!=root && (r.enabled || mergedSources.Contains(r)))
                .OrderBy(r=>PathOf(r.transform),StringComparer.Ordinal).ToArray();
            BeginDrawCuts();
            foreach(var r in sources)
            {
                var f=r.GetComponent<MeshFilter>(); if(!f || !f.sharedMesh) continue;
                string key=f.sharedMesh.name; Model model=null;bool closeDetail=false,fixtureDetail=false,exteriorDetail=false;
                switch(key)
                {
                    case "DHB_Table_Picnic": model=GetModel("Picnic table",Picnic); break;
                    case "DHB_ACCondenser": model=GetModel("Condenser",Condenser); break;
                    case "DHB_Meter_Gas": model=GetModel("Gas meter",GasMeter); break;
                    case "DHB_Meter_Electric": model=GetModel("Electric meter",ElectricMeter); break;
                    case "DHB_HoseReel": model=GetModel("Hose reel",HoseReel); break;
                    case "DHB_Toy_Slide": model=GetModel("Play slide",Slide); break;
                    case "DHB_Garden_Raised": model=GetModel("Raised bed",RaisedBed); break;
                    case "DHB_Porch_Swing": model=GetModel("Porch swing",PorchSwing); break;
                    case "DHB_Cart_96":
                        bool blue=Mathf.RoundToInt(r.transform.position.x+r.transform.position.z)%3==0;
                        model=GetModel(blue?"Recycling cart":"Refuse cart",m=>Cart(m,blue)); break;
                    case "DHB_Grill_Kettle": model=GetModel("Kettle grill",Grill); break;
                    case "DHB_Planter_Fern": model=GetModel("Fern planter",m=>Planter(m,false)); break;
                    case "DHB_Planter_Flowers": model=GetModel("Flower planter",m=>Planter(m,true)); break;
                    case "DHB_Awning_Door_W160": model=GetModel("Standing seam awning",Awning); break;
                    case "DHB_Chair_Plastic":model=GetModel("Moulded garden armchair",GardenArmchair);closeDetail=true;break;
                    case "DHB_Chair_Shell":model=GetModel("Curved shell garden chair",ShellGardenChair);closeDetail=true;break;
                    case "DHB_Hoop":model=GetModel("Framed court hoop and woven net",CourtHoop);closeDetail=true;break;
                    case "DHB_Toy_Ball":model=GetModel("Seamed rubber basketball",Basketball);closeDetail=true;break;
                    case "DHB_Sawhorse":model=GetModel("Braced timber sawhorse",BracedSawhorse);fixtureDetail=true;break;
                    case "DHB_Lumber_Pile":model=GetModel("Stickered lumber stack",LumberStack);fixtureDetail=true;break;
                    case "DHB_ToolChest":model=GetModel("Workshop tool chest",ToolChest);fixtureDetail=true;break;
                    case "DHB_GDoor_1_Panel":model=GetModel("Raised panel sectional garage door",m=>GarageDoor(m,false));exteriorDetail=true;break;
                    case "DHB_GDoor_1_Old":model=GetModel("Braced timber garage door",m=>GarageDoor(m,true));exteriorDetail=true;break;
                }
                if(key=="Cube" && r.transform.root.name=="05 Woodland buffer and security perimeter")
                {
                    if(r.name=="Tall steel post") model=GetModel("Galvanized fence post",FencePost);
                    if(r.name=="Anti-climb angled arm") model=GetModel("Tubular fence support",FenceArm);
                    if(r.name=="Trail waymarker") model=GetModel("Timber trail marker",TrailMarker);
                    if(r.name=="Trail blaze") {r.enabled=false;hidden.Add(r);continue;}
                }
                if(model==null) continue;
                if(mergedSources.Contains(r)) CutSourceFromDrawCells(r);
                if(exteriorDetail) AttachStreetModel(r.transform,f.sharedMesh.bounds,model,null,r,NextExteriorName(model.name),true);
                else if(fixtureDetail) AttachStreetModel(r.transform,f.sharedMesh.bounds,model,null,r,NextFixtureName(model.name));
                else if(closeDetail) AttachStreetModel(r.transform,f.sharedMesh.bounds,model,null,r);
                else if(key=="Cube" && (r.name=="Tall steel post" || r.name=="Anti-climb angled arm")) AttachServicePart(r,model);
                else FitAndCollect(r,model);
                r.enabled=false; hidden.Add(r);
                counts[model.name]=counts.TryGetValue(model.name,out var n)?n+1:1;
            }
            ApplyStreetCabinets(mergedSources);
            ApplyParkFixtures(mergedSources);
            ApplyCommercialDumpsterBodies(mergedSources);
            ApplyUtilityProps(mergedSources);
            ApplyStaffFacilities(mergedSources);
            ApplyDoorwayStoops(mergedSources);
            ApplyWalDebtRoofBoxes(mergedSources);
            ApplyMansionRender();
            ApplyServiceLods();
            AddServiceWayfinding();
            FinishDrawCuts(); EmitCells();
            File.WriteAllLines(HiddenFile,hidden.Select(r=>GlobalObjectId.GetGlobalObjectIdSlow(r).ToString()));
            foreach(var kv in counts.OrderBy(k=>k.Key)) report.Add($"{kv.Key}: {kv.Value} replaced.");
            report.Add($"{hidden.Count} original prop renderers replaced; vehicles preserved.");
        }

        static void EnsureFolder(string path)
        {
            if(AssetDatabase.IsValidFolder(path)) return;
            EnsureFolder(Path.GetDirectoryName(path).Replace('\\','/'));
            AssetDatabase.CreateFolder(Path.GetDirectoryName(path).Replace('\\','/'),Path.GetFileName(path));
        }

        static Material Mat(string name,Color color,float smooth=.25f,float metal=0,string source=null)
        {
            if(materials.TryGetValue(name,out var m)) return m;
            string path=AssetRoot+"/Materials/"+name+".mat";
            m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m) {m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,path);}
            if(source!=null)
            {
                var original=AssetDatabase.LoadAssetAtPath<Material>(source);
                if(!original) throw new InvalidOperationException("Missing material: "+source);
                m.CopyPropertiesFromMaterial(original);
            }
            m.name=name; m.SetColor("_BaseColor",color); m.SetFloat("_Smoothness",smooth); m.SetFloat("_Metallic",metal);
            m.SetFloat("_Surface",0); m.SetFloat("_ZWrite",1); m.renderQueue=-1; m.SetOverrideTag("RenderType","Opaque");
            m.SetFloat("_SrcBlend",(float)BlendMode.One); m.SetFloat("_DstBlend",(float)BlendMode.Zero);
            m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor",Color.black);
            m.enableInstancing=true; EditorUtility.SetDirty(m); return materials[name]=m;
        }

        static Material Wood => Mat("Weathered cedar",new Color(.68f,.58f,.45f),.19f,0,
            "Assets/DetroitHouseBuilder/Generated/Materials/Wood_Weathered_V0.mat");
        static Material WoodLight => Mat("Faded cedar end grain",new Color(.78f,.69f,.55f),.2f,0,
            "Assets/DetroitHouseBuilder/Generated/Materials/Wood_Cedar_V0.mat");
        static Material Iron => Mat("Satin graphite steel",new Color(.13f,.15f,.16f),.31f,.65f);
        static Material Steel => Mat("Brushed galvanized steel",new Color(.49f,.53f,.54f),.42f,.75f);
        static Material Dark => Mat("Recesses and rubber",new Color(.032f,.039f,.042f),.16f);
        static Material Cream => Mat("Printed ivory",new Color(.87f,.86f,.77f),.22f);
        static Material Soil => Mat("Garden soil",new Color(.30f,.25f,.20f),.08f,0,
            "Assets/_Project/EnvironmentTextures20261019/Materials/ImgGenFlint_LeafLitter_Dirt_V0_4mUV.mat");

        sealed class Model
        {
            public readonly string name;
            public readonly Dictionary<Material,PropMesh> parts=new Dictionary<Material,PropMesh>();
            public readonly List<(Material material,Mesh mesh)> baked=new List<(Material,Mesh)>();
            public Bounds bounds;
            public Bounds? fittingBounds;
            public Model(string name) {this.name=name;}
            public PropMesh P(Material m) {if(!parts.TryGetValue(m,out var p)) parts[m]=p=new PropMesh(); return p;}
            public void Box(Material m,Vector3 c,Vector3 s,float bevel=.009f,Quaternion? q=null)=>P(m).SoftBox(c,s,bevel,q);
            public void Rod(Material m,Vector3 a,Vector3 b,float radius=.012f,int sides=8)=>P(m).Rod(a,b,radius,radius,sides);
            public void Bake()
            {
                bool first=true;
                foreach(var part in parts)
                {
                    var mesh=SaveMesh(part.Value.ToMesh(name+" "+part.Key.name),"Model_"+Safe(name)+"_"+Safe(part.Key.name));
                    baked.Add((part.Key,mesh)); if(first) {bounds=mesh.bounds;first=false;} else bounds.Encapsulate(mesh.bounds);
                }
                if(fittingBounds.HasValue) bounds=fittingBounds.Value;
            }
        }
        static Model GetModel(string name,Action<Model> build)
        {if(models.TryGetValue(name,out var m)) return m; m=new Model(name);build(m);m.Bake();return models[name]=m;}
        static string Safe(string s)=>new string(s.Select(c=>char.IsLetterOrDigit(c)?c:'_').ToArray());

        static Mesh SaveMesh(Mesh fresh,string key)
        {
            string path=AssetRoot+"/Meshes/"+key+".asset"; var saved=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            fresh.RecalculateTangents();
            if(!saved) {AssetDatabase.CreateAsset(fresh,path);return fresh;}
            saved.Clear(); saved.indexFormat=fresh.indexFormat;
            saved.SetVertices(fresh.vertices); saved.SetNormals(fresh.normals); saved.SetUVs(0,fresh.uv); saved.SetTangents(fresh.tangents);
            saved.subMeshCount=fresh.subMeshCount; for(int i=0;i<fresh.subMeshCount;i++) saved.SetTriangles(fresh.GetTriangles(i),i);
            saved.bounds=fresh.bounds; EditorUtility.SetDirty(saved); Object.DestroyImmediate(fresh); return saved;
        }

        static void FitAndCollect(MeshRenderer source,Model m)
        {
            var target=source.GetComponent<MeshFilter>().sharedMesh.bounds;
            var s=new Vector3(target.size.x/m.bounds.size.x,target.size.y/m.bounds.size.y,target.size.z/m.bounds.size.z);
            var fit=Matrix4x4.TRS(target.center-Vector3.Scale(m.bounds.center,s),Quaternion.identity,s);
            var matrix=source.transform.localToWorldMatrix*fit;
            CollectModel(m,matrix,source.bounds.center);
        }

        static void CollectModel(Model m,Matrix4x4 matrix,Vector3 p)
        {
            var cell=new Vector3Int(Mathf.FloorToInt(p.x/20),Mathf.FloorToInt(p.y/6),Mathf.FloorToInt(p.z/20));
            var origin=new Vector3(cell.x*20,cell.y*6,cell.z*20);
            foreach(var part in m.baked)
            {
                var key=(cell,part.material);
                if(!cells.TryGetValue(key,out var b)) cells[key]=b=new PropMesh();
                b.Append(part.mesh,0,Matrix4x4.Translate(-origin)*matrix);
            }
        }

        static void EmitCells()
        {
            foreach(var kv in cells)
            {
                var (cell,mat)=kv.Key; string key=$"Cell_{cell.x}_{cell.y}_{cell.z}_{Safe(mat.name)}";
                var go=new GameObject(key); go.transform.SetParent(root,false); go.transform.position=new Vector3(cell.x*20,cell.y*6,cell.z*20);
                go.AddComponent<MeshFilter>().sharedMesh=SaveMesh(kv.Value.ToMesh(key),key);
                var r=go.AddComponent<MeshRenderer>(); r.sharedMaterial=mat; r.shadowCastingMode=ShadowCastingMode.On;
                GameObjectUtility.SetStaticEditorFlags(go,StaticEditorFlags.BatchingStatic|StaticEditorFlags.OccludeeStatic|StaticEditorFlags.ReflectionProbeStatic);
            }
        }

        internal static string GameplaySignature()
        {
            var lines=new List<string>();
            foreach(var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Include))
                lines.Add(PathOf(c.transform)+"|"+c.transform.localToWorldMatrix.ToString("F6",CultureInfo.InvariantCulture)+"|"+EditorJsonUtility.ToJson(c));
            foreach(var c in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
                if(c && c.gameObject.scene.IsValid()) lines.Add(PathOf(c.transform)+"|"+c.transform.localToWorldMatrix.ToString("F6",CultureInfo.InvariantCulture)+"|"+c.GetType().FullName+"|"+EditorJsonUtility.ToJson(c));
            lines.Sort(StringComparer.Ordinal);
            using(var sha=SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",lines))));
        }

        static void AuditAssets()
        {
            var saved=GameObject.Find(RootName); if(!saved) throw new InvalidOperationException("Missing saved prop root.");
            if(saved.GetComponentsInChildren<Collider>(true).Length>0 || saved.GetComponentsInChildren<MonoBehaviour>(true).Length>0)
                throw new InvalidOperationException("Visual root contains gameplay components.");
            foreach(var r in ReplacedRenderers()) if(r.enabled) throw new InvalidOperationException("Visible original prop: "+PathOf(r.transform));
            foreach(var r in saved.GetComponentsInChildren<MeshRenderer>().Concat(Object.FindObjectsByType<MeshRenderer>().Where(r=>IsServiceDetail(r.transform))))
            {
                var mesh=r.GetComponent<MeshFilter>().sharedMesh;
                if(!mesh || r.sharedMaterials.Any(m=>!m || !m.shader || m.shader.name.Contains("InternalError"))) throw new InvalidOperationException("Missing generated asset.");
                foreach(var v in mesh.vertices) if(!float.IsFinite(v.x)||!float.IsFinite(v.y)||!float.IsFinite(v.z)) throw new InvalidOperationException("Non-finite prop geometry.");
                foreach(var n in mesh.normals) if(!float.IsFinite(n.x)||!float.IsFinite(n.y)||!float.IsFinite(n.z)||n.sqrMagnitude<.25f)
                    throw new InvalidOperationException("Invalid or zero prop normal in "+mesh.name);
                if((GameObjectUtility.GetStaticEditorFlags(r.gameObject)&StaticEditorFlags.OccluderStatic)!=0) throw new InvalidOperationException("Disconnected props must not be occluders.");
            }
        }
    }
}
#endif
