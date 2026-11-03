using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // The touch lock-on (LockOnRules): LOCK picks whoever is in front, in range and in the clear, and holds the camera on
    // them for a few seconds, so the axe lands without aiming and moving at once. It lets go if they slip out of sight, are
    // caught, or the time runs out; pressing LOCK again lets go early.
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
            if (ended) { EndLockOn(Time.time >= _lockOnUntil ? LockOnRules.Cooldown : .5f); return; }
            // The camera turns itself; a drag still tilts it up and down.
            float turn = Mathf.DeltaAngle(_localCameraYaw, LockOnRules.Steer(_localCameraYaw, LockOnRules.YawTo(transform.position, _lockOnTarget.transform.position), Time.deltaTime));
            input.look.x = turn;
        }

        private void BeginLockOn()
        {
            NetworkPlayerCharacter best = null;
            float bestAngle = float.MaxValue;
            Vector3 eye = transform.position + Vector3.up * 1.4f;
            foreach (var other in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
            {
                if (!Targetable(other)) continue;
                if (!LockOnRules.InView(transform.position, _localCameraYaw, other.transform.position, out float angle) || angle >= bestAngle) continue;
                if (!GameplayPhysics.HasLineOfSight(eye, other.transform.position + Vector3.up * 1.2f, transform, other.transform)) continue;
                best = other; bestAngle = angle;
            }
            if (best == null) { _lockOnReadyAt = Time.time + .4f; return; }
            _lockOnTarget = best;
            _lockOnUntil = Time.time + LockOnRules.Seconds;
            _lockOnSeenAt = Time.time;
        }

        /// <summary>The guest (or Diddy) the camera is held on, or null.</summary>
        public NetworkPlayerCharacter LockOnTarget => LockOnActive ? _lockOnTarget : null;

        /// <summary>Hold the camera on this target from now (a touch oil-gun shot at them does this), refreshing the timer.</summary>
        public void LockCameraOn(NetworkPlayerCharacter target)
        {
            if (!Targetable(target)) return;
            _lockOnTarget = target;
            _lockOnUntil = Time.time + LockOnRules.Seconds;
            _lockOnSeenAt = Time.time;
        }

        private void EndLockOn(float cooldown)
        {
            _lockOnTarget = null;
            _lockOnReadyAt = Time.time + cooldown;
        }

        // The other side, standing and in the open: Diddy locks onto guests, a guest onto Diddy.
        private bool Targetable(NetworkPlayerCharacter other) =>
            other != null && other != this && other.IsSpawned && other.IsAlive.Value && !other.IsHidden.Value &&
            ((Role.Value == PlayerRole.Hunter && other.Role.Value == PlayerRole.Survivor) ||
             (Role.Value == PlayerRole.Survivor && other.Role.Value == PlayerRole.Hunter));
    }
}
