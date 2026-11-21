#if UNITY_EDITOR
using System;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Motion;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    public class FullerCharacterMotionTests
    {
        [TestCase("Darius_Cole_OutfitV2")]
        [TestCase("Maya_Brooks")]
        public void RunningDoesNotStretchTheHands(string key)
        {
            var sourceAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Characters/PlayableCast20261111/CurationSource.prefab");
            var liveAsset = AssetDatabase.LoadAssetAtPath<GameObject>(CC4Survivors.VisualPath);
            Assert.IsNotNull(sourceAsset); Assert.IsNotNull(liveAsset);
            var original = Object.Instantiate(sourceAsset); var edited = Object.Instantiate(liveAsset);
            var originalMesh = new Mesh(); var editedMesh = new Mesh();
            try
            {
                var sourceLooks = original.GetComponent<SurvivorLooks>(); var liveLooks = edited.GetComponent<SurvivorLooks>();
                sourceLooks.Apply(Array.FindIndex(sourceLooks.looks, look => look.key == key), true);
                liveLooks.Apply(Array.FindIndex(liveLooks.looks, look => look.key == key), true);
                var pack = MotionPack.Load(liveLooks.PackName); var clip = pack.Get("run_f");
                MotionRigBinding.Bind(original, pack).ApplyClip(clip, clip.duration * .25f);
                MotionRigBinding.Bind(edited, pack).ApplyClip(clip, clip.duration * .25f);
                var sourceBody = sourceLooks.Active.group.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name.EndsWith("_CC_Base_Body"));
                var editedBody = liveLooks.Active.group.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name.EndsWith("_CC_Base_Body"));
                sourceBody.BakeMesh(originalMesh); editedBody.BakeMesh(editedMesh);
                var oldVertices = originalMesh.vertices; var newVertices = editedMesh.vertices; var weights = sourceBody.sharedMesh.boneWeights;
                Assert.AreEqual(oldVertices.Length, newVertices.Length);
                foreach (var side in new[] { "hand_l", "hand_r" })
                {
                    var hand = sourceBody.bones.First(b => b && b.name == side);
                    bool IsHand(int i) => sourceBody.bones[i] && sourceBody.bones[i].IsChildOf(hand);
                    Vector3? translation = null; int count = 0;
                    for (int i = 0; i < weights.Length; i++)
                    {
                        var w = weights[i];
                        float handWeight = (IsHand(w.boneIndex0) ? w.weight0 : 0) + (IsHand(w.boneIndex1) ? w.weight1 : 0) +
                                           (IsHand(w.boneIndex2) ? w.weight2 : 0) + (IsHand(w.boneIndex3) ? w.weight3 : 0);
                        if (handWeight < .9999f) continue;
                        Vector3 delta = newVertices[i] - oldVertices[i];
                        if (!translation.HasValue) translation = delta;
                        Assert.Less(Vector3.Distance(translation.Value, delta), .003f, key + " " + side + " distorted while running");
                        count++;
                    }
                    Assert.Greater(count, 30, key + " " + side + " should have enough vertices to verify");
                }
            }
            finally { Object.DestroyImmediate(originalMesh); Object.DestroyImmediate(editedMesh); Object.DestroyImmediate(original); Object.DestroyImmediate(edited); }
        }
    }
}
#endif
