using SlopCreator.CharacterCreator;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.UI
{
    /// <summary>Opens the Slop Creator character creator from the main menu, and comes back.</summary>
    public static class CharacterCreatorLauncher
    {
        public const string SceneName = "CharacterCreator";
        public const string ScenePath = "Assets/CharacterCreator/Scenes/CharacterCreator.unity";

        /// <summary>Not on phones (its screen needs a mouse or a controller), in a match, or in a build without its scene.</summary>
        public static bool Available => !PhoneHudLayout.Compact && Application.CanStreamedLevelBeLoaded(SceneName) &&
            (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening);

        /// <summary>Open it on one of the player's own characters (-1, or an empty slot: the creator's start character).</summary>
        public static void Open(int slot = -1)
        {
            if (!Available) return;
            CharacterCreatorController.StartSlot = slot;
            CharacterCreatorController.ExitHandler = BackToMenu;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            SceneManager.LoadScene(SceneName);
        }

        private static void BackToMenu()
        {
            CharacterCreatorController.ExitHandler = null;
            CharacterCreatorController.StartSlot = -1;
            SceneManager.LoadScene("MainMenu");
        }
    }
}
