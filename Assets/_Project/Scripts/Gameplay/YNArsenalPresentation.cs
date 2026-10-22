using System.Collections.Generic;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    // Cosmetics follow replicated equipment/status; hits, ammo and durations remain server-owned.
    [DefaultExecutionOrder(200)]
    public sealed class YNArsenalPresentation:MonoBehaviour
    {
        NetworkPlayerCharacter _player;
        Transform _gun,_hand,_ice,_chrono,_switch,_batGrip;
        WeaponModelRig _rig;TrailRenderer _batTrail;
        float _shotAge=10;bool _timeMode;
        Vector3 _shotEnd;
        readonly List<AnimationState> _animationStates=new List<AnimationState>(4);
        readonly List<float> _animationSpeeds=new List<float>(4);
        float _animationFactor=1;
        // Arm IK: how far into the two-handed ray-gun hold the arms are, and the skeleton's arm bones.
        float _hold;SurvivorArms _arms;
        // grip_r sits on the wrist with the fingers along -z, the index side +y and the palm +x. The barrel runs out along
        // the knuckles, the top of the gun is on the index side and the pistol grip sits in the curled fingers.
        static readonly Vector3 GunInHand=new Vector3(.035f,.094f,-.062f),GunEuler=new Vector3(-8,180,0),SupportPalm=new Vector3(0,-.075f,.2f);
        public Transform GunModel=>_gun;
        public Transform Muzzle=>_rig?.muzzle;
        public static void Attach(NetworkPlayerCharacter player)
        {if(!player.GetComponent<YNArsenalPresentation>())player.gameObject.AddComponent<YNArsenalPresentation>().Build(player);}
        void Build(NetworkPlayerCharacter player)
        {
            _player=player;_rig=WeaponModelFactory.UtilityGun(player.survivorVisualRoot.transform);_gun=_rig.root;
            foreach(var hand in player.survivorVisualRoot.GetComponentsInChildren<Transform>(true))
            {string n=hand.name.ToLowerInvariant();if((n=="hand_r"||n=="cc_base_r_hand")&&!_hand)_hand=hand;}
            // CC4 survivors carry a grip socket turned onto the old hand axes, so the tuned offsets still fit.
            foreach(var socket in player.survivorVisualRoot.GetComponentsInChildren<Transform>(true))if(socket.name=="grip_r"){_hand=socket;break;}
            if(player.equippedBatVisual)player.equippedBatVisual.SetActive(false);
            _batGrip=WeaponModelFactory.Bat(player.survivorVisualRoot.transform);player.equippedBatVisual=_batGrip.gameObject;
            _batTrail=WeaponFx.SwingTrail(_batGrip,new Vector3(0,.78f,0),false);
            _ice=WeaponModelFactory.Root(player.transform,"Freeze status — faceted ice");
            for(int i=0;i<8;i++)
            {
                float a=i*Mathf.PI/4;
                var shard=WeaponModelFactory.Shape(_ice,"Crystal shard",new[]{new Vector2(-.065f,0),new Vector2(-.08f,.22f),new Vector2(0,.68f),new Vector2(.085f,.26f),new Vector2(.045f,0)},.08f,"Cryo",new Vector3(Mathf.Cos(a)*.42f,.12f+(i%2)*.35f,Mathf.Sin(a)*.42f));
                shard.localRotation=Quaternion.Euler(12,i*45,18);
            }
            WeaponModelFactory.Ring(_ice,"Cryo ice collar",.47f,new Vector3(0,.12f,0),"Cryo",.016f,48,new Vector3(90,0,0));
            _chrono=WeaponModelFactory.Root(player.transform,"Time status — clockwork halos");
            foreach(float y in new[]{.45f,1.2f})
            {
                WeaponModelFactory.Ring(_chrono,"Chrono halo",.55f,new Vector3(0,y,0),"Chrono",.014f,48,new Vector3(90,0,0));
                for(int i=0;i<12;i++){float a=i*Mathf.PI/6;var t=WeaponModelFactory.Box(_chrono,"Clock tick",new Vector3(Mathf.Cos(a)*.56f,y,Mathf.Sin(a)*.56f),new Vector3(.045f,.012f,.015f),"Chrono",.002f);t.localRotation=Quaternion.Euler(0,-a*Mathf.Rad2Deg,0);}
            }
            _switch=WeaponModelFactory.Root(player.transform,"Switch stance ring");
            WeaponModelFactory.Ring(_switch,"Switch field",.8f,new Vector3(0,.07f,0),"Chrono",.018f,64,new Vector3(90,0,0));
        }
        void LateUpdate()
        {
            if(!_player||!_gun)return;
            bool visible=_player.IsSpawned&&_player.IsAlive.Value&&!_player.IsHidden.Value&&!_player.IsRecoveryProxy.Value;
            bool survivor=visible&&_player.Role.Value==Networking.PlayerRole.Survivor&&_player.survivorVisualRoot.activeInHierarchy&&!_player.HandsOccupiedByMechanics;
            bool utility=survivor&&_player.EquippedSurvivorWeapon.Value!=SurvivorWeapon.Bat&&(_player.FreezeCharges.Value>0||_player.TimeCharges.Value>0||_shotAge<.5f);
            _gun.gameObject.SetActive(utility);
            _hold=Mathf.MoveTowards(_hold,utility?1:0,Time.deltaTime/.15f);
            _arms??=SurvivorArms.Of(_player);
            bool ik=_arms!=null&&_arms.RightArm&&_hand&&_hand.name=="grip_r";
            // Both hands on the gun, held up at the chest and aimed: the arm is posed to the gun, then the gun rides the hand.
            PoseGun(ik);
            WeaponGrip.Follow(_batGrip,_hand,_player.transform,new Vector3(.32f,1.1f,.3f),Vector3.zero,new Vector3(0,90,-90),.8f);
            _batGrip.gameObject.SetActive(survivor&&!utility&&_player.BatDurability.Value>0&&!_player.HoldingSpatula);
            _shotAge+=Time.deltaTime;float kick=Mathf.Sin(Mathf.Clamp01(_shotAge/.18f)*Mathf.PI);
            _gun.position-=_gun.forward*(kick*.025f);_gun.rotation*=Quaternion.Euler(-kick*4,0,0);_rig.Kick(_shotAge/.18f);
            if(ik&&_hold>0&&utility&&_arms.LeftArm&&!SurvivorHold.Pouring(_player))SteadyGun(_hold);
            bool time=_player.EquippedSurvivorWeapon.Value==SurvivorWeapon.TimeGun;
            if(time!=_timeMode){_timeMode=time;_rig.RayColour(time);}
            bool swing=survivor&&!utility&&!_player.HoldingSpatula&&_player.ActionBusy&&_player.ActionState.Value.kind==CharacterAction.Bat&&_player.ActionElapsed>CombatTimeline.BatContact-.08f&&_player.ActionElapsed<CombatTimeline.BatContact+.13f;
            if(swing&&!_batTrail.emitting)_batTrail.Clear();_batTrail.emitting=swing;
            _ice.gameObject.SetActive(visible&&_player.FrozenRemaining.Value>0);
            _chrono.gameObject.SetActive(visible&&!_player.IsCloaked.Value&&_player.TimeSlowRemaining.Value>0);
            _switch.gameObject.SetActive(visible&&!_player.IsCloaked.Value&&_player.SwitchActive.Value);
            ApplyAnimationFactor(_player.FrozenRemaining.Value>0?0:_player.TimeSlowRemaining.Value>0?YNArsenalRules.TimeSpeed:1);
            _chrono.Rotate(0,Time.deltaTime*45,0);
        }
        // Where the gun should be: in front of the right side of the chest, pointing where the guest looks (shots point at
        // their end), pitch kept to what an arm can hold. The right hand's socket is then solved onto it.
        void PoseGun(bool ik)
        {
            if(ik&&_hold>0)HoldGun(_hold);
            WeaponGrip.Follow(_gun,_hand,_player.transform,new Vector3(.32f,1.15f,.3f),GunInHand,GunEuler,.8f);
            if(!ik)WeaponGrip.Aim(_gun,_player.transform,_shotAge<.35f?_shotEnd-_gun.position:_player.FlashlightDirection);
        }
        void HoldGun(float weight)
        {
            var actor=_player.transform;
            Vector3 aim=_shotAge<.35f?_shotEnd-(actor.position+Vector3.up*1.3f):_player.FlashlightDirection;
            if(aim.sqrMagnitude<.001f)aim=actor.forward;aim.Normalize();
            Vector3 flat=Vector3.ProjectOnPlane(aim,Vector3.up);
            if(flat.sqrMagnitude<.01f||Vector3.Dot(flat.normalized,actor.forward)<.25f)flat=actor.forward;
            flat.Normalize();
            float pitch=Mathf.Clamp(Mathf.Asin(Mathf.Clamp(aim.y,-1f,1f))*Mathf.Rad2Deg,-25f,35f)*Mathf.Deg2Rad;
            Vector3 dir=flat*Mathf.Cos(pitch)+Vector3.up*Mathf.Sin(pitch);
            Quaternion gunRot=Quaternion.LookRotation(dir,Vector3.up);
            // Hung off the shoulder rather than the feet, so it drops with a crouched run instead of covering the face.
            Vector3 gunPos=_arms.upperR.position-Vector3.up*.25f-actor.right*.04f+flat*.3f;
            Quaternion gripRot=gunRot*Quaternion.Inverse(Quaternion.Euler(GunEuler));
            Vector3 gripPos=gunPos-gripRot*GunInHand;
            TwoBoneIK.HandForSocket(_arms.handR,_hand,gripPos,gripRot,out var handPos,out var handRot);
            TwoBoneIK.Solve(_arms.upperR,_arms.lowerR,_arms.handR,handPos,handRot,actor.right*.5f-Vector3.up*.85f-actor.forward*.2f,weight);
        }

        // The other hand cupped palm-up under the front of the receiver, fingers across and the thumb along the barrel.
        void SteadyGun(float weight)
        {
            var actor=_player.transform;
            Vector3 palm=_gun.TransformPoint(SupportPalm),hint=-actor.right*.6f-Vector3.up*.75f;
            if(!_arms.gripL){TwoBoneIK.Solve(_arms.upperL,_arms.lowerL,_arms.handL,palm-_gun.forward*.06f,Quaternion.identity,hint,weight,false);return;}
            // grip_l: fingers +z, index side -y, palm -x.
            Vector3 fingers=Vector3.ProjectOnPlane(_gun.right*.75f+_gun.forward*.6f,_gun.up).normalized,x=-_gun.up;
            Quaternion socketRot=Quaternion.LookRotation(fingers,Vector3.Cross(fingers,x));
            Vector3 socketPos=palm-socketRot*new Vector3(-.035f,0,.075f);
            TwoBoneIK.HandForSocket(_arms.handL,_arms.gripL,socketPos,socketRot,out var handPos,out var handRot);
            TwoBoneIK.Solve(_arms.upperL,_arms.lowerL,_arms.handL,handPos,handRot,hint,weight);
        }

        public void Fire(Vector3 origin,Vector3 end,bool timeGun,bool hit)
        {
            _shotAge=0;_shotEnd=end;
            _arms??=SurvivorArms.Of(_player);
            PoseGun(_arms!=null&&_arms.RightArm&&_hand&&_hand.name=="grip_r");
            if(_rig?.muzzle)origin=_rig.muzzle.position;
            WeaponFx.Shot(origin,end,timeGun?WeaponShotStyle.Chrono:WeaponShotStyle.Cryo,hit);
            WeaponSfx.Play(timeGun?WeaponShotStyle.Chrono:WeaponShotStyle.Cryo,origin);_player?.WeaponFireFeel(false,hit);
        }
        void ApplyAnimationFactor(float factor)
        {
            if(Mathf.Approximately(factor,_animationFactor))return;
            if(_animationStates.Count==0&&factor!=1)
                foreach(var animation in _player.hunterVisualRoot.GetComponentsInChildren<Animation>(true))
                    foreach(AnimationState state in animation){_animationStates.Add(state);_animationSpeeds.Add(state.speed);}
            for(int i=0;i<_animationStates.Count;i++)if(_animationStates[i]!=null)_animationStates[i].speed=_animationSpeeds[i]*factor;
            _animationFactor=factor;
        }
        void OnDestroy()=>ApplyAnimationFactor(1);
    }
}
