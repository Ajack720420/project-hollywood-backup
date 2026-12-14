#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using SlopCreator.Characters;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // A whole solo match on the neighbourhood map with a Slop Creator character as the survivor. The game's own survivor AI plays
    // the character (so the match runs to its end), a follow camera films it from behind, frames go straight to ffmpeg at a fixed
    // 30 fps of GAME time (Time.captureFramerate + the showcase's Netcode clock fix), so the clip runs at the real speed of the game
    // however slowly the batch renders. When the character is out, the camera spectates the remaining guests.
    // Env: CS_RECIPE (preset id, default imani_bagley), CS_SECONDS (cap in game seconds, default 900), CS_DIFFICULTY (default Easy), CS_SEED, CS_OUT (mp4).
    // Progress goes to Recordings/CreatorSurvivor/match_progress.txt.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Explicit, Timeout(10800000)]
        public IEnumerator RecordCreatorSurvivorMatch()
        {
            const int W = 1280, H = 720, Fps = 30;
            string id = Environment.GetEnvironmentVariable("CS_RECIPE") ?? "imani_bagley";
            float capSeconds = float.TryParse(Environment.GetEnvironmentVariable("CS_SECONDS"), out var cs) ? cs : 900f;
            var difficulty = Enum.TryParse<SoloDifficulty>(Environment.GetEnvironmentVariable("CS_DIFFICULTY"), true, out var d) ? d : SoloDifficulty.Easy;   // (Easy by default: a character that lasts is the point of the clip)
            ushort seed = ushort.TryParse(Environment.GetEnvironmentVariable("CS_SEED"), out var sd) ? sd : (ushort)18797;
            var recipe = SlopCharacters.Preset(id);
            Assert.IsNotNull(recipe, "preset " + id);
            string outFile = Path.GetFullPath(Environment.GetEnvironmentVariable("CS_OUT") ?? Path.Combine(Application.dataPath, "../Recordings/CreatorSurvivor/match.mp4"));
            string progress = Path.Combine(Path.GetDirectoryName(outFile), "match_progress.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(outFile));
            File.WriteAllText(progress, "start " + DateTime.Now.ToString("T") + "\n");
            string path = SlopCharacters.PlayerCharacterPath;
            string before = File.Exists(path) ? File.ReadAllText(path) : null;
            SlopCharacters.SetPlayerCharacter(recipe);
            ShowcaseEncoder encoder = null; RenderTexture target = null; Texture2D pixels = null; GameObject camGo = null;
            UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset pipeline = null; int msaaBefore = 1; float renderScaleBefore = 1f;
            try
            {
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, difficulty, 3, seed);
                yield return Until(() => start.IsCompleted, "Solo host did not start");
                Assert.IsTrue(start.Result.success, start.Result.errorMessage);
                yield return UntilNeighborhoodLoaded();
                var match = MatchStateNetwork.Instance;
                var me = NetworkPlayerCharacter.LocalPlayer;
                yield return Until(() => me.CreatorSurvivorShown && me.CreatorSurvivorShown.Retargeting, "the creator character was not drawn", 60);
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
                // The character keeps its look when the game's AI takes over (the shared look stays on the player).
                me.IsBot.Value = true;
                if (!me.GetComponent<SurvivorTactics>()) me.gameObject.AddComponent<SurvivorBotController>();
                yield return null; yield return null;
                Assert.IsNotNull(me.CreatorSurvivorShown, "still wearing the creator character after the AI took over");

                // The game's Medium preset (what a player gets by default), the world drawn at full 720p. Anti-aliasing: the game's own is
                // TAA on the MAIN camera (its MSAA is off then), which this capture camera doesn't have: the first clips had none at all.
                // So 4x MSAA on the pipeline (put back afterwards) plus SMAA on this camera; hair cards and shells need the MSAA too
                // (alpha to coverage), or their edges dither.
                RuntimePlayerSettings.Data.SetPreset(PlayerSettingsData.MediumPreset);
                RuntimePlayerSettings.Data.renderScale = 1f;
                RuntimePlayerSettings.Apply();
                pipeline = UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset;
                if (pipeline) { msaaBefore = pipeline.msaaSampleCount; renderScaleBefore = pipeline.renderScale; pipeline.msaaSampleCount = 4; pipeline.renderScale = 1f; }
                var main = Camera.main; Assert.IsNotNull(main);
                camGo = new GameObject("MatchCamera"); var cam = camGo.AddComponent<Camera>(); cam.CopyFrom(main); cam.enabled = false;
                cam.nearClipPlane = .05f; cam.fieldOfView = 55f; cam.allowMSAA = true;
                var mainData = main.GetUniversalAdditionalCameraData(); var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true; data.volumeLayerMask = mainData.volumeLayerMask; data.volumeTrigger = camGo.transform; data.renderShadows = true;
                data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; data.antialiasingQuality = AntialiasingQuality.High;
                target = new RenderTexture(W, H, 24) { antiAliasing = 4 }; cam.targetTexture = target;
                pixels = new Texture2D(W, H, TextureFormat.RGB24, false);
                encoder = new ShowcaseEncoder(outFile, W, H, Fps, 17);   // (crf 17: sharp; about 1.5 MB a second at 720p)

                Time.captureFramerate = Fps;
                Assert.IsTrue(ShowcaseClock.Available, "Netcode's time field moved: the clock fix needs updating");
                var clock = new ShowcaseClock(); Unity.Netcode.NetworkUpdateLoop.RegisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);

                int frame = 0; float yaw = me.transform.eulerAngles.y, yawVel = 0f, camDist = 3f;
                float footErrSum = 0f, footErrMax = 0f, dropSum = 0f; int footFrames = 0;
                NetworkPlayerCharacter focus = me; float deadSince = -1f; string endedBy = "cap";
                var hits = new RaycastHit[12];
                var overlaps = new Collider[8];
                float pitch = 10f, pitchVel = 0f;
                string reason = "";
                while (frame / (float)Fps < capSeconds)
                {
                    yield return null;
                    Time.timeScale = 1f;
                    if (match.Phase.Value != MatchPhase.Playing) { endedBy = "match phase " + match.Phase.Value; break; }
                    float dt = 1f / Fps, now = frame / (float)Fps;

                    // who to film: the character; once it is out for 4 s, whoever is left
                    bool alive = me && me.IsSpawned && me.IsAlive.Value;
                    if (alive) { deadSince = -1f; focus = me; }
                    else
                    {
                        if (deadSince < 0f) { deadSince = now; File.AppendAllText(progress, $"{now:0}s: the character is out\n"); }
                        if (now - deadSince > 4f && (!focus || focus == me || !focus.IsAlive.Value))
                            foreach (var c in Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsInactive.Exclude))
                                if (c != me && c.IsSpawned && c.Role.Value == PlayerRole.Survivor && c.IsAlive.Value) { focus = c; break; }
                    }
                    if (!focus) focus = me;
                    var ft = focus.transform;
                    if (focus == me && me.CreatorSurvivorShown)
                    {
                        var shownNow = me.CreatorSurvivorShown;
                        footErrSum += shownNow.FootErrorBeforeIK; footErrMax = Mathf.Max(footErrMax, shownNow.FootErrorBeforeIK); dropSum += shownNow.HipsDrop; footFrames++;
                    }
                    // Over-the-shoulder follow camera. Only its yaw is smoothed; where it stands comes from the yaw every frame, pulled in at
                    // once by any wall between the shoulder and the camera (the old camera eased its POSITION, so it lagged through walls and
                    // filmed the character from inside them, as if running through things), and eased back out slowly.
                    // the shoulder pivot sits 30 cm to the right, but never inside a wall the character runs along
                    Vector3 head = ft.position + Vector3.up * 1.4f, side = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
                    float sideClear = .3f;
                    int ns = Physics.SphereCastNonAlloc(head, .2f, side, hits, .3f, ~0, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < ns; i++)
                        if (!hits[i].collider.transform.IsChildOf(ft) && !hits[i].collider.GetComponentInParent<NetworkPlayerCharacter>()) sideClear = Mathf.Min(sideClear, Mathf.Max(0f, hits[i].distance - .05f));
                    Vector3 pivot = head + side * sideClear;
                    yaw = Mathf.SmoothDampAngle(yaw, ft.eulerAngles.y, ref yawVel, .4f, 360f, dt);
                    const float wantDist = 3.1f;
                    float Clear(Vector3 toward)
                    {
                        float room = wantDist;
                        int n = Physics.SphereCastNonAlloc(pivot, .25f, toward, hits, wantDist, ~0, QueryTriggerInteraction.Ignore);
                        for (int i = 0; i < n; i++)
                        {
                            var col = hits[i].collider;
                            if (col.transform.IsChildOf(ft) || col.GetComponentInParent<NetworkPlayerCharacter>()) continue;
                            room = Mathf.Min(room, Mathf.Max(.35f, hits[i].distance - .05f));
                        }
                        return room;
                    }
                    // in a hiding spot (IsHidden) or the head inside something: hold the last shot, looking at the spot (2026-11-30: 12 s of
                    // the inside of a store shelf). Tight spaces: crane up over the character (pitch 10 -> 35 -> 60 degrees, the lowest with
                    // 1.6 m of room, else the roomiest), eased, instead of a shoulder filling the frame.
                    bool hidden = focus.IsHidden.Value;
                    int inside = Physics.OverlapSphereNonAlloc(head, .12f, overlaps, ~0, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < inside && !hidden; i++)
                        if (!overlaps[i].transform.IsChildOf(ft) && !overlaps[i].GetComponentInParent<NetworkPlayerCharacter>()) hidden = true;
                    Vector3 camPos;
                    if (hidden && frame > 0)
                    {
                        camPos = cam.transform.position;
                        cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, Quaternion.LookRotation((ft.position + Vector3.up * 1f - camPos).normalized), 4f * dt);
                    }
                    else
                    {
                        float want = 10f, roomiest = -1f;
                        foreach (var p in new[] { 10f, 35f, 60f })
                        {
                            float c = Clear(Quaternion.Euler(p, yaw, 0f) * Vector3.back);
                            if (c > roomiest + .3f) { roomiest = c; want = p; }
                            if (c >= 1.6f) { want = p; break; }
                        }
                        pitch = Mathf.SmoothDamp(pitch, want, ref pitchVel, .5f, 90f, dt);
                        var dir = Quaternion.Euler(pitch, yaw, 0f) * Vector3.back;
                        float clear = Clear(dir);
                        camDist = clear < camDist ? clear : Mathf.MoveTowards(camDist, clear, 1.5f * dt);
                        camPos = pivot + dir * camDist;
                        cam.transform.position = camPos;
                        cam.transform.rotation = Quaternion.LookRotation((pivot - Vector3.up * .15f - camPos).normalized);
                    }
                    cam.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                    RenderTexture.active = null;
                    encoder.Write(pixels.GetRawTextureData());
                    frame++;
                    if (frame % 300 == 0)
                    {
                        double free = new DriveInfo(Path.GetPathRoot(outFile)).AvailableFreeSpace / 1073741824.0;
                        File.AppendAllText(progress, $"{frame / (float)Fps:0}s frame {frame} phase {match.Phase.Value} alive {alive} focus {focus.name} free {free:0.0} GB {DateTime.Now:T}" +
                            (footFrames > 0 ? $" | feet before IK: mean {100f * footErrSum / footFrames:0.0} cm, max {100f * footErrMax:0.0} cm, hips lowered {100f * dropSum / footFrames:0.0} cm" : "") + "\n");
                        if (free < .7) { reason = "disk"; endedBy = "disk space"; break; }
                    }
                }
                encoder.Dispose(); encoder = null;
                Time.captureFramerate = 0;
                string summary = $"[CreatorSurvivorMatchRecording] '{recipe.displayName}': {frame / (float)Fps:0} s of game time, ended by {endedBy}{reason}, character alive {me && me.IsAlive.Value}: {outFile}";
                File.AppendAllText(progress, summary + "\n");
                Debug.Log(summary);
                Assert.IsTrue(File.Exists(outFile), "the clip was written");
            }
            finally
            {
                Time.captureFramerate = 0;
                if (pipeline) { pipeline.msaaSampleCount = msaaBefore; pipeline.renderScale = renderScaleBefore; }   // (a play-mode change to the asset is saved)
                encoder?.Dispose();
                if (target) { target.Release(); Object.DestroyImmediate(target); }
                if (pixels) Object.DestroyImmediate(pixels);
                if (camGo) Object.Destroy(camGo);
                if (before != null) File.WriteAllText(path, before); else if (File.Exists(path)) File.Delete(path);
            }
        }
    }
}
#endif
