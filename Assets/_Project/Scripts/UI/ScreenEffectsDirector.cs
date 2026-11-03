using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Owner-only post-processing that reacts to play: a hurt pulse, low-health desaturation, tunnel vision while the
    /// hunter is close or while hiding, a stun daze, and a speed stretch when sprinting. It is a high-priority global
    /// volume that only overrides the parameters it drives, offset from the scene's own grade, so exposure, bloom and
    /// tonemapping stay the scene's. Nothing here reads input or writes network state.
    /// </summary>
    public sealed class ScreenEffectsDirector : MonoBehaviour
    {
        private static readonly Color HurtTint = new Color(.42f, 0f, .02f);
        private const float SpottedFlashSeconds = 1.4f;
        private NetworkPlayerCharacter _player;
        private Volume _volume;
        private VolumeProfile _profile;
        private Vignette _vignette;
        private ChromaticAberration _chromatic;
        private LensDistortion _lens;
        private ColorAdjustments _color;
        private float _baseVignette, _baseSaturation, _baseChromatic, _baseLens, _nextBaseRefresh;
        private Color _baseVignetteColor = Color.black;
        private float _sinceDamage = 100f, _damageWeight;
        private ScreenFx _current;

        public ScreenFx Current => _current;
        public bool Applying => _volume != null && _volume.enabled;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>Review aid: when set, replaces the live inputs so a capture can hold one look steady.</summary>
        public ScreenFxInput? ReviewInput { get; set; }
#endif

        public static void Attach(NetworkPlayerCharacter player)
        {
            // Not parented to the avatar: visibility code re-layers avatar children, and the camera's volume mask must see this.
            var go = new GameObject("GameplayScreenEffects");
            DontDestroyOnLoad(go); // Lives as long as the avatar, which can outlive a scene load; LateUpdate cleans up.
            go.AddComponent<ScreenEffectsDirector>().Configure(player);
        }

        private void Configure(NetworkPlayerCharacter player)
        {
            _player = player;
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "GameplayScreenEffects";
            _vignette = _profile.Add<Vignette>();
            _vignette.intensity.overrideState = _vignette.color.overrideState = true;
            _chromatic = _profile.Add<ChromaticAberration>();
            _chromatic.intensity.overrideState = true;
            _lens = _profile.Add<LensDistortion>();
            _lens.intensity.overrideState = true;
            _color = _profile.Add<ColorAdjustments>();
            _color.saturation.overrideState = true;
            _volume = gameObject.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 100;
            _volume.sharedProfile = _profile;
            _volume.enabled = false;
            _player.CombatFeedbackReceived += OnFeedback;
        }

        private void OnFeedback(CombatFeedback feedback)
        {
            if (feedback.Kind != CombatFeedbackKind.Damage) return;
            _sinceDamage = 0f;
            _damageWeight = Mathf.Clamp01(feedback.Amount / 50f);
        }

        private void LateUpdate()
        {
            // A despawned avatar never comes back as the same owner view; a respawn attaches a fresh director.
            if (_player == null || !_player.IsSpawned) { Destroy(gameObject); return; }
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            _sinceDamage += dt;
            if (Time.unscaledTime >= _nextBaseRefresh) { _nextBaseRefresh = Time.unscaledTime + 2f; RefreshSceneGrade(); }

            var match = MatchStateNetwork.Instance;
            bool playing = match != null && match.IsSpawned && match.Phase.Value == MatchPhase.Playing;
            bool wanted = PlayerPrefs.GetInt(GameFeelRules.ScreenEffectsPreference, 1) != 0;
            ScreenFx target = default;
            if (playing && wanted)
            {
                bool alive = _player.IsAlive.Value;
                var role = _player.Role.Value;
                int maxHp = GameConfig.Instance != null ? GameConfig.Instance.survivorMaxHealth : 100;
                var director = StealthAudioDirector.Instance;
                target = GameFeelRules.Screen(new ScreenFxInput
                {
                    survivor = alive && role == PlayerRole.Survivor,
                    stunned = alive && _player.IsStunned.Value,
                    hidden = alive && _player.IsHidden.Value,
                    spectating = !alive || role == PlayerRole.Spectator,
                    healthFraction = maxHp > 0 ? (float)_player.Health.Value / maxHp : 1f,
                    sinceDamage = _sinceDamage,
                    damageWeight = _damageWeight,
                    speed = alive ? _player.SpeedFeel : 0f,
                    // Being chased narrows the view as much as the hunter breathing down your neck.
                    threat = Mathf.Max(director != null ? director.HeartbeatThreat : 0f,
                        role == PlayerRole.Survivor ? ChaseRules.Read(_player.ChaseHeat.Value) : 0f),
                    time = Time.unscaledTime,
                });
                // Diddy within feeling distance, seen or not: each heartbeat throbs red at the edge of the screen.
                float pulse = director != null && alive && role == PlayerRole.Survivor ? director.FeltPulse : 0f;
                if (pulse > 0f)
                {
                    target.redness = Mathf.Max(target.redness, .5f * pulse);
                    target.vignette += .14f * pulse;
                }
                // Diddy's X-ray: red closing in at the edges (no desaturation: that would grey out the glowing guests too).
                if (alive && role == PlayerRole.Hunter && _player.XRayOn)
                {
                    float fade = Mathf.Clamp01(_player.XRayRemaining.Value / .6f);
                    target.vignette += .2f * fade; target.redness = Mathf.Max(target.redness, .45f * fade);
                }
                // A guest his X-ray just found: a red flash at the edges as the warning lands.
                float spotted = Time.unscaledTime - _player.XRaySpottedAt;
                if (alive && role == PlayerRole.Survivor && spotted >= 0f && spotted < SpottedFlashSeconds)
                {
                    float k = 1f - spotted / SpottedFlashSeconds;
                    target.redness = Mathf.Max(target.redness, .8f * k); target.vignette += .24f * k;
                }
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (ReviewInput.HasValue) { var review = ReviewInput.Value; review.time = Time.unscaledTime; target = GameFeelRules.Screen(review); }
#endif
            // Snap in fast (hits read on the frame) and ease out slowly.
            _current.vignette = Approach(_current.vignette, target.vignette, dt);
            _current.redness = Approach(_current.redness, target.redness, dt);
            _current.chromatic = Approach(_current.chromatic, target.chromatic, dt);
            _current.distortion = Approach(_current.distortion, target.distortion, dt);
            _current.saturation = Approach(_current.saturation, target.saturation, dt);
            Apply();
        }

        private static float Approach(float current, float target, float dt)
        {
            float rate = Mathf.Abs(target) > Mathf.Abs(current) ? 18f : 3.5f;
            return Mathf.Lerp(current, target, 1f - Mathf.Exp(-rate * dt));
        }

        private void Apply()
        {
            bool idle = _current.vignette < .002f && _current.redness < .005f && _current.chromatic < .005f &&
                Mathf.Abs(_current.distortion) < .002f && Mathf.Abs(_current.saturation) < .25f;
            // Idle frames leave the scene grade completely untouched.
            _volume.enabled = !idle;
            if (idle) return;
            _vignette.intensity.value = Mathf.Clamp01(_baseVignette + _current.vignette);
            _vignette.color.value = Color.Lerp(_baseVignetteColor, HurtTint, Mathf.Clamp01(_current.redness) * .65f);
            _chromatic.intensity.value = Mathf.Clamp01(Mathf.Max(_baseChromatic, _current.chromatic));
            _lens.intensity.value = Mathf.Clamp(_baseLens + _current.distortion, -1f, 1f);
            _color.saturation.value = Mathf.Clamp(_baseSaturation + _current.saturation, -100f, 100f);
        }

        // The scene's own grade, from the highest-priority global volume that sets each parameter.
        private void RefreshSceneGrade()
        {
            _baseVignette = _baseSaturation = _baseChromatic = _baseLens = 0f;
            _baseVignetteColor = Color.black;
            float vignetteAt = float.MinValue, saturationAt = float.MinValue, chromaticAt = float.MinValue, lensAt = float.MinValue;
            foreach (var volume in FindObjectsByType<Volume>(FindObjectsSortMode.None))
            {
                if (volume == _volume || !volume.isActiveAndEnabled || !volume.isGlobal || volume.weight <= 0f) continue;
                var profile = volume.HasInstantiatedProfile() ? volume.profile : volume.sharedProfile;
                if (profile == null) continue;
                float priority = volume.priority;
                if (priority > vignetteAt && profile.TryGet(out Vignette vignette) && vignette.active && vignette.intensity.overrideState)
                {
                    vignetteAt = priority; _baseVignette = vignette.intensity.value;
                    _baseVignetteColor = vignette.color.overrideState ? vignette.color.value : Color.black;
                }
                if (priority > saturationAt && profile.TryGet(out ColorAdjustments color) && color.active && color.saturation.overrideState)
                { saturationAt = priority; _baseSaturation = color.saturation.value; }
                if (priority > chromaticAt && profile.TryGet(out ChromaticAberration chromatic) && chromatic.active && chromatic.intensity.overrideState)
                { chromaticAt = priority; _baseChromatic = chromatic.intensity.value; }
                if (priority > lensAt && profile.TryGet(out LensDistortion lens) && lens.active && lens.intensity.overrideState)
                { lensAt = priority; _baseLens = lens.intensity.value; }
            }
        }

        private void OnDestroy()
        {
            if (_player != null) _player.CombatFeedbackReceived -= OnFeedback;
            if (_profile != null) Destroy(_profile);
        }
    }
}
