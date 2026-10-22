#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // The 360 Deal in a hosted Detroit match: the whole loop on the host's real systems (bots switched off so the test
    // drives every step), ending with the rule that signs everyone when nobody is left standing.
    public sealed partial class ControllerMenuPlayTests
    {
        static void SetDealDeadline(NetworkPlayerCharacter guest, float fromNow)
        {
            var deal = guest.Deal.Value; deal.deadline = guest.PresentationTime + fromNow; guest.Deal.Value = deal;
        }

        static IEnumerator Within(System.Func<bool> ready, float seconds)
        {
            float until = Time.time + seconds;
            yield return new WaitUntil(() => ready() || Time.time > until);
        }

        // In front of table i (the side across the desk from the chair), where Diddy stands to sit someone down.
        static Vector3 FrontOfTable(MatchStateNetwork match, int i)
        {
            var slot = match.DealTables[i];
            Vector3 front = slot.position + Quaternion.Euler(0f, slot.yaw, 0f) * Vector3.forward * 1.3f;
            return UnityEngine.AI.NavMesh.SamplePosition(front, out var hit, 2f, UnityEngine.AI.NavMesh.AllAreas) ? hit.position : slot.position;
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator TheDealDownsCarriesSignsAndFrees()
        {
            yield return StartExpandedMatch(7911);
            var match = MatchStateNetwork.Instance;
            var diddy = NetworkPlayerCharacter.LocalPlayer; var guest = BotSurvivor();
            var helper = match.SpawnBotSurvivorServer(); Assert.IsNotNull(helper);
            helper.GetComponent<SurvivorTactics>().enabled = false;
            var log = new List<string>();
            Assert.IsTrue(match.DealActive, "the 360 Deal is on in a receipts match");
            log.Add($"tables: {match.DealTables.Count} of {DealRules.Tables.Length} — " + string.Join(", ", Enumerable.Range(0, match.DealTables.Count).Select(match.TableLabel)));
            Assert.GreaterOrEqual(match.DealTables.Count, DealRules.Tables.Length - 1, log[0]);

            Vector3 court = FloorAt(new Vector3(103, 0, -14));
            helper.TeleportServer(court + Vector3.left * 8f, 90f);

            // The finishing swing puts them on the floor, alive.
            guest.TeleportServer(court, 0); diddy.TeleportServer(court + Vector3.back * 1.3f, 0); yield return GameFrames(3);
            guest.Health.Value = 50;
            diddy.PerformPrimaryAttackServer();
            yield return Within(() => guest.IsDowned, 2f);
            Assert.IsTrue(guest.IsDowned && guest.IsAlive.Value && guest.Health.Value == 0, $"downed {guest.IsDowned} alive {guest.IsAlive.Value} health {guest.Health.Value}");
            Assert.IsFalse(guest.CanActServer, "a downed guest can't act");
            yield return GameSeconds(DealRules.FallSeconds + .2f);

            // They crawl, slowly.
            Vector3 before = guest.transform.position;
            guest.SetBotInputServer(Vector2.up, 0f, false); yield return GameSeconds(1f); guest.SetBotInputServer(Vector2.zero, 0f, false);
            float crawled = Vector3.Distance(before, guest.transform.position);
            log.Add($"crawled {crawled:F2} m in 1 s");
            Assert.IsTrue(crawled > .2f && crawled < 1.1f, log[log.Count - 1]);

            // Diddy picks them up; his hands are full.
            diddy.TeleportServer(guest.transform.position + Vector3.back * 1.2f, 0); yield return GameFrames(3);
            Assert.IsTrue(diddy.TryPickUpGuestServer(guest), "pick up");
            Assert.IsTrue(guest.IsCarried && diddy.IsCarryingGuest);
            diddy.PerformPrimaryAttackServer();
            Assert.IsFalse(diddy.ActionBusy, "no swinging with a guest in his arms");
            diddy.TeleportServer(court + Vector3.right * 5f, 90f); yield return GameFrames(4);
            float carried = Vector3.Distance(guest.transform.position, diddy.transform.TransformPoint(DealRules.CarryOffset));
            Assert.Less(carried, .6f, $"the guest stays in his arms ({carried:F2} m off)");
            // Once the lift is over, his hands are under their back and knees, not hovering in a box-carry pose.
            yield return GameSeconds(1f);
            Assert.Less(DealCarryPresenter.HandGap, .2f, $"Diddy's hands are {DealCarryPresenter.HandGap:F2} m off the guest");

            // Sat down at the nearest table: a contract starts.
            int table = match.NearestFreeTable(court, float.PositiveInfinity);
            diddy.TeleportServer(FrontOfTable(match, table), match.DealTables[table].yaw + 180f); yield return GameFrames(4);
            Assert.IsTrue(diddy.TryPlaceOnTableServer(table), $"sit down at {match.TableLabel(table)}");
            Assert.IsTrue(guest.IsTabled && guest.DealTable == table && guest.Deal.Value.strikes == 1 && !match.TableFree(table) && !diddy.IsCarryingGuest);
            Assert.AreEqual(DealRules.SignSeconds, guest.DealRemaining, 1f);

            // A teammate tears it up: back on their feet, half health, the table free again.
            diddy.TeleportServer(court, 0);
            helper.TeleportServer(FrontOfTable(match, table), 0); yield return GameFrames(4);
            Assert.IsTrue(helper.TryFreeFromTableServer(guest), "tear up the contract");
            Assert.IsTrue(helper.IsDealAssisting && helper.DealAssistTarget == guest);
            yield return GameSeconds(DealRules.FreeSeconds + .3f);
            log.Add($"freed: dealt {guest.IsDealt} health {guest.Health.Value} table free {match.TableFree(table)} helper still busy {helper.IsDealAssisting}");
            Assert.IsTrue(!guest.IsDealt && guest.Health.Value == DealRules.RescuedHealth && match.TableFree(table) && !helper.IsDealAssisting, log[log.Count - 1]);

            // A stun on Diddy while he carries someone drops them on their feet.
            guest.TeleportServer(court, 0); diddy.TeleportServer(court + Vector3.back * 1.2f, 0); yield return GameFrames(3);
            guest.DownServer(diddy.OwnerClientId); yield return GameSeconds(DealRules.FallSeconds + .1f);
            Assert.IsTrue(diddy.TryPickUpGuestServer(guest));
            diddy.ApplyStunServer(2f); yield return GameFrames(3);
            Assert.IsTrue(!guest.IsDealt && !diddy.IsCarryingGuest, $"stun drop: dealt {guest.IsDealt} carrying {diddy.IsCarryingGuest}");
            diddy.IsStunned.Value = false; diddy.StunRemaining.Value = 0;

            // A teammate kneels and helps them up.
            guest.TeleportServer(court, 0); yield return GameFrames(2);
            guest.DownServer(diddy.OwnerClientId); yield return GameSeconds(DealRules.FallSeconds + .1f);
            helper.TeleportServer(guest.transform.position + Vector3.left * 1.1f, 90f); yield return GameFrames(3);
            Assert.IsTrue(helper.TryHelpUpServer(guest), "help up");
            yield return GameSeconds(DealRules.HelpUpSeconds + .3f);
            Assert.IsFalse(guest.IsDealt, "helped up");
            yield return GameSeconds(DealRules.GetUpSeconds);

            // Wriggling free staggers him; left alone on the floor they come to on their own.
            guest.DownServer(diddy.OwnerClientId); yield return GameSeconds(DealRules.FallSeconds + .1f);
            diddy.TeleportServer(guest.transform.position + Vector3.back * 1.2f, 0); yield return GameFrames(3);
            Assert.IsTrue(diddy.TryPickUpGuestServer(guest));
            SetDealDeadline(guest, .3f); yield return GameSeconds(.6f);
            Assert.IsTrue(!guest.IsDealt && diddy.IsStunned.Value, $"wriggled free: dealt {guest.IsDealt}, Diddy stunned {diddy.IsStunned.Value}");
            diddy.IsStunned.Value = false; diddy.StunRemaining.Value = 0;
            guest.DownServer(diddy.OwnerClientId); yield return GameSeconds(DealRules.FallSeconds + .1f);
            SetDealDeadline(guest, .3f); yield return GameSeconds(.6f);
            Assert.IsFalse(guest.IsDealt, "came to on their own");
            // Still getting up: a finishing swing lands but can't put them straight back down; it leaves them on 1 health.
            Assert.IsTrue(guest.JustRose, "just rose");
            guest.Health.Value = 1; double hitBefore = guest.HitReactionAt.Value;
            diddy.TeleportServer(guest.transform.position - guest.transform.forward * 1.3f, guest.transform.eulerAngles.y); yield return GameFrames(2);
            diddy.PerformPrimaryAttackServer(); yield return GameSeconds(.6f);
            log.Add($"swing while rising: hit {guest.HitReactionAt.Value > hitBefore} dealt {guest.IsDealt} alive {guest.IsAlive.Value} health {guest.Health.Value}");
            Assert.IsTrue(guest.HitReactionAt.Value > hitBefore && !guest.IsDealt && guest.IsAlive.Value && guest.Health.Value == 1, log[log.Count - 1]);
            yield return GameSeconds(DealRules.GetUpSeconds);

            // The second time at a table, they sign.
            guest.DownServer(diddy.OwnerClientId); yield return GameSeconds(DealRules.FallSeconds + .1f);
            diddy.TeleportServer(guest.transform.position + Vector3.back * 1.2f, 0); yield return GameFrames(3);
            Assert.IsTrue(diddy.TryPickUpGuestServer(guest));
            diddy.TeleportServer(FrontOfTable(match, table), match.DealTables[table].yaw + 180f); yield return GameFrames(4);
            Assert.IsTrue(diddy.TryPlaceOnTableServer(table));
            Assert.AreEqual(2, guest.Deal.Value.strikes);
            Assert.AreEqual(DealRules.LastStrikeSignSeconds, guest.DealRemaining, .5f);
            yield return GameSeconds(DealRules.LastStrikeSignSeconds + .5f);
            log.Add($"second table: alive {guest.IsAlive.Value} table free {match.TableFree(table)} phase {match.Phase.Value}");
            Assert.IsTrue(!guest.IsAlive.Value && match.TableFree(table) && match.Phase.Value == MatchPhase.Playing, log[log.Count - 1]);

            // The last guest on their feet goes down: nobody can come for them, so it's signed and the night is over.
            helper.TeleportServer(court, 0); yield return GameFrames(2);
            helper.DownServer(diddy.OwnerClientId);
            yield return Within(() => match.Phase.Value != MatchPhase.Playing, 3f);
            log.Add($"last one down: helper alive {helper.IsAlive.Value} phase {match.Phase.Value} reason {match.WinReason.Value}");
            Assert.IsTrue(!helper.IsAlive.Value && match.Phase.Value == MatchPhase.Results && match.WinReason.Value == MatchWinReason.HunterEliminatedAll, log[log.Count - 1]);
            Debug.Log("[Deal] " + string.Join("\n", log));
        }
    }
}
#endif
