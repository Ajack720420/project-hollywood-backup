using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // The lock-on (LockOnRules): LOCK on touch or the right stick press on a pad picks whoever is in front, in range and in the
    // clear, and holds the camera on them, so the axe lands without aiming and moving at once. It lets go if they slip out of
    // sight, are caught, or the time runs out; pressing it again lets go early. On a pad a flick of the right stick moves the
    // lock to the next guest that way.
    public partial class NetworkPlayerCharacter
    {
        private RemoteTrack _remoteTrack;
        private NetworkPlayerCharacter _lockOnTarget;
        private float _lockOnUntil, _lockOnReadyAt, _lockOnSeenAt;

        public bool LockOnActive => _lockOnTarget != null && Time.time < _lockOnUntil;

        private void ApplyLockOn(ref GameplayInput input)
        {
            if (input.lockOn)
            {
                if (_lockOnTarget != null) EndLockOn(0f);
                else if (Time.time >= _lockOnReadyAt) BeginLockOn();
            }
            if (_lockOnTarget == null) return;
            Vector3 eye = transform.position + Vector3.up * 1.4f, chest = _lockOnTarget.transform.position + Vector3.up * 1.2f;
            bool ended = !IsAlive.Value || Time.time >= _lockOnUntil || !Targetable(_lockOnTarget) || !LockOnRules.Holds(transform.position, _lockOnTarget.transform.position);
            // Walls are checked a few times a second: the cast allocates, and a phone feels that every frame.
            if (!ended && Time.time - _lockOnSeenAt > .2f)
            {
                _lockOnSeenAt = Time.time;
                ended = !GameplayPhysics.HasLineOfSight(eye, chest, transform, _lockOnTarget.transform);
            }
            if (ended) { EndLockOn(Time.time >= _lockOnUntil && !GameControls.UsingController ? LockOnRules.Cooldown : .5f); return; }
            if (!_wheelOpen) FlickLockOn();
            // The camera turns itself; a drag still tilts it up and down.
            float turn = Mathf.DeltaAngle(_localCameraYaw, LockOnRules.Steer(_localCameraYaw, LockOnRules.YawTo(transform.position, _lockOnTarget.transform.position), Time.deltaTime));
            input.look.x = turn;
        }

        private void BeginLockOn()
        {
            var best = LockOnCandidate();
            if (best == null) { _lockOnReadyAt = Time.time + .4f; return; }
            _lockOnTarget = best;
            _lockOnUntil = Time.time + LockSeconds;
            _lockOnSeenAt = Time.time;
            if (GameControls.UsingController) UI.ControlHints.UsedLock();
        }

        private static float LockSeconds => GameControls.UsingController ? LockOnRules.PadSeconds : LockOnRules.Seconds;

        /// <summary>Who pressing lock-on would pick right now: the one nearest the middle of the view that the player can see.</summary>
        public NetworkPlayerCharacter LockOnCandidate()
        {
            NetworkPlayerCharacter best = null;
            float bestAngle = float.MaxValue;
            Vector3 eye = transform.position + Vector3.up * 1.4f;
            foreach (var other in MechanicsActors)
            {
                if (!Targetable(other)) continue;
                if (!LockOnRules.InView(transform.position, _localCameraYaw, other.transform.position, out float angle) || angle >= bestAngle) continue;
                if (!GameplayPhysics.HasLineOfSight(eye, other.transform.position + Vector3.up * 1.2f, transform, other.transform)) continue;
                best = other; bestAngle = angle;
            }
            return best;
        }

        private bool _lockFlickArmed = true;

        // A flick of the right stick moves the lock to the next guest that way, if there's one in sight.
        private void FlickLockOn()
        {
            var pad = GameControls.UsingController ? UnityEngine.InputSystem.Gamepad.current : null;
            if (pad == null) return;
            float x = pad.rightStick.ReadUnprocessedValue().x;
            if (Mathf.Abs(x) < LockOnRules.FlickRearm) { _lockFlickArmed = true; return; }
            if (!_lockFlickArmed || Mathf.Abs(x) < LockOnRules.Flick) return;
            _lockFlickArmed = false;
            Vector3 eye = transform.position + Vector3.up * 1.4f;
            float from = Mathf.DeltaAngle(_localCameraYaw, LockOnRules.YawTo(transform.position, _lockOnTarget.transform.position));
            NetworkPlayerCharacter best = null;
            float bestGap = float.PositiveInfinity;
            foreach (var other in MechanicsActors)
            {
                if (other == _lockOnTarget || !Targetable(other) || !LockOnRules.Holds(transform.position, other.transform.position)) continue;
                float gap = LockOnRules.FlickGap(from, Mathf.DeltaAngle(_localCameraYaw, LockOnRules.YawTo(transform.position, other.transform.position)), x > 0f);
                if (gap >= bestGap || !GameplayPhysics.HasLineOfSight(eye, other.transform.position + Vector3.up * 1.2f, transform, other.transform)) continue;
                best = other; bestGap = gap;
            }
            if (best != null) LockCameraOn(best);
        }

        /// <summary>The guest (or Diddy) the camera is held on, or null.</summary>
        public NetworkPlayerCharacter LockOnTarget => LockOnActive ? _lockOnTarget : null;

        /// <summary>Hold the camera on this target from now (a touch oil-gun shot at them does this), refreshing the timer.</summary>
        public void LockCameraOn(NetworkPlayerCharacter target)
        {
            if (!Targetable(target)) return;
            _lockOnTarget = target;
            _lockOnUntil = Time.time + LockSeconds;
            _lockOnSeenAt = Time.time;
        }

        private void EndLockOn(float cooldown)
        {
            _lockOnTarget = null;
            _lockOnReadyAt = Time.time + cooldown;
        }

        // The other side, standing and in the open: Diddy locks onto guests, a guest onto Diddy.
        private bool Targetable(NetworkPlayerCharacter other) =>
            other != null && other != this && other.IsSpawned && other.IsAlive.Value && !other.IsHidden.Value && !other.IsDealt &&
            ((Role.Value == PlayerRole.Hunter && other.Role.Value == PlayerRole.Survivor) ||
             (Role.Value == PlayerRole.Survivor && other.Role.Value == PlayerRole.Hunter));
    }
}
