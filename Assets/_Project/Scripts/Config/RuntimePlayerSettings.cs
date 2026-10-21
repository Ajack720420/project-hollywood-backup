using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectHollywood.Config
{
    /// <summary>Local preferences. Clone the render asset so play mode never edits the saved pipeline.</summary>
    public static class RuntimePlayerSettings
    {
        public const string PreferenceKey = "ProjectHollywood.PlayerSettings.v1";
        private static PlayerSettingsData _data;
        private static RenderPipelineAsset _previousPipeline;
        private static UniversalRenderPipelineAsset _pipeline;
        private static bool _initialized;
        private static int _originalVSync, _originalFrameLimit, _originalTextureLimit;
        public static PlayerSettingsData Data => _data ??= Load();

        private static PlayerSettingsData Load()
        {
            PlayerSettingsData result = null;
            try { result = JsonUtility.FromJson<PlayerSettingsData>(PlayerPrefs.GetString(PreferenceKey, "")); }
            catch (ArgumentException) { }
            result ??= new PlayerSettingsData();
            result.Sanitize();
            return result;
        }

        public static void Initialize()
        {
            if (!_initialized)
            {
                _originalVSync=QualitySettings.vSyncCount;
                _originalFrameLimit=Application.targetFrameRate;
                _originalTextureLimit=QualitySettings.globalTextureMipmapLimit;
                _initialized=true;
            }
            Apply();
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !PlayerPrefs.HasKey("ProjectHollywood.Display.Width")) return;
            int width = Mathf.Clamp(PlayerPrefs.GetInt("ProjectHollywood.Display.Width", 1280), 960, 7680);
            int height = Mathf.Clamp(PlayerPrefs.GetInt("ProjectHollywood.Display.Height", 720), 540, 4320);
            int mode = Mathf.Clamp(PlayerPrefs.GetInt("ProjectHollywood.Display.Mode", 3), 1, 3);
            Screen.SetResolution(width, height, mode == 1 ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }

        public static void Apply()
        {
            Data.Sanitize();
            QualitySettings.vSyncCount = Data.vSync ? 1 : 0;
            Application.targetFrameRate = Data.frameLimit == 0 ? -1 : Data.frameLimit;
            GameplayBrightness.Apply();
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            if (_pipeline == null && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset original)
            {
                _previousPipeline = QualitySettings.renderPipeline;
                _pipeline = UnityEngine.Object.Instantiate(original);
                _pipeline.name = "Player graphics (runtime)";
                _pipeline.hideFlags = HideFlags.DontSave;
                QualitySettings.renderPipeline = _pipeline;
            }
            QualitySettings.globalTextureMipmapLimit = Data.textureLimit;
            if (_pipeline != null)
            {
                _pipeline.renderScale = Data.renderScale;
                _pipeline.shadowDistance = Data.shadows == 0 ? 18 : Data.shadows == 1 ? 32 : 50;
                _pipeline.mainLightShadowmapResolution = Data.shadows == 0 ? 512 : Data.shadows == 1 ? 1024 : 2048;
                _pipeline.msaaSampleCount = Data.antiAliasing == 0 ? 1 : Data.antiAliasing == 1 ? 2 : 4;
            }
        }

        public static void Save()
        {
            Data.Sanitize();
            PlayerPrefs.SetString(PreferenceKey, JsonUtility.ToJson(Data));
            PlayerPrefs.Save();
        }

        public static void Shutdown()
        {
            if (_pipeline != null)
            {
                QualitySettings.renderPipeline = _previousPipeline;
                UnityEngine.Object.Destroy(_pipeline);
            }
            _pipeline = null;
            _data = null;
            if (_initialized)
            {
                QualitySettings.vSyncCount=_originalVSync;
                Application.targetFrameRate=_originalFrameLimit;
                QualitySettings.globalTextureMipmapLimit=_originalTextureLimit;
                _initialized=false;
            }
        }
    }
}
