using System.Collections.Generic;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    public partial class NetworkPlayerCharacter
    {
        public NetworkVariable<int> OilGunPressure=new NetworkVariable<int>(6);
        public NetworkVariable<int> OilEliminations=new NetworkVariable<int>(0);
        public NetworkVariable<bool> IsOilSliding=new NetworkVariable<bool>(false);
        public NetworkVariable<float> OilSlideRemaining=new NetworkVariable<float>(0);
        public NetworkVariable<float> OilFireCooldown=new NetworkVariable<float>(0);
        public NetworkVariable<float> OilSprayCooldown=new NetworkVariable<float>(0);
        public NetworkVariable<float> OilRushCooldown=new NetworkVariable<float>(0);
        public NetworkVariable<float> OilRushRemaining=new NetworkVariable<float>(0);
        public int OilGunCapacity=>OilArsenalRules.Capacity(OilEliminations.Value)+MatchVarietyRules.CapacityBonus(MatchStateNetwork.KitNow);
        // Unlocked by eliminations, or from the start with the Entourage kit (MatchVarietyRules).
        public bool SprayUnlocked=>HasPower(DiddyPower.Spray);
        public bool RushUnlocked=>HasPower(DiddyPower.Rush);
        private NetworkPlayerCharacter _oilPullSource;
        /// <summary>Host: guests this Diddy's oil has started pulling in this match (streams, sprays, switch bursts).</summary>
        public int OilPullsLanded { get; private set; }
        private float _oilRecharge, _oilImmunity, _oilBlockedTime;
        private Vector3 _oilRushDirection;

        private void InitializeOilPresentation()
        {
            if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                OilArsenalPresentation.Attach(this);
                if(IsOwner&&!IsBot.Value&&!IsRecoveryProxy.Value){UI.OilArsenalHud.Attach(this);UI.WeaponWheelHud.Attach(this);OilBottleAimPreview.Attach(this);if(SoloMatch.Practice)UI.PracticeHud.Attach(this);}
            }
        }

        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Owner)]
        public void RequestOilGunRpc(float pitch=0)=>PerformOilGunServer(pitch,false);
        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Owner)]
        public void RequestOilSprayRpc(float pitch=0)=>PerformOilGunServer(pitch,true);
        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Owner)]
        public void RequestOilRushRpc()=>PerformOilRushServer();
        // Owner aim: the point under the crosshair, so the shot goes where the player sees it go (the camera sits behind
        // and over the shoulder, so the camera's angles alone miss to the side and low).
        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Owner)]
        public void RequestOilGunAtRpc(Vector3 aim,bool wide=false,bool padAim=false)=>PerformOilGunAtServer(aim,wide,padAim);

        /// <summary>Owner: aiming with a stick or a finger (the oil gun's near-miss band is a little wider for them).</summary>
        public static bool PadAim=>GameControls.UsingController||TouchControls.Active;

        // The oil gun's own button: a quick shot that puts the axe straight back in his hand once it's fired, so the next
        // click after reeling someone in is a swing, not another squirt.
        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Owner)]
        public void RequestQuickOilGunAtRpc(Vector3 aim,bool padAim=false)
        {
            var before=ActionState.Value.sequence;
            PerformOilGunAtServer(aim,false,padAim);
            if(ActionState.Value.sequence!=before&&ActionState.Value.kind==CharacterAction.Fire)_axeAfterShot=true;
        }

        private bool _axeAfterShot;

        /// <summary>
        /// Owner, firing: where the oil gun goes. On a touch screen it locks onto the best guest in front of him in sight and
        /// range (CombatAimRules.TouchLock), so aiming is only pointing roughly their way, and the camera then follows them
        /// (the LOCK button's hold, LockOnRules) so the next shot is lined up too; otherwise the crosshair.
        /// </summary>
        public Vector3 OilAimPoint()
        {
            var target=TouchOilTarget();
            if(target==null)return CrosshairAimPoint();
            LockCameraOn(target);
            return target.transform.position+Vector3.up;
        }

        /// <summary>Owner: the guest the oil gun is locked onto, or null. On a pad only the lock-on does that; a touch screen also picks the best one in front.</summary>
        public NetworkPlayerCharacter TouchOilTarget()
        {
            if(Role.Value!=PlayerRole.Hunter)return null;
            Vector3 eye=transform.position+Vector3.up*1.35f;
            if(!TouchControls.Active)
            {
                var locked=GameControls.UsingController?LockOnTarget:null;
                return locked!=null&&CombatAimRules.TouchLock(transform.eulerAngles.y,eye,locked.transform.position+Vector3.up,OilArsenalRules.Range,out _)&&
                    GameplayPhysics.HasLineOfSight(eye,locked.transform.position+Vector3.up,transform,locked.transform)?locked:null;
            }
            // The camera is already held on someone: shoot them while the muzzle can reach.
            var held=LockOnTarget;
            if(held!=null&&CombatAimRules.TouchLock(transform.eulerAngles.y,eye,held.transform.position+Vector3.up,OilArsenalRules.Range,out _)&&
               GameplayPhysics.HasLineOfSight(eye,held.transform.position+Vector3.up,transform,held.transform))return held;
            NetworkPlayerCharacter best=null;float bestScore=float.MaxValue;
            foreach(var other in MechanicsActors)
            {
                if(other==null||other==this||!other.IsSpawned||!other.IsAlive.Value||other.IsHidden.Value||other.IsDealt||other.Role.Value!=PlayerRole.Survivor)continue;
                Vector3 chest=other.transform.position+Vector3.up;
                if(!CombatAimRules.TouchLock(transform.eulerAngles.y,eye,chest,OilArsenalRules.Range,out float score)||score>=bestScore)continue;
                if(!GameplayPhysics.HasLineOfSight(eye,chest,transform,other.transform))continue;
                best=other;bestScore=score;
            }
            return best;
        }

        public void PerformOilGunAtServer(Vector3 aim,bool wide,bool padAim=false)
        {
            if(!GameplayPhysics.IsFinite(aim)||IsCarryingGuest)return;
            CombatAimRules.AimAngles(transform.eulerAngles.y,transform.position+Vector3.up*1.35f,aim,out float yawOffset,out float pitch);
            PerformOilGunServer(pitch,wide,yawOffset,padAim);
        }

        public bool HasClearOilShotTo(NetworkPlayerCharacter target, out float pitch)
        {
            pitch = 0;
            if (!IsServer || !target) return false;
            Vector3 delta = target.transform.position + Vector3.up - (transform.position + Vector3.up * 1.35f);
            pitch = -Mathf.Atan2(delta.y, new Vector2(delta.x, delta.z).magnitude) * Mathf.Rad2Deg;
            return CastArsenalRay(transform.position + Vector3.up * 1.35f, transform.eulerAngles.y, pitch,
                OilArsenalRules.Range, OilArsenalRules.ShotRadius, out _) == target;
        }

        /// <summary>Would a stream reach this guest if he turned square on to them? (HasClearOilShotTo asks about the way he faces now.)</summary>
        public bool HasOpenOilLineTo(NetworkPlayerCharacter target, out float pitch)
        {
            pitch = 0;
            if (!IsServer || !target) return false;
            Vector3 delta = target.transform.position + Vector3.up - (transform.position + Vector3.up * 1.35f);
            float flat = new Vector2(delta.x, delta.z).magnitude;
            if (flat < .01f) return false;
            pitch = -Mathf.Atan2(delta.y, flat) * Mathf.Rad2Deg;
            return CastArsenalRay(transform.position + Vector3.up * 1.35f, Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg, pitch,
                OilArsenalRules.Range, OilArsenalRules.ShotRadius, out _) == target;
        }

        public void PerformOilGunServer(float pitch,bool wide=false,float yawOffset=0,bool padAim=false)
        {
            if (IsCarryingGuest) return;
            if (IsServer && SwitchActive.Value && !wide) { QueueSwitchShotServer(pitch, yawOffset, padAim); return; }
            if (SwitchActive.Value || SwitchBursting) return;
            if(!CanActServer||Role.Value!=PlayerRole.Hunter||IsHidden.Value||OilFireCooldown.Value>0||OilRushRemaining.Value>0||!GameplayPhysics.IsFinite(pitch))return;
            if(wide&&(!SprayUnlocked||OilSprayCooldown.Value>0))return;
            int cost=wide?3:1;if(OilGunPressure.Value<cost || ActionBusy || _vaultTimer > 0)return;
            ActiveHunterEquipment.Value=HunterEquipment.OilGun;
            BeginCharacterActionServer(CharacterAction.Fire,CombatTimeline.FireDuration,CombatTimeline.FireContact,
                ()=>ResolveOilGunServer(pitch,wide,Mathf.Clamp(yawOffset,-CombatAimRules.MaxAimYawOffset,CombatAimRules.MaxAimYawOffset),padAim));
        }

        private void ResolveOilGunServer(float pitch,bool wide,float yawOffset,bool padAim=false)
        {
            int cost=wide?3:1;if(OilGunPressure.Value<cost)return;
            OilGunPressure.Value-=cost;OilFireCooldown.Value=OilArsenalRules.FireCooldown;
            if(wide)OilSprayCooldown.Value=OilArsenalRules.SpreadCooldown;
            IsCloaked.Value=false;CloakRemaining.Value=0;
            var struck=new HashSet<ulong>();
            for(int ray=0;ray<(wide?3:1);ray++)
            {
                float yaw=transform.eulerAngles.y+yawOffset+(wide?(ray-1)*11f:0);
                Vector3 direction=Quaternion.Euler(Mathf.Clamp(pitch,-25,60),yaw,0)*Vector3.forward;
                Vector3 origin=transform.position+Vector3.up*1.35f;
                Vector3 point=origin+direction*OilArsenalRules.Range;
                NetworkPlayerCharacter target=null;
                var hits=Physics.SphereCastAll(origin,OilArsenalRules.ShotRadius,direction,OilArsenalRules.Range,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                System.Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
                foreach(var hit in hits)
                {
                    if(hit.transform.IsChildOf(transform))continue;
                    point=hit.point;target=hit.collider.GetComponentInParent<NetworkPlayerCharacter>();break;
                }
                // A near miss on a guest in the open still lands (CombatAimRules.OilAssistRadius), never through a wall.
                if(target==null||target.Role.Value!=PlayerRole.Survivor)
                {
                    var assisted=OilAssistTarget(origin,direction,Vector3.Distance(origin,point),struck,padAim);
                    if(assisted!=null){target=assisted;point=assisted.transform.position+Vector3.up;}
                }
                bool caught=target!=null&&struck.Add(target.NetworkObjectId)&&target.BeginOilSlideServer(this);
                if(!caught&&TryDropNpcAlongRayServer(origin,direction,OilArsenalRules.ShotRadius,ref point))caught=true;
                PresentOilShotRpc(origin+transform.right*.25f,point,caught);
            }
        }

        private NetworkPlayerCharacter OilAssistTarget(Vector3 origin,Vector3 direction,float maxAlong,HashSet<ulong> struck,bool padAim=false)
        {
            NetworkPlayerCharacter best=null;float bestLateral=float.MaxValue;
            foreach(var other in MechanicsActors)
            {
                if(other==null||other==this||!other.IsSpawned||!other.IsAlive.Value||other.IsHidden.Value||other.IsDealt||other.Role.Value!=PlayerRole.Survivor||struck.Contains(other.NetworkObjectId))continue;
                Vector3 chest=other.transform.position+Vector3.up;
                if(!CombatAimRules.WithinOilAssist(origin,direction,chest,maxAlong+.5f,padAim,out float lateral)||lateral>=bestLateral)continue;
                if(!GameplayPhysics.HasLineOfSight(origin,chest,transform,other.transform))continue;
                best=other;bestLateral=lateral;
            }
            return best;
        }

        public bool BeginOilSlideServer(NetworkPlayerCharacter source)
        {
            if(!IsServer||!IsSpawned||!IsAlive.Value||IsHidden.Value||IsDealt||IsRecoveryProxy.Value||Role.Value!=PlayerRole.Survivor||_vaultTimer>0||_oilImmunity>0||IsOilSliding.Value)return false;
            if(source==null||!source.CanActServer||source.Role.Value!=PlayerRole.Hunter||!WithinOilSight(source))return false;
            _oilPullSource=source;_oilBlockedTime=0;_vaultTimer=0;source.OilPullsLanded++;
            IsOilSliding.Value=true;OilSlideRemaining.Value=OilArsenalRules.SlideDuration;
            ApplyOilSlowCoreServer(4f);ResetMovementEpochServer();SendMovementSnapshot(true);
            return true;
        }

        private bool WithinOilSight(NetworkPlayerCharacter source)
        {
            return Vector3.Distance(transform.position,source.transform.position)<=OilArsenalRules.Range+1 &&
                GameplayPhysics.HasLineOfSight(transform.position+Vector3.up*.9f,source.transform.position+Vector3.up*.9f,transform,source.transform);
        }

        private void EndOilSlideServer()
        {
            bool wasSliding=IsOilSliding.Value;
            IsOilSliding.Value=false;OilSlideRemaining.Value=0;_oilPullSource=null;_oilBlockedTime=0;
            if(wasSliding){_oilImmunity=OilArsenalRules.SlideImmunity;ResetMovementEpochServer();RefreshVisualState();SendMovementSnapshot(true);}
        }

        private void TickOilArsenalServer(float dt)
        {
            _oilImmunity=Mathf.Max(0,_oilImmunity-dt);
            OilFireCooldown.Value=Mathf.Max(0,OilFireCooldown.Value-dt);
            OilSprayCooldown.Value=Mathf.Max(0,OilSprayCooldown.Value-dt);
            OilRushCooldown.Value=Mathf.Max(0,OilRushCooldown.Value-dt);
            bool playing=MatchStateNetwork.Instance!=null&&MatchStateNetwork.Instance.Phase.Value==MatchPhase.Playing;
            if(!playing||!IsAlive.Value||IsHidden.Value||IsRecoveryProxy.Value)
            {EndOilSlideServer();EndOilRushServer();return;}
            if(IsOilSliding.Value)
            {
                OilSlideRemaining.Value=Mathf.Max(0,OilSlideRemaining.Value-dt);
                if(OilSlideRemaining.Value<=0||_oilPullSource==null||!_oilPullSource.CanActServer||!WithinOilSight(_oilPullSource))EndOilSlideServer();
            }
            if(Role.Value==PlayerRole.Hunter&&OilGunPressure.Value<OilGunCapacity)
            {
                _oilRecharge+=dt;
                if(_oilRecharge>=OilArsenalRules.RechargeSeconds(OilEliminations.Value)*MatchVarietyRules.RechargeFactor(MatchStateNetwork.KitNow))
                {_oilRecharge=0;OilGunPressure.Value++;}
            }
            else _oilRecharge=0;
        }

        // Called only by the authoritative controller before ordinary on-foot simulation.
        private bool TickOilMovementServer(float dt)
        {
            if(IsOilSliding.Value)
            {
                if(_oilPullSource==null||!_oilPullSource.CanActServer||!WithinOilSight(_oilPullSource)||IsStunned.Value)
                {EndOilSlideServer();return false;}
                Vector3 toHunter=_oilPullSource.transform.position-transform.position;toHunter.y=0;
                if(toHunter.magnitude<=OilArsenalRules.ReachDistance+.04f){EndOilSlideServer();return false;}
                transform.rotation=Quaternion.Euler(0,_serverLookYaw,0);
                Vector3 steer=transform.right*_serverMoveInput.x+transform.forward*_serverMoveInput.y;
                Vector3 motion=OilArsenalRules.SlideVelocity(toHunter,steer,toHunter.magnitude,dt);
                MoveOilController(motion,dt);
                return true;
            }
            if(OilRushRemaining.Value>0)
            {
                if(!CanActServer){EndOilRushServer();return false;}
                MoveOilController(_oilRushDirection*OilArsenalRules.RushSpeed,dt);
                if(OilRushRemaining.Value>0&&RamWithOilRushServer())return true;
                if(OilRushRemaining.Value>0)
                {
                    OilRushRemaining.Value=Mathf.Max(0,OilRushRemaining.Value-dt);
                    if(OilRushRemaining.Value<=0)EndOilRushServer(true);
                }
                return true;
            }
            return false;
        }

        private void MoveOilController(Vector3 horizontal,float dt)
        {
            if(!_cc.enabled)_cc.enabled=true;
            _verticalVelocity=_cc.isGrounded?-2:_verticalVelocity+Config.GameConfig.Instance.gravity*dt;
            Vector3 before=transform.position;horizontal.y=_verticalVelocity;
            horizontal *= ArsenalSpeedFactor();
            _cc.Move(horizontal*dt);_serverJumpRequested=false;IsSprinting.Value=false;
            var moved=transform.position-before;moved.y=0;
            _oilBlockedTime=moved.sqrMagnitude<.00002f?_oilBlockedTime+dt:0;
            SyncedPosition.Value=transform.position;SyncedYaw.Value=transform.eulerAngles.y;
            if(_oilBlockedTime>.16f){EndOilSlideServer();EndOilRushServer();}
        }

        public void PerformOilRushServer()
        {
            if(!CanActServer||IsCarryingGuest||SwitchActive.Value||SwitchBursting||TimeSlowRemaining.Value>0||Role.Value!=PlayerRole.Hunter||IsHidden.Value||_vaultTimer>0||!RushUnlocked||OilRushCooldown.Value>0||OilRushRemaining.Value>0||OilGunPressure.Value<2)return;
            OilGunPressure.Value-=2;OilRushCooldown.Value=OilArsenalRules.RushCooldown;OilRushRemaining.Value=OilArsenalRules.RushDuration;
            _oilRushDirection=transform.forward;_oilBlockedTime=0;IsCloaked.Value=false;CloakRemaining.Value=0;
            ResetMovementEpochServer();SendMovementSnapshot(true);PresentOilRushRpc();
        }
        // A greased shoulder: rushing into a guest knocks them flat, ending the rush right there for the follow-up swing.
        private bool RamWithOilRushServer()
        {
            foreach(var other in MechanicsActors)
            {
                if(other==null||other==this||!other.IsSpawned||!other.IsAlive.Value||other.IsHidden.Value||other.IsDealt||other.Role.Value!=PlayerRole.Survivor)continue;
                Vector3 to=other.transform.position-transform.position;to.y=0;
                if(to.magnitude>OilArsenalRules.RamReach||Vector3.Dot(_oilRushDirection,to.normalized)<.3f||Mathf.Abs(other.transform.position.y-transform.position.y)>1f)continue;
                if(!GameplayPhysics.HasLineOfSight(transform.position+Vector3.up*.9f,other.transform.position+Vector3.up*.9f,transform,other.transform))continue;
                if(!other.TryKnockdownServer(MechanicsRules.StumbleKnockdown))continue;
                ItemNoticeRpc("OIL RUSH — KNOCKED FLAT");
                EndOilRushServer(true);
                return true;
            }
            return false;
        }

        private void EndOilRushServer(bool force=false)
        {
            if(OilRushRemaining.Value<=0&&!force)return;
            OilRushRemaining.Value=0;_oilBlockedTime=0;ResetMovementEpochServer();RefreshVisualState();SendMovementSnapshot(true);
        }

        private void CreditOilEliminationServer(ulong attackerId)
        {
            foreach(var hunter in FindObjectsByType<NetworkPlayerCharacter>())
            {
                if(hunter.Role.Value!=PlayerRole.Hunter||hunter.IsRecoveryProxy.Value||hunter.OwnerClientId!=attackerId)continue;
                hunter.OilEliminations.Value++;
                hunter.OilGunPressure.Value=Mathf.Min(hunter.OilGunCapacity,hunter.OilGunPressure.Value+2);
                hunter.PresentOilUnlockRpc(hunter.OilEliminations.Value);break;
            }
        }
        private void ResetOilArsenalServer()
        {
            IsOilSliding.Value=false;OilSlideRemaining.Value=0;_oilPullSource=null;_oilBlockedTime=_oilImmunity=_oilRecharge=0;
            OilEliminations.Value=0;OilGunPressure.Value=Role.Value==PlayerRole.Hunter?6:0;
            OilFireCooldown.Value=OilSprayCooldown.Value=OilRushCooldown.Value=OilRushRemaining.Value=0;
        }
        private void CancelOilMotionForTeleport()
        {EndOilSlideServer();EndOilRushServer();}

        [Rpc(SendTo.Everyone,InvokePermission=RpcInvokePermission.Server)]
        private void PresentOilShotRpc(Vector3 start,Vector3 end,bool hit)
        {
            GetComponent<OilArsenalPresentation>()?.Fire(start,end,hit);
            if(IsOwner)UI.OilArsenalHud.Notice(this,hit?"OIL HIT — CLOSE IN FOR THE AXE":"OIL SHOT",hit?1.3f:.45f);
        }
        [Rpc(SendTo.Everyone,InvokePermission=RpcInvokePermission.Server)]
        private void PresentOilRushRpc()=>GetComponent<OilArsenalPresentation>()?.Rush();

        [Rpc(SendTo.Owner,InvokePermission=RpcInvokePermission.Server)]
        private void PresentOilUnlockRpc(int kills)
        {
            // Powers come from the start-of-match set and the power case now (DiddyPowerSetRules); eliminations grow the tank.
            string message=kills==1?"ELIMINATION: PRESSURE TANK 8 · +2 PRESSURE":"ELIMINATION: +2 PRESSURE";
            UI.OilArsenalHud.Notice(this,message,4);
        }
    }
}
