namespace ProjectHollywood.Platform
{
    /// <summary>The operating system a player build runs on. The editor (Device Simulator included) counts as desktop.</summary>
    public enum DeviceOs { Desktop, Android, Ios }

    /// <summary>
    /// The handful of things that differ between desktop, Android and iOS players, as plain rules so the headless tests
    /// cover all three on any machine. Gameplay, networking and the multiplayer build id never read this: a match plays
    /// the same on every platform, and only menus, prompts and platform glue ask.
    /// </summary>
    public static class MobilePlatformRules
    {
        /// <summary>This player's OS: fixed at compile time by Unity's platform defines.</summary>
        public static DeviceOs Current =>
#if UNITY_IOS && !UNITY_EDITOR
            DeviceOs.Ios;
#elif UNITY_ANDROID && !UNITY_EDITOR
            DeviceOs.Android;
#else
            DeviceOs.Desktop;
#endif

        /// <summary>
        /// A development build (or the editor), fixed at compile time. Release decisions (production ad ids, the tamper
        /// check) use this rather than Debug.isDebugBuild, which the player looks up at run time: whatever an edited data
        /// file says, a store build's compiled code never switches to Google's revenue-free test ads or skips the tamper check.
        /// </summary>
        public static bool DevelopmentBuild =>
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            true;
#else
            false;
#endif

        /// <summary>
        /// The main menu's EXIT. iOS has no API for an app to close itself: the player leaves with the Home gesture, and an
        /// app that calls exit "will appear to the user to have crashed" (Apple Technical Q&amp;A QA1561). So iOS has no EXIT;
        /// Android sends the game to the background.
        /// </summary>
        public static bool HasExitButton(DeviceOs os) => os != DeviceOs.Ios;

        /// <summary>
        /// May the invite banner read the clipboard on its own (menu opens, focus returns)? Not on iOS: reading another
        /// app's copied text there shows the system's "Allow Paste" alert, and answering it hands focus back, which would
        /// read (and ask) again. iOS players use PASTE on the JOIN GAME page, a tap the alert then follows.
        /// </summary>
        public static bool ReadsClipboardUnprompted(DeviceOs os) => os != DeviceOs.Ios;

        /// <summary>Does the hangout TV draw its web page? Only Android has the off-screen browser (HangoutTv.java).</summary>
        public static bool HasTvPicture(DeviceOs os) => os == DeviceOs.Android;

        /// <summary>Does this OS ask the player before voice may use the microphone?</summary>
        public static bool AsksForMicrophone(DeviceOs os) => os != DeviceOs.Desktop;

        /// <summary>The voice status line when the microphone isn't allowed: where this OS keeps the switch.</summary>
        public static string ListeningOnly(DeviceOs os) => os == DeviceOs.Ios
            ? "Listening only: turn on Microphone for this game in the iPhone or iPad Settings app to talk."
            : "Listening only: allow the microphone for this game in Android settings to talk.";

        /// <summary>The lobby toast after INVITE. iOS copies the code (no share sheet yet), so it says where to paste it.</summary>
        public static string InviteCopied(DeviceOs os, string code, bool internetSession)
        {
            if (os != DeviceOs.Ios)
                return internetSession
                    ? $"Code {code} copied. Send it to a friend: JOIN GAME > JOIN CODE."
                    : $"Address {code} copied. Friends on your network: JOIN GAME > JOIN LOCAL / LAN.";
            return internetSession
                ? $"Code {code} copied. Paste it into Messages or any chat, then come straight back. Friends: JOIN GAME > JOIN CODE."
                : $"Address {code} copied. Paste it into any chat, then come straight back. Friends: JOIN GAME > JOIN LOCAL / LAN.";
        }

        /// <summary>Where a player finds a saved bug report, in words for the toast (phones hide the long path).</summary>
        public static string BugReportLocation(DeviceOs os, bool phone, string folder)
        {
            if (os == DeviceOs.Ios)
                return "In the Files app: On My iPhone (or iPad) > the game > BugReports. Share it from there";
            return phone ? "On a PC over USB: Android/data/<the game>/files/BugReports" : folder;
        }
    }
}
