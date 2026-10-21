#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class WeaponPolishTests
    {
        [Test]
        public void WeaponArtShipsWithWorkingTexturesShadersAndSpatialSounds()
        {
            foreach(string name in new[]{"Gunmetal","Steel","Label","Glass","Oil","BlueCap","PlayerOilCoat","Hidden","Cryo","Chrono","PressureLight","Beam","OilStream","Droplet","Mist","OilDecal"})
            {
                var m=Resources.Load<Material>("WeaponPolish/M_"+name);Assert.IsNotNull(m,name);
                Assert.IsFalse(m.shader.name.Contains("InternalError"),name);
                if(name=="Gunmetal"||name=="Label"||name=="OilDecal")Assert.IsNotNull(m.GetTexture("_BaseMap"),name+" must use its supplied art");
            }
            foreach(string kind in new[]{"Oil","Cryo","Chrono"})
            {var clip=Resources.Load<AudioClip>("WeaponPolish/Shot_"+kind);Assert.IsNotNull(clip);Assert.AreEqual(1,clip.channels);Assert.That(clip.length,Is.InRange(.2f,.8f));}
            Assert.AreEqual(0,Resources.Load<Material>("WeaponPolish/M_OilDecal").GetFloat("_ZWrite"),"Liquid may not turn into an opaque sheet");
            Assert.Less(Resources.Load<Material>("WeaponPolish/M_Glass").color.a,.15f,"PET shell must be clear");
            Assert.Less(Resources.Load<Material>("WeaponPolish/M_Oil").color.a,.15f,"Mineral oil must be clear");
            Assert.AreEqual("Universal Render Pipeline/Complex Lit",Resources.Load<Material>("WeaponPolish/M_PlayerOilCoat").shader.name);
        }
        [Test]
        public void ModelsNeverIntroduceCollisionAndPressureIndicatorsCannotLieWhenEmpty()
        {
            var root=new GameObject("Weapon art contract");
            try
            {
                var gun=WeaponModelFactory.OilGun(root.transform);var ray=WeaponModelFactory.UtilityGun(root.transform);
                WeaponModelFactory.Axe(root.transform);WeaponModelFactory.Bottle(root.transform);WeaponModelFactory.Bat(root.transform);WeaponModelFactory.Spatula(root.transform);
                foreach(var kind in new[]{Gadget.PaparazziCamera,Gadget.AirHorn,Gadget.Subpoena})WeaponModelFactory.GadgetModel(root.transform,kind,1);
                Assert.IsEmpty(root.GetComponentsInChildren<Collider>(true));Assert.IsEmpty(root.GetComponentsInChildren<Rigidbody>(true));
                Assert.Greater(gun.muzzle.localPosition.z,.5f);Assert.Greater(ray.muzzle.localPosition.z,.5f);
                gun.Pressure(0,8);Assert.IsTrue(gun.indicators.All(r=>r.sharedMaterial==WeaponModelFactory.Material("Rubber")));
                var empty=gun.needle.localRotation;gun.Pressure(8,8);
                Assert.IsTrue(gun.indicators.All(r=>r.sharedMaterial==WeaponModelFactory.Material("PressureLight")));
                Assert.Greater(Quaternion.Angle(empty,gun.needle.localRotation),60);
                foreach(var mesh in root.GetComponentsInChildren<MeshFilter>())Assert.IsTrue(GameplayPhysics.IsFinite(mesh.sharedMesh.bounds.size));
            }
            finally{Object.DestroyImmediate(root);}
        }
    }

    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest,Timeout(180000)]
        public IEnumerator WeaponPolishConfirmedShotsAndThrowKeepServerRulesAndCleanUp()
        {
            SceneManager.sceneLoaded+=PrepareSceneIdsForEditor;SessionController.Instance.preferredRole=PlayerRole.Hunter;
            var host=SessionController.Instance.StartLocalHostAsync("127.0.0.1",7896,"NetworkTest");
            yield return Until(()=>host.IsCompleted,"Host startup timed out");Assert.IsTrue(host.Result.success,host.Result.errorMessage);
            yield return Until(()=>NetworkPlayerCharacter.LocalPlayer&&MatchStateNetwork.Instance&&MatchStateNetwork.Instance.IsSpawned,"Lobby did not load");
            var hunter=NetworkPlayerCharacter.LocalPlayer;var match=MatchStateNetwork.Instance;hunter.SetLobbyReadyRpc(true);
            var guest=match.SpawnBotSurvivorServer();guest.GetComponent<SurvivorTactics>().enabled=false;
            match.RequestAdvanceRoundOrEndServerRpc();yield return null;match.RequestAdvanceRoundOrEndServerRpc();yield return null;
            yield return Until(()=>match.Phase.Value==MatchPhase.Playing,"Match did not start");
            hunter.IsBot.Value=true;hunter.GetComponent<HunterBotController>().enabled=false;
            var spot=FindOpenSpot(hunter.transform.position,out _);
            void Place(float distance=6)
            {hunter.TeleportServer(spot+Vector3.up*.06f,0);guest.TeleportServer(spot+new Vector3(0,.06f,distance),180);Physics.SyncTransforms();}
            Place();hunter.SelectHunterEquipmentServer(HunterEquipment.OilGun);
            yield return Until(()=>!hunter.ActionBusy,"Equip did not finish");
            var skin=guest.survivorVisualRoot.GetComponentInChildren<SkinnedMeshRenderer>(true);
            Assert.IsNotNull(skin);var dry=skin.sharedMaterials;
            var sharedBase=dry[0].GetTexture("_BaseMap");float drySmoothness=dry[0].GetFloat("_Smoothness");
            foreach(var info in hunter.hunterVisualRoot.GetComponentsInChildren<RecoveredModelInfo>(true))
            {
                int axe=System.Array.IndexOf(info.materialSlots,"Axe");if(axe<0)continue;
                Assert.AreEqual("M_Hidden",info.GetComponent<SkinnedMeshRenderer>().sharedMaterials[axe].name,"Embedded source axe must not overlap the selected gun");
            }
            hunter.OilGunPressure.Value=hunter.OilGunCapacity;int before=hunter.OilGunPressure.Value,hp=guest.Health.Value;
            hunter.PerformOilGunServer(0);
            yield return Until(()=>guest.IsOilSliding.Value,"Oil did not apply its confirmed pull");
            Assert.AreEqual(before-1,hunter.OilGunPressure.Value);Assert.AreEqual(hp,guest.Health.Value,"Oil visuals cannot apply extra damage");
            Assert.Greater(WeaponFx.LiveShotCount,0);yield return null;CaptureWeapons("ingame_oil",hunter,guest);
            Assert.Greater(Vector3.Dot(hunter.GetComponent<OilArsenalPresentation>().GunModel.forward,hunter.transform.forward),.8f,"Nozzle should face the shot instead of pointing out of the palm");
            var coating=guest.GetComponent<OilCoatingPresentation>();Assert.IsNotNull(coating);
            yield return Until(()=>coating.Wetness>.9f,"Confirmed oil hit did not coat the target");
            Assert.Greater(coating.CoatedRendererCount,0);var wet=skin.sharedMaterials;
            Assert.AreNotSame(dry[0],wet[0]);Assert.AreSame(sharedBase,wet[0].GetTexture("_BaseMap"),"Clear oil must preserve skin and clothing art");
            Assert.Greater(wet[0].GetFloat("_ClearCoatMask"),.9f);
            Assert.AreEqual(drySmoothness,dry[0].GetFloat("_Smoothness"),"Oil must never modify the shared dry material");
            Assert.AreEqual(0,hunter.GetComponent<OilCoatingPresentation>().Wetness,"A dry player must not inherit another player's wetness");
            // Compare only the coat at the exact same pose, camera and frame.
            skin.sharedMaterials=dry;CaptureCoating("player_dry",guest);
            skin.sharedMaterials=wet;CaptureCoating("player_oiled",guest);
            yield return Until(()=>!guest.IsOilSliding.Value&&!hunter.ActionBusy,"Oil pull did not finish");Place();
            guest.FreezeCharges.Value=2;guest.FreezeFireCooldown.Value=0;guest.PerformSurvivorRayServer(false,0);
            yield return Until(()=>hunter.FrozenRemaining.Value>0,"Freeze shot did not land");
            Assert.AreEqual(1,guest.FreezeCharges.Value);Assert.AreEqual(before-1,hunter.OilGunPressure.Value);
            yield return null;CaptureWeapons("ingame_freeze",guest,hunter);
            yield return Until(()=>hunter.FrozenRemaining.Value<=0&&!guest.ActionBusy,"Freeze did not expire");Place();
            yield return Until(()=>coating.Wetness==0,"Oil coat did not dry when its status expired");
            Assert.AreEqual(0,coating.CoatedRendererCount);Assert.AreSame(dry[0],skin.sharedMaterials[0],"Dry material must be restored after oil expires");
            guest.TimeCharges.Value=2;guest.TimeFireCooldown.Value=0;guest.PerformSurvivorRayServer(true,0);
            yield return Until(()=>hunter.TimeSlowRemaining.Value>0,"Time shot did not land");Assert.AreEqual(1,guest.TimeCharges.Value);
            yield return null;CaptureWeapons("ingame_chrono",guest,hunter);
            yield return Until(()=>hunter.TimeSlowRemaining.Value<=0&&!guest.ActionBusy,"Slow did not expire");
            Place();hunter.BabyOilCount.Value=2;hunter.SelectHunterEquipmentServer(HunterEquipment.Throwable);
            yield return Until(()=>!hunter.ActionBusy,"Bottle equip did not finish");yield return null;
            var held=hunter.hunterVisualRoot.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Slippin' & Slippin' oil bottle"&&t.parent==hunter.hunterVisualRoot.transform);
            Assert.IsTrue(held.gameObject.activeInHierarchy,"Selected bottle must remain visible while idle");
            hunter.PerformThrowBabyOilServer(0);
            yield return Until(()=>Object.FindFirstObjectByType<BabyOilProjectile>()!=null,"Thrown bottle did not spawn");Assert.AreEqual(1,hunter.BabyOilCount.Value);
            yield return Until(()=>GameObject.Find("BabyOilSlickPuddle")!=null,"Bottle did not produce its confirmed slick");yield return null;
            var puddle=GameObject.Find("BabyOilSlickPuddle");Assert.IsNotNull(puddle.GetComponent<BabyOilSlickZone>());
            Assert.IsTrue(puddle.GetComponentsInChildren<Collider>().All(c=>!c.enabled),"Slick artwork cannot obstruct movement");
            Assert.IsNotNull(puddle.GetComponent<WeaponSlickVisual>());CaptureWeapons("ingame_slick",hunter,guest);
            var art=puddle.transform.Find("Oil slick grounded artwork");Assert.IsNotNull(art);
            Assert.Less(art.position.y,spot.y+.25f,"A bottle striking a character must leave its spill artwork on the floor");
            var pickup=Object.FindObjectsByType<WorldItemPickup>().FirstOrDefault(p=>p.itemType==PickupItemType.BabyOil);
            Assert.IsNotNull(pickup);Assert.IsNotNull(pickup.GetComponent<WeaponPickupArtMarker>());
            Assert.AreEqual("Slippin' & Slippin' oil bottle",pickup.visualRoot.name);
            foreach(var style in new[]{WeaponShotStyle.Oil,WeaponShotStyle.Cryo,WeaponShotStyle.Chrono})WeaponFx.Shot(spot+Vector3.up,spot+Vector3.up+Vector3.right*3,style,false);
            for(int i=0;i<WeaponFx.MaxLiveShots+4;i++)WeaponFx.Shot(spot+Vector3.up,spot+Vector3.up+Vector3.right*3,WeaponShotStyle.Oil,false);
            Assert.LessOrEqual(WeaponFx.LiveShotCount,WeaponFx.MaxLiveShots);
            float deadline=Time.realtimeSinceStartup+3;while(WeaponFx.LiveShotCount>0&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.AreEqual(0,WeaponFx.LiveShotCount,"Transient effects must release themselves");
            Assert.IsEmpty(Object.FindObjectsByType<WeaponShotFx>());
            File.WriteAllText(WeaponPolishBuilder.Output+"/live_verification.txt","PASS: host-confirmed oil pull consumes one pressure without damage; target alone receives a clear coat preserving its textures, the shared dry material is unchanged, and expiry restores the originals; embedded axe hidden and nozzle aligned; freeze and time shots consume one charge and apply their existing statuses; selected bottle stays visible, pickups use the same clear bottle, throw consumes one bottle and creates the existing slick logic with non-blocking art; shot effects are capped and clean up.\n");
        }
        static void CaptureCoating(string file,NetworkPlayerCharacter player)
        {
            var originalLights=Object.FindObjectsByType<Light>().Where(l=>l.type==LightType.Directional&&l.enabled).ToArray();
            foreach(var l in originalLights)l.enabled=false;
            var ambient=RenderSettings.ambientLight;var mode=RenderSettings.ambientMode;
            RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=new Color(.12f,.14f,.17f);
            var renderers=player.survivorVisualRoot.GetComponentsInChildren<Renderer>();var layers=renderers.Select(r=>r.gameObject.layer).ToArray();
            foreach(var r in renderers)r.gameObject.layer=31;
            var lights=new GameObject("Wetness review lights");
            foreach(float side in new[]{-1f,1f})
            {
                var light=new GameObject("Grazing white light").AddComponent<Light>();light.transform.SetParent(lights.transform);
                light.type=LightType.Directional;light.intensity=side<0?1.2f:.6f;light.transform.rotation=Quaternion.Euler(side<0?35:20,player.transform.eulerAngles.y+(side<0?160:20),0);
            }
            var go=new GameObject("Coating review camera");var camera=go.AddComponent<Camera>();camera.fieldOfView=36;camera.nearClipPlane=.04f;
            camera.cullingMask=1<<31;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.025f,.035f,.05f);
            var cameraData=go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();cameraData.renderPostProcessing=true;
            var volume=lights.AddComponent<UnityEngine.Rendering.Volume>();volume.isGlobal=true;
            var profile=ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();volume.sharedProfile=profile;
            profile.Add<UnityEngine.Rendering.Universal.Tonemapping>().mode.Override(UnityEngine.Rendering.Universal.TonemappingMode.ACES);
            camera.transform.position=player.transform.position+player.transform.forward*3.4f+player.transform.right*1.5f+Vector3.up*1.4f;
            camera.transform.LookAt(player.transform.position+Vector3.up*1.05f);
            var rt=new RenderTexture(1000,1000,24){antiAliasing=4};camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
            var png=new Texture2D(1000,1000,TextureFormat.RGB24,false);png.ReadPixels(new Rect(0,0,1000,1000),0,0);png.Apply();File.WriteAllBytes(WeaponPolishBuilder.Output+"/"+file+".png",png.EncodeToPNG());
            RenderTexture.active=null;camera.targetTexture=null;Object.DestroyImmediate(rt);Object.DestroyImmediate(png);Object.DestroyImmediate(go);Object.DestroyImmediate(lights);
            Object.DestroyImmediate(profile);
            for(int i=0;i<renderers.Length;i++)renderers[i].gameObject.layer=layers[i];
            foreach(var l in originalLights)l.enabled=true;
            RenderSettings.ambientMode=mode;RenderSettings.ambientLight=ambient;
        }
        static void CaptureWeapons(string file,NetworkPlayerCharacter actor,NetworkPlayerCharacter target)
        {
            Directory.CreateDirectory(WeaponPolishBuilder.Output);
            var go=new GameObject("Live weapon review camera");var camera=go.AddComponent<Camera>();camera.fieldOfView=58;camera.nearClipPlane=.04f;
            camera.transform.position=actor.transform.position+actor.transform.right*2.2f+Vector3.up*1.7f-actor.transform.forward*1.8f;
            camera.transform.LookAt(Vector3.Lerp(actor.transform.position,target.transform.position,.55f)+Vector3.up*1.1f);
            var data=go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();data.renderPostProcessing=true;
            var rt=new RenderTexture(1600,900,24){antiAliasing=4};camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
            var png=new Texture2D(1600,900,TextureFormat.RGB24,false);png.ReadPixels(new Rect(0,0,1600,900),0,0);png.Apply();File.WriteAllBytes(WeaponPolishBuilder.Output+"/"+file+".png",png.EncodeToPNG());
            RenderTexture.active=null;camera.targetTexture=null;Object.Destroy(rt);Object.Destroy(png);Object.Destroy(go);
        }
    }
}
#endif
