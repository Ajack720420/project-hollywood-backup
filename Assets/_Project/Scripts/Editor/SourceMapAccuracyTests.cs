#if UNITY_EDITOR
using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using ProjectHollywood.Player;

namespace ProjectHollywood.Editor.Tests
{
    public class SourceMapAccuracyTests
    {
        [TestCase("Mansion",2486,6)]
        [TestCase("MainMenu",1041,1)]
        public void SavedSourceNodes_HaveUniqueCompleteIdsAndCorrectSignedTransforms(string name,int expected,int primitiveCount)
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/"+name+".unity",OpenSceneMode.Single);
            var nodes=UnityEngine.Object.FindObjectsByType<RecoveredPlacementInfo>(FindObjectsInactive.Include,FindObjectsSortMode.None).Where(i=>i.sourceMap==name).ToArray();
            Assert.AreEqual(expected,nodes.Length);Assert.AreEqual(expected,nodes.Select(i=>i.sourceId).Distinct().Count());
            Assert.AreEqual(primitiveCount,nodes.Count(i=>i.sourcePackage.StartsWith("/Engine/")));
            Assert.AreEqual(0,UnityEngine.Object.FindObjectsByType<RecoveredModelInfo>(FindObjectsInactive.Include,FindObjectsSortMode.None).Count(i=>i.GetComponent<RecoveredPlacementInfo>()==null));
            foreach(var node in nodes)
            {
                var actual=node.transform.localToWorldMatrix;float tolerance=.0001f+node.transform.lossyScale.magnitude*3e-7f;
                for(int row=0;row<4;row++)for(int column=0;column<4;column++)Assert.AreEqual(node.expectedMatrix[row*4+column],actual[row,column],tolerance,node.sourceId);
                var renderer=node.GetComponent<Renderer>();Assert.AreEqual(node.sourceVisible&&!node.sourceHidden&&!node.sourceEditorOnly,renderer.enabled&&node.gameObject.activeInHierarchy,node.sourceId);
                if((node.collisionEnabled??"").EndsWith("NoCollision")||node.collisionProfile=="NoCollision")foreach(var collider in node.GetComponents<Collider>())Assert.IsFalse(collider.enabled,node.sourceId);
            }
        }
        [Test]
        public void SavedTerrain_Preserves59ComponentsAndLinearUncompressedPaintMasks()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Mansion.unity",OpenSceneMode.Single);
            var terrain=UnityEngine.Object.FindObjectsByType<RecoveredPlacementInfo>().Where(i=>i.sourceClass=="LandscapeComponent").ToArray();Assert.AreEqual(59,terrain.Length);
            foreach(var tile in terrain)
            {
                Assert.IsNotNull(tile.GetComponent<MeshCollider>());Assert.IsTrue(tile.GetComponent<MeshCollider>().enabled);
                var material=tile.GetComponent<Renderer>().sharedMaterial;Assert.AreEqual("ProjectHollywood/RecoveredLandscape",material.shader.name);
                var mask=(TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(material.GetTexture("_Weights")));
                Assert.IsFalse(mask.sRGBTexture);Assert.AreEqual(TextureImporterCompression.Uncompressed,mask.textureCompression);Assert.AreEqual(TextureWrapMode.Clamp,mask.wrapMode);
            }
        }
        [TestCase("Mansion",82)]
        [TestCase("MainMenu",15)]
        public void SavedLights_HaveSourceProvenanceAndNoInventedExtraEnabledLight(string name,int expected)
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/"+name+".unity",OpenSceneMode.Single);
            var lights=UnityEngine.Object.FindObjectsByType<Light>();Assert.AreEqual(expected,lights.Count(l=>l.GetComponent<RecoveredSourceComponentInfo>()!=null));
            Assert.IsTrue(lights.Where(l=>l.GetComponent<RecoveredSourceComponentInfo>()==null).All(l=>!l.enabled));
        }
        [TestCase("Mansion",33)]
        [TestCase("MainMenu",5)]
        public void SourceDecalsAndExposure_RetainValidatedInputs(string name,int decalCount)
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/"+name+".unity",OpenSceneMode.Single);
            // Shader pass lookup follows the active render pipeline, initialized
            // by rendering rather than scene deserialization alone.
            SceneExposureBridge.MeasureLuminance(Camera.main);
            var decals=UnityEngine.Object.FindObjectsByType<DecalProjector>();Assert.AreEqual(decalCount,decals.Length);
            foreach(var decal in decals)
            { Assert.IsTrue(decal.IsValid(),decal.name+" shader="+decal.material.shader.name+" passes="+decal.material.passCount);Assert.AreEqual(Vector3.zero,decal.pivot);Assert.AreEqual(DecalScaleMode.ScaleInvariant,decal.scaleMode);Assert.IsNotNull(decal.GetComponentInParent<RecoveredSourceComponentInfo>()); }
            var exposure=UnityEngine.Object.FindFirstObjectByType<SceneExposureBridge>();Assert.IsNotNull(exposure);Assert.AreEqual(7,exposure.sourceCompensationCurve.length);
            Assert.AreEqual(-10,exposure.minimumEV100);Assert.AreEqual(20,exposure.maximumEV100);
            Assert.AreEqual(1.0059359f,exposure.sourceCompensationCurve.Evaluate(.9958711f),.00001f);
            Assert.GreaterOrEqual(exposure.samplingInterval,1);Assert.IsTrue(Camera.main.GetUniversalAdditionalCameraData().renderPostProcessing);
        }
        [TestCase("MI_Veg_Palm")]
        [TestCase("MI_Veg_Palm1")]
        [TestCase("MI_Veg_Tree_Fir")]
        public void SourceLeafCards_UseVerifiedMaskedTwoSidedAlpha(string name)
        {
            var material=AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Recovered/Materials/"+name+".mat");Assert.IsNotNull(material);
            Assert.IsTrue(material.IsKeywordEnabled("_ALPHATEST_ON"));Assert.AreEqual(1,material.GetFloat("_AlphaClip"));Assert.AreEqual(.3333f,material.GetFloat("_Cutoff"),.00001f);Assert.AreEqual(0,material.GetFloat("_Cull"));Assert.IsNotNull(material.GetTexture("_BaseMap"));
        }
    }
}
#endif
