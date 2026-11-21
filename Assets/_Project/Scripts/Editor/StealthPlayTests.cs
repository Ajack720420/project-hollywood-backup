#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // Sneaking past Diddy (StealthRules) in a hosted Detroit match: crouching under a desk puts a guest in cover (and
    // standing up or stepping out takes them out of it), and a decoy burner lands where it's thrown and rings.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Timeout(900000)]
        public IEnumerator ReceiptPhonesWaitTheirTurnAndStopAtTheRaid()
        {
            yield return StartExpandedMatch(7988);
            var match = MatchStateNetwork.Instance;
            Assert.IsTrue(match.ReceiptMode.Value);
            var first = BotSurvivor();
            var second = match.SpawnBotSurvivorServer();
            Assert.IsNotNull(second);
            second.GetComponent<SurvivorTactics>().enabled = false;
            var available = Enumerable.Range(0, match.Receipts.Count)
                .Where(i => match.Receipts[i].state == ReceiptState.Available).Take(2).ToArray();
            Assert.AreEqual(2, available.Length);

            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var takePhoto = typeof(MatchStateNetwork).GetMethod("CompletePhotoServer", flags);
            takePhoto.Invoke(match, new object[] { first, available[0] });
            takePhoto.Invoke(match, new object[] { second, available[1] });
            first.IsHidden.Value = true;

            // Advance just the phone timers so the test exercises the host's real RPC path without waiting through a raid.
            var tick = typeof(MatchStateNetwork).GetMethod("TickReceiptPhoneRingsServer", flags);
            void Tick(float now) => tick.Invoke(match, new object[] { now });
            var ranges = new List<float>();
            void Heard(Vector3 _, float range) => ranges.Add(range);
            MatchStateNetwork.RingHeard += Heard;
            try
            {
                float start = Time.time;
                Tick(start);
                Tick(start + ReceiptRules.FirstRingMinSeconds - .1f);
                Assert.IsEmpty(ranges, "Taking a photo should give the carrier time to move in quiet.");

                float firstRing = start + ReceiptRules.FirstRingMaxSeconds + .1f;
                Tick(firstRing);
                Tick(firstRing + ReceiptRules.PassiveRingGapSeconds - .1f);
                Assert.AreEqual(1, ranges.Count, "Due phones should not ring together.");
                Tick(firstRing + ReceiptRules.PassiveRingGapSeconds + .1f);
                CollectionAssert.AreEquivalent(new[] { ReceiptRules.RingHearingRange, ReceiptRules.MuffledRingRange }, ranges);

                Tick(firstRing + ReceiptRules.RepeatRingMinSeconds - .1f);
                Assert.AreEqual(2, ranges.Count, "Neither phone should repeat too soon.");
                Tick(firstRing + ReceiptRules.RepeatRingMaxSeconds + .1f);
                Assert.AreEqual(3, ranges.Count, "A guest still holding photos can give away their position later.");

                match.Raid.Value = RaidStage.Incoming;
                Tick(firstRing + 90f);
                Assert.AreEqual(3, ranges.Count, "Phones should go quiet when the escape starts.");
            }
            finally
            {
                MatchStateNetwork.RingHeard -= Heard;
                match.Raid.Value = RaidStage.None;
                first.IsHidden.Value = false;
            }
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator GuestsTakeCoverAndThrowDecoys()
        {
            yield return StartExpandedMatch(7914);
            var match = MatchStateNetwork.Instance;
            var guest = BotSurvivor();
            guest.GetComponent<SurvivorTactics>().enabled = false;
            NetworkPlayerCharacter.LocalPlayer.GetComponent<HunterBotController>().enabled = false;
            Vector3 court = FloorAt(new Vector3(103, 0, -14));
            NetworkPlayerCharacter.LocalPlayer.TeleportServer(court + Vector3.back * 30f, 0f);
            guest.TeleportServer(court, 0f); yield return GameFrames(3);

            // Out in the open, crouching isn't cover.
            guest.SetCrouchServer(true); yield return GameSeconds(.5f);
            Assert.IsFalse(guest.InCover.Value, "crouched in the open");

            // Under a desk it is (and there's no room to stand up under there); stepping out from under it, it isn't.
            var desk = GameObject.CreatePrimitive(PrimitiveType.Cube);
            desk.transform.position = court + Vector3.up * 1f; desk.transform.localScale = new Vector3(1.4f, .06f, .8f);
            yield return GameSeconds(.5f);
            Assert.IsTrue(guest.InCover.Value, "crouched under a desk");
            guest.TeleportServer(court + Vector3.right * 4f, 0f); yield return GameSeconds(.5f);
            Assert.IsFalse(guest.InCover.Value, "stepped out from under the desk");
            guest.SetCrouchServer(false);
            Object.Destroy(desk);

            // A decoy burner: it flies, lands and rings, and it costs a charge.
            var rings = new List<Vector3>();
            void Heard(Vector3 at, float range) => rings.Add(at);
            MatchStateNetwork.RingHeard += Heard;
            try
            {
                int before = guest.Decoys.Value;
                Assert.AreEqual(StealthRules.DecoysPerMatch, before);
                Vector3 aim = court + Vector3.forward * 12f;
                Assert.IsTrue(guest.ThrowDecoyServer(aim), "throw");
                Assert.AreEqual(before - 1, guest.Decoys.Value);
                Assert.IsFalse(guest.ThrowDecoyServer(aim), "on cooldown");
                yield return GameSeconds(StealthRules.DecoyRingSeconds + .3f);
                // Other guests' burners ring too: count only the rings where it was thrown.
                int there = rings.FindAll(r => Vector3.Distance(new Vector3(r.x, 0f, r.z), new Vector3(aim.x, 0f, aim.z)) < 4f).Count;
                Debug.Log($"[Stealth] {rings.Count} rings heard, {there} of them at the decoy");
                Assert.AreEqual(2, there, "the decoy rings twice where it was thrown");
            }
            finally { MatchStateNetwork.RingHeard -= Heard; }
        }
    }
}
#endif
