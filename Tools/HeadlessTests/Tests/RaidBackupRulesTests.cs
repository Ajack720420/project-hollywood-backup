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
            Vector3 diddy = new Vector3(-15, 1.35f, 0), guestBehind = new Vector3(15, 1f, 0), guestBeside = new Vector3(-15, 1f, 15);
            Assert.IsTrue(FedsSmokeRules.Blocks(diddy, guestBehind, cloud), "through the cloud");
            Assert.IsFalse(FedsSmokeRules.Blocks(diddy, guestBeside, cloud), "off to the side");
            Assert.IsTrue(FedsSmokeRules.Blocks(diddy, new Vector3(1, 1, 1), cloud), "a guest inside it");
            Assert.IsFalse(FedsSmokeRules.Blocks(new Vector3(-15, 9, 0), new Vector3(15, 9, 0), cloud), "over the top");
            Assert.IsTrue(FedsSmokeRules.Inside(new Vector3(6, 1, 6), cloud), "a big cloud: 6 m out is still in it");
            Assert.IsTrue(FedsSmokeRules.Inside(new Vector3(0, 5.5f, 0), cloud), "and it stands taller than the gate");
            Assert.IsFalse(FedsSmokeRules.Inside(new Vector3(12, 1, 0), cloud));
        }

        [Test]
        public void TheFedsThrowAVolleyThatWallsOffTheWayOut()
        {
            Vector3 diddy = new Vector3(0, 0, 0), exit = new Vector3(0, 0, 20);
            var landings = FedsSmokeRules.VolleyLandings(diddy, exit);
            Assert.AreEqual(FedsSmokeRules.VolleyCanisters, landings.Length);
            Assert.GreaterOrEqual(landings.Length, 3, "more than one canister");
            Assert.AreEqual(diddy, landings[0], "the first lands at his feet (the flash-bang)");
            Assert.Less(landings[1].x * landings[2].x, 0f, "the others go either side of him");
            foreach (var p in landings) Assert.GreaterOrEqual(p.z, 0f, "none behind him: they go toward the way out");
            // The clouds overlap, so there is no gap to see through between them, and the wall is far wider than one cloud.
            for (int i = 1; i < landings.Length; i++)
                Assert.Less(new Vector2(landings[i].x - landings[0].x, landings[i].z - landings[0].z).magnitude, FedsSmokeRules.CloudRadius * 2f);
            // Every sightline from his side of the wall to a guest at the way out goes through smoke, even well off to the side.
            foreach (float x in new[] { -18f, -8f, 0f, 8f, 18f })
            {
                bool blocked = false;
                foreach (var p in landings) blocked |= FedsSmokeRules.Blocks(new Vector3(x, 1.35f, -8f), new Vector3(x * .5f, 1f, 20f), p);
                Assert.IsTrue(blocked, $"looking from x {x}");
            }
            Assert.GreaterOrEqual(FedsSmokeRules.CloudSeconds, 20f, "it hangs long enough to cover a run for the gate");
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
