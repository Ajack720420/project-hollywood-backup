using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // The After-Party is small: Diddy starts further from the guests there, and receipts turn up away from him.
    public class AfterPartyBalanceTests
    {
        [Test]
        public void TheAfterPartyAsksForMoreRoomThanDetroit()
        {
            Assert.Greater(MapLandmarks.AfterParty.diddyStartGap, StartPlanner.DiddySafeDistance);
            Assert.Greater(MapLandmarks.AfterParty.receiptDiddyGap, 0f);
            Assert.AreEqual(0f, MapLandmarks.Detroit.diddyStartGap, "Detroit keeps the default start gap");
            Assert.AreEqual(0f, MapLandmarks.Detroit.receiptDiddyGap, "Detroit places receipts as before");
        }

        [Test]
        public void ABiggerGapStartsDiddyFurtherOrAsFarAsTheMapAllows()
        {
            // A line of spots 10 m apart; one guest at the west end.
            var spots = new Vector3[16];
            for (int i = 0; i < spots.Length; i++) spots[i] = new Vector3(i * 10f, 0f, 0f);
            Assert.IsTrue(StartPlanner.Plan(spots, 1, new FirstPick(), out var guests, out int diddy, 120f));
            Assert.AreEqual(0, guests[0]);
            Assert.GreaterOrEqual(spots[diddy].x, 120f, "120 m clear of the guest");
            Assert.IsTrue(StartPlanner.Plan(spots, 1, new FirstPick(), out _, out diddy, 500f));
            Assert.AreEqual(150f, spots[diddy].x, "no spot is 500 m away: the furthest one");
        }

        [Test]
        public void ReceiptsKeepAwayFromDiddyOnlyWhenTheMapAsks()
        {
            Vector3 tipA = new Vector3(-100, 0, 0), tipB = new Vector3(100, 0, 0), diddy = new Vector3(0, 0, 50);
            var spot = new Vector3(0, 0, 30);
            Assert.IsTrue(ReceiptRules.FarEnough(spot, null, tipA, tipB), "no gap asked: anywhere goes");
            Assert.IsFalse(ReceiptRules.FarEnough(spot, null, tipA, tipB, 1f, diddy, 35f), "20 m from Diddy is too close");
            Assert.IsTrue(ReceiptRules.FarEnough(spot, null, tipA, tipB, .5f, diddy, 35f), "a relaxed pass allows it");
            Assert.IsTrue(ReceiptRules.FarEnough(new Vector3(0, 0, -10), null, tipA, tipB, 1f, diddy, 35f), "60 m away is fine");
        }

        // Always picks the first spot for the first guest.
        private sealed class FirstPick : System.Random { public override int Next(int maxValue) => 0; }
    }
}
