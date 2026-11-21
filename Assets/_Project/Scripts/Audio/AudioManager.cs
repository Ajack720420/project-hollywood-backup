using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace ProjectHollywood.Audio
{
    public enum SoundCue
    {
        UiClick = 0,
        CountdownBeep = 1,
        RoundHorn = 2,
        DoorToggle = 3,
        HideEnterExit = 4,
        HidingSpotPing = 5,
        MeleeSwing = 6,
        MeleeHit = 7,
        BatStunHit = 8,
        BabyOilThrow = 9,
        BabyOilSplash = 10,
        ItemPickup = 11,
        HealUse = 12,
        AbilityActivate = 13,
        PlayerEliminated = 14,
        Footstep = 15,
        Heartbeat = 16,
        Ringtone = 17,
        Siren = 18,
        Shout = 19,
        Explosion = 20,
        Leak = 21,
        Shred = 22,
        Dial = 23,
        CameraFlash = 24,
        AirHorn = 25,
        DoorClose = 26,
        FlashlightClick = 27,
        GoreImpact = 28,
        BarricadeCrash = 29,
        Launch = 30,
        BodySlam = 31,
        // Quality-of-life cues, heard only by the local player: an ability back from its wait, and a teammate's ping.
        AbilityReady = 32,
        TeamPing = 33,
        TeamPingDanger = 34,
        // Diddy's X-ray (XRayRules): a falling sonar sweep, heard around him.
        XRay = 35,
        // Power-up and pickup cues (2026-11-04 redesign): each has its own recorded-style sound under Resources/Audio/Sfx.
        CloakOn = 36,
        CloakOff = 37,
        PinkRush = 38,
        EnergyDrink = 39,
        PowerCaseOpen = 40,
        SwitchEngage = 41,
        MonitorsOn = 42,
        HelmetEquip = 43,
        JugSlosh = 44,
        SpatulaGrab = 45
    }

    /// <summary>
    /// Procedural audio generator and spatial 3D/2D cue player.
    /// Replaces non-transferable Unreal .uasset sound waves with deterministic runtime AudioClips
    /// so every gameplay interaction, hiding noise timer, and combat event has immediate audio feedback.
    /// </summary>
    public partial class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        private const float DefaultMasterVolume = 0.65f;
        [SerializeField, FormerlySerializedAs("masterVolume"), Range(0f, 1f)]
        private float _masterVolume = DefaultMasterVolume;
        private float _appliedMasterVolume = -1f;

        public float masterVolume
        {
            get => _masterVolume;
            set
            {
                _masterVolume = float.IsNaN(value) ? DefaultMasterVolume : Mathf.Clamp01(value);
                if (Instance != this) return;
                AudioListener.volume = _appliedMasterVolume = _masterVolume;
            }
        }

        private AudioSource _uiSource;
        private NightAmbienceDirector _nightAmbience;
        private readonly Dictionary<SoundCue, AudioClip> _clips = new Dictionary<SoundCue, AudioClip>();
        private readonly Dictionary<SoundCue, double> _cueReadyAt = new Dictionary<SoundCue, double>();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            masterVolume = PlayerPrefs.GetFloat("MasterVolume", masterVolume);

            _uiSource = gameObject.AddComponent<AudioSource>();
            _uiSource.spatialBlend = 0f;
            _uiSource.playOnAwake = false;

            BuildProceduralClips();
            TrackGeneratedBaseClips();
            LoadSampleVariants();
            _nightAmbience = gameObject.AddComponent<NightAmbienceDirector>();
            gameObject.AddComponent<PartyMusicDirector>();
        }

        private void LateUpdate()
        {
            // Unity's inspector edits the serialized field directly.
            if (_masterVolume != _appliedMasterVolume && Instance == this) masterVolume = _masterVolume;
        }

        private void BuildProceduralClips()
        {
            _clips[SoundCue.UiClick] = CreateToneClip("UiClick", 0.07f, 660f, 880f, false);
            _clips[SoundCue.CountdownBeep] = CreateToneClip("CountdownBeep", 0.14f, 520f, 520f, false);
            _clips[SoundCue.RoundHorn] = CreateToneClip("RoundHorn", 0.55f, 220f, 165f, true);
            _clips[SoundCue.DoorToggle] = CreateToneClip("DoorToggle", 0.28f, 180f, 110f, true);
            _clips[SoundCue.DoorClose] = CreateToneClip("DoorClose", 0.24f, 150f, 95f, true);
            _clips[SoundCue.FlashlightClick] = CreateToneClip("FlashlightClick", 0.05f, 1900f, 1300f, true);
            _clips[SoundCue.HideEnterExit] = CreateToneClip("HideEnterExit", 0.22f, 260f, 190f, true);
            _clips[SoundCue.HidingSpotPing] = CreateToneClip("HidingSpotPing", 0.40f, 740f, 510f, false);
            _clips[SoundCue.MeleeSwing] = CreateToneClip("MeleeSwing", 0.16f, 320f, 120f, true);
            _clips[SoundCue.MeleeHit] = CreateToneClip("MeleeHit", 0.24f, 150f, 75f, true);
            _clips[SoundCue.GoreImpact] = CreateToneClip("GoreImpact", 0.2f, 120f, 60f, true);
            _clips[SoundCue.BarricadeCrash] = CreateToneClip("BarricadeCrash", 0.5f, 110f, 45f, true);
            // A cartoon launch: a rising whoop under a big noisy thump, and the flat slap of a body hitting the ground.
            _clips[SoundCue.Launch] = CreateToneClip("Launch", 0.62f, 140f, 1100f, true);
            _clips[SoundCue.BodySlam] = CreateToneClip("BodySlam", 0.22f, 120f, 38f, true);
            _clips[SoundCue.BatStunHit] = CreateToneClip("BatStunHit", 0.38f, 440f, 180f, true);
            _clips[SoundCue.BabyOilThrow] = CreateToneClip("BabyOilThrow", 0.18f, 380f, 220f, false);
            _clips[SoundCue.BabyOilSplash] = CreateToneClip("BabyOilSplash", 0.35f, 290f, 140f, true);
            _clips[SoundCue.ItemPickup] = CreateToneClip("ItemPickup", 0.18f, 540f, 810f, false);
            _clips[SoundCue.HealUse] = CreateToneClip("HealUse", 0.32f, 440f, 660f, false);
            _clips[SoundCue.AbilityActivate] = CreateToneClip("AbilityActivate", 0.35f, 330f, 660f, false);
            _clips[SoundCue.PlayerEliminated] = CreateToneClip("PlayerEliminated", 0.65f, 240f, 90f, true);
            // Bright and short, so they read over the music without sounding like anything in the world.
            _clips[SoundCue.AbilityReady] = CreateChimeClip("AbilityReady", .09f, 988f, 1319f);
            _clips[SoundCue.TeamPing] = CreateChimeClip("TeamPing", .08f, 1175f, 1568f);
            _clips[SoundCue.TeamPingDanger] = CreateChimeClip("TeamPingDanger", .07f, 1397f, 1047f, 1397f, 1047f);
            _clips[SoundCue.XRay] = CreateChimeClip("XRay", .11f, 1760f, 1319f, 988f, 740f);
            _clips[SoundCue.Heartbeat] = CreateHeartbeatClip();
            BuildReceiptClips();
            BuildPowerFallbacks();
        }

        // Only a safety net: the power-up cues ship as recorded-style files; if one is ever missing it borrows a plain cue.
        private void BuildPowerFallbacks()
        {
            _clips[SoundCue.CloakOn] = _clips[SoundCue.AbilityActivate];
            _clips[SoundCue.CloakOff] = _clips[SoundCue.AbilityActivate];
            _clips[SoundCue.PinkRush] = _clips[SoundCue.AbilityActivate];
            _clips[SoundCue.EnergyDrink] = _clips[SoundCue.AbilityActivate];
            _clips[SoundCue.SwitchEngage] = _clips[SoundCue.AbilityActivate];
            _clips[SoundCue.MonitorsOn] = _clips[SoundCue.AbilityActivate];
            _clips[SoundCue.PowerCaseOpen] = _clips[SoundCue.ItemPickup];
            _clips[SoundCue.HelmetEquip] = _clips[SoundCue.ItemPickup];
            _clips[SoundCue.JugSlosh] = _clips[SoundCue.ItemPickup];
            _clips[SoundCue.SpatulaGrab] = _clips[SoundCue.ItemPickup];
        }

        private static AudioClip CreateToneClip(string name, float duration, float startFreq, float endFreq, bool addNoise)
        {
            const int sampleRate = 22050;
            int sampleCount = Mathf.Max(64, Mathf.RoundToInt(duration * sampleRate));
            float[] samples = new float[sampleCount];

            float phase = 0f;
            System.Random rng = new System.Random(name.GetHashCode());

            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / sampleCount;
                float env = Mathf.Sin(t * Mathf.PI);
                float freq = Mathf.Lerp(startFreq, endFreq, t);
                phase += (2f * Mathf.PI * freq) / sampleRate;

                float signal = Mathf.Sin(phase) * 0.65f;
                if (addNoise)
                {
                    float noise = ((float)rng.NextDouble() * 2f - 1f) * 0.35f;
                    signal = signal * 0.7f + noise;
                }

                samples[i] = Mathf.Clamp(signal * env * 0.5f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(name, sampleCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        // Plucked sine notes one after another: each strikes quickly and rings down.
        private static AudioClip CreateChimeClip(string name, float noteSeconds, params float[] notes)
        {
            const int sampleRate = 22050;
            int perNote = Mathf.Max(32, Mathf.RoundToInt(noteSeconds * sampleRate));
            int tail = perNote * 2;
            float[] samples = new float[perNote * (notes.Length - 1) + tail];
            for (int n = 0; n < notes.Length; n++)
            {
                float phase = 0f;
                for (int i = 0; i < tail; i++)
                {
                    int at = n * perNote + i;
                    if (at >= samples.Length) break;
                    float t = (float)i / sampleRate;
                    phase += 2f * Mathf.PI * notes[n] / sampleRate;
                    float env = Mathf.Min(1f, t / .004f) * Mathf.Exp(-t * 18f);
                    samples[at] += (Mathf.Sin(phase) + .3f * Mathf.Sin(phase * 2f)) * env * .32f;
                }
            }
            for (int i = 0; i < samples.Length; i++) samples[i] = Mathf.Clamp(samples[i], -1f, 1f);
            AudioClip clip = AudioClip.Create(name, samples.Length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        public void Play2D(SoundCue cue, float volumeScale = 1f)
        {
            if (_uiSource == null) return;
            AudioClip clip = PrepareCue(cue, spatial: false, out _);
            if (clip == null) return;
            if (masterVolume > 0f && volumeScale > 0f) _nightAmbience?.DuckForCue(cue);
            _uiSource.PlayOneShot(clip, volumeScale);
        }

        public void Play3D(SoundCue cue, Vector3 worldPos, float maxDistance = 18f, float volumeScale = 1f)
        {
            // A distant sound must not use up the listener's cooldown for the same cue nearby.
            var camera = Camera.main;
            if (camera != null && camera.TryGetComponent<AudioListener>(out var listener) && listener.isActiveAndEnabled &&
                (camera.transform.position - worldPos).sqrMagnitude >= maxDistance * maxDistance) return;
            AudioClip clip = PrepareCue(cue, spatial: true, out float pitch);
            if (clip == null) return;
            if (masterVolume > 0f && volumeScale > 0f) _nightAmbience?.DuckForCue(cue, worldPos, maxDistance);
            SpatialOneShot.Play(clip, worldPos, volumeScale, maxDistance, pitch: pitch, voiceName: $"OneShot_{cue}");
        }

        private AudioClip PrepareCue(SoundCue cue, bool spatial, out float pitch)
        {
            pitch = 1f;
            double now = Time.unscaledTimeAsDouble;
            if (AudioListener.pause || (_cueReadyAt.TryGetValue(cue, out double ready) && now < ready)) return null;

            var clip = ResolveClip(cue, out pitch);
            if (clip == null) return null;
            float seconds = spatial ? clip.length / Mathf.Max(.1f, pitch) : clip.length;
            _cueReadyAt[cue] = now + CueSpacing(cue, seconds);
            NoteCue(cue, clip);
            return clip;
        }

        private static float CueSpacing(SoundCue cue, float clipSeconds) => cue switch
        {
            SoundCue.Ringtone => Mathf.Max(4f, clipSeconds),
            SoundCue.Siren => Mathf.Max(12f, clipSeconds),
            SoundCue.RoundHorn => Mathf.Max(3f, clipSeconds),
            SoundCue.AirHorn or SoundCue.Shout or SoundCue.HidingSpotPing => Mathf.Max(2f, clipSeconds),
            SoundCue.Leak => Mathf.Max(1.2f, clipSeconds),
            SoundCue.TeamPing or SoundCue.TeamPingDanger or SoundCue.AbilityReady => .7f,
            SoundCue.BodySlam or SoundCue.CountdownBeep => .35f,
            SoundCue.CameraFlash => .25f,
            // Fast interactions still get feedback, while several overlapping takes of the same cue cannot pile up freely.
            _ => Mathf.Max(.09f, clipSeconds / 3f)
        };
    }
}
