using System;
using System.Collections.Generic;
using System.Text;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// The last few hundred log lines, kept for a bug report (PlaytestReports). Written to from any thread (Unity's
    /// threaded log callback), read on the main thread. Counts every kind since launch, not just what is still kept.
    /// </summary>
    public sealed class LogRing
    {
        private readonly string[] _lines;
        private readonly object _gate = new object();
        private int _next, _count, _errors, _warnings, _added;

        public LogRing(int capacity) => _lines = new string[Math.Max(1, capacity)];

        public int Capacity => _lines.Length;
        public int Errors { get { lock (_gate) return _errors; } }
        public int Warnings { get { lock (_gate) return _warnings; } }
        /// <summary>Lines added since launch (a change means there is something new to keep).</summary>
        public int Added { get { lock (_gate) return _added; } }

        public void Add(string line, bool error = false, bool warning = false)
        {
            lock (_gate)
            {
                _lines[_next] = line ?? "";
                _next = (_next + 1) % _lines.Length;
                if (_count < _lines.Length) _count++;
                _added++;
                if (error) _errors++;
                if (warning) _warnings++;
            }
        }

        /// <summary>Oldest first.</summary>
        public List<string> Snapshot()
        {
            lock (_gate)
            {
                var result = new List<string>(_count);
                int start = (_next - _count + _lines.Length) % _lines.Length;
                for (int i = 0; i < _count; i++) result.Add(_lines[(start + i) % _lines.Length]);
                return result;
            }
        }

        public void Clear()
        {
            lock (_gate) { Array.Clear(_lines, 0, _lines.Length); _next = _count = _errors = _warnings = _added = 0; }
        }
    }

    public static class PlaytestReportRules
    {
        public const int MessageChars = 600, StackLines = 8;

        /// <summary>A folder per report, sortable by time.</summary>
        public static string FolderName(DateTime at) => at.ToString("yyyy-MM-dd_HH-mm-ss");

        /// <summary>
        /// One log entry: the time, the kind (errors get the first lines of their stack, everything else one line).
        /// </summary>
        public static string Line(DateTime at, string kind, string message, string stack, bool withStack)
        {
            var text = new StringBuilder();
            text.Append(at.ToString("HH:mm:ss.f")).Append(' ').Append(kind).Append("  ").Append(Clip(OneLine(message), MessageChars));
            if (withStack && !string.IsNullOrWhiteSpace(stack))
            {
                int shown = 0;
                foreach (var raw in stack.Split('\n'))
                {
                    string line = raw.Trim();
                    if (line.Length == 0) continue;
                    if (shown++ == StackLines) { text.Append("\n      …"); break; }
                    text.Append("\n      ").Append(Clip(line, 200));
                }
            }
            return text.ToString();
        }

        public static string OneLine(string text) =>
            string.IsNullOrEmpty(text) ? "" : text.Replace("\r\n", " ⏎ ").Replace('\n', ' ').Replace('\r', ' ');

        public static string Clip(string text, int max) =>
            string.IsNullOrEmpty(text) || text.Length <= max ? text ?? "" : text.Substring(0, Math.Max(0, max - 1)) + "…";

        /// <summary>Average frames a second and the slowest frame (ms) from recent frame times (seconds).</summary>
        public static (float fps, float worstMs) FrameStats(IReadOnlyList<float> frames)
        {
            if (frames == null || frames.Count == 0) return (0f, 0f);
            float total = 0f, worst = 0f;
            foreach (float f in frames) { total += f; if (f > worst) worst = f; }
            return (total > 0f ? frames.Count / total : 0f, worst * 1000f);
        }

        // ---------------------------------------------------------------- the session marker
        /// <summary>One marker per running game (two copies can run on one PC), named by its process.</summary>
        public const string MarkerPattern = "PlaytestSession_*.txt";

        public static string MarkerFile(int pid, DateTime started) => $"PlaytestSession_{pid}_{started:yyyyMMdd-HHmmss}.txt";

        public static string MarkerText(int pid, string build, DateTime now, string scene, float secondsRunning) =>
            $"pid={pid}\nbuild={build}\nlast seen={now:yyyy-MM-dd HH:mm:ss}\nscene={scene}\nminutes running={secondsRunning / 60f:0.0}\n";

        public static (int pid, string build, string scene) ParseMarker(string text)
        {
            int pid = 0; string build = "", scene = "";
            foreach (var raw in (text ?? "").Split('\n'))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq), value = line.Substring(eq + 1);
                if (key == "pid") int.TryParse(value, out pid);
                else if (key == "build") build = value;
                else if (key == "scene") scene = value;
            }
            return (pid, build, scene);
        }

        /// <summary>Where a friend finds their reports, in words for the toast (Android hides the long path).</summary>
        public static string WhereToFind(bool phone, string folder) =>
            ProjectHollywood.Platform.MobilePlatformRules.BugReportLocation(ProjectHollywood.Platform.MobilePlatformRules.Current, phone, folder);
    }
}
