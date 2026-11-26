using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Player
{
    [RequireComponent(typeof(NetworkPlayerCharacter))]
    public sealed class BotPathFollower : MonoBehaviour
    {
        private const float DoorWaitLimit = .95f;
        // A bot used to stop dead for any turn over 48 degrees and come round at 300 degrees a second: every new destination
        // and every sharp corner was a stand-still, and a running bot stuttered every few seconds (about 5 a minute each, the
        // commonest thing a viewer would notice). Now it turns at the pace a player's stick does and keeps going through
        // anything short of a U-turn, at the reduced speed it already uses past 20 degrees.
        private const float TurnRate = 600f, TurnInPlace = 100f;
        // Ground covered toward the next corner since the last progress that counts as progress in itself (Tick).
        private const float CoveredGround = .35f;
        // Drive() will not steer toward a point this close, so CornerPassed() must retire any
        // corner inside it. A gap between the two thresholds stranded the bot permanently.
        private const float ArrivalRadius = .1f;
        private const float MaxArrivalRise = 1f;
        // Extra room between a swinging leaf's reach and the controller while it waits.
        private const float SwingMargin = .05f;
        private static readonly float[] StandOffAngles = { 60, 45, 75, 30 };
        private static readonly float[] StandOffOffsets = { .15f, .3f, .5f };
        private NetworkPlayerCharacter _actor;
        private float _radius;
        // Corner ranges that lead through a door that was closed when planned: [first, last] = entry -> exit.
        private readonly System.Collections.Generic.List<(int first, int last, DoorInteractable door)> _gates =
            new System.Collections.Generic.List<(int, int, DoorInteractable)>();
        private NavMeshPath _path;
        private CapsuleCollider _clearanceProbe;
        private Vector3[] _corners;
        private int _corner;
        private float _planAfter, _progressAt, _bestRemaining, _recoverUntil, _tickedAt = -100f;
        private Vector3 _destination, _recoveryPoint, _lastSafe, _previousSafe;
        private DoorInteractable _door;
        private BuiltInClosetDoor _closetDoor;
        private float _doorDeadline;
        private float _doorSide, _recoveryStarted = -1;
        private bool _doorReplanned;
        private bool _preciseRecovery;
        private DoorInteractable _swingDoor;
        private float _doorClearAt;
        private string _lastBlocker;
        private Vector3 _blockedPosition, _blockedDirection;
        public bool Reached => _corners != null && _corner >= _corners.Length;
        public bool HasRoute => _corners != null;
        /// <summary>Metres of route still to walk (0 with none).</summary>
        public float RemainingDistance => Remaining();
        /// <summary>Where the last SetDestination asked to go (sampled onto the navmesh when a path was found).</summary>
        public Vector3 Destination => _destination;
        public bool Recovering => Time.time < _recoverUntil;
        public bool CrossingDoor => _door != null || _closetDoor != null;

        /// <summary>
        /// The way still ahead on the route being walked, read-only: where the bot stands, then every corner it has yet to
        /// pass (a brain weighing whether the route still makes sense must look at this, not at a straight line to where
        /// the route ends). False, and nothing in <paramref name="into"/>, when there is no route or it is walked out.
        /// </summary>
        public bool RouteAhead(System.Collections.Generic.List<Vector3> into)
        {
            into.Clear();
            if (_corners == null || _corner >= _corners.Length) return false;
            into.Add(transform.position);
            for (int i = _corner; i < _corners.Length; i++) into.Add(_corners[i]);
            return true;
        }
        public int Recoveries { get; private set; }
        public int DoorsOpened { get; private set; }
        public int DoorsCrossed { get; private set; }
        public int ResolvedRecoveries { get; private set; }
        private void Awake()
        {
            _actor = GetComponent<NetworkPlayerCharacter>();
            _path = new NavMeshPath();
            _clearanceProbe = BotCollisionSteering.CreateProbe(transform);
            var controller = GetComponent<CharacterController>();
            _radius = controller ? controller.radius : .38f;
            _lastSafe = _previousSafe = transform.position;
        }
        /// <summary>Stand still (a brain asking: it has something else to do this frame).</summary>
        public void Stop() => Stop("brain");
        private void Stop(string why) { NoteInput(false, why); if (_actor && _actor.IsServer) _actor.SetBotInputServer(Vector2.zero, transform.eulerAngles.y, false); }

        // ---------------------------------------------------------------- hitches (diagnostics)
        // A hitch: running for a good second, standing for under half a second, running again. On screen it is a runner who
        // stutters every few seconds. Counted by why the bot stood (tests and the benchmark).
        public readonly System.Collections.Generic.Dictionary<string, int> Hitches = new System.Collections.Generic.Dictionary<string, int>();
        private string _stopWhy;
        private float _movingSince = -1f, _stoppedAt = -1f, _newGoalAt = -100f;

        private void NoteInput(bool moving, string why)
        {
            if (moving)
            {
                if (_stoppedAt >= 0f && Time.time - _stoppedAt < .5f && _movingSince >= 0f && _stoppedAt - _movingSince > 1f)
                    Hitches[_stopWhy] = Hitches.TryGetValue(_stopWhy, out int n) ? n + 1 : 1;
                if (_stoppedAt >= 0f || _movingSince < 0f) _movingSince = Time.time;
                _stoppedAt = -1f;
            }
            else if (_stoppedAt < 0f) { _stoppedAt = Time.time; _stopWhy = why; }
        }
        public void Clear() { _corners = null; _door = null; _closetDoor = null; _swingDoor = null; _recoverUntil = 0; _preciseRecovery = false; _recoveryStarted = -1; Stop(); }

        public bool SetDestination(Vector3 destination, bool force = false)
        {
            if (Recovering) { _destination = destination; return true; }
            if (!force && _corners != null && Vector3.Distance(destination, _destination) < .9f) return true;
            if (!force && Time.time < _planAfter) return HasRoute;
            _planAfter = Time.time + .35f; _stallPlans++;
            if (!BotNavigationWorld.Path(transform.position, destination, _path, out var sampled))
            {
                _destination = destination; _corners = null; Stop("no path");
                // An opening leaf may carve navigation under the controller. Physically
                // back out to connected ground instead of waiting forever off the mesh.
                if (!NavMesh.SamplePosition(transform.position,out _,.15f,NavMesh.AllAreas)) Recover("no path, start off mesh");
                return Recovering;
            }
            bool startingRoute = _corners == null;
            if (Vector3.Distance(_destination, sampled) > 2f) _newGoalAt = Time.time;
            if (Vector3.Distance(_destination,sampled)>2) _recoveryStarted=-1;
            _destination = sampled; _corners = BotNavigationWorld.Corners(_path); _corner = _corners.Length > 1 ? 1 : 0;
            CentreRequiredDoorways();
            _bestRemaining = Remaining();
            if (startingRoute) MarkProgress();
            return true;
        }

        private float Remaining()
        {
            if (_corners == null || _corner >= _corners.Length) return 0;
            float d = Vector3.Distance(transform.position, _corners[_corner]);
            for (int i = _corner + 1; i < _corners.Length; i++) d += Vector3.Distance(_corners[i - 1], _corners[i]);
            return d;
        }

        private void CentreRequiredDoorways()
        {
            _gates.Clear();
            var requests=new System.Collections.Generic.List<(Vector3 point,DoorInteractable gate)>();
            var used=new System.Collections.Generic.HashSet<DoorInteractable>();
            var doors=FindObjectsByType<DoorInteractable>();
            for (int i=1;i<_corners.Length;i++)
            {
                var crossings=new System.Collections.Generic.List<(float along,Vector3 entry,Vector3 exit,DoorInteractable door)>();
                foreach (var door in doors)
                {
                    if (!door.IsSpawned || !door.blockingCollider || used.Contains(door)) continue;
                    Vector3 centre=door.TraversalCenter, normal=door.TraversalNormal;
                    float a=Vector3.Dot(_corners[i-1]-centre,normal), b=Vector3.Dot(_corners[i]-centre,normal);
                    if (a*b>=0 || Mathf.Abs(a-b)<.001f) continue;
                    float along=a/(a-b); var foot=Vector3.Lerp(_corners[i-1],_corners[i],along);
                    Vector3 lateral=foot-centre; lateral.y=0; lateral-=normal*Vector3.Dot(lateral,normal);
                    if (lateral.magnitude>.7f || Mathf.Abs(foot.y-door.blockingCollider.bounds.min.y)>.5f) continue;
                    centre.y=foot.y; normal*=Mathf.Sign(a);
                    if (!NavMesh.SamplePosition(centre+normal*.95f,out var entry,.5f,NavMesh.AllAreas) ||
                        !NavMesh.SamplePosition(centre-normal*.95f,out var exit,.5f,NavMesh.AllAreas) ||
                        Vector3.Dot(entry.position-centre,normal)<.4f || Vector3.Dot(exit.position-centre,normal)>-.4f) continue;
                    bool closed=!door.IsOpen.Value;
                    used.Add(door); crossings.Add((along,closed ? SwingStandOff(door,centre,normal,entry.position) : entry.position,exit.position,closed ? door : null));
                }
                crossings.Sort((a,b)=>a.along.CompareTo(b.along));
                foreach (var crossing in crossings) {requests.Add((crossing.entry,null));requests.Add((crossing.exit,crossing.door));}
            }
            if (requests.Count==0) return;
            requests.Add((_destination,null)); var corners=new System.Collections.Generic.List<Vector3>();
            var gates=new System.Collections.Generic.List<(int,int,DoorInteractable)>();
            Vector3 from=transform.position;
            foreach (var request in requests)
            {
                if (!BotNavigationWorld.Path(from,request.point,_path,out _)) return;
                var part=BotNavigationWorld.Corners(_path); int first=corners.Count;
                for (int i=1;i<part.Length;i++) corners.Add(part[i]);
                if (request.gate && corners.Count>first) gates.Add((first,corners.Count-1,request.gate));
                from=request.point;
            }
            if (corners.Count>0) { _corners=corners.ToArray(); _corner=0; _gates.AddRange(gates); }
        }

        // A leaf that swings toward the bot sweeps the usual waiting spot, and the swing can shove the
        // controller behind the open leaf, where neither the navmesh nor physics leaves a way out.
        // Wait where the open leaf cannot reach instead, on the latch side of the sweep.
        private Vector3 SwingStandOff(DoorInteractable door, Vector3 centre, Vector3 normal, Vector3 entry)
        {
            if (!door.hingePivot || Vector3.Dot(door.OpenLeafCenter-door.TraversalCenter,normal)<=0) return entry;
            Vector3 hinge=door.hingePivot.position, latch=door.TraversalCenter-hinge; latch.y=0;
            float clear=2*latch.magnitude+_radius+SwingMargin;
            if (Flat(entry-hinge).magnitude>=clear) return entry;
            latch.Normalize();
            foreach (float offset in StandOffOffsets)
            foreach (float angle in StandOffAngles)
            {
                // Sampling near a wall can pull the requested point back toward the hinge.
                // Leave room for that projection and the follower's arrival radius.
                Vector3 wish=hinge+(latch*Mathf.Cos(angle*Mathf.Deg2Rad)+normal*Mathf.Sin(angle*Mathf.Deg2Rad))*(clear+offset); wish.y=centre.y;
                if (!NavMesh.SamplePosition(wish,out var hit,.3f,NavMesh.AllAreas) || Mathf.Abs(hit.position.y-centre.y)>.35f ||
                    Flat(hit.position-hinge).magnitude<clear+.06f || Vector3.Dot(hit.position-centre,normal)<.4f ||
                    NavMesh.Raycast(hit.position,entry,out _,NavMesh.AllAreas) ||
                    BotCollisionSteering.Blocker(entry,hit.position-entry,Vector3.Distance(entry,hit.position),transform,_clearanceProbe)) continue;
                return hit.position;
            }
            return entry;
        }

        private static Vector3 Flat(Vector3 v) { v.y=0; return v; }

        // Collision recovery can encounter a door before the planned waiting corner.
        // Apply the same clearance rule to every opening request, using the actor's actual position.
        private bool ClearDoorSwing(DoorInteractable door)
        {
            if (!door.hingePivot || door.IsOpen.Value) return true;
            Vector3 centre = door.TraversalCenter, normal = door.TraversalNormal;
            normal *= Mathf.Sign(Vector3.Dot(transform.position - centre, normal));
            if (Vector3.Dot(door.OpenLeafCenter - centre, normal) <= 0) return true;
            Vector3 hinge = door.hingePivot.position;
            float clear = 2 * Flat(centre - hinge).magnitude + _radius + SwingMargin;
            if (Flat(transform.position - hinge).magnitude >= clear) return true;
            if (!door.SweepIntersects(_clearanceProbe, transform.position, transform.rotation, _radius)) return true;
            centre.y = transform.position.y;
            Vector3 wait = SwingStandOff(door, centre, normal, transform.position);
            _door = null; _closetDoor = null; Stop("door swing wait");
            if (Flat(wait - hinge).magnitude >= clear &&
                !BotCollisionSteering.Blocker(transform.position, wait - transform.position,
                    Vector3.Distance(transform.position, wait), transform, _clearanceProbe))
            {
                _recoveryPoint = wait;
                _preciseRecovery = true;
                _swingDoor = door;
                _recoverUntil = Time.time + 1.5f;
            }
            else Recover("door swing");
            return false;
        }

        private void OpenDoor(DoorInteractable door)
        {
            _door=door; _doorDeadline=Time.time+DoorWaitLimit; _doorReplanned=false; _doorClearAt=0;
            _doorSide=Vector3.Dot(transform.position-door.TraversalCenter,door.TraversalNormal);
            if (door.RequestOpenServer(_actor))
            {
                DoorsOpened++;
                SessionController.Instance?.WriteTelemetry($"BOT_DOOR_OPENED actor={_actor.NetworkObjectId} door={door.NetworkObjectId}");
            }
        }

        private bool FinishSwingRetreat()
        {
            if (!_swingDoor || !_swingDoor.CanInteract(_actor) ||
                _swingDoor.SweepIntersects(_clearanceProbe,transform.position,transform.rotation,_radius)) return false;
            // Open from the safe position before replanning. Otherwise the new path can send
            // the bot back into this same closed leaf's sweep and repeat the retreat forever.
            var door=_swingDoor; _swingDoor=null; _preciseRecovery=false; _recoverUntil=0;
            Stop("door open"); OpenDoor(door); SetDestination(_destination,true); MarkProgress();
            return true;
        }

        // Open a closed door on the route from its entry point, not once the leaf blocks the look-ahead,
        // which happens inside the swing.
        private void OpenGateAhead()
        {
            foreach (var (first,last,door) in _gates)
            {
                if (_corner<first || _corner>last) continue;
                if (!door || door.IsOpen.Value || !door.CanInteract(_actor)) return;
                if (!ClearDoorSwing(door)) return;
                OpenDoor(door);
                return;
            }
        }

        public void Tick(bool sprint)
        {
            // A route the brain left alone for a while (AI Diddy swinging, throwing, aiming the oil gun, standing watch at
            // a payphone, then carrying on the same way) hasn't stalled: it wasn't being walked. Without this the progress
            // clock ran on through the pause and the first step after it backed him off a metre for nothing, 10 to 15
            // times a minute.
            if (Time.time - _tickedAt > .2f) { MarkProgress(); _bestRemaining = Remaining(); }
            _tickedAt = Time.time; _stallTicks++;
            if (_actor.TryGetComponent<CharacterController>(out var body)) { var v = body.velocity; v.y = 0f; _stallSpeed = Mathf.Max(_stallSpeed, v.magnitude); }
            if (!_actor.CanActServer || _actor.IsHidden.Value || _actor.FrozenRemaining.Value > 0) { Stop("cannot act"); MarkProgress(); return; }
            if (_actor.ActionBusy || _actor.IsVaulting) { Stop("busy"); MarkProgress(); return; }
            if (_recoverUntil > 0 && Time.time >= _recoverUntil)
            {
                if (_preciseRecovery && FinishSwingRetreat()) return;
                _recoverUntil = 0; _preciseRecovery = false; _swingDoor = null;
                SetDestination(_destination, true); MarkProgress();
            }
            if (Recovering)
            {
                if (_preciseRecovery && FinishSwingRetreat()) return;
                Drive(_recoveryPoint, false, false, _preciseRecovery ? .01f : ArrivalRadius);
                // The safe point has only six centimetres beyond the requested clearance.
                // Finishing six centimetres early can leave the actor inside that same swing forever.
                float recoveryDistance = _preciseRecovery ? Flat(transform.position - _recoveryPoint).magnitude : Vector3.Distance(transform.position, _recoveryPoint);
                if (recoveryDistance < (_preciseRecovery ? .02f : .22f)) _recoverUntil = 0;
                if (!Recovering)
                {
                    if (_preciseRecovery && FinishSwingRetreat()) return;
                    _preciseRecovery = false; _swingDoor = null; SetDestination(_destination, true); MarkProgress();
                }
                return;
            }
            if (_corners == null) { Stop("no route"); return; }
            while (_corner < _corners.Length && CornerPassed()) _corner++;
            if (Reached) { _door = null; _closetDoor = null; _recoveryStarted=-1; Stop("reached"); return; }
            if (!_door && !_closetDoor) OpenGateAhead();
            if (Recovering || _corners == null) return;
            if (_closetDoor)
            {
                if (Time.time > _doorDeadline)
                { if (_recoveryStarted < 0) _recoveryStarted = _doorDeadline - DoorWaitLimit; _closetDoor = null; Recover("closet door wait"); return; }
                if (!_closetDoor.IsOpen.Value) _closetDoor.RequestOpenServer(_actor);
                if (!_closetDoor.HasTraversalClearance) { Stop("door clearance"); MarkProgress(); return; }
                if (!ReplanOpenDoor()) return;
                if (Vector3.Distance(transform.position, _closetDoor.transform.position) > 3.1f) _closetDoor = null;
            }
            if (_door)
            {
                float side = Vector3.Dot(transform.position - _door.TraversalCenter, _door.TraversalNormal);
                if (side * _doorSide < 0 && Mathf.Abs(side) > .45f)
                {
                    DoorsCrossed++;
                    SessionController.Instance?.WriteTelemetry($"BOT_DOOR_CROSSED actor={_actor.NetworkObjectId} door={_door.NetworkObjectId}");
                    _door = null;
                }
            }
            if (_door)
            {
                // Diddy at a braced door keeps kicking until it gives (RequestOpenServer lands each kick) instead of giving up.
                if (_door.Braced && _actor.Role.Value == Networking.PlayerRole.Hunter) _doorDeadline = Mathf.Max(_doorDeadline, Time.time + .5f);
                if (Time.time > _doorDeadline)
                { if (_recoveryStarted < 0) _recoveryStarted = _doorDeadline - DoorWaitLimit; _door = null; Recover("door wait"); return; }
                if (!_door.IsOpen.Value)
                {
                    if (!ClearDoorSwing(_door)) return;
                    _door.RequestOpenServer(_actor);
                }
                if (!_door.HasTraversalClearance) { Stop("door clearance"); MarkProgress(); return; }
                if (!ReplanOpenDoor()) return;
                if (Vector3.Distance(transform.position, _door.transform.position) > 3.1f) _door = null;
            }
            float remaining = Remaining();
            // Progress is getting nearer the end of the route, or covering ground toward the next corner. The second is what
            // counts while the route's end keeps moving: AI Diddy chasing a guest who runs as fast as he does re-plans every
            // .35 s and is never any nearer the end, and this check used to call that "stuck" and back him off a metre in the
            // middle of the chase (62 of 66 back-offs in two Detroit matches, 10 to 15 a minute). Sliding along a wall
            // doesn't cover ground toward the corner, so it still counts as stuck.
            Vector3 toCorner = _corners[_corner] - _stallFrom, moved = transform.position - _stallFrom; toCorner.y = moved.y = 0f;
            bool covered = toCorner.sqrMagnitude > .01f && Vector3.Dot(moved, toCorner.normalized) >= CoveredGround;
            if (remaining < _bestRemaining - .12f || covered)
            {
                _bestRemaining = remaining; MarkProgress();
                if (CrossingDoor) _doorDeadline = Time.time + DoorWaitLimit;
                if (_recoveryStarted >= 0 && Vector3.Dot(transform.position-_blockedPosition,_blockedDirection)>.4f)
                {
                    ResolvedRecoveries++;
                    SessionController.Instance?.WriteTelemetry($"BOT_ROUTE_RECOVERED actor={_actor.NetworkObjectId} seconds={Time.time - _recoveryStarted:0.000}");
                    _recoveryStarted = -1;
                }
                if (Vector3.Distance(transform.position, _lastSafe) > .7f) { _previousSafe = _lastSafe; _lastSafe = transform.position; }
            }
            if (Time.time - _progressAt > .65f) { Recover(_lastBlocker == "controller contact" ? "no progress" : "no progress, blocked"); return; }
            Drive(_corners[_corner], sprint, true);
        }

        private bool CornerPassed()
        {
            var delta = _corners[_corner]-transform.position;
            float rise = Mathf.Abs(delta.y);
            delta.y = 0;
            // Inside the arrival radius the bot cannot get any closer, so retire the corner even if
            // it sits a curb or ledge above/below us. Only a corner on another floor stays pending.
            if (delta.sqrMagnitude < ArrivalRadius*ArrivalRadius) return rise <= MaxArrivalRise;
            if (rise>.35f) return false;
            if (_corner==_corners.Length-1) return delta.sqrMagnitude<.2f*.2f;
            if (delta.sqrMagnitude > .18f*.18f || _corner+1>=_corners.Length) return false;
            return NavMesh.SamplePosition(transform.position,out var start,.2f,NavMesh.AllAreas) &&
                !NavMesh.Raycast(start.position,_corners[_corner+1],out _,NavMesh.AllAreas);
        }

        private void Drive(Vector3 point, bool sprint, bool allowDoor, float arrivalRadius = ArrivalRadius)
        {
            Vector3 direction = point - transform.position; direction.y = 0;
            if (direction.sqrMagnitude < arrivalRadius*arrivalRadius) { Stop("on corner"); return; }
            float yaw = Quaternion.LookRotation(direction).eulerAngles.y;
            float turned = Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, TurnRate * Time.deltaTime);
            float alignment = Mathf.Abs(Mathf.DeltaAngle(turned, yaw));
            if (!allowDoor) { turned = transform.eulerAngles.y; alignment = 0; }
            if (alignment > TurnInPlace) { NoteInput(false, Time.time - _newGoalAt < .4f ? "turn to new goal" : "turn at corner"); _actor.SetBotInputServer(Vector2.zero, turned, false); MarkProgress(); return; }
            float lookAhead = Mathf.Min(direction.magnitude, sprint ? .9f : .65f);
            var blocker = BotCollisionSteering.Blocker(transform.position,direction,lookAhead,transform,_clearanceProbe);
            // Another character in the way (not the one at the end of the route): step round them when there's room. A bot
            // used to stop dead and wait behind anyone in its path; on a woodland trail AI Diddy crept along behind his own
            // slow-walking traitor at 1 m/s for half a minute (Cristal Lake bench, 2026-11-22).
            if (blocker && SidestepAround(blocker, direction, lookAhead, out var around)) { direction = around; blocker = null; Sidesteps++; }
            _lastBlocker=blocker ? blocker.name : "controller contact";
            if (blocker)
            {
                var door = blocker.GetComponentInParent<DoorInteractable>();
                if (!door && allowDoor) door=NearbyRouteDoor(direction);
                var closetDoor = blocker.GetComponentInParent<BuiltInClosetDoor>();
                if (allowDoor && closetDoor && closetDoor.CanInteract(_actor))
                {
                    if (_closetDoor != closetDoor)
                    { _closetDoor = closetDoor; _doorDeadline = Time.time + DoorWaitLimit; _doorReplanned = false; _doorClearAt = 0; }
                    if (!closetDoor.IsOpen.Value && closetDoor.RequestOpenServer(_actor)) DoorsOpened++;
                }
                if (allowDoor && door && door.CanInteract(_actor))
                {
                    if (!door.IsOpen.Value && !ClearDoorSwing(door)) return;
                    if (_door != door)
                    {
                        _door = door; _doorDeadline = Time.time + DoorWaitLimit;
                        _doorReplanned = false; _doorClearAt = 0;
                        _doorSide = Vector3.Dot(transform.position - door.TraversalCenter, door.TraversalNormal);
                    }
                    if (!door.IsOpen.Value && door.RequestOpenServer(_actor))
                    {
                        DoorsOpened++;
                        SessionController.Instance?.WriteTelemetry($"BOT_DOOR_OPENED actor={_actor.NetworkObjectId} door={door.NetworkObjectId}");
                    }
                }
                NoteInput(false, "blocked"); _actor.SetBotInputServer(Vector2.zero, turned, false); return;
            }
            // Follow the tested route direction even while the body is still turning.
            // Driving only local-forward cuts corners into poles and doorframes.
            var local = Quaternion.Inverse(Quaternion.Euler(0,turned,0)) * direction.normalized;
            // This input runs for every physics step until the next Tick, however long the frame. Let it carry the bot
            // no further than the point (so it stops on a corner, not past it) and the stretch Blocker just checked.
            _stallMoves++;
            NoteInput(true, null); _actor.SetBotInputServer(new Vector2(local.x,local.z) * (allowDoor && alignment > 20 ? .55f : 1), turned, sprint && alignment < 20, lookAhead);
        }

        /// <summary>Times this bot stepped round a character in its way (tests and the benchmark).</summary>
        public int Sidesteps { get; private set; }
        private float _sideSign = 1f, _sideUntil;

        // Round a character in the way, keeping to one side for a moment so the bot doesn't dither: the first of 35 or 65
        // degrees either side whose stretch is on the navmesh and clear. Never round whoever stands at the end of the route.
        private bool SidestepAround(Collider blocker, Vector3 direction, float lookAhead, out Vector3 around)
        {
            around = direction;
            var body = blocker.GetComponentInParent<NetworkPlayerCharacter>();
            if (body == null || body == _actor || Flat(body.transform.position - _destination).magnitude < 2.5f) return false;
            if (Time.time >= _sideUntil)
            {
                // Pass on the side the body is not: it leans off the line toward one side or the other.
                Vector3 off = body.transform.position - transform.position; off.y = 0f;
                _sideSign = Vector3.Cross(direction, off).y > 0f ? -1f : 1f;
            }
            foreach (float angle in new[] { 35f, 65f, -35f, -65f })
            {
                Vector3 candidate = Quaternion.Euler(0f, angle * _sideSign, 0f) * direction;
                Vector3 reach = transform.position + candidate.normalized * (lookAhead + .4f);
                if (NavMesh.Raycast(transform.position, reach, out _, NavMesh.AllAreas)) continue;
                if (BotCollisionSteering.Blocker(transform.position, candidate, lookAhead, transform, _clearanceProbe)) continue;
                if (angle < 0f) _sideSign = -_sideSign;
                _sideUntil = Time.time + .6f;
                around = candidate.normalized * direction.magnitude;
                return true;
            }
            return false;
        }

        private DoorInteractable NearbyRouteDoor(Vector3 direction)
        {
            DoorInteractable best=null; float bestCost=float.PositiveInfinity;
            foreach (var candidate in FindObjectsByType<DoorInteractable>())
            {
                if (!candidate.CanInteract(_actor)) continue;
                Vector3 offset=candidate.TraversalCenter-transform.position; offset.y=0;
                float forward=Vector3.Dot(offset,direction.normalized);
                float lateral=(offset-direction.normalized*forward).magnitude;
                if (forward<-.25f || forward>2.2f || lateral>.9f) continue;
                float cost=forward+lateral*2;
                if (cost<bestCost) {best=candidate;bestCost=cost;}
            }
            return best;
        }

        private bool ReplanOpenDoor()
        {
            if (_doorReplanned) return true;
            if (_doorClearAt <= 0) _doorClearAt = Time.time + .12f;
            if (Time.time < _doorClearAt) { Stop("door replan"); MarkProgress(); return false; }
            _doorReplanned = true;
            if (!SetDestination(_destination, true)) return false;
            if (!HasRoute || Recovering) return false;
            return true;
        }

        /// <summary>Why the follower backed off, and how often each reason came up (tests and the benchmark).</summary>
        public readonly System.Collections.Generic.Dictionary<string, int> BackOutReasons = new System.Collections.Generic.Dictionary<string, int>();

        // What the bot did since its last progress, to tell why a "no progress" back-off happened (diagnostics only).
        private Vector3 _stallFrom; private int _stallTicks, _stallMoves, _stallPlans; private float _stallSpeed;
        private void MarkProgress() { _progressAt = Time.time; _stallFrom = transform.position; _stallTicks = _stallMoves = _stallPlans = 0; _stallSpeed = 0f; }

        private string StallKind()
        {
            Vector3 moved = transform.position - _stallFrom; moved.y = 0f;
            float m = moved.magnitude;
            string how = m < .25f ? "still" : m < 1f ? "shuffled" : "moved";
            string drove = _stallTicks == 0 ? "untick" : _stallMoves * 2 < _stallTicks ? "mostlyStopped" : "driving";
            string speed = _stallSpeed < .5f ? "slow" : "fast";
            return $"{how} {drove} {speed} plans{Mathf.Min(_stallPlans, 3)}";
        }

        private void Recover(string reason)
        {
            if (reason.StartsWith("no progress")) reason += " " + StallKind();
            BackOutReasons[reason] = BackOutReasons.TryGetValue(reason, out int seen) ? seen + 1 : 1;
            _preciseRecovery = false;
            _swingDoor = null;
            if (_recoveryStarted < 0)
            {
                _recoveryStarted = _progressAt; _blockedPosition=transform.position;
                _blockedDirection = _corners != null && _corner<_corners.Length ? _corners[_corner]-transform.position : _destination-transform.position;
                _blockedDirection.y=0; _blockedDirection.Normalize();
            }
            SessionController.Instance?.WriteTelemetry($"BOT_ROUTE_BLOCKED actor={_actor.NetworkObjectId} seconds={Time.time - _recoveryStarted:0.000} collider={_lastBlocker} position={transform.position} destination={_destination}");
            Recoveries++; Stop("back off"); _door = null; _closetDoor = null; MarkProgress();
            // Choose only a complete reachable back-out/side route. Never rotate movement into a wall.
            var probe = new NavMeshPath();
            for (int i = 0; i < 9; i++)
            {
                float[] angles = {180,135,-135,90,-90,45,-45,0};
                var candidate = i == 0 ? _previousSafe : transform.position + Quaternion.Euler(0,angles[i-1],0) * transform.forward * 1.1f;
                if (Vector3.Distance(candidate, transform.position) < .25f) continue;
                bool onRoute = BotNavigationWorld.Path(transform.position,candidate,probe,out var sampled) && probe.corners.Length<=2;
                if (!onRoute)
                {
                    if (!NavMesh.SamplePosition(candidate,out var egress,.45f,NavMesh.AllAreas) ||
                        Mathf.Abs(egress.position.y-transform.position.y)>.4f ||
                        !BotNavigationWorld.Path(egress.position,_destination,probe,out _)) continue;
                    sampled=egress.position;
                }
                float distance=Vector3.Distance(sampled,transform.position);
                if (distance>2 || !GroundedSegment(sampled) || BotCollisionSteering.Blocker(transform.position,sampled-transform.position,distance,transform,_clearanceProbe)) continue;
                _recoveryPoint = sampled; _recoverUntil = Time.time + .5f; return;
            }
            _corners = null; _planAfter = Time.time + .15f;
        }

        private bool GroundedSegment(Vector3 endpoint)
        {
            int steps=Mathf.CeilToInt(Vector3.Distance(transform.position,endpoint)/.2f);
            float previousY=transform.position.y;
            for (int i=1;i<=steps;i++)
            {
                Vector3 point=Vector3.Lerp(transform.position,endpoint,(float)i/steps);
                var hits=Physics.RaycastAll(new Vector3(point.x,previousY+.4f,point.z),Vector3.down,.85f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                bool found=false;
                foreach (var hit in hits)
                {
                    if (hit.transform.IsChildOf(transform) || hit.normal.y<.66f || Mathf.Abs(hit.point.y-previousY)>.4f) continue;
                    previousY=hit.point.y; found=true; break;
                }
                if (!found) return false;
            }
            return true;
        }
    }
}
