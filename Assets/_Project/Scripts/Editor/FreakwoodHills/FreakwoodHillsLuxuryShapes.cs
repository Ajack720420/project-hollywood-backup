#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    /// <summary>
    /// High-fidelity procedural geometry generators for existing primitive items in Freakwood Hills:
    /// - Pool Garden Sun Loungers (multi-slat teak frame, reclining ratchet, brass wheels, welted piped cushion, bolster neck pillow, slide-out cocktail tray)
    /// - Cantilever Resort Umbrellas (granite ballast base, winch crank, 8 spreader ribs, 2-tier vented canopy with valance drop flaps)
    /// - Tennis Court Net & Umpire Chair (catenary sag, vinyl headband with eyelets, braided double-mesh top, center tie-down strap & anchor, post winch crank, elevated referee high chair)
    /// - Walk of Fame Benches, Double Lamps & Trash Bins (Beaux-Arts scrolled cast-iron stiles, contoured teak slats, brass donor plaque, fluted double lantern standards, acorn finials, slatted receptacles)
    /// - Chateau Terrace Medici Urns (gadrooned limestone urn, classical scrolled handles, potting soil, blooming hydrangeas, cascading ivy)
    /// - Motor Court Fountain Cascades (scalloped weirs, falling water sheets, concentric ripple rings, brass center spray nozzle)
    /// </summary>
    public static class FreakwoodHillsLuxuryShapes
    {
        // =========================================================================
        // 1. POOL GARDEN SUN LOUNGERS & CANTILEVER RESORT UMBRELLAS
        // =========================================================================

        public static void LuxuryLounger(GeoSet set, Vector3 at, float yaw, Material teak, Material cushion, Material pillow, Material brass, Material metal)
        {
            var r = Quaternion.Euler(0, yaw, 0);
            // Comfortable backrest sunbathing inclination: 35 degrees up from horizontal
            var rBack = r * Quaternion.Euler(-35f, 0, 0);

            // =========================================================================
            // 1. SOLID OILED TEAK WOOD BASE FRAME (COMPLETELY BENEATH THE CUSHION)
            // =========================================================================
            float frameY = 0.15f;
            float frameW = 0.72f;
            float frameL = 2.00f;
            float legH = 0.14f;

            // Side longitudinal teak rails (left and right)
            foreach (int s in new[] { -1, 1 })
            {
                set[teak].Bevel(at + r * new Vector3(s * (frameW * 0.5f - 0.03f), frameY, 0f), 
                    new Vector3(0.06f, 0.06f, frameL), r, 0.012f);
            }

            // Front, rear, and center transverse crossbeams
            set[teak].Bevel(at + r * new Vector3(0f, frameY, -frameL * 0.5f + 0.03f), 
                new Vector3(frameW, 0.06f, 0.06f), r, 0.012f);
            set[teak].Bevel(at + r * new Vector3(0f, frameY, frameL * 0.5f - 0.03f), 
                new Vector3(frameW, 0.06f, 0.06f), r, 0.012f);
            set[teak].Bevel(at + r * new Vector3(0f, frameY, 0.15f), 
                new Vector3(frameW - 0.08f, 0.05f, 0.05f), r, 0.01f);

            // 4 Solid square teak legs with protective brass ferrule boots firmly planted on the ground
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
            {
                float lx = sx * (frameW * 0.5f - 0.045f);
                float lz = sz * (frameL * 0.5f - 0.14f);
                var legPos = at + r * new Vector3(lx, legH * 0.5f, lz);
                set[teak].Bevel(legPos, new Vector3(0.075f, legH, 0.075f), r, 0.01f);
                set[brass].Box(at + r * new Vector3(lx, 0.018f, lz), new Vector3(0.082f, 0.036f, 0.082f), r);
            }

            // Slatted teak mattress support deck (flush inside the frame at y = 0.17m, completely beneath the cushion)
            for (int i = 0; i < 9; i++)
            {
                float zSlat = -0.85f + i * 0.11f;
                set[teak].Bevel(at + r * new Vector3(0f, frameY + 0.02f, zSlat), 
                    new Vector3(frameW - 0.07f, 0.018f, 0.075f), r, 0.005f);
            }

            // Reclining teak backrest support frame (positioned directly BEHIND the backrest cushion)
            Vector3 hingePoint = at + r * new Vector3(0f, frameY, 0.15f);
            float backLen = 0.80f;
            Vector3 backFrameCenter = hingePoint + (rBack * Vector3.forward) * (backLen * 0.5f) + (rBack * Vector3.down) * 0.025f;

            foreach (int s in new[] { -1, 1 })
            {
                var stilePos = backFrameCenter + r * new Vector3(s * (frameW * 0.5f - 0.045f), 0f, 0f);
                set[teak].Bevel(stilePos, new Vector3(0.045f, 0.045f, backLen), rBack, 0.008f);
            }
            var topRailPos = hingePoint + (rBack * Vector3.forward) * (backLen - 0.03f) + (rBack * Vector3.down) * 0.025f;
            set[teak].Bevel(topRailPos, new Vector3(frameW - 0.06f, 0.045f, 0.05f), rBack, 0.008f);

            // Articulated brass stay strut underneath the backrest
            set[brass].Box(at + r * new Vector3(0f, 0.28f, 0.50f), new Vector3(0.24f, 0.02f, 0.02f), r);
            foreach (int s in new[] { -1, 1 })
            {
                set[brass].Box(at + r * new Vector3(s * 0.12f, 0.29f, 0.50f), new Vector3(0.015f, 0.26f, 0.015f), 
                    r * Quaternion.Euler(25f, 0, 0));
            }

            // =========================================================================
            // 2. PLUSH RESORT MATTRESS CUSHIONS (SEAMLESS HINGE, ZERO GAP)
            // =========================================================================
            float cushionW = 0.68f;
            float cushionH = 0.10f;

            // A. Flat Seat Cushion (from z = -0.95m to z = 0.15m, length = 1.10m, centered at z = -0.40m)
            var seatCenter = at + r * new Vector3(0f, frameY + 0.02f + cushionH * 0.5f, -0.40f);
            set[cushion].Bevel(seatCenter, new Vector3(cushionW, cushionH, 1.10f), r, 0.035f);

            // B. Reclining Backrest Cushion (from hinge z = 0.15m extending 0.80m along rBack)
            // Starts precisely at the hinge line so seat and backrest meet seamlessly
            Vector3 cushionHinge = at + r * new Vector3(0f, frameY + 0.02f + cushionH * 0.5f, 0.15f);
            Vector3 backCushionCenter = cushionHinge + (rBack * Vector3.forward) * (backLen * 0.5f);
            set[cushion].Bevel(backCushionCenter, new Vector3(cushionW, cushionH, backLen), rBack, 0.035f);

            // =========================================================================
            // 3. ELEGANT HEADREST BOLSTER PILLOW & RESORT TOWEL (NO VERTICAL GLITCHES!)
            // =========================================================================
            // Horizontal bolster pillow resting snugly on the upper backrest mattress
            Vector3 bolsterCenter = cushionHinge + (rBack * Vector3.forward) * (backLen - 0.14f) + (rBack * Vector3.up) * (cushionH * 0.5f + 0.035f);
            set[pillow].Bevel(bolsterCenter, new Vector3(0.54f, 0.09f, 0.14f), rBack, 0.044f);

            // Bolster attachment straps wrapping around the backrest
            foreach (int s in new[] { -1, 1 })
            {
                set[cushion].Bevel(bolsterCenter + r * new Vector3(s * 0.18f, 0f, 0f), 
                    new Vector3(0.035f, 0.095f, 0.155f), rBack, 0.008f);
                set[brass].Box(bolsterCenter + r * new Vector3(s * 0.18f, 0.05f, 0.015f), 
                    new Vector3(0.042f, 0.016f, 0.012f), rBack);
            }

            // Folded Mediterranean resort pool towel placed neatly at the foot of the lounger
            var towelPos = at + r * new Vector3(0f, frameY + 0.02f + cushionH + 0.016f, -0.72f);
            set[pillow].Bevel(towelPos, new Vector3(0.44f, 0.030f, 0.32f), r, 0.012f);

            // =========================================================================
            // 4. SIDE SLIDE-OUT COCKTAIL BEVERAGE TRAY & GLASS
            // =========================================================================
            var trayPos = at + r * new Vector3(frameW * 0.5f + 0.12f, frameY, -0.05f);
            set[teak].Bevel(trayPos, new Vector3(0.24f, 0.02f, 0.28f), r, 0.006f);
            set[metal].Disc(trayPos + Vector3.up * 0.012f, 0.055f, 16, Vector3.up);
            // Poolside iced beverage tumbler
            set[cushion].Cylinder(trayPos + Vector3.up * 0.013f, 0.032f, 0.085f, 10);
            set[pillow].Cylinder(trayPos + Vector3.up * 0.018f, 0.028f, 0.065f, 8);
        }

        public static void LuxuryUmbrella(GeoSet set, Vector3 at, Material teak, Material fabric, Material metal, Material brass, Material trim)
        {
            // Heavy octagonal bevelled dark granite ballast base
            set[trim].Lathe(at, new[]
            {
                new Vector2(0.38f, 0f), new Vector2(0.38f, 0.035f), new Vector2(0.34f, 0.08f),
                new Vector2(0.085f, 0.08f), new Vector2(0.085f, 0.18f), new Vector2(0.055f, 0.18f)
            }, 8, false, false);

            // Brass tightening wing-bolt collar
            set[brass].Box(at + Vector3.up * 0.14f + Vector3.forward * 0.09f, new Vector3(0.065f, 0.026f, 0.035f));

            // Sturdy vertical teak mast
            set[teak].Cylinder(at + Vector3.up * 0.12f, 0.048f, 2.62f, 10);

            // Cast-bronze winding crank winch housing at height 1.05m
            set[brass].Box(at + Vector3.up * 1.05f + Vector3.forward * 0.055f, new Vector3(0.065f, 0.11f, 0.04f));
            set[brass].Box(at + Vector3.up * 1.05f + Vector3.forward * 0.09f, new Vector3(0.018f, 0.08f, 0.018f), Quaternion.Euler(25f, 0, 0));
            set[teak].Cylinder(at + Vector3.up * 1.08f + Vector3.forward * 0.11f, 0.014f, 0.04f, 8); // wooden knob

            // Tension cable & sliding runner collar hub
            set[metal].Cylinder(at + Vector3.up * 1.1f + Vector3.forward * 0.05f, 0.006f, 0.95f, 6);
            set[teak].Cylinder(at + Vector3.up * 2.05f, 0.065f, 0.08f, 8);

            // Under-canopy 8 radial spreader ribs and strut braces tucked beneath the sloped canopy gore
            for (int i = 0; i < 8; i++)
            {
                float ang = i * Mathf.PI * 0.25f + Mathf.PI * 0.125f;
                var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                // Spreader rib aligned cleanly along the canopy slope from top collar to tip
                var ribStart = at + Vector3.up * 2.48f + dir * 0.06f;
                var ribEnd = at + Vector3.up * 2.11f + dir * 1.56f;
                set[teak].Box((ribStart + ribEnd) * 0.5f, new Vector3(0.025f, 0.026f, Vector3.Distance(ribStart, ribEnd)), Quaternion.LookRotation(ribEnd - ribStart, Vector3.up));
                // Diagonal strut brace from runner hub to rib mid
                var strutStart = at + Vector3.up * 2.06f + dir * 0.06f;
                var strutEnd = (ribStart + ribEnd) * 0.5f;
                set[teak].Box((strutStart + strutEnd) * 0.5f, new Vector3(0.02f, 0.022f, Vector3.Distance(strutStart, strutEnd)), Quaternion.LookRotation(strutEnd - strutStart, Vector3.up));
            }

            // Lower main octagonal canopy gore lathe (sloping gracefully from 2.58m down to 2.14m)
            set[fabric].Lathe(at + Vector3.up * 2.14f, new[]
            {
                new Vector2(1.62f, 0f), new Vector2(1.60f, 0.03f), new Vector2(1.54f, 0.16f),
                new Vector2(0.24f, 0.42f), new Vector2(0.20f, 0.44f)
            }, 8, false, true, twist: Mathf.PI * 0.125f);

            // Scalloped / valance drop flaps along the 8 perimeter edges
            for (int i = 0; i < 8; i++)
            {
                float a0 = i * Mathf.PI * 0.25f + Mathf.PI * 0.125f;
                float a1 = (i + 1) * Mathf.PI * 0.25f + Mathf.PI * 0.125f;
                var p0 = at + Vector3.up * 2.14f + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * 1.62f;
                var p1 = at + Vector3.up * 2.14f + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * 1.62f;
                var mid = (p0 + p1) * 0.5f;
                var d = p1 - p0;
                set[fabric].Box(mid + Vector3.down * 0.045f, new Vector3(0.015f, 0.09f, d.magnitude), Quaternion.LookRotation(d.normalized, Vector3.up));
            }

            // Upper raised wind-vent canopy tier
            set[fabric].Lathe(at + Vector3.up * 2.54f, new[]
            {
                new Vector2(0.55f, 0f), new Vector2(0.52f, 0.03f), new Vector2(0.06f, 0.15f), new Vector2(0f, 0.17f)
            }, 8, false, true, twist: Mathf.PI * 0.125f);

            // Turned brass pinnacle finial spike
            set[brass].Lathe(at + Vector3.up * 2.71f, new[]
            {
                new Vector2(0.04f, 0f), new Vector2(0.05f, 0.04f), new Vector2(0.02f, 0.11f), new Vector2(0f, 0.14f)
            }, 8, false, false);
        }

        // =========================================================================
        // 2. TENNIS COURT NET, CENTER STRAP & REFEREE UMPIRE HIGH CHAIR
        // =========================================================================

        public static void LuxuryTennisNet(GeoSet set, Vector3 center, float hw, Material netMat, Material whiteVinyl, Material darkSteel, Material brassMat)
        {
            float totalSpan = (hw + 0.9f) * 2f;
            float xMin = center.x - (hw + 0.9f);
            float xMax = center.x + (hw + 0.9f);
            float z = center.z;

            // Regulation Posts: height 1.07 m at posts, base plates, cap & pulley
            foreach (float x in new[] { xMin, xMax })
            {
                var postFoot = new Vector3(x, 0, z);
                // Tubular steel post
                set[darkSteel].Cylinder(postFoot, 0.045f, 1.08f, 12);
                // Base mounting flange plate & 4 anchor bolts
                set[darkSteel].Bevel(postFoot + Vector3.up * 0.02f, new Vector3(0.18f, 0.04f, 0.18f), Quaternion.identity, 0.01f);
                foreach (int dx in new[] { -1, 1 }) foreach (int dz in new[] { -1, 1 })
                    set[darkSteel].Box(postFoot + new Vector3(dx * 0.065f, 0.045f, dz * 0.065f), new Vector3(0.02f, 0.02f, 0.02f));
                // Turned post cap
                set[darkSteel].Cylinder(postFoot + Vector3.up * 1.08f, 0.052f, 0.035f, 12);
            }

            // Tension post brass winding mechanism with rotating crank handle on east post
            var winchPos = new Vector3(xMax + 0.045f, 0.85f, z);
            set[brassMat].Box(winchPos, new Vector3(0.04f, 0.08f, 0.06f));
            set[brassMat].Box(winchPos + Vector3.right * 0.04f, new Vector3(0.06f, 0.016f, 0.016f)); // crank spindle
            set[brassMat].Box(winchPos + Vector3.right * 0.07f + Vector3.up * 0.05f, new Vector3(0.016f, 0.11f, 0.016f)); // crank lever
            set[darkSteel].Cylinder(winchPos + Vector3.right * 0.07f + Vector3.up * 0.1f, 0.012f, 0.05f, 8); // handle grip

            // Dead post tie-off cleat hooks on west post
            set[darkSteel].Box(new Vector3(xMin - 0.045f, 0.85f, z), new Vector3(0.03f, 0.06f, 0.03f));

            // Parabolic catenary sag curve: 1.07 m at posts, sloping to 0.914 m at center
            const int segments = 24;
            float segLen = totalSpan / segments;
            for (int i = 0; i < segments; i++)
            {
                float x0 = xMin + i * segLen;
                float x1 = x0 + segLen;
                float xm = (x0 + x1) * 0.5f;

                // Normalized distance from center (-1 at xMin to 1 at xMax)
                float u0 = (x0 - center.x) / (hw + 0.9f);
                float u1 = (x1 - center.x) / (hw + 0.9f);
                float um = (xm - center.x) / (hw + 0.9f);

                float y0 = 0.914f + (1.07f - 0.914f) * (u0 * u0);
                float y1 = 0.914f + (1.07f - 0.914f) * (u1 * u1);
                float ym = 0.914f + (1.07f - 0.914f) * (um * um);

                // Vinyl Top Headband with internal cable
                set[whiteVinyl].Bevel(new Vector3(xm, ym - 0.03f, z), new Vector3(segLen + 0.004f, 0.065f, 0.026f), Quaternion.identity, 0.008f);

                // Eyelet grommets along headband bottom
                set[brassMat].Box(new Vector3(xm, ym - 0.058f, z), new Vector3(0.014f, 0.014f, 0.028f));

                // Braided net mesh body hanging from headband down to 0.02m
                float netH = ym - 0.065f - 0.02f;
                set[netMat].Box(new Vector3(xm, 0.02f + netH * 0.5f, z), new Vector3(segLen, netH, 0.018f));

                // Double-mesh top reinforcement band (upper 7 cm of mesh)
                set[netMat].Box(new Vector3(xm, ym - 0.065f - 0.035f, z), new Vector3(segLen, 0.07f, 0.022f));

                // Bottom black binding tape
                set[darkSteel].Box(new Vector3(xm, 0.025f, z), new Vector3(segLen, 0.018f, 0.022f));
            }

            // Center Tie-Down Strap & Recessed Court Anchor
            set[whiteVinyl].Box(new Vector3(center.x, 0.465f, z), new Vector3(0.055f, 0.914f, 0.028f));
            // Adjustable chrome tension buckle at mid-height
            set[brassMat].Box(new Vector3(center.x, 0.62f, z), new Vector3(0.07f, 0.045f, 0.034f));
            // Recessed circular court anchor plate flush with surface
            set[brassMat].Disc(new Vector3(center.x, 0.021f, z), 0.055f, 16, Vector3.up);
            set[brassMat].Box(new Vector3(center.x, 0.032f, z), new Vector3(0.015f, 0.025f, 0.025f)); // anchor eyelet
        }

        public static void TennisUmpireChair(GeoSet set, Vector3 sideline, Material greenSteel, Material seatFabric, Material wood, Material canopyFabric)
        {
            // Positioned outside tramline facing court
            // A-frame tubular ladder legs
            foreach (int dx in new[] { -1, 1 }) foreach (int dz in new[] { -1, 1 })
            {
                var legBottom = sideline + new Vector3(dx * 0.48f, 0f, dz * 0.44f);
                var legTop = sideline + new Vector3(dx * 0.28f, 1.82f, dz * 0.25f);
                set[greenSteel].Box((legBottom + legTop) * 0.5f, new Vector3(0.035f, 1.85f, 0.035f), Quaternion.LookRotation(legTop - legBottom, Vector3.up));
            }

            // 5 ladder rungs
            for (int r = 1; r <= 5; r++)
            {
                float y = r * 0.32f;
                float spread = Mathf.Lerp(0.48f, 0.28f, y / 1.82f);
                set[greenSteel].Box(sideline + new Vector3(0f, y, -spread), new Vector3(spread * 1.8f, 0.035f, 0.05f));
            }

            // Elevated referee platform at height 1.85m
            set[greenSteel].Bevel(sideline + Vector3.up * 1.85f, new Vector3(0.68f, 0.04f, 0.62f), Quaternion.identity, 0.012f);
            set[wood].Box(sideline + Vector3.up * 1.875f, new Vector3(0.62f, 0.015f, 0.56f)); // non-slip platform floor

            // Molded ergonomic umpire swivel chair at height 2.25m
            var seatPos = sideline + Vector3.up * 2.25f;
            set[greenSteel].Cylinder(sideline + Vector3.up * 1.88f, 0.04f, 0.36f, 8); // pedestal post
            set[seatFabric].Bevel(seatPos, new Vector3(0.48f, 0.08f, 0.46f), Quaternion.identity, 0.025f); // seat cushion
            set[seatFabric].Bevel(seatPos + new Vector3(0f, 0.28f, 0.22f), new Vector3(0.46f, 0.48f, 0.08f), Quaternion.Euler(-8f, 0, 0), 0.025f); // backrest
            foreach (int s in new[] { -1, 1 })
            {
                // Armrests
                set[greenSteel].Box(seatPos + new Vector3(s * 0.24f, 0.18f, 0f), new Vector3(0.035f, 0.22f, 0.4f));
                set[seatFabric].Bevel(seatPos + new Vector3(s * 0.24f, 0.29f, 0f), new Vector3(0.055f, 0.035f, 0.42f), Quaternion.identity, 0.01f);
            }

            // Swing-out wooden scorecard / clipboard writing desk tray
            var trayPos = seatPos + new Vector3(-0.28f, 0.32f, -0.16f);
            set[wood].Bevel(trayPos, new Vector3(0.38f, 0.022f, 0.28f), Quaternion.identity, 0.008f);
            set[greenSteel].Box(trayPos + Vector3.down * 0.025f, new Vector3(0.025f, 0.05f, 0.025f)); // pivot arm
            set[canopyFabric].Box(trayPos + Vector3.up * 0.014f, new Vector3(0.24f, 0.004f, 0.2f)); // paper scorecard

            // Gooseneck microphone stand
            set[greenSteel].Box(seatPos + new Vector3(0.24f, 0.38f, -0.12f), new Vector3(0.014f, 0.16f, 0.014f), Quaternion.Euler(30f, 0, 0));
            set[canopyFabric].Cylinder(seatPos + new Vector3(0.24f, 0.46f, -0.18f), 0.018f, 0.04f, 8); // mic foam head

            // Overhead arched green fabric sun canopy / awning
            set[greenSteel].Box(sideline + new Vector3(-0.3f, 2.7f, 0f), new Vector3(0.03f, 0.85f, 0.03f));
            set[greenSteel].Box(sideline + new Vector3(0.3f, 2.7f, 0f), new Vector3(0.03f, 0.85f, 0.03f));
            set[canopyFabric].Bevel(sideline + Vector3.up * 3.12f, new Vector3(0.88f, 0.06f, 0.82f), Quaternion.identity, 0.03f); // canopy roof
        }

        // =========================================================================
        // 3. WALK OF FAME PROMENADE BENCHES, DOUBLE LAMPS & TRASH RECEPTACLES
        // =========================================================================

        public static void LuxuryBench(GeoSet set, Vector3 bench, int facingSign, Material teak, Material iron, Material brass)
        {
            var r = Quaternion.Euler(0, facingSign > 0 ? 0 : 180f, 0);

            // Beaux-Arts cast-iron end stiles and central support trestle
            foreach (float zOffset in new[] { -0.82f, 0f, 0.82f })
            {
                var stilePos = bench + new Vector3(0f, 0f, zOffset);
                // Scrolled cabriole legs terminating in lion-paw/pad feet
                set[iron].Box(stilePos + new Vector3(0.18f, 0.02f, 0f), new Vector3(0.12f, 0.04f, 0.08f));
                set[iron].Box(stilePos + new Vector3(-0.18f, 0.02f, 0f), new Vector3(0.12f, 0.04f, 0.08f));
                set[iron].Box(stilePos + new Vector3(0.14f, 0.22f, 0f), new Vector3(0.045f, 0.38f, 0.045f), Quaternion.Euler(0, 0, -14f));
                set[iron].Box(stilePos + new Vector3(-0.14f, 0.22f, 0f), new Vector3(0.045f, 0.38f, 0.045f), Quaternion.Euler(0, 0, 14f));
                // Horizontal seat cradle beam
                set[iron].Box(stilePos + new Vector3(0f, 0.41f, 0f), new Vector3(0.48f, 0.045f, 0.05f));
                // Curved armrest with front circular volute scroll
                set[iron].Box(stilePos + new Vector3(facingSign * 0.22f, 0.56f, 0f), new Vector3(0.04f, 0.26f, 0.045f));
                set[iron].Cylinder(stilePos + new Vector3(facingSign * 0.22f, 0.68f, 0f) - Vector3.forward * 0.02f, 0.04f, 0.04f, 10);
                set[iron].Box(stilePos + new Vector3(0f, 0.66f, 0f), new Vector3(0.42f, 0.04f, 0.045f));
                // Arched backrest stile
                set[iron].Box(stilePos + new Vector3(facingSign * -0.22f, 0.65f, 0f), new Vector3(0.045f, 0.48f, 0.045f), Quaternion.Euler(0, 0, facingSign * 15f));
            }

            // 6 contoured oiled teak seat slats (with front bullnose lip)
            for (int k = -2; k <= 3; k++)
            {
                float x = k * 0.085f;
                float y = 0.44f - (k == 3 ? 0.02f : 0f);
                set[teak].Bevel(bench + new Vector3(facingSign * x, y, 0f), new Vector3(0.075f, 0.028f, 1.82f), Quaternion.identity, 0.008f);
            }

            // 5 contoured oiled teak backrest slats with lumbar slope
            for (int k = 0; k < 5; k++)
            {
                float x = facingSign * -(0.21f + k * 0.038f);
                float y = 0.54f + k * 0.088f;
                set[teak].Bevel(bench + new Vector3(x, y, 0f), new Vector3(0.026f, 0.072f, 1.82f), Quaternion.Euler(0, 0, facingSign * 16f), 0.008f);
            }

            // Commemorative polished brass Hollywood donor plaque inset into center slat
            var plaquePos = bench + new Vector3(facingSign * -0.28f, 0.72f, 0f);
            set[brass].Bevel(plaquePos + new Vector3(facingSign * 0.014f, 0f, 0f), new Vector3(0.008f, 0.065f, 0.22f), Quaternion.Euler(0, 0, facingSign * 16f), 0.002f);
        }

        public static void LuxuryDoubleLamp(GeoSet set, Vector3 foot, Material blackPaint, Material goldOrBrass, Material glass, Material glow)
        {
            // Stepped octagonal cast-iron plinth with acanthus leaf mouldings
            set[blackPaint].Lathe(foot, new[]
            {
                new Vector2(0.34f, 0f), new Vector2(0.34f, 0.18f), new Vector2(0.26f, 0.28f),
                new Vector2(0.18f, 0.45f), new Vector2(0.15f, 0.85f), new Vector2(0.13f, 1.25f),
                new Vector2(0.10f, 3.85f), new Vector2(0.14f, 4.05f), new Vector2(0.14f, 4.18f)
            }, 16, false, false);

            // Fluted column flutes (16 vertical flutes around mid-shaft)
            for (int f = 0; f < 16; f++)
            {
                float ang = f * Mathf.PI * 2f / 16f;
                var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                set[blackPaint].Box(foot + dir * 0.125f + Vector3.up * 2.5f, new Vector3(0.015f, 2.4f, 0.015f), Quaternion.LookRotation(dir, Vector3.up));
            }

            // Center boss & Beverly Hills medallion
            set[blackPaint].Bevel(foot + Vector3.up * 4.22f, new Vector3(0.16f, 0.14f, 0.16f), Quaternion.identity, 0.02f);
            set[goldOrBrass].Disc(foot + Vector3.up * 4.22f + Vector3.right * 0.082f, 0.055f, 16, Vector3.right);

            // Beaux-Arts S-curve scrolled bracket crossarms holding the twin lanterns
            foreach (int s in new[] { -1, 1 })
            {
                var armPos = foot + new Vector3(0, 4.38f, s * 0.58f);
                // Heavy scrolled bracket arm
                set[blackPaint].Box(armPos, new Vector3(0.045f, 0.045f, 0.82f), Quaternion.Euler(s * 18f, 0, 0));
                // Decorative scroll volute curls
                set[blackPaint].Cylinder(foot + new Vector3(0, 4.15f, s * 0.42f) - Vector3.right * 0.015f, 0.055f, 0.03f, 12);
                set[blackPaint].Cylinder(foot + new Vector3(0, 4.52f, s * 0.76f) - Vector3.right * 0.015f, 0.045f, 0.03f, 12);
                // Hanging drop finial
                set[goldOrBrass].Lathe(foot + new Vector3(0, 3.98f, s * 0.42f), new[]
                {
                    new Vector2(0.02f, 0f), new Vector2(0.03f, -0.04f), new Vector2(0f, -0.07f)
                }, 8, false, false);

                // Hexagonal Glazed Lantern Head
                var lanternCenter = foot + new Vector3(0, 4.62f, s * 0.88f);
                // Base collar
                set[blackPaint].Lathe(lanternCenter + Vector3.down * 0.22f, new[]
                {
                    new Vector2(0.035f, 0f), new Vector2(0.09f, 0.12f), new Vector2(0.14f, 0.16f)
                }, 6, false, false);
                // Hexagonal corner stiles and glazed panes
                set[blackPaint].Lathe(lanternCenter, new[]
                {
                    new Vector2(0.15f, -0.06f), new Vector2(0.18f, 0.22f), new Vector2(0.19f, 0.26f)
                }, 6, false, false);
                set[glass].Cylinder(lanternCenter + Vector3.up * 0.08f, 0.155f, 0.26f, 6);
                // Glowing interior lamp cluster
                set[glow].Box(lanternCenter + Vector3.up * 0.08f, new Vector3(0.08f, 0.12f, 0.08f));
                // Flared ventilator canopy roof & crowned acorn finial
                set[blackPaint].Lathe(lanternCenter + Vector3.up * 0.26f, new[]
                {
                    new Vector2(0.21f, 0f), new Vector2(0.12f, 0.12f), new Vector2(0.04f, 0.16f), new Vector2(0f, 0.17f)
                }, 6, false, false);
                set[goldOrBrass].Lathe(lanternCenter + Vector3.up * 0.43f, new[]
                {
                    new Vector2(0.025f, 0f), new Vector2(0.04f, 0.05f), new Vector2(0.015f, 0.10f), new Vector2(0f, 0.12f)
                }, 8, false, false); // acorn finial
            }
        }

        public static void LuxuryReceptacle(GeoSet set, Vector3 foot, Material blackPaint, Material goldOrBrass, Material chrome)
        {
            // Vertical slatted cast-aluminum cylinder with weighted base
            set[blackPaint].Lathe(foot, new[]
            {
                new Vector2(0.28f, 0f), new Vector2(0.28f, 0.06f), new Vector2(0.265f, 0.12f),
                new Vector2(0.265f, 0.82f), new Vector2(0.295f, 0.88f), new Vector2(0.275f, 0.94f)
            }, 16, false, false);

            // 16 vertical decorative slats around the receptacle body
            for (int i = 0; i < 16; i++)
            {
                float ang = i * Mathf.PI * 2f / 16f;
                var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                set[blackPaint].Box(foot + dir * 0.272f + Vector3.up * 0.48f, new Vector3(0.018f, 0.65f, 0.022f), Quaternion.LookRotation(dir, Vector3.up));
            }

            // Polished brass mid-band with engraved Beverly Hills emblem plaque
            set[goldOrBrass].Lathe(foot + Vector3.up * 0.48f, new[] { new Vector2(0.274f, 0f), new Vector2(0.278f, 0.065f) }, 16, false, false);
            set[goldOrBrass].Box(foot + Vector3.up * 0.51f + Vector3.forward * 0.282f, new Vector3(0.14f, 0.05f, 0.015f));

            // Spun-metal domed canopy lid with dual spring-loaded stainless push flaps
            set[blackPaint].Lathe(foot + Vector3.up * 0.94f, new[]
            {
                new Vector2(0.29f, 0f), new Vector2(0.28f, 0.08f), new Vector2(0.22f, 0.18f),
                new Vector2(0.08f, 0.22f), new Vector2(0f, 0.23f)
            }, 16, false, false);

            // Dual stainless disposal push flaps on sides
            foreach (int s in new[] { -1, 1 })
                set[chrome].Box(foot + Vector3.up * 0.92f + Vector3.forward * (s * 0.25f), new Vector3(0.18f, 0.11f, 0.018f), Quaternion.Euler(s * 15f, 0, 0));

            // Built-in stainless steel cigarette extinguisher plate on apex
            set[chrome].Disc(foot + Vector3.up * 1.172f, 0.085f, 16, Vector3.up);
            set[blackPaint].Disc(foot + Vector3.up * 1.173f, 0.065f, 12, Vector3.up);
        }

        // =========================================================================
        // 4. CHATEAU TERRACE MEDICI URN PLANTERS
        // =========================================================================

        public static void MediciUrn(GeoSet set, Vector3 foot, float height, Material stoneTrim, Material soil, Material ivyLeaf, Material flowerWhite)
        {
            float s = height;

            // Stepped square plinth base
            set[stoneTrim].Bevel(foot + Vector3.up * 0.04f * s, new Vector3(0.42f, 0.08f, 0.42f) * s, Quaternion.identity, 0.015f * s);
            set[stoneTrim].Bevel(foot + Vector3.up * 0.09f * s, new Vector3(0.36f, 0.04f, 0.36f) * s, Quaternion.identity, 0.01f * s);

            // Fluted gadrooned limestone bowl
            set[stoneTrim].Lathe(foot + Vector3.up * 0.11f * s, new[]
            {
                new Vector2(0.12f, 0f), new Vector2(0.09f, 0.08f), new Vector2(0.08f, 0.14f),
                new Vector2(0.15f, 0.22f), new Vector2(0.26f, 0.35f), new Vector2(0.29f, 0.48f),
                new Vector2(0.25f, 0.62f), new Vector2(0.22f, 0.68f), new Vector2(0.28f, 0.74f),
                new Vector2(0.29f, 0.78f), new Vector2(0.22f, 0.79f)
            }.Select(p => p * s).ToArray(), 16, false, false);

            // 16 gadrooned flutes around the lower bowl
            for (int f = 0; f < 16; f++)
            {
                float ang = f * Mathf.PI * 2f / 16f;
                var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                set[stoneTrim].Box(foot + dir * (0.24f * s) + Vector3.up * (0.52f * s), new Vector3(0.025f, 0.16f, 0.025f) * s, Quaternion.LookRotation(dir, Vector3.up));
            }

            // Twin classical scrolled C-handles arching upward from mid-bowl to rim
            foreach (int side in new[] { -1, 1 })
            {
                var handleCenter = foot + Vector3.right * (side * 0.31f * s) + Vector3.up * (0.64f * s);
                set[stoneTrim].Cylinder(handleCenter - Vector3.forward * (0.02f * s), 0.032f * s, 0.04f * s, 10);
                set[stoneTrim].Box(foot + Vector3.right * (side * 0.28f * s) + Vector3.up * (0.58f * s), new Vector3(0.035f, 0.14f, 0.035f) * s, Quaternion.Euler(0, 0, side * 28f));
                set[stoneTrim].Box(foot + Vector3.right * (side * 0.29f * s) + Vector3.up * (0.72f * s), new Vector3(0.05f, 0.035f, 0.035f) * s);
            }

            // Rich potting compost in bowl
            set[soil].Disc(foot + Vector3.up * (0.76f * s), 0.21f * s, 16, Vector3.up);

            // Blooming white hydrangeas cluster
            for (int k = 0; k < 5; k++)
            {
                float hAng = k * Mathf.PI * 2f / 5f;
                var hDir = new Vector3(Mathf.Cos(hAng), 0, Mathf.Sin(hAng));
                set[flowerWhite].Bevel(foot + hDir * (0.12f * s) + Vector3.up * (0.84f * s), new Vector3(0.18f, 0.12f, 0.18f) * s, Quaternion.identity, 0.04f * s);
            }
            set[flowerWhite].Bevel(foot + Vector3.up * (0.89f * s), new Vector3(0.20f, 0.14f, 0.20f) * s, Quaternion.identity, 0.04f * s);

            // Cascading English ivy foliage tendrils draping over the rim and pedestal
            for (int iv = 0; iv < 6; iv++)
            {
                float ang = iv * Mathf.PI * 2f / 6f + 0.3f;
                var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                set[ivyLeaf].Box(foot + dir * (0.28f * s) + Vector3.up * (0.72f * s), new Vector3(0.09f, 0.14f, 0.08f) * s, Quaternion.Euler(25f, ang * Mathf.Rad2Deg, 0));
                set[ivyLeaf].Box(foot + dir * (0.29f * s) + Vector3.up * (0.58f * s), new Vector3(0.08f, 0.18f, 0.07f) * s, Quaternion.Euler(15f, ang * Mathf.Rad2Deg, 0));
                if (iv % 2 == 0)
                    set[ivyLeaf].Box(foot + dir * (0.26f * s) + Vector3.up * (0.42f * s), new Vector3(0.07f, 0.16f, 0.06f) * s, Quaternion.Euler(10f, ang * Mathf.Rad2Deg, 0));
            }
        }

        // =========================================================================
        // 5. MOTOR COURT FOUNTAIN WATER CASCADES
        // =========================================================================

        public static void FountainCascades(GeoSet set, Vector3 fountainCenter, Material fountainWater, Material goldMat)
        {
            // Scalloped overflow water weirs cascading from tier 3 (y=3.47m) into tier 2 (y=2.12m)
            const int weirs3 = 8;
            for (int w = 0; w < weirs3; w++)
            {
                float ang0 = w * Mathf.PI * 2f / weirs3;
                float ang1 = (w + 0.5f) * Mathf.PI * 2f / weirs3;
                var dir0 = new Vector3(Mathf.Cos(ang0), 0, Mathf.Sin(ang0));
                var dir1 = new Vector3(Mathf.Cos(ang1), 0, Mathf.Sin(ang1));
                var top0 = fountainCenter + dir0 * 1.25f + Vector3.up * 3.47f;
                var top1 = fountainCenter + dir1 * 1.25f + Vector3.up * 3.47f;
                var bot0 = fountainCenter + dir0 * 1.45f + Vector3.up * 2.14f;
                var bot1 = fountainCenter + dir1 * 1.45f + Vector3.up * 2.14f;
                set[fountainWater].Quad(top0, top1, bot1, bot0, (dir0 + dir1).normalized);
            }

            // Scalloped overflow water weirs cascading from tier 2 (y=2.12m) into grand basin (y=0.46m)
            const int weirs2 = 12;
            for (int w = 0; w < weirs2; w++)
            {
                float ang0 = w * Mathf.PI * 2f / weirs2;
                float ang1 = (w + 0.5f) * Mathf.PI * 2f / weirs2;
                var dir0 = new Vector3(Mathf.Cos(ang0), 0, Mathf.Sin(ang0));
                var dir1 = new Vector3(Mathf.Cos(ang1), 0, Mathf.Sin(ang1));
                var top0 = fountainCenter + dir0 * 2.25f + Vector3.up * 2.12f;
                var top1 = fountainCenter + dir1 * 2.25f + Vector3.up * 2.12f;
                var bot0 = fountainCenter + dir0 * 2.55f + Vector3.up * 0.48f;
                var bot1 = fountainCenter + dir1 * 2.55f + Vector3.up * 0.48f;
                set[fountainWater].Quad(top0, top1, bot1, bot0, (dir0 + dir1).normalized);
            }

            // Center submerged brass aerator geyser nozzle at tier 3 apex
            set[goldMat].Cylinder(fountainCenter + Vector3.up * 4.95f, 0.06f, 0.22f, 12);
            for (int j = 0; j < 6; j++)
            {
                float jAng = j * Mathf.PI * 2f / 6f;
                var jDir = new Vector3(Mathf.Cos(jAng), 0, Mathf.Sin(jAng));
                set[fountainWater].Box(fountainCenter + jDir * 0.06f + Vector3.up * 5.25f, new Vector3(0.04f, 0.35f, 0.04f));
            }
        }
    }
}
#endif
