using System;
using System.Collections.Generic;

namespace ProjectHollywood.Networking
{
    /// <summary>Who the host may remove, and the reasons a removed guest sees on the main menu.</summary>
    public static class NetKickRules
    {
        public const string KickedReason = "The host removed you from the lobby.";
        public const string BannedReason = "The host removed you from this lobby. Try again in a few minutes.";

        /// <summary>Connected humans other than the host, and only while the lobby is open. Bots are never kicked.</summary>
        public static bool CanKick(MatchPhase phase, ulong target, ulong hostClientId, bool isBot, bool isConnected)
            => SessionController.AllowsFreshPlayers(phase) && target != hostClientId && !isBot && isConnected;

        /// <summary>Both reasons above: the guest must not auto-reconnect or be offered RECONNECT.</summary>
        public static bool IsKickReason(string reason)
            => !string.IsNullOrEmpty(reason) && reason.IndexOf("host removed you", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>
    /// Short ban for guests the host removed, keyed by join-ticket peer like NetConnectionAttemptGuard (relay hides
    /// addresses). The owner clears it per server lifetime, and the table is bounded so it cannot grow without limit.
    /// </summary>
    public sealed class NetKickList
    {
        public const float BanSeconds = 180f;
        public const int MaxEntries = 32;

        private readonly Dictionary<string, float> _bannedAt = new Dictionary<string, float>(StringComparer.Ordinal);

        public int Count => _bannedAt.Count;

        public void Ban(string peer, float now)
        {
            if (string.IsNullOrEmpty(peer)) return;
            RemoveExpired(now);
            if (!_bannedAt.ContainsKey(peer) && _bannedAt.Count >= MaxEntries)
            {
                // Full: drop the oldest ban, the one closest to ending.
                string oldest = null; float at = float.MaxValue;
                foreach (var entry in _bannedAt) if (entry.Value < at) { oldest = entry.Key; at = entry.Value; }
                _bannedAt.Remove(oldest);
            }
            _bannedAt[peer] = now;
        }

        public bool IsBanned(string peer, float now)
            => !string.IsNullOrEmpty(peer) && _bannedAt.TryGetValue(peer, out float at) && Active(at, now);

        public void Clear() => _bannedAt.Clear();

        // A clock that went backwards (new server lifetime without Clear) also ends a ban.
        private static bool Active(float bannedAt, float now) => now >= bannedAt && now - bannedAt < BanSeconds;

        private void RemoveExpired(float now)
        {
            var expired = new List<string>();
            foreach (var entry in _bannedAt) if (!Active(entry.Value, now)) expired.Add(entry.Key);
            foreach (string peer in expired) _bannedAt.Remove(peer);
        }
    }
}
