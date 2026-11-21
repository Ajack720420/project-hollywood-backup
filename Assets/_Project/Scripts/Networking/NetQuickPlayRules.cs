using System;
using System.Collections.Generic;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// Quick-play policy (ported from Tales of a YN's NetCloudLobbyRules): prefer a compatible lobby that
    /// already has the most players, so matchmaking fills active sessions instead of scattering players
    /// across empty hosts. Stable name/id tie-breaks keep the choice deterministic when the service changes
    /// order. Listings arrive pre-filtered by protocol/build, lobby phase, free slots and lock state.
    /// </summary>
    public static class NetQuickPlayRules
    {
        /// <summary>Joinable listings, best first.</summary>
        public static List<PublicSessionListing> RankJoinable(IEnumerable<PublicSessionListing> listings, bool? aiHunter = null)
        {
            var ranked = new List<PublicSessionListing>();
            if (listings != null)
                foreach (var listing in listings)
                    if (ValidateJoinCandidate(listing) == null && (!aiHunter.HasValue || listing.AiHunter == aiHunter.Value)) ranked.Add(listing);
            ranked.Sort((a, b) => IsPreferred(a, b) ? -1 : IsPreferred(b, a) ? 1 : 0);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            ranked.RemoveAll(listing => !seen.Add(listing.Id));
            return ranked;
        }

        /// <summary>Null when the listing can be joined, otherwise why not.</summary>
        public static string ValidateJoinCandidate(PublicSessionListing listing)
        {
            if (listing == null || string.IsNullOrWhiteSpace(listing.Id) || listing.Capacity <= 0 || listing.Players <= 0) return "unavailable";
            if (listing.Capacity > 0 && listing.Players >= listing.Capacity) return "full";
            return null;
        }

        public static string DescribeNoJoinable(IReadOnlyCollection<PublicSessionListing> listings) =>
            listings == null || listings.Count == 0
                ? "No open matches for this version yet. Hosting one for others to find."
                : "Every open match is full. Hosting a new one.";

        private static bool IsPreferred(PublicSessionListing candidate, PublicSessionListing current)
        {
            if (candidate.Players != current.Players) return candidate.Players > current.Players;
            int byName = string.Compare(candidate.Name ?? string.Empty, current.Name ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            if (byName != 0) return byName < 0;
            return string.Compare(candidate.Id ?? string.Empty, current.Id ?? string.Empty, StringComparison.Ordinal) < 0;
        }
    }
}
