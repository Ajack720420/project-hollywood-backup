using System;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Platform;
using ProjectHollywood.Player;
using ProjectHollywood.Progression;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>PLAY SOLO: an offline match against bots with the player's choice of role, difficulty, guest count, character and map.</summary>
    public partial class MainMenuUI
    {
        private const string SoloRoleKey = "ph.solo.role", SoloDifficultyKey = "ph.solo.difficulty", SoloGuestsKey = "ph.solo.guests", SoloMapKey = "ph.solo.map";
        private SoloRole _soloRole = SoloRole.Hunter;
        private SoloDifficulty _soloDifficulty = SoloDifficulty.Normal;
        private int _soloGuests = 3;
        private string _soloMap = SoloRules.Maps[0];
        private Text _soloRoleLabel, _soloDifficultyLabel, _soloDifficultyBlurb, _soloGuestsLabel, _soloCharacterLabel, _soloMapLabel, _soloBestLabel;
        private RawImage _soloMapPreviewImage;
        private Button _soloCharBtn, _soloMapBtn;

        public SoloRole SoloRoleChoice => _soloRole;
        public SoloDifficulty SoloDifficultyChoice => _soloDifficulty;
        public int SoloGuestsChoice => _soloGuests;
        public string SoloMapChoice
        {
            get => _soloMap;
            set { _soloMap = value; SaveSoloPreferences(); RefreshSoloPage(); }
        }
        public void SetSoloRole(SoloRole role) { _soloRole = role; SaveSoloPreferences(); RefreshSoloPage(); }
        public void CycleSoloRole() => CycleSolo(() => _soloRole = (SoloRole)(((int)_soloRole + 1) % 3));
        public void CycleSoloDifficulty() => CycleSolo(() => _soloDifficulty = (SoloDifficulty)(((int)_soloDifficulty + 1) % 4));
        public void CycleSoloGuests() => CycleSolo(() => _soloGuests = _soloGuests % SoloRules.MaxGuests + 1);
        public string SoloRoleSummary() => _soloRole switch
        {
            SoloRole.Hunter => "P. Diddy (Hunter)",
            SoloRole.Survivor => "Guest (vs AI Diddy)",
            _ => "Random each match",
        };
        public string SoloGuestsSummary()
        {
            int teammates = _soloGuests - 1;
            return _soloRole switch
            {
                SoloRole.Hunter => $"Guests to hunt: {_soloGuests}",
                SoloRole.Survivor => teammates == 0 ? "Guests: just you" : $"Guests: you + {teammates} AI",
                _ => $"Guests: {_soloGuests}",
            };
        }
        public string SoloBestSummary()
        {
            int hunterBest = SoloMatch.Best(PlayerRole.Hunter, _soloDifficulty), guestBest = SoloMatch.Best(PlayerRole.Survivor, _soloDifficulty);
            return $"PERSONAL BEST ({_soloDifficulty.ToString().ToUpperInvariant()})\nHunter {Best(PlayerRole.Hunter, hunterBest)}  ·  Guest {Best(PlayerRole.Survivor, guestBest)}";
        }
        public void LaunchSoloFromFlow(string map, bool practice)
        {
            _soloMap = map;
            SaveSoloPreferences();
            RefreshSoloPage();
            if (practice) OnClickPractice();
            else OnClickStartSolo();
        }

        private void LoadSoloPreferences()
        {
            _soloRole = (SoloRole)Mathf.Clamp(PlayerPrefs.GetInt(SoloRoleKey, (int)SoloRole.Hunter), 0, 2);
            _soloDifficulty = (SoloDifficulty)Mathf.Clamp(PlayerPrefs.GetInt(SoloDifficultyKey, (int)SoloDifficulty.Normal), 0, 3);
            _soloGuests = Mathf.Clamp(PlayerPrefs.GetInt(SoloGuestsKey, 3), SoloRules.MinGuests, SoloRules.MaxGuests);
            string map = PlayerPrefs.GetString(SoloMapKey, SoloRules.Maps[0]);
            _soloMap = Array.IndexOf(SoloRules.Maps, map) >= 0 ? map : SoloRules.Maps[0];
        }

        private void SaveSoloPreferences()
        {
            PlayerPrefs.SetInt(SoloRoleKey, (int)_soloRole);
            PlayerPrefs.SetInt(SoloDifficultyKey, (int)_soloDifficulty);
            PlayerPrefs.SetInt(SoloGuestsKey, _soloGuests);
            PlayerPrefs.SetString(SoloMapKey, _soloMap);
            PlayerPrefs.Save();
        }

        private void BuildSoloPage()
        {
            Label(_page, $"Offline against bots, no waiting. Every match deals you one of Diddy's Dares, worth +{DiddyDareRules.SoloBonus:N0}.", .07f, .74f, .92f, .808f, 13, new Color(.67f, .69f, .68f));
            _soloRoleLabel = Label(_page, "", .07f, .665f, .64f, .725f, 15);
            ActionButtonIn(_pageModeButtonsRoot, "SoloRoleBtn", "CHANGE ROLE", .66f, .67f, .92f, .72f, () => CycleSolo(() => _soloRole = (SoloRole)(((int)_soloRole + 1) % 3)));
            _soloDifficultyLabel = Label(_page, "", .07f, .59f, .64f, .65f, 15);
            ActionButtonIn(_pageModeButtonsRoot, "SoloDifficultyBtn", "DIFFICULTY", .66f, .595f, .92f, .645f, () => CycleSolo(() => _soloDifficulty = (SoloDifficulty)(((int)_soloDifficulty + 1) % 4)));
            _soloDifficultyBlurb = Label(_page, "", .07f, .545f, .92f, .59f, 12, new Color(.67f, .69f, .68f));
            _soloGuestsLabel = Label(_page, "", .07f, .475f, .64f, .535f, 15);
            ActionButtonIn(_pageModeButtonsRoot, "SoloGuestsBtn", "GUESTS", .66f, .48f, .92f, .53f, () => CycleSolo(() => _soloGuests = _soloGuests % SoloRules.MaxGuests + 1));
            _soloCharacterLabel = Label(_page, "", .07f, .405f, .64f, .465f, 15);
            _soloCharBtn = ActionButton("SoloCharacterBtn", "CHARACTER", .66f, .41f, .92f, .46f, () =>
            {
                if (SurvivorSelectionUI.IsOpen)
                    SurvivorSelectionUI.Instance.SetSubButtonMode(_soloCharBtn != null ? _soloCharBtn.gameObject : null, () => RefreshSoloPage());
                else
                    SurvivorSelectionUI.Open(() => RefreshSoloPage());
            });
            _soloMapLabel = Label(_page, "", .07f, .335f, .64f, .395f, 15);
            _soloMapBtn = ActionButton("SoloMapBtn", "CHANGE MAP", .66f, .34f, .92f, .39f, OpenSoloMapPicker);
            _soloBestLabel = Label(_page, "", .07f, .205f, .64f, .325f, 13, new Color(.96f, .78f, .25f));
            BuildSoloMapPreviewCard();
            // New to the controller? Two minutes against a Diddy who just stands there.
            ActionButtonIn(_pageLaunchButtonsRoot, "StartSoloBtn", "START SOLO MATCH", .07f, .07f, .60f, .19f, OnClickStartSolo);
            ActionButtonIn(_pageLaunchButtonsRoot, "PracticeControlsBtn", "PRACTICE CONTROLS", .62f, .07f, .92f, .19f, OnClickPractice);
            RefreshSoloPage();
        }

        private void OpenSoloMapPicker()
        {
            if (SurvivorSelectionUI.IsOpen)
                SurvivorSelectionUI.Instance.DismissForSubPicker(_soloMapBtn != null ? _soloMapBtn.gameObject : null);
            else if (_soloMapBtn != null && UnityEngine.EventSystems.EventSystem.current != null)
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(_soloMapBtn.gameObject);
            MapSelectionUI.Open(_soloMap, chosen =>
            {
                _soloMap = chosen;
                SaveSoloPreferences();
                RefreshSoloPage();
            });
        }

        private void BuildSoloMapPreviewCard()
        {
            var card = UiFactory.CreatePanel(_page, "SoloMapPreviewCard", new Vector2(.68f, .21f), new Vector2(.92f, .335f), Vector2.zero, Vector2.zero, HollywoodUiTheme.Ink);
            card.gameObject.AddComponent<RectMask2D>();
            _soloMapPreviewImage = new GameObject("SoloMapPreviewImage", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            _soloMapPreviewImage.transform.SetParent(card, false);
            _soloMapPreviewImage.rectTransform.anchorMin = Vector2.zero;
            _soloMapPreviewImage.rectTransform.anchorMax = Vector2.one;
            _soloMapPreviewImage.rectTransform.offsetMin = _soloMapPreviewImage.rectTransform.offsetMax = Vector2.zero;
            _soloMapPreviewImage.raycastTarget = false;
            var fitter = _soloMapPreviewImage.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = 16f / 9f;
            var shade = UiFactory.CreatePanel(card, "PreviewShade", Vector2.zero, new Vector2(1f, .32f), Vector2.zero, Vector2.zero, new Color(.014f, .021f, .030f, .90f));
            shade.GetComponent<Image>().raycastTarget = false;
            var tag = UiFactory.CreateText(card, "PreviewTag", "PREVIEW VENUE", 10, TextAnchor.MiddleCenter, HollywoodUiTheme.Gold, new Vector2(.05f, 0f), new Vector2(.95f, .32f), Vector2.zero, Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(tag, true);
            tag.raycastTarget = false;
            var topRule = UiFactory.CreatePanel(card, "PreviewTopRule", new Vector2(0f, .96f), Vector2.one, Vector2.zero, Vector2.zero, HollywoodUiTheme.Coral);
            topRule.GetComponent<Image>().raycastTarget = false;
            var trigger = card.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
            var entry = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerClick };
            entry.callback.AddListener(_ => OpenSoloMapPicker());
            trigger.triggers.Add(entry);
        }

        private void CycleSolo(Action change)
        {
            AudioManager.Instance?.Play2D(SoundCue.UiClick);
            change(); SaveSoloPreferences(); RefreshSoloPage();
        }

        private void RefreshSoloPage()
        {
            if (_soloRoleLabel == null) return;
            _soloRoleLabel.text = "Play as: " + _soloRole switch
            {
                SoloRole.Hunter => "P. Diddy (Hunter)",
                SoloRole.Survivor => "Guest (vs AI Diddy)",
                _ => "Random each match",
            };
            _soloDifficultyLabel.text = "Difficulty: " + _soloDifficulty;
            _soloDifficultyBlurb.text = SoloRules.DifficultyBlurb(_soloDifficulty);
            int teammates = _soloGuests - 1;
            _soloGuestsLabel.text = _soloRole switch
            {
                SoloRole.Hunter => $"Guests to hunt: {_soloGuests}",
                SoloRole.Survivor => teammates == 0 ? "Guests: just you" : $"Guests: you + {teammates} AI",
                _ => $"Guests: {_soloGuests}",
            };
            int locked = SurvivorCharacters.Count - CharacterUnlockRules.UnlockedCount(PlayerProgress.Stats);
            _soloCharacterLabel.text = (_soloRole == SoloRole.Hunter ? "As a guest: " : "Survivor: ") + SurvivorCharacters.Name(PlayerProgress.PlayableSurvivor) +
                (locked > 0 ? $"  <color=#8B9096>({locked} locked)</color>" : "");
            _soloMapLabel.text = "Map: " + SoloRules.MapLabel(_soloMap);
            if (_soloMapPreviewImage != null) _soloMapPreviewImage.texture = MapSelectionUI.LoadPreviewTexture(_soloMap, 0);
            int hunterBest = SoloMatch.Best(PlayerRole.Hunter, _soloDifficulty), guestBest = SoloMatch.Best(PlayerRole.Survivor, _soloDifficulty);
            _soloBestLabel.text = $"PERSONAL BEST ({_soloDifficulty.ToString().ToUpperInvariant()})\n" +
                $"Hunter {Best(PlayerRole.Hunter, hunterBest)}    ·    Guest {Best(PlayerRole.Survivor, guestBest)}";
        }

        private static string Best(PlayerRole role, int score) => score > 0 ? $"{score:N0} ({SoloRules.Rank(role, score)})" : "—";

        private async void OnClickPractice()
        {
            AudioManager.Instance?.Play2D(SoundCue.UiClick);
            var session = SessionController.Instance; if (session == null) return;
            session.localPlayerName = PlayerPrefs.GetString("PlayerName", PlatformServices.DefaultPlayerName(session.localPlayerName));
            SaveSoloPreferences();
            await session.StartSoloAsync(_soloMap, _soloRole, SoloDifficulty.Easy, _soloGuests, practice: true);
        }

        private async void OnClickStartSolo()
        {
            AudioManager.Instance?.Play2D(SoundCue.UiClick);
            var session = SessionController.Instance; if (session == null) return;
            session.localPlayerName = PlayerPrefs.GetString("PlayerName", PlatformServices.DefaultPlayerName(session.localPlayerName));
            SaveSoloPreferences();
            await session.StartSoloAsync(_soloMap, _soloRole, _soloDifficulty, _soloGuests);
        }
    }
}
