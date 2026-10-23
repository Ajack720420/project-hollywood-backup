#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ProjectHollywood.Editor.Tests
{
    // Opt-in: finds the barest indoor spots in the mansion and the club (few furnishing-sized renderers in reach) and
    // shoots them as the game lights them, with their mean brightness. Output: Recordings/RoomDressing_2026-10-23/<ROOM_SHOT_LABEL>/.
    public sealed class RoomDressingSurvey
    {
        public static string Folder(string label) => Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/RoomDressing_2026-10-23", label));
        public const string MansionRoot = "10 Original mansion — recovered architecture and interior";

        public struct Spot { public Vector3 eye; public float yaw; public int props; public string area; }

        // Furnishing-scale renderers (not walls, floors or ceilings) whose bounds come within reach of a standing spot.
        public static int PropsNear(Vector3 eye, List<Bounds> props, float reach)
        {
            int n = 0;
            foreach (var b in props) if (b.SqrDistance(eye) < reach * reach && Mathf.Abs(b.center.y - eye.y) < 2.2f) n++;
            return n;
        }

        public static List<Bounds> FurnishingBounds()
        {
            var list = new List<Bounds>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (!r.enabled) continue;
                var b = r.bounds; float max = Mathf.Max(b.size.x, b.size.y, b.size.z), min = Mathf.Min(b.size.x, b.size.y, b.size.z);
                if (max > 3.2f || max < .15f || (min < .03f && max > 1.2f)) continue;
                list.Add(b);
            }
            return list;
        }

        public static List<Spot> BareSpots(Bounds area, string name, List<Bounds> props, int take)
        {
            var spots = new List<Spot>();
            for (float x = area.min.x + 1.5f; x < area.max.x - 1.5f; x += 2.5f)
                for (float z = area.min.z + 1.5f; z < area.max.z - 1.5f; z += 2.5f)
                {
                    float y = area.max.y + 1f;
                    for (int level = 0; level < 4; level++)
                    {
                        if (!Physics.Raycast(new Vector3(x, y, z), Vector3.down, out var floor, y - area.min.y + 1f, ~0, QueryTriggerInteraction.Ignore)) break;
                        y = floor.point.y - .4f;
                        if (floor.normal.y < .85f) continue;
                        var eye = floor.point + Vector3.up * 1.6f;
                        if (Physics.CheckSphere(eye, .35f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        if (!NightLightingDirector.ProbeIndoors(eye)) continue;
                        // Face the longest clear line (the room, not the wall beside you).
                        float best = 0f, yaw = 0f;
                        for (int i = 0; i < 8; i++)
                        {
                            var d = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
                            float reach = Physics.Raycast(eye, d, out var hit, 20f, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : 20f;
                            if (reach > best) { best = reach; yaw = i * 45f; }
                        }
                        if (best < 3.5f) continue;   // corridors and closets
                        spots.Add(new Spot { eye = eye, yaw = yaw, props = PropsNear(eye, props, 4.5f), area = name });
                    }
                }
            // Barest first, at least 6 m apart.
            var chosen = new List<Spot>();
            foreach (var s in spots.OrderBy(s => s.props))
            {
                if (chosen.Any(c => (c.eye - s.eye).sqrMagnitude < 36f)) continue;
                chosen.Add(s); if (chosen.Count >= take) break;
            }
            return chosen;
        }

        [Test, Explicit]
        public void ListFurniture()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            var keys = new[] { "sofa", "couch", "sectional", "armchair", "lounge chair", "chair", "coffee", "side table", "console", "rug", "carpet", "plant", "palm", "fern", "lamp", "art", "painting", "canvas", "frame", "sculpture", "vase", "bench", "ottoman", "piano", "bar", "stool", "bookcase", "shelf", "tv", "television", "speaker", "booth", "table" };
            var sb = new StringBuilder();
            var groups = new Dictionary<string, List<Transform>>();
            foreach (var root in new[] { MansionRoot, "19 Mansion club — underground", "11 Mansion estate exterior — motor court, pool, grotto and gardens" })
            {
                var r0 = GameObject.Find(root); if (!r0) continue;
                foreach (var t in r0.GetComponentsInChildren<Transform>())
                {
                    string n = t.name.ToLowerInvariant();
                    if (!keys.Any(k => n.Contains(k))) continue;
                    var rs = t.GetComponentsInChildren<Renderer>(); if (rs.Length == 0 || rs.Length > 40) continue;
                    if (t.parent && keys.Any(k => t.parent.name.ToLowerInvariant().Contains(k)) && t.parent.GetComponentsInChildren<Renderer>().Length <= 40) continue;   // report the top-most
                    string key = System.Text.RegularExpressions.Regex.Replace(t.name, @"[\s_]*\(?\d+\)?$", "");
                    if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<Transform>();
                    list.Add(t);
                }
            }
            foreach (var g in groups.OrderBy(g => g.Key))
            {
                var t = g.Value[0]; var rs = t.GetComponentsInChildren<Renderer>();
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                sb.AppendLine($"{g.Value.Count,3} x {g.Key} | {rs.Length} r, {t.GetComponentsInChildren<Collider>().Length} col, lights {t.GetComponentsInChildren<Light>().Length} | size {b.size:F2} | first at {b.center:F1} | {t.parent?.name}");
            }
            Directory.CreateDirectory(Folder("survey"));
            File.WriteAllText(Path.Combine(Folder("survey"), "furniture.txt"), sb.ToString());
        }

        // Re-shoots the spots the first survey found (from survey/rooms.txt), for before/after pairs.
        [Test, Explicit]
        public void ReshootSurveySpots()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            string label = System.Environment.GetEnvironmentVariable("ROOM_SHOT_LABEL") is { Length: > 0 } l ? l : "after";
            Directory.CreateDirectory(Folder(label));
            var go = new GameObject("Room camera");
            var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.allowHDR = true; cam.fieldOfView = 70f; cam.nearClipPlane = .05f; cam.farClipPlane = 200f;
            go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            var rt = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
            var log = new StringBuilder();
            try
            {
                foreach (var line in File.ReadAllLines(Path.Combine(Folder("survey"), "rooms.txt")))
                {
                    var m = System.Text.RegularExpressions.Regex.Match(line, @"^(\w+_\d+_x(-?\d+)_y(-?\d+)_z(-?\d+)): .*yaw (\d+)");
                    if (!m.Success) continue;
                    var eye = new Vector3(float.Parse(m.Groups[2].Value), float.Parse(m.Groups[3].Value), float.Parse(m.Groups[4].Value));
                    // The names round the eye to whole metres: find the standing height again.
                    if (Physics.Raycast(eye + Vector3.up * .6f, Vector3.down, out var floor, 3f)) eye.y = floor.point.y + 1.6f;
                    go.transform.SetPositionAndRotation(eye, Quaternion.Euler(8f, float.Parse(m.Groups[5].Value), 0f));
                    cam.targetTexture = rt; cam.Render(); cam.Render();
                    var prev = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); tex.Apply(); RenderTexture.active = prev;
                    double sum = 0; foreach (var p in tex.GetPixels32()) sum += .2126 * p.r + .7152 * p.g + .0722 * p.b;
                    File.WriteAllBytes(Path.Combine(Folder(label), m.Groups[1].Value + ".png"), tex.EncodeToPNG());
                    log.AppendLine($"{m.Groups[1].Value}: luma {sum / (960 * 540):F1}");
                }
            }
            finally { cam.targetTexture = null; Object.DestroyImmediate(go); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); }
            File.WriteAllText(Path.Combine(Folder(label), "rooms.txt"), log.ToString());
        }

        [Test, Explicit]
        public void FindBareRooms()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            string label = System.Environment.GetEnvironmentVariable("ROOM_SHOT_LABEL") is { Length: > 0 } l ? l : "survey";
            Directory.CreateDirectory(Folder(label));
            var props = FurnishingBounds();
            var log = new StringBuilder();
            var areas = new List<(string, Bounds)>();
            var roots = System.Environment.GetEnvironmentVariable("ROOM_ROOTS") is { Length: > 0 } rr ? rr.Split('|') : new[] { MansionRoot, "19 Mansion club — underground" };
            foreach (var rootName in roots)
            {
                var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name.StartsWith(rootName)); if (!root) { log.AppendLine("missing " + rootName); continue; }
                var rs = root.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                areas.Add((rootName.Contains("club") ? "club" : rootName.Contains("Original mansion") ? "mansion" : new string(rootName.Where(char.IsLetterOrDigit).Take(10).ToArray()), b));
                log.AppendLine($"{rootName}: bounds {b.min:F1}..{b.max:F1}");
            }
            var all = new List<Spot>();
            foreach (var (name, b) in areas) all.AddRange(BareSpots(b, name, props, name == "club" ? 4 : 8));
            var go = new GameObject("Room camera");
            var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.allowHDR = true; cam.fieldOfView = 70f; cam.nearClipPlane = .05f; cam.farClipPlane = 200f;
            go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            var rt = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
            try
            {
                int i = 0;
                foreach (var s in all)
                {
                    go.transform.SetPositionAndRotation(s.eye, Quaternion.Euler(8f, s.yaw, 0f));
                    cam.targetTexture = rt; cam.Render(); cam.Render();
                    var prev = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); tex.Apply(); RenderTexture.active = prev;
                    double sum = 0; foreach (var p in tex.GetPixels32()) sum += .2126 * p.r + .7152 * p.g + .0722 * p.b;
                    string name = $"{s.area}_{i:00}_x{s.eye.x:F0}_y{s.eye.y:F0}_z{s.eye.z:F0}";
                    File.WriteAllBytes(Path.Combine(Folder(label), name + ".png"), tex.EncodeToPNG());
                    log.AppendLine($"{name}: props within 4.5 m {s.props}, yaw {s.yaw}, luma {sum / (960 * 540):F1}");
                    i++;
                }
            }
            finally { cam.targetTexture = null; Object.DestroyImmediate(go); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); }
            File.WriteAllText(Path.Combine(Folder(label), "rooms.txt"), log.ToString());
            Debug.Log("[RoomSurvey]\n" + log);
        }
    }
}
#endif
