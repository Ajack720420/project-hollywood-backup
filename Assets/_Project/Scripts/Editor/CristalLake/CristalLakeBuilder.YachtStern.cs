#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;
using Box = System.ValueTuple<UnityEngine.Vector3, UnityEngine.Vector3, UnityEngine.Quaternion>;

namespace ProjectHollywood.Editor.CristalLake
{
    public static partial class CristalLakeBuilder
    {
        static List<Vector2> YachtPlatformOutline(float aft, float half, float radius, float front = -17f)
        {
            var points = new List<Vector2> { new Vector2(front, half) };
            for (int i = 0; i <= 12; i++)
            {
                float angle = (90 + i * 7.5f) * Mathf.Deg2Rad;
                points.Add(new Vector2(aft + radius + Mathf.Cos(angle) * radius, half - radius + Mathf.Sin(angle) * radius));
            }
            for (int i = 0; i <= 12; i++)
            {
                float angle = (180 + i * 7.5f) * Mathf.Deg2Rad;
                points.Add(new Vector2(aft + radius + Mathf.Cos(angle) * radius, -half + radius + Mathf.Sin(angle) * radius));
            }
            points.Add(new Vector2(front, -half)); return points;
        }

        static void YachtPlatformCollision(List<Box> boxes)
        {
            // Conservative slices follow the two aft radii, with an inset from the top bevel.
            float Half(float a) => a >= -18.4f ? 3.54f : 2.6f + Mathf.Sqrt(Mathf.Max(0, .94f * .94f - (a + 18.4f) * (a + 18.4f)));
            for (float a = -19.32f; a < -17.001f;)
            {
                float b = Mathf.Min(a + .15f, -17f), half = Mathf.Min(Half(a), Half(b)) - .015f;
                boxes.Add((L.OnYacht((a + b) * .5f, L.YachtPlatform - .15f, 0), new Vector3(b - a, .3f, half * 2), Quaternion.identity));
                a = b;
            }
        }

        static void YachtDeckSeam(Geo geo, List<Vector2> points, float height)
        {
            for (int i = 0; i < points.Count; i++)
            {
                var a = points[i]; var b = points[(i + 1) % points.Count];
                var d = (b - a).normalized; var n = new Vector2(d.y, -d.x) * .0035f;
                Vector3 P(Vector2 q) => L.OnYacht(q.x, height, q.y);
                geo.Quad(P(a - n), P(b - n), P(b + n), P(a + n), Vector3.up);
            }
        }

        static void YachtPlatformFinish(GeoSet set, Material metal, Material gasket)
        {
            var caulk = YachtPbr("YachtPlatformCaulking", new Color(.025f, .028f, .026f), "MarineCoating", .35f);
            YachtDeckSeam(set[caulk], YachtPlatformOutline(-19.27f, 3.47f, .87f, -17.12f), L.YachtPlatform + .002f);
            var edge = YachtPlatformOutline(-19.4f, 3.6f, 1f);
            for (int i = 0; i + 1 < edge.Count; i++)
            {
                var d = (edge[i + 1] - edge[i]).normalized; var n = new Vector3(d.y, 0, -d.x) * .012f;
                var a = L.OnYacht(edge[i].x, L.YachtPlatform - .11f, edge[i].y) + n;
                var b = L.OnYacht(edge[i + 1].x, L.YachtPlatform - .11f, edge[i + 1].y) + n;
                Tube(set[gasket], a, b, .035f, 8);
            }
            foreach (int s in new[] { -1, 1 })
            {
                float z = s * 2.15f, a = -17.85f;
                YachtDeckSeam(set[caulk], new List<Vector2> { new Vector2(a - .35f, z - .3f), new Vector2(a + .35f, z - .3f),
                    new Vector2(a + .35f, z + .3f), new Vector2(a - .35f, z + .3f) }, L.YachtPlatform + .002f);
                set[metal].Bevel(L.OnYacht(a + .22f, L.YachtPlatform + .008f, z), new Vector3(.04f, .012f, .12f), Quaternion.identity, .005f);
                // Polished cleats are fixed to the platform, clear of the central swim approach.
                var foot = L.OnYacht(-18.1f, L.YachtPlatform + .023f, s * 3.05f);
                set[metal].Bevel(foot, new Vector3(.3f, .04f, .12f), Quaternion.identity, .018f);
                foreach (float dx in new[] { -.075f, .075f }) set[metal].RCylinder(foot + new Vector3(dx, .02f, 0), .025f, .07f, 10);
                Tube(set[metal], foot + new Vector3(-.21f, .1f, 0), foot + new Vector3(.21f, .1f, 0), .025f, 10);
            }
        }

        static void YachtBoardingLadder(GeoSet set, Material metal, Material gasket)
        {
            foreach (int s in new[] { -1, 1 })
            {
                float z = s * .29f;
                var foot = L.OnYacht(-19.05f, L.YachtPlatform + .002f, z);
                set[metal].RCylinder(foot, .072f, .022f, 20);
                Tube(set[metal], foot + Vector3.up * .02f, L.OnYacht(-19.05f, L.YachtPlatform + .4f, z), .022f, 10);
                for (int i = 0; i < 12; i++)
                {
                    Vector3 P(int k) => L.OnYacht(-19.3f + Mathf.Cos(k * Mathf.PI / 12) * .25f,
                        L.YachtPlatform + .4f + Mathf.Sin(k * Mathf.PI / 12) * .25f, z);
                    Tube(set[metal], P(i), P(i + 1), .022f, 10);
                }
                Tube(set[metal], L.OnYacht(-19.55f, L.YachtPlatform + .4f, z), L.OnYacht(-19.55f, L.WaterY - 1.15f, z), .022f, 10);
            }
            for (int i = 0; i < 4; i++)
            {
                float y = L.YachtPlatform - .26f - i * .28f;
                Tube(set[metal], L.OnYacht(-19.55f, y, -.29f), L.OnYacht(-19.55f, y, .29f), .018f, 10);
                set[gasket].Bevel(L.OnYacht(-19.55f, y + .012f, 0), new Vector3(.1f, .035f, .44f), Quaternion.identity, .012f);
            }
        }

        static void YachtSternService(GeoSet set, Material paint, Material metal, Material gasket)
        {
            Vector3 P(float x, float y, float z) => L.OnYacht(x, y, z);
            // A single service hatch below the name, plus a separate recessed freshwater shower on the other wing.
            set[gasket].Bevel(P(-17.025f, 1.04f, 2.55f), new Vector3(.025f, .55f, 1.18f), Quaternion.identity, .01f);
            set[paint].Bevel(P(-17.048f, 1.04f, 2.55f), new Vector3(.025f, .51f, 1.14f), Quaternion.identity, .01f);
            set[metal].Bevel(P(-17.07f, 1.12f, 2.55f), new Vector3(.035f, .04f, .18f), Quaternion.identity, .01f);
            foreach (int sy in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                set[metal].FaceDisc(P(-17.064f, 1.04f + sy * .19f, 2.55f + sz * .49f), .009f, 10, Vector3.left);
            Tube(set[metal], P(-17.09f, .45f, 2.3f), P(-17.09f, .45f, 2.8f), .016f, 10);
            foreach (float z in new[] { 2.3f, 2.8f }) Tube(set[metal], P(-17.035f, .45f, z), P(-17.09f, .45f, z), .014f, 8);

            set[gasket].Bevel(P(-17.025f, .85f, -2.55f), new Vector3(.025f, .72f, .45f), Quaternion.identity, .01f);
            var panel = YachtPbr("YachtSternServicePanel", new Color(.56f, .61f, .62f), "MarineCoating", .72f);
            set[panel].Bevel(P(-17.046f, .85f, -2.55f), new Vector3(.025f, .67f, .4f), Quaternion.identity, .01f);
            set[gasket].RBox(P(-17.064f, 1.06f, -2.55f), new Vector3(.014f, .21f, .095f));
            set[metal].Bevel(P(-17.09f, 1.09f, -2.55f), new Vector3(.045f, .16f, .055f), Quaternion.identity, .018f);
            set[gasket].FaceDisc(P(-17.116f, 1.14f, -2.55f), .028f, 16, Vector3.left);
            set[metal].FaceDisc(P(-17.07f, .69f, -2.55f), .04f, 18, Vector3.left);
            for (int i = 0; i < 16; i++)
            {
                Vector3 Hose(float t) => P(-17.095f, Mathf.Lerp(1.01f, .69f, t) - Mathf.Sin(t * Mathf.PI) * .35f, -2.55f + Mathf.Sin(t * Mathf.PI) * .11f);
                Tube(set[gasket], Hose(i / 16f), Hose((i + 1) / 16f), .008f, 6);
            }
        }

        static void YachtAftTable(GeoSet set, List<Box> boxes, Vector3 foot, Material top, Material metal, Material gasket)
        {
            set[metal].RCylinder(foot + Vector3.up * .002f, .2f, .022f, 24);
            set[metal].RCylinder(foot + Vector3.up * .024f, .045f, .42f, 18);
            set[top].Soft(foot + Vector3.up * .4725f, new Vector3(1.2f, .055f, .8f), Quaternion.identity, .025f);
            boxes.Add((foot + Vector3.up * .25f, new Vector3(1.2f, .5f, .8f), Quaternion.identity));
            var cooler = foot + new Vector3(-.23f, .505f, .07f);
            set[metal].RLathe(cooler, new[] { new Vector2(.095f, 0), new Vector2(.105f, .02f), new Vector2(.14f, .21f), new Vector2(.145f, .225f) }, 24, false);
            set[gasket].FaceDisc(cooler + Vector3.up * .214f, .125f, 24, Vector3.up);
            foreach (int s in new[] { -1, 1 })
                Tube(set[metal], cooler + new Vector3(-.045f, .14f, s * .145f), cooler + new Vector3(.045f, .14f, s * .145f), .008f, 8);
            var bottle = Mat("YachtBottleGlass", new Color(.025f, .075f, .045f), .92f);
            var foil = Mat("YachtBottleFoil", new Color(.42f, .35f, .17f), .65f, .8f);
            var bottleFoot = cooler + Vector3.up * .08f;
            set[bottle].RLathe(bottleFoot, new[] { new Vector2(.045f, 0), new Vector2(.048f, .18f), new Vector2(.023f, .24f), new Vector2(.023f, .36f) }, 20);
            set[foil].RCylinder(bottleFoot + Vector3.up * .28f, .024f, .08f, 20);
            var glass = YachtGlass("YachtDrinkGlass", .16f);
            foreach (float z in new[] { -.19f, .19f })
                set[glass].RLathe(foot + new Vector3(.25f, .503f, z), new[] { new Vector2(.028f, 0), new Vector2(.028f, .006f),
                    new Vector2(.004f, .014f), new Vector2(.004f, .09f), new Vector2(.018f, .115f), new Vector2(.033f, .2f), new Vector2(.03f, .24f) }, 18, false);
        }
    }
}
#endif
