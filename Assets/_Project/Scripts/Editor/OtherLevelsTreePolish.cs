#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    /// <summary>Tree-only upgrades for NYC and LA. Mansion assets are read-only and hash protected.</summary>
    public static partial class OtherLevelsTreePolish
    {
        [Serializable] class Binding
        {
            public string renderer,path,mesh,meshName,kind;
            public string[] materials;
            public int[] barkSlots;
        }
        [Serializable] class Bindings {public Binding[] trees;}

        [MenuItem("ProjectHollywood/Trees/Polish NYC and LA trees (Mansion protected)")]
        public static void Run()
        {
            if(!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            ProtectMansion(); Ensure(Assets+"/Materials"); Ensure(Assets+"/Meshes");
            var report=new StringBuilder();
            foreach(string level in Levels)
            {
                var scene=EditorSceneManager.OpenScene(SceneFolder+level+".unity",OpenSceneMode.Single); Guard();
                if(!File.Exists(Output+"/"+level+".before.unity")) File.Copy(scene.path,Output+"/"+level+".before.unity");
                var bindings=Sources(level); string baseline=SceneState();
                Apply(level,bindings,report);
                if(SceneState()!=baseline) throw new InvalidOperationException(level+": tree pass changed transforms, gameplay, lights or collision.");
                var meshes=Trees().Select(r=>r.GetComponent<MeshFilter>().sharedMesh).Distinct().Where(m=>AssetDatabase.GetAssetPath(m).StartsWith(Assets,StringComparison.Ordinal))
                    .ToDictionary(m=>AssetDatabase.GetAssetPath(m),m=>new SurfaceState(m));
                Apply(level,bindings,new StringBuilder());
                foreach(var mesh in Trees().Select(r=>r.GetComponent<MeshFilter>().sharedMesh).Distinct().Where(m=>AssetDatabase.GetAssetPath(m).StartsWith(Assets,StringComparison.Ordinal)))
                    meshes[AssetDatabase.GetAssetPath(mesh)].Check(mesh,report);
                if(SceneState()!=baseline) throw new InvalidOperationException("Tree repeat changed gameplay: "+level);
                EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
                EditorSceneManager.OpenScene(scene.path,OpenSceneMode.Single); Verify(level,bindings);Capture(level,"after");CheckMansion();
                report.AppendLine(level+": PASS repeat application, serialized tree meshes and unchanged original transforms/gameplay/collision/lighting.");
            }
            File.WriteAllText(Output+"/apply-report.txt",report.ToString());CheckMansion();Debug.Log("[OtherLevelTrees] "+report);
        }

        static void Ensure(string path)
        {
            if(AssetDatabase.IsValidFolder(path)) return;
            Ensure(Path.GetDirectoryName(path).Replace('\\','/'));AssetDatabase.CreateFolder(Path.GetDirectoryName(path).Replace('\\','/'),Path.GetFileName(path));
        }

        static Mesh LoadMesh(string path,string name) => AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().FirstOrDefault(m=>m.name==name)
            ?? throw new InvalidOperationException("Missing original tree mesh "+path+" / "+name);

        static MeshRenderer Resolve(string id) => GlobalObjectId.TryParse(id,out var key) ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(key) as MeshRenderer : null;

        static Bindings Sources(string level)
        {
            string path=Output+"/"+level+"-tree-bindings.json";
            if(File.Exists(path)) return JsonUtility.FromJson<Bindings>(File.ReadAllText(path));
            var result=new Bindings {trees=Trees().Select(r=>
            {
                var mesh=r.GetComponent<MeshFilter>().sharedMesh;
                string kind=mesh.name.StartsWith("DHB_Tree",StringComparison.Ordinal) ? "Broadleaf" : level=="WhiteParty" ? "Winter" : Under(r.transform,"Palm") ? "Palm" : "Cypress";
                var slots=Enumerable.Range(0,r.sharedMaterials.Length).Where(i=>r.sharedMaterials[i] &&
                    (kind=="Winter" || kind=="Broadleaf" ? i==0 : r.sharedMaterials[i].name.Contains("Trunk",StringComparison.OrdinalIgnoreCase))).ToArray();
                return new Binding {renderer=GlobalObjectId.GetGlobalObjectIdSlow(r).ToString(),path=PathOf(r.transform),mesh=AssetDatabase.GetAssetPath(mesh),meshName=mesh.name,kind=kind,
                    materials=r.sharedMaterials.Select(m=>m?AssetDatabase.GetAssetPath(m):null).ToArray(),barkSlots=slots};
            }).ToArray()};
            File.WriteAllText(path,JsonUtility.ToJson(result,true));return result;
        }

        static void Apply(string level,Bindings bindings,StringBuilder report)
        {
            Guard(); var bark=Bark(level+" natural bark",false); var cylindrical=Bark(level+" cylindrical bark",false); var palm=level=="AfterParty" ? Bark("LA Palm bark PBR",true) : null;
            var meshes=new Dictionary<string,Mesh>(); int trunks=0,palms=0,cypress=0;
            foreach(var record in bindings.trees)
            {
                var r=Resolve(record.renderer); if(!r) throw new InvalidOperationException("Original tree is missing: "+record.path);
                var source=LoadMesh(record.mesh,record.meshName); var filter=r.GetComponent<MeshFilter>();
                if(record.kind=="Broadleaf")
                {
                    filter.sharedMesh=LoadMesh("Assets/_Project/DetroitTreeQuality/Meshes/"+record.meshName+".asset",record.meshName);
                }
                else
                {
                    string key=level+"_"+record.meshName;
                    if(!meshes.TryGetValue(key,out var saved))
                    {
                        saved=GroundedCopy(source,r,record,level);meshes.Add(key,saved);
                    }
                    filter.sharedMesh=saved;
                }
                var materials=record.materials.Select(p=>string.IsNullOrEmpty(p)?null:AssetDatabase.LoadAssetAtPath<Material>(p)).ToArray();
                foreach(int slot in record.barkSlots) {materials[slot]=record.kind=="Palm"?palm:record.kind=="Broadleaf"?cylindrical:bark;trunks++;}
                // Dense cypress foliage hides its trunk. Preserve its authored leaf geometry and material assignments.
                r.sharedMaterials=materials;if(record.kind=="Palm")palms++;if(record.kind=="Cypress")cypress++;
            }
            report.AppendLine($"{level}: {bindings.trees.Length} tree renderers; {trunks} bark slots upgraded, including {palms} palms; {cypress} cypress crowns retain their authored foliage. {meshes.Count} shared buried-base meshes.");
        }

        static Material Bark(string name,bool palm)
        {
            string path=Assets+"/Materials/"+name+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            var template=AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/MapFinish20261023/Materials/Detroit tree bark.mat");
            if(!m) {m=new Material(template);AssetDatabase.CreateAsset(m,path);} else {m.shader=template.shader;m.CopyPropertiesFromMaterial(template);}
            m.name=name;
            // WhiteParty's existing tube UVs already follow the branch length and wrap at their seams.
            m.SetTextureScale("_BaseMap",name.StartsWith("WhiteParty",StringComparison.Ordinal)&&!name.Contains("cylindrical",StringComparison.Ordinal)?new Vector2(1,.625f):Vector2.one);
            if(palm)
            {
                foreach(var pair in new[]{("_BaseMap","Bark_BaseColor",true,false),("_BumpMap","Bark_NormalGL",false,true),("_MetallicGlossMap","Bark_MetallicSmoothness",false,false),("_OcclusionMap","Bark_Occlusion",false,false)})
                    m.SetTexture(pair.Item1,PalmTexture(pair.Item2,pair.Item3,pair.Item4));
                m.SetTexture("_MainTex",m.GetTexture("_BaseMap"));m.SetColor("_BaseColor",new Color(.9f,.87f,.81f));m.SetFloat("_BumpScale",.22f);
                PalmTexture("Bark_Roughness",false,false);PalmTexture("Bark_Height",false,false);
            }
            m.enableInstancing=true;EditorUtility.SetDirty(m);return m;
        }

        static Texture2D PalmTexture(string name,bool srgb,bool normal)
        {
            string path=Assets+"/Textures/Palm/"+name+".png";
            var ti=AssetImporter.GetAtPath(path) as TextureImporter;if(!ti)throw new FileNotFoundException("Missing independent palm texture",path);
            ti.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;ti.sRGBTexture=srgb;ti.flipGreenChannel=false;
            ti.wrapMode=TextureWrapMode.Repeat;ti.filterMode=FilterMode.Trilinear;ti.anisoLevel=8;ti.mipmapEnabled=true;ti.npotScale=TextureImporterNPOTScale.None;
            ti.maxTextureSize=2048;ti.textureCompression=TextureImporterCompression.CompressedHQ;ti.isReadable=false;
            ti.alphaSource=name=="Bark_MetallicSmoothness"?TextureImporterAlphaSource.FromInput:TextureImporterAlphaSource.None;
            ti.SaveAndReimport();return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Mesh GroundedCopy(Mesh source,MeshRenderer r,Binding record,string level)
        {
            var mesh=Object.Instantiate(source);mesh.name=source.name;var vertices=mesh.vertices;var uv=mesh.uv;
            int slot=record.barkSlots.Length>0?record.barkSlots[0]:0;var indices=mesh.GetTriangles(slot).Distinct().ToArray();
            var world=indices.Select(i=>r.transform.TransformPoint(vertices[i])).ToArray();float bottom=world.Min(p=>p.y);
            float blend=record.kind=="Winter"?.4f:.65f,burial=record.kind=="Winter"?.18f:record.kind=="Palm"?.55f:.35f;
            float maxY=world.Max(p=>p.y),minV=indices.Min(i=>uv[i].y),maxV=indices.Max(i=>uv[i].y);
            float palmTileScale=(maxY-bottom)/Mathf.Max(.001f,maxV-minV)/1.6f;
            foreach(int i in indices)
            {
                var p=r.transform.TransformPoint(vertices[i]);float t=1-Mathf.SmoothStep(0,1,(p.y-bottom)/blend);
                if(record.kind=="Palm")uv[i].y=(uv[i].y-minV)*palmTileScale;
                if(t>0) {p.y-=burial*t;vertices[i]=r.transform.InverseTransformPoint(p);}
            }
            mesh.vertices=vertices;mesh.uv=uv;mesh.RecalculateBounds();mesh.RecalculateTangents();
            string path=Assets+"/Meshes/"+level+"_"+source.name+".asset";var saved=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(saved) {saved.Clear();EditorUtility.CopySerialized(mesh,saved);Object.DestroyImmediate(mesh);EditorUtility.SetDirty(saved);return saved;}
            AssetDatabase.CreateAsset(mesh,path);return mesh;
        }

        static string SceneState()
        {
            var rows=new List<string>();
            foreach(var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach(var t in root.GetComponentsInChildren<Transform>(true)) rows.Add("T:"+GlobalObjectId.GetGlobalObjectIdSlow(t)+":"+EditorJsonUtility.ToJson(t));
                foreach(var c in root.GetComponentsInChildren<Collider>(true)) rows.Add("C:"+GlobalObjectId.GetGlobalObjectIdSlow(c)+":"+EditorJsonUtility.ToJson(c));
                foreach(var c in root.GetComponentsInChildren<MonoBehaviour>(true))if(c)rows.Add("M:"+GlobalObjectId.GetGlobalObjectIdSlow(c)+":"+EditorJsonUtility.ToJson(c));
                foreach(var l in root.GetComponentsInChildren<Light>(true))rows.Add("L:"+GlobalObjectId.GetGlobalObjectIdSlow(l)+":"+EditorJsonUtility.ToJson(l));
            }
            rows.Sort(StringComparer.Ordinal);return Hash128.Compute(string.Join("\n",rows)).ToString();
        }

        sealed class SurfaceState
        {
            readonly Vector3[] positions,normals;readonly Vector2[] uv,uv2;readonly Vector4[] tangents;readonly Color[] colors;readonly int[][] triangles;
            public SurfaceState(Mesh mesh)
            {
                positions=mesh.vertices;normals=mesh.normals;uv=mesh.uv;uv2=mesh.uv2;tangents=mesh.tangents;colors=mesh.colors;
                triangles=Enumerable.Range(0,mesh.subMeshCount).Select(mesh.GetTriangles).ToArray();
            }
            public void Check(Mesh mesh,StringBuilder report)
            {
                var p=mesh.vertices;var n=mesh.normals;var u=mesh.uv;var u2=mesh.uv2;var t=mesh.tangents;var c=mesh.colors;
                if(p.Length!=positions.Length||n.Length!=normals.Length||u.Length!=uv.Length||u2.Length!=uv2.Length||t.Length!=tangents.Length||c.Length!=colors.Length||mesh.subMeshCount!=triangles.Length)throw new InvalidOperationException("Reapplication changed tree topology: "+mesh.name);
                for(int s=0;s<triangles.Length;s++)if(!triangles[s].SequenceEqual(mesh.GetTriangles(s)))throw new InvalidOperationException("Reapplication changed tree indices: "+mesh.name);
                float dp=p.Select((v,i)=>(v-positions[i]).magnitude).DefaultIfEmpty(0).Max();
                float dn=n.Select((v,i)=>(v-normals[i]).magnitude).DefaultIfEmpty(0).Max();
                float du=u.Select((v,i)=>(v-uv[i]).magnitude).Concat(u2.Select((v,i)=>(v-uv2[i]).magnitude)).DefaultIfEmpty(0).Max();
                float dt=t.Select((v,i)=>(v-tangents[i]).magnitude).DefaultIfEmpty(0).Max();
                float dc=c.Select((v,i)=>((Vector4)v-(Vector4)colors[i]).magnitude).DefaultIfEmpty(0).Max();
                // Native transformed FBX reads can differ by float roundoff after an import/upload. Reject movement
                // larger than 0.2 mm in model coordinates and retain strict triangle/channel-count checks.
                if(dp>.0002f||dn>.0002f||du>.0002f||dt>.0002f||dc>.00001f)throw new InvalidOperationException($"Reapplication changed tree surface {mesh.name}: position {dp:R}, normal {dn:R}, UV {du:R}, tangent {dt:R}, color {dc:R}");
                report.AppendLine($"Stable repeat {mesh.name}: max vertex delta {dp:R}; max normal {dn:R}; max UV {du:R}; max tangent {dt:R}.");
            }
        }

        static void Verify(string level,Bindings records)
        {
            Guard();var log=new StringBuilder();int bark=0,contact=0;
            if(Trees().Length!=records.trees.Length)throw new InvalidOperationException("Tree count changed in "+level);
            foreach(var record in records.trees)
            {
                var r=Resolve(record.renderer);if(!r)throw new InvalidOperationException("Tree missing "+record.path);
                var mesh=r.GetComponent<MeshFilter>().sharedMesh;var source=LoadMesh(record.mesh,record.meshName);
                var vertices=mesh.vertices;var normals=mesh.normals;var uv=mesh.uv;var tangents=mesh.tangents;
                if(vertices.Any(p=>!float.IsFinite(p.x)||!float.IsFinite(p.y)||!float.IsFinite(p.z))||normals.Any(n=>!float.IsFinite(n.x)||!float.IsFinite(n.y)||!float.IsFinite(n.z)||n.sqrMagnitude<.5f))throw new InvalidOperationException("Invalid tree surface "+record.path);
                if(tangents.Length!=vertices.Length||tangents.Any(t=>!float.IsFinite(t.x)||!float.IsFinite(t.y)||!float.IsFinite(t.z)))throw new InvalidOperationException("Invalid tangent frame "+record.path);
                foreach(int slot in record.barkSlots)
                {
                    var m=r.sharedMaterials[slot];
                    if(!m||!AssetDatabase.GetAssetPath(m).StartsWith(Assets+"/Materials/",StringComparison.Ordinal))throw new InvalidOperationException("Tree uses an unisolated material "+record.path);
                    foreach(string property in new[]{"_BaseMap","_BumpMap","_MetallicGlossMap","_OcclusionMap"})if(!m.GetTexture(property))throw new InvalidOperationException("Missing PBR map "+property);
                    bark++;
                }
                // All native palm frond submeshes keep their exact source geometry and original material assets.
                if(record.kind=="Palm")
                {
                    var p=source.vertices;var n=source.normals;var u=source.uv;
                    for(int slot=0;slot<source.subMeshCount;slot++)if(!record.barkSlots.Contains(slot))
                    {
                        var triangles=source.GetTriangles(slot);
                        if(!mesh.GetTriangles(slot).SequenceEqual(triangles)||triangles.Distinct().Any(i=>vertices[i]!=p[i]||normals[i]!=n[i]||uv[i]!=u[i])||AssetDatabase.GetAssetPath(r.sharedMaterials[slot])!=record.materials[slot])throw new InvalidOperationException("Palm fronds changed: "+record.path);
                    }
                }
                // Compare the lowest rendered ring to the original foot plane, including all branches/caps.
                var originalVertices=source.vertices;int baseSlot=record.barkSlots.Length>0?record.barkSlots[0]:0;
                float oldBottom=source.GetTriangles(baseSlot).Distinct().Min(i=>r.transform.TransformPoint(originalVertices[i]).y);
                float newBottom=mesh.GetTriangles(baseSlot).Distinct().Min(i=>r.transform.TransformPoint(vertices[i]).y);
                if(newBottom>oldBottom-.04f)throw new InvalidOperationException("Trunk is not embedded: "+record.path);
                contact++;
            }
            log.AppendLine($"PASS {level}: {records.trees.Length} trees, {bark} isolated PBR bark slots, {contact} embedded feet, finite surface normals/tangents and unchanged palm fronds.");
            File.WriteAllText(Output+"/"+level+"-verification.txt",log.ToString());Debug.Log("[OtherLevelTrees] "+log);
        }

        public static void FinishSaved()
        {
            CheckMansion();
            OcclusionCullingBake.BakeWhiteParty();CheckMansion();
            OcclusionCullingBake.BakeAfterParty();CheckMansion();
            foreach(string level in Levels)
            {
                EditorSceneManager.OpenScene(SceneFolder+level+".unity",OpenSceneMode.Single);Guard();var records=Sources(level);Verify(level,records);AuditGround(level,records);Capture(level,"after");
            }
            CheckMansion();File.WriteAllText(Output+"/final-status.txt","PASS both saved scenes, isolated PBR trees, embedded bases and scene-specific occlusion bakes.\nPASS protected Mansion scene and dependency hashes unchanged.\n");
        }
    }
}
#endif
