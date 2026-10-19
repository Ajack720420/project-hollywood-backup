// Steamworks.NET compiles for standalone targets only, and a DISABLESTEAMWORKS define turns it (and this file)
// off for a non-Steam Windows build. Batch mode never gets past SteamStartupRules, so tests never load steam_api64.dll.
#if UNITY_STANDALONE_WIN && !DISABLESTEAMWORKS
using System;
using System.Collections.Generic;
using System.Globalization;
using Steamworks;
using UnityEngine;

namespace ProjectHollywood.Platform
{
    /// <summary>
    /// Steam store layer (Steamworks.NET): persona name, overlay invites that carry the join code, achievements and
    /// rich presence. Matches still run on NGO + Unity Relay; nothing here uses Steam networking or Steam lobbies, so
    /// Steam players can still meet players from other stores. Starts before the first scene when Steam is running;
    /// otherwise the game stays on plain PC.
    /// </summary>
    public sealed class SteamPlatformServices : IPlatformServices
    {
        public const string PresenceStatusKey = "status";
        public const string PresenceDisplayKey = "steam_display";
        /// <summary>Rich presence localization token; the Steamworks file maps it to "%status%".</summary>
        public const string PresenceDisplayToken = "#Status";

        private static SteamPlatformServices _running;

        private readonly PcPlatformServices _copyFallback = new PcPlatformServices();
        private readonly HashSet<string> _missingAchievements = new HashSet<string>(StringComparer.Ordinal);
        private Callback<GameRichPresenceJoinRequested_t> _joinRequested;
        private string _presence = "";
        private bool _statsDirty;

        private SteamPlatformServices(string personaName) => LocalDisplayName = personaName ?? "";

        public string PlatformName => "Steam";
        public string LocalDisplayName { get; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode() => _running = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void StartWithTheGame()
        {
            if (Application.isBatchMode) return;
            string[] args = Environment.GetCommandLineArgs();
            SteamPlatformBootstrap.TryInstall(Application.isBatchMode, Application.platform, args, TryCreate);
            SteamPlatformBootstrap.AcceptLaunchInvite(args, Time.realtimeSinceStartupAsDouble);
        }

        /// <summary>Null when Steam is not running or will not start; the caller stays on plain PC.</summary>
        public static IPlatformServices TryCreate()
        {
            if (_running != null) return _running;
            if (!Packsize.Test())
            {
                Debug.LogWarning("[Steam] Steamworks.NET was built for another platform; staying on plain PC.");
                return null;
            }
            if (SteamAppConfig.RelaunchThroughSteam && !Application.isEditor
                && SteamAPI.RestartAppIfNecessary(new AppId_t(SteamAppConfig.AppId)))
            {
                Debug.Log("[Steam] Relaunching through Steam.");
                Application.Quit();
                return null;
            }
            if (!SteamAPI.IsSteamRunning())
            {
                Debug.Log("[Steam] Steam is not running; staying on plain PC.");
                return null;
            }
            // Started outside Steam (editor, test builds): the app id comes from SteamAppConfig. Steam sets these itself
            // when it launches the game.
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SteamAppId")))
            {
                string appId = SteamAppConfig.AppId.ToString(CultureInfo.InvariantCulture);
                Environment.SetEnvironmentVariable("SteamAppId", appId);
                Environment.SetEnvironmentVariable("SteamGameId", appId);
            }
            if (SteamAPI.InitEx(out string error) != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
            {
                Debug.LogWarning($"[Steam] SteamAPI did not start ({error}); staying on plain PC.");
                return null;
            }
            try
            {
                var steam = new SteamPlatformServices(SteamFriends.GetPersonaName());
                steam._joinRequested = Callback<GameRichPresenceJoinRequested_t>.Create(steam.OnJoinRequested);
                _running = steam;
                SteamPlatformRunner.Create(steam);
                Debug.Log($"[Steam] Signed in as {steam.LocalDisplayName} (app {SteamUtils.GetAppID().m_AppId}"
                    + (SteamAppConfig.IsTestApp ? ", Spacewar test app)." : ")."));
                return steam;
            }
            catch
            {
                _running = null;
                SteamAPI.Shutdown();
                throw;
            }
        }

        public PlatformInviteResult InviteFriend(PlatformInvite invite)
        {
            if (_running != this || !SteamConnectString.TryBuild(invite, out string connect))
                return _copyFallback.InviteFriend(invite); // no code yet, or a loopback address no friend could reach
            if (!SteamUtils.IsOverlayEnabled())
            {
                var copied = _copyFallback.InviteFriend(invite);
                return new PlatformInviteResult(copied.Sent, "Steam overlay is off. " + copied.Message);
            }
            SteamFriends.ActivateGameOverlayInviteDialogConnectString(connect);
            return new PlatformInviteResult(true, "Steam invite window opened. Pick the friends to invite.");
        }

        public void UnlockAchievement(string achievementId)
        {
            if (_running != this || !PlatformServices.IsValidAchievementId(achievementId)) return;
            // PlayerProgress re-sends every unlock after each match; only new ones need a store.
            if (SteamUserStats.GetAchievement(achievementId, out bool achieved) && achieved) return;
            if (SteamUserStats.SetAchievement(achievementId)) { _statsDirty = true; return; }
            if (_missingAchievements.Add(achievementId))
                Debug.LogWarning($"[Steam] Achievement '{achievementId}' is not set up for app {SteamAppConfig.AppId} on Steamworks.");
        }

        public void SetRichPresence(string status)
        {
            string clean = PlatformServices.CleanPresence(status);
            if (_running != this || clean == _presence) return;
            _presence = clean;
            SteamFriends.SetRichPresence(PresenceStatusKey, clean);
            SteamFriends.SetRichPresence(PresenceDisplayKey, clean.Length == 0 ? "" : PresenceDisplayToken);
        }

        private void OnJoinRequested(GameRichPresenceJoinRequested_t request)
        {
            if (SteamConnectString.TryParse(request.m_rgchConnect, out var invite))
                PlatformInviteInbox.Accept(invite, Time.realtimeSinceStartupAsDouble);
            else
                Debug.LogWarning("[Steam] Ignored an invite this version cannot read.");
        }

        /// <summary>Every frame: deliver Steam callbacks, then store the frame's unlocks in one call.</summary>
        internal void Tick()
        {
            if (_running != this) return;
            SteamAPI.RunCallbacks();
            if (_statsDirty) StoreStats();
        }

        private void StoreStats()
        {
            _statsDirty = false;
            if (!SteamUserStats.StoreStats()) Debug.LogWarning("[Steam] Could not store achievements; they are sent again after the next match.");
        }

        internal void Shutdown()
        {
            if (_running != this) return;
            _running = null;
            try
            {
                if (_statsDirty) StoreStats();
                SteamFriends.ClearRichPresence();
                _joinRequested?.Dispose();
                _joinRequested = null;
                SteamAPI.Shutdown();
            }
            catch (Exception ex) { Debug.LogWarning($"[Steam] Shutdown: {ex.Message}"); }
            if (PlatformServices.Current == this) PlatformServices.Install(null);
        }
    }

    /// <summary>Runs SteamAPI.RunCallbacks each frame and shuts Steam down with the game (or when play mode ends).</summary>
    internal sealed class SteamPlatformRunner : MonoBehaviour
    {
        private SteamPlatformServices _steam;

        public static void Create(SteamPlatformServices steam)
        {
            var host = new GameObject("SteamPlatform");
            DontDestroyOnLoad(host);
            host.AddComponent<SteamPlatformRunner>()._steam = steam;
        }

        private void Update() => _steam?.Tick();
        private void OnApplicationQuit() => _steam?.Shutdown();
        private void OnDestroy() => _steam?.Shutdown();
    }
}
#endif
