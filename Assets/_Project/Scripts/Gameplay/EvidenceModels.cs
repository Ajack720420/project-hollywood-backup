using System.Collections.Generic;
using Object = UnityEngine.Object;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The evidence as things you can't miss: one big parody set piece per ReceiptRules item, from a waist-high shopping cart to a
    /// server rack taller than a guest, so nobody takes it for something to pick up and swing. Built in code from bevelled boxes
    /// and lathed shapes (WeaponModelFactory) with painted-on lettering, then merged by material so a prop is a few draw calls.
    /// <see cref="BuildWorld"/> is the staged prop (origin at the base, front facing +z). <see cref="BuildCarry"/> is the hand-sized
    /// piece. Presentation only: nothing networked, and the staging adds the collision (EvidenceStaging).
    /// </summary>
    public static class EvidenceModels
    {
        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();
        private static readonly Dictionary<int, Transform> Templates = new Dictionary<int, Transform>();
        private static Transform _holder;

        private static int Index(int item) => Mathf.Abs(item) % ReceiptRules.ItemNames.Length;

        /// <summary>Half the floor space a staged prop needs (x, z), in metres, all of it: spilled bottles and trailing paper too.</summary>
        public static Vector2 Footprint(int item)
        {
            switch (Index(item))
            {
                case 0: return new Vector2(.98f, .88f);
                case 1: return new Vector2(.72f, .85f);
                case 2: return new Vector2(.5f, .4f);
                case 3: return new Vector2(.8f, .72f);
                case 4: return new Vector2(.42f, .66f);
                case 5: return new Vector2(1.12f, .72f);
                case 6: return new Vector2(.88f, .46f);
                default: return new Vector2(.68f, .52f);
            }
        }

        /// <summary>Height of the staged prop: no two read the same across a room.</summary>
        public static float Height(int item)
        {
            switch (Index(item))
            {
                case 0: return 1.62f;
                case 1: return 1.3f;
                case 2: return 1.62f;
                case 3: return 2.1f;
                case 4: return 1.32f;
                case 5: return 1.42f;
                case 6: return 2.2f;
                default: return 2.02f;
            }
        }

        /// <summary>The part of a prop you can't walk through (centre and full size, at scale 1); low paper and spills you can.</summary>
        public static Bounds Solid(int item)
        {
            switch (Index(item))
            {
                case 0: return new Bounds(new Vector3(0f, .78f, -.1f), new Vector3(1.26f, 1.56f, 1.06f));
                case 1: return new Bounds(new Vector3(0f, .56f, -.42f), new Vector3(.56f, 1.12f, .46f));
                case 2: return new Bounds(new Vector3(0f, .8f, 0f), new Vector3(.86f, 1.6f, .62f));
                case 3: return new Bounds(new Vector3(0f, .8f, 0f), new Vector3(1.26f, 1.6f, 1.12f));
                case 4: return new Bounds(new Vector3(0f, .55f, 0f), new Vector3(.6f, 1.1f, 1.04f));
                case 5: return new Bounds(new Vector3(0f, .56f, -.18f), new Vector3(.68f, 1.12f, .48f));
                case 6: return new Bounds(new Vector3(0f, 1.05f, 0f), new Vector3(1.6f, 2.1f, .5f));
                default: return new Bounds(new Vector3(-.12f, 1f, 0f), new Vector3(.72f, 2f, .82f));
            }
        }

        /// <summary>The letter on its yellow evidence marker.</summary>
        public static string MarkerLetter(int item) => ((char)('A' + Index(item))).ToString();

        public static Transform BuildWorld(int item, Transform parent)
        {
            var clone = Object.Instantiate(Template(Index(item)), parent, false);
            clone.name = "Evidence_" + ReceiptRules.ItemName(item);
            clone.gameObject.SetActive(true);
            return clone;
        }

        /// <summary>Builds every prop once (a match's first look at one otherwise costs a hitch as it comes out).</summary>
        public static void Preload(int item) => Template(Index(item));

        private static Transform Template(int index)
        {
            if (Templates.TryGetValue(index, out var template) && template != null) return template;
            if (_holder == null)
            {
                _holder = new GameObject("Evidence templates").transform;
                _holder.gameObject.SetActive(false);
                if (Application.isPlaying) Object.DontDestroyOnLoad(_holder.gameObject);
            }
            var root = WeaponModelFactory.Root(_holder, "Evidence template " + index);
            switch (index)
            {
                case 0: OilPallet(root); break;
                case 1: Receipt(root); break;
                case 2: Tapes(root); break;
                case 3: Ndas(root); break;
                case 4: Burners(root); break;
                case 5: GuestList(root); break;
                case 6: DealWheel(root); break;
                default: ServerRack(root); break;
            }
            var spinner = root.Find("Spinner");
            Merge(root, spinner);
            if (spinner != null) Merge(spinner, null);
            return Templates[index] = root;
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
            return root;
        }

        // ---------------------------------------------------------------- the staged props
        private static readonly Color Paper = new Color(.96f, .95f, .9f), Gold = new Color(1f, .76f, .3f);

        // A hash for the small unevenness that makes a stack look stacked: the same every build, so every peer sees the same pile.
        private static float R(int a, int b = 0) { int h = (a * 73856093) ^ (b * 19349663); h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; return (h & 0xffff) / 65535f; }
        private static float Jitter(float amount, int a, int b = 0) => (R(a, b) - .5f) * 2f * amount;

        // Lettering that fills a width: the signs' type is about 3.2 x its size wide per character.
        private static TextMesh Write(Transform parent, string text, Vector3 p, float width, Color color, Vector3 euler)
        {
            int longest = 1;
            foreach (var line in text.Split('\n')) longest = Mathf.Max(longest, line.Length);
            return Text(parent, text, p, width / (longest * 3.2f), color, euler);
        }

        private static readonly Vector3 Front = new Vector3(0f, 180f, 0f), Up = new Vector3(90f, 180f, 0f);

        // EXHIBIT A. A whole shipping pallet of it, shrink-wrapped: a thousand bottles of baby oil, cartons stencilled SLIPPIN' &
        // SLIPPIN', a pyramid of loose bottles on top, one case split open on the floor with its puddle and a WET FLOOR sign.
        private static void OilPallet(Transform r)
        {
            var wood = M("PalletWood", new Color(.63f, .49f, .3f), .12f);
            var woodDark = M("PalletWoodDark", new Color(.47f, .35f, .2f), .12f);
            var cardA = M("Carton", new Color(.67f, .51f, .32f), .15f);
            var cardB = M("CartonDark", new Color(.6f, .45f, .28f), .15f);
            var tape = M("Tape", new Color(.8f, .67f, .45f), .65f);
            float back = -.1f;
            foreach (float x in new[] { -.52f, 0f, .52f }) B(r, "Pallet runner", new Vector3(x, .05f, back), new Vector3(.1f, .1f, 1.04f), woodDark);
            for (int i = 0; i < 7; i++) B(r, "Pallet board", new Vector3(0f, .112f, back - .45f + i * .15f), new Vector3(1.22f, .024f, .12f), wood, new Vector3(0f, Jitter(.6f, i), 0f));
            const float cw = .4f, ch = .33f, cd = .5f;
            for (int layer = 0; layer < 3; layer++)
                for (int x = -1; x <= 1; x++)
                    for (int z = 0; z < 2; z++)
                    {
                        var at = new Vector3(x * cw + Jitter(.006f, layer, x * 7 + z), .124f + ch * .5f + layer * ch, back - cd * .5f + z * cd + Jitter(.006f, x, layer * 5 + z));
                        B(r, "Carton", at, new Vector3(cw - .006f, ch - .004f, cd - .006f), (layer + x + z) % 2 == 0 ? cardA : cardB, new Vector3(0f, Jitter(.5f, layer + 9, x + z * 3), 0f), .006f);
                        B(r, "Carton tape", at + new Vector3(0f, ch * .5f, 0f), new Vector3(.07f, .002f, cd - .01f), tape, default, .001f);
                    }
            // The wrap catches the light over the lot.
            B(r, "Shrink wrap", new Vector3(0f, .124f + ch * 1.5f, back), new Vector3(1.235f, ch * 3f + .01f, 1.015f), WeaponModelFactory.Material("Glass"), default, .02f);
            float face = back + cd + .012f;
            var stencil = new Color(.13f, .08f, .05f);
            Write(r, "SLIPPIN' &\nSLIPPIN'", new Vector3(0f, .124f + ch * 2.5f, face), .78f, stencil, Front);
            Write(r, "BABY OIL  x 1000", new Vector3(0f, .124f + ch * 1.5f, face), 1.02f, new Color(.62f, .07f, .05f), Front);
            Write(r, "THIS SIDE UP   ▲   PARTY SUPPLIES", new Vector3(0f, .124f + ch * .5f, face), .98f, stencil, Front);
            B(r, "Shipping label", new Vector3(.38f, .124f + ch * .48f, face + .001f), new Vector3(.26f, .15f, .002f), M("LabelWhite", new Color(.95f, .95f, .92f), .2f), default, .001f);
            Write(r, "SHIP TO: D.\nUSE: \"PARTY\"", new Vector3(.38f, .124f + ch * .48f, face + .004f), .22f, new Color(.1f, .1f, .12f), Front);
            // Loose bottles on top, then a pyramid of them.
            float top = .124f + ch * 3f;
            for (int x = 0; x < 5; x++) for (int z = 0; z < 4; z++) BabyOil(r, new Vector3(-.4f + x * .2f, top, back - .3f + z * .2f), Jitter(25f, x, z));
            for (int x = 0; x < 3; x++) for (int z = 0; z < 2; z++) BabyOil(r, new Vector3(-.2f + x * .2f, top + .25f, back - .1f + z * .2f), Jitter(25f, x + 11, z));
            // One carton split open on the floor at the front.
            B(r, "Split carton", new Vector3(-.58f, .12f, .55f), new Vector3(.42f, .24f, .34f), cardA, new Vector3(0f, 20f, 6f), .006f);
            B(r, "Carton flap", new Vector3(-.74f, .25f, .48f), new Vector3(.2f, .012f, .34f), cardB, new Vector3(0f, 20f, 52f), .002f);
            for (int i = 0; i < 4; i++) { var bottle = BabyOil(r, new Vector3(-.2f + i * .17f, .04f, .62f + Jitter(.09f, i)), 0f); bottle.localRotation = Quaternion.Euler(Jitter(8f, i), 25f + i * 47f, 90f); }
            BabyOil(r, new Vector3(-.64f, .24f, .56f), 10f); BabyOil(r, new Vector3(-.5f, .24f, .5f), 40f);
            // The puddle: flat, glossy, amber, in a few overlapping pools.
            var oil = M("OilPuddle", new Color(.62f, .42f, .13f), .97f);
            C(r, "Oil puddle", new Vector3(.16f, .004f, .62f), .3f, .006f, oil);
            C(r, "Oil puddle", new Vector3(.42f, .004f, .68f), .22f, .006f, oil);
            C(r, "Oil puddle", new Vector3(-.08f, .004f, .7f), .17f, .006f, oil);
            WetFloorSign(r, new Vector3(.72f, 0f, .42f), -30f);
        }

        private static void WetFloorSign(Transform parent, Vector3 p, float yaw)
        {
            var sign = WeaponModelFactory.Root(parent, "Wet floor sign");
            sign.localPosition = p; sign.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var yellow = M("SignYellow", new Color(.98f, .8f, .06f), .45f);
            B(sign, "Sign leaf", new Vector3(0f, .31f, .075f), new Vector3(.3f, .62f, .012f), yellow, new Vector3(-13f, 0f, 0f), .01f);
            B(sign, "Sign leaf", new Vector3(0f, .31f, -.075f), new Vector3(.3f, .62f, .012f), yellow, new Vector3(13f, 0f, 0f), .01f);
            Write(sign, "CAUTION", new Vector3(0f, .49f, .043f), .24f, new Color(.08f, .07f, .05f), new Vector3(13f, 180f, 0f));
            Write(sign, "WET\nFLOOR", new Vector3(0f, .28f, .09f), .24f, new Color(.08f, .07f, .05f), new Vector3(13f, 180f, 0f));
        }

        // THE BILL: a Wal-Debt till with the receipt still printing, up over the front, down to the floor, then folded into a heap
        // and trailing off. Everything on it can be read from a few steps back.
        private static void Receipt(Transform r)
        {
            var body = M("TillBody", new Color(.12f, .13f, .15f), .4f);
            var paper = M("Paper", Paper, .15f);
            var ink = new Color(.1f, .1f, .13f);
            const float z = -.42f, w = .5f;
            B(r, "Till stand", new Vector3(0f, .46f, z), new Vector3(.56f, .92f, .46f), body, default, .02f);
            B(r, "Stand foot", new Vector3(0f, .02f, z), new Vector3(.66f, .04f, .54f), body, default, .01f);
            B(r, "Till", new Vector3(0f, 1f, z - .02f), new Vector3(.52f, .16f, .4f), M("TillGrey", new Color(.72f, .73f, .74f), .45f), default, .02f);
            B(r, "Till screen", new Vector3(-.14f, 1.13f, z - .12f), new Vector3(.2f, .14f, .03f), body, new Vector3(-20f, 0f, 0f), .01f);
            B(r, "Till display", new Vector3(-.14f, 1.13f, z - .103f), new Vector3(.17f, .11f, .004f), M("TillDisplay", new Color(.25f, .75f, .45f), .6f, 0f, 1.3f), new Vector3(-20f, 0f, 0f), .002f);
            B(r, "Printer", new Vector3(.1f, 1.1f, z + .02f), new Vector3(.3f, .08f, .26f), body, default, .012f);
            // Up out of the printer and over the front edge, then straight down the front of the stand.
            float fallFrom = 1.14f;
            for (int i = 0; i < 6; i++)
            {
                float a = i / 5f * 90f;
                B(r, "Receipt curl", new Vector3(.1f, fallFrom + Mathf.Sin(a * Mathf.Deg2Rad) * .05f, z + .13f + i * .027f), new Vector3(w, .003f, .035f), paper, new Vector3(a, 0f, 0f), .001f);
            }
            float fz = z + .29f;
            B(r, "Receipt fall", new Vector3(.1f, .59f, fz), new Vector3(w, 1.12f, .004f), paper, default, .001f);
            float tz = fz + .006f;
            Write(r, "WAL-DEBT\nPHARMACY", new Vector3(.1f, 1.03f, tz), .42f, ink, Front);
            Write(r, "BABY OIL ......... x1000\nCANDLES ........... x400\nLUBE, ASSORTED .... x300\nNDA PADS ........... x99\nCIROQUE ........... x300\nPINK ANYTHING ..... x12", new Vector3(.1f, .78f, tz), .45f, ink, Front);
            Write(r, "TOTAL  $ OOF", new Vector3(.1f, .59f, tz), .4f, ink, Front);
            Text(r, "PAID IN CASH", new Vector3(.1f, .49f, tz + .002f), .0145f, new Color(.78f, .08f, .08f), new Vector3(0f, 180f, -7f));
            // Folded where it lands, the heap growing toward the front.
            for (int i = 0; i < 24; i++)
            {
                float y = .012f + i * .017f;
                float spread = 1f - i / 28f;
                B(r, "Receipt fold", new Vector3(.08f + Jitter(.12f * spread, i), y, z + .6f + Jitter(.12f * spread, i, 3)), new Vector3(w, .003f, .62f * spread + .12f), paper, new Vector3(Jitter(4f, i, 1), Jitter(55f, i, 2), Jitter(4f, i, 4)), .001f);
            }
            // And away across the floor: it just keeps going.
            for (int i = 0; i < 9; i++)
                B(r, "Receipt tail", new Vector3(-.28f - i * .045f + Jitter(.02f, i, 5), .006f, z + .58f + i * .1f), new Vector3(w * .92f, .003f, .13f), paper, new Vector3(0f, 26f + Jitter(10f, i, 6), 0f), .001f);
        }

        // THE TAPES: the school AV cart nobody can say no to. A CRT on top playing static with the REC light on, a VCR under it, and
        // every shelf stacked with VHS tapes. The tape in the player has a label in red.
        private static void Tapes(Transform r)
        {
            var steel = M("CartSteel", new Color(.42f, .44f, .47f), .55f, .8f);
            var shelf = M("CartShelf", new Color(.17f, .18f, .2f), .35f);
            foreach (float x in new[] { -.38f, .38f }) foreach (float z in new[] { -.25f, .25f })
            {
                C(r, "Cart post", new Vector3(x, .56f, z), .016f, 1f, steel);
                C(r, "Caster", new Vector3(x, .04f, z), .04f, .03f, M("Rubber", new Color(.03f, .03f, .035f), .25f), new Vector3(0f, 0f, 90f));
            }
            foreach (float y in new[] { .16f, .58f, 1.04f }) B(r, "Cart shelf", new Vector3(0f, y, 0f), new Vector3(.84f, .03f, .58f), shelf, default, .006f);
            // The set.
            var shell = M("TvShell", new Color(.15f, .14f, .13f), .32f);
            B(r, "CRT body", new Vector3(0f, 1.32f, -.02f), new Vector3(.72f, .54f, .52f), shell, default, .04f);
            B(r, "CRT back", new Vector3(0f, 1.3f, -.32f), new Vector3(.46f, .36f, .16f), shell, default, .04f);
            B(r, "CRT bezel", new Vector3(-.05f, 1.32f, .245f), new Vector3(.56f, .45f, .02f), M("TvBezel", new Color(.05f, .05f, .05f), .4f), default, .02f);
            B(r, "CRT screen", new Vector3(-.05f, 1.32f, .257f), new Vector3(.5f, .39f, .01f), M("Static", new Color(.42f, .46f, .52f), .6f, 0f, .75f), default, .03f);
            for (int i = 0; i < 12; i++)
                B(r, "Static line", new Vector3(-.05f + Jitter(.13f, i), 1.17f + i * .03f, .263f), new Vector3(.18f + R(i, 2) * .24f, .007f, .002f), M("StaticDark", new Color(.2f, .22f, .25f), .5f, 0f, .5f), default, .001f);
            B(r, "REC dot", new Vector3(-.24f, 1.47f, .265f), new Vector3(.024f, .024f, .002f), M("RecRed", new Color(1f, .12f, .1f), .5f, 0f, 3f), default, .011f);
            Write(r, "REC", new Vector3(-.17f, 1.47f, .267f), .08f, new Color(1f, .2f, .18f), Front);
            Write(r, "HALLWAY 3   03:14 AM", new Vector3(-.05f, 1.17f, .267f), .4f, new Color(.5f, 1f, .6f), Front);
            for (int i = 0; i < 2; i++) C(r, "Knob", new Vector3(.27f, 1.4f - i * .11f, .25f), .026f, .024f, M("Knob", new Color(.62f, .62f, .62f), .5f, .6f), new Vector3(90f, 0f, 0f));
            // The VCR, a tape half in.
            B(r, "VCR", new Vector3(0f, .655f, 0f), new Vector3(.6f, .12f, .4f), M("VcrBlack", new Color(.07f, .07f, .08f), .4f), default, .008f);
            B(r, "VCR clock", new Vector3(.16f, .655f, .203f), new Vector3(.16f, .04f, .002f), M("Led", new Color(.25f, .55f, 1f), .5f, 0f, 2.2f), default, .001f);
            Write(r, "12:00", new Vector3(.16f, .655f, .206f), .11f, new Color(.7f, .9f, 1f), Front);
            // The tape nobody is meant to see: big, on top of the VCR, facing out.
            var hot = Vhs(r, new Vector3(-.13f, .738f, .1f), new Vector3(-60f, 4f, 0f), null);
            B(hot, "Hot label", new Vector3(0f, .0135f, .012f), new Vector3(.16f, .001f, .06f), M("LabelWhite", new Color(.95f, .95f, .92f), .2f), default, .001f);
            Text(hot, "DO NOT ERASE", new Vector3(0f, .015f, .012f), .004f, new Color(.85f, .05f, .05f), Up);
            // Stacks of tapes, standing and lying, on both lower shelves.
            for (int i = 0; i < 7; i++) Vhs(r, new Vector3(.2f + Jitter(.012f, i), .73f + i * .027f, .02f + Jitter(.014f, i, 1)), new Vector3(0f, Jitter(9f, i, 2), 0f), null);
            for (int i = 0; i < 8; i++) Vhs(r, new Vector3(-.3f + i * .085f, .24f, .02f), new Vector3(0f, 90f + Jitter(3f, i, 3), 90f), null);
            for (int i = 0; i < 5; i++) Vhs(r, new Vector3(.26f + Jitter(.01f, i, 4), .19f + i * .027f, .12f), new Vector3(0f, Jitter(14f, i, 5), 0f), null);
        }

        // THE MOUNTAIN: a literal mountain of NDAs taller than you are, sticky tabs out of every ream, with a summit flag planted in
        // it and a giant gold novelty pen resting on the slope.
        private static void Ndas(Transform r)
        {
            var paperA = M("Paper", Paper, .1f);
            var paperB = M("PaperOld", new Color(.91f, .89f, .82f), .1f);
            var cover = M("Cover", new Color(.86f, .8f, .62f), .12f);
            var tab = M("StickyTab", new Color(.98f, .86f, .18f), .25f);
            var tabRed = M("StickyRed", new Color(.86f, .16f, .14f), .25f);
            const float cell = .24f, peak = 1.68f, reach = .92f;
            int id = 0;
            for (int gx = -3; gx <= 3; gx++)
                for (int gz = -2; gz <= 2; gz++)
                {
                    float x = gx * cell * .96f, z = gz * cell * 1.05f;
                    float d = new Vector2(x, z * 1.15f).magnitude;
                    float height = peak * Mathf.Pow(Mathf.Clamp01(1f - d / reach), .85f);
                    if (height < .04f) continue;
                    id++;
                    int chunks = Mathf.Clamp(Mathf.CeilToInt(height / .075f), 1, 22);
                    for (int k = 0; k < chunks; k++)
                    {
                        float ream = height / chunks;
                        B(r, "NDA ream", new Vector3(x + Jitter(.016f, id, k), ream * (k + .5f), z + Jitter(.016f, id, k + 40)), new Vector3(cell - .012f, ream - .003f, cell * 1.18f - .012f),
                            (k + id) % 3 == 0 ? paperB : paperA, new Vector3(Jitter(1f, id, k + 70), Jitter(9f, id, k + 80), Jitter(1f, id, k + 90)), .0015f);
                        if (R(id, k + 100) < .16f)
                            B(r, "Sign here tab", new Vector3(x + (gx >= 0 ? 1f : -1f) * (cell * .5f + .012f), ream * (k + .5f), z + Jitter(.05f, id, k)), new Vector3(.03f, .012f, .05f), R(id, k + 130) < .5f ? tab : tabRed, default, .001f);
                    }
                    B(r, "NDA cover", new Vector3(x, height + .002f, z), new Vector3(cell - .012f, .004f, cell * 1.18f - .012f), cover, new Vector3(0f, Jitter(6f, id, 200), 0f), .001f);
                }
            var red = new Color(.82f, .05f, .05f);
            // The front faces, stamped large.
            B(r, "Front sheet", new Vector3(0f, .46f, .68f), new Vector3(.66f, .34f, .004f), M("LabelWhite", new Color(.95f, .95f, .92f), .2f), new Vector3(-28f, 0f, 0f), .001f);
            Write(r, "CONFIDENTIAL", new Vector3(0f, .5f, .673f), .58f, red, new Vector3(28f, 180f, 0f));
            Write(r, "SIGN HERE  x3", new Vector3(0f, .39f, .735f), .46f, new Color(.15f, .15f, .2f), new Vector3(28f, 180f, 0f));
            // Summit flag.
            C(r, "Flag pole", new Vector3(0f, peak + .19f, 0f), .009f, .42f, M("FlagPole", new Color(.8f, .8f, .82f), .6f, .7f));
            B(r, "Flag", new Vector3(.15f, peak + .32f, 0f), new Vector3(.28f, .16f, .004f), M("FlagRed", new Color(.8f, .08f, .07f), .25f), default, .001f);
            Write(r, "NDA", new Vector3(.15f, peak + .32f, .004f), .2f, Color.white, Front);
            // The pen, as long as an arm, resting on the slope.
            var gold = M("Gold", Gold, .7f, .5f, .1f);
            C(r, "Giant pen", new Vector3(.5f, .62f, .32f), .032f, 1.15f, gold, new Vector3(38f, 0f, -35f));
            L(r, "Pen nib", new[] { new Vector2(0f, -.1f), new Vector2(.031f, 0f), new Vector2(0f, 0f) }, M("PenNib", new Color(.1f, .1f, .12f), .7f, .8f), new Vector3(.82f, .16f, .73f), new Vector3(38f, 0f, -35f));
        }

        // THE CART: a shopping cart heaped over the top with flip phones, every screen lit, and a cardboard sign on the front.
        private static void Burners(Transform r)
        {
            var wire = M("CartWire", new Color(.72f, .74f, .76f), .7f, .85f);
            var plastic = M("CartPlastic", new Color(.75f, .1f, .08f), .4f);
            const float wide = .27f, deep = .46f, lo = .42f, hi = .86f;
            void Rod(Vector3 a, Vector3 b, float radius = .006f)
            {
                Vector3 d = b - a; float length = d.magnitude;
                var rod = C(r, "Cart wire", (a + b) * .5f, radius, length, wire);
                rod.localRotation = Quaternion.FromToRotation(Vector3.up, d / length);
            }
            float Taper(float y) => Mathf.Lerp(.82f, 1f, Mathf.InverseLerp(lo, hi, y));
            for (int i = 0; i <= 8; i++)
            {
                float z = -deep + i * deep * 2f / 8f;
                foreach (float s in new[] { -1f, 1f }) Rod(new Vector3(s * wide * Taper(lo), lo, z * Taper(lo)), new Vector3(s * wide, hi, z));
                Rod(new Vector3(-wide * Taper(lo), lo, z * Taper(lo)), new Vector3(wide * Taper(lo), lo, z * Taper(lo)));
            }
            for (int i = 0; i <= 5; i++)
            {
                float x = -wide + i * wide * 2f / 5f;
                foreach (float s in new[] { -1f, 1f }) Rod(new Vector3(x * Taper(lo), lo, s * deep * Taper(lo)), new Vector3(x, hi, s * deep));
                Rod(new Vector3(x * Taper(lo), lo, -deep * Taper(lo)), new Vector3(x * Taper(lo), lo, deep * Taper(lo)));
            }
            foreach (float y in new[] { .58f, .72f, hi })
            {
                float t = Taper(y);
                foreach (float s in new[] { -1f, 1f })
                {
                    Rod(new Vector3(s * wide * t, y, -deep * t), new Vector3(s * wide * t, y, deep * t), .008f);
                    Rod(new Vector3(-wide * t, y, s * deep * t), new Vector3(wide * t, y, s * deep * t), .008f);
                }
            }
            // Legs, wheels and the handle.
            foreach (float s in new[] { -1f, 1f })
            {
                Rod(new Vector3(s * wide * .82f, lo, deep * .78f), new Vector3(s * .22f, .08f, .4f), .012f);
                Rod(new Vector3(s * wide * .82f, lo, -deep * .78f), new Vector3(s * .22f, .08f, -.4f), .012f);
                Rod(new Vector3(s * wide, hi, -deep), new Vector3(s * wide, 1f, -deep - .1f), .012f);
                foreach (float z in new[] { -.4f, .4f })
                    C(r, "Wheel", new Vector3(s * .22f, .05f, z), .05f, .03f, M("Rubber", new Color(.03f, .03f, .035f), .25f), new Vector3(0f, 0f, 90f));
            }
            Rod(new Vector3(-.22f, .08f, -.4f), new Vector3(.22f, .08f, -.4f), .01f);
            Rod(new Vector3(-.22f, .08f, .4f), new Vector3(.22f, .08f, .4f), .01f);
            C(r, "Handle", new Vector3(0f, 1f, -deep - .1f), .018f, wide * 2f + .04f, plastic, new Vector3(0f, 0f, 90f));
            // The heap: flip phones packed in the basket, then a mound well over the rim.
            var silver = M("PhoneSilver", new Color(.62f, .63f, .66f), .6f, .35f);
            var red = M("PhoneRed", new Color(.62f, .08f, .07f), .55f);
            for (int i = 0; i < 95; i++)
            {
                float u = R(i, 1), v = R(i, 2), layer = R(i, 3);
                float rim = Mathf.Max(0f, 1f - new Vector2((u - .5f) * 2f, (v - .5f) * 2f).magnitude);
                float y = Mathf.Lerp(lo + .05f, hi - .02f + rim * .5f, layer);
                var phone = FlipPhone(r, new Vector3((u - .5f) * wide * 1.8f, y, (v - .5f) * deep * 1.85f), new Vector3(R(i, 4) * 180f - 90f, R(i, 5) * 360f, R(i, 6) * 180f - 90f));
                phone.localScale = Vector3.one * 1.55f;
                if (i % 3 == 1) phone.GetComponent<Renderer>().sharedMaterial = silver;
                else if (i % 7 == 2) phone.GetComponent<Renderer>().sharedMaterial = red;
            }
            // The sign, cable-tied to the front.
            B(r, "Cardboard sign", new Vector3(0f, .66f, deep + .025f), new Vector3(.5f, .32f, .008f), M("Carton", new Color(.67f, .51f, .32f), .15f), new Vector3(0f, 0f, -2f), .003f);
            Text(r, "NEW NEW PHONE", new Vector3(0f, .72f, deep + .032f), .0074f, new Color(.08f, .06f, .05f), new Vector3(0f, 180f, 2f));
            Text(r, "WHO DIS?", new Vector3(0f, .61f, deep + .032f), .0145f, new Color(.7f, .07f, .05f), new Vector3(0f, 180f, 2f));
        }

        // THE LIST: a white host stand between velvet ropes, the guest list unrolling off it down to the floor. Every name on it has
        // been blacked out, and it's stamped in red. A champagne bucket on the stand, because of course.
        private static void GuestList(Transform r)
        {
            var white = M("WhiteLacquer", new Color(.93f, .92f, .9f), .75f);
            var gold = M("Gold", Gold, .7f, .5f, .1f);
            var paper = M("Vellum", new Color(.97f, .95f, .86f), .2f);
            var redact = M("Redacted", new Color(.03f, .03f, .035f), .2f);
            const float z = -.18f;
            B(r, "Host stand", new Vector3(0f, .52f, z), new Vector3(.62f, 1.04f, .42f), white, default, .02f);
            B(r, "Stand top", new Vector3(0f, 1.05f, z - .02f), new Vector3(.68f, .03f, .46f), white, new Vector3(8f, 0f, 0f), .01f);
            B(r, "Gold trim", new Vector3(0f, .05f, z), new Vector3(.64f, .03f, .44f), gold, default, .004f);
            B(r, "Gold trim", new Vector3(0f, .97f, z), new Vector3(.64f, .02f, .44f), gold, default, .004f);
            // The scroll: its roll on top, the sheet down the front, then pooled at the foot.
            const float w = .54f;
            float sz = z + .24f;
            C(r, "Scroll roll", new Vector3(0f, 1.1f, z + .13f), .055f, w + .03f, paper, new Vector3(0f, 0f, 90f));
            foreach (float s in new[] { -1f, 1f }) C(r, "Roll knob", new Vector3(s * (w * .5f + .04f), 1.1f, z + .13f), .022f, .05f, gold, new Vector3(0f, 0f, 90f));
            B(r, "Scroll sheet", new Vector3(0f, .55f, sz), new Vector3(w, 1.1f, .004f), paper, default, .001f);
            float t = sz + .005f;
            Write(r, "WHITE PARTY", new Vector3(0f, .985f, t), .42f, new Color(.66f, .5f, .14f), Front);
            Write(r, "GUEST LIST", new Vector3(0f, .91f, t), .3f, new Color(.15f, .15f, .18f), Front);
            for (int i = 0; i < 12; i++)
                B(r, "Blacked out name", new Vector3(Jitter(.03f, i), .84f - i * .056f, t), new Vector3(.3f + R(i, 7) * .13f, .026f, .002f), redact, default, .001f);
            Text(r, "REDACTED", new Vector3(.02f, .56f, t + .003f), .019f, new Color(.82f, .05f, .05f), new Vector3(0f, 180f, -13f));
            Write(r, "ALL WHITE. NO PHONES. NO QUESTIONS.", new Vector3(0f, .1f, t), .46f, new Color(.25f, .25f, .28f), Front);
            for (int i = 0; i < 9; i++)
                B(r, "Scroll pool", new Vector3(Jitter(.08f, i, 2), .008f + i * .012f, sz + .2f + i * .03f + Jitter(.04f, i, 3)), new Vector3(w, .003f, .4f - i * .018f), paper, new Vector3(Jitter(3f, i), Jitter(26f, i, 4), Jitter(3f, i, 5)), .001f);
            // Velvet ropes either side.
            var velvet = M("Velvet", new Color(.5f, .03f, .06f), .25f);
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 post = new Vector3(s * 1.04f, 0f, z + .24f);
                L(r, "Rope stanchion", new[] { new Vector2(0f, 0f), new Vector2(.13f, 0f), new Vector2(.13f, .018f), new Vector2(.028f, .04f), new Vector2(.02f, .9f), new Vector2(.04f, .93f), new Vector2(.03f, .98f), new Vector2(0f, .99f) }, gold, post);
                Vector3 from = new Vector3(s * .33f, .86f, z + .2f), to = post + Vector3.up * .9f;
                Vector3 last = from;
                for (int i = 1; i <= 8; i++)
                {
                    float k = i / 8f;
                    Vector3 next = Vector3.Lerp(from, to, k) + Vector3.down * (Mathf.Sin(k * Mathf.PI) * .17f);
                    var seg = C(r, "Velvet rope", (last + next) * .5f, .017f, (next - last).magnitude + .012f, velvet);
                    seg.localRotation = Quaternion.FromToRotation(Vector3.up, (next - last).normalized);
                    last = next;
                }
            }
            // Bucket and bottle on the stand.
            var silver = M("Silver", new Color(.85f, .86f, .88f), .75f, .5f, .05f);
            L(r, "Champagne bucket", new[] { new Vector2(0f, 0f), new Vector2(.08f, 0f), new Vector2(.09f, .02f), new Vector2(.105f, .17f), new Vector2(.115f, .19f), new Vector2(.1f, .19f), new Vector2(.09f, .04f), new Vector2(0f, .04f) }, silver, new Vector3(-.2f, 1.07f, z - .08f));
            B(r, "Ice", new Vector3(-.2f, 1.235f, z - .08f), new Vector3(.15f, .03f, .15f), M("Ice", new Color(.85f, .93f, 1f), .95f), new Vector3(0f, 20f, 0f), .02f);
            L(r, "Champagne bottle", new[] { new Vector2(0f, 0f), new Vector2(.036f, 0f), new Vector2(.038f, .15f), new Vector2(.016f, .21f), new Vector2(.012f, .28f), new Vector2(0f, .28f) }, M("BottleGreen", new Color(.05f, .16f, .08f), .9f), new Vector3(-.2f, 1.12f, z - .08f), new Vector3(-10f, 0f, 6f));
        }

        // THE 360 DEAL: a game-show prize wheel, taller than a guest, where every slice is the label's and the artist's is a sliver.
        // A gold record for the hub, bulbs round the marquee, and the wheel creeps round on its own.
        private static void DealWheel(Transform r)
        {
            var frame = M("WheelFrame", new Color(.09f, .08f, .1f), .55f, .4f);
            var gold = M("Gold", Gold, .7f, .5f, .1f);
            const float radius = .72f, hub = 1.02f;
            B(r, "Wheel base", new Vector3(0f, .03f, 0f), new Vector3(1.5f, .06f, .86f), frame, default, .012f);
            foreach (float s in new[] { -1f, 1f })
            {
                B(r, "Wheel leg", new Vector3(s * .36f, .54f, -.12f), new Vector3(.08f, 1.04f, .08f), frame, new Vector3(0f, 0f, s * 19f), .01f);
                B(r, "Back brace", new Vector3(s * .36f, .4f, -.32f), new Vector3(.05f, .8f, .05f), frame, new Vector3(-22f, 0f, s * 19f), .008f);
            }
            B(r, "Axle block", new Vector3(0f, hub, -.08f), new Vector3(.2f, .2f, .1f), frame, default, .01f);
            var spinner = WeaponModelFactory.Root(r, "Spinner");
            spinner.localPosition = new Vector3(0f, hub, 0f);
            Color[] slices = { new Color(.7f, .07f, .06f), new Color(.08f, .08f, .1f), new Color(.72f, .55f, .17f), new Color(.08f, .08f, .1f) };
            const int count = 8;
            const float sliver = 8f, full = (360f - sliver) / count;
            float angle = 0f;
            for (int i = 0; i <= count; i++)
            {
                bool you = i == count;
                float sweep = you ? sliver : full;
                var material = you ? M("SliceYou", new Color(.92f, .92f, .88f), .4f) : M("Slice" + i % 4, slices[i % 4], .55f);
                var points = new Vector2[8];
                points[0] = Vector2.zero;
                for (int k = 0; k < 7; k++)
                {
                    float a = (angle + sweep * k / 6f) * Mathf.Deg2Rad;
                    points[k + 1] = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * radius;
                }
                var part = WeaponModelFactory.Shape(spinner, "Evidence wheel slice " + i, points, .03f, "Hidden", new Vector3(0f, 0f, .03f));
                part.GetComponent<Renderer>().sharedMaterial = material;
                float mid = angle + sweep * .5f;
                Vector2 along = new Vector2(Mathf.Sin(mid * Mathf.Deg2Rad), Mathf.Cos(mid * Mathf.Deg2Rad));
                // Radial lettering, reading in toward the hub.
                string word = you ? "YOU" : i % 2 == 0 ? "LABEL" : "ALSO LABEL";
                Text(spinner, word, new Vector3(along.x * radius * (you ? .86f : .62f), along.y * radius * (you ? .86f : .62f), .05f), you ? .0042f : word.Length > 5 ? .0125f : .02f,
                    you || i % 4 == 2 ? new Color(.06f, .05f, .04f) : Color.white, new Vector3(0f, 180f, mid + 90f));
                angle += sweep;
            }
            // Pegs round the rim.
            for (int i = 0; i < 24; i++)
            {
                float a = i * 15f * Mathf.Deg2Rad;
                C(spinner, "Rim peg", new Vector3(Mathf.Sin(a) * (radius - .02f), Mathf.Cos(a) * (radius - .02f), .05f), .011f, .05f, gold, new Vector3(90f, 0f, 0f));
            }
            C(spinner, "Gold record", new Vector3(0f, 0f, .052f), .17f, .012f, gold, new Vector3(90f, 0f, 0f));
            C(spinner, "Record label", new Vector3(0f, 0f, .06f), .07f, .006f, M("RecordLabel", new Color(.85f, .1f, .1f)), new Vector3(90f, 0f, 0f));
            Write(spinner, "360", new Vector3(0f, 0f, .066f), .1f, Color.white, Front);
            // The arm that decides, which always lands on the same answer.
            B(r, "Pointer", new Vector3(0f, hub + radius + .06f, .08f), new Vector3(.07f, .16f, .02f), M("Pointer", new Color(.95f, .92f, .85f), .4f), default, .01f);
            // The marquee across the top.
            B(r, "Marquee", new Vector3(0f, hub + radius + .24f, -.02f), new Vector3(1.52f, .26f, .1f), frame, default, .02f);
            B(r, "Marquee face", new Vector3(0f, hub + radius + .24f, .032f), new Vector3(1.44f, .2f, .006f), M("MarqueeFace", new Color(.09f, .04f, .06f), .4f), default, .002f);
            Write(r, "SPIN THE 360 DEAL", new Vector3(0f, hub + radius + .24f, .038f), 1.2f, new Color(1f, .82f, .3f), Front);
            var bulb = M("Bulb", new Color(1f, .85f, .55f), .5f, 0f, 2.4f);
            for (int i = 0; i < 16; i++)
            {
                float x = -.72f + i * 1.44f / 15f;
                C(r, "Bulb", new Vector3(x, hub + radius + .36f, .03f), .014f, .02f, bulb, new Vector3(90f, 0f, 0f));
                C(r, "Bulb", new Vector3(x, hub + radius + .12f, .03f), .014f, .02f, bulb, new Vector3(90f, 0f, 0f));
            }
            // The small print, on a brass plate on the base.
            B(r, "Brass plate", new Vector3(0f, .17f, .3f), new Vector3(.86f, .17f, .012f), M("Brass", new Color(.75f, .58f, .28f), .7f, 1f), new Vector3(-16f, 0f, 0f), .004f);
            Write(r, "CERTIFIED 360 PLATINUM\nARTIST'S SHARE: 0%", new Vector3(0f, .17f, .309f), .74f, new Color(.08f, .05f, .03f), new Vector3(16f, 180f, 0f));
        }

        // THE DRIVE: not a drive. A server rack as tall as a door with every light going, a laptop on its shelf open at the folder, a
        // handwritten note on the front, and a shredder beside it, jammed solid.
        private static void ServerRack(Transform r)
        {
            var black = M("RackBlack", new Color(.04f, .042f, .05f), .45f, .3f);
            var unit = M("RackUnit", new Color(.1f, .105f, .115f), .55f, .5f);
            const float x0 = -.12f;
            B(r, "Rack side", new Vector3(x0 - .34f, 1f, 0f), new Vector3(.03f, 2f, .8f), black, default, .006f);
            B(r, "Rack side", new Vector3(x0 + .34f, 1f, 0f), new Vector3(.03f, 2f, .8f), black, default, .006f);
            B(r, "Rack back", new Vector3(x0, 1f, -.39f), new Vector3(.66f, 2f, .02f), black, default, .006f);
            B(r, "Rack top", new Vector3(x0, 2f, 0f), new Vector3(.7f, .03f, .82f), black, default, .006f);
            B(r, "Rack plinth", new Vector3(x0, .05f, 0f), new Vector3(.7f, .1f, .82f), black, default, .006f);
            var green = M("LedGreen", new Color(.2f, 1f, .4f), .5f, 0f, 3f);
            var amber = M("LedAmber", new Color(1f, .7f, .15f), .5f, 0f, 3f);
            var blue = M("Led", new Color(.2f, .55f, 1f), .5f, 0f, 3f);
            var vent = M("RackVent", new Color(.02f, .02f, .025f), .3f);
            for (int u = 0; u < 9; u++)
            {
                if (u == 4) continue;   // the shelf with the laptop
                float y = .22f + u * .2f;
                B(r, "Server", new Vector3(x0, y, .24f), new Vector3(.62f, .17f, .3f), unit, default, .004f);
                for (int v = 0; v < 3; v++) B(r, "Server vent", new Vector3(x0 + .14f, y - .05f + v * .05f, .392f), new Vector3(.26f, .012f, .002f), vent, default, .001f);
                for (int l = 0; l < 10; l++)
                {
                    float roll = R(u * 13 + 1, l + 3);
                    var led = roll < .6f ? green : roll < .85f ? amber : blue;
                    B(r, "Server light", new Vector3(x0 - .27f + l * .03f, y + .04f, .392f), new Vector3(.012f, .012f, .002f), led, default, .001f);
                    B(r, "Server light", new Vector3(x0 - .27f + l * .03f, y - .03f, .392f), new Vector3(.012f, .012f, .002f), R(u + 40, l) < .5f ? green : amber, default, .001f);
                }
            }
            // The fold-out shelf and the laptop, open at the folder.
            float shelf = .22f + 4 * .2f - .07f;
            B(r, "Rack shelf", new Vector3(x0, shelf, .2f), new Vector3(.62f, .018f, .46f), unit, default, .003f);
            var alu = M("Aluminium", new Color(.55f, .56f, .58f), .7f, .9f);
            B(r, "Laptop base", new Vector3(x0, shelf + .02f, .26f), new Vector3(.34f, .016f, .24f), alu, default, .006f);
            B(r, "Laptop lid", new Vector3(x0, shelf + .13f, .14f), new Vector3(.34f, .22f, .01f), alu, new Vector3(-8f, 0f, 0f), .006f);
            B(r, "Laptop screen", new Vector3(x0, shelf + .13f, .147f), new Vector3(.31f, .19f, .002f), M("ScreenBlue", new Color(.15f, .3f, .55f), .6f, 0f, 1.4f), new Vector3(-8f, 0f, 0f), .001f);
            B(r, "Folder icon", new Vector3(x0, shelf + .19f, .143f), new Vector3(.05f, .035f, .002f), M("FolderIcon", new Color(1f, .8f, .3f), .3f, 0f, 1.2f), new Vector3(-8f, 0f, 0f), .002f);
            Write(r, "tax stuff\n(NOT tax stuff)", new Vector3(x0, shelf + .11f, .153f), .25f, Color.white, new Vector3(8f, 180f, 0f));
            // The note: big, yellow, and not helping.
            B(r, "Sticky note", new Vector3(x0 + .12f, 1.88f, .395f), new Vector3(.26f, .2f, .002f), M("StickyTab", new Color(.98f, .86f, .18f), .25f), new Vector3(0f, 0f, -4f), .001f);
            Text(r, "TAX STUFF\ndo not open\n(seriously)", new Vector3(x0 + .12f, 1.88f, .398f), .0068f, new Color(.12f, .1f, .2f), new Vector3(0f, 180f, 4f));
            // Cables spilling out of the top and back down the side.
            var cable = M("Rubber", new Color(.03f, .03f, .035f), .25f);
            for (int i = 0; i < 5; i++)
            {
                float from = x0 + .33f;
                Vector3 last = new Vector3(from, 1.9f - i * .1f, .2f - i * .05f);
                for (int k = 1; k <= 8; k++)
                {
                    Vector3 next = new Vector3(from + .03f + Mathf.Sin(k * .8f + i) * .03f + i * .012f, 1.9f - i * .1f - k * .21f, .2f - i * .05f + Mathf.Cos(k * .6f + i) * .03f);
                    if (next.y < .02f) break;
                    var seg = C(r, "Cable", (last + next) * .5f, .007f + (i % 2) * .002f, (next - last).magnitude + .008f, cable);
                    seg.localRotation = Quaternion.FromToRotation(Vector3.up, (next - last).normalized);
                    last = next;
                }
            }
            // The shredder, in over its head.
            var bin = M("BinGrey", new Color(.26f, .27f, .29f), .4f);
            var paper = M("Paper", Paper, .15f);
            B(r, "Shredder bin", new Vector3(.46f, .3f, .08f), new Vector3(.32f, .6f, .26f), bin, default, .012f);
            B(r, "Shredder head", new Vector3(.46f, .64f, .08f), new Vector3(.34f, .08f, .28f), M("VcrBlack", new Color(.07f, .07f, .08f), .4f), default, .012f);
            B(r, "Stuck page", new Vector3(.46f, .78f, .08f), new Vector3(.21f, .22f, .004f), paper, new Vector3(-6f, 0f, 3f), .001f);
            Write(r, "2019\nRETURNS", new Vector3(.46f, .8f, .092f), .14f, new Color(.2f, .2f, .24f), new Vector3(6f, 180f, -3f));
            Write(r, "SHRED", new Vector3(.46f, .4f, .212f), .18f, new Color(.9f, .9f, .9f), Front);
            for (int i = 0; i < 26; i++)
                B(r, "Paper strip", new Vector3(.46f + Jitter(.23f, i), .006f + R(i, 3) * .03f, .08f + Jitter(.34f, i, 2)), new Vector3(.012f, .002f, .2f), paper, new Vector3(0f, R(i, 4) * 180f, 0f), .001f);
        }

        // Every part with the same material becomes one mesh, so a prop of a thousand pieces is a few draw calls. Lettering and the
        // wheel's spinner (merged on their own) stay as they are.
        private static void Merge(Transform root, Transform skip)
        {
            var groups = new Dictionary<Material, List<CombineInstance>>();
            var worldToRoot = root.worldToLocalMatrix;
            var parts = new List<MeshFilter>();
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.GetComponent<TextMesh>() != null || (skip != null && filter.transform.IsChildOf(skip))) continue;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (renderer == null || filter.sharedMesh == null) continue;
                if (!groups.TryGetValue(renderer.sharedMaterial, out var list)) groups[renderer.sharedMaterial] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = filter.sharedMesh, transform = worldToRoot * filter.transform.localToWorldMatrix });
                parts.Add(filter);
            }
            foreach (var part in parts)
            {
                var go = part.gameObject;
                Object.DestroyImmediate(go.GetComponent<MeshRenderer>());
                Object.DestroyImmediate(part);
                Prune(go.transform, root);
            }
            foreach (var pair in groups)
            {
                var mesh = new Mesh { name = root.name + " " + pair.Key.name };
                int vertices = 0;
                foreach (var c in pair.Value) vertices += c.mesh.vertexCount;
                if (vertices > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.CombineMeshes(pair.Value.ToArray(), true, true);
                mesh.RecalculateBounds();
                var merged = WeaponModelFactory.Root(root, "Merged " + pair.Key.name);
                merged.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = merged.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = pair.Key;
                bool glass = pair.Key == WeaponModelFactory.Material("Glass");
                renderer.shadowCastingMode = glass ? ShadowCastingMode.Off : ShadowCastingMode.On;
            }
        }

        // A part left with nothing on it and nothing under it goes, and so does whatever only held it.
        private static void Prune(Transform t, Transform root)
        {
            while (t != null && t != root && t.childCount == 0 && t.GetComponents<Component>().Length == 1)
            {
                var parent = t.parent;
                Object.DestroyImmediate(t.gameObject);
                t = parent;
            }
        }

        // ---------------------------------------------------------------- shared pieces
        private static Transform BabyOil(Transform parent, Vector3 p, float yaw)
        {
            var r = WeaponModelFactory.Root(parent, "Baby oil bottle");
            r.localPosition = p; r.localRotation = Quaternion.Euler(0f, yaw, 0f); r.localScale = Vector3.one * 1.15f;
            L(r, "Baby oil body", new[] { new Vector2(0f, 0f), new Vector2(.033f, 0f), new Vector2(.036f, .01f), new Vector2(.036f, .15f), new Vector2(.03f, .18f), new Vector2(.016f, .2f), new Vector2(0f, .2f) },
                M("BabyOil", new Color(1f, .78f, .42f), .92f), default, default, 10);
            C(r, "Blue cap", new Vector3(0f, .215f, 0f), .017f, .03f, M("BlueCap", new Color(.23f, .51f, .85f), .5f));
            B(r, "Bottle label", new Vector3(0f, .08f, .036f), new Vector3(.05f, .08f, .002f), M("LabelWhite", new Color(.95f, .95f, .92f), .2f), default, .001f);
            return r;
        }

        private static Transform Vhs(Transform parent, Vector3 p, Vector3 euler, string label)
        {
            var t = B(parent, "VHS tape", p, new Vector3(.188f, .025f, .104f), M("VhsBlack", new Color(.04f, .04f, .045f), .5f), euler, .003f);
            B(t, "VHS label", new Vector3(0f, .0128f, .015f), new Vector3(.15f, .001f, .045f), M("Paper", Paper, .15f), default, .001f);
            if (label != null) Text(t, label, new Vector3(0f, .014f, .015f), .0042f, new Color(.1f, .1f, .3f), Up);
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
        private static Transform L(Transform parent, string name, Vector2[] profile, Material material, Vector3 p = default, Vector3 euler = default, int sides = 24)
        {
            var t = WeaponModelFactory.Lathe(parent, "Evidence " + name, profile, "Hidden", p, euler, sides);
            t.GetComponent<Renderer>().sharedMaterial = material;
            return t;
        }

        private static TextMesh Text(Transform parent, string text, Vector3 p, float size, Color color, Vector3 euler)
        {
            var mesh = ReceiptWorldPresenter.Sign(parent, text, p, size, color);
            mesh.transform.localRotation = Quaternion.Euler(euler);
            return mesh;
        }

    }
}
