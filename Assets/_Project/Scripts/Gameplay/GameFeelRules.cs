using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    public enum FootSurface : byte { Concrete, Wood, Grass, Carpet }

    /// <summary>Inputs for the local screen-effect mix. Every field is already known to the owning client.</summary>
    public struct ScreenFxInput
    {
        public bool survivor, stunned, hidden, spectating;
        public float healthFraction, sinceDamage, damageWeight, speed, threat, time;
    }

    /// <summary>Offsets added on top of the scene's own grade (vignette, saturation) or used as-is (aberration, lens).</summary>
    public struct ScreenFx
    {
        public float vignette, redness, chromatic, distortion, saturation;
    }

    /// <summary>Critically-tuned spring for camera offsets: kick it with an impulse and it settles back to zero.</summary>
    public struct FeelSpring
    {
        public float value, velocity;

        public void Kick(float impulse) => velocity += impulse;

        public float Step(float dt, float stiffness, float dampingRatio)
        {
            dt = Mathf.Clamp(dt, 0f, .05f);
            float damping = 2f * dampingRatio * Mathf.Sqrt(stiffness);
            velocity += (-stiffness * value - damping * velocity) * dt;
            value += velocity * dt;
            if (Mathf.Abs(value) < .0001f && Mathf.Abs(velocity) < .001f) value = velocity = 0f;
            return value;
        }

        public void Reset() => value = velocity = 0f;
    }

    /// <summary>
    /// Watches a body's height and reports how hard it just landed (0 = no landing this sample).
    /// Heights may arrive in steps (fixed-step movement, network snapshots), so speed is measured
    /// between changes, and a held height counts as "stopped falling" after a short pause.
    /// </summary>
    public sealed class LandingTracker
    {
        private float _height, _peakFall, _verticalSpeed;
        private double _changedAt;
        private bool _initialized;

        public float VerticalSpeed => _verticalSpeed;

        public void Reset() { _initialized = false; _peakFall = _verticalSpeed = 0f; }

        public float Sample(float height, double now)
        {
            if (float.IsNaN(height) || float.IsInfinity(height)) { Reset(); return 0f; }
            if (!_initialized) { _initialized = true; _height = height; _changedAt = now; return 0f; }
            float dy = height - _height;
            double elapsed = now - _changedAt;
            if (Mathf.Abs(dy) > 2.5f) { _height = height; _changedAt = now; _peakFall = _verticalSpeed = 0f; return 0f; }
            if (Mathf.Abs(dy) > .0005f)
            {
                _verticalSpeed = dy / (float)System.Math.Max(elapsed, 1.0 / 120.0);
                _height = height; _changedAt = now;
            }
            else if (elapsed > .12) _verticalSpeed = 0f;
            else return 0f;

            if (_verticalSpeed < -1f) { _peakFall = Mathf.Max(_peakFall, -_verticalSpeed); return 0f; }
            if (_verticalSpeed > -.6f && _peakFall > 0f)
            {
                float impact = GameFeelRules.LandingImpact(_peakFall);
                _peakFall = 0f;
                return impact;
            }
            return 0f;
        }
    }

    /// <summary>Presentation-only tuning for camera weight, surface footsteps and screen effects.</summary>
    public static class GameFeelRules
    {
        public const string ScreenEffectsPreference = "ProjectHollywood.ScreenEffects";

        // Stepping off a 20 cm stair reaches ~3.6 m/s; a full jump lands at ~7.4 m/s.
        public const float LandingSpeedFloor = 4.2f, LandingSpeedCeiling = 11f;

        public static float LandingImpact(float fallSpeed) =>
            Mathf.Clamp01(Mathf.InverseLerp(LandingSpeedFloor, LandingSpeedCeiling, fallSpeed));

        /// <summary>Downward velocity impulse (m/s) given to the camera pivot spring on landing.</summary>
        public static float LandingDipImpulse(float impact) => impact <= 0f ? 0f : -(1.4f + 3.2f * impact);

        /// <summary>Camera roll (degrees) leaning into sideways movement relative to the view.</summary>
        public static float StrafeRoll(float lateralSpeed) => -Mathf.Clamp(lateralSpeed / 6f, -1f, 1f) * 1.4f;

        /// <summary>
        /// Rotation impulse (deg/s) when hurt: the head snaps away from the attacker. <paramref name="localDirection"/> is
        /// the attacker's direction in camera-yaw space (x right, z forward).
        /// </summary>
        public static Vector3 DamageKick(Vector3 localDirection, float weight)
        {
            localDirection.y = 0f;
            if (localDirection.sqrMagnitude < .0001f) localDirection = Vector3.forward;
            localDirection.Normalize();
            float strength = Mathf.Lerp(55f, 110f, Mathf.Clamp01(weight));
            // Pitch up for a hit from the front, down a touch from behind; yaw and roll away from the side it came from.
            return new Vector3(-localDirection.z * strength * .6f - strength * .25f, -localDirection.x * strength * .5f,
                localDirection.x * strength * .45f);
        }

        /// <summary>FOV impulse (deg/s): landing a blow punches in, getting hit pops out.</summary>
        public static float FovPunch(CombatFeedbackKind kind)
        {
            switch (kind)
            {
                case CombatFeedbackKind.Elimination: return -68f;
                case CombatFeedbackKind.Hit: return -48f;
                case CombatFeedbackKind.Stun: return -36f;
                case CombatFeedbackKind.Damage: return 42f;
                case CombatFeedbackKind.NearMiss: return 30f; // a flinch: the view pops out as the axe whistles past
                case CombatFeedbackKind.Dodged: return 22f;
                default: return 0f;
            }
        }

        public static FootSurface ClassifySurface(string materialName, string objectName, bool terrain)
        {
            if (terrain) return FootSurface.Grass;
            if (TryClassify(materialName, out var surface)) return surface;
            if (TryClassify(objectName, out surface)) return surface;
            return FootSurface.Concrete;
        }

        private static readonly string[] HardFloorWords = { "tile", "marble", "concrete", "asphalt", "stone", "paving",
            "terrazzo", "limestone", "brick", "slate", "granite", "plaster", "stucco", "chrome", "metal", "steel",
            "membrane", "shingle", "roof", "ceiling" };
        private static readonly string[] CarpetWords = { "carpet", "rug", "velvet", "fabric", "felt", "upholster", "bathmat" };
        private static readonly string[] GrassWords = { "grass", "lawn", "turf", "terrain", "soil", "dirt", "mulch", "moss", "woodland",
            "garden", "hedge", "earth", "mud", "forest", "meadow", "_ground", "snow" };
        private static readonly string[] WoodWords = { "wood", "oak", "plank", "parquet", "teak", "walnut", "timber", "floorboard",
            "veneer", "laminate", "boardwalk", "mahogany", "hardwood", "deck" };

        private static bool TryClassify(string name, out FootSurface surface)
        {
            surface = FootSurface.Concrete;
            if (string.IsNullOrEmpty(name)) return false;
            if (ContainsAny(name, CarpetWords)) { surface = FootSurface.Carpet; return true; }
            if (ContainsAny(name, HardFloorWords)) { surface = FootSurface.Concrete; return true; }
            if (ContainsAny(name, GrassWords)) { surface = FootSurface.Grass; return true; }
            if (ContainsAny(name, WoodWords)) { surface = FootSurface.Wood; return true; }
            return false;
        }

        private static bool ContainsAny(string name, string[] words)
        {
            for (int i = 0; i < words.Length; i++)
                if (name.IndexOf(words[i], System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        public const float MaxChromatic = .3f;

        public static ScreenFx Screen(in ScreenFxInput input)
        {
            float hurt = CombatFeedbackRules.FlashAlpha(input.sinceDamage, 1f, .6f) * Mathf.Lerp(.6f, 1f, Mathf.Clamp01(input.damageWeight));
            float low = input.survivor && input.healthFraction > 0f
                ? Mathf.Clamp01((CombatFeedbackRules.LowHealthThreshold - input.healthFraction) / CombatFeedbackRules.LowHealthThreshold) : 0f;
            float pulse = low * (.75f + .25f * Mathf.Sin(input.time * Mathf.Lerp(2.2f, 6.5f, low)));
            float threat = Mathf.Clamp01(input.threat), speed = Mathf.Clamp01(input.speed);
            float stun = input.stunned ? 1f : 0f, hidden = input.hidden ? 1f : 0f;
            return new ScreenFx
            {
                vignette = Mathf.Min(.38f, .22f * hurt + .2f * pulse + .13f * threat + .16f * hidden + .05f * speed),
                redness = Mathf.Max(hurt, low * .7f),
                // Kept faint and off when sprinting: strong colour fringing splits every roofline and window into red/green/blue
                // and reads as broken rendering, not as a hit.
                chromatic = Mathf.Min(MaxChromatic, .28f * hurt + .15f * stun + .06f * threat * threat),
                distortion = .14f * hurt - .16f * speed + stun * .09f * Mathf.Sin(input.time * 3.1f),
                saturation = -Mathf.Min(80f, 45f * low + 30f * stun + 10f * hurt + (input.spectating ? 35f : 0f)),
            };
        }
    }
}
