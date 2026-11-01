using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    public partial class NetworkPlayerCharacter
    {
        public NetworkVariable<bool> IsRecoveryProxy = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private RecoverablePlayerState _recoveryProxyState;
        private ulong _recoveryOriginalClient;
        public ulong SessionClientId => IsRecoveryProxy.Value ? _recoveryOriginalClient
            : IsBot.Value ? NetworkObjectId + 10000 : OwnerClientId;
        public void ConfigureRecoveryProxyBeforeSpawn(RecoverablePlayerState state)
        { _recoveryProxyState = state; _recoveryOriginalClient = state.previousClientId; }
        private void InitializeRecoveryProxy()
        {
            if (_recoveryProxyState == null) return;
            IsRecoveryProxy.Value = true; RestoreRecoveryStateServer(_recoveryProxyState);
        }

        public RecoverablePlayerState CaptureRecoveryState() => CaptureRecoveryState(new RecoverablePlayerState());

        /// <summary>
        /// Fills <paramref name="state"/> with this player as they are now: everything but the role preference. The host
        /// refreshes one per player every physics tick (SessionController.CacheRecoveryState), so it reuses the same one
        /// instead of making a new one each time.
        /// </summary>
        public RecoverablePlayerState CaptureRecoveryState(RecoverablePlayerState state)
        {
            // A disconnected hiding occupant is released by OnNetworkDespawn. Store the safe
            // exit rather than restoring an unoccupied/locked hiding transform later.
            Vector3 position = transform.position;
            state.previousClientId = SessionClientId; state.name = RecoveryName(); state.role = Role.Value;
            state.position = position; state.yaw = transform.eulerAngles.y; state.health = Health.Value; state.alive = IsAlive.Value;
            state.medkits = MedkitCount.Value; state.oil = BabyOilCount.Value; state.bat = BatDurability.Value;
            state.spatula = SpatulaDurability.Value; state.grease = GreaseCharges.Value; state.helmet = HelmetCharges.Value; state.sugarRush = SugarRushRemaining.Value;
            state.oilGunPressure = OilGunPressure.Value; state.oilEliminations = OilEliminations.Value;
            state.oilFireCooldown = OilFireCooldown.Value; state.oilSprayCooldown = OilSprayCooldown.Value;
            state.oilRushCooldown = OilRushCooldown.Value; state.oilRecharge = _oilRecharge;
            state.freezeCharges = FreezeCharges.Value; state.timeCharges = TimeCharges.Value; state.survivorWeapon = EquippedSurvivorWeapon.Value;
            state.freezeCooldown = FreezeFireCooldown.Value; state.timeCooldown = TimeFireCooldown.Value;
            state.frozen = FrozenRemaining.Value; state.freezeImmunity = FreezeImmunityRemaining.Value;
            state.timeSlow = TimeSlowRemaining.Value; state.timeImmunity = TimeImmunityRemaining.Value;
            state.switchCharge = SwitchCharge.Value; state.switchRecovery = (SwitchActive.Value || SwitchBursting) ? Mathf.Max(YNArsenalRules.SwitchRecovery, SwitchRecoveryRemaining.Value) : SwitchRecoveryRemaining.Value;
            state.crouching = IsCrouching.Value; state.flashlight = IsFlashlightOn.Value;
            state.stun = StunRemaining.Value; state.oilSlow = OilSlowRemaining.Value; state.cloak = CloakRemaining.Value;
            state.reveal = SeeRemaining.Value; state.meleeCooldown = _meleeCooldownTimer;
            state.cloakCooldown = _cloakCooldownTimer; state.revealCooldown = _seeCooldownTimer;
            state.capturedAt = Time.realtimeSinceStartupAsDouble;
            return state;
        }

        // The name as a string, made again only when it changes.
        private FixedString64Bytes _recoveryNameSource;
        private string _recoveryName;
        private string RecoveryName()
        {
            var current = PlayerNameNet.Value;
            if (_recoveryName == null || !current.Equals(_recoveryNameSource)) { _recoveryNameSource = current; _recoveryName = current.ToString(); }
            return _recoveryName;
        }

        public void RestoreRecoveryStateServer(RecoverablePlayerState state)
        {
            if (!IsServer) return;
            ResetForMatchServer(state.role, state.position, state.yaw);
            PlayerNameNet.Value = state.name;
            Health.Value = state.health; IsAlive.Value = state.alive;
            MedkitCount.Value = state.medkits; BabyOilCount.Value = state.oil; BatDurability.Value = state.bat;
            IsCrouching.Value = state.crouching; IsFlashlightOn.Value = state.flashlight;
            float elapsed = Mathf.Max(0, (float)(Time.realtimeSinceStartupAsDouble - state.capturedAt));
            bool guest = state.role == PlayerRole.Survivor;
            SpatulaDurability.Value = guest && state.bat <= 0 ? Mathf.Clamp(state.spatula, 0, UniqueItemRules.SpatulaHits) : 0;
            GreaseCharges.Value = guest ? Mathf.Clamp(state.grease, 0, UniqueItemRules.MaxGrease) : 0;
            HelmetCharges.Value = guest ? Mathf.Clamp(state.helmet, 0, UniqueItemRules.MaxHelmet) : 0;
            SugarRushRemaining.Value = guest ? Mathf.Clamp(state.sugarRush - elapsed, 0, UniqueItemRules.SugarRushSeconds) : 0;
            StunRemaining.Value = Mathf.Max(0, state.stun - elapsed); IsStunned.Value = StunRemaining.Value > 0;
            OilSlowRemaining.Value = Mathf.Max(0, state.oilSlow - elapsed); IsOilSlowed.Value = OilSlowRemaining.Value > 0;
            CloakRemaining.Value = Mathf.Max(0, state.cloak - elapsed); IsCloaked.Value = CloakRemaining.Value > 0;
            SeeRemaining.Value = Mathf.Max(0, state.reveal - elapsed); IsSeeActive.Value = SeeRemaining.Value > 0;
            _meleeCooldownTimer = Mathf.Max(0, state.meleeCooldown - elapsed);
            _cloakCooldownTimer = Mathf.Max(0, state.cloakCooldown - elapsed);
            _seeCooldownTimer = Mathf.Max(0, state.revealCooldown - elapsed);
            OilEliminations.Value = Mathf.Max(0, state.oilEliminations);
            OilGunPressure.Value = Mathf.Clamp(state.oilGunPressure, 0, OilGunCapacity);
            OilFireCooldown.Value = Mathf.Max(0, state.oilFireCooldown - elapsed);
            OilSprayCooldown.Value = Mathf.Max(0, state.oilSprayCooldown - elapsed);
            OilRushCooldown.Value = Mathf.Max(0, state.oilRushCooldown - elapsed);
            _oilRecharge = Mathf.Clamp(state.oilRecharge, 0, Gameplay.OilArsenalRules.RechargeSeconds(OilEliminations.Value));
            bool survivor = state.role == PlayerRole.Survivor;
            FreezeCharges.Value = survivor ? Mathf.Clamp(state.freezeCharges, 0, YNArsenalRules.MaxFreezeCharges) : 0;
            TimeCharges.Value = survivor ? Mathf.Clamp(state.timeCharges, 0, YNArsenalRules.MaxTimeCharges) : 0;
            EquippedSurvivorWeapon.Value = survivor && YNArsenalRules.ValidWeapon(state.survivorWeapon) ? state.survivorWeapon : SurvivorWeapon.Bat;
            FreezeFireCooldown.Value = YNArsenalRules.RecoverTimer(state.freezeCooldown, elapsed);
            TimeFireCooldown.Value = YNArsenalRules.RecoverTimer(state.timeCooldown, elapsed);
            FrozenRemaining.Value = YNArsenalRules.RecoverTimer(state.frozen, elapsed);
            FreezeImmunityRemaining.Value = YNArsenalRules.RecoverTimer(state.freezeImmunity, elapsed);
            TimeSlowRemaining.Value = YNArsenalRules.RecoverTimer(state.timeSlow, elapsed);
            TimeImmunityRemaining.Value = YNArsenalRules.RecoverTimer(state.timeImmunity, elapsed);
            SwitchCharge.Value = GameplayPhysics.IsFinite(state.switchCharge) ? Mathf.Clamp01(state.switchCharge) : 0;
            SwitchRecoveryRemaining.Value = YNArsenalRules.RecoverTimer(state.switchRecovery, elapsed);
            TeleportServer(state.position, state.yaw);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void AnnounceVoluntaryLeaveRpc()
        {
            SessionController.Instance?.ForgetRecoveryIdentity(OwnerClientId);
            ConfirmVoluntaryLeaveRpc();
        }

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        private void ConfirmVoluntaryLeaveRpc() => SessionController.Instance?.ConfirmVoluntaryLeave();

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void SetLobbyReadyRpc(bool ready) => MatchStateNetwork.Instance?.SetReadyServer(OwnerClientId, ready);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void SetLobbyRoleRpc(PlayerRole preference)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || (match.Phase.Value != MatchPhase.WaitingForPlayers && match.Phase.Value != MatchPhase.Countdown)) return;
            if (preference != PlayerRole.Hunter && preference != PlayerRole.Survivor) preference = PlayerRole.None;
            match.UpdatePlayerPreferenceServer(OwnerClientId, PlayerNameNet.Value.ToString(), preference);
            // In the lobby a change asks for a fresh READY. In a countdown (a rematch goes straight into one) it just counts
            // for the coming match: roles are cast as it starts, and un-readying would call the countdown off.
            if (match.Phase.Value == MatchPhase.WaitingForPlayers) match.SetReadyServer(OwnerClientId, false);
        }
    }
}
