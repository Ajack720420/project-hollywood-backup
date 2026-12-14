using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>The weather an outfit is dressed for. Any = the generator picks one (and the whole outfit keeps to it).</summary>
    public enum OutfitSeason { Any, Summer, Mild, Cold }

    /// <summary>The look an outfit goes for. Any = taken from the top it picks.</summary>
    public enum OutfitVibe { Any, Street, Athletic, Workwear, Resort }

    /// <summary>
    /// Outfits that make sense (2026-12-01; user: "don't want someone in a winter coat with shorts"). Every piece of the wardrobe has a
    /// profile (<see cref="ProfileOf"/>: the seasons it is worn in, the looks it belongs to, matching sets, loud prints, what it is), and an
    /// outfit is built slot by slot (top, outerwear, bottoms, shoes, hat, gloves, glasses, jewelry) from the pieces that fit the season, the look
    /// and what is already worn, colors scored against each other: neutrals go with anything, at most two accent hue families (one most of
    /// the time), shoes whose accent picks up the outfit's, matched sets in the same colorway (tracksuits, fleece sets), one metal for all the
    /// jewelry. <see cref="Check"/> lists what doesn't go together (the creator shows it under the Clothing tab, the tests run it on
    /// thousands of draws). Pieces it doesn't know get a profile from their id (keywords), so new garments still take part.
    /// </summary>
    public static class OutfitGenerator
    {
        // ------------------------------------------------------------------ profiles

        [Flags]
        public enum Seasons { None = 0, Summer = 1, Mild = 2, Cold = 4, All = 7 }

        [Flags]
        public enum Vibes { None = 0, Street = 1, Athletic = 2, Workwear = 4, Resort = 8, All = 15 }

        public enum Kind
        {
            Other, Tank, Tee, Shirt, Jersey, Hoodie, Puffer, Jacket, Shorts, Sweatpants, Pants, Sneakers, Slides, Boots,
            Cap, Beanie, Durag, Sunglasses, Glasses, Gloves, Jewelry,
        }

        public sealed class Profile
        {
            public Seasons seasons = Seasons.All;
            public Vibes vibes = Vibes.Street;
            public Kind kind;
            /// <summary>Pieces of one set share this key (and colorway names): worn together in the same colorway they make a tracksuit.</summary>
            public string set = "";
            /// <summary>A loud all-over print (camo): never two different ones in one outfit.</summary>
            public bool loud;
            /// <summary>Cut for women (crop tops, the cropped puffer, the women's gold hoops): men cannot wear these pieces.</summary>
            public bool womenOnly;
            /// <summary>A top that is enough on its own in the cold (hoodies, sherpa); other tops need outerwear there.</summary>
            public bool warm;
        }

        static Profile P(Kind kind, Seasons seasons, Vibes vibes, string set = "", bool loud = false, bool womenOnly = false, bool warm = false) =>
            new Profile { kind = kind, seasons = seasons, vibes = vibes, set = set, loud = loud, womenOnly = womenOnly, warm = warm };

        const Seasons SM = Seasons.Summer | Seasons.Mild, MC = Seasons.Mild | Seasons.Cold;
        const Vibes St = Vibes.Street, At = Vibes.Athletic, Wk = Vibes.Workwear, Rs = Vibes.Resort;

        // first match wins: specific ids before the keywords that would also match them
        static readonly (string key, Profile profile)[] Rules =
        {
            // tops
            ("tank_crop", P(Kind.Tank, Seasons.Summer, St | Rs, womenOnly: true)),
            ("tank", P(Kind.Tank, Seasons.Summer, St | Rs | At)),
            ("tee_al_sham_crop", P(Kind.Tee, SM, St, womenOnly: true)),
            ("tee_chimp", P(Kind.Tee, SM, St, set: "chimp", loud: true)),
            ("tee_sike_dri", P(Kind.Tee, SM, At | St, set: "sike")),
            ("tee_heavyweight", P(Kind.Tee, SM, St | Wk | At)),
            ("tee", P(Kind.Tee, SM, St)),
            ("jersey_adios", P(Kind.Jersey, SM, At | St, set: "adios")),
            ("jersey", P(Kind.Jersey, SM, At | St)),
            ("shirt_louie_resort", P(Kind.Shirt, Seasons.Summer, Rs, set: "louie")),
            ("shirt_rickies", P(Kind.Shirt, SM, Wk | St)),
            ("shirt_pinstripe", P(Kind.Shirt, Seasons.Mild, Rs)),
            ("shirt", P(Kind.Shirt, SM, St | Rs)),
            ("hoodie_chimp_camo_zip", P(Kind.Hoodie, MC, St, set: "chimp", loud: true)),
            ("hoodie_subprime", P(Kind.Hoodie, MC, St, set: "subprime", warm: true)),
            ("hoodie_heavyweight", P(Kind.Hoodie, MC, St | At | Wk, set: "fleece", warm: true)),
            ("hoodie_sherpa", P(Kind.Hoodie, MC, St, warm: true)),
            ("hoodie", P(Kind.Hoodie, MC, St | At, warm: true)),
            // outerwear
            ("puffer_cropped", P(Kind.Puffer, Seasons.Cold, St, womenOnly: true)),
            ("puffer", P(Kind.Puffer, Seasons.Cold, St)),
            ("work_jacket", P(Kind.Jacket, MC, Wk | St)),
            ("jacket_adios_track", P(Kind.Jacket, Seasons.Mild, At | St, set: "adios")),
            ("jacket_sike_windbreaker", P(Kind.Jacket, Seasons.Mild, At | St, set: "sike")),
            ("jacket", P(Kind.Jacket, MC, St)),
            // bottoms
            ("shorts_louie_resort", P(Kind.Shorts, Seasons.Summer, Rs, set: "louie")),
            ("shorts_chimp", P(Kind.Shorts, Seasons.Summer, St, set: "chimp", loud: true)),
            ("shorts_sike", P(Kind.Shorts, Seasons.Summer, At, set: "sike")),
            ("shorts_adios", P(Kind.Shorts, Seasons.Summer, At, set: "adios")),
            ("shorts_carpartt", P(Kind.Shorts, Seasons.Summer, Wk | St)),
            ("jorts", P(Kind.Shorts, Seasons.Summer, St | Rs)),
            ("shorts", P(Kind.Shorts, Seasons.Summer, St)),
            ("sweatpants", P(Kind.Sweatpants, MC, St | At, set: "fleece")),
            ("pants_chimp", P(Kind.Sweatpants, MC, St, set: "chimp", loud: true)),
            ("pants_adios_track", P(Kind.Pants, MC, At | St, set: "adios")),
            ("pants_sike_nylon", P(Kind.Pants, MC, At | St, set: "sike")),
            ("pants_subprime", P(Kind.Pants, Seasons.All, St | Rs, set: "subprime")),
            ("cargo_pants", P(Kind.Pants, MC, St | Wk)),
            // the 2026-12-07 jeans: carpenter is the workwear pair, ripped / stacked / baggy are street. Whole ids: "jeans_stacked"
            // alone would also catch the older cargo_jeans_stacked (keys match by Contains, first one wins)
            ("jeans_carpenter_wide", P(Kind.Pants, Seasons.All, Wk | St)),
            ("jeans_ripped_slim", P(Kind.Pants, Seasons.All, St)),
            ("jeans_stacked_flare", P(Kind.Pants, Seasons.All, St)),
            ("jeans_baggy_y2k", P(Kind.Pants, Seasons.All, St)),
            ("jeans", P(Kind.Pants, Seasons.All, St | Wk | Rs)),
            ("pants_chino", P(Kind.Pants, Seasons.All, Rs)),
            ("pants", P(Kind.Pants, MC, St)),
            // shoes
            ("slides", P(Kind.Slides, Seasons.Summer, St | At | Rs)),
            ("boots", P(Kind.Boots, MC, Wk | St)),
            ("sneakers_loubootin", P(Kind.Sneakers, Seasons.All, St | Rs)),
            ("sneakers_balencinah", P(Kind.Sneakers, Seasons.All, St | Rs)),
            ("sneakers", P(Kind.Sneakers, Seasons.All, St | At | Wk | Rs)),
            // head, hands, eyes
            ("beanie", P(Kind.Beanie, MC, St | Wk)),
            ("durag", P(Kind.Durag, Seasons.All, St | At)),
            ("wave_cap", P(Kind.Durag, Seasons.All, St | At)),
            ("cap", P(Kind.Cap, Seasons.All, St | At | Wk | Rs)),
            ("gloves", P(Kind.Gloves, Seasons.Cold, St | Wk)),
            ("sunburst", P(Kind.Sunglasses, SM, St | Rs)),
            ("eyewear", P(Kind.Glasses, Seasons.All, St | Wk | Rs)),
            // jewelry
            ("chain", P(Kind.Jewelry, Seasons.All, Vibes.All)),
            ("jewelry", P(Kind.Jewelry, Seasons.All, Vibes.All)),
            ("earrings_gold_hoops", P(Kind.Jewelry, Seasons.All, Vibes.All, womenOnly: true)),   // the 40 mm women's hoops (men: studs, huggies, cross drops)
            ("earrings_bamboo_hoops", P(Kind.Jewelry, Seasons.All, Vibes.All, womenOnly: true)), // 48 mm women's bamboo hoops
            ("earrings_teardrop_hoops", P(Kind.Jewelry, Seasons.All, Vibes.All, womenOnly: true)), // women's chunky teardrop hoops
            ("earrings", P(Kind.Jewelry, Seasons.All, Vibes.All)),
            ("watch", P(Kind.Jewelry, Seasons.All, Vibes.All)),
            ("ring", P(Kind.Jewelry, Seasons.All, Vibes.All)),
            ("bracelet", P(Kind.Jewelry, Seasons.All, Vibes.All)),
            ("piercing", P(Kind.Jewelry, Seasons.All, Vibes.All)),
        };

        static readonly Dictionary<string, Profile> _cache = new Dictionary<string, Profile>();

        /// <summary>The piece's profile: from <see cref="Rules"/> by its id, else a guess from its slot.</summary>
        public static Profile ProfileOf(ClothingLibrary.Item item)
        {
            if (item == null) return P(Kind.Other, Seasons.All, Vibes.All);
            string id = item.id ?? ""; // a library row without an id: profiled by its slot, no exception
            if (_cache.TryGetValue(id, out var p)) return p;
            foreach (var (key, profile) in Rules)
                if (id.Contains(key))
                {
                    p = profile;
                    break;
                }
            p ??= item.slot switch
            {
                ClothingSlot.Top => P(Kind.Tee, SM, St),
                ClothingSlot.Outerwear => P(Kind.Jacket, MC, St),
                ClothingSlot.Bottom => P(Kind.Pants, MC, St),
                ClothingSlot.Footwear => P(Kind.Sneakers, Seasons.All, Vibes.All),
                ClothingSlot.Headwear => P(Kind.Cap, Seasons.All, Vibes.All),
                ClothingSlot.Eyewear => P(Kind.Glasses, Seasons.All, Vibes.All),
                ClothingSlot.Hands => P(Kind.Gloves, Seasons.Cold, Vibes.All),
                _ => P(Kind.Jewelry, Seasons.All, Vibes.All),
            };
            _cache[id] = p;
            return p;
        }

        /// <summary>Whether a garment is cut for this body. Men can wear the men's and shared wardrobe, but not women's cuts, tanks or
        /// cropped tops / outerwear that expose the midriff. Keep this check here so the creator, recipes, NPC generator and runtime all
        /// enforce the same rule.</summary>
        public static bool FitsBody(ClothingLibrary.Item item, string body)
        {
            if (item == null) return false;
            if (!string.IsNullOrEmpty(item.bodyType) && !string.Equals(item.bodyType, body, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!string.Equals(body, "Male", StringComparison.OrdinalIgnoreCase)) return true;

            var profile = string.IsNullOrEmpty(item.id) ? null : ProfileOf(item);
            if (profile != null && profile.womenOnly) return false;
            string name = ((item.id ?? "") + " " + (item.label ?? "")).ToLowerInvariant();
            if (item.slot == ClothingSlot.Top && ((profile != null && profile.kind == Kind.Tank) || name.Contains("tank")))
                return false;
            if ((item.slot == ClothingSlot.Top || item.slot == ClothingSlot.Outerwear) &&
                (name.Contains("crop") || name.Contains("midriff") || name.Contains("belly shirt")))
                return false;
            return true;
        }

        /// <summary>True when the rules know the piece by its id (tests list the ones that are only guessed).</summary>
        public static bool IsKnown(ClothingLibrary.Item item) => item != null && item.id != null && Rules.Any(r => item.id.Contains(r.key));

        static Seasons Flag(OutfitSeason s) => s switch
        {
            OutfitSeason.Summer => Seasons.Summer,
            OutfitSeason.Mild => Seasons.Mild,
            OutfitSeason.Cold => Seasons.Cold,
            _ => Seasons.All,
        };

        static Vibes Flag(OutfitVibe v) => v switch
        {
            OutfitVibe.Street => Vibes.Street,
            OutfitVibe.Athletic => Vibes.Athletic,
            OutfitVibe.Workwear => Vibes.Workwear,
            OutfitVibe.Resort => Vibes.Resort,
            _ => Vibes.All,
        };

        public static string Label(OutfitSeason s) => s == OutfitSeason.Any ? "Any weather" : s.ToString();
        public static string Label(OutfitVibe v) => v == OutfitVibe.Any ? "Any style" : v == OutfitVibe.Workwear ? "Workwear" : v.ToString();

        // ------------------------------------------------------------------ colors

        /// <summary>How a color reads in an outfit: neutrals (black, white, grays, navy, denim, earth tones) go with anything; the rest are
        /// accents, compared by hue.</summary>
        public struct Tone
        {
            public float hue, sat, val;
            public bool neutral;
            public override string ToString() => neutral ? $"neutral v{val:0.00}" : $"accent h{hue * 360f:0}";
        }

        public static Tone ToneOf(Color c)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            float chroma = s * v;
            float deg = h * 360f;
            bool neutral = chroma < 0.16f
                || (deg >= 195f && deg <= 245f && v < 0.42f && s < 0.75f)       // navy, indigo, dark denim
                || (deg >= 200f && deg <= 225f && s < 0.45f && v < 0.72f)        // washed denim blue
                || (deg >= 15f && deg <= 50f && s < 0.68f && chroma < 0.5f)      // tan, wheat, khaki, brown, ochre
                || (deg >= 50f && deg <= 110f && s < 0.5f && v < 0.55f);         // olive, army, moss
            return new Tone { hue = h, sat = s, val = v, neutral = neutral };
        }

        static float HueGap(float a, float b)
        {
            float d = Mathf.Abs(a - b) % 1f;
            return Mathf.Min(d, 1f - d) * 360f;
        }

        /// <summary>The main color of a worn piece and, for shoes, its accent colors (panels, soles).</summary>
        static IEnumerable<Tone> Tones(ClothingLibrary.Colorway cw, bool withAccents)
        {
            if (cw == null) yield break;
            yield return ToneOf(cw.color);
            if (!withAccents) yield break;
            if (cw.accent.a > 0.01f) yield return ToneOf(cw.accent);
            if (cw.accent2.a > 0.01f) yield return ToneOf(cw.accent2);
        }

        /// <summary>Hue families (30 degrees apart or more) of the accent colors among these tones.</summary>
        public static List<float> AccentFamilies(IEnumerable<Tone> tones)
        {
            var families = new List<float>();
            foreach (var t in tones)
                if (!t.neutral && families.All(f => HueGap(f, t.hue) > 30f)) families.Add(t.hue);
            return families;
        }

        // ------------------------------------------------------------------ generating

        public sealed class Request
        {
            public string body = "Male";
            public OutfitSeason season = OutfitSeason.Any;
            public OutfitVibe vibe = OutfitVibe.Any;
            /// <summary>The character's hairstyle and whether it is a 3D (mesh) style: hats only go on hair that fits under them.</summary>
            public string hairStyle = "";
            public bool hairIsMesh;
            /// <summary>Which pieces may be picked (e.g. only those with a model for this body); null = all that fit the body.</summary>
            public Func<ClothingLibrary.Item, bool> available;
            /// <summary>Hats, glasses and jewelry (0 = none, 1 = as usual, 2 = about twice as often).</summary>
            public float accessories = 1f;
        }

        sealed class Pick
        {
            public ClothingLibrary.Item item;
            public ClothingLibrary.Colorway colorway;
            public Profile profile;
        }

        /// <summary>A whole outfit for <paramref name="req"/>: pieces that suit one season and one look, in colors that go together.</summary>
        public static List<OutfitSetting> Generate(ClothingLibrary lib, Request req, System.Random rng)
        {
            var result = new List<OutfitSetting>();
            if (lib == null || req == null) return result;
            rng ??= new System.Random();
            bool female = req.body == "Female";
            float F() => (float)rng.NextDouble();
            bool Chance(float p) => F() < p * Mathf.Max(0f, req.accessories);

            var season = req.season != OutfitSeason.Any ? req.season
                : Weighted(rng, (OutfitSeason.Summer, 0.38f), (OutfitSeason.Mild, 0.4f), (OutfitSeason.Cold, 0.22f));
            var seasonFlag = Flag(season);

            List<ClothingLibrary.Item> Pool(ClothingSlot slot) => lib.items.Where(i => i.slot == slot && i.Fits(req.body) &&
                i.colorways.Count > 0 && (req.available == null || req.available(i)) &&
                (ProfileOf(i).seasons & seasonFlag) != 0).ToList();

            var picked = new List<Pick>();
            Vibes vibe = Flag(req.vibe);

            // 1) the top sets the look (a given vibe narrows the tops first)
            var tops = Pool(ClothingSlot.Top);
            if (season == OutfitSeason.Cold)
            {
                // in the cold: warm tops, or a tee / shirt under a jacket (added below)
                tops.AddRange(lib.items.Where(i => i.slot == ClothingSlot.Top && i.Fits(req.body) && i.colorways.Count > 0 &&
                    (req.available == null || req.available(i)) && !tops.Contains(i) &&
                    (ProfileOf(i).kind == Kind.Tee || ProfileOf(i).kind == Kind.Shirt) && (ProfileOf(i).seasons & Seasons.Mild) != 0));
            }
            var topPick = Choose(tops, picked, vibe, rng, female, ClothingSlot.Top);
            if (topPick != null)
            {
                picked.Add(topPick);
                if (vibe == Vibes.All)
                {
                    var options = Enum.GetValues(typeof(Vibes)).Cast<Vibes>().Where(v => v != Vibes.None && v != Vibes.All && (topPick.profile.vibes & v) != 0).ToList();
                    // Street is the default look; the others when the top is made for them
                    vibe = options.Count == 0 ? Vibes.Street : options.Count == 1 ? options[0]
                        : options.Contains(Vibes.Street) && F() < 0.55f ? Vibes.Street : options[rng.Next(options.Count)];
                }
            }

            // 2) outerwear: always in the cold unless the top is warm on its own, now and then when it is mild
            bool needCoat = season == OutfitSeason.Cold && (topPick == null || !topPick.profile.warm || F() < 0.55f);
            bool wantCoat = needCoat || (season == OutfitSeason.Mild && F() < 0.35f);
            if (wantCoat)
            {
                // no coat over a tank, no zip hoodie over a hoodie
                var coats = Pool(ClothingSlot.Outerwear).Where(i => topPick == null ||
                    (topPick.profile.kind != Kind.Tank && !(topPick.profile.kind == Kind.Hoodie && ProfileOf(i).kind == Kind.Hoodie))).ToList();
                var coat = Choose(coats, picked, vibe, rng, female, ClothingSlot.Outerwear);
                if (coat != null) picked.Add(coat);
            }

            // 3) bottoms, 4) shoes
            var bottom = Choose(Pool(ClothingSlot.Bottom), picked, vibe, rng, female, ClothingSlot.Bottom);
            if (bottom != null) picked.Add(bottom);
            var shoes = Pool(ClothingSlot.Footwear).Where(i => ShoesGoWith(ProfileOf(i), bottom?.profile)).ToList();
            var shoe = Choose(shoes, picked, vibe, rng, female, ClothingSlot.Footwear);
            if (shoe != null) picked.Add(shoe);

            // 5) a hat (only on hair that fits under one), gloves in the cold, glasses
            bool hatOk = !req.hairIsMesh || HairStyles.IsShortCut(req.hairStyle) || HairStyles.FitsUnderHat(req.hairStyle);
            bool shortHair = !req.hairIsMesh || HairStyles.IsShortCut(req.hairStyle);
            if (hatOk && Chance(season == OutfitSeason.Cold ? 0.45f : 0.28f))
            {
                var hats = Pool(ClothingSlot.Headwear).Where(i => ProfileOf(i).kind != Kind.Durag || shortHair).ToList();
                var hat = Choose(hats, picked, vibe, rng, female, ClothingSlot.Headwear);
                if (hat != null) picked.Add(hat);
            }
            if (season == OutfitSeason.Cold && Chance(0.15f))
            {
                var gloves = Choose(Pool(ClothingSlot.Hands), picked, vibe, rng, female, ClothingSlot.Hands);
                if (gloves != null) picked.Add(gloves);
            }
            if (Chance(season == OutfitSeason.Summer ? 0.2f : 0.1f))
            {
                var glasses = Choose(Pool(ClothingSlot.Eyewear), picked, vibe, rng, female, ClothingSlot.Eyewear);
                if (glasses != null) picked.Add(glasses);
            }

            // 6) jewelry, all in one metal: one the glasses' frames come in, if they are metal (the Cartelier frames are gold only;
            // a steel watch was drawn next to them)
            var metals = new List<(string, float)> { ("yellow", 0.62f), ("white", 0.3f), ("rose", female ? 0.14f : 0.04f) };
            var specs = picked.FirstOrDefault(p => p.item.slot == ClothingSlot.Eyewear);
            if (specs != null)
            {
                var frameMetals = specs.item.colorways.Select(c => MetalOf(c.name)).Where(m => m != null).ToList();
                if (metals.Any(m => frameMetals.Contains(m.Item1))) metals.RemoveAll(m => !frameMetals.Contains(m.Item1));
            }
            string metal = Weighted(rng, metals.ToArray());
            foreach (var (slot, men, women) in new[]
                     {
                         (ClothingSlot.Neck, 0.35f, 0.22f), (ClothingSlot.Ears, 0.25f, 0.55f), (ClothingSlot.Wrist, 0.2f, 0.15f),
                         (ClothingSlot.Bracelet, 0.1f, 0.15f), (ClothingSlot.Rings, 0.12f, 0.15f),
                     })
            {
                if (!Chance(female ? women : men)) continue;
                // only pieces made in the outfit's metal (the diamond studs come in no rose gold)
                var pool = Pool(slot).Where(i => !i.colorways.Any(c => MetalOf(c.name) != null) || i.colorways.Any(c => MetalOf(c.name) == metal)).ToList();
                if (pool.Count == 0) continue;
                var item = pool[rng.Next(pool.Count)];
                picked.Add(new Pick { item = item, profile = ProfileOf(item), colorway = MetalColorway(item, metal) });
            }
            // glasses with metal frames follow the jewelry
            var frames = picked.FirstOrDefault(p => p.item.slot == ClothingSlot.Eyewear);
            if (frames != null && picked.Any(p => p.profile.kind == Kind.Jewelry) && frames.item.colorways.Any(c => MetalOf(c.name) != null))
                frames.colorway = MetalColorway(frames.item, metal);

            foreach (var p in picked) result.Add(new OutfitSetting { id = p.item.id, colorway = p.colorway?.name ?? "" });
            return result;
        }

        /// <summary>New colors for the pieces already worn (the pieces stay), picked to go together like a generated outfit.</summary>
        public static List<OutfitSetting> Recolor(ClothingLibrary lib, IList<OutfitSetting> outfit, string body, System.Random rng)
        {
            var result = new List<OutfitSetting>();
            if (lib == null || outfit == null) return result;
            rng ??= new System.Random();
            bool female = body == "Female";
            var picked = new List<Pick>();
            // one metal every worn piece of jewelry comes in
            var metals = new List<(string, float)> { ("yellow", 0.62f), ("white", 0.3f), ("rose", female ? 0.14f : 0.04f) };
            foreach (var o in outfit)
            {
                var it = lib.Find(o.id);
                if (it == null || !it.colorways.Any(c => MetalOf(c.name) != null)) continue;
                metals.RemoveAll(m => !it.colorways.Any(c => MetalOf(c.name) == m.Item1));
            }
            string metal = metals.Count > 0 ? Weighted(rng, metals.ToArray()) : "yellow";
            // clothes first in the order the generator dresses, then the rest
            var order = new[] { ClothingSlot.Top, ClothingSlot.Outerwear, ClothingSlot.Bottom, ClothingSlot.Footwear, ClothingSlot.Headwear, ClothingSlot.Hands };
            var worn = outfit.Select(o => (o, item: lib.Find(o.id))).ToList();
            var colorway = new Dictionary<OutfitSetting, string>();
            foreach (var slot in order)
                foreach (var (o, item) in worn.Where(w => w.item != null && w.item.slot == slot))
                {
                    var p = Choose(new List<ClothingLibrary.Item> { item }, picked, Vibes.All, rng, female, slot);
                    if (p == null) continue;
                    picked.Add(p);
                    colorway[o] = p.colorway?.name ?? o.colorway;
                }
            foreach (var (o, item) in worn)
            {
                var copy = new OutfitSetting { id = o.id, colorway = o.colorway, fit = o.fit, sock = o.sock, sockStyle = o.sockStyle, sockStripe = o.sockStripe };
                if (colorway.TryGetValue(o, out var cw)) copy.colorway = cw;
                else if (item != null && item.colorways.Any(c => MetalOf(c.name) != null)) copy.colorway = MetalColorway(item, metal)?.name ?? o.colorway;
                result.Add(copy);
            }
            return result;
        }

        static bool ShoesGoWith(Profile shoes, Profile bottom)
        {
            if (bottom == null) return true;
            bool bareLegs = bottom.kind == Kind.Shorts;
            if (shoes.kind == Kind.Slides) return bareLegs || bottom.kind == Kind.Sweatpants;
            if (shoes.kind == Kind.Boots) return !bareLegs;
            return true;
        }

        /// <summary>Score every (piece, colorway) of the pool against what is already worn and draw one (the best ones most often).</summary>
        const float T = 0.55f;

        static Pick Choose(List<ClothingLibrary.Item> pool, List<Pick> worn, Vibes vibe, System.Random rng, bool female, ClothingSlot slot)
        {
            if (pool == null || pool.Count == 0) return null;
            var candidates = new List<(Pick pick, float score)>();
            var wornTones = worn.Where(w => w.item.slot != ClothingSlot.Footwear).SelectMany(w => Tones(w.colorway, false)).ToList();
            var wornShoes = worn.Where(w => w.item.slot == ClothingSlot.Footwear).SelectMany(w => Tones(w.colorway, true)).ToList();
            var families = AccentFamilies(wornTones);
            var shoeFamilies = AccentFamilies(wornShoes);
            bool loudWorn = worn.Any(w => w.profile.loud);
            // so a slot with many pieces doesn't drown one with few colorways: each piece weighs the same before its colors
            foreach (var item in pool)
            {
                var prof = ProfileOf(item);
                if (prof.loud && loudWorn && !worn.Any(w => w.profile.loud && w.profile.set == prof.set)) continue; // two different camos
                float itemScore = 0f;
                if (vibe != Vibes.All) itemScore += (prof.vibes & vibe) != 0 ? 0.8f : -2.5f;
                foreach (var cw in item.colorways)
                {
                    if (prof.loud && loudWorn && !worn.Any(w => w.profile.loud && w.colorway?.name == cw.name)) continue; // camo set: one camo
                    float score = itemScore + ColorScore(cw, slot == ClothingSlot.Footwear, families, shoeFamilies, wornTones);
                    // matched sets: the same set in the same colorway (tracksuit, fleece set, resort set)
                    if (prof.set.Length > 0 && worn.Any(w => w.profile.set == prof.set))
                    {
                        int same = worn.Count(w => w.profile.set == prof.set && w.colorway?.name == cw.name);
                        score += same == 0 ? -0.8f : same == 1 ? 2.2f : 0.3f; // a pair makes the set; a third matching piece only now and then
                    }
                    score -= T * Mathf.Log(item.colorways.Count); // every piece weighs the same, however many colorways it has
                    candidates.Add((new Pick { item = item, colorway = cw, profile = prof }, score));
                }
            }
            if (candidates.Count == 0) return null;
            // a clash (a third accent color, the wrong look in the wrong colors) only when nothing else is left
            if (candidates.Any(c => c.score > -3f)) candidates.RemoveAll(c => c.score <= -3f);
            // Gumbel-max: a draw in proportion to exp(score / T)
            Pick best = null;
            float bestKey = float.NegativeInfinity;
            foreach (var (pick, score) in candidates)
            {
                double u = Math.Max(1e-9, rng.NextDouble());
                float key = score / T - (float)Math.Log(-Math.Log(u));
                if (key > bestKey)
                {
                    bestKey = key;
                    best = pick;
                }
            }
            return best;
        }

        static float ColorScore(ClothingLibrary.Colorway cw, bool isShoe, List<float> families, List<float> shoeFamilies, List<Tone> wornTones)
        {
            var tones = Tones(cw, isShoe).ToList();
            var main = tones[0];
            float score = 0f;
            if (isShoe)
            {
                // shoes: a neutral or a shoe that picks up the outfit's accent; a loud shoe in a third color clashes
                foreach (var t in tones)
                {
                    if (t.neutral) continue;
                    if (families.Any(f => HueGap(f, t.hue) <= 30f)) score += 1.0f;           // matching kicks
                    else if (families.Count == 0) score += 0.1f;                             // the shoe is the one accent
                    else score -= 1.0f;
                }
                if (main.neutral) score += 0.5f;
                return score;
            }
            if (main.neutral)
            {
                score += 0.55f;
                // a little contrast to what is worn reads better than two pieces in the same mid gray
                if (wornTones.Any(w => w.neutral && Mathf.Abs(w.val - main.val) < 0.06f && w.val > 0.3f && w.val < 0.8f)) score -= 0.25f;
                // the same tinted neutral twice (navy shirt on dark denim, khaki on khaki) reads as one blob
                if (main.sat > 0.25f && wornTones.Any(w => w.neutral && w.sat > 0.25f && HueGap(w.hue, main.hue) < 20f && Mathf.Abs(w.val - main.val) < 0.1f)) score -= 0.6f;
                return score;
            }
            if (families.Any(f => HueGap(f, main.hue) <= 30f)) return score + 0.9f;          // tonal: same family again
            if (families.Count == 0) return score + 0.25f;                                    // the outfit's accent
            if (families.Count >= 2) return score - 4f;                                       // a third accent color: no
            float gap = families.Min(f => HueGap(f, main.hue));
            if (gap <= 60f) return score - 0.3f;                                              // analogous: now and then
            return score - 2.2f;                                                              // two loud colors that fight
        }

        // ------------------------------------------------------------------ jewelry metals

        /// <summary>"yellow", "white" or "rose" from a colorway name (gold, white gold / steel / silver / ice, rose gold), or null.</summary>
        public static string MetalOf(string colorway)
        {
            if (string.IsNullOrEmpty(colorway)) return null;
            var n = colorway.ToLowerInvariant();
            if (n.Contains("rose")) return "rose";
            if (n.Contains("white gold") || n.Contains("steel") || n.Contains("silver")) return "white";
            if (n.Contains("gold")) return "yellow";
            return null;
        }

        static ClothingLibrary.Colorway MetalColorway(ClothingLibrary.Item item, string metal)
        {
            var match = item.colorways.FirstOrDefault(c => MetalOf(c.name) == metal);
            return match ?? item.colorways.FirstOrDefault(c => MetalOf(c.name) == "yellow") ?? item.colorways.FirstOrDefault();
        }

        static T Weighted<T>(System.Random rng, params (T value, float weight)[] items)
        {
            float total = items.Sum(i => i.weight), x = (float)rng.NextDouble() * total;
            foreach (var (value, weight) in items)
            {
                if (x < weight) return value;
                x -= weight;
            }
            return items[items.Length - 1].value;
        }

        // ------------------------------------------------------------------ checking

        /// <summary>What doesn't go together in this outfit, in plain words (empty = it makes sense). Used by the creator's Clothing tab
        /// and by the tests on generated outfits.</summary>
        public static List<string> Check(ClothingLibrary lib, IEnumerable<OutfitSetting> outfit, string body)
        {
            var problems = new List<string>();
            if (lib == null || outfit == null) return problems;
            var worn = outfit.Select(o => (o, item: lib.Find(o.id))).Where(x => x.item != null && x.item.Fits(body)).ToList();
            if (worn.Count == 0) return problems;
            var profiles = worn.Select(w => (w.item, w.o, p: ProfileOf(w.item))).ToList();

            // one season for everything (accessories worn all year are left out)
            var clothes = profiles.Where(x => x.p.seasons != Seasons.All).ToList();
            var summerOnly = clothes.Where(x => x.p.seasons == Seasons.Summer).ToList();
            var coldOnly = clothes.Where(x => x.p.seasons == Seasons.Cold).ToList();
            if (summerOnly.Count > 0 && coldOnly.Count > 0)
                problems.Add($"{coldOnly[0].item.label} with {summerOnly[0].item.label}: winter and summer pieces in one outfit");
            var top = profiles.FirstOrDefault(x => x.item.slot == ClothingSlot.Top);
            var coat = profiles.FirstOrDefault(x => x.item.slot == ClothingSlot.Outerwear);
            if (coat.item != null && top.item != null && top.p.kind == Kind.Tank && coat.p.kind == Kind.Puffer)
                problems.Add("a tank top under a winter puffer");
            if (coat.item != null && top.item != null && top.p.kind == Kind.Hoodie && coat.p.kind == Kind.Hoodie)
                problems.Add("a hoodie under a hoodie");

            // shoes and legs
            var bottom = profiles.FirstOrDefault(x => x.item.slot == ClothingSlot.Bottom);
            var shoes = profiles.FirstOrDefault(x => x.item.slot == ClothingSlot.Footwear);
            if (shoes.item != null && bottom.item != null && !ShoesGoWith(shoes.p, bottom.p))
                problems.Add(shoes.p.kind == Kind.Slides ? $"slides with {bottom.item.label}" : $"{shoes.item.label} with shorts");

            // prints and colors
            var loud = profiles.Where(x => x.p.loud).ToList();
            // by the colorway worn ("" = the piece's first one), so a default and the same colorway named out loud are one print
            if (loud.Select(x => x.item.GetColorway(x.o.colorway)?.name ?? x.o.colorway).Distinct().Count() > 1)
                problems.Add("two different camo prints");
            var colored = profiles.Where(x => x.item.slot == ClothingSlot.Top || x.item.slot == ClothingSlot.Outerwear ||
                                              x.item.slot == ClothingSlot.Bottom || x.item.slot == ClothingSlot.Headwear).ToList();
            var families = AccentFamilies(colored.Select(x => ToneOf(x.item.Color(x.o.colorway))));
            if (families.Count >= 3) problems.Add($"{families.Count} loud colors that don't go together");

            // jewelry metals
            // (metal glasses frames count too: gold frames with a steel watch)
            var metals = profiles.Where(x => x.p.kind == Kind.Jewelry || x.item.slot == ClothingSlot.Eyewear)
                .Select(x => MetalOf(x.item.GetColorway(x.o.colorway)?.name)).Where(m => m != null).Distinct().ToList();
            if (metals.Count > 1) problems.Add("mixed jewelry metals (" + string.Join(", ", metals) + ")");
            return problems;
        }
    }
}
