#if UNITY_EDITOR
using System.Linq;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        const float CivicRailTop = .24f; // .08 m exposed sleeper + .16 m rail; the train's .36 m tread meets this height.

        static void CivicTrackwork()
        {
            Replace("Running rails", "Sleepers", "Third rail", "Signal post", "Signal aspect", "Arrival board");
            var railMat = Mat("CivicRailOxide", new Color(.23f, .255f, .25f), .4f, .65f);
            var runningMat = Mat("CivicRailRunningSurface", new Color(.57f, .6f, .6f), .72f, .8f);
            var tieMat = Mat("CivicRailSleeper", new Color(.19f, .135f, .085f), .2f);
            var coverMat = Mat("CivicRailCover", new Color(.53f, .4f, .14f), .3f, .25f);
            int ties = 0;
            foreach (int track in new[] { -1, 1 }) for (int section = 0; section < 8; section++)
            {
                float x0 = -112 + section * 28, x1 = x0 + 28, z = track * L.TrackZ, t = L.TrackY;
                var rail = new PropMesh(); var polished = new PropMesh(); var timber = new PropMesh(); var clips = new PropMesh(); var covers = new PropMesh(); var insulators = new PropMesh();
                foreach (float gauge in new[] { -.72f, .72f })
                {
                    CivicRailSection(rail, x0, x1, z + gauge, t + .08f);
                    polished.Quad(V(x0, t + CivicRailTop + .0008f, z + gauge - .026f), V(x0, t + CivicRailTop + .0008f, z + gauge + .026f), V(x1, t + CivicRailTop + .0008f, z + gauge + .026f), V(x1, t + CivicRailTop + .0008f, z + gauge - .026f));
                }
                // Keep the original sleeper pitch. Small stamped clips are material-batched per 28 m of track.
                for (int i = 0; i < 299; i++)
                {
                    float x = -112 + i * .75f; if (x < x0 || x >= x1) continue; ties++;
                    timber.SoftBox(V(x, t + .03f, z), V(.22f, .1f, 2.5f), .006f);
                    foreach (float gauge in new[] { -.72f, .72f })
                    {
                        rail.SoftBox(V(x, t + .084f, z + gauge), V(.2f, .012f, .25f), .004f);
                        foreach (int side in new[] { -1, 1 })
                        {
                            float zz = z + gauge + side * .093f;
                            clips.Tube(new[] { V(x - .045f, t + .098f, zz), V(x - .035f, t + .12f, zz - side * .019f), V(x + .037f, t + .12f, zz - side * .019f), V(x + .045f, t + .098f, zz) }, new[] { .008f, .008f, .008f, .008f }, 5);
                        }
                        clips.Lathe(V(x, t + .094f, z + gauge + .13f), new[] { P(.021f, 0), P(.021f, .018f), P(0, .018f) }, 6);
                    }
                }
                float cz = z + track * 1.25f;
                for (float x = x0 + 1.4f; x < x1; x += 2.8f)
                {
                    covers.SoftBox(V(x, t + .275f, cz), V(2.77f, .045f, .28f), .009f);
                    rail.SoftBox(V(x, t + .17f, cz), V(2.79f, .13f, .07f), .006f);
                    foreach (float dx in new[] { -1.1f, 1.1f })
                    {
                        insulators.Lathe(V(x + dx, t + .07f, cz), new[] { P(.055f, 0), P(.055f, .025f), P(.033f, .035f), P(.05f, .055f), P(.03f, .075f), P(.03f, .12f) }, 10);
                        rail.SoftBox(V(x + dx, t + .195f, cz), V(.1f, .025f, .3f), .004f);
                    }
                }
                string key = "CV_Track_" + (track < 0 ? "South_" : "North_") + section;
                Emit(key + "_profiled_rails_and_tie_plates", rail, railMat); Emit(key + "_polished_running_heads", polished, runningMat);
                Emit(key + "_individual_timber_sleepers", timber, tieMat); Emit(key + "_spring_clips_and_bolts", clips, railMat);
                Emit(key + "_jointed_third_rail_cover", covers, coverMat); Emit(key + "_ceramic_insulators", insulators, Mat("CivicRailCeramic", new Color(.53f, .51f, .43f), .6f));
            }
            CivicSignals(); CivicArrivalBoards();
            report.Add($"Trackwork: true rail sections, polished heads, {ties} individual sleepers with tie plates/spring clips/bolts, jointed third-rail covers and ceramic insulators. Train treads aligned to the new rail heads; original car, door and collider transforms preserved.");
        }

        static void CivicRailSection(PropMesh mesh, float x0, float x1, float z, float y)
        {
            var profile = new[] { new Vector2(-.064f, 0), new Vector2(.064f, 0), new Vector2(.064f, .022f), new Vector2(.016f, .032f),
                new Vector2(.016f, .107f), new Vector2(.037f, .12f), new Vector2(.037f, .151f), new Vector2(.027f, .16f),
                new Vector2(-.027f, .16f), new Vector2(-.037f, .151f), new Vector2(-.037f, .12f), new Vector2(-.016f, .107f), new Vector2(-.016f, .032f), new Vector2(-.064f, .022f) };
            Vector3 At(float x, int i) => V(x, y + profile[i].y, z + profile[i].x);
            for (int i = 0; i < profile.Length; i++)
            {
                int next = (i + 1) % profile.Length;
                mesh.Quad(At(x0, i), At(x1, i), At(x1, next), At(x0, next));
                mesh.Triangle(V(x0, y + .08f, z), At(x0, i), At(x0, next));
                mesh.Triangle(V(x1, y + .08f, z), At(x1, next), At(x1, i));
            }
        }

        static void CivicSignals()
        {
            var steel = new PropMesh(); var black = new PropMesh(); var red = new PropMesh(); var darkGlass = new PropMesh(); var hardware = new PropMesh();
            foreach (int end in new[] { -1, 1 }) foreach (int side in new[] { -1, 1 })
            {
                Vector3 foot = V(end * (L.StationOuter + 1.2f), L.TrackY, side * (L.Trench - .25f));
                Vector3 normal = Vector3.right * -end; Quaternion q = Quaternion.LookRotation(normal), face = Quaternion.FromToRotation(Vector3.up, normal);
                Vector3 At(float x, float y, float z) => foot + q * V(x, y, z);
                steel.Rod(foot, foot + Vector3.up * 2.72f, .055f, .055f, 16);
                steel.SoftBox(foot + Vector3.up * .045f, V(.3f, .09f, .3f), .012f);
                black.SoftBox(At(0, 2.77f, 0), V(.33f, .82f, .16f), .045f, q);
                for (int lamp = 0; lamp < 3; lamp++)
                {
                    Vector3 c = At(0, 2.99f - lamp * .22f, .095f);
                    hardware.Lathe(c, new[] { P(.096f, 0), P(.1f, .018f), P(.086f, .027f), P(.086f, .01f) }, 24, face);
                    (lamp == 0 ? red : darkGlass).Lathe(c + normal * .029f, new[] { P(0, 0), P(.077f, 0), P(.077f, .008f), P(0, .008f) }, 24, face);
                    // Open visor, rather than a solid box over the lamp.
                    for (int arc = 0; arc < 12; arc++)
                    {
                        float a0 = arc * Mathf.PI / 12, a1 = (arc + 1) * Mathf.PI / 12;
                        Vector3 A(float a, float depth) => c + q * V(Mathf.Cos(a) * .105f, Mathf.Sin(a) * .105f, depth);
                        black.Quad(A(a0, .01f), A(a1, .01f), A(a1, .16f), A(a0, .16f));
                    }
                }
                foreach (int s in new[] { -1, 1 }) hardware.Rod(At(s * .1f, .25f, -.09f), At(s * .1f, 2.45f, -.09f), .012f, .012f, 8);
                for (float rung = .35f; rung < 2.4f; rung += .28f) hardware.Rod(At(-.1f, rung, -.09f), At(.1f, rung, -.09f), .01f, .01f, 8);
            }
            Emit("CV_Subway_signal_poles_and_feet", steel, Original("Steel")); Emit("CV_Subway_rounded_signal_heads_and_visors", black, Mat("CivicSignalBlack", new Color(.045f, .055f, .055f), .35f, .3f));
            Emit("CV_Subway_signal_bezels_and_access_ladders", hardware, Original("Steel")); Emit("CV_Subway_round_red_aspects", red, Original("SignalRed"), false);
            Emit("CV_Subway_unlit_aspect_glass", darkGlass, Mat("CivicSignalGlass", new Color(.015f, .025f, .023f), .8f));
        }

        static void CivicArrivalBoards()
        {
            var frame = new PropMesh(); var face = new PropMesh(); var hangers = new PropMesh();
            foreach (int station in new[] { -1, 1 }) foreach (int side in new[] { -1, 1 })
            {
                Vector3 c = V(station * (L.FareX + 2), L.DeckY - 1.1f, side * (L.Trench + .9f)); Vector3 baseNormal = Vector3.right * -station;
                frame.SoftBox(c, V(1.36f, .47f, .14f), .025f, Quaternion.LookRotation(baseNormal));
                foreach (int faceDir in new[] { -1, 1 })
                {
                    Vector3 normal = baseNormal * faceDir;
                    Quaternion q = Quaternion.LookRotation(normal);
                    face.SoftBox(c + normal * .079f, V(1.24f, .36f, .016f), .012f, q);
                    Sign("D  " + (side > 0 ? "BABY OIL AV" : "PARTY PL"), c + normal * .092f + Vector3.up * .065f, normal, .0105f, new Color(1, .6f, .14f));
                    Sign("LOCAL SERVICE", c + normal * .092f - Vector3.up * .09f, normal, .007f, new Color(.76f, .62f, .34f));
                }
                Quaternion qBase = Quaternion.LookRotation(baseNormal);
                foreach (int edge in new[] { -1, 1 })
                {
                    Vector3 at = c + qBase * V(edge * .48f, .24f, 0);
                    hangers.Rod(at, V(at.x, L.DeckY - .08f, at.z), .012f, .012f, 8);
                }
            }
            Emit("CV_Subway_hanging_information_cases", frame, Original("Steel")); Emit("CV_Subway_recessed_information_screens", face, Original("Black"));
            Emit("CV_Subway_information_board_hangers", hangers, Original("Steel"));
        }
    }
}
#endif
