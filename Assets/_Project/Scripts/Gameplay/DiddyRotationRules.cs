using System.Collections.Generic;
using ProjectHollywood.Networking;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Who plays Diddy in an online match. Before 2026-11-01 the first player without a GUEST preference got him every
    /// match, so with friends on "Any" one person was Diddy for the whole night. Now Diddy goes round:
    /// - people come before bots;
    /// - asked for Diddy, then Any, then asked to be a guest (only when everyone asked to be a guest);
    /// - within that group, whoever's turn was longest ago (never first, so someone who joins late is next), then join order
    ///   (so the host goes first in a fresh lobby, as before). Not "fewest turns": that gave a late joiner several in a row.
    /// Pure, for the headless tests.
    /// </summary>
    public static class DiddyRotationRules
    {
        public struct Candidate
        {
            /// <summary>Stable for the session (NetworkPlayerCharacter.SessionClientId): join order, host 0.</summary>
            public ulong id;
            public bool human;
            public PlayerRole preference;
            /// <summary>The match number of their last turn, or -1 for never.</summary>
            public int lastTurn;
        }

        /// <summary>0 asked for Diddy, 1 Any, 2 asked to be a guest.</summary>
        public static int Tier(PlayerRole preference) => preference == PlayerRole.Hunter ? 0 : preference == PlayerRole.Survivor ? 2 : 1;

        /// <summary>The index of the next Diddy. Co-op considers only bots; -1 means no eligible candidate.</summary>
        public static int Pick(IReadOnlyList<Candidate> candidates, bool aiOnly = false)
        {
            int best = -1;
            for (int i = 0; i < candidates.Count; i++)
                if ((!aiOnly || !candidates[i].human) && (best < 0 || Before(candidates[i], candidates[best]))) best = i;
            return best;
        }

        private static bool Before(in Candidate a, in Candidate b)
        {
            if (a.human != b.human) return a.human;
            int tierA = Tier(a.preference), tierB = Tier(b.preference);
            if (tierA != tierB) return tierA < tierB;
            if (a.lastTurn != b.lastTurn) return a.lastTurn < b.lastTurn;
            return a.id < b.id;
        }

        /// <summary>
        /// The lobby and countdown banner. <paramref name="known"/> is the role when it's settled (cast, or a solo pick of
        /// Diddy or guest); before that it says what the player asked for and that Diddy goes round.
        /// </summary>
        public static string LobbyBanner(PlayerRole known, PlayerRole preference, bool solo, string nextDiddy = null, bool nextIsMe = false)
        {
            if (known == PlayerRole.Hunter) return "YOU'RE DIDDY — NOBODY LEAVES THE PARTY";
            if (known == PlayerRole.Survivor) return "YOU'RE A GUEST — SNAP THE EVIDENCE, GET OUT";
            if (solo) return "DIDDY OR GUEST? A COIN TOSS AT THE START";
            if (nextIsMe) return NextIsYou;
            if (!string.IsNullOrWhiteSpace(nextDiddy)) return "NEXT UP AS DIDDY: " + ShortName(nextDiddy);
            return preference == PlayerRole.Hunter ? "YOU WANT DIDDY — ROLES CAST AT THE START"
                : preference == PlayerRole.Survivor ? "YOU WANT GUEST — ROLES CAST AT THE START"
                : "DIDDY TAKES TURNS — ROLES CAST AT THE START";
        }

        /// <summary>The lobby banner when the rotation has you next: CHANGE ROLE to Guest passes it on.</summary>
        public const string NextIsYou = "YOU'RE UP AS DIDDY — CHANGE ROLE TO PASS";

        /// <summary>The results screen's line about the coming match, or "" when there's no one to name (solo, the AI).</summary>
        public static string ResultsNextLine(string nextDiddy, bool nextIsMe) =>
            nextIsMe ? "YOU'RE UP AS DIDDY NEXT" : string.IsNullOrWhiteSpace(nextDiddy) ? "" : "NEXT UP AS DIDDY: " + ShortName(nextDiddy);

        /// <summary>A player's name in capitals, cut to HeadlineNameLength.</summary>
        public static string ShortName(string name)
        {
            string upper = string.IsNullOrWhiteSpace(name) ? "" : name.Trim().ToUpperInvariant();
            return upper.Length > HeadlineNameLength ? upper.Substring(0, HeadlineNameLength - 1) + "…" : upper;
        }

        /// <summary>Longer names are cut so the headline fits the intro card (about as long as the old party line).</summary>
        public const int HeadlineNameLength = 14;

        /// <summary>
        /// The line a guest sees in the match intro. With a person as Diddy it names them, so everyone knows whose turn the
        /// rotation gave it to; with the AI it stays the plain party line.
        /// </summary>
        public static string GuestHeadline(string diddyName, bool diddyIsHuman, bool receipts)
        {
            string name = diddyIsHuman ? ShortName(diddyName) : "";
            if (name.Length == 0) return receipts ? "YOU'RE AT DIDDY'S PARTY. GET OUT." : "SURVIVE DIDDY.";
            return receipts ? $"{name} IS DIDDY. GET OUT." : $"{name} IS DIDDY. SURVIVE.";
        }
    }
}
