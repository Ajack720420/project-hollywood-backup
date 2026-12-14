using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Revertable hair rendering and physics mode.
    /// <list type="bullet">
    /// <item><see cref="Legacy"/>: 100% original hair cards/tubes + 15-node <see cref="HairSway"/> (instant lossless revert).</item>
    /// <item><see cref="Hybrid"/>: keeps legacy hair meshes and augments them with simulated individual micro-strands, backlit 3D flyaways, and skin-conforming baby hairs / laid edges.</item>
    /// <item><see cref="Strands"/>: replaces cards/tubes/fuzz/edge-cards with GPU-rendered individual geometric strands, 3-strand braided plaits, 2-strand twists, coily loc/afro fibers, 3D flyaways, and skin-conforming baby hairs / laid edges driven by real per-strand XPBD physics.</item>
    /// </list>
    /// </summary>
    public enum HairStrandMode
    {
        Legacy = 0,
        Hybrid = 1,
        Strands = 2,
    }

    /// <summary>Individual-strand hairline baby hairs and laid edges preset.</summary>
    public enum HairEdgesMode
    {
        Auto = 0,
        Laid = 1,
        Natural = 2,
        None = 3,
        Swirls = 4,
        Wispy = 5,
        Sideburn = 6,
    }

    /// <summary>Per-strand geometric style evaluated by <c>HairStrandPass.hlsl</c>.</summary>
    public enum HairStrandKind : uint
    {
        SmoothCard = 0,     // silky, wavy, or layered card-derived strands with natural clumping
        BraidPlait3 = 1,    // 3-strand figure-8 Lissajous braided micro-strand plait
        TwistHelix2 = 2,    // 2-strand double-helix twisted micro-strand bundle
        LocCoil = 3,        // matted/coiled organic loc micro-strands with wispy tips
        AfroCoil = 4,       // tight 4C helical volume coils and halo micro-strands
        Flyaway = 5,        // loose 3D backlit stray flyaway hairs (crown, silhouette, braid/loc fuzz)
        BabyHairEdge = 6,   // ultra-fine skin-conforming forehead, temple, sideburn and nape baby hairs / laid edges
    }

    /// <summary>High-level topology classification of a hairstyle mesh.</summary>
    public enum HairMeshCategory
    {
        None = 0,
        CardsStraight,
        CardsWavy,
        CardsCurly,
        Braids,
        Twists,
        Locs,
        VolumeAfro,
        Cornrows,
        Short3D,
        Anime,
    }

    /// <summary>
    /// Global revertable control plane for the individual-strand hair system.
    /// Setting <see cref="GlobalMode"/> to <see cref="HairStrandMode.Legacy"/> and calling <see cref="RefreshAll"/>
    /// restores every character in the scene to the original card/tube + 15-node <see cref="HairSway"/> system losslessly.
    /// </summary>
    public static class HairStrandSystem
    {
        public const int NodesPerGuide = 16;
        public const int NodesPerStaticStrand = 6;
        public const int SegmentsMain = 12;
        public const int SegmentsBraid = 14;
        public const int SegmentsFlyaway = 8;
        public const int SegmentsEdge = 7;

        public const string ModeLegacy = "legacy";
        public const string ModeHybrid = "hybrid";
        public const string ModeStrands = "strands";

        public const string EdgesAuto = "auto";
        public const string EdgesLaid = "laid";
        public const string EdgesSwirls = "swirls";
        public const string EdgesWispy = "wispy";
        public const string EdgesSideburn = "sideburn";
        public const string EdgesNatural = "natural";
        public const string EdgesNone = "none";

        public static readonly (string id, string label)[] ModeChoices =
        {
            (ModeStrands, "Strands (XPBD)"),
            (ModeHybrid, "Hybrid"),
            (ModeLegacy, "Legacy (Cards)"),
        };

        public static readonly (string id, string label)[] EdgesChoices =
        {
            (EdgesAuto, "Auto"),
            (EdgesLaid, "Laid swoops"),
            (EdgesSwirls, "Bold swirls"),
            (EdgesWispy, "Wispy tendrils"),
            (EdgesSideburn, "Sideburn curls"),
            (EdgesNatural, "Soft natural"),
            (EdgesNone, "Off"),
        };

        /// <summary>Default engine mode when a recipe leaves <c>hair.strandMode</c> empty.</summary>
        public static HairStrandMode GlobalMode = HairStrandMode.Strands;

        /// <summary>Phones and tablets start on the card / tube hair (2026-12-08, work/perf/android/STATUS.md: a phone ran 22-37 ms of GPU
        /// per character; the strand engine is ~0.5 ms of GPU and ~0.5-2 ms of CPU physics per character on the PC). A game can set
        /// <see cref="GlobalMode"/> back after this runs (it runs before the first scene loads).</summary>
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void MobileDefault()
        {
            if (UnityEngine.Application.isMobilePlatform) GlobalMode = HairStrandMode.Legacy;
        }

        /// <summary>Global strand count multiplier (0.25..1.5) for scalability across handheld/crowd shots.</summary>
        public static float DensityScale = 1.0f;

        /// <summary>Default flyaway intensity when a recipe leaves <c>hair.flyaways</c> negative (automatic).</summary>
        public const float DefaultFlyaways = 0.65f;

        static readonly HashSet<HairStrandRenderer> ActiveRenderers = new HashSet<HairStrandRenderer>();

        internal static void Register(HairStrandRenderer r) { if (r != null) ActiveRenderers.Add(r); }
        internal static void Unregister(HairStrandRenderer r) { if (r != null) ActiveRenderers.Remove(r); }

        /// <summary>Re-sync all active characters after changing <see cref="GlobalMode"/> or <see cref="DensityScale"/>.</summary>
        public static void RefreshAll()
        {
            var copy = new List<HairStrandRenderer>(ActiveRenderers);
            foreach (var r in copy)
                if (r != null) r.SyncFromState(forceRebuild: true);
        }

        /// <summary>Instant one-call global revert back to original legacy cards/tubes + 15-node HairSway.</summary>
        public static void RevertAllToLegacy()
        {
            GlobalMode = HairStrandMode.Legacy;
            var copy = new List<HairStrandRenderer>(ActiveRenderers);
            foreach (var r in copy)
                if (r != null) r.RevertToLegacy();
        }

        public static HairStrandMode ParseMode(string id, HairStrandMode fallback)
        {
            if (string.IsNullOrWhiteSpace(id)) return fallback;
            switch (id.Trim().ToLowerInvariant())
            {
                case ModeLegacy: return HairStrandMode.Legacy;
                case ModeHybrid: return HairStrandMode.Hybrid;
                case ModeStrands: return HairStrandMode.Strands;
                default: return fallback;
            }
        }

        public static string ModeToId(HairStrandMode mode) => mode switch
        {
            HairStrandMode.Legacy => ModeLegacy,
            HairStrandMode.Hybrid => ModeHybrid,
            _ => ModeStrands,
        };

        public static HairEdgesMode ParseEdges(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return HairEdgesMode.Auto;
            switch (id.Trim().ToLowerInvariant())
            {
                case EdgesLaid: return HairEdgesMode.Laid;
                case EdgesSwirls: return HairEdgesMode.Swirls;
                case EdgesWispy: return HairEdgesMode.Wispy;
                case EdgesSideburn: return HairEdgesMode.Sideburn;
                case EdgesNatural: return HairEdgesMode.Natural;
                case EdgesNone: return HairEdgesMode.None;
                default: return HairEdgesMode.Auto;
            }
        }

        public static string EdgesToId(HairEdgesMode mode) => mode switch
        {
            HairEdgesMode.Laid => EdgesLaid,
            HairEdgesMode.Swirls => EdgesSwirls,
            HairEdgesMode.Wispy => EdgesWispy,
            HairEdgesMode.Sideburn => EdgesSideburn,
            HairEdgesMode.Natural => EdgesNatural,
            HairEdgesMode.None => EdgesNone,
            _ => EdgesAuto,
        };

        /// <summary>Sculpted tube/braid/loc styles rely on textured cylindrical geometry or 4C coily halos; default to Hybrid (legacy sculpted meshes + 3D backlit flyaways &amp; skin-projected laid edges) unless explicitly set to Strands.</summary>
        public static bool DefaultsToHybrid(HairMeshCategory cat) =>
            cat == HairMeshCategory.Braids || cat == HairMeshCategory.Twists ||
            cat == HairMeshCategory.Locs || cat == HairMeshCategory.Cornrows;

        /// <summary>Resolve effective strand mode for a character recipe.</summary>
        public static HairStrandMode ResolveMode(CharacterRecipe recipe)
        {
            string style = recipe?.hair?.style;
            // Stylized shonen anime mode / anime styles and 3D short cuts (waves_360, buzz_fade, short_crop) stay in their
            // sculpted shader/shell mode unless explicitly overridden: spawning loose GPU strands/coils puts naps over waves/buzzes.
            bool isAnime = ArtStyles.IsAnime(recipe?.style) || HairStyles.IsAnimeStyle(style);
            bool isShort3D = HairStyles.IsShortCut(style);
            if (recipe?.hair != null && !string.IsNullOrWhiteSpace(recipe.hair.strandMode))
                return ParseMode(recipe.hair.strandMode, GlobalMode);
            if (isAnime || isShort3D) return HairStrandMode.Legacy;
            if (GlobalMode == HairStrandMode.Strands && DefaultsToHybrid(ClassifyStyle(style, null)))
                return HairStrandMode.Hybrid;
            return GlobalMode;
        }

        /// <summary>Resolve effective baby-hair / laid-edges look for a character recipe.</summary>
        public static HairEdgesMode ResolveEdges(CharacterRecipe recipe, HairMeshCategory category)
        {
            var req = ParseEdges(recipe?.hair?.edges);
            if (req != HairEdgesMode.Auto) return req;
            string style = recipe?.hair?.style ?? "";
            if (string.IsNullOrEmpty(style) || style == "bald" || HairStyles.IsAnimeStyle(style))
                return HairEdgesMode.None;

            bool female = recipe?.bodyType == "Female";
            if (!female)
            {
                // Sharp male barbershop line-ups stay clean; natural/long male locs, braids, twists, afros get subtle natural baby hairs
                if (category == HairMeshCategory.None || category == HairMeshCategory.Short3D)
                    return HairEdgesMode.None;
                if (category == HairMeshCategory.Locs || category == HairMeshCategory.Braids ||
                    category == HairMeshCategory.Twists || category == HairMeshCategory.VolumeAfro ||
                    category == HairMeshCategory.Cornrows || category == HairMeshCategory.CardsWavy ||
                    category == HairMeshCategory.CardsCurly || category == HairMeshCategory.CardsStraight)
                    return HairEdgesMode.Natural;
                return HairEdgesMode.None;
            }

            // Female auto rules: casual messy/half-up/dutch styles get wispy tendrils; sleek/braids/updos get laid swoops; loose styles get soft natural baby hairs
            if (style == "messy_bun" || style == "half_up_waves" || style == "french_braids")
                return HairEdgesMode.Wispy;
            if (style.Contains("ponytail") || style.Contains("bun") || style.Contains("puff") ||
                style.Contains("braid") || style.Contains("cornrow") || style.Contains("twist") ||
                style.Contains("silk_press") || style.Contains("sew_in") || style.Contains("bantu") ||
                style.Contains("slick"))
                return HairEdgesMode.Laid;

            if (category == HairMeshCategory.None)
                return (recipe?.hair?.density ?? 0f) > 0.25f ? HairEdgesMode.Natural : HairEdgesMode.None;

            return HairEdgesMode.Natural;
        }

        public static float ResolveFlyaways(CharacterRecipe recipe)
        {
            if (recipe?.hair == null) return DefaultFlyaways;
            return recipe.hair.flyaways >= 0f ? Mathf.Clamp01(recipe.hair.flyaways) : DefaultFlyaways;
        }

        /// <summary>Classify a hairstyle by ID and inspected material names.</summary>
        public static HairMeshCategory ClassifyStyle(string styleId, IReadOnlyList<SkinnedMeshRenderer> hairRenderers)
        {
            string id = (styleId ?? "").ToLowerInvariant();
            if (string.IsNullOrEmpty(id) || id == "bald") return HairMeshCategory.None;
            if (HairStyles.IsAnimeStyle(id)) return HairMeshCategory.Anime;
            if (HairStyles.IsShortCut(id)) return HairMeshCategory.Short3D;

            bool hasBraid = false, hasTwist = false, hasLoc = false, hasCard = false, hasCardWavy = false, hasCardCurly = false, hasVolume = false;
            if (hairRenderers != null)
            {
                for (int i = 0; i < hairRenderers.Count; i++)
                {
                    var smr = hairRenderers[i];
                    if (smr == null || smr.sharedMaterials == null) continue;
                    foreach (var m in smr.sharedMaterials)
                    {
                        if (m == null) continue;
                        string mn = m.name;
                        if (mn.Contains("Core_Braids")) hasBraid = true;
                        else if (mn.Contains("Core_Twists")) hasTwist = true;
                        else if (mn.Contains("Core_Locs")) hasLoc = true;
                        else if (mn.Contains("Cards_Curly") || mn.Contains("Cards_Coily")) { hasCard = true; hasCardCurly = true; }
                        else if (mn.Contains("Cards_Wavy")) { hasCard = true; hasCardWavy = true; }
                        else if (mn.Contains("Cards")) hasCard = true;
                        else if (mn.Contains("PuffCore") || mn.Contains("Shell")) hasVolume = true;
                    }
                }
            }

            if (id.Contains("cornrow") || id.Contains("stitch_braid")) return HairMeshCategory.Cornrows;
            if (hasBraid || id.Contains("braid") || id.Contains("plait")) return HairMeshCategory.Braids;
            if (hasTwist || id.Contains("twist")) return HairMeshCategory.Twists;
            if (hasLoc || id.Contains("loc")) return HairMeshCategory.Locs;
            if (hasCardCurly || id.Contains("curly_") || id.Contains("jheri") || id.Contains("s_curl") || id.Contains("broccoli"))
                return HairMeshCategory.CardsCurly;
            if (hasCardWavy || id.Contains("wave") || id.Contains("curtain") || id.Contains("mullet") ||
                id.Contains("wolf_cut") || id.Contains("long_lob") || id.Contains("messy_bun"))
                return HairMeshCategory.CardsWavy;
            if (hasCard || id.Contains("silk_press") || id.Contains("sew_in") || id.Contains("bob") ||
                id.Contains("ponytail") || id.Contains("long_layers") || id.Contains("pixie_straight"))
                return HairMeshCategory.CardsStraight;
            if (hasVolume || id.Contains("afro") || id.Contains("puff") || id.Contains("twa") || id.Contains("coily") || id.Contains("high_top") || id.Contains("flat_top") || id.Contains("bun") || id.Contains("bantu"))
                return HairMeshCategory.VolumeAfro;
            return HairMeshCategory.None;
        }
    }

    /// <summary>
    /// Dynamic guide node uploaded to the GPU each frame by <see cref="HairStrandSim"/> (48 bytes, matches HLSL <c>GuideNode</c>).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct GuideNodeGpu
    {
        public Vector4 posRad;   // xyz = world position, w = guide local half-width / bundle radius (m)
        public Vector4 tanAux;   // xyz = unit tangent (root->tip), w = normalized root-to-tip t (0..1)
        public Vector4 normAux;  // xyz = parallel-transported unit normal N, w = card thickness / local twist phase
    }

    /// <summary>
    /// Static skin-conforming node for baby hairs and laid edges in Head-bone local space (32 bytes, matches HLSL <c>StaticNode</c>).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct StaticNodeGpu
    {
        public Vector4 posWidth;  // xyz = head-local position, w = width scale along curve (0..1)
        public Vector4 skinNorm;  // xyz = head-local outward skin normal, w = opacity profile along curve (0..1)
    }

    /// <summary>
    /// Per-strand immutable descriptor uploaded once per hairstyle build (48 bytes, matches HLSL <c>StrandDesc</c>).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct StrandDescGpu
    {
        public uint guideA;       // primary simulated guide index (or start index into _StaticNodes for BabyHairEdge)
        public uint guideB;       // secondary guide index for smooth card interpolation (same as guideA if single guide)
        public float guideBlend;  // 0..1 weight toward guideB
        public float offsetN;     // local normal-axis offset (normalized by guide radius / card half-width)
        public float offsetB;     // local binormal-axis offset (normalized by guide thickness / bundle radius)
        public float width;       // base strand diameter in meters (e.g. 0.00018..0.00055)
        public float curlAmp;     // helical/wave/plait amplitude in meters (or braid pitch scale)
        public float curlFreq;    // angular frequency along strand (radians per full strand length)
        public float curlPhase;   // random phase (0..2*PI)
        public float melaninRnd;  // per-strand random (0..1) for melanin & specular roughness breakup
        public float tipStart;    // normalized t where strand begins tapering out (0.62..1.0)
        public uint packedMeta;   // bits 0..3: kind | 4..7: subStrand | 8..15: depthAO | 16..23: opacity | 24..31: clump

        public static uint PackMeta(HairStrandKind kind, int subStrand, float depthAO, float opacity, float clump)
        {
            uint k = (uint)kind & 0xFu;
            uint s = ((uint)Mathf.Clamp(subStrand, 0, 15)) << 4;
            uint ao = ((uint)Mathf.RoundToInt(Mathf.Clamp01(depthAO) * 255f)) << 8;
            uint op = ((uint)Mathf.RoundToInt(Mathf.Clamp01(opacity) * 255f)) << 16;
            uint cl = ((uint)Mathf.RoundToInt(Mathf.Clamp01(clump) * 255f)) << 24;
            return k | s | ao | op | cl;
        }
    }

    /// <summary>Extracted guide strand ready for <see cref="HairStrandSim"/>.</summary>
    public sealed class ExtractedGuide
    {
        public Vector3[] restLocal;     // Head-local node positions (length = NodesPerGuide)
        public Vector3[] initWorld;     // Initial world positions at extraction time (exact draped pose!)
        public float[] radii;           // Half-width / bundle radius at each node (m)
        public float[] thicknesses;     // Out-of-plane card thickness at each node (m)
        public Vector3 rootNormalLocal; // Initial normal N0 in Head-local space for twist-free parallel transport
        public HairStrandKind kind;
        public float stiffnessScale = 1f;
        public float dragScale = 1f;
        public float phaseSeed;
        public int componentId;
        public int spineIndex;
        public int spineCount;
        public bool isFrontSide;        // true = hangs over forehead/cheeks/front chest (gentler swing)
    }

    /// <summary>Complete extracted strand groom for a character.</summary>
    public sealed class ExtractedHairGroom
    {
        public HairMeshCategory category;
        public HairStrandMode mode;
        public HairEdgesMode edgesMode;
        public readonly List<ExtractedGuide> guides = new List<ExtractedGuide>();
        public readonly List<StrandDescGpu> opaqueStrands = new List<StrandDescGpu>();
        public readonly List<StrandDescGpu> blendStrands = new List<StrandDescGpu>();
        public readonly List<StaticNodeGpu> staticNodes = new List<StaticNodeGpu>();

        public int MainStrandCount;
        public int FlyawayStrandCount;
        public int BabyHairStrandCount;
        public float MedianGuideRadius;
        public int OpaqueSegments = HairStrandSystem.SegmentsMain;
        public int BlendSegments = HairStrandSystem.SegmentsEdge;

        public int TotalStrandCount => opaqueStrands.Count + blendStrands.Count;
        public int SimulatedNodeCount => guides.Count * HairStrandSystem.NodesPerGuide;
    }
}
