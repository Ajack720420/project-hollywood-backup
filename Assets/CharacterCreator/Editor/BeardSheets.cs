using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SlopCreator.CharacterCreator;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Facial hair look-dev (2026-12-07, work/beards/STATUS.md): every beard style on several men, one row per style, columns front /
    /// three-quarter / profile / close-up. One PNG per man (beards_&lt;man&gt;.png) in -beardOut.
    /// <code>Unity.exe -batchmode -projectPath UnityProject -executeMethod SlopCreator.Characters.Editor.BeardSheets.Batch
    ///   -beardOut work/beards/after [-beardStyles full,goatee] [-beardMen classic,broad,angular] [-beardCell 320]</code>
    /// </summary>
    public static class BeardSheets
    {
        /// <summary>The men: face type, skin tone, beard (and hair) color.</summary>
        static readonly (string id, string face, float tone, string color)[] Men =
        {
            ("classic", "classic", 0.72f, "#141110"),
            ("broad", "broad", 0.92f, "#0D0B0A"),
            ("angular", "angular", 0.40f, "#2E2018"),
            ("baby_face", "baby_face", 0.58f, "#141110"),
        };

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
                if (a[i] == name) return a[i + 1];
            return null;
        }

        public static void Batch()
        {
            int code = 0;
            try
            {
                var outDir = Path.GetFullPath(Arg("-beardOut") ?? "work/beards/sheet");
                Directory.CreateDirectory(outDir);
                var styles = (Arg("-beardStyles") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                if (styles.Count == 0) styles = BeardStyles.All.Where(s => s.id != BeardStyles.None).Select(s => s.id).ToList();
                var menArg = (Arg("-beardMen") ?? "classic,broad,angular").Split(',');
                int cell = int.TryParse(Arg("-beardCell"), out var c) ? c : 320;
                // -beardBuild 1: the hair library and materials built again first (new beard_*.fbx copied into Characters/Male/Hair)
                if (Arg("-beardBuild") == "1") CharacterPipeline.BuildHair(new List<string> { "Male" });
                Render(outDir, styles, Men.Where(m => menArg.Contains(m.id)).ToList(), cell);
            }
            catch (Exception e)
            {
                Debug.LogError("[SlopCreator] beard sheets failed: " + e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        static void Render(string outDir, List<string> styles, List<(string id, string face, float tone, string color)> men, int cell)
        {
            ShaderUtil.allowAsyncCompilation = false;
            using var shadows = new CharacterPipeline.PortraitShadows(12f);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var lib = AssetDatabase.LoadAssetAtPath<HairLibrary>(CharacterPipeline.HairLibraryPath); // after NewScene
            var rig = CharacterPipeline.SetupStudio(scene);
            var cam = CharacterPipeline.MakeCamera();
            CharacterPipeline.ApplyLightingPreset(rig, cam, "studio");
            cam.transform.position = new Vector3(0, 1.0f, 6f);
            cam.transform.LookAt(new Vector3(0, 0.95f, 0));
            var warm = Path.Combine(outDir, "_warmup.png");
            CharacterPipeline.Snap(cam, 64, 64, warm);
            File.Delete(warm);

            // lower face (between the nose and the chin, a little in front of the head bone); the character faces +Z
            var views = new (Vector3 aim, Vector3 from, float fov)[]
            {
                (new Vector3(0f, 0.02f, 0.04f), new Vector3(0f, 0.02f, 0.62f), 17f),          // front
                (new Vector3(0f, 0.02f, 0.04f), new Vector3(-0.40f, 0.03f, 0.47f), 17f),      // three-quarter
                (new Vector3(0f, 0.02f, 0.04f), new Vector3(-0.62f, 0.02f, 0.03f), 17f),      // profile
                (new Vector3(-0.025f, -0.005f, 0.06f), new Vector3(-0.22f, 0.02f, 0.27f), 9f), // close-up of the cheek, mouth corner, jaw
            };
            foreach (var man in men)
            {
                var sheet = new PreviewSheet(cam, Path.Combine(outDir, $"beards_{man.id}.png"), views.Length, views.Length * styles.Count, cell, cell);
                foreach (var style in styles)
                {
                    var r = CharacterCreatorController.DefaultRecipe("Male");
                    var type = CreatorCatalog.MaleFaceTypes.FirstOrDefault(t => t.id == man.face) ?? CreatorCatalog.MaleFaceTypes[0];
                    var keep = r.shapes.Where(s => !s.name.StartsWith("Face")).ToList();
                    r.shapes = keep;
                    foreach (var kv in CreatorCatalog.FaceTypeValues(type, "Male"))
                        if (kv.Value > 0f) r.shapes.Add(new ShapeValue { name = kv.Key, value = kv.Value });
                    r.skinTone = man.tone;
                    r.hair.color = man.color;
                    BeardStyles.ApplyTo(r.beard, style);
                    r.beard.color = man.color;
                    r.beard.shadow = 0.35f;
                    var go = PreviewSheet.Spawn(scene, r, lib, 90f);
                    var head = PreviewSheet.Bone(go, HumanBodyBones.Head);
                    foreach (var v in views) sheet.Add(head + v.aim, v.from, v.fov);
                    Object.DestroyImmediate(go);
                }
                sheet.Save();
            }
            Debug.Log($"[SlopCreator] beard sheets: {styles.Count} styles x {men.Count} men -> {outDir} ({string.Join(", ", styles)})");
        }
    }
}
