using System.Collections.Generic;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// A hangout car's radio, on every peer (CarRadioRules has the stations and the broadcast clock). It plays only while
    /// somebody sits in the car. Riders hear it through the car's speakers; everyone else hears the muffled thump through
    /// the doors as the car goes by. Changing station hisses through the tuner and fades the new station in; switching off
    /// is the knob's click. Presentation only: the station itself is HangoutVehicle.Station, written by the host.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CarRadio : MonoBehaviour
    {
        private HangoutVehicle _car;
        private AudioSource _music, _fx;
        private AudioLowPassFilter _filter;
        private byte _station = byte.MaxValue;
        private bool _wasOn, _loops;
        private int _track = -1, _seeks;
        private float _level, _inside = -1f, _gapUntil, _checkAt;
        private string _resource;

        // Songs are loaded once, in the background, and shared by every car.
        private static readonly Dictionary<string, ResourceRequest> Loading = new Dictionary<string, ResourceRequest>();
        private static AudioClip _static, _click;

        /// <summary>For tests and the HUD: whether this car's radio is making sound right now, and what it is playing.</summary>
        public bool Audible => _music != null && _music.isPlaying && _music.volume > .001f;
        public AudioClip Clip => _music != null ? _music.clip : null;
        public float PlayingSeconds => _music != null && _music.clip != null ? _music.time : 0f;
        public float SpatialBlend => _music != null ? _music.spatialBlend : 1f;
        public float Cutoff => _filter != null ? _filter.cutoffFrequency : 0f;

        /// <summary>The session's broadcast clock: the server's time (a client's estimate of it), the same on every peer.</summary>
        public static double Now
        {
            get
            {
                var manager = NetworkManager.Singleton;
                return manager != null && manager.IsListening ? manager.ServerTime.Time : Time.timeAsDouble;
            }
        }

        public static CarRadio Attach(HangoutVehicle car)
        {
            var radio = car.GetComponent<CarRadio>();
            if (radio == null) radio = car.gameObject.AddComponent<CarRadio>();
            radio._car = car;
            return radio;
        }

        /// <summary>Called by the car every frame on every peer.</summary>
        public void Tick(float dt)
        {
            if (_car == null || !_car.IsSpawned) { Silence(); return; }
            byte station = _car.Station.Value;
            bool on = MatchStateNetwork.HangoutLive && CarRadioRules.Plays(_car.Seats.Value.Occupants, station);
            var local = NetworkPlayerCharacter.LocalPlayer;
            bool inside = local != null && local.IsSpawned && _car.SeatOf(local) >= 0;

            // A turn of the dial while the radio is on: the tuner's hiss between stations, or the click of switching off.
            if (station != _station)
            {
                bool first = _station == byte.MaxValue;
                _station = station;
                if (!first && _wasOn) Tune(CarRadioRules.Valid(station), inside);
                // The old station is gone the moment the dial moves, even if the new one's song is still loading.
                if (_music != null && _music.isPlaying) _music.Stop();
                _track = -1; _level = 0f;
            }
            // Someone getting in brings it back on as it was left, without the hiss.
            if (on && !_wasOn) _gapUntil = 0f;
            _wasOn = on;

            // Out of earshot, a car's song isn't kept decoding (a phone has five cars to think about).
            if (on && !inside)
            {
                var ear = Camera.main;
                if (ear != null && (ear.transform.position - transform.position).sqrMagnitude > CarRadioRules.CullDistance * CarRadioRules.CullDistance) on = false;
            }

            if (on) Follow(station);
            float target = on && Time.unscaledTime >= _gapUntil && _music != null && _music.isPlaying ? 1f : 0f;
            _level = Mathf.MoveTowards(_level, target, dt / (target > _level ? .35f : .25f));
            Place(inside, dt);
            if (_music != null)
            {
                float gain = 1f;
                var s = CarRadioRules.Station(station);
                if (s != null && _track >= 0 && _track < s.tracks.Length) gain = s.tracks[_track].gain;
                _music.volume = _level * gain * Mathf.Lerp(CarRadioRules.OutsideVolume, CarRadioRules.InsideVolume, _inside);
                if (_level <= 0f && !on && _music.isPlaying) { _music.Stop(); _track = -1; }
            }
        }

        // Keeps the speaker on the broadcast: the right song, at the right place in it.
        private void Follow(byte station)
        {
            var s = CarRadioRules.Station(station);
            if (s == null || s.tracks.Length == 0) return;
            CarRadioRules.Locate(s, Now, out int track, out float seconds);
            var song = s.tracks[track];
            var clip = Load(song.resource);
            if (clip == null) return;
            // The radio's own songs stream from disk as they play (CarRadioImportSettings); the game's themes load first.
            if (clip.loadType != AudioClipLoadType.Streaming)
            {
                if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
                if (clip.loadState != AudioDataLoadState.Loaded) return;
            }
            EnsureSources();
            bool loops = s.tracks.Length == 1;
            // A song that finished a hair before the clock says so: wait for the next one rather than replay its last moment.
            if (!loops && _track == track && _music.clip == clip && !_music.isPlaying && seconds > clip.length - .3f) return;
            if (_track != track || _resource != song.resource || _music.clip != clip || !_music.isPlaying)
            {
                _track = track; _resource = song.resource; _loops = loops; _seeks = 0;
                _music.clip = clip; _music.loop = loops;
                _music.time = Mathf.Clamp(seconds, 0f, Mathf.Max(0f, clip.length - .05f));
                _music.Play();
                _checkAt = Time.unscaledTime + 1f;
                return;
            }
            // Speakers drift a little from the clock (a hitch, the pause menu); a quiet check now and then puts them back. A
            // stream that can't land where it's asked would skip every second, so a song gets a few tries and then plays on.
            if (Time.unscaledTime >= _checkAt)
            {
                _checkAt = Time.unscaledTime + 1f;
                if (_seeks < CarRadioRules.MaxSeeksPerSong && CarRadioRules.NeedsSeek(_music.time, seconds, clip.length, _loops))
                {
                    _seeks++;
                    _music.time = Mathf.Clamp(seconds, 0f, Mathf.Max(0f, clip.length - .05f));
                }
            }
        }

        // Through the car's speakers when you're in it; from outside, the low end through the doors, fading down the street.
        private void Place(bool inside, float dt)
        {
            if (_music == null) return;
            float want = inside ? 1f : 0f;
            _inside = _inside < 0f ? want : Mathf.MoveTowards(_inside, want, dt / .3f);
            _music.spatialBlend = _fx.spatialBlend = 1f - _inside;
            // Cutoffs blend on a log scale, the way the ear hears them.
            _filter.cutoffFrequency = Mathf.Exp(Mathf.Lerp(Mathf.Log(CarRadioRules.OutsideCutoff), Mathf.Log(CarRadioRules.InsideCutoff), _inside));
        }

        private void Tune(bool toStation, bool inside)
        {
            EnsureSources();
            float near = inside ? 1f : .55f;
            _fx.PlayOneShot(Click(), .5f * near);
            if (!toStation) return;
            _fx.PlayOneShot(Static(), .2f * near);
            _gapUntil = Time.unscaledTime + CarRadioRules.TuningGapSeconds;
            _level = 0f;
        }

        private void EnsureSources()
        {
            if (_music != null) return;
            var go = new GameObject("Car radio");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, .9f, .2f);
            _music = go.AddComponent<AudioSource>();
            _music.playOnAwake = false; _music.volume = 0f; _music.priority = 160; _music.dopplerLevel = 0f;
            _music.rolloffMode = AudioRolloffMode.Linear;
            _music.minDistance = CarRadioRules.OutsideMinDistance; _music.maxDistance = CarRadioRules.OutsideMaxDistance;
            _music.spread = 60f;
            _fx = go.AddComponent<AudioSource>();
            _fx.playOnAwake = false; _fx.priority = 150; _fx.dopplerLevel = 0f;
            _fx.rolloffMode = AudioRolloffMode.Linear; _fx.minDistance = 2f; _fx.maxDistance = 18f;
            // One filter after both voices: inside it only shaves the top, outside it is the car's body.
            _filter = go.AddComponent<AudioLowPassFilter>();
            _filter.cutoffFrequency = CarRadioRules.OutsideCutoff;
            _inside = -1f;
        }

        private void Silence()
        {
            _level = 0f; _wasOn = false; _track = -1;
            if (_music != null && _music.isPlaying) _music.Stop();
        }

        private void OnDisable() => Silence();

        private static AudioClip Load(string resource)
        {
            if (string.IsNullOrEmpty(resource)) return null;
            if (!Loading.TryGetValue(resource, out var request) || request == null) Loading[resource] = request = Resources.LoadAsync<AudioClip>(resource);
            return request.isDone ? request.asset as AudioClip : null;
        }

        // ---------------------------------------------------------------- the tuner and the knob, built once in code
        private const int Rate = 44100;

        /// <summary>
        /// FM hiss between stations as a car speaker gives it back: broadband noise trimmed to the speaker's band, the level
        /// fluttering the way a weak signal does, a few crackles of a station almost caught, rising in and dying away.
        /// </summary>
        public static AudioClip Static()
        {
            if (_static != null) return _static;
            const float duration = .34f;
            int n = (int)(Rate * duration);
            var samples = new float[n];
            var rng = new System.Random(9071);
            float hp = 0f, lastIn = 0f, lp = 0f, lp2 = 0f, flutter = 0f, crackle = 0f;
            float hpA = Mathf.Exp(-2f * Mathf.PI * 320f / Rate), lpA = 1f - Mathf.Exp(-2f * Mathf.PI * 5200f / Rate);
            float flutterA = 1f - Mathf.Exp(-2f * Mathf.PI * 28f / Rate);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                // One-pole high-pass then two one-pole low-passes: the speaker's band, 320 Hz to about 5 kHz.
                hp = hpA * (hp + white - lastIn); lastIn = white;
                lp += (hp - lp) * lpA; lp2 += (lp - lp2) * lpA;
                // A slow random wander on the level: multipath flutter.
                flutter += ((float)rng.NextDouble() - flutter) * flutterA;
                // Now and then a crackle (a few milliseconds of a louder burst).
                if (rng.NextDouble() < .0011) crackle = 1f;
                crackle *= .9935f;
                float level = .62f + .55f * flutter + 1.3f * crackle;
                float envelope = Mathf.Clamp01(t / .025f) * Mathf.Clamp01((duration - t) / .12f);
                samples[i] = (float)System.Math.Tanh(lp2 * 2.6f * level) * envelope;
            }
            return _static = Make("Car radio tuning", samples);
        }

        /// <summary>The detent of the dial: a few milliseconds of a plastic knob clicking over, two damped body modes and the tick.</summary>
        public static AudioClip Click()
        {
            if (_click != null) return _click;
            int n = (int)(Rate * .045f);
            var samples = new float[n];
            var rng = new System.Random(311);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float tick = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 1400f);
                float body = Mathf.Sin(2f * Mathf.PI * 2950f * t) * Mathf.Exp(-t * 520f) * .55f + Mathf.Sin(2f * Mathf.PI * 5380f * t + 1.1f) * Mathf.Exp(-t * 800f) * .3f;
                float low = Mathf.Sin(2f * Mathf.PI * 410f * t) * Mathf.Exp(-t * 260f) * .25f;
                samples[i] = (tick * .8f + body + low) * Mathf.Clamp01((n - i) / (Rate * .004f));
            }
            // The parts can stack past full scale in the first millisecond: bring the loudest sample to .8.
            float peak = 0f;
            foreach (float s in samples) peak = Mathf.Max(peak, Mathf.Abs(s));
            if (peak > .8f) for (int i = 0; i < n; i++) samples[i] *= .8f / peak;
            return _click = Make("Car radio knob", samples);
        }

        private static AudioClip Make(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
