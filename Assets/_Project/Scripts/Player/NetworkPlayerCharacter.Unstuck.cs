using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// The host's side of UNSTICK ME (pause menu) and the catch for a player who has dropped out of the world (UnstuckRules).
    /// Bots have their own rescue (HunterBotController, SurvivorTactics) and are left to it.
    /// </summary>
    public partial class NetworkPlayerCharacter
    {
        private Vector3 _foothold;
        private bool _hasFoothold;
        private float _lowestGround = float.PositiveInfinity, _footholdNotedAt = -10f, _unstuckUsedAt = -1000f;

        /// <summary>How many times the host has put this player back on clear ground (tests, telemetry).</summary>
        public int GroundRescues { get; private set; }
        /// <summary>The last spot this player stood on walkable ground, once they have stood on any.</summary>
        public bool TryGetFoothold(out Vector3 foothold) { foothold = _foothold; return _hasFoothold; }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestUnstuckRpc() => UnstuckServer();

        // Owner side: holding a move input for a good while without getting anywhere (a wall, a prop, a gap) brings up where UNSTICK ME is.
        private UnstuckRules.StuckWatch _stuckWatch;
        /// <summary>How many times this player has been shown the "stuck?" hint (tests).</summary>
        public int StuckHintsShown { get; private set; }

        private void TickStuckHint(Vector2 move)
        {
            bool trying = move.sqrMagnitude > .25f && Time.timeScale > 0f && !IsStunned.Value && !IsHidden.Value && !IsDealt && !IsSeated &&
                !IsVaulting && !IsRidingVehicle && !ActionBusy && !BodyActionBusy;
            Vector3 at = transform.position;
            if (!_stuckWatch.Step(trying, at.x, at.z, Time.unscaledTime)) return;
            StuckHintsShown++;
            UI.OilArsenalHud.Notice(this, UnstuckRules.HintText(TouchControls.Active ? "PAUSE" : GameControls.UsingController ? GameControls.PauseLabel : "Esc"), 4f);
        }

        private void ResetUnstuckServer()
        {
            _hasFoothold = false; _lowestGround = float.PositiveInfinity; _footholdNotedAt = -10f; _unstuckUsedAt = -1000f;
        }

        /// <summary>Server: put this player back on clear ground, if the rules allow. True if they were moved.</summary>
        public bool UnstuckServer()
        {
            if (!IsServer || !IsSpawned || IsBot.Value || IsRecoveryProxy.Value) return false;
            bool guest = Role.Value == PlayerRole.Survivor && !HangoutOn;
            bool held = IsDowned || IsCarried || IsCarryingGuest || IsSeated || IsVaulting || IsHidden.Value || IsRidingVehicle || BodyActionBusy;
            float sinceUse = Time.unscaledTime - _unstuckUsedAt;
            var refusal = UnstuckRules.Check(CanActServer, held, sinceUse, (float)(PresentationTime - HitReactionAt.Value), guest, NearestDiddy());
            if (refusal != UnstuckRules.Refusal.None)
            {
                MechanicsNoticeServer(UnstuckRules.Message(refusal, UnstuckRules.CooldownSeconds - sinceUse));
                return false;
            }
            if (!TryFindClearGround(out Vector3 spot))
            {
                MechanicsNoticeServer(UnstuckRules.NoGround);
                return false;
            }
            MoveToClearGround(spot, UnstuckRules.Moved, "UNSTICK");
            _unstuckUsedAt = Time.unscaledTime;
            return true;
        }

        private float NearestDiddy()
        {
            float nearest = float.PositiveInfinity;
            foreach (var other in MechanicsActors)
                if (other != null && other != this && other.IsSpawned && other.IsAlive.Value && other.Role.Value == PlayerRole.Hunter)
                    nearest = Mathf.Min(nearest, Vector3.Distance(transform.position, other.transform.position));
            return nearest;
        }

        private void MoveToClearGround(Vector3 spot, string notice, string why)
        {
            SessionController.Instance?.WriteTelemetry($"PLAYER_{why} player={NetworkObjectId} from={transform.position} to={spot}");
            InterruptMechanicsServer(MechanicsInterrupt.Reset);
            _verticalVelocity = 0f;
            TeleportServer(spot + Vector3.up * .05f, transform.eulerAngles.y);
            GroundRescues++;
            MechanicsNoticeServer(notice);
        }

        // Off the walkable ground (inside a prop, under the floor): the nearest walkable point. On it but boxed in: a step out in
        // whichever direction has room, nearest ring first. Out of the world altogether: where they last stood.
        private bool TryFindClearGround(out Vector3 spot)
        {
            Vector3 here = transform.position;
            if (NavMesh.SamplePosition(here, out var near, UnstuckRules.SearchRadius, NavMesh.AllAreas) &&
                UnstuckRules.IsOffGround(Vector2.Distance(new Vector2(near.position.x, near.position.z), new Vector2(here.x, here.z)), near.position.y - here.y) &&
                RoomToStand(near.position))
            { spot = near.position; return true; }
            foreach (float ring in new[] { UnstuckRules.InnerRing, UnstuckRules.OuterRing })
                for (int i = 0; i < UnstuckRules.RingSpots; i++)
                {
                    Vector3 wish = here + Quaternion.Euler(0f, UnstuckRules.RingHeading(transform.eulerAngles.y, i), 0f) * Vector3.forward * ring;
                    if (!NavMesh.SamplePosition(wish, out var step, 1.5f, NavMesh.AllAreas) || Mathf.Abs(step.position.y - here.y) > UnstuckRules.MaxVerticalGap) continue;
                    if (!RoomToStand(step.position)) continue;
                    spot = step.position; return true;
                }
            if (_hasFoothold && RoomToStand(_foothold)) { spot = _foothold; return true; }
            spot = here;
            return false;
        }

        private bool RoomToStand(Vector3 feet)
        {
            float height = _cc != null ? _cc.height : 1.8f, radius = _cc != null ? _cc.radius : .35f;
            return GameplayPhysics.CanOccupy(feet + Vector3.up * .05f, height, radius, transform);
        }

        // Every gameplay tick of a human on foot: note where they last stood on walkable ground, and catch a fall out of the world.
        private void TrackFootholdServer()
        {
            if (IsBot.Value || _cc == null || !_cc.enabled || !_cc.isGrounded || IsVaulting) return;
            Vector3 at = transform.position;
            if (!UnstuckRules.FootholdDue(Time.unscaledTime - _footholdNotedAt, _hasFoothold ? Vector3.Distance(at, _foothold) : float.PositiveInfinity)) return;
            _footholdNotedAt = Time.unscaledTime;
            if (!NavMesh.SamplePosition(at, out _, .4f, NavMesh.AllAreas)) return;
            _foothold = at; _hasFoothold = true;
            _lowestGround = Mathf.Min(_lowestGround, at.y);
        }

        /// <summary>Server, each tick: a human who has dropped well below anywhere they have stood goes back to where they last did.</summary>
        private bool CatchFallenServer()
        {
            if (IsBot.Value || !_hasFoothold || !UnstuckRules.HasFallen(transform.position.y, _lowestGround)) return false;
            MoveToClearGround(_foothold, UnstuckRules.Fell, "VOID");
            return true;
        }
    }
}
