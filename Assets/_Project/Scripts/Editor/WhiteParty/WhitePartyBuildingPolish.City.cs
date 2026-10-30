#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyBuildingPolish
    {
        static void Townhouse()
        {
            var owner = GameObject.Find("07 Diddy's townhouse").transform;
            var b = new Batch("Townhouse_BeauxArts"); var f = new Face(V(22, 0, 13), Vector3.right);
            var stone = WhitePartyVisualPolish.PortlandAshlar(Mat("TownhousePortlandStone", new Color(.85f, .8f, .68f), "CastStone", .3f));
            var baseStone = Mat("TownhouseAshlar", new Color(.72f, .69f, .6f), "LimestoneRusticated", .25f);
            var moulding = Mat("TownhouseCarvedIvory", new Color(.92f, .87f, .75f), "LimestoneTrim", .29f);
            var bronze = Mat("TownhouseBronze", new Color(.38f, .28f, .12f), null, .48f, .7f);
            var snow = Original("Snow");
            Assign(owner, "Limestone facade", stone); Assign(owner, "Rusticated ground storey", baseStone);
            Assign(owner, "Limestone trim", moulding);
            foreach (float x in new[] { .55f, 9f, 17f, 25.45f })
            {
                // Full-height fluted pilasters between the openings, with layered bases and leafy capitals.
                b.Box(moulding, f, x, 7.14f, .14f, .5f, 3.96f, .25f, .025f);
                b.Box(moulding, f, x, 5.37f, .19f, .72f, .28f, .35f, .025f);
                b.Box(moulding, f, x, 8.97f, .23f, .82f, .23f, .43f, .025f);
                b.Box(moulding, f, x, 9.15f, .26f, .92f, .13f, .49f, .02f);
                for (int flute = -2; flute <= 2; flute++)
                    b.Rod(baseStone, f.P(x + flute * .075f, 5.66f, .271f), f.P(x + flute * .075f, 8.6f, .271f), .018f);
                foreach (int side in new[] { -1, 1 })
                    b.Curves(moulding).Ring(f.P(x + side * .27f, 8.86f, .29f), f.normal, .1f, .032f, 12, 5);
                // Ground-storey quoins have staggered block lengths and visible joints.
                for (int course = 0; course < 8; course++)
                    b.Box(stone, f, x, .44f + course * .53f, .11f, .6f + course % 2 * .18f, .47f, .19f, .018f);
            }
            // Carved crest and laurel relief above the central balcony doors.
            b.Curves(moulding).Ellipsoid(f.P(13, 9.04f, .22f), V(.62f, .43f, .14f), 9, 18, f.rotation);
            b.Curves(bronze).Ring(f.P(13, 9.04f, .365f), f.normal, .25f, .018f, 24, 6);
            Text(b, "W", f, 13, 9.04f, .39f, .036f, new Color(.48f, .34f, .12f));
            foreach (int side in new[] { -1, 1 })
                for (int leaf = 0; leaf < 8; leaf++)
                {
                    float u = leaf / 7f, x = 13 + side * (.67f + u * .8f), y = 8.95f + u * .26f;
                    b.Curves(moulding).Ellipsoid(f.P(x, y, .13f), V(.16f, .07f, .035f), 4, 7,
                        f.rotation * Quaternion.Euler(0, 0, side * (35 + u * 20)));
                }
            // Turned stone balusters wrap the existing cylinders; collision and terrace clearance stay as authored.
            for (float x = 9.1f; x < 17; x += .32f)
                Baluster(b, moulding, f.P(x, L.TownhouseUpper, 1.2f), .85f);
            foreach (float x in new[] { 9.05f, 16.95f })
            {
                b.Box(moulding, f, x, 5.76f, 1.2f, .24f, .92f, .28f, .025f);
                b.Box(snow, f, x, 6.32f, 1.2f, .28f, .05f, .32f, .014f);
            }
            foreach (float x in new[] { 1f, 6.3f, 19.7f, 25f })
            {
                b.Box(moulding, f, x, 10.96f, -.14f, .62f, .28f, .65f, .025f);
                b.Curves(moulding).Lathe(f.P(x, 11.1f, -.14f), new[] { new Vector2(.22f, 0), new Vector2(.22f, .1f),
                    new Vector2(.13f, .16f), new Vector2(.17f, .28f), new Vector2(.28f, .45f), new Vector2(.29f, .56f),
                    new Vector2(.22f, .64f), new Vector2(.13f, .68f), new Vector2(.12f, .76f), new Vector2(.025f, .83f) }, 16);
                b.Curves(snow).Ellipsoid(f.P(x, 11.82f, -.14f), V(.14f, .035f, .14f), 4, 10);
            }
            // Console scrolls below the balcony and slim bronze rails along the French-door reveals.
            foreach (float x in new[] { 9.35f, 10.5f, 15.5f, 16.65f })
            {
                b.Box(moulding, f, x, 4.73f, .5f, .22f, .65f, .72f, .04f);
                b.Curves(moulding).Ring(f.P(x, 4.47f, .62f), Vector3.right, .18f, .064f, 16, 6);
            }
            b.Box(bronze, f, 13, 6.34f, 1.21f, 8f, .025f, .2f, .006f);
            b.Emit();
            report.Add("Townhouse: dressed ashlar, fluted Beaux-Arts pilasters, Ionic capitals, carved laurel crest, turned balcony balusters, consoles, bronze trim and roof urns.");
        }

        static void Baluster(Batch b, Material material, Vector3 foot, float height)
        {
            var profile = new[] { new Vector2(.082f, 0), new Vector2(.082f, .08f), new Vector2(.055f, .13f), new Vector2(.045f, .22f),
                new Vector2(.105f, .42f), new Vector2(.11f, .5f), new Vector2(.065f, .63f), new Vector2(.05f, .79f), new Vector2(.082f, .86f), new Vector2(.082f, 1) };
            for (int i = 0; i < profile.Length; i++) profile[i].y *= height;
            b.Curves(material).Lathe(foot, profile, 10);
        }

        static void ShopBuildings()
        {
            var shopRoot = GameObject.Find("08 Bodega, pizza and laundromat").transform;
            foreach (var renderer in shopRoot.GetComponentsInChildren<MeshRenderer>(true))
                if (renderer.name == "Awning" || renderer.name == "Awning snow") renderer.enabled = false;
            var stone = Mat("ShopGlazedTerracotta", new Color(.76f, .69f, .53f), "Terracotta", .44f);
            var iron = Mat("ShopEnamelGreen", new Color(.07f, .18f, .14f), null, .46f, .45f);
            var red = Mat("ShopOxblood", new Color(.3f, .055f, .047f), null, .36f, .25f);
            var blue = Mat("ShopMidnightBlue", new Color(.07f, .14f, .23f), null, .42f, .35f);
            var zinc = Mat("WeatheredZinc", new Color(.31f, .38f, .39f), "CorniceIron", .46f, .6f);
            var snow = Original("Snow");
            var shops = new[] { (p: L.Bodega, paint: iron, label: "Bodega", south: true, east: true),
                (p: L.Pizza, paint: red, label: "Pizza", south: false, east: true),
                (p: L.Laundromat, paint: blue, label: "Laundromat", south: false, east: false) };
            foreach (var shop in shops)
            {
                var b = new Batch("Walkup_" + shop.label);
                var p = shop.p;
                var street = shop.south ? new Face(V(p.minX, 0, p.minZ), Vector3.right) : new Face(V(p.maxX, 0, p.maxZ), Vector3.left);
                ShopFront(b, street, p.Size.x, shop.paint, stone, zinc);
                if (shop.east) ShopFront(b, new Face(V(p.maxX, 0, p.minZ), Vector3.forward), p.Size.z, shop.paint, stone, zinc);
                // Apartment-house parapets, terracotta chimney crowns and ridge glazing above the corner shops.
                foreach (float x in new[] { p.minX + 1, p.maxX - 1 })
                {
                    var f = new Face(V(x, 0, p.Centre.z + 2), Vector3.right);
                    b.Box(Original("CityBrickRed"), f, 0, 18.45f, 0, .75f, 1.35f, .8f);
                    b.Box(stone, f, 0, 19.16f, 0, .92f, .14f, .97f, .018f);
                    foreach (float d in new[] { -.2f, .2f })
                        b.Curves(zinc).Lathe(f.P(0, 19.23f, d), new[] { new Vector2(.09f, 0), new Vector2(.09f, .4f),
                            new Vector2(.15f, .4f), new Vector2(.15f, .46f), new Vector2(.07f, .49f) }, 10);
                    b.Box(snow, f, 0, 19.26f, -.37f, .88f, .06f, .16f, .012f);
                }
                RoofSkylight(b, new Face(V(p.Centre.x, 17.34f, p.Centre.z - 1.8f), Vector3.right), 1.65f, 2.6f);
                b.Emit();
            }
            report.Add("Corner shops: enamelled cast-iron piers, terracotta capitals, sign-band mouldings, supported canvas canopies with scalloped hems, chimney crowns and zinc skylights.");
        }

        static void ShopFront(Batch b, Face f, float length, Material paint, Material stone, Material zinc)
        {
            // Only the masonry ends and the sign zone are dressed: every original door/window opening remains clear.
            foreach (float x in new[] { .33f, length - .33f })
            {
                b.Box(stone, f, x, 2.05f, .075f, .38f, 3.9f, .16f, .015f);
                b.Box(paint, f, x, 1.95f, .17f, .22f, 3.16f, .15f, .018f);
                b.Box(stone, f, x, .3f, .18f, .53f, .38f, .31f, .02f);
                b.Box(stone, f, x, 3.68f, .19f, .55f, .26f, .34f, .02f);
                b.Curves(stone).Ring(f.P(x, 3.48f, .26f), f.normal, .1f, .025f, 12, 5);
            }
            b.Box(paint, f, length * .5f, 4.36f, .12f, length, .12f, .35f, .02f);
            b.Box(stone, f, length * .5f, 4.53f, .1f, length + .12f, .13f, .42f, .02f);
            b.Box(Original("Snow"), f, length * .5f, 4.62f, .16f, length, .04f, .34f, .008f);
            // Complete sloping canopies, rather than unsupported hems. A gap at each corner prevents intersecting
            // perpendicular cloth meshes. The top stays below the lettering and the hem clears every shop doorway.
            var canvas = Mat(paint.name + "Canvas", paint.GetColor("_BaseColor") * 1.45f, null, .16f);
            float awningWidth = length - 1.6f;
            var slope = f.rotation * Quaternion.Euler(-16, 0, 0);
            b.Mesh(canvas).Box(f.P(length * .5f, 3.13f, .7f), V(awningWidth, .035f, 1.45f), slope);
            b.Box(canvas, f, length * .5f, 2.85f, 1.4f, awningWidth, .18f, .035f);
            b.Mesh(Original("Snow")).Box(f.P(length * .5f, 3.17f, .7f), V(awningWidth - .08f, .035f, 1.38f), slope);
            foreach (float x in new[] { .8f, length - .8f })
            {
                b.Curves(canvas).Triangle(f.P(x, 3.33f, 0), f.P(x, 2.93f, 1.4f), f.P(x, 2.93f, 0), true);
                b.Rod(zinc, f.P(x, 2.94f, 1.4f), f.P(x, 3.3f, .05f), .018f);
            }
            int scallops = Mathf.Max(1, Mathf.RoundToInt(awningWidth / .29f));
            float spacing = awningWidth / scallops;
            for (int i = 0; i < scallops; i++)
                b.Curves(canvas).Ellipsoid(f.P(.8f + (i + .5f) * spacing, 2.76f, 1.4f), V(spacing * .51f, .065f, .019f), 4, 8, f.rotation);
            b.Rod(zinc, f.P(.8f, 2.94f, 1.4f), f.P(length - .8f, 2.94f, 1.4f), .021f);
            // Small terracotta rosettes articulate the belt course without covering shop lettering.
            for (float x = 1.2f; x < length - 1; x += 2.4f)
                b.Curves(stone).Ellipsoid(f.P(x, 4.13f, .15f), V(.105f, .105f, .04f), 5, 10, f.rotation);
        }

        static void CityRooflines()
        {
            int index = 0;
            var zinc = Mat("WeatheredZinc", new Color(.31f, .38f, .39f), "CorniceIron", .46f, .6f);
            var coping = Mat("SkylineCoping", new Color(.57f, .52f, .43f), "CastStone", .26f);
            var snow = Original("Snow");
            foreach (var p in WhitePartyBuilder.ArchitectureFootprints)
            {
                // One compact spatial batch per building lets occlusion culling discard each roof independently.
                var b = new Batch("CityRoof_" + index.ToString("00"));
                var f = new Face(V(p.x0, 0, p.z0), Vector3.right);
                float w = p.x1 - p.x0, d = p.z1 - p.z0;
                var brick = Original(index % 3 == 0 ? "CityBrickRed" : index % 3 == 1 ? "CityBrickBuff" : "CityBrickBrown");
                foreach (float x in new[] { .17f, w - .17f })
                {
                    b.Box(coping, f, x, p.h + .94f, -d * .5f, .54f, .13f, d + .06f, .018f);
                    b.Box(snow, f, x, p.h + 1.02f, -d * .5f, .46f, .06f, d, .012f);
                }
                foreach (float z in new[] { -.17f, -d + .17f })
                {
                    b.Box(coping, f, w * .5f, p.h + .94f, z, w - .54f, .13f, .54f, .018f);
                    b.Box(snow, f, w * .5f, p.h + 1.02f, z, w - .6f, .06f, .46f, .012f);
                }
                // Distinct masonry stacks and paired open flues break the repeating box silhouette.
                float cx = w - 2.2f, cz = -d * .35f;
                b.Box(brick, f, cx, p.h + 1.15f, cz, 1.05f, 2f, 1.2f);
                b.Box(coping, f, cx, p.h + 2.2f, cz, 1.28f, .17f, 1.42f, .02f);
                foreach (float x in new[] { cx - .27f, cx + .27f })
                {
                    b.Curves(zinc).Lathe(f.P(x, p.h + 2.28f, cz), new[] { new Vector2(.15f, 0), new Vector2(.15f, .65f),
                        new Vector2(.21f, .66f), new Vector2(.21f, .76f), new Vector2(.1f, .76f), new Vector2(.1f, .35f) }, 10);
                }
                // Ribbed sheet-metal ventilator and television aerials stay above the inaccessible roofs.
                Vector3 vent = f.P(3.8f, p.h + .17f, -d * .6f);
                b.Curves(zinc).Lathe(vent, new[] { new Vector2(.36f, 0), new Vector2(.36f, .12f), new Vector2(.18f, .15f),
                    new Vector2(.18f, .8f), new Vector2(.47f, .92f), new Vector2(.47f, 1.03f), new Vector2(.07f, 1.12f) }, 12);
                for (int rib = 0; rib < 12; rib++)
                {
                    float a = rib * Mathf.PI / 6;
                    Vector3 r = V(Mathf.Cos(a) * .29f, 0, Mathf.Sin(a) * .29f);
                    b.Rod(zinc, vent + r + Vector3.up * .48f, vent + r * 1.3f + Vector3.up * .91f, .012f);
                }
                if (index % 2 == 0)
                {
                    Vector3 antenna = f.P(w * .5f, p.h + .15f, -d * .65f);
                    b.Rod(zinc, antenna, antenna + Vector3.up * 3.6f, .018f);
                    for (int rung = 0; rung < 5; rung++)
                    {
                        float reach = .84f - rung * .1f;
                        Vector3 centre = antenna + V(0, 2.7f + rung * .18f, 0);
                        b.Rod(zinc, centre + Vector3.right * reach, centre - Vector3.right * reach, .012f);
                    }
                    b.Rod(zinc, antenna + Vector3.up * 1.8f, antenna + V(.9f, 0, .9f), .009f);
                    b.Rod(zinc, antenna + Vector3.up * 1.8f, antenna + V(-.9f, 0, -.9f), .009f);
                }
                if (index % 3 == 1) RoofSkylight(b, new Face(f.P(w * .55f, p.h + .17f, -d * .35f), Vector3.right), 1.8f, 3);
                b.Emit(); index++;
            }
            report.Add($"{index} surrounding apartment roofs: jointed coping, selective snow, capped brick stacks, open flues, ribbed zinc vents, aerials and ridge skylights.");
        }
    }

    public static partial class WhitePartyBuilder
    {
        // Share the authored city footprints rather than maintaining a second set of building positions.
        internal static IEnumerable<(float x0, float z0, float x1, float z1, float h, int facade)> ArchitectureFootprints => CityBlocks;
    }
}
#endif
