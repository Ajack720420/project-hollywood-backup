#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DetroitHouseBuilder;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Expansion
{
    // Puts a 30 m buffer between Eight Mile Court and the mansion estate, which used to sit straight across the rear alley.
    //  1. The estate moves north: both estate roots whole, plus every piece of another layer that lies entirely inside the
    //     estate area (doors and hiding spots, mansion lanterns and finishes, spawn markers...). The alley, its lamps,
    //     the garages and the yard fences stay.
    //  2. North of the old fence the woodland ground rises into hills: the landing area is flattened (smooth ramps back
    //     into the woods), the pool's render hole is re-cut at the pool's new place, and trees on the slopes are lowered.
    //  3. The security fence's north side moves with the estate; its long side pieces stretch and side posts are added.
    //  4. The gap becomes woodland with a paved private drive from the alley to the motor court: curbs, an open iron gate
    //     and carriage lanterns, plus trees off either side.
    // Saves only if every network object is still present and each moved one moved exactly by the offset, and nobody saved
    // the scene on disk meanwhile. A backup of the scene is kept.
    //   Unity -batchmode -executeMethod ProjectHollywood.Editor.Expansion.EstateSpacingPass.ApplyAndVerify -quit
    public static class EstateSpacingPass
    {
        public const string Output = "Recordings/EstateSpacing_2026-10-20";
        public const string DriveRoot = "18 Estate buffer — private drive, gate and woodland";
        const string MeshFolder = "Assets/_Project/Generated/EstateSpacing";
        static readonly Vector3 Offset = new Vector3(0, 0, 30);
        // Estate area for pieces of other layers (south edge past the alley lamps, so the neighbourhood stays put).
        static readonly Rect EstateArea = Rect.MinMaxRect(-47f, 46.5f, 69f, 145f);
        static readonly Rect Flatten = Rect.MinMaxRect(-60f, 138f, 80f, 184f);
        const float Ramp = 14f, FlatY = -.04f;
        static readonly List<string> Log = new List<string>();
        static readonly List<string> Failures = new List<string>();

        [MenuItem("ProjectHollywood/Detroit expansion/Estate buffer (move mansion north 30 m)")]
        public static void ApplyAndVerify()
        {
            Log.Clear(); Failures.Clear(); Directory.CreateDirectory(Output); Directory.CreateDirectory(MeshFolder);
            string path = ExpansionBuilder.ScenePath;
            var diskTime = File.GetLastWriteTimeUtc(path); string diskHash = FileHash(path);
            string backup = Output + "/DetroitNeighborhood.before-estate-spacing.unity";
            if (!File.Exists(backup)) File.Copy(path, backup);
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var existing = scene.GetRootGameObjects().FirstOrDefault(g => g.name == DriveRoot);
            if (existing != null)
            {
                // The estate has already moved: rebuild only the drive and its dressing.
                Object.DestroyImmediate(existing); Physics.SyncTransforms();
                FollowEstate(scene);
                BuildDrive(scene); Physics.SyncTransforms();
                FillGround(scene); Physics.SyncTransforms();
                File.WriteAllLines(Output + "/verification_drive.txt", Log.Concat(Failures.Select(f => "FAIL: " + f)));
                if (Failures.Count > 0) throw new InvalidOperationException(string.Join("; ", Failures));
                if (File.GetLastWriteTimeUtc(path) != diskTime || FileHash(path) != diskHash) throw new InvalidOperationException("Scene changed on disk; nothing saved.");
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
                Log.Add("PASS: drive rebuilt and saved"); File.WriteAllLines(Output + "/verification_drive.txt", Log);
                Capture(); return;
            }
            Physics.SyncTransforms();
            var networksBefore = All(scene).SelectMany(t => t.GetComponents<NetworkObject>()).ToDictionary(n => n, n => n.transform.position);

            var moved = SelectEstate(scene);
            foreach (var t in moved) t.position += Offset;
            FollowEstate(scene);
            Log.Add($"Moved {moved.Count} transforms by {Offset}");
            Physics.SyncTransforms();

            var ground = All(scene).First(t => t.name == "Rolling forest ground with dirt loop");
            var heightsBefore = new Func<float, float, float>((x, z) => Height(ground, x, z));
            var lowered = Instances(scene).Where(t => InRamp(t.position)).Select(t => (t, before: heightsBefore(t.position.x, t.position.z))).ToList();
            FlattenGround(ground);
            Physics.SyncTransforms();
            int drop = 0;
            foreach (var (t, before) in lowered)
            {
                float after = Height(ground, t.position.x, t.position.z);
                if (float.IsNaN(before) || float.IsNaN(after) || before - after < .02f) continue;
                t.position += Vector3.down * (before - after); drop++;
            }
            Log.Add($"Lowered {drop} woodland instances onto the flattened ground");
            ExtendFence(scene);
            Physics.SyncTransforms();
            BuildDrive(scene);
            Physics.SyncTransforms();
            FillGround(scene);
            Physics.SyncTransforms();

            foreach (var pair in networksBefore)
            {
                if (pair.Key == null) { Failures.Add("A network object was destroyed"); continue; }
                var d = pair.Key.transform.position - pair.Value;
                if (d.sqrMagnitude > 1e-6f && (d - Offset).sqrMagnitude > 1e-4f) Failures.Add($"{pair.Key.name} moved by {d}, not the estate offset");
            }
            if (All(scene).Sum(t => t.GetComponents<NetworkObject>().Length) != networksBefore.Count) Failures.Add("Network object count changed");
            File.WriteAllLines(Output + "/verification.txt", Log.Concat(Failures.Select(f => "FAIL: " + f)));
            if (Failures.Count > 0) throw new InvalidOperationException("Estate spacing failed; scene not saved:\n" + string.Join("\n", Failures));
            if (File.GetLastWriteTimeUtc(path) != diskTime || FileHash(path) != diskHash)
                throw new InvalidOperationException("DetroitNeighborhood.unity changed on disk during this pass; nothing was saved.");
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Log.Add($"PASS: saved. {networksBefore.Count} network objects kept; {networksBefore.Count(p => p.Key.transform.position != p.Value)} moved with the estate.");
            File.WriteAllLines(Output + "/verification.txt", Log);
            Capture();
        }

        // ---------------------------------------------------------------- selection
        static List<Transform> SelectEstate(UnityEngine.SceneManagement.Scene scene)
        {
            var result = new List<Transform>();
            var estateRoots = scene.GetRootGameObjects().Where(g => g.name == ExpansionMansion.RootName || g.name.StartsWith("11 Mansion estate exterior")).Select(g => g.transform).ToList();
            if (estateRoots.Count != 2) { Failures.Add($"Expected the two estate roots, found {estateRoots.Count}"); return result; }
            result.AddRange(estateRoots);
            var skip = new HashSet<string> { ExpansionSite.PerimeterRoot };   // woods, ground and fence are handled separately
            foreach (var root in scene.GetRootGameObjects().Select(g => g.transform).Where(t => !estateRoots.Contains(t) && !skip.Contains(t.name)))
                Collect(root, result);
            foreach (var t in result.Except(estateRoots)) Log.Add($"  move {PathOf(t)} {t.position:F1}");
            return result;
        }

        static void Collect(Transform t, List<Transform> into)
        {
            if (!TryBounds(t, out var b)) return;
            if (Inside(b)) { into.Add(t); return; }
            if (!Overlaps(b)) return;
            foreach (Transform child in t) Collect(child, into);
        }

        static bool Inside(Bounds b) => b.min.x >= EstateArea.xMin && b.max.x <= EstateArea.xMax && b.min.z >= EstateArea.yMin && b.max.z <= EstateArea.yMax;
        static bool Overlaps(Bounds b) => b.max.x >= EstateArea.xMin && b.min.x <= EstateArea.xMax && b.max.z >= EstateArea.yMin && b.min.z <= EstateArea.yMax;

        // Renderers, colliders and lights; empty markers count by their position.
        static bool TryBounds(Transform t, out Bounds b)
        {
            bool any = false; var acc = default(Bounds);
            void Add(Bounds x) { if (!any) { acc = x; any = true; } else acc.Encapsulate(x); }
            foreach (var r in t.GetComponentsInChildren<Renderer>(true)) Add(r.bounds);
            foreach (var c in t.GetComponentsInChildren<Collider>(true)) Add(c.bounds);
            foreach (var x in t.GetComponentsInChildren<Transform>(true)) Add(new Bounds(x.position, Vector3.zero));
            b = acc; return any;
        }

        // Estate dressing that starts just south of the selection edge (the forecourt mist reaches over the alley lamps' line).
        static void FollowEstate(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (var t in All(scene).Where(t => t.name == "Drifting ground mist — mansion forecourt").ToList())
            {
                var r = t.GetComponent<Renderer>();
                if (r != null && r.bounds.center.z < 60f) { t.position += Offset; Log.Add($"Moved {t.name} with the estate"); }
            }
        }

        // ---------------------------------------------------------------- ground
        static float Height(Transform ground, float x, float z)
        {
            var c = ground.GetComponent<MeshCollider>();
            return c != null && c.Raycast(new Ray(new Vector3(x, 80, z), Vector3.down), out var hit, 200) ? hit.point.y : float.NaN;
        }

        static float Lowered(Vector3 world, float y)
        {
            float dx = Mathf.Max(Flatten.xMin - world.x, 0, world.x - Flatten.xMax), dz = Mathf.Max(Flatten.yMin - world.z, 0, world.z - Flatten.yMax);
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            if (d >= Ramp || y <= FlatY) return y;
            return Mathf.Min(y, Mathf.Lerp(FlatY, y, Mathf.SmoothStep(0, 1, d / Ramp)));
        }

        static bool InRamp(Vector3 p) => p.x > Flatten.xMin - Ramp && p.x < Flatten.xMax + Ramp && p.z > Flatten.yMin - Ramp && p.z < Flatten.yMax + Ramp;

        static void FlattenGround(Transform ground)
        {
            var collider = ground.GetComponent<MeshCollider>(); var filter = ground.GetComponent<MeshFilter>();
            var source = collider.sharedMesh; var render = filter.sharedMesh;
            // The render copy lacks the triangles under the pool: find that patch on the collision mesh.
            var renderTris = new HashSet<Vector3Int>();
            { var v = render.vertices; for (int s = 0; s < render.subMeshCount; s++) { var t = render.GetTriangles(s); for (int i = 0; i < t.Length; i += 3) renderTris.Add(Key(v[t[i]], v[t[i + 1]], v[t[i + 2]])); } }
            var holes = new List<Rect>();
            var flat = Object.Instantiate(source); flat.name = "WoodlandGround_EstateBuffer";
            var verts = flat.vertices;
            for (int s = 0; s < source.subMeshCount; s++)
            {
                var t = source.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                    if (!renderTris.Contains(Key(verts[t[i]], verts[t[i + 1]], verts[t[i + 2]])))
                    {
                        var a = ground.TransformPoint(verts[t[i]]); var b = ground.TransformPoint(verts[t[i + 1]]); var c = ground.TransformPoint(verts[t[i + 2]]);
                        holes.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x, c.x), Mathf.Min(a.z, b.z, c.z), Mathf.Max(a.x, b.x, c.x), Mathf.Max(a.z, b.z, c.z)));
                    }
            }
            Rect hole = holes.Count > 0 ? holes.Aggregate((a, b) => Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax))) : Rect.zero;
            Log.Add($"Render hole (pool) {holes.Count} triangles, rect x {hole.xMin:F1}..{hole.xMax:F1} z {hole.yMin:F1}..{hole.yMax:F1}");
            int changed = 0;
            for (int i = 0; i < verts.Length; i++)
            {
                var w = ground.TransformPoint(verts[i]); float y = Lowered(w, w.y);
                if (Mathf.Abs(y - w.y) > 1e-4f) { verts[i] = ground.InverseTransformPoint(new Vector3(w.x, y, w.z)); changed++; }
            }
            flat.vertices = verts; flat.RecalculateNormals(); flat.RecalculateBounds();
            Log.Add($"Flattened {changed} ground vertices (x {Flatten.xMin}..{Flatten.xMax}, z {Flatten.yMin}..{Flatten.yMax}, {Ramp} m ramps)");
            var cut = Object.Instantiate(flat); cut.name = "WoodlandGround_EstateBuffer_PoolCut";
            if (holes.Count > 0)
            {
                var moved = new Rect(hole.position + new Vector2(Offset.x, Offset.z), hole.size);
                int removed = 0;
                for (int s = 0; s < cut.subMeshCount; s++)
                {
                    var t = cut.GetTriangles(s); var keep = new List<int>(t.Length);
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        var a = ground.TransformPoint(verts[t[i]]); var b = ground.TransformPoint(verts[t[i + 1]]); var c = ground.TransformPoint(verts[t[i + 2]]);
                        var tri = Rect.MinMaxRect(Mathf.Min(a.x, b.x, c.x), Mathf.Min(a.z, b.z, c.z), Mathf.Max(a.x, b.x, c.x), Mathf.Max(a.z, b.z, c.z));
                        var centre = new Vector2((a.x + b.x + c.x) / 3, (a.z + b.z + c.z) / 3);
                        if (moved.Contains(centre) || (tri.Overlaps(moved) && Overlap(tri, moved) > tri.width * tri.height * .5f)) { removed++; continue; }
                        keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]);
                    }
                    cut.SetTriangles(keep, s);
                }
                Log.Add($"Re-cut the pool hole at its new place: {removed} triangles");
            }
            collider.sharedMesh = Save(flat); filter.sharedMesh = Save(cut);
        }

        static float Overlap(Rect a, Rect b) => Mathf.Max(0, Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin)) * Mathf.Max(0, Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin));

        static Vector3Int Key(Vector3 a, Vector3 b, Vector3 c)
        {
            var m = (a + b + c) / 3f; return new Vector3Int(Mathf.RoundToInt(m.x * 100), Mathf.RoundToInt(m.y * 100), Mathf.RoundToInt(m.z * 100));
        }

        static Mesh Save(Mesh mesh)
        {
            string p = MeshFolder + "/" + mesh.name + ".asset";
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(p);
            if (old == null) { AssetDatabase.CreateAsset(mesh, p); return mesh; }
            EditorUtility.CopySerialized(mesh, old); return old;
        }

        // Tree and woodland instances (the woods groups' own pieces, not the ground or the fence).
        static IEnumerable<Transform> Instances(UnityEngine.SceneManagement.Scene scene)
        {
            var perimeter = scene.GetRootGameObjects().First(g => g.name == ExpansionSite.PerimeterRoot).transform;
            foreach (Transform group in perimeter)
            {
                if (group.name.StartsWith("Rolling forest ground") || group.name.StartsWith("Security fence")) continue;
                foreach (var t in Leaves(group)) yield return t;
            }
        }

        static IEnumerable<Transform> Leaves(Transform group)
        {
            foreach (Transform c in group)
            {
                bool isGroup = c.childCount > 0 && c.GetComponent<Renderer>() == null && c.GetComponent<Collider>() == null && c.localPosition == Vector3.zero;
                if (isGroup) { foreach (var x in Leaves(c)) yield return x; }
                else yield return c;
            }
        }

        // ---------------------------------------------------------------- fence
        static void ExtendFence(UnityEngine.SceneManagement.Scene scene)
        {
            var fence = All(scene).First(t => t.name.StartsWith("Security fence"));
            var pieces = fence.GetComponentsInChildren<Transform>(true).Where(t => t.GetComponent<Renderer>() || t.GetComponent<Collider>()).ToList();
            float north = pieces.Max(p => Bounds(p).max.z);
            var sides = pieces.Where(p => Bounds(p).size.z > 6 && Bounds(p).max.z > north - 1).Select(p => Bounds(p).center.x).ToList();
            int movedN = 0, stretched = 0, copied = 0;
            foreach (var p in pieces)
            {
                if (p.parent != null && pieces.Contains(p.parent)) continue;   // children follow their parent
                var b = Bounds(p);
                if (b.size.z > 6 && b.max.z > north - 1)
                {
                    // Long run along a side: stretch north by the offset, keeping its south end.
                    int axis = Enumerable.Range(0, 3).OrderByDescending(i => Mathf.Abs(Vector3.Dot(Axis(p, i), Vector3.forward))).First();
                    var s = p.localScale; s[axis] *= (b.size.z + Offset.z) / b.size.z; p.localScale = s;
                    Physics.SyncTransforms(); var nb = Bounds(p); p.position += Vector3.forward * (b.min.z - nb.min.z); stretched++;
                }
                else if (b.min.z > north - 3)
                {
                    p.position += Offset; movedN++;   // the north side
                }
                else if (b.center.z > north - Offset.z - .5f && sides.Any(x => Mathf.Abs(x - b.center.x) < 2.5f))
                {
                    var copy = Object.Instantiate(p.gameObject, p.parent); copy.name = p.name;
                    copy.transform.SetPositionAndRotation(p.position + Offset, p.rotation); copy.transform.localScale = p.localScale; copied++;
                }
            }
            Log.Add($"Security fence: north side at z {north:F1} moved {movedN} pieces, {stretched} side runs stretched, {copied} side posts added");
        }

        static Vector3 Axis(Transform t, int i) => i == 0 ? t.right : i == 1 ? t.up : t.forward;

        static Bounds Bounds(Transform t)
        {
            var r = t.GetComponent<Renderer>(); var c = t.GetComponent<Collider>();
            if (r && c) { var b = r.bounds; b.Encapsulate(c.bounds); return b; }
            return r ? r.bounds : c.bounds;
        }

        // ---------------------------------------------------------------- the drive
        static void BuildDrive(UnityEngine.SceneManagement.Scene scene)
        {
            var root = new GameObject(DriveRoot).transform;
            var court = All(scene).First(t => t.name.StartsWith("Motor court"));
            var cb = court.GetComponentsInChildren<Renderer>(true).Select(r => r.bounds).Aggregate((a, c) => { a.Encapsulate(c); return a; });
            var alley = All(scene).Where(t => t.name == "Rear service alley").OrderByDescending(t => t.position.z).First();
            var alleyR = alley.GetComponent<Renderer>();
            float x = cb.center.x, z0 = alleyR.bounds.max.z, z1 = cb.min.z + .05f, width = 6.4f;
            // Centre the drive on the gap between the court's entry piers.
            var piers = court.GetComponentsInChildren<Collider>(true).Where(c => c.name.StartsWith("Entry pier")).OrderBy(c => c.bounds.center.x).ToList();
            var gaps = piers.Zip(piers.Skip(1), (w, e) => (w, e)).Where(g => g.e.bounds.min.x - g.w.bounds.max.x > 3f && g.e.bounds.min.x - g.w.bounds.max.x < 10f)
                .OrderBy(g => Mathf.Abs((g.w.bounds.max.x + g.e.bounds.min.x) * .5f - cb.center.x)).ToList();
            if (gaps.Count > 0)
            {
                var (west, east) = gaps[0];
                x = (west.bounds.max.x + east.bounds.min.x) * .5f; width = Mathf.Min(6.4f, east.bounds.min.x - west.bounds.max.x - .2f);
                Log.Add($"Entry piers at x {west.bounds.max.x:F2} and {east.bounds.min.x:F2}");
            }
            // Asphalt matching the alley, as a slab whose top sits flush with the ground.
            var asphalt = GameObject.CreatePrimitive(PrimitiveType.Cube); asphalt.name = "Private drive asphalt";
            asphalt.transform.SetParent(root, false);
            asphalt.transform.position = new Vector3(x, FlatY - .05f + .03f, (z0 + z1) * .5f);
            asphalt.transform.localScale = new Vector3(width, .1f, z1 - z0);
            asphalt.GetComponent<Renderer>().sharedMaterial = alleyR.sharedMaterial;
            asphalt.isStatic = true;
            Log.Add($"Private drive x {x:F1}, z {z0:F1}..{z1:F1}, {width} m wide");

            var catalog = AssetDatabase.LoadAssetAtPath<KitCatalog>("Assets/DetroitHouseBuilder/Generated/KitCatalog.asset");
            var library = AssetDatabase.LoadAssetAtPath<MaterialLibrary>("Assets/DetroitHouseBuilder/Generated/MaterialLibrary.asset");
            var kit = new KitSpawner(catalog, new MaterialResolver(library, null, catalog));
            // Curbs both sides.
            float curbLen = kit.Piece("DHB_Curb_L300")?.bounds.size.x ?? 3f;
            for (float z = z0; z < z1 - .5f; z += curbLen)
                foreach (float side in new[] { -1f, 1f })
                {
                    var curb = kit.Spawn("DHB_Curb_L300", root, Vector3.zero, Quaternion.identity, name: "Drive curb", colliders: false);
                    if (curb) curb.transform.SetPositionAndRotation(new Vector3(x + side * (width * .5f + .1f), FlatY, z + curbLen * .5f), Quaternion.Euler(0, 90, 0));
                }
            // An open iron drive gate at the alley, between two posts.
            foreach (float side in new[] { -1f, 1f })
            {
                var post = kit.Spawn("DHB_Fence_Metal_Post_H152", root, Vector3.zero, Quaternion.identity, name: "Gate pier");
                if (post) { post.transform.position = new Vector3(x + side * (width * .5f + .4f), FlatY, z0 + 1.2f); post.transform.localScale = new Vector3(2.2f, 1.4f, 2.2f); }
                var leaf = kit.Spawn("DHB_Gate_Metal_Drive_W180_H152", root, Vector3.zero, Quaternion.identity, name: "Open drive gate", colliders: false);
                if (leaf)
                {
                    var bounds = kit.Piece("DHB_Gate_Metal_Drive_W180_H152").bounds;
                    leaf.transform.rotation = Quaternion.Euler(0, side > 0 ? -95 : 95, 0);
                    var hinge = new Vector3(x + side * (width * .5f + .25f), FlatY, z0 + 1.2f);
                    leaf.transform.position = hinge - leaf.transform.rotation * new Vector3(side > 0 ? bounds.max.x : bounds.min.x, 0, bounds.center.z);
                    leaf.transform.localScale = new Vector3(width * .5f / bounds.size.x, 1, 1);
                }
            }
            // Carriage lanterns along the drive: copies of the estate's own.
            var lanternGroup = All(scene).FirstOrDefault(t => t.name.StartsWith("Carriage lanterns"));
            var lantern = lanternGroup == null ? null : lanternGroup.GetComponentsInChildren<Transform>(true)
                .Where(t => t != lanternGroup && t.parent != null && (t.parent == lanternGroup || t.parent.parent == lanternGroup))
                .FirstOrDefault(t => { var rs = t.GetComponentsInChildren<Renderer>(true); return rs.Length > 0 && rs.Select(r => r.bounds.max.y).Max() > 1.4f && rs.Select(r => r.bounds.min.y).Min() < .3f; });
            Log.Add($"Lantern template: {(lantern ? PathOf(lantern) : "none")}");
            int lamps = 0;
            if (lantern)
                for (float z = z0 + 6; z < z1 - 3; z += 9)
                    foreach (float side in new[] { -1f, 1f })
                    {
                        var copy = Object.Instantiate(lantern.gameObject, root); copy.name = "Drive carriage lantern";
                        copy.transform.position = new Vector3(x + side * (width * .5f + 1.1f), lantern.position.y - LowestY(lantern) + FlatY, z); lamps++;
                    }
            // Woodland either side: copies of nearby playable trees (with their trunk collision), kept off the drive.
            var woods = All(scene).FirstOrDefault(t => t.name.StartsWith("Playable woods"));
            var trees = woods == null ? new List<Transform>() : woods.GetComponentsInChildren<Transform>(true)
                .Where(t => t.parent != null && (t.parent == woods || t.parent.parent == woods) && t.GetComponentInChildren<Collider>(true) != null)
                .Where(t => { var rs = t.GetComponentsInChildren<Renderer>(true); return rs.Length > 0 && rs.Select(r => r.bounds.max.y).Max() - rs.Select(r => r.bounds.min.y).Min() > 4f; })
                .Take(12).ToList();
            Log.Add($"Tree templates: {trees.Count}");
            int planted = 0; var rng = new System.Random(2026);
            if (trees.Count > 0)
                for (float z = z0 + 4; z < z1 - 4; z += 5.5f)
                    foreach (float side in new[] { -1f, 1f })
                    {
                        var at = new Vector3(x + side * (width * .5f + 6f + (float)rng.NextDouble() * 9f), FlatY, z + (float)rng.NextDouble() * 3f);
                        if (Physics.CheckSphere(at + Vector3.up * 2.8f, 2f, ~0, QueryTriggerInteraction.Ignore)) continue;   // clear of the ground, other trees and props
                        var src = trees[rng.Next(trees.Count)];
                        var copy = Object.Instantiate(src.gameObject, root); copy.name = "Buffer tree";
                        copy.transform.SetPositionAndRotation(new Vector3(at.x, src.position.y - LowestY(src) + FlatY, at.z), Quaternion.Euler(0, (float)rng.NextDouble() * 360, 0));
                        planted++;
                    }
            Log.Add($"Drive dressing: curbs, open iron gate, {lamps} carriage lanterns, {planted} buffer trees");
        }

        static float LowestY(Transform t) => t.GetComponentsInChildren<Renderer>(true).Select(r => r.bounds.min.y).DefaultIfEmpty(t.position.y).Min();

        // The woodland ground had a hole where the mansion building stood (the building brought its own floor). With the
        // estate moved, that hole lies under the buffer and the motor court: fill every 1 m cell the ground collider misses
        // with flat ground (collision + the woodland ground material).
        public const string FillName = "Ground fill — former mansion footprint";
        static void FillGround(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (var old in All(scene).Where(t => t.name == FillName).ToList()) Object.DestroyImmediate(old.gameObject);
            var ground = All(scene).First(t => t.name == "Rolling forest ground with dirt loop");
            var collider = ground.GetComponent<MeshCollider>();
            var verts = new List<Vector3>(); var tris = new List<int>(); int cells = 0;
            for (float x = -50; x < 72; x += 1)
                for (float z = 36; z < 180; z += 1)
                {
                    if (collider.Raycast(new Ray(new Vector3(x + .5f, 60, z + .5f), Vector3.down), out _, 120)) continue;
                    // Only open gaps: never under the moved mansion's own floors, stairs or basement.
                    if (Physics.Raycast(new Vector3(x + .5f, 30, z + .5f), Vector3.down, 60, ~0, QueryTriggerInteraction.Ignore)) continue;
                    int n = verts.Count; cells++;
                    verts.Add(new Vector3(x, FlatY, z)); verts.Add(new Vector3(x, FlatY, z + 1)); verts.Add(new Vector3(x + 1, FlatY, z + 1)); verts.Add(new Vector3(x + 1, FlatY, z));
                    tris.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
                }
            Log.Add($"Ground fill: {cells} m² where the woodland ground had no surface");
            if (cells == 0) return;
            var mesh = new Mesh { name = "GroundFill_FormerMansion", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0);
            mesh.SetUVs(0, verts.Select(v => new Vector2(v.x * .25f, v.z * .25f)).ToList());
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject(FillName); go.transform.SetParent(ground.parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = Save(mesh);
            go.AddComponent<MeshRenderer>().sharedMaterials = ground.GetComponent<MeshRenderer>().sharedMaterials.Take(1).ToArray();
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.isStatic = true; go.layer = ground.gameObject.layer;
        }

        // ---------------------------------------------------------------- review shots
        static void Capture()
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.8f, .8f, .8f); RenderSettings.fog = false;
            foreach (var (name, from, at, ortho) in new[] {
                ("map_after", new Vector3(20, 260, 50), new Vector3(20, 0, 50), true),
                ("buffer_from_alley", new Vector3(4, 7, 34), new Vector3(4, 1, 80), false),
                ("estate_from_buffer", new Vector3(-14, 18, 40), new Vector3(8, 0, 100), false),
                ("north_fence", new Vector3(20, 25, 120), new Vector3(20, 0, 172), false) })
            {
                var go = new GameObject("Review camera"); var cam = go.AddComponent<Camera>(); cam.farClipPlane = 600; cam.fieldOfView = 55;
                if (ortho) { cam.orthographic = true; cam.orthographicSize = 150; }
                go.transform.position = from; go.transform.LookAt(at);
                var rt = new RenderTexture(1920, 1080, 24) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt; var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply();
                File.WriteAllBytes(Output + "/" + name + ".png", tex.EncodeToPNG());
                Object.DestroyImmediate(go);
            }
        }

        static IEnumerable<Transform> All(UnityEngine.SceneManagement.Scene scene) => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true));
        static string PathOf(Transform t) { string p = t.name; while (t.parent) { t = t.parent; p = t.name + "/" + p; } return p; }
        static string FileHash(string path) { using (var sha = SHA256.Create()) using (var f = File.OpenRead(path)) return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", ""); }
    }
}
#endif
