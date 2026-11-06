using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace ProjectHollywood.Player
{
    /// <summary>One mapping for gameplay and its prompts. Works without a keyboard or mouse attached, and adds the on-screen controls on touch screens.</summary>
    public static class GameControls
    {
        public static bool UsingController { get; private set; }
        /// <summary>The current pad has PlayStation buttons (ControllerRules.IsPlayStation), worked out once per pad.</summary>
        public static bool PlayStation
        {
            get
            {
                var pad = CurrentPad;
                if (pad == null) return false;
                if (pad != _labelPad)
                {
                    var d = pad.description;
                    _labelPad = pad;
                    // A generic pad's stand-in (GenericPadBridge) has no description, only its source's name.
                    _labelPadIsPlayStation = ControllerRules.IsPlayStation(pad.layout, string.IsNullOrEmpty(d.product) ? pad.name : d.product,
                        d.manufacturer, d.capabilities);
                }
                return _labelPadIsPlayStation;
            }
        }
        private static Gamepad _labelPad;
        private static bool _labelPadIsPlayStation;
        public static string South => PlayStation ? "Cross" : "A";
        public static string East => PlayStation ? "Circle" : "B";
        public static string West => PlayStation ? "Square" : "X";
        public static string North => PlayStation ? "Triangle" : "Y";
        public static string LB => PlayStation ? "L1" : "LB";
        public static string RB => PlayStation ? "R1" : "RB";
        public static string LT => PlayStation ? "L2" : "LT";
        public static string RT => PlayStation ? "R2" : "RT";
        public static string PauseLabel => PlayStation ? "Options" : "Menu";
        /// <summary>A control's name for prompts, on the pad in use (PadLayout has them all).</summary>
        public static string PadName(PadBinding binding) => PadLayout.Name(binding, PlayStation);
        public static string PadHold(PadBinding binding) => PadLayout.Hold(binding, PlayStation);
        public static string PadTicket(PadBinding binding) => PadLayout.Ticket(binding, PlayStation);
        // On touch screens the prompts name the on-screen button (TouchControlsHud) instead of a key.
        public static string InteractLabel => UsingController ? PadName(PadLayout.Use) : TouchControls.Active ? "USE" : "F";
        /// <summary>The swing: Square / X (the user's call, 2026-11-04: the trigger felt wrong for the axe).</summary>
        public static string AttackLabel => UsingController ? PadName(PadLayout.Swing) : TouchControls.Active ? "ATTACK" : "Click";
        /// <summary>Fire what's in hand: the right trigger, on a pad. Elsewhere the attack button does both.</summary>
        public static string FireLabel => UsingController ? PadName(PadLayout.Fire) : AttackLabel;
        /// <summary>What opens the weapon wheel on a pad, for the things that only live on it.</summary>
        public static string WheelLabel => PadHold(PadLayout.Wheel);
        /// <summary>The traitor's baby oil: on a pad it's the wheel's oil slot, the bumper being their dodge.</summary>
        public static string OilLabel => UsingController ? WheelLabel : "B";
        public static string LockOnLabel => PadHold(PadLayout.Focus);
        public static string XRayLabel => Hint(PadName(PadLayout.Vision), "X-RAY", "Enter");
        public static string DecoyLabel => UsingController ? PadName(PadLayout.Left) : TouchControls.Active ? "DECOY" : "X";
        public static string BoostLabel => UsingController ? WheelLabel : TouchControls.Active ? "PINK" : "H";
        public static string CloakLabel => UsingController ? WheelLabel : TouchControls.Active ? "CLOAK" : "I";
        public static string DrinkLabel => Hint(WheelLabel, "SODA", "R");
        public static string SpectateLabel => UsingController ? PadName(PadLayout.MapEmote) : TouchControls.Active ? "NEXT" : "Tab";
        /// <summary>A prompt's control name: the pad's, the on-screen button's on touch screens, or the key.</summary>
        public static string Hint(string pad, string touch, string keys) => UsingController ? pad : TouchControls.Active ? touch : keys;
        public static bool Pressed(ButtonControl button) => button != null && button.wasPressedThisFrame;
        public static bool Held(ButtonControl button) => button != null && button.isPressed;

        public static void ResetDevice()
        {
            UsingController = false;
            _restPad = null; _leftRest = _rightRest = Vector2.zero;
        }
        /// <summary>A controller was plugged in or paired on a touch screen: it takes the game at once (TouchControlsHud).</summary>
        public static void TakeController() { if (TouchControls.Enabled) UsingController = true; }

        // The pad prompts and pickup follow: the current one, or until a new controller sends anything (Unity only makes a
        // pad current once it does) the first one connected, so a pad that was just plugged in counts straight away.
        private static Gamepad CurrentPad => Gamepad.current ?? (Gamepad.all.Count > 0 ? Gamepad.all[0] : null);

        private static SprintLatch _sprintLatch, _controllerSprintLatch;
        private static uint _sprintUpdate = uint.MaxValue, _controllerSprintUpdate = uint.MaxValue;
        private static bool _sprinting, _controllerSprinting;

        /// <summary>Ends a toggled sprint (a menu opened, the player died, the round ended).</summary>
        public static void ResetSprintToggle()
        {
            _sprintLatch = _controllerSprintLatch = default;
            _sprinting = _controllerSprinting = false;
            _sprintUpdate = _controllerSprintUpdate = uint.MaxValue;
        }

        public static void UpdateDevice()
        {
            var pad = CurrentPad;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (Pressed(pad?.buttonEast)) _padEastAt = Time.unscaledTime;
            if (Pressed(pad?.selectButton)) _padMapDownAt = Time.unscaledTime;
            Vector2 left = pad != null ? pad.leftStick.ReadValue() : Vector2.zero, right = pad != null ? pad.rightStick.ReadValue() : Vector2.zero;
            // A new controller's sticks rest where they are (ControllerRules.StickMovedFrom).
            if (pad != _restPad)
            {
                // On a phone or tablet, plugging in or pairing a controller hands it the game straight away: the on-screen
                // buttons go and the match HUD becomes the PC one (PhoneHudLayout.MatchHud). A touch takes it back.
                bool adopting = ControllerRules.TakeOverOnConnect(TouchControls.Enabled, _restPad != null && _restPad.added, pad != null);
                if (adopting) UsingController = true;
                _restPad = pad;
                // A phone's newly connected pad may already be held forward. That is deliberate input, not its centre;
                // it must keep priority over mouse events from a PlayStation touchpad until the stick is released.
                _leftRest = adopting ? Vector2.zero : left;
                _rightRest = adopting ? Vector2.zero : right;
            }
            bool padUsed = pad != null && (ControllerRules.StickMovedFrom(left, _leftRest) || ControllerRules.StickMovedFrom(right, _rightRest)
                || pad.dpad.ReadValue() != Vector2.zero || Pressed(pad.buttonSouth) || Pressed(pad.buttonEast)
                || Pressed(pad.buttonWest) || Pressed(pad.buttonNorth) || Pressed(pad.startButton) || Pressed(pad.selectButton)
                || Pressed(pad.leftShoulder) || Pressed(pad.rightShoulder) || TriggerPressed(pad, false) || TriggerPressed(pad, true)
                || Pressed(pad.leftStickButton) || Pressed(pad.rightStickButton));
            // A controller's B echoed as Escape (SystemBackPressed) isn't the keyboard being picked up.
            bool keyboardUsed = kb != null && kb.anyKey.wasPressedThisFrame && (SystemBackPressed || !Pressed(kb.escapeKey));
            if (padUsed) UsingController = true;
            else if (pad == null || keyboardUsed || (mouse != null &&
                (mouse.delta.ReadValue().sqrMagnitude > 2 || Pressed(mouse.leftButton) || Pressed(mouse.rightButton) || mouse.scroll.ReadValue() != Vector2.zero))
                || (TouchControls.Enabled && Pressed(Touchscreen.current?.primaryTouch.press)))
            {
                UsingController = false;
                _leftRest = left; _rightRest = right;
            }
        }

        // Where the sticks rested when the player last used something else.
        private static Gamepad _restPad;
        private static Vector2 _leftRest, _rightRest;

        public static bool PausePressed => SystemBackPressed || Pressed(Gamepad.current?.startButton) || TouchControls.Consume(TouchButton.Pause);
        public static bool BackPressed => SystemBackPressed || Pressed(Gamepad.current?.buttonEast);
        /// <summary>
        /// The full-screen map (PlayerMenuUI's MAP page): M, or a tap of a pad's map button (a longer press is the emotes, and once
        /// you're out it's the next camera). Touch opens it from the pause menu.
        /// </summary>
        public static bool MapPressed => Pressed(Keyboard.current?.mKey) || PadMapTapped;

        private static bool PadMapTapped
        {
            get
            {
                var pad = Gamepad.current;
                if (pad == null || !pad.selectButton.wasReleasedThisFrame || Time.unscaledTime - _padMapDownAt >= PadLayout.MapTapSeconds) return false;
                var local = NetworkPlayerCharacter.LocalPlayer;
                return local == null || (local.IsSpawned && local.IsAlive.Value);
            }
        }

        private static float _padMapDownAt = float.NegativeInfinity;

        /// <summary>The map button has been down long enough to be the emotes rather than a tap.</summary>
        private static bool PadEmoteHeld(Gamepad pad) => pad.selectButton.isPressed && Time.unscaledTime - _padMapDownAt >= PadLayout.MapTapSeconds;

        /// <summary>The control behind a binding (the triggers go through TriggerPressed / TriggerHeld, the rest are plain buttons).</summary>
        public static ButtonControl PadButton(Gamepad pad, PadBinding binding)
        {
            if (pad == null) return null;
            switch (binding.control)
            {
                case PadControl.L1: return pad.leftShoulder;
                case PadControl.R1: return pad.rightShoulder;
                case PadControl.North: return pad.buttonNorth;
                case PadControl.East: return pad.buttonEast;
                case PadControl.West: return pad.buttonWest;
                case PadControl.South: return pad.buttonSouth;
                case PadControl.LeftStick: return pad.leftStickButton;
                case PadControl.RightStick: return pad.rightStickButton;
                case PadControl.Share: return pad.selectButton;
                case PadControl.Options: return pad.startButton;
                case PadControl.DPad:
                    switch (binding.dir)
                    {
                        case PadDir.Up: return pad.dpad.up;
                        case PadDir.Down: return pad.dpad.down;
                        case PadDir.Left: return pad.dpad.left;
                        case PadDir.Right: return pad.dpad.right;
                    }
                    return null;
                default: return null;
            }
        }

        public static bool PadPressed(Gamepad pad, PadBinding binding) =>
            binding.control == PadControl.R2 ? TriggerPressed(pad, true) : binding.control == PadControl.L2 ? TriggerPressed(pad, false) : Pressed(PadButton(pad, binding));

        public static bool PadHeld(Gamepad pad, PadBinding binding) =>
            binding.control == PadControl.R2 ? TriggerHeld(pad, true) : binding.control == PadControl.L2 ? TriggerHeld(pad, false) : Held(PadButton(pad, binding));

        // ------------------------------------------------------------------ controllers on Android

        private static float _padEastAt = float.NegativeInfinity;

        /// <summary>
        /// Escape as the system Back: the keyboard's Esc, or Android's Back. On phones an Escape right after a controller's B
        /// is that controller's echo (ControllerRules.PadBackWindow), so B never also pauses, backs out twice or leaves the app.
        /// </summary>
        public static bool SystemBackPressed => ControllerRules.IsSystemBack(Pressed(Keyboard.current?.escapeKey), TouchControls.Enabled,
            Pressed(Gamepad.current?.buttonEast), Time.unscaledTime - _padEastAt);

        // Android controllers report LT / RT on the brake and gas axes, the trigger axes or L2 / R2 buttons. The last two are
        // added to Unity's layouts at startup (ControllerRules.AndroidTriggerOverride); all three count as one trigger, with
        // one press per pull even on a controller that reports two of them.
        private static Gamepad _triggerPad;
        private static ButtonControl _leftAxis, _rightAxis, _leftButton, _rightButton;
        private static int _triggerFrame = -1;
        private static bool _leftHeld, _rightHeld, _leftPressed, _rightPressed;

        public static bool TriggerPressed(Gamepad pad, bool right)
        {
            if (!SampleTriggers(pad)) return Pressed(right ? pad?.rightTrigger : pad?.leftTrigger);
            return right ? _rightPressed : _leftPressed;
        }

        public static bool TriggerHeld(Gamepad pad, bool right)
        {
            if (!SampleTriggers(pad)) return Held(right ? pad?.rightTrigger : pad?.leftTrigger);
            return right ? _rightHeld : _leftHeld;
        }

        // False for a pad with only Unity's own trigger controls (desktop, or the override didn't take): plain reads then.
        private static bool SampleTriggers(Gamepad pad)
        {
            if (pad == null) return false;
            if (pad != _triggerPad)
            {
                _triggerPad = pad; _triggerFrame = -1; _leftHeld = _rightHeld = false;
                _leftAxis = pad.TryGetChildControl<ButtonControl>(ControllerRules.LeftTriggerAxis);
                _rightAxis = pad.TryGetChildControl<ButtonControl>(ControllerRules.RightTriggerAxis);
                _leftButton = pad.TryGetChildControl<ButtonControl>(ControllerRules.LeftTriggerButton);
                _rightButton = pad.TryGetChildControl<ButtonControl>(ControllerRules.RightTriggerButton);
            }
            if (_leftAxis == null && _rightAxis == null && _leftButton == null && _rightButton == null) return false;
            if (_triggerFrame == Time.frameCount) return true;
            _triggerFrame = Time.frameCount;
            bool left = Held(pad.leftTrigger) || Held(_leftAxis) || Held(_leftButton);
            bool right = Held(pad.rightTrigger) || Held(_rightAxis) || Held(_rightButton);
            _leftPressed = left && !_leftHeld; _rightPressed = right && !_rightHeld;
            _leftHeld = left; _rightHeld = right;
            return true;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void AddAndroidTriggerReadings()
        {
            try
            {
                InputSystem.RegisterLayoutOverride(ControllerRules.AndroidTriggerOverride(
                    UnityEngine.InputSystem.Android.LowLevel.AndroidGameControllerState.MaxButtons,
                    (int)UnityEngine.InputSystem.Android.LowLevel.AndroidAxis.Ltrigger, (int)UnityEngine.InputSystem.Android.LowLevel.AndroidAxis.Rtrigger,
                    (int)UnityEngine.InputSystem.Android.LowLevel.AndroidKeyCode.ButtonL2, (int)UnityEngine.InputSystem.Android.LowLevel.AndroidKeyCode.ButtonR2));
            }
            catch (System.Exception ex) { Debug.LogWarning("[Controls] Android trigger fallbacks unavailable: " + ex.Message); }
        }
#endif

        public static Vector2 Deadzone(Vector2 raw, float deadzone, bool precision = false)
            => ControllerRules.Stick(raw, deadzone, precision: precision);

        public static GameplayInput Read(PlayerSettingsData settings, float deltaTime, bool mouseLook)
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            var pad = Gamepad.current;
            var input = new GameplayInput();
            if (pad != null)
            {
                input.move = ControllerRules.MoveStick(pad.leftStick.ReadUnprocessedValue(), settings.stickDeadzone);
                Vector2 stick = Deadzone(pad.rightStick.ReadUnprocessedValue(), settings.stickDeadzone, true);
                input.look = stick * settings.lookSensitivity * deltaTime;
                input.look.y *= settings.invertLookY ? -1 : 1;
                input.sprint = PadHeld(pad, PadLayout.Sprint);
                input.sprintPressed = PadPressed(pad, PadLayout.Sprint);
                input.jump = PadPressed(pad, PadLayout.Jump);
                input.crouch = PadPressed(pad, PadLayout.Crouch);
                input.interact = PadPressed(pad, PadLayout.Use);
                input.padSwing = PadPressed(pad, PadLayout.Swing);
                input.padFire = PadPressed(pad, PadLayout.Fire);
                input.padFocus = PadHeld(pad, PadLayout.Focus);
                input.padItem = PadPressed(pad, PadLayout.Item);
                input.padItemHeld = PadHeld(pad, PadLayout.Item);
                input.flashlight = PadPressed(pad, PadLayout.Light);
                input.reveal = PadPressed(pad, PadLayout.Vision);
                bool down = PadPressed(pad, PadLayout.Down), left = PadPressed(pad, PadLayout.Left), right = PadPressed(pad, PadLayout.Right);
                input.heal = input.shout = down;
                input.spray = input.decoy = left;
                input.rush = input.ping = right;
                input.spectate = PadPressed(pad, PadLayout.MapEmote);
                input.emote = PadEmoteHeld(pad);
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
                input.oilBottleHeld |= Held(kb.bKey);
                input.spray |= Pressed(kb.rKey);
                input.rush |= Pressed(kb.tKey);
                input.ping |= Pressed(kb.tKey);
                input.sprintPressed |= Pressed(kb.leftShiftKey);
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
                    input.look += new Vector2(delta.x * .16f, delta.y * (settings.invertMouseY ? -.14f : .14f)) * settings.mouseSensitivity;
                }
                input.oilGun |= Pressed(mouse.middleButton);
                // A mouse's thumb buttons dodge too: easier mid-fight than reaching for Alt.
                input.dodge |= Pressed(mouse.backButton) || Pressed(mouse.forwardButton);
            }
            // Keyboard and L3 have independent modes and latches. Prompt-device changes (including a PS touchpad's mouse
            // events) must never turn a clicked controller sprint into keyboard hold mode and cancel it.
            // ButtonControl's press flags use InputState.updateCount, so consume a press once per input update as well.
            uint update = InputState.updateCount;
            bool keyboardToggle = GameplayAssistPreferences.ToggleSprint;
            if (!keyboardToggle || _sprintUpdate != update)
            {
                _sprintUpdate = update;
                _sprinting = SprintToggleRules.Step(ref _sprintLatch, keyboardToggle, Pressed(kb?.leftShiftKey),
                    Held(kb?.leftShiftKey), input.move, deltaTime);
            }
            bool controllerToggle = GameplayAssistPreferences.ToggleControllerSprint;
            if (pad == null) { _controllerSprintLatch = default; _controllerSprinting = false; _controllerSprintUpdate = uint.MaxValue; }
            else if (!controllerToggle || _controllerSprintUpdate != update)
            {
                _controllerSprintUpdate = update;
                _controllerSprinting = SprintToggleRules.Step(ref _controllerSprintLatch, controllerToggle, PadPressed(pad, PadLayout.Sprint),
                    PadHeld(pad, PadLayout.Sprint), input.move, deltaTime);
            }
            input.sprint = _sprinting || _controllerSprinting;
            TouchControls.Apply(ref input, settings);
            input.move = Vector2.ClampMagnitude(input.move, 1);
            return input;
        }
    }
}
