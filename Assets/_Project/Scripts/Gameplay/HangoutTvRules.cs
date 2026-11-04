using System;
using System.Globalization;
using System.Net;
using System.Text;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>The remote's playback buttons (HangoutTvRules.Apply).</summary>
    public enum HangoutTvCommand : byte { None = 0, PlayPause = 1, Back = 2, Forward = 3, Restart = 4 }

    /// <summary>
    /// The hangout TV as every peer sees it (MatchStateNetwork.HangoutTv): where it stands, who last used the remote,
    /// and the room's playback. Until someone presses a playback button after a page loads (synced false), each phone's
    /// video simply plays; after that, every phone follows paused / mediaTime as of serverTime.
    /// </summary>
    public struct HangoutTvState : INetworkSerializable, IEquatable<HangoutTvState>
    {
        public bool placed;
        public Vector3 position;
        /// <summary>The way the TV's back faces: its screen looks back along -forward, toward the people it was put out for.</summary>
        public float yaw;
        /// <summary>The SessionClientId of whoever last used the remote: only their browsing moves everyone's page.</summary>
        public ulong driver;
        public bool synced, paused;
        public float mediaTime;
        public double serverTime;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref placed);
            serializer.SerializeValue(ref position);
            serializer.SerializeValue(ref yaw);
            serializer.SerializeValue(ref driver);
            serializer.SerializeValue(ref synced);
            serializer.SerializeValue(ref paused);
            serializer.SerializeValue(ref mediaTime);
            serializer.SerializeValue(ref serverTime);
        }

        public bool Equals(HangoutTvState other) =>
            placed == other.placed && position == other.position && yaw.Equals(other.yaw) && driver == other.driver &&
            synced == other.synced && paused == other.paused && mediaTime.Equals(other.mediaTime) && serverTime.Equals(other.serverTime);

        public override bool Equals(object obj) => obj is HangoutTvState other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(placed, position, yaw, driver, synced, paused, mediaTime, serverTime);
    }

    /// <summary>
    /// HANGOUT TV: a big screen on the hangout map showing a web page everyone watches together. Android phones draw the
    /// page with their own WebView (HangoutTvBrowser); the room shares only the address and the playback, so each phone
    /// loads it itself. Pure rules here: which addresses are allowed, playback sync, and the TV's volume by distance.
    /// </summary>
    public static class HangoutTvRules
    {
        public const int Width = 1280, Height = 720, PhoneFps = 24;
        /// <summary>Addresses must fit the replicated FixedString512Bytes (509 bytes of UTF-8) with room to spare.</summary>
        public const int MaxUrlBytes = 500, MaxInputChars = 300;
        public const float ScreenWidth = 4.2f, ScreenCentre = 2.3f, PlaceDistance = 7f, MoveDistance = 5f, MinPlaceDistance = 2.5f;
        /// <summary>Phones further than this stop drawing the page (it keeps playing, quietly or not at all).</summary>
        public const float RenderDistance = 45f;
        public const float FullVolumeDistance = 5f, SilentDistance = 35f;
        /// <summary>A phone more than this far from the room's position is moved back to it.</summary>
        public const float SyncTolerance = 2.5f, SkipSeconds = 10f, SyncInterval = .5f;
        public const float RemoteCooldown = .4f;
        public const string SearchPrefix = "https://m.youtube.com/results?search_query=";

        public static readonly string[] QuickSites = { "https://m.youtube.com/", "https://m.twitch.tv/" };
        public static readonly string[] QuickSiteNames = { "YOUTUBE", "TWITCH" };

        /// <summary>
        /// What someone typed into the remote, as an address every phone may load, or false. Plain words search YouTube.
        /// Only https pages (http is upgraded): no javascript:, file:, intent: or other schemes, and nothing on the local
        /// network, since everyone's phone in the room would load it.
        /// </summary>
        public static bool CleanUrl(string input, out string url)
        {
            url = null;
            if (string.IsNullOrWhiteSpace(input)) return false;
            string text = input.Trim();
            if (text.Length > MaxUrlBytes) return false;
            foreach (char c in text) if (char.IsControl(c)) return false;

            int schemeEnd = text.IndexOf("://", StringComparison.Ordinal);
            if (schemeEnd < 0 && LooksLikeScheme(text)) return false;
            bool search = schemeEnd < 0 && (text.IndexOf(' ') >= 0 || text.IndexOf('.') < 0);
            if (search) text = SearchPrefix + Uri.EscapeDataString(text);
            else if (schemeEnd >= 0)
            {
                string scheme = text.Substring(0, schemeEnd).ToLowerInvariant();
                if (scheme != "https" && scheme != "http") return false;
                text = "https://" + text.Substring(schemeEnd + 3);
            }
            else text = "https://" + text;

            if (text.IndexOf(' ') >= 0 || !Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != "https") return false;
            if (!PublicHost(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo)) return false;
            if (Encoding.UTF8.GetByteCount(text) > MaxUrlBytes) return false;
            url = text;
            return true;
        }

        // "javascript:..." / "data:..." / "intent:..." without "//": a scheme, not a host (a host:port has digits after it).
        private static bool LooksLikeScheme(string text)
        {
            int colon = text.IndexOf(':');
            if (colon <= 0) return false;
            for (int i = 0; i < colon; i++)
            {
                char c = text[i];
                if (!(char.IsLetterOrDigit(c) || c == '+' || c == '-' || c == '.')) return false;
            }
            return colon + 1 >= text.Length || !char.IsDigit(text[colon + 1]);
        }

        /// <summary>A name on the internet: not localhost, a .local name, or a private, loopback or link-local address.</summary>
        public static bool PublicHost(string host)
        {
            if (string.IsNullOrEmpty(host)) return false;
            host = host.Trim('[', ']').ToLowerInvariant();
            if (host == "localhost" || host.EndsWith(".localhost") || host.EndsWith(".local") || host.EndsWith(".internal")) return false;
            if (IPAddress.TryParse(host, out var address))
            {
                if (IPAddress.IsLoopback(address)) return false;
                byte[] b = address.GetAddressBytes();
                if (b.Length == 4)
                    return !(b[0] == 10 || b[0] == 0 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) ||
                             (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] >= 64 && b[1] <= 127) || b[0] >= 224);
                return !(address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast || (b[0] & 0xfe) == 0xfc ||
                         address.IsIPv4MappedToIPv6);
            }
            return host.IndexOf('.') > 0 && !host.EndsWith(".");
        }

        /// <summary>The site's name for the remote and the screen: "youtube.com" for https://m.youtube.com/watch?v=…</summary>
        public static string SiteName(string url)
        {
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return "";
            string host = uri.Host.ToLowerInvariant();
            foreach (var prefix in new[] { "www.", "m.", "mobile." })
                if (host.StartsWith(prefix) && host.IndexOf('.', prefix.Length) > 0) { host = host.Substring(prefix.Length); break; }
            return host;
        }

        /// <summary>
        /// The same page, as far as the room cares: a browser reports https://site.com/ for https://site.com, so a trailing
        /// slash or the scheme's case never sends the page round everyone's phones again.
        /// </summary>
        public static bool SamePage(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return string.IsNullOrEmpty(a) && string.IsNullOrEmpty(b);
            string Trim(string url)
            {
                int scheme = url.IndexOf("://", StringComparison.Ordinal);
                if (scheme > 0) url = url.Substring(0, scheme).ToLowerInvariant() + url.Substring(scheme);
                return url.EndsWith("/") ? url.Substring(0, url.Length - 1) : url;
            }
            return string.Equals(Trim(a), Trim(b), StringComparison.Ordinal);
        }

        /// <summary>The settings page's line about this phone's picture and blocker, for checking a phone in the field.</summary>
        public static string PhoneReport(bool supported, bool running, bool gpu, int fps, int blocked, string lastBlocked)
        {
            if (!supported) return "This device shows what's on without the picture (the picture plays on Android phones).";
            if (!running) return "PICTURE: WAITING FOR SOMETHING TO BE PUT ON";
            string last = blocked > 0 && !string.IsNullOrWhiteSpace(lastBlocked) ? $" (LAST: {lastBlocked.Trim().ToUpperInvariant()})" : "";
            return $"PICTURE: {(gpu ? "GPU" : "COMPATIBLE")} · {Math.Max(0, fps)} FPS\nPOP-UPS BLOCKED: {Math.Max(0, blocked)}{last}";
        }

        /// <summary>Where the room's video is now, in seconds.</summary>
        public static float Expected(HangoutTvState state, double now) =>
            state.paused ? state.mediaTime : Mathf.Max(0f, state.mediaTime + (float)Math.Max(0, now - state.serverTime));

        /// <summary>
        /// A remote button. <paramref name="from"/> is where the presser's own video was (-1 if they have none, e.g. on a PC),
        /// used before the room has synced; after that the room's own position is the truth.
        /// </summary>
        public static HangoutTvState Apply(HangoutTvState state, HangoutTvCommand command, double now, float from, double pageSince)
        {
            if (command == HangoutTvCommand.None) return state;
            float at = state.synced ? Expected(state, now) : from >= 0f ? from : (float)Math.Max(0, now - pageSince);
            bool paused = state.synced && state.paused;
            switch (command)
            {
                case HangoutTvCommand.PlayPause: paused = !paused; break;
                case HangoutTvCommand.Back: at -= SkipSeconds; break;
                case HangoutTvCommand.Forward: at += SkipSeconds; break;
                case HangoutTvCommand.Restart: at = 0f; paused = false; break;
            }
            state.synced = true;
            state.paused = paused;
            state.mediaTime = Mathf.Max(0f, at);
            state.serverTime = now;
            return state;
        }

        /// <summary>A new page: nobody's synced yet, it just plays.</summary>
        public static HangoutTvState NewPage(HangoutTvState state, ulong driver, double now)
        {
            state.driver = driver;
            state.synced = false; state.paused = false; state.mediaTime = 0f; state.serverTime = now;
            return state;
        }

        /// <summary>Full volume up close, fading out by SilentDistance, so the TV sounds like it's in the room.</summary>
        public static float VolumeAt(float metres) =>
            1f - Mathf.Clamp01((metres - FullVolumeDistance) / (SilentDistance - FullVolumeDistance));

        /// <summary>
        /// The script each phone runs every SyncInterval: set the video's volume (or mute it), follow the room when synced,
        /// and report the video's position (or -1 with no video on the page).
        /// </summary>
        public static string SyncScript(bool synced, float seconds, bool paused, float volume, bool muted)
        {
            string number(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
            string flag(bool v) => v ? "true" : "false";
            return "(function(){var m=document.querySelector('video');if(!m)return -1;" +
                   $"m.muted={flag(muted)};m.volume={number(Mathf.Clamp01(volume))};" +
                   (synced
                       ? $"if(Math.abs(m.currentTime-{number(seconds)})>{number(SyncTolerance)})m.currentTime={number(seconds)};" +
                         (paused ? "if(!m.paused)m.pause();" : "if(m.paused)m.play().catch(function(){});")
                       : "") +
                   "return m.currentTime;})()";
        }

        /// <summary>Where the TV goes for a viewer: <paramref name="distance"/> ahead of them (closer if a wall is in the way).</summary>
        public static Vector3 PlaceAhead(Vector3 viewer, float viewerYaw, float distance) =>
            viewer + Quaternion.Euler(0f, viewerYaw, 0f) * Vector3.forward * distance;

        /// <summary>The remote's status line.</summary>
        public static string Status(string url, string title, string driver, HangoutTvState state, double now)
        {
            if (string.IsNullOrEmpty(url)) return "THE TV IS OFF · SEARCH OR PICK A SITE TO PUT SOMETHING ON";
            string site = SiteName(url).ToUpperInvariant();
            string what = string.IsNullOrWhiteSpace(title) ? site : $"{site} · {Trim(title.Trim(), 48)}";
            string play = !state.synced ? "PLAYING" : state.paused ? $"PAUSED AT {HangoutRules.Elapsed(state.mediaTime)}" : $"PLAYING · {HangoutRules.Elapsed(Expected(state, now))}";
            string who = string.IsNullOrWhiteSpace(driver) ? "" : $" · REMOTE: {driver.Trim().ToUpperInvariant()}";
            return $"ON THE TV: {what}\n{play}{who}";
        }

        private static string Trim(string text, int max) => text.Length <= max ? text : text.Substring(0, max - 1) + "…";
    }
}
