#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Interaction;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        // The original builder placed this sofa before adding the mixing desk, leaving it inside the desk.
        // Move the complete authored furniture root so its collision follows its visible seating.
        internal static bool FinishStudioSeating()
        {
            var townhouse = GameObject.Find("07 Diddy's townhouse"); if (!townhouse) return false;
            foreach (var t in townhouse.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("sofa —", StringComparison.Ordinal) &&
                    Vector3.Distance(t.position, V(44, L.TownhouseUpper, 14.6f)) < .03f)
                { t.SetPositionAndRotation(V(43, L.TownhouseUpper, 18.9f), Quaternion.Euler(0, 180, 0)); return true; }
            return false;
        }

        static void FinishEntertainment()
        {
            FinishPoolTable(); FinishStudio(); FinishBanquettes(); FinishDisco();
        }

        static void FinishPoolTable()
        {
            Replace("Pool table");
            var wood = new PropMesh(); var ivory = new PropMesh(); var felt = new PropMesh(); var pockets = new PropMesh(); var metal = new PropMesh();
            Vector3 p = V(32.9f, L.TownhouseUpper, 18.25f);
            wood.SoftBox(p + Vector3.up * .63f, V(2.48f, .33f, 1.38f), .045f);
            foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
            {
                wood.Lathe(p + V(x * .94f, .03f, z * .46f), new[] { P(.12f, 0), P(.12f, .07f), P(.075f, .13f), P(.07f, .32f), P(.13f, .41f), P(.12f, .58f) }, 16);
                metal.Ring(p + V(x * .94f, .13f, z * .46f), Vector3.up, .077f, .008f, 16, 5);
            }
            foreach (int side in new[] { -1, 1 })
            {
                foreach (float x in new[] { -.65f, .65f }) wood.SoftBox(p + V(x, .85f, side * .66f), V(1.06f, .12f, .18f), .028f);
                wood.SoftBox(p + V(side * 1.23f, .85f, 0), V(.18f, .12f, 1.02f), .028f);
                foreach (float x in new[] { -.84f, -.43f, .43f, .84f }) ivory.SoftBox(p + V(x, .913f, side * .66f), V(.018f, .006f, .026f), .005f, Quaternion.Euler(0, 45, 0));
            }
            var holes = new[] { new Vector2(-1.1f, -.54f), new Vector2(0, -.56f), new Vector2(1.1f, -.54f),
                new Vector2(-1.1f, .54f), new Vector2(0, .56f), new Vector2(1.1f, .54f) };
            for (int x = 0; x < 48; x++) for (int z = 0; z < 24; z++)
            {
                float x0 = Mathf.Lerp(-1.13f, 1.13f, x / 48f), x1 = Mathf.Lerp(-1.13f, 1.13f, (x + 1) / 48f);
                float z0 = Mathf.Lerp(-.57f, .57f, z / 24f), z1 = Mathf.Lerp(-.57f, .57f, (z + 1) / 24f);
                var c = new Vector2((x0 + x1) * .5f, (z0 + z1) * .5f);
                if (holes.Any(h => Vector2.Distance(h, c) < .085f)) continue;
                felt.Quad(p + V(x0, .847f, z0), p + V(x0, .847f, z1), p + V(x1, .847f, z1), p + V(x1, .847f, z0));
            }
            foreach (var h in holes)
            {
                pockets.Lathe(p + V(h.x, .72f, h.y), new[] { P(.05f, 0), P(.075f, .03f), P(.091f, .125f), P(.105f, .13f), P(.087f, .11f), P(.06f, .015f) }, 18);
                metal.Ring(p + V(h.x, .858f, h.y), Vector3.up, .095f, .008f, 18, 5);
            }
            var white = new PropMesh(); var black = new PropMesh(); var amber = new PropMesh(); var red = new PropMesh(); var blue = new PropMesh();
            white.Ellipsoid(p + V(-.69f, .879f, -.12f), Vector3.one * .03f, 8, 14);
            var balls = new[] { amber, blue, red, red, black, blue, amber, red, amber, blue };
            int b = 0;
            for (int row = 0; row < 4; row++) for (int col = 0; col <= row; col++)
                balls[b++].Ellipsoid(p + V(.38f + row * .053f, .879f, -.12f + (col - row * .5f) * .062f), Vector3.one * .03f, 8, 14);
            var cue = new PropMesh(); cue.Rod(p + V(-.7f, .935f, .67f), p + V(.75f, .935f, .59f), .009f, .004f, 8);
            Emit("FP_PoolTable_turned_timber_and_cushioned_rails", wood, Mat("FinishPoolWalnut", new Color(.29f, .16f, .085f), .36f, 0, null, Original("Teak")));
            Emit("FP_PoolTable_recessed_petrol_felt", felt, Mat("FinishPoolFelt", new Color(.045f, .22f, .19f), .16f));
            Emit("FP_PoolTable_six_open_pockets", pockets, Mat("FinishPoolLeather", new Color(.035f, .027f, .022f), .24f));
            Emit("FP_PoolTable_inlays", ivory, Original("Cream")); Emit("FP_PoolTable_pocket_ferrules", metal, Original("Brass"));
            Emit("FP_PoolTable_cue_ball", white, Mat("FinishBallIvory", new Color(.9f, .88f, .75f), .85f));
            Emit("FP_PoolTable_eight_ball", black, Mat("FinishBallBlack", new Color(.025f, .03f, .035f), .85f));
            Emit("FP_PoolTable_amber_balls", amber, Mat("FinishBallAmber", new Color(.82f, .5f, .045f), .85f));
            Emit("FP_PoolTable_red_balls", red, Mat("FinishBallRed", new Color(.66f, .07f, .055f), .85f));
            Emit("FP_PoolTable_blue_balls", blue, Mat("FinishBallBlue", new Color(.045f, .14f, .47f), .85f)); Emit("FP_PoolTable_tapered_cue", cue, Original("Teak"));
            report.Add("VIP pool table: shaped timber apron and turned legs, recessed felt with six cut openings, leather pockets, rail inlays, coloured balls and a tapered cue.");
        }

        static void FinishStudio()
        {
            Replace("Mixing desk", "Faders", "Vocal booth", "Platinum plaques");
            var body = new PropMesh(); var walnut = new PropMesh(); var knobs = new PropMesh(); var white = new PropMesh(); var meters = new PropMesh(); var screens = new PropMesh();
            float u = L.TownhouseUpper; Quaternion slope = Quaternion.Euler(13, 0, 0); Vector3 top = V(42.5f, u + 1.03f, 14.7f);
            Vector3 A(float x, float y, float z) => top + slope * V(x, y, z);
            foreach (float x in new[] { 40.72f, 44.28f }) body.SoftBox(V(x, u + .46f, 14.7f), V(.2f, .9f, 1.12f), .03f);
            body.SoftBox(top, V(3.76f, .085f, 1.32f), .025f, slope);
            foreach (float x in new[] { -1.94f, 1.94f }) walnut.SoftBox(A(x, 0, 0), V(.12f, .15f, 1.4f), .035f, slope);
            for (int channel = 0; channel < 18; channel++)
            {
                float x = -1.73f + channel * .145f;
                body.SoftBox(A(x, .05f, .2f), V(.008f, .006f, .74f), .002f, slope);
                knobs.SoftBox(A(x, .056f, .25f), V(.025f, .009f, .33f), .004f, slope);
                white.SoftBox(A(x, .073f, .16f + channel % 4 * .035f), V(.075f, .025f, .055f), .008f, slope);
                for (int row = 0; row < 4; row++)
                {
                    Vector3 p = A(x, .075f, -.04f - row * .115f);
                    knobs.Lathe(p, new[] { P(.026f, 0), P(.026f, .034f), P(.019f, .04f) }, 10, slope);
                    white.SoftBox(p + slope * V(0, .042f, -.01f), V(.005f, .005f, .014f), .002f, slope);
                }
                for (int led = 0; led < 5; led++) meters.SoftBox(A(x + .047f, .061f, -.32f + led * .035f), V(.012f, .009f, .021f), .002f, slope);
            }
            foreach (float x in new[] { 1.1f, 1.62f })
            {
                body.SoftBox(A(x, .11f, -.23f), V(.44f, .16f, .62f), .025f, slope);
                screens.SoftBox(A(x, .198f, -.23f), V(.37f, .012f, .49f), .012f, slope);
                for (int line = 0; line < 7; line++) meters.SoftBox(A(x - .14f + line * .045f, .207f, -.23f), V(.014f, .004f, .15f + line % 3 * .07f), .002f, slope);
            }
            Emit("FP_Studio_console_chassis", body, Mat("FinishConsoleCharcoal", new Color(.14f, .18f, .19f), .36f, .22f));
            Emit("FP_Studio_console_walnut_cheeks", walnut, Original("Teak")); Emit("FP_Studio_console_rotary_knobs", knobs, Original("Black"));
            Emit("FP_Studio_console_fader_caps", white, Mat("FinishConsoleCaps", new Color(.68f, .69f, .62f), .45f));
            Emit("FP_Studio_console_meter_segments", meters, Mat("FinishConsoleLED", new Color(.14f, .7f, .48f), .4f, 0, new Color(.12f, .65f, .35f)), false);
            Emit("FP_Studio_console_meter_screens", screens, Mat("FinishConsoleScreen", new Color(.015f, .065f, .07f), .65f, 0, new Color(.015f, .045f, .05f)), false);

            var booth = UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None).First(s => s.name.Replace('_', ' ').IndexOf("Studio vocal booth", StringComparison.OrdinalIgnoreCase) >= 0).transform;
            var frame = new PropMesh(); var glass = new PropMesh(); var foam = new PropMesh(); var hardware = new PropMesh(); var mic = new PropMesh();
            foreach (float x in new[] { -.97f, .97f }) foreach (float z in new[] { -.72f, .72f }) LevelBox(frame, booth, V(x, 1.2f, z), V(.09f, 2.4f, .09f), .018f);
            foreach (float y in new[] { .08f, 2.32f }) LevelBox(frame, booth, V(0, y, 0), V(2, .16f, 1.5f), .022f);
            LevelBox(frame, booth, V(0, 1.2f, -.73f), V(1.9f, 2.2f, .055f), .012f);
            foreach (float x in new[] { -.97f, .97f }) LevelBox(glass, booth, V(x, 1.25f, 0), V(.014f, 2.1f, 1.3f), .005f);
            LevelBox(glass, booth, V(0, 1.25f, .738f), V(1.8f, 2.1f, .014f), .005f);
            foreach (float x in new[] { -.43f, .43f }) LevelBox(frame, booth, V(x, .43f, .752f), V(.81f, .6f, .03f), .012f);
            for (int row = 0; row < 9; row++) for (int col = 0; col < 8; col++)
                LevelBox(foam, booth, V(-.78f + col * .22f, .3f + row * .22f, -.677f), V(.19f, .19f, .09f), .035f);
            hardware.Rod(LevelAt(booth, .76f, .93f, .79f), LevelAt(booth, .76f, 1.32f, .79f), .017f);
            mic.Rod(LevelAt(booth, 0, .14f, -.08f), LevelAt(booth, 0, 1.62f, -.08f), .014f, .014f, 10);
            for (int leg = 0; leg < 3; leg++)
            {
                float a = leg * Mathf.PI * 2 / 3; mic.Rod(LevelAt(booth, 0, .2f, -.08f), LevelAt(booth, Mathf.Cos(a) * .28f, .04f, -.08f + Mathf.Sin(a) * .28f), .014f);
            }
            hardware.Ellipsoid(LevelAt(booth, 0, 1.64f, -.08f), V(.04f, .11f, .04f), 10, 16);
            mic.Ring(LevelAt(booth, 0, 1.63f, .13f), booth.forward, .105f, .008f, 20, 5);
            hardware.Rod(LevelAt(booth, -.11f, 1.6f, .13f), LevelAt(booth, .11f, 1.6f, .13f), .003f, .003f, 4);
            Emit("FP_Studio_booth_framed_carcass", frame, Mat("FinishBoothFrame", new Color(.085f, .075f, .06f), .3f));
            Emit("FP_Studio_booth_individual_glazing", glass, Mat("FinishBoothGlass", new Color(.56f, .69f, .7f, .16f), .9f), false);
            Emit("FP_Studio_booth_acoustic_tiles", foam, Mat("FinishBoothFoam", new Color(.12f, .13f, .14f), .12f));
            Emit("FP_Studio_microphone_and_pop_filter", mic, Mat("FinishMicBlack", new Color(.045f, .055f, .06f), .42f, .4f)); Emit("FP_Studio_mic_grille_and_hardware", hardware, Original("Chrome"));
            FinishRecordPlaques();
            report.Add("Studio: 18-channel sloping mixing console with faders/rotaries/meters, framed glass vocal booth, acoustic tiles, condenser microphone/pop filter, and framed platinum records; the overlapping sofa and its collision moved into the control-room seating area.");
        }

        static void FinishRecordPlaques()
        {
            var frame = new PropMesh(); var backing = new PropMesh(); var discs = new PropMesh(); var labels = new PropMesh(); var groove = new PropMesh();
            var titles = new[] { "UPTOWN", "NIGHT SHIFT", "360", "WHITE PARTY" };
            for (int i = 0; i < 4; i++)
            {
                Vector3 c = V(40.5f + i * 1.6f, L.TownhouseUpper + 2.2f, 24.33f);
                frame.SoftBox(c, V(1.04f, 1.24f, .07f), .025f); backing.SoftBox(c + Vector3.back * .043f, V(.93f, 1.13f, .014f), .008f);
                discs.Lathe(c + V(0, .12f, -.06f), new[] { P(.33f, 0), P(.33f, .012f), P(.075f, .012f), P(.075f, 0) }, 48, Quaternion.FromToRotation(Vector3.up, Vector3.back));
                labels.Lathe(c + V(0, .12f, -.074f), new[] { P(.075f, 0), P(.075f, .006f), P(.008f, .006f), P(.008f, 0) }, 24, Quaternion.FromToRotation(Vector3.up, Vector3.back));
                for (int ring = 0; ring < 7; ring++) groove.Ring(c + V(0, .12f, -.075f), Vector3.back, .12f + ring * .028f, .0015f, 40, 4);
                labels.SoftBox(c + V(0, -.41f, -.065f), V(.7f, .14f, .015f), .012f);
                Sign(titles[i], c + V(0, -.41f, -.077f), Vector3.back, .011f, new Color(.16f, .14f, .1f));
            }
            Emit("FP_Studio_record_frames", frame, Original("Brass")); Emit("FP_Studio_record_velvet_mounts", backing, Original("Black"));
            Emit("FP_Studio_platinum_discs", discs, Mat("FinishRecordPlatinum", new Color(.64f, .68f, .68f), .76f, .9f));
            Emit("FP_Studio_record_labels_and_plaques", labels, Original("Cream")); Emit("FP_Studio_record_concentric_grooves", groove, Mat("FinishRecordGrooves", new Color(.35f, .4f, .42f), .62f, .85f));
        }

        static void FinishBanquettes()
        {
            Replace("Banquettes", "Rope stanchions"); var velvet = new PropMesh(); var piping = new PropMesh(); var feet = new PropMesh(); var rope = new PropMesh();
            float floor = L.TownhouseUpper;
            for (int seat = 0; seat < 13; seat++)
            {
                float x = 31.88f + seat * .95f;
                velvet.SoftBox(V(x, floor + .39f, 30.02f), V(.93f, .17f, .8f), .065f);
                velvet.SoftBox(V(x, floor + .78f, 30.31f), V(.93f, .65f, .25f), .075f, Quaternion.Euler(-8, 0, 0));
                piping.Rod(V(x - .43f, floor + .48f, 29.63f), V(x + .43f, floor + .48f, 29.63f), .007f, .007f, 5);
                for (int button = 0; button < 3; button++) piping.Ellipsoid(V(x - .25f + button * .25f, floor + .83f, 30.176f), V(.012f, .012f, .006f), 4, 6);
                foreach (float dx in new[] { -.32f, .32f }) feet.Rod(V(x + dx, floor + .04f, 29.8f), V(x + dx, floor + .32f, 29.84f), .022f, .015f, 8);
            }
            foreach (float x in new[] { 33f, 36f, 39f, 42f })
                feet.Lathe(V(x, floor, 27.4f), new[] { P(.16f, 0), P(.16f, .06f), P(.07f, .1f), P(.035f, .88f), P(.065f, .91f), P(.045f, 1), P(0, 1.03f) }, 16);
            for (int span = 0; span < 3; span++)
            {
                var path = new List<Vector3>(); for (int i = 0; i <= 16; i++) { float u = i / 16f; path.Add(V(33 + span * 3 + u * 3, floor + .94f - Mathf.Sin(u * Mathf.PI) * .22f, 27.4f)); }
                rope.Tube(path, path.Select(_ => .026f).ToArray(), 10);
            }
            Emit("FP_Champagne_individual_upholstered_cushions", velvet, Mat("FinishChampagneVelvet", new Color(.31f, .035f, .06f), .2f));
            Emit("FP_Champagne_buttoning_and_piping", piping, Mat("FinishVelvetPiping", new Color(.5f, .08f, .1f), .24f));
            Emit("FP_Champagne_feet_and_turned_stanchions", feet, Original("Brass")); Emit("FP_Champagne_sagging_velvet_ropes", rope, Mat("FinishRopeVelvet", new Color(.44f, .045f, .065f), .22f));
        }

        static void FinishDisco()
        {
            Replace("Disco ball", "VIP neon", "Sign text: V.I.P."); var silver = new PropMesh(); var dim = new PropMesh(); var hanger = new PropMesh();
            Vector3 c = V(26.8f, L.TownhouseUpper - .9f, 22.2f);
            for (int ring = 1; ring < 13; ring++) for (int tile = 0; tile < 28; tile++)
            {
                float p0 = Mathf.PI * ring / 14 + .006f, p1 = Mathf.PI * (ring + 1) / 14 - .006f;
                float a0 = tile * Mathf.PI * 2 / 28 + .006f, a1 = (tile + 1) * Mathf.PI * 2 / 28 - .006f;
                Vector3 At(float p, float a) => c + V(Mathf.Sin(p) * Mathf.Cos(a), Mathf.Cos(p), Mathf.Sin(p) * Mathf.Sin(a)) * .45f;
                ((ring + tile) % 5 == 0 ? dim : silver).Quad(At(p0, a0), At(p0, a1), At(p1, a1), At(p1, a0));
            }
            hanger.Rod(c + Vector3.up * .45f, V(c.x, 4.99f, c.z), .009f, .009f, 7);
            Emit("FP_Disco_individual_mirror_tiles", silver, Mat("FinishMirror", new Color(.75f, .78f, .8f), .98f, .95f));
            Emit("FP_Disco_alternating_mirror_tiles", dim, Mat("FinishMirrorDim", new Color(.36f, .41f, .44f), .96f, .95f)); Emit("FP_Disco_hanger", hanger, Original("Steel"));
            var board = new PropMesh(); board.SoftBox(V(22.46f, L.TownhouseUpper + 2.6f, 18), V(.075f, .63f, 2.45f), .035f);
            Emit("FP_VIP_neon_backplate", board, Mat("FinishNeonBacking", new Color(.035f, .04f, .045f), .45f, .25f));
            Sign("V. I. P.", V(22.505f, L.TownhouseUpper + 2.6f, 18), Vector3.right, .055f, new Color(.94f, .24f, .48f));
        }
    }
}
#endif
