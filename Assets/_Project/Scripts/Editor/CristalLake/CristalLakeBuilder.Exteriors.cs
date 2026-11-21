#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;
using Box = System.ValueTuple<UnityEngine.Vector3, UnityEngine.Vector3, UnityEngine.Quaternion>;

namespace ProjectHollywood.Editor.CristalLake
{
    // The buildings' outsides (exterior pass, 2026-11-06): shingled roofs with a log ridge pole, bargeboards and purlin ends;
    // the lodge's timber entry gable over the steps, its dormers, shutters, twig porch rails, door lanterns and chimney crown;
    // the cabins' fieldstone chimneys, porch rails, shutters and woodpiles; the ranger station's porch roof, stovepipe and radio
    // mast; the creek footbridge's stone abutments, braced sides and lantern posts.
    public static partial class CristalLakeBuilder
    {
        static Material shutterGreen, flueClay, stumpRings, stumpHeart, stumpMid;

        static void ExteriorMaterials()
        {
            shutterGreen = Flint(Mat("ShutterGreen", new Color(.15f, .235f, .185f), .35f), "Wood095");
            flueClay = Mat("FlueClay", new Color(.52f, .28f, .19f), .25f);
            stumpRings = Mat("StumpRings", new Color(.48f, .4f, .31f), .15f);   // weathered end grain (.62/.48/.34 read as fresh-cut white in lamp and fire light)
            stumpHeart = Mat("StumpHeart", new Color(.27f, .2f, .145f), .12f);   // the cambium edge (EndGrain)
            stumpMid = Mat("StumpMid", new Color(.39f, .31f, .23f), .14f);   // a growth ring and the heart: soft, or the end reads as a target
        }

        // ---------------------------------------------------------------- roofs

        /// <summary>A roof plane (eave edge e0-e1, ridge edge r0-r1, facing <paramref name="n"/>) laid in overlapping courses: each
        /// course's lower edge stands a few centimetres proud, so the roof reads as rows of shingles instead of one flat sheet.</summary>
        static void ShingledPlane(Geo g, Vector3 e0, Vector3 e1, Vector3 r0, Vector3 r1, Vector3 n, int seed)
        {
            n.Normalize();
            float slope = Vector3.Distance(e0, r0);
            int courses = Mathf.Max(2, Mathf.RoundToInt(slope / .3f));
            var upSlope = (r0 - e0).normalized; var downFace = (-upSlope + n * .25f).normalized;
            for (int k = 0; k < courses; k++)
            {
                float t0 = k / (float)courses, t1 = (k + 1) / (float)courses;
                Vector3 a0 = Vector3.Lerp(e0, r0, t0), a1 = Vector3.Lerp(e1, r1, t0), b0 = Vector3.Lerp(e0, r0, t1), b1 = Vector3.Lerp(e1, r1, t1);
                float lip = .032f + .018f * Hash(k, seed, 77);
                g.Quad(a0 + n * lip, a1 + n * lip, b1, b0, n);
                g.Quad(a0, a1, a1 + n * lip, a0 + n * lip, downFace);
            }
        }

        /// <summary>The trim on a gable roof: a peeled-log ridge pole, a bargeboard down each rake at both gable ends, and purlin log
        /// ends standing out from the gable walls under the rakes.</summary>
        static void RoofTrim(GeoSet set, float x0, float z0, float x1, float z1, float eave, float ridgeY, float overhang, bool ridgeAlongX)
        {
            // In the roof's own frame: "a" runs along the ridge, "b" across it.
            bool ax = ridgeAlongX;
            float a0 = ax ? x0 : z0, a1 = ax ? x1 : z1, bm = ax ? (z0 + z1) * .5f : (x0 + x1) * .5f, half = (ax ? z1 - z0 : x1 - x0) * .5f + overhang;
            Vector3 P(float a, float y, float b) => ax ? new Vector3(a, y, b) : new Vector3(b, y, a);
            Tube(set[logEnd], P(a0 - overhang - .12f, ridgeY + .06f, bm), P(a1 + overhang + .12f, ridgeY + .06f, bm), .13f, 8);
            foreach (float a in new[] { a0 - overhang - .03f, a1 + overhang + .03f })
                foreach (int s in new[] { -1, 1 })
                {
                    var lo = P(a, eave - .06f, bm + s * half); var hi = P(a, ridgeY - .02f, bm);
                    set[planks].RBox((lo + hi) * .5f + Vector3.down * .12f, new Vector3(.06f, .3f, (hi - lo).magnitude + .1f), Quaternion.LookRotation((hi - lo).normalized, Vector3.up));
                }
            foreach (float t in new[] { .38f, .74f })
                foreach (int s in new[] { -1, 1 })
                {
                    float y = Mathf.Lerp(eave, ridgeY, t) - .24f, b = Mathf.Lerp(bm + s * half, bm, t);
                    Tube(set[logEnd], P(a0 + .1f, y, b), P(a0 - overhang - .3f, y, b), .11f, 7);
                    Tube(set[logEnd], P(a1 - .1f, y, b), P(a1 + overhang + .3f, y, b), .11f, 7);
                }
        }

        // ---------------------------------------------------------------- shared pieces

        /// <summary>A fascia or barge board along a roof edge from a to b (the roof surface line), its top just above the edge,
        /// <paramref name="outward"/> the way the edge faces; edges eased like every other board (RBox).</summary>
        static void RoofEdge(GeoSet set, Vector3 a, Vector3 b, Vector3 outward, float height = .17f)
        {
            var dir = b - a; float len = dir.magnitude; if (len < .05f) return; dir /= len;
            outward = (outward - dir * Vector3.Dot(outward, dir)).normalized;
            var rot = Quaternion.LookRotation(outward, Vector3.Cross(outward, dir));
            set[planks].RBox((a + b) * .5f + Vector3.down * (height * .5f - .025f) + outward * .028f, new Vector3(len + .05f, height, .055f), rot);
        }

        /// <summary>A pair of board-and-batten shutters either side of a window on a wall face, standing clear of the round logs.</summary>
        static void Shutters(GeoSet set, Face f, float u0, float u1, float sill, float head)
        {
            float w = Mathf.Min(.62f, (u1 - u0) * .5f + .05f), h = head - sill + .1f, y = (sill + head) * .5f;
            var r = f.Rot;
            foreach (float u in new[] { u0 - w * .5f - .06f, u1 + w * .5f + .06f })
            {
                set[shutterGreen].RBox(f.At(u, y, .2f), new Vector3(w, h, .045f), r);
                foreach (float k in new[] { -.36f, 0f, .36f }) set[shutterGreen].RBox(f.At(u, y + h * k, .235f), new Vector3(w - .06f, .08f, .025f), r);
                set[iron].RBox(f.At(u + (u < u0 ? w * .5f - .02f : -w * .5f + .02f), y + h * .3f, .22f), new Vector3(.04f, .04f, .05f), r);
            }
        }

        /// <summary>An iron-caged lantern on a wall face (its bulb on the mains, so it goes dark with the power).</summary>
        static void WallLantern(GeoSet set, Face f, float u, float y)
        {
            var r = f.Rot;
            set[iron].RBox(f.At(u, y + .18f, .14f), new Vector3(.08f, .04f, .26f), r);
            set[iron].RBox(f.At(u, y, .27f), new Vector3(.2f, .03f, .2f), r);
            set[iron].RBox(f.At(u, y + .34f, .27f), new Vector3(.24f, .04f, .24f), r);
            set[iron].RLathe(f.At(u, y + .36f, .27f), new[] { new Vector2(.12f, 0f), new Vector2(0f, .1f) }, 4, false, false, false, Mathf.PI * .25f);
            var side = f.along; var outward = f.outward;
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                set[iron].RBox(f.At(u, y + .17f, .27f) + side * (sx * .085f) + outward * (sz * .085f), new Vector3(.02f, .32f, .02f), r);
            set[glowWarm].RBox(f.At(u, y + .16f, .27f), new Vector3(.1f, .22f, .1f), r);
        }

        /// <summary>A pear-shaped bulb hanging from its socket at <paramref name="top"/> (scale 1 = about 7 cm tall).</summary>
        static void Bulb(GeoSet set, Material glow, Vector3 top, float scale = 1f)
        {
            float s = scale; int seg = s < .7f ? 4 : 6;
            set[blackPaint].RCylinder(top + Vector3.down * (.02f * s), .011f * s, .02f * s, seg, false);
            set[glow].RLathe(top + Vector3.down * (.082f * s), new[] { new Vector2(.006f * s, 0f), new Vector2(.022f * s, .014f * s), new Vector2(.027f * s, .034f * s), new Vector2(.019f * s, .054f * s), new Vector2(.011f * s, .062f * s) }, seg, false, true);
        }

        /// <summary>A shaggy fur rug (yaw turns its rx axis): a fan with a wobbling edge and a little pile in the middle, Flint's
        /// Carpet001 pile for its surface. <paramref name="centre"/> is the rug's edge height.</summary>
        static void FurRug(GeoSet set, Vector3 centre, float rx, float rz, float yaw, int seed)
        {
            var g = set[Flint(Mat("WhiteFurRug", new Color(.8f, .78f, .74f), .1f), "Carpet001", albedo: false, tiling: 3f, normalScale: 1.2f)];
            var r = Quaternion.Euler(0f, yaw, 0f); var mid = centre + Vector3.up * .014f;
            const int n = 40;
            Vector3 Edge(int k)
            {
                float a = k / (float)n * Mathf.PI * 2f;
                float w = 1f + .07f * Mathf.Sin(a * 7f + seed) + .04f * Mathf.Sin(a * 13f + seed * 2f) + .05f * (Hash(k % n, seed, 5) - .5f);
                return centre + r * new Vector3(Mathf.Cos(a) * rx * w, 0f, Mathf.Sin(a) * rz * w);
            }
            for (int i = 0; i < n; i++)
            {
                var e0 = Edge(i); var e1 = Edge(i + 1);
                var m0 = Vector3.Lerp(mid, e0, .82f) + Vector3.up * .004f; var m1 = Vector3.Lerp(mid, e1, .82f) + Vector3.up * .004f;
                g.Tri(mid, m0, m1, Vector3.up); g.Quad(m0, e0, e1, m1, Vector3.up);
            }
        }

        /// <summary>A post-and-rail run with X-braced twig panels between the rails (a rustic porch rail), with its collision.</summary>
        static void TwigRail(GeoSet set, List<Box> boxes, Vector3 a, Vector3 b, float floor, bool collide = true)
        {
            a.y = b.y = floor;
            var d = b - a; float len = d.magnitude; if (len < .3f) return; d /= len;
            Tube(set[logEnd], a + Vector3.up * .95f, b + Vector3.up * .95f, .06f, 6);
            Tube(set[logEnd], a + Vector3.up * .32f, b + Vector3.up * .32f, .045f, 6);
            int panels = Mathf.Max(1, Mathf.RoundToInt(len / 1.25f));
            for (int i = 0; i < panels; i++)
            {
                var p0 = a + d * (len * i / panels); var p1 = a + d * (len * (i + 1) / panels);
                Tube(set[logEnd], p0 + Vector3.up * .34f, p1 + Vector3.up * .93f, .025f, 4, false);
                Tube(set[logEnd], p1 + Vector3.up * .34f, p0 + Vector3.up * .93f, .025f, 4, false);
                if (i > 0) set[logEnd].RCylinder(p0, .05f, .95f, 6, false);
            }
            if (collide) boxes.Add(((a + b) * .5f + Vector3.up * .55f, new Vector3(.18f, 1.1f, len), Quaternion.LookRotation(d)));
        }

        /// <summary>A fieldstone chimney standing against a gable wall: a broad base to the eave, sloped shoulders, a slimmer stack up
        /// past the ridge, a stone crown and a clay flue pot.</summary>
        static void StoneChimney(GeoSet set, List<Box> boxes, Vector3 foot, Vector3 outward, float eave, float top, float baseWidth, float depth)
        {
            var r = Quaternion.LookRotation(outward);
            float sw = baseWidth * .62f, sd = depth * .86f;
            set[fieldStone].Bevel(foot + Vector3.up * (eave * .5f) + outward * depth * .5f, new Vector3(baseWidth, eave + .3f, depth), r, .05f);
            set[fieldStone].Bevel(foot + Vector3.up * (eave + .45f) + outward * depth * .47f, new Vector3(baseWidth * .82f, .62f, depth * .92f), r, .1f);
            set[fieldStone].Bevel(foot + Vector3.up * ((eave + .7f + top) * .5f) + outward * sd * .5f, new Vector3(sw, top - eave - .7f, sd), r, .04f);
            set[fieldStone].Bevel(foot + Vector3.up * (top + .06f) + outward * sd * .5f, new Vector3(sw + .16f, .12f, sd + .16f), r, .02f);
            set[flueClay].RCylinder(foot + Vector3.up * (top + .12f) + outward * sd * .5f, .1f, .38f, 8);
            boxes.Add((foot + Vector3.up * 1.3f + outward * depth * .5f, new Vector3(baseWidth, 2.6f, depth), r));
        }

        // ---------------------------------------------------------------- the lodge

        /// <summary>The lodge's front: the timber entry gable over the steps on its two big posts, the porch beam and braces, door
        /// lanterns, shutters, two lit dormers on the roof, the chimney's crown and pots.</summary>
        static void LodgeExterior(GeoSet set, List<Box> boxes, Transform house, float ridge, float roofLow, float roofHigh, float[] porchPosts)
        {
            var b = L.Lodge; var porch = L.LodgePorch; float floor = L.LodgeFloor, top = L.LodgeWallTop, z0 = b.minZ;
            float postZ = porch.minZ + .25f, shedFront = porch.minZ - .4f, shedSlope = (roofHigh - roofLow) / (z0 - shedFront);
            float mainEaveZ = z0 - .9f, mainEaveY = top + .02f, mainTan = Mathf.Tan(36f * Mathf.Deg2Rad);
            // Where a height on the entry gable's slope meets the roofs behind it: the porch shed, then the main roof.
            float ValleyZ(float h)
            {
                float shedAtEave = roofLow + (mainEaveZ - shedFront) * shedSlope;
                if (h <= shedAtEave) return shedFront + (h - roofLow) / shedSlope;
                if (h <= mainEaveY) return mainEaveZ;
                return mainEaveZ + (h - mainEaveY) / mainTan;
            }
            const float ex = 3.95f, pitch = 40f;
            float sin = Mathf.Sin(pitch * Mathf.Deg2Rad), cos = Mathf.Cos(pitch * Mathf.Deg2Rad), tan = sin / cos;
            float eaveY = roofLow + .03f, ridgeE = eaveY + tan * ex;
            float zf = shedFront - .3f, gz = shedFront + .02f, tz = zf + .16f;
            // The entry gable's two slopes, in shingle courses that run back until they meet the roofs behind.
            int courses = Mathf.RoundToInt(ex / cos / .3f);
            foreach (int s in new[] { -1, 1 })
            {
                var n = new Vector3(s * sin, cos, 0f);
                var downFace = (new Vector3(s * cos, -sin, 0f) + n * .25f).normalized;
                for (int k = 0; k < courses; k++)
                {
                    float w0 = ex * (1f - k / (float)courses), w1 = ex * (1f - (k + 1) / (float)courses);
                    float h0 = eaveY + tan * (ex - w0), h1 = eaveY + tan * (ex - w1);
                    float lip = .032f + .018f * Hash(k, s, 91);
                    var a0 = new Vector3(s * w0, h0, zf); var a1 = new Vector3(s * w0, h0, ValleyZ(h0) + .12f);
                    var b0 = new Vector3(s * w1, h1, zf); var b1 = new Vector3(s * w1, h1, ValleyZ(h1) + .12f);
                    set[shingle].Quad(a0 + n * lip, a1 + n * lip, b1, b0, n);
                    set[shingle].Quad(a0, a1, a1 + n * lip, a0 + n * lip, downFace);
                }
                set[ceilingWood].Quad(new Vector3(s * ex, eaveY - .1f, zf), new Vector3(s * ex, eaveY - .1f, gz), new Vector3(0f, ridgeE - .1f, gz), new Vector3(0f, ridgeE - .1f, zf), -n);
                set[shingle].Quad(new Vector3(s * ex, eaveY, zf), new Vector3(s * ex, eaveY, ValleyZ(eaveY) + .12f), new Vector3(s * ex, eaveY - .1f, ValleyZ(eaveY) + .12f), new Vector3(s * ex, eaveY - .1f, zf), new Vector3(s, 0f, 0f));
                // The front rake: a log bargeboard over the roof's edge.
                Tube(set[logEnd], new Vector3(s * (ex + .08f), eaveY - .14f, zf + .1f), new Vector3(0f, ridgeE - .1f, zf + .1f), .13f, 8);
            }
            Tube(set[logEnd], new Vector3(0f, ridgeE + .05f, zf - .1f), new Vector3(0f, ridgeE + .05f, ValleyZ(ridgeE) + .1f), .12f, 8);
            // The planked gable, its battens, and the truss in front of it: a tie beam, two queen posts, a collar, a king post.
            var tympanum = new List<Vector2> { new Vector2(-ex + .1f, eaveY - .02f), new Vector2(ex - .1f, eaveY - .02f), new Vector2(0f, ridgeE - .12f) };
            set[planks].RSlab(new Vector3(0f, 0f, gz), Vector3.right, Vector3.up, Vector3.back, .05f, tympanum);
            for (float x = -ex + .45f; x <= ex - .45f; x += .34f)
            {
                float yTop = eaveY - .15f + tan * (ex - Mathf.Abs(x) - .15f), yBot = eaveY + .02f;
                if (yTop - yBot > .12f) set[planks].RBox(new Vector3(x, (yTop + yBot) * .5f, gz - .065f), new Vector3(.04f, yTop - yBot, .03f));
            }
            float collarY = eaveY + 1.6f;
            Tube(set[logEnd], new Vector3(-ex - .1f, eaveY - .06f, tz), new Vector3(ex + .1f, eaveY - .06f, tz), .15f, 9);
            foreach (int s in new[] { -1, 1 }) Tube(set[logEnd], new Vector3(s * 1.85f, eaveY - .06f, tz), new Vector3(s * 1.85f, collarY, tz), .09f, 7);
            Tube(set[logEnd], new Vector3(-1.95f, collarY, tz), new Vector3(1.95f, collarY, tz), .1f, 7);
            Tube(set[logEnd], new Vector3(0f, collarY, tz), new Vector3(0f, ridgeE - .2f, tz), .1f, 7);
            // The lodge's name on the gable, framed & gently illuminated over the steps.
            set[signBoard].RBox(new Vector3(0f, eaveY + .62f, gz - .1f), new Vector3(3.35f, .56f, .05f));
            foreach (int sy in new[] { -1, 1 }) set[brass].RBox(new Vector3(0f, eaveY + .62f + sy * .27f, gz - .105f), new Vector3(3.39f, .028f, .06f));
            SignText(house, "CRISTAL LAKE LODGE", new Vector3(0f, eaveY + .62f, gz - .135f), 0f, .05f, new Color(.96f, .88f, .64f));
            Tube(set[iron], new Vector3(0f, eaveY + 1.05f, gz - .08f), new Vector3(0f, eaveY + 1.08f, gz - .48f), .016f, 4);
            set[iron].RLathe(new Vector3(0f, eaveY + 1.02f, gz - .48f), new[] { new Vector2(.14f, 0f), new Vector2(.04f, .08f) }, 8, false);
            Bulb(set, glowWarm, new Vector3(0f, eaveY + .99f, gz - .48f));
            PointLight(house, "Lodge entry gable light", new Vector3(0f, eaveY + .85f, gz - .65f), new Color(1f, .82f, .54f), .95f, 6.5f);
            // Louvered gable attic vents breaking up the East & West upper log gable walls.
            foreach (int sx in new[] { -1, 1 })
            {
                float gx = sx > 0 ? b.maxX + .03f : b.minX - .03f; float gy = top + 2.3f; float gzMid = (b.minZ + b.maxZ) * .5f;
                set[signBoard].RBox(new Vector3(gx, gy, gzMid), new Vector3(.05f, 1.05f, 1.45f));
                foreach (int sz in new[] { -1, 1 }) set[planks].RBox(new Vector3(gx + sx * .02f, gy, gzMid + sz * .72f), new Vector3(.07f, 1.15f, .09f));
                foreach (int sy in new[] { -1, 1 }) set[planks].RBox(new Vector3(gx + sx * .02f, gy + sy * .53f, gzMid), new Vector3(.07f, .09f, 1.54f));
                for (int k = -3; k <= 3; k++) set[planks].RBox(new Vector3(gx + sx * .025f, gy + k * .12f, gzMid), new Vector3(.04f, .05f, 1.32f), Quaternion.Euler(0f, 0f, sx * 22f));
            }
            // The two big entry posts on fieldstone piers either side of the steps, with knee braces up to the tie beam.
            foreach (int s in new[] { -1, 1 })
            {
                var foot = new Vector3(s * 3.3f, 0f, tz); float gy = Height(foot.x, foot.z);
                set[fieldStone].Bevel(new Vector3(foot.x, (gy - .1f + .7f) * .5f, foot.z), new Vector3(.5f, .8f - gy, .5f), Quaternion.identity, .05f);
                set[logEnd].RCylinder(foot + Vector3.up * .7f, .19f, eaveY - .2f - .7f, 10);
                boxes.Add((foot + Vector3.up * (eaveY * .5f), new Vector3(.5f, eaveY, .5f), Quaternion.identity));
                Tube(set[logEnd], new Vector3(s * 3.3f, eaveY - .85f, tz), new Vector3(s * 2.55f, eaveY - .12f, tz), .07f, 6);
            }
            // The porch beam along the post tops, and a knee brace each side of every post.
            Tube(set[logEnd], new Vector3(porch.minX - .3f, roofLow - .1f, postZ), new Vector3(porch.maxX + .3f, roofLow - .1f, postZ), .13f, 8);
            foreach (float x in porchPosts)
                foreach (int s in new[] { -1, 1 })
                    if (Mathf.Abs(x + s * .6f) < porch.maxX) Tube(set[logEnd], new Vector3(x, roofLow - .75f, postZ), new Vector3(x + s * .6f, roofLow - .14f, postZ), .05f, 5);
            // Lanterns by the front door, shutters on the front and west windows.
            var front = South(b.minX, z0);
            WallLantern(set, front, 14f - 1.05f, floor + 1.85f); WallLantern(set, front, 14f + 1.05f, floor + 1.85f);
            foreach (var (u0, u1) in new[] { (3.6f, 5.6f), (8.4f, 10.4f), (17.6f, 19.6f), (22.4f, 24.4f) }) Shutters(set, front, u0, u1, floor + .85f, floor + 2.45f);
            foreach (var (u0, u1) in new[] { (2.6f, 4f), (10.4f, 11.8f) }) Shutters(set, West(b.minX, b.maxZ), u0, u1, floor + .9f, floor + 2.3f);
            // Two shed dormers on the front slope, their windows lit (on the mains: they go dark in a power cut).
            float RoofY(float z) => mainEaveY + (z - mainEaveZ) * mainTan;
            var lit = Mat("LitWindow", new Color(1f, .72f, .42f), .9f, 0f, null, null, new Color(1.6f, .95f, .45f));
            foreach (float dx in new[] { -10.2f, 10.2f })
            {
                const float fz = 70.4f, hw = 1.45f, backZ = 73.15f;
                float yb = RoofY(fz), yt = yb + 1.25f, backY = RoofY(backZ), wy = (yb + yt) * .5f + .05f;
                set[planks].Quad(new Vector3(dx - hw, yb, fz), new Vector3(dx + hw, yb, fz), new Vector3(dx + hw, yt, fz), new Vector3(dx - hw, yt, fz), Vector3.back);
                foreach (int s in new[] { -1, 1 })
                    set[planks].Tri(new Vector3(dx + s * hw, yb, fz), new Vector3(dx + s * hw, yt, fz), new Vector3(dx + s * hw, backY, backZ), new Vector3(s, 0f, 0f));
                set[lit].RBox(new Vector3(dx, wy, fz - .02f), new Vector3(1.5f, .62f, .02f));
                set[frame].RBox(new Vector3(dx, wy, fz - .038f), new Vector3(1.54f, .035f, .03f));
                set[frame].RBox(new Vector3(dx, wy + .34f, fz - .04f), new Vector3(1.66f, .07f, .04f));
                set[frame].RBox(new Vector3(dx, wy - .34f, fz - .06f), new Vector3(1.72f, .07f, .08f));
                foreach (float k in new[] { -.78f, -.26f, .26f, .78f }) set[frame].RBox(new Vector3(dx + k, wy, fz - .04f), new Vector3(.05f, .72f, .04f));
                var dn = Vector3.Cross(Vector3.right, new Vector3(0f, backY + .1f - (yt + .03f), backZ - fz + .25f)).normalized; if (dn.y < 0) dn = -dn;
                ShingledPlane(set[shingle], new Vector3(dx - hw - .2f, yt + .03f, fz - .25f), new Vector3(dx + hw + .2f, yt + .03f, fz - .25f),
                    new Vector3(dx - hw - .2f, backY + .1f, backZ), new Vector3(dx + hw + .2f, backY + .1f, backZ), dn, 40 + (int)dx);
                set[ceilingWood].Quad(new Vector3(dx - hw - .2f, yt - .05f, fz - .25f), new Vector3(dx + hw + .2f, yt - .05f, fz - .25f), new Vector3(dx + hw + .2f, yt - .05f, fz), new Vector3(dx - hw - .2f, yt - .05f, fz), Vector3.down);
                set[planks].RBox(new Vector3(dx, yt - .02f, fz - .26f), new Vector3(hw * 2f + .45f, .16f, .05f));
            }
            // The chimney's crown and two clay pots.
            var chim = new Vector3(-6.6f, ridge + 1.5f, 72.4f);
            set[fieldStone].Bevel(chim + Vector3.up * .08f, new Vector3(1.8f, .16f, 1.7f), Quaternion.identity, .03f);
            foreach (float dz in new[] { -.3f, .3f }) set[flueClay].RCylinder(chim + new Vector3(0f, .16f, dz), .13f, .55f, 10);
        }

        // ---------------------------------------------------------------- the cabins

        /// <summary>A cabin's outside: a fieldstone chimney on the back gable (between the back windows), side rails and a beam on the
        /// porch, a lantern by the door, shutters, a woodpile and chopping block under the south eave.</summary>
        static void CabinExterior(GeoSet set, List<Box> boxes, int index, float x0, float x1, float z0, float z1, float c, float floor, float top, float ridge)
        {
            StoneChimney(set, boxes, new Vector3(x1 + .02f, 0f, c), Vector3.right, top - .2f, ridge + .75f, 1.25f, 1.05f);
            foreach (int s in new[] { -1, 1 })
            {
                TwigRail(set, boxes, new Vector3(x0 - 1.65f, 0f, c + s * 1.45f), new Vector3(x0 - .15f, 0f, c + s * 1.45f), floor);
                Tube(set[logEnd], new Vector3(x0 - 1.65f, floor + 2.0f, c + s * 1.45f), new Vector3(x0 - 1.65f, floor + 2.42f, c + s * .95f), .045f, 5);
            }
            Tube(set[logEnd], new Vector3(x0 - 1.65f, floor + 2.5f, c - 1.75f), new Vector3(x0 - 1.65f, floor + 2.5f, c + 1.75f), .1f, 7);
            WallLantern(set, West(x0, z1), 2.8f - .45f, floor + 1.7f);
            Shutters(set, South(x0, z0), 3.5f, 4.6f, floor + .95f, floor + 2.1f);
            Shutters(set, North(x1, z1), 5.6f, 6.7f, floor + .95f, floor + 2.1f);
            // A woodpile under the south eave (split logs, end grain out), a chopping block with the axe left in it.
            var pile = new Vector3(84.6f, 0f, z0 - .55f);
            for (int row = 0; row < 4; row++)
                for (int k = 0; k < 9; k++)
                {
                    if (row == 3 && (k < 2 || k > 6)) continue;
                    float x = pile.x - 1.05f + k * .26f + (row % 2) * .13f, y = .12f + row * .21f, r = .1f + .02f * Hash(k, row, index);
                    Tube(set[logBark], new Vector3(x, y, pile.z - .3f), new Vector3(x, y, pile.z + .3f), r, 6, false);
                    EndGrain(set, new Vector3(x, y, pile.z - .3f), r, 6, Vector3.back, k * .7f);
                }
            boxes.Add((pile + Vector3.up * .45f, new Vector3(2.5f, .9f, .65f), Quaternion.identity));
            var block = new Vector3(87.5f, 0f, z0 - 1f);
            ChoppingStump(set, block, .3f, .28f, .481f, logBark, 31 + index);
            boxes.Add((block + Vector3.up * .24f, new Vector3(.6f, .48f, .6f), Quaternion.identity));
            var tilt = Quaternion.Euler(-24f, 35f + index * 20f, 0f);
            ChoppingAxe(set, block + Vector3.up * .53f, tilt, .75f);
        }

        // ---------------------------------------------------------------- the ranger station

        /// <summary>The ranger station's outside: a shed roof over the porch, porch rails, lanterns by the door, shutters, the wood
        /// stove's pipe out through the roof, and the radio mast at the back with its guy wires and red light.</summary>
        static void RangerExterior(GeoSet set, List<Box> boxes, float x0, float x1, float z0, float z1, float floor, float top)
        {
            float px = x1 + 1.5f, loY = 2.66f, hiY = 2.87f, inX = x1 + .65f;
            foreach (float z in new[] { -79.8f, -76.2f })
            {
                set[logEnd].RCylinder(new Vector3(px, floor, z), .11f, loY - floor, 8);
                boxes.Add((new Vector3(px, (floor + loY) * .5f, z), new Vector3(.24f, loY - floor, .24f), Quaternion.identity));
                foreach (int s in new[] { -1, 1 }) Tube(set[logEnd], new Vector3(px, loY - .6f, z), new Vector3(px, loY - .12f, z + s * .45f), .04f, 5);
                TwigRail(set, boxes, new Vector3(px, 0f, z), new Vector3(x1 + .25f, 0f, z), floor);
            }
            Tube(set[logEnd], new Vector3(px, loY - .08f, -80.3f), new Vector3(px, loY - .08f, -75.7f), .09f, 7);
            ShingledPlane(set[shingle], new Vector3(px + .3f, loY, -80.4f), new Vector3(px + .3f, loY, -75.6f), new Vector3(inX, hiY, -80.4f), new Vector3(inX, hiY, -75.6f), new Vector3(.2f, 1f, 0f), 91);
            RoofEdge(set, new Vector3(px + .3f, loY, -80.4f), new Vector3(px + .3f, loY, -75.6f), Vector3.right, .14f);
            RoofEdge(set, new Vector3(px + .3f, loY, -80.4f), new Vector3(inX, hiY, -80.4f), Vector3.back, .14f);
            RoofEdge(set, new Vector3(px + .3f, loY, -75.6f), new Vector3(inX, hiY, -75.6f), Vector3.forward, .14f);
            set[ceilingWood].Quad(new Vector3(px + .3f, loY - .07f, -80.4f), new Vector3(px + .3f, loY - .07f, -75.6f), new Vector3(inX, hiY - .07f, -75.6f), new Vector3(inX, hiY - .07f, -80.4f), new Vector3(-.2f, -1f, 0f));
            var east = East(x1, z0);
            WallLantern(set, east, 2.95f, floor + 1.75f); WallLantern(set, east, 5.05f, floor + 1.75f);
            Shutters(set, South(x0, z0), 4f, 5.2f, floor + .95f, floor + 2.1f);
            Shutters(set, North(x1, z1), 4.4f, 5.6f, floor + .95f, floor + 2.1f);
            Shutters(set, east, 6f, 7f, floor + .95f, floor + 2.1f);
            // The wood stove's pipe out through the roof above it, with a storm collar and a rain cap.
            var pipe = new Vector3(-45.39f, 0f, -74.66f);
            float roofY = top + .02f + (pipe.x - (x0 - .7f)) * Mathf.Tan(30f * Mathf.Deg2Rad);
            set[iron].RCylinder(pipe + Vector3.up * (roofY - .2f), .08f, 1.25f, 10);
            set[iron].RCylinder(pipe + Vector3.up * roofY, .17f, .06f, 10);
            set[iron].RCylinder(pipe + Vector3.up * (roofY + 1.02f), .012f, .1f, 4);
            set[iron].RLathe(pipe + Vector3.up * (roofY + 1.1f), new[] { new Vector2(.2f, 0f), new Vector2(0f, .14f) }, 10);
            // The radio mast behind the station: a three-legged lattice braced to the wall, guy wires, a whip and a red light.
            var mast = new Vector3(-44.6f, 0f, z1 + 1.1f); mast.y = Height(mast.x, mast.z);
            const float mh = 9f, rad = .2f;
            var legs = new Vector3[3];
            for (int i = 0; i < 3; i++) { float a = (i * 120f + 90f) * Mathf.Deg2Rad; legs[i] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * rad; }
            for (int i = 0; i < 3; i++) Tube(set[steel], mast + legs[i], mast + legs[i] + Vector3.up * mh, .025f, 4, false);
            for (float y = 0f; y < mh - .5f; y += .6f)
                for (int i = 0; i < 3; i++) Tube(set[steel], mast + legs[i] + Vector3.up * y, mast + legs[(i + 1) % 3] + Vector3.up * (y + .6f), .012f, 3, false);
            set[steel].RBox(mast + Vector3.up * .05f, new Vector3(.6f, .1f, .6f));
            set[steel].RCylinder(mast + Vector3.up * mh, .02f, 2.4f, 5);
            set[glowRed].RBox(mast + Vector3.up * (mh + .05f), Vector3.one * .12f);
            Tube(set[steel], mast + Vector3.up * 2.6f, new Vector3(mast.x, 2.6f, z1 + .03f), .03f, 5);
            foreach (var off in new[] { new Vector3(3f, 0f, 1.6f), new Vector3(0f, 0f, 3.6f), new Vector3(-3.2f, 0f, 1.2f) })
            {
                var anchor = mast + off; anchor.y = Height(anchor.x, anchor.z);
                Tube(set[steel], mast + Vector3.up * (mh * .7f), anchor + Vector3.up * .1f, .008f, 3, false);
                set[iron].RBox(anchor + Vector3.up * .05f, new Vector3(.12f, .14f, .12f));
            }
            boxes.Add((mast + Vector3.up * 1.2f, new Vector3(.6f, 2.4f, .6f), Quaternion.identity));
        }

        // ---------------------------------------------------------------- the creek footbridge

        /// <summary>The footbridge's dressing: stone abutments at each bank, X-braces in the side rails, lantern posts at the corners.</summary>
        static void BridgeDressing(GeoSet set, Vector3 c, Vector3 dir, Vector3 side, float half, float width, float deckY)
        {
            var rot = Quaternion.LookRotation(dir);
            foreach (int s in new[] { -1, 1 })
            {
                var ab = c + dir * (s * (half - .2f)); ab.y = deckY - .65f;
                set[fieldStone].Bevel(ab, new Vector3(width + .7f, 1.1f, 1.2f), rot, .08f);
                var rail = c + side * (s * width * .52f);
                for (float u = -half; u < half - .1f; u += 2f)
                {
                    var a = rail + dir * u; var b = rail + dir * (u + 2f);
                    Tube(set[logEnd], a + Vector3.up * (deckY + .05f), b + Vector3.up * 1.1f, .04f, 5, false);
                    Tube(set[logEnd], b + Vector3.up * (deckY + .05f), a + Vector3.up * 1.1f, .04f, 5, false);
                }
                foreach (int e in new[] { -1, 1 })
                {
                    var post = rail + dir * (e * half); post.y = 0f;
                    set[logEnd].RCylinder(post + Vector3.up * (deckY - .1f), .1f, 1.75f - deckY, 7);
                    set[iron].RBox(post + Vector3.up * 1.67f, new Vector3(.2f, .03f, .2f), rot);
                    set[lanternGlow].RBox(post + Vector3.up * 1.79f, new Vector3(.11f, .2f, .11f), rot);
                    foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                        set[iron].RBox(post + Vector3.up * 1.79f + side * (sx * .075f) + dir * (sz * .075f), new Vector3(.02f, .24f, .02f), rot);
                    set[iron].RLathe(post + Vector3.up * 1.91f, new[] { new Vector2(.15f, 0f), new Vector2(0f, .1f) }, 4, false, false, false, Mathf.PI * .25f);
                }
            }
        }
    }
}
#endif
