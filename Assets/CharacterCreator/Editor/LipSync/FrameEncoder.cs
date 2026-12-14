using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace SlopCreator.LipSync.Editor
{
    /// <summary>
    /// Streams rendered frames straight into ffmpeg (H.264 mp4, optional wav muxed as AAC): no PNG frames on disk
    /// (a minute of 720p PNGs is ~2.5 GB). Used by the lip sync self-test video and the talk renderer.
    /// <code>using (var enc = new FrameEncoder("out.mp4", 1280, 720, 30f, "mix.wav")) { enc.Write(tex); ... }</code>
    /// Frames are RGB24 Texture2Ds of the given size (Unity's bottom-up rows; flipped here).
    /// </summary>
    public sealed class FrameEncoder : IDisposable
    {
        readonly Process _proc;
        readonly Stream _stdin;
        readonly StringBuilder _log = new StringBuilder();
        readonly int _width, _height;
        readonly string _out;
        bool _closed;

        public int FramesWritten { get; private set; }
        public string OutputPath => _out;

        /// <summary>ffmpeg from FFMPEG_DIR, PATH or the WinGet install (same order as tools/lipsync/lipsync_env.py).</summary>
        public static string FindFfmpeg()
        {
            const string exe = "ffmpeg.exe";
            var dir = Environment.GetEnvironmentVariable("FFMPEG_DIR");
            if (!string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, exe))) return Path.Combine(dir, exe);
            foreach (var p in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            {
                try
                {
                    var f = Path.Combine(p.Trim('"'), exe);
                    if (File.Exists(f)) return f;
                }
                catch (ArgumentException) { }
            }
            var winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                      "Microsoft", "WinGet", "Packages");
            if (Directory.Exists(winget))
            {
                foreach (var pkg in Directory.GetDirectories(winget, "*FFmpeg*").OrderBy(d => d, StringComparer.Ordinal))
                {
                    var hit = Directory.GetFiles(pkg, exe, SearchOption.AllDirectories)
                                       .FirstOrDefault(f => f.Replace('\\', '/').Contains("/bin/"));
                    if (hit != null) return hit;
                }
            }
            return null;
        }

        /// <param name="outPath">mp4 to write (folders are made).</param>
        /// <param name="audioPath">wav muxed from time 0 (null = silent video).</param>
        /// <param name="crf">x264 quality (18 = visually lossless).</param>
        public FrameEncoder(string outPath, int width, int height, float fps, string audioPath = null, int crf = 18)
        {
            if (width % 2 != 0 || height % 2 != 0) throw new ArgumentException("H.264 needs an even width and height");
            var ffmpeg = FindFfmpeg() ?? throw new FileNotFoundException(
                "ffmpeg not found (set FFMPEG_DIR, add it to PATH, or winget install Gyan.FFmpeg)");
            _width = width;
            _height = height;
            _out = Path.GetFullPath(outPath);
            Directory.CreateDirectory(Path.GetDirectoryName(_out)!);
            var fpsText = fps.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            var args = new StringBuilder();
            args.Append($"-y -hide_banner -loglevel error -f rawvideo -pix_fmt rgb24 -s {width}x{height} -r {fpsText} -i -");
            bool audio = !string.IsNullOrEmpty(audioPath) && File.Exists(audioPath);
            if (audio) args.Append($" -i \"{Path.GetFullPath(audioPath)}\"");
            args.Append($" -vf vflip -c:v libx264 -preset medium -crf {crf} -pix_fmt yuv420p -movflags +faststart");
            if (audio) args.Append(" -map 0:v:0 -map 1:a:0 -c:a aac -b:a 192k");
            args.Append($" \"{_out}\"");
            var info = new ProcessStartInfo(ffmpeg, args.ToString())
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            };
            _proc = new Process { StartInfo = info };
            _proc.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (_log) _log.AppendLine(e.Data); };
            _proc.OutputDataReceived += (_, e) => { if (e.Data != null) lock (_log) _log.AppendLine(e.Data); };
            _proc.Start();
            _proc.BeginErrorReadLine();
            _proc.BeginOutputReadLine();
            _stdin = _proc.StandardInput.BaseStream;
        }

        /// <summary>Append one frame (RGB24, the encoder's size).</summary>
        public void Write(Texture2D frame)
        {
            if (_closed) throw new InvalidOperationException("encoder already closed");
            if (frame.width != _width || frame.height != _height || frame.format != TextureFormat.RGB24)
                throw new ArgumentException($"frame must be RGB24 {_width}x{_height}, got {frame.format} {frame.width}x{frame.height}");
            var bytes = frame.GetRawTextureData();
            try
            {
                _stdin.Write(bytes, 0, bytes.Length);
            }
            catch (IOException e)
            {
                throw new IOException("ffmpeg stopped taking frames: " + Log() + " (" + e.Message + ")");
            }
            FramesWritten++;
        }

        string Log()
        {
            lock (_log) return _log.ToString().Trim();
        }

        /// <summary>Finish the file. Throws if ffmpeg failed.</summary>
        public void Close()
        {
            if (_closed) return;
            _closed = true;
            try { _stdin.Flush(); _stdin.Close(); }
            catch (IOException) { }
            if (!_proc.WaitForExit(300000))
            {
                _proc.Kill();
                throw new TimeoutException("ffmpeg did not finish in 5 minutes");
            }
            _proc.WaitForExit();
            int code = _proc.ExitCode;
            _proc.Dispose();
            if (code != 0) throw new IOException($"ffmpeg exit code {code}: {Log()}");
            Debug.Log($"[FrameEncoder] {FramesWritten} frames -> {_out}");
        }

        public void Dispose()
        {
            if (_closed) return;
            try { Close(); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }
}
