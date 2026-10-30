#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void WaterTowers()
        {
            var tanks = Replace("Water tower"); Replace("Water tower legs", "Water tower snow");
            var cedar = new PropMesh(); var seams = new PropMesh(); var iron = new PropMesh(); var roof = new PropMesh(); var snow = new PropMesh();
            foreach (var tank in tanks)
            {
                Vector3 o = V(tank.bounds.center.x, tank.bounds.min.y - 3, tank.bounds.center.z);
                cedar.Lathe(o, new[] { P(1.61f, 3), P(1.7f, 3.12f), P(1.7f, 6.48f), P(1.63f, 6.6f) }, 36);
                for (int i = 0; i < 36; i++)
                {
                    float a = i * Mathf.PI * 2 / 36;
                    Vector3 p = o + V(Mathf.Cos(a) * 1.704f, 3.14f, Mathf.Sin(a) * 1.704f);
                    seams.Rod(p, p + Vector3.up * 3.32f, .008f, .008f, 4);
                }
                foreach (float y in new[] { 3.2f, 3.45f, 4.4f, 5.5f, 6.35f }) iron.Ring(o + Vector3.up * y, Vector3.up, 1.725f, .035f, 36, 5);
                foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
                {
                    Vector3 a = o + V(x * 1.2f, 0, z * 1.2f), b = a + Vector3.up * 3.1f;
                    iron.Rod(a, b, .095f, .075f, 8);
                    iron.SoftBox(a + Vector3.up * .05f, V(.35f, .1f, .35f), .02f);
                    iron.Rod(a + Vector3.up * .2f, o + V(-x * 1.2f, 2.85f, z * 1.2f), .033f, .033f, 6);
                    iron.Rod(a + Vector3.up * .2f, o + V(x * 1.2f, 2.85f, -z * 1.2f), .033f, .033f, 6);
                }
                iron.Ring(o + Vector3.up * 3, Vector3.up, 1.66f, .075f, 24, 6);
                roof.Lathe(o, new[] { P(0, 6.61f), P(1.86f, 6.61f), P(1.85f, 6.7f), P(.05f, 7.48f), P(0, 7.51f) }, 36);
                snow.Lathe(o, new[] { P(1.76f, 6.8f), P(1.5f, 6.93f), P(.13f, 7.55f), P(0, 7.56f) }, 36);
                // Service ladder, rungs and an overflow pipe read at skyline distance.
                foreach (float x in new[] { -.23f, .23f }) iron.Rod(o + V(x, .3f, -1.81f), o + V(x, 6.6f, -1.81f), .025f, .025f, 6);
                for (float y = .5f; y < 6.6f; y += .32f) iron.Rod(o + V(-.23f, y, -1.81f), o + V(.23f, y, -1.81f), .018f, .018f, 5);
                iron.Rod(o + V(1.4f, .2f, .25f), o + V(1.4f, 3.2f, .25f), .07f, .07f, 8);
            }
            Emit("Water_towers_cedar", cedar, Mat("CedarStaves", new Color(.4f, .28f, .17f), .25f));
            Emit("Water_towers_stave_joints", seams, Mat("CedarJoints", new Color(.13f, .09f, .055f), .2f));
            Emit("Water_towers_ironwork", iron, Original("Steel"));
            Emit("Water_towers_conical_roofs", roof, Mat("TowerRoofZinc", new Color(.3f, .34f, .36f), .45f, .55f));
            Emit("Water_towers_snow", snow, Original("Snow"));
            report.Add($"{tanks.Length} rooftop tanks: cedar staves, hoops, cross bracing, ladders and conical zinc roofs.");
        }

        static void StreetFixtures()
        {
            Replace("Street light poles", "Street light heads", "Traffic signals", "Signal red", "Signal green");
            var poles = new PropMesh(); var housing = new PropMesh(); var lens = new PropMesh(); var snow = new PropMesh();
            var collars = new PropMesh(); var signal = new PropMesh(); var black = new PropMesh(); var red = new PropMesh(); var green = new PropMesh();
            var lampColliders = UnityEngine.Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None).Where(c => c.name == "Lamp post").ToArray();
            foreach (var collider in lampColliders)
            {
                Vector3 foot = collider.bounds.center - Vector3.up * collider.bounds.extents.y;
                Vector3 outward = Mathf.Abs(foot.z) < 6 ? V(0, 0, -Mathf.Sign(foot.z)) : V(-Mathf.Sign(foot.x), 0, 0);
                poles.Lathe(foot, new[] { P(0, 0), P(.17f, 0), P(.17f, .08f), P(.135f, .13f), P(.13f, .5f), P(.1f, .65f), P(.085f, 3.3f), P(.06f, 6.05f) }, 16);
                collars.Ring(foot + Vector3.up * .16f, Vector3.up, .135f, .022f, 16);
                collars.Ring(foot + Vector3.up * .6f, Vector3.up, .102f, .018f, 16);
                Vector3 arm = foot + Vector3.up * 5.95f, tip = foot + Vector3.up * 6.1f + outward * 1.6f;
                poles.Tube(new[] { arm, arm + Vector3.up * .24f + outward * .38f, tip + Vector3.up * .12f - outward * .4f, tip }, new[] { .055f, .05f, .042f, .038f }, 10);
                Quaternion q = Quaternion.LookRotation(outward);
                housing.Ellipsoid(tip + Vector3.down * .055f, V(.2f, .1f, .4f), 7, 14, q);
                housing.SoftBox(tip + Vector3.down * .055f, V(.27f, .12f, .47f), .05f, q);
                lens.Ellipsoid(tip + Vector3.down * .125f + outward * .025f, V(.145f, .028f, .28f), 5, 12, q);
                snow.Ellipsoid(tip + Vector3.up * .038f, V(.16f, .028f, .3f), 4, 10, q);
                // Access cover and fasteners make the pole read as manufactured hardware at player height.
                housing.SoftBox(foot + V(0, .4f, -.13f), V(.095f, .22f, .018f), .014f);
            }
            foreach (int ex in new[] { -1, 1 }) foreach (int ez in new[] { -1, 1 })
            {
                Vector3 foot = V(ex * (L.BlvdHalf + .5f), L.SidewalkTop, ez * (L.StreetHalf + .5f));
                signal.Lathe(foot, new[] { P(0, 0), P(.17f, 0), P(.17f, .1f), P(.12f, .16f), P(.105f, .8f), P(.085f, 4.55f), P(.12f, 4.58f), P(0, 4.66f) }, 16);
                collars.Ring(foot + Vector3.up * .82f, Vector3.up, .11f, .018f, 16);
                SignalHead(signal, black, red, green, collars, foot + V(0, 3.6f, -ez * .25f), V(0, 0, -ez), true);
                SignalHead(signal, black, red, green, collars, foot + V(-ex * .25f, 3.6f, 0), V(-ex, 0, 0), false);
            }
            Emit("Cobra_lamp_columns", poles, Mat("CastAluminium", new Color(.38f, .41f, .43f), .42f, .6f));
            Emit("Cobra_lamp_housings", housing, Mat("LampEnclosures", new Color(.25f, .29f, .31f), .48f, .65f));
            Emit("Cobra_lamp_glass", lens, Mat("SodiumLens", new Color(1, .8f, .48f), .65f, 0, new Color(2.1f, 1.3f, .55f)), false);
            Emit("Cobra_lamp_snow", snow, Original("Snow"));
            Emit("Street_fixture_collars", collars, Original("Steel"));
            Emit("Signal_castings", signal, Mat("TrafficOchre", new Color(.8f, .54f, .09f), .35f, .3f));
            Emit("Signal_recesses_and_visors", black, Mat("SignalBlack", new Color(.035f, .045f, .048f), .32f));
            Emit("Signal_red_lenses", red, Mat("SignalRedGlass", new Color(.9f, .035f, .018f), .55f, 0, new Color(2.3f, .04f, .015f)), false);
            Emit("Signal_green_lenses", green, Mat("SignalGreenGlass", new Color(.04f, .9f, .45f), .55f, 0, new Color(.05f, 2.1f, .7f)), false);
            report.Add($"{lampColliders.Length} curved cobra-head street lights and eight detailed three-lens traffic heads; existing light sources retained.");
        }

        static void SignalHead(PropMesh yellow, PropMesh black, PropMesh red, PropMesh green, PropMesh metal, Vector3 at, Vector3 normal, bool stop)
        {
            Quaternion q = Quaternion.LookRotation(normal), face = Quaternion.FromToRotation(Vector3.up, normal);
            yellow.SoftBox(at, V(.35f, 1.06f, .24f), .05f, q);
            black.SoftBox(at + normal * .127f, V(.315f, 1.01f, .018f), .018f, q);
            for (int i = 0; i < 3; i++)
            {
                Vector3 c = at + Vector3.up * (.3f - i * .3f) + normal * .145f;
                black.Lathe(c, new[] { P(.105f, -.01f), P(.118f, 0), P(.117f, .1f), P(.105f, .1f), P(.103f, 0) }, 20, face);
                var glass = stop && i == 0 ? red : !stop && i == 2 ? green : black;
                glass.Lathe(c, new[] { P(0, .005f), P(.091f, .005f), P(.098f, .014f), P(.09f, .025f), P(0, .036f) }, 20, face);
                metal.Ring(c + normal * .008f, normal, .113f, .008f, 20, 5);
            }
            foreach (int s in new[] { -1, 1 })
                metal.Rod(at + q * V(s * .1f, -.57f, -.08f), at + q * V(s * .1f, -.44f, -.08f), .018f, .018f, 6);
        }

        static void ParkLamps()
        {
            var posts = Replace("Park lamp post"); Replace("Park lamp globe");
            var iron = new PropMesh(); var globe = new PropMesh(); var snow = new PropMesh();
            foreach (var post in posts)
            {
                Vector3 o = V(post.bounds.center.x, post.bounds.min.y, post.bounds.center.z);
                iron.Lathe(o, new[] { P(0, 0), P(.17f, 0), P(.17f, .09f), P(.13f, .14f), P(.11f, .45f), P(.078f, .6f), P(.06f, 3.38f), P(.1f, 3.45f), P(.12f, 3.52f), P(.21f, 3.6f), P(.19f, 3.64f) }, 18);
                for (int j = 0; j < 8; j++)
                {
                    float a = j * Mathf.PI / 4; Vector3 r = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                    iron.Rod(o + r * .11f + Vector3.up * .2f, o + r * .09f + Vector3.up * .49f, .012f, .009f, 5);
                }
                globe.Ellipsoid(o + Vector3.up * 3.85f, V(.19f, .25f, .19f), 9, 18);
                iron.Lathe(o, new[] { P(.17f, 4.02f), P(.22f, 4.045f), P(.22f, 4.08f), P(.12f, 4.14f), P(.045f, 4.2f), P(.02f, 4.3f), P(0, 4.33f) }, 18);
                foreach (float a in new[] { 0f, 90f, 180f, 270f })
                {
                    Vector3 dir = Quaternion.Euler(0, a, 0) * Vector3.forward;
                    iron.Tube(new[] { o + dir * .12f + Vector3.up * 3.63f, o + dir * .19f + Vector3.up * 3.84f, o + dir * .15f + Vector3.up * 4.05f }, new[] { .012f, .012f, .012f }, 5);
                }
                snow.Ellipsoid(o + Vector3.up * 4.13f, V(.17f, .035f, .17f), 4, 12);
            }
            Emit("Park_cast_iron_lanterns", iron, Mat("ParkIron", new Color(.065f, .105f, .09f), .4f, .5f));
            Emit("Park_frosted_globes", globe, Mat("FrostedLantern", new Color(1, .83f, .55f), .35f, 0, new Color(1.2f, .8f, .36f)), false);
            Emit("Park_lantern_snow", snow, Original("Snow"));
            report.Add($"{posts.Length} park lamps: fluted cast bases, acorn globes, lantern ribs and snowy finials.");
        }

        static void Snowmen()
        {
            Replace("Snowman", "Snowman hat and buttons", "Carrot");
            var snow = new PropMesh(); var coal = new PropMesh(); var hats = new PropMesh(); var carrot = new PropMesh();
            var red = new PropMesh(); var gold = new PropMesh(); var wood = new PropMesh(); int index = 0;
            foreach (var p in new[] { V(24, .14f, -27), V(57, .14f, -51), V(34, .14f, -58), V(66, .14f, -30) })
            {
                snow.Ellipsoid(p + Vector3.up * .45f, V(.5f, .49f, .47f), 10, 18);
                snow.Ellipsoid(p + Vector3.up * 1.1f, V(.36f, .36f, .34f), 10, 18);
                snow.Ellipsoid(p + Vector3.up * 1.62f, V(.24f, .24f, .235f), 10, 18);
                hats.Lathe(p, new[] { P(0, 1.8f), P(.29f, 1.8f), P(.3f, 1.84f), P(.18f, 1.87f), P(.17f, 2.12f), P(0, 2.12f) }, 24);
                var scarf = index++ % 2 == 0 ? red : gold;
                scarf.Lathe(p, new[] { P(.23f, 1.36f), P(.25f, 1.38f), P(.255f, 1.46f), P(.225f, 1.48f) }, 24);
                scarf.SoftBox(p + V(.14f, 1.12f, -.315f), V(.13f, .48f, .045f), .02f, Quaternion.Euler(0, 0, -12));
                scarf.SoftBox(p + V(-.07f, 1.23f, -.34f), V(.11f, .3f, .045f), .02f, Quaternion.Euler(0, 0, 8));
                scarf.Lathe(p, new[] { P(.177f, 1.9f), P(.177f, 1.95f) }, 24);
                foreach (int s in new[] { -1, 1 }) coal.Ellipsoid(p + V(s * .075f, 1.67f, -.217f), Vector3.one * .024f, 5, 8);
                for (int j = 0; j < 5; j++) coal.Ellipsoid(p + V((j - 2) * .036f, 1.54f - Mathf.Sin(j / 4f * Mathf.PI) * .028f, -.226f), Vector3.one * .012f, 4, 6);
                for (int j = 0; j < 3; j++) coal.Ellipsoid(p + V(0, .94f + j * .14f, -.337f), Vector3.one * .026f, 5, 8);
                carrot.Rod(p + V(0, 1.61f, -.215f), p + V(.018f, 1.6f, -.43f), .038f, .002f, 10);
                foreach (int s in new[] { -1, 1 })
                {
                    Vector3 a = p + V(s * .29f, 1.22f, 0), b = p + V(s * .65f, 1.4f, -.04f);
                    wood.Rod(a, b, .024f, .012f, 7);
                    wood.Rod(Vector3.Lerp(a, b, .75f), b + V(-s * .04f, .14f, .025f), .012f, .003f, 6);
                }
            }
            Emit("Snowmen_sculpted_snow", snow, Original("Snow")); Emit("Snowmen_coal_faces", coal, Original("Black"));
            Emit("Snowmen_turned_felt_hats", hats, Mat("Felt", new Color(.035f, .045f, .06f), .1f));
            Emit("Snowmen_carrots", carrot, Mat("CarrotOrange", new Color(.9f, .3f, .035f), .22f));
            Emit("Snowmen_red_scarves", red, Mat("WoolRed", new Color(.62f, .045f, .055f), .12f));
            Emit("Snowmen_gold_scarves", gold, Mat("WoolMustard", new Color(.65f, .37f, .065f), .12f));
            Emit("Snowmen_twig_arms", wood, Original("Bark"));
            report.Add("Four snowmen: smooth snow, coal faces, tapered carrots, twig arms, scarves and turned hats.");
        }
    }
}
#endif
