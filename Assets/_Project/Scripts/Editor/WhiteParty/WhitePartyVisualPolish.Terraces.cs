#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void GroundQuad(PropMesh mesh, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            if (Vector3.Cross(b - a, c - a).y < 0) { mesh.Triangle(a, c, b); mesh.Triangle(a, d, c); }
            else { mesh.Triangle(a, b, c); mesh.Triangle(a, c, d); }
        }

        static List<Vector3> RoundedLoop(Vector3 at, float width, float depth, float radius, float height)
        {
            var points = new List<Vector3>();
            for (int corner = 0; corner < 4; corner++)
            {
                float angle = corner * Mathf.PI * .5f;
                Vector3 c = V(corner == 0 || corner == 3 ? width * .5f - radius : -width * .5f + radius, height,
                    corner < 2 ? depth * .5f - radius : -depth * .5f + radius);
                for (int j = 0; j <= 6; j++)
                {
                    float a = angle + j * Mathf.PI / 12;
                    points.Add(at + c + V(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius));
                }
            }
            return points;
        }

        static void LoopSurface(PropMesh mesh, IList<Vector3> a, IList<Vector3> b, bool reverse = false)
        {
            for (int j = 0; j < a.Count; j++)
            {
                int k = (j + 1) % a.Count;
                if (reverse) { mesh.Triangle(a[j], b[k], b[j]); mesh.Triangle(a[j], a[k], b[k]); }
                else { mesh.Triangle(a[j], b[j], b[k]); mesh.Triangle(a[j], b[k], a[k]); }
            }
        }

        static void TerraceFurniture()
        {
            Replace("Hot tub", "Hot tub water", "Lounger", "Loungers", "Lounger snow", "Patio heater", "Heater flame");
            var teak = new PropMesh(); var liner = new PropMesh(); var metal = new PropMesh(); var dark = new PropMesh();
            var water = new PropMesh(); var fabric = new PropMesh(); var snow = new PropMesh(); var warm = new PropMesh();
            Vector3 tub = V(25.5f, L.TownhouseRoof, 27.4f);
            var outerLow = RoundedLoop(tub, 4.2f, 4.4f, .38f, .04f);
            var outerTop = RoundedLoop(tub, 4.2f, 4.4f, .38f, .8f);
            LoopSurface(teak, outerLow, outerTop);
            var rimOutside = RoundedLoop(tub, 4.22f, 4.42f, .4f, .85f);
            var rimInside = RoundedLoop(tub, 3.58f, 3.78f, .48f, .85f);
            for (int i = 0; i < rimOutside.Count; i++)
            {
                int j = (i + 1) % rimOutside.Count;
                GroundQuad(liner, rimOutside[i], rimOutside[j], rimInside[j], rimInside[i]);
            }
            var innerLow = RoundedLoop(tub, 3.18f, 3.38f, .52f, .25f);
            LoopSurface(liner, innerLow, rimInside, true);
            liner.SoftBox(tub + Vector3.up * .24f, V(3.2f, .1f, 3.4f), .3f);
            var surface = RoundedLoop(tub, 3.47f, 3.67f, .48f, .69f);
            for (int i = 0; i < surface.Count; i++)
                water.Triangle(tub + Vector3.up * .69f, surface[(i + 1) % surface.Count], surface[i]);
            // Vertical cedar joints and stainless reveal bands follow the rounded shell, not a square block.
            for (int side = 0; side < 4; side++)
            {
                Quaternion q = Quaternion.Euler(0, side * 90, 0); float width = side % 2 == 0 ? 3.45f : 3.65f;
                for (float x = -width * .5f; x <= width * .5f; x += .14f)
                {
                    float z = side % 2 == 0 ? 2.205f : 2.105f;
                    dark.Rod(tub + q * V(x, .09f, z), tub + q * V(x, .77f, z), .004f, .004f, 4);
                }
            }
            foreach (float y in new[] { .11f, .74f })
            {
                var band = RoundedLoop(tub, 4.215f, 4.415f, .39f, y); band.Add(band[0]);
                metal.Tube(band, band.Select(_ => .012f).ToArray(), 5, false);
            }
            foreach (int side in new[] { -1, 1 })
            {
                for (int j = 0; j < 4; j++)
                {
                    Vector3 jet = tub + V(side * 1.78f, .55f, -.95f + j * .63f);
                    metal.Ring(jet, Vector3.right * -side, .045f, .009f, 12, 5);
                    dark.Rod(jet, jet + Vector3.right * -side * .015f, .031f, .031f, 12);
                }
                liner.SoftBox(tub + V(0, .44f, side * 1.39f), V(2.6f, .24f, .35f), .1f);
            }
            dark.SoftBox(tub + V(1.6f, .86f, -1.5f), V(.27f, .025f, .14f), .016f);
            warm.SoftBox(tub + V(1.6f, .875f, -1.5f), V(.12f, .005f, .065f), .004f);
            // Raised loungers: actual feet, side frames, cross slats, separate cushions, a tilted back and a pillow.
            for (int i = 0; i < 3; i++) LoungerModel(V(31 + i * 2, L.TownhouseRoof, 28.4f), teak, metal, fabric, snow, true);
            foreach (float x in new[] { 23.6f, 25f }) LoungerModel(V(x, .14f, 50.35f), teak, metal, fabric, snow, false);
            foreach (var at in new[] { V(29, L.TownhouseRoof, 24), V(38.5f, L.TownhouseRoof, 26), V(33, L.TownhouseRoof, 16) })
            {
                metal.Lathe(at, new[] { P(0, 0), P(.145f, 0), P(.145f, .07f), P(.13f, .12f), P(.125f, .48f), P(.07f, .56f), P(.045f, .66f), P(.045f, 1.52f), P(.15f, 1.58f) }, 18);
                dark.Rod(at + Vector3.up * 1.57f, at + Vector3.up * 1.99f, .025f, .025f, 10);
                for (int j = 0; j < 10; j++)
                {
                    float a = j * Mathf.PI * .2f;
                    metal.Rod(at + V(Mathf.Cos(a) * .16f, 1.57f, Mathf.Sin(a) * .16f), at + V(Mathf.Cos(a) * .16f, 2.01f, Mathf.Sin(a) * .16f), .006f, .006f, 5);
                }
                foreach (float y in new[] { 1.6f, 1.8f, 1.99f }) metal.Ring(at + Vector3.up * y, Vector3.up, .16f, .007f, 18, 5);
                warm.Lathe(at, new[] { P(.111f, 1.62f), P(.111f, 1.95f) }, 18);
                metal.Lathe(at, new[] { P(.4f, 2.04f), P(.41f, 2.07f), P(.21f, 2.14f), P(.04f, 2.16f), P(0, 2.16f) }, 26);
                dark.Rod(at + V(0, .4f, -.128f), at + V(0, .4f, -.147f), .024f, .024f, 12);
            }
            Emit("Terrace_cedar_cladding_and_lounger_frames", teak, Mat("OutdoorTeak", new Color(.55f, .36f, .19f), .35f, 0, null, Original("Teak")));
            Emit("Terrace_hot_tub_moulded_basin", liner, Mat("SpaIvory", new Color(.74f, .8f, .77f), .72f));
            Emit("Terrace_brushed_metal_and_heater_cages", metal, Mat("OutdoorBrushedSteel", new Color(.44f, .49f, .5f), .52f, .55f));
            Emit("Terrace_reveals_and_controls", dark, Mat("OutdoorRecess", new Color(.04f, .055f, .058f), .28f));
            Emit("Terrace_calm_turquoise_water", water, Mat("SpaWater", new Color(.055f, .28f, .3f, .9f), .96f, 0, new Color(.015f, .085f, .12f)), false);
            Emit("Terrace_lounger_cushions", fabric, Mat("OutdoorCushions", new Color(.82f, .81f, .74f), .22f));
            var drift = Mat("WindblownPatioSnow", new Color(.91f, .94f, 1), .14f, 0, null, Original("Snow"));
            drift.SetFloat("_BumpScale", .12f);
            Emit("Terrace_lounger_snow", snow, drift);
            Emit("Terrace_heater_burners_and_spa_display", warm, Mat("HeaterAmber", new Color(1, .53f, .2f), .4f, 0, new Color(1.7f, .65f, .14f)), false);
            report.Add("Roof terrace and pool house: hollow cedar-clad spa, moulded rim and jets, framed cushioned loungers, and caged patio heaters.");
        }

        static void LoungerModel(Vector3 at, PropMesh teak, PropMesh metal, PropMesh fabric, PropMesh snow, bool snowed)
        {
            foreach (int side in new[] { -1, 1 })
            {
                teak.SoftBox(at + V(side * .32f, .32f, -.1f), V(.055f, .1f, 1.8f), .012f);
                foreach (float z in new[] { -.72f, .64f }) metal.Rod(at + V(side * .31f, .035f, z), at + V(side * .28f, .34f, z), .02f, .02f, 8);
                metal.Rod(at + V(side * .3f, .33f, .6f), at + V(side * .3f, .76f, .91f), .018f, .018f, 7);
            }
            for (int j = 0; j < 12; j++) teak.SoftBox(at + V(0, .345f, -.92f + j * .145f), V(.63f, .035f, .115f), .005f);
            fabric.SoftBox(at + V(0, .405f, -.21f), V(.61f, .09f, 1.39f), .035f);
            fabric.SoftBox(at + V(0, .61f, .7f), V(.61f, .1f, .65f), .035f, Quaternion.Euler(-50, 0, 0));
            fabric.SoftBox(at + V(0, .84f, .85f), V(.48f, .085f, .21f), .04f, Quaternion.Euler(-50, 0, 0));
            if (snowed)
            {
                snow.Ellipsoid(at + V(-.025f, .457f, -.62f), V(.27f, .015f, .3f), 6, 18);
                snow.Ellipsoid(at + V(.08f, .454f, -.35f), V(.16f, .012f, .2f), 6, 16);
            }
        }

        static void GardenEntertaining()
        {
            Replace("Fire pit", "Embers", "Party tables", "Marquee canvas", "Marquee snow");
            var stone = new PropMesh(); var logs = new PropMesh(); var coals = new PropMesh(); var flame = new PropMesh();
            var cloth = new PropMesh(); var seams = new PropMesh(); var snow = new PropMesh(); var candles = new PropMesh();
            foreach (var p in new[] { V(46.5f, .14f, 38.5f), V(28, .14f, 44.5f) })
            {
                stone.Lathe(p, new[] { P(.68f, 0), P(.75f, .055f), P(.75f, .38f), P(.72f, .45f), P(.61f, .45f), P(.575f, .35f), P(.52f, .16f), P(0, .16f) }, 28);
                for (int i = 0; i < 5; i++)
                {
                    Quaternion q = Quaternion.Euler(0, i * 72, 0);
                    logs.Rod(p + q * V(-.38f, .26f, -.16f), p + q * V(.33f, .3f, .12f), .075f, .065f, 10);
                    var f = p + q * V(.12f, .31f, .13f);
                    flame.Tube(new[] { f, f + V(-.025f, .13f, .015f), f + V(.04f, .29f, -.015f), f + V(.005f, .48f, .025f) }, new[] { .058f, .075f, .041f, .002f }, 9);
                }
                for (int j = 0; j < 24; j++)
                {
                    float a = j * 2.39996f, r = .47f * Mathf.Sqrt((j + .5f) / 24);
                    coals.Ellipsoid(p + V(Mathf.Cos(a) * r, .215f, Mathf.Sin(a) * r), V(.045f, .025f, .035f), 4, 7);
                }
                for (int j = 0; j < 12; j++)
                {
                    float a = j * Mathf.PI / 6;
                    seams.Rod(p + V(Mathf.Cos(a) * .751f, .1f, Mathf.Sin(a) * .751f), p + V(Mathf.Cos(a) * .751f, .36f, Mathf.Sin(a) * .751f), .004f, .004f, 4);
                }
            }
            // Correct triangular canopy panels replace the overlapping rectangular roof slabs.
            Vector3 peak = V(26.75f, 4.54f, 35.5f);
            var corners = new[] { V(23.5f, 3.14f, 32), V(30, 3.14f, 32), V(30, 3.14f, 39), V(23.5f, 3.14f, 39) };
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = corners[i], b = corners[(i + 1) % 4];
                cloth.Triangle(a, peak, b, true); seams.Rod(a, peak, .011f, .008f, 6);
                int scallops = Mathf.RoundToInt(Vector3.Distance(a, b) / .45f);
                for (int j = 0; j < scallops; j++)
                {
                    Vector3 l = Vector3.Lerp(a, b, j / (float)scallops), r = Vector3.Lerp(a, b, (j + 1f) / scallops);
                    Vector3 mid = (l + r) * .5f;
                    cloth.Triangle(l, l - Vector3.up * .23f, mid - Vector3.up * .31f, true);
                    cloth.Triangle(l, mid - Vector3.up * .31f, r, true);
                    cloth.Triangle(r, mid - Vector3.up * .31f, r - Vector3.up * .23f, true);
                }
                if (i % 2 == 0) snow.Triangle(Vector3.Lerp(peak, a, .18f) + Vector3.up * .014f, peak + Vector3.up * .014f, Vector3.Lerp(peak, b, .56f) + Vector3.up * .014f, true);
            }
            for (int j = 0; j < 48; j++)
            {
                float z0 = 32 + j * 7f / 48, z1 = 32 + (j + 1) * 7f / 48;
                float x0 = 23.5f + Mathf.Sin(j * Mathf.PI / 2) * .025f, x1 = 23.5f + Mathf.Sin((j + 1) * Mathf.PI / 2) * .025f;
                Vector3 a = V(x0, .14f, z0), b = V(x1, .14f, z1), c = V(x1, 2.91f, z1), d = V(x0, 2.91f, z0);
                cloth.Triangle(a, b, c, true); cloth.Triangle(a, c, d, true);
            }
            foreach (var p in new[] { V(25.5f, .14f, 34), V(28, .14f, 34.4f), V(26.75f, .14f, 37) })
            {
                cloth.Lathe(p, new[] { P(.48f, .015f), P(.5f, .05f), P(.33f, .15f), P(.19f, .42f), P(.27f, .64f), P(.6f, .75f), P(.62f, .79f), P(0, .79f) }, 28);
                seams.Lathe(p, new[] { P(0, .8f), P(.065f, .8f), P(.065f, .82f), P(.052f, .825f), P(.052f, .96f) }, 18);
                candles.Ellipsoid(p + Vector3.up * .91f, V(.036f, .055f, .036f), 6, 12);
            }
            Emit("Garden_open_stone_fire_bowls", stone, Mat("HewnFirepitStone", new Color(.35f, .33f, .29f), .2f, 0, null, Original("Concrete")));
            Emit("Garden_charred_logs", logs, Mat("CharredWood", new Color(.045f, .029f, .018f), .1f, 0, null, Original("Bark")));
            Emit("Garden_glowing_coals", coals, Mat("GlowingCoals", new Color(.62f, .12f, .02f), .4f, 0, new Color(1.4f, .18f, .02f)), false);
            Emit("Garden_small_flame_tongues", flame, Mat("FireAmber", new Color(1, .46f, .09f, .62f), .4f, 0, new Color(2.1f, .7f, .09f)), false);
            Emit("Garden_seamed_canopy_and_tablecloths", cloth, Mat("IvoryCanvas", new Color(.86f, .84f, .76f), .14f));
            Emit("Garden_canopy_piping_and_candle_holders", seams, Mat("CanvasPiping", new Color(.64f, .6f, .49f), .34f, .15f));
            Emit("Garden_canopy_snow", snow, Original("Snow"));
            Emit("Garden_table_candle_glass", candles, Mat("CandleLantern", new Color(1, .79f, .42f), .65f, 0, new Color(.8f, .47f, .17f)), false);
            report.Add("Winter garden: open stone fire bowls with logs and coals, a correctly panelled marquee with scalloped valance, and fitted cocktail-table covers.");
        }
    }
}
#endif
