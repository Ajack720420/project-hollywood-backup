#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Editor.WhiteParty;
using UnityEngine;

namespace ProjectHollywood.Editor.CristalLake
{
    /// <summary>
    /// Detailed replacement meshes for the Lodge's Label Office safe, desktop bill counter, 8-drawer lateral filing cabinet,
    /// Bunk Room tour duffel bag, hanging jackets, hardshell guitar case, and all 29 framed Gold &amp; Platinum Record awards.
    /// </summary>
    public static class LodgePropShapes
    {
        static void Append(Geo target, Mesh mesh)
        {
            try { target.AppendIndexed(mesh); }
            finally { Object.DestroyImmediate(mesh); }
        }

        // ---------------------------------------------------------------- 1. Label Office Vault Safe (CL_SafeGreen)

        public static Bounds SafeExpected(float floor) =>
            new Bounds(new Vector3(-13.4f, floor + .55f, 84.2f), new Vector3(.82f, 1.12f, .82f));

        public static Bounds SafeClearance(float floor) =>
            new Bounds(new Vector3(-13.4f, floor + .55f, 84.2f), new Vector3(.86f, 1.14f, .86f));

        public static Mesh LabelOfficeSafe(float floor)
        {
            var g = new Geo(.8f);
            var p = new PropMesh();
            var c = new Vector3(-13.4f, floor + .55f, 84.2f);

            // Heavy armored steel safe body: top stays flat at floor + 1.10f (c.y + .55f) under the cash bricks and bill counter.
            g.Bevel(c + new Vector3(0f, .01f, .02f), new Vector3(.78f, 1.06f, .76f), Quaternion.identity, .024f);
            g.Bevel(c + new Vector3(0f, .525f, 0f), new Vector3(.80f, .05f, .80f), Quaternion.identity, .012f);
            g.Bevel(c + new Vector3(0f, -.515f, 0f), new Vector3(.80f, .07f, .80f), Quaternion.identity, .014f);

            // South (-z) vault door jamb frame and thick recessed steel vault door slab at z = 83.80f (c.z - .40f).
            float fz = -.385f;
            foreach (int sx in new[] { -1, 1 })
                g.Bevel(c + new Vector3(sx * .365f, .01f, fz), new Vector3(.07f, 1.02f, .04f), Quaternion.identity, .010f);
            foreach (int sy in new[] { -1, 1 })
                g.Bevel(c + new Vector3(0f, sy * .485f, fz), new Vector3(.68f, .06f, .04f), Quaternion.identity, .010f);

            // Vault door slab + raised inner armor plate.
            g.Bevel(c + new Vector3(0f, .01f, -.392f), new Vector3(.64f, .90f, .036f), Quaternion.identity, .010f);
            g.Bevel(c + new Vector3(0f, .01f, -.406f), new Vector3(.54f, .78f, .016f), Quaternion.identity, .006f);

            // Two heavy external barrel hinges on the left (-x) edge of the south vault door.
            foreach (float hy in new[] { -.26f, .28f })
            {
                g.Bevel(c + new Vector3(-.325f, hy, -.402f), new Vector3(.065f, .045f, .028f), Quaternion.identity, .005f);
                p.Lathe(c + new Vector3(-.345f, hy - .055f, -.408f), new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(.018f, .006f),
                    new Vector2(.016f, .104f),
                    new Vector2(.022f, .110f),
                    new Vector2(0f, .116f),
                }, 14);
            }

            // Turned combination dial with knurled bezel at center-upper door, plus 3-spoke vault handle hub to the right.
            var dialRot = Quaternion.Euler(-90f, 0f, 0f);
            var dialAt = c + new Vector3(-.04f, .12f, -.412f);
            p.Lathe(dialAt, new[]
            {
                new Vector2(.058f, 0f),
                new Vector2(.058f, .008f),
                new Vector2(.048f, .012f),
                new Vector2(.042f, .026f),
                new Vector2(.016f, .029f),
                new Vector2(0f, .028f),
            }, 22, dialRot);

            var hubAt = c + new Vector3(.12f, -.04f, -.412f);
            p.Lathe(hubAt, new[]
            {
                new Vector2(.036f, 0f),
                new Vector2(.032f, .012f),
                new Vector2(.022f, .028f),
                new Vector2(0f, .030f),
            }, 16, dialRot);
            for (int k = 0; k < 3; k++)
            {
                float ang = (30f + k * 120f) * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0f);
                var start = hubAt + new Vector3(0f, 0f, -.020f) + dir * .016f;
                var tip = hubAt + new Vector3(0f, 0f, -.024f) + dir * .088f;
                p.Rod(start, tip, .0065f, .0085f, 8);
                p.Ellipsoid(tip, Vector3.one * .012f, 6, 10);
            }

            // East (+x) side armor molding facing the room center so the safe reads detailed from both sightlines.
            g.Bevel(c + new Vector3(.392f, .01f, 0f), new Vector3(.024f, .86f, .62f), Quaternion.identity, .008f);
            g.Bevel(c + new Vector3(.402f, .01f, 0f), new Vector3(.012f, .72f, .48f), Quaternion.identity, .005f);

            Append(g, p.ToMesh("SafeParts"));
            return g.ToMesh("LabelOfficeVaultSafe");
        }

        // ---------------------------------------------------------------- 2. Label Office Bill Counter (CL_CounterGrey)

        public static Bounds CashCounterExpected(float floor)
        {
            float safeTop = floor + 1.1f;
            return new Bounds(new Vector3(-13.15f, safeTop + .09f, 84.35f), new Vector3(.30f, .20f, .28f));
        }

        public static Bounds CashCounterClearance(float floor)
        {
            float safeTop = floor + 1.1f;
            return new Bounds(new Vector3(-13.15f, safeTop + .095f, 84.35f), new Vector3(.32f, .22f, .30f));
        }

        public static Mesh LabelOfficeCashCounter(float floor)
        {
            float safeTop = floor + 1.1f;
            var c = new Vector3(-13.15f, safeTop, 84.35f);
            var g = new Geo(.5f);
            var p = new PropMesh();

            // Lower chassis base and lower front bill-stacker pocket (facing -z).
            g.Bevel(c + new Vector3(0f, .038f, .01f), new Vector3(.26f, .072f, .23f), Quaternion.identity, .012f);
            g.Bevel(c + new Vector3(0f, .016f, -.095f), new Vector3(.22f, .028f, .065f), Quaternion.identity, .006f);

            // Left and right sculpted side cheeks rising to .175f.
            foreach (int sx in new[] { -1, 1 })
            {
                g.Bevel(c + new Vector3(sx * .116f, .092f, 0f), new Vector3(.042f, .176f, .245f), Quaternion.identity, .012f);
                // Upper hopper bill-guide fins.
                g.Bevel(c + new Vector3(sx * .072f, .155f, .065f), new Vector3(.008f, .048f, .095f),
                    Quaternion.Euler(-22f, 0f, 0f), .002f);
            }

            // Upper front readout bridge framing the existing GlowScreen at (-13.15f, safeTop + .15f, 84.22f) -> c + (0, .15f, -.13f).
            // Front face sits at z = c.z - .126f (84.224f), right behind the GlowScreen at 84.220f!
            g.Bevel(c + new Vector3(0f, .148f, -.078f), new Vector3(.23f, .062f, .096f), Quaternion.identity, .010f);
            // Keypad buttons on the right of the digital screen.
            for (int row = 0; row < 2; row++)
                for (int col = 0; col < 3; col++)
                    g.Box(c + new Vector3(.062f + col * .014f, .142f + row * .014f, -.127f), new Vector3(.010f, .010f, .005f));

            // Slanted rear hopper feed tray + internal friction roller cylinder.
            g.Bevel(c + new Vector3(0f, .135f, .072f), new Vector3(.19f, .018f, .115f), Quaternion.Euler(-26f, 0f, 0f), .005f);
            p.Rod(c + new Vector3(-.092f, .088f, -.025f), c + new Vector3(.092f, .088f, -.025f), .028f, .028f, 14);

            Append(g, p.ToMesh("CashCounterParts"));
            return g.ToMesh("LabelOfficeCashCounter");
        }

        // ---------------------------------------------------------------- 3. Label Office 8-Drawer Filing Cabinet (CL_GalvanisedSteel)

        public static Bounds FilingCabinetExpected(float floor) =>
            new Bounds(new Vector3(-4.2f, floor + .7f, 84.4f), new Vector3(1.62f, 1.42f, .57f));

        public static Bounds FilingCabinetClearance(float floor) =>
            new Bounds(new Vector3(-4.2f, floor + .7f, 84.4f), new Vector3(1.64f, 1.44f, .60f));

        public static Mesh LabelOfficeFilingCabinet(float floor)
        {
            var c = new Vector3(-4.2f, floor + .7f, 84.4f);
            var g = new Geo(1.0f);
            var p = new PropMesh();

            // Main steel cabinet carcass, overhanging top cap, recessed toe kick, and central vertical divider mullion.
            g.Bevel(c + new Vector3(0f, .01f, .015f), new Vector3(1.56f, 1.34f, .51f), Quaternion.identity, .018f);
            g.Bevel(c + new Vector3(0f, .682f, 0f), new Vector3(1.60f, .036f, .55f), Quaternion.identity, .009f);
            g.Bevel(c + new Vector3(0f, -.665f, .02f), new Vector3(1.54f, .07f, .50f), Quaternion.identity, .010f);
            g.Bevel(c + new Vector3(0f, .01f, -.248f), new Vector3(.036f, 1.30f, .032f), Quaternion.identity, .006f);
            foreach (int sx in new[] { -1, 1 })
                g.Bevel(c + new Vector3(sx * .775f, .01f, -.248f), new Vector3(.042f, 1.30f, .032f), Quaternion.identity, .006f);

            // 2 columns x 4 rows of recessed steel drawer fronts on the south (-z) face, each with label holder & pull handle.
            float fz = -.255f;
            foreach (int col in new[] { -1, 1 })
            {
                float dx = col * .385f;
                for (int row = 0; row < 4; row++)
                {
                    float dy = -.465f + row * .315f;
                    g.Bevel(c + new Vector3(dx, dy, fz), new Vector3(.71f, .288f, .028f), Quaternion.identity, .008f);
                    // Label card holder frame near top of drawer.
                    g.Bevel(c + new Vector3(dx, dy + .065f, fz - .015f), new Vector3(.11f, .048f, .008f), Quaternion.identity, .002f);
                    // Sculpted pull handle bar below label holder.
                    p.Tube(new[]
                    {
                        c + new Vector3(dx - .095f, dy - .025f, fz - .010f),
                        c + new Vector3(dx - .095f, dy - .025f, fz - .028f),
                        c + new Vector3(dx + .095f, dy - .025f, fz - .028f),
                        c + new Vector3(dx + .095f, dy - .025f, fz - .010f),
                    }, new[] { .006f, .006f, .006f, .006f }, 8, true);
                }
                // Plunger lock cylinder at top-right of each bay.
                p.Lathe(c + new Vector3(dx + .31f, .58f, fz - .012f), new[]
                {
                    new Vector2(.012f, 0f),
                    new Vector2(.012f, .008f),
                    new Vector2(0f, .009f),
                }, 12, Quaternion.Euler(-90f, 0f, 0f));
            }

            Append(g, p.ToMesh("FilingCabinetParts"));
            return g.ToMesh("LabelOfficeFilingCabinet");
        }

        // ---------------------------------------------------------------- 4. Bunk Room Duffel Bag, Hanging Jackets & Guitar Case

        public static Bounds DuffelBagExpected(float floor) =>
            new Bounds(new Vector3(13.2f, floor + 1.95f, 79.75f), new Vector3(.48f, .36f, .80f));

        public static Bounds DuffelBagClearance(float floor) =>
            new Bounds(new Vector3(13.2f, floor + 1.96f, 79.75f), new Vector3(.50f, .42f, .82f));

        public static Mesh BunkRoomDuffelBag(float floor)
        {
            var g = new Geo(.6f);
            var p = new PropMesh();
            var c = new Vector3(13.2f, floor + 1.95f, 79.75f);

            // Cylindrical canvas tour duffel body along Z with natural soft middle sag and piped end caps.
            p.Tube(new[]
            {
                c + new Vector3(0f, .01f, -.34f),
                c + new Vector3(0f, -.005f, -.18f),
                c + new Vector3(0f, -.012f, 0f),
                c + new Vector3(0f, -.005f, .18f),
                c + new Vector3(0f, .01f, .34f),
            }, new[] { .155f, .178f, .185f, .178f, .155f }, 18, true);

            // Piped seam rings at both ends + zippered end-pocket domes + side stash pocket.
            foreach (int sz in new[] { -1, 1 })
            {
                p.Ring(c + new Vector3(0f, .01f, sz * .32f), Vector3.forward, .160f, .010f, 18, 6);
                p.Ellipsoid(c + new Vector3(0f, .01f, sz * .345f), new Vector3(.135f, .135f, .035f), 6, 14);
            }
            g.Bevel(c + new Vector3(-.165f, -.01f, 0f), new Vector3(.045f, .14f, .28f), Quaternion.identity, .014f);

            // Top zipper welt ridge and twin webbing carry handles arching to a central padded grip wrap.
            g.Bevel(c + new Vector3(0f, .172f, 0f), new Vector3(.024f, .014f, .58f), Quaternion.identity, .004f);
            foreach (float hz in new[] { -.12f, .12f })
            {
                p.Tube(new[]
                {
                    c + new Vector3(-.165f, .02f, hz),
                    c + new Vector3(-.12f, .15f, hz * .65f),
                    c + new Vector3(0f, .205f, 0f),
                    c + new Vector3(.12f, .15f, hz * .65f),
                    c + new Vector3(.165f, .02f, hz),
                }, new[] { .009f, .009f, .012f, .009f, .009f }, 8, false);
            }
            g.Bevel(c + new Vector3(0f, .205f, 0f), new Vector3(.042f, .026f, .095f), Quaternion.identity, .008f);

            Append(g, p.ToMesh("DuffelBagParts"));
            return g.ToMesh("BunkRoomDuffelBag");
        }

        public static Bounds HangingJacketExpected(float floor, float yOffset, float z) =>
            new Bounds(new Vector3(3.21f, floor + yOffset, z), new Vector3(.28f, .80f, .48f));

        public static Bounds HangingJacketClearance(float floor, float yOffset, float z) =>
            new Bounds(new Vector3(3.21f, floor + yOffset, z), new Vector3(.30f, .84f, .50f));

        public static Mesh BunkRoomJacket(float floor, float yOffset, float z)
        {
            var g = new Geo(.6f);
            var p = new PropMesh();
            var c = new Vector3(3.21f, floor + yOffset, z);

            // Collar/hood loop draped over the coat hook at top (c.y + .34f ~ floor + 1.72..1.74f).
            p.Tube(new[]
            {
                c + new Vector3(.01f, .24f, -.065f),
                c + new Vector3(-.02f, .33f, -.045f),
                c + new Vector3(-.04f, .355f, 0f),
                c + new Vector3(-.02f, .33f, .045f),
                c + new Vector3(.01f, .24f, .065f),
            }, new[] { .028f, .032f, .034f, .032f, .028f }, 10, true);

            // Lofted draped jacket torso hanging against the west wall (facing +x into the room).
            const int rowsCount = 9, colsCount = 18;
            var rows = new List<Vector3[]>(rowsCount);
            for (int r = 0; r < rowsCount; r++)
            {
                float v = r / (float)(rowsCount - 1); // 0 = shoulder yoke, 1 = ribbed hem
                float y = Mathf.Lerp(.25f, -.34f, v);
                float halfZ = v < .25f
                    ? Mathf.Lerp(.09f, .165f, Mathf.Sin(v / .25f * Mathf.PI * .5f))
                    : Mathf.Lerp(.165f, .135f, (v - .25f) / .75f);
                float halfX = Mathf.Lerp(.055f, .078f, Mathf.Sin(v * Mathf.PI));
                var row = new Vector3[colsCount + 1];
                for (int col = 0; col <= colsCount; col++)
                {
                    float ang = col / (float)colsCount * Mathf.PI * 2f;
                    float fold = .008f * Mathf.Sin(ang * 5f + v * 1.5f);
                    float rx = (halfX + fold) * Mathf.Cos(ang);
                    float rz = (halfZ + fold * 1.2f) * Mathf.Sin(ang);
                    row[col] = c + new Vector3(rx, y, rz);
                }
                rows.Add(row);
            }
            g.Loft(rows, c);

            // Front placket welt ridge (+x) and bottom ribbed hem band.
            g.Bevel(c + new Vector3(.068f, -.04f, 0f), new Vector3(.016f, .54f, .032f), Quaternion.identity, .004f);
            p.Ellipsoid(c + new Vector3(0f, -.33f, 0f), new Vector3(.062f, .032f, .135f), 6, 14);

            // Left and right hanging sleeves with ribbed cuffs.
            foreach (int sz in new[] { -1, 1 })
            {
                p.Tube(new[]
                {
                    c + new Vector3(0f, .20f, sz * .135f),
                    c + new Vector3(.012f, .06f, sz * .178f),
                    c + new Vector3(.018f, -.12f, sz * .188f),
                    c + new Vector3(.012f, -.27f, sz * .175f),
                }, new[] { .048f, .044f, .040f, .034f }, 10, true);
            }

            Append(g, p.ToMesh("HangingJacketParts"));
            return g.ToMesh("BunkRoomHangingJacket");
        }

        public static Bounds GuitarCaseExpected(float floor) =>
            new Bounds(new Vector3(8.54f, floor + .56f, 84.38f), new Vector3(.56f, 1.18f, .42f));

        public static Bounds GuitarCaseClearance(float floor) =>
            new Bounds(new Vector3(8.54f, floor + .56f, 84.38f), new Vector3(.60f, 1.22f, .46f));

        public static Mesh BunkRoomGuitarCase(float floor)
        {
            var g = new Geo(.6f);
            var p = new PropMesh();
            var gcase = new Vector3(8.6f, floor, 84.48f);
            var lean = Quaternion.Euler(-10f, 0f, 6f);
            Vector3 P(float x, float y, float z) => gcase + lean * new Vector3(x, y, z);
            Vector3 right = lean * Vector3.right, up = lean * Vector3.up, fwd = lean * Vector3.forward;

            // Contoured hardshell dreadnought guitar case outline: waisted figure-8 body (y = .02.. .63) + neck housing (y = .63.. 1.10).
            var outline = new List<Vector2>();
            const int bodyPts = 28;
            for (int i = 0; i <= bodyPts; i++)
            {
                float t = i / (float)bodyPts; // -PI*0.82 to +PI*0.82 around lower bout, waist, and upper bout shoulders
                float th = Mathf.Lerp(-Mathf.PI * .84f, Mathf.PI * .84f, t);
                float u = (1f - Mathf.Cos(th)) * .5f;
                float y = Mathf.Lerp(.025f, .635f, u);
                float w = .175f + .065f * Mathf.Exp(-Mathf.Pow((u - .26f) / .22f, 2f))
                                - .052f * Mathf.Exp(-Mathf.Pow((u - .56f) / .14f, 2f))
                                + .035f * Mathf.Exp(-Mathf.Pow((u - .80f) / .18f, 2f));
                outline.Add(new Vector2(Mathf.Sin(th) * w, y));
            }
            // Tapered neck and flared headstock compartment at top of case (y = .635f.. 1.10f).
            outline.Add(new Vector2(.082f, .66f));
            outline.Add(new Vector2(.076f, .96f));
            outline.Add(new Vector2(.092f, 1.02f));
            outline.Add(new Vector2(.082f, 1.10f));
            outline.Add(new Vector2(-.082f, 1.10f));
            outline.Add(new Vector2(-.092f, 1.02f));
            outline.Add(new Vector2(-.076f, .96f));
            outline.Add(new Vector2(-.082f, .66f));

            // Extrude hardshell case body from z = -.065f (front lid, right behind the Chrome latch at z = -.070f) to z = +.065f.
            g.Slab(P(0f, 0f, -.065f), right, up, fwd, .130f, outline);

            // Arched plush top dome on the front lid (-z) and raised valence seam rim + side carry handle at the waist.
            g.Bevel(P(0f, .31f, -.058f), new Vector3(.30f, .46f, .022f), lean, .010f);
            g.Bevel(P(0f, .86f, -.056f), new Vector3(.135f, .44f, .020f), lean, .008f);
            p.Tube(new[]
            {
                P(.142f, .38f, 0f),
                P(.175f, .40f, 0f),
                P(.175f, .50f, 0f),
                P(.142f, .52f, 0f),
            }, new[] { .009f, .011f, .011f, .009f }, 8, true);

            Append(g, p.ToMesh("GuitarCaseParts"));
            return g.ToMesh("BunkRoomGuitarCase");
        }

        // ---------------------------------------------------------------- 5. Framed Gold & Platinum Record Awards (29 instances)

        public static Bounds RecordDiscExpected(Vector3 centre, Vector3 outward, float size = .55f)
        {
            var r = Quaternion.LookRotation(outward);
            var c = centre + outward * .02f + r * Vector3.up * (size * .08f);
            float rad = size * .36f;
            var boxSize = r * new Vector3(rad * 2.15f, rad * 2.15f, .03f);
            return new Bounds(c, new Vector3(Mathf.Abs(boxSize.x) + .01f, Mathf.Abs(boxSize.y) + .01f, Mathf.Abs(boxSize.z) + .01f));
        }

        public static Bounds RecordDiscClearance(Vector3 centre, Vector3 outward, float size = .55f)
        {
            var r = Quaternion.LookRotation(outward);
            var c = centre + outward * .02f + r * Vector3.up * (size * .08f);
            float rad = size * .36f;
            var boxSize = r * new Vector3(rad * 2.25f, rad * 2.25f, .04f);
            return new Bounds(c, new Vector3(Mathf.Abs(boxSize.x) + .02f, Mathf.Abs(boxSize.y) + .02f, Mathf.Abs(boxSize.z) + .02f));
        }

        public static Mesh RecordDisc(Vector3 centre, Vector3 outward, float size = .55f)
        {
            var p = new PropMesh();
            var r = Quaternion.LookRotation(outward);
            var c = centre + outward * .0185f + r * Vector3.up * (size * .08f);
            float rad = size * .36f;
            var latheRot = r * Quaternion.Euler(90f, 0f, 0f);

            // 32-segment bevel-edged LP vinyl disc with concentric track-band grooves so gold/platinum catches realistic radial highlights.
            p.Lathe(c, new[]
            {
                new Vector2(rad * .98f, 0f),
                new Vector2(rad, .0015f),
                new Vector2(rad * .985f, .0032f),
                new Vector2(rad * .82f, .0026f),
                new Vector2(rad * .80f, .0034f),
                new Vector2(rad * .62f, .0026f),
                new Vector2(rad * .60f, .0034f),
                new Vector2(rad * .40f, .0026f),
                new Vector2(rad * .36f, .0036f),
                new Vector2(rad * .04f, .0036f),
                new Vector2(0f, .001f),
            }, 32, latheRot);

            return p.ToMesh("FramedRecordDisc");
        }

        public static Bounds RecordFrameExpected(Vector3 centre, Vector3 outward, float size = .55f)
        {
            var r = Quaternion.LookRotation(outward);
            var boxSize = r * new Vector3(size + .02f, size * 1.25f + .02f, .052f);
            return new Bounds(centre + outward * .002f,
                new Vector3(Mathf.Abs(boxSize.x) + .01f, Mathf.Abs(boxSize.y) + .01f, Mathf.Abs(boxSize.z) + .01f));
        }

        public static Bounds RecordFrameClearance(Vector3 centre, Vector3 outward, float size = .55f)
        {
            var r = Quaternion.LookRotation(outward);
            var boxSize = r * new Vector3(size + .03f, size * 1.25f + .03f, .058f);
            return new Bounds(centre + outward * .002f,
                new Vector3(Mathf.Abs(boxSize.x) + .01f, Mathf.Abs(boxSize.y) + .01f, Mathf.Abs(boxSize.z) + .01f));
        }

        public static Mesh RecordFrameAndLabel(Vector3 centre, Vector3 outward, float size = .55f)
        {
            var g = new Geo(.6f);
            var p = new PropMesh();
            var r = Quaternion.LookRotation(outward);
            Vector3 P(float x, float y, float z) => centre + r * new Vector3(x, y, z);

            float w = size, h = size * 1.25f, rail = Mathf.Max(.024f, size * .055f);
            // Recessed matte shadow-box backing board + 4 molded outer gallery frame rails/stiles.
            g.Bevel(P(0f, 0f, -.003f), new Vector3(w - rail, h - rail, .026f), r, .004f);
            foreach (int sx in new[] { -1, 1 })
                g.Bevel(P(sx * (w * .5f - rail * .5f), 0f, .002f), new Vector3(rail, h, .036f), r, .006f);
            foreach (int sy in new[] { -1, 1 })
                g.Bevel(P(0f, sy * (h * .5f - rail * .5f), .002f), new Vector3(w - rail * 1.6f, rail, .036f), r, .006f);

            // Circular 28-segment center record label + central spindle pin (replaces the old square box label!).
            var discCenter = centre + outward * .0222f + r * Vector3.up * (size * .08f);
            float labelRad = size * .36f * .32f;
            var latheRot = r * Quaternion.Euler(90f, 0f, 0f);
            p.Lathe(discCenter, new[]
            {
                new Vector2(labelRad, 0f),
                new Vector2(labelRad, .0016f),
                new Vector2(labelRad * .22f, .0016f),
                new Vector2(labelRad * .16f, .0042f),
                new Vector2(0f, .0042f),
            }, 28, latheRot);

            Append(g, p.ToMesh("RecordFrameParts"));
            return g.ToMesh("FramedRecordShadowBoxAndLabel");
        }

        public static Bounds RecordPlaqueExpected(Vector3 centre, Vector3 outward, float size = .55f)
        {
            var r = Quaternion.LookRotation(outward);
            var pPos = centre + outward * .019f + r * Vector3.up * (-size * .5f);
            var boxSize = r * new Vector3(size * .72f, size * .12f, .016f);
            return new Bounds(pPos, new Vector3(Mathf.Abs(boxSize.x) + .01f, Mathf.Abs(boxSize.y) + .01f, Mathf.Abs(boxSize.z) + .01f));
        }

        public static Bounds RecordPlaqueClearance(Vector3 centre, Vector3 outward, float size = .55f)
        {
            var r = Quaternion.LookRotation(outward);
            var pPos = centre + outward * .019f + r * Vector3.up * (-size * .5f);
            var boxSize = r * new Vector3(size * .76f, size * .16f, .024f);
            return new Bounds(pPos, new Vector3(Mathf.Abs(boxSize.x) + .01f, Mathf.Abs(boxSize.y) + .01f, Mathf.Abs(boxSize.z) + .01f));
        }

        public static Mesh RecordPlaque(Vector3 centre, Vector3 outward, float size = .55f)
        {
            var g = new Geo(.5f);
            var r = Quaternion.LookRotation(outward);
            var pPos = centre + outward * .0185f + r * Vector3.up * (-size * .5f);
            g.Bevel(pPos, new Vector3(size * .70f, size * .10f, .005f), r, .0015f);
            g.Bevel(pPos + outward * .002f, new Vector3(size * .64f, size * .076f, .004f), r, .0012f);
            return g.ToMesh("FramedRecordPlaque");
        }
    }
}
#endif
