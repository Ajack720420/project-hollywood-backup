#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectHollywood.Editor.Tests
{
    // A human Diddy leaving a match in play: the AI takes the role where he stood with what he had, the match goes on, and a
    // Diddy who comes back takes over from the AI where it has got to (MatchStateNetwork.StandIn). One process can't drop its
    // own host's connection, so the host's Diddy is stood down and his departure is ordered the way
    // SessionController.CaptureServerDeparture orders a real one. Also here, in the same hosted match: the pause menu's
    // buttons navigate by where they are (UiNavigationRules), read from the real page on the frame it is built.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Timeout(600000)]
        public IEnumerator TheAiTakesOverForADiddyWhoLeavesAndHandsBack()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 18577, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Local host operation timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer != null && MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
            var match = MatchStateNetwork.Instance;
            var me = NetworkPlayerCharacter.LocalPlayer;
            me.SetLobbyReadyRpc(true);
            var guest = match.SpawnBotSurvivorServer(); Assert.IsNotNull(guest);
            guest.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
            Assert.AreEqual(PlayerRole.Hunter, me.Role.Value, "the host asked for Diddy");
            yield return GameFrames(5);

            // ---- The pause menu goes where the buttons are, not through them in the order they were made ----
            PlayerMenuUI.Instance.OpenPause();
            var visual = GameObject.Find("VisualSettingsButton").GetComponent<Button>();
            var controls = GameObject.Find("ControlsButton").GetComponent<Button>();
            var resume = GameObject.Find("ResumeButton").GetComponent<Button>();
            Rect Box(Selectable s)
            {
                var corners = new Vector3[4]; ((RectTransform)s.transform).GetWorldCorners(corners);
                return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
            }
            var under = visual.navigation.selectOnDown;
            Assert.IsNotNull(under, "Down from VISUAL SETTINGS goes somewhere");
            Assert.AreNotEqual("ControlsButton", under.name, "Down used to go sideways to the next button made");
            Assert.Less(Box(under).center.y, Box(visual).yMin, "Down goes down a row");
            Assert.Greater(Mathf.Min(Box(under).xMax, Box(visual).xMax) - Mathf.Max(Box(under).xMin, Box(visual).xMin), 0f, "to the button under it");
            Assert.AreEqual(controls, visual.navigation.selectOnRight, "Right goes along the row");
            Assert.AreEqual(visual, controls.navigation.selectOnLeft);
            Assert.AreEqual(resume, visual.navigation.selectOnUp);
            Assert.AreNotEqual("LeaveSessionButton", resume.navigation.selectOnUp != null ? resume.navigation.selectOnUp.name : null,
                "Up from RESUME no longer lands on LEAVE MATCH");
            PlayerMenuUI.Instance.Close();
            yield return GameFrames(3);

            // ---- Diddy leaves: as he was ----
            me.TeleportServer(me.transform.position + new Vector3(1.5f, 0f, 1.5f), 45f);
            me.XRayCooldown.Value = 33f;
            yield return GameFrames(3);
            var state = me.CaptureRecoveryState();
            state.name = "Tester"; state.previousClientId = 77;
            Vector3 stood = state.position;
            var powers = state.diddyPowers;
            int bots = match.Players.Count;

            // The host's own Diddy stands down (a real leaver's body is gone by now), and the departure is ordered.
            me.ResetForMatchServer(PlayerRole.Spectator, me.transform.position + Vector3.back * 6f, 0f);
            match.SyncPlayerStatsServer(me);
            match.OrderStandInDiddyServer(77, state, true);
            // Nobody is Diddy for a frame. That used to end the match on the spot ("the guests outlasted the timer").
            match.RemoveDepartedLobbyPlayerServer(4242);
            Assert.AreEqual(MatchPhase.Playing, match.Phase.Value, "the match goes on while the AI is on its way");
            yield return GameFrames(4);

            var ai = NetworkPlayerCharacter.MechanicsActors.FirstOrDefault(c => c != null && c.IsSpawned && c.IsBot.Value && c.Role.Value == PlayerRole.Hunter);
            Assert.IsNotNull(ai, "the AI took the role");
            Assert.AreEqual(MatchPhase.Playing, match.Phase.Value);
            Assert.AreEqual(SoloRules.HunterBotName, ai.PlayerNameNet.Value.ToString());
            Assert.IsTrue(ai.IsAlive.Value);
            Assert.Less(Vector3.Distance(ai.transform.position, stood), 1.5f, "where he stood");
            Assert.AreEqual(powers, ai.DiddyPowers.Value, "with his powers");
            Assert.Greater(ai.XRayCooldown.Value, 25f, "and his cooldowns as they were");
            Assert.AreEqual(bots + 1, match.Players.Count, "one new row for the AI");
            bool row = false;
            foreach (var player in match.Players)
                if (player.clientId == ai.SessionClientId) { row = true; Assert.IsTrue(player.isBot); Assert.AreEqual(PlayerRole.Hunter, player.role); }
            Assert.IsTrue(row, "the AI is on the roster as Diddy");
            Assert.AreEqual(0, match.HeldStandInCount, "no reservation in this test, so the seat isn't double-counted");

            // He hunts: a guest in front of him is gone for, not stood beside.
            var brain = ai.GetComponent<HunterBotController>();
            Assert.IsNotNull(brain);
            guest.TeleportServer(ai.transform.position + ai.transform.forward * 5f, 0f);
            yield return GameFrames(3);
            float apart = Vector3.Distance(ai.transform.position, guest.transform.position);
            int health = guest.Health.Value;
            yield return Until(() => brain.State == HunterBrainState.Chase || brain.State == HunterBrainState.Attack || !guest.IsAlive.Value ||
                guest.Health.Value < health || guest.IsDealt || Vector3.Distance(ai.transform.position, guest.transform.position) < apart - 1f,
                "the stand-in never went for a guest in front of him", 25);

            // ---- He comes back: the AI hands over where it has got to ----
            guest.TeleportServer(ai.transform.position + Vector3.right * 40f, 0f);
            yield return GameFrames(2);
            Vector3 reached = ai.transform.position;
            var record = state.Clone();   // what the reservation holds: who he is, as he left
            match.RetireStandInServer(77, record);
            Assert.AreEqual("Tester", record.name, "his own name");
            Assert.AreEqual(77UL, record.previousClientId, "his own seat");
            Assert.AreEqual(PlayerRole.Hunter, record.role);
            Assert.Less(Vector3.Distance(record.position, reached), .75f, "from where the AI had got to");
            yield return GameFrames(3);
            Assert.IsTrue(ai == null || !ai.IsSpawned, "the stand-in leaves");
            foreach (var player in match.Players) Assert.IsFalse(player.isBot && player.role == PlayerRole.Hunter, "and comes off the roster");
            me.RestoreRecoveryStateServer(record);   // what TryRestorePlayerServer does for the returning player
            match.SyncPlayerStatsServer(me);
            yield return GameFrames(3);
            Assert.AreEqual(PlayerRole.Hunter, me.Role.Value);
            Assert.IsTrue(me.IsAlive.Value);
            Assert.AreEqual(MatchPhase.Playing, match.Phase.Value, "and the match is still on");

            // ---- A Diddy who quit: nobody to hand back to, the AI keeps the role ----
            var quit = me.CaptureRecoveryState(); quit.name = "Quitter"; quit.previousClientId = 78;
            me.ResetForMatchServer(PlayerRole.Spectator, me.transform.position + Vector3.back * 6f, 0f);
            match.SyncPlayerStatsServer(me);
            match.OrderStandInDiddyServer(78, quit, false);
            yield return GameFrames(4);
            var keeper = NetworkPlayerCharacter.MechanicsActors.FirstOrDefault(c => c != null && c.IsSpawned && c.IsBot.Value && c.Role.Value == PlayerRole.Hunter);
            Assert.IsNotNull(keeper, "the AI took over from the one who quit");
            match.RetireStandInServer(78, quit.Clone());
            yield return GameFrames(3);
            Assert.IsTrue(keeper != null && keeper.IsSpawned && keeper.Role.Value == PlayerRole.Hunter, "and stays: his place was never held");
            Assert.AreEqual(MatchPhase.Playing, match.Phase.Value);
        }
    }
}
#endif
