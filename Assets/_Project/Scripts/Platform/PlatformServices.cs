using System.Text.RegularExpressions;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Platform
{
    /// <summary>
    /// Holds the active IPlatformServices. A store adapter installs itself at startup once its SDK is up
    /// (SteamPlatformServices after SteamAPI.Init, AndroidPlatformServices on Android); everything else runs as plain PC.
    /// </summary>
    public static class PlatformServices
    {
        public const int MaxPresenceLength = 96;
        public const int MaxAchievementIdLength = 64;

        private static IPlatformServices _current;

        public static IPlatformServices Current => _current ??= new PcPlatformServices();

        /// <summary>
        /// A system sheet the game opened (the Android share sheet) has focus. The pause menu leaves it be instead of opening
        /// as if the player stepped away; it clears when the game has focus again (PlayerMenuUI.OnApplicationFocus).
        /// </summary>
        public static bool SystemSheetOpen { get; set; }

        /// <summary>Null puts plain PC back.</summary>
        public static void Install(IPlatformServices services) => _current = services;

        // Statics survive entering play mode when domain reload is off; start each run on plain PC.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode() => _current = null;

        /// <summary>The store name when there is one, cleaned like any typed name; otherwise the fallback.</summary>
        public static string DefaultPlayerName(string fallback)
        {
            string name = Current.LocalDisplayName;
            return string.IsNullOrWhiteSpace(name) ? fallback : JoinTicket.CleanName(name);
        }

        public static bool IsValidAchievementId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > MaxAchievementIdLength) return false;
            foreach (char c in id)
                if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_')) return false;
            return true;
        }

        /// <summary>
        /// What a shared invite says (the Android share sheet sends it to any messenger). The code follows "Join code:", the
        /// same label the lobby shows, so pasting the whole message into JOIN GAME still finds it (JoinCodeFrom).
        /// </summary>
        public static string InviteMessage(string code, bool internetSession)
        {
            code = code?.Trim() ?? string.Empty;
            return internetSession
                ? $"Play Freak Off: The Game with me, on PC or Android. Join code: {code} (JOIN GAME > JOIN CODE)"
                : $"Play Freak Off: The Game with me on this Wi-Fi. LAN address: {code} (JOIN GAME > JOIN LOCAL / LAN)";
        }

        /// <summary>
        /// The join code in what someone typed or pasted: the word after "code:" when there is one (a pasted invite or the
        /// lobby's "Join code: ..." line), otherwise the whole text, trimmed and upper-cased as the session service expects.
        /// </summary>
        public static string JoinCodeFrom(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            var labelled = Regex.Match(text, @"code\s*:\s*([A-Za-z0-9]+)", RegexOptions.IgnoreCase);
            return (labelled.Success ? labelled.Groups[1].Value : text.Trim()).ToUpperInvariant();
        }

        /// <summary>
        /// A LAN address that carries its port, as the lobby and a shared invite give it ("192.168.1.20:7777", or a pasted
        /// "LAN address: ..." line). False for a bare address, which keeps the port box's value.
        /// </summary>
        public static bool TryLanEndpointFrom(string text, out string host, out ushort port)
        {
            host = null; port = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            const string Endpoint = @"(?<host>[A-Za-z0-9][A-Za-z0-9.\-]*):(?<port>\d{1,5})";
            var match = Regex.Match(text, @"address\s*:\s*" + Endpoint + @"\b", RegexOptions.IgnoreCase);
            if (!match.Success) match = Regex.Match(text.Trim(), "^" + Endpoint + "$");
            if (!match.Success || !ushort.TryParse(match.Groups["port"].Value, out port) || port == 0) { port = 0; return false; }
            host = match.Groups["host"].Value;
            return true;
        }

        public static string CleanPresence(string status)
        {
            if (string.IsNullOrWhiteSpace(status)) return string.Empty;
            var characters = status.Trim().ToCharArray();
            for (int i = 0; i < characters.Length; i++) if (char.IsControl(characters[i])) characters[i] = ' ';
            string clean = new string(characters);
            return clean.Length <= MaxPresenceLength ? clean : clean.Substring(0, MaxPresenceLength).TrimEnd();
        }
    }
}
