#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Config;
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
        // Diddy's axe leaves a guest standing: they are thrown across the street (the capsule really flies, on the host), flop as a
        // ragdoll, can't be hit again until they land, and get up; a stun on Diddy throws him back as a ragdoll too. Writes a strip.
        [UnityTest, Timeout(900000)]
        public IEnumerator AnAxeHitLaunchesAGuestAndAStunFlopsDiddy()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 4, 4243);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Neighborhood did not load", 900);   // a PC short of memory loads slowly
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
            var all = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).ToList();
            var diddy = all.Single(c => c.Role.Value == PlayerRole.Hunter);
            diddy.GetComponent<HunterBotController>().enabled = false;
            var guests = all.Where(c => c.Role.Value == PlayerRole.Survivor).ToList();
            foreach (var g in guests) { var t = g.GetComponent<SurvivorTactics>(); if (t) t.enabled = false; }
            var guest = guests.First(c => c.IsBot.Value);
            Vector3 at = new Vector3(0f, .1f, -3f);
            if (UnityEngine.AI.NavMesh.SamplePosition(at, out var hit, 3f, UnityEngine.AI.NavMesh.AllAreas)) at = hit.position;
            float yaw = ShowcaseSpots.OpenFacing(at);
            var dir = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            guest.TeleportServer(at, yaw); diddy.TeleportServer(at - dir * 1.4f, yaw);
            foreach (var g in guests.Where(g => g != guest)) g.TeleportServer(at + new Vector3(0, 0, 80f), 0f);
            yield return null; yield return null; yield return null;
            var ragdoll = guest.GetComponent<SkeletalActionPresentation>().Ragdoll;
            Time.captureFramerate = 30;
            var clock = new ShowcaseClock(); Unity.Netcode.NetworkUpdateLoop.RegisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);

            var cam = new GameObject("RagdollCam").AddComponent<Camera>(); cam.fieldOfView = 62; cam.clearFlags = CameraClearFlags.Skybox;
            var rt = new RenderTexture(640, 360, 24); cam.targetTexture = rt; cam.enabled = false;
            var grabber = cam.gameObject.AddComponent<FrameGrabberForRagdoll>(); grabber.cam = cam; grabber.rt = rt;
            var frames = new System.Collections.Generic.List<Texture2D>();
            Vector3 origin = guest.transform.position; int healthBefore = guest.Health.Value;

            // The hit: damage, then the throw (as the host's melee does it).
            guest.TakeAxeHitServer(GameConfig.Instance.hunterMeleeDamage, diddy.OwnerClientId, dir);
            Assert.Less(guest.Health.Value, healthBefore, "the hit still hurts");
            Assert.IsTrue(guest.IsKnockedDown, "the hit launched them");
            Assert.AreEqual(MechanicsRules.LaunchKnockdown, guest.BodyAction.Value.variant);
            Assert.IsTrue(guest.IsLaunchProtected, "they can't be hit in the air");
            float flown = 0f, g0 = Time.time, nextShot = 0f; int shots = 0, healthAfterHit = guest.Health.Value;
            bool sawProtectedEnd = false, sawActive = false;
            while (Time.time - g0 < 6f && !(sawActive && !ragdoll.Active && !ragdoll.Blending))
            {
                yield return null;
                sawActive |= ragdoll.Active;
                flown = Mathf.Max(flown, Vector3.Distance(new Vector3(origin.x, 0, origin.z), new Vector3(guest.transform.position.x, 0, guest.transform.position.z)));
                sawProtectedEnd |= guest.IsKnockedDown && !guest.IsLaunchProtected;   // must never happen: shielded through the get-up
                if (Time.time - g0 >= nextShot && shots < 24)
                {
                    nextShot += .2f; shots++;
                    var pelvis = guest.survivorVisualRoot.GetComponentsInChildren<Transform>(true).First(x => x.name == "pelvis");
                    var side = Vector3.Cross(Vector3.up, dir);
                    cam.transform.position = origin + dir * 5f + side * 7f + Vector3.up * 2.4f; cam.transform.LookAt(origin + dir * 4.5f + Vector3.up * .8f);
                    Debug.Log($"[LaunchTest] t={Time.time - g0:F2} capsule={guest.transform.position:F2} pelvis={pelvis.position:F2} active={ragdoll.Active} kind={ragdoll.Current} fromCapsule={ragdoll.MaxFromCapsule:F2} protectedNow={guest.IsLaunchProtected}");
                    grabber.requested = true; yield return Until(() => grabber.done, "frame"); grabber.done = false; frames.Add(grabber.result);
                }
            }
            Vector3 landed = guest.transform.position;
            const int cols = 6; int rows = (frames.Count + cols - 1) / cols;
            var sheet = new Texture2D(cols * 640, rows * 360, TextureFormat.RGB24, false);
            for (int i = 0; i < frames.Count; i++) sheet.SetPixels((i % cols) * 640, (rows - 1 - i / cols) * 360, 640, 360, frames[i].GetPixels());
            System.IO.Directory.CreateDirectory("Recordings/Ragdoll");
            System.IO.File.WriteAllBytes("Recordings/Ragdoll/launch_strip.png", sheet.EncodeToPNG());
            Assert.AreEqual(healthAfterHit, guest.Health.Value, "no further damage while thrown");
            Assert.IsTrue(sawActive, "the ragdoll took over");
            Assert.AreEqual(BodyRagdoll.Kind.Launch, ragdoll.LastKind);
            Assert.Greater(flown, 4f, "the capsule flew a long way");
            Assert.IsFalse(sawProtectedEnd, "shielded for the whole throw and get-up");
            Assert.Less(ragdoll.MaxFromCapsule, 3.5f, "the body stays near the capsule");
            yield return Until(() => !guest.IsKnockedDown, "they get up", 10);
            Assert.IsTrue(guest.IsLaunchProtected, "still out of the axe's reach just after getting up");
            float shield0 = Time.time; while (Time.time - shield0 < MechanicsRules.LaunchGrace + .2f) yield return null;
            Assert.IsFalse(guest.IsLaunchProtected, "the shield ends");
            yield return null;
            Assert.AreEqual(0, guest.GetComponentsInChildren<Rigidbody>(true).Length, "no bodies left on the guest");
            Assert.AreEqual(guest.transform, guest.survivorVisualRoot.transform.parent, "the rig is back on the guest");

            // A dodge the axe still catches: the dodge is cut short and they fly all the same (no free second swing).
            guest.Health.Value = healthBefore;
            Assert.IsTrue(guest.PerformDodgeServer(DodgeDirection.Left), "the guest dodges");
            Assert.IsTrue(guest.IsDodging);
            guest.TakeAxeHitServer(GameConfig.Instance.hunterMeleeDamage, diddy.OwnerClientId, dir);
            Assert.IsTrue(guest.IsKnockedDown && guest.BodyAction.Value.variant == MechanicsRules.LaunchKnockdown, "caught mid-dodge: thrown");
            Assert.IsTrue(guest.IsLaunchProtected, "and shielded like any throw");
            yield return Until(() => !guest.IsKnockedDown, "they get up from the dodge throw", 10);

            // Already on the floor (a slip): the hit can't throw them, but still keeps the axe off them through the get-up.
            guest.Health.Value = healthBefore;
            bool slipped = false;   // Until asks once more after the wait: the slip must only be tried until it takes
            yield return Until(() => slipped || (slipped = guest.TryKnockdownServer(MechanicsRules.SlipKnockdown)), "the guest slips once the knockdown immunity is over", 40);
            guest.TakeAxeHitServer(GameConfig.Instance.hunterMeleeDamage, diddy.OwnerClientId, dir);
            Assert.Less(guest.Health.Value, healthBefore, "the hit on the floor hurts");
            Assert.AreEqual(MechanicsRules.SlipKnockdown, guest.BodyAction.Value.variant, "not thrown off the floor");
            Assert.IsTrue(guest.IsLaunchProtected, "but no free second swing");
            yield return Until(() => !guest.IsKnockedDown, "they get up from the slip", 10);
            Assert.IsTrue(guest.IsLaunchProtected, "still clear of the axe just after getting up");
            float hit0 = Time.time; while (Time.time - hit0 < MechanicsRules.LaunchGrace + .3f) yield return null;
            Assert.IsFalse(guest.IsLaunchProtected, "that shield ends too");

            // A stun on Diddy: thrown back, flopping, then back onto the stun pose.
            var dRagdoll = diddy.GetComponent<SkeletalActionPresentation>().Ragdoll;
            diddy.TeleportServer(landed + dir * 4f, yaw); yield return null; yield return null;
            diddy.ApplyStunServer(3f);
            float s0 = Time.time; bool dActive = false;
            while (Time.time - s0 < 5f && !(dActive && !dRagdoll.Active && !dRagdoll.Blending)) { yield return null; dActive |= dRagdoll.Active; }
            Assert.IsTrue(dActive, "Diddy's ragdoll started when he was stunned");
            Assert.AreEqual(BodyRagdoll.Kind.Stun, dRagdoll.LastKind);
            Assert.IsFalse(dRagdoll.Active);
            yield return null;
            Assert.AreEqual(diddy.transform, diddy.hunterVisualRoot.transform.parent, "his rig is back on him");
            Object.Destroy(cam.gameObject); Object.Destroy(rt);
            Unity.Netcode.NetworkUpdateLoop.UnregisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization); Time.captureFramerate = 0;
        }
    }
}
#endif
