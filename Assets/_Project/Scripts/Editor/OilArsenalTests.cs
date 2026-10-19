#if UNITY_EDITOR
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    public class OilArsenalTests
    {
        [TestCase(2f)] [TestCase(5f)] [TestCase(16f)]
        public void PullReachesAxeDistanceWithinItsLifetime(float start)
        {
            var position=new Vector3(0,0,start);
            for(float time=0;time<OilArsenalRules.SlideDuration;time+=.02f)
                position+=OilArsenalRules.SlideVelocity(-position,Vector3.zero,position.magnitude,.02f)*.02f;
            Assert.That(position.magnitude,Is.EqualTo(OilArsenalRules.ReachDistance).Within(.01f));
            Assert.Less(OilArsenalRules.ReachDistance,2.4f,"Must finish within existing axe reach.");
        }
        [Test]
        public void SteeringCannotReverseThePullOrExceedSidewaysControl()
        {
            var velocity=OilArsenalRules.SlideVelocity(Vector3.forward,Vector3.back*100+Vector3.right*100,10,.02f);
            Assert.That(velocity.z,Is.EqualTo(OilArsenalRules.SlideSpeed).Within(.001f));
            Assert.That(velocity.x,Is.EqualTo(1.25f).Within(.001f));
            Assert.AreEqual(0,velocity.y);
        }
        [Test]
        public void PullStopsAtReachEvenOnLongFrame()
        {
            float distance=OilArsenalRules.ReachDistance+.1f;
            var step=OilArsenalRules.SlideVelocity(Vector3.forward,Vector3.zero,distance,.25f)*.25f;
            Assert.That(step.magnitude,Is.EqualTo(.1f).Within(.001f));
            Assert.AreEqual(Vector3.zero,OilArsenalRules.SlideVelocity(Vector3.forward,Vector3.one,1,0));
        }
        [TestCase(0,6,false,false)] [TestCase(1,8,false,false)]
        [TestCase(2,8,true,false)] [TestCase(3,8,true,true)]
        public void UnlocksFollowEliminations(int kills,int capacity,bool spray,bool rush)
        {
            Assert.AreEqual(capacity,OilArsenalRules.Capacity(kills));
            Assert.AreEqual(spray,OilArsenalRules.SprayUnlocked(kills));
            Assert.AreEqual(rush,OilArsenalRules.RushUnlocked(kills));
        }
        [TestCase("RequestOilGunRpc")] [TestCase("RequestOilSprayRpc")] [TestCase("RequestOilRushRpc")]
        public void AbilitiesRequireObjectOwnership(string method)
        {
            var info=typeof(NetworkPlayerCharacter).GetMethod(method);
            Assert.AreEqual(RpcInvokePermission.Owner,info.GetCustomAttribute<RpcAttribute>().InvokePermission);
            foreach(var attribute in info.GetCustomAttributesData())
                if(attribute.AttributeType==typeof(RpcAttribute))Assert.AreEqual(SendTo.Server,(SendTo)attribute.ConstructorArguments[0].Value);
        }
    }
}
#endif
