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
        Dodge, Drink, OilBottle, Reveal,
        Spectate, Pause,
        // Held rather than pressed: push-to-talk, and the emote wheel (slide to pick, let go to play).
        Talk, Emote,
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

        /// <summary>The Touch buttons setting (Visual Settings, phones only): Small, Medium (the default) or Large.</summary>
        public static readonly string[] ButtonSizeNames = { "Small", "Medium", "Large" };
        public const int DefaultButtonSize = 1;

        public static float ButtonScale(int size) => size <= 0 ? .85f : size >= 2 ? 1.2f : 1f;

        /// <summary>Screen heights the finger slides on the EMOTE button per unit of the emote wheel's cursor (it picks past .35).</summary>
        public const float WheelPerScreen = 4f;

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

        /// <summary>The emote wheel's cursor movement for a slide in pixels: the same share of the screen on any screen.</summary>
        public static Vector2 WheelDelta(Vector2 pixels, float screenHeight) =>
            screenHeight > 0 && !float.IsNaN(pixels.x) && !float.IsNaN(pixels.y) ? pixels / screenHeight * WheelPerScreen : Vector2.zero;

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
        /// Buttons beside the core cluster that the ability tray doesn't have, for what the player can do right now: Diddy's
        /// pink, light and oil bottle (while he has one), a guest's decoy and soda (while holding one), reveal for both, a
        /// dodge for whoever may dodge, the emote wheel; and only the camera cycle once out (as GatherAndSendLocalInput treats anyone dead or
        /// spectating). Written into <paramref name="into"/> so the HUD can ask every frame without allocating.
        /// </summary>
        public static void ContextButtons(PlayerRole role, bool alive, bool canDodge, bool hasSoda, bool hasOilBottle, List<TouchButton> into)
        {
            into.Clear();
            if (!alive || role == PlayerRole.Spectator) { into.Add(TouchButton.Spectate); return; }
            if (role == PlayerRole.Hunter)
            {
                into.Add(TouchButton.Boost);
                into.Add(TouchButton.Flashlight);
                if (hasOilBottle) into.Add(TouchButton.OilBottle);
            }
            else if (role == PlayerRole.Survivor)
            {
                into.Add(TouchButton.Decoy);
                if (hasSoda) into.Add(TouchButton.Drink);
            }
            else return;
            into.Add(TouchButton.Reveal);
            if (canDodge) into.Add(TouchButton.Dodge);
            into.Add(TouchButton.Emote);
        }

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
