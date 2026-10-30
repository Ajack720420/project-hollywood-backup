#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        // A guest running flat out is slipped on baby oil: the rig becomes a physics ragdoll that tumbles on the street, the
        // capsule never moves off its path, and the bodies are gone again after the get-up. Writes a frame strip for review.
        [UnityTest, Timeout(600000)]
        public IEnumerator ASlippedGuestFlopsAsAPhysicsRagdoll()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 4, 4242);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return UntilNeighborhoodLoaded();
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
            var all = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).ToList();
            var diddy = all.Single(c => c.Role.Value == PlayerRole.Hunter);
            diddy.GetComponent<HunterBotController>().enabled = false;
            var guest = all.First(c => c.Role.Value == PlayerRole.Survivor && c.IsBot.Value);
            var tactics = guest.GetComponent<SurvivorTactics>(); if (tactics) tactics.enabled = false;
            // On the long straight of the street, facing along it, away from Diddy.
            Vector3 at = new Vector3(0f, .1f, -3f);
            if (UnityEngine.AI.NavMesh.SamplePosition(at, out var hit, 3f, UnityEngine.AI.NavMesh.AllAreas)) at = hit.position;
            float yaw = ShowcaseSpots.OpenFacing(at);   // the clearest way to run
            guest.TeleportServer(at, yaw); diddy.TeleportServer(at + new Vector3(0, 0, -60f), 0f);
            yield return null; yield return null;
            var presentation = guest.GetComponent<SkeletalActionPresentation>();
            var ragdoll = presentation.Ragdoll; Assert.IsNotNull(ragdoll);
            Assert.AreEqual(0, ragdoll.Falls);

            var cam = new GameObject("RagdollCam").AddComponent<Camera>();
            cam.fieldOfView = 62; cam.clearFlags = CameraClearFlags.Skybox;
            var rt = new RenderTexture(640, 360, 24); cam.targetTexture = rt; cam.enabled = false;
            var grabber = cam.gameObject.AddComponent<FrameGrabberForRagdoll>(); grabber.cam = cam; grabber.rt = rt;
            var frames = new System.Collections.Generic.List<Texture2D>();

            // Fixed 30 fps game time (the machine's frame rate varies a lot): the network clock follows game time as in the recordings.
            Time.captureFramerate = 30;
            var clock = new ShowcaseClock(); Unity.Netcode.NetworkUpdateLoop.RegisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);
            // Run, then slip.
            for (int f = 0; f < 36; f++) { guest.SetBotInputServer(Vector2.up, yaw, true); yield return null; }
            Vector3 capsuleAtSlip = guest.transform.position;
            Assert.IsTrue(guest.TryKnockdownServer(MechanicsRules.SlipKnockdown), "the knockdown started");
            int frame = 0; int shots = 0; float nextShot = 0f; float g0 = Time.time;
            bool sawActive = false, sawBlend = false; int maxBodies = 0;
            while (Time.time - g0 < 8f && !(sawActive && !ragdoll.Active && !ragdoll.Blending))
            {
                frame++;
                guest.SetBotInputServer(Vector2.zero, yaw, false);
                yield return null;
                sawActive |= ragdoll.Active; sawBlend |= ragdoll.Blending; maxBodies = Mathf.Max(maxBodies, ragdoll.Bodies);
                float e = Time.time - g0;
                if (e >= nextShot && shots < 24)
                {
                    nextShot += .2f; shots++;
                    var pelvis = guest.survivorVisualRoot.GetComponentsInChildren<Transform>(true).First(x => x.name == "pelvis");
                    Vector3 look = pelvis.position;
                    Debug.Log($"[RagdollTest] t={e:F2} gameT={Time.time:F2} elapsed={guest.BodyActionElapsed:F2} pres={guest.PresentationTime:F2} active={ragdoll.Active} blending={ragdoll.Blending} bodies={ragdoll.Bodies} pelvis={pelvis.position:F2} capsule={guest.transform.position:F2} knocked={guest.IsKnockedDown} phys={Physics.simulationMode} rb0={(pelvis.GetComponent<Rigidbody>() ? pelvis.GetComponent<Rigidbody>().linearVelocity.ToString("F2") + (pelvis.GetComponent<Rigidbody>().isKinematic ? " kin" : " dyn") : "none")}");
                    var runDir = Quaternion.Euler(0, yaw, 0) * Vector3.forward; var side = Vector3.Cross(Vector3.up, runDir);
                    cam.transform.position = capsuleAtSlip + runDir * 3f + side * 4.2f + Vector3.up * 1.8f; cam.transform.LookAt(look);
                    grabber.requested = true; yield return Until(() => grabber.done, "frame");
                    grabber.done = false; frames.Add(grabber.result);
                }
            }
            // A strip of the frames for review.
            const int cols = 6; int rows = (frames.Count + cols - 1) / cols;
            var sheet = new Texture2D(cols * 640, rows * 360, TextureFormat.RGB24, false);
            for (int i = 0; i < frames.Count; i++) sheet.SetPixels((i % cols) * 640, (rows - 1 - i / cols) * 360, 640, 360, frames[i].GetPixels());
            Directory.CreateDirectory("Recordings/Ragdoll");
            File.WriteAllBytes("Recordings/Ragdoll/slip_strip.png", sheet.EncodeToPNG());
            Object.Destroy(cam.gameObject); Object.Destroy(rt);
            Unity.Netcode.NetworkUpdateLoop.UnregisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization); Time.captureFramerate = 0;
            Assert.IsTrue(sawActive, "the ragdoll took over the rig");
            Assert.IsTrue(sawBlend, "the pose blended back onto the get-up");
            Assert.AreEqual(11, maxBodies, "a body per limb segment");
            Assert.AreEqual(1, ragdoll.Falls);
            Assert.Greater(ragdoll.Travelled, .4f, "the body tumbled and slid");
            Assert.IsFalse(ragdoll.Active); Assert.AreEqual(0, ragdoll.Bodies, "the bodies are gone after the get-up");
            yield return null; Assert.AreEqual(0, guest.GetComponentsInChildren<Rigidbody>(true).Length, "no leftover rigidbodies on the character");

        }

        private sealed class FrameGrabberForRagdoll : MonoBehaviour
        {
            public Camera cam; public RenderTexture rt; public Texture2D result; public bool requested, done;
            private void LateUpdate()
            {
                if (!requested) return;
                requested = false; cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                RenderTexture.active = null; result = tex; done = true;
            }
        }
    }
}
#endif
