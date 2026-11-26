using System.Collections.Generic;
using ProjectHollywood.Motion;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Pooled open-world zombie enemy built from the Mix Engine low-poly zombie rig and animated with baked Mixamo zombie
    /// clips (Resources/Motion/ZombiePack.bytes). Supports body/headshot colliders, stagger reactions, car splats, and
    /// Mixamo death falls synced from HangoutZombieArena.
    /// </summary>
    public sealed class HangoutZombie : MonoBehaviour
    {
        public enum Archetype : byte { Shambler = 0, Runner = 1, Crawler = 2, Brute = 3 }
        public enum AnimState : byte { Idle = 0, Scream = 1, Walk = 2, Run = 3, Crawl = 4, Attack = 5, Hit = 6, Dead = 7 }

        public const float BodyRadius = .36f;

        private static GameObject s_ModelPrefab;
        private static MotionPack s_Pack;
        private static bool s_Loaded;
        private static Material s_EyeMatRed, s_EyeMatGreen;
        private static readonly int BaseColorFactorId = Shader.PropertyToID("baseColorFactor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public static readonly List<HangoutZombie> Active = new List<HangoutZombie>(32);
        public static int TotalKillsSession { get; private set; }
        public static int TotalHeadshotsSession { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetTelemetry()
        {
            Active.Clear();
            TotalKillsSession = 0;
            TotalHeadshotsSession = 0;
        }

        [HideInInspector] public HangoutZombieArena arena;
        [HideInInspector] public byte slotIndex;

        public Archetype Kind { get; private set; }
        public AnimState State { get; private set; }
        public bool IsActive { get; private set; }
        public bool IsDead => State == AnimState.Dead;
        public float Hp { get; private set; }
        public float MaxHp { get; private set; }
        public float AttackReadyAt { get; set; }
        public float DeadUntil { get; private set; }
        public float ScreamUntil { get; private set; }
        public float HitUntil { get; private set; }
        public float AttackAnimUntil { get; set; }
        public bool AttackDealt { get; set; }
        public Vector3 Velocity;
        public Vector3 NetTargetPos;
        public float NetTargetYaw;

        private CapsuleCollider _bodyCol;
        private SphereCollider _headCol, _carSensor;
        private Transform _headAnchor, _visualRoot;
        private MotionRigBinding _binding;
        private Quaternion[] _pose, _prevPose;
        private Vector3 _pelvis, _prevPelvis;
        private string _clipKey = "zombie_idle", _prevKey;
        private float _blend = 1f, _clipTime, _prevTime;
        private float _flingTime;
        private Vector3 _flingVel;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _mpb;

        public Vector3 AimChestPoint => transform.position + Vector3.up * (Kind == Archetype.Crawler ? .48f : 1.28f);

        private void Awake()
        {
            BuildColliders();
            BuildVisualIfGraphics();
            DeactivateImmediate();
        }

        private void BuildColliders()
        {
            _bodyCol = gameObject.AddComponent<CapsuleCollider>();
            _bodyCol.radius = BodyRadius;
            _bodyCol.height = 1.65f;
            _bodyCol.center = new Vector3(0f, .825f, 0f);
            _bodyCol.isTrigger = false;

            var headGo = new GameObject("HeadHitbox");
            headGo.transform.SetParent(transform, false);
            headGo.transform.localPosition = new Vector3(0f, 1.58f, .05f);
            _headAnchor = headGo.transform;
            _headCol = headGo.AddComponent<SphereCollider>();
            _headCol.radius = .25f;
            _headCol.isTrigger = false;

            _carSensor = gameObject.AddComponent<SphereCollider>();
            _carSensor.radius = .68f;
            _carSensor.center = new Vector3(0f, .82f, 0f);
            _carSensor.isTrigger = true;
        }

        private void BuildVisualIfGraphics()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            if (!s_Loaded)
            {
                s_Loaded = true;
                s_ModelPrefab = Resources.Load<GameObject>("Hangout/ZombieModel");
                s_Pack = MotionPack.Load("Zombie");
            }
            if (s_ModelPrefab == null) return;

            var vis = Instantiate(s_ModelPrefab, transform, false);
            vis.name = "ZombieVisual";
            _visualRoot = vis.transform;
            _renderers = vis.GetComponentsInChildren<Renderer>(true);
            foreach (var r in _renderers) if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = false;

            Transform headBone = null;
            foreach (var t in vis.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "head") { headBone = t; break; }
            }
            if (headBone != null && _headAnchor != null)
            {
                _headAnchor.SetParent(headBone, false);
                _headAnchor.localPosition = Vector3.up * .12f;
            }
            if (s_Pack != null)
            {
                _binding = MotionRigBinding.Bind(vis, s_Pack);
                if (_binding != null)
                {
                    _pose = new Quaternion[s_Pack.bones.Length];
                    _prevPose = new Quaternion[s_Pack.bones.Length];
                }
            }
            AttachEyeAccents(vis);
            _mpb = new MaterialPropertyBlock();
        }

        private static void AttachEyeAccents(GameObject vis)
        {
            if (s_EyeMatRed == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                if (shader != null)
                {
                    s_EyeMatRed = new Material(shader) { color = new Color(1.6f, .16f, .08f) };
                    s_EyeMatGreen = new Material(shader) { color = new Color(.25f, 1.5f, .20f) };
                }
            }
            if (s_EyeMatRed == null) return;
            foreach (string eyeName in new[] { "L_eye_063", "R_eye_064" })
            {
                foreach (var t in vis.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name != eyeName) continue;
                    var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    dot.name = "GlowEye";
                    Destroy(dot.GetComponent<Collider>());
                    dot.transform.SetParent(t, false);
                    dot.transform.localScale = Vector3.one * .028f;
                    var mr = dot.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = s_EyeMatGreen;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    break;
                }
            }
        }

        public void Spawn(Archetype kind, Vector3 pos, float yaw, float hpScale = 1f)
        {
            Kind = kind;
            transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            NetTargetPos = pos;
            NetTargetYaw = yaw;
            Velocity = Vector3.zero;
            _flingTime = 0f;
            MaxHp = (kind switch
            {
                Archetype.Brute => 280f,
                Archetype.Runner => 60f,
                Archetype.Crawler => 55f,
                _ => 90f,
            }) * Mathf.Max(1f, hpScale);
            Hp = MaxHp;
            State = AnimState.Scream;
            ScreamUntil = Time.time + (kind == Archetype.Runner ? .7f : 1.25f);
            HitUntil = -1f;
            AttackAnimUntil = -1f;
            DeadUntil = -1f;
            AttackDealt = false;
            AttackReadyAt = Time.time + 1.0f;

            float scale = kind == Archetype.Brute ? 1.28f : kind == Archetype.Runner ? .96f : 1.0f;
            if (_visualRoot != null) _visualRoot.localScale = Vector3.one * scale;
            ConfigureColliders(kind, true);
            ApplyArchetypeStyle(kind);

            _clipTime = (slotIndex * .37f) % 1.5f;
            _prevKey = null;
            _clipKey = "zombie_scream";
            _blend = 1f;

            IsActive = true;
            if (!Active.Contains(this)) Active.Add(this);
            gameObject.SetActive(true);
        }

        public void DeactivateImmediate()
        {
            IsActive = false;
            Active.Remove(this);
            gameObject.SetActive(false);
        }

        private void ConfigureColliders(Archetype kind, bool alive)
        {
            bool crawl = kind == Archetype.Crawler;
            if (_bodyCol != null)
            {
                _bodyCol.enabled = alive;
                // Keep torso capsule ending at shoulder/chin height so headshots on HeadHitbox connect reliably.
                _bodyCol.height = crawl ? .72f : kind == Archetype.Brute ? 1.72f : 1.38f;
                _bodyCol.radius = kind == Archetype.Brute ? .48f : .36f;
                _bodyCol.center = new Vector3(0f, _bodyCol.height * .5f, 0f);
            }
            if (_headAnchor != null && _headAnchor.parent == transform)
                _headAnchor.localPosition = crawl ? new Vector3(0f, .58f, .32f) : kind == Archetype.Brute ? new Vector3(0f, 1.98f, .06f) : new Vector3(0f, 1.58f, .05f);
            if (_headCol != null) _headCol.enabled = alive;
            if (_carSensor != null) _carSensor.enabled = alive;
        }

        private void ApplyArchetypeStyle(Archetype kind)
        {
            if (_renderers == null || _mpb == null) return;
            Color tint = kind switch
            {
                Archetype.Runner => new Color(1.05f, .76f, .76f, 1f),
                Archetype.Brute => new Color(.78f, .92f, .68f, 1f),
                Archetype.Crawler => new Color(.74f, .80f, .72f, 1f),
                _ => Color.white,
            };
            Material eyeMat = (kind == Archetype.Runner || kind == Archetype.Brute) ? s_EyeMatRed : s_EyeMatGreen;
            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r == null) continue;
                if (r.gameObject.name == "GlowEye")
                {
                    if (eyeMat != null) r.sharedMaterial = eyeMat;
                    continue;
                }
                _mpb.Clear();
                _mpb.SetColor(BaseColorFactorId, tint);
                _mpb.SetColor(BaseColorId, tint);
                r.SetPropertyBlock(_mpb);
            }
        }

        public static float MoveSpeedOf(Archetype kind) => kind switch
        {
            Archetype.Runner => 4.9f,
            Archetype.Crawler => 1.75f,
            Archetype.Brute => 2.15f,
            _ => 2.55f,
        };

        /// <summary>Server: applies bullet damage, distinguishes headshots, handles stagger & Mixamo death fall.</summary>
        public void TakeShotServer(NetworkPlayerCharacter shooter, HangoutGun gun, Vector3 hitPoint, Vector3 dir, Collider hitCol)
        {
            if (!IsActive || IsDead) return;
            bool headshot = hitCol != null && hitCol == _headCol;
            float baseDmg = gun switch
            {
                HangoutGun.Shotgun => 30f,
                HangoutGun.Pistol => 38f,
                HangoutGun.Smg => 22f,
                _ => 25f,
            };
            float dmg = headshot ? baseDmg * 3.0f : baseDmg;
            Hp -= dmg;

            if (Hp <= 0f)
            {
                TotalKillsSession++;
                if (headshot) TotalHeadshotsSession++;
                bool fling = gun == HangoutGun.Shotgun || headshot;
                arena?.NotifyKillServer(this, shooter, hitPoint, dir, headshot, fling);
                TriggerDeathLocal(hitPoint, dir, headshot, fling);
            }
            else
            {
                HitUntil = Time.time + .38f;
                if (State != AnimState.Attack) State = AnimState.Hit;
                arena?.NotifyHitServer(this, shooter, hitPoint, dir, headshot);
                PlayHitFeedbackLocal(hitPoint, dir, headshot);
            }
        }

        /// <summary>Server: explosive barrel blast kills zombie dramatically.</summary>
        public void BlastKillServer(NetworkPlayerCharacter shooter, Vector3 origin, Vector3 away)
        {
            if (!IsActive || IsDead) return;
            TotalKillsSession++;
            arena?.NotifyKillServer(this, shooter, transform.position + Vector3.up * .9f, away, false, true);
            TriggerDeathLocal(transform.position + Vector3.up * .9f, away, false, true);
        }

        /// <summary>Server: car impact at speed kills & launches the zombie cleanly ahead of bumper contact.</summary>
        public void CarSplatterServer(NetworkPlayerCharacter driver, Vector3 away)
        {
            if (!IsActive || IsDead || arena == null || !arena.IsServer) return;
            TotalKillsSession++;
            Vector3 hitPt = transform.position + Vector3.up * .9f;
            arena.NotifyKillServer(this, driver, hitPt, away, false, true);
            TriggerDeathLocal(hitPt, away, false, true);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!IsActive || IsDead || arena == null || !arena.IsServer) return;
            var car = other.GetComponentInParent<HangoutVehicle>();
            if (car == null || !car.IsSpawned) return;
            var rb = car.GetComponent<Rigidbody>();
            Vector3 v = rb != null ? rb.linearVelocity : car.transform.forward * car.SpeedMetresPerSecond;
            if (v.magnitude < 4.5f) return;
            Vector3 away = (v.normalized + Vector3.up * .35f).normalized;
            NetworkPlayerCharacter driver = null;
            foreach (var actor in NetworkPlayerCharacter.MechanicsActors)
                if (actor != null && actor.IsSpawned && actor.RidingVehicle == car) { driver = actor; break; }
            CarSplatterServer(driver, away);
        }

        internal void PlayHitFeedbackLocal(Vector3 hitPoint, Vector3 dir, bool headshot)
        {
            GunSfx.ZombieHit(hitPoint, headshot);
            CombatImpactEffects.Play(ImpactEffectKind.AxeHit, hitPoint, dir);
            HitUntil = Time.time + .38f;
            if (!IsDead && State != AnimState.Attack) SetState(AnimState.Hit);
        }

        internal void TriggerDeathLocal(Vector3 hitPoint, Vector3 dir, bool headshot, bool fling)
        {
            if (IsDead) return;
            Hp = 0f;
            State = AnimState.Dead;
            DeadUntil = Time.time + 2.8f;
            ConfigureColliders(Kind, false);
            if (fling)
            {
                Vector3 hDir = new Vector3(dir.x, 0f, dir.z);
                hDir = hDir.sqrMagnitude > .01f ? hDir.normalized : -transform.forward;
                _flingVel = hDir * (headshot ? 6.5f : 11.5f) + Vector3.up * (headshot ? 3.2f : 4.8f);
                _flingTime = .45f;
            }
            GunSfx.ZombieHit(hitPoint, headshot);
            GunSfx.ZombieDeath(transform.position);
            CombatImpactEffects.Play(ImpactEffectKind.Elimination, hitPoint, dir);
            SwitchClip((slotIndex & 1) == 0 ? "zombie_death" : "zombie_dying", 0f);
        }

        internal void SetState(AnimState next)
        {
            if (State == AnimState.Dead && next != AnimState.Dead) return;
            State = next;
        }

        private string WantClipKey() => State switch
        {
            AnimState.Scream => "zombie_scream",
            AnimState.Walk => "zombie_walk",
            AnimState.Run => "zombie_run",
            AnimState.Crawl => "zombie_crawl",
            AnimState.Attack => (slotIndex & 1) == 0 ? "zombie_attack" : "zombie_attack2",
            AnimState.Hit => "zombie_hit",
            AnimState.Dead => (slotIndex & 1) == 0 ? "zombie_death" : "zombie_dying",
            _ => "zombie_idle",
        };

        private void SwitchClip(string key, float startTime)
        {
            if (_clipKey == key) return;
            _prevKey = _clipKey;
            _prevTime = _clipTime;
            _clipKey = key;
            _clipTime = startTime;
            _blend = 0f;
        }

        internal void TickVisuals(float dt)
        {
            if (!IsActive) return;

            if (_flingTime > 0f)
            {
                _flingTime -= dt;
                _flingVel.y -= 18f * dt;
                transform.position += _flingVel * dt;
                float g = arena != null ? arena.FloorHeightAt(transform.position.x, transform.position.z) : HangoutWorldLayout.GroundHeight(transform.position.x, transform.position.z);
                if (transform.position.y < g)
                {
                    Vector3 p = transform.position; p.y = g; transform.position = p;
                    _flingVel = Vector3.zero;
                    _flingTime = 0f;
                }
            }

            if (_binding == null || s_Pack == null) return;
            string want = WantClipKey();
            if (want != _clipKey) SwitchClip(want, 0f);

            var clip = s_Pack.Get(_clipKey) ?? s_Pack.Get("zombie_idle");
            if (clip == null) return;

            float rate = 1f;
            if (State == AnimState.Walk || State == AnimState.Run || State == AnimState.Crawl)
            {
                float speed = Mathf.Max(.4f, Velocity.magnitude);
                if (clip.nominalSpeed > .1f) rate = Mathf.Clamp(speed / clip.nominalSpeed, .8f, 3.8f);
                else rate = State == AnimState.Run ? 1.5f : 1.35f;
            }
            else if (State == AnimState.Hit || State == AnimState.Attack) rate = 1.25f;

            _clipTime += dt * rate;
            if (clip.loop && clip.duration > .01f) _clipTime %= clip.duration;
            else _clipTime = Mathf.Min(_clipTime, clip.duration);

            s_Pack.Sample(clip, _clipTime, _pose, out _pelvis);
            if (_blend < 1f && _prevKey != null)
            {
                var prev = s_Pack.Get(_prevKey);
                if (prev != null)
                {
                    _prevTime = prev.loop && prev.duration > .01f ? (_prevTime + dt) % prev.duration : Mathf.Min(_prevTime + dt, prev.duration);
                    s_Pack.Sample(prev, _prevTime, _prevPose, out _prevPelvis);
                    _blend = Mathf.Min(1f, _blend + dt / .16f);
                    for (int i = 0; i < _pose.Length; i++) _pose[i] = Quaternion.Slerp(_prevPose[i], _pose[i], _blend);
                    _pelvis = Vector3.Lerp(_prevPelvis, _pelvis, _blend);
                }
                else _blend = 1f;
            }
            else _blend = 1f;

            _binding.Apply(_pose, _pelvis, 1f);
        }
    }
}
