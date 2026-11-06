#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>
    /// Players mash jump as a match is about to start. In a countdown the HUD used to leave a controller's focus on its first button,
    /// so Cross paused a solo match or un-readied online, which calls the countdown off for everyone. Driven by a virtual controller.
    /// </summary>
    public sealed partial class ControllerMenuPlayTests
    {
        private static GamepadState PadCross => new GamepadState().WithButton(GamepadButton.South);

        private static string HudFocus =>
            EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null ? EventSystem.current.currentSelectedGameObject.name : "nothing";

        private static bool PreMatchShowing => MatchCutsceneDirector.OwnsCamera || MatchBriefingHud.OnScreen;

        // One press and release of Cross, then nothing may have come of it.
        private static IEnumerator PressCross(Gamepad pad, MatchPhase phase, string when)
        {
            string focus = HudFocus;
            yield return PadFrames(pad, PadCross, 1);
            yield return PadFrames(pad, new GamepadState(), 1);
            Assert.IsFalse(PlayerMenuUI.IsOpen, $"{when}: Cross opened a menu (HUD focus was {focus})");
            Assert.AreEqual(1f, Time.timeScale, $"{when}: Cross paused the match (HUD focus was {focus})");
            Assert.IsTrue(MatchStateNetwork.Instance.Phase.Value == phase || MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing,
                $"{when}: Cross changed the match to {MatchStateNetwork.Instance.Phase.Value} (HUD focus was {focus})");
        }

        // Skips on the first press it will take (a slow first frame can leave it not listening yet).
        private static IEnumerator SkipPreMatch(Gamepad pad)
        {
            yield return Until(() => PreMatchShowing, "the pre-match screen never came up", 30);
            float give = Time.realtimeSinceStartup + 20f;
            while (PreMatchShowing && Time.realtimeSinceStartup < give)
            {
                yield return PadFrames(pad, PadCross, 1);
                yield return PadFrames(pad, new GamepadState(), 1);
            }
            Assert.IsFalse(PreMatchShowing, "Cross skips it");
            Assert.AreEqual(MatchPhase.Countdown, MatchStateNetwork.Instance.Phase.Value, "and skipping it leaves the countdown running: no press landed on the HUD");
        }

        // Mash through whatever is left of the countdown and the first moments of the match.
        private static IEnumerator MashIntoTheMatch(Gamepad pad, MatchStateNetwork match, string when)
        {
            int presses = 0;
            float give = Time.realtimeSinceStartup + 40f;
            while (match.Phase.Value == MatchPhase.Countdown && Time.realtimeSinceStartup < give) { yield return PressCross(pad, MatchPhase.Countdown, when); presses++; }
            Assert.Greater(presses, 0, $"{when}: the countdown was still running to press in");
            Assert.AreEqual(MatchPhase.Playing, match.Phase.Value, $"{when}: the match starts on time");
            for (int i = 0; i < 5; i++) yield return PressCross(pad, MatchPhase.Playing, "as the match starts");
            Debug.Log($"[MatchStart] {when}: {presses} presses in the countdown, none landed");
        }

        private IEnumerator StartSoloForPresses(ushort port, bool practice)
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var host = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Hunter, SoloDifficulty.Easy, 1, port, practice: practice);
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return UntilNeighborhoodLoaded();
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Countdown, "the solo match never started its countdown", 60);
        }

        // Practice: no briefing or scene, so the whole countdown is open to it. Start still pauses.
        [UnityTest, Timeout(300000)]
        public IEnumerator CrossDoesNothingInAPracticeCountdown()
        {
            Gamepad pad = null;
            try
            {
                yield return StartSoloForPresses(18876, practice: true);
                pad = InputSystem.AddDevice<Gamepad>();
                pad.MakeCurrent();
                var match = MatchStateNetwork.Instance;
                // Practice's five seconds can mostly go during the load's last slow frames: a full count from here, so a press lands in it.
                match.PhaseTimer.Value = 5f;
                yield return PadFrames(pad, new GamepadState(), 2);
                Assert.AreEqual(MatchPhase.Countdown, match.Phase.Value);
                yield return PressCross(pad, MatchPhase.Countdown, "in the countdown");
                yield return PadFrames(pad, new GamepadState().WithButton(GamepadButton.Start), 1);
                yield return PadFrames(pad, new GamepadState(), 1);
                Assert.IsTrue(PlayerMenuUI.IsOpen, "the pause button is still the pause button");
                PlayerMenuUI.Instance.Close();
                yield return PadFrames(pad, new GamepadState(), 2);
                Assert.AreEqual(1f, Time.timeScale, "and shutting the menu carries on");
                yield return MashIntoTheMatch(pad, match, "in the countdown");
            }
            finally { if (pad != null) InputSystem.RemoveDevice(pad); SoloMatch.End(); }
        }

        private IEnumerator SkipThenMashSolo(ushort port, bool scene)
        {
            bool wasOn = MatchCutsceneDirector.EnabledPreference;
            MatchCutsceneDirector.EnabledPreference = scene;
            Gamepad pad = null;
            try
            {
                yield return StartSoloForPresses(port, practice: false);
                pad = InputSystem.AddDevice<Gamepad>();
                pad.MakeCurrent();
                var match = MatchStateNetwork.Instance;
                yield return SkipPreMatch(pad);
                yield return MashIntoTheMatch(pad, match, scene ? "after skipping the scene" : "after skipping the briefing");
            }
            finally { MatchCutsceneDirector.EnabledPreference = wasOn; if (pad != null) InputSystem.RemoveDevice(pad); SoloMatch.End(); }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator CrossAfterSkippingTheBriefingDoesNothing()
        {
            yield return SkipThenMashSolo(18877, scene: false);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator CrossAfterSkippingThePreMatchSceneDoesNothing()
        {
            yield return SkipThenMashSolo(18878, scene: true);
        }

        private IEnumerator StartOnlineLobby(ushort port)
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", port, "DetroitNeighborhood");
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return UntilNeighborhoodLoaded();
            var bot = MatchStateNetwork.Instance.SpawnBotSurvivorServer();
            Assert.IsNotNull(bot);
            bot.GetComponent<SurvivorTactics>().enabled = false;
        }

        private static bool LocalReady(MatchStateNetwork match)
        {
            foreach (var player in match.Players) if (player.clientId == NetworkPlayerCharacter.LocalPlayer.OwnerClientId) return player.isReady;
            return false;
        }

        // Online, a press after skipping the briefing would land on READY: un-readying calls everyone's countdown off.
        [UnityTest, Timeout(300000)]
        public IEnumerator CrossAfterSkippingTheBriefingDoesntCallOffAnOnlineCountdown()
        {
            bool wasOn = MatchCutsceneDirector.EnabledPreference;
            MatchCutsceneDirector.EnabledPreference = false;
            Gamepad pad = null;
            try
            {
                yield return StartOnlineLobby(18879);
                pad = InputSystem.AddDevice<Gamepad>();
                pad.MakeCurrent();
                var match = MatchStateNetwork.Instance;
                NetworkPlayerCharacter.LocalPlayer.SetLobbyReadyRpc(true);
                yield return Until(() => match.Phase.Value == MatchPhase.Countdown, "everyone ready starts the countdown", 30);
                yield return SkipPreMatch(pad);
                yield return PadFrames(pad, new GamepadState(), 2);
                Assert.AreEqual("nothing", HudFocus, "no button is waiting for the next press");
                yield return PressCross(pad, MatchPhase.Countdown, "just after skipping");
                Assert.IsTrue(LocalReady(match), "still ready");
                yield return MashIntoTheMatch(pad, match, "online, after skipping the briefing");
            }
            finally { MatchCutsceneDirector.EnabledPreference = wasOn; if (pad != null) InputSystem.RemoveDevice(pad); }
        }

        // Online the D-pad still brings the lobby's buttons back, on purpose, until the 3-2-1 lets go of them.
        [UnityTest, Timeout(300000)]
        public IEnumerator TheDpadBringsTheLobbyButtonsBackUntilTheThreeTwoOne()
        {
            bool wasOn = MatchCutsceneDirector.EnabledPreference;
            MatchCutsceneDirector.EnabledPreference = false;
            Gamepad pad = null;
            try
            {
                yield return StartOnlineLobby(18880);
                pad = InputSystem.AddDevice<Gamepad>();
                pad.MakeCurrent();
                var match = MatchStateNetwork.Instance;
                match.SetReadyServer(NetworkPlayerCharacter.LocalPlayer.OwnerClientId, true);
                match.StartCountdownNowServer();
                // Shorter than a briefing, and held there while it checks: a slow frame shouldn't run it out.
                float held = MatchBriefingRules.EndsAtTimer + 2.5f;
                match.PhaseTimer.Value = held;
                yield return PadFrames(pad, new GamepadState(), 2);
                match.PhaseTimer.Value = held;
                Assert.IsFalse(PreMatchShowing, "too short for a briefing");
                Assert.AreEqual("nothing", HudFocus, "nothing is focused until they ask");
                yield return PressCross(pad, MatchPhase.Countdown, "in a short countdown");
                match.PhaseTimer.Value = held;
                yield return PadFrames(pad, new GamepadState().WithButton(GamepadButton.DpadDown), 1);
                yield return PadFrames(pad, new GamepadState(), 1);
                match.PhaseTimer.Value = held;
                yield return Until(() => HudFocus != "nothing", "the D-pad brings the lobby's buttons back", 5);
                StringAssert.Contains("Button", HudFocus);
                Debug.Log($"[MatchStart] the D-pad landed on {HudFocus}");
                yield return Until(() => match.PhaseTimer.Value <= MatchBriefingRules.EndsAtTimer, "into the 3-2-1", 30);
                yield return Until(() => HudFocus == "nothing", "the 3-2-1 lets go of them", 5);
                Assert.IsTrue(LocalReady(match), "still ready");
                yield return MashIntoTheMatch(pad, match, "online, in the 3-2-1");
            }
            finally { MatchCutsceneDirector.EnabledPreference = wasOn; if (pad != null) InputSystem.RemoveDevice(pad); }
        }
    }
}
#endif
