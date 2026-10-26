using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    // Type and line art for the match HUD ("VIP all-access pass meets tabloid exposé"). The shapes themselves are UI meshes
    // (HudShape, HudSegments, HudStrokes, HudDisc), so the HUD has slanted edges, gradients and hairlines without textures.

    /// <summary>The HUD's two typefaces: a heavy condensed display face for titles and numbers, a condensed face for labels.
    /// Both come from the operating system (Windows ships Impact and Bahnschrift / Arial Narrow); elsewhere the default font.</summary>
    public static class HudFonts
    {
        private static Font _display, _label;
        private static bool _looked;

        public static Font Display { get { Look(); return _display; } }
        public static Font Label { get { Look(); return _label; } }

        private static void Look()
        {
            if (_looked) return;
            _looked = true;
            var installed = new HashSet<string>(Font.GetOSInstalledFontNames());
            _display = Pick(installed, 64, "Impact", "Haettenschweiler", "Arial Black");
            _label = Pick(installed, 32, "Bahnschrift SemiBold SemiConden", "Bahnschrift SemiCondensed", "Bahnschrift Condensed", "Arial Narrow", "Bahnschrift");
        }

        private static Font Pick(HashSet<string> installed, int size, params string[] names)
        {
            foreach (var name in names)
                if (installed.Contains(name)) return Font.CreateDynamicFontFromOSFont(name, size);
            return null;
        }

        /// <summary>Gives a label the display or label face (keeps the current font if the OS has neither).</summary>
        public static Text Use(Text text, bool display, int size, Color colour, FontStyle style = FontStyle.Normal, float tracking = 0f)
        {
            if (text == null) return null;
            var font = display ? Display : Label;
            if (font != null) text.font = font;
            text.fontSize = size; text.color = colour;
            text.fontStyle = display ? FontStyle.Normal : style;
            var track = text.GetComponent<HudTracking>();
            if (tracking > 0f) { if (track == null) track = text.gameObject.AddComponent<HudTracking>(); track.spacing = tracking; }
            else if (track != null) track.enabled = false;
            return text;
        }
    }
    /// <summary>Line icons for the ability tickets (0..1 space, y up), traced from the HUD design.</summary>
    public static class HudIcons
    {
        private static Vector2 P(float x, float y) => new Vector2(x / 30f, 1f - y / 30f);
        private static Vector2[] L(params float[] xy) { var pts = new Vector2[xy.Length / 2]; for (int i = 0; i < pts.Length; i++) pts[i] = P(xy[i * 2], xy[i * 2 + 1]); return pts; }
        private static Vector2[] Arc(float cx, float cy, float r, float from, float to, int steps = 10)
        {
            var pts = new Vector2[steps + 1];
            for (int i = 0; i <= steps; i++) { float a = Mathf.Lerp(from, to, i / (float)steps) * Mathf.Deg2Rad; pts[i] = P(cx + Mathf.Cos(a) * r, cy - Mathf.Sin(a) * r); }
            return pts;
        }

        public static readonly Vector2[][] Bat = { L(6, 25, 9, 22), L(9, 22, 24, 5, 27, 8, 12, 25, 9, 22) };
        public static readonly Vector2[][] Snowflake = { L(15, 3, 15, 27), L(4.6f, 9, 25.4f, 21), L(4.6f, 21, 25.4f, 9), L(11, 5, 15, 9, 19, 5), L(11, 25, 15, 21, 19, 25) };
        public static readonly Vector2[][] Hourglass = { L(8, 4, 22, 4), L(8, 26, 22, 26), L(9, 4, 15, 14, 21, 26), L(21, 4, 15, 14, 9, 26) };
        public static readonly Vector2[][] Medkit = { L(4, 10, 26, 10, 26, 25, 4, 25, 4, 10), L(11, 10, 11, 6, 19, 6, 19, 10), L(15, 13, 15, 22), L(10.5f, 17.5f, 19.5f, 17.5f) };
        public static readonly Vector2[][] Camera = { L(3, 10, 9, 10, 11, 6, 19, 6, 21, 10, 27, 10, 27, 25, 3, 25, 3, 10), Arc(15, 16.5f, 4.5f, 0, 360, 16) };
        public static readonly Vector2[][] Flashlight = { L(4, 12, 16, 12, 16, 18, 4, 18, 4, 12), L(16, 12, 24, 7, 24, 23, 16, 18), L(26, 11, 29, 9), L(26, 15, 29, 15), L(26, 19, 29, 21) };
        public static readonly Vector2[][] Axe = { L(6, 27, 18, 9), L(14, 5, 20, 4, 25, 8, 25, 13, 18, 9, 14, 5) };
        public static readonly Vector2[][] OilGun = { L(4, 12, 18, 12, 22, 9, 26, 9, 26, 17, 22, 17, 18, 14, 10, 14, 8, 22, 4, 22, 4, 12) };
        public static readonly Vector2[][] Spray = { L(5, 15, 11, 15), L(11, 15, 25, 5), L(11, 15, 26, 15), L(11, 15, 25, 25) };
        public static readonly Vector2[][] Rush = { L(4, 9, 14, 9), L(2, 15, 16, 15), L(4, 21, 14, 21), L(18, 6, 27, 15, 18, 24) };
        public static readonly Vector2[][] Contract = { L(5, 8, 25, 8, 25, 22, 5, 22, 5, 8), L(9, 13, 15, 13), L(9, 17, 19, 17) };
        public static readonly Vector2[][] Shades = { L(3, 13, 27, 13), L(4, 13, 6, 19, 12, 19, 13, 13), L(17, 13, 18, 19, 24, 19, 26, 13), L(4, 26, 26, 4) };
        public static readonly Vector2[][] Horn = { L(5, 12, 10, 12, 18, 6, 18, 24, 10, 18, 5, 18, 5, 12), L(21, 11, 23, 15, 21, 19), L(24, 8, 27, 15, 24, 22) };
        public static readonly Vector2[][] Chevron = { new[] { new Vector2(.2f, .9f), new Vector2(.75f, .5f), new Vector2(.2f, .1f) } };
        public static readonly Vector2[][] Cross = { new[] { new Vector2(.5f, .08f), new Vector2(.5f, .92f) }, new[] { new Vector2(.08f, .5f), new Vector2(.92f, .5f) } };

        /// <summary>The icon for an ability ticket, by the name it was built with (GameplayHudUI.RoleHud).</summary>
        public static Vector2[][] ForAbility(string name)
        {
            switch (name)
            {
                case "BAT": return Bat;
                case "FREEZE": return Snowflake;
                case "TIME": return Hourglass;
                case "MEDKIT": return Medkit;
                case "GADGET": return Camera;
                case "LIGHT": return Flashlight;
                case "ATTACK": return Axe;
                case "OIL GUN": return OilGun;
                case "WIDE SPRAY": return Spray;
                case "OIL RUSH": return Rush;
                case "SWITCH": return Contract;
                case "CLOAK": return Shades;
                case "TAKE THAT!": return Horn;
                default: return Chevron;
            }
        }

        /// <summary>One heartbeat across the rect, phase 0..1 sliding the spike along (x wraps).</summary>
        public static Vector2[][] Heartbeat(float phase)
        {
            float[] shape = { 0, .5f, .14f, .5f, .17f, .5f, .2f, .9f, .24f, .05f, .275f, 1f, .31f, .3f, .335f, .5f, .5f, .5f, .53f, .65f, .56f, .38f, .59f, .5f, 1f, .5f };
            var pts = new List<Vector2>();
            for (int i = 0; i < shape.Length; i += 2) pts.Add(new Vector2(Mathf.Repeat(shape[i] + phase, 1f), shape[i + 1]));
            // Split where the wrap jumps back to the left edge.
            var strokes = new List<Vector2[]>(); var current = new List<Vector2>();
            for (int i = 0; i < pts.Count; i++)
            {
                if (i > 0 && pts[i].x < pts[i - 1].x)
                {
                    current.Add(new Vector2(1f, pts[i - 1].y)); strokes.Add(current.ToArray());
                    current = new List<Vector2> { new Vector2(0f, pts[i].y) };
                }
                current.Add(pts[i]);
            }
            strokes.Add(current.ToArray());
            return strokes.ToArray();
        }
    }
}
