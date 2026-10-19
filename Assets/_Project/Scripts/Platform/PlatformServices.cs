using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Platform
{
    /// <summary>
    /// Holds the active IPlatformServices. A store adapter installs itself at startup once its SDK is up
    /// (e.g. a future SteamPlatformServices after SteamAPI.Init); everything else runs as plain PC.
    /// </summary>
    public static class PlatformServices
    {
        public const int MaxPresenceLength = 96;
        public const int MaxAchievementIdLength = 64;

        private static IPlatformServices _current;

        public static IPlatformServices Current => _current ??= new PcPlatformServices();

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
