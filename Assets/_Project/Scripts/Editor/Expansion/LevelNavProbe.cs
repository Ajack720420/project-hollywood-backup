#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Editor.Expansion
{
    // Read-only: why a validation destination is unreachable. Builds collision navigation like ExpansionValidation,
    // then reports the sampled target, the partial path's end and the colliders around both.
    public static class LevelNavProbe
    {
        const string Out = "Recordings/LevelPolish_2026-10-20/nav_probe.txt";

        public static void Bath() => Probe("Mansion upstairs bath", new Vector3(-46, 1.4f, 26));

        // Experiment (scene not saved): bath path status with the interior pass's lower-level colliders on/off.
        public static void BathExperiment()
        {
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            var sb = new StringBuilder();
            var root = scene.GetRootGameObjects().First(g => g.name == LevelInteriorPass.RootName).transform;
            var lower = root.GetComponentsInChildren<Transform>(true).First(t => t.name.StartsWith("Mansion lower level"));
            var fit = lower.Find("Basement fit-out"); var walls = lower.Find("Enclosure walls");
            sb.AppendLine($"fit-out colliders: {fit.GetComponentsInChildren<Collider>().Length} ({string.Join(", ", fit.GetComponentsInChildren<Collider>().GroupBy(c => c.GetType().Name).Select(g => g.Key + " x" + g.Count()))})");
            sb.AppendLine("as saved: " + Status());
            foreach (var c in fit.GetComponentsInChildren<Collider>()) c.enabled = false;
            sb.AppendLine("fit-out colliders off: " + Status());
            foreach (var c in walls.GetComponentsInChildren<Collider>()) c.enabled = false;
            sb.AppendLine("fit-out and walls off: " + Status());
            File.WriteAllText("Recordings/LevelPolish_2026-10-20/nav_experiment.txt", sb.ToString());
        }

        // Experiment 2 (scene not saved): which fit-out collision layouts keep the bath path complete.
        public static void BathExperiment2()
        {
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            var sb = new StringBuilder();
            var root = scene.GetRootGameObjects().First(g => g.name == LevelInteriorPass.RootName).transform;
            var fit = root.GetComponentsInChildren<Transform>(true).First(t => t.name == "Basement fit-out");
            var props = fit.Cast<Transform>().ToList();
            var boxes = fit.GetComponentsInChildren<BoxCollider>().ToList();
            sb.AppendLine($"per-prop boxes ({boxes.Count}): " + Status());
            foreach (var b in boxes) b.enabled = false;
            sb.AppendLine("none: " + Status());
            string[] big = { "DHI_Three_Seat_Sofa", "DHI_Workbench", "DMH_Bookshelf_V2", "DHI_Tool_Cabinet", "DHI_Water_Heater", "DHI_Clothes_Dryer" };
            foreach (var b in boxes) b.enabled = big.Any(n => b.name.StartsWith(n));
            sb.AppendLine("six big pieces: " + Status());
            foreach (var b in boxes) b.enabled = big.Take(3).Any(n => b.name.StartsWith(n));
            sb.AppendLine("sofa, workbench, bookshelf: " + Status());
            foreach (var b in boxes) b.enabled = false;
            // One flush strip per wall run, covering the props along it.
            var strips = new GameObject("temp strips").transform;
            foreach (var group in props.GroupBy(p => p.position.z > 90f ? (p.position.x < 9 ? "north-west" : "north-east") : p.position.x < 2 ? "west" : "east"))
            {
                var rs = group.SelectMany(g => g.GetComponentsInChildren<Renderer>()).ToArray();
                var bb = rs[0].bounds; foreach (var r in rs) bb.Encapsulate(r.bounds);
                var go = new GameObject(group.Key); go.transform.SetParent(strips);
                var c = go.AddComponent<BoxCollider>(); c.center = bb.center; c.size = bb.size;
                sb.AppendLine($"  strip {group.Key}: {bb.center:F2} {bb.size:F2}");
            }
            sb.AppendLine("wall strips: " + Status());
            File.WriteAllText("Recordings/LevelPolish_2026-10-20/nav_experiment2.txt", sb.ToString());
        }

        static string Status()
        {
            Physics.SyncTransforms();
            var data = BotNavigationWorld.BuildCollisionData();
            var reg = NavMesh.AddNavMeshData(data);
            try
            {
                var mansion = GameObject.Find(ExpansionMansion.RootName).transform;
                var match = Object.FindFirstObjectByType<MatchStateNetwork>();
                NavMesh.SamplePosition(match.hunterSpawnPoints[0].position, out var s, .8f, NavMesh.AllAreas);
                string one(Vector3 local)
                {
                    NavMesh.SamplePosition(mansion.TransformPoint(local + new Vector3(0, .05f, 0)), out var t, .8f, NavMesh.AllAreas);
                    var path = new NavMeshPath(); NavMesh.CalculatePath(s.position, t.position, NavMesh.AllAreas, path);
                    return path.status.ToString();
                }
                return $"bath {one(new Vector3(-46, 1.4f, 26))}, bedroom {one(new Vector3(-44, 1.4f, 12))}, lower {one(new Vector3(-42, -10.2f, 28))}, landing {one(new Vector3(-30.5f, -6.2f, 24f))}";
            }
            finally { reg.Remove(); Object.DestroyImmediate(data); }
        }

        static void Probe(string label, Vector3 mansionLocal)
        {
            EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var sb = new StringBuilder();
            var data = BotNavigationWorld.BuildCollisionData();
            var reg = NavMesh.AddNavMeshData(data);
            try
            {
                var mansion = GameObject.Find(ExpansionMansion.RootName).transform;
                var target = mansion.TransformPoint(mansionLocal + new Vector3(0, .05f, 0));
                var match = Object.FindFirstObjectByType<MatchStateNetwork>();
                NavMesh.SamplePosition(match.hunterSpawnPoints[0].position, out var s, .8f, NavMesh.AllAreas);
                sb.AppendLine($"{label}: target {target:F2}");
                bool sampled = NavMesh.SamplePosition(target, out var t, .8f, NavMesh.AllAreas);
                sb.AppendLine($"  sample within .8: {sampled} at {t.position:F2}");
                if (NavMesh.SamplePosition(target, out var t3, 3f, NavMesh.AllAreas)) sb.AppendLine($"  sample within 3: {t3.position:F2}");
                var path = new NavMeshPath();
                var goal = sampled ? t.position : t3.position;
                NavMesh.CalculatePath(s.position, goal, NavMesh.AllAreas, path);
                sb.AppendLine($"  path status {path.status}, corners {path.corners.Length}");
                foreach (var c in path.corners.Skip(System.Math.Max(0, path.corners.Length - 6))) sb.AppendLine($"    corner {c:F2}");
                // Reverse: how far can we get from the bath outward?
                var back = new NavMeshPath();
                NavMesh.CalculatePath(goal, s.position, NavMesh.AllAreas, back);
                sb.AppendLine($"  reverse status {back.status}, corners {back.corners.Length}");
                foreach (var c in back.corners.Skip(System.Math.Max(0, back.corners.Length - 4))) sb.AppendLine($"    reverse corner {c:F2}");
                foreach (var (name, p) in new[] { ("target", goal), ("path end", path.corners.LastOrDefault()), ("reverse end", back.corners.LastOrDefault()) })
                {
                    sb.AppendLine($"  colliders within 1.5 m of {name} {p:F2}:");
                    foreach (var c in Physics.OverlapSphere(p + Vector3.up * .9f, 1.5f, ~0, QueryTriggerInteraction.Ignore).OrderBy(c => c.name))
                        sb.AppendLine($"    {Path(c.transform)} | {c.GetType().Name} | {c.bounds.center:F2} {c.bounds.size:F2}");
                }
                sb.AppendLine("  doors within 8 m of the target:");
                foreach (var d in Object.FindObjectsByType<ProjectHollywood.Interaction.DoorInteractable>(FindObjectsSortMode.None)
                             .Where(d => Vector3.Distance(d.transform.position, goal) < 8))
                    sb.AppendLine($"    {Path(d.transform)} at {d.transform.position:F2} hinge {(d.hingePivot ? d.hingePivot.name : "-")}");
            }
            finally { reg.Remove(); Object.DestroyImmediate(data); }
            File.WriteAllText(Out, sb.ToString());
        }

        static string Path(Transform t)
        {
            var s = t.name;
            for (var p = t.parent; p && p.parent; p = p.parent) s = p.name + "/" + s;
            return s.Length > 150 ? "…" + s.Substring(s.Length - 150) : s;
        }
    }
}
#endif
