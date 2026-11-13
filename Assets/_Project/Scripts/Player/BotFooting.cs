using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// Keeping a bot on ground it can get somewhere from. There are two ways one loses it, and for a long while neither
    /// brain's stuck watchdog saw either.
    /// Off the walkable ground: a lunge, a throw or a shove leaves it standing on something the navmesh doesn't cover (a
    /// bed, a planter, a car bonnet), where every path fails. AI Diddy stood on a chateau bed for 18 s after a finishing
    /// blow. A player would just step down, and so does a bot: straight for the nearest clear walkable spot beside it, and
    /// it is only put there when that hasn't worked in a moment.
    /// On an island: a throw lands it on walkable ground nothing leads off (the Detroit mansion's roof). Every wander
    /// spot up there has a path, so the bot looked busy, and a guest walked about on that roof for nineteen minutes. Every
    /// few seconds it checks there is still a way to somewhere on the map proper; twice running without one, it is put on
    /// the nearest ground that has.
    /// </summary>
    public sealed class BotFooting
    {
        /// <summary>Off the ground this long is nothing (a hop, a landing, a kerb); then this long to walk off before it is put back.</summary>
        public const float Grace = .5f, WalkSeconds = 1.5f;
        // With no clear step off, how soon it is put back; how far down a step may drop and how far a put-back looks; and
        // what a step toward a Diddy in view costs over one away from him (metres).
        private const float NoStepSeconds = .4f, StepDrop = 2.5f, PutBackReach = 6f, TowardHimCost = 1.5f;
        private static readonly float[] StepRings = { .9f, 1.6f };
        private static readonly float[] PutBackRings = { 1f, 2f, 3.5f, 5f };
        private static readonly float[] PutBackLevels = { 0f, -1.5f, -3f, 1.5f };

        private float _offSince = -1f, _lookAt;
        private Vector3 _spot;
        private bool _hasSpot, _walking;
        private int _misses;
        /// <summary>Times it walked back onto the ground, and times it had to be put there (tests and the benchmark).</summary>
        public int StepDowns { get; private set; }
        public int PutBacks { get; private set; }

        /// <summary>Somewhere a path can start from: the test BotNavigationWorld.Path makes of where a bot stands.</summary>
        public static bool OnWalkable(Vector3 feet) =>
            NavMesh.SamplePosition(feet, out var hit, .65f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - feet.y) <= .45f;

        // Something else has the body, or it is tucked away where being off the ground is the point: leave it be.
        private static bool Held(NetworkPlayerCharacter actor) =>
            actor.IsHidden.Value || actor.IsDealt || actor.IsVaulting || actor.IsSwimming || actor.BodyActionBusy || actor.ActionBusy ||
            actor.IsOilSliding.Value || actor.OilRushRemaining.Value > 0f || actor.FrozenRemaining.Value > 0f;

        /// <summary>Walk straight along <paramref name="to"/> (flat), no further than its length, turning into it as a route step does.</summary>
        public static void StepToward(NetworkPlayerCharacter actor, Vector3 to)
        {
            to.y = 0f;
            float yaw = Quaternion.LookRotation(to).eulerAngles.y;
            float turned = Mathf.MoveTowardsAngle(actor.transform.eulerAngles.y, yaw, 360f * Time.deltaTime);
            Vector3 local = Quaternion.Inverse(Quaternion.Euler(0f, turned, 0f)) * to.normalized;
            actor.SetBotInputServer(new Vector2(local.x, local.z), turned, false, to.magnitude);
        }

        /// <summary>
        /// Call each frame the bot is free to act. True while it is walking (or was just put) back onto the ground: the
        /// brain does nothing else that frame. <paramref name="keepFrom"/> is somewhere not to step toward when there is a
        /// choice (a Diddy the guest can see).
        /// </summary>
        public bool Tick(NetworkPlayerCharacter actor, BotPathFollower route, Vector3? keepFrom = null)
        {
            Vector3 here = actor.transform.position;
            bool held = Held(actor);
            if (held || !BotNavigationWorld.EnsureReady() || OnWalkable(here))
            {
                if (!held && _walking) StepDowns++;
                if (!held) _misses = 0;
                _offSince = -1f; _hasSpot = _walking = false;
                return false;
            }
            if (_offSince < 0f) { _offSince = Time.time; _lookAt = 0f; }
            float off = Time.time - _offSince;
            if (off < Grace) return false;
            if (!_hasSpot && Time.time >= _lookAt) { _lookAt = Time.time + .3f; _hasSpot = StepSpot(actor.transform, keepFrom, out _spot); }
            route.Clear();
            bool over = false;
            if (_hasSpot && off < Grace + WalkSeconds)
            {
                Vector3 to = _spot - here; to.y = 0f;
                if (to.sqrMagnitude > .0025f) { _walking = true; StepToward(actor, to); return true; }
                over = true;   // stood over the spot and still not on the ground: it isn't going to drop
            }
            if (!over && off < Grace + (_hasSpot ? WalkSeconds : NoStepSeconds)) return true;
            // No clear step off, or it didn't get there: onto the nearest ground with room to stand. Each miss looks wider.
            if (!PutBackSpot(actor, here, PutBackReach * (1 + _misses), out Vector3 ground))
            { _misses = Mathf.Min(_misses + 1, 4); _offSince = Time.time; _hasSpot = _walking = false; return false; }
            SessionController.Instance?.WriteTelemetry($"BOT_PUT_BACK actor={actor.NetworkObjectId} from={here} to={ground}");
            actor.TeleportServer(ground + Vector3.up * .05f, actor.transform.eulerAngles.y);
            PutBacks++; _offSince = -1f; _hasSpot = _walking = false;
            return true;
        }

        // The nearest walkable spot a stride or two away, level with the bot or below it, with nothing in between (never
        // through a wall: the nearest navmesh to a point beside a thin wall can be the room on its far side, and the floor
        // of the storey below is no use to a bot on a shelf) and room to stand on it.
        private static bool StepSpot(Transform actor, Vector3? keepFrom, out Vector3 spot)
        {
            Vector3 here = actor.position, chest = here + Vector3.up * 1.1f;
            spot = here; float best = float.PositiveInfinity;
            foreach (float ring in StepRings)
                for (int i = 0; i < 8; i++)
                {
                    Vector3 heading = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
                    if (!GroundUnder(here + heading * ring, here.y, out Vector3 ground)) continue;
                    Vector3 flat = ground - here; flat.y = 0f;
                    float distance = flat.magnitude;
                    if (distance < .3f) continue;
                    // A step down costs a little more than a level one; one toward him a good deal more.
                    float cost = distance + Mathf.Max(0f, here.y - ground.y) * .5f;
                    if (keepFrom.HasValue && SurvivorTacticsRules.Flat(ground, keepFrom.Value) < SurvivorTacticsRules.Flat(here, keepFrom.Value)) cost += TowardHimCost;
                    if (cost >= best || !ClearWay(actor, chest, flat / distance, distance, ground) ||
                        !GameplayPhysics.CanOccupy(ground + Vector3.up * .05f, 1.8f, .34f, actor)) continue;
                    best = cost; spot = ground;
                }
            return best < float.PositiveInfinity;
        }

        // The walkable ground at or under a point: on the bot's own level first, then a stride lower at a time.
        private static bool GroundUnder(Vector3 point, float top, out Vector3 ground)
        {
            ground = point;
            for (float down = 0f; down <= StepDrop; down += .8f)
            {
                if (!NavMesh.SamplePosition(point + Vector3.down * down, out var hit, .7f, NavMesh.AllAreas) ||
                    hit.position.y > top + .3f || hit.position.y < top - StepDrop) continue;
                ground = hit.position;
                return true;
            }
            return false;
        }

        // Nothing solid between the bot's chest and the air over the spot, nor from there down to the spot itself.
        private static bool ClearWay(Transform actor, Vector3 chest, Vector3 direction, float distance, Vector3 ground)
        {
            if (Blocked(actor, Physics.SphereCastAll(chest, .3f, direction, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))) return false;
            Vector3 over = chest + direction * distance;
            float fall = over.y - (ground.y + .35f);
            return fall <= 0f || !Blocked(actor, Physics.RaycastAll(over, Vector3.down, fall, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore));
        }

        private static bool Blocked(Transform actor, RaycastHit[] hits)
        {
            foreach (var hit in hits)
                if (!hit.transform.IsChildOf(actor) && hit.collider.GetComponentInParent<NetworkPlayerCharacter>() == null) return true;
            return false;
        }

        // Where to put a bot that couldn't walk off: the step it was making for; else the nearest ground round it with room
        // to stand, one in plain view of where it is before one that isn't; else the nearest ground there is.
        private bool PutBackSpot(NetworkPlayerCharacter actor, Vector3 here, float reach, out Vector3 ground)
        {
            ground = here;
            if (_hasSpot) { ground = _spot; return true; }
            Vector3 chest = here + Vector3.up * 1.1f;
            float best = float.PositiveInfinity; bool bestSeen = false;
            foreach (float ring in PutBackRings)
                for (int i = 0; i < 8; i++)
                {
                    Vector3 wish = here + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * (ring * reach / PutBackReach);
                    foreach (float level in PutBackLevels)
                    {
                        if (!NavMesh.SamplePosition(wish + Vector3.up * level, out var hit, 1f, NavMesh.AllAreas) ||
                            !GameplayPhysics.CanOccupy(hit.position + Vector3.up * .05f, 1.8f, .34f, actor.transform)) continue;
                        bool seen = GameplayPhysics.HasLineOfSight(chest, hit.position + Vector3.up * 1.1f, actor.transform, null);
                        float distance = Vector3.Distance(hit.position, here);
                        if (bestSeen && !seen) continue;
                        if (seen == bestSeen && distance >= best) continue;
                        best = distance; bestSeen = seen; ground = hit.position;
                    }
                }
            if (best < float.PositiveInfinity) return true;
            if (!NavMesh.SamplePosition(here, out var near, reach, NavMesh.AllAreas)) return false;
            ground = near.position;
            return true;
        }

        // ---------------------------------------------------------------- cut off from the rest of the map
        // How often it looks, how soon it looks again after finding no way (sooner when the brain itself has just found it
        // can't get anywhere), how many places it tries a way to, how many looks in a row have to find none, and how near
        // the way back has to be for the bot to walk it rather than be put there.
        private const float IslandCheckSeconds = 5f, IslandRecheckSeconds = 2f, SuspectRecheckSeconds = 1f, LeaveWalkReach = 3f;
        private const int AnchorsTried = 4, IslandStrikes = 2;
        private static readonly List<Vector3> Anchors = new List<Vector3>(24);
        private readonly Vector3[] _tried = new Vector3[AnchorsTried];
        private NavMeshPath _path;
        private float _islandAt = -1f, _suspectedAt = -100f, _leaveUntil = -1f;
        private int _strikes;
        private Vector3 _lastConnected, _leaveTo;
        private bool _hasConnected;
        /// <summary>Times it was found on walkable ground nothing leads off and had to be put back on the map (tests and the
        /// benchmark). One that could walk off (a table top, a truck bed) counts as a step down.</summary>
        public int IslandRescues { get; private set; }

        /// <summary>The brain has just found a way from <paramref name="at"/> to a payphone: it is on the map proper, no need to look.</summary>
        public void NoteConnected(Vector3 at)
        {
            _strikes = 0; _lastConnected = at; _hasConnected = true;
            _islandAt = Time.time + IslandCheckSeconds;
        }

        /// <summary>The brain has just found it can't get where it wants to go (no way to a guest in plain view, nowhere to
        /// patrol to, nothing to walk to at all): look now rather than when the next look comes round.</summary>
        public void Suspect()
        {
            if (Time.time - _suspectedAt < 3f) return;
            _suspectedAt = Time.time;
            if (_islandAt > Time.time) _islandAt = Time.time;
        }

        /// <summary>
        /// Call each frame the bot is free to act (it only looks every few seconds). True while it is walking off, or on the
        /// frame it is put back on the map. <paramref name="unwatched"/>: nobody the bot knows of is looking; a guest is
        /// never lifted off a roof in front of the Diddy who is after it.
        /// </summary>
        public bool IslandTick(NetworkPlayerCharacter actor, BotPathFollower route, MatchStateNetwork match, bool unwatched = true)
        {
            Vector3 here = actor.transform.position;
            if (_leaveUntil >= 0f) return LeaveTick(actor, route, here);
            // Not every bot on the same frame.
            if (_islandAt < 0f) _islandAt = Time.time + IslandCheckSeconds * (.5f + (actor.NetworkObjectId % 8) / 8f);
            if (Time.time < _islandAt) return false;
            _islandAt = Time.time + IslandCheckSeconds;
            if (match == null || !match.IsSpawned || Held(actor) || !BotNavigationWorld.EnsureReady() || !OnWalkable(here)) { _strikes = 0; return false; }
            if (!unwatched) { _islandAt = Time.time + 1f; return false; }
            _path ??= new NavMeshPath();
            CollectAnchors(match);
            int tried = 0;
            for (int n = 0; n < Anchors.Count && tried < AnchorsTried; n++)
            {
                // Nearest first.
                int pick = n;
                for (int j = n + 1; j < Anchors.Count; j++)
                    if ((Anchors[j] - here).sqrMagnitude < (Anchors[pick] - here).sqrMagnitude) pick = j;
                Vector3 anchor = Anchors[pick]; Anchors[pick] = Anchors[n]; Anchors[n] = anchor;
                if (!Walkable(anchor)) continue;   // nowhere a path could end: it says nothing either way
                if (BotNavigationWorld.Path(here, anchor, _path, out _)) { NoteConnected(here); return false; }
                _tried[tried++] = anchor;
            }
            if (tried == 0) return false;
            if (++_strikes < IslandStrikes)
            { _islandAt = Time.time + (Time.time - _suspectedAt < 4f ? SuspectRecheckSeconds : IslandRecheckSeconds); return false; }
            _strikes = 0;
            if (!MainlandSpot(actor, here, tried, out Vector3 to)) return false;
            route.Clear();
            // A stride or two off and no higher (a table top, a truck bed): walk off it, as off anything else.
            Vector3 flat = to - here; flat.y = 0f;
            float distance = flat.magnitude;
            if (distance > .3f && distance <= LeaveWalkReach && to.y <= here.y + .3f && ClearWay(actor.transform, here + Vector3.up * 1.1f, flat / distance, distance, to))
            { _leaveTo = to; _leaveUntil = Time.time + WalkSeconds; return true; }
            Lift(actor, here, to);
            return true;
        }

        // Walking off an island to the ground beside it; put there if a moment of that hasn't done it.
        private bool LeaveTick(NetworkPlayerCharacter actor, BotPathFollower route, Vector3 here)
        {
            if (Held(actor)) { _leaveUntil = -1f; return false; }
            Vector3 to = _leaveTo - here; to.y = 0f;
            if (to.sqrMagnitude < .0625f && Mathf.Abs(here.y - _leaveTo.y) < .6f)
            { _leaveUntil = -1f; StepDowns++; NoteConnected(here); return false; }
            route.Clear();
            if (Time.time > _leaveUntil || to.sqrMagnitude < .0025f) { _leaveUntil = -1f; Lift(actor, here, _leaveTo); return true; }
            StepToward(actor, to);
            return true;
        }

        private void Lift(NetworkPlayerCharacter actor, Vector3 here, Vector3 to)
        {
            SessionController.Instance?.WriteTelemetry($"BOT_ISLAND_RESCUE actor={actor.NetworkObjectId} from={here} to={to}");
            actor.TeleportServer(to + Vector3.up * .05f, actor.transform.eulerAngles.y);
            IslandRescues++;
            NoteConnected(to);
        }

        // Places that are on the map proper whatever happens: where each side starts, and the two live payphones (their
        // spots are checked against the street when the match sets them up). Not the evidence lying about: a piece that
        // is itself somewhere nothing leads to would vouch for the island it is on.
        private static void CollectAnchors(MatchStateNetwork match)
        {
            Anchors.Clear();
            if (match.ReceiptMode.Value)
                for (int tip = 0; tip < 2; tip++)
                    if (match.TipLine(tip) != Vector3.zero) Anchors.Add(match.TipLineFront(tip));
            AddAnchors(match.survivorSpawnPoints); AddAnchors(match.hunterSpawnPoints);
        }

        private static void AddAnchors(Transform[] points)
        {
            if (points == null) return;
            foreach (var point in points) if (point) Anchors.Add(point.position);
        }

        // Could a path end here (BotNavigationWorld.Path's own test of a destination)?
        private static bool Walkable(Vector3 point) =>
            NavMesh.SamplePosition(point, out var hit, .8f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - point.y) <= .45f;

        // The ground nearest the bot that the map proper leads to: as far toward it as a route from one of those places
        // gets. Failing that, where the bot last had a way out, or one of those places itself.
        private bool MainlandSpot(NetworkPlayerCharacter actor, Vector3 here, int tried, out Vector3 to)
        {
            to = here;
            for (int i = 0; i < tried && i < 2; i++)
            {
                if (!Toward(_tried[i], here, 1f, _path, out Vector3 ground, out bool arrives)) continue;
                // A route from there gets here after all (a long way round that the look from this end gave up on): not cut off.
                if (arrives || (SurvivorTacticsRules.Flat(ground, here) < 1f && Mathf.Abs(ground.y - here.y) < 1f)) return false;
                if (Standable(actor.transform, ground, out to)) return true;
            }
            if (_hasConnected && GameplayPhysics.CanOccupy(_lastConnected + Vector3.up * .05f, 1.8f, .34f, actor.transform)) { to = _lastConnected; return true; }
            for (int i = 0; i < tried; i++)
                if (NavMesh.SamplePosition(_tried[i], out var hit, .8f, NavMesh.AllAreas) && Standable(actor.transform, hit.position, out to)) return true;
            return false;
        }

        // Room to stand at a point on the ground, or a stride from it across the floor.
        private static bool Standable(Transform actor, Vector3 ground, out Vector3 spot)
        {
            spot = ground;
            if (GameplayPhysics.CanOccupy(ground + Vector3.up * .05f, 1.8f, .34f, actor)) return true;
            foreach (float ring in StepRings)
                for (int i = 0; i < 8; i++)
                {
                    Vector3 wish = ground + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * ring;
                    if (!NavMesh.SamplePosition(wish, out var hit, .5f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - ground.y) > 1f ||
                        NavMesh.Raycast(ground, hit.position, out _, NavMesh.AllAreas) ||
                        !GameplayPhysics.CanOccupy(hit.position + Vector3.up * .05f, 1.8f, .34f, actor)) continue;
                    spot = hit.position;
                    return true;
                }
            return false;
        }

        /// <summary>
        /// The ground nearest <paramref name="target"/> (the nearest within <paramref name="slack"/> of it) that can be
        /// walked to from <paramref name="from"/>: that ground itself when a route gets there (<paramref name="arrives"/>),
        /// else where the route that gets nearest gives out. False when either end has no ground near it at all.
        /// </summary>
        public static bool Toward(Vector3 from, Vector3 target, float slack, NavMeshPath path, out Vector3 ground, out bool arrives)
        {
            ground = from; arrives = false;
            if (!BotNavigationWorld.EnsureReady() || !NavMesh.SamplePosition(from, out var start, .8f, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(target, out var end, slack, NavMesh.AllAreas)) return false;
            Vector3 reached = start.position;
            // A search for somewhere it can't get to stops where it ran out of nodes, which isn't always the nearest point:
            // carry on from there until it gets no nearer (as BotNavigationWorld.Path does for a long route).
            for (int leg = 0; leg < 6; leg++)
            {
                if (!NavMesh.CalculatePath(reached, end.position, NavMesh.AllAreas, path) || path.status == NavMeshPathStatus.PathInvalid) break;
                var corners = path.corners;
                if (corners.Length == 0) break;
                if (path.status == NavMeshPathStatus.PathComplete) { ground = end.position; arrives = true; return true; }
                Vector3 last = corners[corners.Length - 1];
                if ((last - reached).sqrMagnitude < .01f) break;
                reached = last;
            }
            ground = reached;
            return true;
        }
    }
}
