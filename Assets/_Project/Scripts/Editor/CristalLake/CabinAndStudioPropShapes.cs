#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Editor.WhiteParty;
using UnityEngine;

namespace ProjectHollywood.Editor.CristalLake
{
    /// <summary>
    /// Detailed replacement meshes for the four Studio Cabins' acoustic guitars on stands, vocal booth condenser microphones,
    /// and the five studio mixing desks & monitor speakers (Lodge Control Room + four Studio Cabins).
    /// </summary>
    public static class CabinAndStudioPropShapes
    {
        static void Append(Geo target, Mesh mesh)
        {
            try { target.AppendIndexed(mesh); }
            finally { Object.DestroyImmediate(mesh); }
        }

        // ---------------------------------------------------------------- 1. Cabin Acoustic Guitar on Stand (4 cabins)

        public static Bounds GuitarSearchBounds(Vector3 foot) =>
            new Bounds(foot + new Vector3(0f, .76f, 0f), new Vector3(.88f, 1.62f, .88f));

        public static Bounds GuitarClearanceBounds(Vector3 foot) =>
            new Bounds(foot + new Vector3(0f, .78f, 0f), new Vector3(.94f, 1.68f, .94f));

        static Quaternion GuitarRot(float yaw) => Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(-12f, 0f, 0f);

        static Vector2 GuitarContour(float theta)
        {
            // theta in [0, 2*PI): y runs from .165f (tailblock) to .755f (neck block).
            float c = Mathf.Cos(theta), s = Mathf.Sin(theta);
            float u = (1f - c) * .5f; // 0 at bottom, 1 at top
            float y = Mathf.Lerp(.165f, .755f, u);
            float lowerBout = .072f * Mathf.Exp(-Mathf.Pow((u - .25f) / .22f, 2f));
            float waistPinch = -.058f * Mathf.Exp(-Mathf.Pow((u - .56f) / .13f, 2f));
            float upperBout = .038f * Mathf.Exp(-Mathf.Pow((u - .80f) / .18f, 2f));
            float x = s * (.165f + lowerBout + waistPinch + upperBout);
            return new Vector2(x, y);
        }

        public static Mesh GuitarBody(Vector3 foot, float yaw)
        {
            var g = new Geo(.5f);
            var r = GuitarRot(yaw);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);
            Vector3 right = r * Vector3.right, up = r * Vector3.up, fwd = r * Vector3.forward;

            // Smooth 40-station figure-8 dreadnought/OM body outline.
            const int N = 40;
            var outline = new List<Vector2>(N);
            var inset = new List<Vector2>(N);
            for (int i = 0; i < N; i++)
            {
                float th = i / (float)N * Mathf.PI * 2f;
                var pt = GuitarContour(th);
                outline.Add(pt);
                inset.Add(new Vector2(pt.x * .94f, .46f + (pt.y - .46f) * .965f));
            }

            // Soundboard (front at z = +.049f) and back plate (at z = -.049f) with chamfered binding rim.
            float zFront = .049f, zFrontEdge = .042f, zBackEdge = -.042f, zBack = -.049f;
            g.Shape(foot + fwd * zFront, right, up, inset, fwd);
            g.Shape(foot + fwd * zBack, right, up, inset, -fwd);

            // Smooth-shaded rib sides and top/back binding bevels around the figure-8 waist.
            var sideRows = new List<Vector3[]>
            {
                new Vector3[N + 1],
                new Vector3[N + 1],
                new Vector3[N + 1],
                new Vector3[N + 1],
            };
            for (int i = 0; i <= N; i++)
            {
                var o = outline[i % N];
                var ins = inset[i % N];
                sideRows[0][i] = P(ins.x, ins.y, zBack);
                sideRows[1][i] = P(o.x, o.y, zBackEdge);
                sideRows[2][i] = P(o.x, o.y, zFrontEdge);
                sideRows[3][i] = P(ins.x, ins.y, zFront);
            }
            g.Loft(sideRows, P(0f, .42f, 0f));

            // Contoured dovetail neck heel at the top block (y = .74f.. .80f).
            g.Bevel(P(0f, .765f, .004f), new Vector3(.052f, .055f, .062f), r, .012f);

            return g.ToMesh("CabinAcousticGuitarBody");
        }

        public static Mesh GuitarNeckHeadAndBridge(Vector3 foot, float yaw)
        {
            var g = new Geo(.5f);
            var p = new PropMesh();
            var r = GuitarRot(yaw);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);

            // Sculpted belly-style rosewood bridge on the lower bout soundboard (z = .049f.. .058f).
            g.Bevel(P(0f, .305f, .051f), new Vector3(.136f, .028f, .008f), r, .003f);
            g.Bevel(P(0f, .308f, .054f), new Vector3(.086f, .016f, .009f), r, .003f);

            // Rounded D-profile neck shaft tapering from nut (y = 1.25f) to heel (y = .77f).
            p.Tube(new[]
            {
                P(0f, .76f, .016f),
                P(0f, .92f, .020f),
                P(0f, 1.10f, .021f),
                P(0f, 1.255f, .021f),
            }, new[] { .024f, .021f, .0195f, .0185f }, 12, true);

            // Rosewood fingerboard extending from the soundhole rim (y = .61f) to the nut (y = 1.255f).
            g.Bevel(P(0f, .932f, .038f), new Vector3(.048f, .645f, .014f), r, .004f);

            // Tilted flared 3x3 headstock (tilted back -9 deg from neck plane) with volute at nut.
            var headRot = r * Quaternion.Euler(9f, 0f, 0f);
            Vector3 H(float x, float y, float z) => P(0f, 1.255f, .026f) + headRot * new Vector3(x, y, z);
            g.Bevel(H(0f, .082f, 0f), new Vector3(.068f, .165f, .016f), headRot, .005f);
            foreach (int sx in new[] { -1, 1 })
                g.Bevel(H(sx * .031f, .082f, 0f), new Vector3(.016f, .148f, .016f), headRot * Quaternion.Euler(0f, 0f, sx * -3f), .004f);

            Append(g, p.ToMesh("GuitarNeckParts"));
            return g.ToMesh("CabinAcousticGuitarNeck");
        }

        public static Mesh GuitarStandAndSoundhole(Vector3 foot, float yaw)
        {
            var g = new Geo(.5f);
            var p = new PropMesh();
            var r = GuitarRot(yaw);
            var s = Quaternion.Euler(0f, yaw, 0f);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);
            Vector3 S(float x, float y, float z) => foot + s * new Vector3(x, y, z);
            Vector3 fwd = r * Vector3.forward, right = r * Vector3.right, up = r * Vector3.up;

            // 28-segment circular soundhole recess + concentric decorative rosette ring on the soundboard.
            var holeCenter = P(0f, .555f, .0505f);
            const int segs = 28;
            for (int i = 0; i < segs; i++)
            {
                float a0 = i / (float)segs * Mathf.PI * 2f, a1 = (i + 1) / (float)segs * Mathf.PI * 2f;
                Vector3 d0 = right * Mathf.Cos(a0) + up * Mathf.Sin(a0);
                Vector3 d1 = right * Mathf.Cos(a1) + up * Mathf.Sin(a1);
                g.Tri(holeCenter, holeCenter + d0 * .046f, holeCenter + d1 * .046f, fwd);
                // Outer rosette ring (.051f to .056f).
                var rCenter = holeCenter + fwd * .0006f;
                g.Quad(rCenter + d0 * .051f, rCenter + d1 * .051f, rCenter + d1 * .056f, rCenter + d0 * .056f, fwd);
            }

            // Sculpted teardrop tortoise/black pickguard on the treble (+x) side of the soundhole.
            var pgOutline = new List<Vector2>();
            for (int i = 0; i < 18; i++)
            {
                float a = i / 18f * Mathf.PI * 2f;
                float px = .062f + Mathf.Cos(a) * .038f - Mathf.Sin(a) * .010f;
                float py = .485f + Mathf.Sin(a) * .068f;
                // Clip inner arc gracefully outside the soundhole rosette.
                Vector2 fromHole = new Vector2(px, py - .555f);
                if (fromHole.magnitude < .060f)
                {
                    fromHole = fromHole.normalized * .060f;
                    px = fromHole.x;
                    py = .555f + fromHole.y;
                }
                pgOutline.Add(new Vector2(px, py));
            }
            g.Shape(foot + fwd * .0508f, right, up, pgOutline, fwd);

            // Tubular steel A-frame guitar stand with rubber feet, crossbar, lower body cradle arms, and padded neck yoke.
            var apex = S(0f, .88f, -.165f);
            foreach (int sx in new[] { -1, 1 })
            {
                var legFoot = S(sx * .18f, .012f, .025f);
                var legTop = S(sx * .042f, .88f, -.165f);
                p.Rod(legFoot, legTop, .011f, .010f, 10);
                p.Ellipsoid(legFoot, new Vector3(.015f, .012f, .015f), 6, 10, s);

                // Forward lower cradle arms supporting the guitar's lower bout at y = .16f.
                var armBack = Vector3.Lerp(legFoot, legTop, .17f);
                var armFront = S(sx * .125f, .165f, .085f);
                var armTip = S(sx * .125f, .205f, .095f);
                p.Tube(new[] { armBack, armFront, armTip }, new[] { .009f, .010f, .009f }, 8, true);
            }
            // Rear third leg, horizontal A-frame crossbar, and upper neck yoke cradle.
            var backFoot = S(0f, .012f, -.32f);
            p.Rod(backFoot, apex, .011f, .010f, 10);
            p.Ellipsoid(backFoot, new Vector3(.015f, .012f, .015f), 6, 10, s);
            p.Rod(S(-.125f, .36f, -.05f), S(.125f, .36f, -.05f), .009f, .009f, 8);

            // Neck yoke post & U-cradle behind the guitar neck at y = .92f.
            var yokeBase = S(0f, .92f, -.09f);
            p.Rod(apex, yokeBase, .010f, .009f, 8);
            p.Tube(new[]
            {
                S(-.034f, .935f, -.040f),
                S(-.028f, .920f, -.078f),
                S(0f, .918f, -.092f),
                S(.028f, .920f, -.078f),
                S(.034f, .935f, -.040f),
            }, new[] { .008f, .009f, .009f, .009f, .008f }, 8, true);

            Append(g, p.ToMesh("GuitarStandParts"));
            return g.ToMesh("CabinAcousticGuitarStandAndRosette");
        }

        public static Mesh GuitarStringsAndHardware(Vector3 foot, float yaw)
        {
            var g = new Geo(.5f);
            var p = new PropMesh();
            var r = GuitarRot(yaw);
            var headRot = r * Quaternion.Euler(9f, 0f, 0f);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);
            Vector3 H(float x, float y, float z) => P(0f, 1.255f, .026f) + headRot * new Vector3(x, y, z);

            // Bone/chrome saddle strip on bridge and nut at top of fingerboard.
            g.Bevel(P(0f, .310f, .058f), new Vector3(.062f, .004f, .006f), r, .001f);
            g.Bevel(P(0f, 1.253f, .046f), new Vector3(.043f, .005f, .006f), r, .001f);

            // 14 fret wires along the fingerboard.
            for (int f = 1; f <= 14; f++)
            {
                float fy = 1.253f - .62f * (1f - Mathf.Pow(2f, -f / 12f));
                float fw = Mathf.Lerp(.042f, .048f, (1.253f - fy) / .62f);
                g.Box(P(0f, fy, .046f), new Vector3(fw, .0022f, .0025f), r);
            }

            // 6 strings running from bridge pins over saddle and nut to the 6 tuning posts on the headstock.
            for (int k = 0; k < 6; k++)
            {
                float bx = -.020f + k * .008f;
                float nx = -.0165f + k * .0066f;
                int side = k < 3 ? -1 : 1;
                int idx = k < 3 ? k : 5 - k;
                var postTop = H(side * .022f, .035f + idx * .042f, .016f);

                // Bridge pin bead.
                p.Ellipsoid(P(bx, .298f, .056f), Vector3.one * .0032f, 5, 8, r);
                // String segment from bridge to nut, and nut to tuning capstan.
                p.Rod(P(bx, .310f, .059f), P(nx, 1.253f, .048f), .0012f, .0011f, 6);
                p.Rod(P(nx, 1.253f, .048f), postTop, .0011f, .0011f, 6);
            }

            // 6 tuning machine capstans & side oval tuner buttons on the headstock.
            foreach (int sx in new[] { -1, 1 })
            {
                for (int idx = 0; idx < 3; idx++)
                {
                    float ty = .035f + idx * .042f;
                    p.Rod(H(sx * .022f, ty, .006f), H(sx * .022f, ty, .020f), .0035f, .0032f, 8);
                    p.Rod(H(sx * .028f, ty, 0f), H(sx * .048f, ty, 0f), .0025f, .0025f, 6);
                    p.Ellipsoid(H(sx * .052f, ty, 0f), new Vector3(.004f, .010f, .007f), 6, 10, headRot);
                }
            }

            Append(g, p.ToMesh("GuitarHardwareParts"));
            return g.ToMesh("CabinAcousticGuitarHardware");
        }

        // ---------------------------------------------------------------- 2. Cabin Vocal Booth Condenser Microphone (4 cabins)

        public static Bounds VocalBoothStandExpected(Vector3 boothAt) =>
            new Bounds(boothAt + new Vector3(0f, .80f, 0f), new Vector3(.12f, 1.56f, .12f));

        public static Bounds VocalBoothStandClearance(Vector3 boothAt) =>
            new Bounds(boothAt + new Vector3(-.02f, .84f, 0f), new Vector3(.36f, 1.66f, .36f));

        public static Mesh VocalBoothStand(Vector3 boothAt)
        {
            var p = new PropMesh();
            var baseFoot = boothAt + Vector3.up * .05f;

            // Weighted circular cast-iron floor base + telescoping shafts and clutch collars.
            p.Lathe(baseFoot, new[]
            {
                new Vector2(0f, 0f),
                new Vector2(.135f, 0f),
                new Vector2(.135f, .014f),
                new Vector2(.110f, .026f),
                new Vector2(.032f, .034f),
                new Vector2(.018f, .060f),
                new Vector2(0f, .060f),
            }, 20);

            p.Rod(baseFoot + Vector3.up * .05f, baseFoot + Vector3.up * .85f, .014f, .014f, 12);
            p.Lathe(baseFoot + Vector3.up * .83f, new[]
            {
                new Vector2(.014f, 0f),
                new Vector2(.021f, .008f),
                new Vector2(.021f, .042f),
                new Vector2(.011f, .050f),
            }, 14);
            p.Rod(baseFoot + Vector3.up * .87f, baseFoot + Vector3.up * 1.44f, .010f, .010f, 12);

            // Boom swivel clamp at top of stand + gooseneck pop filter facing west (-x) into the booth.
            var top = baseFoot + Vector3.up * 1.44f;
            p.SoftBox(top, new Vector3(.036f, .042f, .032f), .006f);

            var popCenter = boothAt + new Vector3(-.095f, 1.56f, 0f);
            p.Tube(new[]
            {
                baseFoot + new Vector3(0f, 1.34f, .012f),
                baseFoot + new Vector3(-.055f, 1.37f, .045f),
                baseFoot + new Vector3(-.095f, 1.43f, .020f),
                popCenter + new Vector3(0f, -.062f, 0f),
            }, new[] { .005f, .0045f, .0045f, .005f }, 8, true);

            p.Ring(popCenter, Vector3.right, .058f, .0055f, 22, 6);
            p.Lathe(popCenter - Vector3.right * .002f, new[]
            {
                new Vector2(0f, 0f),
                new Vector2(.054f, 0f),
                new Vector2(.054f, .004f),
                new Vector2(0f, .004f),
            }, 20, Quaternion.Euler(0f, 0f, -90f));

            return p.ToMesh("CabinVocalBoothMicStand");
        }

        public static Bounds VocalBoothMicExpected(Vector3 boothAt) =>
            new Bounds(boothAt + Vector3.up * 1.56f, new Vector3(.08f, .16f, .08f));

        public static Bounds VocalBoothMicClearance(Vector3 boothAt) =>
            new Bounds(boothAt + Vector3.up * 1.56f, new Vector3(.16f, .22f, .16f));

        public static Mesh VocalBoothMic(Vector3 boothAt)
        {
            var p = new PropMesh();
            var c = boothAt + Vector3.up * 1.56f;

            // Large-diaphragm studio condenser microphone body + rounded capsule headbasket.
            p.Lathe(c + Vector3.down * .075f, new[]
            {
                new Vector2(0f, 0f),
                new Vector2(.012f, 0f),
                new Vector2(.014f, .022f),
                new Vector2(.024f, .032f),
                new Vector2(.025f, .095f),
                new Vector2(.027f, .098f),
                new Vector2(.027f, .104f),
                new Vector2(.024f, .106f),
                new Vector2(.024f, .142f),
                new Vector2(.018f, .154f),
                new Vector2(0f, .158f),
            }, 20);

            // Dual-ring elastic spider suspension shock-mount cradle around the condenser body.
            p.Ring(c + Vector3.down * .030f, Vector3.up, .042f, .0035f, 18, 6);
            p.Ring(c + Vector3.up * .010f, Vector3.up, .042f, .0035f, 18, 6);
            for (int k = 0; k < 4; k++)
            {
                float a = (45f + k * 90f) * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                p.Rod(c + dir * .042f + Vector3.down * .032f, c + dir * .042f + Vector3.up * .012f, .003f, .003f, 6);
                p.Rod(c + dir * .041f + Vector3.down * .010f, c + dir * .025f + Vector3.down * .010f, .0022f, .0022f, 6);
            }

            return p.ToMesh("CabinVocalBoothCondenserMic");
        }

        // ---------------------------------------------------------------- 3. Studio Mixing Desk, Console Surface & Monitor Cones

        public static Bounds MixingDeskSpeakerConesExpected(Vector3 foot, Vector3 facing, float width)
        {
            var c = foot - facing * .4f;
            return new Bounds(c + Vector3.up * 1.08f - facing * .115f, new Vector3(width + .1f, .30f, .18f));
        }

        public static Bounds MixingDeskSpeakerConesClearance(Vector3 foot, Vector3 facing, float width)
        {
            var c = foot - facing * .4f;
            return new Bounds(c + Vector3.up * 1.12f - facing * .115f, new Vector3(width + .14f, .42f, .24f));
        }

        public static Mesh StudioMonitorsSpeakerCones(Vector3 foot, Vector3 facing, float width)
        {
            var g = new Geo(.5f);
            var p = new PropMesh();
            var r = Quaternion.LookRotation(facing);
            var side = r * Vector3.right;
            var c = foot - facing * .4f;
            var coneRot = r * Quaternion.Euler(90f, 0f, 0f);

            foreach (int s in new[] { -1, 1 })
            {
                var baffle = c + side * (s * (width * .5f - .15f)) - facing * .118f;

                // 7-inch lower woofer (outer bezel ring, half-roll rubber surround, concave cone, spherical center dust cap).
                var wooferAt = baffle + Vector3.up * 1.045f;
                p.Lathe(wooferAt, new[]
                {
                    new Vector2(.084f, -.004f),
                    new Vector2(.084f, .005f),
                    new Vector2(.072f, .006f),
                    new Vector2(.066f, .011f),
                    new Vector2(.056f, .004f),
                    new Vector2(.024f, -.010f),
                    new Vector2(.020f, -.002f),
                    new Vector2(.010f, .003f),
                    new Vector2(0f, .005f),
                }, 24, coneRot);

                // Upper 1.25-inch waveguide soft-dome tweeter.
                var tweeterAt = baffle + Vector3.up * 1.215f;
                p.Lathe(tweeterAt, new[]
                {
                    new Vector2(.045f, -.004f),
                    new Vector2(.045f, .004f),
                    new Vector2(.036f, .004f),
                    new Vector2(.016f, -.004f),
                    new Vector2(.014f, .003f),
                    new Vector2(.007f, .006f),
                    new Vector2(0f, .007f),
                }, 20, coneRot);

                // Lower dual bass-reflex port trims.
                foreach (int px in new[] { -1, 1 })
                    g.Bevel(baffle + side * (px * .048f) + Vector3.up * .952f, new Vector3(.048f, .016f, .010f), r, .003f);
            }

            Append(g, p.ToMesh("SpeakerConeParts"));
            return g.ToMesh("StudioMonitorSpeakerCones");
        }

        public static Bounds MixingConsoleExpected(Vector3 foot, Vector3 facing, float width)
        {
            var c = foot - facing * .4f;
            return new Bounds(c + Vector3.up * .83f, new Vector3(width, .28f, .78f));
        }

        public static Bounds MixingConsoleClearance(Vector3 foot, Vector3 facing, float width)
        {
            var c = foot - facing * .4f;
            return new Bounds(c + Vector3.up * .85f, new Vector3(width + .06f, .36f, .82f));
        }

        public static Mesh MixingConsoleSurface(Vector3 foot, Vector3 facing, float width)
        {
            var g = new Geo(.8f);
            var p = new PropMesh();
            var r = Quaternion.LookRotation(facing);
            var side = r * Vector3.right;
            var c = foot - facing * .4f;
            var slope = r * Quaternion.Euler(-14f, 0f, 0f);
            var consoleCenter = c + Vector3.up * .83f;
            Vector3 S(float x, float y, float z) => consoleCenter + slope * new Vector3(x, y, z);

            float innerW = width - .05f;
            // Main sloped channel-strip deck: top face stays at local y = +.029f so the 18 cream faders and 18 red LEDs sit flush on top.
            g.Bevel(S(0f, -.001f, 0f), new Vector3(innerW - .06f, .060f, .70f), slope, .010f);

            // Sculpted left and right raised console side cheeks.
            foreach (int sx in new[] { -1, 1 })
                g.Bevel(S(sx * (innerW * .5f - .022f), .014f, .01f), new Vector3(.044f, .092f, .74f), slope, .012f);

            // Padded engineer armrest bolster along the front (+z in slope frame) edge.
            g.Bevel(S(0f, .022f, .335f), new Vector3(innerW - .02f, .048f, .068f), slope, .016f);

            // Raised angled rear meter-bridge housing along the back (-z in slope frame) edge.
            g.Bevel(S(0f, .058f, -.295f), new Vector3(innerW - .06f, .068f, .11f), slope * Quaternion.Euler(18f, 0f, 0f), .012f);

            // 18 channel strip fader slot tracks & 2 rows of rotary EQ/aux pot knobs between faders (z ~ +.10) and LEDs (z ~ -.15).
            var knobRot = slope * Quaternion.Euler(0f, 0f, 0f);
            for (int i = 0; i < 18; i++)
            {
                float cx = (i - 8.5f) * (width - .3f) / 18f;
                // Fader track rib beside the fader slot.
                g.Box(S(cx, .030f, .105f), new Vector3(.006f, .004f, .13f), slope);
                // Two rotary EQ/aux pots per channel strip.
                foreach (float kz in new[] { -.03f, -.09f })
                {
                    p.Lathe(S(cx, .029f, kz), new[]
                    {
                        new Vector2(.009f, 0f),
                        new Vector2(.009f, .011f),
                        new Vector2(.007f, .013f),
                        new Vector2(0f, .013f),
                    }, 10, knobRot);
                }
            }

            Append(g, p.ToMesh("MixingConsoleParts"));
            return g.ToMesh("StudioMixingConsoleSurface");
        }

        public static Bounds MixingDeskBaseExpected(Vector3 foot, Vector3 facing, float width)
        {
            var c = foot - facing * .4f;
            return new Bounds(c + Vector3.up * .4f, new Vector3(width + .02f, .82f, .77f));
        }

        public static Bounds MixingDeskBaseClearance(Vector3 foot, Vector3 facing, float width)
        {
            var c = foot - facing * .4f;
            return new Bounds(c + Vector3.up * .47f, new Vector3(width + .04f, .96f, .79f));
        }

        public static Mesh MixingDeskBase(Vector3 foot, Vector3 facing, float width)
        {
            var g = new Geo(1.0f);
            var p = new PropMesh();
            var r = Quaternion.LookRotation(facing);
            var side = r * Vector3.right;
            var c = foot - facing * .4f;
            Vector3 P(float x, float y, float z) => c + r * new Vector3(x, y, z);

            float pedW = Mathf.Clamp(width * .23f, .46f, .64f);
            float pedX = width * .5f - pedW * .5f;

            // Upper full-width desktop bridge slab supporting the console (y = .71f.. .80f).
            g.Bevel(P(0f, .755f, 0f), new Vector3(width, .09f, .75f), r, .016f);

            // Recessed rear modesty / acoustic cable-management panel leaving an open central kneehole for the producer chair.
            float kneeW = width - pedW * 2f + .02f;
            g.Bevel(P(0f, .38f, -.26f), new Vector3(kneeW, .68f, .09f), r, .014f);
            // Footrest stretcher bar across the lower kneehole bay.
            p.Rod(P(-kneeW * .48f, .14f, -.08f), P(kneeW * .48f, .14f, -.08f), .018f, .018f, 10);

            // Left and right 19-inch studio outboard gear rack pedestals with 4 rack units & pull handles each.
            foreach (int sx in new[] { -1, 1 })
            {
                float px = sx * pedX;
                g.Bevel(P(px, .36f, -.01f), new Vector3(pedW, .72f, .73f), r, .018f);
                // Side cheek frame around the front rack bay (+z).
                g.Bevel(P(px - sx * (pedW * .5f - .025f), .36f, .355f), new Vector3(.05f, .68f, .03f), r, .006f);
                g.Bevel(P(px + sx * (pedW * .5f - .025f), .36f, .355f), new Vector3(.05f, .68f, .03f), r, .006f);

                // 4 rack-mount outboard gear faceplates + rack handles inside each pedestal.
                float rackW = pedW - .09f;
                for (int u = 0; u < 4; u++)
                {
                    float ry = .14f + u * .145f;
                    g.Bevel(P(px, ry, .358f), new Vector3(rackW, .128f, .022f), r, .005f);
                    foreach (int hs in new[] { -1, 1 })
                    {
                        float hx = px + hs * (rackW * .5f - .035f);
                        p.Tube(new[]
                        {
                            P(hx, ry - .035f, .365f),
                            P(hx, ry - .035f, .382f),
                            P(hx, ry + .035f, .382f),
                            P(hx, ry + .035f, .365f),
                        }, new[] { .0045f, .0045f, .0045f, .0045f }, 6, true);
                    }
                }

                // Studio monitor isolation stand at side * (sx * (width * .5f - .15f)) - facing * .25f, bridging y = .80f to .93f.
                float monX = sx * (width * .5f - .15f);
                g.Bevel(P(monX, .815f, -.25f), new Vector3(.22f, .030f, .24f), r, .006f);
                p.Rod(P(monX, .82f, -.25f), P(monX, .92f, -.25f), .032f, .032f, 12);
                g.Bevel(P(monX, .920f, -.25f), new Vector3(.23f, .022f, .25f), r, .006f);
            }

            // Center display stand base and VESA neck at -facing * .30f, bridging y = .80f to .89f.
            g.Bevel(P(0f, .812f, -.30f), new Vector3(.32f, .024f, .18f), r, .006f);
            g.Bevel(P(0f, .855f, -.31f), new Vector3(.085f, .085f, .045f), r, .008f);

            Append(g, p.ToMesh("MixingDeskBaseParts"));
            return g.ToMesh("StudioMixingDeskBase");
        }
    }
}
#endif
