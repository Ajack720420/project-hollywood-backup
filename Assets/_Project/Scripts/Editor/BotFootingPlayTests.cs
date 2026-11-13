#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        // A 1 m crate dropped on the floor after the bots' navigation was built, so no path starts or ends on its top (as with
        // a bed, a planter or a car bonnet a lunge or a throw leaves someone on). AI Diddy left standing on it gets down and
        // carries on; so does a guest bot; and a guest stood up there (a player who jumped up, here a bot with its brain off)
        // gets hit or oiled off it by AI Diddy, who never walks off while they are in plain view. Before: Diddy stood on a
        // chateau bed for 18 s, and he dropped a guest he couldn't path to after 1.2 s and strolled off.
        [UnityTest, Timeout(600000)]
        public IEnumerator BotsStepOffFurnitureAndDiddyGetsAGuestStoodOnIt()
        {
            var log = new List<string>();
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor; SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7976, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Host startup timed out"); Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
            var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance; hunter.SetLobbyReadyRpc(true);
            var guest = match.SpawnBotSurvivorServer(); var tactics = guest.GetComponent<SurvivorTactics>(); tactics.enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null; match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
            var brain = hunter.GetComponent<HunterBotController>();
            brain.enabled = false; hunter.IsBot.Value = true;
            Assert.IsTrue(BotNavigationWorld.EnsureReady(), "no bot navigation");
            var spot = FindOpenSpot(hunter.transform.position, out float half);
            Assert.GreaterOrEqual(half, 4.5f, "an open floor for the crate");

            var crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crate.name = "Unbaked crate";
            crate.transform.position = spot + Vector3.up * .5f; crate.transform.localScale = new Vector3(1.6f, 1f, 1.6f);
            Physics.SyncTransforms();
            Vector3 top = spot + Vector3.up * 1.06f;
            bool Down(NetworkPlayerCharacter who) => BotFooting.OnWalkable(who.transform.position) && who.transform.position.y < spot.y + .4f;
            // Somewhere well out of the way to park whoever isn't in this case.
            // The NetworkTest arena is small: the furthest floor any way round that the bots can walk to.
            Vector3 aside = spot; var parkPath = new NavMeshPath();
            for (int i = 0; i < 16; i++)
                foreach (float d in new[] { 30f, 22f, 15f, 10f, 7f })
                {
                    Vector3 wish = spot + Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward * d;
                    if (!NavMesh.SamplePosition(wish, out var hit, 2f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - spot.y) > .5f) continue;
                    if (Vector3.Distance(hit.position, spot) <= Vector3.Distance(aside, spot)) break;
                    if (BotNavigationWorld.Path(spot + Vector3.back * 3f, hit.position, parkPath, out _)) { aside = hit.position; break; }
                }
            Assert.Greater(Vector3.Distance(aside, spot), 6f, "somewhere to park the other bot");

            // ---- Diddy on the crate with nobody about: down within a few seconds, and on with his patrol.
            guest.TeleportServer(aside + Vector3.up * .06f, 0f);
            hunter.TeleportServer(top, 0f); Physics.SyncTransforms(); yield return null;
            Assert.IsFalse(Down(hunter), "Diddy starts on the crate");
            float began = Time.time;
            brain.enabled = true;
            yield return Until(() => Down(hunter), $"Diddy stayed on the crate (stepped down {brain.StepDowns}, put down {brain.PutBacks})", 8);
            log.Add($"Diddy off the crate in {Time.time - began:F1} s (stepped down {brain.StepDowns}, put down {brain.PutBacks})");
            brain.enabled = false; hunter.SetBotInputServer(Vector2.zero, 0f, false);

            // ---- The guest bot on the crate: the same.
            hunter.TeleportServer(aside + Vector3.up * .06f, 0f);
            guest.TeleportServer(top, 0f); Physics.SyncTransforms(); yield return null;
            began = Time.time;
            tactics.enabled = true;
            yield return Until(() => Down(guest), $"The guest stayed on the crate (stepped down {tactics.StepDowns}, put down {tactics.PutBacks})", 8);
            log.Add($"guest off the crate in {Time.time - began:F1} s (stepped down {tactics.StepDowns}, put down {tactics.PutBacks})");
            tactics.enabled = false; guest.SetBotInputServer(Vector2.zero, 0f, false);

            // ---- A guest stood up on it, Diddy 7 m off facing them with a full oil tank: they get hit or pulled off, and he
            // stays on them the whole time.
            guest.TeleportServer(top, 180f); guest.SetCrouchServer(false);
            hunter.TeleportServer(spot + Vector3.back * 7f + Vector3.up * .06f, 0f);
            hunter.OilGunPressure.Value = 6; hunter.OilFireCooldown.Value = 0f;
            Physics.SyncTransforms(); yield return null;
            Assert.IsFalse(Down(guest), "the guest starts on the crate");
            int health = guest.Health.Value;
            began = Time.time; float furthest = 0f; bool got = false; string how = "";
            brain.enabled = true;
            while (Time.time - began < 15f && !got)
            {
                yield return null;
                furthest = Mathf.Max(furthest, Vector3.Distance(hunter.transform.position, spot));
                if (guest.Health.Value < health) { got = true; how = "hit"; }
                else if (guest.IsOilSliding.Value) { got = true; how = "oiled off"; }
                else if (guest.IsKnockedDown) { got = true; how = "knocked down"; }
                else if (Down(guest)) { got = true; how = "came down"; }
            }
            brain.enabled = false;
            Assert.IsTrue(got, $"Diddy never got the guest off the crate in 15 s (furthest he went {furthest:F1} m, perched chases {brain.PerchedChases}, gave up {brain.PerchedGiveUps}, state {brain.State})");
            Assert.Less(furthest, 14f, "Diddy wandered off from a guest in plain view");
            log.Add($"guest on the crate: {how} after {Time.time - began:F1} s; Diddy stayed within {furthest:F1} m (perched chases {brain.PerchedChases}, gave up {brain.PerchedGiveUps})");

            Object.Destroy(crate);
            Directory.CreateDirectory("Recordings/AiAudit");
            File.WriteAllLines("Recordings/AiAudit/play_bot_footing.txt", log);
        }
    }
}
#endif
