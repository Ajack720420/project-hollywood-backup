#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        // The switches a player makes all the time (setting off, stopping, turning back) used to snap arms and legs by up to
        // 124 degrees in one frame: the base layer's two-slot cross-fade dropped a clip whenever a third was asked for
        // mid-fade. Now the drawn pose is inertialized (MotionDriver.FinishPose). Running at a diagonal plays the forward
        // gait with the hips turned toward the travel (MotionDriver.ApplyWarp) instead of a jog at 1.75x.
        [UnityTest, Timeout(600000)]
        public IEnumerator LocomotionSwitchesStaySmoothAndDiagonalsTurnTheHips()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7987, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
            var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance;
            hunter.SetLobbyReadyRpc(true);
            var survivor = match.SpawnBotSurvivorServer();
            Assert.IsNotNull(survivor);
            survivor.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
            hunter.IsBot.Value = true; hunter.GetComponent<HunterBotController>().enabled = false;

            var motion = survivor.GetComponent<SkeletalActionPresentation>().Motion;
            var hunterMotion = hunter.GetComponent<SkeletalActionPresentation>().Motion;
            Assert.IsNotNull(motion); Assert.IsNotNull(hunterMotion);
            Physics.SyncTransforms();
            yield return Until(() => motion.CurrentKey == "idle", "Standing survivor should idle, got " + motion.CurrentKey);

            Time.captureFramerate = 60;
            var meter = new GameObject("Pose pop meter").AddComponent<PosePopMeter>();
            meter.Watch(survivor.survivorVisualRoot, motion);
            try
            {
                yield return Frames(10);
                yield return MoveSurvivor(survivor, Vector3.forward, 6f, 1f);
                yield return Frames(40);   // let go of the stick
                yield return MoveSurvivor(survivor, Vector3.forward, 6f, .6f);
                yield return MoveSurvivor(survivor, Vector3.back, 6f, .6f);
                yield return MoveSurvivor(survivor, Vector3.forward, 6f, .6f);
                yield return Frames(30);
                Assert.Greater(meter.Samples, 150, "the meter saw the run");
                Assert.Less(meter.Worst, 30f, $"no bone jumps between frames: worst {meter.Worst:0.0} deg on {meter.WorstBone} during {meter.WorstKey}");

                // Aiming (the strafe stance, the body square to the look), a diagonal: the forward sprint with the hips turned
                // about 45 degrees toward the travel.
                survivor.PresentationFlags.Value = NetworkPlayerCharacter.PresentAiming;
                hunter.PresentationFlags.Value = NetworkPlayerCharacter.PresentAiming;
                yield return MoveSurvivor(survivor, new Vector3(1f, 0f, 1f).normalized, 6f, .8f);
                Assert.AreEqual("sprint_f", motion.CurrentKey, "running forward-right plays the forward sprint");
                Assert.That(motion.WarpDegrees, Is.InRange(35f, 55f), "and turns the hips toward the travel");
                // Straight to the side keeps the strafe and squares the hips again.
                yield return MoveSurvivor(survivor, Vector3.right, 6f, .8f);
                Assert.AreEqual("sprint_r", motion.CurrentKey, "strafing right at full speed plays the sprint strafe");
                Assert.Less(Mathf.Abs(motion.WarpDegrees), 5f, "the strafe keeps the hips square");
                // Diddy's own forward walk turns its hips the same way.
                yield return MoveSurvivor(hunter, new Vector3(-1f, 0f, 1f).normalized, 2.2f, .8f);
                Assert.AreEqual(ProjectHollywood.Motion.MotionDriver.LegacyLocomotion ? "legacy" : "k_walk", hunterMotion.CurrentKey, "Diddy walking forward-left keeps his own walk");
                Assert.That(hunterMotion.WarpDegrees, Is.InRange(-55f, -35f), "with the hips turned toward the travel");
                // Not aiming (the travel stance): the whole drawn body turns toward the travel instead, square hips, the chest
                // turned back toward the look, and the turn itself does not jump the pose either.
                survivor.PresentationFlags.Value = 0; hunter.PresentationFlags.Value = 0;
                yield return MoveSurvivor(survivor, Vector3.right, 6f, .8f);
                var facing = survivor.GetComponent<SkeletalActionPresentation>();
                Assert.AreEqual("sprint_f", motion.CurrentKey, "running right faces right and sprints");
                Assert.AreEqual(90f, facing.BodyYawOffset, 12f);
                Assert.Less(Mathf.Abs(motion.WarpDegrees), 8f, "no hip warp needed");
                yield return MoveSurvivor(survivor, Vector3.forward, 6f, .8f);
                Assert.AreEqual(0f, facing.BodyYawOffset, 12f, "and back to the look when running forward again");
                Assert.Less(meter.Worst, 30f, $"still no jumps: worst {meter.Worst:0.0} deg on {meter.WorstBone} during {meter.WorstKey}");
                Debug.Log($"LOCOMOTION_SMOOTHNESS worst {meter.Worst:0.0} deg on {meter.WorstBone} during {meter.WorstKey} over {meter.Samples} frames; " +
                    $"guest warp {motion.WarpDegrees:0.0}, Diddy warp {hunterMotion.WarpDegrees:0.0}");
            }
            finally
            {
                Time.captureFramerate = 0;
                Object.Destroy(meter.gameObject);
            }
        }

        // The locomotion gym's pop measure, on the main bones of one body after every presenter has run: how far (degrees)
        // each lands from where its last two frames were taking it.
        [DefaultExecutionOrder(20000)]
        private sealed class PosePopMeter : MonoBehaviour
        {
            private static readonly string[] Main =
            {
                "pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "head",
                "upperarm_l", "lowerarm_l", "upperarm_r", "lowerarm_r", "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r",
            };
            private Transform[] _bones;
            private Quaternion[] _last, _before;
            private int _history, _lastFrame = -1;
            private ProjectHollywood.Motion.MotionDriver _motion;
            public float Worst { get; private set; }
            public string WorstBone { get; private set; } = "";
            public string WorstKey { get; private set; } = "";
            public int Samples { get; private set; }

            public void Watch(GameObject root, ProjectHollywood.Motion.MotionDriver motion)
            {
                _motion = motion;
                var all = root.GetComponentsInChildren<Transform>(true);
                _bones = new Transform[Main.Length];
                for (int i = 0; i < Main.Length; i++)
                    foreach (var t in all) if (t.name == Main[i]) { _bones[i] = t; break; }
                _last = new Quaternion[Main.Length]; _before = new Quaternion[Main.Length];
            }

            private void LateUpdate()
            {
                if (_bones == null || Time.frameCount == _lastFrame) return;
                _lastFrame = Time.frameCount;
                for (int i = 0; i < _bones.Length; i++)
                {
                    if (!_bones[i]) continue;
                    Quaternion now = _bones[i].localRotation;
                    if (_history >= 2)
                    {
                        float off = Quaternion.Angle(_last[i] * Quaternion.Inverse(_before[i]) * _last[i], now);
                        if (off > Worst) { Worst = off; WorstBone = Main[i]; WorstKey = _motion != null ? _motion.CurrentKey : "?"; }
                    }
                    _before[i] = _last[i]; _last[i] = now;
                }
                if (_history < 2) _history++; else Samples++;
            }
        }
    }
}
#endif
