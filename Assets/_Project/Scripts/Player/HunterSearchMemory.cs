using System;
using System.Collections.Generic;
using ProjectHollywood.Audio;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // Hunch: a hunter's gut feeling about the nearest guest (HunterBotController.Hunch) - rough, but it lasts the walk there.
    // Prowl: the area round a guest he has left alone too long (ProwlRules) - worth the walk from anywhere on the map.
    public enum HunterLeadSource { Sight, Footstep, HidingNoise, Ring, Blood, Hunch, Prowl }

    public struct HunterLead
    {
        public Vector3 position;
        public float confidence, reportedAt;
        public HunterLeadSource source;
        // Who the lead is about (a survivor's object id), or NoSubject for a place such as a ringing phone.
        public long subject;
    }

    /// <summary>
    /// What the hunter bot believes about survivors it cannot see: decaying leads from sight, footsteps and
    /// noises, plus how recently each patrol point was swept. Pure logic; the brain supplies path costs.
    /// </summary>
    public sealed class HunterSearchMemory
    {
        public const int Capacity = 8;
        public const long NoSubject = -1;
        public const float MergeRadius = 3f;
        // Metres of walking that cost as much as a full-confidence lead is worth. Gone cold (nobody seen for a while), a lead
        // across the map is worth the trip: the alternative is wandering about where nobody is.
        public const float PathCostScale = 40f, ColdPathCostScale = 160f;
        // A prowl (ProwlRules) is the walk across the map by design: on Cristal Lake that is 250 m round the lake, which at the
        // cold scale cost more than the lead was worth. At this scale it is still worth it on arrival, while a noise close by
        // (a footstep is .7) gets checked first.
        public const float ProwlPathCostScale = 400f;
        // Walls muffle a footstep to roughly half its open-air range.
        public const float OccludedHearing = .55f;
        public const float MovingSpeed = .6f;
        // Patrol points swept this recently are not worth revisiting yet.
        public const float StaleSeconds = 90f;

        private readonly List<HunterLead> _leads = new List<HunterLead>(Capacity);
        private float[] _visitedAt = Array.Empty<float>();

        public int Count => _leads.Count;
        public IReadOnlyList<HunterLead> Leads => _leads;

        public static float Lifetime(HunterLeadSource source) => source switch
        {
            HunterLeadSource.Sight => 20f,
            HunterLeadSource.Footstep => 9f,
            HunterLeadSource.HidingNoise => 30f,
            HunterLeadSource.Blood => 15f,
            HunterLeadSource.Hunch => 35f,
            HunterLeadSource.Prowl => 60f,
            _ => 25f
        };

        // A ring or a hiding-spot ping is a certain location; a footstep heard through a wall is not.
        public static float Weight(HunterLeadSource source) => source switch
        {
            HunterLeadSource.Sight => 1f,
            HunterLeadSource.Footstep => .7f,
            HunterLeadSource.HidingNoise => .9f,
            HunterLeadSource.Blood => .85f,
            HunterLeadSource.Hunch => .9f,
            HunterLeadSource.Prowl => .85f,
            _ => .95f
        };

        public static float Strength(in HunterLead lead, float now)
        {
            float age = now - lead.reportedAt;
            if (age < 0 || float.IsNaN(age)) age = 0;
            return Weight(lead.source) * lead.confidence * Mathf.Clamp01(1f - age / Lifetime(lead.source));
        }

        public void Report(Vector3 position, HunterLeadSource source, float confidence, float now, long subject = NoSubject)
        {
            if (!IsFinite(position) || float.IsNaN(confidence) || confidence <= 0) return;
            confidence = Mathf.Clamp01(confidence);
            var fresh = new HunterLead { position = position, confidence = confidence, reportedAt = now, source = source, subject = subject };
            // A survivor is in one place: a newer report about them moves their lead instead of leaving a trail.
            if (subject != NoSubject)
                for (int i = 0; i < _leads.Count; i++)
                    if (_leads[i].subject == subject) { _leads[i] = fresh; MergeInto(i, now); return; }
            for (int i = 0; i < _leads.Count; i++)
            {
                if ((_leads[i].position - position).sqrMagnitude > MergeRadius * MergeRadius) continue;
                // The newer report says where they are now; keep whichever claim is stronger.
                if (Strength(fresh, now) >= Strength(_leads[i], now) || _leads[i].source == source) _leads[i] = fresh;
                return;
            }
            if (_leads.Count < Capacity) { _leads.Add(fresh); return; }
            int weakest = 0;
            for (int i = 1; i < _leads.Count; i++)
                if (Strength(_leads[i], now) < Strength(_leads[weakest], now)) weakest = i;
            if (Strength(_leads[weakest], now) < Strength(fresh, now)) _leads[weakest] = fresh;
        }

        // After a subject's lead moves, absorb any anonymous lead it now sits on.
        private void MergeInto(int index, float now)
        {
            for (int i = _leads.Count - 1; i >= 0; i--)
            {
                if (i == index || _leads[i].subject != NoSubject ||
                    (_leads[i].position - _leads[index].position).sqrMagnitude > MergeRadius * MergeRadius) continue;
                if (Strength(_leads[i], now) > Strength(_leads[index], now))
                { var lead = _leads[index]; lead.confidence = Mathf.Max(lead.confidence, _leads[i].confidence); _leads[index] = lead; }
                _leads.RemoveAt(i);
                if (i < index) index--;
            }
        }

        /// <summary>
        /// Best lead worth walking to. pathLength returns metres, or a negative value when unreachable; pathCostScale is the
        /// walk that costs a whole full-confidence lead (PathCostScale, or ColdPathCostScale once the trail has gone cold).
        /// </summary>
        public bool TryBest(float now, Func<Vector3, float> pathLength, out HunterLead best, float pathCostScale = PathCostScale)
        {
            best = default;
            float bestScore = 0;
            for (int i = _leads.Count - 1; i >= 0; i--)
            {
                float strength = Strength(_leads[i], now);
                if (strength <= 0) { _leads.RemoveAt(i); continue; }
                float length = pathLength(_leads[i].position);
                if (length < 0 || float.IsNaN(length)) continue;
                float scale = _leads[i].source == HunterLeadSource.Prowl ? Mathf.Max(pathCostScale, ProwlPathCostScale) : pathCostScale;
                float score = strength - length / Mathf.Max(1f, scale);
                if (score > bestScore) { bestScore = score; best = _leads[i]; }
            }
            return bestScore > 0;
        }

        /// <summary>The hunter has looked here: drop every lead it has now checked.</summary>
        public void Resolve(Vector3 position, float radius)
        {
            for (int i = _leads.Count - 1; i >= 0; i--)
                if ((_leads[i].position - position).sqrMagnitude <= radius * radius) _leads.RemoveAt(i);
        }

        /// <summary>Drop what is known about one survivor (eliminated, or already searched for).</summary>
        public void Forget(long subject)
        {
            if (subject == NoSubject) return;
            for (int i = _leads.Count - 1; i >= 0; i--)
                if (_leads[i].subject == subject) _leads.RemoveAt(i);
        }

        public void Clear() => _leads.Clear();

        public void ResetPatrol(int pointCount, float now)
        {
            _visitedAt = new float[Mathf.Max(0, pointCount)];
            // Start as if swept a while ago so the first choice is driven by distance and jitter.
            for (int i = 0; i < _visitedAt.Length; i++) _visitedAt[i] = now - StaleSeconds;
        }

        public void MarkVisited(int index, float now)
        {
            if (index >= 0 && index < _visitedAt.Length) _visitedAt[index] = now;
        }

        public float Staleness(int index, float now) =>
            index >= 0 && index < _visitedAt.Length ? Mathf.Clamp(now - _visitedAt[index], 0, StaleSeconds * 2) : 0;

        /// <summary>
        /// Next patrol point: long-unswept areas first, nearer ones preferred, with jitter (0..1 per point)
        /// so the route is not predictable. <paramref name="bonus"/> (seconds of staleness) favours points the brain has a
        /// reason to look at, such as where the guests have to go. Returns -1 when none is reachable.
        /// </summary>
        public int PickPatrol(IReadOnlyList<Vector3> points, float now, Func<Vector3, float> pathLength, Func<int, float> jitter, int exclude = -1, Func<int, float> bonus = null)
        {
            if (points == null || points.Count != _visitedAt.Length) return -1;
            int best = -1; float bestScore = float.NegativeInfinity;
            for (int i = 0; i < points.Count; i++)
            {
                if (i == exclude) continue;
                float length = pathLength(points[i]);
                if (length < 0 || float.IsNaN(length)) continue;
                float score = Staleness(i, now) - length * .4f + jitter(i) * 25f + (bonus != null ? bonus(i) : 0f);
                if (score > bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        /// <summary>How far away the hunter can hear this survivor's footsteps; 0 when they are silent.</summary>
        public static float HearingRange(float speed, bool crouching, bool sprinting, bool lineOfSight)
        {
            if (float.IsNaN(speed) || speed < MovingSpeed) return 0;
            float range = StealthAudioRules.StepProfile(PlayerRole.Survivor, crouching, sprinting, false).Range;
            return lineOfSight ? range : range * OccludedHearing;
        }

        /// <summary>
        /// Where a sound seems to come from: exact up close, smeared by up to 15% of the distance far away.
        /// u and v are uniform random values in [0, 1).
        /// </summary>
        public static Vector3 PerceivedPosition(Vector3 source, Vector3 listener, float u, float v)
        {
            float error = Vector3.Distance(source, listener) * .15f * Mathf.Sqrt(Mathf.Clamp01(u));
            float angle = Mathf.Clamp01(v) * Mathf.PI * 2;
            return source + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * error;
        }

        /// <summary>
        /// Where to run to meet a fleeing target: its position advanced along its ground velocity by the time
        /// the hunter needs to get there, capped so a sudden turn does not send the hunter far off.
        /// </summary>
        public static Vector3 Intercept(Vector3 hunter, Vector3 target, Vector3 velocity, float hunterSpeed, float maxLead = 1.2f)
        {
            velocity.y = 0;
            if (!IsFinite(velocity) || velocity.sqrMagnitude < MovingSpeed * MovingSpeed || hunterSpeed <= .1f) return target;
            Vector3 flat = target - hunter; flat.y = 0;
            float lead = Mathf.Min(maxLead, flat.magnitude / hunterSpeed);
            return target + velocity * lead;
        }

        private static bool IsFinite(Vector3 v) =>
            !float.IsNaN(v.x) && !float.IsInfinity(v.x) && !float.IsNaN(v.y) && !float.IsInfinity(v.y) &&
            !float.IsNaN(v.z) && !float.IsInfinity(v.z);
    }
}
