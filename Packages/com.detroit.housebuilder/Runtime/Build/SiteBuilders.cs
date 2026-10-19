using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    /// <summary>Builds the lot: driveway, public right-of-way, yards, vegetation, props, fences, garage.</summary>
    public static class SiteBuilders
    {
        const float Top = DetroitDims.FlatTop;

        static Dictionary<string, MaterialPick> Ov(string slot, string id, int variant = 0) =>
            new Dictionary<string, MaterialPick> { { slot, new MaterialPick(id, variant) } };

        /// <summary>Fit N equal tiles along a run: returns count and per-tile scale factor.</summary>
        static int Fit(float length, float nominal, float minScale, float maxScale, out float scale)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(length / nominal));
            scale = length / (n * nominal);
            while (scale > maxScale) { n++; scale = length / (n * nominal); }
            while (scale < minScale && n > 1) { n--; scale = length / (n * nominal); }
            return n;
        }

        // ======================================================================= driveway
        public static void BuildDriveway(Transform root, PropertyPlan p, KitSpawner kit, DetRandom r)
        {
            var d = p.driveway;
            if (!d.enabled) return;
            string piece = d.material == "Asphalt" ? "DHB_Drive_Asphalt_300" : d.material == "TwoStrip" ? "DHB_Drive_Ribbon_300" : "DHB_Drive_Panel_300";
            Dictionary<string, MaterialPick> ov = d.material == "Asphalt" ? Ov("R_Drive", "Asphalt_Drive") : null;
            float nominalW = d.material == "TwoStrip" ? 2.1f : DetroitDims.DrivePanel;
            float laneEnd = d.pad.IsEmpty ? d.zEnd : Mathf.Min(d.zEnd, d.pad.zMin);
            float len = laneEnd - d.zStart;
            if (len > 0.3f)
            {
                int n = Fit(len, DetroitDims.DrivePanel, 0.75f, 1.2f, out float sz);
                float step = len / n;
                float sx = d.Width / nominalW;
                for (int i = 0; i < n; i++)
                {
                    var ovr = ov;
                    if (d.material == "Concrete" && ov == null && r.Chance(0.18f)) ovr = PanelVariant(p, r);
                    kit.Spawn(piece, root, new Vector3(d.Center, Top, d.zStart + step * (i + 0.5f)), Quaternion.identity, new Vector3(sx, 1f, sz), ovr, $"Drive_{i:00}", false);
                }
            }
            if (!d.pad.IsEmpty)
            {
                string padPiece = d.material == "Asphalt" ? "DHB_Drive_Asphalt_300" : "DHB_Drive_Panel_300";
                int nx = Fit(d.pad.Width, DetroitDims.DrivePanel, 0.7f, 1.2f, out float sx);
                int nz = Fit(d.pad.Depth, DetroitDims.DrivePanel, 0.7f, 1.2f, out float sz);
                for (int i = 0; i < nx; i++)
                    for (int j = 0; j < nz; j++)
                    {
                        float x = d.pad.xMin + d.pad.Width * (i + 0.5f) / nx;
                        float z = d.pad.zMin + d.pad.Depth * (j + 0.5f) / nz;
                        kit.Spawn(padPiece, root, new Vector3(x, Top, z), Quaternion.identity, new Vector3(sx, 1f, sz), ov, $"Pad_{i}{j}", false);
                    }
            }
            if (len > 0.05f)
                SlabCollider(root, kit, "DriveCollider", new Vector3(d.Center, Top - 0.05f, (d.zStart + laneEnd) * 0.5f), new Vector3(d.Width, 0.1f, len));
            if (!d.pad.IsEmpty)
                SlabCollider(root, kit, "PadCollider", new Vector3(d.pad.xMin + d.pad.Width * 0.5f, Top - 0.05f, d.pad.zMin + d.pad.Depth * 0.5f),
                             new Vector3(d.pad.Width, 0.1f, d.pad.Depth));
        }

        /// <summary>
        /// A walkable slab collider on its own child object: section roots stay component-free, so
        /// clearing a section is a plain (undoable) child destroy.
        /// </summary>
        static void SlabCollider(Transform root, KitSpawner kit, string name, Vector3 center, Vector3 size)
        {
            if (!kit.Colliders) return;
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var bc = go.AddComponent<BoxCollider>();
            bc.center = center;
            bc.size = size;
            go.isStatic = true;
        }

        static Dictionary<string, MaterialPick> PanelVariant(PropertyPlan p, DetRandom r)
        {
            var baseId = p.palette.Get("R_Drive")?.id ?? "Concrete_Aged";
            string alt = baseId == "Concrete_New" ? "Concrete_Aged" : (r.Chance(0.5f) ? "Concrete_Patched" : "Concrete_Cracked");
            return Ov("R_Drive", alt, r.Range(0, 2));
        }

        // ======================================================================= public right-of-way
        public static void BuildSidewalk(Transform root, PropertyPlan p, KitSpawner kit, PropertyCondition cond, DetRandom r)
        {
            var lot = p.lot;
            if (!lot.rightOfWay) return;
            float W = lot.width;
            float sw = lot.sidewalkWidth;
            float curbZ = lot.CurbZ;
            var d = p.driveway;
            // sidewalk slabs (joints every ~1.5 m)
            int n = Fit(W, DetroitDims.SidewalkSlab, 0.8f, 1.25f, out float sx);
            float step = W / n;
            float sz = sw / DetroitDims.SidewalkWidth;
            float crackChance = cond <= PropertyCondition.WellMaintained ? 0.05f : cond == PropertyCondition.Average ? 0.18f : cond == PropertyCondition.Aged ? 0.3f : 0.45f;
            for (int i = 0; i < n; i++)
            {
                Dictionary<string, MaterialPick> ov = null;
                float roll = r.Value;
                if (roll < crackChance) ov = Ov("R_Walk", r.Chance(0.7f) ? "Concrete_Cracked" : "Concrete_Patched", r.Range(0, 2));
                else if (roll < crackChance + 0.12f) ov = Ov("R_Walk", "Concrete_New", r.Range(0, 3));   // replaced slab
                float tilt = cond >= PropertyCondition.Weathered && r.Chance(0.12f) ? r.Range(-1.2f, 1.2f) : 0f;
                kit.Spawn("DHB_Walk_Public_150", root, new Vector3(step * (i + 0.5f), Top, -sw * 0.5f), Quaternion.Euler(tilt, 0f, 0f), new Vector3(sx, 1f, sz), ov, $"Sidewalk_{i:00}", false);
            }
            // tree lawn grass (split around the drive apron)
            var mb = new MeshBuilder();
            float tz0 = curbZ, tz1 = -sw;
            float cut0 = W, cut1 = W;
            if (d.enabled)
            {
                cut0 = d.x0 - 0.6f;
                cut1 = d.x1 + 0.6f;
            }
            void GrassRect(float x0, float x1, float z0, float z1)
            {
                if (x1 - x0 < 0.05f) return;
                mb.Quad(new Vector3(x0, 0f, z0), new Vector3(x1, 0f, z0), new Vector3(x1, 0f, z1), new Vector3(x0, 0f, z1), "R_TreeLawn", Vector3.up);
            }
            if (d.enabled)
            {
                GrassRect(0f, Mathf.Max(0f, cut0), tz0, tz1);
                GrassRect(Mathf.Min(W, cut1), W, tz0, tz1);
                // the apron is a trapezoid; fill the wedges beside it
                mb.Polygon(new[] { new Vector3(cut0, 0f, tz0), new Vector3(d.x0 - 0.6f + 0.6f, 0f, tz1), new Vector3(cut0, 0f, tz1) }, "R_TreeLawn", Vector3.up);
                mb.Polygon(new[] { new Vector3(cut1, 0f, tz0), new Vector3(cut1, 0f, tz1), new Vector3(d.x1, 0f, tz1) }, "R_TreeLawn", Vector3.up);
            }
            else GrassRect(0f, W, tz0, tz1);
            // street strip (context)
            float gz = curbZ - DetroitDims.CurbGutterEdge;
            mb.Quad(new Vector3(0f, -0.13f, gz - 3.6f), new Vector3(W, -0.13f, gz - 3.6f), new Vector3(W, -0.13f, gz), new Vector3(0f, -0.13f, gz), "M_Asphalt_Street", Vector3.up);
            var lawnPick = p.frontYard?.lawn ?? "Lawn_Worn";
            kit.MeshObject("TreeLawn_Street", root, mb, Ov("R_TreeLawn", lawnPick == "Lawn_Maintained" ? "Lawn_Worn" : lawnPick, 1));

            // curb + curb cut + ramps
            var back = Quaternion.LookRotation(Vector3.back);
            if (d.enabled)
            {
                float c0 = d.x0 - 0.6f, c1 = d.x1 + 0.6f;
                CurbRun(root, kit, 0f, c0 - 1.0f, curbZ, back);
                kit.Spawn("DHB_Curb_Ramp_L", root, new Vector3(c0 - 0.5f, 0f, curbZ), back, null, null, "CurbRampL", false);
                kit.Spawn("DHB_Curb_Cut_L100", root, new Vector3((c0 + c1) * 0.5f, 0f, curbZ), back, new Vector3(c1 - c0, 1f, 1f), null, "CurbCut", false);
                kit.Spawn("DHB_Curb_Ramp_R", root, new Vector3(c1 + 0.5f, 0f, curbZ), back, null, null, "CurbRampR", false);
                CurbRun(root, kit, c1 + 1.0f, W, curbZ, back);
                // apron across the tree lawn
                float tl = lot.treeLawn;
                kit.Spawn("DHB_Drive_Apron", root, new Vector3(d.Center, Top, -sw), back, new Vector3(d.Width / 2.8f, 1f, tl / 3.0f),
                          d.material == "Asphalt" ? Ov("R_Drive", "Asphalt_Drive") : null, "Apron", false);
            }
            else CurbRun(root, kit, 0f, W, curbZ, back);
        }

        static void CurbRun(Transform root, KitSpawner kit, float x0, float x1, float z, Quaternion rot)
        {
            float len = x1 - x0;
            if (len < 0.1f) return;
            int n = Fit(len, 3.0f, 0.5f, 1.5f, out float s);
            for (int i = 0; i < n; i++)
                kit.Spawn("DHB_Curb_L300", root, new Vector3(x0 + len * (i + 0.5f) / n, 0f, z), rot, new Vector3(s, 1f, 1f), null, "Curb", false);
        }

        // ======================================================================= lawns / walks / beds / plants
        public static void BuildFrontYard(Transform root, PropertyPlan p, KitSpawner kit, DetRandom r)
        {
            var lot = p.lot;
            var h = p.house;
            var fy = p.frontYard;
            float split = h.z + h.depth * 0.5f;
            var mb = new MeshBuilder();
            mb.Quad(new Vector3(0, 0, 0), new Vector3(lot.width, 0, 0), new Vector3(lot.width, 0, split), new Vector3(0, 0, split), "R_Lawn", Vector3.up);
            kit.MeshObject("Lawn", root, mb, Ov("R_Lawn", fy.lawn, r.Range(0, 2)));
            SlabCollider(root, kit, "LawnCollider", new Vector3(lot.width * 0.5f, -0.05f, split * 0.5f), new Vector3(lot.width, 0.1f, split));

            var beds = new MeshBuilder();
            foreach (var b in fy.beds)
                beds.Quad(new Vector3(b.xMin, 0.012f, b.zMin), new Vector3(b.xMax, 0.012f, b.zMin), new Vector3(b.xMax, 0.012f, b.zMax), new Vector3(b.xMin, 0.012f, b.zMax), "R_Mulch", Vector3.up);
            kit.MeshObject("Beds", root, beds);

            foreach (var wk in fy.walks) BuildWalk(root, kit, wk);
        }

        static void BuildWalk(Transform root, KitSpawner kit, WalkPlan wk)
        {
            string piece = wk.width >= 1.1f ? "DHB_Walk_Front_120" : "DHB_Walk_Front_090";
            float nominalW = wk.width >= 1.1f ? 1.2f : 0.9f;
            int segs = wk.path.Count - 1;
            for (int s = 0; s < segs; s++)
            {
                Vector2 a = wk.path[s], b = wk.path[s + 1];
                Vector2 dir = (b - a).normalized;
                // miter: later segments start half a width in, earlier ones extend half a width
                if (s > 0) a += dir * wk.width * 0.5f;
                if (s < segs - 1) b += dir * wk.width * 0.5f;
                float len = Vector2.Distance(a, b);
                if (len < 0.1f) continue;
                int n = Fit(len, 1.2f, 0.7f, 1.3f, out float sz);
                var rot = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y));
                for (int i = 0; i < n; i++)
                {
                    Vector2 c = Vector2.Lerp(a, b, (i + 0.5f) / n);
                    kit.Spawn(piece, root, new Vector3(c.x, Top, c.y), rot, new Vector3(wk.width / nominalW, 1f, sz), null, "Walk", false);
                }
            }
        }

        public static void BuildBackyard(Transform root, Transform clutter, PropertyPlan p, KitSpawner kit, DetRandom r)
        {
            var lot = p.lot;
            var h = p.house;
            var by = p.backyard;
            float split = h.z + h.depth * 0.5f;
            var mb = new MeshBuilder();
            mb.Quad(new Vector3(0, 0, split), new Vector3(lot.width, 0, split), new Vector3(lot.width, 0, lot.depth), new Vector3(0, 0, lot.depth), "R_Lawn", Vector3.up);
            kit.MeshObject("Lawn", root, mb, Ov("R_Lawn", by.lawn, r.Range(0, 2)));
            SlabCollider(root, kit, "LawnCollider", new Vector3(lot.width * 0.5f, -0.05f, (split + lot.depth) * 0.5f), new Vector3(lot.width, 0.1f, lot.depth - split));
            if (by.hasPatio)
            {
                int nx = Fit(by.patio.Width, 3.0f, 0.6f, 1.3f, out float sx);
                int nz = Fit(by.patio.Depth, 3.0f, 0.6f, 1.3f, out float sz);
                for (int i = 0; i < nx; i++)
                    for (int j = 0; j < nz; j++)
                        kit.Spawn("DHB_Patio_Slab_300", root, new Vector3(by.patio.xMin + by.patio.Width * (i + 0.5f) / nx, Top, by.patio.zMin + by.patio.Depth * (j + 0.5f) / nz),
                                  Quaternion.identity, new Vector3(sx, 1f, sz), null, "Patio", false);
            }
            foreach (var pr in by.props)
            {
                Dictionary<string, MaterialPick> ov = null;
                if (!string.IsNullOrEmpty(pr.material)) ov = Ov("R_CartLid", pr.material);
                float y = 0f;
                if (by.hasPatio && by.patio.Contains(pr.pos.x, pr.pos.y)) y = Top;
                kit.Spawn(pr.piece, clutter, new Vector3(pr.pos.x, y, pr.pos.y), Quaternion.Euler(0f, pr.yaw, 0f), null, ov);
            }
            if (by.clothesline.Count == 2)
            {
                Vector2 a = by.clothesline[0], b = by.clothesline[1];
                var rot = Quaternion.LookRotation(new Vector3(b.x - a.x, 0f, b.y - a.y));
                var pa = kit.Spawn("DHB_Clothesline_Pole", clutter, new Vector3(a.x, 0, a.y), rot * Quaternion.Euler(0, 90, 0));
                var pb = kit.Spawn("DHB_Clothesline_Pole", clutter, new Vector3(b.x, 0, b.y), rot * Quaternion.Euler(0, 90, 0));
                if (pa != null && pb != null)
                {
                    var wires = new MeshBuilder();
                    var piece = kit.Piece("DHB_Clothesline_Pole");
                    for (int k = 0; k < 4; k++)
                    {
                        if (!KitSpawner.SocketPose(piece, pa.transform, "line_" + k, out var wa, out _)) continue;
                        if (!KitSpawner.SocketPose(piece, pb.transform, "line_" + k, out var wb, out _)) continue;
                        Vector3 la = clutter.InverseTransformPoint(wa), lb = clutter.InverseTransformPoint(wb);
                        Vector3 mid = (la + lb) * 0.5f + Vector3.down * 0.12f;
                        Wire(wires, la, mid, 0.004f);
                        Wire(wires, mid, lb, 0.004f);
                    }
                    kit.MeshObject("ClothesLines", clutter, wires, Ov("R_Wire", "Plastic_White"));
                }
            }
        }

        static void Wire(MeshBuilder mb, Vector3 a, Vector3 b, float r)
        {
            Vector3 dir = (b - a).normalized;
            Vector3 side = Vector3.Cross(dir, Vector3.up).normalized * r;
            Vector3 up = Vector3.Cross(side, dir).normalized * r;
            mb.Quad(a - side, b - side, b + side, a + side, "R_Wire", up);
            mb.Quad(a - up, b - up, b + up, a + up, "R_Wire", side);
            mb.Quad(a + side, b + side, b - side, a - side, "R_Wire", -up);
            mb.Quad(a + up, b + up, b - up, a - up, "R_Wire", -side);
        }

        public static void BuildPlants(Transform root, List<PlantPlacement> plants, KitSpawner kit, DetRandom r, string prefix)
        {
            foreach (var pl in plants)
            {
                var piece = kit.Piece(pl.piece);
                Dictionary<string, MaterialPick> ov = null;
                if (piece != null && piece.slots != null)
                    foreach (var s in piece.slots)
                        if (s.StartsWith("M_Leaves_") || s == "M_GrassCard")
                        {
                            ov ??= new Dictionary<string, MaterialPick>();
                            ov[s] = new MaterialPick(s.Substring(2), r.Range(0, 3));
                        }
                var scale = pl.length > 0f ? new Vector3(pl.length, pl.scale, pl.scale) : Vector3.one * pl.scale;
                kit.Spawn(pl.piece, root, new Vector3(pl.pos.x, 0f, pl.pos.y), Quaternion.Euler(0f, pl.yaw, 0f), scale, ov, prefix + pl.piece.Replace("DHB_", ""), pl.piece.Contains("Tree"));
            }
        }

        // ======================================================================= fences
        struct FenceSet
        {
            public string bay, line, term, walk090, walk120, drive150, drive180;
            public float nominal, minS, maxS;
            public Dictionary<string, MaterialPick> ov;
        }

        /// <summary>First id when the kit has it (older kits may predate a piece), else the fallback.</summary>
        static string Prefer(KitCatalog kit, string id, string fallback) => kit == null || kit.Has(id) ? id : fallback;

        static FenceSet SetFor(FenceStyle style, float height, KitCatalog kit, PropertyPlan p)
        {
            string H(float[] opts)
            {
                float best = opts[0];
                foreach (var o in opts) if (Mathf.Abs(o - height) < Mathf.Abs(best - height)) best = o;
                return DetroitDims.Cm(best);
            }
            var fs = new FenceSet();
            switch (style)
            {
                case FenceStyle.BlackMetal:
                case FenceStyle.DecorativeMetal:
                {
                    string h = style == FenceStyle.DecorativeMetal ? "107" : H(new[] { 1.07f, 1.22f, 1.52f });
                    fs.bay = style == FenceStyle.DecorativeMetal ? "DHB_Fence_Deco_Bay_H107" : "DHB_Fence_Metal_Bay_H" + h;
                    fs.line = fs.term = "DHB_Fence_Metal_Post_H" + h;
                    fs.walk090 = fs.walk120 = "DHB_Gate_Metal_Walk_W090_H" + h;
                    fs.drive150 = "DHB_Gate_Metal_Drive_W150_H" + h;
                    fs.drive180 = "DHB_Gate_Metal_Drive_W180_H" + h;
                    fs.nominal = 2.4f; fs.minS = 0.88f; fs.maxS = 1.1f;
                    break;
                }
                case FenceStyle.WoodPrivacy:
                    fs.bay = "DHB_Fence_WoodPriv_Bay_H183";
                    fs.line = fs.term = "DHB_Fence_WoodPriv_Post_H183";
                    fs.walk090 = fs.walk120 = "DHB_Gate_WoodPriv_Walk_W090_H183";
                    fs.drive150 = Prefer(kit, "DHB_Gate_WoodPriv_Drive_W150_H183", "DHB_Gate_Chain_Drive_W150_H183");
                    fs.drive180 = Prefer(kit, "DHB_Gate_WoodPriv_Drive_W180_H183", "DHB_Gate_Chain_Drive_W180_H183");
                    fs.nominal = 2.4f; fs.minS = 0.88f; fs.maxS = 1.1f;
                    break;
                case FenceStyle.OldWoodPicket:
                    fs.bay = "DHB_Fence_Picket_Bay_H107";
                    fs.line = fs.term = "DHB_Fence_Picket_Post_H107";
                    fs.walk090 = fs.walk120 = "DHB_Gate_Picket_Walk_W090_H107";
                    fs.drive150 = Prefer(kit, "DHB_Gate_Picket_Drive_W150_H107", "DHB_Gate_Chain_Drive_W150_H107");
                    fs.drive180 = Prefer(kit, "DHB_Gate_Picket_Drive_W180_H107", "DHB_Gate_Chain_Drive_W180_H107");
                    fs.nominal = 2.4f; fs.minS = 0.88f; fs.maxS = 1.1f;
                    break;
                default:
                {
                    string h = H(new[] { 1.07f, 1.22f, 1.52f, 1.83f });
                    fs.bay = "DHB_Fence_Chain_Bay_H" + h;
                    fs.line = "DHB_Fence_Chain_PostLine_H" + h;
                    fs.term = "DHB_Fence_Chain_PostTerm_H" + h;
                    fs.walk090 = "DHB_Gate_Chain_Walk_W090_H" + h;
                    fs.walk120 = "DHB_Gate_Chain_Walk_W120_H" + h;
                    fs.drive150 = "DHB_Gate_Chain_Drive_W150_H" + h;
                    fs.drive180 = "DHB_Gate_Chain_Drive_W180_H" + h;
                    fs.nominal = 3.0f; fs.minS = 0.8f; fs.maxS = 1.02f;
                    if (style == FenceStyle.AgedChainLink) fs.ov = new Dictionary<string, MaterialPick> { { "R_ChainLink", new MaterialPick("ChainLink_Aged", 0) }, { "R_FenceMetal", new MaterialPick("Metal_Rust", 0) } };
                    else if (style == FenceStyle.BlackChainLink) fs.ov = new Dictionary<string, MaterialPick> { { "R_ChainLink", new MaterialPick("ChainLink_Black", 0) }, { "R_FenceMetal", new MaterialPick("Metal_BlackPaint", 0) } };
                    else if (style == FenceStyle.ChainLink) fs.ov = new Dictionary<string, MaterialPick> { { "R_ChainLink", new MaterialPick("ChainLink_Galv", 0) }, { "R_FenceMetal", new MaterialPick("Metal_Galvanized", 0) } };
                    break;
                }
            }
            return fs;
        }

        public static void BuildFences(Transform root, PropertyPlan p, KitSpawner kit, PropertyCondition cond, DetRandom r)
        {
            var posts = new List<Vector3>();
            bool PostExists(Vector3 v)
            {
                foreach (var q in posts) if ((q - v).sqrMagnitude < 0.01f) return true;
                return false;
            }
            void Post(string id, Vector3 v, Dictionary<string, MaterialPick> ov)
            {
                if (PostExists(v)) return;
                posts.Add(v);
                kit.Spawn(id, root, v, Quaternion.identity, null, ov, "Post", false);
            }
            int runIndex = 0;
            foreach (var run in p.fences.runs)
            {
                var fs = SetFor(run.style, run.height, kit.Kit, p);
                var t = new GameObject($"Run_{runIndex++:00}_{run.zone}").transform;
                t.SetParent(root, false);
                float along = 0f;
                for (int si = 0; si + 1 < run.points.Count; si++)
                {
                    Vector2 a2 = run.points[si], b2 = run.points[si + 1];
                    float segLen = Vector2.Distance(a2, b2);
                    if (segLen < 0.05f) { along += segLen; continue; }
                    Vector3 a = new Vector3(a2.x, 0f, a2.y), b = new Vector3(b2.x, 0f, b2.y);
                    Vector3 dir = (b - a).normalized;
                    var bayRot = Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up));
                    // gates on this segment -> spans between them
                    var cuts = new List<(float s0, float s1, GatePlan g)>();
                    foreach (var gt in run.gates)
                    {
                        float local = gt.t - along;
                        if (local > 0.05f && local < segLen - 0.05f)
                            cuts.Add((Mathf.Max(0f, local - gt.width * 0.5f), Mathf.Min(segLen, local + gt.width * 0.5f), gt));
                    }
                    cuts.Sort((x, y) => x.s0.CompareTo(y.s0));
                    float cursor = 0f;
                    var spans = new List<(float, float)>();
                    foreach (var c in cuts)
                    {
                        if (c.s0 - cursor > 0.05f) spans.Add((cursor, c.s0));
                        cursor = c.s1;
                    }
                    if (segLen - cursor > 0.05f) spans.Add((cursor, segLen));
                    foreach (var (s0, s1) in spans)
                    {
                        float len = s1 - s0;
                        Post(fs.term, a + dir * s0, fs.ov);
                        Post(fs.term, a + dir * s1, fs.ov);
                        int n = Fit(len, fs.nominal, fs.minS, fs.maxS, out float scale);
                        for (int k = 0; k < n; k++)
                        {
                            float c0 = s0 + len * k / n;
                            float cm = s0 + len * (k + 0.5f) / n;
                            if (k > 0) Post(fs.line, a + dir * c0, fs.ov);
                            string bay = fs.bay;
                            Dictionary<string, MaterialPick> ov = fs.ov;
                            if (run.style == FenceStyle.MixedRepaired)
                            {
                                float roll = r.Value;
                                if (roll < 0.2f) bay = fs.bay.Contains("H122") ? "DHB_Fence_Chain_Bay_H122_Patched" : fs.bay;
                                else if (roll < 0.3f) { bay = "DHB_Fence_WoodPriv_Bay_H183"; }
                                ov = new Dictionary<string, MaterialPick> { { "R_ChainLink", new MaterialPick(r.Chance(0.5f) ? "ChainLink_Aged" : "ChainLink_Galv", 0) }, { "R_FenceMetal", new MaterialPick("Metal_Rust", 0) } };
                            }
                            if (cond == PropertyCondition.Distressed && r.Chance(0.12f)) continue;       // missing bay
                            float lean = cond >= PropertyCondition.Weathered && r.Chance(0.15f) ? r.Range(-6f, 6f) : 0f;
                            var s = bay.Contains("WoodPriv") && fs.nominal > 2.5f ? len / n / 2.4f : scale;
                            kit.Spawn(bay, t, a + dir * cm, bayRot * Quaternion.Euler(lean, 0f, 0f), new Vector3(s, 1f, 1f), ov, "Bay", true);
                        }
                    }
                    foreach (var c in cuts)
                    {
                        var g = c.g;
                        Vector3 ga = a + dir * c.s0, gb = a + dir * c.s1;
                        Post(fs.term, ga, fs.ov);
                        Post(fs.term, gb, fs.ov);
                        // leaves extend toward local -X from the hinge; LookRotation(Cross(-dir, up)) puts local -X along +dir
                        var leafRot = Quaternion.LookRotation(Vector3.Cross(-dir, Vector3.up));
                        if (g.drive)
                        {
                            // a pair of leaves, one per post, stretched a little to meet in the middle. The
                            // second leaf is MIRRORED (not turned around) so both show the same face to the
                            // street: boards out, rails and brace in.
                            bool wide = g.width >= 3.4f;
                            string leaf = wide ? fs.drive180 : fs.drive150;
                            float sc = Mathf.Clamp((c.s1 - c.s0) * 0.5f / (wide ? 1.8f : 1.5f), 0.85f, 1.15f);
                            kit.Spawn(leaf, t, ga, leafRot, new Vector3(sc, 1f, 1f), fs.ov, "GateL", true);
                            kit.Spawn(leaf, t, gb, leafRot, new Vector3(-sc, 1f, 1f), fs.ov, "GateR", true);
                        }
                        else
                        {
                            string leaf = g.width >= 1.1f ? fs.walk120 : fs.walk090;
                            float nominal = g.width >= 1.1f ? 1.2f : 0.9f;
                            float sc = Mathf.Clamp((c.s1 - c.s0) / nominal, 0.5f, 1.3f);
                            kit.Spawn(leaf, t, ga, leafRot, new Vector3(sc, 1f, 1f), fs.ov, "Gate", true);
                        }
                    }
                    along += segLen;
                }
            }
        }

        // ======================================================================= garage
        public static void BuildGarage(Transform root, PropertyPlan p, KitSpawner kit, DetRandom r, PropertyCondition cond)
        {
            var g = p.garage;
            if (!g.enabled) return;
            var rot = Quaternion.LookRotation(g.doorFacesStreet ? Vector3.back : Vector3.forward);
            var ov = new Dictionary<string, MaterialPick>();
            if (g.wall == "wood")
            {
                string wood = cond >= PropertyCondition.Aged ? "Wood_Weathered" : (r.Chance(0.4f) ? "Wood_PaintedRed" : r.Chance(0.5f) ? "Wood_PaintedWhite" : "Wood_PaintedGray");
                ov["R_GarageWall"] = new MaterialPick(wood, 0);
            }
            if (g.doorPiece.EndsWith("_Old"))
                ov["R_GarageDoor"] = new MaterialPick(cond >= PropertyCondition.Aged ? "Wood_Weathered" : (r.Chance(0.5f) ? "Wood_PaintedWhite" : "Wood_PaintedGreen"), 0);
            var body = kit.Spawn(g.piece, root, new Vector3(g.x, 0f, g.z), rot, null, ov, "GarageBody");
            if (body == null) return;
            var piece = kit.Piece(g.piece);
            void At(string socket, string id, Dictionary<string, MaterialPick> o = null)
            {
                if (KitSpawner.SocketPose(piece, body.transform, socket, out var wp, out var wr))
                    kit.Spawn(id, root, root.InverseTransformPoint(wp), Quaternion.Inverse(root.rotation) * wr, null, o);
            }
            At("door", g.doorPiece, ov);
            At("service", "DHB_Door_Service");
            At("window", "DHB_Win_Garage_W060");
            if (g.light) At("light", "DHB_Light_Garage");
            if (g.hoop) At("hoop", "DHB_Hoop");
        }
    }
}
