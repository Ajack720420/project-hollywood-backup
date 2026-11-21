#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Editor.Expansion;
using UnityEngine;
using UnityEngine.Rendering;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.Editor.HangoutWorld
{
    // A bridge on each road (plan 4.2) and the gate at each road's end (plan 1, 4.4): the stone railway viaduct with a skyline
    // behind it (New York), the rail underpass (Detroit), the covered timber bridge (Cristal Lake), the tunnel into the hills
    // (Freakwood). Each gate's far end is soft glowing mist in front of a dark wall that stops cars; the trigger (MatchStateNetwork.
    // World, by position) is the road's last 12 m inside it. Beside the road just before each gate: the lot where cars wait and
    // people coming back from the map arrive.
    public static partial class HangoutWorldBuilder
    {
        // ---------------------------------------------------------------- bridges
        static void Bridges()
        {
            foreach (var road in W.Roads)
            {
                var b = road.bridge;
                float half = b.span * .5f;
                var c = road.PointAt(b.s); float yaw = road.HeadingAt(b.s);
                var f = road.Forward(b.s); var r = road.Right(b.s);
                float deckW = road.WidthAt(b.s) + 2f * W.Shoulder + 1.2f;
                var parent = Group(bridgesRoot, road.name + " bridge");
                var set = new GeoSet(2f);
                var deckMat = b.kind == W.BridgeKind.Timber ? timber : concrete;
                // Bridge deck soffit & overhanging fascia edge.
                set[deckMat].Box(c - Vector3.up * .72f, new Vector3(deckW, 1.3f, b.span + 12f), yaw);
                set[b.kind == W.BridgeKind.Timber ? timber : darkStone].Box(c - Vector3.up * .12f, new Vector3(deckW + .4f, .22f, b.span + 12.2f), yaw);

                // Under-deck longitudinal stringer beams (concrete on concrete arch bridges, timber on timber, steel on truss/overpass).
                var girderMat = b.kind == W.BridgeKind.Timber ? timber : b.kind == W.BridgeKind.Arch ? concrete : steel;
                foreach (float rx in new[] { -.38f, -.13f, .13f, .38f })
                    set[girderMat].Box(c + r * (deckW * rx) - Vector3.up * 1.55f, new Vector3(.34f, .55f, b.span + 8f), yaw);

                // On Detroit's rail overpass, dress both deck sides with riveted steel plate-girders and vertical web stiffeners.
                if (b.kind == W.BridgeKind.Overpass)
                {
                    foreach (int side in new[] { -1, 1 })
                    {
                        var gp = c + r * side * (deckW * .5f + .16f) - Vector3.up * .78f;
                        set[steel].Box(gp, new Vector3(.28f, 1.52f, b.span + 10f), yaw);
                        set[iron].Box(gp + Vector3.up * .76f, new Vector3(.42f, .14f, b.span + 10.2f), yaw);
                        set[iron].Box(gp - Vector3.up * .76f, new Vector3(.42f, .14f, b.span + 10.2f), yaw);
                        for (float u = -half - 4f; u <= half + 4.1f; u += 3.5f)
                            set[iron].Box(gp + f * u + r * side * .15f, new Vector3(.12f, 1.44f, .14f), yaw);
                    }
                }

                foreach (int side in new[] { -1, 1 })
                {
                    var p = c + r * side * (deckW * .5f - .2f);
                    if (b.kind == W.BridgeKind.Timber)
                    {
                        // Timber wheel-guard kerb, chamfered posts with iron bolt straps, double rails & cap rail.
                        set[timber].Box(p - r * side * .25f + Vector3.up * .14f, new Vector3(.28f, .24f, b.span + 12f), yaw);
                        for (float u = -half - 6f; u <= half + 6f; u += 2.5f)
                        {
                            set[timber].Box(p + f * u + Vector3.up * .58f, new Vector3(.22f, 1.18f, .22f), yaw);
                            set[iron].Box(p + f * u + Vector3.up * .20f, new Vector3(.26f, .10f, .26f), yaw);
                        }
                        set[timber].Box(p + Vector3.up * 1.14f, new Vector3(.24f, .14f, b.span + 12.2f), yaw);
                        set[timber].Box(p + Vector3.up * .78f, new Vector3(.12f, .14f, b.span + 12f), yaw);
                        set[timber].Box(p + Vector3.up * .42f, new Vector3(.12f, .14f, b.span + 12f), yaw);
                    }
                    else
                    {
                        // Concrete jersey/parapet barrier with coping cap and steel top rail + stanchions.
                        set[concrete].Box(p + Vector3.up * .48f, new Vector3(.42f, .96f, b.span + 12f), yaw);
                        set[darkStone].Box(p + Vector3.up * .99f, new Vector3(.50f, .12f, b.span + 12.2f), yaw);
                        set[steel].Box(p + Vector3.up * 1.32f, new Vector3(.10f, .09f, b.span + 12f), yaw);
                        for (float u = -half - 5f; u <= half + 5f; u += 4f)
                            set[iron].Box(p + f * u + Vector3.up * 1.16f, new Vector3(.08f, .32f, .08f), yaw);
                    }
                    // Architectural corner approach pylons framing both ends of the bridge parapet (strictly outside traffic).
                    foreach (int end in new[] { -1, 1 })
                    {
                        var py = p + r * side * .22f + f * end * (half + 6.0f);
                        if (b.kind == W.BridgeKind.Timber)
                        {
                            set[stone].Box(py + Vector3.up * .85f, new Vector3(.95f, 1.85f, .95f), yaw);
                            set[darkStone].Box(py + Vector3.up * 1.82f, new Vector3(1.12f, .18f, 1.12f), yaw);
                            set[iron].Box(py + Vector3.up * 2.15f, new Vector3(.34f, .50f, .34f), yaw);
                            set[glowSignSoft].Box(py + Vector3.up * 2.12f, new Vector3(.24f, .30f, .24f), yaw);
                        }
                        else
                        {
                            float pyH = b.kind == W.BridgeKind.Arch ? 2.55f : 1.95f;
                            set[concrete].Box(py + Vector3.up * (pyH * .5f), new Vector3(.95f, pyH, 1.15f), yaw);
                            set[darkStone].Box(py + Vector3.up * (pyH + .08f), new Vector3(1.12f, .20f, 1.32f), yaw);
                            set[iron].Box(py + Vector3.up * (pyH - .42f) - f * end * .58f, new Vector3(.26f, .32f, .08f), yaw);
                            set[glowWarm].Box(py + Vector3.up * (pyH - .42f) - f * end * .61f, new Vector3(.16f, .20f, .05f), yaw);
                        }
                    }
                    Box(parent, "Bridge parapet", p + Vector3.up * .6f, new Vector3(.45f, 1.2f, b.span + 12f), yaw);
                }

                // Piers down to the valley floor (Arch bridges carry their deck on arch ribs + spandrel columns, not slab piers).
                if (b.kind != W.BridgeKind.Arch)
                {
                    float pierSpacing = b.kind == W.BridgeKind.Timber ? 14f : 26f;
                    for (float u = -half + 14f; u <= half - 14f; u += pierSpacing)
                    {
                        var foot = c + f * u;
                        float ground = Mathf.Min(
                            W.GroundHeight(foot.x, foot.z),
                            Mathf.Min(W.GroundHeight(foot.x + r.x * (deckW * .4f), foot.z + r.z * (deckW * .4f)),
                                      W.GroundHeight(foot.x - r.x * (deckW * .4f), foot.z - r.z * (deckW * .4f)))) - 1.4f;
                        float top = c.y - 1.55f, height = top - ground;
                        if (height < 1f) continue;

                        if (b.kind == W.BridgeKind.Timber)
                        {
                            // Classic 4-pile timber trestle bent with heavy cap beam, longitudinal corbel bolsters, iron tie plates, and diagonal X-bracing.
                            set[timber].Box(new Vector3(foot.x, top - .25f, foot.z), new Vector3(deckW - 1.0f, .52f, .62f), yaw);
                            foreach (float rx in new[] { -.38f, -.13f, .13f, .38f })
                            {
                                set[timber].Box(new Vector3(foot.x, top + .06f, foot.z) + r * (deckW * rx), new Vector3(.40f, .28f, 2.2f), yaw);
                                set[iron].Box(new Vector3(foot.x, top - .25f, foot.z) + r * (deckW * rx), new Vector3(.46f, .58f, .68f), yaw);
                            }
                            float[] xs = { -.40f, -.14f, .14f, .40f };
                            foreach (float rx in xs)
                                set[timber].Cylinder(new Vector3(foot.x, ground, foot.z) + r * (deckW * rx), .26f, height, 8, false, false);
                            // Cross X-bracing timbers across the bent.
                            var bl = new Vector3(foot.x, ground + .8f, foot.z) - r * (deckW * .40f);
                            var br = new Vector3(foot.x, ground + .8f, foot.z) + r * (deckW * .40f);
                            var tl = new Vector3(foot.x, top - .5f, foot.z) - r * (deckW * .40f);
                            var tr = new Vector3(foot.x, top - .5f, foot.z) + r * (deckW * .40f);
                            var d1 = tr - bl; var d2 = tl - br;
                            set[timber].Box((bl + tr) * .5f + f * .22f, new Vector3(.12f, .24f, d1.magnitude), Quaternion.LookRotation(d1.normalized), true, true);
                            set[timber].Box((br + tl) * .5f - f * .22f, new Vector3(.12f, .24f, d2.magnitude), Quaternion.LookRotation(d2.normalized), true, true);
                            Box(parent, "Bridge pier", new Vector3(foot.x, ground + height * .5f, foot.z), new Vector3(deckW - 1.6f, height, 1.2f), yaw);
                        }
                        else
                        {
                            // Concrete bridge pier with stepped footing, shaft, pointed cutwater noses, and bevelled cap beam.
                            float shaftW = deckW - 3.0f;
                            set[concrete].Box(new Vector3(foot.x, ground + height * .5f, foot.z), new Vector3(shaftW, height, 2.2f), yaw);
                            set[darkStone].Box(new Vector3(foot.x, ground + .8f, foot.z), new Vector3(shaftW + 1.4f, 1.8f, 3.2f), yaw);
                            set[concrete].Box(new Vector3(foot.x, top - .45f, foot.z), new Vector3(deckW - 1.2f, .95f, 2.85f), yaw);
                            set[darkStone].Box(new Vector3(foot.x, top - .95f, foot.z), new Vector3(shaftW + .6f, .24f, 2.55f), yaw);
                            foreach (int side in new[] { -1, 1 })
                                set[concrete].Box(new Vector3(foot.x, ground + height * .5f, foot.z) + r * side * (shaftW * .5f), new Vector3(1.5f, height - .9f, 1.5f), yaw + 45f);
                            Box(parent, "Bridge pier", new Vector3(foot.x, ground + height * .5f, foot.z), new Vector3(deckW - 2.2f, height, 2.5f), yaw);
                        }
                    }
                }

                // Grounded abutments anchored firmly down into the actual bank/cliff terrain (including deep canyon slopes & wing walls).
                var abutMat = b.kind == W.BridgeKind.Timber ? stone : concrete;
                foreach (int end in new[] { -1, 1 })
                {
                    var ab = c + f * end * (half + 4.5f);
                    float minG = W.GroundHeight(ab.x, ab.z);
                    foreach (int s2 in new[] { -1, 1 })
                        foreach (float off in new[] { -5.0f, 0f, 5.0f })
                        {
                            var probe = ab + r * s2 * (deckW * .65f) + f * off;
                            minG = Mathf.Min(minG, W.GroundHeight(probe.x, probe.z));
                        }
                    float top = c.y - .45f;
                    float archFloor = b.kind == W.BridgeKind.Arch ? c.y - b.depth * .88f - 4.0f : top - 4.5f;
                    float bottom = Mathf.Min(archFloor, minG - 3.2f);
                    float abH = top - bottom;
                    var abC = new Vector3(ab.x, bottom + abH * .5f, ab.z);
                    set[abutMat].Box(abC, new Vector3(deckW + 2.0f, abH, 8.8f), yaw);
                    set[darkStone].Box(new Vector3(ab.x, top + .05f, ab.z), new Vector3(deckW + 2.4f, .28f, 9.2f), yaw);
                    // Horizontal architectural belt-course bands on tall concrete canyon/river abutments so walls read as cast masonry.
                    if (b.kind != W.BridgeKind.Timber && abH > 6f)
                        for (float by = top - 3.2f; by > bottom + 2.5f; by -= 3.4f)
                            set[darkStone].Box(new Vector3(ab.x, by, ab.z), new Vector3(deckW + 2.25f, .26f, 9.05f), yaw);
                    // Flared wing walls extended full height down into the bank/canyon slope (never stopping partway down a cliff).
                    foreach (int side in new[] { -1, 1 })
                    {
                        var wing = ab + r * side * (deckW * .5f + 2.2f) + f * end * 3.8f;
                        float wTop = c.y - .55f;
                        float wg = Mathf.Min(minG, W.GroundHeight(wing.x, wing.z));
                        float wBot = Mathf.Min(bottom, wg - 2.5f);
                        float wH = b.kind == W.BridgeKind.Arch ? (wTop - wBot) : Mathf.Min(abH, 9.5f);
                        set[abutMat].Box(new Vector3(wing.x, wTop - wH * .5f, wing.z), new Vector3(3.0f, wH, 5.2f), yaw + side * end * 24f);
                        set[darkStone].Box(new Vector3(wing.x, wTop + .04f, wing.z), new Vector3(3.2f, .24f, 5.4f), yaw + side * end * 24f);
                    }
                }

                switch (b.kind)
                {
                    case W.BridgeKind.Truss: Truss(set, c, f, r, yaw, deckW, b.span); break;
                    case W.BridgeKind.Overpass: Railway(parent, set, c - Vector3.up * (b.depth + .1f), r, f, YawOf(r), 170f, true); break;
                    case W.BridgeKind.Arch: ArchRibs(set, parent, c, f, r, yaw, deckW, half, b.depth); break;
                }
                if (b.water)
                {
                    float level = c.y - b.depth + 1.35f;
                    var w0 = new Vector3(c.x, level, c.z);
                    float wHalf = half - 8f;
                    set[water].Quad(w0 - f * wHalf - r * 240f, w0 + f * wHalf - r * 240f, w0 + f * wHalf + r * 240f, w0 - f * wHalf + r * 240f, Vector3.up);
                }
                Emit(set, parent, road.name + " bridge", "Bridges");
            }
        }

        // Classic Pratt steel through-truss with inclined portal end-posts, overhead X-bracing, and under-deck floor beams.
        static void Truss(GeoSet set, Vector3 c, Vector3 f, Vector3 r, float yaw, float deckW, float span)
        {
            float half = span * .5f + 4f, h = 7.4f;
            int panels = Mathf.Max(8, Mathf.RoundToInt(half * 2f / 8f));
            float panelLen = (half * 2f) / panels;
            float topHalf = half - panelLen;
            foreach (int side in new[] { -1, 1 })
            {
                var p = c + r * side * (deckW * .5f + .35f);
                // Bottom chord (full span) & top chord (between inclined end-posts).
                set[steel].Box(p + Vector3.up * .3f, new Vector3(.52f, .58f, half * 2f + .4f), yaw);
                set[steel].Box(p + Vector3.up * h, new Vector3(.52f, .58f, topHalf * 2f + .4f), yaw);
                for (int k = 0; k <= panels; k++)
                {
                    float u = -half + k * panelLen;
                    // End panels are inclined portal posts rising from the abutment to the top chord.
                    if (k == 0)
                    {
                        var a = p + f * (-half) + Vector3.up * .3f;
                        var b = p + f * (-topHalf) + Vector3.up * h;
                        var along = b - a;
                        set[steel].Box((a + b) * .5f, new Vector3(.52f, .52f, along.magnitude + .2f), Quaternion.LookRotation(along.normalized), true, true);
                        continue;
                    }
                    if (k == panels)
                    {
                        var a = p + f * topHalf + Vector3.up * h;
                        var b = p + f * half + Vector3.up * .3f;
                        var along = b - a;
                        set[steel].Box((a + b) * .5f, new Vector3(.52f, .52f, along.magnitude + .2f), Quaternion.LookRotation(along.normalized), true, true);
                        continue;
                    }
                    // Vertical post + gusset plates top & bottom.
                    set[steel].Box(p + f * u + Vector3.up * (h * .5f + .15f), new Vector3(.38f, h - .2f, .38f), yaw);
                    set[darkStone].Box(p + f * u + Vector3.up * .35f, new Vector3(.56f, .75f, .9f), yaw);
                    set[darkStone].Box(p + f * u + Vector3.up * (h - .05f), new Vector3(.56f, .75f, .9f), yaw);

                    if (k == panels - 1) continue;
                    float u2 = u + panelLen;
                    var pa = p + f * u + Vector3.up * (k < panels / 2 ? h : .3f);
                    var pb = p + f * u2 + Vector3.up * (k < panels / 2 ? .3f : h);
                    var diag = pb - pa;
                    set[steel].Box((pa + pb) * .5f, new Vector3(.28f, .30f, diag.magnitude), Quaternion.LookRotation(diag.normalized), true, true);
                }
            }
            // Overhead transverse portal struts, knee-braces, and top X-bracing wind struts.
            float trussSpan = deckW + .7f;
            for (int k = 1; k <= panels - 1; k++)
            {
                float u = -half + k * panelLen;
                set[steel].Box(c + f * u + Vector3.up * (h + .05f), new Vector3(trussSpan + .4f, .44f, .44f), yaw);
                // Portal knee braces (high up at y ~ 6.2 m, completely clear of all vehicles).
                foreach (int side in new[] { -1, 1 })
                {
                    var pa = c + f * u + r * side * (trussSpan * .5f) + Vector3.up * (h - 1.55f);
                    var pb = c + f * u + r * side * (trussSpan * .5f - 1.65f) + Vector3.up * h;
                    var along = pb - pa;
                    set[steel].Box((pa + pb) * .5f, new Vector3(.22f, .22f, along.magnitude), Quaternion.LookRotation(along.normalized), true, true);
                }
                // Overhead diagonal wind bracing between top struts.
                if (k < panels - 1)
                {
                    float u2 = u + panelLen;
                    var l0 = c + f * u - r * (trussSpan * .5f) + Vector3.up * (h + .08f);
                    var r0 = c + f * u + r * (trussSpan * .5f) + Vector3.up * (h + .08f);
                    var l1 = c + f * u2 - r * (trussSpan * .5f) + Vector3.up * (h + .08f);
                    var r1 = c + f * u2 + r * (trussSpan * .5f) + Vector3.up * (h + .08f);
                    var d1 = r1 - l0; var d2 = l1 - r0;
                    set[steel].Box((l0 + r1) * .5f, new Vector3(.16f, .16f, d1.magnitude), Quaternion.LookRotation(d1.normalized), true, true);
                    set[steel].Box((r0 + l1) * .5f, new Vector3(.16f, .16f, d2.magnitude), Quaternion.LookRotation(d2.normalized), true, true);
                }
                // Under-deck transverse floor beam at each panel point.
                set[steel].Box(c + f * u - Vector3.up * 1.48f, new Vector3(trussSpan + .2f, .62f, .38f), yaw);
            }
            // Portal entrance lattice headers, riveted center bridge nameplate & warm amber crown beacons on both bridge ends.
            foreach (int end in new[] { -1, 1 })
            {
                float pu = end * topHalf;
                var pc = c + f * pu;
                set[steel].Box(pc + Vector3.up * (h - .88f), new Vector3(trussSpan + .2f, .24f, .30f), yaw);
                for (float bx = -trussSpan * .44f; bx <= trussSpan * .45f; bx += 2.4f)
                    set[steel].Box(pc + r * bx + Vector3.up * (h - .42f), new Vector3(.14f, .92f, .18f), yaw);
                // Riveted steel bridge nameplate centered in the portal header + warm plaque wash strip + amber clearance beacon.
                set[iron].Box(pc + Vector3.up * (h - .42f) + f * end * .20f, new Vector3(4.6f, .78f, .12f), yaw);
                set[bronze].Box(pc + Vector3.up * (h - .42f) + f * end * .27f, new Vector3(4.2f, .52f, .05f), yaw);
                set[iron].Box(pc + Vector3.up * (h - .01f) + f * end * .34f, new Vector3(3.6f, .08f, .24f), yaw);
                set[glowSignSoft].Box(pc + Vector3.up * (h - .07f) + f * end * .34f, new Vector3(3.3f, .04f, .12f), yaw);
                set[iron].Box(pc + Vector3.up * (h + .44f), new Vector3(.34f, .34f, .34f), yaw);
                set[glowSodium].Box(pc + Vector3.up * (h + .44f) + f * end * .19f, new Vector3(.22f, .22f, .06f), yaw);
            }
        }

        // Twin-rib open-spandrel concrete canyon arch anchored cleanly into monolithic abutment skewbacks, with cross-ties & spandrel columns.
        static void ArchRibs(GeoSet set, Transform parent, Vector3 c, Vector3 f, Vector3 r, float yaw, float deckW, float half, float depth)
        {
            float spanHalf = half + 1.2f;
            float rise = depth * .86f;
            float ribOff = deckW * .5f - 1.6f;
            Vector3 RibAt(float u, int side) => c + r * (side * ribOff) + f * u - Vector3.up * (1.55f + rise * (u / spanHalf) * (u / spanHalf));

            const int segs = 20;
            foreach (int side in new[] { -1, 1 })
            {
                for (int k = 0; k < segs; k++)
                {
                    float u0 = Mathf.Lerp(-spanHalf, spanHalf, k / (float)segs);
                    float u1 = Mathf.Lerp(-spanHalf, spanHalf, (k + 1) / (float)segs);
                    var a = RibAt(u0, side); var b = RibAt(u1, side);
                    var along = b - a;
                    set[concrete].Box((a + b) * .5f, new Vector3(1.55f, 1.85f, along.magnitude + .35f), Quaternion.LookRotation(along.normalized), true, true);
                }
                // Slender paired spandrel columns rising from the arch rib up to the deck soffit.
                for (float u = -spanHalf + 5.5f; u <= spanHalf - 5.5f; u += 6.5f)
                {
                    var foot = RibAt(u, side); float top = c.y - 1.35f;
                    float h = top - foot.y;
                    if (h < .7f) continue;
                    set[concrete].Box(new Vector3(foot.x, foot.y + h * .5f, foot.z), new Vector3(.85f, h, .85f), yaw);
                    set[darkStone].Box(new Vector3(foot.x, top - .22f, foot.z), new Vector3(1.30f, .38f, 1.30f), yaw);
                    set[concrete].Box(new Vector3(foot.x, foot.y + .42f, foot.z), new Vector3(1.18f, .42f, 1.18f), yaw);
                    if (h > 2.2f)
                        set[concrete].Box(new Vector3(foot.x, top - .58f, foot.z), new Vector3(.96f, .48f, 1.65f), yaw);
                }
            }
            // Transverse tie-struts connecting the left and right arch ribs.
            for (int k = 2; k < segs - 1; k += 2)
            {
                float u = Mathf.Lerp(-spanHalf, spanHalf, k / (float)segs);
                var left = RibAt(u, -1); var right = RibAt(u, 1);
                set[concrete].Box((left + right) * .5f, new Vector3(ribOff * 2f - 1.2f, .85f, .95f), yaw);
            }
            // Stepped concrete thrust skewback pedestals jutting proud of the canyon bank so both arch ribs seat cleanly inside masonry.
            foreach (int end in new[] { -1, 1 })
            {
                var springC = c + f * end * (half + 1.0f) - Vector3.up * (1.55f + rise);
                float probeMin = float.MaxValue;
                foreach (float du in new[] { -4.8f, 0f, 4.8f })
                    foreach (float dr in new[] { -ribOff, 0f, ribOff })
                    {
                        var sp = springC + f * (end * du) + r * dr;
                        probeMin = Mathf.Min(probeMin, W.GroundHeight(sp.x, sp.z));
                    }
                float ground = Mathf.Min(probeMin - 4.5f, springC.y - 3.6f);
                float top = c.y - rise * .62f;
                float h = Mathf.Max(8.5f, top - ground);
                set[concrete].Box(new Vector3(springC.x, ground + h * .5f, springC.z), new Vector3(deckW + 2.2f, h, 10.0f), yaw);
                set[darkStone].Box(new Vector3(springC.x, top + .14f, springC.z), new Vector3(deckW + 2.5f, .38f, 10.4f), yaw);
                Box(parent, "Arch thrust pier", new Vector3(springC.x, ground + h * .5f, springC.z), new Vector3(deckW + 1.4f, h, 9.4f), yaw);
            }
        }

        // Detailed American freight boxcar sitting cleanly on track rails (used on bridges, underpass, and the rail yard).
        static void FreightCar(GeoSet set, Transform parent, Vector3 railTop, Vector3 along, Vector3 across, float yaw, int variant, bool addCollider = true)
        {
            var bodyMat = (variant % 3) switch { 0 => boxcarRed, 1 => boxcarRust, _ => boxcarBlue };
            // Twin bogie wheel trucks with octagonal round steel wheelsets, axles & couplers.
            foreach (float end in new[] { -4.9f, 4.9f })
            {
                var truck = railTop + along * end;
                set[iron].Box(truck + Vector3.up * .48f, new Vector3(2.35f, .34f, 2.5f), yaw);
                foreach (float wx in new[] { -.78f, .78f })
                {
                    // Steel axle + twin octagonal rounded wheels on left & right rails.
                    set[iron].Box(truck + along * wx + Vector3.up * .42f, new Vector3(1.85f, .16f, .16f), yaw);
                    foreach (int side in new[] { -1, 1 })
                    {
                        var wc = truck + across * side * .76f + along * wx + Vector3.up * .42f;
                        set[steel].Box(wc, new Vector3(.16f, .76f, .76f), yaw);
                        set[steel].Box(wc, new Vector3(.15f, .76f, .76f), Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(45f, 0f, 0f), true, true);
                    }
                }
            }
            // Steel underframe sill + end couplers.
            set[iron].Box(railTop + Vector3.up * .95f, new Vector3(2.75f, .34f, 13.8f), yaw);
            foreach (int end in new[] { -1, 1 })
                set[iron].Box(railTop + along * end * 7.2f + Vector3.up * .88f, new Vector3(.45f, .32f, .7f), yaw);

            // Corrugated boxcar hull, vertical structural ribs & horizontal end-wall ribs.
            var hull = railTop + Vector3.up * 2.72f;
            set[bodyMat].Box(hull, new Vector3(2.96f, 3.25f, 13.8f), yaw);
            for (float u = -6.0f; u <= 6.01f; u += 1.5f)
            {
                if (Mathf.Abs(u) < 1.8f) continue;
                set[bodyMat].Box(hull + along * u, new Vector3(3.06f, 3.16f, .14f), yaw);
            }
            foreach (int end in new[] { -1, 1 })
                for (float ey = 1.6f; ey <= 3.9f; ey += .68f)
                    set[bodyMat].Box(railTop + along * end * 6.93f + Vector3.up * ey, new Vector3(2.86f, .14f, .10f), yaw);
            // Sliding cargo door on both sides + top/bottom steel tracks + lock bar.
            foreach (int side in new[] { -1, 1 })
            {
                var doorC = hull + across * side * 1.52f;
                set[rust].Box(doorC, new Vector3(.08f, 2.75f, 2.6f), yaw);
                set[iron].Box(doorC + Vector3.up * 1.44f, new Vector3(.14f, .10f, 5.4f), yaw);
                set[iron].Box(doorC - Vector3.up * 1.44f, new Vector3(.14f, .10f, 5.4f), yaw);
                set[iron].Box(doorC + across * side * .06f + along * 1.05f, new Vector3(.06f, 2.55f, .07f), yaw);
            }
            // Corrugated roof cap, roof inspection hatches, central steel walkway, end ladders with rungs & brake wheel.
            set[rust].Box(railTop + Vector3.up * 4.44f, new Vector3(3.04f, .20f, 13.92f), yaw);
            set[steel].Box(railTop + Vector3.up * 4.58f, new Vector3(.72f, .06f, 13.85f), yaw);
            foreach (float hu in new[] { -4.4f, 4.4f })
                foreach (int side in new[] { -1, 1 })
                    set[iron].Box(railTop + along * hu + across * side * .92f + Vector3.up * 4.58f, new Vector3(.62f, .12f, .82f), yaw);
            foreach (int end in new[] { -1, 1 })
            {
                var ef = railTop + along * end * 6.98f + across * .9f;
                foreach (float lx in new[] { -.22f, .22f })
                    set[iron].Box(ef + across * lx + Vector3.up * 2.6f, new Vector3(.05f, 3.4f, .05f), yaw);
                for (float ry = 1.25f; ry <= 4.15f; ry += .48f)
                    set[iron].Box(ef + Vector3.up * ry, new Vector3(.48f, .04f, .04f), yaw);
                // End-mounted hand brake wheel.
                var bw = railTop + along * end * 7.08f - across * .68f + Vector3.up * 3.15f;
                set[iron].Box(bw, new Vector3(.56f, .56f, .06f), yaw);
                set[iron].Box(bw, new Vector3(.56f, .56f, .06f), Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, 45f), true, true);
            }
            if (addCollider) Box(parent, "Freight car", railTop + Vector3.up * 2.4f, new Vector3(3.0f, 4.1f, 14.2f), yaw);
        }

        // Two tracks of rail (sleepers and rails) on a gravel bed along a line, and optionally a stopped freight train.
        static void Railway(Transform parent, GeoSet set, Vector3 centre, Vector3 along, Vector3 across, float yaw, float halfLength, bool train, float trainHalfSpan = 56f)
        {
            foreach (int track in new[] { -1, 1 })
            {
                var t = centre + across * track * 2.4f;
                set[gravel].Box(t + Vector3.up * .1f, new Vector3(4.2f, .3f, halfLength * 2f), yaw);
                for (float u = -halfLength; u <= halfLength; u += 1.2f) set[timber].Box(t + along * u + Vector3.up * .3f, new Vector3(2.6f, .14f, .24f), yaw);
                foreach (int k in new[] { -1, 1 }) set[rust].Box(t + across * k * .72f + Vector3.up * .44f, new Vector3(.09f, .15f, halfLength * 2f), yaw);
            }
            if (!train) return;
            // Fit the stopped freight cars strictly within trainHalfSpan so no car ever overhangs the deck.
            const float pitch = 15.2f;
            int count = Mathf.Max(1, Mathf.FloorToInt((trainHalfSpan * 2f - 14f) / pitch) + 1);
            float startU = -((count - 1) * pitch) * .5f;
            for (int k = 0; k < count; k++)
            {
                var c = centre + across * 2.4f + along * (startU + k * pitch) + Vector3.up * .50f;
                FreightCar(set, parent, c, along, across, yaw, k, true);
            }
        }

        // ---------------------------------------------------------------- the gates
        static void Gates()
        {
            hillTrees.Clear();
            foreach (var road in W.Roads)
            {
                var parent = Group(gatesRoot, road.mapName + " gate");
                var e = road.End; float yaw = road.EndHeading;
                var f = road.Forward(road.length); var r = road.Right(road.length);
                var set = new GeoSet(2f);
                // The far end: a dark wall that stops cars, just filling the way in (the arch, the underpass, the bridge's
                // portal, the tunnel), with layers of soft mist in front of it, the farthest first so they blend in order.
                var (openHalf, openHeight) = road.gate switch
                {
                    W.GateKind.Tunnel => (7.2f, 8.2f),
                    W.GateKind.Viaduct => (5.7f, 12.2f),
                    W.GateKind.Underpass => (7.4f, 5.6f),
                    _ => (6.8f, 5.6f),
                };
                float wallHalf = openHalf + 1.2f, wallHeight = openHeight + 1.6f;
                set[black].Box(e + f * 3.2f + Vector3.up * (wallHeight * .5f - .5f), new Vector3(wallHalf * 2f, wallHeight + 1f, 2f), yaw);
                Box(parent, "Gate end wall", e + f * 3.2f + Vector3.up * (wallHeight * .5f - .5f), new Vector3(wallHalf * 2f, wallHeight + 1f, 2f), yaw);
                foreach (var (ahead, scale) in new[] { (2f, 1f), (-1.6f, .94f), (-5.2f, .86f) })
                {
                    var card = e + f * ahead - Vector3.up * .2f;
                    float w = openHalf * scale, h = (openHeight + .4f) * scale;
                    set[glowCard].Quad(card - r * w, card - r * w + Vector3.up * h, card + r * w + Vector3.up * h, card + r * w, -f);
                }
                switch (road.gate)
                {
                    case W.GateKind.Tunnel: Tunnel(parent, set, e, f, r, yaw); break;
                    case W.GateKind.Viaduct: Viaduct(parent, set, e, f, r, yaw); break;
                    case W.GateKind.Underpass: Underpass(parent, set, e, f, r, yaw); break;
                    case W.GateKind.CoveredBridge: CoveredBridge(parent, set, e, f, r, yaw); break;
                }
                Emit(set, parent, road.mapName + " gate", "Gates");
                // The gate's sign, over the way in: sized cleanly inside each gate's architecture, with hooded gooseneck lamps instead of hairline bars.
                bool isCovered = road.gate == W.GateKind.CoveredBridge;
                float signAt = road.gate == W.GateKind.Viaduct ? 19.55f : isCovered ? 30.5f : road.gate == W.GateKind.Underpass ? 24.6f : 30.25f;
                float signY = road.gate == W.GateKind.Viaduct ? 13.75f : road.gate == W.GateKind.Underpass ? 8.6f : isCovered ? 6.08f : 10.55f;
                float bw = isCovered ? 9.0f : 12.2f, bh = isCovered ? 1.65f : 2.3f;
                var board = new GeoSet(1f);
                var sc = e - f * signAt + Vector3.up * signY;
                board[steel].Box(sc + f * .04f, new Vector3(bw + .35f, bh + .32f, .24f), yaw);
                board[signBoard].Box(sc, new Vector3(bw, bh, .25f), yaw);
                if (road.gate == W.GateKind.Tunnel)
                    foreach (float bx in new[] { -3.8f, 3.8f })
                        board[iron].Box(sc + r * bx + f * .46f, new Vector3(.18f, .18f, .86f), yaw);
                // Hooded overhead sign gooseneck fixtures illuminating the gate sign cleanly without thin hairline aliasing.
                float lampSpan = bw * .32f;
                foreach (float lx in new[] { -lampSpan, 0f, lampSpan })
                {
                    var lp = sc + r * lx + Vector3.up * (bh * .5f + .16f);
                    board[iron].Box(lp - f * .38f, new Vector3(.08f, .08f, .80f), yaw);
                    board[iron].Box(lp - f * .76f - Vector3.up * .06f, new Vector3(.48f, .16f, .34f), yaw);
                    board[glowWarm].Box(lp - f * .74f - Vector3.up * .15f, new Vector3(.36f, .06f, .22f), yaw);
                }
                Emit(board, parent, road.mapName + " gate sign", "Gates", ShadowCastingMode.Off);
                float titleSize = isCovered ? .12f : .155f;
                float subSize = isCovered ? .058f : .072f;
                var titleMesh = SignText(parent, road.mapName, sc - f * .18f + Vector3.up * (isCovered ? .24f : .34f), yaw, titleSize, new Color(1f, .90f, .56f));
                // Slightly broaden condensed headlines on non-Cristal-Lake gates so narrow vertical stems never drop out at long approach distance.
                if (!isCovered) titleMesh.transform.localScale = new Vector3(1.18f, 1f, 1f);
                var subMesh = SignText(parent, "THE WHOLE PARTY GOES · DRIVE IN", sc - f * .18f - Vector3.up * (isCovered ? .42f : .56f), yaw, subSize, Color.white);
                subMesh.transform.localScale = new Vector3(1.12f, 1f, 1f);
                foreach (int side in new[] { -1, 1 })
                    if (lightCount < MaxLights)
                    {
                        var l = ExpansionKit.Light(parent, "Light source", Vector3.zero, new Color(1f, .86f, .64f), 3f, 22f);
                        l.transform.position = e - f * (signAt + 3f) + r * side * 6f + Vector3.up * 6f; lightCount++;
                    }
                Lot(parent, road);
            }
            FlushLamps("Gates");
        }

        static void Tunnel(Transform parent, GeoSet set, Vector3 e, Vector3 f, Vector3 r, float yaw)
        {
            float depth = 28f, half = 7.2f, height = 8.2f;
            var portal = e - f * depth;
            TunnelHill(parent, set, portal, f, r, yaw, half, height);
            // Monumental Art Deco California highway tunnel portal: fluted stepped pilasters, keystone emblem, warm sconces & arched interior ribs.
            foreach (int side in new[] { -1, 1 })
            {
                var p = portal + r * side * (half + 1.1f);
                set[concrete].Box(p + Vector3.up * (height * .5f), new Vector3(2.2f, height, 2.8f), yaw);
                // Projecting fluted Art Deco pilaster with twin vertical relief ribs, base plinth & capital.
                set[darkStone].Box(p - f * 1.35f + Vector3.up * (height * .5f + .4f), new Vector3(1.4f, height + .8f, .55f), yaw);
                foreach (float fx in new[] { -.36f, .36f })
                    set[concrete].Box(p + r * fx - f * 1.66f + Vector3.up * (height * .5f + .2f), new Vector3(.22f, height - .4f, .16f), yaw);
                set[darkStone].Box(p - f * 1.1f + Vector3.up * .6f, new Vector3(2.5f, 1.2f, 3.2f), yaw);
                // Warm Art Deco portal wall-sconce fixture flanking the mouth (emissive only, 0 extra real lights).
                set[iron].Box(p - f * 1.68f + Vector3.up * 4.6f, new Vector3(.42f, 1.15f, .28f), yaw);
                set[glowSignSoft].Box(p - f * 1.80f + Vector3.up * 4.6f, new Vector3(.24f, .86f, .10f), yaw);
                // Battered concrete wing buttress into the rock cutting wall.
                set[concrete].Box(portal + r * side * (half + 2.6f) - f * 2.2f + Vector3.up * 2.8f, new Vector3(1.2f, 5.6f, 4.4f), yaw);
                set[darkStone].Box(portal + r * side * (half + 2.6f) - f * 2.2f + Vector3.up * 5.7f, new Vector3(1.4f, .24f, 4.6f), yaw);
                // Upper portal chamfer blocks (above y = 6.8 m, totally clear of traffic).
                set[darkStone].Box(portal + r * side * (half - .55f) - f * .2f + Vector3.up * (height - .55f), new Vector3(1.5f, 1.5f, 2.4f), yaw);
            }
            // Stepped concrete lintel headwall, Art Deco bronze/stone keystone emblem & projecting parapet cornice.
            set[concrete].Box(portal + Vector3.up * (height + 1.45f), new Vector3(2f * half + 4.8f, 2.9f, 2.8f), yaw);
            set[darkStone].Box(portal - f * 1.38f + Vector3.up * (height + .22f), new Vector3(2f * half + 4.4f, .44f, .42f), yaw);
            set[darkStone].Box(portal - f * 1.48f + Vector3.up * (height + .55f), new Vector3(1.45f, 1.45f, .44f), yaw);
            set[bronze].Box(portal - f * 1.70f + Vector3.up * (height + .55f), new Vector3(.88f, .92f, .08f), yaw);
            set[darkStone].Box(portal - f * .35f + Vector3.up * (height + 2.95f), new Vector3(2f * half + 6.4f, .42f, 2.4f), yaw);
            set[concrete].Box(portal + Vector3.up * (height + 3.65f) + f * .4f, new Vector3(2f * half + 10.4f, 1.3f, 1.5f), yaw);
            set[darkStone].Box(portal + Vector3.up * (height + 4.38f) + f * .4f, new Vector3(2f * half + 10.8f, .24f, 1.8f), yaw);

            // Inside: walls with safety kerb/dado base, ribbed ceiling portal frames, hooded sodium lamps and two real lights.
            var mid = portal + f * (depth * .5f + 1f);
            foreach (int side in new[] { -1, 1 })
            {
                set[concrete].Box(mid + r * side * (half + .3f) + Vector3.up * (height * .5f), new Vector3(.6f, height, depth + 2f), yaw);
                set[darkStone].Box(mid + r * side * (half - .18f) + Vector3.up * .48f, new Vector3(.42f, .96f, depth + 1.5f), yaw);
                Box(parent, "Tunnel wall", mid + r * side * (half + .3f) + Vector3.up * (height * .5f), new Vector3(.6f, height, depth + 2f), yaw);
            }
            set[concrete].Box(mid + Vector3.up * (height + .3f), new Vector3(2f * half + 1.2f, .6f, depth + 2f), yaw);
            for (float u = 2f; u < depth; u += 6f)
            {
                // Interior concrete ceiling arch rib every 6 m for crisp depth perspective inside the bore.
                set[darkStone].Box(portal + f * u + Vector3.up * (height - .08f), new Vector3(2f * half, .24f, .45f), yaw);
                set[iron].Box(portal + f * u + Vector3.up * (height - .04f), new Vector3(.72f, .12f, 1.84f), yaw);
                set[glowSodium].Box(portal + f * u + Vector3.up * (height - .13f), new Vector3(.48f, .10f, 1.56f), yaw);
            }
            foreach (float u in new[] { 6f, 20f })
            {
                var l = ExpansionKit.Light(parent, "Tunnel light", Vector3.zero, new Color(1f, .7f, .38f), 2.6f, 14f);
                l.transform.position = portal + f * u + Vector3.up * (height - .8f); lightCount++;
            }
        }

        // Trees for the tunnel's hill, planted with the rest in Lands (which starts the tree list afresh).
        static readonly List<(Vector3 at, float roll)> hillTrees = new List<(Vector3, float)>();

        // The hill the Freakwood tunnel goes into: one mound, a height field round the portal (u across the road, v along it
        // from the portal), open over the road's cutting in front of the portal. Gentle ground wears the world's own ground
        // material (the same dry grass as the land around it), steep ground is rock; rock walls line the cutting and a rock
        // face stands round the portal. One mesh collider, so people and cars can climb it; boxes along the cutting's walls.
        static void TunnelHill(Transform parent, GeoSet set, Vector3 portal, Vector3 f, Vector3 r, float yaw, float half, float height)
        {
            const float cut = 10f, uStep = 2.5f, vStep = 2.5f, v0 = -29.4f, v1 = 70.6f, uMax = 90f, faceV = .6f;
            float baseY = portal.y - .12f;
            float H(float u, float v)
            {
                float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(v0, 6f, v)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(36f, v1, v)));
                float side = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(26f, uMax - 4f, Mathf.Abs(u)));
                var w = portal + r * u + f * v;
                float h = (18f + 5f * W.Hills(w.x * .38f, w.z * .38f)) * rise * side;
                // Over the tunnel the hill never dips under the portal's headwall.
                if (Mathf.Abs(u) <= cut + 3f && v >= faceV - .01f) h = Mathf.Max(h, height + 4.6f);
                return h;
            }
            Vector3 At(float u, float v)
            {
                var p = portal + r * u + f * v;
                // Where the land round the hill stands higher than the hill's foot, the hill tucks just under it.
                p.y = Mathf.Max(baseY + H(u, v), W.GroundHeight(p.x, p.z) - .3f);
                return p;
            }
            int nu = Mathf.RoundToInt(2f * uMax / uStep), nv = Mathf.RoundToInt((v1 - v0) / vStep);
            var pos = new Vector3[nu + 1, nv + 1];
            for (int i = 0; i <= nu; i++) for (int j = 0; j <= nv; j++) pos[i, j] = At(-uMax + i * uStep, v0 + j * vStep);
            var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var colors = new List<Color32>(); var dry = new List<Vector2>(); var uv = new List<Vector2>();
            for (int j = 0; j <= nv; j++)
                for (int i = 0; i <= nu; i++)
                {
                    var p = pos[i, j];
                    var dx = pos[Mathf.Min(i + 1, nu), j] - pos[Mathf.Max(i - 1, 0), j];
                    var dz = pos[i, Mathf.Min(j + 1, nv)] - pos[i, Mathf.Max(j - 1, 0)];
                    var n = Vector3.Cross(dz, dx).normalized; if (n.y < 0f) n = -n;
                    vertices.Add(p); normals.Add(n);
                    var (c, d, field) = GroundMix(p.x, p.z, W.Nearest(p.x, p.z), p.y);
                    colors.Add(c); dry.Add(new Vector2(d, field));
                    uv.Add(new Vector2((-uMax + i * uStep) / 14f, (p.y - baseY + (v0 + j * vStep) * .5f) / 14f));
                }
            // Let WorldGround's per-pixel slope rock shader handle the entire hill smoothly (eliminating jagged binary rock-triangle patches).
            var grass = new List<int>();
            for (int j = 0; j < nv; j++)
                for (int i = 0; i < nu; i++)
                {
                    float uc = -uMax + (i + .5f) * uStep, vc = v0 + (j + .5f) * vStep;
                    if (Mathf.Abs(uc) < cut && vc < faceV) continue;   // the cutting
                    int a = j * (nu + 1) + i, b = a + 1, c = a + nu + 1, d = c + 1;
                    grass.Add(a); grass.Add(c); grass.Add(d); grass.Add(a); grass.Add(d); grass.Add(b);
                }
            var tangents = new List<Vector4>(normals.Count);
            foreach (var n in normals) { var t = Vector3.Cross(n, Vector3.forward).normalized; tangents.Add(new Vector4(t.x, t.y, t.z, -1f)); }
            var mesh = new Mesh { indexFormat = IndexFormat.UInt16 };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetColors(colors); mesh.SetUVs(0, uv); mesh.SetUVs(1, dry); mesh.SetTangents(tangents);
            mesh.SetTriangles(grass, 0);
            mesh.RecalculateBounds();
            Queue(mesh, "Gates", "Freakwood_tunnel_hill");
            var go = new GameObject("Tunnel hill");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = groundMat;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            Static(go);

            // Clean battered concrete retaining wing walls & portal headwall surround (matches Art Deco portal without small rock-tile repeats).
            int iCut = Mathf.RoundToInt((uMax - cut) / uStep), jFace = Mathf.RoundToInt((faceV - v0) / vStep);
            foreach (int side in new[] { -1, 1 })
            {
                int i = side < 0 ? iCut : nu - iCut;
                for (int j = 0; j < jFace; j++)
                {
                    Vector3 a = pos[i, j], b = pos[i, j + 1];
                    var footA = new Vector3(a.x, baseY - 1f, a.z); var footB = new Vector3(b.x, baseY - 1f, b.z);
                    set[concrete].Quad(footA, footB, b, a, -r * side);
                    float top = Mathf.Max(a.y, b.y) - baseY;
                    if (top > .4f) Box(parent, "Cutting wall", (a + b) * .5f + r * side * .5f + Vector3.up * (baseY + top * .5f - (a.y + b.y) * .5f), new Vector3(1f, top, Vector3.Distance(a, b) + .2f), yaw);
                }
            }
            var faceU = new[] { -cut, -half, -5f, 0f, 5f, half, cut };
            for (int k = 0; k < faceU.Length - 1; k++)
            {
                float ua = faceU[k], ub = faceU[k + 1];
                float bottom = Mathf.Abs((ua + ub) * .5f) < half ? baseY + height : baseY - 1f;
                Vector3 ta = At(ua, faceV), tb = At(ub, faceV);
                set[concrete].Quad(new Vector3(ta.x, bottom, ta.z), new Vector3(tb.x, bottom, tb.z), tb, ta, -f);
            }

            // A few California oaks and cypresses on the gentler ground, clear of the portal and the road.
            for (int j = 1; j < nv; j++)
                for (int i = 1; i < nu; i++)
                {
                    float u = -uMax + i * uStep, v = v0 + j * vStep;
                    if ((Mathf.Abs(u) < cut + 7f && v < 6f) || v > 44f || Mathf.Abs(u) > 70f) continue;
                    var p = pos[i, j];
                    if (p.y - baseY < 2.5f || normals[j * (nu + 1) + i].y < .8f) continue;
                    float roll = W.Hash01(i, j, 977);
                    if (roll > .3f) continue;
                    var jitter = r * ((W.Hash01(i, j, 978) - .5f) * 3.5f) + f * ((W.Hash01(i, j, 979) - .5f) * 2.5f);
                    hillTrees.Add((p + jitter - Vector3.up * .25f, roll / .3f));
                }
        }

        // New York stone railway viaduct: 10 rusticated piers flanking 9 true semicircular masonry arches (centre arch over the road)
        // with filled stone spandrels, impost capitals, voussoir rings, cornice, parapet walls, and snow-dusted tracks.
        static void Viaduct(Transform parent, GeoSet set, Vector3 e, Vector3 f, Vector3 r, float yaw)
        {
            var line = e - f * 16f;
            float pierH = 13.2f, bay = 14f, pierW = 2.6f, depth = 5.4f;
            float radius = (bay - pierW) * .5f;          // 5.7 m clear opening radius (11.4 m arch span)
            float springY = pierH - radius - .3f;        // 7.2 m springline -> crown at 12.9 m
            float alongYaw = YawOf(r);

            // 10 piers at u = -4.5, -3.5, ..., -0.5, +0.5, ..., +4.5 * bay (symmetrical about the road at u = 0).
            for (int k = -5; k < 5; k++)
            {
                float u = (k + .5f) * bay;
                var p = line + r * u;
                float ground = Mathf.Min(e.y, W.GroundHeight(p.x, p.z)) - 1.5f;
                float top = line.y + pierH;
                float h = top - ground;
                set[stone].Box(new Vector3(p.x, ground + h * .5f, p.z), new Vector3(pierW, h, depth), yaw);
                // Stepped rusticated stone plinth base, projecting pilaster buttress rib & impost capital at arch springline.
                set[darkStone].Box(new Vector3(p.x, ground + 1.5f, p.z), new Vector3(pierW + .8f, 3.0f, depth + .8f), yaw);
                set[concrete].Box(new Vector3(p.x, ground + h * .5f, p.z) - f * (depth * .5f + .22f), new Vector3(1.15f, h - 1.2f, .44f), yaw);
                set[darkStone].Box(new Vector3(p.x, line.y + springY, p.z), new Vector3(pierW + .58f, .58f, depth + .62f), yaw);
                // Vintage wrought-iron wall-sconce lanterns flanking the central highway arch (emissive only, 0 extra real lights).
                if (k == -1 || k == 0)
                {
                    var sc = new Vector3(p.x, line.y + 5.2f, p.z) - f * (depth * .5f + .56f);
                    set[iron].Box(sc + Vector3.up * .38f, new Vector3(.48f, .10f, .48f), yaw);
                    set[iron].Box(sc - Vector3.up * .34f, new Vector3(.38f, .08f, .38f), yaw);
                    set[glowWarm].Box(sc, new Vector3(.32f, .56f, .32f), yaw);
                }
                Box(parent, "Viaduct pier", new Vector3(p.x, ground + h * .5f, p.z), new Vector3(pierW, h, depth), yaw);
            }

            // 9 true arches spanning BETWEEN adjacent piers (k = -4..4; k = 0 spans directly over the road).
            const int archSegs = 12;
            for (int k = -4; k <= 4; k++)
            {
                float centre = k * bay;
                for (int a = 0; a < archSegs; a++)
                {
                    float t0 = Mathf.PI * a / archSegs, t1 = Mathf.PI * (a + 1) / archSegs;
                    float x0 = centre - Mathf.Cos(t0) * radius, y0 = springY + Mathf.Sin(t0) * radius;
                    float x1 = centre - Mathf.Cos(t1) * radius, y1 = springY + Mathf.Sin(t1) * radius;
                    var p0 = line + r * x0 + Vector3.up * y0;
                    var p1 = line + r * x1 + Vector3.up * y1;
                    var along = p1 - p0;
                    // Projecting stone voussoir arch ring.
                    var ringRot = Quaternion.LookRotation(along.normalized, Vector3.Cross(along, f).normalized);
                    set[darkStone].Box((p0 + p1) * .5f, new Vector3(depth + .34f, .88f, along.magnitude + .18f), ringRot, true, true);
                    // Solid stone spandrel wall filling every millimetre between the arch extrados and deck soffit.
                    float xm = (x0 + x1) * .5f, ym = (y0 + y1) * .5f + .22f;
                    float spandrelH = (pierH + .2f) - ym;
                    float segW = Mathf.Abs(x1 - x0) + .16f;
                    if (spandrelH > .12f && segW > .05f)
                        set[stone].Box(line + r * xm + Vector3.up * (ym + spandrelH * .5f), new Vector3(segW, spandrelH, depth - .1f), yaw);
                }
                // Keystone accent at the arch crown.
                set[darkStone].Box(line + r * centre + Vector3.up * (springY + radius + .1f), new Vector3(.95f, 1.15f, depth + .48f), yaw);
            }

            // Moulded upper stringcourse cornice with dentil corbel brackets, solid deck beam, twin stone parapet walls, and snow-dusted tracks.
            float totalW = bay * 9.5f + pierW;
            set[darkStone].Box(line + Vector3.up * (pierH + .25f), new Vector3(totalW + .6f, .52f, depth + .75f), yaw);
            for (float du = -totalW * .48f; du <= totalW * .48f; du += 2.8f)
                set[concrete].Box(line + r * du - f * (depth * .5f + .28f) + Vector3.up * (pierH - .18f), new Vector3(.38f, .44f, .36f), yaw);
            set[stone].Box(line + Vector3.up * (pierH + 1.35f), new Vector3(totalW, 1.8f, depth + .2f), yaw);
            foreach (int side in new[] { -1, 1 })
            {
                set[stone].Box(line + f * side * (depth * .5f - .22f) + Vector3.up * (pierH + 2.85f), new Vector3(totalW, 1.25f, .55f), yaw);
                set[darkStone].Box(line + f * side * (depth * .5f - .22f) + Vector3.up * (pierH + 3.55f), new Vector3(totalW + .3f, .24f, .72f), yaw);
                set[snowMat].Box(line + f * side * (depth * .5f - .22f) + Vector3.up * (pierH + 3.71f), new Vector3(totalW, .12f, .58f), yaw);
            }
            set[snowMat].Box(line + Vector3.up * (pierH + 2.32f), new Vector3(totalW, .12f, depth - .6f), yaw);
            Railway(parent, set, line + Vector3.up * (pierH + 2.25f), r, f, alongYaw, totalW * .48f, false);

            // New York beyond: a skyline of tall blocks with lit windows, stepped Art Deco crowns, penthouses & aviation beacons.
            var crowns = new GeoSet(2f);
            for (int k = 0; k < 14; k++)
            {
                float across = (W.Hash01(k, 1, 991) - .5f) * 320f, ahead = 60f + W.Hash01(k, 2, 991) * 220f;
                int storeys = 14 + Mathf.FloorToInt(W.Hash01(k, 3, 991) * 22f), bays = 12 + Mathf.FloorToInt(W.Hash01(k, 4, 991) * 10f);
                var at = e + f * ahead + r * across; at.y = e.y - 4f;
                var localX = Quaternion.Euler(0f, yaw + 180f, 0f) * Vector3.right;
                float bw = bays * 2f, bh = storeys * Storey;
                var block = Block(bays, storeys, 10, false, false, true);
                PlaceBuilding(parent, "Skyline tower", block, block, facades[new[] { 3, 4, 1, 7 }[k % 4]], at - localX * bays, yaw + 180f, bw, bh, 20f, false);
                // Stepped Art Deco setback penthouse & aviation spire on top of each skyline tower.
                var roofC = at + f * 10f + Vector3.up * bh;
                crowns[darkStone].Box(roofC + Vector3.up * 2.4f, new Vector3(bw * .64f, 4.8f, 13f), yaw);
                if (storeys >= 22)
                {
                    crowns[concrete].Box(roofC + Vector3.up * 7.2f, new Vector3(bw * .36f, 5.2f, 8f), yaw);
                    crowns[steel].Cylinder(roofC + Vector3.up * 9.8f, .16f, 8.5f, 6, true, false);
                    crowns[glowRed].Box(roofC + Vector3.up * 18.4f, new Vector3(.65f, .65f, .65f));
                }
                else
                    crowns[glowRed].Box(roofC + Vector3.up * 5.2f, new Vector3(.50f, .50f, .50f));
            }
            Emit(crowns, parent, "Skyline crowns", "Gates", ShadowCastingMode.Off);
        }

        // Detroit rail underpass: concrete portal with pilasters & coping, riveted steel plate-girder span across the road,
        // fully grounded concrete embankment abutments supporting the outer bridge spans, and a detailed stopped freight train.
        static void Underpass(Transform parent, GeoSet set, Vector3 e, Vector3 f, Vector3 r, float yaw)
        {
            float half = 7.4f, height = 6.4f, start = 24f;
            var mid = e - f * (start * .5f - 1f);
            var deck = e - f * (start - 5f) + Vector3.up * height;

            foreach (int side in new[] { -1, 1 })
            {
                var wallC = mid + r * side * (half + .55f);
                set[concrete].Box(wallC + Vector3.up * (height * .5f), new Vector3(1.1f, height, start + 2f), yaw);
                set[darkStone].Box(wallC - r * side * .5f + Vector3.up * .45f, new Vector3(.35f, .9f, start + 1.5f), yaw);
                Box(parent, "Underpass wall", wallC + Vector3.up * (height * .5f), new Vector3(1.1f, height, start + 2f), yaw);

                // Heavy concrete abutment pilasters, warm hooded sodium entrance sconces & bevelled wing retaining walls.
                var mouth = e - f * start + r * side * (half + .9f);
                set[darkStone].Box(mouth + Vector3.up * (height * .5f + .2f), new Vector3(1.8f, height + .4f, 1.8f), yaw);
                set[iron].Box(mouth - f * 1.02f + Vector3.up * 4.2f, new Vector3(.46f, .16f, .34f), yaw);
                set[glowSodium].Box(mouth - f * 1.06f + Vector3.up * 4.02f, new Vector3(.32f, .24f, .22f), yaw);
                set[concrete].Box(e - f * start + r * side * (half + 6.5f) + Vector3.up * (height * .45f), new Vector3(11.5f, height * .9f, 1.2f), yaw);
                set[darkStone].Box(e - f * start + r * side * (half + 6.5f) + Vector3.up * (height * .9f + .1f), new Vector3(11.8f, .28f, 1.45f), yaw);

                // Solid grounded embankment abutments & concrete support piers under the outer deck spans (nothing floats in midair).
                foreach (float u in new[] { half + 11f, half + 23f, half + 35f })
                {
                    var pierPos = deck + r * side * u;
                    float g = W.GroundHeight(pierPos.x, pierPos.z) - 1.5f;
                    float ph = (deck.y + .1f) - g;
                    set[concrete].Box(new Vector3(pierPos.x, g + ph * .5f, pierPos.z), new Vector3(2.4f, ph, 8.6f), yaw);
                    set[darkStone].Box(new Vector3(pierPos.x, deck.y - .15f, pierPos.z), new Vector3(2.9f, .55f, 9.2f), yaw);
                    Box(parent, "Underpass pier", new Vector3(pierPos.x, g + ph * .5f, pierPos.z), new Vector3(2.4f, ph, 8.6f), yaw);
                }
                // Sloped concrete/masonry embankment fill wall grounding the outer ends of the rail bridge.
                var embPos = deck + r * side * (half + 24f);
                float embG = W.GroundHeight(embPos.x, embPos.z) - 1.5f;
                float embH = (deck.y - .2f) - embG;
                set[darkStone].Box(new Vector3(embPos.x, embG + embH * .5f, embPos.z), new Vector3(26f, embH, 7.6f), yaw);
            }

            // The rail bridge over the mouth: steel deck, plate girders with vertical stiffeners, deck walkway rail & clearance warning bar.
            const float deckLen = 92f;
            set[steel].Box(deck + Vector3.up * .5f, new Vector3(deckLen, 1.0f, 9.2f), yaw);
            // Yellow/iron clearance stripe bar directly over the highway entrance portal.
            set[lineYellow].Box(deck - f * 4.62f + Vector3.up * .35f, new Vector3(2f * half, .22f, .10f), yaw);
            foreach (int k in new[] { -1, 1 })
            {
                var girder = deck + f * k * 4.35f + Vector3.up * 1.65f;
                set[steel].Box(girder, new Vector3(deckLen, 1.55f, .42f), yaw);
                set[iron].Box(girder + Vector3.up * .80f, new Vector3(deckLen + .2f, .16f, .64f), yaw);
                set[iron].Box(girder - Vector3.up * .80f, new Vector3(deckLen + .2f, .16f, .64f), yaw);
                for (float u = -deckLen * .5f + 2f; u <= deckLen * .5f - 2f; u += 2.6f)
                    set[iron].Box(girder + r * u + f * k * .22f, new Vector3(.12f, 1.48f, .16f), yaw);
                // Industrial steel walkway safety railing atop the plate girder.
                set[iron].Box(girder + Vector3.up * 1.55f, new Vector3(deckLen, .06f, .06f), yaw);
                for (float u = -deckLen * .5f + 1.5f; u <= deckLen * .5f - 1.5f; u += 4.5f)
                    set[iron].Box(girder + r * u + Vector3.up * 1.22f, new Vector3(.06f, .72f, .06f), yaw);
            }
            set[concrete].Box(e - f * ((start - 9f) * .5f) + Vector3.up * (height + .4f), new Vector3(2f * half + 2.2f, .8f, start - 9f), yaw);

            // Tracks and 5 detailed freight cars strictly centred within ±38 m (never overhanging the bridge ends).
            Railway(parent, set, deck + Vector3.up * 1.02f, r, f, YawOf(r), deckLen * .49f, true, trainHalfSpan: 38f);
            for (float u = 3f; u < start; u += 5f)
            {
                set[iron].Box(e - f * u + Vector3.up * (height - .06f), new Vector3(.68f, .10f, 1.4f), yaw);
                set[glowSodium].Box(e - f * u + Vector3.up * (height - .16f), new Vector3(.48f, .10f, 1.18f), yaw);
            }
            var l = ExpansionKit.Light(parent, "Underpass light", Vector3.zero, new Color(1f, .68f, .34f), 2.8f, 16f);
            l.transform.position = e - f * 12f + Vector3.up * (height - .6f); lightCount++;
        }

        // Cristal Lake covered timber bridge: weathered barn-red siding, overhanging shingle gable roof with white rake trim,
        // boarded triangular gable pediment, heavy timber portal framing & knee-braces, stone abutments & wing walls, framed windows.
        static void CoveredBridge(Transform parent, GeoSet set, Vector3 e, Vector3 f, Vector3 r, float yaw)
        {
            float length = 30f, half = 6.8f, wall = 5.2f;
            var mid = e - f * (length * .5f - 1.5f);
            var portal = e - f * length;
            var qYaw = Quaternion.Euler(0f, yaw, 0f);

            foreach (int side in new[] { -1, 1 })
            {
                var p = mid + r * side * half;
                set[redBarn].Box(p + Vector3.up * (wall * .5f), new Vector3(.30f, wall, length), yaw);
                // Timber corner trim & upper eaves plate.
                set[cream].Box(portal + r * side * (half + .06f) + Vector3.up * (wall * .5f), new Vector3(.28f, wall + .1f, .36f), yaw);
                set[timber].Box(p - r * side * .22f + Vector3.up * (wall - .25f), new Vector3(.24f, .30f, length - .4f), yaw);
                set[timber].Box(p - r * side * .24f + Vector3.up * .38f, new Vector3(.28f, .55f, length - .4f), yaw);

                // Framed windows along each wall, lit warmly from inside with muntin bars.
                for (float u = -length * .5f + 4f; u < length * .5f - 3f; u += 6f)
                {
                    var win = p + f * u + Vector3.up * 3.15f;
                    set[cream].Box(win, new Vector3(.38f, .96f, 1.48f), yaw);
                    set[glowSignSoft].Box(win, new Vector3(.40f, .74f, 1.24f), yaw);
                    set[cream].Box(win, new Vector3(.42f, .07f, 1.26f), yaw);
                    set[cream].Box(win, new Vector3(.42f, .76f, .07f), yaw);
                }
                Box(parent, "Covered bridge wall", p + Vector3.up * (wall * .5f), new Vector3(.35f, wall, length), yaw);

                // Rusticated stone abutment piers with coping caps, entrance lantern posts & flared stone wing-walls.
                var pier = portal + r * side * (half + .85f);
                set[stone].Box(pier + Vector3.up * 1.2f, new Vector3(1.9f, 3.2f, 2.6f), yaw);
                set[darkStone].Box(pier + Vector3.up * 2.86f, new Vector3(2.15f, .26f, 2.85f), yaw);
                set[iron].Box(pier - f * .45f + Vector3.up * 3.45f, new Vector3(.14f, 1.0f, .14f), yaw);
                set[iron].Box(pier - f * .45f + Vector3.up * 4.18f, new Vector3(.52f, .12f, .52f), yaw);
                set[glowWarm].Box(pier - f * .45f + Vector3.up * 3.92f, new Vector3(.32f, .38f, .32f), yaw);
                set[stone].Box(pier + r * side * 1.8f - f * 1.9f + Vector3.up * .95f, new Vector3(1.2f, 2.4f, 3.6f), yaw - side * 28f);
                set[darkStone].Box(pier + r * side * 1.8f - f * 1.9f + Vector3.up * 2.22f, new Vector3(1.36f, .22f, 3.75f), yaw - side * 28f);

                // Heavy timber portal posts & upper corner knee-braces (above y = 3.85 m, clear of all vehicles).
                set[timber].Box(portal + r * side * (half - .22f) + Vector3.up * (wall * .5f), new Vector3(.34f, wall, .34f), yaw);
                var kbA = portal + r * side * (half - .25f) + Vector3.up * (wall - 1.35f);
                var kbB = portal + r * side * (half - 1.55f) + Vector3.up * (wall - .15f);
                var along = kbB - kbA;
                set[timber].Box((kbA + kbB) * .5f, new Vector3(.22f, .22f, along.magnitude), Quaternion.LookRotation(along.normalized), true, true);
            }

            // Overhanging shingled gable roof, exposed eaves rafter tails, white rake fascia trim, ridge cap & iron peak finial.
            set[shingle].Gable(mid + Vector3.up * wall, 2f * half + 2.4f, 4.1f, length + 2.4f, qYaw);
            set[cream].Box(mid + Vector3.up * (wall + 4.12f), new Vector3(.34f, .24f, length + 2.5f), yaw);
            set[iron].Cylinder(portal - f * .4f + Vector3.up * (wall + 4.18f), .045f, 1.25f, 6, true, false);
            set[bronze].Box(portal - f * .4f + Vector3.up * (wall + 5.10f), new Vector3(.06f, .16f, .95f), yaw);
            foreach (int side in new[] { -1, 1 })
                for (float u = -length * .5f; u <= length * .5f + .1f; u += 2.5f)
                    set[timber].Box(mid + f * u + r * side * (half + .55f) + Vector3.up * (wall - .08f), new Vector3(1.2f, .18f, .14f), yaw);
            // Proper triangular boarded gable front wall tucked cleanly under the roof overhang.
            set[redBarn].Gable(portal + f * .22f + Vector3.up * (wall - .05f), 2f * half + .3f, 3.75f, .36f, qYaw);
            set[timber].Box(portal + f * .12f + Vector3.up * (wall - .12f), new Vector3(2f * half + .4f, .34f, .42f), yaw);
            // Diagonal white bargeboards edging the front roof gable.
            foreach (int side in new[] { -1, 1 })
            {
                var ga = portal - f * 1.1f + r * side * (half + 1.2f) + Vector3.up * wall;
                var gb = portal - f * 1.1f + Vector3.up * (wall + 4.1f);
                var slope = gb - ga;
                set[cream].Box((ga + gb) * .5f, new Vector3(.18f, .28f, slope.magnitude + .15f), Quaternion.LookRotation(slope.normalized), true, true);
            }

            // Heavy interior timber cross-ties and hanging lanterns.
            for (float u = -length * .5f + 3f; u < length * .5f; u += 7f)
            {
                set[timber].Box(mid + f * u + Vector3.up * (wall - .12f), new Vector3(2f * half - .3f, .24f, .26f), yaw);
                set[iron].Box(mid + f * u + Vector3.up * (wall - .26f), new Vector3(.08f, .24f, .08f), yaw);
                set[iron].Box(mid + f * u + Vector3.up * (wall - .15f), new Vector3(.42f, .08f, .42f), yaw);
                set[glowWarm].Box(mid + f * u + Vector3.up * (wall - .44f), new Vector3(.28f, .36f, .28f), yaw);
                var l = ExpansionKit.Light(parent, "Lantern", Vector3.zero, new Color(1f, .78f, .5f), 1.8f, 10f);
                l.transform.position = mid + f * u + Vector3.up * (wall - .55f); lightCount++;
            }
        }

        // The road-end lot: a paved bay beside the road for cars waiting and people coming back from the map, with kerbs and lamp.
        static void Lot(Transform parent, W.Road road)
        {
            float s = road.length - W.LotBack;
            var c = road.LotCentre; c.y = road.PointAt(s).y;
            float yaw = road.HeadingAt(s);
            var f = road.Forward(s); var r = road.Right(s);
            var set = new GeoSet(4f);
            float hw = W.LotHalfWidth, hl = W.LotHalfLength;
            set[roadPatch].Quad(c - r * hw - f * hl + Vector3.up * .01f, c - r * hw + f * hl + Vector3.up * .01f, c + r * hw + f * hl + Vector3.up * .01f, c + r * hw - f * hl + Vector3.up * .01f, Vector3.up);
            // Perimeter concrete kerbs on the outer & end edges (open along the road side so cars roll right in).
            set[kerb].Box(c + r * (hw + .14f) - Vector3.up * .04f, new Vector3(.30f, .36f, hl * 2f + .3f), yaw);
            foreach (int end in new[] { -1, 1 })
                set[kerb].Box(c + f * end * (hl + .14f) - Vector3.up * .04f, new Vector3(hw * 2f + .3f, .36f, .30f), yaw);
            for (int k = 0; k < 6; k++) set[lineWhite].Box(c + r * (hw - 3f) + f * (-hl + 4f + k * 7f) + Vector3.up * .025f, new Vector3(5f, .02f, .12f), yaw);
            Emit(set, parent, road.mapName + " lot", "Gates");
            Box(parent, "Lot asphalt", c - Vector3.up * .25f, new Vector3(hw * 2f, .5f, hl * 2f), yaw);
            Lamp(lampsRoot, c + r * (hw - .8f) - f * (hl - 2f), YawOf(-r), true, 8f, glowSodium);
            Board(signsRoot, c + r * (hw + 1.5f) + f * (hl - 4f), yaw + 180f, "OPEN WORLD LOT", "BACK FROM " + road.mapName);
        }
    }
}
#endif
