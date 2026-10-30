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
    // 2026-10-28 "continue improving the mansion interior". A tour (LayoutFixSurvey.MansionTour) showed big rooms with long
    // bare walls and furniture floating in the middle, and paintings hung on the glass curtain walls.
    //   - Paintings with glass behind them move to the nearest free solid wall in the same room (once: a later run finds
    //     root 26 and leaves them).
    //   - Long bare walls get a vignette: a smoked-oak credenza on bronze legs, a turned ceramic lamp with a linen shade
    //     and a small warm light (no shadows), a vase, and a copy of one of the mansion's paintings above. Only where
    //     the wall is opaque, 2.4 m of it is free, a 1.6 m walkway stays clear in front, and no door, hiding spot or
    //     pickup is near.
    // Walls are found by casting rays across each storey against temporary mesh colliders of the mansion's visuals.
    // The draw merge is undone first and re-run after; then navigation, validation, occlusion and the tour shots.
    // Batch: -executeMethod ProjectHollywood.Editor.MansionInteriorPass.ApplyAndVerify
    public static class MansionInteriorPass
    {
        public const string RootName = "26 Mansion interior 2026-10-28 — wall vignettes and rehung paintings";
        const string Out = LayoutFixSurvey.Out;
        const string Backup = Out + "/DetroitNeighborhood.before-mansion-interior.unity";
        const int ScanLayer = 31;
        // Per storey: the ground floor has the big reception rooms; the upper floor has bedrooms and landings.
        static readonly int[] MaxVignettes = { 16, 10 };
        const int MaxPlantsPerStorey = 14;
        static readonly float[] Floors = { .25f, 5.5f };
        static readonly StringBuilder Log = new StringBuilder();

        public static void ApplyAndVerify()
        {
            Apply();
            StaticDrawMerge.Run();
            Expansion.ExpansionBuilder.BakePlayerNavigation();
            Expansion.ExpansionValidation.Run();
            OcclusionCullingBake.BakeMaps();
            LayoutFixSurvey.MansionTourLit();
        }

        public static void ApplyAndShoot()
        {
            Apply();
            LayoutFixSurvey.MansionTourLit();
        }

        struct Face { public Vector3 point, normal; public float floor; }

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
            bool rehung = old != null;
            if (old) Object.DestroyImmediate(old);
            var root = new GameObject(RootName).transform;

            var mansionRoots = scene.GetRootGameObjects().Where(g => g.name.StartsWith("10 Original mansion") || g.name.StartsWith("21 Room dressing") ||
                g.name.StartsWith(LayoutFixPass.RootName.Substring(0, 2))).Select(g => g.transform).ToList();
            var temp = new List<GameObject>();
            var owner = new Dictionary<Collider, MeshFilter>();
            foreach (var t in mansionRoots)
                foreach (var mf in t.GetComponentsInChildren<MeshFilter>())
                {
                    var r = mf.GetComponent<Renderer>();
                    if (r == null || !r.enabled || mf.sharedMesh == null || !mf.gameObject.activeInHierarchy) continue;
                    var go = new GameObject("scan") { layer = ScanLayer }; go.transform.SetParent(mf.transform, false);
                    var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; owner[mc] = mf; temp.Add(go);
                }
            Physics.SyncTransforms();
            try
            {
                var faces = WallFaces(owner);
                Log.AppendLine($"Wall faces sampled: {faces.Count}");
                // Paintings anywhere inside the mansion, whichever pass hung them.
                var area = new Bounds(new Vector3(2.4f, 4f, 117.6f), new Vector3(72f, 14f, 86f));
                var arts = Artworks(scene.GetRootGameObjects().Where(g => g.name != RootName).Select(g => g.transform)).Where(a => area.Contains(Bounds(a).center)).ToList();
                var usedArt = new List<Vector3>(arts.Select(a => Bounds(a).center));
                if (!rehung) Rehang(arts, faces, owner, usedArt);
                else Log.AppendLine("Paintings: already rehung by an earlier run.");
                Vignettes(root, faces, owner, usedArt, arts);
            }
            finally { foreach (var go in temp) Object.DestroyImmediate(go); Physics.SyncTransforms(); }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(Path.Combine(Out, "mansion_interior_report.txt"), Log.ToString());
            Debug.Log("[MansionInteriorPass]\n" + Log);
        }

        // ------------------------------------------------------------------ walls

        static Material HitMaterial(RaycastHit hit, Dictionary<Collider, MeshFilter> owner)
        {
            if (!owner.TryGetValue(hit.collider, out var mf)) return null;
            var mesh = mf.sharedMesh; var mats = mf.GetComponent<Renderer>().sharedMaterials;
            int index = hit.triangleIndex * 3;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var d = mesh.GetSubMesh(s);
                if (index >= d.indexStart && index < d.indexStart + d.indexCount) return s < mats.Length ? mats[s] : null;
            }
            return mats.Length > 0 ? mats[0] : null;
        }

        static bool Opaque(Material m) => m != null && !(m.name.Contains("Glass") || m.name.Contains("glass") || m.name.Contains("Chrome") ||
            m.name.Contains("aluminium") || m.name.Contains("Fabric") || m.name.Contains("linen") || m.renderQueue >= 2450);

        static bool IsWallSurface(Material m) => Opaque(m) && (m.name.Contains("plaster") || m.name.Contains("Plaster") || m.name.Contains("Brick") ||
            m.name.Contains("brick") || m.name.Contains("Wall") || m.name.Contains("Mansion_01") || m.name.Contains("Rock") || m.name.Contains("stone"));

        // Points on opaque wall faces, found from eye height across each storey.
        static List<Face> WallFaces(Dictionary<Collider, MeshFilter> owner)
        {
            int mask = 1 << ScanLayer;
            var faces = new List<Face>();
            var area = new Bounds(new Vector3(2.4f, 2f, 117.6f), new Vector3(72f, 20f, 86f));
            var dirs = new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            foreach (float floor in Floors)
                for (float x = area.min.x + .5f; x < area.max.x; x += 1f)
                    for (float z = area.min.z + .5f; z < area.max.z; z += 1f)
                    {
                        var eye = new Vector3(x, floor + 1.5f, z);
                        if (!Physics.Raycast(eye, Vector3.down, out var down, 1.8f, mask) || down.point.y < floor - .3f) continue;
                        if (!Physics.Raycast(eye, Vector3.up, 8f, mask)) continue;
                        if (Physics.CheckSphere(eye, .3f, mask)) continue;
                        foreach (var d in dirs)
                        {
                            if (!Physics.Raycast(eye, d, out var hit, 9f, mask)) continue;
                            if (Mathf.Abs(Vector3.Dot(hit.normal, -d)) < .95f || !IsWallSurface(HitMaterial(hit, owner))) continue;
                            faces.Add(new Face { point = new Vector3(hit.point.x, floor, hit.point.z), normal = -d, floor = floor });
                        }
                    }
            // One sample per 0.25 m of wall.
            return faces.GroupBy(f => (Mathf.RoundToInt(f.point.x * 4f), Mathf.RoundToInt(f.point.z * 4f), Mathf.RoundToInt(f.normal.x), Mathf.RoundToInt(f.normal.z), f.floor))
                .Select(g => g.First()).ToList();
        }

        // Is the wall solid and bare over this rectangle of its face (along x height), with nothing standing in front?
        static bool WallClear(Face f, float halfLength, float y0, float y1, float depth, Dictionary<Collider, MeshFilter> owner, bool physics)
        {
            int mask = 1 << ScanLayer;
            var along = Vector3.Cross(Vector3.up, f.normal);
            for (float s = -halfLength; s <= halfLength + .01f; s += .3f)
                for (float y = y0; y <= y1 + .01f; y += .3f)
                {
                    var p = f.point + along * s + Vector3.up * y + f.normal * .3f;
                    if (!Physics.Raycast(p, -f.normal, out var hit, .45f, mask)) return false;            // the wall ends or recedes
                    if (hit.distance < .25f || !IsWallSurface(HitMaterial(hit, owner))) return false;   // something on it, or glass
                }
            var centre = f.point + f.normal * (depth / 2f + .02f) + Vector3.up * ((y0 + y1) / 2f);
            var half = new Vector3(halfLength, (y1 - y0) / 2f, depth / 2f);
            var rot = Quaternion.LookRotation(f.normal);
            if (Physics.CheckBox(centre, half, rot, mask, QueryTriggerInteraction.Ignore)) return false;
            if (physics && Physics.OverlapBox(centre, half, rot, ~(1 << ScanLayer), QueryTriggerInteraction.Collide).Length > 0) return false;
            return true;
        }

        // ------------------------------------------------------------------ paintings

        static List<Transform> Artworks(IEnumerable<Transform> roots) =>
            roots.SelectMany(r => r.GetComponentsInChildren<Transform>())
                .Where(t => (t.name.Contains("Artwork") || t.name.Contains("artwork") || t.name.Contains("painting") || t.name.Contains("Painting")) &&
                            !t.name.Contains("artworks") && t.GetComponentInChildren<Renderer>() &&
                            !(t.parent != null && (t.parent.name.StartsWith("Artwork") || t.parent.name.EndsWith("artwork") || t.parent.name.EndsWith("painting"))))
                .ToList();

        static Bounds Bounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(); var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }

        // The painting's front: away from what it hangs on. Glass behind, or nothing within a hand's width, means it
        // isn't on a wall (one hung in front of a window can float 0.4 m off the glass).
        static bool OnGlass(Transform art, Dictionary<Collider, MeshFilter> owner, out Vector3 front)
        {
            var b = Bounds(art);
            bool thinX = b.size.x < b.size.z;
            float extent = thinX ? b.extents.x : b.extents.z;
            front = thinX ? Vector3.right : Vector3.forward;
            RaycastHit best = default; bool found = false; Vector3 bestAxis = Vector3.zero;
            foreach (var axis in thinX ? new[] { Vector3.right, Vector3.left } : new[] { Vector3.forward, Vector3.back })
            {
                var hits = Physics.RaycastAll(b.center, axis, extent + 1f, 1 << ScanLayer)
                    .Where(h => owner.TryGetValue(h.collider, out var o) && !o.transform.IsChildOf(art)).OrderBy(h => h.distance).ToList();
                if (hits.Count == 0 || (found && hits[0].distance >= best.distance)) continue;
                best = hits[0]; bestAxis = axis; found = true;
            }
            if (!found) return true;
            front = -bestAxis;
            return best.distance > extent + .15f || !Opaque(HitMaterial(best, owner));
        }

        static void Rehang(List<Transform> arts, List<Face> faces, Dictionary<Collider, MeshFilter> owner, List<Vector3> usedArt)
        {
            foreach (var art in arts.ToList())
            {
                if (art == null || !OnGlass(art, owner, out var front)) continue;
                var b = Bounds(art);
                float floor = Floors.OrderBy(f => Mathf.Abs(b.min.y - 1f - f)).First();
                float halfWidth = Mathf.Max(b.size.x, b.size.z) / 2f + .2f, halfHeight = b.extents.y + .15f;
                float centreY = b.center.y - floor;
                // Seen from the room in front of it, not from inside its own frame.
                var from = new Vector3(b.center.x, floor + 1.5f, b.center.z) + front * .45f;
                var spot = faces.Where(f => Mathf.Abs(f.floor - floor) < .1f)
                    .OrderBy(f => (f.point - new Vector3(b.center.x, floor, b.center.z)).sqrMagnitude)
                    .Take(400)
                    .FirstOrDefault(f => (f.point - new Vector3(b.center.x, floor, b.center.z)).magnitude < 14f &&
                        usedArt.All(u => (u - (f.point + Vector3.up * centreY)).magnitude > 2.2f) &&
                        !Physics.Linecast(from, f.point + Vector3.up * 1.5f + f.normal * .3f, 1 << ScanLayer) &&
                        WallClear(f, halfWidth, centreY - halfHeight, centreY + halfHeight, .12f, owner, physics: false));
                if (spot.normal == Vector3.zero)
                {
                    // Nothing to hang it on nearby: a picture in front of a window reads as a mistake, so it comes down.
                    Log.AppendLine($"Painting {art.name}: on glass with no free wall in its room; taken down");
                    Object.DestroyImmediate(art.gameObject); Physics.SyncTransforms();
                    continue;
                }
                Undo.RecordObject(art, "Rehang");
                float turn = Vector3.SignedAngle(front, spot.normal, Vector3.up);
                art.RotateAround(b.center, Vector3.up, turn);
                var nb = Bounds(art);
                float depth = Mathf.Abs(Vector3.Dot(nb.size, spot.normal));
                var target = spot.point + Vector3.up * centreY + spot.normal * (depth / 2f + .01f);
                art.position += target - nb.center;
                usedArt.Add(target);
                Physics.SyncTransforms();
                Log.AppendLine($"Painting {art.name}: moved off the glass {(target - b.center).magnitude:F1} m onto a wall");
            }
        }

        // ------------------------------------------------------------------ vignettes

        static Material Find(string contains) =>
            AssetDatabase.FindAssets("t:Material").Select(AssetDatabase.GUIDToAssetPath).Where(p => Path.GetFileNameWithoutExtension(p).Contains(contains))
                .Select(AssetDatabase.LoadAssetAtPath<Material>).FirstOrDefault();

        static void Vignettes(Transform root, List<Face> faces, Dictionary<Collider, MeshFilter> owner, List<Vector3> usedArt, List<Transform> arts)
        {
            var oak = Find("Smoked oak joinery") ?? ModelKit.Mat("Vignette smoked oak", new Color(.26f, .19f, .14f), .45f);
            var bronze = Find("Dark bronze anodised aluminium") ?? ModelKit.Mat("Vignette bronze", new Color(.18f, .14f, .11f), .55f, .6f);
            var ceramic = ModelKit.Mat("Vignette glazed ceramic", new Color(.86f, .83f, .77f), .78f);
            var stoneware = ModelKit.Mat("Vignette charcoal stoneware", new Color(.16f, .16f, .17f), .35f);
            var shade = ModelKit.Mat("Vignette linen shade", new Color(.95f, .9f, .8f), .15f, 0f, null, null, new Color(.55f, .42f, .26f));
            var body = ModelKit.RoundedBox("Vignette credenza body", new Vector3(1.9f, .62f, .46f), .03f);
            var panel = ModelKit.RoundedBox("Vignette credenza door panel", new Vector3(.44f, .5f, .02f), .008f);
            var leg = ModelKit.Rod("Vignette credenza leg", .018f, .2f);
            var lampBase = ModelKit.Lathe("Vignette lamp base", new[] { new Vector2(0, 0), new Vector2(.07f, 0), new Vector2(.08f, .02f), new Vector2(.12f, .16f),
                new Vector2(.1f, .3f), new Vector2(.035f, .38f), new Vector2(.02f, .42f), new Vector2(0, .42f) });
            var lampShade = ModelKit.Lathe("Vignette lamp shade", new[] { new Vector2(.12f, 0), new Vector2(.2f, 0), new Vector2(.12f, .26f), new Vector2(.11f, .26f), new Vector2(.19f, .005f) });
            var vase = ModelKit.Lathe("Vignette vase", new[] { new Vector2(0, 0), new Vector2(.06f, 0), new Vector2(.09f, .1f), new Vector2(.07f, .28f), new Vector2(.04f, .34f),
                new Vector2(.05f, .38f), new Vector2(.045f, .38f), new Vector2(0, .36f) });
            // Copies come from the mansion's own hung collection, framed prints of a sensible size.
            string[] good = { "Gallery river industry artwork", "Master suite river artwork", "Central gallery dahlia painting", "Central gallery winter porches painting", "Dining room river painting", "Arrival oversized workshop artwork" };
            var pictures = good.Select(n => arts.FirstOrDefault(a => a != null && a.name == n && a.root.name.StartsWith("10 Original mansion"))).Where(a => a != null).ToList();
            Log.AppendLine($"Painting sources: {pictures.Count}");
            var placed = new List<Vector3>();
            var keepAway = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude)
                .Where(t => t.name.Contains("Door") || t.name.Contains("HidingSpot") || t.name.Contains("Pickup") || t.name.Contains("pickup") || t.name.Contains("Stair") || t.name.Contains("stair"))
                .Select(t => t.position).ToList();
            int pictureIndex = 0;
            var hungCopies = new List<(Transform src, Vector3 at)>();
            // Prefer the longest bare runs: rank by how many neighbours a sample has along its wall.
            var ranked = faces.OrderByDescending(f => faces.Count(o => o.normal == f.normal && Mathf.Abs(o.floor - f.floor) < .1f &&
                Mathf.Abs(Vector3.Dot(o.point - f.point, f.normal)) < .05f && (o.point - f.point).magnitude < 2.5f)).ToList();
            var why = new Dictionary<string, int>();
            void No(string reason, Face face) { if (face.floor > 1f) why[reason] = why.TryGetValue(reason, out var c) ? c + 1 : 1; }
            Log.AppendLine($"Wall faces per storey: {string.Join(", ", Floors.Select(fl => $"{faces.Count(x => Mathf.Abs(x.floor - fl) < .1f)} on {fl:F2}"))}");
            foreach (var f in ranked)
            {
                int storey = Array.IndexOf(Floors, f.floor);
                if (placed.Count(p => Mathf.Abs(p.y - f.floor) < .1f) >= MaxVignettes[storey]) continue;
                if (placed.Any(p => (p - f.point).magnitude < 7f)) { No("spacing", f); continue; }
                if (keepAway.Any(k => Mathf.Abs(k.y - f.floor) < 3f && (new Vector2(k.x - f.point.x, k.z - f.point.z)).magnitude < 2.2f)) { No("near door/hide/pickup/stair", f); continue; }
                // The credenza's own footprint and a walkway in front of it (1.6 m, 1.2 m in the upstairs bedrooms) are free.
                if (!WallClear(f, 1.2f, .05f, 1.0f, .5f, owner, physics: true)) { No("wall not clear", f); continue; }
                float walkDepth = f.floor > 1f ? 1.2f : 1.6f;
                var walk = f.point + f.normal * (.55f + walkDepth / 2f) + Vector3.up * .9f;
                if (Physics.CheckBox(walk, new Vector3(1.1f, .8f, walkDepth / 2f), Quaternion.LookRotation(f.normal), ~0, QueryTriggerInteraction.Collide)) { No("walkway blocked", f); continue; }
                bool art = WallClear(f, .85f, 1.35f, 2.55f, .1f, owner, physics: false) && usedArt.All(u => (u - (f.point + Vector3.up * 1.95f)).magnitude > 2.4f);

                var v = new GameObject($"Wall vignette {placed.Count + 1} at ({f.point.x:F0}, {f.point.z:F0})").transform;
                v.SetParent(root, false);
                v.position = f.point + f.normal * .245f; v.rotation = Quaternion.LookRotation(f.normal);
                ModelKit.Part(v, "Smoked oak credenza", body, oak, new Vector3(0f, .53f, 0f));
                for (int i = 0; i < 4; i++) ModelKit.Part(v, "Credenza door panel", panel, oak, new Vector3(-.705f + i * .47f, .53f, .235f), null, null, false);
                foreach (var lx in new[] { -.85f, .85f }) foreach (var lz in new[] { -.17f, .17f })
                    ModelKit.Part(v, "Bronze leg", leg, bronze, new Vector3(lx, .11f, lz), null, null, false);
                var col = v.gameObject.AddComponent<BoxCollider>(); col.center = new Vector3(0f, .42f, 0f); col.size = new Vector3(1.9f, .84f, .46f);
                ModelKit.Part(v, "Ceramic lamp base", lampBase, ceramic, new Vector3(-.6f, .84f, -.02f));
                ModelKit.Part(v, "Linen lamp shade", lampShade, shade, new Vector3(-.6f, 1.2f, -.02f), null, null, false);
                var glow = new GameObject("Lamp warm pool").AddComponent<Light>();
                glow.transform.SetParent(v, false); glow.transform.localPosition = new Vector3(-.6f, 1.22f, .35f);
                glow.type = LightType.Point; glow.range = 3.2f; glow.intensity = .55f; glow.color = new Color(1f, .8f, .55f); glow.shadows = LightShadows.None;
                ModelKit.Part(v, "Stoneware vase", vase, stoneware, new Vector3(.55f, .84f, 0f));
                if (art && pictures.Count > 0 && pictures.Any(p => p != null))
                {
                    // Never the same painting as another copy within 18 m (two in one view looked like a mistake).
                    Transform source = null;
                    for (int k = 0; k < pictures.Count && source == null; k++)
                    {
                        var candidate = pictures[(pictureIndex + k) % pictures.Count];
                        if (!hungCopies.Any(h => h.src == candidate && (h.at - f.point).magnitude < 18f)) source = candidate;
                    }
                    source ??= pictures[pictureIndex % pictures.Count];
                    pictureIndex++;
                    hungCopies.Add((source, f.point));
                    var copy = Object.Instantiate(source.gameObject, v).transform;
                    copy.name = "Painting — " + source.name;
                    // Face it into the room, centred over the credenza, flat on the wall.
                    OnGlassFront(source, out var srcFront);
                    copy.rotation = Quaternion.FromToRotation(srcFront, f.normal) * source.rotation;
                    var cb = Bounds(copy);
                    float depth = Mathf.Abs(Vector3.Dot(cb.size, f.normal));
                    // Big canvases hang higher so their lower edge clears the lamp.
                    float hang = Mathf.Max(1.95f, 1.6f + cb.extents.y);
                    copy.position += f.point + Vector3.up * hang + f.normal * (depth / 2f + .01f) - cb.center;
                    foreach (var c in copy.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                    usedArt.Add(f.point + Vector3.up * 1.95f);
                }
                GameObjectUtility.SetStaticEditorFlags(v.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                foreach (Transform c in v) if (!c.GetComponent<Light>()) GameObjectUtility.SetStaticEditorFlags(c.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                placed.Add(f.point);
                Physics.SyncTransforms();
                Log.AppendLine($"{v.name}{(art ? " with a painting" : "")} on storey {f.floor:F2}");
            }
            Log.AppendLine("Upstairs rejections: " + string.Join(", ", why.Select(k => $"{k.Key} {k.Value}")));
            Log.AppendLine($"Vignettes: {placed.Count} ({string.Join(", ", Floors.Select(fl => $"{placed.Count(p => Mathf.Abs(p.y - fl) < .1f)} on {fl:F2}"))})");
            CornerPlants(root, faces, owner, placed, keepAway);
        }

        // Tall potted plants (copies of the mansion's own) in bare room corners: two wall faces meeting at a right angle.
        static void CornerPlants(Transform root, List<Face> faces, Dictionary<Collider, MeshFilter> owner, List<Vector3> vignettes, List<Vector3> keepAway)
        {
            var source = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).Select(r => r.transform)
                .FirstOrDefault(t => t.name.EndsWith("SM_Prop_PlantPot_02") && t.root.name.StartsWith("10 Original mansion"));
            if (source == null) { Log.AppendLine("Plants: no source plant found"); return; }
            var srcBounds = Bounds(source);
            float pivotDrop = source.position.y - srcBounds.min.y;
            var existing = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude)
                .Where(r => r.name.Contains("PlantPot") || r.name.Contains("plant") || r.name.Contains("Plant")).Select(r => r.bounds.center).ToList();
            var planted = new List<Vector3>();
            int mask = 1 << ScanLayer, n = 0;
            foreach (var f in faces)
            {
                if (planted.Count(p => Mathf.Abs(p.y - f.floor) < .1f) >= MaxPlantsPerStorey) continue;
                var g = faces.FirstOrDefault(o => Mathf.Abs(o.floor - f.floor) < .1f && Mathf.Abs(Vector3.Dot(o.normal, f.normal)) < .01f &&
                    (o.point - f.point).magnitude < 1.3f && Vector3.Dot(o.point - f.point, f.normal) > -.05f);
                if (g.normal == Vector3.zero) continue;
                // The corner: on f's wall plane and g's wall plane.
                var corner = f.point; 
                if (Mathf.Abs(f.normal.x) > .5f) { corner.x = f.point.x; corner.z = g.point.z; } else { corner.z = f.point.z; corner.x = g.point.x; }
                var at = corner + (f.normal + g.normal) * .6f;
                at.y = f.floor;
                if (planted.Concat(existing).Any(p => (new Vector2(p.x - at.x, p.z - at.z)).magnitude < 3.5f && Mathf.Abs(p.y - f.floor - .8f) < 2.5f)) continue;
                if (vignettes.Any(v => (v - at).magnitude < 2f)) continue;
                if (keepAway.Any(k => Mathf.Abs(k.y - f.floor) < 3f && (new Vector2(k.x - at.x, k.z - at.z)).magnitude < 2f)) continue;
                var mid = at + Vector3.up * 1.1f;
                var half = new Vector3(.55f, 1f, .55f);
                if (Physics.CheckBox(mid, half, Quaternion.identity, mask, QueryTriggerInteraction.Ignore)) continue;
                if (Physics.OverlapBox(mid, half, Quaternion.identity, ~mask, QueryTriggerInteraction.Collide).Length > 0) continue;
                // The corner is this room's: both walls within reach, nothing in between.
                if (!Physics.Raycast(at + Vector3.up * 1.2f, -f.normal, 1.2f, mask) || !Physics.Raycast(at + Vector3.up * 1.2f, -g.normal, 1.2f, mask)) continue;
                var copy = Object.Instantiate(source.gameObject, root).transform;
                copy.name = $"Corner plant {++n} at ({at.x:F0}, {at.z:F0})";
                copy.SetPositionAndRotation(at + Vector3.up * pivotDrop, Quaternion.Euler(0f, (n * 67f) % 360f, 0f) * source.rotation);
                planted.Add(at + Vector3.up * .8f);
                Physics.SyncTransforms();
            }
            Log.AppendLine($"Corner plants: {planted.Count} ({string.Join(", ", Floors.Select(fl => $"{planted.Count(p => Mathf.Abs(p.y - fl - .8f) < .1f)} on {fl:F2}"))})");
        }

        // A painting's front is its thin axis pointing away from the wall; with no wall found it is the axis facing +x/+z.
        static void OnGlassFront(Transform art, out Vector3 front)
        {
            var b = Bounds(art);
            bool thinX = b.size.x < b.size.z;
            front = thinX ? Vector3.right : Vector3.forward;
            foreach (var axis in thinX ? new[] { Vector3.right, Vector3.left } : new[] { Vector3.forward, Vector3.back })
                if (Physics.RaycastAll(b.center, axis, (thinX ? b.extents.x : b.extents.z) + .3f).Any(h => !h.collider.transform.IsChildOf(art)))
                { front = -axis; return; }
        }
    }
}
#endif
