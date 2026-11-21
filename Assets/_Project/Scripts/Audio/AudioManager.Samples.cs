using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Audio
{
    /// <summary>
    /// Authored one-shots shipped under Resources/Audio/Sfx and named "&lt;SoundCue&gt;_&lt;n&gt;". A cue with
    /// variants picks one at random (never the same twice running) with a little pitch drift. Every cue
    /// still owns its generated clip, so a missing or renamed file only costs the upgrade.
    /// These clips belong to the Resources cache, so they are deliberately not tracked in
    /// <c>_generatedClips</c> and are never destroyed with the manager.
    /// </summary>
    public partial class AudioManager
    {
        private const string SampleFolder = "Audio/Sfx";
        private readonly Dictionary<SoundCue, AudioClip[]> _samples = new Dictionary<SoundCue, AudioClip[]>();
        private readonly Dictionary<SoundCue, int> _lastSample = new Dictionary<SoundCue, int>();

        [Header("Recorded Cues")]
        [Range(0f, .25f)] public float samplePitchVariance = .06f;

        private void LoadSampleVariants()
        {
            var found = new Dictionary<SoundCue, List<AudioClip>>();
            foreach (var clip in Resources.LoadAll<AudioClip>(SampleFolder))
            {
                int split = clip.name.LastIndexOf('_');
                if (split <= 0 || !System.Enum.TryParse(clip.name.Substring(0, split), out SoundCue cue)) continue;
                if (!found.TryGetValue(cue, out var list)) found[cue] = list = new List<AudioClip>();
                list.Add(clip);
            }
            foreach (var pair in found)
            {
                pair.Value.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
                _samples[pair.Key] = pair.Value.ToArray();
            }
        }

        public bool HasRecordedVariants(SoundCue cue) => _samples.TryGetValue(cue, out var variants) && variants.Length > 0;

        private AudioClip ResolveClip(SoundCue cue, out float pitch)
        {
            pitch = 1f;
            if (_samples.TryGetValue(cue, out var variants) && variants.Length > 0)
            {
                int pick;
                if (variants.Length > 1 && _lastSample.TryGetValue(cue, out int last))
                {
                    pick = Random.Range(0, variants.Length - 1);
                    if (pick >= last) pick++;
                }
                else pick = Random.Range(0, variants.Length);
                _lastSample[cue] = pick;
                pitch = 1f + Random.Range(-samplePitchVariance, samplePitchVariance);
                if (variants[pick] != null) return variants[pick];
            }
            return _clips.TryGetValue(cue, out var generated) ? generated : null;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public SoundCue LastCue { get; private set; }
        public AudioClip LastClip { get; private set; }
        /// <summary>The last few cues played, oldest first (layered cues land in the same frame).</summary>
        public readonly List<SoundCue> RecentCues = new List<SoundCue>();
#endif
        private void NoteCue(SoundCue cue, AudioClip clip)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            LastCue = cue; LastClip = clip;
            RecentCues.Add(cue);
            if (RecentCues.Count > 8) RecentCues.RemoveAt(0);
#endif
        }
    }
}
