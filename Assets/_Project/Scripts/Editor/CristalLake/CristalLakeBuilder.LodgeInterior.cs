#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;
using Box = System.ValueTuple<UnityEngine.Vector3, UnityEngine.Vector3, UnityEngine.Quaternion>;

namespace ProjectHollywood.Editor.CristalLake
{
    // The lodge's rooms dressed past the basics: the great room's grand piano, back bar and stools, floor lamps, mantel and
    // antler rack, the wagon-wheel antler chandelier; the control room's producer chair, mic, synth and LED strips; the label
    // office's bookcase, armchair and banker's lamp, framed contracts and cash on the safe. Everything keeps clear of the doors,
    // the hall opening, the control room's power case spot and the office's deal table (the match sets it at -10.5, 81.5).
    public static partial class CristalLakeBuilder
    {
        static void LodgeInterior(GeoSet set, List<Box> boxes, Transform house)
        {
            float floor = L.LodgeFloor, top = L.LodgeWallTop;
            float S(float y) => floor + y;
            var walnut = Mat("Walnut", new Color(.3f, .19f, .12f), .45f, 0f, Tex(WpTex + "WoodFloor054", "_Color"), null);

            // ---------------------------------------------------------------- the great room
            GrandPiano(set, boxes, new Vector3(4.6f, floor, 74.55f), 0f);
            AntlerChandelier(set, new Vector3(0f, top, 73f), top - .95f);

            // The back bar on the hall wall behind the counter: a smoked mirror, three lit shelves of bottles, a neon sign.
            float wallZ = L.LodgeHallZ - .075f;
            set[Mat("SmokedMirror", new Color(.16f, .15f, .14f), .97f, .9f)].Box(new Vector3(-4.5f, S(1.95f), wallZ - .01f), new Vector3(4.4f, 1.5f, .02f));
            var bottleMats = new[]
            {
                Mat("Bottles", new Color(.15f, .35f, .2f), .85f), Mat("BottleAmber", new Color(.45f, .2f, .05f), .9f),
                Mat("BottleClear", new Color(.7f, .72f, .7f), .95f, .2f), Mat("ChampagneGold", new Color(.85f, .7f, .35f), .8f, .6f),
            };
            for (int shelf = 0; shelf < 3; shelf++)
            {
                float y = S(1.3f + shelf * .45f);
                set[walnut].Box(new Vector3(-4.5f, y, wallZ - .12f), new Vector3(4.5f, .04f, .22f));
                set[glowWarm].Box(new Vector3(-4.5f, y - .03f, wallZ - .2f), new Vector3(4.3f, .012f, .012f));
                for (int k = 0; k < 13; k++)
                {
                    float x = -6.5f + k * .33f + ((k * 7 + shelf * 3) % 5) * .02f, h = .24f + ((k + shelf) % 3) * .05f;
                    var m = bottleMats[(k * 3 + shelf) % bottleMats.Length];
                    set[m].Cylinder(new Vector3(x, y + .02f, wallZ - .12f), .038f, h, 7);
                    set[m].Cylinder(new Vector3(x, y + .02f + h, wallZ - .12f), .014f, .08f, 5);
                }
            }
            SignText(house, "OPEN BAR", new Vector3(-4.5f, S(3.1f), wallZ - .03f), 180f, .07f, new Color(1f, .35f, .7f));
            set[blackPaint].Box(new Vector3(-4.5f, S(3.1f), wallZ - .005f), new Vector3(1.9f, .42f, .01f));
            // Four stools along the counter.
            var stoolLeather = Mat("StoolLeather", new Color(.12f, .06f, .04f), .5f);
            foreach (float x in new[] { -6f, -5f, -4f, -3f })
            {
                var f = new Vector3(x, floor, 76.5f);
                set[steel].Cylinder(f, .2f, .03f, 10);
                set[chrome()].Cylinder(f, .025f, .7f, 6);
                Tube(set[chrome()], f + new Vector3(-.15f, .3f, 0f), f + new Vector3(.15f, .3f, 0f), .012f, 4);
                Tube(set[chrome()], f + new Vector3(0f, .3f, -.15f), f + new Vector3(0f, .3f, .15f), .012f, 4);
                set[stoolLeather].Lathe(f + Vector3.up * .68f, new[] { new Vector2(.19f, 0f), new Vector2(.2f, .05f), new Vector2(.17f, .09f), new Vector2(0f, .1f) }, 12);
                boxes.Add((f + Vector3.up * .4f, new Vector3(.4f, .8f, .4f), Quaternion.identity));
            }
            // The mantel: a gold gramophone trophy, candles, a framed photo; an antler rack over the chimney breast.
            float mantelX = -6.93f + .86f, mantelY = S(1.42f);
            var trophy = new Vector3(mantelX, mantelY, 72.95f);
            set[gold].Lathe(trophy, new[] { new Vector2(.09f, 0f), new Vector2(.08f, .04f), new Vector2(.02f, .06f), new Vector2(.02f, .2f) }, 10);
            set[gold].Cylinder(trophy + Vector3.up * .2f, .06f, .04f, 10);
            var hornFrom = trophy + new Vector3(0f, .24f, 0f);
            HornOf(set[gold], hornFrom, hornFrom + new Vector3(.05f, .18f, -.16f), .015f, .11f);
            for (int k = 0; k < 3; k++)
            {
                var c = new Vector3(mantelX, mantelY, 71.3f + k * .14f);
                float h = .16f + k * .06f;
                set[cream].Cylinder(c, .03f, h, 8);
                set[lanternGlow].Box(c + Vector3.up * (h + .025f), new Vector3(.012f, .03f, .012f));
            }
            set[blackPaint].Box(new Vector3(mantelX + .02f, mantelY + .15f, 72.25f), new Vector3(.03f, .3f, .24f), Quaternion.Euler(0f, 0f, 10f));
            set[cream].Box(new Vector3(mantelX + .045f, mantelY + .15f, 72.25f), new Vector3(.005f, .24f, .18f), Quaternion.Euler(0f, 0f, 10f));
            AntlerRack(set, new Vector3(-6.93f + .82f, S(2.75f), 72.2f), Vector3.right);
            // Floor lamps at the sofa ends, wall sconces on the partitions.
            FloorLamp(set, boxes, new Vector3(-4.95f, floor, 70.05f));
            FloorLamp(set, boxes, new Vector3(2.75f, floor, 74.75f));
            PointLight(house, "Lodge floor lamp", new Vector3(-4.95f, S(1.45f), 70.05f), new Color(1f, .74f, .45f), .7f, 4f);
            PointLight(house, "Lodge piano lamp", new Vector3(2.75f, S(1.45f), 74.75f), new Color(1f, .74f, .45f), .7f, 4f);
            Sconce(set, new Vector3(6.93f - .07f, S(2.2f), 75.5f), Vector3.left);
            Sconce(set, new Vector3(-6.93f + .07f, S(2.2f), 76.6f), Vector3.right);
            // A white fur rug under the piano end, a champagne bucket and papers on the coffee table.
            set[Mat("WhiteFurRug", new Color(.85f, .84f, .8f), .1f)].Disc(new Vector3(2.4f, S(.014f), 73.4f), 1.15f, 20, Vector3.up);
            var coffee = new Vector3(-3.2f, S(.42f), 72.6f);
            set[chrome()].Lathe(coffee + new Vector3(.35f, 0f, 0f), new[] { new Vector2(.09f, 0f), new Vector2(.12f, .2f), new Vector2(.115f, .21f) }, 10, false);
            set[Mat("ChampagneGreen", new Color(.06f, .14f, .08f), .9f)].Cylinder(coffee + new Vector3(.35f, .02f, 0f), .04f, .34f, 6);
            set[Mat("ContractPaper", new Color(.92f, .9f, .84f), .2f)].Box(coffee + new Vector3(-.25f, .005f, .05f), new Vector3(.3f, .01f, .4f), Quaternion.Euler(0f, 12f, 0f));
            foreach (float x in new[] { -.05f, .1f }) set[Mat("CrystalFlute", new Color(.85f, .88f, .9f), .95f, .1f)].Lathe(coffee + new Vector3(x, 0f, -.18f), new[] { new Vector2(.03f, 0f), new Vector2(.005f, .01f), new Vector2(.005f, .09f), new Vector2(.025f, .12f), new Vector2(.028f, .22f) }, 8, false);

            // ---------------------------------------------------------------- the control room
            ProducerChair(set, boxes, new Vector3(-10.5f, floor, 75.7f), 0f);
            MicStand(set, boxes, new Vector3(-9f, floor, 72.4f), 200f);
            // A synth on an X stand along the west wall.
            var synth = new Vector3(-13.15f, floor, 75.6f);
            foreach (int s in new[] { -1, 1 })
            {
                Tube(set[blackPaint], synth + new Vector3(-.3f, 0f, s * .4f), synth + new Vector3(.3f, .78f, s * .4f), .02f, 5);
                Tube(set[blackPaint], synth + new Vector3(.3f, 0f, s * .4f), synth + new Vector3(-.3f, .78f, s * .4f), .02f, 5);
            }
            set[Mat("SynthGrey", new Color(.2f, .2f, .22f), .5f, .3f)].Bevel(synth + Vector3.up * .82f, new Vector3(.36f, .08f, 1.15f), Quaternion.identity, .02f);
            set[cream].Box(synth + new Vector3(.1f, .865f, 0f), new Vector3(.14f, .012f, 1.05f));
            for (int k = 0; k < 21; k++) if (k % 7 != 2 && k % 7 != 6) set[blackPaint].Box(synth + new Vector3(.065f, .875f, -.5f + k * .05f), new Vector3(.08f, .012f, .025f));
            for (int k = 0; k < 8; k++) set[glowScreen].Box(synth + new Vector3(-.09f, .87f, -.45f + k * .12f), new Vector3(.03f, .01f, .03f));
            boxes.Add((synth + Vector3.up * .45f, new Vector3(.7f, .9f, 1.2f), Quaternion.identity));
            // Blue LED strips round the ceiling (on the mains), an ON AIR light over the door, foam over the desk, a dark rug.
            var cr = (x0: -13.68f + .05f, x1: -7f - .1f, z0: 69.32f + .05f, z1: L.LodgeHallZ - .1f);
            float ledY = top - .06f;
            set[glowScreen].Box(new Vector3((cr.x0 + cr.x1) * .5f, ledY, cr.z0), new Vector3(cr.x1 - cr.x0, .025f, .025f));
            set[glowScreen].Box(new Vector3((cr.x0 + cr.x1) * .5f, ledY, cr.z1), new Vector3(cr.x1 - cr.x0, .025f, .025f));
            set[glowScreen].Box(new Vector3(cr.x0, ledY, (cr.z0 + cr.z1) * .5f), new Vector3(.025f, .025f, cr.z1 - cr.z0));
            set[glowScreen].Box(new Vector3(cr.x1, ledY, (cr.z0 + cr.z1) * .5f), new Vector3(.025f, .025f, cr.z1 - cr.z0));
            set[blackPaint].Box(new Vector3(-7.1f, S(2.55f), 74.62f), new Vector3(.05f, .2f, .5f));
            set[glowRed].Box(new Vector3(-7.13f, S(2.55f), 74.62f), new Vector3(.01f, .14f, .44f));
            SignText(house, "ON AIR", new Vector3(-7.14f, S(2.55f), 74.62f), 270f, .03f, new Color(1f, .9f, .85f));
            var foam = Mat("AcousticFoam", new Color(.08f, .08f, .09f), .05f);
            for (int i = 0; i < 6; i++) for (int j = 0; j < 2; j++)
                    set[foam].Bevel(new Vector3(-12.4f + i * .7f, S(2.1f + j * .7f), L.LodgeHallZ - .11f), new Vector3(.6f, .6f, .07f), Quaternion.identity, .03f);
            set[Mat("ShagRugGrey", new Color(.16f, .16f, .17f), .05f, 0f, Tex(WpTex + "Carpet001", "_Color"), null)].Quad(
                new Vector3(-12.2f, S(.012f), 72.8f), new Vector3(-8.6f, S(.012f), 72.8f), new Vector3(-8.6f, S(.012f), 76.2f), new Vector3(-12.2f, S(.012f), 76.2f), Vector3.up);

            // ---------------------------------------------------------------- the label office
            set[rugRed].Quad(new Vector3(-12.6f, S(.012f), 79.6f), new Vector3(-8.4f, S(.012f), 79.6f), new Vector3(-8.4f, S(.012f), 83.4f), new Vector3(-12.6f, S(.012f), 83.4f), Vector3.up);
            Bookcase(set, boxes, new Vector3(-6.6f, floor, 84.68f - .2f), walnut);
            // A leather wingback in the corner with a side table and a green banker's lamp.
            Wingback(set, boxes, new Vector3(-12.85f, floor, 79.05f), 45f);
            var side = new Vector3(-13.2f, floor, 80.2f);
            set[walnut].Cylinder(side, .03f, .55f, 6);
            set[walnut].Cylinder(side + Vector3.up * .55f, .26f, .04f, 12);
            set[brass].Cylinder(side + Vector3.up * .59f, .07f, .02f, 10);
            set[brass].Cylinder(side + Vector3.up * .6f, .012f, .3f, 5);
            set[Mat("BankerGreen", new Color(.05f, .3f, .14f), .9f, 0f, null, null, new Color(.05f, .35f, .12f))].Bevel(side + Vector3.up * .92f, new Vector3(.36f, .08f, .14f), Quaternion.Euler(0f, 30f, 0f), .03f);
            set[glowWarm].Box(side + Vector3.up * .87f, new Vector3(.28f, .02f, .08f), Quaternion.Euler(0f, 30f, 0f));
            boxes.Add((side + Vector3.up * .32f, new Vector3(.5f, .64f, .5f), Quaternion.identity));
            PointLight(house, "Lodge banker's lamp", side + Vector3.up * .8f, new Color(1f, .82f, .55f), .6f, 3.5f);
            // Framed contracts on the hall wall's office side.
            foreach (float x in new[] { -12.2f, -10.6f, -9f })
            {
                var c = new Vector3(x, S(1.85f), L.LodgeHallZ + .085f);
                set[gold].Box(c, new Vector3(.56f, .74f, .03f));
                set[Mat("ContractPaper", new Color(.92f, .9f, .84f), .2f)].Box(c + Vector3.forward * .017f, new Vector3(.46f, .64f, .004f));
                for (int k = 0; k < 7; k++) set[blackPaint].Box(c + Vector3.forward * .02f + Vector3.up * (.22f - k * .07f), new Vector3(k == 6 ? .2f : .36f, .012f, .002f));
            }
            // Cash on the safe, banded bricks of it, and a counting machine.
            var cash = Mat("CashBrick", new Color(.45f, .55f, .4f), .2f);
            var band = Mat("CashBand", new Color(.75f, .6f, .3f), .3f);
            float safeTop = S(1.1f);
            for (int k = 0; k < 6; k++)
            {
                var c = new Vector3(-13.55f + (k % 3) * .2f, safeTop + .035f + (k / 3) * .07f, 84.05f + (k % 2) * .05f);
                set[cash].Box(c, new Vector3(.16f, .065f, .07f), Quaternion.Euler(0f, (k * 13) % 20 - 10f, 0f));
                set[band].Box(c, new Vector3(.03f, .068f, .074f), Quaternion.Euler(0f, (k * 13) % 20 - 10f, 0f));
            }
            set[Mat("CounterGrey", new Color(.5f, .5f, .52f), .5f, .3f)].Bevel(new Vector3(-13.15f, safeTop + .09f, 84.35f), new Vector3(.28f, .18f, .26f), Quaternion.identity, .03f);
            set[glowScreen].Box(new Vector3(-13.15f, safeTop + .15f, 84.22f), new Vector3(.1f, .04f, .005f));
        }

        /// <summary>A flared horn (a gramophone's) from <paramref name="a"/> to <paramref name="b"/>: rings opening out along the run.</summary>
        static void HornOf(Geo g, Vector3 a, Vector3 b, float r0, float r1)
        {
            var axis = (b - a).normalized; var side = Vector3.Cross(axis, Vector3.up).normalized; if (side.sqrMagnitude < .1f) side = Vector3.right;
            var up = Vector3.Cross(side, axis);
            var rows = new List<Vector3[]>();
            for (int i = 0; i <= 6; i++)
            {
                float t = i / 6f, r = Mathf.Lerp(r0, r1, t * t);
                var c = Vector3.Lerp(a, b, t); var row = new Vector3[13];
                for (int k = 0; k <= 12; k++) { float ang = k / 12f * Mathf.PI * 2f; row[k] = c + (side * Mathf.Cos(ang) + up * Mathf.Sin(ang)) * r; }
                rows.Add(row);
            }
            g.Loft(rows, a - axis * .5f);
        }

        /// <summary>A black grand piano, the keyboard's front edge at <paramref name="foot"/>, the tail running along the yaw's forward:
        /// the curved case, the lid propped open on its stick, the keys, the music desk, three legs, the pedal lyre and a bench.</summary>
        static void GrandPiano(GeoSet set, List<Box> boxes, Vector3 foot, float yaw)
        {
            var r = Quaternion.Euler(0f, yaw, 0f); Vector3 right = r * Vector3.right, fwd = r * Vector3.forward;
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);
            var black = Mat("PianoBlack", new Color(.012f, .012f, .015f), .93f);
            // The case outline (bass side straight, the treble side curving in to the tail).
            var outline = new List<Vector2> { new Vector2(-.75f, 0f), new Vector2(.75f, 0f), new Vector2(.75f, .45f) };
            for (int i = 1; i <= 8; i++) { float t = i / 8f; outline.Add(new Vector2(Mathf.Lerp(.75f, -.1f, t) + Mathf.Sin(t * Mathf.PI) * -.05f, .45f + Mathf.Sin(t * Mathf.PI * .5f) * 1.5f)); }
            outline.Add(new Vector2(-.45f, 1.98f)); outline.Add(new Vector2(-.75f, 1.9f));
            set[black].Slab(P(0f, .62f, 0f), right, fwd, Vector3.up, .32f, outline);
            set[Mat("PianoGoldPlate", new Color(.7f, .55f, .3f), .7f, .8f)].Shape(P(0f, .946f, 0f), right, fwd, outline.ConvertAll(p => new Vector2(p.x * .92f, Mathf.Max(.12f, p.y * .95f))), Vector3.up);
            // The lid hinged along the bass side, propped about 30 degrees.
            var lidR = Quaternion.AngleAxis(30f, fwd);
            var lidRight = lidR * right; var lidUp = lidR * Vector3.up;
            var lidOutline = outline.ConvertAll(p => new Vector2(p.x + .75f, p.y));
            set[black].Slab(P(-.75f, .96f, 0f), lidRight, fwd, lidUp, .025f, lidOutline);
            Tube(set[black], P(.55f, .95f, .95f), P(-.75f, .96f, .95f) + lidRight * 1.3f, .012f, 4);
            // Keys: the key bed, the whites, the blacks in twos and threes, the cheeks, the music desk.
            set[black].Box(P(0f, .7f, -.14f), new Vector3(1.5f, .16f, .3f), r);
            set[Mat("Ivory", new Color(.92f, .9f, .84f), .6f)].Box(P(0f, .79f, -.17f), new Vector3(1.32f, .025f, .15f), r);
            for (int k = 0; k < 36; k++)
            {
                int n = k % 7; if (n == 2 || n == 6) continue;
                set[black].Box(P(-.65f + k * (1.3f / 36f) + .018f, .81f, -.13f), new Vector3(.013f, .02f, .09f), r);
            }
            foreach (int s in new[] { -1, 1 }) set[black].Box(P(s * .7f, .82f, -.14f), new Vector3(.08f, .08f, .3f), r);
            set[black].Box(P(0f, 1.02f, .06f), new Vector3(.8f, .2f, .02f), r * Quaternion.Euler(-12f, 0f, 0f));
            // Legs, the lyre and its pedals.
            foreach (var (x, z) in new[] { (-.65f, .2f), (.65f, .2f), (-.6f, 1.75f) })
            {
                set[black].Cylinder(P(x, 0f, z), .055f, .62f, 8);
                set[brass].Cylinder(P(x, 0f, z), .06f, .05f, 8);
            }
            set[black].Box(P(0f, .32f, .12f), new Vector3(.3f, .6f, .05f), r);
            for (int k = -1; k <= 1; k++) set[brass].Box(P(k * .07f, .06f, .02f), new Vector3(.035f, .02f, .12f), r);
            boxes.Add((P(0f, .5f, .95f), new Vector3(1.55f, 1f, 2.05f), r));
            // The bench.
            set[black].Bevel(P(0f, .5f, -.7f), new Vector3(.85f, .07f, .36f), r, .02f);
            set[Mat("BenchLeather", new Color(.04f, .04f, .045f), .55f)].Bevel(P(0f, .56f, -.7f), new Vector3(.8f, .06f, .32f), r, .025f);
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) set[black].Box(P(sx * .37f, .23f, -.7f + sz * .14f), new Vector3(.04f, .46f, .04f), r);
            boxes.Add((P(0f, .3f, -.7f), new Vector3(.85f, .6f, .38f), r));
        }

        /// <summary>A wagon-wheel chandelier: an iron ring on three chains, candle bulbs round it, antlers curling up off the ring.</summary>
        static void AntlerChandelier(GeoSet set, Vector3 ceiling, float ringY)
        {
            var antler = Mat("Antler", new Color(.75f, .7f, .6f), .3f);
            var c = new Vector3(ceiling.x, ringY, ceiling.z); const float R = .85f; const int n = 20;
            for (int i = 0; i < n; i++)
            {
                float a0 = i / (float)n * Mathf.PI * 2f, a1 = (i + 1f) / n * Mathf.PI * 2f;
                Tube(set[iron], c + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * R, c + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * R, .025f, 5, false);
            }
            for (int i = 0; i < 3; i++)
            {
                float a = (i / 3f + .08f) * Mathf.PI * 2f;
                Tube(set[iron], c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * R, new Vector3(ceiling.x, ceiling.y - .05f, ceiling.z), .008f, 3, false);
            }
            set[iron].Cylinder(new Vector3(ceiling.x, ceiling.y - .08f, ceiling.z), .1f, .08f, 8);
            for (int i = 0; i < 8; i++)
            {
                float a = i / 8f * Mathf.PI * 2f; var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); var o = Vector3.Cross(Vector3.up, d);
                var cup = c + d * R;
                set[brass].Cylinder(cup, .045f, .05f, 8);
                set[cream].Cylinder(cup + Vector3.up * .05f, .022f, .12f, 6);
                set[glowWarm].Box(cup + Vector3.up * .2f, new Vector3(.035f, .06f, .035f));
                // An antler: a beam curling in and up from between two cups, three tines off it.
                float b = a + Mathf.PI / 8f; var db = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b)); var ob = Vector3.Cross(Vector3.up, db);
                var p0 = c + db * R; var p1 = p0 + db * .12f + Vector3.up * .22f; var p2 = p1 - db * .14f + Vector3.up * .2f + ob * .05f; var p3 = p2 - db * .2f + Vector3.up * .08f;
                Tube(set[antler], p0, p1, .03f, 5); Tube(set[antler], p1, p2, .025f, 5); Tube(set[antler], p2, p3, .018f, 5);
                Tube(set[antler], p1, p1 + db * .14f + Vector3.up * .1f, .014f, 4); Tube(set[antler], p2, p2 + db * .1f + Vector3.up * .12f + ob * .04f, .012f, 4);
            }
        }

        /// <summary>A rack of antlers on a wall plaque (centre on the wall face, facing <paramref name="outward"/>).</summary>
        static void AntlerRack(GeoSet set, Vector3 centre, Vector3 outward)
        {
            var antler = Mat("Antler", new Color(.75f, .7f, .6f), .3f);
            var side = Vector3.Cross(Vector3.up, outward).normalized;
            set[Mat("Walnut", new Color(.3f, .19f, .12f), .45f, 0f, Tex(WpTex + "WoodFloor054", "_Color"), null)].Bevel(centre + outward * .03f, new Vector3(.38f, .5f, .06f), Quaternion.LookRotation(outward), .02f);
            set[antler].Blob(centre + outward * .1f, new Vector3(.12f, .1f, .12f), 3, 8);
            foreach (int s in new[] { -1, 1 })
            {
                var p0 = centre + outward * .12f + side * (s * .08f) + Vector3.up * .05f;
                var p1 = p0 + side * (s * .3f) + Vector3.up * .15f + outward * .1f;
                var p2 = p1 + side * (s * .25f) + Vector3.up * .3f;
                var p3 = p2 + side * (s * .05f) + Vector3.up * .25f - outward * .05f;
                Tube(set[antler], p0, p1, .035f, 5); Tube(set[antler], p1, p2, .028f, 5); Tube(set[antler], p2, p3, .02f, 5);
                Tube(set[antler], p1, p1 + Vector3.up * .22f + outward * .06f, .016f, 4);
                Tube(set[antler], Vector3.Lerp(p1, p2, .6f), Vector3.Lerp(p1, p2, .6f) + Vector3.up * .2f - side * (s * .05f) + outward * .04f, .014f, 4);
                Tube(set[antler], p2, p2 + side * (s * .14f) + Vector3.up * .12f, .013f, 4);
            }
        }

        static void FloorLamp(GeoSet set, List<Box> boxes, Vector3 foot)
        {
            set[brass].Cylinder(foot, .17f, .03f, 12);
            set[brass].Cylinder(foot, .015f, 1.5f, 6);
            set[Mat("LampShade", new Color(.85f, .75f, .58f), .2f, 0f, null, null, new Color(.55f, .38f, .18f))]
                .Lathe(foot + Vector3.up * 1.3f, new[] { new Vector2(.24f, 0f), new Vector2(.16f, .3f) }, 14, false, false);
            set[glowWarm].Box(foot + Vector3.up * 1.42f, new Vector3(.06f, .08f, .06f));
            boxes.Add((foot + Vector3.up * .75f, new Vector3(.3f, 1.5f, .3f), Quaternion.identity));
        }

        static void Sconce(GeoSet set, Vector3 at, Vector3 outward)
        {
            var r = Quaternion.LookRotation(outward);
            set[iron].Box(at, new Vector3(.12f, .22f, .03f), r);
            Tube(set[iron], at + Vector3.down * .05f, at + outward * .16f + Vector3.down * .02f, .012f, 4);
            set[glowWarm].Box(at + outward * .17f + Vector3.up * .08f, new Vector3(.08f, .14f, .08f), r);
            set[iron].Box(at + outward * .17f + Vector3.up * .17f, new Vector3(.12f, .025f, .12f), r);
            set[iron].Box(at + outward * .17f - Vector3.up * .005f, new Vector3(.11f, .02f, .11f), r);
        }

        static void ProducerChair(GeoSet set, List<Box> boxes, Vector3 foot, float yaw)
        {
            var r = Quaternion.Euler(0f, yaw, 0f);
            var leatherBlack = Mat("ChairLeather", new Color(.03f, .03f, .035f), .55f);
            for (int i = 0; i < 5; i++)
            {
                var d = Quaternion.Euler(0f, yaw + i * 72f, 0f) * Vector3.forward;
                Tube(set[chrome()], foot + Vector3.up * .1f, foot + d * .32f + Vector3.up * .06f, .02f, 4);
                set[blackPaint].Cylinder(foot + d * .32f, .03f, .05f, 6);
            }
            set[chrome()].Cylinder(foot + Vector3.up * .1f, .03f, .35f, 6);
            set[leatherBlack].Bevel(foot + Vector3.up * .5f, new Vector3(.55f, .1f, .52f), r, .04f);
            set[leatherBlack].Bevel(foot + Vector3.up * .9f + r * Vector3.back * .26f, new Vector3(.5f, .7f, .08f), r * Quaternion.Euler(-8f, 0f, 0f), .04f);
            foreach (int s in new[] { -1, 1 }) set[blackPaint].Box(foot + Vector3.up * .68f + r * new Vector3(s * .27f, 0f, 0f), new Vector3(.05f, .04f, .36f), r);
            boxes.Add((foot + Vector3.up * .5f, new Vector3(.6f, 1f, .6f), r));
        }

        static void MicStand(GeoSet set, List<Box> boxes, Vector3 foot, float yaw)
        {
            var r = Quaternion.Euler(0f, yaw, 0f);
            for (int i = 0; i < 3; i++) Tube(set[blackPaint], foot + Vector3.up * .25f, foot + Quaternion.Euler(0f, yaw + i * 120f, 0f) * Vector3.forward * .3f, .012f, 4);
            set[blackPaint].Cylinder(foot + Vector3.up * .25f, .014f, 1.25f, 6);
            var head = foot + Vector3.up * 1.5f;
            var micAt = head + r * new Vector3(0f, .05f, .38f);
            Tube(set[blackPaint], head, micAt, .01f, 4);
            set[chrome()].Cylinder(micAt + Vector3.down * .09f, .03f, .14f, 8);
            set[Mat("MicGrille", new Color(.55f, .56f, .58f), .6f, .8f)].Blob(micAt + Vector3.up * .07f, new Vector3(.045f, .06f, .045f), 4, 10);
            // The pop filter on its gooseneck.
            var pop = micAt + r * new Vector3(0f, .07f, .14f);
            Tube(set[blackPaint], head + Vector3.down * .1f, pop + Vector3.down * .07f, .006f, 3);
            var ring = Quaternion.LookRotation(r * Vector3.forward);
            for (int k = 0; k < 12; k++)
            {
                float a0 = k / 12f * Mathf.PI * 2f, a1 = (k + 1) / 12f * Mathf.PI * 2f;
                Tube(set[blackPaint], pop + ring * new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f) * .075f, pop + ring * new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f) * .075f, .006f, 3, false);
            }
            set[Mat("PopMesh", new Color(.05f, .05f, .06f, .55f), .2f)].Disc(pop, .072f, 12, r * Vector3.forward);
            boxes.Add((foot + Vector3.up * .7f, new Vector3(.35f, 1.4f, .35f), Quaternion.identity));
        }

        /// <summary>A walnut bookcase against a wall (its back at <paramref name="back"/>'s z, facing south): five shelves of books.</summary>
        static void Bookcase(GeoSet set, List<Box> boxes, Vector3 back, Material wood)
        {
            const float w = 2.2f, h = 2.1f, d = .36f;
            var c = new Vector3(back.x, back.y, back.z);
            foreach (int s in new[] { -1, 1 }) set[wood].Box(c + new Vector3(s * (w * .5f - .02f), h * .5f, 0f), new Vector3(.04f, h, d));
            set[wood].Box(c + new Vector3(0f, h - .02f, 0f), new Vector3(w, .04f, d));
            set[wood].Box(c + new Vector3(0f, h * .5f, d * .5f - .01f), new Vector3(w, h, .02f));
            var books = new[]
            {
                Mat("BookRed", new Color(.35f, .06f, .05f), .3f), Mat("BookNavy", new Color(.06f, .08f, .2f), .3f),
                Mat("BookGreen", new Color(.08f, .2f, .1f), .3f), Mat("BookTan", new Color(.55f, .42f, .26f), .3f), Mat("BookBlack", new Color(.04f, .04f, .04f), .3f),
            };
            for (int shelf = 0; shelf < 5; shelf++)
            {
                float y = .06f + shelf * .41f;
                set[wood].Box(c + new Vector3(0f, y, 0f), new Vector3(w - .06f, .03f, d - .02f));
                float x = -w * .5f + .08f; int k = shelf * 5;
                while (x < w * .5f - .15f)
                {
                    float bw = .035f + (k * 7 % 5) * .008f, bh = .24f + (k * 11 % 6) * .018f;
                    if (k % 9 == 4) { x += .22f; k++; continue; }   // a gap, a book lying down in it now and then
                    float lean = (k % 13 == 0) ? 8f : 0f;
                    set[books[k % books.Length]].Box(c + new Vector3(x + bw * .5f, y + .015f + bh * .5f, -.02f), new Vector3(bw, bh, .22f), Quaternion.Euler(0f, 0f, lean));
                    if (k % 11 == 3) set[gold].Box(c + new Vector3(x + bw * .5f, y + .015f + bh * .7f, -.131f), new Vector3(bw * .8f, .02f, .002f));
                    x += bw + .004f; k++;
                }
            }
            boxes.Add((c + new Vector3(0f, h * .5f, 0f), new Vector3(w, h, d), Quaternion.identity));
        }

        static void Wingback(GeoSet set, List<Box> boxes, Vector3 foot, float yaw)
        {
            var r = Quaternion.Euler(0f, yaw, 0f);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);
            var hide = Mat("OxbloodLeather", new Color(.28f, .05f, .04f), .55f);
            set[hide].Bevel(P(0f, .32f, 0f), new Vector3(.8f, .3f, .75f), r, .05f);
            set[hide].Bevel(P(0f, .5f, .05f), new Vector3(.62f, .1f, .6f), r, .04f);
            set[hide].Bevel(P(0f, .82f, -.33f), new Vector3(.8f, .95f, .14f), r, .06f);
            foreach (int s in new[] { -1, 1 })
            {
                set[hide].Bevel(P(s * .36f, .62f, -.05f), new Vector3(.12f, .25f, .65f), r, .04f);
                set[hide].Bevel(P(s * .34f, 1.02f, -.22f), new Vector3(.1f, .5f, .3f), r * Quaternion.Euler(0f, s * -18f, 0f), .04f);
                foreach (int q in new[] { -1, 1 }) set[walnutOr()].Cylinder(P(s * .33f, 0f, q * .3f), .025f, .17f, 6);
            }
            boxes.Add((P(0f, .6f, 0f), new Vector3(.85f, 1.2f, .8f), r));
        }

        static Material walnutOr() => Mat("Walnut", new Color(.3f, .19f, .12f), .45f, 0f, Tex(WpTex + "WoodFloor054", "_Color"), null);
    }
}
#endif
