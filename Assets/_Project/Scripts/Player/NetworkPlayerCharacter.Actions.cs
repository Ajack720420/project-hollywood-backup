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

        private void BeginCharacterActionServer(CharacterAction kind, float duration, float contact, System.Action resolve)
        {
            if (kind != CharacterAction.Equip) InterruptMechanicsForCombatServer(kind);
            _actionRole = Role.Value;
            ActionState.Value = new CharacterActionState { kind = kind, sequence = ActionState.Value.sequence + 1,
                started = PresentationTime, duration = duration };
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
            if (_pendingContact == null) return;
            if (!CanActServer || IsHidden.Value || Role.Value != _actionRole || _vaultTimer > 0 || SwitchActive.Value || SwitchBursting)
            { CancelCombatServer(); return; }
            if (PresentationTime < _contactAt) return;
            var resolve = _pendingContact; _pendingContact = null; resolve();
        }

        private NetworkPlayerCharacter _finishTarget;

        public void PerformPrimaryAttackServer()
        {
            // Diddy's traitor has dirty work instead of a swing (NetworkPlayerCharacter.Deal).
            if (IsTraitor.Value) { TryTraitorDirtyWorkServer(); return; }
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
                if (downed != null && (toDowned.sqrMagnitude < .25f || Vector3.Dot(transform.forward, toDowned.normalized) > .2f)) _finishTarget = downed;
            }
            BeginCharacterActionServer(axe ? CharacterAction.Axe : CharacterAction.Bat, duration,
                axe ? CombatTimeline.AxeContact : CombatTimeline.BatContact, () => MeleeContactPassServer(0));
            PlaySoundClientRpc(SoundCue.MeleeSwing, transform.position);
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
            float radius = axe ? cfg.hunterMeleeRadius : 1;
            Vector3 origin = transform.position + Vector3.up * .9f + transform.forward * (range * .5f);
            var hitObjects = new HashSet<ulong>();
            bool landed = false;
            foreach (var col in Physics.OverlapSphere(origin, radius))
            {
                var target = col.GetComponentInParent<NetworkPlayerCharacter>();
                // A guest on the floor can still be finished by the axe; one carried or at a table can't be reached, and
                // Diddy's own traitor is never hit.
                if (!target || target == this || !target.IsAlive.Value || target.IsHidden.Value || target.IsTraitor.Value ||
                    (target.IsDealt && !(axe && target.IsDowned && !target.IsFalling)) ||
                    target.Role.Value != (axe ? PlayerRole.Survivor : PlayerRole.Hunter) || !hitObjects.Add(target.NetworkObjectId)) continue;
                Vector3 delta = target.transform.position - transform.position; delta.y = 0;
                if (delta.magnitude > range || (delta.sqrMagnitude > .01f && Vector3.Dot(transform.forward, delta.normalized) < .45f) ||
                    !GameplayPhysics.HasLineOfSight(transform.position + Vector3.up * .9f, target.transform.position + Vector3.up * .9f, transform, target.transform)) continue;
                Vector3 swingDirection = delta.sqrMagnitude > .01f ? delta.normalized : transform.forward;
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
                    target.TakeAxeHitServer(cfg.hunterMeleeDamage, OwnerClientId);
                    bool finished = !target.IsAlive.Value || target.IsDowned;
                    PresentCombatFeedbackRpc(finished ? CombatFeedbackKind.Elimination : CombatFeedbackKind.Hit, target.transform.position, applied);
                    target.PresentCombatFeedbackRpc(CombatFeedbackKind.Damage, transform.position, applied);
                    PlaySoundClientRpc(SoundCue.MeleeHit, target.transform.position);
                    PlayImpactEffectClientRpc(finished ? ImpactEffectKind.Elimination : ImpactEffectKind.AxeHit, ImpactPoint(target, swingDirection), swingDirection, target.NetworkObjectId);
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
                if (downed != null && downed.IsDowned && !downed.IsFalling && delta.magnitude <= range + 1f)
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
            if (axe && !landed && final) ReportAxeNearMissServer(range);
            return landed;
        }
    }
}
