using ProjectHollywood.Config;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace ProjectHollywood.Player
{
    public struct GameplayInput
    {
        public Vector2 move, look;
        public bool sprint, jump, crouch, interact, attack, oilGun, oilBottle, spray, rush, heal, reveal, cloak, flashlight, spectate, shout, gadget;
        // Animation mechanics: emote wheel (held), dodge (Left Alt; the left-stick click only counts for guests, whose
        // stick click is not a sprint), and drinking a soda (the guest's spray buttons, R / D-pad left).
        public bool emote, dodge, dodgeStick, drink;
        // Diddy's one-shot boost (H / Y) and a guest's decoy burner (X / D-pad up, which only Diddy uses otherwise).
        public bool boost, decoy;
    }

    /// <summary>One mapping for gameplay and its prompts. Works without a keyboard or mouse attached, and adds the on-screen controls on touch screens.</summary>
    public static class GameControls
    {
        public static bool UsingController { get; private set; }
        public static bool PlayStation => Gamepad.current != null &&
            (Gamepad.current.layout.Contains("DualShock") || Gamepad.current.layout.Contains("DualSense"));
        public static string South => PlayStation ? "Cross" : "A";
        public static string East => PlayStation ? "Circle" : "B";
        public static string West => PlayStation ? "Square" : "X";
        public static string LB => PlayStation ? "L1" : "LB";
        public static string RB => PlayStation ? "R1" : "RB";
        public static string LT => PlayStation ? "L2" : "LT";
        public static string RT => PlayStation ? "R2" : "RT";
        public static string PauseLabel => PlayStation ? "Options" : "Menu";
        // On touch screens the prompts name the on-screen button (TouchControlsHud) instead of a key.
        public static string InteractLabel => UsingController ? West : TouchControls.Active ? "USE" : "F";
        public static string AttackLabel => UsingController ? RT : TouchControls.Active ? "ATTACK" : "Click";
        public static string OilLabel => UsingController ? RB : "B";
        public static string DecoyLabel => UsingController ? "D-pad up" : TouchControls.Active ? "DECOY" : "X";
        public static string BoostLabel => UsingController ? (PlayStation ? "Triangle" : "Y") : TouchControls.Active ? "PINK" : "H";
        public static string CloakLabel => UsingController ? "D-pad up" : TouchControls.Active ? "CLOAK" : "I";
        public static string SpectateLabel => UsingController ? (PlayStation ? "Share" : "View") : TouchControls.Active ? "NEXT" : "Tab";
        /// <summary>A prompt's control name: the pad's, the on-screen button's on touch screens, or the key.</summary>
        public static string Hint(string pad, string touch, string keys) => UsingController ? pad : TouchControls.Active ? touch : keys;
        public static bool Pressed(ButtonControl button) => button != null && button.wasPressedThisFrame;
        public static bool Held(ButtonControl button) => button != null && button.isPressed;

        public static void ResetDevice() { UsingController = false; }

        public static void UpdateDevice()
        {
            var pad = Gamepad.current;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool padUsed = pad != null && (pad.leftStick.ReadValue().sqrMagnitude > .04f || pad.rightStick.ReadValue().sqrMagnitude > .04f
                || pad.dpad.ReadValue() != Vector2.zero || Pressed(pad.buttonSouth) || Pressed(pad.buttonEast)
                || Pressed(pad.buttonWest) || Pressed(pad.buttonNorth) || Pressed(pad.startButton) || Pressed(pad.selectButton)
                || Pressed(pad.leftShoulder) || Pressed(pad.rightShoulder) || Pressed(pad.leftTrigger) || Pressed(pad.rightTrigger)
                || Pressed(pad.leftStickButton) || Pressed(pad.rightStickButton));
            if (padUsed) UsingController = true;
            else if (pad == null || (kb != null && kb.anyKey.wasPressedThisFrame) || (mouse != null &&
                (mouse.delta.ReadValue().sqrMagnitude > 2 || Pressed(mouse.leftButton) || Pressed(mouse.rightButton) || mouse.scroll.ReadValue() != Vector2.zero))
                || (TouchControls.Enabled && Pressed(Touchscreen.current?.primaryTouch.press)))
                UsingController = false;
        }

        public static bool PausePressed => Pressed(Keyboard.current?.escapeKey) || Pressed(Gamepad.current?.startButton) || TouchControls.Consume(TouchButton.Pause);
        public static bool BackPressed => Pressed(Keyboard.current?.escapeKey) || Pressed(Gamepad.current?.buttonEast);

        public static Vector2 Deadzone(Vector2 raw, float deadzone, bool precision = false)
        {
            if (float.IsNaN(raw.x) || float.IsNaN(raw.y) || float.IsInfinity(raw.x) || float.IsInfinity(raw.y)) return Vector2.zero;
            float magnitude = raw.magnitude;
            if (magnitude <= deadzone) return Vector2.zero;
            float scaled = Mathf.Clamp01((magnitude - deadzone) / (1f - deadzone));
            if (precision) scaled = Mathf.Pow(scaled, 1.5f);
            return raw / magnitude * scaled;
        }

        public static GameplayInput Read(PlayerSettingsData settings, float deltaTime, bool mouseLook)
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            var pad = Gamepad.current;
            var input = new GameplayInput();
            if (pad != null)
            {
                input.move = Deadzone(pad.leftStick.ReadUnprocessedValue(), settings.stickDeadzone);
                Vector2 stick = Deadzone(pad.rightStick.ReadUnprocessedValue(), settings.stickDeadzone, true);
                input.look = stick * settings.lookSensitivity * deltaTime;
                input.look.y *= settings.invertLookY ? -1 : 1;
                input.sprint = Held(pad.leftStickButton);
                input.jump = Pressed(pad.buttonSouth);
                input.crouch = Pressed(pad.buttonEast);
                input.interact = Pressed(pad.buttonWest);
                input.attack = Pressed(pad.rightTrigger);
                input.oilGun = Pressed(pad.leftTrigger);
                input.oilBottle = Pressed(pad.rightShoulder);
                input.reveal = Pressed(pad.leftShoulder);
                input.cloak = Pressed(pad.dpad.up);
                input.heal = Pressed(pad.dpad.down);
                input.shout = Pressed(pad.dpad.down);
                input.gadget = Pressed(pad.rightShoulder);
                input.spray = Pressed(pad.dpad.left);
                input.rush = Pressed(pad.dpad.right);
                input.flashlight = Pressed(pad.rightStickButton);
                input.spectate = Pressed(pad.selectButton);
                input.emote = Held(pad.selectButton);
                input.dodgeStick = Pressed(pad.leftStickButton);
                input.drink = Pressed(pad.dpad.left);
                input.decoy = Pressed(pad.dpad.up);
            }
            if (kb != null)
            {
                input.move.x += (Held(kb.dKey) || Held(kb.rightArrowKey) ? 1 : 0) - (Held(kb.aKey) || Held(kb.leftArrowKey) ? 1 : 0);
                input.move.y += (Held(kb.wKey) || Held(kb.upArrowKey) ? 1 : 0) - (Held(kb.sKey) || Held(kb.downArrowKey) ? 1 : 0);
                input.look.x += ((Held(kb.eKey) ? 1 : 0) - (Held(kb.qKey) ? 1 : 0)) * 110f * deltaTime;
                input.sprint |= Held(kb.leftShiftKey);
                input.jump |= Pressed(kb.spaceKey);
                input.crouch |= Pressed(kb.cKey) || Pressed(kb.leftCtrlKey);
                input.interact |= Pressed(kb.fKey);
                input.attack |= Pressed(kb.vKey);
                input.oilGun |= Pressed(kb.gKey);
                input.oilBottle |= Pressed(kb.bKey);
                input.spray |= Pressed(kb.rKey);
                input.rush |= Pressed(kb.tKey);
                input.heal |= Pressed(kb.hKey);
                input.reveal |= Pressed(kb.enterKey) || Pressed(kb.numpadEnterKey);
                input.cloak |= Pressed(kb.iKey);
                input.shout |= Pressed(kb.zKey);
                input.gadget |= Pressed(kb.zKey);
                input.flashlight |= Pressed(kb.lKey);
                input.spectate |= Pressed(kb.tabKey);
                input.emote |= Held(kb.jKey);
                input.dodge |= Pressed(kb.leftAltKey);
                input.drink |= Pressed(kb.rKey);
                input.boost |= Pressed(kb.hKey);
                input.decoy |= Pressed(kb.xKey);
            }
            if (mouse != null)
            {
                if (mouseLook)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    input.look += new Vector2(delta.x * .16f, delta.y * .14f);
                }
                input.oilGun |= Pressed(mouse.middleButton);
            }
            TouchControls.Apply(ref input, settings);
            input.move = Vector2.ClampMagnitude(input.move, 1);
            return input;
        }
    }
}
