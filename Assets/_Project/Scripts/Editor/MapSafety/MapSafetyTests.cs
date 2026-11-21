#if UNITY_EDITOR
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Interaction;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Editor.MapSafety
{
    /// <summary>
    /// Verifies that no playable map has areas where a player can fall through the level or get stuck,
    /// plus synthetic regression tests proving the detector catches floor holes, one-way traps, and obstructed exits.
    /// </summary>
    public sealed class MapSafetyTests
    {
        private SceneSetup[] _setup;
        private GameObject _root;

        [SetUp]
        public void SetUp()
        {
            _setup = EditorSceneManager.GetSceneManagerSetup();
            _root = null;
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
            if (_setup != null && _setup.Length > 0 && _setup.Any(s => s.isLoaded))
                EditorSceneManager.RestoreSceneManagerSetup(_setup);
        }

        private GameObject CreateBox(string name, Vector3 center, Vector3 size, bool withCollider = true)
        {
            if (_root == null) _root = new GameObject("MapSafetyTestRoot");
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(_root.transform);
            go.transform.position = center;
            go.transform.localScale = size;
            if (!withCollider)
            {
                var col = go.GetComponent<Collider>();
                if (col != null) Object.DestroyImmediate(col);
            }
            return go;
        }

        private void SetupEmptyTestScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _root = new GameObject("MapSafetyTestRoot");
        }

        [Test]
        public void Detector_PassesCleanWalledArena()
        {
            SetupEmptyTestScene();
            CreateBox("Floor", new Vector3(0f, -0.1f, 0f), new Vector3(16f, 0.2f, 16f));
            CreateBox("WallN", new Vector3(0f, 1.5f, 8f), new Vector3(16f, 3f, 0.5f));
            CreateBox("WallS", new Vector3(0f, 1.5f, -8f), new Vector3(16f, 3f, 0.5f));
            CreateBox("WallE", new Vector3(8f, 1.5f, 0f), new Vector3(0.5f, 3f, 16f));
            CreateBox("WallW", new Vector3(-8f, 1.5f, 0f), new Vector3(0.5f, 3f, 16f));
            Physics.SyncTransforms();

            var report = MapSafetyAudit.AuditCurrentOpenScene(writeArtifacts: false);
            Assert.AreEqual(0, report.ErrorCount, string.Join("\n", report.findings.Select(f => f.message)));
        }

        [Test]
        public void Detector_CatchesFloorHoleAndVisualOnlyFloor()
        {
            SetupEmptyTestScene();
            // Walled arena with a 2m x 2m gap in the floor (visual-only slab with no collider).
            CreateBox("FloorWest", new Vector3(-4.5f, -0.1f, 0f), new Vector3(7f, 0.2f, 16f));
            CreateBox("FloorEast", new Vector3(4.5f, -0.1f, 0f), new Vector3(7f, 0.2f, 16f));
            CreateBox("FloorNorthBridge", new Vector3(0f, -0.1f, 4.5f), new Vector3(2f, 0.2f, 7f));
            CreateBox("FloorSouthBridge", new Vector3(0f, -0.1f, -4.5f), new Vector3(2f, 0.2f, 7f));
            CreateBox("VisualOnlyHoleCover", new Vector3(0f, -0.1f, 0f), new Vector3(2f, 0.2f, 2f), withCollider: false);
            CreateBox("WallN", new Vector3(0f, 1.5f, 8f), new Vector3(16f, 3f, 0.5f));
            CreateBox("WallS", new Vector3(0f, 1.5f, -8f), new Vector3(16f, 3f, 0.5f));
            CreateBox("WallE", new Vector3(8f, 1.5f, 0f), new Vector3(0.5f, 3f, 16f));
            CreateBox("WallW", new Vector3(-8f, 1.5f, 0f), new Vector3(0.5f, 3f, 16f));
            Physics.SyncTransforms();

            var report = MapSafetyAudit.AuditCurrentOpenScene(writeArtifacts: false);
            Assert.IsTrue(
                report.findings.Any(f => f.severity == SafetyIssueSeverity.Error &&
                                         (f.kind == SafetyIssueKind.EdgeDropOut || f.kind == SafetyIssueKind.FallThroughHole)),
                "Expected floor hole to be flagged as EdgeDropOut or FallThroughHole.");
        }

        [Test]
        public void Detector_CatchesOneWayDropPitTrap()
        {
            SetupEmptyTestScene();
            // High main floor at y=0, and a sunken pit at y=-3m surrounded by tall walls on all sides (can drop in, cannot jump out).
            CreateBox("MainFloor", new Vector3(-5f, -0.1f, 0f), new Vector3(10f, 0.2f, 14f));
            CreateBox("WallN", new Vector3(-5f, 1.5f, 7f), new Vector3(10f, 3f, 0.5f));
            CreateBox("WallS", new Vector3(-5f, 1.5f, -7f), new Vector3(10f, 3f, 0.5f));
            CreateBox("WallW", new Vector3(-10f, 1.5f, 0f), new Vector3(0.5f, 3f, 14f));
            CreateBox("WallE_Top", new Vector3(0f, 1.5f, 5f), new Vector3(0.5f, 3f, 4f));
            CreateBox("WallE_Bot", new Vector3(0f, 1.5f, -5f), new Vector3(0.5f, 3f, 4f));

            // Pit at x in [0, 5], z in [-3, 3], y = -3.0m
            CreateBox("PitFloor", new Vector3(2.5f, -3.1f, 0f), new Vector3(5.5f, 0.2f, 6.5f));
            CreateBox("PitWallN", new Vector3(2.5f, -1.5f, 3.25f), new Vector3(5.5f, 3.2f, 0.5f));
            CreateBox("PitWallS", new Vector3(2.5f, -1.5f, -3.25f), new Vector3(5.5f, 3.2f, 0.5f));
            CreateBox("PitWallE", new Vector3(5.25f, -1.5f, 0f), new Vector3(0.5f, 3.2f, 6.5f));
            CreateBox("PitDropWallW", new Vector3(0f, -1.6f, 0f), new Vector3(0.4f, 3.0f, 6.5f));
            Physics.SyncTransforms();

            var report = MapSafetyAudit.AuditCurrentOpenScene(writeArtifacts: false);
            Assert.IsTrue(
                report.findings.Any(f => f.severity == SafetyIssueSeverity.Error &&
                                         (f.kind == SafetyIssueKind.OneWayNavTrap || f.kind == SafetyIssueKind.StuckPocket)),
                "Expected one-way drop pit to be flagged as OneWayNavTrap or StuckPocket.");
        }

        [Test]
        public void Detector_CatchesObstructedHidingSpotExit()
        {
            SetupEmptyTestScene();
            CreateBox("Floor", new Vector3(0f, -0.1f, 0f), new Vector3(16f, 0.2f, 16f));
            CreateBox("WallN", new Vector3(0f, 1.5f, 8f), new Vector3(16f, 3f, 0.5f));
            CreateBox("WallS", new Vector3(0f, 1.5f, -8f), new Vector3(16f, 3f, 0.5f));
            CreateBox("WallE", new Vector3(8f, 1.5f, 0f), new Vector3(0.5f, 3f, 16f));
            CreateBox("WallW", new Vector3(-8f, 1.5f, 0f), new Vector3(0.5f, 3f, 16f));

            var hideGo = new GameObject("BadWardrobe");
            hideGo.transform.SetParent(_root.transform);
            hideGo.transform.position = new Vector3(0f, 0f, 0f);
            var hide = hideGo.AddComponent<HidingSpotInteractable>();
            hide.spotDisplayName = "Blocked Closet";
            var entry = new GameObject("Entry").transform;
            entry.SetParent(hideGo.transform, false);
            entry.position = new Vector3(0f, 0f, 1.2f);
            hide.entryPoint = entry;
            CreateBox("BlockingCrate", new Vector3(0f, 1f, 1.2f), new Vector3(1.5f, 2f, 1.5f));
            Physics.SyncTransforms();

            var report = MapSafetyAudit.AuditCurrentOpenScene(writeArtifacts: false);
            Assert.IsTrue(
                report.findings.Any(f => f.severity == SafetyIssueSeverity.Error && f.kind == SafetyIssueKind.InteractableTrap),
                "Expected blocked hiding spot exit to be flagged as InteractableTrap.");
        }

        [TestCase("Assets/_Project/Scenes/FreakwoodHills.unity")]
        [TestCase("Assets/_Project/Scenes/DetroitNeighborhood.unity")]
        [TestCase("Assets/_Project/Scenes/WhiteParty.unity")]
        [TestCase("Assets/_Project/Scenes/CristalLake.unity")]
        public void PlayableMap_HasNoStuckAreasOrFallThroughs(string scenePath)
        {
            var report = MapSafetyAudit.AuditScene(scenePath, writeArtifacts: true);
            string details = string.Join("\n", report.findings.Take(25).Select(f => $"[{f.severity}] [{f.kind}] {f.position:F2}: {f.message}"));
            Assert.AreEqual(0, report.ErrorCount,
                $"Scene '{report.sceneName}' failed map safety audit with {report.ErrorCount} errors (see {MapSafetyAudit.ReportDir}/{report.sceneName}_audit.txt):\n{details}");
        }
    }
}
#endif
