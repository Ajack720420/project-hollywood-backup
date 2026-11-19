using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Player
{
    /// <summary>A control belongs to the finger that pressed it, until that finger releases or input is cancelled.</summary>
    public struct TouchPointerCapture
    {
        private bool _captured;
        private int _pointer;
        public bool IsCaptured => _captured;
        public bool Owns(int pointer) => _captured && _pointer == pointer;
        public bool TryCapture(int pointer)
        {
            if (_captured) return false;
            _captured = true; _pointer = pointer;
            return true;
        }
        public bool Release(int pointer)
        {
            if (!Owns(pointer)) return false;
            Cancel(); return true;
        }
        public void Cancel() { _captured = false; }
    }

    /// <summary>The on-screen controls' buttons. Each one stands in for a key or pad button that GameControls already reads.</summary>
    public enum TouchButton : byte
    {
        None = 0,
        Jump, Crouch, Interact, Attack,
        // A hangout (HangoutTouchRules): GUN changes the gun; GAS and REVERSE are a driver's pedals (held).
        Gun, Gas, Reverse,
        // Role abilities: the HUD ability tray's cells, and the context buttons beside the core cluster.
        OilGun, Spray, Rush, Switch, Cloak, Shout, Boost, QuickTime, Heal, Gadget, Decoy, Flashlight,
        Dodge, Drink, OilBottle, Reveal,
        Spectate, Pause,
        // TALK toggles the mic; the emote wheel is held (slide to pick, let go to play) or tapped open.
        Talk, Emote,
        // Pressed: toggles the lock-on.
        LockOn,
        // A guest's ping (TeamPingRules): what the crosshair is on; a quick second tap marks danger.
        Ping,
        // Diddy's slip trap (OilTrapRules): poured just in front of him. The bottle's hold still pours one too.
        Trap,
        // A hangout car's radio (CarRadioRules): each tap turns to the next preset, OFF included. Any rider has it.
        Radio,
    }

    /// <summary>What the player has and is doing, as far as the on-screen buttons show it (TouchControlsHud fills it each frame).</summary>
    public struct TouchPlayerState
    {
        public PlayerRole role;
        public HunterEquipment hunterEquipment;
        public SurvivorWeapon survivorWeapon;
        public bool holdingSpatula, hasMeleeWeapon, traitor, canInteract, flashlightOn, revealActive, pinkActive, pinkUsed, pastHalfway, staminaForDodge, lockedOn, talkOn;
        /// <summary>Diddy's X-ray recharge, seconds (0 = ready).</summary>
        public float xrayCooldown;
        public bool crouching;
        public int decoys, oilBottles, sodas;
        /// <summary>At a hangout: whether the player is in a car (and drives it), and the gun in their hands.</summary>
        public bool hangout, riding, driver;
        public HangoutGun gun;
        /// <summary>The radio preset of the car being ridden (CarRadioRules; 0 = off).</summary>
        public byte radio;
        /// <summary>Diddy's slip traps ready to pour (MatchStateNetwork.OilTrapCharges).</summary>
        public int oilTraps;
    }

    /// <summary>A button's look this frame: its name, a count or state under it, whether it does anything now, and whether it's on.</summary>
    public readonly struct TouchButtonLook
    {
        public TouchButtonLook(string label, string detail, bool usable, bool lit)
        {
            Label = label; Detail = detail; Usable = usable; Lit = lit;
        }

        public string Label { get; }
        public string Detail { get; }
        public bool Usable { get; }
        public bool Lit { get; }
    }

    /// <summary>
    /// Rules behind the touch controls (phones, tablets and the editor's Device Simulator): the move stick, look drags,
    /// one-frame presses, and which button each HUD ability cell is. TouchControlsHud feeds them; TouchControls holds the state.
    /// </summary>
    public static class TouchControlRules
    {
        /// <summary>
        /// A touch screen shows only dodge, the camera cycle, the light and Diddy's oil gun and trap beside the core buttons
        /// until MORE opens the rest.
        /// </summary>
        public static bool ShowPhoneContext(TouchButton button, bool expanded) =>
            expanded || button == TouchButton.Dodge || button == TouchButton.Spectate || button == TouchButton.Flashlight ||
            button == TouchButton.OilGun || button == TouchButton.Trap ||
            // A hangout's gun button, a driver's pedals and a rider's radio are always in reach (HangoutTouchRules).
            button == TouchButton.Gun || button == TouchButton.Gas || button == TouchButton.Reverse || button == TouchButton.Radio;

        /// <summary>
        /// Where LIGHT sits in the thumb cluster (from its bottom-right corner): Diddy's beside PINK, a guest's above REVEAL
        /// on the right edge, since their soda has Diddy's spot.
        /// </summary>
        public static Vector2 FlashlightButtonAt(PlayerRole role) =>
            role == PlayerRole.Survivor ? new Vector2(-44f, 430f) : new Vector2(-396f, 252f);

        /// <summary>Share of the stick radius that still stands still, and the share past which the push sprints.</summary>
        public const float StickDeadzone = .12f, SprintFraction = .92f;
        // Once sprinting, ease clearly inward to walk; thumb jitter near the rim must not toggle speed every frame.
        public const float SprintReleaseFraction = .78f;
        /// <summary>Degrees turned by a drag the full screen height, per unit of look sensitivity (the default 180 turns 135°).</summary>
        public const float LookScale = .75f;

        /// <summary>The Touch buttons setting (Visual Settings, phones only): Small, Medium (the default) or Large.</summary>
        public static readonly string[] ButtonSizeNames = { "Small", "Medium", "Large" };
        public const int DefaultButtonSize = 1;

        public static float ButtonScale(int size) => size <= 0 ? .85f : size >= 2 ? 1.2f : 1f;

        /// <summary>
        /// The Interface size setting's factor (UiScale): Standard, or Large. Large is 1.15 because that is as far as the touch
        /// layout goes on every common phone and tablet shape, at every button size, without a button meeting the HUD.
        /// </summary>
        public static float InterfaceScale(int setting) => setting >= 1 ? 1.15f : 1f;

        /// <summary>
        /// The same setting on a PC or handheld (GAMEPLAY settings): Standard, Large or Extra large. No thumb cluster to clear,
        /// so it goes a step further, for a 7-inch handheld like the ROG Ally or a TV across the room.
        /// </summary>
        public static readonly string[] DesktopInterfaceNames = { "Standard", "Large", "Extra large" };
        public static float DesktopInterfaceScale(int setting) => setting <= 0 ? 1f : setting == 1 ? 1.15f : 1.25f;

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
        public static bool Sprinting(Vector2 offset, float radius, bool wasSprinting = false) =>
            radius > 0 && !float.IsInfinity(radius) &&
            !float.IsNaN(offset.x) && !float.IsNaN(offset.y) && !float.IsInfinity(offset.x) && !float.IsInfinity(offset.y) &&
            offset.magnitude >= radius * (wasSprinting ? SprintReleaseFraction : SprintFraction);

        /// <summary>These action buttons also let their initiating finger steer the camera after the press.</summary>
        public static bool DragLooks(TouchButton button) => button == TouchButton.Attack || button == TouchButton.Jump ||
            button == TouchButton.Dodge || button == TouchButton.OilGun || button == TouchButton.Spray;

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
            "ATTACK" or "BAT" or "GUN" or "FISTS" => TouchButton.Attack,
            // A guest's oil-gun input fires the freeze ray.
            "OIL GUN" or "FREEZE" => TouchButton.OilGun,
            "WIDE SPRAY" => TouchButton.Spray,
            "OIL RUSH" => TouchButton.Rush,
            "SWITCH" => TouchButton.Switch,
            "CLOAK" => TouchButton.Cloak,
            "TAKE THAT!" => TouchButton.Shout,
            "X-RAY" => TouchButton.Reveal,
            "TIME" => TouchButton.QuickTime,
            "MEDKIT" => TouchButton.Heal,
            "GADGET" => TouchButton.Gadget,
            "LIGHT" => TouchButton.Flashlight,
            _ => TouchButton.None,
        };

        /// <summary>
        /// Buttons beside the core cluster, for what the player can do right now: Diddy's oil gun (also in the ability tray,
        /// but out of thumb reach there), slip trap, pink, light and oil bottle (while he has one), a guest's decoy and soda (while holding one), reveal for both, a
        /// dodge for whoever may dodge, the emote wheel; and only the camera cycle once out (as GatherAndSendLocalInput treats anyone dead or
        /// spectating). Written into <paramref name="into"/> so the HUD can ask every frame without allocating.
        /// </summary>
        public static void ContextButtons(PlayerRole role, bool alive, bool canDodge, bool hasSoda, bool hasOilBottle, List<TouchButton> into)
        {
            into.Clear();
            if (!alive || role == PlayerRole.Spectator) { into.Add(TouchButton.Spectate); return; }
            if (role == PlayerRole.Hunter)
            {
                // His oil gun gets a thumb button by ATTACK (it locks on, NetworkPlayerCharacter.OilAimPoint), and the
                // slip trap its own button rather than only a hold on the bottle, which hides with no bottles left.
                into.Add(TouchButton.OilGun);
                into.Add(TouchButton.Trap);
                into.Add(TouchButton.Boost);
                into.Add(TouchButton.Flashlight);
                if (hasOilBottle) into.Add(TouchButton.OilBottle);
            }
            else if (role == PlayerRole.Survivor)
            {
                // A guest's light gets its own button too (the tray's LIGHT cell sits behind MORE on a phone).
                into.Add(TouchButton.Flashlight);
                into.Add(TouchButton.Decoy);
                if (hasSoda) into.Add(TouchButton.Drink);
                into.Add(TouchButton.Ping);
            }
            else return;
            into.Add(TouchButton.Reveal);
            if (canDodge) into.Add(TouchButton.Dodge);
            into.Add(TouchButton.LockOn);
            into.Add(TouchButton.Emote);
        }

        /// <summary>
        /// What a button shows: ATTACK names the weapon it swings or fires, USE lights up when there's something to use, the
        /// item buttons count what's left, PINK says when it opens or that it's spent, LIGHT and REVEAL light up while on, and
        /// DODGE dims until there's stamina for one. Dimmed buttons still take a press (the game decides); they only look spent.
        /// </summary>
        public static TouchButtonLook Look(TouchButton button, in TouchPlayerState s)
        {
            // A hangout names the gun, the horn, the handbrake and the way out (HangoutTouchRules).
            var hangoutLook = HangoutTouchRules.Look(button, s);
            if (hangoutLook.HasValue) return hangoutLook.Value;
            switch (button)
            {
                case TouchButton.Attack: return new TouchButtonLook(AttackLabel(s), "", AttackUsable(s), false);
                case TouchButton.Interact: return new TouchButtonLook("USE", "", s.canInteract, s.canInteract);
                case TouchButton.Crouch: return new TouchButtonLook(s.crouching ? "STAND" : "CROUCH", "", s.role == PlayerRole.Survivor, s.crouching);
                case TouchButton.Decoy: return Counted("DECOY", s.decoys);
                case TouchButton.OilBottle: return Counted("BOTTLE", s.oilBottles);
                case TouchButton.Trap: return Counted("TRAP", s.oilTraps);
                case TouchButton.Drink: return Counted("SODA", s.sodas);
                case TouchButton.Boost:
                    return s.pinkActive ? new TouchButtonLook("PINK", "ON", true, true)
                        : s.pinkUsed ? new TouchButtonLook("PINK", "USED", false, false)
                        : !s.pastHalfway ? new TouchButtonLook("PINK", "HALFTIME", false, false)
                        : new TouchButtonLook("PINK", "READY", true, true);
                case TouchButton.Flashlight: return new TouchButtonLook("LIGHT", s.flashlightOn ? "ON" : "", true, s.flashlightOn);
                // Diddy's Reveal is his X-ray (XRayRules): dim while it recharges.
                case TouchButton.Reveal:
                    return s.role == PlayerRole.Hunter ? new TouchButtonLook("X-RAY", s.revealActive ? "ON" : "", !s.revealActive && s.xrayCooldown <= 0f, s.revealActive)
                        : new TouchButtonLook("REVEAL", s.revealActive ? "ON" : "", !s.revealActive, s.revealActive);
                case TouchButton.Talk: return new TouchButtonLook("TALK", s.talkOn ? "MIC ON" : "", true, s.talkOn);
                case TouchButton.LockOn: return new TouchButtonLook("LOCK", s.lockedOn ? "ON" : "", true, s.lockedOn);
                case TouchButton.Dodge: return new TouchButtonLook("DODGE", "", s.staminaForDodge, false);
                default: return new TouchButtonLook(DefaultLabel(button), "", true, false);
            }
        }

        /// <summary>Does an interaction prompt offer the USE button? Prompts that only report (getting up, searching) don't.</summary>
        public static bool PromptOffersUse(string prompt) => !string.IsNullOrEmpty(prompt) && prompt.Contains("[USE]");

        // Built once: the HUD asks every frame, and phones feel garbage collection.
        private static readonly string[] CountTexts = BuildCountTexts(20);

        private static TouchButtonLook Counted(string label, int count)
        {
            int shown = Mathf.Max(0, count);
            return new TouchButtonLook(label, shown < CountTexts.Length ? CountTexts[shown] : "×" + shown, count > 0, false);
        }

        private static string[] BuildCountTexts(int count)
        {
            var texts = new string[count + 1];
            for (int i = 0; i <= count; i++) texts[i] = "×" + i;
            return texts;
        }

        private static string AttackLabel(in TouchPlayerState s)
        {
            if (s.role == PlayerRole.Hunter)
                return s.hunterEquipment switch { HunterEquipment.OilGun => "OIL GUN", HunterEquipment.Throwable => "THROW", _ => "AXE" };
            if (s.role == PlayerRole.Survivor)
            {
                // Diddy's traitor trips, locks and jams instead of swinging (NetworkPlayerCharacter.Deal).
                if (s.traitor) return "DIRTY WORK";
                return s.survivorWeapon switch
                {
                    SurvivorWeapon.FreezeRay => "FREEZE", SurvivorWeapon.TimeGun => "TIME",
                    _ => s.holdingSpatula ? "SPATULA" : s.hasMeleeWeapon ? "BAT" : "ATTACK"
                };
            }
            return "ATTACK";
        }

        // A guest with the bat slot selected and nothing to swing has no attack (PerformPrimaryAttackServer ignores it).
        private static bool AttackUsable(in TouchPlayerState s) =>
            s.role != PlayerRole.Survivor || s.traitor || s.survivorWeapon != SurvivorWeapon.Bat || s.hasMeleeWeapon;

        private static string DefaultLabel(TouchButton button) => button switch
        {
            TouchButton.Jump => "JUMP",
            TouchButton.Crouch => "CROUCH",
            TouchButton.Spectate => "NEXT",
            TouchButton.Pause => "PAUSE",
            TouchButton.Talk => "TALK",
            TouchButton.Emote => "EMOTE",
            TouchButton.LockOn => "LOCK",
            TouchButton.OilGun => "OIL GUN",
            _ => button.ToString().ToUpperInvariant()
        };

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
