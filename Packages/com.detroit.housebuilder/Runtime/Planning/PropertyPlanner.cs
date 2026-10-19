using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    /// <summary>
    /// Runs the planners in dependency order. Each section uses only its own seed stream, and a
    /// locked section reuses its previously stored plan, so the rest of the property plans around it.
    /// </summary>
    public static class PropertyPlanner
    {
        public static PropertyPlan Plan(PropertySpec spec, SeedSet seeds, SectionLocks locks, PropertyPlan previous,
                                        KitCatalog kit, MaterialLibrary lib, RanchArchetype archetype, List<ValidationIssue> issues)
        {
            var prev = previous != null && previous.valid ? previous : null;
            var plan = new PropertyPlan();
            var lot = plan.lot;
            lot.width = Mathf.Max(6f, spec.lotWidth);
            lot.depth = Mathf.Max(15f, spec.lotDepth);
            lot.treeLawn = Mathf.Clamp(spec.treeLawnWidth, 0.6f, 6f);
            lot.rightOfWay = spec.includePublicRightOfWay;
            lot.alley = spec.hasAlley;
            lot.drivewaySide = spec.drivewaySide;
            var arch = archetype != null ? archetype : RanchArchetype.Default;

            // a side drive needs room for itself next to a minimum house; narrower lots go without
            // (Detroit's 30-35 ft lots mostly park on the street or reach the garage from the alley)
            if (lot.drivewaySide != DrivewaySide.None && !(locks.driveway && prev != null) && !(locks.house && prev != null))
            {
                float side = spec.sideSetback > 0f ? spec.sideSetback : arch.sideSetback;
                float need = side + RanchPlanner.MinHouseWidth + RanchPlanner.DriveWidthFor(spec) + arch.driveClearanceToHouse + arch.driveEdgeToLotLine;
                if (lot.width < need - 1e-3f)
                {
                    issues.Add(new ValidationIssue(IssueSeverity.Info, "R-SITE-7",
                        $"A {lot.width / 0.3048f:F0} ft lot has no room for a side drive beside a house ({Mathf.CeilToInt(need / 0.3048f)} ft needed), so the driveway was left out" +
                        (spec.garage != GarageType.None ? (lot.alley ? " and the garage opens to the alley." : ".") : "."))
                        .At(new Vector3(lot.width * 0.5f, 0f, 2f), lot.width));
                    lot.drivewaySide = DrivewaySide.None;
                }
            }

            // house type / style, from its own stream so it never shifts the house's other choices
            bool ranch;
            StoryStyle style = StoryStyle.Auto;
            if (locks.house && prev != null)
            {
                ranch = prev.house.IsRanch;
                if (!ranch) System.Enum.TryParse(prev.house.style, out style);
            }
            else ranch = StoryHousePlanner.Resolve(spec, lot, arch, new DetRandom(DetRandom.Hash(seeds.House, "style")), out style);

            // materials
            plan.palette = locks.materials && prev != null ? prev.palette.Clone() : MaterialPlanner.Plan(spec, arch, new DetRandom(seeds.Material), lib, !ranch);

            // house
            if (locks.house && prev != null)
            {
                plan.house = prev.house;
                if (plan.house.x + plan.house.width > lot.width || plan.house.z + plan.house.depth > lot.depth)
                    issues.Add(new ValidationIssue(IssueSeverity.Error, "LOCK", "The locked house no longer fits this lot. Unlock House or restore the lot size.")
                        .At(new Vector3(plan.house.x + plan.house.width * 0.5f, 1.5f, plan.house.z + plan.house.depth * 0.5f), Mathf.Max(plan.house.width, plan.house.depth)));
            }
            else
            {
                float garageNeed = spec.garage == GarageType.None ? 9.1f : (spec.garage == GarageType.TwoCar ? 6.6f : 6.0f) + DetroitDims.GarageMinFromHouse + 0.9f;
                var ctx = new RanchPlanner.Context
                {
                    spec = spec, lot = lot, archetype = arch, rng = new DetRandom(seeds.House),
                    keepRoof = locks.roof && prev != null ? prev.house.roof : null, kit = kit, garageDepthNeeded = garageNeed,
                };
                plan.house = ranch ? RanchPlanner.Plan(ctx) : StoryHousePlanner.Plan(ctx, style);
                issues.AddRange(ctx.issues);
            }

            // garage
            plan.garage = locks.garage && prev != null ? prev.garage : SitePlanners.PlanGarage(spec, lot, plan.house, new DetRandom(seeds.Garage));
            if (spec.garage != GarageType.None && !plan.garage.enabled)
                issues.Add(new ValidationIssue(IssueSeverity.Info, "R-SITE-3", "No garage: without a driveway or an alley there is no way to reach one."));
            else if (plan.garage.enabled && !plan.garage.doorFacesStreet && spec.garageAccess == GarageAccess.Driveway)
                issues.Add(new ValidationIssue(IssueSeverity.Info, "R-SITE-3", "The garage opens to the alley because the lot has no driveway."));
            // driveway
            plan.driveway = locks.driveway && prev != null ? prev.driveway : SitePlanners.PlanDriveway(spec, lot, plan.house, plan.garage, new DetRandom(seeds.Driveway));
            if (locks.driveway && prev != null) lot.drivewaySide = plan.driveway.enabled ? plan.driveway.side : DrivewaySide.None;
            // front yard (walks first: fences need them for gates)
            plan.frontYard = locks.frontYard && prev != null ? prev.frontYard : SitePlanners.PlanFrontYard(spec, lot, plan.house, plan.driveway, new DetRandom(seeds.Yard), kit);
            // fences
            plan.fences = locks.fence && prev != null ? prev.fences : SitePlanners.PlanFences(spec, lot, plan.house, plan.garage, plan.driveway, plan.frontYard, new DetRandom(seeds.Fence));
            // backyard
            plan.backyard = locks.backyard && prev != null ? prev.backyard : SitePlanners.PlanBackyard(spec, lot, plan.house, plan.garage, plan.driveway, plan.fences, new DetRandom(seeds.Clutter));
            // edge grass depends on walks, fences and flatwork, so it is planned last (only for unlocked yards)
            if (!(locks.frontYard && prev != null)) plan.frontYard.edge = SitePlanners.PlanEdgeGrass(spec, plan, new DetRandom(DetRandom.Hash(seeds.Vegetation, "edge-front")), true);
            if (!(locks.backyard && prev != null)) plan.backyard.edge = SitePlanners.PlanEdgeGrass(spec, plan, new DetRandom(DetRandom.Hash(seeds.Vegetation, "edge-back")), false);

            plan.valid = true;
            PropertyValidator.Validate(plan, kit, issues);
            return plan;
        }
    }
}
