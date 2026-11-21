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
        private IEnumerator StartCloudValidationMatch(int survivorCount)
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 18879, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Cloud validation host did not start");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance &&
                MatchStateNetwork.Instance.IsSpawned, "Cloud validation match did not load");
            ProjectHollywood.Progression.PlayerProgress.UseStore(new ProjectHollywood.Progression.MemoryProgressStore());
            var hunter = NetworkPlayerCharacter.LocalPlayer;
            hunter.GetComponent<HunterBotController>().enabled = false;
            hunter.SetLobbyReadyRpc(true);
            var match = MatchStateNetwork.Instance;
            for (int i = 0; i < survivorCount; i++)
            {
                var survivor = match.SpawnBotSurvivorServer();
                Assert.IsNotNull(survivor);
                survivor.GetComponent<SurvivorTactics>().enabled = false;
            }
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Cloud validation match did not begin");
            Assert.AreEqual(PlayerRole.Hunter, hunter.Role.Value);
        }

        [UnityTest]
        public IEnumerator CloudRematchKeepsAllFourSurvivorSpawnSlotsSeparate()
        {
            yield return StartCloudValidationMatch(4);
            var match = MatchStateNetwork.Instance;
            for (int cycle = 0; cycle < 2; cycle++)
            {
                match.EndMatchWithResultsServer(MatchWinReason.SurvivorsOutlastedTimer);
                match.TriggerRematchServer();
                Assert.AreEqual(MatchPhase.Countdown, match.Phase.Value);
                var survivors = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None)
                    .Where(p => p.IsSpawned && p.Role.Value == PlayerRole.Survivor).ToArray();
                Assert.AreEqual(4, survivors.Length);
                for (int i = 0; i < survivors.Length; i++)
                {
                    Assert.IsTrue(survivors[i].IsAlive.Value);
                    for (int j = i + 1; j < survivors.Length; j++)
                        Assert.Greater(Vector3.Distance(survivors[i].transform.position, survivors[j].transform.position),
                            .8f, "Rematch must not place two survivors in the same spawn slot");
                }
                match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Rematch did not resume playing");
            }
        }

        [UnityTest]
        public IEnumerator CloudHunterHearsSprintFootstepsThroughTheDivider()
        {
            yield return StartCloudValidationMatch(1);
            var hunter = NetworkPlayerCharacter.LocalPlayer;
            var survivor = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None)
                .Single(p => p.IsSpawned && p.Role.Value == PlayerRole.Survivor);
            hunter.IsBot.Value = true;
            hunter.TeleportServer(new Vector3(-4.5f, .1f, -.5f), 180);
            survivor.TeleportServer(new Vector3(-4.5f, .1f, 4.5f), 0);
            Physics.SyncTransforms();
            Assert.IsFalse(GameplayPhysics.HasLineOfSight(hunter.transform.position + Vector3.up * 1.35f,
                survivor.transform.position + Vector3.up, hunter.transform, survivor.transform));
            var brain = hunter.GetComponent<HunterBotController>();
            var memory = (HunterSearchMemory)typeof(HunterBotController).GetField("_memory",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(brain);
            brain.enabled = true;
            yield return null;
            Assert.IsFalse(memory.Leads.Any(lead => lead.source == HunterLeadSource.Footstep),
                "A standing survivor behind the wall must not create footsteps");
            // Ordinary server input moves a real controller away from the doorway, keeping sight blocked.
            survivor.SetBotInputServer(Vector2.left, 0, true);
            yield return Until(() => memory.Leads.Any(lead => lead.source == HunterLeadSource.Footstep),
                "A running survivor behind the wall never produced a heard footstep", 3f);
            survivor.SetBotInputServer(Vector2.zero, 0, false);
            Assert.IsTrue(memory.Leads.Any(lead => lead.subject == (long)survivor.NetworkObjectId &&
                lead.source == HunterLeadSource.Footstep));
        }

        [UnityTest]
        public IEnumerator CloudHunterInvestigatesTheHideSoundAndFindsTheSurvivor()
        {
            yield return StartCloudValidationMatch(1);
            var hunter = NetworkPlayerCharacter.LocalPlayer;
            var survivor = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None)
                .Single(p => p.IsSpawned && p.Role.Value == PlayerRole.Survivor);
            var spot = Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None)
                .First(s => s.spotDisplayName == "Test Wardrobe A");
            hunter.IsBot.Value = true;
            hunter.TeleportServer(spot.entryPoint.position + spot.transform.forward * 6f, spot.transform.eulerAngles.y);
            survivor.TeleportServer(spot.entryPoint.position, spot.transform.eulerAngles.y + 180f);
            Physics.SyncTransforms();
            var brain = hunter.GetComponent<HunterBotController>();
            brain.enabled = true;
            Assert.IsTrue(spot.CanInteract(survivor));
            spot.InteractServer(survivor);
            Assert.IsTrue(survivor.IsHidden.Value, "The survivor must already be hidden, so sight cannot find it");
            yield return Until(() => brain.State == HunterBrainState.Investigate || brain.State == HunterBrainState.Search,
                "Hunter ignored a nearby hiding sound", 5f);
            yield return Until(() => !survivor.IsHidden.Value,
                "Hunter heard the occupied wardrobe but failed to reach and search it", 18f);
            Assert.IsFalse(spot.IsOccupied.Value);
        }

        [UnityTest]
        public IEnumerator CloudDepartingCarrierDropsAReceiptThatAnotherSurvivorCanPickUp()
        {
            yield return StartCloudValidationMatch(2);
            var match = MatchStateNetwork.Instance;
            var survivors = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None)
                .Where(p => p.IsSpawned && p.Role.Value == PlayerRole.Survivor).ToArray();
            var carrier = survivors[0]; var receiver = survivors[1];
            carrier.TeleportServer(new Vector3(0, .1f, 10), 0);
            receiver.TeleportServer(new Vector3(5, .1f, 10), 0);
            match.ReceiptMode.Value = true;
            match.ReceiptsRequired.Value = 2;
            match.Receipts.Add(new ReceiptSlot { state = ReceiptState.Available, item = 0,
                carrier = ulong.MaxValue, position = carrier.transform.position });
            int slot = match.Receipts.Count - 1;
            Assert.IsTrue(match.CanGrabReceipt(carrier, slot));
            match.PhotographNowServer(carrier, slot);
            Assert.AreEqual(slot, carrier.CarriedReceipt.Value);
            Assert.AreEqual(ReceiptState.Carried, match.Receipts[slot].state);
            carrier.NetworkObject.Despawn(true);
            yield return null;
            Assert.AreEqual(ReceiptState.Available, match.Receipts[slot].state,
                "An objective must not remain attached to a despawned carrier");
            Assert.AreEqual(ulong.MaxValue, match.Receipts[slot].carrier);
            receiver.TeleportServer(match.Receipts[slot].position + Vector3.right, 0);
            Assert.IsTrue(match.CanGrabReceipt(receiver, slot));
            match.PhotographNowServer(receiver, slot);
            Assert.AreEqual(slot, receiver.CarriedReceipt.Value);
            Assert.AreEqual(receiver.NetworkObjectId, match.Receipts[slot].carrier);
        }

        [UnityTest]
        public IEnumerator CloudGuestsAndDiddyCanKillNpcsWithoutBreakingWeapons()
        {
            yield return StartCloudValidationMatch(1);
            var match = MatchStateNetwork.Instance;
            var hunter = NetworkPlayerCharacter.LocalPlayer;
            var survivor = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None)
                .Single(p => p.IsSpawned && p.Role.Value == PlayerRole.Survivor);
            var tactics = survivor.GetComponent<SurvivorTactics>();
            if (tactics != null) tactics.enabled = false;
            Vector3 open = FindOpenSpot(hunter.transform.position, out _);
            hunter.TeleportServer(open + new Vector3(-2f, .05f, -1.5f), 0f);
            survivor.TeleportServer(open + Vector3.up * .05f, 0f);

            // Fast-food style setup inside open space: a 1.0m counter between the survivor and cashier NPC, another NPC for
            // Spatula/Freeze, one NPC behind a full 2.6m wall (must NOT be hit), and one NPC near Diddy for his axe.
            var counter = GameObject.CreatePrimitive(PrimitiveType.Cube);
            counter.name = "FastFoodCounter";
            counter.transform.position = open + new Vector3(0f, .5f, 1.15f);
            counter.transform.localScale = new Vector3(2.2f, 1.0f, .4f);

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "SolidWall";
            wall.transform.position = open + new Vector3(-2.5f, 1.3f, 1.15f);
            wall.transform.localScale = new Vector3(1.6f, 2.6f, .4f);

            AmbientNpc MakeNpc(string name, Vector3 pos)
            {
                var go = new GameObject(name);
                go.transform.position = pos;
                return go.AddComponent<AmbientNpc>();
            }
            var cashier = MakeNpc("Combover cashier (test)", open + new Vector3(0f, .05f, 2.15f));
            var bystander = MakeNpc("Party guest (test)", open + new Vector3(2.5f, .05f, 2.0f));
            var frozenTarget = MakeNpc("Crowd dancer (test)", open + new Vector3(2.5f, .05f, 4.2f));
            var walledNpc = MakeNpc("Behind wall (test)", open + new Vector3(-2.5f, .05f, 2.0f));
            var diddyNpc = MakeNpc("Diddy victim (test)", open + new Vector3(-2f, .05f, 0.3f));
            Physics.SyncTransforms();

            try
            {
                // 1. Survivor with a 1-durability Baseball Bat kills the fast-food cashier across the counter without damaging the bat.
                survivor.BatDurability.Value = 1;
                survivor.EquippedSurvivorWeapon.Value = SurvivorWeapon.Bat;
                yield return null;
                survivor.PerformPrimaryAttackServer();
                yield return Until(() => HangoutNpcs.IsDown(cashier), "Survivor with a bat could not kill NPC across counter", 2f);
                Assert.AreEqual(1, survivor.BatDurability.Value, "Killing an NPC must not damage BatDurability");
                Assert.IsFalse(HangoutNpcs.IsDown(walledNpc), "Solid walls must still block NPC melee hits");

                // 2. NPC behind a full wall cannot be hit directly through it.
                survivor.TeleportServer(open + new Vector3(-2.5f, .05f, 0f), 0f);
                Physics.SyncTransforms();
                yield return Until(() => !survivor.ActionBusy, "bat swing did not finish", 2f);
                yield return new WaitForSecondsRealtime(1.0f);
                survivor.PerformPrimaryAttackServer();
                yield return Until(() => !survivor.ActionBusy, "walled swing did not finish", 2f);
                Assert.IsFalse(HangoutNpcs.IsDown(walledNpc), "NPC behind a full wall must stay alive");

                // 3. Survivor with a Spatula kills an NPC with zero SpatulaDurability loss.
                survivor.BatDurability.Value = 0;
                survivor.SpatulaDurability.Value = UniqueItemRules.SpatulaHits;
                survivor.TeleportServer(open + new Vector3(2.5f, .05f, 0f), 0f);
                Physics.SyncTransforms();
                yield return new WaitForSecondsRealtime(1.0f);
                survivor.PerformPrimaryAttackServer();
                yield return Until(() => HangoutNpcs.IsDown(bystander), "Survivor with a spatula could not kill NPC", 2f);
                Assert.AreEqual(UniqueItemRules.SpatulaHits, survivor.SpatulaDurability.Value, "Killing an NPC must not damage SpatulaDurability");

                // 4. Survivor with a Freeze Ray shoots an NPC and keeps their charge.
                survivor.FreezeCharges.Value = 2;
                survivor.FreezeFireCooldown.Value = 0f;
                survivor.TeleportServer(open + new Vector3(2.5f, .05f, 0f), 0f);
                Physics.SyncTransforms();
                yield return Until(() => !survivor.ActionBusy, "spatula swing did not finish", 2f);
                survivor.PerformSurvivorRayServer(false, 0f, 0f);
                yield return Until(() => HangoutNpcs.IsDown(frozenTarget), "Freeze ray did not drop NPC", 2f);
                Assert.AreEqual(2, survivor.FreezeCharges.Value, "Shooting an NPC must refund Freeze Ray charges");

                // 5. Diddy kills an NPC with his axe.
                hunter.PerformPrimaryAttackServer();
                yield return Until(() => HangoutNpcs.IsDown(diddyNpc), "Diddy's axe did not kill NPC", 2f);

                // 6. Match reset revives killed NPCs.
                match.HangoutNpcsDown.Value = match.HangoutNpcsDown.Value;
                match.SendMessage("ResetHangoutNpcsServer", SendMessageOptions.DontRequireReceiver);
                yield return null;
                Assert.IsFalse(HangoutNpcs.IsDown(cashier), "New match reset should restore killed NPCs");
            }
            finally
            {
                if (counter) Object.Destroy(counter);
                if (wall) Object.Destroy(wall);
                foreach (var n in new[] { cashier, bystander, frozenTarget, walledNpc, diddyNpc })
                    if (n) Object.Destroy(n.gameObject);
            }
        }
    }
}
#endif
