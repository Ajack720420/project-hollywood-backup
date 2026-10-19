#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    // Vivox voice (ported from Tales of a YN) plus Project Hollywood's proximity routing. Live Vivox needs the
    // service enabled in the Unity Dashboard, so these cover the rules that decide who hears whom.
    public sealed class VoiceChatTests
    {
        [Test]
        public void LivingPlayersUseProximityOnlyDuringARound()
        {
            Assert.IsTrue(VoiceRoutingRules.UseProximity(roundPlaying: true, alive: true, spectator: false));
            Assert.IsFalse(VoiceRoutingRules.UseProximity(false, true, false), "lobby and results are open voice");
            Assert.IsFalse(VoiceRoutingRules.UseProximity(true, false, false), "ghosts talk on the group channel");
            Assert.IsFalse(VoiceRoutingRules.UseProximity(true, true, true), "spectators talk on the group channel");
        }

        [Test]
        public void TheLivingCannotHearGhostsDuringARound()
        {
            Assert.IsTrue(VoiceRoutingRules.MuteGroupOutput(true, true, false));
            Assert.IsFalse(VoiceRoutingRules.MuteGroupOutput(true, false, false), "ghosts hear each other");
            Assert.IsFalse(VoiceRoutingRules.MuteGroupOutput(false, true, false), "everyone hears everyone in the lobby");
        }

        [Test]
        public void SpeakingTagsOnlyShowPlayersYouCanHear()
        {
            Assert.IsTrue(VoiceRoutingRules.CanHear(false, 500), "group voice is heard at any distance");
            Assert.IsTrue(VoiceRoutingRules.CanHear(true, VoiceRoutingRules.AudibleDistance - 1));
            Assert.IsFalse(VoiceRoutingRules.CanHear(true, VoiceRoutingRules.AudibleDistance + 1));
        }

        [Test]
        public void ChannelNamesAreSafeAndBothChannelsShareTheMatchSeed()
        {
            string group = NetVivoxVoiceService.SanitizeChannelName("ph-9F2A/Ünïcode Lobby!!");
            StringAssert.IsMatch("^[a-z0-9_-]+$", group);
            Assert.LessOrEqual(group.Length, 60);
            Assert.AreEqual(group + "-prox", VoiceRoutingRules.ProximityChannel(group));
            Assert.AreEqual("ph-voice", NetVivoxVoiceService.SanitizeChannelName("   "));
        }

        [Test]
        public void MuteRosterIsCaseInsensitiveBoundedAndRoundTrips()
        {
            var names = new List<string>();
            Assert.IsTrue(NetMuteRoster.Add(names, "LoudGuy"));
            Assert.IsFalse(NetMuteRoster.Add(names, "loudguy"), "already muted");
            Assert.IsTrue(NetMuteRoster.Contains(names, "LOUDGUY"));
            var restored = NetMuteRoster.Parse(NetMuteRoster.Serialize(names));
            Assert.IsTrue(NetMuteRoster.Contains(restored, "loudGuy"));
            Assert.IsTrue(NetMuteRoster.Remove(restored, "LoudGuy"));
            Assert.AreEqual(0, restored.Count);
            for (int i = 0; i < NetMuteRoster.MaxEntries + 10; i++) NetMuteRoster.Add(names, "player" + i);
            Assert.AreEqual(NetMuteRoster.MaxEntries, names.Count);
        }

        [Test]
        public void PlayerLevelsRoundTripAndIgnoreJunk()
        {
            var levels = new Dictionary<string, int> { ["Quiet Kid"] = VoicePlayerLevels.Quiet, ["Loud Guy"] = VoicePlayerLevels.Loud };
            var restored = VoicePlayerLevels.Parse(VoicePlayerLevels.Serialize(levels) + "\nnoTab\nbad\t9\nnormal\t2\n\t3");
            Assert.AreEqual(2, restored.Count, "only Quiet and Loud are stored; junk lines are dropped");
            Assert.AreEqual(VoicePlayerLevels.Quiet, restored["QUIET KID"]);
            Assert.AreEqual(VoicePlayerLevels.Loud, restored["loud guy"]);
            Assert.AreEqual(0, VoicePlayerLevels.VivoxVolume(VoicePlayerLevels.Normal));
            Assert.Less(VoicePlayerLevels.VivoxVolume(VoicePlayerLevels.Quiet), 0);
            Assert.Greater(VoicePlayerLevels.VivoxVolume(VoicePlayerLevels.Loud), 0);
        }

        [Test]
        public void PlayerLevelSettingMutesAndRemembersVolume()
        {
            string mutes = PlayerPrefs.GetString(NetMuteList.PrefKey, null), volumes = PlayerPrefs.GetString(NetVoiceLevelList.PrefKey, null);
            try
            {
                PlayerPrefs.DeleteKey(NetMuteList.PrefKey); PlayerPrefs.DeleteKey(NetVoiceLevelList.PrefKey);
                Assert.AreEqual(VoicePlayerLevels.Normal, NetVoiceLevelList.Get("Rival"));
                NetVoiceLevelList.Set("Rival", VoicePlayerLevels.Muted);
                Assert.IsTrue(NetMuteList.IsMuted("rival"), "Muted is the persistent block list");
                Assert.AreEqual(VoicePlayerLevels.Muted, NetVoiceLevelList.Get("RIVAL"));
                NetVoiceLevelList.Set("Rival", VoicePlayerLevels.Loud);
                Assert.IsFalse(NetMuteList.IsMuted("Rival"));
                Assert.AreEqual(VoicePlayerLevels.Loud, NetVoiceLevelList.Get("Rival"));
                NetVoiceLevelList.Set("Rival", VoicePlayerLevels.Normal);
                Assert.AreEqual("", PlayerPrefs.GetString(NetVoiceLevelList.PrefKey, ""), "Normal stores nothing");
            }
            finally
            {
                if (mutes == null) PlayerPrefs.DeleteKey(NetMuteList.PrefKey); else PlayerPrefs.SetString(NetMuteList.PrefKey, mutes);
                if (volumes == null) PlayerPrefs.DeleteKey(NetVoiceLevelList.PrefKey); else PlayerPrefs.SetString(NetVoiceLevelList.PrefKey, volumes);
                PlayerPrefs.Save();
            }
        }

        [Test]
        public void PositionUpdatesOnlyWhenThePlayerMovesOrTurns()
        {
            Assert.IsFalse(VoiceRoutingRules.PositionChanged(Vector3.zero, new Vector3(.1f, 0, .1f), Vector3.forward, Vector3.forward));
            Assert.IsTrue(VoiceRoutingRules.PositionChanged(Vector3.zero, new Vector3(.5f, 0, 0), Vector3.forward, Vector3.forward));
            Assert.IsTrue(VoiceRoutingRules.PositionChanged(Vector3.zero, Vector3.zero, Vector3.forward, Quaternion.Euler(0, 20, 0) * Vector3.forward));
        }
    }
}
#endif
