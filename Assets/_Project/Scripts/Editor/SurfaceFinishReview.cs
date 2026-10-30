#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // Review shots (opt in) of house interiors, a house front and the Wal-Debt back of house, rendered in a running solo
    // match with the game's own night lighting, at 1280x720, no HUD. SURFACE_REVIEW_PHASE names the folder
    // (Recordings/SurfaceFinish_2026-10-24/<phase>), so before and after line up.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator SurfaceFinishReviewShots()
        {
            string phase = System.Environment.GetEnvironmentVariable("SURFACE_REVIEW_PHASE") ?? "before";
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/SurfaceFinish_2026-10-24", phase));
            Directory.CreateDirectory(folder);
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 3, 18793);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Solo scene did not load", 180);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 150);
            foreach (var c in Object.FindObjectsByType<NetworkPlayerCharacter>())
            {
                if (c.Role.Value == PlayerRole.Hunter) { var brain = c.GetComponent<HunterBotController>(); if (brain) brain.enabled = false; }
                // Everyone out of the way: no one standing in the rooms.
                c.TeleportServer(FloorAt(new Vector3(60f + c.OwnerClientId, 0f, 60f)), 0f);
            }
            yield return GameSeconds(1f);

            var homes = GameObject.Find("07 Furnished households and daily life").transform.Cast<Transform>().Where(t => t.name.StartsWith("Home ")).ToArray();
            var home = homes[4];
            yield return Frame(folder, "house05_living_kitchen", home.TransformPoint(new Vector3(4.2f, 1.7f, 1f)), home.TransformPoint(new Vector3(1.6f, 1f, 4.4f)), 70f);
            yield return Frame(folder, "house05_bedroom", home.TransformPoint(new Vector3(4.7f, 1.65f, 6.3f)), home.TransformPoint(new Vector3(6.8f, .8f, 8.6f)), 65f);
            yield return Frame(folder, "house05_hall", home.TransformPoint(new Vector3(7.6f, 1.6f, 1.2f)), home.TransformPoint(new Vector3(3f, 1.1f, 7.5f)), 65f);
            // The front from the walk up the path (the flicker along the floor line and under the eaves).
            yield return Frame(folder, "house05_front", home.TransformPoint(new Vector3(4.5f, 1.7f, -9f)), home.TransformPoint(new Vector3(4.5f, 1.6f, 0f)), 50f);
            yield return Frame(folder, "house05_front_close", home.TransformPoint(new Vector3(2.5f, 1.4f, -4.5f)), home.TransformPoint(new Vector3(2f, 1f, 0f)), 45f);
            // Wal-Debt back of house (the corner Malik runs through at 0:39), and the sales floor.
            yield return Frame(folder, "waldebt_back_a", new Vector3(86.5f, 1.6f, -37.5f), new Vector3(82f, 1.1f, -44f), 70f);
            yield return Frame(folder, "waldebt_back_b", new Vector3(79f, 1.6f, -40.5f), new Vector3(88f, 1.2f, -42f), 70f);
            yield return Frame(folder, "waldebt_sales", new Vector3(72f, 1.7f, -28f), new Vector3(80f, 1.1f, -36f), 70f);
            for (int i = 0; i < homes.Length; i++)
                if (i != 4) yield return Frame(folder, $"house{i + 1:00}_living", homes[i].TransformPoint(new Vector3(4.2f, 1.7f, 1f)), homes[i].TransformPoint(new Vector3(1.6f, 1f, 4.4f)), 70f);
            // Every house from the street, at an angle that shows the front, a gable and the porch.
            for (int i = 0; i < homes.Length; i++)
                yield return Frame(folder, $"house{i + 1:00}_outside", homes[i].TransformPoint(new Vector3(-3f, 2.2f, -10f)), homes[i].TransformPoint(new Vector3(4.5f, 2.6f, 2f)), 55f);
            // Flicker probe: each front from the street, four frames with the camera nudged by millimetres. Real edges barely move;
            // z-fighting faces swap material. Pixels that change a lot are counted and mapped.
            var report = new System.Text.StringBuilder();
            for (int i = 0; i < homes.Length; i++)
            {
                var at = homes[i].TransformPoint(new Vector3(4.5f, 1.7f, -9f)); var look = homes[i].TransformPoint(new Vector3(4.5f, 1.8f, 0f));
                yield return Flicker(folder, $"house{i + 1:00}", at, look, 50f, report);
            }
            File.WriteAllText(Path.Combine(folder, "flicker.txt"), report.ToString());
            Debug.Log("[SurfaceReview] shots in " + folder + System.Environment.NewLine + report);
        }

        static IEnumerator Flicker(string folder, string name, Vector3 at, Vector3 lookAt, float fov, System.Text.StringBuilder report)
        {
            var main = Camera.main;
            var go = new GameObject("Flicker probe camera"); var cam = go.AddComponent<Camera>();
            cam.CopyFrom(main); cam.enabled = false; cam.fieldOfView = fov; cam.nearClipPlane = .05f; cam.allowMSAA = false;
            var data = cam.GetUniversalAdditionalCameraData(); data.renderPostProcessing = false; data.antialiasing = AntialiasingMode.None;
            var night = NightLightingDirector.Instance; if (night) night.viewOverride = go.transform;
            go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(lookAt - at));
            yield return GameSeconds(1f);
            const int w = 960, h = 540;
            var rt = new RenderTexture(w, h, 24); cam.targetTexture = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            Color32[] Grab(Vector3 nudge)
            {
                go.transform.position = at + nudge; cam.Render();
                RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply(); RenderTexture.active = null;
                return tex.GetPixels32();
            }
            var baseFrame = Grab(Vector3.zero);
            var worst = new int[w * h];
            foreach (var nudge in new[] { new Vector3(.003f, 0, 0), new Vector3(0, .003f, 0), new Vector3(0, 0, .004f), new Vector3(-.002f, .002f, 0) })
            {
                var f = Grab(nudge);
                for (int i = 0; i < f.Length; i++)
                {
                    int d = Mathf.Max(Mathf.Abs(f[i].r - baseFrame[i].r), Mathf.Max(Mathf.Abs(f[i].g - baseFrame[i].g), Mathf.Abs(f[i].b - baseFrame[i].b)));
                    if (d > worst[i]) worst[i] = d;
                }
            }
            int flips = 0; var heat = new Color32[w * h];
            for (int i = 0; i < worst.Length; i++)
            {
                bool flip = worst[i] > 40; if (flip) flips++;
                byte g = (byte)(baseFrame[i].g / 3);
                heat[i] = flip ? new Color32(255, 40, 40, 255) : new Color32(g, g, g, 255);
            }
            tex.SetPixels32(heat); tex.Apply();
            File.WriteAllBytes(Path.Combine(folder, name + "_flicker.png"), tex.EncodeToPNG());
            report.AppendLine($"{name}: {flips} pixels ({100f * flips / (w * h):F2}%) change by more than 40/255 when the camera moves 2-4 mm");
            if (night) night.viewOverride = null;
            Object.Destroy(tex); rt.Release(); Object.Destroy(rt); Object.Destroy(go);
        }

        // One frame from a stand-in for the game camera (same lens, post-processing, the night lighting following it).
        static IEnumerator Frame(string folder, string name, Vector3 at, Vector3 lookAt, float fov)
        {
            var main = Camera.main; Assert.IsNotNull(main, "no game camera");
            var go = new GameObject("Surface review camera"); var cam = go.AddComponent<Camera>();
            cam.CopyFrom(main); cam.enabled = false; cam.fieldOfView = fov; cam.nearClipPlane = .05f;
            var data = cam.GetUniversalAdditionalCameraData(); data.renderPostProcessing = true; data.volumeLayerMask = main.GetUniversalAdditionalCameraData().volumeLayerMask; data.volumeTrigger = go.transform;
            go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(lookAt - at));
            var night = NightLightingDirector.Instance; if (night) night.viewOverride = go.transform;
            AmbientNpc.ViewOverride = go.transform;
            yield return GameSeconds(1.3f);   // the indoor/outdoor ambient eases over
            var rt = new RenderTexture(1280, 720, 24) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render();
            var previous = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG());
            if (night) night.viewOverride = null; AmbientNpc.ViewOverride = null;
            Object.Destroy(tex); rt.Release(); Object.Destroy(rt); Object.Destroy(go);
        }
    }
}
#endif
