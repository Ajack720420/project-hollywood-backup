using System;
using System.Collections;
using System.IO;
using System.Text;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// REPORT BUG (pause menu, or F8 on a keyboard), for friends' playtests: a folder in persistentDataPath/BugReports with
    /// a screenshot of what was on screen (HUD included), report.txt (build, device, settings, map, match, role, frame
    /// rate, link, then the last few hundred log lines with error stacks) and a copy of Player.log where there is one. A
    /// toast says where it went (on a desktop the path is also copied). Local only: nothing is uploaded.
    ///
    /// A player build also leaves a marker file while it runs (removed on quitting, and while a phone has the game in the
    /// background, where the system may close it quietly). A marker whose game is gone at the next launch means it crashed
    /// or was killed: that launch saves a report with the last session's log (Player-prev.log on a desktop, the mirrored
    /// log on a phone) and says so on the menu.
    ///
    /// Also turns Unity's development console off in player builds, so a logged error doesn't pop a console over the
    /// game for a friend; errors are counted into the report instead (F9's developer HUD is unchanged).
    /// </summary>
    public sealed class PlaytestReports : MonoBehaviour
    {
        public static string Folder => Path.Combine(Application.persistentDataPath, "BugReports");
        /// <summary>The last report's folder (tests, the toast).</summary>
        public static string LastSaved { get; private set; }
        public static bool Saving => _instance != null && _instance._saving;
        /// <summary>A report saved at launch about the last session ending unexpectedly, until the menu has said so.</summary>
        public static string CrashReport { get; private set; }

        private static readonly LogRing Log = new LogRing(400);
        private static PlaytestReports _instance;
        private static string _marker;
        private static bool _watchSession;

        private readonly float[] _frames = new float[240];
        private int _frameNext, _frameCount, _mirrored;
        private float _mirrorAt;
        private bool _saving;
        private float _toastUntil;
        private Canvas _canvas;
        private Text _toast;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            Log.Clear();
            Application.logMessageReceivedThreaded -= OnLog;
            Application.logMessageReceivedThreaded += OnLog;
#if !UNITY_EDITOR
            Debug.developerConsoleEnabled = false;
#endif
            // The session watch is for players' builds; the editor always stops play mode cleanly, and the test probes'
            // players (-mechanicsProbe, -onlineProbe) are ended by their test on purpose.
            _watchSession = !Application.isEditor && !Application.isBatchMode && !Environment.CommandLine.Contains("Probe ");
            if (_watchSession)
            {
                CheckLastSessions();
                WriteMarker();
                Application.quitting -= ClearMarker;
                Application.quitting += ClearMarker;
                SceneManager.sceneLoaded -= MarkScene;
                SceneManager.sceneLoaded += MarkScene;
            }
            if (!Application.isBatchMode) Ensure();
        }

        private static PlaytestReports Ensure()
        {
            if (_instance != null) return _instance;
            var host = new GameObject("PlaytestReports");
            DontDestroyOnLoad(host);
            return _instance = host.AddComponent<PlaytestReports>();
        }

        private static void OnLog(string message, string stack, LogType type)
        {
            bool error = type == LogType.Error || type == LogType.Exception || type == LogType.Assert;
            string kind = type switch { LogType.Exception => "EXCEPTION", LogType.Error => "ERROR", LogType.Assert => "ASSERT", LogType.Warning => "warn", _ => "log" };
            Log.Add(PlaytestReportRules.Line(DateTime.Now, kind, message, stack, error), error, type == LogType.Warning);
        }

        /// <summary>Saves a report at the end of the next frame (call it after closing a menu so the shot shows the game).</summary>
        public static void Request() { var reports = Ensure(); if (!reports._saving) reports.StartCoroutine(reports.Save()); }

        private void OnDestroy() { if (_instance == this) _instance = null; }

        private void Update()
        {
            _frames[_frameNext] = Time.unscaledDeltaTime;
            _frameNext = (_frameNext + 1) % _frames.Length;
            if (_frameCount < _frames.Length) _frameCount++;
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f8Key.wasPressedThisFrame) Request();
            if (CrashReport != null && Time.realtimeSinceStartup > 6f)
            {
                Toast("THE GAME CLOSED UNEXPECTEDLY LAST TIME\nA report was saved: " + PlaytestReportRules.WhereToFind(Application.isMobilePlatform, CrashReport) +
                      "\nPlease send it with a line on what you were doing.", 14f);
                CrashReport = null;
            }
            // A phone has no Player.log to read after a crash: keep the recent log on disk now and then.
            if (_watchSession && Application.isMobilePlatform && Time.unscaledTime >= _mirrorAt && Log.Added != _mirrored)
            {
                _mirrorAt = Time.unscaledTime + 10f; _mirrored = Log.Added;
                MirrorLog();
            }
            if (_canvas != null) _canvas.enabled = Time.unscaledTime < _toastUntil;
        }

        // A phone may close a game it holds in the background without a word: that isn't a crash.
        private void OnApplicationPause(bool paused)
        {
            if (!_watchSession) return;
            if (paused) { if (Application.isMobilePlatform) MirrorLog(); ClearMarker(); }
            else WriteMarker();
        }

        // ---------------------------------------------------------------- the session watch
        private static string MarkerFolder => Application.persistentDataPath;
        private static string MirrorPath => Path.Combine(Application.persistentDataPath, "PlaytestSession.log");

        private static int ProcessId
        {
            get { try { return System.Diagnostics.Process.GetCurrentProcess().Id; } catch { return 0; } }
        }

        private static void WriteMarker()
        {
            try
            {
                _marker ??= Path.Combine(MarkerFolder, PlaytestReportRules.MarkerFile(ProcessId, DateTime.Now));
                File.WriteAllText(_marker, PlaytestReportRules.MarkerText(ProcessId, NetBuildIdentity.DisplayLabel, DateTime.Now,
                    SceneManager.GetActiveScene().name, Time.realtimeSinceStartup));
            }
            catch (Exception error) { Debug.LogWarning("[BugReport] no session marker: " + error.Message); }
        }

        // The marker says where the game was: a crash report then names the map it went down in.
        private static void MarkScene(Scene scene, LoadSceneMode mode) => WriteMarker();

        private static void ClearMarker()
        {
            try { if (_marker != null && File.Exists(_marker)) File.Delete(_marker); }
            catch (Exception error) { Debug.LogWarning("[BugReport] session marker not removed: " + error.Message); }
        }

        private static void MirrorLog()
        {
            try { File.WriteAllLines(MirrorPath, Log.Snapshot()); }
            catch (Exception error) { Debug.LogWarning("[BugReport] log not mirrored: " + error.Message); }
        }

        /// <summary>A desktop can run two copies (crossplay at home): a marker whose game still runs is not a crash.</summary>
        private static bool StillRunning(int pid)
        {
            if (pid <= 0 || Application.isMobilePlatform) return false;
            try
            {
                using var process = System.Diagnostics.Process.GetProcessById(pid);
                using var me = System.Diagnostics.Process.GetCurrentProcess();
                return !process.HasExited && process.ProcessName == me.ProcessName;
            }
            catch { return false; }
        }

        private static void CheckLastSessions()
        {
            try
            {
                foreach (string path in Directory.GetFiles(MarkerFolder, PlaytestReportRules.MarkerPattern))
                {
                    string text = File.ReadAllText(path);
                    var marker = PlaytestReportRules.ParseMarker(text);
                    if (StillRunning(marker.pid)) continue;
                    File.Delete(path);
                    CrashReport = SaveCrashReport(text, marker.pid) ?? CrashReport;
                }
            }
            catch (Exception error) { Debug.LogWarning("[BugReport] could not check the last session: " + error.Message); }
        }

        private static string SaveCrashReport(string marker, int pid)
        {
            try
            {
                string folder = Path.Combine(Folder, PlaytestReportRules.FolderName(DateTime.Now) + "_closed-unexpectedly").Replace('/', Path.DirectorySeparatorChar);
                if (Directory.Exists(folder)) folder += "_" + pid;
                Directory.CreateDirectory(folder);
                var text = new StringBuilder();
                text.AppendLine($"{Application.productName} — the last session ended without quitting");
                text.AppendLine("(a crash, a freeze that was closed, or the device closing the game while it was on screen)");
                text.AppendLine($"Found: {DateTime.Now:yyyy-MM-dd HH:mm:ss} (local), at the next launch");
                text.AppendLine($"Now running: {NetBuildIdentity.DisplayLabel} · {Application.platform} · {SystemInfo.operatingSystem} · {SystemInfo.deviceModel}");
                text.AppendLine($"GPU: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsMemorySize} MiB) · RAM {SystemInfo.systemMemorySize} MiB");
                text.AppendLine();
                text.AppendLine("-------- the last session's marker --------");
                text.AppendLine(marker.Trim());
                text.AppendLine();
                text.AppendLine("What were you doing when it closed? (write it here or in your message)");
                if (File.Exists(MirrorPath))
                {
                    text.AppendLine();
                    text.AppendLine("-------- the last session's log, oldest first --------");
                    text.Append(File.ReadAllText(MirrorPath));
                }
                File.WriteAllText(Path.Combine(folder, "report.txt"), text.ToString(), Encoding.UTF8);
                // Unity moved the last session's log aside as this one started.
                string log = Application.consoleLogPath;
                string previous = string.IsNullOrEmpty(log) ? null : Path.Combine(Path.GetDirectoryName(log) ?? "", "Player-prev.log");
                if (previous != null && File.Exists(previous)) File.Copy(previous, Path.Combine(folder, "Player-prev.log"), true);
                Debug.Log("[BugReport] the last session ended unexpectedly; saved " + folder);
                return folder;
            }
            catch (Exception error) { Debug.LogWarning("[BugReport] could not save the crash report: " + error.Message); return null; }
        }

        // ---------------------------------------------------------------- a report
        private IEnumerator Save()
        {
            _saving = true;
            yield return null;   // a menu closed this frame is gone from the next one
            // The editor in batch mode never reaches the end of a frame (no Game view draws), so tests take the game
            // camera's own picture there instead (no HUD).
            bool camera = Application.isBatchMode;
            if (camera) yield return null; else yield return new WaitForEndOfFrame();
            string folder = null;
            try
            {
                folder = Path.Combine(Folder, PlaytestReportRules.FolderName(DateTime.Now)).Replace('/', Path.DirectorySeparatorChar);
                Directory.CreateDirectory(folder);
            }
            catch (Exception error) { Debug.LogWarning("[BugReport] could not make the folder: " + error.Message); folder = null; }
            if (folder != null)
            {
                try
                {
                    var shot = camera ? CameraPicture() : ScreenCapture.CaptureScreenshotAsTexture();
                    if (shot != null)
                    {
                        try { File.WriteAllBytes(Path.Combine(folder, "screenshot.jpg"), shot.EncodeToJPG(82)); }
                        finally { Destroy(shot); }
                    }
                }
                catch (Exception error) { Debug.LogWarning("[BugReport] no screenshot: " + error.Message); }
                try
                {
                    File.WriteAllText(Path.Combine(folder, "report.txt"), Report(), Encoding.UTF8);
                    CopyPlayerLog(folder);
                    LastSaved = folder;
                    bool phone = Application.isMobilePlatform;
                    if (!phone && !Application.isBatchMode) GUIUtility.systemCopyBuffer = folder;
                    Toast("BUG REPORT SAVED" + (phone ? "" : " · FOLDER PATH COPIED") + "\n" + PlaytestReportRules.WhereToFind(phone, folder) +
                          "\nSend that folder with a line on what happened.");
                    Debug.Log("[BugReport] saved " + folder);
                }
                catch (Exception error) { Debug.LogWarning("[BugReport] could not save: " + error.Message); folder = null; }
            }
            if (folder == null) Toast("COULDN'T SAVE THE BUG REPORT");
            _saving = false;
        }

        private static Texture2D CameraPicture()
        {
            var cam = Camera.main;
            if (cam == null) return null;
            int width = 960, height = 540;
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var previousTarget = cam.targetTexture; var previousActive = RenderTexture.active;
            var picture = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                cam.targetTexture = target;
                cam.Render();
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                picture.Apply();
                return picture;
            }
            catch { Destroy(picture); throw; }
            finally { cam.targetTexture = previousTarget; RenderTexture.active = previousActive; RenderTexture.ReleaseTemporary(target); }
        }

        private static void CopyPlayerLog(string folder)
        {
            string path = Application.consoleLogPath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            try
            {
                // Unity still has it open for writing.
                using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var target = File.Create(Path.Combine(folder, Path.GetFileName(path)));
                source.CopyTo(target);
            }
            catch (Exception error) { Debug.LogWarning("[BugReport] the log was not copied: " + error.Message); }
        }

        private string Report()
        {
            var text = new StringBuilder();
            text.AppendLine($"{Application.productName} — playtest bug report");
            text.AppendLine($"Saved: {DateTime.Now:yyyy-MM-dd HH:mm:ss} (local), {Time.realtimeSinceStartup / 60f:0.0} min after launch");
            text.AppendLine($"Build: {NetBuildIdentity.DisplayLabel}");
            // Local only, like the rest of the report: lets the owner confirm store builds read Official (APP_SECURITY.md).
            text.AppendLine($"Integrity: {ProjectHollywood.Platform.AppIntegrity.Verdict.Summary}");
            text.AppendLine($"Platform: {Application.platform} · {SystemInfo.operatingSystem} · {SystemInfo.deviceModel}");
            text.AppendLine($"GPU: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsMemorySize} MiB, {SystemInfo.graphicsDeviceType})");
            text.AppendLine($"CPU: {SystemInfo.processorType} ({SystemInfo.processorCount} threads) · RAM {SystemInfo.systemMemorySize} MiB");
            var settings = RuntimePlayerSettings.Data;
            text.AppendLine($"Screen: {Screen.width}x{Screen.height} {Screen.fullScreenMode} · preset {PlayerSettingsData.PresetNames[Mathf.Clamp(settings.preset, 0, PlayerSettingsData.PresetNames.Length - 1)]} · render scale {settings.renderScale:0.##}");
            var frames = new float[_frameCount];
            for (int i = 0; i < _frameCount; i++) frames[i] = _frames[(_frameNext - _frameCount + i + _frames.Length) % _frames.Length];
            var (fps, worst) = PlaytestReportRules.FrameStats(frames);
            text.AppendLine($"Frame rate (last {_frameCount} frames): {fps:0} fps average, slowest {worst:0} ms");
            text.AppendLine($"Scene: {SceneManager.GetActiveScene().name}");
            var net = NetworkManager.Singleton;
            string session = net == null || !net.IsListening ? "offline" : net.IsHost ? "host" : net.IsServer ? "server" : "guest";
            if (net != null && net.IsListening) session += $" · {(net.IsServer ? net.ConnectedClientsIds.Count : 0)} connected";
            var link = FindFirstObjectByType<ConnectionDiagnostics>();
            if (link != null) session += $" · {link.Status}" + (link.LocalLink != null ? $" · {link.LocalLink.Label}" : "");
            text.AppendLine($"Session: {session}");
            var match = MatchStateNetwork.Instance;
            if (match != null && match.IsSpawned)
                text.AppendLine($"Match: {match.Phase.Value} · {match.CurrentRound.Value}" + (SoloMatch.Active ? $" · solo {SoloMatch.Difficulty}" : "") +
                                (MatchStateNetwork.HangoutLive ? " · hangout" : ""));
            var me = NetworkPlayerCharacter.LocalPlayer;
            if (me != null)
            {
                var p = me.transform.position;
                text.AppendLine($"You: {me.PlayerNameNet.Value} · {me.Role.Value} · at ({p.x:0.0}, {p.y:0.0}, {p.z:0.0})");
            }
            text.AppendLine($"Input: {(TouchControls.Active ? "touch" : GameControls.UsingController ? "controller" : "keyboard and mouse")}");
            text.AppendLine($"Log since launch: {Log.Errors} errors or exceptions, {Log.Warnings} warnings");
            text.AppendLine();
            text.AppendLine("What happened (write it here or in your message):");
            text.AppendLine();
            text.AppendLine($"-------- the last {Log.Capacity} log lines, oldest first --------");
            foreach (var line in Log.Snapshot()) text.AppendLine(line);
            return text.ToString();
        }

        private void Toast(string message, float seconds = 7f)
        {
            if (_canvas == null)
            {
                var root = new GameObject("BugReportCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                root.transform.SetParent(transform, false);
                _canvas = root.GetComponent<Canvas>();
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.sortingOrder = 260;
                var scaler = root.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1600f, 900f);
                scaler.matchWidthOrHeight = .5f;
                var panel = UiFactory.CreatePanel(root.transform, "BugReportToast", new Vector2(.2f, .80f), new Vector2(.8f, .94f),
                    Vector2.zero, Vector2.zero, new Color(.02f, .025f, .03f, .92f));
                panel.GetComponent<Image>().raycastTarget = false;
                _toast = UiFactory.CreateText(panel, "BugReportToastText", "", 16, TextAnchor.MiddleCenter, HollywoodUiTheme.Paper,
                    Vector2.zero, Vector2.one, new Vector2(16f, 6f), new Vector2(-16f, -6f));
                _toast.raycastTarget = false;
            }
            _toast.text = message;
            _toastUntil = Time.unscaledTime + seconds;
            _canvas.enabled = true;
        }
    }
}
