using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Audio
{
    /// <summary>Local Detroit soundscape. Fixed voices; no networking or gameplay state changes.</summary>
    [DefaultExecutionOrder(200)]
    public sealed class NightAmbienceDirector : MonoBehaviour
    {
        [Range(0f, 1f)] public float ambienceVolume = .8f;
        private AudioManager _manager;
        private AudioSource _wind;
        private readonly AudioSource[] _insects = new AudioSource[4];
        private AudioClip _insectClip, _birdClip;   // the four spatial voices play the birds by day, the crickets at night
        // Out in the woods (maps with eerieWoods): a stick snapping or a trunk creaking somewhere in the dark every so often,
        // mostly from behind; and the crickets hush as Diddy gets close (the same threat the heartbeat follows, so it tells a
        // guest nothing the heartbeat doesn't).
        private AudioClip[] _woodsClips = System.Array.Empty<AudioClip>();
        private AudioSource _woodsVoice;
        private double _nextWoods;
        private float _hush = 1f;
        private int _lastWoods = -1;
        private readonly AudioLowPassFilter[] _filters = new AudioLowPassFilter[5];
        private Transform[] _houses;
        private readonly RaycastHit[] _roofHits = new RaycastHit[24];

        private float _shelter, _targetShelter, _fade, _duck = 1f;
        private double _nextShelter, _combatUntil;
        private bool _running, _loadAttempted;
        private ulong _sceneHandle = ulong.MaxValue;

        private void Awake() { _manager = GetComponent<AudioManager>(); }

        private void OnEnable() { SceneManager.activeSceneChanged += ActiveSceneChanged; }
        private void ActiveSceneChanged(Scene previous, Scene current)
        {
            _sceneHandle = ulong.MaxValue;
            StopBeds();
            _houses = null;
        }

        public void DuckForCue(SoundCue cue)
        {
            switch (cue)
            {
                case SoundCue.MeleeSwing: case SoundCue.MeleeHit: case SoundCue.BatStunHit: case SoundCue.GoreImpact: case SoundCue.BarricadeCrash:
                case SoundCue.BabyOilThrow: case SoundCue.BabyOilSplash: case SoundCue.PlayerEliminated:
                case SoundCue.RoundHorn: case SoundCue.Explosion: case SoundCue.AirHorn: case SoundCue.Launch:
                    _combatUntil = Time.unscaledTimeAsDouble + 1.1; break;
            }
        }

        public void DuckForCue(SoundCue cue, Vector3 worldPosition, float range)
        {
            var camera = Camera.main;
            // A remote cue outside hearing range must not reveal activity through a volume change.
            if (camera == null || (camera.transform.position - worldPosition).sqrMagnitude >= range * range * .64f) return;
            DuckForCue(cue);
        }

        private void LateUpdate()
        {
            var network = NetworkManager.Singleton;
            var camera = Camera.main;
            bool active = _manager != null && _manager.masterVolume > 0f && ambienceVolume > 0f &&
                MapLandmarks.For(SceneManager.GetActiveScene().name) != null &&
                network != null && network.IsClient && network.IsConnectedClient &&
                !AudioListener.pause && camera != null &&
                camera.TryGetComponent<AudioListener>(out var listener) && listener.isActiveAndEnabled &&
                SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            if (!active) { StopBeds(); return; }
            if (_wind == null && !LoadBeds()) return;
            if (_sceneHandle != SceneManager.GetActiveScene().handle.GetRawData())
            {
                _sceneHandle = SceneManager.GetActiveScene().handle.GetRawData(); CacheHouses(); TuneVoices();
                _nextShelter = 0; _shelter = _targetShelter = 0f;
            }
            if (!_running)
            {
                _running = true; _fade = 0f; _nextShelter = 0;
                _wind.Play();
                for (int i = 0; i < _insects.Length; i++)
                { _insects[i].time = ((i + 1) * 3.71f) % _insects[i].clip.length; _insects[i].Play(); }
            }
            var viewer = NetworkPlayerCharacter.LocalPlayer;
            Vector3 body = viewer != null && viewer.IsAlive.Value && viewer.Role.Value != PlayerRole.Spectator
                ? viewer.transform.position + Vector3.up * 1.35f : camera.transform.position;
            double now = Time.unscaledTimeAsDouble;
            if (now >= _nextShelter)
            {
                _nextShelter = now + .25;
                _targetShelter = SampleShelter(body);
            }
            float dt = Mathf.Min(Time.unscaledDeltaTime, .1f);
            _shelter = Mathf.MoveTowards(_shelter, _targetShelter, dt * .8f);
            _fade = Mathf.MoveTowards(_fade, 1f, dt * .4f);
            float threat = StealthAudioDirector.Instance != null ? StealthAudioDirector.Instance.HeartbeatThreat : 0f;
            float targetDuck = now < _combatUntil ? .3f : Mathf.Lerp(1f, .45f, threat);
            _duck = Mathf.MoveTowards(_duck, targetDuck, dt * (targetDuck < _duck ? 4f : .5f));
            float level = ambienceVolume * _fade * _duck;
            // A winter map: the wind is up and nothing sings in the snow. By day the crickets give way to the birds.
            bool winter = MapLandmarks.Current.winter, day = MapLandmarks.Current.daylight;
            // A sun shower quiets the birds without silencing them.
            float bed = winter ? 0f : day ? (_birdClip != null ? (SunShowerPresenter.Active ? .2f : .5f) : 0f) : .65f;
            _wind.volume = level * (winter ? .55f : .42f) * Mathf.Lerp(1f, .22f, _shelter);
            _filters[0].cutoffFrequency = Mathf.Lerp(10500f, 850f, _shelter);
            var woods = MapLandmarks.Current.eerieWoods;
            // The insects go quiet slowly as he comes and come back slower still once he has gone.
            float hushTarget = woods != null ? Mathf.Lerp(1f, .12f, Mathf.Clamp01(threat * 1.4f)) : 1f;
            _hush = Mathf.MoveTowards(_hush, hushTarget, dt * (hushTarget < _hush ? .9f : .15f));
            if (woods != null) WoodsVoices(woods, body, camera.transform, level, now);
            for (int i = 0; i < _insects.Length; i++)
            {
                _insects[i].volume = level * bed * _hush * Mathf.Lerp(1f, .045f, _shelter);
                _filters[i + 1].cutoffFrequency = Mathf.Lerp(9500f, 1100f, _shelter);
            }
        }

        private bool LoadBeds()
        {
            if (_loadAttempted) return false;
            _loadAttempted = true;
            var wind = Resources.Load<AudioClip>("Audio/Ambience/NeighborhoodWind");
            var insects = Resources.Load<AudioClip>("Audio/Ambience/WoodlandInsects");
            if (wind == null || insects == null) return false;
            _insectClip = insects; _birdClip = Resources.Load<AudioClip>("Audio/Ambience/DaytimeBirds");
            var woods = new System.Collections.Generic.List<AudioClip>();
            foreach (var kind in new[] { "WoodsSnap_", "WoodsCreak_" })
                for (int k = 0; k < 3; k++) { var clip = Resources.Load<AudioClip>("Audio/Ambience/" + kind + k); if (clip != null) woods.Add(clip); }
            _woodsClips = woods.ToArray();
            var woodsGo = new GameObject("Woods voice"); woodsGo.transform.SetParent(transform, false);
            _woodsVoice = woodsGo.AddComponent<AudioSource>();
            _woodsVoice.playOnAwake = false; _woodsVoice.loop = false; _woodsVoice.priority = 200; _woodsVoice.dopplerLevel = 0f;
            _woodsVoice.spatialBlend = 1f; _woodsVoice.rolloffMode = AudioRolloffMode.Linear; _woodsVoice.minDistance = 6f; _woodsVoice.maxDistance = 48f;
            _wind = Voice("Night wind bed", wind, false, Vector3.zero, 0);
            for (int i = 0; i < _insects.Length; i++)
                _insects[i] = Voice("Woodland insects " + (i + 1), insects, true, MapLandmarks.Current.ambience[i % MapLandmarks.Current.ambience.Length], i + 1);
            return true;
        }

        // The map's own voices: where they stand, and which clip (birds on a daylight map that has the clip).
        private void TuneVoices()
        {
            var map = MapLandmarks.Current;
            var clip = map.daylight && _birdClip != null ? _birdClip : _insectClip;
            for (int i = 0; i < _insects.Length; i++)
            {
                var source = _insects[i];
                if (source == null || clip == null) continue;
                source.transform.position = map.ambience[i % map.ambience.Length];
                if (source.clip == clip) continue;
                source.Stop(); source.clip = clip; source.time = ((i + 1) * 3.71f) % clip.length;
                if (_running) source.Play();
            }
        }

        /// <summary>Every 15-40 s, a snap or a creak from a spot in the woods 16-32 m off, two times in three from behind the
        /// camera. Not indoors, not in a fight, not on the very first seconds of the night.</summary>
        private void WoodsVoices(System.Func<Vector3, bool> woods, Vector3 body, Transform view, float level, double now)
        {
            if (_woodsClips.Length == 0 || _woodsVoice == null) return;
            if (_nextWoods == 0) { _nextWoods = now + Random.Range(12f, 25f); return; }
            if (now < _nextWoods) return;
            _nextWoods = now + Random.Range(15f, 40f);
            if (_shelter > .3f || now < _combatUntil || level <= 0f) return;
            var back = -Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized;
            if (back.sqrMagnitude < .5f) back = Vector3.back;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                float spread = Random.value < .67f ? 70f : 180f;
                var dir = Quaternion.Euler(0f, Random.Range(-spread, spread), 0f) * back;
                var at = body + dir * Random.Range(16f, 32f); at.y = body.y;
                if (!woods(at)) continue;
                int pick = Random.Range(0, _woodsClips.Length);
                if (pick == _lastWoods) pick = (pick + 1) % _woodsClips.Length;
                _lastWoods = pick;
                _woodsVoice.transform.position = at;
                _woodsVoice.pitch = Random.Range(.9f, 1.08f);
                _woodsVoice.PlayOneShot(_woodsClips[pick], level * .6f);
                return;
            }
        }

        private void CacheHouses()
        {
            var lots = GameObject.Find("02 Modular Detroit lots");
            var shelters = FindObjectsByType<IndoorShelter>();
            int homes = lots != null ? lots.transform.childCount : 0;
            _houses = new Transform[homes + shelters.Length];
            for (int i = 0; i < homes; i++) _houses[i] = lots.transform.GetChild(i).Find("HOUSE");
            for (int i = 0; i < shelters.Length; i++) _houses[homes + i] = shelters[i].transform;
        }

        private AudioSource Voice(string voiceName, AudioClip clip, bool spatial, Vector3 position, int slot)
        {
            var go = new GameObject(voiceName); go.transform.SetParent(transform, false);
            if (spatial) go.transform.position = position;
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false; source.loop = true; source.clip = clip; source.volume = 0f;
            source.priority = 220; source.dopplerLevel = 0f; source.spatialBlend = spatial ? 1f : 0f;
            source.rolloffMode = AudioRolloffMode.Linear; source.minDistance = 7f; source.maxDistance = 44f;
            source.time = spatial ? (slot * 3.71f) % clip.length : 0f;
            _filters[slot] = go.AddComponent<AudioLowPassFilter>(); _filters[slot].lowpassResonanceQ = 1f;
            return source;
        }

        // Real HOUSE ceilings and marked shop/mansion roofs muffle the beds. Trees and perimeter props do not count as rooms.
        private float SampleShelter(Vector3 position)
        {
            int covered = 0;
            for (int ray = -1; ray <= 1; ray++)
            {
                Vector3 origin = position + Vector3.right * (ray * .45f);
                int count = Physics.RaycastNonAlloc(origin, Vector3.up, _roofHits, 10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    bool house = false;
                    for (int home = 0; home < _houses.Length; home++)
                        if (_houses[home] != null && _roofHits[i].transform.IsChildOf(_houses[home])) { house = true; break; }
                    if (!house) continue;
                    covered++; break;
                }
            }
            return covered / 3f;
        }

        private void StopBeds()
        {
            if (!_running) return;
            _running = false; _fade = _shelter = _targetShelter = 0f; _duck = 1f; _combatUntil = 0; _hush = 1f; _nextWoods = 0;
            if (_woodsVoice != null) _woodsVoice.Stop();
            if (_wind != null) { _wind.Stop(); _wind.volume = 0f; }
            for (int i = 0; i < _insects.Length; i++) if (_insects[i] != null) { _insects[i].Stop(); _insects[i].volume = 0f; }
        }
        private void OnDisable()
        { SceneManager.activeSceneChanged -= ActiveSceneChanged; StopBeds(); }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public bool Running => _running;
        public float Shelter => _shelter;
        public float Duck => _duck;
        public float WindLevel => _wind != null ? _wind.volume * AudioListener.volume : 0f;
        public float InsectHush => _hush;
        public int WoodsClipCount => _woodsClips.Length;
        public int VoiceCount => _wind != null ? 5 : 0;
#endif
    }
}
