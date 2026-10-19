using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    /// <summary>
    /// Checks the compatibility rules of docs/ARCHITECTURE_RULES.md §5. Every issue that has a
    /// place on the lot carries its lot-space location so the editor can frame it.
    /// </summary>
    public static class PropertyValidator
    {
        public static void Validate(PropertyPlan p, KitCatalog kit, List<ValidationIssue> issues)
        {
            var h = p.house;
            var lot = p.lot;
            ValidationIssue Add(IssueSeverity s, string rule, string msg)
            {
                var i = new ValidationIssue(s, rule, msg);
                issues.Add(i);
                return i;
            }
            Vector3 HouseCenter(float y) => new Vector3(h.x + h.width * 0.5f, y, h.z + h.depth * 0.5f);
            float houseRadius = Mathf.Max(h.width, h.depth) * 0.75f;

            // ---- openings (head lines per floor; landing doors and attic windows have their own heights)
            foreach (var o in h.openings)
            {
                var at = h.FacadePoint(o.facade, o.u, o.sill + o.height * 0.5f);
                bool onFloor = o.kind != OpeningKind.Basement && (o.level == 0 || o.level == 1) && o.InMainWall;
                float head = (o.level == 1 ? h.floor2 : h.ffl) + DetroitDims.HeadLine;
                if (onFloor && Mathf.Abs(o.sill + o.height - head) > 0.011f)
                    Add(IssueSeverity.Error, "R-OPEN-1", $"{o.family} on {o.facade} has its head at {o.sill + o.height:F2} m, head line is {head:F2} m.").At(at, 2.5f);
                float L = h.FacadeLength(o.facade);
                if (o.level != 2 && (o.U0 < DetroitDims.CornerMin - 1e-3f || o.U1 > L - DetroitDims.CornerMin + 1e-3f))
                    Add(IssueSeverity.Error, "R-OPEN-2", $"{o.family} on {o.facade} is closer than {DetroitDims.CornerMin} m to a corner.").At(at, 2.5f);
                if (kit != null && !string.IsNullOrEmpty(o.piece) && !kit.Has(o.piece))
                    Add(IssueSeverity.Warning, "KIT", $"Missing kit piece {o.piece}.").At(at, 2.5f);
            }
            for (int i = 0; i < h.openings.Count; i++)
                for (int j = i + 1; j < h.openings.Count; j++)
                {
                    var a = h.openings[i];
                    var b = h.openings[j];
                    if (a.facade != b.facade) continue;
                    bool vert = a.sill < b.sill + b.height && b.sill < a.sill + a.height;
                    float gap = Mathf.Max(a.U0, b.U0) - Mathf.Min(a.U1, b.U1);
                    if (vert && gap < DetroitDims.PierMin - 1e-3f)
                        Add(IssueSeverity.Error, "R-OPEN-2", $"Pier between {a.family} and {b.family} on {a.facade} is {Mathf.Max(0, gap):F2} m (< {DetroitDims.PierMin}).")
                            .At(h.FacadePoint(a.facade, (a.u + b.u) * 0.5f, a.sill + a.height * 0.5f), 3f);
                }
            // per floor, in the front wall itself (attic / dormer windows are sized to their gable or dormer)
            for (int level = 0; level <= 1; level++)
            {
                var bedFams = new HashSet<string>();
                foreach (var o in h.openings)
                    if (o.facade == Facade.Front && o.room == "bed" && o.level == level && o.InMainWall) bedFams.Add(o.family);
                if (bedFams.Count > 1)
                    Add(IssueSeverity.Warning, "R-OPEN-3", "Front bedroom windows use more than one window family" + (level == 1 ? " on the second floor." : "."))
                        .At(h.FacadePoint(Facade.Front, h.width * 0.5f, level == 1 ? h.floor2 + 1.5f : 1.5f), houseRadius);
            }

            // ---- stoop (porch houses: the porch is designed around its openings)
            var st = h.frontStoop;
            if (st.enabled && !h.porch.enabled)
            {
                var stoopAt = h.FacadePoint(Facade.Front, st.u, 0.6f) + Vector3.back * st.depth * 0.5f;
                foreach (var o in h.openings)
                {
                    if (o.facade != Facade.Front || o.kind == OpeningKind.Door) continue;
                    bool overlapsPlan = st.u + st.width * 0.5f + 0.15f > o.U0 && st.u - st.width * 0.5f - 0.15f < o.U1;
                    float railTop = h.ffl - DetroitDims.StoopDrop + 0.9f;
                    if (overlapsPlan && o.kind == OpeningKind.Window && railTop > o.sill) Add(IssueSeverity.Error, "R-PORCH-1", $"Front stoop overlaps the {o.family} window.").At(stoopAt, 3f);
                    if (overlapsPlan && o.kind == OpeningKind.Basement) Add(IssueSeverity.Error, "R-OPEN-4", "Basement window under the front stoop.").At(stoopAt, 3f);
                }
                if (kit != null && !kit.Has(st.piece)) Add(IssueSeverity.Warning, "KIT", $"Missing stoop piece {st.piece}.").At(stoopAt, 3f);
            }

            // ---- roof / chimney
            if (h.roof.type == "hip" && Mathf.Abs(h.width - h.depth) < 0.39f)
                Add(IssueSeverity.Warning, "R-ROOF-1", "Near-square hip should be a pyramid.").At(HouseCenter(RanchPlanner.RidgeHeight(h)), houseRadius);
            if (h.chimney != "none")
            {
                float roofTop = RanchPlanner.RidgeHeight(h);
                if (h.chimney == "interior" && h.chimneyPos.y < roofTop + 0.55f)
                    Add(IssueSeverity.Warning, "R-CHIM-3", "Interior chimney top is less than 0.6 m above the ridge.")
                        .At(new Vector3(h.x + h.chimneyPos.x, h.chimneyPos.y, h.z + h.chimneyPos.z), 3f);
            }

            // ---- site
            float cover = h.width * h.depth + (p.garage.enabled ? p.garage.width * p.garage.depth : 0f);
            if (cover > 0.4f * lot.width * lot.depth)
                Add(IssueSeverity.Warning, "R-SITE-1", $"Lot coverage {100f * cover / (lot.width * lot.depth):F0}% exceeds 40% (R1).")
                    .At(new Vector3(lot.width * 0.5f, 0f, lot.depth * 0.5f), lot.depth * 0.6f);
            if (h.x < 0.9f || lot.width - (h.x + h.width) < 0.9f)
                Add(IssueSeverity.Warning, "R-SITE-2", "Side setback under 0.9 m.").At(new Vector3(h.x < 0.9f ? h.x : h.x + h.width, 1f, h.z + h.depth * 0.5f), 4f);
            var g = p.garage;
            var d = p.driveway;
            if (g.enabled)
            {
                var gf = g.Footprint;
                var gAt = new Vector3(gf.Center.x, 1.2f, gf.Center.y);
                float gapToHouse = Mathf.Max(gf.zMin - (h.z + h.depth), h.z - gf.zMax);
                if (gapToHouse < DetroitDims.GarageMinFromHouse - 1e-3f) Add(IssueSeverity.Error, "R-SITE-5", $"Garage is {gapToHouse:F2} m from the house (min 3.05 m).").At(gAt, 6f);
                if (gf.xMin < 0.25f || gf.xMax > lot.width - 0.25f || gf.zMax > lot.depth - 0.25f) Add(IssueSeverity.Error, "R-SITE-5", "Garage is outside the lot setbacks.").At(gAt, 6f);
                if (g.doorFacesStreet)
                {
                    var doorAt = new Vector3(g.x, 1.2f, g.z);
                    if (!d.enabled) Add(IssueSeverity.Error, "R-SITE-3", "Street-facing garage door without a driveway.").At(doorAt, 5f);
                    else if (g.x - g.width * 0.5f > d.x1 || g.x + g.width * 0.5f < d.x0 || Mathf.Abs(d.zEnd - g.z) > 0.05f)
                        Add(IssueSeverity.Error, "R-SITE-3", "Driveway does not reach the garage door.").At(doorAt, 5f);
                }
                if (kit != null && !kit.Has(g.piece)) Add(IssueSeverity.Warning, "KIT", $"Missing garage piece {g.piece}.").At(gAt, 6f);
            }
            if (d.enabled)
            {
                var foot = h.Footprint;
                var lane = d.Lane;
                var laneAt = new Vector3(lane.Center.x, 0f, Mathf.Clamp(foot.Center.y, lane.zMin, lane.zMax));
                if (lane.Overlaps(foot, -0.001f)) Add(IssueSeverity.Error, "R-SITE-4", "Driveway crosses the house footprint.").At(laneAt, 5f);
                float clear = d.side == DrivewaySide.Right ? d.x0 - foot.xMax : foot.xMin - d.x1;
                if (clear < 0.3f - 1e-3f) Add(IssueSeverity.Warning, "R-SITE-4", $"Driveway is {clear:F2} m from the house (min 0.30).").At(laneAt, 5f);
            }

            // ---- fences
            foreach (var run in p.fences.runs)
            {
                foreach (var gt in run.gates)
                    if (gt.drive && !d.enabled) Add(IssueSeverity.Error, "R-FENCE-2", "Driveway gate without a driveway.").At(PointAlong(run.points, gt.t, 1f), 4f);
                for (int i = 0; i + 1 < run.points.Count; i++)
                {
                    Vector2 a = run.points[i], b = run.points[i + 1];
                    var mid = new Vector3((a.x + b.x) * 0.5f, 1f, (a.y + b.y) * 0.5f);
                    var seg = new LotRect(a.x, a.y, b.x, b.y).Inflate(0.02f);
                    if (seg.Overlaps(h.Footprint, -0.05f)) Add(IssueSeverity.Error, "R-FENCE-4", "Fence crosses the house.").At(mid, 5f);
                    if (g.enabled && seg.Overlaps(g.Footprint, -0.05f)) Add(IssueSeverity.Error, "R-FENCE-4", "Fence crosses the garage.").At(mid, 5f);
                }
            }
            // every crossing of the drive lane must be a gate
            if (d.enabled)
                foreach (var run in p.fences.runs)
                    for (int i = 0; i + 1 < run.points.Count; i++)
                    {
                        Vector2 a = run.points[i], b = run.points[i + 1];
                        if (Mathf.Abs(a.y - b.y) > 0.01f || a.y <= d.zStart || a.y >= d.zEnd) continue;
                        float lo = Mathf.Min(a.x, b.x), hi = Mathf.Max(a.x, b.x);
                        if (hi < d.x0 || lo > d.x1) continue;
                        bool gated = false;
                        foreach (var gt in run.gates) if (gt.drive) gated = true;
                        if (!gated) Add(IssueSeverity.Error, "R-FENCE-1", "A fence crosses the driveway without a gate.").At(new Vector3(d.Center, 1f, a.y), 4f);
                    }
        }

        /// <summary>Lot-space point at arc length t along a fence polyline.</summary>
        public static Vector3 PointAlong(List<Vector2> pts, float t, float y)
        {
            if (pts == null || pts.Count == 0) return Vector3.zero;
            float along = 0f;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                float len = Vector2.Distance(pts[i], pts[i + 1]);
                if (t <= along + len || i + 2 == pts.Count)
                {
                    var q = Vector2.Lerp(pts[i], pts[i + 1], len > 1e-5f ? Mathf.Clamp01((t - along) / len) : 0f);
                    return new Vector3(q.x, y, q.y);
                }
                along += len;
            }
            return new Vector3(pts[0].x, y, pts[0].y);
        }
    }
}
