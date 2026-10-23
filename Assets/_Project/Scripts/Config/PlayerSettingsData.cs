using System;
using UnityEngine;

namespace ProjectHollywood.Config
{
    [Serializable]
    public sealed class PlayerSettingsData
    {
        // Graphics presets: Low, Medium (the default), High; Custom once any single graphics option is changed by hand.
        public static readonly string[] PresetNames = { "Low", "Medium", "High", "Custom" };
        public const int MediumPreset = 1;
        // Bumped when the shipped defaults change, so saved settings pick them up once (2 = Medium + 1600x900).
        public const int CurrentDefaults = 2;

        public int preset = MediumPreset;
        public float renderScale = 1f;
        public int shadows = 1;
        public int antiAliasing = 1;
        public int textureLimit;
        public bool vSync;
        public int frameLimit = 60;
        public float fieldOfView = 60f;
        // Multiplies the level's night ambient light (1 = the art pass as authored; the default lifts it so the street reads).
        public float brightness = 2.5f;
        public float lookSensitivity = 180f;
        public float stickDeadzone = .15f;
        public bool invertLookY;
        public int defaultsVersion;

        /// <summary>The Unity quality level (LOD distance, skinning, reflection probes, anisotropy) that goes with this setup.</summary>
        public int QualityLevel => (preset == 3 ? shadows : preset) switch { 0 => 1, 2 => 3, _ => 2 };   // Low, High, else Medium

        public void Sanitize()
        {
            preset = Mathf.Clamp(preset, 0, 3);
            renderScale = FiniteClamp(renderScale, .7f, 1f, 1f);
            shadows = Mathf.Clamp(shadows, 0, 2);
            antiAliasing = Mathf.Clamp(antiAliasing, 0, 2);
            textureLimit = Mathf.Clamp(textureLimit, 0, 2);
            if (frameLimit != 30 && frameLimit != 60 && frameLimit != 90 && frameLimit != 120 && frameLimit != 144 && frameLimit != 0) frameLimit = 60;
            fieldOfView = FiniteClamp(fieldOfView, 50, 90, 60);
            brightness = FiniteClamp(brightness, .6f, 3.5f, 2.5f);
            lookSensitivity = FiniteClamp(lookSensitivity, 60, 300, 180);
            stickDeadzone = FiniteClamp(stickDeadzone, .05f, .35f, .15f);
        }

        /// <summary>
        /// Application.targetFrameRate for a frame limit. Unlimited (0) is -1, as fast as it goes, on desktop; on phones -1
        /// means the platform default of 30 FPS, so there unlimited is the display's own refresh rate (60 if it isn't known).
        /// </summary>
        public static int TargetFrameRate(int frameLimit, bool mobile, double displayHz)
        {
            if (frameLimit != 0) return frameLimit;
            if (!mobile) return -1;
            return displayHz >= 30 && displayHz <= 1000 ? (int)Math.Round(displayHz) : 60;
        }

        private static float FiniteClamp(float value, float min, float max, float fallback)
            => float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, min, max);

        public void SetPreset(int value)
        {
            preset = Mathf.Clamp(value, 0, 2);
            renderScale = preset == 0 ? .8f : 1f;
            shadows = preset;
            textureLimit = preset == 0 ? 1 : 0;
            antiAliasing = preset;   // off, 2x, 4x MSAA
        }
    }
}
