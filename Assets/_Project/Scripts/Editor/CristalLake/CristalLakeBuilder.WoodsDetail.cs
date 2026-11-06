#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;
using Box = System.ValueTuple<UnityEngine.Vector3, UnityEngine.Vector3, UnityEngine.Quaternion>;

namespace ProjectHollywood.Editor.CristalLake
{
    // The woods and the tower past the first pass: a forest floor (rust-brown needle litter under the pines, fallen branches,
    // mushrooms at the trunks, small half-sunk rocks; render only, drawn into the undergrowth cells with no shadows) and the fire
    // tower's lookout dressing (window frames, propped shutters, roof hardware, the firefinder, a radio, a supply hoist, a
    // light at the stair foot). The floor uses its own random stream so the gameplay placements before it never move.
    public static partial class CristalLakeBuilder
    {
        static void ForestFloor(System.Func<Vector3, GeoSet> under, List<Vector3> trees)
        {
            var rnd = new System.Random(20261106);
            float R(float a, float b) => (float)(a + rnd.NextDouble() * (b - a));
            var litter = Mat("NeedleLitter", new Color(.3f, .19f, .11f), .12f, 0f, Tex(ApTex + "Ground068", "_Color"), null);
            var litterDark = Mat("NeedleLitterDark", new Color(.17f, .12f, .08f), .1f, 0f, Tex(ApTex + "Ground068", "_Color"), null);
            var stalk = Mat("MushroomStalk", new Color(.8f, .76f, .66f), .3f);
            var caps = new[] { Mat("MushroomCapRed", new Color(.5f, .12f, .06f), .45f), Mat("MushroomCapTan", new Color(.55f, .42f, .26f), .35f) };
            var stone = Mat("Boulder", new Color(.42f, .42f, .4f), .25f, 0f, Tex(ExtTex + "Rock022", "_Color"), Tex(ExtTex + "Rock022", "_NormalGL"));
            int patches = 0, branches = 0, mushrooms = 0, pebbles = 0;
            Vector3 NearTree(float min, float max)
            {
                var t = trees[rnd.Next(trees.Count)]; float a = R(0f, Mathf.PI * 2f), d = R(min, max);
                return t + new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d);
            }
            // Needle litter: a ragged patch that follows the ground, mostly under the pines.
            for (int i = 0; i < 1400 && patches < 260; i++)
            {
                var p = i % 4 == 3 ? new Vector3(R(-L.Fence, L.Fence), 0f, R(-L.Fence, L.Fence)) : NearTree(.3f, 2.4f);
                if (!WoodsGround(p, .3f)) continue;
                LitterPatch(under(p)[i % 3 == 0 ? litterDark : litter], p, R(.8f, 1.9f), R(.6f, 1.4f), R(0f, 360f), rnd.Next());
                patches++;
            }
            // Fallen branches with a twig or two.
            for (int i = 0; i < 900 && branches < 150; i++)
            {
                var p = NearTree(1f, 5f);
                if (!WoodsGround(p, .4f)) continue;
                float yaw = R(0f, 360f), len = R(.9f, 2.4f); var dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                var a = p - dir * len * .5f; var b = p + dir * len * .5f;
                a.y = Height(a.x, a.z) + .04f; b.y = Height(b.x, b.z) + .03f;
                var g = under(p)[bark];
                Tube(g, a, b, R(.025f, .05f), 4, false);
                for (int k = 0; k < 2; k++)
                {
                    var at = Vector3.Lerp(a, b, R(.3f, .8f)); var side = Quaternion.Euler(0f, yaw + (k == 0 ? 40f : -50f), 0f) * Vector3.forward;
                    Tube(g, at, at + side * R(.25f, .5f) + Vector3.up * R(.02f, .12f), .012f, 3, false);
                }
                branches++;
            }
            // Mushrooms in little clusters at the foot of a trunk.
            for (int i = 0; i < 600 && mushrooms < 70; i++)
            {
                var p = NearTree(.45f, .8f);
                if (!WoodsGround(p, .2f)) continue;
                var f = OnGround(p); var cap = caps[rnd.Next(caps.Length)]; int n = 2 + rnd.Next(3);
                for (int k = 0; k < n; k++)
                {
                    var at = f + new Vector3(R(-.12f, .12f), -.01f, R(-.12f, .12f)); float h = R(.04f, .11f), w = R(.025f, .05f);
                    under(p)[stalk].Cylinder(at, w * .3f, h, 5, false);
                    under(p)[cap].Lathe(at + Vector3.up * h, new[] { new Vector2(w, -.01f), new Vector2(w * .9f, .012f), new Vector2(w * .5f, w * .55f), new Vector2(0f, w * .7f) }, 7);
                }
                mushrooms++;
            }
            // Small rocks half sunk in the litter.
            for (int i = 0; i < 900 && pebbles < 170; i++)
            {
                var p = new Vector3(R(-L.Fence, L.Fence), 0f, R(-L.Fence, L.Fence));
                if (!WoodsGround(p, .3f)) continue;
                float s = R(.12f, .34f);
                Rock(under(p)[stone], OnGround(p) + Vector3.up * s * .1f, new Vector3(s * 1.3f, s * .6f, s), rnd.Next(1000));
                pebbles++;
            }
            log.Add($"forest floor: {patches} litter patches, {branches} branches, {mushrooms} mushroom clusters, {pebbles} small rocks");
        }

        /// <summary>A ragged patch of needle litter that follows the ground under it.</summary>
        static void LitterPatch(Geo g, Vector3 centre, float rx, float rz, float yaw, int seed)
        {
            var r = new System.Random(seed); const int sides = 11;
            var turn = Quaternion.Euler(0f, yaw, 0f);
            Vector3 On(Vector3 p, float lift) => new Vector3(p.x, Height(p.x, p.z) + lift, p.z);
            var c = On(centre, .03f);
            var rim = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides, wob = .6f + (float)r.NextDouble() * .55f;
                rim[i] = On(centre + turn * new Vector3(Mathf.Cos(a) * rx * wob, 0f, Mathf.Sin(a) * rz * wob), .018f);
            }
            for (int i = 0; i < sides; i++) g.Tri(c, rim[i], rim[(i + 1) % sides], Vector3.up);
        }

        /// <summary>The lookout's dressing over the first pass's legs, stairs, deck, half walls and roof.</summary>
        static void FireTowerDressing(GeoSet set, List<Box> boxes, Transform root)
        {
            var c = L.FireTower; float deck = L.TowerDeck, cab = deck + 2.5f;
            float dx0 = c.x - 2f, dx1 = c.x + 2f, dz0 = c.z - 2f, dz1 = c.z + 2f;
            var board = Mat("TowerBoards", new Color(.55f, .45f, .35f), .25f, 0f, Tex(WpTex + "WoodFloor054", "_Color"), null);
            var shutterPaint = Mat("LookoutShutter", new Color(.32f, .36f, .26f), .3f, 0f, Tex(WpTex + "WoodFloor054", "_Color"), null);
            // Window frames: rails top and bottom, a mullion every metre, on every glazed side.
            var sides = new[]
            {
                (new Vector3(dx0, 0, dz1), new Vector3(dx1, 0, dz1)), (new Vector3(dx0, 0, dz0), new Vector3(dx0, 0, dz1)),
                (new Vector3(dx1, 0, dz0), new Vector3(dx1, 0, dz1)), (new Vector3(dx0, 0, dz0), new Vector3(c.x, 0, dz0)),
            };
            foreach (var (a, b) in sides)
            {
                var d = b - a; float len = d.magnitude; var dir = d / len; var rot = Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up));
                foreach (float y in new[] { deck + 1.03f, deck + 2.17f }) set[frame].Box((a + b) * .5f + Vector3.up * y, new Vector3(len, .06f, .09f), rot);
                for (float u = 0f; u <= len + .01f; u += 1f) set[frame].Box(a + dir * u + Vector3.up * (deck + 1.6f), new Vector3(.06f, 1.12f, .09f), rot);
            }
            // Shutters propped out over every side like awnings, on two props each.
            var outs = new[] { (Vector3.forward, new Vector3(c.x, 0, dz1)), (Vector3.back, new Vector3(c.x, 0, dz0)), (Vector3.left, new Vector3(dx0, 0, c.z)), (Vector3.right, new Vector3(dx1, 0, c.z)) };
            foreach (var (o, mid) in outs)
            {
                var along = Vector3.Cross(Vector3.up, o);
                var hinge = mid + Vector3.up * (deck + 2.28f) + o * .04f;
                var tip = hinge + o * .85f + Vector3.up * .32f;
                set[shutterPaint].Box((hinge + tip) * .5f, new Vector3(4.1f, .04f, (tip - hinge).magnitude), Quaternion.LookRotation(tip - hinge, Vector3.up));
                foreach (int s in new[] { -1, 1 })
                    Tube(set[iron], mid + along * (s * 1.7f) + Vector3.up * (deck + 1.25f) + o * .05f, tip + along * (s * 1.7f) - Vector3.up * .03f, .012f, 4, false);
            }
            // Roof hardware: a finial, the lightning rod, a wind vane, a radio whip on one corner.
            var apex = new Vector3(c.x, cab + 1.6f, c.z);
            set[iron].Lathe(apex - Vector3.up * .05f, new[] { new Vector2(.09f, 0f), new Vector2(.06f, .1f), new Vector2(.02f, .14f) }, 8);
            set[iron].Cylinder(apex, .012f, 1.3f, 5);
            set[glass].Lathe(apex + Vector3.up * .7f, new[] { new Vector2(.01f, -.06f), new Vector2(.06f, 0f), new Vector2(.01f, .06f) }, 8);
            var vane = apex + Vector3.up * 1.05f; var vr = Quaternion.Euler(0f, 35f, 0f);
            set[iron].Box(vane, new Vector3(.02f, .02f, .7f), vr);
            set[iron].Box(vane + vr * new Vector3(0f, .07f, -.3f), new Vector3(.01f, .14f, .16f), vr);
            set[iron].Box(vane + vr * new Vector3(0f, 0f, .36f), new Vector3(.08f, .02f, .08f), vr * Quaternion.Euler(0f, 45f, 0f));
            Tube(set[steel], new Vector3(dx1 + .3f, cab - .1f, dz1 + .3f), new Vector3(dx1 + .3f, cab + 2.6f, dz1 + .3f), .015f, 4);
            set[steel].Box(new Vector3(dx1 + .3f, cab - .05f, dz1 + .2f), new Vector3(.08f, .2f, .14f));
            // The firefinder on its pedestal (a map disc under a brass sighting ring) and a radio on a shelf.
            var ff = new Vector3(c.x - 1f, deck, c.z - .9f);
            set[planks].Box(ff + Vector3.up * .5f, new Vector3(.3f, 1f, .3f));
            set[planks].Cylinder(ff + Vector3.up * 1f, .42f, .05f, 14);
            set[cream].Disc(ff + Vector3.up * 1.052f, .36f, 18, Vector3.up);
            set[brass].Lathe(ff + Vector3.up * 1.05f, new[] { new Vector2(.4f, 0f), new Vector2(.4f, .03f), new Vector2(.37f, .03f) }, 18, false);
            set[brass].Box(ff + Vector3.up * 1.1f, new Vector3(.76f, .015f, .03f), Quaternion.Euler(0f, 30f, 0f));
            foreach (int s in new[] { -1, 1 }) set[brass].Box(ff + Vector3.up * 1.14f + Quaternion.Euler(0f, 30f, 0f) * new Vector3(s * .36f, 0f, 0f), new Vector3(.01f, .08f, .03f), Quaternion.Euler(0f, 30f, 0f));
            boxes.Add((ff + Vector3.up * .55f, new Vector3(.55f, 1.1f, .55f), Quaternion.identity));
            set[planks].Box(new Vector3(c.x + 1f, deck + .95f, dz1 - .2f), new Vector3(1.2f, .04f, .3f));
            set[steel].Bevel(new Vector3(c.x + .8f, deck + 1.1f, dz1 - .2f), new Vector3(.45f, .25f, .22f), Quaternion.identity, .02f);
            set[glowRed].Box(new Vector3(c.x + .7f, deck + 1.12f, dz1 - .315f), Vector3.one * .02f);
            Tube(set[blackPaint], new Vector3(c.x + 1.15f, deck + 1.2f, dz1 - .2f), new Vector3(c.x + 1.25f, deck + 1.75f, dz1 - .2f), .006f, 3, false);
            // The supply hoist off the west side: a davit, a pulley, the rope down to a bucket on the ground.
            var arm0 = new Vector3(dx0, deck + 2f, c.z + .5f); var arm1 = new Vector3(dx0 - 1.1f, deck + 2f, c.z + .5f);
            Tube(set[steel], arm0, arm1, .045f, 6);
            Tube(set[steel], new Vector3(dx0, deck + 1.15f, c.z + .5f), arm1 + Vector3.right * .3f, .03f, 5);
            set[iron].Disc(arm1 + Vector3.down * .12f + Vector3.forward * .03f, .1f, 10, Vector3.forward);
            set[iron].Disc(arm1 + Vector3.down * .12f - Vector3.forward * .03f, .1f, 10, Vector3.back);
            var bucket = new Vector3(arm1.x, Height(arm1.x, arm1.z), arm1.z);
            var rope = Mat("TentRope", new Color(.55f, .48f, .36f), .1f);
            Tube(set[rope], arm1 + Vector3.down * .2f, bucket + Vector3.up * .32f, .01f, 3, false);
            set[rust].Lathe(bucket, new[] { new Vector2(.14f, 0f), new Vector2(.18f, .3f), new Vector2(.17f, .3f) }, 10, false);
            Tube(set[iron], bucket + new Vector3(-.17f, .3f, 0f), bucket + new Vector3(0f, .38f, 0f), .006f, 3, false);
            Tube(set[iron], bucket + new Vector3(0f, .38f, 0f), bucket + new Vector3(.17f, .3f, 0f), .006f, 3, false);
            // A bare bulb on a post at the foot of the stairs, so the climb reads from the trail (on the mains: it dies in a cut).
            float szm = dz0 - 1.2f;
            var post = new Vector3(c.x - 10.4f, 0f, szm + 1f); post.y = Height(post.x, post.z);
            set[logEnd].Cylinder(post, .07f, 2.5f, 6);
            Tube(set[iron], post + Vector3.up * 2.4f, post + new Vector3(0f, 2.4f, -.35f), .015f, 4);
            set[glowWarm].Box(post + new Vector3(0f, 2.28f, -.35f), new Vector3(.08f, .1f, .08f));
            set[iron].Lathe(post + new Vector3(0f, 2.33f, -.35f), new[] { new Vector2(.14f, 0f), new Vector2(.03f, .07f) }, 8, false);
            boxes.Add((post + Vector3.up * 1.2f, new Vector3(.18f, 2.4f, .18f), Quaternion.identity));
            PointLight(root, "Fire tower stair - Path bollard light", post + new Vector3(0f, 2.2f, -.35f), new Color(1f, .82f, .58f), 1.1f, 8f);
        }
    }
}
#endif
