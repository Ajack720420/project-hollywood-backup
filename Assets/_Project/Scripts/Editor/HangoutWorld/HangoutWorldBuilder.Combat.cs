#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Motion;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.Editor.HangoutWorld
{
    /// <summary>
    /// Interactive Target Practice Gun Ranges and Sector Z Zombie Quarantine Swarm Arena built with full 4-channel Flint
    /// PBR materials, sculpted industrial geometry (chamfers, corrugated ribs, trussed canopies, diamond-plate pads, ribbed
    /// hazard barrels), and curated FlintProps GLBs. Keeps 0 extra real Lights and 100% road/Loop probe clearance.
    /// </summary>
    public static partial class HangoutWorldBuilder
    {
        enum TargetShape { Popper, Mover, Spinner, Gong, CrateBreakable, ExplosiveBarrel }

        static (Mesh mesh, Material[] mats)[] targetTemplates;
        static HangoutWorldFlintPbr combatPbr;

        static void CombatPlaygrounds()
        {
            if (!ZombieAssetBuilder.Ready) ZombieAssetBuilder.BuildAssets();
            combatPbr = new HangoutWorldFlintPbr(Mats, log);
            BuildTargetTemplates();

            // 1. North Road (River Flats right outside Uptown): White Party Tactical Range.
            BuildTacticalRange(W.North, W.Land.RiverFlats, .08f, -1,
                "WHITE PARTY TACTICAL RANGE", "PISTOL · SMG · SHOTGUN TARGETS", glowCyan, glowWhite, false, "61_combat_north_range");

            // 2. East Road (Rail Yards industrial yard): Sector Z Zombie Quarantine Swarm Arena.
            BuildZombieQuarantineArena();

            // 3. West Road (Desert Scrub canyon): Mojave Outlaw Long-Range Barrels, Spinners & Gongs.
            BuildTacticalRange(W.West, W.Land.DesertScrub, .55f, -1,
                "MOJAVE OUTLAW GUN RANGE", "SHOOT BARRELS · RING 60M GONGS", glowOrange, glowWhite, true, "63_combat_mojave_range");
        }

        // ---------------------------------------------------------------- shooting ranges

        static void BuildTacticalRange(W.Road road, W.Land land, float prefT, int side, string title, string sub,
            Material neonMat, Material flashMat, bool desertTheme, string shotName)
        {
            if (!TryFindCleanStretch(road, land, prefT, 85f, side, 42f, checkSideTerrain: false, out float s0)) return;
            var parent = Group(combatRoot, $"{road.destinationLabel} {title}");
            parent.gameObject.AddComponent<NetworkObject>();
            var range = parent.gameObject.AddComponent<HangoutTargetRange>();
            range.rangeName = title;

            var set = new GeoSet(2f);
            var colGeo = new Geo(1f);

            float sMid = s0 + 42f;
            float spanHalf = 28f;
            var c = road.PointAt(sMid);
            var rr = road.Right(sMid);
            Vector3 shootDir = (rr * side).normalized;
            Vector3 laneRight = new Vector3(shootDir.z, 0f, -shootDir.x);
            float yaw = YawOf(shootDir);
            float roadHalf = road.WidthAt(sMid) * .5f;
            float padInnerD = roadHalf + 7.5f;
            float padOuterD = roadHalf + 82f;

            var floorMat = desertTheme ? gravel : combatPbr.pbrTarmac;
            var skirtMat = desertTheme ? combatPbr.pbrDesertAdobe : combatPbr.pbrConcreteBunker;
            float padY = BuildFlatCompoundPad(road, set, colGeo, sMid - spanHalf, sMid + spanHalf, side, padInnerD, padOuterD,
                floorMat, skirtMat, neonMat);

            Vector3 lineC = AtY(c + shootDir * (padInnerD + 6.5f), padY);
            var pierMat = desertTheme ? combatPbr.pbrDesertAdobe : combatPbr.pbrBrickMasonry;

            // Ground apron layers: chamfered concrete shooter apron, rubber shooting carpet, concrete parking curb, & steel gutter strips.
            set[combatPbr.pbrConcreteApron].Bevel(lineC - shootDir * .4f + Vector3.up * .03f, new Vector3(29f, .06f, 7.6f), .04f, yaw);
            set[combatPbr.pbrRubberTrap].Box(lineC + shootDir * .15f + Vector3.up * .065f, new Vector3(24.2f, .02f, 2.5f), yaw);
            set[combatPbr.pbrHazardChevron].Box(lineC + shootDir * 1.95f + Vector3.up * .045f, new Vector3(25.2f, .04f, .28f), yaw);
            set[combatPbr.pbrConcreteBunker].Bevel(lineC - shootDir * 4.2f + Vector3.up * .10f, new Vector3(28f, .20f, .55f), .06f, yaw);

            // Firing Bench (chamfered heavy timber top + masonry/brick support knees + carbon-fiber weapon rest mats).
            set[pierMat].Box(lineC + shootDir * 1.4f + Vector3.up * .46f, new Vector3(23.8f, .92f, .86f), yaw);
            set[combatPbr.pbrTimberPlank].Bevel(lineC + shootDir * 1.4f + Vector3.up * .98f, new Vector3(24.4f, .14f, 1.12f), .03f, yaw);
            colGeo.Box(lineC + shootDir * 1.4f + Vector3.up * .54f, new Vector3(24.2f, 1.08f, 1.08f), Quaternion.Euler(0f, yaw, 0f));

            // 5 Individual Shooter Bays (masonry plinths + steel I-posts + knee braces + carbon-fiber acoustic divider booths).
            foreach (float px in new[] { -11.5f, -5.8f, 0f, 5.8f, 11.5f })
            {
                var pBack = lineC - shootDir * 1.9f + laneRight * px;
                var pFront = lineC + shootDir * 1.4f + laneRight * px;
                // Brick/adobe column plinths + beveled concrete caps.
                set[pierMat].Bevel(pBack + Vector3.up * .45f, new Vector3(.64f, .90f, .64f), .05f, yaw);
                set[combatPbr.pbrConcreteApron].Bevel(pBack + Vector3.up * .94f, new Vector3(.72f, .10f, .72f), .03f, yaw);
                // Structural steel upright H-posts & bolted steel footplates.
                set[combatPbr.pbrStructuralSteel].Box(pBack + Vector3.up * 2.40f, new Vector3(.26f, 2.84f, .26f), yaw);
                set[combatPbr.pbrStructuralSteel].Box(pFront + Vector3.up * 2.38f, new Vector3(.22f, 2.74f, .22f), yaw);
                colGeo.Box(pBack + Vector3.up * 1.9f, new Vector3(.66f, 3.8f, .66f), Quaternion.Euler(0f, yaw, 0f));
                // Acoustic shooter booth wing partitions between stations.
                set[combatPbr.pbrCarbonTactical].Box(lineC + shootDir * .45f + laneRight * px + Vector3.up * 1.62f, new Vector3(.10f, 1.24f, 2.25f), yaw);
                set[combatPbr.pbrStructuralSteel].Box(lineC + shootDir * .45f + laneRight * px + Vector3.up * 2.26f, new Vector3(.14f, .08f, 2.32f), yaw);
                // Carbon-fiber weapon rest pad & bench mat centered inside bays.
                if (px < 10f)
                    set[combatPbr.pbrCarbonTactical].Box(lineC + shootDir * 1.4f + laneRight * (px + 2.9f) + Vector3.up * 1.07f, new Vector3(1.8f, .04f, .75f), yaw);
            }

            // Trussed Corrugated Steel Roof Canopy + Gutter Fascia + Recessed Flood Strip Housings.
            set[combatPbr.pbrCorrugatedRoof].Box(lineC - shootDir * .15f + Vector3.up * 3.96f, new Vector3(25.6f, .16f, 5.6f), Quaternion.Euler(-5f, yaw, 0f), true, true);
            set[combatPbr.pbrStructuralSteel].Box(lineC + shootDir * 2.68f + Vector3.up * 3.74f, new Vector3(25.8f, .28f, .24f), yaw);
            set[combatPbr.pbrStructuralSteel].Box(lineC - shootDir * 2.86f + Vector3.up * 4.18f, new Vector3(25.8f, .26f, .24f), yaw);
            set[neonMat].Box(lineC + shootDir * 2.81f + Vector3.up * 3.74f, new Vector3(25.2f, .08f, .06f), yaw);
            // Cross purlins & under-canopy hooded worklight strips (0 extra real Lights).
            for (int rIdx = -2; rIdx <= 2; rIdx++)
                set[combatPbr.pbrStructuralSteel].Box(lineC - shootDir * .15f + laneRight * (rIdx * 5.75f) + Vector3.up * 3.76f, new Vector3(.22f, .24f, 5.2f), Quaternion.Euler(-5f, yaw, 0f), true, true);
            set[combatPbr.pbrStructuralSteel].Box(lineC + shootDir * .9f + Vector3.up * 3.70f, new Vector3(21.4f, .14f, .36f), yaw);
            set[glowWhite].Box(lineC + shootDir * .9f + Vector3.up * 3.62f, new Vector3(21.0f, .04f, .20f), yaw);

            // Illuminated Framed Header Marquee mounted cleanly on trussed steel brackets above rear eave.
            foreach (float sx in new[] { -7.5f, 0f, 7.5f })
                set[combatPbr.pbrStructuralSteel].Box(lineC - shootDir * 2.0f + laneRight * sx + Vector3.up * 4.25f, new Vector3(.22f, .75f, .22f), yaw);
            set[combatPbr.pbrCarbonTactical].Bevel(lineC - shootDir * 2.0f + Vector3.up * 4.78f, new Vector3(17.8f, 1.24f, .26f), .04f, yaw);
            set[combatPbr.pbrHazardChevron].Box(lineC - shootDir * 2.13f + Vector3.up * 4.20f, new Vector3(17.6f, .12f, .06f), yaw);
            set[neonMat].Box(lineC - shootDir * 2.12f + Vector3.up * 5.38f, new Vector3(17.9f, .10f, .12f), yaw);
            SignText(parent, title, lineC - shootDir * 2.16f + Vector3.up * 4.78f, yaw, .085f, new Color(1f, .92f, .52f));

            // Armory Diamond-Plate & Steel-Grate Weapon Pads (2: Pistol, 3: SMG, 4: Shotgun).
            BuildGunPad(parent, set, lineC - shootDir * .85f - laneRight * 7.5f, yaw, HangoutGun.Pistol, glowCyan, "2: PISTOL");
            BuildGunPad(parent, set, lineC - shootDir * .85f, yaw, HangoutGun.Smg, neonMat, "3: SMG");
            BuildGunPad(parent, set, lineC - shootDir * .85f + laneRight * 7.5f, yaw, HangoutGun.Shotgun, glowOrange, "4: SHOTGUN");

            // Yardage Lanes (16M, 30M, 44M, 58M): painted range dividers + concrete yardage curbs + metal grate target trays.
            foreach (float lx in new[] { -12.5f, 0f, 12.5f })
                set[lineWhite].Box(lineC + shootDir * 33f + laneRight * lx + Vector3.up * .025f, new Vector3(.14f, .02f, 60f), yaw);
            foreach (float distM in new[] { 16f, 30f, 44f, 58f })
                set[combatPbr.pbrHazardChevron].Box(lineC + shootDir * (distM - 1.2f) + Vector3.up * .022f, new Vector3(24.5f, .02f, .18f), yaw);

            // 16M Row: Concrete-legged heavy timber target shelf + breakable strapped wooden ammo crates + steel poppers.
            var row16 = lineC + shootDir * 16f;
            foreach (float lx in new[] { -10.5f, -6.5f, -2.5f })
                set[combatPbr.pbrConcreteBunker].Bevel(row16 + laneRight * lx + Vector3.up * .46f, new Vector3(.55f, .92f, .88f), .04f, yaw);
            set[combatPbr.pbrTimberPlank].Bevel(row16 - laneRight * 6.5f + Vector3.up * .99f, new Vector3(9.8f, .16f, 1.08f), .03f, yaw);
            colGeo.Box(row16 - laneRight * 6.5f + Vector3.up * .54f, new Vector3(9.8f, 1.08f, 1.06f), Quaternion.Euler(0f, yaw, 0f));
            for (int i = -2; i <= 2; i++)
                SpawnTarget(parent, row16 - laneRight * (6.5f - i * 1.75f) + Vector3.up * 1.08f, yaw,
                    WorldShootingTarget.TargetKind.Breakable, TargetShape.CrateBreakable, neonMat, flashMat, 16f, 3.2f);
            for (int i = 0; i < 4; i++)
                SpawnTarget(parent, row16 + laneRight * (2.5f + i * 2.8f), yaw,
                    WorldShootingTarget.TargetKind.Popper, TargetShape.Popper, neonMat, flashMat, 16f, 2.5f);

            // 30M Row: Structural steel overhead H-beam trolley tracks with rolling silhouette targets.
            var row30 = lineC + shootDir * 30f;
            foreach (float sideOff in new[] { -6.5f, 6.5f })
            {
                var trackC = row30 + laneRight * sideOff;
                foreach (int ps in new[] { -1, 1 })
                {
                    var foot = trackC + laneRight * (ps * 5.2f);
                    set[combatPbr.pbrConcreteApron].Bevel(foot + Vector3.up * .12f, new Vector3(.62f, .24f, .62f), .04f, yaw);
                    set[combatPbr.pbrStructuralSteel].Box(foot + Vector3.up * 1.50f, new Vector3(.24f, 2.75f, .24f), yaw);
                    set[combatPbr.pbrRustMetal].Box(foot - laneRight * (ps * .35f) + Vector3.up * 2.45f, new Vector3(.75f, .12f, .16f), Quaternion.Euler(0f, yaw, ps * 35f), true, true);
                }
                set[combatPbr.pbrStructuralSteel].Box(trackC + Vector3.up * 2.78f, new Vector3(11.2f, .24f, .28f), yaw);
                set[combatPbr.pbrHazardChevron].Box(trackC + Vector3.up * 2.94f, new Vector3(11.2f, .08f, .30f), yaw);
                var mv = SpawnTarget(parent, trackC + Vector3.up * .2f, yaw,
                    WorldShootingTarget.TargetKind.Mover, TargetShape.Mover, neonMat, flashMat, 30f, 2f);
                mv.moveAxis = Vector3.right; mv.moveRange = 4.2f; mv.moveSpeed = sideOff < 0 ? 2.1f : 2.9f; mv.movePhase = sideOff < 0 ? 0f : 1.7f;
            }

            // 44M Row: Twin Texas Star Spinners on gusseted steel stands + Heavy Armor Steel Poppers.
            var row44 = lineC + shootDir * 44f;
            foreach (float sx in new[] { -8.5f, 8.5f })
            {
                var sc = row44 + laneRight * sx;
                set[combatPbr.pbrConcreteApron].Bevel(sc + Vector3.up * .12f, new Vector3(.85f, .24f, .85f), .04f, yaw);
                set[combatPbr.pbrStructuralSteel].Box(sc + Vector3.up * .95f, new Vector3(.26f, 1.7f, .26f), yaw);
                SpawnTarget(parent, sc + Vector3.up * 1.80f, yaw,
                    WorldShootingTarget.TargetKind.Spinner, TargetShape.Spinner, neonMat, flashMat, 44f, 2f);
            }
            for (int i = -1; i <= 1; i++)
                SpawnTarget(parent, row44 + laneRight * (i * 2.8f), yaw,
                    WorldShootingTarget.TargetKind.Popper, TargetShape.Popper, glowOrange, flashMat, 44f, 3.0f);

            // 58M Row: Blast-scorched barrel pads + Ribbed Explosive Hazard Drums + A-frame Steel Gong Gallows!
            var row58 = lineC + shootDir * 58f;
            foreach (float bx in new[] { -10f, -5.5f, 5.5f, 10f })
            {
                var bp = row58 + laneRight * bx;
                set[combatPbr.pbrScorchedEarth].Cylinder(bp, 1.45f, .03f, 12);
                SpawnTarget(parent, bp, yaw, WorldShootingTarget.TargetKind.ExplosiveBarrel, TargetShape.ExplosiveBarrel,
                    combatPbr.pbrBarrelRed, glowOrange, 58f, 6.5f);
            }
            foreach (float gx in new[] { -2.2f, 2.2f })
            {
                var gc = row58 + laneRight * gx;
                foreach (int ps in new[] { -1, 1 })
                {
                    var legFoot = gc + laneRight * (ps * 1.38f);
                    set[combatPbr.pbrConcreteApron].Bevel(legFoot + Vector3.up * .12f, new Vector3(.48f, .24f, .52f), .04f, yaw);
                    set[combatPbr.pbrTimberPlank].Box(legFoot + Vector3.up * 1.75f, new Vector3(.22f, 3.25f, .22f), yaw);
                }
                set[combatPbr.pbrStructuralSteel].Box(gc + Vector3.up * 3.38f, new Vector3(3.15f, .24f, .28f), yaw);
                set[combatPbr.pbrHazardChevron].Box(gc + Vector3.up * 3.52f, new Vector3(3.15f, .08f, .30f), yaw);
                SpawnTarget(parent, gc + Vector3.up * 2.1f, yaw,
                    WorldShootingTarget.TargetKind.Gong, TargetShape.Gong, glowOrange, flashMat, 58f, 2f);
            }

            // Multi-layered Ballistic Bullet-Trap Berm at 64M (rubber tire traps + steel H-buttresses + overhanging baffle hood + earthen bank).
            var berm = lineC + shootDir * 64.5f;
            set[combatPbr.pbrRubberTrap].Box(berm + Vector3.up * 1.95f, new Vector3(46f, 3.9f, .85f), yaw);
            set[combatPbr.pbrHazardChevron].Box(berm - shootDir * .46f + Vector3.up * .22f, new Vector3(46.2f, .44f, .10f), yaw);
            for (int bi = -3; bi <= 3; bi++)
            {
                var bp = berm + laneRight * (bi * 7.2f);
                set[combatPbr.pbrStructuralSteel].Box(bp - shootDir * .35f + Vector3.up * 2.4f, new Vector3(.36f, 4.8f, .55f), yaw);
                set[pierMat].Bevel(bp + shootDir * .6f + Vector3.up * 2.15f, new Vector3(.95f, 4.3f, 1.4f), .06f, yaw);
            }
            // Angled corrugated steel ricochet deflector canopy on top of bullet trap + rear stone/earth berm slope.
            set[combatPbr.pbrCorrugatedRoof].Box(berm - shootDir * .6f + Vector3.up * 4.45f, new Vector3(47f, .18f, 2.3f), Quaternion.Euler(24f, yaw, 0f), true, true);
            set[desertTheme ? sandstoneRock : stone].Bevel(berm + shootDir * 1.55f + Vector3.up * 2.1f, new Vector3(49f, 4.2f, 2.2f), .25f, yaw);
            colGeo.Box(berm + Vector3.up * 2.5f, new Vector3(48f, 5.2f, 3.0f), Quaternion.Euler(0f, yaw, 0f));

            // Curated Realistic FlintProps along the compound entry & flanking range perimeter (never blocking lanes or road probes).
            BuildRangeFlintProps(parent, lineC, shootDir, laneRight, yaw, padY);

            BuildGuideSign(parent, set, road, s0 - 36f, side, title + " ->", sub, neonMat);
            RegisterOutwardCompoundClear(road, sMid - spanHalf - 16f, sMid + spanHalf + 16f, side, padInnerD, padOuterD + 12f);
            AddShotCam(parent, shotName, lineC - shootDir * 11.2f - laneRight * 11.2f + Vector3.up * 5.6f, row30 + Vector3.up * 1.4f, combatRoot);
            FinalizeCombatGeo(parent, set, colGeo, $"{road.destinationLabel}_{title}");
        }

        static void BuildRangeFlintProps(Transform parent, Vector3 lineC, Vector3 shootDir, Vector3 laneRight, float yaw, float padY)
        {
            // Entry guardrails & wheel stops behind shooter walkway.
            foreach (float gx in new[] { -18f, -13f, 13f, 18f })
                combatPbr.SpawnFlintProp("guardrail-segment", parent, AtY(lineC - shootDir * 4.2f + laneRight * gx, padY), yaw, collide: true);
            foreach (float px in new[] { -9f, 0f, 9f })
                combatPbr.SpawnFlintProp("parking-block-01a", parent, AtY(lineC - shootDir * 4.8f + laneRight * px, padY), yaw, collide: false);
            foreach (float bx in new[] { -13.5f, 13.5f })
                combatPbr.SpawnFlintProp("traffic-bollard", parent, AtY(lineC - shootDir * 3.8f + laneRight * bx, padY), yaw, collide: true);

            // Range flank amenities & industrial safety kit (benches, trash bin, utility cabinet, warning signs, dumpster).
            combatPbr.SpawnFlintProp("street-bench", parent, AtY(lineC - shootDir * 2.2f - laneRight * 15.2f, padY), yaw + 90f, collide: true);
            combatPbr.SpawnFlintProp("street-bench", parent, AtY(lineC - shootDir * 2.2f + laneRight * 15.2f, padY), yaw - 90f, collide: true);
            combatPbr.SpawnFlintProp("trash-can", parent, AtY(lineC - shootDir * 2.4f - laneRight * 17.6f, padY), yaw, collide: true);
            combatPbr.SpawnFlintProp("utility-box", parent, AtY(lineC + shootDir * 1.2f + laneRight * 15.8f, padY), yaw - 90f, collide: true);
            combatPbr.SpawnFlintProp("construction-sign", parent, AtY(lineC - shootDir * 3.0f - laneRight * 20.5f, padY), yaw + 155f, collide: true);
            combatPbr.SpawnFlintProp("sign-private-property", parent, AtY(lineC + shootDir * 3.5f + laneRight * 17.5f, padY), yaw - 180f, collide: false);
            combatPbr.SpawnFlintProp("dumpster", parent, AtY(lineC + shootDir * 8.5f - laneRight * 21.5f, padY), yaw + 90f, collide: true);
            foreach (float sideSign in new[] { -1f, 1f })
            {
                combatPbr.SpawnFlintProp("guardrail-segment", parent, AtY(lineC + shootDir * 24f + laneRight * (sideSign * 24.5f), padY), yaw + 90f, collide: true);
                combatPbr.SpawnFlintProp("guardrail-segment", parent, AtY(lineC + shootDir * 44f + laneRight * (sideSign * 24.5f), padY), yaw + 90f, collide: true);
            }
        }

        // ---------------------------------------------------------------- Sector Z Zombie Containment Arena

        static void BuildZombieQuarantineArena()
        {
            if (!TryFindCleanStretch(W.East, W.Land.RailYards, .12f, 108f, 1, 46f, checkSideTerrain: true, out float s0)) return;
            var road = W.East;
            var parent = Group(combatRoot, "East Sector Z Zombie Arena");
            parent.gameObject.AddComponent<NetworkObject>();
            var arena = parent.gameObject.AddComponent<HangoutZombieArena>();

            var set = new GeoSet(2f);
            var colGeo = new Geo(1f);

            float sMid = s0 + 54f;
            float halfW = 36f;
            var c = road.PointAt(sMid);
            var rr = road.Right(sMid);
            Vector3 inward = rr.normalized;
            Vector3 lateral = new Vector3(inward.z, 0f, -inward.x);
            float yaw = YawOf(inward);
            float roadHalf = road.WidthAt(sMid) * .5f;
            float wallFrontD = roadHalf + 8.5f;
            float padOuterD = wallFrontD + 72f;

            float padY = BuildFlatCompoundPad(road, set, colGeo, sMid - halfW - 4f, sMid + halfW + 4f, 1,
                roadHalf + 4f, padOuterD, combatPbr.pbrTarmac, combatPbr.pbrConcreteBunker, glowBioGreen);

            Vector3 arenaCenter = AtY(c + inward * (wallFrontD + 36f), padY);
            arena.arenaCenter = arenaCenter;
            arena.arenaFloorY = padY;
            arena.arenaRadius = 35f;
            arena.triggerRadius = 42f;

            // Layered Containment Ground Treatment: Concrete gate apron + central drainage metal grates + Toxic Biohazard sumps.
            Vector3 gateC = arenaCenter - inward * 35.5f;
            set[combatPbr.pbrConcreteApron].Bevel(gateC + inward * 2.2f + Vector3.up * .025f, new Vector3(22f, .05f, 14f), .03f, yaw);
            set[combatPbr.pbrMetalGrate].Box(gateC + Vector3.up * .055f, new Vector3(16.2f, .02f, 2.2f), yaw);
            foreach (int sx in new[] { -1, 1 })
            {
                var sumpC = arenaCenter + lateral * (sx * 24.5f) - inward * 18.5f;
                set[combatPbr.pbrRustMetal].Bevel(sumpC + Vector3.up * .04f, new Vector3(6.2f, .08f, 4.4f), .03f, yaw);
                set[combatPbr.pbrToxicSludge].Box(sumpC + Vector3.up * .065f, new Vector3(5.4f, .04f, 3.6f), yaw);
                set[combatPbr.pbrMetalGrate].Box(sumpC + Vector3.up * .088f, new Vector3(1.6f, .02f, 3.6f), yaw);
            }

            // Buttressed Quarantine Bunker Walls with brick bases, graffiti cladding, buttress piers & steel wire outriggers.
            void BuildContainmentWall(Vector3 wStart, Vector3 along, float length, float wallYaw, Vector3 faceInDir)
            {
                Vector3 wMid = wStart + along * (length * .5f);
                // Masonry plinth + bunker concrete panels + hazard sill + upper steel rail mesh bars.
                set[combatPbr.pbrBrickMasonry].Bevel(wMid + Vector3.up * .38f, new Vector3(length, .76f, 1.45f), .05f, wallYaw);
                set[combatPbr.pbrConcreteBunker].Bevel(wMid + Vector3.up * 2.0f, new Vector3(length, 2.52f, 1.10f), .05f, wallYaw);
                set[combatPbr.pbrGraffitiWall].Box(wMid + faceInDir * .57f + Vector3.up * 1.95f, new Vector3(length - .4f, 1.85f, .06f), wallYaw);
                set[combatPbr.pbrStructuralSteel].Box(wMid + Vector3.up * 3.34f, new Vector3(length + .1f, .18f, 1.24f), wallYaw);
                // Top angled steel security outriggers & horizontal barbed/wire fence strands.
                foreach (float hBar in new[] { 3.72f, 4.10f, 4.48f })
                    set[combatPbr.pbrStructuralSteel].Box(wMid + faceInDir * .24f + Vector3.up * hBar, new Vector3(length, .08f, .08f), wallYaw);
                set[glowBioGreen].Box(wMid + Vector3.up * 4.58f, new Vector3(length, .07f, .12f), wallYaw);

                int piers = Mathf.Max(2, Mathf.RoundToInt(length / 11f));
                for (int i = 0; i <= piers; i++)
                {
                    var pp = Vector3.Lerp(wStart, wStart + along * length, i / (float)piers);
                    set[combatPbr.pbrConcreteApron].Bevel(pp + Vector3.up * 1.72f, new Vector3(.92f, 3.44f, 1.62f), .07f, wallYaw);
                    set[combatPbr.pbrStructuralSteel].Box(pp + faceInDir * .15f + Vector3.up * 4.02f, new Vector3(.18f, 1.15f, .62f), Quaternion.LookRotation(faceInDir) * Quaternion.Euler(22f, 0f, 0f), true, true);
                }
                colGeo.Box(wMid + Vector3.up * 2.25f, new Vector3(length, 4.7f, 1.55f), Quaternion.Euler(0f, wallYaw, 0f));
            }

            // Front left & right walls flanking 16m drive-in airlock gate.
            BuildContainmentWall(gateC - lateral * 35.5f, lateral, 26.2f, yaw, inward);
            BuildContainmentWall(gateC + lateral * 9.3f, lateral, 26.2f, yaw, inward);
            // Back wall.
            BuildContainmentWall(arenaCenter + inward * 35.5f - lateral * 35.5f, lateral, 71f, yaw, -inward);
            // Side walls.
            BuildContainmentWall(arenaCenter - lateral * 35.5f - inward * 35.5f, inward, 71f, yaw + 90f, lateral);
            BuildContainmentWall(arenaCenter + lateral * 35.5f - inward * 35.5f, inward, 71f, yaw + 90f, -lateral);

            // Fortified Airlock Checkpoint Gantry Portal (6.2m car-safe clearance, brick/steel piers, corrugated overhang, marquee).
            foreach (int ps in new[] { -1, 1 })
            {
                var p = gateC + lateral * (ps * 9.1f);
                set[combatPbr.pbrBrickMasonry].Bevel(p + Vector3.up * .75f, new Vector3(2.15f, 1.50f, 2.15f), .06f, yaw);
                set[combatPbr.pbrHazardChevron].Box(p - inward * .92f + Vector3.up * .85f, new Vector3(1.85f, .95f, .18f), yaw);
                set[combatPbr.pbrConcreteBunker].Bevel(p + Vector3.up * 4.10f, new Vector3(1.75f, 5.20f, 1.75f), .06f, yaw);
                set[combatPbr.pbrStructuralSteel].Box(p - inward * .90f + Vector3.up * 4.0f, new Vector3(1.25f, 4.4f, .14f), yaw);
                set[glowOrange].Box(p - inward * .98f + Vector3.up * 4.1f, new Vector3(.28f, 2.4f, .06f), yaw);
                colGeo.Box(p + Vector3.up * 3.5f, new Vector3(2.1f, 7.0f, 2.1f), Quaternion.Euler(0f, yaw, 0f));
            }
            var topBeam = gateC + Vector3.up * 6.95f;
            set[combatPbr.pbrStructuralSteel].Box(topBeam, new Vector3(19.6f, 1.60f, 1.55f), yaw);
            set[combatPbr.pbrCorrugatedRoof].Box(topBeam + Vector3.up * .92f, new Vector3(20.2f, .24f, 2.25f), yaw);
            set[combatPbr.pbrHazardChevron].Box(topBeam - inward * .80f - Vector3.up * .62f, new Vector3(17.6f, .22f, .08f), yaw);
            set[combatPbr.pbrCarbonTactical].Bevel(topBeam - inward * .72f + Vector3.up * .08f, new Vector3(16.8f, 1.15f, .24f), .04f, yaw);
            set[glowBioGreen].Box(topBeam - inward * .82f + Vector3.up * .72f, new Vector3(17.0f, .12f, .14f), yaw);
            set[glowBioGreen].Box(topBeam - inward * .82f - Vector3.up * .48f, new Vector3(17.0f, .10f, .14f), yaw);
            SignText(parent, "SECTOR Z  //  ZOMBIE SWARM", topBeam - inward * .87f + Vector3.up * .12f, yaw, .095f, new Color(.55f, 1f, .48f));

            // 4 Open-Frame Steel Lattice Watchtowers (footings, X-bracing, diamond plate deck, corrugated cabin & glass windows).
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                {
                    var tp = arenaCenter + lateral * (sx * 32.8f) + inward * (sz * 32.8f);
                    // 4 steel corner legs + masonry footings
                    foreach (int lx in new[] { -1, 1 })
                        foreach (int lz in new[] { -1, 1 })
                        {
                            var colPos = tp + lateral * (lx * 1.45f) + inward * (lz * 1.45f);
                            set[combatPbr.pbrConcreteApron].Bevel(colPos + Vector3.up * .25f, new Vector3(.62f, .50f, .62f), .04f, yaw);
                            set[combatPbr.pbrStructuralSteel].Box(colPos + Vector3.up * 2.55f, new Vector3(.24f, 4.6f, .24f), yaw);
                        }
                    // Cross-bracing steel ties mid-tower
                    set[combatPbr.pbrRustMetal].Box(tp + Vector3.up * 2.5f, new Vector3(3.15f, .16f, 3.15f), yaw);
                    // Diamond-plate catwalk deck & railing + Corrugated olive guardhouse cabin with tinted glass wrap windows.
                    set[combatPbr.pbrDiamondPlate].Bevel(tp + Vector3.up * 4.88f, new Vector3(4.4f, .24f, 4.4f), .04f, yaw);
                    set[combatPbr.pbrCorrugatedOlive].Box(tp + Vector3.up * 5.65f, new Vector3(3.2f, 1.30f, 3.2f), yaw);
                    set[glass].Box(tp + Vector3.up * 6.65f, new Vector3(3.28f, .78f, 3.28f), yaw);
                    set[combatPbr.pbrCorrugatedRoof].Bevel(tp + Vector3.up * 7.22f, new Vector3(4.1f, .24f, 4.1f), .04f, yaw);
                    set[combatPbr.pbrStructuralSteel].Box(tp + Vector3.up * 6.82f - (tp - arenaCenter).normalized * 2.0f, new Vector3(1.45f, .34f, .40f), Quaternion.LookRotation((arenaCenter - tp).normalized), true, true);
                    set[glowBioGreen].Box(tp + Vector3.up * 6.76f - (tp - arenaCenter).normalized * 2.22f, new Vector3(1.25f, .22f, .08f), Quaternion.LookRotation((arenaCenter - tp).normalized), true, true);
                    colGeo.Box(tp + Vector3.up * 3.5f, new Vector3(3.8f, 7.0f, 3.8f), Quaternion.Euler(0f, yaw, 0f));
                }

            // Armory Weapon Pads & Biohazard Wave Alarm Station cleanly inside entry airlock bay!
            BuildGunPad(parent, set, gateC + inward * 4.5f - lateral * 5.4f, yaw, HangoutGun.Pistol, glowCyan, "2: PISTOL");
            BuildGunPad(parent, set, gateC + inward * 4.5f - lateral * 1.8f, yaw, HangoutGun.Smg, glowBioGreen, "3: SMG");
            BuildGunPad(parent, set, gateC + inward * 4.5f + lateral * 1.8f, yaw, HangoutGun.Shotgun, glowOrange, "4: SHOTGUN");
            BuildWaveAlarmPad(parent, set, gateC + inward * 4.5f + lateral * 5.6f, yaw);

            // 4 Corrugated ISO Shipping Containers (with 10 structural side ribs, frame rails, corner castings, & cargo doors).
            var obsList = new List<Bounds>();
            void AddContainer(Vector3 pos, float cYaw, Material bodyMat)
            {
                var q = Quaternion.Euler(0f, cYaw, 0f);
                var cFwd = q * Vector3.forward;
                var cRight = q * Vector3.right;
                // Ground concrete sleeper blocks + steel perimeter frame rails.
                foreach (float dz in new[] { -3.1f, 3.1f })
                    set[combatPbr.pbrConcreteApron].Bevel(pos + cFwd * dz + Vector3.up * .10f, new Vector3(3.15f, .20f, .65f), .03f, cYaw);
                set[bodyMat].Box(pos + Vector3.up * 1.56f, new Vector3(2.68f, 2.74f, 7.08f), cYaw);
                // 9 corrugated exterior steel wall ribs + top/bottom corner frame rails & corner castings!
                for (int ri = -4; ri <= 4; ri++)
                    set[bodyMat].Box(pos + cFwd * (ri * .74f) + Vector3.up * 1.56f, new Vector3(2.84f, 2.66f, .22f), cYaw);
                set[combatPbr.pbrStructuralSteel].Box(pos + Vector3.up * .24f, new Vector3(2.90f, .16f, 7.28f), cYaw);
                set[combatPbr.pbrStructuralSteel].Box(pos + Vector3.up * 2.94f, new Vector3(2.90f, .18f, 7.28f), cYaw);
                set[combatPbr.pbrHazardChevron].Box(pos + Vector3.up * 2.86f, new Vector3(2.92f, .08f, 7.30f), cYaw);
                // Rear & front cargo door lock bars
                foreach (float dx in new[] { -.45f, .45f })
                    set[combatPbr.pbrRustMetal].Cylinder(pos - cFwd * 3.58f + cRight * dx + Vector3.up * .35f, .04f, 2.4f, 6);
                colGeo.Box(pos + Vector3.up * 1.55f, new Vector3(2.92f, 3.1f, 7.34f), q);
                var rAxis = q * Vector3.right;
                var fAxis = q * Vector3.forward;
                var ext = new Vector3(Mathf.Abs(rAxis.x) * 2.9f + Mathf.Abs(fAxis.x) * 7.3f, 3f,
                    Mathf.Abs(rAxis.z) * 2.9f + Mathf.Abs(fAxis.z) * 7.3f);
                obsList.Add(new Bounds(pos + Vector3.up * 1.5f, ext));
            }
            AddContainer(arenaCenter - lateral * 13f - inward * 6f, yaw + 18f, combatPbr.pbrCorrugatedRed);
            AddContainer(arenaCenter + lateral * 13f - inward * 6f, yaw - 18f, combatPbr.pbrCorrugatedBlue);
            AddContainer(arenaCenter - lateral * 14f + inward * 14f, yaw - 68f, combatPbr.pbrCorrugatedOlive);
            AddContainer(arenaCenter + lateral * 14f + inward * 14f, yaw + 68f, combatPbr.pbrCorrugatedRed);
            arena.obstacleBounds = obsList.ToArray();

            // Strategic Explosive Red Barrels beside shipping containers on blast-scorched pads!
            foreach (var bPos in new[]
            {
                arenaCenter - lateral * 8.5f - inward * 3.5f,
                arenaCenter + lateral * 8.5f - inward * 3.5f,
                arenaCenter,
                arenaCenter + inward * 12f,
            })
            {
                set[combatPbr.pbrScorchedEarth].Cylinder(bPos, 1.55f, .03f, 12);
                SpawnTarget(parent, bPos, yaw, WorldShootingTarget.TargetKind.ExplosiveBarrel, TargetShape.ExplosiveBarrel,
                    combatPbr.pbrBarrelRed, glowOrange, 25f, 7.5f);
            }

            // 6 Fortified Armored Biohazard Breach Gates mounted cleanly onto perimeter walls.
            var spList = new List<Vector3>();
            void AddBreachGate(Vector3 wallPos, float gateYaw, Vector3 spawnInwardDir)
            {
                spList.Add(wallPos + spawnInwardDir * 2.4f);
                set[combatPbr.pbrConcreteBunker].Bevel(wallPos + Vector3.up * 1.65f, new Vector3(4.9f, 3.3f, .65f), .06f, gateYaw);
                set[combatPbr.pbrRustMetal].Box(wallPos + spawnInwardDir * .15f + Vector3.up * 1.38f, new Vector3(4.0f, 2.75f, .44f), gateYaw);
                set[combatPbr.pbrHazardChevron].Box(wallPos + spawnInwardDir * .38f + Vector3.up * 2.84f, new Vector3(4.4f, .24f, .16f), gateYaw);
                set[combatPbr.pbrMetalGrate].Box(wallPos + spawnInwardDir * 1.0f + Vector3.up * .03f, new Vector3(4.2f, .04f, 1.8f), gateYaw);
                set[glowBioGreen].Box(wallPos + spawnInwardDir * .42f + Vector3.up * 2.66f, new Vector3(3.8f, .14f, .10f), gateYaw);
            }
            AddBreachGate(arenaCenter + inward * 34.8f - lateral * 20f, yaw, -inward);
            AddBreachGate(arenaCenter + inward * 34.8f, yaw, -inward);
            AddBreachGate(arenaCenter + inward * 34.8f + lateral * 20f, yaw, -inward);
            AddBreachGate(arenaCenter - lateral * 34.8f + inward * 8f, yaw + 90f, lateral);
            AddBreachGate(arenaCenter + lateral * 34.8f + inward * 8f, yaw + 90f, -lateral);
            AddBreachGate(arenaCenter - lateral * 34.8f - inward * 14f, yaw + 90f, lateral);
            arena.spawnPoints = spList.ToArray();

            // FlintProps Quarantine Yard Dressing (barriers outside gate, industrial generators, welding cart, dumpsters & utility panels).
            BuildArenaFlintProps(parent, gateC, arenaCenter, inward, lateral, yaw, padY);

            // EditMode visual-only preview zombies so Capture renders Mixamo-posed low-poly zombies inside the yard.
            BuildPreviewZombies(parent, arenaCenter - inward * 6f, -inward, padY);

            BuildGuideSign(parent, set, road, s0 - 38f, 1, "SECTOR Z SWARM ->", "ZOMBIE ARENA · KILL WAVES OR DRIVE IN", glowBioGreen);
            RegisterOutwardCompoundClear(road, sMid - halfW - 22f, sMid + halfW + 22f, 1, roadHalf + 4f, padOuterD + 12f);
            AddShotCam(parent, "62_combat_zombie_arena", gateC - inward * 14.5f - lateral * 12.5f + Vector3.up * 8.2f, arenaCenter - inward * 6.0f + Vector3.up * 1.8f, combatRoot);
            AddShotCam(parent, "64_combat_zombie_courtyard", arenaCenter - inward * 18.5f - lateral * 11.5f + Vector3.up * 4.4f, arenaCenter - inward * 4.0f + Vector3.up * 1.3f, combatRoot);
            FinalizeCombatGeo(parent, set, colGeo, "East_SectorZ_ZombieArena");
        }

        static void BuildArenaFlintProps(Transform parent, Vector3 gateC, Vector3 arenaCenter,
            Vector3 inward, Vector3 lateral, float yaw, float padY)
        {
            foreach (float bx in new[] { -14.5f, 14.5f })
            {
                combatPbr.SpawnFlintProp("parking-barrier", parent, AtY(gateC - inward * 2.2f + lateral * bx, padY), yaw, collide: true);
                combatPbr.SpawnFlintProp("traffic-bollard", parent, AtY(gateC - inward * 2.4f + lateral * (bx * .74f), padY), yaw, collide: true);
            }
            combatPbr.SpawnFlintProp("construction-sign", parent, AtY(gateC - inward * 2.8f - lateral * 18.5f, padY), yaw + 160f, collide: true);
            combatPbr.SpawnFlintProp("sign-private-property", parent, AtY(gateC - inward * 1.8f + lateral * 11.8f, padY), yaw - 180f, collide: false);
            combatPbr.SpawnFlintProp("electricity-unit-01a", parent, AtY(gateC + inward * 2.2f + lateral * 12.5f, padY), yaw - 90f, collide: true);
            combatPbr.SpawnFlintProp("utility-box", parent, AtY(gateC + inward * 2.2f - lateral * 12.5f, padY), yaw + 90f, collide: true);
            combatPbr.SpawnFlintProp("dumpster", parent, AtY(arenaCenter - lateral * 32.5f - inward * 23f, padY), yaw + 90f, collide: true);
            combatPbr.SpawnFlintProp("dumpster", parent, AtY(arenaCenter + lateral * 32.5f - inward * 21f, padY), yaw - 90f, collide: true);

            // Hero PolyHaven Modern AAA infrastructure skinned in Flint PBR metal/hazard finishes.
            combatPbr.SpawnFlintProp("portable_generator", parent, AtY(arenaCenter + lateral * 29f + inward * 23f, padY), yaw - 125f,
                targetHeight: 1.45f, collide: true, overrideMat: combatPbr.pbrCorrugatedOlive);
            combatPbr.SpawnFlintProp("portable_welding_cart", parent, AtY(arenaCenter - lateral * 29f + inward * 24f, padY), yaw + 135f,
                targetHeight: 1.25f, collide: true, overrideMat: combatPbr.pbrRustMetal);
        }

        // ---------------------------------------------------------------- helpers

        static void BuildPreviewZombies(Transform arenaRoot, Vector3 center, Vector3 faceDir, float floorY)
        {
            var prefab = Resources.Load<GameObject>("Hangout/ZombieModel");
            var pack = MotionPack.Load("Zombie");
            if (prefab == null) return;
            var preview = new GameObject("BuildPreviewZombies");
            preview.transform.SetParent(arenaRoot, false);

            var specs = new (Vector3 offset, float yawOff, string clip, float t, float sc)[]
            {
                (new Vector3(-5.5f, 0f, -2f), 14f, "zombie_scream", .65f, 1.02f),
                (new Vector3(4.2f, 0f, -4f), -18f, "zombie_walk", 1.15f, 1.0f),
                (new Vector3(0.4f, 0f, 3.5f), 5f, "zombie_run", .28f, 1.26f),
                (new Vector3(-9.5f, 0f, 6.5f), 25f, "zombie_crawl", 1.4f, 1.0f),
                (new Vector3(9.0f, 0f, 7.5f), -28f, "zombie_attack", .62f, 1.0f),
            };
            float baseYaw = YawOf(faceDir);
            foreach (var (off, yOff, clipKey, t, sc) in specs)
            {
                var z = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab);
                if (z == null) z = Object.Instantiate(prefab);
                z.name = "Preview_" + clipKey;
                z.transform.SetParent(preview.transform, false);
                z.transform.SetPositionAndRotation(new Vector3(center.x + off.x, floorY, center.z + off.z), Quaternion.Euler(0f, baseYaw + yOff, 0f));
                z.transform.localScale = Vector3.one * sc;
                foreach (var c in z.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                var bind = pack != null ? MotionRigBinding.Bind(z, pack) : null;
                var clip = pack?.Get(clipKey);
                if (bind != null && clip != null) bind.ApplyClip(clip, t, 1f);
            }
        }

        static void BuildGunPad(Transform parent, GeoSet set, Vector3 pos, float yaw, HangoutGun gun, Material neonMat, string label)
        {
            set[combatPbr.pbrDiamondPlate].Bevel(pos + Vector3.up * .035f, new Vector3(2.8f, .07f, 2.2f), .02f, yaw);
            set[combatPbr.pbrMetalGrate].Box(pos + Vector3.up * .072f, new Vector3(2.15f, .02f, 1.55f), yaw);
            set[neonMat].Box(pos + Vector3.up * .065f, new Vector3(2.42f, .02f, 1.82f), yaw);
            var go = new GameObject("GunRackPad_" + gun);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos + Vector3.up * .9f, Quaternion.Euler(0f, yaw, 0f));
            var bc = go.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(2.8f, 2.0f, 2.4f);
            go.AddComponent<WorldGunRackPad>().gun = gun;
            SignText(parent, label, pos + Vector3.up * .95f, yaw, .042f, Color.white);
        }

        static void BuildWaveAlarmPad(Transform parent, GeoSet set, Vector3 pos, float yaw)
        {
            var fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            var right = new Vector3(fwd.z, 0f, -fwd.x);
            set[combatPbr.pbrDiamondPlate].Bevel(pos + Vector3.up * .045f, new Vector3(3.0f, .09f, 2.4f), .02f, yaw);
            set[combatPbr.pbrHazardChevron].Box(pos + Vector3.up * .085f, new Vector3(2.65f, .02f, 2.05f), yaw);
            set[glowBioGreen].Box(pos + Vector3.up * .096f, new Vector3(2.20f, .02f, 1.60f), yaw);
            // Adjacent industrial siren control stanchion beside pad edge
            var post = pos + right * 1.65f;
            set[combatPbr.pbrStructuralSteel].Cylinder(post, .09f, 1.45f, 8);
            set[combatPbr.pbrHazardChevron].Bevel(post + Vector3.up * 1.48f, new Vector3(.34f, .40f, .34f), .03f, yaw);
            set[glowBioGreen].Cylinder(post + Vector3.up * 1.68f, .10f, .18f, 10);

            var go = new GameObject("WaveAlarmPad");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos + Vector3.up * .9f, Quaternion.Euler(0f, yaw, 0f));
            var bc = go.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(3.0f, 2.0f, 2.5f);
            go.AddComponent<WorldGunRackPad>().startZombieWave = true;
            SignText(parent, "TRIGGER WAVE", pos + Vector3.up * .95f, yaw, .042f, new Color(.55f, 1f, .55f));
        }

        static float BuildFlatCompoundPad(W.Road road, GeoSet set, Geo colGeo, float s0, float s1, int side, float innerD, float outerD,
            Material topMat, Material skirtMat, Material neonEdge)
        {
            const int nS = 8;
            float maxGround = float.MinValue;
            for (int i = 0; i <= nS; i++)
            {
                float s = Mathf.Lerp(s0, s1, i / (float)nS);
                maxGround = Mathf.Max(maxGround, road.PointAt(s).y + .08f);
                for (float d = innerD; d <= outerD; d += 14f)
                {
                    var pt = road.PointAt(s) + road.Right(s) * (side * d);
                    maxGround = Mathf.Max(maxGround, W.GroundHeight(pt.x, pt.z) + .18f);
                }
            }
            float padY = maxGround;
            for (int i = 0; i < nS; i++)
            {
                float sa = Mathf.Lerp(s0, s1, i / (float)nS);
                float sb = Mathf.Lerp(s0, s1, (i + 1) / (float)nS);
                float roadEdgeA = road.WidthAt(sa) * .5f + .55f;
                float roadEdgeB = road.WidthAt(sb) * .5f + .55f;
                Vector3 ia = road.PointAt(sa) + road.Right(sa) * (side * roadEdgeA); ia.y = road.PointAt(sa).y - .03f;
                Vector3 ib = road.PointAt(sb) + road.Right(sb) * (side * roadEdgeB); ib.y = road.PointAt(sb).y - .03f;
                Vector3 ma = road.PointAt(sa) + road.Right(sa) * (side * innerD); ma.y = padY;
                Vector3 mb = road.PointAt(sb) + road.Right(sb) * (side * innerD); mb.y = padY;
                Vector3 oa = road.PointAt(sa) + road.Right(sa) * (side * outerD); oa.y = padY;
                Vector3 ob = road.PointAt(sb) + road.Right(sb) * (side * outerD); ob.y = padY;

                void Strip(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3)
                {
                    if (side < 0) { set[topMat].Quad(p0, p3, p2, p1, Vector3.up); colGeo.Quad(p0, p3, p2, p1, Vector3.up); }
                    else { set[topMat].Quad(p0, p1, p2, p3, Vector3.up); colGeo.Quad(p0, p1, p2, p3, Vector3.up); }
                }
                Strip(ia, ib, mb, ma);
                Strip(ma, mb, ob, oa);

                Vector3 ba = new Vector3(oa.x, Mathf.Min(padY - 1.8f, W.GroundHeight(oa.x, oa.z) - 1.4f), oa.z);
                Vector3 bb = new Vector3(ob.x, Mathf.Min(padY - 1.8f, W.GroundHeight(ob.x, ob.z) - 1.4f), ob.z);
                Vector3 outN = road.Right(sa) * side;
                if (side < 0) set[skirtMat].Quad(ba, oa, ob, bb, outN); else set[skirtMat].Quad(ba, bb, ob, oa, outN);
                set[neonEdge].Quad(oa + Vector3.up * .06f, ob + Vector3.up * .06f, ob + Vector3.up * .18f, oa + Vector3.up * .18f, Vector3.up);
            }
            return padY;
        }

        static void RegisterOutwardCompoundClear(W.Road road, float s0, float s1, int side, float innerD, float outerD)
        {
            for (float s = s0; s <= s1; s += 20f)
                for (float d = innerD; d <= outerD; d += 22f)
                    keepClear.Add((road.PointAt(s) + road.Right(s) * (side * d), 20f));
        }

        static void BuildTargetTemplates()
        {
            // 0: Diamond-Plate & Structural Steel Silhouette Popper (hinge base at local y=0).
            var gPopBase = new Geo(1f); var gPopBody = new Geo(1f); var gPopFace = new Geo(1f);
            gPopBase.Bevel(Vector3.up * .10f, new Vector3(1.02f, .20f, .54f), .03f);
            gPopBody.Bevel(Vector3.up * .82f, new Vector3(.82f, 1.12f, .10f), .02f);
            gPopBody.Bevel(new Vector3(0f, 1.46f, 0f), new Vector3(.36f, .36f, .10f), .03f);
            gPopFace.Box(new Vector3(0f, .92f, -.06f), new Vector3(.56f, .64f, .04f));
            gPopFace.Box(new Vector3(0f, 1.46f, -.06f), new Vector3(.24f, .24f, .04f));

            // 1: Carbon-Fiber & Steel Rail Trolley Mover.
            var gMovFrame = new Geo(1f); var gMovBack = new Geo(1f); var gMovNeon = new Geo(1f);
            gMovFrame.Bevel(Vector3.up * 2.48f, new Vector3(.62f, .22f, .30f), .03f);
            gMovFrame.Box(Vector3.up * 2.15f, new Vector3(.14f, .52f, .14f));
            gMovBack.Bevel(Vector3.up * 1.35f, new Vector3(.96f, 1.48f, .12f), .02f);
            gMovNeon.Box(new Vector3(0f, 1.38f, -.07f), new Vector3(.50f, .58f, .04f));

            // 2: Texas Star 4-Spoke Spinner with diamond-plate paddles.
            var gSpinHub = new Geo(1f); var gSpinPaddles = new Geo(1f); var gSpinPlate = new Geo(1f);
            gSpinHub.Cylinder(new Vector3(0f, 0f, -.12f), .18f, .24f, 10, true, true);
            gSpinHub.Box(Vector3.zero, new Vector3(1.90f, .12f, .10f));
            gSpinHub.Box(Vector3.zero, new Vector3(.12f, 1.90f, .10f));
            foreach (var off in new[] { new Vector3(.94f, 0f, 0f), new Vector3(-.94f, 0f, 0f), new Vector3(0f, .94f, 0f), new Vector3(0f, -.94f, 0f) })
            {
                gSpinPaddles.Bevel(off, new Vector3(.42f, .42f, .10f), .02f);
                gSpinPlate.Box(off + new Vector3(0f, 0f, -.06f), new Vector3(.28f, .28f, .04f));
            }

            // 3: Heavy Suspended Steel Gong on twin chain hangers.
            var gGongChain = new Geo(1f); var gGongSteel = new Geo(1f); var gGongRing = new Geo(1f);
            foreach (float cx in new[] { -.44f, .44f })
                gGongChain.Cylinder(new Vector3(cx, .62f, 0f), .04f, .70f, 6);
            gGongSteel.Bevel(Vector3.zero, new Vector3(1.52f, 1.52f, .14f), .18f);
            gGongRing.Box(new Vector3(0f, 0f, -.08f), new Vector3(.78f, .78f, .04f));

            // 4: Strapped Wooden Supply Crate (Breakable target).
            var gBrkWood = new Geo(1f); var gBrkStrap = new Geo(1f); var gBrkTrim = new Geo(1f);
            gBrkWood.Bevel(Vector3.up * .40f, new Vector3(.78f, .80f, .78f), .03f);
            gBrkStrap.Box(Vector3.up * .12f, new Vector3(.82f, .10f, .82f));
            gBrkStrap.Box(Vector3.up * .68f, new Vector3(.82f, .10f, .82f));
            gBrkTrim.Box(Vector3.up * .82f, new Vector3(.64f, .04f, .64f));

            // 5: Lathe-Revolved 55-Gallon Explosive Hazard Drum (3 rolled steel hoop chimes + filler bung + hazard rim).
            var gBarBody = new Geo(1f); var gBarTrim = new Geo(1f);
            gBarBody.Lathe(Vector3.zero, new[]
            {
                new Vector2(0f, 0f), new Vector2(.42f, 0f), new Vector2(.42f, .05f),
                new Vector2(.40f, .07f), new Vector2(.40f, .37f), new Vector2(.435f, .39f),
                new Vector2(.435f, .43f), new Vector2(.40f, .45f), new Vector2(.40f, .75f),
                new Vector2(.435f, .77f), new Vector2(.435f, .81f), new Vector2(.40f, .83f),
                new Vector2(.40f, 1.12f), new Vector2(.43f, 1.14f), new Vector2(.43f, 1.18f),
                new Vector2(.37f, 1.18f), new Vector2(.37f, 1.14f), new Vector2(0f, 1.14f)
            }, 14, true, false);
            gBarBody.Cylinder(new Vector3(.18f, 1.14f, .12f), .045f, .05f, 8);
            gBarTrim.Lathe(Vector3.up * .55f, new[] { new Vector2(.42f, 0f), new Vector2(.42f, .16f) }, 14, false, false);

            targetTemplates = new[]
            {
                Combine("Combat", "Tgt_Popper", new[] { (combatPbr.pbrDiamondPlate, gPopBase), (combatPbr.pbrStructuralSteel, gPopBody), (glowCyan, gPopFace) }),
                Combine("Combat", "Tgt_Mover", new[] { (combatPbr.pbrStructuralSteel, gMovFrame), (combatPbr.pbrCarbonTactical, gMovBack), (glowOrange, gMovNeon) }),
                Combine("Combat", "Tgt_Spinner", new[] { (combatPbr.pbrRustMetal, gSpinHub), (combatPbr.pbrDiamondPlate, gSpinPaddles), (glowCyan, gSpinPlate) }),
                Combine("Combat", "Tgt_Gong", new[] { (combatPbr.pbrRustMetal, gGongChain), (combatPbr.pbrStructuralSteel, gGongSteel), (glowOrange, gGongRing) }),
                Combine("Combat", "Tgt_Breakable", new[] { (combatPbr.pbrCrateWood, gBrkWood), (combatPbr.pbrStructuralSteel, gBrkStrap), (glowOrange, gBrkTrim) }),
                Combine("Combat", "Tgt_Barrel", new[] { (combatPbr.pbrBarrelRed, gBarBody), (combatPbr.pbrHazardChevron, gBarTrim) }),
            };
        }

        static WorldShootingTarget SpawnTarget(Transform parent, Vector3 pos, float yaw,
            WorldShootingTarget.TargetKind kind, TargetShape shape, Material idleMat, Material hitMat, float distM, float resetSec)
        {
            var (mesh, mats) = targetTemplates[(int)shape];
            var root = new GameObject($"Target_{kind}_{distM:0}m");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            var pivot = new GameObject("Pivot");
            pivot.transform.SetParent(root.transform, false);
            pivot.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = pivot.AddComponent<MeshRenderer>();
            var customMats = (Material[])mats.Clone();
            int plateIdx = kind == WorldShootingTarget.TargetKind.ExplosiveBarrel ? 0 : customMats.Length - 1;
            if (idleMat != null && plateIdx >= 0) customMats[plateIdx] = idleMat;
            mr.sharedMaterials = customMats;

            var bc = pivot.AddComponent<BoxCollider>();
            bc.isTrigger = false;
            switch (shape)
            {
                case TargetShape.Popper: bc.center = Vector3.up * .82f; bc.size = new Vector3(.95f, 1.62f, .35f); break;
                case TargetShape.Mover: bc.center = Vector3.up * 1.38f; bc.size = new Vector3(1.05f, 1.55f, .35f); break;
                case TargetShape.Spinner: bc.center = Vector3.zero; bc.size = new Vector3(2.1f, 2.1f, .35f); break;
                case TargetShape.Gong: bc.center = Vector3.zero; bc.size = new Vector3(1.60f, 1.60f, .35f); break;
                case TargetShape.CrateBreakable: bc.center = Vector3.up * .40f; bc.size = new Vector3(.85f, .88f, .85f); break;
                case TargetShape.ExplosiveBarrel: bc.center = Vector3.up * .59f; bc.size = new Vector3(.92f, 1.20f, .92f); break;
            }

            var tgt = root.AddComponent<WorldShootingTarget>();
            tgt.kind = kind;
            tgt.pivot = pivot.transform;
            tgt.distanceMetres = distM;
            tgt.resetSeconds = resetSec;
            tgt.flashRenderers = new[] { mr };
            tgt.idleMat = idleMat;
            tgt.hitMat = hitMat;
            return tgt;
        }

        static void FinalizeCombatGeo(Transform parent, GeoSet set, Geo colGeo, string name)
        {
            Emit(set, parent, name, "Combat");
            if (!colGeo.Empty)
                MeshCollider(parent, name + " collider", Queue(colGeo.ToMesh(name + "_col"), "Combat", name + "_col"));
        }
    }
}
#endif
