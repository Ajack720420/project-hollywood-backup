#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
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
            var victim = match.SpawnBotSurvivorServer(); Assert.IsNotNull(victim);
            victim.GetComponent<SurvivorTactics>().enabled = false;
            var log = new List<string>();
            Assert.IsTrue(match.DealActive, "the 360 Deal is on in a receipts match");
            log.Add($"tables: {match.DealTables.Count} of {DealRules.Tables.Length} — " + string.Join(", ", Enumerable.Range(0, match.DealTables.Count).Select(match.TableLabel)));
            Assert.GreaterOrEqual(match.DealTables.Count, DealRules.Tables.Length - 1, log[0]);

            Vector3 court = FloorAt(new Vector3(103, 0, -14));
            helper.TeleportServer(court + Vector3.left * 8f, 90f);
            victim.TeleportServer(court + Vector3.forward * 9f, 0f);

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

            // Nobody wriggles free, however long the carry and however hard they fight: the only way out of his arms is a teammate
            // stunning him (a hit) or putting him on the floor (fryer oil under his feet).
            guest.DownServer(diddy.OwnerClientId); yield return GameSeconds(DealRules.FallSeconds + .1f);
            diddy.TeleportServer(guest.transform.position + Vector3.back * 1.2f, 0); yield return GameFrames(3);
            Assert.IsTrue(diddy.TryPickUpGuestServer(guest));
            Assert.Greater(guest.DealRemaining, 600f, "a carried guest has no clock to run out");
            SetDealDeadline(guest, .3f);                          // the old wriggle clock, run out
            guest.SetBotInputServer(Vector2.up, 0f, false);       // and fighting him the whole time
            yield return GameSeconds(1.5f);
            Assert.IsTrue(guest.IsCarried && diddy.IsCarryingGuest && !diddy.IsStunned.Value,
                $"nobody wriggles free: carried {guest.IsCarried}, Diddy carrying {diddy.IsCarryingGuest}, Diddy stunned {diddy.IsStunned.Value}");
            guest.SetBotInputServer(Vector2.zero, 0f, false);
            // A teammate's cooking oil under his feet drops them, on their feet.
            diddy.SlipOnCookingOilServer(helper); yield return GameFrames(3);
            Assert.IsTrue(!guest.IsDealt && !diddy.IsCarryingGuest && diddy.IsStunned.Value, $"oil drop: dealt {guest.IsDealt} carrying {diddy.IsCarryingGuest} stunned {diddy.IsStunned.Value}");
            diddy.IsStunned.Value = false; diddy.StunRemaining.Value = 0;
            // Put down on the floor and left alone, they come to on their own.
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

            // The second time at a table the contract runs out in seconds: they sign, and secretly work for Diddy now.
            guest.DownServer(diddy.OwnerClientId); yield return GameSeconds(DealRules.FallSeconds + .1f);
            diddy.TeleportServer(guest.transform.position + Vector3.back * 1.2f, 0); yield return GameFrames(3);
            Assert.IsTrue(diddy.TryPickUpGuestServer(guest));
            diddy.TeleportServer(FrontOfTable(match, table), match.DealTables[table].yaw + 180f); yield return GameFrames(4);
            Assert.IsTrue(diddy.TryPlaceOnTableServer(table));
            Assert.AreEqual(2, guest.Deal.Value.strikes);
            Assert.AreEqual(DealRules.LastStrikeSignSeconds, guest.DealRemaining, .5f);
            yield return GameSeconds(DealRules.LastStrikeSignSeconds + .5f);
            guest.GetComponent<SurvivorTactics>().enabled = false;
            var traitor = guest;
            log.Add($"signed: alive {traitor.IsAlive.Value} traitor {traitor.IsTraitor.Value} dealt {traitor.IsDealt} deal used {match.DealSigned.Value} table free {match.TableFree(table)} phase {match.Phase.Value}");
            Assert.IsTrue(traitor.IsAlive.Value && traitor.IsTraitor.Value && !traitor.IsDealt && !traitor.IsFreeGuest && match.DealSigned.Value &&
                match.TableFree(table) && match.Phase.Value == MatchPhase.Playing, log[log.Count - 1]);

            // His one signature is spent: a downed guest can only be finished, and the axe does it.
            victim.TeleportServer(court + Vector3.forward * 9f, 0); yield return GameFrames(2);
            victim.DownServer(diddy.OwnerClientId); yield return GameSeconds(DealRules.FallSeconds + .2f);
            diddy.TeleportServer(victim.transform.position + Vector3.back * 1.3f, 0); yield return GameFrames(3);
            Assert.IsFalse(match.CanOfferDeal || diddy.TryPickUpGuestServer(victim), "only one deal a match");
            string state = $"can act {diddy.CanActServer} stunned {diddy.IsStunned.Value} busy {diddy.ActionBusy} body {diddy.BodyAction.Value.kind} " +
                $"victim downed {victim.IsDowned} falling {victim.IsFalling} gap {Vector3.Distance(diddy.transform.position, victim.transform.position):F2}";
            diddy.PerformPrimaryAttackServer(); yield return GameFrames(1);
            bool swung = diddy.ActionBusy;
            yield return GameSeconds(.8f);
            log.Add($"finished: victim alive {victim.IsAlive.Value} dealt {victim.IsDealt} | swung {swung} | {state}");
            Assert.IsFalse(victim.IsAlive.Value, log[log.Count - 1]);

            // His axe goes straight through his own traitor.
            yield return GameSeconds(1.5f);
            int traitorHealth = traitor.Health.Value;
            traitor.TeleportServer(court + Vector3.right * 6f, 0); diddy.TeleportServer(court + Vector3.right * 6f + Vector3.back * 1.3f, 0); yield return GameFrames(3);
            diddy.PerformPrimaryAttackServer(); yield return GameSeconds(.8f);
            Assert.IsTrue(traitor.IsAlive.Value && !traitor.IsDealt && traitor.Health.Value == traitorHealth, $"traitor hit: alive {traitor.IsAlive.Value} health {traitor.Health.Value}");
            diddy.TeleportServer(court + Vector3.back * 20f, 0);

            // The traitor's dirty work, once it's ready: trip the guest in front of them...
            yield return GameSeconds(DealRules.TripCooldownSeconds);
            helper.TeleportServer(court + Vector3.forward * 1.1f, 0); traitor.TeleportServer(court, 0); yield return GameFrames(3);
            Assert.IsTrue(traitor.TryTraitorDirtyWorkServer() && helper.IsKnockedDown, $"trip: helper knocked down {helper.IsKnockedDown}");
            Assert.IsTrue(match.TraitorTipLive, "Diddy gets a tip-off");
            yield return GameSeconds(MechanicsRules.KnockdownSeconds(MechanicsRules.StumbleKnockdown) + 1.5f);

            // ...lock a guest into the closet they're hiding in (they shove it open in a few seconds, or a teammate lets them out)...
            HidingSpotInteractable closet = null;
            foreach (var spot in Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None).Where(s => !s.IsOccupied.Value)
                .OrderBy(s => Vector3.Distance(s.transform.position, court)).Take(12))
            {
                helper.TeleportServer(spot.entryPoint.position, spot.entryPoint.eulerAngles.y + 180f); yield return GameFrames(3);
                if (spot.CanInteract(helper)) { closet = spot; break; }
            }
            Assert.IsNotNull(closet, "a closet to hide in");
            closet.InteractServer(helper); yield return GameFrames(3);
            Assert.IsTrue(helper.IsHidden.Value, "hidden");
            traitor.TeleportServer(closet.entryPoint.position + closet.entryPoint.forward * .5f, 0); yield return GameFrames(3);
            Assert.IsTrue(traitor.TryTraitorDirtyWorkServer() && closet.Locked, $"lock: locked {closet.Locked}");
            helper.PerformInteractServer(); yield return GameFrames(3);
            Assert.IsTrue(helper.IsHidden.Value && closet.Locked, "one shove doesn't open a fresh lock");
            float shoving = 0f;
            while (helper.IsHidden.Value && shoving < DealRules.ClosetLockSeconds + 1f) { helper.PerformInteractServer(); yield return GameSeconds(.1f); shoving += .1f; }
            log.Add($"locked in: shoved out after {shoving:F1} s");
            Assert.IsTrue(!helper.IsHidden.Value && shoving < DealRules.ClosetLockSeconds, log[log.Count - 1]);

            // ...and leave baby oil where a guest will run through it (once the trip's knockdown immunity has worn off:
            // no chaining knockdowns, traitor or not).
            yield return GameSeconds(MechanicsTuning.Instance.knockdownImmunity);
            int pours = traitor.TraitorOil.Value;
            traitor.TeleportServer(court, 0); yield return GameFrames(3);
            Assert.IsTrue(traitor.TryTraitorOilServer() && traitor.TraitorOil.Value == pours - 1, "pour baby oil");
            traitor.TeleportServer(court + Vector3.right * 5f, 0); yield return GameFrames(3);
            helper.TeleportServer(court + Vector3.back * 3f, 0); yield return GameFrames(3);
            helper.SetBotInputServer(Vector2.up, 0f, false);
            yield return Within(() => helper.IsKnockedDown, 3f);
            helper.SetBotInputServer(Vector2.zero, 0f, false);
            Assert.IsTrue(helper.IsKnockedDown, "slipped on the traitor's baby oil");
            yield return GameSeconds(MechanicsRules.KnockdownSeconds(MechanicsRules.SlipKnockdown) + .5f);

            // The last loyal guest on their feet goes down: nobody can come for them, so they're finished and the night is
            // over (his traitor doesn't keep it going), and the traitor is revealed.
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
