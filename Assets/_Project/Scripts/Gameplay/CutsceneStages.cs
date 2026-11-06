using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// A place something happens in the scene: the spot on the ground, and the way the camera looks at it. In a mark's own space
    /// +Z runs away from the camera and +X to the right of the picture, so the storyboard can be written once and turned to suit
    /// each map: pick a spot with room in front of it and something worth seeing behind it. Heights come from the ground there.
    /// </summary>
    public readonly struct StageMark
    {
        public readonly Vector3 at;
        public readonly float yaw;
        public StageMark(float x, float y, float z, float yaw) { at = new Vector3(x, y, z); this.yaw = yaw; }
        public StageMark(Vector3 at, float yaw) { this.at = at; this.yaw = yaw; }

        /// <summary>A point in this mark's space, in the world.</summary>
        public Vector3 World(float x, float y, float z) => at + Quaternion.Euler(0f, yaw, 0f) * new Vector3(x, y, z);
    }

    /// <summary>One map's staging for the pre-match scene (MatchCutsceneRules, CutsceneStoryboard).</summary>
    public sealed class CutsceneStage
    {
        public string scene, slate, place, guestQuip, diddyQuip;
        /// <summary>After dark: the characters get a stronger key and rim to lift them off the night.</summary>
        public bool night;
        /// <summary>Stops of exposure the scene is graded to (the match is graded to be played, not watched).</summary>
        public float exposure;
        /// <summary>The same for a map's darker places, where it differs: the opening crane, the gate, and Diddy's two shots. NaN follows exposure.</summary>
        public float craneExposure = float.NaN, gateExposure = float.NaN, partyExposure = float.NaN;
        /// <summary>The scene's own contrast and saturation, where the map's playable grade is too flat to watch. NaN keeps the map's.</summary>
        public float contrast = float.NaN, saturation = float.NaN;
        /// <summary>How far in front of where Diddy X-rays from (+Z from that mark) the figures stand: inside the building ahead of him.</summary>
        public float ghostDepth = 12f;
        /// <summary>The opening crane shot, in the world: the camera's path and what it looks at.</summary>
        public Vector3 craneFrom, craneTo, craneAimFrom, craneAimTo;
        /// <summary>The lens at the start and end of the crane (mm).</summary>
        public float craneLens = 28f, craneLensEnd = 28f;
        /// <summary>Where a guest photographs the evidence (and Diddy smashes it).</summary>
        public StageMark evidence;
        /// <summary>Where the Starlink stands (a guest uploads; Diddy catches one at it).</summary>
        public StageMark starlink;
        /// <summary>A locked gate in the perimeter, with +Z pointing out through it.</summary>
        public StageMark gate;
        /// <summary>Diddy's walk at the lens, with the party behind him.</summary>
        public StageMark party;
        /// <summary>Where he X-rays from, when it isn't there: a building in front of him to see through.</summary>
        public StageMark? findMark;
        public StageMark Find => findMark ?? party;
        /// <summary>Which evidence prop each side sees here (ReceiptRules.ItemNames).</summary>
        public int guestItem, diddyItem;

        /// <summary>The grade for a shot of the storyboard.</summary>
        public float ExposureFor(string shotId)
        {
            float exposureHere = shotId == "opening" ? craneExposure : shotId == "gate" ? gateExposure : shotId == "find" || shotId == "reveal" ? partyExposure : float.NaN;
            return float.IsNaN(exposureHere) ? exposure : exposureHere;
        }
    }

    /// <summary>The staging on each map the match can be played on. A map without one keeps the briefing screen instead.</summary>
    public static class CutsceneStages
    {
        public static readonly CutsceneStage Freakwood = new CutsceneStage
        {
            scene = FreakwoodHillsLayout.Scene, slate = "FREAKWOOD HILLS", place = "BEVERLY HILLS, CA  ·  2:14 PM",
            guestQuip = "COVER STORY: HERE FOR THE SHRIMP.", diddyQuip = "PARTY STATUS: LEGENDARY. NDA STATUS: SIGNED.",
            craneFrom = new Vector3(-31f, 4.2f, -9.5f), craneTo = new Vector3(-24.5f, 10f, -2f),
            craneAimFrom = new Vector3(-14f, 4f, 16f), craneAimTo = new Vector3(-8f, 7f, 34f), craneLens = 24f, craneLensEnd = 28f,
            // Full sun on a cream chateau: played bright, but it wants a richer picture to watch.
            exposure = -.35f, contrast = 16f, saturation = 16f,
            evidence = new StageMark(-25f, 0f, -6f, 64f),
            starlink = new StageMark(27f, 0f, 22f, 90f),
            gate = new StageMark(77.5f, 0f, 0f, 90f),
            party = new StageMark(-12f, 0f, 10.5f, 0f),
            // Up the steps, close enough to the chateau for who's inside to read as people.
            findMark = new StageMark(-12f, 1.5f, 15.5f, 0f),
            ghostDepth = 13f,
            guestItem = 0, diddyItem = 7,
        };

        public static readonly CutsceneStage Detroit = new CutsceneStage
        {
            scene = "DetroitNeighborhood", slate = "THE BLOCK", place = "DETROIT, MI  ·  11:47 PM", night = true, ghostDepth = 13f,
            exposure = .7f, craneExposure = 1.1f, gateExposure = 1f, partyExposure = 1f,
            guestQuip = "COVER STORY: LOST UBER DRIVER.", diddyQuip = "NOISE COMPLAINTS TONIGHT: 14. SEEN: 0.",
            // Down the street at night, rising off the wet road and staying under the trees.
            craneFrom = new Vector3(8f, .9f, -1.5f), craneTo = new Vector3(0f, 3.2f, .5f),
            craneAimFrom = new Vector3(-30f, 2.5f, 0f), craneAimTo = new Vector3(-40f, 2.2f, 0f), craneLens = 24f, craneLensEnd = 28f,
            evidence = new StageMark(56.1f, 0f, 107.2f, 12f),
            starlink = new StageMark(-7f, 0f, 3.5f, -90f),
            gate = new StageMark(-70f, 0f, 0f, -90f),
            party = new StageMark(5f, 0f, 0f, 90f),
            findMark = new StageMark(13f, 0f, -6.4f, 180f),
            guestItem = 3, diddyItem = 1,
        };

        public static readonly CutsceneStage WhiteParty = new CutsceneStage
        {
            scene = WhitePartyLayout.Scene, slate = "THE WHITE PARTY", place = "NEW YORK, NY  ·  10:32 PM  ·  19°F", night = true, ghostDepth = 9f,
            exposure = .3f,
            guestQuip = "COVER STORY: \"I KNOW THE BOUNCER.\"", diddyQuip = "DRESS CODE: ALL WHITE. FOR NOW.",
            craneFrom = new Vector3(13f, 1.9f, -8f), craneTo = new Vector3(20f, 8.5f, -3.5f),
            craneAimFrom = new Vector3(33f, 5f, 14f), craneAimTo = new Vector3(36f, 7f, 18f), craneLens = 24f, craneLensEnd = 28f,
            evidence = new StageMark(-12f, 0f, 2f, 70f),
            starlink = new StageMark(26.5f, 0f, -39f, 20f),
            gate = new StageMark(-71f, 0f, 0f, -90f),
            party = new StageMark(35f, 0f, 7.2f, 0f),
            guestItem = 6, diddyItem = 5,
        };

        public static readonly CutsceneStage CristalLake = new CutsceneStage
        {
            scene = CristalLakeLayout.Scene, slate = "CRISTAL LAKE", place = "UPSTATE NY  ·  3:07 AM", night = true, ghostDepth = 8f,
            exposure = .55f, craneExposure = .45f, gateExposure = .8f, partyExposure = .7f,
            guestQuip = "COVER STORY: \"I'M ON THE WRITING TEAM.\"", diddyQuip = "LIGHTS OUT AT 3. NOBODY LEAVES THE RETREAT.",
            // Low over the black water west of the yacht's stern, rising to look past it at the lodge and the marquee (straight
            // across from the dock the white hull filled the frame).
            craneFrom = new Vector3(-24f, 1.4f, -18f), craneTo = new Vector3(-20f, 6.5f, -12f),
            craneAimFrom = new Vector3(-13f, 2.5f, 30f), craneAimTo = new Vector3(-6f, 5f, 72f), craneLens = 24f, craneLensEnd = 32f,
            evidence = new StageMark(73.5f, 0f, -5.5f, 80f),
            starlink = new StageMark(-18f, 0f, 54f, 90f),
            gate = new StageMark(0f, 0f, 102f, 0f),
            party = new StageMark(0f, 0f, 51f, 0f),
            // On the camp green, looking into PLATINUM CABIN.
            findMark = new StageMark(76.5f, 0f, 9f, 90f),
            guestItem = 2, diddyItem = 6,
        };

        public static readonly CutsceneStage[] All = { Freakwood, Detroit, WhiteParty, CristalLake };

        /// <summary>The staging for a scene, or null when it has none.</summary>
        public static CutsceneStage For(string scene)
        {
            foreach (var stage in All) if (stage.scene == scene) return stage;
            return null;
        }
    }
}
