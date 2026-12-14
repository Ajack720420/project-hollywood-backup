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
        // 0 off, 1 2x MSAA, 2 4x MSAA, 3 TAA (desktop only; a phone runs it as 2x MSAA). See AntiAliasingNames.
        public int antiAliasing = TemporalAntiAliasing;
        public int textureLimit;
        public bool vSync;
        public int frameLimit = 60;
        public float fieldOfView = 60f;
        // Multiplies the level's night ambient light (1 = the art pass as authored; the default lifts it so the street reads).
        public float brightness = 2.5f;
        // The Color grade look laid over every map's own grade (ColorGradeLooks; 0 = Original, the maps as authored).
        // Original is the default again (9 Dec 2026, the user's call: Tabloid Gloss turned every face orange); the looks stay menu choices.
        public const int DefaultColorGrade = 0;
        public int colorGrade = DefaultColorGrade;
        public static readonly string[] ColorGradeNames = { "Original", "Tabloid Gloss", "Velvet Rope", "Evidence Print" };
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
        // Zero identifies a save from before TAA (and the Brightness scale where 100% is the default look): see Migrate.
        public int settingsRevision;

        /// <summary>The anti-aliasing setting for TAA; MSAA leaves texture and lighting detail crawling as the view moves.</summary>
        public const int TemporalAntiAliasing = 3;
        public static readonly string[] AntiAliasingNames = { "Off", "2× MSAA", "4× MSAA", "TAA" };

        /// <summary>
        /// The 2 Nov 2026 settings revision, once per save. Desktop saves on 2x or 4x MSAA move to TAA: with the stronger
        /// moonlight the night's texture detail shimmered as the camera moved (on Detroit's street, same-frame half-pixel
        /// turns changed 2.4 grey levels per pixel on average with 2x MSAA, 0.55 with TAA). Brightness keeps its look: the
        /// value is the same gain, only shown as a share of the default.
        /// </summary>
        /// <summary>
        /// Revision 2 (18 Nov 2026) made Tabloid Gloss the default Color grade; revision 3 (9 Dec 2026) takes it off again: a save
        /// on Tabloid Gloss moves to Original once; picking Tabloid Gloss again afterwards sticks.
        /// </summary>
        public const int CurrentRevision = 3;
        public bool Migrate(bool phone)
        {
            if (settingsRevision >= CurrentRevision) return false;
            if (settingsRevision < 1 && !phone && (antiAliasing == 1 || antiAliasing == 2)) antiAliasing = TemporalAntiAliasing;
            if (settingsRevision < 3 && colorGrade == 1) colorGrade = DefaultColorGrade;
            settingsRevision = CurrentRevision;
            return true;
        }

        /// <summary>The MSAA sample count the pipeline uses (TAA needs MSAA off; a phone runs TAA's slot as 2x MSAA).</summary>
        public int MsaaSamples(bool phone) => antiAliasing switch
        {
            0 => 1, 1 => 2, 2 => 4,
            _ => phone ? 2 : 1,
        };

        /// <summary>True while the game camera should resolve with TAA.</summary>
        public bool UsesTaa(bool phone) => !phone && antiAliasing == TemporalAntiAliasing;

        // Brightness: the stored value multiplies the level's night ambient (1 = the dark art pass as authored). The menu
        // shows it as a share of the default lift, so 100% is the game's own look and the darkest step still reads.
        public const float DefaultBrightness = 2.5f, MinBrightness = 1.5f, MaxBrightness = 4f, BrightnessStep = .25f;
        public static int BrightnessPercent(float gain) => Mathf.RoundToInt(gain / DefaultBrightness * 100f);
        public static float StepBrightness(float gain, int direction) =>
            Mathf.Clamp(Mathf.Round(gain / BrightnessStep) * BrightnessStep + direction * BrightnessStep, MinBrightness, MaxBrightness);

        /// <summary>The Unity quality level (LOD distance, skinning, reflection probes, anisotropy) that goes with this setup.</summary>
        public int QualityLevel => (preset == 3 ? shadows : preset) switch { 0 => 1, 2 => 3, _ => 2 };   // Low, High, else Medium

        public void Sanitize()
        {
            preset = Mathf.Clamp(preset, 0, 3);
            renderScale = FiniteClamp(renderScale, .7f, 1f, 1f);
            shadows = Mathf.Clamp(shadows, 0, 2);
            antiAliasing = Mathf.Clamp(antiAliasing, 0, TemporalAntiAliasing);
            textureLimit = Mathf.Clamp(textureLimit, 0, 2);
            if (frameLimit != 30 && frameLimit != 60 && frameLimit != 90 && frameLimit != 120 && frameLimit != 144 && frameLimit != 0) frameLimit = 60;
            fieldOfView = FiniteClamp(fieldOfView, 50, 90, 60);
            brightness = FiniteClamp(brightness, MinBrightness, MaxBrightness, DefaultBrightness);
            colorGrade = Mathf.Clamp(colorGrade, 0, ColorGradeNames.Length - 1);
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
        /// The anisotropic filtering every texture is forced to, or 0 to leave it per texture. Most textures here never asked
        /// for any, so the ground and walls blurred out at the low glancing angles of the over-the-shoulder camera. Desktop
        /// only: phones keep the cost, and it barely shows on a small screen.
        /// </summary>
        public int ForcedAnisotropy(bool phone) => phone ? 0 : (preset == 3 ? shadows : preset) switch { 0 => 0, 1 => 4, _ => 8 };

        /// <summary>Desktop TAA softens the picture on its own: a touch of its contrast-adaptive sharpening, and a lower texture
        /// mip so the blur doesn't eat texture detail.</summary>
        public const float TaaSharpening = .5f, TaaMipBias = -.4f;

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

        /// <summary>
        /// Maps whose High tier draws two moon cascades instead of four on PC. Detroit's heaviest views drew 12-14k calls at
        /// High; two cascades took another 2-12% of them off, and only the moon shadows' sharpness near the camera changed
        /// (0-3.3% of pixels in same-frame pictures, 17 Nov 2026). The user picked it on 18 Nov 2026; other maps keep four.
        /// </summary>
        public static readonly string[] TwoCascadeMaps = { "DetroitNeighborhood" };

        /// <summary>ShadowCascades on a map: the TwoCascadeMaps draw two where the tier would draw more, on PC.</summary>
        public static int ShadowCascades(int shadows, bool phone, string map)
        {
            int cascades = ShadowCascades(shadows, phone);
            return !phone && cascades > 2 && map != null && Array.IndexOf(TwoCascadeMaps, map) >= 0 ? 2 : cascades;
        }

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
            // Off on Low; TAA on desktop Medium and High; phones 2x / 4x MSAA (TAA's history and motion pass cost a phone too much).
            antiAliasing = preset == 0 ? 0 : phone ? preset : TemporalAntiAliasing;
        }
    }
}
