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
using L = ProjectHollywood.Gameplay.WhitePartyLayout;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        /// <summary>
        /// The bot benchmark found guests standing still on the subway stairs for minutes. One bot guest, its brain off and
        /// Diddy parked out of the way, is driven by its own path follower up and down every kind of stair (the corner
        /// stairs, the footbridge stairs, the back entrances) and must get to the far end of each.
        /// </summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator WhitePartyBotsUseEverySubwayStair()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync(L.Scene, SoloRole.Survivor, SoloDifficulty.Normal, 2, 27103);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "The White Party did not load", 180);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
            var all = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).ToList();
            var diddy = all.Single(c => c.Role.Value == PlayerRole.Hunter);
            diddy.GetComponent<HunterBotController>().enabled = false;
            diddy.TeleportServer(new Vector3(-40f, .2f, -40f), 0f);
            var guest = all.First(c => c.Role.Value == PlayerRole.Survivor && c.IsBot.Value && c.IsAlive.Value);
            guest.GetComponent<SurvivorTactics>().enabled = false;
            var route = guest.GetComponent<BotPathFollower>();

            var legs = new List<(string name, Vector3 from, Vector3 to)>();
            foreach (int station in new[] { 0, 1 })
                foreach (int side in new[] { 1, -1 })
                {
                    float sx = station == 0 ? -1f : 1f;
                    var platformFoot = new Vector3(sx * 26f, L.PlatformY + .05f, side * 7.4f);
                    var street = new Vector3(sx * 10.6f, L.SidewalkTop + .05f, side * 7.4f);
                    legs.Add(($"corner stair up {station}{side}", platformFoot, street));
                    legs.Add(($"corner stair down {station}{side}", street, platformFoot));
                    var bridgeFoot = new Vector3(sx * 54f, L.PlatformY + .05f, side * 7.6f);
                    var deck = new Vector3(sx * L.BridgeX, L.BridgeDeck + .05f, side * 2f);
                    legs.Add(($"footbridge up {station}{side}", bridgeFoot, deck));
                    if (L.BackEntrances.Contains((station, side)))
                    {
                        var outside = new Vector3(sx * L.BridgeX, .15f, side * (L.BackEntranceTopZ + 1.3f));
                        legs.Add(($"back entrance up {station}{side}", deck, outside));
                        legs.Add(($"back entrance down {station}{side}", outside, bridgeFoot));
                    }
                }
            var log = new List<string>(); var failed = new List<string>();
            foreach (var (name, from, to) in legs)
            {
                guest.TeleportServer(from, 0f); route.Clear();
                for (int f = Time.frameCount + 2; Time.frameCount < f;) yield return null;
                float began = Time.time, stillSince = Time.time; Vector3 last = guest.transform.position;
                int recoveriesBefore = route.Recoveries;
                var trail = new List<string>();
                bool arrived = false;
                while (Time.time - began < 40f)
                {
                    if (!route.HasRoute || route.Reached) route.SetDestination(to, true);
                    route.Tick(false);
                    var p = guest.transform.position;
                    if (Vector3.Distance(p, to) < 1.2f) { arrived = true; break; }
                    if (Vector3.Distance(p, last) > .25f) { last = p; stillSince = Time.time; }
                    if (Time.time - stillSince > 6f) break;
                    if (trail.Count == 0 || Time.frameCount % 30 == 0) trail.Add($"{p:F1}");
                    // The test coroutine runs faster than game frames: one Tick per frame, as the brain would.
                    for (int f = Time.frameCount + 1; Time.frameCount < f;) yield return null;
                }
                route.Clear();
                string line = $"{name}: {(arrived ? "ARRIVED" : "STUCK")} in {Time.time - began:F1}s at {guest.transform.position:F2} recoveries {route.Recoveries - recoveriesBefore} route {(route.HasRoute ? "yes" : "no")}";
                log.Add(line); if (!arrived) { failed.Add(line); log.Add("   trail " + string.Join(" ", trail.TakeLast(12))); }
            }
            System.IO.Directory.CreateDirectory("Recordings/WhiteParty_2026-10-27");
            System.IO.File.WriteAllLines("Recordings/WhiteParty_2026-10-27/stair-bots.txt", log);
            Debug.Log("[StairBots]\n" + string.Join("\n", log));
            Assert.IsEmpty(failed, string.Join("\n", failed));
        }
    }
}
#endif
