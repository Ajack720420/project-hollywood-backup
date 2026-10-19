using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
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

        public RecoverablePlayerState CaptureRecoveryState()
        {
            // A disconnected hiding occupant is released by OnNetworkDespawn. Store the safe
            // exit rather than restoring an unoccupied/locked hiding transform later.
            Vector3 position = transform.position;
            return new RecoverablePlayerState
            {
                previousClientId = SessionClientId, name = PlayerNameNet.Value.ToString(), role = Role.Value,
                position = position, yaw = transform.eulerAngles.y, health = Health.Value, alive = IsAlive.Value,
                medkits = MedkitCount.Value, oil = BabyOilCount.Value, bat = BatDurability.Value,
                spatula = SpatulaDurability.Value, grease = GreaseCharges.Value, helmet = HelmetCharges.Value, sugarRush = SugarRushRemaining.Value,
                oilGunPressure = OilGunPressure.Value, oilEliminations = OilEliminations.Value,
                oilFireCooldown = OilFireCooldown.Value, oilSprayCooldown = OilSprayCooldown.Value,
                oilRushCooldown = OilRushCooldown.Value, oilRecharge = _oilRecharge,
                freezeCharges = FreezeCharges.Value, timeCharges = TimeCharges.Value, survivorWeapon = EquippedSurvivorWeapon.Value,
                freezeCooldown = FreezeFireCooldown.Value, timeCooldown = TimeFireCooldown.Value,
                frozen = FrozenRemaining.Value, freezeImmunity = FreezeImmunityRemaining.Value,
                timeSlow = TimeSlowRemaining.Value, timeImmunity = TimeImmunityRemaining.Value,
                switchCharge = SwitchCharge.Value, switchRecovery = (SwitchActive.Value || SwitchBursting) ? Mathf.Max(YNArsenalRules.SwitchRecovery, SwitchRecoveryRemaining.Value) : SwitchRecoveryRemaining.Value,
                crouching = IsCrouching.Value, flashlight = IsFlashlightOn.Value,
                stun = StunRemaining.Value, oilSlow = OilSlowRemaining.Value, cloak = CloakRemaining.Value,
                reveal = SeeRemaining.Value, meleeCooldown = _meleeCooldownTimer,
                cloakCooldown = _cloakCooldownTimer, revealCooldown = _seeCooldownTimer,
                capturedAt = Time.realtimeSinceStartupAsDouble
            };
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
            FreezeCharges.Value = survivor ? Mathf.Clamp(state.freezeCharges, 0, YNArsenalRules.StartingFreezeCharges) : 0;
            TimeCharges.Value = survivor ? Mathf.Clamp(state.timeCharges, 0, YNArsenalRules.StartingTimeCharges) : 0;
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
            if (MatchStateNetwork.Instance == null || MatchStateNetwork.Instance.Phase.Value != MatchPhase.WaitingForPlayers) return;
            if (preference != PlayerRole.Hunter && preference != PlayerRole.Survivor) preference = PlayerRole.None;
            MatchStateNetwork.Instance.UpdatePlayerPreferenceServer(OwnerClientId, PlayerNameNet.Value.ToString(), preference);
            MatchStateNetwork.Instance.SetReadyServer(OwnerClientId, false);
        }
    }
}
