#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;

namespace ProjectHollywood.Editor.CristalLake
{
    /// <summary>
    /// Procedural AAA replacement shapes for Wave 2 party, studio, and production props:
    /// - White Party Marquee DJ booth facade, dual-CDJ + club mixer console, angled laptop &amp; dual stacked PA speaker arrays
    /// - All 5 Studio Synthesizers on double-braced X-stands (Lodge Control Room + 4 Cabins)
    /// - All 5 Studio Producer Chairs (Lodge Control Room + 4 Cabins)
    /// - Lodge Control Room telescoping studio boom microphone stand
    /// - All 3 Reality-Show broadcast tripod cameras (VIP Clearing + Production Village)
    /// - All 3 Production Village folding director's chairs
    /// </summary>
    internal static class PartyAndStudioFurnishingShapes
    {
        static void SmoothTube(Geo g, Vector3 a, Vector3 b, float radius, int segments = 10, bool caps = true)
        {
            var axis = b - a;
            float len = axis.magnitude;
            if (len < 1e-4f) return;
            axis /= len;
            var side = Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? Vector3.right : Vector3.up).normalized;
            var up = Vector3.Cross(side, axis);
            for (int i = 0; i < segments; i++)
            {
                float a0 = i / (float)segments * Mathf.PI * 2f;
                float a1 = (i + 1) / (float)segments * Mathf.PI * 2f;
                Vector3 d0 = side * Mathf.Cos(a0) + up * Mathf.Sin(a0);
                Vector3 d1 = side * Mathf.Cos(a1) + up * Mathf.Sin(a1);
                Vector3 mid = (d0 + d1).normalized;
                g.TriSmooth(a + d0 * radius, b + d0 * radius, b + d1 * radius, d0, d0, d1, mid);
                g.TriSmooth(a + d0 * radius, b + d1 * radius, a + d1 * radius, d0, d1, d1, mid);
                if (caps)
                {
                    g.Tri(a, a + d0 * radius, a + d1 * radius, -axis);
                    g.Tri(b, b + d0 * radius, b + d1 * radius, axis);
                }
            }
        }

        static void AxisLathe(Geo g, Vector3 centre, Vector3 axis, IList<Vector2> profile, int segments = 18)
        {
            axis.Normalize();
            var a = Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? Vector3.right : Vector3.up).normalized;
            var b = Vector3.Cross(axis, a);
            for (int i = 0; i < segments; i++)
            {
                float t0 = i / (float)segments * Mathf.PI * 2f;
                float t1 = (i + 1) / (float)segments * Mathf.PI * 2f;
                Vector3 d0 = a * Mathf.Cos(t0) + b * Mathf.Sin(t0);
                Vector3 d1 = a * Mathf.Cos(t1) + b * Mathf.Sin(t1);
                Vector3 dm = (d0 + d1).normalized;
                for (int k = 0; k + 1 < profile.Count; k++)
                {
                    Vector2 p = profile[k], q = profile[k + 1];
                    var n2 = new Vector2(q.y - p.y, -(q.x - p.x));
                    var n = dm * n2.x + axis * n2.y;
                    if (n.sqrMagnitude < 1e-10f) continue;
                    Vector3 p0 = centre + axis * p.y + d0 * p.x, p1 = centre + axis * p.y + d1 * p.x;
                    Vector3 q0 = centre + axis * q.y + d0 * q.x, q1 = centre + axis * q.y + d1 * q.x;
                    if (p.x < 1e-5f) g.Tri(p0, q0, q1, n);
                    else if (q.x < 1e-5f) g.Tri(p0, p1, q0, n);
                    else g.Quad(p0, q0, q1, p1, n);
                }
            }
        }

        // ========================================================================================================================
        // 1. WHITE PARTY MARQUEE DJ BOOTH, DECKS, LAPTOP & DUAL PA SPEAKER STACKS
        // ========================================================================================================================

        public static Bounds WhitePartyDjAndPaBlackExpected() =>
            new Bounds(new Vector3(0f, .8f, 62.05f), new Vector3(5.8f, 1.7f, 1.2f));

        public static Bounds WhitePartyDjAndPaBlackClearance() =>
            new Bounds(new Vector3(0f, .82f, 62.05f), new Vector3(5.85f, 1.76f, 1.25f));

        public static Bounds WhitePartyDecksExpected() =>
            new Bounds(new Vector3(.6f, 1.12f, 61.8f), new Vector3(.86f, .1f, .46f));

        public static Bounds WhitePartyDecksClearance() =>
            new Bounds(new Vector3(.6f, 1.14f, 61.8f), new Vector3(.92f, .16f, .48f));

        public static Bounds WhitePartyScreensExpected() =>
            new Bounds(new Vector3(-.5f, 1.12f, 61.8f), new Vector3(.56f, .1f, .42f));

        public static Bounds WhitePartyScreensClearance() =>
            new Bounds(new Vector3(.05f, 1.2f, 61.8f), new Vector3(1.85f, .36f, .48f));

        public static Mesh WhitePartyDjBoothAndPaStacks()
        {
            var g = new Geo(1.5f);
            var boothC = new Vector3(0f, 0f, 61.9f);

            // --- Sculpted 3-bay tour-grade DJ booth (2.6m x 1.1m x 0.8m) ---
            // Lower recessed plinth
            g.Bevel(boothC + new Vector3(0f, .04f, 0f), new Vector3(2.54f, .08f, .74f), Quaternion.identity, .015f);
            // Main structural cabinet core
            g.Bevel(boothC + new Vector3(0f, .56f, .02f), new Vector3(2.56f, .98f, .72f), Quaternion.identity, .02f);
            // Heavy-duty extruded corner posts and bay mullions on the front (-z, facing dance floor) and sides
            foreach (float x in new[] { -1.27f, -.42f, .42f, 1.27f })
                g.Bevel(boothC + new Vector3(x, .55f, -.36f), new Vector3(.06f, 1.04f, .07f), Quaternion.identity, .01f);
            foreach (int sx in new[] { -1, 1 })
                g.Bevel(boothC + new Vector3(sx * 1.27f, .55f, .36f), new Vector3(.06f, 1.04f, .07f), Quaternion.identity, .01f);
            // Top & bottom horizontal front rails
            g.Bevel(boothC + new Vector3(0f, .10f, -.36f), new Vector3(2.58f, .07f, .06f), Quaternion.identity, .01f);
            g.Bevel(boothC + new Vector3(0f, 1.03f, -.36f), new Vector3(2.58f, .07f, .06f), Quaternion.identity, .01f);

            // 3 Recessed front facade bays with angled acoustic slat louvers & geometric diamond reliefs
            for (int bay = -1; bay <= 1; bay++)
            {
                float bx = bay * .84f;
                for (int k = 0; k < 7; k++)
                {
                    float y = .20f + k * .12f;
                    g.Bevel(boothC + new Vector3(bx, y, -.365f), new Vector3(.74f, .045f, .03f), Quaternion.Euler(14f, 0f, 0f), .005f);
                }
            }

            // Countertop deck slab & wrap-around raised front/side cowling (sneeze guard / equipment visor)
            g.Bevel(boothC + new Vector3(0f, 1.08f, 0f), new Vector3(2.62f, .045f, .82f), Quaternion.identity, .012f);
            g.Bevel(boothC + new Vector3(0f, 1.155f, -.37f), new Vector3(2.62f, .11f, .06f), Quaternion.identity, .012f);
            foreach (int sx in new[] { -1, 1 })
                g.Bevel(boothC + new Vector3(sx * 1.28f, 1.145f, -.12f), new Vector3(.06f, .09f, .52f), Quaternion.identity, .01f);

            // Angled DJ Laptop Stand + Open Unibody Laptop at (-.5f, 1.10f, 61.8f) facing the DJ (+z side)
            var lapC = new Vector3(-.5f, 1.102f, 61.8f);
            // Z-frame crane laptop stand
            foreach (int sx in new[] { -1, 1 })
            {
                g.RBox(lapC + new Vector3(sx * .14f, .008f, .02f), new Vector3(.025f, .014f, .24f));
                SmoothTube(g, lapC + new Vector3(sx * .14f, .014f, -.08f), lapC + new Vector3(sx * .14f, .11f, -.02f), .01f, 8);
                g.RBox(lapC + new Vector3(sx * .14f, .105f, .03f), new Vector3(.022f, .012f, .22f), Quaternion.Euler(-12f, 0f, 0f));
            }
            SmoothTube(g, lapC + new Vector3(-.14f, .065f, -.05f), lapC + new Vector3(.14f, .065f, -.05f), .009f, 8);
            // Laptop base & keyboard deck on the stand
            var baseRot = Quaternion.Euler(-12f, 0f, 0f);
            g.Bevel(lapC + new Vector3(0f, .118f, .03f), new Vector3(.36f, .016f, .25f), baseRot, .004f);
            for (int row = 0; row < 5; row++)
                g.RBox(lapC + new Vector3(0f, .118f, .03f) + baseRot * new Vector3(0f, .009f, -.05f + row * .022f), new Vector3(.30f, .004f, .016f), baseRot);
            // Open laptop display lid (angled toward +z where the DJ stands)
            var lidRot = Quaternion.Euler(22f, 0f, 0f);
            var lidCenter = lapC + new Vector3(0f, .225f, -.095f);
            g.Bevel(lidCenter, new Vector3(.36f, .23f, .012f), lidRot, .004f);

            // Black hardware on the CDJ/Mixer Decks at (.6f, 1.145f, 61.8f): jog wheel platters, fader caps, rotary EQ knobs
            var deckC = new Vector3(.6f, 1.145f, 61.8f);
            foreach (int side in new[] { -1, 1 })
            {
                var cdj = deckC + new Vector3(side * .26f, 0f, .02f);
                // Jog wheel vinyl-touch top platter & center spindle bezel
                g.RCylinder(cdj + new Vector3(0f, .006f, .02f), .088f, .014f, 20);
                g.RCylinder(cdj + new Vector3(0f, .020f, .02f), .034f, .004f, 14);
                // Pitch fader cap
                g.RBox(cdj + new Vector3(.095f, .010f, .04f), new Vector3(.018f, .010f, .012f));
            }
            // Mixer rotary EQ/filter knobs (4 columns x 4 rows) + channel fader caps
            for (int col = 0; col < 4; col++)
            {
                float cx = deckC.x - .075f + col * .05f;
                for (int row = 0; row < 4; row++)
                    g.RCylinder(new Vector3(cx, deckC.y + .004f, deckC.z - .11f + row * .038f), .008f, .014f, 8);
                g.RBox(new Vector3(cx, deckC.y + .008f, deckC.z + .085f), new Vector3(.016f, .010f, .010f));
            }
            // Crossfader cap
            g.RBox(deckC + new Vector3(0f, .008f, .145f), new Vector3(.012f, .011f, .018f));

            // DJ Headphones resting on the booth deck at (-.08f, 1.105f, 61.92f)
            var hpC = new Vector3(-.08f, 1.105f, 61.92f);
            var hpRot = Quaternion.Euler(0f, 28f, 0f);
            foreach (int s in new[] { -1, 1 })
                AxisLathe(g, hpC + hpRot * new Vector3(s * .075f, .022f, 0f), Vector3.up,
                    new[] { new Vector2(0f, 0f), new Vector2(.042f, 0f), new Vector2(.045f, .014f), new Vector2(.038f, .032f), new Vector2(0f, .034f) }, 14);
            for (int k = 0; k < 8; k++)
            {
                float a0 = k / 8f * Mathf.PI, a1 = (k + 1) / 8f * Mathf.PI;
                Vector3 p0 = hpC + hpRot * new Vector3(-Mathf.Cos(a0) * .075f, .022f, -Mathf.Sin(a0) * .095f);
                Vector3 p1 = hpC + hpRot * new Vector3(-Mathf.Cos(a1) * .075f, .022f, -Mathf.Sin(a1) * .095f);
                SmoothTube(g, p0, p1, .011f, 6, false);
            }

            // --- Left & Right Stacked Dual-18" Subwoofer + Touring Top PA Speaker Stacks (±2.4f, .8f, 62.2f) ---
            foreach (int s in new[] { -1, 1 })
            {
                var stackFoot = new Vector3(s * 2.4f, 0f, 62.2f);
                // 1) Lower Dual-18" Bass-Reflex Subwoofer Cabinet (y = 0..0.82f, 0.80m wide x 0.70m deep)
                g.Bevel(stackFoot + new Vector3(0f, .41f, .03f), new Vector3(.79f, .81f, .63f), Quaternion.identity, .025f);
                // Top & bottom cabinet framing rails + side walls framing the recessed front baffle (-z faces dance floor)
                g.Bevel(stackFoot + new Vector3(0f, .035f, -.30f), new Vector3(.79f, .06f, .08f), Quaternion.identity, .012f);
                g.Bevel(stackFoot + new Vector3(0f, .785f, -.30f), new Vector3(.79f, .06f, .08f), Quaternion.identity, .012f);
                foreach (int sx in new[] { -1, 1 })
                {
                    g.Bevel(stackFoot + new Vector3(sx * .365f, .41f, -.30f), new Vector3(.06f, .76f, .08f), Quaternion.identity, .012f);
                    // Side pocket carry handles
                    g.Bevel(stackFoot + new Vector3(sx * .392f, .42f, 0f), new Vector3(.018f, .18f, .12f), Quaternion.identity, .004f);
                }
                // Two 18" woofer surrounds + concave cones + center dust caps on the front baffle (z = -0.285f)
                foreach (float wy in new[] { .25f, .57f })
                {
                    var wCenter = stackFoot + new Vector3(0f, wy, -.285f);
                    AxisLathe(g, wCenter, Vector3.back, new[]
                    {
                        new Vector2(0f, -.012f),
                        new Vector2(.045f, -.005f),
                        new Vector2(.052f, -.026f),
                        new Vector2(.135f, -.004f),
                        new Vector2(.152f, .012f),
                        new Vector2(.165f, .002f),
                    }, 20);
                }
                // Corner bass-reflex ports
                foreach (int sx in new[] { -1, 1 })
                    foreach (float py in new[] { .11f, .71f })
                        g.RBox(stackFoot + new Vector3(sx * .26f, py, -.29f), new Vector3(.09f, .035f, .04f));

                // Stacking rubber spacer puck gap (y = 0.82..0.84f)
                foreach (int sx in new[] { -1, 1 })
                    foreach (int sz in new[] { -1, 1 })
                        g.RCylinder(stackFoot + new Vector3(sx * .28f, .815f, sz * .22f), .04f, .03f, 8);

                // 2) Upper Two-Way Touring PA Top Cabinet (y = 0.84..1.60f, slightly tapered trapezoid look)
                g.Bevel(stackFoot + new Vector3(0f, 1.22f, .03f), new Vector3(.76f, .75f, .61f), Quaternion.identity, .025f);
                g.Bevel(stackFoot + new Vector3(0f, .87f, -.29f), new Vector3(.76f, .055f, .07f), Quaternion.identity, .01f);
                g.Bevel(stackFoot + new Vector3(0f, 1.565f, -.29f), new Vector3(.76f, .055f, .07f), Quaternion.identity, .01f);
                foreach (int sx in new[] { -1, 1 })
                {
                    g.Bevel(stackFoot + new Vector3(sx * .35f, 1.22f, -.29f), new Vector3(.06f, .72f, .07f), Quaternion.identity, .01f);
                    g.Bevel(stackFoot + new Vector3(sx * .378f, 1.22f, 0f), new Vector3(.018f, .16f, .11f), Quaternion.identity, .004f);
                }
                // 15" Mid-bass driver cone + phase plug at y = 1.09f
                AxisLathe(g, stackFoot + new Vector3(0f, 1.09f, -.275f), Vector3.back, new[]
                {
                    new Vector2(0f, .014f),
                    new Vector2(.028f, .004f),
                    new Vector2(.038f, -.022f),
                    new Vector2(.145f, -.002f),
                    new Vector2(.162f, .012f),
                    new Vector2(.175f, .002f),
                }, 20);
                // Constant-directivity high-frequency compression horn waveguide at y = 1.40f
                var hornC = stackFoot + new Vector3(0f, 1.40f, -.28f);
                g.Bevel(hornC, new Vector3(.48f, .19f, .035f), Quaternion.identity, .008f);
                // Flared horn throat fins
                foreach (float hy in new[] { -.04f, .04f })
                    g.RBox(hornC + new Vector3(0f, hy, -.018f), new Vector3(.42f, .008f, .016f));
                AxisLathe(g, hornC + new Vector3(0f, 0f, .005f), Vector3.back, new[]
                {
                    new Vector2(0f, -.02f),
                    new Vector2(.032f, -.018f),
                    new Vector2(.075f, .014f),
                }, 14);
            }

            return g.ToMesh("Wave2Prop");
        }

        public static Mesh WhitePartyDjDecks()
        {
            var g = new Geo(1.5f);
            var c = new Vector3(.6f, 1.12f, 61.8f);

            // Road-case tray base under the decks
            g.Bevel(c + new Vector3(0f, -.012f, 0f), new Vector3(.80f, .024f, .40f), Quaternion.identity, .006f);

            // Left & Right Pioneer-style CDJ-3000 Media Players (x = c.x ± 0.26f)
            foreach (int side in new[] { -1, 1 })
            {
                var cdj = c + new Vector3(side * .26f, .008f, 0f);
                g.Bevel(cdj, new Vector3(.24f, .032f, .36f), Quaternion.identity, .006f);
                // Angled top browse display housing at the front (-z / away from DJ, or +z? DJ stands at +z facing -z, so top of CDJ is toward -z!)
                g.Bevel(cdj + new Vector3(0f, .022f, -.115f), new Vector3(.21f, .018f, .095f), Quaternion.Euler(10f, 0f, 0f), .004f);
                // Circular jog-wheel metallic outer bevel ring
                AxisLathe(g, cdj + new Vector3(0f, .016f, .02f), Vector3.up, new[]
                {
                    new Vector2(.086f, 0f),
                    new Vector2(.098f, .002f),
                    new Vector2(.092f, .012f),
                    new Vector2(.086f, .012f),
                }, 22);
                // Play / Cue circular button bezels on left side of player
                g.RCylinder(cdj + new Vector3(-.085f, .016f, .115f), .016f, .006f, 12);
                g.RCylinder(cdj + new Vector3(-.085f, .016f, .150f), .016f, .006f, 12);
                // 8 Hot-cue performance pad bezels
                for (int k = 0; k < 4; k++)
                    g.RBox(cdj + new Vector3(-.065f + k * .042f, .018f, -.048f), new Vector3(.032f, .005f, .016f));
                // Tempo slider recessed track
                g.RBox(cdj + new Vector3(.095f, .017f, .04f), new Vector3(.012f, .004f, .11f));
            }

            // Center 4-Channel DJM Club Mixer (x = c.x)
            var mix = c + new Vector3(0f, .010f, 0f);
            g.Bevel(mix, new Vector3(.24f, .036f, .36f), Quaternion.identity, .006f);
            // Raised upper meter bridge bezel
            g.Bevel(mix + new Vector3(0f, .022f, -.14f), new Vector3(.22f, .014f, .06f), Quaternion.identity, .004f);
            // 4 Channel fader slot tracks + crossfader slot track
            for (int col = 0; col < 4; col++)
                g.RBox(mix + new Vector3(-.075f + col * .05f, .019f, .085f), new Vector3(.006f, .004f, .085f));
            g.RBox(mix + new Vector3(0f, .019f, .145f), new Vector3(.09f, .004f, .006f));

            return g.ToMesh("Wave2Prop");
        }

        public static Mesh WhitePartyDjScreens()
        {
            var g = new Geo(1.5f);
            // 1) Angled glowing DJ laptop screen inside the open laptop lid at (-.5f, 1.225f, 61.705f)
            var lapC = new Vector3(-.5f, 1.102f, 61.8f);
            var lidRot = Quaternion.Euler(22f, 0f, 0f);
            var lidCenter = lapC + new Vector3(0f, .225f, -.095f);
            g.RBox(lidCenter + lidRot * new Vector3(0f, 0f, .007f), new Vector3(.32f, .195f, .003f), lidRot);

            // 2) Illuminated CDJ-3000 high-res touchscreens, jog-wheel ring displays & mixer level meters at (.6f, 1.148f, 61.8f)
            var deckC = new Vector3(.6f, 1.12f, 61.8f);
            foreach (int side in new[] { -1, 1 })
            {
                var cdj = deckC + new Vector3(side * .26f, .008f, 0f);
                var scrRot = Quaternion.Euler(10f, 0f, 0f);
                g.RBox(cdj + new Vector3(0f, .022f, -.115f) + scrRot * new Vector3(0f, .010f, 0f), new Vector3(.18f, .003f, .072f), scrRot);
                // Center jog-wheel LCD artwork disc
                g.RCylinder(cdj + new Vector3(0f, .028f, .02f), .028f, .003f, 14);
                // Glowing hot-cue pad strips
                for (int k = 0; k < 4; k++)
                    g.RBox(cdj + new Vector3(-.065f + k * .042f, .021f, -.048f), new Vector3(.028f, .003f, .012f));
            }
            // Mixer dual master/channel LED level meter bars
            for (int col = 0; col < 4; col++)
                g.RBox(deckC + new Vector3(-.075f + col * .05f, .036f, -.14f), new Vector3(.012f, .004f, .042f));

            return g.ToMesh("Wave2Prop");
        }

        // ========================================================================================================================
        // 2. ALL 5 STUDIO SYNTHESIZERS ON DOUBLE-BRACED X-STANDS (LODGE CONTROL ROOM + 4 CABINS)
        // ========================================================================================================================

        public static Bounds SynthGreyExpected(Vector3 foot, Vector3 toward)
        {
            var r = Quaternion.LookRotation(toward);
            var size = r * new Vector3(1.15f, .08f, .36f);
            size = new Vector3(Mathf.Abs(size.x) + .06f, Mathf.Abs(size.y) + .06f, Mathf.Abs(size.z) + .06f);
            return new Bounds(foot + Vector3.up * .82f, size);
        }

        public static Bounds SynthGreyClearance(Vector3 foot, Vector3 toward)
        {
            var b = SynthGreyExpected(foot, toward);
            b.Expand(new Vector3(.10f, .12f, .10f));
            return b;
        }

        public static Bounds SynthCreamExpected(Vector3 foot, Vector3 toward)
        {
            var r = Quaternion.LookRotation(toward);
            var c = foot + r * new Vector3(0f, .865f, .1f);
            var size = r * new Vector3(1.05f, .012f, .14f);
            size = new Vector3(Mathf.Abs(size.x) + .06f, Mathf.Abs(size.y) + .06f, Mathf.Abs(size.z) + .06f);
            return new Bounds(c, size);
        }

        public static Bounds SynthCreamClearance(Vector3 foot, Vector3 toward)
        {
            var r = Quaternion.LookRotation(toward);
            var c = foot + r * new Vector3(0f, .868f, -.01f);
            var size = r * new Vector3(1.12f, .08f, .38f);
            size = new Vector3(Mathf.Abs(size.x) + .08f, Mathf.Abs(size.y) + .08f, Mathf.Abs(size.z) + .08f);
            return new Bounds(c, size);
        }

        public static Bounds SynthBlackExpected(Vector3 foot, Vector3 toward)
        {
            var r = Quaternion.LookRotation(toward);
            var size = r * new Vector3(1.08f, .92f, .68f);
            size = new Vector3(Mathf.Abs(size.x) + .08f, Mathf.Abs(size.y) + .08f, Mathf.Abs(size.z) + .08f);
            return new Bounds(foot + Vector3.up * .44f, size);
        }

        public static Bounds SynthBlackClearance(Vector3 foot, Vector3 toward)
        {
            var b = SynthBlackExpected(foot, toward);
            b.Expand(new Vector3(.16f, .10f, .16f));
            return b;
        }

        public static Mesh SynthChassisGrey(Vector3 foot, Vector3 toward)
        {
            var g = new Geo(1.5f);
            var r = Quaternion.LookRotation(toward);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);

            // Lower contoured aluminum tray (1.15m wide x 0.36m deep)
            g.Bevel(P(0f, .805f, 0f), new Vector3(1.14f, .048f, .355f), r, .012f);
            // Recessed front keybed lip under the keys
            g.Bevel(P(0f, .842f, .095f), new Vector3(1.10f, .028f, .165f), r, .006f);
            // Raked upper analog control panel deck (z = -0.175..+0.015)
            var panelRot = r * Quaternion.Euler(8f, 0f, 0f);
            g.Bevel(P(0f, .852f, -.08f), new Vector3(1.10f, .042f, .19f), panelRot, .008f);
            // Left-hand pitch/modulation wheel housing bay
            g.Bevel(P(-.50f, .856f, .08f), new Vector3(.095f, .036f, .16f), r, .006f);
            // Center raised OLED display hood bezel (framing the glowing pads/display)
            g.Bevel(P(0f, .878f, -.11f), new Vector3(.28f, .018f, .075f), panelRot, .004f);
            // Tactile rotary encoder collars & fader bank bezels along the panel
            for (int k = 0; k < 10; k++)
            {
                float x = -.42f + k * .092f;
                g.RCylinder(P(x, .868f, -.135f), .011f, .008f, 10);
                g.RCylinder(P(x, .864f, -.042f), .010f, .007f, 10);
            }
            return g.ToMesh("Wave2Prop");
        }

        public static Mesh SynthNaturalKeysCream(Vector3 foot, Vector3 toward)
        {
            var g = new Geo(1.5f);
            var r = Quaternion.LookRotation(toward);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);

            // 36 Individually separated ivory/cream natural waterfall keys across x = -0.455..+0.525
            const int whiteKeys = 36;
            const float totalW = 1.008f;
            float step = totalW / whiteKeys;
            float keyW = step - .0035f;
            float startX = -.462f + step * .5f;
            for (int i = 0; i < whiteKeys; i++)
            {
                float kx = startX + i * step;
                g.Bevel(P(kx, .862f, .102f), new Vector3(keyW, .016f, .142f), r, .002f);
            }

            // Parameter fader caps on the upper control surface
            for (int k = 0; k < 6; k++)
                g.RBox(P(.18f + k * .045f, .874f, -.12f + (k % 2) * .018f), new Vector3(.014f, .010f, .009f), r);

            return g.ToMesh("Wave2Prop");
        }

        public static Mesh SynthStandAndBlackKeys(Vector3 foot, Vector3 toward)
        {
            var g = new Geo(1.5f);
            var r = Quaternion.LookRotation(toward);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);

            // --- Double-braced heavy-duty tubular X-stand ---
            foreach (int s in new[] { -1, 1 })
            {
                float sx = s * .40f;
                // Floor rubber feet tubes (front & back) with ribbed end caps
                SmoothTube(g, P(sx - .06f, .022f, -.30f), P(sx + .06f, .022f, -.30f), .022f, 10);
                SmoothTube(g, P(sx - .06f, .022f, .30f), P(sx + .06f, .022f, .30f), .022f, 10);
                // Upper support arms cradling the synth base (y = 0.775f)
                SmoothTube(g, P(sx - .05f, .775f, -.26f), P(sx - .05f, .775f, .26f), .018f, 10);
                // Double-braced X-legs (two parallel tubes per diagonal)
                foreach (float dx in new[] { -.022f, .022f })
                {
                    SmoothTube(g, P(sx + dx, .022f, -.29f), P(sx + dx, .775f, .25f), .014f, 8);
                    SmoothTube(g, P(sx + dx, .022f, .29f), P(sx + dx, .775f, -.25f), .014f, 8);
                }
                // Central circular locking clutch hub at y = 0.40f
                AxisLathe(g, P(sx - .035f, .40f, 0f), r * Vector3.right, new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(.045f, 0f),
                    new Vector2(.048f, .07f),
                    new Vector2(0f, .07f),
                }, 14);
            }
            // Cross-tie stabilizer bar between the two X-frames
            SmoothTube(g, P(-.40f, .40f, 0f), P(.40f, .40f, 0f), .015f, 8);

            // --- Sculpted end cheeks on the synth chassis ---
            foreach (int s in new[] { -1, 1 })
                g.Bevel(P(s * .562f, .835f, -.005f), new Vector3(.028f, .086f, .368f), r, .006f);

            // --- 25 Ebony Sharp/Flat Keys in authentic 2-and-3 octave groups ---
            const int whiteKeys = 36;
            const float totalW = 1.008f;
            float step = totalW / whiteKeys;
            float startX = -.462f + step * .5f;
            for (int k = 0; k < whiteKeys - 1; k++)
            {
                int n = k % 7;
                if (n == 2 || n == 6) continue;
                float bx = startX + (k + .5f) * step;
                g.Bevel(P(bx, .874f, .068f), new Vector3(.015f, .016f, .084f), r, .002f);
            }

            // --- Pitch-bend & Modulation wheels in left bay ---
            foreach (float wx in new[] { -.515f, -.485f })
                AxisLathe(g, P(wx - .006f, .868f, .08f), r * Vector3.right, new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(.026f, 0f),
                    new Vector2(.026f, .012f),
                    new Vector2(0f, .012f),
                }, 14);

            // --- Rotary synth pots & encoder knobs on the raked panel ---
            for (int k = 0; k < 10; k++)
            {
                float x = -.42f + k * .092f;
                g.RCylinder(P(x, .874f, -.135f), .0085f, .014f, 10);
                g.RCylinder(P(x, .870f, -.042f), .0080f, .012f, 10);
            }

            return g.ToMesh("Wave2Prop");
        }

        // ========================================================================================================================
        // 3. ALL 5 STUDIO PRODUCER CHAIRS (LODGE CONTROL ROOM + 4 CABINS)
        // ========================================================================================================================

        public static Bounds ProducerChairChromeExpected(Vector3 foot) =>
            new Bounds(foot + new Vector3(0f, .25f, 0f), new Vector3(.72f, .44f, .72f));

        public static Bounds ProducerChairChromeClearance(Vector3 foot) =>
            new Bounds(foot + new Vector3(0f, .38f, 0f), new Vector3(.76f, .74f, .76f));

        public static Bounds ProducerChairBlackExpected(Vector3 foot) =>
            new Bounds(foot + new Vector3(0f, .36f, 0f), new Vector3(.72f, .76f, .72f));

        public static Bounds ProducerChairBlackClearance(Vector3 foot) =>
            new Bounds(foot + new Vector3(0f, .40f, 0f), new Vector3(.76f, .84f, .76f));

        public static Bounds ProducerChairLeatherExpected(Vector3 foot) =>
            new Bounds(foot + new Vector3(0f, .85f, 0f), new Vector3(.76f, .92f, .76f));

        public static Bounds ProducerChairLeatherClearance(Vector3 foot) =>
            new Bounds(foot + new Vector3(0f, .86f, 0f), new Vector3(.82f, .98f, .82f));

        public static Mesh ProducerChairChrome(Vector3 foot, float yaw)
        {
            var g = new Geo(1.5f);
            var r = Quaternion.Euler(0f, yaw, 0f);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);

            // Central 5-star pedestal hub collar
            g.RCylinder(P(0f, .085f, 0f), .046f, .055f, 16);
            // 5 Contoured arched cast-aluminum base legs + vertical caster sockets
            for (int i = 0; i < 5; i++)
            {
                var d = Quaternion.Euler(0f, yaw + i * 72f, 0f) * Vector3.forward;
                var knee = foot + d * .18f + Vector3.up * .105f;
                var tip = foot + d * .315f + Vector3.up * .062f;
                SmoothTube(g, foot + Vector3.up * .115f, knee, .021f, 10);
                SmoothTube(g, knee, tip, .017f, 10);
                g.RCylinder(foot + d * .315f + Vector3.up * .045f, .019f, .032f, 10);
            }
            // Inner polished pneumatic gas-lift piston shaft
            g.RCylinder(P(0f, .13f, 0f), .024f, .32f, 14);
            // Height / tilt lock adjustment lever rod sticking out on the right side
            SmoothTube(g, P(.03f, .42f, -.02f), P(.22f, .40f, .04f), .006f, 8);
            // Polished chrome lower armrest brackets rising from under the seat pan to the loop armrests
            foreach (int s in new[] { -1, 1 })
            {
                SmoothTube(g, P(s * .20f, .46f, -.02f), P(s * .27f, .52f, -.02f), .015f, 10);
                SmoothTube(g, P(s * .27f, .52f, -.14f), P(s * .27f, .52f, .12f), .014f, 10);
            }
            // Rear spine bar connecting seat pan to backrest
            SmoothTube(g, P(0f, .46f, -.16f), P(0f, .64f, -.27f), .022f, 10);

            return g.ToMesh("Wave2Prop");
        }

        public static Mesh ProducerChairBlack(Vector3 foot, float yaw)
        {
            var g = new Geo(1.5f);
            var r = Quaternion.Euler(0f, yaw, 0f);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);

            // 5 Dual-wheel hooded swivel casters
            for (int i = 0; i < 5; i++)
            {
                float ang = yaw + i * 72f;
                var cRot = Quaternion.Euler(0f, ang + 25f, 0f);
                var cPos = foot + Quaternion.Euler(0f, ang, 0f) * Vector3.forward * .315f;
                var wheelAxis = cRot * Vector3.right;
                foreach (float wx in new[] { -.014f, .014f })
                {
                    AxisLathe(g, cPos + new Vector3(0f, .024f, 0f) + wheelAxis * wx, wheelAxis, new[]
                    {
                        new Vector2(0f, -.005f),
                        new Vector2(.024f, -.005f),
                        new Vector2(.024f, .005f),
                        new Vector2(0f, .005f),
                    }, 12);
                }
                // Caster hood
                g.Bevel(cPos + cRot * new Vector3(0f, .036f, -.004f), new Vector3(.038f, .022f, .036f), cRot, .005f);
            }

            // Telescoping gas-lift dust cover bellows (3 stepped rings)
            g.RCylinder(P(0f, .14f, 0f), .036f, .09f, 14);
            g.RCylinder(P(0f, .225f, 0f), .032f, .09f, 14);
            g.RCylinder(P(0f, .31f, 0f), .028f, .09f, 14);

            // Under-seat synchronized tilt mechanism box + tension knob + paddle handle
            g.Bevel(P(0f, .435f, -.01f), new Vector3(.20f, .055f, .24f), r, .01f);
            g.RCylinder(P(0f, .385f, .05f), .028f, .035f, 12);
            g.Bevel(P(.23f, .40f, .04f), new Vector3(.045f, .014f, .032f), r, .003f);

            // Contoured structural loop armrests anchored to the seat pan (replacing the old floating boxes!)
            foreach (int s in new[] { -1, 1 })
            {
                // Front & rear curved uprights
                SmoothTube(g, P(s * .27f, .52f, .12f), P(s * .27f, .67f, .14f), .017f, 10);
                SmoothTube(g, P(s * .27f, .52f, -.14f), P(s * .27f, .67f, -.16f), .017f, 10);
                // Padded polyurethane top arm pad
                g.Soft(P(s * .27f, .685f, -.01f), new Vector3(.062f, .036f, .35f), r, .014f, .005f);
            }

            return g.ToMesh("Wave2Prop");
        }

        public static Mesh ProducerChairLeather(Vector3 foot, float yaw)
        {
            var g = new Geo(1.5f);
            var r = Quaternion.Euler(0f, yaw, 0f);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);

            // Ergonomic waterfall seat cushion + sculpted side thigh bolsters
            g.Soft(P(0f, .50f, .01f), new Vector3(.52f, .095f, .50f), r, .04f, .015f);
            foreach (int s in new[] { -1, 1 })
                g.Soft(P(s * .22f, .525f, 0f), new Vector3(.09f, .065f, .46f), r, .025f, .008f);

            // High-back segmented studio chair backrest (tilted -8 deg)
            var backRot = r * Quaternion.Euler(-8f, 0f, 0f);
            Vector3 B(float x, float y, float z) => P(0f, .90f, -.26f) + backRot * new Vector3(x, y, z);
            // Main backrest shell
            g.Soft(B(0f, 0f, 0f), new Vector3(.48f, .68f, .075f), backRot, .032f, .010f);
            // Lower lumbar cushion segment
            g.Soft(B(0f, -.18f, .022f), new Vector3(.40f, .19f, .05f), backRot, .022f, .010f);
            // Middle thoracic cushion segment
            g.Soft(B(0f, .02f, .020f), new Vector3(.40f, .19f, .048f), backRot, .022f, .009f);
            // Integrated upper headrest bolster pillow
            g.Soft(B(0f, .24f, .024f), new Vector3(.38f, .16f, .055f), backRot, .024f, .012f);
            // Lateral backrest side bolsters
            foreach (int s in new[] { -1, 1 })
                g.Soft(B(s * .215f, -.05f, .018f), new Vector3(.075f, .48f, .055f), backRot, .022f, .006f);

            return g.ToMesh("Wave2Prop");
        }

        // ========================================================================================================================
        // 4. LODGE CONTROL ROOM STUDIO BOOM MICROPHONE STAND (-9f, floor, 72.4f, yaw = 200f)
        // ========================================================================================================================

        public static Bounds ControlRoomMicStandBlackExpected(Vector3 foot) =>
            new Bounds(foot + new Vector3(-.04f, .84f, -.12f), new Vector3(.84f, 1.74f, 1.04f));

        public static Bounds ControlRoomMicStandBlackClearance(Vector3 foot) =>
            new Bounds(foot + new Vector3(-.04f, .86f, -.12f), new Vector3(.96f, 1.84f, 1.24f));

        public static Bounds ControlRoomMicChromeExpected(Vector3 foot, float yaw)
        {
            var r = Quaternion.Euler(0f, yaw, 0f);
            var micAt = foot + Vector3.up * 1.5f + r * new Vector3(0f, .05f, .38f);
            return new Bounds(micAt + Vector3.down * .02f, new Vector3(.12f, .20f, .12f));
        }

        public static Bounds ControlRoomMicChromeClearance(Vector3 foot, float yaw)
        {
            var b = ControlRoomMicChromeExpected(foot, yaw);
            b.Expand(new Vector3(.45f, .25f, .45f));
            return b;
        }

        public static Bounds ControlRoomMicGrilleExpected(Vector3 foot, float yaw)
        {
            var r = Quaternion.Euler(0f, yaw, 0f);
            var micAt = foot + Vector3.up * 1.5f + r * new Vector3(0f, .05f, .38f);
            return new Bounds(micAt + Vector3.up * .07f, new Vector3(.12f, .14f, .12f));
        }

        public static Bounds ControlRoomMicGrilleClearance(Vector3 foot, float yaw)
        {
            var b = ControlRoomMicGrilleExpected(foot, yaw);
            b.Expand(.08f);
            return b;
        }

        public static Mesh ControlRoomMicStandBlack(Vector3 foot, float yaw)
        {
            var g = new Geo(1.5f);
            var r = Quaternion.Euler(0f, yaw, 0f);

            // Die-cast tripod base bell housing at y = 0.22..0.28f
            g.RCylinder(foot + Vector3.up * .21f, .028f, .07f, 14);
            // 3 Tubular folding tripod legs with rubber floor caps & lower support struts
            for (int i = 0; i < 3; i++)
            {
                var dir = Quaternion.Euler(0f, yaw + i * 120f, 0f) * Vector3.forward;
                var legTip = foot + dir * .29f + Vector3.up * .018f;
                SmoothTube(g, foot + Vector3.up * .25f, legTip, .013f, 10);
                SmoothTube(g, foot + Vector3.up * .11f, foot + dir * .16f + Vector3.up * .11f, .008f, 8);
                g.RCylinder(foot + dir * .29f, .018f, .022f, 10);
            }

            // Two-stage vertical telescoping shaft + twist-lock clutch collar
            g.RCylinder(foot + Vector3.up * .27f, .016f, .65f, 14);
            g.RCylinder(foot + Vector3.up * .90f, .022f, .055f, 14);
            g.RCylinder(foot + Vector3.up * .95f, .012f, .55f, 14);

            // Boom arm swivel T-clamp at head (y = 1.50f)
            var head = foot + Vector3.up * 1.5f;
            var micAt = head + r * new Vector3(0f, .05f, .38f);
            g.Bevel(head, new Vector3(.042f, .058f, .048f), r, .008f);
            g.Bevel(head + r * new Vector3(.032f, 0f, 0f), new Vector3(.018f, .048f, .016f), r, .003f);

            // Boom arm extending back (to counterweight) and forward (to shock mount at micAt)
            var boomBack = head + r * new Vector3(0f, -.028f, -.22f);
            SmoothTube(g, boomBack, micAt, .009f, 10);
            // Heavy-duty counterweight lobe at boomBack
            AxisLathe(g, boomBack, (micAt - boomBack).normalized, new[]
            {
                new Vector2(0f, -.03f),
                new Vector2(.024f, -.02f),
                new Vector2(.026f, .03f),
                new Vector2(.012f, .045f),
                new Vector2(0f, .045f),
            }, 14);

            // Elastic spider shock mount rings around the condenser mic body at micAt
            foreach (float ringY in new[] { -.065f, -.015f })
            {
                var rc = micAt + Vector3.up * ringY;
                for (int k = 0; k < 14; k++)
                {
                    float a0 = k / 14f * Mathf.PI * 2f, a1 = (k + 1) / 14f * Mathf.PI * 2f;
                    SmoothTube(g,
                        rc + new Vector3(Mathf.Cos(a0) * .044f, 0f, Mathf.Sin(a0) * .044f),
                        rc + new Vector3(Mathf.Cos(a1) * .044f, 0f, Mathf.Sin(a1) * .044f),
                        .004f, 6, false);
                }
            }
            for (int k = 0; k < 4; k++)
            {
                float a = (k * 90f + 45f) * Mathf.Deg2Rad;
                var d = new Vector3(Mathf.Cos(a) * .044f, 0f, Mathf.Sin(a) * .044f);
                SmoothTube(g, micAt + d + Vector3.down * .068f, micAt + d + Vector3.down * .012f, .0035f, 6);
            }

            // Articulated gooseneck & dual-hoop pop filter frame around pop = micAt + r * (0, .07f, .14f)
            var pop = micAt + r * new Vector3(0f, .07f, .14f);
            var g0 = head + Vector3.down * .08f;
            var gMid = Vector3.Lerp(g0, pop + Vector3.down * .078f, .5f) + r * new Vector3(.045f, -.03f, 0f);
            SmoothTube(g, g0, gMid, .0065f, 8);
            SmoothTube(g, gMid, pop + Vector3.down * .075f, .0065f, 8);
            var ringRot = Quaternion.LookRotation(r * Vector3.forward);
            for (int k = 0; k < 20; k++)
            {
                float a0 = k / 20f * Mathf.PI * 2f, a1 = (k + 1) / 20f * Mathf.PI * 2f;
                SmoothTube(g,
                    pop + ringRot * new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f) * .075f,
                    pop + ringRot * new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f) * .075f,
                    .0065f, 8, false);
            }

            return g.ToMesh("Wave2Prop");
        }

        public static Mesh ControlRoomMicChrome(Vector3 foot, float yaw)
        {
            var g = new Geo(1.5f);
            var r = Quaternion.Euler(0f, yaw, 0f);
            var head = foot + Vector3.up * 1.5f;
            var micAt = head + r * new Vector3(0f, .05f, .38f);

            // Turned studio condenser microphone chassis + lower XLR connector sleeve + capsule collar
            AxisLathe(g, micAt + Vector3.down * .105f, Vector3.up, new[]
            {
                new Vector2(0f, 0f),
                new Vector2(.012f, 0f),
                new Vector2(.012f, .022f),
                new Vector2(.028f, .028f),
                new Vector2(.028f, .145f),
                new Vector2(.031f, .148f),
                new Vector2(.031f, .158f),
                new Vector2(.025f, .162f),
                new Vector2(0f, .162f),
            }, 18);

            return g.ToMesh("Wave2Prop");
        }

        public static Mesh ControlRoomMicGrille(Vector3 foot, float yaw)
        {
            var g = new Geo(1.5f);
            var r = Quaternion.Euler(0f, yaw, 0f);
            var micAt = foot + Vector3.up * 1.5f + r * new Vector3(0f, .05f, .38f);

            // Sculpted studio condenser headbasket capsule with central support rib & rounded dome
            AxisLathe(g, micAt + Vector3.up * .042f, Vector3.up, new[]
            {
                new Vector2(0f, 0f),
                new Vector2(.024f, 0f),
                new Vector2(.025f, .026f),
                new Vector2(.027f, .029f),
                new Vector2(.025f, .032f),
                new Vector2(.025f, .052f),
                new Vector2(.020f, .065f),
                new Vector2(.011f, .073f),
                new Vector2(0f, .076f),
            }, 18);

            return g.ToMesh("Wave2Prop");
        }

        // ========================================================================================================================
        // 5. ALL 3 REALITY-SHOW BROADCAST TRIPOD CAMERAS (VIP CLEARING + 2 IN PRODUCTION VILLAGE)
        // ========================================================================================================================

        public static Bounds TripodCameraBlackExpected(Vector3 foot) =>
            new Bounds(foot + Vector3.up * .82f, new Vector3(.98f, 1.72f, .98f));

        public static Bounds TripodCameraBlackClearance(Vector3 foot) =>
            new Bounds(foot + Vector3.up * .88f, new Vector3(1.12f, 1.88f, 1.12f));

        public static Bounds TripodCameraScreenExpected(Vector3 foot, float yaw)
        {
            var r = Quaternion.Euler(0f, yaw, 0f);
            return new Bounds(foot + Vector3.up * 1.52f + r * Vector3.forward * .345f, new Vector3(.18f, .18f, .18f));
        }

        public static Bounds TripodCameraScreenClearance(Vector3 foot) =>
            new Bounds(foot + Vector3.up * 1.54f, new Vector3(.85f, .45f, .85f));

        public static Bounds TripodCameraRedExpected(Vector3 foot, float yaw)
        {
            var r = Quaternion.Euler(0f, yaw, 0f);
            return new Bounds(foot + Vector3.up * 1.64f + r * Vector3.forward * .15f, new Vector3(.12f, .12f, .12f));
        }

        public static Bounds TripodCameraRedClearance(Vector3 foot) =>
            new Bounds(foot + Vector3.up * 1.62f, new Vector3(.75f, .42f, .75f));

        public static Mesh TripodCameraBlack(Vector3 foot, float yaw)
        {
            var g = new Geo(1.5f);
            var r = Quaternion.Euler(0f, yaw, 0f);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);

            // --- Dual-tube broadcast tripod legs + mid-level spreader + fluid head ---
            var bowl = foot + Vector3.up * 1.28f;
            g.RCylinder(bowl, .055f, .045f, 14);
            var spreaderHub = foot + Vector3.up * .55f;
            g.RCylinder(spreaderHub, .028f, .025f, 10);

            for (int i = 0; i < 3; i++)
            {
                var legRot = r * Quaternion.Euler(0f, i * 120f, 0f);
                var dir = legRot * Vector3.forward;
                var side = legRot * Vector3.right;
                var footPos = foot + dir * .41f;
                var midPos = Vector3.Lerp(footPos, bowl + dir * .04f, .43f);

                // Twin upper carbon tubes & single lower stage tube
                foreach (float s in new[] { -.016f, .016f })
                    SmoothTube(g, midPos + side * s, bowl + dir * .04f + side * s, .010f, 8);
                SmoothTube(g, footPos + Vector3.up * .02f, midPos, .012f, 8);
                // Stage lock clamp collar at midPos & floor foot pad
                g.Bevel(midPos, new Vector3(.052f, .028f, .032f), legRot, .004f);
                g.RCylinder(footPos, .028f, .022f, 10);
                // Mid-level spreader strut
                SmoothTube(g, spreaderHub + Vector3.up * .012f, midPos, .008f, 6);
            }

            // Fluid pan/tilt head + telescopic pan bar handle
            g.Bevel(P(0f, 1.355f, 0f), new Vector3(.11f, .09f, .13f), r, .015f);
            SmoothTube(g, P(.055f, 1.35f, -.04f), P(.14f, 1.18f, -.32f), .010f, 8);
            SmoothTube(g, P(.115f, 1.23f, -.24f), P(.145f, 1.17f, -.34f), .015f, 8);

            // --- ENG / Cinema Broadcast Camera Body ---
            // Dovetail quick-release baseplate
            g.Bevel(P(0f, 1.41f, -.01f), new Vector3(.13f, .028f, .28f), r, .005f);
            // Main camera body with sculpted side panels
            g.Bevel(P(0f, 1.52f, -.02f), new Vector3(.17f, .20f, .38f), r, .018f);
            // Side cooling louvers & control dials
            for (int k = 0; k < 5; k++)
                g.RBox(P(-.088f, 1.52f, -.12f + k * .045f), new Vector3(.008f, .11f, .018f), r);
            // Rear V-Mount battery pack
            g.Bevel(P(0f, 1.51f, -.235f), new Vector3(.12f, .15f, .065f), r, .010f);
            // Top cheese-plate carry handle & front tally housing
            g.Bevel(P(0f, 1.635f, .11f), new Vector3(.048f, .032f, .05f), r, .006f);
            g.Bevel(P(0f, 1.635f, -.11f), new Vector3(.048f, .032f, .05f), r, .006f);
            SmoothTube(g, P(0f, 1.665f, -.12f), P(0f, 1.665f, .14f), .014f, 10);
            // Top-mounted directional shotgun microphone in shock clip
            g.Bevel(P(.055f, 1.655f, .06f), new Vector3(.028f, .028f, .04f), r, .004f);
            SmoothTube(g, P(.055f, 1.675f, -.04f), P(.055f, 1.675f, .26f), .012f, 10);

            // Flip-out side LCD monitor housing on left (-x) side
            SmoothTube(g, P(-.085f, 1.54f, .06f), P(-.13f, 1.54f, .06f), .010f, 8);
            var lcdRot = r * Quaternion.Euler(0f, -18f, 0f);
            g.Bevel(P(-.195f, 1.54f, .04f), new Vector3(.13f, .085f, .018f), lcdRot, .004f);

            // --- Cylindrical Cinema Telephoto Zoom Lens + 4-Leaf Flared Matte Box ---
            var lensAxis = r * Vector3.forward;
            var lensStart = P(0f, 1.52f, .17f);
            AxisLathe(g, lensStart, lensAxis, new[]
            {
                new Vector2(0f, 0f),
                new Vector2(.058f, 0f),
                new Vector2(.058f, .035f),
                new Vector2(.063f, .038f), // Focus gear ring
                new Vector2(.063f, .058f),
                new Vector2(.058f, .061f),
                new Vector2(.058f, .095f),
                new Vector2(.064f, .098f), // Zoom gear ring
                new Vector2(.064f, .122f),
                new Vector2(.060f, .125f),
                new Vector2(.060f, .155f),
                new Vector2(.052f, .155f),
            }, 18);

            // Flared rectangular 4-leaf cinema matte box sun shade at front of lens (z = 0.31..0.38f)
            g.Bevel(P(0f, 1.585f, .345f), new Vector3(.16f, .012f, .075f), r * Quaternion.Euler(-10f, 0f, 0f), .002f);
            g.Bevel(P(0f, 1.455f, .345f), new Vector3(.16f, .012f, .075f), r * Quaternion.Euler(10f, 0f, 0f), .002f);
            g.Bevel(P(-.078f, 1.52f, .345f), new Vector3(.012f, .13f, .075f), r * Quaternion.Euler(0f, 10f, 0f), .002f);
            g.Bevel(P(.078f, 1.52f, .345f), new Vector3(.012f, .13f, .075f), r * Quaternion.Euler(0f, -10f, 0f), .002f);

            return g.ToMesh("Wave2Prop");
        }

        public static Mesh TripodCameraScreen(Vector3 foot, float yaw)
        {
            var g = new Geo(1.5f);
            var r = Quaternion.Euler(0f, yaw, 0f);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);

            // Circular multi-coated front objective glass inside the matte box
            var lensFront = P(0f, 1.52f, .326f);
            g.FaceDisc(lensFront, .050f, 18, r * Vector3.forward);

            // Glowing flip-out side LCD viewfinder display screen (facing the camera operator at -z)
            var lcdRot = r * Quaternion.Euler(0f, -18f, 0f);
            g.RBox(P(-.195f, 1.54f, .04f) + lcdRot * new Vector3(0f, 0f, -.010f), new Vector3(.112f, .068f, .003f), lcdRot);

            return g.ToMesh("Wave2Prop");
        }

        public static Mesh TripodCameraRecordingLight(Vector3 foot, float yaw)
        {
            var g = new Geo(1.5f);
            var r = Quaternion.Euler(0f, yaw, 0f);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);

            // Front & Rear glowing red ON-AIR tally lamps on top of the camera handle
            g.Bevel(P(0f, 1.642f, .148f), new Vector3(.036f, .022f, .024f), r, .005f);
            g.Bevel(P(0f, 1.642f, -.138f), new Vector3(.028f, .018f, .020f), r, .004f);

            return g.ToMesh("Wave2Prop");
        }

        // ========================================================================================================================
        // 6. PRODUCTION VILLAGE FOLDING DIRECTOR'S CHAIRS (36f, 37.2f, 38.4f, z = 77.2f)
        // ========================================================================================================================

        public static Bounds DirectorsChairsPlanksExpected() =>
            new Bounds(new Vector3(37.2f, .24f, 77.2f), new Vector3(3.15f, .56f, .64f));

        public static Bounds DirectorsChairsPlanksClearance() =>
            new Bounds(new Vector3(37.2f, .48f, 77.2f), new Vector3(3.25f, 1.04f, .72f));

        public static Bounds DirectorsChairsBlackExpected() =>
            new Bounds(new Vector3(37.2f, .62f, 77.2f), new Vector3(3.15f, .56f, .68f));

        public static Bounds DirectorsChairsBlackClearance() =>
            new Bounds(new Vector3(37.2f, .62f, 77.2f), new Vector3(3.25f, .68f, .74f));

        public static Mesh DirectorsChairsPlanks()
        {
            var g = new Geo(1.5f);
            for (int i = 0; i < 3; i++)
            {
                var p = new Vector3(36f + i * 1.2f, CristalLakeBuilder.Height(36f + i * 1.2f, 77.2f), 77.2f);
                // Bottom front-to-back floor runner rails + front & rear scissor X-legs
                foreach (int s in new[] { -1, 1 })
                {
                    g.Bevel(p + new Vector3(s * .25f, .018f, 0f), new Vector3(.028f, .032f, .48f), Quaternion.identity, .004f);
                    // Seat-rail dowels at y = 0.45f
                    SmoothTube(g, p + new Vector3(s * .25f, .45f, -.24f), p + new Vector3(s * .25f, .45f, .24f), .016f, 8);
                    // Vertical backrest & armrest stiles rising from seat rail to y = 0.90f (rear) and y = 0.66f (front)
                    g.Bevel(p + new Vector3(s * .25f, .675f, .22f), new Vector3(.028f, .46f, .032f), Quaternion.identity, .004f);
                    g.Bevel(p + new Vector3(s * .25f, .555f, -.20f), new Vector3(.028f, .22f, .032f), Quaternion.identity, .004f);
                    // Shaped wooden armrests at y = 0.665f
                    g.Bevel(p + new Vector3(s * .25f, .665f, .01f), new Vector3(.048f, .024f, .48f), Quaternion.identity, .005f);
                }
                // Scissor X-legs (front & rear pairs)
                foreach (float z in new[] { -.21f, .21f })
                {
                    g.Bevel(p + new Vector3(0f, .23f, z - .01f), new Vector3(.024f, .62f, .018f), Quaternion.Euler(0f, 0f, 47f), .003f);
                    g.Bevel(p + new Vector3(0f, .23f, z + .01f), new Vector3(.024f, .62f, .018f), Quaternion.Euler(0f, 0f, -47f), .003f);
                }
            }
            return g.ToMesh("Wave2Prop");
        }

        public static Mesh DirectorsChairsBlack()
        {
            var g = new Geo(1.5f);
            for (int i = 0; i < 3; i++)
            {
                var p = new Vector3(36f + i * 1.2f, CristalLakeBuilder.Height(36f + i * 1.2f, 77.2f), 77.2f);
                // Taut slung canvas seat with slight dip in the middle & wrapped side sleeves over the seat dowels
                g.Soft(p + new Vector3(0f, .445f, 0f), new Vector3(.50f, .028f, .46f), Quaternion.identity, .010f, -.006f);
                foreach (int s in new[] { -1, 1 })
                    SmoothTube(g, p + new Vector3(s * .25f, .45f, -.22f), p + new Vector3(s * .25f, .45f, .22f), .020f, 10);

                // Taut canvas backrest sling wrapped around the rear stiles at y = 0.76f, z = +0.22f
                g.Soft(p + new Vector3(0f, .76f, .22f), new Vector3(.52f, .24f, .028f), Quaternion.identity, .008f, .004f);
                foreach (int s in new[] { -1, 1 })
                    g.Bevel(p + new Vector3(s * .25f, .76f, .22f), new Vector3(.038f, .245f, .040f), Quaternion.identity, .005f);
            }
            return g.ToMesh("Wave2Prop");
        }
    }
}
#endif
