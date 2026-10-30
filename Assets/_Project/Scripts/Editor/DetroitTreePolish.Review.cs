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
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    public static partial class DetroitTreePolish
    {
        const string ScenePath = "Assets/_Project/Scenes/DetroitNeighborhood.unity";
        public const string Output = "Recordings/Detroit_Trees_2026-10-29";
        public const string AssetRoot = "Assets/_Project/DetroitTreeQuality";

        static MeshRenderer[] Trees() => Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(r => r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh && f.sharedMesh.name.StartsWith("DHB_Tree", StringComparison.Ordinal)).ToArray();

        public static void Survey()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(Output);
            if (!File.Exists(Output + "/DetroitNeighborhood.before.unity")) File.Copy(ScenePath, Output + "/DetroitNeighborhood.before.unity");
            var log = new StringBuilder();
            var trees = Trees();
            log.AppendLine("Tree renderers: " + trees.Length);
            foreach (var group in trees.GroupBy(r => r.GetComponent<MeshFilter>().sharedMesh))
            {
                var mesh = group.Key; var vertices = mesh.vertices; var uv = mesh.uv;
                var bark = mesh.GetTriangles(0).Distinct().ToArray();
                log.AppendLine($"{mesh.name}: instances={group.Count()}, vertices={vertices.Length}, bark vertices={bark.Length}, tangents={mesh.tangents.Length}, bounds={mesh.bounds}");
                log.AppendLine("UV range: " + string.Join(" / ", new[] { bark.Min(i => uv[i].x), bark.Max(i => uv[i].x), bark.Min(i => uv[i].y), bark.Max(i => uv[i].y) }));
                foreach (var ring in bark.Where(i => vertices[i].y < .75f).GroupBy(i => Mathf.Round(vertices[i].y * 1000) / 1000).OrderBy(g => g.Key))
                    log.AppendLine($"  y={ring.Key:F3} count={ring.Count()} radius={ring.Average(i => new Vector2(vertices[i].x, vertices[i].z).magnitude):F4}, uv={string.Join("; ", ring.Take(4).Select(i => $"{vertices[i]:F3}={uv[i]:F3}"))}");
            }
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name == "Wayfinding marker (modelled)")) log.AppendLine($"Wayfinding: {t.position:F3} yaw {t.eulerAngles.y:F1}");
            foreach (var c in Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None).Where(c => c.name.Contains("ground", StringComparison.OrdinalIgnoreCase))) log.AppendLine($"Ground collider: {c.name}, bounds {c.bounds}");
            File.WriteAllText(Output + "/survey.txt", log.ToString());
            Capture("before");
            Debug.Log("[DetroitTreePolish] Survey complete.\n" + log);
        }

        public static void FinishSaved()
        {
            // Matched captures use a temporary copy of the untouched scene, including the original bark settings.
            const string temporary = "Assets/_Project/Scenes/__DetroitTreeBefore.unity";
            if (File.Exists(temporary)) throw new InvalidOperationException("Temporary tree review path is occupied.");
            Material oldBark = null;
            try
            {
                File.Copy(Output + "/DetroitNeighborhood.before.unity",temporary);
                AssetDatabase.ImportAsset(temporary,ImportAssetOptions.ForceSynchronousImport);
                EditorSceneManager.OpenScene(temporary,OpenSceneMode.Single);
                oldBark = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                oldBark.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/MapFinish20261023/Textures/TreeBark_Color.png"));
                oldBark.SetTextureScale("_BaseMap",new Vector2(.34f,.5f)); oldBark.SetColor("_BaseColor",new Color(.92f,.84f,.76f));
                oldBark.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/MapFinish20261023/Textures/TreeBark_NormalGL.png"));
                oldBark.SetFloat("_BumpScale",1.4f); oldBark.EnableKeyword("_NORMALMAP"); oldBark.SetFloat("_Smoothness",.18f);
                foreach(var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                {
                    var materials=r.sharedMaterials;
                    for(int i=0;i<materials.Length;i++) if(materials[i] && AssetDatabase.GetAssetPath(materials[i])==BarkPath) materials[i]=oldBark;
                    r.sharedMaterials=materials;
                }
                Capture("before");
            }
            finally
            {
                EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
                if(oldBark) Object.DestroyImmediate(oldBark); AssetDatabase.DeleteAsset(temporary);
            }
            // Reapply once to verify stable shared mesh content, without rebuilding any other scene elements.
            var hashes=Trees().Select(r=>r.GetComponent<MeshFilter>().sharedMesh).Distinct().ToDictionary(m=>m.name,m=>Hash128.Compute(EditorJsonUtility.ToJson(m)).ToString());
            var gameplay=GameplaySignature();
            ApplyToOpenScene();
            foreach(var m in Trees().Select(r=>r.GetComponent<MeshFilter>().sharedMesh).Distinct())
                if(hashes[m.name]!=Hash128.Compute(EditorJsonUtility.ToJson(m)).ToString()) throw new InvalidOperationException("Reapplying changed tree mesh content: "+m.name);
            if(gameplay!=GameplaySignature()) throw new InvalidOperationException("Reapplying changed gameplay.");
            AssetDatabase.SaveAssets(); EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            OcclusionCullingBake.BakeDetroit();
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            VerifySaved(); Capture("after");
            File.WriteAllText(Output+"/final-status.txt","PASS repeat application, saved scene reload, tree/ground verification, matched before/after captures and Detroit occlusion bake.\n");
        }

        public static void VerifyFinalSaved()
        {
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            ConfigureBark(); AssetDatabase.SaveAssets(); VerifySaved();
            string occlusion="Assets/_Project/Scenes/DetroitNeighborhood/OcclusionCullingData.asset";
            long size=new FileInfo(occlusion).Length;
            if(size<1024) throw new InvalidOperationException("Missing baked occlusion data.");
            File.AppendAllText(Output+"/verification.txt",$"PASS saved occlusion data: {size} bytes.\n");
        }

        static void Capture(string label)
        {
            Directory.CreateDirectory(Output + "/" + label);
            var go = new GameObject("Temporary tree quality review camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 62; cam.nearClipPlane = .045f; cam.farClipPlane = 350; cam.allowHDR = true;
            cam.useOcclusionCulling = false; cam.clearFlags = CameraClearFlags.Skybox;
            var data = go.AddComponent<UniversalAdditionalCameraData>(); data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var views = new List<(string name, Vector3 camera, Vector3 target)> {
                ("west_trail", new Vector3(-50.5f,1.7f,-1.8f), new Vector3(-47,1.15f,3.4f)),
                ("reference_trail", new Vector3(-46.4f,1.3f,.4f), new Vector3(-54,1.25f,3.4f)),
                ("east_trail", new Vector3(43.5f,1.7f,-.5f), new Vector3(50,1.3f,3.5f)),
                ("south_woods", new Vector3(5,1.75f,-51), new Vector3(10,1,-59))
            };
            var hero = Trees().Where(r => r.enabled && r.gameObject.activeInHierarchy && r.transform.position.x < -47 && r.transform.position.x > -68 && Mathf.Abs(r.transform.position.z) < 14 && !r.GetComponent<MeshFilter>().sharedMesh.name.Contains("Spruce"))
                .OrderBy(r => (r.transform.position-new Vector3(-49,0,3)).sqrMagnitude).FirstOrDefault();
            if (hero)
            {
                var foot = hero.transform.position;
                views.Add(("bark_close",foot + new Vector3(1.8f,1.1f,2.1f),foot + Vector3.up * 1.05f));
                views.Add(("ground_contact",foot + new Vector3(1.7f,.65f,2),foot + Vector3.up * .22f));
            }
            var mode = RenderSettings.ambientMode; var ambient = RenderSettings.ambientLight; var fog = RenderSettings.fog;
            GameObject lightGo = null;
            try
            {
                foreach (bool inspection in new[] { false, true })
                {
                    if (inspection)
                    {
                        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.34f,.36f,.40f); RenderSettings.fog = false;
                        lightGo = new GameObject("Temporary tree inspection light"); var light = lightGo.AddComponent<Light>();
                        light.type = LightType.Directional; light.intensity = .9f; light.shadows = LightShadows.Soft; lightGo.transform.rotation = Quaternion.Euler(46,-34,0);
                    }
                    foreach (var view in views)
                    {
                        cam.transform.position = view.camera; cam.transform.LookAt(view.target);
                        Render(cam, Output + "/" + label + "/" + view.name + (inspection ? "_inspection" : "_night") + ".png");
                    }
                }
            }
            finally
            {
                RenderSettings.ambientMode = mode; RenderSettings.ambientLight = ambient; RenderSettings.fog = fog;
                if (lightGo) Object.DestroyImmediate(lightGo); Object.DestroyImmediate(go);
            }
        }

        static void Render(Camera cam, string path)
        {
            var hdr = new RenderTexture(1600,900,24,RenderTextureFormat.DefaultHDR);
            var ldr = RenderTexture.GetTemporary(1600,900,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active; var picture = new Texture2D(1600,900,TextureFormat.RGB24,false);
            cam.targetTexture = hdr;
            try
            {
                for (int i=0; i<3; i++) RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = hdr });
                Graphics.Blit(hdr,ldr); RenderTexture.active = ldr;
                picture.ReadPixels(new Rect(0,0,1600,900),0,0); picture.Apply(); File.WriteAllBytes(path,picture.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous; cam.targetTexture = null; RenderTexture.ReleaseTemporary(ldr);
                hdr.Release(); Object.DestroyImmediate(hdr); Object.DestroyImmediate(picture);
            }
        }
    }
}
#endif
