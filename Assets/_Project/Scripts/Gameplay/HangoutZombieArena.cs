using System.Collections.Generic;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Server-authoritative Zombie Quarantine Arena coordinator in HangoutWorld: spawns escalating Mixamo zombie waves
    /// (Shamblers, Runners, Crawlers, Brutes), runs swarm separation + cover avoidance, syncs active slot state across all
    /// connected friends via compact RPCs, and broadcasts live wave/kill telemetry to the HUD.
    /// </summary>
    public sealed class HangoutZombieArena : NetworkBehaviour
    {
        public const int PoolCapacity = 24;

        public Vector3 arenaCenter;
        public float arenaFloorY = float.NaN;
        public float arenaRadius = 38f;
        public float triggerRadius = 46f;
        public Vector3[] spawnPoints;
        public Bounds[] obstacleBounds;

        public float FloorHeightAt(float x, float z)
        {
            float g = W.GroundHeight(x, z);
            return float.IsNaN(arenaFloorY) ? g : Mathf.Max(g, arenaFloorY);
        }

        public static HangoutZombieArena ActiveInstance { get; private set; }

        public NetworkVariable<int> Wave = new NetworkVariable<int>(0);
        public NetworkVariable<int> AliveCount = new NetworkVariable<int>(0);
        public NetworkVariable<int> TotalKills = new NetworkVariable<int>(0);
        public NetworkVariable<int> TotalHeadshots = new NetworkVariable<int>(0);
        public NetworkVariable<bool> SwarmActive = new NetworkVariable<bool>(false);
        public NetworkVariable<byte> PhaseState = new NetworkVariable<byte>(0); // 0=Standby, 1=WaveLive, 2=Intermission

        private readonly HangoutZombie[] _pool = new HangoutZombie[PoolCapacity];
        private int _waveRemainingToSpawn;
        private float _nextSpawnAt, _intermissionUntil, _emptySince = -1f, _nextSyncAt;
        private uint _syncSerial;

        private readonly byte[] _syncKinds = new byte[PoolCapacity];
        private readonly byte[] _syncAnims = new byte[PoolCapacity];
        private readonly float[] _syncX = new float[PoolCapacity];
        private readonly float[] _syncZ = new float[PoolCapacity];
        private readonly float[] _syncYaw = new float[PoolCapacity];

        private void Awake()
        {
            ActiveInstance = this;
            var preview = transform.Find("BuildPreviewZombies");
            if (Application.isPlaying && preview != null) Destroy(preview.gameObject);
            BuildPool();
        }

        public override void OnDestroy()
        {
            if (ActiveInstance == this) ActiveInstance = null;
            base.OnDestroy();
        }

        private void BuildPool()
        {
            var container = new GameObject("Swarm Pool");
            container.transform.SetParent(transform, false);
            for (int i = 0; i < PoolCapacity; i++)
            {
                var go = new GameObject("Hangout Zombie " + i);
                go.transform.SetParent(container.transform, false);
                var z = go.AddComponent<HangoutZombie>();
                z.arena = this;
                z.slotIndex = (byte)i;
                _pool[i] = z;
            }
        }

        /// <summary>Server/Tests: starts Wave 1 immediately or advances cleanly to the next wave.</summary>
        public void StartOrAdvanceWaveServer()
        {
            if (!IsServer) return;
            BeginWaveServer(Mathf.Max(1, Wave.Value + 1));
        }

        private void BeginWaveServer(int wave)
        {
            ClearPoolServer();
            Wave.Value = wave;
            SwarmActive.Value = true;
            PhaseState.Value = 1;
            _waveRemainingToSpawn = Mathf.Min(40, 6 + wave * 4);
            AliveCount.Value = _waveRemainingToSpawn;
            _nextSpawnAt = Time.time + .1f;
            _emptySince = -1f;
            AnnounceArenaNoticeServer($"ZOMBIE WAVE {wave} INBOUND! ({_waveRemainingToSpawn} HOSTILES)", true);
        }

        private void ClearPoolServer()
        {
            for (int i = 0; i < PoolCapacity; i++)
            {
                if (_pool[i] != null && _pool[i].IsActive) _pool[i].DeactivateImmediate();
            }
        }

        private void Update()
        {
            if (!IsSpawned) return;
            float dt = Mathf.Min(Time.deltaTime, .05f);
            if (IsServer) TickServer(dt);
            else TickClient(dt);
            for (int i = 0; i < PoolCapacity; i++)
                if (_pool[i] != null && _pool[i].IsActive) _pool[i].TickVisuals(dt);
        }

        private NetworkPlayerCharacter NearestTargetPlayer(Vector3 from, float maxDist)
        {
            NetworkPlayerCharacter best = null;
            float bestD2 = maxDist * maxDist;
            foreach (var p in NetworkPlayerCharacter.MechanicsActors)
            {
                if (p == null || !p.IsSpawned || !p.IsAlive.Value || p.IsHidden.Value || p.IsRecoveryProxy.Value) continue;
                float d2 = (p.transform.position - from).sqrMagnitude;
                if (d2 < bestD2) { bestD2 = d2; best = p; }
            }
            return best;
        }

        private void TickServer(float dt)
        {
            bool anyInside = NearestTargetPlayer(arenaCenter, triggerRadius) != null;
            if (!SwarmActive.Value)
            {
                if (anyInside) BeginWaveServer(1);
                return;
            }

            if (anyInside) _emptySince = -1f;
            else
            {
                if (_emptySince < 0f) _emptySince = Time.time;
                if (Time.time - _emptySince > 14f)
                {
                    ClearPoolServer();
                    SwarmActive.Value = false;
                    PhaseState.Value = 0;
                    Wave.Value = 0;
                    AliveCount.Value = 0;
                    BroadcastSyncServer();
                    return;
                }
            }

            if (PhaseState.Value == 2)
            {
                if (Time.time >= _intermissionUntil) BeginWaveServer(Wave.Value + 1);
                BroadcastSyncServer();
                return;
            }

            int liveNow = 0;
            float now = Time.time;
            for (int i = 0; i < PoolCapacity; i++)
            {
                var z = _pool[i];
                if (z == null || !z.IsActive) continue;
                if (z.IsDead)
                {
                    if (now >= z.DeadUntil) z.DeactivateImmediate();
                    continue;
                }
                liveNow++;
                StepZombieAi(z, i, dt, now);
            }

            int maxConcurrent = Mathf.Min(18, 7 + Wave.Value * 2);
            if (_waveRemainingToSpawn > 0 && liveNow < maxConcurrent && now >= _nextSpawnAt)
            {
                int slot = FindFreeSlot();
                if (slot >= 0)
                {
                    SpawnIntoSlotServer(slot);
                    _waveRemainingToSpawn--;
                    liveNow++;
                    _nextSpawnAt = now + Mathf.Max(.32f, .95f - Wave.Value * .06f);
                }
            }

            int left = liveNow + _waveRemainingToSpawn;
            if (AliveCount.Value != left) AliveCount.Value = left;

            if (left == 0 && PhaseState.Value == 1)
            {
                PhaseState.Value = 2;
                _intermissionUntil = now + 4.5f;
                AnnounceArenaNoticeServer($"WAVE {Wave.Value} CLEARED! NEXT WAVE IN 4.5s", true);
            }

            if (now >= _nextSyncAt)
            {
                _nextSyncAt = now + .09f;
                BroadcastSyncServer();
            }
        }

        private void StepZombieAi(HangoutZombie z, int idx, float dt, float now)
        {
            if (z.State == HangoutZombie.AnimState.Scream)
            {
                z.Velocity = Vector3.zero;
                if (now >= z.ScreamUntil) z.SetState(ChasingAnimOf(z.Kind));
                return;
            }

            if (z.State == HangoutZombie.AnimState.Hit && now < z.HitUntil)
            {
                z.Velocity = Vector3.Lerp(z.Velocity, Vector3.zero, dt * 8f);
                return;
            }

            var target = NearestTargetPlayer(z.transform.position, 90f);
            if (target == null)
            {
                z.Velocity = Vector3.zero;
                z.SetState(HangoutZombie.AnimState.Idle);
                return;
            }

            Vector3 toPlayer = target.transform.position - z.transform.position;
            toPlayer.y = 0f;
            float dist = toPlayer.magnitude;
            Vector3 desiredDir = dist > .01f ? toPlayer / dist : z.transform.forward;

            float wantYaw = Mathf.Atan2(desiredDir.x, desiredDir.z) * Mathf.Rad2Deg;
            float nextYaw = Mathf.MoveTowardsAngle(z.transform.eulerAngles.y, wantYaw, (z.Kind == HangoutZombie.Archetype.Runner ? 280f : 190f) * dt);
            z.transform.rotation = Quaternion.Euler(0f, nextYaw, 0f);

            if (z.State == HangoutZombie.AnimState.Attack)
            {
                z.Velocity = Vector3.zero;
                if (!z.AttackDealt && now >= z.AttackAnimUntil - .75f)
                {
                    z.AttackDealt = true;
                    if (dist < 2.25f && !target.IsRidingVehicle && HangoutRules.PranksAllowed(false, target.HangoutChill.Value))
                    {
                        target.LaunchServer(desiredDir, 5.2f, 2.4f, "ZOMBIE SWIPE");
                        GunSfx.ZombieGroan(z.transform.position);
                    }
                }
                if (now >= z.AttackAnimUntil) z.SetState(ChasingAnimOf(z.Kind));
                return;
            }

            if (dist <= 1.75f && now >= z.AttackReadyAt && z.Kind != HangoutZombie.Archetype.Crawler)
            {
                z.SetState(HangoutZombie.AnimState.Attack);
                z.AttackReadyAt = now + 1.55f;
                z.AttackAnimUntil = now + 1.15f;
                z.AttackDealt = false;
                z.Velocity = Vector3.zero;
                ZombieEventRpc((byte)idx, 3, (byte)z.Kind, z.transform.position, desiredDir);
                return;
            }

            // Swarm separation steering so horde fans out cleanly rather than collapsing to one spot.
            Vector3 steer = desiredDir;
            for (int j = 0; j < PoolCapacity; j++)
            {
                if (j == idx) continue;
                var other = _pool[j];
                if (other == null || !other.IsActive || other.IsDead) continue;
                Vector3 diff = z.transform.position - other.transform.position; diff.y = 0f;
                float d2 = diff.sqrMagnitude;
                if (d2 > .0001f && d2 < 1.35f * 1.35f)
                    steer += diff.normalized * (1.25f * (1f - Mathf.Sqrt(d2) / 1.35f));
            }
            steer.y = 0f;
            if (steer.sqrMagnitude > .01f) steer.Normalize();

            float speed = HangoutZombie.MoveSpeedOf(z.Kind);
            z.Velocity = steer * speed;
            Vector3 nextPos = z.transform.position + z.Velocity * dt;
            ClampInsideObstaclesAndArena(ref nextPos);
            nextPos.y = FloorHeightAt(nextPos.x, nextPos.z);
            z.transform.position = nextPos;
            z.SetState(ChasingAnimOf(z.Kind));
        }

        private void ClampInsideObstaclesAndArena(ref Vector3 p)
        {
            Vector3 fromC = p - arenaCenter; fromC.y = 0f;
            float maxR = arenaRadius - 1.2f;
            if (fromC.magnitude > maxR)
            {
                Vector3 clamped = arenaCenter + fromC.normalized * maxR;
                p.x = clamped.x; p.z = clamped.z;
            }
            if (obstacleBounds == null) return;
            for (int i = 0; i < obstacleBounds.Length; i++)
            {
                var b = obstacleBounds[i];
                float minX = b.min.x - .55f, maxX = b.max.x + .55f;
                float minZ = b.min.z - .55f, maxZ = b.max.z + .55f;
                if (p.x > minX && p.x < maxX && p.z > minZ && p.z < maxZ)
                {
                    float dxMin = p.x - minX, dxMax = maxX - p.x;
                    float dzMin = p.z - minZ, dzMax = maxZ - p.z;
                    float m = Mathf.Min(Mathf.Min(dxMin, dxMax), Mathf.Min(dzMin, dzMax));
                    if (m == dxMin) p.x = minX;
                    else if (m == dxMax) p.x = maxX;
                    else if (m == dzMin) p.z = minZ;
                    else p.z = maxZ;
                }
            }
        }

        private static HangoutZombie.AnimState ChasingAnimOf(HangoutZombie.Archetype k) => k switch
        {
            HangoutZombie.Archetype.Runner => HangoutZombie.AnimState.Run,
            HangoutZombie.Archetype.Crawler => HangoutZombie.AnimState.Crawl,
            _ => HangoutZombie.AnimState.Walk,
        };

        private int FindFreeSlot()
        {
            for (int i = 0; i < PoolCapacity; i++) if (_pool[i] != null && !_pool[i].IsActive) return i;
            return -1;
        }

        private void SpawnIntoSlotServer(int slot)
        {
            Vector3 pt = arenaCenter + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * (arenaRadius * .68f);
            if (spawnPoints != null && spawnPoints.Length > 0)
            {
                pt = spawnPoints[(Wave.Value * 7 + slot + Random.Range(0, spawnPoints.Length)) % spawnPoints.Length];
                pt += new Vector3(Random.Range(-1.5f, 1.5f), 0f, Random.Range(-1.5f, 1.5f));
            }
            pt.y = FloorHeightAt(pt.x, pt.z);
            float yaw = Random.Range(0f, 360f);

            int w = Wave.Value;
            float roll = Random.value;
            var kind = HangoutZombie.Archetype.Shambler;
            if (w >= 3 && roll < .12f) kind = HangoutZombie.Archetype.Brute;
            else if (w >= 2 && roll < .26f) kind = HangoutZombie.Archetype.Crawler;
            else if (w >= 1 && roll < (w == 1 ? .25f : .52f)) kind = HangoutZombie.Archetype.Runner;

            _pool[slot].Spawn(kind, pt, yaw);
            ZombieEventRpc((byte)slot, 0, (byte)kind, pt, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward);
        }

        internal void NotifyHitServer(HangoutZombie z, NetworkPlayerCharacter shooter, Vector3 hitPoint, Vector3 dir, bool headshot)
        {
            if (headshot && shooter != null && shooter.IsSpawned) shooter.HangoutCombatNoticeRpc("HEADSHOT!", true);
            ZombieEventRpc(z.slotIndex, 1, (byte)(headshot ? 1 : 0), hitPoint, dir);
        }

        internal void NotifyKillServer(HangoutZombie z, NetworkPlayerCharacter shooter, Vector3 hitPoint, Vector3 dir, bool headshot, bool fling)
        {
            TotalKills.Value++;
            if (headshot) TotalHeadshots.Value++;
            if (shooter != null && shooter.IsSpawned)
                shooter.HangoutCombatNoticeRpc(headshot ? "HEADSHOT KILL!" : fling ? "OBLITERATED!" : "ZOMBIE DOWN!", headshot || fling);
            byte param = (byte)((headshot ? 1 : 0) | (fling ? 2 : 0));
            ZombieEventRpc(z.slotIndex, 2, param, hitPoint, dir);
        }

        private void AnnounceArenaNoticeServer(string msg, bool special)
        {
            foreach (var p in NetworkPlayerCharacter.MechanicsActors)
                if (p != null && p.IsSpawned && (p.transform.position - arenaCenter).sqrMagnitude < (triggerRadius + 25f) * (triggerRadius + 25f))
                    p.HangoutCombatNoticeRpc(msg, special);
        }

        private void BroadcastSyncServer()
        {
            uint mask = 0;
            for (int i = 0; i < PoolCapacity; i++)
            {
                var z = _pool[i];
                if (z != null && z.IsActive)
                {
                    mask |= (1u << i);
                    _syncKinds[i] = (byte)z.Kind;
                    _syncAnims[i] = (byte)z.State;
                    _syncX[i] = z.transform.position.x;
                    _syncZ[i] = z.transform.position.z;
                    _syncYaw[i] = z.transform.eulerAngles.y;
                }
            }
            _syncSerial++;
            SyncSwarmRpc(mask, _syncKinds, _syncAnims, _syncX, _syncZ, _syncYaw);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void SyncSwarmRpc(uint activeMask, byte[] kinds, byte[] anims, float[] px, float[] pz, float[] yaws)
        {
            if (IsServer) return;
            for (int i = 0; i < PoolCapacity; i++)
            {
                var z = _pool[i];
                if (z == null) continue;
                bool wantOn = (activeMask & (1u << i)) != 0;
                if (!wantOn)
                {
                    if (z.IsActive && !z.IsDead) z.DeactivateImmediate();
                    continue;
                }
                var targetPos = new Vector3(px[i], FloorHeightAt(px[i], pz[i]), pz[i]);
                if (!z.IsActive) z.Spawn((HangoutZombie.Archetype)kinds[i], targetPos, yaws[i]);
                z.NetTargetPos = targetPos;
                z.NetTargetYaw = yaws[i];
                if (!z.IsDead) z.SetState((HangoutZombie.AnimState)anims[i]);
            }
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void ZombieEventRpc(byte slot, byte eventKind, byte param, Vector3 pos, Vector3 dir)
        {
            if (IsServer || slot >= PoolCapacity) return;
            var z = _pool[slot];
            if (z == null) return;
            switch (eventKind)
            {
                case 0: // Spawn
                    float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                    z.Spawn((HangoutZombie.Archetype)param, pos, yaw);
                    break;
                case 1: // Bullet hit
                    if (z.IsActive) z.PlayHitFeedbackLocal(pos, dir, param != 0);
                    break;
                case 2: // Kill
                    if (z.IsActive) z.TriggerDeathLocal(pos, dir, (param & 1) != 0, (param & 2) != 0);
                    break;
                case 3: // Attack swipe
                    if (z.IsActive && !z.IsDead) { z.SetState(HangoutZombie.AnimState.Attack); GunSfx.ZombieGroan(pos); }
                    break;
            }
        }

        private void TickClient(float dt)
        {
            for (int i = 0; i < PoolCapacity; i++)
            {
                var z = _pool[i];
                if (z == null || !z.IsActive) continue;
                if (z.IsDead) { if (Time.time >= z.DeadUntil) z.DeactivateImmediate(); continue; }
                Vector3 next = Vector3.Lerp(z.transform.position, z.NetTargetPos, Mathf.Clamp01(dt * 10f));
                z.Velocity = (next - z.transform.position) / Mathf.Max(.001f, dt);
                z.transform.position = next;
                z.transform.rotation = Quaternion.Euler(0f, Mathf.LerpAngle(z.transform.eulerAngles.y, z.NetTargetYaw, Mathf.Clamp01(dt * 12f)), 0f);
            }
        }
    }
}
