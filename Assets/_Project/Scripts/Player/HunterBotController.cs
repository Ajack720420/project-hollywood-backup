using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Interaction;
using UnityEngine;

namespace ProjectHollywood.Player
{
    public enum HunterBrainState { Patrol, Investigate, Chase, ApproachDoor, Attack, Recover, Search }
    [RequireComponent(typeof(NetworkPlayerCharacter), typeof(BotPathFollower))]
    public sealed class HunterBotController : MonoBehaviour
    {
        private NetworkPlayerCharacter _actor, _target;
        private BotPathFollower _route;
        private Vector3 _lastSeen;
        private float _seenAt = -100, _senseAt, _patrolAt;
        private float _unreachableAt = -1;
        private int _patrolIndex;
        private Transform[] _patrolPoints;
        public HunterBrainState State { get; private set; }
        public static bool BotMatchRequested => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-botMatch") >= 0;
        private void Awake()
        {
            _actor = GetComponent<NetworkPlayerCharacter>(); _route = GetComponent<BotPathFollower>();
            var points = new System.Collections.Generic.List<Transform>();
            foreach (var spot in FindObjectsByType<HidingSpotInteractable>()) if (spot.entryPoint) points.Add(spot.entryPoint);
            _patrolPoints = points.ToArray();
        }
        private void OnEnable() => MatchStateNetwork.RingHeard += OnRingHeard;
        private void OnDisable() => MatchStateNetwork.RingHeard -= OnRingHeard;

        // A ringing burner is the loudest thing on the block: go check it out.
        private void OnRingHeard(Vector3 position)
        {
            if (_actor == null || !_actor.IsServer || Sees(_target) ||
                Vector3.Distance(position, transform.position) > Gameplay.ReceiptRules.RingHearingRange) return;
            _lastSeen = position; _seenAt = Time.time - 1f;
        }

        private bool Sees(NetworkPlayerCharacter candidate)
        {
            if (!candidate || !candidate.IsSpawned || !candidate.IsAlive.Value || candidate.Role.Value != PlayerRole.Survivor || candidate.IsHidden.Value) return false;
            Vector3 delta = candidate.transform.position - transform.position;
            return delta.sqrMagnitude < 24 * 24 && (delta.sqrMagnitude < 4 * 4 || Vector3.Dot(transform.forward, delta.normalized) > -.25f) &&
                GameplayPhysics.HasLineOfSight(transform.position + Vector3.up * 1.35f, candidate.transform.position + Vector3.up, transform, candidate.transform);
        }
        private void Update()
        {
            if (!_actor.IsSpawned || !_actor.IsServer || _actor.Role.Value != PlayerRole.Hunter ||
                (!_actor.IsBot.Value && !(_actor.IsOwner && BotMatchRequested))) return;
            if (!_actor.CanActServer) { _route.Stop(); return; }
            if (Time.time >= _senseAt)
            {
                _senseAt = Time.time + .25f;
                if (_target && (!_target.IsAlive.Value || _target.Role.Value != PlayerRole.Survivor)) _target = null;
                if (!_target || (!Sees(_target) && Time.time - _seenAt > 4))
                {
                    NetworkPlayerCharacter best = null; float bestCost = float.PositiveInfinity;
                    foreach (var candidate in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                    {
                        if (!Sees(candidate)) continue;
                        var path = new UnityEngine.AI.NavMeshPath();
                        if (!BotNavigationWorld.Path(transform.position, candidate.transform.position, path, out _)) continue;
                        float cost = BotNavigationWorld.Length(path);
                        if (cost < bestCost) { bestCost = cost; best = candidate; }
                    }
                    _target = best;
                }
                if (Sees(_target)) { _lastSeen = _target.transform.position; _seenAt = Time.time; }
            }
            if (_actor.ActionBusy) { State = HunterBrainState.Attack; _route.Stop(); return; }
            var match = MatchStateNetwork.Instance;
            if (match != null && match.ReceiptMode.Value)
                for (int i = 0; i < match.Receipts.Count; i++)
                    if (match.CanGrabReceipt(_actor, i)) { match.InteractReceiptServer(_actor, i); break; }
            bool visible = Sees(_target);
            if (visible)
            {
                Vector3 delta = _target.transform.position - transform.position; delta.y = 0;
                float distance = delta.magnitude;
                float facing = distance > .01f ? Vector3.Dot(transform.forward, delta / distance) : 1;
                if (distance < 7f && _actor.ShoutReady && (_target.CarriedReceipt.Value >= 0 || _target.UploadProgress.Value > 0f || distance > 3f))
                    _actor.PerformShoutServer();
                if (distance < 2.05f && Mathf.Abs(_target.transform.position.y - transform.position.y) < .8f)
                {
                    float yaw = Quaternion.LookRotation(delta.sqrMagnitude > .01f ? delta : transform.forward).eulerAngles.y;
                    _actor.SetBotInputServer(Vector2.zero, Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, 300 * Time.deltaTime), false);
                    if (facing > .82f) { State = HunterBrainState.Attack; _actor.PerformPrimaryAttackServer(); }
                    return;
                }
                if (distance > 5 && distance < 13 && facing > .98f && !_target.IsOilSliding.Value && _actor.OilFireCooldown.Value <= 0 && _actor.OilGunPressure.Value > 0 &&
                    _actor.HasClearOilShotTo(_target, out float pitch))
                { _actor.PerformOilGunServer(pitch); if (_actor.ActionBusy) { _route.Stop(); return; } }
                State = HunterBrainState.Chase;
                if (_route.SetDestination(_lastSeen)) _unreachableAt = -1;
                else if (_unreachableAt < 0) _unreachableAt = Time.time;
                else if (Time.time - _unreachableAt > 1.2f)
                { _target = null; _seenAt = -100; _patrolAt = 0; _route.Clear(); }
            }
            else if (Time.time - _seenAt < 7)
            {
                State = HunterBrainState.Investigate; _route.SetDestination(_lastSeen);
                if (_route.Reached)
                {
                    State = HunterBrainState.Search;
                    foreach (var spot in FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None))
                    {
                        if (!spot.IsOccupied.Value || Vector3.Distance(spot.transform.position, _lastSeen) >= 3) continue;
                        if (spot.CanInteract(_actor)) { spot.InteractServer(_actor); break; }
                        var door = spot.GetComponentInChildren<BuiltInClosetDoor>();
                        if (door && door.CanInteract(_actor)) { door.InteractServer(_actor); break; }
                    }
                }
            }
            else
            {
                State = HunterBrainState.Patrol;
                if (match != null && match.RaidGateOpen)
                {
                    // Can't stop, won't stop: camp the only way out.
                    if (!_route.HasRoute || _route.Reached && Vector3.Distance(transform.position, match.EscapePoint) > 6f)
                        _route.SetDestination(match.EscapePoint + (transform.position - match.EscapePoint).normalized * 4f, true);
                    _route.Tick(false);
                    return;
                }
                var points = _patrolPoints.Length > 0 ? _patrolPoints : MatchStateNetwork.Instance != null ? MatchStateNetwork.Instance.survivorSpawnPoints : null;
                if (points != null && points.Length > 0 && (Time.time >= _patrolAt || !_route.HasRoute || _route.Reached))
                {
                    _patrolAt = Time.time + 35;
                    for (int i = 0; i < points.Length; i++)
                    { var point = points[_patrolIndex++ % points.Length]; if (point && _route.SetDestination(point.position, true)) break; }
                }
            }
            _route.Tick(visible && Vector3.Distance(transform.position, _lastSeen) > 4);
            if (_route.Recovering) State = HunterBrainState.Recover;
            else if (_route.CrossingDoor) State = HunterBrainState.ApproachDoor;
        }
    }
}
