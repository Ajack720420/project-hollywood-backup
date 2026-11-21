#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.MapSafety
{
    public enum SafetyIssueSeverity { Warning, Error }

    public enum SafetyIssueKind
    {
        FallThroughHole,
        EdgeDropOut,
        BrokenMeshCollider,
        OneWayNavTrap,
        StuckPocket,
        InteractableTrap,
        DoorTrap
    }

    [Serializable]
    public sealed class SafetyFinding
    {
        public SafetyIssueSeverity severity;
        public SafetyIssueKind kind;
        public string scene;
        public Vector3 position;
        public Vector3 endPosition;
        public string objectPath;
        public string message;
    }

    [Serializable]
    public sealed class MapSafetyReport
    {
        public string sceneName;
        public string scenePath;
        public long elapsedMs;
        public int navTriangles;
        public int navComponents;
        public int floorSamplesChecked;
        public int boundaryEdgesChecked;
        public int interactablesChecked;
        public int doorsChecked;
        public Vector3 hubPosition;
        public Bounds mapBounds;
        public List<SafetyFinding> findings = new List<SafetyFinding>();

        public int ErrorCount => findings.Count(f => f.severity == SafetyIssueSeverity.Error);
        public int WarningCount => findings.Count(f => f.severity == SafetyIssueSeverity.Warning);
        public bool Passed => ErrorCount == 0;
    }

    /// <summary>
    /// Systematic EditMode audit for player fall-through holes and areas where a player can get stuck.
    /// Exercises real scene colliders with a player-sized CharacterController (matching NetworkPlayer.prefab)
    /// alongside NavMesh topology and interactable/spawn exit checks.
    /// </summary>
    public static class MapSafetyAudit
    {
        public const float PlayerRadius = 0.38f;
        public const float PlayerHeight = 1.80f;
        public const float CrouchHeight = 1.15f;
        public const float StepOffset = 0.40f;
        public const float SlopeLimit = 48.0f;
        public const float SkinWidth = 0.08f;
        public const float JumpHeight = 1.25f;
        public const float Gravity = -22.0f;
        public const string ReportDir = "Recordings/MapSafetyAudit";

        public static readonly string[] PlayableScenes =
        {
            "Assets/_Project/Scenes/FreakwoodHills.unity",
            "Assets/_Project/Scenes/DetroitNeighborhood.unity",
            "Assets/_Project/Scenes/WhiteParty.unity",
            "Assets/_Project/Scenes/CristalLake.unity"
        };

        public static MapSafetyReport LastReport { get; private set; }

        [MenuItem("ProjectHollywood/Map Safety/Audit Current Scene")]
        public static void MenuAuditCurrentScene()
        {
            var report = AuditCurrentOpenScene(writeArtifacts: true);
            Debug.Log($"[MapSafety] {report.sceneName}: {report.ErrorCount} errors, {report.WarningCount} warnings ({report.elapsedMs} ms). Report: {ReportDir}/{report.sceneName}_audit.txt");
        }

        [MenuItem("ProjectHollywood/Map Safety/Audit All Playable Maps")]
        public static void MenuAuditAllPlayableMaps()
        {
            var reports = AuditAllPlayableMaps(writeArtifacts: true);
            int totalErrors = reports.Sum(r => r.ErrorCount);
            Debug.Log($"[MapSafety] All playable maps finished: {totalErrors} total errors across {reports.Count} maps.");
        }

        public static void RunBatchAll()
        {
            var reports = AuditAllPlayableMaps(writeArtifacts: true);
            int totalErrors = reports.Sum(r => r.ErrorCount);
            if (totalErrors > 0)
                throw new InvalidOperationException($"Map safety audit failed with {totalErrors} errors across playable maps.");
        }

        public static List<MapSafetyReport> AuditAllPlayableMaps(bool writeArtifacts = true)
        {
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var reports = new List<MapSafetyReport>();
            try
            {
                foreach (string scenePath in PlayableScenes)
                    reports.Add(AuditScene(scenePath, writeArtifacts));
            }
            finally
            {
                if (setup != null && setup.Length > 0 && setup.Any(s => s.isLoaded))
                    EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
            return reports;
        }

        public static MapSafetyReport AuditScene(string scenePath, bool writeArtifacts = true)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
                throw new InvalidOperationException("Could not open scene: " + scenePath);
            return AuditCurrentOpenScene(writeArtifacts);
        }

        /// <summary>
        /// Audits whichever scene is currently open. Safe to call on temporary test scenes without saving.
        /// </summary>
        public static MapSafetyReport AuditCurrentOpenScene(bool writeArtifacts = true)
        {
            var watch = Stopwatch.StartNew();
            var scene = SceneManager.GetActiveScene();
            MapLandmarks.ActiveScene = scene.name;
            Physics.SyncTransforms();

            var report = new MapSafetyReport
            {
                sceneName = string.IsNullOrEmpty(scene.name) ? "UnsavedScene" : scene.name,
                scenePath = scene.path
            };

            foreach (var w in Object.FindObjectsByType<SwimWater>(FindObjectsSortMode.None))
                w.Refresh();

            CheckBrokenMeshColliders(report);

            // Ensure no stale NavMeshData from a previous scene or BotNavigationWorld singleton leaks into this audit.
            foreach (var staleNav in Object.FindObjectsByType<BotNavigationWorld>(FindObjectsSortMode.None))
                Object.DestroyImmediate(staleNav.gameObject);
            NavMesh.RemoveAllNavMeshData();

            // Disable door leaves during NavMesh build and walkable traversal audit (matches BotNavigationWorld).
            var disabledDoorColliders = DisableDoorLeafColliders();
            Physics.SyncTransforms();

            NavMeshData navData = null;
            NavMeshDataInstance navReg = default;
            CharacterController cc = null;

            try
            {
                navData = BotNavigationWorld.BuildCollisionData();
                if (navData == null)
                {
                    AddFinding(report, SafetyIssueSeverity.Error, SafetyIssueKind.FallThroughHole, Vector3.zero, Vector3.zero, "",
                        "BotNavigationWorld.BuildCollisionData returned null (no navigable colliders in scene).");
                    return report;
                }

                navReg = NavMesh.AddNavMeshData(navData);
                var tri = NavMesh.CalculateTriangulation();
                report.navTriangles = tri.indices.Length / 3;
                if (report.navTriangles == 0)
                {
                    AddFinding(report, SafetyIssueSeverity.Error, SafetyIssueKind.FallThroughHole, Vector3.zero, Vector3.zero, "",
                        "NavMesh triangulation has 0 triangles.");
                    return report;
                }

                report.mapBounds = ComputeBounds(tri.vertices);
                Vector3 hub = ResolveHubPosition(tri, report.mapBounds);
                report.hubPosition = hub;

                cc = CreatePlayerController();

                var components = BuildNavComponents(tri, out int[] triToComp);
                report.navComponents = components.Count;
                int mainComp = FindMainComponent(components, triToComp, hub);

                // 1. Check NavMesh floor integrity (no floor holes or missing colliders beneath walkable NavMesh).
                AuditNavMeshFloors(tri, triToComp, mainComp, components, hub, cc, report);

                // 2. Check disconnected / one-way NavMesh components.
                AuditNavComponents(components, mainComp, hub, cc, report);

                // 3. Probe every NavMesh boundary edge by walking a real CharacterController across it.
                AuditBoundaryWalkOffs(tri, triToComp, mainComp, hub, cc, report);

                // 4. Audit spawns, hiding spots, seats, vaults, escape windows, and landmarks.
                AuditSpawnsAndInteractables(hub, cc, report);

                if (writeArtifacts)
                    WriteArtifacts(report, tri);
            }
            finally
            {
                if (cc != null) Object.DestroyImmediate(cc.gameObject);
                if (navReg.valid) navReg.Remove();
                if (navData != null) Object.DestroyImmediate(navData);
                NavMesh.RemoveAllNavMeshData();
                RestoreColliders(disabledDoorColliders);
                Physics.SyncTransforms();
            }

            // 5. Audit door traversal and open-leaf pinch traps with door colliders restored.
            AuditDoors(report);

            watch.Stop();
            report.elapsedMs = watch.ElapsedMilliseconds;
            LastReport = report;

            if (writeArtifacts)
                WriteTextReport(report);

            return report;
        }

        private static bool CalculateStitchedPath(Vector3 from, Vector3 requested, NavMeshPath path)
        {
            if (!NavMesh.SamplePosition(from, out var start, 0.85f, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(requested, out var end, 0.95f, NavMesh.AllAreas) ||
                Mathf.Abs(start.position.y - from.y) > 0.75f ||
                Mathf.Abs(end.position.y - requested.y) > 0.75f)
                return false;

            if (!NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path) || path.corners.Length == 0)
                return false;
            if (path.status == NavMeshPathStatus.PathComplete) return true;
            if (path.status != NavMeshPathStatus.PathPartial) return false;

            var corners = new List<Vector3>(path.corners);
            var leg = new NavMeshPath();
            for (int i = 0; i < 4; i++)
            {
                var reached = corners[corners.Count - 1];
                if (!NavMesh.CalculatePath(reached, end.position, NavMesh.AllAreas, leg) || leg.corners.Length < 2) return false;
                var part = leg.corners;
                if ((part[part.Length - 1] - reached).sqrMagnitude < 0.01f) return false;
                for (int c = 1; c < part.Length; c++) corners.Add(part[c]);
                if (leg.status == NavMeshPathStatus.PathComplete) return true;
            }
            return false;
        }

        private static void CheckBrokenMeshColliders(MapSafetyReport report)
        {
            foreach (var mc in Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None))
            {
                if (!mc.enabled || mc.isTrigger || !mc.gameObject.activeInHierarchy) continue;
                if (mc.sharedMesh == null)
                {
                    AddFinding(report, SafetyIssueSeverity.Error, SafetyIssueKind.BrokenMeshCollider,
                        mc.transform.position, Vector3.zero, TransformPath(mc.transform),
                        $"Enabled non-trigger MeshCollider '{mc.name}' has null sharedMesh (player can fall through).");
                }
            }
        }

        private static Vector3 ResolveHubPosition(NavMeshTriangulation tri, Bounds bounds)
        {
            var match = Object.FindFirstObjectByType<MatchStateNetwork>();
            if (match != null)
            {
                foreach (var t in (match.hunterSpawnPoints ?? Array.Empty<Transform>()).Concat(match.survivorSpawnPoints ?? Array.Empty<Transform>()))
                {
                    if (t != null && NavMesh.SamplePosition(t.position, out var hit, 1.5f, NavMesh.AllAreas))
                        return hit.position;
                }
            }
            if (NavMesh.SamplePosition(bounds.center, out var centerHit, 10f, NavMesh.AllAreas))
                return centerHit.position;
            return tri.vertices[0];
        }

        private static void AuditNavMeshFloors(NavMeshTriangulation tri, int[] triToComp, int mainComp, List<NavComponent> components, Vector3 hub, CharacterController cc, MapSafetyReport report)
        {
            var reachableComps = new HashSet<int> { mainComp };
            var path = new NavMeshPath();
            for (int i = 0; i < components.Count; i++)
            {
                if (i != mainComp && (CalculateStitchedPath(hub, components[i].samplePoint, path) || CanDropIntoFromNearbyNav(components[i].samplePoint, hub)))
                    reachableComps.Add(i);
            }

            var seenCells = new HashSet<(int x, int y, int z)>();
            var checkedPoints = new List<Vector3>();

            for (int t = 0; t < tri.indices.Length; t += 3)
            {
                if (!reachableComps.Contains(triToComp[t / 3])) continue;
                Vector3 a = tri.vertices[tri.indices[t]];
                Vector3 b = tri.vertices[tri.indices[t + 1]];
                Vector3 c = tri.vertices[tri.indices[t + 2]];

                // Subdivide large triangles so every ~0.75m floor patch is sampled.
                float maxEdge = Mathf.Max(Vector3.Distance(a, b), Mathf.Max(Vector3.Distance(b, c), Vector3.Distance(c, a)));
                int steps = Mathf.Clamp(Mathf.CeilToInt(maxEdge / 0.75f), 1, 16);

                for (int i = 0; i <= steps; i++)
                {
                    for (int j = 0; j <= steps - i; j++)
                    {
                        float u = steps == 0 ? 1f / 3f : i / (float)steps;
                        float v = steps == 0 ? 1f / 3f : j / (float)steps;
                        float w = 1f - u - v;
                        // Pull slightly inward from vertices/edges toward centroid to avoid false hits on wall edges.
                        Vector3 p = (a * u + b * v + c * w) * 0.9f + ((a + b + c) / 3f) * 0.1f;

                        var key = (Mathf.RoundToInt(p.x * 2f), Mathf.RoundToInt(p.y * 2f), Mathf.RoundToInt(p.z * 2f));
                        if (!seenCells.Add(key)) continue;

                        checkedPoints.Add(p);
                        report.floorSamplesChecked++;

                        if (!HasSolidFloorNear(p, 1.35f, out _, maxUp: 1.15f))
                        {
                            // Confirm with real CharacterController drop.
                            if (SimulateDropFallsThrough(cc, p + Vector3.up * 0.15f, p.y - 1.5f))
                            {
                                AddFinding(report, SafetyIssueSeverity.Error, SafetyIssueKind.FallThroughHole,
                                    p, p + Vector3.down * 2f, "",
                                    $"NavMesh walkable point at {p:F2} has no solid floor collider underneath (CharacterController falls through).");
                            }
                        }
                    }
                }
            }
        }

        private sealed class NavComponent
        {
            public int id;
            public float area;
            public Vector3 samplePoint;
            public Bounds bounds;
            public readonly List<int> triangles = new List<int>();
        }

        private static List<NavComponent> BuildNavComponents(NavMeshTriangulation tri, out int[] triToComp)
        {
            int triCount = tri.indices.Length / 3;
            triToComp = new int[triCount];
            for (int i = 0; i < triCount; i++) triToComp[i] = -1;

            // Map quantized vertex -> list of incident triangles (merges across navmesh tile seams).
            var vertToTris = new Dictionary<(int, int, int), List<int>>(tri.vertices.Length);
            var qVerts = new (int, int, int)[tri.vertices.Length];
            for (int i = 0; i < tri.vertices.Length; i++)
            {
                Vector3 v = tri.vertices[i];
                var q = (Mathf.RoundToInt(v.x * 40f), Mathf.RoundToInt(v.y * 20f), Mathf.RoundToInt(v.z * 40f));
                qVerts[i] = q;
                if (!vertToTris.TryGetValue(q, out var list))
                {
                    list = new List<int>(6);
                    vertToTris[q] = list;
                }
            }
            for (int t = 0; t < triCount; t++)
            {
                for (int k = 0; k < 3; k++)
                {
                    var list = vertToTris[qVerts[tri.indices[t * 3 + k]]];
                    if (list.Count == 0 || list[list.Count - 1] != t) list.Add(t);
                }
            }

            var components = new List<NavComponent>();
            var queue = new Queue<int>();

            for (int t = 0; t < triCount; t++)
            {
                if (triToComp[t] >= 0) continue;
                int compId = components.Count;
                var comp = new NavComponent { id = compId };
                float bestTriArea = -1f;
                bool firstBound = true;

                triToComp[t] = compId;
                queue.Enqueue(t);

                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    comp.triangles.Add(cur);

                    Vector3 a = tri.vertices[tri.indices[cur * 3]];
                    Vector3 b = tri.vertices[tri.indices[cur * 3 + 1]];
                    Vector3 c = tri.vertices[tri.indices[cur * 3 + 2]];
                    float triArea = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                    comp.area += triArea;

                    Vector3 centroid = (a + b + c) / 3f;
                    if (triArea > bestTriArea)
                    {
                        bestTriArea = triArea;
                        comp.samplePoint = centroid;
                    }
                    if (firstBound) { comp.bounds = new Bounds(centroid, Vector3.zero); firstBound = false; }
                    comp.bounds.Encapsulate(a); comp.bounds.Encapsulate(b); comp.bounds.Encapsulate(c);

                    for (int k = 0; k < 3; k++)
                    {
                        var neighbors = vertToTris[qVerts[tri.indices[cur * 3 + k]]];
                        for (int n = 0; n < neighbors.Count; n++)
                        {
                            int nb = neighbors[n];
                            if (triToComp[nb] < 0)
                            {
                                triToComp[nb] = compId;
                                queue.Enqueue(nb);
                            }
                        }
                    }
                }
                components.Add(comp);
            }

            return components;
        }

        private static int FindMainComponent(List<NavComponent> components, int[] triToComp, Vector3 hub)
        {
            // Prefer the component directly reachable from hub; otherwise the largest component.
            if (NavMesh.SamplePosition(hub, out var hit, 2.0f, NavMesh.AllAreas))
            {
                var path = new NavMeshPath();
                int bestId = -1;
                float bestArea = -1f;
                for (int i = 0; i < components.Count; i++)
                {
                    if (CalculateStitchedPath(hit.position, components[i].samplePoint, path) && components[i].area > bestArea)
                    { bestArea = components[i].area; bestId = i; }
                }
                if (bestId >= 0) return bestId;
                for (int i = 0; i < components.Count; i++)
                {
                    if (Vector3.Distance(components[i].samplePoint, hit.position) < 2f && components[i].area > bestArea)
                    { bestArea = components[i].area; bestId = i; }
                }
                if (bestId >= 0) return bestId;
            }
            return components.OrderByDescending(c => c.area).First().id;
        }

        private static void AuditNavComponents(List<NavComponent> components, int mainComp, Vector3 hub, CharacterController cc, MapSafetyReport report)
        {
            var path = new NavMeshPath();
            foreach (var comp in components)
            {
                if (comp.id == mainComp || comp.area < 0.15f) continue;

                bool toComp = CalculateStitchedPath(hub, comp.samplePoint, path);
                bool toHub = CalculateStitchedPath(comp.samplePoint, hub, path);

                if (toComp && toHub) continue;

                if (toComp && !toHub)
                {
                    // Check if the player can physically climb/jump out even though NavMesh lacks a return link.
                    if (!CanControllerEscapeToNavArea(cc, comp.samplePoint, hub, comp.bounds.max.y + 4f))
                    {
                        AddFinding(report, SafetyIssueSeverity.Error, SafetyIssueKind.OneWayNavTrap,
                            comp.samplePoint, hub, "",
                            $"One-way NavMesh pocket ({comp.area:F1} m^2) at {comp.samplePoint:F2}: reachable from hub, but no return path to hub.");
                    }
                }
                else if (!toComp && !toHub)
                {
                    // Disconnected island: only flag if a player can jump/drop into it from higher walkable ground (handled in boundary probe too),
                    // or warn if large enough to look like a missed room.
                    if (comp.area > 6f)
                    {
                        // Check if higher ground exists close enough to drop onto this island.
                        bool enterableFromAbove = Physics.CheckSphere(comp.samplePoint + Vector3.up * 0.5f, 0.3f, ~0, QueryTriggerInteraction.Ignore) == false &&
                                                  CanDropIntoFromNearbyNav(comp.samplePoint, hub);
                        if (enterableFromAbove && !CanControllerEscapeToNavArea(cc, comp.samplePoint, hub, comp.bounds.max.y + 4f))
                        {
                            AddFinding(report, SafetyIssueSeverity.Error, SafetyIssueKind.OneWayNavTrap,
                                comp.samplePoint, hub, "",
                                $"Disconnected walkable pocket ({comp.area:F1} m^2) at {comp.samplePoint:F2}: player can drop in from nearby walkable ground and get stuck.");
                        }
                    }
                }
            }
        }

        private static bool CanDropIntoFromNearbyNav(Vector3 target, Vector3 hub)
        {
            var path = new NavMeshPath();
            for (float h = 0.8f; h <= 5.5f; h += 1.2f)
            {
                for (int a = 0; a < 8; a++)
                {
                    Vector3 probe = target + Vector3.up * h + Quaternion.Euler(0, a * 45f, 0) * Vector3.forward * 1.6f;
                    if (NavMesh.SamplePosition(probe, out var hit, 1.2f, NavMesh.AllAreas) &&
                        hit.position.y > target.y + 0.5f &&
                        CalculateStitchedPath(hit.position, hub, path) &&
                        GameplayPhysics.HasLineOfSight(hit.position + Vector3.up * 0.9f, target + Vector3.up * 0.9f, null, null))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private struct BoundarySample
        {
            public Vector3 midpoint;
            public Vector3 outward;
        }

        private static void AuditBoundaryWalkOffs(NavMeshTriangulation tri, int[] triToComp, int mainComp, Vector3 hub, CharacterController cc, MapSafetyReport report)
        {
            var edgeCounts = new Dictionary<((int, int, int), (int, int, int)), (Vector3 a, Vector3 b, Vector3 opp, int triIndex, int count)>();

            int triCount = tri.indices.Length / 3;
            for (int t = 0; t < triCount; t++)
            {
                int i0 = tri.indices[t * 3], i1 = tri.indices[t * 3 + 1], i2 = tri.indices[t * 3 + 2];
                Vector3 v0 = tri.vertices[i0], v1 = tri.vertices[i1], v2 = tri.vertices[i2];
                AddEdge(v0, v1, v2, t);
                AddEdge(v1, v2, v0, t);
                AddEdge(v2, v0, v1, t);
            }

            void AddEdge(Vector3 p, Vector3 q, Vector3 opp, int tIdx)
            {
                var kp = Quantize(p);
                var kq = Quantize(q);
                if (kp == kq) return;
                var key = CompareKey(kp, kq) <= 0 ? (kp, kq) : (kq, kp);
                if (edgeCounts.TryGetValue(key, out var cur))
                    edgeCounts[key] = (cur.a, cur.b, cur.opp, cur.triIndex, cur.count + 1);
                else
                    edgeCounts[key] = (p, q, opp, tIdx, 1);
            }

            var sampledCells = new HashSet<(int, int, int)>();
            var samples = new List<BoundarySample>();

            foreach (var kv in edgeCounts)
            {
                if (kv.Value.count != 1) continue;
                // Only probe edges belonging to reachable areas (or main component) so stray unreachable roof patches aren't probed.
                Vector3 a = kv.Value.a, b = kv.Value.b, opp = kv.Value.opp;
                if (triToComp[kv.Value.triIndex] != mainComp && !IsNavConnectedTo(a, hub)) continue;

                Vector3 edge = b - a;
                float len = edge.magnitude;
                if (len < 0.12f) continue;

                Vector3 dirXZ = new Vector3(edge.x, 0f, edge.z);
                if (dirXZ.sqrMagnitude < 0.001f) continue;
                Vector3 outward = Vector3.Cross(dirXZ.normalized, Vector3.up).normalized;
                Vector3 mid = (a + b) * 0.5f;
                if (Vector3.Dot(outward, opp - mid) > 0f) outward = -outward;

                int sub = Mathf.Clamp(Mathf.CeilToInt(len / 0.7f), 1, 12);
                for (int s = 0; s < sub; s++)
                {
                    float frac = (s + 0.5f) / sub;
                    Vector3 p = Vector3.Lerp(a, b, frac);
                    var cell = (Mathf.RoundToInt(p.x * 1.4f), Mathf.RoundToInt(p.y * 1.4f), Mathf.RoundToInt(p.z * 1.4f));
                    if (!sampledCells.Add(cell)) continue;
                    samples.Add(new BoundarySample { midpoint = p, outward = outward });
                }
            }

            var reportedFallCells = new HashSet<(int, int)>();
            var reportedStuckCells = new HashSet<(int, int)>();
            var path = new NavMeshPath();

            foreach (var sample in samples)
            {
                report.boundaryEdgesChecked++;

                Vector3 start = sample.midpoint - sample.outward * 0.25f + Vector3.up * 0.08f;
                if (!GameplayPhysics.CanOccupy(start, PlayerHeight, PlayerRadius, null))
                {
                    start = sample.midpoint - sample.outward * 0.40f + Vector3.up * 0.08f;
                    if (!GameplayPhysics.CanOccupy(start, PlayerHeight, PlayerRadius, null))
                        continue;
                }

                PlaceController(cc, start);
                cc.Move(Vector3.down * 0.25f);
                Vector3 groundedStart = cc.transform.position;

                // Walk outward across the boundary edge (~1.4m).
                bool fellDeep = false;
                for (int step = 0; step < 12; step++)
                {
                    cc.Move(sample.outward * 0.12f + Vector3.down * 0.12f);
                    if (cc.transform.position.y < groundedStart.y - 6.0f)
                    {
                        fellDeep = true;
                        break;
                    }
                }

                // Settle under gravity.
                bool grounded = cc.isGrounded;
                float vy = -1.5f;
                const float gDt = 0.04f;
                for (int g = 0; g < 38 && !fellDeep; g++)
                {
                    vy += Gravity * gDt;
                    var flags = cc.Move(Vector3.up * (vy * gDt));
                    grounded = (flags & CollisionFlags.Below) != 0 || cc.isGrounded;
                    if (cc.transform.position.y < groundedStart.y - 8.0f)
                    {
                        fellDeep = true;
                        break;
                    }
                    if (grounded && g >= 2) break;
                }

                Vector3 endPos = cc.transform.position;
                float flatMoved = Vector2.Distance(new Vector2(groundedStart.x, groundedStart.z), new Vector2(endPos.x, endPos.z));

                // If blocked immediately at the wall/fence (< 0.30m flat travel and no drop), edge is safely walled off.
                if (!fellDeep && flatMoved < 0.30f && Mathf.Abs(endPos.y - groundedStart.y) < 0.45f)
                    continue;

                // Did the player fall through the level / into the void?
                bool floorBelow = HasSolidFloorNear(endPos, 1.25f, out _);
                if (fellDeep || (!grounded && !floorBelow))
                {
                    // Check whether they simply dropped onto a valid lower floor connected to the hub (e.g. a balcony/stairwell).
                    bool landedValid = !fellDeep && floorBelow &&
                                       NavMesh.SamplePosition(endPos, out var navHit, 0.85f, NavMesh.AllAreas) &&
                                       Mathf.Abs(navHit.position.y - endPos.y) < 0.65f &&
                                       CalculateStitchedPath(navHit.position, hub, path);

                    if (!landedValid)
                    {
                        // Confirm falling further with continued gravity if not already deep.
                        bool reallyVoid = fellDeep;
                        if (!reallyVoid)
                        {
                            for (int k = 0; k < 25; k++)
                            {
                                var kFlags = cc.Move(Vector3.down * 0.45f);
                                if ((kFlags & CollisionFlags.Below) != 0 || cc.isGrounded) break;
                                if (cc.transform.position.y < groundedStart.y - 6f) break;
                            }
                            endPos = cc.transform.position;
                            reallyVoid = cc.transform.position.y < groundedStart.y - 6f ||
                                         (!cc.isGrounded && !HasSolidFloorNear(cc.transform.position, 1.25f, out _));
                        }
                        if (reallyVoid)
                        {
                            var fKey = (Mathf.RoundToInt(sample.midpoint.x * 0.5f), Mathf.RoundToInt(sample.midpoint.z * 0.5f));
                            if (reportedFallCells.Add(fKey))
                            {
                                string visualHint = FindVisualRendererUnder(endPos);
                                AddFinding(report, SafetyIssueSeverity.Error, SafetyIssueKind.EdgeDropOut,
                                    sample.midpoint, endPos, visualHint,
                                    $"Player walking across edge at {sample.midpoint:F2} falls out/through level to {endPos:F2}." +
                                    (string.IsNullOrEmpty(visualHint) ? "" : $" Visual mesh nearby without floor collision: {visualHint}"));
                            }
                            continue;
                        }
                    }
                }

                // Player stayed on solid geometry after crossing the boundary edge. Check if they can get back!
                if (NavMesh.SamplePosition(endPos, out var endNav, 0.75f, NavMesh.AllAreas) &&
                    Mathf.Abs(endNav.position.y - endPos.y) < 0.6f &&
                    CalculateStitchedPath(endNav.position, hub, path))
                {
                    continue; // Walked onto valid connected NavMesh.
                }

                // Not on connected NavMesh! Can a real player walk or jump back onto groundedStart / connected NavMesh?
                if (!CanReturnByWalkingOrJumping(cc, endPos, groundedStart, hub))
                {
                    var sKey = (Mathf.RoundToInt(endPos.x * 0.5f), Mathf.RoundToInt(endPos.z * 0.5f));
                    if (reportedStuckCells.Add(sKey))
                    {
                        AddFinding(report, SafetyIssueSeverity.Error, SafetyIssueKind.StuckPocket,
                            endPos, groundedStart, DescribeNearbyCollider(endPos),
                            $"Player can cross edge at {sample.midpoint:F2} to {endPos:F2} and cannot walk or jump back out (stuck pocket).");
                    }
                }
            }
        }

        private static bool CanReturnByWalkingOrJumping(CharacterController cc, Vector3 fromPos, Vector3 targetStart, Vector3 hub)
        {
            // Try direct return + 8 compass angles, both flat walk and jump+walk.
            Vector3 toStart = targetStart - fromPos;
            toStart.y = 0f;
            float baseYaw = toStart.sqrMagnitude > 0.001f ? Quaternion.LookRotation(toStart).eulerAngles.y : 0f;
            var path = new NavMeshPath();

            foreach (bool jump in new[] { false, true })
            {
                for (int a = 0; a < 8; a++)
                {
                    float yaw = baseYaw + (a == 0 ? 0f : a == 1 ? 35f : a == 2 ? -35f : a * 45f);
                    Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

                    PlaceController(cc, fromPos + Vector3.up * 0.03f);
                    float vy = jump ? Mathf.Sqrt(JumpHeight * -2f * Gravity) : -2f;
                    const float dt = 0.04f;

                    for (int step = 0; step < 28; step++)
                    {
                        if (!jump || step > 0) vy += Gravity * dt;
                        Vector3 delta = (dir * 5.2f + Vector3.up * vy) * dt;
                        var flags = cc.Move(delta);
                        if ((flags & CollisionFlags.Below) != 0 && vy < 0f) vy = -2f;
                        if ((flags & CollisionFlags.Above) != 0 && vy > 0f) vy = 0f;

                        Vector3 cur = cc.transform.position;
                        if (Vector3.Distance(cur, targetStart) < 0.45f) return true;
                        if (NavMesh.SamplePosition(cur, out var navHit, 0.45f, NavMesh.AllAreas) &&
                            Mathf.Abs(navHit.position.y - cur.y) < 0.45f &&
                            CalculateStitchedPath(navHit.position, hub, path))
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private static bool CanControllerEscapeToNavArea(CharacterController cc, Vector3 fromPos, Vector3 hub, float maxCheckHeight)
        {
            return CanReturnByWalkingOrJumping(cc, fromPos, hub, hub);
        }

        private static void AuditSpawnsAndInteractables(Vector3 hub, CharacterController cc, MapSafetyReport report)
        {
            var match = Object.FindFirstObjectByType<MatchStateNetwork>();
            if (match != null)
            {
                foreach (var t in (match.hunterSpawnPoints ?? Array.Empty<Transform>()).Concat(match.survivorSpawnPoints ?? Array.Empty<Transform>()))
                {
                    if (t == null) continue;
                    CheckStandableAndConnected("Spawn " + t.name, t.position, t, hub, cc, report);
                }
            }

            foreach (var hide in Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None))
            {
                if (!hide.gameObject.activeInHierarchy) continue;
                Vector3 exitPos = hide.entryPoint != null ? hide.entryPoint.position : hide.transform.position + hide.transform.forward * 1.35f;
                CheckStandableAndConnected("HidingSpot exit " + hide.spotDisplayName, exitPos, hide.transform, hub, cc, report);
            }

            foreach (var seat in Object.FindObjectsByType<SeatInteractable>(FindObjectsSortMode.None))
            {
                if (!seat.gameObject.activeInHierarchy || seat.npcOnly) continue;
                CheckStandableAndConnected("Seat approach " + seat.displayName, seat.ApproachPoint, seat.transform, hub, cc, report);
                foreach (var ex in seat.exitPoints ?? Array.Empty<Transform>())
                    if (ex != null) CheckStandableAndConnected("Seat exit " + seat.displayName, ex.position, seat.transform, hub, cc, report);
            }

            foreach (var vault in Object.FindObjectsByType<VaultObstacle>(FindObjectsSortMode.None))
            {
                if (!vault.gameObject.activeInHierarchy) continue;
                report.interactablesChecked++;
                Vector3 fwd = vault.transform.forward; fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
                fwd.Normalize();
                foreach (float sign in new[] { 1f, -1f })
                {
                    Vector3 land = vault.transform.position + fwd * (sign * vault.vaultDistance * 0.65f);
                    if (HasSolidFloorNear(land + Vector3.up * 0.4f, 1.5f, out float fy))
                        land.y = fy + 0.03f;
                    CheckStandableAndConnected($"Vault landing ({(sign > 0 ? "front" : "back")}) {vault.name}", land, vault.transform, hub, cc, report);
                }
            }

            // Escape windows if HouseLayout has houses in this scene.
            if (HouseLayout.All.Count > 0 && MapLandmarks.Current != null)
            {
                foreach (var slot in EscapeWindowPlanner.Plan())
                {
                    CheckStandableAndConnected($"EscapeWindow inside (house {slot.house})", slot.inside, null, hub, cc, report);
                    CheckStandableAndConnected($"EscapeWindow outside (house {slot.house})", slot.outside, null, hub, cc, report);
                }
            }

            var map = MapLandmarks.For(SceneManager.GetActiveScene().name);
            if (map != null)
            {
                foreach (var p in map.phones ?? Array.Empty<MapLandmarks.Spot>())
                    CheckStandableAndConnected("Phone " + p.label, p.position, null, hub, cc, report, allowSampleOffset: true);
                foreach (var s in map.stashes ?? Array.Empty<MapLandmarks.Spot>())
                    CheckStandableAndConnected("Stash " + s.label, s.position, null, hub, cc, report, allowSampleOffset: true);
                foreach (var a in map.arsenal ?? Array.Empty<MapLandmarks.Spot>())
                    CheckStandableAndConnected("Arsenal " + a.label, a.position, null, hub, cc, report, allowSampleOffset: true);
                foreach (var d in map.dealTables ?? Array.Empty<(string label, Vector3 position, float yaw)>())
                    CheckStandableAndConnected("DealTable " + d.label, d.position, null, hub, cc, report, allowSampleOffset: true);
            }
        }

        private static void CheckStandableAndConnected(string label, Vector3 pos, Transform target, Vector3 hub, CharacterController cc, MapSafetyReport report, bool allowSampleOffset = false)
        {
            report.interactablesChecked++;

            Vector3 checkPos = pos;
            if (allowSampleOffset && NavMesh.SamplePosition(pos, out var near, 1.2f, NavMesh.AllAreas))
                checkPos = near.position;

            if (!HasSolidFloorNear(checkPos + Vector3.up * 0.25f, 1.3f, out float floorY))
            {
                AddFinding(report, SafetyIssueSeverity.Error, SafetyIssueKind.InteractableTrap,
                    checkPos, Vector3.zero, target ? TransformPath(target) : "",
                    $"{label} at {checkPos:F2} has no solid floor underneath (fall-through risk).");
                return;
            }

            Vector3 feet = new Vector3(checkPos.x, floorY + 0.04f, checkPos.z);
            if (!GameplayPhysics.CanOccupy(feet, PlayerHeight, PlayerRadius, null))
            {
                bool foundNearbyStandable = false;
                if (allowSampleOffset)
                {
                    for (int a = 0; a < 8 && !foundNearbyStandable; a++)
                    {
                        Vector3 probe = pos + Quaternion.Euler(0f, a * 45f, 0f) * Vector3.forward * 0.65f;
                        if (NavMesh.SamplePosition(probe, out var ringHit, 0.7f, NavMesh.AllAreas) &&
                            HasSolidFloorNear(ringHit.position + Vector3.up * 0.25f, 1.3f, out float ringFy))
                        {
                            Vector3 ringFeet = new Vector3(ringHit.position.x, ringFy + 0.04f, ringHit.position.z);
                            if (GameplayPhysics.CanOccupy(ringFeet, PlayerHeight, PlayerRadius, null))
                            {
                                feet = ringFeet;
                                foundNearbyStandable = true;
                            }
                        }
                    }
                }
                if (!foundNearbyStandable)
                {
                    AddFinding(report, SafetyIssueSeverity.Error, SafetyIssueKind.InteractableTrap,
                        feet, Vector3.zero, target ? TransformPath(target) : DescribeNearbyCollider(feet),
                        $"{label} at {feet:F2} is obstructed by {DescribeNearbyCollider(feet)}.");
                    return;
                }
            }

            var path = new NavMeshPath();
            bool onNav = NavMesh.SamplePosition(feet, out var navHit, 1.0f, NavMesh.AllAreas) && Mathf.Abs(navHit.position.y - feet.y) < 0.75f;
            bool reachOut = onNav && CalculateStitchedPath(navHit.position, hub, path);
            bool reachIn = onNav && CalculateStitchedPath(hub, navHit.position, path);

            if (!reachOut || !reachIn)
            {
                if (!CanReturnByWalkingOrJumping(cc, feet, hub, hub))
                {
                    AddFinding(report, SafetyIssueSeverity.Error, SafetyIssueKind.InteractableTrap,
                        feet, hub, target ? TransformPath(target) : "",
                        $"{label} at {feet:F2} is trapped/disconnected from main playable area (onNav={onNav}, reachOut={reachOut}, reachIn={reachIn}).");
                }
            }
        }

        private static void AuditDoors(MapSafetyReport report)
        {
            var doors = Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None);
            var cc = CreatePlayerController();
            try
            {
                foreach (var door in doors)
                {
                    if (!door.gameObject.activeInHierarchy || door.hingePivot == null) continue;
                    report.doorsChecked++;

                    Quaternion origRot = door.hingePivot.localRotation;
                    try
                    {
                        door.hingePivot.localRotation = Quaternion.Euler(0f, door.openAngleYaw, 0f);
                        Physics.SyncTransforms();

                        Collider leafCol = door.blockingCollider != null
                            ? door.blockingCollider
                            : door.hingePivot.GetComponentInChildren<Collider>();
                        Vector3 center = leafCol != null ? leafCol.bounds.center : door.transform.position;
                        Vector3 fwd = door.transform.forward; fwd.y = 0f;
                        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
                        fwd.Normalize();

                        // Use door frame's closed forward if blockingCollider exists.
                        door.hingePivot.localRotation = origRot;
                        Physics.SyncTransforms();
                        if (leafCol != null) center = leafCol.bounds.center;

                        door.hingePivot.localRotation = Quaternion.Euler(0f, door.openAngleYaw, 0f);
                        Physics.SyncTransforms();

                        foreach (int dir in new[] { -1, 1 })
                        {
                            Vector3 start = center + fwd * (dir * 1.15f);
                            if (HasSolidFloorNear(start + Vector3.up * 0.5f, 1.8f, out float fy))
                                start.y = fy + 0.06f;

                            if (!GameplayPhysics.CanOccupy(start, PlayerHeight, PlayerRadius, null))
                                continue;

                            PlaceController(cc, start);
                            for (int step = 0; step < 48; step++)
                                cc.Move(-fwd * (dir * 0.055f) + Vector3.down * 0.03f);

                            float crossed = Vector3.Dot(cc.transform.position - center, -fwd * dir);
                            if (crossed < 0.45f)
                            {
                                AddFinding(report, SafetyIssueSeverity.Error, SafetyIssueKind.DoorTrap,
                                    center, cc.transform.position, TransformPath(door.transform),
                                    $"Open door '{door.name}' at {center:F2} blocks traversal in dir {dir} (crossed {crossed:F2} m).");
                                break;
                            }
                        }
                    }
                    finally
                    {
                        door.hingePivot.localRotation = origRot;
                    }
                }
                Physics.SyncTransforms();
            }
            finally
            {
                if (cc != null) Object.DestroyImmediate(cc.gameObject);
            }
        }

        private static bool HasSolidFloorNear(Vector3 pos, float maxDrop, out float floorY, float maxUp = 0.45f)
        {
            floorY = pos.y;
            bool hitAny = false;
            float bestY = float.NegativeInfinity;

            foreach (var hit in Physics.RaycastAll(pos + Vector3.up * maxUp, Vector3.down, maxDrop + maxUp, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.normal.y < 0.35f) continue;
                if (hit.point.y > bestY)
                {
                    bestY = hit.point.y;
                    hitAny = true;
                }
            }
            if (!hitAny)
            {
                foreach (var hit in Physics.SphereCastAll(pos + Vector3.up * maxUp, 0.24f, Vector3.down, maxDrop + maxUp, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    if (hit.normal.y < 0.35f) continue;
                    if (hit.point.y > bestY)
                    {
                        bestY = hit.point.y;
                        hitAny = true;
                    }
                }
            }
            if (hitAny)
            {
                floorY = bestY;
                return true;
            }
            return false;
        }

        private static bool SimulateDropFallsThrough(CharacterController cc, Vector3 start, float failBelowY)
        {
            PlaceController(cc, start);
            for (int i = 0; i < 16; i++)
            {
                var flags = cc.Move(Vector3.down * 0.25f);
                if (cc.transform.position.y < failBelowY) return true;
                if ((flags & CollisionFlags.Below) != 0 || cc.isGrounded) return false;
            }
            return cc.transform.position.y < failBelowY || !cc.isGrounded;
        }

        private static bool IsNavConnectedTo(Vector3 p, Vector3 hub)
        {
            var path = new NavMeshPath();
            return NavMesh.SamplePosition(p, out var hit, 0.8f, NavMesh.AllAreas) &&
                   CalculateStitchedPath(hit.position, hub, path);
        }

        private static CharacterController CreatePlayerController()
        {
            var go = new GameObject("MapSafetyAudit_Capsule") { hideFlags = HideFlags.HideAndDontSave };
            var cc = go.AddComponent<CharacterController>();
            cc.height = PlayerHeight;
            cc.radius = PlayerRadius;
            cc.slopeLimit = SlopeLimit;
            cc.stepOffset = StepOffset;
            cc.skinWidth = SkinWidth;
            cc.minMoveDistance = 0.001f;
            cc.center = new Vector3(0f, PlayerHeight * 0.5f, 0f);
            return cc;
        }

        private static void PlaceController(CharacterController cc, Vector3 pos)
        {
            cc.enabled = false;
            cc.transform.position = pos;
            cc.enabled = true;
            Physics.SyncTransforms();
        }

        private static List<Collider> DisableDoorLeafColliders()
        {
            var disabled = new List<Collider>();
            foreach (var door in Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None))
            {
                if (door.hingePivot == null) continue;
                foreach (var c in door.hingePivot.GetComponentsInChildren<Collider>())
                    if (c.enabled) { c.enabled = false; disabled.Add(c); }
            }
            foreach (var closet in Object.FindObjectsByType<BuiltInClosetDoor>(FindObjectsSortMode.None))
            {
                foreach (var leaf in closet.leafPivots ?? Array.Empty<Transform>())
                {
                    if (leaf == null) continue;
                    foreach (var c in leaf.GetComponentsInChildren<Collider>())
                        if (c.enabled) { c.enabled = false; disabled.Add(c); }
                }
            }
            return disabled;
        }

        private static void RestoreColliders(List<Collider> colliders)
        {
            foreach (var c in colliders)
                if (c != null) c.enabled = true;
        }

        private static string FindVisualRendererUnder(Vector3 pos)
        {
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                var b = r.bounds;
                if (pos.x >= b.min.x && pos.x <= b.max.x && pos.z >= b.min.z && pos.z <= b.max.z &&
                    pos.y <= b.max.y + 1.5f && pos.y >= b.min.y - 6f)
                {
                    return TransformPath(r.transform);
                }
            }
            return string.Empty;
        }

        private static string DescribeNearbyCollider(Vector3 feet)
        {
            var hits = Physics.OverlapCapsule(feet + Vector3.up * 0.42f, feet + Vector3.up * 1.38f, PlayerRadius, ~0, QueryTriggerInteraction.Ignore)
                .Where(h => h.gameObject.name != "MapSafetyAudit_Capsule")
                .ToArray();
            if (hits.Length == 0) return "none";
            return string.Join(", ", hits.Select(h => TransformPath(h.transform)).Distinct().Take(3));
        }

        private static string TransformPath(Transform t)
        {
            if (t == null) return "";
            var parts = new List<string>();
            for (var cur = t; cur != null && parts.Count < 4; cur = cur.parent)
                parts.Add(cur.name);
            parts.Reverse();
            return string.Join("/", parts);
        }

        private static void AddFinding(MapSafetyReport report, SafetyIssueSeverity severity, SafetyIssueKind kind, Vector3 pos, Vector3 endPos, string objectPath, string message)
        {
            report.findings.Add(new SafetyFinding
            {
                severity = severity,
                kind = kind,
                scene = report.sceneName,
                position = pos,
                endPosition = endPos,
                objectPath = objectPath,
                message = message
            });
        }

        private static Bounds ComputeBounds(Vector3[] vertices)
        {
            var b = new Bounds(vertices[0], Vector3.zero);
            for (int i = 1; i < vertices.Length; i++) b.Encapsulate(vertices[i]);
            return b;
        }

        private static (int, int, int) Quantize(Vector3 v) =>
            (Mathf.RoundToInt(v.x * 50f), Mathf.RoundToInt(v.y * 25f), Mathf.RoundToInt(v.z * 50f));

        private static int CompareKey((int x, int y, int z) a, (int x, int y, int z) b)
        {
            int cx = a.x.CompareTo(b.x); if (cx != 0) return cx;
            int cy = a.y.CompareTo(b.y); if (cy != 0) return cy;
            return a.z.CompareTo(b.z);
        }

        private static void WriteTextReport(MapSafetyReport report)
        {
            Directory.CreateDirectory(ReportDir);
            var sb = new StringBuilder();
            sb.AppendLine($"Map Safety Audit: {report.sceneName} ({DateTime.Now:u})");
            sb.AppendLine($"Status: {(report.Passed ? "PASS" : "FAIL")} | Errors: {report.ErrorCount} | Warnings: {report.WarningCount} | Elapsed: {report.elapsedMs} ms");
            sb.AppendLine($"NavMesh: {report.navTriangles} triangles, {report.navComponents} components | Floor samples: {report.floorSamplesChecked} | Boundary edges: {report.boundaryEdgesChecked} | Interactables: {report.interactablesChecked} | Doors: {report.doorsChecked}");
            sb.AppendLine();
            foreach (var f in report.findings)
                sb.AppendLine($"[{f.severity}] [{f.kind}] pos={f.position:F2} end={f.endPosition:F2} obj={f.objectPath} | {f.message}");
            File.WriteAllText(Path.Combine(ReportDir, report.sceneName + "_audit.txt"), sb.ToString());
        }

        private static void WriteArtifacts(MapSafetyReport report, NavMeshTriangulation tri)
        {
            Directory.CreateDirectory(ReportDir);
            var b = report.mapBounds;
            float half = Mathf.Max(40f, Mathf.Max(b.extents.x, b.extents.z) + 6f);
            float cx = b.center.x, cz = b.center.z;
            const int size = 640;
            float cell = (half * 2f) / size;
            var px = new Color32[size * size];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(16, 18, 24, 255);

            for (int t = 0; t < tri.indices.Length; t += 3)
            {
                Vector3 va = tri.vertices[tri.indices[t]], vb = tri.vertices[tri.indices[t + 1]], vc = tri.vertices[tri.indices[t + 2]];
                float minX = Mathf.Min(va.x, vb.x, vc.x), maxX = Mathf.Max(va.x, vb.x, vc.x);
                float minZ = Mathf.Min(va.z, vb.z, vc.z), maxZ = Mathf.Max(va.z, vb.z, vc.z);
                float my = (va.y + vb.y + vc.y) / 3f;
                byte shade = (byte)Mathf.Clamp(95 + (my - b.min.y) * 10f, 55, 220);

                for (float z = minZ; z <= maxZ; z += cell * 0.5f)
                {
                    for (float x = minX; x <= maxX; x += cell * 0.5f)
                    {
                        if (!PointInTri2D(new Vector2(x, z), new Vector2(va.x, va.z), new Vector2(vb.x, vb.z), new Vector2(vc.x, vc.z))) continue;
                        int ix = Mathf.FloorToInt((x - (cx - half)) / cell);
                        int iz = Mathf.FloorToInt((z - (cz - half)) / cell);
                        if (ix >= 0 && iz >= 0 && ix < size && iz < size)
                            px[iz * size + ix] = new Color32(shade, (byte)Mathf.Min(255, shade + 10), (byte)Mathf.Min(255, shade + 28), 255);
                    }
                }
            }

            foreach (var f in report.findings)
            {
                Color32 col = f.kind == SafetyIssueKind.FallThroughHole || f.kind == SafetyIssueKind.EdgeDropOut || f.kind == SafetyIssueKind.BrokenMeshCollider
                    ? new Color32(255, 45, 45, 255)
                    : f.severity == SafetyIssueSeverity.Error
                        ? new Color32(255, 165, 30, 255)
                        : new Color32(240, 230, 70, 255);

                int fx = Mathf.FloorToInt((f.position.x - (cx - half)) / cell);
                int fz = Mathf.FloorToInt((f.position.z - (cz - half)) / cell);
                for (int dz = -3; dz <= 3; dz++)
                    for (int dx = -3; dx <= 3; dx++)
                    {
                        int ix = fx + dx, iz = fz + dz;
                        if (ix >= 0 && iz >= 0 && ix < size && iz < size) px[iz * size + ix] = col;
                    }
            }

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(ReportDir, report.sceneName + "_audit.png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static bool PointInTri2D(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool neg = d1 < 0f || d2 < 0f || d3 < 0f;
            bool pos = d1 > 0f || d2 > 0f || d3 > 0f;
            return !(neg && pos);
        }
    }
}
#endif
