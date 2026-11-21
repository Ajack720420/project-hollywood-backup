using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// Survivor electric scooter riding state & controls.
    /// Uses the player's own CharacterController and client-side prediction (SimulateOnFoot) so riding
    /// through house doorways, down porches/stoops, and up subway stairs works smoothly both offline
    /// and over the network with zero rubberbanding.
    /// </summary>
    public partial class NetworkPlayerCharacter
    {
        private bool _scooterJumpAirborne;

        public bool IsRidingScooter =>
            MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.IsScooterRider(this);

        public bool IsScooterJumpAirborne => IsRidingScooter && _scooterJumpAirborne;

        public float ScooterBatteryPercent =>
            MatchStateNetwork.Instance != null ? MatchStateNetwork.Instance.ScooterBatteryPercent : 0f;

        internal void OnMountScooterServer()
        {
            _scooterJumpAirborne = false;
            if (!IsServer) return;
            InterruptMechanicsServer(MechanicsInterrupt.Hidden);
            IsCrouching.Value = false;
            IsSprinting.Value = false;
            ApplyCapsuleShape();
        }

        internal void OnDismountScooterServer()
        {
            _scooterJumpAirborne = false;
            if (!IsServer) return;
            ApplyCapsuleShape();
        }

        public void DismountScooterIfRidingServer(string notice = null)
        {
            if (!IsServer || !IsRidingScooter) return;
            MatchStateNetwork.Instance?.DismountScooterServer(this, notice);
        }

        private bool TryScooterInteractServer()
        {
            if (!IsServer || !IsRidingScooter) return false;
            return MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.DismountScooterServer(this);
        }

        private bool TryScooterPrompt(out string prompt)
        {
            if (IsRidingScooter)
            {
                prompt = InteractionSelectionRules.BindPrompt(
                    ElectricScooterRules.RidingPrompt(ScooterBatteryPercent),
                    GameControls.InteractLabel,
                    GameControls.Hint(GameControls.South, "JUMP", "Space"));
                return true;
            }
            prompt = string.Empty;
            return false;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void RequestScooterBellRpc()
        {
            MatchStateNetwork.Instance?.RequestScooterBellServer(this);
        }
    }
}
