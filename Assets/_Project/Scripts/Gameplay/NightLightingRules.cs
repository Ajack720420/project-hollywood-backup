using ProjectHollywood.Config;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Night lighting tuning for the Detroit level (NightLightingDirector). Indoors, the moonlit sky-blue ambient and the
    /// street mist give way to a dimmer, neutral-warm bounce and almost no haze, so the rooms' own lamps set the colour.
    /// Outdoor lamps get a glow in the mist, and street lamps a soft shaft of light.
    /// </summary>
    public static class NightLightingRules
    {
        /// <summary>The scene root that marks a night level the director dresses.</summary>
        public const string SceneMarker = "09 Night atmosphere and practical lights";

        // Authored values (the Brightness setting multiplies the ambient, as it does outdoors).
        public static readonly IndoorAmbient Indoor = new IndoorAmbient
        {
            sky = new Color(.19f, .17f, .148f),
            equator = new Color(.15f, .132f, .114f),
            ground = new Color(.09f, .079f, .068f),
            fogColor = new Color(.085f, .078f, .07f),
            fogDensity = .006f,
        };

        /// <summary>Seconds for the ambient to settle after stepping through a door.</summary>
        public const float BlendSeconds = .7f;
        public const float ProbeInterval = .1f;

        // Indoors = a ceiling over the view and around it (not just an eave or a porch roof), and walls on most sides.
        // Five rays go up (one over the view, four 1.2 m out) and eight go out level.
        public const float CeilingReach = 9f, CeilingSpread = 1.2f, WallReach = 30f;
        public const int CeilingsForIndoors = 4, WallRays = 8, WallsForIndoors = 5;

        /// <summary>Indoors when enough of the five upward rays found a ceiling and enough of the level rays a wall.</summary>
        public static bool IsIndoors(int ceilingsHit, int wallsHit) => ceilingsHit >= CeilingsForIndoors && wallsHit >= WallsForIndoors;

        /// <summary>Moonlight is a little stronger, so its soft shadows give the street some shape.</summary>
        public const float MoonGain = 1.3f;

        // Glow and shafts.
        /// <summary>How much of the scene's fog the glow sees: it carries further than the geometry in the mist.</summary>
        public const float GlowFogShare = .55f;
        public const float LevelInterval = .15f;

        public struct GlowStyle
        {
            public string name;
            public float radius, nudge, strength;
            public bool shaft;
            /// <summary>Multiplies the lamp's own light (0 = as authored).</summary>
            public float lightGain;
        }

        /// <summary>The lamp's intensity once dressed: its gain applied, if it has one.</summary>
        public static float DressedIntensity(GlowStyle style, float authored) => style.lightGain > 0f ? authored * style.lightGain : authored;

        /// <summary>Outdoor fixtures that get a halo (light name contains <c>name</c>); street lamps also get a shaft, and a
        /// stronger light, so each throws a warm pool on the pavement that reads against the moonlight.</summary>
        public static readonly GlowStyle[] Glows =
        {
            new GlowStyle { name = "Light source", radius = 1.15f, nudge = .35f, strength = 1f, shaft = true, lightGain = 1.8f },
            new GlowStyle { name = "porch practical", radius = .6f, nudge = .35f, strength = .8f },
            new GlowStyle { name = "Rear entrance practical", radius = .5f, nudge = .35f, strength = .7f },
            new GlowStyle { name = "Estate wall lantern", radius = .55f, nudge = .3f, strength = .85f },
            new GlowStyle { name = "Entry pier lantern", radius = .6f, nudge = .3f, strength = .85f },
            new GlowStyle { name = "Wall lantern glow", radius = .5f, nudge = .3f, strength = .8f },
            new GlowStyle { name = "Path bollard light", radius = .32f, nudge = .15f, strength = .6f },
            new GlowStyle { name = "Rear service door lamp", radius = .5f, nudge = .3f, strength = .8f },
            new GlowStyle { name = "Loading dock lamp", radius = .6f, nudge = .3f, strength = .7f },
            new GlowStyle { name = "Shutter flood", radius = .6f, nudge = .3f, strength = .6f },
            new GlowStyle { name = "Entrance canopy downlight", radius = .45f, nudge = .25f, strength = .5f },
            new GlowStyle { name = "Entry canopy downlight", radius = .45f, nudge = .25f, strength = .5f },
        };

        /// <summary>The glow style for a light, by name, or null.</summary>
        public static GlowStyle? GlowFor(string lightName)
        {
            if (string.IsNullOrEmpty(lightName)) return null;
            foreach (var style in Glows)
                if (lightName.IndexOf(style.name, System.StringComparison.OrdinalIgnoreCase) >= 0) return style;
            return null;
        }

        /// <summary>Draw distance under the mist: exp2 fog is opaque (99.96%) at OpaqueFog / density metres, so nothing past it
        /// shows; the camera stops drawing there (never nearer than MinFar, never past the scene's own far plane).</summary>
        public const float OpaqueFog = 2.8f, MinFar = 120f;

        public static float FarClip(float fogDensity, float authoredFar) =>
            fogDensity <= 1e-5f ? authoredFar : Mathf.Clamp(OpaqueFog / fogDensity, Mathf.Min(MinFar, authoredFar), authoredFar);

        /// <summary>A lamp's glow level now: its intensity against what it had when dressed (0 when switched off).</summary>
        public static float Level(bool on, float intensity, float baseIntensity) =>
            !on || baseIntensity <= 0f ? 0f : Mathf.Clamp(intensity / baseIntensity, 0f, 1.5f);
    }
}
