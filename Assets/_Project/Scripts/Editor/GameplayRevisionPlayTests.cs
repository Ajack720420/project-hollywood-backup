#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Timeout(900000)]
        public IEnumerator GameplayRevisionPhysicalRouteEntersEachHome()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7885, "DetroitNeighborhood");
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success,host.Result.errorMessage);
            yield return UntilNeighborhoodLoaded();
            var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance;
            hunter.SetLobbyReadyRpc(true); var survivor = match.SpawnBotSurvivorServer();
            survivor.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing,"Route fixture did not start");
            hunter.IsBot.Value = true;
            hunter.GetComponent<HunterBotController>().enabled = false;
            var route = hunter.GetComponent<BotPathFollower>();
            var entries = Object.FindObjectsByType<HidingSpotInteractable>().Where(spot=>spot.entryPoint && spot.entryPoint.position.y>.5f && spot.name.StartsWith("HidingSpot_House_")).Select(spot=>spot.entryPoint).ToList();
            Assert.AreEqual(8,entries.Count);
            while (entries.Count>0)
            {
                var point = entries.OrderBy(entry=>Vector3.Distance(hunter.transform.position,entry.position)).First();
                entries.Remove(point);
                Assert.IsTrue(route.SetDestination(point.position,true),"Unreachable home "+point.position);
                float deadline = Time.realtimeSinceStartup+40;
                while (!route.Reached && Time.realtimeSinceStartup<deadline)
                {
                    if (!route.HasRoute) route.SetDestination(point.position,true);
                    route.Tick(true); yield return null;
                }
                Assert.IsTrue(route.Reached,"Physical route failed at "+hunter.transform.position+" toward "+point.position+" recoveries="+route.Recoveries);
            }
            Assert.GreaterOrEqual(route.DoorsCrossed,8,"Actual controller must cross each home's door");
        }
        // House 08's front door swings into the house. A bot leaving it used to wait inside the swing; the opening leaf
        // could shove it behind the open door, where neither the navmesh nor physics had a way out. Slow frames, as late
        // in a full test run, made that likely, so this leg runs at about 17 fps.
        [UnityTest, Timeout(900000)]
        public IEnumerator GameplayRevisionBotOpensDoorsFromOutsideTheirSwing()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7884, "DetroitNeighborhood");
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success,host.Result.errorMessage);
            yield return UntilNeighborhoodLoaded();
            var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance;
            hunter.SetLobbyReadyRpc(true); var survivor = match.SpawnBotSurvivorServer();
            survivor.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing,"Door swing fixture did not start");
            hunter.IsBot.Value = true;
            hunter.GetComponent<HunterBotController>().enabled = false;
            var route = hunter.GetComponent<BotPathFollower>();
            float radius = hunter.GetComponent<CharacterController>().radius;
            Transform Home(string number) => Object.FindObjectsByType<HidingSpotInteractable>().Single(spot => spot.name.StartsWith("HidingSpot_House_"+number)).entryPoint;
            var from = Home("08"); var to = Home("04");
            var doors = Object.FindObjectsByType<DoorInteractable>();
            for (int trial = 0; trial < 2; trial++)
            {
                foreach (var door in doors) door.IsOpen.Value = false;
                route.Clear(); hunter.TeleportServer(from.position, trial*180);
                int frame = Time.frameCount; while (Time.frameCount < frame+30) yield return null;
                var seen = new HashSet<DoorInteractable>(); int towardBot = 0; Vector3 stood = hunter.transform.position;
                Assert.IsTrue(route.SetDestination(to.position,true),"No route from House 08 to House 04");
                float deadline = Time.realtimeSinceStartup+40;
                while (!route.Reached && Time.realtimeSinceStartup<deadline)
                {
                    if (!route.HasRoute) route.SetDestination(to.position,true);
                    stood = hunter.transform.position;
                    route.Tick(true);
                    if (Time.frameCount != frame)
                    {
                        // Tick opens doors synchronously. Physics can move the bot between frames,
                        // so check the position immediately before this Tick rather than last frame's position.
                        foreach (var door in doors)
                        {
                            if (!door.IsOpen.Value || !seen.Add(door)) continue;
                            Vector3 normal = door.TraversalNormal;
                            if (Vector3.Dot(door.OpenLeafCenter-door.TraversalCenter,normal)*Vector3.Dot(stood-door.TraversalCenter,normal) <= 0) continue;
                            towardBot++;
                            float reach = 2*Vector3.ProjectOnPlane(door.TraversalCenter-door.hingePivot.position,Vector3.up).magnitude;
                            Assert.GreaterOrEqual(Vector3.ProjectOnPlane(stood-door.hingePivot.position,Vector3.up).magnitude,reach+radius,
                                $"{door.name} at {door.TraversalCenter} swung open onto the bot at {stood}");
                        }
                        frame = Time.frameCount; stood = hunter.transform.position;
                        System.Threading.Thread.Sleep(40);
                    }
                    yield return null;
                }
                Assert.IsTrue(route.Reached,"Door swing route failed at "+hunter.transform.position+" toward "+to.position+" recoveries="+route.Recoveries);
                Assert.Greater(towardBot,0,"The route must open a door that swings toward the bot");
            }
        }
        [UnityTest]
        public IEnumerator GameplayRevisionContactIsDelayedOnceAndCancelledByStun()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7885, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
            var hunter = NetworkPlayerCharacter.LocalPlayer;
            hunter.SetLobbyReadyRpc(true);
            var match = MatchStateNetwork.Instance;
            var survivor = match.SpawnBotSurvivorServer();
            Assert.IsNotNull(survivor);
            survivor.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
            survivor.TeleportServer(hunter.transform.position + hunter.transform.forward * 1.4f, hunter.transform.eulerAngles.y + 180);
            Physics.SyncTransforms();
            int health = survivor.Health.Value;
            hunter.PerformPrimaryAttackServer();
            uint sequence = hunter.ActionState.Value.sequence;
            for (int i = 0; i < 10; i++) hunter.PerformPrimaryAttackServer();
            Assert.AreEqual(sequence, hunter.ActionState.Value.sequence, "Repeated input must not replace the active swing");
            yield return Until(() => hunter.ActionElapsed >= .10f, "Action clock did not advance through the wind-up");
            Assert.AreEqual(health, survivor.Health.Value, "Wind-up cannot cause immediate damage");
            yield return Until(() => hunter.ActionElapsed >= CombatTimeline.AxeContact + .02f, "Action clock did not reach the axe contact point");
            Assert.AreEqual(health - ProjectHollywood.Config.GameConfig.Instance.hunterMeleeDamage, survivor.Health.Value, "Contact must apply exactly one hit despite multiple colliders/input presses");
            yield return Until(() => !hunter.ActionBusy, "Axe swing did not finish recovery");
            Assert.AreEqual(health - ProjectHollywood.Config.GameConfig.Instance.hunterMeleeDamage, survivor.Health.Value, "Recovery cannot apply another hit");
            hunter.PerformPrimaryAttackServer();
            double cancelledStart = hunter.ActionState.Value.started;
            hunter.ApplyStunServer(.5f);
            hunter.PerformPrimaryAttackServer();
            Assert.IsFalse(hunter.ActionBusy, "Stun must reject new attacks");
            yield return Until(() => hunter.PresentationTime >= cancelledStart + .36f, "Server clock did not pass cancelled contact");
            Assert.AreEqual(health - ProjectHollywood.Config.GameConfig.Instance.hunterMeleeDamage, survivor.Health.Value, "A stunned attack cannot resolve a stale contact");
            Assert.IsFalse(hunter.ActionBusy);
            yield return Until(() => !hunter.IsStunned.Value, "Stun did not expire");
            hunter.SelectHunterEquipmentServer(HunterEquipment.OilGun);
            yield return Until(() => !hunter.ActionBusy, "Equip did not finish");
            yield return null;
            Assert.AreEqual(HunterEquipment.OilGun, hunter.ActiveHunterEquipment.Value);
            var gear = hunter.hunterVisualRoot.GetComponentsInChildren<Transform>(true);
            // Held models hang directly off the rig root (the gun's reservoir is itself a nested bottle model).
            Assert.AreEqual(1, gear.Count(t => t.parent == hunter.hunterVisualRoot.transform && t.gameObject.activeInHierarchy && (t.name == "Forged rescue axe" || t.name == "Slippin' & Slippin' — baby oil pressure gun" || t.name == "Slippin' & Slippin' oil bottle")));
            var door = Object.FindObjectsByType<DoorInteractable>().FirstOrDefault();
            Assert.IsNotNull(door);
            hunter.TeleportServer(door.transform.position + door.transform.forward * 1.5f, door.transform.eulerAngles.y);
            Assert.IsTrue(door.RequestOpenServer(hunter));
            Assert.IsTrue(door.RequestOpenServer(hunter));
            Assert.IsTrue(door.IsOpen.Value, "Repeating the AI open command must never close the door");
        }
    }
}
#endif
