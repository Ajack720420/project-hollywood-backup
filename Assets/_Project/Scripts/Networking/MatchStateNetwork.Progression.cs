using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using ProjectHollywood.Player;
using ProjectHollywood.Progression;

namespace ProjectHollywood.Networking
{
    /// <summary>End-of-match results for each player's local stats and achievements (PlayerProgress).</summary>
    public partial class MatchStateNetwork
    {
        private readonly Dictionary<ulong, (MatchResultSummary summary, FixedString64Bytes id, bool withOthers)> _pendingMatchResults =
            new Dictionary<ulong, (MatchResultSummary, FixedString64Bytes, bool)>();

        // The host counts; each player only receives their own line, so nobody can claim a teammate's leaks.
        private void SendMatchResultsServer(MatchWinReason reason)
        {
            // Called just before Phase becomes Results; a second end call for the same match must not count twice.
            if (!IsServer || Phase.Value == MatchPhase.Results || !ProgressionRules.CountsForProgress(reason)) return;
            FixedString64Bytes resultId = System.Guid.NewGuid().ToString("N");
            bool withOthers = PlayedWithOthers();

            int guests = 0, signed = 0;
            foreach (var p in Players)
            {
                if (p.role != PlayerRole.Survivor) continue;
                guests++;
                if ((!p.isAlive && !IsEscaped(p.clientId)) || IsTraitorSession(p.clientId)) signed++;
            }

            foreach (var character in FindObjectsByType<NetworkPlayerCharacter>(UnityEngine.FindObjectsSortMode.None))
            {
                // Keep an offline human's result with their reserved session, until they can acknowledge it.
                if (!character.IsSpawned || character.IsBot.Value) continue;
                if (!TryGetSessionPlayer(character.SessionClientId, out var player)) continue;
                _stats.TryGetValue(player.clientId, out var counts);
                var summary = new MatchResultSummary
                {
                    // The traitor wins and loses with Diddy.
                    role = character.IsTraitor.Value ? PlayerRole.Hunter : player.role,
                    reason = reason,
                    alive = player.isAlive,
                    escaped = character.HasEscaped.Value,
                    leaks = counts?.leaks ?? 0,
                    stuns = counts?.stuns ?? 0,
                    guests = guests,
                    guestsSigned = player.role == PlayerRole.Hunter ? signed : 0,
                };
                summary.dare = DareOf(character);
                summary.dareDone = DareDone(character);
                _pendingMatchResults[player.clientId] = (summary, resultId, withOthers);
                if (!character.IsRecoveryProxy.Value)
                {
                    RecordSoloResultServer(character, summary);
                    DeliverMatchResultServer(character);
                }
            }
        }

        private void RestoreMatchResultServer(ulong previousClientId, NetworkPlayerCharacter character)
        {
            if (!IsServer || !_pendingMatchResults.TryGetValue(previousClientId, out var result)) return;
            _pendingMatchResults.Remove(previousClientId);
            _pendingMatchResults[character.SessionClientId] = result;
            DeliverMatchResultServer(character);
        }

        private void DeliverMatchResultServer(NetworkPlayerCharacter character)
        {
            if (_pendingMatchResults.TryGetValue(character.SessionClientId, out var result))
                MatchResultRpc(result.summary, result.id, result.withOthers, RpcTarget.Single(character.OwnerClientId, RpcTargetUse.Temp));
        }

        private bool TryGetSessionPlayer(ulong sessionClientId, out PlayerSessionData player)
        {
            foreach (var p in Players)
                if (p.clientId == sessionClientId) { player = p; return true; }
            player = default;
            return false;
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void MatchResultRpc(MatchResultSummary summary, FixedString64Bytes resultId, bool withOthers, RpcParams rpcParams = default)
        {
            ProjectHollywood.Gameplay.DiddyDares.Judged(summary.dare, summary.dareDone);
            if (PlayerProgress.RecordMatchOnce(resultId.ToString(), summary, withOthers))
                ProjectHollywood.Ads.PostMatchAds.ResultRecorded();
            AcknowledgeMatchResultRpc(resultId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void AcknowledgeMatchResultRpc(FixedString64Bytes resultId, RpcParams rpcParams = default)
        {
            ulong client = rpcParams.Receive.SenderClientId;
            if (_pendingMatchResults.TryGetValue(client, out var result) && result.id.Equals(resultId))
                _pendingMatchResults.Remove(client);
        }

        // For unlocks that ask for playing with other people: anyone else on the roster, online or on the same Wi-Fi.
        // Capture this at match end, so reconnects cannot change which matches count for online unlocks.
        private bool PlayedWithOthers()
        {
            if (ProjectHollywood.Gameplay.SoloMatch.Active) return false;
            int people = 0;
            foreach (var p in Players) if (!p.isBot) people++;
            return people >= 2;
        }
    }
}
