using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    public enum ReceiptState : byte { Hidden = 0, Available = 1, Carried = 2, Leaked = 3, Shredded = 4 }

    // "Leak the Receipts": the neighborhood is locked down for Diddy's never-ending party.
    // Guests find evidence, leak it at the tip-line payphones, and the Feds blow the gate open.
    // Match-local tuning only; nothing here is saved progression.
    public static class ReceiptRules
    {
        public const int MaxReceipts = 8;
        public const float PickupRange = 2.2f, UploadRange = 2.6f, UploadSeconds = 4.5f;
        public const float RingInterval = 7f, RingHearingRange = 26f, RingPingSeconds = 2.4f;
        // Shut in a closet, a burner's ring only carries this far: hiding with a receipt is a gamble, not a giveaway.
        public const float MuffledRingRange = 9f;
        public const float ShredRespawnSeconds = 22f;
        public const float RaidFuseSeconds = 6f, RaidEscapeWindowSeconds = 120f;
        public const float EscapeRadius = 4.2f;
        // Slipping past the Feds' cordon takes a moment at the gate; a hit or his shout sends you back to the start of it.
        public const float EscapeSeconds = 1.5f;
        // Once enough guests are out to win, whoever's left has this long before the party's over.
        public const float LastCallSeconds = 20f;
        // Camping the open gate draws the Feds: this long within this distance of it and they tase Diddy for a moment.
        // Camping the open gate gets him tased quickly and long enough for a waiting guest to make the run.
        public const float FedsCampRadius = 11f, FedsCampSeconds = 7f, FedsTaseSeconds = 5.5f;
        // During the raid only a guest this close to the way out is worth Diddy leaving the gate for.
        public const float RaidChaseRadius = 14f;
        public const float FrenzySpeedFactor = 1.12f;
        public const float ShoutRange = 9f, ShoutCooldown = 22f, ShookSeconds = 2.6f, ShookSpeedFactor = .6f;
        // Evidence is heavy: a carrier (5.1 m/s) is just slower than Diddy's sprint, so a leak is a run he can stop.
        // Just above his sprint: a carrier can outrun a straight chase, not his frenzy (or a shout).
        public const float CarrySpeedFactor = .9f;

        // Two receipts more than the starting guest count: a team effort that keeps the party busy long enough for Diddy.
        public static int Required(int survivorsAtStart) => Mathf.Clamp(survivorsAtStart + 1, 3, 5);
        public static int Spawned(int required) => Mathf.Min(MaxReceipts, required + 2);

        // The guests win only if at least half the party gets through the raided gate: one runner slipping out while the
        // rest are caught or trapped is Diddy's night.
        public const float EscapeShareToWin = .5f;
        public static int EscapesToWin(int guestsAtStart) => Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(1, guestsAtStart) * EscapeShareToWin));
        public static bool GuestsGotOut(int escaped, int guestsAtStart) => escaped >= EscapesToWin(guestsAtStart);

        // Receipts start away from where guests spawn and from the tip lines, and turn up a few at a time: every leak is
        // a trip across the block, and Diddy is on the street long before the guests could have them all.
        public const float MinSpawnGap = 20f, MinTipLineGap = 22f;
        public const int StartingReceipts = 2;
        public const float ReleaseIntervalSeconds = 24f;

        public static int ReleasedBy(float elapsed, int spawned) =>
            Mathf.Clamp(StartingReceipts + Mathf.FloorToInt(Mathf.Max(0f, elapsed) / ReleaseIntervalSeconds), 0, spawned);

        /// <summary>
        /// Far enough from every guest spawn and both payphones. <paramref name="strictness"/> below 1 shrinks the gaps for
        /// maps too small to honour them in full.
        /// </summary>
        public static bool FarEnough(Vector3 position, IEnumerable<Vector3> spawns, Vector3 tipA, Vector3 tipB, float strictness = 1f)
        {
            float spawnGap = MinSpawnGap * strictness, phoneGap = MinTipLineGap * strictness;
            if (Flat(position, tipA) < phoneGap || Flat(position, tipB) < phoneGap) return false;
            if (spawns != null) foreach (var spawn in spawns) if (Flat(position, spawn) < spawnGap) return false;
            return true;
        }

        private static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

        // The evidence: parody props, each its own 3D model (EvidenceModels) staged on a table, counter or the floor.
        public static readonly string[] ItemNames =
        {
            "CRATE OF BABY OIL", "THE RECEIPTS", "HALLWAY CAM TAPE", "MOUNTAIN OF NDAs",
            "BOX OF BURNERS", "WHITE PARTY GUEST LIST", "360 DEAL MASTERS", "TAX STUFF HARD DRIVE"
        };

        // One line of satire under the name: on the floating tag over the prop and on the card when you grab it.
        public static readonly string[] ItemCaptions =
        {
            "A thousand bottles. For one \"party\".",
            "Wal-Debt Pharmacy. Eleven feet long. Itemized.",
            "Hotel security. Somebody wrote DO NOT ERASE.",
            "Signed by every guest. Twice.",
            "Every one labelled NEW NEW PHONE.",
            "All-white attire. You know every name on it.",
            "Certified platinum. Artist's share: 0%.",
            "Folder: \"tax stuff (NOT tax stuff)\"."
        };

        public static string ItemName(int index) => ItemNames[Mathf.Abs(index) % ItemNames.Length];
        public static string ItemCaption(int index) => ItemCaptions[Mathf.Abs(index) % ItemCaptions.Length];
        /// <summary>The crate is too big for a table: it always sits on the floor. Everything else looks for a surface first.</summary>
        public static bool ItemOnFloor(int index) => Mathf.Abs(index) % ItemNames.Length == 0;

        public static readonly string[] EliminationLines =
        {
            "{0} signed a 360 deal. Diddy owns their masters now.",
            "{0} got remixed.",
            "{0} has been added to Da Band. Permanently.",
            "{0} got sent to Brooklyn for cheesecake. On foot.",
            "{0} got ad-libbed out of existence.",
            "{0}'s royalties have been redirected.",
            "{0} is a background dancer in the next video now.",
            "{0} took that. They took that.",
            "{0} got hit with the 'Bad Boy for life' clause."
        };

        public static readonly string[] EscapeLines =
        {
            "{0} ESCAPED and is already on the phone with TMZ.",
            "{0} ESCAPED. Witness protection unlocked.",
            "{0} ESCAPED and is writing a tell-all book.",
            "{0} ESCAPED. The podcast drops Tuesday."
        };

        public static readonly string[] LeakLines =
        {
            "{0} LEAKED the {1}!",
            "{0} sent the {1} to the Feds!",
            "{0} just uploaded the {1}. It's trending.",
            "{0} snitched with the {1}!"
        };

        public static readonly string[] ShoutLines = { "TAKE THAT!", "TAKE THAT, TAKE THAT!", "CAN'T STOP!", "BAD BOY!", "LET'S GO!" };

        public static string Pick(string[] lines, int seed) => lines[Mathf.Abs(seed) % lines.Length];
    }
}
