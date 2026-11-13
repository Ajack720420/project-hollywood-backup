using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Player
{
    // Getting at a guest the navmesh doesn't lead to, and getting himself back onto it: the two places where he used to
    // stand about, or walk off from a guest in plain view.
    public sealed partial class HunterBotController
    {
        // ---------------------------------------------------------------- off the walkable ground, or cut off
        private readonly BotFooting _footing = new BotFooting();
        /// <summary>Times he stepped back down onto walkable ground, had to be put there, and was brought back from walkable
        /// ground nothing leads off (tests and the benchmark).</summary>
        public int StepDowns => _footing.StepDowns;
        public int PutBacks => _footing.PutBacks;
        public int IslandRescues => _footing.IslandRescues;

        // True when it took the frame.
        private bool FootingTick()
        {
            if (!_footing.Tick(_actor, _route) && !_footing.IslandTick(_actor, _route, MatchStateNetwork.Instance)) return false;
            State = HunterBrainState.Recover;
            return true;
        }

        // ---------------------------------------------------------------- a guest he can see but can't walk to
        // Up on a car bonnet after a throw, stood on a table, out on a ledge the navmesh doesn't reach: no path ends at them,
        // and he used to drop them as a target after a second and stroll off with them in plain view. Now he goes to the
        // ground nearest them and swings when the axe reaches from there; when it doesn't, he backs off to where the oil gun
        // has a line and pulls them down; and only when nothing has worked for a while does he leave them up there for a bit
        // (they have to come down to do anything). The judgement calls are BotKitRules' (AxeReachesPerch, StandOffRadius,
        // PerchPatience, StillOutOfReach).
        private const float PerchAfter = .4f, PerchSlack = 3f, PerchSwingSeconds = 1.5f, PerchSwingLimit = 10f, StandOffDrop = 2.2f;
        private const int StandOffsTried = 4;
        // Who he is working at up there, since when, and when the chase last had them in hand (a stale perch is dropped).
        private NetworkPlayerCharacter _outOfReach, _perchedOn;
        private Vector3 _outOfReachAt, _perchGround, _perchLookedFor, _standOff;
        private float _outOfReachSince = -100f, _perchedSince = -1f, _perchTouchedAt, _perchLookAt, _perchRetestAt, _standOffLookAt, _atPerchSince = -1f, _investigateBlockedAt = -1f;
        private bool _hasPerchGround, _hasStandOff, _gunHopeless;
        private readonly List<(float distance, Vector3 at)> _standOffs = new List<(float, Vector3)>();
        private static readonly System.Comparison<(float distance, Vector3 at)> NearestFirst = (a, b) => a.distance.CompareTo(b.distance);
        /// <summary>Times he went for a guest no path reached, and times he gave one up (tests and the benchmark).</summary>
        public int PerchedChases { get; private set; }
        public int PerchedGiveUps { get; private set; }

        // The oil gun, loaded, in hands free to use it.
        private bool GunLoaded => SoloMatch.Tuning.hunterUsesOilGun && _actor.OilGunPressure.Value > 0 && !_actor.IsCarryingGuest;

        // Left up there a moment ago and still on the same spot: not worth another go yet.
        private bool OutOfReach(NetworkPlayerCharacter guest) =>
            guest == _outOfReach && BotKitRules.StillOutOfReach(_outOfReachAt, guest.transform.position, Time.time - _outOfReachSince);

        /// <summary>
        /// How far he would walk to get at this guest: to them; else to the ground nearest them (a little dearer, more so when
        /// the axe won't reach from there); else, inside the oil gun's reach, a nominal long way. So a guest he can walk to
        /// is always the first choice. Negative when there is no getting at them.
        /// </summary>
        private float WalkToGuest(NetworkPlayerCharacter guest)
        {
            Vector3 at = guest.transform.position;
            float length = PathLength(at);
            if (length >= 0f) return length;
            if (BotFooting.Toward(transform.position, at, PerchSlack, _scratch, out Vector3 ground, out _) && (length = PathLength(ground)) >= 0f)
                return length + (BotKitRules.AxeReachesPerch(ground, at) ? 2f : 12f);
            float distance = Vector3.Distance(at, transform.position);
            return GunLoaded && distance < OilArsenalRules.Range - 2f ? distance + 30f : -1f;
        }

        private void Face(Vector3 delta, float degreesPerSecond)
        {
            _route.Stop();
            float yaw = delta.sqrMagnitude > .01f ? Quaternion.LookRotation(delta).eulerAngles.y : transform.eulerAngles.y;
            _actor.SetBotInputServer(Vector2.zero, Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, degreesPerSecond * Time.deltaTime), false);
        }

        private void EndPerch() { _perchedSince = -1f; _unreachableAt = -1f; }

        // Nothing has worked: leave them up there for now (OutOfReach keeps him from turning straight back).
        private void LeavePerched()
        {
            Vector3 guest = _target.transform.position;
            _outOfReach = _target; _outOfReachAt = guest; _outOfReachSince = Time.time; PerchedGiveUps++;
            SessionController.Instance?.WriteTelemetry($"HUNTER_GAVE_UP_PERCHED guest={_target.PlayerNameNet.Value} at={guest} from={transform.position}");
            _memory.Forget((long)_target.NetworkObjectId);
            _target = null; _investigating = false; _patrolAt = 0f; EndPerch(); _route.Clear();
        }

        // The guest in sight has had no path to them for a moment. True when this took the frame (standing to keep them
        // covered, or done with them); false when it set a route for the caller to drive.
        private bool PerchedTick(float distance, Vector3 delta)
        {
            Vector3 guest = _target.transform.position;
            if (_perchedSince < 0f)
            {
                _perchedSince = _perchTouchedAt = Time.time; _perchedOn = _target;
                _perchLookAt = _standOffLookAt = 0f; _perchRetestAt = Time.time + 1f; _atPerchSince = -1f;
                _hasPerchGround = _hasStandOff = _gunHopeless = false;
                PerchedChases++;
                // It may be him who is up on something (a table top with a patch of navmesh of its own), not them.
                _footing.Suspect();
                SessionController.Instance?.WriteTelemetry($"HUNTER_PERCHED_CHASE guest={_target.PlayerNameNet.Value} at={guest} from={transform.position}");
            }
            // The ground nearest them he can walk to: looked for again when they move (which also gives the gun another
            // chance), and now and then anyway.
            bool moved = SurvivorTacticsRules.Flat(guest, _perchLookedFor) > .75f;
            if (moved) { _gunHopeless = false; _standOffLookAt = 0f; }
            if (moved || Time.time >= _perchLookAt)
            {
                _perchLookAt = Time.time + 1f; _perchLookedFor = guest;
                _hasPerchGround = BotFooting.Toward(transform.position, guest, PerchSlack, _scratch, out _perchGround, out _);
            }
            bool gun = GunLoaded && !_gunHopeless;
            bool axe = _hasPerchGround && BotKitRules.AxeReachesPerch(_perchGround, guest);
            if (Time.time - _perchedSince > BotKitRules.PerchPatience(gun, axe)) { LeavePerched(); return true; }
            State = HunterBrainState.Chase;
            if (axe)
            {
                bool there = SurvivorTacticsRules.Flat(transform.position, _perchGround) < .6f;
                if (!there) { _atPerchSince = -1f; if (_route.SetDestination(_perchGround)) return false; }
                else
                {
                    if (_atPerchSince < 0f) _atPerchSince = Time.time;
                    // Beside them: the swing is the caller's, the moment he is turned on them. If it still hasn't gone
                    // after a moment (something between them at waist height), the gun instead, when he has it.
                    if (!gun || Time.time - _atPerchSince < PerchSwingSeconds) { Face(delta, 540f); return true; }
                }
            }
            if (gun && !_target.IsOilSliding.Value)
            {
                // In the gun's band with a line to them: keep them covered until the next shot (the caller fires it).
                if (distance > 4.2f && distance < OilArsenalRules.Range - 2f && _actor.HasOpenOilLineTo(_target, out _)) { Face(delta, 540f); return true; }
                // Otherwise to somewhere that has one.
                if (Time.time >= _standOffLookAt)
                {
                    _standOffLookAt = Time.time + 1.5f; _hasStandOff = PickStandOff(guest, out _standOff);
                    // Nowhere to shoot from either: no use waiting on the gun.
                    if (!_hasStandOff) _gunHopeless = true;
                }
                if (_hasStandOff && SurvivorTacticsRules.Flat(transform.position, _standOff) > .6f && _route.SetDestination(_standOff)) return false;
            }
            // Nothing to do but get as near as the ground goes and wait for them (they slide in when the oil has them).
            if (!_target.IsOilSliding.Value && _hasPerchGround && SurvivorTacticsRules.Flat(transform.position, _perchGround) > .6f && _route.SetDestination(_perchGround)) return false;
            Face(delta, 360f);
            return true;
        }

        // Somewhere to shoot from: walkable, far enough back for the gun to tilt up to them (BotKitRules.StandOffRadius), in
        // clear view of them, and the nearest to him of those that there is a way to. Under a ledge the ground is lower than
        // they are, so each heading is tried at their level and a storey or two down (a spot at their level may be more of
        // the roof they are on, which there is no way to: nearest to him puts the ground first).
        private bool PickStandOff(Vector3 guest, out Vector3 spot)
        {
            spot = default; _standOffs.Clear();
            for (int i = 0; i < 12; i++)
            {
                Vector3 heading = Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward, last = Vector3.positiveInfinity;
                for (int level = 0; level < 3; level++)
                {
                    float drop = level * StandOffDrop;
                    // Their chest over a muzzle held on ground this far below them.
                    if (!BotKitRules.StandOffRadius(drop + 1f - 1.35f, out float radius)) break;
                    if (!NavMesh.SamplePosition(guest + heading * radius + Vector3.down * drop, out var hit, 1.5f, NavMesh.AllAreas) ||
                        (hit.position - last).sqrMagnitude < .25f) continue;   // the same ground as the level above found
                    last = hit.position;
                    float away = SurvivorTacticsRules.Flat(hit.position, guest);
                    if (away < 4.6f || !BotKitRules.StandOffRadius(guest.y + 1f - (hit.position.y + 1.35f), out float needed) || away < needed - 1f || away > BotKitRules.StandOffFar ||
                        !GameplayPhysics.HasLineOfSight(hit.position + Vector3.up * 1.35f, guest + Vector3.up, transform, _target.transform)) continue;
                    _standOffs.Add((Vector3.Distance(hit.position, transform.position), hit.position));
                }
            }
            _standOffs.Sort(NearestFirst);
            for (int i = 0; i < _standOffs.Count && i < StandOffsTried; i++)
                if (ReachableLength(_standOffs[i].at) >= 0f) { spot = _standOffs[i].at; return true; }
            return false;
        }
    }
}
