#if UNITY_EDITOR
using System.Linq;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void FinishTrains()
        {
            var presenter = UnityEngine.Object.FindFirstObjectByType<SubwayTrainPresenter>();
            float floor = L.PlatformY + .05f - L.TrackY, roof = SubwayRules.CarHeight;
            var steelMat = Mat("FinishTrainSteel", new Color(.43f, .48f, .49f), .59f, .78f);
            var darkMat = Mat("FinishTrainRubber", new Color(.025f, .033f, .035f), .2f, .05f);
            var glassMat = Mat("FinishTrainDoorGlass", new Color(.25f, .39f, .43f, .34f), .93f);
            var orangeMat = Mat("FinishTrainOrangeSeats", new Color(.81f, .29f, .045f), .48f);
            var yellowMat = Mat("FinishTrainYellowSeats", new Color(.86f, .58f, .12f), .48f);
            for (int index = 0; index < presenter.cars.Length; index++)
            {
                Transform car = presenter.cars[index];
                foreach (var r in car.GetComponentsInChildren<MeshRenderer>())
                    if (r.name == "Underframe and roof" || r.name == "Seats" || r.name == "Trim and poles" || r.name == "Cab lamps" || r.name == "D bullet") r.enabled = false;
                var roofMesh = new PropMesh(); var ceiling = new PropMesh(); var metal = new PropMesh(); var rubber = new PropMesh(); var bodyRibs = new PropMesh();
                var orange = new PropMesh(); var yellow = new PropMesh(); var fittings = new PropMesh(); var underside = new PropMesh();
                for (int strip = 0; strip < 20; strip++)
                {
                    float x0 = -1.46f + strip * 2.92f / 20, x1 = -1.46f + (strip + 1) * 2.92f / 20;
                    float Y(float x) => roof + .015f + .16f * (1 - x * x / (1.46f * 1.46f));
                    roofMesh.Quad(V(x0, Y(x0), -7), V(x0, Y(x0), 7), V(x1, Y(x1), 7), V(x1, Y(x1), -7));
                    ceiling.Quad(V(x0, Y(x0) - .055f, -7), V(x1, Y(x1) - .055f, -7), V(x1, Y(x1) - .055f, 7), V(x0, Y(x0) - .055f, 7));
                    foreach (int end in new[] { -1, 1 })
                    {
                        Vector3 a = V(x0, roof, end * 7), b = V(x1, roof, end * 7), c = V(x1, Y(x1), end * 7), d = V(x0, Y(x0), end * 7);
                        roofMesh.Quad(a, b, c, d); roofMesh.Quad(d, c, b, a);
                    }
                }
                foreach (float z in new[] { -4f, 0, 4f })
                {
                    metal.SoftBox(V(0, roof + .195f, z), V(1.38f, .11f, 1.18f), .05f);
                    for (int fin = 0; fin < 9; fin++) underside.SoftBox(V(0, roof + .255f, z - .45f + fin * .11f), V(1.1f, .014f, .03f), .005f);
                }
                underside.SoftBox(V(0, floor - .35f, 0), V(2.76f, .5f, 13.55f), .055f);
                foreach (float bogie in new[] { -4.8f, 4.8f })
                {
                    underside.SoftBox(V(0, .62f, bogie), V(1.95f, .25f, 2.28f), .05f);
                    foreach (float offset in new[] { -.7f, .7f })
                    {
                        float z = bogie + offset; float wheelY = CivicRailTop + .36f;
                        fittings.Rod(V(-.86f, wheelY, z), V(.86f, wheelY, z), .085f, .085f, 12);
                        foreach (int side in new[] { -1, 1 })
                        {
                            fittings.Lathe(V(side * .60f, wheelY, z), new[] { P(0, 0), P(.38f, 0), P(.41f, .025f), P(.41f, .055f), P(.36f, .065f), P(.36f, .19f), P(.27f, .21f), P(0, .21f) }, 28, Quaternion.FromToRotation(Vector3.up, Vector3.right * side));
                            underside.SoftBox(V(side * .99f, .62f, z), V(.17f, .17f, .48f), .035f);
                            metal.Lathe(V(side * .99f, .67f, z), new[] { P(.055f, 0), P(.06f, .12f), P(.055f, .14f) }, 12);
                        }
                    }
                }
                // Window gaskets follow each original glazed bay; no opening is covered by a stripe.
                var windows = car.GetComponentsInChildren<MeshFilter>().First(f => f.name == "Windows").sharedMesh.vertices;
                for (int v = 0; v + 23 < windows.Length; v += 24)
                {
                    Vector3 lo = windows[v], hi = lo;
                    for (int j = 1; j < 24; j++) { lo = Vector3.Min(lo, windows[v + j]); hi = Vector3.Max(hi, windows[v + j]); }
                    float side = Mathf.Sign((lo.x + hi.x) * .5f), x = side * 1.521f;
                    foreach (float y in new[] { lo.y, hi.y }) rubber.SoftBox(V(x, y, (lo.z + hi.z) * .5f), V(.025f, .037f, hi.z - lo.z + .06f), .008f);
                    foreach (float z in new[] { lo.z, hi.z }) rubber.SoftBox(V(x, (lo.y + hi.y) * .5f, z), V(.025f, hi.y - lo.y, .037f), .008f);
                }
                float[] openings = { -4.4f, -1.6f, 1.6f, 4.4f };
                foreach (int side in new[] { -1, 1 })
                {
                    float last = -6.97f;
                    for (int segment = 0; segment <= openings.Length; segment++)
                    {
                        float end = segment < openings.Length ? openings[segment] - .68f : 6.97f;
                        if (end > last) for (int rib = 0; rib < 4; rib++)
                            bodyRibs.SoftBox(V(side * 1.522f, floor + .14f + rib * .145f, (last + end) * .5f), V(.018f, .025f, end - last), .005f);
                        if (segment < openings.Length) last = openings[segment] + .68f;
                    }
                    foreach (float z in openings)
                    {
                        if (side > 0) foreach (int edge in new[] { -1, 1 }) rubber.SoftBox(V(side * 1.47f, floor + .95f, z + edge * .69f), V(.08f, 1.9f, .07f), .012f);
                        metal.SoftBox(V(side * 1.39f, floor + .015f, z), V(.18f, .025f, 1.3f), .006f);
                    }
                    float[] starts = { -6.7f, -3.5f, -.7f, 2.5f, 5.3f }, ends = { -5.3f, -2.5f, .7f, 3.5f, 6.7f };
                    int seatIndex = 0;
                    for (int range = 0; range < starts.Length; range++)
                    {
                        int count = Mathf.FloorToInt((ends[range] - starts[range]) / .5f); float pitch = (ends[range] - starts[range]) / count;
                        for (int seat = 0; seat < count; seat++)
                        {
                            float z = starts[range] + (seat + .5f) * pitch; var plastic = seatIndex++ % 3 == 0 ? yellow : orange;
                            plastic.SoftBox(V(side * 1.13f, floor + .45f, z), V(.53f, .11f, pitch - .035f), .05f);
                            plastic.SoftBox(V(side * 1.36f, floor + .76f, z), V(.105f, .61f, pitch - .035f), .047f, Quaternion.Euler(0, 0, -side * 8));
                            metal.Rod(V(side * 1.25f, floor + .04f, z), V(side * 1.25f, floor + .39f, z), .028f, .028f, 10);
                            rubber.SoftBox(V(side * 1.25f, floor + .024f, z), V(.22f, .025f, .19f), .012f);
                        }
                    }
                }
                for (float z = -6; z < 7; z += 2.1f)
                {
                    metal.Rod(V(0, floor + .03f, z), V(0, roof - .31f, z), .023f, .023f, 14);
                    foreach (float y in new[] { floor + .045f, roof - .33f }) metal.Lathe(V(0, y, z), new[] { P(.055f, 0), P(.055f, .02f), P(.026f, .03f) }, 12);
                }
                foreach (int side in new[] { -1, 1 }) metal.Rod(V(side * .72f, roof - .34f, -6.4f), V(side * .72f, roof - .34f, 6.4f), .018f, .018f, 12);
                Emit("FP_Train_curved_roof", roofMesh, steelMat, true, car, true);
                Emit("FP_Train_curved_interior_ceiling", ceiling, Mat("FinishTrainCeiling", new Color(.64f, .68f, .64f), .29f), true, car, true);
                Emit("FP_Train_roof_hatches_seat_mounts_and_smooth_poles", metal, steelMat, true, car, true);
                Emit("FP_Train_underframe_and_bogies", underside, Mat("FinishTrainUnderframe", new Color(.06f, .075f, .08f), .32f, .6f), true, car, true);
                Emit("FP_Train_axles_and_horizontal_wheels", fittings, Mat("FinishTrainWheels", new Color(.14f, .17f, .18f), .5f, .82f), true, car, true);
                Emit("FP_Train_window_gaskets_and_door_jambs", rubber, darkMat, true, car, true);
                Emit("FP_Train_stainless_body_fluting", bodyRibs, steelMat, true, car, true);
                Emit("FP_Train_individual_orange_seats", orange, orangeMat, true, car, true);
                Emit("FP_Train_individual_yellow_seats", yellow, yellowMat, true, car, true);
                FinishTrainEnds(car, index % 3 == 0, index % 3 == 2, floor, steelMat, darkMat);
                FinishTrainLabel(car, (6810 + index).ToString(), V(-1.53f, floor + .84f, -5.8f), Vector3.left, .022f, new Color(.12f, .14f, .15f));
            }
            foreach (var leaf in presenter.doorLeaves)
            {
                leaf.GetComponentsInChildren<MeshRenderer>().First(r => r.name == "Leaf").enabled = false;
                var panel = new PropMesh(); var gasket = new PropMesh(); var glass = new PropMesh(); var handle = new PropMesh();
                panel.SoftBox(V(0, floor + .39f, 0), V(.065f, .78f, .625f), .015f);
                panel.SoftBox(V(0, 2.95f, 0), V(.065f, .2f, .625f), .012f);
                foreach (int side in new[] { -1, 1 }) panel.SoftBox(V(0, 2.29f, side * .286f), V(.065f, 1.23f, .053f), .008f);
                glass.SoftBox(V(0, 2.33f, 0), V(.018f, .99f, .5f), .018f);
                foreach (float y in new[] { 1.823f, 2.837f }) gasket.SoftBox(V(0, y, 0), V(.072f, .026f, .526f), .006f);
                foreach (int side in new[] { -1, 1 }) gasket.SoftBox(V(0, 2.33f, side * .258f), V(.072f, 1.03f, .025f), .006f);
                foreach (int x in new[] { -1, 1 }) handle.Rod(V(x * .043f, 1.5f, .22f), V(x * .043f, 1.73f, .22f), .008f, .008f, 8);
                for (int vent = 0; vent < 5; vent++) gasket.SoftBox(V(.034f, floor + .11f + vent * .04f, 0), V(.005f, .009f, .38f), .003f);
                Emit("FP_Train_Door_stainless_panels_and_stiles", panel, steelMat, true, leaf, true);
                Emit("FP_Train_Door_glazed_window", glass, glassMat, false, leaf, true);
                Emit("FP_Train_Door_rubber_window_seals_and_vents", gasket, darkMat, true, leaf, true);
                Emit("FP_Train_Door_recessed_handles", handle, steelMat, true, leaf, true);
            }
            report.Add("Six D-train cars: curved roofs and vents, correct wheel axes and bogies, window gaskets/fluted steel, 96 individual seats and smooth poles; all 48 original sliding leaves receive framed glazed doors without changing presenter references.");
        }

        static void FinishTrainEnds(Transform car, bool leading, bool trailing, float floor, Material steelMat, Material darkMat)
        {
            foreach (int end in new[] { -1, 1 })
            {
                bool cab = end > 0 ? leading : trailing;
                var steel = new PropMesh(); var rubber = new PropMesh(); var glass = new PropMesh(); var lamps = new PropMesh(); var route = new PropMesh();
                Vector3 n = Vector3.forward * end; string key = "FP_Train_" + (cab ? "Cab" : "Gangway") + (end > 0 ? "Front" : "Rear");
                if (cab)
                {
                    Vector3 c = V(-.6f, floor + 1.7f, end * 7.026f);
                    FinishFrame(rubber, c, n, 1.01f, 1.01f, .055f);
                    glass.SoftBox(c + n * .003f, V(.91f, .91f, .025f), .035f);
                    Vector3 destination = V(.75f, floor + 1.75f, end * 7.027f);
                    rubber.SoftBox(destination, V(.78f, .28f, .035f), .025f);
                    steel.Rod(c + V(-.32f, -.38f, end * .025f), c + V(.23f, -.17f, end * .025f), .009f, .009f, 8);
                    steel.SoftBox(V(.02f, floor + .88f, end * 7.025f), V(.59f, 1.61f, .045f), .04f);
                    rubber.SoftBox(V(.02f, floor + 1.24f, end * 7.052f), V(.37f, .49f, .014f), .03f);
                    steel.Rod(V(.22f, floor + .58f, end * 7.07f), V(.22f, floor + .78f, end * 7.07f), .009f, .009f, 8);
                    Quaternion face = Quaternion.FromToRotation(Vector3.up, n);
                    foreach (float x in new[] { -1.05f, 1.05f })
                    {
                        Vector3 lamp = V(x, floor + .5f, end * 7.012f);
                        steel.Lathe(lamp, new[] { P(.105f, 0), P(.14f, .005f), P(.14f, .036f), P(.109f, .055f) }, 40, face);
                        lamps.Lathe(lamp + n * .057f, new[] { P(0, 0), P(.108f, 0), P(.108f, .012f), P(0, .012f) }, 40, face);
                    }
                    route.Lathe(V(.75f, floor + 2.35f, end * 7.024f), new[] { P(0, 0), P(.22f, 0), P(.22f, .018f), P(0, .018f) }, 48, face);
                    FinishTrainLabel(car, end > 0 ? "NORWOOD" : "CONEY IS", destination + n * .025f, n, .0085f, new Color(1, .71f, .19f));
                }
                else
                {
                    rubber.SoftBox(V(0, floor + 1.13f, end * 7.2f), V(1.2f, 2.15f, .39f), .045f);
                    for (int rib = 0; rib < 9; rib++)
                        FinishFrame(steel, V(0, floor + 1.13f, end * (7.025f + rib * .044f)), n, 1.26f, 2.21f, .023f);
                }
                Emit(key + "steel_fittings", steel, steelMat, true, car, true); Emit(key + "rubber_surrounds", rubber, darkMat, true, car, true);
                Emit(key + "cab_glazing", glass, Mat("FinishTrainCabGlass", new Color(.055f, .115f, .14f), .88f, .28f), true, car, true);
                Emit(key + "round_head_and_tail_lamps", lamps, Original(end > 0 ? "TrainHeadlamp" : "TrainTailLamp"), false, car, true);
                Emit(key + "round_route_bullet", route, Mat("FinishTrainRouteOrange", new Color(1, .39f, .045f), .35f, 0, new Color(.4f, .09f, .005f)), false, car, true);
            }
        }

        static void FinishTrainLabel(Transform car, string text, Vector3 position, Vector3 normal, float size, Color color)
        {
            var go = new GameObject("FP_Train_label_" + text); go.transform.SetParent(car, false); go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.LookRotation(-normal);
            var label = go.AddComponent<TextMesh>(); label.text = text; label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 64; label.characterSize = size; label.anchor = TextAnchor.MiddleCenter; label.alignment = TextAlignment.Center; label.color = color;
            var renderer = go.GetComponent<MeshRenderer>(); renderer.sharedMaterial = Original("SignText"); renderer.shadowCastingMode = ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(go, 0);
        }
    }
}
#endif
