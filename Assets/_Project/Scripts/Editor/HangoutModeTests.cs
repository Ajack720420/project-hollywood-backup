#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class HangoutRulesTests
    {
        [Test]
        public void HangoutsTakePeopleAnyTimeAndStraightIntoPlay()
        {
            Assert.IsTrue(HangoutRules.AcceptsFreshPlayers(false, true), "a hangout in progress still takes friends");
            Assert.IsTrue(HangoutRules.AcceptsFreshPlayers(true, false), "a lobby takes people as before");
            Assert.IsFalse(HangoutRules.AcceptsFreshPlayers(false, false), "a real match in progress does not");
            Assert.IsFalse(HangoutRules.ArrivesAsSpectator(true, true, false), "at a hangout you're straight in");
            Assert.IsTrue(HangoutRules.ArrivesAsSpectator(true, false, false), "mid-match you watch, as before");
            Assert.IsFalse(HangoutRules.ArrivesAsSpectator(false, false, false));
        }

        [Test]
        public void HangoutVoiceIsOnePartyLine()
        {
            bool round = HangoutRules.RoundVoice(true, true);
            Assert.IsFalse(VoiceRoutingRules.UseProximity(round, true, false), "everyone hears everyone at a hangout");
            Assert.IsFalse(VoiceRoutingRules.MuteGroupOutput(round, true, false));
            Assert.IsTrue(VoiceRoutingRules.UseProximity(HangoutRules.RoundVoice(true, false), true, false), "a real round keeps proximity voice");
        }

        [Test]
        public void HangoutsArePrivateAndNamedForTheHost()
        {
            Assert.IsTrue(HangoutRules.PrivateSession(true));
            Assert.IsFalse(HangoutRules.PrivateSession(false), "public matches stay public");
            Assert.AreEqual("Hangout · Dre", HangoutRules.SessionName("Dre"));
            Assert.AreEqual("Hangout · Host", HangoutRules.SessionName(" "));
            Assert.AreEqual("Hanging out · Mansion (3/5)", ProjectHollywood.Platform.PlatformPresenceRules.Describe(true, MatchPhase.Playing, RoundStage.None, "Mansion", 3, 5, true));
        }

        [TestCase(0f, "00:00")]
        [TestCase(75.9f, "01:15")]
        [TestCase(3599f, "59:59")]
        [TestCase(3725f, "1:02:05")]
        public void TheClockCountsTimeHangingOut(float seconds, string shown) => Assert.AreEqual(shown, HangoutRules.Elapsed(seconds));

        [Test]
        public void WarpCyclesThroughFriendsAndSkipsYou()
        {
            ulong[] people = { 3, 5, 9 };
            Assert.AreEqual(0, HangoutRules.NextFriend(people, 1, ulong.MaxValue), "first warp goes to the first friend");
            Assert.AreEqual(1, HangoutRules.NextFriend(people, 1, 3));
            Assert.AreEqual(2, HangoutRules.NextFriend(people, 1, 5));
            Assert.AreEqual(0, HangoutRules.NextFriend(people, 1, 9), "and wraps round");
            Assert.AreEqual(2, HangoutRules.NextFriend(people, 5, 3), "never to yourself");
            Assert.AreEqual(-1, HangoutRules.NextFriend(new ulong[] { 5 }, 5, ulong.MaxValue));
            Assert.AreEqual(-1, HangoutRules.NextFriend(new ulong[0], 5, ulong.MaxValue));
        }

        [Test]
        public void WarpSpotsCircleTheFriendStartingBehindThem()
        {
            Vector3 friend = new Vector3(4, 1, -2);
            Vector3 behind = HangoutRules.WarpSpot(friend, 0f, 0);
            Assert.AreEqual(HangoutRules.WarpDistance, Vector3.Distance(friend, behind), 1e-4f);
            Assert.Less(behind.z, friend.z, "facing +z, behind is -z");
            for (int i = 0; i < HangoutRules.WarpAttempts; i++)
            {
                Vector3 spot = HangoutRules.WarpSpot(friend, 37f, i);
                Assert.AreEqual(friend.y, spot.y, 1e-4f, "same floor as the friend");
                Assert.AreEqual(HangoutRules.WarpDistance, Vector3.Distance(friend, spot), 1e-4f);
            }
        }

        [Test]
        public void ArrivalsAndDeparturesAreCalledOut()
        {
            Assert.AreEqual("KAI PULLED UP", HangoutRules.Arrived("Kai"));
            Assert.AreEqual("KAI DIPPED", HangoutRules.Left(" Kai "));
            Assert.AreEqual("SOMEBODY PULLED UP", HangoutRules.Arrived(""));
        }

        [Test]
        public void ASlapThrowsLessThanABat()
        {
            Assert.Less(HangoutRules.SlapSpeed, HangoutRules.BatSpeed);
            Assert.Less(HangoutRules.SlapUp, HangoutRules.BatUp);
            Assert.Greater(HangoutRules.RespawnSeconds, 1f);
        }
    }

    public sealed partial class ControllerMenuPlayTests
    {
        // A whole hangout on this PC: no Diddy, no clock (it counts up), straight into play; a slap throws a friend without
        // hurting them, warp and respawn work, and the host turns it into a real match from the pause menu.
        [UnityTest, Timeout(300000)]
        public IEnumerator HangoutRunsWithNoDiddyNoClockAndSlaps()
        {
            // The menu entry and its page.
            GameObject.Find("Nav_HANGOUT").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            Assert.IsNotNull(GameObject.Find("HostHangoutBtn"), "the hangout page offers an internet host");
            Assert.IsNotNull(GameObject.Find("HostHangoutLanBtn"));
            Assert.IsNotNull(GameObject.Find("JoinHangoutBtn"));
            float settle = Time.realtimeSinceStartup + .4f;
            while (Time.realtimeSinceStartup < settle) yield return null;
            CaptureMenu("hangout_page", "MainMenuCanvas");

            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 18811, "NetworkTest", hangout: true);
            yield return Until(() => start.IsCompleted, "Hangout host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            Assert.IsTrue(HangoutSession.Hosting);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Hangout scene did not load");
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "the hangout never opened on its own (nobody should have to ready up)", 30);
            Assert.IsTrue(match.HangoutMode.Value);
            Assert.IsTrue(MatchStateNetwork.HangoutLive);
            Assert.IsTrue(match.AcceptsFreshPlayers, "friends can drop in mid-hangout");
            Assert.IsFalse(match.VoiceChannelId.Value.IsEmpty, "a hangout opens a voice channel");
            Assert.AreEqual(ulong.MaxValue, match.HunterClientId.Value, "nobody is Diddy");
            Assert.AreEqual(RoundStage.None, match.CurrentRound.Value);
            var local = NetworkPlayerCharacter.LocalPlayer;
            Assert.AreEqual(PlayerRole.Survivor, local.Role.Value);
            Assert.IsTrue(local.IsAlive.Value);
            Assert.IsFalse(Object.FindObjectsByType<NetworkPlayerCharacter>().Any(c => c.IsSpawned && c.Role.Value == PlayerRole.Hunter), "no Diddy anywhere");
            Assert.IsFalse(match.ReceiptMode.Value, "no receipts at a hangout");
            Assert.AreEqual(DiddyDare.None, DiddyDares.Mine, "no dares at a hangout");

            // The clock counts up.
            float clock = match.PhaseTimer.Value;
            float wait = Time.realtimeSinceStartup + 1.2f;
            while (Time.realtimeSinceStartup < wait) yield return null;
            Assert.Greater(match.PhaseTimer.Value, clock, "a hangout's clock counts time spent, not time left");
            Assert.AreEqual(MatchPhase.Playing, match.Phase.Value, "and it never ends");
            yield return Until(() => Object.FindObjectsByType<UnityEngine.UI.Text>().Any(t => t.text == "HANGING OUT" && t.isActiveAndEnabled), "the HUD never said HANGING OUT", 5);

            // A friend arrives mid-hangout straight in as a guest (a bot stands in for them, its brain switched off).
            var friend = match.SpawnBotSurvivorServer();
            Assert.IsNotNull(friend, "room for a friend");
            friend.GetComponent<SurvivorBotController>().enabled = false;
            yield return null;
            Assert.AreEqual(PlayerRole.Survivor, friend.Role.Value, "arrives as a guest, not a spectator");
            Assert.IsTrue(friend.IsAlive.Value);

            // A slap throws them (a ragdoll) and does no damage.
            int fullHealth = GameConfig.Instance.survivorMaxHealth;
            Vector3 front = local.transform.position + local.transform.forward * 1.1f;
            friend.TeleportServer(front, local.transform.eulerAngles.y + 180f);
            yield return null; yield return null;
            local.PerformPrimaryAttackServer();
            yield return Until(() => friend.IsKnockedDown, "the slap never threw the friend", 4);
            Assert.AreEqual(fullHealth, friend.Health.Value, "slaps don't hurt");
            Assert.IsTrue(friend.IsAlive.Value);
            Assert.AreEqual(fullHealth, local.Health.Value);
            yield return Until(() => !friend.IsKnockedDown, "the friend never got back up", 10);

            // Warp next to them.
            friend.TeleportServer(match.GetSpawnPositionForRole(PlayerRole.Survivor, 3, out float yaw), yaw);
            yield return null;
            var warpedTo = local.WarpToFriendServer();
            Assert.AreEqual(friend, warpedTo);
            Assert.Less(Vector3.Distance(local.transform.position, friend.transform.position), HangoutRules.WarpDistance + .6f, "warped next to the friend");

            // Anyone who goes down is back up a few seconds later.
            friend.IsAlive.Value = false;
            yield return Until(() => friend.IsAlive.Value, "a downed friend never got back up at a hangout", HangoutRules.RespawnSeconds + 6f);
            Assert.AreEqual(MatchPhase.Playing, match.Phase.Value, "going down never ends a hangout");
            Assert.AreEqual(PlayerRole.Survivor, friend.Role.Value);

            // The pause menu's HANGOUT page: the code, copy, warp, back to spawn, and for the host a real match.
            PlayerMenuUI.Instance.OpenPause();
            Assert.AreEqual(1f, Time.timeScale, "a hangout never freezes time");
            Assert.IsNotNull(GameObject.Find("HangoutButton"));
            StringAssert.Contains("HANGOUT", GameObject.Find("LeaveSessionButton").GetComponentInChildren<UnityEngine.UI.Text>().text);
            GameObject.Find("HangoutButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            Assert.IsNotNull(GameObject.Find("WarpToFriendButton"));
            Assert.IsNotNull(GameObject.Find("BackToSpawnButton"));
            Assert.IsNotNull(GameObject.Find("InviteHangoutButton"));
            GUIUtility.systemCopyBuffer = "";
            GameObject.Find("CopyHangoutCodeButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            StringAssert.EndsWith(":18811", GUIUtility.systemCopyBuffer, "COPY INVITE CODE copies the address friends join");
            settle = Time.realtimeSinceStartup + .3f;
            while (Time.realtimeSinceStartup < settle) yield return null;
            CaptureMenu("hangout_pause");
            GameObject.Find("StartMatchFromHangoutButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            Assert.IsFalse(PlayerMenuUI.IsOpen);
            Assert.AreEqual(MatchPhase.WaitingForPlayers, match.Phase.Value, "everyone goes to the lobby to ready up");
            Assert.IsFalse(match.HangoutMode.Value);
            Assert.IsFalse(MatchStateNetwork.HangoutLive);
            Assert.IsFalse(match.AllHumansReady, "people ready up for the real match themselves");
            yield return Until(() => GameObject.Find("ReadyButton") != null, "the lobby never came up", 10);
        }
    }
}
#endif
