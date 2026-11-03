using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>Cosmetic models, pressure state and effects. Server gameplay remains in OilArsenal.</summary>
    [DefaultExecutionOrder(200)]
    public sealed class OilArsenalPresentation:MonoBehaviour
    {
        NetworkPlayerCharacter _player;
        Transform _gun,_axe,_bottle,_rightHand;
        WeaponModelRig _gunRig;
        TrailRenderer _rushTrail,_axeTrail;
        float _shotAge=10;
        Vector3 _shotEnd;
        public Vector3 axeGripEuler=new Vector3(0,90,-90);
        public Vector3 gunGripEuler=new Vector3(0,90,-90);
        public Transform Muzzle=>_gunRig?.muzzle;
        public Transform GunModel=>_gun;
        public Transform AxeModel=>_axe;
        public static void Attach(NetworkPlayerCharacter player)
        {
            if(player.GetComponent<OilArsenalPresentation>())return;
            player.gameObject.AddComponent<OilArsenalPresentation>().Build(player);
        }
        void Build(NetworkPlayerCharacter player)
        {
            _player=player;var parent=player.hunterVisualRoot.transform;
            OilCoatingPresentation.Attach(player);
            // The recovered character has its original axe baked into a skinned material slot.
            // Hide only that slot; preserve the recovered mesh, weights and skeleton.
            foreach(var info in parent.GetComponentsInChildren<RecoveredModelInfo>(true))
            {
                var renderer=info.GetComponent<SkinnedMeshRenderer>();if(!renderer||info.materialSlots==null)continue;
                var materials=renderer.sharedMaterials;
                for(int i=0;i<materials.Length&&i<info.materialSlots.Length;i++)if(info.materialSlots[i]=="Axe")materials[i]=WeaponModelFactory.Material("Hidden");
                renderer.sharedMaterials=materials;
            }
            _gunRig=WeaponModelFactory.OilGun(parent);_gun=_gunRig.root;
            _axe=WeaponModelFactory.Axe(parent);_bottle=WeaponModelFactory.Bottle(parent);
            _axeTrail=WeaponFx.SwingTrail(_axe,new Vector3(.35f,.56f,0),true);
            foreach(var t in parent.GetComponentsInChildren<Transform>(true))
            {
                string n=t.name.ToLowerInvariant();if(n=="hand_r"||n=="cc_base_r_hand")_rightHand=t;
            }
            if(player.equippedOilVisual)player.equippedOilVisual.SetActive(false);
            var trailObject=new GameObject("Oil rush and slide wet wake");trailObject.transform.SetParent(player.transform,false);trailObject.transform.localPosition=new Vector3(0,.08f,0);
            _rushTrail=trailObject.AddComponent<TrailRenderer>();_rushTrail.sharedMaterial=WeaponFx.FxMaterial("OilStream");
            _rushTrail.time=.32f;_rushTrail.startWidth=.38f;_rushTrail.endWidth=.035f;
            _rushTrail.startColor=new Color(.9f,.97f,1,.8f);_rushTrail.endColor=new Color(.9f,.97f,1,0);
            _rushTrail.generateLightingData=true;_rushTrail.numCornerVertices=3;
            _rushTrail.minVertexDistance=.12f;_rushTrail.emitting=false;
        }
        void LateUpdate()
        {
            if(!_player||!_gun)return;
            bool actorVisible=_player.IsSpawned&&_player.IsAlive.Value&&!_player.IsHidden.Value&&!_player.IsRecoveryProxy.Value;
            bool visible=actorVisible&&_player.Role.Value==Networking.PlayerRole.Hunter&&_player.hunterVisualRoot.activeInHierarchy&&!_player.HandsOccupiedByMechanics;
            var equipment=_player.ActiveHunterEquipment.Value;
            _gun.gameObject.SetActive(visible&&equipment==HunterEquipment.OilGun);
            _axe.gameObject.SetActive(visible&&equipment==HunterEquipment.Axe);
            bool released=_player.ActionBusy&&_player.ActionState.Value.kind==CharacterAction.Throw&&_player.ActionElapsed>=CombatTimeline.ThrowContact;
            _bottle.gameObject.SetActive(visible&&equipment==HunterEquipment.Throwable&&_player.BabyOilCount.Value>0&&!released);
            _rushTrail.emitting=actorVisible&&(_player.OilRushRemaining.Value>0||_player.IsOilSliding.Value);
            WeaponGrip.Follow(_gun,_rightHand,_player.transform,new Vector3(.32f,1.12f,.3f),new Vector3(.02f,.015f,0),gunGripEuler,.8f);
            WeaponGrip.Aim(_gun,_player.transform,_shotAge<.35f?_shotEnd-_gun.position:_player.FlashlightDirection);
            WeaponGrip.Follow(_axe,_rightHand,_player.transform,new Vector3(.32f,1.05f,.25f),new Vector3(.02f,0,0),axeGripEuler,.8f);
            WeaponGrip.Follow(_bottle,_rightHand,_player.transform,new Vector3(.32f,1.15f,.3f),Vector3.zero,axeGripEuler);
            _shotAge+=Time.deltaTime;float kick=Mathf.Sin(Mathf.Clamp01(_shotAge/.2f)*Mathf.PI);
            _gun.position-=_gun.forward*(kick*.035f);_gun.rotation*=Quaternion.Euler(-kick*6,0,0);
            _gunRig.Kick(_shotAge/.2f);_gunRig.Pressure(_player.OilGunPressure.Value,_player.OilGunCapacity);
            float age=_player.ActionElapsed;
            bool swing=visible&&equipment==HunterEquipment.Axe&&_player.ActionBusy&&_player.ActionState.Value.kind==CharacterAction.Axe&&age>CombatTimeline.AxeContact-.1f&&age<CombatTimeline.AxeContact+.13f;
            if(swing&&!_axeTrail.emitting)_axeTrail.Clear();_axeTrail.emitting=swing;
            if(_player.equippedOilVisual)_player.equippedOilVisual.SetActive(false);
        }
        public void Fire(Vector3 start,Vector3 end,bool hit)
        {
            _shotAge=0;_shotEnd=end;
            WeaponGrip.Follow(_gun,_rightHand,_player.transform,new Vector3(.32f,1.12f,.3f),new Vector3(.02f,.015f,0),gunGripEuler,.8f);
            WeaponGrip.Aim(_gun,_player.transform,end-_gun.position);
            if(_gunRig?.muzzle)start=_gunRig.muzzle.position;
            WeaponFx.Shot(start,end,WeaponShotStyle.Oil,hit);
            WeaponSfx.Play(WeaponShotStyle.Oil,start);
            _player?.WeaponFireFeel(true,hit);
        }
        public void Rush()
        {
            if(_rushTrail)_rushTrail.Clear();
            var splash=new GameObject("Oil rush launch splash"){layer=2};
            WeaponFx.Burst(splash.transform,"Rush kick-up droplets",_player.transform.position+Vector3.up*.12f,Vector3.up,new Color(.92f,.98f,1,.9f),20,2.4f,.14f,.65f,false,true);
            Destroy(splash,.85f);
        }
    }
}
