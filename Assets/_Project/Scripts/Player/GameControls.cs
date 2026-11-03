using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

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
        /// <summary>A controller was plugged in or paired on a touch screen: it takes the game at once (TouchControlsHud).</summary>
        public static void TakeController() { if (TouchControls.Enabled) UsingController = true; }

        // The pad prompts and pickup follow: the current one, or until a new controller sends anything (Unity only makes a
        // pad current once it does) the first one connected, so a pad that was just plugged in counts straight away.
        private static Gamepad CurrentPad => Gamepad.current ?? (Gamepad.all.Count > 0 ? Gamepad.all[0] : null);

        private static SprintLatch _sprintLatch;
        private static int _sprintFrame = -1;
        private static bool _sprinting;

        /// <summary>Ends a toggled sprint (a menu opened, the player died, the round ended).</summary>
        public static void ResetSprintToggle() { _sprintLatch = default; _sprinting = false; }

        public static void UpdateDevice()
        {
            var pad = CurrentPad;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (Pressed(pad?.buttonEast)) _padEastAt = Time.unscaledTime;
            Vector2 left = pad != null ? pad.leftStick.ReadValue() : Vector2.zero, right = pad != null ? pad.rightStick.ReadValue() : Vector2.zero;
            // A new controller's sticks rest where they are (ControllerRules.StickMovedFrom).
            if (pad != _restPad)
            {
                // On a phone or tablet, plugging in or pairing a controller hands it the game straight away: the on-screen
                // buttons go and the match HUD becomes the PC one (PhoneHudLayout.MatchHud). A touch takes it back.
                if (ControllerRules.TakeOverOnConnect(TouchControls.Enabled, _restPad != null, pad != null)) UsingController = true;
                _restPad = pad; _leftRest = left; _rightRest = right;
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
        /// <summary>The full-screen map (PlayerMenuUI's MAP page). Every pad button is taken, so pads and touch open it from the pause menu.</summary>
        public static bool MapPressed => Pressed(Keyboard.current?.mKey);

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
                input.attack = TriggerPressed(pad, true);
                input.oilGun = TriggerPressed(pad, false);
                input.oilBottle = Pressed(pad.rightShoulder);
                input.oilBottleHeld = Held(pad.rightShoulder);
                input.reveal = Pressed(pad.leftShoulder);
                input.cloak = Pressed(pad.dpad.up);
                input.heal = Pressed(pad.dpad.down);
                input.shout = Pressed(pad.dpad.down);
                input.gadget = Pressed(pad.rightShoulder);
                input.spray = Pressed(pad.dpad.left);
                input.rush = Pressed(pad.dpad.right);
                input.ping = Pressed(pad.dpad.right);
                input.sprintPressed = Pressed(pad.leftStickButton);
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
            // Toggle sprint latches the keyboard's and pad's button; the touch stick's rim sprint (added next) stays as it is.
            // Once a frame: a second read in the same frame must not see the same press and toggle it back off. A held
            // sprint (toggle off) is just the button, so it's read fresh every time rather than reusing an earlier read.
            bool toggleSprint = GameplayAssistPreferences.ToggleSprint;
            if (!toggleSprint || _sprintFrame != Time.frameCount)
            {
                _sprintFrame = Time.frameCount;
                _sprinting = SprintToggleRules.Step(ref _sprintLatch, toggleSprint, input.sprintPressed,
                    input.sprint, input.move, deltaTime);
            }
            input.sprint = _sprinting;
            TouchControls.Apply(ref input, settings);
            input.move = Vector2.ClampMagnitude(input.move, 1);
            return input;
        }
    }
}
