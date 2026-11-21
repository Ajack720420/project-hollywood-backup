using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Player
{
    // The parts of a guest bot that keep it from looking daft: back onto the map when a throw leaves it on a car or a
    // roof, a roll away as it gets up with Diddy standing over it, its back to the wall and a roll past him instead of a
    // stare when it is cornered, an objective it can actually walk to (the other uplink, the next piece of evidence)
    // instead of wandering about with photos to send, and a closet it can't get into left alone.
    public sealed partial class SurvivorTactics
    {
        // ---------------------------------------------------------------- off the walkable ground, or cut off
        private readonly BotFooting _footing = new BotFooting();
        /// <summary>Times this bot stepped back down onto walkable ground, had to be put there, and was brought back from
        /// walkable ground nothing leads off (tests and the benchmark).</summary>
        public int StepDowns => _footing.StepDowns;
        public int PutBacks => _footing.PutBacks;
        public int IslandRescues => _footing.IslandRescues;

        // True when it took the frame.
        private bool FootingTick()
        {
            if (_actor.IsHidden.Value) return false;
            // Off whatever it is on the side away from him, when he is in view.
            if (_footing.Tick(_actor, _route, _visible ? _visible.transform.position : (Vector3?)null)) { _decisionAt = 0f; return true; }
            // Never lifted off a roof in front of him: only once he has been out of sight a moment.
            if (!_footing.IslandTick(_actor, _route, MatchStateNetwork.Instance, !_visible && SinceSeen > 3f)) return false;
            _hiding = null; _vault = null; _pickup = null; _window = -1; _detour = -1;
            _decisionAt = 0f;
            return true;
        }

        // Is he able to swing at anyone right now?
        private bool HunterDangerous =>
            _hunter && _hunter.IsAlive.Value && !_hunter.IsStunned.Value && _hunter.FrozenRemaining.Value <= 0f && !_hunter.IsCarryingGuest;

        // ---------------------------------------------------------------- getting up after a throw
        private bool _wasFloored;
        private float _riseRollUntil = -1f;
        /// <summary>Times this bot rolled clear as it got up with him standing over it (tests and the benchmark).</summary>
        public int RiseRolls { get; private set; }
        private static readonly float[] RiseTurns = { 0f, 35f, -35f, 70f, -70f, 105f, -105f };

        // Thrown by his axe (or flat on its back in the oil) and getting up with him standing over them: a player rolls
        // away the moment they can, and the throw's grace (MechanicsRules.LaunchGrace) covers the roll. A bot used to
        // stand up and jog off, and he swung the moment the grace ran out: nearly every first hit was a down a few
        // seconds later. How often a bot manages the roll goes with the difficulty (SurvivorTacticsRules.RiseRollChance).
        // True while they are on the floor: there is nothing to decide until they are up.
        private bool RiseTick()
        {
            bool floored = _actor.IsKnockedDown;
            bool rose = _wasFloored && !floored;
            _wasFloored = floored;
            if (floored) { _riseRollUntil = -1f; return true; }
            if (rose && _hunter && !_actor.IsTraitor.Value)
            {
                // Whether they roll is settled once, as they get up; the roll itself may take a frame or two to be let go.
                Vector3 apart = transform.position - _hunter.transform.position; apart.y = 0f;
                bool line = GameplayPhysics.HasLineOfSight(transform.position + Vector3.up, _hunter.transform.position + Vector3.up, transform, _hunter.transform);
                if (SurvivorTacticsRules.RollAwayOnRising(apart.magnitude, HunterDangerous, line, SoloMatch.Tuning.guestDodgeSkill, Random.value))
                    _riseRollUntil = Time.time + SurvivorTacticsRules.RiseRollWindow;
            }
            if (_riseRollUntil < 0f) return false;
            if (Time.time > _riseRollUntil || !_hunter || _actor.IsHidden.Value || _actor.IsOilSliding.Value) { _riseRollUntil = -1f; return false; }
            // Away from him, down whichever of a few headings has the most open floor.
            Vector3 from = transform.position - _hunter.transform.position; from.y = 0f;
            Vector3 away = from.sqrMagnitude > .01f ? from.normalized : -transform.forward;
            float bestRoom = -1f, bestYaw = Quaternion.LookRotation(away).eulerAngles.y;
            foreach (float turn in RiseTurns)
            {
                Vector3 heading = Quaternion.Euler(0f, turn, 0f) * away;
                float room = OpenFloor(heading, EvadeRules.Roll.distance) - Mathf.Abs(turn) * .01f;
                if (room > bestRoom) { bestRoom = room; bestYaw = Quaternion.LookRotation(heading).eulerAngles.y; }
            }
            if (bestRoom < SurvivorTacticsRules.RiseRollRoom) { _riseRollUntil = -1f; return false; }
            if (!_actor.PerformDodgeServer(Vector2.up, bestYaw)) return false;
            RiseRolls++;
            _riseRollUntil = -1f; _decisionAt = 0f;
            return false;
        }

        // Metres of open floor along a heading, up to `reach`.
        private float OpenFloor(Vector3 heading, float reach)
        {
            if (!NavMesh.SamplePosition(transform.position, out var start, .65f, NavMesh.AllAreas)) return 0f;
            return NavMesh.Raycast(start.position, start.position + heading * reach, out var hit, NavMesh.AllAreas) ? hit.distance : reach;
        }

        // ---------------------------------------------------------------- cornered
        // No way out (DecideEscape found nowhere to run that doesn't lead into him): they back off as far as the floor goes
        // and turn to face him, and a guest with the nerve for it rolls across his line as he closes in and runs from
        // there. They used to stand where they were, often with their back to him, or run at him for the door behind him.
        private const float BackOffReach = 6f, BackOffWorth = 1.5f;
        private float _corneredAt = -100f, _backOffAt;
        private bool _cornerNerve, _hasBackOff;
        private Vector3 _backOff;
        private bool Cornered => Time.time - _corneredAt < 1.5f;
        /// <summary>Times this bot found itself with nowhere to run, and times it rolled past him out of it (tests and the benchmark).</summary>
        public int Corners { get; private set; }
        public int CornerRolls { get; private set; }

        private void NoteCornered()
        {
            if (!Cornered)
            {
                Corners++; _backOffAt = 0f;
                // Whether they keep their head is settled once per cornering, as a read of his swing is once per swing.
                _cornerNerve = Random.value < SurvivorTacticsRules.RiseRollChance(SoloMatch.Tuning.guestDodgeSkill);
            }
            _corneredAt = Time.time;
        }

        // True when it took the frame.
        private bool CorneredTick()
        {
            if (!Cornered || !_visible || _actor.ActionBusy || _actor.BodyActionBusy) return false;
            Vector3 toHim = _visible.transform.position - transform.position; toHim.y = 0f;
            float distance = toHim.magnitude;
            if (distance < .1f) return false;
            toHim /= distance;
            Plan = SurvivorPlan.Cornered;
            _actor.SetCrouchServer(false);
            // Close enough to be swung at: a roll across his line, to the side with more floor, and away from there.
            if (_cornerNerve && distance < SurvivorTacticsRules.CornerRollRange && HunterDangerous && Time.time >= _dodgeAt)
            {
                _dodgeAt = Time.time + .8f;
                Vector3 right = Vector3.Cross(Vector3.up, toHim);
                bool rightFirst = OpenFloor(right, EvadeRules.Roll.distance) >= OpenFloor(-right, EvadeRules.Roll.distance);
                float yaw = Quaternion.LookRotation(rightFirst ? right : -right).eulerAngles.y;
                if (_actor.PerformDodgeServer(Vector2.up, yaw) || _actor.PerformDodgeServer(Vector2.up, yaw + 180f))
                { CornerRolls++; _decisionAt = 0f; _corneredAt = -100f; return true; }
            }
            // Until then: as far from him as the floor goes, then round to face him.
            if (Time.time >= _backOffAt)
            { _backOffAt = Time.time + .5f; _hasBackOff = distance > SurvivorTacticsRules.CornerRollRange && PickBackOff(toHim, out _backOff); }
            if (_hasBackOff && SurvivorTacticsRules.Flat(transform.position, _backOff) > .6f && _route.SetDestination(_backOff, !_route.HasRoute))
            { _route.Tick(false); return true; }
            _route.Stop();
            _actor.SetBotInputServer(Vector2.zero, Mathf.MoveTowardsAngle(transform.eulerAngles.y, Quaternion.LookRotation(toHim).eulerAngles.y, 540f * Time.deltaTime), false);
            return true;
        }

        // Somewhere to back off to: most of the way down whichever heading away from him has the most floor.
        private bool PickBackOff(Vector3 toHim, out Vector3 spot)
        {
            spot = default; float best = BackOffWorth;
            foreach (float turn in RiseTurns)
            {
                Vector3 heading = Quaternion.Euler(0f, turn, 0f) * -toHim;
                float room = OpenFloor(heading, BackOffReach);
                if (room - Mathf.Abs(turn) * .01f <= best || !NavMesh.SamplePosition(transform.position + heading * (room - .5f), out var hit, .6f, NavMesh.AllAreas)) continue;
                best = room - Mathf.Abs(turn) * .01f; spot = hit.position;
            }
            return best > BackOffWorth;
        }

        // ---------------------------------------------------------------- an objective there is a way to
        // A bot used to take the one goal the match handed it (the nearest uplink as the crow flies, the nearest evidence)
        // and, with no path to exactly that spot, do nothing about it: a guest carried a photo round White Party for 280 s
        // because the nearer uplink had no walkable ground in front of it. Now it weighs both uplinks, or the nearest few
        // pieces of evidence, by the way there, and stands anywhere in reach of one whose usual spot can't be walked to.
        private const int EvidenceWeighed = 3, StandsTried = 3;
        // How near the middle of an objective a bot has to stand to use it, a little inside the match's own ranges
        // (ReceiptRules.PickupRange for a photo, UploadRange for the uplink).
        private const float EvidenceStand = ReceiptRules.PickupRange - .8f, PhoneStand = ReceiptRules.UploadRange - .5f;
        // Where to stand for an objective whose own spot can't be walked to (or that there is nowhere to stand for): looked
        // for once in a while, because the look costs a few paths.
        private const float StandMemory = 20f;
        private readonly List<(Vector3 centre, Vector3 stand, bool found, float until)> _stands = new List<(Vector3, Vector3, bool, float)>();
        private readonly List<(float distance, Vector3 at)> _evidence = new List<(float, Vector3)>(), _standSpots = new List<(float, Vector3)>();
        private static readonly System.Comparison<(float distance, Vector3 at)> NearestFirst = (a, b) => a.distance.CompareTo(b.distance);

        // The objective to go for outside a raid. `goal` is the objective's own spot (what Stalled remembers), `target`
        // where the route to it ends, `length` and `danger` that route's; `phone` when it is one of the uplinks.
        private bool BestObjective(MatchStateNetwork match, float baseScore, out Vector3 goal, out Vector3 target, out float length, out float danger, out bool phone)
        {
            goal = target = default; length = danger = 0f; phone = false;
            if (!match.ReceiptMode.Value || match.Receipts == null) return false;
            float bestScore = float.NegativeInfinity;
            Vector3 here = transform.position;
            _evidence.Clear();
            for (int i = 0; i < match.Receipts.Count; i++)
                if (match.Receipts[i].state == ReceiptState.Available) _evidence.Add((SurvivorTacticsRules.Flat(here, match.Receipts[i].position), match.Receipts[i].position));
            _evidence.Sort(NearestFirst);
            int photos = _actor.Photos.Value;
            if (photos > 0)
            {
                float toUplink = Mathf.Min(SurvivorTacticsRules.Flat(here, match.TipLine(0)), SurvivorTacticsRules.Flat(here, match.TipLine(1)));
                // A second photo close by and well short of the uplink is worth the nerves; otherwise go and send.
                if (_evidence.Count > 0 && ReceiptRules.AnotherPhotoFirst(photos, _evidence[0].distance, toUplink) &&
                    Weigh(_evidence[0].at, _evidence[0].at, EvidenceStand, baseScore, ref bestScore, ref goal, ref target, ref length, ref danger))
                    return true;
                for (int tip = 0; tip < 2; tip++)
                    if (match.TipLine(tip) != Vector3.zero &&
                        Weigh(match.TipLineFront(tip), match.TipLine(tip), PhoneStand, baseScore, ref bestScore, ref goal, ref target, ref length, ref danger))
                        phone = true;
            }
            else
                for (int i = 0; i < _evidence.Count && i < EvidenceWeighed; i++)
                    Weigh(_evidence[i].at, _evidence[i].at, EvidenceStand, baseScore, ref bestScore, ref goal, ref target, ref length, ref danger);
            return bestScore > float.NegativeInfinity;
        }

        // One objective: its usual standing spot, or anywhere walkable in reach of it. Keeps the best-scoring so far.
        private bool Weigh(Vector3 spot, Vector3 centre, float reach, float baseScore, ref float bestScore, ref Vector3 goal, ref Vector3 target, ref float length, ref float danger)
        {
            if (Stalled(spot) || !WayTo(spot, centre, reach, out Vector3 end)) return false;
            float l = BotNavigationWorld.Length(_path), d = Danger(BotNavigationWorld.Corners(_path));
            float score = SurvivorTacticsRules.RouteScore(baseScore, l, d, false);
            if (score <= bestScore) return false;
            bestScore = score; goal = spot; target = end; length = l; danger = d;
            return true;
        }

        // A way (left in _path) to somewhere this objective can be used from: its own spot, else walkable ground round it
        // that is still in reach of it.
        private bool WayTo(Vector3 spot, Vector3 centre, float reach, out Vector3 end)
        {
            end = spot;
            for (int i = _stands.Count - 1; i >= 0; i--)
            {
                if (Time.time >= _stands[i].until) { _stands.RemoveAt(i); continue; }
                if ((_stands[i].centre - centre).sqrMagnitude > .25f) continue;
                return _stands[i].found && BotNavigationWorld.Path(transform.position, _stands[i].stand, _path, out end);
            }
            if (BotNavigationWorld.Path(transform.position, spot, _path, out end)) return true;
            bool found = StandFor(centre, reach, out end);
            _stands.Add((centre, end, found, Time.time + StandMemory));
            return found;
        }

        // Walkable ground within `reach` of an objective, on its level, that there is a way to (left in _path): the nearest
        // few such spots to us are tried, nearest first.
        private bool StandFor(Vector3 centre, float reach, out Vector3 stand)
        {
            _standSpots.Clear();
            for (int ring = 0; ring < 2; ring++)
                for (int i = 0; i < 8; i++)
                {
                    Vector3 wish = centre + Quaternion.Euler(0f, i * 45f + ring * 22.5f, 0f) * Vector3.forward * (reach * (ring == 0 ? .65f : 1f));
                    if (!NavMesh.SamplePosition(wish, out var hit, .6f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - centre.y) > 1.2f ||
                        SurvivorTacticsRules.Flat(hit.position, centre) > reach) continue;
                    _standSpots.Add((SurvivorTacticsRules.Flat(hit.position, transform.position), hit.position));
                }
            _standSpots.Sort(NearestFirst);
            for (int i = 0; i < _standSpots.Count && i < StandsTried; i++)
                if (BotNavigationWorld.Path(transform.position, _standSpots[i].at, _path, out stand)) return true;
            stand = centre;
            return false;
        }

        // ---------------------------------------------------------------- a closet they can't get into
        // The way to a hiding spot can end a step short of where it can be used from (a walk-in closet has to be stood in;
        // the navmesh stops at its door). A bot used to stand at the end of the route for as long as it wanted to hide:
        // twelve seconds of a security sweep, once, with Diddy 140 m away. Now it steps right up to the spot, and if a
        // moment of that doesn't get it in, leaves that one alone for a while and thinks again.
        private const float HideStepSeconds = 1.5f, HideStepReach = 3.5f, ShutOutSeconds = 60f, SweepHideSeconds = 8f;
        private readonly List<(HidingSpotInteractable spot, float until)> _shutOut = new List<(HidingSpotInteractable, float)>();
        private HidingSpotInteractable _stallSpot, _sweepSpot;
        private float _stallSince, _sweepSpotSince;
        /// <summary>Hiding spots this bot gave up on because it couldn't get in (tests and the benchmark).</summary>
        public int HidesGivenUp { get; private set; }

        private bool ShutOut(HidingSpotInteractable spot)
        {
            for (int i = _shutOut.Count - 1; i >= 0; i--)
            {
                if (Time.time >= _shutOut[i].until || !_shutOut[i].spot) { _shutOut.RemoveAt(i); continue; }
                if (_shutOut[i].spot == spot) return true;
            }
            return false;
        }

        private void GiveUpOn(HidingSpotInteractable spot, float seconds = ShutOutSeconds)
        {
            if (spot) _shutOut.Add((spot, Time.time + seconds));
            if (_hiding == spot) _hiding = null;
            _stallSpot = null;
            HidesGivenUp++;
            _decisionAt = 0f;
        }

        // At the end of the way to the spot being hidden in and still not able to use it. True while stepping up to it
        // (the frame is taken); the spot is given up (and _hiding cleared) once that hasn't worked.
        private bool HideStallTick()
        {
            var spot = _hiding;
            if (!spot || spot.IsOccupied.Value || spot.CanInteract(_actor)) { _stallSpot = null; return false; }
            var approach = Approach(spot);
            Vector3 to = (approach ? approach.position : spot.transform.position) - transform.position; to.y = 0f;
            if (_stallSpot != spot)
            {
                // Still on the way there.
                if (!(_route.Reached || !_route.HasRoute) || to.magnitude > HideStepReach) return false;
                _stallSpot = spot; _stallSince = Time.time;
            }
            if (to.magnitude > HideStepReach + 1f) { _stallSpot = null; return false; }   // gone off after something else
            if (to.sqrMagnitude < .01f || Time.time - _stallSince > HideStepSeconds) { GiveUpOn(spot); return false; }
            BotFooting.StepToward(_actor, to);
            return true;
        }
    }
}
