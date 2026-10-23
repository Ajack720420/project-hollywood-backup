#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using Unity.Profiling;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;

namespace ProjectHollywood.Editor.Tests
{
    // Opt-in: what a phone would have to draw from typical gameplay views in Detroit, counted from the scene (no device
    // needed). For each view: renderers in the camera's frustum within its draw distance (the mist-limited 120 m
    // outdoors, the scene's 320 m indoors), triangles, moonlight shadow casters within the Medium shadow distance, and
    // the lights whose reach touches the view. LOD groups count their first LOD only. Occlusion culling isn't counted
    // here (PhoneDrawCounts below draws the views for real, with it). Output: Recordings/Graphics_2026-10-23/phone_estimate.txt.
    public sealed class PhonePerfEstimate
    {
        [Test, Explicit]
        public void CountWhatAPhoneDraws()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            var views = new (string name, Vector3 eye, float yaw, float pitch)[]
            {
                ("street, looking along it", new Vector3(-24f, 1.7f, -2.5f), 90f, 4f),
                ("front yard toward houses", new Vector3(0f, 1.7f, -14f), 0f, 3f),
                ("back alley", new Vector3(-30f, 1.7f, -41.5f), 90f, 3f),
                ("inside a family home", new Vector3(-32.2f, 1.7f, -24.9f), 90f, 0f),
                ("Combover dining room", new Vector3(62.2f, 1.7f, 16.5f), 90f, 0f),
                ("Wal-Debt sales floor", new Vector3(63.5f, 1.8f, -43.5f), 45f, 0f),
                ("estate drive toward mansion", new Vector3(14f, 1.8f, 55f), 340f, 0f),
                ("mansion foyer", new Vector3(21f, 1.9f, 89.5f), 0f, 0f),
                ("mansion upstairs gallery", new Vector3(8f, 6.9f, 112.5f), 270f, 0f),
                ("underground club", new Vector3(0f, -4f, 150f), 0f, 0f),
            };
            var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).Where(r => r.enabled).ToArray();
            // Renderers that are a lower LOD of a group never draw alongside LOD0: leave them out.
            var lowerLods = new System.Collections.Generic.HashSet<Renderer>();
            foreach (var g in Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude))
                foreach (var lod in g.GetLODs().Skip(1)) foreach (var r in lod.renderers) if (r) lowerLods.Add(r);
            var lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude).Where(l => l.enabled && l.type != LightType.Directional).ToArray();
            var sb = new StringBuilder();
            sb.AppendLine($"Scene: {renderers.Length} enabled mesh renderers ({lowerLods.Count} lower LODs), {lights.Length} point/spot lights.");
            sb.AppendLine("view | draws | triangles | shadow casters (32 m) | lights reaching the view");
            var go = new GameObject("Estimate camera"); var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.fieldOfView = 60f; cam.aspect = 20f / 9f; cam.nearClipPlane = .05f;
            try
            {
                foreach (var (name, eye, yaw, pitch) in views)
                {
                    bool indoors = NightLightingDirector.ProbeIndoors(eye);
                    cam.farClipPlane = indoors ? 320f : NightLightingRules.FarClip(.026f, 320f);
                    go.transform.SetPositionAndRotation(eye, Quaternion.Euler(pitch, yaw, 0f));
                    var planes = GeometryUtility.CalculateFrustumPlanes(cam);
                    int draws = 0, casters = 0; long tris = 0;
                    foreach (var r in renderers)
                    {
                        if (lowerLods.Contains(r)) continue;
                        if (!GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                        var mesh = r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null;
                        int subs = mesh ? mesh.subMeshCount : 1;
                        draws += Mathf.Min(subs, r.sharedMaterials.Length);
                        if (mesh) for (int s = 0; s < mesh.subMeshCount; s++) tris += (long)mesh.GetIndexCount(s) / 3;
                        if (r.shadowCastingMode != ShadowCastingMode.Off && r.bounds.SqrDistance(eye) < 32f * 32f) casters++;
                    }
                    if (name.StartsWith("street") || name.StartsWith("inside a family"))
                    {
                        // Who the draws belong to: the root group, and the share of tiny pieces.
                        var groups = new System.Collections.Generic.Dictionary<string, int>(); int tiny = 0;
                        foreach (var r in renderers)
                        {
                            if (lowerLods.Contains(r) || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                            var t = r.transform; while (t.parent && t.parent.parent) t = t.parent;
                            string key = t.parent ? t.parent.name + " / " + t.name : t.name;
                            int d = Mathf.Min(r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh ? mf.sharedMesh.subMeshCount : 1, r.sharedMaterials.Length);
                            groups[key] = groups.TryGetValue(key, out var n) ? n + d : d;
                            if (r.bounds.size.magnitude < .6f) tiny += d;
                        }
                        sb.AppendLine($"   {name}: draws from pieces under 0.6 m: {tiny}");
                        foreach (var kv in groups.OrderByDescending(k => k.Value).Take(10)) sb.AppendLine($"     {kv.Value,5}  {kv.Key}");
                    }
                    int lit = lights.Count(l => GeometryUtility.TestPlanesAABB(planes, new Bounds(l.transform.position, Vector3.one * l.range * 2f)));
                    sb.AppendLine($"{name}{(indoors ? " (indoors, 320 m)" : " (outdoors, 120 m)")} | {draws} | {tris / 1000}k | {casters} | {lit}");
                }
            }
            finally { Object.DestroyImmediate(go); }
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/Graphics_2026-10-23/phone_estimate.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, sb.ToString());
            Debug.Log("[PhoneEstimate]\n" + sb);
        }
    }
    // Opt-in, play mode: the same views drawn for real in a solo match, counted by Unity's own render statistics, so
    // occlusion culling, LODs and the mist draw distance all count. One camera at phone shape (20:9, 60 degrees), the
    // main camera off while it draws. Each view is counted with and without occlusion culling, and one frame is drawn both
    // ways and compared: pixels that differ are things the bake hides wrongly (pictures in occlusion_check/<label>/).
    // Run Unity with PH_EMULATE_PHONE=1 to count the phone tier at Medium (light budget, no ambient occlusion) instead of
    // the editor's own settings. Output appended to Recordings/Graphics_2026-10-23/phone_counts.txt with PHONE_COUNT_LABEL.
    public sealed partial class ControllerMenuPlayTests
    {
        // UnityEditor.UnityStats by name (its members differ between Unity versions).
        static long Stat(string name)
        {
            var p = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.UnityStats")?.GetProperty(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            return p == null ? -1 : System.Convert.ToInt64(p.GetValue(null));
        }

        // The camera draws itself every frame (the only one on). Two frames to settle after a switch, then the median of six
        // readings (a scene re-render for exposure metering can spike one frame). Into: draw calls, set-pass calls, triangles.
        static System.Collections.IEnumerator CountFrames(Camera cam, bool occlusion, ProfilerRecorder setPass, long[] into)
        {
            cam.useOcclusionCulling = occlusion;
            int start = Time.frameCount;
            while (Time.frameCount < start + 2) yield return null;
            var readings = new long[3][];
            for (int c = 0; c < 3; c++) readings[c] = new long[6];
            for (int k = 0; k < 6; k++)
            {
                int frame = Time.frameCount;
                while (Time.frameCount == frame) yield return null;
                readings[0][k] = Stat("drawCalls"); readings[1][k] = setPass.LastValue; readings[2][k] = Stat("triangles");
            }
            for (int c = 0; c < 3; c++) { System.Array.Sort(readings[c]); into[c] = (readings[c][2] + readings[c][3]) / 2; }
            cam.useOcclusionCulling = true;
        }

        static bool HasOcclusionData() => UnityEditor.StaticOcclusionCulling.umbraDataSize > 0;

        static void Grab(RenderTexture rt, Texture2D into)
        {
            var was = RenderTexture.active; RenderTexture.active = rt;
            into.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false); into.Apply(false);
            RenderTexture.active = was;
        }

        // Share of pixels that change by more than a tenth when occlusion culling is off; above 0.05% the unculled frame is
        // saved with the differences in magenta.
        static float Differ(Texture2D seen, Texture2D unculled, string folder, string name)
        {
            var a = seen.GetPixels32(); var b = unculled.GetPixels32();
            int differ = 0;
            var marked = (Color32[])b.Clone();
            for (int i = 0; i < a.Length; i++)
            {
                int d = Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Max(Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b)));
                if (d <= 25) continue;
                differ++; marked[i] = new Color32(255, 0, 255, 255);
            }
            float share = 100f * differ / a.Length;
            if (share > .05f)
            {
                System.IO.Directory.CreateDirectory(folder);
                var tex = new Texture2D(seen.width, seen.height, TextureFormat.RGBA32, false);
                tex.SetPixels32(marked); tex.Apply(false);
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, name.Replace(' ', '_') + "_differences.png"), tex.EncodeToPNG());
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, name.Replace(' ', '_') + "_culled.png"), seen.EncodeToPNG());
                Object.Destroy(tex);
            }
            return share;
        }

        sealed class CountShooter : MonoBehaviour
        {
            public System.Action pending; public bool done;
            private void LateUpdate() { if (pending == null) return; pending(); pending = null; done = true; }
        }

        [UnityTest, Explicit, NUnit.Framework.Timeout(1200000)]
        public System.Collections.IEnumerator PhoneDrawCounts()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 3, 18811);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Solo scene did not load", 240);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 90);
            foreach (var c in Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsInactive.Exclude))
                if (c.Role.Value == PlayerRole.Hunter && c.TryGetComponent<HunterBotController>(out var bot)) bot.enabled = false;
            yield return GameSeconds(2f);

            var views = new (string name, Vector3 eye, float yaw, float pitch)[]
            {
                ("street", new Vector3(-24f, 1.7f, -2.5f), 90f, 4f),
                ("front yard", new Vector3(0f, 1.7f, -14f), 0f, 3f),
                ("back alley", new Vector3(-30f, 1.7f, -41.5f), 90f, 3f),
                ("family home", new Vector3(-32.2f, 1.7f, -24.9f), 90f, 0f),
                ("Combover dining", new Vector3(62.2f, 1.7f, 16.5f), 90f, 0f),
                ("Wal-Debt floor", new Vector3(63.5f, 1.8f, -43.5f), 45f, 0f),
                ("estate drive", new Vector3(14f, 1.8f, 55f), 340f, 0f),
                ("mansion foyer", new Vector3(21f, 1.9f, 89.5f), 0f, 0f),
                ("mansion gallery", new Vector3(8f, 6.9f, 112.5f), 270f, 0f),
                ("club", new Vector3(0f, -4f, 150f), 0f, 0f),
            };
            // Draw calls and triangles come from UnityStats ("Draw Calls Count" reads invalid in the editor), set-pass calls from the profiler.
            using var setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            var main = Camera.main; bool mainWas = main && main.enabled;
            if (main) main.enabled = false;
            var go = new GameObject("Phone count camera");
            // The only camera on. Not tagged main: the player's camera rig would take it over. (With no main camera the phone
            // light budget keeps the lights it chose at the player's spot; lights don't change draw calls under Forward+.)
            var cam = go.AddComponent<Camera>(); cam.fieldOfView = 60f; cam.nearClipPlane = .05f; cam.useOcclusionCulling = true; cam.allowHDR = true;
            go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            var rt = new RenderTexture(1600, 720, 24) { antiAliasing = 1 };
            cam.targetTexture = rt;
            var shooter = new GameObject("Count shooter").AddComponent<CountShooter>();
            var night = NightLightingDirector.Instance;
            // With PH_EMULATE_PHONE=1 the phone tier runs (light budget, ambient occlusion only at High): count it at Medium.
            bool phone = !ProjectHollywood.Config.RuntimePlayerSettings.DesktopDisplay;
            string settingsWere = JsonUtility.ToJson(ProjectHollywood.Config.RuntimePlayerSettings.Data);
            if (phone)
            {
                ProjectHollywood.Config.RuntimePlayerSettings.Data.SetPreset(ProjectHollywood.Config.PlayerSettingsData.MediumPreset, true);
                ProjectHollywood.Config.RuntimePlayerSettings.Apply();
            }
            var sb = new StringBuilder();
            string label = System.Environment.GetEnvironmentVariable("PHONE_COUNT_LABEL") is { Length: > 0 } l ? l : "counts";
            string shots = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Recordings/Graphics_2026-10-23/occlusion_check",
                new string(label.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray())));
            sb.AppendLine($"== {label} ({System.DateTime.Now:HH:mm}) occlusion data: {(HasOcclusionData() ? "baked" : "none")}; " +
                (phone ? "phone tier, Medium" : $"desktop tier, {ProjectHollywood.Config.PlayerSettingsData.PresetNames[ProjectHollywood.Config.RuntimePlayerSettings.Data.preset]}"));
            sb.AppendLine("view | draw calls (no occlusion) | set-pass | triangles (no occlusion) | far clip | pixels that differ without occlusion");
            var withOcclusion = new long[3]; var without = new long[3];
            var seen = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false); var unculled = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            try
            {
                foreach (var (name, eye, yaw, pitch) in views)
                {
                    go.transform.SetPositionAndRotation(eye, Quaternion.Euler(pitch, yaw, 0f));
                    if (night) night.viewOverride = go.transform;
                    yield return GameSeconds(1.3f);   // indoors/outdoors settles, fog and draw distance follow
                    cam.farClipPlane = NightLightingRules.FarClip(RenderSettings.fog ? RenderSettings.fogDensity : 0f, 320f);
                    yield return CountFrames(cam, true, setPass, withOcclusion);
                    yield return CountFrames(cam, false, setPass, without);
                    // The same frame drawn both ways: anything occlusion culling hides that the camera should see shows as a difference.
                    shooter.done = false;
                    shooter.pending = () =>
                    {
                        cam.useOcclusionCulling = true; cam.Render(); Grab(rt, seen);
                        cam.useOcclusionCulling = false; cam.Render(); Grab(rt, unculled);
                        cam.useOcclusionCulling = true;
                    };
                    float until = Time.realtimeSinceStartup + 10f;
                    while (!shooter.done && Time.realtimeSinceStartup < until) yield return null;
                    float differs = Differ(seen, unculled, shots, name);
                    sb.AppendLine($"{name} | {withOcclusion[0]} ({without[0]}) | {withOcclusion[1]} ({without[1]}) | {withOcclusion[2] / 1000}k ({without[2] / 1000}k) | " +
                        $"{cam.farClipPlane:0} m | {differs:0.00}%");
                }
            }
            finally
            {
                if (night) night.viewOverride = null;
                if (main) main.enabled = mainWas;
                if (phone)
                {
                    JsonUtility.FromJsonOverwrite(settingsWere, ProjectHollywood.Config.RuntimePlayerSettings.Data);
                    ProjectHollywood.Config.RuntimePlayerSettings.Apply();
                }
                cam.targetTexture = null; Object.Destroy(go); Object.Destroy(shooter.gameObject); rt.Release(); Object.Destroy(rt);
                Object.Destroy(seen); Object.Destroy(unculled);
            }
            var path = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Recordings/Graphics_2026-10-23/phone_counts.txt"));
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            System.IO.File.AppendAllText(path, sb.ToString() + System.Environment.NewLine);
            Debug.Log("[PhoneCounts] " + sb);
        }
    }
}
#endif