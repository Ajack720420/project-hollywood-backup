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
            int variant = _variant;
            _variant = (_variant + 1) % Variants;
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

        public static void StuntBoost(Vector3 position)
        {
            if (!Application.isPlaying || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            Play(Cached("stunt_boost", BuildStuntBoost), position, .78f, 6f, 75f, Random.Range(.97f, 1.05f));
        }

        public static void StuntChime(Vector3 position)
        {
            if (!Application.isPlaying || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            Play(Cached("stunt_chime", BuildStuntChime), position, .72f, 8f, 95f, 1f);
        }

        public static void StuntSmash(Vector3 position)
        {
            if (!Application.isPlaying || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            Play(Cached("stunt_smash", BuildStuntSmash), position, .68f, 5f, 65f, Random.Range(.88f, 1.12f));
        }

        public static void SteelPing(Vector3 position, float pitchMul = 1f)
        {
            if (!Application.isPlaying || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            Play(Cached("steel_ping", BuildSteelPing), position, .78f, 6f, 95f, pitchMul * Random.Range(.97f, 1.03f));
        }

        public static void TargetBreak(Vector3 position)
        {
            if (!Application.isPlaying || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            Play(Cached("target_break", BuildTargetBreak), position, .75f, 5f, 70f, Random.Range(.92f, 1.08f));
        }

        public static void BarrelBoom(Vector3 position)
        {
            if (!Application.isPlaying || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            Play(Cached("barrel_boom", BuildBarrelBoom), position, .95f, 10f, 130f, Random.Range(.95f, 1.05f));
        }

        public static void ZombieHit(Vector3 position, bool headshot)
        {
            if (!Application.isPlaying || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            Play(Cached(headshot ? "zombie_headshot" : "zombie_hit", () => BuildZombieHit(headshot)), position, headshot ? .9f : .72f, 5f, 75f, Random.Range(.93f, 1.07f));
        }

        public static void ZombieDeath(Vector3 position)
        {
            if (!Application.isPlaying || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            Play(Cached("zombie_death", BuildZombieDeath), position, .74f, 6f, 80f, Random.Range(.90f, 1.10f));
        }

        public static void ZombieGroan(Vector3 position)
        {
            if (!Application.isPlaying || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            Play(Cached("zombie_groan", BuildZombieGroan), position, .58f, 5f, 65f, Random.Range(.86f, 1.14f));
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
            if (Voices.Count >= MaxVoices)
            {
                var first = Voices[0];
                Voices.RemoveAt(0);
                first.Stop();
                Object.Destroy(first.gameObject);
            }
            var source = SpatialOneShot.Play(clip, position, volume, maxDistance, minDistance, pitch,
                AudioRolloffMode.Logarithmic, "Gun audio — " + clip.name);
            Voices.Add(source);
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

        private static AudioClip BuildStuntBoost()
        {
            int n = (int)(Rate * .48f);
            var samples = new float[n];
            var rng = new System.Random(7101);
            float phase = 0f, low = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, u = t / .48f;
                float freq = Mathf.Lerp(115f, 490f, u * u);
                phase += 2f * Mathf.PI * freq / Rate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                low += (noise - low) * .16f;
                float env = Mathf.Clamp01(t / .025f) * Mathf.Exp(-t * 4.5f);
                samples[i] = (float)System.Math.Tanh((Mathf.Sin(phase) * .7f + low * 1.15f) * env * 1.4f);
            }
            return Make("stunt_boost", samples, false);
        }

        private static AudioClip BuildStuntChime()
        {
            int n = (int)(Rate * .58f);
            var samples = new float[n];
            float[] notes = { 523.25f, 659.25f, 783.99f, 1174.66f };
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, s = 0f;
                for (int k = 0; k < notes.Length; k++)
                {
                    float dt = t - k * .032f;
                    if (dt > 0f) s += Mathf.Sin(2f * Mathf.PI * notes[k] * dt) * Mathf.Exp(-dt * 6.5f) * .36f;
                }
                samples[i] = (float)System.Math.Tanh(s);
            }
            return Make("stunt_chime", samples, false);
        }

        private static AudioClip BuildStuntSmash()
        {
            int n = (int)(Rate * .32f);
            var samples = new float[n];
            var rng = new System.Random(7109);
            float low = 0f, phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                low += (noise - low) * .22f;
                phase += 2f * Mathf.PI * Mathf.Lerp(160f, 52f, Mathf.Clamp01(t / .16f)) / Rate;
                samples[i] = (float)System.Math.Tanh((noise * Mathf.Exp(-t * 36f) * .7f + low * Mathf.Exp(-t * 14f) * .9f + Mathf.Sin(phase) * Mathf.Exp(-t * 16f) * .8f));
            }
            return Make("stunt_smash", samples, false);
        }

        private static AudioClip BuildSteelPing()
        {
            int n = (int)(Rate * .46f);
            var samples = new float[n];
            float[] partials = { 1318.5f, 1975.5f, 2793.8f, 4186.0f };
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, s = 0f;
                for (int k = 0; k < partials.Length; k++)
                    s += Mathf.Sin(2f * Mathf.PI * partials[k] * t) * Mathf.Exp(-t * (9f + k * 4.5f)) * (.45f / (k + 1));
                samples[i] = (float)System.Math.Tanh(s * 1.6f);
            }
            return Make("steel_ping", samples, false);
        }

        private static AudioClip BuildTargetBreak()
        {
            int n = (int)(Rate * .28f);
            var samples = new float[n];
            var rng = new System.Random(7301);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float crisp = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 28f);
                float tinkle = (Mathf.Sin(2f * Mathf.PI * 3100f * t) + Mathf.Sin(2f * Mathf.PI * 4650f * t)) * .3f * Mathf.Exp(-t * 20f);
                samples[i] = (float)System.Math.Tanh(crisp + tinkle);
            }
            return Make("target_break", samples, false);
        }

        private static AudioClip BuildBarrelBoom()
        {
            int n = (int)(Rate * .78f);
            var samples = new float[n];
            var rng = new System.Random(7411);
            float phase = 0f, low = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                low += (noise - low) * .08f;
                phase += 2f * Mathf.PI * Mathf.Lerp(110f, 36f, Mathf.Clamp01(t / .35f)) / Rate;
                float sub = Mathf.Sin(phase) * Mathf.Exp(-t * 4.8f);
                samples[i] = (float)System.Math.Tanh((noise * Mathf.Exp(-t * 14f) * .5f + low * Mathf.Exp(-t * 4.5f) * 1.4f + sub * 1.2f) * 1.3f);
            }
            return Make("barrel_boom", samples, false);
        }

        private static AudioClip BuildZombieHit(bool headshot)
        {
            int n = (int)(Rate * (headshot ? .24f : .18f));
            var samples = new float[n];
            var rng = new System.Random(headshot ? 7507 : 7517);
            float phase = 0f, low = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                low += (noise - low) * .25f;
                phase += 2f * Mathf.PI * Mathf.Lerp(headshot ? 520f : 190f, 70f, Mathf.Clamp01(t / .09f)) / Rate;
                float pop = headshot ? Mathf.Sin(2f * Mathf.PI * 1650f * t) * Mathf.Exp(-t * 34f) * .55f : 0f;
                samples[i] = (float)System.Math.Tanh(low * Mathf.Exp(-t * 22f) + Mathf.Sin(phase) * Mathf.Exp(-t * 24f) + pop);
            }
            return Make(headshot ? "zombie_headshot" : "zombie_hit", samples, false);
        }

        private static AudioClip BuildZombieDeath()
        {
            int n = (int)(Rate * .46f);
            var samples = new float[n];
            var rng = new System.Random(7603);
            float phase = 0f, low = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                low += (noise - low) * .12f;
                float freq = Mathf.Lerp(145f, 58f, t / .46f);
                phase += 2f * Mathf.PI * freq / Rate;
                float env = Mathf.Clamp01(t / .04f) * Mathf.Exp(-t * 3.8f);
                samples[i] = (float)System.Math.Tanh((Mathf.Sin(phase) * .75f + Mathf.Sin(phase * 1.5f) * .35f + low * .6f) * env * 1.3f);
            }
            return Make("zombie_death", samples, false);
        }

        private static AudioClip BuildZombieGroan()
        {
            int n = (int)(Rate * .42f);
            var samples = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float freq = Mathf.Lerp(95f, 118f, Mathf.Sin(t * 7f) * .5f + .5f);
                phase += 2f * Mathf.PI * freq / Rate;
                float env = Mathf.Sin(Mathf.PI * t / .42f);
                samples[i] = (float)System.Math.Tanh((Mathf.Sin(phase) * .6f + Mathf.Sin(phase * 2.03f) * .3f) * env);
            }
            return Make("zombie_groan", samples, false);
        }

        private static AudioClip Make(string name, float[] samples, bool loop)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
