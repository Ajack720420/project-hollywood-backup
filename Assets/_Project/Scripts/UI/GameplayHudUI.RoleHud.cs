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
        private const string HudPreferenceKey = "ProjectHollywood.GameplayHudVisible";
        private const string ControllerHudDetailsKey = "ProjectHollywood.ControllerHudDetails";
        private static bool? _hudVisibilityCache;
        private static bool? _controllerHudDetailsCache;

        private RectTransform _roleHudRoot;
        private RectTransform _identityPanel;
        private RectTransform _statusPanel;
        private RectTransform _abilityTray;
        private RectTransform _hunterTray;
        private RectTransform _survivorTray;
        private RectTransform _hudTogglePanel;
        private Text _identityTitle;
        private Text _identityObjective;
        private Text _roundLabel;
        private Text _timerLabel;
        private int _roundKeyShown = -1, _timerSecondsShown = -1;
        private string _roundMapShown;
        private Text _statusPrimary;
        private Text _statusSecondary;
        private Text _hudToggleLabel;
        private Image _statusFill;
        private Image _identityAccent;
        private RoleAbilityCell[] _hunterAbilities;
        private RoleAbilityCell[] _survivorAbilities;

        private sealed class RoleAbilityCell
        {
            public Text Input;
            public Text Status;
            public Text Title;
            public Graphic Background;   // the ticket shape once the skin is on (GameplayHudUI.Skin)
            public Image Selection;
            public HudShape Flash, KeyCap;
            /// <summary>The controller button's own mark on the keycap, drawn over its name (PadGlyphs).</summary>
            public HudStrokes Glyph;
            public HudStrokes Icon;
            public string Key;
            public float WaitingSince = -1f, ReadyFlashAt = -10f;
        }

        public static bool IsGameplayHudVisible
        {
            get
            {
                if (!_hudVisibilityCache.HasValue)
                    _hudVisibilityCache = PlayerPrefs.GetInt(HudPreferenceKey, 1) != 0;
                return _hudVisibilityCache.Value;
            }
        }

        public static void SetGameplayHudVisible(bool visible)
        {
            _hudVisibilityCache = visible;
            PlayerPrefs.SetInt(HudPreferenceKey, visible ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void ToggleGameplayHud() => SetGameplayHudVisible(!IsGameplayHudVisible);

        // A pad replaces the touch buttons, never the inventory, vitals or resource meters. Old HUD-OFF saves
        // still keep these essentials on controller. The optional top cards have their own controller preference.
        public static bool IsEssentialHudVisible => GameControls.UsingController || IsGameplayHudVisible;
        public static bool IsHudDetailsVisible
        {
            get
            {
                if (!GameControls.UsingController) return IsGameplayHudVisible;
                if (!_controllerHudDetailsCache.HasValue)
                    _controllerHudDetailsCache = PlayerPrefs.GetInt(ControllerHudDetailsKey, 0) != 0;
                return _controllerHudDetailsCache.Value;
            }
        }

        public static void ToggleHudDetails()
        {
            if (!GameControls.UsingController) { ToggleGameplayHud(); return; }
            _controllerHudDetailsCache = !IsHudDetailsVisible;
            PlayerPrefs.SetInt(ControllerHudDetailsKey, _controllerHudDetailsCache.Value ? 1 : 0);
            PlayerPrefs.Save();
        }

        /// <summary>
        /// True while the HUD is hidden on a touch screen during play: only the vitals and the ability tray stay up (with no
        /// keys, the tray's cells are the way to use abilities, the flashlight among them).
        /// </summary>
        private static bool TouchEssentialsOnly(bool inPlay) =>
            inPlay && !IsGameplayHudVisible && TouchControls.Active && !PlayerMenuUI.IsOpen;

        private void BuildRoleHud(Transform parent)
        {
            var rootObject = new GameObject("RoleGameplayHud", typeof(RectTransform));
            rootObject.transform.SetParent(parent, false);
            _roleHudRoot = rootObject.GetComponent<RectTransform>();
            _roleHudRoot.anchorMin = Vector2.zero;
            _roleHudRoot.anchorMax = Vector2.one;
            _roleHudRoot.offsetMin = Vector2.zero;
            _roleHudRoot.offsetMax = Vector2.zero;
            // Phones: the role cards, status and ability tray stay clear of camera cutouts (LayoutCompactHud follows the size).
            if (TouchControls.Enabled) rootObject.AddComponent<SafeAreaFitter>();

            _identityPanel = Panel(_roleHudRoot, "RoleIdentity",
                new Vector2(.025f, .905f), new Vector2(.305f, .978f), new Color(.035f, .045f, .055f, .82f));
            _identityAccent = Panel(_identityPanel, "RoleAccent",
                new Vector2(0f, 0f), new Vector2(.018f, 1f), new Color(.95f, .39f, .22f, 1f)).GetComponent<Image>();
            _identityTitle = Label(_identityPanel, "RoleTitle", "THE HUNTER",
                19, FontStyle.Bold, Color.white, new Vector2(.055f, .38f), new Vector2(.96f, .94f));
            _identityObjective = Label(_identityPanel, "RoleObjective", "ELIMINATE THE SURVIVORS",
                11, FontStyle.Normal, new Color(.88f, .86f, .82f), new Vector2(.06f, .08f), new Vector2(.96f, .40f));

            var matchPanel = Panel(_roleHudRoot, "RoundAndTimer",
                new Vector2(.422f, .91f), new Vector2(.578f, .985f), new Color(.035f, .045f, .055f, .84f));
            // Touch screens have no F2: a tap on the round timer shows or hides the roster.
            if (TouchControls.Enabled) TouchTap.Attach(matchPanel.gameObject, () =>
            {
                if (PhoneHudLayout.Compact) PhoneHudLayout.ActionsExpanded = false;
                _showRoster = !_showRoster;
            });
            _roundLabel = Label(matchPanel, "RoundLabel", "ROUND 1 · FREAKWOOD HILLS",
                10, FontStyle.Bold, new Color(.85f, .82f, .75f), new Vector2(.04f, .59f), new Vector2(.96f, .98f));
            _timerLabel = Label(matchPanel, "RoundTimer", "03:00",
                25, FontStyle.Bold, Color.white, new Vector2(.04f, .02f), new Vector2(.96f, .69f));

            _statusPanel = Panel(_roleHudRoot, "RoleStatus",
                new Vector2(.025f, .025f), new Vector2(.315f, .14f), new Color(.035f, .045f, .055f, .84f));
            _statusPrimary = Label(_statusPanel, "StatusPrimary", "SURVIVORS 4 · ELIMS 0",
                15, FontStyle.Bold, Color.white, new Vector2(.045f, .62f), new Vector2(.96f, .96f));
            var statusBar = Panel(_statusPanel, "StatusBar",
                new Vector2(.045f, .43f), new Vector2(.96f, .53f), new Color(.14f, .17f, .18f, 1f));
            var fill = Panel(statusBar, "StatusFill", Vector2.zero, new Vector2(1f, 1f), new Color(.95f, .39f, .22f, 1f));
            _statusFill = fill.GetComponent<Image>();
            _statusSecondary = Label(_statusPanel, "StatusSecondary", "OIL 0 · PRESSURE 6/6",
                11, FontStyle.Normal, new Color(.89f, .88f, .83f), new Vector2(.045f, .04f), new Vector2(.96f, .40f));
            _statusSecondary.horizontalOverflow = HorizontalWrapMode.Wrap;
            _statusSecondary.resizeTextForBestFit = true; _statusSecondary.resizeTextMinSize = 7; _statusSecondary.resizeTextMaxSize = 11;

            _abilityTray = Panel(_roleHudRoot, "AbilityTray",
                new Vector2(.33f, .025f), new Vector2(.975f, .14f), Color.clear);
            _abilityTray.GetComponent<Image>().raycastTarget = false;
            _hunterTray = Panel(_abilityTray, "HunterAbilityTray", Vector2.zero, Vector2.one, Color.clear);
            _hunterTray.GetComponent<Image>().raycastTarget = false;
            _survivorTray = Panel(_abilityTray, "SurvivorAbilityTray", Vector2.zero, Vector2.one, Color.clear);
            _survivorTray.GetComponent<Image>().raycastTarget = false;

            _hunterAbilities = new RoleAbilityCell[8];
            string[] hunterNames = { "ATTACK", "OIL GUN", "WIDE SPRAY", "OIL RUSH", "SWITCH", "CLOAK", "TAKE THAT!", "X-RAY" };
            for (int i = 0; i < _hunterAbilities.Length; i++)
                _hunterAbilities[i] = AbilityCell(_hunterTray, i, _hunterAbilities.Length, hunterNames[i], new Color(.95f, .39f, .22f));

            _survivorAbilities = new RoleAbilityCell[6];
            string[] survivorNames = { "BAT", "FREEZE", "TIME", "MEDKIT", "GADGET", "LIGHT" };
            for (int i = 0; i < _survivorAbilities.Length; i++)
                _survivorAbilities[i] = AbilityCell(_survivorTray, i, _survivorAbilities.Length, survivorNames[i], new Color(.25f, .79f, .9f));

            _hudTogglePanel = Panel(parent, "HudToggleHint",
                new Vector2(.805f, .935f), new Vector2(.975f, .975f), new Color(.035f, .045f, .055f, .60f));
            _hudToggleLabel = Label(_hudTogglePanel, "HudToggleLabel", "F3 · HIDE HUD",
                11, FontStyle.Bold, new Color(.88f, .86f, .82f), Vector2.zero, Vector2.one);
            _roleHudRoot.gameObject.SetActive(false);
            _hudTogglePanel.gameObject.SetActive(false);
            BuildCompactRolePresentation();
        }

        private static RectTransform Panel(Transform parent, string name, Vector2 min, Vector2 max, Color color)
        {
            var panel = UiFactory.CreatePanel(parent, name, min, max, Vector2.zero, Vector2.zero, color);
            var image = panel.GetComponent<Image>();
            image.raycastTarget = false;
            return panel;
        }

        private static Text Label(Transform parent, string name, string value, int size, FontStyle style,
            Color color, Vector2 min, Vector2 max)
        {
            var label = UiFactory.CreateText(parent, name, value, size, TextAnchor.MiddleLeft,
                color, min, max, new Vector2(4f, 1f), new Vector2(-4f, -1f));
            label.fontStyle = style;
            label.raycastTarget = false;
            return label;
        }

        private static RoleAbilityCell AbilityCell(Transform parent, int index, int count, string name, Color accent)
        {
            float left = (float)index / count;
            float right = (float)(index + 1) / count;
            var panel = Panel(parent, "Ability_" + name.Replace(" ", ""),
                new Vector2(left, 0f), new Vector2(right, 1f), new Color(.035f, .045f, .055f, .83f));
            var input = Label(panel, "Input", "KEY", 10, FontStyle.Bold, accent,
                new Vector2(.06f, .69f), new Vector2(.94f, .98f));
            input.alignment = TextAnchor.MiddleCenter;
            var title = Label(panel, "Name", name, 12, FontStyle.Bold, Color.white,
                new Vector2(.04f, .36f), new Vector2(.96f, .71f));
            title.alignment = TextAnchor.MiddleCenter;
            var status = Label(panel, "Status", "READY", 10, FontStyle.Normal, new Color(.87f, .87f, .84f),
                new Vector2(.04f, .04f), new Vector2(.96f, .39f));
            status.alignment = TextAnchor.MiddleCenter;
            var selection = Panel(panel, "EquippedAccent", Vector2.zero, new Vector2(1f, .035f), Color.clear).GetComponent<Image>();
            // On touch screens a tap on the cell uses the ability; TouchControlsHud has the rest of the on-screen controls.
            if (TouchControls.Enabled) TouchPressButton.Attach(panel.gameObject, TouchControlRules.ForAbility(name));
            return new RoleAbilityCell { Input = input, Status = status, Title = title, Background = panel.GetComponent<Image>(), Selection = selection };
        }

        private void UpdateRoleHud(MatchStateNetwork match, NetworkPlayerCharacter local)
        {
            if (_roleHudRoot == null) return;
            bool playing = match != null && match.IsSpawned && match.Phase.Value == MatchPhase.Playing;
            bool hasPlayer = local != null && local.IsSpawned;
            bool visible = playing && hasPlayer && IsEssentialHudVisible && !PlayerMenuUI.IsOpen;

            if (_topBar != null) _topBar.gameObject.SetActive(!playing || !hasPlayer);
            if (_roleBar != null) _roleBar.gameObject.SetActive(!playing || !hasPlayer);
            if (_vitalsPanel != null) _vitalsPanel.gameObject.SetActive(!playing || !hasPlayer);
            if (_promptPanel != null) _promptPanel.gameObject.SetActive(!playing || !hasPlayer || visible);
            if (_rosterPanel != null && !IsGameplayHudVisible) _rosterPanel.gameObject.SetActive(false);
            // Touch screens have no keys: the ability tray is how abilities are used, so hiding the HUD there keeps the
            // vitals and the tray and only clears the rest (TouchEssentialsOnly).
            _roleHudRoot.gameObject.SetActive(visible || TouchEssentialsOnly(playing && hasPlayer));
            bool trimmed = !visible || !IsHudDetailsVisible;
            _identityPanel.gameObject.SetActive(!trimmed);
            _roundLabel.transform.parent.gameObject.SetActive(visible);
            _hudTogglePanel.gameObject.SetActive(playing && hasPlayer && IsHudDetailsVisible && !PlayerMenuUI.IsOpen);

            if (!playing || !hasPlayer) { UpdateCompactRolePresentation(local, false); return; }

            bool hunter = local.Role.Value == PlayerRole.Hunter;
            bool survivor = local.Role.Value == PlayerRole.Survivor;
            bool alive = local.IsAlive.Value && (hunter || survivor);
            Color accent = hunter ? new Color(.98f, .40f, .23f) : new Color(.28f, .82f, .92f);
            _identityAccent.color = accent;
            _statusFill.color = accent;
            _hudToggleLabel.text = GameControls.UsingController || TouchControls.Active
                ? IsGameplayHudVisible ? "PAUSE MENU · HUD ON" : "PAUSE MENU · HUD OFF"
                : IsGameplayHudVisible ? "F3 · HIDE HUD" : "F3 · SHOW HUD";
            _hudToggleLabel.color = accent;

            if (!alive)
            {
                _identityTitle.text = local.HasEscaped.Value ? "YOU ESCAPED!" : "SPECTATING";
                _identityObjective.text = $"[{GameControls.SpectateLabel}] CYCLE CAMERA";
                _statusPrimary.text = local.HasEscaped.Value ? "OUT OF THE PARTY · MATCH IN PROGRESS" : "ELIMINATED · MATCH IN PROGRESS";
                _statusSecondary.text = "Use the camera cycle control to watch the remaining players.";
                _statusFill.rectTransform.anchorMax = new Vector2(0f, 1f);
                if (_statusValue != null) _statusValue.text = "";
                _hunterTray.gameObject.SetActive(false);
                _survivorTray.gameObject.SetActive(false);
            }
            else if (hunter)
            {
                UpdateHunterRoleHud(match, local);
                _hunterTray.gameObject.SetActive(true);
                _survivorTray.gameObject.SetActive(false);
            }
            else
            {
                UpdateSurvivorRoleHud(match, local);
                _hunterTray.gameObject.SetActive(false);
                _survivorTray.gameObject.SetActive(true);
            }

            if (hunter || survivor)
            {
                bool hangout = match.IsHangout;
                string round = hangout ? "HANGOUT" : match.CurrentRound.Value switch
                {
                    RoundStage.Round1 => "ROUND 1",
                    RoundStage.Round2 => "ROUND 2",
                    RoundStage.Round3 => "FINAL ROUND",
                    _ => "MATCH"
                };
                // Rebuilt when they change (the timer once a second), not as new strings every frame.
                int roundKey = (int)match.CurrentRound.Value << 8 | (SoloMatch.Active ? 0x80 | (int)SoloMatch.Difficulty : 0) | (hangout ? 1 << 16 : 0);
                if (roundKey != _roundKeyShown || !ReferenceEquals(MapLabel, _roundMapShown))
                {
                    _roundKeyShown = roundKey; _roundMapShown = MapLabel;
                    _roundLabel.text = SoloMatch.Active ? $"{round} · {MapLabel} · {SoloMatch.Difficulty.ToString().ToUpperInvariant()}" : $"{round} · {MapLabel}";
                }
                int seconds = Mathf.FloorToInt(Mathf.Max(0f, match.PhaseTimer.Value));
                // A hangout's clock counts up: how long you've all been hanging out.
                if (seconds != _timerSecondsShown) { _timerSecondsShown = seconds; _timerLabel.text = hangout ? HangoutRules.Elapsed(seconds) : $"{seconds / 60:00}:{seconds % 60:00}"; }
            }
            UpdateCompactRolePresentation(local, playing);
        }

        private void UpdateHunterRoleHud(MatchStateNetwork match, NetworkPlayerCharacter player)
        {
            _identityTitle.text = "DIDDY";
            _identityObjective.text = match.ReceiptMode.Value
                ? ReceiptPrimaryAction(match, player)
                : "ELIMINATE THE SURVIVORS";
            int survivors = 0;
            foreach (var entry in match.Players)
                if (entry.role == PlayerRole.Survivor && entry.isAlive) survivors++;

            int pressure = player.OilGunPressure.Value;
            int capacity = Mathf.Max(1, player.OilGunCapacity);
            int kills = player.OilEliminations.Value;
            _hostPrimary.Show(_statusPrimary, (survivors, kills), k => $"GUESTS LEFT {k.survivors}  ·  ELIMS {k.kills}");
            _hostSecondary.Show(_statusSecondary, player.BabyOilCount.Value, oil => $"BABY OIL {oil}");
            _bigNumber.Show(_statusValue, (pressure, capacity), k => BigNumber(k.value, k.max));
            _statusFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01((float)pressure / capacity), 1f);

            string attackKey = GameControls.UsingController ? GameControls.AttackLabel : "LMB / V";
            string gunKey = GameControls.UsingController ? GameControls.FireLabel : "G / MMB";
            string sprayKey = GameControls.UsingController ? GameControls.PadTicket(PadLayout.Left) : "R";
            string rushKey = GameControls.UsingController ? GameControls.PadTicket(PadLayout.Right) : "T";
            string switchKey = GameControls.UsingController ? GameControls.PadName(PadLayout.Wheel) : "X";
            string cloakKey = GameControls.UsingController ? GameControls.PadName(PadLayout.Wheel) : "I";

            SetAbility(_hunterAbilities[0], attackKey, player.ActionBusy ? "BUSY" : "READY");
            // Labels with numbers come from HudNumbers (built once each, not every frame).
            SetAbility(_hunterAbilities[1], gunKey, pressure <= 0 ? "RECHARGING" : player.OilFireCooldown.Value > 0 ? HudNumbers.Seconds(player.OilFireCooldown.Value) : HudNumbers.Ratio("", pressure, capacity, " READY"));
            SetAbility(_hunterAbilities[2], sprayKey, !player.SprayUnlocked ? DiddyPowerSetRules.LockedStatus : player.OilSprayCooldown.Value > 0 ? HudNumbers.Seconds(player.OilSprayCooldown.Value) : pressure < 3 ? "NEED 3 PRESSURE" : "READY");
            SetAbility(_hunterAbilities[3], rushKey, !player.RushUnlocked ? DiddyPowerSetRules.LockedStatus : player.OilRushCooldown.Value > 0 ? HudNumbers.Seconds(player.OilRushCooldown.Value) : pressure < 2 ? "NEED 2 PRESSURE" : "READY");
            string switchStatus = !player.SwitchUnlocked ? DiddyPowerSetRules.LockedStatus : player.SwitchActive.Value ? HudNumbers.ActivePercentLabel(player.SwitchCharge.Value) : player.SwitchRecoveryRemaining.Value > 0 ? HudNumbers.Seconds(player.SwitchRecoveryRemaining.Value) : HudNumbers.PercentReady(player.SwitchCharge.Value);
            SetAbility(_hunterAbilities[4], switchKey, switchStatus);
            SetAbility(_hunterAbilities[5], cloakKey, player.IsCloaked.Value ? HudNumbers.ActiveSeconds(player.CloakRemaining.Value) : "READY");
            SetAbility(_hunterAbilities[6], GameControls.UsingController ? GameControls.PadTicket(PadLayout.Down) : "Z",
                player.ShoutCooldown.Value > 0f ? HudNumbers.Seconds(player.ShoutCooldown.Value) : "READY");
            SetAbility(_hunterAbilities[7], GameControls.UsingController ? GameControls.PadTicket(PadLayout.Vision) : "ENTER",
                player.XRayOn ? HudNumbers.ActiveSeconds(player.XRayRemaining.Value) : player.XRayCooldown.Value > 0f ? HudNumbers.Seconds(player.XRayCooldown.Value) : "READY");
        }

        private void UpdateSurvivorRoleHud(MatchStateNetwork match, NetworkPlayerCharacter player)
        {
            bool hangout = match.IsHangout;
            _identityTitle.text = hangout ? "HANGING OUT" : "CIA OPERATIVE";
            _identityObjective.text = hangout ? HangoutRules.Objective(GameControls.UsingController, TouchControls.Active, GameControls.InteractLabel, GameControls.PadName(PadLayout.Wheel)) : !match.ReceiptMode.Value ? "OUTLAST THE HUNTER" : ReceiptPrimaryAction(match, player);
            int maxHealth = GameConfig.Instance != null ? GameConfig.Instance.survivorMaxHealth : 100;
            int health = Mathf.Clamp(player.Health.Value, 0, maxHealth);
            // Arms full: say so, in the colour of a warning, so the slowdown never feels like lag.
            int inHand = player.ItemsInHand;
            _statusPrimary.supportRichText = true;
            _guestPrimary.Show(_statusPrimary, (player.MedkitCount.Value, inHand >= 2 ? inHand : 0), k =>
                $"<color=#E3262E>+</color> MEDKIT ×{k.medkits}" + (k.inHand >= 2 ? $"  ·  <color=#FF9A5C>HANDS FULL ({k.inHand}) · SLOWER</color>" : ""));
            _bigNumber.Show(_statusValue, (health, maxHealth), k => BigNumber(k.value, k.max));
            // Shop items only appear while held; the line shrinks to fit (best fit) when several are.
            int rush = player.SugarRushRemaining.Value > 0 ? (int)System.Math.Round(player.SugarRushRemaining.Value, System.MidpointRounding.AwayFromZero) : -1;
            _guestSecondary.Show(_statusSecondary, (player.HoldingSpatula, player.MeleeDurability, player.MeleeMaxDurability, player.FreezeCharges.Value,
                player.TimeCharges.Value, player.HelmetCharges.Value > 0, player.GreaseCharges.Value, rush), k =>
                $"{(k.spatula ? "SPATULA" : "BAT")} {k.durability}/{k.maxDurability}  ·  FREEZE {k.freeze}  ·  TIME {k.time}" +
                (k.helmet ? "  ·  HELMET" : "") + (k.grease > 0 ? $"  ·  GREASE {k.grease}" : "") + (k.rush >= 0 ? $"  ·  RUSH {k.rush}s" : ""));
            _statusFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01((float)health / Mathf.Max(1, maxHealth)), 1f);

            // On a pad the rays and the gadget say the fire button when it would use them, else the wheel that picks them.
            string wheelKey = GameControls.PadName(PadLayout.Wheel), fireKey = GameControls.FireLabel;
            var firing = player.PadFireSlot;
            string attackKey = GameControls.UsingController ? (hangout && player.HangoutGunHeld != HangoutGun.Fists ? fireKey : GameControls.AttackLabel) : "LMB / V";
            string freezeKey = GameControls.UsingController ? (firing == WeaponSlot.FreezeRay ? fireKey : wheelKey) : "G";
            string timeKey = GameControls.UsingController ? (firing == WeaponSlot.TimeGun ? fireKey : wheelKey) : "Y";
            string healKey = GameControls.UsingController ? GameControls.PadTicket(PadLayout.Down) : "H";
            string primaryStatus = hangout && player.HangoutGunHeld != HangoutGun.Fists ? HangoutGunRules.Name(player.HangoutGunHeld) : player.EquippedSurvivorWeapon.Value switch
            {
                SurvivorWeapon.FreezeRay => player.FreezeCharges.Value <= 0 ? "NO CHARGES" : player.FreezeFireCooldown.Value > 0 ? HudNumbers.Seconds(player.FreezeFireCooldown.Value) : HudNumbers.LeftReady(player.FreezeCharges.Value),
                SurvivorWeapon.TimeGun => player.TimeCharges.Value <= 0 ? "NO CHARGES" : player.TimeFireCooldown.Value > 0 ? HudNumbers.Seconds(player.TimeFireCooldown.Value) : HudNumbers.LeftReady(player.TimeCharges.Value),
                _ => !player.HasMeleeWeapon ? (hangout ? "SLAP" : "FIND A BAT") : HudNumbers.Ratio(player.HoldingSpatula ? "SPATULA " : "", player.MeleeDurability, player.MeleeMaxDurability, " · READY")
            };
            SetAbility(_survivorAbilities[0], attackKey, player.ActionBusy ? "BUSY" : primaryStatus);
            SetAbility(_survivorAbilities[1], freezeKey, player.FreezeCharges.Value <= 0 ? "NO CHARGES" : player.FreezeFireCooldown.Value > 0 ? HudNumbers.Seconds(player.FreezeFireCooldown.Value) : HudNumbers.LeftReady(player.FreezeCharges.Value));
            SetAbility(_survivorAbilities[2], timeKey, player.TimeCharges.Value <= 0 ? "NO CHARGES" : player.TimeFireCooldown.Value > 0 ? HudNumbers.Seconds(player.TimeFireCooldown.Value) : HudNumbers.LeftReady(player.TimeCharges.Value));
            var gadget = player.HeldGadget.Value;
            // No gadget in hand: the item slot is the fryer oil, if they have some.
            if (gadget == Gadget.None && player.GreaseCharges.Value > 0)
                SetAbility(_survivorAbilities[4], GameControls.UsingController ? wheelKey : "B", HudNumbers.LeftReady(player.GreaseCharges.Value));
            else
                SetAbility(_survivorAbilities[4], GameControls.UsingController ? (firing == WeaponSlot.Gadget ? fireKey : wheelKey) : "Z",
                    gadget == Gadget.None ? "FIND ONE" : player.GadgetCharges.Value <= 0 ? "NO CHARGES" : HudNumbers.LeftReady(player.GadgetCharges.Value));
            SetAbility(_survivorAbilities[3], healKey, player.MedkitCount.Value <= 0 ? "NO MEDKITS" : health >= maxHealth ? "FULL HEALTH" : "READY");
            // A lit beam is how the hunter spots you from afar, so the cell says so.
            SetAbility(_survivorAbilities[5], GameControls.UsingController ? GameControls.PadTicket(PadLayout.Light) : "L", player.IsFlashlightOn.Value ? "ON · VISIBLE" : "OFF");
        }

        // A HUD line built from a few values, rebuilt only when they change or something else has written the text since:
        // building these every frame made new strings every frame (phones feel that as garbage collector hitches).
        private sealed class KeyedText<TKey> where TKey : struct, System.IEquatable<TKey>
        {
            private TKey _key;
            private string _shown;

            public void Show(Text text, TKey key, System.Func<TKey, string> build)
            {
                if (text == null || _shown != null && key.Equals(_key) && ReferenceEquals(text.text, _shown)) return;
                _key = key;
                text.text = build(key);
                _shown = text.text;   // the string the label keeps (an equal one already there stays)
            }
        }

        private readonly KeyedText<(int medkits, int inHand)> _guestPrimary = new KeyedText<(int, int)>();
        private readonly KeyedText<(bool spatula, int durability, int maxDurability, int freeze, int time, bool helmet, int grease, int rush)> _guestSecondary =
            new KeyedText<(bool, int, int, int, int, bool, int, int)>();
        private readonly KeyedText<(int survivors, int kills)> _hostPrimary = new KeyedText<(int, int)>();
        private readonly KeyedText<int> _hostSecondary = new KeyedText<int>();
        private readonly KeyedText<(int value, int max)> _bigNumber = new KeyedText<(int, int)>();

        private static void SetAbility(RoleAbilityCell cell, string input, string status)
        {
            // A touch player taps the cell itself, so it shows no key.
            cell.Input.text = TouchControls.Active ? "" : input;
            cell.Status.text = status;
            cell.Status.color = status.Contains("READY") || status == "READY" ? new Color(.73f, .91f, .78f) :
                status.Contains("UNLOCK") || status.Contains("NO ") || status.Contains("EMPTY") ? new Color(.9f, .64f, .54f) : new Color(.87f, .87f, .84f);
        }
    }
}
