using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// Server brain for a survivor bot. It knows Diddy only the way a player would: by seeing him, hearing his footsteps
    /// and shout, or a fellow guest screaming where he is. Chased, it runs routes he cannot cut off (preferring vault panels
    /// he cannot follow and open ground over dead ends); warned, it hides where he won't hear the door and stays put until
    /// he has gone; calm, it works the receipts away from where he was last seen and away from the other guests.
    /// It swings only a bat or spatula, and side-steps a swing it can't outrun.
    /// </summary>
    [RequireComponent(typeof(NetworkPlayerCharacter), typeof(BotPathFollower))]
    public sealed partial class SurvivorTactics : MonoBehaviour
    {
        // What every guest has screamed about lately: the last place anyone saw Diddy.
        private static Vector3 _calloutAt;
        private static float _calloutTime = -100;
        private const float CalloutRange = 40f;

        /// <summary>A guest's danger ping counts as a scream: bot guests near it take it as the latest sighting.</summary>
        public static void HearCallout(Vector3 at) { _calloutAt = at; _calloutTime = Time.time; }

        // Bot guests ping Diddy for the players when they first see him after a while; one bot speaks for the group.
        private const float BotPingQuiet = 8f, BotPingShared = 5f;
        private static float _botPingedAt = -100f;

        private NetworkPlayerCharacter _actor, _hunter, _visible;
        private BotPathFollower _route;
        private Vector3 _threat, _lastHunterSample, _destination;
        private float _seenAt = -100, _heardAt = -100, _shoutAt = -100, _decisionAt, _senseAt, _hiddenAt, _quietWanted, _lastShoutCooldown, _sampleAt;
        private HidingSpotInteractable _hiding;
        private WorldItemPickup _pickup;
        private VaultObstacle _vault;
        // A back window being run for (MatchStateNetwork.EscapeWindows), -1 for none, and when to brace doors on the way.
        private int _window = -1;
        private bool _windowInside;
        private float _windowSince;
        private float _windowRetryAfter, _braceCheckAt;
        /// <summary>Back-window dives and door braces this bot has made (tests and the benchmark).</summary>
        public int WindowDives { get; private set; }
        public int DoorsBraced { get; private set; }
        /// <summary>Tests: write each escape decision's window reasoning to LastEscapeTrace.</summary>
        public static bool TraceEscapes;
        public string LastEscapeTrace { get; private set; } = "";
        private readonly System.Text.StringBuilder _trace = new System.Text.StringBuilder();
        private void Trace(string line) { if (TraceEscapes) _trace.Append(line).Append("; "); }
        private float _vaultRetryAfter, _drinkCheckAt, _dodgeAt;
        // How scared they were a frame ago (a step up means think again now), and when an idle bot, or one whose route he
        // may have cut, next gets to re-plan.
        private SurvivorThreat _threatBefore;
        private float _idleDecideAt, _cutOffLookAt;
        // One read per swing of his: either this guest saw it coming (BotTuning.guestDodgeSkill) or not, and how long they
        // take to react (a dodge started after his blow lands is too late: EvadeRules lets the read ones through).
        private bool _swingSeen, _readThisSwing;
        private float _swingReaction;
        // Holding back from a gate he is holding (_lurkExit): point him out to the Feds and go when they smoke him.
        private bool _lurking, _dashing;
        // Inside his switch's field with it on (YNArsenalRules): breaking his line of sight beats any other way out.
        private bool _underSwitch;
        private Vector3 _lurkExit;
        private float _pointAt;
        // He counts as holding our way out within LurkRadius of it; we wait LurkDistance back from it, out of his reach
        // but in sight of the gate (FedsSmokeRules.SignalRange).
        private const float LurkRadius = 18f, LurkDistance = 28f;
        private NavMeshPath _path, _onward;
        // The map detour (MapLandmarks.Map.detours) this bot is heading through, -1 for none.
        private int _detour = -1;
        /// <summary>Times this bot set out to go round Diddy through a map detour (the benchmark).</summary>
        public int Detours { get; private set; }

        public SurvivorThreat Threat { get; private set; }
        public SurvivorPlan Plan { get; private set; }
        public Vector3 KnownHunterPosition => _threat;

        private void Awake() { _actor = GetComponent<NetworkPlayerCharacter>(); _route = GetComponent<BotPathFollower>(); _path = new NavMeshPath(); _onward = new NavMeshPath(); }

        private float SinceSeen => Time.time - _seenAt;

        // He can't stop us right now: tased, or the Feds' smoke between him and us (or around him).
        private bool HunterBlinded(MatchStateNetwork match) =>
            _hunter.IsStunned.Value || match.InFedsSmoke(_hunter.transform.position) ||
            match.SmokeBlocks(_hunter.transform.position + Vector3.up * 1.35f, transform.position + Vector3.up);
        private float SinceKnown => Time.time - Mathf.Max(_seenAt, Mathf.Max(_heardAt, _feltAt));
        private bool Known(float seconds) => SinceKnown < seconds;

        // Standing in or about to step into a slip trap this bot has made out. Whether a bot ever makes out a given trap is
        // fixed per bot and trap (a sharper bot spots more of them: Normal about half), so a missed one stays missed.
        private bool OnSpottedTrap(MatchStateNetwork match)
        {
            if (match == null || match.OilTraps == null || match.OilTraps.Count == 0) return false;
            float reach = OilTrapRules.Radius + 1.4f, sharp = SoloMatch.Tuning.guestDodgeSkill;
            for (int i = 0; i < match.OilTraps.Count; i++)
            {
                var trap = match.OilTraps[i];
                Vector3 d = trap.position - transform.position;
                if (Mathf.Abs(d.y) >= OilTrapRules.MaxStep || new Vector2(d.x, d.z).magnitude > reach) continue;
                uint seed = (uint)(trap.placedAt * 1000.0) * 2654435761u ^ (uint)_actor.NetworkObjectId * 40503u;
                if ((seed % 1000u) / 1000f < sharp) return true;
            }
            return false;
        }
        private float ThreatDistance => SurvivorTacticsRules.Flat(transform.position, _threat);

        private void Update()
        {
            if (!_actor.IsSpawned || !_actor.IsServer || !_actor.IsBot.Value || _actor.Role.Value != PlayerRole.Survivor) return;
            if (SoloMatch.Paused) return;
            var tuning = SoloMatch.Tuning;
            if (_actor.IsDealt && _actor.IsAlive.Value) { _wasFloored = false; if (Time.time >= _senseAt) { _senseAt = Time.time + .2f; Sense(tuning); } DealtTick(); return; }
            if (!_actor.CanActServer) { _wasFloored = false; _route.Stop(); return; }
            if (Time.time >= _senseAt) { _senseAt = Time.time + .2f; Sense(tuning); }
            // On the floor (thrown, or flat in the oil): nothing to decide until they are up, and then, with him standing
            // over them, a roll clear.
            if (RiseTick()) { _route.Stop(); return; }
            // Up on something the navmesh doesn't cover, or on a part of it nothing leads off: back onto the map first.
            if (FootingTick()) return;
            if (_actor.IsTraitor.Value) { if (_actor.IsHidden.Value) _actor.PerformInteractServer(); else TraitorTick(); return; }
            Threat = SurvivorTacticsRules.Classify(SinceSeen, Time.time - _heardAt, Known(SurvivorTacticsRules.AlertMemory) ? ThreatDistance : float.PositiveInfinity, Time.time - _feltAt);
            // Carrying someone, his hands are full: he can't swing, so he's no reason to run. He is a reason to fight.
            if (_hunter && _hunter.IsCarryingGuest && Threat == SurvivorThreat.Chased) Threat = SurvivorThreat.Alert;
            // Things just got worse (calm to wary, wary to hunted): whatever they were walking to was picked for a quieter
            // moment, so think again now. A calm plan used to stand for up to 3.5 s more, and that was how a guest walked
            // its route straight up to a Diddy it could see.
            if (Threat > _threatBefore) _decisionAt = 0f;
            _threatBefore = Threat;
            bool chased = Threat == SurvivorThreat.Chased;

            if (_actor.IsHidden.Value) { HiddenTick(); return; }
            if (_actor.IsDealAssisting)
            {
                // Kneeling over a teammate or ripping up their contract: keep at it unless he is on top of us.
                if (_visible && ThreatDistance < 6f && !_visible.IsCarryingGuest) { _actor.PerformInteractServer(); _decisionAt = 0; }
                else { _route.Stop(); Plan = SurvivorPlan.Rescue; return; }
            }
            var dealMatch = MatchStateNetwork.Instance;
            if (dealMatch != null && dealMatch.DealActive && !chased && (InterfereTick() || RescueTick(dealMatch))) return;
            if (!chased && _actor.Health.Value <= 75 && _actor.MedkitCount.Value > 0) _actor.PerformHealServer();
            // Only stop to aim a gadget that will actually go off: a shook guest, or one out of charges, keeps running.
            if (_visible && !_visible.IsStunned.Value && !_visible.GadgetStunImmune && _actor.GadgetReadyServer &&
                !_actor.ActionBusy && AimGadget()) return;
            if (chased && _visible && !_actor.ActionBusy && AimRay()) return;
            // He's on top of a teammate and not coming for us: a ray, or a bat in his back, can still save them.
            if (_visible && !_actor.ActionBusy && TeamSaveTick()) return;
            // He's right behind and coming at us: tip the fryer oil out in his path.
            if (chased && _visible && !_actor.ActionBusy && _actor.GreaseCharges.Value > 0 && ThreatDistance > 2.2f && ThreatDistance < 8f)
            {
                Vector3 toHim = _visible.transform.position - transform.position; toHim.y = 0;
                Vector3 toUs = -toHim;
                if (toHim.sqrMagnitude > .01f && Vector3.Dot(transform.forward, toHim.normalized) < -.3f && Vector3.Dot(_visible.transform.forward, toUs.normalized) > .6f)
                    _actor.PerformCookingOilServer();
            }
            // Chased past a cooler: drink now (energy drinks are never picked up by walking over them).
            if (chased && Time.time >= _drinkCheckAt)
            {
                _drinkCheckAt = Time.time + .5f;
                foreach (var drink in FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None))
                    if (drink.itemType == PickupItemType.EnergyDrink && drink.CanInteract(_actor)) { drink.InteractServer(_actor); break; }
            }
            if (CloseQuarters()) return;
            if (_actor.ActionBusy || _actor.IsVaulting) { _route.Stop(); return; }
            // Committed to a back window: nothing else (an objective, cover, a decoy) takes the turn until we're through.
            if (_window >= 0 && MatchStateNetwork.Instance != null && WindowTick(MatchStateNetwork.Instance)) return;
            // He's close but hasn't spotted us: tucked into cover, keep still and let him pass; otherwise a decoy burner
            // thrown off to the side pulls him away (StealthRules).
            if (Threat == SurvivorThreat.Alert && Known(4f) && SinceSeen > 3f && _actor.CarriedReceipt.Value < 0 && _actor.UploadProgress.Value <= 0f)
            {
                if (_actor.InCover.Value && ThreatDistance < 14f) { _actor.SetCrouchServer(true); _route.Stop(); Plan = SurvivorPlan.Cover; return; }
                if (_actor.Decoys.Value > 0 && ThreatDistance < 22f && Time.time >= _decoyTryAt)
                {
                    _decoyTryAt = Time.time + 4f;
                    Vector3 toHim = _threat - transform.position; toHim.y = 0;
                    if (toHim.sqrMagnitude > .01f)
                    {
                        Vector3 side = Quaternion.Euler(0f, Random.value < .5f ? 70f : -70f, 0f) * toHim.normalized;
                        if (_actor.ThrowDecoyServer(transform.position + side * 15f)) { _route.Stop(); return; }
                    }
                }
            }
            // Sneak while he is near but hasn't spotted us: crouched steps carry 3.5 m instead of 14 m.
            // A slip trap they've made out (the sheen shows up close; sharper bots see it sooner): tiptoe through it crouched,
            // unless Diddy is right behind them, when they risk it.
            bool tiptoe = OnSpottedTrap(MatchStateNetwork.Instance) && !(Threat == SurvivorThreat.Chased && ThreatDistance < 9f);
            // The heartbeat pounding with no idea where he is: creep, as a player would, until it fades or places him.
            bool creep = !chased && BeatFelt && _beatNow < BotKitRules.UploadHoldOff && SinceKnown > 3f && _actor.CarriedReceipt.Value < 0;
            _actor.SetCrouchServer(tiptoe || creep || (Threat == SurvivorThreat.Alert && SinceSeen > 3f && Known(6f) && ThreatDistance > 6f && ThreatDistance < 15f &&
                _actor.CarriedReceipt.Value < 0));

            var match = MatchStateNetwork.Instance;
            if (match != null)
                for (int i = 0; i < match.Gadgets.Count; i++)
                    if (match.CanGrabGadget(_actor, i)) { match.GrabGadgetServer(_actor, i); _decisionAt = 0; break; }
            if (match != null && SweepHideTick(match)) return;
            if (GeneratorTick()) return;
            if (match != null && match.ReceiptMode.Value && ObjectiveTick(match)) return;
            if (_vault && _vault.CanInteract(_actor) && (_route.Reached || Vector3.Distance(transform.position, _destination) < .8f))
            {
                _vault.InteractServer(_actor);
                _vault = null; _vaultRetryAfter = Time.time + 2;
                if (_actor.IsVaulting) { _route.Clear(); _decisionAt = Time.time + .4f; return; }
            }
            // The Feds just tased or smoked him at the open gate: go now, whatever we were doing (the window is short).
            if (match != null && match.Raid.Value == RaidStage.GateOpen && _hunter && HunterBlinded(match) &&
                match.TryGetSurvivorGoal(_actor, out var exit, out _, out _) && SurvivorTacticsRules.Flat(transform.position, exit) < 35f)
            {
                if (!_dashing) { _route.SetDestination(exit, true); _dashing = true; Plan = SurvivorPlan.Objective; _actor.SetCrouchServer(false); }
                _route.Tick(false);
                return;
            }
            if (_dashing) { _dashing = false; _decisionAt = 0; }
            // Waiting out of his reach by the open gate: the moment the Feds tase or smoke him (or he leaves), run for it.
            if (_lurking && _hunter && match != null && (HunterBlinded(match) || SurvivorTacticsRules.Flat(_hunter.transform.position, _lurkExit) > LurkRadius + 2f))
                _decisionAt = 0;
            // Still holding it: point him out to the Feds (they smoke him, FedsSmokeRules), then the dash above takes over.
            if (_lurking && _hunter && match != null && Time.time >= _pointAt && Known(8f) && match.FedsSmokeCooldownLeft <= 0f && !_actor.BodyActionBusy &&
                SurvivorTacticsRules.Flat(transform.position, _lurkExit) <= FedsSmokeRules.SignalRange &&
                SurvivorTacticsRules.Flat(_threat, _lurkExit) <= FedsSmokeRules.ThrowRange)
            {
                _pointAt = Time.time + 6f;
                _route.Clear();
                Vector3 look = _threat - transform.position; look.y = 0;
                _actor.SetBotInputServer(Vector2.zero, look.sqrMagnitude > .01f ? Quaternion.LookRotation(look).eulerAngles.y : transform.eulerAngles.y, false);
                _actor.PerformEmoteServer(EmoteId.Point);
                return;
            }
            if (StepOffTick()) return;
            // His switch is on and we're inside its field: get out of his sight before the burst goes (EscapeScore), now.
            bool underSwitch = chased && _visible != null && _visible.SwitchActive.Value && ThreatDistance < YNArsenalRules.SwitchRadius + 2f;
            if (underSwitch && !_underSwitch) _decisionAt = 0f;
            _underSwitch = underSwitch;
            // With nothing left to walk to they think again at once, but not every frame: a bot with nowhere to go (off the
            // ground a moment, or cornered, who thinks at the chase's own pace) weighed two dozen routes a frame until
            // something turned up. Nor is the route checked against him more often than a person could change their mind.
            bool idle = (!_route.HasRoute || _route.Reached) && Time.time >= _idleDecideAt && !(chased && Cornered);
            // Strolling about with nothing better to do: pick the next place a couple of strides before this one, so the walk
            // runs on instead of stopping at every spot (a stop, a turn and off again every few seconds looked like a glitch).
            if (!idle && !chased && Plan == SurvivorPlan.Wander && _route.HasRoute && !_route.Reached && _route.RemainingDistance < WanderRunOn &&
                Time.time >= _idleDecideAt) idle = true;
            if (!WindowCommitted() && (Time.time >= _decisionAt || idle || (chased && Time.time >= _cutOffLookAt && RouteCutOff())))
            {
                _decisionAt = Time.time + (chased ? .6f : Threat == SurvivorThreat.Alert ? 1.5f : 3.5f) * tuning.guestDecisionScale;
                _idleDecideAt = _cutOffLookAt = Time.time + .25f;
                if (chased) DecideEscape(); else Decide();
            }
            // Nowhere to run: back to the wall, facing him, and a roll past him when he closes in.
            if (chased && CorneredTick()) return;
            // Running past a closet while he can't see us: duck in, planned or not.
            if (chased && !_hiding && !_visible && SinceSeen > 1f && ThreatDistance >= SurvivorTacticsRules.GambleHideDistance)
                foreach (var spot in Spots)
                    if (spot && !spot.IsOccupied.Value && spot.CanInteract(_actor) &&
                        SurvivorTacticsRules.SafeToHide(ThreatDistance, true, false, _actor.CarriedReceipt.Value >= 0, SinceSeen))
                    { _hiding = spot; break; }
            if (_hiding && _hiding.CanInteract(_actor) && !_hiding.IsOccupied.Value &&
                SurvivorTacticsRules.SafeToHide(ThreatDistance, Known(8f), _visible != null, _actor.CarriedReceipt.Value >= 0, SinceSeen))
            {
                _hiding.InteractServer(_actor);
                if (_actor.IsHidden.Value) { _hiddenAt = Time.time; _quietWanted = Random.Range(6f, 12f); Plan = SurvivorPlan.Hidden; return; }
            }
            if (!chased && _pickup && _pickup.IsAvailable.Value && _pickup.CanInteract(_actor)) _pickup.InteractServer(_actor);
            // At the closet and it won't open from where the route ended: a step right up to it before giving it up.
            if (HideStallTick()) return;
            _route.Tick(false);
            WatchProgress(_route.HasRoute && !_route.Reached && !_actor.ActionBusy && !_actor.IsVaulting && _actor.FrozenRemaining.Value <= 0f);
        }

        // ------------------------------------------------------------------ senses

        private void Sense(BotTuning tuning)
        {
            _visible = null;
            if (!_hunter || !_hunter.IsSpawned || _hunter.Role.Value != PlayerRole.Hunter)
            {
                _hunter = null;
                foreach (var candidate in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                    if (candidate.IsSpawned && candidate.Role.Value == PlayerRole.Hunter) { _hunter = candidate; _lastHunterSample = candidate.transform.position; break; }
            }
            if (_hunter && _hunter.IsAlive.Value)
            {
                Vector3 position = _hunter.transform.position;
                float distance = Vector3.Distance(transform.position, position);
                float moved = SurvivorTacticsRules.Flat(position, _lastHunterSample) / Mathf.Max(.05f, Time.time - _sampleAt);
                _lastHunterSample = position; _sampleAt = Time.time;
                bool sight = GameplayPhysics.HasLineOfSight(transform.position + Vector3.up, position + Vector3.up, transform, _hunter.transform);
                float hearing = tuning.guestAwareness / 18f;
                bool harmless = _hunter.IsStunned.Value && distance > 3f;
                if (harmless) { /* a stunned Diddy who isn't on top of us is a window, not a threat */ }
                else if (!_hunter.IsCloaked.Value && sight && distance < tuning.guestAwareness && !_actor.IsHidden.Value)
                {
                    if (Time.time - _seenAt > BotPingQuiet && (Time.time - _botPingedAt > BotPingShared || Time.time < _botPingedAt) &&
                        _actor.TeamPingServer(TeamPing.Danger, TeamPingSubject.Diddy, position + Vector3.up * 1.1f))
                        _botPingedAt = Time.time;
                    // He has just come into view: wherever they were going, that changes it. Think again now.
                    if (Time.time - _seenAt > 1f) _decisionAt = 0f;
                    _visible = _hunter; _threat = position; _seenAt = Time.time;
                    _calloutAt = position; _calloutTime = Time.time;
                }
                else if (sight && distance < 4f)
                { _threat = position; _seenAt = Time.time; }   // a cloak hides him, not someone brushing past
                else if (!_hunter.IsSwimming && moved > 1f && distance < SurvivorTacticsRules.HunterAudibleRange(_hunter.IsSprinting.Value, _hunter.IsCloaked.Value, sight, hearing))
                { _threat = HunterSearchMemory.PerceivedPosition(position, transform.position, Random.value, Random.value); _heardAt = Time.time; }
                // His catchphrase carries across the block; it also tells us it is cooling down.
                float cooldown = _hunter.ShoutCooldown.Value;
                if (cooldown > _lastShoutCooldown + 1f && distance < 35f) { _shoutAt = Time.time; _threat = position; _heardAt = Time.time; }
                _lastShoutCooldown = cooldown;
                ReadBeat(distance, sight, tuning);
            }
            else _beatNow = -1f;
            // Someone else screamed: take their sighting if it is newer than what we know and near enough to matter.
            if (_calloutTime > Mathf.Max(_seenAt, _heardAt) + .1f && Time.time - _calloutTime < 6f &&
                Vector3.Distance(transform.position, _calloutAt) < CalloutRange)
            { _threat = _calloutAt; _heardAt = _calloutTime; }
        }

        private bool ShoutMaybeReady => Time.time - _shoutAt > ReceiptRules.ShoutCooldown - 1f;

        // ------------------------------------------------------------------ the heartbeat
        // A player feels him within StealthAudioRules.FeltRadius through walls, and hears the beat further out with a clear
        // line, but not which way. So does a bot (BotKitRules): a rough distance at each place it passes, and from a few of
        // those, where he must be standing; it then keeps clear of there as if it had heard him. Until then it knows only
        // that he's close: it creeps, and leaves the payphone alone.
        private readonly List<Vector3> _beatAt = new List<Vector3>(BotKitRules.BeatReadings);
        private readonly List<float> _beatSensed = new List<float>(BotKitRules.BeatReadings), _beatTimes = new List<float>(BotKitRules.BeatReadings);
        // The distance the beat says now and about a second and a half ago (-1: none), when it last said anything, and when it
        // last placed him.
        private float _beatNow = -1f, _beatBefore = -1f, _beatHeardAt = -100f, _feltAt = -100f;
        /// <summary>Times this bot placed Diddy by the heartbeat alone (tests and the benchmark).</summary>
        public int BeatFixes { get; private set; }
        private bool BeatFelt => _beatNow > 0f && Time.time - _beatHeardAt < .5f;

        private void ReadBeat(float distance, bool clearLine, BotTuning tuning)
        {
            float now = Time.time;
            while (_beatTimes.Count > 0 && (now - _beatTimes[0] > BotKitRules.BeatMemory || _beatTimes.Count >= BotKitRules.BeatReadings))
            { _beatAt.RemoveAt(0); _beatSensed.RemoveAt(0); _beatTimes.RemoveAt(0); }
            // A stunned Diddy's beat all but stops (StealthAudioDirector); so does a guest's interest in it.
            if (_hunter.IsStunned.Value || !BotKitRules.BeatDistance(distance, clearLine, tuning.guestAwareness / 18f, Random.value, out float sensed))
            { _beatNow = -1f; return; }
            _beatBefore = -1f;
            for (int i = 0; i < _beatTimes.Count; i++) if (now - _beatTimes[i] >= 1.2f) _beatBefore = _beatSensed[i];
            _beatNow = sensed; _beatHeardAt = now;
            // Readings from inside a closet all come from one spot: they say how close, never where.
            if (_actor.IsHidden.Value) return;
            _beatAt.Add(transform.position); _beatSensed.Add(sensed); _beatTimes.Add(now);
            // Seeing or hearing him says more than the beat does.
            if (_visible != null || now - _seenAt < 1f || now - _heardAt < 1f) return;
            if (!BotKitRules.LocateByBeat(_beatAt, _beatSensed, InPlainView, out var guess)) return;
            guess.y = transform.position.y;
            _threat = guess; _feltAt = now; BeatFixes++;
        }

        // Somewhere we'd see him from here if he stood there: he isn't there, or we'd be looking at him.
        private bool InPlainView(Vector3 point)
        {
            float awareness = SoloMatch.Tuning.guestAwareness;
            return SurvivorTacticsRules.Flat(point, transform.position) < awareness &&
                GameplayPhysics.HasLineOfSight(transform.position + Vector3.up, point + Vector3.up, transform, _hunter ? _hunter.transform : null);
        }

        // ------------------------------------------------------------------ close quarters

        // A bat or spatula stuns him long enough to get away; without one, side-step a swing instead of standing in it.
        private bool CloseQuarters()
        {
            if (!_visible || _visible.IsStunned.Value) return false;
            Vector3 delta = _visible.transform.position - transform.position; delta.y = 0;
            float distance = delta.magnitude;
            // His lunge brings him in from further than his reach, so a swing is watched from a little further out.
            if (distance > 3.4f || Mathf.Abs(_visible.transform.position.y - transform.position.y) > 1f) return false;
            if (distance <= 2.4f && _actor.HasMeleeWeapon && !_actor.ActionBusy)
            {
                Plan = SurvivorPlan.Fight;
                _actor.SetCrouchServer(false);
                _actor.EquippedSurvivorWeapon.Value = SurvivorWeapon.Bat;
                float yaw = Quaternion.LookRotation(delta.sqrMagnitude > .01f ? delta : transform.forward).eulerAngles.y;
                _actor.SetBotInputServer(Vector2.zero, Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, 540 * Time.deltaTime), false);
                if (Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, yaw)) < 25) _actor.PerformPrimaryAttackServer();
                return true;
            }
            // He is mid-swing and coming, faster than a turn: dodge across his swing, away from walls, if we read it, after
            // a human reaction time (about half the reads beat his blow).
            bool swing = _visible.ActionBusy && _visible.ActionState.Value.kind == CharacterAction.Axe;
            if (swing && !_swingSeen) { _readThisSwing = Random.value < SoloMatch.Tuning.guestDodgeSkill; _swingReaction = Random.Range(.12f, .4f); }
            _swingSeen = swing;
            if (swing && _readThisSwing && _visible.ActionElapsed >= _swingReaction && distance < 3.2f && Time.time >= _dodgeAt)
            {
                _dodgeAt = Time.time + .5f;
                float side = Vector3.Dot(transform.right, delta) > 0 ? -1f : 1f;
                var first = side < 0 ? DodgeDirection.Left : DodgeDirection.Right;
                var second = side < 0 ? DodgeDirection.Right : DodgeDirection.Left;
                if (_actor.PerformDodgeServer(first) || _actor.PerformDodgeServer(second)) { _decisionAt = 0; return true; }
            }
            return false;
        }

        // ------------------------------------------------------------------ hiding

        // A security sweep (PartyEventRules): Diddy's cameras see every guest in the open, so a guest with a free closet
        // close by (and not in his sight, where hiding is pointless) ducks into it; HiddenTick decides when to come out.
        private const float SweepHideReach = 12f;
        private float _sweepLookAt;

        private bool SweepHideTick(MatchStateNetwork match)
        {
            if (!match.PartyEventOn(PartyEvent.SecuritySweep) || Threat == SurvivorThreat.Chased || _visible != null || _actor.UploadProgress.Value > 0f)
            { _sweepSpot = null; return false; }
            if (_hiding == null && Time.time >= _sweepLookAt)
            {
                _sweepLookAt = Time.time + 1f;
                HidingSpotInteractable nearest = null; float best = SweepHideReach;
                foreach (var spot in Spots)
                {
                    var approach = spot ? Approach(spot) : null;
                    if (!approach || spot.IsOccupied.Value || ShutOut(spot)) continue;
                    float distance = Vector3.Distance(approach.position, transform.position);
                    if (distance < best && Mathf.Abs(approach.position.y - transform.position.y) < 2f) { best = distance; nearest = spot; }
                }
                if (nearest != null)
                {
                    if (_route.SetDestination(Approach(nearest).position, true)) { _hiding = nearest; Plan = SurvivorPlan.Hide; }
                    // No way to it: the next nearest gets its turn at the next look.
                    else GiveUpOn(nearest, 20f);
                }
            }
            if (_hiding == null) { _sweepSpot = null; return false; }
            if (_hiding.IsOccupied.Value) { _hiding = null; _sweepSpot = null; return false; }
            if (_hiding.CanInteract(_actor))
            {
                _hiding.InteractServer(_actor);
                if (_actor.IsHidden.Value)
                { _hiddenAt = Time.time; _quietWanted = Random.Range(8f, 14f); Plan = SurvivorPlan.Hidden; _route.Stop(); _sweepSpot = null; return true; }
            }
            // It won't open from where the route ended, or the walk to it is going nowhere: a step right up to it, and if that
            // doesn't do it this one is dropped (the next look tries another; meanwhile the rest of the brain carries on).
            // A bot used to stand at the end of the route for the rest of the sweep.
            if (_sweepSpot != _hiding) { _sweepSpot = _hiding; _sweepSpotSince = Time.time; }
            if (Time.time - _sweepSpotSince > SweepHideSeconds) GiveUpOn(_hiding);
            else if (HideStallTick()) return true;
            if (_hiding == null) { _sweepSpot = null; _sweepLookAt = Time.time; return false; }
            _route.Tick(false);
            return true;
        }

        // ------------------------------------------------------------------ the camp generator

        // Diddy cut the power (GeneratorRules): in the dark every guest outdoors is slow. A guest close to the generator, not
        // carrying evidence and not being hunted, goes and cranks it; one cranks at a time (the others carry on), and they
        // stand at it until the lights come back or Diddy turns up.
        private const float GeneratorReach = 45f;
        private float _generatorLookAt;
        private bool _toGenerator;
        /// <summary>Times this bot set off to restart the generator (tests and the benchmark).</summary>
        public int GeneratorRuns { get; private set; }

        private bool GeneratorTick()
        {
            var generator = GeneratorInteractable.Instance;
            if (generator == null || !generator.PowerOut || _actor.IsHidden.Value || _actor.IsDealt || _actor.UploadProgress.Value > 0f ||
                _actor.CarriedReceipt.Value >= 0 || Threat == SurvivorThreat.Chased || _visible != null)
            { _toGenerator = false; return false; }
            bool mine = generator.Cranker.Value == _actor.NetworkObjectId;
            if (!mine && generator.Cranker.Value != ulong.MaxValue) { _toGenerator = false; return false; }
            if (mine) { _route.Stop(); _actor.SetCrouchServer(false); Plan = SurvivorPlan.Objective; return true; }
            if (!_toGenerator)
            {
                if (Time.time < _generatorLookAt) return false;
                _generatorLookAt = Time.time + 2f;
                if (Threat == SurvivorThreat.Alert && SinceKnown < 6f) return false;
                if (!BotNavigationWorld.Path(transform.position, generator.UsePoint, _path, out _) || BotNavigationWorld.Length(_path) > GeneratorReach) return false;
                _toGenerator = true; GeneratorRuns++;
            }
            if (generator.CanInteract(_actor)) { generator.InteractServer(_actor); _route.Stop(); Plan = SurvivorPlan.Objective; return true; }
            if (!_route.SetDestination(generator.UsePoint)) { _toGenerator = false; return false; }
            Plan = SurvivorPlan.Objective;
            _route.Tick(false);
            return true;
        }

        private void HiddenTick()
        {
            _route.Stop(); Plan = SurvivorPlan.Hidden;
            // Locked in: shove at the door until it gives (the spot paces the shoves).
            if (_actor.LockedIn) { _actor.PerformInteractServer(); return; }
            // The beat through the closet door counts as him being about: how close it says he is.
            float quiet = Mathf.Min(Mathf.Min(SinceKnown, Time.time - _beatHeardAt), Time.time - _hiddenAt);
            bool beat = Time.time - _beatHeardAt < 1f;
            float near = beat ? Mathf.Min(_beatNow > 0f ? _beatNow : ThreatDistance, Known(10f) ? ThreatDistance : float.PositiveInfinity) : ThreatDistance;
            if (SurvivorTacticsRules.ShouldLeaveHiding(Time.time - _hiddenAt, quiet, _quietWanted, near, Known(10f) || beat))
            { _actor.PerformInteractServer(); _hiding = null; _decisionAt = 0; }
        }

        // ------------------------------------------------------------------ escape

        // The route we are on now runs into him: re-plan at once instead of at the next tick. It is the way actually being
        // walked that is tested (the corners still ahead), not a straight line to where it ends: round a building those are
        // different things, and a guest on a route that doubled back toward him never saw it coming.
        private readonly List<Vector3> _ahead = new List<Vector3>(16);

        private bool RouteCutOff()
        {
            if (SinceSeen > 1f || !_route.RouteAhead(_ahead)) return false;
            return SurvivorTacticsRules.InterceptMargin(_ahead, _threat, SurvivorSpeed, HunterSpeed, 8f) < SurvivorTacticsRules.ReachMargin;
        }

        private static HidingSpotInteractable[] _spots;
        private static float _spotsAt = -100f;
        private static HidingSpotInteractable[] Spots
        {
            get
            {
                if (_spots == null || Time.time - _spotsAt > 10f) { _spots = FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None); _spotsAt = Time.time; }
                return _spots;
            }
        }

        private float SurvivorSpeed
        {
            get
            {
                var cfg = GameConfig.Instance;
                float speed = cfg != null ? cfg.survivorMoveSpeed : 6f;
                if (_actor.IsOilSlowed.Value) speed = cfg != null ? cfg.survivorOilSlowSpeed : 2f;
                if (_actor.ShookRemaining.Value > 0f) speed *= ReceiptRules.ShookSpeedFactor;
                speed *= ReceiptRules.NervesSpeedFactor(_actor.Photos.Value);
                speed *= UniqueItemRules.LoadSpeedFactor(_actor.ItemsInHand);
                return speed;
            }
        }
        // Would picking this up put a new thing in their hands (rather than refill or replace what they hold)?
        private bool AddsToHands(PickupItemType type) => type switch
        {
            PickupItemType.BaseballBat or PickupItemType.Spatula => !_actor.HasMeleeWeapon,
            PickupItemType.CookingOil => _actor.GreaseCharges.Value <= 0,
            _ => false,
        };

        // On the way through a house to its back window: don't re-plan (he's outside, maybe at the braced door) unless he
        // has got into that house, or it's taking too long.
        private bool WindowCommitted()
        {
            var match = MatchStateNetwork.Instance;
            if (_window < 0 || match == null || _window >= match.EscapeWindows.Count) return false;
            if (Time.time - _windowSince > 12f) { _window = -1; return false; }
            var slot = match.EscapeWindows[_window];
            var house = slot.house < HouseLayout.All.Count ? HouseLayout.All[slot.house] : null;
            if (house != null && _hunter && HouseLayout.At(_hunter.transform.position, .2f) == house && _windowInside) { _window = -1; return false; }
            return _windowInside;
        }

        // Running for a back window: shut and brace the house's door behind us once inside (with him still outside), then
        // dive out once there. True when it acted this frame.
        private bool WindowTick(MatchStateNetwork match)
        {
            if (_window >= match.EscapeWindows.Count) { _window = -1; return false; }
            var slot = match.EscapeWindows[_window];
            if (Time.time >= _braceCheckAt)
            {
                _braceCheckAt = Time.time + .25f;
                foreach (var door in FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None))
                {
                    if (!door.IsSpawned || !door.IsOpen.Value || door.OutsideHouse == null || door.OutsideHouse.index != slot.house) continue;
                    if (SurvivorTacticsRules.Flat(door.TraversalCenter, transform.position) > 2.6f || !door.CanBraceFrom(_actor) || door.InsideHouse(_threat)) continue;
                    if (!_hunter || SurvivorTacticsRules.Flat(_hunter.transform.position, transform.position) > 18f) continue;
                    if (door.ClosingBlockedByCharacter(_actor) || !door.CanInteract(_actor)) continue;
                    door.InteractServer(_actor);
                    if (door.Braced) { DoorsBraced++; return true; }
                }
            }
            // Through the front door: once at it (or in), on to the window.
            var home = slot.house < HouseLayout.All.Count ? HouseLayout.All[slot.house] : null;
            bool indoors = home != null && home.walls.Contains(new Vector3(transform.position.x, home.walls.center.y, transform.position.z));
            if (!_windowInside && (indoors || SurvivorTacticsRules.Flat(transform.position, slot.front) < 1.3f || slot.front == Vector3.zero))
            {
                _windowInside = true; _destination = slot.inside;
                _route.SetDestination(slot.inside, true);
                _decisionAt = Time.time + 2.5f;   // committed: don't re-weigh the escape halfway through the house
            }
            if (!_windowInside) return false;
            if (!match.CanDiveWindow(_actor, _window, out bool fromInside) || !fromInside)
            {
                // Stopped short of it (the route ended a little away): step right up to the window.
                if (_route.Reached) _route.SetDestination(slot.inside, true);
                return false;
            }
            int window = _window;
            _window = -1; _windowRetryAfter = Time.time + 3f;
            if (!match.DiveWindowServer(_actor, window)) return false;
            WindowDives++;
            _route.Clear(); _decisionAt = Time.time + .5f;
            return true;
        }

        private static float HunterSpeed => GameConfig.Instance != null ? GameConfig.Instance.hunterSprintSpeed : 5.25f;

        private struct Choice { public float score; public Vector3 destination; public HidingSpotInteractable hiding; public VaultObstacle vault; public WorldItemPickup pickup; public SurvivorPlan plan; public int window; }

        private void Consider(ref Choice best, float score, Vector3 destination, SurvivorPlan plan, HidingSpotInteractable hiding = null, VaultObstacle vault = null, WorldItemPickup pickup = null, int window = -1)
        {
            // Somewhere they just got stuck trying to reach is off the list for a while, bar the objective itself.
            if (plan != SurvivorPlan.Objective && Avoided(destination)) return;
            if (score > best.score) best = new Choice { score = score, destination = destination, hiding = hiding, vault = vault, pickup = pickup, plan = plan, window = window };
        }

        // ------------------------------------------------------------------ getting unstuck
        // Same idea as the AI Diddy's (HunterBotController): meaning to move for StuckSeconds without getting StuckRadius
        // anywhere (a door that swings into a narrow passage, a ledge the navmesh thinks is a step), they step off the spot
        // for a moment and think again, keeping clear of where they were going for a while.
        private const float StuckSeconds = 8f, StuckRadius = 1.5f, StepOffSeconds = 2.5f, AvoidSeconds = 45f, AvoidRadius = 4f;
        private Vector3 _stuckAnchor, _stepOff;
        private float _stuckFor, _stepOffUntil = -1f;
        private bool _anchored;
        private readonly List<(Vector3 at, float until)> _avoid = new List<(Vector3, float)>();
        /// <summary>Times this bot gave up on a goal it couldn't get to (tests and the benchmark).</summary>
        public int Unstucks { get; private set; }

        private bool Avoided(Vector3 point)
        {
            for (int i = 0; i < _avoid.Count; i++)
                if (Time.time < _avoid[i].until && SurvivorTacticsRules.Flat(point, _avoid[i].at) < AvoidRadius) return true;
            return false;
        }

        private void WatchProgress(bool meantToMove)
        {
            bool pacing = meantToMove && Pacing();
            Vector3 moved = transform.position - _stuckAnchor; moved.y = 0f;
            if (!pacing)
            {
                if (!_anchored || moved.sqrMagnitude > StuckRadius * StuckRadius) { _anchored = true; _stuckAnchor = transform.position; _stuckFor = 0f; return; }
                if (meantToMove) _stuckFor += Time.deltaTime;
                if (_stuckFor < StuckSeconds) return;
            }
            _stuckAnchor = transform.position; _stuckFor = 0f;
            _progressGoal = Vector3.positiveInfinity; _noProgressFor = 0f;
            Unstucks++;
            _footing.Suspect();
            Vector3 goal = _route.Destination;
            // The objective itself stays on the list (Consider), so remember that its way stalled: Decide tries the other
            // payphone, or leaves that receipt alone for a while.
            if (Plan == SurvivorPlan.Objective && _objectiveSet)
            {
                _stalled.RemoveAll(s => Time.time - s.at > StallMemory || SurvivorTacticsRules.Flat(s.goal, _objectiveGoal) < 4f);
                _stalled.Add((_objectiveGoal, Time.time));
            }
            SessionController.Instance?.WriteTelemetry($"GUEST_UNSTUCK bot={_actor.NetworkObjectId} plan={Plan} position={transform.position} goal={goal} pacing={pacing}");
            _avoid.RemoveAll(a => Time.time >= a.until);
            _avoid.Add((goal, Time.time + AvoidSeconds));
            _hiding = null; _vault = null; _pickup = null; _detour = -1;
            _route.Clear();
            // Wedged where the navmesh says there's a way but the body can't take it (a guest bumped into the same hedge
            // corner at Freakwood for nearly two minutes, another bounced on the White Party subway stairs): the second time
            // on the same spot, put them back on clear ground nearby, as AI Diddy is (HunterBotController.Unstuck). Never
            // mid-chase: a guest caught in a corner is caught, not teleported clear.
            _unstuckRepeats = SurvivorTacticsRules.Flat(transform.position, _lastUnstuck) < 2.5f ? _unstuckRepeats + 1 : 0;
            _lastUnstuck = transform.position;
            if (_unstuckRepeats >= RescueAfterRepeats && Threat != SurvivorThreat.Chased)
            {
                _unstuckRepeats = 0;
                if (RescueWarp()) { _stepOffUntil = -1f; return; }
            }
            _stepOffUntil = PickStepOff(goal) ? Time.time + StepOffSeconds : -1f;
            _decisionAt = _stepOffUntil > 0f ? _stepOffUntil : 0f;
        }

        // Moving, but getting no nearer the same goal for NoProgressSeconds of trying: pacing up and down a few metres apart
        // (a guest walked the mansion's front steps for twenty minutes with a receipt), which the radius check never catches.
        private const float NoProgressSeconds = 15f, ProgressNeeded = 3f, StallMemory = 45f;
        private Vector3 _progressGoal = Vector3.positiveInfinity;
        private float _bestToGoal, _noProgressFor;
        // The objective Decide last set out for (a receipt or a payphone, not where the path to it happens to end: a path
        // that stops short ends somewhere else), and the ones whose way stalled lately.
        private Vector3 _objectiveGoal;
        private bool _objectiveSet;
        private readonly List<(Vector3 goal, float at)> _stalled = new List<(Vector3, float)>();

        private bool Stalled(Vector3 goal)
        {
            for (int i = 0; i < _stalled.Count; i++)
                if (Time.time - _stalled[i].at < StallMemory && SurvivorTacticsRules.Flat(goal, _stalled[i].goal) < 4f) return true;
            return false;
        }

        private bool Pacing()
        {
            Vector3 goal = _route.Destination;
            float toGoal = SurvivorTacticsRules.Flat(transform.position, goal);
            if (!(SurvivorTacticsRules.Flat(goal, _progressGoal) <= 4f) || toGoal < _bestToGoal - ProgressNeeded)
            { _progressGoal = goal; _bestToGoal = toGoal; _noProgressFor = 0f; return false; }
            _noProgressFor += Time.deltaTime;
            return _noProgressFor > NoProgressSeconds;
        }

        private bool PickStepOff(Vector3 blockedGoal)
        {
            Vector3 away = transform.position - blockedGoal; away.y = 0f;
            Vector3 baseDir = away.sqrMagnitude > .01f ? away.normalized : -transform.forward;
            float sign = Random.value < .5f ? 1f : -1f;
            foreach (float turn in new[] { 0f, 50f, -50f, 100f, -100f, 150f, -150f })
            {
                Vector3 wish = transform.position + Quaternion.Euler(0f, turn * sign, 0f) * baseDir * Random.Range(3f, 6f);
                if (!NavMesh.SamplePosition(wish, out var hit, 2f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - transform.position.y) > 1.2f) continue;
                if (!BotNavigationWorld.Path(transform.position, hit.position, _path, out var sampled)) continue;
                float length = BotNavigationWorld.Length(_path);
                if (length < 2f || length > 12f) continue;
                _stepOff = sampled;
                return true;
            }
            return false;
        }

        // Walking off the spot they got stuck on; Diddy in sight ends it (the escape logic takes over).
        private bool StepOffTick()
        {
            if (_stepOffUntil < 0f) return false;
            if (Time.time >= _stepOffUntil || _visible || SurvivorTacticsRules.Flat(transform.position, _stepOff) < 1f || !_route.SetDestination(_stepOff))
            { _stepOffUntil = -1f; _decisionAt = 0f; return false; }
            _route.Tick(false);
            return true;
        }

        private void DecideEscape()
        {
            var best = new Choice { score = float.NegativeInfinity };
            Vector3 here = transform.position, away = here - _threat; away.y = 0;
            away = away.sqrMagnitude > .01f ? away.normalized : transform.forward;
            float speed = SurvivorSpeed, hunterSpeed = HunterSpeed;
            var others = OtherGuests();
            // He is in plain view and able to swing: a route that goes through where he stands is not a way out.
            bool inHisFace = SinceSeen < 1.5f && HunterDangerous;

            // Run somewhere: open ground he can't see, along a route he can't cut off.
            float phase = (_actor.NetworkObjectId % 8) * 37;
            foreach (float range in new[] { 12f, 22f })
                for (int i = 0; i < 12; i++)
                {
                    float angle = (phase + i * 30f) * Mathf.Deg2Rad;
                    var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                    if (Vector3.Dot(direction, away) < -.35f) continue;
                    if (!NavMesh.SamplePosition(here + direction * range, out var ground, 3, NavMesh.AllAreas) ||
                        ground.position.y > here.y + .4f || !BotNavigationWorld.Path(here, ground.position, _path, out var sampled)) continue;
                    var corners = BotNavigationWorld.Corners(_path);
                    float length = BotNavigationWorld.Length(_path);
                    if (length < 4) continue;
                    // The spot is away from him but the only way to it is past him (the door he is standing in).
                    if (inHisFace && SurvivorTacticsRules.LeadsIntoHim(corners, _threat)) continue;
                    Consider(ref best, EscapeScore(corners, sampled, length, speed, hunterSpeed, others), sampled, SurvivorPlan.Flee);
                }

            // A house with an open back window: in the front, door braced behind us, out the back while he goes round
            // (HouseEscapeRules). Not the house he's in, and only along a route he can't cut off.
            var windowMatch = MatchStateNetwork.Instance;
            _trace.Clear();
            if (windowMatch != null && windowMatch.EscapeWindows != null && Time.time >= _windowRetryAfter)
                for (int i = 0; i < windowMatch.EscapeWindows.Count; i++)
                {
                    var slot = windowMatch.EscapeWindows[i];
                    if (SurvivorTacticsRules.Flat(slot.inside, here) > 30f) continue;
                    var house = slot.house < HouseLayout.All.Count ? HouseLayout.All[slot.house] : null;
                    if (house != null && HouseLayout.At(_threat, .3f) == house) { Trace($"w{i} he's in that house"); continue; }
                    // In by the front door (he's left outside it, braced), out of the back window. Already inside: straight there.
                    bool inThere = house != null && house.walls.Contains(new Vector3(here.x, house.walls.center.y, here.z));
                    Vector3 via = inThere || slot.front == Vector3.zero ? slot.inside : slot.front;
                    if (!BotNavigationWorld.Path(here, via, _path, out var sampled) || SurvivorTacticsRules.Flat(sampled, via) > .9f) { Trace($"w{i} no path"); continue; }
                    var corners = BotNavigationWorld.Corners(_path);
                    float length = BotNavigationWorld.Length(_path);
                    if (length > 26f) { Trace($"w{i} path {length:F0} m"); continue; }
                    // Only the run to the door has to be clear of him: inside, the door is braced behind us.
                    float margin = via == slot.inside && inThere ? 10f : SurvivorTacticsRules.InterceptMargin(corners, _threat, speed, hunterSpeed);
                    // Already on the way: keep going unless he's truly in front of us (we're faster; the door gets braced).
                    bool committed = _window == i;
                    if (margin < (committed ? -.5f : SurvivorTacticsRules.ReachMargin)) { Trace($"w{i} cut off (margin {margin:F1})"); continue; }
                    // Best when he's close behind, which is when plain running stops working.
                    float score = 24f + Mathf.Min(slot.walkAround, 30f) * .4f + Mathf.Max(0f, Mathf.Min(margin, 10f)) - length * .35f + (ThreatDistance < 15f ? 14f : 0f) + (committed ? 10f : 0f);
                    Trace($"w{i} score {score:F1} (to {(via == slot.inside ? "window" : "front door")} {length:F0} m, margin {margin:F1})");
                    Consider(ref best, score, sampled, SurvivorPlan.Vault, window: i);
                }

            // A vault panel: he has to go round by the gate.
            if (Time.time >= _vaultRetryAfter)
                foreach (var vault in FindObjectsByType<VaultObstacle>(FindObjectsSortMode.None))
                {
                    Vector3 offset = vault.transform.position - here; offset.y = 0;
                    if (offset.magnitude > 14f) continue;
                    // Approach square to the panel from our side: its thin axis is the way over.
                    var bounds = vault.TryGetComponent<Collider>(out var block) ? block.bounds : new Bounds(vault.transform.position, Vector3.one);
                    Vector3 across = bounds.size.x < bounds.size.z ? Vector3.right : Vector3.forward;
                    if (Vector3.Dot(across, offset) < 0) across = -across;
                    Vector3 approach = vault.transform.position - across * 1.15f; approach.y = here.y;
                    Vector3 landing = vault.transform.position + across * (vault.vaultDistance * .65f); landing.y = here.y;
                    if (!NavMesh.SamplePosition(approach, out var standing, .6f, NavMesh.AllAreas) ||
                        !BotNavigationWorld.Path(here, standing.position, _path, out var sampled) ||
                        !NavMesh.SamplePosition(landing, out var ground, .6f, NavMesh.AllAreas) || Mathf.Abs(ground.position.y - landing.y) > .35f ||
                        !GameplayPhysics.CanOccupy(ground.position, 1.8f, .34f, transform)) continue;
                    var corners = BotNavigationWorld.Corners(_path);
                    float length = BotNavigationWorld.Length(_path);
                    float margin = SurvivorTacticsRules.InterceptMargin(corners, _threat, speed, hunterSpeed);
                    if (margin < SurvivorTacticsRules.ReachMargin || SurvivorTacticsRules.Flat(ground.position, _threat) < SurvivorTacticsRules.Flat(here, _threat)) continue;
                    // Over the panel, he needs the long way round: count that as distance he must cover.
                    float score = 18f + Mathf.Min(margin, 10f) * 1.5f - length * .4f;
                    Consider(ref best, score, sampled, SurvivorPlan.Vault, vault: vault);
                }

            // Out of his sight: duck into a closet before he rounds the corner. Far enough and he won't even hear the door;
            // closer, it's a gamble that he runs past (with a receipt, that its muffled ring doesn't give us away).
            if (SinceSeen > 1.2f)
                foreach (var spot in FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None))
                {
                    if (!HidingCandidate(spot, out var sampled, out var corners, out float length, 14f)) continue;
                    float margin = SurvivorTacticsRules.InterceptMargin(corners, _threat, speed, hunterSpeed);
                    if (margin < 3f) continue;
                    float score = 20f + Mathf.Min(SurvivorTacticsRules.Flat(sampled, _threat), 30f) * .6f - length * .6f;
                    Consider(ref best, score, sampled, SurvivorPlan.Hide, spot);
                }
            if (TraceEscapes) LastEscapeTrace = $"t={Time.time:F1} chose {best.plan}{(best.window >= 0 ? " window " + best.window : "")} score {best.score:F1} | {_trace}";
            // Nowhere to run that isn't through him: cornered (CorneredTick takes it from here).
            if (best.score > float.NegativeInfinity) _corneredAt = -100f; else NoteCornered();
            Commit(best);
        }

        private float EscapeScore(Vector3[] corners, Vector3 end, float length, float speed, float hunterSpeed, List<Vector3> others)
        {
            float margin = SurvivorTacticsRules.InterceptMargin(corners, _threat, speed, hunterSpeed);
            // A route he can be waiting on only wins when there is nothing else (SurvivorTacticsRules.CutOffPenalty).
            float score = SurvivorTacticsRules.MarginScore(margin);
            // Within shout range in his sight, he can slow us to a walk.
            if (ShoutMaybeReady && margin < SurvivorTacticsRules.ShoutDanger) score -= 6f;
            score += Mathf.Min(SurvivorTacticsRules.Flat(end, _threat), 32f) * .6f - length * .2f;
            if (!GameplayPhysics.HasLineOfSight(_threat + Vector3.up * 1.4f, end + Vector3.up, _hunter ? _hunter.transform : null, transform)) score += _underSwitch ? 16f : 7f;
            // Indoors there are doors, corners and closets to lose him with.
            if (Physics.Raycast(end + Vector3.up * 1.2f, Vector3.up, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) score += 3f;
            // Corners and closed rooms end chases badly: count the ways out of the end point.
            int open = 0;
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f * Mathf.Deg2Rad;
                if (!NavMesh.Raycast(end, end + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 4.5f, out _, NavMesh.AllAreas)) open++;
            }
            score += open <= 2 ? -10f : open * 1.2f;
            foreach (var other in others) if (SurvivorTacticsRules.Flat(other, end) < 6f) score -= 4f;   // don't lead him to a friend
            if (_route.HasRoute && Vector3.Distance(end, _destination) < 4f) score += 5f;                  // commit; dithering gets you caught
            // Run for somewhere with a closet: once round the corner and out of his sight, duck in.
            foreach (var spot in Spots)
                if (spot && !spot.IsOccupied.Value && spot.entryPoint && SurvivorTacticsRules.Flat(spot.entryPoint.position, end) < 6f &&
                    Mathf.Abs(spot.entryPoint.position.y - end.y) < 1.5f) { score += 4f; break; }
            return score;
        }

        // Where to stand to get in: a walk-in closet (access volume) has to be entered, so it's its hidden point; anything
        // else is used from its entry point.
        public static Transform Approach(HidingSpotInteractable spot) => spot.accessVolume && spot.hiddenPoint ? spot.hiddenPoint : spot.entryPoint;

        private bool HidingCandidate(HidingSpotInteractable spot, out Vector3 sampled, out Vector3[] corners, out float length, float maxLength)
        {
            sampled = default; corners = null; length = 0;
            var approach = Approach(spot);
            if (spot.IsOccupied.Value || !approach || Vector3.Distance(transform.position, approach.position) > maxLength || ShutOut(spot)) return false;
            bool known = Known(20f);
            float threatDistance = SurvivorTacticsRules.Flat(approach.position, _threat);
            bool watched = known && SinceSeen < 4f && threatDistance < 25f &&
                GameplayPhysics.HasLineOfSight(_threat + Vector3.up * 1.4f, approach.position + Vector3.up, _hunter ? _hunter.transform : null, spot.transform);
            if (!SurvivorTacticsRules.SafeToHide(threatDistance, known, watched, _actor.CarriedReceipt.Value >= 0, SinceSeen)) return false;
            if (!BotNavigationWorld.Path(transform.position, approach.position, _path, out sampled)) return false;
            length = BotNavigationWorld.Length(_path);
            if (length > maxLength) return false;
            corners = BotNavigationWorld.Corners(_path);
            return true;
        }

        private void Commit(Choice best)
        {
            _hiding = best.hiding; _vault = best.vault; _pickup = best.pickup;
            int window = best.score > float.NegativeInfinity ? best.window : -1;
            if (window != _window) { _windowInside = false; _windowSince = Time.time; }
            _window = window;
            bool routed = false;
            if (best.score > float.NegativeInfinity)
            {
                Plan = best.plan; _destination = best.destination;
                routed = _route.SetDestination(best.destination, true);
                if (best.plan == SurvivorPlan.Flee || best.plan == SurvivorPlan.Vault) _actor.SetCrouchServer(false);
            }
            else _route.Clear();
            // Nowhere at all to go (or no way to start there) for a good while: wedged off the walkable ground. Twice a guest
            // stood by the mansion's arcade passage for twenty minutes, out of everyone's reach. Back onto it. Never
            // mid-chase: a cornered guest with no way out is caught, not teleported clear.
            if (routed || Threat == SurvivorThreat.Chased) { _nowhereSince = -1f; return; }
            // (On a patch of walkable ground nothing leads off, more likely: BotFooting looks now and walks or lifts them off.)
            _footing.Suspect();
            if (_nowhereSince < 0f) _nowhereSince = Time.time;
            else if (Time.time - _nowhereSince >= RescueAfterSeconds) { _nowhereSince = -1f; RescueWarp(); }
        }

        private const float RescueAfterSeconds = 8f;
        // A wander route is replaced this far from its end; candidates straight ahead score this much over ones behind.
        private const float WanderRunOn = 2.5f, WanderAhead = 3f;
        private const int RescueAfterRepeats = 1;
        private NetworkPlayerCharacter _markOutOfReach;
        private float _markOutOfReachUntil, _markNoWaySince = -1f;
        private float _nowhereSince = -1f;
        private int _unstuckRepeats;
        private Vector3 _lastUnstuck = Vector3.positiveInfinity;
        /// <summary>Times this bot had to be put back on walkable ground (tests and the benchmark).</summary>
        public int Rescues { get; private set; }

        private bool RescueWarp()
        {
            Vector3 here = transform.position, to = here;
            bool found = NavMesh.SamplePosition(here, out var hit, 5f, NavMesh.AllAreas) &&
                SurvivorTacticsRules.Flat(hit.position, here) + Mathf.Abs(hit.position.y - here.y) > .6f;
            if (found) to = hit.position;
            for (int i = 0; i < 8 && !found; i++)
            {
                Vector3 wish = here + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * 3f;
                if (!NavMesh.SamplePosition(wish, out var near, 1.5f, NavMesh.AllAreas) || Mathf.Abs(near.position.y - here.y) > 2f ||
                    !GameplayPhysics.CanOccupy(near.position, 1.8f, .34f, transform)) continue;
                to = near.position; found = true;
            }
            if (!found) return false;
            SessionController.Instance?.WriteTelemetry($"GUEST_RESCUED bot={_actor.NetworkObjectId} from={here} to={to}");
            _actor.TeleportServer(to + Vector3.up * .05f, transform.eulerAngles.y);
            Rescues++;
            _decisionAt = 0f;
            return true;
        }

        private List<Vector3> OtherGuests()
        {
            var list = new List<Vector3>();
            foreach (var other in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                if (other != _actor && other.IsSpawned && other.IsAlive.Value && other.Role.Value == PlayerRole.Survivor && !other.IsHidden.Value)
                    list.Add(other.transform.position);
            return list;
        }

        // ------------------------------------------------------------------ calm and alert

        // Avoid where he was last placed: the radius shrinks as the sighting goes stale. A path starts at this bot unless
        // told otherwise (the onward leg of a detour). Stretches well above or below him (the subway under the street he
        // stands in) don't count: he can neither see nor reach them from there.
        private float Danger(Vector3[] corners, Vector3? from = null)
        {
            if (corners == null) return 0;
            Vector3 start = from ?? transform.position;
            float slick = SlickDanger(corners, start);
            if (!Known(30f)) return slick;
            float radius = Mathf.Lerp(16f, 6f, SinceKnown / 30f), worst = 0;
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 a = i == 0 ? start : corners[i - 1], b = corners[i];
                float leg = SurvivorTacticsRules.Flat(a, b);
                for (float along = 0; along <= leg; along += 1.5f)
                {
                    var point = Vector3.Lerp(a, b, leg > 0 ? along / leg : 0);
                    if (!SurvivorTacticsRules.OnHisLevel(point.y, _threat.y)) continue;
                    worst = Mathf.Max(worst, radius - SurvivorTacticsRules.Flat(point, _threat));
                }
            }
            return worst + slick;
        }

        // A baby-oil slick in sight on the way: walking through it slows a guest to a crawl (BabyOilSlickZone), so it counts as
        // a few metres of his danger.
        private const float SlickSeen = 30f, SlickCost = 6f;

        private float SlickDanger(Vector3[] corners, Vector3 start)
        {
            var slicks = BabyOilSlickZone.Active;
            if (slicks.Count == 0 || corners == null) return 0f;
            for (int s = 0; s < slicks.Count; s++)
            {
                var slick = slicks[s];
                if (!slick) continue;
                Vector3 at = slick.transform.position;
                if (Mathf.Abs(at.y - transform.position.y) > 2f || SurvivorTacticsRules.Flat(at, transform.position) > SlickSeen) continue;
                for (int i = 0; i < corners.Length; i++)
                {
                    Vector3 a = i == 0 ? start : corners[i - 1], b = corners[i];
                    Vector2 ab = new Vector2(b.x - a.x, b.z - a.z), ap = new Vector2(at.x - a.x, at.z - a.z);
                    float t = ab.sqrMagnitude > .0001f ? Mathf.Clamp01(Vector2.Dot(ap, ab) / ab.sqrMagnitude) : 0f;
                    if ((ap - ab * t).magnitude < slick.Radius + .4f) return SlickCost;
                }
            }
            return 0f;
        }

        private void Decide()
        {
            var best = new Choice { score = float.NegativeInfinity };
            bool alert = Threat == SurvivorThreat.Alert;
            // Slowed by baby oil for a good while yet: in the open at a crawl is the worst place to be. A closet, or fryer oil
            // (picking it up wipes the slick off), beats anything else nearby.
            bool slowed = _actor.IsOilSlowed.Value && _actor.OilSlowRemaining.Value > 5f && _actor.CarriedReceipt.Value < 0;
            var others = OtherGuests();
            var match = MatchStateNetwork.Instance;
            bool raid = match != null && match.Raid.Value != RaidStage.None;

            // Somewhere to be: spread out from the others, away from him, near somewhere to hide.
            float phase = (_actor.NetworkObjectId % 8) * 37 + Random.value * 30;
            for (int i = 0; i < 10; i++)
            {
                float angle = (phase + i * 36f) * Mathf.Deg2Rad;
                Vector3 candidate = transform.position + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (i % 2 == 0 ? 10 : 18);
                if (!NavMesh.SamplePosition(candidate, out var ground, 2.5f, NavMesh.AllAreas) || ground.position.y > transform.position.y + .4f ||
                    !BotNavigationWorld.Path(transform.position, ground.position, _path, out var sampled)) continue;
                // Nobody strolls into a lake for something to do (a guest already in the water may pick any shore).
                if ((ground.mask & (1 << SwimWater.NavArea)) != 0 && !_actor.IsSwimming) continue;
                float length = BotNavigationWorld.Length(_path);
                if (length < 3 || length > 30) continue;
                float score = Random.value * 4 - length * .1f - Danger(BotNavigationWorld.Corners(_path)) * 2f;
                // Somewhere roughly ahead: a person keeps walking the way they're going rather than doubling back each time.
                Vector3 toward = sampled - transform.position; toward.y = 0f;
                if (toward.sqrMagnitude > .01f) score += Vector3.Dot(toward.normalized, transform.forward) * WanderAhead;
                if (Known(30f)) score += Mathf.Min(SurvivorTacticsRules.Flat(sampled, _threat), 30f) * (alert ? .5f : .15f);
                foreach (var other in others) score -= Mathf.Max(0, 10f - SurvivorTacticsRules.Flat(other, sampled)) * .5f;
                Consider(ref best, score, sampled, SurvivorPlan.Wander);
            }

            // Warned he's coming, or just shook him off: get into a spot before he's close enough to hear it. Slowed, sit the
            // oil out in one.
            if ((alert && _actor.CarriedReceipt.Value < 0 && SinceKnown < 8f && ThreatDistance < 26f) || slowed)
                foreach (var spot in FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None))
                {
                    if (!HidingCandidate(spot, out var sampled, out var corners, out float length, slowed ? 16f : 22f)) continue;
                    // Get there before he could: he walks his searches but runs to a sound.
                    if (Known(20f) && SurvivorTacticsRules.InterceptMargin(corners, _threat, SurvivorSpeed, HunterSpeed) < 4f) continue;
                    float score = (slowed ? 32f : 24f) - length * .5f - Danger(corners);
                    Consider(ref best, score, sampled, SurvivorPlan.Hide, spot);
                }

            if (!alert || slowed)
                foreach (var pickup in FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None))
                {
                    bool wipesOil = slowed && pickup.itemType == PickupItemType.CookingOil;
                    if (alert && !wipesOil) continue;
                    if (pickup.itemType == PickupItemType.BabyOil || pickup.itemType == PickupItemType.EnergyDrink ||
                        ((pickup.itemType == PickupItemType.BaseballBat || pickup.itemType == PickupItemType.Spatula) && _actor.HasMeleeWeapon) ||
                        (pickup.itemType == PickupItemType.Medkit && _actor.MedkitCount.Value >= 3) ||
                        (pickup.itemType == PickupItemType.CookingOil && _actor.GreaseCharges.Value >= UniqueItemRules.MaxGrease) ||
                        (pickup.itemType == PickupItemType.Helmet && _actor.HelmetCharges.Value >= UniqueItemRules.MaxHelmet)) continue;
                    // One thing in hand at a time: a second would slow them to his pace (UniqueItemRules.LoadSpeedFactor). Still
                    // far quicker than a crawl in baby oil.
                    if (_actor.ItemsInHand >= 1 && AddsToHands(pickup.itemType) && !wipesOil) continue;
                    if (!pickup.IsAvailable.Value || !BotNavigationWorld.InteractionPath(transform.position, pickup.transform, _path, out var sampled)) continue;
                    float length = BotNavigationWorld.Length(_path);
                    if (length > 20) continue;
                    // A bat is the one thing that turns a catch into an escape.
                    float worth = wipesOil ? 34 : pickup.itemType == PickupItemType.BaseballBat || pickup.itemType == PickupItemType.Spatula ? 26 : 18;
                    float score = worth - length - Danger(BotNavigationWorld.Corners(_path)) * 3f;
                    Consider(ref best, score, sampled, SurvivorPlan.Pickup, pickup: pickup);
                }

            // A gadget is worth a short detour: it's the only way to buy an escape from close range. A freeze ray or a time
            // gun is worth a longer one.
            if (match != null && !alert)
                for (int i = 0; i < match.Gadgets.Count; i++)
                {
                    var slot = match.Gadgets[i];
                    bool arsenal = GadgetRules.IsArsenal(slot.gadget);
                    bool wanted = slot.gadget == Gadget.FreezeRay ? _actor.FreezeCharges.Value < YNArsenalRules.MaxFreezeCharges
                        : slot.gadget == Gadget.TimeGun ? _actor.TimeCharges.Value < YNArsenalRules.MaxTimeCharges
                        : _actor.HeldGadget.Value == Gadget.None;
                    bool newInHand = slot.gadget == Gadget.FreezeRay ? _actor.FreezeCharges.Value <= 0 : slot.gadget == Gadget.TimeGun ? _actor.TimeCharges.Value <= 0 : true;
                    if (newInHand && _actor.ItemsInHand >= 1) wanted = false;
                    if (!slot.available || !wanted || !BotNavigationWorld.Path(transform.position, slot.position, _path, out var sampled)) continue;
                    float length = BotNavigationWorld.Length(_path), reach = arsenal ? 40f : 24f;
                    if (length > reach) continue;
                    Consider(ref best, (arsenal ? 30 : 24) - length * (arsenal ? .45f : .6f) - Danger(BotNavigationWorld.Corners(_path)) * 3f, sampled, SurvivorPlan.Pickup);
                }

            // Leak the receipts: grab one, get it to a tip line, then run for the raided gate. Keep clear of where he is.
            _lurking = false;
            Vector3 goal = default, objectiveTarget = default;
            float wayLength = 0f, wayDanger = 0f, baseScore = raid ? 60 : alert ? 16 : 30;
            bool hasGoal, way;
            if (match == null || raid || match.BreachCount > 0)
            {
                // The raid: the match says which way out (the gate this guest beats him to), or where to wait for it.
                hasGoal = match != null && match.TryGetSurvivorGoal(_actor, out goal, out _, out _);
                if (hasGoal && match.Raid.Value == RaidStage.GateOpen && _hunter && !HunterBlinded(match) && Known(8f) &&
                    SurvivorTacticsRules.Flat(_threat, goal) < LurkRadius)
                {
                    // He's holding our way out: wait back out of his reach, in sight of the gate, rather than run into his axe.
                    // From there we point him out to the Feds, or a second team's gate gives us another way (ExitFor).
                    Vector3 back = transform.position - goal; back.y = 0;
                    Vector3 wait = goal + (back.sqrMagnitude > 1f ? back.normalized : Vector3.forward) * LurkDistance;
                    if (NavMesh.SamplePosition(wait, out var waitHit, 4f, NavMesh.AllAreas)) { _lurkExit = goal; goal = waitHit.position; _lurking = true; }
                }
                way = hasGoal && BotNavigationWorld.Path(transform.position, goal, _path, out objectiveTarget);
                if (way) { wayLength = BotNavigationWorld.Length(_path); wayDanger = Danger(BotNavigationWorld.Corners(_path)); }
            }
            else
            {
                // Before it: whichever uplink or piece of evidence there is the best way to (one whose way stalled a moment
                // ago, WatchProgress, is left out: the other payphone instead, or the next piece along).
                hasGoal = way = BestObjective(match, baseScore, out goal, out objectiveTarget, out wayLength, out wayDanger, out bool phone);
                // A way to a payphone: this bot is on the map proper (BotFooting needn't look). Things to go for and no way
                // to any of them: it may not be (BotFooting looks now).
                if (way && phone) _footing.NoteConnected(transform.position);
                else if (!way && (_evidence.Count > 0 || _actor.Photos.Value > 0)) _footing.Suspect();
            }
            int detour = -1; Vector3 detourTarget = default;
            if (way)
            {
                Consider(ref best, SurvivorTacticsRules.RouteScore(baseScore, wayLength, wayDanger, raid), objectiveTarget, SurvivorPlan.Objective);
                // He's standing on the straight way: weigh going round through one of the map's detours (MapLandmarks).
                if (wayDanger >= SurvivorTacticsRules.DetourWorthLooking && !_lurking)
                {
                    var detours = MapLandmarks.Current.detours;
                    for (int i = 0; i < detours.Length; i++)
                    {
                        if (SurvivorTacticsRules.Flat(transform.position, detours[i]) < 3f) continue;
                        if (!BotNavigationWorld.Path(transform.position, detours[i], _path, out var via)) continue;
                        float toVia = BotNavigationWorld.Length(_path), dangerTo = Danger(BotNavigationWorld.Corners(_path));
                        // On from there to where the straight way ended (somewhere walkable; the objective's own spot may not be).
                        if (!BotNavigationWorld.Path(via, objectiveTarget, _onward, out _)) continue;
                        float onward = BotNavigationWorld.Length(_onward), dangerOnward = Danger(BotNavigationWorld.Corners(_onward), via);
                        float score = SurvivorTacticsRules.DetourScore(baseScore, toVia, onward, dangerTo, dangerOnward, raid, i == _detour);
                        if (score > best.score) { detour = i; detourTarget = via; }
                        Consider(ref best, score, via, SurvivorPlan.Objective);
                    }
                }
            }
            // Remember the detour we set out on (it keeps an edge next time), and count new ones.
            if (detour >= 0 && best.destination != detourTarget) detour = -1;
            if (detour >= 0 && detour != _detour) Detours++;
            _detour = detour;
            Commit(best);
            _objectiveSet = hasGoal && best.plan == SurvivorPlan.Objective;
            if (_objectiveSet) _objectiveGoal = goal;
        }

        // Face Diddy and fire the held gadget when its specific condition is met.
        private bool AimGadget()
        {
            Vector3 delta = _visible.transform.position - transform.position; delta.y = 0;
            float distance = delta.magnitude;
            if (distance < .1f) return false;
            var gadget = _actor.HeldGadget.Value;
            bool usable = gadget switch
            {
                Gadget.AirHorn => distance < GadgetRules.HornRadius - .6f,
                Gadget.PaparazziCamera => distance < GadgetRules.CameraRange - 1.5f &&
                    Vector3.Dot(_visible.transform.forward, -delta / distance) > GadgetRules.CameraFacingDot + .15f,
                Gadget.Subpoena => distance > 3f && distance < GadgetRules.SubpoenaRange - 3f,
                _ => false
            };
            if (!usable || !GameplayPhysics.HasLineOfSight(transform.position + Vector3.up * 1.3f, _visible.transform.position + Vector3.up * 1.4f, transform, _visible.transform))
                return false;
            float yaw = Quaternion.LookRotation(delta).eulerAngles.y;
            _actor.SetBotInputServer(Vector2.zero, Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, 540 * Time.deltaTime), false);
            if (Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, yaw)) < 6) _actor.PerformGadgetServer();
            return true;
        }

        // A found freeze ray or time gun: turn and fire while he's in its band and in sight. The freeze stops him dead up
        // close; the time gun slows him from further out.
        private bool AimRay()
        {
            if (_visible.IsStunned.Value || _visible.FrozenRemaining.Value > 0f || _visible.TimeSlowRemaining.Value > 0f) return false;
            Vector3 delta = _visible.transform.position - transform.position; delta.y = 0;
            float distance = delta.magnitude;
            bool freeze = _actor.FreezeCharges.Value > 0 && _actor.FreezeFireCooldown.Value <= 0f && distance > 3f && distance < 10f;
            bool time = !freeze && _actor.TimeCharges.Value > 0 && _actor.TimeFireCooldown.Value <= 0f && distance > 6f && distance < 13f;
            if (!freeze && !time) return false;
            if (!GameplayPhysics.HasLineOfSight(transform.position + Vector3.up * 1.3f, _visible.transform.position + Vector3.up * 1.3f, transform, _visible.transform)) return false;
            float yaw = Quaternion.LookRotation(delta).eulerAngles.y;
            _actor.SetBotInputServer(Vector2.zero, Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, 720 * Time.deltaTime), false);
            if (Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, yaw)) < 7f)
            {
                float rise = (_visible.transform.position.y + 1.1f) - (transform.position.y + 1.35f);
                _actor.PerformSurvivorRayServer(time, -Mathf.Atan2(rise, Mathf.Max(.1f, distance)) * Mathf.Rad2Deg);
            }
            return true;
        }

        // ------------------------------------------------------------------ the 360 Deal

        // Down, carried or at a table. Down: crawl away from him, or toward someone who can help once he has gone. Carried:
        // kick and struggle the whole way. At the table: nothing to do but wait.
        private void DealtTick()
        {
            if (_actor.IsCarried)
            {
                _route.Clear();
                _actor.SetBotInputServer(new Vector2(Mathf.Sin(Time.time * 7f), 1f), transform.eulerAngles.y, false);
                Plan = SurvivorPlan.Down; return;
            }
            if (!_actor.IsDowned || _actor.IsFalling) { _route.Clear(); Plan = SurvivorPlan.Down; return; }
            Plan = SurvivorPlan.Down;
            if (Time.time < _decisionAt && _route.HasRoute && !_route.Reached) { _route.Tick(false); return; }
            _decisionAt = Time.time + 1.5f;
            Vector3 here = transform.position, goal = here;
            bool hunterNear = Known(6f) && ThreatDistance < 14f;
            if (hunterNear)
            {
                Vector3 away = here - _threat; away.y = 0;
                if (away.sqrMagnitude > .01f && NavMesh.SamplePosition(here + away.normalized * 4f, out var hit, 2f, NavMesh.AllAreas)) goal = hit.position;
            }
            else
            {
                float best = 30f;
                foreach (var other in NetworkPlayerCharacter.MechanicsActors)
                {
                    if (other == null || other == _actor || !other.IsFreeGuest || other.IsHidden.Value) continue;
                    float d = SurvivorTacticsRules.Flat(other.transform.position, here);
                    if (d < best) { best = d; goal = other.transform.position; }
                }
            }
            if (SurvivorTacticsRules.Flat(goal, here) < 1f || !_route.SetDestination(goal)) { _route.Stop(); return; }
            _route.Tick(false);
        }

        // Signed the deal: stick close to a guest the way a teammate would, and once Diddy is near, trip them, lock the
        // closet they're hiding in, or leave baby oil in their path.
        private NetworkPlayerCharacter _mark;
        private float _decoyTryAt;
        // Shadowing the mark (SurvivorTacticsRules.TraitorStance): where and when it last moved, and the strike's clock.
        private Vector3 _markLast;
        private float _markMovedAt, _strikeStarted = -1f, _strikeAgainAt;
        private bool _steppingBack;

        private void TraitorTick()
        {
            Plan = SurvivorPlan.Traitor;
            if (_actor.ActionBusy || _actor.IsKnockedDown) { _route.Stop(); return; }
            if (Time.time >= _decisionAt || _mark == null || !_mark.IsFreeGuest)
            {
                _decisionAt = Time.time + 2f;
                var was = _mark;
                // However far: a traitor loafing about at Diddy's side while the last guests run the receipts is wasted.
                _mark = null; float best = float.PositiveInfinity;
                foreach (var g in NetworkPlayerCharacter.MechanicsActors)
                {
                    // Hidden guests count: their closet can be locked.
                    if (g == null || g == _actor || !g.IsFreeGuest) continue;
                    // One they couldn't get to a moment ago (up somewhere nothing leads to) is left for the next nearest.
                    if (g == _markOutOfReach && Time.time < _markOutOfReachUntil) continue;
                    float d = SurvivorTacticsRules.Apart(g.transform.position, transform.position);
                    if (d < best) { best = d; _mark = g; }
                }
                if (_mark != was && _mark != null) { _markLast = _mark.transform.position; _markMovedAt = Time.time; _strikeStarted = -1f; }
            }
            // Strike when he's close enough for the tip-off to bring him, or when they're carrying a receipt to leak.
            bool diddyNear = _hunter && _hunter.IsAlive.Value && SurvivorTacticsRules.Flat(_hunter.transform.position, transform.position) < 35f;
            if (_mark != null && (_mark.CarriedReceipt.Value >= 0 || _mark.UploadProgress.Value > 0f)) diddyNear = true;
            if (_mark == null)
            {
                // Nobody to shadow: hang about near him.
                if (_hunter && SurvivorTacticsRules.Flat(_hunter.transform.position, transform.position) > 6f && _route.SetDestination(_hunter.transform.position)) _route.Tick(false);
                else _route.Stop();
                return;
            }
            float distance = SurvivorTacticsRules.Apart(_mark.transform.position, transform.position);
            // A guest who has stopped (not to upload or hide) gets room: standing at their elbow pins them in a tight spot.
            if (SurvivorTacticsRules.Flat(_mark.transform.position, _markLast) > .75f) { _markLast = _mark.transform.position; _markMovedAt = Time.time; }
            bool markStill = Time.time - _markMovedAt > SurvivorTacticsRules.TraitorStillSeconds && _mark.UploadProgress.Value <= 0f && !_mark.IsHidden.Value;
            bool strike = diddyNear && Time.time >= _strikeAgainAt && _actor.TraitorReadyFor(_mark);
            if (!strike) _strikeStarted = -1f;
            var stance = SurvivorTacticsRules.TraitorStance(distance, strike, markStill, _steppingBack);
            _steppingBack = stance == SurvivorTacticsRules.TraitorMove.StepBack;
            switch (stance)
            {
                case SurvivorTacticsRules.TraitorMove.Strike:
                {
                    // Right up to them, do it, and back off (or give up after a few seconds of chasing).
                    if (_strikeStarted < 0f) _strikeStarted = Time.time;
                    if (Time.time - _strikeStarted > SurvivorTacticsRules.TraitorStrikeSeconds) { _strikeAgainAt = Time.time + SurvivorTacticsRules.TraitorStrikeRest; _route.Stop(); return; }
                    float reach = _mark.IsHidden.Value ? SurvivorTacticsRules.TraitorLockReach : SurvivorTacticsRules.TraitorTripReach;
                    if (distance > reach) { if (_route.SetDestination(_mark.transform.position)) _route.Tick(true); return; }
                    _route.Stop();
                    Vector3 delta = _mark.transform.position - transform.position; delta.y = 0;
                    float yaw = delta.sqrMagnitude > .01f ? Quaternion.LookRotation(delta).eulerAngles.y : transform.eulerAngles.y;
                    _actor.SetBotInputServer(Vector2.zero, Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, 540 * Time.deltaTime), false);
                    if (Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, yaw)) < 25f && _actor.TryTraitorDirtyWorkServer())
                    { _strikeAgainAt = Time.time + 2f; _strikeStarted = -1f; }
                    return;
                }
                case SurvivorTacticsRules.TraitorMove.Hold:
                    // A quiet slick where a guest on the move will run back through it (never on one stood still in a nook).
                    if (diddyNear && !markStill && distance < 6f && !_mark.IsHidden.Value && _mark.ServerPlanarSpeed > 1.5f && _actor.TraitorOil.Value > 0)
                        _actor.TryTraitorOilServer();
                    _route.Stop();
                    return;
                default:
                {
                    // To the stand-off distance on our side of them; hurrying when they pull away or he's about.
                    Vector3 away = transform.position - _mark.transform.position; away.y = 0;
                    Vector3 goal = _mark.transform.position + (away.sqrMagnitude > .01f ? away.normalized : -_mark.transform.forward) * SurvivorTacticsRules.TraitorStandOff(markStill);
                    // The stand-off spot can be off the floor (through a wall, over a balcony rail): then to the mark itself.
                    if (_route.SetDestination(goal) || _route.SetDestination(_mark.transform.position)) { _markNoWaySince = -1f; _route.Tick(distance > 8f || diddyNear); }
                    else
                    {
                        _route.Stop();
                        // No way to them at all for a few seconds: shadow someone else for a while instead of standing here.
                        if (_markNoWaySince < 0f) _markNoWaySince = Time.time;
                        else if (Time.time - _markNoWaySince > 4f)
                        { _markOutOfReach = _mark; _markOutOfReachUntil = Time.time + 30f; _markNoWaySince = -1f; _mark = null; _decisionAt = 0f; }
                    }
                    return;
                }
            }
        }

        // He has a guest over his shoulder and can't swing: close in with a bat, a ray gun or the air horn and knock them
        // loose. Anything else (no weapon, too far) leaves it to the rest of the brain.
        private bool InterfereTick()
        {
            if (!_visible || !_visible.IsCarryingGuest || _visible.IsStunned.Value) return false;
            bool armed = _actor.HasMeleeWeapon || _actor.FreezeCharges.Value > 0 || (_actor.HeldGadget.Value == Gadget.AirHorn && _actor.GadgetReadyServer);
            float distance = SurvivorTacticsRules.Flat(_visible.transform.position, transform.position);
            if (!armed || distance > 18f) return false;
            Plan = SurvivorPlan.Interfere;
            if (_actor.ActionBusy) { _route.Stop(); return true; }
            if (_actor.GadgetReadyServer && AimGadget()) return true;
            if (_actor.FreezeCharges.Value > 0 && AimRay()) return true;
            if (CloseQuarters()) return true;
            if (_route.SetDestination(_visible.transform.position)) _route.Tick(false);
            return true;
        }

        // Diddy right on top of a teammate (BotKitRules.ShouldSaveMate) and not turned our way: freeze or slow him from here
        // with a found ray, or, bat in hand, run in and hit him from behind before his swing lands. True while acting on it.
        public int TeamSaves { get; private set; }
        private float _saveCountedAt = -100f;

        private bool TeamSaveTick()
        {
            if (_visible.IsStunned.Value || _visible.FrozenRemaining.Value > 0f || _visible.IsCarryingGuest) return false;
            bool ray = (_actor.FreezeCharges.Value > 0 && _actor.FreezeFireCooldown.Value <= 0f) || (_actor.TimeCharges.Value > 0 && _actor.TimeFireCooldown.Value <= 0f);
            if (!ray && !_actor.HasMeleeWeapon) return false;
            Vector3 him = _visible.transform.position;
            float toUs = SurvivorTacticsRules.Flat(him, transform.position);
            NetworkPlayerCharacter mate = null; float gap = float.PositiveInfinity;
            foreach (var other in NetworkPlayerCharacter.MechanicsActors)
            {
                if (other == null || other == _actor || !other.IsFreeGuest || other.IsHidden.Value) continue;
                float d = SurvivorTacticsRules.Flat(other.transform.position, him);
                if (d < gap) { gap = d; mate = other; }
            }
            if (mate == null) return false;
            Vector3 toUsDir = transform.position - him; toUsDir.y = 0f;
            bool facingUs = toUsDir.sqrMagnitude > .01f && Vector3.Dot(_visible.transform.forward, toUsDir.normalized) > .5f;
            if (!BotKitRules.ShouldSaveMate(gap, toUs, facingUs, _actor.CarriedReceipt.Value >= 0)) return false;
            if (!(ray && AimRay()))
            {
                if (!_actor.HasMeleeWeapon || toUs > BotKitRules.SaveBatReach) return false;
                if (!CloseQuarters() && _route.SetDestination(him)) _route.Tick(false);
            }
            Plan = SurvivorPlan.Interfere;
            _actor.SetCrouchServer(false);
            if (Time.time - _saveCountedAt > 6f) { TeamSaves++; _saveCountedAt = Time.time; }
            return true;
        }

        // A teammate at a table or on the floor: go and get them, if we're the nearest one on our feet and he isn't standing
        // over them. A contract about to run out is worth more of a risk.
        private bool RescueTick(MatchStateNetwork match)
        {
            NetworkPlayerCharacter target = null; Vector3 at = default; float bestScore = float.NegativeInfinity;
            foreach (var other in NetworkPlayerCharacter.MechanicsActors)
            {
                if (other == null || other == _actor || !other.IsSpawned || !other.IsAlive.Value || !(other.IsTabled || (other.IsDowned && !other.IsFalling))) continue;
                Vector3 spot = other.IsTabled ? match.DealTables[Mathf.Clamp(other.DealTable, 0, match.DealTables.Count - 1)].position : other.transform.position;
                float mine = SurvivorTacticsRules.Flat(spot, transform.position);
                // Downs are announced; a table is only known to a guest close enough to have seen or heard it.
                if (mine > (other.IsTabled ? DealRules.BotRescueTableReach : 40f)) continue;
                float left = other.DealRemaining;
                bool urgent = other.IsTabled && left < 18f;
                // He is right there (and not carrying anyone): only worth it at the last moment.
                bool guarded = _hunter && _hunter.IsAlive.Value && !_hunter.IsCarryingGuest && Known(5f) && SurvivorTacticsRules.Flat(_threat, spot) < (urgent ? 5f : 11f);
                if (guarded) continue;
                // Leave it to whoever is closer, unless time is running out.
                bool closer = false;
                foreach (var mate in NetworkPlayerCharacter.MechanicsActors)
                    if (mate != null && mate != _actor && mate != other && mate.IsFreeGuest && mate.IsBot.Value &&
                        SurvivorTacticsRules.Flat(spot, mate.transform.position) + 4f < mine) { closer = true; break; }
                if (closer && !urgent) continue;
                float score = (other.IsTabled ? 40f : 30f) - mine * .5f + (urgent ? 25f : 0f);
                if (score > bestScore) { bestScore = score; target = other; at = spot; }
            }
            if (target == null) return false;
            Plan = SurvivorPlan.Rescue;
            _actor.SetCrouchServer(false);
            if (target.IsTabled ? _actor.TryFreeFromTableServer(target) : _actor.TryHelpUpServer(target)) { _route.Stop(); return true; }
            if (!_route.SetDestination(at)) return false;
            _route.Tick(false);
            return true;
        }

        private bool ObjectiveTick(MatchStateNetwork match)
        {
            // He is close enough to shout the upload away, or about to arrive. With only the heartbeat to go on: felt close by
            // (nothing new is started) or closing in (whatever is under way is dropped).
            bool hunterClose = Known(4f) && ThreatDistance < (SinceSeen < 4f ? 12f : 9f);
            bool beatQuickening = BeatFelt && _beatBefore > 0f && _beatNow < BotKitRules.UploadHoldOff && _beatNow < _beatBefore - BotKitRules.BeatStep;
            bool beatSaysWait = !BotKitRules.BeatAllowsUpload(BeatFelt, _beatNow, _beatBefore);
            if (match.IsUploading(_actor))
            {
                // Hold still on the phone unless Diddy is on his way over.
                if (!hunterClose && !beatQuickening) { _route.Stop(); Plan = SurvivorPlan.Objective; return true; }
                match.CancelUploadServer(_actor);
                _decisionAt = 0;
                return false;
            }
            if (match.IsPhotographing(_actor))
            {
                // Lining up the photo: hold still unless he's coming (the flash is worth less than the phone).
                if (!hunterClose && !beatQuickening) { _route.Stop(); Plan = SurvivorPlan.Objective; return true; }
                match.CancelPhotoServer(_actor);
                _decisionAt = 0;
                return false;
            }
            if (!hunterClose && !beatSaysWait)
                for (int tip = 0; tip < 2; tip++)
                    if (match.CanUseTipLine(_actor, tip)) { match.BeginUploadServer(_actor, tip); _route.Stop(); Plan = SurvivorPlan.Objective; return true; }
            // The first photo always; a second only with him nowhere about (bots leave a full phone to the players).
            bool stack = _actor.Photos.Value == 0 || (_actor.Photos.Value == 1 && !Known(10f));
            if (!hunterClose && !beatSaysWait && stack)
                for (int i = 0; i < match.Receipts.Count; i++)
                    if (match.CanGrabReceipt(_actor, i)) { match.InteractReceiptServer(_actor, i); _route.Stop(); Plan = SurvivorPlan.Objective; _decisionAt = 0; return true; }
            return false;
        }
    }
}
