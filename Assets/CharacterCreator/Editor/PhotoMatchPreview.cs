using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SlopCreator.CharacterCreator;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Photo Match preview (tools/photo_match/photo_match.py --unity): renders recipe JSON files in the creator's own
    /// studio view (same camera, lights, stage and grading as RenderStudioShots), one row per recipe with the Face and
    /// 3/4 Portrait shots, 600 x 720 each. Builds the creator scene first if it is missing. Nothing is saved.
    /// <code>Unity.exe -batchmode -projectPath UnityProject -executeMethod SlopCreator.Characters.Editor.PhotoMatchPreview.Batch
    ///     -photoRecipe a.json[;b.json] -photoOut out.png [-skinVariants variants.json] [-photoCols 4] [-photoShots face]
    ///     [-photoCellScale 0.5] -logFile log</code>
    /// -photoRecipe also takes a folder (every *.json in it, sorted by name). -photoCols N: a grid of N recipes per row
    /// (look-dev sheets of many sliders or face types); -photoShots face|portrait|both (default both).
    /// -photoCams cams.json: also render every recipe through these cameras (the photo's own, from the personal face fit), in soft
    /// daylight, 720 x 900, to &lt;photoOut&gt;_cam&lt;recipe&gt;_&lt;camera&gt;.png:
    /// <c>{"cams": [{"pos": [x, y, z], "fwd": [...], "up": [...], "fov": 24}]}</c> in the body frame (BodyBind), vertical fov.
    /// Skin look-dev: with -skinVariants, the first recipe is rendered once per variant (one row each), with that variant's
    /// skin shader floats set on top of what CharacterAppearance applied:
    /// <c>{"variants": [{"label": "more oil", "names": ["_OilSmoothness"], "values": [0.2]}]}</c>
    /// A name "!noshadow:Brows:" turns off the shadows of the parts whose names start with "Brows:", "!hide:Lashes:" hides parts
    /// (the value is ignored): to see what a part's shadow does to the skin.
    /// </summary>
    public static class PhotoMatchPreview
    {
        const string HairLibraryPath = CharacterImportPostprocessor.Root + "HairLibrary.asset";

        [Serializable] class SkinVariant { public string label = ""; public string[] names = new string[0]; public float[] values = new float[0]; }
        [Serializable] class SkinVariantList { public List<SkinVariant> variants = new List<SkinVariant>(); }

        [Serializable] class PhotoCam { public float[] pos, fwd, up; public float fov = 25f; }
        [Serializable] class PhotoCams { public List<PhotoCam> cams = new List<PhotoCam>(); }

        public static void Batch()
        {
            int code = 0;
            try
            {
                var files = (Arg("-photoRecipe") ?? throw new ArgumentException("-photoRecipe <json>[;<json>] missing"))
                    .Split(';').Where(s => s.Trim().Length > 0)
                    .SelectMany(f => Directory.Exists(f) ? Directory.GetFiles(f, "*.json").OrderBy(x => x, StringComparer.Ordinal).ToArray() : new[] { f })
                    .ToArray();
                var outPng = Arg("-photoOut") ?? throw new ArgumentException("-photoOut <png> missing");
                var recipes = files.Select(f => CharacterRecipe.FromJson(File.ReadAllText(f).TrimStart('﻿'))).ToList();
                var variantsFile = Arg("-skinVariants");
                if (variantsFile == null) Render(recipes, outPng);
                else
                {
                    var list = JsonUtility.FromJson<SkinVariantList>(File.ReadAllText(variantsFile).TrimStart('﻿'));
                    var overrides = list.variants.Select(v => v.names.Zip(v.values, (n, x) => (n, x)).ToList()).ToList();
                    Render(list.variants.Select(_ => recipes[0]).ToList(), outPng, overrides);
                    Debug.Log("[PhotoMatch] skin variants: " + string.Join(" | ", list.variants.Select(v => v.label)));
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        public static void Render(List<CharacterRecipe> recipes, string pngPath, List<List<(string name, float value)>> skinOverrides = null)
        {
            ShaderUtil.allowAsyncCompilation = false;
            if (!File.Exists(CharacterCreatorSceneBuilder.ScenePath)) CharacterCreatorSceneBuilder.Build();
            using var shadows = new CharacterPipeline.PortraitShadows(StudioRenderQuality.PortraitShadowDistance);
            var scene = EditorSceneManager.OpenScene(CharacterCreatorSceneBuilder.ScenePath, OpenSceneMode.Single);
            var creator = UnityEngine.Object.FindAnyObjectByType<CharacterCreatorController>();
            var studio = UnityEngine.Object.FindAnyObjectByType<StudioCameraController>();
            if (creator == null || studio == null) throw new Exception("the creator scene has no creator or studio camera");
            var lib = AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath); // after the scene change (it unloads assets)
            var shotArg = (Arg("-photoShots") ?? "both").ToLowerInvariant();
            // face | portrait | both, or a comma list of face, portrait, side, back, upper, full (look-dev of clothes and hair from behind)
            StudioShot ShotOf(string n) => n switch
            {
                "face" => StudioShot.FaceCloseUp, "portrait" => StudioShot.ThreeQuarterPortrait, "side" => StudioShot.SideProfile,
                "back" => StudioShot.Back, "upper" => StudioShot.UpperBody, "full" => StudioShot.FullBody,
                _ => throw new Exception("unknown -photoShots entry '" + n + "'"),
            };
            var shots = shotArg == "both" ? new[] { StudioShot.FaceCloseUp, StudioShot.ThreeQuarterPortrait }
                : shotArg.Split(',').Select(s => ShotOf(s.Trim())).ToArray();
            int cols = int.TryParse(Arg("-photoCols"), out var pc) ? Mathf.Max(1, pc) : 1;
            int rows = (recipes.Count + cols - 1) / cols;
            // -photoCellScale 2: 1200 x 1440 cells for close skin look-dev (default 600 x 720, what photo_match.py expects)
            float cellScale = float.TryParse(Arg("-photoCellScale"), System.Globalization.NumberStyles.Float,
                                             System.Globalization.CultureInfo.InvariantCulture, out var cs) ? Mathf.Clamp(cs, 0.5f, 3f) : 1f;
            int cw = Mathf.RoundToInt(600 * cellScale), ch = Mathf.RoundToInt(720 * cellScale);
            string outPath = Path.GetFullPath(pngPath);
            Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
            string tmp = Path.Combine(Path.GetDirectoryName(outPath)!, "_photo_match_cell.png");
            var cam = studio.Camera;
            var camFile = Arg("-photoCams");
            var photoCams = camFile != null ? JsonUtility.FromJson<PhotoCams>(File.ReadAllText(camFile).TrimStart('﻿')).cams : new List<PhotoCam>();
            studio.leftInset = 0f;
            var sheet = new Texture2D(cw * shots.Length * cols, ch * rows, TextureFormat.RGB24, false);
            CharacterPipeline.Snap(cam, 64, 64, tmp); // warm-up: every shader variant compiled before the real shots
            for (int row = 0; row < recipes.Count; row++)
            {
                var r = recipes[row];
                int gx = (row % cols) * shots.Length, gy = rows - 1 - row / cols;
                var prefab = r.bodyType == "Female" ? creator.femalePrefab : creator.malePrefab;
                if (prefab == null) throw new Exception($"no {r.bodyType} prefab in the creator scene");
                var spot = creator.characterSpot != null ? creator.characterSpot : creator.transform;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                go.transform.SetPositionAndRotation(spot.position, spot.rotation);
                CharacterRecipeApplier.Apply(go, r, lib);
                if (skinOverrides != null && row < skinOverrides.Count && skinOverrides[row].Count > 0)
                {
                    var body = go.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(x => x.name == "Body");
                    var mpb = new MaterialPropertyBlock();
                    body.GetPropertyBlock(mpb, 0);
                    foreach (var (name, value) in skinOverrides[row])
                    {
                        // diagnostics: "!noshadow:<part name prefix>" stops those parts casting shadows, "!hide:<prefix>" hides them
                        bool noShadow = name.StartsWith("!noshadow:", StringComparison.Ordinal), hide = name.StartsWith("!hide:", StringComparison.Ordinal);
                        if (!noShadow && !hide) { mpb.SetFloat(name, value); continue; }
                        string prefix = name.Substring(name.IndexOf(':') + 1);
                        foreach (var part in go.GetComponentsInChildren<Renderer>(true))
                            if (part.name.StartsWith(prefix, StringComparison.Ordinal))
                            {
                                if (hide) part.enabled = false;
                                else part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                            }
                    }
                    body.SetPropertyBlock(mpb, 0);
                }
                CreatorPose.Relax(go);
                studio.target = go.transform;
                studio.Reframe();
                for (int col = 0; col < shots.Length; col++)
                {
                    studio.SnapTo(shots[col]);
                    studio.UpdateProjection(cw / (float)ch);
                    CharacterPipeline.Snap(cam, cw, ch, tmp);
                    var cell = new Texture2D(2, 2);
                    cell.LoadImage(File.ReadAllBytes(tmp));
                    sheet.SetPixels((gx + col) * cw, gy * ch, cw, ch, cell.GetPixels());
                    UnityEngine.Object.DestroyImmediate(cell);
                }
                for (int i = 0; i < photoCams.Count; i++)
                    PhotoShot(go, cam, photoCams[i], Path.ChangeExtension(outPath, null) + $"_cam{row}_{i}.png", cellScale);
                UnityEngine.Object.DestroyImmediate(go);
            }
            sheet.Apply();
            File.WriteAllBytes(outPath, sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
            File.Delete(tmp);
            cam.ResetProjectionMatrix();
            Debug.Log($"[PhotoMatch] wrote {outPath}: {string.Join(", ", recipes.Select(r => r.displayName))}");
        }

        /// <summary>The character through the photo's camera, in soft daylight instead of the studio's portrait light.</summary>
        static void PhotoShot(GameObject go, Camera cam, PhotoCam pc, string path, float scale)
        {
            var body = BodyBind.BodyRenderer(go);
            var bind = BodyBind.Of(body);
            int head = Array.FindIndex(body.bones, b => b != null && b.name == "Head");
            if (bind == null || head < 0) return;
            // body frame (bind pose) -> where the head is now
            var m = body.bones[head].localToWorldMatrix * body.sharedMesh.bindposes[head] * bind.meshToBody.inverse;
            Vector3 V(float[] v) => new Vector3(v[0], v[1], v[2]);
            var t = cam.transform;
            var (pos, rot, fov, aspect, near) = (t.position, t.rotation, cam.fieldOfView, cam.aspect, cam.nearClipPlane);
            var rig = new CharacterPipeline.LookDevRig
            {
                key = GameObject.Find("Key")?.GetComponent<Light>(), fill = GameObject.Find("Fill")?.GetComponent<Light>(), rim = GameObject.Find("Rim")?.GetComponent<Light>(),
            };
            bool lights = rig.key != null && rig.fill != null && rig.rim != null;
            var backdrop = cam.backgroundColor;
            if (lights) CharacterPipeline.ApplyLightingPreset(rig, null, "overcast");
            cam.ResetProjectionMatrix();
            t.SetPositionAndRotation(m.MultiplyPoint3x4(V(pc.pos)), Quaternion.LookRotation(m.MultiplyVector(V(pc.fwd)), m.MultiplyVector(V(pc.up))));
            cam.fieldOfView = pc.fov;
            cam.nearClipPlane = 0.02f;
            int w = Mathf.RoundToInt(720 * scale), h = Mathf.RoundToInt(900 * scale);
            cam.aspect = w / (float)h;
            CharacterPipeline.Snap(cam, w, h, path);
            if (lights) CharacterPipeline.ApplyLightingPreset(rig, null, "studio");
            cam.backgroundColor = backdrop;
            t.SetPositionAndRotation(pos, rot);
            (cam.fieldOfView, cam.nearClipPlane) = (fov, near);
            cam.aspect = aspect;
            cam.ResetAspect();
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
