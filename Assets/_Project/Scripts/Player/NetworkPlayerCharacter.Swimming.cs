using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // Swimming in the estate pool (SwimWater, SwimRules). Being in the water is read from the character's position, so
    // the host, the owner's prediction and every other peer agree without new network state. In the water: slower, no
    // sprint, jump, vault or crouch, no footsteps; the motion driver plays the swim clips and sinks the body.
    public partial class NetworkPlayerCharacter
    {
        /// <summary>In the pool now (alive, feet on the swim surface).</summary>
        public bool IsSwimming => IsAlive.Value && SwimWater.Any && SwimWater.At(transform.position) != null;

        private float SwimSpeedFactor() => IsSwimming ? SwimRules.SpeedFactor : 1f;

        // The map's ground under a guest (Cristal Lake's woods slow guests, never Diddy): read from the position, like swimming.
        private float GroundSpeedFactor() => Role.Value == ProjectHollywood.Networking.PlayerRole.Hunter || IsSwimming ? 1f : MapLandmarks.Current.GuestSpeedAt(transform.position);

        // Server: crouching makes no sense afloat (and a crouched capsule would sit lower than the surface).
        private void TickSwimmingServer()
        {
            if (IsCrouching.Value && IsSwimming) IsCrouching.Value = false;
            TryHaulOutServer();
        }

        private float _haulCheckAt;

        /// <summary>
        /// Server: a swimmer pushing into an edge they could reach up onto (a dock, a jetty, a steep bank) hauls out onto it.
        /// Without this every edge more than a step above the swim surface was a wall from the water: Cristal Lake's dock head
        /// held a swimmer for over a minute in the footage. Rides the vault's timer and arc like a window dive (no collision on
        /// the way: the edge is what it goes over), so bots that push at an edge climb out the same way players do.
        /// </summary>
        private void TryHaulOutServer()
        {
            if (_vaultTimer > 0f || Time.time < _haulCheckAt) return;
            _haulCheckAt = Time.time + .1f;
            if (_cc == null || !IsSwimming || !CanActServer || IsHidden.Value || ActionBusy || IsOilSliding.Value || OilRushRemaining.Value > 0) return;
            if (Hold.Value.kind != HoldKind.None || MechanicsMovementLocked || IsCarryingGuest) return;
            Vector2 move = _serverMoveInput;
            if (move.sqrMagnitude < .25f) return;
            var water = SwimWater.At(transform.position);
            if (water == null) return;
            Vector3 dir = Quaternion.Euler(0f, _serverLookYaw, 0f) * new Vector3(move.x, 0f, move.y); dir.y = 0f;
            if (dir.sqrMagnitude < .01f) return;
            dir.Normalize();
            if (!SwimRules.FindHaulOut(transform.position, dir, water.waterline, _cc.radius, _cc.height, transform, out Vector3 landing, out Transform edge)) return;

            ResetMovementEpochServer();
            Vector3 start = transform.position;
            _vaultStartPos = start;
            _vaultTargetPos = landing;
            _vaultObstacle = edge;
            _vaultDuration = SwimRules.HaulOutSeconds;
            _vaultTimer = _vaultDuration;
            // The feet clear the edge where the arc crosses it (about 40% of the way), like a window dive's sill.
            float crossing = .4f, lineY = Mathf.Lerp(start.y, landing.y, crossing);
            _vaultArc = Mathf.Max(.3f, (landing.y + .12f - lineY) / Mathf.Sin(crossing * Mathf.PI));
            _vaultThroughWall = true;
            ShowVaultServer(VaultKind.HaulOut, start, landing);
            _serverLookYaw = Quaternion.LookRotation(dir).eulerAngles.y;
            transform.rotation = Quaternion.Euler(0f, _serverLookYaw, 0f); SyncedYaw.Value = _serverLookYaw;
            _cc.enabled = false;
        }
    }
}
