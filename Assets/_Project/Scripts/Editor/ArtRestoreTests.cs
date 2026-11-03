#if UNITY_EDITOR
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;

namespace ProjectHollywood.Editor.Tests
{
    public class ArtRestoreTests
    {
        [TestCase("BasicAsymmetricalMultiplayer/Model/Std_Skin_Head_Normal.png")]
        [TestCase("Millionaire_Mansions/Textures/T_Mansion_01_n.png")]
        public void SourcePngNormalMaps_AreDecodedWithPositiveTangentZ(string relative)
        {
            var texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
            try
            {
                Assert.IsTrue(ImageConversion.LoadImage(texture,System.IO.File.ReadAllBytes("Assets/_Project/Recovered/Textures/"+relative)));
                Vector3 sum=Vector3.zero;
                for(int y=0;y<16;y++)for(int x=0;x<16;x++)
                {var c=texture.GetPixel(x*texture.width/16,y*texture.height/16);sum+=new Vector3(c.r,c.g,c.b);}
                sum/=256;Assert.Greater(sum.z,.8f);Assert.Greater(sum.z,sum.x+.2f);Assert.Greater(sum.z,sum.y+.2f);
            }
            finally{Object.DestroyImmediate(texture);}
        }

        [TestCase("OriginalHunter",111,1.84f)]
        [TestCase("OriginalSurvivor",68,1.82f)]
        public void SourceCharacters_HaveValidSkinWeightsAndHumanScale(string name,int count,float height)
        {
            var go=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Recovered/Models/"+name+".phmesh");
            Assert.IsNotNull(go);var skin=go.GetComponent<SkinnedMeshRenderer>();Assert.IsNotNull(skin);
            Assert.AreEqual(count,skin.bones.Length);Assert.AreEqual(count,skin.sharedMesh.bindposes.Length);
            Assert.AreEqual(height,skin.sharedMesh.bounds.size.y,.03f);
            foreach(var w in skin.sharedMesh.boneWeights)
            {
                Assert.AreEqual(1f,w.weight0+w.weight1+w.weight2+w.weight3,.0002f);
                Assert.That(w.boneIndex0,Is.InRange(0,count-1));
            }
        }

        [Test]
        public void OriginalMansion_HasSourceGeometryAndUsableGameplayMarkers()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Mansion.unity",OpenSceneMode.Single);
            Assert.GreaterOrEqual(Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Length,2000);
            var match=Object.FindFirstObjectByType<MatchStateNetwork>();Assert.IsNotNull(match);
            Assert.AreEqual(3,match.hunterSpawnPoints.Length);Assert.AreEqual(4,match.survivorSpawnPoints.Length);
            Assert.GreaterOrEqual(Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None).Length,1);
            Assert.AreEqual(3,Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None).Length);
            Assert.GreaterOrEqual(Object.FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None).Length,13);
            Physics.SyncTransforms();
            foreach(var tr in match.hunterSpawnPoints.Concat(match.survivorSpawnPoints))
            {
                Assert.IsTrue(GameplayPhysics.CanOccupy(tr.position,1.8f,.38f,null),tr.name);
                Assert.IsTrue(Physics.Raycast(tr.position+Vector3.up*.05f,Vector3.down,.3f,~0,QueryTriggerInteraction.Ignore),"Spawn needs supporting floor "+tr.name);
            }
            foreach(var spot in Object.FindObjectsByType<HidingSpotInteractable>())
            {
                Assert.IsTrue(GameplayPhysics.CanOccupy(spot.entryPoint.position,1.8f,.38f,null),"Hiding exit capsule clearance");
                Assert.IsTrue(Physics.Raycast(spot.entryPoint.position+Vector3.up*.05f,Vector3.down,.3f,~0,QueryTriggerInteraction.Ignore),"Hiding exit needs supporting floor");
            }
        }

        [Test]
        public void Menu_HasOriginalCharacterAndFont()
        {
            // The recovered environment was replaced by the club stage (MainMenuStageTests); Diddy and the font stay.
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainMenu.unity",OpenSceneMode.Single);
            Assert.IsNotNull(Object.FindFirstObjectByType<MainMenuUI>());
            var actor=Object.FindFirstObjectByType<RecoveredCharacterAnimation>(FindObjectsInactive.Include);Assert.IsNotNull(actor);
            Assert.IsTrue(actor.menuPose);Assert.IsNotNull(actor.idle);
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Font>("Assets/Resources/OriginalMenuFont.ttf"));
        }

        [Test]
        public void NetworkPrefab_UsesSourceSkinnedCharactersAndPreservesGameplayProps()
        {
            var go=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/NetworkPlayer.prefab");
            var player=go.GetComponent<NetworkPlayerCharacter>();
            Assert.IsNotNull(player.hunterVisualRoot.GetComponent<SkinnedMeshRenderer>());
            // The CC4 survivors' root holds every look (SurvivorLooks); their skinned meshes are its children.
            Assert.IsNotNull(player.survivorVisualRoot.GetComponent<SurvivorLooks>());
            Assert.IsNotNull(player.survivorVisualRoot.GetComponentInChildren<SkinnedMeshRenderer>(true));
            Assert.IsNotNull(player.equippedBatVisual);Assert.IsNotNull(player.equippedOilVisual);
            Assert.IsNotNull(player.hunterVisualRoot.GetComponent<RecoveredCharacterAnimation>().walk);
        }
    }
}
#endif
