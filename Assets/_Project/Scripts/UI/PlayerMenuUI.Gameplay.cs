using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    // The pause menu's GAMEPLAY page: the camera (distance, shoulder), blood, the minimap, the highlight on what you can
    // use and, on a PC or handheld, the interface size. Visual Settings and Controls & Audio were both full, which had kept
    // these out of the menu. The ASSISTS tab has the pickup and door choices (they follow the owning character on the
    // host), toggle sprint, the empty-weapon switch and the ability-ready sounds.
    // Every row saves at once (GameplayPreferences, GameplayAssistPreferences, UiScale).
    public sealed partial class PlayerMenuUI
    {
        private Text _gameplayHint, _gameplayHeading;
        private string _gameplayHintFor, _gameplayHintBinding;
        private bool _gameplayAssistPage;

        private void ShowGameplay() => ShowGameplay(false);

        private void ShowGameplay(bool assists)
        {
            Build("GAMEPLAY", Page.Gameplay);
            _gameplayAssistPage = assists;
            Button("GameplayViewTab", "CAMERA & HUD", .045f, .81f, .48f, .88f, () => ShowGameplay(false));
            Button("GameplayAssistsTab", "ASSISTS", .53f, .81f, .955f, .88f, () => ShowGameplay(true));
            UiFactory.CreatePanel(_panel, "Active gameplay tab", new Vector2(assists ? .53f : .045f, .797f),
                new Vector2(assists ? .955f : .48f, .803f), Vector2.zero, Vector2.zero, HollywoodUiTheme.Gold).GetComponent<Image>().raycastTarget = false;
            int row = 0;
            if (assists)
            {
                Row("AutoPickupSetting", "Auto-pickup equipment", 0, row++, () => GameplayAssistPreferences.AutoPickup ? "On" : "Off",
                    d => GameplayAssistPreferences.AutoPickup = !GameplayAssistPreferences.AutoPickup);
                Row("ProtectPickupLoadSetting", "Avoid extra slowdown", 0, row++, () => GameplayAssistPreferences.ProtectLoad ? "On" : "Off",
                    d => GameplayAssistPreferences.ProtectLoad = !GameplayAssistPreferences.ProtectLoad);
                Row("AutoDoorsSetting", "Auto-open entry doors", 0, row++, () => GameplayAssistPreferences.AutoDoors ? "On" : "Off",
                    d => GameplayAssistPreferences.AutoDoors = !GameplayAssistPreferences.AutoDoors);
                Row("ToggleSprintSetting", GameControls.UsingController ? "Controller sprint" : "Toggle sprint", 0, row++,
                    () => GameControls.UsingController ? GameplayAssistPreferences.ToggleControllerSprint ? "Tap " + GameControls.PadName(PadLayout.Sprint) : GameControls.PadHold(PadLayout.Sprint)
                        : GameplayAssistPreferences.ToggleSprint ? "On" : "Off",
                    d => { if (GameControls.UsingController) GameplayAssistPreferences.ToggleControllerSprint = !GameplayAssistPreferences.ToggleControllerSprint;
                        else GameplayAssistPreferences.ToggleSprint = !GameplayAssistPreferences.ToggleSprint; });
                Row("WeaponFallbackSetting", "Switch from empty weapon", 0, row++, () => GameplayAssistPreferences.WeaponFallback ? "On" : "Off",
                    d => GameplayAssistPreferences.WeaponFallback = !GameplayAssistPreferences.WeaponFallback);
                Row("ReadySoundsSetting", "Ability-ready sounds", 0, row++, () => GameplayAssistPreferences.ReadySounds ? "On" : "Off",
                    d => GameplayAssistPreferences.ReadySounds = !GameplayAssistPreferences.ReadySounds);
            }
            else
            {
                Row("CameraDistanceSetting", "Camera distance", 0, row++, () => CameraRigRules.DistanceNames[GameplayPreferences.CameraDistance],
                    d => GameplayPreferences.CameraDistance = Cycle(GameplayPreferences.CameraDistance, d, CameraRigRules.DistanceNames.Length));
                Row("CameraShoulderSetting", "Camera shoulder", 0, row++, () => GameplayPreferences.LeftShoulder ? "Left" : "Right",
                    d => GameplayPreferences.LeftShoulder = !GameplayPreferences.LeftShoulder);
                Row("GoreSetting", "Blood and gore", 0, row++, () => GameplayPreferences.Gore ? "On" : "Off",
                    d => GameplayPreferences.Gore = !GameplayPreferences.Gore);
                Row("MinimapSetting", "Minimap", 0, row++, () => GameplayPreferences.Minimap ? "On" : "Off",
                    d => GameplayPreferences.Minimap = !GameplayPreferences.Minimap);
                Row("HighlightSetting", "Highlight usable things", 0, row++, () => GameplayPreferences.InteractHighlight ? "On" : "Off",
                    d => GameplayPreferences.InteractHighlight = !GameplayPreferences.InteractHighlight);
                // Phones and tablets keep Interface size on Visual Settings, beside the touch buttons' size.
                if (RuntimePlayerSettings.DesktopDisplay)
                    Row("InterfaceSizeSetting", "Interface size", 0, row++, () => UiScale.Names[UiScale.Setting],
                        d => UiScale.Setting = Cycle(UiScale.Setting, d, UiScale.Names.Length));
            }
            // Under the explanation in the right column: the left column is full on a PC.
            if (!assists)
                Row("MatchCutsceneSetting", "Pre-match scene", 1, 5, () => MatchCutsceneDirector.EnabledPreference ? "On" : "Off",
                    d => MatchCutsceneDirector.EnabledPreference = !MatchCutsceneDirector.EnabledPreference);
            _gameplayHeading = Label("", .53f, .73f, .955f, .80f, 18);
            _gameplayHeading.color = HollywoodUiTheme.Gold;
            _gameplayHint = Label("", .53f, .30f, .955f, .72f, 15);
            _gameplayHint.alignment = TextAnchor.UpperLeft; _gameplayHint.lineSpacing = 1.2f;
            _gameplayHintFor = _gameplayHintBinding = null;
            Button("GameplayBackButton", "BACK", .045f, .065f, .26f, .16f, Back);
            Button("GameplayVideoButton", "VISUAL SETTINGS", .275f, .065f, .60f, .16f, () => { ReadDisplayOptions(); ShowVideo(); });
            Button("GameplayControlsButton", "CONTROLS & AUDIO", .615f, .065f, .955f, .16f, ShowControls);
            Finish(assists ? "AutoPickupSetting" : "CameraDistanceSetting");
            UpdateGameplayHint();
        }

        // The right column explains whichever row has focus.
        private void UpdateGameplayHint()
        {
            if (_page != Page.Gameplay || _gameplayHint == null) return;
            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            string row = selected != null ? selected.name : "";
            string binding = GameControls.InteractLabel;
            if (row == _gameplayHintFor && binding == _gameplayHintBinding) return;
            _gameplayHintFor = row; _gameplayHintBinding = binding;
            var (title, body) = GameplayHint(row);
            _gameplayHint.text = body;
            if (_gameplayHeading != null) _gameplayHeading.text = title;
        }

        private static string SprintBinding() => GameControls.UsingController ? "the left stick" : "Shift";

        public static (string title, string body) GameplayHint(string row)
        {
            string use = $"[{GameControls.InteractLabel}]";
            switch (row)
            {
                case "AutoPickupSetting":
                    return ("AUTO-PICKUP EQUIPMENT", $"On: collect nearby equipment when you have room. Your selected weapon stays selected.\n\nUse {use} to swap melee weapons, drink energy drinks or pick up items with this option off.\n\nPhotographing evidence and shelf searches always use {use}.");
                case "ProtectPickupLoadSetting":
                    return ("AVOID EXTRA SLOWDOWN", $"While auto-pickup is on: leave gear that would slow you further. You can still take it with {use}.\n\nRefills, medkits and helmets can be collected when you have room.\n\nOff: auto-pickup can add weight that slows you.");
                case "AutoDoorsSetting":
                    return ("AUTO-OPEN ENTRY DOORS", $"On: walking or running into a house door from outside opens it when close. From inside, opening requires {use}.\n\nOff: press {use} from either side.\n\nBraces, jams and security locks keep their usual rules.");
                case "ToggleSprintSetting":
                    if (GameControls.UsingController)
                        return ("CONTROLLER SPRINT", $"Tap {GameControls.PadName(PadLayout.Sprint)}: click the left stick once to sprint, then release the click. Click again or stop moving to walk.\n\n{GameControls.PadHold(PadLayout.Sprint)}: sprint only while the stick is clicked down.\n\nOnly Diddy sprints. Guests run by tilting the stick. Keyboard sprint has its own setting.");
                    return ("TOGGLE SPRINT", $"On: press {SprintBinding()} once to sprint without holding it. Press it again, or stop moving, to walk.\n\nTap it while standing still and the sprint starts when you move off.\n\nOnly Diddy sprints. On a touch screen, pushing the stick to its rim still sprints.");
                case "WeaponFallbackSetting":
                    return ("SWITCH FROM EMPTY WEAPON", "On: when the weapon in your hand runs out you switch to one you can still use, and an attack pressed with an empty weapon uses that one instead of doing nothing.\n\nGuests go bat, freeze ray, time gun. Diddy goes back to the axe when the oil gun or the bottles run dry.");
                case "ReadySoundsSetting":
                    return ("ABILITY-READY SOUNDS", "A short chime when an ability comes back from its cooldown, recharge or unlock, as its cell flashes on the HUD, so you can keep your eyes on the chase.\n\nIt plays with the HUD hidden too.");
                case "CameraDistanceSetting":
                    return ("CAMERA DISTANCE", "Close: over the shoulder at head height, like GTA V or God of War.\n\nStandard and Far step the camera back and up, so you see more of the room round you. Aiming always follows the crosshair.");
                case "CameraShoulderSetting":
                    return ("CAMERA SHOULDER", "Which shoulder the camera rests over. Hugging a wall, it still slides across to the other side for a moment and comes back when there's room.");
                case "MatchCutsceneSetting":
                    return ("PRE-MATCH SCENE", "On: a short scene of the map plays over the countdown, showing your side's objectives.\n\nOff: the briefing screen says the same in words.\n\nEither way a press skips it on your own screen. The match starts when it was going to.");
                case "GoreSetting":
                    return ("BLOOD AND GORE", "Off: hits throw sparks instead of blood, and nothing is painted on the floor or the walls. Switching it off mid-match cleans up what's already there.");
                case "MinimapSetting":
                    return ("MINIMAP", $"The round map in the corner. The full map is always on {(TouchControls.Enabled || GameControls.UsingController ? "the pause menu's MAP button" : "M (or the pause menu's MAP button)")}.");
                case "HighlightSetting":
                    return ("HIGHLIGHT USABLE THINGS", "A soft glow on the door, closet, seat or item your interact button would use right now, so you can tell what the prompt means.");
                case "InterfaceSizeSetting":
                    return ("INTERFACE SIZE", "Scales every HUD and menu. Large or Extra large reads better on a handheld like the ROG Ally, or a TV across the room.");
                default:
                    return ("GAMEPLAY", "Camera, HUD and assist options. Changes save automatically on this device, and your assist choices apply to your character in multiplayer too.");
            }
        }
    }
}
