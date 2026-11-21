using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    public partial class GameplayHudUI
    {
        private RectTransform _phoneSummary;
        private Text _phoneVitals, _phoneObjective;
        private Image _phoneHealth;
        private Canvas _phoneAbilitiesCanvas;
        private GraphicRaycaster _phoneAbilitiesRaycaster;
        private readonly KeyedText<(bool alive, bool escaped, bool hunter, int current, int max)> _phoneVitalsCache =
            new KeyedText<(bool, bool, bool, int, int)>();
        private readonly KeyedText<(string action, bool raid, int current, int target)> _phoneObjectiveCache =
            new KeyedText<(string, bool, int, int)>();
        private bool _feedWasPhone;
        private (bool phone, Vector2 size, string text, Vector2 cardAt, Vector2 cardSize) _noticeLayout;

        private void UpdatePhoneHud(MatchStateNetwork match, NetworkPlayerCharacter local)
        {
            bool phone = PhoneHudLayout.MatchHud;
            if (phone != _feedWasPhone) { _feedChanged = true; _feedWasPhone = phone; }
            bool expanded = phone && TouchControls.Active && PhoneHudLayout.ActionsExpanded;
            bool playing = match.Phase.Value == MatchPhase.Playing;
            bool visible = playing && local != null && local.IsSpawned && IsEssentialHudVisible && !PlayerMenuUI.IsOpen;
            // HUD hidden on a touch screen: the vitals (phone summary or status card) and the tray stay; the rest goes.
            bool essentials = TouchEssentialsOnly(playing && local != null && local.IsSpawned);
            _identityPanel.gameObject.SetActive(!phone && !essentials && IsHudDetailsVisible);
            if (essentials) _conditionPanel.gameObject.SetActive(false);
            _statusPanel.gameObject.SetActive(!phone);
            _abilityTray.gameObject.SetActive(!phone || expanded);
            if (phone) _hudTogglePanel.gameObject.SetActive(false);
            LayoutNoticeFeed(phone, visible && IsHudDetailsVisible);
            if (phone) _objectiveStrip.gameObject.SetActive(visible && match.ReceiptMode.Value && expanded);
            // The expanded actions and roster take turns using the left side of a phone.
            if (expanded) { _showRoster = false; _rosterPanel.gameObject.SetActive(false); }
            Transform objectiveParent = phone ? _roleHudRoot : _receiptRoot;
            if (_objectiveStrip.parent != objectiveParent) _objectiveStrip.SetParent(objectiveParent, false);

            if (_phoneAbilitiesCanvas == null && phone)
            {
                // The wider phone tray crosses the move zone on the separate touch canvas (order 20).
                // Lift its raycasts above that zone, while staying below the pause menu (order 100).
                _phoneAbilitiesCanvas = _abilityTray.gameObject.AddComponent<Canvas>();
                _phoneAbilitiesCanvas.overrideSorting = true; _phoneAbilitiesCanvas.sortingOrder = 25;
                _phoneAbilitiesRaycaster = _abilityTray.gameObject.AddComponent<GraphicRaycaster>();
            }
            if (_phoneAbilitiesCanvas != null)
            {
                // Only the sorting lift switches: a disabled nested canvas hides the whole tray, which a touch screen with a
                // controller in use (PC HUD, PhoneHudLayout.MatchHud) still shows.
                _phoneAbilitiesCanvas.overrideSorting = phone;
            }
            if (_phoneSummary != null) _phoneSummary.gameObject.SetActive(phone && (visible || essentials));
            if (!phone || !(visible || essentials)) return;

            UpdatePhoneSummary(match, local, Mathf.Min(310, _compactCanvasSize.x * .29f), Mathf.Clamp(_compactCanvasSize.x * .02f, 18, 30));
            _phoneSummary.gameObject.SetActive(true);
        }

        private void UpdatePhoneSummary(MatchStateNetwork match, NetworkPlayerCharacter local, float width, float margin)
        {
            if (_phoneSummary == null)
            {
                _phoneSummary = Panel(_roleHudRoot, "Phone essentials", Vector2.zero, Vector2.one, new Color(.025f, .032f, .039f, .92f));
                _phoneVitals = Label(_phoneSummary, "Vitals", "", 18, FontStyle.Bold, HudPaper, new Vector2(0, .63f), Vector2.one);
                _phoneObjective = Label(_phoneSummary, "Next objective", "", 14, FontStyle.Normal, HudPaper, Vector2.zero, new Vector2(1, .61f));
                _phoneVitals.rectTransform.offsetMin = new Vector2(12, 4);
                _phoneVitals.rectTransform.offsetMax = new Vector2(-12, -2);
                _phoneObjective.rectTransform.offsetMin = new Vector2(12, 8);
                _phoneObjective.rectTransform.offsetMax = new Vector2(-12, -2);
                _phoneObjective.horizontalOverflow = HorizontalWrapMode.Wrap;
                _phoneObjective.verticalOverflow = VerticalWrapMode.Truncate;
                _phoneObjective.resizeTextForBestFit = true;
                _phoneObjective.resizeTextMinSize = 12; _phoneObjective.resizeTextMaxSize = 14;
                _phoneHealth = Panel(_phoneSummary, "Health", Vector2.zero, new Vector2(1, .04f), HollywoodUiTheme.Coral).GetComponent<Image>();
            }
            Place(_phoneSummary, Vector2.up, Vector2.up, new Vector2(margin, -12), new Vector2(width, 104));
            bool hunter = local.Role.Value == PlayerRole.Hunter;
            bool alive = local.IsAlive.Value && !local.HasEscaped.Value && (hunter || local.Role.Value == PlayerRole.Survivor);
            int maxHp = GameConfig.Instance != null ? GameConfig.Instance.survivorMaxHealth : 100;
            _phoneVitalsCache.Show(_phoneVitals, (alive, local.HasEscaped.Value, hunter, hunter ? local.OilGunPressure.Value : local.Health.Value,
                hunter ? local.OilGunCapacity : maxHp), k => k.escaped ? "YOU ESCAPED" : !k.alive ? "SPECTATING" : k.hunter
                    ? $"DIDDY  ·  OIL {k.current}/{k.max}" : $"HP {k.current}/{k.max}");
            float resource = hunter ? (float)local.OilGunPressure.Value / Mathf.Max(1, local.OilGunCapacity)
                : (float)local.Health.Value / Mathf.Max(1, maxHp);
            _phoneHealth.rectTransform.anchorMax = new Vector2(alive ? Mathf.Clamp01(resource) : 0, .04f);
            if (!match.ReceiptMode.Value) _phoneObjective.text = !alive ? "Watch the remaining players"
                : hunter ? "Track the remaining guests" : "Stay alive until time runs out";
            else
            {
                bool raid = match.Raid.Value != RaidStage.None;
                _phoneObjectiveCache.Show(_phoneObjective, (ReceiptPrimaryAction(match, local), raid,
                    raid ? match.EscapedCount.Value : match.ReceiptsLeaked.Value,
                    raid ? match.EscapesNeededToWin : match.ReceiptsRequired.Value),
                    k => k.action + "\n" + (k.raid ? $"ESCAPED: {k.current}/{k.target} NEEDED" : $"PHOTOS UPLOADED: {k.current}/{k.target}"));
            }
        }

        private void LayoutNoticeFeed(bool phone, bool visible)
        {
            bool show = visible && !string.IsNullOrEmpty(_feedText.text);
            _feedText.gameObject.SetActive(show); _feedPlate.gameObject.SetActive(show);
            if (!show) return;
            var key = (phone, _compactCanvasSize, _feedText.text, _objectiveStrip.anchoredPosition, _objectiveStrip.rect.size);
            if (_noticeLayout.Equals(key)) return;
            _noticeLayout = key;
            Vector2 anchor = phone ? new Vector2(.5f, 1f) : Vector2.one;
            float width = phone ? Mathf.Min(440f, _compactCanvasSize.x * .48f) : _objectiveStrip.rect.width;
            Vector2 at = phone ? new Vector2(0f, -126f)
                : new Vector2(_objectiveStrip.anchoredPosition.x, _objectiveStrip.anchoredPosition.y - _objectiveStrip.rect.height - 10f);
            _feedText.alignment = phone ? TextAnchor.UpperCenter : TextAnchor.UpperLeft;
            Place(_feedText.rectTransform, anchor, anchor, at, new Vector2(width - 20f, 140f));
            float height = Mathf.Clamp(_feedText.preferredHeight + 16f, 32f, phone ? 80f : 140f);
            Place(_feedPlate, anchor, anchor, at, new Vector2(width, height));
            Vector2 textAt = at + new Vector2(phone ? 0f : -10f, -8f);
            Place(_feedText.rectTransform, anchor, anchor, textAt, new Vector2(width - 20f, height - 16f));
        }
    }
}
