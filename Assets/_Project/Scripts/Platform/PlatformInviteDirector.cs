using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Platform
{
    /// <summary>
    /// A store invite the player accepted (Steam overlay or launch command line), waiting until the game is free to
    /// join it. One at a time: a newer invite replaces an older one, and an invite left waiting expires.
    /// </summary>
    public static class PlatformInviteInbox
    {
        public const double LifetimeSeconds = 300;

        private static PlatformInvite _pending;
        private static bool _hasPending;
        private static double _receivedAt;

        public static bool HasPending => _hasPending;

        public static void Accept(PlatformInvite invite, double now)
        {
            _pending = invite; _hasPending = true; _receivedAt = now;
        }

        public static bool TryPeek(double now, out PlatformInvite invite)
        {
            if (_hasPending && now - _receivedAt > LifetimeSeconds) Clear();
            invite = _pending;
            return _hasPending;
        }

        public static void Clear() { _pending = default; _hasPending = false; }

        // Statics survive entering play mode when domain reload is off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode() => Clear();
    }

    public enum PlatformInviteStep { Wait, Join, AlreadyThere }

    public static class PlatformInviteRules
    {
        /// <summary>
        /// Join only from the main menu with no connection active or being prepared, so accepting an invite never
        /// ends a match (or, for a host, everyone's match). An invite to the lobby the player is already in is dropped.
        /// </summary>
        public static PlatformInviteStep Decide(bool inMainMenu, bool sessionBusy, bool reconnecting, bool networkActive,
            string currentJoinCode, PlatformInvite invite)
        {
            if (networkActive && !string.IsNullOrEmpty(currentJoinCode)
                && string.Equals(currentJoinCode.Trim(), invite.JoinCode?.Trim(), System.StringComparison.OrdinalIgnoreCase))
                return PlatformInviteStep.AlreadyThere;
            if (!inMainMenu || sessionBusy || reconnecting || networkActive) return PlatformInviteStep.Wait;
            return PlatformInviteStep.Join;
        }
    }

    /// <summary>
    /// Joins an accepted store invite through the same calls as the menu's JOIN CODE / JOIN LOCAL buttons.
    /// Attached next to SessionController; does nothing while the inbox is empty.
    /// </summary>
    public sealed class PlatformInviteDirector : MonoBehaviour
    {
        private bool _toldWaiting;

        public static void Attach(GameObject host)
        {
            if (!host.GetComponent<PlatformInviteDirector>()) host.AddComponent<PlatformInviteDirector>();
        }

        private void Update()
        {
            if (!PlatformInviteInbox.TryPeek(Time.realtimeSinceStartupAsDouble, out var invite)) { _toldWaiting = false; return; }
            var session = SessionController.Instance;
            if (session == null) return;
            var network = NetworkManager.Singleton;
            bool networkActive = network != null && network.IsListening;
            switch (PlatformInviteRules.Decide(SceneManager.GetActiveScene().name == "MainMenu", session.IsSessionBusy,
                session.IsReconnecting, networkActive, networkActive ? session.CopyableJoinCode : "", invite))
            {
                case PlatformInviteStep.AlreadyThere:
                    PlatformInviteInbox.Clear();
                    break;
                case PlatformInviteStep.Wait:
                    if (networkActive && !_toldWaiting)
                    { _toldWaiting = true; session.LogStatus("Invite received. It joins when you leave this game."); }
                    break;
                case PlatformInviteStep.Join:
                    PlatformInviteInbox.Clear(); _toldWaiting = false;
                    Join(session, invite);
                    break;
            }
        }

        private static async void Join(SessionController session, PlatformInvite invite)
        {
            // Same name the menu would send: the saved typed name, else the store name.
            string name = PlayerPrefs.GetString("PlayerName", PlatformServices.DefaultPlayerName(session.localPlayerName));
            if (!string.IsNullOrWhiteSpace(name)) session.localPlayerName = name.Trim();
            if (invite.InternetSession)
            {
                session.LogStatus($"Joining a friend's lobby ({invite.JoinCode})...");
                await session.JoinRelayByCodeAsync(invite.JoinCode);
            }
            else if (SteamConnectString.TrySplitLanEndpoint(invite.JoinCode, out string address, out ushort port))
            {
                session.LogStatus($"Joining a friend's LAN game ({invite.JoinCode})...");
                await session.JoinLocalAsync(address, port);
            }
        }
    }
}
