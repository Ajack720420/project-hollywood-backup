#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Interaction;
using ProjectHollywood.Player;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Editor
{
    // Survey for the jump-out back windows: each block house's window units (where, which way they face, sill height),
    // its doors, the colliders round each window, and how far Diddy walks from just inside a window to just outside it.
    // Read only. Output: Recordings/HouseWindows_2026-10-25/windows.txt
    public static class HouseWindowProbe
    {
        public static void Run()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            BotNavigationWorld.EnsureReady();
            var sb = new StringBuilder();
            var lots = GameObject.Find("02 Modular Detroit lots").transform;
            var path = new NavMeshPath();
            foreach (Transform lot in lots)
            {
                var house = lot.Find("HOUSE");
                if (house == null) continue;
                var walls = house.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Walls").Select(r => r.bounds).FirstOrDefault();
                sb.AppendLine($"{lot.name}: lot pos {lot.position:F2} yaw {lot.eulerAngles.y:F0}  walls c={walls.center:F2} s={walls.size:F2}");
                foreach (var door in Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None).Where(d => walls.Contains(d.transform.position) || Vector3.Distance(d.transform.position, walls.ClosestPoint(d.transform.position)) < 1f))
                    sb.AppendLine($"   door {door.name} at {door.transform.position:F2} normal {door.TraversalNormal:F2}");
                var windows = house.Find("WINDOWS");
                if (windows == null) { sb.AppendLine("   no WINDOWS"); continue; }
                foreach (Transform w in windows)
                {
                    var rs = w.GetComponentsInChildren<Renderer>(true);
                    if (rs.Length == 0) continue;
                    var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                    Vector3 c = b.center;
                    // Facing: out from the house middle along the window's thin axis.
                    Vector3 axis = b.size.x < b.size.z ? Vector3.right : Vector3.forward;
                    Vector3 outward = axis * Mathf.Sign(Vector3.Dot(c - walls.center, axis));
                    float floorY = FloorBelow(c - outward * .8f);
                    float groundOut = FloorBelow(c + outward * 1.2f);
                    string nav = "";
                    if (NavMesh.SamplePosition(c - outward * 1f, out var inHit, 1.5f, NavMesh.AllAreas) &&
                        NavMesh.SamplePosition(new Vector3(c.x, groundOut, c.z) + outward * 1.5f, out var outHit, 1.5f, NavMesh.AllAreas))
                    {
                        bool ok = NavMesh.CalculatePath(inHit.position, outHit.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
                        float len = 0; for (int i = 1; i < path.corners.Length; i++) len += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                        nav = ok ? $"walk-around {len:F1} m (straight {Vector3.Distance(inHit.position, outHit.position):F1})" : $"no path ({path.status})";
                    }
                    else nav = "no navmesh in/out";
                    var cols = Physics.OverlapBox(c, b.extents + Vector3.one * .05f).Select(x => $"{x.name}({x.GetType().Name} {x.bounds.size:F2})").Distinct().Take(6);
                    sb.AppendLine($"   window {w.name,-10} c={c:F2} size={b.size:F2} out={outward:F0} sill={b.min.y - floorY:F2} above floor (floor {floorY:F2}, ground outside {groundOut:F2}) {nav}");
                    sb.AppendLine($"      renderers {string.Join(",", rs.Select(r => r.name + (r.enabled ? "" : "(off)")).Distinct())}  colliders {string.Join(", ", cols)}");
                }
            }
            Directory.CreateDirectory("Recordings/HouseWindows_2026-10-25");
            File.WriteAllText("Recordings/HouseWindows_2026-10-25/windows.txt", sb.ToString());
            Debug.Log("[HouseWindowProbe] done");
        }

        static float FloorBelow(Vector3 p)
        {
            var hits = Physics.RaycastAll(p + Vector3.up * 1.5f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore).Where(h => h.normal.y > .7f).OrderBy(h => h.distance);
            return hits.Any() ? hits.First().point.y : float.NaN;
        }
    }
}
#endif
