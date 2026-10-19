#if UNITY_EDITOR
using System.Collections;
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
        [UnityTest]
        public IEnumerator GameplayRevisionPhysicalRouteEntersEachHome()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7885, "DetroitNeighborhood");
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success,host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned,"Neighborhood did not load");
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
            Assert.AreEqual(health - 25, survivor.Health.Value, "Contact must apply exactly one hit despite multiple colliders/input presses");
            yield return Until(() => !hunter.ActionBusy, "Axe swing did not finish recovery");
            Assert.AreEqual(health - 25, survivor.Health.Value, "Recovery cannot apply another hit");
            hunter.PerformPrimaryAttackServer();
            double cancelledStart = hunter.ActionState.Value.started;
            hunter.ApplyStunServer(.5f);
            hunter.PerformPrimaryAttackServer();
            Assert.IsFalse(hunter.ActionBusy, "Stun must reject new attacks");
            yield return Until(() => hunter.PresentationTime >= cancelledStart + .36f, "Server clock did not pass cancelled contact");
            Assert.AreEqual(health - 25, survivor.Health.Value, "A stunned attack cannot resolve a stale contact");
            Assert.IsFalse(hunter.ActionBusy);
            yield return Until(() => !hunter.IsStunned.Value, "Stun did not expire");
            hunter.SelectHunterEquipmentServer(HunterEquipment.OilGun);
            yield return Until(() => !hunter.ActionBusy, "Equip did not finish");
            yield return null;
            Assert.AreEqual(HunterEquipment.OilGun, hunter.ActiveHunterEquipment.Value);
            var gear = hunter.hunterVisualRoot.GetComponentsInChildren<Transform>(true);
            Assert.AreEqual(1, gear.Count(t => t.gameObject.activeInHierarchy && (t.name == "Hunter Axe" || t.name == "Baby Oil Pressure Gun" || t.name == "Held oil throwable")));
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
