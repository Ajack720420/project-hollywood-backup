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
        // 2026-11-02: was 5.5 m wide, 4 m tall, 12 s, one canister; the user found it too small to confuse anyone.
        public const float CloudRadius = 10f, CloudHeight = 7f, CloudSeconds = 22f;
        /// <summary>The volley: this many canisters, the first at Diddy's feet and the others either side of him, a little
        /// toward the way out, landing one after another. Their clouds overlap into a wall of smoke across the gate.</summary>
        public const int VolleyCanisters = 3;
        public const float VolleySideways = 9f, VolleyTowardExit = 4f, VolleyStaggerSeconds = .3f;

        /// <summary>Where the volley lands: Diddy's feet first, then left and right of him across the line to the way out.</summary>
        public static Vector3[] VolleyLandings(Vector3 diddy, Vector3 exit)
        {
            Vector3 toExit = exit - diddy; toExit.y = 0f;
            Vector3 forward = toExit.sqrMagnitude > .01f ? toExit.normalized : Vector3.forward;
            Vector3 side = new Vector3(forward.z, 0f, -forward.x);
            var landings = new Vector3[VolleyCanisters];
            landings[0] = diddy;
            for (int i = 1; i < VolleyCanisters; i++)
            {
                float sign = i % 2 == 1 ? 1f : -1f, step = (i + 1) / 2;
                landings[i] = diddy + side * (sign * VolleySideways * step) + forward * VolleyTowardExit;
            }
            return landings;
        }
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
