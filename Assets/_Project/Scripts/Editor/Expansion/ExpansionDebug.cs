#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Interaction;
using ProjectHollywood.Player;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Editor.Expansion
{
    // Diagnostic probes used while tuning the integration (not part of the build).
    public static class ExpansionDebug
    {
        // Navigation mesh coloured by connectivity to hunter spawn 1 (green) vs cut off (red), drawn over plan slices.
        public static void NavConnectivity()
        {
            EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var data = BotNavigationWorld.BuildCollisionData(); var reg = NavMesh.AddNavMeshData(data);
            GameObject overlay = null;
            try
            {
                var tri = NavMesh.CalculateTriangulation();
                var key = new System.Collections.Generic.Dictionary<Vector3Int, int>();
                int Id(Vector3 v) { var k = new Vector3Int(Mathf.RoundToInt(v.x * 50), Mathf.RoundToInt(v.y * 20), Mathf.RoundToInt(v.z * 50)); if (!key.TryGetValue(k, out int id)) { id = key.Count; key[k] = id; } return id; }
                int n = tri.indices.Length / 3; var vid = new int[tri.indices.Length];
                for (int i = 0; i < vid.Length; i++) vid[i] = Id(tri.vertices[tri.indices[i]]);
                var byVertex = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<int>>();
                for (int t = 0; t < n; t++) for (int k = 0; k < 3; k++) { if (!byVertex.TryGetValue(vid[t * 3 + k], out var l)) byVertex[vid[t * 3 + k]] = l = new System.Collections.Generic.List<int>(); l.Add(t); }
                var match = Object.FindFirstObjectByType<ProjectHollywood.Networking.MatchStateNetwork>();
                NavMesh.SamplePosition(match.hunterSpawnPoints[0].position, out var s, 1, NavMesh.AllAreas);
                int start = 0; float best = float.MaxValue;
                for (int t = 0; t < n; t++) { var c = (tri.vertices[tri.indices[t * 3]] + tri.vertices[tri.indices[t * 3 + 1]] + tri.vertices[tri.indices[t * 3 + 2]]) / 3; float d = (c - s.position).sqrMagnitude; if (d < best) { best = d; start = t; } }
                var reached = new bool[n]; var queue = new System.Collections.Generic.Queue<int>(); queue.Enqueue(start); reached[start] = true;
                while (queue.Count > 0) { int t = queue.Dequeue(); for (int k = 0; k < 3; k++) foreach (var o in byVertex[vid[t * 3 + k]]) if (!reached[o]) { reached[o] = true; queue.Enqueue(o); } }
                var green = new System.Collections.Generic.List<int>(); var red = new System.Collections.Generic.List<int>();
                for (int t = 0; t < n; t++) (reached[t] ? green : red).AddRange(new[] { tri.indices[t * 3], tri.indices[t * 3 + 1], tri.indices[t * 3 + 2] });
                var verts = tri.vertices.Select(v => v + Vector3.up * .06f).ToArray();
                var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, vertices = verts, subMeshCount = 2 };
                mesh.SetTriangles(green, 0); mesh.SetTriangles(red, 1); mesh.RecalculateNormals();
                overlay = new GameObject("Nav overlay"); overlay.AddComponent<MeshFilter>().sharedMesh = mesh;
                var unlit = Shader.Find("Universal Render Pipeline/Unlit");
                var g = new Material(unlit); g.color = new Color(.1f, .9f, .2f); var r = new Material(unlit); r.color = new Color(1f, .1f, .1f);
                overlay.AddComponent<MeshRenderer>().sharedMaterials = new[] { g, r };
                File.WriteAllText(ExpansionBuilder.Report + "/nav_connectivity.txt", $"triangles {n}, reachable {reached.Count(x => x)}, cut off {reached.Count(x => !x)}");
                ExpansionCapture.Plan("nav_arcade_zoom.png", new Vector2(-33, 69), new Vector2(5, 93), 2.3f, -.4f, 30, true, 1);
                ExpansionCapture.Plan("nav_lower_zoom.png", new Vector2(-2, 70), new Vector2(22, 94), -2.5f, -7.5f, 30, true, 1);
                ExpansionCapture.Plan("nav_mansion_ground.png", new Vector2(-36, 52), new Vector2(42, 134), 3.4f, -.6f, 12, true, 5);
                ExpansionCapture.Plan("nav_mansion_upper.png", new Vector2(-36, 52), new Vector2(42, 134), 8.4f, 4.6f, 12, true, 5);
                ExpansionCapture.Plan("nav_mansion_lower.png", new Vector2(-36, 52), new Vector2(42, 134), -2.0f, -8f, 12, true, 5);
                ExpansionCapture.Plan("nav_commercial.png", new Vector2(44, -60), new Vector2(112, 44), 2.6f, -1f, 10, true, 5);
                ExpansionCapture.Plan("nav_overview.png", new Vector2(-80, -80), new Vector2(116, 150), 7f, -1f, 5, true, 10);
            }
            finally { if (overlay) Object.DestroyImmediate(overlay); reg.Remove(); Object.DestroyImmediate(data); }
        }

        public static void ArcadeProbe()
        {
            EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var sb = new StringBuilder();
            var m = GameObject.Find(ExpansionMansion.RootName).transform;
            var door = m.GetComponentsInChildren<Transform>(true).First(t => t.name.Contains("SM_FrontDoor") && t.GetComponent<MeshFilter>());
            var c = door.GetComponent<Renderer>().bounds.center;
            sb.AppendLine("front door " + c.ToString("F2") + " rot " + door.eulerAngles);
            foreach (var dz in new[] { -1.2f, -.6f, 0f, .4f, .8f, 1.2f, 1.8f })
            {
                var p = c + new Vector3(0, -.3f, dz);
                var hits = Physics.OverlapCapsule(p + Vector3.up * -.4f, p + Vector3.up * .6f, .38f, ~0, QueryTriggerInteraction.Ignore);
                sb.AppendLine($"  dz {dz}: {string.Join(", ", hits.Select(h => h.name + " " + h.bounds.ToString("F1")))}");
            }
            var leafCol = door.GetComponent<Collider>(); leafCol.enabled = false;
            foreach (var y in new[] { .25f, .35f, .5f })
                foreach (var sign in new[] { 1f, -1f })
                {
                    var start = new Vector3(c.x, y, c.z - sign * 1.3f);
                    var hitsAll = Physics.CapsuleCastAll(start + Vector3.up * .38f, start + Vector3.up * 1.42f, .37f, new Vector3(0, 0, sign), 2.6f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance).Take(4);
                    sb.AppendLine($"  capsule from y {y} dir {sign}: {string.Join(" | ", hitsAll.Select(h => h.collider.name + " d=" + h.distance.ToString("F2") + " p=" + h.point.ToString("F2") + " n=" + h.normal.ToString("F2")))}");
                }
            var cc = ExpansionKit.SweepCapsule();
            float floorY = ExpansionBuilder.FloorBelow(c + new Vector3(0, .2f, -.7f)).y;
            foreach (var sign in new[] { 1f, -1f })
            {
                var mid = new Vector3(c.x, floorY + .06f, c.z); var dir = new Vector3(0, 0, sign);
                float travel = ExpansionKit.Sweep(cc, mid, dir);
                var p = cc.transform.position;
                var touching = Physics.OverlapCapsule(p + Vector3.up * .38f, p + Vector3.up * 1.42f, .5f, ~0, QueryTriggerInteraction.Ignore).Where(h => h != cc).Select(h => h.name + " " + h.bounds.ToString("F2"));
                sb.AppendLine($"  CC sweep dir {sign}: travel {travel:F2} end {p:F2} touching [{string.Join(" | ", touching)}]");
            }
            Object.DestroyImmediate(cc.gameObject);
            leafCol.enabled = true;
            // Arcade room openings: scan its walls for gaps at chest height along the perimeter of the red block.
            foreach (var z in new[] { 72.4f, 73.4f, 88.6f, 89.6f })
            {
                var row = new StringBuilder();
                for (float x = -31.5f; x <= 2.5f; x += .5f) row.Append(Physics.CheckSphere(new Vector3(x, 1.4f, z), .2f, ~0, QueryTriggerInteraction.Ignore) ? '#' : '.');
                sb.AppendLine($"  z {z}: x -31.5..2.5 {row}");
            }
            foreach (var x in new[] { -31.2f, -30.2f, 1.6f, 2.6f, -8.0f, -7.0f })
            {
                var row = new StringBuilder();
                for (float z = 71f; z <= 90f; z += .5f) row.Append(Physics.CheckSphere(new Vector3(x, 1.4f, z), .2f, ~0, QueryTriggerInteraction.Ignore) ? '#' : '.');
                sb.AppendLine($"  x {x}: z 71..90 {row}");
            }
            File.WriteAllText(ExpansionBuilder.Report + "/arcade_probe.txt", sb.ToString());
        }

        public static void StairProbe()
        {
            EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var sb = new StringBuilder();
            foreach (var x in new[] { 10.2f, 10.9f, 11.6f })
                for (float z = 84; z >= 74; z -= .2f)
                {
                    var hits = Physics.RaycastAll(new Vector3(x, -1.2f, z), Vector3.down, 6, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance).Take(3);
                    sb.AppendLine($"x {x:F1} z {z:F1}: {string.Join(" | ", hits.Select(h => h.collider.name.Replace("StaticMeshComponent0_", "") + " y=" + h.point.y.ToString("F2") + " n=" + h.normal.y.ToString("F2")))}");
                }
            File.WriteAllText(ExpansionBuilder.Report + "/stair_probe.txt", sb.ToString());
        }

        public static void Probe()
        {
            EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var data = BotNavigationWorld.BuildCollisionData(); var reg = NavMesh.AddNavMeshData(data);
            var sb = new StringBuilder();
            var mansion = GameObject.Find(ExpansionMansion.RootName).transform;
            try
            {
                // Walk from the forecourt into the foyer through the front door.
                var door = mansion.GetComponentsInChildren<DoorInteractable>().First(d => d.name.Contains("3590"));
                var c = door.blockingCollider.bounds.center; var n = Vector3.Cross(Vector3.up, (c - door.hingePivot.position).normalized).normalized;
                sb.AppendLine($"front door centre {c:F2} normal {n:F2} open {door.openAngleYaw}");
                var forecourt = c + n * -4; if (!NavMesh.SamplePosition(forecourt, out var f, 2, NavMesh.AllAreas)) { forecourt = c + n * 4; NavMesh.SamplePosition(forecourt, out f, 2, NavMesh.AllAreas); }
                sb.AppendLine($"outside sample {f.position:F2}");
                for (float t = -5; t <= 8; t += .5f)
                {
                    var p = c + (f.position - c).normalized * -t; p.y = c.y;
                    bool s = NavMesh.SamplePosition(p, out var h, .6f, NavMesh.AllAreas);
                    var path = new NavMeshPath(); bool reach = s && NavMesh.CalculatePath(f.position, h.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
                    var floor = Physics.RaycastAll(p + Vector3.up * 1.5f, Vector3.down, 4, ~0, QueryTriggerInteraction.Ignore).OrderBy(x => x.distance).Select(x => x.collider.name + "@" + x.point.y.ToString("F2")).Take(2);
                    sb.AppendLine($"  t={t:F1} p={p:F1} nav={(s ? h.position.ToString("F2") : "-")} reach={reach} floor=[{string.Join(", ", floor)}]");
                }
                foreach (var hit in Physics.OverlapBox(c + Vector3.up * .3f, new Vector3(1.4f, .9f, 1.4f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                    sb.AppendLine("  doorway collider " + hit.name + " " + hit.bounds.ToString("F2"));
                // Every mansion door: what lies behind the doorway at chest height, both directions.
                foreach (var d in mansion.GetComponentsInChildren<DoorInteractable>())
                {
                    var cc = d.blockingCollider.bounds.center; var nn = Vector3.Cross(Vector3.up, (cc - d.hingePivot.position).normalized).normalized;
                    string Ray(Vector3 dir) { var hs = Physics.RaycastAll(cc, dir, 6, ~0, QueryTriggerInteraction.Ignore).Where(x => x.collider != d.blockingCollider).OrderBy(x => x.distance).Take(2); return string.Join(", ", hs.Select(x => x.collider.name + "@" + x.distance.ToString("F2"))); }
                    sb.AppendLine($"DOOR {d.name} centre {cc:F1} front [{Ray(nn)}] back [{Ray(-nn)}] size {d.blockingCollider.bounds.size:F2}");
                }
                // Restaurant outside loop corners.
                foreach (var (a, b) in new[] { (new Vector3(59.5f, .1f, 22), new Vector3(70, .1f, 12)), (new Vector3(70, .1f, 12), new Vector3(83, .1f, 20)) })
                {
                    NavMesh.SamplePosition(a, out var ha, 1, NavMesh.AllAreas); NavMesh.SamplePosition(b, out var hb, 1, NavMesh.AllAreas);
                    var path = new NavMeshPath(); NavMesh.CalculatePath(ha.position, hb.position, NavMesh.AllAreas, path);
                    sb.AppendLine($"path {a}->{b} {path.status}: {string.Join(" ", path.corners.Select(x => x.ToString("F1")))}");
                }
            }
            finally { reg.Remove(); Object.DestroyImmediate(data); }
            File.WriteAllText(ExpansionBuilder.Report + "/debug_probe.txt", sb.ToString());
        }
    }
}
#endif
