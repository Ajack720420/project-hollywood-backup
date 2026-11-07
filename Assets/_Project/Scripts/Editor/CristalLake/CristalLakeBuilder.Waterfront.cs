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
                    set[planks].Box(new Vector3(x + s * .03f, y - .14f, (p.minZ + p.maxZ) * .5f), new Vector3(.05f, .24f, p.maxZ - p.minZ));
                    set[blackPaint].Box(new Vector3(x + s * .065f, y - .1f, (p.minZ + p.maxZ) * .5f), new Vector3(.03f, .07f, p.maxZ - p.minZ));
                }
            set[planks].Box(new Vector3(0f, y - .14f, L.DockHead.maxZ + .03f), new Vector3(13f, .24f, .05f));
            // Piling caps and rope wraps on the pilings that stand proud of the deck.
            foreach (var p in new[] { L.DockWalk, L.DockHead })
                for (float x = p.minX + .15f; x <= p.maxX; x += Mathf.Max(.5f, p.maxX - p.minX - .3f))
                    for (float z = p.minZ + .3f; z <= p.maxZ; z += 2.4f)
                    {
                        var top = new Vector3(x, y + .35f, z);
                        set[Mat("PilingCap", new Color(.3f, .42f, .36f), .55f, .7f)].Lathe(top, new[] { new Vector2(.16f, 0f), new Vector2(.02f, .1f) }, 8);
                        for (int k = 0; k < 3; k++) set[Mat("GuyRope", new Color(.8f, .78f, .7f), .2f)].Lathe(top + Vector3.down * (.12f + k * .045f), new[] { new Vector2(.155f, 0f), new Vector2(.155f, .035f) }, 8, false);
                    }
            // Festoon lights on posts down both sides of the walk and across the head (on the mains: they die in a cut).
            var posts = new List<Vector3>();
            for (float z = -41.5f; z <= -27.5f; z += 4.6f) foreach (int s in new[] { -1, 1 }) posts.Add(new Vector3(s * 1.5f, y, z));
            foreach (var p in posts)
            {
                set[logEnd].Cylinder(p, .05f, 2.35f, 6);
                boxes.Add((p + Vector3.up * 1.15f, new Vector3(.12f, 2.3f, .12f), Quaternion.identity));
            }
            for (int i = 0; i + 2 < posts.Count; i++)
            {
                var a = posts[i] + Vector3.up * 2.3f; var b = posts[i + 2] + Vector3.up * 2.3f;
                var pts = Sag(a, b, .32f, 12);
                for (int k = 0; k + 1 < pts.Count; k++) Tube(set[blackPaint], pts[k], pts[k + 1], .006f, 3, false);
                for (int k = 1; k < pts.Count - 1; k += 2) set[glowWarm].Box(pts[k] + Vector3.down * .07f, Vector3.one * .07f);
            }
            PointLight(root, "Dock walk lights", new Vector3(0f, y + 2f, -35f), new Color(1f, .82f, .58f), 1f, 9f);
            // Fenders off the head's lake edge, a bench facing the yacht, a life ring and a sign on the lantern post.
            foreach (float x in new[] { -4.5f, -1.5f, 1.5f })
            {
                var top = new Vector3(x, y - .02f, L.DockHead.maxZ + .12f);
                Tube(set[Mat("GuyRope", new Color(.8f, .78f, .7f), .2f)], top, top + Vector3.down * .25f, .008f, 3, false);
                set[whitePaint].Lathe(top + Vector3.down * .75f, new[] { new Vector2(.04f, 0f), new Vector2(.11f, .08f), new Vector2(.11f, .42f), new Vector2(.04f, .5f) }, 10);
            }
            var bench = new Vector3(-3.6f, y, -24.15f);
            set[planks].Box(bench + Vector3.up * .44f, new Vector3(1.7f, .05f, .42f));
            set[planks].Box(bench + new Vector3(0f, .72f, -.2f), new Vector3(1.7f, .32f, .04f), Quaternion.Euler(-12f, 0f, 0f));
            foreach (int s in new[] { -1, 1 }) set[iron].Box(bench + new Vector3(s * .75f, .22f, -.02f), new Vector3(.05f, .44f, .4f));
            boxes.Add((bench + Vector3.up * .3f, new Vector3(1.75f, .6f, .45f), Quaternion.identity));
            var lamp = new Vector3(-6.2f, y, -26.8f);
            var ringRed = Mat("LifeRingRed", new Color(.75f, .1f, .07f), .45f);
            var ringC = lamp + new Vector3(.12f, 1.25f, 0f);
            for (int k = 0; k < 16; k++)
            {
                float a0 = k / 16f * Mathf.PI * 2f, a1 = (k + 1) / 16f * Mathf.PI * 2f;
                Tube(set[(k / 2) % 2 == 0 ? whitePaint : ringRed], ringC + new Vector3(0f, Mathf.Sin(a0), Mathf.Cos(a0)) * .3f, ringC + new Vector3(0f, Mathf.Sin(a1), Mathf.Cos(a1)) * .3f, .07f, 6);
            }
            set[signBoard].Box(lamp + new Vector3(.1f, 1.85f, 0f), new Vector3(.03f, .36f, .8f));
            SignText(root, "NO LIFEGUARD\nON DUTY", lamp + new Vector3(.12f, 1.85f, 0f), 90f, .022f, new Color(.95f, .9f, .75f));
            // A jet ski tied up off the head's west end, floating.
            var ski = new Vector3(-7.9f, L.WaterY + .12f, -25.2f); var sr = Quaternion.Euler(0f, 8f, 0f);
            var skiWhite = Mat("JetSkiWhite", new Color(.9f, .9f, .9f), .85f, .1f);
            set[skiWhite].Bevel(ski + sr * new Vector3(0f, .1f, -.2f), new Vector3(1f, .42f, 2.5f), sr, .16f);
            set[skiWhite].Bevel(ski + sr * new Vector3(0f, .18f, 1.15f), new Vector3(.7f, .3f, .8f), sr * Quaternion.Euler(18f, 0f, 0f), .14f);
            set[glowPink].Box(ski + sr * new Vector3(0f, .02f, -.2f), new Vector3(1.02f, .05f, 2.3f), sr);
            set[Mat("SeatBlack", new Color(.03f, .03f, .035f), .55f)].Bevel(ski + sr * new Vector3(0f, .4f, -.4f), new Vector3(.42f, .14f, 1.2f), sr, .06f);
            set[blackPaint].Bevel(ski + sr * new Vector3(0f, .5f, .35f), new Vector3(.36f, .2f, .3f), sr * Quaternion.Euler(-25f, 0f, 0f), .05f);
            Tube(set[chrome()], ski + sr * new Vector3(-.32f, .62f, .45f), ski + sr * new Vector3(.32f, .62f, .45f), .016f, 5);
            set[tint()].Box(ski + sr * new Vector3(0f, .58f, .58f), new Vector3(.4f, .14f, .01f), sr * Quaternion.Euler(-40f, 0f, 0f));
            Tube(set[Mat("GuyRope", new Color(.8f, .78f, .7f), .2f)], ski + sr * new Vector3(0f, .35f, 1.5f), new Vector3(-6.4f, y + .1f, -23.8f), .01f, 3, false);
        }

        static Material tintMat;
        static Material tint() => tintMat ? tintMat : tintMat = Mat("YachtTint", new Color(.03f, .03f, .05f), .95f);

        static void BoathouseDressing(GeoSet set, List<Box> boxes, Transform root, float ridge)
        {
            var b = L.Boathouse; float top = L.BoathouseWallTop;
            // A cupola on the ridge with a copper roof and a fish weathervane.
            var cup = new Vector3(0f, ridge - .25f, (b.minZ + b.maxZ) * .5f);
            set[whitePaint].Box(cup + Vector3.up * .5f, new Vector3(1.1f, 1f, 1.1f));
            for (int s = 0; s < 4; s++)
            {
                var o = Quaternion.Euler(0f, s * 90f, 0f);
                for (int k = 0; k < 5; k++) set[planks].Box(cup + Vector3.up * (.45f + k * .1f) + o * new Vector3(0f, 0f, .56f), new Vector3(.8f, .03f, .04f), o * Quaternion.Euler(30f, 0f, 0f));
            }
            var copper = Mat("CopperVerdigris", new Color(.3f, .48f, .42f), .5f, .6f);
            var apexC = cup + Vector3.up * 1.6f;
            var eaves = new[] { cup + new Vector3(-.7f, 1f, -.7f), cup + new Vector3(.7f, 1f, -.7f), cup + new Vector3(.7f, 1f, .7f), cup + new Vector3(-.7f, 1f, .7f) };
            for (int i = 0; i < 4; i++) { var p = eaves[i]; var q = eaves[(i + 1) % 4]; var n = Vector3.Cross(q - p, apexC - p).normalized; if (n.y < 0) n = -n; set[copper].Tri(p, q, apexC, n); }
            set[copper].Cylinder(apexC - Vector3.up * .05f, .02f, .7f, 5);
            var vane = apexC + Vector3.up * .62f; var vr = Quaternion.Euler(0f, 62f, 0f);
            set[copper].Blob(vane + vr * new Vector3(0f, 0f, .05f), new Vector3(.03f, .1f, .3f), 3, 10);
            set[copper].Box(vane + vr * new Vector3(0f, 0f, -.32f), new Vector3(.01f, .16f, .12f), vr * Quaternion.Euler(45f, 0f, 0f));
            foreach (var d in new[] { Vector3.forward, Vector3.right })
            {
                Tube(set[iron], apexC + Vector3.up * .4f - d * .25f, apexC + Vector3.up * .4f + d * .25f, .008f, 3);
            }
            // Lights under the lake-side eave, crossed oars on the land side.
            var pts = Sag(new Vector3(b.minX - .2f, top + .1f, b.maxZ + .45f), new Vector3(b.maxX + .2f, top + .1f, b.maxZ + .45f), .3f, 30);
            for (int k = 0; k + 1 < pts.Count; k++) Tube(set[blackPaint], pts[k], pts[k + 1], .006f, 3, false);
            for (int k = 1; k < pts.Count - 1; k += 2) set[glowWarm].Box(pts[k] + Vector3.down * .07f, Vector3.one * .07f);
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
                foreach (int s in new[] { -1, 1 }) set[planks].Box(rack + new Vector3(s * .38f, .75f, dz), new Vector3(.07f, 1.5f, .07f));
                foreach (float h in new[] { .55f, 1.15f }) set[planks].Box(rack + new Vector3(0f, h, dz), new Vector3(.9f, .06f, .07f));
            }
            var kayaks = new[] { Mat("KayakYellow", new Color(.85f, .62f, .05f), .55f), Mat("KayakBlue", new Color(.06f, .22f, .5f), .55f) };
            for (int k = 0; k < 2; k++)
                SmallHull(set, kayaks[k], blackPaint, rack + new Vector3(0f, .66f + k * .6f, 0f), Vector3.forward, 3.4f, .6f, .3f, false);
            boxes.Add((rack + Vector3.up * .75f, new Vector3(.95f, 1.5f, 3.5f), Quaternion.identity));
        }

        /// <summary>An Adirondack chair facing <paramref name="facing"/>: slatted seat sloping back, a tall fanned back, wide arms.</summary>
        static void AdirondackChair(GeoSet set, List<Box> boxes, Vector3 foot, Vector3 facing, Material paint)
        {
            var r = Quaternion.LookRotation(facing); Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);
            for (int k = 0; k < 6; k++) set[paint].Box(P(0f, .36f - k * .025f, .32f - k * .11f), new Vector3(.62f, .025f, .08f), r * Quaternion.Euler(-12f, 0f, 0f));
            for (int k = 0; k < 5; k++)
            {
                float x = (k - 2) * .13f, fan = (k - 2) * 6f;
                set[paint].Box(P(x * 1.2f, .72f, -.36f) , new Vector3(.1f, .82f, .025f), r * Quaternion.Euler(-24f, 0f, -fan));
            }
            foreach (int s in new[] { -1, 1 })
            {
                set[paint].Box(P(s * .38f, .58f, .02f), new Vector3(.13f, .025f, .72f), r);
                set[paint].Box(P(s * .38f, .29f, .3f), new Vector3(.05f, .58f, .06f), r);
                set[paint].Box(P(s * .33f, .2f, -.05f), new Vector3(.05f, .06f, .85f), r * Quaternion.Euler(-14f, 0f, 0f));
                set[paint].Box(P(s * .33f, .22f, -.42f), new Vector3(.05f, .44f, .06f), r);
            }
            boxes.Add((P(0f, .45f, -.02f), new Vector3(.85f, .9f, .9f), r));
        }

        static void CampGreenDressing(GeoSet set, List<Box> boxes)
        {
            var pit = L.FirePit;
            var paints = new[] { Mat("AdirondackGreen", new Color(.12f, .26f, .16f), .4f), Mat("AdirondackRed", new Color(.5f, .1f, .07f), .4f), Mat("AdirondackCream", new Color(.78f, .74f, .62f), .4f), Mat("AdirondackBlack", new Color(.05f, .05f, .055f), .45f) };
            int n = 0;
            foreach (float deg in new[] { 80f, 100f, 260f, 280f })
            {
                float a = deg * Mathf.Deg2Rad; var p = pit + new Vector3(Mathf.Cos(a) * 3.3f, 0f, Mathf.Sin(a) * 3.3f); p.y = Height(p.x, p.z);
                AdirondackChair(set, boxes, p, (pit - p).normalized, paints[n++ % paints.Length]);
            }
            // A cooler by a bench, a bundle of marshmallow sticks leaning on it.
            var cooler = pit + new Vector3(4.4f, 0f, 1.2f);   // behind the north-east log bench cooler.y = Height(cooler.x, cooler.z);
            set[Mat("CoolerBlue", new Color(.1f, .25f, .55f), .5f)].Bevel(cooler + Vector3.up * .2f, new Vector3(.62f, .4f, .4f), Quaternion.Euler(0f, 20f, 0f), .04f);
            set[whitePaint].Bevel(cooler + Vector3.up * .42f, new Vector3(.64f, .06f, .42f), Quaternion.Euler(0f, 20f, 0f), .03f);
            boxes.Add((cooler + Vector3.up * .22f, new Vector3(.66f, .45f, .45f), Quaternion.Euler(0f, 20f, 0f)));
            for (int k = 0; k < 5; k++)
                Tube(set[planks], cooler + new Vector3(-.35f + k * .03f, 0f, -.2f), cooler + new Vector3(-.3f + k * .04f, 1.05f, -.05f + k * .02f), .007f, 3, false);
        }
    }
}
#endif
