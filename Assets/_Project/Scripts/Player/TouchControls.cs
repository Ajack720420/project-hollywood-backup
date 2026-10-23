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
        private static bool _stickHeld;
        private static int _lookAt = -1;

        /// <summary>Phones and tablets, and the editor's Device Simulator.</summary>
        public static bool Enabled => Application.isMobilePlatform;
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

        /// <summary>The on-screen hold-to-talk button, for push-to-talk voice.</summary>
        public static bool TalkHeld => IsHeld(TouchButton.Talk);

        public static void Press(TouchButton button) => PressedAt[(int)button] = Time.frameCount;

        /// <summary>A button held rather than pressed (TALK, EMOTE).</summary>
        public static void SetHeld(TouchButton button, bool down) => HeldDown[(int)button] = down;
        public static bool IsHeld(TouchButton button) => HeldDown[(int)button] && Active;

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
        }

        public static void ReleaseStick()
        {
            _stickHeld = false;
            _stickOffset = Vector2.zero;
        }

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
            for (int i = 0; i < PressedAt.Length; i++) PressedAt[i] = -1;
            for (int i = 0; i < HeldDown.Length; i++) HeldDown[i] = false;
            ReleaseStick();
            _lookPixels = _wheelPixels = Vector2.zero;
            _lookAt = -1;
        }

        /// <summary>Adds the on-screen controls to this frame's gameplay input (GameControls.Read).</summary>
        public static void Apply(ref GameplayInput input, PlayerSettingsData settings)
        {
            if (!Active) return;
            if (_stickHeld)
            {
                input.move += TouchControlRules.Stick(_stickOffset, _stickRadius);
                input.sprint |= TouchControlRules.Sprinting(_stickOffset, _stickRadius);
            }
            if (TouchControlRules.IsFresh(_lookAt, Time.frameCount))
                input.look += TouchControlRules.LookDegrees(_lookPixels, Screen.height, settings.lookSensitivity, settings.invertLookY);
            _lookPixels = Vector2.zero;
            _lookAt = -1;
            input.jump |= Consume(TouchButton.Jump);
            input.crouch |= Consume(TouchButton.Crouch);
            input.interact |= Consume(TouchButton.Interact);
            input.attack |= Consume(TouchButton.Attack);
            input.oilGun |= Consume(TouchButton.OilGun);
            input.spray |= Consume(TouchButton.Spray);
            input.rush |= Consume(TouchButton.Rush);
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
            input.reveal |= Consume(TouchButton.Reveal);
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
