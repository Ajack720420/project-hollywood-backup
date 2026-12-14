using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SlopCreator.Characters;
using UnityEngine;

namespace SlopCreator.CharacterCreator
{
    /// <summary>
    /// What the creator offers: slider groups per tab (blendshape names from the export manifest), labels,
    /// safe maximums, body-type presets, painted hairstyles, color swatches. Pure data, no UI.
    /// </summary>
    public static class CreatorCatalog
    {
        /// <summary>One slider. Several shapes = one slider that drives all of them (left + right eyelid). A pair (see
        /// <see cref="Pair"/>) is one slider from -negMax to +max: below 0 it sets the negative shape, above 0 the positive
        /// one (detailed face shapes come as FaceNostrilNarrow / FaceNostrilWide).</summary>
        public sealed class ShapeDef
        {
            public readonly string label;
            public readonly float max;
            public readonly string[] shapes;
            public readonly string[] negShapes = System.Array.Empty<string>();
            public readonly float negMax;

            public ShapeDef(string label, string shape, float max = 1f) : this(label, max, shape) { }

            public ShapeDef(string label, float max, params string[] shapes)
            {
                this.label = label;
                this.max = max;
                this.shapes = shapes;
            }

            ShapeDef(string label, string negative, string positive, float negMax, float posMax)
            {
                this.label = label;
                max = posMax;
                this.negMax = negMax;
                shapes = new[] { positive };
                negShapes = new[] { negative };
            }

            /// <summary>One two-sided slider over two shapes ("Nostril width": narrow - wide).</summary>
            public static ShapeDef Pair(string label, string negative, string positive, float negMax = 1f, float posMax = 1f) =>
                new ShapeDef(label, negative, positive, negMax, posMax);

            public bool IsPair => negShapes.Length > 0;
            public IEnumerable<string> AllShapes => shapes.Concat(negShapes);
            public string Key => shapes[0];

            /// <summary>Safe maximum of one of this slider's shapes.</summary>
            public float MaxFor(string shape) => negShapes.Contains(shape) ? negMax : max;
        }

        static ShapeDef Pair(string label, string negative, string positive, float negMax = 1f, float posMax = 1f) =>
            ShapeDef.Pair(label, negative, positive, negMax, posMax);

        public sealed class Section
        {
            public readonly string title;
            public readonly ShapeDef[] sliders;

            public Section(string title, params ShapeDef[] sliders)
            {
                this.title = title;
                this.sliders = sliders;
            }
        }

        // ------------------------------------------------------------------ face tabs

        public static readonly Section[] FaceAncestry =
        {
            new Section("Ancestry",
                new ShapeDef("Black features", "FaceBlackFace"),
                new ShapeDef("South Asian / Middle Eastern", "FaceIndianFace"),
                new ShapeDef("East Asian", "FaceJapanFace")),
            new Section("Face shape",
                new ShapeDef("Round face", "FaceRoundFace"),
                new ShapeDef("Long face", "FaceLongFace"),
                new ShapeDef("Age (old face)", "FaceOldFace"),
                new ShapeDef("Masculine sculpt", "FaceMasculineSculpt"),
                new ShapeDef("Chiseled / model", "FaceChiseledModel")),
            // PLAN known issue: flatten + stretch both at max push an eye corner out, so they stop at 0.6
            new Section("More sculpt",
                new ShapeDef("Flatten face", "FaceFlattenFace", 0.6f),
                new ShapeDef("Stretch face", "FaceStretchFace", 0.6f),
                new ShapeDef("Asymmetry", "FaceSymmetry", 0.6f)),
            // detailed face shapes (tools/blender_scripts/face_shapes.py: male face overhaul, women since the female face pass
            // 2026-12-02 at their own ranges); the UI only shows sliders the character has
            new Section("Head",
                Pair("Head width", "FaceHeadNarrow", "FaceHeadWide"),
                Pair("Head length  (short - long)", "FaceHeadShort", "FaceHeadLong"),
                Pair("Forehead height  (short - tall)", "FaceForeheadShort", "FaceForeheadTall"),
                Pair("Forehead width  (narrow - wide)", "FaceForeheadNarrow", "FaceForeheadWide"),
                Pair("Forehead angle  (upright - sloped)", "FaceForeheadUpright", "FaceForeheadSloped"),
                Pair("Temples", "FaceTemplesNarrow", "FaceTemplesWide"),
                Pair("Midface width", "FaceMidfaceNarrow", "FaceMidfaceWide")),
        };

        public static readonly Section[] Nose =
        {
            new Section("Nose",
                new ShapeDef("Smaller nose", "FaceNoseSmall"),
                new ShapeDef("Nose width", "FaceNoseWide"),
                new ShapeDef("Narrow nose", "FaceNoseNarrow"),
                new ShapeDef("Nostril flare", "FaceNostrilsFlare"),
                new ShapeDef("Bridge hump", "FaceNoseHump"),
                new ShapeDef("Nose height", "FaceNoseHeight"),
                new ShapeDef("Nose angle", "FaceNoseAngle"),
                new ShapeDef("Snub tip", "FaceNoseSnub"),
                new ShapeDef("Tip down", "FaceNoseTipDown"),
                new ShapeDef("Sculpted nose", "FaceSculptedNose")),
            new Section("Nose detail",
                Pair("Bridge width", "FaceNoseBridgeNarrow", "FaceNoseBridgeWide"),
                Pair("Bridge height  (low - high)", "FaceNoseBridgeLow", "FaceNoseBridgeHigh"),
                Pair("Nose length  (short - long)", "FaceNoseShort", "FaceNoseLong"),
                Pair("Tip size", "FaceNoseTipSmall", "FaceNoseTipBig"),
                Pair("Tip angle  (down - up)", "FaceNoseTipDrop", "FaceNoseTipLift"),
                Pair("Tip projection", "FaceNoseTipBack", "FaceNoseTipForward"),
                Pair("Nostril width", "FaceNostrilNarrow", "FaceNostrilWide"),
                Pair("Nostril thickness", "FaceNostrilThin", "FaceNostrilThick")),
        };

        public static readonly Section[] JawCheeksMouth =
        {
            new Section("Jaw & chin",
                new ShapeDef("Jaw width", "FaceJawWidth"),
                new ShapeDef("Chin size", "FaceChinSize"),
                Pair("Jaw angle width", "FaceJawAngleNarrow", "FaceJawAngleWide"),
                Pair("Jaw angle height  (low - high)", "FaceJawAngleLow", "FaceJawAngleHigh"),
                new ShapeDef("Jawline definition", "FaceJawlineSharp"),
                Pair("Chin width", "FaceChinNarrow", "FaceChinWide"),
                Pair("Chin height  (short - tall)", "FaceChinShort", "FaceChinTall"),
                Pair("Chin projection  (back - forward)", "FaceChinBack", "FaceChinForward")),
            new Section("Cheeks",
                new ShapeDef("Cheekbones", "FaceCheekbones"),
                new ShapeDef("Cheek fullness", "FaceCheeksSize"),
                Pair("Cheekbone width", "FaceCheekboneNarrow", "FaceCheekboneWide"),
                Pair("Cheekbone height  (low - high)", "FaceCheekboneLow", "FaceCheekboneHigh"),
                Pair("Cheek volume  (hollow - full)", "FaceCheekHollow", "FaceCheekFull")),
            new Section("Mouth & lips",
                new ShapeDef("Lip fullness", "FaceLipsToMegalips"),
                new ShapeDef("Mouth width", "FaceMouthWidth"),
                new ShapeDef("Mouth height", "FaceMouthHeight"),
                new ShapeDef("Mouth size", "FaceMouthSize"),
                new ShapeDef("Mouth down", "FaceMouthDown"),
                Pair("Upper lip  (thin - full)", "FaceLipUpperThin", "FaceLipUpperFull"),
                Pair("Lower lip  (thin - full)", "FaceLipLowerThin", "FaceLipLowerFull"),
                Pair("Lip projection  (back - forward)", "FaceLipsBack", "FaceLipsForward"),
                Pair("Upper lip length  (short - long)", "FacePhiltrumShort", "FacePhiltrumLong"),
                Pair("Mouth corners  (down - up)", "FaceLipCornersDown", "FaceLipCornersUp"),
                new ShapeDef("Cupid's bow", "FaceCupidsBow")),
        };

        public static readonly Section[] EyesBrowsEars =
        {
            new Section("Eyes",
                new ShapeDef("Eye shape", "FaceEyesShape"),
                new ShapeDef("Eye spacing", "FaceEyesSpacing"),
                new ShapeDef("Eye spacing (wide)", "FaceEyesSpacingWide"),
                new ShapeDef("Eyes up", "FaceEyesUp"),
                new ShapeDef("Eyes down", "FaceEyesDown"),
                Pair("Eye size", "FaceEyesSmall", "FaceEyesBig"),
                Pair("Eye openness  (narrow - open)", "FaceEyesNarrow", "FaceEyesOpen"),
                Pair("Eye tilt  (down - up)", "FaceEyeTiltDown", "FaceEyeTiltUp"),
                new ShapeDef("Hooded lids", "FaceEyesHooded"),
                Pair("Lower lid  (down - up)", "FaceLowerLidDown", "FaceLowerLidUp"),
                Pair("Eye depth  (shallow - deep)", "FaceEyesShallow", "FaceEyesDeep")),
            new Section("Brows",
                new ShapeDef("Brow up", "FaceBrowUp"),
                new ShapeDef("Brow down", "FaceBrowDown"),
                new ShapeDef("Brow size", "FaceEyebrowSize"),
                Pair("Brow ridge  (flat - deep)", "FaceBrowRidgeFlat", "FaceBrowRidgeDeep")),
            new Section("Ears",
                new ShapeDef("Ear size", "FaceEarSize"),
                new ShapeDef("Ear height", "FaceEarHeight"),
                new ShapeDef("Ear shape", "FaceEarsShaped"),
                new ShapeDef("Ear stretch", "FaceEarStretch")),
            // the presets' relaxed resting face (lip sync blinks start from it and return to it)
            new Section("Resting face",
                new ShapeDef("Relaxed lids", 0.5f, "eyeBlinkLeft", "eyeBlinkRight"),
                new ShapeDef("Squint", 0.6f, "eyeSquintLeft", "eyeSquintRight")),
        };

        // ------------------------------------------------------------------ face types (men)

        /// <summary>A starting face: a named mix of face sliders, picked in the Face tab and then fine-tuned with the sliders.</summary>
        public sealed class FaceType
        {
            public readonly string id, label;
            public readonly (string shape, float value)[] shapes;

            public FaceType(string id, string label, params (string, float)[] shapes)
            {
                this.id = id;
                this.label = label;
                this.shapes = shapes;
            }
        }

        /// <summary>
        /// Twelve clearly different men that all look good (male face overhaul, 2026-11-24), built on the new base head mostly
        /// from the detailed shapes (tools/blender_scripts/face_shapes.py), each with its own face outline, nose, lips and
        /// eyes. Signature features go up to 1 on purpose: every detailed shape is a few millimetres, and at half strength
        /// the types read as one man's brothers. "Black features" (FaceBlackFace) was rebalanced for men in the export
        /// (face_base.py): safe at any value. "Classic" is the default man (Photo Match also starts from it).
        /// </summary>
        public static readonly FaceType[] MaleFaceTypes =
        {
            new FaceType("classic", "Classic", ("FaceBlackFace", 0.5f), ("FaceMasculineSculpt", 0.45f), ("FaceNoseTipBig", 0.2f),
                ("FaceNoseBridgeLow", 0.2f), ("FaceLipUpperFull", 0.3f), ("FaceLipLowerFull", 0.35f), ("FaceJawlineSharp", 0.4f),
                ("FaceChinWide", 0.25f), ("FaceCheekboneHigh", 0.2f), ("FaceEyesOpen", 0.1f)),
            new FaceType("chiseled", "Chiseled", ("FaceBlackFace", 0.4f), ("FaceMasculineSculpt", 0.7f), ("FaceChiseledModel", 0.5f),
                ("FaceJawAngleWide", 0.5f), ("FaceJawAngleLow", 0.4f), ("FaceJawlineSharp", 1f), ("FaceChinWide", 0.6f),
                ("FaceChinForward", 0.5f), ("FaceCheekboneWide", 0.45f), ("FaceCheekboneHigh", 0.5f), ("FaceCheekHollow", 1f),
                ("FaceNoseBridgeHigh", 0.6f), ("FaceNostrilNarrow", 0.4f), ("FaceNoseTipSmall", 0.2f), ("FaceBrowRidgeDeep", 0.3f),
                ("FaceEyesNarrow", 0.4f), ("FaceHeadWide", 0.3f), ("FaceEyesDeep", 0.4f), ("FaceLipsBack", 0.3f),
                ("FaceEyeTiltDown", 0.3f)),
            new FaceType("baby_face", "Baby face", ("FaceBlackFace", 0.5f), ("FaceRoundFace", 0.65f), ("FaceCheekFull", 0.9f),
                ("FaceNoseShort", 0.9f), ("FaceNoseTipBig", 0.5f), ("FaceNoseTipLift", 0.6f), ("FaceNoseBridgeLow", 0.8f),
                ("FaceLipUpperFull", 0.55f), ("FaceLipLowerFull", 0.6f), ("FaceChinShort", 0.8f), ("FaceJawAngleNarrow", 0.2f),
                ("FaceEyesBig", 1f), ("FaceEyesOpen", 0.6f), ("FaceBrowRidgeFlat", 1f), ("FaceForeheadUpright", 1f),
                ("FaceForeheadShort", 0.35f), ("FaceBrowUp", 0.3f), ("FaceBrowDown", 0f)),
            new FaceType("broad", "Broad", ("FaceBlackFace", 0.65f), ("FaceMasculineSculpt", 0.5f), ("FaceRoundFace", 0.35f),
                ("FaceHeadWide", 0.9f), ("FaceForeheadWide", 0.65f), ("FaceJawAngleWide", 0.5f), ("FaceMidfaceWide", 0.8f), ("FaceCheekboneWide", 0.7f),
                ("FaceCheekFull", 0.6f), ("FaceNostrilWide", 0.9f), ("FaceNoseBridgeWide", 1f), ("FaceNoseTipBig", 0.6f),
                ("FaceLipLowerFull", 0.5f), ("FaceChinWide", 1f), ("FaceEyesSmall", 0.6f), ("FaceMouthSize", 0.15f)),
            new FaceType("long_lean", "Long & lean", ("FaceBlackFace", 0.45f), ("FaceMasculineSculpt", 0.4f), ("FaceLongFace", 0.75f),
                ("FaceHeadNarrow", 0.75f), ("FaceForeheadTall", 0.60f), ("FaceForeheadNarrow", 0.45f), ("FaceChinTall", 1f), ("FaceNoseLong", 0.9f), ("FacePhiltrumLong", 0.5f),
                ("FaceCheekHollow", 1f), ("FaceJawAngleNarrow", 0.6f), ("FaceMidfaceNarrow", 0.7f), ("FaceTemplesNarrow", 0.2f),
                ("FaceNoseBridgeNarrow", 0.3f), ("FaceEyesHooded", 0.6f)),
            new FaceType("full_features", "Full features", ("FaceBlackFace", 0.95f), ("FaceMasculineSculpt", 0.4f),
                ("FaceNostrilWide", 0.8f), ("FaceNostrilThick", 0.6f), ("FaceNoseBridgeLow", 0.9f), ("FaceNoseTipBig", 0.8f),
                ("FaceLipUpperFull", 1f), ("FaceLipLowerFull", 1f), ("FaceLipsForward", 0.7f), ("FaceCheekboneWide", 0.5f),
                ("FaceEyesBig", 0.4f), ("FaceChinBack", 0.4f)),
            new FaceType("angular", "Angular", ("FaceBlackFace", 0.3f), ("FaceMasculineSculpt", 0.5f), ("FaceEyeTiltUp", 1f),
                ("FaceEyesHooded", 0.4f), ("FaceCheekboneHigh", 1f), ("FaceCheekboneWide", 0.9f), ("FaceCheekHollow", 1f),
                ("FaceNoseBridgeHigh", 0.8f), ("FaceNoseTipForward", 0.6f), ("FaceNostrilNarrow", 0.5f), ("FaceJawlineSharp", 1f),
                ("FaceChinNarrow", 1f), ("FaceChinForward", 0.5f), ("FaceLipUpperThin", 0.3f), ("FaceHeadNarrow", 0.3f),
                ("FaceNoseHump", 0.4f), ("FaceNoseLong", 0.4f), ("FaceChinTall", 0.5f), ("FaceJawAngleNarrow", 0.5f),
                ("FaceEyesNarrow", 0.4f), ("FaceLipLowerThin", 0.2f)),
            new FaceType("rugged", "Rugged (older)", ("FaceBlackFace", 0.45f), ("FaceMasculineSculpt", 0.9f), ("FaceOldFace", 0.6f),
                ("FaceForeheadTall", 0.35f), ("FaceForeheadWide", 0.30f),
                ("FaceBrowRidgeDeep", 0.8f), ("FaceEyesDeep", 0.9f), ("FaceEyesHooded", 0.7f), ("FaceJawAngleWide", 0.45f),
                ("FaceChinWide", 0.7f), ("FaceNoseTipBig", 0.8f), ("FaceNoseLong", 0.6f), ("FaceNostrilThick", 0.6f),
                ("FaceNoseHump", 0.35f), ("FaceLipCornersDown", 0.6f), ("FaceLipUpperThin", 0.6f), ("FaceBrowDown", 0.3f),
                ("FaceNoseBridgeWide", 0.4f)),
            new FaceType("pretty_boy", "Pretty boy", ("FaceBlackFace", 0.4f), ("FaceMasculineSculpt", 0.15f), ("FaceChiseledModel", 0.3f),
                ("FaceNoseTipSmall", 0.9f), ("FaceNoseBridgeNarrow", 0.7f), ("FaceNostrilNarrow", 0.7f), ("FaceNoseShort", 0.3f),
                ("FaceEyesBig", 0.9f), ("FaceEyeTiltUp", 0.7f), ("FaceEyesOpen", 0.4f), ("FaceLipUpperFull", 0.6f),
                ("FaceLipLowerFull", 0.5f), ("FaceCupidsBow", 1f), ("FaceLipCornersUp", 0.6f), ("FaceChinShort", 0.4f),
                ("FaceChinNarrow", 0.4f), ("FaceJawAngleNarrow", 0.5f), ("FaceCheekboneHigh", 0.7f), ("FaceBrowRidgeFlat", 0.5f),
                ("FaceHeadNarrow", 0.3f), ("FaceBrowDown", 0f)),
            new FaceType("light_features", "Light features", ("FaceMasculineSculpt", 0.5f), ("FaceIndianFace", 0.2f),
                ("FaceNoseBridgeHigh", 1f), ("FaceNoseBridgeNarrow", 0.7f), ("FaceNostrilNarrow", 0.9f), ("FaceNoseTipSmall", 0.4f),
                ("FaceNoseLong", 0.4f), ("FaceLipUpperThin", 0.9f), ("FaceLipLowerThin", 0.4f), ("FaceMidfaceNarrow", 0.4f),
                ("FaceBrowRidgeDeep", 0.3f), ("FaceEyesDeep", 0.6f), ("FaceEyesSpacing", 0.35f), ("FaceChinForward", 0.4f),
                ("FaceLipsBack", 0.5f), ("FaceChinTall", 0.3f), ("FaceEyesNarrow", 0.2f), ("FaceForeheadUpright", 0.4f)),
            new FaceType("square", "Square jaw", ("FaceBlackFace", 0.45f), ("FaceMasculineSculpt", 0.8f), ("FaceJawAngleWide", 0.5f),
                ("FaceJawAngleLow", 0.7f), ("FaceChinWide", 1f), ("FaceChinTall", 0.4f), ("FaceJawlineSharp", 0.8f),
                ("FaceBrowRidgeDeep", 0.5f), ("FaceHeadWide", 0.5f), ("FaceForeheadWide", 0.55f), ("FaceTemplesWide", 1f), ("FaceEyesNarrow", 0.5f),
                ("FaceNoseBridgeWide", 0.6f), ("FaceLipUpperThin", 0.3f), ("FaceFlattenFace", 0.2f), ("FaceBrowDown", 0.3f)),
            new FaceType("wide_set", "Wide-set eyes", ("FaceBlackFace", 0.6f), ("FaceMasculineSculpt", 0.3f),
                ("FaceEyesSpacingWide", 0.8f), ("FaceMidfaceWide", 0.7f), ("FaceNoseBridgeLow", 1f), ("FaceNoseBridgeWide", 0.9f),
                ("FaceNoseShort", 0.7f), ("FaceNoseTipBig", 0.4f), ("FaceLipUpperFull", 0.6f), ("FaceLipLowerFull", 0.6f),
                ("FaceCheekFull", 0.5f), ("FaceCheekboneWide", 0.5f), ("FaceEyesBig", 0.4f), ("FaceEyeTiltDown", 0.5f)),
        };

        /// <summary>
        /// Ten clearly distinct, grounded women, built mostly from the detailed face shapes at the women's own ranges (female face
        /// pass, 2026-12-03; table and clay look-dev in work/female_face/female_types.py). Signature features go up to 1. No
        /// shape that moves the scalp (FaceHead*, FaceForehead*, FaceTemples*): the women's hair styles have no follow keys for the
        /// detailed shapes yet. "Classic" is the default woman (CharacterCreatorController.DefaultRecipe). Values are literals:
        /// tools/photo_match/headmodel.face_type reads them as Photo Match's prior.
        /// </summary>
        public static readonly FaceType[] FemaleFaceTypes =
        {
            new FaceType("classic", "Classic", ("FaceBlackFace", 0.6f), ("FaceChiseledModel", 0.15f),
                ("FaceSculptedNose", 0.15f), ("FaceBrowDown", 0.1f), ("FaceCheekboneHigh", 0.35f),
                ("FaceJawAngleNarrow", 0.3f), ("FaceChinNarrow", 0.25f), ("FaceLipUpperFull", 0.4f),
                ("FaceLipLowerFull", 0.35f), ("FaceCupidsBow", 0.5f), ("FaceEyesOpen", 0.2f), ("FaceEyeTiltUp", 0.25f),
                ("FaceNoseBridgeHigh", 0.2f)),
            new FaceType("sculpted", "Sculpted", ("FaceBlackFace", 0.45f), ("FaceChiseledModel", 0.5f),
                ("FaceSculptedNose", 0.3f), ("FaceBrowDown", 0.12f), ("FaceCheekboneHigh", 1.0f), ("FaceCheekboneWide", 0.4f),
                ("FaceCheekHollow", 0.6f), ("FaceJawlineSharp", 0.7f), ("FaceJawAngleNarrow", 0.4f), ("FaceChinNarrow", 0.6f),
                ("FaceChinForward", 0.35f), ("FaceNoseBridgeHigh", 0.6f), ("FaceNostrilNarrow", 0.3f),
                ("FaceNoseTipSmall", 0.4f), ("FaceEyeTiltUp", 0.6f), ("FaceLipUpperFull", 0.4f), ("FaceLipLowerFull", 0.4f),
                ("FaceCupidsBow", 0.8f)),
            new FaceType("soft_round", "Soft round", ("FaceBlackFace", 0.6f), ("FaceRoundFace", 0.45f),
                ("FaceForeheadShort", 0.35f), ("FaceBrowDown", 0.08f), ("FaceCheekFull", 1.0f), ("FaceChinShort", 0.6f), ("FaceNoseShort", 0.6f),
                ("FaceNoseTipBig", 0.4f), ("FaceNoseBridgeLow", 0.6f), ("FaceEyesBig", 0.8f), ("FaceEyesOpen", 0.4f),
                ("FaceLipUpperFull", 0.6f), ("FaceLipLowerFull", 0.6f), ("FaceBrowRidgeFlat", 0.6f),
                ("FaceLipCornersUp", 0.3f)),
            new FaceType("long_oval", "Oval & lean", ("FaceBlackFace", 0.45f), ("FaceLongFace", 0.5f),
                ("FaceForeheadTall", 0.55f), ("FaceForeheadNarrow", 0.35f),
                ("FaceChiseledModel", 0.3f), ("FaceBrowDown", 0.12f), ("FaceChinTall", 0.8f), ("FaceMidfaceNarrow", 0.5f),
                ("FaceCheekboneHigh", 0.6f), ("FaceCheekHollow", 0.6f), ("FaceJawAngleNarrow", 0.6f), ("FaceNoseLong", 0.6f),
                ("FaceNoseBridgeNarrow", 0.5f), ("FaceNostrilNarrow", 0.3f), ("FaceEyesHooded", 0.3f), ("FaceEyeTiltUp", 0.3f)),
            new FaceType("full_features", "Full features", ("FaceBlackFace", 0.85f), ("FaceBrowDown", 0.12f),
                ("FaceNostrilWide", 1.0f), ("FaceNostrilThick", 0.6f), ("FaceNoseBridgeLow", 0.8f), ("FaceNoseTipBig", 0.7f),
                ("FaceLipUpperFull", 1.0f), ("FaceLipLowerFull", 1.0f), ("FaceLipsForward", 0.6f), ("FaceCupidsBow", 0.6f),
                ("FaceCheekboneWide", 0.4f), ("FaceCheekFull", 0.4f), ("FaceEyesBig", 0.4f), ("FaceChinBack", 0.3f)),
            new FaceType("heart_shaped", "Heart-shaped", ("FaceBlackFace", 0.45f), ("FaceBrowDown", 0.1f),
                ("FaceForeheadWide", 0.45f), ("FaceForeheadTall", 0.25f),
                ("FaceCheekboneWide", 0.7f), ("FaceCheekboneHigh", 0.7f), ("FaceJawAngleNarrow", 1.0f),
                ("FaceChinNarrow", 1.0f), ("FaceChinShort", 0.3f), ("FaceEyesBig", 0.6f), ("FaceEyeTiltUp", 0.4f),
                ("FaceNoseTipSmall", 0.5f), ("FaceNoseShort", 0.3f), ("FaceLipUpperFull", 0.5f), ("FaceCupidsBow", 1.0f),
                ("FaceLipLowerFull", 0.3f)),
            new FaceType("strong_jaw", "Bold & angular", ("FaceBlackFace", 0.5f), ("FaceChiseledModel", 0.5f),
                ("FaceForeheadWide", 0.45f), ("FaceBrowDown", 0.2f), ("FaceJawAngleWide", 0.6f), ("FaceJawlineSharp", 1.0f), ("FaceChinWide", 0.6f),
                ("FaceChinForward", 0.5f), ("FaceChinTall", 0.4f), ("FaceCheekboneHigh", 0.8f), ("FaceCheekboneWide", 0.5f),
                ("FaceCheekHollow", 0.6f), ("FaceNoseBridgeHigh", 0.6f), ("FaceNoseTipForward", 0.4f),
                ("FaceBrowRidgeDeep", 0.4f), ("FaceEyesDeep", 0.3f), ("FaceEyesNarrow", 0.3f)),
            new FaceType("mature", "Mature", ("FaceBlackFace", 0.55f), ("FaceOldFace", 0.6f), ("FaceBrowDown", 0.18f),
                ("FaceEyesHooded", 0.7f), ("FaceLipCornersDown", 0.6f), ("FaceLipUpperThin", 0.4f), ("FaceCheekHollow", 0.5f),
                ("FaceNoseTipDrop", 0.5f), ("FaceNoseLong", 0.4f), ("FaceEyesDeep", 0.4f), ("FaceJawAngleLow", 0.3f),
                ("FaceLowerLidDown", 0.3f)),
            new FaceType("light_features", "Light features", ("FaceIndianFace", 0.25f), ("FaceChiseledModel", 0.38f),
                ("FaceSculptedNose", 0.45f), ("FaceBrowDown", 0.12f), ("FaceNoseBridgeHigh", 1.0f),
                ("FaceNoseBridgeNarrow", 0.8f), ("FaceNostrilNarrow", 0.9f), ("FaceNoseTipSmall", 0.5f),
                ("FaceNoseTipLift", 0.4f), ("FaceLipUpperThin", 0.7f), ("FaceLipLowerThin", 0.3f), ("FaceLipsBack", 0.4f),
                ("FaceMidfaceNarrow", 0.4f), ("FaceEyesDeep", 0.5f), ("FaceChinForward", 0.4f)),
            new FaceType("almond_eyes", "Almond eyes", ("FaceBlackFace", 0.3f), ("FaceJapanFace", 0.46f),
                ("FaceRoundFace", 0.24f), ("FaceBrowDown", 0.1f), ("FaceEyeTiltUp", 1.0f), ("FaceEyesHooded", 0.4f),
                ("FaceEyesNarrow", 0.3f), ("FaceLowerLidUp", 0.4f), ("FaceEyesShallow", 0.6f), ("FaceNoseBridgeLow", 0.8f),
                ("FaceNoseShort", 0.3f), ("FaceCheekboneWide", 0.6f), ("FaceMidfaceWide", 0.5f), ("FaceBrowRidgeFlat", 0.6f),
                ("FaceChinShort", 0.2f)),
        };

        static HashSet<string> _faceTypeShapes;

        /// <summary>The sliders a face type owns: every face-shape, nose, jaw/cheek/mouth and eye slider plus brow up/down (not
        /// the ears, asymmetry, brow size or the resting lids). Picking a type resets all of them.</summary>
        public static HashSet<string> FaceTypeShapes => _faceTypeShapes ??= new HashSet<string>(
            FaceAncestry.Concat(Nose).Concat(JawCheeksMouth).Concat(EyesBrowsEars.Where(s => s.title == "Eyes" || s.title == "Brows"))
                .SelectMany(s => s.sliders).SelectMany(d => d.AllShapes)
                .Where(n => n != "FaceSymmetry" && n != "FaceEyebrowSize"));

        /// <summary>Every slider the type owns with its value: the type's own values, the resting brow for the body, 0 for the rest.</summary>
        public static Dictionary<string, float> FaceTypeValues(FaceType type, string bodyType)
        {
            var v = FaceTypeShapes.ToDictionary(n => n, _ => 0f);
            v["FaceBrowDown"] = bodyType == "Female" ? FemaleLook.BrowDown : MaleLook.BrowDown;
            foreach (var (shape, value) in type.shapes) v[shape] = value;
            return v;
        }

        public static Dictionary<string, float> FaceTypeValues(FaceType type) => FaceTypeValues(type, "Male");

        public static FaceType[] FaceTypesFor(string bodyType) => bodyType == "Female" ? FemaleFaceTypes : MaleFaceTypes;

        public static FaceType FaceTypeById(string bodyType, string id) => FaceTypesFor(bodyType).FirstOrDefault(t => t.id == id);

        public static FaceType MaleFaceType(string id) => MaleFaceTypes.FirstOrDefault(t => t.id == id);

        public static FaceType FemaleFaceType(string id) => FemaleFaceTypes.FirstOrDefault(t => t.id == id);

        // ------------------------------------------------------------------ body

        // Realistic maximums of the build sliders and the limits of two of them together, set from renders of every slider at
        // 0.4 / 0.6 / 0.8 / 1 and of the pairs at 1 + 1, both bodies, front and side (body types pass, 2026-11-26; Editor/BodySheets.cs,
        // work/body_types/). Heavy, skinny, muscle and definition each still read as a real person at 1 (a very heavy, a very thin,
        // a bodybuilder's build). The belly (BodyPregnant) is a beer gut up to ~0.6 and a pregnancy above it; chest size (since 2026-11-30 our own
        // bust shape, female_body.py: GoE's was cartoon balloons above ~0.6) goes to 1, wide hips an exaggerated shelf above ~0.7 (and on a man a woman's hips and seat above 0.4: MaleMax).
        public const float HeavyMax = 1f, SkinnyMax = 1f, MuscleMax = 1f, DefinitionMax = 1f, BellyMax = 0.6f;

        /// <summary>The body sliders. Weight is one two-sided slider (skinny - heavy): fat and wasted at once is no body.</summary>
        public static readonly ShapeDef[] Body =
        {
            Pair("Weight  (skinny - heavy)", "BodyEmaciated", "BodyHeavy", SkinnyMax, HeavyMax),
            new ShapeDef("Muscle size", "BodyBodybuilderSize", MuscleMax),
            new ShapeDef("Muscle definition", "BodyBodybuilderDetails", DefinitionMax),
            new ShapeDef("Belly", "BodyPregnant", BellyMax),
            new ShapeDef("Narrow waist", "BodyNarrowWaist"),
            new ShapeDef("Wide hips", "BodyBigHips", 0.7f),
            new ShapeDef("Pear figure", "BodyPearFigure"),
            new ShapeDef("Glutes", "BodyAssLarge"),                // women: female_body.glute_shape (2026-12-01; GoE's did ~nothing)
            new ShapeDef("Chest size", "BodySuperBreast"),          // female_body.bust_shape2 (2026-12-01): round + lifted up to 1
            new ShapeDef("Smaller chest", "BodyBreastsSmall"),
            new ShapeDef("Chest sag", "BodyBreastsSag"),
            new ShapeDef("Nipples", "BodyNipples"),
        };

        /// <summary>Two body shapes that read as a broken or cartoon body when both are high: together they stay at or below
        /// <c>max</c> (the slider moved last stops there). <c>max</c> is never below either shape's own maximum, so each slider
        /// alone still goes all the way.</summary>
        public static readonly (string a, string b, float max)[] BodyLimits =
        {
            ("BodyHeavy", "BodyBodybuilderSize", 1.5f),      // big & strong; both at 1 = a cartoon strongman, sleeves can't follow
            ("BodyEmaciated", "BodyBodybuilderSize", 1.4f),  // wasted limbs under big muscles
            ("BodyHeavy", "BodyPregnant", 1.1f),             // the heavy shape has its own belly; both = an overhang to the thighs
            ("BodyEmaciated", "BodyPregnant", 1f),           // a starved body with a pot belly (thin + a small gut is fine)
            ("BodyHeavy", "BodyBodybuilderDetails", 1f),     // a six-pack drawn on a fat belly
            ("BodyEmaciated", "BodyBodybuilderDetails", 1.6f), // shrink-wrapped muscle on a skeleton
            ("BodyHeavy", "BodyBigHips", 1.4f),              // heavy 1 + hips 1: a cartoon hourglass
            ("BodyHeavy", "BodySuperBreast", 1.4f),          // the heavy shape fills the chest too
            ("BodyHeavy", "BodyPearFigure", 1.5f),
        };

        /// <summary>Lower maximums on the male body: wide hips above 0.4 give a man a woman's hips and seat.</summary>
        public static readonly Dictionary<string, float> MaleMax = new Dictionary<string, float> { ["BodyBigHips"] = 0.4f };

        /// <summary>A body slider's realistic maximum on this body ("Male" / "Female"; null = the catalog's own).</summary>
        public static float BodyMax(string shape, string body)
        {
            float max = DefFor(shape)?.MaxFor(shape) ?? 1f;
            return body != "Female" && body != null && MaleMax.TryGetValue(shape, out var m) ? Mathf.Min(max, m) : max;
        }

        /// <summary>The most a body slider may be on this body given the others (its maximum and <see cref="BodyLimits"/>).</summary>
        public static float BodyRoom(string shape, Func<string, float> get, string body)
        {
            float room = BodyMax(shape, body);
            foreach (var (a, b, max) in BodyLimits)
            {
                if (a == shape) room = Mathf.Min(room, max - get(b));
                else if (b == shape) room = Mathf.Min(room, max - get(a));
            }
            return Mathf.Max(room, 0f);
        }

        /// <summary>Bring a set of body values inside the safe maximums and <see cref="BodyLimits"/> (never both sides of the weight
        /// slider) on this body. Shapes listed in <paramref name="keep"/> win; others give way. Used by the randomizer and preset import.</summary>
        public static void ClampBody(IDictionary<string, float> values, string body, params string[] keep)
        {
            float Get(string n) => values.TryGetValue(n, out var v) ? v : 0f;
            if (Get("BodyHeavy") > 0f && Get("BodyEmaciated") > 0f)
            {
                float w = Get("BodyHeavy") - Get("BodyEmaciated");
                values["BodyHeavy"] = Mathf.Max(w, 0f);
                values["BodyEmaciated"] = Mathf.Max(-w, 0f);
            }
            foreach (var shape in values.Keys.Where(n => n.StartsWith("Body")).ToList())
                values[shape] = Mathf.Clamp(values[shape], 0f, BodyMax(shape, body));
            foreach (var (a, b, max) in BodyLimits)
            {
                float over = Get(a) + Get(b) - max;
                if (over <= 0f) continue;
                // the shape not kept gives way (both kept or neither: the smaller one)
                bool aGives = keep.Contains(b) && !keep.Contains(a) || keep.Contains(a) == keep.Contains(b) && Get(a) < Get(b);
                string gives = aGives ? a : b;
                values[gives] = Mathf.Max(Get(gives) - over, 0f);
            }
        }

        /// <summary>A body as the four build values the body types live in: weight (below 0 = BodyEmaciated, above = BodyHeavy),
        /// muscle size, muscle definition and belly.</summary>
        public readonly struct Build
        {
            public readonly float weight, muscle, definition, belly;

            public Build(float weight, float muscle, float definition, float belly)
            {
                this.weight = weight;
                this.muscle = muscle;
                this.definition = definition;
                this.belly = belly;
            }

            public static Build operator +(Build a, Build b) => new Build(a.weight + b.weight, a.muscle + b.muscle, a.definition + b.definition, a.belly + b.belly);
            public static Build operator *(Build a, float k) => new Build(a.weight * k, a.muscle * k, a.definition * k, a.belly * k);

            public Dictionary<string, float> Shapes() => new Dictionary<string, float>
            {
                ["BodyHeavy"] = Mathf.Max(weight, 0f), ["BodyEmaciated"] = Mathf.Max(-weight, 0f),
                ["BodyBodybuilderSize"] = Mathf.Max(muscle, 0f), ["BodyBodybuilderDetails"] = Mathf.Max(definition, 0f),
                ["BodyPregnant"] = Mathf.Max(belly, 0f),
            };

            public static Build Of(Func<string, float> get) =>
                new Build(get("BodyHeavy") - get("BodyEmaciated"), get("BodyBodybuilderSize"), get("BodyBodybuilderDetails"), get("BodyPregnant"));
        }

        /// <summary>A body build picked in the Body tab: a realistic body of its kind for men and for women, and its own range: the
        /// near end (<see cref="less"/>: toward an average body) and the far end (<see cref="more"/>: heavier / skinnier / more
        /// muscular), as offsets from the type. The randomizer draws inside it; the Body tab's sliders go further, up to the realistic
        /// limits (<see cref="BodyLimits"/>).</summary>
        public sealed class BodyType
        {
            public readonly string id, label;
            public readonly Build male, female, less, more;

            public BodyType(string id, string label, Build male, Build female, Build less, Build more)
            {
                this.id = id;
                this.label = label;
                this.male = male;
                this.female = female;
                this.less = less;
                this.more = more;
            }

            public Build For(string body) => body == "Female" ? female : male;
        }

        /// <summary>
        /// The four builds of the Body tab (the user: "fat build, skinny as f, average, and muscular as f ... still must be realistic"):
        /// very skinny, average, very muscular, heavy. Each sets the build sliders it owns (<see cref="BodyTypeShapes"/>); the figure
        /// sliders (hips, glutes, waist, chest) are left alone. "Average" is the plain GoE body (lean, not muscular), so default
        /// characters and every preview built on them stay as they were. Each range ends where the next type begins (ClassifyBuild
        /// of any point in it is the type itself). "Very muscular" is a bodybuilder (muscle and definition 1 / 1), down to 0.7 / 0.7
        /// at the lean end of its range. It was held at 0.75 / 0.75 until the clothes could take it: two garment body keys used up the
        /// same room and pushed the thighs through the shorts. The pair correctives (tools/blender_scripts/cloth_combos.py,
        /// ClothBoth_* shapes) fixed that on 2026-11-26, and 1 / 1 renders clean in the tee + shorts on both bodies.
        /// </summary>
        public static readonly BodyType[] BodyTypes =
        {
            new BodyType("skinny", "Very skinny", new Build(-0.75f, 0f, 0f, 0f), new Build(-0.75f, 0f, 0f, 0f),
                less: new Build(0.25f, 0f, 0f, 0f), more: new Build(-0.25f, 0f, 0f, 0f)),
            new BodyType("average", "Average", new Build(0f, 0f, 0f, 0f), new Build(0f, 0f, 0f, 0f),
                less: new Build(-0.25f, 0.15f, 0f, 0f), more: new Build(0.25f, 0f, 0f, 0f)),
            new BodyType("muscular", "Very muscular", new Build(0f, 1f, 1f, 0f), new Build(0f, 1f, 1f, 0f),
                less: new Build(0f, -0.3f, -0.3f, 0f), more: new Build(0f, 0f, 0f, 0f)),
            new BodyType("heavy", "Heavy", new Build(0.75f, 0f, 0f, 0.1f), new Build(0.75f, 0f, 0f, 0f),
                less: new Build(-0.25f, 0f, 0f, -0.1f), more: new Build(0.25f, 0f, 0f, 0.1f)),
        };

        /// <summary>The build sliders the body types own: picking a type sets all of them (0 for the ones it doesn't use).</summary>
        public static readonly string[] BodyTypeShapes = { "BodyHeavy", "BodyEmaciated", "BodyBodybuilderSize", "BodyBodybuilderDetails", "BodyPregnant" };

        public static BodyType BodyTypeById(string id) => BodyTypes.FirstOrDefault(t => t.id == id);

        /// <summary>A build as slider values, inside this body's maximums and limits.</summary>
        public static Dictionary<string, float> BuildValues(Build build, string body)
        {
            var v = build.Shapes();
            ClampBody(v, body);
            return v;
        }

        /// <summary>Every slider the type owns with its value for this body.</summary>
        public static Dictionary<string, float> BodyTypeValues(BodyType type, string body) => BuildValues(type.For(body), body);

        /// <summary>A body in the type's range: t = -1 the near end (toward average), 0 the type, +1 the far end.</summary>
        public static Dictionary<string, float> BodyTypeAt(BodyType type, string body, float t) =>
            BuildValues(type.For(body) + (t < 0f ? type.less * -t : type.more * t), body);

        /// <summary>The two ends of the type's range.</summary>
        public static (Dictionary<string, float> low, Dictionary<string, float> high) BodyTypeRange(BodyType type, string body) =>
            (BodyTypeAt(type, body, -1f), BodyTypeAt(type, body, 1f));

        /// <summary>The body type a body is closest to (by its build values), for a recipe's <c>build</c> and the Body tab's highlight.</summary>
        public static string ClassifyBuild(Func<string, float> get, string body)
        {
            var b = Build.Of(get);
            BodyType best = null;
            float bestD = float.MaxValue;
            foreach (var t in BodyTypes)
            {
                var c = t.For(body);
                // weight counts double: it is the most visible difference
                float d = 2f * Mathf.Abs(b.weight - c.weight) + Mathf.Abs(b.muscle - c.muscle) + 0.7f * Mathf.Abs(b.definition - c.definition) +
                          0.5f * Mathf.Abs(b.belly - c.belly);
                if (d < bestD)
                {
                    bestD = d;
                    best = t;
                }
            }
            return best?.id ?? "";
        }

        // ------------------------------------------------------------------ hair

        /// <summary>A style painted on the scalp by the skin shader (no mesh).</summary>
        public sealed class PaintedStyle
        {
            public readonly string id, label, fadeShape;
            public readonly float density, fadeHeight, fadeMin, waves, lineUp;

            public PaintedStyle(string id, string label, float density, float fadeHeight, float fadeMin, float waves, float lineUp,
                string fadeShape = HairStyles.FadeEven)
            {
                this.id = id;
                this.label = label;
                this.density = density;
                this.fadeHeight = fadeHeight;
                this.fadeMin = fadeMin;
                this.waves = waves;
                this.lineUp = lineUp;
                this.fadeShape = fadeShape;
            }
        }

        public static readonly PaintedStyle[] PaintedStyles =
        {
            new PaintedStyle("bald", "Bald", 0f, 0.35f, 0f, 0f, 0.6f),
            new PaintedStyle("buzz", "Buzz cut", 0.9f, 0f, 1f, 0f, 0.85f),
            new PaintedStyle("caesar", "Caesar", 0.98f, 0.08f, 0.88f, 0.12f, 1f),
            new PaintedStyle("taper_fade", "Taper fade", 1f, 0.32f, 0.3f, 0f, 0.95f),
            new PaintedStyle("temple_taper", "Temp taper", 1f, 0.52f, 0f, 0f, 0.98f, HairStyles.FadeTemple),
            new PaintedStyle("low_fade", "Low fade", 1f, 0.22f, 0f, 0f, 0.95f),
            new PaintedStyle("high_fade", "High fade", 1f, 0.62f, 0f, 0f, 0.95f),
            new PaintedStyle("drop_fade", "Drop fade", 1f, 0.56f, 0f, 0f, 0.95f, HairStyles.FadeDrop),
            new PaintedStyle("burst_fade", "Burst fade", 1f, 0.58f, 0f, 0f, 0.95f, HairStyles.FadeBurst),
            new PaintedStyle("waves", "360 waves", 1f, 0.34f, 0.2f, 0.9f, 1f),
            new PaintedStyle("waves_720", "720 waves", 1f, 0.28f, 0.28f, 1f, 1f),
            new PaintedStyle("skin_fade_waves", "Waves + skin fade", 1f, 0.56f, 0f, 0.95f, 1f),
        };

        public static PaintedStyle Painted(string id) => PaintedStyles.FirstOrDefault(p => p.id == id);

        /// <summary>Set the painted scalp hair for a style: painted styles use their own values; 3D short cuts get the
        /// painted fade they melt into (HairStyles.ShortCuts); other mesh styles get a full scalp under them, or a taper/fade on
        /// the sides for styles that sit on top of the head (twists, high-top, fades, mullet).</summary>
        public static void ApplyPaintedDefaults(HairSettings hair, string style)
        {
            var p = Painted(style);
            if (p != null)
            {
                hair.density = p.density;
                hair.fadeHeight = p.fadeHeight;
                hair.fadeMin = p.fadeMin;
                hair.fadeShape = p.fadeShape;
                hair.waves = p.waves;
                hair.lineUp = p.lineUp;
                return;
            }
            if (HairStyles.TryGetShortCut(style, out var cut))
            {
                hair.density = cut.density;
                hair.fadeHeight = cut.fadeHeight;
                hair.fadeMin = cut.fadeMin;
                hair.fadeShape = HairStyles.FadeEven;
                hair.waves = cut.waves;
                hair.lineUp = cut.lineUp;
                return;
            }
            // top-only styles (twists, high-top, men's tapered/burst/drop cuts) sit on a painted fade: HairStyles.FadedSides
            HairStyles.TryGetFadedSides(style, out float fadeHeight, out float fadeBottom, out string fadeShape);
            hair.density = HairStyles.IsAnimeStyle(style) && !HairStyles.IsTaperedAnimeStyle(style) ? 0f : 1f;
            hair.fadeHeight = fadeHeight;
            hair.fadeMin = fadeBottom;
            hair.fadeShape = fadeShape;
            hair.waves = 0f;
            hair.lineUp = 0.92f;
        }

        /// <summary>Popular dyed-tip colors (blonde, honey, copper, burgundy, platinum, etc.) for twists, locs and curly tops.</summary>
        public static readonly (string label, string hex)[] DyedTipColors =
        {
            ("Honey blonde", "#B98A4A"), ("Blonde", "#CFAE7C"), ("Platinum", "#E3DCC8"), ("Copper", "#9C4A2A"),
            ("Auburn", "#7A3323"), ("Burgundy", "#5A1424"), ("Crimson", "#A8202C"), ("Light brown", "#8A6142"),
            ("Silver gray", "#9A9792"), ("Electric blue", "#2872C8"), ("Emerald", "#22965A"), ("Violet", "#6D3AC2"),
        };

        public static readonly (string label, string hex)[] HairColors =
        {
            ("Jet black", "#0D0B0A"), ("Soft black", "#1C1714"), ("Dark brown", "#2E2019"), ("Brown", "#4A3020"),
            ("Chestnut", "#6B3F24"), ("Light brown", "#8A6142"), ("Dark blonde", "#A7845A"), ("Honey blonde", "#B98A4A"),
            ("Blonde", "#CFAE7C"), ("Platinum", "#E3DCC8"), ("Auburn", "#7A3323"), ("Copper", "#9C4A2A"),
            ("Burgundy", "#5A1424"), ("Salt & pepper", "#6E6A66"), ("Gray", "#9A9792"), ("White", "#D9D6D0"),
        };

        /// <summary>Sock colours for shoes that come with a crew sock (Clothing tab, under the shoe's colorways). The first = the
        /// sock's own white (stored as an empty recipe value).</summary>
        public static readonly (string label, string hex)[] SockColors =
        {
            ("White", ""), ("Black", "#17181B"), ("Heather grey", "#9A9B9E"), ("Charcoal", "#3A3C40"), ("Cream", "#E8E0CC"),
            ("Navy", "#22293D"), ("Royal", "#2A4C9A"), ("Red", "#B3202A"), ("Burgundy", "#5C1A24"), ("Forest", "#2C4636"),
            ("Olive", "#5B5E44"), ("Brown", "#5A3E2B"), ("Pink", "#E3A9B8"), ("Sky", "#9CBBD6"),
            ("Tan", "#B89A72"), ("Mustard", "#C99A2E"), ("Orange", "#D8642A"), ("Teal", "#1F6F6B"),
            ("Mint", "#A9D8C0"), ("Lavender", "#B7A6D6"), ("Purple", "#4B2E6E"), ("Volt", "#C8E03A"),
        };

        /// <summary>Sock styles for shoes that come with a sock (OutfitSetting.sockStyle; 2026-11-28): the plain crew sock, a crew sock with
        /// two stripes under its top edge (colour = OutfitSetting.sockStripe), and no-show (the sock is not drawn: bare ankle).</summary>
        public static readonly (string label, string id)[] SockStyles =
        {
            ("Crew", ""), ("Striped", "striped"), ("No-show", "noshow"),
        };

        /// <summary>Stripe colour of a striped sock when the outfit names none (classic red on white).</summary>
        public const string DefaultSockStripe = SlopCreator.Characters.CharacterOutfit.DefaultSockStripe;

        /// <summary>Bold shonen anime hair colors shown in the Hair Color picker while in Anime mode.</summary>
        public static readonly (string label, string hex)[] AnimeHairColors =
        {
            ("Midnight navy", "#13192B"), ("Super gold", "#F2C632"), ("Silver white", "#E4EAF5"),
            ("Shonen orange", "#E25322"), ("Crimson red", "#C41E2E"), ("Electric cyan", "#249CE6"),
            ("Royal violet", "#7A3CD4"), ("Sakura pink", "#E86CA6"), ("Emerald", "#24B46A"),
        };

        // ------------------------------------------------------------------ eyes

        static readonly Dictionary<string, Color32> EyeChips = new Dictionary<string, Color32>
        {
            ["VeryDarkBrown"] = new Color32(36, 22, 14, 255),
            ["DarkBrown"] = new Color32(59, 36, 22, 255),
            ["Brown"] = new Color32(90, 58, 34, 255),
            ["LightBrown"] = new Color32(122, 82, 51, 255),
            ["Hazel"] = new Color32(125, 106, 58, 255),
            ["Amber"] = new Color32(168, 116, 42, 255),
            ["Green"] = new Color32(95, 122, 69, 255),
            ["Gray"] = new Color32(138, 144, 150, 255),
            ["Blue"] = new Color32(91, 127, 166, 255),
        };

        public static Color EyeChip(string eyeColor) =>
            EyeChips.TryGetValue(eyeColor ?? "", out var c) ? (Color)c : new Color(0.4f, 0.4f, 0.4f);

        /// <summary>Darkest first, the way the creator lists them (unknown colors last, by name).</summary>
        public static readonly string[] EyeOrder =
            { "VeryDarkBrown", "DarkBrown", "Brown", "LightBrown", "Hazel", "Amber", "Green", "Gray", "Blue" };

        // ------------------------------------------------------------------ expression preview (non-destructive)

        /// <summary>Temporary facial expression preview in the creator studio (drives Anim* shapes on the live character
        /// without modifying Recipe.shapes).</summary>
        public sealed class ExpressionPreview
        {
            public readonly string id, label;
            public readonly (string shape, float value)[] shapes;

            public ExpressionPreview(string id, string label, params (string, float)[] shapes)
            {
                this.id = id;
                this.label = label;
                this.shapes = shapes;
            }
        }

        public static readonly ExpressionPreview[] Expressions =
        {
            new ExpressionPreview("neutral", "Neutral"),
            new ExpressionPreview("smile", "Smile", ("AnimLightSmile", 0.75f)),
            new ExpressionPreview("grin", "Grin", ("AnimSmileFullFace", 0.65f)),
            new ExpressionPreview("serious", "Serious", ("AnimGlare", 0.5f)),
            new ExpressionPreview("surprised", "Surprised", ("AnimSurprise", 0.65f)),
        };

        public static ExpressionPreview ExpressionById(string id) =>
            Expressions.FirstOrDefault(e => e.id == id) ?? Expressions[0];

        // ------------------------------------------------------------------ labels

        static Dictionary<string, string> _labels;

        public static IEnumerable<ShapeDef> AllShapeDefs() =>
            FaceAncestry.Concat(Nose).Concat(JawCheeksMouth).Concat(EyesBrowsEars).SelectMany(s => s.sliders).Concat(Body);

        /// <summary>Sliders over the detailed male shapes (tools/blender_scripts/face_shapes.py): every pair, plus three one-sided
        /// ones. Both bodies have them since the female face pass (2026-12-02; the women at their own ranges).</summary>
        public static bool IsDetailed(ShapeDef d) =>
            d.IsPair && d.Key.StartsWith("Face", System.StringComparison.Ordinal) || d.Key == "FaceJawlineSharp" || d.Key == "FaceEyesHooded" ||
            d.Key == "FaceCupidsBow";

        /// <summary>The feature a face shape belongs to ("Nose", "Jaw &amp; chin", "Eyes"...; null for body, expression and
        /// unknown shapes).</summary>
        public static string GroupOf(string shape)
        {
            if (Nose.Any(s => s.sliders.Any(d => d.AllShapes.Contains(shape)))) return "Nose";
            return FaceAncestry.Concat(JawCheeksMouth).Concat(EyesBrowsEars)
                .FirstOrDefault(s => s.sliders.Any(d => d.AllShapes.Contains(shape)))?.title;
        }

        /// <summary>The slider that drives this shape (null if the catalog has none).</summary>
        public static ShapeDef DefFor(string shape) => AllShapeDefs().FirstOrDefault(d => d.AllShapes.Contains(shape));

        public static string ShapeLabel(string shape)
        {
            if (_labels == null)
            {
                _labels = new Dictionary<string, string>();
                foreach (var d in AllShapeDefs())
                    foreach (var s in d.AllShapes)
                        _labels[s] = d.label;
            }
            return _labels.TryGetValue(shape, out var l) ? l : Humanize(shape);
        }

        /// <summary>"BodyBigHips" -> "Big hips".</summary>
        public static string Humanize(string shape)
        {
            var s = shape;
            foreach (var prefix in new[] { "Face", "Body", "Anim" })
                if (s.StartsWith(prefix) && s.Length > prefix.Length) { s = s.Substring(prefix.Length); break; }
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (i > 0 && char.IsUpper(c)) sb.Append(' ').Append(char.ToLowerInvariant(c));
                else sb.Append(i == 0 ? char.ToUpperInvariant(c) : c);
            }
            return sb.ToString();
        }

        public static string Slug(string text)
        {
            var sb = new StringBuilder();
            foreach (var c in (text ?? "").ToLowerInvariant())
            {
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) sb.Append(c);
                else if (sb.Length > 0 && sb[sb.Length - 1] != '_') sb.Append('_');
                if (sb.Length >= 40) break;
            }
            var slug = sb.ToString().Trim('_');
            return slug.Length == 0 ? "character" : slug;
        }

        public static string ToHex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

        public static Color FromHex(string hex, Color fallback) =>
            !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out var c) ? c : fallback;
    }

    /// <summary>
    /// The resting look new men start from (CharacterCreatorController.DefaultRecipe) and that imported presets get when they
    /// don't set it (PresetImport). Male realism pass, 2026-11-24: the old look (brows down 0.6, squint 0.34-0.36, blink
    /// 0.19, masculine sculpt 0.85 + sculpted nose 0.3 with nose width) sat a heavy brow bar on half-closed eyes and pinched
    /// the nose, so every man read as a stylized, angry game character next to the women. The face itself comes from
    /// <see cref="CreatorCatalog.MaleFaceTypes"/> (the default man is "classic").
    /// </summary>
    public static class MaleLook
    {
        public const float Sculpt = 0.5f, SculptElder = 0.4f, BrowDown = 0.2f, Blink = 0.1f, Squint = 0.12f;
    }

    /// <summary>The resting look new women start from (CharacterCreatorController.DefaultRecipe, FemaleFaceTypes, PresetImport,
    /// the randomizer). 2026-11-30 (the user: the women's faces were "off"): the old values (brow down 0.35, squint 0.28, blink 0.15,
    /// chiseled 0.3 + sculpted nose 0.32) were the men's old look that the male realism pass already dropped: a heavy brow on
    /// half-closed eyes and a hard, masculine set. Clay look-dev: work/female_face/bf_dev.py.</summary>
    public static class FemaleLook
    {
        public const float Chiseled = 0.15f, SculptedNose = 0.15f, BrowDown = 0.1f, Blink = 0.08f, Squint = 0.1f;
    }
}
