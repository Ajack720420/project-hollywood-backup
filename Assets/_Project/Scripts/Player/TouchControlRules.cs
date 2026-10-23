using System.Collections.Generic;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Player
{
    /// <summary>The on-screen controls' buttons. Each one stands in for a key or pad button that GameControls already reads.</summary>
    public enum TouchButton : byte
    {
        None = 0,
        Jump, Crouch, Interact, Attack,
        // Role abilities: the HUD ability tray's cells, and the context buttons beside the core cluster.
        OilGun, Spray, Rush, Switch, Cloak, Shout, Boost, QuickTime, Heal, Gadget, Decoy, Flashlight,
        Spectate, Pause,
    }

    /// <summary>
    /// Rules behind the touch controls (phones, tablets and the editor's Device Simulator): the move stick, look drags,
    /// one-frame presses, and which button each HUD ability cell is. TouchControlsHud feeds them; TouchControls holds the state.
    /// </summary>
    public static class TouchControlRules
    {
        /// <summary>Share of the stick radius that still stands still, and the share past which the push sprints.</summary>
        public const float StickDeadzone = .12f, SprintFraction = .92f;
        /// <summary>Degrees turned by a drag the full screen height, per unit of look sensitivity (the default 180 turns 135°).</summary>
        public const float LookScale = .75f;

        private static readonly TouchButton[] HunterContext = { TouchButton.Boost, TouchButton.Flashlight };
        private static readonly TouchButton[] SurvivorContext = { TouchButton.Decoy };
        private static readonly TouchButton[] SpectatorContext = { TouchButton.Spectate };
        private static readonly TouchButton[] NoContext = { };

        /// <summary>Move input from how far the finger is from where it landed: full speed at the rim, nothing inside the deadzone.</summary>
        public static Vector2 Stick(Vector2 offset, float radius)
        {
            if (!(radius > 0) || float.IsNaN(offset.x) || float.IsNaN(offset.y) || float.IsInfinity(offset.x) || float.IsInfinity(offset.y))
                return Vector2.zero;
            float length = offset.magnitude;
            float pushed = length / radius;
            if (pushed <= StickDeadzone) return Vector2.zero;
            return offset / length * Mathf.Clamp01((pushed - StickDeadzone) / (1f - StickDeadzone));
        }

        /// <summary>Pushing the stick to its rim sprints, as clicking the left stick does on a pad.</summary>
        public static bool Sprinting(Vector2 offset, float radius) => radius > 0 && offset.magnitude >= radius * SprintFraction;

        /// <summary>Camera turn in degrees for a drag in pixels: the same share of the screen turns the same amount on any screen.</summary>
        public static Vector2 LookDegrees(Vector2 pixels, float screenHeight, float sensitivity, bool invertY)
        {
            if (!(screenHeight > 0) || float.IsNaN(pixels.x) || float.IsNaN(pixels.y) || float.IsInfinity(pixels.x) || float.IsInfinity(pixels.y))
                return Vector2.zero;
            var degrees = pixels / screenHeight * (sensitivity * LookScale);
            if (invertY) degrees.y = -degrees.y;
            return degrees;
        }

        /// <summary>
        /// A press counts in the frame it was made or the next (the UI may update before or after the player), never later:
        /// a tap made while nothing was reading the controls, such as with a menu open, must not fire afterwards.
        /// </summary>
        public static bool IsFresh(int pressedFrame, int frame) => pressedFrame >= 0 && frame >= pressedFrame && frame - pressedFrame <= 1;

        /// <summary>The button a HUD ability cell stands for, by the name the cell shows (GameplayHudUI.RoleHud).</summary>
        public static TouchButton ForAbility(string hudName) => hudName switch
        {
            "ATTACK" or "BAT" => TouchButton.Attack,
            // A guest's oil-gun input fires the freeze ray.
            "OIL GUN" or "FREEZE" => TouchButton.OilGun,
            "WIDE SPRAY" => TouchButton.Spray,
            "OIL RUSH" => TouchButton.Rush,
            "SWITCH" => TouchButton.Switch,
            "CLOAK" => TouchButton.Cloak,
            "TAKE THAT!" => TouchButton.Shout,
            "TIME" => TouchButton.QuickTime,
            "MEDKIT" => TouchButton.Heal,
            "GADGET" => TouchButton.Gadget,
            "LIGHT" => TouchButton.Flashlight,
            _ => TouchButton.None,
        };

        /// <summary>
        /// Buttons beside the core cluster that the ability tray doesn't have: Diddy's pink and light, a guest's decoy, and
        /// the camera cycle once out of the match (as GatherAndSendLocalInput treats anyone dead or spectating).
        /// </summary>
        public static IReadOnlyList<TouchButton> ContextButtons(PlayerRole role, bool alive) =>
            !alive || role == PlayerRole.Spectator ? SpectatorContext
            : role == PlayerRole.Hunter ? HunterContext
            : role == PlayerRole.Survivor ? SurvivorContext
            : NoContext;

        /// <summary>The safe area (Screen.safeArea, in pixels) as anchor fractions of the screen; all of it while the size is unknown.</summary>
        public static void SafeAnchors(float x, float y, float width, float height, float screenWidth, float screenHeight,
            out Vector2 min, out Vector2 max)
        {
            if (!(screenWidth > 0) || !(screenHeight > 0) || !(width > 0) || !(height > 0))
            {
                min = Vector2.zero; max = new Vector2(1f, 1f);
                return;
            }
            min = new Vector2(Mathf.Clamp01(x / screenWidth), Mathf.Clamp01(y / screenHeight));
            max = new Vector2(Mathf.Clamp01((x + width) / screenWidth), Mathf.Clamp01((y + height) / screenHeight));
        }
    }
}
