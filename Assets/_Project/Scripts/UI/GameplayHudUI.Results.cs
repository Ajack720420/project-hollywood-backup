using System.Text;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    public partial class GameplayHudUI
    {
        private Text _resultsDisplayText;
        // The report arrives rather than appearing: the overlay fades up, the card slides in from the left, the solo score
        // counts up.
        private CanvasGroup _resultsGroup;
        private RectTransform _resultsCard;
        private float _resultsShownAt;
        private bool _resultsTimeoutTriggered;
        private const float ResultsArrive = .55f, ScoreCountDelay = .35f, ScoreCountSeconds = 1.1f, GuestResultsTimeout = 60f;

        private float ResultsAge => Time.unscaledTime - _resultsShownAt;

        private string ResultsDefaultSelection => _rematchButton != null && _rematchButton.interactable
            ? "RematchButton"
            : "ResultsMenuButton";

        private void BuildResultsOverlay(Transform parent)
        {
            _resultsOverlay = UiFactory.CreatePanel(parent, "ResultsOverlay", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0f));

            RectTransform backdrop = UiFactory.CreatePanel(_resultsOverlay, "CinematicBackdrop", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, Color.white);
            Image backdropImage = backdrop.GetComponent<Image>();
            HollywoodUiTheme.ApplyMansionBackdrop(backdropImage);
            backdropImage.raycastTarget = true;

            UiFactory.CreatePanel(_resultsOverlay, "SceneShade", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, new Color(.012f, .018f, .027f, .28f));

            RectTransform card = UiFactory.CreatePanel(_resultsOverlay, "ResultsCard",
                new Vector2(.045f, .055f), new Vector2(.545f, .945f), Vector2.zero, Vector2.zero,
                new Color(.022f, .030f, .040f, .62f));
            card.GetComponent<Image>().raycastTarget = false;
            _resultsCard = card;
            _resultsGroup = _resultsOverlay.gameObject.AddComponent<CanvasGroup>();

            UiFactory.CreatePanel(card, "WarmAccentRule", new Vector2(.065f, .847f), new Vector2(.23f, .854f),
                Vector2.zero, Vector2.zero, new Color(.91f, .34f, .22f, 1f));

            _resultsEyebrowText = ResultText(card, "ResultsEyebrow", "MATCH REPORT   /   MANSION", 12,
                TextAnchor.MiddleLeft, new Color(.74f, .78f, .78f), new Vector2(.065f, .88f), new Vector2(.93f, .965f), FontStyle.Bold);

            _resultsTitleText = ResultText(card, "ResultsTitle", "MATCH COMPLETE", 42,
                TextAnchor.MiddleLeft, new Color(.95f, .92f, .85f), new Vector2(.065f, .676f), new Vector2(.935f, .838f), FontStyle.Bold);
            _resultsTitleText.resizeTextForBestFit = true;
            _resultsTitleText.resizeTextMinSize = 27;
            _resultsTitleText.resizeTextMaxSize = 42;
            _resultsTitleText.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, .62f);

            _resultsSummaryText = ResultText(card, "ResultsSummary", "", 17,
                TextAnchor.UpperLeft, new Color(.84f, .86f, .86f), new Vector2(.065f, .556f), new Vector2(.92f, .662f));
            _resultsSummaryText.resizeTextForBestFit = true;
            _resultsSummaryText.resizeTextMinSize = 14;
            _resultsSummaryText.resizeTextMaxSize = 17;
            _resultsSummaryText.verticalOverflow = VerticalWrapMode.Truncate;

            RectTransform statStrip = UiFactory.CreatePanel(card, "KeyStatStrip",
                new Vector2(.052f, .358f), new Vector2(.948f, .525f), Vector2.zero, Vector2.zero,
                new Color(.10f, .12f, .14f, .46f));
            statStrip.GetComponent<Image>().raycastTarget = false;
            UiFactory.CreatePanel(statStrip, "StatTopRule", new Vector2(0f, .965f), new Vector2(1f, 1f),
                Vector2.zero, Vector2.zero, new Color(.91f, .34f, .22f, .92f));

            _resultsMetricLabelText = ResultText(statStrip, "KeyStatLabel", "SOLO SCORE", 11,
                TextAnchor.MiddleLeft, new Color(.70f, .74f, .75f), new Vector2(.045f, .60f), new Vector2(.56f, .91f), FontStyle.Bold);
            _resultsMetricValueText = ResultText(statStrip, "KeyStatValue", "0", 34,
                TextAnchor.MiddleLeft, new Color(.97f, .78f, .34f), new Vector2(.04f, .08f), new Vector2(.57f, .67f), FontStyle.Bold);
            _resultsMetricValueText.resizeTextForBestFit = true;
            _resultsMetricValueText.resizeTextMinSize = 25;
            _resultsMetricValueText.resizeTextMaxSize = 34;

            UiFactory.CreatePanel(statStrip, "StatDivider", new Vector2(.60f, .18f), new Vector2(.603f, .82f),
                Vector2.zero, Vector2.zero, new Color(1f, 1f, 1f, .17f));
            _resultsBadgeText = ResultText(statStrip, "ResultBadge", "NEW PERSONAL BEST", 13,
                TextAnchor.MiddleLeft, new Color(.93f, .90f, .82f), new Vector2(.65f, .16f), new Vector2(.96f, .84f), FontStyle.Bold);
            _resultsBadgeText.resizeTextForBestFit = true;
            _resultsBadgeText.resizeTextMinSize = 10;
            _resultsBadgeText.resizeTextMaxSize = 13;

            UiFactory.CreatePanel(card, "DetailDivider", new Vector2(.065f, .323f), new Vector2(.935f, .326f),
                Vector2.zero, Vector2.zero, new Color(1f, 1f, 1f, .18f));
            _resultsBreakdownText = ResultText(card, "ResultsBreakdown", "", 13,
                TextAnchor.UpperLeft, new Color(.81f, .84f, .84f), new Vector2(.065f, .187f), new Vector2(.93f, .306f));
            _resultsBreakdownText.resizeTextForBestFit = true;
            _resultsBreakdownText.resizeTextMinSize = 11;
            _resultsBreakdownText.resizeTextMaxSize = 13;
            _resultsBreakdownText.verticalOverflow = VerticalWrapMode.Truncate;

            _resultsFootnoteText = ResultText(card, "ResultsFootnote", "Run it back or return to the main menu.", 12,
                TextAnchor.MiddleLeft, new Color(.67f, .71f, .72f), new Vector2(.065f, .137f), new Vector2(.935f, .175f));
            _resultsFootnoteText.resizeTextForBestFit = true;
            _resultsFootnoteText.resizeTextMinSize = 10;
            _resultsFootnoteText.resizeTextMaxSize = 12;

            _rematchButton = UiFactory.CreateButton(_resultsOverlay, "RematchButton", "PLAY AGAIN", 15,
                new Color(.87f, .30f, .19f, 1f), new Color(.99f, .96f, .91f, 1f),
                new Vector2(.075f, .085f), new Vector2(.29f, .155f), Vector2.zero, Vector2.zero,
                // Free edition: a solo PLAY AGAIN may show one interstitial first (PostMatchAds); otherwise it runs at once.
                () => ProjectHollywood.Ads.PostMatchAds.PlayAgain(() => MatchStateNetwork.Instance?.RequestRematchServerRpc()));
            StyleResultButton(_rematchButton, true);

            Button menuButton = UiFactory.CreateButton(_resultsOverlay, "ResultsMenuButton", "RETURN TO MAIN MENU", 13,
                new Color(.09f, .12f, .15f, .96f), new Color(.91f, .91f, .87f, 1f),
                new Vector2(.305f, .085f), new Vector2(.52f, .155f), Vector2.zero, Vector2.zero,
                () => { ProjectHollywood.Ads.PostMatchAds.LeavingResults(); SessionController.Instance?.LeaveSessionAndReturnToMenu(); });
            StyleResultButton(menuButton, false);

            _resultsDisplayText = ResultText(_resultsOverlay, "ResultsSignature", "FREAK OFF: THE GAME   /   REDUMBRELLA GAMES", 10,
                TextAnchor.MiddleRight, new Color(.89f, .88f, .82f, .82f), new Vector2(.68f, .025f), new Vector2(.975f, .06f), FontStyle.Bold);
            _resultsDisplayText.resizeTextForBestFit = true;
            _resultsDisplayText.resizeTextMinSize = 8;
            _resultsDisplayText.resizeTextMaxSize = 10;

            _resultsOverlay.gameObject.SetActive(false);
            _resultsOverlay.SetAsLastSibling();
        }

        private static Text ResultText(Transform parent, string name, string value, int size, TextAnchor alignment,
            Color color, Vector2 anchorMin, Vector2 anchorMax, FontStyle style = FontStyle.Normal)
        {
            Text text = UiFactory.CreateText(parent, name, value, size, alignment, color,
                anchorMin, anchorMax, Vector2.zero, Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(text);
            text.fontStyle = style;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.raycastTarget = false;
            return text;
        }

        private static void StyleResultButton(Button button, bool primary)
        {
            Text label = button.GetComponentInChildren<Text>();
            if (label != null)
            {
                HollywoodUiTheme.ApplyDisplayFont(label, true);
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 10;
                label.resizeTextMaxSize = primary ? 15 : 13;
            }

            HollywoodUiTheme.StyleButton(button, primary);
        }

        private void UpdateResultsOverlay(MatchStateNetwork match)
        {
            if (_resultsOverlay == null) return;
            bool show = match.Phase.Value == MatchPhase.Results;
            if (_resultsOverlay.gameObject.activeSelf != show)
            {
                _resultsOverlay.gameObject.SetActive(show);
                if (show) { _resultsOverlay.SetAsLastSibling(); _resultsShownAt = Time.unscaledTime; _resultsTimeoutTriggered = false; }
            }
            if (!show) return;
            float arrive = Mathf.Clamp01(ResultsAge / ResultsArrive);
            float eased = 1f - (1f - arrive) * (1f - arrive) * (1f - arrive);
            if (_resultsGroup != null) _resultsGroup.alpha = eased;
            if (_resultsCard != null) _resultsCard.anchoredPosition = new Vector2(-40f * (1f - eased), 0f);

            MatchWinReason reason = match.WinReason.Value;
            _resultsTitleText.text = reason switch
            {
                MatchWinReason.HunterEliminatedAll => "THE HUNTER WINS",
                MatchWinReason.SurvivorsOutlastedTimer => "SURVIVORS ESCAPE & WIN",
                MatchWinReason.SurvivorsEscaped => "THE GUESTS GET OUT",
                MatchWinReason.PartyNeverEnds => "THE PARTY NEVER ENDS",
                _ => "MATCH COMPLETE"
            };
            _resultsEyebrowText.text = SoloMatch.Active
                ? $"THE DAILY LEAK  ·  LATE EDITION   /   {MapLabel}   ·   SOLO {SoloMatch.Difficulty.ToString().ToUpperInvariant()}"
                : $"THE DAILY LEAK  ·  LATE EDITION   /   {MapLabel}   ·   ONLINE";
            _resultsSummaryText.text = reason switch
            {
                MatchWinReason.HunterEliminatedAll when match.ReceiptMode.Value => "Every guest was caught before the raid could arrive.",
                MatchWinReason.HunterEliminatedAll => "Every survivor was caught before the final round was over.",
                MatchWinReason.SurvivorsOutlastedTimer => "The guests held on through all three rounds and made it out together.",
                MatchWinReason.SurvivorsEscaped => "The evidence got out. The raid began. Enough of the party made it through the gate.",
                MatchWinReason.PartyNeverEnds when match.EscapedCount.Value > 0 =>
                    $"Only {match.EscapedCount.Value} guest{(match.EscapedCount.Value == 1 ? "" : "s")} made it through the gate. Not enough: the rest are still at the party.",
                MatchWinReason.PartyNeverEnds => "The timer ran out with the gates locked. Nobody made it out this time.",
                _ => "The host ended the current round."
            };

            StringBuilder details = new StringBuilder();
            if (SoloMatch.Active)
            {
                SoloResult result = SoloMatch.LastResult;
                _resultsMetricLabelText.text = result.valid ? "SOLO SCORE" : "NO SCORE AWARDED";
                float counted = Mathf.Clamp01((ResultsAge - ScoreCountDelay) / ScoreCountSeconds);
                counted = 1f - (1f - counted) * (1f - counted) * (1f - counted);
                _resultsMetricValueText.text = result.valid ? Mathf.RoundToInt(result.score * counted).ToString("N0") : "—";
                _resultsBadgeText.text = result.valid
                    ? $"{result.rank.ToUpperInvariant()}\n{(result.newBest ? "NEW PERSONAL BEST" : $"PERSONAL BEST  {result.best:N0}")}"
                    : "MATCH ENDED EARLY";

                if (!string.IsNullOrWhiteSpace(result.breakdown))
                    details.Append(result.breakdown.Replace("\n", "   ·   "));
                if (result.dare != DiddyDare.None)
                {
                    if (details.Length > 0) details.Append("\n");
                    details.Append(result.dareDone
                        ? $"DARE COMPLETE   ·   {DiddyDareRules.Title(result.dare).ToUpperInvariant()}"
                        : $"DARE FAILED   ·   {DiddyDareRules.Title(result.dare)}");
                }
                _resultsFootnoteText.text = "Run it back or return to the menu to change your setup.";
            }
            else
            {
                if (match.ReceiptMode.Value)
                {
                    _resultsMetricLabelText.text = "PHOTOS UPLOADED";
                    _resultsMetricValueText.text = $"{match.ReceiptsLeaked.Value}/{match.ReceiptsRequired.Value}";
                    _resultsBadgeText.text = $"GUESTS OUT\n{match.EscapedCount.Value}";
                    details.Append($"Photos uploaded  {match.ReceiptsLeaked.Value}/{match.ReceiptsRequired.Value}   ·   Guests escaped  {match.EscapedCount.Value}/{match.EscapesNeededToWin} needed to win");
                }
                else
                {
                    _resultsMetricLabelText.text = "PLAYERS IN MATCH";
                    _resultsMetricValueText.text = match.Players.Count.ToString();
                    _resultsBadgeText.text = reason == MatchWinReason.HunterEliminatedAll ? "HUNTER VICTORY" : "GUEST VICTORY";
                    details.Append("Three rounds   ·   Party survival");
                }

                string highlights = match.MatchHighlights.Value.ToString();
                if (!string.IsNullOrWhiteSpace(highlights))
                {
                    if (details.Length > 0) details.Append("\n");
                    details.Append(highlights.Replace("\n", "   ·   "));
                }
                // This player's own secret dare (the highlights above name everyone who pulled theirs off).
                if (DiddyDares.Mine != DiddyDare.None)
                {
                    if (details.Length > 0) details.Append("\n");
                    details.Append(DiddyDares.MineDone
                        ? $"YOUR DARE   ·   {DiddyDareRules.Title(DiddyDares.Mine).ToUpperInvariant()}   ·   PULLED OFF"
                        : $"YOUR DARE   ·   {DiddyDareRules.Title(DiddyDares.Mine)}   ·   not this time ({DiddyDareRules.Goal(DiddyDares.Mine)})");
                }
                string footnote = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer
                    ? "Start a rematch now or return to the main menu."
                    : "The host can start a rematch, or you can return to the main menu.";
                // Diddy goes round (DiddyRotationRules): who the rematch casts, so they can pass in the countdown.
                var me = ProjectHollywood.Player.NetworkPlayerCharacter.LocalPlayer;
                string next = DiddyRotationRules.ResultsNextLine(match.NextDiddyName,
                    me != null && match.NextDiddy.Value != ulong.MaxValue && match.NextDiddy.Value == me.SessionClientId);
                _resultsFootnoteText.text = next.Length > 0 ? footnote + "   " + next + "." : footnote;
            }

            string receiptSummary = ReceiptResultsSummary(match).Trim();
            if (!string.IsNullOrEmpty(receiptSummary) && !SoloMatch.Active && !match.ReceiptMode.Value)
            {
                if (details.Length > 0) details.Append("\n");
                details.Append(receiptSummary);
            }
            _resultsBreakdownText.text = details.ToString();

            if (_rematchButton != null)
            {
                bool canRematch = SoloMatch.Active || (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer);
                int waitRemaining = Mathf.CeilToInt(Mathf.Max(0f, GuestResultsTimeout - ResultsAge));
                Text rematchLabel = _rematchButton.GetComponentInChildren<Text>();
                if (rematchLabel != null)
                    rematchLabel.text = SoloMatch.Active ? "PLAY AGAIN" : canRematch ? "PLAY REMATCH" : $"WAITING FOR HOST ({waitRemaining}s)";
                _rematchButton.interactable = canRematch && !ProjectHollywood.Ads.PostMatchAds.Busy;
                if (!canRematch && !_resultsTimeoutTriggered && ResultsAge >= GuestResultsTimeout)
                {
                    _resultsTimeoutTriggered = true;
                    ProjectHollywood.Ads.PostMatchAds.LeavingResults();
                    SessionController.Instance?.LeaveSessionAndReturnToMenu();
                }
            }
        }
    }
}
