#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    // 2026-10-28, from a phone playtest: the Detroit houses are hard to walk round (a dining table a step inside the front
    // door, coat stands at the bedroom door) and the mansion's partitions look unfinished (they stop 0.35-0.4 m under the
    // ceiling, openings run floor to ceiling with nothing over them, and some ends stop short of the next wall).
    //   - Houses: each door gets a clear zone (deep inside the outside doors, a swing plus a step either side of inner and
    //     closet doors) and a 1.1 m walkway joins the front and back doors. Furniture in any of them slides to the nearest
    //     spot that is clear, inside the house and not making a slot under 0.8 m against other furniture; a dining table
    //     takes its chairs with it. Only if nothing fits is a piece removed. Furniture keeps its collision.
    //   - Mansion (root 25): plaster tops up to the ceiling over every interior partition, a header over each opening
    //     between two pieces of the same wall (from 2.7 m, so doorways read as doorways), and slits under 0.6 m between a
    //     wall end and the next wall closed full height with collision.
    // The draw merge (StaticDrawMerge) is undone first so moved furniture takes its visuals, and re-run after. Then the
    // player navigation is re-baked, the district validated and occlusion re-baked.
    // Batch: -executeMethod ProjectHollywood.Editor.LayoutFixPass.ApplyAndVerify
    // Backup: Recordings/LayoutFix_2026-10-28/DetroitNeighborhood.before-layout-fix.unity. The house moves run once
    // (a second run finds root 25 and leaves the houses alone); the mansion root is rebuilt on each run.
    public static class LayoutFixPass
    {
        public const string RootName = "25 Layout fix 2026-10-28 — sealed mansion partitions";
        const string Out = LayoutFixSurvey.Out;
        const string Backup = Out + "/DetroitNeighborhood.before-layout-fix.unity";
        const int ScanLayer = 31;
        static readonly StringBuilder Log = new StringBuilder();

        public static void ApplyAndVerify()
        {
            Apply();
            StaticDrawMerge.Run();
            Expansion.ExpansionBuilder.BakePlayerNavigation();
            Expansion.ExpansionValidation.Run();
            OcclusionCullingBake.BakeMaps();
            LayoutFixSurvey.Plans();
            LayoutFixSurvey.MansionViews();
        }

        // Apply plus the review shots, without the merge, navigation and occlusion steps (for a first look).
        public static void ApplyAndShoot()
        {
            Apply();
            LayoutFixSurvey.MansionViews();
            LayoutFixSurvey.MansionGaps();
        }

        public static void Apply()
        {
            Log.Clear();
            Directory.CreateDirectory(Out);
            if (!File.Exists(Backup)) File.Copy(LayoutFixSurvey.Scene, Backup);
            var scene = EditorSceneManager.OpenScene(LayoutFixSurvey.Scene, OpenSceneMode.Single);
            int restored = 0;
            foreach (var r in StaticDrawMerge.Sources()) if (r != null) { r.enabled = true; restored++; }
            var merged = scene.GetRootGameObjects().FirstOrDefault(g => g.name == StaticDrawMerge.RootName);
            if (merged) Object.DestroyImmediate(merged);
            Log.AppendLine($"Draw merge undone: {restored} originals back on.");
            var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == RootName);
            bool housesDone = old != null;
            if (old) Object.DestroyImmediate(old);
            Physics.SyncTransforms();
            if (housesDone) Log.AppendLine("Houses: already cleared by an earlier run; left alone.");
            else Houses();
            Mansion(new GameObject(RootName).transform);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(Path.Combine(Out, "layout_fix_report.txt"), Log.ToString());
            Debug.Log("[LayoutFixPass]\n" + Log);
        }

        // ------------------------------------------------------------------ houses

        struct Zone { public Vector2 a, b; public float halfWidth; public string why; }

        static void Houses()
        {
            var lots = GameObject.Find("02 Modular Detroit lots").transform;
            var homes = GameObject.Find("07 Furnished households and daily life").transform;
            var checkpoints = homes.Find("Household access checkpoints");
            var doors = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude)
                .Where(t => t.name == "DoorLeaf" || t.name == "Solid moving closet leaf").ToList();
            int index = 0;
            foreach (Transform lot in lots)
            {
                index++;
                var home = homes.Cast<Transform>().FirstOrDefault(h => h.name.StartsWith($"Home {index:00}"));
                var shellCollider = lot.GetComponentsInChildren<Collider>().FirstOrDefault(c => c.name == "Walls");
                if (home == null || shellCollider == null) { Log.AppendLine($"{lot.name}: no home or shell, skipped"); continue; }
                var shell = shellCollider.bounds;
                float floor = home.position.y;
                var inside = new Rect(shell.min.x + .12f, shell.min.z + .12f, shell.size.x - .24f, shell.size.z - .24f);
                var zones = new List<Zone>();
                Vector2? front = null, back = null;
                foreach (var leaf in doors)
                {
                    var b = leaf.GetComponent<Collider>() ? leaf.GetComponent<Collider>().bounds : leaf.GetComponent<Renderer>().bounds;
                    var c = new Vector2(b.center.x, b.center.z);
                    if (c.x < shell.min.x - .3f || c.x > shell.max.x + .3f || c.y < shell.min.z - .3f || c.y > shell.max.z + .3f) continue;
                    if (b.center.y > floor + 2.5f || b.center.y < floor - .5f) continue;
                    bool alongX = b.size.x > b.size.z;
                    float width = Mathf.Max(b.size.x, b.size.z);
                    var normal = alongX ? Vector2.up : Vector2.right;
                    bool outer = alongX ? Mathf.Min(Mathf.Abs(c.y - shell.min.z), Mathf.Abs(c.y - shell.max.z)) < .3f
                                        : Mathf.Min(Mathf.Abs(c.x - shell.min.x), Mathf.Abs(c.x - shell.max.x)) < .3f;
                    if (outer)
                    {
                        var centre = new Vector2(shell.center.x, shell.center.z);
                        var inward = Vector2.Dot(centre - c, normal) > 0 ? normal : -normal;
                        float depth = Mathf.Max(2f, width + .8f);
                        zones.Add(new Zone { a = c, b = c + inward * depth, halfWidth = width / 2f + .25f, why = "outside door" });
                        if (Mathf.Abs(c.y - shell.min.z) < .3f || Mathf.Abs(c.y - shell.max.z) < .3f)
                        {
                            // The street side is the end nearer z = 0.
                            if (Mathf.Abs(c.y) < Mathf.Abs(shell.center.z)) front = c + inward * .3f; else back = c + inward * .3f;
                        }
                    }
                    else
                    {
                        // Inner rooms are small: a step either side of the opening, the leaf's own width.
                        zones.Add(new Zone { a = c - normal * .75f, b = c + normal * .75f, halfWidth = width / 2f, why = "inner door" });
                    }
                }
                if (front.HasValue && back.HasValue)
                {
                    var mid = new Vector2(shell.center.x, shell.center.z);
                    zones.Add(new Zone { a = front.Value, b = mid, halfWidth = .55f, why = "walkway" });
                    zones.Add(new Zone { a = mid, b = back.Value, halfWidth = .55f, why = "walkway" });
                }
                var marks = checkpoints ? checkpoints.Cast<Transform>().Where(t => inside.Contains(new Vector2(t.position.x, t.position.z)))
                    .Select(t => new Vector2(t.position.x, t.position.z)).ToList() : new List<Vector2>();
                Log.AppendLine($"== {home.name}: {zones.Count} clear zones ({zones.Count(z => z.why == "outside door")} outside doors), {marks.Count} checkpoints");
                ClearHome(home, floor, inside, zones, marks);
            }
        }

        static Rect Footprint(IEnumerable<Collider> colliders)
        {
            var list = colliders.ToList();
            float x0 = list.Min(c => c.bounds.min.x), x1 = list.Max(c => c.bounds.max.x), z0 = list.Min(c => c.bounds.min.z), z1 = list.Max(c => c.bounds.max.z);
            return Rect.MinMaxRect(x0, z0, x1, z1);
        }

        static bool Hits(Rect r, Zone z)
        {
            // The rectangle against a capsule-shaped zone: the nearest point of the segment to the rectangle.
            var closest = new Vector2(Mathf.Clamp((r.xMin + r.xMax) / 2f, r.xMin, r.xMax), Mathf.Clamp((r.yMin + r.yMax) / 2f, r.yMin, r.yMax));
            for (int i = 0; i <= 20; i++)
            {
                var p = Vector2.Lerp(z.a, z.b, i / 20f);
                var q = new Vector2(Mathf.Clamp(p.x, r.xMin, r.xMax), Mathf.Clamp(p.y, r.yMin, r.yMax));
                if ((p - q).magnitude < z.halfWidth) return true;
            }
            return false;
        }

        // Pieces a room can't do without: they move if they can, and otherwise stay.
        static readonly string[] Essential = { "bed", "sofa", "toilet", "vanity", "bathtub", "refrigerator", "range_stove", "sink_cabinet",
            "base_cabinet", "washer", "dryer", "tv_console", "dresser", "desk", "wardrobe", "armchair" };

        static bool IsEssential(Transform t) => Essential.Any(e => t.name.StartsWith(e));

        static void ClearHome(Transform home, float floor, Rect inside, List<Zone> zones, List<Vector2> marks)
        {
            var items = home.Cast<Transform>().Where(t => Solid(t).Any()).ToList();
            var groups = new List<List<Transform>>();
            var taken = new HashSet<Transform>();
            // Whatever stands on another piece (a television on its console) goes with it.
            var restsOn = new Dictionary<Transform, Transform>();
            foreach (var item in items)
            {
                var cols = Solid(item).ToList();
                if (cols.Min(c => c.bounds.min.y) < floor + .3f) continue;
                var fp = Footprint(cols);
                var under = items.FirstOrDefault(o => o != item && Solid(o).Min(c => c.bounds.min.y) < floor + .3f && Gap(fp, Footprint(Solid(o))) <= 0f);
                if (under != null) restsOn[item] = under;
            }
            // So does decor with no collision of its own (a lamp or a vase on a table).
            foreach (Transform decor in home)
            {
                if (items.Contains(decor)) continue;
                var rs = decor.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0) continue;
                var db = rs[0].bounds; foreach (var r in rs) db.Encapsulate(r.bounds);
                if (db.min.y < floor + .3f) continue;
                var at = new Vector2(db.center.x, db.center.z);
                var under = items.FirstOrDefault(o => { var cols = Solid(o).ToList(); return Footprint(cols).Contains(at) && Mathf.Abs(cols.Max(c => c.bounds.max.y) - db.min.y) < .2f; });
                if (under != null) restsOn[decor] = under;
            }
            // Chains: a vase on a television on its console.
            foreach (var key in restsOn.Keys.ToList())
            {
                var t = restsOn[key];
                for (int guard = 0; guard < 4 && restsOn.ContainsKey(t); guard++) t = restsOn[t];
                restsOn[key] = t;
            }
            // A dining table carries the chairs pulled up to it.
            foreach (var table in items.Where(t => t.name.StartsWith("dining_table")))
            {
                var fp = Footprint(Solid(table));
                var set = new List<Transform> { table };
                foreach (var chair in items.Where(t => t.name.StartsWith("dining_chair") && !taken.Contains(t)))
                    if (Gap(fp, Footprint(Solid(chair))) < .7f) { set.Add(chair); taken.Add(chair); }
                taken.Add(table); groups.Add(set);
            }
            foreach (var item in items)
                if (!taken.Contains(item) && !restsOn.ContainsKey(item)) groups.Add(new List<Transform> { item });
            foreach (var group in groups)
                foreach (var kv in restsOn) if (group.Contains(kv.Value) && !group.Contains(kv.Key)) group.Add(kv.Key);

            // Big pieces first: they have the fewest places to go.
            foreach (var group in groups.OrderByDescending(g => { var f = Footprint(g.SelectMany(Solid)); return f.width * f.height; }).ToList())
            {
                var blocking = Blocking(group, zones);
                if (blocking.Count == 0) continue;
                string label = Label(group);
                if (Place(group, floor, inside, zones, marks, blocking)) continue;
                // A dining set gives up the chairs in the way and tries again with the rest.
                if (group[0].name.StartsWith("dining_table") && group.Count > 1)
                {
                    var inWay = group.Skip(1).Where(c => c.name.StartsWith("dining_chair") && zones.Any(z => Hits(Footprint(Solid(c)), z))).ToList();
                    foreach (var c in inWay)
                    {
                        group.Remove(c);
                        foreach (var d in restsOn.Where(kv => kv.Value == c).Select(kv => kv.Key).ToList()) { group.Remove(d); Object.DestroyImmediate(d.gameObject); }
                        Object.DestroyImmediate(c.gameObject);
                    }
                    Physics.SyncTransforms();
                    if (inWay.Count > 0) Log.AppendLine($"   removed {inWay.Count} dining chair(s) in the {string.Join(", ", blocking)}");
                    blocking = Blocking(group, zones);
                    if (blocking.Count == 0 || Place(group, floor, inside, zones, marks, blocking)) continue;
                }
                bool doorway = blocking.Any(b => b != "inner door");
                if (group.Any(IsEssential) || (!doorway && group[0].name.StartsWith("dining_table")))
                {
                    Log.AppendLine($"   kept {Label(group)}: no clear spot in its room (in the {string.Join(", ", blocking)})");
                    continue;
                }
                foreach (var g in group) Object.DestroyImmediate(g.gameObject);
                Physics.SyncTransforms();
                Log.AppendLine($"   removed {label}: no clear spot in its room (was in the {string.Join(", ", blocking)})");
            }
        }

        static List<string> Blocking(List<Transform> group, List<Zone> zones)
        {
            var fp = Footprint(group.SelectMany(Solid));
            return zones.Where(z => Hits(fp, z)).Select(z => z.why).Distinct().ToList();
        }

        static string Label(List<Transform> group) => string.Join(" + ", group.Select(g => g.name.Split('—')[0].Trim()));

        static bool Place(List<Transform> group, float floor, Rect inside, List<Zone> zones, List<Vector2> marks, List<string> blocking)
        {
            var fp = Footprint(group.SelectMany(Solid));
            if (!TryPlace(group, floor, inside, zones, marks, out var offset, out float turn)) return false;
            foreach (var g in group)
            {
                Undo.RecordObject(g, "Layout fix");
                if (turn != 0f) g.RotateAround(new Vector3(fp.center.x, floor, fp.center.y), Vector3.up, turn);
                g.position += offset;
            }
            Physics.SyncTransforms();
            Log.AppendLine($"   moved {Label(group)} {offset.magnitude:F2} m{(turn != 0 ? $", turned {turn:F0}" : "")} (was in the {string.Join(", ", blocking)})");
            return true;
        }

        static IEnumerable<Collider> Solid(Transform t) => t.GetComponentsInChildren<Collider>().Where(c => !c.isTrigger && c.enabled);

        static float Gap(Rect a, Rect b)
        {
            float dx = Mathf.Max(0f, Mathf.Max(a.xMin - b.xMax, b.xMin - a.xMax)), dz = Mathf.Max(0f, Mathf.Max(a.yMin - b.yMax, b.yMin - a.yMax));
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        static bool TryPlace(List<Transform> group, float floor, Rect inside, List<Zone> zones, List<Vector2> marks, out Vector3 best, out float bestTurn)
        {
            best = Vector3.zero; bestTurn = 0f;
            var colliders = group.SelectMany(Solid).ToList();
            var own = new HashSet<Collider>(group.SelectMany(g => g.GetComponentsInChildren<Collider>()));
            var fp = Footprint(colliders);
            foreach (float turn in new[] { 0f, 180f, 90f, 270f })
            {
                // The footprint after the turn about its centre.
                var size = (turn == 90f || turn == 270f) ? new Vector2(fp.height, fp.width) : fp.size;
                for (float radius = .1f; radius <= 2.51f; radius += .1f)
                    for (int a = 0; a < 32; a++)
                    {
                        float angle = a * Mathf.PI * 2f / 32f;
                        var shift = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                        var centre = fp.center + shift;
                        var r = new Rect(centre - size / 2f, size);
                        if (r.xMin < inside.xMin || r.xMax > inside.xMax || r.yMin < inside.yMin || r.yMax > inside.yMax) continue;
                        if (zones.Any(z => Hits(r, z))) continue;
                        if (marks.Any(m => Gap(r, new Rect(m - Vector2.one * .3f, Vector2.one * .6f)) <= 0f)) continue;
                        float top = colliders.Max(c => c.bounds.max.y) - floor;
                        var half = new Vector3(r.width / 2f + .03f, Mathf.Max(.1f, top / 2f - .06f), r.height / 2f + .03f);
                        var mid = new Vector3(r.center.x, floor + .08f + half.y, r.center.y);
                        if (Physics.OverlapBox(mid, half, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore).Any(h => !own.Contains(h))) continue;
                        // No slot a player has to squeeze through: furniture within 0.8 m must not be other furniture.
                        var near = Physics.OverlapBox(mid, half + new Vector3(.8f, 0f, .8f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                        if (near.Any(h => !own.Contains(h) && h.GetComponentInParent<Transform>() != null && IsFurniture(h) && Gap(r, Flat(h.bounds)) > .05f)) continue;
                        // Same room: nothing but furniture between where it was and where it goes.
                        var from = new Vector3(fp.center.x, floor + .6f, fp.center.y); var to = new Vector3(r.center.x, floor + .6f, r.center.y);
                        if (Physics.RaycastAll(from, (to - from).normalized, (to - from).magnitude, ~0, QueryTriggerInteraction.Ignore)
                            .Any(h => !own.Contains(h.collider) && !IsFurniture(h.collider))) continue;
                        best = new Vector3(shift.x, 0f, shift.y); bestTurn = turn;
                        return true;
                    }
            }
            return false;
        }

        static Rect Flat(Bounds b) => Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z);

        static bool IsFurniture(Collider c)
        {
            for (var t = c.transform; t != null; t = t.parent)
                if (t.parent != null && t.parent.name == "07 Furnished households and daily life") return true;
            return false;
        }

        // ------------------------------------------------------------------ mansion

        static void Mansion(Transform root)
        {
            var mansion = GameObject.Find("10 Original mansion — recovered architecture and interior").transform;
            float[] floors = { -4.75f, .25f, 5.5f, 10.25f };
            var all = LayoutFixSurvey.MansionWalls(mansion, floors);
            var walls = all.Where(Partition).ToList();
            // Tops go on every wall piece, outer walls too (their top edge stops short of the roof slab in places).
            var topped = all.Where(w => !(w.r.name.Contains("Door") || w.r.name.Contains("door") || w.r.name.Contains("linen") ||
                                          w.r.sharedMaterials.Any(m => m && (m.name.Contains("Fabric") || m.name.Contains("linen"))))).ToList();
            var temp = new List<GameObject>();
            var owner = new Dictionary<Collider, Renderer>();
            foreach (var mf in mansion.GetComponentsInChildren<MeshFilter>())
            {
                var r = mf.GetComponent<Renderer>();
                if (r == null || !r.enabled || mf.sharedMesh == null || !mf.gameObject.activeInHierarchy) continue;
                var go = new GameObject("scan") { layer = ScanLayer };
                go.transform.SetParent(mf.transform, false);
                var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh;
                owner[mc] = r; temp.Add(go);
            }
            Physics.SyncTransforms();
            int mask = 1 << ScanLayer;
            int tops = 0, headers = 0, slits = 0;
            var ceilingOver = new Dictionary<Renderer, float>();
            try
            {
                var topsRoot = Group(root, "Plaster tops to the ceiling");
                foreach (var w in topped)
                {
                    float? gap = CeilingGap(w, mask, owner);
                    if (gap == null) continue;
                    ceilingOver[w.r] = gap.Value;
                    if (gap.Value < .03f) continue;
                    var b = w.b;
                    Box(topsRoot, $"Top over {w.r.name}", new Vector3(b.center.x, b.max.y + gap.Value / 2f, b.center.z),
                        new Vector3(b.size.x, gap.Value + .04f, b.size.z), Plaster(w.r), collide: false);
                    tops++;
                }

                var headerRoot = Group(root, "Headers over openings");
                var used = new HashSet<(Renderer, Renderer)>();
                foreach (var w in walls)
                    foreach (var o in walls)
                    {
                        if (w.r == o.r || w.alongX != o.alongX || Mathf.Abs(w.floor - o.floor) > .1f || used.Contains((o.r, w.r))) continue;
                        float line = w.alongX ? w.b.center.z : w.b.center.x, other = w.alongX ? o.b.center.z : o.b.center.x;
                        if (Mathf.Abs(line - other) > .08f) continue;
                        float wEnd = w.alongX ? w.b.max.x : w.b.max.z, oStart = w.alongX ? o.b.min.x : o.b.min.z;
                        float span = oStart - wEnd;
                        if (span < .6f || span > 4.5f) continue;
                        // Nothing else of this wall line in between (a nearer piece pairs instead).
                        if (walls.Any(x => x.r != w.r && x.r != o.r && x.alongX == w.alongX && Mathf.Abs((w.alongX ? x.b.center.z : x.b.center.x) - line) < .08f &&
                                           (w.alongX ? x.b.center.x : x.b.center.z) > wEnd && (w.alongX ? x.b.center.x : x.b.center.z) < oStart)) continue;
                        float headY = w.floor + 2.7f;
                        float top = Mathf.Min(w.b.max.y + (ceilingOver.TryGetValue(w.r, out var g1) ? g1 : 0f), o.b.max.y + (ceilingOver.TryGetValue(o.r, out var g2) ? g2 : 0f));
                        if (top - headY < .25f) continue;
                        float midAlong = (wEnd + oStart) / 2f;
                        var mid = w.alongX ? new Vector3(midAlong, headY - .4f, line) : new Vector3(line, headY - .4f, midAlong);
                        // Something already spans it (a transom, a header, a door), or it is a stair opening.
                        if (Physics.Raycast(mid, Vector3.up, top - mid.y - .05f, mask)) continue;
                        if (Physics.OverlapBox(new Vector3(mid.x, w.floor + 1.2f, mid.z), new Vector3(.3f, .9f, .3f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)
                            .Any(c => c.name.Contains("Door") || c.transform.parent != null && c.transform.parent.name.Contains("Door"))) continue;
                        float thick = Mathf.Max(Mathf.Min(w.b.size.x, w.b.size.z), Mathf.Min(o.b.size.x, o.b.size.z));
                        var centre = w.alongX ? new Vector3(midAlong, (headY + top) / 2f, line) : new Vector3(line, (headY + top) / 2f, midAlong);
                        var size = w.alongX ? new Vector3(span + .04f, top - headY, thick) : new Vector3(thick, top - headY, span + .04f);
                        Box(headerRoot, $"Header between {w.r.name} and {o.r.name}", centre, size, Plaster(w.r), collide: true);
                        used.Add((w.r, o.r)); headers++;
                    }

                var slitRoot = Group(root, "Closed slits at wall ends");
                foreach (var w in walls)
                    foreach (int sign in new[] { -1, 1 })
                    {
                        var dir = w.alongX ? new Vector3(sign, 0f, 0f) : new Vector3(0f, 0f, sign);
                        float endAlong = w.alongX ? (sign > 0 ? w.b.max.x : w.b.min.x) : (sign > 0 ? w.b.max.z : w.b.min.z);
                        var end = w.alongX ? new Vector3(endAlong, 0f, w.b.center.z) : new Vector3(w.b.center.x, 0f, endAlong);
                        float best = float.MaxValue; bool door = false;
                        foreach (float h in new[] { 1f, 2.4f })
                        {
                            var from = end - dir * .02f + Vector3.up * (w.floor + h);
                            if (!Physics.Raycast(from, dir, out var hit, .62f, mask) || !owner.TryGetValue(hit.collider, out var other) || other == w.r) { best = float.MaxValue; break; }
                            if (other.name.Contains("Door") || other.transform.parent != null && other.transform.parent.name.Contains("Door")) door = true;
                            best = Mathf.Min(best, hit.distance - .02f);
                        }
                        if (door || best > .6f || best < .02f) continue;
                        float thick = Mathf.Min(w.b.size.x, w.b.size.z), height = w.b.size.y;
                        var centre = end + dir * (best / 2f) + Vector3.up * (w.b.min.y + height / 2f);
                        var size = w.alongX ? new Vector3(best + .04f, height, thick) : new Vector3(thick, height, best + .04f);
                        Box(slitRoot, $"Slit closed at {w.r.name}", centre, size, Plaster(w.r), collide: true);
                        slits++;
                    }
            }
            finally { foreach (var go in temp) Object.DestroyImmediate(go); Physics.SyncTransforms(); }
            Log.AppendLine($"Mansion: {walls.Count} partitions, {topped.Count} wall pieces; {tops} tops, {headers} headers, {slits} slits closed.");
        }

        // Interior partitions only: plaster or the recovered interior wall, not facade glazing, doors or curtains.
        static bool Partition(LayoutFixSurvey.Wall w)
        {
            string n = w.r.name;
            if (n.Contains("Door") || n.Contains("door") || n.Contains("linen") || n.Contains("Glass")) return false;
            var mats = w.r.sharedMaterials.Where(m => m).Select(m => m.name).ToList();
            if (mats.Any(m => m.Contains("Glass") || m.Contains("Fabric") || m.Contains("linen"))) return false;
            return n.Contains("Plaster wall") || n.Contains("Wall_Int") || mats.Any(m => m.Contains("plaster") || m.Contains("Plaster001"));
        }

        // How far the ceiling is over the wall top, if it is the same height all along (no answer over double height).
        static float? CeilingGap(LayoutFixSurvey.Wall w, int mask, Dictionary<Collider, Renderer> owner)
        {
            var gaps = new List<float>();
            foreach (float t in new[] { .15f, .5f, .85f })
            {
                var p = w.alongX ? new Vector3(Mathf.Lerp(w.b.min.x, w.b.max.x, t), w.b.max.y - .01f, w.b.center.z)
                                 : new Vector3(w.b.center.x, w.b.max.y - .01f, Mathf.Lerp(w.b.min.z, w.b.max.z, t));
                var hits = Physics.RaycastAll(p, Vector3.up, 1.2f, mask).Where(h => !owner.TryGetValue(h.collider, out var r) || r != w.r).ToList();
                if (hits.Count == 0) return null;
                gaps.Add(hits.Min(h => h.distance) - .01f);
            }
            if (gaps.Max() - gaps.Min() > .12f) return null;
            return Mathf.Max(0f, gaps.Min());
        }

        static Material Plaster(Renderer r) =>
            r.sharedMaterials.FirstOrDefault(m => m && (m.name.Contains("plaster") || m.name.Contains("Plaster"))) ??
            r.sharedMaterials.FirstOrDefault(m => m && !m.name.Contains("Glass") && !m.name.Contains("Chrome") && !m.name.Contains("aluminium")) ??
            r.sharedMaterials.FirstOrDefault(m => m && !m.name.Contains("Glass")) ?? r.sharedMaterials.LastOrDefault(m => m);

        static Transform Group(Transform parent, string name)
        {
            var t = new GameObject(name).transform; t.SetParent(parent, false); return t;
        }

        static void Box(Transform parent, string name, Vector3 centre, Vector3 size, Material material, bool collide)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name.Length > 120 ? name.Substring(0, 120) : name;
            go.transform.SetParent(parent, false);
            go.transform.position = centre; go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (!collide) Object.DestroyImmediate(go.GetComponent<BoxCollider>());
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        }
    }
}
#endif
