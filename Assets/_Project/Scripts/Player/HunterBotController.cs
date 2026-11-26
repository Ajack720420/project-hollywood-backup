using System.Collections.Generic;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Interaction;
using UnityEngine;

namespace ProjectHollywood.Player
{
    public enum HunterBrainState { Patrol, Investigate, Chase, ApproachDoor, Attack, Recover, Search, Carry, Guard }
    [RequireComponent(typeof(NetworkPlayerCharacter), typeof(BotPathFollower))]
    public sealed partial class HunterBotController : MonoBehaviour
    {
        // How long a fresh sighting is chased to where the survivor was heading before searching around it.
        private const float InvestigateSeconds = 7f;
        private const float SearchRadius = 9f, SearchSeconds = 18f, SpotSeconds = 6f;
        private const int SearchSpots = 4;
        private const float PatrolSweepRadius = 5f;
        // Receipts mode: every leak happens at one of two payphones, so he stands watch over one now and then.
        private const float WatchSeconds = 9f, WatchRadius = 7f, PatrolSprintDistance = 12f;
        // He watches a phone he's near, not one across the map: walking back to the same two phones every 20 s kept him off
        // the far half of the block for a whole match. ColdTrailSeconds without a sighting spaces the watches out further.
        private const float WatchReach = 55f, ColdTrailSeconds = 60f;
        // Gone cold (nobody seen for FarLeadAfterSeconds): a lead across the map is worth the walk (HunterSearchMemory
        // .ColdPathCostScale), so is a payphone up to ColdWatchReach away, and patrols favour the places guests have to come
        // to (a receipt lying about, a payphone). Before, a match could pass with him sweeping the empty half of the map while
        // the guests leaked every receipt 80 m away: every lead out there (a sweep, a leak, his own hunch) cost more than it
        // was worth.
        private const float FarLeadAfterSeconds = 55f, ColdWatchReach = 150f, HotSpotRadius = 28f, HotSpotBonus = 40f;
        private bool Cold => Time.time - _seenAt > FarLeadAfterSeconds;

        private struct Track
        {
            public Vector3 position, velocity;
            public float at, landingUntil, landingImpact;
            public LandingTracker landing;
        }
        private static readonly RaycastHit[] FloorHits = new RaycastHit[4];

        private NetworkPlayerCharacter _actor, _target;
        private BotPathFollower _route;
        private readonly HunterSearchMemory _memory = new HunterSearchMemory();
        private readonly Dictionary<NetworkPlayerCharacter, Track> _tracks = new Dictionary<NetworkPlayerCharacter, Track>();
        // Where each wounded guest has been while bleeding (BloodTrailRules), and the lead being walked to (its source and who).
        private sealed class BloodTrail { public readonly List<Vector3> points = new List<Vector3>(); public readonly List<float> times = new List<float>(); }
        private readonly Dictionary<NetworkPlayerCharacter, BloodTrail> _trails = new Dictionary<NetworkPlayerCharacter, BloodTrail>();
        private HunterLeadSource _leadSource;
        private long _leadSubject = HunterSearchMemory.NoSubject;
        /// <summary>Blood leads he has picked up this match (tests and the benchmark).</summary>
        /// <summary>The benchmark's A/B switch for blood trails (BENCH_NOBLOOD); always on in the game.</summary>
        public static bool BloodTrailsAllowed = true;
        public int BloodLeads { get; private set; }
        private readonly List<HidingSpotInteractable> _searchQueue = new List<HidingSpotInteractable>(SearchSpots);
        private UnityEngine.AI.NavMeshPath _scratch;
        private Vector3 _lastSeen, _chasePoint, _leadPoint, _searchDestination;
        private float _seenAt = -100, _senseAt, _listenAt, _patrolAt, _leadAt, _searchUntil, _spotUntil, _hunchAt;
        private float _unreachableAt = -1;
        private bool _investigating, _followingLead, _patrolling, _searchDestinationValid;
        private int _patrolIndex = -1;
        private Vector3[] _patrolPoints;
        private HidingSpotInteractable[] _patrolSpots;
        private int _watchTip = -1;
        private Vector3 _watchPost, _watchedPhone;
        private float _watchUntil = -1, _watchStarted, _nextWatchAt;
        private readonly float[] _tipWatchedAt = { -100f, -100f };
        // The last swing's target as it was when he swung, to tell a hit from a whiff once the swing is over.
        private NetworkPlayerCharacter _swungAt;
        private int _swungHealth, _swungHelmet, _whiffs;
        private float _closeInUntil = -1f;
        public HunterBrainState State { get; private set; }
        public static bool BotMatchRequested => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-botMatch") >= 0;
        private void Awake()
        {
            _actor = GetComponent<NetworkPlayerCharacter>(); _route = GetComponent<BotPathFollower>();
            _scratch = new UnityEngine.AI.NavMeshPath();
        }
        private void OnEnable()
        {
            MatchStateNetwork.RingHeard += OnRingHeard;
            MatchStateNetwork.LeakHeard += OnLeakHeard;
            MatchStateNetwork.TraitorTip += OnTraitorTip;
            MatchStateNetwork.SweepSeenServer += OnSweep;
            MatchStateNetwork.PhotoFlashServer += OnPhotoFlash;
            HidingSpotInteractable.SoundServer += OnHidingSpotSound;
        }
        private void OnDisable()
        {
            MatchStateNetwork.RingHeard -= OnRingHeard;
            MatchStateNetwork.LeakHeard -= OnLeakHeard;
            MatchStateNetwork.TraitorTip -= OnTraitorTip;
            MatchStateNetwork.SweepSeenServer -= OnSweep;
            MatchStateNetwork.PhotoFlashServer -= OnPhotoFlash;
            HidingSpotInteractable.SoundServer -= OnHidingSpotSound;
        }

        // A guest's camera flash (a photo of the evidence) lights up the room: with a clear line to it, he knows where.
        private void OnPhotoFlash(Vector3 at)
        {
            if (!Hunting || Sees(_target) || Vector3.Distance(at, transform.position) > ReceiptRules.FlashSeenRange * SoloMatch.Tuning.hunterSight) return;
            if (!GameplayPhysics.HasLineOfSight(transform.position + Vector3.up * 1.35f, at, transform, null)) return;
            _memory.Report(at - Vector3.up * 1.4f, HunterLeadSource.Sight, .85f, Time.time);
        }

        // A security sweep showed him the guests in the open: go for the nearest one.
        private void OnSweep(Vector3[] seen)
        {
            if (!Hunting || Sees(_target) || seen == null || seen.Length == 0) return;
            Vector3 nearest = seen[0];
            foreach (var spot in seen)
                if ((spot - transform.position).sqrMagnitude < (nearest - transform.position).sqrMagnitude) nearest = spot;
            _memory.Report(nearest, HunterLeadSource.Sight, .9f, Time.time);
        }

        // His traitor tripped someone or locked them in: the best lead there is.
        private void OnTraitorTip(Vector3 position)
        {
            if (!Hunting || Sees(_target)) return;
            _memory.Report(position, HunterLeadSource.Ring, 1f, Time.time);
        }

        private bool Hunting => _actor != null && _actor.IsSpawned && _actor.IsServer && _actor.Role.Value == PlayerRole.Hunter;

        // A ringing burner is the loudest thing on the block: go check it out.
        private void OnRingHeard(Vector3 position, float range)
        {
            if (!Hunting || Sees(_target) || Vector3.Distance(position, transform.position) > range) return;
            _memory.Report(position, HunterLeadSource.Ring, 1f, Time.time);
        }

        // A leak goes through at a payphone: the leaker was just there and is heading for the next receipt.
        private void OnLeakHeard(Vector3 phone)
        {
            if (!Hunting || Sees(_target)) return;
            // Kept a short-lived ring on purpose: as a hunch-length lead (crossing the map to every leak) he won 6 bot matches
            // out of 6.
            _memory.Report(phone, HunterLeadSource.Ring, .8f, Time.time);
        }

        // Hide/exit rustles and the periodic ping from an occupied spot: the same cues a player hunter hears.
        private void OnHidingSpotSound(HidingSpotInteractable spot, float range)
        {
            if (!Hunting || !spot) return;
            float distance = Vector3.Distance(spot.transform.position, transform.position);
            if (distance > range) return;
            // The sound comes from inside the cabinet, where collision makes a path impossible.
            // Investigate its walkable entrance, then let SearchTick search the actual hiding spot.
            Vector3 approach = spot.entryPoint ? spot.entryPoint.position : spot.transform.position;
            _memory.Report(approach, HunterLeadSource.HidingNoise, 1f - .4f * distance / range, Time.time);
        }

        private bool Sees(NetworkPlayerCharacter candidate)
        {
            if (!candidate || !candidate.IsSpawned || !candidate.IsAlive.Value || !candidate.IsLoyalGuest || candidate.IsHidden.Value || candidate.IsDealt) return false;
            Vector3 delta = candidate.transform.position - transform.position;
            // A lit flashlight carries further in the dark, and shining it on the hunter gives you away even from behind.
            bool lit = candidate.IsFlashlightOn.Value;
            float range = FlashlightRules.SightRange(lit) * SoloMatch.Tuning.hunterSight;
            // A party blackout (PartyEventRules) cuts what he can make out; a lit flashlight still shows.
            if (!lit) range *= MatchStateNetwork.SightFactor;
            // Crouched in cover (StealthRules), a guest only shows up close by.
            if (candidate.InCover.Value && !lit) range = Mathf.Max(StealthRules.CoverAlwaysSeen, range * StealthRules.CoverSightFactor);
            bool shoneOnHim = lit && FlashlightRules.InBeam(candidate.FlashlightOrigin, candidate.FlashlightDirection,
                transform.position + Vector3.up * 1.2f, candidate.FlashlightReach);
            return delta.sqrMagnitude < range * range &&
                (delta.sqrMagnitude < 4 * 4 || shoneOnHim || Vector3.Dot(transform.forward, delta.normalized) > -.25f) &&
                GameplayPhysics.HasLineOfSight(transform.position + Vector3.up * 1.35f, candidate.transform.position + Vector3.up, transform, candidate.transform) &&
                // The Feds' smoke (FedsSmokeRules) hides anyone in it or behind it.
                !(MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.SmokeBlocks(transform.position + Vector3.up * 1.35f, candidate.transform.position + Vector3.up));
        }

        private float PathLength(Vector3 destination) =>
            BotNavigationWorld.Path(transform.position, destination, _scratch, out _) ? BotNavigationWorld.Length(_scratch) : -1f;

        // The same, but somewhere he recently got stuck trying to reach counts as no way there (patrols, posts, leads).
        private float ReachableLength(Vector3 destination) => Avoided(destination) ? -1f : PathLength(destination);

        private float SprintSpeed => GameConfig.Instance != null ? GameConfig.Instance.hunterSprintSpeed : 5.25f;

        private void Update()
        {
            if (!_actor.IsSpawned || !_actor.IsServer || _actor.Role.Value != PlayerRole.Hunter ||
                (!_actor.IsBot.Value && !(_actor.IsOwner && BotMatchRequested))) return;
            if (SoloMatch.Paused || SoloMatch.Practice) return;
            _drove = false;
            Think();
            WatchProgress();
        }

        // ---------------------------------------------------------------- getting unstuck
        // The navmesh can promise a way the body can't take (a guest or a parked car in a doorway, a ledge, a gap the
        // controller won't fit), and the follower's local back-outs then replan the same route forever: a Diddy standing
        // still for minutes is a dead match. So: meaning to move for StuckSeconds without getting StuckRadius anywhere,
        // he gives up on that goal, steps off the spot, and keeps clear of it for a while.
        private const float StuckSeconds = 6f, StuckRadius = 1.5f, StepOffSeconds = 3f, AvoidSeconds = 60f, AvoidRadius = 4f;
        private bool _drove;
        // Stuck on the way to the raided gate: hold a post this far to the side of and back from the usual one.
        private Vector2 _exitShift;
        private Vector3 _stuckAnchor, _stepOff;
        private float _stuckSince = -1f, _meantToMoveFor, _stepOffUntil = -1f;
        private readonly List<(Vector3 at, float until)> _avoid = new List<(Vector3, float)>();
        /// <summary>Times he gave up on a goal he couldn't get to (tests and the benchmark).</summary>
        public int Unstucks { get; private set; }

        // Every route-following step goes through here, so the watchdog knows he meant to move this frame.
        private void Drive(bool sprint)
        {
            _route.Tick(sprint);
            if (!_route.Reached && _actor.FrozenRemaining.Value <= 0f && !_actor.ActionBusy && !_actor.IsVaulting && !_actor.IsHidden.Value) _drove = true;
        }

        private void WatchProgress()
        {
            bool pacing = _drove && Pacing();
            Vector3 moved = transform.position - _stuckAnchor; moved.y = 0f;
            if (!pacing)
            {
                if (_stuckSince < 0f || moved.sqrMagnitude > StuckRadius * StuckRadius) { ResetStuckClock(); return; }
                if (_drove) _meantToMoveFor += Time.deltaTime;
                if (_meantToMoveFor < StuckSeconds) return;
            }
            Unstuck();
            ResetStuckClock();
        }

        private void ResetStuckClock()
        {
            _stuckAnchor = transform.position; _stuckSince = Time.time; _meantToMoveFor = 0f;
            _progressGoal = Vector3.positiveInfinity; _noProgressFor = 0f;
        }

        // Moving, but getting no nearer the same goal for NoProgressSeconds of trying (backing out at a door and planning the
        // same way back in, round and round a few metres apart): the radius check above never fires on that.
        private const float NoProgressSeconds = 18f, ProgressNeeded = 3f;
        private Vector3 _progressGoal = Vector3.positiveInfinity;
        private float _bestToGoal, _noProgressFor;

        private bool Pacing()
        {
            Vector3 goal = _route.Destination;
            float toGoal = SurvivorTacticsRules.Flat(transform.position, goal);
            if (!(SurvivorTacticsRules.Flat(goal, _progressGoal) <= 4f) || toGoal < _bestToGoal - ProgressNeeded)
            { _progressGoal = goal; _bestToGoal = toGoal; _noProgressFor = 0f; return false; }
            _noProgressFor += Time.deltaTime;
            return _noProgressFor > NoProgressSeconds;
        }

        private void Unstuck()
        {
            Unstucks++;
            _footing.Suspect();
            Vector3 goal = _route.Destination;
            SessionController.Instance?.WriteTelemetry($"HUNTER_UNSTUCK state={State} position={transform.position} goal={goal} pacing={_noProgressFor > NoProgressSeconds}");
            Avoid(goal); Avoid(transform.position);
            // Drop whatever he was walking to (but not when he last saw someone: that drives his X-ray and his hunches).
            _target = null;
            _investigating = false;
            if (_followingLead) { _memory.Resolve(_leadPoint, HunterSearchMemory.MergeRadius); _followingLead = false; }
            if (_searchQueue.Count > 0) NextSpot();
            if (_watchTip >= 0) EndWatch();
            _plantSpot = null; _nextPlantLook = Time.time + 8f;
            _guardUntil = -1f; _dealTable = -1;
            if (_patrolIndex >= 0) _memory.MarkVisited(_patrolIndex, Time.time);
            _patrolling = false; _patrolAt = 0f;
            _exitShift = new Vector2(Random.Range(-3f, 3f), Random.Range(0f, 2f));
            _route.Clear();
            // Wedged where no walk gets him out (a lunge carried him up onto a porch rail, off the walkable ground: he stood
            // there for the rest of a match): after a few goes on the same spot, put him back on the nearest walkable ground.
            _unstuckRepeats = SurvivorTacticsRules.Flat(transform.position, _lastUnstuck) < 2f ? _unstuckRepeats + 1 : 0;
            _lastUnstuck = transform.position;
            if (_unstuckRepeats >= RescueAfterRepeats && RescueWarp()) { _unstuckRepeats = 0; _stepOffUntil = -1f; return; }
            // A few seconds' walk off this spot, away from the way he was trying to go, before picking something new.
            _stepOffUntil = PickStepOff(goal) ? Time.time + StepOffSeconds : -1f;
        }

        private const int RescueAfterRepeats = 1;
        private int _unstuckRepeats;
        private Vector3 _lastUnstuck = Vector3.positiveInfinity;
        /// <summary>Times he had to be put back on walkable ground (tests and the benchmark).</summary>
        public int Rescues { get; private set; }

        private bool RescueWarp()
        {
            Vector3 here = transform.position;
            // Off the navmesh: the nearest point on it. On it but boxed in: a nearby point with a way on from it.
            if (UnityEngine.AI.NavMesh.SamplePosition(here, out var hit, 5f, UnityEngine.AI.NavMesh.AllAreas) && SurvivorTacticsRules.Flat(hit.position, here) + Mathf.Abs(hit.position.y - here.y) > .6f)
                return Warp(hit.position);
            for (int i = 0; i < 8; i++)
            {
                Vector3 wish = here + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * 3f;
                if (!UnityEngine.AI.NavMesh.SamplePosition(wish, out var near, 1.5f, UnityEngine.AI.NavMesh.AllAreas) || Mathf.Abs(near.position.y - here.y) > 2f) continue;
                if (!GameplayPhysics.CanOccupy(near.position, 1.8f, .34f, transform)) continue;
                return Warp(near.position);
            }
            return false;
        }

        private bool Warp(Vector3 to)
        {
            SessionController.Instance?.WriteTelemetry($"HUNTER_RESCUED from={transform.position} to={to}");
            _actor.TeleportServer(to + Vector3.up * .05f, transform.eulerAngles.y);
            Rescues++;
            return true;
        }

        private void Avoid(Vector3 at)
        {
            _avoid.RemoveAll(a => Time.time >= a.until);
            _avoid.Add((at, Time.time + AvoidSeconds));
        }

        /// <summary>Is this point near somewhere he recently couldn't get to?</summary>
        private bool Avoided(Vector3 point)
        {
            for (int i = 0; i < _avoid.Count; i++)
                if (Time.time < _avoid[i].until && SurvivorTacticsRules.Flat(point, _avoid[i].at) < AvoidRadius) return true;
            return false;
        }

        private bool PickStepOff(Vector3 blockedGoal)
        {
            Vector3 away = transform.position - blockedGoal; away.y = 0f;
            Vector3 baseDir = away.sqrMagnitude > .01f ? away.normalized : -transform.forward;
            float[] turns = { 0f, 50f, -50f, 100f, -100f, 150f, -150f };
            float start = Random.value < .5f ? 1f : -1f;
            foreach (float turn in turns)
            {
                Vector3 dir = Quaternion.Euler(0f, turn * start, 0f) * baseDir;
                Vector3 wish = transform.position + dir * Random.Range(4f, 7f);
                if (!UnityEngine.AI.NavMesh.SamplePosition(wish, out var hit, 2f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                if (Mathf.Abs(hit.position.y - transform.position.y) > 1.2f) continue;
                float length = PathLength(hit.position);
                if (length < 2f || length > 14f) continue;
                _stepOff = hit.position;
                return true;
            }
            return false;
        }

        // Walking off a spot he got stuck on. Anyone in sight ends it early.
        private bool StepOffTick()
        {
            if (_stepOffUntil < 0f) return false;
            if (Time.time >= _stepOffUntil || Sees(_target) || SurvivorTacticsRules.Flat(transform.position, _stepOff) < 1f || !_route.SetDestination(_stepOff))
            { _stepOffUntil = -1f; _route.Clear(); return false; }
            State = HunterBrainState.Recover;
            Drive(false);
            return true;
        }

        private void Think()
        {
            if (!_actor.CanActServer) { _route.Stop(); return; }
            if (Time.time >= _senseAt) Sense();
            if (_actor.ActionBusy) { State = HunterBrainState.Attack; _route.Stop(); return; }
            if (SwitchTick()) return;
            // Up on something the navmesh doesn't cover (a lunge carried him onto a bed), or on a part of it nothing leads
            // off: back onto the map before anything else.
            if (FootingTick()) return;
            if (StepOffTick()) return;
            if (DealTick(MatchStateNetwork.Instance)) return;
            // The Blackout Shades nearby and nobody in sight: go and pick them up.
            var shadesMatch = MatchStateNetwork.Instance;
            if (shadesMatch != null && shadesMatch.ShadesOut.Value && !_actor.HasShades.Value && !Sees(_target) && !Avoided(shadesMatch.ShadesAt.Value) &&
                Vector3.Distance(shadesMatch.ShadesAt.Value, transform.position) < 30f && _route.SetDestination(shadesMatch.ShadesAt.Value))
            { Drive(true); return; }
            // His power case (DiddyPowerSetRules) within reach and nobody in sight: go and open it.
            if (shadesMatch != null && shadesMatch.PowerCase.Value != DiddyPower.None && !Sees(_target) && !Avoided(shadesMatch.PowerCaseAt.Value) &&
                Vector3.Distance(shadesMatch.PowerCaseAt.Value, transform.position) < PowerCaseDetour && _route.SetDestination(shadesMatch.PowerCaseAt.Value))
            { Drive(true); return; }
            // The camp generator (Cristal Lake) within reach and nobody in sight: go and cut the power (the guests are slow in
            // the dark, he isn't).
            var generator = GeneratorInteractable.Instance;
            // (Not in the middle of the party's own blackout: cutting the power then wastes it.)
            if (generator != null && generator.CanCutNow && !Sees(_target) && !Avoided(generator.UsePoint) &&
                !(MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.PartyEventOn(PartyEvent.Blackout)) &&
                Vector3.Distance(generator.UsePoint, transform.position) < GeneratorDetour)
            {
                if (generator.CanInteract(_actor)) { generator.InteractServer(_actor); _route.Clear(); return; }
                if (_route.SetDestination(generator.UsePoint)) { Drive(true); return; }
            }
            if (BottlePickupTick()) return;
            if (_swungAt != null)
            {
                bool landed = !_swungAt.IsAlive.Value || _swungAt.Health.Value < _swungHealth || _swungAt.HelmetCharges.Value < _swungHelmet;
                _whiffs = landed ? 0 : _whiffs + 1; _swungAt = null;
            }
            var match = MatchStateNetwork.Instance;
            if (match != null && match.ReceiptMode.Value)
                for (int i = 0; i < match.Receipts.Count; i++)
                    if (match.CanGrabReceipt(_actor, i)) { match.InteractReceiptServer(_actor, i); break; }
            bool visible = Sees(_target);
            bool sprint = false;
            // Raid: the way out is all that matters. Only a guest near it is worth leaving the gate for.
            bool raid = match != null && match.ReceiptMode.Value && match.DiddysBreach >= 0;
            if (raid && visible && !NearAKnownExit(match, _target.transform.position)) visible = false;
            if (!visible) _closeSince = -1f;
            // Working at a guest who is up on something (PerchedTick) only goes on while it is that guest, still in view.
            if (_perchedSince >= 0f && (_perchedOn != _target || Time.time - _perchTouchedAt > 1.5f)) EndPerch();
            if (raid && !visible)
            {
                GuardExit(match, out bool guardSprint, out bool holding);
                if (!holding) Drive(guardSprint);
                return;
            }
            if (visible)
            {
                _investigating = true; _followingLead = false; _patrolling = false; _searchQueue.Clear(); _investigateBlockedAt = -1f;
                Vector3 delta = _target.transform.position - transform.position; delta.y = 0;
                float distance = delta.magnitude;
                float facing = distance > .01f ? Vector3.Dot(transform.forward, delta / distance) : 1;
                if (distance < ReceiptRules.ShoutRange - .5f && _actor.ShoutReady && (_target.CarriedReceipt.Value >= 0 || _target.UploadProgress.Value > 0f || distance > 3f))
                    _actor.PerformShoutServer();
                // After halftime, a guest pulling away gets the pink cocaine.
                if (distance > 7f && !_actor.PinkUsed.Value && match != null && match.PinkOpen) _actor.TryPinkServer();
                // Swing only with a clear line for the axe: a payphone or tree between them eats every swing, so walk round it.
                // Two whiffs in a row (the lunge stopped short) and he spends a moment closing right in before the next one.
                if (distance > CombatAimRules.BotSwingDistance + 1.5f) { _whiffs = 0; _closeInUntil = -1f; }
                if (_whiffs >= 2) { _whiffs = 0; _closeInUntil = Time.time + 2.5f; }
                // (A guest up on something can't be closed right in on: he gets as near as the ground beside them goes.)
                bool perched = _perchedSince >= 0f;
                if (perched) _perchTouchedAt = Time.time;
                float swingFrom = Time.time >= _closeInUntil ? CombatAimRules.BotSwingDistance : perched ? BotKitRules.PerchAxeReach + .3f : CombatAimRules.BotCloseSwingDistance;
                bool close = distance < CombatAimRules.BotSwingDistance;
                // The oil gun first (BotKitRules.StreamMin, PullBeforeSwing): it reaches down to just past the axe lunge, and a
                // guest beyond the lunge who is running off gets pulled in with a stream rather than swung at.
                float awaySpeed = Vector3.Dot(CurrentVelocity(_target), delta / Mathf.Max(distance, .01f));
                float pitch = 0f;
                bool inGunBand = SoloMatch.Tuning.hunterUsesOilGun && distance > BotKitRules.StreamMin && distance < OilArsenalRules.Range - 2f &&
                    _actor.OilGunPressure.Value > 0;
                bool lineOpen = inGunBand && _actor.HasOpenOilLineTo(_target, out pitch);
                bool rested = BotKitRules.StreamReady(Time.time - _streamAt, SoloMatch.Tuning.hunterOilRest);
                bool gunLine = lineOpen && rested && !_target.IsOilSliding.Value && _actor.OilFireCooldown.Value <= 1f;
                bool gunNow = gunLine && facing > BotKitRules.StreamTurn && _actor.OilFireCooldown.Value <= 0;
                if (inGunBand) NoteGunWindow(lineOpen, rested, gunNow);
                LoopTick(distance, delta);
                bool pullFirst = gunNow && BotKitRules.PullBeforeSwing(distance, awaySpeed);
                // As far above or below him as the blade itself reaches (BotKitRules.SwingHeightGap): a guest stood on a table
                // or a car bonnet is in it, and he used to stand under them without swinging.
                if (!pullFirst && distance < swingFrom && Mathf.Abs(_target.transform.position.y - transform.position.y) < BotKitRules.SwingHeightGap &&
                    GameplayPhysics.HasLineOfSight(transform.position + Vector3.up * .9f, _target.transform.position + Vector3.up * .9f, transform, _target.transform))
                {
                    // Swinging at them up there all this while and they are still up there: it isn't going to work.
                    if (perched && Time.time - _perchedSince > PerchSwingLimit) { LeavePerched(); return; }
                    // Keep running at them while the swing winds up, as a player does: stopping to square up hands a 6 m/s
                    // guest the gap, and the lunge carries the axe in.
                    State = HunterBrainState.Attack;
                    if (distance > 1.3f && !perched && _route.SetDestination(_target.transform.position)) _route.Tick(true);
                    else
                    {
                        float yaw = Quaternion.LookRotation(delta.sqrMagnitude > .01f ? delta : transform.forward).eulerAngles.y;
                        _actor.SetBotInputServer(Vector2.zero, Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, 300 * Time.deltaTime), false);
                    }
                    if (facing > .7f)
                    {
                        State = HunterBrainState.Attack;
                        _swungAt = _target; _swungHealth = _target.Health.Value; _swungHelmet = _target.HelmetCharges.Value;
                        _actor.PerformPrimaryAttackServer();
                        if (!_actor.ActionBusy) _swungAt = null;
                    }
                    return;
                }
                // Straight ahead and not getting away fast enough: the oil rush floors them for the swing.
                if (RushTick(distance, delta, facing, swingFrom)) return;
                // A guest out of reach but in range of the oil gun: square up and pull them in, as a player would. A turn of up
                // to a right angle is a blink at his turning speed. The line is tested toward the guest, not along the way he
                // faces: tested along his facing, it was only clear when he already had them dead ahead, so he hardly ever fired.
                if (gunNow)
                {
                    if (facing > .985f)
                    {
                        // With the switch, queue a burst instead (SwitchTick aims and fires it); with the spray, fan it at a
                        // guest a single stream would likely miss.
                        if (StartSwitch(distance, swingFrom)) return;
                        float cross = Vector3.Dot(CurrentVelocity(_target), Vector3.Cross(Vector3.up, delta / distance));
                        bool wide = KitReady && BotKitRules.PreferSpray(_actor.SprayUnlocked, _actor.OilSprayCooldown.Value, _actor.OilGunPressure.Value, distance, cross);
                        // Aimed at them, as a player's crosshair aims (yaw offset): the last few degrees of the turn along
                        // his facing missed a guest 7 m out by about a metre, outside the near-miss band.
                        float aimYaw = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
                        _actor.PerformOilGunServer(pitch, wide, Mathf.DeltaAngle(transform.eulerAngles.y, aimYaw));
                        if (_actor.ActionBusy) { Streams++; _streamAt = Time.time; if (wide) { Sprays++; _kitAt = Time.time; } _route.Stop(); return; }
                    }
                    else
                    {
                        State = HunterBrainState.Chase;
                        float aim = Quaternion.LookRotation(delta).eulerAngles.y;
                        _actor.SetBotInputServer(Vector2.zero, Mathf.MoveTowardsAngle(transform.eulerAngles.y, aim, 720 * Time.deltaTime), false);
                        return;
                    }
                }
                // Close quarters: a slip trap poured where they're about to run (BotKitRules.ChaseTrapSpot). Pouring is instant,
                // so the chase goes on below in the same moment.
                ChaseTrapTick(match);
                // Getting away, and the oil gun no use: a baby-oil bottle lobbed where they're about to be.
                if (BottleTick(distance, delta, gunLine)) return;
                State = HunterBrainState.Chase;
                // Cut the corner they are running for (Sense only predicts a walkable point, else their position); up close,
                // go straight for them.
                Vector3 chase = close ? _target.transform.position : _chasePoint;
                bool way;
                if (!perched) way = _route.SetDestination(chase);
                else
                {
                    // Already working at them up there: look for a way to them again now and then, without throwing away
                    // the route to the ground beside them each time there still isn't one.
                    way = false;
                    if (Time.time >= _perchRetestAt) { _perchRetestAt = Time.time + 1f; way = PathLength(chase) >= 0f && _route.SetDestination(chase, true); }
                }
                if (way) EndPerch();
                else
                {
                    if (_unreachableAt < 0) _unreachableAt = Time.time;
                    // No way to them for a moment, and they are right there: up on something. He used to give them up here
                    // and walk off; now he gets at them from the ground beside it, or with the oil gun (PerchedTick).
                    if (Time.time - _unreachableAt > PerchAfter && PerchedTick(distance, delta)) return;
                }
                // Flat out for as long as the guest is in sight: inside four metres is exactly where a walk gave them the gap
                // (the swing branch above takes over once he is in reach).
                sprint = true;
            }
            else if (_investigating)
            {
                State = HunterBrainState.Investigate; _patrolling = false;
                // No way to where they were last seen (they dropped out of sight while up on something): he used to stand
                // looking at it until the trail went cold. The search starts from here instead.
                if (_route.SetDestination(_chasePoint)) _investigateBlockedAt = -1f;
                else if (_investigateBlockedAt < 0f) _investigateBlockedAt = Time.time;
                bool noWay = _investigateBlockedAt >= 0f && Time.time - _investigateBlockedAt > .75f;
                float remaining = Vector3.Distance(transform.position, _chasePoint);
                // Search where they vanished once there, or when the trail has gone cold on the way.
                if (remaining < 1.2f || (_route.Reached && remaining < 2.5f) || Time.time - _seenAt >= InvestigateSeconds || noWay)
                {
                    // This search covers their last sighting; only fresh sounds should bring the hunter back.
                    _investigating = false; _investigateBlockedAt = -1f;
                    PourWhereTheyVanished();
                    if (_target) _memory.Forget((long)_target.NetworkObjectId);
                    BeginSearch(_chasePoint, CurrentVelocity(_target));
                }
                sprint = remaining > 6;
            }
            else if (SearchTick())
            {
                State = HunterBrainState.Search; _patrolling = false;
            }
            else if (FollowLead(out bool farLead))
            {
                State = HunterBrainState.Investigate; _patrolling = false;
                sprint = farLead;
            }
            else
            {
                State = HunterBrainState.Patrol;
                // A trap in hand and somewhere guests must go uncovered: plant it before settling to watch a phone.
                if (PlantTrap(match)) { _patrolling = false; sprint = true; }
                else if (WatchTipLine(match, out bool watchSprint, out bool standing))
                {
                    _patrolling = false;
                    if (standing) return;
                    sprint = watchSprint;
                }
                else
                {
                    Patrol();
                    sprint = SoloMatch.Tuning.hunterPatrolSprint && _patrolIndex >= 0 &&
                        Vector3.Distance(transform.position, _patrolPoints[_patrolIndex]) > PatrolSprintDistance;
                }
            }
            Drive(sprint);
            if (_route.Recovering) State = HunterBrainState.Recover;
            else if (_route.CrossingDoor) State = HunterBrainState.ApproachDoor;
        }

        // ---------------------------------------------------------------- the 360 Deal
        // Carrying a guest: straight to the nearest free table and sit them down, then hang around it a little. A guest down
        // on the floor gets picked up, unless one on their feet is close enough to swing at first.
        private const float GuardSeconds = 7f, GuardRadius = 6f, PickUpReach = 40f;
        private int _dealTable = -1;
        private float _guardUntil = -1f, _guardMoveAt;
        private Vector3 _guardPoint;

        // A carry that gets nowhere writes its table off for a while: the navmesh can call a table reachable that the ground
        // doesn't let him reach (a bench match on Cristal Lake held him 9 m short of the VIP clearing's table for 200 s with a
        // guest on his shoulder, the stuck watchdog warping him back to the same spot 28 times). He takes the next table in
        // carrying reach, or, with none, puts them down and finishes them where they lie, as when no table was near at all.
        private const float CarryStallSeconds = 8f, TableWriteOffSeconds = 60f, CarryProgress = 1.5f;
        private readonly Dictionary<int, float> _tableWrittenOffUntil = new Dictionary<int, float>();
        private int _carryTable = -1;
        private float _carryBest, _carryProgressAt, _carryCheckAt;
        /// <summary>Carries written off as getting nowhere (tests and the benchmark).</summary>
        public int CarryStalls { get; private set; }
        private bool TableWrittenOff(int table) => _tableWrittenOffUntil.TryGetValue(table, out float until) && Time.time < until;

        // Is this carry still getting closer to its table (path length, checked once a second)? False once it has not for
        // CarryStallSeconds: the table is then written off.
        private bool CarryMoving(int table, Vector3 tablePosition)
        {
            if (_carryTable != table) { _carryTable = table; _carryBest = float.PositiveInfinity; _carryProgressAt = Time.time; _carryCheckAt = 0f; }
            if (Time.time < _carryCheckAt) return true;
            _carryCheckAt = Time.time + 1f;
            float remaining = PathLength(tablePosition);
            if (remaining < 0f) remaining = Vector3.Distance(transform.position, tablePosition);
            if (remaining < _carryBest - CarryProgress) { _carryBest = remaining; _carryProgressAt = Time.time; return true; }
            return Time.time - _carryProgressAt < CarryStallSeconds;
        }

        private bool DealTick(MatchStateNetwork match)
        {
            if (match == null || !match.DealActive) { _dealTable = -1; return false; }
            if (_actor.IsCarryingGuest)
            {
                State = HunterBrainState.Carry;
                int table = match.NearestFreeTable(transform.position, DealRules.TableRange - .3f);
                if (table >= 0 && _actor.TryPlaceOnTableServer(table))
                {
                    _guardUntil = Time.time + GuardSeconds * SoloMatch.Tuning.hunterDealGuard; _guardPoint = match.DealTables[table].position; _dealTable = -1;
                    _route.Clear(); return true;
                }
                if (_dealTable < 0 || !match.TableFree(_dealTable) || TableWrittenOff(_dealTable)) _dealTable = ClosestTable(match, DealRules.BotCarryReach * 2f);
                if (_dealTable < 0) { _actor.DropCarriedGuestServer(false); _weighedGuest = ulong.MaxValue; return false; }
                if (!CarryMoving(_dealTable, match.DealTables[_dealTable].position))
                {
                    _tableWrittenOffUntil[_dealTable] = Time.time + TableWriteOffSeconds;
                    CarryStalls++;
                    SessionController.Instance?.WriteTelemetry($"HUNTER_CARRY_STALLED table={match.TableLabel(_dealTable)} at={transform.position}");
                    _dealTable = -1; _carryTable = -1;
                    return true;
                }
                if (!_route.SetDestination(match.DealTables[_dealTable].position)) { _dealTable = -1; return true; }
                Drive(true);
                return true;
            }
            _dealTable = -1; _carryTable = -1;
            bool fight = Sees(_target) && Vector3.Distance(_target.transform.position, transform.position) < 7f;
            if (!fight)
            {
                NetworkPlayerCharacter downed = null; float best = PickUpReach;
                foreach (var guest in NetworkPlayerCharacter.MechanicsActors)
                {
                    if (guest == null || !guest.IsSpawned || !guest.IsDowned || guest.IsFalling) continue;
                    float d = Vector3.Distance(guest.transform.position, transform.position);
                    if (d < best) { best = d; downed = guest; }
                }
                if (downed != null)
                {
                    State = HunterBrainState.Carry;
                    // Close but on the far side of a wall: walk round to them (a swing or a pick-up can't reach through it).
                    if (best <= DealRules.PickUpRange - .2f && _actor.HasClearReachTo(downed))
                    {
                        if (OfferDeal(match, downed) && _actor.TryPickUpGuestServer(downed)) { _route.Clear(); return true; }
                        // No table within carrying distance, or he's had his signature: finish them where they lie.
                        _route.Stop();
                        Vector3 delta = downed.transform.position - transform.position; delta.y = 0;
                        float yaw = delta.sqrMagnitude > .01f ? Quaternion.LookRotation(delta).eulerAngles.y : transform.eulerAngles.y;
                        _actor.SetBotInputServer(Vector2.zero, Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, 300 * Time.deltaTime), false);
                        if (Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, yaw)) < 20f) { State = HunterBrainState.Attack; _actor.PerformPrimaryAttackServer(); }
                        return true;
                    }
                    if (_route.SetDestination(downed.transform.position)) { Drive(best > 4f); return true; }
                }
            }
            // Just sat someone down: stay near the table a while. Anyone who comes into sight is chased as usual.
            if (Time.time < _guardUntil && !Sees(_target))
            {
                State = HunterBrainState.Guard;
                if (Time.time >= _guardMoveAt || _route.Reached)
                {
                    _guardMoveAt = Time.time + 2.5f;
                    Vector2 r = Random.insideUnitCircle * GuardRadius;
                    if (UnityEngine.AI.NavMesh.SamplePosition(_guardPoint + new Vector3(r.x, 0f, r.y), out var hit, 2f, UnityEngine.AI.NavMesh.AllAreas))
                        _route.SetDestination(hit.position);
                }
                _route.Tick(false);
                return true;
            }
            return false;
        }

        // Offer this guest the deal? Only while he can, and only with a free table close enough to carry them to (a carried guest
        // can't get free by themselves, but a long carry gives their teammates all the longer to stun him). Weighed once per down.
        private ulong _weighedGuest = ulong.MaxValue;
        private double _weighedSince;
        private bool _weighedOffer;

        private bool OfferDeal(MatchStateNetwork match, NetworkPlayerCharacter guest)
        {
            if (!match.CanOfferDeal) return false;
            if (_weighedGuest != guest.NetworkObjectId || _weighedSince != guest.Deal.Value.since)
            {
                _weighedGuest = guest.NetworkObjectId; _weighedSince = guest.Deal.Value.since;
                int table = ClosestTable(match, DealRules.BotCarryReach);
                float length = table >= 0 ? PathLength(match.DealTables[table].position) : -1f;
                _weighedOffer = length >= 0f && length <= DealRules.BotCarryReach;
            }
            return _weighedOffer;
        }

        // The free table nearest by path (none he has just written off as unreachable), within maxLength when given.
        private int ClosestTable(MatchStateNetwork match, float maxLength = float.PositiveInfinity)
        {
            int best = -1; float bestLength = maxLength;
            for (int i = 0; i < match.DealTables.Count; i++)
            {
                if (!match.TableFree(i) || TableWrittenOff(i)) continue;
                float length = PathLength(match.DealTables[i].position);
                if (length >= 0f && length <= bestLength) { bestLength = length; best = i; }
            }
            return best;
        }

        private void Sense()
        {
            var tuning = SoloMatch.Tuning;
            _senseAt = Time.time + tuning.hunterSenseInterval;
            var everyone = FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None);
            TrackSurvivors(everyone);
            if (tuning.hunterReadsBlood && BloodTrailsAllowed) RecordTrails(everyone);
            if (tuning.hunterIntuitionSeconds > 0 && Time.time >= _hunchAt) Hunch(everyone, tuning.hunterIntuitionSeconds);
            // Normal has no intuition, but a dry spell this long still ends in a hunch (the same warning to the guest), so a
            // match never goes cold for minutes. Easy stays without one.
            else if (tuning.hunterIntuitionSeconds <= 0 && LullHunches && Time.time >= _hunchAt && (_hunchAt <= 0 || Time.time - _seenAt >= LullHunchSeconds))
                Hunch(everyone, LullHunchSeconds);
            ProwlTick(everyone);
            XRayTick(everyone);
            if (_target && (!_target.IsAlive.Value || _target.Role.Value != PlayerRole.Survivor)) _target = null;
            if (!_target || (!Sees(_target) && Time.time - _seenAt > 4))
            {
                NetworkPlayerCharacter best = null; float bestCost = float.PositiveInfinity;
                foreach (var candidate in everyone)
                {
                    // A guest no path leads to (up on a car, out on a ledge) is still worth going for, after any he can
                    // walk to (WalkToGuest). Only one he has just had to leave up there is passed over, for a while.
                    if (!Sees(candidate) || OutOfReach(candidate)) continue;
                    float cost = WalkToGuest(candidate);
                    if (cost >= 0 && cost < bestCost) { bestCost = cost; best = candidate; }
                }
                _target = best;
            }
            // His own ground speed, to tell whether the gap to a guest is closing (BottleTick).
            Vector3 here = transform.position;
            if (Time.time - _selfAt > .05f && Time.time - _selfAt < 1f)
            {
                Vector3 moved = (here - _selfLast) / (Time.time - _selfAt); moved.y = 0f;
                _selfVelocity = moved.magnitude > 15f ? Vector3.zero : Vector3.Lerp(_selfVelocity, moved, .6f);
            }
            _selfLast = here; _selfAt = Time.time;
            if (Sees(_target))
            {
                if (Time.time - _seenAt > 1f) _seenSince = Time.time;
                _lastSeen = _target.transform.position; _seenAt = Time.time;
                _memory.Report(_lastSeen, HunterLeadSource.Sight, 1f, Time.time, (long)_target.NetworkObjectId);
                _chasePoint = _lastSeen;
                Vector3 ahead = HunterSearchMemory.Intercept(transform.position, _lastSeen, CurrentVelocity(_target), SprintSpeed);
                if ((ahead - _lastSeen).sqrMagnitude > .25f && BotNavigationWorld.Path(transform.position, ahead, _scratch, out var walkable) &&
                    Mathf.Abs(walkable.y - _lastSeen.y) < .6f)
                    _chasePoint = walkable;
            }
            if (Time.time >= _listenAt) { _listenAt = Time.time + .5f; Listen(everyone); if (tuning.hunterReadsBlood && BloodTrailsAllowed) ReadTrails(); }
            SweepPatrolPoints();
        }

        // Ground velocity and heavy landings from successive sense samples; used to lead a chase and to aim a search.
        private void TrackSurvivors(NetworkPlayerCharacter[] everyone)
        {
            float now = Time.time;
            foreach (var survivor in everyone)
            {
                if (!survivor || !survivor.IsSpawned || survivor.Role.Value != PlayerRole.Survivor) continue;
                if (!survivor.IsAlive.Value || survivor.IsDealt || survivor.IsTraitor.Value)
                {
                    _memory.Forget((long)survivor.NetworkObjectId);
                    if (survivor == _target) { _target = null; _investigating = false; }
                    continue;
                }
                Vector3 position = survivor.transform.position;
                bool hadTrack = _tracks.TryGetValue(survivor, out var track);
                track.landing ??= new LandingTracker();
                float dt = hadTrack ? now - track.at : 0f;
                if (hadTrack && dt >= 1f)
                {
                    track.velocity = Vector3.zero;
                    track.landing.Reset();
                    track.landingImpact = 0f;
                    track.position = position;
                    track.at = now;
                }
                else if (hadTrack && dt > .05f)
                {
                    Vector3 velocity = (position - track.position) / dt; velocity.y = 0;
                    // A teleport (spawn, hide, vault) is not running speed.
                    if (velocity.magnitude > 15f) velocity = Vector3.zero;
                    track.velocity = Vector3.Lerp(track.velocity, velocity, .6f);
                    track.position = position;
                    track.at = now;
                }
                else if (!hadTrack)
                {
                    track.velocity = Vector3.zero;
                    track.position = position;
                    track.at = now;
                }

                float impact = survivor.IsSwimming ? 0f : track.landing.Sample(position.y, now);
                if (impact > .15f)
                {
                    track.landingUntil = now + .65f;
                    track.landingImpact = Mathf.Max(track.landingImpact, impact);
                }
                else if (now > track.landingUntil) track.landingImpact = 0f;

                _tracks[survivor] = track;
            }
            if (_tracks.Count > everyone.Length)
            {
                var gone = new List<NetworkPlayerCharacter>();
                foreach (var entry in _tracks) if (!entry.Key || now - entry.Value.at > 2f) gone.Add(entry.Key);
                foreach (var key in gone) _tracks.Remove(key);
            }
        }

        private Vector3 CurrentVelocity(NetworkPlayerCharacter survivor) =>
            survivor && _tracks.TryGetValue(survivor, out var track) ? track.velocity : Vector3.zero;

        // Footsteps carry as far for the bot as they do for a player: crouching is near silent, walls muffle.
        private void Listen(NetworkPlayerCharacter[] everyone)
        {
            Vector3 ear = transform.position + Vector3.up * 1.35f;
            float now = Time.time;
            foreach (var survivor in everyone)
            {
                // Never his own traitor's footsteps (or a guest already in the deal): a bench match (2026-11-22) had him creep
                // after the traitor for 80 s at a walk, each step a fresh "lead", while the guest he was after sat unbothered.
                if (!survivor || !survivor.IsSpawned || !survivor.IsAlive.Value ||
                    !survivor.IsLoyalGuest || survivor.IsDealt || survivor.IsHidden.Value ||
                    survivor.IsRecoveryProxy.Value || survivor.IsSwimming) continue;
                long subject = (long)survivor.NetworkObjectId;
                // Someone in view other than the chase target is remembered for after the chase.
                if (Sees(survivor))
                {
                    if (survivor != _target) _memory.Report(survivor.transform.position, HunterLeadSource.Sight, 1f, now, subject);
                    continue;
                }
                bool heavyLanding = _tracks.TryGetValue(survivor, out var track) && now <= track.landingUntil && track.landingImpact > .15f;
                if (!heavyLanding && !HasFootstepFloor(survivor)) continue;
                float speed = CurrentVelocity(survivor).magnitude;
                float effectiveSpeed = heavyLanding ? Mathf.Max(speed, 4.5f) : speed;
                bool crouching = !heavyLanding && survivor.IsCrouching.Value;
                bool loudSprint = survivor.IsSprinting.Value || heavyLanding;
                float distance = Vector3.Distance(survivor.transform.position, transform.position);
                float hearing = SoloMatch.Tuning.hunterHearing * MatchStateNetwork.HearingFactor;
                if (distance > HunterSearchMemory.HearingRange(effectiveSpeed, crouching, loudSprint, true) * hearing) continue;
                bool open = GameplayPhysics.HasLineOfSight(ear, survivor.transform.position + Vector3.up, transform, survivor.transform);
                float range = HunterSearchMemory.HearingRange(effectiveSpeed, crouching, loudSprint, open) * hearing;
                if (distance > range) continue;
                Vector3 heard = HunterSearchMemory.PerceivedPosition(survivor.transform.position, transform.position, Random.value, Random.value);
                if (TryPreviousLead(subject, HunterLeadSource.Footstep, out Vector3 prevHeard))
                    heard = Vector3.Lerp(prevHeard, heard, .55f);
                _memory.Report(heard, HunterLeadSource.Footstep, 1f - .6f * distance / range, now, subject);
            }
        }

        private bool TryPreviousLead(long subject, HunterLeadSource source, out Vector3 position)
        {
            var leads = _memory.Leads;
            for (int i = 0; i < leads.Count; i++)
            {
                if (leads[i].subject == subject && leads[i].source == source) { position = leads[i].position; return true; }
            }
            position = default;
            return false;
        }

        private static bool HasFootstepFloor(NetworkPlayerCharacter survivor)
        {
            Vector3 origin = survivor.transform.position + Vector3.up * .35f;
            int hits = Physics.RaycastNonAlloc(origin, Vector3.down, FloorHits, .85f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                var hit = FloorHits[i];
                if (hit.collider == null || hit.normal.y < .45f) continue;
                if (hit.transform.IsChildOf(survivor.transform)) continue;
                if (hit.collider.GetComponentInParent<NetworkPlayerCharacter>() != null) continue;
                if (hit.collider.TryGetComponent<SwimWater>(out _)) continue;
                return true;
            }
            return false;
        }

        // Hard and Nightmare solo: now and then Diddy gets a hunch about the nearest guest, hidden or not, and goes to
        // search roughly where they are. The first hunch comes one full interval into his hunt.
        private const float PowerCaseDetour = 45f, XRayAfterLostSeconds = 10f, GeneratorDetour = 55f;
        /// <summary>Seconds without seeing anyone before Normal's AI Diddy gets a hunch (after the party's lull sweep at ~76 s).</summary>
        public const float LullHunchSeconds = 100f;
        /// <summary>Hunches he has had this match (tests and the benchmark).</summary>
        public int Hunches { get; private set; }
        private static bool LullHunches => !(SoloMatch.Active && SoloMatch.Difficulty == SoloDifficulty.Easy);

        // His X-ray (XRayRules), once he has lost everyone for a while. While it's on, every guest it shows is a lead as good
        // as a sighting; a hiding guest's is their hiding spot's way in, which SearchTick then opens.
        private void XRayTick(NetworkPlayerCharacter[] everyone)
        {
            if (!_actor.XRayOn && Time.time - _seenAt > XRayAfterLostSeconds && XRayRules.Ready(_actor.XRayRemaining.Value, _actor.XRayCooldown.Value))
                _actor.TryXRayServer();
            if (!_actor.XRayOn) return;
            foreach (var guest in everyone)
            {
                if (!_actor.XRayShows(guest) || !guest.IsLoyalGuest) continue;
                var spot = guest.IsHidden.Value ? guest.CurrentHidingSpot : null;
                if (spot != null) _memory.Report(spot.entryPoint ? spot.entryPoint.position : spot.transform.position, HunterLeadSource.HidingNoise, 1f, Time.time);
                else _memory.Report(guest.transform.position, HunterLeadSource.Sight, .95f, Time.time, (long)guest.NetworkObjectId);
            }
        }

        private void Hunch(NetworkPlayerCharacter[] everyone, float interval)
        {
            bool first = _hunchAt <= 0;
            _hunchAt = Time.time + interval;
            if (first || Sees(_target)) return;
            NetworkPlayerCharacter nearest = null; float best = float.PositiveInfinity;
            foreach (var survivor in everyone)
            {
                // Never his own traitor, someone already down in the deal, or a guest already out.
                if (!survivor || !survivor.IsSpawned || !survivor.IsAlive.Value || survivor.Role.Value != PlayerRole.Survivor ||
                    !survivor.IsLoyalGuest || survivor.IsDealt || survivor.HasEscaped.Value) continue;
                float distance = (survivor.transform.position - transform.position).sqrMagnitude;
                if (distance < best) { best = distance; nearest = survivor; }
            }
            if (!nearest) return;
            Hunches++;
            Vector2 offset = Random.insideUnitCircle * 4f;
            Vector3 guess = nearest.transform.position + new Vector3(offset.x, 0, offset.y);
            guess = UnityEngine.AI.NavMesh.SamplePosition(guess, out var hit, 3f, UnityEngine.AI.NavMesh.AllAreas) ? hit.position : nearest.transform.position;
            // A hunch has to last the walk: as a footstep (gone in 9 s, worth nothing past 25 m) it was never followed when the
            // nearest guest was across the map, which is exactly when it is meant to help.
            _memory.Report(guess, HunterLeadSource.Hunch, .9f, Time.time);
            MatchStateNetwork.Instance?.WarnOfHunchServer(nearest);
        }

        // ---------------------------------------------------------------- the prowl (ProwlRules)
        // A guest he has left alone too long (no Diddy within 30 m, never seen) draws him to their part of the map: a lead
        // somewhere near them, worth the walk from anywhere, and a search round it. People first: with a person among the
        // guests he only prowls for people, so the player feels him even while he is busy with bot guests across the map.
        private readonly Dictionary<NetworkPlayerCharacter, float> _calm = new Dictionary<NetworkPlayerCharacter, float>();
        private readonly List<NetworkPlayerCharacter> _prowlGuests = new List<NetworkPlayerCharacter>();
        private readonly List<float> _prowlCalm = new List<float>();
        private readonly List<int> _prowlPhotos = new List<int>();
        private readonly List<bool> _prowlHuman = new List<bool>(), _prowlEligible = new List<bool>();
        private float _prowlStepAt = -1f, _prowledAt = -100f;
        /// <summary>Prowl leads he has had this match (tests and the benchmark).</summary>
        public int Prowls { get; private set; }
        /// <summary>The benchmark's A/B switch for the prowl (BENCH_NOPROWL); always on in the game.</summary>
        public static bool ProwlAllowed = true;
        /// <summary>A guest's calm right now (seconds with Diddy nowhere near them): tests and the benchmark.</summary>
        public float CalmOf(NetworkPlayerCharacter guest) => guest != null && _calm.TryGetValue(guest, out float calm) ? calm : 0f;

        private void ProwlTick(NetworkPlayerCharacter[] everyone)
        {
            float now = Time.time, dt = _prowlStepAt < 0f ? 0f : Mathf.Min(now - _prowlStepAt, 1f);
            _prowlStepAt = now;
            _prowlGuests.Clear(); _prowlCalm.Clear(); _prowlPhotos.Clear(); _prowlHuman.Clear(); _prowlEligible.Clear();
            foreach (var survivor in everyone)
            {
                if (!survivor || !survivor.IsSpawned || survivor.Role.Value != PlayerRole.Survivor) continue;
                bool eligible = survivor.IsAlive.Value && survivor.IsLoyalGuest && !survivor.IsDealt && !survivor.HasEscaped.Value && !survivor.IsRecoveryProxy.Value;
                if (!eligible) { _calm.Remove(survivor); continue; }
                float calm = ProwlRules.Step(_calm.TryGetValue(survivor, out float was) ? was : 0f, dt,
                    ProwlRules.Near(transform.position, survivor.transform.position), Sees(survivor) || survivor.ChaseHeatServer > 0f);
                _calm[survivor] = calm;
                _prowlGuests.Add(survivor); _prowlCalm.Add(calm); _prowlPhotos.Add(survivor.Photos.Value);
                _prowlHuman.Add(!survivor.IsBot.Value); _prowlEligible.Add(true);
            }
            // Busy: someone in sight or only just lost, a guest on his shoulder or a table to watch, or the raid is on.
            var match = MatchStateNetwork.Instance;
            if (!ProwlAllowed || now - _prowledAt < ProwlRules.MinGapSeconds || Sees(_target) || now - _seenAt < ProwlRules.QuietAfterSighting || _actor.IsCarryingGuest || now < _guardUntil ||
                (match != null && match.Raid.Value != RaidStage.None)) return;
            var difficulty = SoloMatch.Active ? SoloMatch.Difficulty : SoloDifficulty.Normal;
            float limit = ProwlRules.CalmLimit(difficulty);
            int pick = ProwlRules.Pick(_prowlCalm, _prowlPhotos, _prowlHuman, _prowlEligible, limit);
            if (pick < 0) return;
            var guest = _prowlGuests[pick];
            Vector3 guess = ProwlRules.Guess(guest.transform.position, difficulty, Random.value, Random.value);
            guess = UnityEngine.AI.NavMesh.SamplePosition(guess, out var hit, 4f, UnityEngine.AI.NavMesh.AllAreas) && Mathf.Abs(hit.position.y - guest.transform.position.y) < 2.5f
                ? hit.position : guest.transform.position;
            _memory.Report(guess, HunterLeadSource.Prowl, 1f, now);
            _calm[guest] = limit * ProwlRules.AfterNudgeShare;
            _prowledAt = now;
            Prowls++;
            SessionController.Instance?.WriteTelemetry($"HUNTER_PROWL for={guest.PlayerNameNet.Value} calm={_prowlCalm[pick]:F0} at={guess} from={Vector3.Distance(transform.position, guess):F0}m");
        }

        // Walk to the strongest lead worth the trip, then search the hiding spots around it.
        private bool FollowLead(out bool far)
        {
            far = false;
            if (_memory.Count == 0) { _followingLead = false; return false; }
            // Re-weigh leads now and then (a stronger one may arrive mid-walk), not every frame: each needs a path.
            if (!_followingLead && Time.time < _leadAt) return false;
            if (!_followingLead || !_route.HasRoute || Time.time >= _leadAt)
            {
                _leadAt = Time.time + (_followingLead ? 2f : .5f);
                float scale = Cold ? HunterSearchMemory.ColdPathCostScale : HunterSearchMemory.PathCostScale;
                if (!_memory.TryBest(Time.time, ReachableLength, out var lead, scale) || !_route.SetDestination(lead.position, true))
                { _followingLead = false; return false; }
                _followingLead = true; _leadPoint = lead.position; _leadSource = lead.source; _leadSubject = lead.subject;
            }
            if (_route.Reached || Vector3.Distance(transform.position, _leadPoint) < 1.2f)
            {
                _followingLead = false;
                _memory.Resolve(_leadPoint, HunterSearchMemory.MergeRadius);
                // On a blood trail that goes on, keep following it; where it stops, they're hiding close by.
                if (_leadSource == HunterLeadSource.Blood && FollowTrailOn(_leadSubject)) return true;
                BeginSearch(_leadPoint, Vector3.zero);
                return true;
            }
            // A prowl runs most of the way and stalks the last stretch in (the guest gets their heartbeat before they see him).
            far = Vector3.Distance(transform.position, _leadPoint) > (_leadSource == HunterLeadSource.Prowl ? ProwlRules.StalkFrom : 8f);
            return true;
        }

        // ---------------------------------------------------------------- blood trails
        // A wounded guest leaves drops wherever they go while hurt. The host keeps those places (not the painted blood, so
        // nobody's gore setting changes the bot) and Diddy reads them like a player would: fresh drops he can see near him,
        // followed on the way the guest went.
        private void RecordTrails(NetworkPlayerCharacter[] everyone)
        {
            int full = GameConfig.Instance != null ? GameConfig.Instance.survivorMaxHealth : 100;
            foreach (var survivor in everyone)
            {
                if (!survivor || !survivor.IsSpawned || survivor.Role.Value != PlayerRole.Survivor) continue;
                // In deep snow (the White Party) a guest leaves tracks whether hurt or not: he reads those the same way.
                bool bleeding = survivor.IsAlive.Value && !survivor.IsDealt && !survivor.IsTraitor.Value && !survivor.IsHidden.Value &&
                    !survivor.IsSwimming && !survivor.HasEscaped.Value && (survivor.Health.Value < full || (SoloMatch.Tuning.hunterReadsSnow && Gameplay.SnowfallPresenter.LeavesTracks(survivor)));
                if (!_trails.TryGetValue(survivor, out var trail))
                {
                    if (!bleeding) continue;
                    _trails[survivor] = trail = new BloodTrail();
                }
                BloodTrailRules.Prune(trail.points, trail.times, Time.time);
                if (bleeding) BloodTrailRules.Record(trail.points, trail.times, survivor.transform.position, Time.time);
            }
        }

        private void ReadTrails()
        {
            Vector3 eye = transform.position + Vector3.up * 1.5f;
            foreach (var entry in _trails)
            {
                var survivor = entry.Key;
                if (!survivor || !survivor.IsAlive.Value || survivor.Role.Value != PlayerRole.Survivor || survivor.IsTraitor.Value || survivor.IsDealt || Sees(survivor)) continue;
                var trail = entry.Value;
                if (!BloodTrailRules.Read(trail.points, trail.times, transform.position, Time.time, SoloMatch.Tuning.hunterSight, out int spotted, out int lead, out float confidence)) continue;
                // He has to actually see the drops he picks the trail up from.
                if (!GameplayPhysics.HasLineOfSight(eye, trail.points[spotted] + Vector3.up * .15f, transform, survivor.transform)) continue;
                if (Vector3.Distance(trail.points[lead], transform.position) < 1.5f) continue;
                _memory.Report(trail.points[lead], HunterLeadSource.Blood, confidence, Time.time, (long)survivor.NetworkObjectId);
                BloodLeads++;
            }
        }

        // Standing where the last blood lead pointed: if the trail carries on from here, head straight for the next stretch.
        private bool FollowTrailOn(long subject)
        {
            foreach (var entry in _trails)
            {
                if (!entry.Key || (long)entry.Key.NetworkObjectId != subject || !entry.Key.IsAlive.Value) continue;
                var trail = entry.Value;
                if (!BloodTrailRules.Read(trail.points, trail.times, transform.position, Time.time, SoloMatch.Tuning.hunterSight, out _, out int lead, out float confidence)) return false;
                if (Vector3.Distance(trail.points[lead], transform.position) < BloodTrailRules.GoesOn) return false;
                _memory.Report(trail.points[lead], HunterLeadSource.Blood, confidence, Time.time, subject);
                BloodLeads++;
                _leadAt = 0f;   // pick it up straight away
                return true;
            }
            return false;
        }

        // Queue the closest hiding spots around where the survivor vanished, favouring the way they were heading.
        private void BeginSearch(Vector3 centre, Vector3 heading)
        {
            _searchQueue.Clear(); _searchDestinationValid = false;
            heading.y = 0;
            var candidates = new List<(float score, HidingSpotInteractable spot)>();
            foreach (var spot in FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None))
            {
                if (!spot || !spot.IsSpawned) continue;
                Vector3 offset = spot.transform.position - centre; offset.y = 0;
                float distance = offset.magnitude;
                if (distance > SearchRadius) continue;
                float along = heading.sqrMagnitude > .01f && distance > .1f ? Vector3.Dot(heading.normalized, offset / distance) : 0;
                candidates.Add((distance - along * 3f, spot));
            }
            candidates.Sort((a, b) => a.score.CompareTo(b.score));
            for (int i = 0; i < candidates.Count && i < SearchSpots; i++) _searchQueue.Add(candidates[i].spot);
            _searchUntil = Time.time + SearchSeconds;
            _spotUntil = 0;
        }

        private bool SearchTick()
        {
            if (_searchQueue.Count == 0) return false;
            if (Time.time > _searchUntil) { _searchQueue.Clear(); return false; }
            var spot = _searchQueue[0];
            if (!spot || !spot.IsSpawned || (_spotUntil > 0 && Time.time > _spotUntil)) { NextSpot(); return _searchQueue.Count > 0; }
            if (_spotUntil <= 0)
            {
                _spotUntil = Time.time + SpotSeconds;
                Transform approach = spot.entryPoint ? spot.entryPoint : spot.transform;
                _searchDestinationValid = BotNavigationWorld.InteractionPath(transform.position, approach, _scratch, out _searchDestination) ||
                    BotNavigationWorld.Path(transform.position, approach.position, _scratch, out _searchDestination);
                if (!_searchDestinationValid) { NextSpot(); return _searchQueue.Count > 0; }
            }
            if (spot.CanInteract(_actor)) { spot.InteractServer(_actor); NextSpot(); return true; }
            var door = spot.GetComponentInChildren<BuiltInClosetDoor>();
            if (spot.IsOccupied.Value && door && door.CanInteract(_actor) &&
                Vector3.Distance(transform.position, spot.transform.position) < 3.2f) { door.InteractServer(_actor); return true; }
            _route.SetDestination(_searchDestination);
            if (_route.Reached || Vector3.Distance(transform.position, _searchDestination) < .6f)
            {
                // Standing at the spot: an empty one is done; an occupied one gets the rest of its time to open up.
                if (!spot.IsOccupied.Value) NextSpot();
            }
            return true;
        }

        private void NextSpot()
        {
            if (_searchQueue.Count > 0) _searchQueue.RemoveAt(0);
            _spotUntil = 0; _searchDestinationValid = false;
        }

        // Run to the raided gate and hold the exit, facing the way the guests come in. Holding is true when he is standing
        // there (the caller must not drive the route).
        private void GuardExit(MatchStateNetwork match, out bool sprint, out bool holding)
        {
            State = HunterBrainState.Patrol;
            _investigating = false; _followingLead = false; _patrolling = false; _searchQueue.Clear(); _watchTip = -1; _watchUntil = -1;
            // Just outside the Feds' cordon on the way in to the newest gate he knows of (a second team's gate draws him,
            // and the first opens up): inside the cordon they shove him off the gate.
            int breach = Mathf.Max(0, match.DiddysBreach);
            Vector3 gate = match.BreachGate(breach);
            Vector3 exit = ReceiptRules.CordonPost(gate, match.BreachExit(breach));
            if (_exitShift.sqrMagnitude > .01f)
            {
                Vector3 outward = exit - gate; outward.y = 0f;
                outward = outward.sqrMagnitude > .01f ? outward.normalized : Vector3.forward;
                Vector3 side = Vector3.Cross(Vector3.up, outward);
                if (UnityEngine.AI.NavMesh.SamplePosition(exit + side * _exitShift.x + outward * _exitShift.y, out var shifted, 1.5f, UnityEngine.AI.NavMesh.AllAreas))
                    exit = shifted.position;
            }
            float remaining = SurvivorTacticsRules.Flat(transform.position, exit);
            holding = remaining <= 1.5f; sprint = remaining > 3f;
            if (!holding) { _route.SetDestination(exit); return; }
            _route.Clear();
            Vector3 inward = exit - gate; inward.y = 0;
            float yaw = inward.sqrMagnitude > .01f ? Quaternion.LookRotation(inward).eulerAngles.y : transform.eulerAngles.y;
            _actor.SetBotInputServer(Vector2.zero, Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, 240 * Time.deltaTime), false);
        }

        // During the raid only a guest close to a way out he knows of is worth leaving his post for.
        private static bool NearAKnownExit(MatchStateNetwork match, Vector3 point)
        {
            for (int b = 0; b < match.BreachCount; b++)
                if (match.DiddyKnowsBreach(b) && SurvivorTacticsRules.Flat(point, match.BreachExit(b)) <= ReceiptRules.RaidChaseRadius) return true;
            return false;
        }

        // Stand a few metres off a payphone, watching it, then move on. Returns false when not watching (patrol instead);
        // standing is true while he holds the post (the caller must not drive the route).
        private bool WatchTipLine(MatchStateNetwork match, out bool sprint, out bool standing)
        {
            sprint = false; standing = false;
            if (match == null || !match.ReceiptMode.Value || match.Raid.Value != RaidStage.None) { _watchTip = -1; _watchUntil = -1; return false; }
            if (_watchTip >= 0 && Time.time - _watchStarted > 45f) EndWatch();   // never got there: give up
            if (_watchTip >= 0 && Vector3.Distance(match.TipLine(_watchTip), _watchedPhone) > 2f) EndWatch();   // the Feds moved that line
            if (_watchTip < 0)
            {
                if (Time.time < _nextWatchAt) return false;
                if (!PickWatchPost(match)) { _nextWatchAt = Time.time + 5f; return false; }
            }
            if (_watchUntil < 0)
            {
                float remaining = Vector3.Distance(transform.position, _watchPost);
                if (remaining < 1.2f || (_route.Reached && remaining < 3f)) _watchUntil = Time.time + WatchSeconds;
                else
                {
                    if (!_route.SetDestination(_watchPost)) { EndWatch(); return false; }
                    sprint = SoloMatch.Tuning.hunterPatrolSprint && remaining > PatrolSprintDistance;
                    return true;
                }
            }
            if (Time.time >= _watchUntil) { EndWatch(); return false; }
            Vector3 look = match.TipLine(_watchTip) - transform.position; look.y = 0;
            float yaw = look.sqrMagnitude > .01f ? Quaternion.LookRotation(look).eulerAngles.y : transform.eulerAngles.y;
            _actor.SetBotInputServer(Vector2.zero, Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, 240 * Time.deltaTime), false);
            standing = true;
            return true;
        }

        // The phone watched longest ago (nearer preferred), from a walkable post that can see it. The phone itself stands in
        // its booth's collider, so distances are to the posts around it.
        private bool PickWatchPost(MatchStateNetwork match)
        {
            float best = float.NegativeInfinity;
            for (int tip = 0; tip < 2; tip++)
            {
                Vector3 phone = match.TipLine(tip);
                for (int i = 0; i < 8; i++)
                {
                    float angle = i * 45f * Mathf.Deg2Rad;
                    Vector3 candidate = phone + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * WatchRadius;
                    if (!UnityEngine.AI.NavMesh.SamplePosition(candidate, out var hit, 1.5f, UnityEngine.AI.NavMesh.AllAreas) ||
                        !GameplayPhysics.HasLineOfSight(hit.position + Vector3.up * 1.35f, Facing(phone, hit.position), transform, null)) continue;
                    float length = ReachableLength(hit.position);
                    if (length < 0 || length > (Cold ? ColdWatchReach : WatchReach)) continue;
                    float score = Mathf.Min(Time.time - _tipWatchedAt[tip], 120f) - length * .3f;
                    if (score <= best) continue;
                    best = score; _watchPost = hit.position; _watchTip = tip; _watchedPhone = phone;
                }
            }
            if (best == float.NegativeInfinity) { _watchTip = -1; return false; }
            _watchUntil = -1; _watchStarted = Time.time;
            return true;
        }

        // A point just outside the booth on the post's side: the phone itself sits inside the booth's collider.
        private static Vector3 Facing(Vector3 phone, Vector3 post)
        {
            Vector3 toward = post - phone; toward.y = 0;
            return phone + Vector3.up * 1.2f + (toward.sqrMagnitude > .01f ? toward.normalized : Vector3.forward) * .9f;
        }

        private void EndWatch()
        {
            if (_watchTip >= 0) _tipWatchedAt[_watchTip] = Time.time;
            _watchTip = -1; _watchUntil = -1;
            // Nobody seen for a good while: the guests aren't coming past these phones, so range further before the next watch.
            bool cold = Time.time - _seenAt > ColdTrailSeconds;
            _nextWatchAt = Time.time + (cold ? Random.Range(40f, 60f) : Random.Range(14f, 24f));
        }

        private void EnsurePatrol()
        {
            if (_patrolPoints != null) return;
            var points = new List<Vector3>(); var spots = new List<HidingSpotInteractable>();
            foreach (var spot in FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None))
                if (spot.entryPoint) { points.Add(spot.entryPoint.position); spots.Add(spot); }
            if (points.Count == 0 && MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.survivorSpawnPoints != null)
                foreach (var spawn in MatchStateNetwork.Instance.survivorSpawnPoints)
                    if (spawn) { points.Add(spawn.position); spots.Add(null); }
            _patrolPoints = points.ToArray(); _patrolSpots = spots.ToArray();
            _memory.ResetPatrol(_patrolPoints.Length, Time.time);
        }

        // Where the guests have to come to: receipts lying about and the payphones.
        private readonly List<Vector3> _hotSpots = new List<Vector3>();

        private bool CollectHotSpots(MatchStateNetwork match)
        {
            _hotSpots.Clear();
            if (match == null || !match.ReceiptMode.Value) return false;
            for (int i = 0; i < match.Receipts.Count; i++) if (match.Receipts[i].state == ReceiptState.Available) _hotSpots.Add(match.Receipts[i].position);
            for (int i = 0; i < 2; i++) if (match.TipLine(i) != Vector3.zero) _hotSpots.Add(match.TipLine(i));
            return _hotSpots.Count > 0;
        }

        private float HotSpot(int patrolPoint)
        {
            foreach (var spot in _hotSpots)
                if (SurvivorTacticsRules.Flat(spot, _patrolPoints[patrolPoint]) < HotSpotRadius) return HotSpotBonus;
            return 0f;
        }

        // Anywhere the hunter walks counts as swept, so patrols drift toward the parts of the map left alone longest.
        private void SweepPatrolPoints()
        {
            if (_patrolPoints == null) return;
            for (int i = 0; i < _patrolPoints.Length; i++)
                if ((_patrolPoints[i] - transform.position).sqrMagnitude < PatrolSweepRadius * PatrolSweepRadius)
                    _memory.MarkVisited(i, Time.time);
        }

        // ---------------------------------------------------------------- the rest of his kit
        // A player's Diddy doesn't only run and swing (BotKitRules): a guest straight ahead and not pulling away fast gets the
        // oil rush in the back, a stream that would likely miss becomes the wide spray or a switch burst, and a guest getting
        // away with the oil gun no use gets a baby-oil bottle lobbed where they're about to be. Not on Easy.
        private const float BottleDetour = 35f;
        private float _bottleAt = -100f, _seenSince = -100f, _switchSince = -1f, _switchStartedAt = -100f, _selfAt, _bottleLookAt;
        private Vector3 _selfLast, _selfVelocity;
        private WorldItemPickup _bottlePickup;
        // The last kit move of any kind, for the difficulty's pause between them (BotTuning.hunterKitRest).
        private float _kitAt = -100f, _streamAt = -100f;
        private bool KitReady => SoloMatch.Tuning.hunterUsesKit && Time.time - _kitAt >= SoloMatch.Tuning.hunterKitRest;
        /// <summary>What he has used this match (tests and the benchmark).</summary>
        public int Streams { get; private set; }
        public int TrapsPoured { get; private set; }
        public int BottlesThrown { get; private set; }
        public int BottlesPickedUp { get; private set; }
        public int Rushes { get; private set; }
        public int Sprays { get; private set; }
        public int SwitchBursts { get; private set; }

        private bool RushTick(float distance, Vector3 delta, float facing, float swingFrom)
        {
            if (!KitReady || !_actor.RushUnlocked || _actor.OilRushCooldown.Value > 0f || _actor.OilRushRemaining.Value > 0f ||
                _actor.OilGunPressure.Value < 2 || distance < .1f) return false;
            Vector3 dir = delta / distance, velocity = CurrentVelocity(_target);
            float away = Vector3.Dot(velocity, dir), cross = Vector3.Dot(velocity, Vector3.Cross(Vector3.up, dir));
            // Nothing in the way at knee height, on the same level.
            bool clear = Mathf.Abs(_target.transform.position.y - transform.position.y) < .8f &&
                GameplayPhysics.HasLineOfSight(transform.position + Vector3.up * .5f, _target.transform.position + Vector3.up * .5f, transform, _target.transform);
            if (!BotKitRules.ShouldRush(distance, facing, away, cross, swingFrom, clear, _target.CanBeFlooredServer)) return false;
            _actor.PerformOilRushServer();
            if (_actor.OilRushRemaining.Value <= 0f) return false;
            Rushes++; _kitAt = Time.time; State = HunterBrainState.Attack;
            return true;
        }

        private bool StartSwitch(float distance, float swingFrom)
        {
            if (!KitReady || _actor.SwitchActive.Value || _actor.SwitchBursting || _actor.TimeSlowRemaining.Value > 0f ||
                Time.time - _switchStartedAt < BotKitRules.SwitchRest ||
                !BotKitRules.ShouldSwitch(_actor.SwitchUnlocked, _actor.SwitchCharge.Value, _actor.SwitchRecoveryRemaining.Value, _actor.OilGunPressure.Value, distance, swingFrom))
                return false;
            _actor.ToggleSwitchServer();
            if (!_actor.SwitchActive.Value) return false;
            _switchSince = _switchStartedAt = _kitAt = Time.time; SwitchBursts++; State = HunterBrainState.Attack;
            return true;
        }

        // Holding the switch: stay turned on the guest and queue shots (each PerformOilGunServer call queues one, paced by the
        // switch itself; the third lets the burst go). He lets it go early once he loses them or has held it long enough.
        private bool SwitchTick()
        {
            if (!_actor.SwitchActive.Value) { _switchSince = -1f; return false; }
            if (_switchSince < 0f) return false;   // a player's switch, not ours (a bot match hand-over): leave it
            if (!Sees(_target) || Time.time - _switchSince > BotKitRules.SwitchHold) { _actor.ToggleSwitchServer(); _switchSince = -1f; return false; }
            State = HunterBrainState.Attack;
            _route.Stop();
            Vector3 delta = _target.transform.position - transform.position; delta.y = 0f;
            float yaw = Quaternion.LookRotation(delta.sqrMagnitude > .01f ? delta : transform.forward).eulerAngles.y;
            _actor.SetBotInputServer(Vector2.zero, Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, 540 * Time.deltaTime), false);
            if (Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, yaw)) < 4f && _actor.HasClearOilShotTo(_target, out float pitch)) _actor.PerformOilGunServer(pitch);
            return true;
        }

        private bool BottleTick(float distance, Vector3 delta, bool gunCanDoIt)
        {
            if (!KitReady || _actor.BabyOilCount.Value <= 0 || _actor.ActionBusy || _actor.IsCarryingGuest || distance < .1f) return false;
            var match = MatchStateNetwork.Instance;
            bool pinned = match != null && (match.IsUploading(_target) || match.IsPhotographing(_target));
            Vector3 velocity = CurrentVelocity(_target);
            float closing = Vector3.Dot(_selfVelocity - velocity, delta / distance);
            if (!BotKitRules.ShouldThrowBottle(distance, closing, gunCanDoIt, _target.IsOilSlowed.Value, pinned, Time.time - _bottleAt, Time.time - _seenSince))
                return false;
            float speed = GameConfig.Instance != null ? GameConfig.Instance.babyOilThrowSpeed : 18f;
            Vector3 launch = CombatAimRules.BottleLaunchPoint(transform.position, transform.forward);
            Vector3 aim = BotKitRules.BottleLead(launch, _target.transform.position, velocity, speed, CombatTimeline.ThrowContact);
            // Down on the ground they'll be running on, not into a wall or off a ledge.
            if (!UnityEngine.AI.NavMesh.SamplePosition(aim, out var ground, 2f, UnityEngine.AI.NavMesh.AllAreas) ||
                Mathf.Abs(ground.position.y - _target.transform.position.y) > 1.5f) return false;
            aim = ground.position;
            Vector3 toAim = aim - transform.position; toAim.y = 0f;
            if (toAim.sqrMagnitude < .01f) return false;
            float yaw = Quaternion.LookRotation(toAim).eulerAngles.y, off = Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, yaw));
            // A big turn gives away more ground than the bottle wins back; a lob into the scenery wastes it (look again shortly).
            if (off > 45f) return false;
            if (!BottleArcClear(launch, aim, speed)) { _bottleAt = Time.time - BotKitRules.BottleRest + .75f; return false; }
            State = HunterBrainState.Attack;
            if (off > 20f)
            {
                _actor.SetBotInputServer(Vector2.zero, Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, 720 * Time.deltaTime), false);
                return true;
            }
            _actor.PerformThrowBabyOilAtServer(aim);
            if (!_actor.ActionBusy) return false;
            BottlesThrown++; _bottleAt = _kitAt = Time.time;
            _route.Stop();
            return true;
        }

        // The bottle's flight, a few straight steps at a time: true when nothing but the ground (or a guest) stops it short of
        // the splash reaching the target.
        private bool BottleArcClear(Vector3 launch, Vector3 aim, float speed)
        {
            CombatAimRules.BottleLaunch(launch, aim, speed, CombatAimRules.BottleGravity, out var velocity);
            float flight = BotKitRules.BottleFlightTime(launch, aim, speed);
            float splash = GameConfig.Instance != null ? GameConfig.Instance.babyOilSplashRadius : 2.5f;
            const int Steps = 8;
            Vector3 previous = launch;
            for (int i = 1; i <= Steps + 1; i++)
            {
                Vector3 next = CombatAimRules.BottleAt(launch, velocity, CombatAimRules.BottleGravity, flight * i / Steps);
                if (Physics.Linecast(previous, next, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(transform))
                    return hit.collider.GetComponentInParent<NetworkPlayerCharacter>() != null || SurvivorTacticsRules.Flat(hit.point, aim) < splash - .5f;
                previous = next;
            }
            return true;
        }

        // Nobody in sight and a baby-oil bottle lying close by, with room in his pockets: go and pick it up (it tops up the oil
        // gun's tank too).
        private bool BottlePickupTick()
        {
            int max = GameConfig.Instance != null ? GameConfig.Instance.maxBabyOilCarry : 3;
            if (!SoloMatch.Tuning.hunterUsesKit || Sees(_target) || _actor.BabyOilCount.Value >= max || _actor.IsCarryingGuest) { _bottlePickup = null; return false; }
            if (_bottlePickup == null && Time.time >= _bottleLookAt)
            {
                _bottleLookAt = Time.time + 3f;
                float best = BottleDetour;
                foreach (var pickup in FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None))
                {
                    if (pickup.itemType != PickupItemType.BabyOil || !pickup.IsSpawned || !pickup.IsAvailable.Value || Avoided(pickup.transform.position) ||
                        Vector3.Distance(pickup.transform.position, transform.position) > best) continue;
                    float length = PathLength(pickup.transform.position);
                    if (length >= 0f && length < best) { best = length; _bottlePickup = pickup; }
                }
            }
            if (_bottlePickup == null) return false;
            if (!_bottlePickup.IsAvailable.Value) { _bottlePickup = null; return false; }
            if (_bottlePickup.CanInteract(_actor))
            {
                _bottlePickup.InteractServer(_actor);
                if (!_bottlePickup.IsAvailable.Value) BottlesPickedUp++;
                else Avoid(_bottlePickup.transform.position);   // in reach but not to be had (behind glass): leave it
                _bottlePickup = null; _bottleLookAt = Time.time + 2f;
                return false;
            }
            // As close as the way goes and still out of reach (up on a shelf): leave it.
            if (!_route.SetDestination(_bottlePickup.transform.position) || _route.Reached)
            { Avoid(_bottlePickup.transform.position); _bottlePickup = null; return false; }
            State = HunterBrainState.Patrol;
            Drive(true);
            return true;
        }

        // ---------------------------------------------------------------- slip traps
        // On patrol, with a trap in hand, the bot goes to plant it where guests have to go: in front of a tip-line phone
        // (where callers stand), on a receipt lying about, and at the way out once the Feds raid. Spots already covered by
        // one of his traps are skipped; anything over PlantDetour metres away isn't worth the walk.
        private const float PlantDetour = 45f, PlantReach = 2.2f;
        private Vector3? _plantSpot; private float _nextPlantLook;

        private bool PlantTrap(MatchStateNetwork match)
        {
            if (match == null || match.OilTraps == null || match.OilTrapCharges.Value <= 0 || !match.CanPourOilTrap(_actor)) { _plantSpot = null; return false; }
            if (_plantSpot == null && Time.time >= _nextPlantLook)
            {
                _nextPlantLook = Time.time + 2f;
                var covered = new List<Vector3>();
                for (int i = 0; i < match.OilTraps.Count; i++) covered.Add(match.OilTraps[i].position);
                var wanted = new List<Vector3>();
                if (match.ReceiptMode.Value)
                {
                    if (match.DiddysBreach >= 0) wanted.Add(ReceiptRules.CordonPost(match.BreachGate(match.DiddysBreach), match.BreachExit(match.DiddysBreach), 1f));
                    for (int i = 0; i < 2; i++) if (match.TipLine(i) != Vector3.zero) wanted.Add(match.TipLineFront(i));
                    for (int i = 0; i < match.Receipts.Count; i++) if (match.Receipts[i].state == ReceiptState.Available) wanted.Add(match.Receipts[i].position);
                }
                float best = PlantDetour;
                foreach (var spot in wanted)
                {
                    if (OilTrapRules.TooClose(spot, covered) || Avoided(spot)) continue;
                    float d = Vector3.Distance(transform.position, spot);
                    if (d < best) { best = d; _plantSpot = spot; }
                }
            }
            if (_plantSpot == null) return false;
            Vector3 at = _plantSpot.Value;
            Vector3 flat = at - transform.position; flat.y = 0f;
            if (flat.magnitude <= PlantReach)
            {
                if (match.PlaceOilTrapServer(_actor, at, out _)) TrapsPoured++;
                _plantSpot = null; _nextPlantLook = Time.time + 4f; _patrolling = false;
                return false;
            }
            if (!_route.SetDestination(at, true)) { _plantSpot = null; return false; }
            _patrolling = false;
            return true;
        }

        // The trail went cold here, so they went this way: a trap on the spot catches them doubling back, or the next one through.
        private void PourWhereTheyVanished()
        {
            var match = MatchStateNetwork.Instance;
            if (!SoloMatch.Tuning.hunterUsesKit || match == null || match.OilTraps == null || match.OilTrapCharges.Value <= 0 || !match.CanPourOilTrap(_actor)) return;
            Vector3 at = transform.position + transform.forward * 1.5f;
            var covered = new List<Vector3>();
            for (int i = 0; i < match.OilTraps.Count; i++) covered.Add(match.OilTraps[i].position);
            if (OilTrapRules.TooClose(at, covered) || !UnityEngine.AI.NavMesh.SamplePosition(at, out var ground, 1.5f, UnityEngine.AI.NavMesh.AllAreas)) return;
            if (match.PlaceOilTrapServer(_actor, ground.position, out _)) TrapsPoured++;
        }

        // ---------------------------------------------------------------- close quarters (2026-11-17)
        // How long the guest he's after has kept within BotKitRules.LoopRange of him, and how far round him their bearing has
        // swept meanwhile (circling a table or a car sweeps it; a straight chase doesn't), for BotKitRules.Looping.
        private float _closeSince = -1f, _loopSweep, _lastBearing, _chaseTrapAt = -100f;
        private NetworkPlayerCharacter _loopTarget;
        private readonly List<Vector3> _trapSpots = new List<Vector3>();
        /// <summary>Slip traps he poured mid-chase (BotKitRules.ChaseTrapSpot); TrapsPoured counts them too.</summary>
        public int ChaseTraps { get; private set; }
        /// <summary>Seconds a guest he could see stood inside the oil gun's band with oil in the tank, and of those: with an open
        /// line, rested (BotTuning.hunterOilRest), and able to fire there and then. The benchmark reads what holds the gun back.</summary>
        public float GunWindowSeconds { get; private set; }
        public float GunLineSeconds { get; private set; }
        public float GunRestedSeconds { get; private set; }
        public float GunReadySeconds { get; private set; }

        private void NoteGunWindow(bool lineOpen, bool rested, bool ready)
        {
            float dt = Time.deltaTime;
            GunWindowSeconds += dt;
            if (lineOpen) GunLineSeconds += dt;
            if (rested) GunRestedSeconds += dt;
            if (ready) GunReadySeconds += dt;
        }

        private void LoopTick(float distance, Vector3 delta)
        {
            float bearing = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
            if (distance > BotKitRules.LoopRange) { _closeSince = -1f; return; }
            if (_closeSince < 0f || _loopTarget != _target)
            {
                _loopTarget = _target; _closeSince = Time.time; _loopSweep = 0f; _lastBearing = bearing;
                return;
            }
            _loopSweep += Mathf.Abs(Mathf.DeltaAngle(_lastBearing, bearing)); _lastBearing = bearing;
        }

        private bool Looping => _closeSince >= 0f && _loopTarget == _target && BotKitRules.Looping(Time.time - _closeSince, _loopSweep);

        // A guest dodging about near him gets a slip trap poured where they're about to run (BotKitRules.ChaseTrapSpot). Not on
        // Easy; one look every ChaseTrapRest seconds whether it pours or not (a wall in the way, a table top).
        private void ChaseTrapTick(MatchStateNetwork match)
        {
            if (!SoloMatch.Tuning.hunterUsesKit || match == null || match.OilTraps == null || match.OilTrapCharges.Value <= 0 ||
                Time.time - _chaseTrapAt < BotKitRules.ChaseTrapRest || !match.CanPourOilTrap(_actor)) return;
            if (!BotKitRules.ChaseTrapSpot(transform.position, transform.forward, _target.transform.position, CurrentVelocity(_target), Looping, out Vector3 spot)) return;
            if (!UnityEngine.AI.NavMesh.SamplePosition(spot, out var ground, 1f, UnityEngine.AI.NavMesh.AllAreas) ||
                Mathf.Abs(ground.position.y - transform.position.y) > OilTrapRules.MaxPourRise) return;
            _trapSpots.Clear();
            for (int i = 0; i < match.OilTraps.Count; i++) _trapSpots.Add(match.OilTraps[i].position);
            if (OilTrapRules.TooClose(ground.position, _trapSpots)) return;
            _chaseTrapAt = Time.time;
            if (!match.PlaceOilTrapServer(_actor, ground.position, out _)) return;
            TrapsPoured++; ChaseTraps++; _closeSince = -1f;
        }

        private void Patrol()
        {
            if (PlantTrap(MatchStateNetwork.Instance)) return;
            EnsurePatrol();
            if (_patrolPoints.Length == 0) return;
            // Coming back from a chase, search or lead: the route in hand is not a patrol route.
            bool resumed = !_patrolling; _patrolling = true;
            float remaining = _patrolIndex >= 0 ? Vector3.Distance(transform.position, _patrolPoints[_patrolIndex]) : float.PositiveInfinity;
            bool arrived = !resumed && (remaining < 1.2f || (_route.Reached && remaining < 3f));
            if (arrived)
            {
                // A player walking past would see the search prompt on an occupied spot; so does the bot.
                var spot = _patrolSpots[_patrolIndex];
                if (spot && spot.CanInteract(_actor)) spot.InteractServer(_actor);
                _memory.MarkVisited(_patrolIndex, Time.time);
            }
            // Back from a watch, a trap or a lead with the patrol point still ahead and time left to reach it: carry on there.
            // Picking afresh every time sent him somewhere new after each interruption, so a far corner was never reached.
            if (resumed && _patrolIndex >= 0 && Time.time < _patrolAt && remaining > 3f && !Avoided(_patrolPoints[_patrolIndex]) &&
                _route.SetDestination(_patrolPoints[_patrolIndex], true)) return;
            if (resumed || _patrolIndex < 0 || arrived || !_route.HasRoute || _route.Reached || Time.time >= _patrolAt)
            {
                bool cold = Cold && CollectHotSpots(MatchStateNetwork.Instance);
                int next = _memory.PickPatrol(_patrolPoints, Time.time, ReachableLength, _ => Random.value, _patrolIndex, cold ? HotSpot : (System.Func<int, float>)null);
                if (next >= 0 && _route.SetDestination(_patrolPoints[next], true))
                {
                    // Long enough to get there at a jog, however far across the map it is.
                    _patrolIndex = next; _patrolAt = Time.time + Mathf.Max(35f, PathLength(_patrolPoints[next]) / 3.5f + 10f);
                }
                // Nowhere on the whole map he can walk to: more likely him than the map (BotFooting looks now).
                else { _patrolAt = Time.time + 1; _footing.Suspect(); }
            }
        }
    }
}
