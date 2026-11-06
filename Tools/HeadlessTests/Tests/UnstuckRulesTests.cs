using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// UNSTICK ME and the catch for falling out of the world: a rescue for someone wedged in the map, not an escape from Diddy.
    /// </summary>
    public sealed class UnstuckRulesTests
    {
        private const float Long = 1000f;

        [Test]
        public void AGuestCanAskWhenNothingIsInTheWay()
        {
            Assert.AreEqual(UnstuckRules.Refusal.None, UnstuckRules.Check(true, false, Long, Long, true, 40f));
        }

        [Test]
        public void EveryOneOfTheLimitsRefusesOnItsOwn()
        {
            Assert.AreEqual(UnstuckRules.Refusal.NotPlaying, UnstuckRules.Check(false, false, Long, Long, true, 40f), "dead, stunned or between rounds");
            Assert.AreEqual(UnstuckRules.Refusal.Held, UnstuckRules.Check(true, true, Long, Long, true, 40f), "down, carried, hidden or mid-action");
            Assert.AreEqual(UnstuckRules.Refusal.Cooldown, UnstuckRules.Check(true, false, UnstuckRules.CooldownSeconds - 1f, Long, true, 40f));
            Assert.AreEqual(UnstuckRules.Refusal.None, UnstuckRules.Check(true, false, UnstuckRules.CooldownSeconds, Long, true, 40f), "free again once it is up");
            Assert.AreEqual(UnstuckRules.Refusal.JustHit, UnstuckRules.Check(true, false, Long, UnstuckRules.RecentHitSeconds - .5f, true, 40f));
            Assert.AreEqual(UnstuckRules.Refusal.DiddyClose, UnstuckRules.Check(true, false, Long, Long, true, UnstuckRules.DiddyDistance - 1f));
            Assert.AreEqual(UnstuckRules.Refusal.None, UnstuckRules.Check(true, false, Long, Long, true, UnstuckRules.DiddyDistance), "ten metres is far enough");
        }

        [Test]
        public void ItIsNotAFreeEscapeSoTheMoreBasicReasonWins()
        {
            Assert.AreEqual(UnstuckRules.Refusal.NotPlaying, UnstuckRules.Check(false, true, 0f, 0f, true, 1f));
            Assert.AreEqual(UnstuckRules.Refusal.Held, UnstuckRules.Check(true, true, 0f, 0f, true, 1f));
            Assert.AreEqual(UnstuckRules.Refusal.Cooldown, UnstuckRules.Check(true, false, 0f, 0f, true, 1f), "the wait is the first thing a guest is told");
            Assert.AreEqual(UnstuckRules.Refusal.JustHit, UnstuckRules.Check(true, false, Long, 0f, true, 1f));
        }

        [Test]
        public void DiddyAndAHangoutHaveNoOneToRunFromButStillWaitTheCooldown()
        {
            Assert.AreEqual(UnstuckRules.Refusal.None, UnstuckRules.Check(true, false, Long, 0f, false, 1f), "just hit, Diddy next to them: nothing to escape");
            Assert.AreEqual(UnstuckRules.Refusal.Cooldown, UnstuckRules.Check(true, false, 3f, Long, false, 40f));
        }

        [Test]
        public void ItTellsThemWhyInShortShoutedWords()
        {
            foreach (UnstuckRules.Refusal reason in new[] { UnstuckRules.Refusal.NotPlaying, UnstuckRules.Refusal.Held, UnstuckRules.Refusal.Cooldown,
                UnstuckRules.Refusal.JustHit, UnstuckRules.Refusal.DiddyClose })
            {
                string words = UnstuckRules.Message(reason, 12.2f);
                Assert.IsNotEmpty(words, reason.ToString());
                Assert.AreEqual(words.ToUpperInvariant(), words, reason + " is shouted like the rest of the HUD's notices");
                Assert.LessOrEqual(words.Length, 40, reason + " fits a notice");
            }
            StringAssert.Contains("13 S", UnstuckRules.Message(UnstuckRules.Refusal.Cooldown, 12.2f), "rounded up, so it never says 0");
            StringAssert.Contains("1 S", UnstuckRules.Message(UnstuckRules.Refusal.Cooldown, .2f));
            Assert.IsEmpty(UnstuckRules.Message(UnstuckRules.Refusal.None, 0f));
            Assert.AreEqual(UnstuckRules.Moved.ToUpperInvariant(), UnstuckRules.Moved);
            Assert.AreEqual(UnstuckRules.NoGround.ToUpperInvariant(), UnstuckRules.NoGround);
            Assert.AreEqual(UnstuckRules.Fell.ToUpperInvariant(), UnstuckRules.Fell);
        }

        [Test]
        public void FallingOutOfTheWorldIsFarBelowAnywhereTheyHaveStood()
        {
            Assert.IsTrue(UnstuckRules.HasFallen(-30f, 0f));
            Assert.IsFalse(UnstuckRules.HasFallen(-10f, 0f), "a drop into a basement is not a fall out of the map");
            Assert.IsFalse(UnstuckRules.HasFallen(-20f, -8f), "once they have stood in the basement it counts as ground");
            Assert.IsTrue(UnstuckRules.HasFallen(-34f, -8f));
            Assert.IsFalse(UnstuckRules.HasFallen(0f, float.PositiveInfinity), "nowhere stood yet: nothing to fall below");
        }

        [Test]
        public void StandingAMetreFromWalkableGroundIsOffItButAScuffIsNot()
        {
            Assert.IsFalse(UnstuckRules.IsOffGround(.2f, .1f), "on the ground");
            Assert.IsTrue(UnstuckRules.IsOffGround(.5f, .3f), "inside something, or floating over it");
            Assert.IsTrue(UnstuckRules.IsOffGround(0f, -3f), "well above or below the nearest walkable point");
            Assert.IsTrue(UnstuckRules.IsOffGround(2f, 0f));
        }

        [Test]
        public void TheRingStartsAheadAndGoesAllTheWayRound()
        {
            Assert.AreEqual(90f, UnstuckRules.RingHeading(90f, 0), 1e-4);
            var headings = Enumerable.Range(0, UnstuckRules.RingSpots).Select(i => (UnstuckRules.RingHeading(90f, i) % 360f + 360f) % 360f).ToArray();
            CollectionAssert.AllItemsAreUnique(headings.Select(h => (int)System.Math.Round(h)));
            Assert.AreEqual(360f / UnstuckRules.RingSpots, headings[1] - headings[0], 1e-3);
            Assert.Less(UnstuckRules.InnerRing, UnstuckRules.OuterRing);
            Assert.LessOrEqual(UnstuckRules.OuterRing, UnstuckRules.SearchRadius, "never further than the search for ground");
        }

        [Test]
        public void HoldingAMoveInputGettingNowhereLongEnoughBringsUpTheHintOnceInAWhile()
        {
            var watch = new UnstuckRules.StuckWatch();
            float now = 100f; int hints = 0;
            // Pushing into a wall: a hair of movement each frame, nowhere.
            for (; now < 100f + UnstuckRules.HintAfterSeconds - .5f; now += .1f) if (watch.Step(true, 5f + .02f * (now % 2), 7f, now)) hints++;
            Assert.AreEqual(0, hints, "not yet");
            for (; now < 100f + UnstuckRules.HintAfterSeconds + 1f; now += .1f) if (watch.Step(true, 5f, 7f, now)) hints++;
            Assert.AreEqual(1, hints, "once they have been at it long enough");
            for (; now < 100f + UnstuckRules.HintEverySeconds; now += .1f) if (watch.Step(true, 5f, 7f, now)) hints++;
            Assert.AreEqual(1, hints, "and not again straight away, however long they keep pushing");
            for (; now < 100f + UnstuckRules.HintEverySeconds + UnstuckRules.HintAfterSeconds + 2f; now += .1f) if (watch.Step(true, 5f, 7f, now)) hints++;
            Assert.AreEqual(2, hints, "but it comes round again later");
        }

        [Test]
        public void WalkingOffOrLettingGoStartsTheWaitAgain()
        {
            var watch = new UnstuckRules.StuckWatch();
            float now = 10f;
            // Pushing for a while, then they get somewhere: the clock restarts from the new spot.
            for (; now < 10f + UnstuckRules.HintAfterSeconds - 1f; now += .1f) Assert.IsFalse(watch.Step(true, 0f, 0f, now));
            Assert.IsFalse(watch.Step(true, UnstuckRules.HintRadius + .5f, 0f, now)); now += .1f;
            for (float until = now + UnstuckRules.HintAfterSeconds - 1f; now < until; now += .1f)
                Assert.IsFalse(watch.Step(true, UnstuckRules.HintRadius + .5f, 0f, now), "restarted at the new spot");
            // Letting go of the stick (or an action starting) also starts it over.
            Assert.IsFalse(watch.Step(false, UnstuckRules.HintRadius + .5f, 0f, now)); now += .1f;
            for (float until = now + UnstuckRules.HintAfterSeconds - 1f; now < until; now += .1f)
                Assert.IsFalse(watch.Step(true, UnstuckRules.HintRadius + .5f, 0f, now), "restarted after letting go");
            // And standing without pushing never counts.
            var idle = new UnstuckRules.StuckWatch();
            for (float t = 0f; t < 60f; t += .1f) Assert.IsFalse(idle.Step(false, 3f, 3f, t));
        }

        [Test]
        public void TheHintNamesTheButtonAndTheMenuItem()
        {
            string words = UnstuckRules.HintText("Options");
            StringAssert.Contains("OPTIONS", words);
            StringAssert.Contains("UNSTICK ME", words);
            Assert.AreEqual(words.ToUpperInvariant(), words);
            Assert.LessOrEqual(words.Length, 45);
        }

        [Test]
        public void TheFootholdIsNotedOnceEnoughTimeAndAStepHavePassed()
        {
            Assert.IsFalse(UnstuckRules.FootholdDue(.1f, 5f), "too soon");
            Assert.IsFalse(UnstuckRules.FootholdDue(5f, .2f), "hasn't gone anywhere");
            Assert.IsTrue(UnstuckRules.FootholdDue(UnstuckRules.FootholdInterval, UnstuckRules.FootholdSpacing));
            Assert.IsTrue(UnstuckRules.FootholdDue(.6f, float.PositiveInfinity), "the very first note");
        }
    }
}
