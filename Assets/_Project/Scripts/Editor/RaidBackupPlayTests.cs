#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        // Diddy camping the open gate on the After-Party: the Feds send a second team in through the gate furthest from him
        // (everyone hears which at once) and a guest gets out through it; a guest in sight of the gate points him out and
        // the Feds smoke him (knocked down, hidden behind the cloud, then a reload). Writes frames to Recordings/RaidBackup.
        [UnityTest, Timeout(900000)]
        public IEnumerator CampingTheGateBringsASecondTeamAndTheFedsSmoke()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync(AfterPartyLayout.Scene, SoloRole.Survivor, SoloDifficulty.Normal, 4, 26118);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "The After-Party did not load", 180);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
            var all = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).ToList();
            var diddy = all.Single(c => c.Role.Value == PlayerRole.Hunter);
            diddy.GetComponent<HunterBotController>().enabled = false;
            var guests = all.Where(c => c.Role.Value == PlayerRole.Survivor).ToList();
            foreach (var g in guests) { var t = g.GetComponent<SurvivorTactics>(); if (t) t.enabled = false; }
            var me = NetworkPlayerCharacter.LocalPlayer;
            var runner = guests.First(g => g.IsBot.Value);
            var log = new List<string>();

            // The raid, straight to an open gate.
            typeof(MatchStateNetwork).GetMethod("StartRaidServer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(match, null);
            match.RaidFuse.Value = 0f;
            yield return Until(() => match.Raid.Value == RaidStage.GateOpen, "the first gate blew", 10);
            Vector3 gateA = match.RaidGate.Value, exitA = match.EscapePoint;
            Vector3 inward = exitA - gateA; inward.y = 0; inward.Normalize();
            Vector3 Floor(Vector3 p) => UnityEngine.AI.NavMesh.SamplePosition(p, out var hit, 4f, UnityEngine.AI.NavMesh.AllAreas) ? hit.position + Vector3.up * .05f : p;
            Vector3 post = Floor(ReceiptRules.CordonPost(gateA, exitA)), wait = Floor(gateA + inward * 30f);
            // The raid picks the gate, and straight in front of some (the After-Party's north gate) the party stage's backdrop
            // hides it: wait somewhere nearby with a clear view of the gate, as a guest would.
            bool Clear(Vector3 from, Vector3 to) => Physics.RaycastAll(from, (to - from).normalized, (to - from).magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .All(h => h.collider.GetComponentInParent<NetworkPlayerCharacter>() != null);
            bool SeesGate(Vector3 at) { Vector3 eye = at + Vector3.up * 1.6f; return Clear(eye, exitA + Vector3.up * 2.5f) || Clear(eye, exitA + Vector3.up * 4f) || Clear(eye, gateA + Vector3.up * 4f); }
            Vector3 across = new Vector3(inward.z, 0f, -inward.x);
            if (!SeesGate(wait))
                foreach (float back in new[] { 30f, 26f, 34f, 22f })
                foreach (float side in new[] { 6f, -6f, 12f, -12f, 18f, -18f })
                {
                    Vector3 spot = Floor(gateA + inward * back + across * side);
                    if (UnityEngine.AI.NavMesh.SamplePosition(spot, out _, .5f, UnityEngine.AI.NavMesh.AllAreas) && SeesGate(spot)) { wait = spot; goto found; }
                }
            found: ;
            float yawIn = Quaternion.LookRotation(inward).eulerAngles.y;
            void Park(NetworkPlayerCharacter c, Vector3 at, float yaw) { c.TeleportServer(at, yaw); c.SetBotInputServer(Vector2.zero, yaw, false); }
            Park(diddy, post, yawIn + 180f);
            Park(me, wait, yawIn + 180f);
            foreach (var g in guests.Where(g => g != me)) Park(g, Floor(Vector3.Lerp(gateA, -gateA, .5f)), 0f);
            log.Add($"gate A {ReceiptRules.GateSide(gateA)} {gateA:F0}; Diddy holds {post:F0}; guest waits {wait:F0}");

            // The smoke: pointing him out from the wait, in sight of the gate.
            yield return GameFrames(3);
            Assert.IsTrue(match.FedsSmokeOffer(me.transform.position), "the HUD offers the Feds' smoke");
            Assert.IsTrue(me.PerformEmoteServer(EmoteId.Point), "the guest points");
            if (match.FedsSmokes.Count == 0)
            {
                // What the scenery puts in the way of each sightline FedsSignalServer tries (way out low, way out high, gate high).
                Vector3 eyes = me.transform.position + Vector3.up * 1.6f;
                string blockers = string.Join("; ", new[] { exitA + Vector3.up * 2.5f, exitA + Vector3.up * 4f, gateA + Vector3.up * 4f }.Select(to =>
                    Physics.RaycastAll(eyes, (to - eyes).normalized, (to - eyes).magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        .Where(h => h.collider.GetComponentInParent<NetworkPlayerCharacter>() == null).OrderBy(h => h.distance)
                        .Select(h => $"{h.collider.transform.parent?.name}/{h.collider.name} at {h.point:F1}").FirstOrDefault() ?? "clear"));
                Assert.Fail($"the Feds didn't throw: {match.FedsSignalServer(me)} (guest {me.transform.position:F1}, exit {exitA:F1}, Diddy {diddy.transform.position:F1}; in the way: {blockers})");
            }
            Assert.AreEqual(FedsSmokeRules.VolleyCanisters, match.FedsSmokes.Count, "the Feds threw a volley of canisters");
            Assert.Greater(match.FedsSmokeCooldownLeft, FedsSmokeRules.Cooldown - 1f);
            StringAssert.Contains("RELOADING", match.FedsSignalServer(me), "one canister at a time");
            float t0 = Time.time; bool stunned = false;
            while (Time.time - t0 < FedsSmokeRules.FlightSeconds + FedsSmokeRules.VolleyStaggerSeconds * (FedsSmokeRules.VolleyCanisters - 1) + .5f) { yield return null; stunned |= diddy.IsStunned.Value; }
            Assert.IsTrue(stunned, "the flash-bang dropped him");
            Vector3 eye = diddy.transform.position + Vector3.up * 1.35f;
            Assert.IsTrue(match.SmokeBlocks(eye, me.transform.position + Vector3.up), "he can't see the guest through the smoke");
            Assert.IsTrue(match.InFedsSmoke(diddy.transform.position), "he's standing in it");
            yield return GameSeconds(1.2f);
            yield return Capture("smoke_from_guest", me.transform.position + Vector3.up * 1.7f, diddy.transform.position + Vector3.up * 1.2f);
            yield return Capture("smoke_from_side", diddy.transform.position + Quaternion.Euler(0, 90, 0) * inward * 16f + Vector3.up * 4f, diddy.transform.position + Vector3.up * 1.5f);
            yield return GameSeconds(2.5f);
            yield return Capture("smoke_full", me.transform.position + Vector3.up * 1.7f, diddy.transform.position + Vector3.up * 1.2f);
            diddy.IsStunned.Value = false; diddy.StunRemaining.Value = 0f;
            Park(diddy, post, yawIn + 180f);

            // The second team: holding the approach long enough draws it, to the gate furthest from him.
            Assert.AreEqual(RaidStage.None, match.RaidB.Value, "no second team before he camps");
            t0 = Time.time;
            while (match.RaidB.Value == RaidStage.None && Time.time - t0 < ReceiptRules.SecondTeamCampSeconds + 6f)
            {
                yield return null;
                if (diddy.IsStunned.Value) { diddy.IsStunned.Value = false; diddy.StunRemaining.Value = 0f; }
                if ((diddy.transform.position - post).sqrMagnitude > 1f) Park(diddy, post, yawIn + 180f);
            }
            log.Add($"second team after {Time.time - t0:F1} s at the gate");
            Assert.AreEqual(RaidStage.Incoming, match.RaidB.Value, "camping brought a second team");
            Vector3 gateB = match.RaidGateB.Value;
            Assert.Greater(Vector3.Distance(gateB, gateA), 50f, "another gate");
            var gates = ReceiptWorldPresenter.FindGates().ToList();
            float furthest = gates.Where(g => Vector3.Distance(g, gateA) > 1f).Max(g => Vector2.Distance(new Vector2(g.x, g.z), new Vector2(diddy.transform.position.x, diddy.transform.position.z)));
            Assert.AreEqual(furthest, Vector2.Distance(new Vector2(gateB.x, gateB.z), new Vector2(diddy.transform.position.x, diddy.transform.position.z)), .5f, "the gate furthest from him");
            Assert.IsTrue(match.DiddyKnowsBreach(1), "no tip-off delay: Diddy knows at once");
            Assert.AreEqual(1, match.DiddysBreach, "and it's the gate he'd go for");
            yield return Until(() => match.RaidB.Value == RaidStage.GateOpen, "the second gate blew", ReceiptRules.RaidFuseSeconds + 4f);
            Assert.AreEqual(2, match.BreachCount);
            Assert.GreaterOrEqual(match.PhaseTimer.Value, ReceiptRules.SecondGateWindowSeconds - 2f, "time to get across the map");
            log.Add($"gate B {ReceiptRules.GateSide(gateB)} {gateB:F0} open");

            // A guest out through the second gate.
            Park(runner, Floor(match.EscapePointB), 0f);
            yield return Until(() => runner.HasEscaped.Value, "the runner got out through the second gate", 6);
            Assert.Less(Vector3.Distance(runner.transform.position, gateB), Vector3.Distance(runner.transform.position, gateA), "out the second gate");
            Vector3 inwardB = match.EscapePointB - gateB; inwardB.y = 0; inwardB.Normalize();
            yield return Capture("second_gate", gateB + inwardB * 22f + Vector3.up * 5f, gateB + Vector3.up * 2f);

            System.IO.Directory.CreateDirectory("Recordings/RaidBackup");
            System.IO.File.WriteAllLines("Recordings/RaidBackup/raid_backup.txt", log);
        }

        // One 960x540 frame from a stand-in camera.
        private IEnumerator Capture(string name, Vector3 from, Vector3 lookAt)
        {
            var cam = new GameObject("RaidBackupCam").AddComponent<Camera>(); cam.fieldOfView = 60; cam.clearFlags = CameraClearFlags.Skybox; cam.farClipPlane = 200f;
            var rt = new RenderTexture(960, 540, 24); cam.targetTexture = rt; cam.enabled = false;
            cam.transform.position = from; cam.transform.LookAt(lookAt);
            var grabber = cam.gameObject.AddComponent<FrameGrabberForRagdoll>(); grabber.cam = cam; grabber.rt = rt;
            grabber.requested = true;
            yield return Until(() => grabber.done, "frame " + name);
            System.IO.Directory.CreateDirectory("Recordings/RaidBackup");
            System.IO.File.WriteAllBytes($"Recordings/RaidBackup/{name}.png", grabber.result.EncodeToPNG());
            Object.Destroy(cam.gameObject); Object.Destroy(rt);
        }
    }
}
#endif
