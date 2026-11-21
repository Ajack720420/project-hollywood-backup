#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace ProjectHollywood.Editor
{
    /// <summary>
    /// Bakes occlusion culling for the playable maps, so the camera stops drawing what walls hide: from the street, the
    /// insides of the houses; from a room, the street and the other rooms. Neither map had occlusion data, which costs
    /// every platform and phones most. From the menu (ProjectHollywood › Performance), or in batch mode:
    ///   Unity -batchmode -projectPath . -executeMethod ProjectHollywood.Editor.OcclusionCullingBake.BakeMaps -quit
    /// Before the bake every mesh renderer gets its occlusion flags from OcclusionBakeRules (other static flags are left
    /// alone), and a view volume is fitted to the saved bot navmesh (Resources/Navigation), where cameras can be. The
    /// data is written next to each scene; commit it with the scenes. "Preview" reports the same counts and changes
    /// nothing.
    /// </summary>
    public static class OcclusionCullingBake
    {
        private static readonly string[] Maps = { "Assets/_Project/Scenes/DetroitNeighborhood.unity", "Assets/_Project/Scenes/Mansion.unity" };
        // Its fence pieces are switched off where a receipt-mode gate opens (ReceiptWorldPresenter.OpenGate).
        private const string PerimeterRoot = "05 Woodland buffer and security perimeter";
        private const string ViewVolumeName = "Occlusion view volume (OcclusionCullingBake)";

        [MenuItem("ProjectHollywood/Performance/Preview occlusion culling setup")]
        public static void Preview() => Run(bake: false);

        [MenuItem("ProjectHollywood/Performance/Bake occlusion culling (Detroit + Mansion)")]
        public static void BakeFromMenu()
        {
            if (!EditorUtility.DisplayDialog("Bake occlusion culling",
                    "Sets the occlusion flags on both maps' renderers, bakes Detroit and the Mansion, and saves both scenes. " +
                    "Detroit can take a while.", "Bake", "Cancel")) return;
            Run(bake: true);
        }

        /// <summary>Batch mode entry point (-executeMethod); throws, so Unity exits with an error, if a bake fails.</summary>
        public static void BakeMaps() => Run(bake: true);

        [MenuItem("ProjectHollywood/Performance/Bake occlusion culling (Detroit)")]
        public static void BakeDetroit() => Run(bake: true, DetroitNeighborhoodBuilder.ScenePath);

        /// <summary>Bakes only the After-Party (AfterPartyBuilder rebuilds that scene, so it needs its own bake afterwards).</summary>
        [MenuItem("ProjectHollywood/Performance/Bake occlusion culling (After-Party)")]
        public static void BakeAfterParty() => Run(bake: true, ProjectHollywood.Editor.AfterParty.AfterPartyBuilder.ScenePath);

        /// <summary>Bakes only Freakwood Hills (FreakwoodHillsBuilder rebuilds that scene, so it needs its own bake afterwards).</summary>
        [MenuItem("ProjectHollywood/Performance/Bake occlusion culling (Freakwood Hills)")]
        public static void BakeFreakwoodHills() => Run(bake: true, ProjectHollywood.Editor.FreakwoodHills.FreakwoodHillsBuilder.ScenePath);

        /// <summary>Bakes only the White Party (WhitePartyBuilder rebuilds that scene, so it needs its own bake afterwards).</summary>
        [MenuItem("ProjectHollywood/Performance/Bake occlusion culling (White Party)")]
        public static void BakeWhiteParty() => Run(bake: true, ProjectHollywood.Editor.WhiteParty.WhitePartyBuilder.ScenePath);

        /// <summary>Bakes only Cristal Lake (CristalLakeBuilder rebuilds that scene, so it needs its own bake afterwards).</summary>
        [MenuItem("ProjectHollywood/Performance/Bake occlusion culling (Cristal Lake)")]
        public static void BakeCristalLake() => Run(bake: true, ProjectHollywood.Editor.CristalLake.CristalLakeBuilder.ScenePath);

        [MenuItem("ProjectHollywood/Performance/Clear occlusion culling data")]
        public static void ClearData()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var setup = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                foreach (var path in Maps)
                {
                    var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                    StaticOcclusionCulling.Clear();
                    // The bake's view volume goes too. The occluder / occludee flags stay: without data they do nothing.
                    foreach (var root in scene.GetRootGameObjects())
                        if (root.name == ViewVolumeName) UnityEngine.Object.DestroyImmediate(root);
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }
            }
            finally { Restore(setup); }
        }

        private static void Run(bool bake, params string[] maps)
        {
            if (maps == null || maps.Length == 0) maps = Maps;
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var failed = new List<string>();
            try
            {
                foreach (var path in maps)
                {
                    var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                    var report = new StringBuilder($"[Occlusion] {scene.name}: ");
                    SortRenderers(scene, bake, report);
                    if (!bake) { Debug.Log(report.ToString()); continue; }
                    FitViewVolume(scene, report);
                    OcclusionBakeRules.BakeSettings(scene.name, out float occluder, out float hole, out float backface);
                    StaticOcclusionCulling.smallestOccluder = occluder;
                    StaticOcclusionCulling.smallestHole = hole;
                    StaticOcclusionCulling.backfaceThreshold = backface;
                    var clock = Stopwatch.StartNew();
                    bool ok = StaticOcclusionCulling.Compute();
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                    KeepSavedNavigationCurrent(scene.name, report);
                    report.Append(ok
                        ? $" Baked in {clock.Elapsed.TotalMinutes:0.0} min ({StaticOcclusionCulling.umbraDataSize / 1024f / 1024f:0.0} MB of data)."
                        : " BAKE FAILED.");
                    if (ok) Debug.Log(report.ToString()); else { Debug.LogError(report.ToString()); failed.Add(scene.name); }
                }
            }
            finally
            {
                if (!Application.isBatchMode) Restore(setup);
            }
            if (failed.Count > 0 && Application.isBatchMode)
                throw new InvalidOperationException("Occlusion bake failed for " + string.Join(", ", failed));
        }

        // Back to the scenes that were open (an unsaved, untitled one can't be reopened, so then the last map stays open).
        private static void Restore(SceneSetup[] setup)
        {
            if (setup.Length > 0 && Array.TrueForAll(setup, scene => !string.IsNullOrEmpty(scene.path)))
                EditorSceneManager.RestoreSceneManagerSetup(setup);
        }

        // Every mesh renderer's OccluderStatic / OccludeeStatic flags from its role; batching, navigation and the rest stay.
        private static void SortRenderers(Scene scene, bool apply, StringBuilder report)
        {
            var counts = new int[Enum.GetValues(typeof(OcclusionReason)).Length];
            int changed = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                bool perimeter = root.name == PerimeterRoot;
                // These batches contain disconnected small pieces with gaps: walls can hide them, but their broad
                // combined bounds must not make foliage or grocery shelves hide a whole room.
                bool merged = root.name == StaticDrawMerge.RootName || root.name == WhiteParty.WhitePartyVisualPolish.RootName
                    || root.name == WhiteParty.WhitePartyBuildingPolish.RootName
                    || root.name == NeighborhoodArt.DetroitVisualPolish.RootName
                    || root.name == NeighborhoodArt.DetroitGroundFinish.RootName;
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var go = renderer.gameObject;
                    bool hidden = perimeter || !go.activeInHierarchy || !renderer.enabled || renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly;
                    // These Cristal Lake batches collect separated cut faces or a cabin woodpile plus its chopping block.
                    // Their enlarged combined bounds do not make them a continuous surface that can hide scenery.
                    bool choppingBatch = scene.name == "CristalLake" &&
                        (go.name == "Loop trail - StumpRings" || go.name == "Loop trail - StumpMid" || go.name == "Loop trail - StumpHeart" ||
                         (go.name.EndsWith(" - LogBark", StringComparison.Ordinal) && renderer.transform.parent != null &&
                          renderer.transform.parent.parent != null && renderer.transform.parent.parent.name.StartsWith("CL_Lot_Cabin_", StringComparison.Ordinal)));
                    var size = merged || choppingBatch || NeighborhoodArt.DetroitVisualPolish.IsServiceDetail(renderer.transform) ? Vector3.zero : renderer.bounds.size;
                    var reason = OcclusionBakeRules.Classify(Moves(renderer.transform), hidden, SeeThrough(renderer), size.x, size.y, size.z);
                    counts[(int)reason]++;
                    var role = OcclusionBakeRules.Role(reason);
                    var flags = GameObjectUtility.GetStaticEditorFlags(go);
                    var wanted = flags & ~(StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                    if (role != OcclusionRole.Neither) wanted |= StaticEditorFlags.OccludeeStatic;
                    if (role == OcclusionRole.Occluder) wanted |= StaticEditorFlags.OccluderStatic;
                    if (wanted == flags) continue;
                    changed++;
                    if (apply) GameObjectUtility.SetStaticEditorFlags(go, wanted);
                }
            }
            report.Append($"{counts[(int)OcclusionReason.Solid]} occluders; hidden but hiding nothing: " +
                $"{counts[(int)OcclusionReason.SeeThrough]} see-through, {counts[(int)OcclusionReason.Small]} small, " +
                $"{counts[(int)OcclusionReason.Hidden]} switched off at times; left out: {counts[(int)OcclusionReason.Moves]} that move, " +
                $"{counts[(int)OcclusionReason.Surrounds]} sky domes and far planes. " +
                (apply ? $"Flags changed on {changed}." : $"{changed} would change."));
        }

        // Anything that swings, slides, spins, scales, walks, falls or is carried, or that the network moves.
        internal static bool Moves(Transform t)
        {
            for (var at = t; at != null; at = at.parent)
            {
                if (at.GetComponent<WorldItemPickup>() || at.GetComponent<EstateAmbientMotion>() || at.GetComponent<AmbientNpc>() ||
                    at.GetComponent<ShoppingCartProp>() || at.GetComponent<SupplyCartonProp>() || at.GetComponent<NetworkTransform>() ||
                    at.GetComponent<Animator>() || at.GetComponent<Animation>() || at.GetComponent<Rigidbody>() || at.GetComponent<Cloth>() ||
                    at.GetComponent<SubwayTrainPresenter>() || at.GetComponent<SearchlightSweep>())
                    return true;
                // A door's frame stays put; only what hangs from the hinge (or a closet's leaves) moves.
                var door = at.GetComponent<DoorInteractable>();
                if (door != null && door.hingePivot != null && t.IsChildOf(door.hingePivot)) return true;
                var closet = at.GetComponent<BuiltInClosetDoor>();
                if (closet != null)
                    foreach (var leaf in closet.leafPivots)
                        if (leaf != null && t.IsChildOf(leaf)) return true;
            }
            return false;
        }

        private static bool SeeThrough(Renderer renderer)
        {
            foreach (var material in renderer.sharedMaterials)
                if (material == null || OcclusionBakeRules.SeeThrough(material.renderQueue)) return true;
            return false;
        }

        // Saving the scene leaves the bots' saved navigation older than the scene file, and editor play then rebuilds it from
        // collision on every load (BotNavigationWorld compares the file times). The bake changes no collider, so the saved
        // navigation still fits the scene: it is marked current again, not rebuilt (a rebuild can differ from the one that
        // builds ship with, as the Mansion's did).
        private static void KeepSavedNavigationCurrent(string sceneName, StringBuilder report)
        {
            string asset = "Assets/_Project/Resources/Navigation/" + sceneName + ".asset";
            if (!System.IO.File.Exists(asset)) return;
            System.IO.File.SetLastWriteTimeUtc(asset, DateTime.UtcNow);
            report.Append(" Saved navigation kept current.");
        }

        // One box around where cameras go, from the bots' saved navmesh; without it Unity bakes the whole map up to the
        // treetops, which costs far more time and data for views nobody has.
        private static void FitViewVolume(Scene scene, StringBuilder report)
        {
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == ViewVolumeName) UnityEngine.Object.DestroyImmediate(root);
            var data = AssetDatabase.LoadAssetAtPath<NavMeshData>("Assets/_Project/Resources/Navigation/" + scene.name + ".asset");
            if (data == null) { report.Append(" No saved navmesh: baking the whole map."); return; }
            var instance = NavMesh.AddNavMeshData(data);
            try
            {
                var vertices = NavMesh.CalculateTriangulation().vertices;
                if (vertices == null || vertices.Length == 0) { report.Append(" Empty navmesh: baking the whole map."); return; }
                Vector3 min = vertices[0], max = vertices[0];
                foreach (var v in vertices) { min = Vector3.Min(min, v); max = Vector3.Max(max, v); }
                OcclusionBakeRules.ViewVolume(min, max, out var center, out var size);
                var go = new GameObject(ViewVolumeName);
                SceneManager.MoveGameObjectToScene(go, scene);
                var area = go.AddComponent<OcclusionArea>();
                area.center = center;
                area.size = size;
                report.Append($" View volume {size.x:0}×{size.y:0}×{size.z:0} m.");
            }
            finally { instance.Remove(); }
        }
    }
}
#endif
