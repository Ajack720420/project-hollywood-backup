using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The Feds' smoke at the open gate, the guests' answer to Diddy holding the way out. A guest in sight of the gate
    /// points him out (the POINT emote); if he is near their gate, the Feds lob a flash-bang smoke canister at his feet:
    /// the bang knocks him down for a moment and the cloud hides anyone in it or behind it from him for a while.
    /// </summary>
    public static class FedsSmokeRules
    {
        /// <summary>A guest this close to an open way out, who can see the gate, can point Diddy out.</summary>
        public const float SignalRange = 40f;
        /// <summary>The Feds throw only at a Diddy this close to their gate's way out.</summary>
        public const float ThrowRange = 35f;
        /// <summary>Seconds between canisters (the Feds' stock, shared by every guest).</summary>
        public const float Cooldown = 20f;
        /// <summary>The cloud: a column this wide and tall standing where the canister landed, lasting this long.</summary>
        public const float CloudRadius = 5.5f, CloudHeight = 4f, CloudSeconds = 12f;
        /// <summary>The bang: Diddy this close to the canister is knocked down this long.</summary>
        public const float FlashRadius = 4f, FlashStunSeconds = 1.5f;
        /// <summary>The canister's flight from the gate.</summary>
        public const float FlightSeconds = .8f;

        /// <summary>Whether a sightline from <paramref name="from"/> to <paramref name="to"/> passes through a cloud standing
        /// at <paramref name="centre"/> (only one passing over the top of it is clear).</summary>
        public static bool Blocks(Vector3 from, Vector3 to, Vector3 centre)
        {
            float top = centre.y + CloudHeight;
            if (from.y > top && to.y > top) return false;
            Vector2 a = new Vector2(from.x, from.z), b = new Vector2(to.x, to.z), c = new Vector2(centre.x, centre.z);
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(c - a, ab) / ab.sqrMagnitude) : 0f;
            return (a + ab * t - c).sqrMagnitude < CloudRadius * CloudRadius;
        }

        /// <summary>Whether a point is inside a cloud standing at <paramref name="centre"/>.</summary>
        public static bool Inside(Vector3 point, Vector3 centre) =>
            point.y < centre.y + CloudHeight && new Vector2(point.x - centre.x, point.z - centre.z).sqrMagnitude < CloudRadius * CloudRadius;

        /// <summary>Why the Feds won't throw (shown to the guest who pointed), or null when they will.</summary>
        public static string Refusal(float guestToExit, bool seesGate, float diddyToExit, float cooldownLeft) =>
            guestToExit > SignalRange || !seesGate ? "THE FEDS CAN'T SEE YOU FROM HERE" :
            diddyToExit > ThrowRange ? "DIDDY ISN'T NEAR THE GATE" :
            cooldownLeft > 0f ? $"THE FEDS ARE RELOADING ({Mathf.CeilToInt(cooldownLeft)}s)" : null;
    }
}
