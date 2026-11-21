#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Gameplay;
using UnityEngine;
using UnityEngine.Rendering;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.Editor.HangoutWorld
{
    // Stunt playgrounds, high-flying curved ramps, cross-highway sky hoops, banked drift bowls, bayou/river leaps,
    // rhythm whoops, and smashable props scattered cleanly off the highways and at the Skid Pad across all 4 roads.
    public static partial class HangoutWorldBuilder
    {
        enum StuntPropKind { Cone, Drum, Crate, HayBale, SmashBoard }

        static (Mesh mesh, Material[] mats)[] propTemplates;
        static readonly Vector3[] propSizes =
        {
            new Vector3(.65f, .95f, .65f), // Cone
            new Vector3(.78f, 1.15f, .78f), // Drum
            new Vector3(1.15f, 1.15f, 1.15f), // Crate
            new Vector3(1.65f, 1.05f, 1.15f), // HayBale
            new Vector3(5.2f, 2.5f, 2.4f), // SmashBoard (deep Z trigger so 40+ m/s airborne cars never skip through)
        };

        const float StuntGravity = 9.81f;

        struct StuntLaunch
        {
            public Vector3 lipPos, horizFwd;
            public float endDeg;
        }

        // Computes the exact lip world point of BuildCurvedRamp's 12-segment smoothstep curve for pre-launch ballistic math.
        static Vector3 EstimateRampLip(Vector3 startPos, Vector3 f, float arcLen, float endDeg)
        {
            const int segs = 12;
            float endRad = endDeg * Mathf.Deg2Rad, ds = arcLen / segs, px = 0f, py = -.05f;
            for (int i = 1; i <= segs; i++)
            {
                float tMid = endRad * Mathf.SmoothStep(0f, 1f, (i - .5f) / segs);
                px += Mathf.Cos(tMid) * ds; py += Mathf.Sin(tMid) * ds;
            }
            return startPos + f * px + Vector3.up * py;
        }

        // Exact launch speed (m/s) along ramp angle deg to hit landing target (dx forward, dy vertical from lipPos).
        static float CalcJumpSpeed(float deg, float dx, float dy)
        {
            float th = deg * Mathf.Deg2Rad, c = Mathf.Cos(th);
            float drop = dx * Mathf.Tan(th) - dy;
            if (drop <= .35f) return 24f;
            return Mathf.Sqrt((StuntGravity * dx * dx) / (2f * c * c * drop));
        }

        // Exact parabolic point along the calibrated arc at horizontal distance dx past lipPos.
        static Vector3 EvalJumpArc(StuntLaunch arc, float speed, float dx)
        {
            float th = arc.endDeg * Mathf.Deg2Rad;
            float vx = Mathf.Max(1f, speed * Mathf.Cos(th));
            float vy = speed * Mathf.Sin(th);
            float t = dx / vx;
            return arc.lipPos + arc.horizFwd * dx + Vector3.up * (vy * t - .5f * StuntGravity * t * t);
        }

        static void StuntPlaygrounds()
        {
            BuildStuntPropTemplates();

            // Hub Skid Pad upgrades (120, 0, -95): NE banked drift wall with turbo entry, NW->SE calibrated kicker & hoop, cone/drum targets.
            BuildSkidPadStunts();

            // North Road (The White Party)
            BuildRiverLeap();
            BuildAlpineSkiJump();
            BuildShoulderQuickHit(W.North, W.Land.RiverFlats, .20f, 1, "QUICK AIR", glowCyan, StuntPropKind.Cone);
            BuildSmashPullout(W.North, W.Land.SnowyOutskirts, .45f, -1, "CONE BOWL", StuntPropKind.Drum);

            // East Road (Detroit)
            BuildBoxcarSkyHopper();
            BuildFarmHaybaleJump();
            BuildCrossHighwayJump(W.East, W.Land.OakWoods, .28f, 1, "WOODS SKY LEAP", "OVER THE HIGHWAY", glowCyan, StuntPropKind.Crate, "52_stunt_oak_crossover");
            BuildShoulderQuickHit(W.East, W.Land.OakWoods, .74f, -1, "FOREST HOP", glowOrange, StuntPropKind.Drum);

            // South Road (Cristal Lake)
            BuildMeadowsTabletopPark();
            BuildLoggingRavineJump();
            BuildBayouDrawbridgeLeap();

            // West Road (Freakwood Hills)
            BuildMojaveHyperSend();
            BuildCrossHighwayJump(W.West, W.Land.OrangeGroves, .26f, 1, "CITRUS SKY LEAP", "FULL SEND OVER WEST RD", glowOrange, StuntPropKind.Crate, "56_stunt_orange_crossover");
            BuildCoastalWhoops();
            BuildSmashPullout(W.West, W.Land.CoastalHills, .73f, 1, "SMASH ALLEY", StuntPropKind.Drum);
        }

        // ---------------------------------------------------------------- set pieces per biome

        static void BuildSkidPadStunts()
        {
            var parent = Group(stuntsRoot, "Hub Skid Pad stunts");
            var lot = new Vector3(120f, 0f, -95f);
            float lotY = 0f;
            for (float x = -45f; x <= 45.01f; x += 6f)
                for (float z = -28f; z <= 28.01f; z += 6f)
                    lotY = Mathf.Max(lotY, W.GroundHeight(lot.x + x, lot.z + z));
            lotY += .10f;

            var set = new GeoSet(2f);
            var colGeo = new Geo(1f);

            // NE banked curved drift wall staying cleanly inside lot bounds & north of SE jump runout, with radial boost entry.
            BuildBankedArcWall(set, colGeo, lot + new Vector3(21f, lotY, 2f), radius: 16.5f, trackW: 8.5f, startDeg: 105f, sweepDeg: -115f, bankDeg: 36f, concrete, glowOrange, parent, 26f);

            // NW->SE diagonal launch kicker calibrated so car threads Neon Hoop, catches Landing Ramp, and smashes SE cones INSIDE lot!
            var launchStart = lot + new Vector3(-30f, lotY, 14f);
            var dir = new Vector3(1f, 0f, -.44f).normalized;
            var right = new Vector3(dir.z, 0f, -dir.x);
            float yaw = YawOf(dir);

            var lipEst = EstimateRampLip(launchStart, dir, 12f, 28f);
            var landStart = AtY(lipEst + dir * 28.5f, lotY);
            var landTouch = BuildLandingRamp(parent, set, colGeo, landStart, dir, right, yaw, 12.5f, 14f, 2.2f, 19f, roadPatch, steel, glowCyan, trussLegs: false);

            float gapDx = Vector3.Dot(landTouch - lipEst, dir);
            float launchSpeed = CalcJumpSpeed(28f, gapDx, landTouch.y - lipEst.y);
            BuildBoostPad(parent, set, launchStart - dir * 3.8f, dir, yaw, 7.6f, 4.4f, launchSpeed - .5f, 0f, glowCyan, maxSpeed: launchSpeed + 2.0f);
            var arc = BuildCurvedRamp(parent, set, colGeo, launchStart, dir, right, yaw, 8.6f, 12f, 28f, roadPatch, steel, glowCyan, boostSpeed: launchSpeed, upKick: 0f, solidBase: true, trussLegs: false, maxSpeed: launchSpeed + 1.6f);
            BuildNeonHoop(parent, set, EvalJumpArc(arc, launchSpeed, gapDx * .48f), 4.6f, dir, glowCyan, glowWhite, lotY - .2f, speedBonus: 1.5f);

            // Bowling triangle right at SE landing runout + side smash pyramids clear of runway.
            SpawnBowlingTriangle(parent, AtY(lipEst + dir * 45.5f, lotY), dir, 1.55f, 4, StuntPropKind.Cone);
            SpawnBowlingTriangle(parent, lot + new Vector3(-26f, lotY, -17f), dir, 1.55f, 4, StuntPropKind.Cone);
            SpawnPropPyramid(parent, lot + new Vector3(4f, lotY, -21f), Vector3.right, 4, StuntPropKind.Drum);
            SpawnPropPyramid(parent, lot + new Vector3(31f, lotY, 20f), Vector3.left, 3, StuntPropKind.Crate);

            FinalizeStuntGeo(parent, set, colGeo, "SkidPad_stunts");
        }

        // North Road — Parallel timber & steel mega-kicker launching clear over the moonlit river beside the Pratt Truss bridge.
        static void BuildRiverLeap()
        {
            var road = W.North;
            float bs = road.bridge.s;
            var c = road.PointAt(bs);
            var f = road.Forward(bs); var r = road.Right(bs);
            float yaw = road.HeadingAt(bs);
            float laneD = -30f; // west bank parallel to truss bridge

            var parent = Group(stuntsRoot, "North River Leap");
            var set = new GeoSet(2f);
            var colGeo = new Geo(1f);

            float padA = BuildSideApron(road, set, colGeo, bs - 122f, bs - 42f, -1, 18f, 39f, roadPatch, forceY: c.y, edgeMat: stone);
            float padB = BuildSideApron(road, set, colGeo, bs + 44f, bs + 130f, -1, 18f, 44f, roadPatch, forceY: c.y, edgeMat: stone);
            var rampStart = AtY(c - f * 64f + r * laneD, padA);
            var lipEst = EstimateRampLip(rampStart, f, 20f, 31f);
            var landStart = AtY(c + f * 44f + r * laneD, padB);
            var landTouch = BuildLandingRamp(parent, set, colGeo, landStart, f, r, yaw, 20f, 34f, 4.4f, 22f, timber, steel, glowCyan, trussLegs: true);

            float gapDx = Vector3.Dot(landTouch - lipEst, f);
            float launchSpeed = CalcJumpSpeed(31f, gapDx, landTouch.y - lipEst.y);
            BuildBoostPad(parent, set, rampStart - f * 18f, f, yaw, 10f, 5.2f, launchSpeed * .86f, 0f, glowCyan);
            BuildBoostPad(parent, set, rampStart - f * 5f, f, yaw, 10f, 5.2f, launchSpeed * .96f, 0f, glowCyan);
            var arc = BuildCurvedRamp(parent, set, colGeo, rampStart, f, r, yaw, 11.5f, 20f, 31f, timber, steel, glowCyan, boostSpeed: launchSpeed, upKick: 0f, solidBase: false, trussLegs: true, maxSpeed: launchSpeed + 2.5f);

            BuildNeonHoop(parent, set, EvalJumpArc(arc, launchSpeed, gapDx * .25f), 6.2f, f, glowCyan, glowWhite, padA - road.bridge.depth - 2f, speedBonus: 1.5f, bankMasts: false);
            BuildNeonHoop(parent, set, EvalJumpArc(arc, launchSpeed, gapDx * .50f), 6.6f, f, glowOrange, glowWhite, padA - road.bridge.depth - 2f, speedBonus: 1.5f, bankMasts: false);
            BuildNeonHoop(parent, set, EvalJumpArc(arc, launchSpeed, gapDx * .75f), 6.2f, f, glowCyan, glowWhite, padA - road.bridge.depth - 2f, speedBonus: 1.5f, bankMasts: false);

            BuildGuideSign(parent, set, road, bs - 148f, -1, "RIVER LEAP ->", "TURBO LAUNCH ACROSS THE RIVER", glowCyan);
            SpawnBowlingTriangle(parent, AtY(c + f * 86f + r * laneD, padB), f, 1.8f, 4, StuntPropKind.Cone);
            RegisterClearBand(road, bs - 135f, bs + 140f, laneD, 24f);
            AddShotCam(parent, "50_stunt_river_leap", c - f * 85f + r * (laneD - 34f) + Vector3.up * 12f, c + r * laneD + Vector3.up * 10f);
            FinalizeStuntGeo(parent, set, colGeo, "North_RiverLeap");
        }

        // North Road — Pine Hills snowy ski-jump with mid-air breakaway stunt banner & deep pine clearing.
        static void BuildAlpineSkiJump()
        {
            if (!TryFindCleanStretch(W.North, W.Land.PineHills, .25f, 180f, 1, 28f, checkSideTerrain: false, out float s0)) return;
            var road = W.North;
            var parent = Group(stuntsRoot, "North Alpine Ski Jump");
            var set = new GeoSet(2f);
            var colGeo = new Geo(1f);

            var c = road.PointAt(s0); var f = road.Forward(s0); var r = road.Right(s0); float yaw = road.HeadingAt(s0);
            float laneD = 27f;
            float baseY = BuildSideApron(road, set, colGeo, s0 - 15f, s0 + 44f, 1, 16f, 36f, roadPatch, edgeMat: stone);
            float landY = BuildSideApron(road, set, colGeo, s0 + 92f, s0 + 178f, 1, 16f, 40f, snowMat, edgeMat: stone);

            var rampStart = AtY(c + f * 15f + r * laneD, baseY);
            var lipEst = EstimateRampLip(rampStart, f, 21f, 32f);
            var landStart = AtY(c + f * 96f + r * laneD, landY);
            var landTouch = BuildLandingRamp(parent, set, colGeo, landStart, f, r, yaw, 22f, 36f, 4.6f, 23f, timber, concrete, glowCyan, trussLegs: false);

            float gapDx = Vector3.Dot(landTouch - lipEst, f);
            float launchSpeed = CalcJumpSpeed(32f, gapDx, landTouch.y - lipEst.y);
            BuildBoostPad(parent, set, rampStart - f * 11f, f, yaw, 10f, 5f, launchSpeed * .92f, 0f, glowCyan);
            var arc = BuildCurvedRamp(parent, set, colGeo, rampStart, f, r, yaw, 11.5f, 21f, 32f, concrete, steel, glowCyan, boostSpeed: launchSpeed, upKick: 0f, solidBase: true, trussLegs: true, maxSpeed: launchSpeed + 2.2f);

            BuildNeonHoop(parent, set, EvalJumpArc(arc, launchSpeed, gapDx * .36f), 6.2f, f, glowCyan, glowWhite, baseY - 2f, speedBonus: 2f);
            BuildMidAirSmashGate(parent, set, EvalJumpArc(arc, launchSpeed, gapDx * .62f), f, r, yaw, "WHITE PARTY AIRWAYS");

            SpawnBowlingTriangle(parent, AtY(c + f * 138f + r * laneD, landY), f, 1.9f, 4, StuntPropKind.Cone);
            BuildGuideSign(parent, set, road, s0 - 48f, 1, "SKI JUMP ->", "FULL SEND THROUGH THE BANNER", glowCyan);

            RegisterClearBand(road, s0 - 30f, s0 + 190f, laneD, 25f);
            AddShotCam(parent, "57_stunt_pine_ski", AtY(c + f * 5f + r * (laneD + 26f), baseY + 10f), AtY(c + f * 56f + r * laneD, baseY + 9f));
            FinalizeStuntGeo(parent, set, colGeo, "North_AlpineSkiJump");
        }

        // East Road — Rail Yards double boxcar sky-hopper on the empty left (-1) side across two painted freight cars.
        static void BuildBoxcarSkyHopper()
        {
            if (!TryFindCleanStretch(W.East, W.Land.RailYards, .24f, 165f, -1, 28f, checkSideTerrain: true, out float s0)) return;
            var road = W.East;
            var parent = Group(stuntsRoot, "East Boxcar Sky Hopper");
            var set = new GeoSet(2f);
            var colGeo = new Geo(1f);

            var c = road.PointAt(s0); var f = road.Forward(s0); var r = road.Right(s0); float yaw = road.HeadingAt(s0);
            float laneD = -28f;
            float padY = BuildSideApron(road, set, colGeo, s0 - 14f, s0 + 150f, -1, 16f, 40f, gravel, edgeMat: stone);

            var launchStart = AtY(c + f * 12f + r * laneD, padY);
            var lipEst = EstimateRampLip(launchStart, f, 19f, 30f);
            var landStart = AtY(c + f * 82f + r * laneD, padY);
            var landTouch = BuildLandingRamp(parent, set, colGeo, landStart, f, r, yaw, 20f, 34f, 4.2f, 22f, steel, iron, glowOrange, trussLegs: true);

            float gapDx = Vector3.Dot(landTouch - lipEst, f);
            float launchSpeed = CalcJumpSpeed(30f, gapDx, landTouch.y - lipEst.y);
            BuildBoostPad(parent, set, launchStart - f * 9f, f, yaw, 10f, 5f, launchSpeed * .92f, 0f, glowOrange);
            var arc = BuildCurvedRamp(parent, set, colGeo, launchStart, f, r, yaw, 11.5f, 19f, 30f, steel, iron, glowOrange, boostSpeed: launchSpeed, upKick: 0f, solidBase: false, trussLegs: true, maxSpeed: launchSpeed + 2.2f);

            var railMid = AtY(c + f * 55f + r * laneD, padY + .15f);
            set[gravel].Box(railMid, new Vector3(4.2f, .28f, 38f), yaw);
            for (float tz = -18f; tz <= 18.01f; tz += 1.6f)
                set[timber].Box(railMid + f * tz + Vector3.up * .12f, new Vector3(3.6f, .10f, .28f), yaw);
            FreightCar(set, parent, railMid - f * 9.6f, f, r, yaw, 0, true);
            FreightCar(set, parent, railMid + f * 9.6f, f, r, yaw, 2, true);
            SpawnPropStack(parent, railMid + Vector3.up * 4.55f, f, r, 3, StuntPropKind.Crate);
            BuildNeonHoop(parent, set, EvalJumpArc(arc, launchSpeed, gapDx * .48f), 6.0f, f, glowOrange, glowWhite, padY, speedBonus: 2f);

            SpawnPropPyramid(parent, AtY(c + f * 124f + r * laneD, padY), f, 4, StuntPropKind.Drum);
            BuildGuideSign(parent, set, road, s0 - 44f, -1, "BOXCAR JUMP ->", "CLEAR THE FREIGHT CARS", glowOrange);

            RegisterClearBand(road, s0 - 28f, s0 + 165f, laneD, 24f);
            AddShotCam(parent, "51_stunt_boxcar_hop", AtY(c + f * 18f + r * (laneD - 28f), padY + 9f), railMid + Vector3.up * 6f);
            FinalizeStuntGeo(parent, set, colGeo, "East_BoxcarHop");
        }

        // East Road — Farmland barn-burner jump over weathered hay shed into giant pyramids of golden hay bales.
        static void BuildFarmHaybaleJump()
        {
            if (!TryFindCleanStretch(W.East, W.Land.Farmland, .24f, 160f, 1, 27f, checkSideTerrain: true, out float s0)) return;
            var road = W.East;
            var parent = Group(stuntsRoot, "East Farmland Haybale Jump");
            var set = new GeoSet(2f);
            var colGeo = new Geo(1f);

            var c = road.PointAt(s0); var f = road.Forward(s0); var r = road.Right(s0); float yaw = road.HeadingAt(s0);
            float laneD = 27f;
            float padY = BuildSideApron(road, set, colGeo, s0 - 12f, s0 + 148f, 1, 16f, 38f, gravel, edgeMat: stone);

            var launchStart = AtY(c + f * 11f + r * laneD, padY);
            var lipEst = EstimateRampLip(launchStart, f, 18f, 34f);
            var landStart = AtY(c + f * 76f + r * laneD, padY);
            var landTouch = BuildLandingRamp(parent, set, colGeo, landStart, f, r, yaw, 20f, 32f, 3.8f, 21f, timber, stone, glowOrange, trussLegs: false);

            float gapDx = Vector3.Dot(landTouch - lipEst, f);
            float launchSpeed = CalcJumpSpeed(34f, gapDx, landTouch.y - lipEst.y);
            BuildBoostPad(parent, set, launchStart - f * 9f, f, yaw, 10f, 5f, launchSpeed * .92f, 0f, glowOrange);
            var arc = BuildCurvedRamp(parent, set, colGeo, launchStart, f, r, yaw, 11f, 18f, 34f, timber, stone, glowOrange, boostSpeed: launchSpeed, upKick: 0f, solidBase: true, trussLegs: false, maxSpeed: launchSpeed + 2.2f);

            var shed = AtY(c + f * 50f + r * laneD, padY);
            set[stone].Box(shed + Vector3.up * .35f, new Vector3(11f, .7f, 16f), yaw);
            set[redBarn].Box(shed + Vector3.up * 2.4f, new Vector3(10.6f, 3.6f, 15.6f), yaw);
            set[shingle].Gable(shed + Vector3.up * 4.2f, 11.4f, 2.8f, 16.4f, Quaternion.Euler(0f, yaw, 0f));
            Box(parent, "Hay shed", shed + Vector3.up * 2.5f, new Vector3(10.6f, 5.2f, 15.6f), yaw);
            BuildNeonHoop(parent, set, EvalJumpArc(arc, launchSpeed, gapDx * .48f), 5.8f, f, glowWarm, glowWhite, padY, speedBonus: 2f);

            SpawnPropPyramid(parent, AtY(c + f * 114f + r * laneD, padY), f, 4, StuntPropKind.HayBale);
            SpawnPropPyramid(parent, AtY(c + f * 128f + r * laneD, padY), f, 4, StuntPropKind.HayBale);
            BuildGuideSign(parent, set, road, s0 - 42f, 1, "BARN BURNER ->", "JUMP THE SHED · SMASH HAYBALES", glowOrange);

            RegisterClearBand(road, s0 - 25f, s0 + 160f, laneD, 24f);
            AddShotCam(parent, "58_stunt_farm_jump", AtY(c + f * 16f + r * (laneD + 26f), padY + 9f), shed + Vector3.up * 6f);
            FinalizeStuntGeo(parent, set, colGeo, "East_FarmJump");
        }

        // Cross-Highway Sky Jump: launch from shoulder +side diagonally OVER the highway through an overhead hoop onto -side!
        static void BuildCrossHighwayJump(W.Road road, W.Land land, float prefT, int fromSide, string title, string sub, Material neonMat, StuntPropKind crashProp, string shotName)
        {
            if (!TryFindCleanStretch(road, land, prefT, 128f, fromSide, 28f, checkSideTerrain: true, out float s0)) return;
            var parent = Group(stuntsRoot, $"{road.destinationLabel} {title}");
            var set = new GeoSet(2f);
            var colGeo = new Geo(1f);

            float sMid = s0 + 46f;
            var c = road.PointAt(sMid);
            float roadY = c.y;
            var rf = road.Forward(sMid); var rr = road.Right(sMid);
            float rYaw = road.HeadingAt(sMid);

            // Clean ~44 deg diagonal across highway so takeoff and landing sit outside all road probes and align true.
            Vector3 jumpDir = (rf * .72f - rr * (fromSide * .694f)).normalized;
            Vector3 jumpRight = new Vector3(jumpDir.z, 0f, -jumpDir.x);
            float jumpYaw = YawOf(jumpDir);
            float roadHalf = road.WidthAt(sMid) * .5f;

            float padA = BuildSideApron(road, set, colGeo, s0 - 10f, sMid - 4f, fromSide, 14f, 34f, roadPatch);
            float padB = BuildSideApron(road, set, colGeo, sMid + 4f, s0 + 114f, -fromSide, 16f, 42f, roadPatch);
            float deckY = Mathf.Max(roadY, padA);
            float catchY = Mathf.Max(roadY, padB);

            var lipEst = AtY(c - rf * 21f + rr * (fromSide * (roadHalf + 5.2f)), deckY + 4.4f);
            float crossDx = (roadHalf + 5.2f) / .694f;
            float landDx = (roadHalf * 2f + 22.5f) / .694f;
            var launchStart = AtY(lipEst - (EstimateRampLip(Vector3.zero, jumpDir, 18f, 31f) - Vector3.zero), deckY);
            lipEst = EstimateRampLip(launchStart, jumpDir, 18f, 31f);

            var landStart = AtY(lipEst + jumpDir * landDx, catchY);
            var landTouch = BuildLandingRamp(parent, set, colGeo, landStart, jumpDir, jumpRight, jumpYaw, 18f, 30f, 4.0f, 22f, concrete, steel, neonMat, trussLegs: true);

            float gapDx = Vector3.Dot(landTouch - lipEst, jumpDir);
            float launchSpeed = CalcJumpSpeed(31f, gapDx, landTouch.y - lipEst.y);
            BuildBoostPad(parent, set, launchStart - jumpDir * 7.5f, jumpDir, jumpYaw, 9.2f, 5f, launchSpeed * .92f, 0f, neonMat);
            var arc = BuildCurvedRamp(parent, set, colGeo, launchStart, jumpDir, jumpRight, jumpYaw, 10f, 18f, 31f, concrete, steel, neonMat, boostSpeed: launchSpeed, upKick: 0f, solidBase: true, trussLegs: true, maxSpeed: launchSpeed + 2.2f);

            // Overhead Highway Steel Span suspended directly at the road centerline parabola point!
            var crossPt = EvalJumpArc(arc, launchSpeed, crossDx);
            if (crossPt.y < roadY + 10.8f) crossPt.y = roadY + 10.8f;
            float portalOut = roadHalf + 9.4f;
            float gantryTop = crossPt.y + 7.0f;
            var crossAxisCenter = AtY(crossPt, roadY);
            foreach (int ps in new[] { -1, 1 })
            {
                var py = crossAxisCenter + rr * (ps * portalOut); py.y = W.GroundHeight(py.x, py.z) - 1.2f;
                set[steel].Box(new Vector3(py.x, (py.y + gantryTop) * .5f, py.z), new Vector3(.9f, gantryTop - py.y, .9f), rYaw);
                set[concrete].Box(new Vector3(py.x, py.y + .9f, py.z), new Vector3(1.5f, 1.8f, 1.5f), rYaw);
                Box(parent, "Jump portal pylon", new Vector3(py.x, (py.y + gantryTop) * .5f, py.z), new Vector3(1f, gantryTop - py.y, 1f), rYaw);
            }
            set[steel].Box(AtY(crossAxisCenter, gantryTop + .25f), new Vector3(portalOut * 2f + 1.4f, .65f, .9f), rYaw);
            BuildNeonHoop(parent, set, crossPt, 5.6f, jumpDir, neonMat, glowWhite, roadY + 100f, speedBonus: 1.5f, bankMasts: false, suspendTopY: gantryTop + .15f);

            SpawnBowlingTriangle(parent, AtY(landStart + jumpDir * 34f, catchY), jumpDir, 1.8f, 4, crashProp);
            BuildGuideSign(parent, set, road, s0 - 38f, fromSide, title + " ->", sub, neonMat);

            RegisterClearBand(road, s0 - 22f, sMid + 14f, fromSide * 24f, 24f);
            RegisterClearBand(road, sMid - 14f, s0 + 122f, -fromSide * 24f, 24f);
            AddShotCam(parent, shotName, AtY(c - rf * 62f + rr * (fromSide * 22f), roadY + 6.5f), crossPt - Vector3.up * 2f);
            FinalizeStuntGeo(parent, set, colGeo, $"{road.destinationLabel}_{title}");
        }

        // South Road — Cristal Lake Meadows full Mega Tabletop Stunt Park + Parallel Air Gap.
        static void BuildMeadowsTabletopPark()
        {
            if (!TryFindCleanStretch(W.South, W.Land.Meadows, .28f, 170f, 1, 32f, checkSideTerrain: true, out float s0)) return;
            var road = W.South;
            var parent = Group(stuntsRoot, "South Meadows Tabletop Park");
            var set = new GeoSet(2f);
            var colGeo = new Geo(1f);

            var c = road.PointAt(s0); var f = road.Forward(s0); var r = road.Right(s0); float yaw = road.HeadingAt(s0);
            float laneD = 31f;
            float padY = BuildSideApron(road, set, colGeo, s0 - 15f, s0 + 155f, 1, 18f, 44f, roadPatch, edgeMat: stone);

            var parkStart = AtY(c + f * 14f + r * laneD, padY);
            foreach (float laneOff in new[] { -6.5f, 6.5f, 8.8f, 19.2f })
                set[lineWhite].Box(AtY(parkStart + f * 52f + r * laneOff, padY + .03f), new Vector3(.18f, .02f, 108f), yaw);

            BuildBoostPad(parent, set, parkStart - f * 9f, f, yaw, 11f, 5f, 25f, 0f, glowCyan, maxSpeed: 29f);
            BuildCurvedRamp(parent, set, colGeo, parkStart, f, r, yaw, 12.5f, 15f, 25f, roadPatch, concrete, glowCyan, boostSpeed: 24f, upKick: 0f, solidBase: true, trussLegs: false, maxSpeed: 28f);
            var lipH = 3.25f;
            var deckC = parkStart + f * (14.4f + 16f) + Vector3.up * (lipH - .3f);
            set[roadPatch].Box(deckC, new Vector3(12.5f, .6f, 32f), yaw);
            set[concrete].Box(deckC - Vector3.up * (lipH * .5f), new Vector3(13.0f, lipH, 32.4f), yaw);
            for (int ps = -1; ps <= 1; ps += 2) set[glowCyan].Box(deckC + r * ps * 6.1f + Vector3.up * .36f, new Vector3(.24f, .14f, 32f), yaw);
            Box(parent, "Tabletop deck", deckC - Vector3.up * (lipH * .5f), new Vector3(12.8f, lipH + .6f, 32.2f), yaw);
            SpawnPropPyramid(parent, deckC + Vector3.up * .30f, f, 3, StuntPropKind.Crate);
            BuildBoostPad(parent, set, deckC - f * 12f + Vector3.up * .32f, f, yaw, 11f, 5f, 24f, 1.8f, glowOrange, maxSpeed: 28f);
            BuildLandingRamp(parent, set, colGeo, parkStart + f * 46f, f, r, yaw, 15f, 24f, lipH, 20f, roadPatch, concrete, glowCyan, trussLegs: false);

            var skipStart = parkStart + r * 14f + f * 8f;
            var lipEst = EstimateRampLip(skipStart, f, 18f, 31f);
            var skipLand = AtY(skipStart + f * 66f, padY);
            var landTouch = BuildLandingRamp(parent, set, colGeo, skipLand, f, r, yaw, 16f, 28f, 3.6f, 21f, roadPatch, steel, glowOrange, trussLegs: false);
            float gapDx = Vector3.Dot(landTouch - lipEst, f);
            float skipSpeed = CalcJumpSpeed(31f, gapDx, landTouch.y - lipEst.y);
            BuildBoostPad(parent, set, skipStart - f * 7f, f, yaw, 9.5f, 5f, skipSpeed * .92f, 0f, glowOrange);
            var arc = BuildCurvedRamp(parent, set, colGeo, skipStart, f, r, yaw, 10f, 18f, 31f, concrete, steel, glowOrange, boostSpeed: skipSpeed, upKick: 0f, solidBase: true, trussLegs: false, maxSpeed: skipSpeed + 2.2f);
            BuildNeonHoop(parent, set, EvalJumpArc(arc, skipSpeed, gapDx * .48f), 6.0f, f, glowOrange, glowWhite, padY, speedBonus: 2f);

            BuildGuideSign(parent, set, road, s0 - 44f, 1, "TABLETOP PARK ->", "MULTI-LEVEL STUNT ARENA", glowCyan);
            RegisterClearBand(road, s0 - 28f, s0 + 170f, laneD, 30f);
            AddShotCam(parent, "53_stunt_tabletop_park", AtY(c - f * 16f + r * (laneD - 18f), padY + 9f), deckC + Vector3.up * 3f);
            FinalizeStuntGeo(parent, set, colGeo, "South_TabletopPark");
        }

        // South Road — Pine Forest heavy timber logging trestle jump.
        static void BuildLoggingRavineJump()
        {
            if (!TryFindCleanStretch(W.South, W.Land.PineForest, .26f, 150f, -1, 26f, checkSideTerrain: false, out float s0)) return;
            var road = W.South;
            var parent = Group(stuntsRoot, "South Pine Forest Logging Jump");
            var set = new GeoSet(2f);
            var colGeo = new Geo(1f);

            var c = road.PointAt(s0); var f = road.Forward(s0); var r = road.Right(s0); float yaw = road.HeadingAt(s0);
            float laneD = -26f;
            float baseY = BuildSideApron(road, set, colGeo, s0 - 12f, s0 + 44f, -1, 15f, 34f, roadPatch, edgeMat: stone);
            float landY = BuildSideApron(road, set, colGeo, s0 + 68f, s0 + 148f, -1, 15f, 36f, gravel, edgeMat: stone);

            var rampStart = AtY(c + f * 14f + r * laneD, baseY);
            var lipEst = EstimateRampLip(rampStart, f, 18f, 30f);
            var landStart = AtY(c + f * 70f + r * laneD, landY);
            var landTouch = BuildLandingRamp(parent, set, colGeo, landStart, f, r, yaw, 18f, 30f, 3.8f, 21f, timber, stone, glowOrange, trussLegs: false);

            float gapDx = Vector3.Dot(landTouch - lipEst, f);
            float launchSpeed = CalcJumpSpeed(30f, gapDx, landTouch.y - lipEst.y);
            BuildBoostPad(parent, set, rampStart - f * 9f, f, yaw, 9.5f, 5f, launchSpeed * .92f, 0f, glowOrange);
            var arc = BuildCurvedRamp(parent, set, colGeo, rampStart, f, r, yaw, 10.5f, 18f, 30f, timber, stone, glowOrange, boostSpeed: launchSpeed, upKick: 0f, solidBase: false, trussLegs: true, maxSpeed: launchSpeed + 2.2f);

            // True horizontal stacked timber log pile + steel cradle stanchions across the gap.
            var logPile = AtY(c + f * 50f + r * laneD, 0f);
            logPile.y = W.GroundHeight(logPile.x, logPile.z);
            var logRot = Quaternion.Euler(0f, yaw, 0f);
            for (int ly = 0; ly < 3; ly++)
                for (int li = 0; li < 4 - ly; li++)
                {
                    var lp = logPile + f * ((li - (3 - ly) * .5f) * 1.15f) + Vector3.up * (.48f + ly * .92f);
                    set[timber].Box(lp, new Vector3(11.5f, .86f, .86f), logRot, true, true);
                }
            foreach (int bs in new[] { -1, 1 })
                foreach (int fs in new[] { -1, 1 })
                    set[iron].Box(logPile + r * (bs * 5.2f) + f * (fs * 2.2f) + Vector3.up * 1.6f, new Vector3(.28f, 3.2f, .28f), yaw);

            BuildNeonHoop(parent, set, EvalJumpArc(arc, launchSpeed, gapDx * .48f), 5.8f, f, glowOrange, glowWhite, logPile.y, speedBonus: 2f);
            SpawnBowlingTriangle(parent, AtY(c + f * 110f + r * laneD, landY), f, 1.8f, 4, StuntPropKind.Crate);
            BuildGuideSign(parent, set, road, s0 - 40f, -1, "LOG TRESTLE JUMP ->", "CLEAR THE TIMBER STACK", glowOrange);

            RegisterClearBand(road, s0 - 25f, s0 + 160f, laneD, 23f);
            AddShotCam(parent, "59_stunt_logging_jump", AtY(c + f * 6f + r * (laneD - 24f), baseY + 8f), logPile + Vector3.up * 7f);
            FinalizeStuntGeo(parent, set, colGeo, "South_LoggingJump");
        }

        // South Road — Swamp bayou drawbridge leaping right across glowing green swamp water on boardwalk piers.
        static void BuildBayouDrawbridgeLeap()
        {
            if (!TryFindCleanStretch(W.South, W.Land.Swamp, .70f, 165f, 1, 24f, checkSideTerrain: false, out float s0)) return;
            var road = W.South;
            var parent = Group(stuntsRoot, "South Swamp Bayou Leap");
            var set = new GeoSet(2f);
            var colGeo = new Geo(1f);

            var c = road.PointAt(s0); var f = road.Forward(s0); var r = road.Right(s0); float yaw = road.HeadingAt(s0);
            float laneD = 22f;
            float causewayY = c.y;

            BuildSideApron(road, set, colGeo, s0 - 14f, s0 + 42f, 1, 14f, 31f, roadPatch, forceY: causewayY, edgeMat: stone);
            BuildSideApron(road, set, colGeo, s0 + 78f, s0 + 150f, 1, 14f, 33f, roadPatch, forceY: causewayY, edgeMat: stone);

            void DecorateBoardwalk(float z0, float z1)
            {
                var mid = AtY(c + f * ((z0 + z1) * .5f) + r * laneD, causewayY + .06f);
                float len = z1 - z0;
                set[timber].Box(mid, new Vector3(11.4f, .10f, len), yaw);
                foreach (int side in new[] { -1, 1 })
                    set[iron].Box(mid + r * (side * 5.85f) + Vector3.up * .12f, new Vector3(.32f, .22f, len), yaw);
                for (float z = z0 + 2f; z < z1 - 1f; z += 3.6f)
                    set[iron].Box(AtY(c + f * z + r * laneD, causewayY + .11f), new Vector3(11.6f, .05f, .12f), yaw);
            }
            DecorateBoardwalk(-12f, 14f);
            DecorateBoardwalk(108f, 146f);
            foreach (float pz in new[] { 30f, 78f })
                foreach (int side in new[] { -1, 1 })
                {
                    var post = AtY(c + f * pz + r * (laneD + side * 6.4f), causewayY);
                    set[timber].Cylinder(post - Vector3.up * 3.5f, .32f, 5.1f, 8, true, false);
                    set[glowCyan].Box(post + Vector3.up * 1.65f, new Vector3(.42f, .18f, .42f), yaw);
                }

            var launchStart = AtY(c + f * 12f + r * laneD, causewayY);
            var lipEst = EstimateRampLip(launchStart, f, 19f, 30f);
            var landStart = AtY(c + f * 78f + r * laneD, causewayY);
            var landTouch = BuildLandingRamp(parent, set, colGeo, landStart, f, r, yaw, 18f, 30f, 3.8f, 20f, timber, iron, glowCyan, trussLegs: true);

            float gapDx = Vector3.Dot(landTouch - lipEst, f);
            float launchSpeed = CalcJumpSpeed(30f, gapDx, landTouch.y - lipEst.y);
            BuildBoostPad(parent, set, launchStart - f * 9f, f, yaw, 10f, 5f, launchSpeed * .92f, 0f, glowCyan);
            var arc = BuildCurvedRamp(parent, set, colGeo, launchStart, f, r, yaw, 11f, 19f, 30f, timber, iron, glowCyan, boostSpeed: launchSpeed, upKick: 0f, solidBase: false, trussLegs: true, maxSpeed: launchSpeed + 2.2f);

            BuildNeonHoop(parent, set, EvalJumpArc(arc, launchSpeed, gapDx * .36f), 6.2f, f, glowCyan, glowWhite, causewayY - 3f, speedBonus: 1.5f, bankMasts: false);
            BuildMidAirSmashGate(parent, set, EvalJumpArc(arc, launchSpeed, gapDx * .62f), f, r, yaw, "BAYOU AIRWAYS");

            SpawnBowlingTriangle(parent, AtY(c + f * 116f + r * laneD, causewayY), f, 1.8f, 4, StuntPropKind.Crate);
            BuildGuideSign(parent, set, road, s0 - 42f, 1, "BAYOU LEAP ->", "FLY THE SWAMP WATER", glowCyan);

            RegisterClearBand(road, s0 - 30f, s0 + 170f, laneD, 28f);
            AddShotCam(parent, "54_stunt_bayou_leap", AtY(c - f * 14f + r * (laneD - 8f), causewayY + 7.5f), EvalJumpArc(arc, launchSpeed, gapDx * .45f));
            FinalizeStuntGeo(parent, set, colGeo, "South_BayouLeap");
        }

        // West Road — Desert Scrub flagship calibrated Hyper-Send + Double Neon Rings + Smash Billboard + Banked Dune Bowl.
        static void BuildMojaveHyperSend()
        {
            if (!TryFindCleanStretch(W.West, W.Land.DesertScrub, .24f, 210f, 1, 30f, checkSideTerrain: false, out float s0)) return;
            var road = W.West;
            var parent = Group(stuntsRoot, "West Mojave Hyper Send");
            var set = new GeoSet(2f);
            var colGeo = new Geo(1f);

            var c = road.PointAt(s0); var f = road.Forward(s0); var r = road.Right(s0); float yaw = road.HeadingAt(s0);
            float laneD = 29f;
            float baseY = BuildSideApron(road, set, colGeo, s0 - 16f, s0 + 48f, 1, 16f, 40f, roadPatch, edgeMat: sandstoneRock);
            float landY = BuildSideApron(road, set, colGeo, s0 + 108f, s0 + 210f, 1, 18f, 44f, sand, edgeMat: sandstoneRock);

            var launchStart = AtY(c + f * 12f + r * laneD, baseY);
            var lipEst = EstimateRampLip(launchStart, f, 23f, 30f);
            var landStart = AtY(c + f * 114f + r * laneD, landY);
            var landTouch = BuildLandingRamp(parent, set, colGeo, landStart, f, r, yaw, 24f, 42f, 5.2f, 22f, sandstoneRock, concrete, glowMagenta, trussLegs: false);

            float gapDx = Vector3.Dot(landTouch - lipEst, f);
            float launchSpeed = CalcJumpSpeed(30f, gapDx, landTouch.y - lipEst.y);
            BuildBoostPad(parent, set, launchStart - f * 12f, f, yaw, 11.5f, 6f, launchSpeed * .92f, 0f, glowMagenta);
            var arc = BuildCurvedRamp(parent, set, colGeo, launchStart, f, r, yaw, 12.5f, 23f, 30f, concrete, sandstoneRock, glowMagenta, boostSpeed: launchSpeed, upKick: 0f, solidBase: true, trussLegs: true, maxSpeed: launchSpeed + 2.5f);

            BuildNeonHoop(parent, set, EvalJumpArc(arc, launchSpeed, gapDx * .26f), 6.6f, f, glowMagenta, glowWhite, baseY - 2f, speedBonus: 1.5f);
            BuildMidAirSmashGate(parent, set, EvalJumpArc(arc, launchSpeed, gapDx * .50f), f, r, yaw, "FULL SEND FREAKWOOD");
            BuildNeonHoop(parent, set, EvalJumpArc(arc, launchSpeed, gapDx * .74f), 6.8f, f, glowCyan, glowWhite, baseY - 2f, speedBonus: 1.5f);

            SpawnPropPyramid(parent, AtY(c + f * 166f + r * laneD, landY), f, 4, StuntPropKind.Drum);
            SpawnBowlingTriangle(parent, AtY(c + f * 184f + r * laneD, landY), f, 2.0f, 4, StuntPropKind.Cone);

            BuildBankedArcWall(set, colGeo, AtY(c + f * 155f + r * (laneD + 16f), landY), 22f, 9.5f, yaw + 180f, -100f, 38f, sandstoneRock, glowCyan, parent, 26f);
            BuildGuideSign(parent, set, road, s0 - 46f, 1, "HYPER SEND 100M ->", "THREAD BOTH RINGS · DUNE BOWL", glowMagenta);

            RegisterClearBand(road, s0 - 30f, s0 + 220f, laneD, 34f);
            AddShotCam(parent, "55_stunt_mojave_hyper", AtY(c + f * 4f + r * (laneD + 36f), baseY + 13f), EvalJumpArc(arc, launchSpeed, gapDx * .45f));
            FinalizeStuntGeo(parent, set, colGeo, "West_MojaveHyper");
        }

        // West Road — Coastal Hills rhythm wave whoops leading into a coastal kicker.
        static void BuildCoastalWhoops()
        {
            if (!TryFindCleanStretch(W.West, W.Land.CoastalHills, .28f, 165f, -1, 26f, checkSideTerrain: true, out float s0)) return;
            var road = W.West;
            var parent = Group(stuntsRoot, "West Coastal Whoops");
            var set = new GeoSet(2f);
            var colGeo = new Geo(1f);

            var c = road.PointAt(s0); var f = road.Forward(s0); var r = road.Right(s0); float yaw = road.HeadingAt(s0);
            float laneD = -26f;
            float padY = BuildSideApron(road, set, colGeo, s0 - 12f, s0 + 158f, -1, 15f, 36f, roadPatch, edgeMat: stone);

            for (int w = 0; w < 3; w++)
            {
                var wc = AtY(c + f * (14f + w * 18f) + r * laneD, padY);
                BuildSinusoidBump(set, colGeo, wc, f, r, 10.5f, 11f, .95f + w * .18f, roadPatch, glowOrange);
            }
            var kickerStart = AtY(c + f * 68f + r * laneD, padY);
            var lipEst = EstimateRampLip(kickerStart, f, 17f, 29f);
            var landTouch = BuildLandingRamp(parent, set, colGeo, AtY(c + f * 116f + r * laneD, padY), f, r, yaw, 18f, 28f, 3.4f, 20f, roadPatch, concrete, glowOrange, trussLegs: false);
            float gapDx = Vector3.Dot(landTouch - lipEst, f);
            float launchSpeed = CalcJumpSpeed(29f, gapDx, landTouch.y - lipEst.y);

            BuildBoostPad(parent, set, kickerStart - f * 4.5f, f, yaw, 10f, 4.5f, launchSpeed * .92f, 0f, glowOrange);
            var arc = BuildCurvedRamp(parent, set, colGeo, kickerStart, f, r, yaw, 11f, 17f, 29f, concrete, steel, glowOrange, boostSpeed: launchSpeed, upKick: 0f, solidBase: true, trussLegs: false, maxSpeed: launchSpeed + 2.2f);
            BuildNeonHoop(parent, set, EvalJumpArc(arc, launchSpeed, gapDx * .48f), 6.0f, f, glowOrange, glowWhite, padY, speedBonus: 2f);
            SpawnPropPyramid(parent, AtY(c + f * 147f + r * laneD, padY), f, 4, StuntPropKind.Cone);
            BuildGuideSign(parent, set, road, s0 - 40f, -1, "COASTAL WHOOPS ->", "RHYTHM BUMPS TO CLIFF LAUNCH", glowOrange);

            RegisterClearBand(road, s0 - 25f, s0 + 170f, laneD, 24f);
            AddShotCam(parent, "60_stunt_coastal_whoops", AtY(c + f * 52f + r * (laneD - 24f), padY + 9f), EvalJumpArc(arc, launchSpeed, gapDx * .40f));
            FinalizeStuntGeo(parent, set, colGeo, "West_CoastalWhoops");
        }

        // Compact shoulder-side kicker + catch apron + smash stack for quick hits along open highways.
        static void BuildShoulderQuickHit(W.Road road, W.Land land, float prefT, int side, string title, Material neonMat, StuntPropKind propKind)
        {
            if (!TryFindCleanStretch(road, land, prefT, 105f, side, 21f, checkSideTerrain: true, out float s0)) return;
            var parent = Group(stuntsRoot, $"{road.destinationLabel} {title}");
            var set = new GeoSet(2f);
            var colGeo = new Geo(1f);

            var c = road.PointAt(s0); var f = road.Forward(s0); var r = road.Right(s0); float yaw = road.HeadingAt(s0);
            float laneD = side * 20f;
            float padY = BuildSideApron(road, set, colGeo, s0 - 10f, s0 + 100f, side, 13f, 29f, roadPatch, edgeMat: stone);

            var kStart = AtY(c + f * 12f + r * laneD, padY);
            var lipEst = EstimateRampLip(kStart, f, 14f, 27f);
            var landTouch = BuildLandingRamp(parent, set, colGeo, AtY(c + f * 56f + r * laneD, padY), f, r, yaw, 14f, 24f, 2.8f, 18f, roadPatch, concrete, neonMat, trussLegs: false);
            float gapDx = Vector3.Dot(landTouch - lipEst, f);
            float launchSpeed = CalcJumpSpeed(27f, gapDx, landTouch.y - lipEst.y);

            BuildBoostPad(parent, set, kStart - f * 7f, f, yaw, 8.5f, 4.5f, launchSpeed * .92f, 0f, neonMat);
            var arc = BuildCurvedRamp(parent, set, colGeo, kStart, f, r, yaw, 9f, 14f, 27f, roadPatch, steel, neonMat, boostSpeed: launchSpeed, upKick: 0f, solidBase: true, trussLegs: false, maxSpeed: launchSpeed + 2.0f);
            BuildNeonHoop(parent, set, EvalJumpArc(arc, launchSpeed, gapDx * .48f), 5.0f, f, neonMat, glowWhite, padY, speedBonus: 1.5f);
            SpawnBowlingTriangle(parent, AtY(c + f * 84f + r * laneD, padY), f, 1.55f, 4, propKind);
            BuildGuideSign(parent, set, road, s0 - 34f, side, title + " ->", "SHOULDER KICKER", neonMat);

            RegisterClearBand(road, s0 - 20f, s0 + 110f, laneD, 20f);
            FinalizeStuntGeo(parent, set, colGeo, $"{road.destinationLabel}_{title}");
        }

        // Pure smashable cone/drum bowling pullout off the highway shoulder.
        static void BuildSmashPullout(W.Road road, W.Land land, float prefT, int side, string title, StuntPropKind propKind)
        {
            if (!TryFindCleanStretch(road, land, prefT, 75f, side, 19f, checkSideTerrain: true, out float s0)) return;
            var parent = Group(stuntsRoot, $"{road.destinationLabel} {title}");
            var set = new GeoSet(2f);
            var colGeo = new Geo(1f);

            var c = road.PointAt(s0); var f = road.Forward(s0); var r = road.Right(s0); float yaw = road.HeadingAt(s0);
            float laneD = side * 18f;
            float padY = BuildSideApron(road, set, colGeo, s0 - 8f, s0 + 70f, side, 12f, 26f, roadPatch, edgeMat: stone);

            BuildBoostPad(parent, set, AtY(c + f * 8f + r * laneD, padY), f, yaw, 9f, 5f, 34f, 0f, glowOrange);
            SpawnBowlingTriangle(parent, AtY(c + f * 26f + r * laneD, padY), f, 1.7f, 4, propKind);
            SpawnPropPyramid(parent, AtY(c + f * 48f + r * laneD, padY), f, 4, StuntPropKind.Cone);
            BuildGuideSign(parent, set, road, s0 - 30f, side, title + " ->", "SMASH EVERYTHING", glowOrange);

            RegisterClearBand(road, s0 - 18f, s0 + 78f, laneD, 18f);
            FinalizeStuntGeo(parent, set, colGeo, $"{road.destinationLabel}_{title}");
        }

        static Vector3 AtY(Vector3 p, float y) => new Vector3(p.x, y, p.z);

        // ---------------------------------------------------------------- geometric builders

        // Closed thick solid curved kicker with smooth 0 -> endDeg tangent so Wheel/Hull colliders never snag on entry.
        static StuntLaunch BuildCurvedRamp(Transform parent, GeoSet set, Geo colGeo, Vector3 startPos, Vector3 f, Vector3 r, float yaw,
            float width, float arcLen, float endDeg, Material deckMat, Material frameMat, Material neonMat,
            float boostSpeed, float upKick, bool solidBase, bool trussLegs, float maxSpeed = 0f)
        {
            const int segs = 12;
            float endRad = endDeg * Mathf.Deg2Rad;
            float hw = width * .5f;
            float[] px = new float[segs + 1], py = new float[segs + 1], th = new float[segs + 1];
            px[0] = 0f; py[0] = -.05f; th[0] = 0f;
            float ds = arcLen / segs;
            for (int i = 1; i <= segs; i++)
            {
                float uMid = (i - .5f) / segs;
                float uEnd = i / (float)segs;
                float tMid = endRad * Mathf.SmoothStep(0f, 1f, uMid);
                th[i] = endRad * Mathf.SmoothStep(0f, 1f, uEnd);
                px[i] = px[i - 1] + Mathf.Cos(tMid) * ds;
                py[i] = py[i - 1] + Mathf.Sin(tMid) * ds;
            }

            Vector3 Top(int i, float xOff, float yLift = 0f) => startPos + f * px[i] + r * xOff + Vector3.up * (py[i] + yLift);
            float floorY = Mathf.Min(startPos.y - 1.4f, W.GroundHeight((startPos + f * px[segs]).x, (startPos + f * px[segs]).z) - 1.4f);
            Vector3 Bot(int i, float xOff)
            {
                float by = solidBase ? Mathf.Min(py[i] - .55f, floorY - startPos.y) : py[i] - .55f;
                return startPos + f * px[i] + r * xOff + Vector3.up * by;
            }

            for (int i = 0; i < segs; i++)
            {
                Vector3 tl0 = Top(i, -hw), tr0 = Top(i, hw), tl1 = Top(i + 1, -hw), tr1 = Top(i + 1, hw);
                Vector3 bl0 = Bot(i, -hw), br0 = Bot(i, hw), bl1 = Bot(i + 1, -hw), br1 = Bot(i + 1, hw);
                Vector3 tn = Quaternion.AngleAxis(-th[i] * Mathf.Rad2Deg, r) * Vector3.up;

                set[deckMat].Quad(tl0, tl1, tr1, tr0, tn);
                colGeo.Quad(tl0, tl1, tr1, tr0, tn);
                colGeo.Quad(bl0, br0, br1, bl1, Vector3.down);
                set[frameMat].Quad(bl0, bl1, tl1, tl0, -r);
                colGeo.Quad(bl0, bl1, tl1, tl0, -r);
                set[frameMat].Quad(br0, tr0, tr1, br1, r);
                colGeo.Quad(br0, tr0, tr1, br1, r);

                // Dashed center aim line on ramp deck so takeoff trajectory reads clearly.
                if ((i & 1) == 0)
                    set[lineWhite].Quad(Top(i, -.12f, .035f), Top(i + 1, -.12f, .035f), Top(i + 1, .12f, .035f), Top(i, .12f, .035f), tn);

                // Dark iron flange + crisp neon guide kerb rails along both deck edges.
                foreach (int side in new[] { -1, 1 })
                {
                    float ex0 = side * (hw - .20f), ex1 = side * (hw - .02f);
                    set[neonMat].Quad(Top(i, ex0, .14f), Top(i + 1, ex0, .14f), Top(i + 1, ex1, .14f), Top(i, ex1, .14f), tn);
                    float fx0 = side * hw, fx1 = side * (hw + .08f);
                    set[iron].Quad(Top(i, fx0, -.12f), Top(i + 1, fx0, -.12f), Top(i + 1, fx1, .16f), Top(i, fx1, .16f), r * side);
                }
            }
            // Close lip face at takeoff & entry toe.
            set[frameMat].Quad(Bot(segs, -hw), Top(segs, -hw), Top(segs, hw), Bot(segs, hw), f);
            colGeo.Quad(Bot(segs, -hw), Top(segs, -hw), Top(segs, hw), Bot(segs, hw), f);
            colGeo.Quad(Bot(0, -hw), Bot(0, hw), Top(0, hw), Top(0, -hw), -f);

            // Calibrated lip boost trigger right before crest so slow OR fast entries hit the exact ballistic parabola!
            var rampTangent = (Top(segs, 0f) - Top(segs - 3, 0f)).normalized;
            BuildBoostPad(parent, set, Top(segs - 2, 0f, .02f), rampTangent, yaw, width * .85f, 4.4f, boostSpeed, upKick, neonMat, maxSpeed);

            if (trussLegs)
            {
                foreach (int idx in new[] { segs / 2, segs - 1 })
                {
                    float xOut = hw - .6f;
                    float legTopY = startPos.y + py[idx] - .5f;
                    foreach (int side in new[] { -1, 1 })
                    {
                        var foot = Top(idx, side * xOut, 0f);
                        float g = Mathf.Min(W.GroundHeight(foot.x, foot.z), startPos.y) - 1.6f;
                        float h = Mathf.Max(1.2f, legTopY - g);
                        set[frameMat].Box(new Vector3(foot.x, g + h * .5f, foot.z), new Vector3(.65f, h, .75f), yaw);
                    }
                    if (legTopY - floorY > 2.2f)
                    {
                        var l0 = Top(idx, -xOut, -.6f); l0.y = Mathf.Max(floorY + .8f, legTopY - 4f);
                        var r0 = Top(idx, xOut, -.6f); r0.y = l0.y;
                        var l1 = Top(idx, -xOut, -.55f); var r1 = Top(idx, xOut, -.55f);
                        var d1 = r1 - l0; var d2 = l1 - r0;
                        set[frameMat].Box((l0 + r1) * .5f, new Vector3(.18f, .18f, d1.magnitude), Quaternion.LookRotation(d1.normalized), true, true);
                        set[frameMat].Box((r0 + l1) * .5f, new Vector3(.18f, .18f, d2.magnitude), Quaternion.LookRotation(d2.normalized), true, true);
                    }
                }
            }

            return new StuntLaunch
            {
                lipPos = Top(segs, 0f),
                horizFwd = new Vector3(f.x, 0f, f.z).normalized,
                endDeg = endDeg,
            };
        }

        // Wide curved landing catch downslope tapering from startHeight smoothly flat into ground, with neon target chevrons & beacon bollards.
        static Vector3 BuildLandingRamp(Transform parent, GeoSet set, Geo colGeo, Vector3 touchPos, Vector3 f, Vector3 r, float yaw,
            float width, float arcLen, float startHeight, float entryDeg, Material deckMat, Material frameMat, Material neonMat, bool trussLegs)
        {
            const int segs = 12;
            float startRad = entryDeg * Mathf.Deg2Rad;
            float hw = width * .5f;
            float[] px = new float[segs + 1], py = new float[segs + 1], th = new float[segs + 1];
            px[0] = 0f; py[0] = startHeight; th[0] = -startRad;
            float ds = arcLen / segs;
            for (int i = 1; i <= segs; i++)
            {
                float uMid = (i - .5f) / segs;
                float uEnd = i / (float)segs;
                float tMid = -startRad * (1f - Mathf.SmoothStep(0f, 1f, uMid));
                th[i] = -startRad * (1f - Mathf.SmoothStep(0f, 1f, uEnd));
                px[i] = px[i - 1] + Mathf.Cos(tMid) * ds;
                py[i] = Mathf.Max(-.06f, py[i - 1] + Mathf.Sin(tMid) * ds);
            }
            float endY = py[segs];
            for (int i = 0; i <= segs; i++) py[i] = Mathf.Lerp(startHeight, -.05f, Mathf.InverseLerp(startHeight, endY, py[i]));

            Vector3 Top(int i, float xOff, float yLift = 0f) => touchPos + f * px[i] + r * xOff + Vector3.up * (py[i] + yLift);
            Vector3 Bot(int i, float xOff) => touchPos + f * px[i] + r * xOff + Vector3.up * Mathf.Min(py[i] - .55f, -1.6f);

            for (int i = 0; i < segs; i++)
            {
                Vector3 tl0 = Top(i, -hw), tr0 = Top(i, hw), tl1 = Top(i + 1, -hw), tr1 = Top(i + 1, hw);
                Vector3 bl0 = Bot(i, -hw), br0 = Bot(i, hw), bl1 = Bot(i + 1, -hw), br1 = Bot(i + 1, hw);
                Vector3 tn = Quaternion.AngleAxis(-th[i] * Mathf.Rad2Deg, r) * Vector3.up;

                set[deckMat].Quad(tl0, tl1, tr1, tr0, tn);
                colGeo.Quad(tl0, tl1, tr1, tr0, tn);
                colGeo.Quad(bl0, br0, br1, bl1, Vector3.down);
                set[frameMat].Quad(bl0, bl1, tl1, tl0, -r);
                colGeo.Quad(bl0, bl1, tl1, tl0, -r);
                set[frameMat].Quad(br0, tr0, tr1, br1, r);
                colGeo.Quad(br0, tr0, tr1, br1, r);

                if ((i & 1) == 0)
                    set[lineWhite].Quad(Top(i, -.12f, .035f), Top(i + 1, -.12f, .035f), Top(i + 1, .12f, .035f), Top(i, .12f, .035f), tn);

                foreach (int side in new[] { -1, 1 })
                {
                    float ex0 = side * (hw - .22f), ex1 = side * (hw - .02f);
                    set[neonMat].Quad(Top(i, ex0, .14f), Top(i + 1, ex0, .14f), Top(i + 1, ex1, .14f), Top(i, ex1, .14f), tn);
                }
            }
            // Illuminated threshold chevrons & entry corner beacon bollards so landing zones pop from peak altitude.
            foreach (int bi in new[] { 1, 3 })
            {
                Vector3 bCenter = (Top(bi, 0f, .05f) + Top(bi + 1, 0f, .05f)) * .5f;
                Vector3 bTang = (Top(bi + 1, 0f) - Top(bi, 0f)).normalized;
                var bRot = Quaternion.LookRotation(bTang, Vector3.Cross(bTang, r).normalized);
                set[neonMat].Box(bCenter - r * (hw * .30f), new Vector3(hw * .54f, .06f, .44f), bRot * Quaternion.Euler(0f, -24f, 0f), true, true);
                set[neonMat].Box(bCenter + r * (hw * .30f), new Vector3(hw * .54f, .06f, .44f), bRot * Quaternion.Euler(0f, 24f, 0f), true, true);
            }
            foreach (int side in new[] { -1, 1 })
            {
                var postFoot = Top(0, side * (hw - .45f));
                set[iron].Box(postFoot + Vector3.up * .80f, new Vector3(.32f, 1.6f, .32f), yaw);
                set[neonMat].Box(postFoot + Vector3.up * 1.72f, new Vector3(.52f, .36f, .52f), yaw);
            }
            set[neonMat].Box((Top(0, -hw * .9f) + Top(0, hw * .9f)) * .5f + Vector3.up * .06f, new Vector3(width * .90f, .08f, .34f), yaw);

            set[frameMat].Quad(Bot(0, -hw), Bot(0, hw), Top(0, hw), Top(0, -hw), -f);
            colGeo.Quad(Bot(0, -hw), Bot(0, hw), Top(0, hw), Top(0, -hw), -f);
            colGeo.Quad(Bot(segs, -hw), Top(segs, -hw), Top(segs, hw), Bot(segs, hw), f);

            if (trussLegs)
            {
                foreach (int idx in new[] { 1, 4 })
                    foreach (int side in new[] { -1, 1 })
                    {
                        var foot = Top(idx, side * (hw - .8f));
                        float g = Mathf.Min(W.GroundHeight(foot.x, foot.z), touchPos.y) - 1.6f;
                        float h = Mathf.Max(1.2f, foot.y - g - .4f);
                        set[frameMat].Box(new Vector3(foot.x, g + h * .5f, foot.z), new Vector3(.75f, h, .85f), yaw);
                    }
            }
            return Top(2, 0f) + Vector3.up * .25f;
        }

        // Smooth curved banked bowl / quarter-pipe arc wall with radial drift stripes and optional entry boost pad.
        static void BuildBankedArcWall(GeoSet set, Geo colGeo, Vector3 center, float radius, float trackW, float startDeg, float sweepDeg,
            float bankDeg, Material deckMat, Material neonMat, Transform boostParent = null, float entryBoostSpeed = 0f)
        {
            const int nu = 18, nv = 5;
            var grid = new Vector3[nu + 1, nv + 1];
            float yBot = -.06f;
            for (int i = 0; i <= nu; i++)
            {
                float u = i / (float)nu;
                float a = (startDeg + sweepDeg * u) * Mathf.Deg2Rad;
                float bankProfile = Mathf.Sin(u * Mathf.PI);
                float maxTilt = bankDeg * Mathf.Deg2Rad * bankProfile;
                var radial = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                float rIn = radius - trackW * .5f;
                for (int j = 0; j <= nv; j++)
                {
                    float v = j / (float)nv;
                    float arcR = trackW * v;
                    float tilt = maxTilt * v;
                    float dOut = rIn + Mathf.Cos(tilt) * arcR * .92f;
                    float h = yBot + Mathf.Sin(tilt) * arcR * .92f;
                    grid[i, j] = center + radial * dOut + Vector3.up * h;
                }
            }
            for (int i = 0; i < nu; i++)
                for (int j = 0; j < nv; j++)
                {
                    Vector3 a = grid[i, j], b = grid[i + 1, j], c = grid[i + 1, j + 1], d = grid[i, j + 1];
                    var n = Vector3.Cross(b - a, d - a);
                    if (n.y < 0f) n = -n;
                    set[deckMat].Quad(a, b, c, d, n);
                    colGeo.Quad(a, b, c, d, n);
                    // Radial dashed white/yellow racing drift lanes across the curved banking.
                    if ((i & 1) == 0 && (j == 2 || j == 4))
                    {
                        var mid0 = (a + d) * .5f + n.normalized * .03f;
                        var mid1 = (b + c) * .5f + n.normalized * .03f;
                        var sw = (d - a).normalized * .14f;
                        set[j == 4 ? lineYellow : lineWhite].Quad(mid0 - sw, mid1 - sw, mid1 + sw, mid0 + sw, n);
                    }
                }
            for (int i = 0; i < nu; i++)
            {
                Vector3 t0 = grid[i, nv], t1 = grid[i + 1, nv];
                Vector3 b0 = new Vector3(t0.x, center.y - 1.5f, t0.z), b1 = new Vector3(t1.x, center.y - 1.5f, t1.z);
                Vector3 outN = new Vector3(t0.x - center.x, 0f, t0.z - center.z).normalized;
                set[concrete].Quad(b0, b1, t1, t0, outN);
                colGeo.Quad(b0, b1, t1, t0, outN);
                set[iron].Quad(t0, t1, t1 + Vector3.up * .10f, t0 + Vector3.up * .10f, Vector3.up);
                set[neonMat].Quad(t0 + Vector3.up * .10f, t1 + Vector3.up * .10f, t1 + Vector3.up * .28f, t0 + Vector3.up * .28f, Vector3.up);
            }
            if (boostParent != null && entryBoostSpeed > 0f)
            {
                float a0 = startDeg * Mathf.Deg2Rad;
                var radial0 = new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0));
                var tang0 = (new Vector3(Mathf.Cos(a0), 0f, -Mathf.Sin(a0)) * Mathf.Sign(sweepDeg)).normalized;
                var entryPos = center + radial0 * radius - tang0 * 4.5f;
                BuildBoostPad(boostParent, set, entryPos, tang0, YawOf(tang0), trackW * .78f, 4.2f, entryBoostSpeed, 0f, neonMat, entryBoostSpeed + 3f);
            }
        }

        // Smooth sine bump whoops.
        static void BuildSinusoidBump(GeoSet set, Geo colGeo, Vector3 center, Vector3 f, Vector3 r, float width, float length, float height, Material deckMat, Material neonMat)
        {
            const int segs = 10;
            float hw = width * .5f, hl = length * .5f;
            Vector3 At(int i, float xOff, float yOff = 0f)
            {
                float u = i / (float)segs;
                float z = Mathf.Lerp(-hl, hl, u);
                float h = Mathf.Sin(u * Mathf.PI); h *= h * height;
                return center + f * z + r * xOff + Vector3.up * (h + yOff - .04f);
            }
            for (int i = 0; i < segs; i++)
            {
                Vector3 tl0 = At(i, -hw), tr0 = At(i, hw), tl1 = At(i + 1, -hw), tr1 = At(i + 1, hw);
                set[deckMat].Quad(tl0, tl1, tr1, tr0, Vector3.up);
                colGeo.Quad(tl0, tl1, tr1, tr0, Vector3.up);
                foreach (int side in new[] { -1, 1 })
                    set[neonMat].Quad(At(i, side * (hw - .18f), .08f), At(i + 1, side * (hw - .18f), .08f), At(i + 1, side * hw, .08f), At(i, side * hw, .08f), Vector3.up);
            }
        }

        // Emissive chevron trigger pad embedded flush on asphalt or ramp slope with dark iron trim frame.
        static void BuildBoostPad(Transform parent, GeoSet set, Vector3 pos, Vector3 f, float yaw, float width, float length, float boostSpeed, float upKick, Material neonMat, float maxSpeed = 0f)
        {
            var fn = f.normalized;
            var r = new Vector3(fn.z, 0f, -fn.x);
            if (r.sqrMagnitude < .001f) r = Vector3.right;
            r.Normalize();
            var upVec = Vector3.Cross(fn, r).normalized;
            var rot = Quaternion.LookRotation(fn, upVec);
            set[iron].Box(pos - upVec * .01f, new Vector3(width + .42f, .05f, length + .48f), rot, true, true);
            foreach (int s in new[] { -1, 1 })
                set[neonMat].Box(pos + r * (s * (width * .5f + .10f)) + upVec * .03f, new Vector3(.12f, .06f, length + .22f), rot, true, true);
            for (int k = -1; k <= 1; k++)
            {
                var off = fn * (k * length * .26f) + upVec * .05f;
                set[neonMat].Box(pos + off - r * (width * .20f), new Vector3(width * .42f, .06f, .38f), rot * Quaternion.Euler(0f, -26f, 0f), true, true);
                set[neonMat].Box(pos + off + r * (width * .20f), new Vector3(width * .42f, .06f, .38f), rot * Quaternion.Euler(0f, 26f, 0f), true, true);
            }
            var go = new GameObject("Boost pad");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos + upVec * 1.15f, rot);
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(width, 2.5f, length + .6f);
            var boost = go.AddComponent<WorldStuntBoost>();
            boost.boostSpeed = boostSpeed;
            boost.upKick = upKick;
            boost.maxForwardSpeed = maxSpeed;
            boost.pushDirection = fn;
        }

        // Glowing 16-segment neon sky-ring oriented cleanly along flight heading with deep 4.6m trigger & grounded support pylons or overhead hangers.
        static void BuildNeonHoop(Transform parent, GeoSet set, Vector3 center, float radius, Vector3 forward, Material neonMat, Material litMat,
            float floorY, float speedBonus = 4f, bool bankMasts = true, float suspendTopY = float.NaN)
        {
            var f = new Vector3(forward.x, 0f, forward.z).normalized;
            var r = new Vector3(f.z, 0f, -f.x);
            const int sides = 16;
            float innerR = radius, outerR = radius + .55f, halfDepth = .46f;
            var ringGeo = new Geo(1f);

            for (int k = 0; k < sides; k++)
            {
                float a0 = k * (Mathf.PI * 2f / sides), a1 = (k + 1) * (Mathf.PI * 2f / sides);
                Vector3 Pt(float a, float rad, float d) => Vector3.right * (Mathf.Cos(a) * rad) + Vector3.up * (Mathf.Sin(a) * rad) + Vector3.forward * d;
                Vector3 i0f = Pt(a0, innerR, halfDepth), i1f = Pt(a1, innerR, halfDepth), i0b = Pt(a0, innerR, -halfDepth), i1b = Pt(a1, innerR, -halfDepth);
                Vector3 o0f = Pt(a0, outerR, halfDepth), o1f = Pt(a1, outerR, halfDepth), o0b = Pt(a0, outerR, -halfDepth), o1b = Pt(a1, outerR, -halfDepth);
                Vector3 nOut = (Vector3.right * Mathf.Cos((a0 + a1) * .5f) + Vector3.up * Mathf.Sin((a0 + a1) * .5f)).normalized;
                ringGeo.Quad(i0f, i1f, o1f, o0f, Vector3.forward);
                ringGeo.Quad(i0b, o0b, o1b, i1b, Vector3.back);
                ringGeo.Quad(o0b, o0f, o1f, o1b, nOut);
                ringGeo.Quad(i0b, i1b, i1f, i0f, -nOut);
            }

            var ringGo = new GameObject("Stunt sky ring");
            ringGo.transform.SetParent(parent, false);
            ringGo.transform.SetPositionAndRotation(center, Quaternion.LookRotation(f, Vector3.up));
            ringGo.AddComponent<MeshFilter>().sharedMesh = Queue(ringGeo.ToMesh("stunt_ring"), "Stunts", "stunt_ring");
            var mr = ringGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = neonMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            Static(ringGo);

            var trigger = ringGo.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(radius * 1.92f, radius * 1.92f, 4.6f);
            var comp = ringGo.AddComponent<WorldStuntRing>();
            comp.ringRenderer = mr; comp.idleMat = neonMat; comp.litMat = litMat; comp.speedBonus = speedBonus;

            // Grounded support struts down to floor OR overhead hanger struts down from gantry beam.
            float yaw = YawOf(f);
            if (!float.IsNaN(suspendTopY))
            {
                foreach (int s in new[] { -1, 1 })
                {
                    var topPt = center + Vector3.up * radius + r * (s * 1.8f);
                    float h = Mathf.Max(.4f, suspendTopY - topPt.y + .4f);
                    set[steel].Box(topPt + Vector3.up * (h * .5f), new Vector3(.24f, h, .24f), yaw);
                }
            }
            else if (bankMasts && center.y - outerR > floorY)
            {
                foreach (int s in new[] { -1, 1 })
                {
                    var sidePt = center + r * (s * (outerR + .1f));
                    float g = Mathf.Min(floorY, W.GroundHeight(sidePt.x, sidePt.z)) - 1.2f;
                    float h = Mathf.Max(1f, sidePt.y - g);
                    set[steel].Box(new Vector3(sidePt.x, g + h * .5f, sidePt.z), new Vector3(.38f, h, .38f), yaw);
                }
            }
        }

        static void BuildMidAirSmashGate(Transform parent, GeoSet set, Vector3 center, Vector3 f, Vector3 r, float yaw, string label)
        {
            float baseGround = W.GroundHeight(center.x, center.z) - 1.2f;
            foreach (int side in new[] { -1, 1 })
            {
                var p = center + r * (side * 3.2f);
                float h = Mathf.Max(1.5f, center.y - baseGround);
                set[timber].Box(new Vector3(p.x, baseGround + h * .5f, p.z), new Vector3(.28f, h, .28f), yaw);
            }
            var board = SpawnProp(parent, center, yaw, StuntPropKind.SmashBoard);
            SignText(board.transform, label, center - f * .14f, yaw, .105f, new Color(1f, .92f, .52f));
        }

        // Smooth paved off-road apron starting strictly outside validation road probes (d >= roadHalf + 0.5f).
        static float BuildSideApron(W.Road road, GeoSet set, Geo colGeo, float s0, float s1, int side, float minW, float maxW, Material mat, float? forceY = null, Material edgeMat = null)
        {
            const int nS = 8;
            float maxGround = forceY ?? float.MinValue;
            if (!forceY.HasValue)
            {
                for (int i = 0; i <= nS; i++)
                {
                    float s = Mathf.Lerp(s0, s1, i / (float)nS);
                    var pMid = road.PointAt(s) + road.Right(s) * side * ((minW + maxW) * .5f);
                    maxGround = Mathf.Max(maxGround, road.PointAt(s).y + .06f, W.GroundHeight(pMid.x, pMid.z) + .12f);
                }
            }
            float padY = forceY ?? maxGround;
            Material skirtMat = edgeMat ?? kerb;
            for (int i = 0; i < nS; i++)
            {
                float sa = Mathf.Lerp(s0, s1, i / (float)nS);
                float sb = Mathf.Lerp(s0, s1, (i + 1) / (float)nS);
                float innerA = road.WidthAt(sa) * .5f + .55f;
                float innerB = road.WidthAt(sb) * .5f + .55f;
                Vector3 ia = road.PointAt(sa) + road.Right(sa) * (side * innerA); ia.y = road.PointAt(sa).y - .03f;
                Vector3 ib = road.PointAt(sb) + road.Right(sb) * (side * innerB); ib.y = road.PointAt(sb).y - .03f;
                Vector3 ma = road.PointAt(sa) + road.Right(sa) * (side * (innerA + 7f)); ma.y = padY;
                Vector3 mb = road.PointAt(sb) + road.Right(sb) * (side * (innerB + 7f)); mb.y = padY;
                Vector3 oa = road.PointAt(sa) + road.Right(sa) * (side * maxW); oa.y = padY;
                Vector3 ob = road.PointAt(sb) + road.Right(sb) * (side * maxW); ob.y = padY;

                void Strip(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3)
                {
                    if (side < 0) { set[mat].Quad(p0, p3, p2, p1, Vector3.up); colGeo.Quad(p0, p3, p2, p1, Vector3.up); }
                    else { set[mat].Quad(p0, p1, p2, p3, Vector3.up); colGeo.Quad(p0, p1, p2, p3, Vector3.up); }
                }
                Strip(ia, ib, mb, ma);
                Strip(ma, mb, ob, oa);
                // Embankment kerb down into outer terrain so edges never float.
                Vector3 ba = new Vector3(oa.x, Mathf.Min(padY - 1.6f, W.GroundHeight(oa.x, oa.z) - 1.2f), oa.z);
                Vector3 bb = new Vector3(ob.x, Mathf.Min(padY - 1.6f, W.GroundHeight(ob.x, ob.z) - 1.2f), ob.z);
                Vector3 outN = road.Right(sa) * side;
                if (side < 0) set[skirtMat].Quad(ba, oa, ob, bb, outN); else set[skirtMat].Quad(ba, bb, ob, oa, outN);
            }
            return padY;
        }

        // Neon highway stunt guide sign angled cleanly on shoulder outside carriageway.
        static void BuildGuideSign(Transform parent, GeoSet set, W.Road road, float s, int side, string line1, string line2, Material neonMat)
        {
            var foot = road.PointAt(s) + road.Right(s) * side * (road.WidthAt(s) * .5f + 3.4f);
            foot.y = W.GroundHeight(foot.x, foot.z) - .15f;
            float yaw = road.HeadingAt(s) + 180f - side * 14f;
            var f = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward; var r = new Vector3(f.z, 0f, -f.x);
            foreach (int k in new[] { -1, 1 })
            {
                var p = foot + r * k * 1.45f;
                set[concrete].Box(p + Vector3.up * .12f, new Vector3(.38f, .44f, .38f), yaw);
                set[postMetal].Box(p + Vector3.up * 1.8f, new Vector3(.14f, 3.8f, .14f), yaw);
            }
            var boardC = foot + Vector3.up * 3.25f;
            set[iron].Box(boardC - f * .06f, new Vector3(4.1f, 1.85f, .14f), yaw);
            set[signBoard].Box(boardC, new Vector3(3.9f, 1.65f, .14f), yaw);
            set[neonMat].Box(boardC + Vector3.up * .82f - f * .04f, new Vector3(3.96f, .10f, .18f), yaw);
            set[neonMat].Box(boardC - Vector3.up * .82f - f * .04f, new Vector3(3.96f, .10f, .18f), yaw);
            SignText(parent, line1, boardC + Vector3.up * .26f - f * .10f, yaw, .072f, new Color(1f, .92f, .46f));
            SignText(parent, line2, boardC - Vector3.up * .38f - f * .10f, yaw, .046f, Color.white);
        }

        // ---------------------------------------------------------------- smashable prop stacks

        static void BuildStuntPropTemplates()
        {
            // Cone: rubber base + tapered orange cone + white collar band.
            var gConeBlack = new Geo(1f); var gConeOrg = new Geo(1f); var gConeWht = new Geo(1f);
            gConeBlack.Box(Vector3.up * .04f, new Vector3(.56f, .08f, .56f));
            gConeOrg.Lathe(Vector3.up * .08f, new[] { new Vector2(.22f, 0f), new Vector2(.15f, .28f), new Vector2(.09f, .58f), new Vector2(.05f, .86f), new Vector2(0f, .88f) }, 8);
            gConeWht.Lathe(Vector3.up * .46f, new[] { new Vector2(.135f, 0f), new Vector2(.105f, .20f) }, 8, false, false);

            // Hazard Drum: ribbed barrel body + black rim hoops.
            var gDrumOrg = new Geo(1f); var gDrumIron = new Geo(1f);
            gDrumOrg.Cylinder(Vector3.up * .02f, .36f, 1.08f, 10, true, true);
            foreach (float hy in new[] { .04f, .36f, .72f, 1.06f })
                gDrumIron.Lathe(Vector3.up * hy, new[] { new Vector2(.375f, 0f), new Vector2(.375f, .05f) }, 10, false, false);

            // Wooden Crate.
            var gCrateWood = new Geo(1f); var gCrateIron = new Geo(1f);
            gCrateWood.Box(Vector3.up * .55f, new Vector3(1.1f, 1.1f, 1.1f));
            gCrateIron.Box(Vector3.up * 1.09f, new Vector3(1.14f, .06f, 1.14f));
            gCrateIron.Box(Vector3.up * .05f, new Vector3(1.14f, .06f, 1.14f));

            // Golden Hay Bale with twin iron baling straps.
            var gHay = new Geo(1f); var gHayIron = new Geo(1f);
            gHay.Box(Vector3.up * .50f, new Vector3(1.6f, 1.0f, 1.1f));
            foreach (float sx in new[] { -.42f, .42f }) gHayIron.Box(new Vector3(sx, .50f, 0f), new Vector3(.05f, 1.03f, 1.13f));

            // Mid-air Breakaway Stunt Banner.
            var gBoardTrim = new Geo(1f); var gBoardFace = new Geo(1f);
            gBoardTrim.Box(Vector3.zero, new Vector3(4.8f, 2.1f, .16f));
            gBoardFace.Box(Vector3.zero, new Vector3(4.5f, 1.8f, .20f));

            propTemplates = new[]
            {
                Combine("Stunts", "Prop_Cone", new[] { (iron, gConeBlack), (coneOrange, gConeOrg), (signPaint, gConeWht) }),
                Combine("Stunts", "Prop_Drum", new[] { (glowOrange, gDrumOrg), (iron, gDrumIron) }),
                Combine("Stunts", "Prop_Crate", new[] { (timber, gCrateWood), (iron, gCrateIron) }),
                Combine("Stunts", "Prop_HayBale", new[] { (hayBale, gHay), (iron, gHayIron) }),
                Combine("Stunts", "Prop_SmashBoard", new[] { (glowOrange, gBoardTrim), (signBoard, gBoardFace) }),
            };
        }

        static GameObject SpawnProp(Transform parent, Vector3 pos, float yaw, StuntPropKind kind)
        {
            var (mesh, mats) = propTemplates[(int)kind];
            var go = new GameObject("Stunt " + kind);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = mats;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            var sz = propSizes[(int)kind];
            box.size = sz;
            box.center = kind == StuntPropKind.SmashBoard ? Vector3.zero : Vector3.up * (sz.y * .5f);
            go.AddComponent<WorldStuntProp>();
            return go;
        }

        static void SpawnBowlingTriangle(Transform parent, Vector3 frontSpot, Vector3 fwd, float spacing, int rows, StuntPropKind kind)
        {
            var r = new Vector3(fwd.z, 0f, -fwd.x);
            float yaw = YawOf(fwd);
            for (int row = 0; row < rows; row++)
                for (int col = 0; col <= row; col++)
                {
                    var p = frontSpot + fwd * (row * spacing) + r * ((col - row * .5f) * spacing);
                    SpawnProp(parent, p, yaw, kind);
                }
        }

        static void SpawnPropPyramid(Transform parent, Vector3 baseSpot, Vector3 facingFwd, int baseCount, StuntPropKind kind)
        {
            var r = new Vector3(facingFwd.z, 0f, -facingFwd.x);
            float yaw = YawOf(facingFwd);
            var sz = propSizes[(int)kind];
            for (int y = 0; y < baseCount; y++)
                for (int x = 0; x < baseCount - y; x++)
                {
                    var p = baseSpot + r * ((x - (baseCount - y - 1) * .5f) * sz.x * 1.04f) + Vector3.up * (y * sz.y * .98f);
                    SpawnProp(parent, p, yaw, kind);
                }
        }

        static void SpawnPropStack(Transform parent, Vector3 baseSpot, Vector3 f, Vector3 r, int cols, StuntPropKind kind)
        {
            float yaw = YawOf(f);
            var sz = propSizes[(int)kind];
            for (int row = 0; row < 2; row++)
                for (int x = 0; x < cols - row; x++)
                    SpawnProp(parent, baseSpot + r * ((x - (cols - row - 1) * .5f) * sz.x * 1.04f) + Vector3.up * (row * sz.y), yaw, kind);
        }

        // ---------------------------------------------------------------- placement, clearance & emission

        static bool TryFindCleanStretch(W.Road road, W.Land targetLand, float prefT, float spanNeed, int side, float checkD, bool checkSideTerrain, out float startS)
        {
            startS = 0f;
            float a = 0f, b = 0f;
            bool found = false;
            for (int i = 0; i < road.lands.Length; i++)
                if (road.lands[i] == targetLand)
                {
                    a = road.landStarts[i] + 90f;
                    b = (i + 1 < road.lands.Length ? road.landStarts[i + 1] : road.length - W.ApproachLength) - spanNeed - 90f;
                    found = true; break;
                }
            if (!found || b <= a) return false;

            float center = Mathf.Lerp(a, b, prefT);
            float bestScore = float.MaxValue;
            bool any = false;
            for (float s = a; s <= b; s += 25f)
            {
                if (s + spanNeed > road.length - 360f) continue;

                float midS = s + spanNeed * .5f;
                // Keep well clear of bridge valley, billboards & farmsteads/factories on the same side!
                if (Mathf.Abs(midS - road.bridge.s) < road.bridge.span * .5f + 78f) continue;
                if (side == 1 && Mathf.Abs(midS - road.length * .38f) < 90f) continue;
                if (side == -1 && Mathf.Abs(midS - road.length * .71f) < 90f) continue;
                float landMid = (a + b) * .5f;
                bool sameSideSetPiece = (targetLand == W.Land.RailYards && side == 1) || (targetLand == W.Land.Farmland && side == 1) || (targetLand == W.Land.Meadows && side == -1);
                if (sameSideSetPiece && Mathf.Abs(midS - landMid) < 115f) continue;

                float h0 = road.HeadingAt(s), h1 = road.HeadingAt(midS), h2 = road.HeadingAt(s + spanNeed);
                float bend = Mathf.Abs(Mathf.DeltaAngle(h0, h1)) + Mathf.Abs(Mathf.DeltaAngle(h1, h2));
                if (bend > 11.0f) continue;
                float dy = Mathf.Abs(road.PointAt(s + spanNeed).y - road.PointAt(s).y);
                if (dy > 5.0f) continue;
                var p0 = road.PointAt(s + 20f) + road.Right(s + 20f) * (side * checkD);
                float latDiff = Mathf.Abs(W.GroundHeight(p0.x, p0.z) - road.PointAt(s + 20f).y);
                if (checkSideTerrain && latDiff > 2.6f) continue;
                var probe = road.PointAt(midS) + road.Right(midS) * (side * checkD);
                bool busy = false;
                foreach (var kc in keepClear) if ((probe - kc.centre).sqrMagnitude < (kc.radius + 36f) * (kc.radius + 36f)) { busy = true; break; }
                if (busy) continue;

                float score = bend * 12f + latDiff * 4f + Mathf.Abs(s - center) * .04f;
                if (score < bestScore) { bestScore = score; startS = s; any = true; }
            }
            if (!any) log.Add($"WARN stunt stretch skip: {road.name} {targetLand} side={side}");
            return any;
        }

        static void RegisterClearBand(W.Road road, float s0, float s1, float dCentre, float radius)
        {
            for (float s = s0; s <= s1; s += 20f)
                keepClear.Add((road.PointAt(s) + road.Right(s) * dCentre, radius));
        }

        static void AddShotCam(Transform parent, string shotName, Vector3 pos, Vector3 lookTarget, Transform rootOverride = null)
        {
            var go = new GameObject("ShotCam_" + shotName);
            go.transform.SetParent(rootOverride != null ? rootOverride : stuntsRoot, false);
            go.transform.position = pos;
            go.transform.LookAt(lookTarget);
        }

        static void FinalizeStuntGeo(Transform parent, GeoSet set, Geo colGeo, string name)
        {
            Emit(set, parent, name, "Stunts");
            if (!colGeo.Empty)
                MeshCollider(parent, name + " collider", Queue(colGeo.ToMesh(name + "_col"), "Stunts", name + "_col"));
        }
    }
}
#endif
