#if UNITY_EDITOR
using System.Collections;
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
        // The traitor bot shadows a guest like a teammate a few metres off, gives one who has stopped room (it used to park at
        // their elbow and pin them in a phone nook for the rest of the match), and closes in only to trip them, then backs off.
        [UnityTest, Timeout(900000)]
        public IEnumerator TheTraitorBotShadowsWithoutPinningAndStillTrips()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync(AfterPartyLayout.Scene, SoloRole.Survivor, SoloDifficulty.Normal, 4, 26131);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "The After-Party did not load", 180);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
            var all = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).ToList();
            var diddy = all.Single(c => c.Role.Value == PlayerRole.Hunter);
            diddy.GetComponent<HunterBotController>().enabled = false;
            var bots = all.Where(c => c.Role.Value == PlayerRole.Survivor && c.IsBot.Value).ToList();
            var traitor = bots[0]; var mark = bots[1];
            foreach (var g in all.Where(c => c.Role.Value == PlayerRole.Survivor && c != traitor)) { var t = g.GetComponent<SurvivorTactics>(); if (t) t.enabled = false; }
            traitor.IsTraitor.Value = true; match.DealSigned.Value = true;

            Vector3 Floor(Vector3 p) => UnityEngine.AI.NavMesh.SamplePosition(p, out var hit, 4f, UnityEngine.AI.NavMesh.AllAreas) ? hit.position + Vector3.up * .05f : p;
            void Park(NetworkPlayerCharacter c, Vector3 at) { c.TeleportServer(at, 0f); c.SetBotInputServer(Vector2.zero, 0f, false); }
            float Gap() => Vector2.Distance(new Vector2(traitor.transform.position.x, traitor.transform.position.z), new Vector2(mark.transform.position.x, mark.transform.position.z));
            Vector3 spot = Floor(new Vector3(-30f, 0f, 6f));   // Hexleaf Ave, open street
            Vector3 far = Floor(new Vector3(40f, 0f, -45f));   // Diddy well out of it (over 35 m)
            Park(mark, spot); Park(diddy, far);
            // Every other guest out of the way, so the traitor's nearest guest is the mark.
            foreach (var g in all.Where(c => c.Role.Value == PlayerRole.Survivor && c != traitor && c != mark)) Park(g, Floor(new Vector3(-60f, 0f, -45f)));
            // The traitor's brain stays off until the teleports have landed (they take a few ticks), then the clock starts.
            var brain = traitor.GetComponent<SurvivorTactics>(); brain.enabled = false;
            Park(traitor, Floor(spot + new Vector3(1.5f, 0f, 0f)));
            yield return Until(() => Gap() < 2.2f, "the traitor stands at the guest's elbow", 5);
            yield return GameFrames(3);
            brain.enabled = true;

            // Diddy far off: off their elbow at once, then room once the mark has stood still a while. (The test's
            // coroutine runs several times a frame: look once per frame.)
            float t0 = Time.time, clearAt = -1f, closestAfter = float.MaxValue, elbowSince = -1f, longestAtElbow = 0f; int frame = -1;
            var trail = new System.Collections.Generic.List<string>();
            while (Time.time - t0 < 9f)
            {
                yield return null;
                if (Time.frameCount == frame) continue;
                frame = Time.frameCount;
                if (clearAt < 0f) { if (Gap() >= 3.5f) clearAt = Time.time - t0; }
                else
                {
                    closestAfter = Mathf.Min(closestAfter, Gap());
                    // Parked, not passing: how long it stays within 3 m at a time (turning round dips it briefly).
                    if (Gap() < 3f) { if (elbowSince < 0f) elbowSince = Time.time; longestAtElbow = Mathf.Max(longestAtElbow, Time.time - elbowSince); }
                    else elbowSince = -1f;
                }
                if (trail.Count < (Time.time - t0) * 4f) trail.Add($"{Time.time - t0:F2}s {Gap():F2}m");
                mark.SetBotInputServer(Vector2.zero, 0f, false);
            }
            Debug.Log($"[TraitorTest] gap after waiting {Gap():F1} m, off the elbow after {clearAt:F1} s, closest after {closestAfter:F2} m, longest at the elbow {longestAtElbow:F2} s | {string.Join(", ", trail)}");
            Assert.IsTrue(clearAt >= 0f && clearAt < 2.5f, $"it steps off the guest's elbow at once ({clearAt:F1} s)");
            Assert.Less(longestAtElbow, 1f, "and never parks there again");
            Assert.Greater(Gap(), SurvivorTacticsRules.TraitorShadow + 1.5f, "a guest who stopped gets room");
            Assert.Less(Gap(), DealRules.SnitchRadius, "still close enough to snitch");
            Assert.IsFalse(mark.IsKnockedDown, "no trip with Diddy nowhere near");

            // Diddy close: in for the trip, then back out.
            Park(diddy, Floor(spot + new Vector3(-18f, 0f, 0f)));
            t0 = Time.time; bool tripped = false;
            while (Time.time - t0 < 8f && !tripped) { yield return null; tripped = mark.IsKnockedDown; diddy.SetBotInputServer(Vector2.zero, 0f, false); }
            Debug.Log($"[TraitorTest] tripped {tripped} after {Time.time - t0:F1} s");
            Assert.IsTrue(tripped, "it closes in and trips the guest once Diddy is near");
            t0 = Time.time;
            while (Time.time - t0 < 6f) { yield return null; diddy.SetBotInputServer(Vector2.zero, 0f, false); }
            Debug.Log($"[TraitorTest] gap after the trip {Gap():F1} m");
            Assert.Greater(Gap(), 3f, "and backs off after");
        }
    }
}
#endif
