#if UNITY_EDITOR
using System.Collections;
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
        // Diddy's baby-oil slip traps in a real solo match: he pours them within reach and apart, the charges run out and
        // come back, a sixth dries the oldest, a guest running through one goes flying (and the trap tells everyone), a
        // crouched guest tiptoes through safely, a trap dries after its uses, and the AI Diddy plants his own.
        [UnityTest, Timeout(1200000)]
        public IEnumerator DiddysSlipTrapsTripRunnersAndSpareTiptoers()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 4, 6161);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Neighborhood did not load", 900);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 300);
            var all = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).ToList();
            var diddy = all.Single(c => c.Role.Value == PlayerRole.Hunter);
            var brain = diddy.GetComponent<HunterBotController>(); brain.enabled = false;
            var guests = all.Where(c => c.Role.Value == PlayerRole.Survivor).ToList();
            foreach (var g in guests) { var t = g.GetComponent<SurvivorTactics>(); if (t) t.enabled = false; }
            var runner = guests.First(c => c.IsBot.Value);
            var creeper = guests.First(c => c.IsBot.Value && c != runner);
            Time.captureFramerate = 30;
            var clock = new ShowcaseClock(); Unity.Netcode.NetworkUpdateLoop.RegisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);

            Vector3 at = new Vector3(0f, .1f, -3f);
            if (UnityEngine.AI.NavMesh.SamplePosition(at, out var navHit, 3f, UnityEngine.AI.NavMesh.AllAreas)) at = navHit.position;
            float yaw = ShowcaseSpots.OpenFacing(at);
            Vector3 fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward, side = Vector3.Cross(Vector3.up, fwd);
            foreach (var g in guests) g.TeleportServer(at + side * (30f + guests.IndexOf(g) * 3f), 0f);
            diddy.TeleportServer(at, yaw);
            yield return null; yield return null;

            Assert.AreEqual(0, match.OilTraps.Count, "a match starts with none");
            Assert.AreEqual(OilTrapRules.StartCharges, match.OilTrapCharges.Value);
            // Pour three, in front of him, far enough apart.
            Assert.IsTrue(match.PlaceOilTrapServer(diddy, at - fwd * 3f, out var notice), notice);
            Assert.IsFalse(match.PlaceOilTrapServer(diddy, at - fwd * 3.6f, out notice), "too close to the first");
            Assert.AreEqual("TOO CLOSE TO ANOTHER TRAP", notice);
            Vector3 far = at + fwd * 40f;
            Assert.IsTrue(match.PlaceOilTrapServer(diddy, far, out notice), notice);
            var first = match.OilTraps[0].position; var second = match.OilTraps[1].position;
            Assert.LessOrEqual(new Vector2(second.x - at.x, second.z - at.z).magnitude, OilTrapRules.PlaceReach + .3f, "a far aim is clamped to his reach");
            Assert.IsTrue(match.PlaceOilTrapServer(diddy, at - side * 4f, out notice), notice);
            Assert.AreEqual(0, match.OilTrapCharges.Value);
            Assert.IsFalse(match.PlaceOilTrapServer(diddy, at + side * 6f, out notice), "out of charges");
            StringAssert.StartsWith("NO TRAPS LEFT", notice);
            // Charges come back; the sixth dries the oldest.
            match.OilTrapCharges.Value = OilTrapRules.MaxCharges;
            Assert.IsTrue(match.PlaceOilTrapServer(diddy, at + side * 4f, out notice), notice);
            diddy.TeleportServer(at + side * 8f, yaw); yield return null; yield return null;
            Assert.IsTrue(match.PlaceOilTrapServer(diddy, at + side * 8f + fwd * 3f, out notice), notice);
            Assert.AreEqual(OilTrapRules.MaxActive, match.OilTraps.Count);
            Assert.IsTrue(match.PlaceOilTrapServer(diddy, at + side * 8f - fwd * 3f, out notice), notice);
            StringAssert.Contains("OLDEST ONE DRIED UP", notice);
            Assert.AreEqual(OilTrapRules.MaxActive, match.OilTraps.Count, "never more than the cap");
            Assert.IsFalse(Enumerable.Range(0, match.OilTraps.Count).Any(i => match.OilTraps[i].position == first), "the first trap dried up");
            diddy.TeleportServer(at + side * 60f, 0f);

            // A runner through the trap at the end of his reach (the open way in front of the start) goes flying; the trap tells everyone.
            Vector3 trap = match.OilTraps.Count > 0 ? Enumerable.Range(0, match.OilTraps.Count).Select(i => match.OilTraps[i].position)
                .OrderBy(p => Vector3.Distance(p, at + fwd * OilTrapRules.PlaceReach)).First() : at;
            Vector3? sprung = null; System.Action<Vector3, string> onSprung = (p, who) => sprung = p;
            MatchStateNetwork.OilTrapSprung += onSprung;
            runner.TeleportServer(at, yaw); yield return null; yield return null;
            float t0 = Time.time;
            while (Time.time - t0 < 3f && !runner.IsKnockedDown) { runner.SetBotInputServer(Vector2.up, yaw, true); yield return null; }
            Assert.IsTrue(runner.IsKnockedDown, "running through the trap slips them");
            Assert.AreEqual(MechanicsRules.TrapSlipKnockdown, runner.BodyAction.Value.variant, "a trap's own slip");
            Assert.AreEqual(2f * MechanicsRules.KnockdownSeconds(MechanicsRules.SlipKnockdown), runner.BodyAction.Value.duration, .05f,
                "a trap downs them twice as long as a puddle slip");
            yield return Until(() => sprung.HasValue, "every peer hears the trap go off", 5);
            Assert.Less(Vector3.Distance(sprung.Value, trap), .1f);
            int uses = Enumerable.Range(0, match.OilTraps.Count).Where(i => match.OilTraps[i].position == trap).Select(i => (int)match.OilTraps[i].uses).FirstOrDefault();
            Assert.AreEqual(OilTrapRules.UsesPerTrap - 1, uses, "one use spent");

            // A guest crouched through it tiptoes past.
            creeper.TeleportServer(at + fwd * 1.5f, yaw); yield return null; yield return null;
            creeper.SetCrouchServer(true);
            t0 = Time.time; float closest = float.MaxValue;
            while (Time.time - t0 < 7f && Vector3.Dot(creeper.transform.position - trap, fwd) < 1.2f)
            {
                creeper.SetBotInputServer(Vector2.up, yaw, false); creeper.SetCrouchServer(true); yield return null;
                Vector3 off = creeper.transform.position - trap; closest = Mathf.Min(closest, new Vector2(off.x, off.z).magnitude);
            }
            Assert.IsFalse(creeper.IsKnockedDown, "crouched guests don't slip");
            Assert.Less(closest, OilTrapRules.Radius * .6f, "they really crossed the middle of it");
            creeper.SetCrouchServer(false);

            // Every run spends a use; the last one dries it (fresh runners: a guest who just slipped is briefly immune).
            var others = new[] { creeper }.Concat(guests.Where(c => c.IsBot.Value && c != runner && c != creeper)).ToList();
            Assert.GreaterOrEqual(others.Count, OilTrapRules.UsesPerTrap - 1, "enough bot guests to spend every use");
            for (int use = 2; use <= OilTrapRules.UsesPerTrap; use++)
            {
                var next = others[use - 2];
                next.TeleportServer(at, yaw); yield return null; yield return null;
                t0 = Time.time;
                while (Time.time - t0 < 3f && !next.IsKnockedDown) { next.SetBotInputServer(Vector2.up, yaw, true); yield return null; }
                Assert.IsTrue(next.IsKnockedDown, $"runner {use} slips too");
                bool left = Enumerable.Range(0, match.OilTraps.Count).Any(i => match.OilTraps[i].position == trap);
                Assert.AreEqual(use < OilTrapRules.UsesPerTrap, left, use < OilTrapRules.UsesPerTrap ? "still oily after " + use : "a trap dries after its uses");
            }
            MatchStateNetwork.OilTrapSprung -= onSprung;

            // The AI Diddy plants his own where guests have to go.
            // Nobody in sight to chase, so he gets on with it.
            foreach (var g in guests) if (g.IsAlive.Value) g.IsHidden.Value = true;
            match.OilTraps.Clear(); match.OilTrapCharges.Value = OilTrapRules.MaxCharges;
            diddy.TeleportServer(match.TipLineFront(0) + Vector3.back * 12f, 0f); yield return null;
            brain.enabled = true;
            t0 = Time.time;
            // He walks there first (72 s on 2026-11-04; one run took over 120 s), so give him three minutes.
            while (Time.time - t0 < 180f && match.OilTraps.Count == 0) yield return null;
            Assert.Greater(match.OilTraps.Count, 0, "the bot Diddy plants a trap");
            foreach (var g in guests) g.IsHidden.Value = false;
            Debug.Log($"[OilTraps] bot planted at {match.OilTraps[0].position} (tip lines {match.TipLineFront(0)} / {match.TipLineFront(1)}) after {Time.time - t0:F1}s");
            Unity.Netcode.NetworkUpdateLoop.UnregisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization); Time.captureFramerate = 0;
        }
    }
}
#endif
