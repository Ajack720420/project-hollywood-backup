using ProjectHollywood.Gameplay;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// Sitting in a hangout car (HangoutVehicle, VehicleRules). Like the D train's passengers, a rider is a hidden body carried
    /// along (IsHidden); the car's seats say who is aboard, and the host puts them beside a door when they get out. The driver's
    /// stick and handbrake travel to the host as drive input; the rest is the car's.
    /// </summary>
    public partial class NetworkPlayerCharacter
    {
        /// <summary>The car this guest is sitting in, or null. Read from the car's replicated seats, so every peer agrees.</summary>
        public HangoutVehicle RidingVehicle => HangoutVehicle.Carrying(this);
        public bool IsRidingVehicle => HangoutVehicle.Carrying(this) != null;

        private DriveInput _driveInput;
        private float _driveInputAt = -100f;
        private float _localLookAt = -100f, _localDriveSentAt = -100f;
        private DriveInput _localDriveSent;

        /// <summary>Host: how long ago this driver's controls last arrived.</summary>
        public float DriveInputAge => Time.unscaledTime - _driveInputAt;

        // ---------------------------------------------------------------- host: boarding
        internal void OnEnterVehicleServer(HangoutVehicle car, int seat)
        {
            if (!IsServer) return;
            InterruptMechanicsServer(MechanicsInterrupt.Hidden);
            IsCrouching.Value = false; IsSprinting.Value = false;
            _serverMoveInput = Vector2.zero; _serverSprintInput = _serverJumpRequested = false;
            _driveInput = default; _driveInputAt = -100f;
            IsHidden.Value = true;
            TeleportServer(car.SeatWorld(seat), car.transform.eulerAngles.y);
            if (seat == 0) MechanicsNoticeServer("DRIVING THE " + car.DisplayName.ToUpperInvariant());
        }

        internal void OnExitVehicleServer(Vector3 spot, float yaw, Vector3 bailVelocity)
        {
            if (!IsServer) return;
            IsHidden.Value = false;
            _driveInput = default; _driveInputAt = -100f;
            TeleportServer(spot, yaw);
            // Out of a car that was flying: thrown the way it was going.
            if (bailVelocity.sqrMagnitude > VehicleRules.BailOutSpeed * VehicleRules.BailOutSpeed)
            {
                Vector3 away = bailVelocity; away.y = 0f;
                LaunchServer(away.normalized, VehicleRules.BailOutSpeedFor(away.magnitude), VehicleRules.BailOutUp, "BAILED OUT");
            }
        }

        // A hidden rider's body rides in its seat (called from TickServerMovement's hidden branch).
        private void FollowVehicleServer()
        {
            var car = RidingVehicle;
            if (car == null) return;
            int seat = car.SeatOf(this);
            if (seat < 0) return;
            transform.SetPositionAndRotation(car.SeatWorld(seat), Quaternion.Euler(0f, car.transform.eulerAngles.y, 0f));
        }

        // ---------------------------------------------------------------- owner: input while riding
        // In place of walking and the rest of the controls while the owner sits in a car (see GatherAndSendLocalInput).
        private void GatherVehicleInput(GameplayInput input, bool attackPressed)
        {
            var car = RidingVehicle;
            if (car == null) return;
            float now = Time.unscaledTime;
            // The camera settles behind the car's heading unless the player is looking around.
            if (input.look.sqrMagnitude > .0004f) _localLookAt = now;
            if (now - _localLookAt > 1.2f && Mathf.Abs(car.SpeedMetresPerSecond) > 2f)
            {
                float heading = car.transform.eulerAngles.y + (car.SpeedMetresPerSecond < 0f ? 180f : 0f);
                _localCameraYaw = Mathf.MoveTowardsAngle(_localCameraYaw, heading, 85f * Time.deltaTime);
            }
            // Anyone in the car works the radio (CarRadioRules): R, the D-pad's right and left, or RADIO on a touch screen.
            int tune = RadioStepPressed();
            if (tune != 0) RequestRadioRpc(tune);
            if (car.SeatOf(this) == 0)
            {
                var kb = Keyboard.current; var pad = Gamepad.current;
                bool brake = (kb != null && kb.spaceKey.isPressed) || (pad != null && pad.buttonSouth.isPressed) || TouchControls.IsHeld(TouchButton.Jump);
                // The stick's up and down drives too; the touch pedals and a pad's triggers (RT gas, LT reverse) add to it.
                bool gas = TouchControls.IsHeld(TouchButton.Gas) || (pad != null && GameControls.TriggerHeld(pad, true));
                bool reverse = TouchControls.IsHeld(TouchButton.Reverse) || (pad != null && GameControls.TriggerHeld(pad, false));
                var drive = DriveInput.Clean(VehicleRules.Throttle(input.move.y, gas, reverse), input.move.x, brake);
                bool changed = Mathf.Abs(drive.throttle - _localDriveSent.throttle) > .02f || Mathf.Abs(drive.steer - _localDriveSent.steer) > .02f || drive.handbrake != _localDriveSent.handbrake;
                // Changes go straight away; a held input is repeated so the host never sees it go stale.
                if (changed ? now - _localDriveSentAt > .03f : now - _localDriveSentAt > .2f)
                {
                    _localDriveSent = drive; _localDriveSentAt = now;
                    SubmitDriveInputRpc(drive.throttle, drive.steer, drive.handbrake);
                }
                // A pad's right trigger is the gas, so its horn is the right bumper; everywhere else the attack button honks.
                bool honk = GameControls.UsingController ? GameControls.Pressed(pad?.rightShoulder) : attackPressed;
                if (honk) RequestHonkRpc();
            }
            // The interact button (sent with the other controls) gets out: PerformInteractServer.
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void SubmitDriveInputRpc(float throttle, float steer, bool handbrake) =>
            SetDriveInputServer(DriveInput.Clean(throttle, steer, handbrake));

        /// <summary>Server: the driver's controls. Only whoever sits in the driver's seat is listened to.</summary>
        public bool SetDriveInputServer(DriveInput input)
        {
            var car = RidingVehicle;
            if (!IsServer || car == null || car.SeatOf(this) != 0) return false;
            _driveInput = input;
            _driveInputAt = Time.unscaledTime;
            car.SetInputServer(input);
            return true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void RequestHonkRpc()
        {
            var car = RidingVehicle;
            if (car != null && car.SeatOf(this) == 0) car.HonkServer();
        }

        // +1 for the next preset, -1 for the one before, 0 for no press this frame.
        private static int RadioStepPressed()
        {
            var kb = Keyboard.current; var pad = Gamepad.current;
            if (TouchControls.Consume(TouchButton.Radio)) return 1;
            if (kb != null && GameControls.Pressed(kb.rKey)) return 1;
            if (pad != null && GameControls.PadPressed(pad, PadLayout.Right)) return 1;
            if (pad != null && GameControls.PadPressed(pad, PadLayout.Left)) return -1;
            return 0;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void RequestRadioRpc(int step)
        {
            var car = RidingVehicle;
            if (car != null) car.TuneServer(this, step);
        }

        private string VehiclePrompt() => $"[{GameControls.InteractLabel}] Get out";

        // The camera rides above and behind the car while the owner sits in it.
        private Transform VehicleCameraTarget() => RidingVehicle != null ? RidingVehicle.transform : null;
    }
}
