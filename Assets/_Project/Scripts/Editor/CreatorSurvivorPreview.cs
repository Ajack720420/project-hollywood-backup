#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Motion;
using ProjectHollywood.Player;
using SlopCreator.Characters;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    /// <summary>
    /// Look-dev for CreatorSurvivor: the survivor body posed by its own motion pack (idle, run, bat swing, crouch...) next to a
    /// Slop Creator character driven from it, front and side. Batch:
    /// <c>-executeMethod ProjectHollywood.Editor.CreatorSurvivorPreview.Batch -csOut out.png [-csRecipe recipe.json] [-csLook 3]</c>
    /// (no recipe = the first dressed preset of each body). Writes out.png and out.txt (bone gaps between the two in cm).
    /// </summary>
    public static class CreatorSurvivorPreview
    {
        const string PlayerPrefab = "Assets/_Project/Prefabs/NetworkPlayer.prefab";
        static readonly (string key, float phase)[] Poses = { ("idle", .3f), ("walk_f", .25f), ("run_f", .25f), ("bat_swing", .42f), ("crouch_f", .3f), ("throw", .4f) };

        [MenuItem("Project Hollywood/Characters/Creator Survivor Preview")]
        public static void Menu() => Render("Recordings/CreatorSurvivor/preview.png", null, -1);

        public static void Batch()
        {
            var args = System.Environment.GetCommandLineArgs();
            string Arg(string n) { int i = System.Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
            int look = int.TryParse(Arg("-csLook"), out var l) ? l : -1;
            int code = 1;
            try { code = Render(Arg("-csOut") ?? "Recordings/CreatorSurvivor/preview.png", Arg("-csRecipe"), look) ? 0 : 1; }
            catch (System.Exception e) { Debug.LogException(e); }
            EditorApplication.Exit(code);
        }

        static bool Render(string outPng, string recipePath, int lookIndex)
        {
            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefab);
            var visualAsset = prefab ? prefab.GetComponent<NetworkPlayerCharacter>()?.survivorVisualRoot : null;
            if (!visualAsset) { Debug.LogError("[CreatorSurvivorPreview] no survivor visual on " + PlayerPrefab); return false; }

            var recipes = new List<CharacterRecipe>();
            if (!string.IsNullOrEmpty(recipePath)) recipes.Add(SlopCharacters.Parse(File.ReadAllText(recipePath)).First());
            else
            {
                var presets = SlopCharacters.Presets();
                foreach (var body in new[] { "Male", "Female" })
                {
                    var r = presets.FirstOrDefault(p => p.bodyType == body && p.outfit != null && p.outfit.Count > 0);
                    if (r != null) recipes.Add(r);
                }
            }
            if (recipes.Count == 0) { Debug.LogError("[CreatorSurvivorPreview] no recipe"); return false; }

            var sun = new GameObject("Key").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.6f;
            sun.transform.rotation = Quaternion.Euler(35, 150, 0); sun.shadows = LightShadows.Soft;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.45f, .47f, .52f);

            // one survivor body per column pair: [survivor | creator] for each recipe
            var rigs = new List<(GameObject visual, MotionRigBinding binding, MotionPack pack, CreatorSurvivor creator, string label)>();
            float x = 0;
            var report = new System.Text.StringBuilder();
            foreach (var recipe in recipes)
            {
                var survivor = Object.Instantiate(visualAsset); survivor.name = "Survivor";
                var looks = survivor.GetComponent<SurvivorLooks>();
                int index = lookIndex >= 0 ? lookIndex : recipe.bodyType == "Female" ? 1 : 0;
                looks.Apply(index, true);
                var pack = MotionPack.Load(looks.PackName);
                var shown = Object.Instantiate(visualAsset); shown.name = "Driver";
                shown.GetComponent<SurvivorLooks>().Apply(index, true);
                survivor.transform.position = new Vector3(x, 0, 0);
                shown.transform.position = new Vector3(x + 1.1f, 0, 0);
                var bindA = MotionRigBinding.Bind(survivor, pack);
                var bindB = MotionRigBinding.Bind(shown, pack);
                var creator = CreatorSurvivor.Wear(shown, recipe);
                report.AppendLine($"{recipe.displayName} ({recipe.bodyType}) on look {looks.DisplayName(index)} pack {looks.PackName}: " +
                                  $"bindings {(bindA != null)}/{(bindB != null)}, retargeting {creator && creator.Retargeting}");
                rigs.Add((survivor, bindA, pack, null, "survivor " + looks.DisplayName(index)));
                rigs.Add((shown, bindB, pack, creator, recipe.displayName));
                x += 2.6f;
            }

            int cellW = 360, cellH = 520;
            var views = new[] { ("front", 0f), ("side", 90f) };
            int cols = rigs.Count * views.Length, rows = Poses.Length;
            var sheet = new Texture2D(cellW * cols, cellH * rows, TextureFormat.RGB24, false);
            var camGo = new GameObject("Camera"); var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 30; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.18f, .19f, .22f);
            var rt = new RenderTexture(cellW, cellH, 24) { antiAliasing = 4 }; cam.targetTexture = rt;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.transform.localScale = Vector3.one * 4; floor.transform.position = new Vector3(x / 2, 0, 0);

            for (int row = 0; row < rows; row++)
            {
                var (key, phase) = Poses[row];
                report.Append($"{key,-10}");
                foreach (var rig in rigs)
                {
                    var clip = rig.pack?.Get(key);
                    if (clip != null && rig.binding != null) rig.binding.ApplyClip(clip, clip.duration * phase);
                    if (rig.creator) { rig.creator.Drive(); foreach (var smr in rig.creator.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.forceMatrixRecalculationPerRender = true; }
                    if (rig.creator) report.Append($"  {Gap(rig.visual, rig.creator.Character)}");
                    if (clip == null) report.Append(" (no clip)");
                }
                report.AppendLine();
                for (int c = 0; c < rigs.Count; c++)
                {
                    var center = rigs[c].visual.transform.position + Vector3.up * .95f;
                    for (int v = 0; v < views.Length; v++)
                    {
                        // hide every other body while this one is shot
                        for (int o = 0; o < rigs.Count; o++) Show(rigs[o], o == c);
                        var dir = Quaternion.Euler(0, views[v].Item2, 0) * Vector3.forward;
                        camGo.transform.position = center + dir * 4.6f + Vector3.up * .15f; camGo.transform.LookAt(center);
                        cam.Render(); cam.Render();
                        RenderTexture.active = rt;
                        var tex = new Texture2D(cellW, cellH, TextureFormat.RGB24, false);
                        tex.ReadPixels(new Rect(0, 0, cellW, cellH), 0, 0); tex.Apply();
                        sheet.SetPixels((c * views.Length + v) * cellW, (rows - 1 - row) * cellH, cellW, cellH, tex.GetPixels());
                        Object.DestroyImmediate(tex);
                    }
                }
            }
            RenderTexture.active = null;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPng)));
            File.WriteAllBytes(outPng, sheet.EncodeToPNG());
            string header = "columns: " + string.Join(" | ", rigs.SelectMany(r => views.Select(v => r.label + " " + v.Item1))) +
                            "\nrows: " + string.Join(", ", Poses.Select(p => p.key)) +
                            "\nper row, for each creator: hand / foot / head distance to the survivor's (cm, after the creator's scale)\n";
            File.WriteAllText(Path.ChangeExtension(outPng, ".txt"), header + report);
            Debug.Log("[CreatorSurvivorPreview] " + outPng + "\n" + header + report);
            return rigs.Any(r => r.creator && r.creator.Retargeting);
        }

        static void Show((GameObject visual, MotionRigBinding binding, MotionPack pack, CreatorSurvivor creator, string label) rig, bool on)
        {
            if (rig.creator)
            {
                foreach (var r in rig.creator.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = !on;
            }
            else foreach (var r in rig.visual.GetComponentsInChildren<Renderer>(true)) r.enabled = on;
        }

        // How far the creator's hands, feet and head are from the survivor's (relative to the visual), in cm.
        static string Gap(GameObject visual, GameObject character)
        {
            var anim = character.GetComponent<Animator>();
            Transform S(string n) => visual.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == n);
            string one(HumanBodyBones h, string bone)
            {
                var a = anim ? anim.GetBoneTransform(h) : null; var b = S(bone);
                // the character follows the visual's transform, so world positions compare directly
                return a && b ? ((a.position - b.position).magnitude * 100f).ToString("0") : "-";
            }
            return $"hL {one(HumanBodyBones.LeftHand, "hand_l")} hR {one(HumanBodyBones.RightHand, "hand_r")} fL {one(HumanBodyBones.LeftFoot, "foot_l")} " +
                   $"fR {one(HumanBodyBones.RightFoot, "foot_r")} head {one(HumanBodyBones.Head, "head")}";
        }
    }
}
#endif
