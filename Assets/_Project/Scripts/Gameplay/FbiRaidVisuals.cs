using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Procedural tactical FBI SWAT armored rescue truck (BearCat-inspired), perimeter cordon props,
    /// volumetric breach smoke/sparks, and glowing extraction beacon shared by live raids and the pre-match cutscene.
    /// Visual-only: all parts sit on Layer 2 (Ignore Raycast) with zero colliders so movement and sightlines stay unobstructed.
    /// </summary>
    public static class FbiRaidVisuals
    {
        private const int IgnoreRaycastLayer = 2;
        private static readonly Dictionary<string, Material> CustomMats = new Dictionary<string, Material>();
        private static Material _beamSource;

        /// <summary>Builds the detailed FBI armored rescue van (+Z forward, -Z open rescue doors, +/-X livery flanks).</summary>
        public static Transform BuildRaidVan(Transform parent)
        {
            var van = WeaponModelFactory.Root(parent, "FBI_RaidVan");
            var flash = van.gameObject.AddComponent<RaidFlashVisual>();

            // Materials tuned for rich metallic/matte contrast and crisp HDR emissives in both day and night maps.
            Material bodyArmor = FbiMat("BodyArmor", new Color(.088f, .108f, .148f), metallic: .38f, smoothness: .44f);
            Material bodyDark = FbiMat("BodyDark", new Color(.045f, .052f, .068f), metallic: .28f, smoothness: .30f);
            Material trimSteel = FbiMat("TrimSteel", new Color(.22f, .25f, .29f), metallic: .85f, smoothness: .60f);
            Material gunmetal = FbiMat("Gunmetal", new Color(.42f, .46f, .52f), metallic: .88f, smoothness: .74f);
            Material chrome = FbiMat("Chrome", new Color(.78f, .82f, .86f), metallic: .95f, smoothness: .90f);
            Material tireRubber = FbiMat("TireRubber", new Color(.085f, .090f, .100f), metallic: 0f, smoothness: .24f);
            Material glassTint = FbiMat("BallisticGlass", new Color(.06f, .11f, .17f), metallic: .2f, smoothness: .94f);
            Material placardNavy = FbiMat("PlacardNavy", new Color(.03f, .05f, .11f), metallic: .15f, smoothness: .45f);
            Material liveryGold = FbiMat("LiveryGold", new Color(.96f, .79f, .18f), metallic: .65f, smoothness: .6f, emission: new Color(.35f, .24f, .02f));
            Material interiorDeck = FbiMat("InteriorDeck", new Color(.09f, .10f, .11f), metallic: .4f, smoothness: .35f);
            Material benchPad = FbiMat("BenchPad", new Color(.08f, .11f, .16f), metallic: 0f, smoothness: .22f);

            Material redLit = FbiEmissive("RedLit", new Color(1f, .12f, .08f), new Color(4.6f, .28f, .18f));
            Material redDim = FbiEmissive("RedDim", new Color(.26f, .03f, .03f), new Color(.18f, .01f, .01f));
            Material blueLit = FbiEmissive("BlueLit", new Color(.12f, .40f, 1f), new Color(.25f, 1.05f, 5.2f));
            Material blueDim = FbiEmissive("BlueDim", new Color(.03f, .07f, .25f), new Color(.01f, .04f, .22f));
            Material whiteLit = FbiEmissive("WhiteLit", new Color(1f, .98f, .92f), new Color(4.2f, 4.0f, 3.5f));
            Material whiteDim = FbiEmissive("WhiteDim", new Color(.38f, .38f, .40f), new Color(.22f, .22f, .24f));
            Material amberLit = FbiEmissive("AmberLit", new Color(1f, .64f, .08f), new Color(2.8f, 1.35f, .06f));
            Material amberDim = FbiEmissive("AmberDim", new Color(.28f, .15f, .02f), new Color(.14f, .06f, .01f));
            Material headlightGlow = FbiEmissive("HeadlightGlow", new Color(.95f, .98f, 1f), new Color(3.6f, 3.8f, 4.2f));
            Material tailRed = FbiEmissive("TailRedGlow", new Color(.95f, .08f, .06f), new Color(2.4f, .12f, .08f));
            Material bayGreen = FbiEmissive("BayEmeraldGlow", new Color(.22f, .98f, .52f), new Color(.55f, 2.8f, 1.25f));

            flash.ConfigureMaterials(redLit, redDim, blueLit, blueDim, whiteLit, whiteDim, amberLit, amberDim);

            // ---------------- 1. CHASSIS, UNDERCARRIAGE & WHEEL WELL LINERS ----------------
            Part(van, "ChassisFrame", new Vector3(0f, .38f, .05f), new Vector3(1.18f, .16f, 5.20f), bodyDark, bevel: .015f);
            Part(van, "FrontAxle", new Vector3(0f, .38f, 1.72f), new Vector3(1.92f, .13f, .16f), trimSteel, bevel: .012f);
            Part(van, "RearAxle", new Vector3(0f, .38f, -1.62f), new Vector3(1.92f, .14f, .18f), trimSteel, bevel: .012f);
            Part(van, "SkidPlate", new Vector3(0f, .44f, 2.48f), new Vector3(1.36f, .10f, .56f), gunmetal, bevel: .01f, euler: new Vector3(-22f, 0f, 0f));
            // Inner wheel well liners prevent seeing empty air behind the tires.
            Part(van, "FrontWheelWellCore", new Vector3(0f, .68f, 1.72f), new Vector3(1.66f, .62f, .96f), bodyDark, bevel: .02f);
            Part(van, "RearWheelWellCore", new Vector3(0f, .68f, -1.62f), new Vector3(1.66f, .62f, .96f), bodyDark, bevel: .02f);

            // ---------------- 2. CHISELED ARMORED HULL & HOLLOW RESCUE COMPARTMENT ----------------
            // Floor deck and front lower cowling.
            Part(van, "CenterLowerFloor", new Vector3(0f, .64f, -.05f), new Vector3(1.64f, .32f, 4.90f), interiorDeck, bevel: .02f);
            Part(van, "FrontCowlingCore", new Vector3(0f, .86f, 1.65f), new Vector3(1.68f, .54f, 2.04f), bodyArmor, bevel: .025f);

            // Sloped armored hood + upper raked cab prism (built as convex 2D side extrusions).
            SidePrism(van, "ArmoredHood", new[]
            {
                new Vector2(.55f, .96f),
                new Vector2(2.62f, .96f),
                new Vector2(2.66f, 1.33f),
                new Vector2(1.68f, 1.54f),
                new Vector2(.55f, 1.54f)
            }, 2.18f, bodyArmor);

            SidePrism(van, "UpperCab", new[]
            {
                new Vector2(.48f, 1.50f),
                new Vector2(1.68f, 1.50f),
                new Vector2(1.27f, 2.34f),
                new Vector2(1.16f, 2.42f),
                new Vector2(.48f, 2.42f)
            }, 2.16f, bodyArmor);

            // Hollow rear troop/rescue cabin walls + roof cap so open rear doors reveal an interior extraction bay!
            Part(van, "RoofArmoredDeck", new Vector3(0f, 2.34f, -.72f), new Vector3(2.16f, .16f, 3.66f), bodyArmor, bevel: .03f);
            Part(van, "RearHeaderBeam", new Vector3(0f, 2.25f, -2.50f), new Vector3(2.14f, .24f, .16f), trimSteel, bevel: .02f);
            for (int side = -1; side <= 1; side += 2)
            {
                // Full-height troop side wall (above rear wheel height y = 0.94..2.36).
                Part(van, side < 0 ? "TroopWall_L" : "TroopWall_R", new Vector3(side * 1.02f, 1.65f, -.98f), new Vector3(.16f, 1.42f, 3.16f), bodyArmor, bevel: .025f);
                // Side rocker armor panel between front & rear wheel wells.
                Part(van, side < 0 ? "RockerArmor_L" : "RockerArmor_R", new Vector3(side * 1.04f, .67f, .05f), new Vector3(.15f, .60f, 2.18f), bodyDark, bevel: .02f);
                // Running board steel tactical side step between wheels.
                Part(van, side < 0 ? "RunningBoard_L" : "RunningBoard_R", new Vector3(side * 1.15f, .37f, .05f), new Vector3(.18f, .06f, 2.08f), gunmetal, bevel: .012f);
                // Front & rear outer quarter armor skirts clear of wheel wells.
                Part(van, side < 0 ? "FrontCornerSkirt_L" : "FrontCornerSkirt_R", new Vector3(side * 1.02f, .78f, 2.44f), new Vector3(.16f, .44f, .44f), bodyArmor, bevel: .02f);
                Part(van, side < 0 ? "RearCornerSkirt_L" : "RearCornerSkirt_R", new Vector3(side * 1.02f, .86f, -2.36f), new Vector3(.16f, .64f, .38f), bodyArmor, bevel: .02f);

                // Flared armored fender arches around front (+1.72) and rear (-1.62) wheels.
                BuildFenderArch(van, side, 1.72f, .45f, bodyDark);
                BuildFenderArch(van, side, -1.62f, .45f, bodyDark);

                // Sculpted off-road tires & deep-dish gunmetal 6-lug wheels.
                BuildWheel(van, side, 1.72f, tireRubber, gunmetal, chrome);
                BuildWheel(van, side, -1.62f, tireRubber, gunmetal, chrome);

                // Side cab door window + 3 ballistic armored troop ports + door seams & tactical grab handles.
                BuildSideDetails(van, side, bodyDark, trimSteel, gunmetal, chrome, glassTint, liveryGold, placardNavy, amberLit, redLit, blueLit, flash);
            }

            // Open rear bay rear header accent & lighting.
            FrontHoodText(van, "FBI // RESCUE", new Vector3(0f, 2.25f, -2.59f), Vector3.zero, .042f, new Color(.98f, .83f, .20f));

            // Interior illuminated rescue bay details visible through open rear doors.
            Part(van, "RescueBayFloor", new Vector3(0f, .80f, -1.62f), new Vector3(1.86f, .05f, 1.82f), interiorDeck, bevel: .008f);
            Part(van, "RescueBench_L", new Vector3(-.74f, 1.04f, -1.68f), new Vector3(.38f, .42f, 1.50f), benchPad, bevel: .02f);
            Part(van, "RescueBench_R", new Vector3(.74f, 1.04f, -1.68f), new Vector3(.38f, .42f, 1.50f), benchPad, bevel: .02f);
            Part(van, "InteriorBulkhead", new Vector3(0f, 1.56f, -.78f), new Vector3(1.84f, 1.48f, .10f), bodyDark, bevel: .01f);
            Part(van, "BayDomeLight", new Vector3(0f, 2.24f, -1.78f), new Vector3(.92f, .04f, .18f), bayGreen, bevel: .006f);
            var bayLight = new GameObject("BayInteriorLight").AddComponent<Light>();
            bayLight.gameObject.layer = IgnoreRaycastLayer;
            bayLight.transform.SetParent(van, false);
            bayLight.transform.localPosition = new Vector3(0f, 2.08f, -2.10f);
            bayLight.type = LightType.Point;
            bayLight.range = 6.5f;
            bayLight.intensity = 2.6f;
            bayLight.color = new Color(.35f, 1f, .62f);
            bayLight.shadows = LightShadows.None;

            // ---------------- 3. FRONT FASCIA, WINDHSHIELD, GRILLE & SWAT PUSH-BAR ----------------
            // Raked split ballistic windshield (-26.5 deg pitch matching hood->roof slope).
            Part(van, "WindshieldFrame", new Vector3(0f, 1.93f, 1.46f), new Vector3(1.94f, .76f, .08f), bodyDark, bevel: .015f, euler: new Vector3(-26.5f, 0f, 0f));
            Part(van, "WindshieldGlass_L", new Vector3(-.46f, 1.93f, 1.48f), new Vector3(.84f, .62f, .05f), glassTint, bevel: .008f, euler: new Vector3(-26.5f, 0f, 0f));
            Part(van, "WindshieldGlass_R", new Vector3(.46f, 1.93f, 1.48f), new Vector3(.84f, .62f, .05f), glassTint, bevel: .008f, euler: new Vector3(-26.5f, 0f, 0f));
            Part(van, "WindshieldCenterPost", new Vector3(0f, 1.93f, 1.49f), new Vector3(.08f, .66f, .07f), trimSteel, bevel: .006f, euler: new Vector3(-26.5f, 0f, 0f));
            Part(van, "SunVisorBrow", new Vector3(0f, 2.33f, 1.38f), new Vector3(2.06f, .10f, .28f), bodyDark, bevel: .015f, euler: new Vector3(12f, 0f, 0f));
            for (int c = -1; c <= 1; c++)
                Part(van, "RoofClearanceLED", new Vector3(c * .42f, 2.37f, 1.48f), new Vector3(.10f, .035f, .04f), amberLit, bevel: .004f);

            // Slatted tactical radiator grille + recessed surround + hood vent louvers.
            Part(van, "GrilleBox", new Vector3(0f, 1.02f, 2.66f), new Vector3(1.22f, .44f, .08f), bodyDark, bevel: .012f);
            for (int slat = 0; slat < 4; slat++)
                Part(van, "GrilleSlat", new Vector3(0f, .88f + slat * .09f, 2.70f), new Vector3(1.12f, .032f, .05f), gunmetal, bevel: .005f);
            Part(van, "HoodAirIntake", new Vector3(0f, 1.46f, 2.02f), new Vector3(.88f, .05f, .34f), bodyDark, bevel: .01f, euler: new Vector3(10f, 0f, 0f));

            // Quad LED headlights, bumper fog lamps & forward road illumination pool.
            for (int side = -1; side <= 1; side += 2)
            {
                Part(van, "HeadlightHousing", new Vector3(side * .82f, 1.02f, 2.66f), new Vector3(.34f, .20f, .08f), bodyDark, bevel: .01f);
                Part(van, "HeadlightLED", new Vector3(side * .82f, 1.02f, 2.70f), new Vector3(.28f, .13f, .04f), headlightGlow, bevel: .006f);
                Part(van, "CornerAmberMarker", new Vector3(side * 1.02f, 1.02f, 2.66f), new Vector3(.08f, .16f, .08f), amberLit, bevel: .005f);
                Part(van, "FogLamp", new Vector3(side * .72f, .54f, 2.74f), new Vector3(.18f, .10f, .06f), headlightGlow, bevel: .006f);
            }
            var headWash = new GameObject("HeadlightWash").AddComponent<Light>();
            headWash.gameObject.layer = IgnoreRaycastLayer;
            headWash.transform.SetParent(van, false);
            headWash.transform.localPosition = new Vector3(0f, .95f, 3.35f);
            headWash.type = LightType.Point;
            headWash.range = 13f;
            headWash.intensity = 3.6f;
            headWash.color = new Color(.94f, .97f, 1f);
            headWash.shadows = LightShadows.None;

            // Heavy steel SWAT front bumper + tubular push-bar + winch + twin crimson tow hooks.
            Part(van, "FrontSteelBumper", new Vector3(0f, .53f, 2.72f), new Vector3(2.26f, .22f, .26f), trimSteel, bevel: .02f);
            Part(van, "WinchDrum", new Vector3(0f, .64f, 2.79f), new Vector3(.38f, .16f, .18f), gunmetal, bevel: .012f);
            for (int side = -1; side <= 1; side += 2)
            {
                Part(van, "PushBarUpright", new Vector3(side * .44f, .86f, 2.84f), new Vector3(.08f, .62f, .14f), trimSteel, bevel: .012f);
                Part(van, "PushBarWrap", new Vector3(side * .84f, .96f, 2.79f), new Vector3(.045f, .34f, .05f), trimSteel, bevel: .008f);
                Part(van, "TowShackle", new Vector3(side * .56f, .40f, 2.83f), new Vector3(.08f, .12f, .08f), redLit, bevel: .008f);
            }
            Part(van, "PushBarUpperRail", new Vector3(0f, 1.14f, 2.86f), new Vector3(1.88f, .055f, .06f), gunmetal, bevel: .01f);
            Part(van, "PushBarMainRail", new Vector3(0f, .84f, 2.88f), new Vector3(1.76f, .065f, .07f), gunmetal, bevel: .01f);
            FrontHoodText(van, "FBI", new Vector3(0f, 1.38f, 2.66f), new Vector3(0f, 180f, 0f), .075f, new Color(.98f, .83f, .20f));

            // ---------------- 4. OPEN REAR RESCUE DOORS & EXTRACTION STEP ----------------
            Part(van, "RearStepBumper", new Vector3(0f, .52f, -2.66f), new Vector3(2.24f, .20f, .30f), trimSteel, bevel: .02f);
            Part(van, "RearExtractionStepRamp", new Vector3(0f, .38f, -2.92f), new Vector3(1.62f, .06f, .44f), gunmetal, bevel: .012f, euler: new Vector3(-16f, 0f, 0f));
            for (int side = -1; side <= 1; side += 2)
            {
                Part(van, "TailLightBezel", new Vector3(side * .97f, 1.00f, -2.56f), new Vector3(.18f, .36f, .06f), bodyDark, bevel: .01f);
                Part(van, "TailBrakeLED", new Vector3(side * .97f, 1.06f, -2.59f), new Vector3(.12f, .16f, .03f), tailRed, bevel: .004f);
                Part(van, "TailReverseLED", new Vector3(side * .97f, .90f, -2.59f), new Vector3(.12f, .09f, .03f), whiteDim, bevel: .004f);

                // Double rescue doors swung outward (+/- 112 deg) from rear door jambs.
                var doorPivot = WeaponModelFactory.Root(van, side < 0 ? "RearDoorPivot_L" : "RearDoorPivot_R");
                doorPivot.localPosition = new Vector3(side * .88f, 1.48f, -2.54f);
                doorPivot.localRotation = Quaternion.Euler(0f, side * -112f, 0f);
                Part(doorPivot, "RearDoorLeaf", new Vector3(-side * .43f, 0f, 0f), new Vector3(.84f, 1.34f, .09f), bodyArmor, bevel: .015f);
                Part(doorPivot, "RearDoorInnerCard", new Vector3(-side * .43f, -.04f, .048f), new Vector3(.74f, 1.12f, .025f), interiorDeck, bevel: .008f);
                Part(doorPivot, "RearDoorWindowFrame", new Vector3(-side * .43f, .34f, 0f), new Vector3(.42f, .30f, .11f), bodyDark, bevel: .008f);
                Part(doorPivot, "RearDoorWindowGlass", new Vector3(-side * .43f, .34f, 0f), new Vector3(.34f, .22f, .115f), glassTint, bevel: .004f);
                Part(doorPivot, "RearDoorGoldStripe", new Vector3(-side * .43f, -.22f, -.05f), new Vector3(.82f, .075f, .012f), liveryGold, bevel: .003f);
                Part(doorPivot, "RearDoorGrabHandle", new Vector3(-side * .74f, -.02f, .075f), new Vector3(.04f, .44f, .04f), chrome, bevel: .008f);
                if (side > 0)
                    FrontHoodText(doorPivot, "RESCUE", new Vector3(-.43f, -.36f, -.06f), Vector3.zero, .032f, new Color(.98f, .83f, .20f));
                else
                    FrontHoodText(doorPivot, "FBI", new Vector3(.43f, -.36f, -.06f), Vector3.zero, .040f, new Color(.98f, .83f, .20f));
            }

            // ---------------- 5. ROOF TACTICAL SUITE & FLASHING LIGHTBARS ----------------
            // Segmented aerodynamic primary roof lightbar (z = +1.02, y = 2.55).
            Part(van, "LightBarMount_L", new Vector3(-.76f, 2.44f, 1.02f), new Vector3(.18f, .08f, .24f), bodyDark, bevel: .008f);
            Part(van, "LightBarMount_R", new Vector3(.76f, 2.44f, 1.02f), new Vector3(.18f, .08f, .24f), bodyDark, bevel: .008f);
            Part(van, "LightBarChassis", new Vector3(0f, 2.51f, 1.02f), new Vector3(1.94f, .07f, .36f), trimSteel, bevel: .015f);
            Part(van, "LightBarCenterCap", new Vector3(0f, 2.56f, 1.02f), new Vector3(.30f, .11f, .36f), bodyDark, bevel: .012f);

            var redL = Part(van, "LightBar_RedOuter", new Vector3(-.70f, 2.56f, 1.02f), new Vector3(.48f, .13f, .32f), redLit, bevel: .018f);
            var redInnerL = Part(van, "LightBar_RedInner", new Vector3(-.30f, 2.56f, 1.02f), new Vector3(.28f, .12f, .32f), redLit, bevel: .014f);
            var whiteL = Part(van, "LightBar_TakeDownL", new Vector3(-.11f, 2.55f, 1.15f), new Vector3(.11f, .085f, .09f), whiteLit, bevel: .008f);
            var whiteR = Part(van, "LightBar_TakeDownR", new Vector3(.11f, 2.55f, 1.15f), new Vector3(.11f, .085f, .09f), whiteLit, bevel: .008f);
            var blueInnerR = Part(van, "LightBar_BlueInner", new Vector3(.30f, 2.56f, 1.02f), new Vector3(.28f, .12f, .32f), blueDim, bevel: .014f);
            var blueR = Part(van, "LightBar_BlueOuter", new Vector3(.70f, 2.56f, 1.02f), new Vector3(.48f, .13f, .32f), blueDim, bevel: .018f);
            flash.AddRed(redL.GetComponent<Renderer>(), redInnerL.GetComponent<Renderer>());
            flash.AddBlue(blueR.GetComponent<Renderer>(), blueInnerR.GetComponent<Renderer>());
            flash.AddWhite(whiteL.GetComponent<Renderer>(), whiteR.GetComponent<Renderer>());

            // Rear stern roof traffic advisor strobe bar (z = -2.44, y = 2.46).
            Part(van, "RearStrobeFrame", new Vector3(0f, 2.46f, -2.44f), new Vector3(1.60f, .08f, .12f), bodyDark, bevel: .01f);
            var rearRed = Part(van, "RearStrobe_Red", new Vector3(-.56f, 2.46f, -2.47f), new Vector3(.36f, .06f, .08f), redLit, bevel: .006f);
            var rearAmber = Part(van, "RearStrobe_Amber", new Vector3(0f, 2.46f, -2.47f), new Vector3(.56f, .05f, .08f), amberLit, bevel: .006f);
            var rearBlue = Part(van, "RearStrobe_Blue", new Vector3(.56f, 2.46f, -2.47f), new Vector3(.36f, .06f, .08f), blueDim, bevel: .006f);
            flash.AddRed(rearRed.GetComponent<Renderer>());
            flash.AddBlue(rearBlue.GetComponent<Renderer>());
            flash.AddAmber(rearAmber.GetComponent<Renderer>());

            // Roof tactical equipment: armored HVAC filtration unit, circular turret hatch, side roof rails, scene spots, twin whip antennas.
            Part(van, "RoofHvacUnit", new Vector3(0f, 2.49f, -.95f), new Vector3(1.18f, .16f, .96f), bodyDark, bevel: .025f);
            Part(van, "RoofHvacGrill", new Vector3(0f, 2.57f, -.95f), new Vector3(.96f, .03f, .72f), gunmetal, bevel: .006f);
            var hatch = WeaponModelFactory.Cylinder(van, "SwatRoofHatchRim", new Vector3(0f, 2.46f, .18f), .42f, .10f, "Gunmetal");
            hatch.GetComponent<Renderer>().sharedMaterial = trimSteel;
            var hatchLid = WeaponModelFactory.Cylinder(van, "SwatRoofHatchLid", new Vector3(0f, 2.52f, .18f), .35f, .05f, "Gunmetal");
            hatchLid.GetComponent<Renderer>().sharedMaterial = bodyDark;

            for (int side = -1; side <= 1; side += 2)
            {
                Part(van, "RoofRackRail", new Vector3(side * .94f, 2.47f, -.72f), new Vector3(.05f, .06f, 3.10f), gunmetal, bevel: .008f);
                Part(van, "RoofSceneLamp", new Vector3(side * .78f, 2.46f, 1.30f), new Vector3(.14f, .08f, .10f), bodyDark, bevel: .008f);
                Part(van, "RoofSceneLampLens", new Vector3(side * .78f, 2.46f, 1.35f), new Vector3(.10f, .055f, .02f), headlightGlow, bevel: .004f);

                // Flexing tactical HF/UHF whip comms antennas at roof rear corners.
                var whip = WeaponModelFactory.Cable(van, side < 0 ? "CommsWhip_L" : "CommsWhip_R", new[]
                {
                    new Vector3(side * .92f, 2.42f, -2.26f),
                    new Vector3(side * .93f, 2.86f, -2.32f),
                    new Vector3(side * .95f, 3.32f, -2.44f),
                    new Vector3(side * .96f, 3.68f, -2.58f)
                }, .018f, "Rubber");
                whip.sharedMaterial = gunmetal;
                Part(van, "AntennaSpringBase", new Vector3(side * .92f, 2.45f, -2.26f), new Vector3(.06f, .08f, .06f), chrome, bevel: .008f);
            }

            return van;
        }

        /// <summary>
        /// Builds the tactical FBI perimeter staging around the parked truck & gate approach
        /// (portable tripod halogen floodlights, pulsing emergency LED road flares, reflective traffic cones, flank barricades).
        /// </summary>
        public static void BuildRaidPerimeter(Transform parent, Vector3 gate, Vector3 inward, Vector3 along,
            RaidFlashVisual flash, List<GameObject> spawned, List<Light> flasherLights = null, bool compactForCutscene = false)
        {
            Material blackBase = FbiMat("ConeBase", new Color(.04f, .04f, .045f), 0f, .2f);
            Material coneOrange = FbiMat("ConeOrange", new Color(.98f, .34f, .04f), 0f, .45f, new Color(.22f, .05f, 0f));
            Material stripeWhite = FbiMat("ConeReflective", new Color(.96f, .96f, .96f), .1f, .75f, new Color(.25f, .25f, .25f));
            Material safetyYellow = FbiMat("TripodYellow", new Color(.96f, .75f, .10f), .2f, .48f);
            Material steelDark = FbiMat("PerimeterSteel", new Color(.14f, .15f, .18f), .75f, .45f);
            Material floodWhite = FbiEmissive("FloodLightLED", new Color(1f, .98f, .92f), new Color(4.8f, 4.5f, 3.8f));
            Material redLit = FbiEmissive("RedLit", new Color(1f, .12f, .08f), new Color(4.6f, .28f, .18f));
            Material redDim = FbiEmissive("RedDim", new Color(.26f, .03f, .03f), new Color(.18f, .01f, .01f));
            Material blueLit = FbiEmissive("BlueLit", new Color(.12f, .40f, 1f), new Color(.25f, 1.05f, 5.2f));
            Material blueDim = FbiEmissive("BlueDim", new Color(.03f, .07f, .25f), new Color(.01f, .04f, .22f));
            Material amberLit = FbiEmissive("AmberLit", new Color(1f, .64f, .08f), new Color(2.8f, 1.35f, .06f));

            void Track(GameObject go) { spawned?.Add(go); }

            // 1. Twin flank FBI Federal Cordon Barricades (kept wide at +/- 5.0m so the 8m gate corridor stays 100% open).
            if (!compactForCutscene)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 pos = gate - inward * 3.1f + along * (side * 5.0f);
                    Quaternion rot = Quaternion.LookRotation(-inward, Vector3.up) * Quaternion.Euler(0f, side * -18f, 0f);
                    var b = BuildBarricade(parent, pos, rot, steelDark, safetyYellow, blackBase, amberLit, flash);
                    Track(b);
                }
            }

            // 2. Portable FBI Telescoping Scene Floodlight Tripod(s) outside the gate aimed diagonally into the breach lane.
            int tripodCount = compactForCutscene ? 1 : 2;
            for (int i = 0; i < tripodCount; i++)
            {
                float side = i == 0 ? 1f : -1f;
                Vector3 pos = gate - inward * (compactForCutscene ? 5.6f : 4.8f) + along * (side * (compactForCutscene ? 3.8f : 4.3f));
                Vector3 aim = gate + Vector3.up * 1.1f;
                Vector3 dir = (aim - (pos + Vector3.up * 2.15f)).normalized;
                var tripod = BuildFloodlightTripod(parent, pos, Quaternion.LookRotation(dir, Vector3.up), steelDark, safetyYellow, floodWhite);
                Track(tripod);
            }

            // 3. Curving arc of reflective highway cones & alternating LED road flare pucks leading toward the open bay.
            Vector3[] coneOffsets = compactForCutscene
                ? new[]
                {
                    new Vector3(-3.4f, 0f, 3.2f), new Vector3(3.3f, 0f, 3.2f),
                    new Vector3(-3.9f, 0f, 5.2f), new Vector3(3.7f, 0f, 5.1f),
                }
                : new[]
                {
                    new Vector3(-3.3f, 0f, 2.5f), new Vector3(3.3f, 0f, 2.5f),
                    new Vector3(-3.9f, 0f, 4.4f), new Vector3(3.9f, 0f, 4.4f),
                    new Vector3(-4.3f, 0f, 6.4f), new Vector3(3.5f, 0f, 6.4f),
                };

            for (int i = 0; i < coneOffsets.Length; i++)
            {
                Vector3 worldCone = gate + along * coneOffsets[i].x - inward * coneOffsets[i].z;
                var cone = BuildTrafficCone(parent, worldCone, blackBase, coneOrange, stripeWhite);
                Track(cone);

                Vector3 flarePos = worldCone - along * (Mathf.Sign(coneOffsets[i].x) * .55f);
                bool redSide = i % 2 == 0;
                var puck = BuildRoadFlarePuck(parent, flarePos, steelDark, redSide ? redLit : blueDim, flash, redSide);
                Track(puck);
            }

            // Extra subtle ground-wash flasher light low beside flares during gameplay/cutscenes if caller tracks lights.
            if (flasherLights != null)
            {
                for (int i = 0; i < 2; i++)
                {
                    float side = i == 0 ? -1f : 1f;
                    var flareLight = new GameObject("RoadFlareGlowLight").AddComponent<Light>();
                    flareLight.gameObject.layer = IgnoreRaycastLayer;
                    flareLight.transform.SetParent(parent, false);
                    flareLight.transform.position = gate - inward * 4.5f + along * (side * 3.1f) + Vector3.up * .35f;
                    flareLight.type = LightType.Point;
                    flareLight.range = 9f;
                    flareLight.intensity = 3.2f;
                    flareLight.color = i == 0 ? new Color(1f, .15f, .1f) : new Color(.16f, .42f, 1f);
                    flareLight.shadows = LightShadows.None;
                    flasherLights.Add(flareLight);
                    Track(flareLight.gameObject);
                }
            }
        }

        /// <summary>Spawns volumetric breach explosion smoke & fiery spark burst at the blown gate (no solid marble spheres).</summary>
        public static void SpawnBreachVfx(Transform parent, Vector3 gate, Vector3 inward, Vector3 along, List<GameObject> spawned)
        {
            Material puffMat = Resources.Load<Material>("Vfx/Vfx_Puff");
            Material sparkMat = Resources.Load<Material>("Vfx/Vfx_Spark");

            // Expanding lingering dark/warm smoke cloud burst along the blown gate span.
            if (puffMat != null)
            {
                var smokeGo = new GameObject("BreachSmokeCloud");
                smokeGo.layer = IgnoreRaycastLayer;
                smokeGo.transform.SetParent(parent, false);
                smokeGo.transform.SetPositionAndRotation(gate + Vector3.up * 1.1f, Quaternion.Euler(-90f, 0f, 0f));
                var ps = smokeGo.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.playOnAwake = false; main.loop = false; main.duration = 2.5f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(3.4f, 5.4f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 4.6f);
                main.startSize = new ParticleSystem.MinMaxCurve(2.8f, 5.8f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(.24f, .24f, .26f, .92f), new Color(.48f, .44f, .40f, .88f));
                main.gravityModifier = -.08f;
                main.maxParticles = 90;
                var emission = ps.emission;
                emission.rateOverTime = 16f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 38) });
                var shape = ps.shape;
                shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(4.8f, 1.4f, 1.8f);
                var drag = ps.limitVelocityOverLifetime;
                drag.enabled = true; drag.limit = 1.6f; drag.dampen = .38f;
                var spin = ps.rotationOverLifetime;
                spin.enabled = true; spin.z = new ParticleSystem.MinMaxCurve(-.6f, .6f);
                var fade = ps.colorOverLifetime;
                fade.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(.8f, .82f, .85f), 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(.95f, .08f), new GradientAlphaKey(.72f, .6f), new GradientAlphaKey(0f, 1f) });
                fade.color = g;
                var pr = smokeGo.GetComponent<ParticleSystemRenderer>();
                pr.sharedMaterial = puffMat;
                pr.shadowCastingMode = ShadowCastingMode.Off; pr.receiveShadows = false;
                ps.Play(true);
                Object.Destroy(smokeGo, 8.5f);
                spawned?.Add(smokeGo);
            }

            // Brief fiery thermite/breach-charge spark fountain.
            if (sparkMat != null)
            {
                var sparkGo = new GameObject("BreachSparks");
                sparkGo.layer = IgnoreRaycastLayer;
                sparkGo.transform.SetParent(parent, false);
                sparkGo.transform.SetPositionAndRotation(gate + Vector3.up * 1.4f, Quaternion.LookRotation(Vector3.up));
                var ps = sparkGo.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.playOnAwake = false; main.loop = false; main.duration = 1.4f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(.55f, 1.15f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 14f);
                main.startSize = new ParticleSystem.MinMaxCurve(.14f, .34f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .78f, .25f), new Color(1f, .42f, .08f));
                main.gravityModifier = 1.35f;
                var emission = ps.emission;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 52) });
                var shape = ps.shape;
                shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Hemisphere;
                shape.radius = 1.2f;
                var pr = sparkGo.GetComponent<ParticleSystemRenderer>();
                pr.sharedMaterial = sparkMat;
                pr.renderMode = ParticleSystemRenderMode.Stretch;
                pr.lengthScale = 2.6f;
                pr.shadowCastingMode = ShadowCastingMode.Off; pr.receiveShadows = false;
                ps.Play(true);
                Object.Destroy(sparkGo, 3.2f);
                spawned?.Add(sparkGo);
            }

            var flash = new GameObject("BreachFlash").AddComponent<Light>();
            flash.gameObject.layer = IgnoreRaycastLayer;
            flash.transform.SetParent(parent, false);
            flash.transform.position = gate + Vector3.up * 2.2f + inward * 1.2f;
            flash.type = LightType.Point;
            flash.range = 42f;
            flash.intensity = 18f;
            flash.color = new Color(1f, .68f, .34f);
            flash.shadows = LightShadows.None;
            flash.gameObject.AddComponent<BreachPuff>();
            spawned?.Add(flash.gameObject);
        }

        /// <summary>
        /// Builds the upgraded glowing FBI extraction gate beacon at escapePoint: translucent additive emerald light pillar,
        /// ground halo pad + directional chevrons, twin low flanking strobe posts, and unobstructed EXIT signage.
        /// </summary>
        public static GameObject BuildEscapeBeacon(Transform parent, Vector3 escapePoint, Vector3 inward)
        {
            var beacon = WeaponModelFactory.Root(parent, "EscapeBeacon").gameObject;
            Vector3 outward = (-inward); outward.y = 0f;
            if (outward.sqrMagnitude < .01f) outward = Vector3.forward;
            beacon.transform.SetPositionAndRotation(escapePoint, Quaternion.LookRotation(outward.normalized, Vector3.up));

            Material steelDark = FbiMat("PerimeterSteel", new Color(.14f, .15f, .18f), .75f, .45f);
            Material emeraldSolid = FbiEmissive("ExitEmerald", new Color(.22f, 1f, .48f), new Color(.45f, 3.0f, 1.15f));
            Material beamInner = BeamMat(new Color(.35f, 1f, .58f, .38f));
            Material beamOuter = BeamMat(new Color(.16f, .95f, .46f, .16f));

            // 1. Ground Extraction Pad: concentric glowing emerald rings & chevrons pointing outward to the FBI truck.
            WeaponModelFactory.Ring(beacon.transform, "ExtractionHaloOuter", 1.85f, new Vector3(0f, .04f, 0f), "PressureLight", .08f, 32, new Vector3(90f, 0f, 0f));
            WeaponModelFactory.Ring(beacon.transform, "ExtractionHaloInner", 1.25f, new Vector3(0f, .045f, 0f), "PressureLight", .045f, 28, new Vector3(90f, 0f, 0f));
            foreach (var lr in beacon.GetComponentsInChildren<LineRenderer>(true))
                lr.sharedMaterial = emeraldSolid;
            for (int c = 0; c < 2; c++)
            {
                float zOff = -.65f + c * 1.15f;
                for (int side = -1; side <= 1; side += 2)
                    Part(beacon.transform, "ExtractionChevron", new Vector3(side * .28f, .05f, zOff), new Vector3(.68f, .025f, .14f), emeraldSolid, bevel: .004f, euler: new Vector3(0f, side * -38f, 0f));
            }

            // 2. Translucent Sky-Piercing Extraction Beam (no ugly opaque dark stick).
            if (beamOuter != null)
            {
                var outerShaft = Part(beacon.transform, "BeamOuterGlow", new Vector3(0f, 10f, 0f), new Vector3(1.10f, 10f, 1.10f), beamOuter, primitive: PrimitiveType.Cylinder);
                outerShaft.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                outerShaft.GetComponent<Renderer>().receiveShadows = false;
                var innerShaft = Part(beacon.transform, "BeamCoreGlow", new Vector3(0f, 11f, 0f), new Vector3(.28f, 11f, .28f), beamInner ?? emeraldSolid, primitive: PrimitiveType.Cylinder);
                innerShaft.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                innerShaft.GetComponent<Renderer>().receiveShadows = false;
            }
            else
            {
                Part(beacon.transform, "BeamFallback", new Vector3(0f, 11f, 0f), new Vector3(.24f, 11f, .24f), emeraldSolid, primitive: PrimitiveType.Cylinder);
            }

            // 3. Twin low flanking strobe pylon posts at +/- 2.6m (well clear of the central running path).
            for (int side = -1; side <= 1; side += 2)
            {
                Part(beacon.transform, "BeaconPostFoot", new Vector3(side * 2.65f, .05f, 0f), new Vector3(.36f, .10f, .36f), steelDark, bevel: .015f);
                Part(beacon.transform, "BeaconPostPole", new Vector3(side * 2.65f, .48f, 0f), new Vector3(.10f, .80f, .10f), steelDark, bevel: .012f);
                Part(beacon.transform, "BeaconPostStrobe", new Vector3(side * 2.65f, .94f, 0f), new Vector3(.16f, .18f, .16f), emeraldSolid, bevel: .02f);
            }

            // 4. Crisp Floating Overhead Extraction Signage (FaceCamera) raised clear of the truck lightbar underneath.
            var signGroup = new GameObject("ExitSignBoard");
            signGroup.layer = IgnoreRaycastLayer;
            signGroup.transform.SetParent(beacon.transform, false);
            signGroup.transform.localPosition = new Vector3(0f, 4.30f, 0f);
            signGroup.AddComponent<FaceCamera>();

            Part(signGroup.transform, "ExitBackingPlate", new Vector3(0f, -.12f, .08f), new Vector3(3.10f, 1.18f, .06f), steelDark, bevel: .02f);
            Part(signGroup.transform, "ExitAccentTop", new Vector3(0f, .44f, .05f), new Vector3(3.04f, .05f, .04f), emeraldSolid, bevel: .006f);
            Part(signGroup.transform, "ExitAccentBottom", new Vector3(0f, -.68f, .05f), new Vector3(3.04f, .05f, .04f), emeraldSolid, bevel: .006f);

            var exitMain = ReceiptWorldPresenter.Sign(signGroup.transform, "EXIT", new Vector3(0f, .09f, 0f), .13f, new Color(.35f, 1f, .52f));
            exitMain.gameObject.layer = IgnoreRaycastLayer;
            var exitSub = ReceiptWorldPresenter.Sign(signGroup.transform, "FBI EXTRACTION", new Vector3(0f, -.40f, 0f), .048f, new Color(.94f, .96f, .98f));
            exitSub.gameObject.layer = IgnoreRaycastLayer;

            var glow = new GameObject("ExitGlow").AddComponent<Light>();
            glow.gameObject.layer = IgnoreRaycastLayer;
            glow.transform.SetParent(beacon.transform, false);
            glow.transform.localPosition = Vector3.up * 2.1f;
            glow.type = LightType.Point;
            glow.range = 15f;
            glow.intensity = 5.2f;
            glow.color = new Color(.28f, 1f, .48f);
            glow.shadows = LightShadows.None;

            return beacon;
        }

        // ------------------------------------------------------------------------------------ Detail Builders

        private static void BuildSideDetails(Transform van, int side, Material bodyDark, Material trimSteel, Material gunmetal, Material chrome,
            Material glassTint, Material liveryGold, Material placardNavy, Material amberLit, Material redLit, Material blueLit, RaidFlashVisual flash)
        {
            float wallOut = side * 1.105f;
            float panelOut = side * 1.125f;

            // Slanted cab window behind A-pillar + 3 recessed ballistic crew gun-port windows along troop side.
            Part(van, "CabDoorWindowFrame", new Vector3(wallOut, 1.88f, .96f), new Vector3(.05f, .52f, .68f), bodyDark, bevel: .008f);
            Part(van, "CabDoorWindowGlass", new Vector3(wallOut + side * .01f, 1.88f, .96f), new Vector3(.045f, .42f, .56f), glassTint, bevel: .005f);
            Part(van, "B_PillarArmor", new Vector3(wallOut + side * .012f, 1.54f, .56f), new Vector3(.055f, 1.62f, .11f), bodyDark, bevel: .008f);

            // Large heavy-duty dual-arm tactical wing mirror.
            Part(van, "MirrorArmUpper", new Vector3(side * 1.24f, 1.86f, 1.32f), new Vector3(.24f, .032f, .035f), trimSteel, bevel: .005f);
            Part(van, "MirrorArmLower", new Vector3(side * 1.24f, 1.60f, 1.32f), new Vector3(.24f, .032f, .035f), trimSteel, bevel: .005f);
            Part(van, "MirrorHead", new Vector3(side * 1.34f, 1.73f, 1.30f), new Vector3(.09f, .32f, .16f), bodyDark, bevel: .015f);

            // Front cab door handle & 3 rear armored troop ballistic ports (gun slits).
            Part(van, "CabDoorHandle", new Vector3(panelOut + side * .02f, 1.28f, .70f), new Vector3(.045f, .05f, .16f), chrome, bevel: .006f);
            Part(van, "TroopDoorHandle", new Vector3(panelOut + side * .02f, 1.28f, .34f), new Vector3(.045f, .05f, .16f), chrome, bevel: .006f);
            for (int w = 0; w < 3; w++)
            {
                float zPort = -.02f - w * .84f;
                Part(van, "TroopPortBezel", new Vector3(wallOut + side * .005f, 1.92f, zPort), new Vector3(.05f, .32f, .52f), bodyDark, bevel: .008f);
                Part(van, "TroopPortGlass", new Vector3(wallOut + side * .014f, 1.92f, zPort), new Vector3(.04f, .21f, .40f), glassTint, bevel: .004f);
                Part(van, "TroopPortBar", new Vector3(wallOut + side * .02f, 1.92f, zPort), new Vector3(.03f, .24f, .035f), gunmetal, bevel: .004f);
            }

            // Gold & Navy tactical Federal livery stripes + beveled FBI insignia placard.
            Part(van, "GoldWaistStripe", new Vector3(panelOut, 1.18f, -.20f), new Vector3(.025f, .07f, 4.18f), liveryGold, bevel: .004f);
            Part(van, "LowerSideAccentBar", new Vector3(panelOut, 1.07f, -.20f), new Vector3(.02f, .035f, 4.18f), placardNavy, bevel: .004f);

            // Backed federal FBI badge placard (centered cleanly at z = -0.62, y = 1.54).
            Part(van, "FbiPlacardBack", new Vector3(panelOut, 1.54f, -.62f), new Vector3(.032f, .62f, 1.88f), placardNavy, bevel: .008f);
            Part(van, "FbiPlacardGoldTrimTop", new Vector3(panelOut + side * .008f, 1.83f, -.62f), new Vector3(.024f, .032f, 1.84f), liveryGold, bevel: .003f);
            Part(van, "FbiPlacardGoldTrimBot", new Vector3(panelOut + side * .008f, 1.25f, -.62f), new Vector3(.024f, .032f, 1.84f), liveryGold, bevel: .003f);

            // Stylized layered Federal shield emblem ahead of "FBI".
            float zShield = .04f;
            Part(van, "FbiShieldRim", new Vector3(panelOut + side * .012f, 1.56f, zShield), new Vector3(.024f, .31f, .26f), liveryGold, bevel: .012f);
            Part(van, "FbiShieldCore", new Vector3(panelOut + side * .018f, 1.56f, zShield), new Vector3(.022f, .23f, .19f), placardNavy, bevel: .01f);
            Part(van, "FbiShieldStar", new Vector3(panelOut + side * .024f, 1.57f, zShield), new Vector3(.02f, .11f, .11f), liveryGold, bevel: .004f, euler: new Vector3(45f, 0f, 0f));

            // Bold crisp "FBI" & "RESCUE // SWAT" subline stacked cleanly without overlap.
            float textX = panelOut + side * .028f;
            Quaternion textRot = Quaternion.Euler(0f, side > 0 ? -90f : 90f, 0f);
            var fbiText = ReceiptWorldPresenter.Sign(van, "FBI", new Vector3(textX, 1.62f, -.76f), .088f, new Color(1f, .86f, .18f));
            fbiText.transform.localRotation = textRot;
            fbiText.gameObject.layer = IgnoreRaycastLayer;

            var subText = ReceiptWorldPresenter.Sign(van, "RESCUE // SWAT", new Vector3(textX, 1.33f, -.62f), .024f, new Color(.92f, .94f, .98f));
            subText.transform.localRotation = textRot;
            subText.gameObject.layer = IgnoreRaycastLayer;

            // Side-mounted emergency strobe pods on lower front fender & upper rear flank.
            var fenderStrobe = Part(van, "SideFenderStrobe", new Vector3(panelOut + side * .01f, 1.04f, 2.38f), new Vector3(.03f, .06f, .15f), side < 0 ? redLit : amberLit, bevel: .004f);
            var rearUpperStrobe = Part(van, "SideRearStrobe", new Vector3(panelOut + side * .01f, 2.24f, -2.30f), new Vector3(.03f, .07f, .18f), side < 0 ? redLit : blueLit, bevel: .005f);
            if (side < 0) flash.AddRed(fenderStrobe.GetComponent<Renderer>(), rearUpperStrobe.GetComponent<Renderer>());
            else flash.AddBlue(rearUpperStrobe.GetComponent<Renderer>());
            Part(van, "SideRearMarkerRed", new Vector3(panelOut + side * .006f, .92f, -2.44f), new Vector3(.025f, .05f, .11f), redLit, bevel: .004f);
        }

        private static void BuildWheel(Transform van, int side, float z, Material rubber, Material rim, Material chrome)
        {
            var w = WeaponModelFactory.Root(van, side < 0 ? $"Wheel_L_{z:F1}" : $"Wheel_R_{z:F1}");
            w.localPosition = new Vector3(side * 1.02f, .45f, z);
            w.localRotation = Quaternion.Euler(0f, 0f, side > 0 ? -90f : 90f);

            // Wide treaded tactical tire profile with an open center well so the metallic alloy rim & spokes show cleanly.
            var tire = WeaponModelFactory.Lathe(w, "FBI_TireTread", new[]
            {
                new Vector2(.26f, -.06f),
                new Vector2(.28f, -.165f),
                new Vector2(.40f, -.165f),
                new Vector2(.445f, -.13f),
                new Vector2(.45f, -.04f),
                new Vector2(.438f, 0f),
                new Vector2(.45f, .04f),
                new Vector2(.445f, .13f),
                new Vector2(.40f, .165f),
                new Vector2(.28f, .165f),
                new Vector2(.26f, .08f)
            }, "Rubber", sides: 24);
            tire.GetComponent<Renderer>().sharedMaterial = rubber;

            // Deep-dish heavy alloy outer rim + radial tactical spokes & chrome lug hardware facing outward (+local Y).
            var rimMesh = WeaponModelFactory.Lathe(w, "FBI_AlloyRim", new[]
            {
                new Vector2(.26f, .08f),
                new Vector2(.28f, .165f),
                new Vector2(.25f, .172f),
                new Vector2(.20f, .115f),
                new Vector2(.09f, .120f),
                new Vector2(.07f, .168f),
                new Vector2(0f, .172f)
            }, "Gunmetal", sides: 24);
            rimMesh.GetComponent<Renderer>().sharedMaterial = rim;

            // 6 sculpted alloy spokes + 6 chrome lug nuts + center locking hub cap.
            for (int spoke = 0; spoke < 6; spoke++)
            {
                float deg = spoke * 60f;
                float rad = deg * Mathf.Deg2Rad;
                Part(w, "AlloySpoke", new Vector3(Mathf.Cos(rad) * .165f, .148f, Mathf.Sin(rad) * .165f),
                    new Vector3(.155f, .026f, .048f), rim, bevel: .004f, euler: new Vector3(0f, -deg, 0f));

                float lugRad = (deg + 30f) * Mathf.Deg2Rad;
                Part(w, "WheelLug", new Vector3(Mathf.Cos(lugRad) * .115f, .155f, Mathf.Sin(lugRad) * .115f),
                    new Vector3(.026f, .045f, .026f), chrome, bevel: .004f);
            }
            Part(w, "HubLockCap", new Vector3(0f, .178f, 0f), new Vector3(.12f, .045f, .12f), chrome, bevel: .008f, primitive: PrimitiveType.Cylinder);
        }

        private static void BuildFenderArch(Transform van, int side, float zCenter, float tireRadius, Material archMat)
        {
            float r = tireRadius + .14f;
            float x = side * 1.11f;
            // 5-segment rugged flat-top armored flare arch cleanly wrapping each tire without clipping.
            Part(van, "ArchFrontEdge", new Vector3(x, .58f, zCenter + r * .88f), new Vector3(.18f, .34f, .12f), archMat, bevel: .012f, euler: new Vector3(-22f, 0f, 0f));
            Part(van, "ArchFrontSlope", new Vector3(x, .86f, zCenter + r * .60f), new Vector3(.19f, .11f, .38f), archMat, bevel: .012f, euler: new Vector3(-38f, 0f, 0f));
            Part(van, "ArchCrown", new Vector3(x, 1.00f, zCenter), new Vector3(.19f, .10f, .52f), archMat, bevel: .012f);
            Part(van, "ArchRearSlope", new Vector3(x, .86f, zCenter - r * .60f), new Vector3(.19f, .11f, .38f), archMat, bevel: .012f, euler: new Vector3(38f, 0f, 0f));
            Part(van, "ArchRearEdge", new Vector3(x, .58f, zCenter - r * .88f), new Vector3(.18f, .34f, .12f), archMat, bevel: .012f, euler: new Vector3(22f, 0f, 0f));
        }

        private static GameObject BuildFloodlightTripod(Transform parent, Vector3 at, Quaternion headRot,
            Material steel, Material yellow, Material ledWhite)
        {
            var root = WeaponModelFactory.Root(parent, "FBI_SceneFloodlight").gameObject;
            root.transform.position = at;

            // Tripod splayed legs on ground.
            for (int l = 0; l < 3; l++)
            {
                float yaw = l * 120f;
                var legPivot = WeaponModelFactory.Root(root.transform, "TripodLeg");
                legPivot.localPosition = new Vector3(0f, .78f, 0f);
                legPivot.localRotation = Quaternion.Euler(28f, yaw, 0f);
                Part(legPivot, "LegTube", new Vector3(0f, -.44f, 0f), new Vector3(.045f, .90f, .045f), steel, bevel: .006f);
            }
            Part(root.transform, "TripodCollar", new Vector3(0f, .78f, 0f), new Vector3(.12f, .12f, .12f), yellow, bevel: .01f);
            Part(root.transform, "MastPole", new Vector3(0f, 1.46f, 0f), new Vector3(.055f, 1.38f, .055f), yellow, bevel: .006f);

            var head = WeaponModelFactory.Root(root.transform, "FloodHead");
            head.position = at + Vector3.up * 2.15f;
            head.rotation = headRot;
            Part(head, "Crossbar", Vector3.zero, new Vector3(.64f, .05f, .06f), steel, bevel: .006f);
            for (int h = -1; h <= 1; h += 2)
            {
                Part(head, "LampCasing", new Vector3(h * .20f, .08f, 0f), new Vector3(.26f, .18f, .11f), yellow, bevel: .012f);
                Part(head, "LampLens", new Vector3(h * .20f, .08f, .06f), new Vector3(.20f, .12f, .02f), ledWhite, bevel: .004f);
            }
            var tripodWash = new GameObject("FloodSpotLight").AddComponent<Light>();
            tripodWash.gameObject.layer = IgnoreRaycastLayer;
            tripodWash.transform.SetParent(head, false);
            tripodWash.transform.localPosition = new Vector3(0f, .08f, .18f);
            tripodWash.type = LightType.Spot;
            tripodWash.spotAngle = 72f;
            tripodWash.innerSpotAngle = 38f;
            tripodWash.range = 16f;
            tripodWash.intensity = 10f;
            tripodWash.color = new Color(1f, .97f, .90f);
            tripodWash.shadows = LightShadows.None;
            return root;
        }

        private static GameObject BuildBarricade(Transform parent, Vector3 at, Quaternion rot,
            Material steel, Material yellow, Material blackBase, Material amberLit, RaidFlashVisual flash)
        {
            var root = WeaponModelFactory.Root(parent, "FBI_CordonBarricade").gameObject;
            root.transform.SetPositionAndRotation(at, rot);

            for (int side = -1; side <= 1; side += 2)
            {
                Part(root.transform, "BarricadeFoot", new Vector3(side * .92f, .04f, 0f), new Vector3(.14f, .08f, .72f), blackBase, bevel: .01f);
                Part(root.transform, "BarricadeLeg", new Vector3(side * .92f, .52f, 0f), new Vector3(.06f, .96f, .07f), steel, bevel: .008f);
                var beacon = Part(root.transform, "BarricadeFlasher", new Vector3(side * .92f, 1.06f, 0f), new Vector3(.11f, .10f, .09f), amberLit, bevel: .01f);
                flash?.AddAmber(beacon.GetComponent<Renderer>());
            }
            Part(root.transform, "BarricadeUpperBoard", new Vector3(0f, .84f, 0f), new Vector3(2.10f, .24f, .06f), yellow, bevel: .01f);
            Part(root.transform, "BarricadeLowerBoard", new Vector3(0f, .48f, 0f), new Vector3(2.10f, .16f, .05f), blackBase, bevel: .008f);
            for (int stripe = -2; stripe <= 2; stripe++)
                Part(root.transform, "HazardSlash", new Vector3(stripe * .38f, .84f, 0f), new Vector3(.12f, .245f, .068f), blackBase, bevel: .004f, euler: new Vector3(0f, 0f, -24f));

            return root;
        }

        private static GameObject BuildTrafficCone(Transform parent, Vector3 at, Material baseMat, Material orange, Material whiteCollar)
        {
            var root = WeaponModelFactory.Root(parent, "FBI_TrafficCone").gameObject;
            root.transform.position = at;
            Part(root.transform, "ConeFoot", new Vector3(0f, .025f, 0f), new Vector3(.42f, .05f, .42f), baseMat, bevel: .012f);

            var cone = WeaponModelFactory.Lathe(root.transform, "FBI_ConeBody", new[]
            {
                new Vector2(0f, .04f),
                new Vector2(.15f, .04f),
                new Vector2(.095f, .34f),
                new Vector2(.082f, .48f),
                new Vector2(.055f, .64f),
                new Vector2(.045f, .66f),
                new Vector2(0f, .66f)
            }, "Rubber", sides: 14);
            cone.GetComponent<Renderer>().sharedMaterial = orange;

            var collar = WeaponModelFactory.Lathe(root.transform, "FBI_ConeCollar", new[]
            {
                new Vector2(.097f, .34f),
                new Vector2(.084f, .48f)
            }, "Rubber", sides: 14);
            collar.GetComponent<Renderer>().sharedMaterial = whiteCollar;
            return root;
        }

        private static GameObject BuildRoadFlarePuck(Transform parent, Vector3 at, Material rimMat, Material ledMat, RaidFlashVisual flash, bool isRed)
        {
            var root = WeaponModelFactory.Root(parent, "FBI_RoadFlare").gameObject;
            root.transform.position = at;
            Part(root.transform, "FlareBody", new Vector3(0f, .025f, 0f), new Vector3(.16f, .05f, .16f), rimMat, bevel: .008f, primitive: PrimitiveType.Cylinder);
            var ring = Part(root.transform, "FlareLED", new Vector3(0f, .055f, 0f), new Vector3(.12f, .025f, .12f), ledMat, bevel: .004f, primitive: PrimitiveType.Cylinder);
            if (flash != null)
            {
                if (isRed) flash.AddRed(ring.GetComponent<Renderer>());
                else flash.AddBlue(ring.GetComponent<Renderer>());
            }
            return root;
        }

        // ------------------------------------------------------------------------------------ Low-Level Helpers

        private static Transform SidePrism(Transform parent, string name, Vector2[] zyPoints, float width, string matKey)
        {
            return SidePrism(parent, name, zyPoints, width, WeaponModelFactory.Material(matKey));
        }

        private static Transform SidePrism(Transform parent, string name, Vector2[] zyPoints, float width, Material mat)
        {
            var flipped = new Vector2[zyPoints.Length];
            for (int i = 0; i < zyPoints.Length; i++) flipped[i] = new Vector2(-zyPoints[i].x, zyPoints[i].y);
            var t = WeaponModelFactory.Shape(parent, "FBI_Hull_" + name, flipped, width, "Rubber");
            t.localRotation = Quaternion.Euler(0f, 90f, 0f);
            t.GetComponent<Renderer>().sharedMaterial = mat;
            return t;
        }

        private static GameObject Part(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat,
            float bevel = .008f, Vector3 euler = default, PrimitiveType primitive = PrimitiveType.Cube)
        {
            if (primitive == PrimitiveType.Cube)
            {
                var t = WeaponModelFactory.Box(parent, name, localPos, scale, "Rubber", bevel, euler);
                t.GetComponent<Renderer>().sharedMaterial = mat;
                return t.gameObject;
            }
            var go = GameObject.CreatePrimitive(primitive);
            go.name = name;
            go.layer = IgnoreRaycastLayer;
            var col = go.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Object.Destroy(col);
                else Object.DestroyImmediate(col);
            }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static void FrontHoodText(Transform parent, string text, Vector3 localPos, Vector3 euler, float size, Color color)
        {
            var tm = ReceiptWorldPresenter.Sign(parent, text, localPos, size, color);
            tm.transform.localRotation = Quaternion.Euler(euler);
            tm.gameObject.layer = IgnoreRaycastLayer;
        }

        private static Material FbiMat(string key, Color baseColor, float metallic, float smoothness, Color? emission = null)
        {
            string fullKey = "FBI_" + key;
            if (CustomMats.TryGetValue(fullKey, out var cached) && cached != null) return cached;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var m = new Material(shader) { name = fullKey };
            m.SetColor("_BaseColor", baseColor);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            CustomMats[fullKey] = m;
            return m;
        }

        private static Material FbiEmissive(string key, Color baseColor, Color hdrEmission)
            => FbiMat(key, baseColor, metallic: .1f, smoothness: .82f, emission: hdrEmission);

        private static Material BeamMat(Color tint)
        {
            string key = $"Beam_{tint.r:F2}_{tint.g:F2}_{tint.b:F2}_{tint.a:F2}";
            if (CustomMats.TryGetValue(key, out var cached) && cached != null) return cached;
            if (_beamSource == null) _beamSource = Resources.Load<Material>("WeaponPolish/M_Beam");
            if (_beamSource == null) return null;
            var m = new Material(_beamSource) { name = "FBI_" + key };
            m.SetColor("_BaseColor", tint);
            m.SetColor("_Color", tint);
            CustomMats[key] = m;
            return m;
        }
    }

    /// <summary>
    /// Animates the FBI truck roof lightbar, traffic advisor, and perimeter LED road flares.
    /// Runs automatically in Update() during live matches, or can be scrubbed deterministically by MatchCutsceneDirector.
    /// </summary>
    public sealed class RaidFlashVisual : MonoBehaviour
    {
        private readonly List<Renderer> _reds = new List<Renderer>();
        private readonly List<Renderer> _blues = new List<Renderer>();
        private readonly List<Renderer> _whites = new List<Renderer>();
        private readonly List<Renderer> _ambers = new List<Renderer>();

        private Material _redLit, _redDim, _blueLit, _blueDim, _whiteLit, _whiteDim, _amberLit, _amberDim;
        private bool _externalControl;
        private int _lastMask = -1;

        public void ConfigureMaterials(Material redLit, Material redDim, Material blueLit, Material blueDim,
            Material whiteLit, Material whiteDim, Material amberLit, Material amberDim)
        {
            _redLit = redLit; _redDim = redDim;
            _blueLit = blueLit; _blueDim = blueDim;
            _whiteLit = whiteLit; _whiteDim = whiteDim;
            _amberLit = amberLit; _amberDim = amberDim;
        }

        public void AddRed(params Renderer[] list) { foreach (var r in list) if (r != null) _reds.Add(r); }
        public void AddBlue(params Renderer[] list) { foreach (var r in list) if (r != null) _blues.Add(r); }
        public void AddWhite(params Renderer[] list) { foreach (var r in list) if (r != null) _whites.Add(r); }
        public void AddAmber(params Renderer[] list) { foreach (var r in list) if (r != null) _ambers.Add(r); }

        /// <summary>Drives lightbar state manually from a cutscene timeline clock (disables self Update).</summary>
        public void DriveAt(float t, bool active)
        {
            _externalControl = true;
            ApplyPattern(t, active);
        }

        private void Update()
        {
            if (!_externalControl) ApplyPattern(Time.time, true);
        }

        private void ApplyPattern(float t, bool active)
        {
            // Law-enforcement wig-wag pulse: left red double-pulse, then right blue double-pulse, alternating takedown whites.
            int mask = 0;
            if (active)
            {
                float cyc = Mathf.Repeat(t * 2.2f, 1f);
                bool redOn = (cyc < .18f) || (cyc > .26f && cyc < .44f);
                bool blueOn = (cyc > .50f && cyc < .68f) || (cyc > .76f && cyc < .94f);
                bool whiteOn = (cyc > .10f && cyc < .20f) || (cyc > .60f && cyc < .70f);
                bool amberOn = Mathf.Repeat(t * 1.4f, 1f) < .55f;
                mask = (redOn ? 1 : 0) | (blueOn ? 2 : 0) | (whiteOn ? 4 : 0) | (amberOn ? 8 : 0);
            }
            if (mask == _lastMask) return;
            _lastMask = mask;

            Swap(_reds, (mask & 1) != 0 ? _redLit : _redDim);
            Swap(_blues, (mask & 2) != 0 ? _blueLit : _blueDim);
            Swap(_whites, (mask & 4) != 0 ? _whiteLit : _whiteDim);
            Swap(_ambers, (mask & 8) != 0 ? _amberLit : _amberDim);
        }

        private static void Swap(List<Renderer> list, Material mat)
        {
            if (mat == null) return;
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null) list[i].sharedMaterial = mat;
        }
    }
}
