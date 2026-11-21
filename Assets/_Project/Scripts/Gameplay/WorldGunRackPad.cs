using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Walk-over / drive-by weapon rack pad at firing ranges and the Zombie Quarantine compound: steps a guest straight
    /// to Pistol, SMG, or Shotgun (or starts/triggers a Zombie wave alarm if configured) so friends can grab guns immediately.
    /// </summary>
    public sealed class WorldGunRackPad : MonoBehaviour
    {
        public HangoutGun gun = HangoutGun.Smg;
        public bool startZombieWave;

        private float _cooldownUntil;

        private void OnTriggerEnter(Collider other)
        {
            if (Time.time < _cooldownUntil) return;
            var actor = other.GetComponentInParent<NetworkPlayerCharacter>();
            if (actor == null || !actor.IsServer || !actor.IsSpawned || !actor.IsAlive.Value || actor.IsRidingVehicle) return;

            _cooldownUntil = Time.time + .6f;
            if (startZombieWave)
            {
                HangoutZombieArena.ActiveInstance?.StartOrAdvanceWaveServer();
                actor.HangoutCombatNoticeRpc("ZOMBIE WAVE TRIGGERED!", true);
                GunSfx.StuntChime(transform.position);
                return;
            }
            if (actor.SelectHangoutGunServer((int)gun))
            {
                actor.HangoutCombatNoticeRpc("EQUIPPED " + HangoutGunRules.Name(gun), false);
                GunSfx.SteelPing(transform.position, 1.35f);
            }
        }
    }
}
