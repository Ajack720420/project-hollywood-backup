using Unity.Netcode;
using ProjectHollywood.Player;
using ProjectHollywood.Progression;

namespace ProjectHollywood.Networking
{
    /// <summary>End-of-match results for each player's local stats and achievements (PlayerProgress).</summary>
    public partial class MatchStateNetwork
    {
        // The host counts; each player only receives their own line, so nobody can claim a teammate's leaks.
        private void SendMatchResultsServer(MatchWinReason reason)
        {
            // Called just before Phase becomes Results; a second end call for the same match must not count twice.
            if (!IsServer || Phase.Value == MatchPhase.Results || !ProgressionRules.CountsForProgress(reason)) return;

            int guests = 0, signed = 0;
            foreach (var p in Players)
            {
                if (p.role != PlayerRole.Survivor) continue;
                guests++;
                if ((!p.isAlive && !IsEscaped(p.clientId)) || IsTraitorSession(p.clientId)) signed++;
            }

            foreach (var character in FindObjectsByType<NetworkPlayerCharacter>(UnityEngine.FindObjectsSortMode.None))
            {
                // Bots keep no stats; a recovery proxy's owner is offline until they reconnect.
                if (!character.IsSpawned || character.IsBot.Value || character.IsRecoveryProxy.Value) continue;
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
                RecordSoloResultServer(character, summary);
                MatchResultRpc(summary, RpcTarget.Single(character.OwnerClientId, RpcTargetUse.Temp));
            }
        }

        private bool TryGetSessionPlayer(ulong sessionClientId, out PlayerSessionData player)
        {
            foreach (var p in Players)
                if (p.clientId == sessionClientId) { player = p; return true; }
            player = default;
            return false;
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void MatchResultRpc(MatchResultSummary summary, RpcParams rpcParams = default)
        {
            ProjectHollywood.Gameplay.DiddyDares.Judged(summary.dare, summary.dareDone);
            PlayerProgress.RecordMatch(summary, PlayedWithOthers());
            // Free edition only, on this phone only: the finished match may earn one between-match ad (after it is recorded).
            ProjectHollywood.Ads.PostMatchAds.ResultRecorded();
        }

        // For unlocks that ask for playing with other people: anyone else on the roster, online or on the same Wi-Fi.
        // Solo is you and bots. Read from the replicated roster, so the match result itself is unchanged on the wire.
        private bool PlayedWithOthers()
        {
            if (ProjectHollywood.Gameplay.SoloMatch.Active) return false;
            int people = 0;
            foreach (var p in Players) if (!p.isBot) people++;
            return people >= 2;
        }
    }
}
