#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Flint.WorldBuilder;
using Flint.WorldBuilder.Editor;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>The pre-match scene on each map, for each side (MatchCutsceneDirector).</summary>
    public sealed partial class ControllerMenuPlayTests
    {
        private static string CutsceneFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/Cutscenes_2026-11-05",
            System.Environment.GetEnvironmentVariable("CUTSCENE_LABEL") is { Length: > 0 } label ? label : "review"));

        private IEnumerator StartCutsceneMatch(string scene, SoloRole role, ushort port)
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var host = SessionController.Instance.StartSoloAsync(scene, role, SoloDifficulty.Easy, 1, port);
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.IsSpawned &&
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == scene, scene + " did not load", 240);
            yield return Until(() => MatchStateNetwork.Instance.Phase.Value == MatchPhase.Countdown, "no countdown on " + scene, 60);
        }

        // A map of the ground around each of a stage's marks, in the mark's own space, to stage on: . level ground, a digit for how
        // many half metres it stands above the mark, ~ below it, n someone from the party standing there, C the camera's side.
        private static void ScoutStage(CutsceneStage stage, StringBuilder report)
        {
            var crowd = Object.FindObjectsByType<AmbientNpc>(FindObjectsSortMode.None);
            void Scout(string name, StageMark mark)
            {
                report.AppendLine($"### {stage.scene} {name} at {mark.at} yaw {mark.yaw}   (x -6..6 across, z +9 at the top to -4 at the bottom)");
                Physics.Raycast(mark.at + Vector3.up * 6f, Vector3.down, out var markHit, 14f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                float baseY = markHit.collider != null ? markHit.point.y : mark.at.y;
                report.AppendLine($"ground at the mark: y={baseY:0.00} on {(markHit.collider != null ? markHit.collider.name : "nothing")}");
                for (float z = 9f; z >= -4f; z -= 1f)
                {
                    var line = new StringBuilder($"{z,4:0} ");
                    for (float x = -6f; x <= 6f; x += .5f)
                    {
                        Vector3 at = mark.World(x, 0f, z);
                        bool npc = crowd.Any(n => n != null && (n.transform.position - new Vector3(at.x, n.transform.position.y, at.z)).sqrMagnitude < .2f);
                        char c = '?';
                        if (Physics.Raycast(new Vector3(at.x, baseY + 6f, at.z), Vector3.down, out var hit, 14f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        {
                            float rise = hit.point.y - baseY;
                            c = rise < -.25f ? '~' : Mathf.Abs(rise) < .25f ? '.' : (char)('0' + Mathf.Clamp(Mathf.RoundToInt(rise * 2f), 1, 9));
                        }
                        line.Append(npc ? 'n' : c);
                    }
                    report.AppendLine(line.ToString());
                }
            }
            Scout("evidence", stage.evidence);
            Scout("starlink", stage.starlink);
            Scout("gate", stage.gate);
            Scout("party", stage.party);
            report.AppendLine($"crowd of {crowd.Length}: " + string.Join(" ", crowd.Take(60).Select(n => $"({n.transform.position.x:0},{n.transform.position.z:0})")));
            foreach (var gate in ReceiptWorldPresenter.FindGates()) report.AppendLine($"gate at {gate}");
        }

        // A frame of the scene the way the screen shows it: the picture through its post-processing, then the HUD laid over the finished
        // picture (the game's HUD is an overlay, so it isn't graded, vignetted or smeared with the picture).
        private sealed class CutsceneShooter : System.IDisposable
        {
            private const int UiLayer = 5;
            private readonly Camera _main, _ui;
            private readonly RenderTexture _picture, _overlay;
            private readonly Material _composite;
            private readonly Canvas _canvas;
            private readonly (RenderMode mode, Camera camera, float distance) _was;
            public readonly Texture2D Pixels;

            public CutsceneShooter(int width, int height, CutsceneHud hud)
            {
                _main = Camera.main;
                _picture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
                _overlay = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
                Pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
                _composite = new Material(Shader.Find("Hidden/ShowcaseOverlayComposite"));
                var go = new GameObject("Cutscene HUD camera");
                _ui = go.AddComponent<Camera>();
                _ui.enabled = false; _ui.clearFlags = CameraClearFlags.SolidColor; _ui.backgroundColor = Color.clear;
                _ui.cullingMask = 1 << UiLayer; _ui.allowHDR = false; _ui.allowMSAA = false; _ui.targetTexture = _overlay;
                var data = _ui.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = false; data.renderShadows = false;
                _canvas = hud.Canvas;
                _was = (_canvas.renderMode, _canvas.worldCamera, _canvas.planeDistance);
                foreach (var t in _canvas.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = UiLayer;
                _canvas.renderMode = RenderMode.ScreenSpaceCamera; _canvas.worldCamera = _ui; _canvas.planeDistance = 1f;
            }

            public Texture2D Shoot()
            {
                Canvas.ForceUpdateCanvases();
                _main.targetTexture = _picture;
                _main.Render();
                _main.targetTexture = null;
                _ui.Render();
                Graphics.Blit(_overlay, _picture, _composite);
                var active = RenderTexture.active; RenderTexture.active = _picture;
                Pixels.ReadPixels(new Rect(0, 0, Pixels.width, Pixels.height), 0, 0);
                Pixels.Apply();
                RenderTexture.active = active;
                return Pixels;
            }

            public void Dispose()
            {
                _main.targetTexture = null;
                _canvas.renderMode = _was.mode; _canvas.worldCamera = _was.camera; _canvas.planeDistance = _was.distance;
                Object.Destroy(_ui.gameObject); Object.Destroy(_composite); Object.Destroy(Pixels);
                _picture.Release(); Object.Destroy(_picture); _overlay.Release(); Object.Destroy(_overlay);
            }
        }

        private static IEnumerator ReviewSide(MatchCutsceneDirector director, MatchStateNetwork match, string scene, bool diddy, StringBuilder report, int cols)
        {
            const int cellW = 480, cellH = 270, fullW = 960, fullH = 540;
            Assert.IsTrue(director.ReviewBegin(diddy), "the scene starts on " + scene);
            float duration = director.SceneLength;
            Assert.LessOrEqual(duration, MatchCutsceneRules.MaxSeconds, "the scene has to fit the countdown");
            Assert.GreaterOrEqual(duration, 8f);
            var script = director.Script;
            // What Flint's own audit says about the shots.
            report.AppendLine($"## {script.sequence.sequenceId}  {duration:0.0}s");
            try
            {
                var audit = FlintCinematicAudit.Analyze(script.sequence);
                report.AppendLine($"Flint audit: score {audit.score} ({audit.band}), {audit.errorCount} errors, {audit.warningCount} warnings");
                foreach (var finding in audit.findings) report.AppendLine($"- {finding.severity} {finding.code} [{finding.shotId}] {finding.detail}");
            }
            catch (System.Exception ex) { report.AppendLine("Flint audit failed: " + ex.GetType().Name + " " + ex.Message); }

            var samples = new List<float>();
            for (int i = 0; i < script.sequence.shots.Count; i++)
            {
                float from = FlintCinematicEvaluation.ShotStart(script.sequence, i), length = FlintCinematicEvaluation.ShotDuration(script.sequence.shots[i]);
                samples.Add(from + length * .2f); samples.Add(from + length * .55f); samples.Add(from + length * .92f);
            }
            int rows = Mathf.CeilToInt(samples.Count / (float)cols);
            var sheet = new Texture2D(cellW * cols, cellH * rows, TextureFormat.RGB24, false);
            int next = 0;
            int frame = Time.frameCount;
            float t = 0f;
            using var shooter = new CutsceneShooter(fullW, fullH, director.Hud);
            while (t < duration && next < samples.Count)
            {
                match.PhaseTimer.Value = 14f;
                t += 1f / 20f;
                director.ReviewAt(t, 1f / 20f);
                if (t >= samples[next])
                {
                    var full = shooter.Shoot();
                    Directory.CreateDirectory(CutsceneFolder);
                    File.WriteAllBytes(Path.Combine(CutsceneFolder, $"{script.sequence.sequenceId}_{next:00}.jpg"), full.EncodeToJPG(84));
                    var small = RenderTexture.GetTemporary(cellW, cellH);
                    Graphics.Blit(full, small);
                    var active = RenderTexture.active; RenderTexture.active = small;
                    var cell = new Texture2D(cellW, cellH, TextureFormat.RGB24, false);
                    cell.ReadPixels(new Rect(0, 0, cellW, cellH), 0, 0); cell.Apply();
                    RenderTexture.active = active; RenderTexture.ReleaseTemporary(small);
                    int col = next % cols, row = rows - 1 - next / cols;
                    sheet.SetPixels(col * cellW, row * cellH, cellW, cellH, cell.GetPixels());
                    Object.Destroy(cell);
                    next++;
                }
                int until = Time.frameCount + 1;
                while (Time.frameCount < until) yield return null;
            }
            sheet.Apply();
            Directory.CreateDirectory(CutsceneFolder);
            File.WriteAllBytes(Path.Combine(CutsceneFolder, script.sequence.sequenceId + ".jpg"), sheet.EncodeToJPG(82));
            Object.Destroy(sheet);
            director.ReviewEnd();
            yield return null;
        }

        // Each scene as a real video with its sound, a frame at a time so it doesn't need a window or depend on this machine's speed.
        // The sound is the scene's own cues and music (the map's ambience isn't in it, as the match's clock isn't running real time).
        private static IEnumerator RenderSide(MatchCutsceneDirector director, MatchStateNetwork match, bool diddy, string suffix)
        {
            const int height = 720, fps = 30;
            // The file is the screen's shape: an odd width won't encode.
            int width = Mathf.RoundToInt(height * (MatchCutsceneDirector.ForcedAspect ?? 16f / 9f) / 2f) * 2;
            Assert.IsTrue(director.ReviewBegin(diddy));
            var script = director.Script;
            string id = script.sequence.sequenceId + suffix;
            Directory.CreateDirectory(CutsceneFolder);
            string silent = Path.Combine(CutsceneFolder, id + ".silent.mp4");
            var info = new ProcessStartInfo(ShowcaseFfmpeg, $"-y -hide_banner -loglevel error -f rawvideo -pix_fmt rgb24 -s {width}x{height} -r {fps} -i - -vf vflip -c:v libx264 -preset medium -crf 18 -pix_fmt yuv420p -color_primaries bt709 -color_trc bt709 -colorspace bt709 \"{silent}\"")
            { UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true };
            var ffmpeg = Process.Start(info);
            var pipe = ffmpeg.StandardInput.BaseStream;

            var shooter = new CutsceneShooter(width, height, director.Hud);
            Time.captureFramerate = fps;
            try
            {
                int frames = Mathf.CeilToInt(script.Duration * fps);
                for (int i = 0; i <= frames; i++)
                {
                    match.PhaseTimer.Value = 14f;
                    int until = Time.frameCount + 1;
                    while (Time.frameCount < until) yield return null;
                    director.ReviewAt(i / (float)fps, 1f / fps);
                    byte[] raw = shooter.Shoot().GetRawTextureData();
                    pipe.Write(raw, 0, raw.Length);
                }
            }
            finally
            {
                Time.captureFramerate = 0;
                shooter.Dispose();
                pipe.Close();
                ffmpeg.WaitForExit(120000);
            }

            // The sound: the scene's cues laid out on a track, then the music mixed in at the point the game starts it.
            string track = Path.Combine(CutsceneFolder, id + ".cues.wav");
            WriteCueTrack(script, track);
            string final = Path.Combine(CutsceneFolder, id + ".mp4");
            string theme = Path.GetFullPath(Path.Combine(Application.dataPath, "_Project/Resources/Audio/Music/ChaseTheme.ogg"));
            float length = script.Duration;
            string filter = $"[1:a]volume=0.7[c];[2:a]volume=0.62,afade=t=in:st=0:d=0.6,afade=t=out:st={length - .5f:0.00}:d=0.5[m];[c][m]amix=inputs=2:normalize=0:duration=first,alimiter=limit=0.95[a]";
            var mux = Process.Start(new ProcessStartInfo(ShowcaseFfmpeg, $"-y -hide_banner -loglevel error -i \"{silent}\" -i \"{track}\" -ss 11.61 -i \"{theme}\" -filter_complex \"{filter}\" -map 0:v -map [a] -c:v copy -c:a aac -b:a 192k -shortest \"{final}\"")
            { UseShellExecute = false, CreateNoWindow = true });
            mux.WaitForExit(120000);
            File.Delete(silent);
            File.Delete(track);
            director.ReviewEnd();
            yield return null;
        }

        private const string ShowcaseFfmpeg = "C:/Users/aubre/AppData/Local/Microsoft/WinGet/Packages/Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe/ffmpeg-9.0-full_build/bin/ffmpeg.exe";

        private static void WriteCueTrack(CutsceneScript script, string path)
        {
            const int rate = 48000;
            var mix = new float[Mathf.CeilToInt(script.Duration * rate) * 2];
            foreach (var cue in script.sequence.cues)
            {
                if (cue.value == null || !cue.value.StartsWith(CutsceneStoryboard.SfxPrefix)) continue;
                if (!System.Enum.TryParse(cue.value.Substring(CutsceneStoryboard.SfxPrefix.Length), out ProjectHollywood.Audio.SoundCue sound)) continue;
                var clip = ProjectHollywood.Audio.AudioManager.Instance != null ? ProjectHollywood.Audio.AudioManager.Instance.ClipFor(sound) : null;
                if (clip == null) continue;
                var data = new float[clip.samples * clip.channels];
                if (!clip.GetData(data, 0)) { Debug.LogWarning("Cutscene video: no samples for " + sound); continue; }
                float at = FlintCinematicEvaluation.CueTime(script.sequence, cue);
                double step = clip.frequency / (double)rate;
                int start = Mathf.RoundToInt(at * rate);
                for (int i = start; i < mix.Length / 2; i++)
                {
                    double position = (i - start) * step;
                    int frame = (int)position;
                    if (frame >= clip.samples - 1) break;
                    float k = (float)(position - frame);
                    for (int c = 0; c < 2; c++)
                    {
                        int channel = Mathf.Min(c, clip.channels - 1);
                        mix[i * 2 + c] += Mathf.Lerp(data[frame * clip.channels + channel], data[(frame + 1) * clip.channels + channel], k) * cue.blendSeconds;
                    }
                }
            }
            using var w = new BinaryWriter(File.Create(path));
            int bytes = mix.Length * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(rate); w.Write(rate * 4); w.Write((short)4); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
            foreach (float s in mix) w.Write((short)(Mathf.Clamp(s, -1f, 1f) * 32000f));
        }

        // Opt-in: writes Recordings/Cutscenes_2026-11-05/$CUTSCENE_LABEL/<map>-<side>.mp4. CUTSCENE_MAPS and CUTSCENE_SIDES as below,
        // CUTSCENE_HERO a character index, CUTSCENE_ASPECT a screen shape (a phone is 2.22), CUTSCENE_TOUCH=1 a touch screen's words.
        [UnityTest, Explicit, Timeout(1800000)]
        public IEnumerator CutsceneRenderVideos()
        {
            string[] scenes = (System.Environment.GetEnvironmentVariable("CUTSCENE_MAPS") is { Length: > 0 } list ? list.Split(',') : CutsceneStages.All.Select(s => s.scene).ToArray());
            string sides = System.Environment.GetEnvironmentVariable("CUTSCENE_SIDES") ?? "both";
            MatchCutsceneDirector.ForcedAspect = float.TryParse(System.Environment.GetEnvironmentVariable("CUTSCENE_ASPECT"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float aspect) ? aspect : 16f / 9f;
            if (int.TryParse(System.Environment.GetEnvironmentVariable("CUTSCENE_HERO"), out int hero)) MatchCutsceneDirector.ForcedHeroLook = hero;
            bool touchWas = TouchControls.EditorForce;
            if (System.Environment.GetEnvironmentVariable("CUTSCENE_TOUCH") == "1") TouchControls.EditorForce = true;
            try
            {
                ushort port = 18880;
                foreach (string scene in scenes)
                {
                    yield return StartCutsceneMatch(scene, SoloRole.Survivor, port++);
                    var match = MatchStateNetwork.Instance;
                    var director = MatchCutsceneDirector.Instance;
                    if (director.Playing) { director.ReviewEnd(); yield return null; }
                    if (sides != "diddy") yield return RenderSide(director, match, false, "");
                    if (sides != "guest") yield return RenderSide(director, match, true, "");
                    SoloMatch.End();
                    SessionController.Instance.LeaveSessionAndReturnToMenu();
                    yield return Until(() => MatchStateNetwork.Instance == null || !MatchStateNetwork.Instance.IsSpawned, "left " + scene, 60);
                    yield return new WaitForSecondsRealtime(1f);
                }
            }
            finally { MatchCutsceneDirector.ForcedAspect = null; MatchCutsceneDirector.ForcedHeroLook = null; Time.captureFramerate = 0; TouchControls.EditorForce = touchWas; }
        }

        // What each shot asks of the renderer, beside the player's own view at their spawn. Opt-in, written to draw_counts.md in the label's
        // folder. With PH_EMULATE_PHONE=1 it counts the phone tier at Medium, on this PC.
        [UnityTest, Explicit, Timeout(1200000)]
        public IEnumerator CutsceneDrawCounts()
        {
            string[] scenes = (System.Environment.GetEnvironmentVariable("CUTSCENE_MAPS") is { Length: > 0 } list ? list.Split(',') : CutsceneStages.All.Select(s => s.scene).ToArray());
            bool phone = !ProjectHollywood.Config.RuntimePlayerSettings.DesktopDisplay;
            string settingsWere = JsonUtility.ToJson(ProjectHollywood.Config.RuntimePlayerSettings.Data);
            if (phone)
            {
                ProjectHollywood.Config.RuntimePlayerSettings.Data.SetPreset(ProjectHollywood.Config.PlayerSettingsData.MediumPreset, true);
                ProjectHollywood.Config.RuntimePlayerSettings.Apply();
            }
            bool preference = MatchCutsceneDirector.EnabledPreference;
            MatchCutsceneDirector.EnabledPreference = false;
            MatchCutsceneDirector.ForcedAspect = phone ? 2.22f : 16f / 9f;
            var report = new StringBuilder($"# Draw counts, {(phone ? "phone tier at Medium" : "PC tier")}\n");
            try
            {
                ushort port = 18875;
                foreach (string scene in scenes)
                {
                    yield return StartCutsceneMatch(scene, SoloRole.Survivor, port++);
                    var match = MatchStateNetwork.Instance;
                    var director = MatchCutsceneDirector.Instance;
                    // A batch run has no screen: a camera only draws itself each frame with a texture to draw into.
                    var main = Camera.main;
                    var target = new RenderTexture(1600, phone ? 720 : 900, 24, RenderTextureFormat.ARGB32);
                    main.targetTexture = target;
                    foreach (bool diddy in new[] { false, true })
                    {
                        Assert.IsTrue(director.ReviewBegin(diddy));
                        var sequence = director.Script.sequence;
                        report.AppendLine($"\n## {sequence.sequenceId}: cast of {director.PuppetCount} and props built in {director.BuildMilliseconds:0} ms");
                        var draws = sequence.shots.Select(_ => new List<long>()).ToArray();
                        var triangles = sequence.shots.Select(_ => new List<long>()).ToArray();
                        float duration = director.SceneLength;
                        for (float t = 0f; t < duration; t += 1f / 30f)
                        {
                            match.PhaseTimer.Value = 14f;
                            director.ReviewAt(t, 1f / 30f);
                            int frame = Time.frameCount;
                            while (Time.frameCount == frame) yield return null;
                            int shot = sequence.shots.Count - 1;
                            for (int i = 0; i < sequence.shots.Count; i++)
                                if (t < FlintCinematicEvaluation.ShotStart(sequence, i) + FlintCinematicEvaluation.ShotDuration(sequence.shots[i])) { shot = i; break; }
                            draws[shot].Add(Stat("drawCalls")); triangles[shot].Add(Stat("triangles"));
                        }
                        for (int i = 0; i < sequence.shots.Count; i++)
                        {
                            var d = draws[i].OrderBy(v => v).ToList(); var k = triangles[i].OrderBy(v => v).ToList();
                            if (d.Count > 0) report.AppendLine($"- {sequence.shots[i].id}: {d[d.Count / 2]} draws (peak {d[d.Count - 1]}), {k[k.Count / 2] / 1000}k triangles (peak {k[k.Count - 1] / 1000}k)");
                        }
                        director.ReviewEnd();
                        yield return null;
                    }
                    // What the match asks at the same moment: the player's own camera at their spawn.
                    var own = new List<long>(); var ownTriangles = new List<long>();
                    for (int i = 0; i < 40; i++)
                    {
                        match.PhaseTimer.Value = 14f;
                        int frame = Time.frameCount;
                        while (Time.frameCount == frame) yield return null;
                        if (i >= 10) { own.Add(Stat("drawCalls")); ownTriangles.Add(Stat("triangles")); }
                    }
                    own.Sort(); ownTriangles.Sort();
                    report.AppendLine($"\n{scene}, the player's own view at their spawn: {own[own.Count / 2]} draws, {ownTriangles[ownTriangles.Count / 2] / 1000}k triangles");
                    main.targetTexture = null;
                    target.Release(); Object.Destroy(target);
                    Directory.CreateDirectory(CutsceneFolder);
                    File.WriteAllText(Path.Combine(CutsceneFolder, "draw_counts.md"), report.ToString());
                    SoloMatch.End();
                    SessionController.Instance.LeaveSessionAndReturnToMenu();
                    yield return Until(() => MatchStateNetwork.Instance == null || !MatchStateNetwork.Instance.IsSpawned, "left " + scene, 60);
                    yield return new WaitForSecondsRealtime(1f);
                }
            }
            finally
            {
                MatchCutsceneDirector.ForcedAspect = null;
                MatchCutsceneDirector.EnabledPreference = preference;
                JsonUtility.FromJsonOverwrite(settingsWere, ProjectHollywood.Config.RuntimePlayerSettings.Data);
                ProjectHollywood.Config.RuntimePlayerSettings.Apply();
            }
        }

        // ---- The scene in a real match: it takes the screen over the countdown, and gives everything back.
        private IEnumerator SceneRunsFor(SoloRole role, ushort port, string headline, string closer)
        {
            bool preference = MatchCutsceneDirector.EnabledPreference;
            MatchCutsceneDirector.EnabledPreference = true;
            try
            {
                yield return StartCutsceneMatch("DetroitNeighborhood", role, port);
                var match = MatchStateNetwork.Instance;
                var director = MatchCutsceneDirector.Instance;
                Assert.IsNotNull(director, "the director is on the presenter");
                yield return Until(() => director.Playing, "the scene never started", 5);
                Assert.IsTrue(MatchCutsceneDirector.OwnsCamera, "it has the camera");
                var briefing = Object.FindFirstObjectByType<MatchBriefingHud>();
                Assert.IsFalse(briefing != null && briefing.Showing, "the briefing screen doesn't play on top");
                Assert.AreEqual(headline, director.Hud.Role);
                Assert.Greater(director.PuppetCount, 0);
                Debug.Log($"[Cutscene] {role}: cast of {director.PuppetCount} and props built in {director.BuildMilliseconds:0} ms");
                var local = NetworkPlayerCharacter.LocalPlayer;
                var body = local.GetComponentInChildren<Renderer>(true);
                Assert.IsTrue(body.forceRenderingOff, "the real player is out of the shot");

                // The objectives come up one at a time, in order, each on its own shot.
                for (int step = 0; step < 3; step++)
                {
                    int wanted = step;
                    yield return Until(() => director.Hud.StepShowing == wanted, "objective " + (wanted + 1) + " never came up", 11);
                    Assert.IsNotEmpty(director.Hud.StepTitle(wanted));
                    StringAssert.Contains(".", director.Hud.StepLine(wanted) + ".");
                }
                yield return Until(() => director.Hud.Closer == closer, "the send-off", 8);

                // It ends on the beat, before the 3-2-1, whatever this machine's frame rate did.
                yield return Until(() => !director.Playing, "the scene never ended", 8);
                Assert.Greater(match.PhaseTimer.Value, MatchCutsceneRules.EndsAtTimer - 1f, "it ended on time");
                Assert.IsFalse(MatchCutsceneDirector.OwnsCamera);
                yield return null;
                yield return null;
                Assert.IsNull(GameObject.Find("Match cutscene stage"), "the stage is gone");
                Assert.IsFalse(body.forceRenderingOff, "the real player is back");
                Assert.AreEqual(new Rect(0f, 0f, 1f, 1f), Camera.main.rect);
                Assert.Less(Mathf.Abs(Camera.main.aspect - Camera.main.pixelWidth / (float)Camera.main.pixelHeight), .02f, "the camera's shape is back to the screen's");
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "the match starts on time", 6);
                yield return new WaitForSecondsRealtime(.6f);
                Assert.Less(Vector3.Distance(Camera.main.transform.position, local.transform.position), 7f, "the camera's on the player");
                Assert.Greater(FindEnabledHudCanvases(), 0, "the HUD is back");
            }
            finally { SoloMatch.End(); MatchCutsceneDirector.EnabledPreference = preference; }
        }

        private static int FindEnabledHudCanvases() => Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Count(c => c.isRootCanvas && c.enabled && c.renderMode == RenderMode.ScreenSpaceOverlay);

        [UnityTest, Timeout(360000)]
        public IEnumerator PreMatchSceneShowsAGuestTheirObjectivesAndGivesEverythingBack()
        {
            yield return SceneRunsFor(SoloRole.Survivor, 18890, "YOU'RE A CIA OPERATIVE", "DO IT BEFORE DIDDY FINDS OUT.");
        }

        [UnityTest, Timeout(360000)]
        public IEnumerator PreMatchSceneShowsDiddyHisObjectivesAndGivesEverythingBack()
        {
            yield return SceneRunsFor(SoloRole.Hunter, 18891, "YOU'RE DIDDY", "NOBODY LEAVES THE PARTY.");
        }

        [UnityTest, Timeout(360000)]
        public IEnumerator APressSkipsThePreMatchSceneOnYourOwnScreen()
        {
            bool preference = MatchCutsceneDirector.EnabledPreference;
            MatchCutsceneDirector.EnabledPreference = true;
            Gamepad pad = null;
            try
            {
                yield return StartCutsceneMatch("DetroitNeighborhood", SoloRole.Survivor, 18892);
                var match = MatchStateNetwork.Instance;
                var director = MatchCutsceneDirector.Instance;
                pad = InputSystem.AddDevice<Gamepad>();
                pad.MakeCurrent();
                yield return Until(() => director.Playing && director.SceneClock > .6f, "the scene never got going", 8);
                yield return ASkipPressOnlySkips(pad, match, () => director.Playing);
                Assert.IsFalse(MatchCutsceneDirector.OwnsCamera);
                yield return new WaitForSecondsRealtime(.5f);
                Assert.IsFalse(director.Playing, "and it doesn't come back");
                var briefing = Object.FindFirstObjectByType<MatchBriefingHud>();
                Assert.IsFalse(briefing != null && briefing.Showing, "nor does the briefing take its place");
            }
            finally { if (pad != null) InputSystem.RemoveDevice(pad); SoloMatch.End(); MatchCutsceneDirector.EnabledPreference = preference; }
        }

        // A scene's flash doesn't go off again in the next scene on the same match, as it did when the Diddy followed a guest's scene.
        [UnityTest, Timeout(360000)]
        public IEnumerator ASecondSceneOnTheSameMatchStartsClean()
        {
            bool preference = MatchCutsceneDirector.EnabledPreference;
            MatchCutsceneDirector.EnabledPreference = false;
            MatchCutsceneDirector.ForcedAspect = 16f / 9f;
            try
            {
                yield return StartCutsceneMatch("DetroitNeighborhood", SoloRole.Survivor, 18894);
                var match = MatchStateNetwork.Instance;
                var director = MatchCutsceneDirector.Instance;
                Graphic Flash() => director.Hud.Canvas.transform.Find("Flash").GetComponent<Graphic>();

                // The guest's scene, past the blast at the gate.
                Assert.IsTrue(director.ReviewBegin(false));
                var gate = director.Script.sequence;
                float blast = FlintCinematicEvaluation.ShotStart(gate, director.Script.stepShots[2]) + .5f;
                for (float t = 0f; t < blast + .06f; t += 1f / 30f) { match.PhaseTimer.Value = 14f; director.ReviewAt(t, 1f / 30f); yield return null; }
                Assert.Greater(Flash().color.a, 0f, "the blast's white pop is there to go off again");
                director.ReviewEnd();
                yield return null;

                // Diddy's scene, over the same moment.
                Assert.IsTrue(director.ReviewBegin(true));
                for (float t = blast - .2f; t < blast + .2f; t += 1f / 30f)
                {
                    match.PhaseTimer.Value = 14f;
                    director.ReviewAt(t, 1f / 30f);
                    Assert.AreEqual(0f, Flash().color.a, 1e-3f, "no white pop at " + t.ToString("0.00") + " s");
                    yield return null;
                }
                director.ReviewEnd();
            }
            finally { MatchCutsceneDirector.ForcedAspect = null; SoloMatch.End(); MatchCutsceneDirector.EnabledPreference = preference; }
        }

        // The press has to land on what's on screen and nothing under it: READY, in a lobby, would cancel everyone's countdown.
        private static IEnumerator ASkipPressOnlySkips(Gamepad pad, MatchStateNetwork match, System.Func<bool> stillUp)
        {
            float timer = match.PhaseTimer.Value;
            Assert.IsTrue(stillUp(), "it's on screen");
            Assert.IsFalse(PlayerMenuUI.IsOpen, "nothing's open over it");
            var events = UnityEngine.EventSystems.EventSystem.current;
            Assert.IsNull(events != null ? events.currentSelectedGameObject : null, "no button underneath is waiting for the press");
            yield return PadFrames(pad, new GamepadState().WithButton(GamepadButton.South), 1);
            yield return PadFrames(pad, new GamepadState(), 2);
            Assert.IsFalse(stillUp(), "skipped");
            Assert.IsFalse(PlayerMenuUI.IsOpen, "it didn't hit PAUSE as well");
            Assert.AreEqual(MatchPhase.Countdown, match.Phase.Value, "the match isn't hurried");
            Assert.Greater(match.PhaseTimer.Value, timer - 1f);
        }

        [UnityTest, Timeout(360000)]
        public IEnumerator APressSkipsTheBriefingAndNothingUnderIt()
        {
            bool preference = MatchCutsceneDirector.EnabledPreference;
            MatchCutsceneDirector.EnabledPreference = false;
            Gamepad pad = null;
            try
            {
                yield return StartCutsceneMatch("DetroitNeighborhood", SoloRole.Survivor, 18893);
                pad = InputSystem.AddDevice<Gamepad>();
                pad.MakeCurrent();
                var hud = Object.FindFirstObjectByType<MatchBriefingHud>();
                yield return Until(() => hud.Showing, "the briefing never came up", 5);
                yield return new WaitForSecondsRealtime(1f);
                Assert.IsTrue(MatchBriefingHud.OnScreen);
                yield return ASkipPressOnlySkips(pad, MatchStateNetwork.Instance, () => hud.Showing);
                Assert.IsFalse(MatchBriefingHud.OnScreen);
            }
            finally { if (pad != null) InputSystem.RemoveDevice(pad); SoloMatch.End(); MatchCutsceneDirector.EnabledPreference = preference; }
        }

        // Every shot of every scene on one contact sheet, plus Flint's audit, written to Recordings/Cutscenes_2026-11-05/$CUTSCENE_LABEL.
        // CUTSCENE_MAPS picks scenes (comma separated); CUTSCENE_SIDES is "guest", "diddy" or both.
        [UnityTest, Explicit, Timeout(1500000)]
        public IEnumerator CutsceneReviewSheets()
        {
            string[] scenes = (System.Environment.GetEnvironmentVariable("CUTSCENE_MAPS") is { Length: > 0 } list ? list.Split(',') : CutsceneStages.All.Select(s => s.scene).ToArray());
            string sides = System.Environment.GetEnvironmentVariable("CUTSCENE_SIDES") ?? "both";
            var report = new StringBuilder();
            MatchCutsceneDirector.ForcedAspect = 16f / 9f;
            try
            {
                ushort port = 18870;
                foreach (string scene in scenes)
                {
                    yield return StartCutsceneMatch(scene, SoloRole.Survivor, port++);
                    var match = MatchStateNetwork.Instance;
                    var director = MatchCutsceneDirector.Instance;
                    Assert.IsNotNull(director, "the director is on the presenter");
                    if (director.Playing) { director.ReviewEnd(); yield return null; }
                    ScoutStage(CutsceneStages.For(scene), report);
                    if (sides != "diddy") yield return ReviewSide(director, match, scene, false, report, 3);
                    if (sides != "guest") yield return ReviewSide(director, match, scene, true, report, 3);
                    Directory.CreateDirectory(CutsceneFolder);
                    File.WriteAllText(Path.Combine(CutsceneFolder, "audit.md"), report.ToString());
                    SoloMatch.End();
                    SessionController.Instance.LeaveSessionAndReturnToMenu();
                    yield return Until(() => MatchStateNetwork.Instance == null || !MatchStateNetwork.Instance.IsSpawned, "left " + scene, 60);
                    yield return new WaitForSecondsRealtime(1f);
                }
            }
            finally { MatchCutsceneDirector.ForcedAspect = null; }
        }
    }
}
#endif
