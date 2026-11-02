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
        // Mouse look has its own pair: a multiplier on the raw delta, and an invert that leaves the stick's alone.
        public float mouseSensitivity = 1f;
        public bool invertMouseY;
        // Zero identifies an older save: migrate the formerly shared swipe/stick settings once.
        public float touchSensitivity;
        public bool invertTouchY;
        public float TouchSensitivity => touchSensitivity > 0f ? touchSensitivity : lookSensitivity;
        public bool InvertTouchY => touchSensitivity > 0f ? invertTouchY : invertLookY;
        // Phones only: the world's resolution follows how the phone keeps up (AutoResolution). Older saves start with it on.
        public bool autoResolution = true;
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
            if (touchSensitivity <= 0f) { touchSensitivity = lookSensitivity; invertTouchY = invertLookY; }
            touchSensitivity = FiniteClamp(touchSensitivity, 60, 300, 180);
            stickDeadzone = FiniteClamp(stickDeadzone, .05f, .35f, .15f);
            mouseSensitivity = mouseSensitivity <= 0f ? 1f : FiniteClamp(mouseSensitivity, .3f, 3f, 1f);   // 0: a save from before it existed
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

        /// <summary>Mobile presentation is paced in whole display intervals: e.g. 60 requested on 90 Hz delivers 45.</summary>
        public static double EffectiveMobileFrameRate(int frameLimit, double displayHz)
        {
            // Normalize fractional nominal rates (59.94 / 89.8 / 119.88) before choosing the interval count.
            double hz = displayHz >= 30 && displayHz <= 1000 ? Math.Round(displayHz) : 60;
            double limit = frameLimit > 0 ? frameLimit : hz;
            return hz / Math.Max(1, Math.Ceiling(hz / limit));
        }

        // Phones render the world at most this many pixels tall (the desktop default's 900p) before Render scale; the HUD
        // and menus stay at the screen's own sharpness. At native size a 1080-tall phone shades 44% more pixels than
        // that, and a 1440-tall one two and a half times as many.
        public const int PhoneRenderHeight = 900;

        /// <summary>The render scale factor that brings a phone's screen down to PhoneRenderHeight (1 on shorter screens).</summary>
        public static float PhoneResolutionScale(int screenHeight) => HeightScale(PhoneRenderHeight, screenHeight);

        /// <summary>
        /// Desktop upscales with FSR only when the world really renders smaller than the screen. URP runs FSR's sharpening
        /// pass even at 100% (0.6 ms of a ROG Ally's frame, and a sharper look than the art was made with), and treats scales
        /// within 5% of 1 as 1.
        /// </summary>
        public static bool UpscalesWithFsr(bool phone, float renderScale) => !phone && renderScale < .95f;

        /// <summary>The render scale factor that brings a screen down to renderHeight pixels tall (1 when it already fits).</summary>
        public static float HeightScale(int renderHeight, int screenHeight)
            => screenHeight > renderHeight && renderHeight > 0 ? (float)renderHeight / screenHeight : 1f;

        /// <summary>
        /// Ambient occlusion: on desktop from Medium shadows up; on phones at High only, because it draws the whole scene a
        /// second time (for normals) before each frame.
        /// </summary>
        public bool AmbientOcclusion(bool phone) => phone ? shadows >= 2 : shadows > 0;

        /// <summary>
        /// Below High, desktop ambient occlusion reads the depth copied after the opaque pass and shades over the lit scene,
        /// instead of first drawing every opaque object again for normals (High, and phones, which only have it at High).
        /// </summary>
        public bool FastAmbientOcclusion(bool phone) => !phone && shadows < 2;

        /// <summary>
        /// The fast form's share of the authored ambient occlusion strength. It shades lamp light at full strength (the full
        /// form only at a quarter), so at the authored strength lit corners went black; 0.4 matched the full form's
        /// brightness within a few percent on indoor and street views drawn both ways in the same frame.
        /// </summary>
        public const float FastAmbientOcclusionStrength = .4f;

        /// <summary>Phones below High start bloom at quarter resolution instead of half (phones never use its high-quality filter).</summary>
        public bool PhoneQuarterBloom => shadows < 2;

        /// <summary>
        /// How far moonlight shadows reach (metres) for a Shadows tier. Phones at Medium stop at 24 m instead of 32: on the
        /// White Party's streets the shadow casters were 41-52% of a phone's draw calls, and how many lie in reach falls with
        /// the square of the distance. The shorter reach also spreads the shadow map over less ground, so shadows get sharper.
        /// </summary>
        public static float ShadowDistance(int shadows, bool phone) => shadows <= 0 ? 18f : shadows == 1 ? (phone ? 24f : 32f) : 50f;

        /// <summary>
        /// Moonlight shadow cascades: one on Low, two on Medium, four on High. Phones at Medium draw one cascade at twice the
        /// map size instead: URP splits two cascades into 512-pixel tiles, so one 2048 map is as sharp up close and sharper
        /// further out, and every caster near the camera is drawn into the shadow map once instead of twice. Indoors, where
        /// the moon pass was half or more of a room's draw calls, that removed 7-21% of them (PhoneDrawSurvey, 2 Nov 2026).
        /// </summary>
        public static int ShadowCascades(int shadows, bool phone) => shadows <= 0 ? 1 : shadows == 1 ? (phone ? 1 : 2) : 4;

        /// <summary>The moonlight shadow map's size for a Shadows tier (see ShadowCascades).</summary>
        public static int ShadowResolution(int shadows, bool phone) => shadows <= 0 ? 512 : shadows == 1 ? (phone ? 2048 : 1024) : 2048;

        private static float FiniteClamp(float value, float min, float max, float fallback)
            => float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, min, max);

        /// <summary>
        /// Applies a preset. Phones (phone: true) also take half-size textures at Medium: memory is what a phone runs out
        /// of first, and at a phone's render size the difference is hard to see.
        /// </summary>
        public void SetPreset(int value, bool phone = false)
        {
            preset = Mathf.Clamp(value, 0, 2);
            renderScale = preset == 0 ? .8f : 1f;
            shadows = preset;
            textureLimit = preset == 0 || phone && preset == 1 ? 1 : 0;
            antiAliasing = preset;   // off, 2x, 4x MSAA
        }
    }
}
