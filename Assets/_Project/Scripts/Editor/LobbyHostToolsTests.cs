#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Networking;
using ProjectHollywood.Platform;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectHollywood.Editor.Tests
{
    // Platform-services layer, host kick and the lobby's share buttons (Phase 1 leftovers).
    public sealed class LobbyHostToolsTests
    {
        [Test]
        public void PcInviteCopiesTheCodeAndSaysWhereFriendsEnterIt()
        {
            var copied = new List<string>();
            var pc = new PcPlatformServices(copied.Add);
            Assert.AreEqual("PC", pc.PlatformName);
            Assert.AreEqual("", pc.LocalDisplayName, "plain PC has no store account name");
            var internet = pc.InviteFriend(new PlatformInvite(" ABC123 ", true));
            Assert.IsTrue(internet.Sent);
            StringAssert.Contains("ABC123", internet.Message);
            StringAssert.Contains("JOIN CODE", internet.Message);
            var lan = pc.InviteFriend(new PlatformInvite("192.168.1.4:7777", false));
            StringAssert.Contains("LAN", lan.Message);
            var none = pc.InviteFriend(new PlatformInvite("  ", true));
            Assert.IsFalse(none.Sent, "nothing to invite to before the lobby has a code");
            CollectionAssert.AreEqual(new[] { "ABC123", "192.168.1.4:7777" }, copied);
        }

        [Test]
        public void PcAchievementsAndPresenceStayLocalAndBounded()
        {
            var pc = new PcPlatformServices(_ => { });
            pc.UnlockAchievement("ACH_FIRST_ESCAPE");
            pc.UnlockAchievement("ACH_FIRST_ESCAPE");
            pc.UnlockAchievement("not valid!");
            pc.UnlockAchievement(null);
            pc.UnlockAchievement(new string('A', PlatformServices.MaxAchievementIdLength + 1));
            CollectionAssert.AreEquivalent(new[] { "ACH_FIRST_ESCAPE" }, pc.UnlockedAchievements);
            pc.SetRichPresence(" In a lobby\n· Mansion ");
            Assert.AreEqual("In a lobby · Mansion", pc.RichPresence);
            pc.SetRichPresence(new string('x', 300));
            Assert.AreEqual(PlatformServices.MaxPresenceLength, pc.RichPresence.Length);
            pc.SetRichPresence(null);
            Assert.AreEqual("", pc.RichPresence);
        }

        [Test]
        public void LocatorDefaultsToPcAndAStoreAdapterSlotsInBehindIt()
        {
            try
            {
                PlatformServices.Install(null);
                Assert.IsInstanceOf<PcPlatformServices>(PlatformServices.Current);
                Assert.AreEqual("Typed", PlatformServices.DefaultPlayerName("Typed"));
                var store = new RecordingPlatform { LocalDisplayName = "<Steam>Name\n" };
                PlatformServices.Install(store);
                Assert.AreSame(store, PlatformServices.Current);
                Assert.AreEqual("SteamName", PlatformServices.DefaultPlayerName("Typed"), "store names are cleaned like typed ones");
                PlatformServices.Install(null);
                Assert.IsInstanceOf<PcPlatformServices>(PlatformServices.Current);
            }
            finally { PlatformServices.Install(null); }
        }

        [Test]
        public void PresenceDescribesMenuLobbyRoundAndResults()
        {
            Assert.AreEqual("In the main menu", PlatformPresenceRules.Describe(false, MatchPhase.Playing, RoundStage.Round1, "Mansion", 3, 5));
            Assert.AreEqual("In a lobby · Mansion (2/5)", PlatformPresenceRules.Describe(true, MatchPhase.WaitingForPlayers, RoundStage.None, "Mansion", 2, 5));
            Assert.AreEqual("In a lobby · Mansion (5/5)", PlatformPresenceRules.Describe(true, MatchPhase.Countdown, RoundStage.None, "PrototypeMansion", 5, 5));
            Assert.AreEqual("In a match · Detroit Neighborhood · Round 2 of 3", PlatformPresenceRules.Describe(true, MatchPhase.Playing, RoundStage.Round2, "DetroitNeighborhood", 4, 5));
            Assert.AreEqual("Match results · Test Arena", PlatformPresenceRules.Describe(true, MatchPhase.Results, RoundStage.Round3, "NetworkTest", 3, 5));
            Assert.AreEqual("In a match · Freak Off: The Game", PlatformPresenceRules.Describe(true, MatchPhase.RoundTransition, RoundStage.None, "Unknown", 1, 5));
        }

        [Test]
        public void HostMayOnlyKickConnectedGuestsWhileTheLobbyIsOpen()
        {
            const ulong host = 0, guest = 3;
            Assert.IsTrue(NetKickRules.CanKick(MatchPhase.WaitingForPlayers, guest, host, false, true));
            Assert.IsTrue(NetKickRules.CanKick(MatchPhase.Countdown, guest, host, false, true));
            Assert.IsFalse(NetKickRules.CanKick(MatchPhase.WaitingForPlayers, host, host, false, true), "the host cannot remove itself");
            Assert.IsFalse(NetKickRules.CanKick(MatchPhase.WaitingForPlayers, 9001, host, true, true), "bots are excluded");
            Assert.IsFalse(NetKickRules.CanKick(MatchPhase.WaitingForPlayers, guest, host, false, false), "a reconnecting slot is not a connection");
            Assert.IsFalse(NetKickRules.CanKick(MatchPhase.Playing, guest, host, false, true));
            Assert.IsFalse(NetKickRules.CanKick(MatchPhase.RoundTransition, guest, host, false, true));
            Assert.IsFalse(NetKickRules.CanKick(MatchPhase.Results, guest, host, false, true));
        }

        [Test]
        public void KickReasonsAreRecognisedSoTheGuestNeitherReconnectsNorRetries()
        {
            Assert.IsTrue(NetKickRules.IsKickReason(NetKickRules.KickedReason));
            Assert.IsTrue(NetKickRules.IsKickReason(NetKickRules.BannedReason));
            Assert.IsTrue(NetKickRules.IsKickReason("Disconnected: " + NetKickRules.KickedReason));
            Assert.IsFalse(NetKickRules.IsKickReason("The host ended the session."));
            Assert.IsFalse(NetKickRules.IsKickReason("Too many connection attempts. Wait a moment and try again."));
            Assert.IsFalse(NetKickRules.IsKickReason(null));
            Assert.LessOrEqual(NetKickRules.BannedReason.Length, NetConnectionAdmissionPolicy.MaxRejectionReasonLength);
        }

        [Test]
        public void KickListBansOnePeerBrieflyAndStaysBounded()
        {
            var list = new NetKickList();
            list.Ban("peer-a", 10f);
            Assert.IsTrue(list.IsBanned("peer-a", 10f));
            Assert.IsTrue(list.IsBanned("peer-a", 10f + NetKickList.BanSeconds - .01f));
            Assert.IsFalse(list.IsBanned("peer-a", 10f + NetKickList.BanSeconds), "the ban ends");
            Assert.IsFalse(list.IsBanned("peer-a", 5f), "a clock from a new server lifetime does not keep it");
            Assert.IsFalse(list.IsBanned("peer-b", 11f), "other guests are unaffected");
            list.Ban(null, 11f); list.Ban("", 11f);
            Assert.IsFalse(list.IsBanned(null, 11f));
            Assert.AreEqual(1, list.Count);
            list.Clear();
            Assert.AreEqual(0, list.Count);
            list.Ban("peer-c", 12.345678f);
            Assert.IsTrue(list.IsBanned("peer-c", 12.345678f), "banned from the moment it is set, whatever the float rounding");

            var full = new NetKickList();
            for (int i = 0; i < NetKickList.MaxEntries + 5; i++) full.Ban("p" + i, 20f + i * .01f);
            Assert.AreEqual(NetKickList.MaxEntries, full.Count);
            Assert.IsTrue(full.IsBanned("p" + (NetKickList.MaxEntries + 4), 21f), "the newest ban is kept");
            Assert.IsFalse(full.IsBanned("p0", 21f), "the ban closest to ending makes room");
            full.Ban("q", 20f + NetKickList.BanSeconds + 1f);
            Assert.AreEqual(1, full.Count, "expired bans are pruned");
        }

        [Test]
        public void CopiedCodeIsTheRelayCodeOrTheLanEndpoint()
        {
            Assert.AreEqual("ABC123", SessionController.ShareableCode(SessionMode.MultiplayerRelay, " ABC123 ", () => throw new AssertionException("relay never looks up the LAN")));
            Assert.AreEqual("192.168.1.20:7777", SessionController.ShareableCode(SessionMode.LocalDirect, "127.0.0.1:7777", () => "192.168.1.20"));
            Assert.AreEqual("10.0.0.5:7777", SessionController.ShareableCode(SessionMode.LocalDirect, "10.0.0.5:7777", () => "192.168.1.20"));
            Assert.AreEqual("", SessionController.ShareableCode(SessionMode.LocalDirect, null, () => "192.168.1.20"));
        }
    }

    internal sealed class RecordingPlatform : IPlatformServices
    {
        public readonly List<PlatformInvite> Invites = new List<PlatformInvite>();
        public string Presence;
        public string PlatformName => "Test store";
        public string LocalDisplayName { get; set; } = "";
        public PlatformInviteResult InviteFriend(PlatformInvite invite) { Invites.Add(invite); return new PlatformInviteResult(true, "Test store invite sent."); }
        public void UnlockAchievement(string achievementId) { }
        public void SetRichPresence(string status) => Presence = status;
    }

    // Real lobby: share buttons and host tools reached with a controller, kick guards, rejoin ban at approval.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest]
        public IEnumerator LobbyShareButtonsAndHostKickToolsWorkFromAController()
        {
            string clipboard = GUIUtility.systemCopyBuffer;
            var store = new RecordingPlatform();
            try
            {
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                var session = SessionController.Instance;
                var host = session.StartLocalHostAsync("127.0.0.1", 18541, "NetworkTest");
                yield return Until(() => host.IsCompleted, "Local host operation timed out");
                Assert.IsTrue(host.Result.success, host.Result.errorMessage);
                yield return Until(() => NetworkPlayerCharacter.LocalPlayer != null && MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.IsSpawned && GameObject.Find("ReadyButton") != null, "Lobby did not load");
                yield return Send(new GamepadState());
                var match = MatchStateNetwork.Instance;
                Assert.AreEqual("ReadyButton", Selected());
                string code = session.CopyableJoinCode;
                StringAssert.EndsWith(":18541", code);

                // Ready → Change role → Change character → Copy code → Invite.
                yield return Tap(GamepadButton.DpadDown);
                yield return Tap(GamepadButton.DpadDown);
                Assert.AreEqual("LobbyCharacterButton", Selected());
                yield return Tap(GamepadButton.DpadDown);
                Assert.AreEqual("CopyJoinCodeButton", Selected());
                GUIUtility.systemCopyBuffer = "";
                yield return Tap(GamepadButton.South);
                Assert.AreEqual(code, GUIUtility.systemCopyBuffer);
                StringAssert.Contains(code, ToastText());

                PlatformServices.Install(store);
                yield return Tap(GamepadButton.DpadDown);
                Assert.AreEqual("InviteButton", Selected());
                yield return Tap(GamepadButton.South);
                Assert.AreEqual(1, store.Invites.Count, "INVITE goes through the platform layer");
                Assert.AreEqual(code, store.Invites[0].JoinCode);
                Assert.IsFalse(store.Invites[0].InternetSession);
                Assert.AreEqual("Test store invite sent.", ToastText());
                yield return Until(() => store.Presence == "In a lobby · Test Arena (1/5)", "Rich presence did not reach the installed store");

                // Alone, or with a bot, there is nobody the host may remove.
                Assert.IsNull(GameObject.Find("LobbyHostTools"));
                match.SpawnBotSurvivorServer();
                yield return null; yield return null;
                Assert.IsNull(GameObject.Find("LobbyHostTools"), "bots are never offered for removal");
                ulong botId = 0;
                foreach (var player in match.Players) if (player.isBot) botId = player.clientId;
                Assert.IsFalse(session.KickPlayerServer(botId), "bots cannot be kicked");
                Assert.IsFalse(session.KickPlayerServer(NetworkManager.ServerClientId), "the host cannot kick itself");
                Assert.AreEqual(2, match.Players.Count);

                // A guest row (no real connection behind it) gets a REMOVE button the controller can reach.
                match.Players.Add(new PlayerSessionData { clientId = 77, playerName = "Ghost", isConnected = true, role = PlayerRole.Survivor });
                yield return Until(() => GameObject.Find("KickPlayerButton0") != null, "REMOVE button did not appear for a guest");
                yield return Send(new GamepadState());
                Assert.AreEqual("InviteButton", Selected(), "re-wiring for a new guest keeps the current focus");
                yield return Tap(GamepadButton.DpadDown);
                Assert.AreEqual("KickPlayerButton0", Selected());
                StringAssert.Contains("REMOVE  Ghost", KickLabel());
                yield return Tap(GamepadButton.South);
                StringAssert.StartsWith("CONFIRM", KickLabel(), "the first press only arms the kick");
                Assert.AreEqual(3, match.Players.Count);
                yield return Tap(GamepadButton.South);
                Assert.AreEqual("Could not remove Ghost.", ToastText(), "the server refuses ids without a live connection");
                for (int i = match.Players.Count - 1; i >= 0; i--) if (match.Players[i].clientId == 77) match.Players.RemoveAt(i);
                yield return Until(() => GameObject.Find("LobbyHostTools") == null, "REMOVE panel did not hide");
                yield return Send(new GamepadState());
                Assert.IsNotNull(EventSystem.current.currentSelectedGameObject, "focus survives the button going away");
                Assert.IsTrue(EventSystem.current.currentSelectedGameObject.activeInHierarchy);

                // A kicked guest's ticket peer is refused at approval; other guests are still let in.
                var kickList = (NetKickList)typeof(SessionController).GetField("_kickList", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(session);
                var kicked = JoinTicket.Create("Kicked", PlayerRole.Survivor);
                kickList.Ban(kicked.peer, Time.unscaledTime);
                var refused = new NetworkManager.ConnectionApprovalResponse();
                NetworkManager.Singleton.ConnectionApprovalCallback(new NetworkManager.ConnectionApprovalRequest { ClientNetworkId = 4242, Payload = kicked.Encode() }, refused);
                Assert.IsFalse(refused.Approved);
                Assert.AreEqual(NetKickRules.BannedReason, refused.Reason);
                Assert.AreEqual(0, session.ReservedConnectionCount, "a refused guest holds no slot");
                var other = new NetworkManager.ConnectionApprovalResponse();
                NetworkManager.Singleton.ConnectionApprovalCallback(new NetworkManager.ConnectionApprovalRequest { ClientNetworkId = 4243, Payload = JoinTicket.Create("Other", PlayerRole.Survivor).Encode() }, other);
                Assert.IsTrue(other.Approved, other.Reason);

                // On the guest's side a kick ends the session: no automatic reconnect, no RECONNECT button.
                NetworkManager.Singleton.Shutdown();
                yield return Until(() => !NetworkManager.Singleton.ShutdownInProgress && !NetworkManager.Singleton.IsListening, "Host did not stop");
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(SessionController).GetField("_everConnected", flags).SetValue(session, true);
                typeof(SessionController).GetField("_lastJoinAddress", flags).SetValue(session, "127.0.0.1");
                typeof(SessionController).GetMethod("HandleOwnerConnectionLost", flags).Invoke(session, new object[] { NetKickRules.KickedReason });
                Assert.IsFalse(session.IsReconnecting, "a removed guest must not reconnect on its own");
                Assert.IsFalse(session.CanRetryConnection, "a removed guest is not offered RECONNECT");
            }
            finally
            {
                PlatformServices.Install(null);
                GUIUtility.systemCopyBuffer = clipboard;
            }
        }

        private static string Selected() => EventSystem.current.currentSelectedGameObject != null ? EventSystem.current.currentSelectedGameObject.name : "<none>";
        private static string ToastText() { var toast = GameObject.Find("LobbyToastText"); return toast != null ? toast.GetComponent<Text>().text : "<no toast>"; }
        private static string KickLabel() => GameObject.Find("KickPlayerButton0").GetComponentInChildren<Text>().text;
    }
}
#endif
