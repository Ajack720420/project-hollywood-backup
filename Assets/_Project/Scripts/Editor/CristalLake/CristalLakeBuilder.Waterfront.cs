#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;
using Box = System.ValueTuple<UnityEngine.Vector3, UnityEngine.Vector3, UnityEngine.Quaternion>;

namespace ProjectHollywood.Editor.CristalLake
{
    // The waterfront and the camp green past their first pass. The dock (walk x -1.6..1.6, z -43.5..-27; head x -6.5..6.5,
    // z -27..-23.5) gets edge fascia, piling caps with rope wraps, festoon lights on posts down the walk, fenders off the head, a
    // bench looking out at the yacht, a life ring and a NO LIFEGUARD sign on the lantern post, and a jet ski tied up off the
    // west end. The boathouse (x -9..9, z -50..-43.5) gets a ridge cupola with a fish weathervane, lights under the lake-side
    // eave, crossed oars and a kayak rack. The camp green gets Adirondack chairs and a cooler round the fire. The dock and
    // boathouse landmark spots, the swim steps (east of the head) and the deal table stay clear.
    public static partial class CristalLakeBuilder
    {
        static void DockDressing(GeoSet set, List<Box> boxes, Transform root)
        {
            float y = L.DockY;
            // Fascia boards and a rubbing strip along every open edge.
            foreach (var p in new[] { L.DockWalk, L.DockHead })
                foreach (int s in new[] { -1, 1 })
                {
                    float x = s < 0 ? p.minX : p.maxX;
                    set[planks].RBox(new Vector3(x + s * .03f, y - .14f, (p.minZ + p.maxZ) * .5f), new Vector3(.05f, .24f, p.maxZ - p.minZ));
                    set[blackPaint].RBox(new Vector3(x + s * .065f, y - .1f, (p.minZ + p.maxZ) * .5f), new Vector3(.03f, .07f, p.maxZ - p.minZ));
                }
            set[planks].RBox(new Vector3(0f, y - .14f, L.DockHead.maxZ + .03f), new Vector3(13f, .24f, .05f));
            // Piling caps and rope wraps on the pilings that stand proud of the deck.
            foreach (var p in new[] { L.DockWalk, L.DockHead })
                for (float x = p.minX + .15f; x <= p.maxX; x += Mathf.Max(.5f, p.maxX - p.minX - .3f))
                    for (float z = p.minZ + .3f; z <= p.maxZ; z += 2.4f)
                    {
                        var top = new Vector3(x, y + .35f, z);
                        set[Mat("PilingCap", new Color(.3f, .42f, .36f), .55f, .7f)].RLathe(top, new[] { new Vector2(.16f, 0f), new Vector2(.02f, .1f) }, 8);
                        for (int k = 0; k < 3; k++) set[Mat("GuyRope", new Color(.8f, .78f, .7f), .2f)].RLathe(top + Vector3.down * (.12f + k * .045f), new[] { new Vector2(.155f, 0f), new Vector2(.155f, .035f) }, 8, false);
                    }
            // Festoon lights on posts down both sides of the walk and across the head (on the mains: they die in a cut).
            var posts = new List<Vector3>();
            for (float z = -41.5f; z <= -27.5f; z += 4.6f) foreach (int s in new[] { -1, 1 }) posts.Add(new Vector3(s * 1.5f, y, z));
            foreach (var p in posts)
            {
                set[logEnd].RCylinder(p, .05f, 2.35f, 6);
                boxes.Add((p + Vector3.up * 1.15f, new Vector3(.12f, 2.3f, .12f), Quaternion.identity));
            }
            for (int i = 0; i + 2 < posts.Count; i++)
            {
                var a = posts[i] + Vector3.up * 2.3f; var b = posts[i + 2] + Vector3.up * 2.3f;
                var pts = Sag(a, b, .32f, 12);
                for (int k = 0; k + 1 < pts.Count; k++) Tube(set[blackPaint], pts[k], pts[k + 1], .006f, 3, false);
                for (int k = 1; k < pts.Count - 1; k += 2) Bulb(set, glowWarm, pts[k] + Vector3.down * .025f);
            }
            PointLight(root, "Dock walk lights", new Vector3(0f, y + 2f, -35f), new Color(1f, .82f, .58f), 1f, 9f);
            // Fenders off the head's lake edge, a bench facing the yacht, a life ring and a sign on the lantern post.
            foreach (float x in new[] { -4.5f, -1.5f, 1.5f })
            {
                var top = new Vector3(x, y - .02f, L.DockHead.maxZ + .12f);
                Tube(set[Mat("GuyRope", new Color(.8f, .78f, .7f), .2f)], top, top + Vector3.down * .25f, .008f, 3, false);
                set[whitePaint].RLathe(top + Vector3.down * .75f, new[] { new Vector2(.04f, 0f), new Vector2(.11f, .08f), new Vector2(.11f, .42f), new Vector2(.04f, .5f) }, 10);
            }
            var bench = new Vector3(-3.6f, y, -24.15f);
            DockBenchGeometry(set[planks], set[iron], bench);
            boxes.Add((bench + Vector3.up * .3f, new Vector3(1.75f, .6f, .45f), Quaternion.identity));
            var lamp = new Vector3(-6.2f, y, -26.8f);
            var ringRed = Mat("LifeRingRed", new Color(.75f, .1f, .07f), .45f);
            var ringC = lamp + new Vector3(.12f, 1.25f, 0f);
            for (int k = 0; k < 16; k++)
            {
                float a0 = k / 16f * Mathf.PI * 2f, a1 = (k + 1) / 16f * Mathf.PI * 2f;
                Tube(set[(k / 2) % 2 == 0 ? whitePaint : ringRed], ringC + new Vector3(0f, Mathf.Sin(a0), Mathf.Cos(a0)) * .3f, ringC + new Vector3(0f, Mathf.Sin(a1), Mathf.Cos(a1)) * .3f, .07f, 6);
            }
            set[signBoard].RBox(lamp + new Vector3(.1f, 1.85f, 0f), new Vector3(.03f, .38f, .84f));
            foreach (int sy in new[] { -1, 1 }) set[whitePaint].RBox(lamp + new Vector3(.112f, 1.85f + sy * .185f, 0f), new Vector3(.036f, .025f, .86f));
            foreach (int sz in new[] { -1, 1 }) set[whitePaint].RBox(lamp + new Vector3(.112f, 1.85f, sz * .415f), new Vector3(.036f, .39f, .025f));
            foreach (int sy in new[] { -1, 1 }) set[brass].RBox(lamp + new Vector3(.055f, 1.85f + sy * .11f, 0f), new Vector3(.08f, .028f, .06f));
            var lifeguardSign = SignText(root, "NO LIFEGUARD\nON DUTY", lamp + new Vector3(.126f, 1.85f, 0f), 270f, .022f, new Color(.97f, .92f, .76f));
            lifeguardSign.characterSize = .0126f; // Crisp framed legibility inside the white-bordered post sign.
            // A jet ski tied up off the head's west end, floating.
            var ski = new Vector3(-7.9f, L.WaterY + .12f, -25.2f); var sr = Quaternion.Euler(0f, 8f, 0f);
            JetSkiGeometry(set, ski, sr);
            Tube(set[Mat("GuyRope", new Color(.8f, .78f, .7f), .2f)], ski + sr * new Vector3(0f, .35f, 1.5f), new Vector3(-6.4f, y + .1f, -23.8f), .01f, 3, false);
        }

        static Material tintMat;
        static Material tint() => tintMat ? tintMat : tintMat = Mat("YachtTint", new Color(.03f, .03f, .05f), .95f);

        static void BoathouseDressing(GeoSet set, List<Box> boxes, Transform root, float ridge)
        {
            var b = L.Boathouse; float top = L.BoathouseWallTop;
            // A cupola on the ridge with a copper roof and a fish weathervane.
            var cup = new Vector3(0f, ridge - .25f, (b.minZ + b.maxZ) * .5f);
            set[iron].RBox(cup + Vector3.up * .12f, new Vector3(1.26f, .18f, 1.26f));
            set[whitePaint].RBox(cup + Vector3.up * .5f, new Vector3(1.1f, 1f, 1.1f));
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) set[planks].RBox(cup + new Vector3(sx * .54f, .54f, sz * .54f), new Vector3(.08f, .92f, .08f));
            for (int s = 0; s < 4; s++)
            {
                var o = Quaternion.Euler(0f, s * 90f, 0f);
                for (int k = 0; k < 5; k++) set[planks].RBox(cup + Vector3.up * (.45f + k * .1f) + o * new Vector3(0f, 0f, .56f), new Vector3(.8f, .03f, .04f), o * Quaternion.Euler(30f, 0f, 0f));
            }
            var copper = Mat("CopperVerdigris", new Color(.3f, .48f, .42f), .5f, .6f);
            var apexC = cup + Vector3.up * 1.6f;
            var eaves = new[] { cup + new Vector3(-.7f, 1f, -.7f), cup + new Vector3(.7f, 1f, -.7f), cup + new Vector3(.7f, 1f, .7f), cup + new Vector3(-.7f, 1f, .7f) };
            for (int i = 0; i < 4; i++) { var p = eaves[i]; var q = eaves[(i + 1) % 4]; var n = Vector3.Cross(q - p, apexC - p).normalized; if (n.y < 0) n = -n; set[copper].Tri(p, q, apexC, n); }
            set[copper].RCylinder(apexC - Vector3.up * .05f, .02f, .7f, 5);
            var vane = apexC + Vector3.up * .62f; var vr = Quaternion.Euler(0f, 62f, 0f);
            set[copper].RBlob(vane + vr * new Vector3(0f, 0f, .05f), new Vector3(.03f, .1f, .3f), 3, 10);
            set[copper].RBox(vane + vr * new Vector3(0f, 0f, -.32f), new Vector3(.01f, .16f, .12f), vr * Quaternion.Euler(45f, 0f, 0f));
            foreach (var d in new[] { Vector3.forward, Vector3.right })
            {
                Tube(set[iron], apexC + Vector3.up * .4f - d * .25f, apexC + Vector3.up * .4f + d * .25f, .008f, 3);
            }
            // Lights under the lake-side eave, crossed oars on the land side.
            var pts = Sag(new Vector3(b.minX - .2f, top + .1f, b.maxZ + .45f), new Vector3(b.maxX + .2f, top + .1f, b.maxZ + .45f), .3f, 30);
            for (int k = 0; k + 1 < pts.Count; k++) Tube(set[blackPaint], pts[k], pts[k + 1], .006f, 3, false);
            for (int k = 1; k < pts.Count - 1; k += 2) Bulb(set, glowWarm, pts[k] + Vector3.down * .025f);
            var oar = new Vector3(1.6f, L.BoathouseFloor + 1.8f, b.minZ - .2f);
            foreach (int s in new[] { -1, 1 })
            {
                var r = Quaternion.Euler(0f, 0f, s * 38f);
                Tube(set[planks], oar + r * Vector3.down * 1.1f, oar + r * Vector3.up * .7f, .03f, 6);
                set[Mat("OarBlade", new Color(.75f, .12f, .08f), .45f)].Bevel(oar + r * Vector3.down * 1.25f, new Vector3(.18f, .5f, .03f), r, .02f);
            }
            // A kayak rack off the east wall.
            var rack = new Vector3(b.maxX + 1.7f, 0f, (b.minZ + b.maxZ) * .5f); rack.y = Height(rack.x, rack.z);
            foreach (float dz in new[] { -1.2f, 1.2f })
            {
                foreach (int s in new[] { -1, 1 }) set[planks].RBox(rack + new Vector3(s * .38f, .75f, dz), new Vector3(.07f, 1.5f, .07f));
                foreach (float h in new[] { .55f, 1.15f }) set[planks].RBox(rack + new Vector3(0f, h, dz), new Vector3(.9f, .06f, .07f));
            }
            var kayaks = new[] { BoatCoating("KayakYellow", new Color(.85f, .62f, .05f)), BoatCoating("KayakBlue", new Color(.06f, .22f, .5f)) };
            for (int k = 0; k < 2; k++)
                SmallHull(set, kayaks[k], blackPaint, rack + new Vector3(0f, RackBoatHeight(k), 0f), Vector3.forward, 3.4f, .6f, .3f, false);
            boxes.Add((rack + Vector3.up * .75f, new Vector3(.95f, 1.5f, 3.5f), Quaternion.identity));
        }

        /// <summary>An Adirondack chair facing <paramref name="facing"/>: slatted seat sloping back, a tall fanned back, wide arms.</summary>
        static void AdirondackChair(GeoSet set, List<Box> boxes, Vector3 foot, Vector3 facing, Material paint)
        {
            var r = Quaternion.LookRotation(facing);
            AdirondackGeometry(set[paint], foot, r);
            boxes.Add((foot + r * new Vector3(0f, .45f, -.02f), new Vector3(.85f, .9f, .9f), r));
        }

        static void CampGreenDressing(GeoSet set, List<Box> boxes)
        {
            var pit = L.FirePit;
            var paints = OutdoorChairPaints();
            int n = 0;
            foreach (float deg in new[] { 80f, 100f, 260f, 280f })
            {
                float a = deg * Mathf.Deg2Rad; var p = pit + new Vector3(Mathf.Cos(a) * 3.3f, 0f, Mathf.Sin(a) * 3.3f); p.y = Height(p.x, p.z);
                AdirondackChair(set, boxes, p, (pit - p).normalized, paints[n++ % paints.Length]);
            }
            // A cooler by a bench, a bundle of marshmallow sticks leaning on it.
            var cooler = pit + new Vector3(4.4f, 0f, 1.2f); cooler.y = Height(cooler.x, cooler.z);   // behind the north-east log bench
            set[Mat("CoolerBlue", new Color(.1f, .25f, .55f), .5f)].Soft(cooler + Vector3.up * .2f, new Vector3(.62f, .4f, .4f), Quaternion.Euler(0f, 20f, 0f), .045f);
            set[whitePaint].Soft(cooler + Vector3.up * .42f, new Vector3(.64f, .06f, .42f), Quaternion.Euler(0f, 20f, 0f), .028f, .006f);
            boxes.Add((cooler + Vector3.up * .22f, new Vector3(.66f, .45f, .45f), Quaternion.Euler(0f, 20f, 0f)));
            for (int k = 0; k < 5; k++)
                Tube(set[planks], cooler + new Vector3(-.35f + k * .03f, 0f, -.2f), cooler + new Vector3(-.3f + k * .04f, 1.05f, -.05f + k * .02f), .007f, 3, false);
        }
    }
}
#endif
