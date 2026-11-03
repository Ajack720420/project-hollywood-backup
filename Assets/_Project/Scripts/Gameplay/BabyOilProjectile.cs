using System.Collections.Generic;
using UnityEngine;
using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Runtime projectile and splash effect for Hunter's Baby Oil throwable (Bp_BabyoilThrowable + Bp_Projectile).
    /// Simulates ballistic flight on all peers and applies server-authoritative 20-second slow (2.0 m/s)
    /// to any Survivor struck by the impact or entering the resulting oil slick within 6 seconds.
    /// </summary>
    public class BabyOilProjectile : MonoBehaviour
    {
        private Vector3 _velocity;
        private ulong _throwerClientId;
        private bool _isServerAuthority;
        private bool _hasImpacted;
        private float _lifeTimer;
        private NetworkPlayerCharacter _source;
        private uint _shotId;
        private static readonly Dictionary<(ulong, uint), BabyOilProjectile> Flights = new Dictionary<(ulong, uint), BabyOilProjectile>();

        public static void SpawnThrownBottle(Vector3 startPos, Vector3 velocity, ulong throwerClientId, bool isServerAuthority, NetworkPlayerCharacter source = null, uint shotId = 0)
        {
            GameObject bottle = new GameObject();
            bottle.name = "BabyOilProjectile_Runtime";
            bottle.transform.position = startPos;
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                WeaponModelFactory.Bottle(bottle.transform).localScale = Vector3.one * 1.35f;
                var trail = bottle.AddComponent<TrailRenderer>(); trail.sharedMaterial = WeaponFx.FxMaterial("Beam");
                trail.time = .16f; trail.startWidth = .04f; trail.endWidth = 0;
                trail.startColor = new Color(.85f, .93f, 1, .18f); trail.endColor = new Color(.85f, .93f, 1, 0);
                trail.minVertexDistance = .04f; trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            var proj = bottle.AddComponent<BabyOilProjectile>();
            proj._velocity = velocity;
            proj._throwerClientId = throwerClientId;
            proj._isServerAuthority = isServerAuthority;
            proj._source = source;
            proj._shotId = shotId;
            Flights[(throwerClientId, shotId)] = proj;
        }

        private void Update()
        {
            if (_hasImpacted) return;
            if (MatchStateNetwork.Instance == null || MatchStateNetwork.Instance.Phase.Value != MatchPhase.Playing)
            {
                Destroy(gameObject);
                return;
            }

            float dt = Time.deltaTime;
            _lifeTimer += dt;
            if (_lifeTimer > 6.0f)
            {
                Destroy(gameObject);
                return;
            }

            Vector3 prevPos = transform.position;
            _velocity += Vector3.down * CombatAimRules.BottleGravity * dt;
            Vector3 nextPos = prevPos + _velocity * dt;

            Vector3 step = nextPos - prevPos;
            float dist = step.magnitude;
            if (_isServerAuthority && dist > 0.001f)
            {
                if (Physics.SphereCast(prevPos, 0.18f, step.normalized, out RaycastHit hit, dist))
                {
                    var hitPlayer = hit.collider.GetComponentInParent<NetworkPlayerCharacter>();
                    if (hitPlayer != null && hitPlayer.NetworkObjectId == _throwerClientId)
                    {
                        // Ignore self collision at launch
                        transform.position = nextPos;
                        return;
                    }

                    OnImpact(hit.point, hit.normal);
                    return;
                }
            }

            transform.position = nextPos;
            transform.Rotate(360f * dt, 180f * dt, 0f, Space.Self);
        }

        private void OnImpact(Vector3 impactPoint, Vector3 normal)
        {
            _hasImpacted = true;
            if (_source != null) _source.ReportOilImpactServer(_shotId, impactPoint);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            Flights.Remove((_throwerClientId, _shotId));
        }

        public static void RenderAuthoritativeImpact(ulong sourceId, uint shotId, Vector3 point, bool isServer)
        {
            if (Flights.TryGetValue((sourceId, shotId), out var flight) && flight != null) Destroy(flight.gameObject);
            if (AudioManager.Instance != null) AudioManager.Instance.Play3D(SoundCue.BabyOilSplash, point, 20f);
            WeaponFx.Splash(point + Vector3.up * .08f);
            SpawnVisualPuddle(point, GameConfig.Instance.babyOilSplashRadius, isServer, GameConfig.Instance.babyOilSlowDuration);
        }

        public static void ClearAllForMatch()
        {
            foreach (var flight in FindObjectsByType<BabyOilProjectile>()) Destroy(flight.gameObject);
            foreach (var slick in FindObjectsByType<BabyOilSlickZone>()) Destroy(slick.gameObject);
            Flights.Clear();
        }

        public static void ApplySplashSlowServer(Vector3 center, float radius, float duration)
        {
            if (MatchStateNetwork.Instance == null || !MatchStateNetwork.Instance.IsServer || MatchStateNetwork.Instance.Phase.Value != MatchPhase.Playing) return;
            var players = FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None);
            for (int i = 0; i < players.Length; i++)
            {
                var p = players[i];
                if (p != null && p.IsAlive.Value && !p.IsHidden.Value && !p.IsDealt && p.Role.Value == PlayerRole.Survivor)
                {
                    if (Vector3.Distance(p.transform.position, center) <= radius &&
                        GameplayPhysics.HasLineOfSight(center + Vector3.up * 0.15f,
                            p.transform.position + Vector3.up * 0.9f, null, p.transform))
                    {
                        p.ApplyOilSlowServer(duration);
                    }
                }
            }
        }

        private static void SpawnVisualPuddle(Vector3 point, float radius, bool isServerAuthority, float slowDuration)
        {
            GameObject puddle = new GameObject();
            puddle.name = "BabyOilSlickPuddle";
            puddle.transform.position = point + Vector3.up * 0.03f;
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                WeaponFx.Slick(puddle.transform, radius);

            var slick = puddle.AddComponent<BabyOilSlickZone>();
            slick.Init(radius, isServerAuthority, slowDuration);
        }
    }

    public class BabyOilSlickZone : MonoBehaviour
    {
        /// <summary>Every slick on the ground right now (guest bots route round the ones they can see).</summary>
        public static readonly List<BabyOilSlickZone> Active = new List<BabyOilSlickZone>();

        private float _radius;
        private bool _isServer;
        private float _slowDuration;
        private float _timer;

        public float Radius => _radius;

        public void Init(float radius, bool isServer, float slowDuration)
        {
            _radius = radius;
            _isServer = isServer;
            _slowDuration = slowDuration;
        }

        private void OnEnable() => Active.Add(this);
        private void OnDisable() => Active.Remove(this);

        private void Update()
        {
            if (MatchStateNetwork.Instance == null || MatchStateNetwork.Instance.Phase.Value != MatchPhase.Playing)
            {
                Destroy(gameObject);
                return;
            }
            _timer += Time.deltaTime;
            if (_timer >= 7.0f)
            {
                Destroy(gameObject);
                return;
            }

            if (_isServer)
            {
                BabyOilProjectile.ApplySplashSlowServer(transform.position, _radius, _slowDuration);
                OilFooting.TickSlickServer(transform.position, _radius, Time.deltaTime);
            }
        }
    }
}
