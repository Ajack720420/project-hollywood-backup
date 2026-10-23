// Android players only. The editor's Device Simulator stays on plain PC (no Java runtime to share through).
#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using UnityEngine;
using UnityEngine.Android;

namespace ProjectHollywood.Platform
{
    /// <summary>
    /// Android phones and tablets. There is no store account yet, so the typed name is used. INVITE opens the system share
    /// sheet with the join code, so a friend on PC or Android gets it through any messenger. Matches run on Unity Relay, as
    /// on PC, so Android and PC players meet in the same lobbies. Achievements and presence stay in memory, as on plain PC.
    /// </summary>
    public sealed class AndroidPlatformServices : IPlatformServices
    {
        private readonly PcPlatformServices _pc = new PcPlatformServices();

        public string PlatformName => "Android";
        public string LocalDisplayName => string.Empty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void StartWithTheGame() => PlatformServices.Install(new AndroidPlatformServices());

        public PlatformInviteResult InviteFriend(PlatformInvite invite)
        {
            // No code yet: plain PC's message says so.
            if (string.IsNullOrWhiteSpace(invite.JoinCode)) return _pc.InviteFriend(invite);
            try
            {
                Share(PlatformServices.InviteMessage(invite.JoinCode, invite.InternetSession));
                // Sharing puts the game in the background, which a phone host's lobby can't survive for long.
                return new PlatformInviteResult(true, invite.InternetSession
                    ? "Send the code with any app, then come straight back. Friends: JOIN GAME > JOIN CODE."
                    : "Send the address with any app, then come straight back. Friends: JOIN GAME > JOIN LOCAL / LAN.");
            }
            catch (Exception ex)
            {
                // The code still reaches the clipboard, so the invite is never lost.
                Debug.LogWarning($"[Platform] Share sheet failed, copying the code instead: {ex.Message}");
                return _pc.InviteFriend(invite);
            }
        }

        /// <summary>Back on the main menu: the game goes behind the home screen (moveTaskToBack) rather than quitting.</summary>
        public static void SendToBackground()
        {
            try { AndroidApplication.currentActivity?.Call<bool>("moveTaskToBack", true); }
            catch (Exception ex) { Debug.LogWarning($"[Platform] Could not send the game to the background: {ex.Message}"); }
        }

        /// <summary>
        /// Android's thermal status (PowerManager.getCurrentThermalStatus, Android 10 and up): 0 none, 1 light, 2 moderate,
        /// 3 severe and up; -1 when the phone doesn't say. Auto resolution caps itself on it. Needs no permission.
        /// </summary>
        public static int ThermalStatus()
        {
            try
            {
                using var version = new AndroidJavaClass("android.os.Build$VERSION");
                if (version.GetStatic<int>("SDK_INT") < 29) return -1;
                using var power = AndroidApplication.currentActivity?.Call<AndroidJavaObject>("getSystemService", "power");
                return power != null ? power.Call<int>("getCurrentThermalStatus") : -1;
            }
            catch (Exception) { return -1; }
        }

        public void UnlockAchievement(string achievementId) => _pc.UnlockAchievement(achievementId);

        public void SetRichPresence(string status) => _pc.SetRichPresence(status);

        // ACTION_SEND with plain text through the system chooser; it needs no permission.
        private static void Share(string text)
        {
            var activity = AndroidApplication.currentActivity ?? throw new InvalidOperationException("No current activity.");
            using var intentClass = new AndroidJavaClass("android.content.Intent");
            using var intent = new AndroidJavaObject("android.content.Intent", intentClass.GetStatic<string>("ACTION_SEND"));
            intent.Call<AndroidJavaObject>("setType", "text/plain").Dispose();
            intent.Call<AndroidJavaObject>("putExtra", intentClass.GetStatic<string>("EXTRA_TEXT"), text).Dispose();
            using var chooser = intentClass.CallStatic<AndroidJavaObject>("createChooser", intent, "Invite a friend");
            activity.Call("startActivity", chooser);
            // Focus moves to the sheet on a later frame, so this is in place before the game hears about it.
            PlatformServices.SystemSheetOpen = true;
        }
    }
}
#endif
