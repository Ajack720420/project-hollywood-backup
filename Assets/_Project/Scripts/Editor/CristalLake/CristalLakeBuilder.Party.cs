#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;
using Box = System.ValueTuple<UnityEngine.Vector3, UnityEngine.Vector3, UnityEngine.Quaternion>;

namespace ProjectHollywood.Editor.CristalLake
{
    // The white party's marquee past its first pass (flat pyramids of canvas on bare poles): tension-peak canopies that sag
    // between the eave and each centre pole, scalloped valances with a gold rope, satin drapes tied back at every perimeter
    // pole, crystal chandeliers round the centre poles, a white-and-gold balloon arch at the lake-side entrance, white roses
    // on the tables, and the step-and-repeat on a truss behind velvet ropes. All render-only except the stanchions.
    public static partial class CristalLakeBuilder
    {
        /// <summary>One bay's canopy over x0..x1, z0..z1: the eave edge at <paramref name="eave"/>, rising concave to a peak at
        /// the bay's centre pole; both faces (smooth), the underside a shade darker.</summary>
        static void TensionCanopy(GeoSet set, float x0, float x1, float z0, float z1, float eave, float peak)
        {
            const int nx = 18, nz = 14;
            float xm = (x0 + x1) * .5f, zm = (z0 + z1) * .5f, hx = (x1 - x0) * .5f, hz = (z1 - z0) * .5f;
            var rows = new List<Vector3[]>();
            for (int i = 0; i <= nx; i++)
            {
                var row = new Vector3[nz + 1];
                for (int j = 0; j <= nz; j++)
                {
                    float x = Mathf.Lerp(x0, x1, i / (float)nx), z = Mathf.Lerp(z0, z1, j / (float)nz);
                    float u = Mathf.Abs(x - xm) / hx, v = Mathf.Abs(z - zm) / hz;
                    float super = Mathf.Pow(Mathf.Pow(u, 4f) + Mathf.Pow(v, 4f), .25f);
                    float d = Mathf.Min(1f, .65f * Mathf.Max(u, v) + .35f * super);
                    row[j] = new Vector3(x, eave + (peak - eave) * Mathf.Pow(1f - d, 1.9f), z);
                }
                rows.Add(row);
            }
            set[canvas].Loft(rows, new Vector3(xm, eave - 6f, zm));
            var underMat = CanvasMaterial("MarqueeCanvasUnder", new Color(.7f, .68f, .64f));
            underMat.SetFloat("_Smoothness", .03f);
            set[underMat].Loft(rows, new Vector3(xm, peak + 8f, zm));
        }

        /// <summary>A scalloped valance hanging from the eave along a to b, a gold rope along its top.</summary>
        static void ScallopValance(GeoSet set, Vector3 a, Vector3 b, Vector3 outward)
        {
            var d = b - a; float len = d.magnitude; var dir = d / len;
            const float period = 1.1f; int slices = Mathf.CeilToInt(len / period) * 8;
            var under = CanvasMaterial("MarqueeCanvasUnder", new Color(.74f, .72f, .69f));
            for (int i = 0; i < slices; i++)
            {
                float u0 = len * i / slices, u1 = len * (i + 1) / slices;
                float f0 = (u0 % period) / period, f1 = (u1 % period) / period; if (f1 < f0) f1 = 1f;
                float b0 = .22f + .16f * Mathf.Sin(Mathf.PI * f0), b1 = .22f + .16f * Mathf.Sin(Mathf.PI * f1);
                Vector3 p0 = a + dir * u0 + outward * .03f, p1 = a + dir * u1 + outward * .03f;
                set[canvas].Quad(p0, p1, p1 + Vector3.down * b1, p0 + Vector3.down * b0, outward);
                set[under].Quad(p0, p1, p1 + Vector3.down * b1, p0 + Vector3.down * b0, -outward);
            }
            Tube(set[gold], a + outward * .05f + Vector3.down * .03f, b + outward * .05f + Vector3.down * .03f, .018f, 5);
            for (float u = 0f; u <= len + .01f; u += period)
            {
                var p = a + dir * u + outward * .06f;
                set[gold].RCylinder(p + Vector3.down * .42f, .025f, .12f, 6);
                set[gold].RBlob(p + Vector3.down * .27f, new Vector3(.03f, .04f, .03f), 2, 6);
            }
        }

        /// <summary>A satin drape hung from the eave at a perimeter pole, tied back to it at shoulder height, pooling at the foot.</summary>
        static void PoleDrape(GeoSet set, Vector3 foot, float eave, Vector3 outward)
        {
            var along = Vector3.Cross(Vector3.up, outward);
            var satin = Mat("DrapeSatin", new Color(.88f, .87f, .84f), .55f);
            const int rowsN = 12, across = 9; float tie = foot.y + 1.25f;
            var rows = new List<Vector3[]>();
            for (int r = 0; r <= rowsN; r++)
            {
                float y = Mathf.Lerp(eave - .18f, foot.y + .02f, r / (float)rowsN);
                float half = y >= tie ? Mathf.Lerp(.09f, .46f, Mathf.InverseLerp(tie, eave - .12f, y)) : Mathf.Lerp(.09f, .32f, Mathf.InverseLerp(tie, foot.y, y));
                var row = new Vector3[across];
                for (int k = 0; k < across; k++)
                {
                    float s = k / (float)(across - 1) * 2f - 1f;
                    float fold = Mathf.Sin(s * Mathf.PI * 2f) * half * .18f;
                    row[k] = new Vector3(foot.x, y, foot.z) + outward * (.07f + fold) + along * (s * half);
                }
                rows.Add(row);
            }
            set[satin].Loft(rows, foot + Vector3.up * 1.5f - outward * 1.5f);
            set[satin].Loft(rows, foot + Vector3.up * 1.5f + outward * 2.5f);
            // The tie-back: a gold cord round the gathered satin.
            var t = new Vector3(foot.x, tie, foot.z) + outward * .09f;
            Tube(set[gold], t - along * .1f, t + along * .1f, .02f, 5);
            set[gold].RBlob(t + outward * .06f + Vector3.down * .06f, new Vector3(.03f, .07f, .03f), 2, 6);
        }

        /// <summary>A cut-crystal pendeloque hanging from <paramref name="top"/>: a hexagonal teardrop, faceted (flat-lit) so it
        /// catches the light in planes. (The chandeliers' drops were glowing square sticks.)</summary>
        static void CrystalDrop(GeoSet set, Material crystal, Vector3 top, float len, float twist)
        {
            float w = Mathf.Clamp(len * .2f, .012f, .028f);
            set[crystal].Lathe(top + Vector3.down * len, new[] { new Vector2(0f, 0f), new Vector2(w, len * .38f), new Vector2(w * .55f, len * .86f), new Vector2(.004f, len) }, 6, true, false, false, twist);
            set[brass].RBox(top + Vector3.down * .006f, new Vector3(.006f, .012f, .006f));
        }

        /// <summary>A chandelier candle on its bobeche: a cream sleeve and a flame-shaped bulb (were bare glowing boxes).</summary>
        static void ChandelierCandle(GeoSet set, Vector3 foot, float height = .07f)
        {
            set[cream].RCylinder(foot, .012f, height, 8);
            set[glowWarm].Lathe(foot + Vector3.up * (height + .004f), new[] { new Vector2(0f, 0f), new Vector2(.011f, .012f), new Vector2(.008f, .03f), new Vector2(0f, .048f) }, 8, false, false, true);
        }

        /// <summary>A two-tier crystal chandelier ringing a tent pole at <paramref name="centre"/>.</summary>
        static void PoleChandelier(GeoSet set, Vector3 centre)
        {
            var crystal = Mat("Crystal", new Color(1f, .95f, .85f), .95f, 0f, null, null, new Color(2.6f, 2.2f, 1.6f));
            foreach (var (r, y, drops) in new[] { (.62f, 0f, 16), (.38f, .34f, 10) })
            {
                var c = centre + Vector3.up * y;
                for (int k = 0; k < 16; k++)
                {
                    float a0 = k / 16f * Mathf.PI * 2f, a1 = (k + 1) / 16f * Mathf.PI * 2f;
                    Tube(set[brass], c + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * r, c + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * r, .014f, 4, false);
                }
                for (int k = 0; k < 4; k++) { float a = k * Mathf.PI * .5f; Tube(set[brass], c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r, c + new Vector3(Mathf.Cos(a), .2f, Mathf.Sin(a)) * .11f, .01f, 4, false); }
                for (int k = 0; k < drops; k++)
                {
                    float a = (k + .5f) / drops * Mathf.PI * 2f; var p = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                    float len = .1f + (k % 3) * .05f;
                    CrystalDrop(set, crystal, p + Vector3.down * .015f, len, a);
                    if (k % 2 == 0) { set[brass].RCylinder(p, .022f, .03f, 8); ChandelierCandle(set, p + Vector3.up * .03f); }
                }
            }
            set[brass].RCylinder(centre + Vector3.up * .5f, .14f, .05f, 10);
        }

        /// <summary>A balloon arch over an entrance: clusters of white, gold and pearl balloons up a half-circle from foot to foot.</summary>
        static void BalloonArch(GeoSet set, Vector3 left, Vector3 right, float height)
        {
            var mats = new[] { Mat("BalloonWhite", new Color(.93f, .93f, .9f), .8f), Mat("BalloonGold", new Color(.95f, .76f, .38f), .85f, .9f), Mat("BalloonPearl", new Color(.9f, .86f, .8f), .9f, .3f) };
            var r = new System.Random(4207);
            float F(float a, float b) => (float)(a + r.NextDouble() * (b - a));
            var mid = (left + right) * .5f; var half = (right - left) * .5f; var side = Vector3.Cross(Vector3.up, half.normalized);
            const int n = 30;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n, ang = t * Mathf.PI;
                var p = mid - half * Mathf.Cos(ang) + Vector3.up * (Mathf.Sin(ang) * height + .2f);
                for (int k = 0; k < 3; k++)
                {
                    float s = F(.14f, .19f);
                    var o = side * F(-.13f, .13f) + Vector3.up * F(-.09f, .09f) + half.normalized * F(-.08f, .08f);
                    set[mats[(i + k) % 3]].RBlob(p + o, new Vector3(s, s * 1.15f, s), 4, 8);
                }
            }
            // Weighted base clusters anchoring both feet of the arch (no stray high-floating single balloons).
            foreach (var f in new[] { left, right })
                for (int k = 0; k < 4; k++)
                {
                    float a = k / 4f * Mathf.PI * 2f;
                    var b = f + new Vector3(Mathf.Cos(a) * .22f, .24f + (k % 2) * .22f, Mathf.Sin(a) * .22f);
                    set[mats[k % 3]].RBlob(b, new Vector3(.18f, .21f, .18f), 4, 8);
                }
        }

        /// <summary>White roses in a glass vase (a table centrepiece).</summary>
        static void Roses(GeoSet set, Vector3 at)
        {
            set[glass].RCylinder(at, .06f, .2f, 10);
            var rose = Mat("WhiteRose", new Color(.94f, .93f, .9f), .3f); var leaf = Mat("RoseLeaf", new Color(.12f, .22f, .1f), .3f);
            var r = new System.Random(Mathf.RoundToInt(at.x * 13f + at.z * 7f));
            for (int k = 0; k < 9; k++)
            {
                float a = k / 9f * Mathf.PI * 2f, d = k == 0 ? 0f : .09f;
                var p = at + new Vector3(Mathf.Cos(a) * d, .26f + (float)r.NextDouble() * .05f, Mathf.Sin(a) * d);
                set[rose].RBlob(p, new Vector3(.045f, .04f, .045f), 3, 7);
                if (k % 2 == 1) set[leaf].RBlob(p + new Vector3(Mathf.Cos(a) * .05f, -.05f, Mathf.Sin(a) * .05f), new Vector3(.04f, .012f, .025f), 2, 6);
            }
        }

        /// <summary>The marquee and lawn dressing over PartyLawn's first pass.</summary>
        static void PartyDressing(GeoSet set, List<Box> boxes, float eave, float peak)
        {
            var m = L.Marquee; float zm = (m.minZ + m.maxZ) * .5f;
            for (int bay = 0; bay < 3; bay++)
            {
                float bx0 = m.minX + bay * (m.maxX - m.minX) / 3f, bx1 = bx0 + (m.maxX - m.minX) / 3f;
                TensionCanopy(set, bx0, bx1, m.minZ, m.maxZ, eave, peak);
                var pole = new Vector3((bx0 + bx1) * .5f, 0f, zm);
                set[chrome()].RLathe(pole + Vector3.up * (peak - .02f), new[] { new Vector2(.12f, 0f), new Vector2(.08f, .1f), new Vector2(.03f, .32f), new Vector2(0f, .36f) }, 10);
                PoleChandelier(set, pole + Vector3.up * 3.65f);
                set[whitePaint].RCylinder(pole, .32f, .06f, 14);
            }
            ScallopValance(set, new Vector3(m.minX, eave, m.minZ), new Vector3(m.maxX, eave, m.minZ), Vector3.back);
            ScallopValance(set, new Vector3(m.maxX, eave, m.maxZ), new Vector3(m.minX, eave, m.maxZ), Vector3.forward);
            ScallopValance(set, new Vector3(m.minX, eave, m.maxZ), new Vector3(m.minX, eave, m.minZ), Vector3.left);
            ScallopValance(set, new Vector3(m.maxX, eave, m.minZ), new Vector3(m.maxX, eave, m.maxZ), Vector3.right);
            for (float x = m.minX; x <= m.maxX + .01f; x += (m.maxX - m.minX) / 3f)
                foreach (float z in new[] { m.minZ, m.maxZ })
                {
                    var foot = new Vector3(x, Height(x, z), z);
                    PoleDrape(set, foot, eave, z < zm ? Vector3.back : Vector3.forward);
                    set[whitePaint].RCylinder(foot, .22f, .08f, 12);
                    set[chrome()].RCylinder(foot + Vector3.up * (eave - foot.y - .02f), .09f, .06f, 8);
                }
            // The balloon arch at the lake-side entrance, roses on the high-tops and the lounge tables.
            float archZ = m.minZ - .6f;
            BalloonArch(set, new Vector3(-2.4f, Height(-2.4f, archZ), archZ), new Vector3(2.4f, Height(2.4f, archZ), archZ), 3.2f);
            foreach (var p in new[] { new Vector3(-6f, 1.085f, 63.6f), new Vector3(6f, 1.085f, 63.6f), new Vector3(-7.3f, .45f, 57.5f), new Vector3(7.3f, .45f, 57.5f), new Vector3(-7.3f, .45f, 61f), new Vector3(-21.6f, .83f, 58.4f) })
                Roses(set, p);
            // The step-and-repeat on a silver truss, twin top truss spot hoods, velvet ropes on brass stanchions in front of it.
            var rot = Quaternion.Euler(0f, 20f, 0f); float cy = Height(18f, 59.5f); var c = new Vector3(18f, cy, 59.5f);
            var front = rot * Vector3.back; var side = rot * Vector3.right;
            foreach (int s in new[] { -1, 1 })
            {
                var post = c + side * (s * 2.35f);
                for (int k = 0; k < 3; k++)
                {
                    float a = k / 3f * Mathf.PI * 2f; var o = rot * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * .09f;
                    Tube(set[chrome()], post + o, post + o + Vector3.up * 2.9f, .015f, 4, false);
                }
                set[chrome()].RBox(post + Vector3.up * .02f, new Vector3(.5f, .04f, .5f), rot);
            }
            for (int k = 0; k < 2; k++)
                Tube(set[chrome()], c - side * 2.35f + Vector3.up * (2.8f + k * .12f), c + side * 2.35f + Vector3.up * (2.8f + k * .12f), .02f, 5);
            foreach (float sx in new[] { -1.35f, 1.35f })
            {
                var spot = c + side * sx + front * .48f + Vector3.up * 2.86f;
                Tube(set[blackPaint], c + side * sx + Vector3.up * 2.86f, spot, .014f, 4, false);
                set[blackPaint].RCylinder(spot + Vector3.down * .08f, .055f, .12f, 8);
                set[glowWarm].FaceDisc(spot + Vector3.down * .085f, .042f, 8, Vector3.down);
            }
            var stands = new List<Vector3>();
            foreach (float u in new[] { -1.8f, 0f, 1.8f })
            {
                var p = c + front * 1.5f + side * u; p.y = Height(p.x, p.z);
                set[brass].RCylinder(p, .16f, .03f, 12);
                set[brass].RCylinder(p, .025f, .95f, 6);
                set[brass].RBlob(p + Vector3.up * .98f, new Vector3(.045f, .045f, .045f), 3, 8);
                boxes.Add((p + Vector3.up * .5f, new Vector3(.3f, 1f, .3f), Quaternion.identity));
                stands.Add(p + Vector3.up * .92f);
            }
            for (int i = 0; i + 1 < stands.Count; i++)
            {
                var pts = Sag(stands[i], stands[i + 1], .22f, 10);
                for (int k = 0; k + 1 < pts.Count; k++) Tube(set[velvet], pts[k], pts[k + 1], .022f, 5, false);
            }
        }
    }
}
#endif
