#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Editor.Tests;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    // 2026-10-23: furnishes the mansion's bare halls and lights the underground club, in place on the live scene (root 21).
    //   - Bare rooms: the barest open floor spots (RoomDressingSurvey) each get a copy of the mansion's own morning-room
    //     seating group (rug, sofa, two armchairs, coffee table, cushions, plant, a lit floor lamp), turned to face the
    //     room's long axis, and the nearest big blank wall gets one of the mansion's artworks. A spot is used only when the
    //     group's footprint plus a walkway margin is clear of every collider (doors, hiding spots, pickups, stairs).
    //   - Club: a grid of soft ceiling fills (warm and magenta) over the club floor and a wash on each wall.
    // The furniture keeps its colliders (you can't walk through a sofa), so navigation is re-baked afterwards.
    // Re-running rebuilds root 21. Backup: Recordings/RoomDressing_2026-10-23/DetroitNeighborhood.before-room-dressing.unity.
    // Batch: -executeMethod ProjectHollywood.Editor.RoomDressingPass.Run
    public static class RoomDressingPass
    {
        const string ScenePath = "Assets/_Project/Scenes/DetroitNeighborhood.unity";
        const string Backup = "Recordings/RoomDressing_2026-10-23/DetroitNeighborhood.before-room-dressing.unity";
        const string Root = "21 Room dressing 2026-10-23 — furnished halls and club lighting";
        const string ClubRoot = "19 Mansion club — underground";
        static readonly string[] SetPieces =
        {
            "Morning room seating rug", "Morning room seating rug bound edge", "Morning room sofa", "Morning room armchair A", "Morning room armchair B",
            "Morning room coffee table", "Morning sofa tailored cushion A", "Morning sofa tailored cushion B",
        };
        // The morning room spreads its group over a 7 x 8 m rug; the copies are drawn in to suit an ordinary hall.
        const float Gather = .52f;
        const int MaxSets = 8;

        public static void Run()
        {
            var log = new StringBuilder();
            try
            {
                if (!File.Exists(Backup)) { Directory.CreateDirectory(Path.GetDirectoryName(Backup)); File.Copy(ScenePath, Backup); log.AppendLine("Backed up the scene to " + Backup); }
                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == Root);
                if (old) Object.DestroyImmediate(old);
                Physics.SyncTransforms();
                var root = new GameObject(Root).transform;
                hung.Clear();

                Furnish(root, log);
                LightClub(root, log);

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                log.AppendLine("Scene saved.");
                Expansion.ExpansionBuilder.BakePlayerNavigation();
                log.AppendLine("Navigation re-baked.");
            }
            catch (Exception e) { log.AppendLine("[RoomDressingPass] FAILED: " + e); }
            Debug.Log("[RoomDressingPass]\n" + log);
            Directory.CreateDirectory("Recordings/RoomDressing_2026-10-23");
            File.WriteAllText("Recordings/RoomDressing_2026-10-23/pass_report.txt", log.ToString());
        }

        // ------------------------------------------------------------------ furniture
        static void Furnish(Transform root, StringBuilder log)
        {
            var mansion = GameObject.Find(RoomDressingSurvey.MansionRoot) ?? throw new InvalidOperationException("mansion missing");
            var all = mansion.GetComponentsInChildren<Transform>(true);
            var pieces = SetPieces.Select(n => all.FirstOrDefault(t => t.name == n)).Where(t => t).ToList();
            var lamp = all.FirstOrDefault(t => t.name == "Living room floor lamp");
            if (pieces.Count < 6) throw new InvalidOperationException("seating group pieces missing: found " + pieces.Count);
            // The group's frame: centred on the rug, facing from the sofa toward the coffee table.
            var rug = pieces.First(t => t.name == "Morning room seating rug");
            var sofa = pieces.First(t => t.name == "Morning room sofa");
            var rugB = Bounds(rug);
            Vector3 centre = new Vector3(rugB.center.x, rugB.min.y, rugB.center.z);
            Vector3 facing = Vector3.ProjectOnPlane(centre - Bounds(sofa).center, Vector3.up).normalized;
            var frame = Matrix4x4.TRS(centre, Quaternion.LookRotation(facing), Vector3.one).inverse;
            var footprint = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var p in pieces)
            {
                var b = Bounds(p); var local = frame.MultiplyPoint3x4(b.center);
                bool rugPiece = p.name.Contains("rug");
                var size = rugPiece ? Vector3.Scale(b.size, new Vector3(Gather, 1f, Gather)) : b.size;
                var c = new Vector3(local.x * Gather, local.y, local.z * Gather);
                footprint.Encapsulate(new Bounds(c, rugPiece ? size : new Vector3(Mathf.Max(size.x, size.z), size.y, Mathf.Max(size.x, size.z))));
            }
            var plant = all.FirstOrDefault(t => t.name == "Morning room plant");
            log.AppendLine($"Seating group: {pieces.Count} pieces, footprint {footprint.size:F1} (local), lamp {(lamp ? "yes" : "no")}");

            var mansionBounds = Bounds(mansion.transform);
            var props = RoomDressingSurvey.FurnishingBounds();
            var spots = RoomDressingSurvey.BareSpots(mansionBounds, "mansion", props, 30);
            // The hall a guest walks into from the front door (the review shot from (0, 96) looking north) comes first.
            foreach (var hall in new[] { new Vector3(0f, 0f, 103f) })
                if (Physics.Raycast(hall + Vector3.up * 3f, Vector3.down, out var hf, 5f, ~0, QueryTriggerInteraction.Ignore))
                    spots.Insert(0, new RoomDressingSurvey.Spot { eye = hf.point + Vector3.up * 1.6f, yaw = 0f, props = 0, area = "mansion" });
            var art = all.Where(t => t.name.Contains("painting") || t.name.Contains("artwork")).Where(t => Bounds(t).size.y > .9f).ToList();
            int placed = 0, rejected = 0, artPlaced = 0;
            var used = new List<Vector3>();
            foreach (var s in spots)
            {
                if (placed >= MaxSets) break;
                Vector3 floor = s.eye - Vector3.up * 1.6f;
                if (used.Any(u => (u - floor).sqrMagnitude < 81f)) continue;
                if (floor.y < -1f) continue;   // the club below is furnished already
                // Search around the bare spot (out to 5 m, nearest first) and over four headings for a clear, level place.
                bool done = false;
                var candidates = new List<Vector3>();
                for (float dx = -5f; dx <= 5f; dx += .5f) for (float dz = -5f; dz <= 5f; dz += .5f) if (dx * dx + dz * dz <= 25f) candidates.Add(new Vector3(dx, 0f, dz));
                string why = "no clear spot";
                foreach (var off in candidates.OrderBy(c => c.sqrMagnitude))
                {
                    Vector3 at = floor + off;
                    if (!Physics.Raycast(at + Vector3.up * .8f, Vector3.down, out var standing, 1.6f, ~0, QueryTriggerInteraction.Ignore) || Mathf.Abs(standing.point.y - floor.y) > .06f) continue;
                    at = standing.point;
                    foreach (float turn in new[] { 0f, 90f, 180f, 270f })
                    {
                        var rotation = Quaternion.Euler(0f, s.yaw + turn, 0f);
                        if (Blocker(at, rotation, footprint, .9f) != null) continue;
                        if (!OnFloor(at, rotation, footprint)) { why = "uneven floor"; continue; }
                        var set = new GameObject($"Furnished seating group {placed} at ({at.x:F0}, {at.z:F0})").transform;
                        set.SetParent(root, false); set.SetPositionAndRotation(at, rotation);
                        var place = Matrix4x4.TRS(at, rotation, Vector3.one) * frame;
                        foreach (var p in pieces) Copy(p, set, place, frame);
                        if (plant)
                        {
                            var pl = Object.Instantiate(plant.gameObject, set); pl.name = "Plant";
                            pl.transform.position = at + rotation * new Vector3(footprint.min.x - .1f, 0f, footprint.min.z + .3f) + Vector3.up * (plant.position.y - Bounds(plant).min.y);
                        }
                        if (lamp)
                        {
                            var l = Object.Instantiate(lamp.gameObject, set);
                            l.name = "Floor lamp";
                            l.transform.position = at + rotation * new Vector3(footprint.max.x + .2f, 0f, footprint.min.z + .4f) + Vector3.up * (lamp.position.y - Bounds(lamp).min.y);
                        }
                        if (art.Count > 0 && HangArt(set, art[placed % art.Count], at, rotation)) artPlaced++;
                        used.Add(floor); used.Add(at); placed++; done = true;
                        Physics.SyncTransforms();
                        log.AppendLine($"  set {placed - 1} at {at:F1} yaw {rotation.eulerAngles.y:F0} ({off.magnitude:F1} m from bare spot {floor:F1})");
                        break;
                    }
                    if (done) break;
                }
                if (!done) log.AppendLine($"    spot {floor:F1}: {why}");
                if (!done) rejected++;
            }
            log.AppendLine($"Furnished {placed} bare spots ({rejected} rejected as too tight), {artPlaced} artworks hung.");
            GalleryWalls(root, art, spots, log);
        }

        static Bounds Bounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }

        static IEnumerable<Vector3> Corners(Bounds b)
        {
            for (int i = 0; i < 8; i++) yield return b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2 & 1) * 2 - 1));
        }

        // A copy placed by the group's frame, its position drawn in toward the group's centre; rugs shrink to match.
        static void Copy(Transform source, Transform parent, Matrix4x4 place, Matrix4x4 frame)
        {
            var copy = Object.Instantiate(source.gameObject, parent);
            copy.name = source.name.Replace("Morning room ", "").Replace("Morning ", "");
            var local = frame.MultiplyPoint3x4(source.position);
            local = new Vector3(local.x * Gather, local.y, local.z * Gather);
            var world = place * frame.inverse;   // the group's rotation in world terms
            copy.transform.SetPositionAndRotation(parent.TransformPoint(local), world.rotation * source.rotation);
            var scale = source.lossyScale;
            if (source.name.Contains("rug")) scale = new Vector3(scale.x * Gather, scale.y, scale.z * Gather);   // rugs lie flat: local x/z are the floor plane
            copy.transform.localScale = scale;
        }

        // Is the group's footprint (in its own frame, placed at `at`) plus a margin free of colliders from ankle to head height?
        static string Blocker(Vector3 at, Quaternion rotation, Bounds footprint, float margin)
        {
            var half = new Vector3(footprint.extents.x + margin, .85f, footprint.extents.z + margin);
            var centre = at + rotation * new Vector3(footprint.center.x, 0f, footprint.center.z) + Vector3.up * 1.05f;
            var hits = Physics.OverlapBox(centre, half, rotation, ~0, QueryTriggerInteraction.Collide);
            return hits.Length == 0 ? null : string.Join(", ", hits.Take(3).Select(h => h.name + (h.transform.parent ? "<" + h.transform.parent.name : "")));
        }

        // Every corner and the middle of the footprint stand on floor within 6 cm of the spot (no steps or holes).
        static bool OnFloor(Vector3 at, Quaternion rotation, Bounds footprint)
        {
            foreach (var x in new[] { footprint.min.x, 0f, footprint.max.x })
                foreach (var z in new[] { footprint.min.z, 0f, footprint.max.z })
                {
                    var p = at + rotation * new Vector3(x, 0f, z);
                    if (!Physics.Raycast(p + Vector3.up * .5f, Vector3.down, out var hit, 1.2f, ~0, QueryTriggerInteraction.Ignore)) return false;
                    if (Mathf.Abs(hit.point.y - at.y) > .06f) return false;
                }
            return true;
        }

        // The nearest wall behind the sofa, if it is wide and blank: an artwork centred on it at 1.7 m.
        static bool HangArt(Transform set, Transform art, Vector3 at, Quaternion rotation)
        {
            // The nearest solid, wide, upright wall in the four directions round the group (glass and doors don't count).
            Vector3 eye = at + Vector3.up * 1.7f, back = Vector3.zero;
            RaycastHit wall = default; bool found = false;
            foreach (float look in new[] { 180f, 90f, 270f, 0f })
            {
                Vector3 d = rotation * Quaternion.Euler(0f, look, 0f) * Vector3.forward;
                if (!Physics.Raycast(eye, d, out var hit, 9f, ~0, QueryTriggerInteraction.Ignore) || Mathf.Abs(hit.normal.y) > .1f) continue;
                string n = (hit.collider.name + " " + (hit.collider.transform.parent ? hit.collider.transform.parent.name : "")).ToLowerInvariant();
                if (n.Contains("glass") || n.Contains("door") || n.Contains("window") || n.Contains("curtain")) continue;
                Vector3 side = Vector3.Cross(Vector3.up, hit.normal);
                bool wide = true;
                foreach (float s in new[] { -1.2f, 1.2f })
                    if (!Physics.Raycast(eye + d * (hit.distance - .3f) + side * s, d, out var w2, .6f, ~0, QueryTriggerInteraction.Ignore) || Vector3.Dot(w2.normal, hit.normal) < .95f) wide = false;
                if (!wide) continue;
                if (!found || hit.distance < wall.distance) { wall = hit; back = d; found = true; }
            }
            if (!found) return false;
            Hang(set, art, wall, at.y);
            return true;
        }

        static readonly List<Vector3> hung = new List<Vector3>();

        // Hangs a copy of `art` centred on the wall hit, 1.75 m over `floorY`, with a warm picture light above it.
        static void Hang(Transform parent, Transform art, RaycastHit wall, float floorY)
        {
            var copy = Object.Instantiate(art.gameObject, parent);
            copy.name = "Artwork — " + art.name;
            // Art pieces face away from their wall; turn the copy so its front faces into this room.
            var srcBack = Physics.Raycast(Bounds(art).center, art.forward, .5f) ? art.forward : -art.forward;
            var turn = Quaternion.FromToRotation(new Vector3(srcBack.x, 0f, srcBack.z).normalized, -wall.normal);
            copy.transform.rotation = turn * art.rotation;
            // Move it so its bounds centre sits on the wall (half its depth out) at 1.75 m over the floor.
            var b = Bounds(copy.transform);
            float depth = Mathf.Abs(Vector3.Dot(b.size, new Vector3(Mathf.Abs(wall.normal.x), 0f, Mathf.Abs(wall.normal.z))));
            Vector3 target = wall.point + wall.normal * (depth * .5f + .02f);
            target.y = floorY + 1.75f;
            copy.transform.position += target - b.center;
            foreach (var c in copy.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            foreach (var l in copy.GetComponentsInChildren<Light>()) Object.DestroyImmediate(l);
            var lamp = new GameObject("Picture light"); lamp.transform.SetParent(copy.transform, true);
            lamp.transform.position = target + wall.normal * .6f + Vector3.up * (b.extents.y + .45f);
            lamp.transform.rotation = Quaternion.LookRotation(target - lamp.transform.position);
            var light = lamp.AddComponent<Light>(); light.type = LightType.Spot; light.color = new Color(1f, .8f, .58f);
            light.spotAngle = 60f; light.innerSpotAngle = 30f; light.intensity = 3.5f; light.range = 3.5f; light.shadows = LightShadows.None;
            hung.Add(target);
        }

        // Large blank walls in the mansion's halls get the mansion's own artworks, at least 5 m apart.
        static int GalleryWalls(Transform root, List<Transform> art, List<RoomDressingSurvey.Spot> spots, StringBuilder log)
        {
            if (art.Count == 0) return 0;
            var g = new GameObject("Gallery walls — artworks on blank walls").transform; g.SetParent(root, false);
            foreach (var a in art) hung.Add(Bounds(a).center);
            int n = 0;
            foreach (var spot in spots)
            {
                if (n >= 24) break;
                Vector3 floor = spot.eye - Vector3.up * 1.6f;
                if (floor.y < -1f) continue;
                foreach (float look in new[] { 0f, 90f, 180f, 270f })
                {
                    Vector3 d = Quaternion.Euler(0f, spot.yaw + look, 0f) * Vector3.forward;
                    if (!Physics.Raycast(spot.eye + Vector3.up * .15f, d, out var wall, 9f, ~0, QueryTriggerInteraction.Ignore) || Mathf.Abs(wall.normal.y) > .1f) continue;
                    if (wall.distance < 2f) continue;
                    string name = (wall.collider.name + " " + (wall.collider.transform.parent ? wall.collider.transform.parent.name : "")).ToLowerInvariant();
                    if (name.Contains("glass") || name.Contains("door") || name.Contains("window") || name.Contains("curtain") || name.Contains("closet")) continue;
                    var centre = new Vector3(wall.point.x, floor.y + 1.75f, wall.point.z);
                    if (hung.Any(h => (h - centre).sqrMagnitude < 25f)) continue;
                    // Blank: 1.8 m of flat wall either way, nothing drawn in front of it.
                    Vector3 side = Vector3.Cross(Vector3.up, wall.normal);
                    bool blank = true;
                    foreach (float s in new[] { -1.8f, -.9f, .9f, 1.8f })
                        foreach (float y in new[] { -.6f, .6f })
                        {
                            var from = centre + wall.normal * .3f + side * s + Vector3.up * y;
                            if (!Physics.Raycast(from, -wall.normal, out var w2, .6f, ~0, QueryTriggerInteraction.Ignore) || Vector3.Dot(w2.normal, wall.normal) < .97f) blank = false;
                        }
                    if (!blank) continue;
                    var face = new Bounds(centre + wall.normal * .2f, new Vector3(1f, 1.6f, 1f));
                    bool drawn = false;
                    foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
                    {
                        if (!r.enabled || r.bounds.size.magnitude > 6f) continue;
                        if (r.bounds.Intersects(face)) { drawn = true; break; }
                    }
                    if (drawn) continue;
                    wall.point = new Vector3(wall.point.x, centre.y, wall.point.z);
                    Hang(g, art[n % art.Count], wall, floor.y);
                    n++;
                    break;
                }
            }
            log.AppendLine($"Gallery walls: {n} artworks hung on blank walls.");
            return n;
        }

        // ------------------------------------------------------------------ club lighting
        static void LightClub(Transform root, StringBuilder log)
        {
            var club = GameObject.Find(ClubRoot);
            if (!club) { log.AppendLine("Club missing"); return; }
            var g = new GameObject("Club lighting — ceiling fills and wall washes").transform; g.SetParent(root, false);
            var b = Bounds(club.transform);
            var warm = new Color(1f, .7f, .48f); var magenta = new Color(.95f, .35f, .85f); var violet = new Color(.55f, .45f, 1f);
            int fills = 0, washes = 0;
            for (float x = b.min.x + 2f; x < b.max.x - 1f; x += 6f)
                for (float z = b.min.z + 2f; z < b.max.z - 1f; z += 6f)
                {
                    // Club floor: the first floor under y = -2 inside the club bounds, with a ceiling over it.
                    if (!Physics.Raycast(new Vector3(x, -2.2f, z), Vector3.down, out var floor, 9f, ~0, QueryTriggerInteraction.Ignore) || floor.normal.y < .85f) continue;
                    if (floor.point.y > -4f || !Physics.Raycast(floor.point + Vector3.up * .5f, Vector3.up, out var ceiling, 6f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (!Physics.Raycast(floor.point + Vector3.up * 1.2f, Vector3.left, 30f) || !Physics.Raycast(floor.point + Vector3.up * 1.2f, Vector3.right, 30f)) continue;   // outside the room
                    float h = ceiling.point.y - .35f;
                    var go = new GameObject("Club ceiling fill"); go.transform.SetParent(g, false);
                    go.transform.position = new Vector3(x, h, z);
                    var l = go.AddComponent<Light>(); l.type = LightType.Point; l.shadows = LightShadows.None;
                    int k = (Mathf.RoundToInt(x / 6f) + Mathf.RoundToInt(z / 6f)) & 3;
                    l.color = k == 0 ? magenta : k == 1 ? warm : k == 2 ? violet : warm;
                    l.intensity = 7f; l.range = 9f;
                    fills++;
                    // A wash on the nearest wall, aimed down it.
                    foreach (var d in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                        if (Physics.Raycast(floor.point + Vector3.up * 1.5f, d, out var wall, 3.2f, ~0, QueryTriggerInteraction.Ignore) && Mathf.Abs(wall.normal.y) < .1f)
                        {
                            var w = new GameObject("Club wall wash"); w.transform.SetParent(g, false);
                            w.transform.position = wall.point + wall.normal * .5f + Vector3.up * (h - floor.point.y - 1.7f);
                            w.transform.rotation = Quaternion.LookRotation(-wall.normal * .35f + Vector3.down);
                            var wl = w.AddComponent<Light>(); wl.type = LightType.Spot; wl.spotAngle = 80f; wl.innerSpotAngle = 40f; wl.shadows = LightShadows.None;
                            wl.color = k == 1 ? violet : warm; wl.intensity = 10f; wl.range = 7f;
                            washes++; break;
                        }
                }
            log.AppendLine($"Club: bounds {b.min:F1}..{b.max:F1}, {fills} ceiling fills, {washes} wall washes.");
        }
    }
}
#endif
