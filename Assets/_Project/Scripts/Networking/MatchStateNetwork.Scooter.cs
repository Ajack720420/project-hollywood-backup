using System;
using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Networking
{
    [Serializable]
    public struct ScooterState : INetworkSerializable, IEquatable<ScooterState>
    {
        public bool active;
        public bool ridden;
        public ulong riderId;
        public Vector3 position;
        public float yaw;
        public float battery;
        public FixedString64Bytes spawnLabel;

        public bool IsRidden => active && ridden;
        public bool IsParked => active && !ridden;
        public bool HasCharge => ElectricScooterRules.HasCharge(battery);

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref active);
            serializer.SerializeValue(ref ridden);
            serializer.SerializeValue(ref riderId);
            serializer.SerializeValue(ref position);
            serializer.SerializeValue(ref yaw);
            serializer.SerializeValue(ref battery);
            serializer.SerializeValue(ref spawnLabel);
        }

        public bool Equals(ScooterState other) =>
            active == other.active &&
            ridden == other.ridden &&
            riderId == other.riderId &&
            position == other.position &&
            Mathf.Approximately(yaw, other.yaw) &&
            Mathf.Approximately(battery, other.battery) &&
            spawnLabel.Equals(other.spawnLabel);
    }

    /// <summary>
    /// Host-authoritative state and indoor landmark spawning for the match's rideable Electric Scooter.
    /// Always spawns indoors inside each level's high-risk landmark (Detroit Mansion, LA Chateau,
    /// NYC Subway, Cristal Lake Lodge, After-Party House/HexLeaf) so grabbing it is a real risk/reward play.
    /// </summary>
    public partial class MatchStateNetwork
    {
        public NetworkVariable<ScooterState> ElectricScooter = new NetworkVariable<ScooterState>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private float _scooterBatteryServer;
        private Vector3 _scooterLastRiderPos;
        private Vector3 _scooterLastDryPos;
        private float _scooterLastDryYaw;
        private bool _scooterLowWarned;
        private float _scooterNextBellAt;
        private float _scooterNextWaterNoticeAt;

        public bool IsScooterActive => IsSpawned && ElectricScooter.Value.active;
        public float ScooterBatteryPercent => IsSpawned ? ElectricScooter.Value.battery : 0f;

        public bool IsScooterRider(NetworkPlayerCharacter player)
        {
            if (player == null || !IsSpawned) return false;
            var s = ElectricScooter.Value;
            return s.IsRidden && s.riderId == player.SessionClientId;
        }

        public NetworkPlayerCharacter CurrentScooterRider()
        {
            if (!IsSpawned) return null;
            var s = ElectricScooter.Value;
            if (!s.IsRidden) return null;
            var actors = NetworkPlayerCharacter.MechanicsActors;
            for (int i = 0; i < actors.Count; i++)
            {
                var c = actors[i];
                if (c != null && c.IsSpawned && c.SessionClientId == s.riderId) return c;
            }
            return null;
        }

        /// <summary>Server: spawn the match's electric scooter inside a high-risk indoor landmark for this level.</summary>
        public void PlaceElectricScooterServer()
        {
            if (!IsServer) return;
            string scene = gameObject.scene.name;
            if (string.IsNullOrEmpty(scene)) scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            BotNavigationWorld.EnsureReady();

            if (!TryPickScooterSpawnSpot(scene, out Vector3 spot, out float yaw, out string label))
            {
                ClearElectricScooterServer();
                return;
            }

            Vector3 grounded = GroundBelowScooter(spot);
            _scooterBatteryServer = ElectricScooterRules.BatteryMax;
            _scooterLastDryPos = grounded;
            _scooterLastDryYaw = yaw;
            _scooterLowWarned = false;

            ElectricScooter.Value = new ScooterState
            {
                active = true,
                ridden = false,
                riderId = 0,
                position = grounded,
                yaw = yaw,
                battery = _scooterBatteryServer,
                spawnLabel = new FixedString64Bytes(label ?? "INDOORS"),
            };
            SessionController.Instance?.WriteTelemetry($"SCOOTER_PLACED scene={scene} label={label} at={grounded}");
        }

        public void ClearElectricScooterServer()
        {
            if (!IsServer) return;
            _scooterBatteryServer = 0f;
            _scooterLowWarned = false;
            if (ElectricScooter.Value.active || ElectricScooter.Value.ridden || ElectricScooter.Value.riderId != 0)
            {
                ElectricScooter.Value = default;
            }
        }

        /// <summary>Server: mount a survivor onto the parked scooter if it still has battery charge.</summary>
        public bool TryMountScooterServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || player == null || !player.CanActServer) return false;
            if (player.Role.Value != PlayerRole.Survivor || player.IsHidden.Value || player.IsSwimming ||
                player.IsDowned || player.IsDealt || player.IsRidingVehicle || player.IsRidingTrain ||
                player.IsVaulting || player.IsOilSliding.Value || player.MechanicsMovementLocked)
            {
                return false;
            }

            var s = ElectricScooter.Value;
            if (!s.IsParked) return false;

            if (!ElectricScooterRules.HasCharge(_scooterBatteryServer))
            {
                player.ItemNoticeRpc("SCOOTER BATTERY DEAD (0%)");
                return false;
            }

            if (Vector3.Distance(player.transform.position, s.position) > ElectricScooterRules.MountReach + 0.6f)
            {
                return false;
            }
            if (SwimWater.Any && SwimWater.OverAnyFootprint(player.transform.position, 0.36f, out _))
            {
                player.ItemNoticeRpc("NO SCOOTERS IN THE POOL!");
                return false;
            }

            // Release any crouching/held mechanics before mounting cleanly.
            player.OnMountScooterServer();
            _scooterLastRiderPos = player.transform.position;
            _scooterLastDryPos = GroundBelowScooter(player.transform.position);
            _scooterLastDryYaw = player.transform.eulerAngles.y;
            _scooterLowWarned = _scooterBatteryServer <= ElectricScooterRules.LowBatteryThreshold;

            s.ridden = true;
            s.riderId = player.SessionClientId;
            s.position = _scooterLastDryPos;
            s.yaw = _scooterLastDryYaw;
            s.battery = _scooterBatteryServer;
            ElectricScooter.Value = s;

            int pct = ElectricScooterRules.BatteryPercentInt(_scooterBatteryServer);
            player.ItemNoticeRpc(new FixedString128Bytes($"ZAP SCOOTER · {pct}% BATTERY · [F] HOP OFF"));
            RingScooterBellClientRpc(player.transform.position);
            SessionController.Instance?.WriteTelemetry($"SCOOTER_MOUNTED by={player.PlayerNameNet.Value} battery={pct}");
            return true;
        }

        /// <summary>Server: park the scooter cleanly at the rider's current (or last dry) spot, preserving remaining battery.</summary>
        public bool DismountScooterServer(NetworkPlayerCharacter player, string notice = null, bool useLastDryPos = false)
        {
            if (!IsServer || player == null) return false;
            var s = ElectricScooter.Value;
            if (!s.IsRidden || s.riderId != player.SessionClientId) return false;

            Vector3 parkPos = useLastDryPos ? _scooterLastDryPos : GroundBelowScooter(player.transform.position);
            float parkYaw = useLastDryPos ? _scooterLastDryYaw : player.transform.eulerAngles.y;

            s.ridden = false;
            s.riderId = 0;
            s.position = parkPos;
            s.yaw = parkYaw;
            s.battery = Mathf.Clamp(_scooterBatteryServer, 0f, ElectricScooterRules.BatteryMax);
            ElectricScooter.Value = s;

            player.OnDismountScooterServer();
            if (!string.IsNullOrEmpty(notice))
            {
                player.ItemNoticeRpc(new FixedString128Bytes(notice));
            }
            SessionController.Instance?.WriteTelemetry($"SCOOTER_DISMOUNTED by={player.PlayerNameNet.Value} battery={ElectricScooterRules.BatteryPercentInt(s.battery)} at={parkPos}");
            return true;
        }

        public void NotifyScooterWaterBlockedServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || player == null || !IsScooterRider(player) || Time.time < _scooterNextWaterNoticeAt) return;
            _scooterNextWaterNoticeAt = Time.time + 2.2f;
            player.ItemNoticeRpc("NO SCOOTERS IN THE POOL!");
        }

        public void RequestScooterBellServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || !IsScooterRider(player) || Time.time < _scooterNextBellAt) return;
            _scooterNextBellAt = Time.time + ElectricScooterRules.BellCooldownSeconds;
            RingScooterBellClientRpc(player.transform.position);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void RingScooterBellClientRpc(Vector3 position)
        {
            ElectricScooterPresenter.PlayBellSfx(position);
        }

        private void TickElectricScooterServer(float dt)
        {
            var s = ElectricScooter.Value;
            if (!s.active) return;

            bool hangout = HangoutMode.Value;
            if (!s.ridden)
            {
                if (hangout && _scooterBatteryServer < ElectricScooterRules.BatteryMax)
                {
                    _scooterBatteryServer = ElectricScooterRules.ParkBattery(_scooterBatteryServer, dt, true);
                    if (Mathf.Abs(_scooterBatteryServer - s.battery) >= 1f || _scooterBatteryServer >= ElectricScooterRules.BatteryMax)
                    {
                        s.battery = _scooterBatteryServer;
                        ElectricScooter.Value = s;
                    }
                }
                return;
            }

            var rider = CurrentScooterRider();
            if (rider == null || !rider.IsSpawned || !rider.IsAlive.Value || rider.Role.Value != PlayerRole.Survivor ||
                rider.IsHidden.Value || rider.IsStunned.Value || rider.IsDowned || rider.IsDealt ||
                rider.IsOilSliding.Value || rider.IsKnockedDown || rider.IsRidingVehicle || rider.IsRidingTrain ||
                rider.HasEscaped.Value)
            {
                s.ridden = false;
                s.riderId = 0;
                s.position = rider != null && !rider.IsSwimming ? GroundBelowScooter(rider.transform.position) : _scooterLastDryPos;
                s.yaw = rider != null ? rider.transform.eulerAngles.y : _scooterLastDryYaw;
                s.battery = Mathf.Clamp(_scooterBatteryServer, 0f, ElectricScooterRules.BatteryMax);
                ElectricScooter.Value = s;
                if (rider != null && rider.IsSpawned) rider.OnDismountScooterServer();
                return;
            }

            // Riding into deep water automatically dismounts and parks the scooter cleanly on the dry bank.
            if (rider.IsSwimming)
            {
                DismountScooterServer(rider, "SCOOTER CAN'T RIDE IN WATER", useLastDryPos: true);
                return;
            }

            Vector3 currentPos = rider.transform.position;
            Vector3 planarDelta = currentPos - _scooterLastRiderPos;
            planarDelta.y = 0f;
            float speed = dt > 1e-4f ? planarDelta.magnitude / dt : 0f;
            _scooterLastRiderPos = currentPos;

            // Keep last grounded dry position (never over water!) so any fallback dismount leaves the scooter reachable on land.
            if (!SwimWater.Any || !SwimWater.BlocksScooter(currentPos, rider.transform.forward, out _))
            {
                _scooterLastDryPos = GroundBelowScooter(currentPos);
                _scooterLastDryYaw = rider.transform.eulerAngles.y;
            }

            bool moving = speed > 0.6f;
            _scooterBatteryServer = ElectricScooterRules.DrainBattery(_scooterBatteryServer, moving, dt, hangout);

            if (!_scooterLowWarned && _scooterBatteryServer > 0f && _scooterBatteryServer <= ElectricScooterRules.LowBatteryThreshold)
            {
                _scooterLowWarned = true;
                rider.ItemNoticeRpc("SCOOTER BATTERY LOW!");
            }

            if (_scooterBatteryServer <= 0.01f)
            {
                _scooterBatteryServer = 0f;
                DismountScooterServer(rider, "SCOOTER BATTERY DEAD (0%)");
                return;
            }

            // Publish battery updates cleanly whenever the displayed percentage changes by >= 1%.
            if (Mathf.Abs(_scooterBatteryServer - s.battery) >= 0.85f)
            {
                s.battery = _scooterBatteryServer;
                ElectricScooter.Value = s;
            }
        }

        private bool TryPickScooterSpawnSpot(string scene, out Vector3 chosenPos, out float chosenYaw, out string chosenLabel)
        {
            chosenPos = Vector3.zero;
            chosenYaw = 0f;
            chosenLabel = "INDOORS";

            // 1. Curated per-level high-risk indoor landmarks (shuffled so matches stay fresh within the landmark).
            var curated = ElectricScooterRules.SpawnSpots(scene);
            if (curated != null && curated.Length > 0)
            {
                var indices = new List<int>(curated.Length);
                for (int i = 0; i < curated.Length; i++) indices.Add(i);
                for (int i = indices.Count - 1; i > 0; i--)
                {
                    int j = UnityEngine.Random.Range(0, i + 1);
                    (indices[i], indices[j]) = (indices[j], indices[i]);
                }

                for (int k = 0; k < indices.Count; k++)
                {
                    var spot = curated[indices[k]];
                    if (TryValidateIndoorFloor(spot.position, out Vector3 floor))
                    {
                        chosenPos = floor;
                        chosenYaw = spot.yaw;
                        chosenLabel = spot.label;
                        return true;
                    }
                }
            }

            // 2. Fallback for any map with modular houses: always spawn inside one of the houses!
            var houses = HouseLayout.All;
            if (houses != null && houses.Count > 0)
            {
                int start = UnityEngine.Random.Range(0, houses.Count);
                for (int i = 0; i < houses.Count; i++)
                {
                    var h = houses[(start + i) % houses.Count];
                    Vector3 interior = new Vector3(h.walls.center.x, h.walls.min.y + 0.35f, h.walls.center.z);
                    if (TryValidateIndoorFloor(interior, out Vector3 floor))
                    {
                        chosenPos = floor;
                        chosenYaw = UnityEngine.Random.Range(0f, 360f);
                        chosenLabel = h.name.ToUpperInvariant();
                        return true;
                    }
                }
            }

            // 3. Fallback to any valid stash landmark on this map.
            var map = MapLandmarks.For(scene);
            if (map != null && map.stashes != null && map.stashes.Length > 0)
            {
                int start = UnityEngine.Random.Range(0, map.stashes.Length);
                for (int i = 0; i < map.stashes.Length; i++)
                {
                    var st = map.stashes[(start + i) % map.stashes.Length];
                    if (TryValidateIndoorFloor(st.position, out Vector3 floor))
                    {
                        chosenPos = floor;
                        chosenYaw = UnityEngine.Random.Range(0f, 360f);
                        chosenLabel = st.label.ToUpperInvariant();
                        return true;
                    }
                }
            }

            // 4. Last-resort fallback (e.g., minimal test scene like NetworkTest without NavMesh):
            // place near the first survivor spawn point or origin so the scooter still spawns reliably.
            Vector3 fallback = survivorSpawnPoints != null && survivorSpawnPoints.Length > 0 && survivorSpawnPoints[0] != null
                ? survivorSpawnPoints[0].position + Vector3.right * 2.2f
                : new Vector3(2.2f, 0f, 2.2f);
            chosenPos = GroundBelowScooter(fallback);
            chosenYaw = 0f;
            chosenLabel = "INDOORS";
            return true;
        }

        private static bool TryValidateIndoorFloor(Vector3 wanted, out Vector3 grounded)
        {
            if (NavMesh.SamplePosition(wanted, out var hit, 3.2f, NavMesh.AllAreas) &&
                Mathf.Abs(hit.position.y - wanted.y) <= 1.4f)
            {
                Vector3 candidate = GroundBelowScooter(hit.position);
                if (GameplayPhysics.CanOccupy(candidate + Vector3.up * 0.08f, 1.35f, 0.34f, null))
                {
                    grounded = candidate;
                    return true;
                }
                // Try small nearby offsets around the NavMesh point in case a table edge sits right on it.
                for (int i = 0; i < 6; i++)
                {
                    float a = i * 60f * Mathf.Deg2Rad;
                    Vector3 nudge = hit.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.85f;
                    if (!NavMesh.SamplePosition(nudge, out var alt, 0.8f, NavMesh.AllAreas) || Mathf.Abs(alt.position.y - hit.position.y) > 0.6f) continue;
                    Vector3 altFloor = GroundBelowScooter(alt.position);
                    if (GameplayPhysics.CanOccupy(altFloor + Vector3.up * 0.08f, 1.35f, 0.34f, null))
                    {
                        grounded = altFloor;
                        return true;
                    }
                }
                grounded = candidate;
                return true;
            }
            grounded = default;
            return false;
        }

        public static Vector3 GroundBelowScooter(Vector3 point)
        {
            Vector3 origin = point + Vector3.up * 0.75f;
            var hits = Physics.RaycastAll(origin, Vector3.down, 4.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            Vector3 bestPoint = point;
            for (int i = 0; i < hits.Length; i++)
            {
                var h = hits[i];
                if (h.collider == null || h.normal.y < 0.55f) continue;
                if (h.collider.TryGetComponent<SwimWater>(out _)) continue;
                if (h.collider.GetComponentInParent<NetworkPlayerCharacter>() != null) continue;
                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    bestPoint = h.point;
                }
            }
            return bestPoint;
        }
    }
}
