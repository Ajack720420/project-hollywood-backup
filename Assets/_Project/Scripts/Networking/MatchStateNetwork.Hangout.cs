using System.Collections.Generic;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// HANGOUT (HangoutRules): the map with friends and nothing to win. It runs as a Playing phase so everyone can move,
    /// emote, swim and fight, but nobody is cast as Diddy, no clock runs down (PhaseTimer counts the time spent hanging
    /// out instead), none of the match's systems tick, people join at any time straight in as guests, and anyone who goes
    /// down is back up at a spawn a few seconds later. The host can turn it into a real match (StartMatchFromHangoutServer).
    /// </summary>
    public partial class MatchStateNetwork
    {
        /// <summary>Set by the host when the session started as a hangout (HangoutSession.Hosting); every peer reads it.</summary>
        public NetworkVariable<bool> HangoutMode = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public bool IsHangout => IsSpawned && HangoutMode.Value;

        /// <summary>Any peer: a hangout is live right now (not just being set up).</summary>
        public static bool HangoutLive => Instance != null && Instance.IsHangout && Instance.Phase.Value == MatchPhase.Playing;

        /// <summary>Before the match, in a hangout, or when an ongoing round has a Survivor bot available for takeover.</summary>
        public bool AcceptsFreshPlayers => HangoutRules.AcceptsFreshPlayers(SessionController.AllowsFreshPlayers(Phase.Value), IsHangout) || OffersBotJoin;

        // Server: when each downed guest went down, so they get back up after HangoutRules.RespawnSeconds.
        private readonly Dictionary<NetworkPlayerCharacter, float> _hangoutDownSince = new Dictionary<NetworkPlayerCharacter, float>();
        private readonly List<NetworkPlayerCharacter> _hangoutRespawns = new List<NetworkPlayerCharacter>(4);
        private int _hangoutSpawnSlot;

        private void TickHangoutLobbyServer()
        {
            if (Players.Count >= 1) BeginHangoutServer();
        }

        /// <summary>Server: open the hangout. Everyone is a guest at a spawn; no Diddy, no receipts, no dares, no clock.</summary>
        public void BeginHangoutServer()
        {
            if (!IsServer || !HangoutMode.Value || Phase.Value == MatchPhase.Playing) return;
            ResetWorldInteractablesServer();
            HunterClientId.Value = ulong.MaxValue;
            NextDiddy.Value = ulong.MaxValue;
            _hangoutDownSince.Clear(); _hangoutSpawnSlot = 0;
            ResetTagServer();
            ResetHangoutNpcsServer();
            BeginHangoutTvServer();
            // After an open-world trip the party stands at the arrival point (MatchStateNetwork.World), else at the spawns.
            var trip = HangoutSession.Trip;
            bool arrived = ArriveFromTripServer(out Vector3 carAnchor, out _);
            if (!arrived)
                foreach (var character in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                    if (character.IsSpawned && !character.IsRecoveryProxy.Value) SpawnForHangoutServer(character);
            HangoutSession.Trip = default;
            CurrentRound.Value = RoundStage.None;
            WinReason.Value = MatchWinReason.None;
            PhaseTimer.Value = 0f;
            Phase.Value = MatchPhase.Playing;
            int cars = WorldSession.Value ? SpawnWorldVehiclesServer(arrived, carAnchor, trip.carModels) : -1;
            if (cars < 0) cars = SpawnHangoutVehiclesServer();
            PlaceElectricScooterServer();
            if (!arrived)
                Announce(AnnouncementKind.Info, WorldSession.Value && InOpenWorldScene
                    ? "OPEN WORLD · FOUR CORNERS · DRIVE A ROAD TO ITS GATE TO VISIT A MAP"
                    : cars > 0
                    ? "HANGOUT IS LIVE · GUNS AND CARS · INVITE YOUR PEOPLE FROM THE PAUSE MENU"
                    : "HANGOUT IS LIVE · GUNS ON · INVITE YOUR PEOPLE FROM THE PAUSE MENU");
            SessionController.Instance?.WriteTelemetry($"HANGOUT_BEGIN players={Players.Count} scene={gameObject.scene.name} world={WorldSession.Value} arrived={arrived} cars={cars}");
        }

        private void SpawnForHangoutServer(NetworkPlayerCharacter character)
        {
            character.RidingVehicle?.ExitServer(character, true);
            Vector3 spawn = GetSpawnPositionForRole(PlayerRole.Survivor, _hangoutSpawnSlot++, out float yaw);
            character.ResetForMatchServer(PlayerRole.Survivor, spawn, yaw);
            SyncPlayerStatsServer(character);
        }

        // Every frame of a live hangout: the clock counts up and anyone who went down gets back up.
        private void TickHangoutServer(float dt)
        {
            PhaseTimer.Value += dt;
            _hangoutRespawns.Clear();
            foreach (var character in NetworkPlayerCharacter.MechanicsActors)
            {
                if (character == null || !character.IsSpawned || character.IsRecoveryProxy.Value) continue;
                bool down = !character.IsAlive.Value || character.Role.Value != PlayerRole.Survivor;
                if (!down) { _hangoutDownSince.Remove(character); continue; }
                if (!_hangoutDownSince.TryGetValue(character, out float since)) _hangoutDownSince[character] = since = Time.time;
                if (Time.time - since >= HangoutRules.RespawnSeconds) _hangoutRespawns.Add(character);
            }
            foreach (var character in _hangoutRespawns)
            {
                _hangoutDownSince.Remove(character);
                // In the open world, back up on the road near where it happened, not a three-minute drive away.
                if (TryWorldRespawnSpot(character, out Vector3 spot, out float yaw))
                {
                    character.RidingVehicle?.ExitServer(character, true);
                    character.ResetForMatchServer(PlayerRole.Survivor, spot, yaw);
                    SyncPlayerStatsServer(character);
                }
                else SpawnForHangoutServer(character);
            }
            TickHangoutTagServer(dt);
            TickHangoutNpcsServer();
            TickElectricScooterServer(dt);
            TickWorldServer();
        }

        /// <summary>Server: BACK TO SPAWN from the pause menu, for anyone stuck or lost.</summary>
        public void RespawnInHangoutServer(NetworkPlayerCharacter character)
        {
            if (!IsServer || !HangoutLive || character == null || !character.IsSpawned || character.IsRecoveryProxy.Value) return;
            SpawnForHangoutServer(character);
        }

        /// <summary>
        /// Server (host's pause menu): turn the hangout into a real match with the same people. Everyone goes back to the
        /// lobby at a spawn, readies up as usual, and Diddy is cast from the room as in any match.
        /// </summary>
        public void StartMatchFromHangoutServer()
        {
            if (!IsServer || !HangoutMode.Value) return;
            // The open world's own scene has no match to play; a map reached from it ends the open world for this room.
            if (InOpenWorldScene) return;
            if (WorldSession.Value) { WorldSession.Value = false; HangoutSession.World = false; WorldTrip.Value = WorldTripState.Idle; }
            HangoutMode.Value = false;
            _hangoutDownSince.Clear();
            ResetTagServer();   // a real match has no game of tag
            ResetHangoutTvServer();   // or TV
            ResetHangoutNpcsServer();   // or people shot down
            HangoutVehicles.DespawnAllServer();   // a real match has no cars (riders are put on their feet first)
            ResetWorldInteractablesServer();
            int slot = 0;
            foreach (var character in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
            {
                if (!character.IsSpawned || character.IsRecoveryProxy.Value) continue;
                character.HangoutChill.Value = false;
                Vector3 spawn = GetSpawnPositionForRole(PlayerRole.Survivor, slot++, out float yaw);
                character.ResetForMatchServer(PlayerRole.Survivor, spawn, yaw);
                SyncPlayerStatsServer(character);
            }
            for (int i = 0; i < Players.Count; i++)
                if (!Players[i].isBot && Players[i].isReady) { var data = Players[i]; data.isReady = false; Players[i] = data; }
            CurrentRound.Value = RoundStage.None;
            WinReason.Value = MatchWinReason.None;
            PhaseTimer.Value = GameConfig.Instance != null ? GameConfig.Instance.aiSpawnWaitSeconds : 25f;
            Phase.Value = MatchPhase.WaitingForPlayers;
            SessionController.Instance?.WriteTelemetry($"HANGOUT_TO_MATCH players={Players.Count}");
        }

        // The cars: out on open ground around the spawn points, a different model each.
        private int SpawnHangoutVehiclesServer()
        {
            HangoutVehicles.DespawnAllServer();
            if (!HangoutVehicles.Available) return 0;
            var anchors = new List<Vector3>();
            if (survivorSpawnPoints != null) foreach (var point in survivorSpawnPoints) if (point != null) anchors.Add(point.position);
            if (anchors.Count == 0) anchors.Add(Vector3.zero);
            int spawned = HangoutVehicles.SpawnSetServer(anchors, VehicleRules.CarsFor(Players.Count, Application.isMobilePlatform));
            SessionController.Instance?.WriteTelemetry($"HANGOUT_CARS spawned={spawned}");
            return spawned;
        }

        private void AnnounceHangoutArrivalServer(NetworkPlayerCharacter character, string name)
        {
            if (!HangoutLive || character.IsBot.Value) return;
            Announce(AnnouncementKind.Info, HangoutRules.Arrived(name));
        }

        private void AnnounceHangoutDepartureServer(string name)
        {
            if (HangoutLive && !string.IsNullOrEmpty(name)) Announce(AnnouncementKind.Info, HangoutRules.Left(name));
        }
    }
}
