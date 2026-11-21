using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// The hangout's OPEN WORLD (HANGOUT_OPEN_WORLD_PLAN_2026-11-16.md): trips between the HangoutWorld scene and the four
    /// maps, the arrival spawns after one, fast travel, and keeping people inside the world. A trip is the whole party:
    /// anyone in a gate's trigger starts a five-second countdown; when it ends with somebody still there, the host loads
    /// the destination with LoadSceneMode.Single (players survive it, their cars and this object do not), and the next
    /// scene's MatchStateNetwork picks the trip up from HangoutSession.Trip and stands everyone at the arrival point.
    /// </summary>
    public partial class MatchStateNetwork
    {
        /// <summary>The room was hosted as the open world (HangoutSession.World), so trips run and maps open their exit gate.</summary>
        public NetworkVariable<bool> WorldSession = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        /// <summary>The trip under way: a countdown at a gate, or leaving.</summary>
        public NetworkVariable<WorldTripState> WorldTrip = new NetworkVariable<WorldTripState>(WorldTripState.Idle,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        /// <summary>The speed trap's board on the Loop (SpeedTrapRules): the session's record and the last car clocked.</summary>
        public NetworkVariable<SpeedTrapState> SpeedTrap = new NetworkVariable<SpeedTrapState>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        /// <summary>Any peer: an open-world hangout is live in this scene.</summary>
        public static bool OpenWorldLive => HangoutLive && Instance.WorldSession.Value;
        /// <summary>This MatchStateNetwork belongs to the open world's own scene.</summary>
        public bool InOpenWorldScene => gameObject.scene.name == W.Scene;
        public static bool InOpenWorld => Instance != null && Instance.IsSpawned && Instance.InOpenWorldScene;

        private WorldExitGate _exitGate;
        private float _tripEndsAt, _tripEmptySince = -1f, _tripRetryAt, _nextWorldCheckAt;
        private int _tripLastSecond = -1;
        private readonly List<NetworkPlayerCharacter> _worldPeople = new List<NetworkPlayerCharacter>(8);
        private readonly Dictionary<HangoutVehicle, Vector3> _trapLast = new Dictionary<HangoutVehicle, Vector3>();
        private readonly Dictionary<HangoutVehicle, float> _trapAgainAt = new Dictionary<HangoutVehicle, float>();

        // Every peer, from OnNetworkSpawn (after the host has set HangoutMode).
        private void OnWorldSpawn()
        {
            if (IsServer)
            {
                WorldSession.Value = HangoutMode.Value && HangoutSession.World;
                WorldTrip.Value = WorldTripState.Idle;
                _tripRetryAt = Time.time + WorldTripRules.RetrySeconds;
                // Back from a map: the board shows the session's record again.
                SpeedTrap.Value = WorldSession.Value ? HangoutSession.SpeedRecord : default;
            }
            WorldSession.OnValueChanged += OnWorldSessionChanged;
            HangoutMode.OnValueChanged += OnHangoutModeChangedForWorld;
            SyncExitGate();
        }

        private void OnWorldDespawn()
        {
            WorldSession.OnValueChanged -= OnWorldSessionChanged;
            HangoutMode.OnValueChanged -= OnHangoutModeChangedForWorld;
            if (_exitGate != null) Destroy(_exitGate.gameObject);
            _exitGate = null;
        }

        private void OnWorldSessionChanged(bool previous, bool next) => SyncExitGate();
        private void OnHangoutModeChangedForWorld(bool previous, bool next) => SyncExitGate();

        // A map reached from the open world opens its exit gate; anything else keeps every gate locked.
        private void SyncExitGate()
        {
            string scene = gameObject.scene.name;
            bool want = WorldSession.Value && HangoutMode.Value && scene != W.Scene && W.HasExit(scene);
            if (want && _exitGate == null) _exitGate = WorldExitGate.Create(scene);
            else if (!want && _exitGate != null) { Destroy(_exitGate.gameObject); _exitGate = null; }
        }

        // ---------------------------------------------------------------- host: each frame of a live open-world hangout
        private void TickWorldServer()
        {
            if (!WorldSession.Value) return;
            TickTripServer();
            if (InOpenWorldScene) TickSpeedTrapServer();
            if (Time.time >= _nextWorldCheckAt) { _nextWorldCheckAt = Time.time + .25f; KeepPeopleInsideServer(); }
        }

        // ---------------------------------------------------------------- host: the speed trap on the Loop
        // Every driven car is watched frame to frame; going over the line (either way) clocks it: the board, a line to
        // everyone, and the camera's flash. One car is clocked once in a few seconds.
        private void TickSpeedTrapServer()
        {
            if (_trapLast.Count > HangoutVehicle.All.Count + 8) { _trapLast.Clear(); _trapAgainAt.Clear(); }
            foreach (var car in HangoutVehicle.All)
            {
                if (car == null || !car.IsSpawned) continue;
                var now = car.transform.position;
                bool seen = _trapLast.TryGetValue(car, out var before);
                _trapLast[car] = now;
                if (!seen || !car.HasDriver || !SpeedTrapRules.Crossed(before, now)) continue;
                if (_trapAgainAt.TryGetValue(car, out float again) && Time.time < again) continue;
                int kmh = SpeedTrapRules.Kmh(car.SpeedMetresPerSecond);
                if (!SpeedTrapRules.Counts(kmh)) continue;
                _trapAgainAt[car] = Time.time + SpeedTrapRules.CooldownSeconds;
                ClockSpeedServer(car.DriverName, kmh);
            }
        }

        /// <summary>Server: a car went through the speed trap at this speed.</summary>
        public void ClockSpeedServer(string driver, int kmh)
        {
            if (!IsServer) return;
            var board = SpeedTrap.Value;
            var next = SpeedTrapRules.Clock(board, driver, kmh, out bool record);
            SpeedTrap.Value = next;
            HangoutSession.SpeedRecord = next;
            Announce(AnnouncementKind.Info, SpeedTrapRules.Clocked(driver, kmh, record, board));
            SpeedTrapFlashRpc(record);
            SessionController.Instance?.WriteTelemetry($"SPEED_TRAP kmh={kmh} record={record}");
        }

        /// <summary>Every peer: the trap's camera flashes (twice for a new record).</summary>
        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void SpeedTrapFlashRpc(bool record) => SpeedTrapBoard.FlashActive(record);

        // The people a trip goes by: humans in the session, on foot or in a car (a rider is where their car is).
        private void CollectWorldPeople()
        {
            _worldPeople.Clear();
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
                if (c != null && c.IsSpawned && !c.IsBot.Value && !c.IsRecoveryProxy.Value) _worldPeople.Add(c);
        }

        private static Vector3 WhereIs(NetworkPlayerCharacter c)
        {
            var car = c.RidingVehicle;
            return car != null ? car.transform.position + Vector3.up * .6f : c.transform.position + Vector3.up * .5f;
        }

        // Which gate somebody is standing in: (road, toWorld), or road -1.
        private int GateAt(Vector3 p, out bool toWorld)
        {
            toWorld = false;
            if (InOpenWorldScene)
            {
                foreach (var r in W.Roads) if (WorldTripRules.InBox(p, r.GateCentre, r.EndHeading, r.GateHalfSize)) return r.index;
                return -1;
            }
            if (_exitGate != null && _exitGate.Contains(p)) { toWorld = true; return _exitGate.road; }
            return -1;
        }

        private bool AnyoneAtGate(int road, bool toWorld, out NetworkPlayerCharacter who)
        {
            who = null;
            foreach (var c in _worldPeople)
            {
                if (!c.IsAlive.Value) continue;
                int at = GateAt(WhereIs(c), out bool back);
                if (at == road && back == toWorld) { who = c; return true; }
            }
            return false;
        }

        private void TickTripServer()
        {
            CollectWorldPeople();
            var trip = WorldTrip.Value;
            if (trip.stage == TripStage.None)
            {
                if (!WorldTripRules.CanStart(trip.stage, Time.time, _tripRetryAt)) return;
                foreach (var c in _worldPeople)
                {
                    if (!c.IsAlive.Value) continue;
                    int road = GateAt(WhereIs(c), out bool toWorld);
                    if (road < 0) continue;
                    BeginTripCountdownServer(road, toWorld, c);
                    return;
                }
                return;
            }
            if (trip.stage != TripStage.Countdown) return;
            float left = _tripEndsAt - Time.time;
            bool someone = AnyoneAtGate(trip.road, trip.toWorld, out _);
            if (someone) _tripEmptySince = -1f; else if (_tripEmptySince < 0f) _tripEmptySince = Time.time;
            float empty = _tripEmptySince < 0f ? 0f : Time.time - _tripEmptySince;
            switch (WorldTripRules.Decide(left, someone, empty))
            {
                case WorldTripRules.Decision.Go: LeaveOnTripServer(trip.road, trip.toWorld); return;
                case WorldTripRules.Decision.Cancel: CancelTripServer(); return;
            }
            int whole = Mathf.CeilToInt(Mathf.Max(0f, left));
            if (whole != trip.secondsLeft) { trip.secondsLeft = (byte)whole; WorldTrip.Value = trip; }
            if (whole != _tripLastSecond && whole > 0) { _tripLastSecond = whole; PlayCountdownBeepClientRpc(); }
        }

        private void BeginTripCountdownServer(int road, bool toWorld, NetworkPlayerCharacter starter)
        {
            _tripEndsAt = Time.time + WorldTripRules.CountdownSeconds;
            _tripEmptySince = -1f; _tripLastSecond = -1;
            WorldTrip.Value = new WorldTripState
            {
                stage = TripStage.Countdown, road = (byte)road, toWorld = toWorld, secondsLeft = (byte)Mathf.CeilToInt(WorldTripRules.CountdownSeconds),
                starter = new FixedString32Bytes(WorldTripRules.ShortName(starter != null ? starter.PlayerNameNet.Value.ToString() : null)),
            };
            SessionController.Instance?.WriteTelemetry($"WORLD_TRIP_COUNTDOWN road={road} toWorld={toWorld}");
        }

        /// <summary>Server: call the trip off (everyone backed out, or the host from the pause menu).</summary>
        public void CancelTripServer()
        {
            if (!IsServer || WorldTrip.Value.stage != TripStage.Countdown) return;
            WorldTrip.Value = WorldTripState.Idle;
            _tripRetryAt = Time.time + WorldTripRules.RetrySeconds;
            Announce(AnnouncementKind.Info, WorldTripRules.Cancelled);
        }

        // The party leaves: what carries over is saved, the cars and the party games end, everyone's loading screen comes up
        // and the host loads the destination for all.
        private void LeaveOnTripServer(int road, bool toWorld)
        {
            string scene = WorldTripRules.SceneFor(road, toWorld);
            var manager = NetworkManager.Singleton;
            if (string.IsNullOrEmpty(scene) || manager == null || manager.SceneManager == null) { CancelTripServer(); return; }
            var models = new List<int>();
            foreach (var car in HangoutVehicle.All) if (car != null && car.IsSpawned && car.HasDriver) models.Add(car.ModelIndex);
            HangoutSession.Trip = new PendingTrip
            {
                active = true, road = road, toWorld = toWorld, voiceChannel = VoiceChannelId.Value.ToString(),
                carModels = models.ToArray(), leftAt = Time.realtimeSinceStartup,
            };
            var state = WorldTrip.Value; state.stage = TripStage.Leaving; state.secondsLeft = 0; WorldTrip.Value = state;
            HangoutVehicles.DespawnAllServer();   // riders are put on their feet first
            ResetTagServer();
            ResetHangoutTvServer();
            ResetHangoutNpcsServer();
            TripLoadingRpc((byte)road, toWorld);
            SessionController.Instance?.WriteTelemetry($"WORLD_TRIP_LEAVE from={gameObject.scene.name} to={scene} players={Players.Count} cars={models.Count}");
            var status = manager.SceneManager.LoadScene(scene, LoadSceneMode.Single);
            if (status != SceneEventProgressStatus.Started)
            {
                Debug.LogWarning($"[OpenWorld] Trip to {scene} did not start: {status}");
                SessionController.Instance?.WriteTelemetry($"WORLD_TRIP_FAILED to={scene} status={status}");
                HangoutSession.Trip = default;
                WorldTrip.Value = WorldTripState.Idle;
                _tripRetryAt = Time.time + WorldTripRules.RetrySeconds;
                TripFailedRpc();
                SpawnHangoutVehiclesServer();
                Announce(AnnouncementKind.Info, "COULDN'T MAKE THE TRIP · TRY AGAIN");
            }
        }

        /// <summary>Every peer: the party is leaving for another scene; the loading screen waits for it.</summary>
        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void TripLoadingRpc(byte road, bool toWorld) =>
            LoadingScreen.ShowForTrip(WorldTripRules.SceneFor(road, toWorld), WorldTripRules.Headline(road, toWorld));

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void TripFailedRpc() => LoadingScreen.CancelTrip();

        // ---------------------------------------------------------------- host: arriving
        /// <summary>True on the host between a trip's departure and the party standing in the next scene.</summary>
        public static bool TripInProgress => HangoutSession.Trip.active;

        /// <summary>Server, from BeginHangoutServer: the party just arrived from a trip. Stand them at the arrival point. False when there was no trip.</summary>
        private bool ArriveFromTripServer(out Vector3 carAnchor, out int extraCars)
        {
            carAnchor = default; extraCars = 0;
            var trip = HangoutSession.Trip;
            if (!trip.active) return false;
            Vector3 centre; float yaw;
            if (trip.toWorld && InOpenWorldScene)
            {
                var road = W.Roads[Mathf.Clamp(trip.road, 0, W.Roads.Length - 1)];
                centre = Ground(road.Arrival); yaw = road.LotYaw;
            }
            else if (!trip.toWorld && _exitGate != null) { centre = _exitGate.ArrivalPoint; yaw = _exitGate.ArrivalYaw; }
            else
            {
                // A map without its exit gate (or the wrong scene): the scene's own spawns, as a normal hangout.
                HangoutSession.Trip = default;
                return false;
            }
            int slot = 0;
            foreach (var character in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
            {
                if (!character.IsSpawned || character.IsRecoveryProxy.Value) continue;
                character.RidingVehicle?.ExitServer(character, true);
                Vector3 spot = FreeSpotNear(centre, yaw, ref slot);
                character.ResetForMatchServer(PlayerRole.Survivor, spot, yaw);
                SyncPlayerStatsServer(character);
            }
            carAnchor = centre;
            extraCars = trip.carModels != null ? trip.carModels.Length : 0;
            float took = Time.realtimeSinceStartup - trip.leftAt;
            SessionController.Instance?.WriteTelemetry($"WORLD_TRIP_ARRIVED scene={gameObject.scene.name} seconds={took:0.0} players={Players.Count}");
            Announce(AnnouncementKind.Info, WorldTripRules.Arrived(trip.road, trip.toWorld));
            _tripRetryAt = Time.time + WorldTripRules.RetrySeconds + 2f;
            return true;
        }

        private static Vector3 Ground(Vector3 p)
        {
            if (Physics.Raycast(new Vector3(p.x, p.y + 40f, p.z), Vector3.down, out var hit, 90f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return hit.point + Vector3.up * .05f;
            return p + Vector3.up * .05f;
        }

        // The next arrival spot with standing room (rings round the centre), grounded.
        private static Vector3 FreeSpotNear(Vector3 centre, float yaw, ref int slot)
        {
            for (int tries = 0; tries < 24; tries++, slot++)
            {
                var at = Ground(WorldTripRules.ArrivalSpot(centre, yaw, slot));
                if (Mathf.Abs(at.y - centre.y) > 2.5f) continue;
                if (GameplayPhysics.CanOccupy(at + Vector3.up * .05f, 1.8f, .4f, null)) { slot++; return at; }
            }
            return centre + Vector3.up * .1f;
        }

        // ---------------------------------------------------------------- host: the cars
        /// <summary>Cars for an open-world hangout: the usual set at Four Corners, one at each road's end on a PC, and after a
        /// trip the ones that had drivers (same models) waiting where the party arrived.</summary>
        private int SpawnWorldVehiclesServer(bool arrived, Vector3 arrival, int[] drivenModels)
        {
            bool phone = Application.isMobilePlatform;
            int spawned = 0;
            if (InOpenWorldScene)
            {
                var square = new List<Vector3>();
                foreach (var bay in W.SquareBays) square.Add(Ground(bay.at));
                spawned += HangoutVehicles.SpawnSetServer(square, VehicleRules.CarsFor(Players.Count, phone));
                if (arrived) spawned += HangoutVehicles.SpawnSetServer(new[] { arrival }, Mathf.Max(2, drivenModels?.Length ?? 0), drivenModels);
                if (!phone)
                    foreach (var r in W.Roads)
                        if (!arrived || Vector3.Distance(r.Arrival, arrival) > 50f)
                            spawned += HangoutVehicles.SpawnSetServer(new[] { Ground(r.LotCentre) }, 1);
                return spawned;
            }
            if (arrived)
                return HangoutVehicles.SpawnSetServer(new[] { arrival }, Mathf.Max(VehicleRules.CarsFor(Players.Count, phone), drivenModels?.Length ?? 0), drivenModels);
            return -1;   // not handled: the map's usual cars
        }

        // ---------------------------------------------------------------- host: fast travel, falls and the world's edge
        /// <summary>Server: TRAVEL from the pause menu, in the open world only, and not while the party is leaving.</summary>
        public void WorldTravelServer(NetworkPlayerCharacter character, W.Place place)
        {
            if (!IsServer || !OpenWorldLive || !InOpenWorldScene || character == null || !character.IsSpawned || character.IsRecoveryProxy.Value) return;
            if (WorldTrip.Value.stage == TripStage.Leaving) return;
            character.RidingVehicle?.ExitServer(character, true);
            var at = W.PlaceSpot(place, out float yaw);
            int slot = 0;
            var spot = FreeSpotNear(Ground(at), yaw, ref slot);
            character.TeleportServer(spot, yaw);
        }

        // Somebody fallen through the world is put back on the nearest road; somebody past the world's edge is brought back
        // in (and so is their car).
        private void KeepPeopleInsideServer()
        {
            if (!InOpenWorldScene) return;
            foreach (var c in _worldPeople)
            {
                if (!c.IsAlive.Value) continue;
                var car = c.RidingVehicle;
                Vector3 p = car != null ? car.transform.position : c.transform.position;
                if (p.y < W.FallY)
                {
                    if (car != null) { car.GoHome(); continue; }
                    var back = W.Rescue(p, out float yaw);
                    c.TeleportServer(Ground(back), yaw);
                    continue;
                }
                if (!W.ClampToWorld(p, out var inside)) continue;
                if (car != null) car.PutBackServer(Ground(inside));
                else c.TeleportServer(Ground(inside), c.transform.eulerAngles.y);
            }
            foreach (var car in HangoutVehicle.All)
                if (car != null && car.IsSpawned && !car.HasDriver && W.ClampToWorld(car.transform.position, out var inside)) car.PutBackServer(Ground(inside));
        }

        /// <summary>Server: where someone who went down in the open world gets back up: on the road near where it happened.</summary>
        private bool TryWorldRespawnSpot(NetworkPlayerCharacter character, out Vector3 spot, out float yaw)
        {
            spot = default; yaw = 0f;
            if (!InOpenWorldScene || character == null) return false;
            var p = character.transform.position;
            if (W.InSquare(p.x, p.z)) return false;
            spot = Ground(W.Rescue(p, out yaw));
            return true;
        }
    }
}
