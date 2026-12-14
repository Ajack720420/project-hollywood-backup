using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SlopCreator.Characters;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#if SLOP_TIMELINE
using UnityEngine.Timeline;
#endif

namespace SlopCreator.LipSync.Editor
{
    /// <summary>
    /// Checks a real lip sync line inside Unity on the real character and renders face shots.
    /// <code>Unity.exe -batchmode -projectPath UnityProject -executeMethod SlopCreator.LipSync.Editor.LipSyncSelfTest.Batch
    ///     [-lipsyncJson Assets/CharacterCreator/LipSync/Dre/x/x.lipsync.json] -logFile work/logs/unity_lipsync.log</code>
    /// Writes work/reports/unity_lipsync.txt (ends in RESULT: PASS/FAIL) and work/previews/unity_lipsync.png:
    /// top row = rest, widest vowel, M/B/P seal, F/V tuck, blink, brow pop; below = frames across the line.
    /// A line outside Assets/ (e.g. work/...) is checked in memory: nothing is imported into the project.
    /// Video of the whole line: -lipsyncVideoMp4 out.mp4 (H.264 + the line's wav, straight from ffmpeg) or
    /// -lipsyncVideo dir (PNG frames); -lipsyncFrontal (camera square in front of the face, for face capture tests),
    /// -lipsyncVideoFps 30, -lipsyncVideoSize 720, -lipsyncVideoFov (degrees). -lipsyncReport / -lipsyncPreview move the outputs.
    /// </summary>
    public static class LipSyncSelfTest
    {
        const string CharactersRoot = "Assets/CharacterCreator/Characters/";
        const string StudioHdri = "Assets/CharacterCreator/Environment/HDRIs/studio_small_08_2k.exr";

        static string RepoRoot => Directory.GetParent(Directory.GetParent(Application.dataPath)!.FullName)!.FullName;

        [MenuItem("Slop Creator/Lip Sync/Self-Test Newest Line (report + face shots)", priority = 220)]
        static void Menu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            bool ok = Run(null, out var reportPath, out var previewPath);
            EditorUtility.DisplayDialog("Lip Sync self-test", (ok ? "PASS" : "FAIL") + $"\n\n{reportPath}\n{previewPath}", "OK");
        }

        /// <summary>Batch entry point. Exit code 0 = pass, 2 = a check failed, 1 = crashed.
        /// -lipsyncVideo &lt;dir&gt; also renders the whole line as frame_0000.png... (mux with the wav);
        /// -lipsyncVideoMp4 &lt;file&gt; writes it as an mp4 with the voice instead.</summary>
        public static void Batch()
        {
            int code;
            try
            {
                var video = new VideoOptions
                {
                    frameDir = Arg("-lipsyncVideo"),
                    mp4 = Arg("-lipsyncVideoMp4"),
                    frontal = HasArg("-lipsyncFrontal"),
                    fps = FloatArg("-lipsyncVideoFps", 30f),
                    size = IntArg("-lipsyncVideoSize", 720),
                    fov = FloatArg("-lipsyncVideoFov", 0f),
                };
                code = Run(Arg("-lipsyncJson"), out _, out _, video, Arg("-lipsyncReport"), Arg("-lipsyncPreview")) ? 0 : 2;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        [Serializable]
        class PoseFile
        {
            public string character = "Dre";
            public string frame = "mouth";   // mouth | face
            public List<PoseEntry> poses = new List<PoseEntry>();
        }

        [Serializable]
        class PoseEntry
        {
            public string name;
            public List<LipSyncNamedValue> shapes = new List<LipSyncNamedValue>();
        }

        /// <summary>
        /// Viseme look-dev: renders mouth close-ups of a list of ARKit poses on the real character, 6 per row,
        /// in the given order (rest + (1 - rest) * value, like LipSyncPlayer). Written by tools/lipsync/viseme_sheet.py.
        /// <code>-executeMethod SlopCreator.LipSync.Editor.LipSyncSelfTest.PoseSheet -lipsyncPoses poses.json -lipsyncPoseOut sheet.png</code>
        /// </summary>
        public static void PoseSheet()
        {
            int code = 0;
            try
            {
                var file = JsonUtility.FromJson<PoseFile>(File.ReadAllText(Arg("-lipsyncPoses")));
                RenderPoses(file, Arg("-lipsyncPoseOut"));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        static void RenderPoses(PoseFile file, string outPng)
        {
            ShaderUtil.allowAsyncCompilation = false;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var recipe = LipSyncPreview.FindRecipe(file.character);
            var body = recipe != null && !string.IsNullOrEmpty(recipe.bodyType) ? recipe.bodyType : "Male";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{CharactersRoot}{body}/{body}_Character.prefab");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            if (recipe != null)
                CharacterRecipeApplier.Apply(go, recipe, AssetDatabase.LoadAssetAtPath<HairLibrary>(CharactersRoot + "HairLibrary.asset"));
            LipSyncPreview.RelaxArms(go);
            var shapes = go.GetComponent<CharacterBlendshapes>();
            var names = file.poses.SelectMany(p => p.shapes).Select(s => s.name).Distinct().ToList();
            var rest = names.ToDictionary(n => n, n => shapes.Get(n));

            var cam = SetupStage();
            var anim = go.GetComponent<Animator>();
            var head = anim && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : go.transform;
            bool wholeFace = file.frame == "face";
            var target = head.position + new Vector3(0f, (wholeFace ? 0.05f : 0.012f) * go.transform.localScale.y, 0f);
            cam.fieldOfView = wholeFace ? 15f : 11f;
            cam.transform.position = target + (wholeFace ? new Vector3(0.12f, 0.0f, 0.8f) : new Vector3(0.06f, 0.0f, 0.6f));
            cam.transform.LookAt(target);
            UnityEngine.Object.DestroyImmediate(Shot(cam, 64, 64));   // warm-up

            const int cw = 300, ch = 300, cols = 6;
            int rows = (file.poses.Count + cols - 1) / cols;
            var sheet = new Texture2D(cw * cols, ch * rows, TextureFormat.RGB24, false);
            var legend = new StringBuilder();
            for (int i = 0; i < file.poses.Count; i++)
            {
                foreach (var n in names) shapes.Set(n, rest[n]);
                foreach (var s in file.poses[i].shapes) shapes.Set(s.name, rest[s.name] + (1f - rest[s.name]) * Mathf.Clamp01(s.value));
                Paste(sheet, Shot(cam, cw, ch), i % cols, rows - 1 - i / cols, cw, ch);
                legend.AppendLine($"row {i / cols + 1} col {i % cols + 1}: {file.poses[i].name}");
            }
            sheet.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(outPng)!);
            File.WriteAllBytes(outPng, sheet.EncodeToPNG());
            File.WriteAllText(Path.ChangeExtension(outPng, ".txt"), legend.ToString());
            Debug.Log("[LipSync] pose sheet -> " + outPng + "\n" + legend);
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        static bool HasArg(string name) => Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0;

        static float FloatArg(string name, float fallback) =>
            float.TryParse(Arg(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;

        static int IntArg(string name, int fallback) =>
            int.TryParse(Arg(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : fallback;

        /// <summary>A video of the whole line (see the class summary for the batch flags).</summary>
        public class VideoOptions
        {
            public string frameDir;   // PNG frames
            public string mp4;        // H.264 mp4 with the line's wav (FrameEncoder)
            public bool frontal;      // camera square in front of the face (face capture round trip)
            public float fps = 30f;
            public int size = 720;
            public float fov;         // degrees; 0 = 17 (frontal 19)
            public bool Any => !string.IsNullOrEmpty(frameDir) || !string.IsNullOrEmpty(mp4);
        }

        public static bool Run(string jsonPath, out string reportPath, out string previewPath, string videoDir = null) =>
            Run(jsonPath, out reportPath, out previewPath, new VideoOptions { frameDir = videoDir });

        public static bool Run(string jsonPath, out string reportPath, out string previewPath, VideoOptions video,
                               string reportOverride = null, string previewOverride = null)
        {
            video ??= new VideoOptions();
            reportPath = !string.IsNullOrEmpty(reportOverride) ? ResolvePath(reportOverride)
                : Path.Combine(RepoRoot, "work", "reports", "unity_lipsync.txt");
            previewPath = !string.IsNullOrEmpty(previewOverride) ? ResolvePath(previewOverride)
                : Path.Combine(RepoRoot, "work", "previews", "unity_lipsync.png");
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
            Directory.CreateDirectory(Path.GetDirectoryName(previewPath)!);
            var sb = new StringBuilder();
            bool ok = true;
            void Check(bool pass, string what)
            {
                sb.AppendLine((pass ? "  OK    " : "  FAIL  ") + what);
                ok &= pass;
                if (!pass) Debug.LogError("[LipSync self-test] FAIL " + what);
            }
            void Info(string what) => sb.AppendLine("        " + what);

            AssetDatabase.Refresh();
            jsonPath ??= LipSyncImporter.AllJson().OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            sb.AppendLine($"Unity {Application.unityVersion} | {DateTime.Now} | {jsonPath ?? "(no line)"}");
            if (jsonPath == null)
            {
                sb.AppendLine("No *.lipsync.json under " + LipSyncImporter.Root);
                sb.AppendLine("RESULT: FAIL");
                File.WriteAllText(reportPath, sb.ToString());
                return false;
            }

            // ---------------------------------------------------------------- 1. assets
            var fullJson = ResolvePath(jsonPath);
            bool inMemory = !IsUnderAssets(fullJson);
            LipSyncClip clip;
            AnimationClip anim = null;
            string clipPath = null, wavPath = null;
            if (inMemory)
            {
                sb.AppendLine("== Line (outside Assets: built in memory, nothing imported)");
                clip = LoadInMemory(fullJson, out wavPath, out var error);
                if (!clip)
                {
                    Check(false, "line loads: " + error);
                    return Finish(sb, ok, reportPath);
                }
                float wavLength = WavSeconds(wavPath);
                Check(wavLength > 0f, "voice wav next to the json: " + (wavPath ?? "(missing)"));
                if (wavLength > 0f)
                    Check(Mathf.Abs(wavLength - clip.Length) < 0.05f, $"audio length {wavLength:F3} s matches the curves ({clip.Length:F3} s)");
            }
            else
            {
                sb.AppendLine("== Import");
                clip = LipSyncImporter.Build(jsonPath);
                AssetDatabase.SaveAssets();
                clipPath = AssetDatabase.GetAssetPath(clip);
                Check(clip.audioClip, "audio imported and linked");
                if (clip.audioClip)
                {
                    wavPath = Path.GetFullPath(AssetDatabase.GetAssetPath(clip.audioClip));
                    Check(Mathf.Abs(clip.audioClip.length - clip.Length) < 0.05f,
                          $"audio length {clip.audioClip.length:F3} s matches the curves ({clip.Length:F3} s)");
                    var imp = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip.audioClip)) as AudioImporter;
                    Check(imp && imp.forceToMono && imp.defaultSampleSettings.loadType == AudioClipLoadType.DecompressOnLoad,
                          "audio import settings: mono, decompress on load");
                }
                anim = clip.animationClip;
                Check(anim, "AnimationClip built");
                if (anim)
                {
                    var bindings = AnimationUtility.GetCurveBindings(anim);
                    Check(bindings.Length > 0 && bindings.All(b => b.type == typeof(SkinnedMeshRenderer) && b.propertyName.StartsWith("blendShape.")),
                          $"AnimationClip: {bindings.Length} curves, all blendshapes (no bone curves: the Jaw bone is never touched)");
                    var jawPaths = bindings.Where(b => b.propertyName == "blendShape.jawOpen").Select(b => b.path).ToList();
                    Check(jawPaths.Contains("Body") && jawPaths.Any(p => p.Contains("Teeth")),
                          "AnimationClip jawOpen drives: " + string.Join(", ", jawPaths));
                    Check(Mathf.Abs(anim.length - clip.Length) < 0.05f, $"AnimationClip length {anim.length:F2} s");
                }
            }
            Info($"{clip.character} / {clip.clipName}: \"{clip.transcript}\" ({clip.Length:F2} s, {clip.channels.Count} moving channels, emotion {clip.emotion})");
            Check(clip.qa.Passed, $"generator QA: M/B/P {clip.qa.bilabialClosed}/{clip.qa.bilabialCount}, F/V {clip.qa.labiodentalTucked}/{clip.qa.labiodentalCount}");

            // ---------------------------------------------------------------- 2. character
            ShaderUtil.allowAsyncCompilation = false;   // first frames would otherwise use placeholder shaders
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // a Single new scene unloads unused assets: load the line again
            clip = inMemory ? LoadInMemory(fullJson, out _, out _) : AssetDatabase.LoadAssetAtPath<LipSyncClip>(clipPath);
            anim = clip.animationClip;
            var body = string.IsNullOrEmpty(clip.bodyType) ? "Male" : clip.bodyType;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{CharactersRoot}{body}/{body}_Character.prefab");
            if (!prefab)
            {
                Check(false, $"character prefab {body}_Character.prefab exists");
                return Finish(sb, ok, reportPath);
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            var recipe = LipSyncPreview.FindRecipe(clip.character);
            var hair = AssetDatabase.LoadAssetAtPath<HairLibrary>(CharactersRoot + "HairLibrary.asset");
            if (recipe != null) CharacterRecipeApplier.Apply(go, recipe, hair);
            Info(recipe != null ? $"preset '{recipe.displayName}' applied ({body})" : $"no preset for '{clip.character}': plain {body} body");
            LipSyncPreview.RelaxArms(go);
            var smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            SkinnedMeshRenderer R(string n) => smrs.FirstOrDefault(r => r.name == n);
            var face = R("Body");
            var teeth = R("TeethLower");
            float W(SkinnedMeshRenderer r, string shape)
            {
                if (!r || !r.sharedMesh) return float.NaN;
                var mesh = r.sharedMesh;
                for (int i = 0; i < mesh.blendShapeCount; i++)
                    if (CharacterBlendshapes.CleanName(mesh.GetBlendShapeName(i)) == shape) return r.GetBlendShapeWeight(i) / 100f;
                return float.NaN;
            }
            var jawBone = FindDeep(go.transform, "Jaw");
            var jawRest = jawBone ? jawBone.localRotation : Quaternion.identity;
            bool JawStill() => !jawBone || Quaternion.Angle(jawBone.localRotation, jawRest) < 0.01f;

            float restBlink = W(face, "eyeBlinkLeft"), restSquint = W(face, "eyeSquintLeft"), restJaw = W(face, "jawOpen");
            Info($"resting face from the recipe: eyeBlinkLeft {restBlink:F2}, eyeSquintLeft {restSquint:F2}, jawOpen {restJaw:F2}");

            // test times picked from the line itself
            float vowelT = ArgMaxTime(clip, "jawOpen");
            float blinkT = ArgMaxTime(clip, "eyeBlinkLeft");
            float browT = ArgMaxTime(clip, "browInnerUp");
            var bilabials = clip.phonemes.Where(p => IsPhone(p, "M", "B", "P")).ToList();
            var labiodentals = clip.phonemes.Where(p => IsPhone(p, "F", "V")).ToList();

            // ---------------------------------------------------------------- 3. LipSyncPlayer
            sb.AppendLine("== LipSyncPlayer on the character");
            var player = go.AddComponent<LipSyncPlayer>();
            player.clip = clip;
            player.Evaluate(vowelT);
            float jv = clip.Sample("jawOpen", vowelT);
            Check(Near(W(face, "jawOpen"), restJaw + (1 - restJaw) * jv, 0.01f),
                  $"widest vowel at {vowelT:F2} s: Body jawOpen {W(face, "jawOpen"):F2} (curve {jv:F2})");
            Check(teeth && Near(W(teeth, "jawOpen"), W(face, "jawOpen"), 0.002f),
                  $"TeethLower follows the jaw: {W(teeth, "jawOpen"):F2}");
            foreach (var part in new[] { "Tongue", "Lashes:Hair_lashes", "Brows:Hair_brows", "Beard:Hair_beard" })
            {
                var r = R(part);
                if (r && !float.IsNaN(W(r, "jawOpen"))) Info($"{part} jawOpen {W(r, "jawOpen"):F2}");
            }
            int sealedCount = 0;
            var sealFails = new List<string>();
            foreach (var p in bilabials)
            {
                float t = SealTime(p);
                player.Evaluate(t);
                float gap = W(face, "jawOpen") - W(face, "mouthClose");
                float open = Mathf.Max(W(face, "mouthLowerDownLeft"), W(face, "mouthUpperUpLeft"),
                                       W(face, "mouthLowerDownRight"), W(face, "mouthUpperUpRight"));
                if (gap <= 0.02f + restJaw && open <= 0.03f && W(face, "mouthFunnel") <= 0.05f) sealedCount++;
                else sealFails.Add($"{p.phone}@{t:F2}s(gap {gap:F2}, open {open:F2})");
            }
            Check(sealedCount == bilabials.Count, $"M/B/P lips sealed on the face: {sealedCount}/{bilabials.Count}" +
                  (sealFails.Count > 0 ? " -> " + string.Join(", ", sealFails) : ""));
            int tucked = 0;
            foreach (var p in labiodentals)
            {
                player.Evaluate(0.5f * (p.start + p.end));
                if (W(face, "mouthRollLower") >= 0.35f && W(face, "jawOpen") <= 0.12f + restJaw) tucked++;
            }
            Check(tucked == labiodentals.Count, $"F/V lower lip tucked on the face: {tucked}/{labiodentals.Count}");
            player.Evaluate(0f);
            Check(Near(W(face, "eyeBlinkLeft"), restBlink + (1 - restBlink) * clip.Sample("eyeBlinkLeft", 0f), 0.005f),
                  $"line start keeps the resting lids: eyeBlinkLeft {W(face, "eyeBlinkLeft"):F2} (rest {restBlink:F2})");
            if (clip.Find("eyeBlinkLeft") != null)
            {
                player.Evaluate(blinkT);
                float peak = clip.Sample("eyeBlinkLeft", blinkT);   // some blinks are deliberately partial (0.75-0.9)
                Check(Near(W(face, "eyeBlinkLeft"), restBlink + (1 - restBlink) * peak, 0.01f) && W(face, "eyeBlinkLeft") >= 0.75f,
                      $"blink at {blinkT:F2} s closes the lids from the rest: eyeBlinkLeft {W(face, "eyeBlinkLeft"):F2} (curve {peak:F2})");
            }
            float minBlink = 1f, minSquint = 1f;
            for (float t = 0f; t <= clip.Length; t += 2f / clip.fps)
            {
                player.Evaluate(t);
                minBlink = Mathf.Min(minBlink, W(face, "eyeBlinkLeft"));
                minSquint = Mathf.Min(minSquint, W(face, "eyeSquintLeft"));
            }
            Check(minBlink >= restBlink - 0.002f && minSquint >= restSquint - 0.002f,
                  $"whole line: lids never open wider than rest (min eyeBlink {minBlink:F2} >= {restBlink:F2}, min eyeSquint {minSquint:F2} >= {restSquint:F2})");
            Check(JawStill(), "Jaw bone untouched by LipSyncPlayer");
            player.Release();
            Check(Near(W(face, "eyeBlinkLeft"), restBlink, 0.001f) && Near(W(face, "jawOpen"), restJaw, 0.001f),
                  "Release() puts the resting face back");

#if SLOP_TIMELINE
            // ---------------------------------------------------------------- 4. Timeline
            sb.AppendLine("== Timeline (Lip Sync Track)");
            var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            var track = timeline.CreateTrack<LipSyncTrack>(null, "Lip Sync");
            var tc = track.CreateClip<LipSyncPlayableAsset>();
            ((LipSyncPlayableAsset)tc.asset).clip = clip;
            tc.start = 0.5;
            tc.duration = clip.Length;
            var director = go.AddComponent<PlayableDirector>();
            director.playOnAwake = false;
            director.playableAsset = timeline;
            director.SetGenericBinding(track, player);
            director.RebuildGraph();
            director.time = 0.5 + vowelT;
            director.Evaluate();
            Check(Near(W(face, "jawOpen"), restJaw + (1 - restJaw) * jv, 0.01f),
                  $"Timeline at {0.5 + vowelT:F2} s shows the clip's {vowelT:F2} s: jawOpen {W(face, "jawOpen"):F2}");
            director.time = 0.2;
            director.Evaluate();
            Check(Near(W(face, "jawOpen"), restJaw, 0.002f) && Near(W(face, "eyeBlinkLeft"), restBlink, 0.002f),
                  "before the clip starts the face is at rest");
            director.Stop();
            UnityEngine.Object.DestroyImmediate(director);
            UnityEngine.Object.DestroyImmediate(timeline);
            player.Release();
            Check(Near(W(face, "eyeBlinkLeft"), restBlink, 0.001f) && JawStill(), "after Timeline stops: resting face, Jaw bone untouched");
#endif

            // ---------------------------------------------------------------- 5. face shots
            sb.AppendLine("== Renders");
            var cam = SetupStage();
            var head = go.GetComponent<Animator>() && go.GetComponent<Animator>().isHuman
                ? go.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head) : go.transform;
            var target = head.position + new Vector3(0f, 0.045f * go.transform.localScale.y, 0f);
            cam.fieldOfView = 13f;
            cam.transform.position = target + new Vector3(0.10f, 0.0f, 0.80f);
            cam.transform.LookAt(target);
            Shot(cam, 64, 64);   // warm-up: compiles every shader variant before the real shots

            const int cw = 360, ch = 420;
            var keyShots = new List<(string label, float t)>
            {
                ("rest", -1f), ("widest vowel", vowelT),
                ("M/B/P seal", bilabials.Count > 0 ? SealTime(bilabials[0]) : -1f),
                ("F/V tuck", labiodentals.Count > 0 ? 0.5f * (labiodentals[0].start + labiodentals[0].end) : -1f),
                ("blink", clip.Find("eyeBlinkLeft") != null ? blinkT : -1f),
                ("brow pop", clip.Find("browInnerUp") != null ? browT : -1f),
            };
            const int stripCount = 12;
            int cols = 6, rows = 1 + (stripCount + cols - 1) / cols;
            var sheet = new Texture2D(cw * cols, ch * rows, TextureFormat.RGB24, false);
            for (int i = 0; i < keyShots.Count; i++)
            {
                var (label, t) = keyShots[i];
                if (t < 0f) player.Release();
                else player.Evaluate(t);
                Paste(sheet, Shot(cam, cw, ch), i % cols, rows - 1, cw, ch);
                Info($"top row {i + 1}: {label}" + (t >= 0f ? $" at {t:F2} s ({PhoneAt(clip, t)})" : ""));
            }
            for (int k = 0; k < stripCount; k++)
            {
                float t = clip.Length * (k + 0.5f) / stripCount;
                player.Evaluate(t);
                Paste(sheet, Shot(cam, cw, ch), k % cols, rows - 2 - k / cols, cw, ch);
                Info($"strip {k + 1}: {t:F2} s ({PhoneAt(clip, t)}), jawOpen {W(face, "jawOpen"):F2}");
            }
            sheet.Apply();
            File.WriteAllBytes(previewPath, sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
            player.Release();
            Info("wrote " + previewPath);

            if (video.Any)
            {
                // the whole line, frame by frame, with the head motion LipSyncPlayer adds in LateUpdate
                // (LateUpdate does not run in an editor batch: ApplyHead is called after every Evaluate)
                string frameDir = string.IsNullOrEmpty(video.frameDir) ? null : ResolvePath(video.frameDir);
                if (frameDir != null)
                {
                    Directory.CreateDirectory(frameDir);
                    foreach (var old in Directory.GetFiles(frameDir, "frame_*.png")) File.Delete(old);
                }
                int vw = Mathf.Max(64, video.size) & ~1, vh = vw;
                float vfps = video.fps > 0f ? video.fps : 30f;
                var vt = head.position + new Vector3(0f, (video.frontal ? 0.015f : 0.06f) * go.transform.localScale.y, 0f);
                cam.fieldOfView = video.fov > 0f ? video.fov : (video.frontal ? 19f : 17f);
                cam.transform.position = vt + (video.frontal ? go.transform.forward * 0.85f : new Vector3(0.16f, 0.02f, 0.85f));
                cam.transform.LookAt(vt);
                var headBase = head.localRotation;
                int frames = Mathf.CeilToInt(clip.Length * vfps);
                string mp4 = string.IsNullOrEmpty(video.mp4) ? null : ResolvePath(video.mp4);
                using (var encoder = mp4 != null ? new FrameEncoder(mp4, vw, vh, vfps, wavPath) : null)
                {
                    for (int k = 0; k < frames; k++)
                    {
                        float t = k / vfps;
                        player.Evaluate(t);
                        player.ApplyHead();
                        var tex = Shot(cam, vw, vh);
                        if (frameDir != null) File.WriteAllBytes(Path.Combine(frameDir, $"frame_{k:D4}.png"), tex.EncodeToPNG());
                        encoder?.Write(tex);
                        UnityEngine.Object.DestroyImmediate(tex);
                    }
                    encoder?.Close();
                }
                head.localRotation = headBase;
                player.Release();
                Info($"video: {frames} frames of {vw}x{vh} at {vfps:g} fps{(video.frontal ? ", frontal" : "")}, fov {cam.fieldOfView:g}" +
                     (frameDir != null ? " -> " + frameDir : "") + (mp4 != null ? " -> " + mp4 + (wavPath != null ? " (with the voice)" : " (silent)") : ""));
            }

            // ---------------------------------------------------------------- 6. AnimationClip on the prefab
            if (anim)
            {
                sb.AppendLine("== AnimationClip");
                var rest = clip.baseline.ToDictionary(b => b.name, b => b.value);
                rest.TryGetValue("eyeBlinkLeft", out float bakedBlink);
                anim.SampleAnimation(go, vowelT);
                Check(Near(W(face, "jawOpen"), (rest.TryGetValue("jawOpen", out var rj) ? rj + (1 - rj) * jv : jv), 0.01f),
                      $"sampled at {vowelT:F2} s: Body jawOpen {W(face, "jawOpen"):F2}, TeethLower {W(teeth, "jawOpen"):F2}");
                anim.SampleAnimation(go, 0f);
                Check(Near(W(face, "eyeBlinkLeft"), bakedBlink + (1 - bakedBlink) * clip.Sample("eyeBlinkLeft", 0f), 0.01f),
                      $"clip start has the preset's resting lids baked in: eyeBlinkLeft {W(face, "eyeBlinkLeft"):F2}");
                Check(JawStill(), "Jaw bone untouched by the AnimationClip");
            }
            return Finish(sb, ok, reportPath);
        }

        static bool Finish(StringBuilder sb, bool ok, string reportPath)
        {
            sb.AppendLine(ok ? "RESULT: PASS" : "RESULT: FAIL");
            File.WriteAllText(reportPath, sb.ToString());
            Debug.Log("[LipSync self-test]\n" + sb);
            return ok;
        }

        // ------------------------------------------------------------------ helpers

        static bool Near(float a, float b, float tol) => !float.IsNaN(a) && !float.IsNaN(b) && Mathf.Abs(a - b) <= tol;

        static bool IsPhone(LipSyncPhoneme p, params string[] bases)
        {
            var b = (p.phone ?? "").TrimEnd('0', '1', '2');
            return bases.Contains(b);
        }

        /// <summary>Middle of the span where the generator seals the lips (before the burst for P/B).</summary>
        static float SealTime(LipSyncPhoneme p)
        {
            float d = p.end - p.start;
            return IsPhone(p, "P", "B") ? p.start + 0.35f * d : 0.5f * (p.start + p.end);
        }

        static float ArgMaxTime(LipSyncClip clip, string channel)
        {
            var ch = clip.Find(channel);
            if (ch == null || ch.values == null || ch.values.Length == 0) return 0f;
            int best = 0;
            for (int i = 1; i < ch.values.Length; i++) if (ch.values[i] > ch.values[best]) best = i;
            return best / clip.fps;
        }

        static string PhoneAt(LipSyncClip clip, float t)
        {
            var p = clip.phonemes.FirstOrDefault(x => t >= x.start && t < x.end);
            if (p == null) return "pause";
            var w = p.word >= 0 && p.word < clip.words.Count ? clip.words[p.word].text : "";
            return $"{p.phone} in '{w}'";
        }

        /// <summary>A path as given if absolute, else relative to the project folder if it exists there, else to the repo.</summary>
        static string ResolvePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (Path.IsPathRooted(path)) return Path.GetFullPath(path);
            var inProject = Path.GetFullPath(Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, path));
            if (File.Exists(inProject) || Directory.Exists(inProject) || path.Replace('\\', '/').StartsWith("Assets/"))
                return inProject;
            return Path.GetFullPath(Path.Combine(RepoRoot, path));
        }

        static bool IsUnderAssets(string fullPath)
        {
            var assets = Path.GetFullPath(Application.dataPath).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            return fullPath != null && fullPath.StartsWith(assets, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>A line outside Assets/, built in memory (no import, no AnimationClip); its wav is the one next to it.</summary>
        static LipSyncClip LoadInMemory(string jsonFull, out string wavPath, out string error)
        {
            wavPath = null;
            if (!File.Exists(jsonFull))
            {
                error = "file not found: " + jsonFull;
                return null;
            }
            var text = File.ReadAllText(jsonFull);
            var data = LipSyncClip.ParseJson(text, out error);
            if (data == null) return null;
            var clip = LipSyncClip.CreateFromJson(text);
            clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var wav = Path.Combine(Path.GetDirectoryName(jsonFull)!,
                                   string.IsNullOrEmpty(data.audioFile) ? clip.clipName + ".wav" : data.audioFile);
            wavPath = File.Exists(wav) ? wav : null;
            return clip;
        }

        /// <summary>Length of a PCM / float wav in seconds (0 if it can't be read).</summary>
        static float WavSeconds(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return 0f;
            using var r = new BinaryReader(File.OpenRead(path));
            if (r.BaseStream.Length < 12 || new string(r.ReadChars(4)) != "RIFF") return 0f;
            r.ReadInt32();
            if (new string(r.ReadChars(4)) != "WAVE") return 0f;
            int channels = 0, rate = 0, bits = 0;
            while (r.BaseStream.Position + 8 <= r.BaseStream.Length)
            {
                var id = new string(r.ReadChars(4));
                long size = r.ReadUInt32();
                long next = r.BaseStream.Position + size + (size & 1);
                if (id == "fmt ")
                {
                    r.ReadInt16();
                    channels = r.ReadInt16();
                    rate = r.ReadInt32();
                    r.ReadInt32();
                    r.ReadInt16();
                    bits = r.ReadInt16();
                }
                else if (id == "data" && channels > 0 && rate > 0 && bits >= 8)
                    return size / (float)(channels * (bits / 8) * rate);
                r.BaseStream.Position = next;
            }
            return 0f;
        }

        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var found = FindDeep(t.GetChild(i), n);
                if (found) return found;
            }
            return null;
        }

        /// <summary>Studio key/fill/rim, trilight ambient, studio HDRI reflections, neutral tonemapping
        /// (close to the character pipeline's look-dev so the shots read the same).</summary>
        static Camera SetupStage()
        {
            Light AddLight(string n, Color c, float intensity, Vector3 euler, bool shadows)
            {
                var l = new GameObject(n).AddComponent<Light>();
                l.type = LightType.Directional;
                l.color = c;
                l.intensity = intensity;
                l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
                l.transform.rotation = Quaternion.Euler(euler);
                return l;
            }
            AddLight("Key", new Color(1.0f, 0.96f, 0.90f), 2.15f, new Vector3(32f, 134f, 0f), true);
            AddLight("Fill", new Color(0.88f, 0.92f, 1.0f), 0.46f, new Vector3(14f, 224f, 0f), false);
            AddLight("Rim", new Color(0.92f, 0.95f, 1.0f), 1.15f, new Vector3(20f, -28f, 0f), false);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.42f, 0.43f, 0.45f);
            RenderSettings.ambientEquatorColor = new Color(0.32f, 0.31f, 0.30f);
            RenderSettings.ambientGroundColor = new Color(0.18f, 0.17f, 0.16f);
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(StudioHdri);
            if (cube)
            {
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = cube;
                RenderSettings.reflectionIntensity = 0.26f;
            }
            var vol = new GameObject("Post").AddComponent<Volume>();
            vol.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.Add<Tonemapping>(true).mode.Override(TonemappingMode.Neutral);
            var ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.Override(0.28f);
            ca.contrast.Override(3f);
            vol.sharedProfile = profile;

            var cam = new GameObject("Self-test Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.36f, 0.37f, 0.39f);
            cam.nearClipPlane = 0.02f;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            return cam;
        }

        static Texture2D Shot(Camera cam, int w, int h)
        {
            // batch renders happen inside one editor frame: force skinned meshes to re-skin for every shot,
            // otherwise blendshape changes do not show
            foreach (var smr in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Exclude))
                smr.forceMatrixRecalculationPerRender = true;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 8 };
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            return tex;
        }

        static void Paste(Texture2D sheet, Texture2D cell, int col, int row, int cw, int ch)
        {
            sheet.SetPixels(col * cw, row * ch, cw, ch, cell.GetPixels());
            UnityEngine.Object.DestroyImmediate(cell);
        }
    }
}
