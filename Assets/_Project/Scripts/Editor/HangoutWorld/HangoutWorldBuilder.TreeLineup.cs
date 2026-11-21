#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor.HangoutWorld
{
    // A quick look at the open world's tree kinds without building the world (hw-chain method:...TreeLineup): every kind in
    // a row on a plain field in daylight, placed by WorldScatter exactly as the world places them, close (the model) and far
    // (the stand-in). Writes Recordings/HangoutWorld_2026-11-16/<HW_SHOT_LABEL or trees>/ and trees.txt. Leaves the open
    // world scene and its meshes alone; it only refreshes the tree materials under Generated/Materials.
    public static partial class HangoutWorldBuilder
    {
        public static void TreeLineup()
        {
            ResetState();
            EnsureFolder(Mats); EnsureFolder(DataDir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            bool asyncShaders = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false;
            string label = Environment.GetEnvironmentVariable("HW_SHOT_LABEL") ?? "trees";
            string dir = Output + "/" + label; Directory.CreateDirectory(dir);

            var kinds = TreeKinds();
            var report = new List<string>(treeReport); report.AddRange(log);
            File.WriteAllLines(Output + "/trees.txt", report);

            // One of each kind, 40 m apart along x, facing a little off the camera.
            const float spacing = 40f;
            var list = new List<(int kind, Vector3 at, float yaw, float scale)>();
            for (int k = 0; k < kinds.Length; k++) list.Add((k, new Vector3(20f + k * spacing, 0f, 20f), 25f, kindBaseScale[k]));
            string path = DataDir + "/HW_TreeLineup.bytes";
            File.WriteAllBytes(path, WorldScatter.Write(list));
            AssetDatabase.ImportAsset(path);
            var holder = new GameObject("Tree lineup");
            var scatter = holder.AddComponent<WorldScatter>();
            scatter.kinds = kinds; scatter.placements = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            scatter.Prepare();

            // A daylight field.
            var field = GameObject.CreatePrimitive(PrimitiveType.Plane);
            field.transform.position = new Vector3(260f, 0f, 20f); field.transform.localScale = new Vector3(80f, 1f, 80f);
            var fieldMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            fieldMat.SetColor("_BaseColor", new Color(.32f, .36f, .26f)); fieldMat.SetFloat("_Smoothness", .1f);
            field.GetComponent<Renderer>().sharedMaterial = fieldMat;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.6f; sun.shadows = LightShadows.Soft; sun.color = new Color(1f, .96f, .9f);
            sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.55f, .62f, .72f); RenderSettings.ambientEquatorColor = new Color(.45f, .47f, .45f); RenderSettings.ambientGroundColor = new Color(.25f, .24f, .2f);
            RenderSettings.fog = false;
            var go = new GameObject("Lineup camera"); var cam = go.AddComponent<Camera>();
            cam.nearClipPlane = .2f; cam.farClipPlane = 1500f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.62f, .72f, .84f);
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); data.renderPostProcessing = false;

            for (int k = 0; k < kinds.Length; k++)
            {
                var at = list[k].at;
                float h = TreeHeight(kinds[k], kindBaseScale[k]);
                // Close: the model.
                cam.fieldOfView = 50f;
                LineupShot(cam, scatter, $"{dir}/{k:00}_{kinds[k].name}_near.jpg", at + new Vector3(0f, h * .45f, -h * 1.45f), at + Vector3.up * h * .45f);
                // Far: past the near distance, the stand-in, through a long lens.
                cam.fieldOfView = 2f * Mathf.Atan(h * .75f / 240f) * Mathf.Rad2Deg;
                LineupShot(cam, scatter, $"{dir}/{k:00}_{kinds[k].name}_far.jpg", at + new Vector3(0f, h * .45f, -240f), at + Vector3.up * h * .45f);
            }
            ShaderUtil.allowAsyncCompilation = asyncShaders;
            AssetDatabase.SaveAssets();
            AssetDatabase.DeleteAsset(path);
            Debug.Log($"[OpenWorld] tree lineup: {kinds.Length} kinds in {dir}");
        }

        static float TreeHeight(WorldScatter.Kind kind, float scale) => kind.trunkHeight / .6f * scale;

        static void LineupShot(Camera cam, WorldScatter scatter, string file, Vector3 pos, Vector3 look)
        {
            const int w = 800, h = 600;
            cam.transform.position = pos; cam.transform.LookAt(look);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.DefaultHDR); cam.targetTexture = rt;
            // The trees as plain renderers for this shot only (WorldScatter.BuildPreview).
            var trees = scatter.BuildPreview(pos, cam);
            for (int i = 0; i < 3; i++) RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
            UnityEngine.Object.DestroyImmediate(trees);
            var ldr = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(rt, ldr);
            var old = RenderTexture.active; RenderTexture.active = ldr;
            var img = new Texture2D(w, h, TextureFormat.RGB24, false); img.ReadPixels(new Rect(0, 0, w, h), 0, 0); img.Apply();
            File.WriteAllBytes(file, img.EncodeToJPG(85));
            RenderTexture.active = old; cam.targetTexture = null; RenderTexture.ReleaseTemporary(ldr); rt.Release();
            UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(img);
        }
    }
}
#endif
