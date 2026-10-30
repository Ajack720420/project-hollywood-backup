using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // The raid's answers to Diddy holding the way out: a second team at another gate, and the Feds' smoke.
    public class RaidBackupRulesTests
    {
        static readonly Vector3[] Gates = { new Vector3(-80, 0, 0), new Vector3(80, 0, 0), new Vector3(0, 0, -80), new Vector3(4, 0, 80) };

        [Test]
        public void GatesAreNamedByTheirSideOfTheMap()
        {
            Assert.AreEqual("WEST", ReceiptRules.GateSide(Gates[0]));
            Assert.AreEqual("EAST", ReceiptRules.GateSide(Gates[1]));
            Assert.AreEqual("SOUTH", ReceiptRules.GateSide(Gates[2]));
            Assert.AreEqual("NORTH", ReceiptRules.GateSide(Gates[3]));
            Assert.AreEqual("EAST", ReceiptRules.GateSide(new Vector3(110, 0, 0)), "Detroit's east gate");
        }

        [Test]
        public void OnlyCampingCallsTheSecondTeam()
        {
            float camp = 0f;
            for (int i = 0; i < 100; i++) camp = ReceiptRules.CampProgress(camp, i % 4 == 0, .1f);   // passing through now and then
            Assert.Less(camp, ReceiptRules.SecondTeamCampSeconds, "walking past the gate doesn't add up");
            camp = 0f;
            for (int i = 0; i < 130; i++) camp = ReceiptRules.CampProgress(camp, true, .1f);
            Assert.GreaterOrEqual(camp, ReceiptRules.SecondTeamCampSeconds, "holding the approach does");
            float away = ReceiptRules.CampProgress(10f, false, 4f);
            Assert.AreEqual(8f, away, 1e-4f, "time away wears it down at half speed");
        }

        [Test]
        public void TheSecondTeamHitsTheGateFurthestFromDiddy()
        {
            // Diddy holding the east gate: the west one goes.
            Assert.AreEqual(0, ReceiptRules.PickSecondGate(Gates, Gates[1], new Vector3(68, 0, 0)));
            // Diddy holding the south gate: north.
            Assert.AreEqual(3, ReceiptRules.PickSecondGate(Gates, Gates[2], new Vector3(0, 0, -68)));
            Assert.AreEqual(-1, ReceiptRules.PickSecondGate(new[] { Gates[0] }, Gates[0], Vector3.zero), "one gate: no second team");
        }

        [Test]
        public void GuestsRunForTheExitTheyBeatDiddyTo()
        {
            Vector3 guest = new Vector3(50, 0, -10), diddy = new Vector3(68, 0, 0);
            float east = ReceiptRules.ExitRace(guest, diddy, new Vector3(77.5f, 0, 0)), west = ReceiptRules.ExitRace(guest, diddy, new Vector3(-77.5f, 0, 0));
            Assert.Greater(east, 0f, "Diddy is closer to the gate he holds");
            Assert.Less(west, east, "the far gate is the better race");
        }

        [Test]
        public void SmokeHidesWhatIsInOrBehindIt()
        {
            Vector3 cloud = new Vector3(0, 0, 0);
            Vector3 diddy = new Vector3(-10, 1.35f, 0), guestBehind = new Vector3(10, 1f, 0), guestBeside = new Vector3(-10, 1f, 12);
            Assert.IsTrue(FedsSmokeRules.Blocks(diddy, guestBehind, cloud), "through the cloud");
            Assert.IsFalse(FedsSmokeRules.Blocks(diddy, guestBeside, cloud), "off to the side");
            Assert.IsTrue(FedsSmokeRules.Blocks(diddy, new Vector3(1, 1, 1), cloud), "a guest inside it");
            Assert.IsFalse(FedsSmokeRules.Blocks(new Vector3(-10, 6, 0), new Vector3(10, 6, 0), cloud), "over the top");
            Assert.IsTrue(FedsSmokeRules.Inside(new Vector3(2, 1, 2), cloud));
            Assert.IsFalse(FedsSmokeRules.Inside(new Vector3(7, 1, 0), cloud));
        }

        [Test]
        public void TheFedsSayWhyTheyWontThrow()
        {
            Assert.IsNull(FedsSmokeRules.Refusal(20f, true, 12f, 0f));
            StringAssert.Contains("CAN'T SEE", FedsSmokeRules.Refusal(60f, true, 12f, 0f));
            StringAssert.Contains("CAN'T SEE", FedsSmokeRules.Refusal(20f, false, 12f, 0f));
            StringAssert.Contains("ISN'T NEAR", FedsSmokeRules.Refusal(20f, true, 50f, 0f));
            StringAssert.Contains("RELOADING (4s)", FedsSmokeRules.Refusal(20f, true, 12f, 3.2f));
        }
    }
}
