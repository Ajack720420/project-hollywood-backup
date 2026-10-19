using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    /// <summary>
    /// Front porches of the older Detroit houses, procedural so any width and height fits: brick
    /// foundation skirt, concrete (or painted wood) floor, steps with brick cheek walls, supports
    /// (massive brick piers, tapered Craftsman columns on brick piers, square or round columns),
    /// brick knee walls or balustrades, beams + beadboard ceiling, and the porch roof (half-hip,
    /// shed, gable, flat) or none where the main roof sweeps over it. Two-flats get a second deck.
    /// House-local coordinates: the porch spans x0..x1 and z from -depth to the front wall (z = 0).
    /// </summary>
    public static class PorchBuilder
    {
        const float Tread = DetroitDims.Tread;
        const float BeamH = 0.3f;
        const float BeamD = 0.26f;
        const float Over = 0.3f;

        public static void Build(Transform parent, HousePlan h, KitSpawner kit)
        {
            // (enclosed porches spawn their storm door under `parent`)
            var pc = h.porch;
            if (pc == null || !pc.enabled) return;
            var mb = new MeshBuilder();
            var roof = new MeshBuilder();
            float x0 = pc.x0, x1 = pc.x1, zF = -pc.depth, fy = pc.floorY;
            float s = pc.pierSize;

            // foundation skirt (brick, or lattice between the piers of a frame porch) + floor slab
            if (pc.skirt == "lattice")
            {
                float ly1 = fy - 0.12f;
                mb.Box(new Vector3(x0 + 0.08f, 0f, zF + 0.45f), new Vector3(x1 - 0.08f, ly1, -0.02f), "M_Interior_Dark", false, false);
                LatticePanel(mb, new Vector3(x0, 0f, zF + 0.03f), Vector3.right, Vector3.back, x1 - x0, ly1);
                LatticePanel(mb, new Vector3(x0 + 0.03f, 0f, -0.02f), Vector3.back, Vector3.left, -0.02f - zF - 0.03f, ly1);
                LatticePanel(mb, new Vector3(x1 - 0.03f, 0f, zF + 0.03f), Vector3.forward, Vector3.right, -0.02f - zF - 0.03f, ly1);
            }
            else mb.Box(new Vector3(x0, 0f, zF), new Vector3(x1, fy - 0.12f, -0.02f), "R_Brick", false, false);
            mb.BevelBox(new Vector3(x0 - 0.05f, fy - 0.12f, zF - 0.06f), new Vector3(x1 + 0.05f, fy, 0f), 0.014f, pc.floorSlot, true, true);

            // steps (+ brick cheek walls with sloped limestone caps)
            float sw = pc.stepsWidth, sx0 = pc.stepsX - sw * 0.5f, sx1 = pc.stepsX + sw * 0.5f;
            int n = Mathf.Max(2, pc.risers);
            float rh = fy / n;
            float run = (n - 1) * Tread;
            for (int i = 1; i < n; i++)
                mb.BevelBox(new Vector3(sx0, -0.02f, zF - i * Tread - 0.02f), new Vector3(sx1, fy - i * rh, zF - (i - 1) * Tread), 0.014f, "R_Concrete", false, true);
            float gap0 = sx0, gap1 = sx1;
            if (pc.cheeks)
            {
                float topBack = pc.rail == "knee" ? fy + pc.railH : fy + 0.3f;
                float topFront = Mathf.Max(0.5f, rh * 3f);
                foreach (var side in new[] { -1, 1 })
                {
                    float cx0 = side < 0 ? sx0 - 0.3f : sx1, cx1 = side < 0 ? sx0 : sx1 + 0.3f;
                    mb.SlopedBlock(cx0, cx1, zF, zF - run - 0.05f, 0f, topBack, topFront, "R_Brick", false);
                    mb.SlopedSlab(cx0 - 0.03f, cx1 + 0.03f, zF + 0.02f, zF - run - 0.09f, topBack, topFront, 0.07f, "R_Accent");
                }
                gap0 = sx0 - 0.3f;
                gap1 = sx1 + 0.3f;
            }

            // rails: front (minus the steps opening, or just a door on an enclosed porch) and both sides
            float zc = zF + 0.14f;
            if (pc.enclosed) { gap0 = pc.stepsX - 0.55f; gap1 = pc.stepsX + 0.55f; }
            if (gap0 - x0 > 0.05f) Rail(mb, pc.rail, new Vector3(x0, fy, zc), new Vector3(gap0, fy, zc), pc.railH);
            if (x1 - gap1 > 0.05f) Rail(mb, pc.rail, new Vector3(gap1, fy, zc), new Vector3(x1, fy, zc), pc.railH);
            Rail(mb, pc.rail, new Vector3(x0 + 0.14f, fy, zF + s * 0.5f), new Vector3(x0 + 0.14f, fy, -0.02f), pc.railH);
            Rail(mb, pc.rail, new Vector3(x1 - 0.14f, fy, zF + s * 0.5f), new Vector3(x1 - 0.14f, fy, -0.02f), pc.railH);

            // supports, beams, ceiling
            foreach (var px in pc.posts) Support(mb, pc.support, px, zF, s, 0f, fy, fy + pc.railH, pc.beamY);
            Beams(mb, x0, x1, zF, 0f, pc.beamY);
            if (pc.enclosed) Enclosure(mb, pc, zF, fy, parent, kit);

            // iron handrails up the steps
            if (pc.stairRails > 0)
            {
                float yb = fy - (n - 1) * rh;
                float zBot = zF - run + 0.12f, zTop = zF + 0.1f;
                if ((pc.stairRails & 1) != 0) StairRail(mb, sx0 + 0.07f, zTop, zBot, fy, yb);
                if ((pc.stairRails & 2) != 0) StairRail(mb, sx1 - 0.07f, zTop, zBot, fy, yb);
            }

            // roof
            float top = pc.beamY + BeamH;
            RoofMesher.Result res = null;
            switch (pc.roof)
            {
                case "engaged":
                    break;
                case "halfhip":
                    res = RoofMesher.HalfHip(roof, x0 - Over, x1 + Over, zF - Over, pc.roofBack, top + DetroitDims.FasciaHeight, pc.roofPitch, x0, x1, zF);
                    break;
                case "shed":
                    res = RoofMesher.Shed(roof, x0 - Over, x1 + Over, zF - Over, pc.roofBack, top + DetroitDims.FasciaHeight, pc.roofPitch, x0, x1, zF);
                    break;
                case "gable":
                {
                    var rp = new RoofPlan { type = "gable", pitch = pc.roofPitch, overhang = Over, rake = 0.2f, ridgeAlongX = false };
                    var ends = new[]
                    {
                        new RoofMesher.GableEnd { p0 = new Vector3(0f, 0f, zF), uDir = Vector3.right, n = Vector3.back, uStart = x0, uEnd = x1, slot = pc.pediment },
                        new RoofMesher.GableEnd { skip = true },
                    };
                    res = RoofMesher.Build(roof, x1 - x0, Mathf.Max(0.5f, pc.roofBack - zF), top, rp, pc.pediment, 0f, 0f, x0, zF, ends);
                    if (pc.braces)
                    {
                        // Craftsman knee braces under the pediment's rakes
                        float yE = top + DetroitDims.FasciaHeight, half = (x1 - x0) * 0.5f;
                        foreach (float bx in new[] { x0 + 0.3f, (x0 + x1) * 0.5f, x1 - 0.3f })
                        {
                            float d = Mathf.Min(bx - x0, x1 - bx);
                            float soffit = yE - 0.18f + (Mathf.Min(d, half) + Over) * pc.roofPitch;
                            float drop = Mathf.Min(0.55f, soffit - top - 0.04f);
                            if (drop < 0.22f) continue;
                            DetailMesher.KneeBrace(mb, new Vector3(bx, soffit + 0.01f, zF), Vector3.back, rp.rake + 0.02f, drop, 0.08f, "R_Trim");
                        }
                    }
                    break;
                }
                default:   // flat (also the floor of a second deck)
                    FlatDeck(roof, x0, x1, zF, top, pc.upper ? pc.upperFloorY : top + 0.22f, pc.upper ? "R_PorchFloor" : "M_Asphalt_Drive");
                    break;
            }
            if (res != null) RoofMesher.Gutters(roof, res);

            // second deck (two-flats)
            if (pc.upper)
            {
                float uf = pc.upperFloorY;
                float us = Mathf.Min(s, 0.34f);
                foreach (var px in pc.posts) Support(mb, pc.upperSupport, px, zF, us, uf, uf, uf + 0.9f, pc.upperBeamY);
                Rail(mb, pc.upperRail, new Vector3(x0, uf, zc), new Vector3(x1, uf, zc), 0.9f);
                Rail(mb, pc.upperRail, new Vector3(x0 + 0.14f, uf, zF + us * 0.5f), new Vector3(x0 + 0.14f, uf, -0.02f), 0.9f);
                Rail(mb, pc.upperRail, new Vector3(x1 - 0.14f, uf, zF + us * 0.5f), new Vector3(x1 - 0.14f, uf, -0.02f), 0.9f);
                Beams(mb, x0, x1, zF, 0f, pc.upperBeamY);
                float utop = pc.upperBeamY + BeamH;
                if (pc.upperRoof == "halfhip")
                {
                    var r2 = RoofMesher.HalfHip(roof, x0 - Over, x1 + Over, zF - Over, 0f, utop + DetroitDims.FasciaHeight, 0.2f, x0, x1, zF);
                    RoofMesher.Gutters(roof, r2);
                }
                else FlatDeck(roof, x0, x1, zF, utop, utop + 0.2f, "M_Asphalt_Drive");
            }

            kit.MeshObject("Porch", parent, mb, null, true);
            kit.MeshObject("PorchRoof", parent, roof, null, true);
        }

        /// <summary>One porch support at x on the front edge (zF): from y0 (grade or the upper deck) to the beam.</summary>
        static void Support(MeshBuilder mb, string kind, float x, float zF, float s, float y0, float fy, float capY, float beamY)
        {
            float h = s * 0.5f;
            float zc = zF + h;
            void Sq(float half, float ya, float yb, string slot, bool top = true) =>
                mb.BevelBox(new Vector3(x - half, ya, zc - half), new Vector3(x + half, yb, zc + half), 0.007f, slot, false, top);
            void Stone(float grow, float ya, float yb) =>
                mb.BevelBox(new Vector3(x - h - grow, ya, zF - grow), new Vector3(x + h + grow, yb, zF + s + grow), 0.012f, "R_Accent", false, true);
            void Corbel(float grow, float ya, float yb) =>
                mb.Box(new Vector3(x - h - grow, ya, zF - grow), new Vector3(x + h + grow, yb, zF + s + grow), "R_Brick", true, false);
            switch (kind)
            {
                case "brickPier":
                    if (y0 < 0.05f) Stone(0.03f, y0 - 0.02f, y0 + 0.12f);
                    mb.Box(new Vector3(x - h, y0, zF), new Vector3(x + h, beamY - 0.26f, zF + s), "R_Brick", false, false);
                    Stone(0.03f, capY - 0.02f, capY + 0.06f);
                    // head: two corbelled brick courses under a dressed stone cap
                    Corbel(0.02f, beamY - 0.26f, beamY - 0.19f);
                    Corbel(0.04f, beamY - 0.19f, beamY - 0.12f);
                    Stone(0.065f, beamY - 0.12f, beamY);
                    break;
                case "pierColumn":
                case "pierSquare":
                {
                    mb.Box(new Vector3(x - h, y0, zF), new Vector3(x + h, capY - 0.07f, zF + s), "R_Brick", false, false);
                    Corbel(0.018f, capY - 0.07f, capY);
                    Stone(0.045f, capY, capY + 0.1f);
                    float c0 = capY + 0.1f;
                    float hb = kind == "pierColumn" ? Mathf.Min(0.19f, h - 0.04f) : 0.12f;
                    float ht = kind == "pierColumn" ? hb * 0.66f : 0.12f;
                    // plinth + base mould, tapered shaft, capital (necking, cap board, crown)
                    Sq(hb + 0.03f, c0, c0 + 0.13f, "R_Trim");
                    Sq(hb + 0.012f, c0 + 0.13f, c0 + 0.17f, "R_Trim");
                    float st = beamY - 0.26f, sb = c0 + 0.17f;
                    float full = Mathf.Max(0.1f, st - c0);
                    float hbs = Mathf.Lerp(hb, ht, (sb - c0) / full);
                    mb.Frustum(new Vector3(x, sb, zc), hbs, ht, st - sb, "R_Trim", false);
                    Sq(ht + 0.012f, st, st + 0.035f, "R_Trim");
                    Sq(ht + 0.028f, st + 0.035f, st + 0.155f, "R_Trim");
                    Sq(ht + 0.05f, st + 0.155f, st + 0.2f, "R_Trim");
                    Sq(ht + 0.03f, st + 0.2f, beamY, "R_Trim");
                    break;
                }
                case "round":
                {
                    // Tuscan: plinth, torus + fillet, tapered shaft, astragal, echinus, abacus
                    Sq(0.2f, fy, fy + 0.06f, "R_Trim");
                    mb.Cylinder(new Vector3(x, fy + 0.06f, zc), 0.175f, 0.17f, 0.05f, 18, "R_Trim", true);
                    mb.Cylinder(new Vector3(x, fy + 0.11f, zc), 0.152f, 0.15f, 0.03f, 18, "R_Trim", true);
                    float st = beamY - 0.26f;
                    mb.Cylinder(new Vector3(x, fy + 0.14f, zc), 0.14f, 0.117f, st - (fy + 0.14f), 18, "R_Trim", false);
                    mb.Cylinder(new Vector3(x, st, zc), 0.128f, 0.128f, 0.03f, 18, "R_Trim", true);
                    mb.Cylinder(new Vector3(x, st + 0.03f, zc), 0.116f, 0.116f, 0.06f, 18, "R_Trim", false);
                    mb.Cylinder(new Vector3(x, st + 0.09f, zc), 0.118f, 0.165f, 0.07f, 18, "R_Trim", true);
                    Sq(0.175f, st + 0.16f, beamY - 0.03f, "R_Trim");
                    Sq(0.15f, beamY - 0.03f, beamY, "R_Trim");
                    break;
                }
                default:   // square wood post: base block + cap with mouldings
                    Sq(0.12f, fy, fy + 0.2f, "R_Trim");
                    Sq(0.104f, fy + 0.2f, fy + 0.23f, "R_Trim");
                    Sq(0.09f, fy + 0.23f, beamY - 0.16f, "R_Trim", false);
                    Sq(0.104f, beamY - 0.16f, beamY - 0.13f, "R_Trim");
                    Sq(0.12f, beamY - 0.13f, beamY - 0.03f, "R_Trim");
                    Sq(0.135f, beamY - 0.03f, beamY, "R_Trim");
                    break;
            }
        }

        /// <summary>
        /// Wrought-iron handrail up one side of the steps: newel posts on the bottom step and the
        /// porch floor, a sloped top rail and bottom rail following the nosings, square pickets.
        /// </summary>
        static void StairRail(MeshBuilder mb, float x, float zTop, float zBot, float yTop, float yBot)
        {
            const float h = 0.86f;
            mb.BevelBox(new Vector3(x - 0.022f, yBot, zBot - 0.022f), new Vector3(x + 0.022f, yBot + h + 0.06f, zBot + 0.022f), 0.005f, "R_Iron", false, true);
            mb.BevelBox(new Vector3(x - 0.022f, yTop, zTop - 0.022f), new Vector3(x + 0.022f, yTop + h + 0.06f, zTop + 0.022f), 0.005f, "R_Iron", false, true);
            mb.BevelBox(new Vector3(x - 0.03f, yBot + h + 0.06f, zBot - 0.03f), new Vector3(x + 0.03f, yBot + h + 0.08f, zBot + 0.03f), 0.006f, "R_Iron", true, true);
            mb.BevelBox(new Vector3(x - 0.03f, yTop + h + 0.06f, zTop - 0.03f), new Vector3(x + 0.03f, yTop + h + 0.08f, zTop + 0.03f), 0.006f, "R_Iron", true, true);
            Vector3 a = new Vector3(x, yBot + h, zBot), b = new Vector3(x, yTop + h, zTop);
            Vector3 a2 = new Vector3(x, yBot + 0.1f, zBot), b2 = new Vector3(x, yTop + 0.1f, zTop);
            Bar3(mb, a, b, 0.024f, 0.034f, "R_Iron");
            Bar3(mb, a2, b2, 0.016f, 0.02f, "R_Iron");
            int n = Mathf.Max(2, Mathf.RoundToInt(Vector3.Distance(a, b) / 0.115f));
            for (int i = 1; i < n; i++)
            {
                float t = i / (float)n;
                Vector3 p = Vector3.Lerp(a2, b2, t), q = Vector3.Lerp(a, b, t);
                mb.Box(new Vector3(p.x - 0.0065f, p.y, p.z - 0.0065f), new Vector3(p.x + 0.0065f, q.y, p.z + 0.0065f), "R_Iron");
            }
        }

        /// <summary>A bar of width w (sideways) and height ht between two points (sloped rails).</summary>
        static void Bar3(MeshBuilder mb, Vector3 a, Vector3 b, float w, float ht, string slot)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 1e-3f) return;
            var rot = Quaternion.LookRotation(d / len, Vector3.up);
            mb.OrientedBox((a + b) * 0.5f, new Vector3(w * 0.5f, ht * 0.5f, len * 0.5f + 0.01f), rot, slot, true);
        }

        /// <summary>
        /// Enclosed porch: glazing between the supports above the knee walls (front and both sides),
        /// divided into sash-sized lites with a meeting rail, and a glazed storm door at the steps.
        /// </summary>
        static void Enclosure(MeshBuilder mb, PorchPlan pc, float zF, float fy, Transform parent, KitSpawner kit)
        {
            float s = pc.pierSize;
            float y0 = fy + pc.railH + 0.07f, y1 = pc.beamY - 0.01f;
            if (y1 - y0 < 0.6f) return;
            var posts = new List<float>(pc.posts);
            posts.Sort();
            float zc = zF + s * 0.5f;
            // front: between consecutive supports; the steps bay gets a door
            for (int i = 0; i + 1 < posts.Count; i++)
            {
                // run into the supports (hidden inside them) so tapered columns leave no gaps
                float a = posts[i] + 0.1f, b = posts[i + 1] - 0.1f;
                if (b - a < 0.3f) continue;
                if (pc.stepsX > a && pc.stepsX < b)
                {
                    float d0 = pc.stepsX - 0.5f, d1 = pc.stepsX + 0.5f;
                    if (d0 - a > 0.3f) Glazing(mb, new Vector3(a, 0f, zc), Vector3.right, Vector3.back, d0 - a, y0, y1);
                    if (b - d1 > 0.3f) Glazing(mb, new Vector3(d1, 0f, zc), Vector3.right, Vector3.back, b - d1, y0, y1);
                    // door frame + transom over the storm door
                    float head = fy + 2.12f;
                    mb.BevelBox(new Vector3(d0 - 0.06f, fy, zc - 0.05f), new Vector3(d0, y1, zc + 0.05f), 0.006f, "R_Trim", false, true);
                    mb.BevelBox(new Vector3(d1, fy, zc - 0.05f), new Vector3(d1 + 0.06f, y1, zc + 0.05f), 0.006f, "R_Trim", false, true);
                    mb.BevelBox(new Vector3(d0, head, zc - 0.05f), new Vector3(d1, head + 0.07f, zc + 0.05f), 0.006f, "R_Trim", true, true);
                    if (y1 - head > 0.2f) Glazing(mb, new Vector3(d0, 0f, zc), Vector3.right, Vector3.back, d1 - d0, head + 0.07f, y1);
                    kit.Spawn("DHB_Door_Storm_W100", parent, new Vector3(pc.stepsX, fy, zc), Quaternion.LookRotation(Vector3.back), null, null, "PorchDoor");
                }
                else Glazing(mb, new Vector3(a, 0f, zc), Vector3.right, Vector3.back, b - a, y0, y1);
            }
            // sides: from the front corner support back to the house wall
            float sideLen = -zF - s * 0.5f - 0.02f;          // from the wall into the corner support's center
            if (sideLen > 0.3f)
            {
                Glazing(mb, new Vector3(pc.x0 + 0.14f, 0f, -0.02f), Vector3.back, Vector3.left, sideLen, y0, y1);
                Glazing(mb, new Vector3(pc.x1 - 0.14f, 0f, zF + s * 0.5f), Vector3.forward, Vector3.right, sideLen, y0, y1);
            }
        }

        /// <summary>A run of glazing: frame, mullions every ~0.75 m, a meeting rail, glass.</summary>
        static void Glazing(MeshBuilder mb, Vector3 p0, Vector3 uDir, Vector3 n, float length, float y0, float y1)
        {
            Vector3 P(float u, float y, float o) => p0 + uDir * u + Vector3.up * y + n * o;
            void Member(float u0, float u1, float ya, float yb, float depth) =>
                mb.BevelBlock(p0, uDir, Vector3.up, n, new Vector3(u0, ya, -depth), new Vector3(u1, yb, depth), 0.005f, "R_Trim", true, true, true);
            Member(0f, length, y0, y0 + 0.07f, 0.05f);                 // sill
            Member(0f, length, y1 - 0.06f, y1, 0.04f);                 // head
            int bays = Mathf.Max(1, Mathf.RoundToInt(length / 0.75f));
            float bw = length / bays;
            for (int k = 0; k <= bays; k++)
            {
                float u = k * bw;
                Member(Mathf.Max(0f, u - 0.025f), Mathf.Min(length, u + 0.025f), y0 + 0.07f, y1 - 0.06f, 0.035f);
            }
            float meet = y0 + 0.07f + (y1 - y0 - 0.13f) * 0.55f;
            Member(0f, length, meet - 0.02f, meet + 0.02f, 0.03f);
            mb.Quad(P(0f, y0 + 0.07f, 0f), P(length, y0 + 0.07f, 0f), P(length, y1 - 0.06f, 0f), P(0f, y1 - 0.06f, 0f), "M_Glass_Clear", n);
            mb.Quad(P(0f, y0 + 0.07f, 0f), P(length, y0 + 0.07f, 0f), P(length, y1 - 0.06f, 0f), P(0f, y1 - 0.06f, 0f), "M_Glass_Clear", -n);
        }

        /// <summary>Lattice panel under a porch floor: trim frame (rails, end stiles) around diagonal lattice.</summary>
        static void LatticePanel(MeshBuilder mb, Vector3 p0, Vector3 uDir, Vector3 n, float length, float top)
        {
            if (length < 0.2f || top < 0.3f) return;
            Vector3 P(float u, float v) => p0 + uDir * u + Vector3.up * v;
            mb.Quad(P(0f, 0.1f), P(length, 0.1f), P(length, top - 0.1f), P(0f, top - 0.1f), "R_Lattice", n);
            WallMesher.Panel(mb, p0 - n * 0.012f, uDir, n, 0f, length, -0.02f, 0.1f, 0.03f, "R_Trim", true, 0.005f);
            WallMesher.Panel(mb, p0 - n * 0.012f, uDir, n, 0f, length, top - 0.1f, top, 0.03f, "R_Trim", true, 0.005f);
            WallMesher.Panel(mb, p0 - n * 0.012f, uDir, n, 0f, 0.09f, 0.1f, top - 0.1f, 0.03f, "R_Trim", true, 0.005f);
            WallMesher.Panel(mb, p0 - n * 0.012f, uDir, n, length - 0.09f, length, 0.1f, top - 0.1f, 0.03f, "R_Trim", true, 0.005f);
        }

        /// <summary>Brick knee wall with a limestone cap, or a wood/iron balustrade, between a and b (at floor level).</summary>
        static void Rail(MeshBuilder mb, string kind, Vector3 a, Vector3 b, float railH)
        {
            if (kind == "none") return;
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.05f) return;
            bool alongX = Mathf.Abs(d.x) > Mathf.Abs(d.z);
            float y = a.y;
            Vector3 lo = Vector3.Min(a, b), hi = Vector3.Max(a, b);
            if (kind == "knee" || kind == "kneeSided")
            {
                bool sided = kind == "kneeSided";
                const float t = 0.14f;
                Vector3 mn = alongX ? new Vector3(lo.x, y, a.z - t) : new Vector3(a.x - t, y, lo.z);
                Vector3 mx = alongX ? new Vector3(hi.x, y + railH, a.z + t) : new Vector3(a.x + t, y + railH, hi.z);
                mb.Box(mn, mx, sided ? "R_Siding" : "R_Brick", false, false);
                Vector3 grow = alongX ? new Vector3(0.02f, 0f, 0.04f) : new Vector3(0.04f, 0f, 0.02f);
                mb.BevelBox(new Vector3(mn.x, y + railH, mn.z) - grow, new Vector3(mx.x, y + railH + (sided ? 0.05f : 0.07f), mx.z) + grow, 0.012f, sided ? "R_Trim" : "R_Accent", true, true);
                if (sided) mb.BevelBox(new Vector3(mn.x, y, mn.z) - grow * 0.5f, new Vector3(mx.x, y + 0.14f, mx.z) + grow * 0.5f, 0.006f, "R_Trim", false, true);
                return;
            }
            bool iron = kind == "iron";
            string slot = iron ? "R_Iron" : "R_Trim";
            float rw = iron ? 0.018f : 0.045f;
            float bw = iron ? 0.008f : 0.019f;
            float spacing = iron ? 0.12f : 0.11f;
            Bar(mb, lo, hi, alongX, y + railH - (iron ? 0.03f : 0.06f), y + railH, rw, slot);
            Bar(mb, lo, hi, alongX, y + 0.07f, y + (iron ? 0.1f : 0.13f), rw * 0.8f, slot);
            int count = Mathf.Max(1, Mathf.FloorToInt(len / spacing));
            for (int i = 1; i < count; i++)
            {
                Vector3 p = Vector3.Lerp(lo, hi, i / (float)count);
                mb.BevelBox(new Vector3(p.x - bw, y + 0.1f, p.z - bw), new Vector3(p.x + bw, y + railH - 0.03f, p.z + bw), iron ? 0.0f : 0.005f, slot, false, false);
            }
        }

        static void Bar(MeshBuilder mb, Vector3 lo, Vector3 hi, bool alongX, float y0, float y1, float hw, string slot)
        {
            Vector3 mn = alongX ? new Vector3(lo.x, y0, lo.z - hw) : new Vector3(lo.x - hw, y0, lo.z);
            Vector3 mx = alongX ? new Vector3(hi.x, y1, hi.z + hw) : new Vector3(hi.x + hw, y1, hi.z);
            mb.BevelBox(mn, mx, 0.006f, slot, true, true);
        }

        /// <summary>Porch beams (with a cap moulding and a bottom fillet) and the beadboard ceiling.</summary>
        static void Beams(MeshBuilder mb, float x0, float x1, float zF, float zWall, float beamY)
        {
            float yt = beamY + BeamH;
            mb.BevelBox(new Vector3(x0, beamY, zF), new Vector3(x1, yt, zF + BeamD), 0.008f, "R_Trim", true, true);
            mb.BevelBox(new Vector3(x0, beamY, zF + BeamD), new Vector3(x0 + BeamD, yt, zWall), 0.008f, "R_Trim", true, false);
            mb.BevelBox(new Vector3(x1 - BeamD, beamY, zF + BeamD), new Vector3(x1, yt, zWall), 0.008f, "R_Trim", true, false);
            // cap moulding wrapping the front and sides (reads as a bed mould under the roof's soffit)
            mb.BevelBox(new Vector3(x0 - 0.03f, yt - 0.055f, zF - 0.035f), new Vector3(x1 + 0.03f, yt, zF + BeamD), 0.01f, "R_Trim", true, false);
            mb.BevelBox(new Vector3(x0 - 0.03f, yt - 0.055f, zF + BeamD), new Vector3(x0 + 0.01f, yt, zWall), 0.01f, "R_Trim", true, false);
            mb.BevelBox(new Vector3(x1 - 0.01f, yt - 0.055f, zF + BeamD), new Vector3(x1 + 0.03f, yt, zWall), 0.01f, "R_Trim", true, false);
            // bottom fillet
            mb.BevelBox(new Vector3(x0 - 0.012f, beamY, zF - 0.012f), new Vector3(x1 + 0.012f, beamY + 0.035f, zF + BeamD), 0.005f, "R_Trim", true, false);
            // beadboard ceiling (boards run along the porch) with a small cove where it meets the beams and wall
            mb.Quad(new Vector3(x0, yt, zF), new Vector3(x1, yt, zF), new Vector3(x1, yt, zWall), new Vector3(x0, yt, zWall), "R_PorchCeiling", Vector3.down);
            mb.Box(new Vector3(x0 + BeamD, yt - 0.04f, zF + BeamD), new Vector3(x1 - BeamD, yt, zF + BeamD + 0.03f), "R_Trim", true, false);
            mb.Box(new Vector3(x0 + BeamD, yt - 0.04f, zWall - 0.03f), new Vector3(x1 - BeamD, yt, zWall), "R_Trim", true, false);
        }

        static void FlatDeck(MeshBuilder mb, float x0, float x1, float zF, float y0, float y1, string topSlot)
        {
            mb.BevelBox(new Vector3(x0 - 0.1f, y0, zF - 0.1f), new Vector3(x1 + 0.1f, y1, -0.01f), 0.008f, "R_Trim", true, false);
            // crown along the top edge (front and returns) and a small bed moulding under it
            mb.BevelBox(new Vector3(x0 - 0.14f, y1 - 0.06f, zF - 0.14f), new Vector3(x1 + 0.14f, y1 + 0.015f, zF - 0.06f), 0.012f, "R_Trim", true, true);
            mb.BevelBox(new Vector3(x0 - 0.14f, y1 - 0.06f, zF - 0.06f), new Vector3(x0 - 0.06f, y1 + 0.015f, -0.01f), 0.012f, "R_Trim", true, true);
            mb.BevelBox(new Vector3(x1 + 0.06f, y1 - 0.06f, zF - 0.06f), new Vector3(x1 + 0.14f, y1 + 0.015f, -0.01f), 0.012f, "R_Trim", true, true);
            mb.BevelBox(new Vector3(x0 - 0.12f, y0 - 0.025f, zF - 0.12f), new Vector3(x1 + 0.12f, y0 + 0.02f, zF - 0.08f), 0.006f, "R_Trim", true, true);
            mb.Quad(new Vector3(x0 - 0.1f, y1, zF - 0.1f), new Vector3(x1 + 0.1f, y1, zF - 0.1f), new Vector3(x1 + 0.1f, y1, -0.01f), new Vector3(x0 - 0.1f, y1, -0.01f),
                    topSlot, Vector3.up);
        }
    }
}
