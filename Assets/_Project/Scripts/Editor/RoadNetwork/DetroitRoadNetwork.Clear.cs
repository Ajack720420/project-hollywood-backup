#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.RoadNetwork
{
    // Making room for the roads: grading the ground, moving what stood there, cutting grass and slabs.
    public static partial class DetroitRoadNetwork
    {
        const string Woods = "05 Woodland buffer and security perimeter", GroundName = "Rolling forest ground with dirt loop";
        const float Datum = -.037f, Verge = 2.9f;                            // the ground mesh has a vertex every 2 m: level for one full cell beyond the edge
        const int Columns = 151, Rows = 166; const float GroundX = -130, GroundZ = -130, Spacing = 2;
        static readonly Rect GardenWalk = Rect.MinMaxRect(46, 44, 50, 74);
        static Vector3[] oldGround, newGround;

        // ---------------------------------------------------------------- ground
        // Level with the road for a verge's width, then an even bank back to the natural ground: no steeper than it must be,
        // and on the hills outside the gates a proper cutting.
        static float Graded(float x, float z, float y)
        {
            if (Mathf.Abs(x) < 48.5f && Mathf.Abs(z) < 48.5f) return y;      // the neighbourhood's own ground slab lies here
            float d = DetroitRoadLayout.Distance(x, z); if (d > 18) return y;
            float target = Datum + DetroitRoadLayout.Hill(x), bank = Mathf.Clamp(2.5f + Mathf.Abs(y - target) * 1.7f, 3f, 10f);
            return Mathf.Lerp(target, y, Mathf.SmoothStep(0, 1, (d - Verge) / bank));
        }

        static void Grade()
        {
            var ground = All().First(t => t.name == GroundName); var collider = ground.GetComponent<MeshCollider>(); var filter = ground.GetComponent<MeshFilter>();
            oldGround = collider.sharedMesh.vertices.Select(ground.TransformPoint).ToArray();
            if (oldGround.Length != Columns * Rows || (oldGround[Columns + 1] - new Vector3(GroundX + Spacing, oldGround[Columns + 1].y, GroundZ + Spacing)).magnitude > .01f)
                throw new InvalidOperationException($"Unexpected ground mesh: {oldGround.Length} vertices, second row starts {oldGround[Columns]}");
            newGround = oldGround.Select(p => new Vector3(p.x, Graded(p.x, p.z, p.y), p.z)).ToArray();
            int changed = 0; float down = 0, up = 0;
            for (int i = 0; i < newGround.Length; i++) { float d = newGround[i].y - oldGround[i].y; if (Mathf.Abs(d) > .002f) changed++; down = Mathf.Min(down, d); up = Mathf.Max(up, d); }
            Mesh Apply(Mesh source, string name)
            {
                if (source.vertexCount != oldGround.Length) throw new InvalidOperationException("Ground render and collision meshes differ");
                var m = Object.Instantiate(source); m.name = name; m.vertices = newGround.Select(ground.InverseTransformPoint).ToArray();
                m.RecalculateNormals(); m.RecalculateBounds(); return Keep(m, "Ground");
            }
            filter.sharedMesh = Apply(filter.sharedMesh, "WoodlandGround_Roads_PoolCut"); collider.sharedMesh = Apply(collider.sharedMesh, "WoodlandGround_Roads");
            Physics.SyncTransforms();
            Log.Add($"Ground: {changed} of {newGround.Length} vertices graded, {down:F2} to +{up:F2} m");
        }

        static float GroundHeight(Vector3[] g, float x, float z)
        {
            float gx = Mathf.Clamp((x - GroundX) / Spacing, 0, Columns - 1.001f), gz = Mathf.Clamp((z - GroundZ) / Spacing, 0, Rows - 1.001f);
            int i = Mathf.FloorToInt(gx), j = Mathf.FloorToInt(gz); float u = gx - i, v = gz - j;
            float a = g[j * Columns + i].y, b = g[j * Columns + i + 1].y, c = g[(j + 1) * Columns + i].y, d = g[(j + 1) * Columns + i + 1].y;
            return u + v <= 1 ? a + (b - a) * u + (c - a) * v : d + (c - d) * (1 - u) + (b - d) * (1 - v);
        }

        static bool OwnSlab(float x, float z) => Mathf.Abs(x) < 50 && Mathf.Abs(z) < 50;
        static float Lift(float x, float z) => OwnSlab(x, z) ? 0 : GroundHeight(newGround, x, z) - GroundHeight(oldGround, x, z);

        // ---------------------------------------------------------------- woods
        sealed class Plant { public Transform t; public Vector2 at; public float body, need; public Transform visual; }

        static void ClearWoods()
        {
            var plants = new List<Plant>();
            var woods = scene.GetRootGameObjects().First(g => g.name == Woods).transform;
            foreach (Transform group in woods)
            {
                if (group.name == GroundName || group.name.StartsWith("Security fence") || group.name.StartsWith("Ground fill") || group.name.StartsWith("Forest floor") || group.name.StartsWith("Trail")) continue;
                foreach (var t in Units(group)) AddPlant(plants, t);
            }
            foreach (var group in All().Where(t => t.name.StartsWith("Hill woodland outside the fence")).ToList()) foreach (var t in Units(group)) AddPlant(plants, t);
            foreach (var t in All().Where(t => t.name == "Buffer tree").ToList()) AddPlant(plants, t);
            // Each boulder is drawn by a separate piece of layered stone over its old collision.
            var stones = All().Where(t => t.name.StartsWith("Woodland boulder ") && t.TryGetComponent<MeshRenderer>(out _)).ToList();
            foreach (var p in plants.Where(p => p.t.name.StartsWith("Mossy boulder")))
            {
                var near = stones.OrderBy(s => Flat(s.GetComponent<MeshRenderer>().bounds.center, p.at)).FirstOrDefault();
                if (near && Flat(near.GetComponent<MeshRenderer>().bounds.center, p.at) < 1.2f) { p.visual = near; stones.Remove(near); }
            }
            Log.Add($"Woods: {plants.Count} trees, shrubs and boulders; {stones.Count} boulder models without a collider");

            int moved = 0, lifted = 0; float farthest = 0;
            foreach (var p in plants.OrderBy(p => p.need))
            {
                var from = p.at; var to = p.at;
                if (OffRoad(p.at) < p.need && !FindRoom(p, plants, out to)) { Failures.Add($"No room beside the road for {p.t.name} at {p.at}"); continue; }
                float y = (OwnSlab(to.x, to.y) ? -.02f : GroundHeight(newGround, to.x, to.y)) - (OwnSlab(from.x, from.y) ? -.02f : GroundHeight(oldGround, from.x, from.y));
                var shift = new Vector3(to.x - from.x, y, to.y - from.y); if (shift.magnitude < .01f) continue;
                p.t.position += shift; if (p.visual) p.visual.position += shift; p.at = to;
                if (to != from) { moved++; farthest = Mathf.Max(farthest, (to - from).magnitude); Log.Add($"  {p.t.name} {from:F1} -> {to:F1}"); } else lifted++;
            }
            Log.Add($"Woods: {moved} moved off the roads (farthest {farthest:F1} m), {lifted} set down on the graded ground");

            // Anything else standing on ground that moved.
            var other = new List<string>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (!r.enabled || r.transform.IsChildOf(woods) || r.transform.root == root) continue; var b = r.bounds; if (b.size.x > 14 || b.size.z > 14 || b.min.y > 4) continue;
                float d = Lift(b.center.x, b.center.z);
                if (Mathf.Abs(d) > .03f && !plants.Any(p => p.visual == r.transform) && !r.transform.parent.name.StartsWith("Hill woodland")) other.Add($"{PathOf(r.transform)} at {b.center:F1}: ground {d:F2}");
            }
            foreach (var t in All().Where(t => t.root != woods && t.root != root && !t.GetComponent<MeshRenderer>() && t.childCount == 0 && Mathf.Abs(t.position.y) < 3 && Mathf.Abs(Lift(t.position.x, t.position.z)) > .03f))
                other.Add($"{PathOf(t)} at {t.position:F1}: ground {Lift(t.position.x, t.position.z):F2}");
            Log.Add($"Other pieces on graded ground: {other.Count}"); Log.AddRange(other.Take(60).Select(s => "  " + s));
        }

        // Distance to the nearest road, or to the garden walk between the alley and the mansion's east garden.
        static float OffRoad(Vector2 p)
        {
            float qx = Mathf.Max(GardenWalk.xMin - p.x, p.x - GardenWalk.xMax), qz = Mathf.Max(GardenWalk.yMin - p.y, p.y - GardenWalk.yMax);
            float walk = new Vector2(Mathf.Max(qx, 0), Mathf.Max(qz, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qz), 0);
            return Mathf.Min(DetroitRoadLayout.Distance(p), walk + .5f);
        }

        static float Flat(Vector3 a, Vector2 b) => new Vector2(a.x - b.x, a.z - b.y).magnitude;

        static IEnumerable<Transform> Units(Transform group)
        {
            if (group.GetComponent<Renderer>() || group.GetComponent<Collider>() || group.GetComponent<LODGroup>()) { yield return group; yield break; }
            foreach (Transform c in group)
            {
                bool folder = c.childCount > 0 && !c.GetComponent<Renderer>() && !c.GetComponent<Collider>() && !c.GetComponent<LODGroup>() && c.localPosition == Vector3.zero;
                if (folder) { foreach (var x in Units(c)) yield return x; } else yield return c;
            }
        }

        static void AddPlant(List<Plant> plants, Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(true); var cs = t.GetComponentsInChildren<Collider>(true).Where(c => c.enabled && !c.isTrigger).ToArray();
            if (rs.Length == 0 && cs.Length == 0) return;
            Bounds All(IEnumerable<Bounds> b) => b.Aggregate((x, y) => { x.Encapsulate(y); return x; });
            var look = rs.Length > 0 ? All(rs.Select(r => r.bounds)) : All(cs.Select(c => c.bounds)); var solid = cs.Length > 0 ? All(cs.Select(c => c.bounds)) : look;
            bool tree = look.size.y > 4; var p = new Plant { t = t, at = new Vector2(solid.center.x, solid.center.z) };
            if (tree && cs.Length == 0) p.at = new Vector2(t.position.x, t.position.z);
            p.body = tree && cs.Length == 0 ? .35f : Mathf.Max(solid.extents.x, solid.extents.z) * (cs.Length == 0 ? .8f : 1);
            p.need = p.body + (tree ? .9f : .55f);
            // Spruces are skirted with branches down to the ground.
            if (t.name.Contains("Spruce") && tree || tree && rs.Any(r => r.sharedMaterials.Any(m => m && m.name.Contains("Spruce")))) p.need = Mathf.Max(p.need, Mathf.Max(look.extents.x, look.extents.z) * .8f);
            plants.Add(p);
        }

        // The nearest clear spot off the road, on the same side of the fence, not inside another trunk, boulder or building.
        static bool FindRoom(Plant p, List<Plant> plants, out Vector2 spot)
        {
            bool inside = p.at.x > DetroitRoadLayout.WestGate && p.at.x < DetroitRoadLayout.EastGate; spot = p.at;
            for (float reach = .4f; reach < 14f; reach += .4f)
            {
                float best = float.MinValue;
                for (int k = 0; k < 32; k++)
                {
                    float a = k * Mathf.PI / 16; var q = p.at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * reach;
                    float road = OffRoad(q); if (road < p.need) continue;
                    if (inside && (q.x < DetroitRoadLayout.WestGate + 1.2f || q.x > DetroitRoadLayout.EastGate - 1.2f || Mathf.Abs(q.x) < 50.4f && Mathf.Abs(q.y) < 50.4f)) continue;
                    if (!inside && (q.x > DetroitRoadLayout.WestGate - 2.5f && q.x < 0 || q.x < DetroitRoadLayout.EastGate + 2.5f && q.x > 0)) continue;
                    float gap = plants.Where(o => o != p).Select(o => (o.at - q).magnitude - o.body - p.body).DefaultIfEmpty(9).Min(); if (gap < .35f) continue;
                    if (Physics.OverlapSphere(new Vector3(q.x, GroundHeight(newGround, q.x, q.y) + 1.2f, q.y), .9f, ~0, QueryTriggerInteraction.Ignore).Any(c => c.name != GroundName && !c.transform.IsChildOf(p.t))) continue;
                    float score = Mathf.Min(gap, 2) + Mathf.Min(road - p.need, 1); if (score > best) { best = score; spot = q; }
                }
                if (best > float.MinValue) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- signs, lamps, cars
        static void MoveFurniture()
        {
            // Signs that stood in the new roadway go to the verge beside it, the lamp in the north lane to its far side.
            Shift("west wayfinding marker", Rect.MinMaxRect(-48.75f, 2.75f, -47.3f, 4.05f), new Vector3(0, 0, 3.4f));
            Shift("west trail marker", Rect.MinMaxRect(-49.4f, 2.4f, -48.8f, 3.2f), new Vector3(0, 0, 4.6f));
            Shift("east wayfinding marker", Rect.MinMaxRect(47.3f, 2.75f, 48.75f, 4.05f), new Vector3(0, 0, -10.2f));
            Shift("north lane lamp", Rect.MinMaxRect(58.9f, 35.2f, 60.3f, 36.8f), new Vector3(0, 0, 4.7f));

            // Two name signs hung in mid-air, blank to anyone on the road, one of them across the mansion's drive.
            NameSign("EIGHT MILE CT", "EIGHT MILE COURT", new Vector3(-42, 2.7f, 5.7f), new Vector3(-40.6f, 2.7f, 5.85f));
            NameSign("SERVICE ALLEY", "SERVICE ALLEY", new Vector3(0, 2.6f, 43.8f), new Vector3(-6.6f, 2.6f, 44.6f));

            var dressing = All().First(t => t.name == "Court, car park and lane dressing");
            void Car(Vector2 at, Vector2 to, float yaw)
            {
                var car = dressing.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("DHB_Car_") && Flat(t.position, at) < .6f) ?? throw new InvalidOperationException("No parked car at " + at);
                car.SetPositionAndRotation(new Vector3(to.x, car.position.y, to.y), Quaternion.Euler(0, yaw, 0)); Log.Add($"{car.name}: {at} -> {to}");
            }
            Car(new Vector2(67.2f, 4.6f), new Vector2(67.2f, 6.95f), 90); Car(new Vector2(76.8f, 4.4f), new Vector2(80f, 6.95f), 90);
            Car(new Vector2(70.4f, -6.6f), new Vector2(72f, -8.35f), 0); Car(new Vector2(83.2f, -6.4f), new Vector2(81.6f, -8.35f), 180);

            // The street's own lamps stop at x -38; the runs to both gates were dark.
            var modelled = All().First(t => t.name.StartsWith("Street lamps (modelled"));
            Transform Near(IEnumerable<Transform> from) => from.OrderBy(t => Flat(t.position, new Vector2(-38, -5.8f))).First();
            var lamp = Near(All().Where(t => t.name == "Street lamp" && t.GetComponentInChildren<Light>(true))); var model = Near(modelled.Cast<Transform>());
            var lamps = Group("Street lamps on the way to the gates");
            foreach (var at in new[] { new Vector3(-50.6f, 0, -5.95f), new Vector3(-66.6f, 0, 5.95f), new Vector3(86.4f, 0, 6.1f) })
            {
                var light = Object.Instantiate(lamp.gameObject, lamps); light.name = lamp.name; light.transform.position = at + Vector3.up * lamp.position.y;
                foreach (var l in light.GetComponentsInChildren<Light>(true)) l.shadows = LightShadows.None;
                var post = Object.Instantiate(model.gameObject, lamps); post.name = model.name; post.transform.position = light.transform.position + (model.position - lamp.position);
                foreach (var r in post.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = true;
            }
            Log.Add($"Three street lamps copied from {PathOf(lamp)}");
        }

        static void NameSign(string name, string text, Vector3 from, Vector3 to)
        {
            Shift("name sign " + name, Rect.MinMaxRect(from.x - 1.8f, from.z - .09f, from.x + 1.8f, from.z + .09f), to - from, from.y - .35f, from.y + .35f);
            var g = Group("Name sign " + text); var paint = MaterialNamed("Metal_BlackPaint");
            foreach (float side in new[] { -1f, 1f })
            {
                var post = GameObject.CreatePrimitive(PrimitiveType.Cube); post.name = "Post"; post.transform.SetParent(g, false); float height = to.y + .33f;
                post.transform.position = new Vector3(to.x + side * 1.5f, height * .5f - .05f, to.z + .085f); post.transform.localScale = new Vector3(.09f, height + .1f, .09f);
                post.GetComponent<MeshRenderer>().sharedMaterial = paint;
                foreach (var c in Physics.OverlapBox(post.transform.position + Vector3.up * .3f, new Vector3(.1f, height * .4f, .1f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) if (c.gameObject != post && c.name != "Sign plate") Failures.Add($"{name}: post stands in {c.name}");
            }
            var sample = All().Where(t => t.name == "Wayfinding post").SelectMany(t => t.GetComponentsInChildren<TextMesh>(true)).First(t => t.GetComponent<MeshRenderer>().enabled);
            var lettering = Object.Instantiate(sample.gameObject, g).GetComponent<TextMesh>(); lettering.name = "Lettering"; lettering.text = text;
            lettering.transform.SetPositionAndRotation(new Vector3(to.x, to.y, to.z - .047f), Quaternion.identity);
            var size = lettering.GetComponent<MeshRenderer>().bounds.size; float fit = size.x > .01f && size.y > .01f ? Mathf.Min(3.0f / size.x, .34f / size.y) : 1.2f;
            lettering.transform.localScale *= fit; Log.Add($"Name sign {text}: lettering {size.x:F2} x {size.y:F2} m, scaled {fit:F2}");
        }

        // Moves everything standing inside a small upright column: whole objects, and the parts of merged meshes that lie in it.
        static void Shift(string what, Rect column, Vector3 by, float bottom = -.5f, float top = 8)
        {
            bool In(Vector3 p) => p.y > bottom && p.y < top && column.Contains(new Vector2(p.x, p.z));
            int objects = 0, parts = 0;
            void Walk(Transform t)
            {
                var pts = t.GetComponentsInChildren<Transform>(true).Select(x => x.position).ToList();
                foreach (var b in t.GetComponentsInChildren<Renderer>(true).Select(r => r.bounds).Concat(t.GetComponentsInChildren<Collider>(true).Select(c => c.bounds))) { pts.Add(b.min); pts.Add(b.max); }
                if (pts.All(In)) { t.position += by; objects++; return; }
                if (pts.Any(In) || pts.Max(p => p.x) >= column.xMin && pts.Min(p => p.x) <= column.xMax && pts.Max(p => p.z) >= column.yMin && pts.Min(p => p.z) <= column.yMax) foreach (Transform c in t.Cast<Transform>().ToList()) Walk(c);
            }
            foreach (var g in scene.GetRootGameObjects()) if (g.transform != root) Walk(g.transform);
            foreach (var f in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude).Where(f => f.name.StartsWith("Merged cell") || f.name.StartsWith("Cell_")))
            {
                var r = f.GetComponent<MeshRenderer>(); if (!r || !r.enabled || !f.sharedMesh) continue; var b = r.bounds;
                if (b.max.x < column.xMin || b.min.x > column.xMax || b.max.z < column.yMin || b.min.z > column.yMax) continue;
                var mesh = Readable(f.sharedMesh); var v = mesh.vertices; var m = f.transform.localToWorldMatrix; var back = f.transform.worldToLocalMatrix; bool any = false;
                for (int i = 0; i < v.Length; i++) { var p = m.MultiplyPoint3x4(v[i]); if (!In(p)) continue; v[i] = back.MultiplyPoint3x4(p + by); any = true; }
                if (!any) continue;
                mesh.vertices = v; mesh.RecalculateBounds(); f.sharedMesh = Keep(mesh, "Moved"); parts++;
            }
            Physics.SyncTransforms(); Log.Add($"Moved {what} by {by}: {objects} objects, {parts} merged meshes");
            if (objects == 0) Failures.Add("Nothing found to move: " + what);
        }

        // A working copy that can be read and edited (merged meshes are saved without CPU access).
        static Mesh Readable(Mesh source)
        {
            var copy = Object.Instantiate(source); copy.name = source.name;
            if (!copy.isReadable) { var so = new SerializedObject(copy); so.FindProperty("m_IsReadable").boolValue = true; so.ApplyModifiedPropertiesWithoutUndo(); }
            if (copy.vertexCount > 0 && copy.vertices.Length == 0) throw new InvalidOperationException("Cannot read mesh " + source.name);
            return copy;
        }

        // ---------------------------------------------------------------- grass and slabs
        static void CutGrassAndSlabs()
        {
            // Old paint: the car park's stalls and the spur's dashes in the junctions.
            bool OldPaint(Vector2 p) => p.x > 61 && p.x < 91 && Mathf.Abs(p.y) < 12.5f || Mathf.Abs(p.x - DetroitRoadLayout.SpurX) < .6f && (Mathf.Abs(p.y) < 11.2f || p.y > 36f);
            int lines = 0;
            foreach (var t in All().Where(t => (t.name == "Parking stall line" || t.name == "Spur centre line") && OldPaint(new Vector2(t.position.x, t.position.z))).ToList()) { Object.DestroyImmediate(t.gameObject); lines++; }
            Trim("old paint", f => f.name.StartsWith("Merged cell") && f.name.EndsWith("Expansion_RoadPaint"), (a, b, c) => OldPaint((a + b + c) / 3), followGround: false);
            Log.Add($"{lines} old paint lines removed");

            // Footpath slabs across the alleys, filled back to the alley's edge.
            float edge = DetroitRoadLayout.AlleyZ - DetroitRoadLayout.AlleyHalf; var fill = new Dictionary<(float x0, float x1, int side), float>();
            (float, float)[] paths = { (-45.5f, -42.5f), (-1f, 1f), (42.5f, 45.5f) };
            Trim("footpath slabs over the alleys", f => f.name.StartsWith("Surface_") && f.name.Contains("Broom_concrete") || f.name.StartsWith("Filler slab"), (a, b, c) =>
            {
                foreach (var (x0, x1) in paths)
                {
                    if (Mathf.Min(a.x, b.x, c.x) < x0 - .02f || Mathf.Max(a.x, b.x, c.x) > x1 + .02f) continue;
                    float lo = Mathf.Min(Mathf.Abs(a.y), Mathf.Abs(b.y), Mathf.Abs(c.y)), hi = Mathf.Max(Mathf.Abs(a.y), Mathf.Abs(b.y), Mathf.Abs(c.y));
                    if (hi < edge + .03f) return false;
                    var key = (x0, x1, a.y > 0 ? 1 : -1); if (lo < edge) fill[key] = fill.TryGetValue(key, out float was) ? Mathf.Min(was, lo) : lo;
                    return true;
                }
                return false;
            }, followGround: false);
            var concrete = MaterialNamed("Broom concrete 1"); var soup = new DetroitRoadMeshes.Soup();
            foreach (var f in fill)
            {
                if (edge - f.Value < .1f) continue; float z0 = f.Key.side > 0 ? f.Value : -edge, z1 = f.Key.side > 0 ? edge : -f.Value;
                float top = Mathf.Abs(f.Key.x0) < 2 ? .072f : .062f;
                DetroitRoadMeshes.Walk(soup, Rect.MinMaxRect(f.Key.x0, z0, f.Key.x1, z1), f.Key.x1 - f.Key.x0 > 2.5f ? 1.5f : 1f, 1.5f, (x, z) => Mathf.Lerp(top, .034f, Mathf.InverseLerp(edge - .8f, edge, Mathf.Abs(z))), 17);
                Log.Add($"  path x {f.Key.x0}..{f.Key.x1}: slabs refilled z {z0:F2}..{z1:F2}");
            }
            if (soup.Triangles > 0) Piece(Group("Footpath ends at the alleys"), "Path ends", soup, concrete, "Walks", false);

            // Lawn blades and forest grass growing where the roads and walks now are; what stays follows the graded ground.
            bool Cleared(Vector2 p) =>
                (Mathf.Abs(p.x) > 42.4f || Mathf.Abs(p.y) > 38.9f) && DetroitRoadLayout.Distance(p) < .22f ||
                p.x > 45.3f && p.x < 50 && Mathf.Abs(Mathf.Abs(p.y) - 8.25f) < .8f || p.x > 45.9f && p.x < 50.1f && p.y > 43.9f && p.y < 74.1f;
            Trim("lawn blades", f => f.name.StartsWith("Living_lawn"), (a, b, c) => Cleared((a + b + c) / 3), followGround: false);
            Trim("forest grass", f => f.name.StartsWith("Grass patch"), (a, b, c) => Cleared((a + b + c) / 3), followGround: true);
        }

        // Drops the triangles `cut` picks (by their corners' ground positions) from every matching mesh, and with followGround
        // lowers or raises what is left with the ground.
        static void Trim(string what, Func<MeshFilter, bool> which, Func<Vector2, Vector2, Vector2, bool> cut, bool followGround)
        {
            int meshes = 0, gone = 0, shifted = 0;
            foreach (var f in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include).Where(f => f.sharedMesh && f.transform.root != root && which(f)).ToList())
            {
                var r = f.GetComponent<MeshRenderer>(); if (!r) continue; var box = r.bounds;
                float reach = new Vector2(box.extents.x, box.extents.z).magnitude;
                if (what != "old paint" && DetroitRoadLayout.Distance(box.center.x, box.center.z) > reach + (followGround ? 13 : 6)) continue;
                var mesh = Readable(f.sharedMesh); var m = f.transform.localToWorldMatrix; var v = mesh.vertices; var w = v.Select(p => m.MultiplyPoint3x4(p)).ToArray(); int removed = 0, up = 0;
                var flat = w.Select(p => new Vector2(p.x, p.z)).ToArray();
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                    var t = mesh.GetTriangles(s); var keep = new List<int>(t.Length);
                    for (int i = 0; i < t.Length; i += 3)
                        if (cut(flat[t[i]], flat[t[i + 1]], flat[t[i + 2]])) removed++; else { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); }
                    if (keep.Count != t.Length) mesh.SetTriangles(keep, s, false);
                }
                if (followGround)
                {
                    var back = f.transform.worldToLocalMatrix;
                    for (int i = 0; i < w.Length; i++) { float d = Lift(w[i].x, w[i].z); if (Mathf.Abs(d) < .004f) continue; v[i] = back.MultiplyPoint3x4(w[i] + Vector3.up * d); up++; }
                    if (up > 0) mesh.vertices = v;
                }
                if (removed == 0 && up == 0) { Object.DestroyImmediate(mesh); continue; }
                mesh.RecalculateBounds(); f.sharedMesh = Keep(mesh, what == "lawn blades" ? "Lawn" : what == "forest grass" ? "Grass" : "Trimmed"); meshes++; gone += removed; shifted += up;
            }
            Log.Add($"Cut {what}: {gone} triangles from {meshes} meshes{(followGround ? $", {shifted} vertices follow the ground" : "")}");
        }
    }
}
#endif
