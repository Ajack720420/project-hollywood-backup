using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DetroitHouseBuilder
{
    /// <summary>Builds HOUSE: procedural shell (walls, foundation, roof) + Blender kit components.</summary>
    public static class HouseBuilder
    {
        struct FacadeFrame
        {
            public Vector3 p0, u, n;
            public float length, uOffset;
        }

        static FacadeFrame Frame(HousePlan h, Facade f)
        {
            float W = h.width, D = h.depth;
            switch (f)
            {
                case Facade.Left: return new FacadeFrame { p0 = new Vector3(0, 0, D), u = Vector3.back, n = Vector3.left, length = D, uOffset = 0f };
                case Facade.Front: return new FacadeFrame { p0 = Vector3.zero, u = Vector3.right, n = Vector3.back, length = W, uOffset = D };
                case Facade.Right: return new FacadeFrame { p0 = new Vector3(W, 0, 0), u = Vector3.forward, n = Vector3.right, length = D, uOffset = D + W };
                default: return new FacadeFrame { p0 = new Vector3(W, 0, D), u = Vector3.left, n = Vector3.forward, length = W, uOffset = 2 * D + W };
            }
        }

        static Vector3 Local(FacadeFrame fr, float u, float h, float outward = 0f) => fr.p0 + fr.u * u + Vector3.up * h + fr.n * outward;

        static Quaternion Facing(FacadeFrame fr) => Quaternion.LookRotation(fr.n, Vector3.up);

        public static void Build(Transform root, HousePlan h, KitSpawner kit, MaterialPalette palette)
        {
            var foundation = Group(root, "FOUNDATION");
            var walls = Group(root, "WALLS");
            var roofT = Group(root, "ROOF");
            var windows = Group(root, "WINDOWS");
            var doors = Group(root, "DOORS");
            var porch = Group(root, "PORCH");
            var details = Group(root, "DETAILS");

            bool story = !h.IsRanch;
            bool flat = h.roof.type == "flat";
            string lowerSlot = h.cladding == "siding" ? "R_Siding" : "R_Brick";
            string upperSlot = string.IsNullOrEmpty(h.upperCladding) ? lowerSlot : (h.upperCladding == "siding" ? "R_Siding" : "R_Brick");
            bool split = h.stories == 2 && upperSlot != lowerSlot;
            var rf = h.roof;
            string gableSlot = GableSlot(rf.gableCladding);
            float vOff = story ? h.courseOffset : 0f;
            var detailRng = new DetRandom(DetRandom.Hash((uint)h.houseNumber, "details"));

            // ------------------------------------------------------------ walls + foundation
            var mbWalls = new MeshBuilder();
            var mbFound = new MeshBuilder();
            var mbAccent = new MeshBuilder();
            var mbTrim = new MeshBuilder();
            foreach (Facade f in new[] { Facade.Left, Facade.Front, Facade.Right, Facade.Rear })
            {
                var fr = Frame(h, f);
                var holes = new List<WallMesher.Hole>();
                var basement = new List<WallMesher.Hole>();
                foreach (var o in h.openings)
                {
                    if (o.facade != f || !o.InMainWall) continue;
                    var hole = new WallMesher.Hole(o.U0, o.U1, o.sill, o.sill + o.height);
                    holes.Add(hole);
                    if (o.kind == OpeningKind.Basement) basement.Add(hole);
                }
                float top = flat ? h.plate + ParapetHeight(h, f) : h.plate + 0.06f;
                if (split)
                {
                    WallMesher.Facade(mbWalls, fr.p0, fr.u, fr.n, fr.length, h.foundationTop, h.floor2 + 0.05f, holes, DetroitDims.Reveal, lowerSlot, fr.uOffset, null, 0f, vOff);
                    WallMesher.Facade(mbWalls, fr.p0, fr.u, fr.n, fr.length, h.floor2 + 0.05f, top, holes, DetroitDims.Reveal, upperSlot, fr.uOffset, null, 0f, vOff);
                }
                else WallMesher.Facade(mbWalls, fr.p0, fr.u, fr.n, fr.length, h.foundationTop, top, holes, DetroitDims.Reveal, lowerSlot, fr.uOffset, null, 0f, vOff);
                WallMesher.Facade(mbFound, fr.p0, fr.u, fr.n, fr.length, -0.06f, h.foundationTop, basement, DetroitDims.Reveal, "R_Foundation", fr.uOffset, null, 0.012f);
                // ledge on top of the parged band
                Vector3 a = Local(fr, 0f, h.foundationTop), b = Local(fr, fr.length, h.foundationTop);
                mbFound.Quad(a, b, b + fr.n * 0.012f, a + fr.n * 0.012f, "R_Foundation", Vector3.up);
                if (story) StoryTrim(mbTrim, mbAccent, h, f, fr, lowerSlot, upperSlot, split, top);
                else BuildAccents(mbAccent, h, f, fr);
            }
            kit.MeshObject("Foundation", foundation, mbFound);
            if (kit.Colliders)
            {
                var body = walls.gameObject.AddComponent<BoxCollider>();
                body.center = new Vector3(h.width * 0.5f, h.plate * 0.5f, h.depth * 0.5f);
                body.size = new Vector3(h.width, h.plate, h.depth);
            }

            // ------------------------------------------------------------ roof (+ gable windows, dormers)
            var mbRoof = new MeshBuilder();
            RoofMesher.Result roofRes;
            if (flat)
            {
                FlatRoof(mbRoof, h);
                roofRes = new RoofMesher.Result { eaveTop = h.plate + DetroitDims.FasciaHeight };
            }
            else
            {
                float uL = rf.ridgeAlongX ? Frame(h, Facade.Left).uOffset : Frame(h, Facade.Front).uOffset;
                float uR = rf.ridgeAlongX ? Frame(h, Facade.Right).uOffset : Frame(h, Facade.Rear).uOffset;
                var ends = story && rf.type == "gable" ? GableEnds(h, gableSlot) : null;
                roofRes = RoofMesher.Build(mbRoof, h.width, h.depth - h.roofZ0, h.plate, rf, gableSlot, uL, uR, 0f, h.roofZ0, ends);
                RoofMesher.Gutters(mbRoof, roofRes);
            }
            // gable-end detailing: half-timbering, knee braces, eave returns (story houses)
            if (story && rf.type == "gable")
                foreach (var ge in GableEndSpans(h))
                    GableDetails(mbTrim, mbRoof, h, ge.f, ge.us, ge.ue, gableSlot);
            foreach (var d in h.dormers)
            {
                var fr = Frame(h, d.facade);
                var slope = DormerSlope(h, d.facade);
                var holes = new List<WallMesher.Hole>();
                foreach (var op in h.openings)
                    if (op.facade == d.facade && !op.InMainWall && Mathf.Abs(op.inset - d.faceInset) < 0.01f && op.u > d.u - d.width * 0.5f && op.u < d.u + d.width * 0.5f)
                        holes.Add(new WallMesher.Hole(op.U0, op.U1, op.sill, op.sill + op.height));
                DormerMesher.Build(mbRoof, fr.p0, fr.u, fr.n, fr.uOffset, slope, d, holes);
            }
            kit.MeshObject("Roof", roofT, mbRoof, null, true);

            // ------------------------------------------------------------ windows / doors
            var mbInterior = new MeshBuilder();
            string sillPrefix = h.sillType == "brick" ? "DHB_Sill_Brick_W" : "DHB_Sill_Lime_W";
            foreach (var o in h.openings)
            {
                var fr = Frame(h, o.facade);
                if (!o.InMainWall) fr.p0 -= fr.n * o.inset;
                Vector3 pos = Local(fr, o.u, o.sill);
                var rot = Facing(fr);
                string cm = DetroitDims.Cm(o.width);
                // casings on siding / shakes / stucco; stone sills and lintels on brick
                bool sidingWall = story && WallSlotAt(h, o, lowerSlot, upperSlot, gableSlot) != "R_Brick";
                if (o.soldier && !sidingWall && o.InMainWall && !o.boarded)
                    DetailMesher.SoldierCourse(mbWalls, fr.p0, fr.u, fr.n, o.u, o.width + 0.2f, o.sill + o.height, 0.012f, detailRng);
                if (o.kind == OpeningKind.Door)
                {
                    string piece = o.family == "DOOR_FRONT" ? h.frontDoor : o.family == "DOOR_SIDE" ? h.sideDoor : h.rearDoor;
                    if (o.room == "upperporch") piece = "DHB_Door_Rear_FourLite";
                    kit.Spawn(piece ?? "DHB_Door_Rear_Panel", doors, pos, rot, null, null, o.family);
                    if (o.family == "DOOR_FRONT" && o.room != "upperporch" && !string.IsNullOrEmpty(h.stormDoor)) kit.Spawn(h.stormDoor, doors, pos, rot);
                    else if (o.family == "DOOR_SIDE" && !string.IsNullOrEmpty(h.stormDoor) && h.stormDoor.Contains("Security")) kit.Spawn("DHB_Door_Security_W090", doors, pos, rot);
                    Backdrop(mbInterior, fr, o, "M_Interior_Dark", 0.32f);
                    if (o.boarded) kit.Spawn($"DHB_Plywood_W{cm}_H220", doors, pos, rot);
                    if (sidingWall) Casing(mbTrim, fr, o);
                    if (o.lintel && !sidingWall) Lintel(mbAccent, fr, o);
                    continue;
                }
                // divided-lite variant of the same window when the kit has it
                string winPiece = o.piece;
                if (!string.IsNullOrEmpty(o.grille) && kit.Piece(o.piece + "_" + o.grille) != null) winPiece = o.piece + "_" + o.grille;
                kit.Spawn(winPiece, windows, pos, rot, Mathf.Abs(o.scaleY - 1f) > 1e-3f ? new Vector3(1f, o.scaleY, 1f) : (Vector3?)null, null, o.family);
                float depth = kit.Piece(o.piece)?.MetaFloat("interior_depth", 0.3f) ?? 0.3f;
                if (o.kind != OpeningKind.Basement)
                {
                    if (sidingWall) Casing(mbTrim, fr, o);
                    else kit.Spawn(sillPrefix + cm, windows, pos, rot, null, null, "Sill");
                    if (o.family != "GB_06") Backdrop(mbInterior, fr, o, "M_" + (o.interior ?? "Interior_Blinds"), depth);
                    if (o.awning) kit.Spawn("DHB_Awning_Win_W" + cm, windows, Local(fr, o.u, o.sill + o.height), rot);
                    if (o.bars) kit.Spawn($"DHB_Bars_W{cm}_H{DetroitDims.Cm(o.height)}", windows, pos, rot);
                    if (o.ac && !o.boarded) kit.Spawn("DHB_WinAC", windows, Local(fr, o.u + o.acOffset, o.sill), rot, null, null, "WindowAC");
                    if (o.shutters) Shutters(mbTrim, fr, o);
                    if (o.lintel && !sidingWall) Lintel(mbAccent, fr, o);
                    if (o.storm && !o.boarded) Storm(mbTrim, fr, o, sidingWall);
                }
                else Backdrop(mbInterior, fr, o, "M_Interior_Dark", 0.2f);
                if (o.boarded) kit.Spawn($"DHB_Plywood_W{cm}_H{DetroitDims.Cm(o.height)}", windows, pos, rot);
            }
            kit.MeshObject("Interiors", windows, mbInterior);
            foreach (var v in h.vents)
            {
                var fr = Frame(h, v.facade);
                DetailMesher.Louver(mbTrim, fr.p0, fr.u, fr.n, v.u, v.sill, v.width, v.height, v.shape == "tri", "R_Trim");
            }
            kit.MeshObject("Walls", walls, mbWalls);
            kit.MeshObject("Accents", walls, mbAccent);
            kit.MeshObject("Trim", walls, mbTrim);
            if (h.grime > 0.02f) Weathering(details, kit, h, lowerSlot, upperSlot, gableSlot);

            // ------------------------------------------------------------ porch / stoops
            if (h.porch.enabled) PorchBuilder.Build(porch, h, kit);
            PorchProps(porch, kit, h);
            BuildStoop(h, h.frontStoop, porch, kit);
            BuildStoop(h, h.sideStoop, porch, kit);
            BuildStoop(h, h.rearStoop, porch, kit);

            // ------------------------------------------------------------ details
            float gutterBottom = roofRes.eaveTop - DetroitDims.GutterDrop - 0.11f;
            foreach (var d in h.details)
            {
                var fr = Frame(h, d.facade);
                var rot = Facing(fr);
                switch (d.piece)
                {
                    case "DOWNSPOUT":
                        BuildDownspout(details, kit, fr, d.u, gutterBottom, h.roof.overhang);
                        break;
                    case "NUMBERS":
                        BuildNumbers(details, kit, fr, d.u, d.height, h.houseNumber);
                        break;
                    case "DHB_Meter_Electric":
                        var meter = kit.Spawn(d.piece, details, Local(fr, d.u, d.height), rot);
                        if (meter != null)
                        {
                            // service mast from the meter up through the eave
                            float mastBase = d.height + 0.36f;
                            float mastTop = roofRes.eaveTop + 0.75f;
                            float len = Mathf.Max(0.5f, mastTop - mastBase);
                            kit.Spawn("DHB_Mast_Pipe_L100", details, Local(fr, d.u, mastBase), rot, new Vector3(1f, len, 1f));
                            kit.Spawn("DHB_Mast_Head", details, Local(fr, d.u, mastTop), rot);
                        }
                        break;
                    default:
                        kit.Spawn(d.piece, details, Local(fr, d.u, d.height), rot);
                        break;
                }
            }

            // chimney
            if (h.chimney == "interior")
            {
                var p = h.chimneyPos;
                float yaw = h.roof.ridgeAlongX ? 0f : 90f;
                if (h.procChimney)
                {
                    var mbC = new MeshBuilder();
                    ChimneyBuilder.Interior(mbC, new Vector3(p.x, 0f, p.z), RanchPlanner.RoofHeightAt(h, p.x, p.z) - 0.5f, p.y, Quaternion.Euler(0f, yaw, 0f));
                    kit.MeshObject("Chimney", details, mbC, null, true);
                }
                else kit.Spawn("DHB_Chimney_Int", details, new Vector3(p.x, p.y - 3.0f, p.z), Quaternion.Euler(0f, yaw, 0f));
            }
            else if (h.chimney == "exterior")
            {
                var fr = Frame(h, h.chimneyFacade);
                var rot = Facing(fr);
                if (h.procChimney)
                {
                    var mbC = new MeshBuilder();
                    float shoulder = h.stories == 2 ? h.floor2 + 1.2f : h.plate - 0.4f;
                    ChimneyBuilder.Exterior(mbC, Local(fr, h.chimneyU, 0f), fr.n, shoulder, h.chimneyPos.y);
                    kit.MeshObject("Chimney", details, mbC, null, true);
                }
                else
                {
                    kit.Spawn("DHB_Chimney_Ext_Base", details, Local(fr, h.chimneyU, 0f), rot);
                    kit.Spawn("DHB_Chimney_Ext_Stack", details, Local(fr, h.chimneyU, h.chimneyPos.y - 4.0f), rot);
                }
            }
            else if (!flat)
            {
                // no chimney: furnace B-vent on the rear slope
                float x = h.width * 0.45f, z = h.depth * 0.5f + 0.9f;
                PlaceOnRoof(details, kit, h, "DHB_Vent_BVent", x, z);
            }
            // roof vents
            foreach (var v in h.roofVents) PlaceOnRoof(details, kit, h, "DHB_Vent_Box", v.x, v.z);
            if (!flat) PlaceOnRoof(details, kit, h, "DHB_Vent_Stack", h.width * 0.62f, h.depth * 0.5f + 1.6f);
            if (h.dish)
            {
                var fr = Frame(h, Facade.Rear);
                kit.Spawn("DHB_Dish", details, Local(fr, fr.length * 0.3f, h.plate - 0.25f), Facing(fr));
            }
        }

        // ====================================================================== multi-story helpers

        /// <summary>Main-roof slope over a facade, for dormers (t measured inward from the wall line).</summary>
        static DormerMesher.Slope DormerSlope(HousePlan h, Facade f)
        {
            float o = h.roof.overhang;
            return new DormerMesher.Slope
            {
                yE = h.roof.EaveTop(h.plate),
                tEave = (f == Facade.Front ? h.roofZ0 : 0f) - o,
                pitch = h.roof.pitch,
            };
        }

        /// <summary>Gable-end frames for a story house's gable roof, with the attic windows to cut.</summary>
        static RoofMesher.GableEnd[] GableEnds(HousePlan h, string slot)
        {
            var ends = new RoofMesher.GableEnd[2];
            var fa = h.roof.ridgeAlongX ? new[] { Facade.Left, Facade.Right } : new[] { Facade.Front, Facade.Rear };
            for (int i = 0; i < 2; i++)
            {
                var f = fa[i];
                var fr = Frame(h, f);
                float us, ue;
                switch (f)
                {
                    case Facade.Left: us = 0f; ue = h.depth - h.roofZ0; break;
                    case Facade.Right: us = h.roofZ0; ue = h.depth; break;
                    default: us = 0f; ue = h.width; break;
                }
                var holes = new List<WallMesher.Hole>();
                foreach (var o in h.openings)
                    if (o.facade == f && o.InMainWall && o.level == 2) holes.Add(new WallMesher.Hole(o.U0, o.U1, o.sill, o.sill + o.height));
                ends[i] = new RoofMesher.GableEnd { p0 = fr.p0, uDir = fr.u, n = fr.n, uStart = us, uEnd = ue, uOffset = fr.uOffset, holes = holes, slot = slot, vOffset = h.courseOffset };
            }
            return ends;
        }

        /// <summary>Cladding of the wall an opening sits in (drives casings vs. stone sills).</summary>
        static string WallSlotAt(HousePlan h, Opening o, string lower, string upper, string gable)
        {
            if (!o.InMainWall)
            {
                foreach (var d in h.dormers)
                    if (d.facade == o.facade && o.u >= d.u - d.width * 0.5f && o.u <= d.u + d.width * 0.5f) return d.cladding;
                return "R_Siding";
            }
            if (o.level == 2) return gable;
            if (o.level == 1) return upper;
            return lower;
        }

        static float ParapetHeight(HousePlan h, Facade f) =>
            f == Facade.Front ? h.roof.parapet : f == Facade.Rear ? 0.3f : 0.45f;

        /// <summary>Porch furniture, planters and mats; a swing gets chains up to two ceiling hooks.</summary>
        static void PorchProps(Transform parent, KitSpawner kit, HousePlan h)
        {
            if (h.porchProps.Count == 0) return;
            var g = new GameObject("PorchProps").transform;
            g.SetParent(parent, false);
            var chains = new MeshBuilder();
            foreach (var pp in h.porchProps)
            {
                var rot = Quaternion.Euler(0f, pp.yaw, 0f);
                var go = kit.Spawn(pp.piece, g, pp.pos, rot);
                if (go == null || pp.hangY <= 0f) continue;
                var piece = kit.Piece(pp.piece);
                foreach (var side in new[] { "l", "r" })
                {
                    if (!KitSpawner.SocketPose(piece, go.transform, "chain_f" + side, out var f, out _)) continue;
                    if (!KitSpawner.SocketPose(piece, go.transform, "chain_b" + side, out var b, out _)) continue;
                    f = g.InverseTransformPoint(f);
                    b = g.InverseTransformPoint(b);
                    var hook = new Vector3((f.x + b.x) * 0.5f, pp.hangY - 0.01f, (f.z + b.z) * 0.5f);
                    var join = hook + Vector3.down * 0.45f;
                    Chain(chains, hook, join);
                    Chain(chains, join, f);
                    Chain(chains, join, b);
                    chains.Box(hook - new Vector3(0.03f, 0.03f, 0.03f), hook + new Vector3(0.03f, 0.01f, 0.03f), "M_Metal_Galvanized", true);
                }
            }
            kit.MeshObject("SwingChains", g, chains);
        }

        static void Chain(MeshBuilder mb, Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) return;
            var rot = Quaternion.LookRotation(d / len, Mathf.Abs(d.y) / len > 0.9f ? Vector3.forward : Vector3.up);
            mb.OrientedBox((a + b) * 0.5f, new Vector3(0.006f, 0.006f, len * 0.5f), rot, "M_Metal_Galvanized", true);
        }

        /// <summary>Cladding slot of a gable field: siding, cedar shakes, stucco or brick.</summary>
        static string GableSlot(string cladding) =>
            cladding == "siding" ? "R_Siding" : cladding == "shakes" ? "R_Shakes" : cladding == "stucco" ? "R_Stucco" : "R_Brick";

        /// <summary>The two gable ends of a story house's gable roof: facade + wall span in facade u.</summary>
        static IEnumerable<(Facade f, float us, float ue)> GableEndSpans(HousePlan h)
        {
            if (h.roof.ridgeAlongX)
            {
                yield return (Facade.Left, 0f, h.depth - h.roofZ0);
                yield return (Facade.Right, h.roofZ0, h.depth);
            }
            else
            {
                yield return (Facade.Front, 0f, h.width);
                yield return (Facade.Rear, 0f, h.width);
            }
        }

        /// <summary>Underside of the rake overhang at facade u on a gable end spanning us..ue.</summary>
        static float RakeSoffitAt(HousePlan h, float us, float ue, float u)
        {
            var rf = h.roof;
            float d = Mathf.Clamp(Mathf.Min(u - us, ue - u), 0f, (ue - us) * 0.5f);
            return rf.EaveTop(h.plate) - 0.18f + (d + rf.overhang) * rf.pitch;
        }

        /// <summary>
        /// Half-timbering over stucco, Craftsman knee braces under the rakes, and cornice returns
        /// at the foot of each rake (the eave box turns the corner and dies along the gable wall).
        /// </summary>
        static void GableDetails(MeshBuilder trim, MeshBuilder roof, HousePlan h, Facade f, float us, float ue, string slot)
        {
            var rf = h.roof;
            var fr = Frame(h, f);
            Vector3 P(float u, float v, float o) => fr.p0 + fr.u * u + Vector3.up * v + fr.n * o;
            float uc = (us + ue) * 0.5f, half = (ue - us) * 0.5f;
            // what already occupies this gable: attic windows (with casings) and vents
            var busy = new List<(float u0, float u1, float v0, float v1)>();
            foreach (var o in h.openings)
                if (o.facade == f && o.level == 2 && o.InMainWall) busy.Add((o.U0 - 0.16f, o.U1 + 0.16f, o.sill - 0.1f, o.sill + o.height + 0.22f));
            foreach (var v in h.vents)
                if (v.facade == f) busy.Add((v.u - v.width * 0.5f - 0.12f, v.u + v.width * 0.5f + 0.12f, v.sill - 0.1f, v.sill + v.height + 0.1f));
            bool Busy(float u0, float u1, float v0, float v1)
            {
                foreach (var b in busy) if (u1 > b.u0 && u0 < b.u1 && v1 > b.v0 && v0 < b.v1) return true;
                return false;
            }

            if (h.halfTimber && slot == "R_Stucco")
            {
                float baseTop = h.plate + 0.16f;
                WallMesher.Panel(trim, fr.p0, fr.u, fr.n, us, ue, h.plate + 0.02f, baseTop, 0.024f, "R_Timber", true, 0.005f);
                int nb = Mathf.Max(2, Mathf.RoundToInt(half * 2f / 0.55f));
                for (int i = 1; i < nb; i++)
                {
                    float u = us + (ue - us) * i / nb, b0 = u - 0.06f, b1 = u + 0.06f;
                    float top = Mathf.Min(RakeSoffitAt(h, us, ue, b0), RakeSoffitAt(h, us, ue, b1)) - 0.01f;
                    // run up to the rake, stopping around attic windows and vents
                    float v = baseTop;
                    var stops = new List<(float, float)>();
                    foreach (var b in busy) if (b1 > b.u0 && b0 < b.u1) stops.Add((b.v0, b.v1));
                    stops.Sort((x, y) => x.Item1.CompareTo(y.Item1));
                    foreach (var st in stops)
                    {
                        if (st.Item1 - v > 0.15f) WallMesher.Panel(trim, fr.p0, fr.u, fr.n, b0, b1, v, Mathf.Min(st.Item1, top), 0.02f, "R_Timber", true, 0.004f);
                        v = Mathf.Max(v, st.Item2);
                    }
                    if (top - v > 0.15f) WallMesher.Panel(trim, fr.p0, fr.u, fr.n, b0, b1, v, top, 0.02f, "R_Timber", true, 0.004f);
                }
            }

            if (h.kneeBraces)
            {
                var spots = new List<float> { us + 0.3f, ue - 0.3f };
                if (half > 2.2f) { spots.Add(uc - half * 0.5f); spots.Add(uc + half * 0.5f); }
                spots.Add(uc);
                foreach (float u in spots)
                {
                    float top = RakeSoffitAt(h, us, ue, u) + 0.01f;
                    const float drop = 0.62f;
                    if (Busy(u - 0.08f, u + 0.08f, top - drop, top)) continue;
                    DetailMesher.KneeBrace(trim, P(u, top, 0f), fr.n, rf.rake + 0.02f, drop, 0.09f, "R_Trim");
                }
            }

            if (h.eaveReturns)
            {
                float o = rf.overhang, rk = rf.rake + 0.006f;
                float yE = rf.EaveTop(h.plate), y0 = h.plate - 0.02f;
                const float Lr = 0.42f;
                float rise = rk * 0.55f;
                foreach (var sgn in new[] { -1f, 1f })
                {
                    float ua = sgn < 0 ? us - o : ue - Lr;
                    float ub = sgn < 0 ? us + Lr : ue + o;
                    float uIn = sgn < 0 ? ub : ua;
                    Vector3 inward = sgn < 0 ? fr.u : -fr.u;
                    trim.Quad(P(ua, y0, rk), P(ub, y0, rk), P(ub, yE, rk), P(ua, yE, rk), "R_Trim", fr.n);
                    trim.Quad(P(ua, y0, 0f), P(ub, y0, 0f), P(ub, y0, rk), P(ua, y0, rk), "R_Trim", Vector3.down);
                    trim.Quad(P(uIn, y0, 0f), P(uIn, yE, 0f), P(uIn, yE, rk), P(uIn, y0, rk), "R_Trim", inward);
                    trim.Polygon(new[] { P(uIn, yE, 0f), P(uIn, yE + rise, 0f), P(uIn, yE, rk) }, "R_Trim", inward);
                    // a small shingled cap sloping out from the wall
                    roof.Quad(P(ua, yE, rk + 0.02f), P(ub, yE, rk + 0.02f), P(ub, yE + rise, 0f), P(ua, yE + rise, 0f), "R_Roof", fr.n + Vector3.up);
                }
            }
        }

        /// <summary>
        /// Weathering decals: dirt washed down from the sills and splash-back along the base of the
        /// walls, heavier on older houses. Transparent, so they cast no shadows.
        /// </summary>
        static void Weathering(Transform parent, KitSpawner kit, HousePlan h, string lower, string upper, string gable)
        {
            var mb = new MeshBuilder();
            var r = new DetRandom(DetRandom.Hash((uint)h.houseNumber, "grime"));
            float g = h.grime;
            bool light = g < 0.4f;
            foreach (var o in h.openings)
            {
                if (o.kind != OpeningKind.Window || !o.InMainWall || o.boarded) continue;
                if (!r.Chance(0.3f + 0.7f * g)) continue;
                var fr = Frame(h, o.facade);
                bool brick = WallSlotAt(h, o, lower, upper, gable) == "R_Brick";
                float top = o.sill - (brick ? 0.05f : 0.075f);
                float len = Mathf.Lerp(0.3f, 1.25f, g) * r.Range(0.7f, 1.25f);
                len = Mathf.Min(len, top - (h.foundationTop + 0.04f));
                if (len < 0.15f) continue;
                float w = o.width + 0.2f;
                DetailMesher.Streak(mb, fr.p0, fr.u, fr.n, o.u - w * 0.5f, o.u + w * 0.5f, top, len, r.Range(0, 4), 0.004f, light);
            }
            float band = Mathf.Lerp(0.22f, 0.52f, g);
            foreach (Facade f in new[] { Facade.Left, Facade.Front, Facade.Right, Facade.Rear })
            {
                var fr = Frame(h, f);
                var cuts = new List<(float a, float b)>();
                foreach (var o in h.openings)
                    if (o.facade == f && o.InMainWall && o.sill < band) cuts.Add((o.U0 - 0.03f, o.U1 + 0.03f));
                if (f == Facade.Front && h.porch.enabled) cuts.Add((h.porch.x0 - 0.05f, h.porch.x1 + 0.05f));
                cuts.Sort((x, y) => x.a.CompareTo(y.a));
                float u = 0f;
                foreach (var c in cuts)
                {
                    DetailMesher.Splash(mb, fr.p0, fr.u, fr.n, u, Mathf.Min(c.a, fr.length), -0.02f, band, fr.uOffset, 0.016f, light);
                    u = Mathf.Max(u, c.b);
                }
                DetailMesher.Splash(mb, fr.p0, fr.u, fr.n, u, fr.length, -0.02f, band, fr.uOffset, 0.016f, light);
            }
            var go = kit.MeshObject("Weathering", parent, mb);
            if (go != null)
            {
                var mr = go.GetComponent<MeshRenderer>();
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = true;
            }
        }

        /// <summary>
        /// Projecting cornice of a flat-roofed Detroit flat: fascia with a crown, dentils, soffit,
        /// returns around the front corners, and scrolled consoles between the upper windows.
        /// </summary>
        static void BracketedCornice(MeshBuilder mb, HousePlan h, FacadeFrame fr)
        {
            const string slot = "R_Cornice";
            float L = fr.length;
            const float proj = 0.46f, ret = 0.56f;
            float yb = h.plate - 0.1f, yt = h.plate + 0.24f;
            Vector3 P(float u, float v, float o) => fr.p0 + fr.u * u + Vector3.up * v + fr.n * o;
            // fascia + ends + return backs
            mb.Quad(P(-proj, yb, proj), P(L + proj, yb, proj), P(L + proj, yt, proj), P(-proj, yt, proj), slot, fr.n);
            mb.Quad(P(-proj, yb, -ret), P(-proj, yb, proj), P(-proj, yt, proj), P(-proj, yt, -ret), slot, -fr.u);
            mb.Quad(P(L + proj, yb, proj), P(L + proj, yb, -ret), P(L + proj, yt, -ret), P(L + proj, yt, proj), slot, fr.u);
            mb.Quad(P(-proj, yb, -ret), P(0f, yb, -ret), P(0f, yt, -ret), P(-proj, yt, -ret), slot, -fr.n);
            mb.Quad(P(L, yb, -ret), P(L + proj, yb, -ret), P(L + proj, yt, -ret), P(L, yt, -ret), slot, -fr.n);
            // soffit (front run + the two corner returns) and top
            mb.Quad(P(0f, yb, 0f), P(L, yb, 0f), P(L, yb, proj), P(0f, yb, proj), slot, Vector3.down);
            mb.Quad(P(-proj, yb, -ret), P(0f, yb, -ret), P(0f, yb, proj), P(-proj, yb, proj), slot, Vector3.down);
            mb.Quad(P(L, yb, -ret), P(L + proj, yb, -ret), P(L + proj, yb, proj), P(L, yb, proj), slot, Vector3.down);
            mb.Quad(P(-proj, yt, 0f), P(L + proj, yt, 0f), P(L + proj, yt, proj), P(-proj, yt, proj), slot, Vector3.up);
            mb.Quad(P(-proj, yt, -ret), P(0f, yt, -ret), P(0f, yt, 0f), P(-proj, yt, 0f), slot, Vector3.up);
            mb.Quad(P(L, yt, -ret), P(L + proj, yt, -ret), P(L + proj, yt, 0f), P(L, yt, 0f), slot, Vector3.up);
            // crown: a projecting cap along the top edge, wrapping the ends
            var crown = new List<Vector2> { new Vector2(0f, 0f), new Vector2(0.07f, 0f), new Vector2(0.07f, -0.035f), new Vector2(0.03f, -0.09f), new Vector2(0f, -0.09f) };
            DetailMesher.Prism(mb, fr.p0 + fr.n * proj, fr.u, fr.n, -proj - 0.07f, L + proj + 0.07f, yt, crown, slot);
            // bed mould + dentils under the soffit, near the fascia
            WallMesher.Panel(mb, fr.p0 + fr.n * (proj - 0.13f), fr.u, fr.n, -0.0f, L, yb - 0.035f, yb, 0.13f, slot, true);
            for (float u = 0.08f; u < L - 0.08f; u += 0.13f)
                WallMesher.Panel(mb, fr.p0 + fr.n * (proj - 0.11f), fr.u, fr.n, u, u + 0.065f, yb - 0.11f, yb - 0.035f, 0.075f, slot, true);
            // consoles: at the corners and between the upper-floor openings
            var spots = new List<float> { 0.1f, L - 0.1f };
            int n = Mathf.Max(1, Mathf.RoundToInt(L / 1.0f));
            for (int i = 1; i < n; i++) spots.Add(L * i / n);
            foreach (float u in spots)
            {
                bool clear = true;
                foreach (var o in h.openings)
                    if (o.facade == Facade.Front && o.level >= 1 && o.InMainWall && Mathf.Abs(u - o.u) < o.width * 0.5f + 0.2f) clear = false;
                if (!clear) continue;
                DetailMesher.Console(mb, fr.p0, fr.u, fr.n, Mathf.Clamp(u, 0.08f, L - 0.08f), yb - 0.11f, proj - 0.12f, 0.36f, 0.14f, slot);
            }
        }

        /// <summary>Belt course between floors, a trim band over a brick/siding seam, corner boards on siding.</summary>
        static void StoryTrim(MeshBuilder trim, MeshBuilder accent, HousePlan h, Facade f, FacadeFrame fr, string lower, string upper, bool split, float top)
        {
            if (h.stories == 2)
            {
                if (split)
                {
                    // brick-to-siding seam: a water table board with a drip cap
                    WallMesher.Panel(trim, fr.p0, fr.u, fr.n, -0.02f, fr.length + 0.02f, h.floor2 - 0.02f, h.floor2 + 0.16f, 0.03f, "R_Trim", true, 0.005f);
                    WallMesher.Panel(trim, fr.p0, fr.u, fr.n, -0.035f, fr.length + 0.035f, h.floor2 + 0.16f, h.floor2 + 0.19f, 0.045f, "R_Trim", true, 0.008f);
                }
                else if (h.beltCourse == "lime")
                    WallMesher.Panel(accent, fr.p0, fr.u, fr.n, -0.02f, fr.length + 0.02f, h.floor2 - 0.08f, h.floor2 + 0.1f, 0.035f, "R_Accent", true, 0.01f);
                else if (h.beltCourse == "trim")
                    WallMesher.Panel(trim, fr.p0, fr.u, fr.n, -0.02f, fr.length + 0.02f, h.floor2 - 0.05f, h.floor2 + 0.12f, 0.03f, "R_Trim", true, 0.006f);
            }
            // corner boards wherever the wall is siding
            float v0 = -1f, v1 = -1f;
            if (lower == "R_Siding" && upper == "R_Siding") { v0 = h.foundationTop; v1 = Mathf.Min(top, h.plate + 0.06f); }
            else if (split && upper == "R_Siding") { v0 = h.floor2 + 0.16f; v1 = Mathf.Min(top, h.plate + 0.06f); }
            if (v0 >= 0f)
            {
                WallMesher.Panel(trim, fr.p0, fr.u, fr.n, 0f, 0.13f, v0, v1, 0.025f, "R_Trim", false, 0.005f);
                WallMesher.Panel(trim, fr.p0, fr.u, fr.n, fr.length - 0.13f, fr.length, v0, v1, 0.025f, "R_Trim", false, 0.005f);
            }
            // flat roof: a bracketed cornice, or a projecting stone band under the front parapet
            if (h.roof.type == "flat" && f == Facade.Front)
            {
                if (h.cornice == "bracketed") BracketedCornice(trim, h, fr);
                else WallMesher.Panel(accent, fr.p0, fr.u, fr.n, -0.06f, fr.length + 0.06f, h.plate - 0.22f, h.plate + 0.02f, 0.08f, "R_Accent", true, 0.012f);
            }
            // frieze board under the eaves
            if (h.frieze && h.roof.type != "flat")
                WallMesher.Panel(trim, fr.p0, fr.u, fr.n, -0.024f, fr.length + 0.024f, h.plate - 0.19f, h.plate, 0.022f, "R_Trim", true, 0.005f);
        }

        /// <summary>Flat roof deck, parapet inner faces and coping (Detroit brick flats).</summary>
        static void FlatRoof(MeshBuilder mb, HousePlan h)
        {
            float W = h.width, D = h.depth, t = 0.3f;
            float deck = h.plate + 0.15f;
            mb.Quad(new Vector3(t, deck, t), new Vector3(W - t, deck, t), new Vector3(W - t, deck, D - t), new Vector3(t, deck, D - t), "M_Asphalt_Drive", Vector3.up);
            foreach (Facade f in new[] { Facade.Left, Facade.Front, Facade.Right, Facade.Rear })
            {
                var fr = Frame(h, f);
                float ph = h.plate + ParapetHeight(h, f);
                // inner face (toward the roof)
                Vector3 a = fr.p0 - fr.n * t + fr.u * 0f, b = fr.p0 - fr.n * t + fr.u * fr.length;
                mb.Quad(a + Vector3.up * deck, b + Vector3.up * deck, b + Vector3.up * ph, a + Vector3.up * ph, "R_Brick", -fr.n);
                // coping
                Vector3 c0 = fr.p0 + fr.n * 0.04f - fr.u * 0.02f + Vector3.up * ph;
                Vector3 c1 = fr.p0 - fr.n * (t + 0.02f) + fr.u * (fr.length + 0.02f) + Vector3.up * (ph + 0.08f);
                mb.BevelBox(Vector3.Min(c0, c1), Vector3.Max(c0, c1), 0.012f, f == Facade.Front ? "R_Accent" : "M_Concrete_Aged", true, true);
            }
            // the tall front parapet's exposed ends above the side parapets
            float fTop = h.plate + h.roof.parapet, sTop = h.plate + 0.45f;
            if (fTop > sTop + 0.02f)
            {
                mb.Quad(new Vector3(0f, sTop, 0f), new Vector3(0f, sTop, t), new Vector3(0f, fTop, t), new Vector3(0f, fTop, 0f), "R_Brick", Vector3.left);
                mb.Quad(new Vector3(W, sTop, t), new Vector3(W, sTop, 0f), new Vector3(W, fTop, 0f), new Vector3(W, fTop, t), "R_Brick", Vector3.right);
            }
        }

        /// <summary>Flat trim casing with a head cap and stool, around an opening in a siding wall.</summary>
        static void Casing(MeshBuilder mb, FacadeFrame fr, Opening o)
        {
            float top = o.sill + o.height, w = 0.1f;
            float bot = o.kind == OpeningKind.Door ? o.sill : o.sill - 0.05f;
            // flat casings with a raised backband along their outer edges
            WallMesher.Panel(mb, fr.p0, fr.u, fr.n, o.U0 - w, o.U0, bot, top, 0.022f, "R_Trim", false, 0.004f);
            WallMesher.Panel(mb, fr.p0, fr.u, fr.n, o.U1, o.U1 + w, bot, top, 0.022f, "R_Trim", false, 0.004f);
            WallMesher.Panel(mb, fr.p0, fr.u, fr.n, o.U0 - w - 0.022f, o.U0 - w + 0.012f, bot, top + 0.15f, 0.036f, "R_Trim", false, 0.006f);
            WallMesher.Panel(mb, fr.p0, fr.u, fr.n, o.U1 + w - 0.012f, o.U1 + w + 0.022f, bot, top + 0.15f, 0.036f, "R_Trim", false, 0.006f);
            // head: frieze board under a drip cap
            WallMesher.Panel(mb, fr.p0, fr.u, fr.n, o.U0 - w - 0.022f, o.U1 + w + 0.022f, top, top + 0.15f, 0.026f, "R_Trim", false, 0.004f);
            WallMesher.Panel(mb, fr.p0, fr.u, fr.n, o.U0 - w - 0.05f, o.U1 + w + 0.05f, top + 0.15f, top + 0.19f, 0.048f, "R_Trim", true, 0.009f);
            if (o.kind != OpeningKind.Door)
            {
                // stool (sloped sill) and apron
                WallMesher.Panel(mb, fr.p0, fr.u, fr.n, o.U0 - w - 0.035f, o.U1 + w + 0.035f, o.sill - 0.05f, o.sill, 0.055f, "R_Trim", true, 0.009f);
                WallMesher.Panel(mb, fr.p0, fr.u, fr.n, o.U0 - w + 0.02f, o.U1 + w - 0.02f, o.sill - 0.17f, o.sill - 0.05f, 0.022f, "R_Trim", true, 0.004f);
            }
        }

        /// <summary>
        /// Aluminum triple-track storm window in the opening, in front of the sashes: a mill-finish
        /// frame with its own meeting rail (the glass itself stays implied).
        /// </summary>
        static void Storm(MeshBuilder mb, FacadeFrame fr, Opening o, bool siding)
        {
            float d = siding ? -0.006f : 0.028f;          // behind the wall face on brick (in the reveal), on the casing line on siding
            float a = o.U0 + 0.012f, b = o.U1 - 0.012f, y0 = o.sill + 0.01f, y1 = o.sill + o.height - 0.012f;
            const float m = 0.034f;
            void Bar(float u0, float u1, float ya, float yb) =>
                mb.BevelBlock(fr.p0, fr.u, Vector3.up, fr.n, new Vector3(u0, ya, -d - 0.018f), new Vector3(u1, yb, -d), 0.004f, "M_Aluminum_Mill", false, true, true);
            Bar(a, b, y0, y0 + m * 1.4f);
            Bar(a, b, y1 - m, y1);
            Bar(a, a + m, y0, y1);
            Bar(b - m, b, y0, y1);
            float mid = o.sill + o.height * 0.52f;
            Bar(a, b, mid - 0.018f, mid + 0.018f);
            if (o.family.StartsWith("DH2") || o.family.StartsWith("PIC3"))
            {
                // one storm unit per sash: a mullion down the middle
                float c = (o.U0 + o.U1) * 0.5f;
                Bar(c - 0.02f, c + 0.02f, y0, y1);
            }
        }

        /// <summary>Paneled shutters either side of a window (Colonials).</summary>
        static void Shutters(MeshBuilder mb, FacadeFrame fr, Opening o)
        {
            float sw = Mathf.Min(0.5f, o.width * 0.5f);
            float top = o.sill + o.height;
            foreach (var side in new[] { -1, 1 })
            {
                float a = side < 0 ? o.U0 - 0.07f - sw : o.U1 + 0.07f;
                float b = a + sw;
                WallMesher.Panel(mb, fr.p0, fr.u, fr.n, a, b, o.sill, top, 0.03f, "R_Shutter", true, 0.004f);
                // raised panels: two rails and a center stile suggestion
                float h3 = (top - o.sill) / 3f;
                WallMesher.Panel(mb, fr.p0, fr.u, fr.n, a + 0.04f, b - 0.04f, o.sill + h3 - 0.03f, o.sill + h3 + 0.03f, 0.042f, "R_Shutter");
                WallMesher.Panel(mb, fr.p0, fr.u, fr.n, a + 0.04f, b - 0.04f, o.sill + 2f * h3 - 0.03f, o.sill + 2f * h3 + 0.03f, 0.042f, "R_Shutter");
            }
        }

        static void Lintel(MeshBuilder mb, FacadeFrame fr, Opening o)
        {
            float top = o.sill + o.height;
            WallMesher.Panel(mb, fr.p0, fr.u, fr.n, o.U0 - 0.1f, o.U1 + 0.1f, top, top + 0.2f, 0.024f, "R_Accent", true, 0.009f);
        }

        static Transform Group(Transform parent, string name)
        {
            var t = parent.Find(name);
            if (t == null)
            {
                t = new GameObject(name).transform;
                t.SetParent(parent, false);
            }
            return t;
        }

        static void Backdrop(MeshBuilder mb, FacadeFrame fr, Opening o, string slot, float depth)
        {
            Vector3 a = Local(fr, o.U0, o.sill) - fr.n * depth;
            Vector3 b = Local(fr, o.U1, o.sill) - fr.n * depth;
            Vector3 c = Local(fr, o.U1, o.sill + o.height) - fr.n * depth;
            Vector3 d = Local(fr, o.U0, o.sill + o.height) - fr.n * depth;
            mb.QuadUV(a, b, c, d, new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1), slot, fr.n);
            // dark reveal box behind the frame so nothing shows through
            Vector3 inset = -fr.n * 0.001f;
            mb.QuadUV(a + inset, a + fr.n * (depth - 0.2f), d + fr.n * (depth - 0.2f), d + inset, Vector2.zero, Vector2.zero, Vector2.one * 0.02f, Vector2.one * 0.02f, "M_Interior_Dark", fr.u);
            mb.QuadUV(b + inset, b + fr.n * (depth - 0.2f), c + fr.n * (depth - 0.2f), c + inset, Vector2.zero, Vector2.zero, Vector2.one * 0.02f, Vector2.one * 0.02f, "M_Interior_Dark", -fr.u);
            mb.QuadUV(d + inset, c + inset, c + fr.n * (depth - 0.2f), d + fr.n * (depth - 0.2f), Vector2.zero, Vector2.zero, Vector2.one * 0.02f, Vector2.one * 0.02f, "M_Interior_Dark", Vector3.down);
        }

        static void BuildAccents(MeshBuilder mb, HousePlan h, Facade f, FacadeFrame fr)
        {
            if (f != Facade.Front || h.accent == "none") return;
            if (h.accent == "wainscot")
            {
                foreach (var o in h.openings)
                    if (o.facade == f && o.room == "living")
                        WallMesher.Panel(mb, fr.p0, fr.u, fr.n, Mathf.Max(0.2f, o.U0 - 0.2f), Mathf.Min(fr.length - 0.2f, o.U1 + 0.2f), h.foundationTop, o.sill - 0.10f, 0.03f, "R_Accent", false, 0.007f);
            }
            else if (h.accent == "entry")
            {
                foreach (var o in h.openings)
                {
                    if (o.facade != f || o.family != "DOOR_FRONT") continue;
                    float u0 = o.U0 - 0.5f, u1 = o.U1 + 0.5f;
                    foreach (var w in h.openings)
                    {
                        if (w == o || w.facade != f || w.kind == OpeningKind.Basement) continue;
                        if (w.U1 <= o.U0) u0 = Mathf.Max(u0, w.U1 + 0.2f);
                        if (w.U0 >= o.U1) u1 = Mathf.Min(u1, w.U0 - 0.2f);
                    }
                    float top = o.sill + o.height + 0.4f;
                    WallMesher.Panel(mb, fr.p0, fr.u, fr.n, u0, o.U0, h.foundationTop, top, 0.03f, "R_Accent", false, 0.007f);
                    WallMesher.Panel(mb, fr.p0, fr.u, fr.n, o.U1, u1, h.foundationTop, top, 0.03f, "R_Accent", false, 0.007f);
                    WallMesher.Panel(mb, fr.p0, fr.u, fr.n, o.U0, o.U1, o.sill + o.height, top, 0.03f, "R_Accent", false, 0.007f);
                }
            }
            else if (h.accent == "watertable")
            {
                float v0 = h.ffl - 0.14f, v1 = h.ffl + 0.02f;
                var cuts = new List<(float, float)>();
                foreach (var o in h.openings)
                    if (o.facade == f && o.sill < v1 && o.sill + o.height > v0) cuts.Add((o.U0 - 0.02f, o.U1 + 0.02f));
                cuts.Sort((a, b) => a.Item1.CompareTo(b.Item1));
                float u = 0f;
                foreach (var c in cuts)
                {
                    if (c.Item1 - u > 0.05f) WallMesher.Panel(mb, fr.p0, fr.u, fr.n, u, c.Item1, v0, v1, 0.035f, "R_Accent", true, 0.008f);
                    u = Mathf.Max(u, c.Item2);
                }
                if (fr.length - u > 0.05f) WallMesher.Panel(mb, fr.p0, fr.u, fr.n, u, fr.length, v0, v1, 0.035f, "R_Accent", true, 0.008f);
            }
        }

        static void BuildStoop(HousePlan h, StoopPlan st, Transform parent, KitSpawner kit)
        {
            if (!st.enabled || string.IsNullOrEmpty(st.piece)) return;
            var fr = Frame(h, st.facade);
            var rot = Facing(fr);
            var stoop = kit.Spawn(st.piece, parent, Local(fr, st.u, 0f), rot);
            if (stoop == null) return;
            var piece = kit.Piece(st.piece);
            string depthCm = DetroitDims.Cm(piece.MetaFloat("depth", 1.4f));
            void AtSocket(string socket, string id)
            {
                if (KitSpawner.SocketPose(piece, stoop.transform, socket, out var wp, out var wr))
                    kit.Spawn(id, parent, parent.InverseTransformPoint(wp), Quaternion.Inverse(parent.rotation) * wr);
            }
            if (piece.MetaString("kind") == "SideParallel")
            {
                if (st.railLeft) AtSocket("rail_front", "DHB_Rail_Iron_Edge_L120");
            }
            else
            {
                if (st.railLeft) AtSocket("rail_land_l", "DHB_Rail_Iron_Landing_D" + depthCm);
                if (st.railRight) AtSocket("rail_land_r", "DHB_Rail_Iron_Landing_D" + depthCm);
                if (st.stairRailLeft) AtSocket("rail_stair_l", "DHB_Rail_Iron_Stair_R" + st.risers);
                if (st.stairRailRight) AtSocket("rail_stair_r", "DHB_Rail_Iron_Stair_R" + st.risers);
            }
            if (st.cover == "canopy" && !string.IsNullOrEmpty(st.coverPiece))
            {
                kit.Spawn(st.coverPiece, parent, Local(fr, st.u, h.ffl + DetroitDims.HeadLine + DetroitDims.CanopyAboveHead), rot);
                AtSocket("col_l", "DHB_Column_Iron_H255");
                AtSocket("col_r", "DHB_Column_Iron_H255");
            }
            else if (st.cover == "awning" && !string.IsNullOrEmpty(st.coverPiece))
            {
                kit.Spawn(st.coverPiece, parent, Local(fr, st.u, h.ffl + DetroitDims.HeadLine), rot);
            }
        }

        static void BuildDownspout(Transform parent, KitSpawner kit, FacadeFrame fr, float u, float gutterBottom, float overhang)
        {
            var rot = Facing(fr);
            string top = overhang <= 0.35f ? "DHB_Downspout_Top_O030" : overhang <= 0.5f ? "DHB_Downspout_Top_O045" : "DHB_Downspout_Top_O060";
            float rise = kit.Piece(top)?.MetaFloat("rise", 0.35f) ?? 0.35f;
            float joint = gutterBottom - rise;
            const float bottomJoint = 0.30f;
            var g = new GameObject("Downspout").transform;
            g.SetParent(parent, false);
            kit.Spawn(top, g, Local(fr, u, joint), rot, null, null, null, false);
            kit.Spawn("DHB_Downspout_L100", g, Local(fr, u, bottomJoint), rot, new Vector3(1f, Mathf.Max(0.1f, joint - bottomJoint), 1f), null, null, false);
            kit.Spawn("DHB_Downspout_Bottom", g, Local(fr, u, bottomJoint), rot, null, null, null, false);
            kit.Spawn("DHB_SplashBlock", g, Local(fr, u, 0.005f), rot, null, null, null, false);
        }

        static void BuildNumbers(Transform parent, KitSpawner kit, FacadeFrame fr, float u, float height, int number)
        {
            string s = number.ToString();
            float adv = 0.085f;
            float start = u - (s.Length - 1) * adv * 0.5f;
            var rot = Facing(fr);
            var g = new GameObject("HouseNumbers").transform;
            g.SetParent(parent, false);
            for (int i = 0; i < s.Length; i++)
                kit.Spawn("DHB_Digit_" + s[i], g, Local(fr, start + i * adv, height), rot, null, null, null, false);
        }

        static void PlaceOnRoof(Transform parent, KitSpawner kit, HousePlan h, string id, float x, float z)
        {
            float y = RanchPlanner.RoofHeightAt(h, x, z);
            // slope normal: derivative of the height field
            float e = 0.05f;
            float dx = (RanchPlanner.RoofHeightAt(h, x + e, z) - RanchPlanner.RoofHeightAt(h, x - e, z)) / (2 * e);
            float dz = (RanchPlanner.RoofHeightAt(h, x, z + e) - RanchPlanner.RoofHeightAt(h, x, z - e)) / (2 * e);
            var n = new Vector3(-dx, 1f, -dz).normalized;
            var rot = Quaternion.FromToRotation(Vector3.up, n);
            kit.Spawn(id, parent, new Vector3(x, y - 0.01f, z), rot, null, null, null, false);
        }
    }
}
