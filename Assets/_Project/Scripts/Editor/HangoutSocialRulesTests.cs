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
    }
}
#endif
