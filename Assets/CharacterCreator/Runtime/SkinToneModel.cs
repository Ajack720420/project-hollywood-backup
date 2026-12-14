using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Skin tone slider -> skin albedo. Stops run from very fair (0) to very deep (1), spaced so most of
    /// the slider covers brown-to-deep tones (the game's focus) and tuned against the Detroit concept
    /// art. Undertone shifts warm (golden/red) or cool (mauve/blue-ish). Values are albedo, so the
    /// lighting adds the sheen and depth; deep tones stay rich, never gray.
    /// </summary>
    public static class SkinToneModel
    {
        static readonly float[] Keys = { 0f, 0.15f, 0.30f, 0.45f, 0.60f, 0.75f, 0.88f, 1f };
        // v5: real surface albedo (sRGB), read off the lookdev sheets under neutral overcast light and handed to the
        // shader exactly once (v4 was tuned around colors that were converted to linear twice, see
        // CharacterAppearance.SetLinear). Deep stops keep a warm umber balance (linear R/G ~2.5, R/B ~4.7).
        static readonly Color32[] Stops =
        {
            new Color32(232, 202, 182, 255), // very fair
            new Color32(216, 178, 152, 255), // light
            new Color32(198, 151, 119, 255), // light tan / olive
            new Color32(178, 128, 95, 255),  // medium brown (light-mid)
            new Color32(156, 104, 75, 255),  // medium-deep brown (lookdev col 1)
            new Color32(124, 78, 55, 255),   // deep brown (lookdev col 2)
            new Color32(104, 65, 47, 255),   // very deep brown
            new Color32(86, 55, 42, 255),    // deepest espresso brown (lookdev col 3, never black)
        };

        public static Color ToneSRGB(float t)
        {
            t = Mathf.Clamp01(t);
            for (int i = 0; i < Keys.Length - 1; i++)
            {
                if (t <= Keys[i + 1])
                {
                    float f = Mathf.InverseLerp(Keys[i], Keys[i + 1], t);
                    return Color.Lerp(Stops[i], Stops[i + 1], f);
                }
            }
            return Stops[Stops.Length - 1];
        }

        /// <summary>Linear albedo for tone t (0..1) and undertone u (-1 cool .. +1 warm).</summary>
        public static Color Albedo(float t, float u)
        {
            Color c = ToneSRGB(t).linear;
            u = Mathf.Clamp(u, -1f, 1f);
            // warm = golden (G up with R), cool = mauve/blue-ish
            Vector3 m = u >= 0
                ? new Vector3(1f + 0.04f * u, 1f + 0.025f * u, 1f - 0.10f * u)
                : new Vector3(1f + 0.02f * u, 1f + 0.01f * u, 1f - 0.08f * u);
            return new Color(c.r * m.x, c.g * m.y, c.b * m.z, 1f);
        }

        /// <summary>Palms and soles: lighter and a touch pinker than the skin, visible on darker tones.</summary>
        public static Color PalmAlbedo(float t, float u)
        {
            // lighter, pinkish-tan (not orange): blend a lighter tone with a neutral pink-tan
            Color c = Albedo(Mathf.Max(0f, t - 0.28f), u * 0.4f);
            Color pinkTan = new Color32(176, 132, 116, 255);
            return Color.Lerp(c, pinkTan.linear, 0.42f);
        }

        public static float PalmStrength(float t) => Mathf.SmoothStep(0f, 0.7f, Mathf.InverseLerp(0.25f, 0.7f, t));

        /// <summary>The lip model a character uses: 3 = current (2026-11-26: lighter, less red upper lip); 2 = 2026-11-25; 1 = before
        /// 2026-11-25 (deep lips orange, the upper lip the paint's brick red). Older ones are kept for photo skins measured against them
        /// (photoSkin.version: their lip colors are multipliers on that model).</summary>
        /// Model 4 (2026-11-30): model 3 for men; women's lips corrected (<see cref="FemaleLip"/>): GoE's female paint left the lower
        /// lip pale pink and the upper lip brick-dark under model 3, which was tuned on the man.
        public const int LipModel = 4;

        /// <summary>Lip multiplier relative to skin (linear), the lower lip (the upper lip: x <see cref="LipUpper"/>). Darker/mauve on
        /// deep tones, pinker on light tones.</summary>
        public static Color LipMultiplier(float t, float lipTint) => LipMultiplier(t, lipTint, LipModel);

        public static Color LipMultiplier(float t, float lipTint, int model, bool female)
        {
            var m = LipMultiplier(t, lipTint, model);
            if (!female || model < 4) return m;
            var f = FemaleLip(t, upper: false);
            return new Color(m.r * f.r, m.g * f.g, m.b * f.b, 1f);
        }

        public static Color LipUpper(float t, int model, bool female)
        {
            var u = LipUpper(t, model);
            if (!female || model < 4) return u;
            var f = FemaleLip(t, upper: true);
            return new Color(u.r * f.r, u.g * f.g, u.b * f.b, 1f);
        }

        /// <summary>Lip model 4, women only (linear multipliers on model 3). Measured with tools/photo_match/realism_gap.py on women at
        /// tones 0.45 / 0.65 / 0.9 in the creator studio against the three women of concept/aaa/sheets/lookdev_studio.png (same light,
        /// region / cheek): the lower lip rendered 1.1-1.2x the cheek and pink (photos 0.72-0.81, warmer), the upper lip 0.18 (photos
        /// 0.27-0.32; upper / lower 0.16 against 0.37-0.39). Lower: darker and less blue at light and medium tones, near model 3 on the
        /// deepest (whose photo lip is lighter than the skin). Upper (on top of the lower): lighter, browner.</summary>
        public static Color FemaleLip(float t, bool upper)
        {
            if (upper)
            {
                // 2026-12-03 (the user: "why her upper lip so white"): (3.3, 4.4, 4.6) on top of model 3's (1.31, 2.72, 2.27) gave the
                // paint's brick red x12 green: under the studio key (lip facing down, in shadow) it measured fine, but in even frontal light
                // the upper lip was 0.64 of the cheek and gray-beige, paler than the skin above it. The look-dev women at that tone
                // (lookdev_studio.png cells 3-4) are mauve-brown, upper / cheek [0.31 0.30 0.45]. (2.84, 3.12, 4.14) measured 0.51 luminance
                // [0.51 0.48 0.77] in flat light (types_cam0_0, tone ~0.7), still lighter than the photos: darker and browner again.
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.35f, t));
                return Color.Lerp(Color.white, new Color(2.30f, 2.55f, 3.05f), k);
            }
            Color a = new Color(0.63f, 0.44f, 0.63f), b = new Color(0.73f, 0.54f, 0.57f), c = new Color(1.0f, 0.86f, 0.93f);
            return t <= 0.45f ? a : t <= 0.65f ? Color.Lerp(a, b, (t - 0.45f) / 0.2f) : Color.Lerp(b, c, Mathf.Clamp01((t - 0.65f) / 0.35f));
        }

        public static Color LipMultiplier(float t, float lipTint, int model)
        {
            // Skin_Detail already paints the lips redder and two-toned: deep skin needs mauve (blue back), not more red.
            // Model 2: deep lips 15% bluer in the render. Measured on the look-dev photos (concept/aaa/sheets/lookdev_studio.png against
            // unity_lookdev.png, lip / cheek ratios) and on every Photo Match photo (photoSkin.lips read about x1.3 green, x1.55 blue).
            Color light = new Color(0.98f, 0.74f, 0.80f);
            Color deep = model >= 2 ? new Color(0.88f, 0.82f, 1.28f) : new Color(0.88f, 0.82f, 1.06f);
            Color m = Color.Lerp(light, deep, Mathf.SmoothStep(0f, 1f, t));
            if (lipTint >= 0)
                m *= Mathf.Lerp(1f, 0.68f, lipTint);
            else
                m = Color.Lerp(m, new Color(1.14f, 0.84f, 1.0f), -lipTint);
            m.a = 1f;
            return m;
        }

        /// <summary>The upper lip against the lower one (linear, multiplies the lip color inside the shader's lip mix; the shader finds the
        /// upper lip by its UVs). The base paint's upper lip is a dark brick red, and on deep skin it rendered at about half the brightness
        /// the look-dev photos and the Photo Match photos show, and much redder: lighter and browner here. Light skin: unchanged (nothing
        /// measured there). Model 1: none.
        /// Model 3 (2026-11-26): model 2 still left the upper lip ~1.3x too dark and too red against the cheek (studio: upper / lower lip
        /// 0.25-0.26 against 0.32-0.39 in concept/aaa/sheets/lookdev_studio.png; Photo Match compare sheets 1.4-1.8x, but one lit from above
        /// 0.6x). Its deep value gives the upper lip's color x1.12 red, x1.35 green, x1.28 blue (x1.29 brighter) on the man and x1.36 on the
        /// woman (her lip mask covers the whole upper lip, the man's ~76%); x1.2 at tone 0.45. tools/photo_match/photo_skin.py lip_upper
        /// mirrors this.</summary>
        public static Color LipUpper(float t, int model = LipModel)
        {
            if (model < 2) return Color.white;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.6f, t));
            return Color.Lerp(Color.white, model >= 3 ? new Color(1.31f, 2.72f, 2.27f) : new Color(1.07f, 1.75f, 1.59f), k);
        }

        /// <summary>How much darker the lower lip's border is (0..1, the shader's _LipLiner): on deep skin the look-dev photos' lower lips
        /// have a dark rim (rim / core brightness ~0.37, ours was 0.52). Model 1: none.</summary>
        public static float LipLiner(float t, int model = LipModel) =>
            model < 2 ? 0f : 0.35f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.7f, t));

        /// <summary>Wrapped-diffuse scatter tint (linear): warm red on light skin, balanced warm terracotta-umber on deep skin.</summary>
        public static Color ScatterColor(float t) => Color.Lerp(new Color(0.72f, 0.26f, 0.14f), new Color(0.50f, 0.22f, 0.13f), t);

        public static Color HexToLinear(string hex, Color fallback)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out var c)) return c.linear;
            return fallback.linear;
        }
    }
}
