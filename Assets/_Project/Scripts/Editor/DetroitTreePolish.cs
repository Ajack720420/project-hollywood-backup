#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    /// <summary>Targeted bark and buried trunk feet. Retains tree poses, leaves and all gameplay geometry.</summary>
    public static partial class DetroitTreePolish
    {
        const string OriginalMeshes = "Packages/com.detroit.housebuilder/Kit/Meshes/tree/";
        const string BarkPath = "Assets/_Project/MapFinish20261023/Materials/Detroit tree bark.mat";

        [MenuItem("ProjectHollywood/Detroit/Improve tree bark and ground contact")]
        public static void Run()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(Output);
            if (!File.Exists(Output + "/DetroitNeighborhood.before.unity")) File.Copy(ScenePath, Output + "/DetroitNeighborhood.before.unity");
            var baseline = GameplaySignature();
            Directory.CreateDirectory(AssetRoot + "/Meshes");
            AssetDatabase.Refresh();
            var bark = ConfigureBark(); var report = new StringBuilder();
            int removed = RemoveLegacyRoots();
            var cache = new Dictionary<string, Mesh>(); var trees = Trees();
            foreach (var renderer in trees)
            {
                var filter = renderer.GetComponent<MeshFilter>(); var kind = filter.sharedMesh.name;
                // Always rebuild from the package original. Reapplication never accumulates UV edits or burial.
                var original = AssetDatabase.LoadAllAssetsAtPath(OriginalMeshes + kind + ".fbx").OfType<Mesh>().FirstOrDefault(m => m.name == kind);
                if (!original) throw new InvalidOperationException("Cannot find original tree mesh " + kind);
                if (!cache.TryGetValue(kind, out var mesh)) cache.Add(kind, mesh = BuildMesh(original, report));
                filter.sharedMesh = mesh;
                var materials = renderer.sharedMaterials;
                materials[0] = bark; renderer.sharedMaterials = materials;
            }
            if (GameplaySignature() != baseline) throw new InvalidOperationException("Tree pass altered gameplay, lights or colliders.");
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            report.AppendLine($"Saved {trees.Length} tree renderers using {cache.Count} shared meshes. Removed {removed} oversized root objects.");
            File.WriteAllText(Output + "/apply-report.txt", report.ToString());
            // Reopen the serialized scene before auditing and rendering the delivered result.
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            VerifySaved(); Capture("after");
            Debug.Log("[DetroitTreePolish] Complete.\n" + report);
        }

        public static Material ConfigureBark()
        {
            var color = Texture("Bark_BaseColor", true);
            var normal = Texture("Bark_NormalGL", false, true);
            var metallic = Texture("Bark_MetallicSmoothness", false);
            var ao = Texture("Bark_Occlusion", false);
            // Keep the source utility maps ready for reuse, with the same linear import convention.
            Texture("Bark_Roughness",false); Texture("Bark_Height",false);
            var bark = AssetDatabase.LoadAssetAtPath<Material>(BarkPath);
            if (!bark) throw new InvalidOperationException("Missing Detroit bark material.");
            bark.shader = Shader.Find("Universal Render Pipeline/Lit");
            bark.SetTexture("_BaseMap",color); bark.SetTexture("_MainTex",color);
            bark.SetTextureScale("_BaseMap",Vector2.one); bark.SetTextureOffset("_BaseMap",Vector2.zero);
            bark.SetTextureScale("_MainTex",Vector2.one); bark.SetTextureOffset("_MainTex",Vector2.zero);
            bark.SetColor("_BaseColor",new Color(.90f,.88f,.84f)); bark.SetColor("_Color",new Color(.90f,.88f,.84f));
            bark.SetTexture("_BumpMap",normal); bark.SetFloat("_BumpScale",.62f); bark.EnableKeyword("_NORMALMAP");
            bark.SetTexture("_MetallicGlossMap",metallic); bark.EnableKeyword("_METALLICSPECGLOSSMAP");
            bark.SetFloat("_Metallic",0); bark.SetFloat("_Smoothness",1); bark.SetFloat("_GlossMapScale",1);
            bark.SetFloat("_SmoothnessTextureChannel",0); bark.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            bark.SetTexture("_OcclusionMap",ao); bark.SetFloat("_OcclusionStrength",.48f); bark.EnableKeyword("_OCCLUSIONMAP");
            bark.SetTexture("_ParallaxMap",null); bark.DisableKeyword("_PARALLAXMAP");
            bark.DisableKeyword("_EMISSION"); bark.SetColor("_EmissionColor",Color.black); bark.enableInstancing = true;
            EditorUtility.SetDirty(bark); return bark;
        }

        static Texture2D Texture(string name, bool srgb, bool normal = false)
        {
            string path = AssetRoot + "/Textures/" + name + ".png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) throw new FileNotFoundException("Missing bark map",path);
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = srgb; importer.convertToNormalmap = false; importer.flipGreenChannel = false;
            importer.wrapMode = TextureWrapMode.Repeat; importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 8; importer.mipmapEnabled = true; importer.maxTextureSize = 2048;
            importer.npotScale = TextureImporterNPOTScale.None; importer.isReadable = false;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.alphaSource = name.EndsWith("MetallicSmoothness",StringComparison.Ordinal) ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.SaveAndReimport(); return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static int RemoveLegacyRoots()
        {
            var groups = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,FindObjectsSortMode.None)
                .Where(t => t.name.StartsWith("Tree root flares",StringComparison.Ordinal)).ToArray();
            int count = groups.Sum(g => g.GetComponentsInChildren<MeshRenderer>(true).Length);
            foreach (var group in groups) Object.DestroyImmediate(group.gameObject);
            return count;
        }

        // Also called by the older map finish pass, so rerunning it cannot restore the exposed roots.
        public static void ApplyToOpenScene()
        {
            RemoveLegacyRoots(); var material = ConfigureBark();
            var report = new StringBuilder(); var cache = new Dictionary<string,Mesh>();
            foreach (var renderer in Trees())
            {
                var f = renderer.GetComponent<MeshFilter>(); var kind = f.sharedMesh.name;
                if (!cache.TryGetValue(kind,out var mesh))
                {
                    Directory.CreateDirectory(AssetRoot + "/Meshes"); AssetDatabase.Refresh();
                    var original = AssetDatabase.LoadAllAssetsAtPath(OriginalMeshes + kind + ".fbx").OfType<Mesh>().First(m => m.name == kind);
                    cache[kind] = mesh = BuildMesh(original,report);
                }
                f.sharedMesh = mesh; var materials = renderer.sharedMaterials; materials[0] = material; renderer.sharedMaterials = materials;
            }
        }

        readonly struct PositionKey : IEquatable<PositionKey>
        {
            readonly int x,y,z;
            public PositionKey(Vector3 p) { x = Mathf.RoundToInt(p.x*10000); y = Mathf.RoundToInt(p.y*10000); z = Mathf.RoundToInt(p.z*10000); }
            public bool Equals(PositionKey b) => x == b.x && y == b.y && z == b.z;
            public override bool Equals(object b) => b is PositionKey k && Equals(k);
            public override int GetHashCode() => unchecked((x*397 ^ y)*397 ^ z);
        }

        sealed class Tube
        {
            public Vector3 center,axis,right,forward;
            public float circumference;
        }

        static Mesh BuildMesh(Mesh source, StringBuilder report)
        {
            var originalPositions = source.vertices; var positions = (Vector3[])originalPositions.Clone(); var normals = source.normals; var originalUv = source.uv;
            var barkTriangles = source.GetTriangles(0); var barkIndices = barkTriangles.Distinct().ToArray();
            var parent = Enumerable.Range(0,positions.Length).ToArray();
            int Find(int i) { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; }
            void Join(int a,int b) { a=Find(a); b=Find(b); if(a!=b) parent[b]=a; }
            var welded = new Dictionary<PositionKey,int>();
            foreach (int i in barkIndices)
            {
                var key = new PositionKey(positions[i]);
                if (welded.TryGetValue(key,out int other)) Join(i,other); else welded.Add(key,i);
            }
            for (int t=0;t<barkTriangles.Length;t+=3) { Join(barkTriangles[t],barkTriangles[t+1]); Join(barkTriangles[t],barkTriangles[t+2]); }
            var components = barkIndices.GroupBy(Find).ToArray();
            var tubes = new Dictionary<int,Tube>();
            var smoothNormals = new Dictionary<PositionKey,List<Vector3>>();
            foreach (int i in barkIndices)
            {
                var key = new PositionKey(positions[i]); if (!smoothNormals.TryGetValue(key,out var list)) smoothNormals.Add(key,list = new List<Vector3>());
                list.Add(normals[i]);
            }
            foreach (var component in components)
            {
                var points = component.GroupBy(i=>new PositionKey(positions[i])).Select(g=>positions[g.First()]).ToArray();
                var center = points.Aggregate(Vector3.zero,(a,p)=>a+p)/points.Length;
                var axis = (points.OrderBy(p=>p.y).Last()-points.OrderBy(p=>p.y).First()).normalized;
                if (axis.sqrMagnitude < .5f) axis=Vector3.up;
                for (int iteration=0; iteration<20; iteration++)
                {
                    var next=Vector3.zero; foreach(var p in points) { var d=p-center; next += d*Vector3.Dot(d,axis); }
                    if (next.sqrMagnitude>1e-10f) axis=next.normalized;
                }
                if (axis.y<0) axis=-axis;
                var right=Vector3.Cross(axis,Mathf.Abs(Vector3.Dot(axis,Vector3.forward))<.95f ? Vector3.forward : Vector3.right).normalized;
                var forward=Vector3.Cross(right,axis).normalized;
                var radii=points.Select(p=>Vector3.ProjectOnPlane(p-center,axis).magnitude).OrderBy(r=>r).ToArray();
                float radius=radii[radii.Length/2];
                tubes.Add(component.Key,new Tube {center=center,axis=axis,right=right,forward=forward,circumference=Mathf.Max(.05f,2*Mathf.PI*radius)});
            }
            // Extend the existing trunk ring into the soil. No projecting surface roots or added objects.
            float low=barkIndices.Min(i=>positions[i].y);
            var foot=barkIndices.Where(i=>positions[i].y<low+.025f && new Vector2(positions[i].x,positions[i].z).magnitude<.6f).ToArray();
            // Spruce foliage extends below its trunk pivot; bury farther to bridge that authored offset too.
            float burial=source.name.Contains("Spruce",StringComparison.Ordinal) ? .78f : .48f;
            foreach(int i in foot) { positions[i].x*=1.10f; positions[i].z*=1.10f; positions[i].y-=burial; }
            var outP=positions.ToList(); var outN=normals.ToList(); var outUv=originalUv.ToList();
            var newBark=new int[barkTriangles.Length];
            for(int t=0;t<barkTriangles.Length;t+=3)
            {
                var tube=tubes[Find(barkTriangles[t])]; var angles=new float[3];
                for(int c=0;c<3;c++)
                {
                    var p=positions[barkTriangles[t+c]]-tube.center;
                    angles[c]=Mathf.Atan2(Vector3.Dot(p,tube.forward),Vector3.Dot(p,tube.right))/(2*Mathf.PI);
                    if(c>0) { while(angles[c]-angles[0]>.5f) angles[c]-=1; while(angles[c]-angles[0]<-.5f) angles[c]+=1; }
                }
                for(int c=0;c<3;c++)
                {
                    int i=barkTriangles[t+c]; var p=positions[i]; var oldNormal=normals[i]; var sum=Vector3.zero;
                    // The original faces have duplicated vertices. Smooth matching tube sides, preserving end caps.
                    var key=new PositionKey(originalPositions[i]);
                    foreach(var n in smoothNormals[key]) if(Vector3.Dot(n,oldNormal)>.45f) sum+=n;
                    newBark[t+c]=outP.Count; outP.Add(p); outN.Add(sum.sqrMagnitude>1e-8f?sum.normalized:oldNormal);
                    float repeats=Mathf.Max(1,Mathf.Round(tube.circumference/.8f));
                    outUv.Add(new Vector2(angles[c]*repeats,Vector3.Dot(p-tube.center,tube.axis)/1.6f));
                }
            }
            var mesh=new Mesh {name=source.name,indexFormat=IndexFormat.UInt32};
            mesh.SetVertices(outP); mesh.SetNormals(outN); mesh.SetUVs(0,outUv); mesh.subMeshCount=source.subMeshCount;
            mesh.SetTriangles(newBark,0);
            for(int s=1;s<source.subMeshCount;s++) mesh.SetTriangles(source.GetTriangles(s),s);
            mesh.RecalculateBounds(); mesh.RecalculateTangents();
            string path=AssetRoot+"/Meshes/"+source.name+".asset"; var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(existing) { EditorUtility.CopySerialized(mesh,existing); Object.DestroyImmediate(mesh); mesh=existing; EditorUtility.SetDirty(mesh); }
            else AssetDatabase.CreateAsset(mesh,path);
            report.AppendLine($"{source.name}: {components.Length} cylindrical bark islands, {foot.Length} buried base vertices, {mesh.vertexCount} vertices; foliage triangles/UV/normals unchanged.");
            return mesh;
        }

        static string GameplaySignature()
        {
            var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene(); var rows=new List<string>();
            foreach(var root in scene.GetRootGameObjects())
            {
                foreach(var c in root.GetComponentsInChildren<Collider>(true)) rows.Add("C:"+GlobalObjectId.GetGlobalObjectIdSlow(c)+":"+EditorJsonUtility.ToJson(c));
                foreach(var c in root.GetComponentsInChildren<MonoBehaviour>(true)) if(c) rows.Add("M:"+GlobalObjectId.GetGlobalObjectIdSlow(c)+":"+EditorJsonUtility.ToJson(c));
                foreach(var l in root.GetComponentsInChildren<Light>(true)) rows.Add("L:"+GlobalObjectId.GetGlobalObjectIdSlow(l)+":"+EditorJsonUtility.ToJson(l));
            }
            rows.Sort(StringComparer.Ordinal); return Hash128.Compute(string.Join("\n",rows)).ToString();
        }

        public static void VerifySaved()
        {
            var report=new StringBuilder(); var trees=Trees();
            var bark=AssetDatabase.LoadAssetAtPath<Material>(BarkPath);
            foreach(var pair in new[] { ("_BaseMap","Bark_BaseColor"), ("_BumpMap","Bark_NormalGL"), ("_MetallicGlossMap","Bark_MetallicSmoothness"), ("_OcclusionMap","Bark_Occlusion") })
                if(!bark || !bark.GetTexture(pair.Item1) || AssetDatabase.GetAssetPath(bark.GetTexture(pair.Item1))!=AssetRoot+"/Textures/"+pair.Item2+".png") throw new InvalidOperationException("Missing PBR map: "+pair.Item1);
            if(!bark.IsKeywordEnabled("_NORMALMAP") || !bark.IsKeywordEnabled("_METALLICSPECGLOSSMAP") || !bark.IsKeywordEnabled("_OCCLUSIONMAP")) throw new InvalidOperationException("PBR shader features are disabled.");
            foreach(var name in new[] { "Bark_BaseColor","Bark_NormalGL","Bark_MetallicSmoothness","Bark_Occlusion","Bark_Roughness","Bark_Height" })
            {
                var importer=(TextureImporter)AssetImporter.GetAtPath(AssetRoot+"/Textures/"+name+".png");
                if(importer.sRGBTexture!=(name=="Bark_BaseColor") || !importer.mipmapEnabled || importer.wrapMode!=TextureWrapMode.Repeat || importer.anisoLevel!=8) throw new InvalidOperationException("Incorrect texture import: "+name);
                if(name=="Bark_NormalGL" && (importer.textureType!=TextureImporterType.NormalMap || importer.flipGreenChannel)) throw new InvalidOperationException("Incorrect tangent normal convention.");
            }
            if(trees.Length!=575) throw new InvalidOperationException("Tree population changed: "+trees.Length);
            if(Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,FindObjectsSortMode.None).Any(t=>t.name=="Root flare")) throw new InvalidOperationException("Legacy exposed roots remain.");
            var grounds=Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None).Where(c=>c.name.Contains("ground",StringComparison.OrdinalIgnoreCase)).ToArray();
            float maximumGap=float.NegativeInfinity; int samples=0;
            var feet=trees.Select(r=>r.GetComponent<MeshFilter>().sharedMesh).Distinct().ToDictionary(m=>m,m=>
            {
                var vertices=m.vertices;
                return m.GetTriangles(0).Distinct().Where(i=>vertices[i].y<-.4f && new Vector2(vertices[i].x,vertices[i].z).magnitude<.6f).Select(i=>vertices[i]).Distinct().ToArray();
            });
            foreach(var r in trees)
            {
                var mesh=r.GetComponent<MeshFilter>().sharedMesh;
                if(!AssetDatabase.GetAssetPath(mesh).StartsWith(AssetRoot,StringComparison.Ordinal)) throw new InvalidOperationException("Unconverted tree: "+r.name);
                if(r.sharedMaterials[0]!=bark) throw new InvalidOperationException("Tree does not use the custom bark: "+r.name);
                foreach(var vertex in feet[mesh])
                {
                    var p=r.transform.TransformPoint(vertex); var ray=new Ray(new Vector3(p.x,p.y+15,p.z),Vector3.down);
                    foreach(var ground in grounds) if(ground.Raycast(ray,out var hit,30)) { maximumGap=Mathf.Max(maximumGap,p.y-hit.point.y); samples++; }
                }
            }
            if(maximumGap>-.015f) throw new InvalidOperationException("A trunk base is above soil: "+maximumGap);
            foreach(var mesh in trees.Select(r=>r.GetComponent<MeshFilter>().sharedMesh).Distinct())
            {
                var normals=mesh.normals; var tangents=mesh.tangents;
                if(normals.Any(n=>!float.IsFinite(n.x)||!float.IsFinite(n.y)||!float.IsFinite(n.z)||n.sqrMagnitude<.5f)) throw new InvalidOperationException("Invalid bark normals: "+mesh.name);
                if(tangents.Any(n=>!float.IsFinite(n.x)||!float.IsFinite(n.y)||!float.IsFinite(n.z))) throw new InvalidOperationException("Invalid tangents: "+mesh.name);
                var original=AssetDatabase.LoadAllAssetsAtPath(OriginalMeshes+mesh.name+".fbx").OfType<Mesh>().First(m=>m.name==mesh.name);
                var vertices=mesh.vertices; var uv=mesh.uv; var originalVertices=original.vertices; var originalNormals=original.normals; var originalUv=original.uv;
                for(int s=1;s<mesh.subMeshCount;s++)
                {
                    var indices=mesh.GetTriangles(s);
                    if(!indices.SequenceEqual(original.GetTriangles(s)) || indices.Distinct().Any(i=>vertices[i]!=originalVertices[i] || normals[i]!=originalNormals[i] || uv[i]!=originalUv[i])) throw new InvalidOperationException("Foliage geometry or mapping altered.");
                }
                if(mesh.GetTriangles(0).Distinct().Any(i=>new Vector3(tangents[i].x,tangents[i].y,tangents[i].z).sqrMagnitude<.5f)) throw new InvalidOperationException("A bark tangent is degenerate: "+mesh.name);
                report.AppendLine("PASS "+mesh.name+": finite normals/tangents and original foliage positions, normals, UVs and triangle indices.");
            }
            if(samples==0) throw new InvalidOperationException("Ground contact audit had no samples.");
            report.AppendLine($"PASS {trees.Length} trees; no oversized root objects; {samples} ground samples; highest base vertex {maximumGap:F4}m relative to soil.");
            report.AppendLine("PASS all trees use shared saved meshes; all bark uses custom albedo, Y+ normal, metallic/smoothness and occlusion maps.");
            File.WriteAllText(Output+"/verification.txt",report.ToString()); Debug.Log("[DetroitTreePolish] "+report);
        }
    }
}
#endif
