using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Diddy's baby-oil slip traps (MatchStateNetwork.OilTraps). Holding the bottle button pours one on the floor in front of
    /// him; it stays there all round, hard to see, until a guest runs through it and goes flying (the slip knockdown and
    /// its ragdoll slide), when Diddy gets a ping on where. Planting the seeds early is the point: the phones, the shops and
    /// the doorways guests have to use. A trap works UsesPerTrap times, then dries; at most MaxActive lie about (a new one
    /// dries the oldest); charges come back one at a time. Guests who see one can tiptoe through it crouched.
    /// 2026-11-04 (user: make them last a little longer and a little bigger): 3 uses (was 2), radius 1.6 m (was 1.35),
    /// the slipper's oil coat 4 s (was 3); the spacing grew with the radius so two puddles never overlap.
    /// 2026-11-17 (user: "more powerful and down the enemy for twice as long"): a trap slip is its own knockdown
    /// (MechanicsRules.TrapSlipKnockdown), 6.2 s on the floor and getting up where a puddle slip is 3.1 s; radius 2 m (was
    /// 1.6) and spacing 4.5 m (was 4); the oil coat 8 s (was 4), so it still outlasts the longer knockdown by a little.
    /// </summary>
    public static class OilTrapRules
    {
        public const int MaxActive = 5, StartCharges = 3, MaxCharges = 3, UsesPerTrap = 3;
        public const float RechargeSeconds = 22f;
        /// <summary>How close to the centre a guest's feet must come, and how fast they must be going (a crouch never slips).</summary>
        public const float Radius = 2f, TriggerSpeed = 1.2f, MaxStep = 1.2f;
        /// <summary>Traps keep this far apart, and go down at most this far in front of Diddy.</summary>
        public const float MinSpacing = 4.5f, PlaceReach = 4.5f;
        /// <summary>Holding the bottle button this long pours a trap; a shorter press throws the bottle as before.</summary>
        public const float HoldToPour = .4f;
        /// <summary>A guest sees a trap's sheen only this close; Diddy always sees his own.</summary>
        public const float GuestSeeDistance = 5f;
        /// <summary>How long Diddy's ping stays up after a trap goes off, and the oil a slipper carries away.</summary>
        public const float SprungPingSeconds = 7f, CoatSeconds = 8f;
        /// <summary>A floor this far above or below Diddy's feet still takes a pour (stairs, a kerb, a slope).</summary>
        public const float MaxPourRise = 1.5f;

        /// <summary>Whether a guest at this distance (flat), height difference and speed slips.</summary>
        public static bool Triggers(float flatDistance, float heightDifference, float speed, bool crouching) =>
            flatDistance <= Radius && Mathf.Abs(heightDifference) < MaxStep && speed >= TriggerSpeed && !crouching;

        /// <summary>Where a trap aimed at `aim` goes: no further than PlaceReach from Diddy on the ground plane.</summary>
        public static Vector3 ClampReach(Vector3 from, Vector3 aim)
        {
            Vector3 d = aim - from; d.y = 0f;
            if (d.magnitude > PlaceReach) d = d.normalized * PlaceReach;
            return new Vector3(from.x + d.x, aim.y, from.z + d.z);
        }

        /// <summary>
        /// Where to try pouring, best first. The crosshair point itself when it is floor within reach; then points along
        /// where he is aiming at his own feet's height, from the edge of his reach back to just in front of him. (The old
        /// pour raycast from the aim point's height: aiming at a wall, the sky or a far hill put that metres above or below
        /// the floor, so the cast missed and nearly every trap fell 1.2 m in front of him, wherever he aimed.)
        /// </summary>
        public static List<Vector3> PourSpots(Vector3 feet, Vector3 aim, Vector3 forward)
        {
            var spots = new List<Vector3>(4);
            Vector3 flat = aim - feet; flat.y = 0f;
            float distance = flat.magnitude;
            if (distance <= PlaceReach && Mathf.Abs(aim.y - feet.y) <= MaxPourRise) spots.Add(aim);
            Vector3 along = distance > .3f ? flat / distance : new Vector3(forward.x, 0f, forward.z).normalized;
            if (along.sqrMagnitude < .5f) along = Vector3.forward;
            float first = Mathf.Clamp(distance, 1.5f, PlaceReach);
            foreach (float reach in new[] { first, 3f, 1.5f })
            {
                if (reach > first + .01f) continue;
                Vector3 spot = feet + along * reach;
                bool repeat = false;
                foreach (var s in spots) if ((s - spot).sqrMagnitude < .04f) repeat = true;
                if (!repeat) spots.Add(spot);
            }
            return spots;
        }

        /// <summary>A trap there would sit on top of another.</summary>
        public static bool TooClose(Vector3 at, IEnumerable<Vector3> others)
        {
            foreach (var o in others)
            {
                Vector3 d = o - at; d.y = 0f;
                if (d.magnitude < MinSpacing && Mathf.Abs(o.y - at.y) < 2f) return true;
            }
            return false;
        }

        /// <summary>The trap to dry up when a new one would make too many: the oldest.</summary>
        public static int Oldest(IList<double> placedAt)
        {
            int best = -1;
            for (int i = 0; i < placedAt.Count; i++) if (best < 0 || placedAt[i] < placedAt[best]) best = i;
            return best;
        }
    }
}
