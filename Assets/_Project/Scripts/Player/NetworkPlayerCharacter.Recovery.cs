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

        // The AI that takes over for a human Diddy who left mid-match (MatchStateNetwork.StandIn): a bot spawned as him,
        // where he stood, with what he had. Unlike a recovery proxy it is a full player: it hunts, and it can be hit.
        private RecoverablePlayerState _standInState;
        public void ConfigureStandInBeforeSpawn(RecoverablePlayerState state, string botName)
        { ConfigureBotBeforeSpawn(botName); _standInState = state; }
        /// <summary>Server, once, as the stand-in spawns: the departed Diddy's state it starts from (null for anyone else).</summary>
        internal RecoverablePlayerState TakeStandInState()
        { var state = _standInState; _standInState = null; return state; }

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
            // A train rider is inside a moving car: they come back on the platform it's heading for.
            if (IsRidingTrain && SubwayTrainPresenter.Active != null) position = SubwayTrainPresenter.Active.RecoverySpot(RidingTrain.Value);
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
            state.diddyPowers = DiddyPowers.Value; state.shades = HasShades.Value; state.pinkUsed = PinkUsed.Value; state.pink = PinkRemaining.Value;
            state.xray = XRayRemaining.Value; state.xrayCooldown = XRayCooldown.Value;
            state.cloaked = IsCloaked.Value;
            // Leaving clears the deal (OnNetworkDespawn) before the last capture runs, so that capture uses the deal as it
            // stood a moment before.
            state.deal = _dealAtDeparture ?? Deal.Value;
            state.traitor = IsTraitor.Value; state.traitorOil = TraitorOil.Value;
            state.tripReadyAt = _tripReadyAt; state.lockReadyAt = _lockReadyAt; state.oilReadyAt = _oilReadyAt;
            state.gadget = HeldGadget.Value; state.gadgetCharges = GadgetCharges.Value;
            state.decoys = Decoys.Value; state.sodas = SodaCount.Value; state.look = SurvivorLook.Value;
            state.escaped = HasEscaped.Value; state.shoutCooldown = ShoutCooldown.Value;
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
            // Only a cloak that was switched on drains while away; the shades' meter stays charged while it is off.
            CloakRemaining.Value = Mathf.Max(0, state.cloak - (state.cloaked ? elapsed : 0f)); IsCloaked.Value = state.cloaked && CloakRemaining.Value > 0;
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
            // A Diddy who drops and comes back keeps what he had: his powers, the shades, the spent pink, his X-ray's wait.
            bool hunter = state.role == PlayerRole.Hunter;
            DiddyPowers.Value = hunter ? state.diddyPowers & DiddyPower.All : DiddyPower.None;
            HasShades.Value = hunter && state.shades;
            PinkUsed.Value = hunter && state.pinkUsed;
            PinkRemaining.Value = hunter ? YNArsenalRules.RecoverTimer(state.pink, elapsed) : 0f;
            XRayRemaining.Value = hunter ? YNArsenalRules.RecoverTimer(state.xray, elapsed) : 0f;
            XRayCooldown.Value = hunter ? YNArsenalRules.RecoverTimer(state.xrayCooldown, elapsed) : 0f;
            // What was in their hands and pockets, whether they'd got out, and who they play (a full set of decoys or the
            // character shuffle would otherwise come with every reconnect).
            HeldGadget.Value = guest && state.gadgetCharges > 0 ? state.gadget : Gadget.None;
            GadgetCharges.Value = HeldGadget.Value != Gadget.None ? state.gadgetCharges : 0;
            Decoys.Value = guest ? (byte)Mathf.Min(state.decoys, StealthRules.DecoysPerMatch) : (byte)0;
            SodaCount.Value = guest ? state.sodas : (byte)0;
            HasEscaped.Value = guest && state.escaped;
            ShoutCooldown.Value = state.role == PlayerRole.Hunter ? Mathf.Max(0f, state.shoutCooldown - elapsed) : 0f;
            WantedSurvivorLookServer = state.look; SetSurvivorLookServer(state.look);
            TeleportServer(state.position, state.yaw);
            if (guest) RestoreDealServer(state);
        }

        private DealState? _dealAtDeparture;

        // Straight down onto the floor, then the nearest walkable spot on this side of any wall.
        private Vector3 FloorSpotNear(Vector3 at)
        {
            Vector3 floor = at; float nearest = float.PositiveInfinity;
            foreach (var hit in Physics.RaycastAll(at + Vector3.up * .3f, Vector3.down, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (hit.distance < nearest && !hit.collider.GetComponentInParent<NetworkPlayerCharacter>()) { nearest = hit.distance; floor = hit.point; }
            if (UnityEngine.AI.NavMesh.SamplePosition(floor, out var walk, 1.5f, UnityEngine.AI.NavMesh.AllAreas) &&
                Mathf.Abs(walk.position.y - floor.y) < 1.2f && OpenFloorBetween(floor, walk.position))
                return walk.position;
            return floor;
        }

        // A guest who drops out comes back where they were in the 360 Deal: still down, still in Diddy's arms (or back on
        // the floor if he can't hold them now), still at their table (on the floor if someone else has it), still his
        // traitor. Deadlines are server time, so whatever ran out meanwhile happens on the next tick.
        private void RestoreDealServer(RecoverablePlayerState state)
        {
            if (state.traitor)
            {
                IsTraitor.Value = true; TraitorOil.Value = state.traitorOil;
                _tripReadyAt = state.tripReadyAt; _lockReadyAt = state.lockReadyAt; _oilReadyAt = state.oilReadyAt;
            }
            var deal = state.deal;
            var match = MatchStateNetwork.Instance;
            if (!state.alive || deal.stage == DealStage.None || match == null || !match.DealActive)
            {
                // Keeps the strike count and the get-up time (a second trip to a table still signs).
                if (state.alive && (deal.strikes != 0 || deal.risen != 0))
                    Deal.Value = new DealState { stage = DealStage.None, strikes = deal.strikes, other = DealRules.NoOne, since = deal.since, risen = deal.risen };
                return;
            }
            if (deal.stage == DealStage.Carried)
            {
                var carrier = ById(deal.other);
                if (match.CanOfferDeal && carrier != null && carrier.IsSpawned && carrier.IsAlive.Value && carrier.Role.Value == PlayerRole.Hunter &&
                    !carrier.IsCarryingGuest && !carrier.IsStunned.Value && carrier.FrozenRemaining.Value <= 0f)
                {
                    carrier.CarriedGuest.Value = NetworkObjectId;
                    Deal.Value = deal;
                    ApplyCapsuleShape();
                    if (_cc != null) _cc.enabled = false;
                    ResetMovementEpochServer(); SendMovementSnapshot(true);
                    return;
                }
                // The saved spot is up on his shoulder: down onto the floor under it.
                LieDownServer(FloorSpotNear(transform.position), transform.eulerAngles.y);
                return;
            }
            if (deal.stage == DealStage.Tabled)
            {
                int table = (int)deal.other;
                if (match.TableFree(table))
                {
                    var slot = match.DealTables[table];
                    Deal.Value = deal;
                    match.OccupyTableServer(table, this);
                    ApplyCapsuleShape();
                    if (_cc != null) _cc.enabled = false;
                    transform.SetPositionAndRotation(DealRules.ChairPoint(slot.position, slot.yaw), Quaternion.Euler(0f, slot.yaw, 0f));
                    SyncedPosition.Value = transform.position; SyncedYaw.Value = slot.yaw;
                    ResetMovementEpochServer(); SendMovementSnapshot(true);
                    return;
                }
                // Someone else is at that table now: on the floor beside it.
                Vector3 beside = transform.position;
                if (table >= 0 && table < match.DealTables.Count)
                {
                    var taken = match.DealTables[table];
                    beside = DealRules.ChairPoint(taken.position, taken.yaw) + Quaternion.Euler(0f, taken.yaw, 0f) * Vector3.right * .9f;
                }
                LieDownServer(FloorSpotNear(beside), transform.eulerAngles.y);
                return;
            }
            // Down on the floor, with the same time left to get up.
            Deal.Value = deal;
            ApplyCapsuleShape();
            ResetMovementEpochServer(); SendMovementSnapshot(true);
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
