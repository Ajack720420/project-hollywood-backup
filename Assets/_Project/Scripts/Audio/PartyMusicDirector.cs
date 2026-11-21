using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Audio
{
    /// <summary>
    /// It's a party, so there's music: Resources/Audio/Music/PartyLoop (built by Audio/build_party_audio.py). On the
    /// Detroit map it plays from speakers in the club, the mansion lounge and the pool bar, all in time with each
    /// other, muffled when a wall is in the way, so the music tells you where you are (and covers nothing: it is
    /// quiet next to rings, shouts and footsteps). A party bass drop (PartyEventRules) cranks every speaker and puts
    /// the low end everywhere. The main menu has its own track, Resources/Audio/Music/MenuTheme (Bouncy Trap Run, a
    /// 54 s trap beat cut at its loop point). Presentation only; created by AudioManager, follows its master volume
    /// and the pause (AudioListener.pause).
    /// </summary>
    [DefaultExecutionOrder(205)]
    public sealed class PartyMusicDirector : MonoBehaviour
    {
        public const string MenuScene = "MainMenu";
        public const float MenuVolume = .34f, SpeakerVolume = .42f, BassDropBoost = .9f;
        /// <summary>PartyLoop's tempo (build_party_audio.py), for anything that moves to the beat.</summary>
        public const float Bpm = 94f;
        /// <summary>
        /// MenuTheme's beat (measured on the file): 64 beats in its 54.07 s loop, the first hit 29.5 ms in. The menu
        /// stage and the LIVE dot move to this, so keep it in step with the clip.
        /// </summary>
        public const float MenuBpm = 64f * 60f / MenuLoopSeconds, MenuBeatOffset = .0295f, MenuLoopSeconds = 54.07f;
        private const string MenuClipPath = "Audio/Music/MenuTheme";
        private const float Clear = 7000f, Muffled = 620f;

        // Where the party plays on the map being played (MapLandmarks.Map.speakers).
        private static (Vector3 at, float range, float volume)[] Speakers => MapLandmarks.Current.speakers;

        private sealed class Speaker
        {
            public AudioSource source;
            public AudioLowPassFilter filter;
            public Vector3 at;
            public float range, volume, cutoff = Clear, target = Clear;
        }

        public static PartyMusicDirector Instance { get; private set; }
        /// <summary>How much of the party's level comes through (1 = all): the pre-match scene has its own music.</summary>
        public static float DuckTo { get; set; } = 1f;
        private float _duck = 1f, _mains = 1f;

        /// <summary>Where the party is loudest on the Detroit map (the speakers): the club, the lounge, the pool bar.</summary>
        public static IEnumerable<Vector3> PartySpots { get { foreach (var s in Speakers) yield return s.at; } }

        private readonly List<Speaker> _speakers = new List<Speaker>();
        private AudioSource _menu, _floor;
        private AudioLowPassFilter _menuFilter, _floorFilter;
        private AudioClip _loop, _menuTheme;
        private bool _loadTried, _menuLoadTried;
        // Started once per map. Not "no speakers yet": a map with none (the open world) would start a new bass floor
        // every frame, thousands a minute, until the audio system runs out of channels.
        private bool _speakersStarted;
        private float _bass, _occludeAt, _menuFade;
        private readonly RaycastHit[] _hits = new RaycastHit[16];

        /// <summary>For tests and tools: the speakers are up and playing.</summary>
        public int PlayingSpeakers { get { int n = 0; foreach (var s in _speakers) if (s.source && s.source.isPlaying) n++; return n; } }
        public bool MenuPlaying => _menu != null && _menu.isPlaying;
        public string MenuClipName => _menu != null && _menu.clip != null ? _menu.clip.name : "";
        public float BassLevel => _bass;

        private void OnEnable() { Instance = this; SceneManager.activeSceneChanged += OnSceneChanged; }
        private void OnDisable() { if (Instance == this) Instance = null; SceneManager.activeSceneChanged -= OnSceneChanged; StopAll(); }

        /// <summary>Where the music is: the beat number and how far into that beat (0..1), from the speakers' own playhead.</summary>
        public bool TryBeat(out int beat, out float phase)
        {
            foreach (var speaker in _speakers)
            {
                if (!speaker.source || !speaker.source.isPlaying || speaker.source.clip == null) continue;
                float beats = speaker.source.timeSamples / (float)speaker.source.clip.frequency * Bpm / 60f;
                beat = Mathf.FloorToInt(beats); phase = beats - beat;
                return true;
            }
            // The menu stage pulses to the menu track the same way.
            if (_menu != null && _menu.isPlaying && _menu.clip != null)
            {
                float seconds = _menu.timeSamples / (float)_menu.clip.frequency;
                float beats = _menu.clip == _menuTheme ? (seconds - MenuBeatOffset) * MenuBpm / 60f : seconds * Bpm / 60f;
                beat = Mathf.FloorToInt(beats); phase = beats - beat;
                return true;
            }
            beat = 0; phase = 0f;
            return false;
        }

        private void OnSceneChanged(Scene previous, Scene current) => StopAll();

        private AudioClip Loop
        {
            get
            {
                if (!_loadTried) { _loadTried = true; _loop = Resources.Load<AudioClip>("Audio/Music/PartyLoop"); }
                return _loop;
            }
        }

        // The menu's own track; the party loop stands in if it ever goes missing.
        private AudioClip MenuClip
        {
            get
            {
                if (!_menuLoadTried) { _menuLoadTried = true; _menuTheme = Resources.Load<AudioClip>(MenuClipPath); }
                return _menuTheme != null ? _menuTheme : Loop;
            }
        }

        // The sample data loads on a background thread (the clips import with loadInBackground): nothing plays until
        // it's in, so the menu never stalls on it. (Loading it on the first Play held the main menu's first frames
        // long enough for one D-pad press to move the menu twice.)
        private static bool Ready(AudioClip clip)
        {
            if (clip == null) return false;
            if (clip.loadState == AudioDataLoadState.Loaded) return true;
            if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
            return false;
        }

        private bool LoopReady() => Ready(Loop);

        private void LateUpdate()
        {
            // Headless servers and null-graphics test hosts have nobody to play to.
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            string scene = SceneManager.GetActiveScene().name;
            if (scene == MenuScene) { MenuTick(); return; }
            if (MapLandmarks.For(scene) != null) { MapTick(); return; }
            StopAll();
        }

        private void MenuTick()
        {
            var clip = MenuClip;
            if (!Ready(clip)) return;
            if (_menu == null)
            {
                _menu = Voice("Menu club", false, clip, out _menuFilter);
                // The menu is on the club stage, in the room with the music: only the very top is rolled off.
                _menuFilter.cutoffFrequency = 9000f;
                _menu.Play();
                _menuFade = 0f;
            }
            // Fades in rather than starting at full volume.
            _menuFade = Mathf.MoveTowards(_menuFade, 1f, Time.unscaledDeltaTime / 1.5f);
            _menu.volume = MenuVolume * _menuFade;
        }

        private void MapTick()
        {
            if (!LoopReady()) return;
            if (!_speakersStarted) { _speakersStarted = true; StartSpeakers(); }
            var match = MatchStateNetwork.Instance;
            bool drop = match != null && match.PartyEventOn(PartyEvent.BassDrop);
            _bass = Mathf.MoveTowards(_bass, drop ? 1f : 0f, Time.unscaledDeltaTime / (drop ? .5f : 1.5f));
            _duck = Mathf.MoveTowards(_duck, DuckTo, Time.unscaledDeltaTime / .4f);
            bool gridOut = match != null && match.Phase.Value == MatchPhase.Playing && ProjectHollywood.Gameplay.GeneratorRules.PowerOut;
            _mains = Mathf.MoveTowards(_mains, gridOut ? 0f : 1f, Time.unscaledDeltaTime / (gridOut ? .6f : 2f));

            var listener = Camera.main;
            Vector3 ear = listener != null ? listener.transform.position : Vector3.zero;
            if (listener != null && Time.unscaledTime >= _occludeAt)
            {
                _occludeAt = Time.unscaledTime + .25f;
                foreach (var speaker in _speakers) speaker.target = Blocked(ear, speaker.at) ? Muffled : Clear;
            }
            foreach (var speaker in _speakers)
            {
                if (!speaker.source) continue;
                // The bass drop opens the filter up too: you hear it through the walls.
                float target = Mathf.Lerp(speaker.target, Clear, _bass * .5f);
                speaker.cutoff = Mathf.Lerp(speaker.cutoff, target, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 6f));
                speaker.filter.cutoffFrequency = speaker.cutoff;
                float mains = ProjectHollywood.Gameplay.GeneratorRules.OnMains(speaker.at) ? _mains : 1f;
                speaker.source.volume = SpeakerVolume * speaker.volume * (1f + _bass * BassDropBoost) * _duck * mains;
                speaker.source.maxDistance = speaker.range * (1f + _bass * .8f);
            }
            if (_floor != null) _floor.volume = .3f * _bass * _duck;
        }

        private void StartSpeakers()
        {
            double start = AudioSettings.dspTime + .15;
            foreach (var (at, range, volume) in Speakers)
            {
                var source = Voice("Party speaker", true, Loop, out var filter);
                source.transform.position = at;
                source.rolloffMode = AudioRolloffMode.Linear; source.minDistance = 4f; source.maxDistance = range;
                source.spread = 90f; source.dopplerLevel = 0f; source.priority = 200;
                source.PlayScheduled(start);
                _speakers.Add(new Speaker { source = source, filter = filter, at = at, range = range, volume = volume });
            }
            // The bass drop's floor: the low end of the same loop, everywhere at once.
            _floor = Voice("Bass drop floor", false, Loop, out _floorFilter);
            _floorFilter.cutoffFrequency = 320f;
            _floor.volume = 0f;
            _floor.PlayScheduled(start);
        }

        private AudioSource Voice(string name, bool spatial, AudioClip clip, out AudioLowPassFilter filter)
        {
            var go = new GameObject(name);
            // Lives with the scene it plays in (the menu or the map): a scene change takes the voices away with it.
            var source = go.AddComponent<AudioSource>();
            source.clip = clip; source.loop = true; source.playOnAwake = false; source.volume = 0f;
            source.spatialBlend = spatial ? 1f : 0f; source.priority = 200;
            filter = go.AddComponent<AudioLowPassFilter>();
            filter.cutoffFrequency = Clear;
            return source;
        }

        // A wall (anything solid that isn't a player) between the ear and the speaker.
        private bool Blocked(Vector3 ear, Vector3 speaker)
        {
            Vector3 delta = speaker - ear;
            float distance = delta.magnitude;
            if (distance < .5f) return false;
            int count = Physics.RaycastNonAlloc(ear, delta / distance, _hits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (_hits[i].collider != null && _hits[i].collider.GetComponentInParent<NetworkPlayerCharacter>() == null) return true;
            return false;
        }

        private void StopAll()
        {
            foreach (var speaker in _speakers) StopVoice(speaker.source);
            _speakers.Clear();
            _speakersStarted = false;
            StopVoice(_menu);
            StopVoice(_floor);
            _menu = _floor = null;
            _bass = _occludeAt = 0f;
            _duck = _mains = 1f;
        }

        private static void StopVoice(AudioSource source)
        {
            if (source == null) return;
            source.Stop();
            Destroy(source.gameObject);
        }
    }
}
