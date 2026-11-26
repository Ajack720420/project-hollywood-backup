using System.Collections.Generic;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>AI Diddy's prowl (ProwlRules): a guest left alone too long draws him to their part of the map.</summary>
    public sealed class ProwlRulesTests
    {
        [Test]
        public void CalmBuildsWhileHesNowhereNearAndResetsWhenHeIs()
        {
            float calm = 0f;
            for (int i = 0; i < 10; i++) calm = ProwlRules.Step(calm, 1f, false, false);
            Assert.AreEqual(10f, calm, .001f);
            Assert.AreEqual(0f, ProwlRules.Step(calm, 1f, true, false), "Diddy close");
            Assert.AreEqual(0f, ProwlRules.Step(calm, 1f, false, true), "seen");
            Assert.IsTrue(ProwlRules.Near(Vector3.zero, new Vector3(ProwlRules.NearRadius - 1f, 0f, 0f)));
            Assert.IsFalse(ProwlRules.Near(Vector3.zero, new Vector3(ProwlRules.NearRadius + 1f, 0f, 0f)));
            Assert.IsFalse(ProwlRules.Near(Vector3.zero, new Vector3(2f, 6f, 0f)), "up the fire tower is somewhere else");
        }

        [Test]
        public void HarderDiddiesComeLookingSoonerAndCloser()
        {
            var order = new[] { SoloDifficulty.Easy, SoloDifficulty.Normal, SoloDifficulty.Hard, SoloDifficulty.Nightmare };
            for (int i = 1; i < order.Length; i++)
            {
                Assert.Less(ProwlRules.CalmLimit(order[i]), ProwlRules.CalmLimit(order[i - 1]));
                Assert.Less(ProwlRules.Offset(order[i]).y, ProwlRules.Offset(order[i - 1]).y);
            }
            // Normal: well inside the first two minutes of a match, the player has had company.
            Assert.That(ProwlRules.CalmLimit(SoloDifficulty.Normal), Is.InRange(60f, 100f));
        }

        [Test]
        public void ThePlayerIsProwledForBeforeAnyBot()
        {
            float limit = 80f;
            var calm = new List<float> { 200f, 90f, 300f };
            var photos = new List<int> { 0, 0, 0 };
            var human = new List<bool> { false, true, false };
            var eligible = new List<bool> { true, true, true };
            Assert.AreEqual(1, ProwlRules.Pick(calm, photos, human, eligible, limit), "the person, even though bots are calmer");
            calm[1] = 50f;
            Assert.AreEqual(-1, ProwlRules.Pick(calm, photos, human, eligible, limit), "the person isn't due yet: no bot gets it instead");
            eligible[1] = false;
            Assert.AreEqual(2, ProwlRules.Pick(calm, photos, human, eligible, limit), "no person in play: the calmest bot");
        }

        [Test]
        public void UnsentPhotosDrawHim()
        {
            var calm = new List<float> { 100f, 85f };
            var photos = new List<int> { 0, 2 };
            var human = new List<bool> { true, true };
            var eligible = new List<bool> { true, true };
            Assert.AreEqual(1, ProwlRules.Pick(calm, photos, human, eligible, 80f));
        }

        [Test]
        public void TheLeadLandsNearThemNeverOnThem()
        {
            var guest = new Vector3(10f, 0f, -20f);
            foreach (var difficulty in new[] { SoloDifficulty.Easy, SoloDifficulty.Normal, SoloDifficulty.Hard, SoloDifficulty.Nightmare })
            {
                var range = ProwlRules.Offset(difficulty);
                for (int i = 0; i < 20; i++)
                {
                    float d = Vector3.Distance(guest, ProwlRules.Guess(guest, difficulty, i / 20f, (i * 7 % 20) / 20f));
                    Assert.That(d, Is.InRange(range.x - .01f, range.y + .01f));
                }
                Assert.Greater(range.x, 3f, "he searches the area, he doesn't know the spot");
            }
        }
    }
}
