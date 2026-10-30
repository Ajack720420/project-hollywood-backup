using System.Collections.Generic;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// The ability tickets' short number labels ("2.4s", "3 LEFT · READY", "40% READY"), each built the first time it's
    /// needed and reused after: the tickets show them every frame, and building them each time made new strings every
    /// frame (garbage a phone's collector pays for in hitches). Formats match the interpolations they replace.
    /// </summary>
    public static class HudNumbers
    {
        private static readonly string[] Tenths = new string[1200], ActiveTenths = new string[1200], Left = new string[100],
            Percent = new string[101], ActivePercent = new string[101];
        private static readonly Dictionary<(string, int, int, string), string> Ratios = new Dictionary<(string, int, int, string), string>();

        private static int TenthsOf(float seconds) => seconds >= 0f ? (int)(seconds * 10f + .5f) : -1;

        /// <summary>"2.4s" (seconds to one decimal).</summary>
        public static string Seconds(float seconds)
        {
            int i = TenthsOf(seconds);
            return i >= 0 && i < Tenths.Length ? Tenths[i] ??= $"{i / 10f:0.0}s" : $"{seconds:0.0}s";
        }

        /// <summary>"ACTIVE · 2.4s".</summary>
        public static string ActiveSeconds(float seconds)
        {
            int i = TenthsOf(seconds);
            return i >= 0 && i < ActiveTenths.Length ? ActiveTenths[i] ??= $"ACTIVE · {i / 10f:0.0}s" : $"ACTIVE · {seconds:0.0}s";
        }

        /// <summary>"3 LEFT · READY".</summary>
        public static string LeftReady(int count) => count >= 0 && count < Left.Length ? Left[count] ??= $"{count} LEFT · READY" : $"{count} LEFT · READY";

        /// <summary>"40% READY" for a 0..1 charge.</summary>
        public static string PercentReady(float charge)
        {
            int p = (int)(charge * 100f + .5f);
            return p >= 0 && p < Percent.Length ? Percent[p] ??= $"{p}% READY" : $"{charge * 100:0}% READY";
        }

        /// <summary>"ACTIVE · 40%" for a 0..1 charge.</summary>
        public static string ActivePercentLabel(float charge)
        {
            int p = (int)(charge * 100f + .5f);
            return p >= 0 && p < ActivePercent.Length ? ActivePercent[p] ??= $"ACTIVE · {p}%" : $"ACTIVE · {charge * 100:0}%";
        }

        /// <summary>"[prefix]3/5[suffix]", e.g. "3/5 READY" or "SPATULA 3/5 · READY".</summary>
        public static string Ratio(string prefix, int value, int max, string suffix)
        {
            var key = (prefix, value, max, suffix);
            if (Ratios.TryGetValue(key, out var label)) return label;
            return Ratios[key] = $"{prefix}{value}/{max}{suffix}";
        }
    }
}
