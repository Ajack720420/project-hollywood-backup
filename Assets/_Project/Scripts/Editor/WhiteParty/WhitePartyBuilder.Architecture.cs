#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    // Pre-war New York facades as real geometry. The city blocks and the walk-ups' upper floors used to be boxes with
    // windows painted on a texture, and every edge was a razor-cut box: from the street they read as cardboard. A face here
    // is a brick wall 30 cm deep with the window openings cut through it (the reveals catch the street light), sash frames
    // and panes set back in them (lit, dark, blinds, the odd TV glow and air conditioner), stone sills and lintels
    // (keystones, bracketed hoods, pediments), quoins on the corners, brick piers, a rusticated or shopfront ground storey
    // under a belt course, and a crowning cornice built up from frieze, bed mould, dentils, modillions, corona and cyma.
    // Trim is chamfered (Mb.Bevel). Render only: the buildings' colliders are unchanged.
    //
    // Frames: a face runs from its bottom-left corner (as seen from outside) along `a`; its outward normal is up x a, so
    // going round a footprint south (+x), east (+z), north (-x), west (-z) every face starts where the last one ended.
    // Projecting courses are extended past the START of each face only, so each corner is filled exactly once (no
    // coplanar overlaps to flicker).
    public static partial class WhitePartyBuilder
    {
        readonly struct FaceFrame
        {
            public readonly Vector3 o, a, n; public readonly Quaternion rot;
            public FaceFrame(Vector3 origin, Vector3 along) { o = origin; a = along.normalized; n = Vector3.Cross(Vector3.up, a); rot = Quaternion.LookRotation(n); }
            /// <summary>u along the face, y up, d out of the wall (negative is into it).</summary>
            public Vector3 P(float u, float y, float d) => o + a * u + Vector3.up * y + n * d;
        }

        static void FBox(Mb mb, in FaceFrame f, float u0, float u1, float y0, float y1, float d0, float d1, float bevel = 0f)
        {
            if (u1 - u0 < .001f || y1 - y0 < .001f || d1 - d0 < .001f) return;
            var c = f.P((u0 + u1) * .5f, (y0 + y1) * .5f, (d0 + d1) * .5f); var size = new Vector3(u1 - u0, y1 - y0, d1 - d0);
            if (bevel > 0f) mb.Bevel(c, size, f.rot, bevel); else mb.Box(c, size, f.rot);
        }

        /// <summary>Horizontal trim cut into runs of at most <paramref name="run"/> metres (the snow caps only take faces up to 1.6 m2).</summary>
        static void Course(Mb mb, in FaceFrame f, float u0, float u1, float y0, float y1, float d0, float d1, float bevel, float run = 4.5f)
        {
            int n = Mathf.Max(1, Mathf.CeilToInt((u1 - u0) / run));
            for (int i = 0; i < n; i++) FBox(mb, f, Mathf.Lerp(u0, u1, i / (float)n), Mathf.Lerp(u0, u1, (i + 1) / (float)n), y0, y1, d0, d1, bevel);
        }

        /// <summary>A wall slab in a face frame (u 0..len, y0..y1, d0..d1) with rectangular openings (u, y, w, h) cut through it.</summary>
        static void FaceWall(Mb mb, in FaceFrame f, float len, float y0, float y1, float d0, float d1, List<Rect> holes)
        {
            var cuts = new SortedSet<float> { 0f, len };
            foreach (var h in holes) { if (h.x > 0 && h.x < len) cuts.Add(h.x); if (h.xMax > 0 && h.xMax < len) cuts.Add(h.xMax); }
            var list = cuts.ToList();
            for (int i = 0; i + 1 < list.Count; i++)
            {
                float u0 = list[i], u1 = list[i + 1], um = (u0 + u1) * .5f;
                var spans = new List<(float a, float b)> { (y0, y1) };
                foreach (var h in holes.Where(h => um > h.x && um < h.xMax)) spans = CutSpans(spans, h.y, h.yMax);
                foreach (var (a, b) in spans) if (b - a > .01f) FBox(mb, f, u0, u1, a, b, d0, d1);
            }
        }

        static List<(float a, float b)> CutSpans(List<(float a, float b)> spans, float c0, float c1)
        {
            var next = new List<(float, float)>();
            foreach (var (a, b) in spans)
            {
                if (c1 <= a || c0 >= b) { next.Add((a, b)); continue; }
                if (c0 > a) next.Add((a, c0));
                if (c1 < b) next.Add((c1, b));
            }
            return next;
        }

        /// <summary>Rusticated courses: stone blocks standing <paramref name="proud"/> off the wall with a groove between rows, cut round openings.</summary>
        static void Courses(Mb mb, in FaceFrame f, float u0, float u1, float y0, float y1, List<Rect> holes, float course, float proud, float bevel, float gap = .05f)
        {
            for (float y = y0; y < y1 - .06f; y += course)
            {
                float ya = y + gap * .5f, yb = Mathf.Min(y + course, y1) - gap * .5f;
                var spans = new List<(float a, float b)> { (u0, u1) };
                foreach (var h in holes) if (h.yMax > ya && h.y < yb) spans = CutSpans(spans, h.x - .02f, h.xMax + .02f);
                foreach (var (a, b) in spans) if (b - a > .1f) Course(mb, f, a, b, ya, yb, 0f, proud, bevel, 6f);
            }
        }

        /// <summary>
        /// A crowning cornice whose top is at <paramref name="top"/>, scaled by <paramref name="s"/> (1 = 1.4 m from frieze to
        /// cyma, 0.72 m out). Extends past the face's start by each course's projection (see the frame note above).
        /// </summary>
        static void Cornice(Mb trim, Mb snowMb, in FaceFrame f, float u0, float u1, float top, float s, bool rich, bool frieze = true, float bevel = .02f, bool wrapStart = true)
        {
            float k = wrapStart ? 1f : 0f;
            float P(float d) => d * s;
            float W(float d) => d * s * k;
            if (frieze) FBox(trim, f, u0, u1, top - P(1.4f), top - P(.95f), 0f, P(.04f));
            Course(trim, f, u0 - W(.12f), u1, top - P(.95f), top - P(.85f), 0f, P(.12f), bevel);
            if (rich)
            {
                FBox(trim, f, u0 - W(.12f), u1, top - P(.85f), top - P(.72f), 0f, P(.1f));
                for (float u = u0 + P(.1f); u < u1 - P(.05f); u += P(.2f)) FBox(trim, f, u, u + P(.1f), top - P(.85f), top - P(.72f), P(.1f), P(.19f));
                FBox(trim, f, u0 - W(.2f), u1, top - P(.72f), top - P(.45f), 0f, P(.2f));
                for (float u = u0 + P(.35f); u < u1 - P(.2f); u += P(.8f))
                {
                    FBox(trim, f, u, u + P(.15f), top - P(.62f), top - P(.45f), P(.2f), P(.56f));   // modillion
                    FBox(trim, f, u, u + P(.15f), top - P(.72f), top - P(.62f), P(.2f), P(.32f));   // its scroll
                }
            }
            else Course(trim, f, u0 - W(.3f), u1, top - P(.72f), top - P(.45f), 0f, P(.3f), bevel);
            Course(trim, f, u0 - W(.65f), u1, top - P(.45f), top - P(.17f), 0f, P(.65f), bevel);      // corona
            Course(trim, f, u0 - W(.72f), u1, top - P(.17f), top, 0f, P(.72f), bevel * 2f);          // cyma
            if (snowMb != null) Course(snowMb, f, u0 - W(.7f), u1, top, top + .07f, P(.02f), P(.72f), 0f, 999f);
        }

        // ---------------------------------------------------------------- materials and builders

        static Material archBrickRed, archBrickBrown, archBrickBuff, archAshlar, archCastStone, archLimestone, archTerracotta, archIron, archCorniceIron, archRust, archSashBlack, archSashGreen, archDim, archTv, archFluoro,
            archBlind, archBlindLit, archAc, archShop;

        static void ArchitectureMaterials()
        {
            if (archBrickRed) return;
            // Flint PBR sets: brick, cast stone, honed limestone, rock-faced base, glazed terracotta, painted sheet iron.
            archBrickRed = FlintPbr("CityBrickRed", "Bricks002", new Color(.74f, .39f, .3f), .6f, 1.3f);
            archBrickBrown = FlintPbr("CityBrickBrown", "Bricks002", new Color(.44f, .29f, .23f), .6f, 1.3f);
            archBrickBuff = FlintPbr("CityBrickBuff", "Bricks002", new Color(.94f, .84f, .68f), .6f, 1.3f);
            archAshlar = FlintPbr("CityLimestoneAshlar", "Concrete035", new Color(.8f, .76f, .68f), .5f, 1f);
            archCastStone = FlintPbr("CastStone", "Concrete035", new Color(.82f, .78f, .7f), .5f, 1f);
            archLimestone = FlintPbr("HonedLimestone", "Marble012", new Color(.88f, .84f, .76f), .4f, .8f);
            archTerracotta = FlintPbr("Terracotta", "Terracotta001", new Color(.95f, .8f, .64f), .7f, 1f);
            archRust = FlintPbr("RusticatedBase", "Rock022", new Color(.66f, .62f, .56f), .45f, 1.1f);
            archIron = FlintPbr("FireEscapeIron", "Rust001", new Color(.13f, .12f, .115f), .6f, .8f);
            archCorniceIron = FlintPbr("CorniceIron", "SheetMetal002", new Color(.2f, .18f, .17f), .7f, .7f);
            archSashBlack = Mat("SashBlack", new Color(.07f, .07f, .075f), .45f);
            archSashGreen = Mat("SashGreen", new Color(.06f, .17f, .12f), .45f);
            archDim = Mat("WarmWindowDim", new Color(.7f, .5f, .35f), .9f, 0, null, null, new Color(.55f, .34f, .19f));
            archTv = Mat("WindowTv", new Color(.24f, .27f, .34f), .9f, 0, null, null, new Color(.22f, .28f, .48f));
            archFluoro = Mat("WindowFluorescent", new Color(.8f, .85f, .8f), .9f, 0, null, null, new Color(.68f, .76f, .7f));
            archBlind = Mat("BlindCream", new Color(.62f, .58f, .5f), .2f);
            archBlindLit = Mat("BlindLit", new Color(.85f, .7f, .5f), .2f, 0, null, null, new Color(.72f, .52f, .3f));
            archAc = Mat("AirConditioner", new Color(.7f, .7f, .66f), .35f, .3f);
            archShop = Mat("ShopDisplay", new Color(.5f, .45f, .38f), .6f, 0, null, null, new Color(.5f, .4f, .28f));
        }

        static Texture2D AssetDatabase_Load(string path) => UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(path) ?? throw new System.InvalidOperationException("Missing texture " + path);

        /// <summary>One building's facade builders (one renderer per material when emitted).</summary>
        sealed class Fx
        {
            public readonly Mb wall = new Mb(1.1f), trim = new Mb(1.2f), rust = new Mb(1.6f), frame = new Mb(1f), dark = new Mb(1f), lit = new Mb(1f), dim = new Mb(1f),
                tv = new Mb(1f), fluoro = new Mb(1f), blind = new Mb(1f), blindLit = new Mb(1f), ac = new Mb(1f), shop = new Mb(1f), gate = new Mb(3f), iron = new Mb(1f), snow = new Mb(2f);
            public int windows;

            public void Emit(Transform owner, string name, Material wallMat, Material trimMat, Material frameMat)
            {
                // Under its own group: the snow caps leave modelled facades alone (their ledges carry their own snow).
                var parent = Group(owner, FacadeGroup);
                foreach (var mb in new[] { wall, trim, rust, frame, dark, lit, dim, tv, fluoro, blind, blindLit, ac, shop, gate, iron, snow }) archTris += mb.Triangles;
                Merged(parent, name + " brick", wallMat, wall);
                Merged(parent, name + " stone trim", trimMat, trim);
                Merged(parent, name + " rusticated base", archRust, rust);
                Merged(parent, name + " sashes", frameMat, frame);
                Merged(parent, name + " dark panes", glassDark, dark, false);
                Merged(parent, name + " lit panes", warmWindow, lit, false);
                Merged(parent, name + " dim panes", archDim, dim, false);
                Merged(parent, name + " tv panes", archTv, tv, false);
                Merged(parent, name + " fluorescent panes", archFluoro, fluoro, false);
                Merged(parent, name + " blinds", archBlind, blind, false);
                Merged(parent, name + " lit blinds", archBlindLit, blindLit, false);
                Merged(parent, name + " air conditioners", archAc, ac);
                Merged(parent, name + " shop displays", archShop, shop, false);
                Merged(parent, name + " shutters", graffiti, gate);
                Merged(parent, name + " ironwork", WhitePartyBuilder.iron, iron);
                Merged(snowRoot, name + " ledge snow", WhitePartyBuilder.snow, snow, false);
            }
        }

        const string FacadeGroup = "Modelled facade";
        static int archTris;

        enum GroundKind { None, Shops, Base }

        sealed class FacadeStyle
        {
            public float floorH = 3.2f, winW = 1.1f, winH = 1.8f, sill = .85f, bay = 2.6f, wallD = .3f, cornice = 1f, lit = .32f, bevel = .015f, groundH = 4.4f;
            public int hood;            // 0 flat lintel, 1 keystone, 2 bracketed hood, 3 hoods with alternate pediments
            public bool quoins, piers, rich = true, frieze = true, fireEscape, architrave;
        }

        static FacadeStyle StyleFor(int kind, System.Random r)
        {
            // 0 red-brick tenement, 1 buff-brick pre-war apartment house with stone dressings, 2 dark-brick walk-up with
            // terracotta trim, 3 limestone-faced apartment house.
            switch (kind)
            {
                case 0: return new FacadeStyle { hood = r.NextDouble() < .5 ? 0 : 1, fireEscape = true, floorH = 3.2f, bay = 2.5f, cornice = .9f, quoins = r.NextDouble() < .3 };
                case 1: return new FacadeStyle { hood = r.NextDouble() < .5 ? 3 : 2, quoins = true, piers = r.NextDouble() < .6, architrave = true, floorH = 3.3f, bay = 2.8f, winW = 1.2f, winH = 1.95f, cornice = 1.15f };
                case 3: return new FacadeStyle { hood = 3, quoins = true, architrave = true, floorH = 3.35f, bay = 2.9f, winW = 1.25f, winH = 2f, cornice = 1.25f, lit = .45f };
                default: return new FacadeStyle { hood = 1, piers = true, fireEscape = r.NextDouble() < .5, floorH = 3.1f, bay = 2.4f, cornice = .95f };
            }
        }

        // Every building's footprint and height, so a face doesn't put windows where a neighbour stands against it.
        static List<(float x0, float z0, float x1, float z1, float h)> footprints;

        static List<(float x0, float z0, float x1, float z1, float h)> Footprints()
        {
            if (footprints != null) return footprints;
            footprints = CityBlocks.Select(b => (b.x0, b.z0, b.x1, b.z1, b.h)).ToList();
            foreach (var p in new[] { L.Bodega, L.Pizza, L.Laundromat, new L.Patch(L.BlvdFront, L.StreetFront, 22f, 30f) }) footprints.Add((p.minX, p.minZ, p.maxX, p.maxZ, ShopTop + .8f));
            foreach (var (x0, x1) in L.NorthRow) footprints.Add((x0, L.RowFront, x1, L.RowFront + HouseD, RoofY + .8f));
            foreach (var (x0, x1) in L.SouthRow) footprints.Add((x0, -L.RowFront - HouseD, x1, -L.RowFront, RoofY + .8f));
            footprints.Add((THx0, THz0, THx1, THz1, R + 1.2f));
            return footprints;
        }

        static bool Covered(Vector3 p)
        {
            foreach (var b in Footprints()) if (p.x > b.x0 - .05f && p.x < b.x1 + .05f && p.z > b.z0 - .05f && p.z < b.z1 + .05f && p.y < b.h) return true;
            return false;
        }

        /// <summary>
        /// One pre-war facade (a face frame in world space, <paramref name="len"/> long) from <paramref name="y0"/> to the top of its
        /// cornice at <paramref name="top"/>, with a ground storey of <paramref name="ground"/> kind when it has one.
        /// </summary>
        static void PrewarFace(Fx fx, in FaceFrame f, float len, float y0, float top, FacadeStyle st, GroundKind ground, System.Random r, Transform escapeRoot, bool cornice = true)
        {
            float cs = st.cornice, upper = ground == GroundKind.None ? y0 : y0 + st.groundH;
            float corniceFoot = top - (st.frieze ? 1.4f : .95f) * cs;
            if (ground != GroundKind.None) GroundStorey(fx, f, len, y0, upper, st, ground, r);

            // Upper floors: as many as fit under the cornice.
            int floors = 0;
            while (upper + floors * st.floorH + st.sill + st.winH + .4f <= corniceFoot - .1f) floors++;
            int cols = Mathf.Max(1, Mathf.FloorToInt((len - .9f) / st.bay));
            float spacing = len / cols;
            var holes = new List<Rect>();
            var openings = new List<(float u, float y, int col, int floor)>();
            if (len > 2.5f)
                for (int k = 0; k < floors; k++)
                    for (int i = 0; i < cols; i++)
                    {
                        float u = spacing * (i + .5f), y = upper + k * st.floorH + st.sill;
                        if (Covered(f.P(u, y, .6f)) || Covered(f.P(u, y + st.winH + .3f, .6f))) continue;
                        holes.Add(new Rect(u - st.winW * .5f, y, st.winW, st.winH));
                        openings.Add((u, y, i, k));
                    }
            FaceWall(fx.wall, f, len, upper, top - .2f * cs, -st.wallD, 0f, holes);
            foreach (var (u, y, i, k) in openings) Window(fx, f, u, y, st, r, i, k == floors - 1);

            // Belt course over the ground storey, a sill course under the top floor on tall fronts.
            if (ground != GroundKind.None)
            {
                Course(fx.trim, f, -.2f, len, upper - .3f, upper, 0f, .2f, st.bevel);
                FBox(fx.snow, f, -.18f, len, upper, upper + .04f, .01f, .19f);
                Course(fx.trim, f, -.12f, len, upper - .4f, upper - .3f, 0f, .12f, st.bevel);
            }
            if (floors >= 4)
            {
                float y = upper + (floors - 1) * st.floorH + st.sill - .14f;
                var spans = new List<(float a, float b)> { (-.08f, len) };
                foreach (var (u, _, _, k) in openings) if (k == floors - 1) spans = CutSpans(spans, u - st.winW * .5f - .1f, u + st.winW * .5f + .1f);
                foreach (var (a, b) in spans) if (b - a > .1f) Course(fx.trim, f, a, b, y, y + .12f, 0f, .08f, st.bevel);
            }
            // Quoins up both corners (long and short blocks), brick piers between pairs of bays.
            if (st.quoins)
                for (float y = upper; y < corniceFoot - .3f; y += .56f)
                {
                    bool longBlock = Mathf.RoundToInt((y - upper) / .56f) % 2 == 0;
                    float w = longBlock ? .9f : .55f, yb = Mathf.Min(y + .56f, corniceFoot) - .03f;
                    FBox(fx.trim, f, -.06f, w, y + .03f, yb, 0f, .06f, .012f);
                    FBox(fx.trim, f, len - w, len, y + .03f, yb, 0f, .06f, .012f);
                }
            if (st.piers && cols >= 4)
                for (int i = 2; i < cols - 1; i += 2)
                {
                    float u = spacing * i;
                    FBox(fx.wall, f, u - .24f, u + .24f, upper, corniceFoot, 0f, .08f);
                    FBox(fx.trim, f, u - .3f, u + .3f, corniceFoot - .3f, corniceFoot, 0f, .12f, st.bevel);   // capital
                }
            if (cornice) Cornice(fx.trim, fx.snow, f, 0f, len, top, cs, st.rich, st.frieze, .02f);   // off where a cornice already stands

            // Fire escapes over two bays, landing at each floor's sills.
            if (st.fireEscape && cols >= 3 && floors >= 2 && escapeRoot)
            {
                int c0 = cols / 2 - 1;
                float uc = spacing * (c0 + 1), w = spacing * 2f - .3f;
                FireEscape(escapeRoot, f.P(uc, 0f, 0f), f.n, w, upper + st.sill - .2f, upper + (floors - .5f) * st.floorH);
            }
        }

        /// <summary>A window in a face: sash frames and pane set back in the reveal, stone sill and head, sometimes blinds or an AC unit.</summary>
        static void Window(Fx fx, in FaceFrame f, float u, float y, FacadeStyle st, System.Random r, int col, bool topFloor)
        {
            float w = st.winW, h = st.winH, hw = w * .5f, b = st.bevel;
            float fd0 = -.2f, fd1 = -.12f, ft = .065f;
            FBox(fx.frame, f, u - hw, u - hw + ft, y, y + h, fd0, fd1);
            FBox(fx.frame, f, u + hw - ft, u + hw, y, y + h, fd0, fd1);
            FBox(fx.frame, f, u - hw, u + hw, y, y + ft, fd0, fd1);
            FBox(fx.frame, f, u - hw, u + hw, y + h - ft, y + h, fd0, fd1);
            FBox(fx.frame, f, u - hw, u + hw, y + h * .52f - .03f, y + h * .52f + .03f, fd0 - .02f, fd1 - .01f);   // meeting rail
            if (r.NextDouble() < .4) FBox(fx.frame, f, u - .02f, u + .02f, y + h * .52f, y + h, fd0, fd1 - .02f);  // upper sash muntin
            // The pane, at the back of the reveal.
            double roll = r.NextDouble();
            bool on = roll < st.lit;
            var pane = !on ? fx.dark : roll < st.lit * .55 ? fx.lit : roll < st.lit * .8 ? fx.dim : roll < st.lit * .92 ? fx.tv : fx.fluoro;
            FBox(pane, f, u - hw + .02f, u + hw - .02f, y + .02f, y + h - .02f, -.225f, -.215f);
            fx.windows++;
            // Blinds or curtains half down in some.
            if (r.NextDouble() < .3) FBox(on ? fx.blindLit : fx.blind, f, u - hw + .06f, u + hw - .06f, y + h * (.45f + (float)r.NextDouble() * .35f), y + h - .06f, -.21f, -.205f);
            else if (!topFloor && r.NextDouble() < .1)
            {
                FBox(fx.ac, f, u - .34f, u + .34f, y + .06f, y + .5f, -.26f, .3f, .02f);
                FBox(fx.snow, f, u - .32f, u + .32f, y + .5f, y + .55f, 0f, .28f);
                FBox(fx.iron, f, u - .3f, u + .3f, y - .14f, y - .1f, -.05f, .32f);   // its bracket
            }
            // Sill and head, each with its line of snow.
            FBox(fx.trim, f, u - hw - .12f, u + hw + .12f, y - .12f, y, -.06f, .08f, b);
            FBox(fx.snow, f, u - hw - .1f, u + hw + .1f, y, y + .04f, -.05f, .07f);
            if (st.architrave)
            {
                FBox(fx.trim, f, u - hw - .12f, u - hw, y, y + h, -.01f, .04f, b * .5f);
                FBox(fx.trim, f, u + hw, u + hw + .12f, y, y + h, -.01f, .04f, b * .5f);
            }
            switch (st.hood)
            {
                case 0:
                    FBox(fx.trim, f, u - hw - .14f, u + hw + .14f, y + h, y + h + .28f, -.02f, .05f, b);
                    FBox(fx.snow, f, u - hw - .12f, u + hw + .12f, y + h + .28f, y + h + .31f, -.01f, .05f);
                    break;
                case 1:
                    FBox(fx.trim, f, u - hw - .14f, u + hw + .14f, y + h, y + h + .26f, -.02f, .04f, b);
                    FBox(fx.trim, f, u - .12f, u + .12f, y + h - .08f, y + h + .36f, -.02f, .09f, b);
                    FBox(fx.snow, f, u - hw - .12f, u + hw + .12f, y + h + .26f, y + h + .29f, -.01f, .04f);
                    break;
                default:
                    FBox(fx.trim, f, u - hw - .14f, u + hw + .14f, y + h, y + h + .22f, -.01f, .05f, b);       // frieze
                    FBox(fx.trim, f, u - hw - .26f, u + hw + .26f, y + h + .22f, y + h + .34f, -.01f, .2f, b);  // cap
                    FBox(fx.snow, f, u - hw - .24f, u + hw + .24f, y + h + .34f, y + h + .38f, 0f, .19f);
                    foreach (int s in new[] { -1, 1 }) FBox(fx.trim, f, u + s * (hw + .12f) - .06f, u + s * (hw + .12f) + .06f, y + h - .28f, y + h + .22f, -.01f, .13f, b);
                    if (st.hood == 3 && col % 2 == 0) fx.trim.Gable(f.P(u, y + h + .34f, .09f), w + .6f, .42f, .18f, f.rot);
                    break;
            }
        }

        /// <summary>The ground storey: shopfronts between rusticated piers on a street, or a rusticated base with barred windows.</summary>
        static void GroundStorey(Fx fx, in FaceFrame f, float len, float y0, float y1, FacadeStyle st, GroundKind kind, System.Random r)
        {
            var holes = new List<Rect>();
            if (kind == GroundKind.Shops)
            {
                int bays = Mathf.Max(1, Mathf.RoundToInt(len / 6.5f)); float bw = len / bays;
                for (int i = 0; i < bays; i++)
                {
                    float a = i * bw + .7f, b = (i + 1) * bw - .7f;
                    if (b - a < 1.5f || Covered(f.P((a + b) * .5f, y0 + 1.5f, .6f))) continue;
                    var hole = new Rect(a, y0 + .4f, b - a, 2.95f); holes.Add(hole);
                    var transom = new Rect(a, y0 + 3.5f, b - a, .5f); holes.Add(transom);
                    double roll = r.NextDouble();
                    if (roll < .35)
                    {
                        FBox(fx.gate, f, a, b, hole.y, hole.yMax, -.12f, -.08f);                       // roll-down gate
                        FBox(fx.iron, f, a - .05f, b + .05f, hole.yMax - .02f, hole.yMax + .02f, -.12f, -.02f);
                    }
                    else
                    {
                        FBox(roll < .8 ? fx.shop : fx.dark, f, a + .05f, b - .05f, hole.y + .5f, hole.yMax - .05f, -.2f, -.19f);
                        FBox(fx.frame, f, a, b, hole.y, hole.y + .5f, -.2f, -.1f);                     // kick plate
                        FBox(fx.frame, f, a, b, hole.yMax - .06f, hole.yMax, -.2f, -.1f);
                        int mullions = Mathf.Max(1, Mathf.RoundToInt((b - a) / 1.5f));
                        for (int m = 0; m <= mullions; m++) { float u = Mathf.Lerp(a, b, m / (float)mullions); FBox(fx.frame, f, u - .04f, u + .04f, hole.y, hole.yMax, -.2f, -.1f); }
                    }
                    FBox(fx.dark, f, a + .04f, b - .04f, transom.y + .04f, transom.yMax - .04f, -.2f, -.19f);
                    FBox(fx.frame, f, a, b, transom.y, transom.y + .05f, -.2f, -.1f);
                }
            }
            else
            {
                int cols = Mathf.Max(1, Mathf.FloorToInt((len - .9f) / st.bay)); float spacing = len / cols;
                for (int i = 0; i < cols; i++)
                {
                    float u = spacing * (i + .5f);
                    if (Covered(f.P(u, y0 + 1.8f, .6f))) continue;
                    var hole = new Rect(u - st.winW * .5f, y0 + 1.3f, st.winW, 1.7f); holes.Add(hole);
                    FBox(fx.dark, f, hole.x + .02f, hole.xMax - .02f, hole.y, hole.yMax, -.2f, -.19f);
                    for (float bu = hole.x + .14f; bu < hole.xMax - .05f; bu += .16f) FBox(fx.iron, f, bu - .012f, bu + .012f, hole.y, hole.yMax, -.08f, -.05f);
                    FBox(fx.trim, f, hole.x - .1f, hole.xMax + .1f, hole.y - .1f, hole.y, -.05f, .1f, st.bevel);
                }
            }
            FaceWall(fx.rust, f, len, y0, y1 - .3f, -st.wallD, 0f, holes);
            Courses(fx.rust, f, 0f, len, y0 + .05f, y1 - .4f, holes, .5f, .045f, .012f);
            FBox(fx.rust, f, -.1f, len, y0, y0 + .4f, 0f, .1f, .015f);   // plinth
        }

        // ---------------------------------------------------------------- the four faces of a footprint

        /// <summary>The four faces of a footprint in order (south, east, north, west), each with its frame and length.</summary>
        static IEnumerable<(FaceFrame f, float len, int side)> FacesOf(float x0, float z0, float x1, float z1)
        {
            yield return (new FaceFrame(new Vector3(x0, 0, z0), Vector3.right), x1 - x0, 0);
            yield return (new FaceFrame(new Vector3(x1, 0, z0), Vector3.forward), z1 - z0, 1);
            yield return (new FaceFrame(new Vector3(x1, 0, z1), Vector3.left), x1 - x0, 2);
            yield return (new FaceFrame(new Vector3(x0, 0, z1), Vector3.back), z1 - z0, 3);
        }

        /// <summary>
        /// The city blocks: faces the play area can see are built as real facades (shopfronts on the street lines), the backs
        /// keep the old textured box. Returns, per block, which sides were built (so the body box is set in behind them).
        /// </summary>
        static bool[] DetailedSides(float x0, float z0, float x1, float z1, float h)
        {
            var sides = new bool[4];
            var centre = new Vector3((x0 + x1) * .5f, 0, (z0 + z1) * .5f);
            foreach (var (f, len, side) in FacesOf(x0, z0, x1, z1))
            {
                var mid = f.P(len * .5f, 0, 0);
                var toCentre = -new Vector3(mid.x, 0, mid.z).normalized;
                bool facing = Vector3.Dot(f.n, toCentre) > -.25f;
                sides[side] = facing && !Covered(f.P(len * .5f, h - 1f, .6f));
            }
            return sides;
        }

        static void CityFacades(Transform parent, int block, float x0, float z0, float x1, float z1, float h, int kind, bool[] sides)
        {
            ArchitectureMaterials();
            var r = new System.Random(9100 + block * 37);
            if (block % 4 == 3) kind = 3;   // every fourth block is a grander limestone house
            var st = StyleFor(kind, r);
            st.bevel = 0f;   // small trim this far off reads the same unchamfered (the cornices keep theirs): ~300k triangles saved
            st.lit = .4f;
            var fx = new Fx();
            var g = Group(parent, $"City block {block:00} facades");
            foreach (var (f, len, side) in FacesOf(x0, z0, x1, z1))
            {
                if (!sides[side]) { Cornice(fx.trim, fx.snow, f, 0f, len, h, st.cornice, false, false); continue; }
                var mid = f.P(len * .5f, 0, 0);
                bool street = (side == 0 || side == 2) ? Mathf.Abs(Mathf.Abs(mid.z) - L.StreetFront) < .6f : Mathf.Abs(Mathf.Abs(mid.x) - L.BlvdFront) < .6f;
                PrewarFace(fx, f, len, 0f, h, st, street ? GroundKind.Shops : GroundKind.Base, r, g);
            }
            var wallMat = kind == 0 ? archBrickRed : kind == 1 ? archBrickBuff : kind == 3 ? archAshlar : archBrickBrown;
            var trimMat = kind == 0 ? archCastStone : kind == 2 ? archTerracotta : archLimestone;
            fx.Emit(g, $"City block {block:00}", wallMat, trimMat, kind == 0 ? cream : kind == 2 ? archSashGreen : archSashBlack);
            archWindows += fx.windows;
        }

        static int archWindows;

        /// <summary>The walk-ups' upper floors (over the storefront level) as facades; the hidden faces build nothing.</summary>
        static void WalkupFacades(Transform root, string name, L.Patch p, Material upper)
        {
            ArchitectureMaterials();
            int kind = upper == facadeBrick ? 0 : upper == facadeStone ? 1 : 2;
            var r = new System.Random(name.Aggregate(17, (a, c) => a * 31 + c));
            var st = StyleFor(kind, r); st.floorH = 2.95f; st.cornice = .8f; st.fireEscape = false; st.groundH = 0f;
            var fx = new Fx();
            foreach (var (f, len, side) in FacesOf(p.minX, p.minZ, p.maxX, p.maxZ))
            {
                if (Covered(f.P(len * .5f, ShopTop - 1f, .6f))) { Cornice(fx.trim, null, f, 0f, len, ShopTop, st.cornice, false, false); continue; }
                PrewarFace(fx, f, len, ShopCeiling + .4f, ShopTop, st, GroundKind.None, r, null);
                Course(fx.trim, f, -.22f, len, ShopCeiling + .1f, ShopCeiling + .4f, 0f, .22f, st.bevel);   // belt over the shop
            }
            fx.Emit(root, name, kind == 0 ? archBrickRed : kind == 1 ? archBrickBuff : archBrickBrown, kind == 2 ? archTerracotta : kind == 1 ? archLimestone : archCastStone, kind == 0 ? cream : archSashBlack);
            archWindows += fx.windows;
        }
    }
}
#endif
