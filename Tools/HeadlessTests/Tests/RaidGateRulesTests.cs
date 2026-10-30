using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // Where the Feds hit, and the cordon Diddy can't camp.
    public class RaidGateRulesTests
    {
        static readonly Vector3[] Gates = { new Vector3(-80, 0, 0), new Vector3(80, 0, 0), new Vector3(0, 0, -80), new Vector3(4, 0, 80) };

        [Test]
        public void TheGateGoesDownFarFromEveryone()
        {
            // Everyone bunched in the west: the west gate is out, whatever the roll.
            var players = new[] { new Vector3(-60, 0, 5), new Vector3(-55, 0, -10), new Vector3(-62, 0, 20) };
            for (float roll = 0f; roll < 1f; roll += .1f) Assert.AreNotEqual(0, ReceiptRules.PickRaidGate(Gates, players, roll));
            // Diddy right on the east gate and the guests by the north one: the south or west gate.
            players = new[] { new Vector3(75, 0, 0), new Vector3(5, 0, 70), new Vector3(0, 0, 60) };
            for (float roll = 0f; roll < 1f; roll += .1f)
            {
                int g = ReceiptRules.PickRaidGate(Gates, players, roll);
                Assert.That(g == 0 || g == 2, $"roll {roll}: gate {g}");
            }
        }

        [Test]
        public void EquallySafeGatesTakeTurnsAndNoGatesIsHandled()
        {
            var middle = new[] { Vector3.zero };
            Assert.AreNotEqual(ReceiptRules.PickRaidGate(Gates, middle, 0f), ReceiptRules.PickRaidGate(Gates, middle, .99f), "a tie is broken by the roll");
            Assert.AreEqual(-1, ReceiptRules.PickRaidGate(new Vector3[0], middle, .5f));
            Assert.GreaterOrEqual(ReceiptRules.PickRaidGate(Gates, new Vector3[0], .5f), 0, "nobody about: any gate");
        }

        [Test]
        public void DiddyWaitsOutsideTheCordonOnTheWayIn()
        {
            Vector3 gate = new Vector3(80, 0, 0), escape = new Vector3(77.5f, 0, 0);
            Vector3 post = ReceiptRules.CordonPost(gate, escape);
            Assert.Greater(new Vector2(post.x - gate.x, post.z - gate.z).magnitude, ReceiptRules.CordonRadius, "outside the cordon");
            Assert.Less(post.x, gate.x, "on the inside of the fence");
            Assert.Greater(ReceiptRules.DiddyTipOffSeconds, ReceiptRules.RaidFuseSeconds, "the guests get a head start past the fuse");
        }
    }
}
