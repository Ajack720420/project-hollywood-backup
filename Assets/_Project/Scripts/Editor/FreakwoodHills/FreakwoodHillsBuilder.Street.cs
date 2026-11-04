#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // The streets' small change, the things that make a road a real road from a player's eye height: manhole covers and storm drains
    // in the wet asphalt, crosswalks, parking meters, hydrants, street signs, downpipes and lanterns on the shops' blank side walls.
    // Each street is its own small mesh set, so a street out of sight costs nothing; hardly any of it adds a new material.
    public static partial class FreakwoodHillsBuilder
    {
        static void StreetDressing()
        {
            var root = Group(blvdRoot, "Street dressing");
            RodeoDressing(root);
            LaneDressing(root);
            PalmDressing(root);
        }

        static void RodeoDressing(Transform root)
        {
            var set = new GeoSet(2.4f); var boxes = new List<(Vector3, Vector3, Quaternion)>();
            float road = L.CrossRoadHalf, kerb = road + .34f;
            Crosswalk(set, 35.2f, 37.8f, -road, road, true);
            Manhole(set, 43f, -1.1f); Manhole(set, 58f, 1.2f); Manhole(set, 70f, -.8f);
            foreach (var (x, s) in new[] { (39f, 1), (50f, -1), (61f, 1), (73f, -1) }) StormDrain(set, x, s * (road - .2f), true);
            foreach (int s in new[] { -1, 1 })
                foreach (float x in new[] { 64f, 70f, 76f }) Meter(set, new Vector3(x, .12f, s * kerb));
            Hydrant(set, boxes, new Vector3(72.5f, .12f, road + .55f)); Hydrant(set, boxes, new Vector3(63f, .12f, -road - .55f));
            StreetSign(set, root, boxes, new Vector3(36.2f, .013f, road + .75f), "RODEO DRIP", "WALK OF FAME");
            // The shops' side walls on Rodeo Drip, either side of the street: a downpipe, lanterns and flower baskets on the blank stone.
            foreach (int s in new[] { -1, 1 })
            {
                float face = s * L.CrossHalf;
                Downpipe(set, 54.6f, face - s * .06f, ShopTop - .7f);
                foreach (float x in new[] { 40.9f, 48.4f, 51.6f })
                {
                    set[blackPaint].Box(new Vector3(x, 3.35f, face - s * .16f), new Vector3(.03f, .03f, .32f));
                    Lantern(set, new Vector3(x, 3.1f, face - s * .32f), .8f);
                }
                FlowerShrub(set, new Vector3(50f, 3f, face - s * .2f), new Vector3(.34f, .22f, .22f), flowerPink, 4);
                set[blackPaint].Box(new Vector3(50f, 2.82f, face - s * .2f), new Vector3(.5f, .05f, .24f));
            }
            Emit(set, root, "Rodeo Drip dressing");
            Colliders(root, "Rodeo Drip dressing", boxes);
        }

        static void LaneDressing(Transform root)
        {
            var set = new GeoSet(2.4f); var boxes = new List<(Vector3, Vector3, Quaternion)>();
            float half = L.LaneHalf;
            Crosswalk(set, -68.6f, -66f, -half, half, true);
            Manhole(set, -74f, 1.3f); Manhole(set, -60f, -1.7f);
            StormDrain(set, -71f, half - .2f, true); StormDrain(set, -62f, -half + .2f, true);
            Hydrant(set, boxes, new Vector3(-70f, .12f, half + .55f));
            StreetSign(set, root, boxes, new Vector3(-65.4f, .12f, half + .7f), "BEL AIR LN", null);
            Emit(set, root, "Bel Air Ln dressing");
            Colliders(root, "Bel Air Ln dressing", boxes);
        }

        static void PalmDressing(Transform root)
        {
            var set = new GeoSet(2.4f); var boxes = new List<(Vector3, Vector3, Quaternion)>();
            float x = L.ChateauX;
            Crosswalk(set, x - 5f, x + 5f, -63.4f, -60.8f, false);
            Manhole(set, x - 1.3f, -72f);
            StormDrain(set, x - 4.8f, -67f, false); StormDrain(set, x + 4.8f, -74f, false);
            StreetSign(set, root, boxes, new Vector3(x + 6.2f, .014f, -66f), "PALM DR", null);
            Emit(set, root, "Palm Dr dressing");
            Colliders(root, "Palm Dr dressing", boxes);
        }

        // Zebra stripes across a road. Across z when the stripes run along x (a road running along x), and the other way round.
        static void Crosswalk(GeoSet set, float x0, float x1, float z0, float z1, bool roadAlongX)
        {
            const float stripe = .45f, gap = .5f;
            if (roadAlongX) for (float z = z0 + .2f; z + stripe < z1; z += stripe + gap) Surface(set, roadPaint, x0, z, x1, z + stripe, .016f);
            else for (float x = x0 + .2f; x + stripe < x1; x += stripe + gap) Surface(set, roadPaint, x, z0, x + stripe, z1, .016f);
        }

        static void Manhole(GeoSet set, float x, float z)
        {
            var at = new Vector3(x, .017f, z);
            set[lead].Disc(at, .54f, 16, Vector3.up);
            set[iron].Disc(at + Vector3.up * .002f, .47f, 16, Vector3.up);
            for (int k = -2; k <= 2; k++) set[lead].Box(at + new Vector3(k * .15f, .006f, 0f), new Vector3(.035f, .006f, .72f - Mathf.Abs(k) * .14f));
        }

        static void StormDrain(GeoSet set, float x, float z, bool roadAlongX)
        {
            var at = new Vector3(x, .017f, z);
            set[iron].Box(at, roadAlongX ? new Vector3(1f, .004f, .36f) : new Vector3(.36f, .004f, 1f));
            for (int k = -4; k <= 4; k++)
            {
                var offset = roadAlongX ? new Vector3(k * .11f, .004f, 0f) : new Vector3(0f, .004f, k * .11f);
                set[lead].Box(at + offset, roadAlongX ? new Vector3(.03f, .004f, .34f) : new Vector3(.34f, .004f, .03f));
            }
        }

        static void Meter(GeoSet set, Vector3 foot)
        {
            set[blackPaint].Cylinder(foot, .028f, 1.12f, 6, false, false);
            set[lead].Bevel(foot + Vector3.up * 1.25f, new Vector3(.14f, .26f, .11f), Quaternion.identity, .03f);
            foreach (int s in new[] { -1, 1 }) set[chrome].Box(foot + new Vector3(0f, 1.3f, s * .056f), new Vector3(.08f, .06f, .004f));
        }

        static void Hydrant(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 foot)
        {
            var red = Mat("HydrantRed", new Color(.62f, .1f, .08f), .55f);
            set[red].Lathe(foot, new[] { new Vector2(.14f, 0f), new Vector2(.14f, .04f), new Vector2(.09f, .07f), new Vector2(.085f, .5f), new Vector2(.11f, .53f), new Vector2(.11f, .58f), new Vector2(.07f, .66f), new Vector2(.02f, .72f), new Vector2(0f, .72f) }, 8, false, false);
            foreach (int s in new[] { -1, 1 }) set[red].Box(foot + new Vector3(s * .12f, .4f, 0f), new Vector3(.1f, .09f, .09f));
            set[red].Box(foot + new Vector3(0f, .4f, .12f), new Vector3(.09f, .09f, .1f));
            boxes.Add((foot + Vector3.up * .36f, new Vector3(.3f, .72f, .3f), Quaternion.identity));
        }

        static void TrashBin(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 foot)
        {
            set[blackPaint].Lathe(foot, new[] { new Vector2(.25f, 0f), new Vector2(.27f, .86f), new Vector2(.3f, .88f), new Vector2(.3f, .92f), new Vector2(.22f, 1f), new Vector2(0f, 1.03f) }, 10, false, false);
            set[gold].Lathe(foot + Vector3.up * .48f, new[] { new Vector2(.268f, 0f), new Vector2(.272f, .05f) }, 10, false, false);
            boxes.Add((foot + Vector3.up * .5f, new Vector3(.55f, 1f, .55f), Quaternion.identity));
        }

        // A green street sign on a black post, one or two blades (each lettered on the side a walker comes at it from).
        static void StreetSign(GeoSet set, Transform root, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 foot, string first, string second)
        {
            var plate = Mat("StreetSignGreen", new Color(.03f, .2f, .12f), .5f);
            var white = new Color(.92f, .94f, .9f);
            set[blackPaint].Cylinder(foot, .04f, 3.3f, 8);
            set[plate].Bevel(foot + Vector3.up * 3.05f, new Vector3(1.5f, .24f, .03f), Quaternion.identity, .008f);
            SignText(root, first, foot + new Vector3(0f, 3.05f, -.02f), 0f, .022f, white);
            if (second != null)
            {
                set[plate].Bevel(foot + Vector3.up * 2.76f, new Vector3(.03f, .24f, 1.5f), Quaternion.identity, .008f);
                SignText(root, second, foot + new Vector3(-.02f, 2.76f, 0f), 90f, .022f, white);
            }
            boxes.Add((foot + Vector3.up * 1.5f, new Vector3(.16f, 3f, .16f), Quaternion.identity));
        }

        static void Downpipe(GeoSet set, float x, float z, float top)
        {
            set[lead].Cylinder(new Vector3(x, 0f, z), .055f, top, 8, false, false);
            for (float y = 1.2f; y < top; y += 2.2f) set[lead].Box(new Vector3(x, y, z), new Vector3(.15f, .04f, .15f));
        }
    }
}
#endif
