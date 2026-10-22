using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    public enum SurvivorWeapon : byte { Bat, FreezeRay, TimeGun }

    // Adapted from YN SwitchModeController / WeaponArsenal, tuned for a 1-v-4 chase.
    public static class YNArsenalRules
    {
        // Guests start empty-handed: the freeze ray and the time gun are found on the map (MapLandmarks.Arsenal), one
        // charge per find, up to a small carry limit.
        public const int StartingFreezeCharges = 0, StartingTimeCharges = 0, MaxFreezeCharges = 2, MaxTimeCharges = 2, MaxQueuedShots = 3;
        public const float RayRange = 14f, RayRadius = .13f;
        public const float FreezeSeconds = 2.75f, ThawImmunity = 7f, FreezeCooldown = 10f;
        public const float TimeSeconds = 4f, TimeImmunity = 6f, TimeCooldown = 12f, TimeSpeed = .55f;
        public const float SwitchDrain = .26f, SwitchQueueCost = .12f, SwitchRefill = .12f;
        public const float SwitchMinCharge = .30f, SwitchRecovery = 8f, SwitchQueueInterval = .22f;
        public const float SwitchBurstInterval = .16f, SwitchRadius = 8f, SwitchDragSpeed = .65f;
        public static float MuzzleHeight(bool crouching) => crouching ? .82f : 1.35f;
        public static bool SwitchUnlocked(int eliminations) => eliminations >= 1;
        public static bool ValidWeapon(SurvivorWeapon value) => value >= SurvivorWeapon.Bat && value <= SurvivorWeapon.TimeGun;
        public static bool CanQueue(float meter, int count, int pressure) =>
            GameplayPhysics.IsFinite(meter) && meter >= SwitchQueueCost && count >= 0 && count < MaxQueuedShots && pressure > 0;
        public static float SpeedFactor(bool hunter, bool switchActive, float timeSlow, float switchDrag) =>
            hunter ? (timeSlow > 0 ? TimeSpeed : 1f) * (switchActive ? .5f : 1f) : switchDrag > 0 ? SwitchDragSpeed : 1f;
        public static float RecoverTimer(float value, float elapsed) =>
            GameplayPhysics.IsFinite(value) && GameplayPhysics.IsFinite(elapsed) ? Mathf.Max(0, value - Mathf.Max(0, elapsed)) : 0;
    }
}
