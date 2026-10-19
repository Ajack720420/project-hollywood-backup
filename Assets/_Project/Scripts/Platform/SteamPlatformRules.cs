using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Platform
{
    /// <summary>
    /// The one place the Steam app id lives. 480 is Valve's public test app (Spacewar), used until the game has its
    /// own app id; change AppId here (and steam_appid.txt in the project root, which Steamworks.NET writes) when it does.
    /// </summary>
    public static class SteamAppConfig
    {
        public const uint AppId = 480;
        public const uint SpacewarTestAppId = 480;

        public static bool IsTestApp => AppId == SpacewarTestAppId;

        /// <summary>
        /// Turn on for the Steam release: a copy started outside Steam asks Steam to relaunch it and quits. Off while
        /// developing, so the editor and test builds start without that relaunch.
        /// </summary>
        public static readonly bool RelaunchThroughSteam = false;
    }

    /// <summary>When the game may start Steam at all. Everything else stays on plain PC (PcPlatformServices).</summary>
    public static class SteamStartupRules
    {
        public const string NoSteamArgument = "-nosteam";

        /// <summary>Windows player or editor only; never in batch mode (tests, build scripts) and never with -nosteam.</summary>
        public static bool ShouldStart(bool batchMode, RuntimePlatform platform, IReadOnlyList<string> args)
        {
            if (batchMode) return false;
            if (platform != RuntimePlatform.WindowsPlayer && platform != RuntimePlatform.WindowsEditor) return false;
            if (args != null)
                foreach (string arg in args)
                    if (string.Equals(arg, NoSteamArgument, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }
    }

    /// <summary>
    /// Starts a store adapter and installs it, or leaves PlatformServices on plain PC. The Steam-only half
    /// (SteamPlatformServices.TryCreate) is passed in, so this part builds and runs without Steamworks.
    /// </summary>
    public static class SteamPlatformBootstrap
    {
        public static bool TryInstall(bool batchMode, RuntimePlatform platform, IReadOnlyList<string> args, Func<IPlatformServices> tryCreate)
        {
            if (tryCreate == null || !SteamStartupRules.ShouldStart(batchMode, platform, args)) return false;
            IPlatformServices steam;
            try { steam = tryCreate(); }
            catch (Exception ex)
            {
                // e.g. DllNotFoundException when steam_api64.dll is missing from the build
                Debug.LogWarning($"[Steam] Not available, staying on plain PC: {ex.GetType().Name}: {ex.Message}");
                return false;
            }
            if (steam == null) return false;
            PlatformServices.Install(steam);
            return true;
        }

        /// <summary>Steam launches the game with the invite's connect string appended when a friend accepts while it is closed.</summary>
        public static bool AcceptLaunchInvite(IReadOnlyList<string> args, double now)
        {
            if (!SteamConnectString.TryParseArgs(args, out var invite)) return false;
            PlatformInviteInbox.Accept(invite, now);
            return true;
        }
    }

    /// <summary>
    /// The connect string a Steam invite carries: "+ph_join CODE" for an internet lobby, "+ph_lan 192.168.1.20:7777"
    /// for LAN. Steam hands it back to the friend's game (GameRichPresenceJoinRequested_t while running, the command
    /// line when Steam launches it), and the friend joins through the normal join-code flow. It comes from another
    /// player, so parsing accepts only a well-formed code or LAN address.
    /// </summary>
    public static class SteamConnectString
    {
        public const string JoinCodeVerb = "+ph_join";
        public const string LanVerb = "+ph_lan";
        public const int MinJoinCodeLength = 4;
        public const int MaxJoinCodeLength = 16;
        /// <summary>Steam's k_cchMaxRichPresenceValueLength.</summary>
        public const int MaxLength = 256;

        private static readonly char[] Whitespace = { ' ', '\t', '\r', '\n' };

        public static bool TryBuild(PlatformInvite invite, out string connect)
        {
            connect = null;
            string code = invite.JoinCode?.Trim() ?? "";
            if (invite.InternetSession)
            {
                if (!IsValidJoinCode(code)) return false;
                connect = $"{JoinCodeVerb} {code.ToUpperInvariant()}";
            }
            else
            {
                if (!IsValidLanEndpoint(code)) return false;
                connect = $"{LanVerb} {code}";
            }
            return true;
        }

        public static bool TryParse(string connect, out PlatformInvite invite)
        {
            invite = default;
            if (string.IsNullOrWhiteSpace(connect) || connect.Length > MaxLength) return false;
            return TryParseArgs(connect.Split(Whitespace, StringSplitOptions.RemoveEmptyEntries), out invite);
        }

        /// <summary>The first +ph_join / +ph_lan in a command line, with its value. Other arguments are ignored.</summary>
        public static bool TryParseArgs(IReadOnlyList<string> args, out PlatformInvite invite)
        {
            invite = default;
            if (args == null) return false;
            for (int i = 0; i < args.Count; i++)
            {
                string arg = args[i]?.Trim();
                bool join = string.Equals(arg, JoinCodeVerb, StringComparison.OrdinalIgnoreCase);
                bool lan = string.Equals(arg, LanVerb, StringComparison.OrdinalIgnoreCase);
                if (!join && !lan)
                {
                    // A quoted argument can hold the whole connect string ("+ph_join ABC123").
                    if (arg != null && arg.IndexOfAny(Whitespace) > 0 && arg.StartsWith("+ph_", StringComparison.OrdinalIgnoreCase))
                        return TryParse(arg, out invite);
                    continue;
                }
                string value = i + 1 < args.Count ? args[i + 1]?.Trim() : null;
                if (join && IsValidJoinCode(value)) { invite = new PlatformInvite(value.ToUpperInvariant(), true); return true; }
                if (lan && IsValidLanEndpoint(value)) { invite = new PlatformInvite(value, false); return true; }
                return false;
            }
            return false;
        }

        public static bool IsValidJoinCode(string code)
        {
            if (string.IsNullOrEmpty(code) || code.Length < MinJoinCodeLength || code.Length > MaxJoinCodeLength) return false;
            foreach (char c in code)
                if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))) return false;
            return true;
        }

        /// <summary>Dotted IPv4 and a port, not loopback or 0.0.0.0: a friend's game has to be able to reach it.</summary>
        public static bool IsValidLanEndpoint(string endpoint)
        {
            if (string.IsNullOrEmpty(endpoint) || endpoint.Length > 21) return false;
            int colon = endpoint.IndexOf(':');
            if (colon <= 0 || colon != endpoint.LastIndexOf(':')) return false;
            if (!TryParsePort(endpoint.Substring(colon + 1), out _)) return false;
            string[] parts = endpoint.Substring(0, colon).Split('.');
            if (parts.Length != 4) return false;
            var bytes = new int[4];
            for (int i = 0; i < 4; i++)
            {
                if (parts[i].Length == 0 || parts[i].Length > 3) return false;
                foreach (char c in parts[i]) if (c < '0' || c > '9') return false;
                bytes[i] = int.Parse(parts[i]);
                if (bytes[i] > 255) return false;
            }
            if (bytes[0] == 127 || bytes[0] == 0) return false;
            return true;
        }

        public static bool TrySplitLanEndpoint(string endpoint, out string address, out ushort port)
        {
            address = null; port = 0;
            if (!IsValidLanEndpoint(endpoint)) return false;
            int colon = endpoint.IndexOf(':');
            address = endpoint.Substring(0, colon);
            return TryParsePort(endpoint.Substring(colon + 1), out port);
        }

        private static bool TryParsePort(string text, out ushort port)
        {
            port = 0;
            if (string.IsNullOrEmpty(text) || text.Length > 5) return false;
            foreach (char c in text) if (c < '0' || c > '9') return false;
            return ushort.TryParse(text, out port) && port > 0;
        }
    }
}
