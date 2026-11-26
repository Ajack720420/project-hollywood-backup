using System.Collections.Generic;
using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectHollywood.Player
{
    public enum MechanicsInterrupt : byte { Combat, Damage, Stun, OilPull, Knockdown, Hidden, Eliminated, PhaseEnd, Reset }

    // Animation-driven mechanics: emotes and celebrations, oil footing (stagger and knockdown), seats and sodas, Wal-Debt
    // carry/search/cart, dodges, fear/disappointment reactions. Owners only send requests. The host validates them, owns
    // every timer, resource, reservation and movement, and replicates BodyAction/Hold so every peer — including one that
    // joins mid-action — presents the same phase from server time. Animation never decides anything here.
    public partial class NetworkPlayerCharacter
    {
        public NetworkVariable<BodyActionState> BodyAction = new NetworkVariable<BodyActionState>();
        public NetworkVariable<HoldState> Hold = new NetworkVariable<HoldState>();
        public NetworkVariable<byte> StaminaPercent = new NetworkVariable<byte>(100);
        public NetworkVariable<byte> SodaCount = new NetworkVariable<byte>(0);

        // Every spawned character on this peer (allocation-free lookups for prompts, seats and reactions).
        public static readonly List<NetworkPlayerCharacter> MechanicsActors = new List<NetworkPlayerCharacter>(8);

        public float BodyActionElapsed => Mathf.Max(0, (float)(PresentationTime - BodyAction.Value.started));
        public bool BodyActionBusy => BodyAction.Value.kind != BodyActionKind.None && BodyActionElapsed < BodyAction.Value.duration;
        public bool IsBodyAction(BodyActionKind kind) => BodyActionBusy && BodyAction.Value.kind == kind;
        public bool IsSeated => Hold.Value.kind == HoldKind.Seat;
        public bool IsCarryingCarton => Hold.Value.kind == HoldKind.Carton;
        public bool IsPushingCart => Hold.Value.kind == HoldKind.Cart;
        public bool IsKnockedDown => IsBodyAction(BodyActionKind.OilKnockdown);
        public bool IsDodging => IsBodyAction(BodyActionKind.Dodge);
        // Both hands on a carton, the cart, or the electric scooter handlebars: weapon presenters stow held items.
        public bool HandsOccupiedByMechanics => IsCarryingCarton || IsPushingCart || IsRidingScooter || (IsBodyAction(BodyActionKind.Drink) && BodyAction.Value.variant == 1) || DealHandsBusy;
        public bool HoldsProp(int index) => (Hold.Value.kind == HoldKind.Carton || Hold.Value.kind == HoldKind.Cart) && Hold.Value.id == index;
        // Emotes, reactions, the oil stagger and the pocket pat give way to any new request.
        private bool IsSoftBodyAction => BodyActionBusy && (BodyAction.Value.kind == BodyActionKind.Emote || BodyAction.Value.kind == BodyActionKind.Reaction ||
            BodyAction.Value.kind == BodyActionKind.OilStumble || (BodyAction.Value.kind == BodyActionKind.Search && BodyAction.Value.variant == (byte)SearchKind.Pockets));
        // While these run the body is committed: no interactions, no attacks.
        public bool BodyActionLocksInteraction => IsDodging || IsKnockedDown || IsBodyAction(BodyActionKind.SeatEnter) || IsBodyAction(BodyActionKind.SeatExit) ||
            IsBodyAction(BodyActionKind.PushEnter) || IsBodyAction(BodyActionKind.PushExit);
        public bool MechanicsBlocksCombat => BodyActionLocksInteraction || IsCarryingGuest;
        // The host owns the capsule while any of these run, so the owner stops predicting (movement mode 5).
        public bool MechanicsMovementLocked => IsDodging || IsKnockedDown || Hold.Value.kind == HoldKind.Seat || Hold.Value.kind == HoldKind.Cart || DealLocksMovement ||
            (IsBodyAction(BodyActionKind.Search) && BodyAction.Value.variant == (byte)SearchKind.Shelf);
        private float MechanicsSpeedFactor() => Hold.Value.kind == HoldKind.Carton ? MechanicsTuning.Instance.carrySpeedFactor : 1f;

        // ---------------------------------------------------------------- host-only state
        private RequestLimiter _emoteLimiter;
        private float _stamina = 100f, _sinceStaminaSpend = 99f;
        private double _knockdownImmuneUntil, _nextFearAt, _nextDisappointedAt, _nextPocketsAt, _nextMechanicsNoticeAt;
        private float _slickExposure, _slickContactAge = 99f, _hunterAwayFor = 99f, _reactionScanTimer, _standIntent;
        private bool _wasOilSlowed, _wasStunned, _wasOilSliding;
        private double _lastHitAt = double.NaN;
        private MatchPhase _lastMechanicsPhase = MatchPhase.WaitingForPlayers;

        private void InitializeMechanics()
        {
            if (!MechanicsActors.Contains(this)) MechanicsActors.Add(this);
            if (IsServer) { _stamina = MechanicsTuning.Instance.staminaMax; _emoteLimiter.Reset(); _lastHitAt = HitReactionAt.Value; }
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                MechanicsPresentation.Attach(this);
                if (IsOwner && !IsBot.Value && !IsRecoveryProxy.Value)
                {
                    UI.MechanicsHud.Attach(this);
                    UI.ScooterHud.Attach(this);
                }
            }
        }

        // Disconnect or despawn: free the seat and shelf, and leave a held carton or cart where it is for everyone else.
        // Only world state is written here; this object is on its way out.
        private void ShutdownMechanics()
        {
            MechanicsActors.Remove(this);
            if (!IsServer) return;
            SeatInteractable.ReleaseServer(this);
            if (_searchSpot != null) { ShelfSearchSpot.ReleaseServer(_searchSpot, this); _searchSpot = null; }
            var world = MechanicsWorldDirector.Instance;
            if (world == null) return;
            if (Hold.Value.kind == HoldKind.Carton)
            {
                var carton = CartonByIndex(Hold.Value.id);
                world.PlaceServer(Hold.Value.id, MechanicsWorldDirector.GroundBelow(carton ? carton.transform.position : transform.position), transform.eulerAngles.y);
            }
            else if (Hold.Value.kind == HoldKind.Cart)
            {
                var cart = ShoppingCartProp.ByIndex(Hold.Value.id);
                if (cart) world.PlaceServer(Hold.Value.id, cart.transform.position, cart.transform.eulerAngles.y);
            }
        }

        private void BeginBodyActionServer(BodyActionKind kind, byte variant, float duration)
        {
            BodyAction.Value = new BodyActionState { kind = kind, variant = variant, sequence = BodyAction.Value.sequence + 1, started = PresentationTime, duration = duration };
        }

        private void EndBodyActionServer()
        {
            if (BodyAction.Value.kind == BodyActionKind.None) return;
            BodyAction.Value = new BodyActionState { sequence = BodyAction.Value.sequence + 1, started = PresentationTime };
        }

        // Ends the current timed action, undoing whatever it had reserved (a soda is kept, a shelf is freed).
        private void CancelBodyActionServer()
        {
            if (BodyAction.Value.kind == BodyActionKind.Drink) _drinkPending = false;
            if (BodyAction.Value.kind == BodyActionKind.Search) ReleaseSearchServer();
            EndBodyActionServer();
        }

        private void MechanicsNoticeServer(string message)
        {
            if (string.IsNullOrEmpty(message) || IsBot.Value || PresentationTime < _nextMechanicsNoticeAt) return;
            _nextMechanicsNoticeAt = PresentationTime + .5f;
            ItemNoticeRpc(new FixedString128Bytes(message));
        }

        private void ResetMechanicsServer()
        {
            InterruptMechanicsServer(MechanicsInterrupt.Reset);
            EndBodyActionServer();
            SodaCount.Value = 0;
            _stamina = MechanicsTuning.Instance.staminaMax; _sinceStaminaSpend = 99f; StaminaPercent.Value = 100;
            _knockdownImmuneUntil = _nextFearAt = _nextDisappointedAt = _nextPocketsAt = _dodgeReadyAt = _nextSodaPourAt = 0;
            _dodgeBufferedUntil = -1;
            _slickExposure = 0; _slickContactAge = 99f; _emoteLimiter.Reset(); _lastHitAt = HitReactionAt.Value;
            _wasOilSlowed = _wasStunned = _wasOilSliding = false;
        }

        // ---------------------------------------------------------------- host tick
        private void TickMechanicsServer(float dt)
        {
            var tuning = MechanicsTuning.Instance;
            _sinceStaminaSpend += dt;
            _stamina = MechanicsRules.RegenerateStamina(_stamina, dt, _sinceStaminaSpend, tuning);
            byte percent = (byte)Mathf.Clamp(Mathf.RoundToInt(_stamina / Mathf.Max(1f, tuning.staminaMax) * 100f), 0, 100);
            if (StaminaPercent.Value != percent) StaminaPercent.Value = percent;

            var phase = MatchStateNetwork.Instance != null ? MatchStateNetwork.Instance.Phase.Value : MatchPhase.WaitingForPlayers;
            if (phase != _lastMechanicsPhase) { var previous = _lastMechanicsPhase; _lastMechanicsPhase = phase; OnMechanicsPhaseChangedServer(previous, phase); }

            // Interruptions come from replicated state, whatever caused them (axe, gadget, oil, hiding, elimination).
            if (!IsAlive.Value || Role.Value == PlayerRole.Spectator) InterruptMechanicsServer(MechanicsInterrupt.Eliminated);
            else if (IsHidden.Value) InterruptMechanicsServer(MechanicsInterrupt.Hidden);
            else
            {
                if (IsOilSliding.Value && !_wasOilSliding) InterruptMechanicsServer(MechanicsInterrupt.OilPull);
                if (IsStunned.Value && !_wasStunned) InterruptMechanicsServer(MechanicsInterrupt.Stun);
                // Every landed hit (damage or one the helmet absorbed) stamps HitReactionAt.
                if (!double.IsNaN(_lastHitAt) && HitReactionAt.Value > _lastHitAt) InterruptMechanicsServer(MechanicsInterrupt.Damage);
                if (IsOilSlowed.Value && !_wasOilSlowed && !IsOilSliding.Value) TryOilStumbleServer();
                if (_wasStunned && !IsStunned.Value && Role.Value == PlayerRole.Hunter) TryReactServer(ReactionKind.Disappointed);
            }
            _wasOilSliding = IsOilSliding.Value; _wasStunned = IsStunned.Value; _wasOilSlowed = IsOilSlowed.Value; _lastHitAt = HitReactionAt.Value;

            _slickContactAge += dt;
            if (_slickContactAge > .4f) _slickExposure = Mathf.Max(0, _slickExposure - dt);

            TickBodyActionServer();
            TickDodgeBufferServer();
            if (phase == MatchPhase.Playing) TickReactionsServer(dt);
        }

        private void TickBodyActionServer()
        {
            var state = BodyAction.Value;
            if (state.kind == BodyActionKind.None) return;
            float elapsed = (float)(PresentationTime - state.started);
            if (state.kind == BodyActionKind.Drink && _drinkPending && state.sequence == _drinkSequence && elapsed >= state.duration * MechanicsRules.DrinkConsumeFraction)
                ConsumeSodaServer();
            if (elapsed < state.duration) return;
            switch (state.kind)
            {
                case BodyActionKind.SeatExit: FinishStandingUpServer(); break;
                case BodyActionKind.DealHelp: case BodyActionKind.DealFree: FinishDealAssistServer(); break;
                case BodyActionKind.PushExit: FinishCartReleaseServer(); break;
                case BodyActionKind.Search:
                    if (state.variant == (byte)SearchKind.Shelf && state.sequence == _searchSequence) CompleteShelfSearchServer();
                    else EndBodyActionServer();
                    break;
                // A guest's client-stepped dodge moves on their commands (TickOwnerDodgeServer); only its clip ends here.
                case BodyActionKind.Dodge when _ownerDodgeActive: EndBodyActionServer(); break;
                case BodyActionKind.Dodge: EndBodyActionServer(); ResetMovementEpochServer(); SendMovementSnapshot(true, true); break;
                case BodyActionKind.OilKnockdown:
                    EndBodyActionServer(); ResetMovementEpochServer(); SendMovementSnapshot(true); break;
                default: EndBodyActionServer(); break;
            }
        }

        // One table for every interruption. Timed actions that reserved something give it back; holds are let go of.
        public void InterruptMechanicsServer(MechanicsInterrupt reason)
        {
            if (!IsServer) return;
            if (BodyActionBusy)
            {
                switch (BodyAction.Value.kind)
                {
                    case BodyActionKind.Emote: case BodyActionKind.Reaction: case BodyActionKind.Search: case BodyActionKind.Drink:
                        CancelBodyActionServer(); break;
                    case BodyActionKind.DealHelp: case BodyActionKind.DealFree:
                        _dealAssistTarget = null; CancelBodyActionServer(); ResetMovementEpochServer(); SendMovementSnapshot(true); break;
                    case BodyActionKind.OilStumble:
                        if (reason != MechanicsInterrupt.Damage) CancelBodyActionServer(); break;
                    case BodyActionKind.Dodge:
                        // Only the axe's sweep passes through a dodge (ResolveMeleeContactServer); other damage lands, and a hit
                        // doesn't cancel the roll either.
                        if (reason != MechanicsInterrupt.Damage && reason != MechanicsInterrupt.Combat) { CancelBodyActionServer(); ResetMovementEpochServer(); SendMovementSnapshot(true, true); }
                        break;
                    case BodyActionKind.OilKnockdown:
                        if (reason == MechanicsInterrupt.Damage) SkipKnockdownToGetUpServer();
                        else if (reason != MechanicsInterrupt.Stun && reason != MechanicsInterrupt.Combat) { CancelBodyActionServer(); ResetMovementEpochServer(); SendMovementSnapshot(true); }
                        break;
                }
            }
            switch (Hold.Value.kind)
            {
                case HoldKind.Seat: ForceStandServer(); break;
                case HoldKind.Carton: DropCartonServer(true); break;
                case HoldKind.Cart: ReleaseCartServer(); break;
            }
            if (reason == MechanicsInterrupt.Eliminated || reason == MechanicsInterrupt.Reset || reason == MechanicsInterrupt.Hidden) ReleaseSearchServer();
        }

        // Called before every attack starts (BeginCharacterActionServer): attacking lets go of whatever the hands hold.
        private void InterruptMechanicsForCombatServer(CharacterAction kind)
        {
            if (kind == CharacterAction.None) return;
            InterruptMechanicsServer(kind == CharacterAction.Eliminate ? MechanicsInterrupt.Eliminated : MechanicsInterrupt.Combat);
        }

        private void OnMechanicsPhaseChangedServer(MatchPhase previous, MatchPhase phase)
        {
            if (phase == MatchPhase.Playing) return;
            InterruptMechanicsServer(MechanicsInterrupt.PhaseEnd);
            if (BodyActionBusy) EndBodyActionServer();
            if (phase == MatchPhase.Results && previous == MatchPhase.Playing) CelebrateServer();
        }

        // Round-end celebration: living winners strike the victory pose, living losers are disappointed.
        private void CelebrateServer()
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || !IsAlive.Value || IsHidden.Value || IsRecoveryProxy.Value) return;
            var reason = match.WinReason.Value;
            // The same winners the results screen and the stats use (ProgressionRules): the clock running out with the
            // gates shut ("the party never ends") is Diddy's win, and his traitor wins and loses with him.
            if (!ProjectHollywood.Progression.ProgressionRules.CountsForProgress(reason)) return;
            if (Role.Value != PlayerRole.Survivor && Role.Value != PlayerRole.Hunter) return;
            PlayerRole side = Role.Value == PlayerRole.Survivor && IsTraitor.Value ? PlayerRole.Hunter : Role.Value;
            bool won = ProjectHollywood.Progression.ProgressionRules.Won(side, reason);
            var emote = won ? EmoteId.Victory : EmoteId.Disappointed;
            BeginBodyActionServer(BodyActionKind.Emote, (byte)emote, MechanicsRules.EmoteSeconds(emote, MechanicsTuning.Instance));
        }

        // ---------------------------------------------------------------- emotes
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestEmoteRpc(EmoteId emote) => PerformEmoteServer(emote);

        public bool PerformEmoteServer(EmoteId emote)
        {
            if (!IsServer || !MechanicsRules.TryGetEmote(emote, out _)) return false;
            var phase = MatchStateNetwork.Instance != null ? MatchStateNetwork.Instance.Phase.Value : MatchPhase.WaitingForPlayers;
            if (!IsSpawned || !IsAlive.Value || IsHidden.Value || IsRecoveryProxy.Value || Role.Value == PlayerRole.Spectator ||
                (phase != MatchPhase.Playing && phase != MatchPhase.Results) || IsStunned.Value) return false;
            var tuning = MechanicsTuning.Instance;
            if (!_emoteLimiter.Allow(PresentationTime, tuning.emoteMinInterval, tuning.emoteBurst, tuning.emoteBurstWindow))
            { MechanicsNoticeServer("EASY ON THE EMOTES"); return false; }
            string blocked = EmoteBlockReason();
            if (blocked != null) { MechanicsNoticeServer(blocked); return false; }
            BeginBodyActionServer(BodyActionKind.Emote, (byte)emote, MechanicsRules.EmoteSeconds(emote, tuning));
            // Pointing Diddy out to the Feds at an open gate: they smoke him (FedsSmokeRules), or the guest hears why not.
            if (emote == EmoteId.Point && MatchStateNetwork.Instance != null)
            {
                string why = MatchStateNetwork.Instance.FedsSignalServer(this);
                if (!string.IsNullOrEmpty(why)) MechanicsNoticeServer(why);
            }
            return true;
        }

        private string EmoteBlockReason()
        {
            if (IsDealt || IsDealAssisting) return "";
            if (IsCarryingGuest) return "YOUR HANDS ARE FULL";
            if (Hold.Value.kind == HoldKind.Seat) return "STAND UP TO EMOTE";
            if (Hold.Value.kind != HoldKind.None) return "YOUR HANDS ARE FULL";
            if (ActionBusy || _vaultTimer > 0 || IsOilSliding.Value || OilRushRemaining.Value > 0 || SwitchActive.Value) return "";
            if (BodyActionBusy && !IsSoftBodyAction) return "";
            if (_serverMoveInput.sqrMagnitude > .04f) return "STAND STILL TO EMOTE";
            if (_cc != null && _cc.enabled && !_cc.isGrounded && _verticalVelocity > 0) return "";
            return null;
        }

        // ---------------------------------------------------------------- reactions
        private bool TryReactServer(ReactionKind kind)
        {
            if (!IsAlive.Value || IsHidden.Value || ActionBusy || Hold.Value.kind != HoldKind.None || (BodyActionBusy && BodyAction.Value.kind != BodyActionKind.Reaction)) return false;
            double now = PresentationTime; var tuning = MechanicsTuning.Instance;
            if (kind == ReactionKind.Fear) { if (now < _nextFearAt) return false; _nextFearAt = now + tuning.fearCooldown; }
            else { if (now < _nextDisappointedAt) return false; _nextDisappointedAt = now + tuning.disappointedCooldown; }
            BeginBodyActionServer(BodyActionKind.Reaction, (byte)kind, MechanicsRules.ReactionSeconds(kind));
            if (kind == ReactionKind.Fear) SayServer(VoiceLine.Scared);
            return true;
        }

        // Guests flinch when the hunter steps into view nearby (after being away a while) or a teammate drops beside them.
        private void TickReactionsServer(float dt)
        {
            if (Role.Value != PlayerRole.Survivor || !IsAlive.Value || IsHidden.Value || IsDealt) return;
            _reactionScanTimer -= dt;
            if (_reactionScanTimer > 0) return;
            float step = .3f + (_reactionScanTimer + dt); _reactionScanTimer = .3f;
            float radius = MechanicsTuning.Instance.fearRadius; bool hunterNear = false, fright = false;
            Vector3 eye = transform.position + Vector3.up * 1.5f;
            for (int i = 0; i < MechanicsActors.Count; i++)
            {
                var other = MechanicsActors[i];
                if (other == null || other == this || !other.IsSpawned) continue;
                Vector3 d = other.transform.position - transform.position; d.y = 0;
                if (other.Role.Value == PlayerRole.Hunter && other.IsAlive.Value && !other.IsCloaked.Value && !other.IsHidden.Value && d.magnitude <= radius &&
                    Vector3.Dot(transform.forward, d.normalized) > -.2f && GameplayPhysics.HasLineOfSight(eye, other.transform.position + Vector3.up * 1.5f, transform, other.transform))
                    hunterNear = true;
                else if (other.Role.Value == PlayerRole.Survivor && other.EliminationVisible && other.ActionElapsed < .6f && d.magnitude <= 12f &&
                    GameplayPhysics.HasLineOfSight(eye, other.transform.position + Vector3.up, transform, other.transform))
                    fright = true;
            }
            if (hunterNear && _hunterAwayFor >= 6f) fright = true;
            _hunterAwayFor = hunterNear ? 0 : _hunterAwayFor + Mathf.Max(.3f, step);
            if (fright) TryReactServer(ReactionKind.Fear);
        }

        // ---------------------------------------------------------------- oil footing
        // A fresh coat of baby oil staggers the guest (presentation only, no lock).
        private void TryOilStumbleServer()
        {
            if (Role.Value != PlayerRole.Survivor || IsKnockedDown || IsDodging || Hold.Value.kind == HoldKind.Seat || (BodyActionBusy && !IsSoftBodyAction)) return;
            BeginBodyActionServer(BodyActionKind.OilStumble, 0, MechanicsTuning.Instance.stumbleSeconds);
            SayServer(VoiceLine.Stumble);
        }

        // Called by the host for every guest standing in a slick. Moving through it for a moment slips them over.
        public void AccumulateSlickServer(float dt)
        {
            if (!IsServer || Role.Value != PlayerRole.Survivor || !IsAlive.Value || IsHidden.Value || !IsOilSlowed.Value) return;
            _slickContactAge = 0;
            if (_serverMoveInput.sqrMagnitude < .2f || IsKnockedDown || IsOilSliding.Value) return;
            _slickExposure += dt;
            if (_slickExposure >= MechanicsTuning.Instance.slickExposureToSlip) TryKnockdownServer(MechanicsRules.SlipKnockdown);
        }

        // A second direct splash on a guest who is already oiled knocks them back off their feet.
        public void NoteDirectSplashServer()
        {
            if (!IsServer || Role.Value != PlayerRole.Survivor || !IsAlive.Value || IsHidden.Value) return;
            if (IsOilSlowed.Value) TryKnockdownServer(MechanicsRules.StumbleKnockdown);
        }

        /// <summary>Host: would a knockdown take right now (TryKnockdownServer's own checks)? AI Diddy doesn't waste a rush otherwise.</summary>
        public bool CanBeFlooredServer => IsServer && PresentationTime >= _knockdownImmuneUntil && !IsKnockedDown && !IsDodging && _vaultTimer <= 0 &&
            !IsOilSliding.Value && IsAlive.Value && !IsHidden.Value && !IsDealt && Role.Value == PlayerRole.Survivor && Hold.Value.kind != HoldKind.Seat;

        public bool TryKnockdownServer(byte variant, string notice = null)
        {
            double now = PresentationTime;
            if (now < _knockdownImmuneUntil || IsKnockedDown || IsDodging || _vaultTimer > 0 || IsOilSliding.Value || !IsAlive.Value || IsHidden.Value || IsDealt ||
                Role.Value != PlayerRole.Survivor || Hold.Value.kind == HoldKind.Seat || IsRecoveryProxy.Value) return false;
            InterruptMechanicsServer(MechanicsInterrupt.Knockdown);
            float seconds = MechanicsRules.KnockdownSeconds(variant);
            _knockdownImmuneUntil = now + seconds + MechanicsTuning.Instance.knockdownImmunity;
            _slickExposure = 0;
            IsCrouching.Value = false;
            // A slip at a run keeps going: the guest slides on along the ground (capsule and body together) and gets up
            // where they stop. A stumble from a splash stays where it is.
            Vector3 running = _cc != null ? _cc.velocity : Vector3.zero; running.y = 0f;
            _launchVelocity = MechanicsRules.IsSlip(variant) ? Vector3.ClampMagnitude(running * MechanicsRules.SlipCarry, MechanicsRules.SlipMaxSpeed) : Vector3.zero;
            BeginBodyActionServer(BodyActionKind.OilKnockdown, variant, seconds);
            ResetMovementEpochServer(); SendMovementSnapshot(true);
            PlaySoundClientRpc(SoundCue.BabyOilSplash, transform.position);
            MechanicsNoticeServer(notice ?? (MechanicsRules.IsSlip(variant) ? "SLIPPED ON THE BABY OIL!" : "KNOCKED FLAT BY THE BABY OIL!"));
            SayServer(VoiceLine.Trip);
            return true;
        }

        /// <summary>Server: the Feds shove Diddy out of their cordon, straight away from its centre to `radius` (or as far as
        /// the ground lets him go).</summary>
        public void FedsPushOutServer(Vector3 centre, float radius)
        {
            if (!IsServer) return;
            Vector3 away = transform.position - centre; away.y = 0f;
            if (away.sqrMagnitude < .01f) away = -transform.forward;
            float distance = Mathf.Max(0f, radius - away.magnitude);
            if (distance > .1f) ShoveServer(away.normalized, distance);
        }

        // ---------------------------------------------------------------- slip traps
        /// <summary>How fast the host's capsule is going across the ground (m/s).</summary>
        public float ServerPlanarSpeed { get { if (_cc == null) return 0f; var v = _cc.velocity; v.y = 0f; return v.magnitude; } }

        /// <summary>Server: a guest ran through one of Diddy's slip traps (MatchStateNetwork.OilTraps). They go flying, stay
        /// down twice as long as a puddle slip (MechanicsRules.TrapSlipKnockdown) and carry oil away; false when they can't be
        /// knocked down right now (the trap is not used up).</summary>
        public bool SlipOnTrapServer()
        {
            if (!TryKnockdownServer(MechanicsRules.TrapSlipKnockdown, "SLIPPED ON DIDDY'S BABY OIL TRAP!")) return false;
            ApplyOilSlowServer(OilTrapRules.CoatSeconds);
            // His trap, wherever he is: he gloats (heard only near him).
            VoiceCulpritServer(ulong.MaxValue, anywhere: true)?.SayServer(VoiceLine.TrapSprung);
            return true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void RequestPourOilTrapRpc(Vector3 aim)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null) return;
            match.PlaceOilTrapServer(this, aim, out string notice);
            if (!string.IsNullOrEmpty(notice) && !IsBot.Value) ItemNoticeRpc(new FixedString128Bytes(notice));
        }

        // The bottle button: a tap throws the bottle (on release), holding it pours a slip trap.
        private float _bottleDownAt = -1f; private bool _bottlePoured;
        private void HandleHunterBottleInput(GameplayInput input)
        {
            // The touch TRAP button pours one just in front of his feet (the server clamps it to reach and the floor).
            if (input.oilTrap) RequestPourOilTrapRpc(transform.position + transform.forward * 1.5f);
            if (input.oilBottle) { _bottleDownAt = Time.unscaledTime; _bottlePoured = false; }
            if (_bottleDownAt < 0f) return;
            if (input.oilBottleHeld && !_bottlePoured && Time.unscaledTime - _bottleDownAt >= OilTrapRules.HoldToPour)
            {
                _bottlePoured = true;
                RequestPourOilTrapRpc(CrosshairAimPoint());
            }
            if (!input.oilBottleHeld)
            {
                if (!_bottlePoured) RequestThrowBabyOilAtServerRpc(CrosshairAimPoint());
                _bottleDownAt = -1f;
            }
        }

        // ---------------------------------------------------------------- launch
        private Vector3 _launchVelocity;

        /// <summary>A launched guest is out of reach of the axe until they land (see MechanicsRules.LaunchProtected).</summary>
        public bool IsLaunchProtected => PresentationTime < _launchShieldUntil;
        private double _launchShieldUntil = -1;

        /// <summary>Server: a hit they survived but couldn't be thrown by still keeps the axe off them a moment (MechanicsRules.HitShieldSeconds).</summary>
        private void ShieldFromAxeServer() => _launchShieldUntil = System.Math.Max(_launchShieldUntil, PresentationTime + MechanicsRules.HitShieldSeconds);

        /// <summary>
        /// Server: throw a guest. They fly away along `away` on an arc (the capsule really moves, so everyone agrees where
        /// they land), slide to a stop on the ground, and get up; the body is a physics ragdoll on every screen (BodyRagdoll).
        /// Refused for anyone who can't be thrown right now (already down, vaulting, hiding, in the deal...). Unlike the oil,
        /// a hit ignores the knockdown immunity: that stops oil stun-locks, and a guest who slipped a moment ago still flies.
        /// A dodge the axe still caught is cut short and they fly all the same (a failed dodge must not be worse than none).
        /// </summary>
        public bool LaunchServer(Vector3 away, float speed = MechanicsRules.LaunchSpeed, float up = MechanicsRules.LaunchUp, string notice = null)
        {
            double now = PresentationTime;
            away.y = 0f;
            if (away.sqrMagnitude < .01f) away = -transform.forward;
            if (IsKnockedDown || _vaultTimer > 0 || IsOilSliding.Value || !IsAlive.Value || IsHidden.Value || IsDealt ||
                Role.Value != PlayerRole.Survivor || Hold.Value.kind == HoldKind.Seat || IsRecoveryProxy.Value || !IsServer) return false;
            InterruptMechanicsServer(MechanicsInterrupt.Knockdown);
            float seconds = MechanicsRules.KnockdownSeconds(MechanicsRules.LaunchKnockdown);
            _knockdownImmuneUntil = now + seconds + MechanicsTuning.Instance.knockdownImmunity;
            _slickExposure = 0;
            IsCrouching.Value = false;
            _launchVelocity = away.normalized * speed + Vector3.up * up;
            _launchShieldUntil = now + MechanicsRules.LaunchShieldSeconds;
            BeginBodyActionServer(BodyActionKind.OilKnockdown, MechanicsRules.LaunchKnockdown, seconds);
            _lastHitAt = HitReactionAt.Value;   // the blow that threw them is spent: it must not cut the throw short (a hit while down skips to the get-up)
            ResetMovementEpochServer(); SendMovementSnapshot(true);
            if (!string.IsNullOrEmpty(notice)) MechanicsNoticeServer(notice);
            LaunchFeelRpc(transform.position);
            // After an axe hit this loses to the Hurt line already playing; a rush or a slap gets the scream.
            SayServer(VoiceLine.Thrown);
            return true;
        }

        /// <summary>The over-the-top part of a throw on every screen: a whoop under a big thump, and in a solo match a beat of
        /// slow motion (the match clock slows with it).</summary>
        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void LaunchFeelRpc(Vector3 at)
        {
            var audio = AudioManager.Instance;
            if (audio != null) { audio.Play3D(SoundCue.Launch, at, 40f, 1.4f); audio.Play3D(SoundCue.MeleeHit, at, 40f, 1.3f); }
            SoloMatch.SlowMotion(.3f, .55f);
        }

        // One physics step of a launched guest: the capsule follows the arc, then slides on the ground (the oil, the sidewalk
        // and the grass alike) until the throw is over.
        private void MoveLaunchServer(float dt)
        {
            if (!_cc.enabled) _cc.enabled = true;
            bool grounded = _cc.isGrounded && _launchVelocity.y <= .01f;
            if (grounded)
            {
                _launchVelocity.y = -2f;
                float keep = Mathf.Exp(-MechanicsRules.LaunchFriction * dt);
                _launchVelocity.x *= keep; _launchVelocity.z *= keep;
            }
            else _launchVelocity.y += Config.GameConfig.Instance.gravity * dt;
            var before = transform.position;
            _cc.Move(_launchVelocity * dt);
            // A wall stops the throw dead (the body slams into it on the ragdoll's side).
            var moved = transform.position - before; moved.y = 0f;
            if (dt > 1e-5f && moved.magnitude / dt < new Vector2(_launchVelocity.x, _launchVelocity.z).magnitude * .35f) { _launchVelocity.x *= .3f; _launchVelocity.z *= .3f; }
            SyncedPosition.Value = transform.position; SyncedYaw.Value = transform.eulerAngles.y;
        }

        // Taking a hit while down skips straight to the get-up, so a knockdown never becomes a free stun-lock.
        private void SkipKnockdownToGetUpServer()
        {
            var state = BodyAction.Value;
            float fall = MechanicsRules.KnockdownFall(state.variant), down = MechanicsRules.KnockdownDown(state.variant);
            if (BodyActionElapsed >= fall + down) return;
            BodyAction.Value = new BodyActionState { kind = state.kind, variant = state.variant, sequence = state.sequence + 1,
                started = PresentationTime - fall - down, duration = state.duration };
        }

        // ---------------------------------------------------------------- movement hook (host, every physics step)
        // Returns true when a mechanic owns the capsule this step (dodge, knockdown, seat, cart, shelf search).
        private bool TickMechanicsMovementServer(float dt)
        {
            if (_ownerDodgeActive) { if (TickOwnerDodgeServer(dt)) return true; }
            else if (IsDodging && TickDodgeServer(dt)) return true;
            if (IsKnockedDown)
            {
                // Thrown or slipping: the capsule carries on (an arc, then a slide) until the get-up starts.
                byte variant = BodyAction.Value.variant;
                if (BodyActionElapsed < MechanicsRules.KnockdownFall(variant) + MechanicsRules.KnockdownDown(variant)) MoveLaunchServer(dt);
                else SimulateOnFoot(Vector2.zero, transform.eulerAngles.y, false, false, ref _verticalVelocity, dt, true);
                IsSprinting.Value = false; _serverJumpRequested = false;
                SyncedPosition.Value = transform.position; SyncedYaw.Value = transform.eulerAngles.y;
                return true;
            }
            if (Hold.Value.kind == HoldKind.Seat) { TickSeatServer(dt); return true; }
            if (Hold.Value.kind == HoldKind.Cart) { TickCartServer(dt); return true; }
            bool moving = _serverMoveInput.sqrMagnitude > .04f || _serverJumpRequested;
            if (IsBodyAction(BodyActionKind.Search) && BodyAction.Value.variant == (byte)SearchKind.Shelf)
            {
                if (!moving)
                {
                    SimulateOnFoot(Vector2.zero, _searchYaw, false, false, ref _verticalVelocity, dt, true);
                    SyncedPosition.Value = transform.position; SyncedYaw.Value = _searchYaw;
                    return true;
                }
                CancelBodyActionServer(); ResetMovementEpochServer(); SendMovementSnapshot(true);
            }
            // Kneeling to help or tearing up a contract: stand still for it; moving off gives up.
            if (IsDealAssisting)
            {
                if (!moving)
                {
                    SimulateOnFoot(Vector2.zero, transform.eulerAngles.y, false, false, ref _verticalVelocity, dt, true);
                    SyncedPosition.Value = transform.position; SyncedYaw.Value = transform.eulerAngles.y;
                    return true;
                }
                CancelDealAssistServer();
            }
            // Moving cancels an emote: they never grant movement and never root anyone in place.
            if (moving && IsBodyAction(BodyActionKind.Emote)) EndBodyActionServer();
            return false;
        }

        // ---------------------------------------------------------------- interaction routing (host)
        // F while seated stands up, while pushing lets go, while carrying puts the carton down (or restocks a shelf,
        // or still opens a door). Returns true when it consumed the press.
        private bool TryMechanicsInteractServer()
        {
            if (BodyActionLocksInteraction) return true;
            switch (Hold.Value.kind)
            {
                case HoldKind.Seat: TryStandServer(); return true;
                case HoldKind.Cart: TryReleaseCartServer(); return true;
                case HoldKind.Carton:
                    var best = FindBestInteractable(out _);
                    if (best is ShelfSearchSpot shelf) { shelf.InteractServer(this); return true; }
                    if (best is DoorInteractable || best is BuiltInClosetDoor) return false;
                    DropCartonServer(false); return true;
            }
            if (IsBodyAction(BodyActionKind.Search) && BodyAction.Value.variant == (byte)SearchKind.Shelf) { CancelBodyActionServer(); return true; }
            return false;
        }

        // ---------------------------------------------------------------- owner input and prompts
        private bool _emoteWheelOpen, _mechanicsSwallowsClick, _mechanicsSwallowsDigits;
        private Vector2 _emoteCursor;
        private int _emoteChoice = -1;
        public bool EmoteWheelOpen => _emoteWheelOpen;
        public int EmoteWheelChoice => _emoteChoice;

        // Runs before the shared input is used: the emote wheel borrows the look input, clicks and number keys while open.
        private void PreprocessMechanicsInput(ref GameplayInput input)
        {
            _mechanicsSwallowsClick = _mechanicsSwallowsDigits = false;
            bool canEmote = IsAlive.Value && Role.Value != PlayerRole.Spectator && !IsHidden.Value;
            if (!canEmote) TouchControls.LatchEmote(false);
            bool held = canEmote && input.emote;
            if (held && !_emoteWheelOpen) { _emoteWheelOpen = true; _emoteCursor = Vector2.zero; _emoteChoice = -1; TouchControls.ConsumeWheelDrag(); }
            if (!_emoteWheelOpen) return;
            var mouse = Mouse.current; var pad = Gamepad.current; var kb = Keyboard.current;
            if (mouse != null) _emoteCursor += mouse.delta.ReadValue() * .012f;
            // Touch: the finger sliding off the held EMOTE button (TouchWheelButton).
            _emoteCursor += TouchControls.ConsumeWheelDrag();
            if (pad != null) { var stick = pad.rightStick.ReadValue(); if (stick.sqrMagnitude > .25f) _emoteCursor = stick; }
            _emoteCursor = Vector2.ClampMagnitude(_emoteCursor, 1.2f);
            if (_emoteCursor.magnitude > .35f) _emoteChoice = WheelSlot(_emoteCursor, MechanicsRules.Emotes.Length);
            bool confirm = mouse != null && mouse.leftButton.wasPressedThisFrame;
            if (kb != null)
                for (int i = 0; i < MechanicsRules.Emotes.Length && i < 9; i++)
                    if (kb[Key.Digit1 + i].wasPressedThisFrame) { _emoteChoice = i; confirm = true; }
            // Touch: a tap on the wheel while it is latched open picks by direction; the middle closes it.
            if (TouchControls.ConsumeWheelTap(out var tap))
            {
                _emoteChoice = tap.magnitude < Mathf.Max(1, Screen.height) * .08f ? -1 : WheelSlot(tap, MechanicsRules.Emotes.Length);
                confirm = true;
            }
            input.look = Vector2.zero; input.attack = input.padSwing = input.padFire = false;
            _mechanicsSwallowsClick = _mechanicsSwallowsDigits = true;
            if (!held || confirm || !canEmote)
            {
                _emoteWheelOpen = false;
                TouchControls.LatchEmote(false);
                if (canEmote && _emoteChoice >= 0) RequestEmoteRpc(MechanicsRules.Emotes[_emoteChoice].id);
                _emoteChoice = -1;
            }
        }

        public static int WheelSlot(Vector2 cursor, int count)
        {
            float angle = Mathf.Atan2(cursor.x, cursor.y) * Mathf.Rad2Deg;
            if (angle < 0) angle += 360f;
            return Mathf.RoundToInt(angle / (360f / count)) % count;
        }

        private void SendMechanicsInput(GameplayInput input)
        {
            var tuning = MechanicsTuning.Instance;
            // From the stick and the camera (EvadeRules): on a client it starts here at once and the host follows (PressDodge).
            if (input.dodge && MechanicsRules.CanRoleDodge(Role.Value, tuning)) PressDodge(input.move, _localCameraYaw);
            if (input.drink && Role.Value == PlayerRole.Survivor) RequestDrinkRpc();
        }

        // Prompt line while a mechanic owns the hands or the body.
        private bool TryMechanicsPrompt(out string prompt)
        {
            prompt = null;
            if (IsKnockedDown) { prompt = "SLIPPED ON BABY OIL — getting up…"; return true; }
            if (IsBodyAction(BodyActionKind.SeatEnter) || IsBodyAction(BodyActionKind.SeatExit) || IsBodyAction(BodyActionKind.PushEnter) || IsBodyAction(BodyActionKind.PushExit))
            { prompt = string.Empty; return true; }
            string f = GameControls.InteractLabel, drink = GameControls.DrinkLabel;
            switch (Hold.Value.kind)
            {
                case HoldKind.Seat:
                    prompt = SodaCount.Value > 0 ? $"[{f}] Stand up   [{drink}] Sip your soda" : $"[{f}] Stand up";
                    return true;
                case HoldKind.Cart: prompt = $"[{f}] Let go of the cart"; return true;
                case HoldKind.Carton:
                    var best = FindBestInteractable(out _);
                    if (best is ShelfSearchSpot || best is DoorInteractable || best is BuiltInClosetDoor) return false;
                    prompt = $"[{f}] Put the carton down"; return true;
            }
            if (IsBodyAction(BodyActionKind.Search) && BodyAction.Value.variant == (byte)SearchKind.Shelf) { prompt = "Searching… (move to stop)"; return true; }
            return false;
        }
    }
}
