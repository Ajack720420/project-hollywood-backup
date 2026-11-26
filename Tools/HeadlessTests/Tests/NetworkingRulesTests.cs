using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Networking;
using ProjectHollywood.Platform;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>Host-side admission, moderation and session-browser policy, plus the wire ordering of movement.</summary>
    public sealed class NetworkingRulesTests
    {
        [SetUp]
        public void ResetPrefs() => PlayerPrefs.DeleteAll();

        // ------------------------------------------------------------------ movement ordering

        [Test]
        public void SequenceComparisonSurvivesWraparound()
        {
            Assert.IsTrue(MovementProtocol.Newer(2, 1));
            Assert.IsFalse(MovementProtocol.Newer(1, 2));
            Assert.IsFalse(MovementProtocol.Newer(5, 5));
            Assert.IsTrue(MovementProtocol.Newer(0, uint.MaxValue), "0 follows uint.MaxValue after wraparound");
            Assert.IsTrue(MovementProtocol.Newer(3, uint.MaxValue - 3));
            Assert.IsFalse(MovementProtocol.Newer(uint.MaxValue, 3));
        }

        [Test]
        public void SnapshotOrderDropsDuplicatesStaleAndZeroSerials()
        {
            var order = new MovementSnapshotOrder();
            Assert.IsFalse(order.TryAccept(0), "0 means unset");
            Assert.IsTrue(order.TryAccept(10));
            Assert.IsFalse(order.TryAccept(10), "duplicate");
            Assert.IsFalse(order.TryAccept(9), "arrived late");
            Assert.IsTrue(order.TryAccept(11));
            Assert.AreEqual(11u, order.Serial);

            var wrapping = new MovementSnapshotOrder();
            Assert.IsTrue(wrapping.TryAccept(uint.MaxValue));
            Assert.IsTrue(wrapping.TryAccept(1), "serials keep flowing across the wrap (0 is skipped)");
        }

        [Test]
        public void MovementCommandsWithBadNumbersAreInvalid()
        {
            var good = new MovementCommand { sequence = 1, move = new Vector2(.5f, 1), yaw = 90 };
            Assert.IsTrue(MovementProtocol.Valid(good));
            var c = good; c.sequence = 0; Assert.IsFalse(MovementProtocol.Valid(c), "sequence 0");
            c = good; c.yaw = float.NaN; Assert.IsFalse(MovementProtocol.Valid(c), "NaN yaw");
            c = good; c.yaw = 2e6f; Assert.IsFalse(MovementProtocol.Valid(c), "absurd yaw");
            c = good; c.move = new Vector2(float.PositiveInfinity, 0); Assert.IsFalse(MovementProtocol.Valid(c), "infinite input");
            Assert.IsFalse(MovementProtocol.NeedsCorrection(Vector3.zero, new Vector3(.03f, 0, 0)), "3 cm is within tolerance");
            Assert.IsTrue(MovementProtocol.NeedsCorrection(Vector3.zero, new Vector3(.05f, 0, 0)));
        }

        // ------------------------------------------------------------------ connection attempt limiter

        [Test]
        public void AttemptGuardLimitsEachGuestPerWindowAndResetsAfterIt()
        {
            var guard = new NetConnectionAttemptGuard();
            for (int i = 0; i < NetConnectionAttemptGuard.MaxAttemptsPerWindow; i++) Assert.IsTrue(guard.TryAdmit("peer-a", 1));
            Assert.IsFalse(guard.TryAdmit("peer-a", 2));
            Assert.IsTrue(guard.TryAdmit("peer-b", 2), "one noisy guest must not block another");
            Assert.AreEqual(1, guard.RateLimitedCount);
            Assert.IsTrue(guard.TryAdmit("peer-a", 1 + NetConnectionAttemptGuard.WindowSeconds), "a new window starts");
            Assert.IsTrue(guard.TryAdmit("peer-a", 0), "a clock that went backwards starts a new window instead of locking out");
        }

        [Test]
        public void AttemptGuardCollapsesSourcePortsButKeepsIpv6Addresses()
        {
            var guard = new NetConnectionAttemptGuard();
            for (int port = 0; port < NetConnectionAttemptGuard.MaxAttemptsPerWindow; port++) guard.TryAdmit($"10.0.0.5:{50000 + port}", 1);
            Assert.IsFalse(guard.TryAdmit("10.0.0.5:60000", 1), "changing the source port is the same host");
            Assert.AreEqual(1, guard.TrackedAddressCount);

            for (int port = 0; port < NetConnectionAttemptGuard.MaxAttemptsPerWindow; port++) guard.TryAdmit($"[fe80::1]:{port + 1}", 1);
            Assert.IsFalse(guard.TryAdmit("[fe80::1]:9", 1));
            Assert.IsTrue(guard.TryAdmit("fe80::2", 1), "bare IPv6 is not mistaken for host:port");
        }

        [Test]
        public void AttemptGuardTableIsBoundedAndForgetsExpiredEntries()
        {
            var guard = new NetConnectionAttemptGuard();
            for (int i = 0; i < NetConnectionAttemptGuard.MaxTrackedAddresses; i++) Assert.IsTrue(guard.TryAdmit($"peer-{i}", 1));
            Assert.IsFalse(guard.TryAdmit("one-too-many", 1));
            Assert.AreEqual(1, guard.CapacityLimitedCount);
            Assert.IsTrue(guard.TryAdmit("later", 1 + NetConnectionAttemptGuard.WindowSeconds), "expired entries free their slots");
            Assert.AreEqual(1, guard.TrackedAddressCount);
            Assert.DoesNotThrow(() => guard.TryAdmit(new string('x', 10000), 50));
            Assert.DoesNotThrow(() => guard.TryAdmit(null, 50));
        }

        // ------------------------------------------------------------------ kicks

        [Test]
        public void KickedGuestsStayOutForTheBanWindowOnly()
        {
            var bans = new NetKickList();
            bans.Ban("peer", 100);
            Assert.IsTrue(bans.IsBanned("peer", 100));
            Assert.IsTrue(bans.IsBanned("peer", 100 + NetKickList.BanSeconds - 1));
            Assert.IsFalse(bans.IsBanned("peer", 100 + NetKickList.BanSeconds));
            Assert.IsFalse(bans.IsBanned("peer", 50), "a new server lifetime with a reset clock ends old bans");
            Assert.IsFalse(bans.IsBanned("other", 100));
            Assert.IsFalse(bans.IsBanned(null, 100));
        }

        [Test]
        public void KickListDropsTheOldestBanWhenFull()
        {
            var bans = new NetKickList();
            for (int i = 0; i < NetKickList.MaxEntries; i++) bans.Ban($"peer-{i}", i * .1f);
            bans.Ban("newest", 10);
            Assert.AreEqual(NetKickList.MaxEntries, bans.Count);
            Assert.IsFalse(bans.IsBanned("peer-0", 10), "the oldest ban made room");
            Assert.IsTrue(bans.IsBanned("peer-1", 10));
            Assert.IsTrue(bans.IsBanned("newest", 10));
        }

        [Test]
        public void OnlyConnectedHumanGuestsCanBeKickedAndOnlyBeforeTheMatch()
        {
            Assert.IsTrue(NetKickRules.CanKick(MatchPhase.WaitingForPlayers, 3, 0, false, true));
            Assert.IsTrue(NetKickRules.CanKick(MatchPhase.Countdown, 3, 0, false, true));
            Assert.IsFalse(NetKickRules.CanKick(MatchPhase.Playing, 3, 0, false, true));
            Assert.IsFalse(NetKickRules.CanKick(MatchPhase.WaitingForPlayers, 0, 0, false, true), "the host");
            Assert.IsFalse(NetKickRules.CanKick(MatchPhase.WaitingForPlayers, 3, 0, true, true), "a bot");
            Assert.IsFalse(NetKickRules.CanKick(MatchPhase.WaitingForPlayers, 3, 0, false, false), "already gone");
            Assert.IsTrue(NetKickRules.IsKickReason(NetKickRules.KickedReason));
            Assert.IsTrue(NetKickRules.IsKickReason(NetKickRules.BannedReason));
        }

        // ------------------------------------------------------------------ guest disconnects

        [Test]
        public void EveryRefusalTheHostSendsIsClassifiedCorrectly()
        {
            GuestDisconnectOutcome Classify(string reason) => NetDisconnectRules.Classify(reason, false, false, true, true, false);

            Assert.AreEqual(GuestDisconnectOutcome.Kicked, Classify(NetKickRules.KickedReason));
            Assert.AreEqual(GuestDisconnectOutcome.Kicked, Classify(NetKickRules.BannedReason));
            Assert.AreEqual(GuestDisconnectOutcome.Refused, Classify(NetDisconnectRules.MatchStartedReason));
            Assert.AreEqual(GuestDisconnectOutcome.Refused, Classify(NetDisconnectRules.CredentialsRejectedReason));
            Assert.AreEqual(GuestDisconnectOutcome.Refused, Classify(NetDisconnectRules.SessionFullReason(5)));
            var mismatch = NetConnectionAdmissionPolicy.Evaluate("P0", "B", "P1", "B");
            Assert.AreEqual(GuestDisconnectOutcome.Refused, Classify(mismatch.RejectionReason), "a version mismatch must not retry forever");
            // These clear on their own, so a dropped guest keeps trying.
            Assert.AreEqual(GuestDisconnectOutcome.StartReconnect, Classify(NetDisconnectRules.RateLimitedReason));
            Assert.AreEqual(GuestDisconnectOutcome.StartReconnect, Classify(NetDisconnectRules.AlreadyConnectedReason));
            Assert.AreEqual(GuestDisconnectOutcome.StartReconnect, Classify("[ProtocolTimeout] Connection closed due to timed out."));
        }

        [Test]
        public void FinalOutcomesLeaveTheInternetLobbyAndRetriesDoNot()
        {
            foreach (GuestDisconnectOutcome outcome in System.Enum.GetValues(typeof(GuestDisconnectOutcome)))
            {
                bool final = outcome == GuestDisconnectOutcome.Kicked || outcome == GuestDisconnectOutcome.HostEnded ||
                             outcome == GuestDisconnectOutcome.Refused || outcome == GuestDisconnectOutcome.Ended;
                Assert.AreEqual(final, NetDisconnectRules.LeavesInternetSession(outcome), outcome.ToString());
            }
            Assert.AreEqual(GuestDisconnectOutcome.LeftOnPurpose, NetDisconnectRules.Classify("", true, false, true, true, false));
            Assert.AreEqual(GuestDisconnectOutcome.Ended, NetDisconnectRules.Classify("", false, false, false, true, false), "never got in");
            Assert.AreEqual(GuestDisconnectOutcome.Reconnecting, NetDisconnectRules.Classify("", false, false, true, true, true));
            Assert.AreEqual(GuestDisconnectOutcome.Kicked, NetDisconnectRules.Classify(NetKickRules.KickedReason, true, true, true, true, true),
                "a kick wins over everything else, so the guest is never offered RECONNECT");
        }

        [Test]
        public void AGuestIsToldWhyTheGameStoodStill()
        {
            Assert.IsNull(NetDisconnectRules.HostSilentNotice(0, false), "the host is talking");
            Assert.IsNull(NetDisconnectRules.HostSilentNotice(NetDisconnectRules.HostSilentNoticeSeconds - .01, true), "a packet or two late");
            Assert.IsNull(NetDisconnectRules.HostSilentNotice(double.NaN, true));
            string pc = NetDisconnectRules.HostSilentNotice(8.9, false), phone = NetDisconnectRules.HostSilentNotice(8.9, true);
            StringAssert.Contains("8 s", pc);
            StringAssert.DoesNotContain("phone", pc);
            StringAssert.Contains("phone", phone, "a phone host has usually just switched apps");
            StringAssert.Contains("999 s", NetDisconnectRules.HostSilentNotice(1e9, false));
        }

        // ------------------------------------------------------------------ lobby proofs and quick play

        [Test]
        public void LobbyProofsAreWellFormedAndMatchExactlyOneMember()
        {
            string proof = NetLobbyProofRules.NewProof();
            Assert.IsTrue(NetLobbyProofRules.IsWellFormed(proof));
            Assert.AreNotEqual(proof, NetLobbyProofRules.NewProof());

            var members = new List<(string, string)> { ("host", proof), ("alice", "other"), ("bob", proof) };
            Assert.AreEqual("bob", NetLobbyProofRules.FindMemberToRemove(proof, "host", members, out int matches), "the host is never removed");
            Assert.AreEqual(1, matches);

            members.Add(("mallory", proof)); // copied bob's proof into her own data
            Assert.IsNull(NetLobbyProofRules.FindMemberToRemove(proof, "host", members, out matches), "ambiguous proofs remove nobody");
            Assert.AreEqual(LobbyProofRemoval.Ambiguous, NetLobbyProofRules.Classify(matches));

            Assert.IsNull(NetLobbyProofRules.FindMemberToRemove(proof.ToUpperInvariant(), "host", members, out _));
            Assert.IsNull(NetLobbyProofRules.FindMemberToRemove(null, "host", members, out _));
            Assert.IsNull(NetLobbyProofRules.FindMemberToRemove(proof, "host", null, out _));
        }

        [Test]
        public void QuickPlayPrefersTheFullestJoinableLobbyDeterministically()
        {
            var listings = new[]
            {
                new PublicSessionListing { Id = "c", Name = "Charlie", Players = 2, Capacity = 5 },
                new PublicSessionListing { Id = "full", Name = "Full", Players = 5, Capacity = 5 },
                new PublicSessionListing { Id = "a", Name = "alpha", Players = 3, Capacity = 5 },
                new PublicSessionListing { Id = "b", Name = "Alpha", Players = 3, Capacity = 5 },
                new PublicSessionListing { Id = "", Name = "Broken", Players = 4, Capacity = 5 },
                null,
            };
            var ranked = NetQuickPlayRules.RankJoinable(listings).Select(l => l.Id).ToList();
            CollectionAssert.AreEqual(new[] { "a", "b", "c" }, ranked);
            CollectionAssert.AreEqual(ranked, NetQuickPlayRules.RankJoinable(listings.Reverse()).Select(l => l.Id).ToList(),
                "the order the service returns must not change the choice");
            Assert.IsEmpty(NetQuickPlayRules.RankJoinable(null));
        }

        // ------------------------------------------------------------------ Steam invites

        [Test]
        public void QuickPlayRespectsTheChosenCoopModeIncludingLegacyListingsAndFullLobbies()
        {
            var listings = new[]
            {
                new PublicSessionListing { Id = "pvp", Players = 3, Capacity = 5 },
                new PublicSessionListing { Id = "coop", AiHunter = true, Players = 2, Capacity = 4 },
                new PublicSessionListing { Id = "full-coop", AiHunter = true, Players = 4, Capacity = 4 },
            };
            CollectionAssert.AreEqual(new[] { "coop" }, NetQuickPlayRules.RankJoinable(listings, true).Select(l => l.Id));
            CollectionAssert.AreEqual(new[] { "pvp" }, NetQuickPlayRules.RankJoinable(listings, false).Select(l => l.Id));
            Assert.IsEmpty(NetQuickPlayRules.RankJoinable(new[] { listings[0] }, true));
        }

        [TestCase("+ph_join ABCD12", true, "ABCD12", true)]
        [TestCase("+ph_join abcd12", true, "ABCD12", true)]
        [TestCase("+PH_LAN 192.168.1.20:7777", true, "192.168.1.20:7777", false)]
        [TestCase("+ph_lan 127.0.0.1:7777", false, null, false)]
        [TestCase("+ph_lan 0.0.0.0:7777", false, null, false)]
        [TestCase("+ph_lan 192.168.1.256:7777", false, null, false)]
        [TestCase("+ph_lan 192.168.1.20:0", false, null, false)]
        [TestCase("+ph_lan 192.168.1.20:70000", false, null, false)]
        [TestCase("+ph_lan [::1]:7777", false, null, false)]
        [TestCase("+ph_join ABC", false, null, true)]
        [TestCase("+ph_join ABCDEFGHIJKLMNOPQ", false, null, true)]
        [TestCase("+ph_join AB;rm", false, null, true)]
        [TestCase("+ph_join", false, null, true)]
        [TestCase("+connect 1.2.3.4:27015", false, null, true)]
        [TestCase("", false, null, true)]
        public void ConnectStringsFromFriendsAreParsedStrictly(string connect, bool ok, string code, bool internet)
        {
            Assert.AreEqual(ok, SteamConnectString.TryParse(connect, out var invite), connect);
            if (!ok) return;
            Assert.AreEqual(code, invite.JoinCode);
            Assert.AreEqual(internet, invite.InternetSession);
            Assert.IsTrue(SteamConnectString.TryBuild(invite, out string rebuilt));
            Assert.IsTrue(SteamConnectString.TryParse(rebuilt, out var again));
            Assert.AreEqual(invite.JoinCode, again.JoinCode, "build and parse round-trip");
        }

        [Test]
        public void LaunchArgumentsFindTheInviteAmongOtherFlags()
        {
            Assert.IsTrue(SteamConnectString.TryParseArgs(new[] { "game.exe", "-screen-fullscreen", "0", "+ph_join", "QWER1234" }, out var invite));
            Assert.AreEqual("QWER1234", invite.JoinCode);
            Assert.IsTrue(SteamConnectString.TryParseArgs(new[] { "game.exe", "+ph_join WXYZ" }, out invite), "one quoted argument");
            Assert.AreEqual("WXYZ", invite.JoinCode);
            Assert.IsFalse(SteamConnectString.TryParseArgs(new[] { "+ph_join", null }, out _));
            Assert.IsFalse(SteamConnectString.TryParseArgs(null, out _));
            Assert.IsFalse(SteamConnectString.TryParse(new string('A', SteamConnectString.MaxLength + 1), out _));
        }

        // ------------------------------------------------------------------ voice

        [Test]
        public void MobileInterruptionMutesBothTalkModesWithoutChangingThePlayersPreference()
        {
            Assert.IsTrue(VoiceInputRules.MustMute(false, true, false), "an open mic/latched TALK cannot transmit behind another app");
            Assert.IsTrue(VoiceInputRules.MustMute(false, false, true), "revoked permission stays listen-only");
            Assert.IsTrue(VoiceInputRules.MustMute(true, true, true), "returning must preserve a manual mute");
            Assert.IsFalse(VoiceInputRules.MustMute(false, true, true), "an opted-in open mic can resume in the foreground");
        }

        [Test]
        public void TheDeadCannotCallOutOnTheGroupChannelDuringARound()
        {
            Assert.IsTrue(VoiceRoutingRules.UseProximity(roundPlaying: true, alive: true, spectator: false));
            Assert.IsTrue(VoiceRoutingRules.MuteGroupOutput(true, true, false), "the living hear only proximity voices");
            Assert.IsFalse(VoiceRoutingRules.UseProximity(true, alive: false, spectator: false), "ghosts talk among themselves");
            Assert.IsFalse(VoiceRoutingRules.UseProximity(roundPlaying: false, alive: true, spectator: false), "lobby is group chat");
            Assert.IsFalse(VoiceRoutingRules.CanHear(proximity: true, VoiceRoutingRules.AudibleDistance + 1));
            Assert.IsTrue(VoiceRoutingRules.CanHear(proximity: false, 1000));
        }

        [Test]
        public void MutesAreCaseInsensitiveBoundedAndSurviveSaving()
        {
            Assert.IsTrue(NetMuteList.Mute("Loud Larry"));
            Assert.IsFalse(NetMuteList.Mute("loud larry"), "already muted");
            Assert.IsTrue(NetMuteList.IsMuted("LOUD LARRY"));
            Assert.AreEqual(VoicePlayerLevels.Muted, NetVoiceLevelList.Get("Loud Larry"));
            Assert.IsTrue(NetMuteList.Unmute("Loud LARRY"));
            Assert.IsFalse(NetMuteList.IsMuted("Loud Larry"));

            var names = new List<string>();
            for (int i = 0; i < NetMuteRoster.MaxEntries + 10; i++) NetMuteRoster.Add(names, $"player{i}");
            Assert.AreEqual(NetMuteRoster.MaxEntries, names.Count);
            Assert.AreEqual(NetMuteRoster.MaxEntries, NetMuteRoster.Parse(NetMuteRoster.Serialize(names)).Count);
        }

        [Test]
        public void MutesSavedBeforeNameCleaningTightenedStillApply()
        {
            // A save written by an older build may hold a name with an invisible character; it must still mute
            // that player, whose name now arrives cleaned.
            PlayerPrefs.SetString(NetMuteList.PrefKey, "Bob\u200B\n  Griefer  ");
            Assert.IsTrue(NetMuteList.IsMuted("Bob"));
            Assert.IsTrue(NetMuteList.IsMuted("Griefer"));
            PlayerPrefs.SetString(NetVoiceLevelList.PrefKey, "Quiet\u200BQuinn\t" + VoicePlayerLevels.Quiet);
            Assert.AreEqual(VoicePlayerLevels.Quiet, NetVoiceLevelList.Get("QuietQuinn"));
        }

        [Test]
        public void VoiceLevelsRoundTripAndRejectUnknownLevels()
        {
            NetVoiceLevelList.Set("Ann", VoicePlayerLevels.Loud);
            NetVoiceLevelList.Set("Ben", VoicePlayerLevels.Quiet);
            Assert.AreEqual(VoicePlayerLevels.Loud, NetVoiceLevelList.Get("ann"));
            Assert.AreEqual(VoicePlayerLevels.Quiet, NetVoiceLevelList.Get("Ben"));
            NetVoiceLevelList.Set("Ann", VoicePlayerLevels.Normal);
            Assert.AreEqual(VoicePlayerLevels.Normal, NetVoiceLevelList.Get("Ann"));
            Assert.IsEmpty(VoicePlayerLevels.Parse("Eve\t99\nMal\tabc\n\t3"));
            Assert.AreEqual("Muted", VoicePlayerLevels.Label(-5));
            Assert.AreEqual("Loud", VoicePlayerLevels.Label(50));
        }

        [Test]
        public void VoiceOutputRulesRespectMasterVolumePauseAndSoloHangout()
        {
            Assert.IsTrue(VoiceOutputRules.EffectiveOutputMuted(false, 0f, false));
            Assert.IsTrue(VoiceOutputRules.EffectiveOutputMuted(false, float.NaN, false));
            Assert.IsTrue(VoiceOutputRules.EffectiveOutputMuted(false, 0.8f, true));
            Assert.IsTrue(VoiceOutputRules.EffectiveOutputMuted(true, 0.8f, false));
            Assert.IsFalse(VoiceOutputRules.EffectiveOutputMuted(false, 0.65f, false));

            Assert.AreEqual(VoiceOutputRules.MinOutputGainDb, VoiceOutputRules.VivoxOutputVolume(0f));
            Assert.AreEqual(VoiceOutputRules.MaxOutputGainDb, VoiceOutputRules.VivoxOutputVolume(1f));
            Assert.AreEqual(-6, VoiceOutputRules.VivoxOutputVolume(0.5f));

            Assert.IsFalse(VoiceOutputRules.NeedsAudioSession(true, true, false, 0.65f, false), "solo hangout never opens Vivox audio");
            Assert.IsFalse(VoiceOutputRules.NeedsAudioSession(true, true, true, 0f, false), "0% master volume tears down Vivox audio");
            Assert.IsFalse(VoiceOutputRules.NeedsAudioSession(true, true, true, 0.65f, true), "paused audio tears down Vivox audio");
            Assert.IsFalse(VoiceOutputRules.NeedsAudioSession(true, false, true, 0.65f, false));
            Assert.IsTrue(VoiceOutputRules.NeedsAudioSession(true, true, true, 0.65f, false));
        }
    }
}
