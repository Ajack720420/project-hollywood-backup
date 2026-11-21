#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Editor.WhiteParty;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Editor.CristalLake
{
    /// <summary>
    /// Detailed replacement meshes for the Ranger Station desk equipment (vintage rotary telephone, VHF base-station radio,
    /// wall first-aid cabinet), the Fire Tower lookout chair and shelf radio, the Camp Generator canopy, and the VIP Clearing's
    /// hanging white fur coat.
    /// </summary>
    public static class RangerAndWestPropShapes
    {
        public static void Append(Geo target, Mesh mesh)
        {
            try { target.AppendIndexed(mesh); }
            finally { Object.DestroyImmediate(mesh); }
        }

        // ---------------------------------------------------------------- 1. Ranger Station Rotary Phone (CL_RotaryPhone)

        public static Bounds RotaryPhoneExpected(float floor) =>
            new Bounds(new Vector3(-44.8f, floor + .86f, -81.3f), new Vector3(.27f, .19f, .21f));

        public static Bounds RotaryPhoneClearance(float floor) =>
            new Bounds(new Vector3(-44.8f, floor + .865f, -81.3f), new Vector3(.32f, .23f, .26f));

        public static Mesh RotaryPhone(float floor)
        {
            var g = new Geo(.5f);
            var p = new PropMesh();
            float deskY = floor + .76f;
            var c = new Vector3(-44.8f, deskY, -81.3f);

            // Four rubber corner feet resting on the tabletop (deskY = 1.06).
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                    g.Cylinder(c + new Vector3(sx * .088f, 0f, sz * .068f), .016f, .008f, 10, true, true);

            // Lower base plinth and sculpted sloped Bell-500 body shell (front faces +z toward the chair/room).
            g.Bevel(c + new Vector3(0f, .022f, 0f), new Vector3(.224f, .030f, .184f), Quaternion.identity, .009f);

            // Lofted sloped upper body: low at the front (+z), rising to the cradle deck at the back (-z).
            var rows = new List<Vector3[]>();
            var profileZ = new[]
            {
                (z: .086f, y: .032f, w: .102f),
                (z: .062f, y: .056f, w: .104f),
                (z: .010f, y: .086f, w: .098f),
                (z: -.032f, y: .104f, w: .092f),
                (z: -.074f, y: .102f, w: .088f),
                (z: -.088f, y: .034f, w: .096f),
            };
            foreach (var s in profileZ)
            {
                var row = new Vector3[9];
                for (int i = 0; i < 9; i++)
                {
                    float t = i / 8f * 2f - 1f;
                    float arch = Mathf.Sqrt(Mathf.Max(0f, 1f - t * t * .35f));
                    float x = t * s.w;
                    float y = s.y * (.82f + .18f * arch);
                    row[i] = c + new Vector3(x, y, s.z);
                }
                rows.Add(row);
            }
            g.Loft(rows, c + new Vector3(0f, .04f, 0f));

            // Side cheeks closing the lofted body cleanly.
            foreach (int sx in new[] { -1, 1 })
            {
                g.Bevel(c + new Vector3(sx * .092f, .058f, -.005f), new Vector3(.026f, .072f, .162f),
                    Quaternion.Euler(14f, 0f, 0f), .008f);
                // Cradle horns and plunger prongs on the upper deck.
                g.Bevel(c + new Vector3(sx * .064f, .112f, -.038f), new Vector3(.028f, .028f, .044f), Quaternion.identity, .006f);
                g.Bevel(c + new Vector3(sx * .078f, .122f, -.038f), new Vector3(.012f, .022f, .038f), Quaternion.identity, .003f);
                g.Cylinder(c + new Vector3(sx * .038f, .100f, -.038f), .006f, .022f, 8, true, false);
            }

            // Angled rotary dial on the sloped front face (+z).
            var dialCenter = c + new Vector3(0f, .068f, .030f);
            var dialRot = Quaternion.Euler(56f, 0f, 0f);
            p.Lathe(dialCenter, new[]
            {
                new Vector2(.054f, -.006f),
                new Vector2(.056f, .002f),
                new Vector2(.050f, .008f),
                new Vector2(.044f, .004f),
                new Vector2(.016f, .004f),
                new Vector2(.016f, .010f),
                new Vector2(0f, .011f),
            }, 24, dialRot);

            // 10 circular finger-wheel bosses around the rotary dial arc + finger stop bracket at bottom-right.
            var dialUp = dialRot * Vector3.up;
            for (int k = 0; k < 10; k++)
            {
                float ang = (42f + k * 26.5f) * Mathf.Deg2Rad;
                var holePos = dialCenter + dialRot * new Vector3(Mathf.Cos(ang) * .033f, .006f, Mathf.Sin(ang) * .033f);
                p.Ring(holePos, dialUp, .0062f, .0018f, 10, 5);
            }
            g.Bevel(dialCenter + dialRot * new Vector3(.032f, .008f, -.024f), new Vector3(.012f, .006f, .026f),
                dialRot * Quaternion.Euler(0f, -35f, 0f), .002f);

            // Sculpted G-type handset resting across the cradle horns (along X at z = -.038f, y = .148f).
            var hCenter = c + new Vector3(0f, .148f, -.038f);
            p.Tube(new[]
            {
                hCenter + new Vector3(-.092f, -.008f, 0f),
                hCenter + new Vector3(-.052f, .006f, 0f),
                hCenter + new Vector3(0f, .010f, 0f),
                hCenter + new Vector3(.052f, .006f, 0f),
                hCenter + new Vector3(.092f, -.008f, 0f),
            }, new[] { .014f, .016f, .018f, .016f, .014f }, 12, true);
            g.Bevel(hCenter + new Vector3(0f, .016f, 0f), new Vector3(.13f, .014f, .024f), Quaternion.identity, .004f);

            // Left & right angled ear/mouth receiver cups.
            foreach (int sx in new[] { -1, 1 })
            {
                var bellOrigin = hCenter + new Vector3(sx * .094f, -.006f, 0f);
                var bellRot = Quaternion.Euler(0f, 0f, sx * 162f);
                p.Lathe(bellOrigin, new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(.022f, .002f),
                    new Vector2(.032f, .016f),
                    new Vector2(.034f, .026f),
                    new Vector2(.028f, .032f),
                    new Vector2(.012f, .034f),
                    new Vector2(0f, .033f),
                }, 18, bellRot);
            }

            // Coiled handset cord along the left side from rear grommet to left receiver cup.
            var cordPath = new List<Vector3>();
            var cordRadii = new List<float>();
            var cordStart = c + new Vector3(-.104f, .028f, -.055f);
            var cordEnd = hCenter + new Vector3(-.106f, -.018f, -.005f);
            const int coilSteps = 36;
            for (int i = 0; i <= coilSteps; i++)
            {
                float t = i / (float)coilSteps;
                var spine = Vector3.Lerp(cordStart, cordEnd, t) +
                            new Vector3(-.018f * Mathf.Sin(t * Mathf.PI), -.022f * Mathf.Sin(t * Mathf.PI), .015f * Mathf.Sin(t * Mathf.PI));
                float coilAng = t * Mathf.PI * 2f * 7f;
                float coilR = .008f * Mathf.Sin(t * Mathf.PI);
                cordPath.Add(spine + new Vector3(Mathf.Cos(coilAng) * coilR, 0f, Mathf.Sin(coilAng) * coilR));
                cordRadii.Add(.0042f);
            }
            p.Tube(cordPath, cordRadii, 6, true);

            Append(g, p.ToMesh("RotaryPhoneParts"));
            return g.ToMesh("RangerStationRotaryPhone");
        }

        // ---------------------------------------------------------------- 2. Ranger Desk Radio Set (CL_GalvanisedSteel + CL_GlowRed)

        public static Bounds RadioSetExpected(float floor) =>
            new Bounds(new Vector3(-43.6f, floor + .95f, -81.35f), new Vector3(.61f, .36f, .41f));

        public static Bounds RadioSetClearance(float floor) =>
            new Bounds(new Vector3(-43.58f, floor + 1.03f, -81.34f), new Vector3(.68f, .55f, .46f));

        public static Mesh RadioTransceiver(float floor)
        {
            var g = new Geo(.8f);
            var p = new PropMesh();
            float deskY = floor + .76f;
            var c = new Vector3(-43.6f, deskY, -81.35f);

            // Shock-mount feet resting directly on the tabletop (deskY = 1.06) and lower cradle rail.
            foreach (int sx in new[] { -1, 1 })
            {
                g.Bevel(c + new Vector3(sx * .24f, .016f, 0f), new Vector3(.045f, .032f, .34f), Quaternion.identity, .006f);
                foreach (int sz in new[] { -1, 1 })
                    g.Cylinder(c + new Vector3(sx * .24f, 0f, sz * .14f), .022f, .016f, 10, true, true);
            }

            // Main steel transceiver cabinet housing + protruding front bezel frame (facing +z).
            g.Bevel(c + new Vector3(0f, .195f, -.008f), new Vector3(.58f, .33f, .37f), Quaternion.identity, .016f);
            // Front perimeter bezel walls framing the recessed faceplate.
            float fz = .182f;
            g.Bevel(c + new Vector3(0f, .350f, fz), new Vector3(.58f, .022f, .028f), Quaternion.identity, .005f);
            g.Bevel(c + new Vector3(0f, .040f, fz), new Vector3(.58f, .022f, .028f), Quaternion.identity, .005f);
            g.Bevel(c + new Vector3(-.278f, .195f, fz), new Vector3(.024f, .31f, .028f), Quaternion.identity, .005f);
            g.Bevel(c + new Vector3(.278f, .195f, fz), new Vector3(.024f, .31f, .028f), Quaternion.identity, .005f);
            g.Bevel(c + new Vector3(-.02f, .195f, fz - .004f), new Vector3(.018f, .29f, .020f), Quaternion.identity, .004f);

            // Left front bay: monitor speaker louver grille (8 horizontal angled slats + circular speaker ring behind).
            p.Ring(c + new Vector3(-.15f, .195f, fz - .006f), Vector3.forward, .095f, .008f, 20, 6);
            for (int i = 0; i < 8; i++)
            {
                float ly = .085f + i * .031f;
                g.Bevel(c + new Vector3(-.15f, ly, fz), new Vector3(.21f, .014f, .016f), Quaternion.Euler(18f, 0f, 0f), .003f);
            }

            // Right-upper front bay: frequency scale & S-meter window bezel (keeping x = +0.20, y = .24, z = +.21 clear for GlowRed).
            g.Bevel(c + new Vector3(.105f, .265f, fz), new Vector3(.19f, .085f, .016f), Quaternion.identity, .004f);
            g.Bevel(c + new Vector3(.105f, .265f, fz + .004f), new Vector3(.16f, .052f, .008f), Quaternion.identity, .002f);
            // Frequency needle pointer inside window.
            g.Box(c + new Vector3(.085f, .265f, fz + .009f), new Vector3(.006f, .046f, .004f));
            // Bezel collar around the GlowRed pilot indicator at (-43.4, S(1.0), -81.14) -> c + (.20, .24, .21).
            p.Ring(c + new Vector3(.20f, .24f, .192f), Vector3.forward, .022f, .005f, 16, 6);

            // Right-lower front bay: large turned VFO tuning dial + 4 rotary control knobs + 3 toggle switches.
            var dialRot = Quaternion.Euler(90f, 0f, 0f);
            p.Lathe(c + new Vector3(.075f, .125f, fz), new[]
            {
                new Vector2(.046f, 0f),
                new Vector2(.046f, .012f),
                new Vector2(.038f, .016f),
                new Vector2(.036f, .030f),
                new Vector2(.012f, .032f),
                new Vector2(0f, .030f),
            }, 20, dialRot);

            foreach (var (kx, ky) in new[] { (.175f, .155f), (.225f, .155f), (.175f, .095f), (.225f, .095f) })
            {
                p.Lathe(c + new Vector3(kx, ky, fz), new[]
                {
                    new Vector2(.018f, 0f),
                    new Vector2(.018f, .008f),
                    new Vector2(.014f, .022f),
                    new Vector2(0f, .023f),
                }, 14, dialRot);
            }

            for (int k = 0; k < 3; k++)
            {
                var sw = c + new Vector3(.02f + k * .032f, .195f, fz);
                p.Ring(sw, Vector3.forward, .007f, .0025f, 10, 5);
                p.Rod(sw, sw + new Vector3(0f, .008f, .018f), .003f, .0045f, 8);
            }

            // Front rack guard handles on left and right edges.
            foreach (float hx in new[] { -.265f, .265f })
            {
                p.Tube(new[]
                {
                    c + new Vector3(hx, .075f, fz),
                    c + new Vector3(hx, .075f, fz + .032f),
                    c + new Vector3(hx, .315f, fz + .032f),
                    c + new Vector3(hx, .315f, fz),
                }, new[] { .006f, .006f, .006f, .006f }, 8, true);
            }

            // Top ventilation ribs + rear-right whip antenna mast.
            for (int i = 0; i < 6; i++)
                g.Bevel(c + new Vector3(-.12f + i * .048f, .362f, -.04f), new Vector3(.024f, .008f, .22f), Quaternion.identity, .002f);

            var antBase = c + new Vector3(.22f, .36f, -.13f);
            g.Cylinder(antBase, .022f, .028f, 12, true, false);
            g.Cylinder(antBase + Vector3.up * .028f, .012f, .030f, 10, true, false);
            p.Rod(antBase + Vector3.up * .05f, antBase + new Vector3(.02f, .165f, -.01f), .005f, .003f, 8);
            p.Ellipsoid(antBase + new Vector3(.02f, .168f, -.01f), Vector3.one * .006f, 6, 8);

            // Right-side bracket & sculpted push-to-talk (PTT) hand microphone with coiled cord.
            var micPos = c + new Vector3(.306f, .21f, .02f);
            g.Bevel(c + new Vector3(.292f, .21f, .02f), new Vector3(.016f, .045f, .04f), Quaternion.identity, .003f);
            var micRot = Quaternion.Euler(12f, 0f, -8f);
            g.Bevel(micPos, new Vector3(.034f, .088f, .054f), micRot, .010f);
            g.Bevel(micPos + micRot * new Vector3(.016f, .01f, 0f), new Vector3(.008f, .052f, .036f), micRot, .002f);
            p.Rod(micPos + new Vector3(0f, -.044f, 0f), c + new Vector3(.285f, .065f, .12f), .006f, .006f, 8);
            p.Rod(c + new Vector3(.285f, .065f, .12f), c + new Vector3(.245f, .065f, fz + .008f), .006f, .007f, 8);

            Append(g, p.ToMesh("RadioSetParts"));
            return g.ToMesh("RangerStationRadioTransceiver");
        }

        public static Bounds RadioIndicatorExpected(float floor) =>
            new Bounds(new Vector3(-43.4f, floor + 1f, -81.14f), new Vector3(.034f, .034f, .034f));

        public static Bounds RadioIndicatorClearance(float floor) =>
            new Bounds(new Vector3(-43.4f, floor + 1f, -81.14f), new Vector3(.048f, .048f, .048f));

        public static Mesh RadioIndicator(float floor)
        {
            var p = new PropMesh();
            var c = new Vector3(-43.4f, floor + 1f, -81.14f);
            p.Ellipsoid(c + new Vector3(0f, 0f, .003f), new Vector3(.014f, .014f, .014f), 8, 14);
            p.Ring(c - new Vector3(0f, 0f, .003f), Vector3.forward, .013f, .003f, 14, 6);
            return p.ToMesh("RangerStationRadioIndicator");
        }

        // ---------------------------------------------------------------- 3. Ranger Station First-Aid Cabinet (CL_WhitePaint)

        public static Bounds FirstAidExpected(float floor)
        {
            float wz0 = CristalLakeLayout.RangerStation.minZ + .26f;
            return new Bounds(new Vector3(-38.2f, floor + 1.5f, wz0 + .1f), new Vector3(.51f, .56f, .19f));
        }

        public static Bounds FirstAidClearance(float floor)
        {
            float wz0 = CristalLakeLayout.RangerStation.minZ + .26f;
            return new Bounds(new Vector3(-38.2f, floor + 1.5f, wz0 + .1f), new Vector3(.54f, .59f, .22f));
        }

        public static Mesh FirstAidCabinet(float floor)
        {
            float wz0 = CristalLakeLayout.RangerStation.minZ + .26f;
            var aid = new Vector3(-38.2f, floor + 1.5f, wz0 + .1f);
            var g = new Geo(.6f);
            var p = new PropMesh();

            // Wall mounting flange, main cabinet box, and top/bottom rolled cornices.
            g.Bevel(aid + new Vector3(0f, 0f, -.080f), new Vector3(.51f, .56f, .020f), Quaternion.identity, .005f);
            g.Bevel(aid + new Vector3(0f, 0f, -.012f), new Vector3(.48f, .52f, .136f), Quaternion.identity, .014f);
            g.Bevel(aid + new Vector3(0f, .266f, -.004f), new Vector3(.505f, .022f, .165f), Quaternion.identity, .006f);
            g.Bevel(aid + new Vector3(0f, -.266f, -.004f), new Vector3(.505f, .022f, .165f), Quaternion.identity, .006f);

            // Recessed hinged door panel whose front face sits at aid.z + .090f (right behind the GlowRed cross at aid.z + .095f).
            g.Bevel(aid + new Vector3(0f, 0f, .072f), new Vector3(.44f, .48f, .036f), Quaternion.identity, .008f);
            // Molded perimeter frame around the door face leaving the central cross area smooth.
            foreach (int sy in new[] { -1, 1 })
                g.Bevel(aid + new Vector3(0f, sy * .215f, .088f), new Vector3(.41f, .024f, .008f), Quaternion.identity, .003f);
            foreach (int sx in new[] { -1, 1 })
                g.Bevel(aid + new Vector3(sx * .195f, 0f, .088f), new Vector3(.024f, .41f, .008f), Quaternion.identity, .003f);

            // Left barrel hinges and right pull latch handle.
            foreach (float hy in new[] { -.16f, .16f })
                p.Rod(aid + new Vector3(-.228f, hy - .025f, .078f), aid + new Vector3(-.228f, hy + .025f, .078f), .008f, .008f, 10);

            p.Tube(new[]
            {
                aid + new Vector3(.175f, -.045f, .086f),
                aid + new Vector3(.175f, -.045f, .102f),
                aid + new Vector3(.175f, .045f, .102f),
                aid + new Vector3(.175f, .045f, .086f),
            }, new[] { .0055f, .0055f, .0055f, .0055f }, 8, true);

            Append(g, p.ToMesh("FirstAidParts"));
            return g.ToMesh("RangerStationFirstAidCabinet");
        }

        // ---------------------------------------------------------------- 4. Fire Tower Lookout Chair & Shelf Radio

        public static Bounds FireTowerChairExpected()
        {
            var c = CristalLakeLayout.FireTower;
            float deck = CristalLakeLayout.TowerDeck;
            return new Bounds(new Vector3(c.x - 1.3f, deck + .45f, c.z + 1.3f), new Vector3(.47f, .07f, .47f));
        }

        public static Bounds FireTowerChairClearance()
        {
            var c = CristalLakeLayout.FireTower;
            float deck = CristalLakeLayout.TowerDeck;
            return new Bounds(new Vector3(c.x - 1.3f, deck + .48f, c.z + 1.3f), new Vector3(.66f, 1.02f, .66f));
        }

        public static Mesh FireTowerChair()
        {
            var c = CristalLakeLayout.FireTower;
            float deck = CristalLakeLayout.TowerDeck;
            var foot = new Vector3(c.x - 1.3f, deck, c.z + 1.3f);
            var r = Quaternion.Euler(0f, 135f, 0f);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);

            var g = new Geo(.8f);
            // Contoured seat frame and 4 seat planks at deck + .45f.
            g.Bevel(P(0f, .435f, 0f), new Vector3(.42f, .032f, .40f), r, .008f);
            for (int i = 0; i < 4; i++)
                g.Bevel(P(0f, .456f, -.15f + i * .10f), new Vector3(.44f, .022f, .092f), r, .006f);

            // Four sturdy legs down to deck + stretchers so the chair no longer floats in mid-air.
            foreach (int sx in new[] { -1, 1 })
            {
                foreach (int sz in new[] { -1, 1 })
                    g.Bevel(P(sx * .18f, .22f, sz * .17f), new Vector3(.040f, .44f, .040f), r, .008f);
                g.Bevel(P(sx * .18f, .14f, 0f), new Vector3(.028f, .032f, .34f), r, .005f);
                // Rear backrest stiles rising from seat to .92f.
                g.Bevel(P(sx * .185f, .69f, -.185f), new Vector3(.038f, .48f, .036f), r * Quaternion.Euler(-6f, 0f, 0f), .007f);
            }
            g.Bevel(P(0f, .16f, -.17f), new Vector3(.36f, .030f, .028f), r, .005f);
            g.Bevel(P(0f, .16f, .17f), new Vector3(.36f, .030f, .028f), r, .005f);

            // Three slatted backrest rails.
            foreach (float by in new[] { .60f, .73f, .86f })
                g.Bevel(P(0f, by, -.198f - (by - .60f) * .08f), new Vector3(.41f, .075f, .024f), r * Quaternion.Euler(-6f, 0f, 0f), .006f);

            return g.ToMesh("FireTowerLookoutChair");
        }

        public static Bounds FireTowerRadioExpected()
        {
            var c = CristalLakeLayout.FireTower;
            float deck = CristalLakeLayout.TowerDeck, dz1 = c.z + 2f;
            return new Bounds(new Vector3(c.x + .8f, deck + 1.1f, dz1 - .2f), new Vector3(.47f, .27f, .24f));
        }

        public static Bounds FireTowerRadioClearance()
        {
            var c = CristalLakeLayout.FireTower;
            float deck = CristalLakeLayout.TowerDeck, dz1 = c.z + 2f;
            return new Bounds(new Vector3(c.x + .8f, deck + 1.1f, dz1 - .2f), new Vector3(.50f, .30f, .28f));
        }

        public static Mesh FireTowerRadio()
        {
            var c = CristalLakeLayout.FireTower;
            float deck = CristalLakeLayout.TowerDeck, dz1 = c.z + 2f;
            var center = new Vector3(c.x + .8f, deck + 1.1f, dz1 - .2f);
            var g = new Geo(.6f);
            var p = new PropMesh();

            // Feet resting on the shelf at deck + .97f (center.y - .13f).
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                    g.Cylinder(center + new Vector3(sx * .18f, -.13f, sz * .08f), .016f, .012f, 8, true, true);

            // Transceiver housing facing -z (into the lookout cab, where the red LED sits at c.x + .7f, deck + 1.12f, dz1 - .315f).
            g.Bevel(center + new Vector3(0f, .002f, .005f), new Vector3(.44f, .235f, .205f), Quaternion.identity, .014f);
            float fz = -.102f;
            g.Bevel(center + new Vector3(0f, .108f, fz), new Vector3(.44f, .018f, .018f), Quaternion.identity, .004f);
            g.Bevel(center + new Vector3(0f, -.104f, fz), new Vector3(.44f, .018f, .018f), Quaternion.identity, .004f);

            // Speaker grille louvers on the right (+x) half of the -z front face.
            for (int i = 0; i < 6; i++)
                g.Bevel(center + new Vector3(.10f, -.065f + i * .026f, fz), new Vector3(.16f, .012f, .014f), Quaternion.identity, .002f);

            // Frequency window & tuning dial on the left (-x) half (framing the red LED at center + (-.10f, .02f, -.115f)).
            g.Bevel(center + new Vector3(-.08f, .055f, fz), new Vector3(.14f, .055f, .012f), Quaternion.identity, .003f);
            var dialRot = Quaternion.Euler(-90f, 0f, 0f);
            p.Lathe(center + new Vector3(-.05f, -.04f, fz), new[]
            {
                new Vector2(.032f, 0f),
                new Vector2(.032f, .010f),
                new Vector2(.025f, .022f),
                new Vector2(0f, .023f),
            }, 16, dialRot);
            foreach (float kx in new[] { -.13f, -.17f })
                p.Lathe(center + new Vector3(kx, -.045f, fz), new[]
                {
                    new Vector2(.014f, 0f),
                    new Vector2(.014f, .016f),
                    new Vector2(0f, .017f),
                }, 12, dialRot);

            Append(g, p.ToMesh("FireTowerRadioParts"));
            return g.ToMesh("FireTowerShelfRadio");
        }

        // ---------------------------------------------------------------- 5. Camp Generator Canopy (CL_GeneratorYellow)

        public static Bounds CampGeneratorExpected()
        {
            var c = CristalLakeLayout.GeneratorShed;
            return new Bounds(new Vector3(c.x - .3f, .75f, c.z), new Vector3(2.42f, 1.42f, 1.22f));
        }

        public static Bounds CampGeneratorClearance()
        {
            var c = CristalLakeLayout.GeneratorShed;
            return new Bounds(new Vector3(c.x - .3f, .75f, c.z), new Vector3(2.44f, 1.44f, 1.24f));
        }

        public static Mesh CampGeneratorCanopy()
        {
            var c = CristalLakeLayout.GeneratorShed;
            var center = new Vector3(c.x - .3f, .75f, c.z);
            var g = new Geo(1.2f);
            var p = new PropMesh();

            // Core acoustic enclosure body (recessed slightly so doors, corner posts, and roof cap stand proud inside the 2.4 x 1.4 x 1.2 footprint).
            g.Bevel(center, new Vector3(2.34f, 1.34f, 1.14f), Quaternion.identity, .035f);

            // Heavy formed sheet-metal roof cap (top at y = 1.45f so fuel tank, exhaust stack, and fuel cap sit flush).
            g.Bevel(center + new Vector3(0f, .645f, 0f), new Vector3(2.40f, .11f, 1.20f), Quaternion.identity, .022f);
            // Lower chassis sill above the black skid base (y = 0.05..0.18f).
            g.Bevel(center + new Vector3(0f, -.625f, 0f), new Vector3(2.39f, .15f, 1.19f), Quaternion.identity, .020f);

            // Four corner structural posts and two intermediate vertical mullions per side.
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                    g.Bevel(center + new Vector3(sx * 1.14f, 0f, sz * .54f), new Vector3(.11f, 1.32f, .11f), Quaternion.identity, .018f);

            foreach (float mx in new[] { -.42f, .42f })
            {
                g.Bevel(center + new Vector3(mx, 0f, -.55f), new Vector3(.065f, 1.22f, .08f), Quaternion.identity, .012f);
                // On the +z north side, keep the middle band (y = 0.40..1.05, z = c.z + .60) flush for the DANGER HIGH VOLTAGE sign & black trim bars.
                g.Bevel(center + new Vector3(mx, -.44f, .55f), new Vector3(.065f, .34f, .08f), Quaternion.identity, .010f);
                g.Bevel(center + new Vector3(mx, .48f, .55f), new Vector3(.065f, .26f, .08f), Quaternion.identity, .010f);
            }

            // North (+z) face: central sign panel flush at z = c.z + .60f, plus 3 recessed service panels and lower intake louvers.
            g.Bevel(center + new Vector3(0f, -.02f, .565f), new Vector3(2.26f, .64f, .065f), Quaternion.identity, .012f);
            foreach (float bx in new[] { -.78f, 0f, .78f })
            {
                // South (-z) side: 3 full-height hinged access doors with louver vents and T-latches.
                g.Bevel(center + new Vector3(bx, .02f, -.565f), new Vector3(.64f, 1.06f, .065f), Quaternion.identity, .014f);
                for (int l = 0; l < 5; l++)
                {
                    float ly = .18f + l * .065f;
                    g.Bevel(center + new Vector3(bx, ly, -.592f), new Vector3(.46f, .026f, .020f), Quaternion.Euler(-18f, 0f, 0f), .004f);
                }
                // T-handle latch on each south door.
                g.Bevel(center + new Vector3(bx + .22f, -.04f, -.594f), new Vector3(.045f, .075f, .016f), Quaternion.identity, .004f);
                p.Rod(center + new Vector3(bx + .19f, -.04f, -.60f), center + new Vector3(bx + .25f, -.04f, -.60f), .006f, .006f, 8);

                // North (+z) lower louver vents below the black trim bar (y < 0.38f).
                for (int l = 0; l < 3; l++)
                {
                    float ly = -.50f + l * .055f;
                    g.Bevel(center + new Vector3(bx, ly, .592f), new Vector3(.46f, .024f, .018f), Quaternion.Euler(18f, 0f, 0f), .004f);
                }
            }

            // West (-x) radiator cowling bezel framing the black grille slats at x = c.x - 1.515f.
            foreach (int sz in new[] { -1, 1 })
                g.Bevel(center + new Vector3(-1.165f, 0f, sz * .53f), new Vector3(.065f, 1.18f, .12f), Quaternion.identity, .012f);
            g.Bevel(center + new Vector3(-1.165f, .48f, 0f), new Vector3(.065f, .22f, 1.12f), Quaternion.identity, .012f);
            g.Bevel(center + new Vector3(-1.165f, -.50f, 0f), new Vector3(.065f, .22f, 1.12f), Quaternion.identity, .012f);

            // East (+x) control-panel bay surround framing the black control box at (c.x + .92f, .95f, c.z).
            foreach (int sz in new[] { -1, 1 })
                g.Bevel(center + new Vector3(1.165f, .02f, sz * .48f), new Vector3(.065f, 1.18f, .20f), Quaternion.identity, .012f);
            g.Bevel(center + new Vector3(1.165f, -.36f, 0f), new Vector3(.065f, .44f, .86f), Quaternion.identity, .014f);

            Append(g, p.ToMesh("GeneratorCanopyParts"));
            return g.ToMesh("CampGeneratorCanopy");
        }

        // ---------------------------------------------------------------- 6. VIP Clearing Hanging White Fur Coat (CL_WhiteFur)

        public static Bounds VipFurCoatExpected(Vector3 coatTree) =>
            new Bounds(coatTree + new Vector3(-.95f, 1.6f, -.45f), new Vector3(1.15f, 1.55f, .55f));

        public static Bounds VipFurCoatClearance(Vector3 coatTree) =>
            new Bounds(coatTree + new Vector3(-.95f, 1.62f, -.45f), new Vector3(1.18f, 1.58f, .58f));

        public static Mesh VipHangingFurCoat(Vector3 coatTree)
        {
            var g = new Geo(.7f);
            var p = new PropMesh();
            var center = coatTree + new Vector3(-.95f, 1.6f, -.45f);
            var rot = Quaternion.Euler(0f, 22f, 0f);
            Vector3 P(float x, float y, float z) => center + rot * new Vector3(x, y, z);

            // Thick rolled shawl fur collar draped over the pine branch at center.y + .66f (coatTree.y + 2.26f).
            p.Tube(new[]
            {
                P(-.16f, .46f, .06f),
                P(-.20f, .60f, .02f),
                P(-.11f, .69f, -.01f),
                P(0f, .71f, -.02f),
                P(.11f, .69f, -.01f),
                P(.20f, .60f, .02f),
                P(.16f, .46f, .06f),
            }, new[] { .068f, .082f, .092f, .095f, .092f, .082f, .068f }, 14, true);

            // Lofted vertically pleated plush fur body hanging from the shoulders (+0.60) down to the flared hem (-0.68).
            const int rowsCount = 11, colsCount = 24;
            var rows = new List<Vector3[]>(rowsCount);
            for (int r = 0; r < rowsCount; r++)
            {
                float v = r / (float)(rowsCount - 1); // 0 = top shoulder yoke, 1 = bottom fur hem
                float y = Mathf.Lerp(.60f, -.68f, v);
                // Natural coat silhouette: rounded shoulders, slightly narrower waist, flared A-line skirt hem.
                float halfW = v < .22f
                    ? Mathf.Lerp(.20f, .34f, Mathf.Sin(v / .22f * Mathf.PI * .5f))
                    : Mathf.Lerp(.34f, .42f, (v - .22f) / .78f) - .04f * Mathf.Sin((v - .22f) / .78f * Mathf.PI);
                float halfD = Mathf.Lerp(.11f, .18f, v) + .025f * Mathf.Sin(v * Mathf.PI);
                float pleatAmp = Mathf.Lerp(.006f, .028f, v);

                var row = new Vector3[colsCount + 1];
                for (int col = 0; col <= colsCount; col++)
                {
                    float u = col / (float)colsCount;
                    float ang = u * Mathf.PI * 2f;
                    float pleat = pleatAmp * Mathf.Sin(ang * 7f + v * 1.2f) + .008f * Mathf.Cos(ang * 11f);
                    // Front lapel overlap ridge along +z (ang near PI/2).
                    float lapel = Mathf.Exp(-Mathf.Pow(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, 90f) / 22f, 2f)) * .022f;
                    float rx = (halfW + pleat) * Mathf.Cos(ang);
                    float rz = (halfD + pleat * .8f + lapel) * Mathf.Sin(ang);
                    row[col] = P(rx, y, rz);
                }
                rows.Add(row);
            }
            g.Loft(rows, P(0f, 0f, 0f));

            // Top shoulder cap & bottom plush hem roll closing the lofted coat shell.
            p.Ellipsoid(P(0f, .57f, 0f), new Vector3(.26f, .09f, .12f), 8, 16, rot);
            p.Ellipsoid(P(0f, -.64f, 0f), new Vector3(.39f, .06f, .16f), 8, 16, rot);

            // Left and right draped fur sleeves with rounded shoulder caps and flared cuffs.
            foreach (int sx in new[] { -1, 1 })
            {
                p.Ellipsoid(P(sx * .25f, .47f, .005f), new Vector3(.105f, .105f, .098f), 8, 12, rot);
                p.Tube(new[]
                {
                    P(sx * .18f, .52f, 0f),
                    P(sx * .29f, .44f, .01f),
                    P(sx * .36f, .28f, .02f),
                    P(sx * .41f, .04f, .03f),
                    P(sx * .43f, -.22f, .02f),
                }, new[] { .068f, .092f, .088f, .084f, .096f }, 12, true);

                // Plush rolled sleeve cuff.
                p.Ring(P(sx * .43f, -.22f, .02f), rot * new Vector3(sx * .08f, -1f, 0f).normalized, .078f, .028f, 14, 8);
            }

            Append(g, p.ToMesh("VipFurCoatParts"));
            return g.ToMesh("VipHangingWhiteFurCoat");
        }
    }
}
#endif
