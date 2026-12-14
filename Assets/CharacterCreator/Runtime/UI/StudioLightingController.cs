using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace SlopCreator.CharacterCreator
{
    /// <summary>
    /// Switches the creator studio between the three calibrated look-dev lighting environments (Studio, Daylight / overcast,
    /// and Detroit Night). Values match CharacterPipeline.ApplyLightingPreset so what you preview in the creator matches
    /// the pipeline's look-dev sheets. Uses local rotations on the child lights so StudioCameraController's orbit rig
    /// continues to rotate them smoothly around the character in every environment.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Slop Creator/Studio Lighting")]
    public class StudioLightingController : MonoBehaviour
    {
        public static readonly (string id, string label)[] Presets =
        {
            ("studio", "Studio"),
            ("overcast", "Daylight"),
            ("night", "Night"),
        };

        [Header("Lights (children of the light rig)")]
        public Light key;
        public Light fill;
        public Light rim;

        [Header("Stage & camera")]
        public Camera studioCamera;
        public Renderer backdropRenderer;

        [Header("Environment reflection cubemaps")]
        public Cubemap studioHdri;
        public Cubemap overcastHdri;
        public Cubemap nightHdri;

        public string CurrentPreset { get; private set; } = "studio";
        public event Action<string> PresetChanged;

        MaterialPropertyBlock _backdropMpb;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        void Start() => Apply(CurrentPreset);

        public void Apply(string preset)
        {
            preset = preset == "overcast" || preset == "night" ? preset : "studio";
            CurrentPreset = preset;

            var cube = preset == "overcast" ? overcastHdri
                     : preset == "night" ? nightHdri
                     : studioHdri;
            if (cube != null)
            {
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = cube;
                RenderSettings.reflectionIntensity = preset == "night" ? 0.35f : 0.26f;
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            if (key != null) RenderSettings.sun = key;

            Color backdropTint;
            if (preset == "overcast")
            {
                RenderSettings.ambientSkyColor = new Color(0.83f, 0.855f, 0.89f);
                RenderSettings.ambientEquatorColor = new Color(0.75f, 0.745f, 0.735f);
                RenderSettings.ambientGroundColor = new Color(0.45f, 0.43f, 0.41f);
                SetLight(key, new Color(0.96f, 0.98f, 1.0f), 0.42f, new Vector3(46f, 160f, 0f));
                SetLight(fill, new Color(0.92f, 0.95f, 1.0f), 0.14f, new Vector3(20f, 225f, 0f));
                SetLight(rim, new Color(0.90f, 0.94f, 1.0f), 0.35f, new Vector3(24f, -18f, 0f));
                if (studioCamera != null) studioCamera.backgroundColor = new Color(0.32f, 0.34f, 0.37f);
                backdropTint = new Color(2.4f, 2.48f, 2.58f, 1f);
            }
            else if (preset == "night")
            {
                RenderSettings.ambientSkyColor = new Color(0.17f, 0.23f, 0.36f);
                RenderSettings.ambientEquatorColor = new Color(0.27f, 0.21f, 0.20f);
                RenderSettings.ambientGroundColor = new Color(0.16f, 0.12f, 0.10f);
                SetLight(key, new Color(1.0f, 0.68f, 0.38f), 0.95f, new Vector3(44f, 148f, 0f));
                SetLight(fill, new Color(0.36f, 0.62f, 1.0f), 0.28f, new Vector3(8f, 256f, 0f));
                SetLight(rim, new Color(0.40f, 0.72f, 1.0f), 0.85f, new Vector3(16f, -26f, 0f));
                if (studioCamera != null) studioCamera.backgroundColor = new Color(0.05f, 0.065f, 0.10f);
                backdropTint = new Color(0.55f, 0.70f, 1.15f, 1f);
            }
            else
            {
                RenderSettings.ambientSkyColor = new Color(0.45f, 0.465f, 0.49f);
                RenderSettings.ambientEquatorColor = new Color(0.42f, 0.405f, 0.39f);
                RenderSettings.ambientGroundColor = new Color(0.30f, 0.29f, 0.28f);
                SetLight(key, new Color(1.0f, 0.955f, 0.90f), 0.80f, new Vector3(40f, 132f, 0f));
                SetLight(fill, new Color(0.93f, 0.955f, 1.0f), 0.26f, new Vector3(10f, 232f, 0f));
                SetLight(rim, new Color(0.92f, 0.95f, 1.0f), 1.0f, new Vector3(26f, -25f, 0f));
                if (studioCamera != null) studioCamera.backgroundColor = new Color(0.075f, 0.08f, 0.095f);
                backdropTint = Color.white;
            }

            if (backdropRenderer != null)
            {
                _backdropMpb ??= new MaterialPropertyBlock();
                backdropRenderer.GetPropertyBlock(_backdropMpb);
                _backdropMpb.SetColor(BaseColor, backdropTint);
                backdropRenderer.SetPropertyBlock(_backdropMpb);
            }

            PresetChanged?.Invoke(CurrentPreset);
        }

        static void SetLight(Light l, Color color, float intensity, Vector3 euler)
        {
            if (l == null) return;
            l.color = color;
            l.intensity = intensity;
            l.transform.localRotation = Quaternion.Euler(euler);
        }
    }
}
