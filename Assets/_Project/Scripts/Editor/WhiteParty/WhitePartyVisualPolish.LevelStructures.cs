#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void LevelIColumn(PropMesh mesh, PropMesh fittings, Vector3 centre, float height, float width)
        {
            float flange = width * .13f;
            foreach (int side in new[] { -1, 1 }) mesh.SoftBox(centre + V(0, 0, side * (width - flange) * .5f), V(width, height, flange), .007f);
            mesh.SoftBox(centre, V(flange, height, width - flange * 2), .006f);
            foreach (int end in new[] { -1, 1 })
            {
                Vector3 plate = centre + Vector3.up * (end * (height * .5f - .045f));
                fittings.SoftBox(plate, V(width + .17f, .07f, width + .17f), .012f);
                foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
                    fittings.Rod(plate + V(x * (width * .5f + .04f), .03f, z * (width * .5f + .04f)), plate + V(x * (width * .5f + .04f), .066f, z * (width * .5f + .04f)), .023f, .023f, 6);
            }
            for (float y = -height * .5f + .35f; y < height * .5f - .2f; y += .55f)
                foreach (int side in new[] { -1, 1 }) foreach (int x in new[] { -1, 1 })
                    fittings.Ellipsoid(centre + V(x * width * .3f, y, side * (width * .5f + .004f)), V(.013f, .013f, .008f), 4, 6);
        }

        static void LevelGirder(PropMesh mesh, Vector3 a, Vector3 b, float width = .35f, float height = .36f)
        {
            Quaternion q = Quaternion.LookRotation((b - a).normalized); Vector3 c = (a + b) * .5f; float len = Vector3.Distance(a, b);
            foreach (int side in new[] { -1, 1 }) mesh.SoftBox(c + Vector3.up * (side * height * .44f), V(width, height * .12f, len), .006f, q);
            mesh.SoftBox(c, V(width * .12f, height * .8f, len), .006f, q);
        }

        static void LevelConstruction()
        {
            Replace("Steel frame", "Scaffold");
            var primer = new PropMesh(); var fittings = new PropMesh(); var scaffold = new PropMesh(); var timber = new PropMesh(); var caps = new PropMesh();
            for (float x = -58; x <= -39.9f; x += 6) for (float z = -68; z <= -51.9f; z += 8)
                LevelIColumn(primer, fittings, V(x, 4.27f, z), 8.26f, .4f);
            foreach (float y in new[] { 4f, 8.35f })
            {
                foreach (float z in new[] { -68f, -60f, -52f }) LevelGirder(primer, V(-58.2f, y, z), V(-39.8f, y, z), .42f, .4f);
                foreach (float x in new[] { -58f, -52f, -46f, -40f }) LevelGirder(primer, V(x, y, -68.2f), V(x, y, -51.8f), .36f, .4f);
            }
            // Beam-end connection plates and visible hex-head fasteners.
            for (float x = -58; x <= -39.9f; x += 6) foreach (float z in new[] { -68f, -52f }) foreach (float y in new[] { 4f, 8.35f })
            {
                fittings.SoftBox(V(x, y, z + .22f), V(.55f, .55f, .025f), .008f);
                foreach (float dx in new[] { -.16f, .16f }) foreach (float dy in new[] { -.16f, .16f })
                    fittings.Rod(V(x + dx, y + dy, z + .235f), V(x + dx, y + dy, z + .26f), .024f, .024f, 6);
            }
            foreach (float z in new[] { -57.71f, -56.29f })
            {
                for (float x = -37; x < -29; x += 2)
                {
                    scaffold.Rod(V(x, .14f, z), V(x, 5.3f, z), .039f, .039f, 10);
                    fittings.SoftBox(V(x, .17f, z), V(.25f, .065f, .25f), .012f);
                    foreach (float y in new[] { .5f, 2.1f, 4.15f })
                    {
                        scaffold.Rod(V(x, y, z), V(Mathf.Min(x + 2, -29), y, z), .027f, .027f, 8);
                        fittings.Ring(V(x, y, z), Vector3.up, .048f, .012f, 10, 5);
                    }
                    if (x < -31) scaffold.Rod(V(x, .5f, z), V(x + 2, 3.9f, z), .024f, .024f, 8);
                }
            }
            int panels = 0;
            foreach (var r in Replace("Site hoarding"))
            {
                var b = r.bounds; bool alongX = b.size.x > b.size.z;
                Vector3 along = alongX ? Vector3.right : Vector3.forward, n = Vector3.Cross(Vector3.up, along);
                float length = alongX ? b.size.x : b.size.z;
                Quaternion q = Quaternion.LookRotation(n); int count = Mathf.CeilToInt(length / 1.22f); float w = length / count;
                for (int i = 0; i < count; i++)
                {
                    Vector3 c = b.center + along * (-length * .5f + (i + .5f) * w);
                    timber.SoftBox(c, V(w - .01f, 2.43f, .052f), .006f, q);
                    for (int nail = 0; nail < 4; nail++)
                        fittings.Rod(c + along * (w * .5f - .055f) + Vector3.up * (-.94f + nail * .62f) + n * .03f,
                            c + along * (w * .5f - .055f) + Vector3.up * (-.94f + nail * .62f) + n * .038f, .01f, .01f, 6);
                    panels++;
                }
                for (float u = 0; u < length; u += 2.44f)
                    timber.SoftBox(b.center + along * (u - length * .5f) - n * .075f, V(.09f, 2.48f, .1f), .009f, q);
                caps.SoftBox(b.center + Vector3.up * 1.245f, V(length + .06f, .06f, .15f), .01f, q);
            }
            Emit("LP_Construction_I_section_frame", primer, Mat("FrameRedOxide", new Color(.31f, .09f, .055f), .32f, .5f));
            Emit("LP_Construction_plates_rivets_and_couplers", fittings, Mat("SiteFittings", new Color(.27f, .3f, .29f), .38f, .65f));
            Emit("LP_Construction_scaffold_tubes", scaffold, Original("Steel"));
            Emit("LP_Construction_jointed_plywood_hoarding", timber, Mat("SitePlywoodGrain", new Color(.56f, .43f, .26f), .2f, 0, null, Original("Teak")));
            Emit("LP_Construction_hoarding_cap", caps, Original("Steel"));
            report.Add($"Construction: I-section columns/girders, bolted connections and baseplates, cross-braced scaffold tubes and {panels} separate plywood hoarding panels with grain and nail heads.");
        }

        static void LevelSubway()
        {
            Replace("Columns and steel", "Booth body", "Booth glass");
            var columns = new PropMesh(); var fittings = new PropMesh(); int count = 0;
            foreach (var c in Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None))
            {
                if (c.name != "Platform column" && c.name != "Track column" && c.name != "Tunnel column") continue;
                var b = c.bounds; LevelIColumn(columns, fittings, b.center, b.size.y, b.size.x); count++;
            }
            foreach (int station in new[] { -1, 1 }) foreach (int side in new[] { -1, 1 })
                LevelGirder(columns, V(station * (L.BridgeX + side * .93f), L.BridgeDeck - .3f, -L.Trench), V(station * (L.BridgeX + side * .93f), L.BridgeDeck - .3f, L.Trench), .25f, .22f);
            Emit("LP_Subway_riveted_I_columns", columns, Mat("StationColumnEnamel", new Color(.075f, .17f, .12f), .33f, .45f));
            Emit("LP_Subway_column_baseplates_and_rivets", fittings, Mat("StationIronFittings", new Color(.2f, .25f, .21f), .38f, .6f));
            var tactile = new PropMesh();
            foreach (int station in new[] { -1, 1 }) foreach (int side in new[] { -1, 1 })
                for (float x = L.StationInner; x < L.StationOuter; x += .26f) foreach (float offset in new[] { .16f, .42f })
                    tactile.Ellipsoid(V(station * x, L.PlatformY + .011f, side * (L.Trench + offset)), V(.032f, .008f, .032f), 3, 7);
            Emit("LP_Subway_tactile_warning_domes", tactile, sources.First(r => r.name == "Platform edge strips").sharedMaterial, false);

            var housings = new PropMesh(); var diffusers = new PropMesh();
            foreach (var r in Replace("Fluorescent tubes"))
            {
                var verts = r.GetComponent<MeshFilter>().sharedMesh.vertices;
                if (verts.Length % 24 != 0) throw new InvalidOperationException("Unexpected original fluorescent mesh layout.");
                for (int first = 0; first < verts.Length; first += 24)
                {
                    var b = new Bounds(r.transform.TransformPoint(verts[first]), Vector3.zero);
                    for (int i = 1; i < 24; i++) b.Encapsulate(r.transform.TransformPoint(verts[first + i]));
                    housings.SoftBox(b.center + Vector3.up * .055f, b.size + V(.075f, .055f, .075f), .018f);
                    diffusers.SoftBox(b.center - Vector3.up * .014f, b.size, .015f);
                }
            }
            Emit("LP_Subway_enclosed_fluorescent_housings", housings, Mat("StationFixtureSteel", new Color(.22f, .24f, .23f), .4f, .5f));
            Emit("LP_Subway_fluorescent_diffusers", diffusers, Mat("StationDiffuser", new Color(.79f, .86f, .83f), .5f, 0, new Color(1.2f, 1.35f, 1.25f)), false);

            var body = new PropMesh(); var glass = new PropMesh(); var steel = new PropMesh(); var dark = new PropMesh(); var tray = new PropMesh();
            foreach (var old in sources.Where(r => r.name == "Booth body"))
            {
                var t = old.transform.parent;
                LevelBox(body, t, V(0, .52f, 0), V(1.9f, 1.04f, 1.3f), .035f);
                LevelBox(body, t, V(0, 2.25f, 0), V(1.96f, .25f, 1.36f), .025f);
                foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
                    LevelBox(steel, t, V(x * .91f, 1.58f, z * .6f), V(.055f, 1.13f, .055f), .009f);
                foreach (int side in new[] { -1, 1 })
                {
                    LevelBox(glass, t, V(side * .92f, 1.57f, 0), V(.012f, 1.02f, 1.16f), .004f);
                    LevelBox(glass, t, V(0, 1.57f, side * .61f), V(1.76f, 1.02f, .012f), .004f);
                }
                LevelBox(steel, t, V(0, 1.06f, .66f), V(1.89f, .075f, .26f), .014f);
                LevelBox(dark, t, V(0, 1.23f, .627f), V(.33f, .29f, .018f), .018f);
                tray.Lathe(LevelAt(t, .42f, 1.1f, .69f), new[] { P(.1f, 0), P(.13f, .025f), P(.1f, .04f), P(.06f, .01f) }, 14);
                for (int slit = 0; slit < 7; slit++) LevelBox(steel, t, V(-.11f + slit * .036f, 1.25f, .641f), V(.009f, .19f, .012f), .003f);
                LevelBox(body, t, V(0, .52f, .674f), V(1.67f, .77f, .035f), .018f);
                LevelBox(dark, t, V(-.55f, .72f, .7f), V(.38f, .15f, .008f), .006f);
                Sign("EXACT CHANGE", LevelAt(t, -.55f, .72f, .707f), t.forward, .008f, new Color(.83f, .8f, .63f));
            }
            Emit("LP_Subway_token_booth_panels", body, Mat("BoothOliveEnamel", new Color(.22f, .28f, .22f), .42f, .35f));
            Emit("LP_Subway_token_booth_individual_glazing", glass, Mat("BoothClearGlass", new Color(.55f, .69f, .65f, .18f), .85f), false);
            Emit("LP_Subway_token_booth_frames_and_intercom", steel, Original("Steel")); Emit("LP_Subway_token_booth_recesses", dark, Original("Black"));
            Emit("LP_Subway_token_booth_coin_trays", tray, Original("Chrome"));
            LevelPlatformPosters();
            report.Add($"Subway: {count} actual I-section columns with rivets/baseplates, footbridge girders, tactile platform domes, enclosed lighting and individually glazed booths with coin trays/intercoms.");
        }

        static void LevelPlatformPosters()
        {
            Replace("Platform ads");
            var frames = new PropMesh(); var ivory = new PropMesh(); var navy = new PropMesh(); var burgundy = new PropMesh();
            var ink = new PropMesh(); var gold = new PropMesh(); int index = 0;
            foreach (int station in new[] { -1, 1 }) foreach (int side in new[] { -1, 1 })
                for (float x = L.StationInner + 8.5f; x < L.StationOuter - 4; x += 9)
                {
                    Vector3 c = V(station * x, L.PlatformY + 1.75f, side * (L.StationWall - .03f));
                    Vector3 outward = Vector3.back * side; Quaternion q = Quaternion.LookRotation(-outward);
                    Vector3 At(float u, float y, float d) => c + q * V(u, y, -d);
                    frames.SoftBox(c, V(2.68f, 1.58f, .07f), .022f, q);
                    int variant = index++ % 3; var paper = variant == 0 ? ivory : variant == 1 ? navy : burgundy;
                    paper.SoftBox(At(0, 0, .041f), V(2.54f, 1.44f, .012f), .003f, q);
                    Color pale = new Color(.86f, .84f, .7f), dark = new Color(.12f, .17f, .17f);
                    if (variant == 0)
                    {
                        Sign("ST. NICK PARK", At(-.1f, .45f, .052f), outward, .025f, dark);
                        Sign("WINTER NIGHTS", At(-.1f, .16f, .052f), outward, .033f, dark);
                        Sign("SKATE  /  EXPLORE  /  STAY WARM", At(0, -.57f, .052f), outward, .0105f, dark);
                        for (int building = 0; building < 12; building++)
                        {
                            float height = .14f + (building * 7 % 5) * .055f;
                            ink.SoftBox(At(-1.09f + building * .195f, -.42f + height * .5f, .052f), V(.16f, height, .008f), .002f, q);
                        }
                        gold.SoftBox(At(0, -.46f, .053f), V(2.28f, .025f, .007f), .002f, q);
                    }
                    else if (variant == 1)
                    {
                        Sign("KEEP NEW YORK", At(0, .4f, .053f), outward, .025f, pale);
                        Sign("MOVING", At(0, .02f, .053f), outward, .055f, pale);
                        Sign("D  /  UPTOWN & DOWNTOWN", At(0, -.52f, .053f), outward, .014f, pale);
                        gold.SoftBox(At(0, -.3f, .053f), V(2.17f, .032f, .007f), .002f, q);
                    }
                    else
                    {
                        Sign("THE WHITE PARTY", At(0, .37f, .053f), outward, .032f, pale);
                        Sign("UPTOWN  /  TONIGHT", At(0, -.02f, .053f), outward, .022f, pale);
                        Sign("A NIGHT TO REMEMBER", At(0, -.52f, .053f), outward, .013f, pale);
                        foreach (float y in new[] { -.3f, .58f }) gold.SoftBox(At(0, y, .053f), V(2.13f, .018f, .006f), .002f, q);
                    }
                }
            Emit("LP_Subway_poster_recessed_frames", frames, Original("Steel"));
            Emit("LP_Subway_poster_ivory_stock", ivory, Mat("PosterIvory", new Color(.72f, .7f, .58f), .18f));
            Emit("LP_Subway_poster_navy_stock", navy, Mat("PosterNavy", new Color(.04f, .115f, .17f), .18f));
            Emit("LP_Subway_poster_burgundy_stock", burgundy, Mat("PosterBurgundy", new Color(.25f, .055f, .05f), .18f));
            Emit("LP_Subway_poster_skyline_ink", ink, Mat("PosterInk", new Color(.075f, .12f, .12f), .16f));
            Emit("LP_Subway_poster_gold_rules", gold, Mat("PosterOchre", new Color(.66f, .43f, .13f), .18f));
            report.Add($"{index} framed subway posters: three readable, locally themed print designs replace the repeated UI-like billboard texture.");
        }

        static void LevelInteriorFixtures()
        {
            Replace("Chandelier", "Chandelier crystals", "Balloons", "Gold balloons", "Balloon strings");
            var brass = new PropMesh(); var crystal = new PropMesh(); var white = new PropMesh(); var gold = new PropMesh(); var strings = new PropMesh();
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Models/Mansion/StaticMeshes/Props_Int/SM_Prop_Light_Chandelier_1.FBX");
            if (!asset) throw new InvalidOperationException("Missing authored chandelier model.");
            var filters = asset.GetComponentsInChildren<MeshFilter>(true);
            Bounds bounds = new Bounds(); bool hasBounds = false;
            foreach (var f in filters) foreach (var v in f.sharedMesh.vertices)
            {
                Vector3 p = asset.transform.worldToLocalMatrix.MultiplyPoint3x4(f.transform.localToWorldMatrix.MultiplyPoint3x4(v));
                if (!hasBounds) { bounds = new Bounds(p, Vector3.zero); hasBounds = true; } else bounds.Encapsulate(p);
            }
            if (!hasBounds) throw new InvalidOperationException("Authored chandelier has no mesh.");
            float scale = Mathf.Min(1.3f / Mathf.Max(bounds.size.x, bounds.size.z), 1.15f / bounds.size.y);
            foreach (var at in new[] { V(34.5f, 4.99f, 18.5f), V(34.5f, 4.99f, 27) })
            {
                Matrix4x4 placement = Matrix4x4.TRS(at, Quaternion.identity, Vector3.one * scale) * Matrix4x4.Translate(-V(bounds.center.x, bounds.max.y, bounds.center.z));
                foreach (var f in filters)
                {
                    var r = f.GetComponent<MeshRenderer>();
                    for (int sub = 0; sub < f.sharedMesh.subMeshCount; sub++)
                    {
                        string name = r && sub < r.sharedMaterials.Length && r.sharedMaterials[sub] ? r.sharedMaterials[sub].name.ToLowerInvariant() : "";
                        (name.Contains("glass") || name.Contains("crystal") ? crystal : brass).Append(f.sharedMesh, sub, placement * asset.transform.worldToLocalMatrix * f.transform.localToWorldMatrix);
                    }
                }
                for (int pendant = 0; pendant < 16; pendant++)
                {
                    float a = pendant * Mathf.PI / 8; Vector3 p = at + V(Mathf.Cos(a) * .43f, -.75f, Mathf.Sin(a) * .43f);
                    crystal.Ellipsoid(p, V(.022f, .07f, .022f), 5, 8);
                    brass.Rod(p + Vector3.up * .05f, p + Vector3.up * .15f, .005f, .005f, 5);
                }
            }
            int balloons = 0;
            foreach (var old in sources.Where(r => r.name == "Balloons" || r.name == "Gold balloons")) foreach (var b in LevelPieces(old))
            {
                var m = old.name == "Balloons" ? white : gold; m.Ellipsoid(b.center, b.extents, 10, 20);
                m.Lathe(b.center - Vector3.up * b.extents.y, new[] { P(.008f, -.025f), P(.024f, -.015f), P(.01f, .01f) }, 8);
                strings.Tube(new[] { b.center - Vector3.up * b.extents.y, b.center + V(.025f, -.5f, -.01f), b.center + V(-.018f, -.85f, .02f), b.center + V(.015f, -1.2f, -.015f) }, new[] { .0025f, .0025f, .0025f, .0025f }, 4);
                balloons++;
            }
            Emit("LP_Imported_authored_chandeliers", brass, Mat("ChandelierAntiqueBrass", new Color(.58f, .4f, .16f), .65f, .8f));
            Emit("LP_Chandelier_cut_crystal_drops", crystal, Mat("ChandelierCrystalSoft", new Color(.83f, .84f, .76f), .9f, .1f, new Color(.24f, .2f, .13f)), false);
            Emit("LP_Smooth_pearl_balloons", white, Mat("PearlBalloon", new Color(.86f, .85f, .8f), .75f));
            Emit("LP_Smooth_gold_balloons", gold, Mat("GoldBalloon", new Color(.71f, .51f, .18f), .8f, .7f)); Emit("LP_Balloon_curved_ribbons", strings, Original("Cream"));
            report.Add($"Interiors: two authored chandelier models replace floating cube clusters; cut crystal pendants, {balloons} smooth pearl/gold balloons with knots and curved ribbons.");
        }
    }
}
#endif
