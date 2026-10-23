using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectHollywood.Config
{
    /// <summary>Local preferences. Clone the render asset so play mode never edits the saved pipeline.</summary>
    public static class RuntimePlayerSettings
    {
        public const string PreferenceKey = "ProjectHollywood.PlayerSettings.v1";
        public const string DisplayWidthKey = "ProjectHollywood.Display.Width", DisplayHeightKey = "ProjectHollywood.Display.Height",
            DisplayModeKey = "ProjectHollywood.Display.Mode", DisplayDefaultsKey = "ProjectHollywood.Display.Defaults";
        // The display a fresh install (or one from before these defaults) starts on: 900p, borderless.
        public static readonly Vector2Int DefaultResolution = new Vector2Int(1600, 900);
        private static PlayerSettingsData _data;
        private static RenderPipelineAsset _previousPipeline;
        private static UniversalRenderPipelineAsset _pipeline;
        private static bool _initialized;
        private static int _originalVSync, _originalFrameLimit, _originalTextureLimit, _originalQuality;
        // Quality levels whose pipeline override now points at the runtime clone; put back on shutdown.
        private static readonly HashSet<int> _overridden = new HashSet<int>();
        // The renderer asset is shared with the saved pipeline, so ambient occlusion is switched on it and put back.
        private static ScreenSpaceAmbientOcclusion _ambientOcclusion;
        private static bool _ambientOcclusionWasActive;
        // Phones: a global volume above every scene grade that changes only how bloom is filtered, never how strong it is.
        private static Volume _phoneBloomVolume;
        private static Bloom _phoneBloom;
        // The screen height the phone render cap was worked out for (a resized window or a folding phone changes it).
        private static int _appliedScreenHeight;

        /// <summary>Phones: Auto resolution's factor on top of Render scale and the 900p cap (1 = full; AutoResolution).</summary>
        public static float AutoScale { get; private set; } = 1f;

        /// <summary>Phones: how tall the world renders before Auto resolution (screen, 900p cap and Render scale).</summary>
        public static float RenderHeightBeforeAuto =>
            _appliedScreenHeight * PlayerSettingsData.PhoneResolutionScale(_appliedScreenHeight) * Data.renderScale;
        public static PlayerSettingsData Data => _data ??= Load();

        private static PlayerSettingsData Load()
        {
            PlayerSettingsData result = null;
            try { result = JsonUtility.FromJson<PlayerSettingsData>(PlayerPrefs.GetString(PreferenceKey, "")); }
            catch (ArgumentException) { }
            result ??= new PlayerSettingsData();
            result.Sanitize();
            // Settings saved before the current defaults move onto them once (graphics only; controls and FOV stay).
            if (result.defaultsVersion < PlayerSettingsData.CurrentDefaults)
            {
                result.SetPreset(PlayerSettingsData.MediumPreset, !DesktopDisplay);
                result.defaultsVersion = PlayerSettingsData.CurrentDefaults;
                PlayerPrefs.SetString(PreferenceKey, JsonUtility.ToJson(result));
                PlayerPrefs.Save();
            }
            return result;
        }

        public static void Initialize()
        {
            if (!_initialized)
            {
                _originalVSync=QualitySettings.vSyncCount;
                _originalFrameLimit=Application.targetFrameRate;
                _originalTextureLimit=QualitySettings.globalTextureMipmapLimit;
                _originalQuality=QualitySettings.GetQualityLevel();
                _initialized=true;
            }
            Apply();
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !DesktopDisplay) return;
            EnsureDisplayDefaults();
            // The editor's Game view sets its own size; Screen.SetResolution only means something in a player build.
            if (Application.isEditor) return;
            var size = SavedResolution;
            int mode = Mathf.Clamp(PlayerPrefs.GetInt(DisplayModeKey, 1), 1, 3);
            Screen.SetResolution(size.x, size.y, mode == 1 ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }

        /// <summary>The resolution the player chose (or the default), as saved.</summary>
        public static Vector2Int SavedResolution => new Vector2Int(
            Mathf.Clamp(PlayerPrefs.GetInt(DisplayWidthKey, DefaultResolution.x), 960, 7680),
            Mathf.Clamp(PlayerPrefs.GetInt(DisplayHeightKey, DefaultResolution.y), 540, 4320));

        /// <summary>The display mode the player chose (or the default): true for borderless fullscreen.</summary>
        public static bool SavedBorderless => PlayerPrefs.GetInt(DisplayModeKey, 1) == 1;

        /// <summary>
        /// True where the player picks a window size and mode (desktop). Phones and tablets always run fullscreen at the
        /// device's own resolution (render scale still applies), so the saved desktop display is neither defaulted nor applied.
        /// </summary>
        public static bool DesktopDisplay => !Application.isMobilePlatform && !EmulatePhone;

#if UNITY_EDITOR
        // Editor only, to measure phone costs without a device: PH_EMULATE_PHONE=1 runs the phone graphics tier, render cap
        // and light budget in the editor (PhonePerfEstimate's draw counts).
        private static readonly bool EmulatePhone = Environment.GetEnvironmentVariable("PH_EMULATE_PHONE") == "1";
#else
        private const bool EmulatePhone = false;
#endif

        // A fresh install, or one from before the 900p default, starts on 1600x900 borderless (720p on a smaller screen).
        private static void EnsureDisplayDefaults()
        {
            if (PlayerPrefs.GetInt(DisplayDefaultsKey, 0) >= PlayerSettingsData.CurrentDefaults) return;
            var screen = Screen.currentResolution;
            var size = screen.width >= DefaultResolution.x && screen.height >= DefaultResolution.y ? DefaultResolution : new Vector2Int(1280, 720);
            PlayerPrefs.SetInt(DisplayWidthKey, size.x);
            PlayerPrefs.SetInt(DisplayHeightKey, size.y);
            PlayerPrefs.SetInt(DisplayModeKey, 1);
            PlayerPrefs.SetInt(DisplayDefaultsKey, PlayerSettingsData.CurrentDefaults);
            PlayerPrefs.Save();
        }

        public static void Apply()
        {
            Data.Sanitize();
            bool phone = !DesktopDisplay;
            // The preset's Unity quality level first: switching levels resets v-sync and the level's pipeline override.
            int level = Mathf.Clamp(Data.QualityLevel, 0, QualitySettings.names.Length - 1);
            if (QualitySettings.GetQualityLevel() != level) QualitySettings.SetQualityLevel(level, true);
            QualitySettings.vSyncCount = Data.vSync ? 1 : 0;
            Application.targetFrameRate = PlayerSettingsData.TargetFrameRate(Data.frameLimit, Application.isMobilePlatform,
                Screen.currentResolution.refreshRateRatio.value);
            GameplayBrightness.Apply();
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            if (_pipeline == null && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset original)
            {
                _previousPipeline = QualitySettings.renderPipeline;
                _pipeline = UnityEngine.Object.Instantiate(original);
                _pipeline.name = "Player graphics (runtime)";
                _pipeline.hideFlags = HideFlags.DontSave;
            }
            if (_pipeline != null && QualitySettings.renderPipeline != _pipeline)
            {
                QualitySettings.renderPipeline = _pipeline;
                _overridden.Add(QualitySettings.GetQualityLevel());
            }
            QualitySettings.globalTextureMipmapLimit = Data.textureLimit;
            if (_pipeline != null)
            {
                // Phones render the world at no more than 900p before Render scale (PlayerSettingsData.PhoneRenderHeight).
                _appliedScreenHeight = Screen.height;
                _pipeline.renderScale = PhoneRenderScale(phone);
                _pipeline.shadowDistance = Data.shadows == 0 ? 18 : Data.shadows == 1 ? 32 : 50;
                _pipeline.mainLightShadowmapResolution = Data.shadows == 0 ? 512 : Data.shadows == 1 ? 1024 : 2048;
                _pipeline.msaaSampleCount = Data.antiAliasing == 0 ? 1 : Data.antiAliasing == 1 ? 2 : 4;
                // Shadow cascades sharpen the near shadows: one on Low, two on Medium, four on High.
                _pipeline.shadowCascadeCount = Data.shadows == 0 ? 1 : Data.shadows == 1 ? 2 : 4;
                if (_ambientOcclusion == null && _pipeline.rendererDataList.Length > 0 && _pipeline.rendererDataList[0] != null &&
                    _pipeline.rendererDataList[0].TryGetRendererFeature(out _ambientOcclusion))
                    _ambientOcclusionWasActive = _ambientOcclusion.isActive;
                // Ambient occlusion (contact shading under furniture, in corners) from Medium up; on phones at High only.
                if (_ambientOcclusion != null) _ambientOcclusion.SetActive(_ambientOcclusionWasActive && Data.AmbientOcclusion(phone));
            }
            if (phone) ApplyPhoneBloom(Data.PhoneQuarterBloom);
        }

        // Render scale, and on phones the 900p cap and Auto resolution on top.
        private static float PhoneRenderScale(bool phone) =>
            Data.renderScale * (phone ? PlayerSettingsData.PhoneResolutionScale(_appliedScreenHeight) * AutoScale : 1f);

        /// <summary>Phones: sets Auto resolution's factor; only the world's render scale changes.</summary>
        public static void SetAutoScale(float scale)
        {
            AutoScale = Mathf.Clamp(scale, .1f, 1f);
            if (_pipeline != null && !DesktopDisplay) _pipeline.renderScale = PhoneRenderScale(true);
        }

        /// <summary>Phones: re-applies the render cap when the screen height changes (split screen, a folding phone).</summary>
        public static void FollowScreen()
        {
            if (_initialized && _pipeline != null && !DesktopDisplay && Screen.height != _appliedScreenHeight) Apply();
        }

        // Bloom is the most expensive part of the scene grade on a phone GPU. Its high-quality filter is skipped, and below
        // High it starts at quarter resolution; the scene's own threshold, strength and tint are left alone.
        private static void ApplyPhoneBloom(bool quarter)
        {
            if (_phoneBloomVolume == null)
            {
                var go = new GameObject("Phone bloom filtering");
                UnityEngine.Object.DontDestroyOnLoad(go);
                var profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.name = "Phone bloom filtering (runtime)";
                _phoneBloom = profile.Add<Bloom>();
                _phoneBloom.highQualityFiltering.Override(false);
                _phoneBloomVolume = go.AddComponent<Volume>();
                _phoneBloomVolume.isGlobal = true;
                _phoneBloomVolume.priority = 1000f;
                _phoneBloomVolume.sharedProfile = profile;
            }
            _phoneBloom.downscale.value = BloomDownscaleMode.Quarter;
            _phoneBloom.downscale.overrideState = quarter;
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
                // Every level that was pointed at the clone goes back to what it had (play mode must not leave the editor
                // on a destroyed pipeline).
                foreach (int level in _overridden)
                {
                    QualitySettings.SetQualityLevel(level, false);
                    QualitySettings.renderPipeline = _previousPipeline;
                }
                UnityEngine.Object.Destroy(_pipeline);
            }
            if (_ambientOcclusion != null) _ambientOcclusion.SetActive(_ambientOcclusionWasActive);
            _ambientOcclusion = null;
            if (_phoneBloomVolume != null)
            {
                var profile = _phoneBloomVolume.sharedProfile;
                UnityEngine.Object.Destroy(_phoneBloomVolume.gameObject);
                if (profile != null) { UnityEngine.Object.Destroy(_phoneBloom); UnityEngine.Object.Destroy(profile); }
            }
            _phoneBloomVolume = null;
            _phoneBloom = null;
            _appliedScreenHeight = 0;
            AutoScale = 1f;
            _overridden.Clear();
            _pipeline = null;
            _data = null;
            if (_initialized)
            {
                QualitySettings.SetQualityLevel(_originalQuality, false);
                QualitySettings.vSyncCount=_originalVSync;
                Application.targetFrameRate=_originalFrameLimit;
                QualitySettings.globalTextureMipmapLimit=_originalTextureLimit;
                _initialized=false;
            }
        }
    }
}
