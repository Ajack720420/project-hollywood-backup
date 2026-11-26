using System;
using UnityEngine;

namespace ProjectHollywood.Audio
{
    /// <summary>
    /// A character's mouth on every peer: one 3D voice that follows their head and plays the lines the host sends
    /// (NetworkPlayerCharacter.Voice). One line at a time; a more important line that interrupts cuts the current one
    /// off. It lives beside the character, not under it, so a last scream finishes even if the body goes away.
    /// </summary>
    public sealed class CharacterVoice : MonoBehaviour
    {
        public const string VolumePreference = "ph.audio.voices";
        private const float DefaultVolume = 1f;
        // The tail of a line the next one may start over (a peer's clock is a few frames off the host's).
        private const float OverlapSeconds = .25f;
        private const float HeadSearchSeconds = 2f;

        private static float s_Volume = -1f;
        private static AnimationCurve s_Rolloff;

        /// <summary>The player's Character voices volume (Controls &amp; Audio), 0-1.</summary>
        public static float Volume
        {
            get { if (s_Volume < 0f) s_Volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumePreference, DefaultVolume)); return s_Volume; }
            set { s_Volume = Mathf.Clamp01(float.IsNaN(value) ? DefaultVolume : value); PlayerPrefs.SetFloat(VolumePreference, s_Volume); PlayerPrefs.Save(); }
        }

        /// <summary>A line started on this peer (tests, review tools).</summary>
        public static event Action<CharacterVoice, VoiceLine, AudioClip> Played;

        private AudioSource _source;
        private Transform _follow, _head;
        private float _nextHeadSearch;
        private int _headMisses;
        private byte _priority;
        private bool _released;

        public VoiceLine LastLine { get; private set; }
        public AudioClip LastClip { get; private set; }
        public int LinesPlayed { get; private set; }
        public Transform Follows => _follow;
        public bool Speaking => _source != null && _source.isPlaying;

        public static CharacterVoice Create(Transform follow, string label)
        {
            var go = new GameObject("Voice " + label);
            var voice = go.AddComponent<CharacterVoice>();
            voice._follow = follow;
            var source = voice._source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.spread = 25f;
            source.priority = 40;   // above footsteps and one-shots when voices run short
            source.rolloffMode = AudioRolloffMode.Custom;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Rolloff);
            source.maxDistance = 24f;
            voice.Follow();
            return voice;
        }

        // Loud up close, falling off like a voice in the open and silent at the line's range (a log curve never reaches zero).
        private static AnimationCurve Rolloff => s_Rolloff ??= new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(.06f, .92f), new Keyframe(.15f, .55f), new Keyframe(.3f, .28f),
            new Keyframe(.55f, .1f), new Keyframe(.8f, .03f), new Keyframe(1f, 0f));

        /// <summary>Starts a line unless something that matters more is being said. True when it plays.</summary>
        public bool Play(AudioClip clip, VoiceLineSpec spec, VoiceLine line)
        {
            if (clip == null || _source == null || !spec.Valid) return false;
            if (_source.isPlaying && _source.clip != null)
            {
                float left = (_source.clip.length - _source.time) / Mathf.Max(.1f, Mathf.Abs(_source.pitch));
                bool wins = spec.Interrupts && spec.Priority > _priority;
                if (!wins && left > OverlapSeconds) return false;
            }
            Follow();
            _source.Stop();
            _source.clip = clip;
            _source.maxDistance = Mathf.Max(2f, spec.Range);
            _source.volume = Mathf.Clamp01(spec.Gain) * Volume;
            _source.Play();
            _priority = spec.Priority;
            LastLine = line; LastClip = clip; LinesPlayed++;
            Played?.Invoke(this, line, clip);
            return true;
        }

        /// <summary>The character is going: finish the current line where they were, then go.</summary>
        public void Release()
        {
            _released = true;
            if (!Speaking) Destroy(gameObject);
        }

        private void LateUpdate()
        {
            if (_released || _follow == null)
            {
                if (!Speaking && !AudioListener.pause) Destroy(gameObject);
                return;
            }
            Follow();
        }

        private void Follow()
        {
            if (_follow == null) return;
            // Looked for again when the body showing changes (a survivor look swap hides the old one); a rig without one
            // stops being searched after a few goes and the voice sits at head height.
            if ((_head == null || !_head.gameObject.activeInHierarchy) && Time.unscaledTime >= _nextHeadSearch && _headMisses < 5)
            {
                _nextHeadSearch = Time.unscaledTime + HeadSearchSeconds;
                _head = FindHead(_follow);
                _headMisses = _head == null ? _headMisses + 1 : 0;
            }
            transform.position = _head != null && _head.gameObject.activeInHierarchy
                ? _head.position : _follow.position + Vector3.up * 1.55f;
        }

        /// <summary>The head bone of whichever body is showing (the game rigs' "head", or a Mixamo / CC head). A mesh
        /// object that happens to be called "Head" is skipped: it sits at the model's feet.</summary>
        public static Transform FindHead(Transform root)
        {
            if (root == null) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(false))
            {
                string n = t.name;
                if ((n == "head" || string.Equals(n, "mixamorig:Head", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(n, "CC_Base_Head", StringComparison.OrdinalIgnoreCase)) && !t.TryGetComponent<Renderer>(out _)) return t;
            }
            return null;
        }
    }
}
