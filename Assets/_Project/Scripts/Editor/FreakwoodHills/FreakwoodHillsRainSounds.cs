#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    /// <summary>
    /// The sun shower's sound, synthesised and written once to Resources/Audio/Ambience (delete a file to draw it again): RainBed, a
    /// 12 s seamless loop of steady hiss and patter, and Thunder0..2, a close crack that rolls away, a long mid-distance roll
    /// and a far low rumble. Mono at 32 kHz, Vorbis on import, so they weigh next to nothing in a phone's memory.
    /// </summary>
    public static class FreakwoodHillsRainSounds
    {
        const string Folder = "Assets/_Project/Resources/Audio/Ambience/";
        const int Rate = 32000;

        [MenuItem("ProjectHollywood/Freakwood Hills/Draw Rain and Thunder Clips")]
        public static void EnsureClips()
        {
            Directory.CreateDirectory(Folder);
            Write("RainBed", DrawRain);
            Write("Thunder0", () => DrawThunder(801, 8f, 1f, 1f));
            Write("Thunder1", () => DrawThunder(802, 9f, .35f, .85f));
            Write("Thunder2", () => DrawThunder(803, 7.5f, 0f, .6f));
        }

        static void Write(string name, Func<float[]> draw)
        {
            string path = Folder + name + ".wav";
            if (!File.Exists(path))
            {
                var buf = draw();
                using (var stream = new FileStream(path, FileMode.Create))
                using (var w = new BinaryWriter(stream))
                {
                    int bytes = buf.Length * 2;
                    w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + bytes); w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                    w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
                    w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(bytes);
                    foreach (float s in buf) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(s * 32767f), -32767, 32767));
                }
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
            if (AssetImporter.GetAtPath(path) is AudioImporter importer)
            {
                var settings = importer.defaultSampleSettings;
                if (settings.compressionFormat != AudioCompressionFormat.Vorbis || settings.loadType != AudioClipLoadType.CompressedInMemory)
                {
                    settings.compressionFormat = AudioCompressionFormat.Vorbis; settings.quality = .45f; settings.loadType = AudioClipLoadType.CompressedInMemory;
                    importer.defaultSampleSettings = settings;
                    importer.SaveAndReimport();
                }
            }
        }

        // Broad hiss (noise with the lows and the very highs taken off), a softer wash under it, and thousands of single drops at
        // random, then the tail laid over the head so the loop has no seam.
        static float[] DrawRain()
        {
            const float seconds = 12f, overlap = 1f;
            int length = (int)(Rate * seconds), extra = (int)(Rate * overlap);
            var buf = new float[length + extra];
            var rnd = new System.Random(77);
            float low = 0f, high = 0f, wash = 0f;
            for (int i = 0; i < buf.Length; i++)
            {
                float white = (float)rnd.NextDouble() * 2f - 1f;
                high += (white - high) * .55f;
                low += (high - low) * .035f;
                wash += (white - wash) * .012f;
                float swell = .85f + .15f * Mathf.Sin(i / (float)Rate * 1.3f) * Mathf.Sin(i / (float)Rate * .37f + 1f);
                buf[i] = ((high - low) * .34f + wash * 1.2f) * swell;
            }
            for (int drop = 0; drop < 6500; drop++)
            {
                int at = rnd.Next(buf.Length - 500);
                float amp = Mathf.Pow((float)rnd.NextDouble(), 3f) * .34f, f = 1400f + (float)rnd.NextDouble() * 4200f, decay = 180f + (float)rnd.NextDouble() * 320f;
                for (int i = 0; i < 400; i++)
                    buf[at + i] += Mathf.Sin(i / (float)Rate * f * Mathf.PI * 2f) * Mathf.Exp(-i / (float)Rate * decay) * amp;
            }
            var loop = new float[length];
            for (int i = 0; i < length; i++) loop[i] = buf[i];
            for (int i = 0; i < extra; i++)
            {
                float t = i / (float)extra;
                loop[i] = buf[length + i] * Mathf.Cos(t * Mathf.PI * .5f) + buf[i] * Mathf.Sin(t * Mathf.PI * .5f);
            }
            Normalise(loop, .8f);
            return loop;
        }

        // A crack of bright noise (strength `crack`), then a rumble: brown noise whose level is a run of random swells dying away,
        // with a tearing band over its first seconds.
        static float[] DrawThunder(int seed, float seconds, float crack, float level)
        {
            var buf = new float[(int)(Rate * seconds)];
            var rnd = new System.Random(seed);
            int swells = 7 + rnd.Next(4);
            var when = new float[swells]; var size = new float[swells]; var width = new float[swells];
            for (int k = 0; k < swells; k++)
            {
                when[k] = .05f + Mathf.Pow(k / (float)swells, 1.4f) * seconds * .75f + (float)rnd.NextDouble() * .25f;
                size[k] = (.45f + (float)rnd.NextDouble() * .55f) * Mathf.Lerp(1f, .3f, k / (float)swells);
                width[k] = .25f + (float)rnd.NextDouble() * .7f;
            }
            float deep = 0f, deeper = 0f, mid = 0f, midLow = 0f, bright = 0f, brightLow = 0f;
            for (int i = 0; i < buf.Length; i++)
            {
                float t = i / (float)Rate, white = (float)rnd.NextDouble() * 2f - 1f;
                deep += (white - deep) * .012f;
                deeper += (deep - deeper) * .02f;
                mid += (white - mid) * .09f;
                midLow += (mid - midLow) * .03f;
                bright += (white - bright) * .7f;
                brightLow += (bright - brightLow) * .08f;
                float roll = 0f;
                for (int k = 0; k < swells; k++) { float d = (t - when[k]) / width[k]; if (d > -2.5f && d < 3f) roll += size[k] * Mathf.Exp(-d * d); }
                float tearing = Mathf.Exp(-t * .9f) * (.45f + .55f * Mathf.PerlinNoise(t * 22f, seed * .1f));
                buf[i] = deeper * 26f * roll + (mid - midLow) * 3.2f * tearing * roll;
                if (crack > 0f && t < .5f)
                {
                    float snap = Mathf.Exp(-t * 16f) * (.6f + .4f * Mathf.PerlinNoise(t * 170f, 4f));
                    buf[i] += (bright - brightLow) * snap * crack * 2.1f + deep * 9f * Mathf.Exp(-t * 7f) * crack;
                }
            }
            Normalise(buf, .95f * level);
            int fade = Rate / 2;
            for (int i = 0; i < buf.Length; i++) buf[i] *= Mathf.Min(1f, (buf.Length - 1 - i) / (float)fade) * Mathf.Min(1f, i / 48f);
            return buf;
        }

        static void Normalise(float[] buf, float to)
        {
            float peak = .001f;
            foreach (float s in buf) peak = Mathf.Max(peak, Mathf.Abs(s));
            for (int i = 0; i < buf.Length; i++) buf[i] = buf[i] / peak * to;
        }
    }
}
#endif
