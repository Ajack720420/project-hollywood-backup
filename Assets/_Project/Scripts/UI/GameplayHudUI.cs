using System.Text;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Builds lobby and results UI plus a compact, role-specific HUD during active play.
    /// F3 or the pause menu toggles the HUD. Controllers always retain essentials and can toggle extra top cards separately.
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
        private Text _resultsEyebrowText;
        private Text _resultsTitleText;
        private Text _resultsSummaryText;
        private Text _resultsMetricLabelText;
        private Text _resultsMetricValueText;
        private Text _resultsBadgeText;
        private Text _resultsBreakdownText;
        private Text _resultsFootnoteText;
        private Button _rematchButton;
        private CanvasGroup _hudInput;
        private MatchPhase? _navigationPhase;
        private bool _padAskedForHud;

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

            // Phones: the panels pinned to the screen's edges (match header, roster, vitals, the lobby's buttons and host
            // tools) sit inside the safe area, clear of a camera cutout, like the role HUD. Desktop builds them on the canvas.
            Transform edges = canvas.transform;
            if (TouchControls.Enabled)
            {
                var safe = new GameObject("Edge panels (safe area)", typeof(RectTransform)).GetComponent<RectTransform>();
                safe.SetParent(canvas.transform, false);
                safe.anchorMin = Vector2.zero; safe.anchorMax = Vector2.one; safe.offsetMin = safe.offsetMax = Vector2.zero;
                safe.gameObject.AddComponent<SafeAreaFitter>();
                edges = safe;
            }

            // Top Match Header Bar
            _topBar = UiFactory.CreatePanel(
                edges,
                "TopMatchHeader",
                new Vector2(0.01f, 0.935f),
                new Vector2(0.99f, 0.99f),
                Vector2.zero,
                Vector2.zero,
                new Color(.018f, .025f, .034f, .82f));

            _topPhaseText = UiFactory.CreateText(_topBar, "PhaseText", "WAITING FOR PLAYERS", 16, TextAnchor.MiddleLeft,
                new Color(0.95f, 0.82f, 0.30f, 1f),
                new Vector2(0.015f, 0.1f), new Vector2(0.32f, 0.9f), Vector2.zero, Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(_topPhaseText, true);

            _topTimerText = UiFactory.CreateText(_topBar, "TimerText", "00:25", 22, TextAnchor.MiddleCenter,
                Color.white,
                new Vector2(0.32f, 0.05f), new Vector2(0.48f, 0.95f), Vector2.zero, Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(_topTimerText, true);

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
            HollywoodUiTheme.StyleButton(_advanceButton, true);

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
            HollywoodUiTheme.StyleButton(_botButton);

            var pauseButton = UiFactory.CreateButton(_topBar, "PauseButton", "PAUSE / MENU", 12,
                new Color(0.55f, 0.20f, 0.20f, 1f), Color.white,
                new Vector2(0.90f, 0.15f), new Vector2(0.99f, 0.85f), Vector2.zero, Vector2.zero,
                () =>
                {
                    PlayerMenuUI.Instance?.OpenPause();
                });
            HollywoodUiTheme.StyleButton(pauseButton);

            // Role Banner under Top Bar
            _roleBar = UiFactory.CreatePanel(
                edges,
                "RoleBanner",
                new Vector2(0.32f, 0.84f),
                new Vector2(0.68f, 0.90f),
                Vector2.zero,
                Vector2.zero,
                new Color(.028f, .038f, .048f, .86f));

            _roleBannerText = UiFactory.CreateText(_roleBar, "RoleBannerText", "ROLE: ASSIGNING...", 16, TextAnchor.MiddleCenter,
                Color.white, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(_roleBannerText, true);

            // Left Roster Panel
            _rosterPanel = UiFactory.CreatePanel(
                edges,
                "RosterPanel",
                new Vector2(0.01f, 0.56f),
                new Vector2(0.27f, 0.89f),
                Vector2.zero,
                Vector2.zero,
                new Color(.028f, .038f, .048f, .82f));

            _rosterText = UiFactory.CreateText(_rosterPanel, "RosterText", "", 13, TextAnchor.UpperLeft,
                new Color(0.88f, 0.92f, 0.96f, 1f),
                Vector2.zero, Vector2.one, new Vector2(16f, 10f), new Vector2(-12f, -10f));
            _rosterText.supportRichText = true; _rosterText.lineSpacing = 1.25f;
            HollywoodUiTheme.ApplyDisplayFont(_rosterText, false);
            // A coral edge, like the other cards.
            UiFactory.CreatePanel(_rosterPanel, "RosterAccent", Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(4f, 0f), HollywoodUiTheme.Coral);

            // Bottom-Left Vitals, Inventory & Controls Legend
            _vitalsPanel = UiFactory.CreatePanel(
                edges,
                "VitalsPanel",
                new Vector2(0.01f, 0.025f),
                new Vector2(0.3f, 0.15f),
                Vector2.zero,
                Vector2.zero,
                new Color(.028f, .038f, .048f, .82f));
            // The pre-match loadout card, styled like the in-match cards: a coral edge and a thin health line.
            UiFactory.CreatePanel(_vitalsPanel, "VitalsAccent", Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(4f, 0f), HollywoodUiTheme.Coral);

            RectTransform hpBarBg = UiFactory.CreatePanel(
                _vitalsPanel,
                "HealthBarBg",
                new Vector2(0.05f, 0.84f),
                new Vector2(0.96f, 0.9f),
                Vector2.zero,
                Vector2.zero,
                new Color(0.22f, 0.08f, 0.08f, 1f));
            _healthBarBgImage = hpBarBg.GetComponent<Image>();

            // Lost health lingers as a pale chip behind the fill, then drains away.
            _healthChipImage = UiFactory.CreatePanel(
                hpBarBg,
                "HealthBarChip",
                Vector2.zero,
                Vector2.one,
                Vector2.zero,
                Vector2.zero,
                HealthChipColor).GetComponent<Image>();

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
                "",
                12,
                TextAnchor.UpperLeft,
                new Color(.88f, .92f, .96f, 1f),
                new Vector2(0.05f, 0.04f),
                new Vector2(0.96f, 0.8f),
                Vector2.zero,
                Vector2.zero);
            _vitalsAndInventoryText.supportRichText = true; _vitalsAndInventoryText.lineSpacing = 1.2f;
            HollywoodUiTheme.ApplyDisplayFont(_vitalsAndInventoryText, false);

            // Center Interaction Prompt
            _promptPanel = UiFactory.CreatePanel(
                edges,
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

            BuildOnlineHud(edges);
            BuildHelp(canvas.transform);
            BuildRoleHud(canvas.transform);
            BuildReceiptHud(canvas.transform);
            BuildResultsOverlay(canvas.transform);
            SkinLobbyHud();
            SkinResults();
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
                UpdatePhoneHud(match, local);
            }

            if (local != null && local.IsSpawned)
            {
                UpdateLocalPlayerHud(local);
            }
        }

        // Where a controller's focus rests, after the match's own Update: the event system runs early in a frame, so a phase that
        // changes this frame has to have let go of the old focus by the time it next looks. A press landing on that very frame would
        // otherwise hit READY or START MATCH.
        private void LateUpdate()
        {
            var match = MatchStateNetwork.Instance;
            var local = NetworkPlayerCharacter.LocalPlayer;
            if (match != null && match.IsSpawned)
            {
                bool playing=match.Phase.Value==MatchPhase.Playing;
                // The pre-match scene or briefing has the screen, and a press skips it. That press mustn't land on the button
                // underneath as well: in a lobby that's READY, and un-readying cancels everyone's countdown.
                bool presenting=MatchCutsceneDirector.OwnsCamera||MatchBriefingHud.OnScreen;
                bool menuOpen=PlayerMenuUI.IsOpen||SurvivorSelectionUI.BlocksInput;
                _hudInput.interactable=!menuOpen&&!presenting;
                _hudInput.blocksRaycasts=!menuOpen&&!presenting;
                // Once a countdown is on, players are pressing buttons ready to go, and a controller's focus would catch them: PAUSE is all
                // a solo match has there, and online it's READY, where un-readying calls everyone's countdown off. The D-pad brings the
                // lobby's buttons back for someone who wants them (a rematch has no other time to change role or character).
                bool counting=match.Phase.Value==MatchPhase.Countdown;
                var pad=UnityEngine.InputSystem.Gamepad.current;
                _padAskedForHud=counting&&(_padAskedForHud||(!presenting&&!menuOpen&&pad!=null&&pad.dpad.ReadValue()!=Vector2.zero));
                bool padOffHud=playing||presenting||(counting&&!MatchBriefingRules.PadOnHudInCountdown(SoloMatch.Active,_padAskedForHud,match.PhaseTimer.Value));
                var system=UnityEngine.EventSystems.EventSystem.current;
                if(system!=null)system.sendNavigationEvents=!padOffHud||menuOpen;
                if(!menuOpen && !padOffHud)
                {
                    if(_navigationPhase!=match.Phase.Value)
                        UiNavigation.Wire(match.Phase.Value==MatchPhase.Results?_resultsOverlay:HudRoot,match.Phase.Value==MatchPhase.Results?ResultsDefaultSelection:"ReadyButton");
                    else if(_lobbyNavigationDirty&&match.Phase.Value!=MatchPhase.Results)
                        UiNavigation.Wire(HudRoot,SelectedHudItem()??"ReadyButton"); // guests joined or left: keep the current focus
                    else UiNavigation.RestoreFocus(match.Phase.Value==MatchPhase.Results?_resultsOverlay:HudRoot,match.Phase.Value==MatchPhase.Results?ResultsDefaultSelection:"ReadyButton");
                    _lobbyNavigationDirty=false;
                    local?.SetCursorLocked(false);
                }
                else if(padOffHud&&!menuOpen && system!=null)system.SetSelectedGameObject(null);
                _navigationPhase=match.Phase.Value;
            }
        }

        private Transform HudRoot => _hudInput.transform;

        private void UpdateMatchHeader(MatchStateNetwork match)
        {
            // While a player plays, this header is hidden (UpdateRoleHud) and the role HUD's marquee shows the round and
            // timer, so its texts aren't rebuilt (new strings every frame).
            var player = NetworkPlayerCharacter.LocalPlayer;
            if (_roleHudRoot != null && match.Phase.Value == MatchPhase.Playing && player != null && player.IsSpawned) return;
            string phaseLabel = match.Phase.Value switch
            {
                MatchPhase.WaitingForPlayers => "LOBBY: WAITING FOR PLAYERS",
                MatchPhase.Countdown => "MATCH STARTING — GET READY!",
                MatchPhase.Playing when match.IsHangout => "HANGOUT · NO DIDDY, NO CLOCK",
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
            // A countdown rounds up, as the big 3-2-1 does (it showed 00:02 under a big 3).
            if (match.Phase.Value == MatchPhase.Countdown) t = Mathf.Ceil(t);
            int mins = Mathf.FloorToInt(t / 60f);
            int secs = Mathf.FloorToInt(t % 60f);
            if (_topTimerText != null) _topTimerText.text = $"{mins:00}:{secs:00}";

            if (_topEndpointText != null && SessionController.Instance != null)
            {
                string mode = SessionController.Instance.ActiveService != null &&
                              SessionController.Instance.ActiveService.Mode == SessionMode.MultiplayerRelay
                    ? "Relay Code"
                    : "Direct IP";
                _topEndpointText.text = _developerHud ? $"{mode}: {SessionController.Instance.ActiveJoinCodeOrAddress}"
                    : SoloMatch.Active ? $"{MapLabel} · SOLO · {SoloMatch.Difficulty.ToString().ToUpperInvariant()}" : MapLabel;
            }
        }

        private void UpdateRoster(MatchStateNetwork match)
        {
            // Rebuilt every frame while it's on screen; hidden (most of a match) it waits, and UpdatePresentationHud
            // refreshes it the moment it shows again.
            if (_rosterText == null || !_rosterText.transform.parent.gameObject.activeSelf) return;
            int maxCap = GameConfig.Instance != null ? GameConfig.Instance.maxPlayers : 5;
            StringBuilder sb = new StringBuilder();
            bool lobby = match.Phase.Value == MatchPhase.WaitingForPlayers || match.Phase.Value == MatchPhase.Countdown;
            sb.AppendLine($"<color=#E8573A><b>{MapLabel}</b></color>  <color=#AAB4B8>{(lobby ? "LOBBY" : match.IsHangout ? "HANGOUT" : "PARTY")}  {match.Players.Count}/{maxCap}</color>");
            sb.AppendLine();

            // Only a lobby that mixes PC and phone players tags names with their platform.
            var firstPlatform = PlayerPlatform.Unknown;
            bool mixedPlatforms = false;
            for (int i = 0; i < match.Players.Count; i++)
            {
                var platform = match.Players[i].platform;
                if (platform == PlayerPlatform.Unknown) continue;
                if (firstPlatform == PlayerPlatform.Unknown) firstPlatform = platform;
                else if (platform != firstPlatform) { mixedPlatforms = true; break; }
            }

            for (int i = 0; i < match.Players.Count; i++)
            {
                var p = match.Players[i];
                string role = p.role switch
                {
                    PlayerRole.Hunter => "<color=#E8573A>DIDDY</color>",
                    PlayerRole.Survivor => "<color=#9FC7D8>GUEST</color>",
                    PlayerRole.Spectator => "<color=#AAB4B8>WATCHING</color>",
                    _ => "<color=#AAB4B8>—</color>"
                };

                string state = !p.isConnected ? $"<color=#F2C14E>RECONNECTING {Mathf.CeilToInt((float)(p.reconnectDeadline - match.NetworkManager.ServerTime.Time))}s</color>"
                    : lobby ? (p.isReady ? "<color=#7FD38A>READY</color>" : "<color=#AAB4B8>NOT READY</color>")
                    : !p.isAlive
                    ? (match.IsEscaped(p.clientId) ? "<color=#7FD38A>ESCAPED</color>" : "<color=#E8573A>OUT</color>")
                    : (p.isHidden ? "<color=#AAB4B8>HIDDEN</color>" : $"<color=#E8EEF0>{p.health} HP</color>");

                string platformTag = mixedPlatforms && p.platform != PlayerPlatform.Unknown ? $"  <color=#AAB4B8>{PlayerPlatforms.Tag(p.platform)}</color>" : "";
                sb.AppendLine($"{role}   <b>{p.playerName}</b>{platformTag}   {state}");
            }
            _rosterText.text = sb.ToString();
        }

        // The pre-cast banner, rebuilt only when what it says would change (it names the next Diddy).
        private (PlayerRole known, PlayerRole preference, bool solo, ulong next, string name, ulong me) _lobbyBannerKey;
        private string _lobbyBannerText;
        private string LobbyBannerText(MatchStateNetwork match, NetworkPlayerCharacter local, PlayerRole known, PlayerRole preference)
        {
            if (match != null && match.AiHunterMode.Value) return "CO-OP — SURVIVE AI DIDDY TOGETHER";
            ulong next = match != null ? match.NextDiddy.Value : ulong.MaxValue;
            string name = next != ulong.MaxValue ? match.NextDiddyName : null;
            var key = (known, preference, SoloMatch.Active, next, name, local.SessionClientId);
            if (_lobbyBannerText == null || !_lobbyBannerKey.Equals(key))
            {
                _lobbyBannerKey = key;
                _lobbyBannerText = DiddyRotationRules.LobbyBanner(known, preference, SoloMatch.Active, name, next != ulong.MaxValue && next == local.SessionClientId);
            }
            return _lobbyBannerText;
        }

        private void UpdateLocalPlayerHud(NetworkPlayerCharacter local)
        {
            // The role banner and the vitals text sit on panels that are hidden while playing (UpdateRoleHud has just set
            // them): their texts are only built while they show.
            if (_roleBannerText != null && _roleBannerText.gameObject.activeInHierarchy)
            {
                if (!local.IsAlive.Value)
                {
                    _roleBannerText.text = $"ELIMINATED — SPECTATING ([{GameControls.SpectateLabel}] to Cycle Camera)";
                    _roleBannerText.color = new Color(1f, 0.35f, 0.35f, 1f);
                }
                else
                {
                    // Roles are only cast as the match starts (Diddy goes round the lobby, DiddyRotationRules): before that
                    // everyone stands in as a guest, so the banner says what they asked for, not "SURVIVOR" for all.
                    var match = MatchStateNetwork.Instance;
                    bool cast = match != null && (match.Phase.Value == MatchPhase.Playing || match.Phase.Value == MatchPhase.Results);
                    if (cast && local.Role.Value == PlayerRole.Spectator)
                    {
                        _roleBannerText.text = "SPECTATOR — Watching Active Match";
                        _roleBannerText.color = Color.gray;
                    }
                    else
                    {
                        PlayerRole known = cast ? local.Role.Value
                            : !SoloMatch.Active ? PlayerRole.None
                            : SoloMatch.Role == SoloRole.Hunter ? PlayerRole.Hunter : SoloMatch.Role == SoloRole.Survivor ? PlayerRole.Survivor : PlayerRole.None;
                        PlayerRole preference = match != null ? match.PreferredRoleFor(local.OwnerClientId) : PlayerRole.None;
                        _roleBannerText.text = LobbyBannerText(match, local, known, preference);
                        PlayerRole leaning = known != PlayerRole.None ? known : preference;
                        _roleBannerText.color = leaning == PlayerRole.Hunter ? new Color(0.96f, 0.78f, 0.25f, 1f)
                            : leaning == PlayerRole.Survivor ? new Color(0.38f, 0.88f, 0.96f, 1f) : new Color(.95f, .93f, .88f, 1f);
                    }
                }
            }

            int maxHp = GameConfig.Instance != null ? GameConfig.Instance.survivorMaxHealth : 100;
            float hpPct = Mathf.Clamp01((float)local.Health.Value / maxHp);
            UpdateHealthBar(local, hpPct);

            if (_vitalsAndInventoryText != null && _vitalsAndInventoryText.gameObject.activeInHierarchy)
            {
                _vitalsAndInventoryText.text = CompactVitals(local, maxHp);
            }

            if (_interactionPromptText != null)
            {
                UpdateCompactInteractionPrompt(local);
            }
        }

    }
}
