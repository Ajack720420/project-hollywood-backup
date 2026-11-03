using ProjectHollywood.Config;
using UnityEngine;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// What the on-screen controls are doing. TouchControlsHud writes it from pointer events; GameControls, YNArsenalControls
    /// and push-to-talk read it next to the keyboard, mouse and pad. Only touch platforms have it, so desktop input is unchanged.
    /// </summary>
    public static class TouchControls
    {
        private static readonly int ButtonCount = System.Enum.GetValues(typeof(TouchButton)).Length;
        private static readonly int[] PressedAt = NoPresses();
        private static readonly bool[] HeldDown = new bool[ButtonCount];
        private static Vector2 _stickOffset, _lookPixels, _wheelPixels;
        private static float _stickRadius;
        private static bool _stickHeld, _stickSprinting;
        private static TouchPointerCapture _lookPointer;
        private static int _lookAt = -1;
        // Pointer owners must release too; resetting only the input arrays leaves a stale finger in the UI.
        public static event System.Action Cancelled;

        /// <summary>Phones and tablets, and the editor's Device Simulator.</summary>
        public static bool Enabled => Application.isMobilePlatform || EditorForce;
        /// <summary>Editor only: review captures switch the touch controls on (TouchOilCaptures). Always false in a build.</summary>
#if UNITY_EDITOR
        public static bool EditorForce;
#else
        public const bool EditorForce = false;
#endif
        /// <summary>Shown and read: a touch platform where the player isn't on a gamepad right now.</summary>
        public static bool Active => Enabled && !GameControls.UsingController;
        private const string ButtonSizeKey = "ProjectHollywood.Touch.ButtonSize";
        private static int _buttonSize = -1;

        /// <summary>The Touch buttons setting (0 small, 1 medium, 2 large), saved; read once, as the overlay asks every frame.</summary>
        public static int ButtonSize
        {
            get
            {
                if (_buttonSize < 0) _buttonSize = Mathf.Clamp(PlayerPrefs.GetInt(ButtonSizeKey, TouchControlRules.DefaultButtonSize), 0, 2);
                return _buttonSize;
            }
            set
            {
                _buttonSize = Mathf.Clamp(value, 0, 2);
                PlayerPrefs.SetInt(ButtonSizeKey, _buttonSize);
                PlayerPrefs.Save();
            }
        }

        public static float ButtonScale => TouchControlRules.ButtonScale(ButtonSize);
        public static bool StickSprinting => Active && _stickHeld && _stickSprinting;

        private const string HintMatchesKey = "ProjectHollywood.Touch.HintMatches";
        private const int HintMatches = 3;

        /// <summary>True for a phone player's first few matches (counting this one): the overlay shows what each side does.</summary>
        public static bool TakeFirstMatchHint()
        {
            int seen = PlayerPrefs.GetInt(HintMatchesKey, 0);
            if (seen >= HintMatches) return false;
            PlayerPrefs.SetInt(HintMatchesKey, seen + 1);
            PlayerPrefs.Save();
            return true;
        }

        private static bool _talkOn;

        /// <summary>The on-screen TALK button, for push-to-talk voice: a tap turns the mic on, another turns it off.</summary>
        public static bool TalkHeld => _talkOn && Active;

        public static void Press(TouchButton button)
        {
            PressedAt[(int)button] = Time.frameCount;
            if (button == TouchButton.Talk) _talkOn = !_talkOn;
        }

        /// <summary>A button held rather than pressed (TALK, EMOTE).</summary>
        public static void SetHeld(TouchButton button, bool down) => HeldDown[(int)button] = down;
        public static bool IsHeld(TouchButton button) => (HeldDown[(int)button] || (button == TouchButton.Emote && _emoteLatched)) && Active;

        private static bool _emoteLatched, _wheelTapPending;
        private static Vector2 _wheelTap;

        /// <summary>A quick tap on EMOTE leaves the wheel open for a tap on a slot, rather than needing the finger held down.</summary>
        public static bool EmoteLatched => _emoteLatched && Active;
        public static void LatchEmote(bool on) { _emoteLatched = on; _wheelTapPending = false; }

        /// <summary>A tap while the wheel is latched open, as pixels from the screen centre (y up).</summary>
        public static void TapWheel(Vector2 fromCentre) { _wheelTap = fromCentre; _wheelTapPending = true; }

        public static bool ConsumeWheelTap(out Vector2 fromCentre)
        {
            fromCentre = _wheelTap;
            bool pending = _wheelTapPending && Active;
            _wheelTapPending = false;
            return pending;
        }

        /// <summary>The finger sliding on the held EMOTE button, in pixels; it steers the emote wheel.</summary>
        public static void AddWheelDrag(Vector2 pixels) => _wheelPixels += pixels;

        /// <summary>How far the emote wheel's cursor moves for the slides since last asked (the wheel reads it each frame).</summary>
        public static Vector2 ConsumeWheelDrag()
        {
            var cursor = Active ? TouchControlRules.WheelDelta(_wheelPixels, Screen.height) : Vector2.zero;
            _wheelPixels = Vector2.zero;
            return cursor;
        }

        /// <summary>True once for a fresh press (see TouchControlRules.IsFresh), then it is used up.</summary>
        public static bool Consume(TouchButton button)
        {
            int at = PressedAt[(int)button];
            PressedAt[(int)button] = -1;
            return Active && TouchControlRules.IsFresh(at, Time.frameCount);
        }

        /// <summary>The move stick, as the finger's offset in pixels from where it landed and the stick radius in pixels.</summary>
        public static void SetStick(Vector2 offset, float radius)
        {
            _stickOffset = offset;
            _stickRadius = radius;
            _stickHeld = true;
            _stickSprinting = TouchControlRules.Sprinting(offset, radius, _stickSprinting);
        }

        public static void ReleaseStick()
        {
            _stickHeld = false;
            _stickSprinting = false;
            _stickOffset = Vector2.zero;
        }

        // Look zones and action-button drags share one owner, so two fingers never add their camera turns together.
        public static bool BeginLook(int pointer) => Active && _lookPointer.TryCapture(pointer);
        public static void DragLook(int pointer, Vector2 pixels)
        {
            if (Active && _lookPointer.Owns(pointer)) AddLook(pixels);
        }
        public static void EndLook(int pointer) => _lookPointer.Release(pointer);

        /// <summary>A look drag in pixels. Drags nothing read (a menu was open) are dropped rather than turning the camera later.</summary>
        public static void AddLook(Vector2 pixels)
        {
            if (!TouchControlRules.IsFresh(_lookAt, Time.frameCount)) _lookPixels = Vector2.zero;
            _lookPixels += pixels;
            _lookAt = Time.frameCount;
        }

        /// <summary>Lets everything go: the overlay hid, or play mode started again with statics kept.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset()
        {
            Cancelled?.Invoke();
            for (int i = 0; i < PressedAt.Length; i++) PressedAt[i] = -1;
            for (int i = 0; i < HeldDown.Length; i++) HeldDown[i] = false;
            ReleaseStick();
            _lookPointer.Cancel();
            _lookPixels = _wheelPixels = Vector2.zero;
            _emoteLatched = _wheelTapPending = _talkOn = false;
            _lookAt = -1;
        }

        /// <summary>Adds the on-screen controls to this frame's gameplay input (GameControls.Read).</summary>
        public static void Apply(ref GameplayInput input, PlayerSettingsData settings)
        {
            if (!Active) return;
            if (_stickHeld)
            {
                input.move += TouchControlRules.Stick(_stickOffset, _stickRadius);
                input.sprint |= _stickSprinting;
            }
            if (TouchControlRules.IsFresh(_lookAt, Time.frameCount))
                input.look += TouchControlRules.LookDegrees(_lookPixels, Screen.height, settings.TouchSensitivity, settings.InvertTouchY);
            _lookPixels = Vector2.zero;
            _lookAt = -1;
            input.jump |= Consume(TouchButton.Jump);
            input.crouch |= Consume(TouchButton.Crouch);
            input.interact |= Consume(TouchButton.Interact);
            input.attack |= Consume(TouchButton.Attack);
            input.oilGun |= Consume(TouchButton.OilGun);
            input.spray |= Consume(TouchButton.Spray);
            input.rush |= Consume(TouchButton.Rush);
            input.ping |= Consume(TouchButton.Ping);
            input.cloak |= Consume(TouchButton.Cloak);
            input.shout |= Consume(TouchButton.Shout);
            input.boost |= Consume(TouchButton.Boost);
            input.heal |= Consume(TouchButton.Heal);
            input.gadget |= Consume(TouchButton.Gadget);
            input.decoy |= Consume(TouchButton.Decoy);
            input.flashlight |= Consume(TouchButton.Flashlight);
            input.spectate |= Consume(TouchButton.Spectate);
            input.dodge |= Consume(TouchButton.Dodge);
            input.drink |= Consume(TouchButton.Drink);
            input.oilBottle |= Consume(TouchButton.OilBottle);
            input.oilBottleHeld |= IsHeld(TouchButton.OilBottle);
            input.oilTrap |= Consume(TouchButton.Trap);
            input.reveal |= Consume(TouchButton.Reveal);
            input.lockOn |= Consume(TouchButton.LockOn);
            input.emote |= IsHeld(TouchButton.Emote);
        }

        private static int[] NoPresses()
        {
            var presses = new int[ButtonCount];
            for (int i = 0; i < presses.Length; i++) presses[i] = -1;
            return presses;
        }
    }
}
