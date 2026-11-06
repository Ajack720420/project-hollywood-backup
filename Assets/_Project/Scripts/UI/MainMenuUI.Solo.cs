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
            Label(_page, $"Offline against bots, no waiting. Every match deals you one of Diddy's Dares, worth +{DiddyDareRules.SoloBonus:N0}.", .07f, .76f, .92f, .82f, 15, new Color(.67f, .69f, .68f));
            _soloRoleLabel = Label(_page, "", .07f, .67f, .66f, .73f, 17);
            ActionButton("SoloRoleBtn", "CHANGE ROLE", .68f, .675f, .92f, .725f, () => CycleSolo(() => _soloRole = (SoloRole)(((int)_soloRole + 1) % 3)));
            _soloDifficultyLabel = Label(_page, "", .07f, .595f, .66f, .655f, 17);
            ActionButton("SoloDifficultyBtn", "DIFFICULTY", .68f, .60f, .92f, .65f, () => CycleSolo(() => _soloDifficulty = (SoloDifficulty)(((int)_soloDifficulty + 1) % 4)));
            _soloDifficultyBlurb = Label(_page, "", .07f, .55f, .92f, .595f, 13, new Color(.67f, .69f, .68f));
            _soloGuestsLabel = Label(_page, "", .07f, .48f, .66f, .54f, 17);
            ActionButton("SoloGuestsBtn", "GUESTS", .68f, .485f, .92f, .535f, () => CycleSolo(() => _soloGuests = _soloGuests % SoloRules.MaxGuests + 1));
            _soloCharacterLabel = Label(_page, "", .07f, .41f, .66f, .47f, 17);
            ActionButton("SoloCharacterBtn", "CHARACTER", .68f, .415f, .92f, .465f, () => CycleSolo(() => PlayerProgress.CycleSurvivor()));
            _soloMapLabel = Label(_page, "", .07f, .34f, .66f, .40f, 17);
            ActionButton("SoloMapBtn", "CHANGE MAP", .68f, .345f, .92f, .395f, () => CycleSolo(() =>
                _soloMap = SoloRules.Maps[(Array.IndexOf(SoloRules.Maps, _soloMap) + 1) % SoloRules.Maps.Length]));
            _soloBestLabel = Label(_page, "", .07f, .22f, .92f, .33f, 15, new Color(.96f, .78f, .25f));
            // New to the controller? Two minutes against a Diddy who just stands there.
            if (GameControls.UsingController)
            {
                ActionButton("StartSoloBtn", "START SOLO MATCH", .07f, .07f, .60f, .19f, OnClickStartSolo);
                ActionButton("PracticeControlsBtn", "PRACTICE CONTROLS", .62f, .07f, .92f, .19f, OnClickPractice);
            }
            else ActionButton("StartSoloBtn", "START SOLO MATCH", .07f, .07f, .92f, .19f, OnClickStartSolo);
            RefreshSoloPage();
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
