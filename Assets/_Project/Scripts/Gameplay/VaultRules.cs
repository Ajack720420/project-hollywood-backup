using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>What a vault goes over, which picks its clip: a railing or table, a fallen barricade, a back window, a pool edge.</summary>
    public enum VaultKind : byte { None, Tall, Low, Window, HaulOut }

    /// <summary>
    /// Vaults (locomotion plan phase 5). The host still moves the capsule along a straight line plus an arc in the same time as
    /// before; the line is now eased in and out. Every peer plays the vault's clip by how far along that line the body is (so a
    /// longer or shorter vault stretches the clip instead of running it by the clock), and a tall vault puts the hands on the
    /// obstacle's top. Pure, so it is checked headlessly.
    /// </summary>
    public static class VaultRules
    {
        /// <summary>How strongly the line is eased: the speed runs 0.7x at the ends and 1.3x over the middle.</summary>
        public const float EaseAmount = .3f;

        /// <summary>Share of the line covered at a share of the time: same start, end and total time, slower at each end.</summary>
        public static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t - EaseAmount * Mathf.Sin(2f * Mathf.PI * t) / (2f * Mathf.PI);
        }

        /// <summary>How far along the line (0 to 1, flat) a position is.</summary>
        public static float Progress(Vector3 position, Vector3 from, Vector3 to)
        {
            Vector2 line = new Vector2(to.x - from.x, to.z - from.z);
            float length2 = line.sqrMagnitude;
            if (length2 < 1e-4f) return 1f;
            return Mathf.Clamp01(Vector2.Dot(new Vector2(position.x - from.x, position.z - from.z), line) / length2);
        }

        /// <summary>The clip for a vault: the box vault, the running leap for a low hurdle, the head-first dive for a window.</summary>
        public static string ClipFor(VaultKind kind)
        {
            switch (kind)
            {
                case VaultKind.Low: return "jump_run";
                case VaultKind.Window: return "dive";
                case VaultKind.HaulOut: return "swim_out";
                default: return "vault";
            }
        }

        // ---- the tall vault drawn at the clip's own height, its hands timed to the obstacle

        /// <summary>The host's arc (metres at the middle of the line) for a vault without one of its own (railings, barricades).</summary>
        public const float TallArc = .8f;
        /// <summary>The top of the box in the source clip (metres), and where the hands are mid-plant in the baked "vault" (seconds).</summary>
        public const float ClipBoxTop = .88f, PlantClipTime = .14f;
        /// <summary>How far ahead of the pelvis the clip's hands are at the plant, and how far past the near edge they go down (metres).</summary>
        public const float HandsAhead = .4f, HandPastEdge = .15f;

        /// <summary>How high the capsule is above its straight line at a share of it (the host's sine arc).</summary>
        public static float ArcAt(float progress, float arc) => Mathf.Sin(Mathf.Clamp01(progress) * Mathf.PI) * arc;

        /// <summary>Share of the line at which the hands go down: the pelvis that far along puts them just past the near edge.</summary>
        public static float PlantProgress(float nearEdge, float lineLength) =>
            lineLength < .1f ? .3f : Mathf.Clamp((nearEdge + HandPastEdge - HandsAhead) / lineLength, .05f, .7f);

        /// <summary>
        /// The share of the clip's travel to show at a share of the line, so the hands go down on the obstacle wherever along the
        /// line it stands. A vault started well short of the obstacle runs on (negative: the gait shows) until the clip, played
        /// from its start at the line's own pace, reaches its plant (<paramref name="plantShare"/>) at <paramref name="plantAt"/>.
        /// One started close plays its run-up quicker instead: two straight pieces that meet at the plant.
        /// </summary>
        public static float AlignedShare(float progress, float plantAt, float plantShare)
        {
            progress = Mathf.Clamp01(progress); plantAt = Mathf.Clamp(plantAt, .01f, .99f); plantShare = Mathf.Clamp(plantShare, .01f, .99f);
            float start = (plantAt - plantShare) / (1f - plantShare);
            if (start > 0f) return progress < start ? -1f : (progress - start) / (1f - start);
            return progress <= plantAt ? progress / plantAt * plantShare : plantShare + (progress - plantAt) / (1f - plantAt) * (1f - plantShare);
        }

        /// <summary>
        /// How much the hands are held on the top at a share of the line: on from just before the plant until the pelvis is over
        /// the obstacle's far side, faded over <see cref="HoldFade"/> of the line each way. The hands stay put in the world while
        /// the body swings over, as long as the line says they would, not as long as the (fast-played) clip does.
        /// </summary>
        public const float HoldFade = .05f;
        public static float HandHold(float progress, float plantAt, float releaseAt)
        {
            if (releaseAt <= plantAt) releaseAt = plantAt + HoldFade;
            float into = Mathf.InverseLerp(plantAt - HoldFade, plantAt, progress), outOf = 1f - Mathf.InverseLerp(releaseAt, releaseAt + HoldFade, progress);
            return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(into, outOf)));
        }

        /// <summary>Share of the line at which the hands let go: the pelvis this far past the obstacle's far edge.</summary>
        public const float ReleasePast = -.05f;
        public static float ReleaseProgress(float farEdge, float lineLength, float plantAt) =>
            lineLength < .1f ? plantAt + .2f : Mathf.Clamp((farEdge + ReleasePast) / lineLength, plantAt + HoldFade, .9f);

        /// <summary>How much higher the body goes over an obstacle taller than the clip's box (lower over a lower one), at a share of the clip.</summary>
        public static float Lift(float obstacleTop, float clipShare) =>
            Mathf.Clamp(obstacleTop - ClipBoxTop, -.4f, .5f) * Mathf.Sin(Mathf.Clamp01(clipShare) * Mathf.PI);

        /// <summary>The part of the clip the line covers (seconds of the baked clip): the leap's flight for a hurdle, else all of it.</summary>
        public static void Span(VaultKind kind, float clipDuration, out float from, out float to)
        {
            if (kind == VaultKind.Low) { from = AirMotionRules.RunTakeOff; to = Mathf.Min(clipDuration, AirMotionRules.RunTouchDown); return; }
            from = 0f; to = clipDuration;
        }

        /// <summary>
        /// The clip time at a share of the line. With the clip's own travel (distCurve), the time at which it has gone that share
        /// of its own way between <paramref name="from"/> and <paramref name="to"/>; without, that share of the time.
        /// </summary>
        public static float ClipTime(float progress, float from, float to, float[] distCurve, float fps)
        {
            progress = Mathf.Clamp01(progress);
            if (distCurve == null || distCurve.Length < 2 || fps <= 0f) return Mathf.Lerp(from, to, progress);
            float a = DistanceMatchRules.DistanceAt(distCurve, fps, from), b = DistanceMatchRules.DistanceAt(distCurve, fps, to);
            if (b - a < .05f) return Mathf.Lerp(from, to, progress);
            return Mathf.Clamp(DistanceMatchRules.TimeAt(distCurve, fps, Mathf.Lerp(a, b, progress)), from, to);
        }

        /// <summary>
        /// When the hands are on the obstacle in a tall vault (seconds of the baked "vault", trimmed from 0.28 s of the box vault:
        /// the left hand is down from 0.33 to 0.50 s in the source, the right from 0.37): weight 0 to 1, faded in and out.
        /// </summary>
        public const float PlantFrom = .04f, PlantUntil = .24f, PlantFade = .05f;
        public static float HandPlant(float clipTime)
        {
            if (clipTime <= PlantFrom - PlantFade || clipTime >= PlantUntil + PlantFade) return 0f;
            float into = Mathf.InverseLerp(PlantFrom - PlantFade, PlantFrom, clipTime), outOf = 1f - Mathf.InverseLerp(PlantUntil, PlantUntil + PlantFade, clipTime);
            return Mathf.SmoothStep(0f, 1f, Mathf.Min(into, outOf));
        }

        /// <summary>A hand is put on a top no further than this below it, or this above it (metres): beyond that the clip's hand stays.</summary>
        public const float PlantReachDown = .45f, PlantReachUp = .2f;
        public static bool CanPlant(float handY, float topY) => topY <= handY + PlantReachUp && topY >= handY - PlantReachDown;

        /// <summary>
        /// After a window dive the roll plays on from the landing (the "dive_roll" clip, hands down to standing): this fast
        /// standing still, faster when running out of it, for at most <see cref="RollLongest"/> seconds.
        /// </summary>
        public const float RollRate = 1.6f, RollLongest = .9f, RollClipSpeed = 2.4f;
        public static float RollPlayRate(float planarSpeed) => Mathf.Clamp(planarSpeed / RollClipSpeed, RollRate, 2.6f);
    }
}
