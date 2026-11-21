using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    public partial class NetworkPlayerCharacter
    {
        public NetworkVariable<SurvivorWeapon> EquippedSurvivorWeapon = new NetworkVariable<SurvivorWeapon>(SurvivorWeapon.Bat);
        public NetworkVariable<int> FreezeCharges = new NetworkVariable<int>(0);
        public NetworkVariable<int> TimeCharges = new NetworkVariable<int>(0);
        public NetworkVariable<float> FreezeFireCooldown = new NetworkVariable<float>(0);
        public NetworkVariable<float> TimeFireCooldown = new NetworkVariable<float>(0);
        public NetworkVariable<float> FrozenRemaining = new NetworkVariable<float>(0);
        public NetworkVariable<float> FreezeImmunityRemaining = new NetworkVariable<float>(0);
        public NetworkVariable<float> TimeSlowRemaining = new NetworkVariable<float>(0);
        public NetworkVariable<float> TimeImmunityRemaining = new NetworkVariable<float>(0);
        public NetworkVariable<float> SwitchDragRemaining = new NetworkVariable<float>(0);
        public NetworkVariable<bool> SwitchActive = new NetworkVariable<bool>(false);
        public NetworkVariable<float> SwitchCharge = new NetworkVariable<float>(1);
        public NetworkVariable<float> SwitchRecoveryRemaining = new NetworkVariable<float>(0);
        public NetworkVariable<int> SwitchQueuedShots = new NetworkVariable<int>(0);
        public bool SwitchBursting => _switchBurstIndex < _switchBurstCount;
        private readonly Vector2[] _switchAim = new Vector2[YNArsenalRules.MaxQueuedShots];
        // Each queued shot's aim came from a stick or a finger (the oil gun's wider near-miss band, CombatAimRules).
        private readonly bool[] _switchPadAim = new bool[YNArsenalRules.MaxQueuedShots];
        private static readonly System.Collections.Generic.HashSet<ulong> s_SwitchNoneStruck = new System.Collections.Generic.HashSet<ulong>();
        private readonly RaycastHit[] _arsenalHits = new RaycastHit[32];
        private readonly Collider[] _arsenalOverlaps = new Collider[32];
        private float _switchQueueCooldown, _switchBurstTimer, _switchFieldTimer;
        private int _switchBurstIndex, _switchBurstCount;

        // Called only after the shared controller's menu/focus/typing/phase gates.
        private void GatherYNArsenalInput(ref GameplayInput gameplay)
        {
            var input = YNArsenalControls.Read();
            TickWeaponWheel(input, ref gameplay);
            if (input.slot >= 0)
            {
                _wheelUseSet = false; _wantEquipment = _wantWeapon = false;
                if (Role.Value == PlayerRole.Hunter) SelectHunterEquipmentRpc((HunterEquipment)input.slot);
                else SelectSurvivorWeaponRpc((SurvivorWeapon)input.slot);
            }
            if (Role.Value == PlayerRole.Hunter && input.switchMode) ToggleSwitchRpc();
            if (Role.Value == PlayerRole.Hunter && input.cycleWeapon)
            {
                // The wheel button's tap: fires a waiting Switch burst, or drops a slip trap picked by mistake. Otherwise nothing.
                if (SwitchActive.Value) ToggleSwitchRpc();
                else if (_wheelUseSet) _wheelUseSet = false;
            }
            if (input.quickTime) RequestSurvivorRayAtRpc(true, CrosshairAimPoint());
        }

        private void InitializeYNArsenalPresentation()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            YNArsenalPresentation.Attach(this);
            HangoutGunPresentation.Attach(this);
            if (IsOwner && !IsBot.Value && !IsRecoveryProxy.Value) UI.YNArsenalHud.Attach(this);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void SelectSurvivorWeaponRpc(SurvivorWeapon weapon)
        {
            if (CanActServer && !ActionBusy && Role.Value == PlayerRole.Survivor && !IsHidden.Value && YNArsenalRules.ValidWeapon(weapon))
                EquippedSurvivorWeapon.Value = weapon;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestSurvivorRayRpc(bool timeGun, float pitch) => PerformSurvivorRayServer(timeGun, pitch);

        // Owner aim: the point under the crosshair. The camera sits behind and over the shoulder, so its angles alone send
        // the ray off to the side of what the player sees (the oil gun aims the same way, CombatAimRules.AimAngles).
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestSurvivorRayAtRpc(bool timeGun, Vector3 aim) => PerformSurvivorRayAtServer(timeGun, aim);

        public void PerformSurvivorRayAtServer(bool timeGun, Vector3 aim)
        {
            if (!GameplayPhysics.IsFinite(aim)) return;
            CombatAimRules.AimAngles(transform.eulerAngles.y, ArsenalMuzzleOrigin(), aim, out float yawOffset, out float pitch);
            PerformSurvivorRayServer(timeGun, pitch, yawOffset);
        }

        public void PerformSurvivorRayServer(bool timeGun, float pitch, float yawOffset = 0f)
        {
            if (!CanActServer || ActionBusy || Role.Value != PlayerRole.Survivor || IsHidden.Value || _vaultTimer > 0 ||
                !GameplayPhysics.IsFinite(pitch) || !GameplayPhysics.IsFinite(yawOffset)) return;
            yawOffset = Mathf.Clamp(yawOffset, -CombatAimRules.MaxAimYawOffset, CombatAimRules.MaxAimYawOffset);
            if (timeGun ? TimeCharges.Value <= 0 || TimeFireCooldown.Value > 0 : FreezeCharges.Value <= 0 || FreezeFireCooldown.Value > 0) return;
            EquippedSurvivorWeapon.Value = timeGun ? SurvivorWeapon.TimeGun : SurvivorWeapon.FreezeRay;
            BeginCharacterActionServer(CharacterAction.Fire, CombatTimeline.FireDuration, CombatTimeline.FireContact,
                () => ResolveSurvivorRayServer(timeGun, pitch, yawOffset));
        }

        private void ResolveSurvivorRayServer(bool timeGun, float pitch, float yawOffset)
        {
            if (timeGun ? TimeCharges.Value <= 0 : FreezeCharges.Value <= 0) return;
            if (timeGun) { TimeCharges.Value--; TimeFireCooldown.Value = YNArsenalRules.TimeCooldown; }
            else { FreezeCharges.Value--; FreezeFireCooldown.Value = YNArsenalRules.FreezeCooldown; }
            Vector3 origin = ArsenalMuzzleOrigin();
            float shotYaw = transform.eulerAngles.y + yawOffset;
            var target = CastArsenalRay(origin, shotYaw, pitch, YNArsenalRules.RayRange, YNArsenalRules.RayRadius, out var end);
            bool hit = target != null && target.TryApplySurvivorRayServer(timeGun);
            bool npcHit = false;
            if (!hit)
            {
                Vector3 direction = Quaternion.Euler(Mathf.Clamp(pitch, -25, 60), shotYaw, 0) * Vector3.forward;
                if (TryDropNpcAlongRayServer(origin, direction, YNArsenalRules.RayRadius, ref end))
                {
                    npcHit = true;
                    // Killing an ambient NPC for fun costs no charges or cooldown.
                    if (timeGun) { TimeCharges.Value++; TimeFireCooldown.Value = 0f; }
                    else { FreezeCharges.Value++; FreezeFireCooldown.Value = 0f; }
                    PlaySoundClientRpc(SoundCue.MeleeHit, end);
                }
            }
            PresentSurvivorRayRpc(origin, end, timeGun, hit, npcHit);
        }

        private bool TryDropNpcAlongRayServer(Vector3 origin, Vector3 direction, float radius, ref Vector3 end)
        {
            int npc = HangoutNpcs.FindHit(origin, direction, Vector3.Distance(origin, end), radius, out float npcDist);
            if (npc < 0 || MatchStateNetwork.Instance == null) return false;
            Vector3 hitPoint = origin + direction * npcDist;
            if (!MatchStateNetwork.Instance.DropHangoutNpcServer(npc, transform.position, hitPoint)) return false;
            end = hitPoint;
            return true;
        }

        private bool TryApplySurvivorRayServer(bool timeGun)
        {
            if (!IsServer || !IsSpawned || !IsAlive.Value || IsRecoveryProxy.Value || IsHidden.Value || Role.Value != PlayerRole.Hunter ||
                MatchStateNetwork.Instance == null || MatchStateNetwork.Instance.Phase.Value != MatchPhase.Playing || IsStunned.Value) return false;
            if (timeGun)
            {
                if (TimeImmunityRemaining.Value > 0 || FrozenRemaining.Value > 0) return false;
                TimeSlowRemaining.Value = YNArsenalRules.TimeSeconds;
                TimeImmunityRemaining.Value = YNArsenalRules.TimeSeconds + YNArsenalRules.TimeImmunity;
                EndOilRushServer();
                CancelSwitchServer();
            }
            else
            {
                if (FreezeImmunityRemaining.Value > 0) return false;
                FrozenRemaining.Value = YNArsenalRules.FreezeSeconds;
                FreezeImmunityRemaining.Value = YNArsenalRules.FreezeSeconds + YNArsenalRules.ThawImmunity;
                IsCloaked.Value = false; CloakRemaining.Value = 0;
                _vaultTimer = 0;
                ApplyStunServer(YNArsenalRules.FreezeSeconds);
                RefreshVisualState(); // Re-enable the controller if the ray interrupted a vault.
            }
            ResetMovementEpochServer(); SendMovementSnapshot(true);
            return true;
        }

        // The client supplies pitch only. The host owns origin/yaw, collision, role and outcome.
        private Vector3 ArsenalMuzzleOrigin() => transform.position + Vector3.up * YNArsenalRules.MuzzleHeight(IsCrouching.Value);

        private NetworkPlayerCharacter CastArsenalRay(Vector3 origin, float yaw, float pitch, float range, float radius, out Vector3 end)
        {
            var col = CastArsenalRayCollider(origin, yaw, pitch, range, radius, out end);
            return col != null ? col.GetComponentInParent<NetworkPlayerCharacter>() : null;
        }

        private Collider CastArsenalRayCollider(Vector3 origin, float yaw, float pitch, float range, float radius, out Vector3 end)
        {
            Vector3 direction = Quaternion.Euler(Mathf.Clamp(pitch, -25, 60), yaw, 0) * Vector3.forward;
            return ArsenalRaycast.Cast(transform, origin, direction, range, radius, _arsenalHits, _arsenalOverlaps, out end);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void ToggleSwitchRpc() => ToggleSwitchServer();

        public void ToggleSwitchServer()
        {
            if (!CanActServer || Role.Value != PlayerRole.Hunter || IsHidden.Value || _vaultTimer > 0 || OilRushRemaining.Value > 0) return;
            if (SwitchActive.Value) { ReleaseSwitchServer(); return; }
            if (ActionBusy || SwitchBursting || !SwitchUnlocked || SwitchRecoveryRemaining.Value > 0 ||
                SwitchCharge.Value < YNArsenalRules.SwitchMinCharge || TimeSlowRemaining.Value > 0) return;
            SwitchActive.Value = true; SwitchQueuedShots.Value = 0; _switchQueueCooldown = _switchFieldTimer = 0;
            ActiveHunterEquipment.Value = HunterEquipment.OilGun;
            IsCloaked.Value = false; CloakRemaining.Value = 0;
            PlaySoundClientRpc(SoundCue.SwitchEngage, transform.position);
        }

        // yawOffset: the crosshair's angle off the body's facing (CombatAimRules.AimAngles), as an ordinary oil shot takes it;
        // without it a queued shot went where the body faced, well off the crosshair with the over-the-shoulder camera.
        private void QueueSwitchShotServer(float pitch, float yawOffset = 0f, bool padAim = false)
        {
            if (!CanActServer || !SwitchActive.Value || IsHidden.Value || !GameplayPhysics.IsFinite(pitch) || !GameplayPhysics.IsFinite(yawOffset) ||
                _switchQueueCooldown > 0 || !YNArsenalRules.CanQueue(SwitchCharge.Value, SwitchQueuedShots.Value, OilGunPressure.Value)) return;
            yawOffset = Mathf.Clamp(yawOffset, -CombatAimRules.MaxAimYawOffset, CombatAimRules.MaxAimYawOffset);
            _switchPadAim[SwitchQueuedShots.Value] = padAim;
            _switchAim[SwitchQueuedShots.Value] = new Vector2(transform.eulerAngles.y + yawOffset, Mathf.Clamp(pitch, -25, 60));
            SwitchQueuedShots.Value++; OilGunPressure.Value--; SwitchCharge.Value -= YNArsenalRules.SwitchQueueCost;
            _switchQueueCooldown = YNArsenalRules.SwitchQueueInterval;
            if (SwitchQueuedShots.Value == YNArsenalRules.MaxQueuedShots) ReleaseSwitchServer();
        }

        private void ReleaseSwitchServer()
        {
            if (!SwitchActive.Value) return;
            SwitchActive.Value = false; _switchBurstIndex = 0; _switchBurstCount = SwitchQueuedShots.Value;
            _switchBurstTimer = 0; SwitchRecoveryRemaining.Value = YNArsenalRules.SwitchRecovery;
        }

        private void CancelSwitchServer()
        {
            if (!IsServer) return;
            if (SwitchActive.Value || SwitchBursting) SwitchRecoveryRemaining.Value = Mathf.Max(SwitchRecoveryRemaining.Value, YNArsenalRules.SwitchRecovery);
            SwitchActive.Value = false; SwitchQueuedShots.Value = 0; _switchBurstCount = _switchBurstIndex = 0;
            // Prepaid oil and charge are intentionally spent on interruption; reconnect cannot duplicate a burst.
        }

        private void TickYNArsenalServer(float dt)
        {
            FreezeFireCooldown.Value = Mathf.Max(0, FreezeFireCooldown.Value - dt);
            TimeFireCooldown.Value = Mathf.Max(0, TimeFireCooldown.Value - dt);
            FrozenRemaining.Value = Mathf.Max(0, FrozenRemaining.Value - dt);
            FreezeImmunityRemaining.Value = Mathf.Max(0, FreezeImmunityRemaining.Value - dt);
            TimeSlowRemaining.Value = Mathf.Max(0, TimeSlowRemaining.Value - dt);
            TimeImmunityRemaining.Value = Mathf.Max(0, TimeImmunityRemaining.Value - dt);
            SwitchDragRemaining.Value = Mathf.Max(0, SwitchDragRemaining.Value - dt);
            SwitchRecoveryRemaining.Value = Mathf.Max(0, SwitchRecoveryRemaining.Value - dt);
            _switchQueueCooldown = Mathf.Max(0, _switchQueueCooldown - dt);
            bool playing = MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing;
            if (IsRecoveryProxy.Value) { CancelSwitchServer(); return; } // Debuffs still age in the reconnect reservation.
            if (!playing || !IsAlive.Value || IsHidden.Value || Role.Value == PlayerRole.Spectator)
            { CancelSwitchServer(); FrozenRemaining.Value = TimeSlowRemaining.Value = SwitchDragRemaining.Value = 0; return; }
            if (IsStunned.Value) { CancelSwitchServer(); return; }
            if (Role.Value != PlayerRole.Hunter) return;
            if (SwitchActive.Value)
            {
                SwitchCharge.Value = Mathf.Max(0, SwitchCharge.Value - dt * YNArsenalRules.SwitchDrain);
                _switchFieldTimer -= dt;
                if (_switchFieldTimer <= 0) { _switchFieldTimer = .2f; ApplySwitchFieldServer(); }
                if (SwitchCharge.Value <= 0) ReleaseSwitchServer();
            }
            else if (SwitchBursting)
            {
                _switchBurstTimer -= dt;
                if (_switchBurstTimer <= 0)
                {
                    _switchBurstTimer = YNArsenalRules.SwitchBurstInterval;
                    int shot = _switchBurstIndex++;
                    var aim = _switchAim[shot];
                    ActiveHunterEquipment.Value = HunterEquipment.OilGun;
                    Vector3 origin = ArsenalMuzzleOrigin();
                    Vector3 direction = Quaternion.Euler(aim.y, aim.x, 0) * Vector3.forward;
                    var target = CastArsenalRay(origin, aim.x, aim.y, OilArsenalRules.Range, OilArsenalRules.ShotRadius, out var end);
                    // The same near-miss help an ordinary oil shot gets (ResolveOilGunServer), never through a wall.
                    if (target == null || target.Role.Value != PlayerRole.Survivor)
                    {
                        var assisted = OilAssistTarget(origin, direction, Vector3.Distance(origin, end), s_SwitchNoneStruck, _switchPadAim[shot]);
                        if (assisted != null) { target = assisted; end = assisted.transform.position + Vector3.up; }
                    }
                    bool hit = target != null && target.BeginOilSlideServer(this);
                    if (!hit) hit = TryDropNpcAlongRayServer(origin, direction, OilArsenalRules.ShotRadius, ref end);
                    PresentOilShotRpc(origin, end, hit);
                    SwitchQueuedShots.Value = _switchBurstCount - _switchBurstIndex;
                    OilFireCooldown.Value = OilArsenalRules.FireCooldown;
                }
            }
            else if (SwitchRecoveryRemaining.Value <= 0)
                SwitchCharge.Value = Mathf.Min(1, SwitchCharge.Value + dt * YNArsenalRules.SwitchRefill);
        }

        private void ApplySwitchFieldServer()
        {
            if (NetworkManager == null || NetworkManager.SpawnManager == null) return;
            foreach (var obj in NetworkManager.SpawnManager.SpawnedObjectsList)
            {
                var target = obj.GetComponent<NetworkPlayerCharacter>();
                if (target == null || target.Role.Value != PlayerRole.Survivor || !target.IsAlive.Value || target.IsHidden.Value || target.IsDealt || target.IsRecoveryProxy.Value) continue;
                if ((target.transform.position - transform.position).sqrMagnitude > YNArsenalRules.SwitchRadius * YNArsenalRules.SwitchRadius) continue;
                if (GameplayPhysics.HasLineOfSight(transform.position + Vector3.up, target.transform.position + Vector3.up, transform, target.transform))
                    target.SwitchDragRemaining.Value = .3f;
            }
        }

        private float ArsenalSpeedFactor() => YNArsenalRules.SpeedFactor(Role.Value == PlayerRole.Hunter, SwitchActive.Value, TimeSlowRemaining.Value, SwitchDragRemaining.Value);

        private void ResetYNArsenalServer()
        {
            CancelSwitchServer(); SwitchCharge.Value = 1; SwitchRecoveryRemaining.Value = 0;
            FreezeCharges.Value = Role.Value == PlayerRole.Survivor ? YNArsenalRules.StartingFreezeCharges : 0;
            TimeCharges.Value = Role.Value == PlayerRole.Survivor ? YNArsenalRules.StartingTimeCharges : 0;
            EquippedSurvivorWeapon.Value = SurvivorWeapon.Bat;
            FreezeFireCooldown.Value = TimeFireCooldown.Value = FrozenRemaining.Value = FreezeImmunityRemaining.Value = 0;
            TimeSlowRemaining.Value = TimeImmunityRemaining.Value = SwitchDragRemaining.Value = 0;
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void PresentSurvivorRayRpc(Vector3 origin, Vector3 end, bool timeGun, bool hit, bool npcHit = false)
        {
            GetComponent<YNArsenalPresentation>()?.Fire(origin, end, timeGun, hit || npcHit);
            if (IsOwner && !IsBot.Value && !IsRecoveryProxy.Value) UI.YNArsenalHud.Notice(this,
                hit ? (timeGun ? "DIDDY SLOWED — RUN!" : "DIDDY FROZEN — RUN!")
                : npcHit ? "NPC DOWN — CHARGE KEPT" : "SHOT SPENT — NO EFFECT");
        }
    }
}
