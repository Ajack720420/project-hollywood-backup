using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    /// <summary>
    /// The older Detroit house types (1910s-1930s): brick and frame bungalows, foursquares,
    /// brick-and-siding two-stories, colonials, two-flats and worker's cottages. Produces the same
    /// HousePlan as the ranch planner (so yards, fences, garage and driveway plan around it
    /// unchanged) plus stories, a front porch, dormers and attic windows. docs/HOUSE_TYPES.md.
    /// </summary>
    public static class StoryHousePlanner
    {
        const float BU = DetroitDims.BU;

        class StyleSpec
        {
            public int stories;
            public bool half;
            public float wMin, wMax;
            public float[] depths;
            public float setMin, setMax;
            public string[] pitches;
            public float[] pitchW;
            public float overhang;
        }

        static StyleSpec SpecOf(StoryStyle st)
        {
            switch (st)
            {
                case StoryStyle.SideGableBungalow:
                    return new StyleSpec { stories = 1, half = true, wMin = 8.0f, wMax = 9.6f, depths = new[] { 9.2f, 9.6f, 10.0f, 10.4f }, setMin = 6.4f, setMax = 7.8f,
                                           pitches = new[] { "P8", "P10" }, pitchW = new[] { 0.6f, 0.4f }, overhang = 0.4f };
                case StoryStyle.FrontGableBungalow:
                    return new StyleSpec { stories = 1, half = true, wMin = 7.2f, wMax = 8.8f, depths = new[] { 10.4f, 10.8f, 11.2f, 12.0f }, setMin = 6.2f, setMax = 7.4f,
                                           pitches = new[] { "P8", "P10" }, pitchW = new[] { 0.5f, 0.5f }, overhang = 0.4f };
                case StoryStyle.CraftsmanFrame:
                    return new StyleSpec { stories = 1, half = true, wMin = 7.6f, wMax = 9.2f, depths = new[] { 9.2f, 9.6f, 10.0f, 10.4f }, setMin = 6.2f, setMax = 7.6f,
                                           pitches = new[] { "P8", "P10" }, pitchW = new[] { 0.6f, 0.4f }, overhang = 0.5f };
                case StoryStyle.Foursquare:
                    return new StyleSpec { stories = 2, wMin = 8.4f, wMax = 9.2f, depths = new[] { 8.4f, 8.8f, 9.2f, 9.6f, 10.4f }, setMin = 6.0f, setMax = 7.4f,
                                           pitches = new[] { "P6", "P8" }, pitchW = new[] { 0.45f, 0.55f }, overhang = 0.5f };
                case StoryStyle.BrickAndSiding:
                    return new StyleSpec { stories = 2, wMin = 7.2f, wMax = 8.8f, depths = new[] { 9.6f, 10.0f, 10.4f, 11.2f }, setMin = 6.0f, setMax = 7.2f,
                                           pitches = new[] { "P6", "P8" }, pitchW = new[] { 0.6f, 0.4f }, overhang = 0.45f };
                case StoryStyle.Colonial:
                    return new StyleSpec { stories = 2, wMin = 8.8f, wMax = 10.4f, depths = new[] { 7.6f, 8.0f, 8.4f, 8.8f }, setMin = 7.0f, setMax = 8.2f,
                                           pitches = new[] { "P8", "P10" }, pitchW = new[] { 0.7f, 0.3f }, overhang = 0.3f };
                case StoryStyle.TwoFlat:
                    return new StyleSpec { stories = 2, wMin = 7.2f, wMax = 8.4f, depths = new[] { 11.2f, 12.0f, 12.8f, 13.6f }, setMin = 5.8f, setMax = 6.8f,
                                           pitches = new[] { "P5", "P6" }, pitchW = new[] { 0.5f, 0.5f }, overhang = 0.45f };
                default:   // WorkerCottage
                    return new StyleSpec { stories = 1, half = true, wMin = 6.0f, wMax = 7.2f, depths = new[] { 8.4f, 9.2f, 10.0f }, setMin = 5.8f, setMax = 7.0f,
                                           pitches = new[] { "P10", "P12" }, pitchW = new[] { 0.5f, 0.5f }, overhang = 0.3f };
            }
        }

        public static HouseType TypeOf(StoryStyle st)
        {
            switch (st)
            {
                case StoryStyle.SideGableBungalow: return HouseType.BrickBungalow;
                case StoryStyle.FrontGableBungalow: return HouseType.BrickBungalow;
                case StoryStyle.CraftsmanFrame: return HouseType.FrameBungalow;
                case StoryStyle.TwoFlat: return HouseType.Duplex;
                case StoryStyle.WorkerCottage: return HouseType.Cottage;
                default: return HouseType.TwoStory;
            }
        }

        static float SideSetback(PropertySpec s, RanchArchetype a, LotPlan lot) =>
            s.sideSetback > 0f ? s.sideSetback : (lot.width < 11.5f ? 0.9f : a.sideSetback);

        /// <summary>Width left for the house on this lot (side setback + drive zone subtracted).</summary>
        public static float AvailableWidth(PropertySpec s, LotPlan lot, RanchArchetype a)
        {
            float side = SideSetback(s, a, lot);
            bool hasDrive = lot.drivewaySide != DrivewaySide.None;
            float driveZone = hasDrive ? RanchPlanner.DriveWidthFor(s) + a.driveClearanceToHouse + a.driveEdgeToLotLine : side;
            return DetroitDims.SnapDown(lot.width - side - driveZone, BU);
        }

        /// <summary>
        /// Decide what gets built: true = a ranch; false = a story house of `style`. Mixed mimics
        /// how Detroit blocks mix types by lot width (two-flats and cottages on narrow lots, ranches
        /// and colonials on wide ones). Styles that don't fit the lot are skipped.
        /// </summary>
        public static bool Resolve(PropertySpec s, LotPlan lot, RanchArchetype a, DetRandom r, out StoryStyle style)
        {
            style = StoryStyle.Auto;
            if (s.style != StoryStyle.Auto) { style = s.style; return false; }
            if (s.houseType == HouseType.DetroitRanch) return true;
            float wMax = AvailableWidth(s, lot, a);
            var opts = new List<(StoryStyle st, float w)>();
            bool ranchOption = false;
            float ranchW = 0f;
            switch (s.houseType)
            {
                case HouseType.BrickBungalow: opts.Add((StoryStyle.SideGableBungalow, 0.6f)); opts.Add((StoryStyle.FrontGableBungalow, 0.4f)); break;
                case HouseType.FrameBungalow: opts.Add((StoryStyle.CraftsmanFrame, 0.7f)); opts.Add((StoryStyle.FrontGableBungalow, 0.3f)); break;
                case HouseType.TwoStory: opts.Add((StoryStyle.Foursquare, 0.4f)); opts.Add((StoryStyle.BrickAndSiding, 0.3f)); opts.Add((StoryStyle.Colonial, 0.3f)); break;
                case HouseType.Duplex: opts.Add((StoryStyle.TwoFlat, 1f)); break;
                case HouseType.Cottage: opts.Add((StoryStyle.WorkerCottage, 1f)); break;
                default:   // Mixed, by lot width
                    ranchOption = true;
                    if (lot.width < 11.0f)
                    {
                        ranchW = 0.10f;
                        opts.Add((StoryStyle.TwoFlat, 0.24f)); opts.Add((StoryStyle.FrontGableBungalow, 0.18f)); opts.Add((StoryStyle.WorkerCottage, 0.16f));
                        opts.Add((StoryStyle.BrickAndSiding, 0.14f)); opts.Add((StoryStyle.CraftsmanFrame, 0.12f)); opts.Add((StoryStyle.SideGableBungalow, 0.06f));
                    }
                    else if (lot.width < 14.0f)
                    {
                        ranchW = 0.16f;
                        opts.Add((StoryStyle.SideGableBungalow, 0.20f)); opts.Add((StoryStyle.Foursquare, 0.13f)); opts.Add((StoryStyle.CraftsmanFrame, 0.12f));
                        opts.Add((StoryStyle.TwoFlat, 0.12f)); opts.Add((StoryStyle.FrontGableBungalow, 0.10f)); opts.Add((StoryStyle.BrickAndSiding, 0.10f));
                        opts.Add((StoryStyle.Colonial, 0.07f));
                    }
                    else
                    {
                        ranchW = 0.32f;
                        opts.Add((StoryStyle.SideGableBungalow, 0.18f)); opts.Add((StoryStyle.Colonial, 0.15f)); opts.Add((StoryStyle.Foursquare, 0.14f));
                        opts.Add((StoryStyle.CraftsmanFrame, 0.11f)); opts.Add((StoryStyle.BrickAndSiding, 0.10f));
                    }
                    break;
            }
            // drop styles that can't fit this lot (keep at least the narrowest)
            var fit = opts.FindAll(o => SpecOf(o.st).wMin <= wMax + 1e-3f);
            if (fit.Count == 0 && !ranchOption)
            {
                StoryStyle narrowest = opts[0].st;
                foreach (var o in opts) if (SpecOf(o.st).wMin < SpecOf(narrowest).wMin) narrowest = o.st;
                fit.Add((narrowest, 1f));
            }
            var ws = new List<float>();
            foreach (var o in fit) ws.Add(o.w);
            if (ranchOption) ws.Add(fit.Count == 0 ? 1f : ranchW);
            int pick = r.WeightedIndex(ws);
            if (ranchOption && pick == fit.Count) return true;
            style = fit[pick].st;
            return false;
        }

        // =====================================================================================

        public static HousePlan Plan(RanchPlanner.Context c, StoryStyle style)
        {
            var s = c.spec;
            var a = c.archetype ?? RanchArchetype.Default;
            var r = c.rng;
            var lot = c.lot;
            var sp = SpecOf(style);
            var h = new HousePlan { type = TypeOf(style), style = style.ToString(), variant = RanchVariant.ClassicHip, procChimney = true };

            // ------------------------------------------------------------------ footprint
            float side = SideSetback(s, a, lot);
            float wMax = AvailableWidth(s, lot, a);
            float W;
            if (s.houseWidth > 0f) W = DetroitDims.Snap(s.houseWidth, BU);
            else
            {
                float hi = Mathf.Min(sp.wMax, wMax);
                float lo = Mathf.Min(sp.wMin, hi);
                int steps = Mathf.Max(0, Mathf.RoundToInt((hi - lo) / BU));
                W = lo + BU * r.Range(0, steps + 1);
            }
            if (W > wMax + 1e-3f)
                c.issues.Add(new ValidationIssue(IssueSeverity.Warning, "R-SITE-2", $"House width {W:F1} m exceeds the {wMax:F1} m available on a {lot.width:F2} m lot with this driveway."));
            W = Mathf.Max(W, RanchPlanner.MinHouseWidth);
            float fs = s.frontSetback > 0f ? s.frontSetback : DetroitDims.Snap(r.Range(sp.setMin, sp.setMax), 0.1f);
            float D;
            if (s.houseDepth > 0f) D = DetroitDims.Snap(s.houseDepth, BU);
            else
            {
                var ok = new List<float>();
                float backNeed = Mathf.Max(9.1f, c.garageDepthNeeded);
                foreach (var d in sp.depths) if (fs + d + backNeed <= lot.depth) ok.Add(d);
                D = ok.Count > 0 ? r.Pick(ok) : sp.depths[0];
            }
            h.width = W;
            h.depth = D;
            h.z = fs;
            if (lot.drivewaySide == DrivewaySide.Left) h.x = DetroitDims.Snap(lot.width - side - W, 0.1f);
            else if (lot.drivewaySide == DrivewaySide.Right) h.x = side;
            else h.x = DetroitDims.Snap((lot.width - W) * 0.5f, 0.1f);

            // ------------------------------------------------------------------ levels + cladding
            h.ffl = new[] { 14, 16, 17 }[r.Range(0, 3)] * DetailMesher.Course;     // 0.93 / 1.07 / 1.13: whole brick courses
            h.foundationTop = 0.3f;
            h.stories = sp.stories;
            h.halfStory = sp.half;
            h.floor2 = h.stories == 2 ? h.ffl + DetroitDims.StoryFloorToFloor : 0f;
            h.plate = h.stories == 2 ? h.floor2 + DetroitDims.StoryPlate : h.ffl + DetroitDims.HalfStoryPlate;
            h.houseNumber = r.Range(4000, 21000);
            bool frame;
            switch (style)
            {
                case StoryStyle.CraftsmanFrame:
                case StoryStyle.WorkerCottage: frame = true; break;
                case StoryStyle.FrontGableBungalow: frame = s.houseType == HouseType.FrameBungalow || r.Chance(0.3f); break;
                case StoryStyle.Foursquare: frame = r.Chance(0.2f); break;
                case StoryStyle.Colonial: frame = r.Chance(0.3f); break;
                default: frame = false; break;
            }
            h.cladding = frame ? "siding" : "brick";
            if (style == StoryStyle.BrickAndSiding) h.upperCladding = "siding";
            h.sillType = frame ? "brick" : (r.Chance(0.8f) ? "lime" : "brick");
            if (h.stories == 2 && !frame && style != StoryStyle.BrickAndSiding) h.beltCourse = r.Chance(0.45f) ? "lime" : "none";
            else if (h.stories == 2 && frame) h.beltCourse = r.Chance(0.6f) ? "trim" : "none";
            h.accent = "none";

            // ------------------------------------------------------------------ roof
            h.roof = PlanRoof(style, sp, W, D, r, frame, c.keepRoof);

            // ------------------------------------------------------------------ security / condition
            bool boarded = s.condition == PropertyCondition.Distressed && r.Chance(0.5f);
            h.boarded = boarded;
            float barsChance;
            switch (s.security)
            {
                case SecurityChoice.None: case SecurityChoice.SecurityDoor: barsChance = 0f; break;
                case SecurityChoice.DoorAndBars: barsChance = 1f; break;
                default:
                    barsChance = s.condition == PropertyCondition.Renovated ? 0f : s.condition == PropertyCondition.WellMaintained ? 0.08f :
                        s.condition == PropertyCondition.Average ? 0.15f : s.condition == PropertyCondition.Aged ? 0.3f : 0.35f;
                    break;
            }
            bool bars = !boarded && r.Chance(barsChance);
            bool awnings = s.windowAwnings || (!boarded && r.Chance(0.2f));

            // ------------------------------------------------------------------ front facade
            string big, win, bed2;
            switch (style)
            {
                case StoryStyle.Colonial: big = "DH2_16"; win = "DH2_16"; bed2 = "DH2_16"; break;
                case StoryStyle.WorkerCottage: big = r.Chance(0.6f) ? "DH2_16" : "DH_10"; win = "DH_10"; bed2 = "DH_10"; break;
                default:
                    big = r.WeightedIndex(new[] { 0.45f, 0.2f, 0.35f }) switch { 0 => "PIC3_24", 1 => "PIC3_28", _ => "DH2_20" };
                    win = r.Chance(0.6f) ? "DH2_16" : "DH_10";
                    bed2 = r.Chance(0.65f) ? "DH2_16" : "DH_10";
                    break;
            }
            var seq = FrontSequence(style, W, r);
            if (style != StoryStyle.Colonial && r.Chance(0.5f)) seq.Reverse();
            Opening door = null, door2 = null;
            float n = seq.Count;
            // doors first: a two-flat's pair sits together toward one side
            if (seq.Contains("DOOR2"))
            {
                bool leftSide = seq.IndexOf("DOOR") < seq.IndexOf("BIG");
                float d1 = leftSide ? 1.1f : W - 1.1f - 1.4f;
                d1 = DetroitDims.Snap(Mathf.Clamp(d1, 0.95f, W - 2.35f), 0.1f);
                door = RanchPlanner.AddOpening(h, Facade.Front, OpeningKind.Door, "DOOR_FRONT", d1, h.ffl, "entry");
                door2 = RanchPlanner.AddOpening(h, Facade.Front, OpeningKind.Door, "DOOR_FRONT", d1 + 1.4f, h.ffl, "entry");
                float bigU = leftSide ? (d1 + 1.4f + 0.5f + W) * 0.5f : d1 * 0.5f;
                if (!Win(h, Facade.Front, big, bigU, "living", 0, bars, false, r) && !Win(h, Facade.Front, "DH2_16", bigU, "living", 0, bars, false, r))
                    Win(h, Facade.Front, "DH_10", bigU, "living", 0, bars, false, r);
            }
            else
            {
                for (int i = 0; i < seq.Count; i++)
                {
                    float u = DetroitDims.Snap(W * (i + 0.5f) / n, 0.1f);
                    if (seq[i] == "DOOR")
                    {
                        u = Mathf.Clamp(u, 1.0f, W - 1.0f);
                        if (seq.Count == 2) u = i == 0 ? DetroitDims.Snap(Mathf.Min(u, W * 0.28f + 0.3f), 0.1f) : DetroitDims.Snap(Mathf.Max(u, W * 0.72f - 0.3f), 0.1f);
                        door = RanchPlanner.AddOpening(h, Facade.Front, OpeningKind.Door, "DOOR_FRONT", u, h.ffl, "entry");
                    }
                }
                for (int i = 0; i < seq.Count; i++)
                {
                    if (seq[i] == "DOOR") continue;
                    float u = W * (i + 0.5f) / n;
                    string fam = seq[i] == "BIG" ? big : win;
                    string room = seq[i] == "BIG" ? "living" : (style == StoryStyle.Colonial ? "living" : "bed");
                    if (h.stories == 2 && seq[i] == "WIN") room = "dining";
                    if (!Win(h, Facade.Front, fam, u, room, 0, bars, false, r))
                        if (!Win(h, Facade.Front, "DH2_16", u, room, 0, bars, false, r)) Win(h, Facade.Front, "DH_10", u, room, 0, bars, false, r);
                }
            }

            // front doors, storm/security
            h.frontDoor = "DHB_Door_Front_" + PeriodDoor(style, r);
            string storm = s.security == SecurityChoice.None ? (r.Chance(0.6f) ? "Storm" : "none")
                : (s.security == SecurityChoice.SecurityDoor || s.security == SecurityChoice.DoorAndBars) ? "Security" : RanchArchetype.Pick(r, a.stormDoors);
            h.stormDoor = storm == "Security" ? "DHB_Door_Security_W100" : storm == "Storm" ? "DHB_Door_Storm_W100" : null;

            // ------------------------------------------------------------------ porch (+ steps)
            PlanPorch(h, style, r, frame, door, door2);

            // second floor front: over each first-floor opening
            if (h.stories == 2)
            {
                var firsts = new List<Opening>();
                foreach (var o in h.openings) if (o.facade == Facade.Front && o.level == 0 && o.kind != OpeningKind.Basement) firsts.Add(o);
                bool upperDoorDone = false;
                foreach (var o in firsts)
                {
                    if (o.kind == OpeningKind.Door)
                    {
                        if (h.porch.upper && !upperDoorDone)
                        {
                            var ud = RanchPlanner.AddOpening(h, Facade.Front, OpeningKind.Door, "DOOR_FRONT", o.u, h.floor2, "upperporch");
                            ud.level = 1;
                            upperDoorDone = true;
                        }
                        else if (o == door2) continue;
                        else Win(h, Facade.Front, style == StoryStyle.Colonial ? "DH_08" : "DH_10", o.u, "hall", 1, false, false, r);
                    }
                    else Win(h, Facade.Front, bed2, o.u, "bed", 1, false, awnings && !h.porch.upper, r);
                }
            }

            // entry details beside the (first) front door
            if (door != null)
            {
                RanchPlanner.AddDetailIfClear(h, "DHB_Light_Porch", Facade.Front, door.u + 0.75f, h.ffl + 1.70f, 0.18f);
                if (door2 == null)
                {
                    if (r.Chance(0.8f)) RanchPlanner.AddDetailIfClear(h, "DHB_Mailbox_Wall", Facade.Front, door.u - 0.78f, h.ffl + 1.10f, 0.22f);
                    RanchPlanner.AddDetailIfClear(h, "NUMBERS", Facade.Front, door.u - 0.78f, h.ffl + 1.62f, 0.25f);
                }
                else
                {
                    float mid = (door.u + door2.u) * 0.5f;
                    RanchPlanner.AddDetailIfClear(h, "NUMBERS", Facade.Front, mid, h.ffl + 2.35f, 0.2f);
                }
            }

            // ------------------------------------------------------------------ sides, rear
            PlanSidesAndRear(h, style, r, s, lot, a, bars, awnings);

            // ------------------------------------------------------------------ attic: gable windows, dormers
            PlanAttic(h, style, r);

            // ------------------------------------------------------------------ trim flags
            bool brickWalls = !frame;
            bool lintels = brickWalls && h.stories == 2 && r.Chance(0.55f);
            bool shutters = style == StoryStyle.Colonial && r.Chance(0.75f);
            foreach (var o in h.openings)
            {
                if (o.kind == OpeningKind.Basement || o.level == 2) continue;
                bool upperSiding = o.level == 1 && h.upperCladding == "siding";
                o.lintel = lintels && !upperSiding;
                o.shutters = shutters && o.kind == OpeningKind.Window && o.family.StartsWith("DH") && o.facade == Facade.Front;
            }

            // ------------------------------------------------------------------ basement, chimney, roof details
            RanchPlanner.PlanBasement(h, r, a, s);
            PlanRoofDetails(h, r, a);
            if (boarded)
            {
                foreach (var o in h.openings)
                    if (o.kind != OpeningKind.Basement) o.boarded = true;
            }
            else if (s.windowAC)
            {
                RanchPlanner.PlanWindowAC(h, r, s);
            }

            // ------------------------------------------------------------------ period detailing (drawn last: earlier choices keep their seeds)
            PlanDetailing(h, style, r, s);
            return h;
        }

        /// <summary>
        /// Porch furnishings: a swing hung from the ceiling at one end, shell-back steel chairs,
        /// potted plants beside the top step and a mat at the door, kept clear of the path from the
        /// steps, the door swing and the supports. Fewer things on neglected houses, none when boarded.
        /// </summary>
        static void PlanPorchProps(HousePlan h, DetRandom r, PropertySpec s)
        {
            var pc = h.porch;
            if (!pc.enabled || h.boarded || pc.depth < 1.6f) return;
            float care = s.condition == PropertyCondition.Distressed ? 0.3f : s.condition == PropertyCondition.Weathered ? 0.55f : s.condition == PropertyCondition.Aged ? 0.75f : 1f;
            float fy = pc.floorY, zF = -pc.depth;
            float ceiling = pc.beamY + 0.3f;
            float margin = pc.pierSize + 0.15f;
            float gap0 = pc.stepsX - pc.stepsWidth * 0.5f - 0.35f, gap1 = pc.stepsX + pc.stepsWidth * 0.5f + 0.35f;
            // open floor either side of the path from the steps to the door(s)
            var doors = new List<float>();
            foreach (var o in h.openings) if (o.facade == Facade.Front && o.kind == OpeningKind.Door && o.level == 0) doors.Add(o.u);
            var segs = new List<(float a, float b)> { (pc.x0 + margin, gap0), (gap1, pc.x1 - margin) };
            segs.RemoveAll(q => q.b - q.a < 0.8f);
            if (segs.Count == 0) return;
            segs.Sort((p, q) => (q.b - q.a).CompareTo(p.b - p.a));
            bool DoorClear(float x0, float x1, float zBack)
            {
                foreach (var d in doors) if (x1 > d - 0.75f && x0 < d + 0.75f && zBack > -1.1f) return false;
                return true;
            }
            bool swing = false;
            // swing: parallel to the house, facing the street, in the widest open stretch
            if (segs[0].b - segs[0].a >= 1.6f && pc.depth >= 2.0f && r.Chance(0.4f * care))
            {
                float x = (segs[0].a + segs[0].b) * 0.5f, z = zF + pc.depth * 0.5f;
                if (DoorClear(x - 0.7f, x + 0.7f, z + 0.35f))
                {
                    h.porchProps.Add(new PorchProp { piece = "DHB_Porch_Swing", pos = new Vector3(x, fy + 0.02f, z), yaw = 0f, hangY = ceiling });
                    swing = true;
                }
            }
            // a pair (or one) of shell-back chairs, angled a little toward each other
            if (r.Chance(0.7f * care) && !(swing && segs.Count == 1))
            {
                var seg = swing ? segs[1] : segs[0];
                int n = seg.b - seg.a >= 1.5f && r.Chance(0.65f) ? 2 : 1;
                float z = zF + 0.55f;
                for (int i = 0; i < n; i++)
                {
                    float x = n == 1 ? (seg.a + seg.b) * 0.5f : Mathf.Lerp(seg.a + 0.35f, seg.b - 0.35f, i);
                    if (!DoorClear(x - 0.3f, x + 0.3f, z + 0.3f)) continue;
                    h.porchProps.Add(new PorchProp { piece = "DHB_Chair_Shell", pos = new Vector3(x, fy, z), yaw = n == 1 ? r.Range(-20f, 20f) : (i == 0 ? -14f : 14f) });
                }
            }
            // planters flanking the top step
            if (r.Chance(0.55f * care))
            {
                string pot = r.Chance(0.55f) ? "DHB_Planter_Fern" : "DHB_Planter_Flowers";
                foreach (var side in new[] { -1f, 1f })
                {
                    if (!r.Chance(0.75f)) continue;
                    float x = pc.stepsX + side * (pc.stepsWidth * 0.5f + 0.2f);
                    if (x < pc.x0 + margin - 0.1f || x > pc.x1 - margin + 0.1f) continue;
                    h.porchProps.Add(new PorchProp { piece = pot, pos = new Vector3(x, fy, zF + 0.3f), yaw = r.Range(0f, 360f) });
                }
            }
            // door mat(s)
            foreach (var d in doors)
                if (r.Chance(0.65f * care)) h.porchProps.Add(new PorchProp { piece = "DHB_Doormat", pos = new Vector3(d, fy, -0.33f), yaw = r.Range(-4f, 4f) });
        }

        /// <summary>
        /// Period detailing: brick coursing aligned to the window heads, soldier-course flat arches,
        /// cedar-shake or stucco gable fields (half-timbered), Craftsman knee braces, cornice returns,
        /// frieze boards, louvered attic vents, a bracketed cornice on flat-roofed flats, lattice under
        /// frame porches, and how much weathering shows.
        /// </summary>
        static void PlanDetailing(HousePlan h, StoryStyle st, DetRandom r, PropertySpec s)
        {
            var rf = h.roof;
            bool brick = h.cladding == "brick";
            h.courseOffset = brick ? DetailMesher.CourseOffsetFor(h.ffl + DetroitDims.HeadLine + DetailMesher.BrickModule) : 0f;

            // soldier courses over the openings where no limestone lintels were chosen
            bool anyLintel = false;
            foreach (var o in h.openings) anyLintel |= o.lintel;
            if (brick && !anyLintel && r.Chance(st == StoryStyle.TwoFlat || st == StoryStyle.Foursquare || st == StoryStyle.Colonial ? 0.75f : 0.6f))
                foreach (var o in h.openings)
                {
                    if (o.kind == OpeningKind.Basement || o.level == 2 || !o.InMainWall) continue;
                    if (o.level == 1 && h.upperCladding == "siding") continue;
                    o.soldier = true;
                }

            // gable fields: cedar shakes, or stucco with half-timbering, instead of siding
            if (rf.type == "gable" && rf.gableCladding == "siding")
            {
                float shakes = 0f, stucco = 0f;
                switch (st)
                {
                    case StoryStyle.SideGableBungalow:
                    case StoryStyle.FrontGableBungalow: shakes = 0.45f; stucco = brick ? 0.25f : 0.05f; break;
                    case StoryStyle.CraftsmanFrame: shakes = 0.55f; stucco = 0.05f; break;
                    case StoryStyle.WorkerCottage: shakes = 0.25f; break;
                }
                float x = r.Value;
                if (x < shakes) rf.gableCladding = "shakes";
                else if (x < shakes + stucco) { rf.gableCladding = "stucco"; h.halfTimber = r.Chance(0.8f); }
            }
            string finish = rf.gableCladding == "shakes" ? "R_Shakes" : rf.gableCladding == "stucco" ? "R_Stucco" : null;
            if (finish != null)
            {
                foreach (var d in h.dormers) if (d.cladding == "R_Siding" || r.Chance(0.5f)) d.cladding = finish;
                if (h.porch.enabled && h.porch.roof == "gable" && h.porch.pediment == "R_Siding") h.porch.pediment = finish;
            }

            // eaves: Craftsman knee braces under the rakes, cornice returns, frieze boards
            if (rf.type == "gable")
            {
                float kb = st == StoryStyle.CraftsmanFrame ? 0.85f : st == StoryStyle.SideGableBungalow || st == StoryStyle.FrontGableBungalow ? 0.55f
                         : st == StoryStyle.WorkerCottage ? 0.12f : 0f;
                h.kneeBraces = r.Chance(kb);
                float er = st == StoryStyle.Colonial ? 0.75f : st == StoryStyle.WorkerCottage ? 0.55f : st == StoryStyle.FrontGableBungalow ? 0.2f : 0f;
                h.eaveReturns = !h.kneeBraces && r.Chance(er);
            }
            h.porch.braces = h.kneeBraces && h.porch.enabled && h.porch.roof == "gable";
            float fz = st == StoryStyle.Foursquare ? 0.7f : st == StoryStyle.Colonial || st == StoryStyle.BrickAndSiding ? 0.6f : st == StoryStyle.TwoFlat ? 0.45f : 0.3f;
            h.frieze = rf.type != "flat" && r.Chance(fz);

            // louvered vents high in the gable ends that have no attic window (or room above one)
            if (rf.type == "gable")
            {
                var ends = rf.ridgeAlongX ? new[] { Facade.Left, Facade.Right } : new[] { Facade.Front, Facade.Rear };
                float porchTop = PorchRoofTop(h);
                foreach (var f in ends)
                {
                    float us = 0f, ue = h.FacadeLength(f);
                    if (f == Facade.Left) ue = h.depth - h.roofZ0;
                    else if (f == Facade.Right) us = h.roofZ0;
                    float half = (ue - us) * 0.5f;
                    float apex = rf.EaveTop(h.plate) - 0.18f + (half + rf.overhang) * rf.pitch;   // rake soffit at the ridge
                    float topW = 0f;
                    foreach (var o in h.openings) if (o.facade == f && o.level == 2 && o.InMainWall) topW = Mathf.Max(topW, o.sill + o.height);
                    bool tri = r.Chance(0.65f);
                    float w = tri ? r.Range(0.75f, 1.05f) : r.Range(0.4f, 0.5f);
                    float vh = tri ? w * 0.5f * rf.pitch : r.Range(0.55f, 0.7f);
                    float top = apex - (tri ? 0.3f : 0.38f);
                    float sill = top - vh;
                    if (topW > 0f && sill < topW + 0.4f) continue;
                    if (sill < h.plate + 0.3f) continue;
                    if (f == Facade.Front && sill < porchTop + 0.3f) continue;
                    h.vents.Add(new AtticVent { facade = f, shape = tri ? "tri" : "rect", u = DetroitDims.Snap((us + ue) * 0.5f, 0.05f), sill = sill, width = w, height = vh });
                }
            }

            // flat-roofed flats: a bracketed cornice across the front (the parapet drops to the side walls' height)
            if (rf.type == "flat" && r.Chance(0.6f))
            {
                h.cornice = "bracketed";
                rf.parapet = 0.45f;
            }

            // frame porches stand on piers with lattice between them
            var pc = h.porch;
            if (pc.enabled && pc.floorSlot == "R_PorchFloor" && r.Chance(0.8f)) pc.skirt = "lattice";

            // divided lites: Craftsman 3-over-1 upper sashes, Colonial 6-over-6 (replacement windows are plain)
            float m31, m66;
            switch (st)
            {
                case StoryStyle.Colonial: m31 = 0.1f; m66 = 0.6f; break;
                case StoryStyle.WorkerCottage: m31 = 0.25f; m66 = 0.25f; break;
                default: m31 = 0.6f; m66 = 0.05f; break;
            }
            if (s.condition == PropertyCondition.Renovated) { m31 *= 0.35f; m66 *= 0.5f; }
            float gx = r.Value;
            string grille = gx < m31 ? "M31" : gx < m31 + m66 ? "M66" : "";
            bool allFloors = r.Chance(0.7f);        // otherwise only the front's original sashes survive
            if (grille.Length > 0)
                foreach (var o in h.openings)
                {
                    if (o.kind != OpeningKind.Window || o.boarded || !o.family.StartsWith("DH") && !o.family.StartsWith("ADH")) continue;
                    if (!allFloors && o.facade != Facade.Front) continue;
                    o.grille = grille;
                }

            // enclosed porches (glazed above a solid knee wall, a door at the steps)
            if (pc.enabled && st != StoryStyle.Colonial)
            {
                float enc = st == StoryStyle.SideGableBungalow || st == StoryStyle.FrontGableBungalow || st == StoryStyle.CraftsmanFrame ? 0.22f
                          : st == StoryStyle.WorkerCottage ? 0.18f : st == StoryStyle.TwoFlat ? 0.1f : 0.12f;
                if (r.Chance(enc))
                {
                    pc.enclosed = true;
                    if (pc.rail != "knee") pc.rail = h.cladding == "siding" ? "kneeSided" : "knee";
                    pc.railH = Mathf.Max(pc.railH, 0.8f);
                }
            }
            // iron handrails up the porch steps
            if (pc.enabled && r.Chance(s.condition >= PropertyCondition.Aged ? 0.7f : 0.5f))
                pc.stairRails = r.WeightedIndex(new[] { 0.25f, 0.25f, 0.5f }) + 1;

            PlanPorchProps(h, r, s);

            h.grime = GrimeFor(s.condition, r);
            PlanStorms(h, r, s);
        }

        /// <summary>Aluminum triple-track storm windows over the sashes: most common on average / aging houses.</summary>
        internal static void PlanStorms(HousePlan h, DetRandom r, PropertySpec s)
        {
            float p;
            switch (s.condition)
            {
                case PropertyCondition.Renovated: p = 0.08f; break;
                case PropertyCondition.WellMaintained: p = 0.4f; break;
                case PropertyCondition.Average: p = 0.55f; break;
                case PropertyCondition.Aged: p = 0.6f; break;
                case PropertyCondition.Weathered: p = 0.5f; break;
                default: p = 0.35f; break;
            }
            if (!r.Chance(p)) return;
            foreach (var o in h.openings)
                if (o.kind == OpeningKind.Window && o.InMainWall && o.level <= 1 && !o.boarded && (o.family.StartsWith("DH") || o.family.StartsWith("PIC3")))
                    o.storm = true;
        }

        /// <summary>How much dirt shows (sill streaks, splash-back): by condition, with a little spread.</summary>
        internal static float GrimeFor(PropertyCondition c, DetRandom r)
        {
            float g;
            switch (c)
            {
                case PropertyCondition.Renovated: g = 0.08f; break;
                case PropertyCondition.WellMaintained: g = 0.25f; break;
                case PropertyCondition.Average: g = 0.45f; break;
                case PropertyCondition.Aged: g = 0.68f; break;
                case PropertyCondition.Weathered: g = 0.8f; break;
                default: g = 0.92f; break;
            }
            return Mathf.Clamp01(g + r.Range(-0.1f, 0.1f));
        }

        // =====================================================================================

        /// <summary>Front doors: every kit style, weighted toward the 1910s-30s ones (Craftsman three-lite, oval glass, nine-lite).</summary>
        static string PeriodDoor(StoryStyle st, DetRandom r)
        {
            float[] w;
            var ids = new[] { "Craftsman", "Oval", "Lite9", "Panel6", "HalfMoon", "Lite3", "Flush" };
            switch (st)
            {
                case StoryStyle.Colonial: w = new[] { 0.05f, 0.1f, 0.25f, 0.4f, 0.12f, 0.04f, 0.04f }; break;
                case StoryStyle.WorkerCottage: w = new[] { 0.12f, 0.24f, 0.28f, 0.14f, 0.08f, 0.06f, 0.08f }; break;
                case StoryStyle.TwoFlat: w = new[] { 0.3f, 0.22f, 0.2f, 0.12f, 0.06f, 0.05f, 0.05f }; break;
                default: w = new[] { 0.36f, 0.18f, 0.16f, 0.12f, 0.08f, 0.05f, 0.05f }; break;
            }
            return ids[r.WeightedIndex(w)];
        }

        static List<string> FrontSequence(StoryStyle st, float W, DetRandom r)
        {
            switch (st)
            {
                case StoryStyle.Colonial: return new List<string> { "WIN", "DOOR", "WIN" };
                case StoryStyle.TwoFlat: return new List<string> { "DOOR", "DOOR2", "BIG" };
                case StoryStyle.WorkerCottage: return new List<string> { "DOOR", "BIG" };
                case StoryStyle.BrickAndSiding:
                    return r.Chance(0.5f) || W < 8.0f ? new List<string> { "DOOR", "BIG" } : new List<string> { "WIN", "DOOR", "WIN" };
                default:
                    return W >= 8.8f && r.Chance(0.4f) ? new List<string> { "WIN", "DOOR", "WIN" } : new List<string> { "DOOR", "BIG" };
            }
        }

        /// <summary>
        /// A window on a given level (0 first floor, 1 second floor) near u: snapped to 0.1,
        /// clamped inside the corner margins, 0.40 m piers to vertically overlapping openings.
        /// </summary>
        static bool Win(HousePlan h, Facade f, string family, float u, string room, int level, bool bars, bool awning, DetRandom r,
                        List<(float u0, float u1)> blocked = null)
        {
            var fam = DetroitDims.Windows[family];
            float L = h.FacadeLength(f);
            float lo = Mathf.Ceil((DetroitDims.CornerMin + fam.width * 0.5f) / 0.1f - 1e-3f) * 0.1f;
            float hi = Mathf.Floor((L - DetroitDims.CornerMin - fam.width * 0.5f) / 0.1f + 1e-3f) * 0.1f;
            if (lo > hi + 1e-4f) return false;
            float sill = (level == 1 ? h.floor2 : h.ffl) + fam.sill;
            u = DetroitDims.Snap(u, 0.1f);
            foreach (var du in RanchPlanner.Shifts)
            {
                float cu = u + du;
                if (cu < lo - 1e-4f || cu > hi + 1e-4f) continue;
                if (RanchPlanner.OverlapsAny(h, f, cu, fam.width, DetroitDims.PierMin + 0.02f, sill, sill + fam.height)) continue;
                bool hit = false;
                if (blocked != null)
                    foreach (var b in blocked) if (cu + fam.width * 0.5f > b.u0 && cu - fam.width * 0.5f < b.u1) { hit = true; break; }
                if (hit) continue;
                var o = RanchPlanner.AddOpening(h, f, OpeningKind.Window, family, cu, sill, room);
                o.piece = DetroitDims.WindowPieceFor(family, out float sy);
                o.scaleY = sy;
                o.level = level;
                o.bars = bars && level == 0 && family != "GB_06" && !family.StartsWith("PIC3");
                o.awning = awning && level == 1 && family.StartsWith("DH");
                o.interior = RanchPlanner.PickInterior(r, room);
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------------------ roof

        static RoofPlan PlanRoof(StoryStyle st, StyleSpec sp, float W, float D, DetRandom r, bool frame, RoofPlan keep)
        {
            var roof = new RoofPlan();
            int pi = r.WeightedIndex(sp.pitchW);
            roof.pitchId = sp.pitches[pi];
            roof.overhang = sp.overhang;
            roof.rake = st == StoryStyle.Colonial ? 0.2f : 0.3f;
            switch (st)
            {
                case StoryStyle.SideGableBungalow:
                case StoryStyle.CraftsmanFrame:
                    roof.type = "gable"; roof.ridgeAlongX = true;
                    roof.gableCladding = frame || r.Chance(0.55f) ? "siding" : "brick";
                    break;
                case StoryStyle.Colonial:
                    roof.type = "gable"; roof.ridgeAlongX = true;
                    roof.gableCladding = frame ? "siding" : "brick";
                    break;
                case StoryStyle.FrontGableBungalow:
                case StoryStyle.WorkerCottage:
                    roof.type = "gable"; roof.ridgeAlongX = false;
                    roof.gableCladding = frame || r.Chance(0.5f) ? "siding" : "brick";
                    break;
                case StoryStyle.TwoFlat:
                    if (r.Chance(0.4f)) { roof.type = "flat"; roof.parapet = DetroitDims.Snap(r.Range(0.7f, 1.1f), 0.05f); roof.pitchId = "P3"; }
                    else roof.type = "hip";
                    roof.gableCladding = "brick";
                    break;
                default:   // Foursquare, BrickAndSiding
                    roof.type = Mathf.Abs(W - D) < 0.4f ? "pyramid" : "hip";
                    roof.gableCladding = "brick";
                    break;
            }
            if (keep != null && keep.type == roof.type)
            {
                roof.pitchId = keep.pitchId;
                roof.overhang = keep.overhang;
                roof.gableCladding = keep.gableCladding;
            }
            roof.pitch = DetroitDims.Pitch[roof.pitchId];
            if (roof.type == "hip" || roof.type == "pyramid") roof.ridgeAlongX = W >= D;
            return roof;
        }

        // ------------------------------------------------------------------------------ porch

        static void PlanPorch(HousePlan h, StoryStyle st, DetRandom r, bool frame, Opening door, Opening door2)
        {
            var pc = h.porch;
            pc.enabled = true;
            float W = h.width;
            float doorU = door != null ? (door2 != null ? (door.u + door2.u) * 0.5f : door.u) : W * 0.5f;

            // extent + depth
            pc.x0 = 0f;
            pc.x1 = W;
            switch (st)
            {
                case StoryStyle.Colonial:
                {
                    float pw = DetroitDims.Snap(r.Range(2.6f, 3.2f), 0.1f);
                    pc.x0 = Mathf.Clamp(doorU - pw * 0.5f, 0.3f, W - pw - 0.3f);
                    pc.x1 = pc.x0 + pw;
                    pc.depth = 1.5f;
                    break;
                }
                case StoryStyle.WorkerCottage:
                    pc.depth = DetroitDims.Snap(r.Range(1.8f, 2.2f), 0.1f);
                    if (r.Chance(0.5f))
                    {
                        float pw = DetroitDims.Snap(W * r.Range(0.6f, 0.75f), 0.1f);
                        pc.x0 = doorU < W * 0.5f ? 0f : W - pw;
                        pc.x1 = pc.x0 + pw;
                    }
                    break;
                default:
                    pc.depth = DetroitDims.Snap(r.Range(2.3f, 2.7f), 0.1f);
                    break;
            }

            // roof
            switch (st)
            {
                case StoryStyle.SideGableBungalow: pc.roof = r.Chance(0.55f) ? "engaged" : "gable"; break;
                case StoryStyle.CraftsmanFrame: pc.roof = r.Chance(0.6f) ? "engaged" : "gable"; break;
                case StoryStyle.FrontGableBungalow: pc.roof = r.WeightedIndex(new[] { 0.5f, 0.3f, 0.2f }) switch { 0 => "halfhip", 1 => "shed", _ => "gable" }; break;
                case StoryStyle.WorkerCottage: pc.roof = r.Chance(0.6f) ? "shed" : "halfhip"; break;
                case StoryStyle.Colonial: pc.roof = "gable"; break;
                case StoryStyle.TwoFlat: pc.roof = r.Chance(0.65f) ? "flat" : "halfhip"; break;
                default: pc.roof = r.Chance(0.75f) ? "halfhip" : "shed"; break;
            }
            // partial-width gable porch on side-gable bungalows (the "bottom-middle" Detroit bungalow),
            // and a smaller, lower one in front of a front gable so the attic window stays visible
            if (pc.roof == "gable" && (st == StoryStyle.SideGableBungalow || st == StoryStyle.CraftsmanFrame || st == StoryStyle.FrontGableBungalow))
            {
                float frac = st == StoryStyle.FrontGableBungalow ? r.Range(0.5f, 0.62f) : r.Range(0.55f, 0.75f);
                float pw = DetroitDims.Snap(Mathf.Clamp(W * frac, 3.6f, W), 0.1f);
                pc.x0 = Mathf.Clamp(DetroitDims.Snap(doorU - pw * 0.5f, 0.1f), 0f, W - pw);
                pc.x1 = pc.x0 + pw;
            }

            pc.floorY = h.ffl - 0.05f;
            pc.floorSlot = frame ? "R_PorchFloor" : "R_Concrete";
            pc.upper = false;
            if (pc.roof == "engaged")
            {
                pc.beamY = h.plate - 0.3f;
                h.roofZ0 = -pc.depth;
            }
            else if (st == StoryStyle.TwoFlat && pc.roof == "flat")
            {
                pc.upper = true;
                pc.upperFloorY = h.floor2 - 0.05f;
                pc.beamY = pc.upperFloorY - 0.3f - 0.25f;
                pc.upperBeamY = h.plate - 0.55f;
                pc.upperRoof = "flat";
                pc.upperSupport = r.Chance(0.6f) ? "square" : "pierSquare";
                pc.upperRail = "balusters";
            }
            else pc.beamY = h.stories == 2 ? h.ffl + 2.45f : Mathf.Min(h.ffl + 2.45f, h.plate - 0.45f);

            // roof pitch: two-story porch roofs die into the wall below the second-floor sills
            float run = pc.depth + 0.3f;
            float yEp = pc.beamY + 0.3f + DetroitDims.FasciaHeight;
            switch (pc.roof)
            {
                case "halfhip":
                case "shed":
                {
                    float p = r.Range(0.2f, 0.3f);
                    if (h.stories == 2) p = Mathf.Clamp((h.floor2 + 0.8f - 0.15f - yEp) / run, 0.1f, p);
                    pc.roofPitch = p;
                    pc.roofBack = 0f;
                    if (h.stories == 1 && h.roof.ridgeAlongX)
                    {
                        // a lean-to under a low side-gable eave: run it back until it dies into the main roof
                        float pm = h.roof.pitch, yEm = h.roof.EaveTop(h.plate), tEm = -h.roof.overhang;
                        float zMeet = (yEp - pc.roofPitch * (-pc.depth - 0.3f) - yEm + pm * tEm) / (pm - pc.roofPitch);
                        pc.roofBack = Mathf.Max(0f, zMeet + 0.25f);
                    }
                    break;
                }
                case "gable":
                {
                    pc.roofPitch = st == StoryStyle.Colonial ? r.Range(0.5f, 0.62f)
                                 : st == StoryStyle.FrontGableBungalow ? r.Range(0.42f, 0.5f)
                                 : Mathf.Clamp(h.roof.pitch, 0.6f, 0.9f);
                    pc.roofBack = 0f;
                    if (st == StoryStyle.SideGableBungalow || st == StoryStyle.CraftsmanFrame)
                    {
                        // cross gable: the porch ridge runs back until it dies into the main slope
                        float ridgeP = yEp + (pc.Width * 0.5f + 0.3f) * pc.roofPitch;
                        float pm = h.roof.pitch, yEm = h.roof.EaveTop(h.plate), tEm = -h.roof.overhang;
                        pc.roofBack = Mathf.Max(0f, tEm + (ridgeP - yEm) / pm + 0.3f);
                    }
                    pc.pediment = frame || r.Chance(0.6f) ? "R_Siding" : "R_Brick";
                    break;
                }
                default:
                    pc.roofPitch = 0f;
                    break;
            }

            // supports + rail
            string support, rail;
            switch (st)
            {
                case StoryStyle.Colonial: support = "round"; rail = "none"; break;
                case StoryStyle.WorkerCottage: support = r.Chance(0.7f) ? "square" : "pierSquare"; rail = r.Chance(0.6f) ? "balusters" : "none"; break;
                case StoryStyle.CraftsmanFrame: support = r.Chance(0.8f) ? "pierColumn" : "pierSquare"; rail = r.Chance(0.7f) ? "balusters" : "knee"; break;
                case StoryStyle.TwoFlat: support = r.Chance(0.7f) ? "brickPier" : "pierSquare"; rail = r.Chance(0.7f) ? "knee" : "balusters"; break;
                case StoryStyle.Foursquare: support = r.WeightedIndex(new[] { 0.4f, 0.3f, 0.3f }) switch { 0 => "pierColumn", 1 => "brickPier", _ => "round" }; rail = r.Chance(0.5f) ? "knee" : "balusters"; break;
                case StoryStyle.BrickAndSiding: support = r.Chance(0.7f) ? "pierColumn" : "pierSquare"; rail = r.Chance(0.6f) ? "knee" : "balusters"; break;
                default: support = r.WeightedIndex(new[] { 0.5f, 0.3f, 0.2f }) switch { 0 => "brickPier", 1 => "pierColumn", _ => "pierSquare" }; rail = r.WeightedIndex(new[] { 0.7f, 0.2f, 0.1f }) switch { 0 => "knee", 1 => "balusters", _ => "iron" }; break;
            }
            if (frame && rail == "knee" && st != StoryStyle.CraftsmanFrame) rail = "balusters";
            pc.support = support;
            pc.rail = rail;
            pc.railH = rail == "knee" ? r.Range(0.8f, 0.95f) : 0.85f;
            pc.pierSize = support == "brickPier" ? r.Range(0.55f, 0.65f) : support == "round" ? 0.42f : support == "square" ? 0.3f : r.Range(0.44f, 0.5f);

            // steps: in front of the (pair of) door(s), between the corner supports
            float sw = st == StoryStyle.Colonial ? Mathf.Min(pc.Width - 0.6f, 2.0f) : DetroitDims.Snap(r.Range(1.5f, 2.2f), 0.1f);
            if (door2 != null) sw = Mathf.Max(sw, 2.2f);
            float cheek = rail == "knee" || (!frame && r.Chance(0.6f)) ? 0.3f : 0f;
            float minX = pc.x0 + pc.pierSize + 0.1f + cheek + sw * 0.5f, maxX = pc.x1 - pc.pierSize - 0.1f - cheek - sw * 0.5f;
            pc.stepsWidth = sw;
            pc.stepsX = minX <= maxX ? Mathf.Clamp(doorU, minX, maxX) : (pc.x0 + pc.x1) * 0.5f;
            pc.risers = Mathf.Max(3, Mathf.CeilToInt(pc.floorY / 0.185f));
            pc.cheeks = cheek > 0f && st != StoryStyle.Colonial;

            // posts: the two front corners + intermediates that keep clear of the steps
            pc.posts.Clear();
            float s = pc.pierSize;
            pc.posts.Add(pc.x0 + s * 0.5f);
            pc.posts.Add(pc.x1 - s * 0.5f);
            float span = pc.Width - s;
            int inner = st == StoryStyle.Colonial ? 0 : span > 6.4f ? (support == "brickPier" ? 1 : 2) : span > 3.8f ? 1 : 0;
            float g0 = pc.stepsX - sw * 0.5f - cheek - s * 0.5f - 0.1f, g1 = pc.stepsX + sw * 0.5f + cheek + s * 0.5f + 0.1f;
            for (int k = 1; k <= inner; k++)
            {
                float px = pc.x0 + s * 0.5f + span * k / (inner + 1);
                if (px > g0 && px < g1) px = px - g0 < g1 - px ? g0 : g1;
                bool clear = px - s > pc.x0 + s && px + s < pc.x1 - s;
                foreach (var q in pc.posts) if (Mathf.Abs(q - px) < s + 0.6f) clear = false;
                if (clear) pc.posts.Add(px);
            }

            // the walks, basement windows and downspouts read the steps through the front stoop
            var stp = h.frontStoop;
            stp.enabled = true;
            stp.facade = Facade.Front;
            stp.u = pc.stepsX;
            stp.width = pc.stepsWidth + cheek * 2f;
            stp.depth = pc.depth;
            stp.risers = pc.risers;
            stp.run = pc.StepsRun;
            stp.piece = null;
            stp.cover = "porch";
        }

        /// <summary>Top of the porch roof where it meets the front wall (attic windows go above it).</summary>
        public static float PorchRoofTop(HousePlan h)
        {
            var pc = h.porch;
            if (!pc.enabled || pc.roof == "engaged") return 0f;
            float yEp = pc.beamY + 0.3f + DetroitDims.FasciaHeight;
            switch (pc.roof)
            {
                case "halfhip":
                case "shed": return yEp + (pc.depth + 0.3f) * pc.roofPitch;
                case "gable": return yEp + (pc.Width * 0.5f + 0.3f) * pc.roofPitch;
                default: return pc.upper ? pc.upperBeamY + 0.5f : pc.beamY + 0.55f;
            }
        }

        // ------------------------------------------------------------------------------ sides + rear

        static void PlanSidesAndRear(HousePlan h, StoryStyle st, DetRandom r, PropertySpec s, LotPlan lot, RanchArchetype a, bool bars, bool awnings)
        {
            float W = h.width, D = h.depth;
            bool driveRight = lot.drivewaySide != DrivewaySide.Left;
            Facade driveF = driveRight ? Facade.Right : Facade.Left;
            Facade otherF = driveRight ? Facade.Left : Facade.Right;
            float SideU(Facade f, float fromFront) => f == Facade.Right ? fromFront : D - fromFront;
            float RearU(float xLocal) => W - xLocal;
            string sideFam = r.Chance(0.6f) ? "DH_10" : "DH2_16";
            string bedFam2 = r.Chance(0.6f) ? "DH_10" : "DH2_16";
            bool two = h.stories == 2;
            const float landing = 0.6f;   // side/rear doors open onto the stair landing between basement and first floor

            // chimney first: windows keep clear of an exterior stack
            string chim;
            switch (s.chimney)
            {
                case ChimneyChoice.Interior: chim = "interior"; break;
                case ChimneyChoice.Exterior: chim = "exterior"; break;
                case ChimneyChoice.None: chim = "none"; break;
                default:
                    float[] w = st == StoryStyle.TwoFlat ? new[] { 0.6f, 0.0f, 0.4f } : two ? new[] { 0.45f, 0.35f, 0.2f } : new[] { 0.35f, 0.45f, 0.2f };
                    chim = r.WeightedIndex(w) switch { 0 => "interior", 1 => "exterior", _ => "none" };
                    break;
            }
            if (h.roof.type == "flat" && chim == "exterior") chim = "interior";
            h.chimney = chim;
            var chimZone = new List<(float, float)>();
            if (chim == "exterior")
            {
                float f = DetroitDims.Snap(D * r.Range(0.3f, 0.5f), 0.1f);
                h.chimneyFacade = otherF;
                h.chimneyU = SideU(otherF, f);
                chimZone.Add((h.chimneyU - 0.6f - 0.8f, h.chimneyU + 0.6f + 0.8f));
            }

            // drive side: side door on the landing + stoop, kitchen window, dining window, bedrooms above
            float sideDoorF = -1f;
            int risers = RanchPlanner.RisersFor(landing);
            if (r.Chance(0.85f) && D >= 7.0f)
            {
                float run = (risers - 1) * DetroitDims.Tread;
                sideDoorF = DetroitDims.Snap(D * r.Range(0.55f, 0.68f), 0.1f);
                sideDoorF = Mathf.Min(sideDoorF, DetroitDims.SnapDown(D - 0.5f - 0.6f - run, 0.1f));
                var sd = RanchPlanner.AddOpening(h, driveF, OpeningKind.Door, "DOOR_SIDE", SideU(driveF, sideDoorF), landing, "side");
                sd.level = -1;
                h.sideDoor = "DHB_Door_Side_HalfLite";
                var ss = h.sideStoop;
                ss.enabled = true;
                ss.facade = driveF;
                ss.u = sd.u;
                ss.risers = risers;
                ss.run = run;
                ss.width = 1.2f;
                ss.depth = 0.9f;
                ss.piece = $"DHB_Stoop_SideP_W120_D090_R{risers}_{(driveF == Facade.Right ? "R" : "L")}";
                ss.railLeft = true;
                ss.cover = r.Chance(0.3f) ? "awning" : "none";
                if (ss.cover == "awning") ss.coverPiece = "DHB_Awning_Door_W160";
                // kitchen window toward the rear of the side door (above the landing: normal sill)
                float kF = sideDoorF + 0.45f + 0.8f + 0.5f;
                if (kF + 0.6f < D - 0.4f) Win(h, driveF, "DH_10", SideU(driveF, kF), "kitchen", 0, bars, false, r);
            }
            float frontF = 1.2f + DetroitDims.Windows[sideFam].width * 0.5f;
            if (sideDoorF < 0f || frontF + 1.2f < sideDoorF - 0.6f)
                Win(h, driveF, sideFam, SideU(driveF, frontF), "dining", 0, bars, false, r);
            h.details.Add(new DetailPlacement { piece = "DHB_Meter_Gas", facade = driveF, u = SideU(driveF, 0.55f), height = 0f });
            h.details.Add(new DetailPlacement { piece = "DHB_HoseBibb", facade = driveF, u = SideU(driveF, 0.95f), height = 0.45f });
            float elecF = D - 0.75f;
            if (sideDoorF > 0f && elecF - sideDoorF < 0.6f + (risers - 1) * DetroitDims.Tread + 0.4f) elecF = sideDoorF - 1.3f;
            h.details.Add(new DetailPlacement { piece = "DHB_Meter_Electric", facade = driveF, u = SideU(driveF, elecF), height = 1.30f });

            // other side: living/dining windows around the chimney
            Win(h, otherF, sideFam, SideU(otherF, 1.2f + DetroitDims.Windows[sideFam].width * 0.5f), "living", 0, bars, false, r, chimZone);
            Win(h, otherF, "DH_10", SideU(otherF, D * 0.62f), "dining", 0, bars, false, r, chimZone);
            if (D >= 10.4f) Win(h, otherF, "DH_10", SideU(otherF, D - 1.4f), "bed", 0, bars, false, r, chimZone);
            h.details.Add(new DetailPlacement { piece = "DHB_ACCondenser", facade = otherF, u = SideU(otherF, D - 1.1f), height = 0f });

            // second floor (two-story): bedrooms on both sides, a bath on the drive side
            if (two)
            {
                foreach (var f in new[] { driveF, otherF })
                {
                    Win(h, f, bedFam2, SideU(f, 1.3f + DetroitDims.Windows[bedFam2].width * 0.5f), "bed", 1, false, awnings && r.Chance(0.3f), r, f == otherF ? chimZone : null);
                    Win(h, f, "DH_10", SideU(f, D - 1.4f), "bed", 1, false, false, r, f == otherF ? chimZone : null);
                }
                Win(h, driveF, r.Chance(0.5f) ? "BA_06" : "GB_06", SideU(driveF, D * 0.55f), "bath", 1, false, false, r);
            }

            // rear: kitchen window + back door on the landing + stoop; bedrooms above
            {
                float xDrive = driveRight ? W : 0f;
                float dir = driveRight ? -1f : 1f;
                bool rearDoor = r.Chance(0.6f);
                float doorX = xDrive + dir * DetroitDims.Snap(W * 0.3f, 0.1f);
                var rearBlock = new List<(float, float)>();
                if (rearDoor)
                {
                    var rd = RanchPlanner.AddOpening(h, Facade.Rear, OpeningKind.Door, "DOOR_REAR", RearU(doorX), landing, "rear");
                    rd.level = -1;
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
                    rearBlock.Add((rs.u - 0.9f, rs.u + 0.9f));
                }
                float kX = rearDoor ? doorX - dir * (0.5f + 0.75f + 0.5f) : xDrive + dir * 1.9f;
                Win(h, Facade.Rear, "DH_10", RearU(kX), "kitchen", 0, bars, false, r, rearBlock);
                Win(h, Facade.Rear, sideFam, RearU(xDrive + dir * (W - 1.4f - 0.5f)), "bed", 0, bars, false, r, rearBlock);
                if (two)
                {
                    Win(h, Facade.Rear, "DH_10", W * 0.3f, "bed", 1, false, false, r);
                    Win(h, Facade.Rear, bedFam2, W * 0.72f, "bed", 1, false, false, r);
                }
            }
        }

        // ------------------------------------------------------------------------------ attic

        static void PlanAttic(HousePlan h, StoryStyle st, DetRandom r)
        {
            var rf = h.roof;
            if (rf.type == "flat") return;
            float porchTop = PorchRoofTop(h);
            if (rf.type == "gable")
            {
                // windows in the gable ends
                var ends = rf.ridgeAlongX ? new[] { Facade.Left, Facade.Right } : new[] { Facade.Front, Facade.Rear };
                foreach (var f in ends)
                {
                    float minSill = h.plate + (h.halfStory ? 0.45f : 0.35f);
                    if (f == Facade.Front) minSill = Mathf.Max(minSill, porchTop + 0.25f);
                    if (h.stories == 2 && !h.halfStory && r.Chance(0.3f)) continue;       // colonials: attic vents are often all there is
                    GableWindows(h, f, minSill, r, h.halfStory || f == Facade.Front ? 2 : 1);
                }
                // front dormer on side-gable half stories
                if (rf.ridgeAlongX && h.halfStory)
                {
                    string kind = st == StoryStyle.CraftsmanFrame ? (r.Chance(0.7f) ? "gable" : "shed") : (r.Chance(0.5f) ? "gable" : "shed");
                    float w = kind == "shed" ? r.Range(3.4f, 4.6f) : st == StoryStyle.CraftsmanFrame ? r.Range(3.0f, 4.2f) : r.Range(2.4f, 3.2f);
                    PlanDormer(h, Facade.Front, kind, DetroitDims.Snap(w, 0.2f), r);
                }
            }
            else
            {
                // hip / pyramid: a front dormer on foursquares (usually), sometimes on the others
                float chance = st == StoryStyle.Foursquare ? 0.85f : st == StoryStyle.TwoFlat ? 0.35f : 0.5f;
                if (r.Chance(chance))
                {
                    string kind = r.Chance(0.65f) ? "hip" : "gable";
                    PlanDormer(h, Facade.Front, kind, DetroitDims.Snap(r.Range(2.2f, 2.8f), 0.2f), r);
                }
            }
        }

        /// <summary>Attic windows centered in a gable end, as wide as fits under the rakes.</summary>
        static void GableWindows(HousePlan h, Facade f, float minSill, DetRandom r, int maxUnits)
        {
            var rf = h.roof;
            float us, ue;
            switch (f)
            {
                case Facade.Left: us = 0f; ue = h.depth - h.roofZ0; break;
                case Facade.Right: us = h.roofZ0; ue = h.depth; break;
                default: us = 0f; ue = h.width; break;
            }
            float uc = DetroitDims.Snap((us + ue) * 0.5f, 0.1f);
            float half = (ue - us) * 0.5f + rf.overhang;
            float apex = rf.EaveTop(h.plate) + half * rf.pitch - 0.16f;
            float sill = DetroitDims.Snap(minSill, 0.05f);
            float head = sill + DetroitDims.AtticWindowHeight;
            // widest option whose top corners stay under the rakes (0.25 clear)
            float maxW = 2f * (apex - head - 0.25f) / Mathf.Max(0.05f, rf.pitch);
            var opts = new List<(string fam, int count)>();
            if (maxUnits >= 2 && maxW >= 2.04f) opts.Add(("ADH_08", 2));
            if (maxW >= 1.6f) opts.Add(("ADH2_16", 1));
            if (maxW >= 0.8f) opts.Add(("ADH_08", 1));
            if (opts.Count == 0) return;
            var pick = opts[r.Chance(0.6f) ? 0 : opts.Count - 1];
            string room = "attic";
            if (pick.count == 2)
            {
                AtticWindow(h, f, "ADH_08", uc - 0.62f, sill, room, 0f, r);
                AtticWindow(h, f, "ADH_08", uc + 0.62f, sill, room, 0f, r);
            }
            else AtticWindow(h, f, pick.fam, uc, sill, room, 0f, r);
        }

        static Opening AtticWindow(HousePlan h, Facade f, string fam, float u, float sill, string room, float inset, DetRandom r)
        {
            var o = RanchPlanner.AddOpening(h, f, OpeningKind.Window, fam, u, sill, room);
            o.piece = DetroitDims.WindowPieceFor(fam, out float sy);
            o.scaleY = sy;
            o.level = 2;
            o.inset = inset;
            o.interior = RanchPlanner.PickInterior(r, "bed");
            return o;
        }

        /// <summary>
        /// Fit a dormer on the front slope: its face sits where the roof is low enough for a window,
        /// its roof stays 0.3 m under the main ridge (the pitch flattens, then the width shrinks, then
        /// a gable/hip dormer becomes a shed), and on hip roofs it stays inside the front face.
        /// </summary>
        static void PlanDormer(HousePlan h, Facade f, string kind, float width, DetRandom r)
        {
            var rf = h.roof;
            float o = rf.overhang;
            var slope = new DormerMesher.Slope { yE = rf.EaveTop(h.plate), tEave = (f == Facade.Front ? h.roofZ0 : 0f) - o, pitch = rf.pitch };
            float ridge = RanchPlanner.RidgeHeight(h);
            float L = h.FacadeLength(f);
            var d = new DormerPlan { facade = f, kind = kind, width = Mathf.Min(width, L * 0.62f), u = DetroitDims.Snap(L * 0.5f, 0.1f),
                                     pitch = kind == "shed" ? r.Range(0.18f, 0.26f) : Mathf.Clamp(rf.pitch * 0.9f, 0.45f, 0.85f),
                                     cladding = h.cladding == "siding" || r.Chance(0.6f) ? "R_Siding" : "R_Brick" };
            // hip roofs on two-stories are low: their dormers carry a short ribbon window and sit near the eave
            bool ribbon = rf.type != "gable" && !h.halfStory;
            float winH = ribbon ? DetroitDims.Windows["ARB_16"].height : DetroitDims.AtticWindowHeight;
            float above = ribbon ? 0.22f : 0.3f;
            // the face may sit forward over a porch the main roof sweeps across
            float tMin = f == Facade.Front && h.roofZ0 < -0.5f ? h.roofZ0 * 0.55f : ribbon ? 0.05f : 0.15f;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                float minSill = h.plate + (h.halfStory ? 0.35f : ribbon ? 0.25f : 0.6f);
                d.faceInset = Mathf.Max(tMin, slope.T(minSill - above));
                float sill = slope.Y(d.faceInset) + above;
                d.wallTop = sill + winH + (ribbon ? 0.15f : 0.2f);
                DormerMesher.Extent(slope, d, out float top, out float tBack);
                bool underRidge = top <= ridge - 0.3f;
                // hip / pyramid roofs: the dormer's eave corners and its ridge end must stay on the front face
                bool inFace = true;
                if (rf.type != "gable")
                {
                    float faceHalf = L * 0.5f + o;
                    float tEaves = d.kind == "shed" ? tBack : slope.T(d.wallTop + DormerMesher.Fascia);
                    inFace = faceHalf - (d.width * 0.5f + DormerMesher.Overhang) >= (tEaves - slope.tEave) + 0.1f
                          && faceHalf >= (tBack - slope.tEave) + 0.1f;
                }
                if (underRidge && inFace && tBack > d.faceInset + 0.3f)
                {
                    // windows in the face
                    float usable = d.width - 0.5f;
                    if (ribbon) AtticWindow(h, f, usable >= 1.6f ? "ARB_16" : "ADH_08", d.u, sill, "bed", d.faceInset, r);
                    else if (usable >= 3.0f) { AtticWindow(h, f, "ADH_08", d.u - 1.22f, sill, "bed", d.faceInset, r); AtticWindow(h, f, "ADH_08", d.u, sill, "bed", d.faceInset, r); AtticWindow(h, f, "ADH_08", d.u + 1.22f, sill, "bed", d.faceInset, r); }
                    else if (usable >= 2.0f && r.Chance(0.5f)) { AtticWindow(h, f, "ADH_08", d.u - 0.62f, sill, "bed", d.faceInset, r); AtticWindow(h, f, "ADH_08", d.u + 0.62f, sill, "bed", d.faceInset, r); }
                    else if (usable >= 1.6f) AtticWindow(h, f, "ADH2_16", d.u, sill, "bed", d.faceInset, r);
                    else AtticWindow(h, f, "ADH_08", d.u, sill, "bed", d.faceInset, r);
                    h.dormers.Add(d);
                    return;
                }
                if (d.kind != "shed" && d.pitch > 0.42f) d.pitch -= 0.08f;
                else if (d.width > 2.0f) d.width -= 0.4f;
                else if (d.kind != "shed") { d.kind = "shed"; d.pitch = 0.2f; d.width = Mathf.Min(width, L * 0.5f); }
                else return;   // no dormer fits this roof
            }
        }

        // ------------------------------------------------------------------------------ chimney + roof details

        static void PlanRoofDetails(HousePlan h, DetRandom r, RanchArchetype a)
        {
            var rf = h.roof;
            // chimney top
            if (h.chimney == "interior")
            {
                float ridgeY = RanchPlanner.RidgeHeight(h);
                float x, z;
                if (rf.type == "gable" && rf.ridgeAlongX)
                {
                    float zr = (h.roofZ0 + h.depth) * 0.5f;
                    x = DetroitDims.Snap(h.width * r.Range(0.3f, 0.7f), 0.1f);
                    z = zr + r.Range(0.45f, 0.8f);
                }
                else if (rf.type == "gable")
                {
                    x = h.width * 0.5f + (r.Chance(0.5f) ? 1f : -1f) * r.Range(0.45f, 0.8f);
                    z = DetroitDims.Snap(h.depth * r.Range(0.35f, 0.65f), 0.1f);
                }
                else
                {
                    x = DetroitDims.Snap(h.width * r.Range(0.35f, 0.65f), 0.1f);
                    z = DetroitDims.Snap(h.depth * r.Range(0.45f, 0.65f), 0.1f);
                }
                float top = rf.type == "flat" ? h.plate + rf.parapet + 0.9f : Mathf.Max(RanchPlanner.RoofHeightAt(h, x, z) + 0.9f, ridgeY + 0.6f);
                h.chimneyPos = new Vector3(x, top, z);
            }
            else if (h.chimney == "exterior")
            {
                Vector3 p = h.FacadePoint(h.chimneyFacade, h.chimneyU, 0f) - h.Origin;
                Vector3 q = p - HousePlan.Normal(h.chimneyFacade) * 2.5f;
                float top = Mathf.Max(RanchPlanner.RoofHeightAt(h, q.x, q.z) + 0.6f, rf.EaveTop(h.plate) + 1.4f);
                h.chimneyPos = new Vector3(p.x, top, p.z);
            }

            // downspouts
            if (rf.type == "flat")
            {
                RanchPlanner.AddDownspout(h, Facade.Rear, 0.25f);
                RanchPlanner.AddDownspout(h, Facade.Rear, h.width - 0.25f);
            }
            else if (rf.type == "gable" && rf.ridgeAlongX)
            {
                RanchPlanner.AddDownspout(h, Facade.Rear, 0.18f);
                RanchPlanner.AddDownspout(h, Facade.Rear, h.width - 0.18f);
            }
            else
            {
                foreach (var f in new[] { Facade.Right, Facade.Left })
                {
                    float L = h.FacadeLength(f);
                    RanchPlanner.AddDownspout(h, f, 0.18f);
                    RanchPlanner.AddDownspout(h, f, L - 0.18f);
                }
            }
            // vents on the rear slope
            if (rf.type != "flat")
            {
                int n = r.Range(1, 3);
                for (int i = 0; i < n; i++)
                {
                    float x = rf.ridgeAlongX ? Mathf.Lerp(h.width * 0.3f, h.width * 0.7f, (i + 0.5f) / n) : h.width * 0.5f + 1.0f;
                    float z = rf.ridgeAlongX ? (h.roofZ0 + h.depth) * 0.5f + 1.2f : Mathf.Lerp(h.depth * 0.35f, h.depth * 0.7f, (i + 0.5f) / n);
                    h.roofVents.Add(new Vector3(x, 0f, z));
                }
            }
            h.dish = r.Chance(a.dishChance * 0.8f);
        }
    }
}
