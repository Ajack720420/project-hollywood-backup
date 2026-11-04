using UnityEngine;

namespace ProjectHollywood.Audio
{
    // Procedural cues for "Leak the Receipts". Same deterministic approach as the base cues.
    public partial class AudioManager
    {
        /// <summary>The clip a looping or held voice should use: the first authored take when there is one, else the generated clip.</summary>
        public AudioClip ClipFor(SoundCue cue)
        {
            if (_samples.TryGetValue(cue, out var takes) && takes.Length > 0 && takes[0] != null) return takes[0];
            return _clips.TryGetValue(cue, out var clip) ? clip : null;
        }

        private void BuildReceiptClips()
        {
            _clips[SoundCue.Ringtone] = CreateSequenceClip("BurnerRingtone", new[] { 1320f, 1760f, 1320f, 1760f, 0f, 1320f, 1760f, 1320f, 1760f }, .075f, false);
            _clips[SoundCue.Siren] = CreateSirenClip();
            _clips[SoundCue.Shout] = CreateSequenceClip("TakeThatShout", new[] { 180f, 150f, 0f, 190f, 140f }, .14f, true);
            _clips[SoundCue.Explosion] = CreateToneClip("GateBreach", 1.1f, 90f, 30f, true);
            _clips[SoundCue.Leak] = CreateSequenceClip("LeakChime", new[] { 660f, 880f, 1320f }, .09f, false);
            _clips[SoundCue.Shred] = CreateToneClip("Shredder", .5f, 120f, 95f, true);
            _clips[SoundCue.CameraFlash] = CreateSequenceClip("PaparazziFlash", new[] { 2400f, 0f, 3600f, 3900f, 4200f }, .045f, true);
            _clips[SoundCue.AirHorn] = CreateAirHornClip();
            _clips[SoundCue.Dial] = CreateSequenceClip("TipLineDial", new[] { 941f, 0f, 852f, 0f, 770f, 0f, 941f }, .06f, false);
        }

        private static AudioClip CreateSequenceClip(string name, float[] notes, float noteSeconds, bool gritty)
        {
            const int sampleRate = 22050;
            int perNote = Mathf.RoundToInt(noteSeconds * sampleRate);
            var samples = new float[perNote * notes.Length];
            var rng = new System.Random(name.GetHashCode());
            float phase = 0f;
            for (int n = 0; n < notes.Length; n++)
            {
                for (int i = 0; i < perNote; i++)
                {
                    float t = (float)i / perNote;
                    float env = Mathf.Clamp01(t * 12f) * Mathf.Clamp01((1f - t) * 8f);
                    float signal = 0f;
                    if (notes[n] > 0f)
                    {
                        phase += 2f * Mathf.PI * notes[n] / sampleRate;
                        // Square-ish wave reads as a cheap phone speaker; grit makes the shout a bark.
                        signal = Mathf.Sign(Mathf.Sin(phase)) * .35f + Mathf.Sin(phase * 2f) * .2f;
                        if (gritty) signal = signal * .6f + ((float)rng.NextDouble() * 2f - 1f) * .4f;
                    }
                    samples[n * perNote + i] = Mathf.Clamp(signal * env * .5f, -1f, 1f);
                }
            }
            var clip = AudioClip.Create(name, samples.Length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreateAirHornClip()
        {
            // Three stacked buzzy saws, the classic DJ "BWAAAP".
            const int sampleRate = 22050;
            int count = Mathf.RoundToInt(.9f * sampleRate);
            var samples = new float[count];
            float a = 0f, b = 0f, c = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float bend = 1f + Mathf.Clamp01(t * 8f) * .04f;
                a += 2f * Mathf.PI * 466f * bend / sampleRate;
                b += 2f * Mathf.PI * 587f * bend / sampleRate;
                c += 2f * Mathf.PI * 698f * bend / sampleRate;
                float saw = (Mathf.Repeat(a, 2f * Mathf.PI) + Mathf.Repeat(b, 2f * Mathf.PI) + Mathf.Repeat(c, 2f * Mathf.PI)) / (3f * Mathf.PI) - 1f;
                float env = Mathf.Clamp01(t * 30f) * Mathf.Clamp01((.9f - t) * 6f);
                samples[i] = Mathf.Clamp(saw * env * .45f, -1f, 1f);
            }
            var clip = AudioClip.Create("DjAirHorn", count, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreateSirenClip()
        {
            const int sampleRate = 22050;
            int count = Mathf.RoundToInt(2.4f * sampleRate);
            var samples = new float[count];
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float freq = Mathf.Lerp(620f, 1180f, .5f + .5f * Mathf.Sin(t * Mathf.PI * 1.6f));
                phase += 2f * Mathf.PI * freq / sampleRate;
                float env = Mathf.Clamp01(t * 6f) * Mathf.Clamp01((2.4f - t) * 4f);
                samples[i] = Mathf.Sin(phase) * env * .32f;
            }
            var clip = AudioClip.Create("FedSiren", count, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
