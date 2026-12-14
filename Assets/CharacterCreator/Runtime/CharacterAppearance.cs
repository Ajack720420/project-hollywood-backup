using System;
using System.Linq;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Look of one character: skin tone, eyes, scalp hair (fades / 360 waves / line-ups), facial hair,
    /// default underwear. Drives the SlopCreator/Skin material through MaterialPropertyBlocks, so every
    /// character instance can look different while sharing one material asset.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class CharacterAppearance : MonoBehaviour
    {
        [Header("Skin")]
        [Range(0, 1)] public float skinTone = 0.75f;
        [Range(-1, 1)] public float undertone = 0.2f;
        [Range(0, 1)] public float redness = 0.25f;
        [Range(-1, 1)] public float lipTint = 0f;
        [Tooltip("The lips' color in the person's photo against the game's own (linear multiplier, 1 = none). Recipe photoSkin.lips.")]
        public Vector3 lipPhoto = Vector3.one;
        [Tooltip("SkinToneModel lip model: 2 = current, 1 = the one a photo skin of version 1 was measured against (set by FromRecipe).")]
        public int lipModel = SkinToneModel.LipModel;
        [Tooltip("0..1: the brows are painted on the skin from a photo, so the brow strands (which have a shape of their own) thin out.")]
        public float photoBrows;
        [Range(0, 1)] public float oiliness = 0.5f;
        [Tooltip("-1 smoother / dewy .. +1 rougher / matte. 0 keeps the tuned, mostly matte skin.")]
        [Range(-1, 1)] public float roughness = 0f;
        [Tooltip("Male skin: a livelier oily sheen (T-zone, cheekbones) than the female skin. Set by the pipeline per body " +
                 "and by FromRecipe. Without it men's skin read as matte clay at portrait distance.")]
        public bool maleSkin;

        [Header("Eyes")]
        public string eyeColor = "DarkBrown";
        [Tooltip("EyeColor_* textures for this body type (filled in by the pipeline)")]
        public Texture2D[] eyeTextures = Array.Empty<Texture2D>();

        [Header("Scalp hair")]
        [Range(0, 1)] public float hairDensity = 0f;
        [Range(0, 1)] public float fadeHeight = 0.35f;
        [Range(0, 1)] public float fadeMin = 0f;
        public string fadeShape = "";
        public string hardPart = "";
        public string hairDesign = "";
        [Range(0, 1)] public float waves = 0f;
        [Range(0, 1)] public float waveSwirl = 0f;
        [Range(0, 1)] public float lineUp = 0.6f;
        [Tooltip("Hairline height: -1 low .. +1 high / receding (about +-1.1 cm). Recipe hair.hairline.")]
        [Range(-1, 1)] public float hairlineHeight = 0f;
        [Tooltip("Hairline contour shape: natural | straight | rounded | widows_peak | receding. Recipe hair.hairlineShape.")]
        public string hairlineShape = "";
        [Tooltip("Set by the hairstyle (HairStyles.Scalp): 1 = parted volume style (braids, cornrows) whose parts and " +
                 "hairline are bare scalp, so the painted hair keeps no buzz coverage and no dark line-up band.")]
        [Range(0, 1)] public float scalpPart;
        [Tooltip("Set by the hairstyle: braid section bases between the braid roots, hair slicked flat and pulled into " +
                 "the braids (sleek, never a buzz cut).")]
        [Range(0, 1)] public float scalpSleek;
        [Tooltip("Set by the hairstyle: clean bare centre part line along the scalp's midline.")]
        [Range(0, 1)] public float partLine;
        public Color hairColor = new Color(0.051f, 0.043f, 0.039f);
        [Tooltip("Dyed tips tint (twists, locs, curls, braids; or top of a painted fade when no hair mesh is attached).")]
        public Color hairTipColor = Color.black;
        [Range(0, 1)] public float hairTipLength = 0f;
        [HideInInspector] public bool hasHairMesh;

        [Header("Facial hair")]
        [Range(0, 1)] public float mustache;
        [Range(0, 1)] public float chinBeard;
        [Range(0, 1)] public float jawBeard;
        [Range(0, 1)] public float beardDensity;
        public Color beardColor = new Color(0.051f, 0.043f, 0.039f);
        [Tooltip("Facial hair style id (BeardStyles), set from the recipe: how much paint stays under its 3D model and whether the " +
                 "strand cards may stand in while the model is not imported. Empty = plain zones.")]
        public string beardStyle = "";
        [Tooltip("5 o'clock shadow: a faint cool olive-charcoal cast and fine follicle grain over the shaved beard area, " +
                 "feathered past the beard's edge so beards grow out of stubbled skin (recipe beard.shadow; men 0.6 by default).")]
        [Range(0, 1)] public float shaveShadow;
        [Tooltip("Strand-card amount kept while the recipe's beard model (BeardShell:*) is attached. 0 = the model replaces the " +
                 "cards. A built-in shell beard (Beard:*) always hides under a chosen model.")]
        [Range(0, 1)] public float beardCardsWithShell = 0f;

        [Header("Underwear")]
        public bool underwear = true;
        public Color underwearColor = new Color(0.13f, 0.13f, 0.14f);

        /// <summary>How one body shape moves the skin at the waist (see UnderwearMask.WaistShapes): the curve that keeps the painted
        /// waistband level, in millimetres, as a polynomial of the direction round the hips.</summary>
        [Serializable]
        public struct WaistShape
        {
            public string shape;
            public Vector4 a; // 1, c, c^2, c^3
            public Vector2 b; // c^4, c^5
        }

        [Tooltip("Filled in by the pipeline")]
        public WaistShape[] waistShapes = Array.Empty<WaistShape>();

        MaterialPropertyBlock _mpb;
        CharacterBlendshapes _shapes;

        static readonly int SkinTone = Shader.PropertyToID("_SkinTone");
        static readonly int PalmTone = Shader.PropertyToID("_PalmTone");
        static readonly int PalmStrength = Shader.PropertyToID("_PalmStrength");
        const float PhotoBrowFade = 0.72f; // what is left gives the painted brow some real hair
        static readonly int BlendGain = Shader.PropertyToID("_BlendGain");
        static readonly int LipColor = Shader.PropertyToID("_LipColor");
        static readonly int LipUpper = Shader.PropertyToID("_LipUpper");
        static readonly int LipLiner = Shader.PropertyToID("_LipLiner");
        static readonly int LipStrength = Shader.PropertyToID("_LipStrength");
        static readonly int Redness = Shader.PropertyToID("_Redness");
        static readonly int Smoothness = Shader.PropertyToID("_Smoothness");
        static readonly int OilSmoothness = Shader.PropertyToID("_OilSmoothness");
        static readonly int OilSpecStrength = Shader.PropertyToID("_OilSpecStrength");
        static readonly int SSSColor = Shader.PropertyToID("_SSSColor");
        static readonly int HairColor = Shader.PropertyToID("_HairColor");
        static readonly int HairDensity = Shader.PropertyToID("_HairDensity");
        static readonly int HairEdge = Shader.PropertyToID("_HairEdge");
        static readonly int LineUp = Shader.PropertyToID("_LineUp");
        static readonly int HairlineShift = Shader.PropertyToID("_HairlineShift");
        static readonly int HairlineShape = Shader.PropertyToID("_HairlineShape");
        /// <summary>Scalp-field units per unit of hairlineHeight: the field runs 0..1 over 2.8 cm, so 0.4 = ~1.1 cm.</summary>
        public const float HairlineShiftPerUnit = 0.4f;

        /// <summary>Shapes on every mesh hairstyle (make_hair.py, 2026-11-30) that move its hairline with <see cref="hairlineHeight"/>.</summary>
        public const string HairlineUpShape = "HairlineUp", HairlineDownShape = "HairlineDown";
        static readonly int FadeHeight = Shader.PropertyToID("_FadeHeight");
        static readonly int FadeMin = Shader.PropertyToID("_FadeMin");
        static readonly int FadeShape = Shader.PropertyToID("_FadeShape");
        static readonly int HardPart = Shader.PropertyToID("_HardPart");
        static readonly int HairDesign = Shader.PropertyToID("_HairDesign");
        static readonly int Waves = Shader.PropertyToID("_WavesStrength");
        static readonly int WaveSwirl = Shader.PropertyToID("_WaveSwirl");
        static readonly int HairTipColor = Shader.PropertyToID("_HairTipColor");
        static readonly int HairTipLength = Shader.PropertyToID("_HairTipLength");
        static readonly int TipColor = Shader.PropertyToID("_TipColor");
        static readonly int TipLength = Shader.PropertyToID("_TipLength");
        static readonly int ScalpPart = Shader.PropertyToID("_ScalpPart");
        static readonly int ScalpSleek = Shader.PropertyToID("_ScalpSleek");
        static readonly int PartLine = Shader.PropertyToID("_PartLine");
        static readonly int ShaveShadow = Shader.PropertyToID("_ShaveShadow");
        static readonly int BeardColor = Shader.PropertyToID("_BeardColor");
        static readonly int Mustache = Shader.PropertyToID("_Mustache");
        static readonly int ChinBeard = Shader.PropertyToID("_ChinBeard");
        static readonly int JawBeard = Shader.PropertyToID("_JawBeard");
        static readonly int BeardDensity = Shader.PropertyToID("_BeardDensity");
        static readonly int UnderwearColor = Shader.PropertyToID("_UnderwearColor");
        static readonly int UnderwearBottom = Shader.PropertyToID("_UnderwearBottom");
        static readonly int UnderwearTop = Shader.PropertyToID("_UnderwearTop");
        static readonly int WaistA = Shader.PropertyToID("_WaistShape");
        static readonly int WaistB = Shader.PropertyToID("_WaistShape2");
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        static readonly int DecalStrength = Shader.PropertyToID("_DecalStrength");
        static readonly int GumMelanin = Shader.PropertyToID("_GumMelanin");

        /// <summary>Skin smoothness before the per-pixel breakup (pores, T-zone, dry cheeks).</summary>
        /// <summary>Women's brows drawn lighter (2026-11-30): they measured 0.12 of the cheek's brightness in the studio, a solid black
        /// stroke, against 0.21-0.37 in the look-dev photos' women (skin shows between the hairs).</summary>
        public const float FemaleBrowGain = 0.7f;

        // Women (2026-11-30): base 0.26 -> 0.28, a T-zone film and sebum lobe closer to the men's: the look-dev photos' women glow as much
        // as the men, ours read matte clay.
        public static float BaseSmoothness(float oiliness, float roughness, bool male = false) =>
            Mathf.Clamp01((male ? 0.30f : 0.28f) + 0.06f * oiliness - 0.08f * Mathf.Clamp(roughness, -1f, 1f));

        /// <summary>T-zone oil film smoothness added on top of the base (broken up by the pores in the shader).</summary>
        public static float OilFilm(float oiliness, float roughness, bool male = false) =>
            Mathf.Max(0f, (male ? 0.12f + 0.12f * oiliness : 0.10f + 0.10f * oiliness) * (1f - 0.5f * Mathf.Clamp(roughness, -1f, 1f)));

        /// <summary>Strength of the tight sebum highlight lobe (forehead, nose, cheekbones). Male realism pass (2026-11-24):
        /// men 0.62 -> 1.0 at oiliness 0 (1.4 at the default 0.5), with the base and film above: the matte clay look was the
        /// biggest reason men read as CG next to the concept photos, which all show oily skin.</summary>
        public static float OilSpec(float oiliness, float roughness, bool male = false) =>
            Mathf.Max(0f, (male ? 1.0f + 0.8f * oiliness : 0.85f + 0.75f * oiliness) * (1f - 0.3f * Mathf.Clamp(roughness, -1f, 1f)));

        void OnEnable()
        {
            if (TryGetComponent(out _shapes)) _shapes.Changed += OnShapeChanged;
            Apply();
        }

        void OnDisable()
        {
            if (_shapes != null) _shapes.Changed -= OnShapeChanged;
            _shapes = null;
        }

        void OnValidate() => Apply();

        void OnShapeChanged(string shape)
        {
            if (shape != null && !shape.StartsWith("Body", StringComparison.Ordinal)) return; // (lip sync sets face shapes every frame)
            var body = Find("Body");
            if (body == null) return;
            _mpb ??= new MaterialPropertyBlock();
            body.GetPropertyBlock(_mpb, 0);
            SetWaist(_mpb);
            body.SetPropertyBlock(_mpb, 0);
        }

        /// <summary>The waistband stays level whatever the body sliders do to the skin under it.</summary>
        void SetWaist(MaterialPropertyBlock block)
        {
            Vector4 a = Vector4.zero, b = Vector4.zero;
            if (waistShapes != null && (_shapes != null || TryGetComponent(out _shapes)))
                foreach (var w in waistShapes)
                {
                    float v = _shapes.Get(w.shape);
                    a += w.a * v;
                    b += new Vector4(w.b.x, w.b.y) * v;
                }
            block.SetVector(WaistA, a);
            block.SetVector(WaistB, b);
        }

        /// <summary>Hand an already LINEAR color to the shader. Never SetColor here: in a linear project
        /// MaterialPropertyBlock.SetColor converts sRGB to linear itself, so a linear color would be converted twice
        /// (deep skin came out about 5x too dark and far too red, black hair almost exactly 0: no form, "plastic" skin).</summary>
        static void SetLinear(MaterialPropertyBlock block, int id, Color linear) =>
            block.SetVector(id, new Vector4(linear.r, linear.g, linear.b, linear.a));

        SkinnedMeshRenderer Find(string partName) =>
            GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == partName);

        public void Apply()
        {
            if (!gameObject.scene.IsValid()) return; // never touch prefab assets (OnValidate runs on them too)
            var body = Find("Body");
            if (body == null) return;
            _mpb ??= new MaterialPropertyBlock();

            // skin material is slot 0 of the body
            body.GetPropertyBlock(_mpb, 0);
            SetLinear(_mpb, SkinTone, SkinToneModel.Albedo(skinTone, undertone));
            SetLinear(_mpb, PalmTone, SkinToneModel.PalmAlbedo(skinTone, undertone));
            _mpb.SetFloat(PalmStrength, SkinToneModel.PalmStrength(skinTone));
            var lipBase = SkinToneModel.LipMultiplier(skinTone, lipTint, lipModel, !maleSkin);
            var lipUp = lipBase * SkinToneModel.LipUpper(skinTone, lipModel, !maleSkin);
            if (lipPhoto != Vector3.one)
            {
                // the shader mixes the lip color in at _LipStrength: the photo's multiplier goes on the mixed result
                float k = body.sharedMaterial != null && body.sharedMaterial.HasProperty(LipStrength) ? body.sharedMaterial.GetFloat(LipStrength) : 0.72f;
                float Mixed(float lip, float photo) => Mathf.Max(0f, ((1f + k * (lip - 1f)) * photo - 1f) / Mathf.Max(k, 0.05f) + 1f);
                lipBase = new Color(Mixed(lipBase.r, lipPhoto.x), Mixed(lipBase.g, lipPhoto.y), Mixed(lipBase.b, lipPhoto.z), 1f);
                lipUp = new Color(Mixed(lipUp.r, lipPhoto.x), Mixed(lipUp.g, lipPhoto.y), Mixed(lipUp.b, lipPhoto.z), 1f);
            }
            SetLinear(_mpb, LipColor, lipBase);
            // the upper lip as a multiplier on the lower one's color (the shader picks it by UV)
            SetLinear(_mpb, LipUpper, new Color(lipUp.r / Mathf.Max(lipBase.r, 1e-3f), lipUp.g / Mathf.Max(lipBase.g, 1e-3f),
                                               lipUp.b / Mathf.Max(lipBase.b, 1e-3f), 1f));
            _mpb.SetFloat(LipLiner, SkinToneModel.LipLiner(skinTone, lipModel));
            _mpb.SetFloat(Redness, redness * (1f - 0.65f * skinTone));
            // epidermal base + direct-light pore-broken sebum micro-sparkle (zero HDRI stripbox plastic glare!)
            // roughness only nudges around the tuned values (high or uniform smoothness reads as wet plastic)
            float rough = Mathf.Clamp(roughness, -1f, 1f);
            _mpb.SetFloat(Smoothness, BaseSmoothness(oiliness, rough, maleSkin));
            _mpb.SetFloat(OilSmoothness, OilFilm(oiliness, rough, maleSkin));
            _mpb.SetFloat(OilSpecStrength, OilSpec(oiliness, rough, maleSkin));
            SetLinear(_mpb, SSSColor, SkinToneModel.ScatterColor(skinTone));
            bool measured = TryGetComponent<CharacterDecals>(out var ownSkin) && ownSkin.HasPhotoMaps;
            _mpb.SetFloat(DecalStrength, DecalStrengthOf(skinTone, measured));

            SetLinear(_mpb, HairColor, hairColor.linear);
            _mpb.SetFloat(HairDensity, hairDensity);
            _mpb.SetFloat(HairEdge, Mathf.Lerp(0.09f, 0.012f, lineUp));
            _mpb.SetFloat(LineUp, Mathf.Clamp01(lineUp));
            _mpb.SetFloat(HairlineShift, Mathf.Clamp(hairlineHeight, -1f, 1f) * HairlineShiftPerUnit);
            string hlShape = HairStyles.NormalizeHairlineShape(hairlineShape);
            _mpb.SetFloat(HairlineShape, HairStyles.HairlineShapeCode(hlShape));
            // Ensure attached 3D hair meshes carry follow keys for forehead height/width & hairline contour shape
            HairFollowShapes.EnsureOnCharacter(gameObject, hlShape);
            // the mesh styles' own front edge moves with it (make_hair.py hairline_keys: HAIRLINE_UNIT = 1.12 cm at weight 1, the same
            // height as the painted line's shift). CharacterBlendshapes keeps the values, so a style attached later picks them up.
            if (TryGetComponent<CharacterBlendshapes>(out var hairShapes))
            {
                float hl = Mathf.Clamp(hairlineHeight, -1f, 1f);
                if (hairShapes.Get(HairlineUpShape) != Mathf.Max(hl, 0f)) hairShapes.Set(HairlineUpShape, Mathf.Max(hl, 0f));
                if (hairShapes.Get(HairlineDownShape) != Mathf.Max(-hl, 0f)) hairShapes.Set(HairlineDownShape, Mathf.Max(-hl, 0f));
                void SetHlShape(string k, bool on) { float w = on ? 1f : 0f; if (hairShapes.Get(k) != w) hairShapes.Set(k, w); }
                SetHlShape(HairFollowShapes.ShapeStraight, hlShape == HairStyles.HairlineStraight);
                SetHlShape(HairFollowShapes.ShapeRounded, hlShape == HairStyles.HairlineRounded);
                SetHlShape(HairFollowShapes.ShapePeak, hlShape == HairStyles.HairlineWidowsPeak);
                SetHlShape(HairFollowShapes.ShapeRecede, hlShape == HairStyles.HairlineReceding);
            }
            _mpb.SetFloat(FadeHeight, fadeHeight);
            _mpb.SetFloat(FadeMin, fadeMin);
            _mpb.SetFloat(FadeShape, HairStyles.FadeShapeCode(fadeShape));
            _mpb.SetFloat(HardPart, HairStyles.HardPartCode(hardPart));
            _mpb.SetFloat(HairDesign, HairStyles.HairDesignCode(hairDesign));
            _mpb.SetFloat(Waves, waves);
            _mpb.SetFloat(WaveSwirl, Mathf.Clamp01(waveSwirl));
            // Dyed top on painted fades only when no hair mesh is attached (under twists/locs the scalp stays root-colored)
            float paintedTip = hasHairMesh ? 0f : Mathf.Clamp01(hairTipLength);
            SetLinear(_mpb, HairTipColor, hairTipColor.linear);
            _mpb.SetFloat(HairTipLength, paintedTip);
            _mpb.SetFloat(ScalpPart, Mathf.Clamp01(scalpPart));
            _mpb.SetFloat(ScalpSleek, Mathf.Clamp01(scalpSleek));
            _mpb.SetFloat(PartLine, Mathf.Clamp01(partLine));

            // the facial hair style's 3D model (BeardShell slot), if attached: the paint under it thins out (BeardStyles)
            var allCards = GetComponentsInChildren<BeardCards>(true);
            string styleSlot = CharacterRecipeApplier.BeardShellSlot + ":";
            bool styleModel = false;
            foreach (var cards in allCards)
                if (cards.name.StartsWith(styleSlot)) styleModel = true;
            bool known = BeardStyles.TryGet(beardStyle, out var facialHair);
            bool photoBeard = beardStyle == PhotoBeard.Style; // the photo's own paint is in the decal map, its model is cut to shape
            float beardPaint = photoBeard ? 0f : !known ? 1f : styleModel ? facialHair.paintUnderModel : facialHair.cardsStandIn ? 1f : 0.65f;

            SetLinear(_mpb, BeardColor, beardColor.linear);
            _mpb.SetFloat(ShaveShadow, Mathf.Clamp01(shaveShadow) * (photoBeard ? 0.35f : 1f));
            _mpb.SetFloat(Mustache, mustache);
            _mpb.SetFloat(ChinBeard, chinBeard);
            _mpb.SetFloat(JawBeard, jawBeard);
            _mpb.SetFloat(BeardDensity, beardDensity * beardPaint);

            SetLinear(_mpb, UnderwearColor, underwearColor.linear);
            _mpb.SetFloat(UnderwearBottom, underwear ? 1f : 0f);
            // never under a worn top (CharacterOutfit turns it off there; 2026-12-07: every look edit turned the painted bra back on
            // under a scooped top)
            bool topWorn = TryGetComponent<CharacterOutfit>(out var outfitNow) && outfitNow.WearsTop;
            _mpb.SetFloat(UnderwearTop, underwear && !topWorn ? 1f : 0f);
            SetWaist(_mpb);
            body.SetPropertyBlock(_mpb, 0);

            // hair meshes attached by CharacterParts ("Hair:<mesh>") and the brows take the hair color,
            // the beard cards ("Beard:<mesh>") and volumetric beards ("BeardShell:<mesh>") the beard color
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                bool beard = r.name.StartsWith("Beard:") || r.name.StartsWith(CharacterRecipeApplier.BeardShellSlot + ":");
                bool isHair = r.name.StartsWith("Hair:");
                if (!beard && !isHair && !r.name.StartsWith("Brows:") && !r.name.StartsWith("Lashes:") &&
                    r.name != "Eyebrows") continue;
                var hairMpb = new MaterialPropertyBlock();
                r.GetPropertyBlock(hairMpb);
                SetLinear(hairMpb, HairColor, (beard ? beardColor : hairColor).linear);
                if (isHair)
                {
                    SetLinear(hairMpb, TipColor, hairTipColor.linear);
                    hairMpb.SetFloat(TipLength, Mathf.Clamp01(hairTipLength));
                }
                if (r.name.StartsWith("Brows:") && r.sharedMaterial != null && r.sharedMaterial.HasProperty(BlendGain))
                    hairMpb.SetFloat(BlendGain, r.sharedMaterial.GetFloat(BlendGain) * (1f - PhotoBrowFade * photoBrows) * (maleSkin ? 1f : FemaleBrowGain));
                r.SetPropertyBlock(hairMpb);
            }
            if (TryGetComponent<HairStrandRenderer>(out var strandHair) && strandHair.IsStrandEngineActive)
                // the style decides (2026-12-07: hasHairMesh was passed, so the styles without dyed tips got them in strands)
                strandHair.SetColors(hairColor, hairTipColor, hairTipLength, hasHairMesh && HairStyles.SupportsDyedTips(strandHair.StyleId));
            // The recipe's own beard model (BeardShell slot, picked by beard.style) wins: the prefab's built-in beard
            // ("Beard:", strand cards or the default full shell that make_hair.py also writes as beard.fbx) steps
            // aside, so a goatee never shows a full beard and a full beard is never drawn twice. Strand cards may
            // stay at beardCardsWithShell; a built-in shell under a chosen model always hides.
            foreach (var cards in allCards)
            {
                if (photoBeard)
                {
                    float on = cards.name.StartsWith(styleSlot) ? 1f : 0f;
                    cards.SetBeard(on, on, on, beardDensity);
                    continue;
                }
                float k = cards.name.StartsWith(styleSlot) ? 1f
                        : styleModel ? (cards.IsShell ? 0f : Mathf.Clamp01(beardCardsWithShell))
                        : known && !facialHair.cardsStandIn ? 0f : 1f;
                cards.SetBeard(mustache * k, chinBeard * k, jawBeard * k, beardDensity);
            }

            var eyes = Find("Eyes");
            var eyeTex = eyeTextures?.FirstOrDefault(t => t != null && t.name.EndsWith("_" + eyeColor));
            if (eyes != null && eyeTex != null)
            {
                var eyeMpb = new MaterialPropertyBlock();
                eyes.GetPropertyBlock(eyeMpb, 0);
                eyeMpb.SetTexture(BaseMap, eyeTex);
                eyes.SetPropertyBlock(eyeMpb, 0);
            }
            // Physiological gingival melanin pigmentation scales smoothly with skin tone (warm coral-rose on lighter skin,
            // natural deeper rose-terracotta/plum gingival pigmentation on medium-deep & deep Black skin tones).
            float gumMelanin = Mathf.SmoothStep(0.30f, 0.92f, skinTone);
            var mouthMpb = new MaterialPropertyBlock();
            foreach (var partName in new[] { "TeethUpper", "TeethLower", "Tongue" })
            {
                var mr = Find(partName);
                if (mr == null) continue;
                mr.GetPropertyBlock(mouthMpb);
                mouthMpb.SetFloat(GumMelanin, gumMelanin);
                mr.SetPropertyBlock(mouthMpb);
            }
            // a new block above (eyes, hair colors, mouth) must carry the art style's switches too
            if (TryGetComponent<CharacterStyle>(out var artStyle)) artStyle.Refresh();
        }

        /// <summary>Ink sits under the melanin: a little weaker on deep skin. A person's own skin and facial hair from a photo (in the same
        /// map) were measured, they are exactly as strong as they are.</summary>
        public static float DecalStrengthOf(float skinTone, bool measured) => measured ? 1f : Mathf.Lerp(1f, 0.82f, skinTone);

        /// <summary>Copy the look from a recipe and apply it (shapes are handled by CharacterRecipeApplier). The hairstyle's
        /// scalp rule (<see cref="scalpPart"/>, painted density under a mesh) is set afterwards by CharacterRecipeApplier.ApplyLook.</summary>
        public void FromRecipe(CharacterRecipe r) => FromRecipe(r, true);

        public void FromRecipe(CharacterRecipe r, bool apply)
        {
            skinTone = r.skinTone;
            undertone = r.undertone;
            redness = r.redness;
            lipTint = r.lipTint;
            // the anime style draws flat skin: a photo's measured skin (moles, under-eye tone, lip color, painted brows) stays out
            var photo = ArtStyles.IsAnime(r.style) ? null : PhotoSkinSetting.Of(r);
            photoBrows = photo != null ? Mathf.Clamp01(photo.brows) * Mathf.Clamp01(photo.strength) : 0f;
            lipPhoto = photo != null ? Vector3.Lerp(Vector3.one, photo.lips, Mathf.Clamp01(photo.strength)) : Vector3.one;
            // a photo skin's lip colors were measured against the lip model of its day (its version; 0 or 1 = model 1)
            lipModel = photo != null ? Mathf.Clamp(photo.version, 1, SkinToneModel.LipModel) : SkinToneModel.LipModel;
            oiliness = r.oiliness;
            roughness = Mathf.Clamp(r.roughness, -1f, 1f);
            maleSkin = r.bodyType != "Female";
            eyeColor = string.IsNullOrEmpty(r.eyeColor) ? "DarkBrown" : r.eyeColor;
            var h = r.hair ?? new HairSettings();
            hairDensity = h.style == "bald" ? 0f : h.density;
            fadeHeight = h.fadeHeight;
            fadeMin = h.fadeMin;
            fadeShape = HairStyles.NormalizeFadeShape(h.fadeShape);
            hardPart = HairStyles.NormalizeHardPart(h.hardPart);
            hairDesign = HairStyles.NormalizeDesign(h.design);
            waves = h.waves;
            waveSwirl = h.style == "waves_720" ? 1f : 0f;
            lineUp = h.lineUp;
            hairlineHeight = Mathf.Clamp(h.hairline, -1f, 1f);
            hairlineShape = HairStyles.NormalizeHairlineShape(h.hairlineShape);
            scalpPart = 0f;
            scalpSleek = 0f;
            partLine = 0f;
            // an empty or bad hex gets the default, never the previous character's color
            hairColor = ParseColor(h.color, DefaultHairColor);
            bool hasTips = !string.IsNullOrEmpty(h.tipColor) && h.tipLength > 0.001f;
            hairTipColor = hasTips ? ParseColor(h.tipColor, hairColor) : hairColor;
            hairTipLength = hasTips ? Mathf.Clamp(h.tipLength, 0f, 0.85f) : 0f;
            hasHairMesh = false;
            var b = r.beard ?? new BeardSettings();
            mustache = b.mustache;
            chinBeard = b.chin;
            jawBeard = b.jaw;
            beardDensity = b.density;
            beardColor = ParseColor(b.color, DefaultHairColor);
            beardStyle = BeardStyles.Resolve(b);
            shaveShadow = b.ResolveShadow(r.bodyType);
            if (apply) Apply();
        }

        static readonly Color DefaultHairColor = new Color(0.051f, 0.043f, 0.039f); // the fields' own defaults

        static Color ParseColor(string hex, Color fallback) =>
            !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out var c) ? c : fallback;
    }

    /// <summary>Applies a whole recipe (hairstyle, beard, shapes, height, look) to a character instance.
    /// The steps are public too, so the creator can change one thing live without re-applying everything.</summary>
    public static class CharacterRecipeApplier
    {
        /// <summary>CharacterParts slot of the volumetric beard model (renderers "BeardShell:&lt;mesh&gt;").
        /// The strand cards baked into the prefab keep their own "Beard:" names.</summary>
        public const string BeardShellSlot = "BeardShell";

        public const float MinHeight = 0.88f, MaxHeight = 1.12f;

        public static void Apply(GameObject character, CharacterRecipe recipe, HairLibrary hairLibrary = null)
        {
            if (character == null || recipe == null) return;
            FarShapes.RestoreAll(character); // every renderer on its own mesh while the recipe measures and copies them
            // part meshes first, so the shape sliders below also reach the hair and beard
            var hairStyle = ApplyHairStyle(character, recipe, hairLibrary);
            ApplyBeardStyle(character, recipe, hairLibrary);
            ApplyPersonalFace(character, recipe);
            ApplyShapes(character, recipe);
            ApplyHeight(character, recipe);
            ApplyLook(character, recipe, hairStyle);
            ApplyDecals(character, recipe);
            ApplyOutfit(character, recipe);
            ApplyStyle(character, recipe);
            ApplyHairStrands(character, recipe);
            // twist bones, eye-bone turns and face clips (2026-12-07): prefabs carry them; older prefabs and bare models get them here
            CharacterRig.Ensure(character);
            // far away the shape sliders are baked into the meshes (2026-12-08, FarShapes)
            FarShapes.Ensure(character);
        }

        /// <summary>Revertable individual-strand hair rendering, flyaways, laid edges / baby hairs, and per-strand XPBD physics.
        /// Set <c>HairStrandSystem.GlobalMode = HairStrandMode.Legacy</c> or <c>recipe.hair.strandMode = "legacy"</c> to restore
        /// 100% original legacy cards/tubes and 15-node HairSway losslessly.</summary>
        public static void ApplyHairStrands(GameObject character, CharacterRecipe recipe)
        {
            if (character == null || recipe == null) return;
            var mode = HairStrandSystem.ResolveMode(recipe);
            if (!character.TryGetComponent<HairStrandRenderer>(out var strands))
            {
                if (mode == HairStrandMode.Legacy) return;
                strands = character.AddComponent<HairStrandRenderer>();
            }
            strands.ConfigureFromRecipe(recipe);
            // the strand renderer ("HairStrands:GPU") may only exist from now on: an anime character's toon switches go into it too
            if (character.TryGetComponent<CharacterStyle>(out var style) && style.IsAnime) style.Refresh();
        }

        /// <summary>The art style (ArtStyles): realistic or anime. Same character, other look: the character shaders' toon mode and
        /// outlines, and the style's face offsets on top of the sliders. Characters that never leave the realistic style get nothing.</summary>
        public static void ApplyStyle(GameObject character, CharacterRecipe recipe)
        {
            bool anime = ArtStyles.IsAnime(recipe.style);
            if (!character.TryGetComponent<CharacterStyle>(out var style))
            {
                if (!anime) return;
                style = character.AddComponent<CharacterStyle>();
            }
            style.Set(recipe.style, recipe.bodyType);
        }

        /// <summary>Tattoos, freckles, scars (CharacterDecals on the prefab knows the decal library).</summary>
        public static void ApplyDecals(GameObject character, CharacterRecipe recipe)
        {
            if (character == null || recipe == null || !character.TryGetComponent<CharacterDecals>(out var decals)) return;
            PhotoBeardSetting hair = null;
            if (PhotoBeard.Wanted(recipe))
            {
                hair = recipe.photoBeard.Clone();
                hair.strength *= Mathf.Clamp01(recipe.beard.density / 0.9f); // the creator's density slider thins the paint too
            }
            // the anime style's skin is flat: tattoos and a photo beard stay, the photo's measured skin does not
            decals.SetAll(recipe.decals, ArtStyles.IsAnime(recipe.style) ? null : PhotoSkinSetting.Of(recipe), hair);
        }

        /// <summary>Clothing (CharacterOutfit on the prefab knows the clothing library).</summary>
        public static void ApplyOutfit(GameObject character, CharacterRecipe recipe)
        {
            if (character.TryGetComponent<CharacterOutfit>(out var outfit)) outfit.Apply(recipe);
            if (character.TryGetComponent<PersonalFace>(out var personal)) personal.AdoptShown(); // hair a hat was hiding
            if (character.TryGetComponent<CharacterStyle>(out var style)) style.Refresh();        // new pieces get the art style
        }

        /// <summary>Attach the recipe's hairstyle mesh (or remove it for painted styles). Returns the style's entry.
        /// Does nothing without a hair library.</summary>
        public static HairLibrary.Entry ApplyHairStyle(GameObject character, CharacterRecipe recipe, HairLibrary hairLibrary)
        {
            if (hairLibrary == null) return null;
            var parts = Parts(character);
            // long hanging styles are worn the recipe's way (HairDrapes: front, back, over one shoulder), else their default way
            var worn = HairDrapes.Resolve(hairLibrary, recipe.hair?.style, recipe.bodyType, recipe.hair?.drape);
            if (worn.model != null)
            {
                var body = worn.mirror ? BodyBind.BodyRenderer(character) : null;
                bool canMirror = body != null && worn.model.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .All(r => r.sharedMesh != null && r.sharedMesh.isReadable);
                var attached = canMirror ? parts.Attach("Hair", worn.model, src => HairDrapes.Mirror(src, body)) : parts.Attach("Hair", worn.model);
                HairFarLods.Tag(attached, worn.model); // cheaper meshes far away (FarShapes)
                // hanging hair swings a little with the body (HairSway: one spring per character, applied in the Hair shader)
                if (!character.TryGetComponent<HairSway>(out _)) character.AddComponent<HairSway>();
            }
            else parts.Remove("Hair");
            return worn.entry;
        }

        /// <summary>Attach the volumetric beard model of the recipe's facial hair style (Hair/beard_&lt;style&gt;.fbx), or
        /// remove it when the style has none: painted stubble and strand cards then show the beard alone.</summary>
        public static HairLibrary.Entry ApplyBeardStyle(GameObject character, CharacterRecipe recipe, HairLibrary hairLibrary)
        {
            if (hairLibrary == null) return null;
            var parts = Parts(character);
            if (PhotoBeard.Wanted(recipe))
            {
                // the beard in the person's photo, cut out of the full model
                var full = BeardSource(hairLibrary, recipe);
                var body = BodyBind.BodyRenderer(character);
                var fullModel = full != null && body != null ? full.Model : null;   // loaded only when it will be worn
                if (fullModel == null)
                {
                    parts.Remove(BeardShellSlot);
                    return null;
                }
                PhotoBeard.Wear(parts, BeardShellSlot, fullModel, body, recipe.photoBeard);
                return full;
            }
            var entry = BeardSource(hairLibrary, recipe);
            var model = entry?.Model;
            if (model != null)
            {
                foreach (var smr in parts.Attach(BeardShellSlot, model))
                    if (smr.GetComponent<BeardCards>() == null) smr.gameObject.AddComponent<BeardCards>();
            }
            else parts.Remove(BeardShellSlot);
            return entry;
        }

        /// <summary>The beard entry <see cref="ApplyBeardStyle"/> wears for the recipe (the full model a photo beard is cut from), picked
        /// without loading its model: what a preload reads ahead (CharacterPreload). Null when the style has no model.</summary>
        public static HairLibrary.Entry BeardSource(HairLibrary hairLibrary, CharacterRecipe recipe) =>
            hairLibrary == null || recipe == null ? null
            : PhotoBeard.Wanted(recipe) ? hairLibrary.FindBeard(PhotoBeard.ModelStyle, recipe.bodyType)
            : hairLibrary.FindBeard(BeardStyles.Resolve(recipe.beard), recipe.bodyType);

        // TryGetComponent, not GetComponent ?? AddComponent: in the editor's Play mode a missing component comes back
        // as a "fake null" object that ?? does not catch
        static CharacterParts Parts(GameObject character) =>
            character.TryGetComponent<CharacterParts>(out var parts) ? parts : character.AddComponent<CharacterParts>();

        /// <summary>The person's own face on top of the sliders (PersonalFace on the prefab).</summary>
        public static void ApplyPersonalFace(GameObject character, CharacterRecipe recipe)
        {
            if (character.TryGetComponent<PersonalFace>(out var personal)) personal.Apply(PersonalFaceSetting.Of(recipe));
        }

        public static void ApplyShapes(GameObject character, CharacterRecipe recipe)
        {
            var shapes = character.GetComponent<CharacterBlendshapes>();
            if (shapes == null) return;
            shapes.Build(true);
            shapes.ResetAll();
            if (recipe.shapes != null)
            foreach (var s in recipe.shapes)
                if (s != null && !string.IsNullOrEmpty(s.name)) shapes.Set(s.name, Mathf.Clamp01(s.value));
            if (character.TryGetComponent<PersonalFace>(out var personal)) personal.SetStrength(personal.Worn.strength);
        }

        public static void ApplyHeight(GameObject character, CharacterRecipe recipe)
        {
            float h = Mathf.Clamp(recipe.heightScale <= 0 ? 1f : recipe.heightScale, MinHeight, MaxHeight);
            character.transform.localScale = Vector3.one * h;
        }

        /// <summary>Skin, eyes, painted hair, facial hair and part colors. <paramref name="hairStyle"/> is the
        /// attached hairstyle entry (it decides how much painted scalp hair shows under it).</summary>
        public static void ApplyLook(GameObject character, CharacterRecipe recipe, HairLibrary.Entry hairStyle)
        {
            var look = character.GetComponent<CharacterAppearance>();
            if (look == null) return;
            look.FromRecipe(recipe, false);
            string style = recipe.hair?.style;
            if (hairStyle != null && hairStyle.HasModel)
            {
                look.hasHairMesh = true;
                // the style decides how much painted hair shows under it. Parted styles (braids, cornrows) are capped by
                // HairStyles whatever styles.json says: their parts are bare scalp, never a buzz cut or a line-up band
                var scalp = HairStyles.Scalp(style, hairStyle.paintedDensity);
                look.hairDensity *= scalp.paintedDensity;
                look.scalpPart = scalp.part;
                look.scalpSleek = scalp.sleek;
                look.partLine = scalp.partLine;
                // a 3D short cut brings its own hairline: a crisp painted line-up under it would show as a second edge
                if (HairStyles.IsShortCut(style)) look.lineUp *= 0.45f;
            }
            else if (HairStyles.TryGetShortCut(style, out var cut) && cut.fallbackWaves > look.waves)
            {
                // a 3D short cut whose mesh is not imported yet (before a Blender sync): its painted stand-in
                look.waves = cut.fallbackWaves;
            }
            look.Apply();
            if (character.TryGetComponent<PersonalFace>(out var personal)) personal.AdoptShown(); // a beard may have appeared
        }
    }
}
