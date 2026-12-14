using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SlopCreator.CharacterCreator;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Clipping QA: skin showing through clothes. Every case (a recipe, an outfit, body sliders) is posed through Humanoid clips and the
    /// garment fixtures (sit, crouch), and rendered from several sides with the global <c>_SlopDebugId</c> on: the skin shader draws flat
    /// green, the cloth shader flat red (after their own discards, so hidden skin zones stay hidden), everything else as usual, no post.
    /// <c>tools/cloth_clip_scan.py</c> then finds green islands boxed in by red: skin poking through cloth, or cloth opening up.
    ///   Unity.exe -batchmode -projectPath UnityProject -executeMethod SlopCreator.Characters.Editor.ClothClipScan.Batch -clipSpec spec.json -clipOut dir
    /// spec.json: {"frames":10,"views":[0,90,180,270],"cases":[{"name":"..","recipe":"path.json","outfit":["id","id:fit"],
    ///             "shapes":["BodyHeavy=1"],"clips":["walk_f","run_f"],"fixtures":["sit","crouch"]}]}
    /// </summary>
    public static class ClothClipScan
    {
        /// <summary>cover: also pass E, the same view with SkinCover's hidden skin drawn again (_SlopCoverOff = 1): tools/cloth_cover_scan.py
        /// measures skin through cloth with and without it and finds holes it opens. coverOff: the whole scan without SkinCover.
        /// height0 / pitch: the camera's height (m) and downward tilt (degrees); the default looks level from 1.05 m.</summary>
        [Serializable] class Spec { public int frames = 10; public int width = 360; public int height = 600; public float[] views = { 0, 90, 180, 270 }; public bool beauty; public bool layers; public bool cover; public bool coverOff; public float coverBase = -1f; public float coverGap = -1f; public int coverSight = -1; public float coverSightMargin = -1f; public float coverSightElevation = -1f; public float coverShrink = -1f; public float coverShrinkFrom = -1f; public float coverShrinkTo = -1f; public float coverShrinkSeen = -1f; public bool logPose; public bool coverDump; public int keepOut = -1; public float keepOutGap = -1f; public float keepOutLateral = -1f; public float keepOutDepth = -1f; public bool keepOutProbe; public bool memLog; public float camHeight = 1.05f; public float lookHeight = 0.95f; public float camDistance = 4.2f; public float fov = 29f; public List<Case> cases = new List<Case>(); }
        [Serializable] class Case { public string name; public string recipe; public string[] outfit; public string[] shapes; public string[] clips; public string[] fixtures; public string[] mute; public int keepOut = -1; }

        const string HairLibraryPath = CharacterImportPostprocessor.Root + "HairLibrary.asset";

        public static void Batch()
        {
            int code = 0;
            try { Run(); }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);   // without it the batch never quits
        }

        static void Run()
        {
            string specFile = Arg("-clipSpec") ?? throw new ArgumentException("-clipSpec <json> missing");
            string outDir = Arg("-clipOut") ?? throw new ArgumentException("-clipOut <dir> missing");
            var spec = JsonUtility.FromJson<Spec>(File.ReadAllText(specFile).TrimStart('﻿'));
            Directory.CreateDirectory(outDir);
            ShaderUtil.allowAsyncCompilation = false;
            MotionImportPostprocessor.ReimportAll();
            // SkinCover's margins and sight test for this scan (sweeps); its per-vertex dump next to the renders
            if (spec.coverBase >= 0f) SkinCover.MarginBase = spec.coverBase;
            if (spec.coverGap >= 0f) SkinCover.MarginGap = spec.coverGap;
            if (spec.coverSight >= 0) SkinCover.Sight = spec.coverSight != 0;
            if (spec.coverSightMargin >= 0f) SkinCover.SightMargin = spec.coverSightMargin;
            if (spec.coverSightElevation >= 0f) SkinCover.SightElevation = spec.coverSightElevation;
            if (spec.coverShrink >= 0f) SkinCover.ShrinkMax = spec.coverShrink;
            if (spec.coverShrinkFrom >= 0f) SkinCover.ShrinkFrom = spec.coverShrinkFrom;
            if (spec.coverShrinkTo >= 0f) SkinCover.ShrinkTo = spec.coverShrinkTo;
            if (spec.coverShrinkSeen >= 0f) SkinCover.ShrinkSeen = spec.coverShrinkSeen;
            SkinCover.DumpDir = spec.coverDump ? Path.Combine(outDir, "cover_dump") : null;
            // runtime keep-out (2026-12-04 prototype, ClothKeepOut): per case (keepOut 1 / 0) or for the whole spec
            if (spec.keepOutGap >= 0f) ClothKeepOut.Gap = spec.keepOutGap;
            if (spec.keepOutLateral >= 0f) ClothKeepOut.Lateral = spec.keepOutLateral;
            if (spec.keepOutDepth >= 0f) ClothKeepOut.Depth = spec.keepOutDepth;
            Debug.Log($"[ClipScan] keep-out gap {ClothKeepOut.Gap * 1000f:0.#} mm, sideways {ClothKeepOut.Lateral * 100f:0.#} cm, depth {ClothKeepOut.Depth * 100f:0.#} cm");
            Debug.Log($"[ClipScan] SkinCover margin {SkinCover.MarginBase * 100f:0.#} cm + {SkinCover.MarginGap:0.##} x gap, sight " +
                      (SkinCover.Sight ? $"on (past {SkinCover.SightMargin * 100f:0.#} cm, down to {SkinCover.SightElevation:0.#} deg)" : "off") +
                      $", drawn skin moved in up to {SkinCover.ShrinkMax * 1000f:0.#} mm ({SkinCover.ShrinkFrom * 100f:0.#}-{SkinCover.ShrinkTo * 100f:0.#} cm in, " +
                      $"none where seen at {SkinCover.ShrinkSeen:0.#} deg or more)");

            if (!File.Exists(CharacterCreatorSceneBuilder.ScenePath)) CharacterCreatorSceneBuilder.Build();
            var scene = EditorSceneManager.OpenScene(CharacterCreatorSceneBuilder.ScenePath, OpenSceneMode.Single);
            var creator = UnityEngine.Object.FindAnyObjectByType<CharacterCreatorController>();
            var studio = UnityEngine.Object.FindAnyObjectByType<StudioCameraController>();
            var lib = AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath);
            var cam = studio.Camera;
            studio.enabled = false;
            var camData = cam.GetUniversalAdditionalCameraData();
            bool post = camData.renderPostProcessing;
            var clear = cam.clearFlags;
            var bg = cam.backgroundColor;
            var stage = GameObject.Find("Stage");
            if (stage != null) stage.SetActive(false);
            var log = new List<string>();
            void Mem(string label)
            {
                if (!spec.memLog) return;
                string line = MemoryLine(label);
                log.Add(line);
                Debug.Log("[ClipScan] " + line.Trim());
            }

            try
            {
                Mem("start");
                foreach (var c in spec.cases)
                {
                    GarmentPose.Muted = c.mute;   // QA: correctives held at 0 in this case
                    bool keepOut = (c.keepOut >= 0 ? c.keepOut : spec.keepOut) == 1;
                    ClothKeepOut.Enabled = keepOut;   // read by CharacterOutfit.Apply (ClothKeepOut.Sync)
                    var recipe = CharacterRecipe.FromJson(File.ReadAllText(c.recipe).TrimStart('﻿'));
                    if (c.outfit != null && c.outfit.Length > 0)
                        recipe.outfit = c.outfit.Select(o =>
                        {
                            var p = o.Split(':');
                            return new OutfitSetting { id = p[0], colorway = "", fit = p.Length > 1 ? p[1] : "" };
                        }).ToList();
                    if (c.shapes != null && c.shapes.Length > 0)
                    {
                        recipe.shapes = recipe.shapes.Where(s => !s.name.StartsWith("Body")).ToList();
                        foreach (var s in c.shapes)
                        {
                            var kv = s.Split('=');
                            recipe.shapes.Add(new ShapeValue { name = kv[0], value = float.Parse(kv[1], System.Globalization.CultureInfo.InvariantCulture) });
                        }
                        recipe.build = "";
                    }
                    var prefab = recipe.bodyType == "Female" ? creator.femalePrefab : creator.malePrefab;
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                    go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    CharacterRecipeApplier.Apply(go, recipe, lib);
                    Mem("built " + c.name);
                    var animator = go.GetComponent<Animator>();
                    animator.applyRootMotion = false;
                    animator.runtimeAnimatorController = null;
                    var bones = go.GetComponentsInChildren<Transform>(true);
                    var rest = bones.Select(b => (b.localPosition, b.localRotation)).ToArray();
                    void Restore() { for (int i = 0; i < bones.Length; i++) { bones[i].localPosition = rest[i].localPosition; bones[i].localRotation = rest[i].localRotation; } }
                    string dir = Path.Combine(outDir, c.name);
                    Directory.CreateDirectory(dir);
                    log.Add($"{c.name}: {recipe.bodyType}, {string.Join(", ", recipe.outfit.Select(o => o.id + (string.IsNullOrEmpty(o.fit) ? "" : ":" + o.fit)))}" +
                            $" | {string.Join(" ", c.shapes ?? new string[0])} | skin hidden under clothes {(go.TryGetComponent<CharacterOutfit>(out var coverOutfit) ? coverOutfit.CoverShare : 0f):P1}" +
                            $" | keep-out {(keepOut ? (go.TryGetComponent<ClothKeepOut>(out var ko) ? ko.GarmentCount + " garments" : "none bound") : "off")}");

                    var skins = go.GetComponentsInChildren<Renderer>(true)
                        .Where(r => r.enabled && r.sharedMaterials.Any(m => m != null && m.shader != null && m.shader.name == "SlopCreator/Skin")).ToList();

                    // layers (2026-11-30, the user: on heavy bodies "the shorts or pants phasing through the bottom" of the shirts): pass D
                    // hides the bottoms, so tools/cloth_layer_scan.py finds where the bottom is drawn in front of the top that covers it
                    // (pass D draws ONLY the tops: hiding just the bottoms showed the socks under a trouser hem and the garments' insides)
                    string topSlot = CharacterOutfit.PartSlot(ClothingSlot.Top) + ":", outerSlot = CharacterOutfit.PartSlot(ClothingSlot.Outerwear) + ":";
                    var bottoms = go.GetComponentsInChildren<Renderer>(true)
                        .Where(r => r.enabled && !r.name.StartsWith(topSlot) && !r.name.StartsWith(outerSlot)).ToList();

                    void Shoot(string tag)
                    {
                        if (go.TryGetComponent<GarmentPose>(out var gp)) gp.SamplePose();
                        HatHairClip.UpdatePose(go);
                        if (spec.logPose && gp != null)
                            log.Add($"  pose {tag}: arm L pitch {gp.ArmAngles.x:0} drop {gp.ArmAngles.y:0}, R pitch {gp.ArmAngles.z:0} drop {gp.ArmAngles.w:0}");
                        foreach (var view in spec.views)
                        {
                            var rot = Quaternion.Euler(0f, view, 0f);
                            var from = rot * new Vector3(0f, spec.camHeight, spec.camDistance);
                            cam.ResetProjectionMatrix();
                            cam.fieldOfView = spec.fov;
                            cam.nearClipPlane = 0.05f;
                            cam.aspect = spec.width / (float)spec.height;
                            cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(new Vector3(0f, spec.lookHeight, 0f) - from, Vector3.up));
                            // pass A: everything; pass B: the skin hidden, so the cloth behind any visible skin shows (depth-coded, no MSAA)
                            string stem = Path.Combine(dir, $"{tag}_v{(int)view:000}");
                            Grab(cam, spec.width, spec.height, stem + "_a.png");
                            foreach (var r in skins) r.enabled = false;
                            Grab(cam, spec.width, spec.height, stem + "_b.png");
                            foreach (var r in skins) r.enabled = true;
                            if (spec.cover && !spec.coverOff)
                            {
                                Shader.SetGlobalFloat("_SlopCoverOff", 1f);
                                Grab(cam, spec.width, spec.height, stem + "_e.png");
                                Shader.SetGlobalFloat("_SlopCoverOff", 0f);
                            }
                            if (spec.layers && bottoms.Count > 0)
                            {
                                foreach (var r in bottoms) r.enabled = false;
                                Grab(cam, spec.width, spec.height, stem + "_d.png");
                                foreach (var r in bottoms) r.enabled = true;
                            }
                            if (spec.beauty)
                            {
                                // the same shot as the game draws it, for looking at what the scan flags
                                Shader.SetGlobalFloat("_SlopDebugId", 0f);
                                camData.renderPostProcessing = post;
                                cam.backgroundColor = new Color(.32f, .33f, .35f);
                                CharacterPipeline.Snap(cam, spec.width, spec.height, stem + "_c.png");
                                Shader.SetGlobalFloat("_SlopDebugId", 2f);
                                camData.renderPostProcessing = false;
                                cam.backgroundColor = Color.black;
                            }
                        }
                        if (keepOut && spec.keepOutProbe) log.Add($"  {tag}: " + ClothKeepOut.Probe(go, false).Replace("\n", " | "));
                    }

                    Shader.SetGlobalFloat("_SlopDebugId", 2f);
                    Shader.SetGlobalFloat("_SlopCoverOff", spec.coverOff ? 1f : 0f);
                    camData.renderPostProcessing = false;
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = Color.black;
                    CharacterPipeline.Snap(cam, 32, 32, Path.Combine(dir, "_warmup.png"));
                    if (keepOut)
                    {
                        CharacterPipeline.Snap(cam, 32, 32, Path.Combine(dir, "_warmup2.png"));   // the body's buffer exists from the first render on
                        log.Add("  " + ClothKeepOut.Probe(go, true).Replace("\n", "\n  "));
                    }

                    var graph = PlayableGraph.Create("ClothClipScan");
                    graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                    var output = AnimationPlayableOutput.Create(graph, "anim", animator);
                    foreach (var key in c.clips ?? new string[0])
                    {
                        var clip = MotionImportPostprocessor.Clip(key);
                        if (clip == null || !clip.isHumanMotion) { log.Add($"  {key}: no Humanoid clip"); continue; }
                        var player = AnimationClipPlayable.Create(graph, clip);
                        player.SetApplyFootIK(false);
                        output.SetSourcePlayable(player);
                        for (int i = 0; i < spec.frames; i++)
                        {
                            player.SetTime(i / (float)spec.frames * clip.length);
                            graph.Evaluate(0f);
                            Shoot($"{key}_{i:00}");
                        }
                        player.Destroy();
                    }
                    graph.Destroy();
                    foreach (var f in c.fixtures ?? new string[0])
                    {
                        var frames = f == "sit" ? GarmentFitSheets.Sit : f == "crouch" ? GarmentFitSheets.Crouch
                                   : f == "walkfix" ? GarmentFitSheets.Walk : GarmentFitSheets.Run;
                        for (int i = 0; i < frames.Length; i++)
                        {
                            Restore();
                            GarmentFitSheets.Pose(animator, frames[i]);
                            Shoot($"{f}_{i:00}");
                        }
                    }
                    Restore();
                    Mem("shot " + c.name);
                    UnityEngine.Object.DestroyImmediate(go);
                    Mem("gone " + c.name);
                }
            }
            finally
            {
                GarmentPose.Muted = null;
                ClothKeepOut.Enabled = false;
                Shader.SetGlobalFloat("_SlopDebugId", 0f);
                Shader.SetGlobalFloat("_SlopCoverOff", 0f);
                camData.renderPostProcessing = post;
                cam.clearFlags = clear;
                cam.backgroundColor = bg;
                if (stage != null) stage.SetActive(true);
                File.WriteAllLines(Path.Combine(outDir, "cases.txt"), log);
            }
            Debug.Log("[ClipScan] wrote " + outDir);
        }

        // spec "memLog" (2026-12-04: ko2's 8 cases took the machine's commit from 20 to 36 GB of 37): the process's private bytes, Unity's
        // own counters, and the runtime meshes / textures alive (not assets on disk), with the largest that appeared since the last line.
        // Measured after a character is destroyed, those are leaked or held by a static cache.
        static readonly HashSet<UnityEngine.Object> MemSeen = new HashSet<UnityEngine.Object>();
        static string MemoryLine(string label)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            long priv = System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64;
            var fresh = new List<(long size, string name)>();
            long total = 0;
            int count = 0, meshes = 0;
            void Count(UnityEngine.Object o)
            {
                if (o == null || EditorUtility.IsPersistent(o)) return;
                long s = UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(o);
                total += s;
                count++;
                if (o is Mesh) meshes++;
                if (MemSeen.Add(o)) fresh.Add((s, o.GetType().Name + " '" + o.name + "'"));
            }
            foreach (var m in Resources.FindObjectsOfTypeAll<Mesh>()) Count(m);
            foreach (var t in Resources.FindObjectsOfTypeAll<Texture>()) Count(t);
            MemSeen.RemoveWhere(o => o == null);
            return $"  mem {label}: private {priv / 1e9:0.00} GB, unity {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1e9:0.00} / reserved " +
                   $"{UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / 1e9:0.00} GB, mono {UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong() / 1e9:0.00} GB, " +
                   $"gfx {UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() / 1e9:0.00} GB; runtime meshes {meshes} + textures {count - meshes} = " +
                   $"{total / 1e9:0.00} GB; new: " + string.Join(", ", fresh.OrderByDescending(f => f.size).Take(8).Select(f => $"{f.name} {f.size / 1e6:0} MB"));
        }

        /// <summary>A linear, single-sample render: the depth code in the pixels must not be blended or gamma-encoded.</summary>
        static void Grab(Camera cam, int w, int h, string file)
        {
            foreach (var smr in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Exclude))
                smr.forceMatrixRecalculationPerRender = true;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { antiAliasing = 1 };
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false, true);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            File.WriteAllBytes(file, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
