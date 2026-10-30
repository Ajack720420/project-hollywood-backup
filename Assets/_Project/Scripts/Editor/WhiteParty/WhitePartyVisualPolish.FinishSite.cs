#if UNITY_EDITOR
using UnityEngine;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void FinishSiteOffice()
        {
            Replace("Site trailer", "Plans table", "Trailer roof snow");
            var shell = new PropMesh(); var ribs = new PropMesh(); var trim = new PropMesh(); var glass = new PropMesh(); var dark = new PropMesh(); var snow = new PropMesh();
            shell.SoftBox(V(-26, .23f, -60.5f), V(10, .3f, 4), .025f);
            shell.SoftBox(V(-26, 3.06f, -60.5f), V(10.2f, .12f, 4.2f), .04f);
            // Exterior panels are cut around glazed bays and the original north doorway.
            foreach (float z in new[] { -62.44f, -58.56f })
            {
                bool front = z > -60;
                for (int panel = 0; panel < 60; panel++)
                {
                    float x = -30.917f + panel * (10f / 60), width = 10f / 60;
                    bool entrance = front && x > -25.6f && x < -24.2f;
                    bool window = (x > -30.1f && x < -28.1f) || (!front && x > -24.2f && x < -22.2f);
                    float lo = entrance ? 2.4f : .38f;
                    if (window)
                    {
                        shell.SoftBox(V(x, (.38f + 1.3f) * .5f, z), V(width + .003f, .92f, .12f), .006f);
                        shell.SoftBox(V(x, (2.35f + 3) * .5f, z), V(width + .003f, .65f, .12f), .006f);
                    }
                    else shell.SoftBox(V(x, (lo + 3) * .5f, z), V(width + .003f, 3 - lo, .12f), .006f);
                    if (!entrance && !window) ribs.SoftBox(V(x, 1.69f, z + (front ? .072f : -.072f)), V(.018f, 2.58f, .025f), .006f);
                }
                foreach (float x in front ? new[] { -29.1f } : new[] { -29.1f, -23.2f })
                {
                    Vector3 n = front ? Vector3.forward : Vector3.back; Vector3 c = V(x, 1.825f, z) + n * .07f;
                    FinishFrame(trim, c, n, 2.08f, 1.12f, .065f);
                    glass.SoftBox(c - n * .026f, V(1.95f, 1, .025f), .006f);
                    trim.SoftBox(c, V(.045f, 1.02f, .07f), .008f);
                    trim.SoftBox(c + n * .035f - Vector3.up * .54f, V(2.19f, .07f, .19f), .012f);
                }
            }
            foreach (float x in new[] { -30.94f, -21.06f })
            {
                shell.SoftBox(V(x, 1.69f, -60.5f), V(.12f, 2.62f, 3.88f), .015f);
                for (int i = 0; i < 22; i++) ribs.SoftBox(V(x + (x < -26 ? -.073f : .073f), 1.69f, -62.32f + i * .173f), V(.025f, 2.58f, .018f), .006f);
            }
            foreach (float x in new[] { -31f, -21f }) foreach (float z in new[] { -62.5f, -58.5f }) trim.SoftBox(V(x, 1.7f, z), V(.1f, 2.65f, .1f), .012f);
            foreach (float z in new[] { -62.56f, -58.44f }) trim.SoftBox(V(-26, .45f, z), V(10.05f, .15f, .07f), .012f);
            foreach (float x in new[] { -25.61f, -24.19f }) trim.SoftBox(V(x, 1.4f, -58.475f), V(.08f, 2.04f, .11f), .01f);
            trim.SoftBox(V(-24.9f, 2.43f, -58.46f), V(1.52f, .08f, .13f), .01f);
            // Drainage, folded fascia and supports keep the long rectangular roof from reading as a slab.
            trim.Rod(V(-30.97f, 2.92f, -58.36f), V(-21.02f, 2.92f, -58.36f), .045f, .045f, 12);
            trim.Tube(new[] { V(-21.1f, 2.92f, -58.36f), V(-21.02f, 2.73f, -58.4f), V(-21.02f, .5f, -58.4f), V(-20.88f, .35f, -58.3f) }, new[] { .035f, .035f, .035f, .035f }, 10);
            foreach (float x in new[] { -29.8f, -22.2f }) foreach (float z in new[] { -61.9f, -59.1f }) dark.SoftBox(V(x, .06f, z), V(.45f, .14f, .45f), .015f);
            snow.SoftBox(V(-26, 3.19f, -60.5f), V(10, .14f, 4), .065f);
            Emit("FP_SiteOffice_panelled_shell", shell, Mat("FinishTrailerPaint", new Color(.56f, .61f, .59f), .28f, .25f));
            Emit("FP_SiteOffice_corrugated_ribs", ribs, Mat("FinishTrailerRibs", new Color(.64f, .68f, .65f), .3f, .3f));
            Emit("FP_SiteOffice_window_door_and_gutter_fittings", trim, Mat("FinishTrailerTrim", new Color(.15f, .22f, .23f), .46f, .6f));
            Emit("FP_SiteOffice_glazed_window_bays", glass, Mat("FinishTrailerGlass", new Color(.08f, .16f, .18f, .55f), .88f), false);
            Emit("FP_SiteOffice_levelling_feet", dark, Original("Iron")); Emit("FP_SiteOffice_fitted_roof_snow", snow, Original("Snow"));

            var timber = new PropMesh(); var frame = new PropMesh(); var blue = new PropMesh(); var plans = new PropMesh(); var ink = new PropMesh();
            timber.SoftBox(V(-29.65f, 1.235f, -61.75f), V(2.1f, .09f, .9f), .025f);
            foreach (float x in new[] { -30.5f, -28.8f }) foreach (float z in new[] { -62.06f, -61.44f }) frame.SoftBox(V(x, .81f, z), V(.05f, .85f, .05f), .006f);
            foreach (float x in new[] { -30.5f, -28.8f }) frame.Rod(V(x, .5f, -62.06f), V(x, 1.1f, -61.44f), .012f, .012f, 8);
            blue.SoftBox(V(-29.75f, 1.284f, -61.74f), V(1.05f, .004f, .69f), .002f);
            for (int line = 0; line < 10; line++) plans.SoftBox(V(-30.19f + line * .1f, 1.289f, -61.74f), V(.0015f, .001f, .63f), 0);
            for (int line = 0; line < 7; line++) plans.SoftBox(V(-29.75f, 1.289f, -62.04f + line * .1f), V(.98f, .001f, .0015f), 0);
            foreach (Vector3 c in new[] { V(-29.9f, 1.292f, -61.82f), V(-29.56f, 1.292f, -61.7f) })
            {
                foreach (int side in new[] { -1, 1 })
                {
                    plans.SoftBox(c + V(side * .12f, 0, 0), V(.008f, .001f, .28f), 0);
                    plans.SoftBox(c + V(0, 0, side * .14f), V(.24f, .001f, .008f), 0);
                }
            }
            plans.Lathe(V(-28.95f, 1.33f, -62.04f), new[] { P(.043f, 0), P(.043f, .55f), P(.025f, .55f), P(.025f, 0) }, 16, Quaternion.Euler(90, 0, 0));
            ink.SoftBox(V(-28.97f, 1.29f, -61.55f), V(.29f, .012f, .36f), .012f);
            plans.SoftBox(V(-28.97f, 1.3f, -61.55f), V(.25f, .005f, .31f), .003f);
            frame.Rod(V(-28.77f, 1.29f, -61.75f), V(-28.8f, 1.29f, -61.56f), .006f, .006f, 7);
            Emit("FP_SiteOffice_supported_plans_table", timber, Original("Teak")); Emit("FP_SiteOffice_table_steelwork_and_pencil", frame, Original("Steel"));
            Emit("FP_SiteOffice_blueprint_sheets", blue, Mat("FinishBlueprint", new Color(.045f, .22f, .36f), .15f));
            Emit("FP_SiteOffice_plan_grid_and_rolls", plans, Original("Cream")); Emit("FP_SiteOffice_clipboard", ink, Original("Black"));
            report.Add("Construction office: corrugated cladding, framed glazed bays, fitted snow, gutters and downpipe, supported drafting table with a blueprint, plan roll and clipboard; original entrance retained.");
        }
    }
}
#endif
