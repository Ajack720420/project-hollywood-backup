using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Gameplay
{
    /// <summary>Keeps MapLandmarks.ActiveScene on the active scene, so MapLandmarks.Current is the map being played on every peer.</summary>
    public static class MapLandmarksScene
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.activeSceneChanged -= Changed;
            SceneManager.activeSceneChanged += Changed;
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
        }

        private static void Changed(Scene previous, Scene current) => MapLandmarks.ActiveScene = current.name;
        private static void Loaded(Scene scene, LoadSceneMode mode) => MapLandmarks.ActiveScene = SceneManager.GetActiveScene().name;
    }
}
