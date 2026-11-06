using System;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The hangout TV's own browser on an Android phone: a WebView from Assets/Plugins/Android/HangoutTv.java that draws
    /// off screen into a buffer, uploaded here into <see cref="Texture"/> for the TV screen. Anywhere else (PC, editor)
    /// <see cref="Supported"/> is false and nothing is created: the TV shows what's on, without the picture.
    /// </summary>
    public sealed class HangoutTvBrowser : IDisposable
    {
        public const int TouchDown = 0, TouchUp = 1, TouchMove = 2, TouchCancel = 3;   // MotionEvent.ACTION_*

#if UNITY_ANDROID && !UNITY_EDITOR
        public static bool Supported => true;
        private AndroidJavaObject _tv;
        // A view over the Java side's direct buffer (no copy, nothing to free: Java owns it while _tv lives).
        private Unity.Collections.NativeArray<byte> _frame;
#else
        public static bool Supported => false;
#endif
        public Texture2D Texture { get; private set; }
        private bool _disposed;

        private HangoutTvBrowser() { }

        /// <summary>A browser with a black screen, or null where the TV has no picture (or the plugin failed to start).</summary>
        public static HangoutTvBrowser Create(int width, int height, int fps)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                var browser = new HangoutTvBrowser();
                using (var tvClass = new AndroidJavaClass("com.projecthollywood.hangout.HangoutTv"))
                    browser._tv = tvClass.CallStatic<AndroidJavaObject>("create", UnityEngine.Android.AndroidApplication.currentActivity, width, height, fps);
                using (var buffer = browser._tv.Call<AndroidJavaObject>("frameBuffer"))
                    browser._frame = AndroidJNI.GetDirectByteBuffer(buffer.GetRawObject());
                if (!browser._frame.IsCreated || browser._frame.Length < width * height * 4) { browser.Dispose(); return null; }
                browser.Texture = new Texture2D(width, height, TextureFormat.RGBA32, false, false)
                    { name = "Hangout TV", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                var black = new Color32[width * height];
                browser.Texture.SetPixels32(black);
                browser.Texture.Apply(false);
                return browser;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[HangoutTv] The TV browser could not start: " + e.Message);
                return null;
            }
#else
            return null;
#endif
        }

        /// <summary>Uploads the newest picture, if there is one. Call once a frame.</summary>
        public void Update()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_disposed || _tv == null || Texture == null) return;
            if (!_tv.Call<bool>("beginFrame")) return;
            try
            {
                Texture.LoadRawTextureData(_frame);
                Texture.Apply(false);
            }
            finally { _tv.Call("endFrame"); }
#endif
        }

        public void Load(string url) => Send("loadUrl", url);
        public void Back() => Send("goBack");
        public void Evaluate(string script) => Send("evaluate", script);
        /// <summary>Runs a script and ignores its result (typing into the page's text box: HangoutTvRules.TypeScript).</summary>
        public void Run(string script) => Send("run", script);
        public void Pause() => Send("pause");
        public void Resume() => Send("resume");
        public void SetRendering(bool on) => Send("setRendering", on);
        public void SetFrameRate(int fps) => Send("setFrameRate", fps);
        /// <summary>The pop-up blocker: no new tabs, site jumps, dialog spam, prompts or downloads (HangoutTv.java).</summary>
        public void SetPopupBlocking(bool on) => Send("setPopupBlocking", on);
        /// <summary>False tries the GPU (draws video, falls back by itself); true always draws in software.</summary>
        public void SetCompatiblePicture(bool on) => Send("setPictureMode", on ? 1 : 0);

        /// <summary>A touch on the screen page, <paramref name="uv"/> across and down from the top left (0..1).</summary>
        public void Touch(int action, Vector2 uv) => Send("touch", action, uv.x, uv.y);
        /// <summary>The mouse wheel over a point on the page: notches right / down (a controller's stick, the D-pad).</summary>
        public void Scroll(Vector2 uv, float notchesRight, float notchesDown) => Send("scroll", uv.x, uv.y, notchesRight, notchesDown);
        /// <summary>The mouse pointer over a point (hover effects).</summary>
        public void Hover(Vector2 uv) => Send("hover", uv.x, uv.y);
        /// <summary>True while the page itself is fullscreen (YouTube's own button).</summary>
        public bool IsFullscreen => Get("isFullscreen", false);
        public void ExitFullscreen() => Send("exitFullscreen");
        public void Reload() => Send("reload");
        public void Forward() => Send("goForward");

        public string Url => Get("currentUrl", "");
        public string Title => Get("title", "");
        public int NavigationSerial => Get("navigationSerial", 0);
        /// <summary>The page's video position in seconds, or HangoutTvRules.NoVideo / LiveVideo / EmbeddedPlayer.</summary>
        public float MediaTime => (float)Get("mediaTime", -1.0);
        /// <summary>How many pop-ups, new tabs, site jumps, dialogs, app links and downloads were stopped.</summary>
        public int BlockedCount => Get("blockedCount", 0);
        /// <summary>What the last stopped thing was ("pop-up", "jump to another site", ...).</summary>
        public string LastBlocked => Get("lastBlocked", "");
        /// <summary>True while the phone's GPU draws the picture (video shows); false in software.</summary>
        public bool GpuPicture => Get("hardwareRendering", false);
        public int FramesPerSecond => Get("framesPerSecond", 0);
        /// <summary>Counts up each time a text box on the page gets focus; the hint (its placeholder) and its current text come with it.</summary>
        public int EditSerial => Get("editSerial", 0);
        public string EditHint => Get("editHint", "");
        public string EditValue => Get("editValue", "");
        /// <summary>False from loading an address until that page first shows.</summary>
        public bool PageShown => Get("pageShown", true);

        private void Send(string method, params object[] args)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_disposed || _tv == null) return;
            try { _tv.Call(method, args); }
            catch (Exception e) { Debug.LogWarning($"[HangoutTv] {method} failed: {e.Message}"); }
#endif
        }

        private T Get<T>(string method, T fallback)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_disposed || _tv == null) return fallback;
            try { return _tv.Call<T>(method); }
            catch (Exception) { return fallback; }
#else
            return fallback;
#endif
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_tv != null)
            {
                try { _tv.Call("destroy"); } catch (Exception) { }
                _tv.Dispose();
                _tv = null;
            }
            _frame = default;
#endif
            if (Texture != null) UnityEngine.Object.Destroy(Texture);
            Texture = null;
        }
    }
}
