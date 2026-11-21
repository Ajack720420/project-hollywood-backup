using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    public partial class GameplayHudUI
    {
        private RectTransform _conditionPanel, _promptKeyPanel;
        private Text _conditionText, _promptKeyText;
        private CanvasGroup _hudHintFade;
        private Vector2 _compactCanvasSize;
        private float _compactTopReach;
        private float _hudEnteredAt;
        private bool _compactWasPlaying;
        private bool _compactPhone;
        private static readonly Color HudInk = new Color(.025f, .032f, .039f, .72f);
        private static readonly Color HudPaper = new Color(.94f, .93f, .88f);

        // Sizes are canvas units, so wide monitors gain view space instead of larger HUD cards.
        private static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor; rect.pivot = pivot;
            rect.sizeDelta = size; rect.anchoredPosition = position;
        }
        private static void FitLabel(Text text, int size, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            text.fontSize = size; text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate;
        }
        private void BuildCompactRolePresentation()
        {
            _identityPanel.GetComponent<Image>().color = HudInk;
            _statusPanel.GetComponent<Image>().color = HudInk;
            FitLabel(_identityTitle, 15); FitLabel(_identityObjective, 12);
            FitLabel(_roundLabel, 11, TextAnchor.MiddleCenter); FitLabel(_timerLabel, 23, TextAnchor.MiddleCenter);
            FitLabel(_statusPrimary, 12); FitLabel(_statusSecondary, 11);
            _identityTitle.color = _statusPrimary.color = _timerLabel.color = HudPaper;
            _hudTogglePanel.GetComponent<Image>().color = Color.clear;
            _hudHintFade = _hudTogglePanel.gameObject.AddComponent<CanvasGroup>();
            FitLabel(_hudToggleLabel, 11);
            _conditionPanel = Panel(_roleHudRoot, "ConditionBadge", Vector2.zero, Vector2.one, HudInk);
            _conditionText = Label(_conditionPanel, "ConditionText", "", 11, FontStyle.Bold, HudPaper, Vector2.zero, Vector2.one);
            _conditionPanel.gameObject.SetActive(false);
            foreach (var cell in _hunterAbilities) CompactAbility(cell);
            foreach (var cell in _survivorAbilities) CompactAbility(cell);

            _promptPanel.GetComponent<Image>().color = new Color(.025f, .032f, .039f, .88f);
            _promptKeyPanel = Panel(_promptPanel, "InteractionKeyBadge", Vector2.zero, Vector2.one, HudPaper);
            _promptKeyText = Label(_promptKeyPanel, "InteractionKey", "F", 13, FontStyle.Bold, new Color(.08f, .09f, .1f), Vector2.zero, Vector2.one);
            _promptKeyText.alignment = TextAnchor.MiddleCenter;
            FitLabel(_interactionPromptText, 14); _interactionPromptText.color = HudPaper;
            _interactionPromptText.fontStyle = FontStyle.Normal;
            SkinRoleHud();
            LayoutCompactHud();
        }
        private static void CompactAbility(RoleAbilityCell cell)
        {
            FitLabel(cell.Input, 11, TextAnchor.MiddleCenter);
            FitLabel(cell.Title, 12, TextAnchor.MiddleCenter);
            FitLabel(cell.Status, 11, TextAnchor.MiddleCenter);
            cell.Input.rectTransform.anchorMin = new Vector2(.02f, .73f); cell.Input.rectTransform.anchorMax = new Vector2(.98f, 1f);
            cell.Title.rectTransform.anchorMin = new Vector2(.02f, .39f); cell.Title.rectTransform.anchorMax = new Vector2(.98f, .76f);
            cell.Status.rectTransform.anchorMin = new Vector2(.02f, .08f); cell.Status.rectTransform.anchorMax = new Vector2(.98f, .40f);
            cell.Background.rectTransform.offsetMin = new Vector2(2, 0); cell.Background.rectTransform.offsetMax = new Vector2(-2, 0);
        }
        private void BuildCompactObjectivePresentation()
        {
            _objectiveStrip.GetComponent<Image>().color = HudInk;
            FitLabel(_objectiveText, 11, TextAnchor.MiddleLeft);
            _objectiveText.rectTransform.offsetMin = new Vector2(10, 3); _objectiveText.rectTransform.offsetMax = new Vector2(-10, -2);
            _objectiveFill.transform.parent.GetComponent<RectTransform>().anchorMin = new Vector2(.045f, .10f);
            _objectiveFill.transform.parent.GetComponent<RectTransform>().anchorMax = new Vector2(.955f, .15f);
            _objectiveText.rectTransform.anchorMin = new Vector2(0, .22f); _objectiveText.rectTransform.anchorMax = Vector2.one;
            _compactCanvasSize = Vector2.zero; LayoutCompactHud();
        }
        public const float MarqueeScalePc = .82f, MarqueeScalePhone = .66f;
        private void LayoutCompactHud()
        {
            if (_roleHudRoot == null) return;
            var size = _roleHudRoot.rect.size;
            // Touch screens: the pause / talk / emote row owns the top-right corner (TouchControlsHud); it grows with the
            // Touch buttons setting, so a change there lays the HUD out again too.
            float topReach = TouchControls.Active ? TouchControlsHud.TopRowReach : 0f;
            bool phone = PhoneHudLayout.MatchHud;
            if (size.x < 1 || (size == _compactCanvasSize && topReach == _compactTopReach && phone == _compactPhone)) return;
            _compactPhone = phone;
            _compactCanvasSize = size; _compactTopReach = topReach;
            float margin = Mathf.Clamp(size.x * .02f, 18, 30);
            float statusWidth = size.x < 1000 ? 290 : 330;
            float trayWidth = Mathf.Min(650, size.x - statusWidth - margin * 3);
            // Sizes follow the HUD design (Skin): the pass, the marquee, the vitals card over its strip, the ticket tray.
            Place(_identityPanel, Vector2.up, Vector2.up, new Vector2(margin, -18), new Vector2(312, 78));
            // The marquee keeps its designed 228x98 layout and is scaled down as a whole (pivot at its top edge): it read too
            // big for the middle of the screen, especially on a phone.
            var marquee = (RectTransform)_roundLabel.transform.parent;
            Place(marquee, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, phone ? -6 : -10), new Vector2(228, 98));
            marquee.localScale = Vector3.one * (phone ? MarqueeScalePhone : MarqueeScalePc);
            Place(_statusPanel, Vector2.zero, Vector2.zero, new Vector2(margin, 18), new Vector2(statusWidth, 84));
            Place(_abilityTray, Vector2.right, Vector2.right, new Vector2(-margin, 18), new Vector2(trayWidth, 68));
            Place(_hudTogglePanel, Vector2.up, Vector2.up, new Vector2(margin + 2, -100), new Vector2(300, 18));
            Place(_conditionPanel, Vector2.zero, Vector2.zero, new Vector2(margin, 108), new Vector2(190, 22));
            if (_objectiveStrip != null)
                LayoutObjectiveCard(size, phone, topReach, margin);
            if (phone)
            {
                // With the status card at the top, the full bottom edge is available for readable ability targets.
                Place(_abilityTray, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 8), new Vector2(size.x - margin * 2, 70));
                Place(_conditionPanel, Vector2.up, Vector2.up, new Vector2(margin, -100), new Vector2(310, 30));
            }
        }

        private void LayoutObjectiveCard(Vector2 size, bool phone, float topReach, float margin)
        {
            if (phone)
            {
                Place(_objectiveStrip, Vector2.up, Vector2.up, new Vector2(margin, -140), new Vector2(300, 136));
                return;
            }
            float width = Mathf.Clamp(size.x * .26f, 260f, 330f);
            float room = size.x / 2f - 118f - topReach - margin - 16f;
            // Keep the text readable when touch buttons or a larger interface leave less room beside the timer.
            // Move the card below that row instead of squeezing it to a 150-pixel column.
            bool below = room < width;
            Place(_objectiveStrip, Vector2.one, Vector2.one,
                new Vector2(-margin - (below ? 0f : topReach), below ? -124f : -18f), new Vector2(width, 136f));
        }
        private void UpdateCompactRolePresentation(NetworkPlayerCharacter local, bool playing)
        {
            UpdateCompactRoleTexts(local, playing);
            UpdateHudSkin(local, playing);
        }

        private void UpdateCompactRoleTexts(NetworkPlayerCharacter local, bool playing)
        {
            LayoutCompactHud();
            if (playing && !_compactWasPlaying) _hudEnteredAt = Time.unscaledTime;
            _compactWasPlaying = playing;
            UpdateTimerHeartbeat(playing);
            _hudHintFade.alpha = IsGameplayHudVisible ? Mathf.Clamp01(9 - (Time.unscaledTime - _hudEnteredAt)) : .85f;
            _hudToggleLabel.text = GameControls.UsingController || TouchControls.Active ? "PAUSE MENU · CONTROLS & HUD"
                : IsGameplayHudVisible ? "F1 HELP   ·   F2 ROSTER   ·   F3 HIDE HUD" : "F3 SHOW HUD";
            if (local == null || !playing) { _conditionPanel.gameObject.SetActive(false); return; }
            if (!local.IsAlive.Value || (local.Role.Value != PlayerRole.Hunter && local.Role.Value != PlayerRole.Survivor))
            {
                _conditionPanel.gameObject.SetActive(false);
                var watched = local.SpectatedPlayer;
                if (watched == null)
                {
                    if (_statusValue != null) _statusValue.text = "";
                    _statusPrimary.text = local.HasEscaped.Value ? "ESCAPED · SPECTATING" : "ELIMINATED · SPECTATING";
                    _statusSecondary.text = $"[{GameControls.SpectateLabel}] Cycle living players";
                    return;
                }
                // Says who the camera is on, so the view never has to be guessed from a back and a hairstyle.
                bool watchingHunter = watched.Role.Value == PlayerRole.Hunter;
                if (_statusValue != null) _statusValue.text = "";
                _statusPrimary.text = $"WATCHING {SpectatedName(watched)}";
                string state = watchingHunter ? "DIDDY" : watched.IsHidden.Value ? "GUEST · HIDDEN" : $"GUEST · {watched.Health.Value} HP";
                _statusSecondary.text = $"{state}  ·  [{GameControls.SpectateLabel}] Next";
                return;
            }
            bool hunter = local.Role.Value == PlayerRole.Hunter;
            Color accent = hunter ? new Color(.96f, .43f, .28f) : new Color(.40f, .79f, .84f);
            var cells = hunter ? _hunterAbilities : _survivorAbilities;
            foreach (var cell in cells)
            {
                bool locked = DiddyPowerSetRules.IsLockedStatus(cell.Status.text);   // "FIND CASE" (DiddyPowerSetRules)
                cell.Input.text = cell.Input.text.Replace("D-PAD UP", "↑").Replace("D-PAD DOWN", "↓").Replace("D-PAD L", "←").Replace("D-PAD R", "→");
                if (cell.KeyCap == null) cell.Background.color = new Color(.025f, .032f, .039f, locked ? .48f : .72f);
                cell.Title.color = locked ? new Color(.64f, .66f, .65f) : HudPaper;
                cell.Input.color = locked ? new Color(.63f, .59f, .53f) : accent;
                cell.Selection.color = Color.clear;
                if (locked) cell.Status.text = cell.Status.text.Replace("UNLOCK AT ", "LOCK · ").Replace(" ELIMINATIONS", " ELIMS");
            }
            cells[0].Selection.color = accent;
            if (cells[0].KeyCap == null) cells[0].Background.color = new Color(.06f, .075f, .08f, .9f);
            if (hunter)
            {
                // A pad's swing button is always the axe: the wheel's picks show on the fire ticket next door.
                bool pad = GameControls.UsingController;
                cells[0].Title.text = pad ? "AXE" : local.WheelUseSet ? WeaponWheelRules.Name(local.EquippedWeaponSlot)
                    : local.ActiveHunterEquipment.Value switch { HunterEquipment.OilGun => "FIRE OIL", HunterEquipment.Throwable => "THROW OIL", _ => "AXE" };
                if (pad) { if (!local.ActionBusy) cells[0].Status.text = "READY"; }
                else if (local.WheelUseSet) cells[0].Status.text = local.WheelStatus(local.EquippedWeaponSlot, out _);
                else if (!local.ActionBusy && local.ActiveHunterEquipment.Value == HunterEquipment.Throwable)
                    cells[0].Status.text = local.BabyOilCount.Value > 0 ? HudNumbers.LeftReady(local.BabyOilCount.Value) : "NO BOTTLES";
                else if (!local.ActionBusy && local.ActiveHunterEquipment.Value == HunterEquipment.OilGun)
                    cells[0].Status.text = local.OilGunPressure.Value <= 0 ? "RECHARGING" : local.OilFireCooldown.Value > 0 ? HudNumbers.Seconds(local.OilFireCooldown.Value) : "READY";
                _hunterAbilities[1].Title.text = pad ? (local.WheelUseSet ? WeaponWheelRules.Name(local.EquippedWeaponSlot) : "OIL GUN") : "QUICK OIL";
                if (pad && local.WheelUseSet) _hunterAbilities[1].Status.text = local.WheelStatus(local.EquippedWeaponSlot, out _);
                _identityObjective.text = MatchStateNetwork.Instance.ReceiptMode.Value ? ReceiptPrimaryAction(MatchStateNetwork.Instance, local) : "Track every survivor";
            }
            else
            {
                cells[0].Title.text = MatchStateNetwork.HangoutLive ? (local.HangoutGunHeld == HangoutGun.Fists ? "FISTS" : "GUN")
                    : GameControls.UsingController ? "BAT"
                    : local.EquippedSurvivorWeapon.Value switch { SurvivorWeapon.FreezeRay => "FREEZE RAY", SurvivorWeapon.TimeGun => "TIME GUN", _ => "BAT" };
                _survivorAbilities[4].Title.text = local.HeldGadget.Value switch
                {
                    Gadget.PaparazziCamera => "CAMERA", Gadget.Subpoena => "SUBPOENA", Gadget.AirHorn => "AIR HORN",
                    _ => local.GreaseCharges.Value > 0 ? "FRYER OIL" : "GADGET"
                };
                _identityObjective.text = MatchStateNetwork.Instance.ReceiptMode.Value ? ReceiptPrimaryAction(MatchStateNetwork.Instance, local)
                    : MatchStateNetwork.HangoutLive ? HangoutRules.Objective(GameControls.UsingController, TouchControls.Active, GameControls.InteractLabel, GameControls.PadName(PadLayout.Wheel)) : "Hide · heal · outlast the hunter";
            }
            // The first ticket is whatever the attack button uses right now, picture and all.
            if (cells[0].Icon != null && !MatchStateNetwork.HangoutLive)
                cells[0].Icon.Draw(HudIcons.ForSlot(GameControls.UsingController ? (hunter ? WeaponSlot.Axe : WeaponSlot.Bat) : local.EquippedWeaponSlot));
            if (cells[0].Status.text.StartsWith("NO ") || cells[0].Status.text.Contains("EMPTY")) cells[0].Status.color = new Color(.95f, .62f, .47f);
            SkinTickets(cells, accent);
            foreach (var cell in cells) FlashWhenReady(cell, accent);
            string condition = local.FrozenRemaining.Value > 0 ? $"FROZEN  {local.FrozenRemaining.Value:0.0}s" :
                local.IsStunned.Value ? $"STUNNED  {local.StunRemaining.Value:0.0}s" :
                local.IsOilSlowed.Value ? $"OIL SLOWED  {local.OilSlowRemaining.Value:0.0}s" :
                local.TimeSlowRemaining.Value > 0 ? $"TIME SLOWED  {local.TimeSlowRemaining.Value:0.0}s" :
                local.IsHidden.Value ? (local.IsRidingVehicle ? "IN A CAR" : "HIDDEN") : local.IsCloaked.Value ? $"CLOAKED  {local.CloakRemaining.Value:0.0}s" : "";
            // Round three's sweeps (MatchVarietyRules): the last seconds before each one, so a guest can get into hiding.
            var sweepMatch = MatchStateNetwork.Instance;
            bool sweepSoon = condition.Length == 0 && sweepMatch != null && sweepMatch.SweepIn.Value > 0f && sweepMatch.SweepIn.Value <= MatchVarietyRules.SweepWarningSeconds;
            if (sweepSoon) condition = hunter ? $"SWEEP IN {Mathf.CeilToInt(sweepMatch.SweepIn.Value)}s" : $"SECURITY SWEEP IN {Mathf.CeilToInt(sweepMatch.SweepIn.Value)}s · HIDE!";
            _conditionPanel.gameObject.SetActive(condition.Length > 0); _conditionText.text = condition;
            _conditionText.color = sweepSoon ? new Color(1f, .36f, .3f) : local.IsHidden.Value || local.IsCloaked.Value ? new Color(.65f, .87f, .79f) : new Color(1, .68f, .43f);
        }
        private static string SpectatedName(NetworkPlayerCharacter player)
        {
            var match = MatchStateNetwork.Instance;
            ulong id = player.SessionClientId;
            if (match != null)
                for (int i = 0; i < match.Players.Count; i++)
                    if (match.Players[i].clientId == id && match.Players[i].playerName.Length > 0)
                        return match.Players[i].playerName.ToString().ToUpperInvariant();
            return player.Role.Value == PlayerRole.Hunter ? "DIDDY" : "A GUEST";
        }

        // An ability that comes back from a real wait (a cooldown, a recharge, an unlock, a refill) flashes its cell in the
        // role colour, so it reads as ready out of the corner of an eye. Quick waits like the oil gun's refire stay quiet.
        // With Ability-ready sounds on (GAMEPLAY › ASSISTS) the flash also chimes, so it's heard without looking; two
        // abilities coming back together chime once. The texts update with the HUD hidden too, so the chime still plays.
        private const float ReadyFlashMinWait = 1.5f, ReadyFlashSeconds = .5f, ReadyChimeGap = .4f;
        private float _readyChimeAt = -10f;

        private static bool AbilityWaiting(string status) =>
            DiddyPowerSetRules.IsLockedStatus(status) || status.Contains("RECHARGING") || status.StartsWith("NEED ") || status.StartsWith("NO ") ||
            (status.Length > 1 && char.IsDigit(status[0]) && status.EndsWith("s"));

        private void FlashWhenReady(RoleAbilityCell cell, Color accent)
        {
            float now = Time.unscaledTime;
            string status = cell.Status.text;
            if (AbilityWaiting(status)) { if (cell.WaitingSince < 0) cell.WaitingSince = now; }
            else
            {
                // Not on the HUD's first second, so a wait left over from the last match doesn't flash the new one.
                if (cell.WaitingSince >= 0 && status.Contains("READY") && now - cell.WaitingSince >= ReadyFlashMinWait && now - _hudEnteredAt > 1f)
                {
                    cell.ReadyFlashAt = now;
                    if (GameplayAssistPreferences.ReadySounds && now - _readyChimeAt >= ReadyChimeGap && !PlayerMenuUI.IsOpen)
                    {
                        _readyChimeAt = now;
                        ProjectHollywood.Audio.AudioManager.Instance?.Play2D(ProjectHollywood.Audio.SoundCue.AbilityReady, .7f);
                    }
                }
                cell.WaitingSince = -1f;
            }
            float flash = 1f - Mathf.Clamp01((now - cell.ReadyFlashAt) / ReadyFlashSeconds);
            float punch = flash * flash;
            if (cell.Flash != null) cell.Flash.color = new Color(accent.r, accent.g, accent.b, .5f * punch);
            else cell.Background.color = Color.Lerp(cell.Background.color, new Color(accent.r, accent.g, accent.b, .85f), .55f * punch);
            cell.Status.color = Color.Lerp(cell.Status.color, Color.white, punch);
            cell.Title.rectTransform.localScale = Vector3.one * (1f + .14f * punch);
        }

        // The round timer warms to orange in the last thirty seconds. In the final round's last ten (when the clock beeps)
        // each second lands as a white flash and a thump that settles back to red, so the end is felt without reading it.
        private static readonly Color TimerWarm = new Color(1, .52f, .36f), TimerRed = new Color(1, .25f, .2f);
        private int _timerBeatSecond = int.MaxValue;
        private float _timerBeatAt = -10f;

        private void UpdateTimerHeartbeat(bool playing)
        {
            var match = MatchStateNetwork.Instance;
            playing &= match != null;
            // A hangout's clock counts up, so it never runs low.
            float remaining = playing && !match.IsHangout ? Mathf.Max(0f, match.PhaseTimer.Value) : 999f;
            int left = Mathf.CeilToInt(remaining);
            if (!playing || match.CurrentRound.Value != RoundStage.Round3 || left < 1 || left > 10)
            {
                _timerBeatSecond = int.MaxValue;
                _timerLabel.rectTransform.localScale = Vector3.one;
                _timerLabel.color = remaining <= 30 ? TimerWarm : HudPaper;
                return;
            }
            if (left < _timerBeatSecond) { _timerBeatSecond = left; _timerBeatAt = Time.unscaledTime; }
            float settle = Mathf.Clamp01((Time.unscaledTime - _timerBeatAt) / .35f);
            float punch = (1f - settle) * (1f - settle);
            _timerLabel.rectTransform.localScale = Vector3.one * (1f + .22f * punch);
            _timerLabel.color = Color.Lerp(TimerRed, Color.white, punch);
        }

        // The prompt pops in (a quick scale and fade) whenever it appears or says something new.
        private string _promptShown = "";
        private float _promptShownAt = -10f;
        private CanvasGroup _promptGroup;

        private void UpdateCompactInteractionPrompt(NetworkPlayerCharacter local)
        {
            string prompt = local.CurrentInteractionPrompt ?? "";
            var match = MatchStateNetwork.Instance;
            if (prompt.Length == 0 && local.IsFreeGuest && match != null && match.FedsSmokeOffer(local.transform.position))
            {
                string emote = GameControls.Hint(GameControls.PadName(PadLayout.MapEmote), "EMOTE", "J");
                prompt = $"[{emote}] Hold for emotes · choose POINT to call smoke at the gate";
            }
            bool visible = !PlayerMenuUI.IsOpen && IsEssentialHudVisible && MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing && prompt.Length > 0;
            _promptPanel.gameObject.SetActive(visible);
            if (!visible)
            {
                // Left as it was found: the lobby shows this panel too, and must not inherit a half-finished pop.
                _promptShown = "";
                if (_promptGroup != null) _promptGroup.alpha = 1f;
                _promptPanel.localScale = Vector3.one;
                return;
            }
            if (prompt != _promptShown) { _promptShown = prompt; _promptShownAt = Time.unscaledTime; }
            float pop = Mathf.Clamp01((Time.unscaledTime - _promptShownAt) / .16f);
            if (_promptGroup == null) _promptGroup = _promptPanel.gameObject.AddComponent<CanvasGroup>();
            _promptGroup.alpha = pop;
            _promptPanel.localScale = Vector3.one * (1f + .08f * (1f - pop) * (1f - pop));
            string key = "";
            if (prompt.StartsWith("["))
            {
                int end = prompt.IndexOf(']');
                if (end > 0) { key = prompt.Substring(1, end - 1); prompt = prompt.Substring(end + 1).TrimStart(); }
            }
            _interactionPromptText.text = prompt; _promptKeyText.text = key; _promptKeyPanel.gameObject.SetActive(key.Length > 0);
            float keyWidth = key.Length > 0 ? Mathf.Clamp(_promptKeyText.preferredWidth + 16, 28, 76) : 0;
            float maxWidth = Mathf.Max(180, Mathf.Min(540, _compactCanvasSize.x - 40));
            // Touch screens: the centred prompt stops short of the thumb cluster on the right (and so, mirrored, the stick).
            if (TouchControls.Active) maxWidth = Mathf.Max(150, Mathf.Min(maxWidth, _compactCanvasSize.x - 2 * TouchControlsHud.ClusterReach));
            float width = Mathf.Clamp(_interactionPromptText.preferredWidth + keyWidth + 36, 150, maxWidth);
            Place(_promptPanel, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 118), new Vector2(width + 10, 36));
            Place(_promptKeyPanel, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(14, 0), new Vector2(keyWidth, 22));
            _interactionPromptText.rectTransform.anchorMin = Vector2.zero; _interactionPromptText.rectTransform.anchorMax = Vector2.one;
            _interactionPromptText.rectTransform.offsetMin = new Vector2(keyWidth + (keyWidth > 0 ? 26 : 18), 3);
            _interactionPromptText.rectTransform.offsetMax = new Vector2(-16, -3);
        }
    }
}
