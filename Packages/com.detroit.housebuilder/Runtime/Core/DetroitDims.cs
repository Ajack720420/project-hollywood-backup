using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    /// <summary>Dimension standards. Mirrors docs/DIMENSIONS.md and blender/detroit_kit/core/dims.py.</summary>
    public static class DetroitDims
    {
        // grids
        public const float BU = 0.20f;               // building grid (metric modular brick)
        public const float Course = BU / 3f;
        public const float Fine = 0.05f;
        public const float SiteGrid = 0.50f;

        // walls / openings
        public const float WallThickness = 0.30f;
        public const float Reveal = 0.10f;
        public const float PierMin = 0.40f;
        public const float CornerMin = 0.40f;
        public const float FoundationBandRanch = 0.20f;

        // ranch datums
        public const float RanchFFL = 0.60f;
        public const float RanchPlate = 2.60f;      // above FFL
        public const float HeadLine = 2.20f;        // above floor
        public const float StoopDrop = 0.15f;       // landing = FFL - 0.15
        public const float CanopyAboveHead = 0.20f;

        // 1910s-1920s houses: raised first floor over a full basement
        public const float StoryFloorToFloor = 3.00f;   // first floor -> second floor (45 brick courses, so both floors' heads land on bed joints)
        public const float StoryPlate = 2.60f;          // second floor -> wall plate (two-story)
        public const float HalfStoryPlate = 2.75f;      // first floor -> eave wall plate (1.5-story)
        public const float AtticWindowHeight = 1.00f;   // short double-hungs in gables and dormers

        // roofs
        public const float FasciaHeight = 0.20f;
        public const float CapWidth = 0.15f;         // each side of a ridge/hip line
        public const float GutterDrop = 0.02f;

        // stairs
        public const float RiserMax = 0.19f;
        public const float Tread = 0.28f;

        // site
        public const float FlatTop = 0.04f;          // flatwork top above lawn
        public const float SidewalkWidth = 1.50f;
        public const float SidewalkSlab = 1.50f;
        public const float TreeLawnDefault = 3.00f;
        public const float CurbGutterEdge = 0.61f;   // from curb back edge to gutter-pan edge
        public const float DrivePanel = 3.00f;
        public const float DriveWidth = 2.80f;
        public const float WalkSlab = 1.20f;
        public const float FenceInsetFront = 0.15f;
        public const float FenceInset = 0.10f;

        // garage
        public const float GarageSlab = 0.10f;
        public const float GaragePlate = 2.40f;
        public const float GarageMinFromHouse = 3.05f;

        public static readonly Dictionary<int, float> StoopLandingForRisers = new Dictionary<int, float>
        {
            { 2, 0.25f }, { 3, 0.45f }, { 4, 0.65f },
        };

        public static readonly Dictionary<string, float> Pitch = new Dictionary<string, float>
        {
            { "P3", 3f / 12f }, { "P4", 4f / 12f }, { "P5", 5f / 12f }, { "P6", 6f / 12f },
            { "P8", 8f / 12f }, { "P10", 10f / 12f }, { "P12", 1f },
        };

        /// <summary>Rough-opening family: width, height, sill above the floor (basement: above grade).</summary>
        public struct OpeningFamily
        {
            public string id;
            public float width, height, sill;
            public bool basement;
            public OpeningFamily(string id, float w, float h, float sill, bool basement = false)
            { this.id = id; width = w; height = h; this.sill = sill; this.basement = basement; }
        }

        public static readonly Dictionary<string, OpeningFamily> Windows = new Dictionary<string, OpeningFamily>
        {
            { "PIC3_24", new OpeningFamily("PIC3_24", 2.40f, 1.60f, 0.60f) },
            { "PIC3_28", new OpeningFamily("PIC3_28", 2.80f, 1.60f, 0.60f) },
            { "PIC3_32", new OpeningFamily("PIC3_32", 3.20f, 1.60f, 0.60f) },
            { "DH_08", new OpeningFamily("DH_08", 0.80f, 1.40f, 0.80f) },
            { "DH_10", new OpeningFamily("DH_10", 1.00f, 1.40f, 0.80f) },
            { "DH2_16", new OpeningFamily("DH2_16", 1.60f, 1.40f, 0.80f) },
            { "DH2_20", new OpeningFamily("DH2_20", 2.00f, 1.40f, 0.80f) },
            { "SL_12", new OpeningFamily("SL_12", 1.20f, 1.00f, 1.20f) },
            { "SL_16", new OpeningFamily("SL_16", 1.60f, 1.00f, 1.20f) },
            { "RB_16", new OpeningFamily("RB_16", 1.60f, 0.60f, 1.60f) },
            { "RB_20", new OpeningFamily("RB_20", 2.00f, 0.60f, 1.60f) },
            { "BA_06", new OpeningFamily("BA_06", 0.60f, 0.80f, 1.40f) },
            { "GB_06", new OpeningFamily("GB_06", 0.60f, 0.80f, 1.40f) },
            { "BSM_08", new OpeningFamily("BSM_08", 0.80f, 0.40f, 0.05f, true) },
            { "BSM_10", new OpeningFamily("BSM_10", 1.00f, 0.40f, 0.05f, true) },
            { "DOOR_FRONT", new OpeningFamily("DOOR_FRONT", 1.00f, 2.20f, 0f) },
            { "DOOR_SIDE", new OpeningFamily("DOOR_SIDE", 0.90f, 2.20f, 0f) },
            { "DOOR_REAR", new OpeningFamily("DOOR_REAR", 0.90f, 2.20f, 0f) },
            // attic (gable ends, dormers): the double-hung pieces at 1.0 m tall; sill set by the planner
            { "ADH_08", new OpeningFamily("ADH_08", 0.80f, AtticWindowHeight, 0f) },
            { "ADH2_16", new OpeningFamily("ADH2_16", 1.60f, AtticWindowHeight, 0f) },
            { "ADH2_20", new OpeningFamily("ADH2_20", 2.00f, AtticWindowHeight, 0f) },
            { "ARB_16", new OpeningFamily("ARB_16", 1.60f, 0.60f, 0f) },
        };

        /// <summary>Kit piece and vertical scale for any window family (attic families reuse full-height pieces).</summary>
        public static string WindowPieceFor(string family, out float scaleY)
        {
            scaleY = 1f;
            string cm = Cm(Windows[family].width);
            if (family.StartsWith("ADH2")) { scaleY = AtticWindowHeight / 1.40f; return "DHB_Win_DH2_W" + cm; }
            if (family.StartsWith("ADH")) { scaleY = AtticWindowHeight / 1.40f; return "DHB_Win_DH_W" + cm; }
            if (family.StartsWith("ARB")) return "DHB_Win_RB_W" + cm;
            if (family.StartsWith("PIC3")) return "DHB_Win_Pic3_W" + cm;
            if (family.StartsWith("DH2")) return "DHB_Win_DH2_W" + cm;
            if (family.StartsWith("DH")) return "DHB_Win_DH_W" + cm;
            if (family.StartsWith("SL")) return "DHB_Win_SL_W" + cm;
            if (family.StartsWith("RB")) return "DHB_Win_RB_W" + cm;
            if (family == "GB_06") return "DHB_Win_GB_W060";
            if (family == "BA_06") return "DHB_Win_BA_W060";
            return "DHB_Win_DH_W" + cm;
        }

        public static float Snap(float v, float grid) => Mathf.Round(v / grid) * grid;
        public static float SnapDown(float v, float grid) => Mathf.Floor(v / grid + 1e-4f) * grid;

        /// <summary>"DH2_16" RO width in cm for kit names ("160").</summary>
        public static string Cm(float meters) => Mathf.RoundToInt(meters * 100f).ToString("000");

        /// <summary>K-style 5" gutter profile: (out, down) pairs from the fascia face (meters).</summary>
        public static readonly Vector2[] GutterProfile =
        {
            new Vector2(0f, 0f), new Vector2(0f, -0.11f), new Vector2(0.075f, -0.11f), new Vector2(0.095f, -0.095f),
            new Vector2(0.105f, -0.06f), new Vector2(0.12f, -0.035f), new Vector2(0.127f, 0f), new Vector2(0.12f, 0.004f),
            new Vector2(0.115f, -0.03f), new Vector2(0.10f, -0.058f), new Vector2(0.09f, -0.09f), new Vector2(0.072f, -0.10f),
            new Vector2(0.006f, -0.10f), new Vector2(0.006f, 0f),
        };
    }
}
