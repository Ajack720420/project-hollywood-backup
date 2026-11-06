using ProjectHollywood.Gameplay;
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
        }
    }
}
