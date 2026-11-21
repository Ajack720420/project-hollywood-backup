#if UNITY_EDITOR
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;
using UnityEngine.Rendering;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.Editor.HangoutWorld
{
    // Four Corners (plan 4.1): a paved square with a roundabout island in the middle (a stone monument, lamps, and the
    // signpost to the four maps), parking bays, benches and planters round its edge; and inside the Loop behind the avenues:
    // a pocket park (north-east), a parking lot with a painted skid pad (south-east), a pine grove (south-west) and a palm
    // court with a fountain (north-west).
    public static partial class HangoutWorldBuilder
    {
        static void Hub()
        {
            var set = new GeoSet(4f);
            float h = W.SquareHalf;
            // The square's paving, level with the avenues, and its collider (named so hangout cars find it paved).
            set[paving].Quad(new Vector3(-h, 0f, -h), new Vector3(-h, 0f, h), new Vector3(h, 0f, h), new Vector3(h, 0f, -h), Vector3.up);
            Box(hubRoot, "Square paving concrete", new Vector3(0f, -.25f, 0f), new Vector3(h * 2f, .5f, h * 2f));
            // The roundabout island: a bevelled kerb ring, lawn, classical stepped stone plinth with bronze plaques & capped obelisk, four lamps.
            float r = W.IslandRadius;
            set[kerb].Lathe(Vector3.zero, new[] { new Vector2(r, 0f), new Vector2(r, .18f), new Vector2(r - .42f, .18f) }, 40, false, false);
            set[lawn].Disc(new Vector3(0f, .17f, 0f), r - .4f, 40, Vector3.up);
            // Stepped granite pedestal with cornice lips & recessed bronze inscription plaques on all 4 faces.
            set[stone].Box(new Vector3(0f, .44f, 0f), new Vector3(5.3f, .58f, 5.3f));
            set[darkStone].Box(new Vector3(0f, .76f, 0f), new Vector3(5.45f, .10f, 5.45f));
            set[stone].Box(new Vector3(0f, 1.08f, 0f), new Vector3(4.1f, .56f, 4.1f));
            set[darkStone].Box(new Vector3(0f, 1.39f, 0f), new Vector3(4.28f, .10f, 4.28f));
            set[stone].Box(new Vector3(0f, 2.26f, 0f), new Vector3(2.48f, 1.66f, 2.48f));
            set[darkStone].Box(new Vector3(0f, 3.14f, 0f), new Vector3(2.74f, .18f, 2.74f));
            set[stone].Box(new Vector3(0f, 3.30f, 0f), new Vector3(2.26f, .16f, 2.26f));
            foreach (float ang in new[] { 0f, 90f, 180f, 270f })
            {
                var d = Quaternion.Euler(0f, ang, 0f) * Vector3.forward;
                set[darkStone].Box(d * 1.26f + Vector3.up * 2.26f, new Vector3(1.52f, 1.08f, .08f), ang);
                set[bronze].Box(d * 1.30f + Vector3.up * 2.26f, new Vector3(1.30f, .86f, .05f), ang);
            }
            set[stone].Lathe(new Vector3(0f, 3.38f, 0f), new[] { new Vector2(.95f, 0f), new Vector2(.56f, 10.65f) }, 4, false, false, false, 45f);
            set[bronze].Lathe(new Vector3(0f, 14.03f, 0f), new[] { new Vector2(.58f, 0f), new Vector2(0f, 1.25f) }, 4, false, false, false, 45f);
            var islandShape = new Geo(1f); islandShape.Cylinder(new Vector3(0f, -.3f, 0f), r, .48f, 24, true, false);
            MeshCollider(hubRoot, "Roundabout island concrete", Queue(islandShape.ToMesh("island collision"), "Hub", "Island_collision"));
            Box(hubRoot, "Monument", new Vector3(0f, 7f, 0f), new Vector3(5.2f, 14f, 5.2f));
            foreach (var corner in new[] { new Vector3(3.4f, 0f, 3.4f), new Vector3(-3.4f, 0f, 3.4f), new Vector3(3.4f, 0f, -3.4f), new Vector3(-3.4f, 0f, -3.4f) })
                Lamp(lampsRoot, corner + Vector3.up * .18f, YawOf(-corner), true, 5.5f);
            // Painted parking bays at the kerb (the cars' spawn bays) and slatted park benches with moulded stone planters along the square's edges.
            foreach (var (at, yaw) in W.SquareBays)
            {
                var f = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward; var rr = new Vector3(f.z, 0f, -f.x);
                foreach (int k in new[] { -1, 1 }) set[lineWhite].Box(at + rr * k * 1.4f + Vector3.up * .02f, new Vector3(.12f, .02f, 5.2f), yaw);
            }
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                    for (int k = 0; k < 2; k++)
                    {
                        var c = new Vector3(sx * (h - 3f), 0f, sz * (16f + k * 9f));
                        ParkBench(set, c, sx > 0 ? 270f : 90f);
                        var planter = new Vector3(sz * (16f + k * 9f), 0f, sx * (h - 3f));
                        StonePlanter(set, planter);
                    }
            // Lamps round the square.
            for (int k = 0; k < 8; k++)
            {
                float a = k * 45f + 22.5f;
                var p = Quaternion.Euler(0f, a, 0f) * Vector3.forward * (h * 1.25f);
                p.x = Mathf.Clamp(p.x, -h + 1.2f, h - 1.2f); p.z = Mathf.Clamp(p.z, -h + 1.2f, h - 1.2f);
                Lamp(lampsRoot, p, YawOf(-p), true, 7f);
            }
            Emit(set, hubRoot, "Four Corners square", "Hub");
            Signpost();
            FlushLamps("Hub");
        }

        // The signpost on the island: fluted cast-iron post with mounting collars, ball-and-spire finial, and framed chevron fingerpost blades.
        static void Signpost()
        {
            var set = new GeoSet(1f);
            var foot = new Vector3(6.2f, .18f, 6.2f);
            set[iron].Lathe(foot, new[]
            {
                new Vector2(.26f, 0f), new Vector2(.26f, .24f), new Vector2(.20f, .34f), new Vector2(.18f, .95f),
                new Vector2(.13f, 1.12f), new Vector2(.105f, 5.15f), new Vector2(.14f, 5.24f), new Vector2(.14f, 5.32f),
                new Vector2(.09f, 5.38f)
            }, 10, false, false);
            set[bronze].Lathe(foot + Vector3.up * 5.36f, new[]
            {
                new Vector2(.10f, 0f), new Vector2(.18f, .12f), new Vector2(.16f, .24f), new Vector2(.08f, .36f),
                new Vector2(.04f, .62f), new Vector2(0f, .72f)
            }, 10);
            for (int i = 0; i < W.Roads.Length; i++)
            {
                var road = W.Roads[i];
                float yaw = road.startHeading;
                var dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                var side = new Vector3(dir.z, 0f, -dir.x);
                float armY = 4.65f - i * .58f;
                var c = foot + Vector3.up * armY + dir * 1.18f;
                // Decorative mounting collar ring around the post + steel frame + solid 3D machined chevron pointer blade.
                set[iron].Cylinder(foot + Vector3.up * (armY - .24f), .155f, .48f, 10, true, true);
                set[steel].Box(c, new Vector3(.10f, .47f, 2.04f), yaw);
                set[signGreen].Box(c, new Vector3(.116f, .40f, 1.96f), yaw);
                // Solid 3D triangular prism chevron tip (front/back faces + upper/lower bevelled edges, zero seams).
                var tipBase = c + dir * .98f;
                var tipPoint = c + dir * 1.32f;
                float hw = .058f, hh = .20f;
                var fTL = tipBase + side * hw + Vector3.up * hh; var fBL = tipBase + side * hw - Vector3.up * hh; var fTip = tipPoint + side * hw;
                var bTL = tipBase - side * hw + Vector3.up * hh; var bBL = tipBase - side * hw - Vector3.up * hh; var bTip = tipPoint - side * hw;
                set[signPaint].Tri(fBL, fTL, fTip, side);
                set[signPaint].Tri(bBL, bTip, bTL, -side);
                set[signPaint].Quad(fTL, bTL, bTip, fTip, (dir * .35f + Vector3.up).normalized);
                set[signPaint].Quad(bBL, fBL, fTip, bTip, (dir * .35f - Vector3.up).normalized);
                string text = $"{road.destinationLabel}  {road.RouteLength / 1000f:0.0} KM";
                SignText(signsRoot, text, c + side * .068f, yaw - 90f, .024f, Color.white);
                SignText(signsRoot, text, c - side * .068f, yaw + 90f, .024f, Color.white);
            }
            Emit(set, hubRoot, "Signpost", "Hub");
            Box(hubRoot, "Signpost", foot + Vector3.up * 2.6f, new Vector3(.3f, 5.2f, .3f));
        }

        // Slatted timber & cast-iron park bench (angled backrest, seat slats, twin leg frames & armrests).
        static void ParkBench(GeoSet set, Vector3 c, float yaw)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            var f = q * Vector3.forward; var r = new Vector3(f.z, 0f, -f.x);
            // Seat slats & angled backrest slats.
            foreach (float sz in new[] { -.16f, 0f, .16f })
                set[timber].Box(c + f * sz + Vector3.up * .46f, new Vector3(2.05f, .055f, .12f), yaw);
            foreach (float by in new[] { .68f, .84f, 1.00f })
                set[timber].Box(c - f * (.24f + (by - .68f) * .22f) + Vector3.up * by, new Vector3(2.05f, .11f, .05f), Quaternion.Euler(-12f, yaw, 0f), true, true);
            // Twin cast-iron leg frames, backrest uprights, and curved armrests.
            foreach (float lx in new[] { -.84f, .84f })
            {
                var leg = c + r * lx;
                set[iron].Box(leg + f * .18f + Vector3.up * .23f, new Vector3(.07f, .46f, .07f), yaw);
                set[iron].Box(leg - f * .18f + Vector3.up * .23f, new Vector3(.07f, .46f, .07f), yaw);
                set[iron].Box(leg + Vector3.up * .43f, new Vector3(.07f, .06f, .48f), yaw);
                set[iron].Box(leg - f * .26f + Vector3.up * .74f, new Vector3(.06f, .62f, .06f), Quaternion.Euler(-12f, yaw, 0f), true, true);
                set[iron].Box(leg + Vector3.up * .64f, new Vector3(.07f, .05f, .48f), yaw);
                set[iron].Box(leg + f * .18f + Vector3.up * .54f, new Vector3(.06f, .20f, .06f), yaw);
            }
        }

        // Moulded stone street planter with plinth, recessed panel body, overhanging coping lip, and multi-lobe trimmed topiary.
        static void StonePlanter(GeoSet set, Vector3 p)
        {
            set[darkStone].Box(p + Vector3.up * .09f, new Vector3(1.74f, .18f, 1.74f));
            set[concrete].Box(p + Vector3.up * .42f, new Vector3(1.52f, .52f, 1.52f));
            set[darkStone].Box(p + Vector3.up * .72f, new Vector3(1.78f, .12f, 1.78f));
            set[hedge].Blob(p + Vector3.up * 1.12f, new Vector3(.68f, .52f, .68f), 3, 6);
            set[hedge].Blob(p + new Vector3(.26f, 1.02f, .22f), new Vector3(.42f, .36f, .42f), 3, 5);
            set[hedge].Blob(p + new Vector3(-.24f, 1.04f, -.20f), new Vector3(.44f, .38f, .44f), 3, 5);
        }

        // Inside the Loop, behind the avenues' houses: the park, the lot with its skid pad, the grove and the palm court.
        static void HubFeatures()
        {
            var set = new GeoSet(4f);
            float MaxGround(Vector3 c, float hx, float hz)
            {
                float m = 0f;
                for (float x = -hx; x <= hx + .01f; x += 6f)
                    for (float z = -hz; z <= hz + .01f; z += 6f)
                        m = Mathf.Max(m, W.GroundHeight(c.x + x, c.z + z));
                return m;
            }
            // North-east: a pocket park. Lawn, a gravel path ring with stone edging, a fountain, oaks and benches.
            var park = new Vector3(95f, 0f, 95f);
            float parkY = MaxGround(park, 34f, 34f) + .08f;
            set[lawn].Disc(park + Vector3.up * parkY, 34f, 36, Vector3.up);
            set[gravel].Annulus(park + Vector3.up * (parkY + .03f), 17f, 20f, 36);
            set[kerb].Lathe(park + Vector3.up * (parkY - .04f), new[] { new Vector2(20.18f, 0f), new Vector2(20.18f, .10f), new Vector2(19.95f, .10f) }, 36, false, false);
            Fountain(set, park + Vector3.up * parkY);
            for (int k = 0; k < 14; k++)
            {
                float a = k * (360f / 14f) + 9f;
                var at = park + Quaternion.Euler(0f, a, 0f) * Vector3.forward * (25f + (k % 3) * 3f);
                Tree(k % 2 == 0 ? TreeKind.Oak1 : TreeKind.Maple, at + Vector3.up * (parkY - .12f), a, (k % 5) / 5f);
            }
            for (int k = 0; k < 6; k++)
            {
                float a = k * 60f;
                var c = park + Quaternion.Euler(0f, a, 0f) * Vector3.forward * 21.5f;
                ParkBench(set, c + Vector3.up * parkY, a + 180f);
            }
            keepClear.Add((park, 36f));

            // South-east: a parking lot with a painted skid pad for doughnuts (sits cleanly above terrain with kerbs so lines never z-fight).
            var lot = new Vector3(120f, 0f, -95f);
            float lotY = MaxGround(lot, 45f, 28f) + .10f;
            set[roadPatch].Quad(lot + new Vector3(-45f, lotY, -28f), lot + new Vector3(-45f, lotY, 28f), lot + new Vector3(45f, lotY, 28f), lot + new Vector3(45f, lotY, -28f), Vector3.up);
            set[kerb].Box(lot + new Vector3(0f, lotY - .24f, -28.15f), new Vector3(90.6f, .60f, .3f));
            set[kerb].Box(lot + new Vector3(0f, lotY - .24f, 28.15f), new Vector3(90.6f, .60f, .3f));
            set[kerb].Box(lot + new Vector3(-45.15f, lotY - .24f, 0f), new Vector3(.3f, .60f, 56.6f));
            set[kerb].Box(lot + new Vector3(45.15f, lotY - .24f, 0f), new Vector3(.3f, .60f, 56.6f));
            Box(hubRoot, "Skid pad asphalt", lot + new Vector3(0f, lotY - .25f, 0f), new Vector3(90f, .5f, 56f));
            set[lineWhite].Annulus(lot + new Vector3(10f, lotY + .04f, 0f), 13.4f, 14.05f, 56);
            set[lineWhite].Annulus(lot + new Vector3(10f, lotY + .04f, 0f), 4.65f, 5.2f, 36);
            for (int k = 0; k < 10; k++) set[lineWhite].Box(lot + new Vector3(-40f + k * 3f, lotY + .02f, -22f), new Vector3(.12f, .02f, 5f));
            for (int k = 0; k < 4; k++) Lamp(lampsRoot, lot + new Vector3(-42f + k * 28f, lotY, 26f), 180f, k % 2 == 0, 8f, glowSodium);
            keepClear.Add((lot, 55f));

            // South-west: a pine grove, close-planted.
            var grove = new Vector3(-110f, 0f, -95f);
            for (int k = 0; k < 70; k++)
            {
                var at = grove + new Vector3((W.Hash01(k, 1, 51) - .5f) * 80f, 0f, (W.Hash01(k, 2, 51) - .5f) * 60f);
                at.y = W.GroundHeight(at.x, at.z) - .15f;
                Tree(W.Hash01(k, 3, 51) < .5f ? TreeKind.Fir1 : TreeKind.Fir2, at, W.Hash01(k, 4, 51) * 360f, W.Hash01(k, 5, 51));
            }
            keepClear.Add((grove, 48f));

            // North-west: a palm court, paved with stepped stone kerb border (sits cleanly above terrain so grass never pokes through).
            var court = new Vector3(-110f, 0f, 95f);
            float courtY = MaxGround(court, 24f, 24f) + .12f;
            set[paving].Quad(court + new Vector3(-24f, courtY, -24f), court + new Vector3(-24f, courtY, 24f), court + new Vector3(24f, courtY, 24f), court + new Vector3(24f, courtY, -24f), Vector3.up);
            set[kerb].Box(court + new Vector3(0f, courtY - .26f, -24.18f), new Vector3(48.7f, .65f, .36f));
            set[kerb].Box(court + new Vector3(0f, courtY - .26f, 24.18f), new Vector3(48.7f, .65f, .36f));
            set[kerb].Box(court + new Vector3(-24.18f, courtY - .26f, 0f), new Vector3(.36f, .65f, 48.7f));
            set[kerb].Box(court + new Vector3(24.18f, courtY - .26f, 0f), new Vector3(.36f, .65f, 48.7f));
            Fountain(set, court + Vector3.up * courtY);
            for (int k = 0; k < 16; k++)
            {
                float t = k / 16f * 4f; int edge = (int)t; float u = t - edge;
                var at = court + (edge == 0 ? new Vector3(-21f + u * 42f, courtY - .10f, 21f) : edge == 1 ? new Vector3(21f, courtY - .10f, 21f - u * 42f) : edge == 2 ? new Vector3(21f - u * 42f, courtY - .10f, -21f) : new Vector3(-21f, courtY - .10f, -21f + u * 42f));
                Tree(k % 2 == 0 ? TreeKind.Palm2 : TreeKind.Palm1, at, k * 37f, (k % 4) / 4f);
            }
            for (int k = 0; k < 4; k++) Lamp(lampsRoot, court + Vector3.up * courtY + Quaternion.Euler(0f, k * 90f + 45f, 0f) * Vector3.forward * 14f, k * 90f + 225f, true, 5f);
            keepClear.Add((court, 30f));
            Emit(set, hubRoot, "Inside the Loop", "Hub");
            FlushLamps("HubFeatures");
        }

        // Double-tier classical stone courtyard fountain with stepped granite coping, upper water bowl, bronze finial & soft basin accents.
        static void Fountain(GeoSet set, Vector3 c)
        {
            set[darkStone].Lathe(c, new[] { new Vector2(5.45f, 0f), new Vector2(5.45f, .18f), new Vector2(5.25f, .18f) }, 32, false, false);
            set[stone].Lathe(c, new[] { new Vector2(5.25f, .16f), new Vector2(5.25f, .68f), new Vector2(4.78f, .68f), new Vector2(4.78f, .20f) }, 32, false, false);
            set[darkStone].Lathe(c + Vector3.up * .68f, new[] { new Vector2(5.38f, 0f), new Vector2(5.38f, .11f), new Vector2(4.72f, .11f), new Vector2(4.72f, 0f) }, 32, false, false);
            set[water].Disc(c + Vector3.up * .56f, 4.78f, 32, Vector3.up);
            // Lower sculpted pedestal & wide cascading middle bowl.
            set[stone].Lathe(c + Vector3.up * .20f, new[]
            {
                new Vector2(1.05f, 0f), new Vector2(.72f, .35f), new Vector2(.48f, 1.35f),
                new Vector2(1.95f, 1.72f), new Vector2(2.08f, 2.02f), new Vector2(1.86f, 2.02f), new Vector2(1.70f, 1.84f)
            }, 24, false, false);
            set[water].Disc(c + Vector3.up * 2.14f, 1.88f, 24, Vector3.up);
            // Upper finial basin + bronze spout peak.
            set[stone].Lathe(c + Vector3.up * 2.02f, new[]
            {
                new Vector2(.38f, 0f), new Vector2(.28f, .88f), new Vector2(.95f, 1.08f),
                new Vector2(1.02f, 1.26f), new Vector2(.84f, 1.26f), new Vector2(.20f, 1.14f)
            }, 20, false, false);
            set[bronze].Lathe(c + Vector3.up * 3.16f, new[] { new Vector2(.22f, 0f), new Vector2(.14f, .35f), new Vector2(.24f, .52f), new Vector2(0f, .86f) }, 16);
            // Subtle warm emissive underwater basin accents + shimmering center spout ring (zero extra real lights).
            set[glowSignSoft].Annulus(c + Vector3.up * .46f, .90f, 1.18f, 16);
            for (int k = 0; k < 4; k++)
            {
                var p = c + Quaternion.Euler(0f, k * 90f + 45f, 0f) * Vector3.forward * 2.4f;
                set[iron].Box(p + Vector3.up * .40f, new Vector3(.32f, .12f, .32f), k * 90f + 45f);
                set[glowWarm].Box(p + Vector3.up * .48f, new Vector3(.22f, .06f, .22f), k * 90f + 45f);
            }
            Box(hubRoot, "Fountain", c + Vector3.up * .5f, new Vector3(10.6f, 1f, 10.6f));
        }
    }
}
#endif
