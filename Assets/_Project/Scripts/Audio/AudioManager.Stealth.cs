using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Audio
{
    public partial class AudioManager
    {
        private const int FootstepVoiceLimit = 12;
        private readonly AudioSource[] _footstepVoices = new AudioSource[FootstepVoiceLimit];
        private AudioClip[] _footstepClips;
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
            _generatedClips.Clear(); _clips.Clear(); _footstepClips = null;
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

        public bool PlayStealthFootstep(Vector3 position, float range, float gain, int variation)
        {
            if (masterVolume <= 0f || footstepVolume <= 0f || gain <= 0f || range <= .65f) return false;
            EnsureFootstepClips();
            for (int offset = 0; offset < FootstepVoiceLimit; offset++)
            {
                int slot = (_nextFootstepVoice + offset) % FootstepVoiceLimit;
                var source = _footstepVoices[slot];
                if (source != null && source.isPlaying) continue;
                if (source == null) source = _footstepVoices[slot] = CreateStealthVoice("FootstepVoice_" + slot, true);
                source.transform.position = position;
                source.clip = _footstepClips[(variation & int.MaxValue) % _footstepClips.Length];
                source.maxDistance = range;
                source.pitch = .96f + ((variation & int.MaxValue) % 5) * .02f;
                source.volume = Mathf.Clamp01(masterVolume * footstepVolume * gain);
                source.Play(); _nextFootstepVoice = (slot + 1) % FootstepVoiceLimit;
                return true;
            }
            return false;
        }

        public bool PlayStealthHeartbeat(float threat)
        {
            if (masterVolume <= 0f || heartbeatVolume <= 0f || threat <= .03f) return false;
            if (!_clips.TryGetValue(SoundCue.Heartbeat, out var clip))
            { _clips[SoundCue.Heartbeat] = clip = CreateHeartbeatClip(); _generatedClips.Add(clip); }
            if (_heartbeatVoice == null) _heartbeatVoice = CreateStealthVoice("PrivateHeartbeatVoice", false);
            _heartbeatVoice.clip = clip; _heartbeatVoice.pitch = 1f;
            _heartbeatVoice.volume = Mathf.Clamp01(masterVolume * heartbeatVolume * Mathf.Lerp(.08f, .75f, threat));
            _heartbeatVoice.Play(); return true;
        }

        public void StopStealthAudio()
        {
            if (_heartbeatVoice != null) _heartbeatVoice.Stop();
            for (int i = 0; i < _footstepVoices.Length; i++) if (_footstepVoices[i] != null) _footstepVoices[i].Stop();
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
