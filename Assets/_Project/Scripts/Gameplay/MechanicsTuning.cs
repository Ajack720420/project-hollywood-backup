using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    // Designer tuning. Lives in Resources/MechanicsTuning.asset; a missing asset falls back to these defaults.
    [CreateAssetMenu(fileName = "MechanicsTuning", menuName = "ProjectHollywood/Mechanics Tuning")]
    public sealed class MechanicsTuning : ScriptableObject
    {
        [Header("Emotes")]
        public float emoteMinInterval = .6f;
        public int emoteBurst = 4;
        public float emoteBurstWindow = 8f;
        public float loopingEmoteSeconds = 9f;

        [Header("Stamina (dodges spend it, sodas refill it)")]
        public float staminaMax = 100f;
        public float staminaRegenPerSecond = 22f;
        public float staminaRegenDelay = .9f;

        [Header("Dodge")]
        public bool survivorsCanDodge = true;
        public bool huntersCanDodge = false;
        // Stamina limits dodging (three in a row from full), not a cooldown: the next dodge may start as soon as the
        // last one reaches its recovery (EvadeRules), plus this small gap.
        public float dodgeStaminaCost = 32f;
        public float dodgeCooldown = .05f;

        [Header("Oil footing")]
        public float slickExposureToSlip = .55f;
        public float knockdownImmunity = 8f;
        public float stumbleSeconds = .85f;

        [Header("Seats and sodas")]
        public float sodaHeal = 10f;
        public float sodaPourCooldown = 30f;
        public int sodaCarryLimit = 1;
        public float standUpHoldSeconds = .3f;

        [Header("Wal-Debt props")]
        public float carrySpeedFactor = .78f;
        public float cartPushSpeed = 3.1f;
        public float cartTurnDegreesPerSecond = 120f;
        public float shelfSearchSeconds = 2.8f;
        public float shelfRestockSeconds = 75f;
        public float cartonRespawnSeconds = 60f;

        [Header("Reactions")]
        public float fearRadius = 7f;
        public float fearCooldown = 20f;
        public float disappointedCooldown = 12f;

        private static MechanicsTuning _instance;
        public static MechanicsTuning Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = Resources.Load<MechanicsTuning>("MechanicsTuning");
                    if (_instance == null) { _instance = CreateInstance<MechanicsTuning>(); _instance.hideFlags = HideFlags.DontSave; }
                }
                return _instance;
            }
            set => _instance = value;
        }
    }

}
