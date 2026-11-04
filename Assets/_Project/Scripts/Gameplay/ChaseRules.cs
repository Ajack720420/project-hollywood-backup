using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Chase tuning. The host raises a survivor's chase heat while a hunter has them in view and lets it cool once they
    /// break sight; peers only present it (stinger, banners, chase music). Works the same for human and AI hunters.
    /// </summary>
    public static class ChaseRules
    {
        public const float ViewRange = 20f, LitViewRange = 30f, ViewHalfAngle = 70f;
        public const float StartHeat = .6f, EndHeat = .05f, CoolPerSecond = .25f;
        public const float StingerCooldown = 6f;
        public const float NearMissExtraRange = 1.3f, NearMissHalfAngle = 75f, NearMissHeat = .9f;

        /// <summary>True when the hunter at <paramref name="eye"/> facing <paramref name="forward"/> has the survivor in view (sight line checked separately).</summary>
        public static bool InView(Vector3 eye, Vector3 forward, Vector3 survivor, bool survivorLit)
        {
            Vector3 to = survivor - eye; to.y = 0f; forward.y = 0f;
            float distance = to.magnitude, range = survivorLit ? LitViewRange : ViewRange;
            if (distance > range) return false;
            if (distance < 2.5f) return true; // too close to slip past, whatever way he is facing
            return forward.sqrMagnitude > .0001f && Vector3.Angle(forward, to) <= ViewHalfAngle;
        }

        /// <summary>Heat per second while in view: closer is hotter (about 0.4 s point blank, 1.6 s at the edge of view).</summary>
        public static float RisePerSecond(float distance, float range = ViewRange) =>
            Mathf.Lerp(2.5f, .6f, Mathf.Clamp01(distance / Mathf.Max(1f, range)));

        public static float Step(float heat, bool seen, float distance, float dt, float range = ViewRange) =>
            Mathf.Clamp01(heat + (seen ? RisePerSecond(distance, range) : -CoolPerSecond) * Mathf.Max(0f, dt));

        public static byte Publish(float heat) => (byte)Mathf.RoundToInt(Mathf.Clamp01(heat) * 100f);
        public static float Read(byte published) => published / 100f;

        /// <summary>Chase on/off with hysteresis so a flicker of sight never toggles it.</summary>
        public static bool Chasing(bool wasChasing, float heat) => wasChasing ? heat > EndHeat : heat >= StartHeat;

        /// <summary>Chase music level (0-1) from heat: silent below the start of a chase, full at peak heat.</summary>
        public static float MusicLevel(float heat, bool chasing) =>
            chasing ? Mathf.SmoothStep(.35f, 1f, Mathf.InverseLerp(EndHeat, 1f, heat)) : 0f;

        /// <summary>
        /// Where the chase theme (Resources/Audio/Music/ChaseTheme, a 3-minute track) picks up. Each chase carries on from
        /// where the last one left it, a beat or two back so the entry has something under it, so a match's chases walk
        /// through the whole track instead of replaying its first seconds. Past the last stretch (the fade-out) it starts over.
        /// </summary>
        public static float ThemeStart(float savedSeconds, float lengthSeconds)
        {
            const float rewind = 1.5f, fadeOut = 12f;
            if (float.IsNaN(savedSeconds) || float.IsNaN(lengthSeconds) || lengthSeconds <= fadeOut * 2f) return 0f;
            float start = savedSeconds - rewind;
            return start <= 0f || start >= lengthSeconds - fadeOut ? 0f : start;
        }

        /// <summary>An axe that hit nothing but passed close to this survivor, in front of the hunter.</summary>
        public static bool NearMiss(Vector3 hunter, Vector3 hunterForward, Vector3 survivor, float reach)
        {
            Vector3 to = survivor - hunter; to.y = 0f; hunterForward.y = 0f;
            float distance = to.magnitude;
            return distance > .05f && distance <= reach + NearMissExtraRange && Vector3.Angle(hunterForward, to) <= NearMissHalfAngle;
        }
    }
}
