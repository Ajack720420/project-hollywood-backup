#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    /// <summary>
    /// The daytime bed of birdsong NightAmbienceDirector plays on a map by day (MapLandmarks.Map.daylight) where the summer
    /// night plays crickets: a 24 s mono loop of synthesised calls (short chirps in runs, a trilling warble, a two-note whistle,
    /// a soft dove's coo) at random gaps over a faint leaf rustle, written once to Resources/Audio/Ambience/DaytimeBirds.wav
    /// (delete the file to draw it again). It starts and ends in near silence so the loop has no seam.
    /// </summary>
    public static class FreakwoodHillsBirds
    {
        public const string ClipPath = "Assets/_Project/Resources/Audio/Ambience/DaytimeBirds.wav";
        const int Rate = 44100;
        const float Seconds = 24f;

        [MenuItem("ProjectHollywood/Freakwood Hills/Draw Daytime Birds Clip")]
        public static void EnsureClip()
        {
            if (File.Exists(ClipPath)) return;
            var buf = Draw();
            Directory.CreateDirectory(Path.GetDirectoryName(ClipPath));
            using (var stream = new FileStream(ClipPath, FileMode.Create))
            using (var w = new BinaryWriter(stream))
            {
                int bytes = buf.Length * 2;
                w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + bytes); w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(bytes);
                foreach (float s in buf) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(s * 32767f), -32767, 32767));
            }
            AssetDatabase.ImportAsset(ClipPath, ImportAssetOptions.ForceSynchronousImport);
        }

        static float[] Draw()
        {
            var buf = new float[(int)(Rate * Seconds)];
            var rnd = new System.Random(5);
            // Leaf rustle: noise through a one-pole low-pass, swelling slowly.
            float lp = 0f;
            for (int i = 0; i < buf.Length; i++)
            {
                lp += ((float)rnd.NextDouble() * 2f - 1f - lp) * .06f;
                buf[i] += lp * .05f * (.6f + .4f * Mathf.Sin(i / (float)Rate * .7f));
            }
            double t = .6;
            while (t < Seconds - 2.2)
            {
                double dur;
                switch (rnd.Next(4))
                {
                    case 0: dur = Chirps(buf, t, 3100 + rnd.Next(1300), 3 + rnd.Next(4)); break;
                    case 1: dur = Warble(buf, t, 2300 + rnd.Next(1000), rnd); break;
                    case 2: dur = Whistle(buf, t, 2600 + rnd.Next(900)); break;
                    default: dur = Coo(buf, t, 470 + rnd.Next(120)); break;
                }
                t += dur + .5 + rnd.NextDouble() * 2.4;
            }
            float peak = 0f;
            foreach (float s in buf) peak = Mathf.Max(peak, Mathf.Abs(s));
            int fade = Rate / 2;
            for (int i = 0; i < buf.Length; i++)
            {
                float edge = Mathf.Min(1f, Mathf.Min(i, buf.Length - 1 - i) / (float)fade);
                buf[i] = buf[i] / Mathf.Max(peak, .001f) * .7f * edge;
            }
            return buf;
        }

        /// <summary>One note: a pitch gliding f0 to f1 with a little vibrato, a rounded envelope and a quiet second harmonic.</summary>
        static void Note(float[] buf, double start, double dur, float f0, float f1, float amp, float vibratoHz = 0f, float vibratoDepth = 0f, float harmonic = .25f)
        {
            int s0 = (int)(start * Rate), n = (int)(dur * Rate);
            double phase = 0;
            for (int i = 0; i < n && s0 + i < buf.Length; i++)
            {
                float x = i / (float)n;
                float f = Mathf.Lerp(f0, f1, x) * (1f + vibratoDepth * Mathf.Sin(2f * Mathf.PI * vibratoHz * i / Rate));
                phase += 2.0 * Math.PI * f / Rate;
                float env = Mathf.Pow(Mathf.Sin(Mathf.PI * x), .7f);
                buf[s0 + i] += (Mathf.Sin((float)phase) + harmonic * Mathf.Sin((float)phase * 2f)) * env * amp;
            }
        }

        static double Chirps(float[] buf, double t, float f, int count)
        {
            for (int i = 0; i < count; i++) Note(buf, t + i * .13, .09, f, f * 1.35f, .22f);
            return count * .13;
        }

        static double Warble(float[] buf, double t, float f, System.Random rnd)
        {
            for (int i = 0; i < 14; i++)
            {
                float a = f * (1f + (float)rnd.NextDouble() * .5f);
                Note(buf, t + i * .045, .05, a, a * (i % 2 == 0 ? 1.2f : .85f), .16f);
            }
            return .65;
        }

        static double Whistle(float[] buf, double t, float f)
        {
            Note(buf, t, .28, f, f * 1.25f, .2f, 6f, .012f);
            Note(buf, t + .32, .36, f * 1.25f, f * .9f, .2f, 6f, .012f);
            return .7;
        }

        static double Coo(float[] buf, double t, float f)
        {
            for (int i = 0; i < 3; i++) Note(buf, t + i * .42, .34, f * (i == 1 ? 1.08f : 1f), f * .9f, i == 1 ? .26f : .18f, 0f, 0f, .05f);
            return 1.2;
        }
    }
}
#endif
