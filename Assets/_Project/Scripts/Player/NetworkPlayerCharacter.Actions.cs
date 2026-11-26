using System.Collections.Generic;
using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    public partial class NetworkPlayerCharacter
    {
        public NetworkVariable<HunterEquipment> ActiveHunterEquipment = new NetworkVariable<HunterEquipment>(HunterEquipment.Axe);
        public NetworkVariable<CharacterActionState> ActionState = new NetworkVariable<CharacterActionState>();
        public NetworkVariable<double> HitReactionAt = new NetworkVariable<double>(-100);
        // Replicated so every peer can play the vault clip; the vault itself stays server-authoritative.
        public NetworkVariable<bool> VaultPresentation = new NetworkVariable<bool>();
        // Replicated hand interactions (doors, pickups, healing, shouting) so every peer can animate them.
        public NetworkVariable<InteractionState> Interaction = new NetworkVariable<InteractionState>();
        public float InteractionElapsed => Mathf.Max(0, (float)(PresentationTime - Interaction.Value.started));
        public bool InteractionBusy => Interaction.Value.kind != InteractionKind.None && InteractionElapsed < Interaction.Value.duration;
        public void PresentInteractionServer(InteractionKind kind)
        {
            if (!IsServer || !IsSpawned || kind == InteractionKind.None) return;
            Interaction.Value = new InteractionState { kind = kind, sequence = Interaction.Value.sequence + 1, started = PresentationTime, duration = InteractionTimeline.DurationOf(kind) };
        }
        private System.Action _pendingContact;
        private double _contactAt;
        private PlayerRole _actionRole;
        public double PresentationTime => IsSpawned && NetworkManager != null ? MatchClock.Now(NetworkManager) : Time.timeAsDouble;
        public float ActionElapsed => Mathf.Max(0, (float)(PresentationTime - ActionState.Value.started));
        public bool ActionBusy => ActionState.Value.kind != CharacterAction.None && ActionElapsed < ActionState.Value.duration;
        public bool IsVaulting => _vaultTimer > 0;
        public bool EliminationVisible => !IsAlive.Value && ActionState.Value.kind == CharacterAction.Eliminate && ActionBusy;

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void SelectHunterEquipmentRpc(HunterEquipment equipment) => SelectHunterEquipmentServer(equipment);
        public void SelectHunterEquipmentServer(HunterEquipment equipment)
        {
            if (!CanActServer || IsHidden.Value || Role.Value != PlayerRole.Hunter || ActionBusy ||
                SwitchActive.Value || SwitchBursting || equipment > HunterEquipment.Throwable ||
                (equipment == HunterEquipment.Throwable && BabyOilCount.Value == 0)) return;
            ActiveHunterEquipment.Value = equipment;
            BeginCharacterActionServer(CharacterAction.Equip, .20f, 0, null);
        }

        private void BeginCharacterActionServer(CharacterAction kind, float duration, float contact, System.Action resolve, ulong target = 0)
        {
            if (kind != CharacterAction.Equip) InterruptMechanicsForCombatServer(kind);
            _actionRole = Role.Value;
            ActionState.Value = new CharacterActionState { kind = kind, sequence = ActionState.Value.sequence + 1,
                started = PresentationTime, duration = duration, target = target };
            _pendingContact = resolve; _contactAt = PresentationTime + contact;
        }
        private void CancelCombatServer()
        {
            _pendingContact = null;
            ActionState.Value = new CharacterActionState { sequence = ActionState.Value.sequence + 1 };
        }
        private void TickCharacterActionServer()
        {
            bool vaulting = _vaultTimer > 0f;
            if (VaultPresentation.Value != vaulting) VaultPresentation.Value = vaulting;
            if (!ActionBusy && ActiveHunterEquipment.Value == HunterEquipment.Throwable && ActionState.Value.kind == CharacterAction.Throw)
                ActiveHunterEquipment.Value = HunterEquipment.Axe;
            // A quick oil-gun shot (its own button) hands the axe back the moment the shot is done.
            if (_axeAfterShot && !ActionBusy)
            {
                _axeAfterShot = false;
                if (ActiveHunterEquipment.Value == HunterEquipment.OilGun && !SwitchActive.Value && !SwitchBursting) ActiveHunterEquipment.Value = HunterEquipment.Axe;
            }
            TickAttackBufferServer();
            if (_pendingContact == null) return;
            if (!CanActServer || IsHidden.Value || Role.Value != _actionRole || _vaultTimer > 0 || SwitchActive.Value || SwitchBursting)
            { CancelCombatServer(); return; }
            if (PresentationTime < _contactAt) return;
            var resolve = _pendingContact; _pendingContact = null; resolve();
        }

        private NetworkPlayerCharacter _finishTarget;

        // Nothing solid between the swing and its target (walls, shut doors): the check every melee hit makes.
        private bool CanReachWithBlade(NetworkPlayerCharacter target) =>
            GameplayPhysics.HasLineOfSight(transform.position + Vector3.up * .9f, target.transform.position + Vector3.up * .9f, transform, target.transform);

        // A finishing blow on a guest on the floor: walls and shut doors stop it, but a guest who crawled under a desk or a
        // booth table is still in reach (HasClearReachTo: clear at chest height or at knee height).
        private bool CanFinishWithBlade(NetworkPlayerCharacter downed) => HasClearReachTo(downed);

        public void PerformPrimaryAttackServer()
        {
            // Diddy's traitor has dirty work instead of a swing (NetworkPlayerCharacter.Deal).
            if (IsTraitor.Value) { TryTraitorDirtyWorkServer(); return; }
            // A guest swinging out of a dodge's recovery: the swing wins.
            if (DodgeRecovering) EndDodgeServer();
            // At a hangout it's a slap (or a bat smack) that throws a friend, whatever's in hand (NetworkPlayerCharacter.Hangout).
            if (TryHangoutSwingServer()) return;
            if (!CanActServer || IsHidden.Value || ActionBusy || _vaultTimer > 0 || _meleeCooldownTimer > 0 || MechanicsBlocksCombat ||
                (Role.Value == PlayerRole.Hunter && (SwitchActive.Value || SwitchBursting)) ||
                (Role.Value == PlayerRole.Survivor && (!HasMeleeWeapon || EquippedSurvivorWeapon.Value != SurvivorWeapon.Bat))) return;
            var cfg = GameConfig.Instance;
            bool axe = Role.Value == PlayerRole.Hunter;
            float duration = axe ? CombatTimeline.AxeDuration : CombatTimeline.BatDuration;
            _meleeCooldownTimer = Mathf.Max(duration, axe ? cfg.hunterMeleeCooldown : HoldingSpatula ? UniqueItemRules.SpatulaCooldown : cfg.baseballBatSwingCooldown);
            if (axe) { ActiveHunterEquipment.Value = HunterEquipment.Axe; IsCloaked.Value = false; CloakRemaining.Value = 0; }
            // Swinging over a guest lying in front of him: this one is a finishing blow (ResolveMeleeContactServer).
            _finishTarget = null;
            if (axe && DealActive)
            {
                var downed = NearestDealt(DealStage.Downed, cfg.hunterMeleeRange);
                Vector3 toDowned = downed != null ? downed.transform.position - transform.position : Vector3.zero; toDowned.y = 0;
                if (downed != null && (toDowned.sqrMagnitude < .25f || Vector3.Dot(transform.forward, toDowned.normalized) > .2f) && CanFinishWithBlade(downed))
                    _finishTarget = downed;
            }
            // The opponent the swing goes for (MeleeAssistRules): the lunge steers onto them and the blade favours them. A
            // finishing blow keeps its own target.
            var aimed = _finishTarget == null ? PickSwingTargetServer(axe) : null;
            BeginCharacterActionServer(axe ? CharacterAction.Axe : CharacterAction.Bat, duration,
                axe ? CombatTimeline.AxeContact : CombatTimeline.BatContact, () => MeleeContactPassServer(0), aimed != null ? aimed.NetworkObjectId : 0);
            PlaySoundClientRpc(SoundCue.MeleeSwing, transform.position);
            SayServer(VoiceLine.Swing);
        }

        // ---------------------------------------------------------------- melee assist (MeleeAssistRules)
        private static readonly List<NetworkPlayerCharacter> s_SwingCandidates = new List<NetworkPlayerCharacter>(8);
        private NetworkPlayerCharacter _swingTargetCache;
        private double _attackBufferedUntil = -1;

        /// <summary>The opponent the current swing went for (ActionState.target), on any peer; null for none.</summary>
        public NetworkPlayerCharacter SwingTarget
        {
            get
            {
                ulong id = ActionState.Value.target;
                if (id == 0 || NetworkManager == null || NetworkManager.SpawnManager == null) return null;
                if (_swingTargetCache != null && _swingTargetCache.IsSpawned && _swingTargetCache.NetworkObjectId == id) return _swingTargetCache;
                _swingTargetCache = NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(id, out var target) ? target.GetComponent<NetworkPlayerCharacter>() : null;
                return _swingTargetCache;
            }
        }

        // Who a swing may go for: the other side, standing in the open (not a thrown guest, nor one already in the Deal).
        private bool CanSwingAt(NetworkPlayerCharacter target, bool axe) =>
            target != null && target != this && target.IsSpawned && target.IsAlive.Value && !target.IsHidden.Value && !target.IsTraitor.Value &&
            !target.IsDealt && !(axe && target.IsLaunchProtected) && target.Role.Value == (axe ? PlayerRole.Survivor : PlayerRole.Hunter);

        // The opponent nearest the middle of the view within the swing's pull, in the clear.
        private NetworkPlayerCharacter PickSwingTargetServer(bool axe)
        {
            NetworkPlayerCharacter best = null; float bestScore = float.MaxValue;
            float yaw = transform.eulerAngles.y, range = axe ? MeleeAssistRules.MagnetRange : MeleeAssistRules.BatMagnetRange;
            Vector3 eye = transform.position + Vector3.up * .9f;
            foreach (var other in MechanicsActors)
            {
                if (!CanSwingAt(other, axe) || !MeleeAssistRules.Score(transform.position, yaw, other.transform.position, range, out float score) || score >= bestScore) continue;
                if (!GameplayPhysics.HasLineOfSight(eye, other.transform.position + Vector3.up * .9f, transform, other.transform)) continue;
                best = other; bestScore = score;
            }
            return best;
        }

        // Where the blade sweeps: along the lunge onto the swing's target (its last line if they dodged), else straight ahead.
        private Vector3 SwingDirection()
        {
            var target = SwingTarget;
            if (target == null) return transform.forward;
            if (ActionState.Value.kind == CharacterAction.Axe && _lungeSequence == ActionState.Value.sequence && _lungeDirection.sqrMagnitude > .5f) return _lungeDirection;
            Vector3 to = target.transform.position - transform.position; to.y = 0;
            return to.sqrMagnitude > .01f ? to.normalized : transform.forward;
        }

        /// <summary>Server: a player's swing. Pressed a moment before the last one is over, it is kept and goes the moment it can.</summary>
        public void RequestPrimaryAttackBufferedServer()
        {
            uint before = ActionState.Value.sequence;
            PerformPrimaryAttackServer();
            bool started = ActionState.Value.sequence != before;
            _attackBufferedUntil = !started && !IsTraitor.Value && (ActionBusy || _meleeCooldownTimer > 0 || IsDodging)
                ? PresentationTime + CombatAimRules.AttackBufferSeconds : -1;
        }

        private void TickAttackBufferServer()
        {
            if (_attackBufferedUntil < 0) return;
            if (PresentationTime > _attackBufferedUntil || !CanActServer) { _attackBufferedUntil = -1; return; }
            if (ActionBusy || _meleeCooldownTimer > 0 || (IsDodging && !DodgeRecovering)) return;
            _attackBufferedUntil = -1;
            PerformPrimaryAttackServer();
        }

        // Chest height on the face the attacker sees, so the flash is not buried inside the body mesh.
        private static Vector3 ImpactPoint(NetworkPlayerCharacter target, Vector3 swingDirection) =>
            target.transform.position + Vector3.up * 1.1f - swingDirection * .3f;

        // Sent by the attacker's avatar; every peer shows the burst, blood, hit-stop and recoil (MeleeImpactFeel).
        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void PlayImpactEffectClientRpc(ImpactEffectKind kind, Vector3 position, Vector3 direction, ulong targetId)
        {
            NetworkPlayerCharacter target = null;
            if (NetworkManager != null && NetworkManager.SpawnManager != null && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(targetId, out var targetObject))
                target = targetObject.GetComponent<NetworkPlayerCharacter>();
            MeleeImpactFeel.Present(kind, this, target, position, direction);
        }

        // The blade stays live for CombatAimRules.MeleeActiveWindow after contact: a swing that finds nobody at contact
        // checks again a couple of times (someone stepping into it still gets hit) before it counts as a miss.
        private void MeleeContactPassServer(int pass)
        {
            bool last = pass >= CombatAimRules.MeleeActiveChecks - 1;
            if (ResolveMeleeContactServer(last) || last) return;
            _pendingContact = () => MeleeContactPassServer(pass + 1);
            _contactAt = PresentationTime + CombatAimRules.MeleeActiveWindow / (CombatAimRules.MeleeActiveChecks - 1);
        }

        // Returns true when the swing is over (it landed, or the weapon is gone).
        private bool ResolveMeleeContactServer(bool final)
        {
            var cfg = GameConfig.Instance;
            bool axe = Role.Value == PlayerRole.Hunter;
            if (axe ? ActiveHunterEquipment.Value != HunterEquipment.Axe : EquippedSurvivorWeapon.Value != SurvivorWeapon.Bat || !HasMeleeWeapon) return true;
            bool spatula = !axe && HoldingSpatula;
            float range = axe ? cfg.hunterMeleeRange : spatula ? UniqueItemRules.SpatulaRange : cfg.baseballBatRange;
            // The blade sweeps a wide arc in front along the swing (MeleeAssistRules), its own target caught a little wider.
            Vector3 sweep = SwingDirection();
            ulong aimed = ActionState.Value.target;
            bool landed = false, evaded = false;
            s_SwingCandidates.Clear(); s_SwingCandidates.AddRange(MechanicsActors);
            foreach (var target in s_SwingCandidates)
            {
                // A guest on the floor can still be finished by the axe; one carried or at a table can't be reached, and
                // Diddy's own traitor is never hit.
                if (!target || target == this || !target.IsSpawned || !target.IsAlive.Value || target.IsHidden.Value || target.IsTraitor.Value ||
                    (target.IsDealt && !(axe && target.IsDowned && !target.IsFalling)) || (axe && target.IsLaunchProtected) ||
                    target.Role.Value != (axe ? PlayerRole.Survivor : PlayerRole.Hunter) || (axe && target.HasEvadedSwing(this))) continue;
                if (!MeleeAssistRules.InSweep(transform.position, sweep, target.transform.position, range, target.NetworkObjectId == aimed) ||
                    !CanReachWithBlade(target)) continue;
                // Mid-dodge the blade passes through them (EvadeRules), for the rest of this swing.
                if (axe && target.DodgeEvading) { target.EvadedSwingServer(this); evaded = true; continue; }
                Vector3 delta = target.transform.position - transform.position; delta.y = 0;
                Vector3 swingDirection = delta.sqrMagnitude > .01f ? delta.normalized : sweep;
                landed = true;
                if (axe && target.TryHelmetBlockServer())
                {
                    ItemNoticeRpc("HIS HOCKEY HELMET TOOK THAT ONE");
                    PlaySoundClientRpc(SoundCue.MeleeHit, target.transform.position);
                    PlayImpactEffectClientRpc(ImpactEffectKind.HelmetBlock, ImpactPoint(target, swingDirection) + Vector3.up * .5f, swingDirection, target.NetworkObjectId);
                }
                else if (axe)
                {
                    int applied = Mathf.Min(cfg.hunterMeleeDamage, target.Health.Value);
                    // While the 360 Deal is on, the finishing hit puts them on the floor instead (TakeAxeHitServer).
                    target.TakeAxeHitServer(cfg.hunterMeleeDamage, OwnerClientId, swingDirection);
                    bool finished = !target.IsAlive.Value || target.IsDowned;
                    PresentCombatFeedbackRpc(finished ? CombatFeedbackKind.Elimination : CombatFeedbackKind.Hit, target.transform.position, applied);
                    target.PresentCombatFeedbackRpc(CombatFeedbackKind.Damage, transform.position, applied);
                    PlaySoundClientRpc(SoundCue.MeleeHit, target.transform.position);
                    PlayImpactEffectClientRpc(finished ? ImpactEffectKind.Elimination : ImpactEffectKind.AxeHit, ImpactPoint(target, swingDirection), swingDirection, target.NetworkObjectId);
                    // A finishing blow has its own line (Kill / DownGuest, said where the guest goes out or down).
                    if (!finished) SayServer(VoiceLine.HitGuest);
                }
                else if (spatula)
                {
                    // A quick flat smack: half the bat's stun, but it flips him back out of reach.
                    Vector3 contact = ImpactPoint(target, swingDirection);
                    target.ApplyStunServer(UniqueItemRules.SpatulaStunSeconds);
                    target.ShoveServer(swingDirection, UniqueItemRules.SpatulaKnockback);
                    MatchStateNetwork.Instance?.ReportDiddyStunServer(this, "SPATULA");
                    PresentCombatFeedbackRpc(CombatFeedbackKind.Stun, target.transform.position, 0);
                    SpatulaDurability.Value = Mathf.Max(0, SpatulaDurability.Value - 1);
                    if (SpatulaDurability.Value == 0) ItemNoticeRpc("THE SPATULA SNAPPED");
                    PlaySoundClientRpc(SoundCue.BatStunHit, contact);
                    PlayImpactEffectClientRpc(ImpactEffectKind.SpatulaSmack, contact, swingDirection, target.NetworkObjectId); return true;
                }
                else
                {
                    target.ApplyStunServer(cfg.baseballBatStunDuration);
                    MatchStateNetwork.Instance?.ReportDiddyStunServer(this, "BASEBALL BAT");
                    target.LaunchFeelRpc(target.transform.position);   // he is thrown back: the whoop and the thump (and a beat of slow motion in solo)
                    PresentCombatFeedbackRpc(CombatFeedbackKind.Stun, target.transform.position, 0);
                    BatDurability.Value = Mathf.Max(0, BatDurability.Value - 1);
                    PlaySoundClientRpc(SoundCue.BatStunHit, target.transform.position);
                    PlayImpactEffectClientRpc(ImpactEffectKind.BatStun, ImpactPoint(target, swingDirection), swingDirection, target.NetworkObjectId); return true;
                }
            }
            // A guest on the floor lies under the swing's sweep, and the lunge carries him over them: a swing started over
            // somebody lying in front of him comes down on them and finishes them.
            if (axe && !landed && DealActive)
            {
                var downed = _finishTarget;
                Vector3 delta = downed != null ? downed.transform.position - transform.position : Vector3.zero; delta.y = 0;
                // Never through a wall or a shut door (CanFinishWithBlade).
                if (downed != null && downed.IsDowned && !downed.IsFalling && delta.magnitude <= range + 1f && CanFinishWithBlade(downed))
                {
                    _finishTarget = null;
                    Vector3 swingDirection = delta.sqrMagnitude > .01f ? delta.normalized : transform.forward;
                    downed.TakeAxeHitServer(cfg.hunterMeleeDamage, OwnerClientId);
                    PresentCombatFeedbackRpc(CombatFeedbackKind.Elimination, downed.transform.position, 0);
                    PlaySoundClientRpc(SoundCue.MeleeHit, downed.transform.position);
                    PlayImpactEffectClientRpc(ImpactEffectKind.Elimination, downed.transform.position + Vector3.up * .3f, swingDirection, downed.NetworkObjectId);
                    return true;
                }
            }
            // Nobody in the way: a fallen barricade in front of him takes the chop instead (MatchStateNetwork.Barricades).
            if (axe && !landed && MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.ChopBarricadeServer(this)) return true;
            // Ambient NPCs in melee reach (fast-food/store staff, party crowd) can be killed by Diddy or Survivors with no weapon wear.
            if (!landed && TryHitNpcMeleeServer(sweep, range, spatula)) return true;
            if (axe && !landed && !evaded && final) ReportAxeNearMissServer(range);
            return landed;
        }

        private bool TryHitNpcMeleeServer(Vector3 sweep, float range, bool spatula)
        {
            float npcReach = Mathf.Max(range + .4f, 2.75f);
            int npc = HangoutNpcs.FindMeleeHit(transform.position, sweep, npcReach, transform, out Vector3 hitPoint);
            if (npc < 0 || MatchStateNetwork.Instance == null ||
                !MatchStateNetwork.Instance.DropHangoutNpcServer(npc, transform.position, hitPoint)) return false;
            Vector3 away = hitPoint - transform.position; away.y = 0f;
            away = away.sqrMagnitude > .01f ? away.normalized : sweep;
            PlaySoundClientRpc(spatula ? SoundCue.BatStunHit : SoundCue.MeleeHit, hitPoint);
            PresentNpcMeleeFeelClientRpc(hitPoint, away, Role.Value == PlayerRole.Hunter);
            return true;
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void PresentNpcMeleeFeelClientRpc(Vector3 hitPoint, Vector3 direction, bool axe)
        {
            if (Application.isPlaying)
                ImpactPosePresenter.For(this)?.Hold(BloodRules.HitStopSeconds(ImpactEffectKind.Elimination));
            if (axe) BloodPresenter.For(this)?.BloodyAxe(BloodRules.AxeBloodPerHit);
            if (IsOwner && !IsBot.Value && !IsRecoveryProxy.Value)
            {
                AddCameraShake(.26f);
                AddCombatCameraFeel(CombatFeedbackKind.Hit, hitPoint, 0);
            }
        }
    }
}
