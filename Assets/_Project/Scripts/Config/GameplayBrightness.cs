using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Config
{
    /// <summary>
    /// The player's Brightness setting: scales the active scene's ambient light (and reflections) from the values the
    /// scene was authored with, so the night level stays moody but readable. The authored values are captured once per
    /// active scene, so changing the setting never compounds.
    /// </summary>
    public static class GameplayBrightness
    {
        private static Scene _scene;
        private static Color _sky, _equator, _ground, _flat;
        private static float _reflection;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
            Apply();
        }

        private static void OnActiveSceneChanged(Scene previous, Scene next) => Apply();

        public static void Apply()
        {
            if (!Application.isPlaying) return;
            var scene = SceneManager.GetActiveScene();
            if (scene != _scene)
            {
                _scene = scene;
                _sky = RenderSettings.ambientSkyColor; _equator = RenderSettings.ambientEquatorColor; _ground = RenderSettings.ambientGroundColor;
                _flat = RenderSettings.ambientLight; _reflection = RenderSettings.reflectionIntensity;
            }
            float gain = RuntimePlayerSettings.Data.brightness;
            RenderSettings.ambientSkyColor = _sky * gain; RenderSettings.ambientEquatorColor = _equator * gain;
            RenderSettings.ambientGroundColor = _ground * gain; RenderSettings.ambientLight = _flat * gain;
            RenderSettings.reflectionIntensity = Mathf.Clamp01(_reflection * gain);
            DynamicGI.UpdateEnvironment();   // rebuild the ambient probe from the new colours
        }
    }
}
