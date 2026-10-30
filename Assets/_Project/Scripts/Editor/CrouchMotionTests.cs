#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.Motion;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class CrouchMotionTests
    {
        [TestCase("Hunter")]
        [TestCase("Survivor")]
        [TestCase("CC4MalikRetailStaff")]
        [TestCase("CC4MalikShopper")]
        [TestCase("CC4Nia")]
        [TestCase("CC4IceSpice")]
        [TestCase("CC4Aubs")]
        [TestCase("CC4Jalen")]
        public void CrouchClipsStayLowAndKeepHandsBelowShoulders(string name)
        {
            string key = name.StartsWith("CC4") ? name.Substring(3) : null;
            string model = key == null ? $"Assets/_Project/Recovered/Models/Original{name}.phmesh" : CC4Survivors.RigPath(key);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(model);
            Assert.IsNotNull(asset, model);
            var source = AssetDatabase.LoadAssetAtPath<TextAsset>($"Assets/_Project/Resources/Motion/{name}Pack.bytes");
            Assert.IsNotNull(source, name);
            var pack = MotionPack.FromBytes(source.bytes);
            var obj = Object.Instantiate(asset);
            try
            {
                var binding = MotionRigBinding.Bind(obj, pack);
                Assert.IsNotNull(binding, name + " skeleton does not match pack");
                var bones = obj.GetComponentsInChildren<Transform>(true);
                Transform Bone(string boneName) => System.Array.Find(bones, b => b.name == boneName);
                var head = Bone("head"); var leftHand = Bone("hand_l"); var rightHand = Bone("hand_r");
                var leftShoulder = Bone("upperarm_l"); var rightShoulder = Bone("upperarm_r");
                Assert.IsNotNull(head); Assert.IsNotNull(leftHand); Assert.IsNotNull(rightHand);
                float standingHead = head.position.y;
                foreach (var clipName in new[] { "idle_crouch", "crouch_f", "crouch_b", "crouch_l", "crouch_r" })
                {
                    var clip = pack.Get(clipName);
                    Assert.IsNotNull(clip, name + ": " + clipName);
                    Assert.IsTrue(clip.loop, clipName);
                    if (clipName != "idle_crouch") Assert.Greater(clip.nominalSpeed, .2f, clipName + " needs travel for foot-speed matching");
                    for (int phase = 0; phase < 20; phase++)
                    {
                        binding.ApplyClip(clip, clip.duration * phase / 20f);
                        Assert.Less(head.position.y, standingHead - .15f, name + " " + clipName + " lost its crouch");
                        Assert.Less(leftHand.position.y, leftShoulder.position.y + .02f, name + " " + clipName + " raises left hand");
                        Assert.Less(rightHand.position.y, rightShoulder.position.y + .02f, name + " " + clipName + " raises right hand");
                    }
                }
            }
            finally { Object.DestroyImmediate(obj); }
        }
    }
}
#endif
