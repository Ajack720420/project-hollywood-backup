using UnityEngine;

namespace ProjectHollywood.Config
{
    /// <summary>
    /// Phones and tablets: when Android warns that memory is running low (closing the app comes next), the textures,
    /// meshes and sounds nothing uses any more are unloaded. Android repeats the warning while memory stays short, so at
    /// most once every 20 s: the walk over every loaded object is a hitch, which beats being closed mid-match.
    /// </summary>
    public static class PhoneMemory
    {
        private const float UnloadSeconds = 20f;
        private static float _lastUnload = float.NegativeInfinity;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _lastUnload = float.NegativeInfinity;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (!Application.isMobilePlatform) return;
            Application.lowMemory -= OnLowMemory;
            Application.lowMemory += OnLowMemory;
        }

        private static void OnLowMemory()
        {
            float now = Time.realtimeSinceStartup;
            if (now - _lastUnload < UnloadSeconds) return;
            _lastUnload = now;
            Debug.LogWarning("[PhoneMemory] The system says memory is low: unloading unused assets.");
            Resources.UnloadUnusedAssets();
        }
    }
}
