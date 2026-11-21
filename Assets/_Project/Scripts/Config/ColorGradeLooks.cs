using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectHollywood.Config
{
    /// <summary>
    /// The Visual settings' Color grade (18 Nov 2026): Original, then three looks that each take the game somewhere else.
    /// A look is a layer over each map's own grade (exposure, white balance, contrast, saturation, split toning stay the
    /// map's), built only from what no map grade sets: shadows / midtones / highlights balance and colour curves. So
    /// Freakwood stays a sunny day and Detroit a night street, and the look adds the identity. Curves and balance are baked
    /// into URP's colour grading lookup, so a look costs nothing per frame. No look pushes the night toward blue.
    /// </summary>
    public static class ColorGradeLooks
    {
        public static string[] Names => PlayerSettingsData.ColorGradeNames;

        public struct Look
        {
            /// <summary>ShadowsMidtonesHighlights tints (rgb multipliers) and offsets (w); (1,1,1,0) is neutral.</summary>
            public Vector4 shadows, midtones, highlights;
            /// <summary>Master curve points (input, output) between (0,0) and (1,1), the tone shape.</summary>
            public Vector2[] master;
            /// <summary>Hue versus saturation points (hue 0..1 around the wheel, 0.5 = unchanged), looped.</summary>
            public Vector2[] hueVsSat;
            /// <summary>Saturation versus saturation (input saturation, 0.5 = unchanged): a vibrance shape.</summary>
            public Vector2[] satVsSat;
            /// <summary>Luminance versus saturation (input luminance, 0.5 = unchanged): how colourful the shadows stay.</summary>
            public Vector2[] lumVsSat;
        }

        static Vector2 P(float x, float y) => new Vector2(x, y);
        static readonly Vector4 Neutral = new Vector4(1f, 1f, 1f, 0f);

        /// <summary>The look for a Color grade setting; Original (0) is null: no layer at all.</summary>
        public static Look? For(int index) => index switch
        {
            // Tabloid Gloss: a glossy magazine spread. Punchy contrast with deep blacks, warm skin and golden highlights,
            // muted colours lifted (vibrance) while already rich ones are left alone; reds and golds pushed, cyan and blue
            // held back so the night reads warm, not blue.
            // URP applies the curves to LINEAR light (mid grey is .18, and 0.045 out at black came out as a grey haze over
            // the night maps in the first shots), so the shapes work around .18 and black stays black.
            1 => new Look
            {
                shadows = new Vector4(1.02f, .98f, .99f, -.006f),
                midtones = new Vector4(1.03f, 1.0f, .97f, 0f),
                highlights = new Vector4(1.06f, 1.01f, .92f, .01f),
                master = new[] { P(0f, 0f), P(.03f, .024f), P(.18f, .185f), P(.6f, .66f), P(1f, 1f) },
                hueVsSat = new[] { P(0f, .66f), P(.09f, .66f), P(.16f, .58f), P(.33f, .5f), P(.52f, .42f), P(.64f, .4f), P(.82f, .5f), P(.93f, .62f) },
                satVsSat = new[] { P(0f, .5f), P(.2f, .66f), P(.6f, .6f), P(1f, .52f) },
                lumVsSat = null,
            },
            // Velvet Rope: the VIP room. Soft, rich and warm: champagne highlights, wine-and-plum shadows (never blue),
            // a gentle S with a rolled-off top so lamps glow instead of clipping; greens and blues quietened so skin,
            // gold and the reds of the party carry the frame.
            2 => new Look
            {
                shadows = new Vector4(1.09f, .93f, 1.04f, -.004f),
                midtones = new Vector4(1.03f, .99f, .96f, 0f),
                highlights = new Vector4(1.08f, 1.0f, .84f, .01f),
                master = new[] { P(0f, 0f), P(.03f, .027f), P(.18f, .19f), P(.7f, .7f), P(1f, .94f) },
                hueVsSat = new[] { P(0f, .6f), P(.08f, .58f), P(.2f, .47f), P(.33f, .36f), P(.5f, .34f), P(.64f, .38f), P(.8f, .54f), P(.92f, .6f) },
                satVsSat = new[] { P(0f, .5f), P(.4f, .54f), P(1f, .5f) },
                lumVsSat = new[] { P(0f, .46f), P(.35f, .5f), P(1f, .5f) },
            },
            // Evidence Print: a true-crime case file shot on 35mm. Colour pulled back by about a third (reds keep theirs),
            // milky lifted blacks and a compressed top like a printed photo, shadows washed of colour with a faint sodium
            // green-yellow, warm paper highlights.
            3 => new Look
            {
                shadows = new Vector4(.98f, 1.03f, .94f, .002f),
                midtones = new Vector4(1.0f, 1.0f, .97f, 0f),
                highlights = new Vector4(1.04f, 1.0f, .9f, -.01f),
                master = new[] { P(0f, .0025f), P(.03f, .033f), P(.18f, .175f), P(.6f, .55f), P(1f, .88f) },
                hueVsSat = new[] { P(0f, .6f), P(.06f, .56f), P(.16f, .5f), P(.5f, .46f), P(.84f, .5f), P(.94f, .57f) },
                satVsSat = new[] { P(0f, .5f), P(.4f, .37f), P(1f, .33f) },
                lumVsSat = new[] { P(0f, .3f), P(.3f, .42f), P(.7f, .5f), P(1f, .5f) },
            },
            _ => null,
        };

        /// <summary>Clamps a saved Color grade setting to the looks there are.</summary>
        public static int Clamp(int index) => Mathf.Clamp(index, 0, Names.Length - 1);

        /// <summary>Adds a look's components to a profile (nothing for Original). Every value is overridden in full, so the
        /// look is the same over every map.</summary>
        public static void AddTo(VolumeProfile profile, int index)
        {
            if (profile == null || !(For(index) is Look look)) return;
            var balance = profile.Add<ShadowsMidtonesHighlights>(true);
            balance.shadows.Override(look.shadows); balance.midtones.Override(look.midtones); balance.highlights.Override(look.highlights);
            var curves = profile.Add<ColorCurves>(true);
            curves.master.Override(Curve(look.master, 0f, false));
            if (look.hueVsSat != null) curves.hueVsSat.Override(Curve(look.hueVsSat, .5f, true));
            if (look.satVsSat != null) curves.satVsSat.Override(Curve(look.satVsSat, .5f, false));
            if (look.lumVsSat != null) curves.lumVsSat.Override(Curve(look.lumVsSat, .5f, false));
        }

        // A smooth curve through the points (TextureCurve keeps the tangents it is given, and flat ones make steps).
        static TextureCurve Curve(Vector2[] points, float zero, bool loop)
        {
            var curve = new AnimationCurve();
            foreach (var p in points) curve.AddKey(new Keyframe(p.x, p.y));
            for (int i = 0; i < curve.length; i++) curve.SmoothTangents(i, 0f);
            return new TextureCurve(curve, zero, loop, new Vector2(0f, 1f));
        }
    }

    /// <summary>
    /// Keeps the chosen Color grade on screen: one global volume that outlives scene loads, on the Default layer the game
    /// cameras' volume masks see, above the maps' grades (their components don't overlap anyway) and below the gameplay
    /// screen effects (priority 100) and photo mode.
    /// </summary>
    public static class ColorGrade
    {
        public const float Priority = 60f;
        static Volume _volume;
        static VolumeProfile _profile;
        static int _shown = -1;

        public static int Current => _shown < 0 ? 0 : _shown;

        public static void Apply(int index)
        {
            if (!Application.isPlaying || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            index = ColorGradeLooks.Clamp(index);
            if (_volume == null)
            {
                var go = new GameObject("Color grade (player setting)");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _volume = go.AddComponent<Volume>();
                _volume.isGlobal = true; _volume.priority = Priority;
                _shown = -1;
            }
            if (index == _shown) return;
            if (_profile != null)
            {
                _volume.sharedProfile = null;
                foreach (var component in _profile.components) if (component != null) UnityEngine.Object.Destroy(component);
                UnityEngine.Object.Destroy(_profile);
            }
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "Color grade " + ColorGradeLooks.Names[index];
            ColorGradeLooks.AddTo(_profile, index);
            _volume.sharedProfile = _profile;
            _volume.enabled = index != 0;
            _shown = index;
        }
    }
}
