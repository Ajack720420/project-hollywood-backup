#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;
using Box = System.ValueTuple<UnityEngine.Vector3, UnityEngine.Vector3, UnityEngine.Quaternion>;

namespace ProjectHollywood.Editor.CristalLake
{
    // The cabin studios and the ranger station past their first pass. A cabin (x 82..91, z c-3.5..c+3.5, door on the west wall
    // at z c-.7..c+.7 swinging in) gets a rug, a coffee table with the night's mess, a producer chair at the desk, an acoustic
    // guitar on its stand, a synth on the east wall, a floor lamp. The ranger station (x -46..-36, z -82..-74) gets a wood stove
    // and coffee pot, a desk chair and logbook shelf, snowshoes, a mounted fish, a first-aid cabinet, a hanging lantern and a
    // poster. Doors, the deal table at (-40, -80), landmark spots, spawns and markers stay clear.
    public static partial class CristalLakeBuilder
    {
        static void CabinDressing(GeoSet set, List<Box> boxes, Transform house, string name, int index, float c)
        {
            float floor = L.CabinFloor; float S(float y) => floor + y;
            // A woven rug under the room, the coffee table in front of the sofa with the night's mess on it.
            set[Mat("CabinRug", new Color(.3f, .22f, .16f), .05f, 0f, Tex(WpTex + "Carpet001", "_Color"), null)].Quad(
                new Vector3(83.2f, S(.012f), c - 1.1f), new Vector3(88.6f, S(.012f), c - 1.1f), new Vector3(88.6f, S(.012f), c + 2.1f), new Vector3(83.2f, S(.012f), c + 2.1f), Vector3.up);
            var table = new Vector3(84.4f, floor, c + 1.55f);
            Table(set, boxes, table, new Vector2(.95f, .5f), .4f, planks, logEnd);
            float tt = S(.4f);
            set[blackPaint].Disc(new Vector3(84.15f, tt + .004f, c + 1.5f), .15f, 14, Vector3.up);
            set[Mat("RecordSleeve", new Color(.6f, .1f, .12f), .3f)].Box(new Vector3(84.25f, tt + .003f, c + 1.6f), new Vector3(.31f, .004f, .31f), Quaternion.Euler(0f, 18f, 0f));
            set[Mat("Bottles", new Color(.15f, .35f, .2f), .85f)].Cylinder(new Vector3(84.75f, tt, c + 1.45f), .035f, .28f, 6);
            set[Mat("BottleAmber", new Color(.45f, .2f, .05f), .9f)].Cylinder(new Vector3(84.62f, tt, c + 1.68f), .033f, .24f, 6);
            set[Mat("ContractPaper", new Color(.92f, .9f, .84f), .2f)].Box(new Vector3(84.0f, tt + .006f, c + 1.7f), new Vector3(.21f, .004f, .29f), Quaternion.Euler(0f, -24f, 0f));
            var paper = Mat("CrumpledPaper", new Color(.88f, .87f, .82f), .2f);
            foreach (var p in new[] { new Vector3(83.6f, S(.04f), c + .9f), new Vector3(85.2f, S(.04f), c + 1.1f), new Vector3(86.9f, S(.04f), c + 1.6f) })
                set[paper].Blob(p, new Vector3(.045f, .04f, .045f), 3, 6);
            // The producer's chair at the desk, an acoustic guitar on a stand by the sofa, a synth on the east wall, a floor lamp.
            ProducerChair(set, boxes, new Vector3(87.7f, floor, c + 1.7f), 0f);
            AcousticGuitar(set, boxes, new Vector3(82.85f, floor, c + 1.45f), 100f, index);
            SynthStand(set, boxes, new Vector3(90.25f, floor, c), Vector3.left);
            FloorLamp(set, boxes, new Vector3(85.95f, floor, c + 3f));
            PointLight(house, name + " floor lamp", new Vector3(85.95f, S(1.45f), c + 3f), new Color(1f, .74f, .45f), .55f, 3.5f);
        }

        /// <summary>An acoustic guitar on an A-frame stand (body facing <paramref name="yaw"/>).</summary>
        static void AcousticGuitar(GeoSet set, List<Box> boxes, Vector3 foot, float yaw, int seed)
        {
            var r = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(-12f, 0f, 0f);
            Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);
            var body = Mat(seed % 2 == 0 ? "GuitarSunburst" : "GuitarNatural", seed % 2 == 0 ? new Color(.45f, .18f, .06f) : new Color(.7f, .5f, .3f), .75f);
            var wood = Mat("GuitarNeck", new Color(.25f, .14f, .08f), .5f);
            set[body].Blob(P(0f, .36f, 0f), new Vector3(.2f, .2f, .055f), 3, 12);
            set[body].Blob(P(0f, .62f, 0f), new Vector3(.15f, .14f, .05f), 3, 12);
            set[blackPaint].Disc(P(0f, .56f, .052f), .045f, 12, r * Vector3.forward);
            set[wood].Box(P(0f, .98f, .02f), new Vector3(.05f, .62f, .025f), r);
            set[wood].Box(P(0f, 1.34f, .01f), new Vector3(.07f, .14f, .02f), r);
            set[wood].Box(P(0f, .29f, .05f), new Vector3(.09f, .02f, .01f), r);
            for (int k = 0; k < 6; k++) set[chrome()].Box(P(-.017f + k * .0068f, .82f, .036f), new Vector3(.0015f, 1.06f, .0015f), r);
            // The stand: two legs splayed back, a neck yoke.
            var s = Quaternion.Euler(0f, yaw, 0f);
            foreach (int sx in new[] { -1, 1 }) Tube(set[blackPaint], foot + s * new Vector3(sx * .18f, 0f, .02f), foot + s * new Vector3(sx * .05f, .9f, -.17f), .01f, 4, false);
            Tube(set[blackPaint], foot + s * new Vector3(0f, 0f, -.32f), foot + s * new Vector3(0f, .9f, -.17f), .01f, 4, false);
            boxes.Add((foot + Vector3.up * .55f, new Vector3(.4f, 1.1f, .4f), s));
        }

        /// <summary>A synth on an X stand against a wall, its keys facing <paramref name="toward"/>.</summary>
        static void SynthStand(GeoSet set, List<Box> boxes, Vector3 foot, Vector3 toward)
        {
            var r = Quaternion.LookRotation(toward); Vector3 P(float x, float y, float z) => foot + r * new Vector3(x, y, z);
            foreach (int s in new[] { -1, 1 })
            {
                Tube(set[blackPaint], P(s * .4f, 0f, -.3f), P(s * .4f, .78f, .3f), .02f, 5);
                Tube(set[blackPaint], P(s * .4f, 0f, .3f), P(s * .4f, .78f, -.3f), .02f, 5);
            }
            set[Mat("SynthGrey", new Color(.2f, .2f, .22f), .5f, .3f)].Bevel(P(0f, .82f, 0f), new Vector3(1.15f, .08f, .36f), r, .02f);
            set[cream].Box(P(0f, .865f, .1f), new Vector3(1.05f, .012f, .14f), r);
            for (int k = 0; k < 21; k++) if (k % 7 != 2 && k % 7 != 6) set[blackPaint].Box(P(-.5f + k * .05f, .875f, .065f), new Vector3(.025f, .012f, .08f), r);
            for (int k = 0; k < 8; k++) set[glowScreen].Box(P(-.45f + k * .12f, .87f, -.09f), new Vector3(.03f, .01f, .03f), r);
            boxes.Add((P(0f, .45f, 0f), new Vector3(1.2f, .9f, .7f), r));
        }

        static void WoodChair(GeoSet set, List<Box> boxes, Vector3 foot, float yaw)
        {
            var r = Quaternion.Euler(0f, yaw, 0f);
            set[planks].Box(foot + Vector3.up * .45f, new Vector3(.42f, .04f, .4f), r);
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) set[logEnd].Box(foot + r * new Vector3(sx * .18f, .22f, sz * .17f), new Vector3(.035f, .45f, .035f), r);
            set[planks].Box(foot + r * new Vector3(0f, .75f, -.19f), new Vector3(.42f, .5f, .03f), r);
            boxes.Add((foot + Vector3.up * .45f, new Vector3(.45f, .9f, .45f), r));
        }

        static void RangerDressing(GeoSet set, List<Box> boxes, Transform house)
        {
            var b = L.RangerStation; float floor = L.RangerFloor, top = L.RangerWallTop; float S(float y) => floor + y;
            float wx0 = b.minX + .26f, wx1 = b.maxX - .26f, wz0 = b.minZ + .26f, wz1 = b.maxZ - .26f;
            // The wood stove in the north-west corner, its pipe up through the ceiling, a coffee pot on top, a woodpile beside it.
            var stove = new Vector3(wx0 + .45f, floor, wz1 - .5f);
            set[iron].Bevel(stove + Vector3.up * .38f, new Vector3(.62f, .56f, .52f), Quaternion.identity, .03f);
            set[iron].Box(stove + Vector3.up * .67f, new Vector3(.7f, .04f, .6f));
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) set[iron].Box(stove + new Vector3(sx * .25f, .05f, sz * .2f), new Vector3(.06f, .1f, .06f));
            set[Mat("Embers", new Color(1f, .45f, .15f), .2f, 0f, null, null, new Color(3f, 1f, .25f))].Box(stove + new Vector3(.312f, .32f, 0f), new Vector3(.005f, .14f, .26f));
            set[iron].Cylinder(stove + new Vector3(-.1f, .69f, .1f), .075f, top - floor - .69f, 10, false);
            set[steel].Lathe(stove + new Vector3(.12f, .69f, -.1f), new[] { new Vector2(.08f, 0f), new Vector2(.09f, .1f), new Vector2(.05f, .2f), new Vector2(.03f, .22f) }, 10);
            Tube(set[blackPaint], stove + new Vector3(.21f, .85f, -.1f), stove + new Vector3(.27f, .77f, -.1f), .012f, 4);
            boxes.Add((stove + Vector3.up * .35f, new Vector3(.72f, .7f, .62f), Quaternion.identity));
            OffGrid(PointLight(house, "Ranger stove glow", stove + new Vector3(.5f, .35f, 0f), new Color(1f, .45f, .18f), .6f, 3.5f));
            var woodpile = stove + new Vector3(.95f, 0f, .05f);
            for (int k = 0; k < 9; k++)
            {
                int row = k / 4, i = k % 4; if (row == 2 && i > 0) continue;
                var p = woodpile + new Vector3(-.21f + i * .14f + row * .07f, .07f + row * .13f, 0f);
                Tube(set[logEnd], p + Vector3.back * .22f, p + Vector3.forward * .22f, .065f, 6);
            }
            boxes.Add((woodpile + new Vector3(0f, .17f, 0f), new Vector3(.6f, .34f, .45f), Quaternion.identity));
            // A chair at the desk, the logbook shelf over it.
            WoodChair(set, boxes, new Vector3(-44.2f, floor, -80.55f), 180f);
            set[planks].Box(new Vector3(-44.2f, S(1.75f), wz0 + .13f), new Vector3(1.8f, .035f, .24f));
            var binders = new[] { Mat("BinderGreen", new Color(.12f, .25f, .14f), .4f), Mat("BinderTan", new Color(.55f, .42f, .26f), .35f), Mat("BinderRed", new Color(.4f, .08f, .06f), .4f) };
            for (int k = 0; k < 11; k++) set[binders[k % 3]].Box(new Vector3(-45f + k * .085f, S(1.9f), wz0 + .14f), new Vector3(.07f, .28f, .2f), Quaternion.Euler(0f, 0f, k == 10 ? 14f : 0f));
            // Snowshoes on the west wall over the cot, a mounted trout on the north wall, a first-aid cabinet on the south.
            var shoe = Mat("Snowshoe", new Color(.45f, .32f, .2f), .3f);
            foreach (float z in new[] { -77.75f, -78.35f })
            {
                var c = new Vector3(wx0 + .03f, S(1.75f), z);
                for (int k = 0; k < 14; k++)
                {
                    float a0 = k / 14f * Mathf.PI * 2f, a1 = (k + 1) / 14f * Mathf.PI * 2f;
                    Tube(set[shoe], c + new Vector3(0f, Mathf.Sin(a0) * .45f, Mathf.Cos(a0) * .2f), c + new Vector3(0f, Mathf.Sin(a1) * .45f, Mathf.Cos(a1) * .2f), .014f, 4, false);
                }
                for (int k = -2; k <= 2; k++) set[Mat("Rawhide", new Color(.7f, .6f, .45f), .2f)].Box(c + new Vector3(0f, k * .14f, 0f), new Vector3(.006f, .006f, .36f));
            }
            var fish = new Vector3(-38.6f, S(1.9f), wz1 - .03f);
            set[planks].Bevel(fish, new Vector3(.75f, .3f, .03f), Quaternion.identity, .015f);
            set[Mat("TroutSkin", new Color(.42f, .45f, .35f), .7f, .2f)].Blob(fish + new Vector3(-.03f, 0f, -.06f), new Vector3(.27f, .075f, .045f), 3, 10);
            set[Mat("TroutSkin", new Color(.42f, .45f, .35f), .7f, .2f)].Box(fish + new Vector3(.29f, 0f, -.06f), new Vector3(.1f, .12f, .01f), Quaternion.Euler(0f, 0f, 45f));
            var aid = new Vector3(-38.2f, S(1.5f), wz0 + .1f);
            set[whitePaint].Bevel(aid, new Vector3(.5f, .55f, .18f), Quaternion.identity, .02f);
            set[glowRed].Box(aid + new Vector3(0f, 0f, .095f), new Vector3(.22f, .06f, .005f));
            set[glowRed].Box(aid + new Vector3(0f, 0f, .095f), new Vector3(.06f, .22f, .005f));
            // A storm lantern hung from the beam over the room, a poster by the door.
            var hang = new Vector3(-41f, top - .45f, -78f);
            set[iron].Cylinder(hang + Vector3.up * .26f, .006f, .2f, 4);
            set[iron].Box(hang + Vector3.up * .22f, new Vector3(.18f, .03f, .18f));
            set[lanternGlow].Lathe(hang, new[] { new Vector2(.04f, 0f), new Vector2(.07f, .08f), new Vector2(.04f, .18f) }, 8);
            set[iron].Box(hang - Vector3.up * .02f, new Vector3(.16f, .03f, .16f));
            set[cream].Box(new Vector3(wx1 - .02f, S(1.6f), -76.5f), new Vector3(.006f, .8f, .55f));
            SignText(house, "ONLY YOU\nCAN PREVENT\nLEAKS", new Vector3(wx1 - .03f, S(1.65f), -76.5f), 270f, .022f, new Color(.45f, .12f, .06f));
        }
    }
}
#endif
