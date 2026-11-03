#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // Footage of the game as it looks on screen (HUD and sound included), 2026-11-02:
    //   FootageHangoutDrivingWithBuddy, FootageHangoutGunFightWithBuddy, FootageDiddyMatch, FootageSurvivorMatch.
    // Each clip plays in the editor's Game view. Its pictures are read from the Game view itself (so the editor's menus and
    // panels stay out of the frame) and written to ffmpeg at 30 fps of real time from a thread of their own; the game's own
    // mixed sound goes to a WAV, and the two are muxed into Recordings/Footage_2026-11-02/<clip>.mp4 when the clip ends.
    // The players are the game's own AI (BenchHunterPilot for Diddy, GameplayVideoPilot for the survivor) or the hangout's
    // gun and car code, so nothing is faked. Run it without -batchmode; the Unity window is maximized while a clip records.
    //   Unity -runTests -testPlatform EditMode -testFilter "ProjectHollywood.Editor.Tests.ControllerMenuPlayTests.FootageDiddyMatch"
    public sealed partial class ControllerMenuPlayTests
    {
        const string FootageFolder = "Recordings/Footage_2026-11-02";
        const int FootageWidth = 1280, FootageHeight = 720, FootageFps = 30;

        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator FootageHangoutDrivingWithBuddy()
        {
            var players = new Players();
            yield return HangoutStart(18831, players);
            var match = players.Match; var local = players.Me;
            yield return WaitGame(3f);

            var cars = HangoutVehicle.All.Where(c => c != null && c.IsSpawned).ToList();
            Assert.IsNotEmpty(cars, "the hangout has cars");
            // The nearest car that really drives off, on open road first: some spawn spots sit on a curb or between a fence and a garage.
            HangoutVehicle car = null;
            var nearest = cars.OrderBy(c => Vector3.Distance(c.transform.position, local.transform.position)).ToList();
            foreach (var candidate in nearest.OrderByDescending(OpenRoad).Take(6))
            {
                local.TeleportServer(candidate.transform.position - candidate.transform.right * 2.3f, candidate.transform.eulerAngles.y + 90f);
                yield return WaitGame(.5f);
                if (!candidate.TryEnterServer(local)) continue;
                Vector3 start = candidate.transform.position;
                float until = Time.time + 2.5f;
                while (Time.time < until) { local.SetDriveInputServer(DriveInput.Clean(1f, 0f, false)); yield return null; }
                float moved = Vector3.Distance(start, candidate.transform.position);
                Debug.Log($"[Footage] {candidate.DisplayName} moved {moved:F1} m in 2.5 s of throttle");
                if (moved > 3f) { car = candidate; break; }
                candidate.ExitServer(local, true);
                yield return WaitGame(.5f);
            }
            Assert.IsNotNull(car, "a car drives off from the hangout's spawn spots");
            // Stop, then the buddy gets in beside the player.
            float stopped = Time.time + 4f;
            while (Time.time < stopped && car.SpeedMetresPerSecond > .6f) { local.SetDriveInputServer(DriveInput.Clean(0f, 0f, true)); yield return null; }
            var buddy = match.SpawnBotSurvivorServer(); Assert.IsNotNull(buddy, "a buddy joins");
            Still(buddy);
            buddy.TeleportServer(car.transform.position + car.transform.right * 2.3f, car.transform.eulerAngles.y - 90f);
            yield return WaitGame(.5f);
            Assert.IsTrue(car.TryEnterServer(buddy), "the buddy gets in beside them");
            yield return WaitGame(.5f);

            var footage = new FootageRecorder("hangout_drive_with_buddy");
            try
            {
                yield return footage.Begin();
                Aim(local, car.transform.eulerAngles.y, 12f);
                yield return WaitGame(1.5f);
                yield return DriveAround(local, car, 95f);
                // Brake to a stop, then everyone out.
                float stopBy = Time.time + 6f;
                while (Time.time < stopBy && car.SpeedMetresPerSecond > .6f) { local.SetDriveInputServer(DriveInput.Clean(0f, 0f, true)); yield return null; }
                local.SetDriveInputServer(DriveInput.Clean(0f, 0f, true));
                yield return WaitGame(1f);
                car.ExitServer(buddy);
                local.PerformInteractServer();
                yield return WaitGame(4f);
                footage.Summary($"clip=hangout_drive_with_buddy\nbuddy={buddy.PlayerNameNet.Value}\ncar={car.DisplayName}\nseconds=95 driving, then parked\n");
            }
            finally { footage.End(); }
        }

        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator FootageHangoutGunFightWithBuddy()
        {
            var players = new Players();
            yield return HangoutStart(18832, players);
            var match = players.Match; var local = players.Me;
            yield return WaitGame(3f);

            var buddy = match.SpawnBotSurvivorServer(); Assert.IsNotNull(buddy, "a buddy joins");
            Still(buddy);
            // Out on the street in the middle of the block: the hangout's spawn points are indoors, where the shots have no room.
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(new Vector3(0f, .1f, 0f), out var street, 6f, UnityEngine.AI.NavMesh.AllAreas), "there is a street to fight on");
            local.TeleportServer(street.position + Vector3.up * .05f, 0f);
            yield return WaitGame(.5f);
            float yaw = FindOpenLine(local.transform.position, 14f, out float open) ? open : local.transform.eulerAngles.y;
            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            local.TeleportServer(local.transform.position, yaw);
            buddy.TeleportServer(local.transform.position + forward * 6f, yaw + 180f);
            yield return WaitGame(1f);

            var footage = new FootageRecorder("hangout_gun_fight_with_buddy");
            try
            {
                yield return footage.Begin();
                // Pistols, then the SMG, then the shotgun. The buddy shoots back in bursts with the same gun.
                yield return Shootout(local, buddy, HangoutGun.Pistol, 12f, 1.2f);
                yield return WaitGame(3f);
                yield return Shootout(local, buddy, HangoutGun.Smg, 10f, 1.8f);
                yield return WaitGame(3f);
                yield return Shootout(local, buddy, HangoutGun.Shotgun, 8f, 1.6f);
                yield return WaitGame(3f);
                footage.Summary($"clip=hangout_gun_fight_with_buddy\nbuddy={buddy.PlayerNameNet.Value}\nplayer_alive={local.IsAlive.Value}\nguns=pistol, smg, shotgun\n");
            }
            finally { footage.End(); }
        }

        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator FootageDiddyMatch()
        {
            var players = new Players();
            yield return SoloStart(SoloRole.Hunter, 18841, players);
            var match = players.Match; var diddy = players.Me;
            Assert.AreEqual(PlayerRole.Hunter, diddy.Role.Value, "the player is Diddy");
            diddy.SelectHunterEquipmentServer(HunterEquipment.Axe);
            // Diddy played the way a person plays him: the same pilot the balance benchmark uses.
            var pilot = new BenchHunterPilot { Me = diddy };
            pilot.Listen(true);
            yield return WaitGame(2f);
            yield return RecordMatch("diddy_match", match, diddy, () => pilot.Step(), 2400f);
            pilot.Listen(false);
        }

        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator FootageSurvivorMatch()
        {
            var players = new Players();
            yield return SoloStart(SoloRole.Survivor, 18842, players);
            var match = players.Match; var survivor = players.Me;
            Assert.AreEqual(PlayerRole.Survivor, survivor.Role.Value, "the player is a survivor");
            // The survivor runs from Diddy, sidesteps his swings and explores while he is out of reach.
            var pilot = new GameplayVideoPilot { Me = survivor, Hunter = false };
            yield return WaitGame(2f);
            yield return RecordMatch("survivor_match", match, survivor, () => pilot.Step(), 2400f);
        }

        // ---------------------------------------------------------------- set-up shared by the clips

        // Set-up hands the match and the local player back through this box (a coroutine cannot return them).
        sealed class Players { public MatchStateNetwork Match; public NetworkPlayerCharacter Me; }

        static IEnumerator HangoutStart(ushort port, Players into)
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartLocalHostAsync("127.0.0.1", port, "DetroitNeighborhood", hangout: true);
            yield return Until(() => start.IsCompleted, "Hangout host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Hangout scene did not load", NeighborhoodLoadSeconds);
            into.Match = MatchStateNetwork.Instance; into.Me = NetworkPlayerCharacter.LocalPlayer;
            yield return Until(() => into.Match.Phase.Value == MatchPhase.Playing, "the hangout never opened", 60);
        }

        static IEnumerator SoloStart(SoloRole role, ushort port, Players into)
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", role, SoloDifficulty.Normal, 4, port);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return UntilNeighborhoodLoaded();
            into.Match = MatchStateNetwork.Instance; into.Me = NetworkPlayerCharacter.LocalPlayer;
            yield return Until(() => into.Match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
        }

        // ---------------------------------------------------------------- clips

        // Clear ground for a car to roll ahead and back: nothing solid within 22 m in front or 12 m behind it.
        static bool OpenRoad(HangoutVehicle car)
        {
            Vector3 eye = car.transform.position + Vector3.up * .6f;
            return !Physics.SphereCast(eye, 1f, car.transform.forward, out _, 22f, ~0, QueryTriggerInteraction.Ignore)
                && !Physics.SphereCast(eye, 1f, -car.transform.forward, out _, 12f, ~0, QueryTriggerInteraction.Ignore);
        }

        // A simple wander: drive ahead, and when something is straight ahead, or the car has made no progress, back off and
        // turn away, then carry on.
        static IEnumerator DriveAround(NetworkPlayerCharacter driver, HangoutVehicle car, float seconds)
        {
            float until = Time.time + seconds; int mode = 0; float modeUntil = 0f, away = 1f;
            Vector3 lastSpot = car.transform.position; float lastCheck = Time.time;
            while (Time.time < until && car != null)
            {
                bool blocked = mode == 0 && Physics.SphereCast(car.transform.position + Vector3.up * .6f, .9f, car.transform.forward, out var hit, 9f, ~0, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(car.transform);
                bool wedged = Time.time - lastCheck > 3f && Vector3.Distance(car.transform.position, lastSpot) < .8f;
                if (Time.time - lastCheck > 3f) { lastSpot = car.transform.position; lastCheck = Time.time; }
                if (wedged && mode == 0) blocked = true;
                if (blocked) { mode = 1; modeUntil = Time.time + 1.1f; away = -away; }
                else if (mode == 1 && Time.time >= modeUntil) { mode = 2; modeUntil = Time.time + 1f; }
                else if (mode == 2 && Time.time >= modeUntil) mode = 0;
                float throttle = mode == 1 ? -.8f : mode == 2 ? .8f : 1f;
                float steer = mode == 1 ? -away : mode == 2 ? away : .25f * Mathf.Sin(Time.time * .8f);
                driver.SetDriveInputServer(DriveInput.Clean(throttle, steer, false));
                yield return null;
            }
        }

        // The player and the buddy trade shots with one gun for `seconds`: the player fires every frame (the gun's own rate
        // decides what gets through) and the buddy fires a short burst every `buddyBurstEvery` seconds.
        static IEnumerator Shootout(NetworkPlayerCharacter me, NetworkPlayerCharacter foe, HangoutGun gun, float seconds, float buddyBurstEvery)
        {
            me.SelectHangoutGunServer((int)gun);
            foe.SelectHangoutGunServer((int)gun);
            float until = Time.time + seconds, burstUntil = -1f, nextBurst = Time.time + .6f;
            while (Time.time < until)
            {
                Vector3 target = foe.transform.position + Vector3.up * 1.2f;
                Aim(me, Quaternion.LookRotation(target - me.transform.position).eulerAngles.y, 2f);
                me.PerformHangoutShotServer(target);
                if (Time.time >= nextBurst) { burstUntil = Time.time + .4f; nextBurst = Time.time + buddyBurstEvery; }
                if (Time.time < burstUntil) foe.PerformHangoutShotServer(me.transform.position + Vector3.up * 1.2f);
                yield return null;
            }
        }

        // Plays one match to its end (or the time limit) with `step` run every frame, then holds the results screen.
        static IEnumerator RecordMatch(string clip, MatchStateNetwork match, NetworkPlayerCharacter me, System.Action step, float maxSeconds)
        {
            var footage = new FootageRecorder(clip);
            try
            {
                yield return footage.Begin();
                float started = Time.time;
                while (match.Phase.Value == MatchPhase.Playing && Time.time - started < maxSeconds) { step(); yield return null; }
                footage.Summary(
                    $"clip={clip}\nseconds={Time.time - started:F1}\nphase={match.Phase.Value}\n" +
                    $"win={(match.Phase.Value == MatchPhase.Playing ? "none, time limit" : match.WinReason.Value.ToString())}\n" +
                    $"receipts={match.ReceiptsLeaked.Value}/{match.ReceiptsRequired.Value}\n" +
                    $"player={me.PlayerNameNet.Value} role={me.Role.Value} alive={me.IsAlive.Value} escaped={me.HasEscaped.Value}\n");
                yield return WaitGame(12f);
            }
            finally { footage.End(); }
        }

        // ---------------------------------------------------------------- recording

        // One clip: the Unity window maximized, the picture and the game's sound written to files, then muxed together.
        sealed class FootageRecorder
        {
            [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int command);
            [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
            const int ShowMaximized = 3, ShowRestored = 9;

            readonly string _folder, _name, _picture, _audio, _final;
            IntPtr _window;
            FootageDriver _driver;

            public FootageRecorder(string name)
            {
                _name = name;
                _folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", FootageFolder));
                _picture = Path.Combine(_folder, name + "_picture.mp4");
                _audio = Path.Combine(_folder, name + "_audio.wav");
                _final = Path.Combine(_folder, name + ".mp4");
            }

            public IEnumerator Begin()
            {
                Directory.CreateDirectory(_folder);
                foreach (var old in new[] { _picture, _audio, _final }) if (File.Exists(old)) File.Delete(old);
                Application.runInBackground = true;
                _window = Process.GetCurrentProcess().MainWindowHandle;
                if (_window != IntPtr.Zero) { ShowWindow(_window, ShowMaximized); SetForegroundWindow(_window); }
                var gameView = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
                var window = EditorWindow.GetWindow(gameView); window.maximized = true; window.Focus();
                yield return WaitGame(2f);   // let the layout settle at the new size before the first picture

                var go = new GameObject("Footage driver");
                Object.DontDestroyOnLoad(go);
                _driver = go.AddComponent<FootageDriver>();
                _driver.Begin(_picture, _audio, FootageWidth, FootageHeight, FootageFps);
                Debug.Log($"[Footage] {_name}: recording to {_picture}");
            }

            public void Summary(string text)
            {
                Directory.CreateDirectory(_folder);
                File.WriteAllText(Path.Combine(_folder, _name + "_summary.txt"), text);
                Debug.Log($"[Footage] {_name}: {text.Replace('\n', ' ')}");
            }

            public void End()
            {
                if (_driver != null)
                {
                    _driver.Finish();
                    bool hasSound = _driver.HasSound;
                    Object.Destroy(_driver.gameObject); _driver = null;
                    Mux(hasSound);
                }
                if (_window != IntPtr.Zero) ShowWindow(_window, ShowRestored);
            }

            // The picture and the sound become one MP4 with the sound in it.
            void Mux(bool hasSound)
            {
                if (!File.Exists(_picture)) return;
                string inputs = $"-i \"{_picture}\"" + (hasSound ? $" -i \"{_audio}\"" : "");
                string maps = hasSound ? "-map 0:v -map 1:a -c:a aac -b:a 192k -shortest" : "-an";
                var mux = new ProcessStartInfo(ShowcaseEncoder.Ffmpeg, $"-hide_banner -loglevel warning -y {inputs} {maps} -c:v copy -movflags +faststart \"{_final}\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
                using (var process = Process.Start(mux))
                {
                    string errors = process.StandardError.ReadToEnd();
                    process.WaitForExit();
                    if (process.ExitCode != 0) { Debug.LogWarning($"[Footage] {_name}: mux failed: {errors}"); return; }
                }
                File.Delete(_picture); File.Delete(_audio);
                Debug.Log($"[Footage] {_name}: wrote {_final} ({new FileInfo(_final).Length / 1048576.0:F1} MB, sound: {hasSound})");
            }
        }

        // Runs while a clip is recorded. The Game view is read on the main thread (once per frame); a thread of its own writes
        // the newest picture to ffmpeg at 30 fps of real time, so a slow encoder never stalls the game. The game's mixed sound
        // is written to a WAV from the audio thread.
        sealed class FootageDriver : MonoBehaviour
        {
            readonly object _soundGate = new object(), _pictureGate = new object();
            BinaryWriter _wav;
            string _wavPath;
            int _samples, _channels = 2, _rate;
            Process _ffmpeg;
            Stream _pictures;
            Thread _writer;
            byte[] _latest;
            bool _hasLatest;
            RenderTexture _screen, _target;
            int _readbacksInFlight;
            int _width, _height, _fps;
            bool _running;
            int _captured, _written;
            double _captureMs;
            float _reportAt;

            public bool HasSound => _samples > 0;

            public void Begin(string picturePath, string audioPath, int width, int height, int fps)
            {
                _width = width; _height = height; _fps = fps;
                var info = new ProcessStartInfo(ShowcaseEncoder.Ffmpeg,
                    $"-y -loglevel error -f rawvideo -pix_fmt rgba -s {width}x{height} -r {fps} -i - " +
                    $"-c:v libx264 -preset veryfast -crf 20 -pix_fmt yuv420p -movflags +faststart \"{Path.GetFullPath(picturePath)}\"")
                { UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true };
                _ffmpeg = Process.Start(info);
                _pictures = _ffmpeg.StandardInput.BaseStream;

                _screen = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
                _target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
                _latest = new byte[width * height * 4];

                // The game's own mix: this listener is the only enabled one (kept that way every frame), and the tap sits on it.
                gameObject.AddComponent<AudioListener>();
                _rate = AudioSettings.outputSampleRate;
                _wavPath = audioPath;
                _wav = new BinaryWriter(File.Create(audioPath));
                _wav.Write(new byte[44]);

                _running = true;
                _reportAt = Time.realtimeSinceStartup + 5f;
                _writer = new Thread(WritePictures) { IsBackground = true, Name = "Footage pictures" };
                _writer.Start();
                StartCoroutine(CapturePictures());
            }

            IEnumerator CapturePictures()
            {
                while (_running)
                {
                    yield return new WaitForEndOfFrame();
                    if (!_running) yield break;
                    double start = Time.realtimeSinceStartup;
                    // The Game view is copied on the GPU, cropped to 16:9 without stretching, and read back asynchronously
                    // (a synchronous read of the full view cost about 90 ms a frame and held the game to about 10 fps).
                    ScreenCapture.CaptureScreenshotIntoRenderTexture(_screen);
                    float source = _screen.width / (float)_screen.height, wanted = _width / (float)_height;
                    Vector2 scale = source > wanted ? new Vector2(wanted / source, 1f) : new Vector2(1f, source / wanted);
                    Graphics.Blit(_screen, _target, scale, (Vector2.one - scale) * .5f);
                    if (_readbacksInFlight < 3) { _readbacksInFlight++; AsyncGPUReadback.Request(_target, 0, TextureFormat.RGBA32, OnPicture); }
                    _captureMs += (Time.realtimeSinceStartup - start) * 1000.0;
                    if (Time.realtimeSinceStartup > _reportAt)
                    {
                        _reportAt += 5f;
                        Debug.Log($"[Footage] game time {Time.time:F1} s, {_captured} pictures captured ({_captureMs / Mathf.Max(1, _captured):F1} ms each), {_written} written");
                    }
                }
            }

            void OnPicture(AsyncGPUReadbackRequest request)
            {
                _readbacksInFlight--;
                if (request.hasError) return;
                lock (_pictureGate) { request.GetData<byte>().CopyTo(_latest); _hasLatest = true; }
                _captured++;
            }

            // Writes the newest picture at each 1/fps tick. Falls behind rather than stalling: a late tick is written at once.
            void WritePictures()
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var frame = new byte[_width * _height * 4];
                double next = 0, period = 1.0 / _fps;
                while (_running)
                {
                    double now = clock.Elapsed.TotalSeconds;
                    if (now < next) { Thread.Sleep(1); continue; }
                    lock (_pictureGate) { if (_hasLatest) Buffer.BlockCopy(_latest, 0, frame, 0, frame.Length); else Array.Clear(frame, 0, frame.Length); }
                    try { _pictures.Write(frame, 0, frame.Length); _written++; }
                    catch (IOException) { _running = false; break; }
                    next += period;
                    if (now - next > 1.0) next = now;   // a long stall restarts the timeline instead of writing a burst of copies
                }
            }

            public void Finish()
            {
                if (!_running && _ffmpeg == null) return;
                _running = false;
                if (_writer != null && !_writer.Join(60000)) Debug.LogWarning("[Footage] the picture writer did not stop");
                try { _pictures.Flush(); _pictures.Close(); } catch (IOException) { }
                if (!_ffmpeg.WaitForExit(180000)) _ffmpeg.Kill();
                _ffmpeg.Dispose(); _ffmpeg = null;
                lock (_soundGate)
                {
                    if (_wav == null) return;
                    _wav.Seek(0, SeekOrigin.Begin);
                    _wav.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); _wav.Write(36 + _samples * 2);
                    _wav.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); _wav.Write(16); _wav.Write((short)1); _wav.Write((short)_channels);
                    _wav.Write(_rate); _wav.Write(_rate * _channels * 2); _wav.Write((short)(_channels * 2)); _wav.Write((short)16);
                    _wav.Write(System.Text.Encoding.ASCII.GetBytes("data")); _wav.Write(_samples * 2);
                    _wav.Dispose(); _wav = null;
                }
                if (_samples == 0) { try { File.Delete(_wavPath); } catch (IOException) { } }
                Debug.Log($"[Footage] {_captured} pictures captured, {_written} written ({_written / (double)_fps:F1} s of video)");
            }

            void LateUpdate()
            {
                foreach (var listener in FindObjectsByType<AudioListener>(FindObjectsSortMode.None)) listener.enabled = listener.gameObject == gameObject;
            }

            void OnAudioFilterRead(float[] data, int channels)
            {
                lock (_soundGate)
                {
                    if (_wav == null) return;
                    _channels = channels;
                    foreach (float sample in data) _wav.Write((short)(Mathf.Clamp(sample, -1f, 1f) * 32767));
                    _samples += data.Length;
                }
            }
        }
    }
}
#endif
