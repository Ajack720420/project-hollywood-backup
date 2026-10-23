#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // Swimming (SwimRules): who counts as in the water and how deep the body sinks.
    public sealed class SwimRulesTests
    {
        static readonly Bounds Area = new Bounds(new Vector3(57.6f, -.5f, 126f), new Vector3(8f, .5f, 24f));   // top at -0.25

        [Test]
        public void OnlyFeetOnTheSwimSurfaceCountAsSwimming()
        {
            Assert.IsTrue(SwimRules.Inside(Area, new Vector3(57.6f, -.25f, 126f)), "afloat mid-pool");
            Assert.IsFalse(SwimRules.Inside(Area, new Vector3(52f, 0f, 126f)), "on the deck beside it");
            Assert.IsFalse(SwimRules.Inside(Area, new Vector3(57.6f, 1.5f, 126f)), "jumping over it is not swimming");
            Assert.IsFalse(SwimRules.Inside(Area, new Vector3(57.6f, -2f, 126f)), "nothing under the pool swims");
        }

        [Test]
        public void TreadingKeepsTheHeadUpAndStrokingTheBackAtTheWaterline()
        {
            const float water = -.07f;
            // A treading pose standing on the surface: pelvis 0.75, head 1.22.
            float tread = SwimRules.WantedSink(false, .75f, 1.22f, water);
            Assert.AreEqual(water + SwimRules.HeadAboveWater, 1.22f - tread, 1e-4f, "the head just over the water");
            float stroke = SwimRules.WantedSink(true, .47f, .62f, water);
            Assert.AreEqual(water - SwimRules.StrokePelvisBelow, .47f - stroke, 1e-4f, "the back at the waterline");
            Assert.AreEqual(0f, SwimRules.WantedSink(false, -1f, -.5f, water), "never lifted");
            Assert.AreEqual(SwimRules.StrokeHeadPitch + 20f, SwimRules.LevelCorrection(new Vector3(0f, -Mathf.Tan(20f * Mathf.Deg2Rad), 1f), Vector3.forward), 1e-3f,
                "a body pitched 20 degrees head-down is levelled");
            Assert.AreEqual(0f, SwimRules.LevelCorrection(new Vector3(0f, .6f, 0f), Vector3.forward), "an upright body is left alone");
            Assert.Less(SwimRules.ClampToFloor(2f, .75f, -1.1f), 2f, "the feet stop at the shallow floor");
            Assert.AreEqual(.5f, SwimRules.ClampToFloor(.5f, .75f, -1.9f), 1e-5f, "deep water leaves the sink alone");
        }
    }

    public sealed partial class ControllerMenuPlayTests
    {
        // The estate pool: survivors and the hunter swim (slowly, treading or stroking, sunk to the waterline), cannot
        // crouch, dodge or jump there, and climb out onto the deck. Bots can route across it, and the cave behind the
        // grotto waterfall is open water.
        [UnityTest, Timeout(900000)]
        public IEnumerator SwimmersFloatSlowlyAndClimbOutOfThePool()
        {
            yield return StartExpandedMatch(7941);
            var hunter = NetworkPlayerCharacter.LocalPlayer;
            hunter.GetComponent<HunterBotController>().enabled = false;
            var survivor = BotSurvivor();
            var water = Object.FindAnyObjectByType<SwimWater>();
            Assert.IsNotNull(water, "the pool has a swim surface");
            var area = water.Area;
            Vector3 mid = new Vector3(area.center.x, area.max.y + .05f, area.center.z + 4f);

            yield return Place(survivor, mid, 0f);
            yield return GameSeconds(1f);
            Assert.IsTrue(survivor.IsSwimming, "in the water");
            Assert.AreEqual(area.max.y, survivor.transform.position.y, .12f, "afloat on the swim surface, not on a block over the pool");
            var motion = DriverOf(survivor);
            yield return UntilKey(() => motion.CurrentKey, "swim_idle", "treading water", 3);
            yield return GameSeconds(1.2f);
            Assert.Greater(motion.SwimSink, .5f, "the body sinks into the water");

            survivor.SetCrouchServer(true);
            Assert.IsFalse(survivor.IsCrouching.Value, "no crouching afloat");
            Assert.IsFalse(survivor.PerformDodgeServer(DodgeDirection.Forward), "no dodging afloat");

            // Swim along the pool: the stroke plays and the speed is the water speed.
            survivor.SetBotInputServer(new Vector2(0, 1), 0f, false);
            yield return UntilKey(() => motion.CurrentKey, "swim", "swimming strokes", 3);
            Vector3 p0 = survivor.transform.position; float t0 = Time.time;
            yield return GameSeconds(1.2f);
            float speed = Vector3.Distance(Flat(p0), Flat(survivor.transform.position)) / (Time.time - t0);
            survivor.SetBotInputServer(Vector2.zero, 0f, false);
            Assert.AreEqual(GameConfig.Instance.survivorMoveSpeed * SwimRules.SpeedFactor, speed, .6f, "water speed");
            Assert.IsTrue(survivor.IsSwimming, "still in the pool");

            // Climb out over the east coping onto the deck (mid-pool, clear of the grotto).
            yield return Place(survivor, mid, 90f);
            yield return GameSeconds(.5f);
            survivor.SetBotInputServer(new Vector2(0, 1), 90f, false);
            float until = Time.time + 8f;
            while (survivor.transform.position.x < area.max.x + .4f && Time.time < until) yield return null;
            Assert.Greater(survivor.transform.position.x, area.max.x + .4f, "climbed out onto the deck; stuck at " + survivor.transform.position);
            survivor.SetBotInputServer(Vector2.zero, 90f, false);
            yield return GameSeconds(1f);
            Assert.IsFalse(survivor.IsSwimming, "out of the water");
            Assert.Greater(survivor.transform.position.y, -.1f, "standing on the deck");
            Assert.Less(motion.SwimSink, .05f, "no longer sunk");
            Assert.AreNotEqual("swim_idle", motion.CurrentKey);

            // The hunter swims too, and the cave behind the waterfall is water.
            yield return Place(hunter, new Vector3(area.center.x, area.max.y + .05f, area.max.z - 2f), 0f);
            yield return GameSeconds(1f);
            Assert.IsTrue(hunter.IsSwimming, "the hunter swims in the grotto cave");
            yield return UntilKey(() => DriverOf(hunter).CurrentKey, "swim_idle", "the hunter treads water", 3);

            // Bots can plan through the water.
            Assert.IsTrue(NavMesh.SamplePosition(mid, out var hit, .6f, NavMesh.AllAreas), "the pool is on the bots' navigation");
            Assert.AreEqual(area.max.y, hit.position.y, .2f, "navigation follows the swim surface");
        }


        // Opt-in review shots of swimmers and the grotto from the water: Recordings/GrottoSwim_2026-10-23/<SWIM_SHOT_LABEL>/.
        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator SwimReviewShots()
        {
            yield return StartExpandedMatch(7942);
            var hunter = NetworkPlayerCharacter.LocalPlayer;
            hunter.GetComponent<HunterBotController>().enabled = false;
            var survivor = BotSurvivor();
            var area = Object.FindAnyObjectByType<SwimWater>().Area;
            string label = System.Environment.GetEnvironmentVariable("SWIM_SHOT_LABEL") is { Length: > 0 } l ? l : "swim";
            string folder = GrottoPoolSurvey.Folder(label);
            Directory.CreateDirectory(folder);

            var at = new Vector3(area.center.x - 1f, area.max.y + .05f, area.center.z + 2f);
            yield return Place(survivor, at, 0f);
            yield return Place(hunter, new Vector3(area.center.x + 2f, area.max.y + .05f, area.max.z - 3.5f), 180f);
            yield return GameSeconds(2f);
            LogSwimmer("survivor treading", survivor); LogSwimmer("hunter treading", hunter);
            yield return Shot(folder, "01_survivor_treading_side", at + new Vector3(3.2f, .9f, .3f), at + Vector3.up * .1f, survivor, hunter);
            yield return Shot(folder, "02_survivor_treading_front", at + new Vector3(0f, .7f, 3.2f), at + Vector3.up * .1f);
            yield return Shot(folder, "03_hunter_in_grotto_cave", at + new Vector3(1.5f, 1.2f, 2f), hunter.transform.position + Vector3.up * .3f);

            survivor.SetBotInputServer(new Vector2(0, 1), 0f, false);
            yield return GameSeconds(1.4f);
            LogSwimmer("survivor stroking", survivor);
            var pel = survivor.GetComponentsInChildren<Transform>().First(t => t.name == "pelvis" && t.gameObject.activeInHierarchy);
            var hd = survivor.GetComponentsInChildren<Transform>().First(t => t.name == "head" && t.gameObject.activeInHierarchy);
            string chain = ""; for (var t = hd; t != null && t != survivor.transform; t = t.parent) chain = t.name + "/" + chain;
            Debug.Log("[SwimReview] head chain " + chain + " pelvis parent " + pel.parent.name);
            var s = survivor.transform.position;
            yield return Shot(folder, "04_survivor_stroking_side", s + new Vector3(3.4f, 1.2f, 1.2f), s + new Vector3(0f, 0f, .8f), survivor);
            yield return Shot(folder, "05_survivor_stroking_above", s + new Vector3(.6f, 3.2f, -2.4f), s + new Vector3(0f, 0f, .6f));
            survivor.SetBotInputServer(Vector2.zero, 0f, false);

            // The player's own third-person view while swimming.
            var cam = Camera.main;
            if (cam) yield return Shot(folder, "06_game_camera_hunter", cam.transform.position, cam.transform.position + cam.transform.forward);
        }

        static void LogSwimmer(string what, NetworkPlayerCharacter p)
        {
            var motion = DriverOf(p);
            var bones = p.GetComponentsInChildren<Transform>().Where(t => t.gameObject.activeInHierarchy).ToArray();
            string Y(string n) { var b = bones.Where(t => t.name == n).ToArray(); return b.Length == 0 ? "none" : string.Join("/", b.Select(t => t.position.y.ToString("F2"))); }
            Debug.Log($"[SwimReview] {what}: feet {p.transform.position.y:F2} key {motion.CurrentKey} sink {motion.SwimSink:F2} pelvis {Y("pelvis")} head {Y("head")} foot_l {Y("foot_l")} swimming {p.IsSwimming}");
        }

        // Renders after every presenter has posed the characters this frame (the motion driver runs in LateUpdate at 150).
        [DefaultExecutionOrder(10000)]
        sealed class LateShooter : MonoBehaviour
        {
            public System.Action pending; public bool done;
            private void LateUpdate() { if (pending == null) return; pending(); pending = null; done = true; }
        }

        static IEnumerator Shot(string folder, string name, Vector3 eye, Vector3 target, params NetworkPlayerCharacter[] log)
        {
            var go = new GameObject("Swim review camera");
            var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.allowHDR = true; cam.fieldOfView = 60f; cam.nearClipPlane = .05f; cam.farClipPlane = 400f;
            go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            go.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
            var shooter = new GameObject("Swim shooter").AddComponent<LateShooter>();
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            shooter.pending = () =>
            {
                foreach (var p in log) LogSwimmer(name, p);
                var prev = RenderTexture.active;
                cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
                RenderTexture.active = prev; cam.targetTexture = null;
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG());
            };
            float until = Time.realtimeSinceStartup + 10f;
            while (!shooter.done && Time.realtimeSinceStartup < until) yield return null;
            Object.Destroy(tex); rt.Release(); Object.Destroy(rt); Object.Destroy(go); Object.Destroy(shooter.gameObject);
        }
    }
}
#endif
