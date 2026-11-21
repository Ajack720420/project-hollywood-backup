#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Gameplay;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;
using Box = System.ValueTuple<UnityEngine.Vector3, UnityEngine.Vector3, UnityEngine.Quaternion>;

namespace ProjectHollywood.Editor.CristalLake
{
    // The woods: tall pines, mostly in groves whose undergrowth is a real thicket (solid, taller than a man, so it blocks the
    // way and the view), lanes between the groves to run down, lone trunks near the trails to break a chase round; ferns that
    // only look like cover; fallen trunks across the lanes (guests vault them, Diddy goes round), three hollow logs to hide in,
    // boulders and stumps; and past the fence a black wall of pines the fog swallows. Trees are merged into 32 m cells (one
    // bark and one needle mesh each) so the forest is a few hundred draws at most and culls by cell.
    public static partial class CristalLakeBuilder
    {
        static int treeCount;
        const float Cell = 32f;
        static readonly Dictionary<(int, int), GeoSet> cells = new Dictionary<(int, int), GeoSet>();
        static GeoSet CellAt(Vector3 p)
        {
            var key = (Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell));
            if (!cells.TryGetValue(key, out var set)) cells[key] = set = new GeoSet(2f);
            return set;
        }

        static bool WoodsGround(Vector3 p, float margin)
        {
            if (Mathf.Abs(p.x) > L.Fence - 1.5f - margin || Mathf.Abs(p.z) > L.Fence - 1.5f - margin) return false;
            if (L.LakeE(p) < 1.12f) return false;
            if (FlatDistance(p.x, p.z) < margin) return false;
            return IsClear(p, margin);
        }

        static void Woods()
        {
            cells.Clear();
            var boxes = new List<Box>();
            var undergrowthSet = new Dictionary<(int, int), GeoSet>();
            // The thickets are young spruce (Bush): the pines' drawn needles, a shade darker under the canopy; the ferns take the cut-out
            // frond sheet (both were the near-black leaf-pile photo, so the undergrowth read as black cut-outs).
            var thicketNeedles = NeedleMaterial("ThicketNeedles", new Color(.17f, .18f, .16f)); var fern = FernMaterial(); var spray = SprayMaterial();
            GeoSet Under(Vector3 p) { var key = (Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell)); if (!undergrowthSet.TryGetValue(key, out var s)) undergrowthSet[key] = s = new GeoSet(2f); return s; }
            var trees = new List<Vector3>();
            // ---- groves with their thickets
            var groves = new List<(Vector3 c, float r)>();
            for (int tries = 0; tries < 6000 && groves.Count < 95; tries++)
            {
                var c = new Vector3(Rand(-L.Fence, L.Fence), 0, Rand(-L.Fence, L.Fence));
                float r = Rand(2.6f, 5.2f);
                if (!WoodsGround(c, r + 1.6f)) continue;
                if (groves.Any(g => Vector3.Distance(g.c, c) < g.r + r + 5.5f)) continue;
                groves.Add((c, r));
            }
            foreach (var (c, r) in groves)
            {
                var foot = OnGround(c);
                // The thicket: two crossed solid boxes of undergrowth in the grove's core, drawn as heaped bushes.
                float yaw = Rand(0f, 180f);
                foreach (float extra in new[] { 0f, 90f })
                {
                    var rot = Quaternion.Euler(0, yaw + extra, 0);
                    var size = new Vector3(r * (extra == 0f ? 1.5f : 1.05f), 2.1f, r * (extra == 0f ? .75f : .65f));
                    boxes.Add((foot + Vector3.up * .95f, size, rot));
                    int bushes = Mathf.RoundToInt(size.x * size.z / 1.4f);
                    for (int k = 0; k < bushes; k++)
                    {
                        var at = foot + rot * new Vector3(Rand(-.5f, .5f) * size.x, 0, Rand(-.5f, .5f) * size.z);
                        at.y = Height(at.x, at.z);
                        float s = Rand(1.1f, 1.8f);
                        Bush(Under(at)[thicketNeedles], Under(at)[spray], at + Vector3.up * s * .5f, new Vector3(s * 1.1f, s * 1.2f, s), rng.Next(1000));
                    }
                }
                // Pines through and round it.
                int n = Mathf.RoundToInt(Rand(4f, 8f) + r * .6f);
                for (int k = 0; k < n; k++)
                {
                    float a = Rand(0f, Mathf.PI * 2f), d = Rand(0f, r * .9f);
                    var p = c + new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
                    if (trees.Any(t => (t - p).sqrMagnitude < 2.2f * 2.2f)) continue;
                    var f = OnGround(p);
                    Pine(CellAt(p), f, Rand(13f, 22f), Rand(2.6f, 4.2f), Rand(.22f, .38f), rng.Next());
                    trees.Add(p); treeCount++;
                }
            }
            // ---- lone pines between, solid trunks, fewer close to the trails
            for (int tries = 0; tries < 26000 && trees.Count < 900; tries++)
            {
                var p = new Vector3(Rand(-L.Fence, L.Fence), 0, Rand(-L.Fence, L.Fence));
                float flat = FlatDistance(p.x, p.z);
                if (!WoodsGround(p, 1.3f)) continue;
                if (groves.Any(g => Vector3.Distance(g.c, p) < g.r + 1.2f)) continue;
                // Thinner by the paths (somewhere to see a chase coming), thicker deep in.
                float spacing = Mathf.Lerp(6.5f, 3.6f, Smooth(2f, 16f, flat));
                if (trees.Any(t => (t - p).sqrMagnitude < spacing * spacing)) continue;
                var f = OnGround(p);
                float trunk = Rand(.2f, .36f);
                Pine(CellAt(p), f, Rand(12f, 21f), Rand(2.4f, 3.9f), trunk, rng.Next());
                boxes.Add((f + Vector3.up * 1.4f, new Vector3(trunk * 2.2f, 2.8f, trunk * 2.2f), Quaternion.Euler(0, Rand(0f, 90f), 0)));
                trees.Add(p); treeCount++;
            }
            // ---- a few pines on the open shore inside the trail ring (thin, so the shore stays open)
            for (int tries = 0; tries < 3000; tries++)
            {
                var p = new Vector3(Rand(-L.TrailA, L.TrailA), 0, Rand(-L.TrailB, L.TrailB));
                float e = L.LakeE(p), ring = p.x * p.x / (L.TrailA * L.TrailA) + p.z * p.z / (L.TrailB * L.TrailB);
                if (e < 1.14f || ring > .9f || !IsClear(p, 2f) || L.PartyLawn.Contains(p, 2f) || L.CreekDistance(p) < L.CreekHalf + 2f) continue;
                if (trees.Any(t => (t - p).sqrMagnitude < 12f * 12f)) continue;
                var f = OnGround(p);
                Pine(CellAt(p), f, Rand(11f, 17f), Rand(2.4f, 3.4f), .26f, rng.Next());
                boxes.Add((f + Vector3.up * 1.4f, new Vector3(.6f, 2.8f, .6f), Quaternion.identity));
                trees.Add(p); treeCount++;
            }
            // ---- ferns (they only look like cover: no collision, no sight block)
            for (int i = 0; i < 900; i++)
            {
                var p = new Vector3(Rand(-L.Fence, L.Fence), 0, Rand(-L.Fence, L.Fence));
                if (!WoodsGround(p, .6f) && !(L.LakeE(p) > 1.1f && FlatDistance(p.x, p.z) > .4f && IsClear(p, .5f) && Mathf.Abs(p.x) < L.Fence - 1f && Mathf.Abs(p.z) < L.Fence - 1f)) continue;
                var f = OnGround(p);
                float s = Rand(.5f, 1f);
                Fern(Under(p)[fern], f, s, rng.Next());
            }
            // ---- stumps and boulders
            var boulder = Flint(Mat("Boulder", new Color(.42f, .42f, .4f), .25f), "Rock022");
            for (int i = 0, placed = 0; i < 2000 && placed < 46; i++)
            {
                var p = new Vector3(Rand(-L.Fence, L.Fence), 0, Rand(-L.Fence, L.Fence));
                if (!WoodsGround(p, 1.2f) || trees.Any(t => (t - p).sqrMagnitude < 2.5f * 2.5f)) continue;
                var f = OnGround(p);
                if (placed % 2 == 0)
                {
                    float s = Rand(.8f, 1.9f);
                    Rock(CellAt(p)[boulder], f + Vector3.up * s * .22f, new Vector3(s * 1.3f, s * .75f, s), rng.Next(1000));
                    boxes.Add((f + Vector3.up * s * .3f, new Vector3(s * 1.1f, s * .7f, s * .85f), Quaternion.identity));
                }
                else
                {
                    CellAt(p)[logEnd].RLathe(f + Vector3.down * .1f, new[] { new Vector2(.45f, 0f), new Vector2(.36f, .15f), new Vector2(.34f, .55f) }, 9);
                    EndGrain(CellAt(p), f + Vector3.up * .45f, .34f, 9, Vector3.up);
                    boxes.Add((f + Vector3.up * .22f, new Vector3(.75f, .45f, .75f), Quaternion.identity));
                }
                KeepClear(p, 1.2f);
                placed++;
            }
            // ---- fallen trunks across lanes: guests vault them, Diddy goes round
            int logs = 0;
            for (int i = 0; i < 4000 && logs < 7; i++)
            {
                var p = new Vector3(Rand(-L.Fence, L.Fence), 0, Rand(-L.Fence, L.Fence));
                if (!WoodsGround(p, 4.5f) || trees.Any(t => (t - p).sqrMagnitude < 4f * 4f)) continue;
                float yaw = Rand(0f, 180f); var dir = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                var cross = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                bool landingsClear = true;
                foreach (int side in new[] { -1, 1 })
                {
                    var land = p + cross * (side * 1.7f);
                    if (groves.Any(gr => Vector3.Distance(gr.c, land) < gr.r * 1.2f + 1.6f) || trees.Any(t => (t - land).sqrMagnitude < 1.6f * 1.6f) || !IsClear(land, 1f)) landingsClear = false;
                }
                if (!landingsClear) continue;
                var f = OnGround(p);
                var a = f - dir * 3.4f + Vector3.up * .38f; var b = f + dir * 3.4f + Vector3.up * .42f;
                a.y = Height(a.x, a.z) + .38f; b.y = Height(b.x, b.z) + .42f;
                Tube(CellAt(p)[moss], a, b, .38f, 9);
                CellAt(p)[logEnd].FaceDisc(a, .37f, 9, -dir);
                Tube(CellAt(p)[bark], b, b + dir * .6f + Vector3.up * .5f, .12f, 5);
                Vault("Fallen trunk " + ++logs, (a + b) * .5f, yaw, new Vector3(6.8f, .8f, .75f), moss);
                KeepClear(p, 4.2f);
            }
            // ---- hollow logs to hide in
            int hollow = 0;
            foreach (var want in new[] { new Vector3(-48f, 0, 82f), new Vector3(36f, 0, -80f), new Vector3(64f, 0, 46f) })
            {
                Vector3? spot = null;
                for (int k = 0; k < 400 && spot == null; k++)
                {
                    var p = want + new Vector3(Rand(-9f, 9f), 0, Rand(-9f, 9f));
                    if (WoodsGround(p, 3.2f) && !trees.Any(t => (t - p).sqrMagnitude < 3.4f * 3.4f)) spot = p;
                }
                if (spot == null) { log.Add("WARN no room for a hollow log near " + want); continue; }
                var c = OnGround(spot.Value);
                float yaw = Rand(0f, 360f); var r = Quaternion.Euler(0, yaw, 0);
                var axis = r * Vector3.forward;
                var g = CellAt(c);
                // A shell of bark round a dark hollow, open at the end that faces the way in.
                for (int s = 0; s < 10; s++)
                {
                    if (s == 7) continue;
                    float a0 = s / 10f * Mathf.PI * 2f, a1 = (s + 1) / 10f * Mathf.PI * 2f;
                    Vector3 D(float a) => r * new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                    var p0 = c + Vector3.up * .72f + D(a0) * .78f; var p1 = c + Vector3.up * .72f + D(a1) * .78f;
                    var n = (D(a0) + D(a1)).normalized;
                    g[moss].Quad(p0 - axis * 2f, p1 - axis * 2f, p1 + axis * 2f, p0 + axis * 2f, n);
                    g[Mat("HollowDark", new Color(.04f, .03f, .025f), .05f)].Quad(p0 - axis * 2f - n * .1f, p1 - axis * 2f - n * .1f, p1 + axis * 2f - n * .1f, p0 + axis * 2f - n * .1f, -n);
                }
                g[logEnd].FaceDisc(c + Vector3.up * .72f - axis * 2f, .78f, 10, -axis);
                foreach (var (o, size) in new[] { (new Vector3(.62f, .72f, 0f), new Vector3(.25f, 1.5f, 4f)), (new Vector3(-.62f, .72f, 0f), new Vector3(.25f, 1.5f, 4f)), (new Vector3(0f, 1.4f, 0f), new Vector3(1.4f, .25f, 4f)), (new Vector3(0f, .72f, -1.9f), new Vector3(1.4f, 1.5f, .25f)) })
                    boxes.Add((c + r * o, size, r));
                Hide("Hollow log " + ++hollow, c + axis * .4f, yaw, 2.8f, new Vector3(1.4f, 1.6f, 1.6f));
                KeepClear(c, 3.2f);
            }
            // ---- the forest floor (its own random stream: the gameplay placements above must not shift)
            ForestFloor(Under, trees);
            // ---- the black wall of pines past the fence
            var farCells = new Dictionary<(int, int), Geo>();
            for (int i = 0; i < 5200; i++)
            {
                var p = new Vector3(Rand(-175f, 175f), 0, Rand(-175f, 175f));
                float edge = Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z));
                if (edge < L.Fence + 2.5f) continue;
                if (L.Gates.Any(gt => Vector3.Distance(gt, p) < 12f && edge < L.Fence + 30f && Vector3.Dot(p - gt, gt.normalized) < 30f && Mathf.Abs(Vector3.Dot(p - gt, Vector3.Cross(Vector3.up, gt.normalized))) < 4f)) continue;
                var key = (Mathf.FloorToInt(p.x / 64f), Mathf.FloorToInt(p.z / 64f));
                if (!farCells.TryGetValue(key, out var g)) farCells[key] = g = new Geo(4f);
                float y = edge < GroundHalf ? Height(p.x, p.z) : 1.55f;
                FarPine(g, new Vector3(p.x, y, p.z), Rand(13f, 24f), Rand(2.6f, 4.4f), Rand(0f, 6f));
            }
            var farRoot = Group(woodsRoot, "Pines past the fence (render only)");
            foreach (var kv in farCells)
            {
                var set = new GeoSet(4f); set.parts[needlesFar] = kv.Value;
                Emit(set, farRoot, $"Far pines {kv.Key.Item1}_{kv.Key.Item2}", ShadowCastingMode.Off, false);
            }
            var treesRoot = Group(woodsRoot, "Pines (32 m cells)");
            foreach (var kv in cells) Emit(kv.Value, treesRoot, $"Pines {kv.Key.Item1}_{kv.Key.Item2}");
            var underRoot = Group(woodsRoot, "Undergrowth (32 m cells)");
            foreach (var kv in undergrowthSet) Emit(kv.Value, underRoot, $"Undergrowth {kv.Key.Item1}_{kv.Key.Item2}", ShadowCastingMode.Off);
            Colliders(woodsRoot, "Woods", boxes);
            // Receipts in the woods too (outdoors at least half): one near each grove cluster on the far side of a lane.
            int marks = 0;
            foreach (var (c, r) in groves)
            {
                if (marks >= 4) break;
                var p = c + new Vector3(r + 1.8f, 0, 0);
                if (!WoodsGround(p, .8f)) continue;
                YardMarker(p); marks++;
            }
            log.Add($"woods: {groves.Count} groves, {treeCount} pines, {logs} fallen trunks, {hollow} hollow logs, far cells {farCells.Count}");
        }
    }
}
#endif
