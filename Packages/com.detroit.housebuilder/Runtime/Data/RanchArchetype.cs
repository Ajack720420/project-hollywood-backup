using System;
using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    [Serializable]
    public class WeightedString
    {
        public string value;
        public float weight = 1f;
        public WeightedString() { }
        public WeightedString(string v, float w) { value = v; weight = w; }
    }

    /// <summary>
    /// Detroit Ranch archetype data (docs/RANCH_SPEC.md). Data only: RanchPlanner reads it.
    /// Create an asset (Create > Detroit House Builder > Ranch Archetype) to tune weights per project.
    /// </summary>
    [CreateAssetMenu(menuName = "Detroit House Builder/Ranch Archetype", fileName = "RanchArchetype")]
    public class RanchArchetype : ScriptableObject
    {
        [Header("Variants")]
        public float weightClassicHip = 0.55f;
        public float weightNarrowHip = 0.30f;
        public float weightSideGable = 0.15f;
        public Vector2 classicWidth = new Vector2(10.4f, 12.8f);
        public float[] classicDepths = { 7.2f, 7.6f, 8.0f, 8.4f };
        [Tooltip("40 ft lots with a side drive leave ~7.2-7.6 m for the house (24-25 ft), which is real Detroit practice.")]
        public Vector2 narrowWidth = new Vector2(7.2f, 9.6f);
        [Tooltip("On lots at least this wide the narrow-lot variant becomes rare.")]
        public float wideLotWidth = 15.0f;
        [Range(0f, 1f)] public float narrowOnWideLotFactor = 0.15f;
        public float[] narrowDepths = { 9.6f, 10.0f, 10.4f, 10.8f, 11.2f };

        [Header("Levels")]
        public float ffl = DetroitDims.RanchFFL;
        public float plateAboveFfl = DetroitDims.RanchPlate;
        public float foundationBand = DetroitDims.FoundationBandRanch;

        [Header("Site")]
        public Vector2 frontSetbackRange = new Vector2(6.1f, 8.0f);
        public float defaultFrontSetback = 7.0f;
        public float sideSetback = 1.2f;
        public float driveClearanceToHouse = 0.4f;
        public float driveEdgeToLotLine = 0.4f;

        [Header("Roof")]
        public List<WeightedString> pitches = new List<WeightedString> { new WeightedString("P4", 0.55f), new WeightedString("P5", 0.35f), new WeightedString("P3", 0.10f) };
        public List<WeightedString> overhangs = new List<WeightedString> { new WeightedString("0.45", 0.60f), new WeightedString("0.30", 0.25f), new WeightedString("0.60", 0.15f) };
        public List<WeightedString> shingles = new List<WeightedString> { new WeightedString("Shingle_Dark", 0.50f), new WeightedString("Shingle_Brown", 0.20f), new WeightedString("Shingle_Weathered", 0.20f), new WeightedString("Shingle_3Tab", 0.10f) };
        public List<WeightedString> chimney = new List<WeightedString> { new WeightedString("interior", 0.55f), new WeightedString("exterior", 0.20f), new WeightedString("none", 0.25f) };
        public float dishChance = 0.25f;

        [Header("Windows")]
        public List<WeightedString> bedWindows = new List<WeightedString> { new WeightedString("DH2_16", 0.35f), new WeightedString("SL_16", 0.20f), new WeightedString("RB_16", 0.20f), new WeightedString("DH_10", 0.15f), new WeightedString("RB_20", 0.10f) };
        public List<WeightedString> pictureWindows = new List<WeightedString> { new WeightedString("PIC3_28", 0.55f), new WeightedString("PIC3_24", 0.25f), new WeightedString("PIC3_32", 0.20f) };
        public float glassBlockBasementChance = 0.70f;
        public float glassBlockBathChance = 0.55f;
        public float sideDoorChance = 0.80f;
        public float rearDoorChance = 0.50f;
        public float windowAwningChance = 0.15f;

        [Header("Entry")]
        public List<WeightedString> stoops = new List<WeightedString> { new WeightedString("Concrete", 0.55f), new WeightedString("Brick", 0.30f), new WeightedString("BrickCheek", 0.15f) };
        public List<WeightedString> covers = new List<WeightedString> { new WeightedString("none", 0.35f), new WeightedString("canopy", 0.30f), new WeightedString("awning", 0.35f) };
        public List<WeightedString> frontDoors = new List<WeightedString> { new WeightedString("Panel6", 0.3f), new WeightedString("Lite3", 0.26f), new WeightedString("HalfMoon", 0.17f), new WeightedString("Flush", 0.13f),
                                                                            new WeightedString("Lite9", 0.07f), new WeightedString("Oval", 0.05f), new WeightedString("Craftsman", 0.02f) };
        public List<WeightedString> stormDoors = new List<WeightedString> { new WeightedString("Security", 0.55f), new WeightedString("Storm", 0.30f), new WeightedString("none", 0.15f) };

        [Header("Accent")]
        public float limestoneSillChance = 0.55f;
        public List<WeightedString> accents = new List<WeightedString> { new WeightedString("none", 0.45f), new WeightedString("wainscot", 0.25f), new WeightedString("entry", 0.15f), new WeightedString("watertable", 0.15f) };

        [Header("Materials")]
        public List<WeightedString> bricks = new List<WeightedString> { new WeightedString("Brick_DetroitRed", 0.35f), new WeightedString("Brick_DarkRed", 0.20f), new WeightedString("Brick_Brown", 0.20f), new WeightedString("Brick_OrangeRed", 0.12f), new WeightedString("Brick_Aged", 0.08f), new WeightedString("Brick_Painted", 0.05f) };
        public List<WeightedString> trims = new List<WeightedString> { new WeightedString("White", 0.60f), new WeightedString("Almond", 0.15f), new WeightedString("Brown", 0.15f), new WeightedString("Black", 0.10f) };
        public List<WeightedString> windowFrames = new List<WeightedString> { new WeightedString("White", 0.60f), new WeightedString("Bronze", 0.20f), new WeightedString("Black", 0.10f), new WeightedString("Almond", 0.10f) };
        public List<WeightedString> doorColors = new List<WeightedString> { new WeightedString("Black", 0.22f), new WeightedString("Red", 0.22f), new WeightedString("White", 0.18f), new WeightedString("Brown", 0.18f), new WeightedString("Green", 0.10f), new WeightedString("Navy", 0.10f) };
        public List<WeightedString> awnings = new List<WeightedString> { new WeightedString("Awning_White", 0.35f), new WeightedString("Awning_GreenStripe", 0.25f), new WeightedString("Awning_BrownStripe", 0.20f), new WeightedString("Awning_Brown", 0.12f), new WeightedString("Awning_Green", 0.08f) };

        static RanchArchetype _default;
        public static RanchArchetype Default
        {
            get
            {
                if (_default == null) { _default = CreateInstance<RanchArchetype>(); _default.hideFlags = HideFlags.HideAndDontSave; }
                return _default;
            }
        }

        public static string Pick(DetRandom rng, List<WeightedString> options)
        {
            var w = new float[options.Count];
            for (int i = 0; i < w.Length; i++) w[i] = options[i].weight;
            return options[rng.WeightedIndex(w)].value;
        }
    }
}
