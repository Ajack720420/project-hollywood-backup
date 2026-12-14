using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SlopCreator.CharacterCreator;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Chains over tops, measured (NecklaceCheck): for each chain + top, both bodies, how many stretches of the chain lie under the cloth
    /// (front / sides / back) and how high the chain floats above what is under it, plus NecklaceFit's lifts. Writes
    /// work/reports/necklace_fit.txt. Batch: Unity.exe -batchmode -projectPath UnityProject
    /// -executeMethod SlopCreator.Characters.Editor.NecklaceFitReport.Batch -logFile work/logs/necklace_fit.log
    /// </summary>
    public static class NecklaceFitReport
    {
        const string Cuban = "chain_cuban_diamond_pendant", Kit = "jewelry_chain_hoops_grillz";

        static readonly (string body, string chain, string top)[] Cases =
        {
            ("Male", Cuban, ""),
            ("Male", Cuban, "tee_heavyweight_crew"),
            ("Male", Cuban, "hoodie_heavyweight_oversized"),
            ("Male", Kit, "jersey_detroit_vs_nobody"),
            ("Male", Cuban, "jersey_detroit_vs_nobody"),
            ("Male", Cuban, "tee_greedy_block_party"),
            ("Male", Kit, "tee_heavyweight_crew"),
            ("Male", Cuban, "tee_subprime_bogo"),
            ("Male", Cuban, "tee_sike_dri"),
            ("Male", Cuban, "hoodie_subprime_box"),
            ("Male", Cuban, "hoodie_heavyweight_oversized+hoodie_chimp_camo_zip"),
            ("Male", Cuban, "tee_chimp_head+hoodie_chimp_camo_zip"),
            ("Male", Cuban, "hoodie_chimp_camo_zip"),
            ("Male", Cuban, "jersey_adios_soccer"),
            ("Female", Cuban, ""),
            ("Female", Cuban, "tank_crop_ribbed"),
            ("Female", Cuban, "tee_greedy_block_party"),
            ("Female", Cuban, "tee_heavyweight_crew"),
            ("Female", Cuban, "hoodie_heavyweight_oversized"),
            ("Female", Cuban, "tee_subprime_bogo"),
        };

        public static void Batch()
        {
            int code = 0;
            try
            {
                Run();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        [MenuItem("Slop Creator/Necklace Fit Report")]
        public static void Run()
        {
            // -necklaceSheet: also render every case (front + three quarter) to work/previews/necklace_fit.png
            bool render = Environment.GetCommandLineArgs().Contains("-necklaceSheet");
            if (render)
            {
                using (new CharacterPipeline.PortraitShadows(12f)) Report(true);
            }
            else Report(false);
        }

        static void Report(bool render)
        {
            ShaderUtil.allowAsyncCompilation = false;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var lib = AssetDatabase.LoadAssetAtPath<HairLibrary>(CharacterImportPostprocessor.Root + "HairLibrary.asset");
            PreviewSheet sheet = null;
            if (render)
            {
                var rig = CharacterPipeline.SetupStudio(scene);
                var cam = CharacterPipeline.MakeCamera();
                CharacterPipeline.ApplyLightingPreset(rig, cam, "studio");
                cam.transform.position = new Vector3(0, 1.0f, 6f);
                cam.transform.LookAt(new Vector3(0, 0.95f, 0));
                var dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../work/previews"));
                CharacterPipeline.Snap(cam, 64, 64, Path.Combine(dir, "_warmup.png"));
                sheet = new PreviewSheet(cam, Path.Combine(dir, "necklace_fit.png"), 6, Cases.Length * 2, 400, 400);
            }
            var sb = new StringBuilder();
            sb.AppendLine($"Necklace fit report {DateTime.Now:yyyy-MM-dd HH:mm}");
            sb.AppendLine("buried = stretches of the chain (of 48) with cloth lying over them; gap = largest float above the surface under a stretch");
            int frontBuried = 0, sideBuried = 0, pendantsBuried = 0;
            float worstFrontGap = 0f, worstSideGap = 0f;
            foreach (var (body, chain, top) in Cases)
            {
                var r = CharacterCreatorController.DefaultRecipe(body);
                r.hair.style = "buzz_fade";
                CreatorCatalog.ApplyPaintedDefaults(r.hair, "buzz_fade");
                r.outfit = new List<OutfitSetting> { new OutfitSetting { id = chain, colorway = "" } };
                if (top != "")
                    foreach (var piece in top.Split('+'))
                        if (!string.IsNullOrEmpty(piece)) r.outfit.Add(new OutfitSetting { id = piece, colorway = "" });
                var go = PreviewSheet.Spawn(scene, r, lib, 0f);
                try
                {
                    var parts = go.GetComponent<CharacterParts>();
                    bool topWorn = top == "" || parts.Get(CharacterOutfit.PartSlot(ClothingSlot.Top)).Any(x => x != null) ||
                                   parts.Get(CharacterOutfit.PartSlot(ClothingSlot.Outerwear)).Any(x => x != null);
                    string label = $"{body,-6} {chain,-28} over {(top == "" ? "bare skin" : top),-30}";
                    if (!topWorn)
                    {
                        sb.AppendLine(label + " SKIPPED (top has no model for this body)");
                        sheet?.Skip();
                        sheet?.Skip();
                        continue;
                    }
                    if (sheet != null)
                    {
                        var chest = PreviewSheet.Bone(go, HumanBodyBones.UpperChest) + new Vector3(0f, -0.01f, 0.07f);
                        sheet.Add(chest, new Vector3(0.10f, 0.03f, 0.85f), 30f);
                        sheet.Add(chest + new Vector3(0f, 0.04f, 0f), new Vector3(0.62f, 0.10f, 0.55f), 30f);
                    }
                    var fit = go.GetComponent<NecklaceFit>();
                    string lifts = fit == null ? "no NecklaceFit" : "lift mm " + string.Join(" ", fit.Lift.Select(l => (l * 1000f).ToString("F0")));
                    foreach (var res in NecklaceCheck.Measure(go))
                    {
                        sb.AppendLine(label + " " + res);
                        sb.AppendLine("       " + lifts);
                        if (top == "") continue;
                        frontBuried += res.frontBuried;
                        sideBuried += res.sidesBuried;
                        if (res.PendantBuriedShare > 0.5f) pendantsBuried++;
                        worstFrontGap = Mathf.Max(worstFrontGap, res.frontGap);
                        worstSideGap = Mathf.Max(worstSideGap, res.sideGap);
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(go);
                }
            }
            sb.AppendLine($"TOTAL over tops: buried front stretches {frontBuried}, side stretches {sideBuried}, pendants buried {pendantsBuried}, " +
                          $"worst gap front {worstFrontGap * 1000f:F1} mm, sides {worstSideGap * 1000f:F1} mm");
            sheet?.Save();
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../work/reports/necklace_fit.txt"));
            File.WriteAllText(path, sb.ToString());
            Debug.Log("[SlopCreator] necklace fit report:\n" + sb);
        }
    }
}
