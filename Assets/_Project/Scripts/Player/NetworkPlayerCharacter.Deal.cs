using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // The 360 Deal (DealRules), host side: going down, being carried, sitting at a signing table, and being got out
    // again. A guest's stage replicates in Deal; the guest Diddy is carrying in CarriedGuest. Everything here runs on the
    // host; owners only send the usual interact and movement input.
    public partial class NetworkPlayerCharacter
    {
        public NetworkVariable<DealState> Deal = new NetworkVariable<DealState>(new DealState { other = DealRules.NoOne },
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<ulong> CarriedGuest = new NetworkVariable<ulong>(DealRules.NoOne,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>
        /// Signed the 360 Deal: still a guest to everyone else's eyes, but working for Diddy. Only Diddy's HUD and their own
        /// show it until the results screen.
        /// </summary>
        public NetworkVariable<bool> IsTraitor = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>The traitor's baby oil pours left.</summary>
        public NetworkVariable<byte> TraitorOil = new NetworkVariable<byte>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public DealStage DealStage => Deal.Value.stage;
        /// <summary>A guest who is down, carried or at a signing table: alive, but out of the action.</summary>
        public bool IsDealt => Role.Value == PlayerRole.Survivor && Deal.Value.stage != DealStage.None;
        public bool IsDowned => Role.Value == PlayerRole.Survivor && Deal.Value.stage == DealStage.Downed;
        public bool IsCarried => Role.Value == PlayerRole.Survivor && Deal.Value.stage == DealStage.Carried;
        public bool IsTabled => Role.Value == PlayerRole.Survivor && Deal.Value.stage == DealStage.Tabled;
        public bool IsCarryingGuest => CarriedGuest.Value != DealRules.NoOne;
        /// <summary>A guest on their feet and in the game: alive, not out of the gate, not down, carried or at a table.</summary>
        public bool IsFreeGuest => IsSpawned && Role.Value == PlayerRole.Survivor && IsAlive.Value && !HasEscaped.Value && Deal.Value.stage == DealStage.None && !IsTraitor.Value;
        /// <summary>A guest Diddy is after: a survivor who hasn't secretly signed for him.</summary>
        public bool IsLoyalGuest => Role.Value == PlayerRole.Survivor && !IsTraitor.Value;
        public float DealSince => Deal.Value.stage == DealStage.None ? 0f : Mathf.Max(0f, (float)(PresentationTime - Deal.Value.since));
        public float DealRemaining => Deal.Value.stage == DealStage.None ? 0f : Mathf.Max(0f, (float)(Deal.Value.deadline - PresentationTime));
        /// <summary>Getting back up off the floor (the get-up animation): no moving for a moment.</summary>
        public bool DealRising => Role.Value == PlayerRole.Survivor && Deal.Value.stage == DealStage.None && Deal.Value.risen > 0 &&
            PresentationTime - Deal.Value.risen < DealRules.GetUpSeconds;
        /// <summary>Got up off the floor a moment ago (the get-up and a beat after it): Diddy's axe can't down them again yet.</summary>
        public bool JustRose => Role.Value == PlayerRole.Survivor && Deal.Value.stage == DealStage.None && Deal.Value.risen > 0 &&
            PresentationTime - Deal.Value.risen < DealRules.RiseGraceSeconds;
        public bool IsFalling => IsDowned && DealSince < DealRules.FallSeconds;
        public bool IsDealAssisting => IsBodyAction(BodyActionKind.DealHelp) || IsBodyAction(BodyActionKind.DealFree);
        public NetworkPlayerCharacter DealAssistTarget => IsDealAssisting ? _dealAssistTarget : null;
        /// <summary>Server: locked into the hiding spot they're in by Diddy's traitor.</summary>
        public bool LockedIn => IsHidden.Value && _currentHidingSpot != null && _currentHidingSpot.Locked;
        public NetworkPlayerCharacter CarriedGuestCharacter => IsCarryingGuest ? ById(CarriedGuest.Value) : null;
        public NetworkPlayerCharacter DealCarrier => IsCarried ? ById(Deal.Value.other) : null;
        public int DealTable => IsTabled ? (int)Deal.Value.other : -1;

        // The host owns the capsule while carried, at a table, falling or getting up, and while kneeling to help.
        private bool DealLocksMovement => IsCarried || IsTabled || IsFalling || DealRising || IsDealAssisting;
        private bool DealHandsBusy => IsCarryingGuest || IsDealt || IsDealAssisting;
        private float DealSpeedFactor()
        {
            if (IsDowned) return DealRules.DownedSpeedFactor(GameConfig.Instance != null ? GameConfig.Instance.survivorMoveSpeed : 6f);
            return IsCarryingGuest ? DealRules.CarrySpeedFactor : 1f;
        }

        private NetworkPlayerCharacter _dealAssistTarget;
        private float _struggleBonus;   // a carried guest's fight with Diddy, waiting to be shown on every screen (a cosmetic meter)
        private double _tripReadyAt, _lockReadyAt, _oilReadyAt, _trippedAt = double.NegativeInfinity;
        /// <summary>Seconds until the traitor's trip is ready again (0 when ready). Host only.</summary>
        public float TripCooldown => Mathf.Max(0f, (float)(_tripReadyAt - PresentationTime));
        /// <summary>Host: whether this traitor's dirty work would land on <paramref name="mark"/> now: a trip for a guest on
        /// their feet who hasn't been tripped lately (DealRules.TripSameGuestSeconds), a lock for one hiding.</summary>
        public bool TraitorReadyFor(NetworkPlayerCharacter mark) =>
            IsTraitor.Value && mark != null && (mark.IsHidden.Value ? PresentationTime >= _lockReadyAt
                : PresentationTime >= _tripReadyAt && PresentationTime - mark._trippedAt >= DealRules.TripSameGuestSeconds);

        private static bool DealActive => MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.DealActive;

        public static NetworkPlayerCharacter ById(ulong id)
        {
            var manager = NetworkManager.Singleton;
            if (id == DealRules.NoOne || manager == null || manager.SpawnManager == null) return null;
            return manager.SpawnManager.SpawnedObjects.TryGetValue(id, out var obj) && obj ? obj.GetComponent<NetworkPlayerCharacter>() : null;
        }

        // A guest down on the floor is a low capsule (others step past, doorways stay open); standing or crouched as before.
        private void ApplyCapsuleShape()
        {
            if (_cc == null) return;
            float height = IsDowned ? DealRules.DownedHeight : IsCrouching.Value ? 1.15f : 1.8f;
            _cc.height = height;
            _cc.center = new Vector3(0f, height * .5f + (height < 1f ? .02f : 0f), 0f);
            bool scooter = IsRidingScooter;
            _cc.stepOffset = scooter ? ElectricScooterRules.RideStepOffset : ElectricScooterRules.DefaultStepOffset;
            _cc.slopeLimit = scooter ? ElectricScooterRules.RideSlopeLimit : ElectricScooterRules.DefaultSlopeLimit;
        }

        // ---------------------------------------------------------------- going down
        /// <summary>
        /// Server: Diddy's axe landed. While the 360 Deal is on, the hit that would finish a guest puts them on the floor
        /// instead (the whole hit, never a partial one), and a swing at a guest already on the floor finishes them;
        /// otherwise it is ordinary damage. His own traitor takes nothing.
        /// </summary>
        public void TakeAxeHitServer(int damage, ulong attackerId, Vector3 swingDirection = default)
        {
            if (!IsServer || !IsAlive.Value || Role.Value != PlayerRole.Survivor || IsTraitor.Value) return;
            DismountScooterIfRidingServer("KNOCKED OFF SCOOTER");
            if (IsDowned && !IsFalling) { FinishDownedServer(attackerId); return; }
            if (IsDealt) return;
            if (DealActive && Health.Value - damage <= 0)
            {
                // Just back up off the floor: the swing lands, but he can't put them straight back down while they rise.
                if (JustRose) { ApplyDamageServer(Mathf.Max(0, Health.Value - 1), attackerId); return; }
                DownServer(attackerId); return;
            }
            ApplyDamageServer(damage, attackerId);
            // A hit that leaves them standing throws them across the street; one that can't (already down, mid-vault) still
            // buys them the moment to get going.
            if (IsAlive.Value && swingDirection.sqrMagnitude > .01f && !LaunchServer(swingDirection)) ShieldFromAxeServer();
        }

        public void DownServer(ulong attackerId)
        {
            if (!IsServer || !IsAlive.Value || Role.Value != PlayerRole.Survivor || IsDealt) return;
            var match = MatchStateNetwork.Instance;
            Health.Value = 0;
            CancelCombatServer(); EndOilSlideServer(); EndOilRushServer(); CancelSwitchServer();
            InterruptMechanicsServer(MechanicsInterrupt.Knockdown);
            if (BodyActionBusy) EndBodyActionServer();
            if (_currentHidingSpot != null) { _currentHidingSpot.ForceReleaseServer(); _currentHidingSpot = null; }
            _dealAssistTarget = null;
            IsCrouching.Value = false; IsSprinting.Value = false; IsOilSlowed.Value = false; OilSlowRemaining.Value = 0f; ShookRemaining.Value = 0f;
            if (match != null)
            {
                match.CancelUploadServer(this);
                // Down: he smashes the phone and every unsent photo is lost (the evidence lights back up where it stands).
                match.SmashPhoneServer(this);
            }
            double now = PresentationTime;
            Deal.Value = new DealState { stage = DealStage.Downed, strikes = Deal.Value.strikes, other = DealRules.NoOne, since = now,
                deadline = now + DealRules.SelfRecoverSeconds, risen = Deal.Value.risen };
            ApplyCapsuleShape();
            ResetMovementEpochServer(); SendMovementSnapshot(true);
            PlaySoundClientRpc(SoundCue.PlayerEliminated, transform.position);
            SayServer(VoiceLine.Downed);
            VoiceCulpritServer(attackerId)?.SayServer(VoiceLine.DownGuest);
            match?.OnGuestDownedServer(this, attackerId);
        }

        /// <summary>Server: Diddy finishes a guest on the floor instead of offering them the deal. Out of the game.</summary>
        public void FinishDownedServer(ulong attackerId)
        {
            if (!IsServer || !IsAlive.Value || !IsDealt) return;
            var match = MatchStateNetwork.Instance;
            if (IsCarried) { var carrier = DealCarrier; if (carrier != null) carrier.CarriedGuest.Value = DealRules.NoOne; }
            if (IsTabled && match != null) match.ReleaseTableServer(DealTable);
            match?.NoteFinishedServer(this);
            Deal.Value = new DealState { stage = DealStage.None, strikes = Deal.Value.strikes, other = DealRules.NoOne, since = PresentationTime };
            ApplyCapsuleShape();
            EliminateServer(attackerId);
        }

        // ---------------------------------------------------------------- Diddy: pick up, carry, drop, sit down
        public bool TryPickUpGuestServer(NetworkPlayerCharacter guest)
        {
            if (!IsServer || Role.Value != PlayerRole.Hunter || !CanActServer || IsCarryingGuest || ActionBusy || IsHidden.Value || IsStunned.Value) return false;
            // One 360 Deal a match, and only one on offer at a time.
            var match = MatchStateNetwork.Instance;
            if (match == null || !match.CanOfferDeal) return false;
            if (guest == null || !guest.IsDowned || guest.IsFalling || !InReach(guest.transform.position, DealRules.PickUpRange) || !HasClearReachTo(guest)) return false;
            CarriedGuest.Value = guest.NetworkObjectId;
            // A body in his arms can't be hidden: picking someone up drops the shades' invisibility.
            if (IsCloaked.Value) IsCloaked.Value = false;
            guest.BeginCarriedServer(this);
            PresentInteractionServer(InteractionKind.Pickup);
            PlaySoundClientRpc(SoundCue.ItemPickup, transform.position);
            SayServer(VoiceLine.PickUp);
            guest.StartCarriedVoiceServer();
            MatchStateNetwork.Instance?.OnGuestPickedUpServer(guest, this);
            return true;
        }

        private void BeginCarriedServer(NetworkPlayerCharacter carrier)
        {
            double now = PresentationTime;
            _struggleBonus = 0f;
            // No clock to run out: nobody wriggles free. Only a stun on Diddy drops them (TickDealServer).
            Deal.Value = new DealState { stage = DealStage.Carried, strikes = Deal.Value.strikes, other = carrier.NetworkObjectId, since = now,
                deadline = now + DealRules.CarriedMeterSeconds, risen = Deal.Value.risen };
            ApplyCapsuleShape();
            if (_cc != null) _cc.enabled = false;
            ResetMovementEpochServer(); SendMovementSnapshot(true);
        }

        /// <summary>
        /// Server (Diddy): let go of the guest he is carrying. A freed guest (a stun knocked them loose, or they kicked free)
        /// lands on their feet; one he just puts down is back on the floor with the full time to get up.
        /// </summary>
        public void DropCarriedGuestServer(bool freed, float stunSelf = 0f)
        {
            var guest = CarriedGuestCharacter;
            CarriedGuest.Value = DealRules.NoOne;
            if (guest != null && guest.IsCarried && guest.Deal.Value.other == NetworkObjectId)
            {
                Vector3 spot = DropSpot(guest);
                if (freed) guest.RiseFromDealServer(spot, transform.eulerAngles.y + 90f, false);
                else guest.LieDownServer(spot, transform.eulerAngles.y);
                MatchStateNetwork.Instance?.OnGuestDroppedServer(guest, this, freed);
            }
            if (stunSelf > 0f && IsAlive.Value) ApplyStunServer(stunSelf);
        }

        // Where a guest he lets go of lands: beside him on the side he carries them, else the other side, behind or in front.
        // Never through a wall: the nearest walkable floor to a point past a thin wall can be the room on its far side.
        private static readonly Vector2[] s_DropOffsets = { new Vector2(.75f, .2f), new Vector2(-.75f, .2f), new Vector2(0f, -.8f), new Vector2(0f, .8f) };
        private Vector3 DropSpot(NetworkPlayerCharacter guest)
        {
            float radius = guest._cc != null ? guest._cc.radius : .38f;
            foreach (var offset in s_DropOffsets)
            {
                Vector3 spot = transform.position + transform.right * offset.x + transform.forward * offset.y;
                if (UnityEngine.AI.NavMesh.SamplePosition(spot, out var hit, 1.5f, UnityEngine.AI.NavMesh.AllAreas) && Mathf.Abs(hit.position.y - transform.position.y) < 1.2f)
                    spot = hit.position;
                if (!OpenFloorBetween(transform.position, spot)) continue;
                if (GameplayPhysics.CanOccupy(spot, 1.8f, radius, guest.transform) || GameplayPhysics.CanOccupy(spot, 1.8f, radius, guest.transform, transform))
                    return spot;
            }
            return transform.position;
        }

        /// <summary>
        /// Nothing solid between this character and another one close by (walls, shut doors): clear at chest height, or
        /// along the floor at knee height for someone lying under a desk or a booth table. Every hands-on deal move (pick
        /// up, help up, the finishing blow, the traitor's trip) needs it.
        /// </summary>
        public bool HasClearReachTo(NetworkPlayerCharacter other) =>
            other != null && (GameplayPhysics.HasLineOfSight(transform.position + Vector3.up * .9f, other.transform.position + Vector3.up * .9f, transform, other.transform) ||
                OpenFloorBetween(transform.position, other.transform.position));

        // Somewhere to stand up: right here if there is headroom, otherwise the nearest clear floor close by. Down on the
        // floor a guest is a low capsule and can crawl under a desk, a booth table or a parked car.
        private Vector3 StandingSpot(Vector3 at)
        {
            float radius = _cc != null ? _cc.radius : .38f;
            if (GameplayPhysics.CanOccupy(at, 1.8f, radius, transform)) return at;
            for (float r = .5f; r <= 3f; r += .5f)
                for (int i = 0; i < 12; i++)
                {
                    float a = i * Mathf.PI / 6f;
                    Vector3 wanted = at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                    if (!UnityEngine.AI.NavMesh.SamplePosition(wanted, out var hit, .6f, UnityEngine.AI.NavMesh.AllAreas) || Mathf.Abs(hit.position.y - at.y) > .9f) continue;
                    if (GameplayPhysics.CanOccupy(hit.position, 1.8f, radius, transform) && OpenFloorBetween(at, hit.position)) return hit.position;
                }
            return at;
        }

        // Nothing solid at knee height between two floor points (they'd come up on the far side of a wall otherwise).
        private bool OpenFloorBetween(Vector3 from, Vector3 to)
        {
            Vector3 a = from + Vector3.up * .3f, d = to + Vector3.up * .3f - a;
            float length = d.magnitude;
            if (length < .01f) return true;
            foreach (var hit in Physics.RaycastAll(a, d / length, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (!hit.collider.transform.IsChildOf(transform) && !hit.collider.GetComponentInParent<NetworkPlayerCharacter>()) return false;
            return true;
        }

        private void LieDownServer(Vector3 at, float yaw)
        {
            double now = PresentationTime;
            Deal.Value = new DealState { stage = DealStage.Downed, strikes = Deal.Value.strikes, other = DealRules.NoOne,
                since = now - DealRules.FallSeconds, deadline = now + DealRules.SelfRecoverSeconds, risen = Deal.Value.risen };
            ApplyCapsuleShape();
            PlaceOnFootServer(at, yaw);
        }

        public bool TryPlaceOnTableServer(int table)
        {
            var match = MatchStateNetwork.Instance;
            if (!IsServer || Role.Value != PlayerRole.Hunter || !CanActServer || !IsCarryingGuest || ActionBusy || match == null) return false;
            if (!match.TableFree(table) || !InReach(match.DealTables[table].position, DealRules.TableRange)) return false;
            var guest = CarriedGuestCharacter;
            if (guest == null || !guest.IsCarried) { CarriedGuest.Value = DealRules.NoOne; return false; }
            CarriedGuest.Value = DealRules.NoOne;
            guest.BeginTabledServer(table, match.DealTables[table]);
            match.OccupyTableServer(table, guest);
            PresentInteractionServer(InteractionKind.Pickup);
            PlaySoundClientRpc(SoundCue.Dial, match.DealTables[table].position);
            SayServer(VoiceLine.Table);
            match.OnGuestTabledServer(guest, table);
            return true;
        }

        private void BeginTabledServer(int table, DealTableSlot slot)
        {
            int before = Deal.Value.strikes;
            double now = PresentationTime;
            Deal.Value = new DealState { stage = DealStage.Tabled, strikes = (byte)Mathf.Min(255, before + 1), other = (ulong)table, since = now,
                deadline = now + DealRules.ContractSeconds(before), risen = Deal.Value.risen };
            ApplyCapsuleShape();
            if (_cc != null) _cc.enabled = false;
            transform.SetPositionAndRotation(DealRules.ChairPoint(slot.position, slot.yaw), Quaternion.Euler(0f, slot.yaw, 0f));
            SyncedPosition.Value = transform.position; SyncedYaw.Value = slot.yaw;
            ResetMovementEpochServer(); SendMovementSnapshot(true);
        }

        // ---------------------------------------------------------------- guests: help up, tear up the contract
        public bool TryHelpUpServer(NetworkPlayerCharacter guest)
        {
            if (!CanStartDealAssist() || guest == null || guest == this || !guest.IsDowned || guest.IsFalling) return false;
            if (!InReach(guest.transform.position, DealRules.HelpRange) || !HasClearReachTo(guest) || SomeoneAssisting(guest)) return false;
            BeginDealAssistServer(guest, BodyActionKind.DealHelp, DealRules.HelpUpSeconds, guest.transform.position);
            return true;
        }

        public bool TryFreeFromTableServer(NetworkPlayerCharacter guest)
        {
            var match = MatchStateNetwork.Instance;
            if (!CanStartDealAssist() || match == null || guest == null || guest == this || !guest.IsTabled) return false;
            int table = guest.DealTable;
            if (table < 0 || table >= match.DealTables.Count || !InReach(match.DealTables[table].position, DealRules.FreeRange) || SomeoneAssisting(guest)) return false;
            BeginDealAssistServer(guest, BodyActionKind.DealFree, DealRules.FreeSeconds, match.DealTables[table].position);
            return true;
        }

        private bool CanStartDealAssist() =>
            IsServer && Role.Value == PlayerRole.Survivor && CanActServer && !IsHidden.Value && !ActionBusy && _vaultTimer <= 0 &&
            Hold.Value.kind == HoldKind.None && !IsOilSliding.Value && !BodyActionLocksInteraction && (!BodyActionBusy || IsSoftBodyAction);

        private static bool SomeoneAssisting(NetworkPlayerCharacter guest)
        {
            foreach (var other in MechanicsActors) if (other != null && other.DealAssistTarget == guest) return true;
            return false;
        }

        private void BeginDealAssistServer(NetworkPlayerCharacter guest, BodyActionKind kind, float seconds, Vector3 faceToward)
        {
            if (BodyActionBusy) CancelBodyActionServer();
            Vector3 to = faceToward - transform.position; to.y = 0;
            float yaw = to.sqrMagnitude > .01f ? Quaternion.LookRotation(to).eulerAngles.y : transform.eulerAngles.y;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f); SyncedYaw.Value = yaw; _serverLookYaw = yaw;
            IsCrouching.Value = false; IsSprinting.Value = false;
            _dealAssistTarget = guest;
            BeginBodyActionServer(kind, 0, seconds);
            ResetMovementEpochServer(); SendMovementSnapshot(true);
            PlaySoundClientRpc(kind == BodyActionKind.DealFree ? SoundCue.Shred : SoundCue.HealUse, transform.position);
        }

        // Called when the kneel or the tear-up runs its full length (TickBodyActionServer).
        private void FinishDealAssistServer()
        {
            var target = _dealAssistTarget; var kind = BodyAction.Value.kind;
            _dealAssistTarget = null;
            EndBodyActionServer(); ResetMovementEpochServer(); SendMovementSnapshot(true);
            if (target == null) return;
            if (kind == BodyActionKind.DealHelp && target.IsDowned)
            {
                target.RiseFromDealServer(target.transform.position, target.transform.eulerAngles.y, true);
                MatchStateNetwork.Instance?.OnGuestHelpedUpServer(target, this);
            }
            else if (kind == BodyActionKind.DealFree && target.IsTabled) target.FreeFromTableServer(this);
        }

        private void CancelDealAssistServer()
        {
            _dealAssistTarget = null;
            if (!IsDealAssisting) return;
            CancelBodyActionServer(); ResetMovementEpochServer(); SendMovementSnapshot(true);
        }

        private void FreeFromTableServer(NetworkPlayerCharacter rescuer)
        {
            var match = MatchStateNetwork.Instance;
            int table = DealTable;
            Vector3 stand = transform.position; float yaw = transform.eulerAngles.y;
            if (match != null && table >= 0 && table < match.DealTables.Count)
            {
                var slot = match.DealTables[table];
                stand = DealRules.ChairPoint(slot.position, slot.yaw) + Quaternion.Euler(0f, slot.yaw, 0f) * Vector3.right * .9f;
                if (UnityEngine.AI.NavMesh.SamplePosition(stand, out var hit, 1.5f, UnityEngine.AI.NavMesh.AllAreas)) stand = hit.position;
                yaw = slot.yaw + 180f;
                match.ReleaseTableServer(table);
            }
            RiseFromDealServer(stand, yaw, false);
            match?.OnGuestFreedServer(this, rescuer);
        }

        /// <summary>Server: back on their feet (helped up, freed, kicked loose or came to): half health and a rush of adrenaline.</summary>
        private void RiseFromDealServer(Vector3 at, float yaw, bool getUp)
        {
            double now = PresentationTime;
            Deal.Value = new DealState { stage = DealStage.None, strikes = Deal.Value.strikes, other = DealRules.NoOne, since = now, deadline = 0, risen = getUp ? now : 0 };
            int max = GameConfig.Instance != null ? GameConfig.Instance.survivorMaxHealth : 100;
            Health.Value = Mathf.Clamp(Mathf.Max(Health.Value, DealRules.RescuedHealth), 1, max);
            if (SugarRushRemaining.Value < UniqueItemRules.HitRushSeconds) SugarRushRemaining.Value = UniqueItemRules.HitRushSeconds;
            ApplyCapsuleShape();
            PlaceOnFootServer(StandingSpot(at), yaw);
            MatchStateNetwork.Instance?.SyncPlayerStatsServer(this);
        }

        /// <summary>
        /// Server: the contract ran out and they signed. They get up from the table like any guest who got away, but they
        /// work for Diddy now (the match's one signing). Nobody else is told.
        /// </summary>
        public void SignDealServer()
        {
            if (!IsServer || !IsTabled || !IsAlive.Value) return;
            var match = MatchStateNetwork.Instance;
            if (match == null || match.DealSigned.Value) { FinishDownedServer(match != null ? match.HunterClientId.Value : OwnerClientId); return; }
            int table = DealTable;
            var slot = match.DealTables[table];
            Vector3 stand = DealRules.ChairPoint(slot.position, slot.yaw) + Quaternion.Euler(0f, slot.yaw, 0f) * Vector3.right * .9f;
            if (UnityEngine.AI.NavMesh.SamplePosition(stand, out var hit, 1.5f, UnityEngine.AI.NavMesh.AllAreas)) stand = hit.position;
            match.ReleaseTableServer(table);
            IsTraitor.Value = true;
            TraitorOil.Value = DealRules.TraitorOilPours;
            // Fresh off the table, nothing is ready yet: no tripping the teammate who comes running to check on them.
            _tripReadyAt = _lockReadyAt = _oilReadyAt = PresentationTime + DealRules.TripCooldownSeconds;
            RiseFromDealServer(stand, slot.yaw + 180f, false);
            match.OnGuestSignedServer(this, table);
        }

        // ---------------------------------------------------------------- the traitor
        /// <summary>
        /// Server (the traitor's attack button): the dirty work nearest to hand. A guest right in front gets tripped; a
        /// closet with a guest hiding in it gets locked from outside; a closed door gets jammed shut against the guests.
        /// </summary>
        public bool TryTraitorDirtyWorkServer()
        {
            if (!IsServer || !IsTraitor.Value || !CanActServer || IsHidden.Value || ActionBusy || BodyActionLocksInteraction) return false;
            if (TryTraitorTripServer(false)) return true;
            if (TryTraitorLockServer()) return true;
            if (PresentationTime < _tripReadyAt) MechanicsNoticeServer($"TRIP READY IN {Mathf.CeilToInt(TripCooldown)}s");
            else if (PresentationTime < _lockReadyAt) MechanicsNoticeServer($"LOCK READY IN {Mathf.CeilToInt((float)(_lockReadyAt - PresentationTime))}s");
            return false;
        }

        // A closet with somebody else inside, then a closed door: locked or jammed for a few seconds, and Diddy is told where.
        private bool TryTraitorLockServer()
        {
            if (PresentationTime < _lockReadyAt) return false;
            var match = MatchStateNetwork.Instance;
            ProjectHollywood.Interaction.HidingSpotInteractable closet = null; float best = DealRules.LockRange;
            foreach (var spot in FindObjectsByType<ProjectHollywood.Interaction.HidingSpotInteractable>(FindObjectsSortMode.None))
            {
                if (!spot.IsSpawned || !spot.IsOccupied.Value || spot.OccupantObjectId.Value == NetworkObjectId || spot.Locked) continue;
                float d = Vector3.Distance(spot.transform.position, transform.position);
                if (d < best) { best = d; closet = spot; }
            }
            if (closet != null && closet.LockServer(DealRules.ClosetLockSeconds))
            {
                _lockReadyAt = PresentationTime + DealRules.LockCooldownSeconds;
                PresentInteractionServer(InteractionKind.Door);
                match?.OnTraitorLockedServer(this, closet.transform.position, $"{closet.spotDisplayName.ToUpperInvariant()} LOCKED WITH A GUEST INSIDE");
                return true;
            }
            ProjectHollywood.Interaction.DoorInteractable door = null; best = DealRules.LockRange;
            foreach (var d in FindObjectsByType<ProjectHollywood.Interaction.DoorInteractable>(FindObjectsSortMode.None))
            {
                if (!d.IsSpawned || d.IsOpen.Value || d.Jammed) continue;
                float distance = Vector3.Distance(d.transform.position, transform.position);
                if (distance < best) { best = distance; door = d; }
            }
            if (door == null) return false;
            door.JamServer(DealRules.DoorJamSeconds);
            _lockReadyAt = PresentationTime + DealRules.LockCooldownSeconds;
            PresentInteractionServer(InteractionKind.Door);
            match?.OnTraitorLockedServer(this, door.transform.position, "DOOR JAMMED SHUT");
            return true;
        }

        /// <summary>Server (the traitor's oil button): pour a quiet slick of baby oil at their feet. It trips the next guest to run through.</summary>
        public bool TryTraitorOilServer()
        {
            if (!IsServer || !IsTraitor.Value || !CanActServer || IsHidden.Value || ActionBusy || _vaultTimer > 0) return false;
            if (TraitorOil.Value == 0) { MechanicsNoticeServer("OUT OF BABY OIL"); return false; }
            if (PresentationTime < _oilReadyAt) { MechanicsNoticeServer($"BABY OIL READY IN {Mathf.CeilToInt((float)(_oilReadyAt - PresentationTime))}s"); return false; }
            TraitorOil.Value--;
            _oilReadyAt = PresentationTime + DealRules.TraitorOilCooldownSeconds;
            Vector3 spot = transform.position;
            if (UnityEngine.AI.NavMesh.SamplePosition(spot, out var hit, 1.5f, UnityEngine.AI.NavMesh.AllAreas) && Mathf.Abs(hit.position.y - spot.y) < 1f) spot = hit.position;
            MatchStateNetwork.Instance?.SpawnOilSpillServer(spot, NetworkObjectId, true);
            MechanicsNoticeServer(TraitorOil.Value > 0 ? $"BABY OIL DOWN · {TraitorOil.Value} LEFT" : "BABY OIL DOWN · THAT WAS THE LAST OF IT");
            return true;
        }

        /// <summary>
        /// Server (the traitor's attack): trip the guest right in front of them flat on the floor so Diddy can catch up.
        /// From any distance it looks like a stumble.
        /// </summary>
        public bool TryTraitorTripServer(bool notice = true)
        {
            if (!IsServer || !IsTraitor.Value || !CanActServer || IsHidden.Value || ActionBusy || BodyActionLocksInteraction) return false;
            if (PresentationTime < _tripReadyAt) { if (notice) MechanicsNoticeServer($"TRIP READY IN {Mathf.CeilToInt(TripCooldown)}s"); return false; }
            NetworkPlayerCharacter best = null; float bestDistance = DealRules.TripRange;
            foreach (var other in MechanicsActors)
            {
                if (other == null || other == this || !other.IsFreeGuest || other.IsHidden.Value) continue;
                if (PresentationTime - other._trippedAt < DealRules.TripSameGuestSeconds) continue;
                Vector3 d = other.transform.position - transform.position; d.y = 0f;
                if (Mathf.Abs(other.transform.position.y - transform.position.y) > 1.2f || d.magnitude > bestDistance) continue;
                if (d.sqrMagnitude > .01f && Vector3.Dot(transform.forward, d.normalized) < .2f) continue;
                if (!HasClearReachTo(other)) continue;
                bestDistance = d.magnitude; best = other;
            }
            if (best == null || !best.TryKnockdownServer(MechanicsRules.StumbleKnockdown, "YOU TRIPPED!")) return false;
            _tripReadyAt = PresentationTime + DealRules.TripCooldownSeconds;
            best._trippedAt = PresentationTime;
            PresentInteractionServer(InteractionKind.Door);
            MatchStateNetwork.Instance?.OnTraitorTripServer(this, best);
            return true;
        }

        // ---------------------------------------------------------------- host tick and movement
        private void TickDealServer(float dt)
        {
            if (Role.Value == PlayerRole.Hunter)
            {
                if (!IsCarryingGuest) return;
                var guest = CarriedGuestCharacter;
                if (guest == null || !guest.IsCarried || guest.Deal.Value.other != NetworkObjectId) { CarriedGuest.Value = DealRules.NoOne; return; }
                // The only way out of his arms (nobody wriggles free, however long he carries them): a teammate hits him or puts him
                // on the floor. Any stun (bat, spatula, air horn, fryer oil, the Feds) or the freeze ray knocks them loose.
                if (IsStunned.Value || FrozenRemaining.Value > 0f || !IsAlive.Value) DropCarriedGuestServer(true);
                return;
            }
            if (Role.Value != PlayerRole.Survivor) return;
            if (IsDealAssisting)
            {
                var target = _dealAssistTarget; var match = MatchStateNetwork.Instance;
                bool valid = target != null && (IsBodyAction(BodyActionKind.DealHelp)
                    ? target.IsDowned && InReach(target.transform.position, DealRules.HelpRange + .6f)
                    : target.IsTabled && match != null && target.DealTable < match.DealTables.Count && InReach(match.DealTables[target.DealTable].position, DealRules.FreeRange + .6f));
                if (!valid) CancelDealAssistServer();
            }
            var deal = Deal.Value;
            if (deal.stage == DealStage.None) return;
            if (!IsAlive.Value) { ClearDealServer(); return; }
            // The match is over: no signing, coming to or wriggling free on the results screen (the next match clears it).
            if (!DealActive) return;
            double now = PresentationTime;
            switch (deal.stage)
            {
                case DealStage.Downed:
                    _serverJumpRequested = false; IsSprinting.Value = false;
                    if (now >= deal.deadline)
                    {
                        RiseFromDealServer(transform.position, transform.eulerAngles.y, true);
                        MatchStateNetwork.Instance?.OnGuestCameToServer(this);
                    }
                    break;
                case DealStage.Carried:
                    var carrier = ById(deal.other);
                    if (carrier == null || carrier.CarriedGuest.Value != NetworkObjectId) { RiseFromDealServer(transform.position, transform.eulerAngles.y, false); break; }
                    // They can fight him (holding a direction shows it on every screen as the meter shrinking) but they can't get
                    // free: only a teammate can, by stunning him, which drops them (the hunter's side of this tick).
                    if (_serverMoveInput.sqrMagnitude > .25f) _struggleBonus += DealRules.StruggleStep(dt);
                    if (_struggleBonus >= .25f) { deal.deadline -= _struggleBonus; _struggleBonus = 0f; Deal.Value = deal; }
                    break;
                case DealStage.Tabled:
                    if (now >= deal.deadline) SignDealServer();
                    break;
            }
        }

        /// <summary>Server: forget the deal without ceremony (round reset, elimination, leaving).</summary>
        private void ClearDealServer()
        {
            var match = MatchStateNetwork.Instance;
            if (IsTabled && match != null) match.ReleaseTableServer(DealTable);
            if (IsCarried) { var carrier = DealCarrier; if (carrier != null && carrier.CarriedGuest.Value == NetworkObjectId) carrier.CarriedGuest.Value = DealRules.NoOne; }
            if (IsCarryingGuest)
            {
                var guest = CarriedGuestCharacter; CarriedGuest.Value = DealRules.NoOne;
                if (guest != null && guest.IsCarried) guest.RiseFromDealServer(guest.transform.position, guest.transform.eulerAngles.y, false);
            }
            _dealAssistTarget = null;
            if (Deal.Value.stage != DealStage.None || Deal.Value.strikes != 0 || Deal.Value.risen != 0)
                Deal.Value = new DealState { other = DealRules.NoOne };
            ApplyCapsuleShape();
        }

        private void ResetDealServer()
        {
            ClearDealServer(); _struggleBonus = 0f; _tripReadyAt = _lockReadyAt = _oilReadyAt = 0; _trippedAt = double.NegativeInfinity;
            if (IsTraitor.Value) IsTraitor.Value = false;
            if (TraitorOil.Value != 0) TraitorOil.Value = 0;
        }

        // Returns true when the deal owns the capsule this physics step (carried, at a table, falling, getting up).
        private bool TickDealMovementServer(float dt)
        {
            if (Role.Value != PlayerRole.Survivor) return false;
            if (IsCarried)
            {
                var carrier = DealCarrier;
                if (carrier != null) PlaceParkedServer(carrier.transform.TransformPoint(DealRules.CarryOffset), carrier.transform.eulerAngles.y + 90f);
                return true;
            }
            if (IsTabled)
            {
                var match = MatchStateNetwork.Instance; int table = DealTable;
                if (match != null && table >= 0 && table < match.DealTables.Count)
                {
                    var slot = match.DealTables[table];
                    PlaceParkedServer(DealRules.ChairPoint(slot.position, slot.yaw), slot.yaw);
                }
                return true;
            }
            if (IsFalling || DealRising)
            {
                SimulateOnFoot(Vector2.zero, transform.eulerAngles.y, false, false, ref _verticalVelocity, dt, true);
                IsSprinting.Value = false; _serverJumpRequested = false;
                SyncedPosition.Value = transform.position; SyncedYaw.Value = transform.eulerAngles.y;
                return true;
            }
            return false;
        }

        private void PlaceParkedServer(Vector3 position, float yaw)
        {
            if (_cc != null) _cc.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            _verticalVelocity = 0f; _serverJumpRequested = false; IsSprinting.Value = false;
            SyncedPosition.Value = position; SyncedYaw.Value = yaw;
        }

        private bool InReach(Vector3 point, float range)
        {
            Vector3 d = point - transform.position;
            return Mathf.Abs(d.y) < 1.6f && new Vector2(d.x, d.z).magnitude <= range;
        }

        // ---------------------------------------------------------------- interact and prompts
        // F: Diddy picks a downed guest up, sits a carried one down at a table in reach (or puts them down anywhere else);
        // a guest helps a downed teammate up or tears up a teammate's contract.
        private bool TryDealInteractServer()
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || !match.DealActive) return false;
            if (Role.Value == PlayerRole.Hunter)
            {
                if (IsCarryingGuest)
                {
                    int table = match.NearestFreeTable(transform.position, DealRules.TableRange);
                    if (table >= 0) return TryPlaceOnTableServer(table);
                    if (FindBestInteractable(out _) != null) return false;
                    DropCarriedGuestServer(false); return true;
                }
                var downed = NearestDealt(DealStage.Downed, DealRules.PickUpRange);
                return downed != null && TryPickUpGuestServer(downed);
            }
            if (Role.Value != PlayerRole.Survivor) return false;
            if (IsDealAssisting) { CancelDealAssistServer(); return true; }
            var tabled = NearestTabledInReach(match);
            if (tabled != null) return TryFreeFromTableServer(tabled);
            var teammate = NearestDealt(DealStage.Downed, DealRules.HelpRange);
            return teammate != null && TryHelpUpServer(teammate);
        }

        private NetworkPlayerCharacter NearestDealt(DealStage stage, float range)
        {
            NetworkPlayerCharacter best = null; float bestDistance = range;
            foreach (var other in MechanicsActors)
            {
                if (other == null || other == this || !other.IsSpawned || !other.IsAlive.Value || other.Role.Value != PlayerRole.Survivor || other.Deal.Value.stage != stage) continue;
                if (stage == DealStage.Downed && other.IsFalling) continue;
                Vector3 d = other.transform.position - transform.position;
                float distance = new Vector2(d.x, d.z).magnitude;
                if (Mathf.Abs(d.y) < 1.6f && distance <= bestDistance && HasClearReachTo(other)) { bestDistance = distance; best = other; }
            }
            return best;
        }

        private NetworkPlayerCharacter NearestTabledInReach(MatchStateNetwork match)
        {
            foreach (var other in MechanicsActors)
            {
                if (other == null || other == this || !other.IsTabled || !other.IsAlive.Value) continue;
                int table = other.DealTable;
                if (table >= 0 && table < match.DealTables.Count && InReach(match.DealTables[table].position, DealRules.FreeRange)) return other;
            }
            return null;
        }

        private bool TryDealPrompt(out string prompt)
        {
            prompt = null;
            var match = MatchStateNetwork.Instance;
            if (match == null || !match.DealActive) return false;
            string f = GameControls.InteractLabel;
            if (Role.Value == PlayerRole.Survivor)
            {
                if (IsTraitor.Value && Deal.Value.stage == DealStage.None && !IsHidden.Value && !DealRising)
                {
                    prompt = $"YOU WORK FOR DIDDY NOW — KEEP IT QUIET · [{GameControls.AttackLabel}] trip a guest, lock someone's closet or jam a door" +
                        (TraitorOil.Value > 0 ? $" · [{GameControls.OilLabel}] baby oil ({TraitorOil.Value})" : "");
                    return true;
                }
                switch (Deal.Value.stage)
                {
                    case DealStage.Downed:
                        prompt = IsFalling ? "YOU'RE DOWN" : $"YOU'RE DOWN — crawl to cover or a teammate · back up on your own in {Mathf.CeilToInt(DealRemaining)}s";
                        return true;
                    case DealStage.Carried:
                        prompt = "DIDDY'S GOT YOU — you can't break free · a teammate has to stun him to drop you";
                        return true;
                    case DealStage.Tabled:
                        prompt = Deal.Value.strikes >= DealRules.StrikesToSign
                            ? "SECOND TIME AT THE TABLE — SIGNING…"
                            : $"SIGNING AT {match.TableLabel(DealTable)} — sign and you work for Diddy · a teammate can tear it up · {Mathf.CeilToInt(DealRemaining)}s";
                        return true;
                }
                if (IsDealAssisting)
                {
                    var target = _dealAssistTarget != null ? _dealAssistTarget : NearestDealt(DealStage.Downed, DealRules.HelpRange + 1f);
                    string who = target != null ? target.PlayerNameNet.Value.ToString().ToUpperInvariant() : "THEM";
                    prompt = IsBodyAction(BodyActionKind.DealFree) ? $"TEARING UP {who}'S CONTRACT… (move to stop)" : $"HELPING {who} UP… (move to stop)";
                    return true;
                }
                if (DealRising) { prompt = "GETTING UP…"; return true; }
                if (IsHidden.Value) return false;
                var tabled = NearestTabledInReach(match);
                if (tabled != null) { prompt = $"[{f}] Tear up {tabled.PlayerNameNet.Value}'s contract"; return true; }
                var downed = NearestDealt(DealStage.Downed, DealRules.HelpRange);
                if (downed != null) { prompt = $"[{f}] Help {downed.PlayerNameNet.Value} up"; return true; }
                return false;
            }
            if (Role.Value != PlayerRole.Hunter) return false;
            if (IsCarryingGuest)
            {
                var guest = CarriedGuestCharacter;
                string who = guest != null ? guest.PlayerNameNet.Value.ToString() : "them";
                int table = match.NearestFreeTable(transform.position, DealRules.TableRange);
                if (table >= 0) { prompt = $"[{f}] Sit {who} down at {match.TableLabel(table)}"; return true; }
                int far = match.NearestFreeTable(transform.position, float.PositiveInfinity);
                string toward = far >= 0 ? $" · {match.TableLabel(far)} {Vector3.Distance(transform.position, match.DealTables[far].position):0}m" : "";
                if (FindBestInteractable(out _) != null) return false;
                prompt = $"[{f}] Put {who} down{toward}";
                return true;
            }
            var down = NearestDealt(DealStage.Downed, DealRules.PickUpRange);
            if (down != null)
            {
                string who = down.PlayerNameNet.Value.ToString(), a = GameControls.AttackLabel;
                prompt = match.CanOfferDeal ? $"[{f}] Offer {who} the 360 Deal (carry them to a table) · [{a}] finish them"
                    : match.DealSigned.Value ? $"[{a}] Finish {who} — you've already got your signature"
                    : $"[{a}] Finish {who} — one deal at a time";
                return true;
            }
            return false;
        }
    }
}
