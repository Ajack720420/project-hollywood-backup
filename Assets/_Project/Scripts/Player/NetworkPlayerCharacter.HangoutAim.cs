using ProjectHollywood.Gameplay;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// Aiming down sights with a hangout gun (HangoutAimRules): hold the left trigger (or the right mouse button) with a gun out
    /// and the view zooms in over the shoulder, the stick slows down, a close target slows it further, and the shot is tighter.
    /// All of it is the owner's own view; the host only learns "aimed" with the shot, to tighten the spread.
    /// A guest in a match aims the same way on a controller (PadLayout.Focus; Diddy's trigger is his lock-on).
    /// </summary>
    public partial class NetworkPlayerCharacter
    {
        private float _adsBlend;
        private bool _adsHeld;

        /// <summary>0 from the hip to 1 fully aimed: the camera, FOV, crosshair and look speed follow it.</summary>
        public float HangoutAimBlend => _adsBlend;
        public bool HangoutAiming => _adsBlend > .5f;

        // Owner: the left trigger on a pad (L2 on a PlayStation one), or the right mouse button while the cursor is locked.
        private bool ReadHangoutAimHeld()
        {
            if (!HangoutOn || HangoutGunHeld == HangoutGun.Fists || IsRidingVehicle || IsHidden.Value || !IsAlive.Value) return false;
            var pad = Gamepad.current; var mouse = Mouse.current;
            if (pad != null && GameControls.TriggerHeld(pad, false)) return true;
            return mouse != null && _cursorLocked && mouse.rightButton.isPressed;
        }

        private bool ReadMatchAimHeld(in GameplayInput input) =>
            input.padFocus && Role.Value == Networking.PlayerRole.Survivor && !IsHidden.Value && IsAlive.Value && GameControls.UsingController;

        /// <summary>The zoom in a match is a pistol's, the gentlest of the hangout's.</summary>
        private HangoutGun AimZoomGun => HangoutOn ? HangoutGunHeld : HangoutGun.Pistol;

        // Owner, each camera update: ease toward aimed or the hip.
        private void StepHangoutAim(float dt)
        {
            bool want = _adsHeld && !PlayerMenuUI.BlocksGameplay && (!HangoutOn || HangoutGunHeld != HangoutGun.Fists);
            _adsBlend = HangoutAimRules.Step(_adsBlend, want, dt);
        }

        // Owner (pad only): is the crosshair near a friend or a party guest? Then the stick slows so it is easier to stay on them.
        private bool HangoutAimOnTarget()
        {
            var camera = Camera.main;
            if (camera == null || !GameControls.UsingController || HangoutGunHeld == HangoutGun.Fists) return false;
            Vector3 view = camera.transform.position, forward = camera.transform.forward;
            foreach (var other in MechanicsActors)
                if (CanShootAt(other) && NearCrosshair(view, forward, other.transform.position + Vector3.up * 1.1f)) return true;
            var crowd = HangoutNpcs.Ordered;
            for (int i = 0; i < crowd.Count; i++)
            {
                var npc = crowd[i];
                if (npc == null || npc.IsDown || npc.FarHidden || !npc.isActiveAndEnabled) continue;
                if (NearCrosshair(view, forward, npc.transform.position + Vector3.up * 1.1f)) return true;
            }
            return false;
        }

        private static bool NearCrosshair(Vector3 view, Vector3 forward, Vector3 point)
        {
            Vector3 to = point - view;
            float distance = to.magnitude;
            return distance > .5f && distance <= HangoutAimRules.FrictionRange && HangoutAimRules.OnTarget(Vector3.Angle(forward, to), distance);
        }
    }
}
