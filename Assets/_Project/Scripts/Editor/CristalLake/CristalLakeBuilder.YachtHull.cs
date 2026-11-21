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
        const float YachtStripeBottom = L.WaterY + .14f, YachtStripeTop = L.WaterY + .185f;
        static float YachtHalf(float a) => Mathf.Max(.04f, HullCurve(a, true));
        static float YachtKeel(float a) => a < 9 ? -1.6f : Mathf.Lerp(-1.6f, L.WaterY - .22f, Mathf.Pow((a - 9) / 8f, 1.6f));

        // Nominal stations are measured at the sheer. Below it, the forebody sweeps aft into a raked stem.
        static Vector3 YachtHullPoint(float a, float y, float across)
        {
            float sheer = HullCurve(a, false), influence = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(9, 17, a));
            float depth = Mathf.Max(0, (sheer - y) / (sheer - L.WaterY - .25f));
            return L.OnYacht(a - 1.4f * depth * influence, y, across);
        }

        static float YachtBeamAtHeight(float a, float y)
        {
            float half = YachtHalf(a), wl = L.WaterY + .25f;
            if (y >= wl)
            {
                float t = Mathf.Clamp01((y - wl) / (HullCurve(a, false) - wl));
                return half * (.97f + .07f * t - .02f * t * t);
            }
            float k = YachtKeel(a), lower = Mathf.InverseLerp(k, wl, y);
            if (lower < .25f) return half * Mathf.Lerp(0, .55f, lower / .25f);
            if (lower < .6f) return half * Mathf.Lerp(.55f, .86f, (lower - .25f) / .35f);
            return half * Mathf.Lerp(.86f, .97f, (lower - .6f) / .4f);
        }

        static Vector3 YachtHullSurface(float a, float y, int side) => YachtHullPoint(a, y, side * YachtBeamAtHeight(a, y));
        static Vector3 YachtHullNormal(float a, float y, int side)
        {
            var along = YachtHullSurface(a + .04f, y, side) - YachtHullSurface(a - .04f, y, side);
            var vertical = YachtHullSurface(a, y + .025f, side) - YachtHullSurface(a, y - .025f, side);
            return Vector3.Cross(along, vertical).normalized * side;
        }

        static float YachtDeckAlong(float a) => YachtHullPoint(a, L.YachtDeck, 0).x - L.Yacht.x;

        static void YachtSkinPanel(Geo geo, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing)
        {
            var normal = Vector3.Cross(b - a, d - a).normalized;
            if (Vector3.Dot(normal, facing) < 0) normal = -normal;
            geo.Quad(a, b, c, d, normal);
        }

        static void YachtStem(GeoSet set, Material topside, Material boot, Material stripe)
        {
            const float a = 17;
            float wl = L.WaterY + .25f, sheer = HullCurve(a, false), k = YachtKeel(a);
            var normal = new Vector3(1, -1.4f / (sheer - wl), 0).normalized;
            Vector3 P(float y, int side) => YachtHullSurface(a, y, side);
            var upper = new List<Vector3>();
            for (int i = 0; i <= 12; i++) upper.Add(P(Mathf.Lerp(wl, sheer, i / 12f), 1));
            for (int i = 12; i >= 0; i--) upper.Add(P(Mathf.Lerp(wl, sheer, i / 12f), -1));
            set[topside].Poly(normal, upper);
            set[boot].Poly(normal, new List<Vector3> { YachtHullPoint(a, k, 0), P(Mathf.Lerp(k, wl, .25f), 1),
                P(Mathf.Lerp(k, wl, .6f), 1), P(YachtStripeBottom, 1), P(YachtStripeBottom, -1),
                P(Mathf.Lerp(k, wl, .6f), -1), P(Mathf.Lerp(k, wl, .25f), -1) });
            set[stripe].Quad(P(YachtStripeBottom, -1), P(YachtStripeBottom, 1), P(YachtStripeTop, 1), P(YachtStripeTop, -1), normal);
            set[boot].Quad(P(YachtStripeTop, -1), P(YachtStripeTop, 1), P(wl, 1), P(wl, -1), normal);
        }

        static void YachtGroundTackle(GeoSet set, List<Box> boxes, Material metal, Material iron, Material gasket, float deck)
        {
            // A recessed side hawse ring and alternating real chain links, sagging below the water ahead of the bow.
            const float station = 14.6f;
            float y = deck + .42f;
            var normal = YachtHullNormal(station, y, -1);
            var mouth = YachtHullSurface(station, y, -1) + normal * .035f;
            var up = Vector3.ProjectOnPlane(Vector3.up, normal).normalized;
            var side = Vector3.Cross(up, normal).normalized;
            set[gasket].FaceDisc(mouth, .1f, 24, normal);
            for (int i = 0; i < 24; i++)
            {
                Vector3 P(int j) => mouth + normal * .015f + side * (Mathf.Cos(j * Mathf.PI / 12) * .15f) + up * (Mathf.Sin(j * Mathf.PI / 12) * .115f);
                Tube(set[metal], P(i), P(i + 1), .018f, 8);
            }
            var from = mouth + normal * .07f;
            var to = L.OnYacht(20f, L.WaterY - .6f, -3f);
            Chain(from, to, .22f);

            var drive = YachtHullPoint(14.2f, deck, -.8f);
            set[metal].Bevel(drive + Vector3.up * .04f, new Vector3(.5f, .08f, .4f), Quaternion.identity, .025f);
            set[metal].RCylinder(drive + Vector3.up * .08f, .105f, .2f, 24);
            set[gasket].RCylinder(drive + Vector3.up * .275f, .11f, .035f, 24);
            set[metal].Bevel(drive + new Vector3(.16f, .14f, 0), new Vector3(.22f, .18f, .28f), Quaternion.identity, .04f);
            boxes.Add((drive + Vector3.up * .16f, new Vector3(.52f, .32f, .42f), Quaternion.identity));
            Chain(drive + new Vector3(.04f, .28f, -.04f), mouth - normal * .1f, .025f);

            void Chain(Vector3 start, Vector3 end, float sag)
            {
                int count = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(start, end) / .12f), 5, 64);
                Vector3 At(float t) => Vector3.Lerp(start, end, t) + Vector3.down * Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI) * sag;
                for (int link = 0; link < count; link++)
                {
                    float t = (link + .5f) / count;
                    var p = At(t); var axis = (At(Mathf.Min(1, t + .01f)) - At(Mathf.Max(0, t - .01f))).normalized;
                    var u = Vector3.Cross(axis, Vector3.up).normalized; var v = Vector3.Cross(axis, u).normalized;
                    var radial = link % 2 == 0 ? u : v;
                    for (int i = 0; i < 12; i++)
                    {
                        Vector3 Ring(int j) => p + axis * (Mathf.Cos(j * Mathf.PI / 6) * .084f) + radial * (Mathf.Sin(j * Mathf.PI / 6) * .043f);
                        Tube(set[iron], Ring(i), Ring(i + 1), .011f, 6, false);
                    }
                }
            }
        }
    }
}
#endif
