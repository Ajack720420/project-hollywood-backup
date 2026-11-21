using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Lightweight zero-drag smashable roadside stunt prop (cones, barrels, crates, hay bales, breakaway banners).
    /// Sleeps with Update disabled until a moving car blasts through its trigger, sending it tumbling before auto-resetting.
    /// </summary>
    public sealed class WorldStuntProp : MonoBehaviour
    {
        private Vector3 _homePos, _vel, _angVel;
        private Quaternion _homeRot;
        private bool _flying, _floorResolved;
        private float _floorY, _respawnAt;
        private static float _nextSfxAt;

        public bool IsFlying => _flying;
        public static int TotalSmashed { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetTelemetry()
        {
            TotalSmashed = 0;
            _nextSfxAt = 0f;
        }

        private void Awake()
        {
            _homePos = transform.position;
            _homeRot = transform.rotation;
            _floorY = _homePos.y;
            enabled = false;
        }

        private void ResolveFloorY()
        {
            if (_floorResolved) return;
            _floorResolved = true;
            // Mid-air breakaway banners hang far above ground; drop to real ground/deck below instead of bouncing on thin air.
            if (Physics.Raycast(_homePos + Vector3.up * .25f, Vector3.down, out var hit, 120f, ~0, QueryTriggerInteraction.Ignore))
                _floorY = hit.point.y;
            else
                _floorY = _homePos.y - 18f;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_flying) return;
            var car = other.GetComponentInParent<HangoutVehicle>();
            if (car == null || !car.IsSpawned) return;
            var rb = car.GetComponent<Rigidbody>();
            Vector3 impact = rb != null ? rb.linearVelocity : car.transform.forward * Mathf.Max(8f, Mathf.Abs(car.SpeedMetresPerSecond));
            impact.y = 0f;
            float speed = impact.magnitude;
            if (speed < 2.5f) { impact = car.transform.forward; impact.y = 0f; speed = 10f; }
            Vector3 away = transform.position - car.transform.position; away.y = 0f;
            Vector3 dir = (impact.normalized + (away.sqrMagnitude > .01f ? away.normalized * .55f : Vector3.zero)).normalized;
            LaunchWithImpulse(dir, speed * 1.15f);
        }

        /// <summary>Blasts a prop flying from bullet impact or nearby barrel explosion.</summary>
        public void ShootImpact(Vector3 dir, float speed)
        {
            if (_flying) return;
            dir.y = 0f;
            LaunchWithImpulse(dir.sqrMagnitude > .01f ? dir.normalized : Vector3.forward, speed);
        }

        private void LaunchWithImpulse(Vector3 dir, float horizSpeed)
        {
            ResolveFloorY();
            int seed = Mathf.RoundToInt(_homePos.x * 73f + _homePos.z * 199f) ^ (Time.frameCount & 0xFFFF);
            float r0 = ((seed * 16807) & 0x7FF) / 2048f;
            float r1 = ((seed * 48271) & 0x7FF) / 2048f;
            _vel = dir * Mathf.Clamp(horizSpeed, 12f, 54f) + Vector3.up * Mathf.Lerp(7f, 16f, r0);
            _angVel = new Vector3((r0 - .5f) * 900f, (r1 - .5f) * 900f, (r0 + r1 - 1f) * 720f);
            _flying = true;
            TotalSmashed++;
            _respawnAt = Time.time + 10f;
            enabled = true;

            if (Time.unscaledTime >= _nextSfxAt)
            {
                _nextSfxAt = Time.unscaledTime + .10f;
                GunSfx.StuntSmash(transform.position);
            }
        }

        private void Update()
        {
            if (!_flying) { enabled = false; return; }
            float dt = Mathf.Min(Time.deltaTime, .05f);
            _vel.y -= 24f * dt;
            Vector3 p = transform.position + _vel * dt;
            if (p.y < _floorY && _vel.y < 0f)
            {
                p.y = _floorY;
                _vel.y = -_vel.y * .42f;
                _vel.x *= .68f; _vel.z *= .68f;
                _angVel *= .55f;
            }
            transform.position = p;
            transform.Rotate(_angVel * dt, Space.World);
            if (Time.time >= _respawnAt)
            {
                _flying = false;
                transform.SetPositionAndRotation(_homePos, _homeRot);
                enabled = false;
            }
        }
    }
}
