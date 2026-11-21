using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// Closing the game (the window's X, Alt+F4, EXIT) in the middle of an online session. Netcode only cuts the link on
    /// the way out, which the other side can't tell from a dropped connection: a host's guests then spent the whole
    /// reconnect grace retrying a session that no longer existed, a guest left an empty body holding their place, and an
    /// internet host's lobby stayed in the public list until the service timed it out. Now the quit waits a moment
    /// (NetDisconnectRules.QuitGoodbyeSeconds at most) while the game says what LEAVE MATCH would have said: guests are
    /// told the host ended the session, a guest leaves on purpose, and the internet lobby is closed or left.
    /// A crash or a pulled plug still looks like a dropped link; nothing can be said from there.
    /// </summary>
    public partial class SessionController
    {
        private bool _quitGoodbyeRunning, _quitGoodbyeDone;
        private double _quitGoodbyeStartedAt;

        /// <summary>The game is on its way out: nothing should start, and no menu needs loading.</summary>
        public bool IsQuitting => _quitGoodbyeRunning || _quitGoodbyeDone;

        private bool OnWantsToQuit()
        {
            // Leaving play mode in the editor tears the session down by itself.
            if (Application.isEditor || _quitGoodbyeDone) return true;
            if (_quitGoodbyeRunning)
                return Time.realtimeSinceStartupAsDouble - _quitGoodbyeStartedAt > NetDisconnectRules.QuitGoodbyeGiveUpSeconds;
            if (!QuitNeedsGoodbye()) return true;
            _quitGoodbyeRunning = true; _quitGoodbyeStartedAt = Time.realtimeSinceStartupAsDouble;
            StartCoroutine(QuitGoodbyeRoutine());
            return false;   // the routine quits again once the goodbye is out
        }

        private bool QuitNeedsGoodbye()
        {
            var manager = NetworkManager.Singleton;
            bool online = manager != null && manager.IsListening && !manager.ShutdownInProgress;
            bool host = online && manager.IsServer;
            int remote = host ? Mathf.Max(0, manager.ConnectedClientsIds.Count - 1) : 0;
            return NetDisconnectRules.SaysGoodbyeOnQuit(online, SoloMatch.Active, host, remote,
                ActiveService == _mpsService && _mpsService != null);
        }

        /// <summary>
        /// What leaving says to the other side, shared by LEAVE MATCH and closing the game. A host tells every guest the
        /// session is over (so none of them tries to reconnect) and drops them; a guest tells the host it is leaving on
        /// purpose (so its place isn't held). Returns the local player, for the caller to wait on the host's answer.
        /// </summary>
        private NetworkPlayerCharacter SayGoodbye()
        {
            _intentionalLeave = true; CancelReconnect();
            _voluntaryLeaveConfirmed = false;
            var local = NetworkPlayerCharacter.LocalPlayer;
            var manager = NetworkManager.Singleton;
            if (manager != null && manager.IsServer)
            {
                if (MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.IsSpawned)
                    MatchStateNetwork.Instance.AnnounceHostLeavingRpc();
                var clients = new List<ulong>(manager.ConnectedClientsIds);
                foreach (ulong client in clients) if (client != NetworkManager.ServerClientId)
                    manager.DisconnectClient(client, NetDisconnectRules.HostEndedReason);
            }
            else if (local != null && local.IsSpawned) local.AnnounceVoluntaryLeaveRpc();
            return local;
        }

        private bool AwaitingLeaveConfirmation(NetworkPlayerCharacter local)
            => local != null && local.IsSpawned && !local.IsServer && !_voluntaryLeaveConfirmed
               && NetworkManager.Singleton != null && NetworkManager.Singleton.IsConnectedClient;

        private IEnumerator QuitGoodbyeRoutine()
        {
            double started = Time.realtimeSinceStartupAsDouble;
            double deadline = started + NetDisconnectRules.QuitGoodbyeSeconds;
            _leavingSession = true; IsSessionBusy = true;
            _quickPlayCancellation?.Cancel();
            NetworkPlayerCharacter local = null;
            try { local = SayGoodbye(); WriteTelemetry("QUIT_GOODBYE"); }
            catch (Exception ex) { Debug.LogWarning("[SessionController] The goodbye on quit failed: " + ex.Message); }

            // Two frames for the goodbye to go out; a guest also waits for the host's answer, as LEAVE MATCH does.
            yield return null;
            yield return null;
            double confirmBy = Math.Min(deadline, started + NetDisconnectRules.QuitConfirmSeconds);
            while (AwaitingLeaveConfirmation(local) && Time.realtimeSinceStartupAsDouble < confirmBy) yield return null;

            // The internet lobby: a host's closes (out of the public list), a guest's slot is freed.
            Task leaving = null;
            try { if (ActiveService != null) leaving = ActiveService.LeaveSessionAsync(); }
            catch (Exception ex) { Debug.LogWarning("[SessionController] Leaving the session on quit failed: " + ex.Message); }
            while (leaving != null && !leaving.IsCompleted && Time.realtimeSinceStartupAsDouble < deadline) yield return null;

            _quitGoodbyeDone = true;
            Application.Quit();
        }
    }
}
