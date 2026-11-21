#if UNITY_EDITOR
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;

namespace ProjectHollywood.Editor.CristalLake
{
    public static partial class CristalLakeBuilder
    {
        // Same hardtop footprint and stepped soffit, with smooth radii and no overlapping internal faces.
        static void YachtHardtop(Geo g, Vector3 origin)
        {
            const int steps = 12, count = 4 * (steps + 1);
            Vector2 Outline(bool core, int i, float inset, out Vector3 outward)
            {
                float a0 = core ? -3.85f : -4.2f, a1 = core ? 1.4f : 1.8f;
                float half = core ? 2.1f : 2.45f;
                int corner = i / (steps + 1), step = i % (steps + 1);
                float radius = corner < 2 ? (core ? .85f : 1.1f) : .12f;
                float angle = (-90f + corner * 90f + step * 90f / steps) * Mathf.Deg2Rad;
                var d = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var centre = new Vector2(corner < 2 ? a1 - radius : a0 + radius,
                    corner == 0 || corner == 3 ? -half + radius : half - radius);
                outward = new Vector3(d.x, 0, d.y);
                return centre + d * (radius - inset);
            }
            Vector3 Point(bool core, int i, float inset, float y, out Vector3 outward)
            {
                var p = Outline(core, i, inset, out outward);
                return origin + new Vector3(p.x, y, p.y);
            }
            void Band(bool core, float inset0, float y0, float h0, float v0,
                float inset1, float y1, float h1, float v1)
            {
                for (int i = 0; i < count; i++)
                {
                    int j = (i + 1) % count;
                    var a = Point(core, i, inset0, y0, out var ni);
                    var b = Point(core, j, inset0, y0, out var nj);
                    var c = Point(core, j, inset1, y1, out _);
                    var d = Point(core, i, inset1, y1, out _);
                    var na = (ni * h0 + Vector3.up * v0).normalized;
                    var nb = (nj * h0 + Vector3.up * v0).normalized;
                    var nc = (nj * h1 + Vector3.up * v1).normalized;
                    var nd = (ni * h1 + Vector3.up * v1).normalized;
                    var uvNormal = (ni + nj).normalized;
                    g.TriSmooth(a, b, c, na, nb, nc, uvNormal);
                    g.TriSmooth(a, c, d, na, nc, nd, uvNormal);
                }
            }
            void Cap(bool core, float inset, float y, Vector3 normal)
            {
                var outline = new System.Collections.Generic.List<Vector2>(count);
                for (int i = 0; i < count; i++) outline.Add(Outline(core, i, inset, out _));
                g.Shape(origin + Vector3.up * y, Vector3.right, Vector3.forward, outline, normal);
            }
            // Rolled 18 mm lip, tangent to the top and the perimeter wall.
            Cap(false, .018f, .02f, Vector3.up);
            Band(false, .018f, .02f, 0, 1, .00527f, .01473f, .7071f, .7071f);
            Band(false, .00527f, .01473f, .7071f, .7071f, 0, .002f, 1, 0);
            Band(false, 0, .002f, 1, 0, 0, -.032f, 1, 0);
            Band(false, 0, -.032f, 1, 0, .00527f, -.04473f, .7071f, -.7071f);
            Band(false, .00527f, -.04473f, .7071f, -.7071f, .018f, -.05f, 0, -1);
            // Ease the soffit into the thicker centre instead of leaving a narrow vertical self-shadowing step.
            Vector3 Soffit(int i, float t, out Vector3 normal)
            {
                var outer = Point(false, i, .018f, -.05f, out var outward);
                var inner = Point(true, i, .02f, -.165f, out _);
                float run = Vector2.Distance(new Vector2(outer.x, outer.z), new Vector2(inner.x, inner.z));
                normal = (Vector3.down + outward * (.115f * 6f * t * (1f - t) / run)).normalized;
                var p = Vector3.Lerp(outer, inner, t);
                p.y = Mathf.Lerp(outer.y, inner.y, t * t * (3f - 2f * t));
                return p;
            }
            for (int row = 0; row < 6; row++)
                for (int i = 0; i < count; i++)
                {
                    int j = (i + 1) % count;
                    var a = Soffit(i, row / 6f, out var na);
                    var b = Soffit(j, row / 6f, out var nb);
                    var c = Soffit(j, (row + 1) / 6f, out var nc);
                    var d = Soffit(i, (row + 1) / 6f, out var nd);
                    g.TriSmooth(a, b, c, na, nb, nc, Vector3.down);
                    g.TriSmooth(a, c, d, na, nc, nd, Vector3.down);
                }
            Cap(true, .02f, -.165f, Vector3.down);
        }

        // Furniture and fittings stay inside existing furniture footprints or on the non-traversal flybridge.
        static void YachtFlybridgeCoaming(Geo paint, Vector3 origin)
        {
            RoundedSlab(paint, origin + Vector3.up * .12f, -4.85f, 2.45f, 2.55f, .7f, .3f);
            var lower = new[] { new Vector3(-4.8f, 0, -2.5f), new Vector3(2.4f, 0, -2.5f), new Vector3(2.4f, 0, 2.5f), new Vector3(-4.8f, 0, 2.5f) };
            var upper = new[] { new Vector3(-4.6f, .55f, -2.4f), new Vector3(1.6f, .55f, -2.4f), new Vector3(1.6f, .55f, 2.4f), new Vector3(-4.6f, .55f, 2.4f) };
            var innerLower = new[] { new Vector3(-4.7f, 0, -2.4f), new Vector3(2.3f, 0, -2.4f), new Vector3(2.3f, 0, 2.4f), new Vector3(-4.7f, 0, 2.4f) };
            var innerUpper = new[] { new Vector3(-4.5f, .55f, -2.3f), new Vector3(1.5f, .55f, -2.3f), new Vector3(1.5f, .55f, 2.3f), new Vector3(-4.5f, .55f, 2.3f) };
            var centre = new Vector3(-1.2f, .2f, 0);
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                var n = Vector3.Cross(lower[j] - lower[i], upper[i] - lower[i]).normalized;
                if (Vector3.Dot(n, (lower[i] + upper[j]) * .5f - centre) < 0) n = -n;
                paint.Quad(origin + lower[i], origin + lower[j], origin + upper[j], origin + upper[i], n);
                paint.Quad(origin + innerLower[i], origin + innerLower[j], origin + innerUpper[j], origin + innerUpper[i], -n);
                paint.Quad(origin + upper[i], origin + upper[j], origin + innerUpper[j], origin + innerUpper[i], Vector3.up);
            }
        }

        static void YachtFlybridge(GeoSet set, Material paint, Material metal, Material teak, Material leather, Material gasket, float baseY, float glassTop)
        {
            float floor = baseY + .15f;
            Vector3 Y(float a, float y, float z) => L.OnYacht(a, y, z);
            RoundedSlab(set[teak], Y(0, floor, 0), -4.45f, 1.55f, 2.18f, .35f, .025f);
            // A low continuous capping follows the windscreen, rather than a roof across the cockpit.
            var corners = new[] { Y(-4.3f, glassTop, -2.25f), Y(.7f, glassTop, -2.25f), Y(.7f, glassTop, 2.25f), Y(-4.3f, glassTop, 2.25f) };
            for (int i = 0; i < 4; i++) Tube(set[metal], corners[i], corners[(i + 1) % 4], .018f, 8);

            // Twin helm chairs and a sculpted console face forward along the boat's +X axis.
            set[paint].Bevel(Y(.2f, floor + .43f, 0), new Vector3(.7f, .86f, 2.1f), Quaternion.identity, .1f);
            var tilt = Quaternion.Euler(0, 0, -25f);
            var panel = Y(-.17f, floor + .81f, 0);
            set[gasket].Bevel(panel, new Vector3(.07f, .42f, 1.92f), tilt, .026f);
            var display = Mat("YachtInstrumentDisplay", new Color(.025f, .065f, .075f), .7f, 0f, null, null, new Color(.035f, .14f, .15f));
            var pixels = Mat("YachtInstrumentMarks", new Color(.34f, .58f, .58f), .35f, 0f, null, null, new Color(.12f, .28f, .26f));
            foreach (int s in new[] { -1, 1 })
            {
                var screen = panel + tilt * new Vector3(-.044f, .015f, s * .48f);
                set[display].Bevel(screen, new Vector3(.016f, .27f, .66f), tilt, .007f);
                for (int row = 0; row < 3; row++)
                    set[pixels].RBox(screen + tilt * new Vector3(-.01f, .07f - row * .058f, -.09f), new Vector3(.004f, .009f, .34f - row * .04f), tilt);
                set[pixels].FaceDisc(screen + tilt * new Vector3(-.012f, .01f, .22f), .05f, 16, tilt * Vector3.left);
                YachtHelmChair(set, Y(-1.45f, floor, s * .72f), metal, leather, gasket);
            }
            var wheel = Y(-.59f, floor + .73f, -.52f);
            Tube(set[metal], Y(-.2f, floor + .73f, -.52f), wheel, .035f, 10);
            for (int k = 0; k < 24; k++)
            {
                Vector3 P(int i) => wheel + new Vector3(0, Mathf.Cos(i * Mathf.PI / 12f), Mathf.Sin(i * Mathf.PI / 12f)) * .18f;
                Tube(set[gasket], P(k), P(k + 1), .018f, 8);
                if (k % 8 == 0) Tube(set[metal], wheel, P(k), .012f, 8);
            }
            foreach (float z in new[] { .66f, .82f })
            {
                Tube(set[metal], Y(-.22f, floor + .55f, z), Y(-.43f, floor + .77f, z), .013f, 8);
                set[gasket].Soft(Y(-.43f, floor + .78f, z), new Vector3(.08f, .07f, .055f), .024f);
            }
            set[leather].Soft(Y(-3.65f, floor + .3f, 0), new Vector3(.7f, .5f, 3.25f), .09f);
            set[leather].Soft(Y(-3.92f, floor + .65f, 0), new Vector3(.17f, .55f, 3.25f), .07f);
            // A closed access hatch makes the upper deck's access legible without adding a new gameplay route.
            set[gasket].Bevel(Y(-2.7f, floor + .01f, 1.2f), new Vector3(.7f, .035f, .75f), Quaternion.identity, .016f);
            set[paint].Bevel(Y(-2.7f, floor + .03f, 1.2f), new Vector3(.64f, .025f, .69f), Quaternion.identity, .01f);
            set[metal].Bevel(Y(-2.45f, floor + .048f, 1.2f), new Vector3(.025f, .012f, .13f), Quaternion.identity, .004f);
        }

        static void YachtHelmChair(GeoSet set, Vector3 foot, Material metal, Material leather, Material gasket)
        {
            var r = Quaternion.LookRotation(Vector3.right);
            set[metal].RCylinder(foot + Vector3.up * .01f, .21f, .035f, 24);
            set[metal].RCylinder(foot + Vector3.up * .045f, .055f, .43f, 16);
            set[gasket].Soft(foot + Vector3.up * .46f, new Vector3(.54f, .08f, .52f), r, .03f);
            set[leather].Soft(foot + Vector3.up * .54f, new Vector3(.62f, .14f, .6f), r, .065f, .016f);
            set[leather].Soft(foot + new Vector3(-.24f, .83f, 0), new Vector3(.62f, .55f, .16f), r * Quaternion.Euler(-8f, 0, 0), .065f);
            foreach (int s in new[] { -1, 1 })
            {
                Tube(set[metal], foot + new Vector3(-.12f, .5f, s * .3f), foot + new Vector3(-.12f, .68f, s * .3f), .014f, 8);
                set[leather].Soft(foot + new Vector3(.03f, .7f, s * .3f), new Vector3(.065f, .07f, .48f), r, .026f);
            }
        }

        static Material YachtThread() => Mat("YachtUpholsteryPiping", new Color(.58f, .57f, .52f), .25f);

        static void YachtCushionPiping(Geo geo, Vector3 centre, Quaternion r, float halfWidth, float halfDepth)
        {
            const float radius = .055f;
            var points = new System.Collections.Generic.List<Vector3>();
            for (int corner = 0; corner < 4; corner++)
                for (int k = 0; k <= 4; k++)
                {
                    float angle = (corner * 90 + k * 22.5f) * Mathf.Deg2Rad;
                    float sx = corner == 0 || corner == 3 ? 1 : -1;
                    float sz = corner < 2 ? 1 : -1;
                    var p = new Vector3(sx * (halfWidth - radius) + Mathf.Cos(angle) * radius, 0,
                        sz * (halfDepth - radius) + Mathf.Sin(angle) * radius);
                    points.Add(centre + r * p);
                }
            for (int i = 0; i < points.Count; i++) Tube(geo, points[i], points[(i + 1) % points.Count], .0025f, 5, false);
        }

        static void YachtSofaDetails(GeoSet set, Vector3 foot, Vector3 facing, float length, Material ivory, Material navy)
        {
            var r = Quaternion.LookRotation(facing); var side = r * Vector3.right;
            for (int i = 0; i < 3; i++)
            {
                var c = foot + side * ((i - 1) * length / 3.2f) + Vector3.up * .562f + facing * .05f;
                YachtCushionPiping(set[YachtThread()], c, r, length / 6.6f - .06f, .29f);
            }
            foreach (int s in new[] { -1, 1 })
                set[navy].Soft(foot + side * (s * length * .32f) - facing * .24f + Vector3.up * .73f,
                    new Vector3(.39f, .36f, .16f), r * Quaternion.Euler(-12f, 0, s * 7f), .065f, .015f);
        }

        static void YachtSunpad(GeoSet set, Material ivory, float deck)
        {
            var seam = set[YachtThread()];
            for (int i = -1; i <= 1; i++)
            {
                var centre = L.OnYacht(9f, deck + .14f, i * 1.12f);
                set[ivory].Soft(centre, new Vector3(2.96f, .26f, 1.09f), Quaternion.identity, .09f, .02f);
                YachtCushionPiping(seam, centre + Vector3.up * .133f, Quaternion.identity, 1.39f, .455f);
            }
        }

        static void YachtCabinetDetails(GeoSet set, Material metal, float deck)
        {
            var timber = Flint(Mat("YachtCabinetWood", new Color(.64f, .6f, .54f), .4f), "Wood095", tiling: 1.8f, normalScale: .22f, contrast: .5f);
            for (int k = 0; k < 4; k++)
            {
                float z = -.44f * 3f + k * .88f;
                set[timber].Bevel(L.OnYacht(3.982f, deck + .44f, z), new Vector3(.025f, .7f, .82f), Quaternion.identity, .009f);
                Tube(set[metal], L.OnYacht(3.957f, deck + .73f, z - .12f), L.OnYacht(3.957f, deck + .73f, z + .12f), .009f, 8);
            }
            Tube(set[metal], L.OnYacht(3.89f, deck + .17f, -1.5f), L.OnYacht(3.89f, deck + .17f, 1.5f), .018f, 10);
            foreach (float z in new[] { -1.35f, 0f, 1.35f })
                Tube(set[metal], L.OnYacht(3.89f, deck + .17f, z), L.OnYacht(4.02f, deck + .17f, z), .012f, 8);
        }

        static void YachtCourtesyLights(GeoSet set, Transform root, Material gasket, Material paint, float deck)
        {
            var lens = Mat("YachtCourtesyLens", new Color(.7f, .47f, .23f), .6f, 0, null, null, new Color(.65f, .39f, .16f));
            for (int step = 2; step <= 6; step += 2)
                foreach (int s in new[] { -1, 1 })
                {
                    float y = Mathf.Lerp(L.YachtPlatform, deck, (step - .55f) / 7f), a = -17 + .3f * (step - 1);
                    set[gasket].Bevel(L.OnYacht(a - .006f, y, s * .72f), new Vector3(.018f, .06f, .14f), Quaternion.identity, .008f);
                    set[lens].Quad(L.OnYacht(a - .017f, y - .012f, s * .72f - .045f), L.OnYacht(a - .017f, y - .012f, s * .72f + .045f),
                        L.OnYacht(a - .017f, y + .012f, s * .72f + .045f), L.OnYacht(a - .017f, y + .012f, s * .72f - .045f), Vector3.left);
                }
            OffGrid(PointLight(root, "Yacht stair courtesy lighting", L.OnYacht(-16.3f, .65f, 0), new Color(1f, .72f, .4f), .15f, 2.2f));
        }

        static void YachtNavigationHardware(GeoSet set, Material metal, Material gasket, float roof)
        {
            foreach (int s in new[] { -1, 1 })
            {
                var lens = Mat(s > 0 ? "YachtPortLens" : "YachtStarboardLens", s > 0 ? new Color(.28f, .035f, .025f) : new Color(.025f, .23f, .09f), .85f);
                var p = L.OnYacht(4.35f, roof - .17f, s * 2.62f);
                set[metal].Bevel(p, new Vector3(.24f, .09f, .075f), Quaternion.identity, .02f);
                set[gasket].RBox(p + new Vector3(0, 0, s * .04f), new Vector3(.18f, .055f, .014f));
                set[lens].RBox(p + new Vector3(0, 0, s * .051f), new Vector3(.13f, .033f, .008f));
            }
        }
    }
}
#endif
