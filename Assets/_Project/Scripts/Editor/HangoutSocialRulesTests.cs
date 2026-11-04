#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class HangoutSocialRulesTests
    {
        [TestCase(0f)] [TestCase(37f)] [TestCase(90f)] [TestCase(180f)] [TestCase(275f)]
        public void EveryWarpDirectionRotatesWithTheFriend(float yaw)
        {
            Vector3 at = new Vector3(8f, 2f, -4f);
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3[] directions = { Vector3.back, Vector3.right, Vector3.left, Vector3.forward };
            for (int i = 0; i < HangoutRules.WarpAttempts; i++)
            {
                Vector3 expected = at + rotation * directions[i] * HangoutRules.WarpDistance;
                Assert.Less(Vector3.Distance(expected, HangoutRules.WarpSpot(at, yaw, i)), .0001f,
                    $"attempt {i} must rotate relative to the friend's heading");
            }
        }

        [TestCase(false, false, true)]
        [TestCase(true, false, false)]
        [TestCase(false, true, false)]
        [TestCase(true, true, false)]
        public void EitherGuestCanOptOutOfPranks(bool actor, bool target, bool expected)
        {
            Assert.AreEqual(expected, HangoutRules.PranksAllowed(actor, target));
            Assert.AreEqual(expected, HangoutRules.PranksAllowed(target, actor), "protection is mutual");
        }

        [Test]
        public void LeavingFriendsDoNotBreakTheNextFriendCycle()
        {
            Assert.AreEqual(0, HangoutRules.NextFriend(new ulong[] { 7, 11 }, 3, 9));
            Assert.AreEqual(-1, HangoutRules.NextFriend(null, 3, 9));
            Assert.AreEqual(1, HangoutRules.NextFriend(new ulong[] { 3, 11 }, 3, 11));
        }

        [Test]
        public void TagNeedsTwoPlayersAndOnlyOneGameAtATime()
        {
            Assert.IsFalse(HangoutRules.CanStartTag(false, 1));
            Assert.IsTrue(HangoutRules.CanStartTag(false, 2));
            Assert.IsFalse(HangoutRules.CanStartTag(true, 6), "a running game can't be restarted from under everyone");
            for (int roll = -9; roll <= 9; roll++)
            {
                int pick = HangoutRules.PickIt(3, roll);
                Assert.That(pick, Is.InRange(0, 2), $"roll {roll}");
            }
            Assert.AreEqual(-1, HangoutRules.PickIt(0, 4));
        }

        [Test]
        public void OnlyItsSlapPassesTagAndNeverStraightBack()
        {
            const ulong it = 7, friend = 11, other = 13, nobody = HangoutRules.NoTag;
            Assert.IsTrue(HangoutRules.PassesTag(it, it, friend, nobody, 10f, 0f));
            Assert.IsFalse(HangoutRules.PassesTag(it, friend, other, nobody, 10f, 0f), "only IT tags");
            Assert.IsFalse(HangoutRules.PassesTag(nobody, it, friend, nobody, 10f, 0f), "no game, no tag");
            Assert.IsFalse(HangoutRules.PassesTag(it, it, it, nobody, 10f, 0f));
            // Friend just handed it to IT: no tag-back until the window closes; anyone else is fair game.
            Assert.IsFalse(HangoutRules.PassesTag(it, it, friend, friend, 10f, 10f + HangoutRules.TagBackSeconds - .01f));
            Assert.IsTrue(HangoutRules.PassesTag(it, it, other, friend, 10f, 10f + HangoutRules.TagBackSeconds));
            Assert.IsTrue(HangoutRules.PassesTag(it, it, friend, friend, 13.5f, 13f));
        }

        [Test]
        public void TagWinnerHasTheLeastTimeItAndTiesGoToWhoeverPlayedFirst()
        {
            Assert.AreEqual(1, HangoutRules.TagWinner(new[] { 40f, 12f, 90f }));
            Assert.AreEqual(0, HangoutRules.TagWinner(new[] { 0f, 0f, 30f }));
            Assert.AreEqual(-1, HangoutRules.TagWinner(new float[0]));
            Assert.AreEqual("TAG'S OVER · MAYA WINS (00:12 IT) · KAI WAS IT 01:30",
                HangoutRules.TagResults(new[] { "Kai", " maya " }, new[] { 90.4f, 12.9f }));
            Assert.AreEqual("TAG'S OVER · KAI WINS (00:00 IT)", HangoutRules.TagResults(new[] { "Kai", "Maya" }, new[] { 0f, 0f }));
            Assert.AreEqual("TAG'S OVER", HangoutRules.TagResults(new[] { "Kai" }, new[] { 1f, 2f }));
        }

        [Test]
        public void TagHudSaysWhoIsItAndHowLongIsLeft()
        {
            Assert.AreEqual("YOU'RE IT · SLAP SOMEONE · 02:59", HangoutRules.TagStatus(true, "Kai", -1f, 178.2f));
            Assert.AreEqual("TAG · KAI IS IT · 14 m · 00:01", HangoutRules.TagStatus(false, "Kai", 13.6f, .2f));
            Assert.AreEqual("TAG · SOMEBODY IS IT · 00:00", HangoutRules.TagStatus(false, "", -1f, -3f));
            Assert.AreEqual("TAG! KAI IS IT · LEAST TIME IT IN 03:00 WINS", HangoutRules.TagStarted("kai"));
            // Every announcement fits the item notice and the announcement feed.
            Assert.LessOrEqual(HangoutRules.TagResults(new[] { "ABCDEFGHIJKLMNOP", "QRSTUVWXYZABCDEF" }, new[] { 1f, 5000f }).Length, 125);
        }

        [TestCase(0f)] [TestCase(90f)] [TestCase(211f)]
        public void GatherSpotsAreDistinctAndClearOfTheHostAndEachOther(float yaw)
        {
            Vector3 host = new Vector3(3f, 1f, -2f);
            Assert.Less(Vector3.Distance(HangoutRules.GatherSpot(host, yaw, 0), host + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * HangoutRules.GatherFirstRing), .0001f,
                "the first guest lands in front of the host, facing them");
            for (int a = 0; a < HangoutRules.GatherSlots; a++)
            {
                Vector3 spot = HangoutRules.GatherSpot(host, yaw, a);
                Assert.AreEqual(host.y, spot.y, .0001f);
                Assert.GreaterOrEqual(Vector3.Distance(spot, host), HangoutRules.GatherFirstRing - .0001f);
                for (int b = a + 1; b < HangoutRules.GatherSlots; b++)
                    Assert.Greater(Vector3.Distance(spot, HangoutRules.GatherSpot(host, yaw, b)), HangoutRules.GatherSpacing, $"slots {a} and {b}");
            }
        }

        [Test]
        public void GatherAnnouncementCountsWhoCouldNotMakeIt()
        {
            Assert.AreEqual("KAI CALLED EVERYONE OVER", HangoutRules.Gathered("Kai", 3, 0));
            Assert.AreEqual("KAI CALLED EVERYONE OVER · 2 COULDN'T MAKE IT", HangoutRules.Gathered("Kai", 1, 2));
            Assert.AreEqual("KAI CALLED EVERYONE OVER · NOBODY COULD MAKE IT", HangoutRules.Gathered("Kai", 0, 4));
        }
    }
}
#endif
