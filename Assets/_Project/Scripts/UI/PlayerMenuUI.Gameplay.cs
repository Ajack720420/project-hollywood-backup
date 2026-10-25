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
    // these out of the menu. Every row saves at once (GameplayPreferences, UiScale).
    public sealed partial class PlayerMenuUI
    {
        private Text _gameplayHint, _gameplayHeading;
        private string _gameplayHintFor;

        private void ShowGameplay()
        {
            Build("GAMEPLAY", Page.Gameplay);
            Label("↑↓ Select    ·    ←→ Change    ·    Saved automatically", .045f, .81f, .95f, .88f, 16);
            int row = 0;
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
            _gameplayHeading = Label("", .53f, .73f, .955f, .80f, 18);
            _gameplayHeading.color = HollywoodUiTheme.Gold;
            _gameplayHint = Label("", .53f, .30f, .955f, .72f, 15);
            _gameplayHint.alignment = TextAnchor.UpperLeft; _gameplayHint.lineSpacing = 1.2f;
            _gameplayHintFor = null;
            Button("GameplayBackButton", "BACK", .045f, .065f, .26f, .16f, Back);
            Button("GameplayVideoButton", "VISUAL SETTINGS", .275f, .065f, .60f, .16f, () => { ReadDisplayOptions(); ShowVideo(); });
            Button("GameplayControlsButton", "CONTROLS & AUDIO", .615f, .065f, .955f, .16f, ShowControls);
            Finish("CameraDistanceSetting");
            UpdateGameplayHint();
        }

        // The right column explains whichever row has focus.
        private void UpdateGameplayHint()
        {
            if (_page != Page.Gameplay || _gameplayHint == null) return;
            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            string row = selected != null ? selected.name : "";
            if (row == _gameplayHintFor) return;
            _gameplayHintFor = row;
            var (title, body) = GameplayHint(row);
            _gameplayHint.text = body;
            if (_gameplayHeading != null) _gameplayHeading.text = title;
        }

        public static (string title, string body) GameplayHint(string row)
        {
            switch (row)
            {
                case "CameraDistanceSetting":
                    return ("CAMERA DISTANCE", "Close: over the shoulder at head height, like GTA V or God of War.\n\nStandard and Far step the camera back and up, so you see more of the room round you. Aiming always follows the crosshair.");
                case "CameraShoulderSetting":
                    return ("CAMERA SHOULDER", "Which shoulder the camera rests over. Hugging a wall, it still slides across to the other side for a moment and comes back when there's room.");
                case "GoreSetting":
                    return ("BLOOD AND GORE", "Off: hits throw sparks instead of blood, and nothing is painted on the floor or the walls. Switching it off mid-match cleans up what's already there.");
                case "MinimapSetting":
                    return ("MINIMAP", $"The round map in the corner. The full map is always on {(TouchControls.Enabled || GameControls.UsingController ? "the pause menu's MAP button" : "M (or the pause menu's MAP button)")}.");
                case "HighlightSetting":
                    return ("HIGHLIGHT USABLE THINGS", "A soft glow on the door, closet, seat or item your interact button would use right now, so you can tell what the prompt means.");
                case "InterfaceSizeSetting":
                    return ("INTERFACE SIZE", "Scales every HUD and menu. Large or Extra large reads better on a handheld like the ROG Ally, or a TV across the room.");
                default:
                    return ("GAMEPLAY", "Camera, blood, map and interface options. They only change what you see on this device.");
            }
        }
    }
}
