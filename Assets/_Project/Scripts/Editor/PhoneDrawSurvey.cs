#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // Opt-in: where a phone's draw calls and triangles go, per map and view. A solo match on PHONE_SURVEY_MAP
    // (DetroitNeighborhood, AfterParty or WhiteParty) at the phone tier's Medium (run Unity with PH_EMULATE_PHONE=1).
    // For each view: draws and triangles (also with no shadows), then the renderers actually drawn (Renderer.isVisible,
    // with only the survey camera on), split into seen by the camera and drawn only into the moon's shadow map, and
    // grouped by scene root, by size x distance, and by mesh. Output: Recordings/PhonePerf_2026-11-02/survey.txt
    // (PHONE_COUNT_LABEL names the run).
    public sealed partial class ControllerMenuPlayTests
    {
        static (string name, Vector3 eye, Quaternion look)[] SurveyViews(string map)
        {
            static Quaternion At(Vector3 eye, Vector3 target) => Quaternion.LookRotation(target - eye);
            static Quaternion Yaw(float yaw, float pitch) => Quaternion.Euler(pitch, yaw, 0f);
            if (map == AfterPartyLayout.Scene)
                return new[]
                {
                    ("hexleaf ave", new Vector3(-45f, 1.8f, -2.5f), At(new Vector3(-45f, 1.8f, -2.5f), new Vector3(10f, 2f, 3f))),
                    ("sales floor", AfterPartyLayout.Dispensary(-4.5f, 1.65f, -9f), At(AfterPartyLayout.Dispensary(-4.5f, 1.65f, -9f), AfterPartyLayout.Dispensary(-20f, 1.2f, -8f))),
                    ("freak st", new Vector3(1.5f, 1.8f, -9f), At(new Vector3(1.5f, 1.8f, -9f), new Vector3(-2f, 1.5f, -45f))),
                    ("house inside", new Vector3(-17.2f, 2.1f, -16.8f), At(new Vector3(-17.2f, 2.1f, -16.8f), new Vector3(-23.5f, 1.5f, -20.5f))),
                    ("party lot", new Vector3(4f, 2.2f, 14f), At(new Vector3(4f, 2.2f, 14f), new Vector3(4f, 2.5f, 50f))),
                    ("garden", new Vector3(-40f, 2f, -14f), At(new Vector3(-40f, 2f, -14f), new Vector3(-54f, 1f, -38f))),
                    ("ranch fronts", new Vector3(4f, 1.8f, -24f), At(new Vector3(4f, 1.8f, -24f), new Vector3(-16f, 2.5f, -36f))),
                };
            if (map == HangoutWorldLayout.Scene) return OpenWorldSurveyViews();
            if (map == FreakwoodHillsLayout.Scene)
            {
                Vector3 C(float x, float y, float z) => FreakwoodHillsLayout.Chateau(x, y, z);
                return new[]
                {
                    ("pool garden", new Vector3(-22f, 2.6f, -10.5f), At(new Vector3(-22f, 2.6f, -10.5f), new Vector3(6f, 9f, 44f))),
                    ("walk of fame", new Vector3(26f, 1.8f, -22f), At(new Vector3(26f, 1.8f, -22f), new Vector3(30f, 6f, 40f))),
                    ("motor court", new Vector3(-1f, 1.8f, 62f), At(new Vector3(-1f, 1.8f, 62f), new Vector3(-12f, 3f, 69f))),
                    ("grand hall", C(0f, 2.9f, -1.2f), At(C(0f, 2.9f, -1.2f), C(0f, 5f, 16f))),
                    ("palm dr", new Vector3(-12f, 1.8f, -79f), At(new Vector3(-12f, 1.8f, -79f), new Vector3(-12f, 4f, -40f))),
                    ("party tent", new Vector3(8f, 1.8f, -19f), At(new Vector3(8f, 1.8f, -19f), new Vector3(8f, 2f, -42f))),
                    ("bel air ln", new Vector3(-50f, 1.8f, -3f), At(new Vector3(-50f, 1.8f, -3f), new Vector3(-64f, 4f, 22f))),
                };
            }
            if (map == "WhiteParty")
                return new[]
                {
                    ("street", new Vector3(-52f, 1.8f, -2.5f), Yaw(80f, 3f)),
                    ("streetlight", new Vector3(-48f, 1.8f, 1.5f), Yaw(330f, 0f)),
                    ("townhouse", new Vector3(35f, 1.8f, -1.5f), Yaw(0f, 0f)),
                    ("crossing", new Vector3(-8f, 1.8f, -8f), Yaw(45f, 3f)),
                    ("park", new Vector3(20f, 1.8f, -16f), Yaw(140f, 3f)),
                    ("lamplight", new Vector3(-38f, 1.8f, -4.5f), Yaw(292f, 3f)),
                    ("townhouse inside", new Vector3(35f, 2.6f, 22f), Yaw(90f, 0f)),
                };
            return new[]
            {
                ("street", new Vector3(-24f, 1.7f, -2.5f), Yaw(90f, 4f)),
                ("front yard", new Vector3(0f, 1.7f, -14f), Yaw(0f, 3f)),
                ("back alley", new Vector3(-30f, 1.7f, -41.5f), Yaw(90f, 3f)),
                ("family home", new Vector3(-32.2f, 1.7f, -24.9f), Yaw(90f, 0f)),
                ("Combover dining", new Vector3(62.2f, 1.7f, 16.5f), Yaw(90f, 0f)),
                ("Wal-Debt floor", new Vector3(63.5f, 1.8f, -43.5f), Yaw(45f, 0f)),
                ("estate drive", new Vector3(14f, 1.8f, 55f), Yaw(340f, 0f)),
                ("mansion foyer", new Vector3(21f, 1.9f, 89.5f), Yaw(0f, 0f)),
                ("mansion gallery", new Vector3(8f, 6.9f, 112.5f), Yaw(270f, 0f)),
                ("club", new Vector3(0f, -4f, 150f), Yaw(0f, 0f)),
            };
        }

        static readonly float[] SurveySizes = { .5f, 1f, 2f, 5f, 15f, float.MaxValue };
        static readonly float[] SurveyDistances = { 10f, 25f, 50f, 80f, float.MaxValue };

        static string SurveyRoot(Renderer r)
        {
            var root = r.transform.root;
            string name = root.name;
            // The big generated roots get their first child too, which names the pass that made the piece.
            if (r.transform != root && root.childCount > 0)
            {
                var t = r.transform; while (t.parent != root) t = t.parent;
                if (t != r.transform) name += " / " + t.name;
            }
            if (r is SkinnedMeshRenderer) name = "[skinned] " + name;
            else if (r is ParticleSystemRenderer) name = "[particles] " + name;
            else if (!(r is MeshRenderer)) name = $"[{r.GetType().Name}] " + name;
            return name.Length > 70 ? name.Substring(0, 70) : name;
        }

        static readonly Dictionary<Mesh, long> SurveyTriangleCache = new Dictionary<Mesh, long>();
        static long SurveyTriangles(Renderer r)
        {
            Mesh mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null;
            if (!mesh) return 0;
            if (SurveyTriangleCache.TryGetValue(mesh, out long t)) return t;
            t = 0;
            for (int i = 0; i < mesh.subMeshCount; i++) t += (long)mesh.GetIndexCount(i) / 3;
            SurveyTriangleCache[mesh] = t;
            return t;
        }

        static string SurveyMeshName(Renderer r)
        {
            Mesh mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null;
            return mesh ? mesh.name : r.GetType().Name;
        }

        // Share of pixels (percent) that differ by more than 8/255 in any channel, and the largest difference.
        static float FaintDiffer(Texture2D a, Texture2D b, out int largest)
        {
            var pa = a.GetPixels32(); var pb = b.GetPixels32();
            int n = 0; largest = 0;
            for (int i = 0; i < pa.Length; i++)
            {
                int d = Mathf.Max(Mathf.Abs(pa[i].r - pb[i].r), Mathf.Max(Mathf.Abs(pa[i].g - pb[i].g), Mathf.Abs(pa[i].b - pb[i].b)));
                if (d > largest) largest = d;
                if (d > 8) n++;
            }
            return 100f * n / pa.Length;
        }

        static IEnumerator<object> NextFrames(int n)
        {
            int start = Time.frameCount;
            while (Time.frameCount < start + n) yield return null;
        }

        [UnityTest, Explicit, NUnit.Framework.Timeout(1800000)]
        public System.Collections.IEnumerator PhoneDrawSurvey()
        {
            string map = System.Environment.GetEnvironmentVariable("PHONE_SURVEY_MAP") is { Length: > 0 } m ? m : "DetroitNeighborhood";
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            // The open world is only ever a hangout (no match to play there): host it as one.
            var start = map == HangoutWorldLayout.Scene
                ? SessionController.Instance.StartLocalHostAsync("127.0.0.1", 18829, map, hangout: true)
                : SessionController.Instance.StartSoloAsync(map, SoloRole.Survivor, SoloDifficulty.Normal, 3, 18811);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Solo scene did not load", 300);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 90);
            foreach (var c in Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsInactive.Exclude))
                if (c.Role.Value == PlayerRole.Hunter && c.TryGetComponent<HunterBotController>(out var bot)) bot.enabled = false;
            yield return GameSeconds(2f);

            bool phone = !ProjectHollywood.Config.RuntimePlayerSettings.DesktopDisplay;
            string settingsWere = JsonUtility.ToJson(ProjectHollywood.Config.RuntimePlayerSettings.Data);
            if (phone)
            {
                ProjectHollywood.Config.RuntimePlayerSettings.Data.SetPreset(ProjectHollywood.Config.PlayerSettingsData.MediumPreset, true);
                ProjectHollywood.Config.RuntimePlayerSettings.Apply();
            }
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            using var setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            var main = Camera.main; bool mainWas = main && main.enabled;
            if (main) main.enabled = false;
            var otherCameras = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Where(c => c.enabled && c != main).ToList();
            foreach (var c in otherCameras) c.enabled = false;
            var go = new GameObject("Phone survey camera");
            var cam = go.AddComponent<Camera>(); cam.fieldOfView = 60f; cam.nearClipPlane = .05f; cam.useOcclusionCulling = true; cam.allowHDR = true;
            go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            var rt = new RenderTexture(1600, 720, 24) { antiAliasing = 1 };
            cam.targetTexture = rt;
            var night = NightLightingDirector.Instance;
            var probes = Object.FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None).Count(p => p.isActiveAndEnabled && p.mode == ReflectionProbeMode.Realtime);
            var all = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            string label = System.Environment.GetEnvironmentVariable("PHONE_COUNT_LABEL") is { Length: > 0 } l ? l : "survey";
            var sb = new StringBuilder();
            sb.AppendLine($"==== {label} {map} ({System.DateTime.Now:yyyy-MM-dd HH:mm}) {(phone ? "phone tier, Medium" : "desktop tier")}; " +
                $"shadows {urp?.shadowDistance:0} m x {urp?.shadowCascadeCount} cascades; {all.Length} renderers " +
                $"({all.Count(r => r.enabled && r.gameObject.activeInHierarchy)} on); realtime reflection probes on: {probes}; " +
                $"camera disabled for the survey: {string.Join(", ", otherCameras.Select(c => c.name))}");
            var totals = new long[3]; var noShadow = new long[3]; var noFogCull = new long[3]; var oneCascade = new long[3];
            var seenTotals = new Dictionary<string, long[]>();
            var shooter = new GameObject("Survey shooter").AddComponent<CountShooter>();
            var culled = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false); var full = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            string shots = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Recordings/PhonePerf_2026-11-02/fog_check",
                new string((label + "_" + map).Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray())));
            sb.AppendLine($"fog detail culling: {FogDetailCulling.ListedCount} pieces listed, on: {FogDetailCulling.Enabled}; decal pass on: {ProjectHollywood.Config.RuntimePlayerSettings.DecalPassOn}");
            try
            {
                foreach (var (name, eye, look) in SurveyViews(map))
                {
                    go.transform.SetPositionAndRotation(eye, look);
                    if (night) night.viewOverride = go.transform;
                    yield return GameSeconds(1.3f);
                    cam.farClipPlane = NightLightingRules.FarClip(RenderSettings.fog ? RenderSettings.fogDensity : 0f, 320f);
                    yield return CountFrames(cam, true, setPass, totals);
                    var withShadows = new HashSet<Renderer>(all.Where(r => r && r.isVisible));
                    float shadowWas = urp ? urp.shadowDistance : 0f;
                    if (urp) urp.shadowDistance = 0f;
                    yield return CountFrames(cam, true, setPass, noShadow);
                    var seen = new HashSet<Renderer>(all.Where(r => r && r.isVisible));
                    if (urp) urp.shadowDistance = shadowWas;
                    yield return NextFrames(2);
                    int hiddenNow = FogDetailCulling.HiddenCount;
                    // The mist rule off, then the same frame drawn with it and without it: pixels that differ are pieces
                    // skipped too soon.
                    FogDetailCulling.Override = false;
                    yield return CountFrames(cam, true, setPass, noFogCull);
                    FogDetailCulling.Override = null;
                    yield return NextFrames(FogCullRules.Frames + 2);
                    shooter.done = false;
                    shooter.pending = () =>
                    {
                        cam.Render(); Grab(rt, culled);
                        FogDetailCulling.Suspend(true); cam.Render(); Grab(rt, full); FogDetailCulling.Suspend(false);
                    };
                    float until = Time.realtimeSinceStartup + 10f;
                    while (!shooter.done && Time.realtimeSinceStartup < until) yield return null;
                    float differs = Differ(culled, full, shots, name);
                    float faint = FaintDiffer(culled, full, out int largest);
                    if (urp)
                    {
                        int cascadesWere = urp.shadowCascadeCount; int resWas = urp.mainLightShadowmapResolution;
                        urp.shadowCascadeCount = 1; urp.mainLightShadowmapResolution = 2048;
                        yield return CountFrames(cam, true, setPass, oneCascade);
                        urp.shadowCascadeCount = cascadesWere; urp.mainLightShadowmapResolution = resWas;
                    }

                    sb.AppendLine();
                    sb.AppendLine($"--- {name}: {totals[0]} draws, {totals[1]} set-pass, {totals[2] / 1000}k tris; no shadows {noShadow[0]} draws, " +
                        $"{noShadow[2] / 1000}k tris; far clip {cam.farClipPlane:0} m; renderers seen {seen.Count}, shadow-only {withShadows.Count(r => !seen.Contains(r))}");
                    sb.AppendLine($"    mist rule: {hiddenNow} pieces skipped; without it {noFogCull[0]} draws, {noFogCull[2] / 1000}k tris; pixels that differ: " +
                        $"{differs:0.000}% by >10%, {faint:0.000}% by >3% (largest {largest}/255); one 2048 shadow cascade: {oneCascade[0]} draws, {oneCascade[2] / 1000}k tris");
                    var eyePos = cam.transform.position;
                    // By root: seen renderers, their material slots (draws), triangles; shadow-only renderers and slots.
                    var byRoot = new Dictionary<string, long[]>();
                    var bySizeDistance = new long[SurveySizes.Length, SurveyDistances.Length];
                    var bySizeDistanceTris = new long[SurveySizes.Length, SurveyDistances.Length];
                    var shadowBySize = new long[SurveySizes.Length];
                    var byMesh = new Dictionary<string, long[]>();
                    foreach (var r in withShadows)
                    {
                        bool inView = seen.Contains(r);
                        int slots = Mathf.Max(1, r.sharedMaterials.Length);
                        long tris = SurveyTriangles(r);
                        string root = SurveyRoot(r);
                        if (!byRoot.TryGetValue(root, out var row)) byRoot[root] = row = new long[5];
                        float size = r.bounds.size.magnitude;
                        int si = 0; while (size >= SurveySizes[si]) si++;
                        if (inView)
                        {
                            row[0]++; row[1] += slots; row[2] += tris;
                            float d = Mathf.Sqrt(r.bounds.SqrDistance(eyePos));
                            int di = 0; while (d >= SurveyDistances[di]) di++;
                            bySizeDistance[si, di] += slots; bySizeDistanceTris[si, di] += tris;
                            string mesh = SurveyMeshName(r);
                            if (!byMesh.TryGetValue(mesh, out var mr)) byMesh[mesh] = mr = new long[3];
                            mr[0]++; mr[1] += tris; mr[2] = tris;
                        }
                        else { row[3]++; row[4] += slots; shadowBySize[si] += slots; }
                        if (!seenTotals.TryGetValue(root, out var all3)) seenTotals[root] = all3 = new long[3];
                        if (inView) { all3[0] += slots; all3[1] += tris; } else all3[2] += slots;
                    }
                    sb.AppendLine("  by root (seen renderers / draws / tris | shadow-only renderers / draws):");
                    foreach (var kv in byRoot.OrderByDescending(k => k.Value[1] + k.Value[4]).Take(22))
                        sb.AppendLine($"    {kv.Key}: {kv.Value[0]} / {kv.Value[1]} / {kv.Value[2] / 1000}k | {kv.Value[3]} / {kv.Value[4]}");
                    sb.AppendLine("  seen draws (tris k) by size (rows: <0.5 <1 <2 <5 <15 >=15 m) x distance (cols: <10 <25 <50 <80 >=80 m):");
                    string[] sizeNames = { "<0.5", "<1", "<2", "<5", "<15", ">=15" };
                    for (int si = 0; si < SurveySizes.Length; si++)
                    {
                        sb.Append($"    {sizeNames[si],-5}");
                        for (int di = 0; di < SurveyDistances.Length; di++) sb.Append($" {bySizeDistance[si, di],6} ({bySizeDistanceTris[si, di] / 1000,5}k)");
                        sb.AppendLine($" | shadow-only {shadowBySize[si]}");
                    }
                    sb.AppendLine("  heaviest meshes seen (instances x tris = total):");
                    foreach (var kv in byMesh.OrderByDescending(k => k.Value[1]).Take(14))
                        sb.AppendLine($"    {kv.Key}: {kv.Value[0]} x {kv.Value[2] / 1000.0:0.0}k = {kv.Value[1] / 1000}k");
                }
                sb.AppendLine();
                sb.AppendLine("=== all views, by root (seen draws / seen tris k / shadow-only draws):");
                foreach (var kv in seenTotals.OrderByDescending(k => k.Value[0] + k.Value[2]).Take(30))
                    sb.AppendLine($"    {kv.Key}: {kv.Value[0]} / {kv.Value[1] / 1000}k / {kv.Value[2]}");
            }
            finally
            {
                if (night) night.viewOverride = null;
                if (main) main.enabled = mainWas;
                foreach (var c in otherCameras) if (c) c.enabled = true;
                if (phone)
                {
                    JsonUtility.FromJsonOverwrite(settingsWere, ProjectHollywood.Config.RuntimePlayerSettings.Data);
                    ProjectHollywood.Config.RuntimePlayerSettings.Apply();
                }
                FogDetailCulling.Override = null; FogDetailCulling.Suspend(false);
                cam.targetTexture = null; Object.Destroy(go); rt.Release(); Object.Destroy(rt);
                Object.Destroy(shooter.gameObject); Object.Destroy(culled); Object.Destroy(full);
            }
            var path = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Recordings/PhonePerf_2026-11-02/survey.txt"));
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            System.IO.File.AppendAllText(path, sb.ToString() + System.Environment.NewLine);
            Debug.Log("[PhoneSurvey] " + sb);
        }
    }
}
#endif
