using System;
using System.IO;
using System.Linq;
using SlopCreator.CharacterCreator;
using SlopCreator.LipSync;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Slop Creator/Build Character Creator Scene: writes Assets/CharacterCreator/Scenes/CharacterCreator.unity from
    /// scratch, fully wired: the preview rig's 3-point studio lights and grading, a stage, the studio camera, the
    /// UI Toolkit creator (panel settings, theme, style sheet), both character prefabs, the HairLibrary, every
    /// preset in Assets/CharacterCreator/Presets and every lip sync line found. Re-run it any time (after a character
    /// rebuild, new presets or new lip sync lines); everything it makes is regenerated, nothing is wired by hand.
    /// Generated assets go next to the scene in Scenes/CharacterCreator/ (gitignored like the scene, which
    /// references the purchased characters).
    /// <code>Unity.exe -batchmode -projectPath UnityProject -executeMethod SlopCreator.Characters.Editor.CharacterCreatorSceneBuilder.Batch
    ///     [-ccBeardSheet &lt;png&gt;] -logFile &lt;log&gt;</code>
    /// </summary>
    public static class CharacterCreatorSceneBuilder
    {
        public const string ScenePath = "Assets/CharacterCreator/Scenes/CharacterCreator.unity";
        const string ScenesDir = "Assets/CharacterCreator/Scenes";
        const string GeneratedDir = ScenesDir + "/CharacterCreator";
        const string UiDir = "Assets/CharacterCreator/Runtime/UI/";
        const string HairLibraryPath = CharacterImportPostprocessor.Root + "HairLibrary.asset";

        static readonly Color Backdrop = new Color(0.075f, 0.08f, 0.095f);
        static readonly Color Accent = new Color(0.95f, 0.69f, 0.12f);

        [MenuItem("Slop Creator/Build Character Creator Scene", priority = 20)]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
            EditorSceneManager.OpenScene(ScenePath);
        }

        /// <summary>Batch entry: build the scene, optionally render the facial hair sheet (-ccBeardSheet png) and the creator's
        /// own studio view (-ccStudioShots png), exit.</summary>
        public static void Batch()
        {
            int code = 0;
            try
            {
                Build();
                var sheet = Arg("-ccBeardSheet");
                if (!string.IsNullOrEmpty(sheet)) CharacterPipeline.RenderBeardPreview(sheet);
                var studioShots = Arg("-ccStudioShots");
                if (!string.IsNullOrEmpty(studioShots)) RenderStudioShots(studioShots, "dre", "kiara", "tay");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        public static string Build()
        {
            EnsureFolder("Assets/CharacterCreator", "Scenes");
            EnsureFolder(ScenesDir, "CharacterCreator");
            // a Single new scene unloads unused assets (AGENTS.md gotcha): make the scene first, load assets after
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var male = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterPipeline.PrefabPath("Male"));
            var female = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterPipeline.PrefabPath("Female"));
            var hair = AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath);
            var uss = AssetDatabase.LoadAssetAtPath<StyleSheet>(UiDir + "CharacterCreator.uss");
            var panel = PanelSettingsAsset();
            if (male == null || female == null)
                Debug.LogWarning("[Creator] character prefab(s) missing: run tools\\build_characters.ps1, then build this scene again");
            if (uss == null) Debug.LogWarning("[Creator] " + UiDir + "CharacterCreator.uss not found: the UI will use the plain default theme");

            // ---- studio: the preview rig's lights (lights turn with the camera so the key stays on the visible side)
            var lights = new GameObject("Studio Lights");
            var rig = new CharacterPipeline.LookDevRig
            {
                key = AddLight("Key", lights.transform, true),
                fill = AddLight("Fill", lights.transform, false),
                rim = AddLight("Rim", lights.transform, false),
            };

            var camGo = new GameObject("Studio Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 200f;
            cam.fieldOfView = 22f;
            camGo.AddComponent<AudioListener>();
            var camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camData.antialiasingQuality = AntialiasingQuality.High;
            // edit-mode view: roughly the 3/4 portrait shot (the StudioCameraController takes over in Play mode)
            camGo.transform.position = new Vector3(0.68f, 1.68f, 0.98f);
            camGo.transform.LookAt(new Vector3(0f, 1.6f, 0f));
            var studio = camGo.AddComponent<StudioCameraController>();
            studio.lightRig = lights.transform;
            camGo.AddComponent<StudioRenderQuality>(); // close-up shadows and 4x MSAA while the creator runs

            CharacterPipeline.ApplyLightingPreset(rig, cam, "studio"); // light colors/angles, ambient, HDRI reflections
            cam.backgroundColor = Backdrop;
            RenderSettings.skybox = null;
            RenderSettings.fog = false;

            var post = new GameObject("Post");
            var volume = post.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = PostProfile();
            rig.volume = volume;

            var backdropRenderer = BuildStage();
            var spot = new GameObject("Character Spot").transform; // characters face +Z

            var lighting = lights.AddComponent<StudioLightingController>();
            lighting.key = rig.key;
            lighting.fill = rig.fill;
            lighting.rim = rig.rim;
            lighting.studioCamera = cam;
            lighting.backdropRenderer = backdropRenderer;
            lighting.studioHdri = AssetDatabase.LoadAssetAtPath<Cubemap>(CharacterImportPostprocessor.HdriRoot + "studio_small_08_2k.exr");
            lighting.overcastHdri = AssetDatabase.LoadAssetAtPath<Cubemap>(CharacterImportPostprocessor.HdriRoot + "urban_street_01_2k.exr");
            lighting.nightHdri = AssetDatabase.LoadAssetAtPath<Cubemap>(CharacterImportPostprocessor.HdriRoot + "shanghai_bund_2k.exr");

            // ---- creator: model + UI on one object
            var app = new GameObject("Character Creator");
            var doc = app.AddComponent<UIDocument>();
            doc.panelSettings = panel;
            doc.sortingOrder = 0;
            var creator = app.AddComponent<CharacterCreatorController>();
            creator.malePrefab = male;
            creator.femalePrefab = female;
            creator.hairLibrary = hair;
            creator.characterSpot = spot;
            creator.studioCamera = studio;
            creator.maleHeight = ManifestHeight("Male");
            creator.femaleHeight = ManifestHeight("Female");
            creator.startPreset = "dre";
            // Presets/PhotoMatch holds people's likenesses (photo faces, skin, beards): local only, never baked into the scene
            // (a player build would ship them). The editor still finds them through the AssetDatabase.
            string photoFolder = CharacterCreatorController.PresetsAssetFolder + "/" + CharacterCreatorController.PhotoPresetsFolder + "/";
            creator.presetFiles = AssetDatabase.FindAssets("t:TextAsset", new[] { CharacterCreatorController.PresetsAssetFolder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !p.Replace('\\', '/').StartsWith(photoFolder, StringComparison.OrdinalIgnoreCase))
                .Select(p => AssetDatabase.LoadAssetAtPath<TextAsset>(p))
                .Where(t => t != null).OrderBy(t => t.name == PresetImport.LineupFile ? "" : t.name, StringComparer.Ordinal).ToList();
            creator.lipSyncClips = AssetDatabase.FindAssets("t:LipSyncClip")
                .Select(g => AssetDatabase.LoadAssetAtPath<LipSyncClip>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(c => c != null).OrderBy(c => c.bodyType).ThenBy(c => c.name).ToList();
            // motion preview (2026-12-06): idle / walk / jog / sprint from Assets/CharacterCreator/Motion when that folder is here (it
            // stays out of the package, so a game project's copy of this scene has none and the creator shows no motion row)
            creator.motionClips = new System.Collections.Generic.List<CreatorMotionClip>();
            creator.RefreshMotionClips();
            var ui = app.AddComponent<CharacterCreatorUI>();
            ui.creator = creator;
            ui.studioCamera = studio;
            ui.studioLighting = lighting;
            ui.styleSheet = uss;
            studio.uiDocument = doc;
            CreatorInput.EnsureEventSystem();

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new Exception("could not save " + ScenePath);
            AddToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Creator] built {ScenePath}: male={(male != null)} female={(female != null)} " +
                      $"hair styles={(hair != null ? hair.entries.Count : 0)} beard models={(hair != null && hair.beards != null ? hair.beards.Count : 0)} " +
                      $"preset files={creator.presetFiles.Count} lip sync lines={creator.lipSyncClips.Count} motion clips={creator.motionClips.Count} style sheet={(uss != null)}");
            return ScenePath;
        }

        /// <summary>The creator's own view without the UI overlay: the built scene's studio camera (sidebar inset off), its
        /// light rig turned the way the camera turns it, the stage, backdrop and grading, with each preset in the stage
        /// spot at the Face, 3/4 Portrait and Upper Body shots (one row per preset). Checks the studio lighting the
        /// player actually sees. Nothing in the scene is saved.</summary>
        public static void RenderStudioShots(string pngPath, params string[] presetIds)
        {
            ShaderUtil.allowAsyncCompilation = false;
            using var shadows = new CharacterPipeline.PortraitShadows(StudioRenderQuality.PortraitShadowDistance);
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var creator = UnityEngine.Object.FindAnyObjectByType<CharacterCreatorController>();
            var studio = UnityEngine.Object.FindAnyObjectByType<StudioCameraController>();
            if (creator == null || studio == null) throw new Exception(ScenePath + " has no creator or studio camera: build it first");
            var lib = AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath); // after the scene change (it unloads assets)
            var presets = CharacterPipeline.LoadPresets();
            var picked = presetIds.Select(id => presets.FirstOrDefault(p => p.id == id)).Where(p => p != null).ToList();
            if (picked.Count == 0) picked = presets.Take(2).ToList();
            var shots = new[] { StudioShot.FaceCloseUp, StudioShot.ThreeQuarterPortrait, StudioShot.UpperBody };
            const int cw = 600, ch = 720;
            string outPath = Path.GetFullPath(pngPath);
            Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
            string tmp = Path.Combine(Path.GetDirectoryName(outPath)!, "_studio.png");
            var cam = studio.Camera;
            studio.leftInset = 0f;
            var sheet = new Texture2D(cw * shots.Length, ch * Math.Max(1, picked.Count), TextureFormat.RGB24, false);
            CharacterPipeline.Snap(cam, 64, 64, tmp); // warm-up: every shader variant compiled before the real shots
            for (int row = 0; row < picked.Count; row++)
            {
                var r = picked[row];
                var prefab = r.bodyType == "Female" ? creator.femalePrefab : creator.malePrefab;
                if (prefab == null) continue;
                var spot = creator.characterSpot != null ? creator.characterSpot : creator.transform;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                go.transform.SetPositionAndRotation(spot.position, spot.rotation);
                CharacterRecipeApplier.Apply(go, r, lib);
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
                    sheet.SetPixels(col * cw, (picked.Count - 1 - row) * ch, cw, ch, cell.GetPixels());
                    UnityEngine.Object.DestroyImmediate(cell);
                }
                UnityEngine.Object.DestroyImmediate(go);
            }
            sheet.Apply();
            File.WriteAllBytes(outPath, sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
            File.Delete(tmp);
            cam.ResetProjectionMatrix();
            Debug.Log($"[Creator] wrote {outPath}: {string.Join(", ", picked.Select(p => p.displayName))} x {string.Join(", ", shots)}");
        }

        // ------------------------------------------------------------------ scene pieces

        static Light AddLight(string name, Transform parent, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            return l;
        }

        /// <summary>A low pedestal with a thin amber glow under its rim, inside a dark gradient dome (no floor
        /// edge or horizon line to see when the camera orbits).</summary>
        static Renderer BuildStage()
        {
            var stage = new GameObject("Stage").transform;
            Primitive(PrimitiveType.Cylinder, "Pedestal", stage, new Vector3(0f, -0.03f, 0f), new Vector3(1.3f, 0.03f, 1.3f),
                LitMaterial("Stage_Pedestal", new Color(0.15f, 0.155f, 0.17f), 0.42f), true);
            var glow = LitMaterial("Stage_Glow", Accent, 0f);
            glow.shader = Shader.Find("Universal Render Pipeline/Unlit"); // (an emissive Lit material came out black)
            glow.SetColor("_BaseColor", Accent * 0.75f);
            EditorUtility.SetDirty(glow);
            Primitive(PrimitiveType.Cylinder, "Pedestal Glow", stage, new Vector3(0f, -0.050f, 0f), new Vector3(1.312f, 0.006f, 1.312f), glow, false);
            return Primitive(PrimitiveType.Sphere, "Backdrop", stage, new Vector3(0f, 1f, 0f), Vector3.one * 70f, BackdropMaterial(), false);
        }

        static Renderer Primitive(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool shadows)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            if (type == PrimitiveType.Cylinder) go.GetComponent<MeshFilter>().sharedMesh = RoundCylinder(); // Unity's has 20 corners
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = shadows;
            return r;
        }

        /// <summary>Same size as Unity's cylinder (radius 0.5, height 2), round: 96 sides, a small bevel that catches the light.</summary>
        static Mesh RoundCylinder()
        {
            string path = $"{GeneratedDir}/Stage_Cylinder.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null) return mesh;
            const int n = 96;
            // profile from the rim of the bottom to the middle of the top (radius, height), each ring with its own flat normal
            var profile = new[]
            {
                (new Vector2(0.5f, -1f), new Vector2(0.5f, 0.86f), new Vector2(1f, 0f)),
                (new Vector2(0.5f, 0.86f), new Vector2(0.494f, 1f), new Vector2(0.72f, 0.70f)),
                (new Vector2(0.494f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f)),
            };
            var v = new System.Collections.Generic.List<Vector3>();
            var nrm = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();
            foreach (var (a, b, normal) in profile)
            {
                int start = v.Count;
                for (int i = 0; i <= n; i++)
                {
                    float t = i * Mathf.PI * 2f / n;
                    var d = new Vector3(Mathf.Cos(t), 0f, Mathf.Sin(t));
                    v.Add(d * a.x + Vector3.up * a.y);
                    v.Add(d * b.x + Vector3.up * b.y);
                    nrm.Add(d * normal.x + Vector3.up * normal.y);
                    nrm.Add(d * normal.x + Vector3.up * normal.y);
                }
                for (int i = 0; i < n; i++)
                {
                    int q = start + i * 2;
                    tris.AddRange(new[] { q, q + 1, q + 2, q + 2, q + 1, q + 3 });
                }
            }
            mesh = new Mesh { name = "Stage_Cylinder" };
            mesh.SetVertices(v);
            mesh.SetNormals(nrm);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static Material LitMaterial(string name, Color color, float smoothness)
        {
            string path = $"{GeneratedDir}/{name}.mat";
            AssetDatabase.DeleteAsset(path);
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0f);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>Inside of a big sphere: unlit vertical gradient, darkest straight up and down, a soft lighter band
        /// at eye level behind the character.</summary>
        static Material BackdropMaterial()
        {
            string texPath = $"{GeneratedDir}/Backdrop_Gradient.asset";
            AssetDatabase.DeleteAsset(texPath);
            var tex = new Texture2D(4, 256, TextureFormat.RGBA32, false)
            {
                name = "Backdrop_Gradient", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
            };
            var low = new Color(0.028f, 0.03f, 0.036f);
            var band = new Color(0.115f, 0.12f, 0.138f);
            var high = new Color(0.024f, 0.026f, 0.032f);
            for (int y = 0; y < tex.height; y++)
            {
                float v = y / (tex.height - 1f); // sphere uv: 0 bottom pole .. 1 top pole
                float k = Mathf.Exp(-Mathf.Pow((v - 0.52f) / 0.09f, 2f));
                var c = Color.Lerp(v < 0.52f ? low : high, band, k);
                for (int x = 0; x < tex.width; x++) tex.SetPixel(x, y, c);
            }
            tex.Apply();
            AssetDatabase.CreateAsset(tex, texPath);

            string matPath = $"{GeneratedDir}/Stage_Backdrop.mat";
            AssetDatabase.DeleteAsset(matPath);
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Cull", (float)CullMode.Front); // seen from inside
            AssetDatabase.CreateAsset(m, matPath);
            return m;
        }

        /// <summary>The preview renders' grading (CharacterPipeline.SetupStudio), saved as an asset so the scene keeps it. A touch more
        /// exposure than the previews: the stage around the character is dark, the previews' backdrop is mid gray.</summary>
        static VolumeProfile PostProfile()
        {
            string path = $"{GeneratedDir}/CreatorPost.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            var tm = AddOverride<Tonemapping>(profile);
            tm.mode.Override(TonemappingMode.Neutral);
            var ca = AddOverride<ColorAdjustments>(profile);
            ca.postExposure.Override(0.44f);
            ca.contrast.Override(3f);
            ca.saturation.Override(2f);
            var bloom = AddOverride<Bloom>(profile);
            bloom.intensity.Override(0.08f);
            bloom.threshold.Override(1.3f);
            var vignette = AddOverride<Vignette>(profile);
            vignette.intensity.Override(0.14f);
            vignette.smoothness.Override(0.45f);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        static T AddOverride<T>(VolumeProfile profile) where T : VolumeComponent
        {
            var c = profile.Add<T>(true);
            c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(c, profile); // components live inside the profile asset
            return c;
        }

        /// <summary>1920x1080 reference, scales with the screen (handheld 1280x800 up to 4K).</summary>
        static PanelSettings PanelSettingsAsset()
        {
            string path = $"{GeneratedDir}/CreatorPanelSettings.asset";
            var ps = AssetDatabase.LoadAssetAtPath<PanelSettings>(path);
            if (ps == null)
            {
                ps = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(ps, path);
            }
            ps.themeStyleSheet = Theme();
            ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1920, 1080);
            ps.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            ps.match = 0.5f;
            ps.sortingOrder = 0;
            ps.targetTexture = null;
            ps.clearColor = false;
            EditorUtility.SetDirty(ps);
            return ps;
        }

        /// <summary>Unity's default runtime theme (controls, fonts, dropdown menus); the creator's look is the USS on top.</summary>
        static ThemeStyleSheet Theme()
        {
            string path = UiDir + "CreatorTheme.tss";
            if (!File.Exists(path))
            {
                File.WriteAllText(path, "@import url(\"unity-theme://default\");\nVisualElement {}\n");
                AssetDatabase.ImportAsset(path);
            }
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(path);
            if (theme == null) Debug.LogWarning("[Creator] could not load " + path + ": controls will have no default styling");
            return theme;
        }

        [Serializable] class Manifest { public float height_m; }

        /// <summary>The body's standing height from its export manifest (copied next to the FBX by the pipeline).</summary>
        static float ManifestHeight(string body)
        {
            var ta = AssetDatabase.LoadAssetAtPath<TextAsset>($"{CharacterImportPostprocessor.Root}{body}/{body}_manifest.json");
            float h = ta != null ? JsonUtility.FromJson<Manifest>(ta.text.TrimStart('﻿')).height_m : 0f;
            return h > 1f && h < 2.5f ? h : 1.79f;
        }

        static void AddToBuildSettings(string path)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(s => s.path == path)) return;
            scenes.Insert(0, new EditorBuildSettingsScene(path, true)); // the creator opens first in a build
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
