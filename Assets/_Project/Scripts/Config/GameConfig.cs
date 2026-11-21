using UnityEngine;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Config
{
    [CreateAssetMenu(fileName = "GameConfig", menuName = "ProjectHollywood/Game Config")]
    public class GameConfig : ScriptableObject
    {
        public const string DefaultGameplayScene = FreakwoodHillsLayout.Scene;

        [Header("Session & Capacity (Bp_GameState / W_CreateGame)")]
        public int maxPlayers = 5;
        public int hunterCount = 1;
        public int minPlayersToStart = 2;
        public string defaultAddress = "127.0.0.1";
        public ushort defaultPort = 7777;
        public string defaultGameplayScene = DefaultGameplayScene;
        public string networkTestScene = "NetworkTest";

        [Header("Round Timers (Bp_GameState K2Node_Literal)")]
        public float countdownSeconds = 10f;
        public float aiSpawnWaitSeconds = 25f;
        public float round1DurationSeconds = 480f;
        public float round2DurationSeconds = 480f;
        public float round3DurationSeconds = 480f;
        public float resultsDisplaySeconds = 12f;

        [Header("Hunter Movement (Bp_MasterKiller)")]
        public float hunterWalkSpeed = 2.16f;
        public float hunterSprintSpeed = 5.25f;

        [Header("Survivor Movement (Bp_Survivor)")]
        public float survivorMoveSpeed = 6.0f;
        public float survivorCrouchSpeed = 2.6f;
        public float survivorOilSlowSpeed = 2.0f;
        public float jumpHeight = 1.25f;
        public float gravity = -22.0f;

        [Header("Movement Weight (locomotion plan phase 6, opt-in)")]
        [Tooltip("Seconds from standing to full speed (also how fast turns and reversals go). 0 = instant, the original movement. Try 0.15.")]
        public float moveAccelerationSeconds = 0f;
        [Tooltip("Seconds from full speed to a stop once the stick is let go. 0 = instant, the original movement. Try 0.12.")]
        public float moveBrakingSeconds = 0f;

        [Header("Combat & Health (Bp_MasterKiller / Bp_Survivor)")]
        public int survivorMaxHealth = 100;
        public int hunterMeleeDamage = 50;
        public float hunterMeleeRange = 2.4f;
        public float hunterMeleeRadius = 0.85f;
        public float hunterMeleeCooldown = 0.75f;
        public int medkitHealAmount = 50;
        public int initialMedkits = 1;

        [Header("Custom Mechanics: Baby Oil & Baseball Bat")]
        public int maxBabyOilCarry = 3;
        public int initialHunterBabyOil = 1;
        public float babyOilThrowSpeed = 18f;
        public float babyOilSplashRadius = 2.5f;
        public float babyOilSlowDuration = 20.0f;
        public int baseballBatMaxDurability = 1;
        public float baseballBatRange = 2.5f;
        public float baseballBatStunDuration = 8.0f;
        public float baseballBatSwingCooldown = 0.9f;

        [Header("Interactions & Abilities (Bp_Hidden / Bp_Door / Bp_ClownKiller)")]
        public float interactDistance = 2.5f;
        public float hidingNoiseIntervalSeconds = 45.0f;
        public float seeAbilityDurationSeconds = 15.0f;
        public float seeAbilityCooldownSeconds = 25.0f;
        public float hunterCloakDurationSeconds = 15.0f;
        public float hunterCloakCooldownSeconds = 25.0f;
        public float vaultDurationSeconds = 0.45f;
        public float vaultDistance = 2.2f;

        [Header("Character Definitions")]
        public CharacterDefinition hunterDefinition;
        public CharacterDefinition survivorDefinition;
        [Tooltip("Visual-only survivor roster used by the dedicated character selection stage.")]
        public GameObject survivorPreviewPrefab;

        private static GameConfig _cachedInstance;
        public static GameConfig Instance
        {
            get
            {
                if (_cachedInstance == null)
                {
                    _cachedInstance = Resources.Load<GameConfig>("GameConfig");
                    if (_cachedInstance == null)
                    {
                        _cachedInstance = CreateInstance<GameConfig>();
                    }
                }
                return _cachedInstance;
            }
            set => _cachedInstance = value;
        }
    }
}
