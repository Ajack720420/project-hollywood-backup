#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;

namespace ProjectHollywood.Editor.CristalLake
{
    /// <summary>
    /// Procedural AAA replacement shapes for Wave 2 Lodge Great Room, Kitchen, Bunk Room, and Ranger Station props:
    /// - Lodge Great Room: 52/36-key sculpted ivory grand piano keybed &amp; 4 swivel bar stools with circular footrests
    /// - Lodge Kitchen: commercial 4-burner pro range, cast-iron spider grates, stainless stockpot, drip coffee maker + glass carafe,
    ///   countertop microwave, and double-bowl stainless sink + high-arch gooseneck faucet
    /// - Lodge Bunk Room &amp; Ranger Station: open unibody writer's laptop, brass-bound camp footlocker, and mortise-and-tenon timber desk chairs
    /// </summary>
    internal static class LodgeKitchenAndRoomPropShapes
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

        // ========================================================================================================================
        // 1. LODGE GREAT ROOM GRAND PIANO IVORY KEYBED & 4 SWIVEL BAR STOOLS
        // ========================================================================================================================

        public static Bounds GrandPianoIvoryExpected(float floor) =>
            new Bounds(new Vector3(4.6f, floor + .79f, 74.38f), new Vector3(1.38f, .06f, .20f));

        public static Bounds GrandPianoIvoryClearance(float floor) =>
            new Bounds(new Vector3(4.6f, floor + .79f, 74.38f), new Vector3(1.42f, .09f, .24f));

        public static Mesh GrandPianoIvoryKeys(Vector3 foot, float yaw)
        {
            var g = new Geo(1.5f);
            var r = Quaternion.Euler(0f, yaw, 0f);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);

            // 36 Individually separated sculpted ivory grand piano keys aligned to the 36-step ebony key layout
            const int keys = 36;
            const float span = 1.30f;
            float step = span / keys;
            float kw = step - .003f;
            for (int k = 0; k < keys; k++)
            {
                float x = -.65f + (k + .5f) * step;
                // Main natural key body with waterfall front lip & chamfered top
                g.Bevel(P(x, .792f, -.17f), new Vector3(kw, .022f, .148f), r, .0025f);
                // Front key-front overhang lip
                g.RBox(P(x, .783f, -.241f), new Vector3(kw, .008f, .006f), r);
            }
            return g.ToMesh("Wave2Prop");
        }

        public static Bounds BarStoolsSteelExpected(float floor) =>
            new Bounds(new Vector3(-4.5f, floor + .018f, 76.5f), new Vector3(3.5f, .06f, .48f));

        public static Bounds BarStoolsSteelClearance(float floor) =>
            new Bounds(new Vector3(-4.5f, floor + .03f, 76.5f), new Vector3(3.6f, .10f, .54f));

        public static Bounds BarStoolsChromeExpected(float floor) =>
            new Bounds(new Vector3(-4.5f, floor + .35f, 76.5f), new Vector3(3.5f, .76f, .46f));

        public static Bounds BarStoolsChromeClearance(float floor) =>
            new Bounds(new Vector3(-4.5f, floor + .42f, 76.48f), new Vector3(3.6f, .88f, .56f));

        public static Bounds BarStoolsLeatherExpected(float floor) =>
            new Bounds(new Vector3(-4.5f, floor + .73f, 76.5f), new Vector3(3.5f, .16f, .48f));

        public static Bounds BarStoolsLeatherClearance(float floor) =>
            new Bounds(new Vector3(-4.5f, floor + .78f, 76.5f), new Vector3(3.6f, .34f, .54f));

        public static Mesh BarStoolsSteelBase(float floor)
        {
            var g = new Geo(1.5f);
            foreach (float x in new[] { -6f, -5f, -4f, -3f })
            {
                var f = new Vector3(x, floor, 76.5f);
                // Contoured weighted trumpet base with stepped rim & column collar
                g.RLathe(f, new[]
                {
                    new Vector2(.205f, 0f),
                    new Vector2(.205f, .012f),
                    new Vector2(.175f, .022f),
                    new Vector2(.065f, .042f),
                    new Vector2(.038f, .055f),
                    new Vector2(0f, .055f),
                }, 20);
            }
            return g.ToMesh("Wave2Prop");
        }

        public static Mesh BarStoolsChromeColumnAndFootrest(float floor)
        {
            var g = new Geo(1.5f);
            foreach (float x in new[] { -6f, -5f, -4f, -3f })
            {
                var f = new Vector3(x, floor, 76.5f);
                // Smooth 16-sided lower & upper telescoping column + central collar
                g.RCylinder(f + Vector3.up * .04f, .028f, .34f, 16);
                g.RCylinder(f + Vector3.up * .37f, .032f, .025f, 16);
                g.RCylinder(f + Vector3.up * .39f, .023f, .29f, 16);
                // Under-seat swivel mounting plate + gas-lift lever rod
                g.Bevel(f + Vector3.up * .665f, new Vector3(.14f, .022f, .14f), Quaternion.identity, .004f);
                SmoothTube(g, f + new Vector3(.02f, .64f, 0f), f + new Vector3(.15f, .62f, .04f), .005f, 8);
                // Twin curved chrome backrest brackets supporting the rear lumbar bolster
                foreach (float s in new[] { -1f, 1f })
                {
                    SmoothTube(g, f + new Vector3(s * .07f, .665f, -.05f), f + new Vector3(s * .07f, .675f, -.190f), .008f, 8);
                    SmoothTube(g, f + new Vector3(s * .07f, .675f, -.190f), f + new Vector3(s * .07f, .805f, -.175f), .008f, 8);
                }
                SmoothTube(g, f + new Vector3(-.07f, .80f, -.175f), f + new Vector3(.07f, .80f, -.175f), .007f, 8);

                // 360-degree circular tubular footrest ring at y = 0.28f + 4 radial spokes
                var ringC = f + Vector3.up * .28f;
                const int segs = 18;
                const float ringR = .155f;
                for (int k = 0; k < segs; k++)
                {
                    float a0 = k / (float)segs * Mathf.PI * 2f;
                    float a1 = (k + 1) / (float)segs * Mathf.PI * 2f;
                    SmoothTube(g,
                        ringC + new Vector3(Mathf.Cos(a0) * ringR, 0f, Mathf.Sin(a0) * ringR),
                        ringC + new Vector3(Mathf.Cos(a1) * ringR, 0f, Mathf.Sin(a1) * ringR),
                        .010f, 8, false);
                }
                for (int k = 0; k < 4; k++)
                {
                    float a = k * Mathf.PI * .5f;
                    var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    SmoothTube(g, ringC + Vector3.down * .01f, ringC + dir * ringR, .009f, 8);
                }
            }
            return g.ToMesh("Wave2Prop");
        }

        public static Mesh BarStoolsLeatherCushion(float floor)
        {
            var g = new Geo(1.5f);
            foreach (float x in new[] { -6f, -5f, -4f, -3f })
            {
                var f = new Vector3(x, floor, 76.5f);
                // Plush tufted swivel seat cushion with piped welt rim
                g.RLathe(f + Vector3.up * .675f, new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(.185f, 0f),
                    new Vector2(.202f, .015f),
                    new Vector2(.204f, .045f),
                    new Vector2(.208f, .052f), // Upper welt seam
                    new Vector2(.195f, .078f),
                    new Vector2(.140f, .092f),
                    new Vector2(0f, .096f),
                }, 22);
                // Low-profile curved bucket lumbar bolster on the south (-z) side of each stool
                g.Soft(f + new Vector3(0f, .785f, -.148f), new Vector3(.30f, .145f, .068f), Quaternion.Euler(10f, 0f, 0f), .024f, .008f);
            }
            return g.ToMesh("Wave2Prop");
        }

        // ========================================================================================================================
        // 2. LODGE KITCHEN PRO RANGE, CAST-IRON SPIDER GRATES & STAINLESS STOCKPOT (range = 10.6f, floor, 77.34f)
        // ========================================================================================================================

        public static Bounds KitchenRangeBlackExpected(float floor) =>
            new Bounds(new Vector3(10.6f, floor + .46f, 77.34f), new Vector3(.84f, .96f, .72f));

        public static Bounds KitchenRangeBlackClearance(float floor) =>
            new Bounds(new Vector3(10.6f, floor + .50f, 77.34f), new Vector3(.86f, 1.08f, .76f));

        public static Bounds KitchenRangeChromeExpected(float floor) =>
            new Bounds(new Vector3(10.6f, floor + .74f, 76.985f), new Vector3(.68f, .24f, .10f));

        public static Bounds KitchenRangeChromeClearance(float floor) =>
            new Bounds(new Vector3(10.6f, floor + .52f, 76.985f), new Vector3(.74f, .74f, .16f));

        public static Bounds KitchenRangeIronExpected(float floor) =>
            new Bounds(new Vector3(10.6f, floor + .938f, 77.34f), new Vector3(.72f, .06f, .62f));

        public static Bounds KitchenRangeIronClearance(float floor) =>
            new Bounds(new Vector3(10.6f, floor + .94f, 77.34f), new Vector3(.78f, .09f, .66f));

        public static Bounds KitchenStockpotExpected(float floor) =>
            new Bounds(new Vector3(10.4f, floor + 1.07f, 77.49f), new Vector3(.32f, .26f, .32f));

        public static Bounds KitchenStockpotClearance(float floor) =>
            new Bounds(new Vector3(10.4f, floor + 1.08f, 77.49f), new Vector3(.38f, .28f, .36f));

        public static Mesh KitchenRangeBodyBlack(float floor)
        {
            var g = new Geo(1.5f);
            var range = new Vector3(10.6f, floor, 77.34f);

            // Recessed toe-kick base & leveling feet
            g.Bevel(range + new Vector3(0f, .035f, .02f), new Vector3(.74f, .07f, .58f), Quaternion.identity, .008f);
            // Main range cabinet chassis
            g.Bevel(range + new Vector3(0f, .48f, .01f), new Vector3(.78f, .86f, .64f), Quaternion.identity, .015f);
            // Lower warming / broiler drawer front panel (y = 0.08..0.22f)
            g.Bevel(range + new Vector3(0f, .15f, -.322f), new Vector3(.74f, .125f, .025f), Quaternion.identity, .008f);
            // Oven door outer frame rails & stiles around the existing glass window at (0f, .42f, -.335f, size .50 x .26)
            g.Bevel(range + new Vector3(0f, .27f, -.324f), new Vector3(.74f, .085f, .028f), Quaternion.identity, .008f);
            g.Bevel(range + new Vector3(0f, .615f, -.324f), new Vector3(.74f, .125f, .028f), Quaternion.identity, .008f);
            foreach (int s in new[] { -1, 1 })
                g.Bevel(range + new Vector3(s * .305f, .435f, -.324f), new Vector3(.13f, .27f, .028f), Quaternion.identity, .008f);

            // Sloped upper gas control manifold fascia (y = 0.72..0.89f)
            g.Bevel(range + new Vector3(0f, .81f, -.322f), new Vector3(.76f, .14f, .032f), Quaternion.Euler(-8f, 0f, 0f), .008f);
            // Recessed cooktop drip pan surround & rear flue riser guard
            g.Bevel(range + new Vector3(0f, .912f, 0f), new Vector3(.78f, .024f, .66f), Quaternion.identity, .008f);
            g.Bevel(range + new Vector3(0f, .965f, .30f), new Vector3(.78f, .09f, .05f), Quaternion.identity, .008f);

            return g.ToMesh("Wave2Prop");
        }

        public static Mesh KitchenRangeHardwareChrome(float floor)
        {
            var g = new Geo(1.5f);
            var range = new Vector3(10.6f, floor, 77.34f);

            // Tubular oven door towel-bar handle + end standoffs at y = 0.65f
            SmoothTube(g, range + new Vector3(-.31f, .65f, -.372f), range + new Vector3(.31f, .65f, -.372f), .013f, 12);
            foreach (int s in new[] { -1, 1 })
                SmoothTube(g, range + new Vector3(s * .27f, .65f, -.335f), range + new Vector3(s * .27f, .65f, -.372f), .011f, 10);

            // Lower warming drawer bar handle + standoffs at y = 0.16f
            SmoothTube(g, range + new Vector3(-.22f, .16f, -.358f), range + new Vector3(.22f, .16f, -.358f), .010f, 10);
            foreach (int s in new[] { -1, 1 })
                SmoothTube(g, range + new Vector3(s * .18f, .16f, -.332f), range + new Vector3(s * .18f, .16f, -.358f), .008f, 8);

            // 5 Machined pro-range gas control knobs (4 burners + center oven thermostat) with bezels & pointer fins
            for (int k = 0; k < 5; k++)
            {
                float kx = -.28f + k * .14f;
                var kc = range + new Vector3(kx, .82f, -.338f);
                SmoothTube(g, kc, kc + Vector3.back * .010f, .024f, 14);
                SmoothTube(g, kc + Vector3.back * .010f, kc + Vector3.back * .026f, .019f, 14);
                g.RBox(kc + new Vector3(0f, .008f, -.020f), new Vector3(.005f, .022f, .016f));
            }

            return g.ToMesh("Wave2Prop");
        }

        public static Mesh KitchenRangeBurnersIron(float floor)
        {
            var g = new Geo(1.5f);
            var range = new Vector3(10.6f, floor, 77.34f);

            // Continuous peripheral cast-iron grate frame + 4 sealed burner crowns + 8-finger spider grates
            foreach (var (bx, bz) in new[] { (-.2f, -.15f), (.2f, -.15f), (-.2f, .15f), (.2f, .15f) })
            {
                var bc = range + new Vector3(bx, .922f, bz);
                // Stepped cast-iron burner head & flame spreader cap
                g.RCylinder(bc, .065f, .012f, 16);
                g.RCylinder(bc + Vector3.up * .012f, .052f, .008f, 16);
                // Perimeter square grate frame around each burner
                foreach (int s in new[] { -1, 1 })
                {
                    g.Bevel(bc + new Vector3(0f, .018f, s * .125f), new Vector3(.26f, .014f, .018f), Quaternion.identity, .003f);
                    g.Bevel(bc + new Vector3(s * .125f, .018f, 0f), new Vector3(.018f, .014f, .26f), Quaternion.identity, .003f);
                }
                // 8 Radial spider grate fingers reaching in toward the burner center
                for (int i = 0; i < 8; i++)
                {
                    var rot = Quaternion.Euler(0f, i * 45f, 0f);
                    g.Bevel(bc + rot * new Vector3(0f, .022f, .078f), new Vector3(.014f, .014f, .085f), rot, .002f);
                }
            }

            return g.ToMesh("Wave2Prop");
        }

        public static Mesh KitchenStockpotSteel(float floor)
        {
            var g = new Geo(1.5f);
            var pot = new Vector3(10.4f, floor + .95f, 77.49f);

            // Heavy-gauge stainless stockpot with encapsulated tri-ply base, brushed walls & flared rolled rim
            g.RLathe(pot, new[]
            {
                new Vector2(0f, 0f),
                new Vector2(.118f, 0f),
                new Vector2(.124f, .015f),
                new Vector2(.126f, .155f),
                new Vector2(.136f, .165f),
                new Vector2(.132f, .172f),
            }, 22);

            // Stepped domed stainless lid with steam-vent rim and arched loop top handle
            g.RLathe(pot + Vector3.up * .168f, new[]
            {
                new Vector2(.134f, 0f),
                new Vector2(.126f, .012f),
                new Vector2(.085f, .032f),
                new Vector2(.032f, .042f),
                new Vector2(0f, .044f),
            }, 22);
            // Riveted side loop handles on the stockpot body
            foreach (int s in new[] { -1, 1 })
            {
                var hBase = pot + new Vector3(s * .125f, .125f, 0f);
                SmoothTube(g, hBase + new Vector3(0f, 0f, -.035f), hBase + new Vector3(s * .032f, .012f, -.025f), .007f, 8);
                SmoothTube(g, hBase + new Vector3(s * .032f, .012f, -.025f), hBase + new Vector3(s * .032f, .012f, .025f), .007f, 8);
                SmoothTube(g, hBase + new Vector3(s * .032f, .012f, .025f), hBase + new Vector3(0f, 0f, .035f), .007f, 8);
            }
            // Top lid loop handle
            SmoothTube(g, pot + new Vector3(-.032f, .21f, 0f), pot + new Vector3(-.022f, .232f, 0f), .006f, 8);
            SmoothTube(g, pot + new Vector3(-.022f, .232f, 0f), pot + new Vector3(.022f, .232f, 0f), .006f, 8);
            SmoothTube(g, pot + new Vector3(.022f, .232f, 0f), pot + new Vector3(.032f, .21f, 0f), .006f, 8);

            return g.ToMesh("Wave2Prop");
        }

        // ========================================================================================================================
        // 3. LODGE KITCHEN DRIP COFFEE MAKER + GLASS CARAFE & COUNTERTOP MICROWAVE
        // ========================================================================================================================

        public static Bounds CoffeeMakerBlackExpected(float bench) =>
            new Bounds(new Vector3(8.55f, bench + .18f, 77.45f), new Vector3(.32f, .40f, .36f));

        public static Bounds CoffeeMakerBlackClearance(float bench) =>
            new Bounds(new Vector3(8.55f, bench + .18f, 77.43f), new Vector3(.36f, .42f, .42f));

        public static Bounds CoffeeCarafeGlassExpected(float bench) =>
            new Bounds(new Vector3(8.55f, bench + .07f, 77.36f), new Vector3(.20f, .18f, .20f));

        public static Bounds CoffeeCarafeGlassClearance(float bench) =>
            new Bounds(new Vector3(8.55f, bench + .08f, 77.36f), new Vector3(.22f, .20f, .22f));

        public static Mesh CoffeeMakerBlack(float bench)
        {
            var g = new Geo(1.5f);
            var c = new Vector3(8.55f, bench, 77.45f);

            // Base warming platform extending forward under the carafe at z = 77.36f
            g.Bevel(c + new Vector3(0f, .016f, -.03f), new Vector3(.24f, .032f, .28f), Quaternion.identity, .008f);
            g.RCylinder(new Vector3(8.55f, bench + .030f, 77.36f), .068f, .006f, 16);

            // Rear vertical water reservoir column (z = 77.46..77.58f)
            g.Bevel(c + new Vector3(0f, .18f, .055f), new Vector3(.24f, .34f, .13f), Quaternion.identity, .012f);
            // Overhanging top brew-head canopy & cylindrical filter basket over the carafe (z = 77.36f)
            g.Bevel(c + new Vector3(0f, .325f, -.025f), new Vector3(.24f, .065f, .28f), Quaternion.identity, .012f);
            g.RCylinder(new Vector3(8.55f, bench + .215f, 77.36f), .078f, .085f, 18);
            // Filter basket pull handle + carafe ergonomic loop handle & hinged pour lid
            g.Bevel(new Vector3(8.46f, bench + .255f, 77.31f), new Vector3(.022f, .022f, .065f), Quaternion.Euler(0f, -35f, 0f), .004f);
            g.RCylinder(new Vector3(8.55f, bench + .142f, 77.36f), .056f, .016f, 18);
            SmoothTube(g, new Vector3(8.605f, bench + .142f, 77.36f), new Vector3(8.645f, bench + .125f, 77.36f), .008f, 8);
            SmoothTube(g, new Vector3(8.645f, bench + .125f, 77.36f), new Vector3(8.642f, bench + .055f, 77.36f), .008f, 8);
            SmoothTube(g, new Vector3(8.642f, bench + .055f, 77.36f), new Vector3(8.610f, bench + .045f, 77.36f), .008f, 8);

            return g.ToMesh("Wave2Prop");
        }

        public static Mesh CoffeeCarafeGlass(float bench)
        {
            var g = new Geo(1.5f);
            var pot = new Vector3(8.55f, bench + .034f, 77.36f);
            // Smooth 20-sided glass coffee carafe with rounded belly & flared pour neck
            g.RLathe(pot, new[]
            {
                new Vector2(0f, 0f),
                new Vector2(.062f, 0f),
                new Vector2(.074f, .035f),
                new Vector2(.072f, .075f),
                new Vector2(.052f, .102f),
                new Vector2(.056f, .110f),
            }, 20, false);
            return g.ToMesh("Wave2Prop");
        }

        public static Bounds MicrowaveWhiteExpected(float bench) =>
            new Bounds(new Vector3(12.45f, bench + .15f, 77.42f), new Vector3(.54f, .31f, .40f));

        public static Bounds MicrowaveWhiteClearance(float bench) =>
            new Bounds(new Vector3(12.45f, bench + .155f, 77.41f), new Vector3(.56f, .34f, .44f));

        public static Mesh MicrowaveWhite(float bench)
        {
            var g = new Geo(1.5f);
            var mw = new Vector3(12.45f, bench, 77.42f);

            // Corner rubber feet
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                    g.RCylinder(mw + new Vector3(sx * .21f, 0f, sz * .14f), .018f, .012f, 8);

            // Main outer cabinet enclosure (rear & sides)
            g.Bevel(mw + new Vector3(0f, .155f, .02f), new Vector3(.50f, .29f, .32f), Quaternion.identity, .014f);

            // Left hinged door frame around the existing window glass at (12.39f, bench + .15f, 77.235f, size .30 x .20)
            var doorX = 12.39f;
            g.Bevel(new Vector3(doorX, bench + .035f, 77.248f), new Vector3(.37f, .05f, .028f), Quaternion.identity, .006f);
            g.Bevel(new Vector3(doorX, bench + .270f, 77.248f), new Vector3(.37f, .05f, .028f), Quaternion.identity, .006f);
            g.Bevel(new Vector3(doorX - .162f, bench + .152f, 77.248f), new Vector3(.046f, .24f, .028f), Quaternion.identity, .006f);
            g.Bevel(new Vector3(doorX + .162f, bench + .152f, 77.248f), new Vector3(.046f, .24f, .028f), Quaternion.identity, .006f);

            // Sculpted vertical pull handle on the right stile of the microwave door
            SmoothTube(g, new Vector3(doorX + .162f, bench + .07f, 77.216f), new Vector3(doorX + .162f, bench + .235f, 77.216f), .008f, 10);
            foreach (float hy in new[] { .085f, .22f })
                SmoothTube(g, new Vector3(doorX + .162f, bench + hy, 77.235f), new Vector3(doorX + .162f, bench + hy, 77.216f), .007f, 8);

            // Right-side digital control panel bezel framing the existing ScreenGlow readout at (12.63f, bench + .22f, 77.235f)
            g.Bevel(new Vector3(12.635f, bench + .152f, 77.250f), new Vector3(.11f, .28f, .024f), Quaternion.identity, .006f);
            // Tactile keypad button rows & rotary time/power dial below the screen
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 3; col++)
                    g.RBox(new Vector3(12.605f + col * .028f, bench + .13f - row * .022f, 77.236f), new Vector3(.020f, .012f, .006f));
            SmoothTube(g, new Vector3(12.635f, bench + .052f, 77.238f), new Vector3(12.635f, bench + .052f, 77.224f), .018f, 12);

            return g.ToMesh("Wave2Prop");
        }

        // ========================================================================================================================
        // 4. LODGE KITCHEN DOUBLE-BOWL SINK & HIGH-ARCH GOOSENECK FAUCET (sink = 13.37f, bench, 75.9f)
        // ========================================================================================================================

        public static Bounds KitchenSinkSteelExpected(float bench) =>
            new Bounds(new Vector3(13.37f, bench + .004f, 75.9f), new Vector3(.54f, .03f, .74f));

        public static Bounds KitchenSinkSteelClearance(float bench) =>
            new Bounds(new Vector3(13.37f, bench + .012f, 75.9f), new Vector3(.56f, .05f, .76f));

        public static Bounds KitchenSinkBasinExpected(float bench) =>
            new Bounds(new Vector3(13.37f, bench + .006f, 75.9f), new Vector3(.46f, .03f, .62f));

        public static Bounds KitchenSinkBasinClearance(float bench) =>
            new Bounds(new Vector3(13.37f, bench + .012f, 75.9f), new Vector3(.48f, .05f, .64f));

        public static Bounds KitchenSinkChromeExpected(float bench) =>
            new Bounds(new Vector3(13.46f, bench + .19f, 75.9f), new Vector3(.30f, .42f, .12f));

        public static Bounds KitchenSinkChromeClearance(float bench) =>
            new Bounds(new Vector3(13.46f, bench + .19f, 75.9f), new Vector3(.36f, .46f, .52f));

        public static Mesh KitchenSinkRimSteel(float bench)
        {
            var g = new Geo(1.5f);
            var sink = new Vector3(13.37f, bench, 75.9f);

            // Moulded drop-in stainless sink perimeter deck rim + center double-bowl divider bar
            foreach (int s in new[] { -1, 1 })
            {
                g.Bevel(sink + new Vector3(s * .225f, .009f, 0f), new Vector3(.055f, .016f, .70f), Quaternion.identity, .004f);
                g.Bevel(sink + new Vector3(0f, .009f, s * .32f), new Vector3(.50f, .016f, .065f), Quaternion.identity, .004f);
            }
            // Right faucet deck apron & center divider bridge between North & South bowls
            g.Bevel(sink + new Vector3(.195f, .011f, 0f), new Vector3(.07f, .018f, .60f), Quaternion.identity, .004f);
            g.Bevel(sink + new Vector3(-.02f, .008f, 0f), new Vector3(.38f, .014f, .042f), Quaternion.identity, .004f);

            return g.ToMesh("Wave2Prop");
        }

        public static Mesh KitchenSinkBasin(float bench)
        {
            var g = new Geo(1.5f);
            var sink = new Vector3(13.37f, bench, 75.9f);

            // Dual recessed dark metallic basins (North & South bowls) with inner bevel walls
            foreach (float bz in new[] { -.155f, .155f })
            {
                g.RBox(sink + new Vector3(-.02f, .006f, bz), new Vector3(.36f, .004f, .265f));
                foreach (int sx in new[] { -1, 1 })
                    g.Bevel(sink + new Vector3(-.02f + sx * .175f, .010f, bz), new Vector3(.018f, .012f, .265f), Quaternion.identity, .003f);
                foreach (int sz in new[] { -1, 1 })
                    g.Bevel(sink + new Vector3(-.02f, .010f, bz + sz * .128f), new Vector3(.36f, .012f, .018f), Quaternion.identity, .003f);
            }
            return g.ToMesh("Wave2Prop");
        }

        public static Mesh KitchenFaucetChrome(float bench)
        {
            var g = new Geo(1.5f);
            var sink = new Vector3(13.37f, bench, 75.9f);

            // Escutcheon deck plate on the right rim (x = sink.x + 0.20f)
            g.Bevel(sink + new Vector3(.20f, .022f, 0f), new Vector3(.048f, .014f, .26f), Quaternion.identity, .005f);
            // Hot & Cold wrist-blade lever valves at z = ±0.095f
            foreach (int s in new[] { -1, 1 })
            {
                var valve = sink + new Vector3(.20f, .028f, s * .095f);
                g.RCylinder(valve, .016f, .035f, 12);
                SmoothTube(g, valve + Vector3.up * .030f, valve + new Vector3(0f, .042f, s * .055f), .006f, 8);
            }

            // High-arch smooth gooseneck spout (riser column + 8-segment curved arch + pull-down sprayer head)
            var baseP = sink + new Vector3(.20f, .028f, 0f);
            g.RCylinder(baseP, .020f, .18f, 16);
            g.RCylinder(baseP + Vector3.up * .175f, .023f, .018f, 16);

            // Smooth 8-segment gooseneck arch from (0.20, 0.20) up to (0.09, 0.36) and down to (-0.02, 0.25)
            const int archSegs = 8;
            var archCenter = sink + new Vector3(.09f, .21f, 0f);
            for (int i = 0; i < archSegs; i++)
            {
                float a0 = i / (float)archSegs * Mathf.PI;
                float a1 = (i + 1) / (float)archSegs * Mathf.PI;
                Vector3 p0 = archCenter + new Vector3(Mathf.Cos(a0) * .11f, Mathf.Sin(a0) * .145f, 0f);
                Vector3 p1 = archCenter + new Vector3(Mathf.Cos(a1) * .11f, Mathf.Sin(a1) * .145f, 0f);
                SmoothTube(g, p0, p1, .013f, 12, false);
            }
            // Pull-down flared aerator sprayer nozzle at (-0.02f, 0.175f..0.215f)
            g.RLathe(sink + new Vector3(-.02f, .175f, 0f), new[]
            {
                new Vector2(0f, 0f),
                new Vector2(.018f, 0f),
                new Vector2(.021f, .012f),
                new Vector2(.014f, .038f),
                new Vector2(0f, .038f),
            }, 14);

            // Dual circular stainless drain strainers & center stoppers in the two sink bowls
            foreach (float bz in new[] { -.155f, .155f })
            {
                g.RCylinder(sink + new Vector3(-.02f, .007f, bz), .038f, .004f, 16);
                g.RCylinder(sink + new Vector3(-.02f, .011f, bz), .012f, .005f, 12);
            }

            return g.ToMesh("Wave2Prop");
        }

        // ========================================================================================================================
        // 5. BUNK ROOM WRITER'S LAPTOP, CAMP FOOTLOCKER & TIMBER DESK CHAIRS (WOODCHAIR)
        // ========================================================================================================================

        public static Bounds BunkRoomLaptopSteelExpected(float dy) =>
            new Bounds(new Vector3(9.7f, dy + .125f, 84.32f), new Vector3(.40f, .28f, .34f));

        public static Bounds BunkRoomLaptopSteelClearance(float dy) =>
            new Bounds(new Vector3(9.7f, dy + .13f, 84.32f), new Vector3(.42f, .30f, .36f));

        public static Mesh BunkRoomLaptopSteel(float dy)
        {
            var g = new Geo(1.5f);
            var baseC = new Vector3(9.7f, dy, 84.3f);

            // Tapered unibody aluminum laptop base deck with rubber feet
            g.Bevel(baseC + new Vector3(0f, .009f, 0f), new Vector3(.34f, .016f, .24f), Quaternion.identity, .004f);
            // Recessed dark-bordered keyboard well + 6 sculpted keycap rows + spacebar + trackpad
            for (int row = 0; row < 6; row++)
            {
                float rz = .065f - row * .020f;
                g.Bevel(baseC + new Vector3(0f, .0185f, rz), new Vector3(.295f, .004f, .015f), Quaternion.identity, .001f);
            }
            // Front glass trackpad border & thumb notch
            g.Bevel(baseC + new Vector3(0f, .0175f, -.078f), new Vector3(.105f, .002f, .062f), Quaternion.identity, .001f);
            // Cylindrical clutch hinge barrel at the rear edge (z = +0.115f)
            SmoothTube(g, baseC + new Vector3(-.12f, .018f, .115f), baseC + new Vector3(.12f, .018f, .115f), .007f, 10);

            // Thin chamfered aluminum display lid framing the existing ScreenGlow panel at (9.7f, dy + .13f, 84.422f, Euler(-12, 0, 0))
            var lidRot = Quaternion.Euler(-12f, 0f, 0f);
            var lidC = new Vector3(9.7f, dy + .13f, 84.43f);
            g.Bevel(lidC, new Vector3(.34f, .23f, .010f), lidRot, .0035f);
            // Perimeter screen bezel frame around the glowing display
            g.Bevel(lidC + lidRot * new Vector3(0f, .108f, -.006f), new Vector3(.34f, .014f, .004f), lidRot, .001f);
            g.Bevel(lidC + lidRot * new Vector3(0f, -.106f, -.006f), new Vector3(.34f, .018f, .004f), lidRot, .001f);
            foreach (int s in new[] { -1, 1 })
                g.Bevel(lidC + lidRot * new Vector3(s * .162f, 0f, -.006f), new Vector3(.016f, .23f, .004f), lidRot, .001f);

            return g.ToMesh("Wave2Prop");
        }

        public static Bounds BunkRoomFootlockerGreenExpected(float floor) =>
            new Bounds(new Vector3(13.2f, floor + .22f, 78.82f), new Vector3(.86f, .50f, .50f));

        public static Bounds BunkRoomFootlockerGreenClearance(float floor) =>
            new Bounds(new Vector3(13.2f, floor + .23f, 78.82f), new Vector3(.88f, .52f, .52f));

        public static Bounds BunkRoomFootlockerBrassExpected(float floor) =>
            new Bounds(new Vector3(13.2f, floor + .22f, 78.595f), new Vector3(.72f, .50f, .06f));

        public static Bounds BunkRoomFootlockerBrassClearance(float floor) =>
            new Bounds(new Vector3(13.2f, floor + .23f, 78.82f), new Vector3(.90f, .52f, .52f));

        public static Mesh BunkRoomFootlockerGreen(float floor)
        {
            var g = new Geo(1.5f);
            var locker = new Vector3(13.2f, floor, 78.82f);

            // Lower trunk chest box (y = 0..0.34f)
            g.Bevel(locker + new Vector3(0f, .17f, 0f), new Vector3(.78f, .34f, .42f), Quaternion.identity, .015f);
            // Hinged overhanging trunk lid (y = 0.34..0.44f) with perimeter lip
            g.Bevel(locker + new Vector3(0f, .392f, 0f), new Vector3(.80f, .105f, .44f), Quaternion.identity, .016f);
            // Raised perimeter wood/vulcanized-fibre binding slats across the lid & front
            foreach (float x in new[] { -.22f, .22f })
                g.Bevel(locker + new Vector3(x, .445f, 0f), new Vector3(.042f, .010f, .43f), Quaternion.identity, .003f);

            return g.ToMesh("Wave2Prop");
        }

        public static Mesh BunkRoomFootlockerBrass(float floor)
        {
            var g = new Geo(1.5f);
            var locker = new Vector3(13.2f, floor, 78.82f);

            // Left & right vertical brass binding straps on front (-z) face + top lid straps + draw-bolt latches
            foreach (float x in new[] { -.30f, .30f })
            {
                g.Bevel(locker + new Vector3(x, .22f, -.218f), new Vector3(.048f, .44f, .012f), Quaternion.identity, .003f);
                g.Bevel(locker + new Vector3(x, .445f, 0f), new Vector3(.048f, .010f, .44f), Quaternion.identity, .003f);
                // Toggle draw-bolt latch at lid seam (y = 0.33f)
                g.Bevel(locker + new Vector3(x, .335f, -.226f), new Vector3(.056f, .075f, .016f), Quaternion.identity, .004f);
            }

            // Center brass combination/padlock escutcheon plate & hinged hasp loop at y = 0.34f
            g.Bevel(locker + new Vector3(0f, .355f, -.222f), new Vector3(.085f, .095f, .014f), Quaternion.identity, .004f);
            SmoothTube(g, locker + new Vector3(0f, .335f, -.230f), locker + new Vector3(0f, .305f, -.230f), .010f, 8);

            // 4 Brass corner bumper caps on top lid corners + side bail carry handles
            foreach (int sx in new[] { -1, 1 })
            {
                foreach (int sz in new[] { -1, 1 })
                    g.Bevel(locker + new Vector3(sx * .385f, .42f, sz * .205f), new Vector3(.045f, .055f, .045f), Quaternion.identity, .006f);

                // Side bail handle plate & loop at x = ±0.40f
                var sideP = locker + new Vector3(sx * .395f, .24f, 0f);
                g.Bevel(sideP, new Vector3(.012f, .06f, .12f), Quaternion.identity, .003f);
                SmoothTube(g, sideP + new Vector3(sx * .014f, -.015f, -.045f), sideP + new Vector3(sx * .014f, -.015f, .045f), .007f, 8);
            }

            return g.ToMesh("Wave2Prop");
        }

        public static Bounds WoodChairPlanksExpected(Vector3 foot) =>
            new Bounds(foot + new Vector3(0f, .72f, 0f), new Vector3(.52f, .62f, .52f));

        public static Bounds WoodChairPlanksClearance(Vector3 foot) =>
            new Bounds(foot + new Vector3(0f, .68f, 0f), new Vector3(.56f, .76f, .56f));

        public static Bounds WoodChairLegsExpected(Vector3 foot) =>
            new Bounds(foot + new Vector3(0f, .225f, 0f), new Vector3(.48f, .48f, .48f));

        public static Bounds WoodChairLegsClearance(Vector3 foot) =>
            new Bounds(foot + new Vector3(0f, .24f, 0f), new Vector3(.54f, .52f, .54f));

        public static Mesh WoodChairPlanks(Vector3 foot, float yaw)
        {
            var g = new Geo(1.5f);
            var r = Quaternion.Euler(0f, yaw, 0f);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);

            // 4 Bevelled solid-plank seat boards with front waterfall nose & under-seat apron rails
            for (int k = 0; k < 4; k++)
            {
                float z = -.15f + k * .10f;
                g.Bevel(P(0f, .452f, z), new Vector3(.425f, .034f, .094f), r, .006f);
            }
            foreach (int s in new[] { -1, 1 })
            {
                g.Bevel(P(s * .175f, .418f, 0f), new Vector3(.026f, .045f, .35f), r, .004f);
                g.Bevel(P(0f, .418f, s * .165f), new Vector3(.36f, .045f, .026f), r, .004f);
            }

            // Rear vertical backrest stiles (tilted slightly back) + 3 curved ladder-back horizontal slats
            var backRot = r * Quaternion.Euler(-5f, 0f, 0f);
            Vector3 B(float x, float y, float z) => P(0f, .46f, -.185f) + backRot * new Vector3(x, y, z);
            foreach (int s in new[] { -1, 1 })
                g.Bevel(B(s * .185f, .24f, 0f), new Vector3(.038f, .49f, .036f), backRot, .006f);

            // 3 Contoured horizontal backrest rails (lower, middle, and wider top crest rail)
            g.Bevel(B(0f, .14f, .004f), new Vector3(.35f, .055f, .022f), backRot, .005f);
            g.Bevel(B(0f, .27f, .004f), new Vector3(.35f, .062f, .022f), backRot, .005f);
            g.Bevel(B(0f, .42f, .006f), new Vector3(.425f, .085f, .026f), backRot, .007f);

            return g.ToMesh("Wave2Prop");
        }

        public static Mesh WoodChairLegsAndStretchers(Vector3 foot, float yaw)
        {
            var g = new Geo(1.5f);
            var r = Quaternion.Euler(0f, yaw, 0f);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);

            // 4 Tapered chamfered timber legs
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                    g.Bevel(P(sx * .18f, .22f, sz * .17f), new Vector3(.038f, .44f, .038f), r, .006f);

            // Mortise-and-tenon H-stretcher rails & front kick rail for structural rigidity
            foreach (int sx in new[] { -1, 1 })
                g.Bevel(P(sx * .18f, .14f, 0f), new Vector3(.026f, .030f, .33f), r, .004f);
            g.Bevel(P(0f, .14f, 0f), new Vector3(.35f, .028f, .028f), r, .004f);
            g.Bevel(P(0f, .18f, .17f), new Vector3(.35f, .026f, .024f), r, .004f);

            return g.ToMesh("Wave2Prop");
        }
    }
}
#endif
