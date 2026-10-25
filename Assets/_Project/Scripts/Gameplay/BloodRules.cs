using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Numbers for the blood layer (CombatImpactEffects' spray, BloodDecals, BloodPresenter, the screen blood) and for the
    /// weight of a landed melee blow (MeleeImpactFeel: hit-stop, body recoil, camera strike). Presentation only: the
    /// host's hit validation, damage and movement never read any of it.
    /// </summary>
    public static class BloodRules
    {
        /// <summary>PlayerPrefs switch for the blood (on by default). Off, hits keep the old sparks and nothing is painted.</summary>
        public const string GorePreference = "ProjectHollywood.Blood";

        /// <summary>Most splats, drips and pools kept in the world at once; past that the oldest is reused.</summary>
        public static int DecalBudget(bool desktop) => desktop ? 160 : 48;

        /// <summary>Only the axe draws blood. The bat, spatula and helmet are blunt and keep their sparks.</summary>
        public static bool Bleeds(ImpactEffectKind kind) => kind == ImpactEffectKind.AxeHit || kind == ImpactEffectKind.Elimination;

        // ---------------------------------------------------------------- the spray on a hit
        public static int DropletCount(ImpactEffectKind kind) =>
            kind == ImpactEffectKind.Elimination ? 72 : kind == ImpactEffectKind.AxeHit ? 40 : 0;

        /// <summary>Splats the spray paints on nearby walls and floor.</summary>
        public static int SplatCount(ImpactEffectKind kind) =>
            kind == ImpactEffectKind.Elimination ? 9 : kind == ImpactEffectKind.AxeHit ? 5 : 0;

        /// <summary>How far the spray can reach a wall or the floor (metres).</summary>
        public const float SplatReach = 3.2f;
        /// <summary>A splat appears this long per metre after the hit, as the spray arrives.</summary>
        public const float SplatSecondsPerMetre = .1f;
        /// <summary>Height above the surface. Over a centimetre, like the map's z-fight fixes.</summary>
        public const float SurfaceOffset = .012f;

        // ---------------------------------------------------------------- wounds and bodies
        /// <summary>Seconds between drips from a hurt guest standing still; 0 when unhurt. The worse the wound, the faster.</summary>
        public static float DripInterval(float healthFraction)
        {
            if (healthFraction >= .999f || healthFraction <= 0f) return 0f;
            return Mathf.Lerp(.5f, 2.8f, Mathf.InverseLerp(.1f, .9f, healthFraction));
        }

        /// <summary>Metres a hurt guest moves between drips, so they leave a trail at any speed.</summary>
        public static float DripSpacing(float healthFraction) => Mathf.Lerp(.8f, 2.6f, Mathf.InverseLerp(.1f, .9f, healthFraction));

        /// <summary>Full pool radius under a body (metres), how long it takes to spread, and the delay while the body falls.</summary>
        public const float EliminationPool = 1f, DownedPool = .6f, PoolGrowSeconds = 7f, PoolDelay = .9f;

        /// <summary>A pool's radius: a small spill that spreads fast at first and then slows to the full size.</summary>
        public static float PoolRadius(float age, float full, float growSeconds)
        {
            float t = Mathf.Clamp01(age / Mathf.Max(.01f, growSeconds));
            return full * Mathf.Lerp(.12f, 1f, 1f - (1f - t) * (1f - t) * (1f - t));
        }

        /// <summary>Metres crawled between smears while down.</summary>
        public const float SmearSpacing = .45f;

        // ---------------------------------------------------------------- bloody footprints
        /// <summary>A pool or a splatter on the floor is wet enough to step in for this long after it was spilled (seconds).</summary>
        public const float WetSeconds = 150f;
        /// <summary>Prints left after stepping in blood, fading as the soles run dry.</summary>
        public const int FootprintSteps = 10;
        /// <summary>A print's half-length (the quad's radius; the sole fills the middle of it) and how far each foot sits off the line walked.</summary>
        public const float FootprintSize = .17f, FootSpread = .11f;
        /// <summary>Faster than this (m/s) up or down, the feet are off the ground (a jump, a fall): no print.</summary>
        public const float AirborneSpeed = 1.6f;

        /// <summary>Metres between one foot coming down and the other at this speed (m/s): short walking steps, long running strides.</summary>
        public static float StrideLength(float speed) => Mathf.Lerp(.62f, 1.1f, Mathf.InverseLerp(1.2f, 6.5f, speed));

        /// <summary>How faint the print is (0 a full print .. 3 the last broken smudge) with this many prints left on the soles.</summary>
        public static int FootprintLevel(int stepsLeft) => Mathf.Clamp((FootprintSteps - Mathf.Clamp(stepsLeft, 1, FootprintSteps)) * 4 / FootprintSteps, 0, 3);

        /// <summary>Whether a foot coming down at <paramref name="feet"/> is in a mark of this size and age: inside most of a pool,
        /// or the middle of a splatter on the floor (a few drops don't count), while it's wet.</summary>
        public static bool StepsIn(float horizontalDistance, float verticalDistance, float markRadius, bool pool, float age) =>
            age >= 0f && age < WetSeconds && Mathf.Abs(verticalDistance) < .35f && horizontalDistance < markRadius * (pool ? .85f : .55f);

        // ---------------------------------------------------------------- the bloody axe
        /// <summary>How much blood the blade picks up from a hit or a kill (it saturates at 1 and stays all match).</summary>
        public const float AxeBloodPerHit = .4f, AxeBloodPerKill = .75f;
        /// <summary>Wet blood darkens to dried over this many seconds after the last hit.</summary>
        public const float AxeDrySeconds = 50f;

        // ---------------------------------------------------------------- melee weight
        /// <summary>Hit-stop: both bodies hold their pose this long when the blow lands (seconds). Heavier blows hold longer.</summary>
        public static float HitStopSeconds(ImpactEffectKind kind)
        {
            switch (kind)
            {
                case ImpactEffectKind.Elimination: return .13f;
                case ImpactEffectKind.AxeHit: return .085f;
                case ImpactEffectKind.BatStun: return .075f;
                case ImpactEffectKind.HelmetBlock: return .06f;
                case ImpactEffectKind.SpatulaSmack: return .055f;
                default: return 0f;
            }
        }

        /// <summary>How far the victim's body is knocked along the blow (metres), then sprung back. The body only: the capsule never moves.</summary>
        public static float RecoilDistance(ImpactEffectKind kind)
        {
            switch (kind)
            {
                case ImpactEffectKind.Elimination: return .24f;
                case ImpactEffectKind.AxeHit: return .17f;
                case ImpactEffectKind.BatStun: return .14f;
                case ImpactEffectKind.SpatulaSmack: return .12f;
                case ImpactEffectKind.HelmetBlock: return .09f;
                default: return 0f;
            }
        }

        /// <summary>Spine lean (degrees) away from the blow at full recoil.</summary>
        public static float RecoilLean(ImpactEffectKind kind) => RecoilDistance(kind) * 90f;

        /// <summary>Recoil, 0..1, at an age after the hit-stop ends: snaps out in 60 ms and eases back over 0.35 s.</summary>
        public static float RecoilCurve(float age)
        {
            if (age <= 0f) return 0f;
            if (age < .06f) { float t = age / .06f; return 1f - (1f - t) * (1f - t); }
            return 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((age - .06f) / .35f));
        }

        /// <summary>The victim shudders this much (metres) while held in the hit-stop, fading out by its end.</summary>
        public const float StopShudder = .02f;

        /// <summary>
        /// The attacker's camera when a blow lands (deg/s impulse, x pitch, y yaw, z roll): a nod down into the hit and a
        /// roll along the swing. The victim's side is GameFeelRules.DamageKick.
        /// </summary>
        public static Vector3 StrikeKick(CombatFeedbackKind kind)
        {
            switch (kind)
            {
                case CombatFeedbackKind.Elimination: return new Vector3(62f, -8f, -28f);
                case CombatFeedbackKind.Hit: return new Vector3(40f, -5f, -18f);
                case CombatFeedbackKind.Stun: return new Vector3(30f, -4f, -12f);
                default: return Vector3.zero;
            }
        }

        /// <summary>The swinger's own camera (deg/s): drawn back with the wind-up, then whipped across at the moment of contact.</summary>
        public static readonly Vector3 SwingWindUp = new Vector3(-7f, 16f, 7f), SwingSweep = new Vector3(12f, -30f, -12f);

        // ---------------------------------------------------------------- screen blood (the victim's own view)
        public const float ScreenBloodSeconds = 3f;

        /// <summary>Peak opacity of the screen blood for a hit of this size.</summary>
        public static float ScreenBloodPeak(int damage) => Mathf.Lerp(.5f, .92f, Mathf.Clamp01(damage / 50f));

        /// <summary>Screen blood opacity: splashes on in 60 ms, holds half a second, then fades out by ScreenBloodSeconds.</summary>
        public static float ScreenBloodAlpha(float age, float peak)
        {
            if (age < 0f || age >= ScreenBloodSeconds) return 0f;
            if (age < .06f) return peak * age / .06f;
            if (age < .56f) return peak;
            return peak * (1f - Mathf.SmoothStep(0f, 1f, (age - .56f) / (ScreenBloodSeconds - .56f)));
        }
    }
}
