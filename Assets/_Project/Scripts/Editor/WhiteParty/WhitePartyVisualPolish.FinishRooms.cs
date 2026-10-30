#if UNITY_EDITOR
using System;
using System.Linq;
using ProjectHollywood.Interaction;
using UnityEditor;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void FinishFrame(PropMesh frame, Vector3 c, Vector3 normal, float width, float height, float rail = .065f)
        {
            Quaternion q = Quaternion.LookRotation(normal); Vector3 right = q * Vector3.right;
            foreach (int side in new[] { -1, 1 })
            {
                float bevel = Mathf.Min(.012f, rail * .22f);
                frame.SoftBox(c + right * (side * (width - rail) * .5f), V(rail, height, .055f), bevel, q);
                frame.SoftBox(c + Vector3.up * (side * (height - rail) * .5f), V(width - rail * 2, rail, .055f), bevel, q);
            }
        }

        static void FinishCabinetsAndArt()
        {
            Replace("Safe", "Framed contract", "Sign text: 360 DEAL — FRAMED —", "Portrait frame", "Portrait", "Sign text: DIDDY", "Wardrobe of white suits", "Coat check closet");
            float g = L.TownhouseGround;
            var steel = new PropMesh(); var door = new PropMesh(); var hardware = new PropMesh(); var black = new PropMesh();
            steel.SoftBox(V(39.8f, g + .65f, 19.86f), V(.98f, 1.3f, .86f), .055f);
            black.SoftBox(V(39.8f, g + .66f, 19.414f), V(.88f, 1.16f, .025f), .045f);
            door.SoftBox(V(39.8f, g + .66f, 19.388f), V(.8f, 1.08f, .065f), .045f);
            foreach (float y in new[] { .28f, 1.02f }) hardware.Rod(V(40.225f, g + y - .08f, 19.395f), V(40.225f, g + y + .08f, 19.395f), .032f, .032f, 14);
            hardware.Lathe(V(39.64f, g + .8f, 19.345f), new[] { P(.08f, 0), P(.08f, .023f), P(.063f, .033f), P(0, .033f) }, 24, Quaternion.Euler(-90, 0, 0));
            black.Ring(V(39.64f, g + .8f, 19.309f), Vector3.back, .055f, .004f, 24, 5);
            for (int mark = 0; mark < 20; mark++)
            {
                float a = mark * Mathf.PI / 10;
                hardware.Rod(V(39.64f + Mathf.Cos(a) * .043f, g + .8f + Mathf.Sin(a) * .043f, 19.305f), V(39.64f + Mathf.Cos(a) * .051f, g + .8f + Mathf.Sin(a) * .051f, 19.305f), .0015f, .0015f, 4);
            }
            hardware.Rod(V(39.96f, g + .45f, 19.32f), V(39.96f, g + .73f, 19.32f), .016f, .016f, 10);
            foreach (float y in new[] { .45f, .73f }) hardware.Rod(V(39.96f, g + y, 19.32f), V(39.96f, g + y, 19.365f), .012f, .012f, 8);
            Emit("FP_Study_beveled_safe_body", steel, Mat("FinishSafeBody", new Color(.065f, .095f, .105f), .45f, .65f));
            Emit("FP_Study_recessed_safe_door", door, Mat("FinishSafeDoor", new Color(.15f, .2f, .21f), .55f, .68f));
            Emit("FP_Study_safe_gasket_and_dial", black, Original("Black")); Emit("FP_Study_safe_hinges_handle_and_dial", hardware, Original("Brass"));

            var frames = new PropMesh(); var matboard = new PropMesh(); var picture = new PropMesh(); var contract = new PropMesh(); var ink = new PropMesh();
            Vector3 c = V(38.755f, g + 3.6f, 21.2f), normal = Vector3.left, right = Vector3.forward;
            FinishFrame(frames, c, normal, 2.4f, 2, .08f);
            matboard.SoftBox(c - normal * .025f, V(.025f, 1.86f, 2.26f), .005f);
            Vector3 art = c + normal * .009f;
            picture.Quad(art - right * 1.02f - Vector3.up * .79f, art + right * 1.02f - Vector3.up * .79f,
                art + right * 1.02f + Vector3.up * .79f, art - right * 1.02f + Vector3.up * .79f);
            var painting = Mat("FinishGallerySkyline", Color.white, .22f);
            painting.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/PropModels/Textures/MansionArt_Skyline.png")); EditorUtility.SetDirty(painting);
            Vector3 document = V(42.7f, g + 2.15f, 20.37f);
            FinishFrame(frames, document, Vector3.back, 1.4f, .9f, .045f);
            contract.SoftBox(document + V(0, 0, .012f), V(1.29f, .79f, .012f), .003f);
            for (int line = 0; line < 6; line++) ink.SoftBox(document + V(-.08f, -.035f - line * .043f, -.009f), V(.85f - (line % 3) * .1f, .004f, .002f), 0);
            Emit("FP_Gallery_moulded_art_and_document_frames", frames, Original("Brass")); Emit("FP_Gallery_linen_matboard", matboard, Original("Cream"));
            Emit("FP_Gallery_existing_skyline_canvas", picture, painting); Emit("FP_Study_framed_contract_paper", contract, Original("Cream"));
            Emit("FP_Study_document_printing", ink, Mat("FinishDocumentInk", new Color(.24f, .2f, .16f), .2f), false);
            Sign("360 DEAL", document + V(0, .27f, -.035f), Vector3.back, .018f, new Color(.24f, .2f, .16f));
            Sign("EXECUTED COPY", document + V(0, -.31f, -.035f), Vector3.back, .0065f, new Color(.24f, .2f, .16f));
            Sign("UPTOWN / AFTER DARK", V(38.71f, g + 2.51f, 21.2f), Vector3.left, .014f, new Color(.48f, .35f, .15f));
            foreach (var spot in UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None))
            {
                string name = spot.name.Replace('_', ' ');
                if (name.IndexOf("wardrobe of white suits", StringComparison.OrdinalIgnoreCase) >= 0) FinishWardrobe(spot.transform, false);
                if (name.IndexOf("Cloakroom", StringComparison.OrdinalIgnoreCase) >= 0) FinishWardrobe(spot.transform, true);
            }
            report.Add("Study and suites: framed skyline artwork using the existing art collection, a detailed dial safe and contract, fitted wardrobe/coat-check joinery with hanging garments and hardware.");
        }

        static void FinishWardrobe(Transform t, bool coats)
        {
            float w = coats ? 1.6f : 1.4f, h = coats ? 2.4f : 2.3f;
            var carcass = new PropMesh(); var fronts = new PropMesh(); var trim = new PropMesh(); var clothes = new PropMesh(); var lapels = new PropMesh();
            LevelBox(carcass, t, V(0, h * .5f, -.4f), V(w, h, .055f));
            foreach (int side in new[] { -1, 1 }) LevelBox(carcass, t, V(side * (w * .5f - .035f), h * .5f, -.015f), V(.07f, h, .81f));
            foreach (float y in new[] { .06f, .32f, h - .05f }) LevelBox(carcass, t, V(0, y, -.015f), V(w, .075f, .81f));
            LevelBox(carcass, t, V(-.025f, h * .5f, -.015f), V(.045f, h, .81f));
            // One closed fielded leaf and an open display bay make the wardrobe legible as furniture.
            LevelBox(fronts, t, V(-w * .25f - .01f, h * .5f, .417f), V(w * .5f - .1f, h - .17f, .045f), .025f);
            foreach (float y in new[] { .3f, h - .29f }) LevelBox(trim, t, V(-w * .25f - .01f, y, .445f), V(w * .5f - .22f, .013f, .012f), .004f);
            foreach (float x in new[] { -w * .5f + .11f, -.13f }) LevelBox(trim, t, V(x, h * .5f, .445f), V(.013f, h - .58f, .012f), .004f);
            trim.Rod(LevelAt(t, -.13f, h * .45f, .48f), LevelAt(t, -.13f, h * .57f, .48f), .008f, .008f, 8);
            trim.Rod(LevelAt(t, w * .25f, h - .31f, -.28f), LevelAt(t, w * .25f, h - .31f, .29f), .013f, .013f, 10);
            for (int garment = 0; garment < 3; garment++)
            {
                float x = w * .25f, z = -.2f + garment * .22f, y = h - .4f;
                Vector3 A(float dx, float dy, float dz) => LevelAt(t, x + dx, y + dy, z + dz);
                trim.Rod(A(-.2f, -.14f, 0), A(0, -.03f, 0), .006f, .006f, 6); trim.Rod(A(0, -.03f, 0), A(.2f, -.14f, 0), .006f, .006f, 6);
                trim.Rod(A(-.2f, -.14f, 0), A(.2f, -.14f, 0), .006f, .006f, 6);
                LevelBox(clothes, t, V(x, y - .62f, z), V(.34f, coats ? .95f : .76f, .11f), .045f);
                clothes.Ellipsoid(A(0, -.24f, 0), V(.22f, .085f, .075f), 7, 12, t.rotation);
                foreach (int side in new[] { -1, 1 }) clothes.Rod(A(side * .18f, -.24f, 0), A(side * .26f, -.72f, -.015f), .07f, .045f, 10);
                lapels.Triangle(A(-.02f, -.18f, .063f), A(-.13f, -.3f, .063f), A(-.025f, -.55f, .063f), true);
                lapels.Triangle(A(.02f, -.18f, .063f), A(.025f, -.55f, .063f), A(.13f, -.3f, .063f), true);
                for (int button = 0; button < 3; button++) trim.Ellipsoid(A(.03f, -.55f - button * .09f, .066f), V(.009f, .009f, .004f), 4, 6, t.rotation);
            }
            string key = coats ? "FP_CoatCheck_" : "FP_SuiteWardrobe_";
            Emit(key + "fitted_carcass_and_shelves", carcass, Mat("FinishWardrobeOak", new Color(.24f, .15f, .09f), .32f, 0, null, Original("Teak")));
            Emit(key + "fielded_door", fronts, coats ? Original("Teak") : Mat("FinishWardrobeIvory", new Color(.72f, .69f, .59f), .38f));
            Emit(key + "hangers_and_hardware", trim, Original("Brass"));
            Emit(key + "tailored_hanging_garments", clothes, coats ? Mat("FinishCoats", new Color(.1f, .14f, .15f), .19f) : Mat("FinishSuits", new Color(.85f, .83f, .72f), .22f));
            Emit(key + "folded_lapels", lapels, coats ? Mat("FinishCoatLapels", new Color(.18f, .22f, .23f), .2f) : Original("Cream"));
        }

        static void FinishWallPanels()
        {
            var raised = new PropMesh(); var gilding = new PropMesh(); int count = 0;
            foreach (var source in sources.Where(r => r.name == "Wall linings" || (r.name == "Interior walls" && ScenePath(r.transform).Contains("07 Diddy's townhouse"))))
            {
                Mesh mesh = source.GetComponent<MeshFilter>().sharedMesh; var vertices = mesh.vertices; var normals = mesh.normals;
                for (int i = 0; i + 3 < vertices.Length; i += 4)
                {
                    Vector3 normal = source.transform.TransformDirection(normals[i]); if (Mathf.Abs(normal.y) > .1f) continue;
                    Vector3 a = source.transform.TransformPoint(vertices[i]), b = a;
                    for (int j = 1; j < 4; j++) { Vector3 p = source.transform.TransformPoint(vertices[i + j]); a = Vector3.Min(a, p); b = Vector3.Max(b, p); }
                    Vector3 c = (a + b) * .5f;
                    if ((source.name == "Wall linings" && Vector3.Dot(V(35 - c.x, 0, 22 - c.z), normal) <= 0) || b.y - a.y < 1.5f) continue;
                    if (Mathf.Min(Mathf.Abs(a.y - L.TownhouseGround), Mathf.Abs(a.y - L.TownhouseUpper)) > .12f) continue;
                    Vector3 right = Vector3.Cross(Vector3.up, normal); float width = Mathf.Max(b.x - a.x, b.z - a.z);
                    if (width < .6f) continue;
                    int panels = Mathf.Max(1, Mathf.FloorToInt(width / 1.15f)); float pitch = width / panels;
                    for (int panel = 0; panel < panels; panel++)
                    {
                        Vector3 centre = V(c.x, a.y + .55f, c.z) + right * ((panel + .5f) * pitch - width * .5f) + normal * .026f;
                        FinishFrame(raised, centre, normal, pitch - .16f, .63f, .025f);
                        FinishFrame(gilding, centre + normal * .013f, normal, pitch - .22f, .57f, .006f); count++;
                    }
                }
            }
            Emit("FP_Townhouse_raised_wainscot_frames", raised, Mat("FinishWainscot", new Color(.69f, .66f, .57f), .32f));
            Emit("FP_Townhouse_fine_panel_gilding", gilding, Mat("FinishPanelGilt", new Color(.43f, .31f, .12f), .46f, .6f));
            report.Add($"Townhouse architecture: {count} raised wainscot panels fitted to full-height lining spans, preserving every original opening.");
        }
    }
}
#endif
