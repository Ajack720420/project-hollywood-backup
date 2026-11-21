using System.Collections.Generic;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Reactive shooting range target: knockdown steel poppers, sliding track targets, spinning wheels, heavy steel gongs,
    /// breakaway bottles/crates, and chain-exploding barrels. Works in solo or multiplayer under HangoutTargetRange.
    /// </summary>
    public sealed class WorldShootingTarget : MonoBehaviour
    {
        public enum TargetKind : byte { Popper = 0, Mover = 1, Spinner = 2, Gong = 3, Breakable = 4, ExplosiveBarrel = 5 }

        public TargetKind kind = TargetKind.Popper;
        public Transform pivot;
        public float distanceMetres = 25f;
        public float resetSeconds = 3.0f;
        public Vector3 moveAxis = Vector3.right;
        public float moveRange = 5f, moveSpeed = 2.4f, movePhase;
        public MeshRenderer[] flashRenderers;
        public Material idleMat, hitMat;

        [HideInInspector] public HangoutTargetRange rangeOwner;
        [HideInInspector] public int targetIndex = -1;

        public static int TotalHits { get; private set; }
        public static int TotalExplosions { get; private set; }
        public bool IsDown => _downUntil > Time.time;

        private Vector3 _homeLocalPos;
        private Quaternion _homeLocalRot;
        private float _downUntil = -1f, _flashUntil = -1f, _spinVel, _curAngle, _wobble;
        private bool _detonated;
        private static readonly Collider[] s_BlastCols = new Collider[48];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetTelemetry()
        {
            TotalHits = 0;
            TotalExplosions = 0;
        }

        private void Awake()
        {
            var p = pivot != null ? pivot : transform;
            _homeLocalPos = p.localPosition;
            _homeLocalRot = p.localRotation;
            // Static movers start moving immediately; static poppers only need Update when reacting.
            enabled = kind == TargetKind.Mover;
        }

        /// <summary>Server: registers a bullet hit, triggers explosive/physics consequences, and broadcasts feedback.</summary>
        public void HitServer(NetworkPlayerCharacter shooter, HangoutGun gun, Vector3 hitPoint, Vector3 dir, Collider hitCol)
        {
            if (kind == TargetKind.ExplosiveBarrel && _detonated) return;
            TotalHits++;

            string notice;
            bool special = false;
            switch (kind)
            {
                case TargetKind.ExplosiveBarrel:
                    DetonateServer(shooter, hitPoint);
                    notice = "BOOM! BARREL!";
                    special = true;
                    break;
                case TargetKind.Gong:
                    notice = $"GONG PING! ({distanceMetres:0}M)";
                    special = true;
                    break;
                case TargetKind.Breakable:
                    notice = $"SHATTER! ({distanceMetres:0}M)";
                    break;
                case TargetKind.Mover:
                    notice = $"MOVING HIT! ({distanceMetres:0}M)";
                    break;
                case TargetKind.Spinner:
                    notice = "SPINNER HIT!";
                    break;
                default:
                    notice = $"PING! {distanceMetres:0}M";
                    break;
            }
            if (shooter != null && shooter.IsSpawned) shooter.HangoutCombatNoticeRpc(notice, special);

            float power = HangoutGunRules.Of(gun).launches ? 2.1f : gun == HangoutGun.Pistol ? 1.15f : .95f;
            if (rangeOwner != null && rangeOwner.IsSpawned && targetIndex >= 0)
                rangeOwner.BroadcastHitRpc(targetIndex, hitPoint, dir, power);
            else
                PlayLocalReaction(hitPoint, dir, power);
        }

        private void DetonateServer(NetworkPlayerCharacter shooter, Vector3 origin)
        {
            _detonated = true;
            _downUntil = Time.time + Mathf.Max(5f, resetSeconds);
            TotalExplosions++;
            enabled = true;

            int n = Physics.OverlapSphereNonAlloc(origin, 8.5f, s_BlastCols, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            var hitZombies = new HashSet<HangoutZombie>();
            var hitTargets = new HashSet<WorldShootingTarget>();
            var hitProps = new HashSet<WorldStuntProp>();
            var hitPlayers = new HashSet<NetworkPlayerCharacter>();
            for (int i = 0; i < n; i++)
            {
                var c = s_BlastCols[i];
                if (c == null) continue;
                var z = c.GetComponentInParent<HangoutZombie>();
                if (z != null && !z.IsDead && hitZombies.Add(z))
                    z.BlastKillServer(shooter, origin, (z.transform.position - origin).normalized);
                var t = c.GetComponentInParent<WorldShootingTarget>();
                if (t != null && t != this && t.kind == TargetKind.ExplosiveBarrel && !t._detonated && hitTargets.Add(t))
                    t.HitServer(shooter, HangoutGun.Shotgun, t.transform.position, (t.transform.position - origin).normalized, c);
                var p = c.GetComponentInParent<WorldStuntProp>();
                if (p != null && hitProps.Add(p))
                    p.ShootImpact(p.transform.position - origin, 28f);
                var pl = c.GetComponentInParent<NetworkPlayerCharacter>();
                if (pl != null && pl.IsSpawned && !pl.IsRidingVehicle && hitPlayers.Add(pl))
                {
                    if (shooter == null || HangoutRules.PranksAllowed(shooter.HangoutChill.Value, pl.HangoutChill.Value))
                    {
                        Vector3 away = pl.transform.position - origin; away.y = 0f;
                        if (away.sqrMagnitude > .01f && away.sqrMagnitude < 42f)
                            pl.LaunchServer(away.normalized, 11f, 4.6f, "BARREL BLAST");
                    }
                }
            }
        }

        internal void PlayLocalReaction(Vector3 hitPoint, Vector3 dir, float power)
        {
            _flashUntil = Time.time + .28f;
            SetFlashMat(true);

            switch (kind)
            {
                case TargetKind.Popper:
                    _downUntil = Time.time + resetSeconds;
                    GunSfx.SteelPing(hitPoint, 1.0f);
                    CombatImpactEffects.Play(ImpactEffectKind.SpatulaSmack, hitPoint, dir);
                    break;
                case TargetKind.Breakable:
                    _downUntil = Time.time + resetSeconds;
                    SetCollidersEnabled(false);
                    SetVisualsVisible(false);
                    GunSfx.TargetBreak(hitPoint);
                    CombatImpactEffects.Play(ImpactEffectKind.Splinters, hitPoint, dir);
                    break;
                case TargetKind.Gong:
                    _wobble = Mathf.Clamp(_wobble + 24f * power, -35f, 35f);
                    GunSfx.SteelPing(hitPoint, .68f);
                    CombatImpactEffects.Play(ImpactEffectKind.SpatulaSmack, hitPoint, dir);
                    break;
                case TargetKind.Mover:
                    _wobble = Mathf.Clamp(_wobble + 18f * power, -28f, 28f);
                    GunSfx.SteelPing(hitPoint, 1.15f);
                    CombatImpactEffects.Play(ImpactEffectKind.SpatulaSmack, hitPoint, dir);
                    break;
                case TargetKind.Spinner:
                    _spinVel = Mathf.Clamp(_spinVel + 540f * power, -1800f, 1800f);
                    GunSfx.SteelPing(hitPoint, 1.28f);
                    CombatImpactEffects.Play(ImpactEffectKind.SpatulaSmack, hitPoint, dir);
                    break;
                case TargetKind.ExplosiveBarrel:
                    _detonated = true;
                    _downUntil = Time.time + Mathf.Max(5f, resetSeconds);
                    SetCollidersEnabled(false);
                    SetVisualsVisible(false);
                    GunSfx.BarrelBoom(hitPoint);
                    CombatImpactEffects.Play(ImpactEffectKind.Elimination, hitPoint + Vector3.up * .5f, dir);
                    break;
            }
            enabled = true;
        }

        private void SetFlashMat(bool lit)
        {
            if (flashRenderers == null) return;
            Material m = lit ? hitMat : idleMat;
            if (m == null) return;
            for (int i = 0; i < flashRenderers.Length; i++)
            {
                if (flashRenderers[i] == null) continue;
                var mats = flashRenderers[i].sharedMaterials;
                if (mats.Length > 1 && kind != TargetKind.ExplosiveBarrel) mats[mats.Length - 1] = m;
                else if (mats.Length > 0) mats[0] = m;
                flashRenderers[i].sharedMaterials = mats;
            }
        }

        private void SetVisualsVisible(bool visible)
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
        }

        private void SetCollidersEnabled(bool on)
        {
            foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = on;
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, .05f);
            float now = Time.time;
            var p = pivot != null ? pivot : transform;

            if (_flashUntil > 0f && now >= _flashUntil) { _flashUntil = -1f; SetFlashMat(false); }

            switch (kind)
            {
                case TargetKind.Mover:
                {
                    float offset = Mathf.Sin(now * moveSpeed + movePhase) * moveRange;
                    p.localPosition = _homeLocalPos + moveAxis * offset;
                    _wobble = Mathf.Lerp(_wobble, 0f, dt * 8f);
                    p.localRotation = _homeLocalRot * Quaternion.Euler(_wobble, 0f, 0f);
                    break;
                }
                case TargetKind.Spinner:
                {
                    _curAngle = (_curAngle + _spinVel * dt) % 360f;
                    _spinVel = Mathf.MoveTowards(_spinVel, 0f, 420f * dt);
                    p.localRotation = _homeLocalRot * Quaternion.Euler(_curAngle, 0f, 0f);
                    if (Mathf.Abs(_spinVel) < .5f && _flashUntil < 0f) enabled = false;
                    break;
                }
                case TargetKind.Gong:
                {
                    _wobble = Mathf.Lerp(_wobble, 0f, dt * 6f);
                    p.localRotation = _homeLocalRot * Quaternion.Euler(_wobble, 0f, 0f);
                    if (Mathf.Abs(_wobble) < .2f && _flashUntil < 0f) { p.localRotation = _homeLocalRot; enabled = false; }
                    break;
                }
                case TargetKind.Popper:
                {
                    float want = now < _downUntil ? 84f : 0f;
                    _curAngle = Mathf.MoveTowards(_curAngle, want, (now < _downUntil ? 540f : 260f) * dt);
                    p.localRotation = _homeLocalRot * Quaternion.Euler(_curAngle, 0f, 0f);
                    if (now >= _downUntil && Mathf.Abs(_curAngle) < .1f && _flashUntil < 0f)
                    {
                        p.localRotation = _homeLocalRot;
                        enabled = false;
                    }
                    break;
                }
                case TargetKind.Breakable:
                case TargetKind.ExplosiveBarrel:
                {
                    if (now >= _downUntil)
                    {
                        _detonated = false;
                        _downUntil = -1f;
                        SetVisualsVisible(true);
                        SetCollidersEnabled(true);
                        SetFlashMat(false);
                        enabled = false;
                    }
                    break;
                }
            }
        }
    }
}
