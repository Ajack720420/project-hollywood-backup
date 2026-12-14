using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Config
{
    /// <summary>An indoor alternative to a scene's authored ambient and fog (authored values, before Brightness).</summary>
    public struct IndoorAmbient
    {
        public Color sky, equator, ground, fogColor;
        public float fogDensity;
    }

    /// <summary>
    /// The player's Brightness setting: scales the active scene's ambient light (and reflections) from the values the
    /// scene was authored with, so the night level stays moody but readable. The authored values are captured once per
    /// active scene, so changing the setting never compounds. It is also the one place the ambient and fog are written:
    /// the night lighting director blends toward an indoor palette when the camera is inside (<see cref="IndoorWeight"/>)
    /// and the blackout turns everything down (<see cref="Dimmer"/>).
    /// </summary>
    public static class GameplayBrightness
    {
        private static Scene _scene;
        private static Color _sky, _equator, _ground, _flat, _fogColor;
        private static float _reflection, _fogDensity;

        /// <summary>The scene's indoor palette, set by the night lighting director; null where a scene has none.</summary>
        public static IndoorAmbient? Indoor;
        /// <summary>How far the view is inside a building: 0 outdoors, 1 indoors (blends toward <see cref="Indoor"/>).</summary>
        public static float IndoorWeight;
        /// <summary>The power-cut dimmer (1 with the lights on), set by the blackout.</summary>
        public static float Dimmer = 1f;
        /// <summary>Outdoors, the scene's sky, horizon and ground ambient are scaled by these (set by the night lighting director,
        /// whose moon then carries more of the light); indoors blends to <see cref="Indoor"/> as before.</summary>
        public static Vector3 OutdoorScale = Vector3.one;
        /// <summary>The outdoor fog in place of the scene's authored fog (the open world's weather along its roads,
        /// WorldRegionAtmosphere); null keeps the authored fog. Cleared with every new scene.</summary>
        public static (Color color, float density)? RegionFog;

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
            // The character creator is a photo studio with its own calibrated light (StudioLightingController).
            if (RuntimePlayerSettings.InCharacterCreator) return;
            var scene = SceneManager.GetActiveScene();
            if (scene != _scene)
            {
                _scene = scene;
                _sky = RenderSettings.ambientSkyColor; _equator = RenderSettings.ambientEquatorColor; _ground = RenderSettings.ambientGroundColor;
                _flat = RenderSettings.ambientLight; _reflection = RenderSettings.reflectionIntensity;
                _fogColor = RenderSettings.fogColor; _fogDensity = RenderSettings.fogDensity;
                // A new scene starts outdoors with the power on; its own director sets its indoor palette.
                Indoor = null; IndoorWeight = 0f; Dimmer = 1f; OutdoorScale = Vector3.one; RegionFog = null;
            }
            float gain = RuntimePlayerSettings.Data.brightness * Dimmer;
            float inside = Indoor.HasValue ? Mathf.Clamp01(IndoorWeight) : 0f;
            var outdoorFog = RegionFog ?? (_fogColor, _fogDensity);
            var indoor = Indoor ?? new IndoorAmbient { sky = _sky, equator = _equator, ground = _ground, fogColor = outdoorFog.color, fogDensity = outdoorFog.density };
            // ambientLight is the same setting as ambientSkyColor, so it goes first and the sky colour wins.
            RenderSettings.ambientLight = _flat * gain;
            RenderSettings.ambientSkyColor = Color.Lerp(_sky * OutdoorScale.x, indoor.sky, inside) * gain;
            RenderSettings.ambientEquatorColor = Color.Lerp(_equator * OutdoorScale.y, indoor.equator, inside) * gain;
            RenderSettings.ambientGroundColor = Color.Lerp(_ground * OutdoorScale.z, indoor.ground, inside) * gain;
            RenderSettings.reflectionIntensity = Mathf.Clamp01(_reflection * gain);
            RenderSettings.fogColor = Color.Lerp(outdoorFog.color, indoor.fogColor, inside);
            RenderSettings.fogDensity = Mathf.Lerp(outdoorFog.density, indoor.fogDensity, inside);
            DynamicGI.UpdateEnvironment();   // rebuild the ambient probe from the new colours
        }
    }
}
