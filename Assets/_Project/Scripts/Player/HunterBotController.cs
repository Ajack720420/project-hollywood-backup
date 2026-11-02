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
    public sealed class HunterBotController : MonoBehaviour
    {
        // How long a fresh sighting is chased to where the survivor was heading before searching around it.
        private const float InvestigateSeconds = 7f;
        private const float SearchRadius = 9f, SearchSeconds = 18f, SpotSeconds = 6f;
        private const int SearchSpots = 4;
        private const float PatrolSweepRadius = 5f;
        // Receipts mode: every leak happens at one of two payphones, so he stands watch over one now and then.
        private const float WatchSeconds = 9f, WatchRadius = 7f, PatrolSprintDistance = 12f;

        private struct Track { public Vector3 position, velocity; public float at; }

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
            HidingSpotInteractable.SoundServer += OnHidingSpotSound;
        }
        private void OnDisable()
        {
            MatchStateNetwork.RingHeard -= OnRingHeard;
            MatchStateNetwork.LeakHeard -= OnLeakHeard;
            MatchStateNetwork.TraitorTip -= OnTraitorTip;
            MatchStateNetwork.SweepSeenServer -= OnSweep;
            HidingSpotInteractable.SoundServer -= OnHidingSpotSound;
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

        private float SprintSpeed => GameConfig.Instance != null ? GameConfig.Instance.hunterSprintSpeed : 5.25f;

        private void Update()
        {
            if (!_actor.IsSpawned || !_actor.IsServer || _actor.Role.Value != PlayerRole.Hunter ||
                (!_actor.IsBot.Value && !(_actor.IsOwner && BotMatchRequested))) return;
            if (SoloMatch.Paused) return;
            if (!_actor.CanActServer) { _route.Stop(); return; }
            if (Time.time >= _senseAt) Sense();
            if (_actor.ActionBusy) { State = HunterBrainState.Attack; _route.Stop(); return; }
            if (DealTick(MatchStateNetwork.Instance)) return;
            // The Blackout Shades nearby and nobody in sight: go and pick them up.
            var shadesMatch = MatchStateNetwork.Instance;
            if (shadesMatch != null && shadesMatch.ShadesOut.Value && !_actor.HasShades.Value && !Sees(_target) &&
                Vector3.Distance(shadesMatch.ShadesAt.Value, transform.position) < 30f && _route.SetDestination(shadesMatch.ShadesAt.Value))
            { _route.Tick(true); return; }
            // His power case (DiddyPowerSetRules) within reach and nobody in sight: go and open it.
            if (shadesMatch != null && shadesMatch.PowerCase.Value != DiddyPower.None && !Sees(_target) &&
                Vector3.Distance(shadesMatch.PowerCaseAt.Value, transform.position) < PowerCaseDetour && _route.SetDestination(shadesMatch.PowerCaseAt.Value))
            { _route.Tick(true); return; }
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
            if (raid && !visible)
            {
                GuardExit(match, out bool guardSprint, out bool holding);
                if (!holding) _route.Tick(guardSprint);
                return;
            }
            if (visible)
            {
                _investigating = true; _followingLead = false; _patrolling = false; _searchQueue.Clear();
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
                float swingFrom = Time.time < _closeInUntil ? CombatAimRules.BotCloseSwingDistance : CombatAimRules.BotSwingDistance;
                bool close = distance < CombatAimRules.BotSwingDistance;
                if (distance < swingFrom && Mathf.Abs(_target.transform.position.y - transform.position.y) < .8f &&
                    GameplayPhysics.HasLineOfSight(transform.position + Vector3.up * .9f, _target.transform.position + Vector3.up * .9f, transform, _target.transform))
                {
                    // Keep running at them while the swing winds up, as a player does: stopping to square up hands a 6 m/s
                    // guest the gap, and the lunge carries the axe in.
                    State = HunterBrainState.Attack;
                    if (distance > 1.3f && _route.SetDestination(_target.transform.position)) _route.Tick(true);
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
                // A guest out of reach but in range of the oil gun: square up and pull them in, as a player would. Only a
                // small turn is worth it; a big one gives away more ground than the shot wins back.
                if (SoloMatch.Tuning.hunterUsesOilGun && distance > 4 && distance < OilArsenalRules.Range - 2f && facing > .7f && !_target.IsOilSliding.Value &&
                    _actor.OilFireCooldown.Value <= 0 && _actor.OilGunPressure.Value > 0 && _actor.HasClearOilShotTo(_target, out float pitch))
                {
                    if (facing > .985f) { _actor.PerformOilGunServer(pitch); if (_actor.ActionBusy) { _route.Stop(); return; } }
                    else
                    {
                        State = HunterBrainState.Chase;
                        float aim = Quaternion.LookRotation(delta).eulerAngles.y;
                        _actor.SetBotInputServer(Vector2.zero, Mathf.MoveTowardsAngle(transform.eulerAngles.y, aim, 720 * Time.deltaTime), false);
                        return;
                    }
                }
                State = HunterBrainState.Chase;
                // Cut the corner they are running for (Sense only predicts a walkable point, else their position); up close,
                // go straight for them.
                if (_route.SetDestination(close ? _target.transform.position : _chasePoint)) _unreachableAt = -1;
                else if (_unreachableAt < 0) _unreachableAt = Time.time;
                else if (Time.time - _unreachableAt > 1.2f)
                {
                    _memory.Resolve(_lastSeen, HunterSearchMemory.MergeRadius);
                    _target = null; _seenAt = -100; _investigating = false; _patrolAt = 0; _route.Clear();
                }
                // Flat out for as long as the guest is in sight: inside four metres is exactly where a walk gave them the gap
                // (the swing branch above takes over once he is in reach).
                sprint = true;
            }
            else if (_investigating)
            {
                State = HunterBrainState.Investigate; _patrolling = false;
                _route.SetDestination(_chasePoint);
                float remaining = Vector3.Distance(transform.position, _chasePoint);
                // Search where they vanished once there, or when the trail has gone cold on the way.
                if (remaining < 1.2f || (_route.Reached && remaining < 2.5f) || Time.time - _seenAt >= InvestigateSeconds)
                {
                    // This search covers their last sighting; only fresh sounds should bring the hunter back.
                    _investigating = false;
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
            _route.Tick(sprint);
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
                if (_dealTable < 0 || !match.TableFree(_dealTable)) _dealTable = ClosestTable(match);
                if (_dealTable < 0) { _actor.DropCarriedGuestServer(false); return false; }
                if (!_route.SetDestination(match.DealTables[_dealTable].position)) { _dealTable = -1; return true; }
                _route.Tick(true);
                return true;
            }
            _dealTable = -1;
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
                    if (_route.SetDestination(downed.transform.position)) { _route.Tick(best > 4f); return true; }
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

        // Offer this guest the deal? Only while he can, and only with a free table close enough to carry them to before they
        // wriggle out. Weighed once per down.
        private ulong _weighedGuest = ulong.MaxValue;
        private double _weighedSince;
        private bool _weighedOffer;

        private bool OfferDeal(MatchStateNetwork match, NetworkPlayerCharacter guest)
        {
            if (!match.CanOfferDeal) return false;
            if (_weighedGuest != guest.NetworkObjectId || _weighedSince != guest.Deal.Value.since)
            {
                _weighedGuest = guest.NetworkObjectId; _weighedSince = guest.Deal.Value.since;
                int table = ClosestTable(match);
                float length = table >= 0 ? PathLength(match.DealTables[table].position) : -1f;
                _weighedOffer = length >= 0f && length <= DealRules.BotCarryReach;
            }
            return _weighedOffer;
        }

        private int ClosestTable(MatchStateNetwork match)
        {
            int best = -1; float bestLength = float.PositiveInfinity;
            for (int i = 0; i < match.DealTables.Count; i++)
            {
                if (!match.TableFree(i)) continue;
                float length = PathLength(match.DealTables[i].position);
                if (length >= 0f && length < bestLength) { bestLength = length; best = i; }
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
            XRayTick(everyone);
            if (_target && (!_target.IsAlive.Value || _target.Role.Value != PlayerRole.Survivor)) _target = null;
            if (!_target || (!Sees(_target) && Time.time - _seenAt > 4))
            {
                NetworkPlayerCharacter best = null; float bestCost = float.PositiveInfinity;
                foreach (var candidate in everyone)
                {
                    if (!Sees(candidate)) continue;
                    float cost = PathLength(candidate.transform.position);
                    if (cost >= 0 && cost < bestCost) { bestCost = cost; best = candidate; }
                }
                _target = best;
            }
            if (Sees(_target))
            {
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

        // Ground velocity from successive sense samples; used to lead a chase and to aim a search.
        private void TrackSurvivors(NetworkPlayerCharacter[] everyone)
        {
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
                if (_tracks.TryGetValue(survivor, out var track) && Time.time - track.at > .05f && Time.time - track.at < 1f)
                {
                    Vector3 velocity = (position - track.position) / (Time.time - track.at); velocity.y = 0;
                    // A teleport (spawn, hide, vault) is not running speed.
                    if (velocity.magnitude > 15f) velocity = Vector3.zero;
                    track.velocity = Vector3.Lerp(track.velocity, velocity, .6f);
                }
                else track.velocity = Vector3.zero;
                track.position = position; track.at = Time.time;
                _tracks[survivor] = track;
            }
            if (_tracks.Count > everyone.Length)
            {
                var gone = new List<NetworkPlayerCharacter>();
                foreach (var entry in _tracks) if (!entry.Key || Time.time - entry.Value.at > 2f) gone.Add(entry.Key);
                foreach (var key in gone) _tracks.Remove(key);
            }
        }

        private Vector3 CurrentVelocity(NetworkPlayerCharacter survivor) =>
            survivor && _tracks.TryGetValue(survivor, out var track) ? track.velocity : Vector3.zero;

        // Footsteps carry as far for the bot as they do for a player: crouching is near silent, walls muffle.
        private void Listen(NetworkPlayerCharacter[] everyone)
        {
            Vector3 ear = transform.position + Vector3.up * 1.35f;
            foreach (var survivor in everyone)
            {
                if (!survivor || !survivor.IsSpawned || !survivor.IsAlive.Value ||
                    survivor.Role.Value != PlayerRole.Survivor || survivor.IsHidden.Value) continue;
                long subject = (long)survivor.NetworkObjectId;
                // Someone in view other than the chase target is remembered for after the chase.
                if (Sees(survivor))
                {
                    if (survivor != _target) _memory.Report(survivor.transform.position, HunterLeadSource.Sight, 1f, Time.time, subject);
                    continue;
                }
                float speed = CurrentVelocity(survivor).magnitude;
                float distance = Vector3.Distance(survivor.transform.position, transform.position);
                float hearing = SoloMatch.Tuning.hunterHearing * MatchStateNetwork.HearingFactor;
                if (distance > HunterSearchMemory.HearingRange(speed, survivor.IsCrouching.Value, survivor.IsSprinting.Value, true) * hearing) continue;
                bool open = GameplayPhysics.HasLineOfSight(ear, survivor.transform.position + Vector3.up, transform, survivor.transform);
                float range = HunterSearchMemory.HearingRange(speed, survivor.IsCrouching.Value, survivor.IsSprinting.Value, open) * hearing;
                if (distance > range) continue;
                Vector3 heard = HunterSearchMemory.PerceivedPosition(survivor.transform.position, transform.position, Random.value, Random.value);
                _memory.Report(heard, HunterLeadSource.Footstep, 1f - .6f * distance / range, Time.time, subject);
            }
        }

        // Hard and Nightmare solo: now and then Diddy gets a hunch about the nearest guest, hidden or not, and goes to
        // search roughly where they are. The first hunch comes one full interval into his hunt.
        private const float PowerCaseDetour = 45f, XRayAfterLostSeconds = 10f;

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
                if (!survivor || !survivor.IsSpawned || !survivor.IsAlive.Value || survivor.Role.Value != PlayerRole.Survivor) continue;
                float distance = (survivor.transform.position - transform.position).sqrMagnitude;
                if (distance < best) { best = distance; nearest = survivor; }
            }
            if (!nearest) return;
            Vector2 offset = Random.insideUnitCircle * 4f;
            Vector3 guess = nearest.transform.position + new Vector3(offset.x, 0, offset.y);
            guess = UnityEngine.AI.NavMesh.SamplePosition(guess, out var hit, 3f, UnityEngine.AI.NavMesh.AllAreas) ? hit.position : nearest.transform.position;
            _memory.Report(guess, HunterLeadSource.Footstep, .9f, Time.time);
            MatchStateNetwork.Instance?.WarnOfHunchServer(nearest);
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
                if (!_memory.TryBest(Time.time, PathLength, out var lead) || !_route.SetDestination(lead.position, true))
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
            far = Vector3.Distance(transform.position, _leadPoint) > 8f;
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
                    float length = PathLength(hit.position);
                    if (length < 0) continue;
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
            _nextWatchAt = Time.time + Random.Range(14f, 24f);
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

        // Anywhere the hunter walks counts as swept, so patrols drift toward the parts of the map left alone longest.
        private void SweepPatrolPoints()
        {
            if (_patrolPoints == null) return;
            for (int i = 0; i < _patrolPoints.Length; i++)
                if ((_patrolPoints[i] - transform.position).sqrMagnitude < PatrolSweepRadius * PatrolSweepRadius)
                    _memory.MarkVisited(i, Time.time);
        }

        // ---------------------------------------------------------------- slip traps
        // On patrol, with a trap in hand, the bot goes to plant it where guests have to go: in front of a tip-line phone
        // (where callers stand), on a receipt lying about, and at the way out once the Feds raid. Spots already covered by
        // one of his traps are skipped; anything over PlantDetour metres away isn't worth the walk.
        private const float PlantDetour = 32f, PlantReach = 2.2f;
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
                    if (OilTrapRules.TooClose(spot, covered)) continue;
                    float d = Vector3.Distance(transform.position, spot);
                    if (d < best) { best = d; _plantSpot = spot; }
                }
            }
            if (_plantSpot == null) return false;
            Vector3 at = _plantSpot.Value;
            Vector3 flat = at - transform.position; flat.y = 0f;
            if (flat.magnitude <= PlantReach)
            {
                match.PlaceOilTrapServer(_actor, at, out _);
                _plantSpot = null; _nextPlantLook = Time.time + 4f; _patrolling = false;
                return false;
            }
            if (!_route.SetDestination(at, true)) { _plantSpot = null; return false; }
            _patrolling = false;
            return true;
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
            if (resumed || _patrolIndex < 0 || arrived || !_route.HasRoute || _route.Reached || Time.time >= _patrolAt)
            {
                int next = _memory.PickPatrol(_patrolPoints, Time.time, PathLength, _ => Random.value, _patrolIndex);
                if (next >= 0 && _route.SetDestination(_patrolPoints[next], true)) { _patrolIndex = next; _patrolAt = Time.time + 35; }
                else _patrolAt = Time.time + 1;
            }
        }
    }
}
