#if UNITY_EDITOR
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    public class CombatFeedbackTests
    {
        [TestCase(100)]
        [TestCase(45)]
        [TestCase(0)]
        public void WarningDoesNotTintHealthyOrEliminatedPlayers(int hp)
            => Assert.AreEqual(0, CombatFeedbackRules.LowHealthAlpha(hp, 100, 0, 0));

        [Test]
        public void LowHealthWarningCalmsAndFreshDamageRearmsIt()
        {
            float fresh = CombatFeedbackRules.LowHealthAlpha(25, 100, 0, 0);
            float calm = CombatFeedbackRules.LowHealthAlpha(25, 100, 20, 0);
            Assert.Greater(fresh, 0);
            Assert.Less(calm, fresh * .15f);
            Assert.AreEqual(fresh, CombatFeedbackRules.LowHealthAlpha(25, 100, 0, 0));
            Assert.AreEqual(0, CombatFeedbackRules.LowHealthAlpha(25, 0, 0, 0));
        }

        [Test]
        public void TakingDamageShakesHarderThanLandingAHit()
        {
            Assert.Greater(CombatFeedbackRules.ShakeTrauma(CombatFeedbackKind.Damage, 10), CombatFeedbackRules.ShakeTrauma(CombatFeedbackKind.Hit, 10));
            Assert.Greater(CombatFeedbackRules.ShakeTrauma(CombatFeedbackKind.Damage, 50), CombatFeedbackRules.ShakeTrauma(CombatFeedbackKind.Damage, 10));
            Assert.LessOrEqual(CombatFeedbackRules.ShakeTrauma(CombatFeedbackKind.Damage, 999), 1f);
            Assert.AreEqual(0, CombatFeedbackRules.ShakeTrauma(CombatFeedbackKind.Heal, 25));
        }

        [Test]
        public void HitMarkerPopsThenSettles()
        {
            Assert.AreEqual(1.6f, CombatFeedbackRules.MarkerPunch(0), .001f);
            Assert.AreEqual(1f, CombatFeedbackRules.MarkerPunch(.12f), .001f);
            Assert.AreEqual(1f, CombatFeedbackRules.MarkerPunch(5f), .001f);
        }

        [Test]
        public void HurtFlashFadesOutAndSpeedKickNeedsRealSpeed()
        {
            Assert.AreEqual(.4f, CombatFeedbackRules.FlashAlpha(0, .4f, .45f), .001f);
            Assert.Less(CombatFeedbackRules.FlashAlpha(.3f, .4f, .45f), .1f);
            Assert.AreEqual(0, CombatFeedbackRules.FlashAlpha(.45f, .4f, .45f));
            Assert.AreEqual(0, CombatFeedbackRules.SpeedFovKick(true, true, .5f));
            Assert.AreEqual(0, CombatFeedbackRules.SpeedFovKick(false, false, 6f));
            Assert.Greater(CombatFeedbackRules.SpeedFovKick(false, true, 6f), CombatFeedbackRules.SpeedFovKick(true, false, 6f));
        }

        [TestCase(0, 1, 0)]
        [TestCase(1, 0, 90)]
        [TestCase(-1, 0, -90)]
        [TestCase(0, -1, 180)]
        public void DamageDirectionUsesCameraBearing(float x, float z, float expected)
            => Assert.AreEqual(expected, CombatFeedbackRules.ThreatBearing(Vector3.forward,
                Vector3.forward, new Vector3(x, 50, z)), .01f);

        [Test]
        public void DamageDirectionFallsBackWhenCameraLooksStraightDown()
            => Assert.AreEqual(90, CombatFeedbackRules.ThreatBearing(Vector3.down,
                Vector3.forward, Vector3.right), .01f);

        [Test]
        public void FeedbackIsPublishedByServerToOwnerOnly()
        {
            var method = typeof(NetworkPlayerCharacter).GetMethod("PresentCombatFeedbackRpc");
            var rpc = method.GetCustomAttribute<RpcAttribute>();
            Assert.AreEqual(RpcInvokePermission.Server, rpc.InvokePermission);
            foreach (var attribute in method.GetCustomAttributesData())
                if (attribute.AttributeType == typeof(RpcAttribute))
                    Assert.AreEqual(SendTo.Owner, (SendTo)attribute.ConstructorArguments[0].Value);
        }
    }
}
#endif
