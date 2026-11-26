using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    public static class VoiceInputRules
    {
        // Suspension/permission always wins, regardless of the saved open-mic or push-to-talk preference.
        public static bool MustMute(bool requestedMute, bool canTalk, bool applicationActive) =>
            requestedMute || !canTalk || !applicationActive;

        /// <summary>
        /// Is push-to-talk "held"? A controller has no spare button to hold (PadLayout uses them all), and treating it
        /// as always held gave every controller player an open mic by default: strangers in a public match heard
        /// their room. A controller's mic is a switch instead (<paramref name="padMicOpen"/>: the pause menu's MIC
        /// button, or VOICE CHAT's Controller mic row), off until the player turns it on. The on-screen TALK latch
        /// counts only while the touch buttons are the ones in use (it would be an unseen open mic behind a pad),
        /// and the keyboard's talk key always works.
        /// </summary>
        public static bool PushToTalkHeld(bool usingController, bool padMicOpen, bool touchTalkOn, bool talkKeyHeld) =>
            talkKeyHeld || (usingController ? padMicOpen : touchTalkOn);

        /// <summary>What a player who isn't transmitting does to talk, for the mic line and the "voice connected" note.</summary>
        public static string TalkHint(bool usingController, bool touch) =>
            usingController ? "Pause > MIC" : touch ? "Tap TALK" : "Hold N";
    }

    /// <summary>
    /// Maps Unity's Master volume (0..1) and pause state onto Vivox native speaker output, and gates live Vivox audio
    /// sessions when solo or silenced so Android MODE_IN_COMMUNICATION / STREAM_VOICE_CALL and Bluetooth HFP/SCO stay off.
    /// </summary>
    public static class VoiceOutputRules
    {
        public const int MinOutputGainDb = -50;
        public const int MaxOutputGainDb = 0;

        public static bool IsMasterSilenced(float masterVolume, bool audioPaused) =>
            audioPaused || float.IsNaN(masterVolume) || masterVolume <= 0f;

        public static bool EffectiveOutputMuted(bool userOutputMuted, float masterVolume, bool audioPaused) =>
            userOutputMuted || IsMasterSilenced(masterVolume, audioPaused);

        public static int VivoxOutputVolume(float masterVolume)
        {
            if (float.IsNaN(masterVolume) || masterVolume <= 0f) return MinOutputGainDb;
            if (masterVolume >= 0.999f) return MaxOutputGainDb;
            return Mathf.Clamp(Mathf.RoundToInt(20f * Mathf.Log10(Mathf.Max(0.0001f, masterVolume))), MinOutputGainDb, MaxOutputGainDb);
        }

        public static bool NeedsAudioSession(bool sessionActive, bool desiredEnabled, bool hasRemoteHuman, float masterVolume, bool audioPaused) =>
            sessionActive && desiredEnabled && hasRemoteHuman && !IsMasterSilenced(masterVolume, audioPaused);
    }

    /// <summary>What the voice service needs from the game session (replaces Tales of a YN's YNNetworkManager).</summary>
    public interface IVoiceSessionHost
    {
        bool SessionActive { get; }
        void Toast(string message);
    }

    /// <summary>
    /// Who hears whom. Every match has two Vivox channels: a group channel (everyone) and a positional
    /// proximity channel. In the lobby, results and as a ghost you talk on the group channel. Alive during a
    /// round you talk on the proximity channel, and the group channel is muted for you, so the dead cannot
    /// call out where the hunter is.
    /// </summary>
    public static class VoiceRoutingRules
    {
        public const int AudibleDistance = 32, ConversationalDistance = 3;
        public const float AudioFadeIntensity = 1f, PositionUpdateSeconds = .3f;

        public static bool UseProximity(bool roundPlaying, bool alive, bool spectator) => roundPlaying && alive && !spectator;
        public static bool MuteGroupOutput(bool roundPlaying, bool alive, bool spectator) => UseProximity(roundPlaying, alive, spectator);
        public static string ProximityChannel(string groupChannel) => groupChannel + "-prox";
        /// <summary>Speaking indicators must not reveal anyone you cannot actually hear.</summary>
        public static bool CanHear(bool proximity, float distance) => !proximity || distance <= AudibleDistance;
        /// <summary>Each position update is an SDK request, so standing still sends nothing.</summary>
        public static bool PositionChanged(Vector3 sentPosition, Vector3 position, Vector3 sentForward, Vector3 forward) =>
            (position - sentPosition).sqrMagnitude > .25f * .25f || Vector3.Dot(sentForward, forward) < .985f;
    }

    /// <summary>
    /// How loud each other player is for you (Voice Chat settings). Muted is the persistent block list
    /// (<see cref="NetMuteList"/>); Quiet and Loud are a local Vivox volume offset stored next to it.
    /// </summary>
    public static class VoicePlayerLevels
    {
        public const int Muted = 0, Quiet = 1, Normal = 2, Loud = 3, Count = 4;
        private static readonly string[] Labels = { "Muted", "Quiet", "Normal", "Loud" };

        public static string Label(int level) => Labels[Mathf.Clamp(level, Muted, Loud)];
        /// <summary>Vivox local volume offset (-50..50; 0 leaves the player as they are).</summary>
        public static int VivoxVolume(int level) => level == Quiet ? -12 : level == Loud ? 10 : 0;

        // One "name<TAB>level" line per adjusted player. CleanName drops control characters, so a name never holds the tab.
        public static Dictionary<string, int> Parse(string blob)
        {
            var levels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(blob)) return levels;
            foreach (string line in blob.Split('\n'))
            {
                int tab = line.LastIndexOf('\t');
                if (tab <= 0 || levels.Count >= NetMuteRoster.MaxEntries) continue;
                if (int.TryParse(line.Substring(tab + 1), out int level) && (level == Quiet || level == Loud))
                    levels[JoinTicket.CleanName(line.Substring(0, tab))] = level;
            }
            return levels;
        }

        public static string Serialize(Dictionary<string, int> levels)
        {
            if (levels == null || levels.Count == 0) return "";
            var lines = new List<string>(levels.Count);
            foreach (var pair in levels) lines.Add(pair.Key + "\t" + pair.Value);
            return string.Join("\n", lines);
        }
    }

    /// <summary>Local mute roster (ported from Tales of a YN): bounded, de-duplicated, case-insensitive names.</summary>
    public static class NetMuteRoster
    {
        public const int MaxEntries = 64;

        public static bool NameMatches(string a, string b) =>
            !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) &&
            string.Equals(JoinTicket.CleanName(a), JoinTicket.CleanName(b), StringComparison.OrdinalIgnoreCase);

        public static List<string> Parse(string blob)
        {
            var names = new List<string>();
            if (string.IsNullOrEmpty(blob)) return names;
            string[] parts = blob.Split('\n');
            for (int i = 0; i < parts.Length && names.Count < MaxEntries; i++)
            {
                if (string.IsNullOrWhiteSpace(parts[i])) continue;
                string clean = JoinTicket.CleanName(parts[i]);
                if (!Contains(names, clean)) names.Add(clean);
            }
            return names;
        }

        public static string Serialize(List<string> names) => names == null || names.Count == 0 ? "" : string.Join("\n", names);

        public static bool Contains(List<string> names, string name)
        {
            if (names == null) return false;
            for (int i = 0; i < names.Count; i++) if (NameMatches(names[i], name)) return true;
            return false;
        }

        /// <summary>True when the roster changed (the name was not already muted).</summary>
        public static bool Add(List<string> names, string name)
        {
            if (names == null || string.IsNullOrWhiteSpace(name) || Contains(names, name) || names.Count >= MaxEntries) return false;
            names.Add(JoinTicket.CleanName(name));
            return true;
        }

        public static bool Remove(List<string> names, string name)
        {
            if (names == null) return false;
            for (int i = 0; i < names.Count; i++)
                if (NameMatches(names[i], name)) { names.RemoveAt(i); return true; }
            return false;
        }
    }

    /// <summary>PlayerPrefs-backed runtime wrapper over <see cref="NetMuteRoster"/>.</summary>
    public static class NetMuteList
    {
        public const string PrefKey = "ph.voice.muted_names";
        public static bool IsMuted(string name) => NetMuteRoster.Contains(Load(), name);
        public static bool Mute(string name) { var names = Load(); if (!NetMuteRoster.Add(names, name)) return false; Save(names); return true; }
        public static bool Unmute(string name) { var names = Load(); if (!NetMuteRoster.Remove(names, name)) return false; Save(names); return true; }
        private static List<string> Load() => NetMuteRoster.Parse(PlayerPrefs.GetString(PrefKey, ""));
        private static void Save(List<string> names) { PlayerPrefs.SetString(PrefKey, NetMuteRoster.Serialize(names)); PlayerPrefs.Save(); }
    }

    /// <summary>PlayerPrefs-backed per-player level: Muted goes through <see cref="NetMuteList"/>, Quiet/Loud through its own blob.</summary>
    public static class NetVoiceLevelList
    {
        public const string PrefKey = "ph.voice.player_levels";

        public static int Get(string name)
        {
            if (NetMuteList.IsMuted(name)) return VoicePlayerLevels.Muted;
            return !string.IsNullOrWhiteSpace(name) && Load().TryGetValue(JoinTicket.CleanName(name), out int level) ? level : VoicePlayerLevels.Normal;
        }

        public static void Set(string name, int level)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            if (level == VoicePlayerLevels.Muted) NetMuteList.Mute(name); else NetMuteList.Unmute(name);
            var levels = Load(); string key = JoinTicket.CleanName(name);
            if (level != VoicePlayerLevels.Quiet && level != VoicePlayerLevels.Loud) levels.Remove(key);
            else if (levels.ContainsKey(key) || levels.Count < NetMuteRoster.MaxEntries) levels[key] = level;
            PlayerPrefs.SetString(PrefKey, VoicePlayerLevels.Serialize(levels)); PlayerPrefs.Save();
        }

        private static Dictionary<string, int> Load() => VoicePlayerLevels.Parse(PlayerPrefs.GetString(PrefKey, ""));
    }
}
