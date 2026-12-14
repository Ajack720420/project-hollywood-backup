using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using SlopCreator.CharacterCreator;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Bridges Unity Editor UI (both <see cref="CharacterCreatorUI"/> in Editor Play mode and <see cref="CharacterCreatorWindow"/> /
    /// <see cref="PhotoMatchWindow"/> in Edit mode) to the offline CPU+Blender <c>tools/photo_match/photo_match.py</c> pipeline.
    /// Enforces a single concurrent job (preventing OOM on 14 GB systems), caps child CPU threads and lowers priority so Unity
    /// stays responsive, enforces a safety watchdog timeout, kills the full process tree on cancel / domain reload / Editor quit /
    /// Play Mode exit, and provides a VRAM-safe downsampled thumbnail loader.
    /// </summary>
    [InitializeOnLoad]
    public static class EditorPhotoMatch
    {
        const string LastDirPref = "SlopCreator.PhotoMatch.LastDir";
        const long MaxPhotoBytes = 25L * 1024L * 1024L; // 25 MB safety cap before loading into memory
        const double FullTimeoutSeconds = 600.0;        // 10 min safety watchdog for full Blender headshot fit
        const double ModelBuildTimeoutSeconds = 3600.0; // a full head model rebuild (only after the head itself changed)
        const double FastTimeoutSeconds = 180.0;        // 3 min safety watchdog for fast slider-only fit

        static CharacterCreatorController.PhotoMatchJob _activeJob;
        static bool _activeStartedInPlayMode;

        static EditorPhotoMatch()
        {
            // the offline tools live in the Slop Creator repo. It tells this computer's other Unity projects where (EditorPrefs is
            // shared by all of them), so the headshot also works in a game project the creator was copied into (2026-12-09);
            // without them MATCH PHOTO stays hidden instead of failing on a missing Python venv
            if (HasToolsAt(RepoRoot) && EditorPrefs.GetString(ToolsRootPref, "") != RepoRoot) EditorPrefs.SetString(ToolsRootPref, RepoRoot);
            if (!HasTools) return;
            CharacterCreatorController.PhotoFilePicker = PickImageFile;
            CharacterCreatorController.PhotoMatchStarter = StartJob;

            AssemblyReloadEvents.beforeAssemblyReload -= CancelActiveForLifecycle;
            AssemblyReloadEvents.beforeAssemblyReload += CancelActiveForLifecycle;
            EditorApplication.quitting -= CancelActiveForLifecycle;
            EditorApplication.quitting += CancelActiveForLifecycle;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode && _activeStartedInPlayMode)
                CancelActive("Stopped because Play Mode exited.");
        }

        static void CancelActiveForLifecycle() => CancelActive("Stopped because Unity reloaded or closed.");

        public static bool IsJobRunning => _activeJob != null && !_activeJob.isDone;

        public static void CancelActive(string reason = "Cancelled by user.")
        {
            var job = _activeJob;
            if (job == null || job.isDone) return;
            try { job.cancel?.Invoke(); } catch { }
            if (string.IsNullOrEmpty(job.error)) job.error = reason;
            job.isDone = true;
            _activeJob = null;
            _activeStartedInPlayMode = false;
        }

        public static string PickImageFile(string title)
        {
            try
            {
                string startDir = EditorPrefs.GetString(LastDirPref, Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
                if (!Directory.Exists(startDir)) startDir = "";
                string picked = EditorUtility.OpenFilePanel(title ?? "Select Face Photo", startDir, "png,jpg,jpeg,webp,bmp");
                if (!string.IsNullOrEmpty(picked))
                {
                    string dir = Path.GetDirectoryName(picked);
                    if (!string.IsNullOrEmpty(dir)) EditorPrefs.SetString(LastDirPref, dir);
                }
                return picked;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PhotoMatch] File picker failed: " + e.Message);
                return "";
            }
        }

        /// <summary>
        /// Safely loads a photo as a small UI preview texture (&lt;= <paramref name="maxDim"/> px) so huge 12-48 MP phone
        /// photos never spike GPU VRAM on integrated GPUs. Rejects files over 25 MB.
        /// </summary>
        public static Texture2D LoadPreviewThumbnail(string path, int maxDim, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                var fi = new FileInfo(path);
                if (fi.Length <= 0) { error = "Selected image file is empty."; return null; }
                if (fi.Length > MaxPhotoBytes)
                {
                    error = $"Photo is too large ({fi.Length / (1024 * 1024)} MB). Please use an image under 25 MB.";
                    return null;
                }
                var bytes = File.ReadAllBytes(path);
                var raw = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                raw.hideFlags = HideFlags.HideAndDontSave;
                if (!raw.LoadImage(bytes, false))
                {
                    UnityEngine.Object.DestroyImmediate(raw);
                    error = "Could not decode image preview (format may be unsupported by Unity preview, though Photo Match can still read it).";
                    return null;
                }
                if (raw.width <= maxDim && raw.height <= maxDim)
                {
                    raw.Apply(false, true);
                    return raw;
                }

                float scale = maxDim / (float)Mathf.Max(raw.width, raw.height);
                int w = Mathf.Max(2, Mathf.RoundToInt(raw.width * scale));
                int h = Mathf.Max(2, Mathf.RoundToInt(raw.height * scale));
                var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                var prev = RenderTexture.active;
                Texture2D small = null;
                try
                {
                    Graphics.Blit(raw, rt);
                    RenderTexture.active = rt;
                    small = new Texture2D(w, h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                    small.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    small.Apply(false, true);
                }
                finally
                {
                    RenderTexture.active = prev;
                    RenderTexture.ReleaseTemporary(rt);
                    UnityEngine.Object.DestroyImmediate(raw);
                }
                return small;
            }
            catch (Exception e)
            {
                error = "Preview load failed: " + e.Message;
                return null;
            }
        }

        public static string RepoRoot => Directory.GetParent(Application.dataPath)!.Parent!.FullName;

        const string ToolsRootPref = "SlopCreator.ToolsRoot";

        /// <summary>The folder that holds tools/photo_match: next to this project, or the Slop Creator repo on this computer (it
        /// writes its place into EditorPrefs; <see cref="PickToolsFolder"/> sets it by hand).</summary>
        public static string ToolsRoot => HasToolsAt(RepoRoot) ? RepoRoot : EditorPrefs.GetString(ToolsRootPref, "");

        public static bool HasTools => HasToolsAt(ToolsRoot);

        static bool HasToolsAt(string root) =>
            !string.IsNullOrEmpty(root) && File.Exists(Path.Combine(root, "tools", "photo_match", "photo_match.py"));

        [MenuItem("Slop Creator/Headshot Tools Folder...", priority = 91)]
        static void PickToolsFolder()
        {
            string picked = EditorUtility.OpenFolderPanel("The Slop Creator folder (it holds tools/photo_match)", ToolsRoot, "");
            if (string.IsNullOrEmpty(picked)) return;
            picked = Path.GetFullPath(picked);
            if (!HasToolsAt(picked))
            {
                EditorUtility.DisplayDialog("Headshot", "No tools\\photo_match\\photo_match.py in\n" + picked, "OK");
                return;
            }
            EditorPrefs.SetString(ToolsRootPref, picked);
            EditorUtility.RequestScriptReload(); // registers MATCH PHOTO
        }

        /// <summary>
        /// Ensures Windows Standalone defaults to Direct3D 11 first (with D3D12 fallback) to avoid known Unity 6000.5
        /// D3D12Core.dll pipeline cache crashes on AMD Ryzen Z1 integrated GPUs.
        /// </summary>
        [MenuItem("Slop Creator/Fix AMD Crash Stability (Use Direct3D 11)", priority = 90)]
        public static void ApplyD3D11Stability()
        {
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,
                new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Direct3D12 });
            AssetDatabase.SaveAssets();
            Debug.Log("[SlopCreator] Set Windows Standalone graphics API order to Direct3D11 -> Direct3D12 for AMD stability.");
        }

        public static void ApplyD3D11StabilityBatch()
        {
            ApplyD3D11Stability();
            EditorApplication.Exit(0);
        }

        public static CharacterCreatorController.PhotoMatchJob StartJob(CharacterCreatorController.PhotoMatchRequest req)
        {
            var job = new CharacterCreatorController.PhotoMatchJob();
            if (IsJobRunning)
            {
                job.error = "A Photo Match job is already running. Wait for it to finish or cancel it first.";
                job.isDone = true;
                return job;
            }
            if (req == null || string.IsNullOrEmpty(req.photoPath) || !File.Exists(req.photoPath))
            {
                job.error = "Please select a valid front face photo.";
                job.isDone = true;
                return job;
            }

            try
            {
                var fi = new FileInfo(req.photoPath);
                if (fi.Length > MaxPhotoBytes)
                {
                    job.error = $"Photo file is too large ({fi.Length / (1024 * 1024)} MB). Please use an image under 25 MB.";
                    job.isDone = true;
                    return job;
                }
            }
            catch (Exception e)
            {
                job.error = "Could not read photo file: " + e.Message;
                job.isDone = true;
                return job;
            }

            string root = ToolsRoot;
            string python = Path.Combine(root, "tools", ".venv", "Scripts", "python.exe");
            string script = Path.Combine(root, "tools", "photo_match", "photo_match.py");
            if (!File.Exists(python))
            {
                job.error = "Python venv not found at tools\\.venv\\Scripts\\python.exe.";
                job.isDone = true;
                return job;
            }
            if (!File.Exists(script))
            {
                job.error = "Photo Match script missing at tools\\photo_match\\photo_match.py.";
                job.isDone = true;
                return job;
            }

            string body = req.bodyType == "Female" ? "Female" : "Male";
            string rawName = !string.IsNullOrWhiteSpace(req.displayName)
                ? req.displayName.Trim()
                : TitleFromFile(req.photoPath);
            string rid = "photo_" + CreatorCatalog.Slug(rawName);
            string workOut = Path.Combine(root, "work", "photo_match", rid);

            var args = new List<string>
            {
                "-u",
                Q(script),
                Q(Path.GetFullPath(req.photoPath)),
                "--body", body,
                "--name", Q(rawName),
                "--id", Q(rid),
                "--out", Q(workOut),
                "--install",
            };
            if (!string.IsNullOrEmpty(req.morePhotoPath) && File.Exists(req.morePhotoPath))
            {
                args.Add("--more");
                args.Add(Q(Path.GetFullPath(req.morePhotoPath)));
            }
            if (!string.IsNullOrEmpty(req.ancestry) && req.ancestry != "auto")
            {
                args.Add("--ancestry");
                args.Add(Q(req.ancestry));   // typed text: a space split it into two arguments
            }
            if (req.skinToneOverride.HasValue)
            {
                args.Add("--tone");
                args.Add(Mathf.Clamp01(req.skinToneOverride.Value).ToString("0.000", CultureInfo.InvariantCulture));
            }
            if (!req.personalFace)
                args.Add("--no-personal");
            if (!string.IsNullOrEmpty(req.style))
            {
                // the art style goes into the recipe (the fit itself is the same in every style)
                args.Add("--style");
                args.Add(SlopCreator.Characters.ArtStyles.Normalize(req.style));
            }

            var psi = new ProcessStartInfo
            {
                FileName = python,
                Arguments = string.Join(" ", args),
                WorkingDirectory = root,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            // Cap worker threads so Python + Blender don't starve Unity / Windows on a 14 GB Ryzen Z1 handheld.
            int capThreads = Math.Clamp(Environment.ProcessorCount / 2, 2, 4);
            string threadStr = capThreads.ToString(CultureInfo.InvariantCulture);
            psi.EnvironmentVariables["SLOP_BLENDER_THREADS"] = threadStr;
            psi.EnvironmentVariables["OMP_NUM_THREADS"] = threadStr;
            psi.EnvironmentVariables["OPENBLAS_NUM_THREADS"] = threadStr;
            psi.EnvironmentVariables["MKL_NUM_THREADS"] = threadStr;
            psi.EnvironmentVariables["NUMEXPR_NUM_THREADS"] = threadStr;

            var lines = new ConcurrentQueue<string>();
            var errors = new ConcurrentQueue<string>();
            bool finishedOrCancelled = false;
            bool disposed = false;
            int pid = -1;
            Process proc;
            try
            {
                proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
                proc.OutputDataReceived += (_, e) => { if (!string.IsNullOrEmpty(e.Data)) lines.Enqueue(e.Data); };
                proc.ErrorDataReceived += (_, e) => { if (!string.IsNullOrEmpty(e.Data)) errors.Enqueue(e.Data); };
                if (!proc.Start())
                {
                    proc.Dispose();
                    job.error = "Failed to start Photo Match Python process.";
                    job.isDone = true;
                    return job;
                }
                pid = proc.Id;
                try { proc.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
            }
            catch (Exception e)
            {
                job.error = "Failed to launch Photo Match: " + e.Message;
                job.isDone = true;
                return job;
            }

            string baseStatus = req.personalFace
                ? "Detecting face landmarks & colors (Headshot mode)..."
                : "Detecting face landmarks & fitting sliders...";
            double startedAt = EditorApplication.timeSinceStartup;
            double buildingSince = -1.0; // the head model's own (re)build doesn't count against the photo's time limit
            double timeoutSec = req.personalFace ? FullTimeoutSeconds : FastTimeoutSeconds;

            job.status = baseStatus;
            job.recipeId = rid;
            job.reportPath = Path.Combine(workOut, "report.txt");
            job.overlayPath = Path.Combine(workOut, "overlay.png");

            string installedFull = Path.Combine(root, "UnityProject", "Assets", "CharacterCreator", "Presets",
                CharacterCreatorController.PhotoPresetsFolder, rid + ".json");
            var logTail = new List<string>();

            _activeJob = job;
            _activeStartedInPlayMode = EditorApplication.isPlaying;

            void SafeDisposeProc()
            {
                if (disposed) return;
                disposed = true;
                try { proc.CancelOutputRead(); } catch { }
                try { proc.CancelErrorRead(); } catch { }
                try { proc.Dispose(); } catch { }
            }

            void KillTreeAsync(int targetPid)
            {
                if (targetPid <= 0) return;
                try
                {
                    // Fire taskkill without blocking Unity's main thread.
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "taskkill",
                        Arguments = $"/PID {targetPid} /T /F",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                    });
                }
                catch { }
            }

            void StopJob(string errorMsg, string statusMsg)
            {
                if (finishedOrCancelled) return;
                finishedOrCancelled = true;
                EditorApplication.update -= Poll;
                if (_activeJob == job)
                {
                    _activeJob = null;
                    _activeStartedInPlayMode = false;
                }
                try
                {
                    if (!disposed && !proc.HasExited)
                    {
                        // not proc.Kill() as well: with the parent gone first, taskkill /T can't find its children, and the
                        // scan's Blender kept rendering on its own (2026-12-09)
                        KillTreeAsync(pid);
                    }
                }
                catch { KillTreeAsync(pid); }
                finally { SafeDisposeProc(); }
                job.error = errorMsg;
                job.status = statusMsg;
                job.isDone = true;
            }

            job.cancel = () => StopJob("Cancelled by user.", "Cancelled");

            void Poll()
            {
                if (finishedOrCancelled || disposed)
                {
                    EditorApplication.update -= Poll;
                    return;
                }

                try
                {
                    while (lines.TryDequeue(out var line))
                    {
                        logTail.Add(line);
                        if (logTail.Count > 24) logTail.RemoveAt(0);
                        if (line.Contains("building the ", StringComparison.OrdinalIgnoreCase))
                        {
                            baseStatus = "Updating the head model (one time, after a character rebuild)...";
                            buildingSince = EditorApplication.timeSinceStartup;
                        }
                        else if (line.Contains("head model ready", StringComparison.OrdinalIgnoreCase) && buildingSince >= 0.0)
                        {
                            startedAt += EditorApplication.timeSinceStartup - buildingSince;
                            buildingSince = -1.0;
                            baseStatus = "Detecting face landmarks & colors...";
                        }
                        else if (line.Contains("personal face: matching", StringComparison.OrdinalIgnoreCase))
                            baseStatus = "Fitting 3D face shape in Blender (~1 min)...";
                        else if (line.Contains("photo skin: reading", StringComparison.OrdinalIgnoreCase))
                            baseStatus = "Reading skin detail, brows, lips & facial hair...";
                        else if (line.StartsWith("installed as a preset:", StringComparison.OrdinalIgnoreCase))
                            installedFull = line.Substring("installed as a preset:".Length).Trim();
                    }

                    while (errors.TryDequeue(out var err))
                    {
                        logTail.Add("[stderr] " + err);
                        if (logTail.Count > 24) logTail.RemoveAt(0);
                    }

                    double elapsed = Math.Max(0.0, EditorApplication.timeSinceStartup - startedAt);
                    double limit = buildingSince >= 0.0 ? ModelBuildTimeoutSeconds : timeoutSec;
                    if (elapsed > limit)
                    {
                        Debug.LogWarning($"[PhotoMatch] timed out after {elapsed:0}s; killing process tree (PID {pid}).");
                        StopJob($"Photo Match timed out after {(int)(limit / 60)} min. Try Fast mode or a clearer front photo.", "Timed out");
                        return;
                    }

                    int mins = (int)(elapsed / 60.0);
                    int secs = (int)(elapsed % 60.0);
                    job.status = $"{baseStatus} ({mins}:{secs:00})";

                    if (!proc.HasExited) return;

                    finishedOrCancelled = true;
                    EditorApplication.update -= Poll;
                    if (_activeJob == job)
                    {
                        _activeJob = null;
                        _activeStartedInPlayMode = false;
                    }

                    // Bounded wait (never unbounded WaitForExit(), which hangs Unity if a child inherited pipe handles).
                    try { proc.WaitForExit(1500); } catch { }
                    while (lines.TryDequeue(out var line))
                    {
                        logTail.Add(line);
                        if (line.StartsWith("installed as a preset:", StringComparison.OrdinalIgnoreCase))
                            installedFull = line.Substring("installed as a preset:".Length).Trim();
                    }
                    while (errors.TryDequeue(out var err)) logTail.Add("[stderr] " + err);

                    int code = -1;
                    try { code = proc.ExitCode; } catch { }
                    SafeDisposeProc();

                    if (code != 0 || !File.Exists(installedFull))
                    {
                        string hint = "";
                        for (int i = logTail.Count - 1; i >= 0; i--)
                        {
                            var l = logTail[i].Trim();
                            if (string.IsNullOrEmpty(l) || l.StartsWith("[stderr] WARNING:") || l.StartsWith("[stderr] I0000") || l.StartsWith("[stderr] W0000"))
                                continue;
                            hint = l;
                            break;
                        }
                        job.error = string.IsNullOrEmpty(hint) ? $"Photo Match failed (exit {code})." : hint;
                        job.status = "Failed";
                        job.isDone = true;
                        Debug.LogWarning($"[PhotoMatch] failed (exit {code}):\n" + string.Join("\n", logTail));
                        return;
                    }

                    // a game project: the tools installed the preset in the Slop Creator project, bring it here
                    string here = Path.Combine(Application.dataPath, "CharacterCreator", "Presets",
                        CharacterCreatorController.PhotoPresetsFolder, Path.GetFileName(installedFull));
                    if (!string.Equals(Path.GetFullPath(here), Path.GetFullPath(installedFull), StringComparison.OrdinalIgnoreCase))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(here)!);
                        File.Copy(installedFull, here, true);
                        installedFull = here;
                    }

                    string normFull = installedFull.Replace('\\', '/');
                    string normData = Application.dataPath.Replace('\\', '/');
                    string assetPath = normFull.StartsWith(normData, StringComparison.OrdinalIgnoreCase)
                        ? "Assets" + normFull.Substring(normData.Length)
                        : $"{CharacterCreatorController.PresetsAssetFolder}/{CharacterCreatorController.PhotoPresetsFolder}/{rid}.json";

                    try { AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.Default); }
                    catch (Exception importEx) { Debug.LogWarning("[PhotoMatch] Asset import warning: " + importEx.Message); }

                    try
                    {
                        var parsed = CharacterCreatorController.ParseRecipes(File.ReadAllText(installedFull));
                        if (parsed.Count > 0 && !string.IsNullOrEmpty(parsed[0].id))
                            job.recipeId = parsed[0].id;
                    }
                    catch { }

                    job.presetAssetPath = assetPath;
                    job.status = "Done";
                    job.isDone = true;
                    Debug.Log($"[PhotoMatch] installed {assetPath}");
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                    StopJob("Photo Match encountered an internal error: " + ex.Message, "Failed");
                }
            }

            EditorApplication.update += Poll;
            return job;
        }

        /// <summary>One argument for a Windows command line (CommandLineToArgvW rules): backslashes count as escapes only before a quote, so
        /// they are doubled there and before the closing quote ("C:\photos\" used to swallow the quote and run into the next argument).</summary>
        static string Q(string s)
        {
            var sb = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in s ?? "")
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') sb.Append('\\', slashes * 2 + 1);
                else sb.Append('\\', slashes);
                sb.Append(c);
                slashes = 0;
            }
            sb.Append('\\', slashes * 2);
            return sb.Append('"').ToString();
        }

        static string TitleFromFile(string path)
        {
            string raw = Path.GetFileNameWithoutExtension(path ?? "").Replace('_', ' ').Replace('-', ' ').Trim();
            if (string.IsNullOrEmpty(raw)) return "Photo Character";
            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(raw.ToLowerInvariant());
        }
    }
}
