using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// The AI Diddy reading a wounded guest's blood trail. A hurt guest drips as they go (BloodPresenter draws it for
    /// players); the host keeps the same trail as the places the guest passed while hurt, so the bot never depends on
    /// anyone's blood setting. Spotting fresh drops close by, he follows them on to the newest he can make out and goes
    /// there; where the trail stops, he searches. A medkit stops the bleeding, and so the trail. Plain numbers and lists,
    /// checked without Unity.
    /// </summary>
    public static class BloodTrailRules
    {
        /// <summary>Metres between trail points (about the drip spacing of a badly hurt guest), and how long drops stay fresh enough to follow.</summary>
        public const float Spacing = 1.2f, FreshSeconds = 35f;
        /// <summary>How close (flat metres, at normal sight) he has to be to notice drops on the floor, and how much trail he can follow on from there in one look.</summary>
        public const float SpotRange = 7f, ReadAhead = 14f;
        /// <summary>A trail point a floor away (more than this up or down) is not one he can see from here.</summary>
        public const float FloorGap = 2.5f;
        /// <summary>Lead confidence: fresh drops are near certain, ones about to dry barely worth the walk.</summary>
        public const float FreshConfidence = .85f, StaleConfidence = .45f;
        /// <summary>Reaching a lead, the trail "goes on" if the next point he can read is at least this far off.</summary>
        public const float GoesOn = 2.5f;

        /// <summary>Add where a bleeding guest is now, if they've moved a drop's spacing since the last point.</summary>
        public static void Record(List<Vector3> points, List<float> times, Vector3 position, float now)
        {
            if (points.Count > 0 && (points[points.Count - 1] - position).sqrMagnitude < Spacing * Spacing) return;
            points.Add(position); times.Add(now);
        }

        /// <summary>Forget drops too dry to follow (the oldest come first).</summary>
        public static void Prune(List<Vector3> points, List<float> times, float now)
        {
            int dry = 0;
            while (dry < times.Count && now - times[dry] > FreshSeconds) dry++;
            if (dry > 0) { points.RemoveRange(0, dry); times.RemoveRange(0, dry); }
        }

        /// <summary>
        /// From where he stands: the nearest fresh drop he could notice (spotted), then on along the trail the way the guest
        /// went, as far as he can make out (lead), and how sure that lead is. False when no drop is close enough.
        /// <paramref name="sight"/> scales the spotting range (the difficulty's hunterSight).
        /// </summary>
        public static bool Read(IReadOnlyList<Vector3> points, IReadOnlyList<float> times, Vector3 hunter, float now, float sight,
            out int spotted, out int lead, out float confidence)
        {
            spotted = lead = -1; confidence = 0f;
            if (points == null || times == null || points.Count == 0 || points.Count != times.Count) return false;
            float range = SpotRange * Mathf.Max(.1f, sight);
            float best = range * range;
            for (int i = 0; i < points.Count; i++)
            {
                float age = now - times[i];
                if (age < 0f || age > FreshSeconds) continue;
                Vector3 d = points[i] - hunter;
                if (Mathf.Abs(d.y) > FloorGap) continue;
                d.y = 0f;
                float distance = d.sqrMagnitude;
                if (distance <= best) { best = distance; spotted = i; }   // <=: of two equally near, the newer
            }
            if (spotted < 0) return false;
            lead = spotted;
            float along = 0f;
            for (int i = spotted + 1; i < points.Count; i++)
            {
                along += Vector3.Distance(points[i - 1], points[i]);
                if (along > ReadAhead) break;
                lead = i;
            }
            confidence = Mathf.Lerp(FreshConfidence, StaleConfidence, Mathf.Clamp01((now - times[lead]) / FreshSeconds));
            return true;
        }
    }
}
