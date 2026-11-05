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
        /// <summary>The TV's size step (HangoutTvRules.SizeScale): 0 is the normal 4.2 m screen, then bigger. The host picks it.</summary>
        public byte size;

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
            serializer.SerializeValue(ref size);
        }

        public bool Equals(HangoutTvState other) =>
            placed == other.placed && position == other.position && yaw.Equals(other.yaw) && driver == other.driver &&
            synced == other.synced && paused == other.paused && mediaTime.Equals(other.mediaTime) && serverTime.Equals(other.serverTime) &&
            size == other.size;

        public override bool Equals(object obj) => obj is HangoutTvState other && Equals(other);
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(placed); hash.Add(position); hash.Add(yaw); hash.Add(driver); hash.Add(synced); hash.Add(paused);
            hash.Add(mediaTime); hash.Add(serverTime); hash.Add(size);
            return hash.ToHashCode();
        }
    }

    /// <summary>
    /// HANGOUT TV: a big screen on the hangout map showing a web page everyone watches together. Android phones draw the
    /// page with their own WebView (HangoutTvBrowser); the room shares only the address and the playback, so each phone
    /// loads it itself. Pure rules here: which addresses are allowed, playback sync, and the TV's volume by distance.
    /// </summary>
    /// <summary>
    /// The host's per-guest limit on remote use (HangoutTvRules.RemoteCooldown). Browsing reports (the remote holder's phone
    /// following its own page) have their own bucket: they come at most every SyncInterval anyway, and sharing the buttons'
    /// bucket made a link tapped just after PLAY, BACK 10S or TV SIZE bounce off the host, after which the holder's own TV
    /// reloaded the room's old page.
    /// </summary>
    public sealed class TvRemoteThrottle
    {
        private readonly System.Collections.Generic.Dictionary<(ulong client, bool browsing), float> _nextAt =
            new System.Collections.Generic.Dictionary<(ulong client, bool browsing), float>();

        public bool TryUse(ulong client, bool browsing, float now)
        {
            var key = (client, browsing);
            if (_nextAt.TryGetValue(key, out float next) && now < next) return false;
            _nextAt[key] = now + HangoutTvRules.RemoteCooldown;
            return true;
        }

        public void Clear() => _nextAt.Clear();
    }

    public static class HangoutTvRules
    {
        public const int Width = 1280, Height = 720;
        /// <summary>The TV draws at VideoFps while the page has a video (or an embedded player), and IdleFps otherwise, to save battery.</summary>
        public const int VideoFps = 30, IdleFps = 15;
        /// <summary>What the sync script reports instead of a time: no video, a live stream, or a player inside an embedded frame.</summary>
        public const float NoVideo = -1f, LiveVideo = -2f, EmbeddedPlayer = -3f;
        /// <summary>A live stream more than LiveLag behind its newest part jumps back to LiveEdge seconds from it.</summary>
        public const float LiveLag = 10f, LiveEdge = 3f;
        /// <summary>A player fills the TV (theater) once it covers at least this share of the page's window.</summary>
        public const float TheaterMinShare = .15f;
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

        public static readonly string[] QuickSites = { "https://m.youtube.com/", "https://m.twitch.tv/", "https://www.google.com/" };
        public static readonly string[] QuickSiteNames = { "YOUTUBE", "TWITCH", "GOOGLE" };

        /// <summary>The TV's sizes: the screen is 4.2 m wide at the first step and the stand, frame and screen scale together.</summary>
        public static readonly float[] SizeScales = { 1f, 1.6f, 2.4f, 3.5f };
        public static readonly string[] SizeNames = { "NORMAL", "BIG", "HUGE", "GIANT" };
        public static int ClampSize(int size) => size < 0 ? 0 : size >= SizeScales.Length ? SizeScales.Length - 1 : size;
        public static float SizeScale(int size) => SizeScales[ClampSize(size)];
        public static string SizeName(int size) => SizeNames[ClampSize(size)];
        /// <summary>The page zoom steps (per phone): the default is 100%.</summary>
        public static readonly float[] ZoomSteps = { .75f, 1f, 1.25f, 1.5f, 2f };
        public const int DefaultZoom = 1;
        public static int ClampZoom(int step) => step < 0 ? 0 : step >= ZoomSteps.Length ? ZoomSteps.Length - 1 : step;
        public static float ZoomFor(int step) => ZoomSteps[ClampZoom(step)];
        public static string ZoomName(int step) => Mathf.RoundToInt(ZoomFor(step) * 100f) + "%";

        // The stick as a mouse: the cursor crosses the picture in about 1.6 s at full tilt, a quarter of that speed while the
        // left trigger is held (precision), and the right stick wheels the page. The picture is 16:9, so a vertical unit is
        // faster than a horizontal one to keep the cursor's pixel speed even.
        public const float CursorSpeed = .62f, CursorPreciseScale = .28f, StickDead = .2f, WheelNotchesPerSecond = 14f;

        /// <summary>A stick's reading with a dead zone removed and a gentle curve, so small tilts are fine and full tilt is fast.</summary>
        public static Vector2 ShapeStick(Vector2 raw)
        {
            float magnitude = raw.magnitude;
            if (!(magnitude > StickDead)) return Vector2.zero;
            float t = Mathf.Clamp01((magnitude - StickDead) / (1f - StickDead));
            return raw / magnitude * Mathf.Pow(t, 1.6f);
        }

        /// <summary>The cursor (0..1 across and down the picture) after a frame of the stick (x right, y up).</summary>
        public static Vector2 MoveCursor(Vector2 uv, Vector2 stick, float dt, bool precise)
        {
            var s = ShapeStick(stick);
            float speed = CursorSpeed * (precise ? CursorPreciseScale : 1f) * Mathf.Max(0f, dt);
            uv.x = Mathf.Clamp01(uv.x + s.x * speed);
            uv.y = Mathf.Clamp01(uv.y - s.y * speed * (Width / (float)Height));
            return uv;
        }

        /// <summary>Wheel notches (right, down) for a frame of the right stick: pushing up scrolls the page up.</summary>
        public static Vector2 WheelNotches(Vector2 stick, float dt)
        {
            var s = ShapeStick(stick);
            return new Vector2(s.x, -s.y) * (WheelNotchesPerSecond * Mathf.Max(0f, dt));
        }

        /// <summary>The next step on the SIZE button, wrapping from the biggest back to normal.</summary>
        public static int NextSize(int size) => (ClampSize(size) + 1) % SizeScales.Length;
        /// <summary>MOVE THE TV HERE puts a bigger screen further off, so the whole picture fits in view.</summary>
        public static float MoveDistanceFor(int size) => MoveDistance + (SizeScale(size) - 1f) * 2.2f;

        /// <summary>
        /// Types <paramref name="text"/> into the page's text box: the one that has focus, or else the most search-like visible one.
        /// With <paramref name="submit"/> it then presses Enter in it (and submits its form if the page didn't handle the key).
        /// Returns 1 when a box was found, 0 when not. Used by USE THE SCREEN, since the hidden browser can't open a keyboard.
        /// </summary>
        public static string TypeScript(string text, bool submit)
        {
            return "(function(text,submit){" +
                   "function ok(e){if(!e||e===document.body)return false;var t=(e.tagName||'').toLowerCase();if(t==='textarea')return !e.disabled&&!e.readOnly;" +
                   "if(t==='input'){var y=(e.type||'text').toLowerCase();return ['text','search','url','email','tel','number',''].indexOf(y)>=0&&!e.disabled&&!e.readOnly;}" +
                   "return !!e.isContentEditable;}" +
                   "var el=document.activeElement;" +
                   "if(!ok(el)){el=null;var c=document.querySelectorAll('input,textarea,[contenteditable]'),best=-1;" +
                   "for(var i=0;i<c.length;i++){var x=c[i];if(!ok(x))continue;var r=x.getBoundingClientRect();" +
                   "if(r.width<20||r.height<10||r.bottom<0||r.top>innerHeight||r.right<0||r.left>innerWidth)continue;" +
                   "var cs=getComputedStyle(x);if(cs.visibility==='hidden'||cs.display==='none')continue;" +
                   "var s=r.width*r.height+(x.type==='search'||/search|query|^q$/i.test(x.name||x.id||'')?1e7:0);if(s>best){best=s;el=x;}}}" +
                   "if(!el)return 0;el.focus();" +
                   "if(el.isContentEditable&&el.tagName!=='INPUT'&&el.tagName!=='TEXTAREA'){el.textContent=text;}" +
                   "else{var p=el.tagName==='TEXTAREA'?HTMLTextAreaElement.prototype:HTMLInputElement.prototype;" +
                   "Object.getOwnPropertyDescriptor(p,'value').set.call(el,text);}" +
                   "el.dispatchEvent(new Event('input',{bubbles:true}));el.dispatchEvent(new Event('change',{bubbles:true}));" +
                   "if(submit){var k=function(n){var v=new KeyboardEvent(n,{key:'Enter',code:'Enter',keyCode:13,which:13,bubbles:true,cancelable:true});" +
                   "try{Object.defineProperty(v,'keyCode',{get:function(){return 13;}});Object.defineProperty(v,'which',{get:function(){return 13;}});}catch(e){}return v;};" +
                   "var go=el.dispatchEvent(k('keydown'));el.dispatchEvent(k('keypress'));el.dispatchEvent(k('keyup'));" +
                   "if(go&&el.form){if(el.form.requestSubmit)el.form.requestSubmit();else el.form.submit();}}" +
                   "return 1;})(" + JsString(text) + "," + (submit ? "true" : "false") + ")";
        }

        /// <summary>A JavaScript string literal for any text: quotes, slashes, line breaks and non-ASCII letters all escaped.</summary>
        public static string JsString(string text)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in text ?? "")
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < 32 || c > 126 || c == '<' || c == '>') sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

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

        // Pages that are personal to whoever opened them: everyone in the room loads what the remote holder browses to, so these
        // stay on that one phone. Sign-in and checkout pages, and addresses carrying a secret in their query.
        private static readonly string[] PrivateHostStarts = { "accounts.", "account.", "login.", "signin.", "auth.", "sso.", "secure.", "id." };
        private static readonly string[] PrivatePathParts = { "login", "log-in", "signin", "sign-in", "signup", "sign-up", "oauth", "oauth2", "authorize", "checkout", "password", "account", "accounts", "2fa", "mfa" };
        private static readonly string[] PrivateQueryNames = { "token", "access_token", "id_token", "refresh_token", "auth", "session", "sessionid", "sid", "password", "passwd", "pwd", "pass", "secret", "apikey", "api_key", "otp", "signature" };

        /// <summary>A page that shouldn't move the room: a sign-in or checkout page, or an address with a secret in it.</summary>
        public static bool PrivatePage(string url)
        {
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
            string host = uri.Host.ToLowerInvariant();
            foreach (var start in PrivateHostStarts) if (host.StartsWith(start, StringComparison.Ordinal)) return true;
            foreach (var part in uri.AbsolutePath.ToLowerInvariant().Split('/'))
                if (Array.IndexOf(PrivatePathParts, part) >= 0) return true;
            foreach (var pair in uri.Query.TrimStart('?').Split('&'))
            {
                int equals = pair.IndexOf('=');
                string name = (equals >= 0 ? pair.Substring(0, equals) : pair).ToLowerInvariant();
                if (Array.IndexOf(PrivateQueryNames, name) >= 0) return true;
            }
            return false;
        }

        public const int AddressBarChars = 56;

        /// <summary>The address bar's line: the connection, then the real host first (so a lookalike path can't hide it).</summary>
        public static string AddressBarText(string url)
        {
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return "TYPE A WEBSITE";
            string shown = uri.Host + (uri.PathAndQuery == "/" ? "" : uri.PathAndQuery);
            string scheme = uri.Scheme == "https" ? "HTTPS" : "NOT SECURE";
            return (PrivatePage(url) ? scheme + " · NOT SHARED · " : scheme + " · ") + Trim(shown, AddressBarChars);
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
        public static string SyncScript(bool synced, float seconds, bool paused, float volume, bool muted, bool theater = false, float zoom = 1f)
        {
            string number(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
            string flag(bool v) => v ? "true" : "false";
            string pauseOrPlay = paused ? "if(!m.paused)m.pause();" : "if(m.paused)m.play().catch(function(){});";
            return "(function(){" +
                   // The main video: a playing one before a paused one, then the biggest (ads and previews are usually small).
                   "var vs=document.querySelectorAll('video'),m=null,best=-1;" +
                   "for(var i=0;i<vs.length;i++){var r=vs[i].getBoundingClientRect(),a=r.width*r.height+(vs[i].paused?0:1e9);if(a>best){best=a;m=vs[i];}}" +
                   TheaterScript(theater) + ZoomScript(zoom) +
                   $"if(!m)return document.querySelector('iframe')?{number(EmbeddedPlayer)}:{number(NoVideo)};" +
                   $"m.muted={flag(muted)};m.volume={number(Mathf.Clamp01(volume))};" +
                   // A live stream has no fixed length: never seek it to the room's clock, keep it near its newest part instead.
                   "if(!isFinite(m.duration)||m.duration>86400){" +
                   (synced ? pauseOrPlay : "") +
                   "if(!m.paused&&m.seekable.length){var e=m.seekable.end(m.seekable.length-1);" +
                   $"if(e-m.currentTime>{number(LiveLag)})m.currentTime=Math.max(0,e-{number(LiveEdge)});}}" +
                   $"return {number(LiveVideo)};}}" +
                   (synced
                       ? $"if(Math.abs(m.currentTime-{number(seconds)})>{number(SyncTolerance)})m.currentTime={number(seconds)};" + pauseOrPlay
                       : "") +
                   "return m.currentTime;})()";
        }

        // PAGE ZOOM: the page's CSS zoom (a 1280 x 720 picture is small for a phone-sized site). Marked with an attribute so going
        // back to 100% undoes it, and never applied while a player fills the TV (theater uses viewport units).
        private static string ZoomScript(float zoom)
        {
            if (zoom > .99f && zoom < 1.01f)
                return "var de=document.documentElement;if(de.hasAttribute('data-hz')){de.style.zoom='';de.removeAttribute('data-hz');}";
            string z = zoom.ToString("0.###", CultureInfo.InvariantCulture);
            return "var de=document.documentElement;if(!document.querySelector('[data-hangout-tv]')&&de.style.zoom!=='" + z + "'){de.style.zoom='" + z + "';de.setAttribute('data-hz','1');}";
        }

        // THEATER: the page's player (its main video, or else its biggest embedded frame) fills the TV, over the page's
        // clutter, with the video letterboxed. Marked with an attribute so it is restyled once and undone when switched off.
        private static string TheaterScript(bool on)
        {
            if (!on)
                return "var o=document.querySelector('[data-hangout-tv]');if(o)o.removeAttribute('data-hangout-tv');" +
                       "var st=document.getElementById('hangout-tv-style');if(st)st.remove();";
            string share = TheaterMinShare.ToString("0.###", CultureInfo.InvariantCulture);
            return "var t=null,ta=0,win=innerWidth*innerHeight;" +
                   "if(m&&!m.paused){var mr=m.getBoundingClientRect();if(mr.width*mr.height>=win*" + share + "||m.hasAttribute('data-hangout-tv'))t=m;}" +
                   "if(!t&&!m){var fs=document.querySelectorAll('iframe');for(var j=0;j<fs.length;j++){var fr=fs[j].getBoundingClientRect(),fa=fr.width*fr.height;" +
                   "if(fa>ta||fs[j].hasAttribute('data-hangout-tv')){ta=fs[j].hasAttribute('data-hangout-tv')?1e12:fa;t=fs[j];}}" +
                   "if(t&&ta<win*" + share + ")t=null;}" +
                   "var o=document.querySelector('[data-hangout-tv]');if(o&&o!==t)o.removeAttribute('data-hangout-tv');" +
                   "if(t){if(!t.hasAttribute('data-hangout-tv'))t.setAttribute('data-hangout-tv','');" +
                   "if(!document.getElementById('hangout-tv-style')){var s=document.createElement('style');s.id='hangout-tv-style';" +
                   "s.textContent='[data-hangout-tv]{position:fixed!important;left:0!important;top:0!important;width:100vw!important;" +
                   "height:100vh!important;max-width:none!important;max-height:none!important;margin:0!important;border:0!important;" +
                   "transform:none!important;z-index:2147483647!important;background:#000!important;object-fit:contain!important}';" +
                   "(document.head||document.documentElement).appendChild(s);}}";
        }

        /// <summary>How fast the TV should draw for what the page last reported (a time, or one of the codes above).</summary>
        public static int FrameRateFor(float report) => report == NoVideo ? IdleFps : VideoFps;

        /// <summary>The remote's note about the page's player, or "" when there is nothing special to say.</summary>
        public static string PlayerNote(float report)
        {
            if (report == LiveVideo) return "LIVE · Every phone stays near the newest part of the stream. Skips don't apply.";
            if (report == EmbeddedPlayer) return "EMBEDDED PLAYER · TV sound and room sync can't reach it. Use its own controls on USE THE SCREEN.";
            return "";
        }

        /// <summary>Where the TV goes for a viewer: <paramref name="distance"/> ahead of them (closer if a wall is in the way).</summary>
        public static Vector3 PlaceAhead(Vector3 viewer, float viewerYaw, float distance) =>
            viewer + Quaternion.Euler(0f, viewerYaw, 0f) * Vector3.forward * distance;

        /// <summary>The remote's status line.</summary>
        public static string Status(string url, string title, string driver, HangoutTvState state, double now, float report = NoVideo)
        {
            if (string.IsNullOrEmpty(url)) return "THE TV IS OFF · SEARCH OR PICK A SITE TO PUT SOMETHING ON";
            string site = SiteName(url).ToUpperInvariant();
            string what = string.IsNullOrWhiteSpace(title) ? site : $"{site} · {Trim(title.Trim(), 48)}";
            string play = report == LiveVideo ? (state.synced && state.paused ? "PAUSED · LIVE" : "LIVE")
                : !state.synced ? "PLAYING" : state.paused ? $"PAUSED AT {HangoutRules.Elapsed(state.mediaTime)}" : $"PLAYING · {HangoutRules.Elapsed(Expected(state, now))}";
            string who = string.IsNullOrWhiteSpace(driver) ? "" : $" · REMOTE: {driver.Trim().ToUpperInvariant()}";
            return $"ON THE TV: {what}\n{play}{who}";
        }

        /// <summary>The play button says what it will do: PLAY while the room is paused, PAUSE otherwise.</summary>
        public static string PlayLabel(HangoutTvState state) => state.synced && state.paused ? "PLAY" : "PAUSE";

        /// <summary>Skipping only means something on a recorded video.</summary>
        public static bool CanSkip(float report) => report != LiveVideo;

        /// <summary>What the TV says while a site it was asked for is still opening.</summary>
        public static string Loading(string url) => $"LOADING {SiteName(url).ToUpperInvariant()}…";

        private static string Trim(string text, int max) => text.Length <= max ? text : text.Substring(0, max - 1) + "…";
    }
}
