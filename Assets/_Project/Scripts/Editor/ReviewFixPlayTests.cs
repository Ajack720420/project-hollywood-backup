#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // The 2026-11-01 review findings, each checked in a hosted Detroit match: reconnecting keeps a guest's place in the
    // 360 Deal and Diddy's cloak as it was, the finishing blow stops at walls, the freeze/time guns hit what the crosshair
    // is on, a rejoin keeps its stats and dare, and a new match frees every door.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Timeout(900000)]
        public IEnumerator ReviewFixesReconnectFinisherAimDoors()
        {
            yield return StartExpandedMatch(7923);
            var match = MatchStateNetwork.Instance;
            var cfg = GameConfig.Instance;
            var diddy = NetworkPlayerCharacter.LocalPlayer; var guest = BotSurvivor();
            guest.GetComponent<SurvivorTactics>().enabled = false;
            var helper = match.SpawnBotSurvivorServer(); Assert.IsNotNull(helper);
            helper.GetComponent<SurvivorTactics>().enabled = false;
            Assert.IsTrue(match.DealActive, "the 360 Deal is on in a receipts match");
            Vector3 court = FloorAt(new Vector3(103, 0, -14));
            helper.TeleportServer(court + Vector3.left * 9f, 90f);

            // 1. A wall between Diddy and a guest on the floor: the finishing swing can't reach them.
            guest.TeleportServer(court, 0); diddy.TeleportServer(court + Vector3.back * 1.6f, 0); yield return GameFrames(3);
            guest.DownServer(diddy.OwnerClientId); yield return GameSeconds(DealRules.FallSeconds + .2f);
            Assert.IsTrue(guest.IsDowned && !guest.IsFalling, "guest down");
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = court + Vector3.back * .75f + Vector3.up * 1.5f;
            wall.transform.localScale = new Vector3(4f, 3f, .2f);
            Physics.SyncTransforms(); yield return GameFrames(2);
            diddy.PerformPrimaryAttackServer(); yield return GameSeconds(.9f);
            Object.Destroy(wall);
            Assert.IsTrue(guest.IsAlive.Value && guest.IsDowned, $"finished through a wall: alive {guest.IsAlive.Value} downed {guest.IsDowned}");
            yield return GameSeconds(cfg.hunterMeleeCooldown + .3f);

            // 2. Reconnecting while down: still down, with the same time left.
            var deadline = guest.Deal.Value.deadline;
            guest.RestoreRecoveryStateServer(guest.CaptureRecoveryState()); yield return GameFrames(2);
            Assert.IsTrue(guest.IsDowned && guest.IsAlive.Value, $"down after reconnect: stage {guest.DealStage}");
            Assert.AreEqual(deadline, guest.Deal.Value.deadline, .01, "same time to get up");

            // 3. In Diddy's arms: back in his arms.
            diddy.TeleportServer(guest.transform.position + Vector3.back * 1.2f, 0); yield return GameFrames(3);
            Assert.IsTrue(diddy.TryPickUpGuestServer(guest), "pick up");
            guest.RestoreRecoveryStateServer(guest.CaptureRecoveryState()); yield return GameFrames(2);
            Assert.IsTrue(guest.IsCarried && diddy.CarriedGuest.Value == guest.NetworkObjectId,
                $"carried after reconnect: stage {guest.DealStage} carrying {diddy.CarriedGuest.Value}");

            // 4. At a signing table: back at the same table, the contract still running.
            int table = match.NearestFreeTable(court, float.PositiveInfinity);
            var slot = match.DealTables[table];
            Vector3 front = slot.position + Quaternion.Euler(0f, slot.yaw, 0f) * Vector3.forward * 1.3f;
            if (UnityEngine.AI.NavMesh.SamplePosition(front, out var frontHit, 2f, UnityEngine.AI.NavMesh.AllAreas)) front = frontHit.position;
            diddy.TeleportServer(front, slot.yaw + 180f); yield return GameFrames(4);
            Assert.IsTrue(diddy.TryPlaceOnTableServer(table), "sit down at a table");
            deadline = guest.Deal.Value.deadline;
            guest.RestoreRecoveryStateServer(guest.CaptureRecoveryState()); yield return GameFrames(2);
            Assert.IsTrue(guest.IsTabled && guest.DealTable == table && match.DealTables[table].occupant == guest.NetworkObjectId,
                $"tabled after reconnect: stage {guest.DealStage} table {guest.DealTable}");
            Assert.AreEqual(deadline, guest.Deal.Value.deadline, .01, "same contract time");
            Assert.AreEqual(1, guest.Deal.Value.strikes, "the strike stands");

            // 5. Signed: still Diddy's traitor, with the oil left.
            guest.ResetForMatchServer(PlayerRole.Survivor, court, 0); yield return GameFrames(2);
            Assert.IsTrue(match.TableFree(table) && !guest.IsDealt, "cleared off the table");
            guest.IsTraitor.Value = true; guest.TraitorOil.Value = 2;
            guest.RestoreRecoveryStateServer(guest.CaptureRecoveryState()); yield return GameFrames(2);
            Assert.IsTrue(guest.IsTraitor.Value && guest.TraitorOil.Value == 2, $"traitor after reconnect: {guest.IsTraitor.Value} oil {guest.TraitorOil.Value}");
            guest.IsTraitor.Value = false; guest.TraitorOil.Value = 0;

            // 6. The shades: a charged meter with invisibility off stays off; switched on stays on.
            diddy.TeleportServer(court + Vector3.forward * 7f, 180f); yield return GameFrames(2);
            diddy.HasShades.Value = true; diddy.CloakRemaining.Value = DiddyPowerRules.CloakMaxSeconds; diddy.IsCloaked.Value = false;
            diddy.RestoreRecoveryStateServer(diddy.CaptureRecoveryState()); yield return GameFrames(1);
            Assert.IsFalse(diddy.IsCloaked.Value, "a charged meter doesn't switch invisibility on");
            Assert.AreEqual(DiddyPowerRules.CloakMaxSeconds, diddy.CloakRemaining.Value, .5f, "the meter is kept");
            diddy.IsCloaked.Value = true;
            diddy.RestoreRecoveryStateServer(diddy.CaptureRecoveryState()); yield return GameFrames(1);
            Assert.IsTrue(diddy.IsCloaked.Value, "invisibility that was on stays on");
            diddy.IsCloaked.Value = false; diddy.CloakRemaining.Value = 0f;

            // 7. The freeze ray goes where the crosshair is, not straight off the body: Diddy stands 20 degrees off to the side.
            guest.TeleportServer(court, 0f);
            Vector3 side = FloorAt(court + Quaternion.Euler(0f, 20f, 0f) * Vector3.forward * 7f);
            diddy.TeleportServer(side, 180f); yield return GameFrames(3);
            diddy.FreezeImmunityRemaining.Value = 0f; diddy.FrozenRemaining.Value = 0f;
            guest.FreezeCharges.Value = 2; guest.FreezeFireCooldown.Value = 0f;
            guest.PerformSurvivorRayAtServer(false, diddy.transform.position + Vector3.up * 1.1f);
            yield return Within(() => diddy.FrozenRemaining.Value > 0f, 2f);
            Assert.Greater(diddy.FrozenRemaining.Value, 0f, "aimed at Diddy off to the side, the freeze ray lands");
            yield return Within(() => diddy.FrozenRemaining.Value <= 0f && !guest.ActionBusy, YNArsenalRules.FreezeSeconds + 2f);
            diddy.IsStunned.Value = false; diddy.StunRemaining.Value = 0f;

            // 8. Rejoining on a new connection id keeps the stats and the dare.
            match.ReportDiddyStunServer(guest, "BASEBALL BAT");
            var transfer = typeof(MatchStateNetwork).GetMethod("TransferSessionProgressServer", BindingFlags.Instance | BindingFlags.NonPublic);
            var stats = (System.Collections.IDictionary)typeof(MatchStateNetwork).GetField("_stats", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(match);
            ulong oldId = guest.SessionClientId;
            Assert.IsTrue(stats.Contains(oldId), "the stun is counted");
            transfer.Invoke(match, new object[] { oldId, helper });
            Assert.IsFalse(stats.Contains(oldId), "nothing left under the old id");
            Assert.IsTrue(stats.Contains(helper.SessionClientId), "the stun moved to the new id");
            match.AssignDareServer(diddy, DiddyDare.Speedrun);
            transfer.Invoke(match, new object[] { diddy.SessionClientId, helper });
            Assert.AreEqual(DiddyDare.Speedrun, match.DareOf(helper), "the dare moved to the new id");

            // 9. The finishing blow with nothing in the way still lands.
            guest.TeleportServer(court, 0); diddy.TeleportServer(court + Vector3.back * 1.6f, 0); yield return GameFrames(3);
            guest.DownServer(diddy.OwnerClientId); yield return GameSeconds(DealRules.FallSeconds + .2f);
            yield return GameSeconds(cfg.hunterMeleeCooldown);
            diddy.PerformPrimaryAttackServer(); yield return GameSeconds(.9f);
            Assert.IsFalse(guest.IsAlive.Value, $"finished in the open: alive {guest.IsAlive.Value} downed {guest.IsDowned}");

            // 10. A new match frees every door: no brace, jam, lockdown or brace cooldown carried over.
            var door = Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None).First(d => d.IsSpawned && d.OutsideHouse != null);
            double now = diddy.PresentationTime;
            door.BracedUntil.Value = now + 30; door.JammedUntil.Value = now + 30; door.LockedUntil.Value = now + 30;
            var braceReady = typeof(DoorInteractable).GetField("_braceReadyAt", BindingFlags.Instance | BindingFlags.NonPublic);
            braceReady.SetValue(door, now + 60);
            typeof(MatchStateNetwork).GetMethod("ResetWorldInteractablesServer", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(match, null);
            Assert.IsTrue(door.BracedUntil.Value == 0 && door.JammedUntil.Value == 0 && door.LockedUntil.Value == 0 && (double)braceReady.GetValue(door) == 0,
                $"door after reset: braced {door.BracedUntil.Value} jammed {door.JammedUntil.Value} locked {door.LockedUntil.Value} ready {braceReady.GetValue(door)}");
        }
    }
}
#endif
