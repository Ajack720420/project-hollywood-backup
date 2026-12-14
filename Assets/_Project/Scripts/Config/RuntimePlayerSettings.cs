using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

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
        private static UpscalingFilterSelection _authoredUpscaling;
        private static UniversalRenderPipelineAsset _pipeline;
        private static bool _initialized;
        private static int _originalVSync, _originalFrameLimit, _originalTextureLimit, _originalQuality;
        // Quality levels whose pipeline override now points at the runtime clone; put back on shutdown.
        private static readonly HashSet<int> _overridden = new HashSet<int>();
        // The renderer asset is shared with the saved pipeline, so ambient occlusion is switched on it and put back.
        private static ScreenSpaceAmbientOcclusion _ambientOcclusion;
        private static bool _ambientOcclusionWasActive;
        // Screen-space decals, also on the shared renderer asset, switched per scene (ApplySceneFeatures) and put back.
        private static DecalRendererFeature _decals;
        private static bool _decalsWereActive, _sceneNeedsDecalPass = true;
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

        /// <summary>
        /// The character creator's scene is on screen: a photo studio, where the player judges skin and clothes. The game's
        /// Color grade (Tabloid Gloss turned every face orange), Brightness, TAA and render cap stay out of it; it runs at
        /// full size with 4x MSAA and SMAA, as it was made (its hair and beard edges need MSAA).
        /// </summary>
        public static bool InCharacterCreator => SceneManager.GetActiveScene().name == CharacterCreatorScene;
        public const string CharacterCreatorScene = "CharacterCreator";

        private static PlayerSettingsData Load()
        {
            PlayerSettingsData result = null;
            string saved = PlayerPrefs.GetString(PreferenceKey, "");
            try { result = JsonUtility.FromJson<PlayerSettingsData>(saved); }
            catch (ArgumentException) { }
            result ??= new PlayerSettingsData();
            result.Sanitize();
            // Settings saved before the current defaults move onto them once (graphics only; controls and FOV stay). A fresh
            // install on a desktop starts on what its graphics card can take (HardwareDefaultsRules).
            bool changed = false;
            if (result.defaultsVersion < PlayerSettingsData.CurrentDefaults)
            {
                bool fresh = string.IsNullOrEmpty(saved) && DesktopDisplay && !Application.isEditor;
                result.SetPreset(fresh ? HardwareDefaultsRules.Preset(FirstRunGpu) : PlayerSettingsData.MediumPreset, !DesktopDisplay);
                // A new desktop install syncs to the display (no tearing on 60 Hz, no wasted frames on 144 Hz); the old fixed 60 cap stays a menu choice.
                if (fresh) result.vSync = true;
                if (fresh) Debug.Log($"[Settings] First run on {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsMemorySize} MiB, " +
                                     $"{SystemInfo.systemMemorySize} MiB RAM): {HardwareDefaultsRules.Describe(FirstRunGpu)}, preset {PlayerSettingsData.PresetNames[result.preset]}");
                result.defaultsVersion = PlayerSettingsData.CurrentDefaults;
                changed = true;
            }
            changed |= result.Migrate(!DesktopDisplay);
            if (changed)
            {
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
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
            RenderPipelineManager.beginCameraRendering -= FollowAntiAliasing;
            RenderPipelineManager.beginCameraRendering += FollowAntiAliasing;
            ApplySceneFeatures();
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

        /// <summary>A desktop's graphics card, sorted for first-run defaults (HardwareDefaultsRules).</summary>
        public static HardwareDefaultsRules.GpuClass FirstRunGpu => HardwareDefaultsRules.Classify(
            SystemInfo.graphicsDeviceName, SystemInfo.graphicsMemorySize, SystemInfo.systemMemorySize);

        // An install from before the 900p default starts on 1600x900 borderless (720p on a smaller screen); a fresh one in a
        // player build on what its graphics card can take: the screen's own size up to 1080 or 1440 tall (HardwareDefaultsRules).
        private static void EnsureDisplayDefaults()
        {
            if (PlayerPrefs.GetInt(DisplayDefaultsKey, 0) >= PlayerSettingsData.CurrentDefaults) return;
            var screen = Screen.currentResolution;
            bool fresh = !PlayerPrefs.HasKey(DisplayWidthKey) && !PlayerPrefs.HasKey(DisplayDefaultsKey) && !Application.isEditor;
            var (width, height) = HardwareDefaultsRules.Display(fresh ? FirstRunGpu : HardwareDefaultsRules.GpuClass.Integrated, screen.width, screen.height);
            var size = new Vector2Int(width, height);
            if (fresh) Debug.Log($"[Settings] First run display: {size.x}x{size.y} borderless on a {screen.width}x{screen.height} screen");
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
            ColorGrade.Apply(InCharacterCreator ? 0 : Data.colorGrade);
            if (_pipeline == null && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset original)
            {
                _previousPipeline = QualitySettings.renderPipeline;
                _pipeline = UnityEngine.Object.Instantiate(original);
                _pipeline.name = "Player graphics (runtime)";
                _pipeline.hideFlags = HideFlags.DontSave;
                _authoredUpscaling = _pipeline.upscalingFilter;
            }
            if (_pipeline != null && QualitySettings.renderPipeline != _pipeline)
            {
                QualitySettings.renderPipeline = _pipeline;
                _overridden.Add(QualitySettings.GetQualityLevel());
            }
            QualitySettings.globalTextureMipmapLimit = Data.textureLimit;
            int anisotropy = Data.ForcedAnisotropy(phone);
            if (anisotropy > 0)
            {
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
                Texture.SetGlobalAnisotropicFilteringLimits(anisotropy, 16);
            }
            if (_pipeline != null)
            {
                // Phones render the world at no more than 900p before Render scale (PlayerSettingsData.PhoneRenderHeight).
                _appliedScreenHeight = Screen.height;
                _pipeline.renderScale = PhoneRenderScale(phone);
                // Below full size the desktop upscales with FSR (sharper than bilinear); at full size, and on phones, the
                // renderer's own choice (PlayerSettingsData.UpscalesWithFsr).
                _pipeline.upscalingFilter = PlayerSettingsData.UpscalesWithFsr(phone, _pipeline.renderScale) ? UpscalingFilterSelection.FSR : _authoredUpscaling;
                _pipeline.shadowDistance = PlayerSettingsData.ShadowDistance(Data.shadows, phone);
                _pipeline.mainLightShadowmapResolution = PlayerSettingsData.ShadowResolution(Data.shadows, phone);
                _pipeline.msaaSampleCount = Data.MsaaSamples(phone);
                // Shadow cascades sharpen the near shadows: one on Low, two on Medium (one bigger map on phones), four on High
                // (two on the maps that asked for it, PlayerSettingsData.TwoCascadeMaps).
                _pipeline.shadowCascadeCount = PlayerSettingsData.ShadowCascades(Data.shadows, phone, CascadeMap());
                if (_ambientOcclusion == null && _pipeline.rendererDataList.Length > 0 && _pipeline.rendererDataList[0] != null &&
                    _pipeline.rendererDataList[0].TryGetRendererFeature(out _ambientOcclusion))
                    _ambientOcclusionWasActive = _ambientOcclusion.isActive;
                // Ambient occlusion (contact shading under furniture, in corners) from Medium up; on phones at High only.
                if (_ambientOcclusion != null)
                {
                    _ambientOcclusion.SetActive(_ambientOcclusionWasActive && Data.AmbientOcclusion(phone));
                    SetFastAmbientOcclusion(Data.FastAmbientOcclusion(phone));
                }
                if (InCharacterCreator && !phone)
                {
                    _pipeline.renderScale = 1f;
                    _pipeline.upscalingFilter = _authoredUpscaling;
                    _pipeline.msaaSampleCount = 4;
                    _pipeline.shadowDistance = Mathf.Min(_pipeline.shadowDistance, SlopCreator.CharacterCreator.StudioRenderQuality.PortraitShadowDistance);
                    _pipeline.mainLightShadowmapResolution = Mathf.Max(_pipeline.mainLightShadowmapResolution, 2048);
                    if (_ambientOcclusion != null)
                    {
                        _ambientOcclusion.SetActive(_ambientOcclusionWasActive);
                        SetFastAmbientOcclusion(false);
                    }
                }
            }
            if (phone) ApplyPhoneBloom(Data.PhoneQuarterBloom);
            SetDecalPass();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ApplySceneFeatures();
        private static void OnSceneUnloaded(Scene scene) => ApplyCascades();
        // Into the character creator and out of it again.
        private static bool _creatorLook;
        private static void OnActiveSceneChanged(Scene previous, Scene next)
        {
            if (_creatorLook == InCharacterCreator) return;
            _creatorLook = InCharacterCreator;
            Apply();
        }

        // The loaded map with a cascade rule of its own, if any (PlayerSettingsData.TwoCascadeMaps).
        private static string CascadeMap()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && Array.IndexOf(PlayerSettingsData.TwoCascadeMaps, scene.name) >= 0) return scene.name;
            }
            return null;
        }

        // The moon's cascades for the settings and the maps loaded now (a map's own rule comes and goes with it).
        private static void ApplyCascades()
        {
            if (_pipeline != null) _pipeline.shadowCascadeCount = PlayerSettingsData.ShadowCascades(Data.shadows, !DesktopDisplay, CascadeMap());
        }

        // TAA is a camera setting, and the game camera comes and goes with scenes and players: the main camera picks up
        // the player's choice as it starts to render (it takes effect from its next frame). Other cameras (minimap,
        // review shots, UI) keep their own.
        private static void FollowAntiAliasing(ScriptableRenderContext context, Camera camera)
        {
            if (camera == null || camera.cameraType != CameraType.Game || !camera.CompareTag("MainCamera") ||
                !camera.TryGetComponent(out UniversalAdditionalCameraData data)) return;
            if (InCharacterCreator && DesktopDisplay)
            {
                if (data.antialiasing != AntialiasingMode.SubpixelMorphologicalAntiAliasing) data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                return;
            }
            var wanted = Data.UsesTaa(!DesktopDisplay) ? AntialiasingMode.TemporalAntiAliasing
                : data.antialiasing == AntialiasingMode.TemporalAntiAliasing ? AntialiasingMode.None : data.antialiasing;
            if (data.antialiasing != wanted) data.antialiasing = wanted;
            if (wanted == AntialiasingMode.TemporalAntiAliasing)
            {
                ref var taa = ref data.taaSettings;
                taa.contrastAdaptiveSharpening = PlayerSettingsData.TaaSharpening;
                taa.mipBias = PlayerSettingsData.TaaMipBias;
            }
        }

        /// <summary>The anti-aliasing the main camera resolves with (tests).</summary>
        public static AntialiasingMode MainCameraAntialiasing =>
            Camera.main != null && Camera.main.TryGetComponent(out UniversalAdditionalCameraData data) ? data.antialiasing : AntialiasingMode.None;

        /// <summary>
        /// The screen-space decal pass only where something uses it. URP schedules it, and the mid-frame depth copy it needs,
        /// on every frame whether or not a decal exists. Detroit, the After-Party, the White Party and the menu have no
        /// decals; on a phone's tiled GPU that copy also splits the frame's one render pass in two. Detroit keeps the pass:
        /// its ground mist reads the depth the pass makes the renderer copy (DetroitGroundMist.shader).
        /// </summary>
        public static void ApplySceneFeatures()
        {
            _sceneNeedsDecalPass = UnityEngine.Object.FindAnyObjectByType<DecalProjector>(FindObjectsInactive.Include) != null || DepthReadersLoaded();
            SetDecalPass();
            ApplyCascades();
        }

        /// <summary>True while the decal pass is on (tests).</summary>
        public static bool DecalPassOn => _decals != null ? _decals.isActive : _sceneNeedsDecalPass;

        // Materials whose shaders sample the camera depth texture during the transparent pass.
        private static readonly string[] DepthReadingShaders = { "ProjectHollywood/Detroit drifting ground mist" };

        private static bool DepthReadersLoaded()
        {
            foreach (var renderer in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
            {
                var material = renderer.sharedMaterial;
                if (material == null || material.shader == null) continue;
                if (Array.IndexOf(DepthReadingShaders, material.shader.name) >= 0) return true;
            }
            return false;
        }

        private static void SetDecalPass()
        {
            if (_pipeline == null || _pipeline.rendererDataList.Length == 0 || _pipeline.rendererDataList[0] == null) return;
            if (_decals == null)
            {
                if (!_pipeline.rendererDataList[0].TryGetRendererFeature(out _decals)) return;
                _decalsWereActive = _decals.isActive;
            }
            bool on = _decalsWereActive && _sceneNeedsDecalPass;
            if (_decals.isActive != on) _decals.SetActive(on);
        }

        // URP keeps ambient occlusion's depth source and pass order internal, so they are reached by name. The fast form
        // (Medium) reads the depth copied after the opaque pass and shades over the lit scene; the full form (High, as the
        // renderer asset is authored) first draws every opaque object again for normals. On a ROG Ally at 1600x900 that
        // prepass was ~40% of the draw calls and 4-5 ms of GPU and render-thread time per frame. Shading over the lit scene
        // darkens lamp light too, which the full form only does at a quarter strength, so the fast form runs weaker
        // (PlayerSettingsData.FastAmbientOcclusionStrength). Missing fields (a URP update renamed them) leave the authored form.
        private const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static object _aoSettings, _aoSourceWas, _aoAfterOpaqueWas;
        private static FieldInfo _aoSource, _aoAfterOpaque, _aoIntensity;
        private static float _aoIntensityWas;
        private static bool _aoFast;

        /// <summary>
        /// True while ambient occlusion draws every opaque object a second time first, for its normals (the full form: High,
        /// and phones at High). FogDetailCulling then lets pieces deep in the mist skip that draw.
        /// </summary>
        public static bool NormalsPrepass => _ambientOcclusion != null && _ambientOcclusion.isActive && !_aoFast &&
                                             (_aoSourceWas == null || Convert.ToInt32(_aoSourceWas) == 1);

        private static void SetFastAmbientOcclusion(bool fast)
        {
            _aoFast = false;
            if (_aoSettings == null)
            {
                _aoSettings = typeof(ScreenSpaceAmbientOcclusion).GetField("m_Settings", Internal)?.GetValue(_ambientOcclusion);
                _aoSource = _aoSettings?.GetType().GetField("Source", Internal);
                _aoAfterOpaque = _aoSettings?.GetType().GetField("AfterOpaque", Internal);
                _aoIntensity = _aoSettings?.GetType().GetField("Intensity", Internal);
                if (_aoSource == null || !_aoSource.FieldType.IsEnum || _aoAfterOpaque?.FieldType != typeof(bool) || _aoIntensity?.FieldType != typeof(float))
                { _aoSettings = null; return; }
                _aoSourceWas = _aoSource.GetValue(_aoSettings);
                _aoAfterOpaqueWas = _aoAfterOpaque.GetValue(_aoSettings);
                _aoIntensityWas = (float)_aoIntensity.GetValue(_aoSettings);
            }
            // Source 0 is Depth (1 is DepthNormals).
            _aoSource.SetValue(_aoSettings, fast ? Enum.ToObject(_aoSource.FieldType, 0) : _aoSourceWas);
            _aoAfterOpaque.SetValue(_aoSettings, fast || (bool)_aoAfterOpaqueWas);
            _aoIntensity.SetValue(_aoSettings, _aoIntensityWas * (fast ? PlayerSettingsData.FastAmbientOcclusionStrength : 1f));
            _aoFast = fast;
        }

        // Render scale, and on phones the 900p cap and Auto resolution on top. The editor's Game view keeps its own size
        // (Screen.SetResolution does nothing there), so the saved resolution's height caps how tall the world renders:
        // playing in the editor costs what the build would, and the Resolution row does something (not in batch runs,
        // whose review captures keep their own sizes).
        private static float PhoneRenderScale(bool phone) =>
            Data.renderScale * (phone ? PlayerSettingsData.PhoneResolutionScale(_appliedScreenHeight) * AutoScale
                : EditorGameView ? PlayerSettingsData.HeightScale(SavedResolution.y, _appliedScreenHeight) : 1f);

        private static bool EditorGameView => Application.isEditor && !Application.isBatchMode;

        /// <summary>Phones: sets Auto resolution's factor; only the world's render scale changes.</summary>
        public static void SetAutoScale(float scale)
        {
            AutoScale = Mathf.Clamp(scale, .1f, 1f);
            if (_pipeline != null && !DesktopDisplay) _pipeline.renderScale = PhoneRenderScale(true);
        }

        /// <summary>Re-applies the render cap when the screen height changes (split screen, a folding phone, a resized Game view).</summary>
        public static void FollowScreen()
        {
            if (_initialized && _pipeline != null && (!DesktopDisplay || EditorGameView) && Screen.height != _appliedScreenHeight) Apply();
            // Android can change the display refresh rate without resizing (battery saver / display settings).
            if (_initialized && !DesktopDisplay)
            {
                int target = PlayerSettingsData.TargetFrameRate(Data.frameLimit, true, Screen.currentResolution.refreshRateRatio.value);
                if (Application.targetFrameRate != target) Application.targetFrameRate = target;
            }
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
            if (_decals != null) _decals.SetActive(_decalsWereActive);
            _decals = null;
            _sceneNeedsDecalPass = true;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            _creatorLook = false;
            RenderPipelineManager.beginCameraRendering -= FollowAntiAliasing;
            if (_aoSettings != null)
            {
                _aoSource.SetValue(_aoSettings, _aoSourceWas); _aoAfterOpaque.SetValue(_aoSettings, _aoAfterOpaqueWas);
                _aoIntensity.SetValue(_aoSettings, _aoIntensityWas);
            }
            _aoSettings = null;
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
