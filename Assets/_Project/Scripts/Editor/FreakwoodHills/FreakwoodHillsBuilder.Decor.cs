#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEngine;
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // The finishing pass on the château's insides (the shops' own is in .Shops): paintings from a drawn atlas of eight
    // canvases, mirrors, books on the library's shelves, rugs and runners, a fireplace, wall sconces, dressed beds, the back
    // bar's bottles, a disco ball over the ballroom. Every collidable piece goes into the interior's own box list before it is
    // emitted, so the receipt markers placed afterwards (FreeFloor) find clear floor round the new furniture.
    public static partial class FreakwoodHillsBuilder
    {
        static Material artMat, bookMat, rugBurgundy, rugCream, rugNavy, mirrorGlass, discoBall, gemGlint, pendantGlow, screenGlow, embers, tubWater, mannequinWhite;
        static Material bottleAmber, bottleGreen, bottleClear, bottleBlue;

        static void DecorMaterials()
        {
            artMat = Mat("GalleryArt", Color.white, .3f, 0f, Sheet("GalleryArt", 1024, 512, ArtAtlas, false));
            bookMat = Mat("BookSpines", Color.white, .25f, 0f, Sheet("BookSpines_v2", 2048, 512, () => BookTexture(2048, 512), true));
            rugBurgundy = Mat("RugBurgundy", new Color(.42f, .07f, .1f), .05f);
            rugCream = Mat("RugCream", new Color(.86f, .8f, .68f), .05f);
            rugNavy = Mat("RugNavy", new Color(.08f, .12f, .26f), .05f);
            // Not chrome: indoors a metal mirror shows the reflection probe's sky. A drawn soft room, smooth, with a dielectric sheen.
            mirrorGlass = Mat("MirrorGlass", new Color(.96f, .96f, .96f), .88f, 0f, Sheet("MirrorRoom_v1", 256, 512, MirrorRoom, false));
            discoBall = Mat("DiscoBall", new Color(.92f, .94f, .98f), .97f, 1f, null, null, new Color(.3f, .3f, .36f));
            gemGlint = Mat("DiamondGlint", new Color(.48f, .72f, .86f), .86f, .35f, null, null, new Color(.012f, .02f, .025f));
            pendantGlow = Mat("PendantGlow", new Color(.98f, .86f, .68f), .3f, 0f, null, null, new Color(.78f, .56f, .34f));
            screenGlow = Mat("ScreenGlow", new Color(.06f, .14f, .24f), .7f, .1f, null, null, new Color(.08f, .24f, .44f));
            embers = Mat("Embers", new Color(1f, .45f, .1f), .2f, 0f, null, null, new Color(2.2f, .7f, .15f));
            tubWater = Mat("TubWater", new Color(.55f, .82f, .9f, .6f), .9f);
            mannequinWhite = Mat("MannequinWhite", new Color(.9f, .88f, .84f), .4f);
            bottleAmber = Mat("BottleAmber", new Color(.55f, .28f, .08f), .8f);
            bottleGreen = Mat("BottleGreen", new Color(.1f, .38f, .2f), .8f);
            bottleClear = Mat("BottleClear", new Color(.8f, .88f, .9f), .85f);
            bottleBlue = Mat("BottleBlue", new Color(.1f, .3f, .6f), .8f);
        }

        // ---------------------------------------------------------------- drawn textures

        /// <summary>A texture drawn once into FreakwoodHills/Generated/Textures (kept on re-runs: delete the PNG to redraw).</summary>
        static Texture2D Sheet(string name, int w, int h, Func<Color[]> draw, bool repeat)
        {
            string path = Textures + "/FH_" + name + ".png";
            if (!File.Exists(path))
            {
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.SetPixels(draw()); File.WriteAllBytes(path, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
            }
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                var wrap = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                if (ti.wrapMode != wrap || ti.maxTextureSize != 2048 || ti.anisoLevel != 4 || ti.filterMode != FilterMode.Trilinear || ti.textureCompression != TextureImporterCompression.CompressedHQ)
                {
                    ti.wrapMode = wrap; ti.maxTextureSize = 2048; ti.anisoLevel = 4; ti.mipmapEnabled = true; ti.filterMode = FilterMode.Trilinear;
                    ti.textureCompression = TextureImporterCompression.CompressedHQ;
                    ti.SaveAndReimport();
                }
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Eight 256 px canvases in a 4 x 2 atlas.</summary>
        static Color[] ArtAtlas()
        {
            const int w = 1024, h = 512, cell = 256;
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = ArtPixel((y / cell) * 4 + x / cell, (x % cell) / (float)cell, (y % cell) / (float)cell);
            return px;
        }

        static float SoftBox(float u, float v, float u0, float u1, float v0, float v1)
        {
            const float e = .025f;
            return Mathf.SmoothStep(0f, 1f, (u - u0) / e) * Mathf.SmoothStep(0f, 1f, (u1 - u) / e) * Mathf.SmoothStep(0f, 1f, (v - v0) / e) * Mathf.SmoothStep(0f, 1f, (v1 - v) / e);
        }

        static Color ArtPixel(int cell, float u, float v)
        {
            switch (cell)
            {
                case 0:   // an LA sunset behind two palms
                {
                    var sky = Color.Lerp(new Color(1f, .8f, .4f), new Color(.38f, .16f, .52f), Mathf.Clamp01((v - .2f) * 1.5f));
                    sky = Color.Lerp(sky, new Color(.95f, .35f, .4f), Mathf.Clamp01(1f - Mathf.Abs(v - .36f) * 4f) * .45f);
                    float d = Vector2.Distance(new Vector2(u, v), new Vector2(.62f, .33f));
                    if (d < .13f) sky = Color.Lerp(new Color(1f, .96f, .7f), sky, Mathf.SmoothStep(0f, 1f, (d - .11f) / .02f));
                    float ridge = .2f + .05f * Mathf.Sin(u * 8f + 1f) + .025f * Mathf.Sin(u * 19f);
                    if (v < ridge) return new Color(.1f, .05f, .14f);
                    var ink = new Color(.08f, .04f, .1f);
                    foreach (var (foot, top) in new[] { (.2f, .66f), (.82f, .56f) })
                    {
                        if (Mathf.Abs(u - (foot + (v - ridge) * .08f)) < .01f && v < top) return ink;
                        var rel = new Vector2(u, v) - new Vector2(foot + (top - ridge) * .08f, top);
                        float r = rel.magnitude, a = Mathf.Atan2(rel.y, rel.x);
                        if (r < .17f && r > .01f && rel.y > -.09f && Mathf.Abs(Mathf.Sin(a * 4f)) > .55f + r * 2f) return ink;
                    }
                    return sky;
                }
                case 1:   // colour field: two soft bands on red
                {
                    var col = Color.Lerp(new Color(.5f, .07f, .09f), new Color(.95f, .45f, .08f), SoftBox(u, v, .1f, .9f, .52f, .9f));
                    col = Color.Lerp(col, new Color(.28f, .02f, .06f), SoftBox(u, v, .1f, .9f, .1f, .46f));
                    return col * (.95f + .1f * Hash((int)(u * 256f), (int)(v * 256f), 3));
                }
                case 2:   // four pop stars
                {
                    int k = (u < .5f ? 0 : 1) + (v < .5f ? 0 : 1) * 2;
                    float lu = (u * 2f) % 1f, lv = (v * 2f) % 1f;
                    var bgs = new[] { new Color(1f, .85f, .1f), new Color(.1f, .8f, .9f), new Color(.6f, .9f, .2f), new Color(1f, .55f, .15f) };
                    var fgs = new[] { new Color(.9f, .1f, .5f), new Color(1f, .45f, .1f), new Color(.5f, .15f, .7f), new Color(.1f, .6f, .6f) };
                    float dist = StarDistance(new Vector2(lu - .5f, lv - .5f) * 2.3f);
                    if (Mathf.Abs(dist) < .02f || lu < .02f || lv < .02f) return Color.black;
                    return dist < 0f ? fgs[k] : bgs[k];
                }
                case 3:   // geometry
                {
                    var col = new Color(.97f, .93f, .84f);
                    if (Vector2.Distance(new Vector2(u, v), new Vector2(.3f, .66f)) < .2f) col = new Color(.1f, .65f, .65f);
                    if (Vector2.Distance(new Vector2(u, v), new Vector2(.7f, .3f)) < .22f) col = new Color(.95f, .4f, .55f);
                    if (Mathf.Abs((u - v) - .15f) < .05f) col = new Color(1f, .8f, .15f);
                    if (v > .88f && ((int)(u * 24f) % 2 == 0)) col = Color.black;
                    if (v < .1f && (((int)(u * 12f) + (int)(v * 12f)) % 2 == 0)) col = new Color(.15f, .15f, .6f);
                    return col;
                }
                case 4:   // op art: a chequerboard with a gold target
                {
                    var col = (((int)(u * 8f)) + ((int)(v * 8f))) % 2 == 0 ? new Color(.05f, .05f, .06f) : new Color(.95f, .95f, .93f);
                    float r = Vector2.Distance(new Vector2(u, v), new Vector2(.5f, .5f));
                    if (r < .3f) col = r < .24f ? new Color(.92f, .7f, .28f) : new Color(.1f, .1f, .12f);
                    if (r < .1f) col = new Color(.5f, .08f, .12f);
                    return col;
                }
                case 5:   // the hills and their sign
                {
                    var col = Color.Lerp(new Color(.75f, .88f, 1f), new Color(.3f, .6f, .95f), v);
                    float h1 = .38f + .1f * Mathf.Sin(u * 5f + .5f), h2 = .28f + .07f * Mathf.Sin(u * 7f + 2f), h3 = .16f + .05f * Mathf.Sin(u * 11f);
                    if (v < h1) col = new Color(.35f, .55f, .3f);
                    if (v < h2) col = new Color(.22f, .45f, .22f);
                    if (v < h3) col = new Color(.12f, .32f, .16f);
                    if (v > h1 + .02f && v < h1 + .1f && u > .2f && u < .8f && (int)((u - .2f) * 30f) % 3 != 2) col = Color.white;
                    return col;
                }
                case 6:   // expressionist swirl
                {
                    float n = Fbm(u, v, 3, 4, 91), m = Fbm(u, v, 5, 3, 17);
                    var pal = new[] { new Color(.05f, .15f, .35f), new Color(.1f, .6f, .65f), new Color(.95f, .45f, .5f), new Color(1f, .8f, .2f), new Color(.95f, .93f, .88f) };
                    float t = Mathf.Clamp01(n * 1.6f - .15f) * (pal.Length - 1);
                    int i0 = Mathf.Min((int)t, pal.Length - 2);
                    var col = Color.Lerp(pal[i0], pal[i0 + 1], Mathf.SmoothStep(0f, 1f, t - i0));
                    if (m > .62f) col = Color.Lerp(col, new Color(.05f, .05f, .08f), .6f);
                    return col;
                }
                default:  // a pop portrait: the host in a white suit and shades on a sunburst
                {
                    float ang = Mathf.Atan2(v - .35f, u - .5f);
                    var col = (int)((ang + Mathf.PI) / (Mathf.PI * 2f) * 16f) % 2 == 0 ? new Color(1f, .3f, .6f) : new Color(1f, .6f, .2f);
                    var p = new Vector2(u, v);
                    bool shoulders = (p.x - .5f) * (p.x - .5f) / (.36f * .36f) + (p.y - .05f) * (p.y - .05f) / (.38f * .38f) < 1f;
                    bool head = Vector2.Distance(p, new Vector2(.5f, .62f)) < .17f;
                    bool neck = Mathf.Abs(p.x - .5f) < .06f && p.y > .4f && p.y < .6f;
                    if (shoulders || head || neck) col = new Color(.93f, .92f, .88f);
                    if (head && Mathf.Abs(p.y - .65f) < .03f && Mathf.Abs(p.x - .5f) < .14f) col = Color.black;
                    if (head && p.y > .7f) col = new Color(.08f, .06f, .06f);
                    return col;
                }
            }
        }

        /// <summary>Four shelves of book spines, repeating along the width (2.4 m a tile, 0.75 m a shelf).</summary>
        static Color[] BookTexture(int w, int h)
        {
            var px = new Color[w * h]; var rnd = new System.Random(77);
            var back = new Color(.11f, .065f, .04f);
            for (int i = 0; i < px.Length; i++) px[i] = back;
            var palette = new[]
            {
                new Color(.45f, .08f, .1f), new Color(.1f, .18f, .36f), new Color(.08f, .28f, .16f), new Color(.55f, .42f, .24f),
                new Color(.82f, .76f, .6f), new Color(.08f, .08f, .09f), new Color(.7f, .5f, .12f), new Color(.35f, .18f, .3f),
            };
            int rows = 4, rowH = h / rows, board = 12;
            for (int row = 0; row < rows; row++)
            {
                int y0 = row * rowH;
                for (int y = y0; y < y0 + board; y++)
                    for (int x = 0; x < w; x++) px[y * w + x] = new Color(.3f, .19f, .1f) * (.9f + .1f * (x % 7) / 7f);
                int x0 = 0;
                while (x0 < w)
                {
                    int bw = Mathf.Min(14 + rnd.Next(26), w - x0);
                    int bh = (int)((rowH - board - 8) * (.72f + .28f * (float)rnd.NextDouble()));
                    var c = palette[rnd.Next(palette.Length)] * (.7f + .3f * (float)rnd.NextDouble());
                    bool gap = rnd.NextDouble() < .06, tooled = rnd.NextDouble() < .45;
                    if (!gap)
                        for (int y = y0 + board; y < y0 + board + bh; y++)
                            for (int x = x0; x < x0 + bw; x++)
                            {
                                // A rounded spine: dark at its edges, catching the light down the middle.
                                float across = (x - x0 + .5f) / bw, round = Mathf.Sin(across * Mathf.PI);
                                var col = c * (.45f + .65f * round);
                                float rel = (y - y0 - board) / (float)bh;
                                if (tooled && (Mathf.Abs(rel - .16f) < .012f || Mathf.Abs(rel - .84f) < .012f)) col = new Color(.66f, .52f, .24f) * (.6f + .5f * round);
                                col.a = 1f;
                                px[y * w + x] = col;
                            }
                    x0 += bw + (gap ? 10 + rnd.Next(14) : 0);
                }
            }
            return px;
        }

        // ---------------------------------------------------------------- wall pieces and floor pieces

        /// <summary>A gilt-framed canvas (atlas cell 0..7) hung on a wall: <paramref name="c"/> is the centre on the wall face,
        /// <paramref name="facing"/> the wall's normal pointing into the room.</summary>
        static void Painting(GeoSet set, Vector3 c, Vector3 facing, float w, float h, int cell)
        {
            var right = Vector3.Cross(facing, Vector3.up).normalized;
            set[gold].Bevel(c + facing * .03f, new Vector3(w + .2f, h + .2f, .06f), Quaternion.LookRotation(facing), .02f);
            float u0 = (cell % 4) * .25f + .004f, u1 = (cell % 4 + 1) * .25f - .004f, v0 = (cell / 4) * .5f + .006f, v1 = (cell / 4 + 1) * .5f - .006f;
            var o = c + facing * .062f; var rx = right * w * .5f; var ry = Vector3.up * h * .5f;
            set[artMat].QuadUV(o - rx - ry, o + rx - ry, o + rx + ry, o - rx + ry, new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1), facing);
        }

        static void Mirror(GeoSet set, Vector3 c, Vector3 facing, float w, float h)
        {
            var rot = Quaternion.LookRotation(facing);
            set[gold].Bevel(c + facing * .03f, new Vector3(w + .16f, h + .16f, .06f), rot, .02f);
            MirrorGlassFace(set, c + facing * .062f, facing, w, h);
        }

        /// <summary>Shelves of books drawn over a plain shelf unit's face: from a to b along the wall, y0 to y1 up it.</summary>
        static void Books(GeoSet set, Vector3 a, Vector3 b, float y0, float y1, Vector3 facing)
        {
            float uMax = Vector3.Distance(new Vector3(a.x, 0, a.z), new Vector3(b.x, 0, b.z)) / 2.4f, vMax = (y1 - y0) / 3f;
            var lo = new Vector3(a.x, y0, a.z); var hi = new Vector3(a.x, y1, a.z); var d = new Vector3(b.x - a.x, 0, b.z - a.z);
            set[bookMat].QuadUV(lo, lo + d, hi + d, hi, new Vector2(0, 0), new Vector2(uMax, 0), new Vector2(uMax, vMax), new Vector2(0, vMax), facing);
        }

        /// <summary>A rug or runner: a border, a thin gold line and the field, laid flat (c is the centre, at the floor).</summary>
        static void Rug(GeoSet set, Vector3 c, float sx, float sz, Material field, Material border, Material line)
        {
            void Flat(Material m, float hx, float hz, float lift) =>
                set[m].Quad(c + new Vector3(-hx, lift, -hz), c + new Vector3(hx, lift, -hz), c + new Vector3(hx, lift, hz), c + new Vector3(-hx, lift, hz), Vector3.up);
            float hx0 = sx * .5f, hz0 = sz * .5f;
            Flat(border, hx0, hz0, 0f);
            Flat(line, hx0 - .1f, hz0 - .1f, .005f);
            Flat(border, hx0 - .15f, hz0 - .15f, .01f);
            Flat(field, hx0 - .27f, hz0 - .27f, .015f);
        }

        static void RoundRug(GeoSet set, Vector3 c, float r, Material field, Material line)
        {
            set[field].Disc(c, r, 40, Vector3.up);
            set[line].Annulus(c + Vector3.up * .005f, r - .32f, r - .24f, 40);
            set[line].Annulus(c + Vector3.up * .005f, r * .55f, r * .55f + .07f, 40);
            set[rugNavy].Disc(c + Vector3.up * .01f, r * .3f, 24, Vector3.up);
        }

        static void FlowerBowl(GeoSet set, Vector3 at, Material bloom)
        {
            set[trim].Lathe(at, new[] { new Vector2(.12f, 0f), new Vector2(.16f, .08f), new Vector2(.2f, .2f), new Vector2(.14f, .28f), new Vector2(.16f, .32f), new Vector2(0f, .32f) }, 12, false, false);
            FlowerShrub(set, at + Vector3.up * .55f, new Vector3(.32f, .26f, .32f), bloom, 8);
        }

        static void Sconce(GeoSet set, Vector3 at, Vector3 facing)
        {
            var rot = Quaternion.LookRotation(facing);
            set[gold].Bevel(at + facing * .02f, new Vector3(.12f, .28f, .04f), rot, .01f);
            set[gold].Box(at + facing * .1f, new Vector3(.03f, .03f, .16f), rot);
            set[pendantGlow].Lathe(at + facing * .18f - Vector3.up * .08f, new[] { new Vector2(.04f, 0f), new Vector2(.075f, .16f) }, 8, false, false);
        }

        /// <summary>A marble fireplace against a wall (at is on the wall face at the floor, facing out into the room), its firebox
        /// glowing, a canvas over the mantel.</summary>
        static void Fireplace(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 at, Vector3 facing)
        {
            var rot = Quaternion.LookRotation(facing); var right = Vector3.Cross(facing, Vector3.up);
            Vector3 P(float du, float y, float o) => at + right * du + Vector3.up * y + facing * o;
            foreach (int s in new[] { -1, 1 }) set[trim].Bevel(P(s * 1f, .64f, .2f), new Vector3(.34f, 1.28f, .4f), rot, .02f);
            set[trim].Bevel(P(0, 1.42f, .22f), new Vector3(2.5f, .3f, .46f), rot, .02f);
            set[trim].Bevel(P(0, 1.62f, .27f), new Vector3(2.8f, .08f, .58f), rot, .015f);
            set[blackPaint].Box(P(0, .6f, .06f), new Vector3(1.66f, 1.2f, .1f), rot);
            set[embers].Box(P(0, .12f, .13f), new Vector3(1f, .2f, .04f), rot);
            set[gold].Box(P(0, .05f, .48f), new Vector3(1.7f, .1f, .04f), rot);
            boxes.Add((P(0, .72f, .22f), new Vector3(2.8f, 1.45f, .48f), rot));
            Painting(set, at + Vector3.up * 2.55f, facing, 1.7f, 1.15f, 1);
        }

        // ---------------------------------------------------------------- the château

        // Called at the end of Rooms (château-local coordinates); decor that blocks a player is added to boxes.
        static void ChateauDecor(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Transform root)
        {
            var velvet = Mat("RoseVelvet", new Color(.62f, .16f, .22f), .3f);
            var ivory = Mat("IvoryUpholstery", new Color(.9f, .87f, .8f), .25f);
            var blackLacquer = Mat("BlackLacquer", new Color(.02f, .02f, .025f), .65f, .1f);
            void Solid(Material m, Vector3 c, Vector3 size, float chamfer = .03f) { set[m].Bevel(c, size, Quaternion.identity, chamfer); boxes.Add((c, size, Quaternion.identity)); }

            // The grand hall: a canvas the size of a cinema screen on each side wall above the stairs with picture lights & sconces,
            // a round rug under the table, ceremonial vestibule runner, lush centerpiece urn & candlesticks, consoles & mirrors.
            Painting(set, C(7f, Ffl + 5.9f, 5.5f), Vector3.left, 3.2f, 2f, 0);
            Painting(set, C(-7f, Ffl + 5.9f, 5.5f), Vector3.right, 3.2f, 2f, 5);
            foreach (int s in new[] { -1, 1 })
            {
                var facing = s > 0 ? Vector3.left : Vector3.right;
                foreach (float sz in new[] { 3.45f, 7.55f }) Sconce(set, C(s * 7f, Ffl + 5.9f, sz), facing);
                Rod(set, Brass, C(s * 7f, Ffl + 7.12f, 5.5f), C(s * 6.72f, Ffl + 7.18f, 5.5f), .016f, 6);
                set[Brass].Bevel(C(s * 6.7f, Ffl + 7.18f, 5.5f), new Vector3(.1f, .06f, 1.3f), Quaternion.identity, .012f);
                set[pendantGlow].Box(C(s * 6.7f, Ffl + 7.145f, 5.5f), new Vector3(.06f, .012f, 1.2f));
            }
            RoundRug(set, C(0f, Ffl + .03f, 5f), 3.8f, rugBurgundy, gold);
            Rug(set, C(0f, Ffl + .03f, 16.5f), 3.6f, 7.6f, rugBurgundy, rugNavy, gold);
            FlowerBowl(set, C(0f, Ffl + .82f, 5f), flowerPink);
            set[gold].Annulus(C(0f, Ffl + .825f, 5f), .42f, .5f, 20);
            foreach (float a in new[] { -1f, 1f })
            {
                var cs = C(a * .34f, Ffl + .82f, 5f);
                set[gold].Lathe(cs, new[] { new Vector2(.055f, 0f), new Vector2(.022f, .05f), new Vector2(.018f, .18f), new Vector2(.04f, .2f), new Vector2(0f, .2f) }, 8, false, false);
                set[ivory].Cylinder(cs + Vector3.up * .2f, .016f, .12f, 8);
                set[pendantGlow].Blob(cs + Vector3.up * .34f, new Vector3(.018f, .035f, .018f), 4, 6);
            }
            foreach (int s in new[] { -1, 1 })
            {
                float x = s * 6.78f;
                set[marbleFloor].Bevel(C(x, Ffl + .82f, 16.7f), new Vector3(.4f, .06f, 1.7f), Quaternion.identity, .015f);
                foreach (float dz in new[] { -.7f, .7f }) set[gold].Box(C(x, Ffl + .4f, 16.7f + dz), new Vector3(.06f, .8f, .06f));
                boxes.Add((C(x, Ffl + .45f, 16.7f), new Vector3(.4f, .9f, 1.7f), Quaternion.identity));
                Urn(set[trim], C(x, Ffl + .85f, 16.15f), .55f); Urn(set[trim], C(x, Ffl + .85f, 17.25f), .55f);
                Mirror(set, C(s * 6.98f, Ffl + 2.35f, 16.7f), s > 0 ? Vector3.left : Vector3.right, 1.3f, 1.7f);
            }

            // Both wings' corridors: a runner down the middle, gilt dado trim, framed gallery canvases with picture lights, and brass ceiling lanterns.
            foreach (int s in new[] { -1, 1 })
                foreach (float y in new[] { Ffl, Upper })
                {
                    bool isUp = y >= Upper - .1f;
                    float ceilY = isUp ? EaveWall - .26f : Upper - .23f;
                    Rug(set, C(s * 13f, y + .03f, 12.35f), 10.2f, 1.2f, rugBurgundy, rugNavy, gold);
                    foreach (float px in new[] { s * 9.8f, s * 16.05f })
                    {
                        float ax = Mathf.Abs(px);
                        int cell = ((s > 0 ? 1 : 3) + (isUp ? 2 : 0) + (ax > 13f ? 1 : 0)) % 8;
                        Painting(set, C(px, y + 2.0f, 11.2f), Vector3.forward, 1.15f, .92f, cell);
                        Painting(set, C(px, y + 2.0f, 13.5f), Vector3.back, 1.15f, .92f, (cell + 3) % 8);
                        // Picture lights over each gallery canvas.
                        set[Brass].Bevel(C(px, y + 2.66f, 11.34f), new Vector3(.46f, .04f, .06f), Quaternion.identity, .008f);
                        set[pendantGlow].Box(C(px, y + 2.635f, 11.34f), new Vector3(.4f, .01f, .035f));
                        set[Brass].Bevel(C(px, y + 2.66f, 13.36f), new Vector3(.46f, .04f, .06f), Quaternion.identity, .008f);
                        set[pendantGlow].Box(C(px, y + 2.635f, 13.36f), new Vector3(.4f, .01f, .035f));
                        // Gilt chair-rail trim along solid wall piers clear of room doorways.
                        set[gold].Box(C(px, y + 1.02f, 11.21f), new Vector3(2.2f, .035f, .025f));
                        set[gold].Box(C(px, y + 1.02f, 13.49f), new Vector3(2.2f, .035f, .025f));
                        // Flush brass & cream ceiling corridor lantern seated cleanly below the transverse ceiling joists.
                        set[Brass].Cylinder(C(px, ceilY - .06f, 12.35f), .028f, .12f, 8);
                        set[Brass].Annulus(C(px, ceilY - .12f, 12.35f), .18f, .24f, 16);
                        set[pendantGlow].Cylinder(C(px, ceilY - .19f, 12.35f), .18f, .07f, 14);
                    }
                    foreach (float x in new[] { s * 8.6f, s * 11.0f, s * 14.8f, s * 17.2f })
                    {
                        Sconce(set, C(x, y + 1.95f, 11.22f), Vector3.forward);
                        Sconce(set, C(x, y + 1.95f, 13.48f), Vector3.back);
                    }
                }

            // The salon: a rug under the sofas, a fireplace on the north wall under a canvas, two more on the side walls, sconces & window drapes.
            Rug(set, C(13f, Ffl + .03f, 5.7f), 5.4f, 6.6f, rugCream, rugNavy, gold);
            Fireplace(set, boxes, C(9.8f, Ffl, 11f), Vector3.back);
            PointLight(root, "Salon hearth", C(9.8f, Ffl + .9f, 10.3f), new Color(1f, .55f, .25f), 1f, 5f);
            Painting(set, C(7.5f, Ffl + 2.4f, 7.6f), Vector3.right, 2f, 1.4f, 2);
            foreach (float sz in new[] { 6.25f, 8.95f }) Sconce(set, C(7.5f, Ffl + 2.35f, sz), Vector3.right);
            Painting(set, C(18f, Ffl + 2.2f, 8f), Vector3.left, 1.5f, 1.5f, 4);
            foreach (float sz in new[] { 6.9f, 9.1f }) Sconce(set, C(18f, Ffl + 2.2f, sz), Vector3.left);
            foreach (float sx in new[] { 8.45f, 11.15f }) Sconce(set, C(sx, Ffl + 2.3f, 11f), Vector3.back);
            Painting(set, C(15.65f, Ffl + 2.2f, 11f), Vector3.back, 1.7f, 1.25f, 3);
            foreach (float sx in new[] { 14.5f, 16.8f }) Sconce(set, C(sx, Ffl + 2.2f, 11f), Vector3.back);
            foreach (float bx in new[] { 9.25f, 12.75f, 16.25f })
                foreach (int d in new[] { -1, 1 })
                {
                    Rod(set, Brass, C(bx + d * .84f, Ffl + 3.45f, .62f), C(bx + d * 1.26f, Ffl + 3.45f, .62f), .024f, 8);
                    set[Brass].Blob(C(bx + d * .83f, Ffl + 3.45f, .62f), Vector3.one * .038f, 6, 8);
                    set[ivory].Bevel(C(bx + d * 1.05f, Ffl + 1.72f, .62f), new Vector3(.38f, 3.42f, .14f), Quaternion.identity, .03f);
                }

            // The dining room: a rug under the long table, twin crystal chandeliers, framed canvases, sconces & north bay drapery.
            Rug(set, C(12.75f, Ffl + .03f, 16.6f), 6.6f, 3.4f, rugBurgundy, rugNavy, gold);
            foreach (float cx in new[] { 10.85f, 14.65f })
            {
                Chandelier(set, C(cx, Upper - .25f, 16.6f), .64f, .92f);
                CeilingRose(set, C(cx, Upper - .22f, 16.6f), .95f);
            }
            FlowerBowl(set, C(12.75f, Ffl + .76f, 16.6f), flowerWhite);
            Painting(set, C(7.5f, Ffl + 2.4f, 16.6f), Vector3.right, 2.4f, 1.5f, 3);
            Painting(set, C(18f, Ffl + 2.4f, 16.6f), Vector3.left, 2.4f, 1.5f, 6);
            Painting(set, C(9.85f, Ffl + 2.25f, 13.7f), Vector3.forward, 1.9f, 1.25f, 4);
            Painting(set, C(15.65f, Ffl + 2.25f, 13.7f), Vector3.forward, 1.9f, 1.25f, 1);
            foreach (float sx in new[] { 8.55f, 11.15f, 14.35f, 16.95f }) Sconce(set, C(sx, Ffl + 2.15f, 13.7f), Vector3.forward);
            foreach (float bx in new[] { 9.25f, 16.25f })
                foreach (int d in new[] { -1, 1 })
                {
                    Rod(set, Brass, C(bx + d * .82f, Ffl + 3.45f, 19.38f), C(bx + d * 1.22f, Ffl + 3.45f, 19.38f), .024f, 8);
                    set[Brass].Blob(C(bx + d * .81f, Ffl + 3.45f, 19.38f), Vector3.one * .038f, 6, 8);
                    set[velvet].Bevel(C(bx + d * 1.02f, Ffl + 1.72f, 19.38f), new Vector3(.36f, 3.42f, .14f), Quaternion.identity, .03f);
                }

            // The library: the desk's two pedestals, leather top and CCTV screens; books over both shelf units, a rug, a canvas.
            foreach (int s in new[] { -1, 1 }) set[doorWood].Bevel(C(-15.5f + s * .7f, Ffl + .37f, 16.8f), new Vector3(.58f, .74f, .92f), Quaternion.identity, .02f);
            set[doorWood].Bevel(C(-15.5f, Ffl + .77f, 16.8f), new Vector3(2.1f, .06f, 1.06f), Quaternion.identity, .012f);
            set[Mat("DeskLeather", new Color(.06f, .17f, .11f), .3f)].Box(C(-15.5f, Ffl + .802f, 16.75f), new Vector3(1.5f, .006f, .66f));
            foreach (float dx in new[] { -.42f, .42f })
            {
                set[blackPaint].Bevel(C(-15.5f + dx, Ffl + 1.08f, 17.05f), new Vector3(.76f, .46f, .05f), Quaternion.identity, .01f);
                set[screenGlow].Box(C(-15.5f + dx, Ffl + 1.08f, 17.02f), new Vector3(.68f, .38f, .01f));
                set[blackPaint].Box(C(-15.5f + dx, Ffl + .84f, 17.07f), new Vector3(.2f, .06f, .14f));
            }
            // The library: a canvas and a rug.
            Books(set, C(-17.5f, Ffl + .15f, 18.945f), C(-8f, Ffl + .15f, 18.945f), Ffl + .15f, Ffl + 3.05f, Vector3.back);
            Books(set, C(-17.445f, Ffl + .15f, 14.2f), C(-17.445f, Ffl + .15f, 19f), Ffl + .15f, Ffl + 3.05f, Vector3.right);
            Rug(set, C(-13f, Ffl + .03f, 16f), 5.4f, 3.8f, rugNavy, rugBurgundy, gold);
            Painting(set, C(-7.5f, Ffl + 1.9f, 15f), Vector3.left, 1.1f, 1.5f, 7);
            // The desk's leather chair and banker's lamp, a reading corner (a green wingback, a round table and its lamp), a globe by
            // the shelves, and the rolling ladder on its brass rail. The deal table's spot (x -12.5, z 17.5) and the corridor door's swing stay clear.
            DeskChair(set, C(-15.5f, Ffl, 15.55f), Vector3.forward, Leather);
            BankersLamp(set, C(-16.35f, Ffl + .8f, 16.95f), Vector3.back);
            // Desk blotter accessories: stacked leather ledgers, dark keyboard/mouse, brass inkwell & coffee mug.
            var ledgerColors = new[] { rugBurgundy, rugNavy, Mat("WingbackGreen", new Color(.1f, .27f, .2f), .22f) };
            for (int b = 0; b < 3; b++)
                set[ledgerColors[b]].Bevel(C(-14.68f, Ffl + .825f + b * .042f, 16.92f), new Vector3(.26f - b * .02f, .038f, .34f - b * .02f), Quaternion.Euler(0f, -8f + b * 6f, 0f), .006f);
            set[blackPaint].Bevel(C(-15.55f, Ffl + .815f, 16.58f), new Vector3(.42f, .018f, .15f), Quaternion.identity, .004f);
            set[blackPaint].Bevel(C(-15.22f, Ffl + .815f, 16.58f), new Vector3(.065f, .02f, .1f), Quaternion.identity, .006f);
            set[Brass].Cylinder(C(-16.12f, Ffl + .805f, 16.56f), .04f, .05f, 10);
            set[ivory].Cylinder(C(-14.92f, Ffl + .805f, 16.55f), .042f, .095f, 10);
            Wingback(set, boxes, C(-16.2f, Ffl, 15.05f), (Vector3.forward + Vector3.right).normalized, Mat("WingbackGreen", new Color(.1f, .27f, .2f), .22f), Walnut);
            set[Walnut].Bevel(C(-15.55f, Ffl + .12f, 14.35f), new Vector3(.56f, .12f, .44f), Quaternion.identity, .015f);
            set[Mat("WingbackGreen", new Color(.1f, .27f, .2f), .22f)].Bevel(C(-15.55f, Ffl + .24f, 14.35f), new Vector3(.54f, .14f, .42f), Quaternion.identity, .03f);
            set[Walnut].Lathe(C(-14.6f, Ffl, 14.6f), new[] { new Vector2(.2f, 0f), new Vector2(.04f, .06f), new Vector2(.035f, .5f), new Vector2(.26f, .56f), new Vector2(.26f, .6f), new Vector2(0f, .6f) }, 16, false, false);
            boxes.Add((C(-14.6f, Ffl + .3f, 14.6f), new Vector3(.5f, .6f, .5f), Quaternion.identity));
            set[Brass].Cylinder(C(-14.6f, Ffl + .6f, 14.6f), .04f, .04f, 8);
            set[Brass].Cylinder(C(-14.6f, Ffl + .64f, 14.6f), .012f, .26f, 6);
            set[pendantGlow].Lathe(C(-14.6f, Ffl + .85f, 14.6f), new[] { new Vector2(.1f, 0f), new Vector2(.15f, .2f) }, 12, false, false);
            Globe(set, C(-17.0f, Ffl, 18.3f));
            Rod(set, Brass, C(-17.2f, Ffl + 3.07f, 18.9f), C(-8.4f, Ffl + 3.07f, 18.9f), .014f, 6);
            // Library bookcase crown cornice, fluted vertical pilasters and brass picture-lights over the shelving bays.
            set[doorWood].Bevel(C(-12.75f, Ffl + 3.24f, 19.18f), new Vector3(9.72f, .09f, .56f), Quaternion.identity, .012f);
            set[Brass].Box(C(-12.75f, Ffl + 3.195f, 18.91f), new Vector3(9.66f, .024f, .03f));
            set[doorWood].Bevel(C(-17.68f, Ffl + 3.24f, 16.6f), new Vector3(.56f, .09f, 5.12f), Quaternion.identity, .012f);
            set[Brass].Box(C(-17.41f, Ffl + 3.195f, 16.6f), new Vector3(.03f, .024f, 5.04f));
            foreach (float px in new[] { -17.35f, -15.05f, -12.75f, -10.45f, -8.15f })
                set[doorWood].Bevel(C(px, Ffl + 1.6f, 18.92f), new Vector3(.13f, 3.16f, .06f), Quaternion.identity, .008f);
            foreach (float pz in new[] { 14.2f, 16.6f })
                set[doorWood].Bevel(C(-17.42f, Ffl + 1.6f, pz), new Vector3(.06f, 3.16f, .13f), Quaternion.identity, .008f);
            foreach (float lx in new[] { -16.2f, -12.75f, -9.3f })
            {
                Rod(set, Brass, C(lx, Ffl + 3.26f, 18.92f), C(lx, Ffl + 3.31f, 18.68f), .012f, 6);
                set[Brass].Bevel(C(lx, Ffl + 3.31f, 18.66f), new Vector3(.55f, .05f, .08f), Quaternion.identity, .01f);
                set[pendantGlow].Box(C(lx, Ffl + 3.285f, 18.66f), new Vector3(.48f, .012f, .05f));
            }
            Rod(set, Brass, C(-17.42f, Ffl + 3.26f, 15.4f), C(-17.18f, Ffl + 3.31f, 15.4f), .012f, 6);
            set[Brass].Bevel(C(-17.16f, Ffl + 3.31f, 15.4f), new Vector3(.08f, .05f, .55f), Quaternion.identity, .01f);
            set[pendantGlow].Box(C(-17.16f, Ffl + 3.285f, 15.4f), new Vector3(.05f, .012f, .48f));
            LibraryLadder(set, C(-10.4f, Ffl, 18.3f), 0f);
            // The salon: a floor lamp by the sofa, a palm in the corner.
            FloorLamp(set, boxes, C(15.1f, Ffl, 2.5f));
            HousePlant(set, boxes, C(17.3f, Ffl, 10.2f), 1.9f);
            // Ceiling roses already frame the dining table; chandeliers with roses in the salon and the library.
            Chandelier(set, C(13f, Upper - .25f, 5.5f), .8f, 1.1f); CeilingRose(set, C(13f, Upper - .22f, 5.5f), 1.2f);
            Chandelier(set, C(-12.75f, Upper - .25f, 16.6f), .65f, 1f); CeilingRose(set, C(-12.75f, Upper - .22f, 16.6f), 1.05f);

            // The bar: framed walnut + brass back-bar surround, mirror, cornice and two ledges of bottles.
            var backWalnut = Mat("LibraryShelves", new Color(.24f, .15f, .09f), .45f);
            foreach (float px in new[] { -23.95f, -19.05f })
                set[backWalnut].Bevel(C(px, Ffl + 1.35f, 9.31f), new Vector3(.22f, 2.7f, .12f), Quaternion.identity, .015f);
            set[backWalnut].Bevel(C(-21.5f, Ffl + 2.68f, 9.32f), new Vector3(5.2f, .22f, .18f), Quaternion.identity, .02f);
            set[gold].Box(C(-21.5f, Ffl + 2.55f, 9.28f), new Vector3(4.9f, .04f, .1f));
            set[pendantGlow].Box(C(-21.5f, Ffl + 2.26f, 9.31f), new Vector3(4.5f, .018f, .025f));
            MirrorGlassFace(set, C(-21.5f, Ffl + 1.5f, 9.335f), Vector3.back, 4.6f, 1.3f);
            var bottles = new[] { bottleAmber, bottleGreen, bottleClear, bottleBlue, bottleAmber, bottleClear };
            foreach (float ly in new[] { 1.1f, 1.75f })
            {
                set[gold].Box(C(-21.5f, Ffl + ly, 9.25f), new Vector3(4.6f, .04f, .2f));
                for (int i = 0; i < 15; i++)
                {
                    float bh = .24f + (i * 7 % 5) * .03f;
                    set[bottles[(i + (int)(ly * 10f)) % bottles.Length]].Lathe(C(-23.6f + i * .3f, Ffl + ly + .02f, 9.25f),
                        new[] { new Vector2(.04f, 0f), new Vector2(.045f, bh * .6f), new Vector2(.02f, bh * .78f), new Vector2(.02f, bh), new Vector2(0f, bh) }, 8, false, false);
                }
            }

            // Two flanking brass pendants with glowing Edison bulbs, neon-rimmed AFTER HOURS plaque, and east wall art + sconces.
            foreach (float dx in new[] { -1.75f, 1.75f })
            {
                FramedPendant(set, C(-21.5f + dx, Ffl + 2.66f, 6f), Upper - .22f, .22f, .25f, Brass);
                set[pendantGlow].Blob(C(-21.5f + dx, Ffl + 2.57f, 6f), Vector3.one * .07f, 6, 8);
            }
            var barNeon = Mat("BarNeonPink", new Color(1f, .38f, .78f), .9f, 0f, null, null, new Color(2.4f, .65f, 1.7f));
            set[gold].Bevel(C(-21.5f, Ffl + 3.45f, 11.01f), new Vector3(4.64f, .64f, .04f), Quaternion.identity, .012f);
            set[blackLacquer].Bevel(C(-21.5f, Ffl + 3.45f, 10.985f), new Vector3(4.50f, .52f, .04f), Quaternion.identity, .012f);
            foreach (float dy in new[] { -.29f, .29f }) set[barNeon].Box(C(-21.5f, Ffl + 3.45f + dy, 10.96f), new Vector3(4.42f, .022f, .018f));
            SignText(root, "AFTER HOURS", C(-21.5f, Ffl + 3.45f, 10.95f), 0f, .1f, new Color(1f, .35f, .78f));
            Painting(set, C(-18.5f, Ffl + 2.15f, 7.85f), Vector3.left, 1.5f, 1.1f, 4);
            foreach (float sz in new[] { 6.75f, 8.95f }) Sconce(set, C(-18.5f, Ffl + 2.15f, sz), Vector3.left);

            // The kitchen: the cooktop and sculpted hood, wall cupboards either side, a steel fridge, the island's sink and pendants.
            var kitchenBlue = Mat("KitchenBlue", new Color(.09f, .13f, .2f), .45f);
            set[blackPaint].Box(C(24.2f, Ffl + .935f, 5f), new Vector3(.54f, .02f, .9f));
            var steelHood = Mat("BrushedSteelHood", new Color(.62f, .63f, .65f), .38f, .55f);
            set[steelHood].Bevel(C(24.26f, Ffl + 2.16f, 5f), new Vector3(.5f, .16f, 1.06f), Quaternion.identity, .02f);
            set[steelHood].Bevel(C(24.31f, Ffl + 2.38f, 5f), new Vector3(.38f, .32f, .78f), Quaternion.identity, .02f);
            set[Brass].Bevel(C(24.25f, Ffl + 2.09f, 5f), new Vector3(.53f, .035f, 1.1f), Quaternion.identity, .008f);
            foreach (float z in new[] { 2.6f, 7.4f }) set[kitchenBlue].Bevel(C(24.3f, Ffl + 2.1f, z), new Vector3(.36f, .8f, 3.5f), Quaternion.identity, .012f);
            Solid(chrome, C(24.05f, Ffl + 1.05f, 9.35f), new Vector3(.82f, 2.1f, .9f), .02f);
            set[chrome].Box(C(21.5f, Ffl + .925f, 6.2f), new Vector3(.56f, .012f, .76f));
            set[chrome].Lathe(C(20.98f, Ffl + .92f, 6.2f), new[] { new Vector2(.022f, 0f), new Vector2(.016f, .02f), new Vector2(.016f, .3f), new Vector2(0f, .3f) }, 6, false, false);
            foreach (float z in new[] { 3.8f, 6.2f })
                FramedPendant(set, C(21.5f, Ffl + 2.45f, z), Upper - .22f, .19f, .24f, chrome);

            // The upstairs gallery: a long runner, so the landing isn't a bare floor.
            Rug(set, C(0f, Upper + .03f, 15.2f), 9f, 3.2f, rugBurgundy, rugNavy, gold);

            // The ballroom: mirror ball on gold lighting truss with spot cans, DJ neon columns, north-west VIP lounge & sconces.
            set[chrome].Box(C(-13f, Upper - .55f, 5.5f), new Vector3(.03f, .6f, .03f));
            set[discoBall].Blob(C(-13f, Upper - 1.25f, 5.5f), Vector3.one * .45f, 8, 16);
            var clubCyan = Mat("BallroomNeonCyan", new Color(.15f, .9f, 1f), .9f, 0f, null, null, new Color(.35f, 1.9f, 2.3f));
            var clubPink = Mat("BallroomNeonPink", new Color(1f, .3f, .8f), .9f, 0f, null, null, new Color(2.2f, .5f, 1.7f));
            float trussY = Upper - .52f, trussR = 2.35f;
            for (int k = 0; k < 8; k++)
            {
                float a0 = k * Mathf.PI / 4f, a1 = (k + 1) * Mathf.PI / 4f;
                var p0 = C(-13f + Mathf.Cos(a0) * trussR, trussY, 5.5f + Mathf.Sin(a0) * trussR);
                var p1 = C(-13f + Mathf.Cos(a1) * trussR, trussY, 5.5f + Mathf.Sin(a1) * trussR);
                Rod(set, Brass, p0, p1, .028f, 8);
                if (k % 2 == 0) set[chrome].Box(new Vector3(p0.x, (trussY + Upper - .22f) * .5f, p0.z), new Vector3(.02f, Upper - .22f - trussY, .02f));
                set[blackPaint].Cylinder(p0 - Vector3.up * .12f, .065f, .14f, 8);
                set[k % 2 == 0 ? clubPink : clubCyan].Disc(p0 - Vector3.up * .125f, .055f, 8, Vector3.down);
            }
            foreach (float sz in new[] { 3.12f, 7.88f })
            {
                set[blackLacquer].Bevel(C(-7.68f, Ffl + 1.85f, sz), new Vector3(.08f, 3.14f, .16f), Quaternion.identity, .01f);
                set[sz < 5.5f ? clubPink : clubCyan].Box(C(-7.73f, Ffl + 1.85f, sz), new Vector3(.018f, 2.9f, .05f));
            }
            set[clubCyan].Box(C(-7.72f, Ffl + 3.45f, 5.5f), new Vector3(.02f, .04f, 4.4f));
            foreach (float sz in new[] { 1.85f, 9.15f }) Sconce(set, C(-7.5f, Ffl + 2.3f, sz), Vector3.left);
            Painting(set, C(-15.9f, Ffl + 2.15f, 11f), Vector3.back, 1.8f, 1.15f, 5);
            Painting(set, C(-9.6f, Ffl + 2.15f, 11f), Vector3.back, 1.5f, 1.15f, 2);
            foreach (float sx in new[] { -14.7f, -10.8f, -8.55f }) Sconce(set, C(sx, Ffl + 2.15f, 11f), Vector3.back);
            PlushSofa(set, boxes, C(-15.9f, Ffl, 10.42f), Vector3.back, 2.1f, .86f, velvet, ivory, gold);
            set[Brass].Cylinder(C(-15.9f, Ffl, 9.25f), .045f, .52f, 10);
            set[marbleFloor].Lathe(C(-15.9f, Ffl + .52f, 9.25f), new[] { new Vector2(.34f, 0f), new Vector2(.34f, .04f), new Vector2(0f, .04f) }, 14, true, false);
            set[pendantGlow].Cylinder(C(-15.9f, Ffl + .56f, 9.25f), .045f, .11f, 8);
            boxes.Add((C(-15.9f, Ffl + .28f, 9.25f), new Vector3(.68f, .56f, .68f), Quaternion.identity));
            FloorLamp(set, boxes, C(-17.35f, Ffl, 10.45f));

            // Upstairs: the beds dressed with pillows, a cover and a nightstand and lamp each side; rugs; the studio's screens and
            // monitors; water in the spa's tub; the dressing room's garments on the racks.
            Rug(set, C(13f, Upper + .03f, 4.2f), 4.8f, 3.8f, rugCream, rugBurgundy, gold);
            Rug(set, C(-13f, Upper + .03f, 4.2f), 4.8f, 3.8f, rugBurgundy, rugCream, gold);
            foreach (float dx in new[] { -.85f, .85f })
            {
                set[blackPaint].Box(C(12.75f + dx, Upper + .98f, 16.35f), new Vector3(.08f, .16f, .08f));
                set[screenGlow].Box(C(12.75f + dx, Upper + 1.3f, 16.4f), new Vector3(.7f, .42f, .04f));
                Solid(blackLacquer, C(12.75f + dx * 1.9f, Upper + 1.0f, 16.2f), new Vector3(.3f, .5f, .3f), .02f);
            }
            set[tubWater].Quad(C(20.3f, Upper + .605f, 3.3f), C(22.7f, Upper + .605f, 3.3f), C(22.7f, Upper + .605f, 4.7f), C(20.3f, Upper + .605f, 4.7f), Vector3.up);
            set[gold].Cylinder(C(21.5f, Upper + .6f, 3.1f), .03f, .3f, 8);
            var garments = new[] { rugBurgundy, rugNavy, rugCream, Mat("GarmentGreen", new Color(.05f, .3f, .18f), .3f), Mat("GarmentGold", new Color(.8f, .6f, .2f), .4f, .3f) };
            for (int i = 0; i < 10; i++)
                foreach (int k in new[] { -1, 1 })
                    set[garments[(i + (k > 0 ? 2 : 0)) % garments.Length]].Bevel(C(-14.5f + i * .36f, Upper + 1.05f, 16.6f + k * .23f), new Vector3(.3f, .95f, .05f), Quaternion.identity, .015f);
            KitchenDressing(set, boxes); StudioDressing(set, boxes, root); SpaDressing(set, boxes); DressingRoomDressing(set, boxes);
            // Home Cinema dressing: projected widescreen LA scene, black letterbox trim, walnut AV soundbar & tower speakers, aisle LED strips, and recliner concessions.
            float screenU0 = 0.004f, screenU1 = 0.246f, screenV0 = 0.006f, screenV1 = 0.494f;
            var scOrigin = C(-21.5f, Upper + 2f, -.322f);
            set[artMat].QuadUV(
                scOrigin + new Vector3(-2.3f, -1.16f, 0f), scOrigin + new Vector3(2.3f, -1.16f, 0f),
                scOrigin + new Vector3(2.3f, 1.16f, 0f), scOrigin + new Vector3(-2.3f, 1.16f, 0f),
                new Vector2(screenU0, screenV0), new Vector2(screenU1, screenV0), new Vector2(screenU1, screenV1), new Vector2(screenU0, screenV1),
                Vector3.forward);
            // Cinema letterbox bars top & bottom + walnut AV console & dual tower speakers.
            foreach (int ys in new[] { -1, 1 })
                set[blackLacquer].Box(C(-21.5f, Upper + 2f + ys * 1.23f, -.324f), new Vector3(4.8f, .14f, .02f));
            set[Walnut].Bevel(C(-21.5f, Upper + .75f, -.22f), new Vector3(2.2f, .14f, .28f), Quaternion.identity, .012f);
            set[Brass].Box(C(-21.5f, Upper + .75f, -.075f), new Vector3(2.12f, .03f, .01f));
            foreach (int sx in new[] { -1, 1 })
            {
                var spk = C(-21.5f + sx * 2.18f, Upper + 1.16f, -.22f);
                set[blackLacquer].Bevel(spk, new Vector3(.34f, .96f, .28f), Quaternion.identity, .015f);
                set[Brass].Annulus(spk + new Vector3(0f, .22f, .144f), .075f, .095f, 12);
                set[Brass].Annulus(spk + new Vector3(0f, -.14f, .144f), .095f, .12f, 12);
                // Warm LED step/aisle floor strips flanking the carpet.
                set[pendantGlow].Box(C(-21.5f + sx * 2.02f, Upper + .035f, 4.4f), new Vector3(.035f, .014f, 6.2f));
            }
            // Popcorn buckets & soda tumblers resting on alternating recliner armrests.
            for (int row = 0; row < 3; row++)
                foreach (int s in new[] { -1, 0, 1 })
                {
                    var arm = C(-21.5f + s * 1.12f + .33f, Upper + .56f, 3.2f + row * 2.2f - .12f);
                    if ((row + s + 1) % 2 == 0)
                    {
                        set[velvet].Lathe(arm, new[] { new Vector2(.055f, 0f), new Vector2(.075f, .16f), new Vector2(0f, .16f) }, 8, false, false);
                        set[ivory].Blob(arm + Vector3.up * .17f, new Vector3(.065f, .035f, .065f), 2, 4);
                    }
                    else
                    {
                        set[bottleClear].Lathe(arm, new[] { new Vector2(.032f, 0f), new Vector2(.04f, .13f), new Vector2(0f, .13f) }, 8, false, false);
                        set[Brass].Cylinder(arm + Vector3.up * .12f, .005f, .07f, 6);
                    }
                }
            ChateauPolish(set, boxes);
        }

    }
}
#endif
