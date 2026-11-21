using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Main Menu controller ported from W_MainMenu, W_CreateGame, W_Matches, and W_Options.
    /// Provides Local Direct IP/Port Host & Join, MPS Relay Join-Code Host & Join,
    /// Role Preference selection (Any / P. Diddy Hunter / Survivor), and arena selection (Freakwood Hills by default).
    /// </summary>
    public partial class MainMenuUI : MonoBehaviour
    {
        private InputField _playerNameInput;
        private InputField _ipAddressInput;
        private InputField _portInput;
        private InputField _relayJoinCodeInput;
        private Text _rolePrefLabel;
        private Text _sceneSelectLabel;
        private Text _statusLabel;

        private PlayerRole _selectedRolePref = PlayerRole.None;
        private string _selectedScene = GameConfig.DefaultGameplayScene;
        private bool _selectedAiHunter;

        private void Start()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            ProjectHollywood.Gameplay.SoloMatch.End(); // back at the front door: no solo match runs or stays paused
            LoadSoloPreferences();

            EnsureBootstrapExists();
            BuildMenuUi();

            if (SessionController.Instance != null)
            {
                SessionController.Instance.OnStatusChanged += UpdateStatusText;
                UpdateStatusText(SessionController.Instance.LastStatusMessage);
            }
        }

        private void OnDestroy()
        {
            if (SessionController.Instance != null)
            {
                SessionController.Instance.OnStatusChanged -= UpdateStatusText;
            }
        }

        private static void EnsureBootstrapExists()
        {
            if (SessionController.Instance == null && SceneManager.GetActiveScene().name == "MainMenu")
            {
                // If MainMenu was opened directly in the Editor without Bootstrap, load Bootstrap first
                if (Unity.Netcode.NetworkManager.Singleton == null)
                {
                    SceneManager.LoadScene("Bootstrap");
                }
            }
        }

        private void CycleRolePreference()
        {
            if (AudioManager.Instance != null) AudioManager.Instance.Play2D(SoundCue.UiClick);

            if (_selectedRolePref == PlayerRole.None) _selectedRolePref = PlayerRole.Hunter;
            else if (_selectedRolePref == PlayerRole.Hunter) _selectedRolePref = PlayerRole.Survivor;
            else _selectedRolePref = PlayerRole.None;

            if (_rolePrefLabel != null) _rolePrefLabel.text = "Preferred role: " + RoleLabel();
        }

        public static string ArenaLabel(string scene) => MapLandmarks.For(scene)?.displayName ?? scene;

        private void ToggleSelectedScene()
        {
            if (AudioManager.Instance != null) AudioManager.Instance.Play2D(SoundCue.UiClick);
            // Same list as PLAY SOLO and hangout, so the three pickers can't drift apart. A scene that isn't in it
            // (a leftover value) starts the cycle again at the first map.
            var maps = SoloRules.Maps;
            _selectedScene = maps[(System.Array.IndexOf(maps, _selectedScene) + 1) % maps.Length];
            if (_sceneSelectLabel != null)
            {
                _sceneSelectLabel.text = "Arena: " + ArenaLabel(_selectedScene);
            }
        }

        private void ApplyProfileToSessionController()
        {
            if (SessionController.Instance == null) return;
            if (_playerNameInput != null && !string.IsNullOrWhiteSpace(_playerNameInput.text))
            {
                SessionController.Instance.localPlayerName = _playerNameInput.text.Trim();
            }
            SessionController.Instance.preferredRole = _selectedRolePref;
            SessionController.Instance.selectedGameplayScene = _selectedScene;
            if (_ipAddressInput != null) PlayerPrefs.SetString("LastHostAddress",_ipAddressInput.text.Trim());
            if (_portInput != null) PlayerPrefs.SetString("LastHostPort",_portInput.text.Trim());
            // The code itself, not a whole pasted invite, comes back next time.
            if (_relayJoinCodeInput != null) PlayerPrefs.SetString("LastJoinCode",ProjectHollywood.Platform.PlatformServices.JoinCodeFrom(_relayJoinCodeInput.text));
            PlayerPrefs.Save();
        }

        private string OpponentLabel() => _selectedAiHunter ? "AI DIDDY · CO-OP" : "PLAYER DIDDY · CHANGE";

        public PlayerRole QuickPlayRoleChoice => _selectedRolePref;
        public bool QuickPlayAiHunter => _selectedAiHunter;
        public string QuickPlayScene
        {
            get => _selectedScene;
            set
            {
                _selectedScene = value;
                ApplyProfileToSessionController();
                if (_sceneSelectLabel != null) _sceneSelectLabel.text = "Arena: " + ArenaLabel(_selectedScene);
            }
        }
        public void CycleQuickPlayRole() => CycleRolePreference();
        public void SetQuickPlayRole(PlayerRole role)
        {
            _selectedRolePref = role;
            if (_rolePrefLabel != null) _rolePrefLabel.text = "Preferred role: " + RoleLabel();
        }
        public void ToggleQuickPlayOpponent()
        {
            if (AudioManager.Instance != null) AudioManager.Instance.Play2D(SoundCue.UiClick);
            ApplyProfileToSessionController();
            _selectedAiHunter = !_selectedAiHunter;
            if (_opponentModeBtn != null)
            {
                var txt = _opponentModeBtn.GetComponentInChildren<Text>(true);
                if (txt != null) txt.text = OpponentLabel();
            }
        }
        public string QuickPlayRoleSummary() => RoleLabel();
        public string QuickPlayOpponentSummary() => OpponentLabel();
        public void BindFlowPlayerNameInput(InputField field) => _playerNameInput = field;
        public void LaunchQuickMatchFromFlow(string scene) { _selectedScene = scene; OnClickQuickMatch(); }
        public void LaunchHostRelayFromFlow(string scene) { _selectedScene = scene; OnClickHostRelay(); }
        public void LaunchHostLocalFromFlow(string scene) { _selectedScene = scene; OnClickHostLocal(); }

        private ushort ReadPort()
        {
            if (_portInput != null && ushort.TryParse(_portInput.text, out ushort p) && p > 0)
            {
                return p;
            }
            return GameConfig.Instance != null ? GameConfig.Instance.defaultPort : (ushort)7777;
        }

        private async void OnClickHostLocal()
        {
            if (AudioManager.Instance != null) AudioManager.Instance.Play2D(SoundCue.UiClick);
            if (SessionController.Instance == null) return;

            ApplyProfileToSessionController();
            string ip = _ipAddressInput != null && !string.IsNullOrWhiteSpace(_ipAddressInput.text) ? _ipAddressInput.text.Trim() : "127.0.0.1";
            ushort port = ReadPort();
            // The box may still hold an address pasted to join ("192.168.1.20:7777"): host on its address and port, not on
            // "192.168.1.20:7777:7777", which nobody could join.
            if (ProjectHollywood.Platform.PlatformServices.TryLanEndpointFrom(ip, out string host, out ushort sharedPort)) { ip = host; port = sharedPort; }
            await SessionController.Instance.StartLocalHostAsync(ip, port, _selectedScene, aiHunter: _selectedAiHunter);
        }

        private async void OnClickJoinLocal()
        {
            if (AudioManager.Instance != null) AudioManager.Instance.Play2D(SoundCue.UiClick);
            if (SessionController.Instance == null) return;

            ApplyProfileToSessionController();
            string ip = _ipAddressInput != null && !string.IsNullOrWhiteSpace(_ipAddressInput.text) ? _ipAddressInput.text.Trim() : "127.0.0.1";
            ushort port = ReadPort();
            // A shared LAN address carries its port ("192.168.1.20:7777"); the port box is for a bare address.
            if (ProjectHollywood.Platform.PlatformServices.TryLanEndpointFrom(ip, out string host, out ushort sharedPort)) { ip = host; port = sharedPort; }
            await SessionController.Instance.JoinLocalAsync(ip, port);
        }

        private async void OnClickHostRelay()
        {
            if (AudioManager.Instance != null) AudioManager.Instance.Play2D(SoundCue.UiClick);
            if (SessionController.Instance == null) return;

            ApplyProfileToSessionController();
            await SessionController.Instance.StartRelayHostAsync(_selectedScene, aiHunter: _selectedAiHunter);
        }

        private async void OnClickJoinRelay()
        {
            if (AudioManager.Instance != null) AudioManager.Instance.Play2D(SoundCue.UiClick);
            if (SessionController.Instance == null) return;

            ApplyProfileToSessionController();
            // A pasted invite or "Join code: ..." line works as well as the bare code.
            string code = _relayJoinCodeInput != null ? ProjectHollywood.Platform.PlatformServices.JoinCodeFrom(_relayJoinCodeInput.text) : string.Empty;
            await SessionController.Instance.JoinRelayByCodeAsync(code);
        }

        private void UpdateStatusText(string message)
        {
            if (_statusLabel != null)
            {
                string shown = MenuStatusRules.Friendly(message);
                _statusLabel.text = shown.Length > 0 ? shown : "";
            }
        }
    }
}
