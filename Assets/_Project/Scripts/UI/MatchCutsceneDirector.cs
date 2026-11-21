using System.Collections.Generic;
using Flint.WorldBuilder;
using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Plays the pre-match scene (CutsceneStoryboard) over the countdown, for this player's side, on this player's screen. Flint evaluates
    /// the camera and the blocking; this builds the cast and the props, keeps them on Flint's timeline, and cleans everything up. It takes
    /// the camera for the length of the scene and touches nothing else: no network object, no collider, no rule. A press skips it locally.
    /// </summary>
    [DefaultExecutionOrder(29000)]
    public sealed class MatchCutsceneDirector : MonoBehaviour
    {
        public static MatchCutsceneDirector Instance { get; private set; }
        /// <summary>The scene has the camera: the player's own camera leaves it alone (NetworkPlayerCharacter).</summary>
        public static bool OwnsCamera => Instance != null && Instance._script != null;

        private const string PrefKey = "ProjectHollywood.MatchCutscene";
        private static int _enabled = -1;
        /// <summary>The GAMEPLAY page's switch. Off, the match shows the briefing screen instead.</summary>
        public static bool EnabledPreference
        {
            get { if (_enabled < 0) _enabled = PlayerPrefs.GetInt(PrefKey, 1) != 0 ? 1 : 0; return _enabled != 0; }
            set { _enabled = value ? 1 : 0; PlayerPrefs.SetInt(PrefKey, _enabled); PlayerPrefs.Save(); }
        }

        /// <summary>
        /// Will this countdown get the scene? If not, the briefing screen has it. (A shorter countdown is an automated run; a map without
        /// staging keeps the briefing; a machine with nothing to draw on has no use for either.)
        /// </summary>
        public static bool Handles(MatchStateNetwork match) =>
            EnabledPreference && !SoloMatch.Practice && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null &&
            CutsceneStages.For(SceneManager.GetActiveScene().name) != null && match != null && match.IsSpawned && !match.IsHangout;

        private CutsceneScript _script;
        private CutsceneStage _stage;
        private FlintCinematicPlayer _player;
        private CutsceneHud _hud;
        private GameObject _stageRoot;
        private readonly Dictionary<string, CutscenePuppet> _puppets = new Dictionary<string, CutscenePuppet>();
        private readonly HashSet<Renderer> _hiddenBodies = new HashSet<Renderer>();
        private readonly List<Canvas> _hiddenCanvases = new List<Canvas>(), _overlays = new List<Canvas>();
        private readonly List<Light> _flashers = new List<Light>();
        private readonly List<(Renderer renderer, bool red)> _sirenGlows = new List<(Renderer, bool)>();
        private Texture2D _glowTexture;

        // Someone from the party standing right in front of the lens, or in the middle of the action, is only in the way for the length of that shot.
        private sealed class CrowdMember { public Transform at; public Renderer[] renderers; public bool hidden; }
        private readonly List<CrowdMember> _crowd = new List<CrowdMember>();
        private readonly List<(Vector3 from, Vector3 to)> _busy = new List<(Vector3, Vector3)>();
        private const float LensClearance = 3.5f, ActionClearance = 1.6f;
        // A lamp right beside the lens burns out the wall it's on. A film crew would flag it, so this does, for the length of the shot.
        private readonly List<(Light light, float intensity)> _practicals = new List<(Light, float)>();
        private const float PracticalClearance = 5f, PracticalDim = .3f;
        // Flashes, jolts and the rest age on the scene's clock, so pausing or rendering a frame at a time can't change how they look.
        private readonly List<(Light light, float born, float peak, float seconds)> _flashes = new List<(Light, float, float, float)>();
        private Transform _evidence;
        private GameObject _van;
        private RaidFlashVisual _vanFlash;
        private Light _key, _rim;
        private AudioSource _music;
        private Volume _volume;
        private VolumeProfile _profile;
        private DepthOfField _dof;
        private ColorAdjustments _color;
        private Material _ghostMaterial;
        private float _clock, _fadeBack, _joltAt = -10f, _ghostsAt = -1f, _nextBodyScan, _nextCanvasScan;
        private bool _skipped, _diddy, _deviceWasPad, _deviceWasTouch, _deviceWasPlayStation, _review;
        private int _shot = -1;
        private Camera _camera;
        private float _lastFade;

        private static readonly int GhostColor = Shader.PropertyToID("_Color"), GhostStrength = Shader.PropertyToID("_Strength");

        /// <summary>For tests and review tools.</summary>
        public bool Playing => _script != null;
        public float SceneClock => _clock;
        public float SceneLength => _script != null ? _script.Duration : 0f;
        public CutsceneHud Hud => _hud;
        public CutsceneScript Script => _script;
        public bool IsDiddyScene => _diddy;
        public int PuppetCount => _puppets.Count;
        /// <summary>How long building the cast and the props held the frame the scene started on.</summary>
        public float BuildMilliseconds { get; private set; }
        /// <summary>Set by a review tool in a batch run, where the screen has no real shape.</summary>
        public static float? ForcedAspect;
        /// <summary>Set by a review tool to see the scene with a particular character as the hero.</summary>
        public static int? ForcedHeroLook;

        private float ScreenAspect => ForcedAspect ?? (Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f);

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            Finish();
            if (Instance == this) Instance = null;
            if (_profile != null) Destroy(_profile);
            if (_ghostMaterial != null) Destroy(_ghostMaterial);
            if (_glowTexture != null) Destroy(_glowTexture);
            _hud?.Destroy();
        }

        private void LateUpdate()
        {
            if (_review)
            {
                HideOtherCanvases();
                return;
            }
            var match = MatchStateNetwork.Instance;
            bool countdown = match != null && match.IsSpawned && match.Phase.Value == MatchPhase.Countdown && !match.IsHangout;
            float timer = countdown ? match.PhaseTimer.Value : 0f;
            if (!countdown || timer <= MatchCutsceneRules.EndsAtTimer)
            {
                if (_script != null) Finish();
                if (!countdown) _skipped = false;
                FadeBack();
                return;
            }
            try
            {
                if (_script == null)
                {
                    if (_skipped || timer < MatchBriefingRules.MinimumCountdown || !Handles(match)) { FadeBack(); return; }
                    if (!Begin(MatchBriefingHud.LocalIsNextDiddy(match, NetworkPlayerCharacter.LocalPlayer))) { _skipped = true; return; }
                }
                if (_player == null || !_player.IsPlaying) { Finish(); return; }

                float target = Mathf.Max(0f, MatchCutsceneRules.SceneTime(timer, _script.Duration));
                _clock = MatchCutsceneRules.StepClock(_clock, target, Mathf.Min(Time.unscaledDeltaTime, .1f));
                Drive(Mathf.Min(_clock, _script.Duration), Mathf.CeilToInt(timer), Time.unscaledDeltaTime);
                bool menu = PlayerMenuUI.IsOpen;
                _hud.Show(!menu);
                if (!menu) { HideOtherCanvases(); if (_clock > .5f && SkipPressed()) { _skipped = true; Finish(); FadeBack(); } }
            }
            catch (System.Exception error)
            {
                // The scene is dressing, never part of the rules. If it breaks, the match carries on without it.
                Abandon(error);
            }
        }

        // A scene that threw would otherwise be rebuilt and fail again every frame of the countdown, or sit on the camera and the HUD.
        private void Abandon(System.Exception error)
        {
            Debug.LogException(error);
            _skipped = true;
            try { Finish(); }
            catch (System.Exception again) { Debug.LogException(again); }
            FadeBack();
        }

        private static bool SkipPressed()
        {
            var pad = Gamepad.current; var kb = Keyboard.current; var mouse = Mouse.current; var touch = Touchscreen.current;
            return GameControls.Pressed(pad?.buttonSouth) || GameControls.Pressed(kb?.spaceKey) || GameControls.Pressed(kb?.enterKey) ||
                   GameControls.Pressed(mouse?.leftButton) || GameControls.Pressed(touch?.primaryTouch.press);
        }

        // ------------------------------------------------------------------------------------------------ the scene's life

        private bool Begin(bool diddy)
        {
            _camera = Camera.main;
            _stage = CutsceneStages.For(SceneManager.GetActiveScene().name);
            if (_camera == null || _stage == null) return false;
            float buildStarted = Time.realtimeSinceStartup;
            _diddy = diddy;
            _script = CutsceneStoryboard.Build(_stage, diddy, Ground);
            _stageRoot = new GameObject("Match cutscene stage");
            BuildCast();
            BuildProps();
            BuildLights();
            BuildLens();
            if (_hud == null) _hud = new CutsceneHud(transform);
            _hud.Restart();
            RefreshWords(true);
            _hud.SetPicture(MatchCutsceneRules.PictureHeight(ScreenAspect));
            _hud.Show(true);
            if (_player == null)
            {
                _player = gameObject.AddComponent<FlintCinematicPlayer>();
                _player.CueReached += OnCue;
                _player.FrameEvaluated += OnFrame;
            }
            _player.sequence = _script.sequence;
            _player.targetCamera = _camera;
            _player.letterbox = false; _player.drawFadeOverlay = false; _player.restoreCameraOnStop = true; _player.useUnscaledTime = true;
            _clock = 0f; _shot = -1; _joltAt = -10f; _ghostsAt = -1f;
            _player.Play();
            _player.Pause();
            // Someone who arrives part-way through picks it up from there, without every sound so far going off at once.
            if (!_review && MatchStateNetwork.Instance != null)
            {
                float already = MatchCutsceneRules.SceneTime(MatchStateNetwork.Instance.PhaseTimer.Value, _script.Duration);
                if (already > .25f) { _clock = Mathf.Min(already, _script.Duration); _player.Seek(_clock, false); }
            }
            HideBodies();
            _nextBodyScan = Time.unscaledTime + 1f;
            _nextCanvasScan = 0f;
            FindCrowd();
            PartyMusicDirector.DuckTo = .2f;
            BuildMilliseconds = (Time.realtimeSinceStartup - buildStarted) * 1000f;
            return _player.IsPlaying;
        }

        private void Drive(float t, int seconds, float dt)
        {
            _player.Seek(t, true);
            RefreshWords(false);
            int shot = _player.CurrentShotIndex;
            if (shot != _shot)
            {
                _shot = shot;
                // A cut shouldn't smear the last shot into this one, or start this one from an old exposure.
                if (_camera.TryGetComponent<UniversalAdditionalCameraData>(out var data)) data.resetHistory = true;
                if (shot >= 0 && shot < _script.sequence.shots.Count)
                {
                    if (_color != null) _color.postExposure.value = Exposure(_script.sequence.shots[shot].id);
                    ClearTheShot(shot);
                }
            }
            foreach (var puppet in _puppets.Values) puppet.SetVisible(false);
            foreach (var a in _script.appearances)
            {
                if (a.shot != shot || !_puppets.TryGetValue(a.role, out var puppet)) continue;
                var actor = FlintCinematicEvaluation.FindActor(_script.sequence, a.actorId);
                if (actor == null) continue;
                puppet.SetVisible(true);
                FlintCinematicEvaluation.ActorPose(_script.sequence, actor, t, out Vector3 position, out Quaternion rotation);
                puppet.Place(position, rotation);
                puppet.Pose(t, a.phoneUp);
            }
            Lights(t, dt);
            Ghosts(t);
            bool sirens = !_diddy && shot == _script.stepShots[2];
            // Only in its own shot: its lettering isn't fogged, so it'd hang in the distance of a shot down the same street.
            if (_van != null && _van.activeSelf != sirens) _van.SetActive(sirens);
            if (_vanFlash != null) _vanFlash.DriveAt(t, sirens);
            foreach (var light in _flashers) if (light != null) light.enabled = sirens && SirenOn(t, light.color.r > .5f);
            foreach (var (glow, red) in _sirenGlows) if (glow != null) glow.enabled = sirens && SirenOn(t, red);
            _hud.SetPicture(MatchCutsceneRules.PictureHeight(ScreenAspect));
            _hud.Evaluate(_script, t, _lastFade, seconds, dt);
            if (_music != null && _music.isPlaying) _music.volume = Mathf.MoveTowards(_music.volume, MusicLevel(), dt / .6f);
            if (Time.unscaledTime >= _nextBodyScan) { _nextBodyScan = Time.unscaledTime + 1f; HideBodies(); }
        }

        private void Finish()
        {
            if (_script == null) return;
            var sequence = _script.sequence;
            _script = null;   // the camera is the player's again from here, whatever the tidy-up below does
            _shot = -1;
            try
            {
                if (_player != null && _player.IsPlaying) _player.Stop();
                if (_player != null) _player.sequence = null;
                foreach (var puppet in _puppets.Values) puppet.Destroy();
                _puppets.Clear();
                if (_stageRoot != null) Destroy(_stageRoot);
                _flashers.Clear(); _flashes.Clear(); _sirenGlows.Clear(); _evidence = null; _van = null; _vanFlash = null;
                foreach (var material in _ownedMaterials) if (material != null) Destroy(material);
                _ownedMaterials.Clear();
                if (_key != null) _key.enabled = false;
                if (_rim != null) _rim.enabled = false;
                if (_volume != null) _volume.enabled = false;
                if (_music != null) _music.Stop();
                // Blood from the scene isn't on the floor when the match starts.
                BloodDecals.Clear();
                if (sequence != null) Destroy(sequence);
            }
            finally
            {
                // What the scene borrowed from the match (the party, the lamps, the bodies, the HUD) goes back even if the tidy-up threw.
                foreach (var member in _crowd) ShowMember(member, true);
                _crowd.Clear();
                foreach (var (light, intensity) in _practicals) if (light != null) light.intensity = intensity;
                _practicals.Clear();
                PartyMusicDirector.DuckTo = 1f;
                foreach (var renderer in _hiddenBodies) if (renderer != null) renderer.forceRenderingOff = false;
                _hiddenBodies.Clear();
                RestoreCanvases();
                _overlays.Clear();
                _fadeBack = 1f;
            }
        }

        // Up from black onto the player's own camera, ready for the 3-2-1.
        private void FadeBack()
        {
            if (_hud == null || !_hud.Active) return;
            if (_fadeBack <= 0f) { _hud.Show(false); return; }
            _fadeBack -= Time.unscaledDeltaTime / MatchCutsceneRules.FadeBackSeconds;
            _hud.FadeOnly(Mathf.Clamp01(_fadeBack));
        }

        // ------------------------------------------------------------------------------------------------ what Flint calls

        private void OnFrame(FlintCinematicSample sample)
        {
            if (_camera == null) return;
            _lastFade = sample.fadeOpacity;
            float height = MatchCutsceneRules.PictureHeight(ScreenAspect);
            _camera.aspect = ScreenAspect;
            _camera.fieldOfView = MatchCutsceneRules.WidenedFov(sample.fieldOfView, height);
            _camera.nearClipPlane = .08f;
            float jolt = 1f - (sample.sequenceTime - _joltAt) / .28f;
            if (jolt > 0f && jolt <= 1f)
            {
                float k = jolt * jolt, n = sample.sequenceTime * 31f;
                _camera.transform.rotation *= Quaternion.Euler((Mathf.PerlinNoise(n, 2.1f) - .5f) * 7f * k, (Mathf.PerlinNoise(5.3f, n) - .5f) * 7f * k, (Mathf.PerlinNoise(n, 8.9f) - .5f) * 5f * k);
            }
            if (_dof != null) Focus(sample);
        }

        private void OnCue(FlintCinematicCue cue)
        {
            string value = cue.value;
            if (cue.kind != FlintCinematicCueKind.Event || string.IsNullOrEmpty(value)) return;
            if (value.StartsWith(CutsceneStoryboard.ClipPrefix) || value == CutsceneStoryboard.AxeCue) return;
            if (value.StartsWith(CutsceneStoryboard.SfxPrefix))
            {
                if (System.Enum.TryParse(value.Substring(CutsceneStoryboard.SfxPrefix.Length), out SoundCue sound)) AudioManager.Instance?.Play2D(sound, cue.blendSeconds);
                return;
            }
            switch (value)
            {
                case CutsceneStoryboard.Music: StartMusic(); break;
                case CutsceneStoryboard.Flash:
                    Pop(cue.position, 34f, 12f, .2f, new Color(1f, .98f, .92f));
                    _hud.FlashWhite(.55f, _clock);
                    break;
                case CutsceneStoryboard.Blood: CombatImpactEffects.Play(ImpactEffectKind.AxeHit, cue.position, Vector3.right); break;
                case CutsceneStoryboard.Jolt: _joltAt = _clock; break;
                case CutsceneStoryboard.Collapse: BringDownEvidence(cue.position); break;
                case CutsceneStoryboard.Smoke:
                    FedsSmokePresenter.Cloud(_stageRoot.transform, cue.position).Play(true);
                    Pop(cue.position, 60f, 24f, .35f, new Color(1f, .85f, .65f));
                    _hud.FlashWhite(.4f, _clock);
                    break;
                case CutsceneStoryboard.XRay:
                    XRayVision.Pulse(cue.position);
                    _ghostsAt = _clock;
                    break;
            }
        }

        private void BringDownEvidence(Vector3 at)
        {
            if (_evidence != null)
            {
                var collapse = _evidence.gameObject.AddComponent<EvidenceCollapse>();
                collapse.Begin(_evidence.localScale);
            }
            CombatImpactEffects.Play(ImpactEffectKind.BatStun, at, Vector3.right);
        }

        // ------------------------------------------------------------------------------------------------ cast, props, lights

        private void BuildCast()
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            int look = ForcedHeroLook ?? (local != null && local.IsSpawned ? local.SurvivorLook.Value : PlayerProgressLook());
            foreach (var role in _script.cast)
            {
                CutscenePuppet puppet;
                if (role.diddy) puppet = CutscenePuppet.Diddy(_stageRoot.transform, role.key);
                else puppet = CutscenePuppet.Guest(_stageRoot.transform, role.key, CutsceneStoryboard.LookFor(role.key, look));
                if (puppet == null || !puppet.Valid) { puppet?.Destroy(); continue; }
                if (role.phone) puppet.GivePhone();
                if (role.ghost) puppet.BecomeGhost(GhostMaterial());
                puppet.Learn(_script.sequence, role.key);
                puppet.SetVisible(false);
                _puppets[role.key] = puppet;
            }
        }

        private static int PlayerProgressLook() => ProjectHollywood.Progression.PlayerProgress.PlayableSurvivor;

        private Material GhostMaterial()
        {
            if (_ghostMaterial != null) return _ghostMaterial;
            var source = Resources.Load<Material>("Vfx/XRaySilhouette");
            if (source != null) _ghostMaterial = new Material(source) { name = "Cutscene X-ray" };
            else
            {
                var shader = Shader.Find("ProjectHollywood/X-ray silhouette");
                if (shader != null) _ghostMaterial = new Material(shader) { name = "Cutscene X-ray" };
            }
            // Solid, so it holds its colour against a sunlit wall (the match's own is fainter, to see what's behind it).
            if (_ghostMaterial != null) _ghostMaterial.SetFloat("_Fill", .85f);
            return _ghostMaterial;
        }

        private void Ghosts(float t)
        {
            float strength = _ghostsAt < 0f ? 0f : Mathf.Clamp01((t - _ghostsAt) / .25f) * (.85f + .15f * Mathf.Sin(t * 9f));
            foreach (var role in _script.cast)
                if (role.ghost && _puppets.TryGetValue(role.key, out var puppet))
                    puppet.GhostStrength(GhostColor, GhostStrength, XRayVision.HotColour, strength);
        }

        private void BuildProps()
        {
            foreach (var prop in _script.props)
            {
                switch (prop.kind)
                {
                    case CutsceneProp.Kind.Evidence:
                        var evidence = EvidenceModels.BuildWorld(prop.item, _stageRoot.transform);
                        evidence.SetPositionAndRotation(prop.at, Quaternion.Euler(0f, prop.yaw, 0f));
                        _evidence = evidence;
                        break;
                    case CutsceneProp.Kind.Starlink:
                        var dish = ReceiptWorldPresenter.BuildStarlink(_stageRoot.transform);
                        dish.SetPositionAndRotation(prop.at, Quaternion.Euler(0f, prop.yaw, 0f));
                        break;
                    case CutsceneProp.Kind.RaidVan:
                        BuildVan(prop.at, prop.yaw);
                        break;
                }
            }
        }

        // The Feds' van the other side of the gate, angled diagonally with perimeter flares & floodlight through the smoke.
        private void BuildVan(Vector3 at, float yaw)
        {
            var van = ReceiptWorldPresenter.BuildRaidVan(_stageRoot.transform);
            van.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            _van = van.gameObject;
            _vanFlash = van.GetComponent<RaidFlashVisual>();

            if (_stage != null)
            {
                Vector3 outward = Quaternion.Euler(0f, _stage.gate.yaw, 0f) * Vector3.forward;
                Vector3 inward = -outward;
                Vector3 along = Vector3.Cross(Vector3.up, inward);
                Vector3 gateSpot = _stage.gate.World(0f, 0f, 3.8f);
                gateSpot.y = Ground(gateSpot);
                FbiRaidVisuals.BuildRaidPerimeter(van, gateSpot, inward, along, _vanFlash, null, _flashers, compactForCutscene: true);
            }

            // The smoke doesn't take light, so the sirens reach it as two roof-level glows through the haze without washing out the van body.
            var facing = Quaternion.Euler(0f, yaw - 90f, 0f);
            SirenGlow(at + facing * new Vector3(-2.6f, 3.35f, -3.1f), facing, new Color(1f, .10f, .07f, .46f), true);
            SirenGlow(at + facing * new Vector3(2.6f, 3.35f, -3.1f), facing, new Color(.10f, .32f, 1f, .52f), false);
            for (int i = 0; i < 4; i++)
            {
                var light = new GameObject("Flasher").AddComponent<Light>();
                light.transform.SetParent(van, false);
                light.transform.localPosition = new Vector3(i % 2 == 0 ? -.68f : .68f, 2.75f, 1.02f - (i < 2 ? 0f : 3.45f));
                light.type = LightType.Point; light.range = 20f; light.intensity = 9f; light.shadows = LightShadows.None;
                light.color = i % 2 == 0 ? new Color(1f, .1f, .1f) : new Color(.15f, .35f, 1f);
                _flashers.Add(light);
            }
        }

        private readonly List<Material> _ownedMaterials = new List<Material>();

        private static bool SirenOn(float t, bool red) => Mathf.Repeat(t * 3.2f + (red ? 0f : .5f), 1f) < .5f;

        private void SirenGlow(Vector3 at, Quaternion facing, Color color, bool red)
        {
            var source = Resources.Load<Material>("Vfx/Vfx_FlashHot");
            if (source == null) return;
            if (_glowTexture == null) _glowTexture = RadialGlow(64);
            var material = new Material(source) { name = "Cutscene siren glow", renderQueue = 3100 };
            material.SetTexture("_BaseMap", _glowTexture);
            material.SetColor("_BaseColor", color);
            _ownedMaterials.Add(material);
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Siren glow";
            Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(_stageRoot.transform, false);
            quad.transform.SetPositionAndRotation(at, facing);
            quad.transform.localScale = new Vector3(15f, 7f, 1f);
            var renderer = quad.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.enabled = false;
            _sirenGlows.Add((renderer, red));
        }

        private static Texture2D RadialGlow(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Cutscene glow", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            float middle = (size - 1) * .5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Clamp01(Mathf.Sqrt((x - middle) * (x - middle) + (y - middle) * (y - middle)) / middle);
                    float falloff = (1f - d * d) * (1f - d * d);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(falloff * 255f));
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private void BuildLights()
        {
            if (_key == null)
            {
                _key = new GameObject("Cutscene key").AddComponent<Light>();
                _key.transform.SetParent(transform, false);
                _key.type = LightType.Spot; _key.spotAngle = 60f; _key.innerSpotAngle = 30f; _key.range = 12f; _key.shadows = LightShadows.None;
                _rim = new GameObject("Cutscene rim").AddComponent<Light>();
                _rim.transform.SetParent(transform, false);
                _rim.type = LightType.Spot; _rim.spotAngle = 55f; _rim.innerSpotAngle = 30f; _rim.range = 12f; _rim.shadows = LightShadows.None;
            }
            _key.enabled = _rim.enabled = RuntimePlayerSettings.DesktopDisplay || _stage.night;
            _key.color = _stage.night ? new Color(1f, .9f, .78f) : new Color(1f, .97f, .9f);
            _key.intensity = _stage.night ? 11f : 2f;
            _rim.color = _diddy ? new Color(1f, .3f, .18f) : new Color(.45f, .8f, 1f);
            _rim.intensity = _stage.night ? 16f : 6f;
        }

        // A key from beside the lens and a rim from behind the subject, moved with each shot's subject: lifts the character off the map.
        private void Lights(float t, float dt)
        {
            for (int i = _flashes.Count - 1; i >= 0; i--)
            {
                var flash = _flashes[i];
                float age = (t - flash.born) / flash.seconds;
                if (flash.light == null || age >= 1f)
                {
                    if (flash.light != null) Destroy(flash.light.gameObject);
                    _flashes.RemoveAt(i);
                    continue;
                }
                flash.light.intensity = flash.peak * (1f - age) * (1f - age);
            }
            if (_key == null || !_key.enabled) return;
            var sample = _player.CurrentSample;
            Vector3 subject = sample.subjectPosition + Vector3.up * 1.25f;
            Vector3 lens = _camera.transform.position;
            Vector3 away = Vector3.ProjectOnPlane(subject - lens, Vector3.up);
            if (away.sqrMagnitude < .01f) return;
            away.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, away);
            _key.transform.position = subject - away * 3.2f + side * 1.4f + Vector3.up * 1.2f;
            _key.transform.rotation = Quaternion.LookRotation(subject - _key.transform.position);
            _rim.transform.position = subject + away * 2.6f - side * 1.1f + Vector3.up * 1.6f;
            _rim.transform.rotation = Quaternion.LookRotation(subject - _rim.transform.position);
        }

        private void Pop(Vector3 at, float peak, float range, float seconds, Color color)
        {
            var light = new GameObject("Cutscene flash").AddComponent<Light>();
            light.transform.SetParent(_stageRoot != null ? _stageRoot.transform : transform, false);
            light.transform.position = at;
            light.type = LightType.Point; light.range = range; light.intensity = peak; light.color = color; light.shadows = LightShadows.None;
            _flashes.Add((light, _clock, peak, seconds));
        }

        // The scene's grade, and a soft background on a real screen (a phone keeps its fill rate).
        private void BuildLens()
        {
            if (_volume == null)
            {
                _profile = ScriptableObject.CreateInstance<VolumeProfile>();
                _profile.name = "Match cutscene";
                if (RuntimePlayerSettings.DesktopDisplay)
                {
                    _dof = _profile.Add<DepthOfField>();
                    _dof.mode.overrideState = _dof.gaussianStart.overrideState = _dof.gaussianEnd.overrideState = _dof.gaussianMaxRadius.overrideState = _dof.highQualitySampling.overrideState = true;
                    _dof.mode.value = DepthOfFieldMode.Off;
                }
                _color = _profile.Add<ColorAdjustments>();
                _color.postExposure.overrideState = true;
                var vignette = _profile.Add<Vignette>();
                vignette.intensity.overrideState = vignette.smoothness.overrideState = true;
                vignette.intensity.value = .3f; vignette.smoothness.value = .45f;
                var go = new GameObject("Match cutscene volume");
                go.transform.SetParent(transform, false);
                _volume = go.AddComponent<Volume>();
                _volume.isGlobal = true; _volume.priority = 120f; _volume.sharedProfile = _profile;
            }
            _volume.enabled = true;
            if (_color != null)
            {
                _color.postExposure.value = Exposure("opening");
                _color.contrast.overrideState = !float.IsNaN(_stage.contrast);
                if (_color.contrast.overrideState) _color.contrast.value = _stage.contrast;
                _color.saturation.overrideState = !float.IsNaN(_stage.saturation);
                if (_color.saturation.overrideState) _color.saturation.value = _stage.saturation;
            }
        }

        // A phone's light budget lets fewer of the map's lamps reach each thing, so the same grade comes out darker than a PC's.
        private float Exposure(string shotId) => _stage.ExposureFor(shotId) + (RuntimePlayerSettings.DesktopDisplay ? 0f : .35f);

        private void Focus(FlintCinematicSample sample)
        {
            bool wide = sample.shotIndex == 0;
            _dof.mode.value = wide ? DepthOfFieldMode.Off : DepthOfFieldMode.Gaussian;
            if (wide) return;
            float distance = Mathf.Max(.5f, Vector3.Distance(_camera.transform.position, sample.subjectPosition + Vector3.up));
            _dof.gaussianStart.value = distance + 3f;
            _dof.gaussianEnd.value = distance + 14f;
            _dof.gaussianMaxRadius.value = 1.1f;
            _dof.highQualitySampling.value = true;
        }

        private void StartMusic()
        {
            var clip = Resources.Load<AudioClip>("Audio/Music/ChaseTheme");
            if (clip == null) return;
            if (_music == null)
            {
                _music = gameObject.AddComponent<AudioSource>();
                _music.playOnAwake = false; _music.loop = false; _music.spatialBlend = 0f; _music.ignoreListenerPause = false;
            }
            _music.clip = clip;
            _music.time = Mathf.Min(MusicStart, clip.length - 1f);
            _music.volume = 0f;
            _music.Play();
        }

        // The theme's first big hit is at 12.26 s: started here, it lands as the title does.
        private const float MusicStart = 11.61f;
        private float MusicLevel()
        {
            float end = _script != null ? Mathf.Clamp01((_script.Duration - _clock) / .5f) : 0f;
            return .62f * end;
        }

        // ------------------------------------------------------------------------------------------------ keeping out of the way

        private static float Ground(Vector3 at)
        {
            // From about knee height above a step: never up onto an awning or a car roof over the spot.
            var from = new Vector3(at.x, at.y + 1.7f, at.z);
            if (Physics.Raycast(from, Vector3.down, out var hit, 9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return hit.point.y;
            return at.y;
        }

        // Who's really there is standing at their spawn: they'd be in the scene as well as their copy.
        private void HideBodies()
        {
            foreach (var actor in NetworkPlayerCharacter.MechanicsActors)
            {
                if (actor == null) continue;
                foreach (var renderer in actor.GetComponentsInChildren<Renderer>(true))
                    if (_hiddenBodies.Add(renderer)) renderer.forceRenderingOff = true;
            }
        }

        private void FindCrowd()
        {
            _crowd.Clear();
            foreach (var npc in FindObjectsByType<AmbientNpc>(FindObjectsSortMode.None))
                _crowd.Add(new CrowdMember { at = npc.transform, renderers = npc.GetComponentsInChildren<Renderer>(true) });
            _practicals.Clear();
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light.type == LightType.Directional || light.transform.IsChildOf(transform) || light.transform.IsChildOf(_stageRoot.transform)) continue;
                _practicals.Add((light, light.intensity));
            }
        }

        private static void ShowMember(CrowdMember member, bool show)
        {
            if (member.hidden != show) return;
            member.hidden = !show;
            foreach (var renderer in member.renderers) if (renderer != null) renderer.forceRenderingOff = !show;
        }

        private void ClearTheShot(int shot)
        {
            var sequence = _script.sequence;
            var s = sequence.shots[shot];
            float from = FlintCinematicEvaluation.ShotStart(sequence, shot), until = from + FlintCinematicEvaluation.ShotDuration(s);
            _busy.Clear();
            foreach (var a in _script.appearances)
            {
                if (a.shot != shot) continue;
                var actor = FlintCinematicEvaluation.FindActor(sequence, a.actorId);
                if (actor == null) continue;
                FlintCinematicEvaluation.ActorPose(sequence, actor, from, out Vector3 start, out Quaternion _);
                FlintCinematicEvaluation.ActorPose(sequence, actor, until, out Vector3 end, out Quaternion _);
                _busy.Add((start, end));
            }
            foreach (var prop in _script.props) _busy.Add((prop.at, prop.at));
            foreach (var member in _crowd)
            {
                if (member.at == null) continue;
                Vector3 at = member.at.position;
                bool inTheWay = MatchCutsceneRules.GroundDistanceToPath(at, s.cameraStartPosition, s.cameraEndPosition) < LensClearance;
                for (int i = 0; i < _busy.Count && !inTheWay; i++)
                    inTheWay = MatchCutsceneRules.GroundDistanceToPath(at, _busy[i].from, _busy[i].to) < ActionClearance;
                ShowMember(member, !inTheWay);
            }
            foreach (var (light, intensity) in _practicals)
            {
                if (light == null) continue;
                bool close = MatchCutsceneRules.GroundDistanceToPath(light.transform.position, s.cameraStartPosition, s.cameraEndPosition) < PracticalClearance;
                light.intensity = close ? intensity * PracticalDim : intensity;
            }
        }

        // Every other HUD stays off for the scene (they switch themselves on each frame, so this runs after them). The list of them is
        // looked at twice a second, for one that's only just been made.
        private void HideOtherCanvases()
        {
            if (Time.unscaledTime >= _nextCanvasScan)
            {
                _nextCanvasScan = Time.unscaledTime + .5f;
                foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                {
                    if (_hud != null && canvas == _hud.Canvas) continue;
                    if (canvas.isRootCanvas && canvas.renderMode == RenderMode.ScreenSpaceOverlay && canvas.sortingOrder < 100 && !_overlays.Contains(canvas)) _overlays.Add(canvas);
                }
            }
            foreach (var canvas in _overlays)
            {
                if (canvas == null || !canvas.enabled) continue;
                canvas.enabled = false;
                if (!_hiddenCanvases.Contains(canvas)) _hiddenCanvases.Add(canvas);
            }
        }

        private void RestoreCanvases()
        {
            foreach (var canvas in _hiddenCanvases) if (canvas != null) canvas.enabled = true;
            _hiddenCanvases.Clear();
        }

        // The words name this player's buttons, and follow them if they pick up a different device.
        private void RefreshWords(bool force)
        {
            bool pad = GameControls.UsingController, touch = TouchControls.Active, ps = GameControls.PlayStation;
            if (!force && pad == _deviceWasPad && touch == _deviceWasTouch && ps == _deviceWasPlayStation) return;
            _deviceWasPad = pad; _deviceWasTouch = touch; _deviceWasPlayStation = ps;
            var words = _diddy
                ? MatchCutsceneRules.ForDiddy(_stage, GameControls.XRayLabel, GameControls.AttackLabel, GameControls.FireLabel, GameControls.LockOnLabel,
                    pad ? MatchCutsceneRules.PadStrikes(GameControls.AttackLabel, GameControls.FireLabel, GameControls.LockOnLabel) : MatchCutsceneRules.OtherStrikes(GameControls.AttackLabel))
                : MatchCutsceneRules.ForGuest(_stage, GameControls.InteractLabel);
            _hud.SetWords(words, _diddy, GameControls.Hint(GameControls.South, "TAP", "SPACE"));
        }

        // ------------------------------------------------------------------------------------------------ review tools

        /// <summary>Starts the scene for a side without the match's clock, for a tool that wants to step through it.</summary>
        public bool ReviewBegin(bool diddy)
        {
            if (_script != null) Finish();
            _review = true;
            return Begin(diddy);
        }

        public void ReviewAt(float t, float dt)
        {
            if (_script == null) return;
            _clock = t;
            Drive(t, Mathf.CeilToInt(MatchCutsceneRules.EndsAtTimer + _script.Duration - t), dt);
            HideOtherCanvases();
        }

        public void ReviewEnd()
        {
            Finish();
            _review = false;
            _fadeBack = 0f;
            _hud?.Show(false);
        }
    }
}
