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
    // The showcase take caught a three-minute standoff at the Eight Mile Court payphone: AI Diddy swung through the phone
    // booth again and again, and the guest stood still aiming an air horn that had no charges.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Timeout(600000)]
        public IEnumerator NoStandoffAtThePayphone()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 4, 18902);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Detroit did not load", 150);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
            var all = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).ToList();
            var diddy = all.Single(c => c.Role.Value == PlayerRole.Hunter);
            var brain = diddy.GetComponent<HunterBotController>(); brain.enabled = false;
            var guests = all.Where(c => c.Role.Value == PlayerRole.Survivor).ToList();
            var guest = guests.First(c => c.IsBot.Value);
            foreach (var g in guests) { var t = g.GetComponent<SurvivorTactics>(); if (t) t.enabled = false; }
            // Everyone else well out of the way.
            int park = 0;
            foreach (var g in guests.Where(g => g != guest)) g.TeleportServer(new Vector3(-40 + 6 * park++, .05f, -60), 0);

            // Diddy behind the booth, the guest on the street side making a call: he has to come round to land the axe.
            // (Pin the east line to its street payphone; live lines are picked from the landmarks.)
            match.TipLineB.Value = new Vector3(13f, 0f, -6.4f); match.TipYawB.Value = 0f;
            yield return null; yield return null;
            Vector3 tip = match.TipLine(1);
            Vector3 spot = match.TipLineFront(1);
            UnityEngine.AI.NavMesh.SamplePosition(spot, out var stand, 2f, UnityEngine.AI.NavMesh.AllAreas);
            guest.TeleportServer(stand.position, 0);
            Vector3 behind = stand.position + Vector3.back * 2f;
            UnityEngine.AI.NavMesh.SamplePosition(behind, out var back, .5f, UnityEngine.AI.NavMesh.AllAreas);
            diddy.TeleportServer(back.position, 0);
            yield return null; yield return null;
            Assert.IsFalse(GameplayPhysics.HasLineOfSight(diddy.transform.position + Vector3.up * .9f, guest.transform.position + Vector3.up * .9f, diddy.transform, guest.transform),
                $"the booth is between them at axe height (Diddy {diddy.transform.position:F2}, guest {guest.transform.position:F2}, phone {tip:F2}, caller's spot {spot:F2})");
            brain.enabled = true;
            yield return Until(() => guest.Health.Value < 100, "AI Diddy never landed the axe past the payphone", 10);

            // A guest holding a spent air horn runs from him instead of standing there aiming it.
            brain.enabled = false; diddy.SetBotInputServer(Vector2.zero, diddy.transform.eulerAngles.y, false);
            guest.Health.Value = 100; guest.HeldGadget.Value = Gadget.AirHorn; guest.GadgetCharges.Value = 0;
            Vector3 open = new Vector3(20, .05f, 20);
            UnityEngine.AI.NavMesh.SamplePosition(open, out var o, 3f, UnityEngine.AI.NavMesh.AllAreas);
            guest.TeleportServer(o.position, 0);
            diddy.TeleportServer(o.position + Vector3.forward * 3f, 180);
            yield return null; yield return null;
            Vector3 before = guest.transform.position;
            guest.GetComponent<SurvivorTactics>().enabled = true;
            float until = Time.time + 2.5f; while (Time.time < until) yield return null;
            Assert.IsFalse(guest.GadgetReadyServer);
            Assert.Greater(SurvivorTacticsRules.Flat(guest.transform.position, before), 1.5f, "the guest should run, not aim an empty air horn at Diddy");
        }
    }
}
#endif
