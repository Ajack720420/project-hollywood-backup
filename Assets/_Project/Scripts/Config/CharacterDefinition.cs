using UnityEngine;
using ProjectHollywood.Networking;

namespace ProjectHollywood.Config
{
    [CreateAssetMenu(fileName = "CharacterDefinition", menuName = "ProjectHollywood/Character Definition")]
    public class CharacterDefinition : ScriptableObject
    {
        [Header("Identity")]
        public string characterId = "hunter_diddy";
        public string displayName = "P. Diddy (Hunter)";
        public PlayerRole role = PlayerRole.Hunter;
        [TextArea(2, 4)]
        public string description = "Mansion host hunter equipped with melee attack, baby oil slow throwables, reveal sense, and brief cloak.";

        [Header("Presentation")]
        public Color primaryColor = new Color(0.12f, 0.12f, 0.16f, 1f);
        public Color accentColor = new Color(0.85f, 0.68f, 0.22f, 1f);
        public GameObject visualPrefab;

        [Header("Movement Defaults")]
        public float baseWalkSpeed = 2.16f;
        public float sprintOrFastSpeed = 5.25f;
        public float crouchSpeed = 2.0f;
    }
}
