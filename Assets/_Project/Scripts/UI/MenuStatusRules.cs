using System.Text.RegularExpressions;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// What the main menu's status line says for a session message. SessionController's messages are written for the
    /// log ("Client 0 connected.", "Host loading gameplay scene 'FreakwoodHills'...", raw exception text); a player
    /// sees a plain sentence instead, and developer-only chatter shows nothing. The log keeps the original text.
    /// </summary>
    public static class MenuStatusRules
    {
        private static readonly Regex ClientEvent = new Regex(@"^Client \d+ (connected|left the session)\.?$", RegexOptions.IgnoreCase);
        private static readonly Regex Starting = new Regex(@"^(Starting (solo match|LAN hangout|Local Host)|Host loading gameplay scene)", RegexOptions.IgnoreCase);
        private static readonly Regex Connecting = new Regex(@"^(Connecting to \S+|Joining Relay Session with code)", RegexOptions.IgnoreCase);

        public const string Fallback = "Couldn't connect. Check your internet connection and try again.";

        /// <summary>The line to show for a session message; empty when it is only for the log.</summary>
        public static string Friendly(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return "";
            message = message.Trim();
            if (ClientEvent.IsMatch(message)) return "";
            if (Starting.IsMatch(message)) return "Starting the match…";
            if (Connecting.IsMatch(message)) return "Connecting…";
            if (message.Contains("[Disconnect Event]")) return "Disconnected from the host.";
            if (message.StartsWith("Reconnecting. attempt")) return "Connection lost. Reconnecting…";
            if (message.StartsWith("Leaving session")) return "Leaving the game…";
            if (message.StartsWith("Solo match failed")) return "Couldn't start the solo match. Please try again.";
            if (message.StartsWith("Session closed:")) return "The game ended.";
            if (message.StartsWith("Connection failed:") || message.StartsWith("Could not find a match:"))
                return IsSetupProblem(message) ? "Online play isn't available right now. Try again later, or play on the same Wi-Fi with LAN." : Fallback;
            if (IsSetupProblem(message)) return "Online play isn't available right now. Try again later, or play on the same Wi-Fi with LAN.";
            return message;
        }

        /// <summary>Developer setup text (an unlinked cloud project, missing services) that a player can do nothing about.</summary>
        public static bool IsSetupProblem(string message) =>
            message.Contains("Project ID") || message.Contains("must be configured") || message.Contains("not linked") ||
            message.Contains("UnityServices") || message.Contains("not initialized");
    }
}
