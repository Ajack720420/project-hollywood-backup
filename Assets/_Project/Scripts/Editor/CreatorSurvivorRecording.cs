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
    // A third-person clip of a survivor played by a Slop Creator character: a solo match on the neighbourhood map, the local
    // player walks, stands and jogs down a street, a follow camera films from behind, frames go straight to ffmpeg.
    // CS_RECIPE names a preset (default "kiara"). Output: Recordings/CreatorSurvivor/take.mp4 in the Hollywood project.
    public sealed partial class ControllerMenuPlayTests
    {
        const int CsW = 1280, CsH = 720, CsFps = 30;

        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator RecordCreatorSurvivor()
        {
            string id = Environment.GetEnvironmentVariable("CS_RECIPE") ?? "kiara";
            var recipe = SlopCharacters.Preset(id);
            Assert.IsNotNull(recipe, "preset " + id);
            string outFile = Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/CreatorSurvivor/take.mp4"));
            string path = SlopCharacters.PlayerCharacterPath;
            string before = File.Exists(path) ? File.ReadAllText(path) : null;
            SlopCharacters.SetPlayerCharacter(recipe);
            try
            {
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 3, 18797);
                yield return Until(() => start.IsCompleted, "Solo host did not start");
                Assert.IsTrue(start.Result.success, start.Result.errorMessage);
                yield return UntilNeighborhoodLoaded();

                var match = MatchStateNetwork.Instance;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
                var me = NetworkPlayerCharacter.LocalPlayer;
                yield return Until(() => me.CreatorSurvivorShown && me.CreatorSurvivorShown.Retargeting, "the creator character was not drawn", 30);

                // Keep the hunter out of the shot: his brain off, the rest of the cast left to their own spots.
                foreach (var c in Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    if (c.IsSpawned && c.Role.Value == PlayerRole.Hunter && c.GetComponent<HunterBotController>()) c.GetComponent<HunterBotController>().enabled = false;

                Vector3 pos = ShowcaseSpots.Floor(new Vector3(-15f, .3f, 109f));
                float yaw = ShowcaseSpots.OpenFacing(pos);
                Vector3 fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                me.TeleportServer(pos, yaw);
                yield return null; yield return null; Physics.SyncTransforms();

                var main = Camera.main; Assert.IsNotNull(main);
                var camGo = new GameObject("CreatorSurvivorCamera"); var cam = camGo.AddComponent<Camera>(); cam.CopyFrom(main); cam.enabled = false;
                var mainData = main.GetUniversalAdditionalCameraData(); var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true; data.volumeLayerMask = mainData.volumeLayerMask; data.volumeTrigger = camGo.transform; data.renderShadows = true;
                var target = new RenderTexture(CsW, CsH, 24) { antiAliasing = 4 }; cam.targetTexture = target;
                var pixels = new Texture2D(CsW, CsH, TextureFormat.RGB24, false);
                var encoder = new ShowcaseEncoder(outFile, CsW, CsH, CsFps);

                // (seconds, metres per second): a walk, a stand, a jog and a stop, all down the street
                var plan = new[] { (3f, 1.75f), (2f, 0f), (3f, 2.7f), (1.5f, 0f) };
                int frames = 0;
                foreach (var (seconds, speed) in plan)
                {
                    int count = Mathf.RoundToInt(seconds * CsFps);
                    for (int f = 0; f < count; f++)
                    {
                        float dt = 1f / CsFps;
                        pos += fwd * speed * dt;
                        me.TeleportServer(pos, yaw);
                        Physics.SyncTransforms();
                        cam.transform.position = pos - fwd * 2.5f + Vector3.up * 1.45f;
                        cam.transform.LookAt(pos + fwd * .4f + Vector3.up * 1.0f);
                        yield return null;
                        cam.Render();
                        frames++;
                        if (frames <= 12) continue;   // (the first frames are black while the scene warms up)
                        RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0, 0, CsW, CsH), 0, 0);
                        RenderTexture.active = null;
                        encoder.Write(pixels.GetRawTextureData());
                    }
                }
                encoder.Dispose();
                cam.targetTexture = null; target.Release(); Object.DestroyImmediate(target); Object.DestroyImmediate(pixels); Object.Destroy(camGo);
                Debug.Log($"[CreatorSurvivorRecording] '{recipe.displayName}' played the survivor for {frames} frames: {outFile}");
                Assert.IsTrue(File.Exists(outFile), "the clip was written");
            }
            finally
            {
                if (before != null) File.WriteAllText(path, before); else if (File.Exists(path)) File.Delete(path);
            }
        }
    }
}
#endif
