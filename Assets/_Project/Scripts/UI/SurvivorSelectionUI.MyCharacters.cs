using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Progression;
using SlopCreator.Characters;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    // The player's two created characters beside the roster: click one to see it on the stage, lock it in to play as it.
    public sealed partial class SurvivorSelectionUI
    {
        /// <summary>The created character on the stage (its slot), or -1 while a roster survivor is.</summary>
        public int OwnSlot { get; private set; } = -1;
        private Text _ownHeader;
        private readonly Button[] _own = new Button[SlopCharacters.PlayerSlots];
        private readonly Button[] _ownEdit = new Button[SlopCharacters.PlayerSlots];
        private bool CanCreate => !_lobby && _menu != null && CharacterCreatorLauncher.Available;
        /// <summary>The button that stands for what is on the stage.</summary>
        private string FocusName => OwnSlot >= 0 ? "MyCharacter_" + (OwnSlot + 1) : "SurvivorCard_" + PreviewIndex;

        private void BuildOwnCharacters()
        {
            _ownHeader = Text(_content, "MyCharactersHeader", "MY CHARACTERS", 0, 0, 1, 1, 13, HollywoodUiTheme.Gold);
            for (int i = 0; i < _own.Length; i++)
            {
                int slot = i;
                _own[i] = Button(_content, "MyCharacter_" + (i + 1), "", 0, 0, 1, 1, () => PreviewOwn(slot));
                _ownEdit[i] = Button(_content, "EditMyCharacter_" + (i + 1), "EDIT", 0, 0, 1, 1, () => OpenCreator(slot));
            }
        }

        private void LayoutOwnCharacters(bool portrait)
        {
            float left = portrait ? .66f : .785f, top = portrait ? .875f : .905f, height = portrait ? .065f : .08f;
            Bounds(_ownHeader.rectTransform, left, top - .035f, .965f, top);
            for (int i = 0; i < _own.Length; i++)
            {
                float y1 = top - .042f - i * (height + .012f), y0 = y1 - height;
                bool edit = CanCreate && CreatedCharacters.Get(i) != null;
                _ownEdit[i].gameObject.SetActive(edit);
                Bounds((RectTransform)_own[i].transform, left, y0, edit ? .915f : .965f, y1);
                Bounds((RectTransform)_ownEdit[i].transform, .92f, y0, .965f, y1);
            }
        }

        private void RefreshOwnCharacters()
        {
            for (int i = 0; i < _own.Length; i++)
            {
                bool made = CreatedCharacters.Get(i) != null;
                string state = !made ? CanCreate ? "CREATE ONE" : "EMPTY" : i == OwnSlot && !Stage.HunterMode ? "ON STAGE" : i == CreatedCharacters.Active ? "YOUR PICK" : "READY";
                _own[i].GetComponentInChildren<Text>().text = made ? $"{CreatedCharacters.Name(i).ToUpperInvariant()}\n<size=11>{state}</size>" : $"CHARACTER {i + 1}\n<size=11>{state}</size>";
                _own[i].interactable = !_committing && (made || CanCreate);
                var colors = _own[i].colors;
                colors.normalColor = i == OwnSlot && made ? new Color(.44f, .08f, .24f, 1f) : HollywoodUiTheme.ButtonInk;
                _own[i].colors = colors;
            }
        }

        /// <summary>Put a created character on the stage; an empty slot opens the creator.</summary>
        public void PreviewOwn(int slot, bool sound = true)
        {
            if (_committing) return;
            var recipe = CreatedCharacters.Get(slot);
            if (recipe == null) { OpenCreator(slot); return; }
            bool hunter = Stage.HunterMode;
            if (OwnSlot == slot && !hunter) return;
            if (sound && hunter) PlayAsGuest();
            OwnSlot = slot; _previewInitialized = true; _revealTime = 0;
            _identityFade.alpha = Stage.Still ? 1 : .35f;
            PreviewIndex = CreatedCharacters.BaseSurvivor(slot);
            ShowRosterPage(PreviewIndex / CardsPerPage);
            Stage.SelectOwn(PreviewIndex, recipe);
            EventSystem.current?.SetSelectedGameObject(_own[slot].gameObject);
            if (sound) AudioManager.Instance?.Play2D(SoundCue.UiClick);
            Refresh();
        }

        private void OpenCreator(int slot)
        {
            if (_committing || !CanCreate) return;
            AudioManager.Instance?.Play2D(SoundCue.UiClick);
            Dismiss();
            CharacterCreatorLauncher.Open(slot);
        }

        // Picking a guest while playing the hunter changes the role.
        private void PlayAsGuest()
        {
            Stage.SetHunterMode(false);
            if (FlowMode == MenuFlowMode.Solo && _menu != null && _menu.SoloRoleChoice == SoloRole.Hunter)
                _menu.SetSoloRole(SoloRole.Survivor);
            else if (FlowMode == MenuFlowMode.QuickPlay && _menu != null && _menu.QuickPlayRoleChoice == PlayerRole.Hunter)
                _menu.SetQuickPlayRole(PlayerRole.Survivor);
        }

        // Save what is on the stage as the player's pick: a created character, or a roster survivor (no created one then).
        private void SavePick()
        {
            if (!PlayerProgress.IsSurvivorUnlocked(PreviewIndex)) return;
            PlayerProgress.SelectSurvivor(PreviewIndex);
            SlopCharacters.SelectPlayerCharacter(OwnSlot);
        }
    }
}
