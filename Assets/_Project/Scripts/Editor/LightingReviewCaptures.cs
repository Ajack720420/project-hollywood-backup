#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // Lighting review shots (opt in): the level from fixed spots in a live solo match, world only (no HUD), with the game's
    // own graphics settings and post-processing. Written to Recordings/LightingPass_2026-10-22/<label>/, where the label
    // comes from LIGHTING_SHOT_LABEL (default "shots"), so a before and an after run sit side by side.
    public sealed partial class ControllerMenuPlayTests
    {
        static string LightingFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/LightingPass_2026-10-22",
            Environment.GetEnvironmentVariable("LIGHTING_SHOT_LABEL") is { Length: > 0 } label ? label : "shots"));

        static void WorldShot(string name, Camera cam)
        {
            var rt = new RenderTexture(ShotWidth, ShotHeight, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            var previous = RenderTexture.active;
            var texture = new Texture2D(ShotWidth, ShotHeight, TextureFormat.RGB24, false);
            try
            {
                cam.Render(); cam.Render();
                RenderTexture.active = rt; texture.ReadPixels(new Rect(0, 0, ShotWidth, ShotHeight), 0, 0); texture.Apply();
                Directory.CreateDirectory(LightingFolder);
                File.WriteAllBytes(Path.Combine(LightingFolder, name + ".png"), texture.EncodeToPNG());
                double sum = 0; foreach (var p in texture.GetPixels32()) sum += .2126 * p.r + .7152 * p.g + .0722 * p.b;
                var director = NightLightingDirector.Instance;
                Debug.Log($"[LightingReview] {name}: mean luma {sum / (ShotWidth * ShotHeight):F1}/255" +
                    (director ? $", indoors {director.Indoors} weight {director.IndoorWeight:F2}" : ", no director"));
            }
            finally
            {
                RenderTexture.active = previous; cam.targetTexture = null;
                Object.Destroy(texture); rt.Release(); Object.Destroy(rt);
            }
        }

        sealed class LightingShooter : MonoBehaviour
        {
            public Action pending; public bool done;
            private void LateUpdate() { if (pending == null) return; pending(); pending = null; done = true; }
        }

        // A camera at the spot, given a moment for the night lighting to judge indoors and settle, then one frame.
        static IEnumerator LightingShot(string name, Vector3 eye, Vector3 target, float fov = 66f)
        {
            var main = Camera.main;
            var go = new GameObject("Lighting review camera");
            var cam = go.AddComponent<Camera>();
            cam.enabled = false; cam.allowHDR = true; cam.fieldOfView = fov; cam.nearClipPlane = .05f; cam.farClipPlane = main ? main.farClipPlane : 400f;
            if (main) { cam.cullingMask = main.cullingMask; cam.clearFlags = main.clearFlags; cam.backgroundColor = main.backgroundColor; }
            go.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
            Debug.Log($"[LightingReview] {name} at {eye:F1}: {StrongestLightsAt(eye)}");
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            if (main && main.TryGetComponent(out UniversalAdditionalCameraData mainData)) { data.antialiasing = mainData.antialiasing; data.antialiasingQuality = mainData.antialiasingQuality; }
            var director = NightLightingDirector.Instance;
            if (director) { director.viewOverride = go.transform; float settle = Time.realtimeSinceStartup + 1.3f; while (Time.realtimeSinceStartup < settle) yield return null; }
            var shooter = Object.FindAnyObjectByType<LightingShooter>() ?? new GameObject("Lighting shooter").AddComponent<LightingShooter>();
            shooter.done = false; shooter.pending = () => WorldShot(name, cam);
            float until = Time.realtimeSinceStartup + 10f;
            while (!shooter.done && Time.realtimeSinceStartup < until) yield return null;
            if (director) director.viewOverride = null;
            Object.Destroy(go);
        }

        // An open spot standing on the ground floor inside a building's bounds, looking along its longest clear line.
        static (Vector3 eye, Vector3 target)? OpenViewInside(Bounds b, float floor)
        {
            (Vector3, Vector3)? best = null; float bestReach = 0f;
            for (float x = b.min.x + 1f; x < b.max.x - 1f; x += .75f)
                for (float z = b.min.z + 1f; z < b.max.z - 1f; z += .75f)
                {
                    // The floor under this spot, found from above (the bounds' bottom is the foundation, not the floor).
                    if (!Physics.Raycast(new Vector3(x, floor + 2.4f, z), Vector3.down, out var ground, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || ground.normal.y < .8f) continue;
                    var p = ground.point + Vector3.up * 1.6f;
                    if (Physics.CheckSphere(p, .3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    if (!NightLightingDirector.ProbeIndoors(p)) continue;
                    for (int i = 0; i < 16; i++)
                    {
                        var d = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                        float reach = Physics.Raycast(p, d, out var hit, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.distance : 30f;
                        if (reach > bestReach && reach < 25f) { bestReach = reach; best = (p, p + d * reach + Vector3.down * .5f); }
                    }
                }
            return best;
        }

        // The lights that matter most at a spot (intensity over distance squared, within range), for tuning.
        static string StrongestLightsAt(Vector3 at)
        {
            var near = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude)
                .Where(l => l.type != LightType.Directional && l.intensity > 0f && (l.transform.position - at).magnitude < l.range)
                .Select(l => (l, score: l.intensity / Mathf.Max(1f, (l.transform.position - at).sqrMagnitude)))
                .OrderByDescending(x => x.score).ToList();
            return $"{near.Count} lights in range; " + string.Join("; ", near.Take(5).Select(x => $"{x.l.name} {x.l.intensity:F1}@{(x.l.transform.position - at).magnitude:F1}m"));
        }

        static Bounds? BoundsOf(string objectName)
        {
            var go = GameObject.Find(objectName);
            if (go == null) { Debug.LogWarning("[LightingReview] missing " + objectName); return null; }
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return null;
            var b = renderers[0].bounds; foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }

        [UnityTest, Explicit, Timeout(1200000)]
        public IEnumerator LightingReviewShots()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 3, 18793);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Solo scene did not load", 240);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 90);
            var diddy = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsInactive.Exclude).First(c => c.Role.Value == PlayerRole.Hunter);
            diddy.GetComponent<HunterBotController>().enabled = false;
            diddy.TeleportServer(new Vector3(-200f, -50f, -200f), 0f);
            var local = NetworkPlayerCharacter.LocalPlayer;
            local.TeleportServer(FloorAt(new Vector3(0f, 0f, -60f)), 0f);
            yield return GameSeconds(2f);

            var night = NightLightingDirector.Instance;
            Debug.Log(night ? $"[LightingReview] director: {night.HaloCount} halos, {night.ShaftCount} shafts" : "[LightingReview] no director");
            var lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude).Where(l => l.isActiveAndEnabled).ToList();
            Debug.Log($"[LightingReview] lights {lights.Count}: dir {lights.Count(l => l.type == LightType.Directional)}, spot {lights.Count(l => l.type == LightType.Spot)}, point {lights.Count(l => l.type == LightType.Point)}, shadowed {lights.Count(l => l.shadows != LightShadows.None)}; ambient {RenderSettings.ambientSkyColor} fog {RenderSettings.fog} {RenderSettings.fogMode} {RenderSettings.fogDensity}");

            // Streets and the neighbourhood.
            yield return LightingShot("01_aerial", new Vector3(-55f, 48f, -85f), new Vector3(20f, 0f, 20f), 58f);
            yield return LightingShot("02_street_north", new Vector3(0f, 1.7f, -14f), new Vector3(0f, 1.3f, 12f));
            yield return LightingShot("03_street_east", new Vector3(-24f, 1.7f, -8f), new Vector3(10f, 1.2f, -6f));
            yield return LightingShot("04_street_west", new Vector3(24f, 1.7f, -2f), new Vector3(-10f, 1.2f, -4f));

            // Two family homes: from the street, and inside.
            foreach (var home in new[] { "Home 02", "Home 05" })
            {
                if (!(BoundsOf(home + " interior finish") is Bounds b)) continue;
                Vector3 c = b.center; float floor = b.min.y;
                Vector3 toStreet = new Vector3(-c.x, 0f, -c.z).normalized;
                if (Mathf.Abs(toStreet.x) > Mathf.Abs(toStreet.z)) toStreet = new Vector3(Mathf.Sign(toStreet.x), 0, 0); else toStreet = new Vector3(0, 0, Mathf.Sign(toStreet.z));
                Vector3 outside = c + toStreet * (Mathf.Max(b.extents.x, b.extents.z) + 9f); outside.y = floor + 2.2f;
                string tag = home.Replace(" ", "").ToLowerInvariant();
                yield return LightingShot($"05_{tag}_exterior", outside + Vector3.Cross(toStreet, Vector3.up) * 5f, new Vector3(c.x, floor + 2f, c.z), 64f);
                if (OpenViewInside(b, floor) is (Vector3, Vector3) view) yield return LightingShot($"06_{tag}_interior", view.Item1, view.Item2, 74f);
                else Debug.LogWarning("[LightingReview] no open spot inside " + home);
            }

            // Combover Burger.
            Func<float, float, float, Vector3> r = ExpansionRestaurant.Local, s = ExpansionStore.Local;
            yield return LightingShot("07_restaurant_exterior", new Vector3(50.5f, 2.2f, 5f), r(-1f, 0f, 1.6f), 62f);
            yield return LightingShot("08_restaurant_dining", r(-6.5f, -1.2f, 1.65f), r(1.5f, -11f, 1.1f), 70f);
            yield return LightingShot("09_restaurant_kitchen", r(7.2f, -12.6f, 1.65f), r(-6f, -15f, .9f), 72f);

            // Wal-Debt.
            yield return LightingShot("10_store_exterior", new Vector3(52.5f, 2.0f, -5f), s(-2f, 1f, 2.8f), 64f);
            yield return LightingShot("11_store_sales_floor", s(13.5f, 2.5f, 1.75f), s(-8f, 18f, 1.2f), 72f);
            yield return LightingShot("12_store_checkouts", s(4f, 9.5f, 1.7f), s(-6f, 3f, 1.0f), 70f);

            // The mansion.
            var m = GameObject.Find(ExpansionMansion.RootName)?.transform;
            if (m != null)
            {
                yield return LightingShot("13_mansion_forecourt", new Vector3(14f, 2.4f, 70.5f), m.TransformPoint(new Vector3(-30f, 0f, 24f)), 66f);
                yield return LightingShot("14_mansion_foyer", m.TransformPoint(new Vector3(-14.5f, -1.95f, 33f)), m.TransformPoint(new Vector3(-40f, -2.4f, 18f)), 72f);
                yield return LightingShot("15_mansion_game_room", m.TransformPoint(new Vector3(-29f, -1.95f, -2f)), m.TransformPoint(new Vector3(-38f, -2.6f, -14f)), 72f);
                yield return LightingShot("16_mansion_upstairs", m.TransformPoint(new Vector3(-37.5f, 3.05f, 20f)), m.TransformPoint(new Vector3(-50f, 2.4f, 8f)), 72f);
                Debug.Log($"[LightingReview] mansion root at {m.position} rot {m.eulerAngles}");
            }
            yield return LightingShot("17_mansion_from_drive", new Vector3(14f, 3f, 55f), new Vector3(-10f, 3f, 100f), 62f);
        }
    }
}
#endif
