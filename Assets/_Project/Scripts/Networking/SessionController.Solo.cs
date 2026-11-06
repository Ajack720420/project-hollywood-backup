using System;
using System.Threading.Tasks;
using ProjectHollywood.Gameplay;
using Unity.Netcode;

namespace ProjectHollywood.Networking
{
    public partial class SessionController
    {
        public const ushort SoloPort = 7790;
        public const string SoloDeniedReason = "That player is in a solo game.";

        /// <summary>
        /// PLAY SOLO: hosts a match only this PC can be in. It listens on loopback, touches no online service (relay, lobby,
        /// voice), the player is ready at once, and MatchStateNetwork fills the house with bots and starts the countdown.
        /// </summary>
        public async Task<SessionResult> StartSoloAsync(string gameplayScene, SoloRole role, SoloDifficulty difficulty, int guests, ushort port = SoloPort, bool practice = false)
        {
            if (!BeginSessionOperation()) return SessionResult.Fail("A connection operation is already active.");
            try
            {
                preferredRole = role == SoloRole.Hunter ? PlayerRole.Hunter : role == SoloRole.Survivor ? PlayerRole.Survivor : PlayerRole.None;
                PrepareNewHost();
                SoloMatch.Begin(role, difficulty, guests, practice);
                PrepareConnectionPayload();
                _ticket.autoReady = true;
                NetworkManager.Singleton.NetworkConfig.ConnectionData = _ticket.Encode();
                selectedGameplayScene = string.IsNullOrWhiteSpace(gameplayScene) ? SoloRules.Maps[0] : gameplayScene;
                ActiveService = _localService;

                LogStatus($"Starting solo match ({difficulty}) -> {selectedGameplayScene}...");
                var result = await _localService.HostLoopbackAsync(port);
                if (!result.success) SoloMatch.End();
                LogStatus(result.success ? "Solo match: loading the party..." : result.errorMessage);
                WriteTelemetry($"SOLO_START success={result.success} role={role} difficulty={difficulty} guests={guests} error={result.errorMessage}");
                return result;
            }
            catch (Exception ex) { SoloMatch.End(); LogStatus("Solo match failed: " + ex.Message); return SessionResult.Fail(ex.Message); }
            finally { IsSessionBusy = false; }
        }
    }
}
