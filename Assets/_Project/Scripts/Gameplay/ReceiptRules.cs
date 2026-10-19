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
        public const float PickupRange = 2.2f, UploadRange = 2.6f, UploadSeconds = 2.6f;
        public const float RingInterval = 7f, RingHearingRange = 26f, RingPingSeconds = 2.4f;
        public const float ShredRespawnSeconds = 22f;
        public const float RaidFuseSeconds = 6f, RaidEscapeWindowSeconds = 120f;
        public const float EscapeRadius = 4.2f;
        public const float FrenzySpeedFactor = 1.12f;
        public const float ShoutRange = 9f, ShoutCooldown = 22f, ShookSeconds = 2.6f, ShookSpeedFactor = .45f;
        public const float CarrySpeedFactor = .94f;

        // One receipt more than the starting guest count keeps it a team effort without being a chore.
        public static int Required(int survivorsAtStart) => Mathf.Clamp(survivorsAtStart + 1, 2, 5);
        public static int Spawned(int required) => Mathf.Min(MaxReceipts, required + 2);

        public static readonly string[] ItemNames =
        {
            "BURNER PHONE", "SECURITY TAPE", "OLD CONTRACT", "THE RECEIPTS",
            "HARD DRIVE", "VOICEMAIL", "TAX RECORDS", "GROUP CHAT SCREENSHOTS"
        };

        public static string ItemName(int index) => ItemNames[Mathf.Abs(index) % ItemNames.Length];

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
