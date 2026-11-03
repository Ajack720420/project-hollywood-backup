using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The receipts as things you can actually see: one parody prop per ReceiptRules item, built in code from bevelled
    /// boxes and lathed shapes (WeaponModelFactory) with painted-on lettering. <see cref="BuildWorld"/> is the staged prop
    /// (origin at the base, front facing +z, sized to read from across a room); <see cref="BuildCarry"/> is the hand-sized
    /// piece a guest holds while running it to a tip line (centred, long side up, thin along z, like the old burner).
    /// Presentation only: no colliders, nothing networked.
    /// </summary>
    public static class EvidenceModels
    {
        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

        /// <summary>Half the footprint (x, z) a staged prop needs on a surface, in metres.</summary>
        public static Vector2 Footprint(int item)
        {
            switch (Mathf.Abs(item) % ReceiptRules.ItemNames.Length)
            {
                case 0: return new Vector2(.36f, .28f);
                case 1: return new Vector2(.3f, .26f);
                case 2: return new Vector2(.22f, .2f);
                case 3: return new Vector2(.26f, .2f);
                case 4: return new Vector2(.24f, .18f);
                case 5: return new Vector2(.24f, .2f);
                case 6: return new Vector2(.28f, .16f);
                default: return new Vector2(.26f, .2f);
            }
        }

        /// <summary>Height of the staged prop (for the clearance check and the tag above it).</summary>
        public static float Height(int item) => (Mathf.Abs(item) % ReceiptRules.ItemNames.Length) switch { 0 => .62f, 3 => .52f, 5 => .55f, 6 => .62f, _ => .42f };

        public static Transform BuildWorld(int item, Transform parent)
        {
            var root = WeaponModelFactory.Root(parent, "Evidence_" + ReceiptRules.ItemName(item));
            switch (Mathf.Abs(item) % ReceiptRules.ItemNames.Length)
            {
                case 0: OilCrate(root); break;
                case 1: Receipt(root); break;
                case 2: Tapes(root); break;
                case 3: Ndas(root); break;
                case 4: Burners(root); break;
                case 5: GuestList(root); break;
                case 6: Plaque(root); break;
                default: HardDrive(root); break;
            }
            Quiet(root);
            return root;
        }

        /// <summary>
        /// A guest's phone with the evidence on it: black slab, rounded camera bump and lens, and a lit screen showing the
        /// latest photo (a warm snapshot with a white border). Held like the old burner: centred, long side up, thin along z.
        /// </summary>
        public static Transform BuildPhone(Transform parent)
        {
            var root = WeaponModelFactory.Root(parent, "Evidence phone");
            var body = M("PhoneBody", new Color(.05f, .05f, .06f), .7f, .4f);
            B(root, "Phone body", Vector3.zero, new Vector3(.072f, .148f, .009f), body, default, .006f);
            B(root, "Screen border", new Vector3(0f, 0f, .0047f), new Vector3(.066f, .14f, .001f), M("PhoneGlass", new Color(.01f, .01f, .015f), .95f), default, .004f);
            B(root, "Screen", new Vector3(0f, 0f, .0052f), new Vector3(.062f, .134f, .0008f), M("PhoneScreen", new Color(.55f, .62f, .75f), .9f, 0f, 1.1f), default, .003f);
            B(root, "Photo border", new Vector3(0f, .012f, .0058f), new Vector3(.052f, .06f, .0006f), M("PhotoBorder", new Color(.95f, .95f, .92f), .5f, 0f, .8f), default, .001f);
            B(root, "Photo", new Vector3(0f, .014f, .0062f), new Vector3(.044f, .046f, .0006f), M("PhotoShot", new Color(.85f, .55f, .3f), .5f, 0f, 1f), default, .001f);
            B(root, "Shutter button", new Vector3(0f, -.05f, .0062f), new Vector3(.014f, .014f, .0006f), M("PhoneShutter", new Color(.95f, .3f, .25f), .5f, 0f, 1.2f), default, .006f);
            B(root, "Camera bump", new Vector3(-.018f, .052f, -.0055f), new Vector3(.03f, .03f, .003f), body, default, .008f);
            C(root, "Lens", new Vector3(-.018f, .052f, -.0075f), .008f, .002f, M("PhoneLens", new Color(.02f, .03f, .06f), .95f, .6f), new Vector3(90f, 0f, 0f));
            return root;
        }

        public static Transform BuildCarry(int item, Transform parent)
        {
            var root = WeaponModelFactory.Root(parent, "Carried_" + ReceiptRules.ItemName(item));
            switch (Mathf.Abs(item) % ReceiptRules.ItemNames.Length)
            {
                case 0: // one bottle out of the crate
                    var bottle = BabyOil(root, Vector3.down * .1f, 0f); bottle.localScale = Vector3.one * 1.1f; break;
                case 1:
                    C(root, "Receipt roll", new Vector3(0f, .02f, 0f), .045f, .09f, M("Paper", Paper), new Vector3(0f, 0f, 90f));
                    for (int i = 0; i < 4; i++) B(root, "Receipt tail", new Vector3(0f, -.03f - i * .04f, .015f + (i % 2) * .006f), new Vector3(.08f, .042f, .002f), M("Paper", Paper), new Vector3((i % 2 == 0 ? 8f : -8f), 0f, 0f), .001f);
                    break;
                case 2:
                    Vhs(root, Vector3.zero, new Vector3(90f, 0f, 0f), "HALLWAY CAM 3"); break;
                case 3:
                    B(root, "NDA folder", Vector3.zero, new Vector3(.17f, .23f, .045f), M("FolderRed", new Color(.55f, .06f, .05f)), default, .004f);
                    Text(root, "NDA", new Vector3(0f, .03f, .024f), .045f, Color.white, new Vector3(0f, 180f, 0f));
                    break;
                case 4:
                    FlipPhone(root, Vector3.zero, Vector3.zero); break;
                case 5:
                    B(root, "Clipboard", Vector3.zero, new Vector3(.17f, .24f, .012f), M("WhiteVelvet", new Color(.95f, .94f, .92f), .1f), default, .005f);
                    B(root, "Gold clip", new Vector3(0f, .11f, .009f), new Vector3(.07f, .025f, .01f), M("Gold", Gold, .8f, 1f), default, .003f);
                    Text(root, "GUEST\nLIST", new Vector3(0f, -.01f, .0075f), .022f, new Color(.75f, .58f, .2f), new Vector3(0f, 180f, 0f));
                    break;
                case 6:
                    C(root, "Gold record", Vector3.zero, .1f, .006f, M("Gold", Gold, .85f, 1f), new Vector3(90f, 0f, 0f));
                    C(root, "Record label", new Vector3(0f, 0f, .004f), .035f, .002f, M("RecordLabel", new Color(.85f, .1f, .1f)), new Vector3(90f, 0f, 0f));
                    break;
                default:
                    Drive(root, Vector3.zero, new Vector3(90f, 0f, 0f)); break;
            }
            Quiet(root);
            return root;
        }

        // ---------------------------------------------------------------- the staged props
        private static readonly Color Paper = new Color(.96f, .95f, .9f), Gold = new Color(1f, .76f, .3f);

        // Exhibit A: a slatted pine crate stencilled SLIPPIN' & SLIPPIN' x1000, bottles packed in straw, two spilled beside it.
        private static void OilCrate(Transform r)
        {
            var pine = M("CratePine", new Color(.62f, .46f, .27f), .2f);
            var dark = M("CrateEnds", new Color(.42f, .29f, .16f), .2f);
            float w = .66f, d = .46f, h = .34f;
            B(r, "Crate floor", new Vector3(0f, .015f, 0f), new Vector3(w, .03f, d), dark);
            for (int s = 0; s < 3; s++)
            {
                float y = .06f + s * .1f;
                B(r, "Front slat", new Vector3(0f, y, d / 2f), new Vector3(w, .075f, .022f), pine);
                B(r, "Back slat", new Vector3(0f, y, -d / 2f), new Vector3(w, .075f, .022f), pine);
                B(r, "Side slat", new Vector3(w / 2f, y, 0f), new Vector3(.022f, .075f, d), pine);
                B(r, "Side slat", new Vector3(-w / 2f, y, 0f), new Vector3(.022f, .075f, d), pine);
            }
            foreach (float x in new[] { -w / 2f, w / 2f }) foreach (float z in new[] { -d / 2f, d / 2f })
                B(r, "Corner post", new Vector3(x, h / 2f, z), new Vector3(.045f, h, .045f), dark);
            var stencil = new Color(.12f, .08f, .05f);
            Text(r, "SLIPPIN' & SLIPPIN'", new Vector3(0f, .2f, d / 2f + .013f), .009f, stencil, new Vector3(0f, 180f, 0f));
            Text(r, "BABY OIL  x1000", new Vector3(0f, .1f, d / 2f + .013f), .011f, new Color(.55f, .06f, .04f), new Vector3(0f, 180f, 0f));
            Text(r, "PARTY SUPPLIES", new Vector3(0f, .16f, -d / 2f - .013f), .01f, stencil, Vector3.zero);
            B(r, "Straw", new Vector3(0f, h - .04f, 0f), new Vector3(w - .05f, .05f, d - .05f), M("Straw", new Color(.86f, .74f, .38f), .05f), default, .02f);
            for (int i = 0; i < 4; i++) for (int j = 0; j < 3; j++)
                BabyOil(r, new Vector3(-.22f + i * .147f, h - .12f, -.13f + j * .13f), (i * 37 + j * 11) % 20 - 10f);
            var spilled = BabyOil(r, new Vector3(.47f, .04f, .12f), 0f); spilled.localRotation = Quaternion.Euler(0f, 30f, 90f);
            var standing = BabyOil(r, new Vector3(-.46f, .04f, .18f), 0f); standing.localRotation = Quaternion.Euler(0f, -20f, 0f);
        }

        // THE RECEIPTS: a drugstore receipt so long it piles up in folds off its roll, WAL-DEBT PHARMACY across the top.
        private static void Receipt(Transform r)
        {
            var paper = M("Paper", Paper, .15f);
            C(r, "Receipt roll", new Vector3(-.2f, .06f, -.12f), .06f, .1f, paper, new Vector3(0f, 0f, 90f));
            C(r, "Roll core", new Vector3(-.2f, .06f, -.12f), .018f, .102f, M("Cardboard", new Color(.55f, .42f, .26f)), new Vector3(0f, 0f, 90f));
            // Accordion folds of the printout, each tilted the other way, then the top fold lying flat with the header.
            for (int i = 0; i < 9; i++)
            {
                float y = .01f + i * .022f;
                B(r, "Receipt fold", new Vector3(.06f + (i % 2) * .02f, y, .02f), new Vector3(.12f, .002f, .42f), paper, new Vector3(i % 2 == 0 ? 3f : -3f, (i * 13) % 18 - 9f, 0f), .001f);
            }
            B(r, "Receipt header", new Vector3(.07f, .215f, .02f), new Vector3(.12f, .002f, .42f), paper, default, .001f);
            var ink = new Color(.12f, .12f, .14f);
            Text(r, "WAL-DEBT\nPHARMACY", new Vector3(.07f, .218f, .17f), .006f, ink, new Vector3(90f, 180f, 0f));
            Text(r, "BABY OIL ........ x1000\nCANDLES ......... x400\nNDA PADS ........ x99\nCIROQUE ......... x300\n\nTOTAL  $ OOF", new Vector3(.07f, .218f, -.02f), .0032f, ink, new Vector3(90f, 180f, 0f));
            // A loose length curling up off the pile, so it reads as one endless receipt.
            for (int i = 0; i < 6; i++)
            {
                float a = i * 22f * Mathf.Deg2Rad;
                B(r, "Receipt curl", new Vector3(.07f, .22f + Mathf.Sin(a) * .16f, -.2f - (1f - Mathf.Cos(a)) * .16f - i * .01f), new Vector3(.12f, .002f, .06f), paper, new Vector3(-i * 22f, 0f, 0f), .001f);
            }
        }

        // HALLWAY CAM TAPE: a little CRT showing static, three VHS tapes in front, the top one marked DO NOT ERASE.
        private static void Tapes(Transform r)
        {
            var shell = M("TvShell", new Color(.18f, .17f, .16f), .3f);
            B(r, "CRT body", new Vector3(0f, .18f, -.08f), new Vector3(.34f, .28f, .26f), shell, default, .02f);
            B(r, "CRT screen", new Vector3(-.03f, .19f, .052f), new Vector3(.22f, .17f, .01f), M("Static", new Color(.55f, .6f, .65f), .6f, 0f, 1.2f), default, .015f);
            for (int i = 0; i < 2; i++) C(r, "Knob", new Vector3(.12f, .24f - i * .06f, .052f), .014f, .016f, M("Knob", new Color(.7f, .7f, .7f), .5f, .6f), new Vector3(90f, 0f, 0f));
            Text(r, "REC", new Vector3(-.11f, .255f, .058f), .0045f, new Color(1f, .2f, .2f), new Vector3(0f, 180f, 0f));
            Vhs(r, new Vector3(-.02f, .015f, .14f), new Vector3(0f, 8f, 0f), "LOBBY CAM");
            Vhs(r, new Vector3(.01f, .042f, .13f), new Vector3(0f, -6f, 0f), "ELEVATOR B");
            Vhs(r, new Vector3(0f, .069f, .145f), new Vector3(0f, 14f, 0f), "HALLWAY CAM 3");
            Text(r, "DO NOT ERASE", new Vector3(0f, .085f, .145f), .0052f, new Color(.85f, .05f, .05f), new Vector3(90f, 194f, 0f));
        }

        // MOUNTAIN OF NDAs: three leaning paper towers, a red NDA stamp on top, a gold pen and a giant binder clip.
        private static void Ndas(Transform r)
        {
            var paper = M("Paper", Paper, .1f);
            float[] heights = { .46f, .34f, .26f };
            for (int s = 0; s < 3; s++)
            {
                float x = -.15f + s * .16f, h = heights[s];
                for (int k = 0; k < 4; k++)
                    B(r, "NDA ream", new Vector3(x + (k % 2) * .008f, h / 8f + k * h / 4f, (k % 3) * .006f), new Vector3(.21f, h / 4f - .004f, .28f), paper, new Vector3(0f, (k * 7 + s * 5) % 12 - 6f, 0f), .003f);
                B(r, "Cover sheet", new Vector3(x, h + .002f, 0f), new Vector3(.21f, .003f, .28f), M("Cover", new Color(.93f, .9f, .78f), .1f), default, .001f);
            }
            Text(r, "NDA", new Vector3(-.15f, .465f, .01f), .022f, new Color(.8f, .05f, .05f), new Vector3(90f, 180f, 0f));
            Text(r, "SIGN HERE  x3", new Vector3(.01f, .345f, -.02f), .006f, new Color(.15f, .15f, .2f), new Vector3(90f, 180f, 0f));
            Text(r, "NDA", new Vector3(.17f, .265f, .01f), .014f, new Color(.8f, .05f, .05f), new Vector3(90f, 180f, 0f));
            C(r, "Gold pen", new Vector3(.02f, .352f, .06f), .007f, .15f, M("Gold", Gold, .85f, 1f), new Vector3(90f, 35f, 0f));
            B(r, "Binder clip", new Vector3(.17f, .13f, .145f), new Vector3(.12f, .08f, .03f), M("Clip", new Color(.05f, .05f, .06f), .6f, .4f), default, .006f);
        }

        // BOX OF BURNERS: an open orange sneaker box spilling flip phones with lit green screens, each tagged NEW NEW PHONE.
        private static void Burners(Transform r)
        {
            var box = M("Shoebox", new Color(.95f, .45f, .08f), .25f);
            B(r, "Box base", new Vector3(0f, .006f, 0f), new Vector3(.36f, .012f, .22f), box);
            B(r, "Box front", new Vector3(0f, .06f, .105f), new Vector3(.36f, .12f, .01f), box);
            B(r, "Box back", new Vector3(0f, .06f, -.105f), new Vector3(.36f, .12f, .01f), box);
            B(r, "Box side", new Vector3(.175f, .06f, 0f), new Vector3(.01f, .12f, .22f), box);
            B(r, "Box side", new Vector3(-.175f, .06f, 0f), new Vector3(.01f, .12f, .22f), box);
            B(r, "Box lid", new Vector3(0f, .14f, -.17f), new Vector3(.37f, .012f, .23f), box, new Vector3(-62f, 0f, 0f));
            Text(r, "NIKKA", new Vector3(0f, .07f, .112f), .012f, Color.white, new Vector3(0f, 180f, 0f));
            for (int i = 0; i < 7; i++)
            {
                var phone = FlipPhone(r, new Vector3(-.13f + (i % 4) * .085f, .1f + (i / 4) * .025f, -.04f + (i / 4) * .07f), new Vector3(-35f + (i * 17) % 30, (i * 29) % 40 - 20f, (i * 13) % 20 - 10f));
                phone.localScale = Vector3.one * 1.15f;
            }
            Text(r, "NEW NEW PHONE", new Vector3(0f, .135f, .06f), .0045f, new Color(.95f, .95f, .3f), new Vector3(60f, 180f, 0f));
        }

        // WHITE PARTY GUEST LIST: a champagne bucket on ice with a bottle, the white velvet clipboard leaning on it.
        private static void GuestList(Transform r)
        {
            var silver = M("Silver", new Color(.85f, .86f, .88f), .9f, 1f);
            L(r, "Champagne bucket", new[] { new Vector2(0f, 0f), new Vector2(.09f, 0f), new Vector2(.1f, .02f), new Vector2(.12f, .2f), new Vector2(.13f, .22f), new Vector2(.115f, .22f), new Vector2(.105f, .04f), new Vector2(0f, .04f) }, silver, new Vector3(.08f, 0f, -.05f));
            B(r, "Ice", new Vector3(.08f, .19f, -.05f), new Vector3(.17f, .03f, .17f), M("Ice", new Color(.85f, .93f, 1f), .95f), new Vector3(0f, 20f, 0f), .02f);
            L(r, "Champagne bottle", new[] { new Vector2(0f, 0f), new Vector2(.04f, 0f), new Vector2(.042f, .22f), new Vector2(.03f, .27f), new Vector2(.014f, .3f), new Vector2(.014f, .36f), new Vector2(0f, .36f) }, M("BottleGreen", new Color(.05f, .16f, .08f), .9f), new Vector3(.09f, .1f, -.05f), new Vector3(-12f, 0f, 8f));
            C(r, "Gold foil", new Vector3(.122f, .435f, -.022f), .017f, .07f, M("Gold", Gold, .85f, 1f), new Vector3(-12f, 0f, 8f));
            var board = B(r, "White velvet clipboard", new Vector3(-.12f, .17f, .06f), new Vector3(.24f, .33f, .014f), M("WhiteVelvet", new Color(.95f, .94f, .92f), .1f), new Vector3(-14f, 15f, 0f), .008f);
            B(board, "Gold clip", new Vector3(0f, .15f, .01f), new Vector3(.1f, .03f, .012f), M("Gold", Gold, .85f, 1f), default, .004f);
            Text(board, "WHITE PARTY", new Vector3(0f, .1f, .0085f), .0075f, new Color(.72f, .55f, .18f), new Vector3(0f, 180f, 0f));
            Text(board, "GUEST LIST", new Vector3(0f, .07f, .0085f), .0055f, new Color(.2f, .2f, .22f), new Vector3(0f, 180f, 0f));
            Text(board, "ALL WHITE ATTIRE\nNO PHONES\nNO QUESTIONS", new Vector3(0f, -.04f, .0085f), .0042f, new Color(.3f, .3f, .32f), new Vector3(0f, 180f, 0f));
        }

        // 360 DEAL MASTERS: a framed gold record on a little easel, BAD BOI ENT. "CERTIFIED 360° PLATINUM", ARTIST SHARE 0%.
        private static void Plaque(Transform r)
        {
            var frame = B(r, "Plaque frame", new Vector3(0f, .31f, 0f), new Vector3(.46f, .58f, .04f), M("FrameBlack", new Color(.03f, .03f, .035f), .7f), new Vector3(-10f, 0f, 0f), .01f);
            B(frame, "Velvet", new Vector3(0f, 0f, .016f), new Vector3(.4f, .52f, .01f), M("Velvet", new Color(.08f, .07f, .1f), .05f));
            C(frame, "Gold record", new Vector3(0f, .06f, .025f), .14f, .006f, M("Gold", Gold, .9f, 1f), new Vector3(90f, 0f, 0f));
            C(frame, "Record label", new Vector3(0f, .06f, .029f), .045f, .003f, M("RecordLabel", new Color(.85f, .1f, .1f)), new Vector3(90f, 0f, 0f));
            B(frame, "Brass plate", new Vector3(0f, -.18f, .024f), new Vector3(.3f, .09f, .004f), M("Brass", new Color(.75f, .58f, .28f), .7f, 1f), default, .003f);
            Text(frame, "BAD BOI ENT.", new Vector3(0f, -.155f, .027f), .0055f, new Color(.08f, .06f, .03f), new Vector3(0f, 180f, 0f));
            Text(frame, "CERTIFIED 360° PLATINUM", new Vector3(0f, -.18f, .027f), .0042f, new Color(.08f, .06f, .03f), new Vector3(0f, 180f, 0f));
            Text(frame, "ARTIST SHARE: 0%", new Vector3(0f, -.205f, .027f), .0042f, new Color(.5f, .05f, .03f), new Vector3(0f, 180f, 0f));
            B(r, "Easel leg", new Vector3(0f, .2f, -.12f), new Vector3(.04f, .42f, .02f), M("FrameBlack", new Color(.03f, .03f, .035f), .7f), new Vector3(25f, 0f, 0f));
        }

        // TAX STUFF HARD DRIVE: an open laptop showing the folder, a chunky drive with a red DO NOT OPEN sticker plugged in.
        private static void HardDrive(Transform r)
        {
            var alu = M("Aluminium", new Color(.55f, .56f, .58f), .7f, .9f);
            B(r, "Laptop base", new Vector3(-.06f, .01f, .02f), new Vector3(.34f, .02f, .24f), alu, default, .008f);
            B(r, "Keyboard", new Vector3(-.06f, .021f, .04f), new Vector3(.29f, .002f, .11f), M("Keys", new Color(.08f, .08f, .09f), .3f), default, .001f);
            var lid = B(r, "Laptop lid", new Vector3(-.06f, .13f, -.11f), new Vector3(.34f, .23f, .012f), alu, new Vector3(-12f, 0f, 0f), .008f);
            B(lid, "Screen", new Vector3(0f, 0f, .007f), new Vector3(.31f, .2f, .002f), M("ScreenBlue", new Color(.15f, .3f, .55f), .6f, 0f, 1.4f), default, .001f);
            Text(lid, "tax stuff\n(NOT tax stuff)", new Vector3(0f, .015f, .0085f), .0068f, Color.white, new Vector3(0f, 180f, 0f));
            B(lid, "Folder icon", new Vector3(0f, .065f, .0085f), new Vector3(.05f, .035f, .001f), M("FolderIcon", new Color(1f, .8f, .3f), .3f, 0f, 1.2f), default, .002f);
            Drive(r, new Vector3(.2f, 0f, .06f), new Vector3(0f, -25f, 0f));
            WeaponModelFactory.Cable(r, "USB cable", new[] { new Vector3(.17f, .02f, .02f), new Vector3(.14f, .012f, -.02f), new Vector3(.12f, .015f, -.03f), new Vector3(.1f, .015f, -.02f) }, .008f, "Rubber");
        }

        // ---------------------------------------------------------------- shared pieces
        private static Transform BabyOil(Transform parent, Vector3 p, float yaw)
        {
            var r = WeaponModelFactory.Root(parent, "Baby oil bottle");
            r.localPosition = p; r.localRotation = Quaternion.Euler(0f, yaw, 0f);
            L(r, "Baby oil body", new[] { new Vector2(0f, 0f), new Vector2(.033f, 0f), new Vector2(.036f, .01f), new Vector2(.036f, .15f), new Vector2(.03f, .18f), new Vector2(.016f, .2f), new Vector2(0f, .2f) },
                M("BabyOil", new Color(1f, .87f, .62f), .92f));
            C(r, "Blue cap", new Vector3(0f, .215f, 0f), .017f, .03f, M("BlueCap", new Color(.23f, .51f, .85f), .5f));
            WeaponModelFactory.Label(r, new Vector3(0f, .08f, .0365f), new Vector2(.06f, .09f));
            return r;
        }

        private static Transform Vhs(Transform parent, Vector3 p, Vector3 euler, string label)
        {
            var t = B(parent, "VHS tape", p, new Vector3(.188f, .025f, .104f), M("VhsBlack", new Color(.04f, .04f, .045f), .5f), euler, .003f);
            B(t, "VHS label", new Vector3(0f, .0128f, .015f), new Vector3(.15f, .001f, .045f), M("Paper", Paper, .15f), default, .001f);
            Text(t, label, new Vector3(0f, .014f, .015f), .0042f, new Color(.1f, .1f, .3f), new Vector3(90f, 180f, 0f));
            B(t, "Tape window", new Vector3(0f, .0128f, -.03f), new Vector3(.08f, .001f, .02f), M("TapeWindow", new Color(.25f, .2f, .18f), .9f), default, .001f);
            return t;
        }

        private static Transform FlipPhone(Transform parent, Vector3 p, Vector3 euler)
        {
            var t = B(parent, "Flip phone", p, new Vector3(.05f, .1f, .018f), M("PhoneBlack", new Color(.06f, .06f, .07f), .5f), euler, .005f);
            B(t, "Flip screen", new Vector3(0f, .02f, .0095f), new Vector3(.038f, .04f, .002f), M("PhoneGlow", new Color(.45f, 1f, .55f), .6f, 0f, 1.6f), default, .002f);
            B(t, "Tag", new Vector3(0f, -.03f, .0095f), new Vector3(.04f, .02f, .002f), M("TagYellow", new Color(.98f, .92f, .3f), .1f), default, .001f);
            return t;
        }

        private static Transform Drive(Transform parent, Vector3 p, Vector3 euler)
        {
            var t = B(parent, "External drive", p + Vector3.up * .025f, new Vector3(.12f, .05f, .18f), M("DriveGrey", new Color(.16f, .17f, .19f), .45f), euler, .008f);
            B(t, "Activity light", new Vector3(.045f, .026f, .08f), new Vector3(.012f, .002f, .006f), M("Led", new Color(.2f, .55f, 1f), .5f, 0f, 3f), default, .001f);
            B(t, "Sticker", new Vector3(0f, .0255f, -.01f), new Vector3(.09f, .001f, .07f), M("StickerRed", new Color(.85f, .08f, .06f), .2f), default, .001f);
            Text(t, "DO NOT\nOPEN", new Vector3(0f, .027f, -.01f), .0055f, Color.white, new Vector3(90f, 180f, 0f));
            return t;
        }

        // ---------------------------------------------------------------- helpers
        private static Material M(string name, Color color, float smoothness = .35f, float metallic = 0f, float emission = 0f)
        {
            if (Materials.TryGetValue(name, out var cached) && cached != null) return cached;
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")) { name = "Evidence " + name };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            if (emission > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * emission);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            return Materials[name] = material;
        }

        private static Transform B(Transform parent, string name, Vector3 p, Vector3 size, Material material, Vector3 euler = default, float bevel = .006f)
        {
            var t = WeaponModelFactory.Box(parent, name, p, size, "Hidden", bevel, euler);
            t.GetComponent<Renderer>().sharedMaterial = material;
            return t;
        }

        private static Transform C(Transform parent, string name, Vector3 p, float radius, float height, Material material, Vector3 euler = default)
        {
            var t = WeaponModelFactory.Cylinder(parent, name, p, radius, height, "Hidden", euler);
            t.GetComponent<Renderer>().sharedMaterial = material;
            return t;
        }

        // Lathe meshes are cached by name, so every profile here has a name of its own.
        private static Transform L(Transform parent, string name, Vector2[] profile, Material material, Vector3 p = default, Vector3 euler = default)
        {
            var t = WeaponModelFactory.Lathe(parent, "Evidence " + name, profile, "Hidden", p, euler, 24);
            t.GetComponent<Renderer>().sharedMaterial = material;
            return t;
        }

        private static TextMesh Text(Transform parent, string text, Vector3 p, float size, Color color, Vector3 euler)
        {
            var mesh = ReceiptWorldPresenter.Sign(parent, text, p, size, color);
            mesh.transform.localRotation = Quaternion.Euler(euler);
            return mesh;
        }

        // Small detail parts cast no shadows (the props sit under lamps, and dozens of tiny casters cost more than they show).
        private static void Quiet(Transform root)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var bounds = renderer.bounds.size;
                if (Mathf.Max(bounds.x, Mathf.Max(bounds.y, bounds.z)) < .2f) renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }
    }
}
