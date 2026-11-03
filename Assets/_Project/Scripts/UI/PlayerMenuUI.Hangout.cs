using ProjectHollywood.Networking;
using ProjectHollywood.Platform;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Pause > HANGOUT (HangoutRules): the code friends join with, copy and invite, warp to a friend, back to a spawn, and
    /// for the host, turning the hangout into a real match with everyone in it.
    /// </summary>
    public sealed partial class PlayerMenuUI
    {
        private Text _hangoutNote;

        private static bool HangoutLive => MatchStateNetwork.HangoutLive;

        private void ShowHangout()
        {
            Build("HANGOUT", Page.Hangout);
            var session = SessionController.Instance;
            string code = session != null ? session.CopyableJoinCode : "";
            bool internet = InternetSession;
            Label(string.IsNullOrEmpty(code) ? "Opening the hangout…"
                : (internet ? $"JOIN CODE   {code}" : $"SAME WI-FI   {code}") + "\nFriends: JOIN GAME, then enter this. They can drop in any time.", .15f, .75f, .94f, .89f, 19);
            Button("CopyHangoutCodeButton", "COPY INVITE CODE", .15f, .62f, .49f, .71f, CopyHangoutCode);
            Button("InviteHangoutButton", "INVITE A FRIEND", .51f, .62f, .85f, .71f, InviteToHangout);
            Button("WarpToFriendButton", "WARP TO A FRIEND", .15f, .49f, .49f, .58f, () =>
            {
                NetworkPlayerCharacter.LocalPlayer?.RequestHangoutWarpRpc();
                Close();
            });
            Button("BackToSpawnButton", "BACK TO SPAWN", .51f, .49f, .85f, .58f, () =>
            {
                NetworkPlayerCharacter.LocalPlayer?.RequestHangoutRespawnRpc();
                Close();
            });
            bool host = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
            if (host) Button("StartMatchFromHangoutButton", "START A REAL MATCH WITH EVERYONE", .15f, .36f, .85f, .45f, StartMatchFromHangout);
            else Label("Only the host can turn this into a real match.", .15f, .36f, .85f, .45f, 15);
            _hangoutNote = Label("", .15f, .27f, .85f, .34f, 15);
            Button("HangoutBackButton", "BACK", .15f, .16f, .85f, .25f, ShowPause);
            Label(GameControls.UsingController ? $"[{YNArsenalControls.NorthLabel(GameControls.PlayStation)}] change gun   ·   [{GameControls.West}] get in or out of a car   ·   [{GameControls.RB}] honks"
                : TouchControls.Active ? "GUN changes the gun   ·   USE gets in or out of a car   ·   HORN honks"
                : "[1-4] fists, pistol, SMG, shotgun   ·   [F] get in or out of a car   ·   click honks", .15f, .06f, .95f, .14f, 14);
            Finish("CopyHangoutCodeButton");
        }

        private static bool InternetSession
        {
            get
            {
                var session = SessionController.Instance;
                return session != null && session.ActiveService != null && session.ActiveService.Mode == SessionMode.MultiplayerRelay;
            }
        }

        private void CopyHangoutCode()
        {
            string code = SessionController.Instance != null ? SessionController.Instance.CopyableJoinCode : "";
            if (string.IsNullOrEmpty(code)) { HangoutNote("No code yet. Give the hangout a second to open."); return; }
            GUIUtility.systemCopyBuffer = code;
            InviteClipboardBanner.MarkSeen(code);
            HangoutNote((InternetSession ? "Join code " : "Address ") + code + " copied. Send it to your friends.");
        }

        private void InviteToHangout()
        {
            var session = SessionController.Instance; if (session == null) return;
            HangoutNote(PlatformServices.Current.InviteFriend(new PlatformInvite(session.CopyableJoinCode, InternetSession)).Message);
        }

        private void StartMatchFromHangout()
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || !match.IsSpawned || !match.IsServer) { ShowPause(); return; }
            Close();
            match.StartMatchFromHangoutServer();
        }

        private void HangoutNote(string text) { if (_hangoutNote != null) _hangoutNote.text = text; }
    }
}
