using System;
using System.Text;

namespace ProjectHollywood.Editor
{
    /// <summary>
    /// The iOS build's pure rules (IosBuilds runs them in the editor; the headless tests run them on plain .NET): the bundle
    /// identifier and team chosen from the command line or environment, the output folders, and the Info.plist keys the
    /// export adds. Nothing here touches signing material: a team ID is a public identifier, and certificates and profiles
    /// stay in the owner's keychain and Xcode account.
    /// </summary>
    public static class IosBuildRules
    {
        /// <summary>Same throwaway id as the Android dev build (CrossplayDevBuilds.DevPackageId); the store id is chosen later.</summary>
        public const string DevBundleId = "com.redumbrellagames.projecthollywood.dev";
        /// <summary>Unity 6.x supports iOS 15 and later; the project already targeted 15.0, so it stays.</summary>
        public const string MinimumOsVersion = "15.0";
        public const string BundleIdArgument = "-iosBundleId", BundleIdVariable = "PH_IOS_BUNDLE_ID";
        public const string TeamIdArgument = "-iosTeamId", TeamIdVariable = "PH_IOS_TEAM_ID";
        public const string Folder = "Builds/iOS";

        public const string MicrophoneUsage =
            "Voice chat: other players hear you while you talk in a match. Say no and you can still hear everyone.";
        public const string LocalNetworkUsage =
            "HOST LOCAL / LAN and JOIN LOCAL / LAN play with friends on the same Wi-Fi.";

        /// <summary>The Xcode project's folder for a build kind, relative to the Unity project.</summary>
        public static string OutputFolder(bool development) => Folder + (development ? "/Development/Xcode" : "/Release/Xcode");

        /// <summary>The bundle id: <c>-iosBundleId</c>, else PH_IOS_BUNDLE_ID, else the dev id. An invalid one fails the build.</summary>
        public static string ResolveBundleId(string[] args, Func<string, string> environment, string fallback = DevBundleId)
        {
            string id = Argument(args, BundleIdArgument) ?? Blank(environment?.Invoke(BundleIdVariable)) ?? fallback;
            if (!IsValidBundleId(id)) throw new ArgumentException($"'{id}' is not a valid iOS bundle identifier (reverse-DNS, letters, digits, '-' and '.').");
            return id;
        }

        /// <summary>The Apple team for automatic signing, or null to leave signing for Xcode. A malformed one fails the build.</summary>
        public static string ResolveTeamId(string[] args, Func<string, string> environment)
        {
            string id = Argument(args, TeamIdArgument) ?? Blank(environment?.Invoke(TeamIdVariable));
            if (id == null) return null;
            if (!IsValidTeamId(id)) throw new ArgumentException($"'{id}' is not an Apple team ID (10 upper-case letters and digits).");
            return id;
        }

        /// <summary>Apple's rule for CFBundleIdentifier: letters, digits, hyphens and periods, here in at least two parts.</summary>
        public static bool IsValidBundleId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 155) return false;
            string[] parts = id.Split('.');
            if (parts.Length < 2) return false;
            foreach (string part in parts)
            {
                if (part.Length == 0) return false;
                foreach (char c in part)
                    if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-')) return false;
            }
            return true;
        }

        public static bool IsValidTeamId(string id)
        {
            if (id == null || id.Length != 10) return false;
            foreach (char c in id) if (!((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))) return false;
            return true;
        }

        /// <summary>True when the target is at least the minimum (a higher one the owner picked is kept).</summary>
        public static bool MeetsMinimumOs(string version)
        {
            return Version.TryParse(Normalize(version), out var v) && v >= Version.Parse(Normalize(MinimumOsVersion));
        }

        /// <summary>Adds a string key to an XML property list unless the key is already there.</summary>
        public static string AddPlistString(string plist, string key, string value)
            => HasPlistKey(plist, key) ? plist : Insert(plist, $"\t<key>{Escape(key)}</key>\n\t<string>{Escape(value)}</string>\n");

        /// <summary>Adds a boolean key to an XML property list unless the key is already there.</summary>
        public static string AddPlistBool(string plist, string key, bool value)
            => HasPlistKey(plist, key) ? plist : Insert(plist, $"\t<key>{Escape(key)}</key>\n\t<{(value ? "true" : "false")}/>\n");

        public static bool HasPlistKey(string plist, string key) => plist != null && plist.Contains("<key>" + Escape(key) + "</key>");

        private static string Insert(string plist, string entry)
        {
            int end = plist?.LastIndexOf("</dict>", StringComparison.Ordinal) ?? -1;
            if (end < 0) throw new FormatException("Info.plist has no top-level <dict>.");
            return plist.Substring(0, end) + entry + plist.Substring(end);
        }

        private static string Escape(string text)
        {
            var sb = new StringBuilder(text.Length);
            foreach (char c in text)
                sb.Append(c == '&' ? "&amp;" : c == '<' ? "&lt;" : c == '>' ? "&gt;" : c.ToString());
            return sb.ToString();
        }

        private static string Normalize(string version)
        {
            if (string.IsNullOrWhiteSpace(version)) return "0.0";
            version = version.Trim();
            return version.Contains(".") ? version : version + ".0";
        }

        private static string Argument(string[] args, string name)
        {
            if (args == null) return null;
            for (int i = 0; i + 1 < args.Length; i++)
                if (string.Equals(args[i], name, StringComparison.Ordinal)) return Blank(args[i + 1]);
            return null;
        }

        private static string Blank(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
