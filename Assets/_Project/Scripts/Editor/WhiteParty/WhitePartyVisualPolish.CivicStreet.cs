#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void CivicStreetDetails()
        {
            CivicPoliceBarriers(); CivicBurnBarrel(); CivicEntranceGlobes();
        }

        static void CivicPoliceBarriers()
        {
            var paint = new PropMesh(); var reflective = new PropMesh(); var steel = new PropMesh(); int count = 0;
            foreach (var source in Replace("Police sawhorses")) foreach (var box in CivicBoxes(source).Where(b => b.size.x > 2 && b.size.y < .3f))
            {
                Quaternion q = box.rotation; Vector3 foot = box.centre - Vector3.up * .95f;
                Vector3 At(float x, float y, float z) => foot + q * V(x, y, z);
                paint.SoftBox(At(0, .95f, 0), V(2.2f, .22f, .06f), .014f, q);
                foreach (int x in new[] { -1, 1 })
                {
                    foreach (int side in new[] { -1, 1 })
                    {
                        Vector3 a = At(x * .92f, .87f, side * .035f), b = At(x * .92f, .04f, side * .26f);
                        paint.SoftBox((a + b) * .5f, V(.06f, .06f, Vector3.Distance(a, b)), .006f, Quaternion.LookRotation(b - a));
                        steel.SoftBox(b, V(.14f, .045f, .17f), .007f, q);
                    }
                    steel.Rod(At(x * .92f, .86f, -.085f), At(x * .92f, .86f, .085f), .018f, .018f, 10);
                    steel.Rod(At(x * .92f, .34f, -.19f), At(x * .92f, .34f, .19f), .009f, .009f, 8);
                }
                foreach (int face in new[] { -1, 1 })
                {
                    foreach (float x in new[] { -.89f, -.66f, .66f, .89f })
                        reflective.SoftBox(At(x, .95f, face * .034f), V(.105f, .205f, .006f), .003f, q * Quaternion.Euler(0, 0, -25));
                    Sign("POLICE LINE", At(0, .945f, face * .039f), q * Vector3.forward * face, .012f, new Color(.84f, .88f, .86f));
                    foreach (int x in new[] { -1, 1 }) steel.Rod(At(x * .92f, .95f, face * .029f), At(x * .92f, .95f, face * .04f), .012f, .012f, 6);
                }
                count++;
            }
            foreach (var source in Replace("Locked gate frame", "Gate cross beam"))
            {
                var b = source.bounds;
                bool cross = b.size.x > 1f || b.size.z > 1f;
                steel.SoftBox(b.center, b.size, .022f);
                if (!cross)
                {
                    steel.SoftBox(V(b.center.x, b.min.y + .04f, b.center.z), V(b.size.x + .14f, .08f, b.size.z + .14f), .015f);
                    steel.SoftBox(V(b.center.x, b.max.y - .04f, b.center.z), V(b.size.x + .08f, .08f, b.size.z + .08f), .012f);
                }
            }
            Emit("CV_Street_police_A_frames_and_painted_boards", paint, Mat("CivicPoliceEnamel", new Color(.055f, .16f, .36f), .32f));
            Emit("CV_Street_police_reflective_board_stripes", reflective, Mat("CivicReflectiveWhite", new Color(.82f, .85f, .8f), .4f));
            Emit("CV_Street_police_hinges_braces_bolts_and_feet", steel, Original("Steel"));
            report.Add($"Police line: {count} blue A-frame sawhorses with splayed legs, hinge pins, foot shoes, braces, reflective stripes and lettering replace block legs; raid gates and their opening behaviour retained.");
        }

        static void CivicBurnBarrel()
        {
            Replace("Burn barrel", "Barrel fire"); Vector3 foot = V(-44, .16f, 64);
            var shell = new PropMesh(); var black = new PropMesh(); var iron = new PropMesh(); var logs = new PropMesh(); var coals = new PropMesh(); var flame = new PropMesh();
            shell.Lathe(foot, new[] { P(0, 0), P(.27f, 0), P(.295f, .025f), P(.3f, .05f), P(.3f, .86f), P(.292f, .9f), P(.274f, .9f), P(.28f, .85f), P(.28f, .12f), P(0, .12f) }, 40);
            foreach (float y in new[] { .05f, .29f, .63f, .875f }) iron.Ring(foot + Vector3.up * y, Vector3.up, .299f, y < .1f || y > .8f ? .011f : .017f, 40, 6);
            black.Lathe(foot + Vector3.up * .7f, new[] { P(0, 0), P(.278f, 0), P(.278f, .018f), P(0, .018f) }, 32);
            for (int vent = 0; vent < 14; vent++)
            {
                float a = vent * Mathf.PI / 7; Vector3 n = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                black.SoftBox(foot + n * .301f + Vector3.up * .17f, V(.035f, .07f, .007f), .005f, Quaternion.LookRotation(n));
            }
            for (int i = 0; i < 7; i++)
            {
                float a = i * 2.39996f; Vector3 c = foot + V(Mathf.Cos(a) * .13f, .75f + i % 2 * .025f, Mathf.Sin(a) * .13f);
                Vector3 along = V(Mathf.Cos(a + 1), .1f, Mathf.Sin(a + 1));
                logs.Rod(c - along * .16f, c + along * .16f, .032f, .023f, 9);
                coals.Ellipsoid(c + Vector3.up * .02f, V(.03f, .016f, .024f), 4, 7);
            }
            // Crossed, soft-edged sheets with animated noise form a flame volume without rigid luminous spikes.
            for (int i = 0; i < 3; i++)
            {
                float a = i * Mathf.PI / 3; Vector3 across = V(Mathf.Cos(a), 0, Mathf.Sin(a)) * .26f;
                Vector3 c = foot + Vector3.up * .75f; float height = .69f + i % 2 * .09f;
                flame.Quad(c - across, c + across, c + across + Vector3.up * height, c - across + Vector3.up * height);
            }
            Emit("CV_Cage_open_rolled_steel_barrel", shell, Mat("CivicBarrelRust", new Color(.3f, .17f, .085f), .28f, .35f));
            Emit("CV_Cage_barrel_charring_and_air_slots", black, Mat("CivicBarrelChar", new Color(.025f, .023f, .018f), .13f));
            Emit("CV_Cage_barrel_rolled_rims_and_ribs", iron, Mat("CivicBarrelRims", new Color(.22f, .18f, .12f), .34f, .5f));
            Emit("CV_Cage_charred_split_logs", logs, Mat("CivicCharredWood", new Color(.09f, .055f, .025f), .13f));
            Emit("CV_Cage_glowing_coals", coals, Mat("CivicCoals", new Color(.7f, .14f, .015f), .2f, 0, new Color(1.3f, .18f, .008f)), false);
            string path = Assets + "/Materials/CivicSoftFlame.mat";
            var fireMaterial = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find("ProjectHollywood/WhiteParty/Civic Flame") ?? throw new System.InvalidOperationException("Civic flame shader missing.");
            if (!fireMaterial) { fireMaterial = new Material(shader); AssetDatabase.CreateAsset(fireMaterial, path); }
            fireMaterial.shader = shader;
            fireMaterial.renderQueue = 3050; fireMaterial.SetFloat("_Intensity", 1.35f); EditorUtility.SetDirty(fireMaterial);
            Emit("CV_Cage_soft_animated_flame_volume", flame, fireMaterial, false);
            report.Add("Cage burn barrel: hollow rolled shell, open mouth, scorched interior, rolled rims, reinforcing ribs, air slots, split logs, coals and soft animated flame sheets; existing smoke and fire light preserved.");
        }

        static void CivicEntranceGlobes()
        {
            Replace("Gate lanterns", "Back entrance globes", "Back entrance lamp posts");
            var gateGlass = new PropMesh(); var gateMetal = new PropMesh(); var greenGlass = new PropMesh(); var whiteGlass = new PropMesh(); var greenMetal = new PropMesh();
            foreach (float x in new[] { 33.2f, 36.8f })
            {
                Vector3 c = V(x, 2.05f, ProjectHollywood.Gameplay.WhitePartyLayout.StreetFront + .15f);
                gateGlass.Ellipsoid(c, V(.21f, .27f, .21f), 16, 32);
                gateMetal.Lathe(c - Vector3.up * .27f, new[] { P(.16f, 0), P(.16f, .026f), P(.095f, .05f), P(.095f, .075f) }, 24);
                gateMetal.Lathe(c + Vector3.up * .25f, new[] { P(.08f, 0), P(.085f, .035f), P(.035f, .06f), P(0, .11f) }, 24);
                for (int rib = 0; rib < 4; rib++)
                {
                    float a = rib * Mathf.PI * .5f; var points = new System.Collections.Generic.List<Vector3>(); var radii = new System.Collections.Generic.List<float>();
                    for (int i = 0; i <= 16; i++) { float p = .1f + i / 16f * (Mathf.PI - .2f); points.Add(c + V(Mathf.Sin(p) * Mathf.Cos(a) * .214f, Mathf.Cos(p) * .276f, Mathf.Sin(p) * Mathf.Sin(a) * .214f)); radii.Add(.006f); }
                    gateMetal.Tube(points, radii, 6);
                }
            }
            foreach (var renderer in sources.Where(r => r.name == "Back entrance globes")) foreach (var bounds in LevelPieces(renderer))
            {
                Vector3 c = bounds.center; const float r = .2f;
                greenGlass.Lathe(c, new[] { P(r, -.008f), P(.19f, .06f), P(.16f, .12f), P(.1f, .17f), P(0, .2f) }, 32);
                whiteGlass.Lathe(c, new[] { P(0, -.2f), P(.1f, -.17f), P(.16f, -.12f), P(.19f, -.06f), P(r, -.008f) }, 32);
                greenMetal.Ring(c - Vector3.up * .008f, Vector3.up, .201f, .009f, 32, 6);
                greenMetal.Lathe(V(c.x, ProjectHollywood.Gameplay.WhitePartyLayout.SidewalkTop, c.z), new[] { P(.085f, 0), P(.085f, .04f), P(.055f, .09f), P(.036f, .2f), P(.036f, 2.12f), P(.075f, 2.18f), P(.075f, 2.23f) }, 20);
            }
            Emit("CV_Arrival_smooth_opal_gate_lanterns", gateGlass, Mat("CivicOpalGate", new Color(.87f, .79f, .59f), .4f, 0, new Color(.42f, .28f, .115f)), false);
            Emit("CV_Arrival_gate_lantern_caps_and_ribs", gateMetal, Mat("CivicGateLanternBronze", new Color(.3f, .21f, .09f), .5f, .65f));
            Emit("CV_Subway_back_entrance_green_glass_hemispheres", greenGlass, Mat("CivicGlobeGreen", new Color(.095f, .43f, .19f), .55f, 0, new Color(.065f, .58f, .16f)), false);
            Emit("CV_Subway_back_entrance_opal_hemispheres", whiteGlass, Mat("CivicGlobeOpal", new Color(.68f, .73f, .62f), .48f, 0, new Color(.28f, .37f, .23f)), false);
            Emit("CV_Subway_back_entrance_turned_posts_and_seams", greenMetal, Mat("CivicGlobePost", new Color(.055f, .19f, .12f), .4f, .45f));
            report.Add("Entrances: smooth opal gate lanterns with bronze caps/ribs, and two-colour subway globes with equatorial seams and turned enamel posts replace visibly faceted bulbs.");
        }
    }
}
#endif
