using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The knock-over barricades as parody party junk (BarricadeRules.Kinds), built standing: origin on the floor under the
    /// middle, the kind's width along x and depth along z, <c>height</c> up, front (the side it falls toward) at +z.
    /// No colliders; BarricadeWorldPresenter adds the one box that matters.
    /// </summary>
    public static class BarricadeModels
    {
        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

        public static Transform Build(int kind, float height, Transform parent)
        {
            var root = WeaponModelFactory.Root(parent, BarricadeRules.Name(kind));
            W = BarricadeRules.Width(kind); D = BarricadeRules.Depth(kind);
            switch (Mathf.Abs(kind) % BarricadeRules.Kinds.Length)
            {
                case 0: Display(root, height); break;
                case 1: Bookcase(root, height); break;
                case 2: Wardrobe(root, height); break;
                case 3: PressWall(root, height); break;
                case 4: Speakers(root, height); break;
                default: Fridge(root, height); break;
            }
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                if (Mathf.Max(renderer.bounds.size.x, Mathf.Max(renderer.bounds.size.y, renderer.bounds.size.z)) < .25f) renderer.shadowCastingMode = ShadowCastingMode.Off;
            return root;
        }

        // The piece being built (its kind's width and depth).
        private static float W, D;

        // CIROQUE DISPLAY: a store tower of vodka cases, navy and violet, the brand on every case, frosted bottles on top.
        private static void Display(Transform r, float h)
        {
            int tiers = Mathf.Clamp(Mathf.RoundToInt((h - .25f) / .34f), 3, 6);
            float tier = (h - .25f) / tiers;
            for (int i = 0; i < tiers; i++)
            {
                var colour = i % 2 == 0 ? M("CaseNavy", new Color(.07f, .1f, .3f), .35f) : M("CaseViolet", new Color(.32f, .1f, .42f), .35f);
                B(r, "Ciroque case", new Vector3((i % 2) * .02f - .01f, tier * (i + .5f), 0f), new Vector3(W - .02f, tier - .015f, D - .02f), colour, new Vector3(0f, (i % 3 - 1) * 1.5f, 0f));
                Text(r, "CIROQUE", new Vector3(0f, tier * (i + .55f), D * .5f + .002f), .014f, new Color(.85f, .88f, 1f), new Vector3(0f, 180f, 0f));
                Text(r, "PARTY SIZE · 12 x 1.75L", new Vector3(0f, tier * (i + .3f), D * .5f + .002f), .0055f, new Color(.7f, .72f, .85f), new Vector3(0f, 180f, 0f));
            }
            float top = tiers * tier;
            for (int i = 0; i < 4; i++)
                WeaponModelFactory.Lathe(r, "Ciroque bottle", new[] { new Vector2(0f, 0f), new Vector2(.05f, 0f), new Vector2(.055f, .16f), new Vector2(.03f, .2f), new Vector2(.018f, .24f), new Vector2(0f, .24f) }, "Hidden",
                    new Vector3(-W * .36f + i * W * .24f, top, 0f)).GetComponent<Renderer>().sharedMaterial = M("FrostedBlue", new Color(.6f, .72f, 1f), .9f, 0f, .25f);
            var header = B(r, "Header card", new Vector3(0f, top + .14f, -.1f), new Vector3(W, .26f, .02f), M("HeaderWhite", new Color(.95f, .95f, .97f), .2f));
            Text(header, "ULTRA PREMIUM", new Vector3(0f, .05f, .011f), .011f, new Color(.32f, .1f, .42f), new Vector3(0f, 180f, 0f));
            Text(header, "DIDDY APPROVED", new Vector3(0f, -.05f, .011f), .0075f, new Color(.07f, .1f, .3f), new Vector3(0f, 180f, 0f));
        }

        // BOOKCASE OF NDAs: a walnut bookcase, every shelf packed with binders that all say NDA.
        private static void Bookcase(Transform r, float h)
        {
            var wood = M("Walnut", new Color(.3f, .17f, .09f), .3f);
            B(r, "Side", new Vector3(-W * .5f + .02f, h * .5f, 0f), new Vector3(.04f, h, D), wood);
            B(r, "Side", new Vector3(W * .5f - .02f, h * .5f, 0f), new Vector3(.04f, h, D), wood);
            B(r, "Back", new Vector3(0f, h * .5f, -D * .5f + .01f), new Vector3(W, h, .02f), wood);
            B(r, "Top", new Vector3(0f, h - .02f, 0f), new Vector3(W + .04f, .04f, D + .02f), wood);
            int shelves = Mathf.Clamp(Mathf.RoundToInt(h / .4f), 3, 5);
            float gap = (h - .08f) / shelves;
            Color[] palette = { new Color(.6f, .06f, .05f), new Color(.08f, .12f, .35f), new Color(.1f, .1f, .11f), new Color(.85f, .82f, .7f) };
            for (int s = 0; s < shelves; s++)
            {
                float y = .04f + s * gap;
                B(r, "Shelf", new Vector3(0f, y, 0f), new Vector3(W - .06f, .03f, D - .03f), wood);
                int binders = Mathf.FloorToInt((W - .12f) / .1f);
                for (int k = 0; k < binders; k++)
                {
                    float bh = gap * (.7f + ((k * 7 + s * 3) % 4) * .05f);
                    var colour = palette[(k + s) % palette.Length];
                    var binder = B(r, "NDA binder", new Vector3(-W * .5f + .1f + k * .1f, y + .015f + bh * .5f, .04f), new Vector3(.08f, bh, D - .16f), M("Binder" + ((k + s) % palette.Length), colour, .4f), new Vector3(0f, 0f, k == binders - 1 ? 12f : 0f));
                    Text(binder, "NDA", new Vector3(0f, .02f, (D - .16f) * .5f + .002f), .0065f, colour.grayscale > .5f ? new Color(.1f, .1f, .1f) : Color.white, new Vector3(0f, 180f, 90f));
                }
            }
            Text(r, "LEGAL (DO NOT READ)", new Vector3(0f, h - .02f, D * .5f + .012f), .0068f, new Color(.95f, .82f, .45f), new Vector3(0f, 180f, 0f));
        }

        // WARDROBE OF WHITE SUITS: an open lacquered armoire on a chrome rail of identical all-white suits.
        private static void Wardrobe(Transform r, float h)
        {
            var lacquer = M("Lacquer", new Color(.06f, .05f, .05f), .85f);
            var gold = M("Gold", new Color(1f, .76f, .3f), .85f, 1f);
            B(r, "Back", new Vector3(0f, h * .5f, -D * .5f + .015f), new Vector3(W, h, .03f), lacquer);
            B(r, "Side", new Vector3(-W * .5f + .02f, h * .5f, 0f), new Vector3(.04f, h, D), lacquer);
            B(r, "Side", new Vector3(W * .5f - .02f, h * .5f, 0f), new Vector3(.04f, h, D), lacquer);
            B(r, "Crown", new Vector3(0f, h - .03f, 0f), new Vector3(W + .06f, .06f, D + .04f), lacquer);
            B(r, "Base", new Vector3(0f, .04f, 0f), new Vector3(W + .02f, .08f, D + .02f), lacquer);
            WeaponModelFactory.Cylinder(r, "Rail " + W, new Vector3(0f, h - .2f, 0f), .012f, W - .06f, "Steel", new Vector3(0f, 0f, 90f));
            var white = M("WhiteSuit", new Color(.96f, .96f, .94f), .25f);
            float suit = Mathf.Min(1f, h - .4f);
            int suits = Mathf.FloorToInt((W - .1f) / .155f);
            for (int i = 0; i < suits; i++)
            {
                float x = -W * .5f + .13f + i * .155f;
                B(r, "Hanger", new Vector3(x, h - .24f, 0f), new Vector3(.02f, .06f, .3f), gold, default, .004f);
                B(r, "White jacket", new Vector3(x, h - .28f - suit * .3f, .02f), new Vector3(.12f, suit * .6f, .34f), white, new Vector3(0f, 0f, (i % 2 == 0 ? 2f : -2f)), .03f);
                B(r, "White trousers", new Vector3(x, h - .28f - suit * .78f, .02f), new Vector3(.1f, suit * .4f, .26f), white, default, .02f);
            }
            var plate = B(r, "Crown plate", new Vector3(0f, h - .03f, D * .5f + .03f), new Vector3(.62f, .05f, .006f), gold, default, .004f);
            Text(plate, "ALL WHITE EVERYTHING", new Vector3(0f, 0f, .0035f), .0058f, new Color(.08f, .05f, .02f), new Vector3(0f, 180f, 0f));
        }

        // STEP-AND-REPEAT WALL: the press backdrop from the red carpet, a steel frame on weighted feet with the sponsors
        // printed over and over (BAD BOI ENT., CIROQUE, SLIPPIN' & SLIPPIN'), a strip of red carpet at its foot.
        private static void PressWall(Transform r, float h)
        {
            var steel = M("FrameSteel", new Color(.18f, .18f, .2f), .6f, .8f);
            foreach (float x in new[] { -W * .5f + .03f, W * .5f - .03f })
            {
                B(r, "Upright", new Vector3(x, h * .5f, -D * .3f), new Vector3(.05f, h, .05f), steel);
                B(r, "Weighted foot", new Vector3(x, .04f, 0f), new Vector3(.12f, .08f, D), steel);
            }
            B(r, "Top bar", new Vector3(0f, h - .03f, -D * .3f), new Vector3(W, .05f, .05f), steel);
            var banner = B(r, "Banner", new Vector3(0f, h * .5f + .06f, -D * .3f + .035f), new Vector3(W - .1f, h - .2f, .015f), M("BannerWhite", new Color(.96f, .96f, .97f), .25f), default, .004f);
            string[] logos = { "BAD BOI ENT.", "CIROQUE", "SLIPPIN' & SLIPPIN'", "DIDDY SOUND" };
            Color[] inks = { new Color(.05f, .05f, .07f), new Color(.32f, .1f, .42f), new Color(.15f, .35f, .7f), new Color(.75f, .55f, .15f) };
            int rows = Mathf.Max(3, Mathf.FloorToInt((h - .3f) / .42f)), cols = Mathf.Max(2, Mathf.FloorToInt((W - .2f) / .62f));
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < cols; x++)
                {
                    int logo = (x + y * 2) % logos.Length;
                    float px = -((cols - 1) * .5f) * .62f + x * .62f + (y % 2) * .31f - .155f * (cols % 2 == 0 ? 0f : 1f);
                    Text(banner, logos[logo], new Vector3(Mathf.Clamp(px, -W * .5f + .35f, W * .5f - .35f), (h - .2f) * .5f - .25f - y * .42f, .009f), .0105f, inks[logo], new Vector3(0f, 180f, 0f));
                }
            B(r, "Red carpet", new Vector3(0f, .006f, D * .5f - .05f), new Vector3(W, .012f, .2f), M("RedCarpet", new Color(.55f, .03f, .04f), .1f));
        }

        // SPEAKER STACK: a DJ rig of black PA cabinets, big cones and horns, gaffer-taped DIDDY SOUND on every box.
        private static void Speakers(Transform r, float h)
        {
            var cabinet = M("Cabinet", new Color(.05f, .05f, .055f), .3f);
            var cone = M("Cone", new Color(.12f, .12f, .13f), .2f);
            var grille = M("Grille", new Color(.25f, .25f, .27f), .6f, .7f);
            int boxes = Mathf.Clamp(Mathf.RoundToInt(h / .62f), 3, 6);
            float box = h / boxes;
            for (int i = 0; i < boxes; i++)
            {
                float y = box * (i + .5f);
                B(r, "PA cabinet", new Vector3((i % 2) * .02f - .01f, y, 0f), new Vector3(W - .02f, box - .02f, D - .02f), cabinet, new Vector3(0f, (i % 3 - 1) * 1.2f, 0f), .015f);
                bool horn = i == boxes - 1 || i % 3 == 2;
                if (horn) B(r, "Horn", new Vector3(0f, y, D * .5f - .02f), new Vector3(W * .6f, box * .45f, .05f), grille, default, .02f);
                else
                    foreach (float x in new[] { -W * .25f, W * .25f })
                    {
                        WeaponModelFactory.Cylinder(r, "Woofer", new Vector3(x, y, D * .5f - .01f), Mathf.Min(W * .22f, box * .4f), .03f, "Hidden", new Vector3(90f, 0f, 0f)).GetComponent<Renderer>().sharedMaterial = cone;
                        WeaponModelFactory.Cylinder(r, "Dust cap", new Vector3(x, y, D * .5f + .008f), Mathf.Min(W * .06f, box * .1f), .02f, "Hidden", new Vector3(90f, 0f, 0f)).GetComponent<Renderer>().sharedMaterial = grille;
                    }
                B(r, "Gaffer tape", new Vector3(0f, y + box * .38f, D * .5f + .004f), new Vector3(.36f, .05f, .004f), M("Gaffer", new Color(.85f, .82f, .7f), .2f), default, .002f);
                Text(r, "DIDDY SOUND", new Vector3(0f, y + box * .38f, D * .5f + .008f), .0062f, new Color(.08f, .08f, .08f), new Vector3(0f, 180f, 0f));
            }
        }

        // CHAMPAGNE FRIDGE: a black glass-door drinks fridge, lit inside, racked with champagne, a RESERVED card on the door.
        private static void Fridge(Transform r, float h)
        {
            var body = M("FridgeBlack", new Color(.04f, .04f, .045f), .7f, .3f);
            var chrome = M("Chrome", new Color(.8f, .82f, .85f), .95f, 1f);
            B(r, "Fridge back", new Vector3(0f, h * .5f, -D * .5f + .02f), new Vector3(W, h, .04f), body);
            B(r, "Fridge side", new Vector3(-W * .5f + .025f, h * .5f, 0f), new Vector3(.05f, h, D), body);
            B(r, "Fridge side", new Vector3(W * .5f - .025f, h * .5f, 0f), new Vector3(.05f, h, D), body);
            B(r, "Fridge top", new Vector3(0f, h - .03f, 0f), new Vector3(W, .06f, D), body);
            B(r, "Fridge plinth", new Vector3(0f, .05f, 0f), new Vector3(W, .1f, D), body);
            B(r, "Cold light", new Vector3(0f, h * .5f, -D * .5f + .045f), new Vector3(W - .12f, h - .2f, .01f), M("ColdLight", new Color(.75f, .88f, 1f), .5f, 0f, 1.1f));
            var green = M("BottleGreen", new Color(.05f, .16f, .08f), .9f);
            var gold = M("Gold", new Color(1f, .76f, .3f), .85f, 1f);
            int racks = Mathf.Clamp(Mathf.FloorToInt((h - .2f) / .26f), 3, 5);
            for (int s = 0; s < racks; s++)
            {
                float y = .12f + s * (h - .2f) / racks;
                B(r, "Rack", new Vector3(0f, y, 0f), new Vector3(W - .1f, .015f, D - .08f), chrome, default, .003f);
                for (int k = 0; k < 4; k++)
                {
                    float x = -W * .5f + .17f + k * (W - .3f) / 3f;
                    WeaponModelFactory.Cylinder(r, "Champagne", new Vector3(x, y + .05f, 0f), .038f, D - .14f, "Hidden", new Vector3(90f, 0f, 0f)).GetComponent<Renderer>().sharedMaterial = green;
                    WeaponModelFactory.Cylinder(r, "Foil", new Vector3(x, y + .05f, D * .5f - .06f), .016f, .05f, "Hidden", new Vector3(90f, 0f, 0f)).GetComponent<Renderer>().sharedMaterial = gold;
                }
            }
            // The glass door is its frame and handle (the racks show through where the pane would be).
            B(r, "Door frame", new Vector3(0f, .06f + .015f, D * .5f), new Vector3(W, .03f, .03f), chrome, default, .004f);
            B(r, "Door frame", new Vector3(0f, h - .075f, D * .5f), new Vector3(W, .03f, .03f), chrome, default, .004f);
            B(r, "Door frame", new Vector3(-W * .5f + .02f, h * .5f, D * .5f), new Vector3(.03f, h - .12f, .03f), chrome, default, .004f);
            B(r, "Door frame", new Vector3(W * .5f - .02f, h * .5f, D * .5f), new Vector3(.03f, h - .12f, .03f), chrome, default, .004f);
            B(r, "Handle", new Vector3(W * .5f - .07f, h * .55f, D * .5f + .04f), new Vector3(.025f, h * .4f, .025f), chrome, default, .006f);
            var card = B(r, "Reserved card", new Vector3(-W * .15f, h * .62f, D * .5f + .02f), new Vector3(.22f, .1f, .004f), M("CardWhite", new Color(.96f, .95f, .9f), .2f), new Vector3(0f, 0f, -4f), .002f);
            Text(card, "RESERVED\nFOR DIDDY", new Vector3(0f, 0f, .0025f), .0058f, new Color(.6f, .45f, .1f), new Vector3(0f, 180f, 0f));
        }

        private static Material M(string name, Color color, float smoothness = .35f, float metallic = 0f, float emission = 0f)
        {
            if (Materials.TryGetValue(name, out var cached) && cached != null) return cached;
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")) { name = "Barricade " + name };
            material.SetColor("_BaseColor", color); material.SetFloat("_Smoothness", smoothness); material.SetFloat("_Metallic", metallic);
            if (emission > 0f) { material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor", color * emission); }
            return Materials[name] = material;
        }

        private static Transform B(Transform parent, string name, Vector3 p, Vector3 size, Material material, Vector3 euler = default, float bevel = .008f)
        {
            var t = WeaponModelFactory.Box(parent, name, p, size, "Hidden", bevel, euler);
            t.GetComponent<Renderer>().sharedMaterial = material;
            return t;
        }

        private static void Text(Transform parent, string text, Vector3 p, float size, Color color, Vector3 euler) =>
            ReceiptWorldPresenter.Sign(parent, text, p, size, color).transform.localRotation = Quaternion.Euler(euler);
    }
}
