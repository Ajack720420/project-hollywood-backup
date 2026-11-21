using System;
using System.Text.RegularExpressions;

namespace ProjectHollywood.Config
{
    /// <summary>
    /// First-run graphics on a desktop, from the graphics card Unity reports. Only a fresh install in a player build uses it
    /// (saved settings and the editor are never touched): the 1600x900 Medium default was picked for the dev laptop's
    /// integrated Radeon, and on a friend's gaming PC it opened as a blurry upscaled window at Medium. A card that is
    /// clearly a separate one (NVIDIA, Radeon RX, Arc A/B) with enough memory now starts at the screen's own size: High up to
    /// 1440 tall with 7+ GB and 15+ GB of RAM, else Medium up to 1080 tall. Anything else (integrated, unknown, a small
    /// card) keeps the old default. Players change all of it in VISUAL SETTINGS as before.
    /// </summary>
    public static class HardwareDefaultsRules
    {
        public enum GpuClass { Integrated, Entry, Strong }

        public const int EntryVramMiB = 3500, StrongVramMiB = 7000, StrongRamMiB = 15000;
        public const int EntryMaxHeight = 1080, StrongMaxHeight = 1440;

        private static readonly Regex RadeonRx = new Regex(@"\brx\s?\d", RegexOptions.IgnoreCase);
        private static readonly Regex IntelArc = new Regex(@"\barc(\(tm\))?\s*[ab]\d", RegexOptions.IgnoreCase);

        /// <summary>True for a card on its own (an APU's "Radeon Graphics", "RX Vega 11 Graphics", Intel UHD/Iris/Arc
        /// Graphics are not).</summary>
        public static bool Discrete(string gpu)
        {
            if (string.IsNullOrWhiteSpace(gpu)) return false;
            string name = gpu.ToLowerInvariant();
            if (name.Contains("nvidia") || name.Contains("geforce") || name.Contains("quadro") || Regex.IsMatch(name, @"\b(rtx|gtx)\b")) return true;
            if (name.Contains("radeon")) return RadeonRx.IsMatch(name) && !name.Contains("vega");
            if (name.Contains("intel")) return IntelArc.IsMatch(name);
            return false;
        }

        public static GpuClass Classify(string gpu, int vramMiB, int ramMiB)
        {
            if (!Discrete(gpu) || vramMiB < EntryVramMiB) return GpuClass.Integrated;
            return vramMiB >= StrongVramMiB && ramMiB >= StrongRamMiB ? GpuClass.Strong : GpuClass.Entry;
        }

        /// <summary>The graphics preset to start on (PlayerSettingsData: 1 Medium, 2 High).</summary>
        public static int Preset(GpuClass gpu) => gpu == GpuClass.Strong ? 2 : PlayerSettingsData.MediumPreset;

        /// <summary>
        /// The first window (borderless): a separate card gets the screen's own size up to its height cap (a bigger screen
        /// keeps its shape at the cap); anything else the screen's own shape at up to 900 tall (1600x900 on a 1080p screen), or 1280x720 on a screen under 960x540.
        /// </summary>
        public static (int width, int height) Display(GpuClass gpu, int screenWidth, int screenHeight)
        {
            int cap = gpu == GpuClass.Strong ? StrongMaxHeight : gpu == GpuClass.Entry ? EntryMaxHeight : 0;
            if (screenWidth < 960 || screenHeight < 540) return (1280, 720);
            if (cap == 0)
            {
                // Integrated or unknown graphics: the screen's own shape, at most 900 tall (a Steam Deck's 1280x800 stays
                // as it is rather than becoming a letterboxed 1280x720; a 1440x900-plus screen keeps its aspect at 900).
                const int integratedMaxHeight = 900;
                if (screenHeight <= integratedMaxHeight) return (screenWidth, screenHeight);
                return ((int)Math.Round(screenWidth * (double)integratedMaxHeight / screenHeight / 2.0) * 2, integratedMaxHeight);
            }
            if (screenHeight <= cap) return (screenWidth, screenHeight);
            int width = (int)Math.Round(screenWidth * (double)cap / screenHeight / 2.0) * 2;
            return (width, cap);
        }

        public static string Describe(GpuClass gpu) => gpu switch
        {
            GpuClass.Strong => "a strong graphics card",
            GpuClass.Entry => "a graphics card",
            _ => "integrated or unknown graphics",
        };
    }
}
