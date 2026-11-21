using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Audio
{
    public partial class AudioManager
    {
        private const int FootstepVoiceLimit = 12;
        private readonly AudioSource[] _footstepVoices = new AudioSource[FootstepVoiceLimit];
        private readonly double[] _footstepUntil = new double[FootstepVoiceLimit];
        private AudioClip[] _footstepClips;
        private AudioClip[][] _surfaceFootsteps;
        private AudioSource _heartbeatVoice;
        private int _nextFootstepVoice;
        private readonly HashSet<AudioClip> _generatedClips = new HashSet<AudioClip>();

        [Header("Stealth Audio")]
        [Range(0f, 1f)] public float footstepVolume = .70f;
        [Range(0f, 1f)] public float heartbeatVolume = .45f;

        private void TrackGeneratedBaseClips()
        {
            foreach (var clip in _clips.Values) if (clip != null) _generatedClips.Add(clip);
        }

        private void OnDestroy()
        {
            StopStealthAudio();
            if (_uiSource != null) _uiSource.Stop();
            if (Instance == this) Instance = null;
            foreach (var clip in _generatedClips)
            {
                if (clip == null) continue;
                if (Application.isPlaying) Destroy(clip); else DestroyImmediate(clip);
            }
            _generatedClips.Clear(); _clips.Clear(); _footstepClips = null; _surfaceFootsteps = null;
        }

        public void WarmStealthAudio()
        {
            EnsureFootstepClips();
            if (!_clips.ContainsKey(SoundCue.Heartbeat))
            {
                var heartbeat = CreateHeartbeatClip();
                _clips[SoundCue.Heartbeat] = heartbeat; _generatedClips.Add(heartbeat);
            }
            for (int i = 0; i < FootstepVoiceLimit; i++)
                if (_footstepVoices[i] == null) _footstepVoices[i] = CreateStealthVoice("FootstepVoice_" + i, true);
            if (_heartbeatVoice == null) _heartbeatVoice = CreateStealthVoice("PrivateHeartbeatVoice", false);
        }

        private void EnsureFootstepClips()
        {
            if (_surfaceFootsteps == null) LoadSurfaceFootsteps();
            if (_footstepClips != null) return;
            _footstepClips = new AudioClip[3];
            for (int i = 0; i < _footstepClips.Length; i++)
            { _footstepClips[i] = CreateFootstepClip(i); _generatedClips.Add(_footstepClips[i]); }
            _clips[SoundCue.Footstep] = _footstepClips[0];
        }

        private AudioSource CreateStealthVoice(string voiceName, bool spatial)
        {
            var go = new GameObject(voiceName);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false; source.spatialBlend = spatial ? 1f : 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = .65f; source.dopplerLevel = 0f;
            return source;
        }

        public bool PlayStealthFootstep(Vector3 position, float range, float gain, int variation) =>
            PlayStealthFootstep(position, range, gain, variation, FootSurface.Concrete, 1f);

        /// <summary>A step on a surface: recorded takes when shipped, otherwise the generated step.</summary>
        public bool PlayStealthFootstep(Vector3 position, float range, float gain, int variation, FootSurface surface, float pitchScale)
        {
            if (masterVolume <= 0f || footstepVolume <= 0f || gain <= 0f || range <= .65f) return false;
            EnsureFootstepClips();
            int pick = variation & int.MaxValue;
            var takes = _surfaceFootsteps[(int)surface];
            bool recorded = takes.Length > 0;
            var clip = recorded ? takes[pick % takes.Length] : _footstepClips[pick % _footstepClips.Length];
            float pitch = (recorded ? .94f + (pick * 7 % 5) * .03f : .96f + (pick % 5) * .02f) * pitchScale;
            return PlayFootstepVoice(position, range, gain, clip, pitch);
        }

        /// <summary>A heavier double-layered step for landing from a jump, vault or drop (impact 0-1).</summary>
        public bool PlayStealthLanding(Vector3 position, float range, float gain, int variation, FootSurface surface, float impact)
        {
            impact = Mathf.Clamp01(impact);
            float boosted = gain * Mathf.Lerp(1.05f, 1.5f, impact), pitch = Mathf.Lerp(.9f, .78f, impact);
            bool played = PlayStealthFootstep(position, range * 1.2f, boosted, variation, surface, pitch);
            PlayStealthFootstep(position, range, boosted * .7f, variation + 2, surface, pitch * .93f);
            return played;
        }

        private bool PlayFootstepVoice(Vector3 position, float range, float gain, AudioClip clip, float pitch)
        {
            if (clip == null) return false;
            float requestedVolume = Mathf.Clamp01(footstepVolume * gain);
            double now = Time.realtimeSinceStartupAsDouble;
            int stealSlot = -1;
            float quietestVolume = requestedVolume;
            for (int offset = 0; offset < FootstepVoiceLimit; offset++)
            {
                int slot = (_nextFootstepVoice + offset) % FootstepVoiceLimit;
                var source = _footstepVoices[slot];
                if (source == null) source = _footstepVoices[slot] = CreateStealthVoice("FootstepVoice_" + slot, true);
                if (!source.isPlaying && now >= _footstepUntil[slot])
                {
                    AssignAndPlayFootstep(source, slot, position, range, requestedVolume, clip, pitch, now);
                    return true;
                }
                if (source.volume < quietestVolume)
                {
                    quietestVolume = source.volume;
                    stealSlot = slot;
                }
            }
            if (stealSlot >= 0)
            {
                AssignAndPlayFootstep(_footstepVoices[stealSlot], stealSlot, position, range, requestedVolume, clip, pitch, now);
                return true;
            }
            return false;
        }

        private void AssignAndPlayFootstep(AudioSource source, int slot, Vector3 position, float range, float volume, AudioClip clip, float pitch, double now)
        {
            source.transform.position = position;
            source.clip = clip;
            source.maxDistance = range;
            source.pitch = pitch;
            source.volume = volume;
            source.Play();
            _footstepUntil[slot] = now + clip.length / Mathf.Max(.2f, pitch);
            _nextFootstepVoice = (slot + 1) % FootstepVoiceLimit;
        }

        // Resources/Audio/Footsteps/<FootSurface>_<n>: recorded takes per surface (Resources-owned, never destroyed).
        private void LoadSurfaceFootsteps()
        {
            var names = System.Enum.GetNames(typeof(FootSurface));
            var found = new List<AudioClip>[names.Length];
            for (int i = 0; i < found.Length; i++) found[i] = new List<AudioClip>();
            foreach (var clip in Resources.LoadAll<AudioClip>("Audio/Footsteps"))
            {
                int split = clip.name.LastIndexOf('_');
                if (split > 0 && System.Enum.TryParse(clip.name.Substring(0, split), out FootSurface surface)) found[(int)surface].Add(clip);
            }
            _surfaceFootsteps = new AudioClip[names.Length][];
            for (int i = 0; i < found.Length; i++)
            {
                found[i].Sort((a, b) => string.CompareOrdinal(a.name, b.name));
                _surfaceFootsteps[i] = found[i].ToArray();
            }
        }

        public int RecordedFootstepTakes(FootSurface surface)
        {
            EnsureFootstepClips();
            return _surfaceFootsteps[(int)surface].Length;
        }

        public bool PlayStealthHeartbeat(float threat)
        {
            if (masterVolume <= 0f || heartbeatVolume <= 0f || threat <= .03f) return false;
            // Authored heartbeats (Heartbeat_0 = resting, Heartbeat_1 = pounding) when present: the faster the threat, the harder the take.
            AudioClip clip = null;
            if (_samples.TryGetValue(SoundCue.Heartbeat, out var takes) && takes.Length > 0)
                clip = takes[Mathf.Clamp(Mathf.FloorToInt(threat * takes.Length), 0, takes.Length - 1)];
            if (clip == null && !_clips.TryGetValue(SoundCue.Heartbeat, out clip))
            { _clips[SoundCue.Heartbeat] = clip = CreateHeartbeatClip(); _generatedClips.Add(clip); }
            if (_heartbeatVoice == null) _heartbeatVoice = CreateStealthVoice("PrivateHeartbeatVoice", false);
            _heartbeatVoice.clip = clip; _heartbeatVoice.pitch = 1f;
            _heartbeatVoice.volume = Mathf.Clamp01(heartbeatVolume * Mathf.Lerp(.08f, .75f, threat));
            _heartbeatVoice.Play(); return true;
        }

        public void StopStealthAudio()
        {
            if (_heartbeatVoice != null) _heartbeatVoice.Stop();
            for (int i = 0; i < _footstepVoices.Length; i++)
            {
                _footstepUntil[i] = 0;
                if (_footstepVoices[i] != null) _footstepVoices[i].Stop();
            }
        }

        public void StopStealthHeartbeat()
        {
            if (_heartbeatVoice != null && _heartbeatVoice.isPlaying) _heartbeatVoice.Stop();
        }

        private static AudioClip CreateFootstepClip(int variation)
        {
            const int rate = 22050;
            var samples = new float[(int)(rate * .19f)];
            var random = new System.Random(720420 + variation * 997);
            float filtered = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / rate;
                filtered = Mathf.Lerp(filtered, (float)random.NextDouble() * 2f - 1f, .28f);
                float heel = Mathf.Exp(-t * 43f) * Mathf.Sin(2f * Mathf.PI * (95f + variation * 7f) * t);
                float toeTime = Mathf.Max(0f, t - .055f);
                float toe = t >= .055f ? Mathf.Exp(-toeTime * 48f) * Mathf.Sin(2f * Mathf.PI * 130f * toeTime) * .35f : 0f;
                float grain = filtered * Mathf.Exp(-t * 29f) * .36f;
                float fadeIn = Mathf.Clamp01(t * 1200f);
                float fadeOut = Mathf.Clamp01((.19f - t) * 120f);
                samples[i] = Mathf.Clamp((heel * .68f + toe + grain) * fadeIn * fadeOut, -.85f, .85f);
            }
            var clip = AudioClip.Create("Footstep_" + variation, samples.Length, 1, rate, false);
            clip.SetData(samples, 0); return clip;
        }

        private static AudioClip CreateHeartbeatClip()
        {
            const int rate = 22050;
            var samples = new float[(int)(rate * .34f)];
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / rate;
                float first = Mathf.Sin(2f * Mathf.PI * 57f * t) * Mathf.Exp(-t * 32f) * Mathf.Clamp01(t * 800f);
                float delayed = Mathf.Max(0f, t - .115f);
                float second = t >= .115f ? Mathf.Sin(2f * Mathf.PI * 49f * delayed) * Mathf.Exp(-delayed * 35f) * Mathf.Clamp01(delayed * 800f) * .63f : 0f;
                samples[i] = (first + second) * .78f * Mathf.Clamp01((.34f - t) * 120f);
            }
            var clip = AudioClip.Create("PrivateHeartbeat", samples.Length, 1, rate, false);
            clip.SetData(samples, 0); return clip;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public int StealthVoiceCount
        {
            get { int count = _heartbeatVoice != null ? 1 : 0; foreach (var source in _footstepVoices) if (source != null) count++; return count; }
        }
        public bool HeartbeatVoicePlaying => _heartbeatVoice != null && _heartbeatVoice.isPlaying;
        public int GeneratedClipCount => _generatedClips.Count;
        public int PlayingStealthVoices
        {
            get { int count = HeartbeatVoicePlaying ? 1 : 0; foreach (var source in _footstepVoices) if (source != null && source.isPlaying) count++; return count; }
        }
#endif
    }
}
