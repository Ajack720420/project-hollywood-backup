#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>Polish pass 2026-11-06: the spectator view follows a runner, and a broken pre-match scene bows out.</summary>
    public sealed partial class ControllerMenuPlayTests
    {
        private const BindingFlags PolishHidden = BindingFlags.Instance | BindingFlags.NonPublic;

        private IEnumerator StartPolishMatch(string scene, SoloRole role, int bots, ushort port)
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var host = SessionController.Instance.StartSoloAsync(scene, role, SoloDifficulty.Easy, bots, port);
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.IsSpawned &&
                SceneManager.GetActiveScene().name == scene, scene + " did not load", 240);
        }

        // Watching someone after being caught: the view stays where the viewer puts it, and once they leave the look input alone it
        // swings round behind a player who is on the move (never for one standing still). It used to keep its first angle for good.
        [UnityTest, Timeout(360000)]
        public IEnumerator ASpectatorsViewSwingsRoundBehindARunnerOnceTheyStopSteering()
        {
            bool preference = MatchCutsceneDirector.EnabledPreference;
            MatchCutsceneDirector.EnabledPreference = false;   // straight into the match: no scene or briefing in the way
            var fixtures = new List<GameObject>();
            try
            {
                yield return StartPolishMatch("DetroitNeighborhood", SoloRole.Survivor, 2, 18895);
                var match = MatchStateNetwork.Instance;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "the match never began", 60);
                var local = NetworkPlayerCharacter.LocalPlayer;
                var others = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(p => p.IsSpawned && p != local).ToArray();
                foreach (var actor in others)
                {
                    if (actor.TryGetComponent<HunterBotController>(out var hunter)) hunter.enabled = false;
                    if (actor.TryGetComponent<SurvivorBotController>(out var guest)) guest.enabled = false;
                    if (actor.TryGetComponent<SurvivorTactics>(out var tactics)) tactics.enabled = false;
                }
                var runner = others.First(p => p.IsBot.Value && p.Role.Value == PlayerRole.Survivor);

                // Open ground a long way from the map, with a floor, so nothing in the scene touches the shot.
                var floor = new GameObject("Spectator follow floor", typeof(BoxCollider)); fixtures.Add(floor);
                floor.transform.position = new Vector3(1200f, 19.5f, 1200f);
                floor.GetComponent<BoxCollider>().size = new Vector3(400f, 1f, 400f);
                Physics.SyncTransforms();
                var position = new Vector3(1200f, 20.05f, 1200f);
                const float heading = 0f;
                int walkedOnFrame = -1;
                void Walk(float speed)
                {
                    // The test coroutine ticks several times to a game frame: the runner steps once a frame, as a real one would
                    // (more than that reads to the camera as a teleport, which it rightly ignores).
                    if (Time.frameCount == walkedOnFrame) return;
                    walkedOnFrame = Time.frameCount;
                    position += Quaternion.Euler(0f, heading, 0f) * Vector3.forward * speed * Time.unscaledDeltaTime;
                    runner.TeleportServer(position, heading);
                }
                void SetField(string name, object value) => typeof(NetworkPlayerCharacter).GetField(name, PolishHidden).SetValue(local, value);
                float Yaw() => (float)typeof(NetworkPlayerCharacter).GetField("_localCameraYaw", PolishHidden).GetValue(local);
                float Gap() => Mathf.Abs(Mathf.DeltaAngle(Yaw(), heading));
                IEnumerator WalkFor(float seconds, float speed)
                {
                    float until = Time.realtimeSinceStartup + seconds;
                    while (Time.realtimeSinceStartup < until) { Walk(speed); yield return null; }
                }

                // Caught: the camera goes to the runner and starts behind them.
                Walk(0f);
                local.IsAlive.Value = false;
                SetField("_spectatedId", runner.NetworkObjectId); SetField("_spectateSeeded", true); SetField("_nextSpectateScan", 0f);
                for (int i = 0; i < 4; i++) { Walk(0f); yield return null; }
                Assert.AreSame(runner, local.SpectatedPlayer, "the camera is on the runner");
                Assert.Less(Gap(), 2f, "a fresh view starts behind them");

                // The viewer has just looked away: that stays, however fast the runner goes.
                SetField("_localCameraYaw", 120f); SetField("_spectateLookAt", Time.unscaledTime);
                float lookedAt = Time.unscaledTime;
                while (Time.unscaledTime - lookedAt < CameraRigRules.SpectatorFollowDelay - .2f)
                {
                    Walk(4f); yield return null;
                    Assert.AreEqual(120f, Yaw(), 1f, "a look the viewer just made is theirs to keep");
                }

                // Then they let go, and the view drifts round behind the runner and settles there.
                float last = Gap();
                float settleBy = Time.realtimeSinceStartup + 12f;
                while (Gap() > 3f && Time.realtimeSinceStartup < settleBy)
                {
                    Walk(4f); yield return null;
                    Assert.LessOrEqual(Gap(), last + 1f, "it only ever swings toward them");
                    last = Gap();
                }
                Assert.Less(Gap(), 3f, "it ended up behind the runner");

                // Steering again holds the view where it is, mid-swing or not.
                SetField("_localCameraYaw", 250f); SetField("_spectateLookAt", Time.unscaledTime);
                yield return WalkFor(.7f, 4f);
                Assert.AreEqual(250f, Yaw(), 1f, "steering holds the view");

                // Idle again, but the runner stands still (a hider): the view is left alone.
                SetField("_spectateLookAt", Time.unscaledTime - 10f);
                yield return WalkFor(.3f, 0f);   // their last step is behind us (the camera sees one frame's move a frame late)
                SetField("_localCameraYaw", 250f);
                yield return WalkFor(.8f, 0f);
                Assert.AreEqual(250f, Yaw(), 1f, "someone standing still keeps the viewer's angle");

                // The runner moves off again: round through north, the short way (110 degrees, not 250), behind them.
                float shortest = 0f; settleBy = Time.realtimeSinceStartup + 12f;
                while (Gap() > 3f && Time.realtimeSinceStartup < settleBy)
                {
                    Walk(4f); yield return null;
                    shortest = Mathf.Max(shortest, Mathf.Abs(Mathf.DeltaAngle(250f, Yaw())));
                }
                Assert.Less(Gap(), 3f, "it follows once they're moving");
                Assert.LessOrEqual(shortest, 115f, "by the short way round");
            }
            finally { foreach (var item in fixtures) Object.Destroy(item); SoloMatch.End(); MatchCutsceneDirector.EnabledPreference = preference; }
        }

        // The pre-match scene is dressing. If it breaks part-way, the match goes on without it: no retry every frame, camera and HUD back.
        [UnityTest, Timeout(360000)]
        public IEnumerator ABrokenPreMatchSceneBowsOutAndTheMatchCarriesOn()
        {
            bool preference = MatchCutsceneDirector.EnabledPreference;
            MatchCutsceneDirector.EnabledPreference = true;
            try
            {
                yield return StartPolishMatch("DetroitNeighborhood", SoloRole.Survivor, 1, 18896);
                var match = MatchStateNetwork.Instance;
                var director = MatchCutsceneDirector.Instance;
                Assert.IsNotNull(director);
                yield return Until(() => match.Phase.Value == MatchPhase.Countdown, "no countdown", 60);
                yield return Until(() => director.Playing && director.SceneClock > .5f, "the scene never got going", 8);
                var local = NetworkPlayerCharacter.LocalPlayer;
                var body = local.GetComponentInChildren<Renderer>(true);
                Assert.IsTrue(body.forceRenderingOff, "the scene has the real player out of the shot");
                Assert.IsTrue(MatchCutsceneDirector.OwnsCamera);

                // Break it the way a real fault would: something the scene relies on is gone in the middle of a frame.
                typeof(MatchCutsceneDirector).GetField("_hud", PolishHidden).SetValue(director, null);
                LogAssert.Expect(LogType.Exception, new Regex("NullReferenceException"));
                yield return Until(() => !director.Playing, "a broken scene stayed on the screen", 3);
                Assert.IsFalse(MatchCutsceneDirector.OwnsCamera, "the camera is the player's again");
                yield return null; yield return null;
                Assert.IsNull(GameObject.Find("Match cutscene stage"), "the stage is gone");
                Assert.IsFalse(body.forceRenderingOff, "the real player is back");

                // It doesn't rebuild and fail again every frame of the countdown (any second exception would fail this test).
                yield return new WaitForSecondsRealtime(1.2f);
                Assert.IsFalse(director.Playing, "and it doesn't start again");
                Assert.Greater(Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Count(c => c.isRootCanvas && c.enabled && c.renderMode == RenderMode.ScreenSpaceOverlay),
                    0, "the HUD is back");
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "the match starts on time", 30);
            }
            finally { SoloMatch.End(); MatchCutsceneDirector.EnabledPreference = preference; }
        }

        // UNSTICK ME: wedged in a prop, the host finds clear ground a few metres off. A second go inside the cooldown, with Diddy
        // close, or straight after a hit, is refused. Dropping out of the world puts a player back where they last stood. The
        // pause menu's button reaches the host.
        [UnityTest, Timeout(360000)]
        public IEnumerator UnstickMeFreesAWedgedPlayerKeepsToItsLimitsAndCatchesAFallOutOfTheWorld()
        {
            bool preference = MatchCutsceneDirector.EnabledPreference;
            MatchCutsceneDirector.EnabledPreference = false;
            var fixtures = new List<GameObject>();
            try
            {
                yield return StartPolishMatch("DetroitNeighborhood", SoloRole.Survivor, 1, 18897);
                var match = MatchStateNetwork.Instance;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "the match never began", 60);
                var local = NetworkPlayerCharacter.LocalPlayer;
                NetworkPlayerCharacter diddy = null;
                foreach (var actor in Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(p => p.IsSpawned && p != local))
                {
                    if (actor.TryGetComponent<HunterBotController>(out var brain)) brain.enabled = false;
                    if (actor.TryGetComponent<SurvivorBotController>(out var guest)) guest.enabled = false;
                    if (actor.TryGetComponent<SurvivorTactics>(out var tactics)) tactics.enabled = false;
                    if (actor.Role.Value == PlayerRole.Hunter) diddy = actor;
                }
                Assert.IsNotNull(diddy, "AI Diddy is in the match");
                var farAway = new Vector3(1200f, 20f, 1200f);
                diddy.TeleportServer(farAway, 0f);
                void SetField(string name, object value) => typeof(NetworkPlayerCharacter).GetField(name, PolishHidden).SetValue(local, value);
                bool Fits(Vector3 feet) => GameplayPhysics.CanOccupy(feet + Vector3.up * .05f, 1.8f, .35f, local.transform);

                // The host notes where a player stands on walkable ground as they go.
                yield return Until(() => local.TryGetFoothold(out _), "the host never noted where the player stands", 10);

                // Wedged in a prop: a solid block round the player, asked in the same frame so nothing pushes them clear first.
                Vector3 start = local.transform.position;
                var block = new GameObject("Unstick block", typeof(BoxCollider)); fixtures.Add(block);
                block.transform.position = start + Vector3.up;
                block.GetComponent<BoxCollider>().size = new Vector3(2.4f, 2f, 2.4f);
                Physics.SyncTransforms();
                Assert.IsFalse(Fits(start), "the player is inside the block");
                Assert.IsTrue(local.UnstuckServer(), "the host found clear ground");
                Vector3 freed = local.transform.position;
                Assert.That(Vector3.Distance(freed, start), Is.InRange(2f, 6.5f), "a few metres, no further");
                block.SetActive(false); Physics.SyncTransforms();
                Assert.IsTrue(Fits(freed), "room to stand where they landed");
                Assert.AreEqual(1, local.GroundRescues);

                // The limits: the wait between two goes, Diddy close, and a hit just now.
                Assert.IsFalse(local.UnstuckServer(), "inside the cooldown");
                Assert.AreEqual(1, local.GroundRescues);
                SetField("_unstuckUsedAt", -1000f);
                diddy.TeleportServer(local.transform.position + Vector3.forward * 5f, 0f);
                Assert.IsFalse(local.UnstuckServer(), "not with Diddy this close");
                diddy.TeleportServer(farAway, 0f);
                local.HitReactionAt.Value = local.PresentationTime;
                Assert.IsFalse(local.UnstuckServer(), "not straight after a hit");
                local.HitReactionAt.Value = -100;
                Assert.AreEqual(1, local.GroundRescues, "every refusal left them where they were");
                Assert.IsTrue(local.UnstuckServer(), "and once those are past it works again");
                Assert.AreEqual(2, local.GroundRescues);

                // Out of the world: back where they last stood.
                yield return Until(() => local.TryGetFoothold(out var f) && Vector3.Distance(f, local.transform.position) < 1.5f, "footing noted at the new place", 8);
                local.TryGetFoothold(out Vector3 foothold);
                local.TeleportServer(foothold + Vector3.down * 100f, 0f);
                yield return Until(() => local.GroundRescues == 3, "the fall was never caught", 6);
                Assert.Less(Vector3.Distance(local.transform.position, foothold), 2f, "back where they last stood");

                // Pushing into a wall with the stick for a good while says where UNSTICK ME is (once).
                var wall = new GameObject("Stuck hint wall", typeof(BoxCollider)); fixtures.Add(wall);
                wall.transform.SetPositionAndRotation(local.transform.position + local.transform.forward * .75f + Vector3.up * 1.2f, Quaternion.LookRotation(local.transform.forward));
                wall.GetComponent<BoxCollider>().size = new Vector3(4f, 3f, .2f);
                Physics.SyncTransforms();
                Assert.AreEqual(0, local.StuckHintsShown, "nothing to say yet");
                float pushUntil = Time.realtimeSinceStartup + UnstuckRules.HintAfterSeconds + 2.5f;
                while (Time.realtimeSinceStartup < pushUntil) { InputSystem.QueueStateEvent(_pad, new GamepadState { leftStick = Vector2.up }); yield return null; }
                InputSystem.QueueStateEvent(_pad, new GamepadState()); yield return null;
                Assert.AreEqual(1, local.StuckHintsShown, "after pushing into the wall for a while the hint comes up, once");
                wall.SetActive(false); Physics.SyncTransforms();

                // The pause menu offers the button mid-match, and it reaches the host.
                SetField("_unstuckUsedAt", -1000f);
                PlayerMenuUI.Instance.OpenPause();
                var button = GameObject.Find("UnstickButton");
                Assert.IsNotNull(button, "the pause menu offers UNSTICK ME in a running match");
                CaptureMenu("unstick_pause_menu");
                button.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                Assert.IsFalse(PlayerMenuUI.IsOpen, "the menu closes so the game carries on");
                yield return Until(() => local.GroundRescues == 4, "the button's request never reached the host", 6);
            }
            finally { foreach (var item in fixtures) Object.Destroy(item); SoloMatch.End(); MatchCutsceneDirector.EnabledPreference = preference; }
        }
    }
}
#endif
