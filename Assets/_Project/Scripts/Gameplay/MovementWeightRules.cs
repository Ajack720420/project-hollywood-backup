using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Weight in real movement (locomotion plan phase 6, opt-in). With it on, the capsule's ground velocity is simulation state:
    /// each physics tick it moves toward what the stick asks for at a limited rate, reaching full speed from standing in
    /// <c>moveAccelerationSeconds</c> and stopping from full speed in <c>moveBrakingSeconds</c>; turning and reversing go at the
    /// acceleration rate. Both at 0 (the shipped default) is the old movement exactly: the velocity is whatever the stick asks.
    /// The host and the owner's prediction step it identically, and the snapshot carries it so a replay starts from the
    /// host's. Pure, so it is checked headlessly.
    /// </summary>
    public static class MovementWeightRules
    {
        /// <summary>
        /// Dev override for tests and footage: PH_WEIGHT="0.15,0.12" (accelerate, brake seconds) or "off". Host and client must
        /// agree, so it is for one-process runs; a real match takes the values from GameConfig, which every build ships alike.
        /// </summary>
        public static readonly string Override = System.Environment.GetEnvironmentVariable("PH_WEIGHT");

        /// <summary>The seconds to use: the override when set, else the config's.</summary>
        public static void Settings(float configAccelerate, float configBrake, out float accelerate, out float brake) =>
            Apply(Override, configAccelerate, configBrake, out accelerate, out brake);

        /// <summary>An override string ("0.15,0.12", "0.15", "off", or empty for none) over the config's seconds.</summary>
        public static void Apply(string text, float configAccelerate, float configBrake, out float accelerate, out float brake)
        {
            accelerate = configAccelerate; brake = configBrake;
            if (string.IsNullOrEmpty(text)) return;
            if (text == "off") { accelerate = brake = 0f; return; }
            var parts = text.Split(',');
            if (parts.Length > 0 && float.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float a)) accelerate = Mathf.Max(0f, a);
            if (parts.Length > 1 && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float b)) brake = Mathf.Max(0f, b);
            else brake = accelerate;
        }

        /// <summary>Whether the movement has any weight at all with these seconds.</summary>
        public static bool On(float accelerate, float brake) => accelerate > 0f || brake > 0f;

        /// <summary>
        /// One tick: the ground velocity moves from <paramref name="current"/> toward <paramref name="wanted"/> (both flat) at
        /// full speed over the given seconds; letting go of the stick uses the braking seconds, anything else the acceleration's.
        /// A seconds value of 0 makes that kind of change instant.
        /// </summary>
        public static Vector3 Step(Vector3 current, Vector3 wanted, float topSpeed, float accelerate, float brake, float dt)
        {
            current.y = 0f; wanted.y = 0f;
            bool stopping = wanted.sqrMagnitude < 1e-6f;
            float seconds = stopping ? brake : accelerate;
            if (seconds <= 0f || dt <= 0f) return wanted;
            float rate = Mathf.Max(topSpeed, current.magnitude) / seconds;
            return Vector3.MoveTowards(current, wanted, rate * dt);
        }

        /// <summary>How far a body moving at this speed still slides once it brakes (metres), for the stop clip (MotionDriver).</summary>
        public static float StoppingDistance(float speed, float topSpeed, float brake)
        {
            if (brake <= 0f || speed <= 0f) return 0f;
            float rate = Mathf.Max(topSpeed, speed) / brake;
            return speed * speed / (2f * rate);
        }

        /// <summary>
        /// Whether two ground velocities differ enough that the owner's prediction must be corrected (m/s): as tight as the
        /// position check, since a velocity off by this much puts the body off by a centimetre within a few ticks.
        /// </summary>
        public const float CorrectAbove = .05f;
        public static bool NeedsCorrection(Vector3 predicted, Vector3 authoritative) =>
            new Vector2(predicted.x - authoritative.x, predicted.z - authoritative.z).sqrMagnitude > CorrectAbove * CorrectAbove;
    }
}
