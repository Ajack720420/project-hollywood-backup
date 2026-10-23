#if UNITY_EDITOR
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;

namespace ProjectHollywood.Editor.Tests
{
    public class StaticDrawMergeTests
    {
        // The merged cells (root 23) are copies of the pieces they replace. A pass that rebuilds its props after the merge
        // leaves the copies of the old ones drawing beside the new ones: re-run StaticDrawMerge, then the occlusion bake.
        [Test]
        public void TheMergedCellsStillMatchThePiecesTheyReplace()
        {
            var scene = EditorSceneManager.OpenScene(StaticDrawMerge.ScenePath, OpenSceneMode.Additive);
            try
            {
                bool merged = scene.GetRootGameObjects().Any(g => g.name == StaticDrawMerge.RootName);
                Assert.AreEqual(merged, File.Exists(StaticDrawMerge.SourcesFile), "The merged cells and their list of sources go together.");
                var sources = StaticDrawMerge.Sources();
                int missing = sources.Count(r => r == null), drawing = sources.Count(r => r != null && r.enabled);
                Assert.AreEqual(0, missing, $"{missing} merged pieces are gone from the scene: re-run StaticDrawMerge, then the occlusion bake.");
                Assert.AreEqual(0, drawing, $"{drawing} merged pieces draw on their own as well as in their cell: re-run StaticDrawMerge.");
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }
    }
}
#endif
