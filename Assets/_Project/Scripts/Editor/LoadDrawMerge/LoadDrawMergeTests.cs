#if UNITY_EDITOR
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>
    /// Guard for the 17 Nov 2026 draw merge at load (LoadDrawMerge): its manifest still fits Detroit, so every merged mesh goes
    /// in and none of its pieces draws twice. A failure means a pass rebuilt Detroit's pieces: run LoadDrawMerge.Generate.
    /// </summary>
    public sealed class LoadDrawMergeTests
    {
        [Test]
        public void TheDrawMergeStillFitsDetroit()
        {
            Assert.IsTrue(File.Exists(LoadDrawMerge.ManifestPath), "the manifest is there (LoadDrawMerge.Generate)");
            var setup = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                var scene = EditorSceneManager.OpenScene(LoadDrawMerge.ScenePath, OpenSceneMode.Single);
                new MoonShadowedCastersProcessor().OnProcessScene(scene, null);   // as at load, before the merge
                var result = LoadDrawMerge.Apply(scene, false);
                Assert.Greater(result.cells, 100, "the manifest lists Detroit's merged meshes");
                Assert.AreEqual(0, result.staleCells, $"{result}: run LoadDrawMerge.Generate");
                Assert.AreEqual(result.cells, result.merged.Count);
                // Each merged mesh draws with its pieces' material, and every piece it replaces is switched off.
                var off = result.sources.ToList();
                Assert.IsTrue(off.All(r => !r.enabled), "the pieces a merged mesh replaces no longer draw themselves");
                Assert.IsTrue(result.merged.All(m => m.enabled && m.sharedMaterial != null && m.GetComponent<MeshFilter>().sharedMesh != null));
                // Nothing a script reads or moves is merged.
                Assert.IsFalse(off.Any(r => OcclusionCullingBake.Moves(r.transform)), "nothing that moves is merged");
                Assert.IsFalse(off.Any(r => r.GetComponentsInParent<MonoBehaviour>(true).Any(b => b != null && (b.GetType().Namespace ?? "").StartsWith("ProjectHollywood") &&
                                                                                                   b.GetType().Name != "IndoorShelter" && !b.GetType().Name.StartsWith("Recovered"))),
                    "nothing under a game script is merged");
            }
            finally
            {
                if (setup.Length > 0 && System.Array.TrueForAll(setup, s => !string.IsNullOrEmpty(s.path))) EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
        }
    }
}
#endif
