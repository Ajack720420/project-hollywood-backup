using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Networking
{
    // Diddy's late-game powers (DiddyPowerRules): when halftime arrives, and where this match's Blackout Shades are hidden.
    public partial class MatchStateNetwork
    {
        /// <summary>The Blackout Shades are lying somewhere on the estate, at ShadesAt, waiting for Diddy.</summary>
        public NetworkVariable<bool> ShadesOut = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<Vector3> ShadesAt = new NetworkVariable<Vector3>(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>The power Diddy didn't start with (DiddyPowerSetRules) is in a case at PowerCaseAt; None once taken or when he has all three.</summary>
        public NetworkVariable<DiddyPower> PowerCase = new NetworkVariable<DiddyPower>(DiddyPower.None, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<Vector3> PowerCaseAt = new NetworkVariable<Vector3>(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private bool _halftimeTold;
        /// <summary>The bat shelf has handed out its one bat this match.</summary>
        public NetworkVariable<bool> ShelfBatGiven = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public void NoteShelfBatGivenServer() { if (IsServer) ShelfBatGiven.Value = true; }

        /// <summary>The match is halfway through: Diddy's pink cocaine is available.</summary>
        public bool PastHalfway
        {
            get
            {
                if (!IsSpawned || Phase.Value != MatchPhase.Playing) return false;
                float length = GameConfig.Instance != null ? GameConfig.Instance.round2DurationSeconds : 480f;
                return DiddyPowerRules.PastHalfway((int)CurrentRound.Value, PhaseTimer.Value, length, ReceiptMode.Value && Raid.Value != RaidStage.None);
            }
        }

        // A random spot beside one of the signing tables (they are spread all over the estate, on clear floor).
        private void PlaceShadesServer()
        {
            _halftimeTold = false;
            ShadesOut.Value = false;
            // This map's tables (DealRules.Tables is Detroit's: on the After-Party it aimed outside the fence).
            var tables = (LandmarkMap ?? MapLandmarks.Detroit).dealTables;
            if (tables.Length == 0) return;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                var spot = tables[Random.Range(0, tables.Length)];
                Vector3 wanted = spot.position + Quaternion.Euler(0f, spot.yaw + Random.Range(-70f, 70f), 0f) * Vector3.right * Random.Range(2.5f, 5f);
                if (!NavMesh.SamplePosition(wanted, out var hit, 2f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - spot.position.y) > 1f) continue;
                ShadesAt.Value = hit.position;
                ShadesOut.Value = true;
                SessionController.Instance?.WriteTelemetry($"SHADES_PLACED at={hit.position}");
                return;
            }
        }

        // Diddy's starting powers for this match, and the case with the one he's missing beside another signing table.
        private void DealDiddyPowersServer(DiddyKit kit)
        {
            PowerCase.Value = DiddyPower.None;
            var set = MatchVarietyRules.ArsenalUnlocked(kit) ? DiddyPower.All : DiddyPowerSetRules.Draw(_varietyRng ??= new System.Random());
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
                if (c != null && c.IsSpawned && c.Role.Value == PlayerRole.Hunter) c.GrantStartingPowersServer(set);
            var missing = DiddyPowerSetRules.FirstMissing(set);
            if (missing != DiddyPower.None) PlacePowerCaseServer(missing);
            SessionController.Instance?.WriteTelemetry($"DIDDY_POWERS start={set} case={PowerCase.Value} at={PowerCaseAt.Value}");
        }

        private void PlacePowerCaseServer(DiddyPower power)
        {
            var tables = (LandmarkMap ?? MapLandmarks.Detroit).dealTables;
            Vector3 fallback = Vector3.zero; bool haveFallback = false;
            for (int attempt = 0; attempt < 16 && tables.Length > 0; attempt++)
            {
                var spot = tables[Random.Range(0, tables.Length)];
                Vector3 wanted = spot.position + Quaternion.Euler(0f, spot.yaw + Random.Range(-70f, 70f), 0f) * Vector3.left * Random.Range(2.5f, 5f);
                if (!NavMesh.SamplePosition(wanted, out var hit, 2f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - spot.position.y) > 1f) continue;
                if (!haveFallback) { fallback = hit.position; haveFallback = true; }
                if (ShadesOut.Value && HorizontalDistance(hit.position, ShadesAt.Value) < DiddyPowerSetRules.CaseApartFromShades) continue;
                fallback = hit.position; break;
            }
            // No signing tables on this map: hand it over rather than leave him a power short.
            if (!haveFallback)
            {
                foreach (var c in NetworkPlayerCharacter.MechanicsActors)
                    if (c != null && c.IsSpawned && c.Role.Value == PlayerRole.Hunter) c.UnlockPowerServer(power);
                return;
            }
            PowerCaseAt.Value = fallback;
            PowerCase.Value = power;
        }

        private void ClearPowersServer()
        {
            if (!IsServer) return;
            ShadesOut.Value = false;
            PowerCase.Value = DiddyPower.None;
            _halftimeTold = false;
        }

        private void TickPowersServer()
        {
            if (Phase.Value != MatchPhase.Playing) return;
            if (!_halftimeTold && PastHalfway)
            {
                _halftimeTold = true;
                TellDiddy("HALFTIME — YOUR PINK COCAINE IS READY (H / HOLD Y·TRIANGLE)");
            }
            if (PowerCase.Value != DiddyPower.None)
                foreach (var c in NetworkPlayerCharacter.MechanicsActors)
                {
                    if (c == null || !c.IsSpawned || c.Role.Value != PlayerRole.Hunter || !c.IsAlive.Value) continue;
                    Vector3 d = c.transform.position - PowerCaseAt.Value;
                    if (Mathf.Abs(d.y) > 1.6f || new Vector2(d.x, d.z).magnitude > DiddyPowerSetRules.CasePickupRange) continue;
                    var power = PowerCase.Value;
                    PowerCase.Value = DiddyPower.None;
                    c.UnlockPowerServer(power);
                    SessionController.Instance?.WriteTelemetry($"POWER_CASE_FOUND power={power} by={c.PlayerNameNet.Value}");
                    break;
                }
            if (!ShadesOut.Value) return;
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
            {
                if (c == null || !c.IsSpawned || c.Role.Value != PlayerRole.Hunter || !c.IsAlive.Value || c.HasShades.Value) continue;
                Vector3 d = c.transform.position - ShadesAt.Value;
                if (Mathf.Abs(d.y) > 1.6f || new Vector2(d.x, d.z).magnitude > DiddyPowerRules.ShadesPickupRange) continue;
                ShadesOut.Value = false;
                c.GrantShadesServer();
                SessionController.Instance?.WriteTelemetry($"SHADES_FOUND by={c.PlayerNameNet.Value}");
                break;
            }
        }

        public void OnPinkServer(NetworkPlayerCharacter diddy)
        {
            SessionController.Instance?.WriteTelemetry("PINK_TAKEN");
            Announce(AnnouncementKind.Info, $"DIDDY HIT THE PINK COCAINE. {DiddyPowerRules.PinkSeconds:0} SECONDS OF RUN.");
        }
    }
}
