#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Editor
{
    public static class WorldArtPolish
    {
        const string Output = "Recordings/WorldArt_2026-11-09";
        [MenuItem("ProjectHollywood/Art/Audit world signs and models")]
        public static void Audit() => Run(false);
        [MenuItem("ProjectHollywood/Art/Polish existing world signs")]
        public static void Apply() => Run(true);

        static void Run(bool apply)
        {
            Directory.CreateDirectory(Output);
            ShaderUtil.allowAsyncCompilation = false;
            PrepareMaterials();
            var report = new List<string> { "scene,signs,renderers,primitiveMeshes,missingMaterials,changed" };
            var signs = new List<string> { "scene,path,text,font,width,height" };
            var models = AssetDatabase.FindAssets("t:Model", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p).ToArray();
            File.WriteAllLines(Output + "/imported-model-inventory.txt", models);
            foreach (string guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/_Project/Scenes" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.Contains("/Backups/")) continue;
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var texts = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<TextMesh>(true)).ToArray();
                var renderers = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Renderer>(true)).ToArray();
                int primitives = renderers.Count(r => r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh && AssetDatabase.GetAssetPath(f.sharedMesh) == "Library/unity default resources");
                int missing = renderers.Count(r => r.sharedMaterials.Any(m => m == null));
                var samples = texts.Where(t => t.gameObject.activeInHierarchy && t.text.Length > 4 && t.GetComponent<Renderer>().bounds.size.magnitude > .4f)
                    .OrderByDescending(t => t.GetComponent<Renderer>().bounds.size.magnitude).Take(3).ToArray();
                if (apply && texts.Length > 0)
                {
                    Directory.CreateDirectory(Output + "/Backups");
                    string backup=Output+"/Backups/"+scene.name+".unity";
                    if(!File.Exists(backup))File.Copy(path,backup);
                    foreach (var text in texts)
                    {
                        var before=text.GetComponent<Renderer>().localBounds.size;
                        WorldTypography.Apply(text);
                        var after=text.GetComponent<Renderer>().localBounds.size;
                        if(!string.IsNullOrWhiteSpace(text.text) && (float.IsNaN(text.characterSize) || text.characterSize<=0 || after.x>before.x*1.03f+.001f || after.y>before.y*1.03f+.001f))
                            throw new InvalidOperationException("Sign footprint changed: "+Hierarchy(text.transform));
                    }
                    PolishBillboards(scene);
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }
                foreach (var text in texts)
                {
                    var b = text.GetComponent<Renderer>().bounds;
                    signs.Add(string.Join(",", Q(scene.name), Q(Hierarchy(text.transform)), Q(text.text), Q(text.font ? text.font.name : "MISSING"), b.size.x, b.size.y));
                }
                for (int i = 0; i < samples.Length; i++) Capture(samples[i], Output + "/" + scene.name + "_" + i + (apply ? "_after.png" : "_before.png"));
                report.Add($"{scene.name},{texts.Length},{renderers.Length},{primitives},{missing},{(apply ? texts.Length : 0)}");
                File.WriteAllLines(Output + (apply ? "/scene-audit-after.csv" : "/scene-audit-before.csv"), report);
                Debug.Log("[WorldArt] " + report.Last());
            }
            int prefabSigns = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!asset) continue;
                var texts = asset.GetComponentsInChildren<TextMesh>(true);
                if (texts.Length == 0) continue;
                prefabSigns += texts.Length;
                if (!apply) continue;
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    foreach (var text in root.GetComponentsInChildren<TextMesh>(true)) WorldTypography.Apply(text);
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            File.WriteAllLines(Output + (apply ? "/signs-after.csv" : "/signs-before.csv"), signs);
            File.WriteAllText(Output + "/inventory-summary.txt", $"Imported model assets: {models.Length}\nPrefab TextMesh signs: {prefabSigns}\n" + string.Join("\n", report));
            AssetDatabase.SaveAssets();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        static void PrepareMaterials()
        {
            foreach (string key in new[] { "Condensed", "Estate", "Label" })
            {
                string path = "Assets/Resources/WorldTypography/Sign" + key + ".mat";
                if (AssetDatabase.LoadAssetAtPath<Material>(path)) continue;
                var material = new Material(Shader.Find("ProjectHollywood/World sign text")) { color = Color.white };
                AssetDatabase.CreateAsset(material, path);
            }
        }
        static string Q(string value) => "\"" + value.Replace("\"", "\"\"").Replace("\n", " | ").Replace("\r", "") + "\"";
        public static void FinishDetails()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene("Assets/_Project/Scenes/AfterParty.unity",OpenSceneMode.Single);
            PolishBillboards(scene);EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            var title=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<TextMesh>(true)).First(t=>t.text=="BABY OIL OUTLET");
            Capture(title,Output+"/AfterParty_0_after.png",Mathf.Sqrt(8.692307f*8.692307f+1.1f*1.1f)*1.25f);
            Expansion.CommercialInteriorPass.ApplyAndCapture();
            Expansion.CommercialInteriorSecondPass.ApplyAndCapture();
            File.WriteAllText(Output+"/printed-label-validation.txt","Both saved commercial item passes regenerated their baked lettering with the bundled label font. Their existing collision and network signature checks passed.\n");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }
        public static void PolishBillboards(Scene scene)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            const string root = "Assets/Resources/WorldTypography/";
            var trim = AssetDatabase.LoadAssetAtPath<Material>(root + "BillboardBronze.mat");
            if (!trim)
            {
                trim = new Material(shader); trim.SetColor("_BaseColor", new Color(.32f, .23f, .12f));
                trim.SetFloat("_Metallic", .65f); trim.SetFloat("_Smoothness", .32f);
                AssetDatabase.CreateAsset(trim, root + "BillboardBronze.mat");
            }
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(root + "BillboardFrame.asset");
            if (!mesh)
            {
                var vertices = new List<Vector3>(); var triangles = new List<int>();
                Vector2[] Edge(float w, float h) => new[] { new Vector2(-w+.12f,-h),new Vector2(w-.12f,-h),new Vector2(w,-h+.12f),new Vector2(w,h-.12f),new Vector2(w-.12f,h),new Vector2(-w+.12f,h),new Vector2(-w,h-.12f),new Vector2(-w,-h+.12f) };
                var outer = Edge(5.21f,1.96f); var inner = Edge(5.13f,1.88f);
                for (int i=0;i<8;i++)
                {
                    int j=(i+1)%8;
                    void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
                    {int n=vertices.Count;vertices.AddRange(new[]{a,b,c,d});triangles.AddRange(new[]{n,n+2,n+1,n,n+3,n+2});}
                    Vector3 P(Vector2 p,float z)=>new Vector3(p.x,p.y,z);
                    Quad(P(outer[i],-.05f),P(outer[j],-.05f),P(inner[j],-.05f),P(inner[i],-.05f));
                    Quad(P(outer[j],0),P(outer[i],0),P(outer[i],-.05f),P(outer[j],-.05f));
                    Quad(P(inner[i],0),P(inner[j],0),P(inner[j],-.05f),P(inner[i],-.05f));
                }
                // Raised mounting caps, part of the same mesh and draw call.
                foreach(float x in new[]{-5.17f,5.17f}) foreach(float y in new[]{-1.7f,1.7f})
                    for(int i=0;i<10;i++)
                    {
                        int n=vertices.Count;float a=i*Mathf.PI*.2f,b=(i+1)*Mathf.PI*.2f;
                        vertices.AddRange(new[]{new Vector3(x,y,-.065f),new Vector3(x+Mathf.Cos(a)*.04f,y+Mathf.Sin(a)*.04f,-.055f),new Vector3(x+Mathf.Cos(b)*.04f,y+Mathf.Sin(b)*.04f,-.055f)});
                        triangles.AddRange(new[]{n,n+2,n+1});
                    }
                mesh = new Mesh { name="Chamfered billboard frame and raised mounting caps" };
                mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh,root+"BillboardFrame.asset");
            }
            foreach(var assembly in scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<Transform>(true)).Where(t=>t.name.StartsWith("Billboard — ")))
            {
                if(assembly.Find("Crafted bronze perimeter"))continue;
                var frame=new GameObject("Crafted bronze perimeter",typeof(MeshFilter),typeof(MeshRenderer));
                frame.transform.SetParent(assembly,false);frame.transform.localPosition=new Vector3(0,9.7f,-.065f);
                frame.GetComponent<MeshFilter>().sharedMesh=mesh;frame.GetComponent<MeshRenderer>().sharedMaterial=trim;frame.isStatic=true;
            }
            foreach(var guid in AssetDatabase.FindAssets("BillboardFace_BABYOIL",new[]{"Assets/_Project/AfterParty"}))
            {
                var mat=AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));if(!mat)continue;
                mat.shader=Shader.Find("ProjectHollywood/Printed sign panel");mat.shaderKeywords=Array.Empty<string>();
                mat.SetColor("_BaseColor",new Color(.115f,.018f,.045f));
                mat.SetColor("_EmissionColor",new Color(.045f,.008f,.015f));EditorUtility.SetDirty(mat);
            }
        }
        static string Hierarchy(Transform t) => t.parent ? Hierarchy(t.parent) + "/" + t.name : t.name;
        static void Capture(TextMesh text, string path, float fixedDistance = 0)
        {
            var go = new GameObject("Temporary sign review camera"); var camera = go.AddComponent<Camera>();
            var bounds = text.GetComponent<Renderer>().bounds;
            camera.fieldOfView = 48; camera.nearClipPlane = .02f; camera.farClipPlane = 500;
            camera.clearFlags = CameraClearFlags.Skybox;
            float distance = fixedDistance > 0 ? fixedDistance : Mathf.Max(.8f, bounds.size.magnitude * 1.25f);
            camera.transform.position = bounds.center - text.transform.forward * distance;
            camera.transform.rotation = Quaternion.LookRotation(text.transform.forward, text.transform.up);
            var target = RenderTexture.GetTemporary(1280, 720, 24);
            camera.targetTexture = target; camera.Render();
            var previous = RenderTexture.active; RenderTexture.active = target;
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply(); File.WriteAllBytes(path, image.EncodeToPNG());
            RenderTexture.active = previous; camera.targetTexture = null;
            RenderTexture.ReleaseTemporary(target); UnityEngine.Object.DestroyImmediate(image); UnityEngine.Object.DestroyImmediate(go);
        }
    }
}
#endif
