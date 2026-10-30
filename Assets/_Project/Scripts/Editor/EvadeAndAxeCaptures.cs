#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // Opt-in review strips of the evade and the axe on the real rigs in the real level, one frame every 1/15 s of game time:
    // a roll away from the camera (the body pivoting into it and back), Diddy's swing picking a guest off to the side, and
    // a guest's side evade going through his swing. Output: Recordings/EvadeAxe_2026-10-29/*.png
    public sealed partial class ControllerMenuPlayTests
    {
        const string EvadeAxeReport = "Recordings/EvadeAxe_2026-10-29";

        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator EvadeAndAxeReviewStrips()
        {
            yield return StartExpandedMatch(7959);
            var hunter = NetworkPlayerCharacter.LocalPlayer; var guest = BotSurvivor();
            hunter.IsBot.Value = true; hunter.GetComponent<HunterBotController>().enabled = false;
            var store = GameObject.Find(Expansion.ExpansionStore.RootName).transform;
            Vector3 open = OnFloor(store.TransformPoint(new Vector3(-9f, .05f, 7.2f)));
            float yaw = store.eulerAngles.y;
            Quaternion facing = Quaternion.Euler(0, yaw, 0);
            Vector3 W(float x, float z) => open + facing * new Vector3(x, 0, z);

            Time.captureFramerate = 30;
            var clock = new ShowcaseClock(); Unity.Netcode.NetworkUpdateLoop.RegisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);
            var cam = new GameObject("Evade review camera").AddComponent<Camera>(); cam.fieldOfView = 50; cam.nearClipPlane = .05f;
            cam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>().renderPostProcessing = true;
            var rt = new RenderTexture(480, 270, 24) { antiAliasing = 4 }; cam.targetTexture = rt; cam.enabled = false;
            var grabber = cam.gameObject.AddComponent<EvadeFrameGrabber>(); grabber.cam = cam; grabber.rt = rt;
            var key = new GameObject("Review key").AddComponent<Light>(); key.type = LightType.Point; key.range = 14; key.intensity = 9; key.color = new Color(1, .93f, .85f);
            try
            {
                IEnumerator Strip(string name, int frames, Vector3 eye, Vector3 look)
                {
                    cam.transform.position = eye; cam.transform.LookAt(look); key.transform.position = eye + Vector3.up * 1.5f;
                    var shots = new List<Texture2D>();
                    for (int i = 0; i < frames; i++)
                    {
                        grabber.requested = true;
                        yield return Until(() => grabber.done, "frame"); grabber.done = false; shots.Add(grabber.result);
                        yield return null;   // every other frame: 1/15 s apart
                    }
                    const int cols = 6; int rows = (shots.Count + cols - 1) / cols;
                    var sheet = new Texture2D(cols * 480, rows * 270, TextureFormat.RGB24, false);
                    for (int i = 0; i < shots.Count; i++) sheet.SetPixels((i % cols) * 480, (rows - 1 - i / cols) * 270, 480, 270, shots[i].GetPixels());
                    Directory.CreateDirectory(EvadeAxeReport);
                    File.WriteAllBytes($"{EvadeAxeReport}/{name}.png", sheet.EncodeToPNG());
                    foreach (var shot in shots) Object.Destroy(shot);
                    Object.Destroy(sheet);
                }
                IEnumerator Stage(Vector3 hunterAt, Vector3 guestAt, float guestYaw)
                {
                    yield return Until(() => !hunter.ActionBusy && !guest.IsDodging && !guest.IsKnockedDown && !guest.IsLaunchProtected, "The last action did not finish", 12);
                    hunter.TeleportServer(hunterAt, yaw); guest.TeleportServer(guestAt, guestYaw);
                    hunter.SetBotInputServer(Vector2.zero, yaw, false); guest.SetBotInputServer(Vector2.zero, guestYaw, false);
                    guest.Health.Value = 100; Physics.SyncTransforms();
                    yield return Until(() => guest.StaminaPercent.Value >= 99, "Stamina did not refill", 12);
                    yield return Frames(6);
                }

                // A roll away from the camera: the body pivots round into it, rolls, and turns back to face the camera.
                yield return Stage(W(9f, 0f), W(0f, 0f), yaw);
                guest.PerformDodgeServer(new Vector2(0, -1), yaw);
                yield return Strip("roll_back", 18, W(4.2f, -.6f) + Vector3.up * 1.5f, W(0f, -1.9f) + Vector3.up * .7f);

                // A stick to the right: the side evade, then the stick held, running out of its recovery.
                yield return Stage(W(9f, 0f), W(0f, 0f), yaw);
                guest.SetBotInputServer(new Vector2(1, 0), yaw, false);
                guest.PerformDodgeServer(new Vector2(1, 0), yaw);
                yield return Strip("side_evade_into_run", 12, W(1.2f, -4.2f) + Vector3.up * 1.6f, W(1.4f, 0f) + Vector3.up * .9f);
                guest.SetBotInputServer(Vector2.zero, yaw, false);

                // Diddy's swing at a guest 40 degrees off to his right: he squares up to them and lunges onto them.
                yield return Stage(W(0f, 0f), W(0f, 0f) + Quaternion.Euler(0, yaw + 40f, 0) * Vector3.forward * 2.8f, yaw + 180f);
                hunter.PerformPrimaryAttackServer();
                yield return Strip("axe_swing_target_off_centre", 12, W(-1.6f, -2.6f) + Vector3.up * 2f, W(.9f, 1.4f) + Vector3.up * 1f);

                // A guest's side evade started into his swing: the blade passes through.
                yield return Stage(W(0f, 0f), W(0f, 1.6f), yaw + 180f);
                hunter.PerformPrimaryAttackServer();
                yield return Until(() => hunter.ActionElapsed >= .12f, "wind-up", 2);
                guest.PerformDodgeServer(DodgeDirection.Left);
                yield return Strip("dodge_through_the_swing", 12, W(4.4f, .8f) + Vector3.up * 1.6f, W(0f, .8f) + Vector3.up * 1f);
                Assert.IsTrue(guest.HasEvadedSwing(hunter), "the review's dodge went through the swing");
            }
            finally
            {
                Unity.Netcode.NetworkUpdateLoop.UnregisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization); Time.captureFramerate = 0;
                Object.Destroy(cam.gameObject); Object.Destroy(key.gameObject); rt.Release();
            }
        }

        // Renders after every presenter has posed the bodies this frame.
        [DefaultExecutionOrder(1000)]
        private sealed class EvadeFrameGrabber : MonoBehaviour
        {
            public Camera cam; public RenderTexture rt; public Texture2D result; public bool requested, done;
            private void LateUpdate()
            {
                if (!requested) return;
                requested = false; cam.Render();
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                RenderTexture.active = prev; result = tex; done = true;
            }
        }
    }
}
#endif
