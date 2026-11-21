#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        public const string SubwayRecordings = "Recordings/WhiteParty_SubwayPass_2026-11-11";

        static float SubwaySX(int station, float abs) => station == 0 ? -abs : abs;

        [MenuItem("ProjectHollywood/White Party/Improve subway visuals and verify")]
        public static void ApplySubwayAndVerify()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(SubwayRecordings);

            string before = GameplaySignature();

            ApplyToOpenScene();
            WhitePartyBuilder.RebuildSnowCapsForOpenScene();

            if (before != GameplaySignature())
                throw new InvalidOperationException("Subway polish changed collision or gameplay identity.");

            EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();

            int failures = WhitePartyValidation.Run();
            if (File.Exists(WhitePartyBuilder.Output + "/validation.txt"))
                File.Copy(WhitePartyBuilder.Output + "/validation.txt", SubwayRecordings + "/validation.txt", true);

            if (failures > 0)
                throw new InvalidOperationException("White Party validation failures after subway pass: " + failures);

            OcclusionCullingBake.BakeWhiteParty();
            EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);

            // Capture true BEFORE (unpolished builder objects) and AFTER (polished objects) for all 12 camera shots
            CaptureSubwayBeforeAndAfter();

            var auditLines = SubwayRendererAudit();
            File.WriteAllLines(SubwayRecordings + "/scene-audit.txt", auditLines);
            File.WriteAllLines(SubwayRecordings + "/report.txt", report);

            Debug.Log("[WhitePartySubwayPolish] Complete. Existing subway items improved with 0 failures.");
        }

        static void SubwayFinish()
        {
            // Replace coarse and half-ass existing subway placeholders
            Replace("Entrance sign plate", "Back entrance sign", "Back entrance tube", "Fare line bars", "Emergency phone light", "Signs and trim", "Meltwater", "Back entrance lamp posts", "Back entrance globes");

            // Disable old primitive station name and directional TextMesh renderers belonging to the subway
            foreach (var r in sources)
            {
                if (r == null || !r.name.StartsWith("Sign text:", StringComparison.Ordinal)) continue;
                string path = ScenePath(r.transform);
                if (path.StartsWith("06 The D train", StringComparison.Ordinal) ||
                    r.name.Contains("BABY OIL AV") || r.name.Contains("PARTY PL") ||
                    r.name.Contains("LAST STOP") || r.name.Contains("D  TO"))
                {
                    r.enabled = false;
                }
            }

            // Improve what is already there:
            SubwayPortals();              // Improves existing Entrance sign plates, Back entrance signs & Back entrance tubes
            SubwayStairwells();           // Improves existing Stairs with anti-slip tread nosings and wall handrails
            SubwayWallAndSignage();       // Improves existing Signs and trim with authentic glazed ceramic mosaic station tablets
            SubwayFareLineAndGates();     // Improves existing Fare line bars and Emergency gate leaf with authentic steel barrier & panic hardware
            SubwayEmergencyPhone();       // Improves existing Emergency phone light by giving it an authentic ETMB telephone station
            SubwayMeltwater();            // Improves existing Meltwater quads with authentic organic puddles, wet stains and footstep trails
            SubwayFootbridgeStructure();  // Improves existing Footbridge with inclined channel stringers, plate girders and cross-frames
            SubwayColumnPlinths();        // Improves existing Platform Columns with protective cast-iron boot shoes and capital brackets
            SubwaySignalTrippers();       // Improves existing Wayside Signals with authentic trackside automatic train stop trippers

            report.Add("Subway: improved existing entrance signs into cast-iron MTA portal hoods with orange D bullets; added tread nosings and wall handrails to existing stairs; upgraded wall nameplates into glazed ceramic mosaic tablets with terracotta frames and green frieze bands; improved fare line barriers and emergency gates with panic push bars and closer arms; replaced the emergency phone light blob with an authentic yellow ETMB telephone station; replaced rectangular meltwater quads with organic puddles, damp stains and commuter footstep runoff trails; fitted the footbridge with inclined C-channel stair stringers, heavy plate girders and diagonal cross-bracing; grounded platform columns with cast-iron boot plinths and anchor bolts; fitted wayside block signals with trackside automatic train stop trippers; and upgraded back entrance lamp posts and globes into turned cast-iron MTA globe fixtures.");
        }

        // =========================================================================
        // 1. Existing Subway Entrance Signs & Street Luminaires
        // Replaces: "Entrance sign plate", "Back entrance sign", "Back entrance tube"
        // =========================================================================
        static void SubwayPortals()
        {
            var iron = new PropMesh();
            var bulletOrange = new PropMesh();
            var bulletWhite = new PropMesh();
            var bronzeTrim = new PropMesh();
            var panelBlack = new PropMesh();
            var lampGlass = new PropMesh();
            var lampHousing = new PropMesh();
            var backGlobes = new PropMesh();

            float top = L.SidewalkTop;

            // --- 4 Corner Stair Entrance Signs (replacing "Entrance sign plate") ---
            for (int station = 0; station < 2; station++)
            {
                string stationName = L.StationNames[station];
                for (int sideIndex = 0; sideIndex < 2; sideIndex++)
                {
                    int side = sideIndex == 0 ? 1 : -1;
                    float openX = SubwaySX(station, 18.88f);
                    float raX = SubwaySX(station, L.StairTop + 0.05f);
                    float zc = side * (L.StairZ0 + L.StairZ1) * 0.5f;
                    float width = L.StairZ1 - L.StairZ0; // 1.9m
                    Vector3 facingNormal = Vector3.right * (station == 0 ? -1f : 1f);
                    Quaternion rot = Quaternion.LookRotation(facingNormal);

                    Vector3 signCenter = V(openX, top + 1.42f, zc);

                    // Cast-iron portal header beam spanning the stair mouth
                    iron.SoftBox(signCenter, V(0.14f, 0.46f, width + 0.28f), 0.025f);
                    // Molded top hood canopy with subtle drip lip
                    iron.SoftBox(signCenter + Vector3.up * 0.25f, V(0.22f, 0.06f, width + 0.36f), 0.018f);
                    // Scrolled decorative corner bracket gussets connecting the header beam to the railing posts
                    foreach (int end in new[] { -1, 1 })
                    {
                        Vector3 bracketBase = signCenter + V(0, -0.23f, end * (width * 0.5f + 0.06f));
                        iron.Rod(bracketBase, bracketBase - Vector3.up * 0.35f, 0.028f, 0.028f, 8);
                        iron.Ring(bracketBase - Vector3.up * 0.18f, Vector3.right, 0.09f, 0.012f, 16, 5);
                    }

                    // Turned post finials and bronze collar trim over railing posts
                    foreach (float zPost in new[] { side * L.StairZ0, side * L.StairZ1 })
                    {
                        Vector3 postTop = V(raX, top + 2.18f, zPost);
                        iron.Lathe(postTop, new[] { P(0.065f, 0), P(0.085f, 0.06f), P(0.045f, 0.12f), P(0.075f, 0.18f), P(0, 0.18f) }, 14);
                        bronzeTrim.Ring(postTop + Vector3.up * 0.14f, Vector3.up, 0.078f, 0.008f, 16, 4);
                    }

                    // Orange "D" route bullet medallion disc
                    Vector3 bulletPos = signCenter + facingNormal * 0.075f + V(0, 0, -side * (width * 0.5f - 0.28f));
                    bulletOrange.Lathe(bulletPos, new[] { P(0, 0), P(0.14f, 0), P(0.145f, 0.015f), P(0, 0.015f) }, 24, rot * Quaternion.Euler(0, 90, 0));
                    bronzeTrim.Ring(bulletPos + facingNormal * 0.016f, facingNormal, 0.144f, 0.01f, 24, 6);
                    // Embossed white "D" glyph in center of orange bullet
                    bulletWhite.SoftBox(bulletPos + facingNormal * 0.018f - V(0, 0, side * 0.035f), V(0.006f, 0.17f, 0.035f), 0.003f, rot);
                    bulletWhite.Ring(bulletPos + facingNormal * 0.018f + V(0, 0, side * 0.015f), facingNormal, 0.065f, 0.015f, 18, 4);

                    // High-contrast black enamel station information plate
                    Vector3 platePos = signCenter + facingNormal * 0.072f + V(0, 0, side * 0.22f);
                    panelBlack.SoftBox(platePos, V(0.012f, 0.38f, width - 0.58f), 0.01f, rot);

                    // Transit lettering
                    Sign("SUBWAY  \u00B7  D", platePos + facingNormal * 0.012f + Vector3.up * 0.11f, facingNormal, 0.0105f, Color.white);
                    Sign(stationName, platePos + facingNormal * 0.012f - Vector3.up * 0.02f, facingNormal, 0.016f, new Color(1f, 0.88f, 0.45f));
                    Sign("24 HOUR ENTRANCE", platePos + facingNormal * 0.012f - Vector3.up * 0.12f, facingNormal, 0.0075f, new Color(0.85f, 0.85f, 0.85f));
                }
            }

            // --- 3 Back Entrance Street Portals (replacing "Back entrance sign" & "Back entrance tube") ---
            foreach (var (station, side) in L.BackEntrances)
            {
                float cx = SubwaySX(station, L.BridgeX);
                float zStreet = side * L.StreetFront;
                float width = 2.1f;
                Vector3 streetNormal = Vector3.forward * -side;
                Quaternion rot = Quaternion.LookRotation(streetNormal);

                Vector3 signCenter = V(cx, top + 1.4f, zStreet);

                // Entrance hood header frame
                iron.SoftBox(signCenter, V(width + 0.24f, 0.44f, 0.14f), 0.022f);
                iron.SoftBox(signCenter + Vector3.up * 0.24f, V(width + 0.32f, 0.07f, 0.22f), 0.015f);

                // Corner bracket supports
                foreach (int end in new[] { -1, 1 })
                {
                    Vector3 bAt = signCenter + V(end * (width * 0.5f + 0.05f), -0.22f, 0);
                    iron.Rod(bAt, bAt - Vector3.up * 0.32f, 0.026f, 0.026f, 8);
                    iron.Ring(bAt - Vector3.up * 0.16f, Vector3.forward, 0.085f, 0.01f, 16, 4);
                }

                // Orange "D" bullet disc
                Vector3 bulletPos = signCenter + streetNormal * 0.075f + V(-width * 0.5f + 0.3f, 0, 0);
                bulletOrange.Lathe(bulletPos, new[] { P(0, 0), P(0.135f, 0), P(0.14f, 0.014f), P(0, 0.014f) }, 24, rot * Quaternion.Euler(0, 90, 0));
                bronzeTrim.Ring(bulletPos + streetNormal * 0.015f, streetNormal, 0.138f, 0.009f, 24, 6);
                bulletWhite.SoftBox(bulletPos + streetNormal * 0.017f - Vector3.right * 0.03f, V(0.035f, 0.16f, 0.006f), 0.003f, rot);
                bulletWhite.Ring(bulletPos + streetNormal * 0.017f + Vector3.right * 0.015f, streetNormal, 0.06f, 0.014f, 18, 4);

                // Back entrance enamel plate
                Vector3 platePos = signCenter + streetNormal * 0.072f + Vector3.right * 0.22f;
                panelBlack.SoftBox(platePos, V(width - 0.62f, 0.36f, 0.012f), 0.01f, rot);

                Sign("D  " + L.StationNames[station], platePos + streetNormal * 0.012f + Vector3.up * 0.06f, streetNormal, 0.014f, Color.white);
                Sign("STREET EXIT & ENTRANCE", platePos + streetNormal * 0.012f - Vector3.up * 0.08f, streetNormal, 0.008f, new Color(0.9f, 0.85f, 0.6f));

                // Weather-tight fluorescent luminaire replacing the primitive Back entrance tube
                Vector3 tubePos = V(cx, L.DeckY - 0.08f, side * (L.StationWall + 0.45f));
                lampHousing.SoftBox(tubePos + Vector3.up * 0.03f, V(0.24f, 0.08f, 1.05f), 0.018f);
                lampGlass.SoftBox(tubePos - Vector3.up * 0.02f, V(0.18f, 0.05f, 0.96f), 0.014f);
                // Protective wire cage ribs
                for (int rib = 0; rib < 7; rib++)
                {
                    float zRib = tubePos.z - 0.42f + rib * 0.14f;
                    iron.Tube(new[] { V(cx - 0.11f, tubePos.y, zRib), V(cx - 0.11f, tubePos.y - 0.055f, zRib), V(cx + 0.11f, tubePos.y - 0.055f, zRib), V(cx + 0.11f, tubePos.y, zRib) },
                        new[] { 0.005f, 0.006f, 0.006f, 0.005f }, 6);
                }

                // Turned cast-iron MTA globe lampposts with stepped pedestal and glowing milk-glass green globes
                foreach (float xPost in new[] { cx - width * 0.5f - 0.1f, cx + width * 0.5f + 0.1f })
                {
                    Vector3 postPos = V(xPost, top, zStreet);
                    iron.Lathe(postPos, new[] { P(0, 0), P(0.105f, 0), P(0.105f, 0.12f), P(0.06f, 0.22f), P(0.045f, 2.18f), P(0.14f, 2.23f), P(0.145f, 2.27f) }, 18);
                    bronzeTrim.Ring(postPos + Vector3.up * 2.38f, Vector3.up, 0.196f, 0.009f, 24, 5);
                    backGlobes.Ellipsoid(postPos + Vector3.up * 2.42f, Vector3.one * 0.2f, 12, 24);
                }
            }

            Emit("SW_Subway_cast_iron_portal_frames_and_brackets", iron, Mat("SubwayPortalIron", new Color(0.06f, 0.15f, 0.11f), 0.45f, 0.5f));
            Emit("SW_Subway_route_bullet_orange_discs", bulletOrange, Mat("SubwayBulletOrange", new Color(1.0f, 0.42f, 0.05f), 0.5f, 0.0f));
            Emit("SW_Subway_route_bullet_white_d_glyphs", bulletWhite, Mat("SubwayEnamelWhite", new Color(0.95f, 0.95f, 0.93f), 0.65f, 0.0f));
            Emit("SW_Subway_bronze_portal_trim_and_escutcheons", bronzeTrim, Original("Brass"));
            Emit("SW_Subway_entrance_enamel_sign_panels", panelBlack, Mat("SubwayEnamelBlack", new Color(0.04f, 0.05f, 0.05f), 0.55f, 0.2f));
            Emit("SW_Subway_back_entrance_luminaire_housings", lampHousing, Mat("StationFixtureSteel", new Color(0.22f, 0.24f, 0.23f), 0.4f, 0.5f));
            Emit("SW_Subway_back_entrance_luminaire_diffusers", lampGlass, Mat("StationDiffuser", new Color(0.79f, 0.86f, 0.83f), 0.5f, 0, new Color(1.2f, 1.35f, 1.25f)), false);
            Emit("SW_Subway_back_entrance_globes", backGlobes, Mat("TransitGreen", new Color(.3f, .85f, .45f), .5f, 0, new Color(.65f, 1.8f, .85f)), false);
        }

        // =========================================================================
        // 2. Existing Stairwells & Anti-Slip Tread Nosings
        // Improves the existing bare concrete stairs with handrails and step nosings
        // =========================================================================
        static void SubwayStairwells()
        {
            var handrailBrass = new PropMesh();
            var bracketsSteel = new PropMesh();
            var nosingOxide = new PropMesh();

            float top = L.SidewalkTop;
            float platformY = L.PlatformY;
            float deck = L.BridgeDeck;
            const int flightRisers = 17;
            const float tread = 0.28f, stairLanding = 1.3f;
            float stairRun = (flightRisers - 1) * tread; // 4.48m
            float riseTotal = top - platformY; // 6.11m
            float halfRise = riseTotal * 0.5f;

            // --- 4 Corner Stairs ---
            for (int station = 0; station < 2; station++)
            {
                for (int sideIndex = 0; sideIndex < 2; sideIndex++)
                {
                    int side = sideIndex == 0 ? 1 : -1;
                    Vector3 upDir = new Vector3(station == 0 ? 1f : -1f, 0, 0);
                    float stairBottomX = SubwaySX(station, L.StairTop + 2 * stairRun + stairLanding);
                    float zc = side * (L.StairZ0 + L.StairZ1) * 0.5f;
                    float width = L.StairZ1 - L.StairZ0;

                    // Lower flight: from foot to landing
                    Vector3 lowerFoot = V(stairBottomX, platformY, zc);
                    Vector3 lowerLanding = lowerFoot + upDir * stairRun + Vector3.up * halfRise;

                    // Upper flight: from upper foot to sidewalk top
                    Vector3 upperFoot = lowerLanding + upDir * stairLanding;
                    Vector3 upperTop = upperFoot + upDir * stairRun + Vector3.up * (riseTotal - halfRise);

                    // Continuous handrails along both stairwell walls
                    foreach (float zOffset in new[] { -width * 0.5f + 0.08f, width * 0.5f - 0.08f })
                    {
                        Vector3 wallNormal = Vector3.forward * Mathf.Sign(zOffset);

                        // Lower flight handrail
                        Vector3 lStart = lowerFoot + V(0, 0.9f, zOffset);
                        Vector3 lEnd = lowerLanding + V(0, 0.9f, zOffset);
                        handrailBrass.Rod(lStart, lEnd, 0.022f, 0.022f, 10);
                        handrailBrass.Rod(lStart, lStart + wallNormal * 0.06f, 0.022f, 0.022f, 8);
                        handrailBrass.Rod(lEnd, lEnd + wallNormal * 0.06f, 0.022f, 0.022f, 8);

                        // Landing intermediate handrail
                        Vector3 landEnd = lEnd + upDir * stairLanding;
                        handrailBrass.Rod(lEnd, landEnd, 0.022f, 0.022f, 10);

                        // Upper flight handrail
                        Vector3 uStart = landEnd;
                        Vector3 uEnd = upperTop + V(0, 0.9f, zOffset);
                        handrailBrass.Rod(uStart, uEnd, 0.022f, 0.022f, 10);
                        handrailBrass.Rod(uEnd, uEnd + wallNormal * 0.06f, 0.022f, 0.022f, 8);

                        // Wall support brackets along the stair slopes
                        for (int b = 0; b <= 4; b++)
                        {
                            Vector3 pL = Vector3.Lerp(lStart, lEnd, b / 4f);
                            bracketsSteel.Rod(pL, pL + wallNormal * 0.07f, 0.012f, 0.012f, 6);
                            bracketsSteel.Lathe(pL + wallNormal * 0.065f, new[] { P(0.038f, 0), P(0.038f, 0.012f), P(0, 0.012f) }, 10, Quaternion.FromToRotation(Vector3.up, wallNormal));

                            Vector3 pU = Vector3.Lerp(uStart, uEnd, b / 4f);
                            bracketsSteel.Rod(pU, pU + wallNormal * 0.07f, 0.012f, 0.012f, 6);
                            bracketsSteel.Lathe(pU + wallNormal * 0.065f, new[] { P(0.038f, 0), P(0.038f, 0.012f), P(0, 0.012f) }, 10, Quaternion.FromToRotation(Vector3.up, wallNormal));
                        }
                    }

                    // Anti-slip ribbed nosing strips on each step tread
                    for (int step = 0; step < flightRisers; step++)
                    {
                        // Lower flight steps
                        Vector3 lStep = lowerFoot + upDir * (step * tread) + Vector3.up * ((step + 1) * (halfRise / flightRisers));
                        nosingOxide.SoftBox(V(lStep.x, lStep.y + 0.004f, zc), V(0.045f, 0.012f, width - 0.06f), 0.003f);

                        // Upper flight steps
                        Vector3 uStep = upperFoot + upDir * (step * tread) + Vector3.up * ((step + 1) * ((riseTotal - halfRise) / flightRisers));
                        nosingOxide.SoftBox(V(uStep.x, uStep.y + 0.004f, zc), V(0.045f, 0.012f, width - 0.06f), 0.003f);
                    }
                }
            }

            // --- 3 Back Entrance Stairs ---
            foreach (var (station, side) in L.BackEntrances)
            {
                float cx = SubwaySX(station, L.BridgeX);
                float width = 2.1f;
                float zFoot = side * L.BackEntranceFootZ;
                float zTop = side * L.BackEntranceTopZ;
                float rise = 0.1f - deck;
                int risers = L.BackEntranceRisers;

                // Handrails along the two side walls (minX and maxX)
                foreach (float xOffset in new[] { -width * 0.5f + 0.08f, width * 0.5f - 0.08f })
                {
                    float xWall = cx + xOffset;
                    Vector3 wallNormal = Vector3.right * Mathf.Sign(xOffset);

                    Vector3 hStart = V(xWall, deck + 0.9f, zFoot);
                    Vector3 hEnd = V(xWall, 0.1f + 0.9f, zTop);
                    handrailBrass.Rod(hStart, hEnd, 0.022f, 0.022f, 10);
                    handrailBrass.Rod(hStart, hStart + wallNormal * 0.06f, 0.022f, 0.022f, 8);
                    handrailBrass.Rod(hEnd, hEnd + wallNormal * 0.06f, 0.022f, 0.022f, 8);

                    for (int b = 0; b <= 4; b++)
                    {
                        Vector3 p = Vector3.Lerp(hStart, hEnd, b / 4f);
                        bracketsSteel.Rod(p, p + wallNormal * 0.07f, 0.012f, 0.012f, 6);
                        bracketsSteel.Lathe(p + wallNormal * 0.065f, new[] { P(0.038f, 0), P(0.038f, 0.012f), P(0, 0.012f) }, 10, Quaternion.FromToRotation(Vector3.up, wallNormal));
                    }
                }

                // Nosings on each back-entrance step
                for (int step = 0; step < risers; step++)
                {
                    float zStep = zFoot + side * (step * tread);
                    float yStep = deck + (step + 1) * (rise / risers);
                    nosingOxide.SoftBox(V(cx, yStep + 0.004f, zStep), V(width - 0.06f, 0.012f, 0.045f), 0.003f);
                }
            }

            // --- Footbridge Stairs Nosings ---
            for (int station = 0; station < 2; station++)
            {
                float bx = SubwaySX(station, L.BridgeX);
                Vector3 outward = new Vector3(station == 0 ? -1f : 1f, 0, 0);
                float bridgeNear = bx - outward.x * L.BridgeHalf;
                float run = (11 - 1) * tread;
                float rise = deck - platformY;
                float z0 = L.StairZ0 + 0.1f, z1 = L.StationWall - 0.05f, w = z1 - z0;

                for (int sideIndex = 0; sideIndex < 2; sideIndex++)
                {
                    int side = sideIndex == 0 ? 1 : -1;
                    Vector3 foot = V(bridgeNear - outward.x * run, platformY, side * (z0 + z1) * 0.5f);
                    float zc = side * (z0 + z1) * 0.5f;

                    // Handrail along the station wall side
                    Vector3 wallNormal = Vector3.forward * side;
                    Vector3 hStart = foot + V(0, 0.9f, side * (w * 0.5f - 0.08f));
                    Vector3 hEnd = foot + outward * run + Vector3.up * rise + V(0, 0.9f, side * (w * 0.5f - 0.08f));
                    handrailBrass.Rod(hStart, hEnd, 0.022f, 0.022f, 10);
                    handrailBrass.Rod(hStart, hStart + wallNormal * 0.06f, 0.022f, 0.022f, 8);
                    handrailBrass.Rod(hEnd, hEnd + wallNormal * 0.06f, 0.022f, 0.022f, 8);

                    for (int step = 0; step < 11; step++)
                    {
                        Vector3 sPos = foot + outward * (step * tread) + Vector3.up * ((step + 1) * (rise / 11));
                        nosingOxide.SoftBox(V(sPos.x, sPos.y + 0.004f, zc), V(0.045f, 0.012f, w - 0.06f), 0.003f);
                    }
                }
            }

            Emit("SW_Subway_polished_brass_stair_handrails", handrailBrass, Mat("SubwayBrassHandrail", new Color(0.68f, 0.54f, 0.24f), 0.65f, 0.75f));
            Emit("SW_Subway_stair_handrail_mounting_brackets", bracketsSteel, Original("Steel"));
            Emit("SW_Subway_anti_slip_tread_nosings", nosingOxide, Mat("SubwayTreadOxide", new Color(0.18f, 0.19f, 0.19f), 0.3f, 0.65f));
        }

        // =========================================================================
        // 3. Existing Station Wall Nameplates & Glazed Mosaics
        // Replaces: "Signs and trim" (the flat black boxes) & raw TextMeshes
        // =========================================================================
        static void SubwayWallAndSignage()
        {
            var terracotta = new PropMesh();
            var cobaltField = new PropMesh();
            var goldTrim = new PropMesh();
            var ceramicFrieze = new PropMesh();

            float platformY = L.PlatformY;
            float D = L.DeckY;
            float inner = L.StationInner;
            float outer = L.StationOuter;

            for (int station = 0; station < 2; station++)
            {
                string stationName = L.StationNames[station];
                for (int sideIndex = 0; sideIndex < 2; sideIndex++)
                {
                    int side = sideIndex == 0 ? 1 : -1;
                    float wallZ = side * (L.StationWall - 0.015f);
                    Vector3 wallNormal = Vector3.forward * -side;
                    Quaternion rot = Quaternion.LookRotation(wallNormal);

                    // Continuous Glazed Ceramic Frieze Band along top of wall cornice
                    float friezeY = D - 0.16f;
                    float minX = SubwaySX(station, inner);
                    float maxX = SubwaySX(station, outer);
                    ceramicFrieze.SoftBox(V((minX + maxX) * 0.5f, friezeY, wallZ), V(Mathf.Abs(maxX - minX), 0.18f, 0.025f), 0.008f);
                    goldTrim.SoftBox(V((minX + maxX) * 0.5f, friezeY - 0.095f, wallZ + wallNormal.z * 0.006f), V(Mathf.Abs(maxX - minX), 0.016f, 0.014f), 0.004f);

                    // Authentic Mosaic Station Name Tablets replacing the flat black boxes
                    for (float a = inner + 4f; a < outer - 2f; a += 9f)
                    {
                        Vector3 c = V(SubwaySX(station, a), platformY + 2.2f, wallZ);

                        // Molded terracotta outer relief frame
                        terracotta.SoftBox(c, V(3.55f, 0.74f, 0.038f), 0.025f, rot);
                        // Cobalt blue mosaic field
                        cobaltField.SoftBox(c + wallNormal * 0.012f, V(3.38f, 0.58f, 0.02f), 0.012f, rot);
                        // Gold mosaic ribbon border
                        goldTrim.SoftBox(c + wallNormal * 0.018f, V(3.26f, 0.48f, 0.012f), 0.008f, rot);
                        cobaltField.SoftBox(c + wallNormal * 0.022f, V(3.18f, 0.42f, 0.01f), 0.006f, rot);

                        // Crisp mosaic station name lettering
                        Sign(stationName, c + wallNormal * 0.032f, wallNormal, 0.022f, new Color(0.96f, 0.94f, 0.88f));

                        // Small "360" Mosaic Plaque between tablets
                        if (a + 4.5f < outer - 2f)
                        {
                            Vector3 mAt = V(SubwaySX(station, a + 4.5f), platformY + 2.2f, wallZ);
                            terracotta.SoftBox(mAt, V(0.48f, 0.48f, 0.032f), 0.018f, rot);
                            cobaltField.SoftBox(mAt + wallNormal * 0.012f, V(0.4f, 0.4f, 0.018f), 0.01f, rot);
                            goldTrim.SoftBox(mAt + wallNormal * 0.018f, V(0.34f, 0.34f, 0.01f), 0.006f, rot);
                            cobaltField.SoftBox(mAt + wallNormal * 0.022f, V(0.3f, 0.3f, 0.008f), 0.004f, rot);
                            Sign("360", mAt + wallNormal * 0.03f, wallNormal, 0.014f, new Color(0.96f, 0.94f, 0.88f));
                        }
                    }
                }
            }

            Emit("SW_Subway_terracotta_mosaic_tablet_frames", terracotta, Mat("SubwayTerracottaFrame", new Color(0.48f, 0.35f, 0.24f), 0.45f, 0.1f));
            Emit("SW_Subway_cobalt_mosaic_tile_fields", cobaltField, Mat("SubwayMosaicCobalt", new Color(0.06f, 0.14f, 0.32f), 0.65f, 0.1f));
            Emit("SW_Subway_gold_mosaic_accent_ribbons", goldTrim, Mat("SubwayMosaicGold", new Color(0.78f, 0.62f, 0.22f), 0.55f, 0.25f));
            Emit("SW_Subway_glazed_green_ceramic_wall_frieze", ceramicFrieze, Mat("SubwayMosaicBorder", new Color(0.08f, 0.22f, 0.16f), 0.7f, 0.1f));
        }

        // =========================================================================
        // 4. Existing Fare Line Barrier & Emergency Service Gates
        // Replaces: "Fare line bars" & upgrades "Emergency gate leaf"
        // =========================================================================
        static void SubwayFareLineAndGates()
        {
            var gateSteel = new PropMesh();
            var gatePanicRed = new PropMesh();
            var gateWarning = new PropMesh();

            float platformY = L.PlatformY;

            for (int station = 0; station < 2; station++)
            {
                for (int sideIndex = 0; sideIndex < 2; sideIndex++)
                {
                    int side = sideIndex == 0 ? 1 : -1;
                    float x = SubwaySX(station, L.FareX);
                    float zEdge = side * L.Trench;
                    float zt0 = side * (L.Trench + 0.35f);
                    float zt1 = side * (L.Trench + 3.05f);
                    float zg1 = side * (L.StationWall - 0.1f);
                    float gw = Mathf.Abs(zg1 - zt1); // gate opening width (~1.35m)

                    // 1) Heavy-duty fixed fare barrier beside turnstiles (replacing crude Fare line bars)
                    float barMidZ = (zEdge + zt0) * 0.5f;
                    float barW = Mathf.Abs(zt0 - zEdge);
                    gateSteel.SoftBox(V(x, platformY + 1.62f, barMidZ), V(0.08f, 0.06f, barW), 0.012f);
                    gateSteel.SoftBox(V(x, platformY + 0.04f, barMidZ), V(0.08f, 0.06f, barW), 0.012f);
                    gateSteel.SoftBox(V(x, platformY + 0.88f, barMidZ), V(0.06f, 0.045f, barW), 0.01f);
                    for (int p = 0; p < 4; p++)
                    {
                        float zPicket = Mathf.Lerp(zEdge, zt0, (p + 0.5f) / 4f);
                        gateSteel.SoftBox(V(x, platformY + 0.83f, zPicket), V(0.035f, 1.58f, 0.035f), 0.006f);
                    }

                    // 2) Emergency Service Exit Gate (upgrading the wireframe Emergency gate leaf)
                    Vector3 gateCenter = V(x, platformY + 0.85f, (zt1 + zg1) * 0.5f);
                    Vector3 gateNormal = Vector3.right * (station == 0 ? 1f : -1f);
                    Quaternion qGate = Quaternion.LookRotation(gateNormal);

                    // Perimeter tubular steel frame
                    gateSteel.SoftBox(gateCenter + Vector3.up * 0.8f, V(0.065f, 0.065f, gw - 0.04f), 0.012f);
                    gateSteel.SoftBox(gateCenter - Vector3.up * 0.8f, V(0.065f, 0.065f, gw - 0.04f), 0.012f);
                    gateSteel.SoftBox(gateCenter - V(0, 0, side * (gw * 0.5f - 0.03f)), V(0.065f, 1.66f, 0.065f), 0.012f);
                    gateSteel.SoftBox(gateCenter + V(0, 0, side * (gw * 0.5f - 0.03f)), V(0.065f, 1.66f, 0.065f), 0.012f);

                    // Mid-rail and lower steel kickplate panel
                    gateSteel.SoftBox(gateCenter, V(0.055f, 0.055f, gw - 0.08f), 0.01f);
                    gateSteel.SoftBox(gateCenter - Vector3.up * 0.52f, V(0.018f, 0.54f, gw - 0.08f), 0.006f);

                    // Vertical security pickets in upper opening
                    int pickets = Mathf.FloorToInt((gw - 0.1f) / 0.12f);
                    for (int pk = 0; pk < pickets; pk++)
                    {
                        float zPick = Mathf.Lerp(zt1 + side * 0.08f, zg1 - side * 0.08f, (pk + 0.5f) / pickets);
                        gateSteel.SoftBox(V(x, gateCenter.y + 0.42f, zPick), V(0.024f, 0.74f, 0.024f), 0.004f);
                    }

                    // Horizontal Panic Crash Push Bar with red handle
                    Vector3 panicPos = gateCenter + gateNormal * 0.045f + Vector3.up * 0.08f;
                    gatePanicRed.Rod(panicPos - V(0, 0, side * (gw * 0.42f)), panicPos + V(0, 0, side * (gw * 0.42f)), 0.018f, 0.018f, 8);
                    foreach (int end in new[] { -1, 1 })
                    {
                        Vector3 bPos = panicPos + V(0, 0, end * (gw * 0.42f));
                        gateSteel.SoftBox(bPos - gateNormal * 0.025f, V(0.05f, 0.06f, 0.04f), 0.008f, qGate);
                    }

                    // Overhead Hydraulic Door Closer Cylinder & Scissor Arm at top hinge corner
                    Vector3 closerPos = V(x, platformY + 1.76f, zg1 - side * 0.18f);
                    gateSteel.SoftBox(closerPos, V(0.12f, 0.09f, 0.28f), 0.015f, qGate);
                    gateSteel.Rod(closerPos + gateNormal * 0.06f, closerPos + gateNormal * 0.18f - Vector3.up * 0.06f, 0.012f, 0.012f, 6);

                    // High-Contrast Emergency Warning Sign Plaque on gate face
                    Vector3 signPos = gateCenter + gateNormal * 0.038f + Vector3.up * 0.32f;
                    gateWarning.SoftBox(signPos, V(0.012f, 0.32f, 0.78f), 0.008f, qGate);
                    gatePanicRed.SoftBox(signPos + gateNormal * 0.006f, V(0.006f, 0.30f, 0.76f), 0.006f, qGate);
                    gateWarning.SoftBox(signPos + gateNormal * 0.009f, V(0.006f, 0.26f, 0.72f), 0.004f, qGate);

                    Sign("EMERGENCY EXIT ONLY", signPos + gateNormal * 0.014f + Vector3.up * 0.055f, gateNormal, 0.0085f, new Color(0.85f, 0.1f, 0.08f));
                    Sign("ALARM WILL SOUND  \u00B7  NO RE-ENTRY", signPos + gateNormal * 0.014f - Vector3.up * 0.055f, gateNormal, 0.0055f, Color.black);
                }
            }

            Emit("SW_Subway_emergency_gate_heavy_tubular_frames", gateSteel, Original("Steel"));
            Emit("SW_Subway_emergency_gate_panic_crash_bars", gatePanicRed, Mat("SubwayEmergencyRed", new Color(0.82f, 0.12f, 0.08f), 0.55f, 0.1f));
            Emit("SW_Subway_emergency_gate_warning_plaques", gateWarning, Mat("SubwayEnamelWhite", new Color(0.95f, 0.95f, 0.93f), 0.65f, 0.0f));
        }

        // =========================================================================
        // 5. Existing Tunnel Catwalk Emergency Phone
        // Replaces: "Emergency phone light" (the primitive 0.12m blob on the catwalk wall)
        // =========================================================================
        static void SubwayEmergencyPhone()
        {
            var phoneYellow = new PropMesh();
            var phoneRed = new PropMesh();
            var phoneBlack = new PropMesh();
            var blueBeacon = new PropMesh();
            var bulkheadBrass = new PropMesh();
            var cableRubber = new PropMesh();
            var conduit = new PropMesh();

            float D = L.DeckY;
            float platformY = L.PlatformY;

            // --- Complete Emergency Telephone Station (ETMB) ---
            // Mounted along south catwalk wall at ergonomic reach height
            float phoneY = platformY + 1.55f;
            Vector3 etmbPos = V(-8f, phoneY, -(L.Catwalk - 0.18f));
            Vector3 facing = Vector3.forward; // on south catwalk wall facing north (+z)
            Quaternion rot = Quaternion.LookRotation(facing);

            // Weather-resistant safety yellow cast steel enclosure
            phoneYellow.SoftBox(etmbPos, V(0.42f, 0.68f, 0.24f), 0.025f, rot);
            // Sloped top rain hood
            phoneYellow.SoftBox(etmbPos + Vector3.up * 0.36f + facing * 0.03f, V(0.46f, 0.05f, 0.28f), 0.015f, rot);
            // Recessed telephone compartment
            phoneBlack.SoftBox(etmbPos + facing * 0.08f - Vector3.up * 0.04f, V(0.32f, 0.46f, 0.14f), 0.015f, rot);

            // Telephone handset in cradle
            Vector3 handsetCenter = etmbPos + facing * 0.08f + Vector3.up * 0.06f;
            phoneBlack.Rod(handsetCenter - Vector3.up * 0.12f, handsetCenter + Vector3.up * 0.12f, 0.022f, 0.022f, 8);
            phoneBlack.Ellipsoid(handsetCenter + Vector3.up * 0.12f, V(0.045f, 0.035f, 0.045f), 6, 10);
            phoneBlack.Ellipsoid(handsetCenter - Vector3.up * 0.12f, V(0.045f, 0.035f, 0.045f), 6, 10);

            // Coiled armored handset cord
            var cordPoints = new List<Vector3>();
            var cordRadii = new List<float>();
            for (int i = 0; i <= 48; i++)
            {
                float u = i / 48f;
                float angle = u * Mathf.PI * 14;
                cordPoints.Add(etmbPos + facing * 0.12f + V(Mathf.Cos(angle) * 0.015f, -0.08f - u * 0.22f, Mathf.Sin(angle) * 0.015f));
                cordRadii.Add(0.0035f);
            }
            cableRubber.Tube(cordPoints, cordRadii, 6);

            // Red Emergency Alarm Pull Lever
            Vector3 leverPos = etmbPos + facing * 0.14f - Vector3.up * 0.22f;
            phoneRed.SoftBox(leverPos, V(0.12f, 0.08f, 0.035f), 0.008f, rot);
            phoneRed.Rod(leverPos, leverPos - Vector3.up * 0.09f, 0.01f, 0.008f, 6);

            // Stenciled Emergency plaque
            Sign("EMERGENCY TELEPHONE", etmbPos + facing * 0.125f + Vector3.up * 0.25f, facing, 0.0065f, Color.black);
            Sign("POWER CUTOFF  \u00B7  PULL LEVER", etmbPos + facing * 0.125f + Vector3.up * 0.19f, facing, 0.0055f, new Color(0.7f, 0.1f, 0.05f));

            // Cylindrical Blue Beacon at upper wall height aligned with the scene's existing blue point light
            Vector3 beaconPos = V(-8f, D - 0.95f, -(L.Catwalk - 0.2f));
            phoneYellow.Lathe(beaconPos - Vector3.up * 0.05f, new[] { P(0.075f, 0), P(0.075f, 0.045f), P(0, 0.045f) }, 14);
            blueBeacon.Lathe(beaconPos, new[] { P(0, 0), P(0.058f, 0), P(0.058f, 0.14f), P(0, 0.14f) }, 16);
            for (int rib = 0; rib < 4; rib++)
            {
                float a = rib * Mathf.PI / 4;
                Vector3 radial = rot * V(Mathf.Cos(a) * 0.068f, 0, Mathf.Sin(a) * 0.068f);
                bulkheadBrass.Rod(beaconPos + radial, beaconPos + radial + Vector3.up * 0.15f, 0.004f, 0.004f, 6);
            }
            bulkheadBrass.Ring(beaconPos + Vector3.up * 0.15f, Vector3.up, 0.068f, 0.004f, 16, 4);

            // Armored conduit connecting the phone box to the upper blue beacon and ceiling
            conduit.Rod(etmbPos + Vector3.up * 0.38f - facing * 0.06f, beaconPos - Vector3.up * 0.05f - facing * 0.06f, 0.016f, 0.016f, 6);
            conduit.Rod(beaconPos + Vector3.up * 0.15f - facing * 0.06f, V(beaconPos.x, D, beaconPos.z - facing.z * 0.06f), 0.016f, 0.016f, 6);
            conduit.Rod(etmbPos - Vector3.up * 0.34f - facing * 0.06f, V(etmbPos.x, platformY, etmbPos.z - facing.z * 0.06f), 0.016f, 0.016f, 6);

            Emit("SW_Subway_emergency_phone_enclosure", phoneYellow, Mat("SubwayEmergencyYellow", new Color(0.92f, 0.72f, 0.08f), 0.5f, 0.15f));
            Emit("SW_Subway_emergency_alarm_pull_lever", phoneRed, Mat("SubwayEmergencyRed", new Color(0.82f, 0.12f, 0.08f), 0.55f, 0.1f));
            Emit("SW_Subway_emergency_handset_and_interior", phoneBlack, Mat("CivicEquipmentBlack", new Color(0.035f, 0.045f, 0.043f), 0.35f));
            Emit("SW_Subway_emergency_blue_beacon_globe", blueBeacon, Mat("SubwayBeaconBlue", new Color(0.15f, 0.45f, 1.0f), 0.65f, 0.0f, new Color(0.6f, 1.5f, 4.0f)), false);
            Emit("SW_Subway_emergency_phone_conduit", conduit, Original("Steel"));
        }

        // =========================================================================
        // 6. Existing Meltwater Runoff Puddles
        // Replaces: "Meltwater" (the crude 2D rectangular 2.2m x 1.3m quads)
        // =========================================================================
        static void SubwayMeltwater()
        {
            var puddlesWet = new PropMesh();
            var dampStains = new PropMesh();
            var footprints = new PropMesh();

            float platformY = L.PlatformY;

            for (int station = 0; station < 2; station++)
            {
                for (int sideIndex = 0; sideIndex < 2; sideIndex++)
                {
                    int side = sideIndex == 0 ? 1 : -1;
                    Vector3 upDir = new Vector3(station == 0 ? 1f : -1f, 0, 0); // toward street crossing
                    Vector3 inward = -upDir; // toward platform interior / fare line
                    Vector3 wallNormal = Vector3.forward * side;

                    // Puddle center matching builder's original location at stair foot
                    Vector3 c = V(SubwaySX(station, L.StationInner + 1.5f), platformY + 0.0075f, side * (L.StairZ0 + 0.9f));

                    // 1) Main multi-lobed water puddle body
                    const int segments = 36;
                    var waterVerts = new Vector3[segments];
                    var dampVerts = new Vector3[segments];

                    for (int i = 0; i < segments; i++)
                    {
                        float a = i * Mathf.PI * 2f / segments;
                        // Harmonic perturbation for natural organic puddle contours
                        float rx = 1.15f * (1.0f + 0.22f * Mathf.Cos(2f * a) + 0.16f * Mathf.Sin(3f * a) - 0.12f * Mathf.Cos(4f * a) + 0.06f * Mathf.Sin(5f * a));
                        float rz = 0.65f * (1.0f + 0.18f * Mathf.Cos(2f * a) - 0.19f * Mathf.Sin(3f * a) + 0.08f * Mathf.Cos(5f * a));

                        Vector3 offset = upDir * (Mathf.Cos(a) * rx) + wallNormal * (Mathf.Sin(a) * rz);
                        waterVerts[i] = c + offset;
                        dampVerts[i] = c + offset * 1.16f - Vector3.up * 0.002f;
                    }

                    // Water surface triangles (fan from center)
                    for (int i = 0; i < segments; i++)
                    {
                        int next = (i + 1) % segments;
                        puddlesWet.Triangle(c, waterVerts[i], waterVerts[next], true);
                        puddlesWet.Triangle(waterVerts[i], waterVerts[i] - Vector3.up * 0.003f, waterVerts[next], true);
                        puddlesWet.Triangle(waterVerts[next], waterVerts[i] - Vector3.up * 0.003f, waterVerts[next] - Vector3.up * 0.003f, true);

                        // Damp concrete porous rim surrounding puddle
                        dampStains.Triangle(waterVerts[i], dampVerts[i], dampVerts[next], true);
                        dampStains.Triangle(waterVerts[i], dampVerts[next], waterVerts[next], true);
                    }

                    // 2) Secondary satellite drip puddle closer to bottom stair riser
                    Vector3 c2 = c + upDir * 1.05f - wallNormal * 0.22f;
                    const int satSegments = 24;
                    var satWater = new Vector3[satSegments];
                    var satDamp = new Vector3[satSegments];
                    for (int i = 0; i < satSegments; i++)
                    {
                        float a = i * Mathf.PI * 2f / satSegments;
                        float rx = 0.36f * (1.0f + 0.18f * Mathf.Cos(2f * a) - 0.14f * Mathf.Sin(3f * a));
                        float rz = 0.24f * (1.0f - 0.15f * Mathf.Cos(2f * a) + 0.12f * Mathf.Sin(3f * a));
                        Vector3 offset = upDir * (Mathf.Cos(a) * rx) + wallNormal * (Mathf.Sin(a) * rz);
                        satWater[i] = c2 + offset;
                        satDamp[i] = c2 + offset * 1.25f - Vector3.up * 0.002f;
                    }
                    for (int i = 0; i < satSegments; i++)
                    {
                        int next = (i + 1) % satSegments;
                        puddlesWet.Triangle(c2, satWater[i], satWater[next], true);
                        dampStains.Triangle(satWater[i], satDamp[i], satDamp[next], true);
                        dampStains.Triangle(satWater[i], satDamp[next], satWater[next], true);
                    }

                    // 3) Commuter wet footstep runoff patches trailing off the bottom step
                    for (int step = 0; step < 5; step++)
                    {
                        float dist = 0.45f + step * 0.52f;
                        float lateral = (step % 2 == 0 ? 0.14f : -0.14f);
                        Vector3 printPos = c + inward * dist + wallNormal * lateral;
                        footprints.SoftBox(printPos, V(0.26f, 0.004f, 0.11f), 0.035f);
                        footprints.SoftBox(printPos - inward * 0.15f, V(0.09f, 0.004f, 0.09f), 0.025f);
                    }
                }
            }

            Emit("SW_Subway_organic_meltwater_puddles", puddlesWet, Mat("SubwayMeltwaterWet", new Color(0.18f, 0.21f, 0.24f, 0.85f), 0.98f, 0.05f), false);
            Emit("SW_Subway_damp_concrete_stains", dampStains, Mat("SubwayDampConcrete", new Color(0.24f, 0.23f, 0.21f), 0.35f, 0.05f), false);
            Emit("SW_Subway_wet_footstep_runoff_trails", footprints, Mat("SubwayFootprintWet", new Color(0.21f, 0.20f, 0.19f, 0.65f), 0.82f, 0.05f), false);
        }

        // =========================================================================
        // 7. Existing Footbridge Structural Steel & Stair Channel Stringers
        // Refines the existing footbridge stairs and deck with authentic structural steel
        // =========================================================================
        static void SubwayFootbridgeStructure()
        {
            var stringers = new PropMesh();
            var plateGirders = new PropMesh();
            var crossFrames = new PropMesh();
            var rivets = new PropMesh();

            float deck = L.BridgeDeck;
            float platformY = L.PlatformY;
            const float tread = 0.28f;
            const int risers = 16;
            float run = (risers - 1) * tread; // 4.2m
            float rise = deck - platformY; // 2.9m
            float z0 = L.StairZ0 + 0.1f; // 6.6m
            float z1 = L.StationWall - 0.05f; // 8.55m

            for (int station = 0; station < 2; station++)
            {
                float bx = SubwaySX(station, L.BridgeX);
                Vector3 outward = new Vector3(station == 0 ? -1f : 1f, 0, 0);
                float bridgeNear = bx - outward.x * L.BridgeHalf;
                float xa = SubwaySX(station, L.BridgeX - L.BridgeHalf);
                float xb = SubwaySX(station, L.BridgeX + L.BridgeHalf);
                float minX = Mathf.Min(xa, xb), maxX = Mathf.Max(xa, xb);

                // --- 1) Inclined C-Channel Stair Stringers on Both Stair Flights ---
                for (int sideIndex = 0; sideIndex < 2; sideIndex++)
                {
                    int side = sideIndex == 0 ? 1 : -1;
                    float zInner = side * z0;
                    Vector3 footInner = V(bridgeNear - outward.x * run, platformY, zInner);
                    Vector3 topInner = V(bridgeNear, deck, zInner);
                    Vector3 stairSlope = (topInner - footInner);
                    Vector3 slopeDir = stairSlope.normalized;
                    float length = stairSlope.magnitude;

                    Vector3 midInner = (footInner + topInner) * 0.5f;
                    Quaternion qSlope = Quaternion.LookRotation(slopeDir, Vector3.up);

                    // Continuous inclined stringer beam
                    stringers.SoftBox(midInner - Vector3.up * 0.08f, V(0.08f, 0.28f, length + 0.12f), 0.015f, qSlope);

                    // Top and bottom channel flange lips
                    stringers.SoftBox(midInner + Vector3.up * 0.05f, V(0.12f, 0.035f, length + 0.14f), 0.008f, qSlope);
                    stringers.SoftBox(midInner - Vector3.up * 0.21f, V(0.12f, 0.035f, length + 0.14f), 0.008f, qSlope);

                    // Heavy base anchor boot plate at platform foot
                    stringers.SoftBox(footInner + Vector3.up * 0.08f, V(0.18f, 0.16f, 0.32f), 0.02f);
                    for (int b = 0; b < 4; b++)
                    {
                        float bz = zInner - 0.08f + (b % 2) * 0.16f;
                        float bxOffset = footInner.x + (b / 2 == 0 ? -0.06f : 0.06f);
                        rivets.Lathe(V(bxOffset, platformY + 0.16f, bz), new[] { P(0.016f, 0), P(0.016f, 0.018f), P(0, 0.018f) }, 6);
                    }

                    // Intermediate vertical support post under stair stringer
                    Vector3 colFoot = V(midInner.x, platformY, zInner);
                    stringers.Rod(colFoot, V(midInner.x, midInner.y - 0.22f, zInner), 0.055f, 0.055f, 10);
                    stringers.SoftBox(colFoot + Vector3.up * 0.04f, V(0.22f, 0.08f, 0.22f), 0.012f);
                }

                // --- 2) Riveted Plate Girders Under the Deck Across the Trench ---
                foreach (float xGirder in new[] { minX + 0.12f, maxX - 0.12f })
                {
                    float girderY = deck - 0.32f;
                    float spanLength = L.Trench * 2f + 0.8f;
                    plateGirders.SoftBox(V(xGirder, girderY, 0), V(0.06f, 0.58f, spanLength), 0.012f);

                    plateGirders.SoftBox(V(xGirder, girderY + 0.29f, 0), V(0.28f, 0.045f, spanLength + 0.08f), 0.01f);
                    plateGirders.SoftBox(V(xGirder, girderY - 0.29f, 0), V(0.28f, 0.045f, spanLength + 0.08f), 0.01f);

                    for (float zS = -L.Trench; zS <= L.Trench + 0.01f; zS += 0.9f)
                    {
                        plateGirders.SoftBox(V(xGirder + 0.045f, girderY, zS), V(0.045f, 0.54f, 0.045f), 0.008f);
                        plateGirders.SoftBox(V(xGirder - 0.045f, girderY, zS), V(0.045f, 0.54f, 0.045f), 0.008f);

                        for (int r = 0; r < 4; r++)
                        {
                            float yR = girderY - 0.20f + r * 0.13f;
                            rivets.Lathe(V(xGirder + 0.075f, yR, zS), new[] { P(0.012f, 0), P(0.012f, 0.012f), P(0, 0.012f) }, 6, Quaternion.Euler(0, 0, -90));
                            rivets.Lathe(V(xGirder - 0.075f, yR, zS), new[] { P(0.012f, 0), P(0.012f, 0.012f), P(0, 0.012f) }, 6, Quaternion.Euler(0, 0, 90));
                        }
                    }
                }

                // --- 3) Diagonal Lateral Cross-Bracing Between Girders Over Trench ---
                for (float zPanel = -L.Trench + 0.45f; zPanel < L.Trench; zPanel += 1.8f)
                {
                    float zA = zPanel;
                    float zB = zPanel + 1.8f;
                    float yTop = deck - 0.12f;
                    float yBot = deck - 0.54f;

                    crossFrames.Rod(V(minX + 0.12f, yTop, zA), V(maxX - 0.12f, yBot, zB), 0.022f, 0.022f, 6);
                    crossFrames.Rod(V(minX + 0.12f, yBot, zA), V(maxX - 0.12f, yTop, zB), 0.022f, 0.022f, 6);
                    crossFrames.Rod(V(minX + 0.12f, yBot, zA), V(maxX - 0.12f, yBot, zA), 0.025f, 0.025f, 6);
                }
            }

            Emit("SW_Subway_footbridge_stair_steel_stringers", stringers, Mat("TransitIron", new Color(0.055f, 0.13f, 0.105f), 0.36f, 0.5f));
            Emit("SW_Subway_footbridge_plate_girders_and_stiffeners", plateGirders, Mat("TransitIron", new Color(0.055f, 0.13f, 0.105f), 0.36f, 0.5f));
            Emit("SW_Subway_footbridge_cross_frame_bracing", crossFrames, Original("Steel"));
            Emit("SW_Subway_footbridge_structural_rivets", rivets, Mat("TransitSteel", new Color(0.5f, 0.57f, 0.59f), 0.56f, 0.65f));
        }

        // =========================================================================
        // 8. Existing Platform Column Base Boots & Capital Brackets
        // Grounds the platform I-columns with authentic cast-iron protective boot collars
        // =========================================================================
        static void SubwayColumnPlinths()
        {
            var ironBoots = new PropMesh();
            var anchorBolts = new PropMesh();
            var capitalBrackets = new PropMesh();

            float platformY = L.PlatformY;
            float deckY = L.DeckY;
            float inner = L.StationInner;
            float outer = L.StationOuter;

            for (int station = 0; station < 2; station++)
            {
                for (int sideIndex = 0; sideIndex < 2; sideIndex++)
                {
                    int side = sideIndex == 0 ? 1 : -1;
                    float zCol = side * (L.Trench + 0.45f);

                    for (float a = inner + 2.5f; a < outer - 2f; a += 5f)
                    {
                        Vector3 foot = V(SubwaySX(station, a), platformY, zCol);

                        // Cast-iron protective base boot shroud
                        ironBoots.SoftBox(foot + Vector3.up * 0.16f, V(0.44f, 0.32f, 0.44f), 0.022f);

                        // Flanged water-shedding beveled rim
                        ironBoots.Lathe(foot + Vector3.up * 0.32f, new[] { P(0.22f, 0), P(0.18f, 0.05f), P(0.16f, 0.05f), P(0.16f, 0) }, 16);

                        // Base floor flange rim
                        ironBoots.SoftBox(foot + Vector3.up * 0.03f, V(0.52f, 0.06f, 0.52f), 0.012f);

                        // 4 Hexagonal anchor studs securing boot to platform concrete slab
                        foreach (int ox in new[] { -1, 1 })
                        {
                            foreach (int oz in new[] { -1, 1 })
                            {
                                Vector3 studPos = foot + V(ox * 0.20f, 0.06f, oz * 0.20f);
                                anchorBolts.Lathe(studPos, new[] { P(0.022f, 0), P(0.022f, 0.025f), P(0, 0.025f) }, 6);
                            }
                        }

                        // Upper capital gusset brackets connecting column top to ceiling girder
                        Vector3 topCap = V(foot.x, deckY - 0.12f, foot.z);
                        capitalBrackets.SoftBox(topCap, V(0.44f, 0.12f, 0.44f), 0.018f);
                        foreach (int edge in new[] { -1, 1 })
                        {
                            capitalBrackets.SoftBox(topCap - Vector3.up * 0.12f + Vector3.right * (edge * 0.18f), V(0.045f, 0.18f, 0.32f), 0.008f);
                        }
                    }
                }
            }

            Emit("SW_Subway_column_protective_base_boots", ironBoots, Mat("StationIronFittings", new Color(0.2f, 0.25f, 0.21f), 0.38f, 0.6f));
            Emit("SW_Subway_column_anchor_bolts_and_caps", anchorBolts, Mat("TransitSteel", new Color(0.5f, 0.57f, 0.59f), 0.56f, 0.65f));
            Emit("SW_Subway_column_capital_brackets", capitalBrackets, Mat("StationColumnEnamel", new Color(0.075f, 0.17f, 0.12f), 0.33f, 0.45f));
        }

        // =========================================================================
        // 9. Existing Wayside Signal Automatic Train Stop Trippers
        // Adds authentic trackside automatic trip arm mechanisms beside each block signal
        // =========================================================================
        static void SubwaySignalTrippers()
        {
            var tripCases = new PropMesh();
            var tripArms = new PropMesh();
            var tripFittings = new PropMesh();

            float trackY = L.TrackY;

            // 4 Block signal locations at tunnel portal platform ends
            foreach (int end in new[] { -1, 1 })
            {
                foreach (int side in new[] { -1, 1 })
                {
                    float sigX = end * (L.StationOuter + 1.2f);
                    float railZ = side * (L.TrackZ + side * 0.72f);
                    float tripperZ = railZ + side * 0.22f; // right outside running rail head

                    Vector3 tripperBase = V(sigX, trackY + 0.10f, tripperZ);
                    Vector3 faceDir = Vector3.right * -end;
                    Quaternion qFace = Quaternion.LookRotation(faceDir);

                    // Heavy cast-steel mechanism housing on the sleeper
                    tripCases.SoftBox(tripperBase + Vector3.up * 0.08f, V(0.36f, 0.18f, 0.24f), 0.018f, qFace);

                    // Rocker shaft bearing housing
                    tripCases.Rod(tripperBase + Vector3.up * 0.18f - faceDir * 0.08f, tripperBase + Vector3.up * 0.18f + faceDir * 0.08f, 0.038f, 0.038f, 10);

                    // Forged steel trip arm paddle in upright (raised) trip position
                    Vector3 armPivot = tripperBase + Vector3.up * 0.18f;
                    Vector3 armTop = armPivot + Vector3.up * 0.32f;
                    tripArms.SoftBox(armPivot + Vector3.up * 0.16f, V(0.035f, 0.32f, 0.075f), 0.008f, qFace);

                    // High-visibility safety red/orange trip head with contact face
                    tripArms.SoftBox(armTop, V(0.055f, 0.065f, 0.095f), 0.012f, qFace);

                    // Pneumatic trip cylinder and terminal box
                    tripCases.SoftBox(tripperBase + Vector3.up * 0.06f - faceDir * 0.14f, V(0.14f, 0.14f, 0.16f), 0.012f, qFace);

                    // Armored air supply conduit connecting to tunnel bench
                    Vector3 airConduitStart = tripperBase + Vector3.up * 0.06f + Vector3.forward * (side * 0.14f);
                    Vector3 airConduitEnd = V(sigX, trackY + 0.25f, side * (L.Trench - 0.22f));
                    tripFittings.Rod(airConduitStart, airConduitEnd, 0.014f, 0.014f, 6);

                    // Hex mounting studs on tie base plate
                    foreach (int ox in new[] { -1, 1 })
                    {
                        foreach (int oz in new[] { -1, 1 })
                        {
                            Vector3 bPos = tripperBase + V(ox * 0.14f, 0.01f, oz * 0.09f);
                            tripFittings.Lathe(bPos, new[] { P(0.015f, 0), P(0.015f, 0.02f), P(0, 0.02f) }, 6);
                        }
                    }
                }
            }

            Emit("SW_Subway_train_stop_tripper_casings", tripCases, Mat("TransitIron", new Color(0.055f, 0.13f, 0.105f), 0.36f, 0.5f));
            Emit("SW_Subway_train_stop_tripper_arms", tripArms, Mat("SubwayEmergencyRed", new Color(0.85f, 0.18f, 0.08f), 0.55f, 0.1f));
            Emit("SW_Subway_train_stop_air_hoses_and_fittings", tripFittings, Mat("CivicEquipmentBlack", new Color(0.035f, 0.045f, 0.043f), 0.35f));
        }

        // =========================================================================
        // 10. Visual Review Capture & Subway Renderer Audit
        // =========================================================================
        static void CaptureSubway(string label)
        {
            string dir = SubwayRecordings + "/" + label;
            Directory.CreateDirectory(dir);

            var go = new GameObject("Temporary subway review camera");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 58;
            cam.nearClipPlane = 0.07f;
            cam.farClipPlane = 220;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.allowHDR = true;
            cam.useOcclusionCulling = false;

            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            float ambient = RenderSettings.ambientIntensity;
            RenderSettings.ambientIntensity = ambient * 2.5f;

            var shots = new (string file, Vector3 position, Vector3 look)[]
            {
                ("01_baby_oil_av_portal_sw", V(-14.5f, 1.6f, -3.2f), V(-17.5f, 1.2f, -7.45f)),
                ("02_party_pl_portal_ne", V(14.5f, 1.6f, 3.2f), V(17.5f, 1.2f, 7.45f)),
                ("03_back_entrance_street_portal", V(62.4f, 1.6f, 9.5f), V(62.4f, 1.1f, 13.5f)),
                ("04_stairwell_handrails_and_nosings", V(-17.2f, -1.8f, 7.45f), V(-22.5f, -4.2f, 7.45f)),
                ("05_baby_oil_av_fare_line", V(-25.5f, -4.35f, 5.8f), V(-29.2f, -4.9f, 6.8f)),
                ("06_baby_oil_av_mosaic_tablet", V(-33.5f, -4.2f, 5.2f), V(-33.5f, -3.8f, 8.55f)),
                ("07_footbridge_stair_handrails", V(-58.5f, -5.2f, 4.5f), V(-62.4f, -4.0f, 6.8f)),
                ("08_tunnel_emergency_phone", V(-6.0f, -4.6f, -4.6f), V(-8.0f, -4.0f, -5.42f)),
                ("09_meltwater_organic_puddles", V(-23.0f, -4.8f, 8.6f), V(-24.5f, -5.98f, 7.4f)),
                ("10_footbridge_plate_girders_and_stringers", V(-57.5f, -4.6f, 3.2f), V(-62.4f, -3.2f, 5.5f)),
                ("11_trackside_signal_and_trip_stop", V(-65.2f, -5.2f, -3.2f), V(-68.2f, -5.8f, -4.3f)),
                ("12_platform_columns_cast_boots", V(-36.0f, -4.8f, 3.8f), V(-48.0f, -4.6f, 5.0f))
            };

            try
            {
                foreach (var shot in shots)
                {
                    cam.transform.position = shot.position;
                    cam.transform.LookAt(shot.look);

                    var hdr = new RenderTexture(1600, 900, 24, RenderTextureFormat.DefaultHDR);
                    var ldr = RenderTexture.GetTemporary(1600, 900, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    var old = RenderTexture.active;
                    cam.targetTexture = hdr;
                    var image = new Texture2D(1600, 900, TextureFormat.RGB24, false);

                    try
                    {
                        for (int i = 0; i < 3; i++)
                            RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = hdr });

                        Graphics.Blit(hdr, ldr);
                        RenderTexture.active = ldr;
                        image.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
                        image.Apply();
                        File.WriteAllBytes(dir + "/" + shot.file + ".png", image.EncodeToPNG());
                    }
                    finally
                    {
                        RenderTexture.active = old;
                        cam.targetTexture = null;
                        RenderTexture.ReleaseTemporary(ldr);
                        hdr.Release();
                        UnityEngine.Object.DestroyImmediate(hdr);
                        UnityEngine.Object.DestroyImmediate(image);
                    }
                }
            }
            finally
            {
                RenderSettings.ambientIntensity = ambient;
                UnityEngine.Object.DestroyImmediate(go);
            }

            Debug.Log("[WhitePartySubwayPolish] Captured " + dir);
        }

        static void CaptureSubwayBeforeAndAfter()
        {
            var polishRoot = GameObject.Find(RootName);
            var replacedRenderers = new List<MeshRenderer>();
            var disabledTextMeshes = new List<MeshRenderer>();

            string[] placeholderNames = {
                "Entrance sign plate", "Back entrance sign", "Back entrance tube",
                "Fare line bars", "Emergency phone light", "Signs and trim", "Meltwater",
                "Back entrance lamp posts", "Back entrance globes"
            };

            var allRenderers = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var r in allRenderers)
            {
                if (r == null) continue;
                if (placeholderNames.Contains(r.name)) replacedRenderers.Add(r);
                if (r.name.StartsWith("Sign text:", StringComparison.Ordinal))
                {
                    string path = ScenePath(r.transform);
                    if (path.StartsWith("06 The D train", StringComparison.Ordinal) ||
                        r.name.Contains("BABY OIL AV") || r.name.Contains("PARTY PL") ||
                        r.name.Contains("LAST STOP") || r.name.Contains("D  TO"))
                    {
                        disabledTextMeshes.Add(r);
                    }
                }
            }

            // 1. Capture BEFORE (disable polish root, re-enable original primitive objects)
            if (polishRoot != null) polishRoot.SetActive(false);
            foreach (var r in replacedRenderers) r.enabled = true;
            foreach (var r in disabledTextMeshes) r.enabled = true;

            CaptureSubway("before");

            // 2. Capture AFTER (enable polish root, disable replaced primitive objects)
            if (polishRoot != null) polishRoot.SetActive(true);
            foreach (var r in replacedRenderers) r.enabled = false;
            foreach (var r in disabledTextMeshes) r.enabled = false;

            CaptureSubway("after");
        }

        static List<string> SubwayRendererAudit()
        {
            var lines = new List<string>();
            lines.Add("=== WHITE PARTY SUBWAY RENDERER AUDIT (IMPROVE EXISTING ONLY) ===");
            lines.Add($"Timestamp: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");

            var allRenderers = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            lines.Add($"Total mesh renderers in scene: {allRenderers.Length}");

            var lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            lines.Add($"Total lights in scene: {lights.Length} (expected: 251)");

            string[] disabledPlaceholders = {
                "Entrance sign plate", "Back entrance sign", "Back entrance tube",
                "Fare line bars", "Emergency phone light", "Signs and trim", "Meltwater",
                "Back entrance lamp posts", "Back entrance globes"
            };

            lines.Add("\n--- Placeholder Renderer Status ---");
            foreach (var name in disabledPlaceholders)
            {
                var matches = allRenderers.Where(r => r.name == name).ToArray();
                bool allDisabled = matches.Length > 0 && matches.All(r => !r.enabled);
                lines.Add($"Placeholder '{name}': count={matches.Length}, allDisabled={allDisabled}");
            }

            lines.Add("\n--- Generated Procedural Subway Mesh Assets (Assets/.../VisualPolish/Meshes/SW_Subway_*) ---");
            string meshFolder = Assets + "/Meshes";
            if (Directory.Exists(meshFolder))
            {
                var meshFiles = Directory.GetFiles(meshFolder, "SW_Subway_*.asset");
                lines.Add($"Total SW_Subway_* mesh assets created: {meshFiles.Length}");
                foreach (var f in meshFiles.OrderBy(x => x))
                {
                    string fname = Path.GetFileNameWithoutExtension(f);
                    var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(f.Replace('\\', '/'));
                    int triCount = mesh ? mesh.triangles.Length / 3 : 0;
                    int vertCount = mesh ? mesh.vertexCount : 0;
                    lines.Add($"  [OK] {fname}: {vertCount:N0} verts, {triCount:N0} tris");
                }
            }

            return lines;
        }
    }
}
#endif
