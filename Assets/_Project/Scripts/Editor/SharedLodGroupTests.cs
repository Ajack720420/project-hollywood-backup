#if UNITY_EDITOR
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>No renderer is switched by two LODGroups (SharedLodGroupFix); the player logged thousands of warnings for it.</summary>
    public sealed class SharedLodGroupTests
    {
        static string[] Scenes => SharedLodGroupFix.Scenes;

        [TestCaseSource(nameof(Scenes))]
        public void NoRendererBelongsToTwoLodGroups(string scenePath)
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var shared = SharedLodGroupFix.Shared(SharedLodGroupFix.SceneGroups());
            Assert.IsEmpty(shared, string.Join("\n", shared.Take(10).Select(s => s.Key.name + ": " + string.Join(" + ", s.Value.Select(g => g.name)))));
        }
    }
}
#endif
