using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Diddy's baby-oil slip traps (MatchStateNetwork.OilTraps). Holding the bottle button pours one on the floor in front of
    /// him; it stays there all round, hard to see, until a guest runs through it and goes flying (the slip knockdown and
    /// its ragdoll slide), when Diddy gets a ping on where. Planting the seeds early is the point: the phones, the shops and
    /// the doorways guests have to use. A trap works twice, then dries; at most MaxActive lie about (a new one dries the
    /// oldest); charges come back one at a time. Guests who see one can tiptoe through it crouched.
    /// </summary>
    public static class OilTrapRules
    {
        public const int MaxActive = 5, StartCharges = 3, MaxCharges = 3, UsesPerTrap = 2;
        public const float RechargeSeconds = 22f;
        /// <summary>How close to the centre a guest's feet must come, and how fast they must be going (a crouch never slips).</summary>
        public const float Radius = 1.35f, TriggerSpeed = 1.2f, MaxStep = 1.2f;
        /// <summary>Traps keep this far apart, and go down at most this far in front of Diddy.</summary>
        public const float MinSpacing = 3.5f, PlaceReach = 4.5f;
        /// <summary>Holding the bottle button this long pours a trap; a shorter press throws the bottle as before.</summary>
        public const float HoldToPour = .4f;
        /// <summary>A guest sees a trap's sheen only this close; Diddy always sees his own.</summary>
        public const float GuestSeeDistance = 5f;
        /// <summary>How long Diddy's ping stays up after a trap goes off, and the oil a slipper carries away.</summary>
        public const float SprungPingSeconds = 7f, CoatSeconds = 3f;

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
