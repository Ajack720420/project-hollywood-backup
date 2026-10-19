using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    /// <summary>Garage, driveway, front yard (walks, beds, plants, trees), fences and backyard planning.</summary>
    public static class SitePlanners
    {
        // ======================================================================= garage
        public static GaragePlan PlanGarage(PropertySpec s, LotPlan lot, HousePlan h, DetRandom r)
        {
            var g = new GaragePlan();
            if (s.garage == GarageType.None) return g;
            bool hasDrive = lot.drivewaySide != DrivewaySide.None;
            GarageAccess access = s.garageAccess;
            if (access == GarageAccess.Auto)
                access = !hasDrive ? GarageAccess.Alley : (lot.alley && r.Chance(0.25f) ? GarageAccess.Alley : GarageAccess.Driveway);
            if (access == GarageAccess.Alley && !lot.alley && hasDrive) access = GarageAccess.Driveway;
            if (access == GarageAccess.Driveway && !hasDrive) access = GarageAccess.Alley;   // no curb cut: the alley is the only way in
            if (!hasDrive && !lot.alley) return g;

            g.enabled = true;
            g.cars = s.garage == GarageType.TwoCar ? 2 : 1;
            g.width = g.cars == 2 ? 6.0f : 3.6f;
            g.depth = g.cars == 2 ? 6.6f : 6.0f;

            string wall;
            switch (s.garageMaterial)
            {
                case GarageMaterial.Siding: wall = "siding"; break;
                case GarageMaterial.Brick: wall = "brick"; break;
                case GarageMaterial.Wood: wall = "wood"; break;
                default:
                    float[] w = s.condition >= PropertyCondition.Weathered ? new[] { 0.3f, 0.2f, 0.5f } :
                        s.condition == PropertyCondition.Renovated ? new[] { 0.7f, 0.3f, 0.0f } : new[] { 0.45f, 0.27f, 0.28f };
                    wall = new[] { "siding", "brick", "wood" }[r.WeightedIndex(w)];
                    break;
            }
            g.wall = wall;
            g.roof = s.garageRoof == GarageRoof.Hip ? "hip" : s.garageRoof == GarageRoof.Gable ? "gable" : (wall == "brick" && r.Chance(0.4f) ? "hip" : "gable");
            if (g.roof == "hip" && wall != "brick") g.roof = "gable";   // the kit only has brick hip garages
            string style;
            if (wall == "wood" && r.Chance(0.55f)) style = "Old";
            else if (s.condition == PropertyCondition.Renovated) style = r.Chance(0.6f) ? "Modern" : "Panel";
            else style = r.WeightedIndex(new[] { 0.62f, 0.13f, 0.25f }) switch { 0 => "Panel", 1 => "Modern", _ => "Old" };
            g.doorPiece = $"DHB_GDoor_{g.cars}_{style}";
            g.doorFacesStreet = access == GarageAccess.Driveway;

            // position: rear of the lot on the driveway side (or the house's far side when there is no drive)
            float rear = lot.depth - r.Range(0.5f, 0.9f);
            bool right = lot.drivewaySide != DrivewaySide.Left;
            float sideGap = r.Range(0.35f, 0.6f);
            float cx;
            if (hasDrive)
            {
                float driveC = right ? lot.width - 0.4f - RanchPlanner.DriveWidthFor(s) * 0.5f : 0.4f + RanchPlanner.DriveWidthFor(s) * 0.5f;
                cx = right ? Mathf.Min(driveC, lot.width - sideGap - g.width * 0.5f) : Mathf.Max(driveC, sideGap + g.width * 0.5f);
                if (g.cars == 2) cx = right ? lot.width - sideGap - g.width * 0.5f : sideGap + g.width * 0.5f;
            }
            else cx = right ? lot.width - sideGap - g.width * 0.5f : sideGap + g.width * 0.5f;
            g.x = cx;
            g.z = g.doorFacesStreet ? rear - g.depth : rear;
            // service door faces the yard (toward the lot center)
            bool yardIsLeft = cx > lot.width * 0.5f;
            g.serviceSide = g.doorFacesStreet ? (yardIsLeft ? "L" : "R") : (yardIsLeft ? "R" : "L");
            g.piece = $"DHB_Garage_{g.cars}_{Cap(g.roof)}_{Cap(wall)}_{g.serviceSide}";
            g.hoop = s.backyard == BackyardPreset.Family ? r.Chance(0.6f) : r.Chance(0.12f);
            return g;
        }

        static string Cap(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);

        // ======================================================================= driveway
        public static DrivewayPlan PlanDriveway(PropertySpec s, LotPlan lot, HousePlan h, GaragePlan g, DetRandom r)
        {
            var d = new DrivewayPlan();
            if (lot.drivewaySide == DrivewaySide.None) return d;
            d.enabled = true;
            d.side = lot.drivewaySide;
            float w = RanchPlanner.DriveWidthFor(s);
            if (d.side == DrivewaySide.Right) { d.x1 = lot.width - 0.4f; d.x0 = d.x1 - w; }
            else { d.x0 = 0.4f; d.x1 = d.x0 + w; }
            d.zStart = 0f;
            switch (s.driveway)
            {
                case DrivewayMaterial.Asphalt: d.material = "Asphalt"; break;
                case DrivewayMaterial.TwoStrip: d.material = "TwoStrip"; break;
                case DrivewayMaterial.Auto:
                    d.material = r.WeightedIndex(new[] { 0.72f, 0.16f, s.condition >= PropertyCondition.Aged ? 0.18f : 0.06f }) switch { 0 => "Concrete", 1 => "Asphalt", _ => "TwoStrip" };
                    break;
                default: d.material = "Concrete"; break;
            }
            if (g.enabled && g.doorFacesStreet)
            {
                d.zEnd = g.z;
                float pw = g.cars == 2 ? g.width : Mathf.Max(w, g.width - 0.4f);
                float px0 = g.x - pw * 0.5f, px1 = g.x + pw * 0.5f;
                px0 = Mathf.Min(px0, d.x0);
                px1 = Mathf.Max(px1, d.x1);
                float padDepth = g.cars == 2 ? 6.0f : 3.0f;
                d.pad = new LotRect(px0, g.z - padDepth, px1, g.z);
            }
            else
            {
                // parking pad beside/behind the house (alley garage or no garage)
                d.zEnd = Mathf.Min(h.z + h.depth + 4.0f, lot.depth - 1.0f);
                d.pad = new LotRect(d.x0 - (d.side == DrivewaySide.Right ? 0.6f : 0f), d.zEnd - 5.5f, d.x1 + (d.side == DrivewaySide.Left ? 0.6f : 0f), d.zEnd);
            }
            return d;
        }

        // ======================================================================= front yard
        public static FrontYardPlan PlanFrontYard(PropertySpec s, LotPlan lot, HousePlan h, DrivewayPlan d, DetRandom r, KitCatalog kit)
        {
            var y = new FrontYardPlan();
            y.lawn = LawnFor(s.frontLawn, s.condition, r, false);
            var st = h.frontStoop;
            if (st.enabled)
            {
                float doorX = h.x + st.u;
                float stoopFrontZ = h.z - st.depth - st.run;
                FrontWalkChoice fw = s.frontWalk;
                if (fw == FrontWalkChoice.Auto)
                    fw = !d.enabled ? FrontWalkChoice.SidewalkToStoop : (FrontWalkChoice)(1 + r.WeightedIndex(new[] { 0.55f, 0.3f, 0.15f }));
                if (fw == FrontWalkChoice.SidewalkToStoop || fw == FrontWalkChoice.Both)
                {
                    var wk = new WalkPlan { width = r.Chance(0.7f) ? 1.2f : 0.9f };
                    wk.path.Add(new Vector2(doorX, 0f));
                    wk.path.Add(new Vector2(doorX, stoopFrontZ));
                    y.walks.Add(wk);
                }
                if ((fw == FrontWalkChoice.DrivewayToStoop || fw == FrontWalkChoice.Both) && d.enabled)
                {
                    var wk = new WalkPlan { width = 0.9f };
                    float z = stoopFrontZ - 0.45f;
                    float driveEdge = d.side == DrivewaySide.Right ? d.x0 : d.x1;
                    wk.path.Add(new Vector2(driveEdge, z));
                    wk.path.Add(new Vector2(doorX, z));
                    wk.path.Add(new Vector2(doorX, stoopFrontZ));
                    y.walks.Add(wk);
                }
            }

            // foundation bed + shrubs along the front facade
            float density = s.vegetation == VegetationDensity.None ? 0f : s.vegetation == VegetationDensity.Light ? 0.55f : s.vegetation == VegetationDensity.Medium ? 1f : 1.3f;
            bool mulchBed = s.condition <= PropertyCondition.Average && r.Chance(s.condition == PropertyCondition.Renovated ? 0.9f : 0.55f);
            float bedDepth = r.Range(0.8f, 1.1f);
            if (density > 0f)
            {
                var stoopLo = st.enabled ? h.x + st.u - st.width * 0.5f - 0.25f : float.MaxValue;
                var stoopHi = st.enabled ? h.x + st.u + st.width * 0.5f + 0.25f : float.MinValue;
                // beds and shrubs follow the front line: the porch front where there is a porch
                var pc = h.porch;
                bool InPorch(float x) => pc.enabled && x >= h.x + pc.x0 - 0.15f && x <= h.x + pc.x1 + 0.15f;
                float FrontAt(float x) => InPorch(x) ? h.z - pc.depth : h.z;
                if (mulchBed)
                {
                    var cuts = new SortedSet<float> { h.x, h.x + h.width };
                    if (pc.enabled) { cuts.Add(Mathf.Clamp(h.x + pc.x0, h.x, h.x + h.width)); cuts.Add(Mathf.Clamp(h.x + pc.x1, h.x, h.x + h.width)); }
                    var cl = new List<float>(cuts);
                    for (int i = 0; i + 1 < cl.Count; i++)
                    {
                        float a = cl[i], b = cl[i + 1];
                        if (b - a < 0.3f) continue;
                        float zf = FrontAt((a + b) * 0.5f);
                        if (stoopLo < b && stoopHi > a)
                        {
                            if (stoopLo - a > 0.3f) y.beds.Add(new LotRect(a, zf - bedDepth, stoopLo, zf));
                            if (b - stoopHi > 0.3f) y.beds.Add(new LotRect(stoopHi, zf - bedDepth, b, zf));
                        }
                        else y.beds.Add(new LotRect(a, zf - bedDepth, b, zf));
                    }
                }
                float spacing = r.Range(1.0f, 1.35f) / density;
                bool overgrown = s.condition >= PropertyCondition.Weathered;
                for (float x = h.x + 0.55f; x < h.x + h.width - 0.45f; x += spacing * r.Range(0.9f, 1.1f))
                {
                    if (x > stoopLo - 0.2f && x < stoopHi + 0.2f) continue;
                    float u = x - h.x;
                    float sillAbove = 99f;
                    if (InPorch(x)) sillAbove = pc.floorY + 0.45f;      // in front of the porch skirt / knee wall
                    else
                        foreach (var o in h.openings)
                            if (o.facade == Facade.Front && o.kind != OpeningKind.Basement && o.level == 0 && u > o.U0 - 0.3f && u < o.U1 + 0.3f) sillAbove = Mathf.Min(sillAbove, o.sill);
                    bool corner = u < 0.8f || u > h.width - 0.8f;
                    string piece;
                    float maxH = sillAbove - 0.1f;
                    if (overgrown) piece = "DHB_Shrub_Overgrown";
                    else if (corner && r.Chance(0.35f) && sillAbove > 50f) piece = "DHB_Shrub_Juniper";
                    else if (maxH >= 1.25f && r.Chance(0.5f)) piece = "DHB_Shrub_Yew_L";
                    else if (maxH >= 0.95f) piece = r.Chance(0.6f) ? "DHB_Shrub_Yew_M" : "DHB_Shrub_Box_S";
                    else piece = r.Chance(0.5f) ? "DHB_Shrub_Yew_S" : "DHB_Shrub_Box_S";
                    float scale = r.Range(0.85f, 1.12f);
                    float plantH = kit?.Get(piece)?.MetaFloat("height", 1f) ?? 1f;
                    if (!overgrown && plantH * scale > maxH) scale = Mathf.Max(0.6f, maxH / plantH);
                    y.plants.Add(new PlantPlacement { piece = piece, pos = new Vector2(x, FrontAt(x) - bedDepth * 0.5f), yaw = r.Range(0f, 360f), scale = scale });
                }
                // flowers in maintained mulch beds
                if (mulchBed && s.condition <= PropertyCondition.WellMaintained)
                    foreach (var b in y.beds)
                        for (float x = b.xMin + 0.4f; x < b.xMax - 0.3f; x += r.Range(0.9f, 1.4f))
                            y.plants.Add(new PlantPlacement { piece = r.Chance(0.5f) ? "DHB_Flowers_A" : "DHB_Flowers_B", pos = new Vector2(x, b.zMin + 0.2f), yaw = r.Range(0, 360), scale = 1f });
            }

            // street tree in the tree lawn
            if (s.streetTree && lot.rightOfWay && r.Chance(0.8f))
            {
                float tz = -(lot.sidewalkWidth + lot.treeLawn * 0.5f);
                float tx = -1f;
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    float cand = r.Range(1.8f, lot.width - 1.8f);
                    if (d.enabled && cand > d.x0 - 3.2f && cand < d.x1 + 3.2f) continue;
                    tx = cand;
                    break;
                }
                if (tx > 0f)
                {
                    string kind = s.condition >= PropertyCondition.Weathered && r.Chance(0.3f) ? "DHB_Stump" : (r.Chance(0.62f) ? "DHB_Tree_Street_Maple" : "DHB_Tree_Street_Locust");
                    y.trees.Add(new PlantPlacement { piece = kind, pos = new Vector2(tx, tz), yaw = r.Range(0, 360), scale = r.Range(0.85f, 1.1f) });
                }
            }
            // front yard tree
            if (density > 0f && r.Chance(0.3f * density))
            {
                for (int attempt = 0; attempt < 16; attempt++)
                {
                    var p = new Vector2(r.Range(2.0f, lot.width - 2.0f), r.Range(1.8f, h.FrontZ - 3.0f));
                    if (h.FrontZ - p.y < 3.0f) continue;
                    if (d.enabled && p.x > d.x0 - 1.8f && p.x < d.x1 + 1.8f) continue;
                    bool nearWalk = false;
                    foreach (var w in y.walks) if (DistToPolyline(p, w.path) < 1.8f) nearWalk = true;
                    if (nearWalk) continue;
                    string kind = r.Chance(0.55f) ? "DHB_Tree_Ornamental" : "DHB_Tree_Spruce";
                    y.trees.Add(new PlantPlacement { piece = kind, pos = p, yaw = r.Range(0, 360), scale = r.Range(0.85f, 1.1f) });
                    break;
                }
            }
            PlanFrontHedge(s, lot, h, d, y, r, kit);    // last: its draws never shift the yard above
            return y;
        }

        const string HedgePiece = "DHB_Hedge_L100";

        /// <summary>
        /// Privet/boxwood hedge along the front lot line (instead of a front fence), open at the walks
        /// and the drive; sometimes turning down the side lot line on the side away from the drive.
        /// Trimmed on kept houses, taller and looser on aging ones.
        /// </summary>
        static void PlanFrontHedge(PropertySpec s, LotPlan lot, HousePlan h, DrivewayPlan d, FrontYardPlan y, DetRandom r, KitCatalog kit)
        {
            // these coverages always build a front fence (chain-link when no style is chosen)
            bool frontFence = s.fenceCoverage == FenceCoverage.Front || s.fenceCoverage == FenceCoverage.FullProperty;
            if (frontFence || s.frontHedge == HedgeChoice.None || (kit != null && !kit.Has(HedgePiece))) return;
            if (s.frontHedge == HedgeChoice.Auto)
            {
                if (s.vegetation == VegetationDensity.None) return;
                float chance;
                switch (s.condition)
                {
                    case PropertyCondition.WellMaintained: chance = 0.28f; break;
                    case PropertyCondition.Average: chance = 0.15f; break;
                    case PropertyCondition.Aged: chance = 0.12f; break;
                    case PropertyCondition.Renovated: chance = 0.08f; break;
                    default: chance = 0.05f; break;
                }
                if (s.vegetation == VegetationDensity.Heavy) chance *= 1.5f;
                if (!r.Chance(chance)) return;
            }

            float hz = 0.5f;                                   // just inside the front lot line
            float heightScale = s.condition <= PropertyCondition.WellMaintained ? r.Range(0.78f, 0.92f) : s.condition == PropertyCondition.Average ? r.Range(0.9f, 1.05f) : r.Range(1.05f, 1.3f);
            var gaps = new List<(float lo, float hi)>();
            foreach (var wk in y.walks)
                for (int i = 0; i + 1 < wk.path.Count; i++)
                {
                    Vector2 a = wk.path[i], b = wk.path[i + 1];
                    if (Mathf.Min(a.y, b.y) - 0.1f > hz || Mathf.Max(a.y, b.y) + 0.1f < hz) continue;
                    float t = Mathf.Abs(b.y - a.y) > 1e-4f ? Mathf.Clamp01((hz - a.y) / (b.y - a.y)) : 0f;
                    float x = Mathf.Lerp(a.x, b.x, t);
                    gaps.Add((x - wk.width * 0.5f - 0.35f, x + wk.width * 0.5f + 0.35f));
                }
            if (d.enabled) gaps.Add((d.x0 - 0.45f, d.x1 + 0.45f));
            gaps.Sort((p, q) => p.lo.CompareTo(q.lo));
            float cursor = 0.35f;
            var runs = new List<(float, float)>();
            foreach (var g in gaps)
            {
                if (g.lo - cursor > 0.6f) runs.Add((cursor, g.lo));
                cursor = Mathf.Max(cursor, g.hi);
            }
            if (lot.width - 0.35f - cursor > 0.6f) runs.Add((cursor, lot.width - 0.35f));
            void Modules(Vector2 from, Vector2 to, float yaw)
            {
                float len = Vector2.Distance(from, to);
                int n = Mathf.Max(1, Mathf.RoundToInt(len / 1.25f));
                for (int k = 0; k < n; k++)
                {
                    var c = Vector2.Lerp(from, to, (k + 0.5f) / n);
                    y.plants.Add(new PlantPlacement { piece = HedgePiece, pos = c, yaw = yaw, scale = heightScale * r.Range(0.96f, 1.04f), length = len / n * 1.02f });
                }
            }
            foreach (var (x0, x1) in runs) Modules(new Vector2(x0, hz), new Vector2(x1, hz), 0f);
            // return along the side lot line away from the drive, stopping short of the house front
            bool side = s.frontHedge == HedgeChoice.FrontAndSide || (s.frontHedge == HedgeChoice.Auto && r.Chance(0.45f));
            if (side)
            {
                bool left = !d.enabled || d.side == DrivewaySide.Right;
                float sx = left ? 0.45f : lot.width - 0.45f;
                float z1 = h.z - 1.2f;
                if (z1 - hz > 2.0f) Modules(new Vector2(sx, hz + 0.7f), new Vector2(sx, z1), 90f);
            }
        }

        public static string LawnFor(LawnState state, PropertyCondition c, DetRandom r, bool back)
        {
            switch (state)
            {
                case LawnState.Maintained: return "Lawn_Maintained";
                case LawnState.Worn: return "Lawn_Worn";
                case LawnState.Patchy: return "Lawn_Patchy";
                case LawnState.Overgrown: return "Lawn_Worn";
            }
            int shift = back ? 1 : 0;
            switch (c)
            {
                case PropertyCondition.Renovated: return "Lawn_Maintained";
                case PropertyCondition.WellMaintained: return back && r.Chance(0.4f) ? "Lawn_Worn" : "Lawn_Maintained";
                case PropertyCondition.Average: return r.Chance(0.55f - 0.3f * shift) ? "Lawn_Maintained" : "Lawn_Worn";
                case PropertyCondition.Aged: return r.Chance(0.3f * shift) ? "Lawn_Patchy" : "Lawn_Worn";
                default: return r.Chance(0.35f) ? "Lawn_Worn" : "Lawn_Patchy";
            }
        }

        public static float DistToPolyline(Vector2 p, List<Vector2> pts)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                Vector2 a = pts[i], b = pts[i + 1];
                Vector2 ab = b - a;
                float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
            }
            return best;
        }

        // ======================================================================= fences
        public static FencePlan PlanFences(PropertySpec s, LotPlan lot, HousePlan h, GaragePlan g, DrivewayPlan d, FrontYardPlan fy, DetRandom r)
        {
            var plan = new FencePlan();
            var cov = s.fenceCoverage;
            if (cov == FenceCoverage.None) return plan;
            FenceStyle back = s.rearFence == FenceStyle.None ? FenceStyle.ChainLink : s.rearFence;
            FenceStyle front = s.frontFence;
            if ((cov == FenceCoverage.Front || cov == FenceCoverage.FullProperty) && front == FenceStyle.None) front = FenceStyle.ChainLink;
            if (s.condition >= PropertyCondition.Aged && back == FenceStyle.ChainLink && r.Chance(0.6f)) back = FenceStyle.AgedChainLink;
            if (s.condition >= PropertyCondition.Aged && front == FenceStyle.ChainLink && r.Chance(0.6f)) front = FenceStyle.AgedChainLink;

            float xl = DetroitDims.FenceInset, xr = lot.width - DetroitDims.FenceInset;
            float zf = DetroitDims.FenceInsetFront, zr = lot.depth - DetroitDims.FenceInset;
            float gateZ = h.z + r.Range(0.8f, 1.6f);
            bool driveRight = lot.drivewaySide != DrivewaySide.Left;
            float houseL = h.x, houseR = h.x + h.width;
            float backH = back == FenceStyle.WoodPrivacy ? 1.83f : 1.22f;
            float frontH = front == FenceStyle.OldWoodPicket || front == FenceStyle.DecorativeMetal ? 1.07f : 1.22f;
            if (front == FenceStyle.WoodPrivacy) front = FenceStyle.OldWoodPicket;

            bool doBack = cov == FenceCoverage.Backyard || cov == FenceCoverage.FullProperty || cov == FenceCoverage.Side || cov == FenceCoverage.Rear;
            bool doSides = cov == FenceCoverage.Backyard || cov == FenceCoverage.FullProperty || cov == FenceCoverage.Side;
            bool doRear = cov == FenceCoverage.Backyard || cov == FenceCoverage.FullProperty || cov == FenceCoverage.Rear;
            bool doFront = cov == FenceCoverage.Front || cov == FenceCoverage.FullProperty;

            FenceRun Run(FenceStyle st, float height, string zone, params Vector2[] pts)
            {
                var run = new FenceRun { style = st, height = height, zone = zone };
                run.points.AddRange(pts);
                plan.runs.Add(run);
                return run;
            }

            // garage footprint (fence lines stop at the garage when it blocks them)
            LotRect gf = g.enabled ? g.Footprint : new LotRect(0, 0, 0, 0);
            float sideLineEndDrive = zr;
            if (g.enabled && (driveRight ? gf.xMax > xr - 0.25f : gf.xMin < xl + 0.25f)) sideLineEndDrive = gf.zMin - 0.1f;

            if (doBack && doSides)
            {
                // cross runs from the house to the side lot lines (drive gate / walk gate)
                if (driveRight)
                {
                    Run(back, backH, "side", new Vector2(houseR, gateZ), new Vector2(xr, gateZ));
                    Run(back, backH, "side", new Vector2(houseL, gateZ), new Vector2(xl, gateZ));
                }
                else
                {
                    Run(back, backH, "side", new Vector2(houseL, gateZ), new Vector2(xl, gateZ));
                    Run(back, backH, "side", new Vector2(houseR, gateZ), new Vector2(xr, gateZ));
                }
                float zrL = zr, zrR = zr;
                if (driveRight) zrR = sideLineEndDrive; else zrL = sideLineEndDrive;
                Run(back, backH, "side", new Vector2(xl, gateZ), new Vector2(xl, zrL));
                Run(back, backH, "side", new Vector2(xr, gateZ), new Vector2(xr, zrR));
            }
            if (doRear)
            {
                if (g.enabled && !g.doorFacesStreet)
                {
                    // alley garage: rear line stops at the garage sides (never across its door)
                    if (gf.xMin - xl > 0.8f) Run(back, backH, "rear", new Vector2(xl, zr), new Vector2(gf.xMin - 0.05f, zr), new Vector2(gf.xMin - 0.05f, gf.zMax - 0.3f));
                    if (xr - gf.xMax > 0.8f) Run(back, backH, "rear", new Vector2(gf.xMax + 0.05f, gf.zMax - 0.3f), new Vector2(gf.xMax + 0.05f, zr), new Vector2(xr, zr));
                }
                else
                {
                    float x0 = xl, x1 = xr;
                    if (g.enabled && gf.zMax > zr - 0.2f)
                    {
                        if (driveRight) x1 = gf.xMin - 0.05f; else x0 = gf.xMax + 0.05f;
                    }
                    var rr = Run(back, backH, "rear", new Vector2(x0, zr), new Vector2(x1, zr));
                    if (lot.alley && x1 - x0 > 3f)
                    {
                        // pedestrian gate to the alley near the garage (trash carts)
                        float gx = driveRight ? Mathf.Max(x0 + 0.8f, x1 - 1.2f) : Mathf.Min(x1 - 0.8f, x0 + 1.2f);
                        rr.gates.Add(new GatePlan { t = gx - x0, width = 0.9f, drive = false });
                    }
                }
            }
            if (doFront)
            {
                Run(front, frontH, "front", new Vector2(xl, zf), new Vector2(xr, zf));
                float zEnd = doSides ? gateZ : h.z;
                Run(front, frontH, "front", new Vector2(xl, zf), new Vector2(xl, zEnd));
                Run(front, frontH, "front", new Vector2(xr, zf), new Vector2(xr, zEnd));
            }

            // gates where runs cross the driveway lane or a walk (R-FENCE-1/2)
            foreach (var run in plan.runs)
            {
                for (int i = 0; i + 1 < run.points.Count; i++)
                {
                    Vector2 a = run.points[i], b = run.points[i + 1];
                    float segStart = 0f;
                    for (int k = 0; k < i; k++) segStart += Vector2.Distance(run.points[k], run.points[k + 1]);
                    bool horizontal = Mathf.Abs(a.y - b.y) < 0.01f;
                    if (!horizontal) continue;
                    float lo = Mathf.Min(a.x, b.x), hi = Mathf.Max(a.x, b.x);
                    float dirSign = b.x >= a.x ? 1f : -1f;
                    if (d.enabled && a.y > d.zStart && a.y < d.zEnd + 0.01f)
                    {
                        float c = d.Center;
                        if (c > lo && c < hi)
                        {
                            float gw = Mathf.Min(d.Width + 0.4f, 3.6f);
                            gw = gw <= 3.0f ? 3.0f : 3.6f;
                            run.gates.Add(new GatePlan { t = segStart + (c - a.x) * dirSign, width = gw, drive = true });
                        }
                    }
                    foreach (var wk in fy.walks)
                        for (int j = 0; j + 1 < wk.path.Count; j++)
                        {
                            Vector2 p = wk.path[j], q = wk.path[j + 1];
                            if (Mathf.Abs(p.x - q.x) > 0.01f) continue;       // only vertical walk segments cross horizontal runs
                            float z0 = Mathf.Min(p.y, q.y), z1 = Mathf.Max(p.y, q.y);
                            if (a.y >= z0 - 0.01f && a.y <= z1 + 0.01f && p.x > lo && p.x < hi)
                                run.gates.Add(new GatePlan { t = segStart + (p.x - a.x) * dirSign, width = wk.width >= 1.1f ? 1.2f : 0.9f, drive = false });
                        }
                }
            }
            // backyard access: the non-drive cross run gets a walk gate if nothing else opens the yard
            if (doBack && doSides)
            {
                bool anyGate = false;
                foreach (var run in plan.runs) if (run.zone != "front" && run.gates.Count > 0) anyGate = true;
                foreach (var run in plan.runs)
                {
                    if (run.zone != "side" || run.points.Count != 2 || Mathf.Abs(run.points[0].y - run.points[1].y) > 0.01f) continue;
                    bool isNonDrive = driveRight ? run.points[1].x < lot.width * 0.5f : run.points[1].x > lot.width * 0.5f;
                    float len = Vector2.Distance(run.points[0], run.points[1]);
                    if ((isNonDrive || !anyGate) && run.gates.Count == 0 && len >= 1.05f)
                    {
                        run.gates.Add(new GatePlan { t = len * 0.5f, width = Mathf.Min(0.9f, len - 0.15f), drive = false });
                        anyGate = true;
                    }
                }
            }
            return plan;
        }

        // ======================================================================= backyard
        public static BackyardPlan PlanBackyard(PropertySpec s, LotPlan lot, HousePlan h, GaragePlan g, DrivewayPlan d, FencePlan fences, DetRandom r)
        {
            var b = new BackyardPlan();
            b.lawn = s.backyard == BackyardPreset.Overgrown ? "Lawn_Patchy" : LawnFor(s.frontLawn, s.condition, r, true);
            float z0 = h.z + h.depth;
            float z1 = lot.depth;
            var grid = new Occupancy(lot.width, lot.depth, 0.5f);
            grid.Block(new LotRect(0, 0, lot.width, z0 + 0.8f));                  // house + front
            if (g.enabled) grid.Block(g.Footprint.Inflate(0.6f));
            if (d.enabled) { grid.Block(d.Lane.Inflate(0.3f)); if (!d.pad.IsEmpty) grid.Block(d.pad.Inflate(0.3f)); }
            foreach (var run in fences.runs)
                for (int i = 0; i + 1 < run.points.Count; i++) grid.BlockSegment(run.points[i], run.points[i + 1], 0.45f);
            if (h.rearStoop.enabled)
            {
                float sx = h.x + (h.width - h.rearStoop.u);
                grid.Block(new LotRect(sx - 1.0f, z0, sx + 1.0f, z0 + 2.2f));
            }

            var preset = s.backyard;
            // patio behind the house
            if ((preset == BackyardPreset.Average || preset == BackyardPreset.Family || preset == BackyardPreset.Clean) && r.Chance(preset == BackyardPreset.Clean ? 0.35f : 0.55f))
            {
                float px = h.rearStoop.enabled ? h.x + (h.width - h.rearStoop.u) : h.x + h.width * 0.5f;
                var pr = new LotRect(px - 1.8f, z0 + 0.05f, px + 1.8f, z0 + 3.05f);
                if (grid.IsFree(new LotRect(pr.xMin, pr.zMin + 1.2f, pr.xMax, pr.zMax)) || h.rearStoop.enabled)
                {
                    b.patio = pr;
                    b.hasPatio = true;
                    grid.Block(pr);
                }
            }

            void Place(string piece, float clearance, string mat = null, bool nearGarage = false, bool nearFence = false, bool onPatio = false)
            {
                for (int attempt = 0; attempt < 40; attempt++)
                {
                    Vector2 p;
                    if (onPatio && b.hasPatio) p = new Vector2(r.Range(b.patio.xMin + 0.5f, b.patio.xMax - 0.5f), r.Range(b.patio.zMin + 0.8f, b.patio.zMax - 0.5f));
                    else if (nearGarage && g.enabled) p = new Vector2(r.Range(g.Footprint.xMin - 1.4f, g.Footprint.xMin - 0.6f), r.Range(g.Footprint.zMin + 0.5f, g.Footprint.zMax - 0.5f));
                    else p = new Vector2(r.Range(0.6f, lot.width - 0.6f), r.Range(z0 + 1.5f, z1 - 0.8f));
                    var rect = new LotRect(p.x - clearance, p.y - clearance, p.x + clearance, p.y + clearance);
                    if (!onPatio && !grid.IsFree(rect)) continue;
                    if (!onPatio) grid.Block(rect);
                    b.props.Add(new PropPlacement { piece = piece, pos = p, yaw = r.Range(0f, 360f), material = mat });
                    return;
                }
            }

            // everyone has city carts (placed by the garage or the rear fence)
            Place("DHB_Cart_96", 0.5f, null, nearGarage: true);
            Place("DHB_Cart_96", 0.5f, "Plastic_Blue", nearGarage: true);
            switch (preset)
            {
                case BackyardPreset.Clean:
                    if (b.hasPatio) { Place("DHB_Chair_Plastic", 0.4f, onPatio: true); Place("DHB_Chair_Plastic", 0.4f, onPatio: true); }
                    break;
                case BackyardPreset.Average:
                    Place("DHB_Grill_Kettle", 0.5f, onPatio: b.hasPatio);
                    Place("DHB_Chair_Plastic", 0.4f, onPatio: b.hasPatio);
                    Place("DHB_Chair_Plastic", 0.4f, onPatio: b.hasPatio);
                    Place("DHB_HoseReel", 0.4f);
                    if (r.Chance(0.55f)) b.clothesline.Add(Vector2.zero);
                    if (r.Chance(0.3f)) Place("DHB_Garden_Raised", 1.4f);
                    break;
                case BackyardPreset.Family:
                    Place("DHB_Table_Picnic", 1.2f);
                    Place("DHB_Toy_Slide", 1.0f);
                    Place("DHB_Toy_Ball", 0.3f);
                    Place("DHB_Garden_Raised", 1.4f);
                    Place("DHB_Grill_Kettle", 0.5f, onPatio: b.hasPatio);
                    for (int i = 0; i < 3; i++) Place("DHB_Chair_Plastic", 0.4f, onPatio: b.hasPatio);
                    b.clothesline.Add(Vector2.zero);
                    break;
                case BackyardPreset.Workshop:
                    Place("DHB_Sawhorse", 0.8f, nearGarage: true);
                    Place("DHB_Sawhorse", 0.8f, nearGarage: true);
                    Place("DHB_Lumber_Pile", 1.4f);
                    Place("DHB_Tarp_Pile", 1.0f);
                    Place("DHB_ToolChest", 0.5f, nearGarage: true);
                    Place("DHB_Tire", 0.5f);
                    if (r.Chance(0.5f)) Place("DHB_Shed_Metal", 1.8f);
                    break;
                case BackyardPreset.Overgrown:
                    Place("DHB_Branch_Pile", 1.0f);
                    for (int i = 0; i < 6; i++) Place(r.Chance(0.5f) ? "DHB_Weeds_A" : "DHB_Weeds_B", 0.3f);
                    break;
                case BackyardPreset.Minimal:
                    break;
            }
            if (s.condition == PropertyCondition.Distressed)
            {
                Place("DHB_Debris_Bag", 0.4f);
                Place("DHB_Debris_Bag", 0.4f);
                Place("DHB_Tire", 0.5f);
            }
            if (s.backyard != BackyardPreset.Minimal && r.Chance(0.15f)) Place("DHB_Shed_Metal", 1.8f);

            // clothesline: two T-poles ~8 m apart, parallel to the lot
            if (b.clothesline.Count > 0)
            {
                b.clothesline.Clear();
                for (int attempt = 0; attempt < 30; attempt++)
                {
                    float x = r.Range(1.5f, lot.width - 1.5f);
                    float za = r.Range(z0 + 2.5f, z1 - 10.5f);
                    if (za < z0 + 2f) break;
                    var a1 = new Vector2(x, za);
                    var a2 = new Vector2(x, za + r.Range(6.5f, 8.5f));
                    var corridor = new LotRect(x - 0.6f, a1.y - 0.3f, x + 0.6f, a2.y + 0.3f);
                    if (!grid.IsFree(corridor)) continue;
                    grid.Block(corridor);
                    b.clothesline.Add(a1);
                    b.clothesline.Add(a2);
                    break;
                }
            }

            // backyard trees / volunteers
            float veg = s.vegetation == VegetationDensity.None ? 0f : s.vegetation == VegetationDensity.Light ? 0.5f : s.vegetation == VegetationDensity.Medium ? 1f : 1.5f;
            int trees = (preset == BackyardPreset.Overgrown ? 2 : 0) + (r.Chance(0.55f * veg) ? 1 : 0) + (preset != BackyardPreset.Minimal && preset != BackyardPreset.Clean && r.Chance(0.35f * veg) ? 1 : 0);
            for (int i = 0; i < trees; i++)
            {
                for (int attempt = 0; attempt < 30; attempt++)
                {
                    bool volunteer = preset == BackyardPreset.Overgrown || s.condition >= PropertyCondition.Weathered || r.Chance(0.3f);
                    Vector2 p = volunteer ? new Vector2(r.Chance(0.5f) ? r.Range(0.6f, 1.4f) : r.Range(lot.width - 1.4f, lot.width - 0.6f), r.Range(z0 + 3f, z1 - 1f))
                                          : new Vector2(r.Range(2f, lot.width - 2f), r.Range(z0 + 4f, z1 - 3f));
                    var rect = new LotRect(p.x - 0.6f, p.y - 0.6f, p.x + 0.6f, p.y + 0.6f);
                    if (g.enabled && g.Footprint.Inflate(1.5f).Contains(p.x, p.y)) continue;
                    if (d.enabled && (d.Lane.Inflate(1.5f).Contains(p.x, p.y) || d.pad.Inflate(1.5f).Contains(p.x, p.y))) continue;
                    if (!volunteer && !grid.IsFree(rect)) continue;
                    b.plants.Add(new PlantPlacement { piece = volunteer ? "DHB_Tree_Volunteer" : "DHB_Tree_Street_Maple", pos = p, yaw = r.Range(0, 360), scale = volunteer ? r.Range(0.8f, 1.1f) : r.Range(0.7f, 0.9f) });
                    break;
                }
            }
            // weeds along fence lines for tired yards
            if (s.condition >= PropertyCondition.Aged || preset == BackyardPreset.Overgrown)
            {
                int n = preset == BackyardPreset.Overgrown ? 26 : s.condition >= PropertyCondition.Weathered ? 16 : 8;
                foreach (var run in fences.runs)
                {
                    if (run.zone == "front") continue;
                    for (int i = 0; i + 1 < run.points.Count; i++)
                    {
                        Vector2 a = run.points[i], c = run.points[i + 1];
                        float len = Vector2.Distance(a, c);
                        int k = Mathf.Max(1, Mathf.RoundToInt(n * len / 30f));
                        for (int j = 0; j < k; j++)
                        {
                            Vector2 p = Vector2.Lerp(a, c, r.Value);
                            if (d.enabled && d.Lane.Inflate(0.2f).Contains(p.x, p.y)) continue;
                            b.plants.Add(new PlantPlacement { piece = r.Chance(0.55f) ? "DHB_Weeds_A" : (r.Chance(0.5f) ? "DHB_Weeds_B" : "DHB_Grass_Clump_B"), pos = p + new Vector2(r.Range(-0.2f, 0.2f), r.Range(-0.2f, 0.2f)), yaw = r.Range(0, 360), scale = r.Range(0.8f, 1.3f) });
                        }
                    }
                }
            }
            return b;
        }

        // ======================================================================= edge grass
        /// <summary>
        /// Grass tufts where lawns get scruffy: along foundations, fences, walk/drive edges and both
        /// sides of the public sidewalk; scattered clumps in worn lawns. Density follows condition.
        /// </summary>
        public static List<PlantPlacement> PlanEdgeGrass(PropertySpec s, PropertyPlan p, DetRandom r, bool front)
        {
            var list = new List<PlantPlacement>();
            var h = p.house;
            var lot = p.lot;
            var d = p.driveway;
            float perMeter = s.condition switch
            {
                PropertyCondition.Renovated => 0.12f,
                PropertyCondition.WellMaintained => 0.3f,
                PropertyCondition.Average => 0.65f,
                PropertyCondition.Aged => 1.0f,
                PropertyCondition.Weathered => 1.6f,
                _ => 2.2f,
            };
            perMeter *= s.vegetation switch { VegetationDensity.None => 0.25f, VegetationDensity.Light => 0.6f, VegetationDensity.Heavy => 1.4f, _ => 1f };
            if (!front && s.backyard == BackyardPreset.Overgrown) perMeter *= 1.8f;
            float split = h.z + h.depth * 0.5f;
            bool weedy = s.condition >= PropertyCondition.Weathered || (!front && s.backyard == BackyardPreset.Overgrown);

            // hard surfaces and footprints where no tuft may land
            var blocked = new List<LotRect> { h.Footprint.Inflate(0.05f) };
            if (h.porch.enabled) blocked.Add(new LotRect(h.x + h.porch.x0 - 0.05f, h.z - h.porch.depth - 0.05f, h.x + h.porch.x1 + 0.05f, h.z));
            if (p.garage.enabled) blocked.Add(p.garage.Footprint.Inflate(0.05f));
            if (d.enabled)
            {
                blocked.Add(d.Lane.Inflate(0.03f));
                if (!d.pad.IsEmpty) blocked.Add(d.pad.Inflate(0.03f));
                if (lot.rightOfWay) blocked.Add(new LotRect(d.x0 - 0.7f, lot.CurbZ, d.x1 + 0.7f, -lot.sidewalkWidth));   // drive apron
            }
            if (lot.rightOfWay) blocked.Add(new LotRect(0f, -lot.sidewalkWidth, lot.width, 0f));
            if (p.backyard.hasPatio) blocked.Add(p.backyard.patio.Inflate(0.03f));
            foreach (var wk in p.frontYard.walks)
                for (int i = 0; i + 1 < wk.path.Count; i++)
                    blocked.Add(new LotRect(wk.path[i].x, wk.path[i].y, wk.path[i + 1].x, wk.path[i + 1].y).Inflate(wk.width * 0.5f + 0.03f));
            foreach (var st in new[] { h.frontStoop, h.sideStoop, h.rearStoop })
            {
                if (!st.enabled) continue;
                Vector3 c = h.FacadePoint(st.facade, st.u, 0f);
                float reach = st.depth + st.run + 0.2f;
                blocked.Add(new LotRect(c.x - st.width * 0.5f - st.run - 0.2f, c.z - reach, c.x + st.width * 0.5f + st.run + 0.2f, c.z + reach));
            }
            foreach (var b in p.frontYard.beds) blocked.Add(b);

            bool Free(Vector2 q)
            {
                if (front ? q.y > split : q.y < split) return false;
                if (q.x < 0.05f || q.x > lot.width - 0.05f || q.y > lot.depth - 0.05f) return false;
                if (q.y < 0f && (!lot.rightOfWay || q.y < lot.CurbZ + 0.08f)) return false;
                foreach (var b in blocked) if (b.Contains(q.x, q.y)) return false;
                return true;
            }
            void Line(Vector2 a, Vector2 b, float offset)
            {
                float len = Vector2.Distance(a, b);
                if (len < 0.2f) return;
                Vector2 dir = (b - a) / len;
                Vector2 nrm = new Vector2(-dir.y, dir.x);
                int n = Mathf.RoundToInt(len * perMeter * r.Range(0.7f, 1.3f));
                for (int i = 0; i < n; i++)
                {
                    float side = offset == 0f ? (r.Chance(0.5f) ? 1f : -1f) : 1f;
                    Vector2 q = a + dir * r.Range(0f, len) + nrm * (Mathf.Abs(offset) + r.Range(0.02f, 0.18f)) * side * Mathf.Sign(offset == 0f ? 1f : offset);
                    if (!Free(q)) continue;
                    string piece = weedy && r.Chance(0.4f) ? (r.Chance(0.6f) ? "DHB_Weeds_A" : "DHB_Weeds_B") : (r.Chance(0.6f) ? "DHB_Grass_Clump_A" : "DHB_Grass_Clump_B");
                    float sc = weedy ? r.Range(0.7f, 1.25f) : r.Range(0.45f, 0.85f);   // tidy lawns only get short edge tufts
                    list.Add(new PlantPlacement { piece = piece, pos = q, yaw = r.Range(0f, 360f), scale = sc });
                }
            }
            var fp = h.Footprint;
            // foundation (outside the walls)
            Line(new Vector2(fp.xMin, fp.zMin), new Vector2(fp.xMax, fp.zMin), -0.08f);
            Line(new Vector2(fp.xMax, fp.zMin), new Vector2(fp.xMax, fp.zMax), -0.08f);
            Line(new Vector2(fp.xMax, fp.zMax), new Vector2(fp.xMin, fp.zMax), -0.08f);
            Line(new Vector2(fp.xMin, fp.zMax), new Vector2(fp.xMin, fp.zMin), -0.08f);
            if (h.porch.enabled)
                Line(new Vector2(h.x + h.porch.x0, h.z - h.porch.depth), new Vector2(h.x + h.porch.x1, h.z - h.porch.depth), -0.1f);
            // fences (both sides)
            foreach (var run in p.fences.runs)
                for (int i = 0; i + 1 < run.points.Count; i++) Line(run.points[i], run.points[i + 1], 0f);
            // sidewalk edges (lot side and tree-lawn side), curb back edge
            if (lot.rightOfWay)
            {
                // Line() offsets toward the left normal of a->b: pick directions so that side is grass
                Line(new Vector2(0f, 0f), new Vector2(lot.width, 0f), 0.03f);
                Line(new Vector2(lot.width, -lot.sidewalkWidth), new Vector2(0f, -lot.sidewalkWidth), 0.03f);
                Line(new Vector2(0f, lot.CurbZ + 0.05f), new Vector2(lot.width, lot.CurbZ + 0.05f), 0.02f);
            }
            // walk and driveway edges
            foreach (var wk in p.frontYard.walks)
                for (int i = 0; i + 1 < wk.path.Count; i++)
                {
                    Vector2 a = wk.path[i], b = wk.path[i + 1];
                    Vector2 n2 = new Vector2(-(b - a).normalized.y, (b - a).normalized.x) * (wk.width * 0.5f);
                    Line(a + n2, b + n2, 0.02f);
                    Line(b - n2, a - n2, 0.02f);
                }
            if (d.enabled)
            {
                Line(new Vector2(d.x0, d.zStart), new Vector2(d.x0, d.zEnd), 0.03f);
                Line(new Vector2(d.x1, d.zEnd), new Vector2(d.x1, d.zStart), 0.03f);
            }
            // scattered clumps in tired lawns
            string lawn = front ? p.frontYard.lawn : p.backyard.lawn;
            int scatter = lawn == "Lawn_Maintained" ? 0 : lawn == "Lawn_Worn" ? 6 : 16;
            if (!front && s.backyard == BackyardPreset.Overgrown) scatter += 60;
            for (int i = 0; i < scatter; i++)
            {
                var q = new Vector2(r.Range(0.3f, lot.width - 0.3f), front ? r.Range(lot.rightOfWay ? lot.CurbZ + 0.3f : 0.3f, split) : r.Range(split, lot.depth - 0.3f));
                if (!Free(q)) continue;
                string piece = weedy && r.Chance(0.5f) ? "DHB_Weeds_A" : "DHB_Grass_Clump_B";
                list.Add(new PlantPlacement { piece = piece, pos = q, yaw = r.Range(0f, 360f), scale = r.Range(0.8f, 1.4f) });
            }
            if (list.Count > 360) list.RemoveRange(360, list.Count - 360);
            return list;
        }

        /// <summary>Coarse occupancy grid over the lot for prop placement.</summary>
        public class Occupancy
        {
            readonly bool[,] _cells;
            readonly float _cell;
            readonly int _nx, _nz;
            public Occupancy(float w, float d, float cell)
            {
                _cell = cell;
                _nx = Mathf.Max(1, Mathf.CeilToInt(w / cell));
                _nz = Mathf.Max(1, Mathf.CeilToInt(d / cell));
                _cells = new bool[_nx, _nz];
            }
            void Range(LotRect r, out int i0, out int i1, out int j0, out int j1)
            {
                i0 = Mathf.Clamp(Mathf.FloorToInt(r.xMin / _cell), 0, _nx - 1);
                i1 = Mathf.Clamp(Mathf.FloorToInt(r.xMax / _cell), 0, _nx - 1);
                j0 = Mathf.Clamp(Mathf.FloorToInt(r.zMin / _cell), 0, _nz - 1);
                j1 = Mathf.Clamp(Mathf.FloorToInt(r.zMax / _cell), 0, _nz - 1);
            }
            public void Block(LotRect r)
            {
                Range(r, out int i0, out int i1, out int j0, out int j1);
                for (int i = i0; i <= i1; i++) for (int j = j0; j <= j1; j++) _cells[i, j] = true;
            }
            public void BlockSegment(Vector2 a, Vector2 b, float halfWidth)
            {
                float len = Vector2.Distance(a, b);
                int n = Mathf.Max(1, Mathf.CeilToInt(len / (_cell * 0.5f)));
                for (int k = 0; k <= n; k++)
                {
                    var p = Vector2.Lerp(a, b, k / (float)n);
                    Block(new LotRect(p.x - halfWidth, p.y - halfWidth, p.x + halfWidth, p.y + halfWidth));
                }
            }
            public bool IsFree(LotRect r)
            {
                if (r.xMin < 0 || r.zMin < 0 || r.xMax > _nx * _cell || r.zMax > _nz * _cell) return false;
                Range(r, out int i0, out int i1, out int j0, out int j1);
                for (int i = i0; i <= i1; i++) for (int j = j0; j <= j1; j++) if (_cells[i, j]) return false;
                return true;
            }
        }
    }
}
