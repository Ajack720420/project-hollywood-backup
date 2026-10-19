using System.Text;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using ProjectHollywood.Config;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Builds lobby and results UI plus a compact, role-specific HUD during active play.
    /// The gameplay HUD can be shown or hidden with F3 or from the pause menu.
    /// </summary>
    public partial class GameplayHudUI : MonoBehaviour
    {
        private Text _topPhaseText;
        private Text _topTimerText;
        private Text _topEndpointText;
        private RectTransform _topBar;
        private RectTransform _roleBar;
        private RectTransform _rosterPanel;
        private RectTransform _vitalsPanel;
        private RectTransform _promptPanel;
        private Text _roleBannerText;
        private Text _rosterText;
        private Text _vitalsAndInventoryText;
        private Image _healthFillImage;
        private Text _interactionPromptText;
        private RectTransform _resultsOverlay;
        private Text _resultsTitleText;
        private Text _resultsDetailsText;
        private Button _rematchButton;
        private CanvasGroup _hudInput;
        private MatchPhase? _navigationPhase;

        private void Start()
        {
            BuildHudUi();
        }

        private void BuildHudUi()
        {
            Canvas canvas = UiFactory.EnsureCanvasAndEventSystem("GameplayHudCanvas");
            _hudInput=canvas.GetComponent<CanvasGroup>();
            if(_hudInput==null)_hudInput=canvas.gameObject.AddComponent<CanvasGroup>();

            for (int i = canvas.transform.childCount - 1; i >= 0; i--)
            {
                Destroy(canvas.transform.GetChild(i).gameObject);
            }

            // Top Match Header Bar
            _topBar = UiFactory.CreatePanel(
                canvas.transform,
                "TopMatchHeader",
                new Vector2(0.01f, 0.935f),
                new Vector2(0.99f, 0.99f),
                Vector2.zero,
                Vector2.zero,
                new Color(0.06f, 0.08f, 0.12f, 0.88f));

            _topPhaseText = UiFactory.CreateText(_topBar, "PhaseText", "WAITING FOR PLAYERS", 16, TextAnchor.MiddleLeft,
                new Color(0.95f, 0.82f, 0.30f, 1f),
                new Vector2(0.015f, 0.1f), new Vector2(0.32f, 0.9f), Vector2.zero, Vector2.zero);

            _topTimerText = UiFactory.CreateText(_topBar, "TimerText", "00:25", 22, TextAnchor.MiddleCenter,
                Color.white,
                new Vector2(0.32f, 0.05f), new Vector2(0.48f, 0.95f), Vector2.zero, Vector2.zero);

            _topEndpointText = UiFactory.CreateText(_topBar, "EndpointText", "Session: 127.0.0.1:7777", 13, TextAnchor.MiddleLeft,
                new Color(0.65f, 0.85f, 0.95f, 1f),
                new Vector2(0.49f, 0.1f), new Vector2(0.68f, 0.9f), Vector2.zero, Vector2.zero);

            // Top-Right Quick Action Buttons (Host & Cursor controls)
            _advanceButton = UiFactory.CreateButton(_topBar, "StartOrAdvanceBtn", "Host: Next Phase", 12,
                new Color(0.18f, 0.45f, 0.32f, 1f), Color.white,
                new Vector2(0.69f, 0.15f), new Vector2(0.79f, 0.85f), Vector2.zero, Vector2.zero,
                () =>
                {
                    if (MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.IsSpawned)
                    {
                        MatchStateNetwork.Instance.RequestAdvanceRoundOrEndServerRpc();
                    }
                });

            _botButton = UiFactory.CreateButton(_topBar, "SpawnBotBtn", "Host: +AI Bot", 12,
                new Color(0.22f, 0.36f, 0.56f, 1f), Color.white,
                new Vector2(0.80f, 0.15f), new Vector2(0.89f, 0.85f), Vector2.zero, Vector2.zero,
                () =>
                {
                    if (MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.IsSpawned)
                    {
                        MatchStateNetwork.Instance.RequestSpawnBotServerRpc();
                    }
                });

            UiFactory.CreateButton(_topBar, "PauseButton", "PAUSE / MENU", 12,
                new Color(0.55f, 0.20f, 0.20f, 1f), Color.white,
                new Vector2(0.90f, 0.15f), new Vector2(0.99f, 0.85f), Vector2.zero, Vector2.zero,
                () =>
                {
                    PlayerMenuUI.Instance?.OpenPause();
                });

            // Role Banner under Top Bar
            _roleBar = UiFactory.CreatePanel(
                canvas.transform,
                "RoleBanner",
                new Vector2(0.32f, 0.84f),
                new Vector2(0.68f, 0.90f),
                Vector2.zero,
                Vector2.zero,
                new Color(0.10f, 0.11f, 0.16f, 0.82f));

            _roleBannerText = UiFactory.CreateText(_roleBar, "RoleBannerText", "ROLE: ASSIGNING...", 16, TextAnchor.MiddleCenter,
                Color.white, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            // Left Roster Panel
            _rosterPanel = UiFactory.CreatePanel(
                canvas.transform,
                "RosterPanel",
                new Vector2(0.01f, 0.56f),
                new Vector2(0.27f, 0.89f),
                Vector2.zero,
                Vector2.zero,
                new Color(0.06f, 0.08f, 0.12f, 0.76f));

            _rosterText = UiFactory.CreateText(_rosterPanel, "RosterText", "MATCH ROSTER (0/5)", 13, TextAnchor.UpperLeft,
                new Color(0.88f, 0.92f, 0.96f, 1f),
                Vector2.zero, Vector2.one, new Vector2(10f, 8f), new Vector2(-10f, -8f));

            // Bottom-Left Vitals, Inventory & Controls Legend
            _vitalsPanel = UiFactory.CreatePanel(
                canvas.transform,
                "VitalsPanel",
                new Vector2(0.01f, 0.02f),
                new Vector2(0.39f, 0.20f),
                Vector2.zero,
                Vector2.zero,
                new Color(0.06f, 0.08f, 0.12f, 0.84f));

            RectTransform hpBarBg = UiFactory.CreatePanel(
                _vitalsPanel,
                "HealthBarBg",
                new Vector2(0.03f, 0.78f),
                new Vector2(0.97f, 0.94f),
                Vector2.zero,
                Vector2.zero,
                new Color(0.22f, 0.08f, 0.08f, 1f));

            RectTransform hpBarFill = UiFactory.CreatePanel(
                hpBarBg,
                "HealthBarFill",
                Vector2.zero,
                Vector2.one,
                Vector2.zero,
                Vector2.zero,
                new Color(0.20f, 0.78f, 0.36f, 1f));
            _healthFillImage = hpBarFill.GetComponent<Image>();

            _vitalsAndInventoryText = UiFactory.CreateText(
                _vitalsPanel,
                "VitalsAndInventoryText",
                "HP: 100/100",
                13,
                TextAnchor.UpperLeft,
                Color.white,
                new Vector2(0.03f, 0.04f),
                new Vector2(0.97f, 0.74f),
                Vector2.zero,
                Vector2.zero);

            // Center Interaction Prompt
            _promptPanel = UiFactory.CreatePanel(
                canvas.transform,
                "PromptPanel",
                new Vector2(0.30f, 0.14f),
                new Vector2(0.70f, 0.21f),
                Vector2.zero,
                Vector2.zero,
                new Color(0f, 0f, 0f, 0f));
            // This is a transparent text holder. Let mouse attacks pass through it.
            _promptPanel.GetComponent<Image>().raycastTarget = false;

            _interactionPromptText = UiFactory.CreateText(
                _promptPanel,
                "InteractionPromptText",
                "",
                18,
                TextAnchor.MiddleCenter,
                new Color(1f, 0.92f, 0.38f, 1f),
                Vector2.zero,
                Vector2.one,
                Vector2.zero,
                Vector2.zero);

            // Results Overlay (hidden until MatchPhase.Results)
            _resultsOverlay = UiFactory.CreatePanel(
                canvas.transform,
                "ResultsOverlay",
                new Vector2(0.20f, 0.25f),
                new Vector2(0.80f, 0.78f),
                Vector2.zero,
                Vector2.zero,
                new Color(0.05f, 0.06f, 0.10f, 0.95f));

            _resultsTitleText = UiFactory.CreateText(
                _resultsOverlay,
                "ResultsTitle",
                "MATCH COMPLETE",
                28,
                TextAnchor.MiddleCenter,
                new Color(0.96f, 0.80f, 0.26f, 1f),
                new Vector2(0.05f, 0.72f),
                new Vector2(0.95f, 0.94f),
                Vector2.zero,
                Vector2.zero);

            _resultsDetailsText = UiFactory.CreateText(
                _resultsOverlay,
                "ResultsDetails",
                "",
                16,
                TextAnchor.MiddleCenter,
                Color.white,
                new Vector2(0.08f, 0.30f),
                new Vector2(0.92f, 0.70f),
                Vector2.zero,
                Vector2.zero);

            _rematchButton = UiFactory.CreateButton(
                _resultsOverlay,
                "RematchButton",
                "PLAY REMATCH (HOST)",
                15,
                new Color(0.18f, 0.56f, 0.34f, 1f),
                Color.white,
                new Vector2(0.15f, 0.08f),
                new Vector2(0.48f, 0.24f),
                Vector2.zero,
                Vector2.zero,
                () =>
                {
                    if (MatchStateNetwork.Instance != null)
                    {
                        MatchStateNetwork.Instance.RequestRematchServerRpc();
                    }
                });

            UiFactory.CreateButton(
                _resultsOverlay,
                "ResultsMenuButton",
                "RETURN TO MAIN MENU",
                15,
                new Color(0.52f, 0.20f, 0.20f, 1f),
                Color.white,
                new Vector2(0.52f, 0.08f),
                new Vector2(0.85f, 0.24f),
                Vector2.zero,
                Vector2.zero,
                () =>
                {
                    if (SessionController.Instance != null)
                    {
                        SessionController.Instance.LeaveSessionAndReturnToMenu();
                    }
                });

            _resultsOverlay.gameObject.SetActive(false);
            BuildOnlineHud(canvas.transform);
            BuildHelp(canvas.transform);
            BuildRoleHud(canvas.transform);
            BuildReceiptHud(canvas.transform);
        }

        private void Update()
        {
            var match = MatchStateNetwork.Instance;
            var local = NetworkPlayerCharacter.LocalPlayer;

            if (match != null && match.IsSpawned)
            {
                UpdateMatchHeader(match);
                UpdateRoster(match);
                UpdateResultsOverlay(match);
                UpdatePresentationHud(match);
                UpdateOnlineHud(match);
                UpdateRoleHud(match, local);
                UpdateReceiptHud(match, local);
                bool playing=match.Phase.Value==MatchPhase.Playing;
                _hudInput.interactable=!PlayerMenuUI.IsOpen;
                _hudInput.blocksRaycasts=!PlayerMenuUI.IsOpen;
                var system=UnityEngine.EventSystems.EventSystem.current;
                if(system!=null)system.sendNavigationEvents=!playing||PlayerMenuUI.IsOpen;
                if(!PlayerMenuUI.IsOpen && !playing)
                {
                    if(_navigationPhase!=match.Phase.Value)
                        UiNavigation.Wire(match.Phase.Value==MatchPhase.Results?_resultsOverlay:HudRoot,match.Phase.Value==MatchPhase.Results?"ResultsMenuButton":"ReadyButton");
                    else if(_lobbyNavigationDirty&&match.Phase.Value!=MatchPhase.Results)
                        UiNavigation.Wire(HudRoot,SelectedHudItem()??"ReadyButton"); // guests joined or left: keep the current focus
                    else UiNavigation.RestoreFocus(match.Phase.Value==MatchPhase.Results?_resultsOverlay:HudRoot,"ReadyButton");
                    _lobbyNavigationDirty=false;
                    local?.SetCursorLocked(false);
                }
                else if(playing&&!PlayerMenuUI.IsOpen && system!=null)system.SetSelectedGameObject(null);
                _navigationPhase=match.Phase.Value;
            }

            if (local != null && local.IsSpawned)
            {
                UpdateLocalPlayerHud(local);
            }
        }

        private Transform HudRoot => _hudInput.transform;

        private void UpdateMatchHeader(MatchStateNetwork match)
        {
            string phaseLabel = match.Phase.Value switch
            {
                MatchPhase.WaitingForPlayers => "LOBBY: WAITING FOR PLAYERS (OR AI TIMER)",
                MatchPhase.Countdown => "MATCH STARTING — GET READY!",
                MatchPhase.Playing => match.CurrentRound.Value switch
                {
                    RoundStage.Round1 => "PLAYING — ROUND 1 OF 3",
                    RoundStage.Round2 => "PLAYING — ROUND 2 OF 3",
                    RoundStage.Round3 => "PLAYING — FINAL ROUND 3 OF 3",
                    _ => "PLAYING"
                },
                MatchPhase.Results => "MATCH RESULTS",
                _ => match.Phase.Value.ToString()
            };

            if (_topPhaseText != null) _topPhaseText.text = phaseLabel;

            float t = Mathf.Max(0f, match.PhaseTimer.Value);
            int mins = Mathf.FloorToInt(t / 60f);
            int secs = Mathf.FloorToInt(t % 60f);
            if (_topTimerText != null) _topTimerText.text = $"{mins:00}:{secs:00}";

            if (_topEndpointText != null && SessionController.Instance != null)
            {
                string mode = SessionController.Instance.ActiveService != null &&
                              SessionController.Instance.ActiveService.Mode == SessionMode.MultiplayerRelay
                    ? "Relay Code"
                    : "Direct IP";
                _topEndpointText.text = _developerHud ? $"{mode}: {SessionController.Instance.ActiveJoinCodeOrAddress}" : MapLabel;
            }
        }

        private void UpdateRoster(MatchStateNetwork match)
        {
            if (_rosterText == null) return;
            int maxCap = GameConfig.Instance != null ? GameConfig.Instance.maxPlayers : 5;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"{MapLabel} ROSTER ({match.Players.Count}/{maxCap}):");

            for (int i = 0; i < match.Players.Count; i++)
            {
                var p = match.Players[i];
                string roleTag = p.role switch
                {
                    PlayerRole.Hunter => "[HUNTER: P. Diddy]",
                    PlayerRole.Survivor => "[SURVIVOR]",
                    PlayerRole.Spectator => "[SPECTATOR]",
                    _ => "[UNASSIGNED]"
                };

                string stateTag = !p.isConnected ? $"RECONNECTING ({Mathf.CeilToInt((float)(p.reconnectDeadline - match.NetworkManager.ServerTime.Time))}s)"
                    : (match.Phase.Value == MatchPhase.WaitingForPlayers || match.Phase.Value == MatchPhase.Countdown) ? (p.isReady ? "READY" : "NOT READY")
                    : !p.isAlive
                    ? (match.IsEscaped(p.clientId) ? "ESCAPED" : "ELIMINATED")
                    : (p.isHidden ? "HIDDEN" : $"{p.health} HP");

                sb.AppendLine($"• {p.playerName} {roleTag} - {stateTag}");
            }

            _rosterText.text = sb.ToString();
        }

        private void UpdateLocalPlayerHud(NetworkPlayerCharacter local)
        {
            if (_roleBannerText != null)
            {
                if (!local.IsAlive.Value)
                {
                    _roleBannerText.text = $"ELIMINATED — SPECTATING ([{GameControls.SpectateLabel}] to Cycle Camera)";
                    _roleBannerText.color = new Color(1f, 0.35f, 0.35f, 1f);
                }
                else if (local.Role.Value == PlayerRole.Hunter)
                {
                    _roleBannerText.text = "HUNTER: P. DIDDY — Eliminate All Survivors!";
                    _roleBannerText.color = new Color(0.96f, 0.78f, 0.25f, 1f);
                }
                else if (local.Role.Value == PlayerRole.Survivor)
                {
                    _roleBannerText.text = "SURVIVOR: MANSION GUEST — Hide & Survive 3 Rounds!";
                    _roleBannerText.color = new Color(0.38f, 0.88f, 0.96f, 1f);
                }
                else
                {
                    _roleBannerText.text = "SPECTATOR — Watching Active Match";
                    _roleBannerText.color = Color.gray;
                }
            }

            int maxHp = GameConfig.Instance != null ? GameConfig.Instance.survivorMaxHealth : 100;
            float hpPct = Mathf.Clamp01((float)local.Health.Value / maxHp);
            if (_healthFillImage != null)
            {
                _healthFillImage.rectTransform.anchorMax = new Vector2(hpPct, 1f);
            }

            if (_vitalsAndInventoryText != null)
            {
                _vitalsAndInventoryText.text = CompactVitals(local, maxHp);
            }

            if (_interactionPromptText != null)
            {
                UpdateCompactInteractionPrompt(local);
            }
        }

        private void UpdateResultsOverlay(MatchStateNetwork match)
        {
            if (_resultsOverlay == null) return;
            bool show = match.Phase.Value == MatchPhase.Results;
            if (_resultsOverlay.gameObject.activeSelf != show)
            {
                _resultsOverlay.gameObject.SetActive(show);
            }

            if (!show) return;

            if (_resultsTitleText != null)
            {
                _resultsTitleText.text = match.WinReason.Value switch
                {
                    MatchWinReason.HunterEliminatedAll => "HUNTER (P. DIDDY) WINS!",
                    MatchWinReason.SurvivorsOutlastedTimer => "SURVIVORS ESCAPE & WIN!",
                    MatchWinReason.SurvivorsEscaped => "THE FEDS GOT HIM. GUESTS WIN!",
                    MatchWinReason.PartyNeverEnds => "THE PARTY NEVER ENDS. DIDDY WINS!",
                    _ => "MATCH ENDED"
                };
            }

            if (_resultsDetailsText != null)
            {
                string summary = match.WinReason.Value switch
                {
                    MatchWinReason.HunterEliminatedAll => "All survivors were tracked down and eliminated before the 3 rounds expired.",
                    MatchWinReason.SurvivorsOutlastedTimer => "The survivors survived all 3 rounds (540 seconds) against the Hunter!",
                    MatchWinReason.SurvivorsEscaped => "The receipts got leaked, the Feds raided the block and at least one guest made it out. Somebody's getting a podcast deal.",
                    MatchWinReason.PartyNeverEnds => "Time ran out with the gates still locked. Nobody leaves Diddy's party. Ever.",
                    _ => "The host ended the current round."
                };
                if (match.WinReason.Value == MatchWinReason.HunterEliminatedAll && match.ReceiptMode.Value)
                    summary = "Every guest got signed to a lifetime deal before the Feds showed up.";
                summary += ReceiptResultsSummary(match);
                string highlights = match.MatchHighlights.Value.ToString();
                if (!string.IsNullOrEmpty(highlights)) summary += "\n" + highlights;
                _resultsDetailsText.text = $"{summary}\n\nHost can start a Rematch immediately without restarting the game.";
            }

            if (_rematchButton != null)
            {
                _rematchButton.interactable = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
            }
        }
    }
}
