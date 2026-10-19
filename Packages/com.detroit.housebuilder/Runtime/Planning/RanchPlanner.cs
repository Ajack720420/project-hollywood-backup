using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    /// <summary>
    /// Detroit brick ranch (docs/RANCH_SPEC.md). Produces a HousePlan: footprint on the 0.20 m grid,
    /// facade grammar, openings on a single head line, stoops, roof style, chimney, details.
    /// </summary>
    public static class RanchPlanner
    {
        const float BU = DetroitDims.BU;

        public class Context
        {
            public PropertySpec spec;
            public LotPlan lot;
            public RanchArchetype archetype;
            public DetRandom rng;
            public RoofPlan keepRoof;
            public KitCatalog kit;
            public List<ValidationIssue> issues = new List<ValidationIssue>();
            public float garageDepthNeeded;
        }

        class Zone
        {
            public string kind;
            public string family;
            public float openingW;
            public float min;
            public float width;
            public float start;
        }

        public static float DriveWidthFor(PropertySpec s) => s.driveway == DrivewayMaterial.TwoStrip ? 2.2f : DetroitDims.DriveWidth;

        /// <summary>Narrowest ranch the planner builds (about 20 ft).</summary>
        public const float MinHouseWidth = 6.0f;

        public static HousePlan Plan(Context c)
        {
            var s = c.spec;
            var a = c.archetype ?? RanchArchetype.Default;
            var r = c.rng;
            var lot = c.lot;
            var h = new HousePlan { type = HouseType.DetroitRanch };

            // ------------------------------------------------------------------ footprint
            float side = s.sideSetback > 0f ? s.sideSetback : a.sideSetback;
            bool hasDrive = lot.drivewaySide != DrivewaySide.None;
            float driveZone = hasDrive ? DriveWidthFor(s) + a.driveClearanceToHouse + a.driveEdgeToLotLine : side;
            float wMax = DetroitDims.SnapDown(lot.width - side - driveZone, BU);

            RanchVariant v = s.ranchVariant;
            if (v == RanchVariant.Random)
            {
                var vars = new List<RanchVariant>();
                var ws = new List<float>();
                if (wMax >= a.classicWidth.x) { vars.Add(RanchVariant.ClassicHip); ws.Add(a.weightClassicHip); vars.Add(RanchVariant.SideGable); ws.Add(a.weightSideGable); }
                if (wMax >= a.narrowWidth.x)
                {
                    vars.Add(RanchVariant.NarrowHip);
                    // wide lots almost always carry the broad-front ranch
                    ws.Add(a.weightNarrowHip * (lot.width >= a.wideLotWidth && wMax >= a.classicWidth.x ? a.narrowOnWideLotFactor : 1f));
                }
                v = vars.Count > 0 ? vars[r.WeightedIndex(ws)] : RanchVariant.NarrowHip;
            }
            h.variant = v;
            bool narrow = v == RanchVariant.NarrowHip;
            Vector2 wr = narrow ? a.narrowWidth : a.classicWidth;
            float[] depths = narrow ? a.narrowDepths : a.classicDepths;

            float W;
            if (s.houseWidth > 0f) W = DetroitDims.Snap(s.houseWidth, BU);
            else
            {
                float hi = Mathf.Min(wr.y, wMax);
                float lo = Mathf.Min(wr.x, hi);
                int steps = Mathf.Max(0, Mathf.RoundToInt((hi - lo) / BU));
                W = lo + BU * r.Range(0, steps + 1);
            }
            if (W > wMax + 1e-3f)
                c.issues.Add(new ValidationIssue(IssueSeverity.Warning, "R-SITE-2", $"House width {W:F1} m exceeds the {wMax:F1} m available on a {lot.width:F2} m lot with this driveway."));
            W = Mathf.Max(W, MinHouseWidth);

            float fs = s.frontSetback > 0f ? s.frontSetback : DetroitDims.Snap(a.defaultFrontSetback + r.Range(-0.6f, 0.6f), 0.1f);
            float D;
            if (s.houseDepth > 0f) D = DetroitDims.Snap(s.houseDepth, BU);
            else
            {
                var ok = new List<float>();
                float backNeed = Mathf.Max(9.1f, c.garageDepthNeeded);
                foreach (var d in depths) if (fs + d + backNeed <= lot.depth) ok.Add(d);
                D = ok.Count > 0 ? r.Pick(ok) : depths[0];
            }

            h.width = W;
            h.depth = D;
            h.z = fs;
            if (lot.drivewaySide == DrivewaySide.Left) h.x = DetroitDims.Snap(lot.width - side - W, 0.1f);
            else if (lot.drivewaySide == DrivewaySide.Right) h.x = side;
            else h.x = DetroitDims.Snap((lot.width - W) * 0.5f, 0.1f);

            h.ffl = a.ffl;
            h.plate = a.ffl + a.plateAboveFfl;
            h.foundationTop = a.foundationBand;
            h.houseNumber = r.Range(8000, 21000);

            // ------------------------------------------------------------------ roof
            h.roof = PlanRoof(c, v, W, D);

            // ------------------------------------------------------------------ brick + limestone accent
            h.sillType = s.accent == AccentChoice.LimestoneSills ? "lime" : (r.Chance(a.limestoneSillChance) ? "lime" : "brick");
            switch (s.accent)
            {
                case AccentChoice.None:
                case AccentChoice.LimestoneSills: h.accent = "none"; break;
                case AccentChoice.LimestoneWainscot: h.accent = "wainscot"; break;
                case AccentChoice.LimestoneEntry: h.accent = "entry"; break;
                case AccentChoice.WaterTable: h.accent = "watertable"; break;
                default: h.accent = RanchArchetype.Pick(r, a.accents); break;
            }
            if (h.accent != "none") h.sillType = "lime";   // limestone accents come with limestone sills

            // ------------------------------------------------------------------ security / condition
            bool boarded = s.condition == PropertyCondition.Distressed && r.Chance(0.5f);
            h.boarded = boarded;
            float barsChance;
            switch (s.security)
            {
                case SecurityChoice.None: barsChance = 0f; break;
                case SecurityChoice.SecurityDoor: barsChance = 0f; break;
                case SecurityChoice.DoorAndBars: barsChance = 1f; break;
                default:
                    barsChance = s.condition == PropertyCondition.Renovated ? 0f : s.condition == PropertyCondition.WellMaintained ? 0.08f :
                        s.condition == PropertyCondition.Average ? 0.15f : s.condition == PropertyCondition.Aged ? 0.3f : 0.35f;
                    break;
            }
            bool bars = !boarded && r.Chance(barsChance);
            bool awnings = s.windowAwnings || (!boarded && r.Chance(a.windowAwningChance));

            // ------------------------------------------------------------------ front facade
            string picFam = s.pictureWindow == PictureWindowChoice.W240 ? "PIC3_24" : s.pictureWindow == PictureWindowChoice.W320 ? "PIC3_32" :
                s.pictureWindow == PictureWindowChoice.W280 ? "PIC3_28" : RanchArchetype.Pick(r, a.pictureWindows);
            string bedFam;
            switch (s.bedroomWindows)
            {
                case BedWindowChoice.DoubleHungPair: bedFam = "DH2_16"; break;
                case BedWindowChoice.DoubleHung: bedFam = "DH_10"; break;
                case BedWindowChoice.Slider: bedFam = "SL_16"; break;
                case BedWindowChoice.HighRibbon: bedFam = r.Chance(0.6f) ? "RB_16" : "RB_20"; break;
                default: bedFam = RanchArchetype.Pick(r, a.bedWindows); break;
            }

            // stoop + cover + doors
            string stoopKind;
            switch (s.porch)
            {
                case PorchChoice.ConcreteStoop: stoopKind = "Concrete"; break;
                case PorchChoice.BrickStoop: stoopKind = "Brick"; break;
                case PorchChoice.BrickCheekStoop: stoopKind = "BrickCheek"; break;
                default: stoopKind = RanchArchetype.Pick(r, a.stoops); break;
            }
            string cover = s.porch == PorchChoice.IronColumnCanopy ? "canopy" : s.porch == PorchChoice.AwningStoop ? "awning" : RanchArchetype.Pick(r, a.covers);
            float stoopW = r.Chance(0.5f) ? 1.8f : (r.Chance(0.5f) ? 1.6f : 2.0f);
            float stoopD = r.Chance(0.6f) ? 1.4f : 1.2f;
            int risers = RisersFor(h.ffl);

            List<string> seq = PickFrontSequence(r, v, W);
            if (r.Chance(0.5f)) seq.Reverse();
            List<Zone> zones = FitFront(seq, W, picFam, bedFam, stoopW, out picFam, out bedFam, out stoopW);
            float u = 0f;
            foreach (var z in zones) { z.start = u; u += z.width; }

            Opening door = null;
            foreach (var z in zones)
            {
                float center = DetroitDims.Snap(z.start + z.width * 0.5f, 0.1f);
                if (z.kind == "ENTRY")
                {
                    door = AddOpening(h, Facade.Front, OpeningKind.Door, "DOOR_FRONT", center, h.ffl, "entry");
                }
                else if (z.kind == "LIVING")
                {
                    AddWindow(h, Facade.Front, z.family, center, "living", false, awnings, r);
                }
                else
                {
                    AddWindow(h, Facade.Front, z.family, center, "bed", bars, awnings, r);
                }
            }

            // front door, storm/security, stoop
            string doorStyle = RanchArchetype.Pick(r, a.frontDoors);
            h.frontDoor = "DHB_Door_Front_" + doorStyle;
            string storm = s.security == SecurityChoice.None ? RanchArchetype.Pick(r, new List<WeightedString> { new WeightedString("Storm", 0.6f), new WeightedString("none", 0.4f) })
                : (s.security == SecurityChoice.SecurityDoor || s.security == SecurityChoice.DoorAndBars) ? "Security" : RanchArchetype.Pick(r, a.stormDoors);
            h.stormDoor = storm == "Security" ? "DHB_Door_Security_W100" : storm == "Storm" ? "DHB_Door_Storm_W100" : null;
            if (door != null)
            {
                var st = h.frontStoop;
                st.enabled = true;
                st.facade = Facade.Front;
                st.u = door.u;
                st.width = stoopW;
                st.depth = stoopD;
                st.risers = risers;
                st.run = (risers - 1) * DetroitDims.Tread;
                st.piece = $"DHB_Stoop_{stoopKind}_W{DetroitDims.Cm(stoopW)}_D{DetroitDims.Cm(stoopD)}_R{risers}";
                float railRoll = r.Value;
                bool both = railRoll < 0.55f || cover == "canopy";
                bool one = !both && railRoll < 0.80f;
                bool leftSide = r.Chance(0.5f);
                st.railLeft = both || (one && leftSide);
                st.railRight = both || (one && !leftSide);
                st.stairRailLeft = st.railLeft && risers >= 2;
                st.stairRailRight = st.railRight && risers >= 2;
                st.cover = cover;
                if (cover == "canopy")
                {
                    float cw = stoopW <= 1.6f ? 2.0f : stoopW <= 1.8f ? 2.0f : 2.4f;
                    float cd = cw >= 2.4f ? 1.6f : stoopD;
                    st.coverPiece = $"DHB_Canopy_Flat_W{DetroitDims.Cm(cw)}_D{DetroitDims.Cm(cd)}";
                }
                else if (cover == "awning")
                {
                    float aw = stoopW >= 2.0f ? 2.4f : 2.0f;
                    st.coverPiece = $"DHB_Awning_Door_W{DetroitDims.Cm(aw)}";
                }

                // entry details: light on the latch (viewer-right) side, mailbox + numbers on the other side
                AddDetailIfClear(h, "DHB_Light_Porch", Facade.Front, door.u + 0.75f, h.ffl + 1.70f, 0.18f);
                if (r.Chance(0.8f)) AddDetailIfClear(h, "DHB_Mailbox_Wall", Facade.Front, door.u - 0.78f, h.ffl + 1.10f, 0.22f);
                AddDetailIfClear(h, "NUMBERS", Facade.Front, door.u - 0.78f, h.ffl + 1.62f, 0.25f);
            }

            // ------------------------------------------------------------------ sides + rear
            bool driveRight = lot.drivewaySide != DrivewaySide.Left;
            Facade driveFacade = driveRight ? Facade.Right : Facade.Left;
            Facade otherFacade = driveRight ? Facade.Left : Facade.Right;
            // distance from the front corner -> u on a side facade
            float SideU(Facade f, float fromFront) => f == Facade.Right ? fromFront : D - fromFront;
            float RearU(float xLocal) => W - xLocal;

            // drive side: side door + parallel stoop, kitchen window, bedroom, meters
            float sideDoorF = -1f;
            if (r.Chance(a.sideDoorChance) && D >= 7.0f)
            {
                float run = (risers - 1) * DetroitDims.Tread;
                sideDoorF = DetroitDims.Snap(D * r.Range(0.56f, 0.68f), 0.1f);
                float maxF = D - 0.5f - 0.6f - run;
                sideDoorF = Mathf.Min(sideDoorF, DetroitDims.SnapDown(maxF, 0.1f));
                var sd = AddOpening(h, driveFacade, OpeningKind.Door, "DOOR_SIDE", SideU(driveFacade, sideDoorF), h.ffl, "side");
                h.sideDoor = "DHB_Door_Side_HalfLite";
                var ss = h.sideStoop;
                ss.enabled = true;
                ss.facade = driveFacade;
                ss.u = sd.u;
                ss.risers = risers;
                ss.run = run;
                ss.width = 1.2f;
                ss.depth = 0.9f;
                // steps run toward the rear: on the right facade the rear is viewer-right (hand R)
                ss.piece = $"DHB_Stoop_SideP_W120_D090_R{risers}_{(driveFacade == Facade.Right ? "R" : "L")}";
                ss.railLeft = true;
                ss.cover = "none";
                if (r.Chance(0.35f)) { ss.cover = "awning"; ss.coverPiece = "DHB_Awning_Door_W160"; }

                string kFam = r.Chance(0.6f) ? "SL_12" : "DH_10";
                float kw = DetroitDims.Windows[kFam].width;
                float kF = sideDoorF - 0.45f - 0.6f - kw * 0.5f;
                if (kF - kw * 0.5f > 3.0f) TryWindow(h, driveFacade, kFam, SideU(driveFacade, kF), "kitchen", bars, false, r);
            }
            float bedW = DetroitDims.Windows[bedFam].width;
            float bedF = 1.2f + bedW * 0.5f;
            if (sideDoorF < 0f || bedF + bedW * 0.5f < sideDoorF - 1.8f)
                TryWindow(h, driveFacade, bedFam, SideU(driveFacade, bedF), "bed", bars, false, r);
            h.details.Add(new DetailPlacement { piece = "DHB_Meter_Gas", facade = driveFacade, u = SideU(driveFacade, 0.55f), height = 0f });
            h.details.Add(new DetailPlacement { piece = "DHB_HoseBibb", facade = driveFacade, u = SideU(driveFacade, 0.95f), height = 0.45f });
            float elecF = D - 0.75f;
            if (sideDoorF > 0f && elecF - sideDoorF < 0.6f + (risers - 1) * DetroitDims.Tread + 0.4f) elecF = sideDoorF - 1.3f;
            h.details.Add(new DetailPlacement { piece = "DHB_Meter_Electric", facade = driveFacade, u = SideU(driveFacade, elecF), height = 1.30f });

            // chimney
            string chim = s.chimney == ChimneyChoice.Interior ? "interior" : s.chimney == ChimneyChoice.Exterior ? "exterior" :
                s.chimney == ChimneyChoice.None ? "none" : RanchArchetype.Pick(r, a.chimney);
            h.chimney = chim;
            float chimF = DetroitDims.Snap(D * r.Range(0.42f, 0.55f), 0.1f);

            // other side: bedrooms + bath (clear of an exterior chimney)
            {
                string bathFam = r.Chance(a.glassBlockBathChance) ? "GB_06" : "BA_06";
                var slots = new List<(float f, string fam, string room)>();
                slots.Add((1.2f + bedW * 0.5f, bedFam, "bed"));
                slots.Add((D * 0.55f, bathFam, "bath"));
                if (D >= 9.4f) slots.Add((D - 1.2f - bedW * 0.5f, bedFam, "bed"));
                var chimZone = new List<(float, float)>();
                if (chim == "exterior")
                {
                    float cu = SideU(otherFacade, chimF);
                    chimZone.Add((cu - 0.6f - 0.9f, cu + 0.6f + 0.9f));
                }
                foreach (var sl in slots)
                    TryWindow(h, otherFacade, sl.fam, SideU(otherFacade, sl.f), sl.room, bars && sl.room == "bed", false, r, chimZone);
                h.details.Add(new DetailPlacement { piece = "DHB_ACCondenser", facade = otherFacade, u = SideU(otherFacade, D - 1.1f), height = 0f });
            }
            if (chim == "exterior")
            {
                h.chimneyFacade = otherFacade;
                h.chimneyU = SideU(otherFacade, chimF);
            }

            // rear: kitchen window on the drive side, bath/bed window, optional rear door + stoop
            {
                float xDriveSide = driveRight ? W : 0f;
                float dir = driveRight ? -1f : 1f;               // from the drive-side corner inward (house-local x)
                bool rearDoor = r.Chance(a.rearDoorChance);
                float doorX = xDriveSide + dir * DetroitDims.Snap(W * 0.36f, 0.1f);
                if (rearDoor)
                {
                    var rd = AddOpening(h, Facade.Rear, OpeningKind.Door, "DOOR_REAR", RearU(doorX), h.ffl, "rear");
                    h.rearDoor = r.Chance(0.5f) ? "DHB_Door_Rear_Panel" : "DHB_Door_Rear_FourLite";
                    var rs = h.rearStoop;
                    rs.enabled = true;
                    rs.facade = Facade.Rear;
                    rs.u = rd.u;
                    rs.risers = risers;
                    rs.width = 1.2f;
                    rs.depth = 1.0f;
                    rs.run = (risers - 1) * DetroitDims.Tread;
                    rs.piece = $"DHB_Stoop_Side_W120_D100_R{risers}";
                    rs.railLeft = rs.railRight = r.Chance(0.4f);
                    rs.cover = "none";
                }
                string kFam = r.Chance(0.6f) ? "SL_12" : "DH_10";
                float kw = DetroitDims.Windows[kFam].width;
                float kX = rearDoor ? doorX - dir * (0.5f + 0.75f + kw * 0.5f) : xDriveSide + dir * (1.4f + kw * 0.5f);
                var rearBlock = new List<(float, float)>();
                if (h.rearStoop.enabled) rearBlock.Add((h.rearStoop.u - 0.9f, h.rearStoop.u + 0.9f));
                TryWindow(h, Facade.Rear, kFam, RearU(kX), "kitchen", bars, false, r, rearBlock);
                float farX = xDriveSide + dir * (W - 1.3f - bedW * 0.5f);
                TryWindow(h, Facade.Rear, bedFam, RearU(farX), "bed", bars, false, r, rearBlock);
            }

            // basement windows
            PlanBasement(h, r, a, s);

            // chimney position / height
            PlanChimney(h, r);

            // gutters/downspouts, vents, dish
            PlanRoofDetails(h, r, a);

            if (boarded)
            {
                foreach (var o in h.openings)
                    if (o.kind != OpeningKind.Basement) o.boarded = true;
            }
            else if (s.windowAC)
            {
                PlanWindowAC(h, r, s);     // last: its draws never shift the rest of the house
            }
            h.grime = StoryHousePlanner.GrimeFor(s.condition, r);     // after everything else, for the same reason
            StoryHousePlanner.PlanStorms(h, r, s);
            return h;
        }

        /// <summary>
        /// Window air conditioners in a few bedroom double-hungs (the usual Detroit summer look);
        /// more common on older, less renovated houses. Never behind bars.
        /// </summary>
        internal static void PlanWindowAC(HousePlan h, DetRandom r, PropertySpec s)
        {
            float p;
            switch (s.condition)
            {
                case PropertyCondition.Renovated: p = 0.03f; break;
                case PropertyCondition.WellMaintained: p = 0.10f; break;
                case PropertyCondition.Average: p = 0.18f; break;
                case PropertyCondition.Aged: p = 0.26f; break;
                case PropertyCondition.Weathered: p = 0.28f; break;
                default: p = 0.15f; break;
            }
            int placed = 0;
            foreach (var o in h.openings)
            {
                if (placed >= 2) break;
                if (o.kind != OpeningKind.Window || o.room != "bed" || o.bars || o.boarded || o.family == null || !o.family.StartsWith("DH")) continue;
                if (!r.Chance(p)) continue;
                o.ac = true;
                // pair windows hold the unit in one of the two sashes
                o.acOffset = o.family.StartsWith("DH2") ? (r.Chance(0.5f) ? -1f : 1f) * o.width * 0.25f : 0f;
                placed++;
            }
        }

        public static int RisersFor(float ffl)
        {
            float landing = ffl - DetroitDims.StoopDrop;
            if (landing <= 0.3f) return 2;
            if (landing <= 0.5f) return 3;
            return 4;
        }

        static RoofPlan PlanRoof(Context c, RanchVariant v, float W, float D)
        {
            var s = c.spec;
            var a = c.archetype ?? RanchArchetype.Default;
            var r = c.rng;
            var roof = new RoofPlan();
            if (c.keepRoof != null)
            {
                roof.type = c.keepRoof.type;
                roof.pitchId = c.keepRoof.pitchId;
                roof.overhang = c.keepRoof.overhang;
                roof.rake = c.keepRoof.rake;
                roof.gableCladding = c.keepRoof.gableCladding;
            }
            else
            {
                roof.type = s.roof == RoofChoice.Hip ? "hip" : s.roof == RoofChoice.Gable ? "gable" : (v == RanchVariant.SideGable ? "gable" : "hip");
                roof.pitchId = s.pitch == PitchChoice.P3 ? "P3" : s.pitch == PitchChoice.P5 ? "P5" : s.pitch == PitchChoice.P4 ? "P4" : RanchArchetype.Pick(r, a.pitches);
                roof.overhang = float.Parse(RanchArchetype.Pick(r, a.overhangs), System.Globalization.CultureInfo.InvariantCulture);
                roof.rake = roof.overhang >= 0.45f ? 0.25f : 0.2f;
                roof.gableCladding = r.Chance(0.6f) ? "brick" : "siding";
            }
            roof.pitch = DetroitDims.Pitch[roof.pitchId];
            roof.ridgeAlongX = W >= D;
            if (roof.type == "hip" && Mathf.Abs(W - D) < 0.4f) roof.type = "pyramid";
            return roof;
        }

        static List<string> PickFrontSequence(DetRandom r, RanchVariant v, float W)
        {
            if (v == RanchVariant.NarrowHip)
            {
                var opts = new List<string[]> { new[] { "ENTRY", "LIVING" }, new[] { "LIVING", "ENTRY" } };
                var ws = new List<float> { 0.5f, 0.3f };
                if (W >= 9.2f) { opts.Add(new[] { "BED", "ENTRY", "LIVING" }); ws.Add(0.2f); }
                return new List<string>(opts[r.WeightedIndex(ws)]);
            }
            if (W >= 11.6f)
            {
                var opts = new List<string[]>
                {
                    new[] { "BED", "BED", "ENTRY", "LIVING" }, new[] { "BED", "ENTRY", "LIVING", "BED" }, new[] { "BED", "BED", "LIVING", "ENTRY" },
                };
                return new List<string>(opts[r.WeightedIndex(new[] { 0.45f, 0.25f, 0.30f })]);
            }
            var o2 = new List<string[]> { new[] { "BED", "ENTRY", "LIVING" }, new[] { "BED", "LIVING", "ENTRY" } };
            return new List<string>(o2[r.WeightedIndex(new[] { 0.6f, 0.4f })]);
        }

        static float ZoneMin(string kind, string fam, float stoopW)
        {
            if (kind == "ENTRY") return Mathf.Max(stoopW + 0.5f, 1.0f + 0.8f);
            float w = DetroitDims.Windows[fam].width;
            return kind == "LIVING" ? w + 1.0f : w + 0.8f;
        }

        static List<Zone> FitFront(List<string> seq, float W, string pic, string bed, float stoopW, out string picOut, out string bedOut, out float stoopOut)
        {
            string[] picDown = { "PIC3_32", "PIC3_28", "PIC3_24" };
            string[] bedDown = { "DH2_20", "DH2_16", "SL_16", "RB_20", "RB_16", "DH_10", "SL_12", "DH_08" };
            for (int guard = 0; guard < 40; guard++)
            {
                float sum = 0f;
                foreach (var k in seq) sum += ZoneMin(k, k == "LIVING" ? pic : bed, stoopW);
                if (sum <= W + 1e-3f) break;
                int bi = System.Array.IndexOf(bedDown, bed);
                int pi = System.Array.IndexOf(picDown, pic);
                if (stoopW > 1.6f) stoopW -= 0.2f;
                else if (bi >= 0 && bi < bedDown.Length - 1 && seq.Contains("BED") && DetroitDims.Windows[bedDown[bi + 1]].width < DetroitDims.Windows[bed].width) bed = bedDown[bi + 1];
                else if (pi >= 0 && pi < picDown.Length - 1) pic = picDown[pi + 1];
                else if (seq.Contains("BED")) seq.Remove("BED");
                else break;
            }
            picOut = pic;
            bedOut = bed;
            stoopOut = stoopW;
            var zones = new List<Zone>();
            float total = 0f;
            foreach (var k in seq)
            {
                var z = new Zone { kind = k, family = k == "LIVING" ? pic : k == "BED" ? bed : "DOOR_FRONT" };
                z.min = ZoneMin(k, z.family, stoopW);
                total += z.min;
                zones.Add(z);
            }
            float left = Mathf.Max(0f, W - total);
            int beds = 0;
            foreach (var z in zones) if (z.kind == "BED") beds++;
            float wl = 0.4f, wb = beds > 0 ? 0.4f / beds : 0f, we = 0.2f;
            float norm = wl + wb * beds + we;
            foreach (var z in zones)
            {
                float share = z.kind == "LIVING" ? wl : z.kind == "BED" ? wb : we;
                z.width = z.min + left * share / norm;
            }
            // snap boundaries to 0.1 m
            float acc = 0f;
            for (int i = 0; i < zones.Count; i++)
            {
                float end = i == zones.Count - 1 ? W : DetroitDims.Snap(acc + zones[i].width, 0.1f);
                zones[i].width = end - acc;
                acc = end;
            }
            return zones;
        }

        internal static Opening AddOpening(HousePlan h, Facade f, OpeningKind kind, string family, float u, float sill, string room)
        {
            var fam = DetroitDims.Windows[family];
            var o = new Opening { facade = f, kind = kind, family = family, u = u, sill = sill, width = fam.width, height = fam.height, room = room };
            h.openings.Add(o);
            return o;
        }

        internal static void AddWindow(HousePlan h, Facade f, string family, float u, string room, bool bars, bool awning, DetRandom r)
        {
            var fam = DetroitDims.Windows[family];
            var o = AddOpening(h, f, OpeningKind.Window, family, u, h.ffl + fam.sill, room);
            o.piece = WindowPiece(family);
            o.bars = bars && family != "GB_06" && !family.StartsWith("PIC3");
            o.awning = awning && f == Facade.Front;
            o.interior = PickInterior(r, room);
        }

        public static string WindowPiece(string family)
        {
            string cm = DetroitDims.Cm(DetroitDims.Windows[family].width);
            if (family.StartsWith("PIC3")) return "DHB_Win_Pic3_W" + cm;
            if (family.StartsWith("DH2")) return "DHB_Win_DH2_W" + cm;
            if (family.StartsWith("DH")) return "DHB_Win_DH_W" + cm;
            if (family.StartsWith("SL")) return "DHB_Win_SL_W" + cm;
            if (family.StartsWith("RB")) return "DHB_Win_RB_W" + cm;
            if (family == "GB_06") return "DHB_Win_GB_W060";
            if (family == "BA_06") return "DHB_Win_BA_W060";
            return "DHB_Win_DH_W" + cm;
        }

        internal static string PickInterior(DetRandom r, string room)
        {
            if (room == "bath") return "Interior_Dark";
            string[] ids = { "Interior_Blinds", "Interior_CurtainsCream", "Interior_CurtainsRed", "Interior_CurtainsBlue", "Interior_Sheers", "Interior_Dark" };
            float[] w = room == "living" ? new[] { 0.25f, 0.25f, 0.12f, 0.1f, 0.2f, 0.08f } : new[] { 0.4f, 0.18f, 0.08f, 0.1f, 0.12f, 0.12f };
            return ids[r.WeightedIndex(w)];
        }

        internal static bool OverlapsAny(HousePlan h, Facade f, float u, float w, float margin, float v0 = -99f, float v1 = 99f)
        {
            foreach (var o in h.openings)
            {
                if (o.facade != f) continue;
                if (v1 <= o.sill || v0 >= o.sill + o.height) continue;   // no vertical overlap -> no shared pier
                if (u + w * 0.5f + margin > o.U0 && u - w * 0.5f - margin < o.U1) return true;
            }
            return false;
        }

        internal static readonly float[] Shifts = { 0f, 0.1f, -0.1f, 0.2f, -0.2f, 0.3f, -0.3f, 0.4f, -0.4f, 0.6f, -0.6f, 0.8f, -0.8f, 1.0f, -1.0f, 1.3f, -1.3f };

        /// <summary>
        /// Place a window near u: snapped to 0.1, clamped inside the corner margins, with 0.40 m
        /// piers to any vertically overlapping opening. Slides up to 1.3 m; returns false if no room.
        /// </summary>
        internal static bool TryWindow(HousePlan h, Facade f, string family, float u, string room, bool bars, bool awning, DetRandom r, List<(float u0, float u1)> blocked = null)
        {
            var fam = DetroitDims.Windows[family];
            float L = h.FacadeLength(f);
            float lo = Mathf.Ceil((DetroitDims.CornerMin + fam.width * 0.5f) / 0.1f - 1e-3f) * 0.1f;
            float hi = Mathf.Floor((L - DetroitDims.CornerMin - fam.width * 0.5f) / 0.1f + 1e-3f) * 0.1f;
            if (lo > hi + 1e-4f) return false;
            float sill = h.ffl + fam.sill;
            u = DetroitDims.Snap(u, 0.1f);
            foreach (var du in Shifts)
            {
                float cu = u + du;
                if (cu < lo - 1e-4f || cu > hi + 1e-4f) continue;
                if (OverlapsAny(h, f, cu, fam.width, DetroitDims.PierMin, sill, sill + fam.height)) continue;
                bool hit = false;
                if (blocked != null)
                    foreach (var b in blocked) if (cu + fam.width * 0.5f > b.u0 && cu - fam.width * 0.5f < b.u1) { hit = true; break; }
                if (hit) continue;
                AddWindow(h, f, family, cu, room, bars, awning, r);
                return true;
            }
            return false;
        }

        internal static void AddDetailIfClear(HousePlan h, string piece, Facade f, float u, float height, float halfWidth)
        {
            if (u - halfWidth < 0.2f || u + halfWidth > h.FacadeLength(f) - 0.2f) return;
            foreach (var o in h.openings)
                if (o.facade == f && u + halfWidth > o.U0 - 0.12f && u - halfWidth < o.U1 + 0.12f && height > o.sill - 0.3f && height < o.sill + o.height + 0.3f)
                    return;
            h.details.Add(new DetailPlacement { piece = piece, facade = f, u = u, height = height });
        }

        internal static void PlanBasement(HousePlan h, DetRandom r, RanchArchetype a, PropertySpec s)
        {
            bool glass = r.Chance(a.glassBlockBasementChance);
            var zonesBlocked = new List<(Facade f, float u0, float u1)>();
            void Block(StoopPlan st, float extra)
            {
                if (!st.enabled) return;
                float half = st.width * 0.5f + extra;
                float lo = st.u - half, hi = st.u + half;
                if (st.piece != null && st.piece.Contains("SideP"))
                {
                    bool towardPlus = st.piece.EndsWith("_R");
                    if (towardPlus) hi += st.run; else lo -= st.run;
                }
                zonesBlocked.Add((st.facade, lo, hi));
            }
            Block(h.frontStoop, 0.3f);
            Block(h.sideStoop, 0.3f);
            Block(h.rearStoop, 0.3f);
            if (h.porch != null && h.porch.enabled) zonesBlocked.Add((Facade.Front, h.porch.x0 - 0.3f, h.porch.x1 + 0.3f));
            if (h.chimney == "exterior") zonesBlocked.Add((h.chimneyFacade, h.chimneyU - 0.9f, h.chimneyU + 0.9f));
            foreach (var d in h.details)
                if (d.piece == "DHB_Meter_Gas" || d.piece == "DHB_ACCondenser") zonesBlocked.Add((d.facade, d.u - 0.6f, d.u + 0.6f));

            var candidates = new List<(Facade f, float u)>();
            foreach (var o in new List<Opening>(h.openings))
                if (o.kind == OpeningKind.Window && (o.room == "bed" || o.room == "living" || o.room == "kitchen")) candidates.Add((o.facade, o.u));
            foreach (Facade f in new[] { Facade.Right, Facade.Left, Facade.Rear })
            {
                float L = h.FacadeLength(f);
                for (float u = 1.6f; u < L - 1.2f; u += 3.2f) candidates.Add((f, u));
            }
            var placed = new List<(Facade f, float u)>();
            foreach (var c in candidates)
            {
                string fam = r.Chance(0.5f) ? "BSM_08" : "BSM_10";
                float w = DetroitDims.Windows[fam].width;
                float u = DetroitDims.Snap(c.u, 0.1f);
                float L = h.FacadeLength(c.f);
                if (u - w / 2 < 0.4f || u + w / 2 > L - 0.4f) continue;
                bool blocked = false;
                foreach (var z in zonesBlocked) if (z.f == c.f && u + w / 2 > z.u0 && u - w / 2 < z.u1) { blocked = true; break; }
                foreach (var p in placed) if (p.f == c.f && Mathf.Abs(p.u - u) < 2.0f) { blocked = true; break; }
                foreach (var o in h.openings) if (o.facade == c.f && o.kind == OpeningKind.Door && u + w / 2 > o.U0 - 0.3f && u - w / 2 < o.U1 + 0.3f) blocked = true;
                if (blocked) continue;
                var bo = AddOpening(h, c.f, OpeningKind.Basement, fam, u, DetroitDims.Windows[fam].sill, "basement");
                bo.piece = glass ? ("DHB_Win_BsmGB_W" + DetroitDims.Cm(w) + (r.Chance(0.3f) ? "_Vent" : "")) : "DHB_Win_BsmHop_W" + DetroitDims.Cm(w);
                placed.Add((c.f, u));
            }
        }

        /// <summary>Roof surface height above grade at house-local (x, z) (outside the eave: eave height).</summary>
        public static float RoofHeightAt(HousePlan h, float x, float z)
        {
            var rf = h.roof;
            if (rf.type == "flat") return h.plate + 0.15f;
            float o = rf.overhang;
            float eave = rf.EaveTop(h.plate);
            float x0 = -o, x1 = h.width + o, z0 = h.roofZ0 - o, z1 = h.depth + o;
            if (rf.type == "gable")
            {
                float d = rf.ridgeAlongX ? Mathf.Min(z - z0, z1 - z) : Mathf.Min(x - x0, x1 - x);
                return eave + Mathf.Max(0f, d) * rf.pitch;
            }
            float dd = Mathf.Min(Mathf.Min(x - x0, x1 - x), Mathf.Min(z - z0, z1 - z));
            return eave + Mathf.Max(0f, dd) * rf.pitch;
        }

        public static float RidgeHeight(HousePlan h)
        {
            var rf = h.roof;
            if (rf.type == "flat") return h.plate + rf.parapet;
            float d = h.depth - h.roofZ0;
            float span = Mathf.Min(h.width, d) + 2f * rf.overhang;
            if (rf.type == "gable") span = (rf.ridgeAlongX ? d : h.width) + 2f * rf.overhang;
            return rf.EaveTop(h.plate) + span * 0.5f * rf.pitch;
        }

        internal static void PlanChimney(HousePlan h, DetRandom r)
        {
            float ridge = RidgeHeight(h);
            if (h.chimney == "interior")
            {
                var rf = h.roof;
                float along, across;
                if (rf.ridgeAlongX)
                {
                    float rx0 = (rf.type == "gable") ? 0f : Mathf.Min(h.width * 0.5f, h.depth * 0.5f + rf.overhang - rf.overhang);
                    along = Mathf.Lerp(Mathf.Max(1.2f, rx0 + 0.6f), Mathf.Min(h.width - 1.2f, h.width - rx0 - 0.6f), r.Range(0.25f, 0.75f));
                    across = h.depth * 0.5f + r.Range(0.55f, 0.9f);   // rear slope
                    h.chimneyPos = new Vector3(DetroitDims.Snap(along, 0.1f), ridge + 0.62f, across);
                }
                else
                {
                    float rz0 = Mathf.Min(h.depth * 0.5f, h.width * 0.5f);
                    along = Mathf.Lerp(Mathf.Max(1.2f, rz0 + 0.6f), Mathf.Min(h.depth - 1.2f, h.depth - rz0 - 0.6f), r.Range(0.3f, 0.7f));
                    across = h.width * 0.5f + (r.Chance(0.5f) ? 1f : -1f) * r.Range(0.55f, 0.9f);
                    h.chimneyPos = new Vector3(across, ridge + 0.62f, DetroitDims.Snap(along, 0.1f));
                }
            }
            else if (h.chimney == "exterior")
            {
                // highest roof point within 3 m of the stack + 0.6 (simplified 2-10-3 rule)
                Vector3 p = h.FacadePoint(h.chimneyFacade, h.chimneyU, 0f) - h.Origin;
                Vector3 inward = -HousePlan.Normal(h.chimneyFacade);
                Vector3 q = p + inward * 2.5f;
                float top = RoofHeightAt(h, q.x, q.z) + 0.6f;
                top = Mathf.Max(top, h.roof.EaveTop(h.plate) + 1.4f);
                h.chimneyPos = new Vector3(p.x, top, p.z);
            }
        }

        internal static void PlanRoofDetails(HousePlan h, DetRandom r, RanchArchetype a)
        {
            // downspouts: near the four corners, on the side walls for hips, on the eave walls for gables
            bool gable = h.roof.type == "gable";
            bool eavesOnFront = !gable || h.roof.ridgeAlongX;
            if (!gable)
            {
                foreach (var f in new[] { Facade.Right, Facade.Left })
                {
                    float L = h.FacadeLength(f);
                    AddDownspout(h, f, 0.18f);
                    AddDownspout(h, f, L - 0.18f);
                }
            }
            else
            {
                var fa = h.roof.ridgeAlongX ? new[] { Facade.Front, Facade.Rear } : new[] { Facade.Right, Facade.Left };
                foreach (var f in fa)
                {
                    float L = h.FacadeLength(f);
                    AddDownspout(h, f, 0.18f);
                    AddDownspout(h, f, L - 0.18f);
                }
            }
            // box vents + plumbing stack on the rear slope
            int n = r.Range(2, 4);
            float ridge = RidgeHeight(h);
            for (int i = 0; i < n; i++)
            {
                float x = h.roof.ridgeAlongX ? Mathf.Lerp(h.width * 0.3f, h.width * 0.7f, (i + 0.5f) / n) : h.width * 0.5f + 1.2f;
                float z = h.roof.ridgeAlongX ? h.depth * 0.5f + 1.1f : Mathf.Lerp(h.depth * 0.3f, h.depth * 0.7f, (i + 0.5f) / n);
                h.roofVents.Add(new Vector3(x, 0f, z));
            }
            h.dish = r.Chance(a.dishChance);
            _ = eavesOnFront;
            _ = ridge;
        }

        internal static void AddDownspout(HousePlan h, Facade f, float u)
        {
            foreach (var o in h.openings)
                if (o.facade == f && u > o.U0 - 0.25f && u < o.U1 + 0.25f) return;
            foreach (var st in new[] { h.frontStoop, h.sideStoop, h.rearStoop })
                if (st.enabled && st.facade == f && Mathf.Abs(u - st.u) < st.width * 0.5f + st.run + 0.3f) return;
            h.details.Add(new DetailPlacement { piece = "DOWNSPOUT", facade = f, u = u, height = 0f });
        }
    }
}
