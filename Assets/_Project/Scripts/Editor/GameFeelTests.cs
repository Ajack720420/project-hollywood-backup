#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class GameFeelTests
    {
        [TestCase("M_OakFloor_Planks", null, false, FootSurface.Wood)]
        [TestCase("Smoked oak veneer", null, false, FootSurface.Wood)]
        [TestCase("MI_Concrete_Sidewalk", null, false, FootSurface.Concrete)]
        [TestCase("Persian rug wool", null, false, FootSurface.Carpet)]
        [TestCase("Woodland ground", null, false, FootSurface.Grass)]
        [TestCase(null, "LawnStrip_04", false, FootSurface.Grass)]
        [TestCase("Default-Material", "Collider", false, FootSurface.Concrete)]
        [TestCase("M_Detroit_Ground", "Ground", false, FootSurface.Grass)]
        [TestCase("Flint_Ceiling_Home01", "Ground floor ceiling", false, FootSurface.Concrete)]
        [TestCase("Expansion_RoofMembrane", "Roof deck", false, FootSurface.Concrete)]
        [TestCase("MossyStone", null, false, FootSurface.Concrete)]
        [TestCase(null, "Deck collision", false, FootSurface.Wood)]
        [TestCase("Fresh Snow", null, false, FootSurface.Grass)]
        [TestCase(null, "Roof deck", false, FootSurface.Concrete)]
        [TestCase("Anything", "Anything", true, FootSurface.Grass)]
        public void SurfacesAreReadFromMaterialThenObjectNames(string material, string objectName, bool terrain, FootSurface expected)
            => Assert.AreEqual(expected, GameFeelRules.ClassifySurface(material, objectName, terrain));

        [Test]
        public void ProbeUsesTheDrawnMaterialBesideASeparateFloorCollider()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")) { name = "Herringbone parquet" };
            try
            {
                Object.DestroyImmediate(floor.GetComponent<Collider>());
                floor.GetComponent<Renderer>().sharedMaterial = material;
                var collision = new GameObject("Collision");
                collision.transform.SetParent(floor.transform, false);
                var box = collision.AddComponent<BoxCollider>();
                Assert.AreEqual(FootSurface.Wood, FootSurfaceProbe.Resolve(box));
                material.name = "Bathroom tile";
                floor.name = "Rug corner";
                Assert.AreEqual(FootSurface.Concrete, FootSurfaceProbe.Resolve(box), "A hard-floor material wins over a soft object name");
            }
            finally { Object.DestroyImmediate(floor); Object.DestroyImmediate(material); }
        }

        [Test]
        public void ProbeResolvesExactSubmeshUnderFootOnMultiMaterialMesh()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var carpet = new Material(shader) { name = "Persian rug wool" };
            var stone = new Material(shader) { name = "MI_Concrete_Sidewalk" };
            var mesh = new Mesh
            {
                subMeshCount = 2,
                vertices = new[]
                {
                    new Vector3(-2, 0, -2), new Vector3(-2, 0, 2), new Vector3(0, 0, 2), new Vector3(0, 0, -2),
                    new Vector3(0, 0, -2), new Vector3(0, 0, 2), new Vector3(2, 0, 2), new Vector3(2, 0, -2),
                },
            };
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.SetTriangles(new[] { 4, 5, 6, 4, 6, 7 }, 1);
            mesh.RecalculateNormals();

            var go = new GameObject("MultiSubmeshFloor");
            try
            {
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = new[] { carpet, stone };
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
                Physics.SyncTransforms();

                Assert.IsTrue(mc.Raycast(new Ray(new Vector3(-1f, 1f, 0f), Vector3.down), out var hit0, 2f));
                Assert.AreEqual(0, FootSurfaceProbe.SubmeshIndexOf(mc, hit0.triangleIndex));
                Assert.AreEqual(FootSurface.Carpet, FootSurfaceProbe.Resolve(hit0));

                Assert.IsTrue(mc.Raycast(new Ray(new Vector3(1f, 1f, 0f), Vector3.down), out var hit1, 2f));
                Assert.AreEqual(1, FootSurfaceProbe.SubmeshIndexOf(mc, hit1.triangleIndex));
                Assert.AreEqual(FootSurface.Concrete, FootSurfaceProbe.Resolve(hit1));
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(carpet);
                Object.DestroyImmediate(stone);
            }
        }

        // Feeds heights at 50 Hz like fixed-step movement; returns every non-zero impact.
        private static List<float> Run(LandingTracker tracker, IEnumerable<float> heights, double step = .02)
        {
            var impacts = new List<float>(); double t = 0;
            foreach (float h in heights) { float i = tracker.Sample(h, t); if (i > 0) impacts.Add(i); t += step; }
            return impacts;
        }

        private static IEnumerable<float> Fall(float from, float to, float v0 = 0)
        {
            var cfg = ScriptableObject.CreateInstance<GameConfig>();
            float g = cfg.gravity, y = from, v = v0; Object.DestroyImmediate(cfg);
            while (y > to) { yield return y; v += g * .02f; y = Mathf.Max(to, y + v * .02f); }
            for (int i = 0; i < 20; i++) yield return to;
        }

        [Test]
        public void JumpsAndDropsLandOnceButStairsAndFlatGroundDoNot()
        {
            var cfg = ScriptableObject.CreateInstance<GameConfig>();
            float jumpPeak = cfg.jumpHeight; Object.DestroyImmediate(cfg);
            var jump = Run(new LandingTracker(), Enumerable.Repeat(0f, 10).Concat(Fall(jumpPeak, 0f)));
            Assert.AreEqual(1, jump.Count, "A full jump lands exactly once");
            Assert.That(jump[0], Is.InRange(.25f, .75f));
            var drop = Run(new LandingTracker(), Fall(3.5f, 0f));
            Assert.AreEqual(1, drop.Count);
            Assert.Greater(drop[0], jump[0], "A longer drop lands harder");

            var stairs = new List<float>();
            for (int s = 0; s < 8; s++) { stairs.AddRange(Fall(-s * .2f, -(s + 1) * .2f, -2f).Take(12)); }
            Assert.IsEmpty(Run(new LandingTracker(), stairs), "Walking down 20 cm steps is not a landing");
            Assert.IsEmpty(Run(new LandingTracker(), Enumerable.Repeat(1f, 200)), "Standing still never lands");
            Assert.IsEmpty(Run(new LandingTracker(), new[] { 0f, 0f, 30f, 30f, 30f, 30f }), "A teleport is not a fall");
            // Network snapshots arrive in steps: holding a height for a while then dropping still reads speed between changes.
            Assert.AreEqual(1, Run(new LandingTracker(), Fall(3f, 0f).Where((h, i) => i % 3 == 0), .06).Count);
        }

        [Test]
        public void CameraSpringsKickThenSettleToRest()
        {
            var spring = new FeelSpring();
            spring.Kick(GameFeelRules.LandingDipImpulse(1f));
            float lowest = 0;
            for (int i = 0; i < 120; i++) lowest = Mathf.Min(lowest, spring.Step(1 / 60f, 170f, .62f));
            Assert.That(lowest, Is.InRange(-.3f, -.1f), "A hard landing dips the camera 10-30 cm");
            Assert.AreEqual(0, spring.value, .001f);
            Assert.AreEqual(0, GameFeelRules.LandingDipImpulse(0));

            var fov = new FeelSpring(); fov.Kick(GameFeelRules.FovPunch(CombatFeedbackKind.Elimination));
            float peak = 0;
            for (int i = 0; i < 120; i++) peak = Mathf.Min(peak, fov.Step(1 / 60f, 200f, .5f));
            Assert.That(peak, Is.InRange(-4f, -1f), "An elimination punches the FOV in a few degrees");
            Assert.Greater(GameFeelRules.FovPunch(CombatFeedbackKind.Damage), 0, "Getting hit pops the FOV out");
            Assert.AreEqual(0, GameFeelRules.FovPunch(CombatFeedbackKind.Heal));
        }

        [Test]
        public void DamageRecoilSnapsAwayFromTheAttacker()
        {
            var fromRight = GameFeelRules.DamageKick(Vector3.right, .5f);
            Assert.Less(fromRight.y, 0, "A hit from the right turns the view left");
            var fromLeft = GameFeelRules.DamageKick(Vector3.left, .5f);
            Assert.Greater(fromLeft.y, 0);
            var fromFront = GameFeelRules.DamageKick(Vector3.forward, .5f);
            Assert.Less(fromFront.x, 0, "A hit from the front snaps the head up");
            Assert.Greater(GameFeelRules.DamageKick(Vector3.forward, 1).magnitude, GameFeelRules.DamageKick(Vector3.forward, 0).magnitude);
            Assert.That(GameFeelRules.StrafeRoll(100f), Is.InRange(-1.5f, -1f));
            Assert.AreEqual(-GameFeelRules.StrafeRoll(3f), GameFeelRules.StrafeRoll(-3f), .0001f);
        }

        [Test]
        public void ScreenEffectsAreNeutralAtRestAndReactToPlay()
        {
            var calm = GameFeelRules.Screen(new ScreenFxInput { survivor = true, healthFraction = 1, sinceDamage = 100, time = 3 });
            Assert.AreEqual(0, calm.vignette); Assert.AreEqual(0, calm.chromatic); Assert.AreEqual(0, calm.saturation);
            Assert.AreEqual(0, calm.redness); Assert.AreEqual(0, calm.distortion);

            var hurt = GameFeelRules.Screen(new ScreenFxInput { survivor = true, healthFraction = .8f, sinceDamage = 0, damageWeight = 1 });
            Assert.Greater(hurt.vignette, .15f); Assert.Greater(hurt.chromatic, .2f); Assert.Greater(hurt.redness, .9f);
            var faded = GameFeelRules.Screen(new ScreenFxInput { survivor = true, healthFraction = .8f, sinceDamage = .6f, damageWeight = 1 });
            Assert.AreEqual(0, faded.chromatic, .001f, "The hurt pulse is gone after 0.6 s");

            var dying = GameFeelRules.Screen(new ScreenFxInput { survivor = true, healthFraction = .1f, sinceDamage = 100 });
            Assert.Less(dying.saturation, -25f, "Low health drains colour");
            var hunterLow = GameFeelRules.Screen(new ScreenFxInput { survivor = false, healthFraction = .1f, sinceDamage = 100 });
            Assert.AreEqual(0, hunterLow.saturation, "Only survivors have health effects");

            var stalked = GameFeelRules.Screen(new ScreenFxInput { survivor = true, healthFraction = 1, sinceDamage = 100, threat = 1, hidden = true });
            Assert.Greater(stalked.vignette, .25f, "Hiding with the hunter near is tunnel vision");
            var stunned = GameFeelRules.Screen(new ScreenFxInput { stunned = true, healthFraction = 1, sinceDamage = 100 });
            Assert.Greater(stunned.chromatic, .1f); Assert.Less(stunned.saturation, -20f);
            var sprint = GameFeelRules.Screen(new ScreenFxInput { speed = 1, healthFraction = 1, sinceDamage = 100 });
            Assert.Less(sprint.distortion, 0); Assert.AreEqual(0, sprint.chromatic, "Sprinting never splits edges into colour fringes");

            var everything = GameFeelRules.Screen(new ScreenFxInput { survivor = true, stunned = true, hidden = true, spectating = true,
                healthFraction = .01f, sinceDamage = 0, damageWeight = 1, speed = 1, threat = 1 });
            Assert.LessOrEqual(everything.vignette, .38f, "Effects stack but never black out the screen");
            Assert.LessOrEqual(everything.chromatic, GameFeelRules.MaxChromatic, "Colour fringing stays faint");
            Assert.GreaterOrEqual(everything.saturation, -100f);
        }

        [Test]
        public void RecordedFootstepsShipForEverySurface()
        {
            var clips = Resources.LoadAll<AudioClip>("Audio/Footsteps");
            foreach (FootSurface surface in System.Enum.GetValues(typeof(FootSurface)))
                Assert.AreEqual(5, clips.Count(c => c.name.StartsWith(surface + "_")), surface + " takes");
            foreach (var clip in clips)
            {
                Assert.AreEqual(1, clip.channels, clip.name + " must be mono so it positions in 3D");
                Assert.That(clip.length, Is.InRange(.05f, .5f), clip.name);
                var samples = new float[clip.samples];
                Assert.IsTrue(clip.GetData(samples, 0), clip.name + " must be PCM");
                Assert.That(samples.Max(Mathf.Abs), Is.InRange(.3f, .9f), clip.name + " peak");
            }
        }

        // Opt-in survey: every walkable floor in the Detroit map (grid every 1.5 m, every storey), what it resolves to,
        // and which material names drove it. Writes Recordings/GameFeel_2026-10-20/surfaces.txt.
        [Test, Explicit("Opens the full Detroit scene; review aid only")]
        public void SurveyDetroitFootSurfaces()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            var bounds = new Bounds();
            bool any = false;
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
            {
                if (c.isTrigger || !c.enabled) continue;
                if (!any) { bounds = c.bounds; any = true; } else bounds.Encapsulate(c.bounds);
            }
            bounds.Expand(new Vector3(-2, 0, -2));
            var counts = new Dictionary<FootSurface, int>();
            var names = new Dictionary<string, (FootSurface surface, int count)>();
            var cache = new Dictionary<Collider, FootSurface>();
            for (float x = bounds.min.x; x <= bounds.max.x; x += 1.5f)
                for (float z = bounds.min.z; z <= bounds.max.z; z += 1.5f)
                {
                    var hits = Physics.RaycastAll(new Vector3(x, bounds.max.y + 5, z), Vector3.down, bounds.size.y + 10, ~0, QueryTriggerInteraction.Ignore)
                        .OrderByDescending(h => h.point.y).ToArray();
                    for (int i = 0; i < hits.Length; i++)
                    {
                        if (hits[i].normal.y < .7f) continue;
                        // Walkable only with standing headroom to the surface above.
                        if (i > 0 && hits[i - 1].point.y - hits[i].point.y < 1.9f) continue;
                        var col = hits[i].collider;
                        if (!cache.TryGetValue(col, out var surface)) cache[col] = surface = FootSurfaceProbe.Resolve(col);
                        counts[surface] = counts.TryGetValue(surface, out int n) ? n + 1 : 1;
                        var renderer = col.GetComponent<Renderer>() ?? col.GetComponentInParent<Renderer>();
                        string key = (col is TerrainCollider ? "<terrain>" : renderer != null && renderer.sharedMaterial != null ? renderer.sharedMaterial.name : "<no material>") +
                            "  |  " + col.name;
                        names[key] = (surface, names.TryGetValue(key, out var e) ? e.count + 1 : 1);
                    }
                }
            var report = new StringBuilder();
            int total = counts.Values.Sum();
            report.AppendLine($"Walkable floor samples: {total} (1.5 m grid over {bounds.size.x:F0} x {bounds.size.z:F0} m)");
            foreach (var pair in counts.OrderByDescending(p => p.Value)) report.AppendLine($"  {pair.Key,-9} {pair.Value,6}  {100f * pair.Value / total:F1}%");
            foreach (FootSurface surface in System.Enum.GetValues(typeof(FootSurface)))
            {
                report.AppendLine().AppendLine($"== {surface} (top material | collider names)");
                foreach (var pair in names.Where(p => p.Value.surface == surface).OrderByDescending(p => p.Value.count).Take(45))
                    report.AppendLine($"  {pair.Value.count,6}  {pair.Key}");
            }
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/GameFeel_2026-10-20"));
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "surfaces.txt"), report.ToString());
            Debug.Log("[GameFeel] surface survey\n" + report);
            Assert.Greater(total, 1000);
            Assert.Greater(counts.Keys.Count, 2, "The map should have several surfaces underfoot");
        }
    }

    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest]
        public IEnumerator GameFeelReactsToRealDamageStunsAndLandings()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            PlayerPrefs.SetInt(GameFeelRules.ScreenEffectsPreference, 1);
            PlayerPrefs.SetInt(CombatFeedbackRules.CameraShakePreference, 1);
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7899, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
            var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance;
            hunter.SetLobbyReadyRpc(true);
            var survivor = match.SpawnBotSurvivorServer();
            survivor.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
            survivor.TeleportServer(hunter.transform.position + Vector3.right * 30, 0);

            var fx = Object.FindFirstObjectByType<ScreenEffectsDirector>();
            Assert.IsNotNull(fx, "The local player should carry screen effects");
            var volume = fx.GetComponent<Volume>();
            yield return Until(() => !fx.Applying, "Screen effects should rest while nothing is happening", 6);
            Assert.IsNotNull(AudioManager.Instance);
            foreach (FootSurface surface in System.Enum.GetValues(typeof(FootSurface)))
                Assert.AreEqual(5, AudioManager.Instance.RecordedFootstepTakes(surface), surface + " takes should load");

            // Damage: hurt pulse on screen, and the FOV pops out then settles.
            var cam = Camera.main;
            float baseFov = RuntimePlayerSettings.Data.fieldOfView, widest = 0;
            hunter.PresentCombatFeedbackRpc(CombatFeedbackKind.Damage, hunter.transform.position + hunter.transform.right * 3, 40);
            float strongest = 0;
            for (int f = 0; f < 20; f++)
            {
                yield return Frames(1);
                widest = Mathf.Max(widest, cam.fieldOfView - baseFov); strongest = Mathf.Max(strongest, fx.Current.chromatic);
            }
            Assert.IsTrue(fx.Applying || strongest > 0, "Damage should drive the screen effects");
            Assert.Greater(strongest, .1f, "Hurt pulse aberration");
            Assert.Greater(widest, .4f, "Taking a hit pops the FOV out");
            volume.sharedProfile.TryGet(out Vignette vignette);
            Assert.IsTrue(vignette.intensity.overrideState);
            yield return Until(() => !fx.Applying, "The hurt pulse should ease back to the scene grade", 6);
            Assert.AreEqual(baseFov, cam.fieldOfView, .5f, "FOV returns to the menu setting");

            // Stun: dazed, drained colour while it lasts.
            hunter.ApplyStunServer(2.5f);
            yield return Until(() => fx.Current.saturation < -15f && fx.Current.chromatic > .08f, "A stun should daze the screen", 4);
            yield return Until(() => !hunter.IsStunned.Value, "Stun did not expire", 6);
            yield return Until(() => !fx.Applying, "Stun effects should clear", 6);

            // A real fall: the hunter drops from 3 m, and landing plays a heavy step on the floor's surface.
            var director = StealthAudioDirector.Instance;
            Assert.IsNotNull(director);
            int landings = director.LandingsPlayed;
            Vector3 spot = FindOpenSpot(hunter.transform.position, out _);
            hunter.TeleportServer(spot + Vector3.up * 3f, hunter.transform.eulerAngles.y);
            yield return Until(() => director.LandingsPlayed > landings, "Dropping 3 m should play a landing", 8);
            Assert.Greater(director.LastLandingImpact, .4f, "A 3 m drop lands hard");
            Debug.Log($"[GameFeel] landing impact {director.LastLandingImpact:F2} on {director.LastStepSurface}");

            PlayerPrefs.SetInt(GameFeelRules.ScreenEffectsPreference, 0);
            hunter.PresentCombatFeedbackRpc(CombatFeedbackKind.Damage, hunter.transform.position, 40);
            yield return Frames(6);
            Assert.IsFalse(fx.Applying, "Switching screen effects off leaves the scene grade alone");
            PlayerPrefs.DeleteKey(GameFeelRules.ScreenEffectsPreference);
        }

        // Opt-in: holds each screen-effect look steady in the real Detroit scene and photographs it from the player camera.
        // Writes Recordings/GameFeel_2026-10-20/screen_effects.png (two columns, top-left first).
        [UnityTest, Explicit("Writes review images; not part of the regular suite")]
        public IEnumerator ScreenEffectsContactSheetInDetroit()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            PlayerPrefs.SetInt(GameFeelRules.ScreenEffectsPreference, 1);
            yield return StartExpandedMatch(7900);
            var fx = Object.FindFirstObjectByType<ScreenEffectsDirector>();
            Assert.IsNotNull(fx);
            yield return Frames(90);
            var looks = new (string name, ScreenFxInput input)[]
            {
                ("calm", new ScreenFxInput { healthFraction = 1, sinceDamage = 100 }),
                ("hurt", new ScreenFxInput { healthFraction = .7f, sinceDamage = .05f, damageWeight = 1 }),
                ("low health", new ScreenFxInput { survivor = true, healthFraction = .12f, sinceDamage = 100 }),
                ("stunned", new ScreenFxInput { stunned = true, healthFraction = 1, sinceDamage = 100 }),
                ("sprint", new ScreenFxInput { speed = 1, healthFraction = 1, sinceDamage = 100 }),
                ("hiding, hunter near", new ScreenFxInput { survivor = true, hidden = true, threat = .9f, healthFraction = 1, sinceDamage = 100 }),
                ("hunter near, hurt, low", new ScreenFxInput { survivor = true, threat = 1, healthFraction = .2f, sinceDamage = .1f, damageWeight = .6f }),
                ("spectating", new ScreenFxInput { spectating = true, healthFraction = 1, sinceDamage = 100 }),
            };
            const int width = 640, height = 360;
            var camGo = new GameObject("Screen effects capture camera"); var cam = camGo.AddComponent<Camera>();
            cam.allowHDR = true; cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            var rt = new RenderTexture(width, height, 24); cam.targetTexture = rt; cam.enabled = false;
            var grabber = camGo.AddComponent<FrameGrabber>(); grabber.cam = cam; grabber.rt = rt;
            var shots = new List<Texture2D>();
            foreach (var look in looks)
            {
                fx.ReviewInput = look.input;
                yield return Frames(45);
                var main = Camera.main;
                camGo.transform.SetPositionAndRotation(main.transform.position, main.transform.rotation);
                cam.fieldOfView = main.fieldOfView; cam.nearClipPlane = main.nearClipPlane; cam.farClipPlane = main.farClipPlane;
                grabber.done = false; grabber.requested = true;
                while (!grabber.done) yield return null;
                shots.Add(grabber.result);
                Debug.Log($"[GameFeel] {look.name}: vignette+{fx.Current.vignette:F2} chroma {fx.Current.chromatic:F2} lens {fx.Current.distortion:F2} sat {fx.Current.saturation:F0}");
            }
            fx.ReviewInput = null;
            int rows = (shots.Count + 1) / 2;
            var sheet = new Texture2D(width * 2, height * rows, TextureFormat.RGB24, false);
            for (int i = 0; i < shots.Count; i++)
                sheet.SetPixels(i % 2 * width, (rows - 1 - i / 2) * height, width, height, shots[i].GetPixels());
            sheet.Apply();
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/GameFeel_2026-10-20"));
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "screen_effects.png"), sheet.EncodeToPNG());
            Object.Destroy(camGo); Object.Destroy(rt);
            PlayerPrefs.DeleteKey(GameFeelRules.ScreenEffectsPreference);
        }
    }
}
#endif
