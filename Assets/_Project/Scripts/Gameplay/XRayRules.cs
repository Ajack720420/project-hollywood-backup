using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Diddy's X-ray (his Reveal button): for a few seconds he sees every guest near him through walls, hiding spots
    /// included, then it recharges. Balance: twelve seconds on, eighty off, so about three looks in a four-minute round; the
    /// first only forty seconds in, so the opening scatter (random starts) is never X-rayed; and only within a range just
    /// past his 18 m sight, the house he's in and the yards either side, never the whole block. Guests in range are told
    /// they've been seen (bots scatter), so a look is a chance to run, not a free kill. Pure, for the headless tests.
    /// </summary>
    public static class XRayRules
    {
        public const float Seconds = 12f, Cooldown = 80f, FirstUseSeconds = 40f, Range = 20f;

        public static bool InRange(Vector3 diddy, Vector3 guest) => (guest - diddy).sqrMagnitude <= Range * Range;

        /// <summary>Whether a guest shows: alive, still in the party (not escaped, not on a signing table) and in range.</summary>
        public static bool Shows(bool alive, bool escaped, bool dealt, Vector3 diddy, Vector3 guest) => alive && !escaped && !dealt && InRange(diddy, guest);

        /// <summary>Usable now: not already on, not recharging.</summary>
        public static bool Ready(float remaining, float cooldown) => remaining <= 0f && cooldown <= 0f;

        /// <summary>The notice when he presses it too early.</summary>
        public static string RechargingNotice(float cooldown) => $"X-RAY RECHARGING ({Mathf.CeilToInt(cooldown)}s)";

        /// <summary>What a guest in range is told.</summary>
        public const string SpottedNotice = "DIDDY'S X-RAY — HE CAN SEE YOU THROUGH THE WALLS. MOVE!";
    }
}
