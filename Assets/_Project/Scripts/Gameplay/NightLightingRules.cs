using ProjectHollywood.Config;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Night lighting tuning for the night levels (NightLightingDirector). Outdoors the moon carries the light and casts
    /// solid shadows; indoors, the moonlit sky-blue ambient and the street mist give way to a dimmer, neutral-warm bounce
    /// and almost no haze, so the rooms' own lamps set the colour. Outdoor lamps get a glow in the mist, street lamps a
    /// soft shaft of light and a reflection in the wet road.
    /// </summary>
    public static class NightLightingRules
    {
        /// <summary>The scene root that marks a night level the director dresses.</summary>
        public const string SceneMarker = "09 Night atmosphere and practical lights";
        /// <summary>
        /// The scene root that marks a daytime level (Freakwood Hills): the director leaves the sun and the sky ambient as
        /// authored and builds no lamp glow; it only blends the ambient toward a daylit room's palette indoors.
        /// </summary>
        public const string DayMarker = "09 Daylight atmosphere and practical lights";

        /// <summary>Indoors on a sunny day: the bounce off sunlit floors and walls, a little warmer and dimmer than the open sky,
        /// with almost no haze (authored values, before Brightness). Near-neutral: a warmer bounce turned cream plaster brown.</summary>
        public static readonly IndoorAmbient DayIndoor = new IndoorAmbient
        {
            sky = new Color(.32f, .31f, .29f),
            equator = new Color(.29f, .28f, .26f),
            ground = new Color(.27f, .258f, .235f),   // the floor throws most of a room's light back up at its ceiling
            fogColor = new Color(.62f, .6f, .56f),
            fogDensity = .0012f,
        };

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

        // Outdoors the moon carries more of the night and the sky's even ambient less (2026-11-01). With the Brightness
        // setting's lift the sky ambient was about twice the moon's light on open ground, so its shadows took only a fifth
        // off and the street read as one flat blue wash, with the lamps' pools barely showing. Now the open street is about
        // as bright as before, while what the moon can't reach (under trees, eaves and porches, behind houses and cars) is
        // darker, facades facing the moon stand out, and the lamps' pools read. Picked from same-frame variants of a dozen
        // views (Recordings/GraphicsUpgrade_2026-11-01, variant "B"); it changes only colours and intensities, so it costs
        // nothing to draw.
        /// <summary>Multiplies the scene's moon (directional light).</summary>
        public const float MoonGain = 3.25f;
        /// <summary>The moon's shadows are solid: at the authored .85 a stronger moon would shine through walls into rooms.</summary>
        public const float MoonShadowStrength = 1f;
        /// <summary>Outdoors, the scene's sky, horizon and ground ambient colours are scaled by these (indoors keeps its own).</summary>
        public static readonly Vector3 OutdoorAmbient = new Vector3(.5f, .85f, 1f);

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
            new GlowStyle { name = "Light source", radius = 1.15f, nudge = .35f, strength = 1f, shaft = true, lightGain = 2.5f },
            new GlowStyle { name = "porch practical", radius = .6f, nudge = .35f, strength = .8f, lightGain = 1.3f },
            new GlowStyle { name = "Rear entrance practical", radius = .5f, nudge = .35f, strength = .7f, lightGain = 1.3f },
            new GlowStyle { name = "Estate wall lantern", radius = .55f, nudge = .3f, strength = .85f, lightGain = 1.3f },
            new GlowStyle { name = "Entry pier lantern", radius = .6f, nudge = .3f, strength = .85f, lightGain = 1.3f },
            new GlowStyle { name = "Wall lantern glow", radius = .5f, nudge = .3f, strength = .8f, lightGain = 1.3f },
            new GlowStyle { name = "Path bollard light", radius = .32f, nudge = .15f, strength = .6f, lightGain = 1.3f },
            new GlowStyle { name = "Rear service door lamp", radius = .5f, nudge = .3f, strength = .8f, lightGain = 1.3f },
            new GlowStyle { name = "Loading dock lamp", radius = .6f, nudge = .3f, strength = .7f, lightGain = 1.3f },
            new GlowStyle { name = "Shutter flood", radius = .6f, nudge = .3f, strength = .6f, lightGain = 1.3f },
            new GlowStyle { name = "Entrance canopy downlight", radius = .45f, nudge = .25f, strength = .5f, lightGain = 1.3f },
            new GlowStyle { name = "Entry canopy downlight", radius = .45f, nudge = .25f, strength = .5f, lightGain = 1.3f },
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

        // Wet road reflections. Street lamps (the styles with a shaft) are mirrored in the street asphalt the damp-streets
        // pass made glossy: one shared mesh, laid out on the road by its shader each frame (Shaders/LampReflection).
        /// <summary>Road made of a material whose name contains one of these mirrors the street lamps: the damp street asphalt
        /// (Detroit, the After-Party) and the White Party's slushy carriageways.</summary>
        public static readonly string[] WetRoadMaterials = { "WeatheredAsphalt_Asphalt_Street", "WP_Asphalt" };

        /// <summary>Is a material one of the wet road surfaces?</summary>
        public static bool IsWetRoad(string materialName)
        {
            if (string.IsNullOrEmpty(materialName)) return false;
            foreach (var name in WetRoadMaterials)
                if (materialName.IndexOf(name, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>
        /// The light a lamp's reflection is drawn with: its own, but never less than this. The reflection mirrors the glowing
        /// lamp head, which looks as bright on every map, while the White Party's street lamps light the street with weak point
        /// lights (about 6 against Detroit's 30); without the floor their reflections barely showed.
        /// </summary>
        public const float ReflectionFloor = 20f;

        public static float ReflectedIntensity(float lightIntensity) => Mathf.Max(lightIntensity, ReflectionFloor);

        /// <summary>A street drawn as several pieces (a mesh per lane) is mirrored as one: pieces join while their joint
        /// footprint covers at most this much more than the pieces do (so a crossing street, which would add lawn corners,
        /// stays apart).</summary>
        public const float StreetJoinSlack = 1.15f;

        /// <summary>
        /// Rooms the ceiling rays can't find, because their ceilings are drawn without collision (the HexLeaf dispensary's,
        /// so bots can path under its baffles). A view inside one is indoors.
        /// </summary>
        public static Bounds[] IndoorZones(string scene) =>
            scene == AfterPartyLayout.Scene ? new[] { DispensaryShell } : System.Array.Empty<Bounds>();

        /// <summary>The HexLeaf dispensary's shell in world space (model x -26.35..0.35, z -24.35..0.35, walls 5.7 m tall).</summary>
        public static Bounds DispensaryShell
        {
            get
            {
                var shell = new Bounds(AfterPartyLayout.Dispensary(-26.35f, 0f, -24.35f), Vector3.zero);
                shell.Encapsulate(AfterPartyLayout.Dispensary(.35f, 5.7f, .35f));
                return shell;
            }
        }
        /// <summary>How far round a lamp's foot (metres) the road it stands beside is looked for.</summary>
        public const float RoadSearch = 5f;
        /// <summary>A surface counts as that road when it lies within this height (metres) of the road mesh's top.</summary>
        public const float RoadTolerance = .12f;

        /// <summary>A lamp's glow level now: its intensity against what it had when dressed (0 when switched off).</summary>
        public static float Level(bool on, float intensity, float baseIntensity) =>
            !on || baseIntensity <= 0f ? 0f : Mathf.Clamp(intensity / baseIntensity, 0f, 1.5f);
    }
}
