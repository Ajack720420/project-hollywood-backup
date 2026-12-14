using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SlopCreator.Characters;
using UnityEngine;
using UnityEngine.UIElements;
#if ENABLE_INPUT_SYSTEM && SLOP_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

namespace SlopCreator.CharacterCreator
{
    /// <summary>
    /// The 2K-style creator screen, built in code with UI Toolkit (no UXML, no manual wiring): a dark sidebar with a
    /// tab rail (Face & Ancestry, Nose, Jaw/Cheeks/Mouth, Eyes/Brows/Ears, Body, Skin & Eyes, Hair & Facial Hair, Clothing),
    /// name field, Undo/Redo, Randomize / Reset / Save / Bake; a top bar with the body switch, presets, Test Lip Sync and Hide UI;
    /// studio lighting, expression, turntable spin and camera shot buttons at the bottom. Every control reads and writes the
    /// creator's recipe, so loading a preset, undoing, or randomizing just refreshes the controls. Styling: CharacterCreator.uss.
    /// </summary>
    [DefaultExecutionOrder(50)]
    [RequireComponent(typeof(UIDocument))]
    [AddComponentMenu("Slop Creator/Character Creator UI")]
    public class CharacterCreatorUI : MonoBehaviour
    {
        public CharacterCreatorController creator;
        public StudioCameraController studioCamera;
        public StudioLightingController studioLighting;
        [Tooltip("CharacterCreator.uss. Added to the whole panel, so dropdown menus get the theme too.")]
        public StyleSheet styleSheet;

        sealed class Tab
        {
            public string title;
            public StudioShot shot;
            public Action<VisualElement> build;
            /// <summary>What the tab's SHUFFLE / RESET buttons change, and what they call it ("nose").</summary>
            public CharacterCreatorController.Part part;
            public string partLabel;
            /// <summary>Face tabs below the first: only these shapes (null = the whole part).</summary>
            public HashSet<string> shapes;
        }

        static HashSet<string> ShapesOf(IEnumerable<CreatorCatalog.Section> sections) =>
            new HashSet<string>(sections.SelectMany(s => s.sliders).SelectMany(d => d.AllShapes));

        const string NewCharacterLabel = "New character";
        static readonly float[] ToneStops = { 0.04f, 0.18f, 0.32f, 0.46f, 0.6f, 0.72f, 0.85f, 0.97f };

        UIDocument _doc;
        VisualElement _root, _sidebar, _viewport, _topBar, _bottomBar, _photoModal, _photoThumbBox;
        ScrollView _scroll;
        Label _toast, _problem, _photoPathLabel, _photoMoreLabel, _photoStatusLabel, _photoErrorLabel;
        Button _lipSyncButton, _showUiButton, _undoButton, _redoButton, _expressionButton, _spinButton, _matchPhotoButton, _motionSpeedButton;
        readonly List<(string id, Button button)> _motionButtons = new List<(string, Button)>();
        Button _photoRunButton, _photoCancelButton, _photoCloseButton, _photoBrowseButton, _photoMoreButton, _photoClearMoreButton;
        TextField _nameField, _photoNameField, _searchField;
        VisualElement _helpModal, _presetModal, _presetList, _toastBox;
        TextField _presetSearch;
        Label _presetCount;
        Button _toastAction;
        string _presetBody = "";
        Action _toastCallback;
        Button _saveButton;
        string _search = "";
        IVisualElementScheduledItem _searchDelay, _dirtyPoll;
        DropdownField _presetField, _photoAncestryField;
        Slider _photoToneSlider;
        Texture2D _photoThumbTex, _photoToneGradientTex;
        string _photoPath = "", _photoMorePath = "", _photoBody = "Male", _photoAutoName = "";
        bool _photoFullMode = true, _photoToneOverride;
        CharacterCreatorController.PhotoMatchJob _photoJob;
        readonly List<Button> _photoBodyButtons = new List<Button>();
        readonly List<Button> _photoModeButtons = new List<Button>();
        readonly List<Button> _photoToneButtons = new List<Button>();
        readonly List<Button> _tabButtons = new List<Button>();
        readonly List<(StudioShot shot, Button button)> _shotButtons = new List<(StudioShot, Button)>();
        readonly List<(string id, Button button)> _lightButtons = new List<(string, Button)>();
        readonly List<Action> _tabRefresh = new List<Action>();
        // the highlight of swatches / choices / chips only: a slider drag runs these (the face type, skin tone or hair color swatch
        // picked before stayed highlighted while a slider moved the value away from it)
        readonly List<Action> _selectionRefresh = new List<Action>();
        readonly List<Action> _chromeRefresh = new List<Action>();
        readonly List<Texture2D> _tabTextures = new List<Texture2D>();
        Tab[] _tabs;
        int _tab, _decalFilter;
        string _decalPicked;
        bool _started, _hidden;
        IVisualElementScheduledItem _toastHide;

        public bool IsPhotoMatchModalOpen => _photoModal != null && _photoModal.style.display == DisplayStyle.Flex;
        public bool IsHelpOpen => _helpModal != null && _helpModal.style.display == DisplayStyle.Flex;
        public bool IsPresetBrowserOpen => _presetModal != null && _presetModal.style.display == DisplayStyle.Flex;
        /// <summary>The slider search (empty = the current tab is shown).</summary>
        public string Search => _search;

        public int TabCount => _tabs?.Length ?? 0;
        public int CurrentTab => _tab;
        public VisualElement Root => _root;
        public VisualElement ContentRoot => _scroll?.contentContainer;
        public string TabTitle(int i) => _tabs != null && i >= 0 && i < _tabs.Length ? _tabs[i].title : null;

        /// <summary>Index of the tab with this title (-1 if none): tests and tools pick tabs by title, the order can change.</summary>
        public int TabIndex(string title) => _tabs == null ? -1 : Array.FindIndex(_tabs, t => t.title == title);

        public void SelectTab(string title, bool moveCamera = false)
        {
            int i = TabIndex(title);
            if (i < 0) throw new ArgumentException("no creator tab called " + title);
            SelectTab(i, moveCamera);
        }

        CharacterRecipe R => creator.Recipe;

        // ------------------------------------------------------------------ lifecycle

        void Awake() => CreatorInput.EnsureEventSystem();

        void OnEnable()
        {
            if (creator != null)
            {
                creator.Rebuilt += OnRebuilt;
                creator.PresetsChanged += RefreshPresetChoices;
                creator.LipSyncStateChanged += OnLipSyncState;
                creator.HistoryChanged += RefreshHistoryButtons;
                creator.ExpressionChanged += RefreshStudioControls;
                creator.MotionChanged += RefreshStudioControls;
            }
            if (studioCamera != null) studioCamera.StateChanged += RefreshStudioControls;
            if (studioLighting != null) studioLighting.PresetChanged += OnLightingPresetChanged;
            if (_started) Build(); // UIDocument makes a new, empty root every time it is enabled
        }

        void OnDisable()
        {
            _toastHide?.Pause();
            _dirtyPoll?.Pause();
            _searchDelay?.Pause();
            if (creator != null)
            {
                creator.Rebuilt -= OnRebuilt;
                creator.PresetsChanged -= RefreshPresetChoices;
                creator.LipSyncStateChanged -= OnLipSyncState;
                creator.HistoryChanged -= RefreshHistoryButtons;
                creator.ExpressionChanged -= RefreshStudioControls;
                creator.MotionChanged -= RefreshStudioControls;
            }
            if (studioCamera != null) studioCamera.StateChanged -= RefreshStudioControls;
            if (studioLighting != null) studioLighting.PresetChanged -= OnLightingPresetChanged;
        }

        void Start()
        {
            _started = true;
            if (studioLighting == null) studioLighting = FindAnyObjectByType<StudioLightingController>();
            if (studioLighting != null)
            {
                studioLighting.PresetChanged -= OnLightingPresetChanged;
                studioLighting.PresetChanged += OnLightingPresetChanged;
            }
            Build();
            OfferRestore();
        }

        /// <summary>The creator was closed with unsaved changes last time: offer them back.</summary>
        void OfferRestore()
        {
            var pending = creator != null ? creator.PendingRestore : null;
            if (pending == null) return;
            string who = string.IsNullOrWhiteSpace(pending.displayName) ? "a character" : pending.displayName;
            Toast($"You left {who} unsaved last time.", "RESTORE", () =>
            {
                if (creator.RestoreAutosave()) Toast($"{creator.Recipe.displayName} is back. Save to keep it.");
            }, 12000);
        }

        void OnDestroy()
        {
            if (_photoJob != null && !_photoJob.isDone) _photoJob.cancel?.Invoke();
            ClearPhotoModalTextures();
            foreach (var t in _tabTextures) if (t != null) Destroy(t);
            _tabTextures.Clear();
        }

        void Update()
        {
            // tell the camera how much of the screen the sidebar covers, so the character is framed in the rest
            if (studioCamera != null && _root != null && _sidebar != null)
            {
                float w = _root.worldBound.width;
                float right = _sidebar.worldBound.xMax;
                studioCamera.leftInset = _hidden || !(w > 1f) || float.IsNaN(right) ? 0f : Mathf.Clamp(right / w, 0f, 0.6f);
            }
            TickPhotoMatchJob();
            ReadShortcuts();
        }

        /// <summary>The keys the creator listens to (shown by the SHORTCUTS panel, F1).</summary>
        public static readonly (string keys, string action)[] Shortcuts =
        {
            ("Ctrl+Z  /  Ctrl+Y", "Undo / redo"),
            ("Ctrl+S", "Save the recipe"),
            ("Ctrl+F", "Find a slider in any tab"),
            ("R  /  Shift+R", "Randomize (keeps locked parts) / shuffle this tab only"),
            ("1 - 8", "Go to a tab"),
            ("B", "Browse and search the presets"),
            ("Q  /  E", "Previous / next tab"),
            ("H", "Hide or show the UI"),
            ("T", "Turntable spin on / off"),
            ("X", "Next expression preview"),
            ("M  /  Shift+M", "Motion: still, idle, walk, jog, sprint / slow motion 1x, 0.5x, 0.25x"),
            ("P", "Save a photo of the character"),
            ("F1", "This list"),
            ("Esc", "Close a panel, clear the search, show the UI"),
            ("Double-click a slider's name", "Back to its default"),
            ("Click a slider's number", "Type an exact value (Enter keeps it, Esc cancels)"),
            ("Gamepad LB / RB", "Previous / next tab"),
            ("Gamepad Y  /  X", "Randomize / shuffle this tab"),
            ("Gamepad View  /  Menu", "Hide the UI / this list"),
            ("Gamepad B", "Close a panel; on a toast with UNDO: undo"),
        };

        enum HotKey { Z, Y, S, F, Q, E, H, P, X, T, R, B, M, Escape, F1, Slash, D1, D2, D3, D4, D5, D6, D7, D8 }

        static bool Pressed(HotKey k)
        {
#if ENABLE_INPUT_SYSTEM && SLOP_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb == null) return false;
            KeyControl c = k switch
            {
                HotKey.Z => kb.zKey, HotKey.Y => kb.yKey, HotKey.S => kb.sKey, HotKey.F => kb.fKey, HotKey.Q => kb.qKey, HotKey.E => kb.eKey,
                HotKey.H => kb.hKey, HotKey.P => kb.pKey, HotKey.X => kb.xKey, HotKey.T => kb.tKey, HotKey.R => kb.rKey, HotKey.B => kb.bKey, HotKey.M => kb.mKey, HotKey.Escape => kb.escapeKey,
                HotKey.F1 => kb.f1Key, HotKey.Slash => kb.slashKey,
                HotKey.D1 => kb.digit1Key, HotKey.D2 => kb.digit2Key, HotKey.D3 => kb.digit3Key, HotKey.D4 => kb.digit4Key,
                HotKey.D5 => kb.digit5Key, HotKey.D6 => kb.digit6Key, HotKey.D7 => kb.digit7Key, HotKey.D8 => kb.digit8Key,
                _ => null,
            };
            return c != null && c.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            KeyCode code = k switch
            {
                HotKey.Z => KeyCode.Z, HotKey.Y => KeyCode.Y, HotKey.S => KeyCode.S, HotKey.F => KeyCode.F, HotKey.Q => KeyCode.Q, HotKey.E => KeyCode.E,
                HotKey.H => KeyCode.H, HotKey.P => KeyCode.P, HotKey.X => KeyCode.X, HotKey.T => KeyCode.T, HotKey.R => KeyCode.R, HotKey.B => KeyCode.B, HotKey.M => KeyCode.M, HotKey.Escape => KeyCode.Escape,
                HotKey.F1 => KeyCode.F1, HotKey.Slash => KeyCode.Slash,
                HotKey.D1 => KeyCode.Alpha1, HotKey.D2 => KeyCode.Alpha2, HotKey.D3 => KeyCode.Alpha3, HotKey.D4 => KeyCode.Alpha4,
                HotKey.D5 => KeyCode.Alpha5, HotKey.D6 => KeyCode.Alpha6, HotKey.D7 => KeyCode.Alpha7, HotKey.D8 => KeyCode.Alpha8,
                _ => KeyCode.None,
            };
            return code != KeyCode.None && Input.GetKeyDown(code);
#else
            return false;
#endif
        }

        static void Modifiers(out bool ctrl, out bool shift)
        {
            ctrl = shift = false;
#if ENABLE_INPUT_SYSTEM && SLOP_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb == null) return;
            ctrl = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed || kb.leftCommandKey.isPressed || kb.rightCommandKey.isPressed;
            shift = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
            ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) || Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand);
            shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
#endif
        }

        int _escTakenFrame = -1;

        void ReadShortcuts()
        {
            if (creator == null || _root == null) return;
            Modifiers(out bool ctrl, out bool shift);
            // a text field that already took this Escape (search, preset search, typed slider value) closed what it had to:
            // UI Toolkit may dispatch the key before this Update, and the key stays "pressed this frame"
            bool esc = Pressed(HotKey.Escape) && _escTakenFrame != Time.frameCount;
            if (IsPhotoMatchModalOpen)
            {
                if (esc) ClosePhotoMatchModal();
                return; // don't trigger Ctrl+Z / Ctrl+Y behind the open modal
            }
            bool padBack = PadPressed(PadButton.East);
            if (IsHelpOpen)
            {
                if (esc || padBack || Pressed(HotKey.F1) || PadPressed(PadButton.Start)) SetHelpOpen(false);
                return;
            }
            if (IsPresetBrowserOpen)
            {
                if (esc || padBack) SetPresetBrowserOpen(false);
                return; // typing in its search field
            }
            if (ReadGamepad()) return;
            if (_root.focusController?.focusedElement is TextField) return; // typing a name or a search
            if (ctrl)
            {
                if (Pressed(HotKey.Z) && !shift) DoUndo();
                else if (Pressed(HotKey.Y) || (Pressed(HotKey.Z) && shift)) DoRedo();
                else if (Pressed(HotKey.S)) SaveRecipe();
                else if (Pressed(HotKey.F)) FocusSearch();
                return;
            }
            if (Pressed(HotKey.F1) || (shift && Pressed(HotKey.Slash))) SetHelpOpen(true);
            else if (esc)
            {
                if (_hidden) SetHidden(false);
                else if (_search.Length > 0) ClearSearch();
            }
            else if (Pressed(HotKey.H)) SetHidden(!_hidden);
            else if (Pressed(HotKey.P)) TakePhoto();
            else if (Pressed(HotKey.M))
            {
                if (shift) creator.CycleMotionSpeed();
                else creator.CycleMotion();
            }
            else if (_hidden) return; // the UI is hidden: only photo, motion, H and Esc
            else if (Pressed(HotKey.Q)) SelectTab((_tab + _tabs.Length - 1) % _tabs.Length, true);
            else if (Pressed(HotKey.E)) SelectTab((_tab + 1) % _tabs.Length, true);
            else if (Pressed(HotKey.T) && studioCamera != null) studioCamera.SetAutoSpin(!studioCamera.autoSpin);
            else if (Pressed(HotKey.X)) creator.CycleExpression();
            else if (Pressed(HotKey.B)) SetPresetBrowserOpen(true);
            else if (Pressed(HotKey.R))
            {
                if (shift) ShuffleCurrentTab();
                else RandomizeAll();
            }
            else
            {
                var digits = new[] { HotKey.D1, HotKey.D2, HotKey.D3, HotKey.D4, HotKey.D5, HotKey.D6, HotKey.D7, HotKey.D8 };
                for (int i = 0; i < digits.Length && i < _tabs.Length; i++)
                    if (Pressed(digits[i]))
                    {
                        SelectTab(i, true);
                        break;
                    }
            }
        }

        void RandomizeAll()
        {
            if (creator == null) return;
            creator.Randomize();
            var kept = creator.LockedParts.Select(p => p.ToString().ToLowerInvariant()).ToList();
            Toast(kept.Count == 0 ? "Randomized, dressed for the weather." : "Randomized, kept the " + string.Join(", ", kept) + ".",
                "UNDO", DoUndo);
        }

        void ShuffleCurrentTab()
        {
            if (creator == null || _tabs == null) return;
            var tab = _tabs[_tab];
            creator.ShufflePart(tab.part, tab.shapes);
            Toast($"New random {tab.partLabel}, the rest stayed.", "UNDO", DoUndo);
        }

        enum PadButton { North, West, East, LeftShoulder, RightShoulder, Select, Start }

        static bool PadPressed(PadButton b)
        {
#if ENABLE_INPUT_SYSTEM && SLOP_INPUT_SYSTEM
            var pad = Gamepad.current;
            if (pad == null) return false;
            var c = b switch
            {
                PadButton.North => pad.buttonNorth, PadButton.West => pad.buttonWest, PadButton.East => pad.buttonEast,
                PadButton.LeftShoulder => pad.leftShoulder, PadButton.RightShoulder => pad.rightShoulder,
                PadButton.Select => pad.selectButton, PadButton.Start => pad.startButton, _ => null,
            };
            return c != null && c.wasPressedThisFrame;
#else
            return false;
#endif
        }

        /// <summary>The handheld's buttons (A and the sticks / d-pad are UI navigation and the camera already): LB / RB tabs, Y randomize,
        /// X shuffle this tab, View hide the UI, Menu shortcuts, B undo while a toast offers it. True when a button was used.</summary>
        bool ReadGamepad()
        {
            if (PadPressed(PadButton.Select)) { SetHidden(!_hidden); return true; }
            if (PadPressed(PadButton.Start)) { SetHelpOpen(true); return true; }
            if (_hidden) return false;
            if (PadPressed(PadButton.LeftShoulder)) { SelectTab((_tab + _tabs.Length - 1) % _tabs.Length, true); return true; }
            if (PadPressed(PadButton.RightShoulder)) { SelectTab((_tab + 1) % _tabs.Length, true); return true; }
            if (PadPressed(PadButton.North)) { RandomizeAll(); return true; }
            if (PadPressed(PadButton.West)) { ShuffleCurrentTab(); return true; }
            if (PadPressed(PadButton.East) && PressToastAction()) return true;
            return false;
        }

        void FocusSearch()
        {
            if (_searchField == null) return;
            if (_hidden) SetHidden(false);
            _searchField.Focus();
            _searchField.SelectAll();
        }

        void DoUndo()
        {
            if (creator != null && creator.Undo()) Toast("Undid last change");
        }

        void DoRedo()
        {
            if (creator != null && creator.Redo()) Toast("Redid change");
        }

        void OnRebuilt()
        {
            if (_root == null) return;
            RebuildTab();
            RefreshChrome();
        }

        void OnLipSyncState(bool playing) => RefreshLipSyncButton();
        void OnLightingPresetChanged(string _) => RefreshStudioControls();

        // ------------------------------------------------------------------ layout

        void Build()
        {
            _doc = GetComponent<UIDocument>();
            _root = _doc != null ? _doc.rootVisualElement : null;
            if (_root == null) return;
            _root.Clear();
            _tabButtons.Clear();
            _shotButtons.Clear();
            _lightButtons.Clear();
            _tabRefresh.Clear();
            _selectionRefresh.Clear();
            _chromeRefresh.Clear();
            _root.pickingMode = PickingMode.Ignore; // empty screen = the 3D view (StudioCameraController picks through)
            _root.AddToClassList("cc-root");
            if (styleSheet != null)
            {
                if (!_root.styleSheets.Contains(styleSheet)) _root.styleSheets.Add(styleSheet);
                var panelRoot = _root.panel?.visualTree;
                if (panelRoot != null && !panelRoot.styleSheets.Contains(styleSheet)) panelRoot.styleSheets.Add(styleSheet);
            }

            _tabs = new[]
            {
                new Tab { title = "Face & Ancestry", shot = StudioShot.FaceCloseUp, build = c => { PhotoLikeness(c); FaceTypes(c); ShapeSections(c, CreatorCatalog.FaceAncestry); BuildHairlineSection(c); },
                    part = CharacterCreatorController.Part.Face, partLabel = "face" },
                new Tab { title = "Nose", shot = StudioShot.FaceCloseUp, build = c => ShapeSections(c, CreatorCatalog.Nose),
                    part = CharacterCreatorController.Part.Face, partLabel = "nose", shapes = ShapesOf(CreatorCatalog.Nose) },
                new Tab { title = "Jaw, Cheeks & Mouth", shot = StudioShot.FaceCloseUp, build = c => ShapeSections(c, CreatorCatalog.JawCheeksMouth),
                    part = CharacterCreatorController.Part.Face, partLabel = "jaw & mouth", shapes = ShapesOf(CreatorCatalog.JawCheeksMouth) },
                new Tab { title = "Eyes, Brows & Ears", shot = StudioShot.FaceCloseUp, build = c => ShapeSections(c, CreatorCatalog.EyesBrowsEars),
                    part = CharacterCreatorController.Part.Face, partLabel = "eyes & brows", shapes = ShapesOf(CreatorCatalog.EyesBrowsEars) },
                // the body right after the face: finish the face, then pick a build
                new Tab { title = "Body", shot = StudioShot.FullBody, build = BodyTab, part = CharacterCreatorController.Part.Body, partLabel = "body" },
                new Tab { title = "Skin & Eyes", shot = StudioShot.ThreeQuarterPortrait, build = SkinTab, part = CharacterCreatorController.Part.Skin, partLabel = "skin" },
                new Tab { title = "Hair & Facial Hair", shot = StudioShot.ThreeQuarterPortrait, build = HairTab, part = CharacterCreatorController.Part.Hair, partLabel = "hair" },
                new Tab { title = "Clothing", shot = StudioShot.FullBody, build = ClothingTab, part = CharacterCreatorController.Part.Outfit, partLabel = "outfit" },
            };

            var frame = Div("cc-frame", true);
            _root.Add(frame);

            _sidebar = Div("cc-sidebar");
            _sidebar.name = "cc-sidebar";
            frame.Add(_sidebar);
            BuildHeader();
            BuildTabs();
            BuildFooter();

            _viewport = Div("cc-viewport", true);
            _viewport.name = "cc-viewport";
            frame.Add(_viewport);
            BuildTopBar();
            _viewport.Add(Div("cc-flex", true));
            BuildBottomBar();

            // the toast: a line of text and, for undoable actions, a button (UNDO, RESTORE)
            _toastBox = Div("cc-toast");
            _toastBox.name = "cc-toast";
            _toastBox.pickingMode = PickingMode.Ignore;
            _toast = Text("", "cc-toast__text");
            _toast.name = "cc-toast-text";
            _toast.pickingMode = PickingMode.Ignore;
            _toastBox.Add(_toast);
            _toastAction = Btn("UNDO", () =>
            {
                var act = _toastCallback;
                HideToast();
                act?.Invoke();
            }, "cc-toast__action");
            _toastAction.name = "cc-toast-action";
            _toastAction.style.display = DisplayStyle.None;
            _toastBox.Add(_toastAction);
            _root.Add(_toastBox);
            _showUiButton = Btn("SHOW UI", () => SetHidden(false), "cc-show-ui");
            _showUiButton.style.display = DisplayStyle.None;
            _root.Add(_showUiButton);
            BuildPhotoMatchModal();
            BuildHelpModal();
            BuildPresetBrowser();

            _dirtyPoll?.Pause();
            _dirtyPoll = _root.schedule.Execute(RefreshDirty).Every(400);

            SetHidden(_hidden);
            SelectTab(Mathf.Clamp(_tab, 0, _tabs.Length - 1));
            RefreshChrome();
        }

        void BuildHeader()
        {
            var header = Div("cc-header");
            var top = Div("cc-header__top");
            var titles = Div("cc-header__titles");
            titles.Add(Text("CREATE A CHARACTER", "cc-title"));
            titles.Add(Text("SLOP CREATOR  |  DETROIT", "cc-subtitle"));
            top.Add(titles);
            var history = Div("cc-history");
            _undoButton = Btn("UNDO", DoUndo, "cc-history-btn");
            _undoButton.name = "cc-undo";
            _undoButton.tooltip = "Undo (Ctrl+Z)";
            _redoButton = Btn("REDO", DoRedo, "cc-history-btn");
            _redoButton.name = "cc-redo";
            _redoButton.tooltip = "Redo (Ctrl+Y)";
            history.Add(_undoButton);
            history.Add(_redoButton);
            top.Add(history);
            header.Add(top);
            _chromeRefresh.Add(RefreshHistoryButtons);

            _nameField = new TextField("NAME") { name = "cc-name", maxLength = 40 };
            _nameField.AddToClassList("cc-name");
            _nameField.RegisterValueChangedCallback(e =>
            {
                if (creator != null) creator.SetDisplayName(e.newValue);
            });
            _chromeRefresh.Add(() => _nameField.SetValueWithoutNotify(creator != null && creator.Recipe != null ? creator.Recipe.displayName : ""));
            header.Add(_nameField);

            // find any slider by name, across all the tabs ("nostril", "lips", "fade")
            _searchField = new TextField("FIND") { name = "cc-search", maxLength = 40 };
            _searchField.AddToClassList("cc-name");
            _searchField.AddToClassList("cc-search");
            _searchField.tooltip = "Find a slider in any tab (Ctrl+F). Esc clears.";
            _searchField.textEdition.placeholder = "Search sliders: nostril, lips, fade...";
            _searchField.textEdition.hidePlaceholderOnFocus = true;
            _searchField.SetValueWithoutNotify(_search);
            _searchField.RegisterValueChangedCallback(e =>
            {
                _searchDelay?.Pause();
                _searchDelay = _searchField.schedule.Execute(() => SetSearch(e.newValue)).StartingIn(160);
            });
            _searchField.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Escape) return;
                _escTakenFrame = Time.frameCount;
                ClearSearch();
                _searchField.Blur();
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
            header.Add(_searchField);
            _problem = Text("", "cc-problem");
            header.Add(_problem);
            _chromeRefresh.Add(() =>
            {
                string p = creator != null ? creator.Problem : "No CharacterCreatorController in the scene.";
                _problem.text = p ?? "";
                _problem.style.display = string.IsNullOrEmpty(p) ? DisplayStyle.None : DisplayStyle.Flex;
            });
            _sidebar.Add(header);
        }

        void RefreshHistoryButtons()
        {
            if (_undoButton != null) _undoButton.SetEnabled(creator != null && creator.CanUndo);
            if (_redoButton != null) _redoButton.SetEnabled(creator != null && creator.CanRedo);
        }

        void BuildTabs()
        {
            var main = Div("cc-main");
            var rail = Div("cc-tabs");
            for (int i = 0; i < _tabs.Length; i++)
            {
                int index = i;
                var b = Btn(_tabs[i].title.ToUpperInvariant(), () => SelectTab(index, true), "cc-tab");
                b.name = "cc-tab-" + i;
                b.tooltip = $"{_tabs[i].title}  (key {i + 1};  Q / E: previous / next tab)";
                rail.Add(b);
                _tabButtons.Add(b);
            }
            main.Add(rail);
            _scroll = new ScrollView(ScrollViewMode.Vertical) { name = "cc-content" };
            _scroll.AddToClassList("cc-content");
            _scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _scroll.mouseWheelScrollSize = 60f;
            main.Add(_scroll);
            _sidebar.Add(main);
        }

        void BuildFooter()
        {
            var footer = Div("cc-footer");
            var randomize = Btn("RANDOMIZE", RandomizeAll, "cc-footer-btn");
            randomize.name = "cc-randomize";
            randomize.tooltip = "A new person, dressed for the weather (R). LOCK a tab to keep that part.";
            footer.Add(randomize);
            footer.Add(Btn("RESET", () =>
            {
                if (creator == null) return;
                creator.ResetCharacter();
                Toast(creator.PresetIndex >= 0 ? "Back to the preset " + creator.Presets[creator.PresetIndex].label : "Back to a new character");
            }, "cc-footer-btn"));
            var save = Btn("SAVE RECIPE", SaveRecipe, "cc-footer-btn");
            save.AddToClassList("cc-primary");
            save.name = "cc-save";
            save.tooltip = "Save the recipe (Ctrl+S)";
            _saveButton = save;
            footer.Add(save);
            if (CharacterCreatorController.BakeHandler != null)
            {
                var bake = Btn("BAKE PREFAB", BakePrefab, "cc-footer-btn");
                bake.name = "cc-bake";
                bake.tooltip = "Bake static face/body sliders, materials and decals into a game-ready Unity prefab";
                footer.Add(bake);
            }
            _sidebar.Add(footer);

            // the player's own characters in the game
            var slots = Div("cc-footer");
            slots.AddToClassList("cc-footer--slots");
            for (int i = 0; i < SlopCharacters.PlayerSlots; i++)
            {
                int slot = i;
                var use = Btn("", () => UseInGame(slot), "cc-footer-btn");
                use.name = "cc-use-" + (slot + 1);
                use.tooltip = $"Save this character as your character {slot + 1} and play as it in the game";
                slots.Add(use);
                // read from disk only when it changes: the chrome refreshes on every edit, and a photo character is a big file
                Action show = () =>
                {
                    var kept = SlopCharacters.PlayerCharacter(slot);
                    use.text = $"SAVE AS CHARACTER {slot + 1}\n" + (kept != null ? "now " + kept.displayName : "empty");
                    use.EnableInClassList("is-playing", kept != null && SlopCharacters.PlayerSlot == slot);
                };
                show();
                SlopCharacters.PlayerCharacterChanged += show;
                use.RegisterCallback<DetachFromPanelEvent>(_ => SlopCharacters.PlayerCharacterChanged -= show);
            }
            _sidebar.Add(slots);

            // sharing and help: a slimmer row under the main actions
            var extras = Div("cc-footer");
            extras.AddToClassList("cc-footer--secondary");
            var copy = Btn("COPY SHARE CODE", CopyShareCode, "cc-footer-btn");
            copy.name = "cc-copy-code";
            copy.tooltip = "Copy this character as a short code to paste into a chat (photo likeness is left out)";
            extras.Add(copy);
            var paste = Btn("PASTE SHARE CODE", PasteShareCode, "cc-footer-btn");
            paste.name = "cc-paste-code";
            paste.tooltip = "Load a character from a share code (or recipe JSON) on the clipboard";
            extras.Add(paste);
            var keys = Btn("SHORTCUTS", () => SetHelpOpen(!IsHelpOpen), "cc-footer-btn");
            keys.name = "cc-shortcuts";
            keys.tooltip = "Keyboard shortcuts (F1)";
            extras.Add(keys);
            _sidebar.Add(extras);
        }

        void BakePrefab()
        {
            if (creator == null || creator.Recipe == null || CharacterCreatorController.BakeHandler == null) return;
            if (_nameField != null && !string.IsNullOrWhiteSpace(_nameField.value)) creator.Recipe.displayName = _nameField.value.Trim();
            try
            {
                var path = CharacterCreatorController.BakeHandler(creator.Recipe);
                Toast(string.IsNullOrEmpty(path) ? "Bake cancelled" : "Baked prefab: " + path);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Toast("Could not bake prefab: " + e.Message);
            }
        }

        void BuildTopBar()
        {
            _topBar = Div("cc-topbar", true);
            var body = Div("cc-segment");
            foreach (var b in new[] { "Male", "Female" })
            {
                var btn = Btn(b.ToUpperInvariant(), () =>
                {
                    if (creator == null) return;
                    creator.SetBody(b);
                }, "cc-segment-btn");
                btn.name = "cc-body-" + b.ToLowerInvariant();
                _chromeRefresh.Add(() => btn.EnableInClassList("is-selected", creator != null && creator.Recipe != null && creator.Recipe.bodyType == b));
                body.Add(btn);
            }
            _topBar.Add(body);

            // art style: the same creator and the same character, drawn realistic or anime (ArtStyles)
            var style = Div("cc-segment");
            style.name = "cc-style";
            style.tooltip = "Art style: same character, same tools, different look";
            foreach (var s in ArtStyles.All)
            {
                string id = s;
                var btn = Btn(ArtStyles.Label(id).ToUpperInvariant(), () =>
                {
                    if (creator == null) return;
                    creator.SetStyle(id);
                }, "cc-segment-btn");
                btn.name = "cc-style-" + id;
                _chromeRefresh.Add(() => btn.EnableInClassList("is-selected", creator != null && creator.Style == id));
                style.Add(btn);
            }
            if (LiteEdition.HasAnime) _topBar.Add(style); // the lite edition has one style

            _presetField = new DropdownField("PRESET") { name = "cc-preset" };
            _presetField.AddToClassList("cc-preset");
            _presetField.RegisterValueChangedCallback(_ => OnPresetPicked());
            _topBar.Add(_presetField);
            var steps = Div("cc-segment");
            foreach (var (text, step, stepName) in new[] { ("<", -1, "prev"), (">", 1, "next") })
            {
                var b = Btn(text, () => { if (creator != null) creator.StepPreset(step); }, "cc-step");
                b.name = "cc-preset-" + stepName;
                steps.Add(b);
            }
            _topBar.Add(steps);
            var browse = Btn("BROWSE", () => SetPresetBrowserOpen(true), "cc-lipsync");
            browse.name = "cc-preset-browse";
            browse.tooltip = "Search every preset by name, role or neighborhood (B)";
            _topBar.Add(browse);
            _chromeRefresh.Add(RefreshPresetChoices);

            if (CharacterCreatorController.HasPhotoMatch)
            {
                _matchPhotoButton = Btn("MATCH PHOTO", OpenPhotoMatchModal, "cc-lipsync");
                _matchPhotoButton.name = "cc-match-photo";
                _matchPhotoButton.tooltip = "Create a character from a face photo (Headshot / Photo Match)";
                _topBar.Add(_matchPhotoButton);
            }

            _lipSyncButton = Btn("TEST LIP SYNC", ToggleLipSync, "cc-lipsync");
            _lipSyncButton.name = "cc-lipsync";
            _topBar.Add(_lipSyncButton);
            _chromeRefresh.Add(RefreshLipSyncButton);

            _topBar.Add(Btn("HIDE UI", () => SetHidden(true), "cc-hide"));
            if (CharacterCreatorController.ExitHandler != null)
            {
                var exit = Btn("BACK TO GAME", ExitToGame, "cc-hide");
                exit.name = "cc-exit";
                exit.tooltip = "Leave the creator";
                _topBar.Add(exit);
            }
            _viewport.Add(_topBar);
        }

        void BuildBottomBar()
        {
            _bottomBar = Div("cc-bottombar", true);
            var studioRow = Div("cc-studio-row", true);
            if (studioLighting != null)
            {
                var lights = Div("cc-shots");
                lights.AddToClassList("cc-shots--compact");
                foreach (var (id, label) in StudioLightingController.Presets)
                {
                    string presetId = id;
                    var b = Btn(label.ToUpperInvariant(), () => studioLighting.Apply(presetId), "cc-shot");
                    b.AddToClassList("cc-shot--compact");
                    b.name = "cc-light-" + presetId;
                    lights.Add(b);
                    _lightButtons.Add((presetId, b));
                }
                studioRow.Add(lights);
            }
            var actions = Div("cc-shots");
            actions.AddToClassList("cc-shots--compact");
            _expressionButton = Btn("EXPR: NEUTRAL", () => { if (creator != null) creator.CycleExpression(); }, "cc-shot");
            _expressionButton.AddToClassList("cc-shot--compact");
            _expressionButton.name = "cc-expression";
            _expressionButton.tooltip = "Preview facial expressions without changing the saved recipe";
            actions.Add(_expressionButton);
            _spinButton = Btn("SPIN", () => { if (studioCamera != null) studioCamera.SetAutoSpin(!studioCamera.autoSpin); }, "cc-shot");
            _spinButton.AddToClassList("cc-shot--compact");
            _spinButton.name = "cc-spin";
            _spinButton.tooltip = "Toggle slow turntable rotation";
            actions.Add(_spinButton);
            var photo = Btn("PHOTO", () => TakePhoto(), "cc-shot");
            photo.AddToClassList("cc-shot--compact");
            photo.name = "cc-photo";
            photo.tooltip = "Save a picture of the character without the UI (P)";
            actions.Add(photo);
            studioRow.Add(actions);
            _bottomBar.Add(studioRow);

            // motion preview: the character moves in place (only when the scene has clips: a game project's copy has none)
            _motionButtons.Clear();
            _motionSpeedButton = null;
            var motions = creator != null ? creator.Motions : null;
            if (motions != null && motions.Count > 0)
            {
                var motionRow = Div("cc-studio-row", true);
                motionRow.name = "cc-motion-row";
                var moves = Div("cc-shots");
                moves.AddToClassList("cc-shots--compact");
                void AddMove(string id, string label, string tip)
                {
                    var b = Btn(label.ToUpperInvariant(), () => { if (creator != null) creator.SetMotion(id); }, "cc-shot");
                    b.AddToClassList("cc-shot--compact");
                    b.name = "cc-motion-" + (id.Length == 0 ? "still" : id);
                    b.tooltip = tip;
                    moves.Add(b);
                    _motionButtons.Add((id, b));
                }
                AddMove("", "Still", "Stand in the creator's pose (M cycles the moves)");
                foreach (var m in motions) AddMove(m.id, m.label, $"{m.label} in place: clothes and hair in motion (M cycles the moves)");
                motionRow.Add(moves);
                var speed = Div("cc-shots");
                speed.AddToClassList("cc-shots--compact");
                _motionSpeedButton = Btn("SPEED 1X", () => { if (creator != null) creator.CycleMotionSpeed(); }, "cc-shot");
                _motionSpeedButton.AddToClassList("cc-shot--compact");
                _motionSpeedButton.name = "cc-motion-speed";
                _motionSpeedButton.tooltip = "Slow motion: 1x, 0.5x, 0.25x (Shift+M)";
                speed.Add(_motionSpeedButton);
                motionRow.Add(speed);
                _bottomBar.Add(motionRow);
            }

            var shots = Div("cc-shots");
            foreach (var s in StudioCameraController.Shots)
            {
                var shot = s.id;
                var b = Btn(s.label.ToUpperInvariant(), () => { if (studioCamera != null) studioCamera.GoTo(shot); }, "cc-shot");
                b.name = "cc-shot-" + shot;
                shots.Add(b);
                _shotButtons.Add((shot, b));
            }
            _bottomBar.Add(shots);
            var hint = Text("DRAG: ROTATE   |   SCROLL: ZOOM   |   RIGHT-DRAG: UP / DOWN   |   DOUBLE-CLICK SLIDER: RESET   |   F1: SHORTCUTS", "cc-hint");
            hint.pickingMode = PickingMode.Ignore;
            _bottomBar.Add(hint);
            _viewport.Add(_bottomBar);
            _chromeRefresh.Add(RefreshStudioControls);
        }

        void RefreshStudioControls()
        {
            if (studioLighting != null)
                foreach (var (id, b) in _lightButtons)
                    b.EnableInClassList("is-selected", studioLighting.CurrentPreset == id);
            if (_expressionButton != null && creator != null)
            {
                var expr = CreatorCatalog.ExpressionById(creator.ExpressionId);
                _expressionButton.text = "EXPR: " + expr.label.ToUpperInvariant();
                _expressionButton.EnableInClassList("is-selected", expr.id != "neutral");
            }
            if (_spinButton != null && studioCamera != null)
                _spinButton.EnableInClassList("is-selected", studioCamera.autoSpin);
            if (creator != null)
            {
                foreach (var (id, b) in _motionButtons)
                    b.EnableInClassList("is-selected", creator.MotionId == id);
                if (_motionSpeedButton != null)
                {
                    float sp = creator.MotionSpeed;
                    _motionSpeedButton.text = "SPEED " + (sp >= 0.999f ? "1X" : sp.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "X");
                    _motionSpeedButton.EnableInClassList("is-selected", sp < 0.999f);
                }
            }
            if (studioCamera != null)
                foreach (var (shot, b) in _shotButtons)
                    b.EnableInClassList("is-selected", studioCamera.ActiveShot == shot);
        }

        void SetHidden(bool hidden)
        {
            _hidden = hidden;
            var show = hidden ? DisplayStyle.None : DisplayStyle.Flex;
            if (_sidebar != null) _sidebar.style.display = show;
            if (_topBar != null) _topBar.style.display = show;
            if (_bottomBar != null) _bottomBar.style.display = show;
            if (_showUiButton != null) _showUiButton.style.display = hidden ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // ------------------------------------------------------------------ tabs

        public void SelectTab(int index, bool moveCamera = false)
        {
            if (_tabs == null) return;
            _tab = Mathf.Clamp(index, 0, _tabs.Length - 1);
            _searchDelay?.Pause(); // a search typed < 160 ms ago must not land on top of the tab just opened
            if (_search.Length > 0 || (_searchField != null && !string.IsNullOrEmpty(_searchField.value)))
            {
                _search = "";
                _searchDelay?.Pause();
                if (_searchField != null) _searchField.value = ""; // a real change, so the field shows its hint again (its callback is a no-op now)
            }
            for (int i = 0; i < _tabButtons.Count; i++) _tabButtons[i].EnableInClassList("is-selected", i == _tab);
            RebuildTab();
            if (_scroll != null) _scroll.scrollOffset = Vector2.zero;
            if (moveCamera && studioCamera != null) studioCamera.GoTo(_tabs[_tab].shot);
        }

        void RebuildTab()
        {
            if (_scroll == null || _tabs == null) return;
            _tabRefresh.Clear();
            _selectionRefresh.Clear();
            foreach (var t in _tabTextures) if (t != null) Destroy(t);
            _tabTextures.Clear();
            _scroll.Clear();
            if (creator == null || creator.Recipe == null || creator.Character == null)
            {
                _scroll.Add(Text(creator != null && creator.Problem != null ? creator.Problem : "Loading the character...", "cc-note"));
                return;
            }
            if (_search.Length > 0) BuildSearchResults(_scroll.contentContainer);
            else
            {
                TabTools(_scroll.contentContainer, _tabs[_tab]);
                _tabs[_tab].build(_scroll.contentContainer);
            }
            RefreshTab();
        }

        /// <summary>SHUFFLE / RESET at the top of a tab: a new random (or the preset's) nose, body, skin, hair or outfit, nothing else.</summary>
        void TabTools(VisualElement c, Tab tab)
        {
            var row = Div("cc-tab-tools");
            row.name = "cc-tab-tools";
            var shuffle = Btn("SHUFFLE", ShuffleCurrentTab, "cc-tool"); // the part is in the tooltip and the toast: five chips fit one row
            shuffle.name = "cc-tab-shuffle";
            shuffle.tooltip = $"Randomize only the {tab.partLabel} (Shift+R)";
            row.Add(shuffle);
            // the preset only counts while the body is still the preset's (ResetPart falls back to the defaults after a body switch)
            bool FromPreset() => creator.PresetIndex >= 0 && creator.PresetIndex < creator.Presets.Count &&
                                 creator.Presets[creator.PresetIndex].recipe.bodyType == creator.Recipe.bodyType;
            bool preset = FromPreset();
            var reset = Btn("RESET", () =>
            {
                bool fromPreset = FromPreset();
                string who = fromPreset ? creator.Presets[creator.PresetIndex].label : null;
                creator.ResetPart(tab.part, tab.shapes);
                Toast(fromPreset ? $"The {tab.partLabel} is back to {who}'s." : $"The {tab.partLabel} is back to the default.", "UNDO", DoUndo);
            }, "cc-tool");
            reset.name = "cc-tab-reset";
            reset.tooltip = preset ? $"Put the {tab.partLabel} back the way the preset has it" : $"Put the {tab.partLabel} back to the default";
            row.Add(reset);
            // LOCK: RANDOMIZE keeps this part (the four face tabs share one lock)
            string lockName = tab.part == CharacterCreatorController.Part.Face ? "face" : tab.partLabel;
            var lockChip = Btn("", null, "cc-tool");
            lockChip.name = "cc-tab-lock";
            lockChip.AddToClassList("cc-tool--lock");
            void PaintLock()
            {
                bool on = creator.IsLocked(tab.part);
                lockChip.text = on ? "LOCKED" : "LOCK";
                lockChip.EnableInClassList("is-selected", on);
                lockChip.tooltip = on ? $"RANDOMIZE keeps the {lockName}. Click to unlock." : $"Keep the {lockName} when you press RANDOMIZE";
            }
            lockChip.clicked += () =>
            {
                creator.SetLocked(tab.part, !creator.IsLocked(tab.part));
                PaintLock();
                Toast(creator.IsLocked(tab.part) ? $"RANDOMIZE keeps the {lockName} now" : $"RANDOMIZE changes the {lockName} again");
            };
            PaintLock();
            row.Insert(0, lockChip);
            // COPY / PASTE: the same part from one character onto another (load another preset in between)
            var copy = Btn("COPY", () =>
            {
                creator.CopyPartToClipboard(tab.part, tab.shapes);
                RebuildTab();
                Toast($"Copied {creator.Recipe.displayName}'s {tab.partLabel}. Load or make another character, then PASTE.");
            }, "cc-tool");
            copy.name = "cc-tab-copy";
            copy.tooltip = $"Copy this character's {tab.partLabel} to put on another character";
            row.Insert(1, copy);
            string from = creator.CopiedFrom(tab.part, tab.shapes);
            var paste = Btn("PASTE", () =>
            {
                if (!creator.PastePart()) return;
                Toast($"Put {from}'s {tab.partLabel} on {creator.Recipe.displayName}.", "UNDO", DoUndo);
            }, "cc-tool");
            paste.name = "cc-tab-paste";
            paste.SetEnabled(from != null);
            paste.tooltip = from != null ? $"Put {from}'s {tab.partLabel} on this character" : $"COPY a {tab.partLabel} first";
            row.Insert(2, paste);
            c.Add(row);
            if (tab.part == CharacterCreatorController.Part.Outfit) OutfitTools(c);
        }

        /// <summary>Clothing tab: the weather and the look random outfits are dressed for, new matching colors for what is worn, and a
        /// note when the outfit worn doesn't go together (winter coat with shorts, two camos, three loud colors).</summary>
        void OutfitTools(VisualElement c)
        {
            var box = Div("cc-outfit-tools");
            box.Add(Text("RANDOM OUTFITS ARE DRESSED FOR", "cc-subsection"));
            var seasons = Div("cc-grid");
            foreach (OutfitSeason season in Enum.GetValues(typeof(OutfitSeason)))
            {
                var s = season;
                var b = Btn(OutfitGenerator.Label(s), () =>
                {
                    creator.OutfitSeasonSetting = s;
                    RefreshTab();
                }, "cc-chip");
                b.name = "outfit-season-" + s.ToString().ToLowerInvariant();
                seasons.Add(b);
                _tabRefresh.Add(() => b.EnableInClassList("is-selected", creator.OutfitSeasonSetting == s));
            }
            box.Add(seasons);
            var vibes = Div("cc-grid");
            foreach (OutfitVibe vibe in Enum.GetValues(typeof(OutfitVibe)))
            {
                var v = vibe;
                var b = Btn(OutfitGenerator.Label(v), () =>
                {
                    creator.OutfitVibeSetting = v;
                    RefreshTab();
                }, "cc-chip");
                b.name = "outfit-vibe-" + v.ToString().ToLowerInvariant();
                vibes.Add(b);
                _tabRefresh.Add(() => b.EnableInClassList("is-selected", creator.OutfitVibeSetting == v));
            }
            box.Add(vibes);
            var recolor = Btn("SHUFFLE COLORS", () =>
            {
                creator.RecolorOutfit();
                RefreshTab();
                Toast("New colors that go together, same pieces.", "UNDO", DoUndo);
            }, "cc-tool");
            recolor.name = "outfit-recolor";
            recolor.tooltip = "Keep the pieces, pick new matching colorways (and one metal for the jewelry)";
            var recolorRow = Div("cc-tab-tools");
            recolorRow.Add(recolor);
            box.Add(recolorRow);
            var warning = Text("", "cc-warn");
            warning.name = "outfit-warning";
            box.Add(warning);
            _tabRefresh.Add(() =>
            {
                var problems = creator.OutfitProblems();
                warning.text = problems.Count == 0 ? "" : "Heads up: " + string.Join("; ", problems) + ".";
                warning.style.display = problems.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                recolor.SetEnabled(creator.Recipe != null && creator.Recipe.outfit.Count > 0);
            });
            c.Add(box);
        }

        void SetSearch(string text)
        {
            text = (text ?? "").Trim();
            if (text == _search) return;
            _search = text;
            for (int i = 0; i < _tabButtons.Count; i++) _tabButtons[i].EnableInClassList("is-selected", i == _tab && _search.Length == 0);
            RebuildTab();
            if (_scroll != null) _scroll.scrollOffset = Vector2.zero;
        }

        /// <summary>Search the sliders of every tab (empty: back to the current tab). Tests and tools use this.</summary>
        public void SetSearchText(string text)
        {
            _searchDelay?.Pause();
            SetSearch(text);
            if (_searchField != null) _searchField.value = text ?? ""; // its callback finds the search already set
        }

        void ClearSearch() => SetSearchText("");

        /// <summary>Every slider of the face, body, skin and hair tabs whose name (or its tab or section) holds all the search words,
        /// grouped by tab and section. The tabs are built off screen and the matching rows moved over, so the sliders behave exactly as
        /// they do in their tab (body limits, undo, live refresh).</summary>
        void BuildSearchResults(VisualElement c)
        {
            var words = _search.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var groups = new List<(string title, int tab, List<VisualElement> rows)>();
            for (int t = 0; t < _tabs.Length; t++)
            {
                if (_tabs[t].part == CharacterCreatorController.Part.Outfit) continue; // clothes are pieces, not sliders
                var scratch = new VisualElement();
                int keep = _tabRefresh.Count;
                _tabs[t].build(scratch);
                // the tab's own show / hide rules first (fades on a bald head, tips on styles without them, beard rows of other styles):
                // a row moved out of a hidden box came out shown
                for (int i = keep; i < _tabRefresh.Count; i++) _tabRefresh[i]();
                string tabTitle = _tabs[t].title.ToUpperInvariant();
                string section = "";
                foreach (var e in Flatten(scratch))
                {
                    if (e.ClassListContains("cc-section") && e is Label sl) section = sl.text;
                    if (!e.ClassListContains("cc-row")) continue;
                    if (HiddenIn(e, scratch)) continue;
                    var label = e.Q<Label>(className: "cc-row__label")?.text ?? "";
                    string hay = (label + " " + section + " " + _tabs[t].title).ToLowerInvariant();
                    if (!words.All(hay.Contains)) continue;
                    string title = tabTitle + (section.Length > 0 && section != tabTitle ? "  /  " + section : "");
                    int g = groups.FindIndex(x => x.title == title);
                    if (g < 0)
                    {
                        groups.Add((title, t, new List<VisualElement>()));
                        g = groups.Count - 1;
                    }
                    groups[g].rows.Add(e);
                }
            }
            int count = groups.Sum(g => g.rows.Count);
            var head = Div("cc-search-head");
            var summary = Text(count == 0 ? $"No sliders match \"{_search}\"." : $"{count} slider{(count == 1 ? "" : "s")} match \"{_search}\"", "cc-note");
            summary.name = "cc-search-summary";
            head.Add(summary);
            var clear = Btn("CLEAR", ClearSearch, "cc-tool");
            clear.name = "cc-search-clear";
            head.Add(clear);
            c.Add(head);
            foreach (var (title, tab, rows) in groups)
            {
                var section = Btn(title, () => SelectTab(tab, true), "cc-search-group");
                section.tooltip = "Open this tab";
                c.Add(section);
                foreach (var row in rows)
                {
                    row.RemoveFromHierarchy();
                    c.Add(row);
                }
            }
        }

        static bool HiddenIn(VisualElement e, VisualElement root)
        {
            for (var p = e; p != null && p != root; p = p.parent)
                if (p.style.display.keyword == StyleKeyword.Undefined && p.style.display.value == DisplayStyle.None) return true;
            return false;
        }

        static IEnumerable<VisualElement> Flatten(VisualElement root)
        {
            foreach (var child in root.Children().ToList())
            {
                yield return child;
                if (child.ClassListContains("cc-row")) continue;
                foreach (var e in Flatten(child)) yield return e;
            }
        }

        /// <summary>Read every control of the current tab back from the recipe.</summary>
        public void RefreshTab()
        {
            foreach (var r in _tabRefresh.ToArray()) r();
        }

        void RefreshChrome()
        {
            foreach (var r in _chromeRefresh) r();
        }

        /// <summary>Characters made from a photo: upload a photo in Editor Play Mode, and blend how much of the person's own
        /// face shape and skin sits on top of the sliders.</summary>
        void PhotoLikeness(VisualElement c)
        {
            bool hasMatch = CharacterCreatorController.HasPhotoMatch;
            if (!hasMatch && !creator.HasPersonalFace && !creator.HasPhotoSkin) return;
            c.Add(SectionTitle("Photo likeness"));
            if (hasMatch)
            {
                var open = Btn("Match face from a photo (Headshot)...", OpenPhotoMatchModal, "cc-wide");
                open.name = "photo-match-open";
                c.Add(open);
            }
            if (!creator.HasPersonalFace && !creator.HasPhotoSkin) return;
            var grid = Div("cc-grid");
            void Remove(string name, string label, Action take)
            {
                var b = Btn(label, () =>
                {
                    take();
                    RebuildTab();
                }, "cc-choice");
                b.name = name;
                grid.Add(b);
            }
            if (creator.HasPersonalFace)
            {
                var problem = creator.PersonalFaceProblem;
                if (problem != null) c.Add(Text(problem, "cc-note"));
                else AddSlider(c, "personal-strength", "Face shape", 0f, 1f, () => R.personalFace.strength, creator.SetPersonalStrength, Pct);
                Remove("personal-remove", "Remove the photo's face", creator.RemovePersonalFace);
            }
            if (creator.HasPhotoSkin)
            {
                AddSlider(c, "photo-skin", "Skin, brows and lips", 0f, 1f, () => R.photoSkin.strength, creator.SetPhotoSkin, Pct);
                Remove("photo-skin-remove", "Remove the photo's skin", creator.RemovePhotoSkin);
            }
            c.Add(grid);
        }

        /// <summary>Starting faces (MaleFaceTypes / FemaleFaceTypes), then fine-tune with the sliders below.</summary>
        void FaceTypes(VisualElement c)
        {
            if (R == null) return;
            var types = CreatorCatalog.FaceTypesFor(R.bodyType);
            if (types == null || types.Length == 0) return;
            c.Add(SectionTitle("Face type"));
            AddChoices(c, "facetype-", types.Select(t => (t.id, t.label)), creator.CurrentFaceType,
                id => creator.ApplyFaceType(CreatorCatalog.FaceTypeById(R.bodyType, id)));
        }

        void ShapeSections(VisualElement c, IEnumerable<CreatorCatalog.Section> sections)
        {
            foreach (var section in sections)
            {
                var defs = section.sliders.Where(d => d.AllShapes.Any(creator.HasShape)).ToList();
                if (defs.Count == 0) continue;
                c.Add(SectionTitle(section.title));
                foreach (var d in defs) ShapeSlider(c, d);
            }
        }

        void BuildHairlineSection(VisualElement c)
        {
            var box = Div("cc-face-hairline");
            box.name = "face-hairline-section";
            box.Add(SectionTitle("Hairline"));
            AddSlider(box, "face-hairline", "Hairline height  (low - high)", -1f, 1f, () => R.hair.hairline, v =>
            {
                creator.EditLook(r => r.hair.hairline = v, "hair:hairline");
                creator.RefreshHairStrands();
            }, v => (v >= 0f ? "+" : "") + Mathf.RoundToInt(v * 11f) + " mm", resetValue: 0f);
            box.Add(Text("HAIRLINE SHAPE", "cc-subsection"));
            AddChoices(box, "face-hairlineshape-", HairStyles.HairlineShapes,
                () => HairStyles.NormalizeHairlineShape(R.hair.hairlineShape),
                id =>
                {
                    creator.EditLook(r => r.hair.hairlineShape = id == HairStyles.HairlineNatural ? "" : id, "hair:hairlineShape");
                    creator.RefreshHairStrands();
                });
            c.Add(box);
            _tabRefresh.Add(() => box.style.display = R.hair.style == "bald" ? DisplayStyle.None : DisplayStyle.Flex);
        }

        void ShapeSlider(VisualElement c, CreatorCatalog.ShapeDef d)
        {
            if (d.IsPair)
            {
                // one two-sided slider: below 0 the negative shape (narrow), above 0 the positive one (wide)
                AddSlider(c, "shape-" + d.Key, d.label, -d.negMax, d.max,
                    () => creator.GetShape(d.Key) - d.negShapes.Max(creator.GetShape),
                    v => creator.SetSliderShapes(d, v),
                    Signed, resetValue: 0f);
                return;
            }
            AddSlider(c, "shape-" + d.Key, d.label, 0f, d.max,
                () => creator.GetShape(d.Key),
                v => creator.SetSliderShapes(d, v),
                Pct, resetValue: 0f);
        }

        void SkinTab(VisualElement c)
        {
            c.Add(SectionTitle("Skin"));
            Action repaintUndertone = null;
            AddSlider(c, "look-skinTone", "Skin tone", 0f, 1f, () => R.skinTone, v =>
            {
                creator.EditLook(r => r.skinTone = v, "look:skinTone");
                repaintUndertone?.Invoke();
            }, Pct, t => SkinToneModel.ToneSRGB(t), resetValue: 0.72f);
            var tones = ToneStops.Select((t, i) => (i.ToString(), SkinToneModel.ToneSRGB(t))).ToList();
            AddSwatches(c, "tone-", tones,
                id => Mathf.Abs(ToneStops[int.Parse(id)] - R.skinTone) < 0.02f,
                id => creator.EditLook(r => r.skinTone = ToneStops[int.Parse(id)]));
            repaintUndertone = AddSlider(c, "look-undertone", "Undertone  (cool - warm)", -1f, 1f, () => R.undertone,
                v => creator.EditLook(r => r.undertone = v, "look:undertone"), Signed,
                u => SkinToneModel.Albedo(R.skinTone, u * 2f - 1f).gamma, resetValue: 0.3f).repaintGradient; // DefaultRecipe's
            _tabRefresh.Add(() => repaintUndertone?.Invoke()); // a tone swatch (not only the slider) changes the undertone's colors
            AddSlider(c, "look-oiliness", "Oiliness", 0f, 1f, () => R.oiliness, v => creator.EditLook(r => r.oiliness = v, "look:oiliness"), Pct, resetValue: 0.5f);
            AddSlider(c, "look-roughness", "Roughness  (dewy - matte)", -1f, 1f, () => R.roughness, v => creator.EditLook(r => r.roughness = v, "look:roughness"), Signed, resetValue: 0f);
            AddSlider(c, "look-redness", "Flush", 0f, 1f, () => R.redness, v => creator.EditLook(r => r.redness = v, "look:redness"), Pct, resetValue: 0.18f);
            AddSlider(c, "look-lipTint", "Lip tone  (lighter - deeper)", -1f, 1f, () => R.lipTint, v => creator.EditLook(r => r.lipTint = v, "look:lipTint"), Signed, resetValue: 0.1f);

            EyeColorSection(c);
            DecalSection(c);
        }

        // ------------------------------------------------------------------ tattoos, freckles, scars

        static readonly (string label, Func<SkinDecalLibrary.Entry, bool> shows)[] DecalFilters =
        {
            ("Face & neck ink", e => IsTattoo(e, DecalPlacements.Face, DecalPlacements.NeckArea)),
            ("Chest & back ink", e => IsTattoo(e, DecalPlacements.Torso)),
            ("Arm & hand ink", e => IsTattoo(e, DecalPlacements.Arms, DecalPlacements.Legs)),
            ("Freckles & moles", e => e.kind == SkinDecalLibrary.Kind.Freckles || e.kind == SkinDecalLibrary.Kind.BeautyMark),
            ("Scars", e => e.kind == SkinDecalLibrary.Kind.Scar),
            ("Age lines", e => e.kind == SkinDecalLibrary.Kind.Aging),
        };

        static bool IsTattoo(SkinDecalLibrary.Entry e, params string[] areas)
        {
            var spot = DecalPlacements.Find(e.placement);
            return e.kind == SkinDecalLibrary.Kind.Tattoo && spot != null && areas.Contains(spot.area);
        }

        void DecalSection(VisualElement c)
        {
            c.Add(SectionTitle("Tattoos & marks"));
            var lib = creator.Decals;
            if (lib == null || lib.entries.Count == 0)
            {
                c.Add(Text("No skin decals in the project yet (Slop Creator > Rebuild Characters).", "cc-note"));
                return;
            }
            var filters = Div("cc-grid");
            var filterButtons = new List<Button>();
            var grid = Div("cc-grid");
            var worn = Div("cc-worn");
            worn.name = "decal-worn";
            for (int i = 0; i < DecalFilters.Length; i++)
            {
                int index = i;
                var b = Btn(DecalFilters[i].label, () =>
                {
                    _decalFilter = index;
                    FillDecals(lib, filterButtons, grid, worn);
                }, "cc-chip");
                b.name = "decal-filter-" + i;
                filters.Add(b);
                filterButtons.Add(b);
            }
            c.Add(filters);
            c.Add(grid);
            c.Add(worn);
            _tabRefresh.Add(() => FillDecals(lib, filterButtons, grid, worn));
        }

        void FillDecals(SkinDecalLibrary lib, List<Button> filterButtons, VisualElement grid, VisualElement worn)
        {
            for (int i = 0; i < filterButtons.Count; i++) filterButtons[i].EnableInClassList("is-selected", i == _decalFilter);
            grid.Clear();
            // the tiles are skin: the character's own tone, kept light enough to read black ink on
            var skin = SkinToneModel.ToneSRGB(Mathf.Min(R.skinTone, 0.38f));
            foreach (var e in lib.entries.Where(DecalFilters[_decalFilter].shows))
            {
                var tile = ThumbButton("decal-" + e.id, e.label, e.albedo, () =>
                {
                    if (creator.HasDecal(e.id)) creator.RemoveDecal(e.id);
                    else
                    {
                        var added = creator.AddDecal(e.id);
                        _decalPicked = e.id;
                        var spot = added != null ? DecalPlacements.Find(added.placement) : null;
                        if (spot != null && studioCamera != null) studioCamera.LookAt(spot.view);
                    }
                    FillDecals(lib, filterButtons, grid, worn);
                });
                tile.AddToClassList("cc-thumb--decal");
                tile.Q("thumb").style.backgroundColor = skin;
                tile.EnableInClassList("is-selected", creator.HasDecal(e.id));
                grid.Add(tile);
            }
            FillWorn(lib, worn, () => FillDecals(lib, filterButtons, grid, worn));
        }

        /// <summary>What the character wears, and the controls of the picked one.</summary>
        void FillWorn(SkinDecalLibrary lib, VisualElement worn, Action refresh)
        {
            worn.Clear();
            if (R.decals.Count == 0)
            {
                worn.Add(Text("Nothing on the skin yet. Pick a design above.", "cc-note"));
                return;
            }
            worn.Add(Text("ON THE SKIN", "cc-subsection"));
            var picked = R.decals.FirstOrDefault(d => d.id == _decalPicked) ?? R.decals[R.decals.Count - 1];
            var chips = Div("cc-grid");
            foreach (var d in R.decals)
            {
                var entry = lib.Find(d.id);
                var chip = Btn(entry != null ? entry.label : d.id, () =>
                {
                    _decalPicked = d.id;
                    var spot = DecalPlacements.Find(d.placement);
                    if (spot != null && studioCamera != null) studioCamera.LookAt(spot.view);
                    FillWorn(lib, worn, refresh);
                }, "cc-choice");
                chip.name = "worn-" + d.id;
                chip.EnableInClassList("is-selected", d == picked);
                chips.Add(chip);
            }
            worn.Add(chips);

            var place = new DropdownField("SPOT") { name = "decal-spot" };
            place.AddToClassList("cc-preset");
            place.choices = DecalPlacements.All.Select(p => p.label).ToList();
            string current = string.IsNullOrEmpty(picked.placement) ? lib.Find(picked.id)?.placement : picked.placement;
            place.SetValueWithoutNotify(DecalPlacements.Find(current)?.label ?? "");
            place.RegisterValueChangedCallback(e =>
            {
                var spot = DecalPlacements.All.FirstOrDefault(p => p.label == e.newValue);
                if (spot == null) return;
                creator.EditDecal(picked, d =>
                {
                    d.placement = spot.id;
                    d.x = d.y = 0f;
                });
                if (studioCamera != null) studioCamera.LookAt(spot.view);
                FillWorn(lib, worn, refresh); // the move sliders went back to 0 with the new spot: show it (they kept the old offsets)
            });
            worn.Add(place);
            int keep = _tabRefresh.Count; // these sliders belong to the picked decal: they are read once, not on every tab refresh
            AddSlider(worn, "decal-size", "Size", 0.5f, 2f, () => picked.scale, v => creator.EditDecal(picked, d => d.scale = v, "decal:size"), Pct, resetValue: 1f);
            AddSlider(worn, "decal-strength", "Strength", 0.1f, 1.2f, () => picked.opacity, v => creator.EditDecal(picked, d => d.opacity = v, "decal:opacity"), Pct, resetValue: 1f);
            AddSlider(worn, "decal-turn", "Turn", -180f, 180f, () => picked.rotation, v => creator.EditDecal(picked, d => d.rotation = v, "decal:rot"), v => Mathf.RoundToInt(v) + " deg", resetValue: 0f);
            AddSlider(worn, "decal-x", "Move sideways", -8f, 8f, () => picked.x, v => creator.EditDecal(picked, d => d.x = v, "decal:x"), Cm, resetValue: 0f);
            AddSlider(worn, "decal-y", "Move up / down", -8f, 8f, () => picked.y, v => creator.EditDecal(picked, d => d.y = v, "decal:y"), Cm, resetValue: 0f);
            for (int i = keep; i < _tabRefresh.Count; i++) _tabRefresh[i]();
            _tabRefresh.RemoveRange(keep, _tabRefresh.Count - keep);
            var remove = Btn("REMOVE", () =>
            {
                creator.RemoveDecal(picked.id);
                refresh();
            }, "cc-wide");
            remove.name = "decal-remove";
            worn.Add(remove);
        }

        static string Cm(float v) => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " cm";

        void EyeColorSection(VisualElement c)
        {
            c.Add(SectionTitle("Eye color"));
            var eyes = creator.EyeColors();
            if (eyes.Count == 0)
            {
                c.Add(Text("No iris textures on this character.", "cc-note"));
                return;
            }
            var grid = Div("cc-grid");
            grid.AddToClassList("cc-grid--eyes");
            var buttons = new List<(Button button, string eye)>();
            foreach (var e in eyes)
            {
                // the name is the button's own text; the iris dot is an absolute child (a Button measures its text,
                // so laid-out children next to it squeeze the label into one letter per line)
                var b = Btn(CreatorCatalog.Humanize(e), () =>
                {
                    creator.EditLook(r => r.eyeColor = e);
                    RefreshTab();
                }, "cc-eye");
                b.name = "eye-" + e;
                var dot = Div("cc-eye__dot", true);
                dot.style.backgroundColor = CreatorCatalog.EyeChip(e);
                b.Add(dot);
                grid.Add(b);
                buttons.Add((b, e));
            }
            c.Add(grid);
            _tabRefresh.Add(() =>
            {
                foreach (var (b, e) in buttons) b.EnableInClassList("is-selected", R.eyeColor == e);
            });
        }

        void HairTab(VisualElement c)
        {
            c.Add(SectionTitle("Hairstyle"));
            // long braids, locs, twists and long hair: how it is worn (HairDrapes), shown while the style has more than one way
            var drapeBox = Div("cc-hair-drape");
            drapeBox.name = "hair-drape";
            drapeBox.Add(Text("WORN", "cc-subsection"));
            var drapeGrid = Div("cc-grid");
            var drapeButtons = new List<(Button b, string id)>();
            foreach (var (id, label) in HairDrapes.All)
            {
                string d = id;
                var b = Btn(label, () =>
                {
                    creator.SetHairDrape(d);
                    RefreshTab();
                }, "cc-choice");
                b.name = "hair-drape-" + d;
                drapeGrid.Add(b);
                drapeButtons.Add((b, d));
            }
            drapeBox.Add(drapeGrid);
            c.Add(drapeBox);
            _tabRefresh.Add(() =>
            {
                var have = creator.HairDrapesAvailable();
                drapeBox.style.display = have.Count > 1 ? DisplayStyle.Flex : DisplayStyle.None;
                string cur = creator.CurrentHairDrape();
                foreach (var (b, d) in drapeButtons)
                {
                    b.style.display = have.Contains(d) ? DisplayStyle.Flex : DisplayStyle.None;
                    b.EnableInClassList("is-selected", d == cur);
                }
            });
            var meshEntries = creator.MeshHairStyles().ToList();
            bool animeMode = ArtStyles.IsAnime(creator.Style);
            // Shonen anime sculpted hairstyles: placed right at the top of the tab when Anime style is active
            // (or while wearing one so the selected choice is always visible).
            var anime = HairStyles.AnimeStyles
                .Select(a => (a, entry: meshEntries.FirstOrDefault(e => e.style == a.id)))
                .Where(x => x.entry != null)
                .Select(x => (x.a.id, string.IsNullOrEmpty(x.entry.label) || x.entry.label == x.a.id ? x.a.label : x.entry.label))
                .ToList();
            foreach (var extra in meshEntries.Where(e => HairStyles.IsAnimeStyle(e.style) && anime.All(a => a.id != e.style)))
                anime.Add((extra.style, string.IsNullOrEmpty(extra.label) ? CreatorCatalog.Humanize(extra.style) : extra.label));
            if (anime.Count > 0 && (animeMode || HairStyles.IsAnimeStyle(R.hair.style)))
            {
                c.Add(Text("SHONEN ANIME STYLES", "cc-subsection"));
                AddChoices(c, "hairstyle-", anime, () => R.hair.style, s => creator.SetHairStyle(s), "hair");
            }

            bool isMale = R.bodyType != "Female";
            c.Add(Text(isMale ? "FADES & LINE-UPS  (PAINTED ON THE SCALP)" : "SHORT  (PAINTED ON THE SCALP)", "cc-subsection"));
            // a recipe may ask for a 3D short cut that is not imported for this body yet: highlight its painted stand-in
            string ShownStyle() => HairStyles.TryGetShortCut(R.hair.style, out var cut) && meshEntries.All(e => e.style != cut.id)
                ? cut.standIn
                : R.hair.style;
            AddChoices(c, "hairstyle-", CreatorCatalog.PaintedStyles.Select(p => (p.id, p.label)), ShownStyle, s => creator.SetHairStyle(s), "hair");
            // 3D short cuts (buzz fade, 3D 360 waves, short crop) sit with the short styles once they are imported;
            // always disambiguate labels that collide with the painted styles above (e.g. "360 waves" -> "360 waves (3D)")
            var paintedLabels = new HashSet<string>(CreatorCatalog.PaintedStyles.Select(p => p.label), StringComparer.OrdinalIgnoreCase);
            var shortCuts = HairStyles.ShortCuts
                .Select(cut => (cut, entry: meshEntries.FirstOrDefault(e => e.style == cut.id)))
                .Where(x => x.entry != null)
                .Select(x => (x.cut.id, string.IsNullOrEmpty(x.entry.label) || x.entry.label == x.cut.id || paintedLabels.Contains(x.entry.label)
                    ? x.cut.label : x.entry.label))
                .ToList();
            if (shortCuts.Count > 0)
            {
                c.Add(Text("SHORT  (3D)", "cc-subsection"));
                AddChoices(c, "hairstyle-", shortCuts, () => R.hair.style, s => creator.SetHairStyle(s), "hair");
            }
            // Men's fade profile, razor hard part and shaved side designs right under Fades & Line-Ups
            if (isMale)
            {
                var fadeExtras = Div("cc-scalp-extras");
                fadeExtras.Add(Text("FADE PROFILE", "cc-subsection"));
                AddChoices(fadeExtras, "hair-fadeshape-", HairStyles.FadeShapes, () => HairStyles.NormalizeFadeShape(R.hair.fadeShape),
                    id => creator.EditLook(r => r.hair.fadeShape = id == HairStyles.FadeEven ? "" : id, "hair:fadeShape"));
                fadeExtras.Add(Text("HARD PART", "cc-subsection"));
                AddChoices(fadeExtras, "hair-hardpart-", HairStyles.HardParts, () => HairStyles.NormalizeHardPart(R.hair.hardPart),
                    id => creator.EditLook(r => r.hair.hardPart = id == HairStyles.PartNone ? "" : id, "hair:hardPart"));
                fadeExtras.Add(Text("SHAVED DESIGN", "cc-subsection"));
                AddChoices(fadeExtras, "hair-design-", HairStyles.HairDesigns, () => HairStyles.NormalizeDesign(R.hair.design),
                    id => creator.EditLook(r => r.hair.design = id == HairStyles.DesignNone ? "" : id, "hair:design"));
                c.Add(fadeExtras);
                _tabRefresh.Add(() => fadeExtras.style.display = R.hair.style == "bald" ? DisplayStyle.None : DisplayStyle.Flex);
            }
            // volume styles in groups (2026-12-01: ~45 styles in one grid was a wall of buttons): braids & twists, locs, natural & curly,
            // straight & wavy, updos, tapered cuts (HairStyles.Groups); anything not listed comes last
            var mesh = meshEntries.Where(e => !HairStyles.IsShortCut(e.style) && !HairStyles.IsAnimeStyle(e.style))
                .Select(e => (e.style, label: string.IsNullOrEmpty(e.label) ? CreatorCatalog.Humanize(e.style) : e.label, at: HairStyles.GroupOf(e.style)))
                .OrderBy(x => x.at.group).ThenBy(x => x.at.order).ThenBy(x => x.label).ToList();
            if (mesh.Count == 0)
            {
                c.Add(Text("VOLUME STYLES", "cc-subsection"));
                c.Add(Text("No hairstyle meshes imported for this body yet (tools\\build_characters.ps1).", "cc-note"));
            }
            foreach (var group in mesh.GroupBy(x => x.at.group))
            {
                c.Add(Text(group.Key < HairStyles.Groups.Length ? HairStyles.Groups[group.Key].title : "OTHER STYLES", "cc-subsection"));
                AddChoices(c, "hairstyle-", group.Select(x => (x.style, x.label)), () => R.hair.style, s => creator.SetHairStyle(s), "hair");
            }
            if (anime.Count > 0 && !animeMode && !HairStyles.IsAnimeStyle(R.hair.style))
            {
                c.Add(Text("ANIME STYLES  (BEST IN ANIME MODE)", "cc-subsection"));
                AddChoices(c, "hairstyle-", anime, () => R.hair.style, s => creator.SetHairStyle(s), "hair");
            }
            var partedNote = Text("Braids, cornrows, twists and knots keep their parts bare scalp: the painted hair below only adds faint new growth.", "cc-note");
            partedNote.name = "hair-parted-note";
            c.Add(partedNote);
            _tabRefresh.Add(() => partedNote.style.display = HairStyles.IsParted(R.hair.style) ? DisplayStyle.Flex : DisplayStyle.None);

            c.Add(SectionTitle("Scalp hair (painted)"));
            var baldNote = Text("Bald: pick a fade, waves, or volume style above to tune scalp hair.", "cc-note");
            baldNote.name = "hair-bald-note";
            c.Add(baldNote);
            var scalpSliders = Div("cc-scalp-sliders");
            AddSlider(scalpSliders, "hair-density", "Density", 0f, 1f, () => R.hair.density, v => creator.EditLook(r => r.hair.density = v, "hair:density"), Pct, resetValue: 1f);
            AddSlider(scalpSliders, "hair-fadeHeight", "Fade height", 0f, 1f, () => R.hair.fadeHeight, v => creator.EditLook(r => r.hair.fadeHeight = v, "hair:fadeH"), Pct, resetValue: 0.35f);
            AddSlider(scalpSliders, "hair-fadeMin", "Fade bottom  (skin - taper)", 0f, 1f, () => R.hair.fadeMin, v => creator.EditLook(r => r.hair.fadeMin = v, "hair:fadeMin"), Pct, resetValue: 0f);
            AddSlider(scalpSliders, "hair-waves", "360 waves", 0f, 1f, () => R.hair.waves, v => creator.EditLook(r => r.hair.waves = v, "hair:waves"), Pct, resetValue: 0f);
            AddSlider(scalpSliders, "hair-lineUp", "Line-up", 0f, 1f, () => R.hair.lineUp, v => creator.EditLook(r => r.hair.lineUp = v, "hair:lineUp"), Pct, resetValue: 0.9f);
            AddSlider(scalpSliders, "hair-hairline", "Hairline  (low - high)", -1f, 1f, () => R.hair.hairline, v =>
            {
                creator.EditLook(r => r.hair.hairline = v, "hair:hairline");
                creator.RefreshHairStrands();
            }, v => (v >= 0f ? "+" : "") + Mathf.RoundToInt(v * 11f) + " mm", resetValue: 0f);
            scalpSliders.Add(Text("HAIRLINE SHAPE", "cc-subsection"));
            AddChoices(scalpSliders, "hair-hairlineshape-", HairStyles.HairlineShapes,
                () => HairStyles.NormalizeHairlineShape(R.hair.hairlineShape),
                id =>
                {
                    creator.EditLook(r => r.hair.hairlineShape = id == HairStyles.HairlineNatural ? "" : id, "hair:hairlineShape");
                    creator.RefreshHairStrands();
                });
            scalpSliders.Add(Text("BABY HAIRS & LAID EDGES", "cc-subsection"));
            AddChoices(scalpSliders, "hair-edges-", HairStrandSystem.EdgesChoices, () => creator.CurrentHairEdges(),
                id => { creator.SetHairEdges(id); RefreshTab(); });
            c.Add(scalpSliders);
            _tabRefresh.Add(() =>
            {
                bool bald = R.hair.style == "bald";
                baldNote.style.display = bald ? DisplayStyle.Flex : DisplayStyle.None;
                scalpSliders.style.display = bald ? DisplayStyle.None : DisplayStyle.Flex;
            });

            // Revertable individual-strand hair rendering, laid edges / baby hairs, and 3D flyaways
            var strandBox = Div("cc-strand-hair");
            strandBox.name = "hair-strands";
            strandBox.Add(SectionTitle("Hair strands & details"));
            strandBox.Add(Text("HAIR ENGINE  (REVERTABLE)", "cc-subsection"));
            AddChoices(strandBox, "hair-strandmode-", HairStrandSystem.ModeChoices, () => creator.CurrentHairStrandMode(),
                id => { creator.SetHairStrandMode(id); RefreshTab(); });
            var detailControls = Div("cc-strand-details");
            AddSlider(detailControls, "hair-flyaways", "Flyaways", 0f, 1f, () => creator.CurrentHairFlyaways(),
                v => creator.SetHairFlyaways(v), Pct, resetValue: HairStrandSystem.DefaultFlyaways);
            strandBox.Add(detailControls);
            c.Add(strandBox);
            _tabRefresh.Add(() =>
            {
                bool bald = R.hair.style == "bald";
                strandBox.style.display = bald ? DisplayStyle.None : DisplayStyle.Flex;
                detailControls.style.display = creator.CurrentHairStrandMode() == HairStrandSystem.ModeLegacy
                    ? DisplayStyle.None : DisplayStyle.Flex;
            });

            c.Add(SectionTitle("Hair color"));
            if (animeMode)
            {
                c.Add(Text("ANIME PALETTE", "cc-subsection"));
                var animeSwatches = CreatorCatalog.AnimeHairColors.Select(sw => (sw.hex, CreatorCatalog.FromHex(sw.hex, Color.black))).ToList();
                AddSwatches(c, "haircolor-anime-", animeSwatches, hex => SameColor(hex, R.hair.color), hex => creator.EditLook(r => r.hair.color = hex, "hair:color"));
            }
            AddColorPicker(c, "haircolor", () => R.hair.color, hex => creator.EditLook(r => r.hair.color = hex, "hair:color"));

            // Dyed tips (hair.tipColor + hair.tipLength): shown for styles with real strands / fades
            var tipBox = Div("cc-dyed-tips");
            tipBox.Add(Text("DYED TIPS", "cc-subsection"));
            var tipNone = Btn("No dyed tips", () =>
            {
                creator.EditLook(r =>
                {
                    r.hair.tipColor = "";
                    r.hair.tipLength = 0f;
                }, "hair:tipClear");
                RefreshTab();
            }, "cc-chip");
            tipNone.name = "hairtip-none";
            tipBox.Add(tipNone);
            var tipSwatches = CreatorCatalog.DyedTipColors.Select(sw => (sw.hex, CreatorCatalog.FromHex(sw.hex, Color.white))).ToList();
            AddSwatches(tipBox, "hairtip-", tipSwatches, hex => R.hair.tipLength > 0.01f && SameColor(hex, R.hair.tipColor), hex =>
            {
                creator.EditLook(r =>
                {
                    r.hair.tipColor = hex;
                    if (r.hair.tipLength < 0.05f) r.hair.tipLength = 0.35f;
                }, "hair:tipColor");
                RefreshTab();
            });
            AddSlider(tipBox, "hair-tipLength", "Tip length", 0f, 0.85f, () => R.hair.tipLength, v => creator.EditLook(r =>
            {
                r.hair.tipLength = v;
                if (v > 0.01f && string.IsNullOrEmpty(r.hair.tipColor)) r.hair.tipColor = CreatorCatalog.DyedTipColors[0].hex;
            }, "hair:tipLength"), Pct, resetValue: 0f);
            c.Add(tipBox);
            _tabRefresh.Add(() =>
            {
                bool showTips = HairStyles.SupportsDyedTips(R.hair.style);
                tipBox.style.display = showTips ? DisplayStyle.Flex : DisplayStyle.None;
                tipNone.EnableInClassList("is-selected", R.hair.tipLength <= 0.01f || string.IsNullOrEmpty(R.hair.tipColor));
            });
            _selectionRefresh.Add(() => tipNone.EnableInClassList("is-selected", R.hair.tipLength <= 0.01f || string.IsNullOrEmpty(R.hair.tipColor)));

            if (R.bodyType == "Female") return; // women have no beard meshes and female recipes enforce none
            c.Add(SectionTitle("Facial hair"));
            // grouped (BeardStyles.Groups, 2026-12-07 work/beards/STATUS.md); the photo's own beard comes first
            if (creator.HasPhotoBeard)
                AddChoices(c, "beardstyle-", new[] { (PhotoBeard.Style, "From photo") }, () => BeardStyles.Resolve(R.beard), s => creator.SetBeardStyle(s), "beard");
            foreach (var group in BeardStyles.Groups)
            {
                var inGroup = BeardStyles.All.Where(s => s.group == group && LiteEdition.HasBeard(s.id)).ToList();
                if (inGroup.Count == 0) continue;
                c.Add(Text(group, "cc-subsection"));
                AddChoices(c, "beardstyle-", inGroup.Select(s => (s.id, s.label)),
                    () => BeardStyles.Resolve(R.beard), s => creator.SetBeardStyle(s), "beard");
            }
            var models = BeardStyles.All.Where(s => creator.HasBeardModel(s.id)).Select(s => s.label).ToList();
            c.Add(Text(models.Count > 0
                ? "3D beard models: " + string.Join(", ", models) + ". Other styles are painted stubble + strand cards."
                : "Painted stubble + strand cards (3D beard models appear here once imported).", "cc-note"));
            AddSlider(c, "beard-density", "Beard density", 0f, 1f, () => R.beard.density, v => creator.EditLook(r => r.beard.density = v, "beard:density"), Pct, resetValue: 0f);
            VisualElement length = Div("beard-length-row"), zones = Div("beard-zones"); // a photo's beard has the photo's shape
            c.Add(length);
            c.Add(zones);
            if (creator.HasPhotoBeard) AddSlider(length, "beard-length", "Beard length", 0f, 2f, () => R.photoBeard.length, creator.SetPhotoBeardLength, Pct, resetValue: 1f);
            AddSlider(zones, "beard-mustache", "Mustache", 0f, 1f, () => R.beard.mustache, v => creator.EditLook(r => r.beard.mustache = v, "beard:mustache"), Pct, resetValue: 0f);
            AddSlider(zones, "beard-chin", "Chin / goatee", 0f, 1f, () => R.beard.chin, v => creator.EditLook(r => r.beard.chin = v, "beard:chin"), Pct, resetValue: 0f);
            AddSlider(zones, "beard-jaw", "Jaw & cheeks", 0f, 1f, () => R.beard.jaw, v => creator.EditLook(r => r.beard.jaw = v, "beard:jaw"), Pct, resetValue: 0f);
            _tabRefresh.Add(() =>
            {
                bool photo = creator.HasPhotoBeard && R.beard.style == PhotoBeard.Style;
                length.style.display = photo ? DisplayStyle.Flex : DisplayStyle.None;
                zones.style.display = photo ? DisplayStyle.None : DisplayStyle.Flex;
            });
            AddSlider(c, "beard-shadow", "5 o'clock shadow", 0f, 1f, () => R.beard.ResolveShadow(R.bodyType),
                v => creator.EditLook(r => r.beard.shadow = v, "beard:shadow"), Pct, resetValue: BeardSettings.AutoShadowMale);
            c.Add(Text("BEARD COLOR", "cc-subsection"));
            AddColorPicker(c, "beardcolor", () => R.beard.color, hex => creator.EditLook(r => r.beard.color = hex, "beard:color"));
            var match = Btn("MATCH HAIR COLOR", () =>
            {
                creator.EditLook(r => r.beard.color = r.hair.color);
                RefreshTab();
            }, "cc-wide");
            match.name = "beard-match-hair";
            c.Add(match);
        }

        // ------------------------------------------------------------------ clothing

        const string NothingWorn = "none";

        static readonly (ClothingSlot slot, string title)[] ClothingSlots =
        {
            (ClothingSlot.Top, "Tops"), (ClothingSlot.Outerwear, "Outerwear"), (ClothingSlot.Bottom, "Bottoms"),
            (ClothingSlot.Footwear, "Shoes"), (ClothingSlot.Headwear, "Headwear"), (ClothingSlot.Eyewear, "Glasses"),
            (ClothingSlot.Neck, "Chains"), (ClothingSlot.Ears, "Earrings"), (ClothingSlot.Wrist, "Watches"),
            (ClothingSlot.Bracelet, "Bracelets"), (ClothingSlot.Rings, "Rings"), (ClothingSlot.Hands, "Gloves"),
            (ClothingSlot.Accessory, "Accessories"),
        };

        /// <summary>Button names: cloth-&lt;slot&gt;-&lt;item id&gt; (cloth-&lt;slot&gt;-none takes it off), colorways cloth-color-&lt;slot&gt;-&lt;slug&gt;.</summary>
        public static string ClothKey(ClothingSlot slot) => slot.ToString().ToLowerInvariant();

        void ClothingTab(VisualElement c)
        {
            var lib = creator.Clothing;
            if (lib == null || lib.items.Count == 0)
            {
                c.Add(Text("No wardrobe in the project yet (Slop Creator > Rebuild Characters builds it from the wardrobe blueprint).", "cc-note"));
                return;
            }
            var fits = lib.items.Where(i => i.Fits(R.bodyType)).ToList();
            int modelled = fits.Count(creator.HasClothingModel);
            if (modelled < fits.Count)
            {
                var status = Text(modelled == 0
                    ? "No clothing models for this body yet. Pieces can still be picked: the outfit is saved with the character and shows up once Blender exports the models."
                    : $"{modelled} of {fits.Count} pieces have a 3D model for this body. Dimmed pieces are saved with the outfit and show up once they are exported.",
                    "cc-note");
                status.name = "cloth-status";
                c.Add(status);
            }
            foreach (var (slot, title) in ClothingSlots)
            {
                var items = creator.ClothingFor(slot);
                if (items.Count == 0) continue;
                string key = ClothKey(slot);
                c.Add(SectionTitle(title));
                var choices = new List<(string id, string label)> { (NothingWorn, "None") };
                choices.AddRange(items.Select(i => (i.id, i.label)));
                AddChoices(c, $"cloth-{key}-", choices, () => creator.Worn(slot)?.id ?? NothingWorn, id =>
                {
                    if (id == NothingWorn) creator.TakeOff(slot);
                    else creator.Wear(id);
                });
                foreach (var item in items.Where(i => !creator.HasClothingModel(i)))
                {
                    var b = c.Q<Button>($"cloth-{key}-{item.id}");
                    if (b == null) continue;
                    b.AddToClassList("is-pending");
                    b.tooltip = "No 3D model for this body yet";
                }
                var colors = Div("cc-cloth-colors");
                colors.name = $"cloth-colors-{key}";
                c.Add(colors);
                _tabRefresh.Add(() => FillColorways(colors, slot));
            }
            var clear = Btn("TAKE EVERYTHING OFF", () =>
            {
                creator.ClearOutfit();
                RefreshTab();
            }, "cc-wide");
            clear.name = "cloth-clear";
            c.Add(clear);
        }

        /// <summary>The worn piece's colorways (rebuilt on every refresh: the piece changes with the choice above it).</summary>
        void FillColorways(VisualElement box, ClothingSlot slot)
        {
            box.Clear();
            var worn = creator.Worn(slot);
            var item = worn != null ? creator.Clothing?.Find(worn.id) : null;
            if (item == null || item.colorways.Count == 0)
            {
                box.style.display = DisplayStyle.None;
                return;
            }
            box.style.display = DisplayStyle.Flex;
            string key = ClothKey(slot);
            string current = item.colorways.Any(x => x.name == worn.colorway) ? worn.colorway : item.colorways[0].name;
            var colorLabel = Text("COLOR  " + current.ToUpperInvariant(), "cc-subsection");
            colorLabel.name = $"cloth-color-name-{key}";
            box.Add(colorLabel);
            var row = Div("cc-swatches");
            foreach (var cw in item.colorways)
            {
                string colorway = cw.name;
                var b = new Button(() =>
                {
                    creator.SetColorway(item.id, colorway);
                    RefreshTab();
                }) { name = $"cloth-color-{key}-{CreatorCatalog.Slug(colorway)}", tooltip = colorway };
                b.AddToClassList("cc-swatch");
                b.style.backgroundColor = cw.color; // sRGB, like every UI color
                b.EnableInClassList("is-selected", colorway == current);
                row.Add(b);
            }
            box.Add(row);
            if (creator.HasSock(item.id))
            {
                // shoes that come with a crew sock: its colour, per shoe (cloth-sock-<slot>-<slug>)
                string sock = worn.sock ?? "";
                var sockName = CreatorCatalog.SockColors.FirstOrDefault(x => x.hex == sock).label ?? "Custom";
                var sockLabel = Text("SOCKS  " + sockName.ToUpperInvariant(), "cc-subsection");
                sockLabel.name = $"cloth-sock-name-{key}";
                box.Add(sockLabel);
                var socks = Div("cc-swatches");
                foreach (var (label, hex) in CreatorCatalog.SockColors)
                {
                    string h = hex;
                    var b = new Button(() =>
                    {
                        creator.SetSockColor(item.id, h);
                        RefreshTab();
                    }) { name = $"cloth-sock-{key}-{CreatorCatalog.Slug(label)}", tooltip = label };
                    b.AddToClassList("cc-swatch");
                    b.style.backgroundColor = ColorUtility.TryParseHtmlString(string.IsNullOrEmpty(h) ? "#EDEDEA" : h, out var sc) ? sc : Color.white;
                    b.EnableInClassList("is-selected", h == sock);
                    socks.Add(b);
                }
                box.Add(socks);
                // sock styles (2026-11-28): crew / striped / no-show (cloth-sockstyle-<slot>-<slug>), then the stripe colour when striped
                string style = worn.sockStyle ?? "";
                var styles = Div("cc-grid");
                foreach (var (label, sid) in CreatorCatalog.SockStyles)
                {
                    string s = sid;
                    var b = new Button(() =>
                    {
                        creator.SetSockStyle(item.id, s);
                        RefreshTab();
                    }) { text = label.ToUpperInvariant(), name = $"cloth-sockstyle-{key}-{CreatorCatalog.Slug(label)}" };
                    b.AddToClassList("cc-chip");
                    b.EnableInClassList("is-selected", s == style);
                    styles.Add(b);
                }
                box.Add(styles);
                if (style == "striped")
                {
                    string stripe = string.IsNullOrEmpty(worn.sockStripe) ? CreatorCatalog.DefaultSockStripe : worn.sockStripe;
                    // the white swatch stores a real white ("#EDEDEA", below) where the catalog's white is "" (= the sock's own white)
                    var stripeName = CreatorCatalog.SockColors.FirstOrDefault(x => (string.IsNullOrEmpty(x.hex) ? "#EDEDEA" : x.hex) == stripe).label ?? "Custom";
                    var stripeLabel = Text("STRIPES  " + stripeName.ToUpperInvariant(), "cc-subsection");
                    stripeLabel.name = $"cloth-sockstripe-name-{key}";
                    box.Add(stripeLabel);
                    var stripes = Div("cc-swatches");
                    foreach (var (label, hex) in CreatorCatalog.SockColors)
                    {
                        string h = string.IsNullOrEmpty(hex) ? "#EDEDEA" : hex;   // the white swatch = a real white stripe
                        var b = new Button(() =>
                        {
                            creator.SetSockStripe(item.id, h);
                            RefreshTab();
                        }) { name = $"cloth-sockstripe-{key}-{CreatorCatalog.Slug(label)}", tooltip = label };
                        b.AddToClassList("cc-swatch");
                        b.style.backgroundColor = ColorUtility.TryParseHtmlString(h, out var stc) ? stc : Color.white;
                        b.EnableInClassList("is-selected", h == stripe);
                        stripes.Add(b);
                    }
                    box.Add(stripes);
                }
            }
            var fits = item.AvailableFits(R.bodyType).ToArray();
            if (fits.Length > 1)
            {
                var selected = item.HasFit(R.bodyType, worn.fit) ? worn.fit : item.defaultFit;
                box.Add(Text("FIT", "cc-subsection"));
                var grid = Div("cc-grid");
                foreach (string fit in fits)
                {
                    var b = Btn(char.ToUpperInvariant(fit[0]) + fit.Substring(1), () =>
                    {
                        creator.SetClothingFit(item.id, fit);
                        RefreshTab();
                    }, "cc-choice");
                    b.name = $"cloth-fit-{key}-{fit}";
                    b.EnableInClassList("is-selected", fit == selected);
                    grid.Add(b);
                }
                box.Add(grid);
            }
        }

        /// <summary>Body: one of four builds (CreatorCatalog.BodyTypes), then fine-tune it. The build sliders stop where a body would
        /// stop looking real (CreatorCatalog.BodyRoom), and the picked build follows the sliders.</summary>
        void BodyTab(VisualElement c)
        {
            c.Add(SectionTitle("Build"));
            AddChoices(c, "bodytype-", CreatorCatalog.BodyTypes.Select(b => (b.id, b.label)), creator.CurrentBodyType,
                id => creator.ApplyBodyType(CreatorCatalog.BodyTypeById(id)));
            c.Add(Text("Pick a build, then fine-tune it: how heavy, how skinny, how muscular. The sliders stop where a real body would.", "cc-note"));
            c.Add(SectionTitle("Height"));
            AddSlider(c, "body-height", "Height", CharacterRecipeApplier.MinHeight, CharacterRecipeApplier.MaxHeight,
                () => R.heightScale <= 0f ? 1f : R.heightScale, v => creator.SetHeight(v), HeightText, resetValue: 1f);
            var have = new HashSet<string>(creator.BodyShapes());
            var shown = new HashSet<string>();
            foreach (var (title, build) in new[] { ("Fine-tune the build", true), ("Figure", false) })
            {
                var defs = CreatorCatalog.Body.Where(d => CreatorCatalog.BodyTypeShapes.Contains(d.Key) == build && d.AllShapes.Any(have.Contains)).ToList();
                if (defs.Count == 0) continue;
                c.Add(SectionTitle(title));
                foreach (var d in defs)
                {
                    BodySlider(c, d);
                    shown.UnionWith(d.AllShapes);
                }
            }
            // body shapes a newer export has and the catalog doesn't know yet
            foreach (var shape in have.Where(s => !shown.Contains(s)))
                BodySlider(c, new CreatorCatalog.ShapeDef(CreatorCatalog.Humanize(shape), shape));
        }

        /// <summary>A body slider: held inside its realistic range given the other body sliders (the whole tab re-reads, so the slider
        /// shows where it stopped and the build buttons follow).</summary>
        void BodySlider(VisualElement c, CreatorCatalog.ShapeDef d)
        {
            // the realistic maximum on this body (men's wide hips stop lower)
            float max = d.shapes.Min(s => CreatorCatalog.BodyMax(s, R.bodyType));
            if (d.IsPair)
            {
                AddSlider(c, "shape-" + d.Key, d.label, -d.negShapes.Min(s => CreatorCatalog.BodyMax(s, R.bodyType)), max,
                    () => creator.GetShape(d.Key) - d.negShapes.Max(creator.GetShape),
                    v =>
                    {
                        creator.SetBodySlider(d, v);
                        RefreshTab();
                    },
                    Signed, resetValue: 0f);
                return;
            }
            AddSlider(c, "shape-" + d.Key, d.label, 0f, max,
                () => creator.GetShape(d.Key),
                v =>
                {
                    creator.SetBodySlider(d, v);
                    RefreshTab();
                },
                Pct, resetValue: 0f);
        }

        string HeightText(float scale)
        {
            float meters = creator.BaseHeight * scale;
            int inches = Mathf.RoundToInt(meters / 0.0254f);
            return $"{Mathf.RoundToInt(meters * 100f)} cm  {inches / 12}'{inches % 12}\"";
        }

        // ------------------------------------------------------------------ top bar actions

        void RefreshPresetChoices()
        {
            if (_presetField == null || creator == null) return;
            var choices = new List<string> { NewCharacterLabel };
            choices.AddRange(creator.Presets.Select(p => p.label));
            _presetField.choices = choices;
            int i = Mathf.Clamp(creator.PresetIndex + 1, 0, choices.Count - 1);
            _presetField.SetValueWithoutNotify(choices[i]);
        }

        void OnPresetPicked()
        {
            if (creator == null) return;
            int i = _presetField.index; // 0 = new character
            if (i <= 0) creator.NewCharacter(creator.Recipe != null ? creator.Recipe.bodyType : "Male");
            else creator.LoadPreset(i - 1);
        }

        void RefreshLipSyncButton()
        {
            if (_lipSyncButton == null) return;
            bool available = creator != null && creator.HasLipSync && creator.Character != null;
            bool playing = available && creator.IsLipSyncPlaying;
            _lipSyncButton.style.display = available ? DisplayStyle.Flex : DisplayStyle.None;
            _lipSyncButton.text = playing ? "STOP LIP SYNC" : "TEST LIP SYNC";
            _lipSyncButton.EnableInClassList("is-selected", playing);
        }

        void ToggleLipSync()
        {
            if (creator == null) return;
            if (creator.IsLipSyncPlaying) creator.StopLipSync();
            else if (creator.PlayLipSync())
            {
                if (studioCamera != null) studioCamera.GoTo(StudioShot.FaceCloseUp);
                var clip = creator.LipSyncClipForBody();
                if (clip != null && !string.IsNullOrEmpty(clip.transcript)) Toast("\"" + clip.transcript.Trim() + "\"");
            }
            RefreshLipSyncButton();
        }

        void SaveRecipe()
        {
            if (creator == null || creator.Recipe == null) return;
            if (_nameField != null && !string.IsNullOrWhiteSpace(_nameField.value)) creator.Recipe.displayName = _nameField.value.Trim();
            try
            {
                var path = creator.Save();
                var shown = path.Replace('\\', '/');
                int at = shown.IndexOf("Assets/", StringComparison.Ordinal);
                Toast("Saved " + (at >= 0 ? shown.Substring(at) : shown));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Toast("Could not save: " + e.Message);
            }
            RefreshChrome();
            RefreshDirty();
        }

        // Saves the recipe (like SAVE RECIPE) and makes it one of the player's characters in the game.
        void UseInGame(int slot)
        {
            if (creator == null || creator.Recipe == null) return;
            if (_nameField != null && !string.IsNullOrWhiteSpace(_nameField.value)) creator.Recipe.displayName = _nameField.value.Trim();
            try
            {
                creator.Save();
                var before = SlopCharacters.PlayerCharacter(slot);
                int playing = SlopCharacters.PlayerSlot;
                SlopCharacters.SetPlayerCharacter(creator.Recipe, slot);
                string who = $"{creator.Recipe.displayName} is your character {slot + 1}.";
                if (before == null || before.displayName == creator.Recipe.displayName) Toast(who);
                else Toast($"{who} It replaced {before.displayName}.", "UNDO", () =>
                {
                    SlopCharacters.SetPlayerCharacter(before, slot);
                    SlopCharacters.SelectPlayerCharacter(playing);
                    Toast($"{before.displayName} is your character {slot + 1} again.");
                    RefreshChrome();
                }, 10000);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Toast("Could not set the character: " + e.Message);
            }
            RefreshChrome();
        }

        // Back to the game that opened the creator. Nothing is lost without saving: the autosave offers it back next time.
        void ExitToGame()
        {
            if (creator != null && creator.HasUnsavedChanges)
                Toast($"{creator.Recipe.displayName} isn't saved yet.", "LEAVE ANYWAY", () => CharacterCreatorController.ExitHandler?.Invoke(), 8000);
            else CharacterCreatorController.ExitHandler?.Invoke();
        }

        // ------------------------------------------------------------------ sharing, photos, help, unsaved changes

        void CopyShareCode()
        {
            if (creator == null || creator.Recipe == null) return;
            var code = creator.ShareCode();
            GUIUtility.systemCopyBuffer = code;
            bool likeness = creator.HasPersonalFace || creator.HasPhotoSkin || creator.HasPhotoBeard;
            Toast($"Share code copied ({code.Length} characters)." + (likeness ? " The photo likeness is not in it." : " Paste it anywhere."));
        }

        void PasteShareCode()
        {
            if (creator == null) return;
            var text = GUIUtility.systemCopyBuffer;
            if (string.IsNullOrWhiteSpace(text))
            {
                Toast("The clipboard is empty: copy a share code first.");
                return;
            }
            if (creator.LoadShareCode(text)) Toast($"Loaded {creator.Recipe.displayName} from the share code. Save it to keep it.", "UNDO", DoUndo);
            else Toast("That is not a character share code.");
        }

        /// <summary>Folder the PHOTO button writes to: work/screenshots next to the project in the editor, else the player's data folder.</summary>
        public static string PhotoFolder
        {
            get
            {
                if (Application.isEditor)
                {
                    var work = Path.Combine(Directory.GetParent(Application.dataPath)!.Parent!.FullName, "work");
                    if (Directory.Exists(work)) return Path.Combine(work, "screenshots");
                }
                return Path.Combine(Application.persistentDataPath, "SlopCreator", "Photos");
            }
        }

        /// <summary>Render the studio camera on its own (no UI, character centered) at the screen's size and save it as a PNG.
        /// Returns the file, or null.</summary>
        public string TakePhoto(int width = 0, int height = 0, string file = null)
        {
            if (studioCamera == null || studioCamera.Camera == null) return null;
            int w = Mathf.Clamp(width > 0 ? width : Screen.width, 320, 3840), h = Mathf.Clamp(height > 0 ? height : Screen.height, 240, 2160);
            var cam = studioCamera.Camera;
            float inset = studioCamera.leftInset;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            Texture2D tex = null;
            var prevActive = RenderTexture.active;
            string path = null;
            var skinned = creator != null && creator.Character != null ? creator.Character.GetComponentsInChildren<SkinnedMeshRenderer>() : Array.Empty<SkinnedMeshRenderer>();
            var recalc = skinned.Select(r => r.forceMatrixRecalculationPerRender).ToArray();
            try
            {
                foreach (var smr in skinned) smr.forceMatrixRecalculationPerRender = true; // this frame's shapes and pose, not last frame's
                studioCamera.leftInset = 0f; // frame the character in the middle of the picture
                studioCamera.Settle();
                cam.targetTexture = rt;
                studioCamera.UpdateProjection(w / (float)h);
                if (creator != null) creator.RenderSettled(() => cam.Render());   // a running character: hair on its head
                else cam.Render();
                RenderTexture.active = rt;
                tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply(false);
                var dir = PhotoFolder;
                Directory.CreateDirectory(dir);
                string who = creator != null && creator.Recipe != null ? CreatorCatalog.Slug(creator.Recipe.displayName) : "character";
                path = file ?? Path.Combine(dir, $"{(string.IsNullOrEmpty(who) ? "character" : who)}_{DateTime.Now:yyyyMMdd_HHmmss}.png");
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Toast("Photo saved: " + path.Replace('\\', '/'));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Toast("Could not save the photo: " + e.Message);
                path = null;
            }
            finally
            {
                RenderTexture.active = prevActive;
                cam.targetTexture = null;
                studioCamera.leftInset = inset;
                studioCamera.Settle();
                for (int i = 0; i < skinned.Length; i++) if (skinned[i] != null) skinned[i].forceMatrixRecalculationPerRender = recalc[i];
                rt.Release();
                Destroy(rt);
                if (tex != null) Destroy(tex);
            }
            return path;
        }

        /// <summary>Every preset in a searchable list (name, role, neighborhood, age), men / women filter; click one to load it.</summary>
        void BuildPresetBrowser()
        {
            _presetModal = Div("cc-modal-backdrop");
            _presetModal.name = "cc-preset-browser";
            _presetModal.style.display = DisplayStyle.None;
            _presetModal.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target == _presetModal) SetPresetBrowserOpen(false);
            });
            var panel = Div("cc-modal");
            panel.AddToClassList("cc-presets");
            var head = Div("cc-modal__head");
            head.Add(Text("PRESETS", "cc-modal__title"));
            var close = Btn("X", () => SetPresetBrowserOpen(false), "cc-history-btn");
            close.name = "preset-browser-close";
            head.Add(close);
            panel.Add(head);
            _presetSearch = new TextField { name = "preset-search", maxLength = 40 };
            _presetSearch.AddToClassList("cc-name");
            _presetSearch.AddToClassList("cc-search");
            _presetSearch.textEdition.placeholder = "Name, role or neighborhood: barber, east side, 19...";
            _presetSearch.textEdition.hidePlaceholderOnFocus = true;
            _presetSearch.RegisterValueChangedCallback(_ => FillPresetList());
            _presetSearch.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Escape) { _escTakenFrame = Time.frameCount; SetPresetBrowserOpen(false); e.StopPropagation(); }
                else if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    var first = _presetList?.Q(className: "cc-preset-row");
                    if (first != null) LoadPresetFromBrowser((int)first.userData);
                    e.StopPropagation();
                }
            }, TrickleDown.TrickleDown);
            panel.Add(_presetSearch);
            var filters = Div("cc-grid");
            foreach (var (label, body) in new[] { ("Everyone", ""), ("Men", "Male"), ("Women", "Female") })
            {
                var b = Btn(label, () =>
                {
                    _presetBody = body;
                    FillPresetList();
                }, "cc-chip");
                b.name = "preset-filter-" + (body.Length == 0 ? "all" : body.ToLowerInvariant());
                b.userData = body;
                filters.Add(b);
            }
            panel.Add(filters);
            _presetCount = Text("", "cc-note");
            _presetCount.name = "preset-count";
            panel.Add(_presetCount);
            var scroll = new ScrollView(ScrollViewMode.Vertical) { name = "preset-scroll" };
            scroll.AddToClassList("cc-content");
            scroll.AddToClassList("cc-presets__scroll");
            _presetList = scroll.contentContainer;
            panel.Add(scroll);
            _presetModal.Add(panel);
            _root.Add(_presetModal);
        }

        public void SetPresetBrowserOpen(bool open)
        {
            if (_presetModal == null) return;
            _presetModal.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            if (!open) return;
            _presetModal.BringToFront();
            FillPresetList();
            _presetSearch?.schedule.Execute(() =>
            {
                _presetSearch.Focus();
                _presetSearch.SelectAll();
            });
        }

        /// <summary>Type into the preset browser's search (tests use this).</summary>
        public void SetPresetSearch(string text)
        {
            if (_presetSearch == null) return;
            _presetSearch.value = text ?? "";
            FillPresetList();
        }

        /// <summary>The preset rows the browser shows now (indexes into creator.Presets).</summary>
        public List<int> PresetBrowserRows() =>
            _presetList == null ? new List<int>() : _presetList.Query(className: "cc-preset-row").ToList().Select(b => (int)b.userData).ToList();

        void FillPresetList()
        {
            if (_presetList == null || creator == null) return;
            _presetList.Clear();
            foreach (var b in _presetModal.Query<Button>(className: "cc-chip").ToList())
                b.EnableInClassList("is-selected", (string)b.userData == _presetBody);
            var words = (_presetSearch?.value ?? "").ToLowerInvariant().Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
            int shown = 0;
            for (int i = 0; i < creator.Presets.Count; i++)
            {
                var p = creator.Presets[i];
                var r = p.recipe;
                if (_presetBody.Length > 0 && r.bodyType != _presetBody) continue;
                string hay = $"{p.label} {r.id} {r.archetype} {r.neighborhood} {r.age} {(r.bodyType == "Female" ? "woman women female" : "man men male")} {r.bio}".ToLowerInvariant();
                if (!words.All(hay.Contains)) continue;
                int index = i;
                // a clickable box, not a Button: a Button sizes itself by its own text and squeezes laid-out children
                var row = Div("cc-preset-row");
                row.AddManipulator(new Clickable(() => LoadPresetFromBrowser(index)));
                row.focusable = true; // the gamepad's d-pad walks the list, A loads
                row.RegisterCallback<NavigationSubmitEvent>(_ => LoadPresetFromBrowser(index));
                row.name = "preset-row-" + i;
                row.userData = i;
                row.EnableInClassList("is-selected", creator.PresetIndex == i);
                var name = Text(p.label, "cc-preset-row__name");
                name.pickingMode = PickingMode.Ignore;
                row.Add(name);
                var details = new List<string>();
                if (r.age > 0) details.Add(r.age.ToString());
                if (!string.IsNullOrEmpty(r.archetype)) details.Add(r.archetype);
                if (!string.IsNullOrEmpty(r.neighborhood)) details.Add(r.neighborhood);
                var info = Text((r.bodyType == "Female" ? "W" : "M") + (details.Count > 0 ? "  |  " + string.Join("  |  ", details) : ""), "cc-preset-row__info");
                info.pickingMode = PickingMode.Ignore;
                row.Add(info);
                _presetList.Add(row);
                shown++;
            }
            if (_presetCount != null)
                _presetCount.text = shown == creator.Presets.Count ? $"{shown} presets" : $"{shown} of {creator.Presets.Count} presets";
            if (shown == 0) _presetList.Add(Text("No preset matches. Try a role (barber, nurse) or a neighborhood.", "cc-note"));
        }

        void LoadPresetFromBrowser(int index)
        {
            if (creator == null || index < 0 || index >= creator.Presets.Count) return;
            SetPresetBrowserOpen(false);
            creator.LoadPreset(index);
            Toast("Loaded " + creator.Presets[index].label + ".", "UNDO", DoUndo);
        }

        void BuildHelpModal()
        {
            _helpModal = Div("cc-modal-backdrop");
            _helpModal.name = "cc-help";
            _helpModal.style.display = DisplayStyle.None;
            _helpModal.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target == _helpModal) SetHelpOpen(false); // a click outside the panel closes it
            });
            var panel = Div("cc-modal");
            panel.AddToClassList("cc-help");
            var head = Div("cc-modal__head");
            head.Add(Text("KEYBOARD SHORTCUTS", "cc-modal__title"));
            var close = Btn("X", () => SetHelpOpen(false), "cc-history-btn");
            close.name = "cc-help-close";
            head.Add(close);
            panel.Add(head);
            var rows = new ScrollView(ScrollViewMode.Vertical) { name = "cc-help-rows" };
            rows.AddToClassList("cc-help__rows");
            foreach (var (keys, action) in Shortcuts)
            {
                var row = Div("cc-help__row");
                row.Add(Text(keys, "cc-help__keys"));
                row.Add(Text(action, "cc-help__action"));
                rows.Add(row);
            }
            panel.Add(rows);
            panel.Add(Text("Shortcuts are off while you type in a text field.", "cc-note"));
            _helpModal.Add(panel);
            _root.Add(_helpModal);
        }

        public void SetHelpOpen(bool open)
        {
            if (_helpModal == null) return;
            _helpModal.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            if (open) _helpModal.BringToFront();
        }

        /// <summary>SAVE RECIPE shows a dot while the character has changes that are not saved.</summary>
        void RefreshDirty()
        {
            if (_saveButton == null || creator == null) return;
            bool dirty = creator.HasUnsavedChanges;
            if (dirty == _saveButton.ClassListContains("is-dirty")) return;
            _saveButton.text = dirty ? "SAVE RECIPE  *" : "SAVE RECIPE";
            _saveButton.EnableInClassList("is-dirty", dirty);
            _saveButton.tooltip = dirty ? "Unsaved changes: save the recipe (Ctrl+S)" : "Save the recipe (Ctrl+S)";
        }

        public void Toast(string text) => Toast(text, null, null);

        /// <summary>A message with a button (UNDO after a shuffle, RESTORE at start-up); it stays a little longer.</summary>
        public void Toast(string text, string actionLabel, Action action, int ms = 0)
        {
            if (_toast == null || _toastBox == null) return;
            _toast.text = text;
            bool hasAction = !string.IsNullOrEmpty(actionLabel) && action != null;
            _toastCallback = hasAction ? action : null;
            _toastAction.text = actionLabel ?? "";
            _toastAction.style.display = hasAction ? DisplayStyle.Flex : DisplayStyle.None;
            _toastBox.pickingMode = hasAction ? PickingMode.Position : PickingMode.Ignore;
            _toastBox.AddToClassList("is-visible");
            _toastBox.BringToFront();
            _toastHide?.Pause();
            _toastHide = _toastBox.schedule.Execute(HideToast).StartingIn(ms > 0 ? ms : hasAction ? 5000 : 2800);
        }

        /// <summary>The message on screen now ("" when none).</summary>
        public string ToastText => _toastBox != null && _toastBox.ClassListContains("is-visible") ? _toast.text : "";

        /// <summary>Press the toast's button (UNDO / RESTORE), if it has one. Tests and the gamepad use this.</summary>
        public bool PressToastAction()
        {
            if (_toastCallback == null || _toastAction == null || _toastAction.style.display == DisplayStyle.None) return false;
            var act = _toastCallback;
            HideToast();
            act();
            return true;
        }

        void HideToast()
        {
            _toastHide?.Pause();
            _toastCallback = null;
            if (_toastBox == null) return;
            _toastBox.RemoveFromClassList("is-visible");
            _toastBox.pickingMode = PickingMode.Ignore;
            if (_toastAction != null) _toastAction.style.display = DisplayStyle.None;
        }

        // ------------------------------------------------------------------ controls

        struct SliderHandle
        {
            public Slider slider;
            public Action repaintGradient;
        }

        SliderHandle AddSlider(VisualElement parent, string name, string label, float min, float max, Func<float> get,
            Action<float> set, Func<float, string> format, Func<float, Color> gradient = null, float? resetValue = null)
        {
            var row = Div("cc-row");
            row.Add(Div("cc-row__mark", true)); // shown by .is-changed
            var top = Div("cc-row__top");
            top.tooltip = resetValue.HasValue ? "Double-click to reset to " + format(Mathf.Clamp(resetValue.Value, min, max)) : "Double-click to reset";
            top.Add(Text(label, "cc-row__label"));
            var value = Text("", "cc-row__value");
            top.Add(value);
            row.Add(top);
            // click the number to type a value: the typed number is mapped back through the slider's own display (55 -> 0.55,
            // "186" cm -> a height scale, "+4" mm -> a hairline), fitted from how the ends of the range are shown
            value.AddToClassList("cc-row__value--edit");
            value.tooltip = "Click to type a value";
            Action repaint = null;
            if (gradient != null)
            {
                var tex = new Texture2D(96, 1, TextureFormat.RGBA32, false)
                {
                    name = "cc-gradient-" + name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                };
                _tabTextures.Add(tex);
                var strip = Div("cc-gradient", true);
                repaint = () =>
                {
                    for (int x = 0; x < tex.width; x++) tex.SetPixel(x, 0, gradient(x / (tex.width - 1f)));
                    tex.Apply(false);
                    strip.MarkDirtyRepaint();
                };
                repaint();
                strip.style.backgroundImage = new StyleBackground(tex);
                row.Add(strip);
            }
            var slider = new Slider(min, max) { name = name };
            slider.AddToClassList("cc-slider");
            if (min < 0f && max > 0f)
            {
                // subtle center zero tick mark on two-sided sliders
                var tick = Div("cc-slider__zero", true);
                tick.style.left = new Length((-min / (max - min)) * 100f, LengthUnit.Percent);
                slider.Add(tick);
            }
            float resetTo = resetValue ?? (min <= 0f && max >= 0f ? 0f : min);
            // rows with a known default show when they are off it (a small amber bar by the name): which sliders this face uses
            float tolerance = Mathf.Max(1e-3f, (max - min) * 0.005f);
            void Mark(float v)
            {
                if (resetValue.HasValue) row.EnableInClassList("is-changed", Mathf.Abs(v - Mathf.Clamp(resetTo, min, max)) > tolerance);
            }
            slider.RegisterValueChangedCallback(e =>
            {
                set(e.newValue);
                float kept = get();
                value.text = format(kept); // what the setter kept (body sliders stop at their realistic limit)
                Mark(kept);
                foreach (var r in _selectionRefresh.ToArray()) r();
            });
            top.RegisterCallback<MouseDownEvent>(e =>
            {
                if (e.clickCount != 2 || e.button != 0) return;
                slider.value = Mathf.Clamp(resetTo, min, max);
                e.StopPropagation();
            });
            row.Add(slider);
            parent.Add(row);
            value.RegisterCallback<MouseDownEvent>(e =>
            {
                if (e.button != 0) return;
                e.StopPropagation(); // not the row's double-click reset
                if (FirstNumber(format(min)) is not float a || FirstNumber(format(max)) is not float b || Mathf.Approximately(a, b)) return;
                var field = new TextField { name = name + "-type", maxLength = 12 };
                field.AddToClassList("cc-row__type");
                field.SetValueWithoutNotify(FirstNumber(format(slider.value))?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) ?? "");
                bool done = false;
                void Close(bool keep)
                {
                    if (done) return;
                    done = true;
                    if (keep && FirstNumber(field.value) is float typed)
                        slider.value = Mathf.Clamp(min + (typed - a) / (b - a) * (max - min), min, max);
                    field.RemoveFromHierarchy();
                    value.style.display = DisplayStyle.Flex;
                }
                field.RegisterCallback<KeyDownEvent>(k =>
                {
                    if (k.keyCode == KeyCode.Return || k.keyCode == KeyCode.KeypadEnter) { Close(true); k.StopPropagation(); }
                    else if (k.keyCode == KeyCode.Escape) { _escTakenFrame = Time.frameCount; Close(false); k.StopPropagation(); }
                }, TrickleDown.TrickleDown);
                field.RegisterCallback<FocusOutEvent>(_ => Close(true));
                value.style.display = DisplayStyle.None;
                top.Add(field);
                field.schedule.Execute(() =>
                {
                    field.Focus();
                    field.SelectAll();
                });
            });
            _tabRefresh.Add(() =>
            {
                float v = get();
                slider.SetValueWithoutNotify(v);
                value.text = format(v);
                Mark(v);
            });
            return new SliderHandle { slider = slider, repaintGradient = repaint };
        }

        /// <param name="thumbnails">"hair" or "beard": show the style's picture (StyleThumbnails) when there is one</param>
        void AddChoices(VisualElement parent, string namePrefix, IEnumerable<(string id, string label)> items, Func<string> selected, Action<string> pick,
            string thumbnails = null)
        {
            var grid = Div("cc-grid");
            var buttons = new List<(Button button, string id)>();
            foreach (var (id, label) in items)
            {
                void Pick()
                {
                    pick(id);
                    RefreshTab();
                }
                var image = thumbnails != null && creator.hairLibrary != null ? creator.hairLibrary.FindThumbnail(thumbnails, id, R.bodyType) : null;
                var b = image != null ? ThumbButton(namePrefix + id, label, image, Pick) : Btn(label, Pick, "cc-choice");
                b.name = namePrefix + id;
                grid.Add(b);
                buttons.Add((b, id));
            }
            parent.Add(grid);
            Action sel = () =>
            {
                var s = selected();
                foreach (var (b, id) in buttons) b.EnableInClassList("is-selected", id == s);
            };
            _tabRefresh.Add(sel);
            _selectionRefresh.Add(sel);
        }

        /// <summary>A picture with its name under it. The name is the button's own text, the picture an absolute child (a Button measures
        /// its text, so laid-out children squeeze the label).</summary>
        static Button ThumbButton(string name, string label, Texture2D image, Action onClick)
        {
            var b = Btn(label, onClick, "cc-thumb");
            b.name = name;
            b.tooltip = label;
            var picture = Div("cc-thumb__image", true);
            picture.name = "thumb";
            picture.style.backgroundImage = new StyleBackground(image);
            b.Add(picture);
            return b;
        }

        void AddSwatches(VisualElement parent, string namePrefix, IList<(string id, Color color)> items, Func<string, bool> isSelected, Action<string> pick)
        {
            var row = Div("cc-swatches");
            var buttons = new List<(Button button, string id)>();
            foreach (var (id, color) in items)
            {
                var b = new Button(() =>
                {
                    pick(id);
                    RefreshTab();
                }) { name = namePrefix + CreatorCatalog.Slug(id) };
                b.AddToClassList("cc-swatch");
                b.style.backgroundColor = color;
                row.Add(b);
                buttons.Add((b, id));
            }
            parent.Add(row);
            Action sel = () =>
            {
                foreach (var (b, id) in buttons) b.EnableInClassList("is-selected", isSelected(id));
            };
            _tabRefresh.Add(sel);
            _selectionRefresh.Add(sel);
        }

        /// <summary>Swatches for the usual hair colors plus hue / saturation / brightness sliders for anything else.</summary>
        void AddColorPicker(VisualElement parent, string prefix, Func<string> getHex, Action<string> setHex)
        {
            var swatches = CreatorCatalog.HairColors.Select(sw => (sw.hex, CreatorCatalog.FromHex(sw.hex, Color.black))).ToList();
            AddSwatches(parent, prefix + "-", swatches, hex => SameColor(hex, getHex()), setHex);
            // HSV kept here: very dark colors have no stable hue, so reading it back from the hex would make it jump
            float h = 0f, s = 0f, v = 0f;
            _tabRefresh.Insert(0, () => Color.RGBToHSV(CreatorCatalog.FromHex(getHex(), Color.black), out h, out s, out v));
            void Write() => setHex(CreatorCatalog.ToHex(Color.HSVToRGB(h, s, v)));
            AddSlider(parent, prefix + "-hue", "Hue", 0f, 1f, () => h, x => { h = x; Write(); }, x => Mathf.RoundToInt(x * 360f) + " deg",
                x => Color.HSVToRGB(x, 0.75f, 0.8f));
            AddSlider(parent, prefix + "-saturation", "Saturation", 0f, 1f, () => s, x => { s = x; Write(); }, Pct);
            AddSlider(parent, prefix + "-brightness", "Brightness", 0f, 1f, () => v, x => { v = x; Write(); }, Pct,
                x => Color.HSVToRGB(0f, 0f, x));
        }

        static bool SameColor(string a, string b) =>
            string.Equals((a ?? "").TrimStart('#'), (b ?? "").TrimStart('#'), StringComparison.OrdinalIgnoreCase);

        // ------------------------------------------------------------------ helpers

        static string Pct(float v) => Mathf.RoundToInt(v * 100f).ToString();

        /// <summary>The first number in a slider's text ("+35" = 35, "186 cm 6'1\"" = 186, "-4 mm" = -4), or null.</summary>
        public static float? FirstNumber(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var m = System.Text.RegularExpressions.Regex.Match(text.Replace(',', '.'), @"[-+]?\d+(\.\d+)?");
            return m.Success && float.TryParse(m.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f)
                ? f : (float?)null;
        }

        static string Signed(float v)
        {
            int i = Mathf.RoundToInt(v * 100f);
            return i > 0 ? "+" + i : i.ToString();
        }

        static VisualElement Div(string cls, bool ignorePicking = false)
        {
            var e = new VisualElement();
            if (!string.IsNullOrEmpty(cls)) e.AddToClassList(cls);
            if (ignorePicking) e.pickingMode = PickingMode.Ignore;
            return e;
        }

        static Label Text(string text, string cls)
        {
            var l = new Label(text);
            if (!string.IsNullOrEmpty(cls)) l.AddToClassList(cls);
            return l;
        }

        static Label SectionTitle(string title) => Text(title.ToUpperInvariant(), "cc-section");

        static Button Btn(string text, Action onClick, string cls)
        {
            var b = new Button(onClick) { text = text };
            b.AddToClassList("cc-btn");
            if (!string.IsNullOrEmpty(cls)) b.AddToClassList(cls);
            return b;
        }

        // ------------------------------------------------------------------ photo match modal

        static readonly (string id, string label)[] PhotoAncestryOptions =
        {
            ("auto", "Auto"),
            ("black", "Black features"),
            ("south_asian", "South Asian / Middle Eastern"),
            ("east_asian", "East Asian"),
        };

        void BuildPhotoMatchModal()
        {
            _photoModal = Div("cc-modal-backdrop");
            _photoModal.name = "cc-photo-modal";
            _photoModal.style.display = DisplayStyle.None;
            _photoModal.RegisterCallback<PointerDownEvent>(e => // pointer, not mouse: a tap on a touch screen sends no MouseDownEvent
            {
                if (e.target == _photoModal && e.button == 0) ClosePhotoMatchModal();
            });
            _photoBodyButtons.Clear();
            _photoModeButtons.Clear();
            _photoToneButtons.Clear();

            var card = Div("cc-modal");
            var head = Div("cc-modal__head");
            var titles = Div("cc-header__titles");
            titles.Add(Text("MATCH FROM PHOTO  (HEADSHOT)", "cc-modal__title"));
            titles.Add(Text("Offline face shape, skin, brows, lips & beard matching. Photos stay on your PC.", "cc-note"));
            head.Add(titles);
            _photoCloseButton = Btn("X", ClosePhotoMatchModal, "cc-history-btn");
            _photoCloseButton.name = "photo-modal-close";
            head.Add(_photoCloseButton);
            card.Add(head);

            // Front + angled photo row
            var photoRow = Div("cc-modal__photo-row");
            _photoThumbBox = Div("cc-modal__thumb");
            _photoThumbBox.Add(Text("NO PHOTO", "cc-modal__thumb-empty"));
            photoRow.Add(_photoThumbBox);

            var pickCol = Div("cc-modal__pick-col");
            pickCol.Add(Text("FRONT FACE PHOTO", "cc-subsection"));
            _photoPathLabel = Text("No file selected. Best: straight-on, neutral face, even light.", "cc-note");
            _photoPathLabel.name = "photo-modal-path";
            pickCol.Add(_photoPathLabel);
            _photoBrowseButton = Btn("BROWSE PHOTO...", PickFrontPhoto, "cc-wide");
            _photoBrowseButton.name = "photo-modal-browse";
            pickCol.Add(_photoBrowseButton);

            pickCol.Add(Text("ANGLED PHOTO (OPTIONAL, ADDS DEPTH)", "cc-subsection"));
            _photoMoreLabel = Text("None (optional 25-45 deg side photo)", "cc-note");
            _photoMoreLabel.name = "photo-modal-more-path";
            pickCol.Add(_photoMoreLabel);
            var moreBtns = Div("cc-modal__inline");
            _photoMoreButton = Btn("ADD ANGLE...", PickMorePhoto, "cc-choice");
            _photoMoreButton.name = "photo-modal-more";
            _photoClearMoreButton = Btn("CLEAR", () => SetPhotoMorePath(""), "cc-choice");
            _photoClearMoreButton.name = "photo-modal-clear-more";
            moreBtns.Add(_photoMoreButton);
            moreBtns.Add(_photoClearMoreButton);
            pickCol.Add(moreBtns);

            photoRow.Add(pickCol);
            card.Add(photoRow);

            // Name & Body
            _photoNameField = new TextField("CHARACTER NAME") { name = "photo-modal-name", maxLength = 40 };
            _photoNameField.AddToClassList("cc-name");
            card.Add(_photoNameField);

            card.Add(Text("BODY", "cc-subsection"));
            var bodyGrid = Div("cc-grid");
            foreach (var b in new[] { "Male", "Female" })
            {
                string bodyId = b;
                var btn = Btn(b.ToUpperInvariant(), () =>
                {
                    _photoBody = bodyId;
                    RefreshPhotoMatchModal();
                }, "cc-choice");
                btn.name = "photo-modal-body-" + bodyId.ToLowerInvariant();
                bodyGrid.Add(btn);
                _photoBodyButtons.Add(btn);
            }
            card.Add(bodyGrid);

            card.Add(Text("QUALITY MODE", "cc-subsection"));
            var modeGrid = Div("cc-grid");
            foreach (var (full, label, id) in new[]
            {
                (true, "Full Headshot (~1-2 min)\n3D shape + skin + beard", "full"),
                (false, "Fast (~5 sec)\nFace sliders + colors only", "fast"),
            })
            {
                bool isFull = full;
                var btn = Btn(label, () =>
                {
                    _photoFullMode = isFull;
                    RefreshPhotoMatchModal();
                }, "cc-choice");
                btn.name = "photo-modal-mode-" + id;
                modeGrid.Add(btn);
                _photoModeButtons.Add(btn);
            }
            card.Add(modeGrid);

            _photoAncestryField = new DropdownField("ANCESTRY") { name = "photo-modal-ancestry" };
            _photoAncestryField.AddToClassList("cc-preset");
            _photoAncestryField.AddToClassList("cc-modal__dropdown");
            _photoAncestryField.choices = PhotoAncestryOptions.Select(o => o.label).ToList();
            _photoAncestryField.SetValueWithoutNotify(PhotoAncestryOptions[0].label);
            card.Add(_photoAncestryField);

            // Optional manual skin tone override
            card.Add(Text("SKIN TONE", "cc-subsection"));
            var toneChoiceGrid = Div("cc-grid");
            foreach (var (manual, label, id) in new[]
            {
                (false, "Auto from photo", "auto"),
                (true, "Set manually", "manual"),
            })
            {
                bool isManual = manual;
                var btn = Btn(label, () =>
                {
                    _photoToneOverride = isManual;
                    RefreshPhotoMatchModal();
                }, "cc-choice");
                btn.name = "photo-modal-tone-" + id;
                toneChoiceGrid.Add(btn);
                _photoToneButtons.Add(btn);
            }
            card.Add(toneChoiceGrid);

            var toneBox = Div("cc-row");
            toneBox.name = "photo-modal-tone-box";
            if (_photoToneGradientTex != null) Destroy(_photoToneGradientTex);
            _photoToneGradientTex = new Texture2D(96, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int x = 0; x < _photoToneGradientTex.width; x++)
                _photoToneGradientTex.SetPixel(x, 0, SkinToneModel.ToneSRGB(x / (_photoToneGradientTex.width - 1f)));
            _photoToneGradientTex.Apply(false);
            var toneStrip = Div("cc-gradient", true);
            toneStrip.style.backgroundImage = new StyleBackground(_photoToneGradientTex);
            toneBox.Add(toneStrip);
            _photoToneSlider = new Slider(0f, 1f) { name = "photo-modal-tone", value = 0.65f };
            _photoToneSlider.AddToClassList("cc-slider");
            toneBox.Add(_photoToneSlider);
            card.Add(toneBox);

            _photoStatusLabel = Text("", "cc-modal__status");
            _photoStatusLabel.name = "photo-modal-status";
            card.Add(_photoStatusLabel);
            _photoErrorLabel = Text("", "cc-problem");
            _photoErrorLabel.name = "photo-modal-error";
            card.Add(_photoErrorLabel);

            var footer = Div("cc-modal__footer");
            _photoCancelButton = Btn("CLOSE", () =>
            {
                if (_photoJob != null && !_photoJob.isDone) _photoJob.cancel?.Invoke();
                else ClosePhotoMatchModal();
            }, "cc-footer-btn");
            _photoCancelButton.name = "photo-modal-cancel";
            footer.Add(_photoCancelButton);

            _photoRunButton = Btn("MATCH CHARACTER", StartPhotoMatchJob, "cc-footer-btn");
            _photoRunButton.AddToClassList("cc-primary");
            _photoRunButton.name = "photo-modal-run";
            footer.Add(_photoRunButton);
            card.Add(footer);

            _photoModal.Add(card);
            _root.Add(_photoModal);
            if (!string.IsNullOrEmpty(_photoPath)) LoadPhotoThumb(_photoPath); // rebuilt (re-enabled): the picked photo is still picked
            RefreshPhotoMatchModal();
        }

        public void OpenPhotoMatchModal()
        {
            if (_photoModal == null) return;
            if (_photoJob == null || _photoJob.isDone)
            {
                _photoBody = R != null && R.bodyType == "Female" ? "Female" : "Male";
                if (_photoErrorLabel != null) _photoErrorLabel.text = "";
                if (_photoStatusLabel != null) _photoStatusLabel.text = "";
            }
            _photoModal.style.display = DisplayStyle.Flex;
            _photoModal.BringToFront(); // over the preset browser / shortcuts panel built after it
            RefreshPhotoMatchModal();
        }

        public void ClosePhotoMatchModal()
        {
            if (_photoJob != null && !_photoJob.isDone) return;
            if (_photoModal != null) _photoModal.style.display = DisplayStyle.None;
        }

        public void SetPhotoFrontPath(string path)
        {
            _photoPath = path ?? "";
            if (!string.IsNullOrEmpty(_photoPath) && _photoNameField != null &&
                (string.IsNullOrWhiteSpace(_photoNameField.value) || _photoNameField.value == _photoAutoName))
            {
                string auto = Path.GetFileNameWithoutExtension(_photoPath).Replace('_', ' ').Replace('-', ' ').Trim();
                if (!string.IsNullOrEmpty(auto))
                {
                    _photoAutoName = auto;
                    _photoNameField.SetValueWithoutNotify(auto);
                }
            }
            LoadPhotoThumb(_photoPath);
            RefreshPhotoMatchModal();
        }

        public void SetPhotoMorePath(string path)
        {
            _photoMorePath = path ?? "";
            RefreshPhotoMatchModal();
        }

        void PickFrontPhoto()
        {
            var p = CharacterCreatorController.PhotoFilePicker?.Invoke("Select Front Face Photo");
            if (!string.IsNullOrEmpty(p)) SetPhotoFrontPath(p);
        }

        void PickMorePhoto()
        {
            var p = CharacterCreatorController.PhotoFilePicker?.Invoke("Select Angled Face Photo (25-45 deg)");
            if (!string.IsNullOrEmpty(p)) SetPhotoMorePath(p);
        }

        const long MaxPhotoBytes = 25L * 1024L * 1024L;
        const int MaxThumbDim = 512;

        void LoadPhotoThumb(string path)
        {
            if (_photoThumbTex != null) { Destroy(_photoThumbTex); _photoThumbTex = null; }
            if (_photoThumbBox == null) return;
            _photoThumbBox.Clear();
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                try
                {
                    var fi = new FileInfo(path);
                    if (fi.Length > MaxPhotoBytes)
                    {
                        if (_photoErrorLabel != null)
                            _photoErrorLabel.text = $"Photo is too large ({fi.Length / (1024 * 1024)} MB). Please pick an image under 25 MB.";
                    }
                    else
                    {
                        var raw = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        if (raw.LoadImage(File.ReadAllBytes(path), false))
                        {
                            Texture2D preview = raw;
                            if (raw.width > MaxThumbDim || raw.height > MaxThumbDim)
                            {
                                // Downsample huge 12-48 MP phone photos immediately so VRAM doesn't spike on integrated GPUs.
                                float scale = MaxThumbDim / (float)Mathf.Max(raw.width, raw.height);
                                int w = Mathf.Max(2, Mathf.RoundToInt(raw.width * scale));
                                int h = Mathf.Max(2, Mathf.RoundToInt(raw.height * scale));
                                var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                                var prev = RenderTexture.active;
                                try
                                {
                                    Graphics.Blit(raw, rt);
                                    RenderTexture.active = rt;
                                    preview = new Texture2D(w, h, TextureFormat.RGBA32, false);
                                    preview.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                                    preview.Apply(false, true);
                                }
                                finally
                                {
                                    RenderTexture.active = prev;
                                    RenderTexture.ReleaseTemporary(rt);
                                    DestroyImmediate(raw);
                                }
                            }
                            else
                            {
                                raw.Apply(false, true);
                            }
                            _photoThumbTex = preview;
                            _photoThumbBox.style.backgroundImage = new StyleBackground(preview);
                            if (_photoErrorLabel != null) _photoErrorLabel.text = "";
                            return;
                        }
                        DestroyImmediate(raw);
                    }
                }
                catch (Exception e)
                {
                    if (_photoErrorLabel != null) _photoErrorLabel.text = "Preview unavailable: " + e.Message;
                }
            }
            _photoThumbBox.style.backgroundImage = StyleKeyword.None;
            _photoThumbBox.Add(Text("NO PHOTO", "cc-modal__thumb-empty"));
        }

        void ClearPhotoModalTextures()
        {
            if (_photoThumbTex != null) { Destroy(_photoThumbTex); _photoThumbTex = null; }
            if (_photoToneGradientTex != null) { Destroy(_photoToneGradientTex); _photoToneGradientTex = null; }
        }

        void RefreshPhotoMatchModal()
        {
            if (_photoModal == null) return;
            bool running = _photoJob != null && !_photoJob.isDone;
            bool hasFront = !string.IsNullOrEmpty(_photoPath) && File.Exists(_photoPath);

            if (_photoPathLabel != null)
                _photoPathLabel.text = hasFront ? Path.GetFileName(_photoPath) : "No file selected. Best: straight-on, neutral face, even light.";
            if (_photoMoreLabel != null)
                _photoMoreLabel.text = !string.IsNullOrEmpty(_photoMorePath) && File.Exists(_photoMorePath)
                    ? Path.GetFileName(_photoMorePath)
                    : "None (optional 25-45 deg side photo)";
            if (_photoClearMoreButton != null)
                _photoClearMoreButton.SetEnabled(!running && !string.IsNullOrEmpty(_photoMorePath));

            foreach (var b in _photoBodyButtons)
            {
                b.EnableInClassList("is-selected", b.name == "photo-modal-body-" + _photoBody.ToLowerInvariant());
                b.SetEnabled(!running);
            }
            foreach (var b in _photoModeButtons)
            {
                bool isFull = b.name == "photo-modal-mode-full";
                b.EnableInClassList("is-selected", isFull == _photoFullMode);
                b.SetEnabled(!running);
            }

            _photoCloseButton?.SetEnabled(!running);
            _photoBrowseButton?.SetEnabled(!running);
            _photoMoreButton?.SetEnabled(!running);
            _photoNameField?.SetEnabled(!running);
            _photoAncestryField?.SetEnabled(!running);
            _photoToneSlider?.SetEnabled(!running); // the job read it when it started
            foreach (var b in _photoToneButtons)
            {
                bool isManual = b.name == "photo-modal-tone-manual";
                b.EnableInClassList("is-selected", isManual == _photoToneOverride);
                b.SetEnabled(!running);
            }

            var toneBox = _photoModal.Q("photo-modal-tone-box");
            if (toneBox != null)
                toneBox.style.display = _photoToneOverride ? DisplayStyle.Flex : DisplayStyle.None;

            if (_photoStatusLabel != null)
            {
                _photoStatusLabel.text = running ? _photoJob.status : "";
                _photoStatusLabel.style.display = running ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (_photoErrorLabel != null)
                _photoErrorLabel.style.display = string.IsNullOrEmpty(_photoErrorLabel.text) ? DisplayStyle.None : DisplayStyle.Flex;

            if (_photoCancelButton != null) _photoCancelButton.text = running ? "CANCEL JOB" : "CLOSE";
            if (_photoRunButton != null) _photoRunButton.SetEnabled(!running && hasFront && CharacterCreatorController.HasPhotoMatch);
        }

        void StartPhotoMatchJob()
        {
            if (!CharacterCreatorController.HasPhotoMatch || string.IsNullOrEmpty(_photoPath) || !File.Exists(_photoPath)) return;
            if (_photoErrorLabel != null) _photoErrorLabel.text = "";
            int ancIdx = _photoAncestryField != null ? Mathf.Clamp(_photoAncestryField.index, 0, PhotoAncestryOptions.Length - 1) : 0;
            _photoJob = CharacterCreatorController.PhotoMatchStarter(new CharacterCreatorController.PhotoMatchRequest
            {
                photoPath = _photoPath,
                morePhotoPath = _photoMorePath,
                bodyType = _photoBody,
                displayName = _photoNameField != null ? _photoNameField.value : "",
                ancestry = PhotoAncestryOptions[ancIdx].id,
                skinToneOverride = _photoToneOverride && _photoToneSlider != null
                    ? _photoToneSlider.value : (float?)null,
                personalFace = _photoFullMode,
                style = creator != null ? creator.Style : "", // the match comes in drawn in the creator's art style
            });
            RefreshPhotoMatchModal();
        }

        void TickPhotoMatchJob()
        {
            if (_photoJob == null) return;
            if (!_photoJob.isDone)
            {
                if (_photoStatusLabel != null) _photoStatusLabel.text = _photoJob.status ?? "Processing...";
                return;
            }

            var done = _photoJob;
            _photoJob = null;
            if (!string.IsNullOrEmpty(done.error))
            {
                if (_photoErrorLabel != null) _photoErrorLabel.text = done.error;
                RefreshPhotoMatchModal();
                return;
            }

            bool loaded = creator != null && creator.LoadInstalledPreset(done.recipeId, done.presetAssetPath);
            RefreshPhotoMatchModal();
            if (_photoModal != null) _photoModal.style.display = DisplayStyle.None;
            if (loaded)
            {
                SelectTab(0, true);
                if (studioCamera != null) studioCamera.GoTo(StudioShot.ThreeQuarterPortrait);
                Toast($"Matched {creator.Recipe.displayName} from photo!");
            }
            else
            {
                Toast("Photo Match finished. Check the PRESET dropdown.");
            }
        }
    }
}
