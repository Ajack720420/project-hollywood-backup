using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// High-altitude neon stunt ring trigger: flashes bright and plays an arcade chime when any car flies through it,
    /// optionally chaining a small mid-air speed top-up on server.
    /// </summary>
    public sealed class WorldStuntRing : MonoBehaviour
    {
        public MeshRenderer ringRenderer;
        public Material idleMat, litMat;
        public float speedBonus = 4f;
        public bool WasTriggered { get; private set; }
        public static int TotalTriggered { get; private set; }

        private float _cooldownUntil, _litUntil;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetTelemetry() => TotalTriggered = 0;

        private void Awake() => enabled = false;

        private void OnTriggerEnter(Collider other)
        {
            var car = other.GetComponentInParent<HangoutVehicle>();
            if (car == null || !car.IsSpawned || !car.HasDriver) return;
            float now = Time.time;
            if (now < _cooldownUntil) return;
            _cooldownUntil = now + 1.2f;
            _litUntil = now + 1.4f;
            if (!WasTriggered) { WasTriggered = true; TotalTriggered++; }
            if (ringRenderer != null && litMat != null)
            {
                ringRenderer.sharedMaterial = litMat;
                enabled = true;
            }
            if (car.IsServer)
            {
                if (speedBonus > 0f) car.AddStuntSpeedServer(speedBonus);
                car.StuntPulseRpc(1, transform.position);
            }
            else
            {
                GunSfx.StuntChime(transform.position);
            }
        }

        private void Update()
        {
            if (Time.time < _litUntil) return;
            if (ringRenderer != null && idleMat != null) ringRenderer.sharedMaterial = idleMat;
            enabled = false;
        }
    }
}
