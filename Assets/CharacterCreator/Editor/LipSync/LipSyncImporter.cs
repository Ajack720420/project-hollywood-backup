using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SlopCreator.Characters;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.LipSync.Editor
{
    /// <summary>
    /// Turns every *.lipsync.json under Assets/CharacterCreator/LipSync/ (written by tools/lipsync/lipsync.py,
    /// next to its .wav) into:
    /// <list type="bullet">
    /// <item>&lt;clip&gt;.asset: a LipSyncClip (audio + curves) for LipSyncPlayer and Timeline;</item>
    /// <item>&lt;clip&gt;.anim: an AnimationClip of blendshape curves on Body, Eyes, teeth, tongue, brows,
    /// lashes and beard (no bone curves, so the unmapped Jaw bone is never touched), with the character
    /// preset's resting face baked in.</item>
    /// </list>
    /// Rebuilds whenever the json or the wav is (re)imported; both assets keep their GUIDs.
    /// </summary>
    public class LipSyncImporter : AssetPostprocessor
    {
        public const string Root = "Assets/CharacterCreator/LipSync/";
        public const string JsonSuffix = ".lipsync.json";
        const string CharactersRoot = "Assets/CharacterCreator/Characters/";
        const float KeyTolerance = 0.003f;   // max curve error (0..1 units) after keyframe reduction

        // renderer paths used when the body's prefab is not built yet
        static readonly string[] FallbackPaths =
            { "Body", "Eyes", "TeethUpper", "TeethLower", "Tongue", "Eyebrows", "Brows:Hair_brows", "Lashes:Hair_lashes", "Beard:Hair_beard" };

        static bool InRoot(string path) => path.StartsWith(Root, StringComparison.OrdinalIgnoreCase);

        void OnPreprocessAudio()
        {
            if (!InRoot(assetPath)) return;
            var importer = assetImporter as AudioImporter;
            if (importer == null || !importer.importSettingsMissing) return;   // first import only: keep manual tweaks
            importer.forceToMono = true;
            importer.loadInBackground = false;
            var s = importer.defaultSampleSettings;
            s.loadType = AudioClipLoadType.DecompressOnLoad;   // AudioSource.timeSamples is exact and ready at once
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.8f;
            s.preloadAudioData = true;
            importer.defaultSampleSettings = s;
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            HashSet<string> todo = null;
            foreach (var path in imported.Concat(moved))
            {
                if (!InRoot(path)) continue;
                string json = null;
                if (path.EndsWith(JsonSuffix, StringComparison.OrdinalIgnoreCase)) json = path;
                else if (path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) json = JsonNextTo(path);
                if (json != null) (todo ??= new HashSet<string>()).Add(json);
            }
            if (todo == null) return;
            foreach (var json in todo)
            {
                try
                {
                    var clip = Build(json);
                    if (clip) Debug.Log($"[LipSync] {json} -> {AssetDatabase.GetAssetPath(clip)} " +
                                        $"({clip.Length:F2}s, {clip.channels.Count} channels, M/B/P {clip.qa.bilabialClosed}/{clip.qa.bilabialCount}" +
                                        (clip.audioClip ? ")" : ", audio not imported yet)"));
                }
                catch (Exception e)
                {
                    Debug.LogError($"[LipSync] could not import {json}: {e.Message}");
                }
            }
        }

        static string JsonNextTo(string wavPath)
        {
            var dir = Path.GetDirectoryName(wavPath);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
            var same = Path.ChangeExtension(wavPath, null) + JsonSuffix;
            if (File.Exists(same)) return same.Replace('\\', '/');
            var any = Directory.GetFiles(dir, "*" + JsonSuffix).FirstOrDefault();
            return any?.Replace('\\', '/');
        }

        /// <summary>(Re)build the LipSyncClip and AnimationClip for one json. Returns the LipSyncClip.</summary>
        public static LipSyncClip Build(string jsonPath)
        {
            jsonPath = jsonPath.Replace('\\', '/');
            var data = LipSyncClip.ParseJson(File.ReadAllText(jsonPath), out var error);
            if (data == null) throw new Exception(error);
            var dir = Path.GetDirectoryName(jsonPath)?.Replace('\\', '/');
            var file = Path.GetFileName(jsonPath);
            var baseName = file.Substring(0, file.Length - JsonSuffix.Length);
            string assetPath = $"{dir}/{baseName}.asset", animPath = $"{dir}/{baseName}.anim";

            var clip = AssetDatabase.LoadAssetAtPath<LipSyncClip>(assetPath);
            bool newClip = clip == null;
            if (newClip) clip = ScriptableObject.CreateInstance<LipSyncClip>();
            clip.ApplyJson(data, KeyTolerance);
            var audio = string.IsNullOrEmpty(data.audioFile) ? null : AssetDatabase.LoadAssetAtPath<AudioClip>($"{dir}/{data.audioFile}");
            if (audio) clip.audioClip = audio;

            var anim = AssetDatabase.LoadAssetAtPath<AnimationClip>(animPath);
            bool newAnim = anim == null;
            if (newAnim) anim = new AnimationClip();
            anim.name = baseName;
            FillAnimation(anim, clip, data);
            if (newAnim) AssetDatabase.CreateAsset(anim, animPath);
            else EditorUtility.SetDirty(anim);
            clip.animationClip = anim;

            if (newClip)
            {
                clip.name = baseName;
                AssetDatabase.CreateAsset(clip, assetPath);
            }
            else EditorUtility.SetDirty(clip);
            AssetDatabase.SaveAssetIfDirty(anim);
            AssetDatabase.SaveAssetIfDirty(clip);
            return clip;
        }

        class Target
        {
            public string path;
            public Dictionary<string, string> shapes;   // clean name -> name inside the mesh (null = assume all)
        }

        /// <summary>Blendshape curves (0..100) for every renderer that has each shape. Rest baked in:
        /// value = rest + (1 - rest) * curve, so the clip starts and ends on the character's own face.</summary>
        static void FillAnimation(AnimationClip anim, LipSyncClip clip, LipSyncJson data)
        {
            anim.ClearCurves();
            anim.frameRate = data.fps;
            var rest = new Dictionary<string, float>();
            foreach (var b in data.baseline)
                if (b != null && !string.IsNullOrEmpty(b.name)) rest[b.name] = Mathf.Clamp01(b.value);
            var names = new List<string>();
            foreach (var c in clip.channels) names.Add(c.name);
            foreach (var n in rest.Keys) if (!names.Contains(n)) names.Add(n);

            var targets = RendererTargets(data.bodyType);
            var bindings = new List<EditorCurveBinding>();
            var curves = new List<AnimationCurve>();
            foreach (var n in names)
            {
                float r = rest.TryGetValue(n, out var rv) ? rv : 0f;
                var ch = clip.Find(n);
                var curve = ch != null
                    ? LipSyncClip.BuildCurve(ch.values, data.fps, KeyTolerance, (1f - r) * 100f, r * 100f)
                    : AnimationCurve.Constant(0f, clip.Length, r * 100f);
                foreach (var t in targets)
                {
                    string meshName = n;
                    if (t.shapes != null && !t.shapes.TryGetValue(n, out meshName)) continue;
                    bindings.Add(EditorCurveBinding.FloatCurve(t.path, typeof(SkinnedMeshRenderer), "blendShape." + meshName));
                    curves.Add(curve);
                }
            }
            AnimationUtility.SetEditorCurves(anim, bindings.ToArray(), curves.ToArray());
            var settings = AnimationUtility.GetAnimationClipSettings(anim);
            settings.loopTime = false;
            AnimationUtility.SetAnimationClipSettings(anim, settings);
        }

        static List<Target> RendererTargets(string bodyType)
        {
            var list = new List<Target>();
            var bodies = string.IsNullOrEmpty(bodyType) ? new[] { "Male", "Female" } : new[] { bodyType };
            foreach (var body in bodies)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{CharactersRoot}{body}/{body}_Character.prefab");
                if (!prefab) continue;
                foreach (var smr in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var mesh = smr.sharedMesh;
                    if (!mesh || mesh.blendShapeCount == 0) continue;
                    var path = AnimationUtility.CalculateTransformPath(smr.transform, prefab.transform);
                    var t = list.Find(x => x.path == path);
                    if (t == null) list.Add(t = new Target { path = path, shapes = new Dictionary<string, string>() });
                    for (int i = 0; i < mesh.blendShapeCount; i++)
                    {
                        var raw = mesh.GetBlendShapeName(i);
                        t.shapes[CharacterBlendshapes.CleanName(raw)] = raw;
                    }
                }
            }
            if (list.Count == 0)
                foreach (var p in FallbackPaths) list.Add(new Target { path = p });
            return list;
        }

        // ------------------------------------------------------------------ menus

        [MenuItem("Slop Creator/Lip Sync/Rebuild All Lip Sync Clips", priority = 200)]
        public static void RebuildAll()
        {
            int ok = 0, failed = 0;
            foreach (var json in AllJson())
            {
                try { Build(json); ok++; }
                catch (Exception e) { failed++; Debug.LogError($"[LipSync] {json}: {e.Message}"); }
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[LipSync] rebuilt {ok} clip(s)" + (failed > 0 ? $", {failed} failed" : ""));
        }

        [MenuItem("Slop Creator/Lip Sync/Show Lip Sync Folder", priority = 202)]
        static void ShowFolder()
        {
            var folder = Root.TrimEnd('/');
            if (!AssetDatabase.IsValidFolder(folder))
            {
                EditorUtility.DisplayDialog("Lip Sync", "No lip sync lines yet.\n\nRun:\ntools\\.venv\\Scripts\\python.exe tools\\lipsync\\lipsync.py <audio> --character <Name>", "OK");
                return;
            }
            var obj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(folder);
            Selection.activeObject = obj;
            EditorGUIUtility.PingObject(obj);
        }

        [MenuItem("Assets/Slop Creator/Rebuild Lip Sync Clip", true)]
        static bool RebuildSelectedValidate() => Selection.objects.Any(o => JsonFor(o) != null);

        [MenuItem("Assets/Slop Creator/Rebuild Lip Sync Clip", priority = 2000)]
        static void RebuildSelected()
        {
            foreach (var o in Selection.objects)
            {
                var json = JsonFor(o);
                if (json != null) Build(json);
            }
        }

        /// <summary>The json a LipSyncClip, AnimationClip, AudioClip or json TextAsset belongs to (null if none).</summary>
        public static string JsonFor(UnityEngine.Object o)
        {
            if (!o) return null;
            var path = AssetDatabase.GetAssetPath(o);
            if (string.IsNullOrEmpty(path) || !InRoot(path)) return null;
            if (path.EndsWith(JsonSuffix, StringComparison.OrdinalIgnoreCase)) return path;
            var candidate = Path.ChangeExtension(path, null) + JsonSuffix;
            if (File.Exists(candidate)) return candidate.Replace('\\', '/');
            return JsonNextTo(path);
        }

        public static IEnumerable<string> AllJson()
        {
            var folder = Root.TrimEnd('/');
            if (!Directory.Exists(folder)) yield break;
            foreach (var f in Directory.GetFiles(folder, "*" + JsonSuffix, SearchOption.AllDirectories))
                yield return f.Replace('\\', '/');
        }
    }
}
