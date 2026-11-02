#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // The 2026-11-01 bug sweep, in a hosted Detroit match: someone joining mid-match doesn't change anyone's character;
    // nothing in the 360 Deal reaches through a wall (pick-up, help-up, the traitor's trip) and a guest put down by a wall
    // lands on Diddy's side of it; a reconnect keeps a guest's gadget, decoys, soda, character and escape.
    public sealed partial class ControllerMenuPlayTests
    {
        static GameObject TestWall(Vector3 centre, Vector3 size)
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "Sweep test wall";
            wall.transform.position = centre; wall.transform.localScale = size;
            Physics.SyncTransforms();
            return wall;
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator SweepLooksWallsAndReconnect()
        {
            yield return StartExpandedMatch(7931);
            var match = MatchStateNetwork.Instance;
            var diddy = NetworkPlayerCharacter.LocalPlayer; var guest = BotSurvivor();
            guest.GetComponent<SurvivorTactics>().enabled = false;
            Assert.IsTrue(match.DealActive, "the 360 Deal is on in a receipts match");

            // 1. Someone joins mid-match: the guests already playing keep their characters.
            guest.SetSurvivorLookServer(3);
            var helper = match.SpawnBotSurvivorServer(); Assert.IsNotNull(helper);
            helper.GetComponent<SurvivorTactics>().enabled = false;
            yield return GameFrames(2);
            Assert.AreEqual(3, guest.SurvivorLook.Value, "a guest keeps their character when someone joins mid-match");
            Assert.AreNotEqual(3, helper.SurvivorLook.Value, "the newcomer is handed a free character");

            Vector3 court = FloorAt(new Vector3(103, 0, -14));
            helper.TeleportServer(court + Vector3.left * 9f, 90f);

            // 2. Pick-up and help-up don't reach through a wall.
            guest.TeleportServer(court, 0); diddy.TeleportServer(court + Vector3.back * 1.3f, 0); yield return GameFrames(3);
            guest.DownServer(diddy.OwnerClientId); yield return GameSeconds(DealRules.FallSeconds + .2f);
            var wall = TestWall(court + Vector3.back * .65f + Vector3.up * 1.5f, new Vector3(4f, 3f, .15f));
            yield return GameFrames(2);
            Assert.IsFalse(diddy.TryPickUpGuestServer(guest), "picked up through a wall");
            helper.TeleportServer(court + Vector3.back * 1.3f, 0f); diddy.TeleportServer(court + Vector3.back * 6f, 0); yield return GameFrames(3);
            Assert.IsFalse(helper.TryHelpUpServer(guest), "helped up through a wall");
            Object.Destroy(wall); yield return GameFrames(2);
            Assert.IsTrue(helper.TryHelpUpServer(guest), "help up with nothing in the way");
            yield return GameSeconds(DealRules.HelpUpSeconds + .3f);
            Assert.IsFalse(guest.IsDealt, "helped up");
            yield return GameSeconds(DealRules.RiseGraceSeconds);

            // 3. The traitor's trip doesn't reach through a wall either.
            helper.IsTraitor.Value = true;
            helper.TeleportServer(court + Vector3.back * 1.2f, 0f); guest.TeleportServer(court, 0f); yield return GameFrames(3);
            wall = TestWall(court + Vector3.back * .6f + Vector3.up * 1.5f, new Vector3(4f, 3f, .15f));
            yield return GameFrames(2);
            Assert.IsFalse(helper.TryTraitorTripServer(false), "tripped through a wall");
            Object.Destroy(wall); yield return GameFrames(2);
            Assert.IsTrue(helper.TryTraitorTripServer(false), "trip with nothing in the way");
            helper.IsTraitor.Value = false;
            yield return GameSeconds(3f);

            // 4. Put down beside a wall: the guest lands on Diddy's side of it, not in the next room.
            guest.TeleportServer(court, 0); diddy.TeleportServer(court + Vector3.back * 1.3f, 0); yield return GameFrames(3);
            if (!guest.IsDowned) { guest.DownServer(diddy.OwnerClientId); yield return GameSeconds(DealRules.FallSeconds + .2f); }
            Assert.IsTrue(guest.IsDowned, "guest down for the carry");
            diddy.TeleportServer(guest.transform.position + Vector3.back * 1.2f, 0); yield return GameFrames(3);
            Assert.IsTrue(diddy.TryPickUpGuestServer(guest), "pick up");
            diddy.TeleportServer(court + Vector3.forward * 4f, 0f); yield return GameFrames(3);
            float wallX = diddy.transform.position.x + .3f;
            wall = TestWall(new Vector3(wallX, diddy.transform.position.y + 1.5f, diddy.transform.position.z), new Vector3(.1f, 3f, 4f));
            yield return GameFrames(2);
            diddy.DropCarriedGuestServer(false); yield return GameFrames(2);
            Object.Destroy(wall);
            Assert.Less(guest.transform.position.x, wallX, $"put down on the far side of the wall: guest x {guest.transform.position.x:F2}, wall x {wallX:F2}");
            yield return GameSeconds(.5f);

            // 5. A reconnect keeps the gadget, the decoys, the soda and the character.
            guest.ResetForMatchServer(PlayerRole.Survivor, court, 0); yield return GameFrames(2);
            guest.SetSurvivorLookServer(3);
            guest.HeldGadget.Value = Gadget.AirHorn; guest.GadgetCharges.Value = 2; guest.Decoys.Value = 1; guest.SodaCount.Value = 1;
            guest.RestoreRecoveryStateServer(guest.CaptureRecoveryState()); yield return GameFrames(2);
            Assert.AreEqual(Gadget.AirHorn, guest.HeldGadget.Value, "gadget kept");
            Assert.AreEqual(2, guest.GadgetCharges.Value, "gadget charges kept");
            Assert.AreEqual(1, guest.Decoys.Value, "decoys not refilled");
            Assert.AreEqual(1, guest.SodaCount.Value, "soda kept");
            Assert.AreEqual(3, guest.SurvivorLook.Value, "character kept");

            // 6. A guest who got out and drops out is still out, not counted as caught.
            helper.MarkEscapedServer(court + Vector3.left * 20f); yield return GameFrames(2);
            Assert.IsTrue(helper.HasEscaped.Value && !helper.IsAlive.Value, "escaped");
            helper.RestoreRecoveryStateServer(helper.CaptureRecoveryState()); yield return GameFrames(2);
            Assert.IsTrue(helper.HasEscaped.Value && !helper.IsAlive.Value, $"escape kept after reconnect: escaped {helper.HasEscaped.Value} alive {helper.IsAlive.Value}");
            Assert.IsTrue(match.IsEscaped(helper.SessionClientId), "the results still count them as out");

            // 7. A subpoena thrown with the crosshair on Diddy lands close up too: the crosshair is over the right shoulder,
            // so he stands .58 m right of the body's own line (11 degrees at 3 m, past the subpoena's 9).
            guest.TeleportServer(court, 0f);
            diddy.TeleportServer(FloorAt(court + new Vector3(.58f, 0f, 3f)), 180f); yield return GameFrames(3);
            diddy.IsStunned.Value = false; diddy.StunRemaining.Value = 0f;
            guest.HeldGadget.Value = Gadget.Subpoena; guest.GadgetCharges.Value = 1;
            guest.PerformGadgetAtServer(diddy.transform.position + Vector3.up * 1.2f);
            yield return Within(() => diddy.IsStunned.Value, 2f);
            Assert.IsTrue(diddy.IsStunned.Value, "a subpoena thrown with the crosshair on Diddy lands");

            // 8. Once the match is over, a contract left running doesn't sign on the results screen. (Someone has to be left
            // standing, or the deal's "nobody left standing" rule finishes the guest on the floor at once.)
            var bystander = match.SpawnBotSurvivorServer(); Assert.IsNotNull(bystander);
            bystander.GetComponent<SurvivorTactics>().enabled = false;
            bystander.TeleportServer(court + Vector3.left * 12f, 90f);
            diddy.IsStunned.Value = false; diddy.StunRemaining.Value = 0f;
            guest.TeleportServer(court, 0); diddy.TeleportServer(court + Vector3.back * 1.3f, 0); yield return GameFrames(3);
            guest.DownServer(diddy.OwnerClientId); yield return GameSeconds(DealRules.FallSeconds + .2f);
            diddy.TeleportServer(guest.transform.position + Vector3.back * 1.2f, 0); yield return GameFrames(3);
            Assert.IsTrue(diddy.TryPickUpGuestServer(guest), "pick up for the table");
            int table = match.NearestFreeTable(court, float.PositiveInfinity);
            var slot = match.DealTables[table];
            Vector3 front = slot.position + Quaternion.Euler(0f, slot.yaw, 0f) * Vector3.forward * 1.3f;
            if (UnityEngine.AI.NavMesh.SamplePosition(front, out var frontHit, 2f, UnityEngine.AI.NavMesh.AllAreas)) front = frontHit.position;
            diddy.TeleportServer(front, slot.yaw + 180f); yield return GameFrames(4);
            Assert.IsTrue(diddy.TryPlaceOnTableServer(table), "sit down at a table");
            SetDealDeadline(guest, .5f);
            match.EndMatchWithResultsServer(MatchWinReason.PartyNeverEnds);
            yield return GameSeconds(1.2f);
            Assert.IsTrue(guest.IsTabled && !guest.IsTraitor.Value, $"signed on the results screen: stage {guest.DealStage} traitor {guest.IsTraitor.Value}");
        }
    }
}
#endif
