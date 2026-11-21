#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // Graphics variant shots (opt in, play mode): fixed spots on one map in a live solo match, each drawn several ways in
    // the SAME frame, so lighting and grade choices compare without lamps, bots, snow or the clock moving between them.
    // GFX_MAP picks the map (DetroitNeighborhood, AfterParty or WhiteParty). The variants come from a text file
    // (GFX_VARIANTS, default Recordings/GraphicsUpgrade_2026-11-01/variants.txt), one per line: a name, then key=value
    // pairs (see ApplyVariant). Output: Recordings/GraphicsUpgrade_2026-11-01/<GFX_LABEL>/<map>/<spot>__<variant>.png.
    // Medium preset, Brightness 2.5 (the shipped defaults), party events held off.
    public sealed partial class ControllerMenuPlayTests
    {
        const string GraphicsUpgradeFolder = "GraphicsUpgrade_2026-11-01";
        static string GraphicsUpgradeRoot => Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings", GraphicsUpgradeFolder));

        sealed class GraphicsVariant
        {
            public string name;
            public readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public bool Has(string key) => values.ContainsKey(key);
            public float F(string key, float fallback) =>
                values.TryGetValue(key, out var v) && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : fallback;
            public Vector4 V(string key, Vector4 fallback)
            {
                if (!values.TryGetValue(key, out var v)) return fallback;
                var parts = v.Split(',');
                var result = fallback;
                for (int i = 0; i < Mathf.Min(4, parts.Length); i++)
                    if (float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var f)) result[i] = f;
                return result;
            }
            public Color C(string key, Color fallback) { var v = V(key, fallback); return new Color(v.x, v.y, v.z, fallback.a); }
        }

        static List<GraphicsVariant> ReadGraphicsVariants()
        {
            string path = Environment.GetEnvironmentVariable("GFX_VARIANTS") is { Length: > 0 } p ? p : Path.Combine(GraphicsUpgradeRoot, "variants.txt");
            var list = new List<GraphicsVariant>();
            if (File.Exists(path))
                foreach (var raw in File.ReadAllLines(path))
                {
                    string line = raw.Split('#')[0].Trim();
                    if (line.Length == 0) continue;
                    var parts = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    var variant = new GraphicsVariant { name = parts[0] };
                    foreach (var pair in parts.Skip(1))
                    {
                        int eq = pair.IndexOf('=');
                        if (eq > 0) variant.values[pair.Substring(0, eq)] = pair.Substring(eq + 1);
                    }
                    list.Add(variant);
                }
            if (list.Count == 0) list.Add(new GraphicsVariant { name = "base" });
            return list;
        }

        sealed class GraphicsVariantState
        {
            public readonly List<(Light light, float intensity, float shadow)> lights = new List<(Light, float, float)>();
            public Volume volume;
            public VolumeProfile profile;
            public MeshRenderer reflections;
            public MaterialPropertyBlock block;
            // Ambient occlusion settings a variant changed (ao.<Field>=value), put back after it.
            public readonly Dictionary<FieldInfo, object> aoWas = new Dictionary<FieldInfo, object>();
        }

        // Render pipeline keys (all optional): ao = 0|1 (ambient occlusion on the renderer), ao.<Field> = value (URP's internal
        // ambient occlusion settings by name: BlurQuality, Samples, Downsample, AOMethod, Source, Intensity...), msaa = 1|2|4,
        // aa = none|fxaa|smaa|taa (the shot camera's post AA; taa needs msaa=1), shadowres, cascades, shadowdist (the moon's
        // map), hardshadow = 1 (the moon's shadows unfiltered).
        static void ApplyPipelineVariant(GraphicsVariant v, GraphicsVariantState state)
        {
            var urp = (QualitySettings.renderPipeline ?? GraphicsSettings.currentRenderPipeline) as UniversalRenderPipelineAsset;
            if (urp == null) return;
            if (v.Has("msaa")) urp.msaaSampleCount = Mathf.RoundToInt(v.F("msaa", 1f));
            if (v.Has("shadowres")) urp.mainLightShadowmapResolution = Mathf.RoundToInt(v.F("shadowres", 1024f));
            if (v.Has("cascades")) urp.shadowCascadeCount = Mathf.RoundToInt(v.F("cascades", 2f));
            if (v.Has("shadowdist")) urp.shadowDistance = v.F("shadowdist", 32f);
            if (v.Has("hardshadow"))
                foreach (var (light, _, _) in state.lights)
                    if (light != null && light.type == LightType.Directional) light.shadows = LightShadows.Hard;
            if (urp.rendererDataList.Length == 0 || urp.rendererDataList[0] == null ||
                !urp.rendererDataList[0].TryGetRendererFeature(out ScreenSpaceAmbientOcclusion ao)) return;
            if (v.Has("ao")) ao.SetActive(v.F("ao", 1f) > 0f);
            var settings = typeof(ScreenSpaceAmbientOcclusion).GetField("m_Settings", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(ao);
            if (settings == null) return;
            foreach (var pair in v.values)
            {
                if (!pair.Key.StartsWith("ao.", StringComparison.OrdinalIgnoreCase)) continue;
                var field = settings.GetType().GetField(pair.Key.Substring(3), BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.IgnoreCase);
                if (field == null) { Debug.LogWarning("[GraphicsVariants] no ambient occlusion setting " + pair.Key); continue; }
                if (!state.aoWas.ContainsKey(field)) state.aoWas[field] = field.GetValue(settings);
                float f = float.Parse(pair.Value, CultureInfo.InvariantCulture);
                object value = field.FieldType.IsEnum ? Enum.ToObject(field.FieldType, (int)f)
                    : field.FieldType == typeof(bool) ? f > 0f : field.FieldType == typeof(int) ? (object)(int)f : f;
                field.SetValue(settings, value);
            }
        }

        static void RestorePipelineVariant(GraphicsVariantState state)
        {
            var urp = (QualitySettings.renderPipeline ?? GraphicsSettings.currentRenderPipeline) as UniversalRenderPipelineAsset;
            if (urp != null && urp.rendererDataList.Length > 0 && urp.rendererDataList[0] != null &&
                urp.rendererDataList[0].TryGetRendererFeature(out ScreenSpaceAmbientOcclusion ao) && state.aoWas.Count > 0)
            {
                var settings = typeof(ScreenSpaceAmbientOcclusion).GetField("m_Settings", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(ao);
                if (settings != null) foreach (var pair in state.aoWas) pair.Key.SetValue(settings, pair.Value);
            }
            state.aoWas.Clear();
            foreach (var (light, _, _) in state.lights)
                if (light != null && light.type == LightType.Directional && light.shadows == LightShadows.Hard) light.shadows = LightShadows.Soft;
            RuntimePlayerSettings.Apply();
        }

        static AntialiasingMode AntialiasingFor(GraphicsVariant v, AntialiasingMode fallback) =>
            !v.values.TryGetValue("aa", out var aa) ? fallback
            : aa.StartsWith("t", StringComparison.OrdinalIgnoreCase) ? AntialiasingMode.TemporalAntiAliasing
            : aa.StartsWith("s", StringComparison.OrdinalIgnoreCase) ? AntialiasingMode.SubpixelMorphologicalAntiAliasing
            : aa.StartsWith("f", StringComparison.OrdinalIgnoreCase) ? AntialiasingMode.FastApproximateAntialiasing : AntialiasingMode.None;

        // Grain: the mean absolute Laplacian of luma (fine pixel-to-pixel detail, noise included). Shimmer: the mean absolute
        // luma change when the view turns by a fraction of a pixel (aliased detail flips, smooth detail barely moves).
        static double Luma(Color32 p) => .2126 * p.r + .7152 * p.g + .0722 * p.b;

        static double GrainOf(Color32[] px, int w, int h)
        {
            double sum = 0;
            for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                {
                    int i = y * w + x;
                    sum += Math.Abs(4 * Luma(px[i]) - Luma(px[i - 1]) - Luma(px[i + 1]) - Luma(px[i - w]) - Luma(px[i + w]));
                }
            return sum / ((w - 2) * (h - 2));
        }

        static double ShimmerOf(Color32[] a, Color32[] b)
        {
            double sum = 0;
            for (int i = 0; i < a.Length; i++) sum += Math.Abs(Luma(a[i]) - Luma(b[i]));
            return sum / a.Length;
        }

        // Keys (all optional; a variant with none is the game as it is):
        //  ambient, scaled after the game's own values (outdoors; "in"-prefixed keys indoors): sky, eq, ground, insky, ineq, inground
        //  ambient, replaced (authored, before Brightness; outdoors): skyc, eqc, groundc = r,g,b
        //  fog: fog, infog (density x), fogc (colour x), fogcol = r,g,b (outdoor colour); refl, inrefl (reflection intensity x)
        //  lights: moon (x), moonshadow (strength), lamps (street lamps x), glows (other outdoor fixtures x), practicals (all other lights x)
        //  wet road reflections: wet = 0 hides them; wetint, wetrough, wetpatch, wetstretch set the material's values
        //  grade: exposure, contrast, saturation, hue, filter = r,g,b; tonemap = aces|neutral|none; temp, tint;
        //         splits, splith = r,g,b; splitbal; smhs, smhm, smhh = r,g,b,w; smhrange = s0,s1,h0,h1; lift, gamma, gain = r,g,b,w;
        //         bloom, bloomth, bloomsc; vig
        static void ApplyGraphicsVariant(GraphicsVariant v, GraphicsVariantState state)
        {
            GameplayBrightness.Apply();
            float inside = GameplayBrightness.Indoor.HasValue ? Mathf.Clamp01(GameplayBrightness.IndoorWeight) : 0f;
            float gain = RuntimePlayerSettings.Data.brightness * GameplayBrightness.Dimmer;
            float K(string outKey, string inKey) => Mathf.Lerp(v.F(outKey, 1f), v.F(inKey, 1f), inside);
            Color Replace(string key, Color now) => v.Has(key) ? Color.Lerp(v.C(key, now) * gain, now, inside) : now;
            RenderSettings.ambientSkyColor = Replace("skyc", RenderSettings.ambientSkyColor) * K("sky", "insky");
            RenderSettings.ambientEquatorColor = Replace("eqc", RenderSettings.ambientEquatorColor) * K("eq", "ineq");
            RenderSettings.ambientGroundColor = Replace("groundc", RenderSettings.ambientGroundColor) * K("ground", "inground");
            RenderSettings.reflectionIntensity = Mathf.Clamp01(RenderSettings.reflectionIntensity * K("refl", "inrefl"));
            RenderSettings.fogDensity *= K("fog", "infog");
            if (v.Has("fogcol")) RenderSettings.fogColor = Color.Lerp(v.C("fogcol", RenderSettings.fogColor), RenderSettings.fogColor, inside);
            RenderSettings.fogColor *= Mathf.Lerp(v.F("fogc", 1f), 1f, inside);
            DynamicGI.UpdateEnvironment();

            foreach (var (light, intensity, shadow) in state.lights)
            {
                if (light == null) continue;
                float k;
                if (light.type == LightType.Directional)
                {
                    k = v.F("moon", 1f);
                    light.shadowStrength = v.Has("moonshadow") ? v.F("moonshadow", shadow) : shadow;
                }
                else if (light.name.IndexOf("Light source", StringComparison.OrdinalIgnoreCase) >= 0) k = v.F("lamps", 1f);
                else if (NightLightingRules.GlowFor(light.name) != null) k = v.F("glows", 1f);
                else k = v.F("practicals", 1f);
                light.intensity = intensity * k;
            }

            if (state.reflections != null)
            {
                state.reflections.enabled = v.F("wet", 1f) > 0f;
                state.block ??= new MaterialPropertyBlock();
                state.block.Clear();
                var material = state.reflections.sharedMaterial;
                if (material != null)
                {
                    state.block.SetFloat("_Intensity", v.F("wetint", material.GetFloat("_Intensity")));
                    state.block.SetFloat("_Roughness", v.F("wetrough", material.GetFloat("_Roughness")));
                    state.block.SetFloat("_Patches", v.F("wetpatch", material.GetFloat("_Patches")));
                    state.block.SetFloat("_Stretch", v.F("wetstretch", material.GetFloat("_Stretch")));
                    state.reflections.SetPropertyBlock(state.block);
                }
            }

            DestroyVariantProfile(state);
            var profile = state.profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Graphics variant " + v.name;
            if (v.Has("exposure") || v.Has("contrast") || v.Has("saturation") || v.Has("hue") || v.Has("filter"))
            {
                var c = profile.Add<ColorAdjustments>();
                if (v.Has("exposure")) c.postExposure.Override(v.F("exposure", 0f));
                if (v.Has("contrast")) c.contrast.Override(v.F("contrast", 0f));
                if (v.Has("saturation")) c.saturation.Override(v.F("saturation", 0f));
                if (v.Has("hue")) c.hueShift.Override(v.F("hue", 0f));
                if (v.Has("filter")) c.colorFilter.Override(v.C("filter", Color.white));
            }
            if (v.values.TryGetValue("tonemap", out var tone))
            {
                var t = profile.Add<Tonemapping>();
                t.mode.Override(tone.StartsWith("n", StringComparison.OrdinalIgnoreCase) ? TonemappingMode.Neutral
                    : tone.StartsWith("a", StringComparison.OrdinalIgnoreCase) ? TonemappingMode.ACES : TonemappingMode.None);
            }
            if (v.Has("temp") || v.Has("tint"))
            {
                var w = profile.Add<WhiteBalance>();
                if (v.Has("temp")) w.temperature.Override(v.F("temp", 0f));
                if (v.Has("tint")) w.tint.Override(v.F("tint", 0f));
            }
            if (v.Has("splits") || v.Has("splith") || v.Has("splitbal"))
            {
                var s = profile.Add<SplitToning>();
                if (v.Has("splits")) s.shadows.Override(v.C("splits", Color.grey));
                if (v.Has("splith")) s.highlights.Override(v.C("splith", Color.grey));
                if (v.Has("splitbal")) s.balance.Override(v.F("splitbal", 0f));
            }
            if (v.Has("smhs") || v.Has("smhm") || v.Has("smhh") || v.Has("smhrange"))
            {
                var m = profile.Add<ShadowsMidtonesHighlights>();
                var neutral = new Vector4(1f, 1f, 1f, 0f);
                if (v.Has("smhs")) m.shadows.Override(v.V("smhs", neutral));
                if (v.Has("smhm")) m.midtones.Override(v.V("smhm", neutral));
                if (v.Has("smhh")) m.highlights.Override(v.V("smhh", neutral));
                if (v.Has("smhrange"))
                {
                    var r = v.V("smhrange", new Vector4(0f, .3f, .55f, 1f));
                    m.shadowsStart.Override(r.x); m.shadowsEnd.Override(r.y); m.highlightsStart.Override(r.z); m.highlightsEnd.Override(r.w);
                }
            }
            if (v.Has("lift") || v.Has("gamma") || v.Has("gain"))
            {
                var l = profile.Add<LiftGammaGain>();
                var neutral = new Vector4(1f, 1f, 1f, 0f);
                if (v.Has("lift")) l.lift.Override(v.V("lift", neutral));
                if (v.Has("gamma")) l.gamma.Override(v.V("gamma", neutral));
                if (v.Has("gain")) l.gain.Override(v.V("gain", neutral));
            }
            if (v.Has("bloom") || v.Has("bloomth") || v.Has("bloomsc"))
            {
                var b = profile.Add<Bloom>();
                if (v.Has("bloom")) b.intensity.Override(v.F("bloom", 0f));
                if (v.Has("bloomth")) b.threshold.Override(v.F("bloomth", 1f));
                if (v.Has("bloomsc")) b.scatter.Override(v.F("bloomsc", .7f));
            }
            if (v.Has("vig")) profile.Add<Vignette>().intensity.Override(v.F("vig", 0f));
            // grade=N: the Color grade look N (ColorGradeLooks), as the player's setting would lay it over the map.
            if (v.Has("grade")) ColorGradeLooks.AddTo(profile, Mathf.RoundToInt(v.F("grade", 0f)));
            state.volume.sharedProfile = profile;
            state.volume.weight = profile.components.Count > 0 ? 1f : 0f;
        }

        static void DestroyVariantProfile(GraphicsVariantState state)
        {
            if (state.profile == null) return;
            if (state.volume != null && state.volume.sharedProfile == state.profile) state.volume.sharedProfile = null;
            foreach (var component in state.profile.components) if (component != null) Object.DestroyImmediate(component);
            Object.DestroyImmediate(state.profile);
            state.profile = null;
        }

        static void RestoreGraphicsVariant(GraphicsVariantState state)
        {
            foreach (var (light, intensity, shadow) in state.lights)
                if (light != null) { light.intensity = intensity; light.shadowStrength = shadow; }
            if (state.reflections != null) { state.reflections.enabled = true; state.reflections.SetPropertyBlock(null); }
            state.volume.weight = 0f;
            GameplayBrightness.Apply();
        }

        // One spot drawn once per variant in the same frame. With a player, the local player stands 3.4 m down the view
        // (a third-person framing), facing away.
        static IEnumerator GraphicsVariantSpot(string map, string spot, Vector3 eye, Vector3 target, float fov, bool withPlayer,
            List<GraphicsVariant> variants, GraphicsVariantState state, string folder, StringBuilder log)
        {
            var main = Camera.main;
            if (withPlayer && NetworkPlayerCharacter.LocalPlayer is NetworkPlayerCharacter me)
            {
                var flat = Vector3.ProjectOnPlane(target - eye, Vector3.up).normalized;
                var feet = eye + flat * 3.4f;
                if (Physics.Raycast(feet + Vector3.up * .5f, Vector3.down, out var ground, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    feet = ground.point + Vector3.up * .05f;
                me.TeleportServer(feet, Quaternion.LookRotation(flat).eulerAngles.y);
            }
            var go = new GameObject("Graphics variant camera");
            var cam = go.AddComponent<Camera>();
            cam.enabled = false; cam.allowHDR = true; cam.fieldOfView = fov; cam.nearClipPlane = .05f;
            cam.farClipPlane = main ? main.farClipPlane : 400f;
            if (main) { cam.cullingMask = main.cullingMask; cam.clearFlags = main.clearFlags; cam.backgroundColor = main.backgroundColor; }
            go.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            if (main && main.TryGetComponent(out UniversalAdditionalCameraData mainData))
            {
                data.antialiasing = mainData.antialiasing; data.antialiasingQuality = mainData.antialiasingQuality;
                data.volumeLayerMask = mainData.volumeLayerMask;
            }
            var director = NightLightingDirector.Instance;
            if (director) director.viewOverride = go.transform;
            float settle = Time.realtimeSinceStartup + 1.6f;
            while (Time.realtimeSinceStartup < settle) yield return null;
            // The far plane follows the mist (the director sets it on the main camera).
            if (main) cam.farClipPlane = main.farClipPlane;

            var shooter = Object.FindAnyObjectByType<LightingShooter>() ?? new GameObject("Lighting shooter").AddComponent<LightingShooter>();
            shooter.done = false;
            // GFX_SIZE = WxH (default the review size); GFX_JITTER = pixels the view turns for the shimmer figure (0 = none).
            int width = ShotWidth, height = ShotHeight;
            if (Environment.GetEnvironmentVariable("GFX_SIZE") is { Length: > 0 } size && size.Split('x') is { Length: 2 } wh &&
                int.TryParse(wh[0], out int sw) && int.TryParse(wh[1], out int sh)) { width = sw; height = sh; }
            float jitter = float.TryParse(Environment.GetEnvironmentVariable("GFX_JITTER"), NumberStyles.Float, CultureInfo.InvariantCulture, out var j) ? j : 0f;
            var baseAa = data.antialiasing;
            var pose = go.transform.rotation;
            shooter.pending = () =>
            {
                var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
                var previous = RenderTexture.active;
                RenderTexture rt = null;
                try
                {
                    var line = new StringBuilder($"{map} {spot} indoors {(director ? director.IndoorWeight : 0f):F2}:");
                    foreach (var variant in variants)
                    {
                        ApplyGraphicsVariant(variant, state);
                        ApplyPipelineVariant(variant, state);
                        data.antialiasing = AntialiasingFor(variant, baseAa);
                        var urp = (QualitySettings.renderPipeline ?? GraphicsSettings.currentRenderPipeline) as UniversalRenderPipelineAsset;
                        rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = urp ? Mathf.Max(1, urp.msaaSampleCount) : 1 };
                        cam.targetTexture = rt;
                        // Temporal AA needs a history to settle on.
                        int renders = data.antialiasing == AntialiasingMode.TemporalAntiAliasing ? 12 : 2;
                        Color32[] Shoot(Quaternion rotation)
                        {
                            go.transform.rotation = rotation;
                            for (int r = 0; r < renders; r++) cam.Render();
                            RenderTexture.active = rt; texture.ReadPixels(new Rect(0, 0, width, height), 0, 0); texture.Apply();
                            RenderTexture.active = previous;
                            return texture.GetPixels32();
                        }
                        Color32[] shifted = null;
                        if (jitter > 0f)
                        {
                            float degrees = jitter * fov / height;
                            shifted = Shoot(pose * Quaternion.Euler(0f, degrees, 0f));
                        }
                        var px = Shoot(pose);
                        File.WriteAllBytes(Path.Combine(folder, $"{spot}__{variant.name}.png"), texture.EncodeToPNG());
                        double sum = 0; foreach (var p in px) sum += Luma(p);
                        line.Append($" {variant.name} {sum / (width * height):F1}");
                        line.Append($" grain {GrainOf(px, width, height):F2}");
                        if (shifted != null) line.Append($" shimmer {ShimmerOf(px, shifted):F2}");
                        line.Append(';');
                        cam.targetTexture = null; rt.Release(); Object.Destroy(rt); rt = null;
                        data.antialiasing = baseAa;
                        RestorePipelineVariant(state);
                        RestoreGraphicsVariant(state);
                    }
                    log.AppendLine(line.ToString());
                    Debug.Log("[GraphicsVariants] " + line);
                }
                finally
                {
                    data.antialiasing = baseAa;
                    RestorePipelineVariant(state);
                    RestoreGraphicsVariant(state);
                    RenderTexture.active = previous; cam.targetTexture = null;
                    Object.Destroy(texture);
                    if (rt != null) { rt.Release(); Object.Destroy(rt); }
                }
            };
            float until = Time.realtimeSinceStartup + 30f;
            while (!shooter.done && Time.realtimeSinceStartup < until) yield return null;
            if (director) director.viewOverride = null;
            Object.Destroy(go);
        }

        static (string spot, Vector3 eye, Vector3 target, float fov, bool player)[] GraphicsVariantSpots(string map, Vector3 spawn, float spawnYaw)
        {
            var spots = new List<(string, Vector3, Vector3, float, bool)>();
            // Where the local player started, from behind the shoulder (the first thing a player sees).
            var facing = Quaternion.Euler(0f, spawnYaw, 0f) * Vector3.forward;
            spots.Add(("x00_spawn_tp", spawn + Vector3.up * 2.1f - facing * 3.4f, spawn + facing * 8f + Vector3.up * 1.1f, 62f, true));
            if (map == AfterPartyLayout.Scene)
            {
                spots.Add(("a01_hexleaf_ave_tp", new Vector3(-45f, 2.1f, -2.5f), new Vector3(-30f, 1.2f, -1.5f), 62f, true));
                spots.Add(("a02_hexleaf_ave_west", new Vector3(-45f, 1.8f, -2.5f), new Vector3(10f, 2f, 3f), 66f, false));
                spots.Add(("a03_hexleaf_sales_floor", AfterPartyLayout.Dispensary(-4.5f, 1.65f, -9f), AfterPartyLayout.Dispensary(-20f, 1.2f, -8f), 70f, false));
                spots.Add(("a04_freak_st", new Vector3(1.5f, 1.8f, -9f), new Vector3(-2f, 1.5f, -45f), 66f, false));
                spots.Add(("a05_house_interior", new Vector3(-17.2f, 2.1f, -16.8f), new Vector3(-23.5f, 1.5f, -20.5f), 72f, false));
                spots.Add(("a06_party_lot", new Vector3(4f, 2.2f, 14f), new Vector3(4f, 2.5f, 50f), 66f, false));
                spots.Add(("a07_garden", new Vector3(-40f, 2f, -14f), new Vector3(-54f, 1f, -38f), 66f, false));
                spots.Add(("a08_ranch_fronts", new Vector3(4f, 1.8f, -24f), new Vector3(-16f, 2.5f, -36f), 66f, false));
                spots.Add(("a09_billboard", new Vector3(1.5f, 1.8f, -30f), new Vector3(-8f, 6f, 12f), 66f, false));
            }
            else if (map == WhitePartyLayout.Scene)
            {
                // The White Party phone probe's views (feet, yaw, pitch), framed from behind the shoulder.
                foreach (var (name, feet, yaw, pitch) in new (string, Vector3, float, float)[]
                {
                    ("w01_street", new Vector3(-52f, .12f, -2.5f), 80f, 4f),
                    ("w02_streetlight", new Vector3(-48f, .12f, 1.5f), 330f, 14f),
                    ("w03_townhouse", new Vector3(35f, .12f, -1.5f), 0f, 12f),
                    ("w04_crossing", new Vector3(-8f, .12f, -8f), 45f, 6f),
                    ("w05_park", new Vector3(20f, .15f, -16f), 140f, 4f),
                    ("w06_lamplight", new Vector3(-38f, .12f, -4.5f), 292f, -4f),
                    ("w07_townhouse_inside", new Vector3(35f, 1.0f, 22f), 90f, 0f),
                })
                {
                    var look = Quaternion.Euler(pitch * .5f, yaw, 0f) * Vector3.forward;
                    var flat = Vector3.ProjectOnPlane(look, Vector3.up).normalized;
                    var eye = feet + Vector3.up * 2.1f - flat * 3.4f;
                    spots.Add((name, eye, eye + look * 12f + Vector3.down * .9f, 62f, true));
                }
            }
            else if ((map == FreakwoodHillsLayout.Scene || map == CristalLakeLayout.Scene) && MapLandmarks.For(map) is MapLandmarks.Map landmarks && landmarks.places != null)
            {
                // Each named place seen from 9 m out on the side toward the map's middle, at head height (for the Color
                // grade looks, 18 Nov 2026: these maps had no fixed spots).
                int n = 1;
                foreach (var (label, at) in landmarks.places.Take(6))
                {
                    Vector3 toMiddle = new Vector3(-at.x, 0f, -at.z);
                    toMiddle = toMiddle.sqrMagnitude > 1f ? toMiddle.normalized : Vector3.back;
                    Vector3 eye = at + toMiddle * 9f;
                    if (UnityEngine.AI.NavMesh.SamplePosition(eye, out var ground, 6f, UnityEngine.AI.NavMesh.AllAreas)) eye = ground.position;
                    eye += Vector3.up * 2f;
                    string name = $"p{n++:00}_{new string(label.ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray())}";
                    spots.Add((name, eye, at + Vector3.up * 1.2f, 66f, false));
                }
            }
            else
            {
                spots.Add(("d01_street_north_tp", new Vector3(0f, 2.15f, -17.5f), new Vector3(0f, 1.3f, 0f), 62f, true));
                spots.Add(("d02_street_north", new Vector3(0f, 1.7f, -14f), new Vector3(0f, 1.3f, 12f), 66f, false));
                spots.Add(("d03_street_east", new Vector3(-24f, 1.7f, -8f), new Vector3(10f, 1.2f, -6f), 66f, false));
                spots.Add(("d04_street_west_tp", new Vector3(24f, 2.15f, -2f), new Vector3(8f, 1.2f, -3f), 62f, true));
                if (BoundsOf("Home 02 interior finish") is Bounds b)
                {
                    Vector3 c = b.center; float floor = b.min.y;
                    Vector3 toStreet = new Vector3(-c.x, 0f, -c.z).normalized;
                    toStreet = Mathf.Abs(toStreet.x) > Mathf.Abs(toStreet.z) ? new Vector3(Mathf.Sign(toStreet.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(toStreet.z));
                    Vector3 outside = c + toStreet * (Mathf.Max(b.extents.x, b.extents.z) + 9f); outside.y = floor + 2.2f;
                    spots.Add(("d05_home02_exterior", outside + Vector3.Cross(toStreet, Vector3.up) * 5f, new Vector3(c.x, floor + 2f, c.z), 64f, false));
                    if (OpenViewInside(b, floor) is (Vector3, Vector3) view) spots.Add(("d06_home02_interior", view.Item1, view.Item2, 74f, false));
                }
                Func<float, float, float, Vector3> r = ExpansionRestaurant.Local, s = ExpansionStore.Local;
                spots.Add(("d07_restaurant_exterior", new Vector3(50.5f, 2.2f, 5f), r(-1f, 0f, 1.6f), 62f, false));
                spots.Add(("d08_restaurant_dining", r(-6.5f, -1.2f, 1.65f), r(1.5f, -11f, 1.1f), 70f, false));
                spots.Add(("d09_store_sales_floor", s(13.5f, 2.5f, 1.75f), s(-8f, 18f, 1.2f), 72f, false));
                var m = GameObject.Find(ExpansionMansion.RootName)?.transform;
                if (m != null)
                {
                    spots.Add(("d10_mansion_forecourt", new Vector3(14f, 2.4f, 70.5f), m.TransformPoint(new Vector3(-30f, 0f, 24f)), 66f, false));
                    spots.Add(("d11_mansion_foyer", m.TransformPoint(new Vector3(-14.5f, -1.95f, 33f)), m.TransformPoint(new Vector3(-40f, -2.4f, 18f)), 72f, false));
                }
                spots.Add(("d12_mansion_from_drive", new Vector3(14f, 3f, 55f), new Vector3(-10f, 3f, 100f), 62f, false));
            }
            return spots.ToArray();
        }

        [UnityTest, Explicit, Timeout(1800000)]
        public IEnumerator GraphicsVariantShots()
        {
            string map = Environment.GetEnvironmentVariable("GFX_MAP") is { Length: > 0 } m ? m : "DetroitNeighborhood";
            string label = Environment.GetEnvironmentVariable("GFX_LABEL") is { Length: > 0 } l ? l : "variants";
            string only = Environment.GetEnvironmentVariable("GFX_SPOTS") ?? "";
            var variants = ReadGraphicsVariants();
            string folder = Path.Combine(GraphicsUpgradeRoot, label, map);
            Directory.CreateDirectory(folder);

            var settings = RuntimePlayerSettings.Data;
            string settingsWere = JsonUtility.ToJson(settings);
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync(map, SoloRole.Survivor, SoloDifficulty.Normal, 3, 18793);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Solo scene did not load", 240);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 150);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(MatchStateNetwork).GetField("_nextEventIn", flags)?.SetValue(match, float.MaxValue);
            typeof(MatchStateNetwork).GetMethod("EndPartyEventServer", flags)?.Invoke(match, null);
            var everyone = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).ToList();
            foreach (var hunter in everyone.Where(c => c.Role.Value == PlayerRole.Hunter))
            {
                if (hunter.TryGetComponent(out HunterBotController ai)) ai.enabled = false;
                hunter.TeleportServer(new Vector3(-200f, -50f, -200f), 0f);
            }
            foreach (var bot in everyone.Where(c => c.IsBot.Value && c.Role.Value == PlayerRole.Survivor))
                if (bot.TryGetComponent(out SurvivorTactics tactics)) tactics.enabled = false;
            var self = NetworkPlayerCharacter.LocalPlayer;
            Vector3 spawn = self.transform.position; float spawnYaw = self.transform.eulerAngles.y;

            settings.SetPreset(PlayerSettingsData.MediumPreset);
            settings.brightness = 2.5f;
            settings.colorGrade = 0;   // the variants' own grade only (grade=N lays a look on)
            RuntimePlayerSettings.Apply();
            yield return GameSeconds(2f);

            var state = new GraphicsVariantState();
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                state.lights.Add((light, light.intensity, light.shadowStrength));
            var night = NightLightingDirector.Instance;
            state.reflections = night ? night.transform.Find("Lamp reflections")?.GetComponent<MeshRenderer>() : null;
            var volumeObject = new GameObject("Graphics variant volume");
            int volumeLayer = 0;
            if (Camera.main && Camera.main.TryGetComponent(out UniversalAdditionalCameraData mainCameraData))
                for (int i = 0; i < 32; i++) if ((mainCameraData.volumeLayerMask.value & (1 << i)) != 0) { volumeLayer = i; break; }
            volumeObject.layer = volumeLayer;
            state.volume = volumeObject.AddComponent<Volume>();
            state.volume.isGlobal = true; state.volume.priority = 900f; state.volume.weight = 0f;

            var log = new StringBuilder();
            var moon = state.lights.Select(x => x.light).FirstOrDefault(x => x && x.type == LightType.Directional && x.isActiveAndEnabled);
            log.AppendLine($"== {map} {label} {DateTime.Now:yyyy-MM-dd HH:mm}; variants {string.Join(", ", variants.Select(x => x.name))}");
            log.AppendLine($"ambient sky {RenderSettings.ambientSkyColor} eq {RenderSettings.ambientEquatorColor} ground {RenderSettings.ambientGroundColor}; " +
                $"fog {RenderSettings.fogColor} {RenderSettings.fogDensity}; refl {RenderSettings.reflectionIntensity:F2}; " +
                (moon ? $"moon {moon.intensity:F2} {moon.color} shadow {moon.shadowStrength:F2} pitch {moon.transform.eulerAngles.x:F0}" : "no moon") +
                (night ? $"; {night.HaloCount} halos, {night.ShaftCount} shafts, {night.ReflectionCount} reflections" : "; no night director"));
            if (night) foreach (var line in night.ReflectionSurvey) log.AppendLine("  reflection: " + line);
            try
            {
                foreach (var (spot, eye, target, fov, player) in GraphicsVariantSpots(map, spawn, spawnYaw))
                {
                    if (only.Length > 0 && !only.Split(',').Any(x => spot.StartsWith(x.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                    yield return GraphicsVariantSpot(map, spot, eye, target, fov, player, variants, state, folder, log);
                }
            }
            finally
            {
                RestoreGraphicsVariant(state);
                DestroyVariantProfile(state);
                Object.Destroy(volumeObject);
                JsonUtility.FromJsonOverwrite(settingsWere, settings);
                RuntimePlayerSettings.Apply();
                File.AppendAllText(Path.Combine(GraphicsUpgradeRoot, label, "log.txt"), log.ToString());
            }
        }
    }
}
#endif
