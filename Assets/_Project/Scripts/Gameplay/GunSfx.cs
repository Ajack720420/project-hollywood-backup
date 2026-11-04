using System.Collections.Generic;
using ProjectHollywood.Audio;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Gunshots, the car horn and the engine loop for the hangout. They play authored files when present: isolated shots from the
    /// Free Firearm library (CC0) in Resources/Audio/Guns, and the horn and a V8 idle loop in Resources/Audio/Vehicles (built by
    /// build_redesign_sfx.py). The synthesised versions (noise bursts, a low thump and a slap-back echo; stacked partials) stay as
    /// the fallback. Each gun has a few takes so a burst of fire does not sound like one sample repeated.
    /// </summary>
    public static class GunSfx
    {
        private const int Rate = 22050, Variants = 3;
        private static readonly Dictionary<string, AudioClip> Clips = new Dictionary<string, AudioClip>();
        private static readonly List<AudioSource> Voices = new List<AudioSource>();
        private const int MaxVoices = 14;
        private static int _variant;

        public static void Shot(HangoutGun gun, Vector3 position, float volume = 1f)
        {
            if (!Application.isPlaying || gun == HangoutGun.Fists) return;
            int variant = _variant++ % Variants;
            var takes = Recorded(gun);
            var clip = takes.Length > 0 && takes[variant % takes.Length] ? takes[variant % takes.Length] : Cached($"shot_{gun}_{variant}", () => BuildShot(gun, variant));
            float far = gun == HangoutGun.Shotgun ? 70f : gun == HangoutGun.Pistol ? 55f : 45f;
            Play(clip, position, volume * (gun == HangoutGun.Smg ? .85f : 1f), 3f, far, Random.Range(.96f, 1.04f));
        }

        public static void Horn(Vector3 position, float volume = 1f)
        {
            if (!Application.isPlaying) return;
            var recorded = Resources.Load<AudioClip>("Audio/Vehicles/CarHorn");
            Play(recorded ? recorded : Cached("horn", BuildHorn), position, volume, 4f, 60f, 1f);
        }

        private static Dictionary<HangoutGun, AudioClip[]> _recorded;

        /// <summary>The authored takes for a gun (Resources/Audio/Guns/&lt;Gun&gt;_&lt;n&gt;), empty when none are shipped.</summary>
        public static AudioClip[] Recorded(HangoutGun gun)
        {
            if (_recorded == null)
            {
                _recorded = new Dictionary<HangoutGun, AudioClip[]>();
                foreach (var kind in new[] { HangoutGun.Pistol, HangoutGun.Smg, HangoutGun.Shotgun })
                {
                    var takes = new List<AudioClip>();
                    for (int i = 0; i < 8; i++) { var take = Resources.Load<AudioClip>($"Audio/Guns/{kind}_{i}"); if (take) takes.Add(take); }
                    _recorded[kind] = takes.ToArray();
                }
            }
            return _recorded.TryGetValue(gun, out var found) ? found : System.Array.Empty<AudioClip>();
        }

        /// <summary>One second of idle-to-rev engine; played looped, its pitch follows the car's speed.</summary>
        public static AudioClip EngineClip()
        {
            var recorded = Resources.Load<AudioClip>("Audio/Vehicles/EngineLoop");
            return recorded ? recorded : Cached("engine", BuildEngine);
        }

        private static AudioClip Cached(string key, System.Func<AudioClip> build)
        {
            if (!Clips.TryGetValue(key, out var clip) || !clip) Clips[key] = clip = build();
            return clip;
        }

        private static void Play(AudioClip clip, Vector3 position, float volume, float minDistance, float maxDistance, float pitch)
        {
            if (!clip) return;
            Voices.RemoveAll(s => !s);
            if (Voices.Count >= MaxVoices) { var first = Voices[0]; Voices.RemoveAt(0); if (first) Object.Destroy(first.gameObject); }
            var go = new GameObject("Gun audio — " + clip.name) { hideFlags = HideFlags.DontSave };
            go.transform.position = position;
            var source = go.AddComponent<AudioSource>();
            Voices.Add(source);
            source.clip = clip; source.spatialBlend = 1f; source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = minDistance; source.maxDistance = maxDistance; source.pitch = pitch;
            source.volume = Mathf.Clamp01((AudioManager.Instance ? AudioManager.Instance.masterVolume : .65f) * volume);
            source.Play();
            Object.Destroy(go, clip.length / Mathf.Max(.5f, pitch) + .15f);
        }

        // ---------------------------------------------------------------- synthesis
        private static AudioClip BuildShot(HangoutGun gun, int variant)
        {
            float duration = gun == HangoutGun.Pistol ? .42f : gun == HangoutGun.Smg ? .22f : .8f;
            float crackDecay = gun == HangoutGun.Pistol ? 95f : gun == HangoutGun.Smg ? 125f : 55f;
            float bodyDecay = gun == HangoutGun.Pistol ? 17f : gun == HangoutGun.Smg ? 28f : 7.5f;
            float thumpStart = gun == HangoutGun.Pistol ? 175f : gun == HangoutGun.Smg ? 215f : 95f;
            float thumpEnd = gun == HangoutGun.Pistol ? 60f : gun == HangoutGun.Smg ? 95f : 38f;
            float lowpass = gun == HangoutGun.Pistol ? .24f : gun == HangoutGun.Smg ? .32f : .13f;
            int n = Mathf.CeilToInt(duration * Rate);
            var samples = new float[n];
            var rng = new System.Random(4000 + (int)gun * 97 + variant * 13);
            float low = 0f, phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                low += (noise - low) * lowpass;
                float thumpFrequency = Mathf.Lerp(thumpStart, thumpEnd, Mathf.Clamp01(t / (duration * .35f)));
                phase += 2f * Mathf.PI * thumpFrequency / Rate;
                float crack = noise * Mathf.Exp(-t * crackDecay) * .7f;
                float body = low * Mathf.Exp(-t * bodyDecay) * 1.25f;
                float thump = Mathf.Sin(phase) * Mathf.Exp(-t * bodyDecay * 1.25f) * .8f;
                samples[i] = crack + body + thump;
            }
            // A slap-back off the buildings: the same shot again, later and quieter.
            int echo = (int)(Rate * (gun == HangoutGun.Shotgun ? .13f : .085f));
            for (int i = n - 1; i >= echo; i--) samples[i] += samples[i - echo] * (gun == HangoutGun.Smg ? .12f : .24f);
            for (int i = 0; i < n; i++)
            {
                float fade = Mathf.Clamp01((n - i) / (Rate * .02f));   // the last 20 ms ease out so nothing clicks
                samples[i] = (float)System.Math.Tanh(samples[i] * 1.5) * fade;
            }
            return Make($"gun_{gun}_{variant}", samples, false);
        }

        private static AudioClip BuildHorn()
        {
            int n = (int)(Rate * .62f);
            var samples = new float[n];
            float[] notes = { 392f, 494f };   // a major third: the classic two-note honk
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, s = 0f;
                foreach (float f in notes)
                    s += Mathf.Sin(2f * Mathf.PI * f * t) + .45f * Mathf.Sin(2f * Mathf.PI * f * 2f * t) + .22f * Mathf.Sin(2f * Mathf.PI * f * 3f * t) + .1f * Mathf.Sin(2f * Mathf.PI * f * 5f * t);
                float attack = Mathf.Clamp01(t / .018f), release = Mathf.Clamp01((.62f - t) / .09f);
                samples[i] = (float)System.Math.Tanh(s * .5f) * .75f * attack * release;
            }
            return Make("car_horn", samples, false);
        }

        private static AudioClip BuildEngine()
        {
            // Every partial is a whole number of cycles per second, so the loop joins without a click.
            int n = Rate;
            var samples = new float[n];
            const int fundamental = 46;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, s = 0f;
                for (int k = 1; k <= 9; k++)
                    s += Mathf.Sin(2f * Mathf.PI * fundamental * k * t + k * .7f) / Mathf.Pow(k, .85f);
                // The chug of the cylinders: a slow beat on top (12 cycles a second).
                float chug = .72f + .28f * Mathf.Sin(2f * Mathf.PI * 12f * t);
                s += .35f * Mathf.Sin(2f * Mathf.PI * 203f * t) + .18f * Mathf.Sin(2f * Mathf.PI * 311f * t);
                samples[i] = (float)System.Math.Tanh(s * .28f * chug) * .6f;
            }
            return Make("car_engine", samples, true);
        }

        private static AudioClip Make(string name, float[] samples, bool loop)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
