using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Config
{
    /// <summary>
    /// Deep skin in dark rooms (2026-12-10): a white wall returns ten times the light of a dark face, so faces went black in rooms
    /// that read as merely dim. Created characters' skin multiplies up what little light it gets (SlopCreator/Skin, LiftDimSkin): daylight
    /// hardly changes, a blackout stays black, and it fades out with distance so nobody hiding across a room is given away.
    /// The character creator keeps its own calibrated studio.
    /// </summary>
    public static class CharacterSkinLight
    {
        /// <summary>How much comes back, the brightness it starts under, and the meters it fades over.</summary>
        public static readonly Vector4 Lift = new Vector4(2f, .035f, 5f, 12f);
        private static readonly int LiftId = Shader.PropertyToID("_SlopSkinLift");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
            Apply();
        }

        private static void OnActiveSceneChanged(Scene previous, Scene next) => Apply();

        public static void Apply() => Shader.SetGlobalVector(LiftId, RuntimePlayerSettings.InCharacterCreator ? Vector4.zero : Lift);
    }
}
