using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// PRACTICE CONTROLS on the solo page: a card at the top of the screen with one button at a time, which moves on when the player
    /// has pressed it (PracticeRules). The match is a real one with its AI Diddy standing still (SoloMatch.Practice), so the buttons do
    /// exactly what they do in a match. Pause > LEAVE MATCH works throughout.
    /// </summary>
    public sealed class PracticeHud : MonoBehaviour
    {
        private const float DoneLingerSeconds = .35f;
        private static PracticeHud _active;

        private NetworkPlayerCharacter _player;
        private PracticeStep[] _steps;
        private int _index;
        private PracticeSignal _signal;
        private bool _gifted, _wasWheelOpen, _finished;
        private float _advanceAt = -1f;
        private GameObject _card;
        private Text _progress, _key, _title, _line;
        private HudStrokes _glyph;

        /// <summary>For tests: where the drill has got to.</summary>
        public int Index => _index;
        public bool Finished => _finished;
        public PracticeStep Current => _steps[Mathf.Min(_index, _steps.Length - 1)];
        public int StepCount => _steps.Length;

        public static void Attach(NetworkPlayerCharacter player)
        {
            if (player.GetComponentInChildren<PracticeHud>()) return;
            var go = new GameObject("Practice HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(player.transform, false);
            go.AddComponent<PracticeHud>().Build(player);
        }

        /// <summary>The owner's input for the frame, from NetworkPlayerCharacter's input loop.</summary>
        public static void Report(in GameplayInput input)
        {
            if (_active != null) _active.Take(input);
        }

        private void Build(NetworkPlayerCharacter player)
        {
            _player = player;
            _active = this;
            var canvas = GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 7;
            var scaler = GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            UiScale.Apply(scaler, new Vector2(1280, 720)); scaler.matchWidthOrHeight = .5f;

            _card = new GameObject("Practice card", typeof(RectTransform));
            var rect = (RectTransform)_card.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = new Vector2(.5f, 1f); rect.anchorMax = new Vector2(.5f, 1f); rect.pivot = new Vector2(.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -86f); rect.sizeDelta = new Vector2(620f, 112f);
            var back = HudKit.Fill(HudKit.Make<HudShape>(rect, "Back"));
            back.color = Color.white;
            back.Set(new Color(.09f, .08f, .075f, .95f), new Color(.04f, .036f, .036f, .95f)).Outline(1f, new Color(HudKit.Gold.r, HudKit.Gold.g, HudKit.Gold.b, .7f));
            back.raycastTarget = false;

            _glyph = HudKit.Make<HudStrokes>(rect, "Glyph");
            _glyph.thickness = 3f; _glyph.raycastTarget = false;
            var glyph = _glyph.rectTransform;
            glyph.anchorMin = glyph.anchorMax = new Vector2(0f, .5f); glyph.anchoredPosition = new Vector2(64f, 12f); glyph.sizeDelta = new Vector2(38f, 38f);

            _key = Line("Key", new Vector2(.015f, .04f), new Vector2(.19f, .36f), 15, HudKit.Gold, TextAnchor.MiddleCenter, false);
            _progress = Line("Progress", new Vector2(.70f, .74f), new Vector2(.98f, .95f), 12, HudKit.Muted, TextAnchor.MiddleRight, false);
            _title = Line("Title", new Vector2(.21f, .50f), new Vector2(.80f, .92f), 26, HudKit.Paper, TextAnchor.MiddleLeft, true);
            _line = Line("Line", new Vector2(.21f, .06f), new Vector2(.98f, .52f), 15, HudKit.Paper, TextAnchor.UpperLeft, false);
            _line.horizontalOverflow = HorizontalWrapMode.Wrap;
            _steps = PracticeRules.Steps(player.Role.Value == PlayerRole.Hunter);
            _card.SetActive(false);
        }

        private Text Line(string name, Vector2 min, Vector2 max, int size, Color colour, TextAnchor anchor, bool display)
        {
            var text = UiFactory.CreateText(_card.transform, name, "", size, anchor, colour, min, max, Vector2.zero, Vector2.zero);
            text.raycastTarget = false; text.supportRichText = false;
            HudFonts.Use(text, display, size, colour, FontStyle.Bold);
            return text;
        }

        private void OnDestroy() { if (_active == this) _active = null; }

        private void Take(in GameplayInput input)
        {
            float dt = Time.unscaledDeltaTime;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (input.move.sqrMagnitude > .2f) _signal.moveSeconds += dt;
            if (input.look.sqrMagnitude > 1e-4f) _signal.lookSeconds += dt;
            if (input.padFocus || (mouse != null && mouse.rightButton.isPressed)) _signal.focusSeconds += dt;
            _signal.sprint |= (input.sprintPressed || input.sprint) && input.move.sqrMagnitude > .04f;
            _signal.jump |= input.jump;
            _signal.crouch |= input.crouch;
            _signal.use |= input.interact;
            _signal.swing |= input.padSwing || input.attack || (mouse != null && mouse.leftButton.wasPressedThisFrame);
            _signal.fire |= input.padFire || input.oilGun;
            _signal.item |= input.padItem || input.dodge || input.oilBottle;
            _signal.vision |= input.reveal;
            if (kb != null && (kb.digit1Key.wasPressedThisFrame || kb.digit2Key.wasPressedThisFrame || kb.digit3Key.wasPressedThisFrame || kb.xKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame))
                _signal.wheelPicked = true;
        }

        private void Update()
        {
            var match = MatchStateNetwork.Instance;
            bool playing = SoloMatch.Practice && match != null && match.IsSpawned && match.Phase.Value == MatchPhase.Playing && _player != null && _player.IsSpawned;
            if (!playing) { if (_card.activeSelf) _card.SetActive(false); return; }
            // The role is only settled once the match is on; the drill goes with it, and rays to fire and a bat to swing.
            if (!_gifted)
            {
                _gifted = true;
                bool diddy = _player.Role.Value == PlayerRole.Hunter;
                _steps = PracticeRules.Steps(diddy);
                if (!diddy && _player.IsServer)
                {
                    _player.FreezeCharges.Value = Mathf.Max(_player.FreezeCharges.Value, 3);
                    _player.BatDurability.Value = Mathf.Max(_player.BatDurability.Value, 3);
                }
            }
            // The wheel counts when something was picked; the map when the tap opens it, and the card stays out of its way.
            bool wheelOpen = _player.WheelOpen;
            if (_wasWheelOpen && !wheelOpen && _lastLit >= 0) _signal.wheelPicked = true;
            _lastLit = wheelOpen ? _player.WheelIndex : -1;
            _wasWheelOpen = wheelOpen;
            if (GameControls.MapPressed) _signal.map = true;
            bool menu = PlayerMenuUI.IsOpen;
            if (_card.activeSelf == menu) _card.SetActive(!menu);
            if (menu) return;

            if (_finished)
            {
                if (GameControls.Pressed(Gamepad.current?.buttonSouth) || GameControls.Pressed(Keyboard.current?.spaceKey))
                    SessionController.Instance?.LeaveSessionAndReturnToMenu();
                return;
            }
            if (_advanceAt < 0f && PracticeRules.Done(_steps[_index].check, _signal))
            {
                _advanceAt = Time.unscaledTime + DoneLingerSeconds;
                AudioManager.Instance?.Play2D(SoundCue.UiClick);
            }
            if (_advanceAt >= 0f && Time.unscaledTime >= _advanceAt)
            {
                _advanceAt = -1f;
                _signal = default;
                if (++_index >= _steps.Length) { _finished = true; _index = _steps.Length; Show(); return; }
            }
            Show();
        }

        private int _lastLit = -1, _shownIndex = -1;
        private bool _shownPlayStation, _shownPad;

        private void Show()
        {
            bool playStation = GameControls.PlayStation, pad = GameControls.UsingController;
            if (_index == _shownIndex && playStation == _shownPlayStation && pad == _shownPad)
            {
                _title.color = _advanceAt >= 0f ? new Color(.55f, .95f, .68f) : HudKit.Paper;
                return;
            }
            _shownIndex = _index; _shownPlayStation = playStation; _shownPad = pad;
            _title.color = HudKit.Paper;
            if (_finished)
            {
                _progress.text = "";
                _title.text = "YOU'VE GOT IT";
                _line.text = pad
                    ? $"The pause menu's CONTROLLER page has all of this. [{GameControls.PadName(PadLayout.Jump)}] goes back to the menu, or keep messing around."
                    : "Press F1 anytime in a match for the full controls guide. [Space] goes back to the menu, or keep messing around.";
                _key.text = "";
                _glyph.Draw(null);
                return;
            }
            var step = _steps[_index];
            _progress.text = $"PRACTICE  ·  {_index + 1} OF {_steps.Length}";
            _title.text = step.title;
            _line.text = step.line;
            string name = step.stickTilt ? ControllerMapRules.Name(step.binding.control, playStation) : PadLayout.Name(step.binding, playStation);
            string label = step.stickTilt ? name : step.check == PracticeCheck.Focus || step.check == PracticeCheck.Wheel ? "Hold " + name : name;
            bool diddy = _player != null && _player.Role.Value == PlayerRole.Hunter;
            _key.text = pad ? label : KeyboardLabel(step.check, diddy);
            var strokes = PadGlyphs.ForLabel(PadLayout.Ticket(step.binding, playStation), out Color mark);
            _glyph.color = mark;
            _glyph.Draw(strokes ?? StickOrShoulder(step.binding.control));
        }

        private static string KeyboardLabel(PracticeCheck check, bool diddy) => check switch
        {
            PracticeCheck.Move => "WASD",
            PracticeCheck.Look => "Mouse",
            PracticeCheck.Sprint => "Shift",
            PracticeCheck.Jump => "Space",
            PracticeCheck.Crouch => "C / Ctrl",
            PracticeCheck.Use => "F",
            PracticeCheck.Swing => "LMB / V",
            PracticeCheck.Fire => "G / MMB",
            PracticeCheck.Focus => "Hold RMB",
            PracticeCheck.Item => diddy ? "B" : "Alt",
            PracticeCheck.Vision => "Enter",
            PracticeCheck.Wheel => "1 / 2 / 3",
            PracticeCheck.Map => "M",
            _ => "Key"
        };

        // The buttons with no mark of their own: a stick as a ring, a shoulder button as a bar.
        private static Vector2[][] StickOrShoulder(PadControl control)
        {
            switch (control)
            {
                case PadControl.LeftStick: case PadControl.RightStick: return Stick;
                case PadControl.L1: case PadControl.R1: return Bumper;
                case PadControl.L2: case PadControl.R2: return Trigger;
                default: return Pill;
            }
        }

        private static readonly Vector2[][] Stick = { RingPoints(.46f), RingPoints(.2f) };
        private static readonly Vector2[][] Bumper = { new[] { new Vector2(.05f, .35f), new Vector2(.95f, .35f), new Vector2(.95f, .65f), new Vector2(.05f, .65f), new Vector2(.05f, .35f) } };
        private static readonly Vector2[][] Trigger = { new[] { new Vector2(.2f, .05f), new Vector2(.8f, .05f), new Vector2(.72f, .9f), new Vector2(.28f, .9f), new Vector2(.2f, .05f) } };
        private static readonly Vector2[][] Pill = { new[] { new Vector2(.12f, .32f), new Vector2(.88f, .32f), new Vector2(.88f, .68f), new Vector2(.12f, .68f), new Vector2(.12f, .32f) } };

        private static Vector2[] RingPoints(float radius)
        {
            var points = new Vector2[17];
            for (int i = 0; i <= 16; i++)
            {
                float a = i / 16f * Mathf.PI * 2f;
                points[i] = new Vector2(.5f + Mathf.Sin(a) * radius, .5f + Mathf.Cos(a) * radius);
            }
            return points;
        }
    }
}
