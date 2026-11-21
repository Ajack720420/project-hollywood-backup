using System.Collections.Generic;
using ProjectHollywood.Interaction;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Player
{
    // Shared by both roles. Only supplies paths; CharacterController remains the sole mover.
    public sealed class BotNavigationWorld : MonoBehaviour
    {
        private static BotNavigationWorld _instance;
        private NavMeshDataInstance _registration;
        private NavMeshData _runtimeData;
        public static NavMeshBuildSettings Settings
        {
            get
            {
                var settings = NavMesh.GetSettingsByIndex(0);
                // One voxel of clearance beyond the .38 m controller absorbs rasterized
                // wall edges and prevents grazing frames along otherwise valid corners.
                settings.agentRadius = .42f; settings.agentHeight = 1.8f;
                settings.agentClimb = .4f; settings.agentSlope = 48;
                settings.overrideVoxelSize = true; settings.voxelSize = .038f;
                return settings;
            }
        }

        public static bool EnsureReady()
        {
            if (_instance) return _instance._registration.valid;
            // The hangout's open world is kilometres across and has no bots: never build a navmesh from its collision
            // (at this voxel size it would hang the game). The minimap draws a road map there instead.
            if (SceneManager.GetActiveScene().name == ProjectHollywood.Gameplay.HangoutWorldLayout.Scene) return false;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            _instance = new GameObject("Shared bot navigation").AddComponent<BotNavigationWorld>();
            var scene = SceneManager.GetActiveScene();
            var data = UseBakedNavigation(scene) ? Resources.Load<NavMeshData>("Navigation/" + scene.name) : null;
            bool baked = data;
            if (!data)
            {
                // Development fallback. Unreadable collision meshes become conservative boxes,
                // never silently omitted walk-through geometry. Bake saved scenes for delivery.
                data = BuildCollisionData();
                _instance._runtimeData = data;
            }
            NavMesh.SetAreaCost(ProjectHollywood.Gameplay.SwimWater.NavArea, ProjectHollywood.Gameplay.SwimWater.NavCost);
            if (data) _instance._registration = NavMesh.AddNavMeshData(data);
            Debug.Log($"[Navigation] {scene.name}: {(baked ? "baked asset" : "built from collision")} in {watch.ElapsedMilliseconds} ms");
            return _instance._registration.valid;
        }

        /// <summary>
        /// Player builds always use the asset baked by the delivery step. Editor play uses it too while it is at least as
        /// new as the saved scene (rebuilding the whole estate at this voxel size takes most of the load); a scene saved
        /// since the last bake, or PH_FRESH_NAV=1, rebuilds from live collision instead.
        /// </summary>
        public static bool UseBakedNavigation(Scene scene)
        {
            if (!Application.isEditor) return true;
            if (System.Environment.GetEnvironmentVariable("PH_FRESH_NAV") == "1" || string.IsNullOrEmpty(scene.path)) return false;
            string asset = "Assets/_Project/Resources/Navigation/" + scene.name + ".asset";
            try
            {
                return System.IO.File.Exists(asset) && System.IO.File.Exists(scene.path) &&
                    System.IO.File.GetLastWriteTimeUtc(asset) >= System.IO.File.GetLastWriteTimeUtc(scene.path);
            }
            catch (System.IO.IOException) { return false; }
        }

        public static NavMeshData BuildCollisionData()
        {
            var markups = new List<NavMeshBuildMarkup>();
            foreach (var actor in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                markups.Add(new NavMeshBuildMarkup { root = actor.transform, ignoreFromBuild = true });
            // Door leaves are explicit, physical traversal gates handled by BotPathFollower.
            // Keep the doorway/frame collision; do not bake a moving leaf into static topology.
            foreach (var door in FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None))
                if (door.hingePivot)
                    markups.Add(new NavMeshBuildMarkup { root = door.hingePivot, ignoreFromBuild = true });
            foreach (var door in FindObjectsByType<BuiltInClosetDoor>(FindObjectsSortMode.None))
                foreach (var leaf in door.leafPivots)
                    if (leaf) markups.Add(new NavMeshBuildMarkup { root = leaf, ignoreFromBuild = true });
            // The pushable cart moves; it carves the navmesh only while parked (ShoppingCartProp), never bakes into it.
            foreach (var cart in FindObjectsByType<ShoppingCartProp>(FindObjectsSortMode.None))
                markups.Add(new NavMeshBuildMarkup { root = cart.transform, ignoreFromBuild = true });
            // A lake's swim surface is its own area, dear to cross (bots go round by the shore unless the water really is shorter).
            foreach (var water in FindObjectsByType<ProjectHollywood.Gameplay.SwimWater>(FindObjectsSortMode.None))
                if (water.slowForBots) markups.Add(new NavMeshBuildMarkup { root = water.transform, overrideArea = true, area = ProjectHollywood.Gameplay.SwimWater.NavArea });
            NavMesh.SetAreaCost(ProjectHollywood.Gameplay.SwimWater.NavArea, ProjectHollywood.Gameplay.SwimWater.NavCost);
            var sources = new List<NavMeshBuildSource>();
            var bounds = new Bounds(Vector3.zero, Vector3.one * 20000);
            NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, markups, sources);
            var actualBounds = new Bounds(); bool first = true;
            var editorCopies = new Dictionary<Mesh,Mesh>();
            for (int i = sources.Count - 1; i >= 0; i--)
            {
                var source = sources[i];
                var collider = source.component as Collider;
                if (collider && (collider.isTrigger || collider.GetComponentInParent<NetworkPlayerCharacter>()))
                { sources.RemoveAt(i); continue; }
                if (Application.isPlaying && !Application.isEditor && source.sourceObject is Mesh mesh && !mesh.isReadable && collider)
                {
                    source.shape = NavMeshBuildSourceShape.Box;
                    source.sourceObject = null;
                    source.transform = Matrix4x4.TRS(collider.bounds.center, Quaternion.identity, Vector3.one);
                    source.size = collider.bounds.size; sources[i] = source;
                    Debug.LogWarning("Navigation bounds fallback: " + collider.name);
                }
#if UNITY_EDITOR
                // Editor play can access imported collision without changing the importer.
                // Give the runtime builder an exact readable copy rather than whole-house bounds.
                if (Application.isPlaying && source.sourceObject is Mesh imported && !imported.isReadable)
                {
                    if (!editorCopies.TryGetValue(imported,out var copy))
                    {
                        copy = ReadableCollisionCopy(imported); editorCopies.Add(imported,copy);
                    }
                    source.sourceObject = copy; sources[i] = source;
                }
#endif
                if (collider) { if (first) { actualBounds = collider.bounds; first = false; } else actualBounds.Encapsulate(collider.bounds); }
            }
            if (first || sources.Count == 0) return null;
            actualBounds.Expand(4);
            try { return NavMeshBuilder.BuildNavMeshData(Settings, sources, actualBounds, Vector3.zero, Quaternion.identity); }
            finally { foreach (var copy in editorCopies.Values) DestroyImmediate(copy); }
        }

#if UNITY_EDITOR
        private static Mesh ReadableCollisionCopy(Mesh imported)
        {
            using var data = UnityEditor.MeshUtility.AcquireReadOnlyMeshData(imported);
            var source = data[0];
            using var vertices = new Unity.Collections.NativeArray<Vector3>(source.vertexCount,Unity.Collections.Allocator.Temp);
            source.GetVertices(vertices);
            var copy = new Mesh { name = imported.name + " navigation copy", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            copy.SetVertices(vertices); copy.subMeshCount = source.subMeshCount;
            for (int i=0;i<source.subMeshCount;i++)
            {
                var submesh = source.GetSubMesh(i);
                using var indices = new Unity.Collections.NativeArray<int>(submesh.indexCount,Unity.Collections.Allocator.Temp);
                source.GetIndices(indices,i);
                copy.SetIndices(indices,submesh.topology,i,false);
            }
            copy.RecalculateBounds(); return copy;
        }
#endif

        public static bool Path(Vector3 from, Vector3 requested, NavMeshPath path, out Vector3 destination)
        {
            destination = requested;
            if (!EnsureReady() || !NavMesh.SamplePosition(from, out var start, .65f, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(requested, out var end, .8f, NavMesh.AllAreas) ||
                Mathf.Abs(start.position.y - from.y) > .45f || Mathf.Abs(end.position.y - requested.y) > .45f) return false;
            destination = end.position;
            Stitched.Remove(path);
            if (!NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path) || path.corners.Length == 0) return false;
            if (path.status == NavMeshPathStatus.PathComplete) return true;
            if (path.status != NavMeshPathStatus.PathPartial) return false;
            // Very long routes on this fine navmesh (deep inside the mansion to the far side of Wal-Debt) run out of
            // search nodes and come back partial though the way is open: continue from where the search stopped.
            var corners = new List<Vector3>(path.corners);
            var leg = new NavMeshPath();
            for (int i = 0; i < 4; i++)
            {
                var reached = corners[corners.Count - 1];
                if (!NavMesh.CalculatePath(reached, end.position, NavMesh.AllAreas, leg) || leg.corners.Length < 2) return false;
                var part = leg.corners;
                if ((part[part.Length - 1] - reached).sqrMagnitude < .01f) return false;   // no progress: really unreachable
                for (int c = 1; c < part.Length; c++) corners.Add(part[c]);
                if (leg.status == NavMeshPathStatus.PathComplete) { Stitched.Add(path, corners.ToArray()); return true; }
            }
            return false;
        }

        // Corners of a route from Path(): the stitched route when one long search had to continue, else the path's own.
        public static Vector3[] Corners(NavMeshPath path) => Stitched.TryGetValue(path, out var corners) ? corners : path.corners;
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NavMeshPath, Vector3[]> Stitched =
            new System.Runtime.CompilerServices.ConditionalWeakTable<NavMeshPath, Vector3[]>();

        public static float Length(NavMeshPath path)
        {
            float length = 0; var corners = path.corners;
            for (int i = 1; i < corners.Length; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
            return length;
        }

        public static bool InteractionPath(Vector3 from, Transform target, NavMeshPath path, out Vector3 destination)
        {
            destination = from;
            if (!target || !EnsureReady()) return false;
            // Supplies can sit above the floor/on furniture. Find reachable standing space,
            // rather than treating the prop's height as a character foot destination.
            for (int i = 0; i < 17; i++)
            {
                Vector3 request = target.position;
                if (i > 0) request += Quaternion.Euler(0, ((i-1)%8)*45, 0) * Vector3.forward * (i <= 8 ? .9f : 2.2f);
                if (!NavMesh.SamplePosition(request, out var standing, 1.4f, NavMesh.AllAreas) ||
                    Mathf.Abs(standing.position.y - target.position.y) > 1.4f || Vector3.Distance(standing.position,target.position) > 2.75f ||
                    !Path(from, standing.position, path, out destination)) continue;
                if (ProjectHollywood.Gameplay.GameplayPhysics.HasLineOfSight(destination + Vector3.up * .9f,target.position,null,target)) return true;
            }
            return false;
        }

        private void OnDestroy()
        {
            if (_registration.valid) _registration.Remove();
            if (_runtimeData)
            {
                if (Application.isPlaying) Destroy(_runtimeData); else DestroyImmediate(_runtimeData);
            }
            if (_instance == this) _instance = null;
        }
    }
}
