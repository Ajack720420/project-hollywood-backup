using UnityEngine;
namespace ProjectHollywood.Player
{
    // Preserve the serialized MonoScript identity in saved scenes and prefabs.
    [RequireComponent(typeof(NetworkPlayerCharacter), typeof(BotPathFollower), typeof(SurvivorTactics))]
    public class SurvivorBotController : MonoBehaviour
    {
        private void Awake()
        {
            if (!GetComponent<BotPathFollower>()) gameObject.AddComponent<BotPathFollower>();
            if (!GetComponent<SurvivorTactics>()) gameObject.AddComponent<SurvivorTactics>();
        }
    }
}
