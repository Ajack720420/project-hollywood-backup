using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    // Dodged: a guest's dodge took them through a swing (EvadeRules); both the guest and the swinger hear about it.
    public enum CombatFeedbackKind : byte { Hit, Elimination, Stun, Damage, Heal, NearMiss, Dodged }

    // Particle burst kinds (CombatImpactEffects); here so the presentation rules (BloodRules) can be tested headless.
    public enum ImpactEffectKind : byte { AxeHit, BatStun, Elimination, OilSplash, SpatulaSmack, GreaseRepel, HelmetBlock, Splinters }

    public readonly struct CombatFeedback
    {
        public readonly CombatFeedbackKind Kind;
        public readonly Vector3 WorldPosition;
        public readonly int Amount;

        public CombatFeedback(CombatFeedbackKind kind, Vector3 position, int amount)
        {
            Kind = kind;
            WorldPosition = position;
            Amount = amount;
        }
    }

    // Adapted from the YN project's combat clarity overlays. Pure presentation policy;
    // damage and hit validation remain on Project Hollywood's authoritative host.
    public static class CombatFeedbackRules
    {
        public const float LowHealthThreshold = .45f;
        public const string CameraShakePreference = "ProjectHollywood.CameraShake";

        /// <summary>Camera trauma (0-1) added by a confirmed outcome. Taking damage shakes hardest; landing a blow
        /// jolts the view too (it should feel heavy), but briefly enough that the attacker keeps their aim.</summary>
        public static float ShakeTrauma(CombatFeedbackKind kind, int amount)
        {
            switch (kind)
            {
                case CombatFeedbackKind.Damage: return Mathf.Lerp(.35f, .8f, Mathf.Clamp01(amount / 50f));
                case CombatFeedbackKind.Elimination: return .6f;
                case CombatFeedbackKind.Stun: return .34f;
                case CombatFeedbackKind.Hit: return .3f;
                case CombatFeedbackKind.NearMiss: return .22f;
                case CombatFeedbackKind.Dodged: return .12f;
                default: return 0f;
            }
        }

        /// <summary>Hit marker scale: pops to 1.6x then settles to 1x over its first 0.12 s.</summary>
        public static float MarkerPunch(float age) => Punch(age, .6f, .12f);

        /// <summary>Scale that starts at 1 + overshoot and eases back to 1 over the duration.</summary>
        public static float Punch(float age, float overshoot, float duration)
            => 1f + overshoot * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / Mathf.Max(.0001f, duration))));

        /// <summary>Brief full-screen edge flash when hurt or healed; 0 once the flash has faded.</summary>
        public static float FlashAlpha(float age, float peak, float duration)
            => age < 0f || age >= duration ? 0f : peak * (1f - age / duration) * (1f - age / duration);

        /// <summary>Extra field of view (degrees) while moving fast, so speed reads on screen.</summary>
        public static float SpeedFovKick(bool sprinting, bool sugarRush, float horizontalSpeed)
        {
            if (horizontalSpeed < 1.5f) return 0f;
            return sugarRush ? 8f : sprinting ? 5f : 0f;
        }

        public static float LowHealthAlpha(int health, int maximum, float sinceDamage, float time)
        {
            if (maximum <= 0 || health <= 0) return 0f;
            float fraction = Mathf.Clamp01((float)health / maximum);
            float intensity = Mathf.Clamp01((LowHealthThreshold - fraction) / LowHealthThreshold);
            float envelope = Mathf.Lerp(1f, .14f, Mathf.Clamp01((sinceDamage - 2.5f) / 3.5f));
            float pulse = .5f + .5f * Mathf.Sin(time * Mathf.Lerp(2.2f, 6.5f, intensity));
            return intensity * envelope * Mathf.Lerp(.2f, .5f, pulse);
        }

        public static float ThreatBearing(Vector3 cameraForward, Vector3 playerForward, Vector3 toThreat)
        {
            cameraForward.y = toThreat.y = playerForward.y = 0f;
            if (toThreat.sqrMagnitude < .0001f) return 0f;
            if (cameraForward.sqrMagnitude < .0001f) cameraForward = playerForward;
            return Vector3.SignedAngle(cameraForward, toThreat, Vector3.up);
        }
    }
}
