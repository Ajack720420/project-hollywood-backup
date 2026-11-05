package com.projecthollywood.hangout;

import android.app.Activity;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.PixelFormat;
import android.hardware.HardwareBuffer;
import android.media.Image;
import android.media.ImageReader;
import android.net.Uri;
import android.net.http.SslError;
import android.os.Build;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.Looper;
import android.os.Message;
import android.os.SystemClock;
import android.util.Log;
import android.view.Choreographer;
import android.view.InputDevice;
import android.view.MotionEvent;
import android.view.Surface;
import android.view.View;
import android.view.ViewGroup;
import android.webkit.CookieManager;
import android.webkit.GeolocationPermissions;
import android.webkit.JsPromptResult;
import android.webkit.JsResult;
import android.webkit.PermissionRequest;
import android.webkit.RenderProcessGoneDetail;
import android.webkit.SafeBrowsingResponse;
import android.webkit.SslErrorHandler;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebStorage;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.FrameLayout;

import java.io.ByteArrayInputStream;
import java.nio.ByteBuffer;
import java.util.concurrent.locks.ReentrantLock;

/**
 * The hangout TV's browser (HangoutTvBrowser.cs on the Unity side): a real Android WebView that never appears on the
 * phone's screen. It sits behind the game, attached to the window so pages, timers and video run normally, and each
 * frame it is drawn into an ImageReader. Those pixels are copied into a direct buffer that Unity uploads into the TV
 * screen's texture. Touches from the TV screen page are sent to the WebView as ordinary touch events.
 *
 * The pop-up blocker (on by default) keeps the TV on the page you chose: no new tabs or windows, no jumps to another
 * site, no alert / confirm spam, no notification or location prompts and no downloads. Links that open a new tab on
 * the same site open in place. The remote can always go anywhere (loadUrl is never blocked).
 *
 * The security layer is always on, whatever the pop-up switch says: Google Safe Browsing turns back dangerous sites, no page can
 * reach the phone's own network, whole pages only load over HTTPS, a bad certificate is refused with no way past it, third-party
 * cookies and autofill are off, everything a page stored is wiped when the browser closes, and a page whose renderer dies takes
 * only the TV down with it, not the game.
 *
 * Everything that touches the WebView runs on the UI thread; the game thread only reads the frame buffer and the
 * volatile fields. Logs go to logcat under the tag "HangoutTv" (adb logcat -s HangoutTv).
 */
public final class HangoutTv {
    private static final String TAG = "HangoutTv";
    /** setPictureMode: 0 tries the GPU (draws video) and falls back by itself; 1 always draws in software (pages, maybe not video). */
    public static final int PICTURE_AUTO = 0, PICTURE_COMPATIBLE = 1;
    private static final long BLACK_FALLBACK_MILLIS = 4000, POPUP_PROBE_MILLIS = 3000, RENDERER_RETRY_MILLIS = 30000;

    private final Activity activity;
    private final int width, height;
    private volatile long frameIntervalNanos;
    private final Handler ui = new Handler(Looper.getMainLooper());

    private final ByteBuffer frame;
    private final ReentrantLock frameLock = new ReentrantLock();
    private volatile int frameSerial;
    private int readSerial;

    private volatile String currentUrl = "";
    private volatile String title = "";
    private volatile int navigationSerial;
    private volatile double mediaTime = -1;
    private volatile boolean rendering = true;
    private volatile boolean destroyed;
    private volatile boolean hardware = true;
    private volatile int pictureMode = PICTURE_AUTO;
    private volatile boolean blockPopups = true;
    private volatile int blocked;
    private volatile String lastBlocked = "";
    private volatile int framesPerSecond;
    // Reader thread: the frame-rate count and the all-black watch that switches a blank GPU picture to software.
    private int framesThisSecond;
    private long secondStart, blackSince;
    private volatile boolean pageShown;
    // UI thread: the remote's load is following its own redirects (to another site, allowed until the page shows).
    private boolean remoteLoad;
    // A tapped text box on the page (reported by EDIT_SCRIPT through the bridge): the game opens its own keyboard for it.
    private volatile int editSerial;
    private volatile String editHint = "", editValue = "";
    /** Listens for a text box getting focus and tells the game, which can't get the phone's keyboard for this hidden view. */
    private static final String EDIT_SCRIPT = "(function(){if(window.__phTv)return;window.__phTv=1;" +
        "document.addEventListener('focusin',function(e){var t=e.target;if(!t||!window.HangoutTvNative)return;" +
        "var n=(t.tagName||'').toLowerCase();var y=(t.type||'text').toLowerCase();" +
        "var ok=n==='textarea'||(n==='input'&&['text','search','url','email','tel','number',''].indexOf(y)>=0)||(t.isContentEditable&&n!=='input');" +
        "if(ok&&!t.disabled&&!t.readOnly)HangoutTvNative.editing(String(t.placeholder||t.getAttribute('aria-label')||''),String(t.value||t.textContent||''));},true);})()";

    /** Page script to game: only a flag and two short strings, so a hostile page can do nothing but ask for a keyboard. */
    private final class EditBridge {
        @android.webkit.JavascriptInterface
        public void editing(String hint, String value) {
            editHint = hint == null ? "" : (hint.length() > 80 ? hint.substring(0, 80) : hint);
            editValue = value == null ? "" : (value.length() > 300 ? value.substring(0, 300) : value);
            editSerial++;
        }
    }

    private WebView webView;
    private FrameLayout host;
    // A page's own fullscreen (YouTube's button): the WebView hands over a view that shows the page from then on. It lives in the
    // same hidden host and is drawn and touched in the WebView's place until the page leaves fullscreen.
    private View fullView;
    private WebChromeClient.CustomViewCallback fullCallback;
    private volatile boolean fullscreen;
    private long lastRendererReload = -RENDERER_RETRY_MILLIS;
    private ImageReader reader;
    private Surface surface;
    private HandlerThread readerThread;
    private Handler readerHandler;
    private long lastDrawNanos, touchDownTime;

    private final Choreographer.FrameCallback tick = new Choreographer.FrameCallback() {
        @Override
        public void doFrame(long frameTimeNanos) {
            if (destroyed) return;
            boolean wantHardware = pictureMode == PICTURE_AUTO && hardware;
            if (surfaceHardware != wantHardware) rebuildSurface(wantHardware);
            if (rendering && frameTimeNanos - lastDrawNanos >= frameIntervalNanos) {
                lastDrawNanos = frameTimeNanos;
                draw();
            }
            Choreographer.getInstance().postFrameCallback(this);
        }
    };
    // The kind of canvas the current surface was connected with: a surface can't switch, so a change gets a new one.
    private volatile boolean surfaceHardware = true;

    /** Called from Unity (any thread). The WebView itself is built on the UI thread right after. */
    public static HangoutTv create(Activity activity, int width, int height, int fps) {
        return new HangoutTv(activity, width, height, fps);
    }

    private HangoutTv(Activity activity, int width, int height, int fps) {
        this.activity = activity;
        this.width = width;
        this.height = height;
        setFrameRate(fps);
        this.frame = ByteBuffer.allocateDirect(width * height * 4);
        ui.post(this::build);
    }

    private void build() {
        if (destroyed) return;
        wipeBrowsingData();   // in case the game was killed before it could tidy up last time
        // Attached to the window behind the game, but it never draws itself there and never takes a real touch.
        host = new FrameLayout(activity) {
            @Override
            protected void dispatchDraw(Canvas canvas) { }

            @Override
            public boolean dispatchTouchEvent(MotionEvent event) { return false; }
        };
        host.setFocusable(false);
        host.setClickable(false);
        host.setDescendantFocusability(ViewGroup.FOCUS_BLOCK_DESCENDANTS);
        host.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO_HIDE_DESCENDANTS);
        makeWebView();
        ViewGroup content = activity.findViewById(android.R.id.content);
        content.addView(host, 0, new FrameLayout.LayoutParams(width, height));

        readerThread = new HandlerThread("HangoutTvFrames");
        readerThread.start();
        readerHandler = new Handler(readerThread.getLooper());
        rebuildSurface(pictureMode == PICTURE_AUTO && hardware);
        Choreographer.getInstance().postFrameCallback(tick);
        Log.i(TAG, "TV browser ready " + width + "x" + height);
    }

    // UI thread: a WebView with the TV's settings, in the host. Called again if a page's renderer dies.
    private void makeWebView() {
        webView = new WebView(activity);
        WebSettings settings = webView.getSettings();
        settings.setJavaScriptEnabled(true);
        settings.setDomStorageEnabled(true);
        settings.setMediaPlaybackRequiresUserGesture(false);
        settings.setAllowFileAccess(false);
        settings.setAllowContentAccess(false);
        // New windows are asked for (onCreateWindow) instead of quietly replacing the page, so the blocker can say no.
        settings.setSupportMultipleWindows(true);
        settings.setJavaScriptCanOpenWindowsAutomatically(false);
        settings.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
        settings.setGeolocationEnabled(false);
        settings.setSafeBrowsingEnabled(true);
        CookieManager.getInstance().setAcceptThirdPartyCookies(webView, false);
        // Nothing typed on the shared TV goes to the phone's autofill or password manager.
        webView.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        webView.setBackgroundColor(Color.BLACK);
        // Never focusable: a tapped text box must not pull up the phone's keyboard over the game (type in the remote).
        webView.setFocusable(false);
        webView.setFocusableInTouchMode(false);
        webView.setDownloadListener((url, agent, disposition, mime, length) -> block("download", url));
        webView.addJavascriptInterface(new EditBridge(), "HangoutTvNative");
        webView.setWebViewClient(new TvClient());
        webView.setWebChromeClient(new TvChrome());
        host.addView(webView, new FrameLayout.LayoutParams(width, height));
    }

    // Cookies and site storage: nothing a page stored outlives the browser.
    private void wipeBrowsingData() {
        CookieManager.getInstance().removeAllCookies(null);
        WebStorage.getInstance().deleteAllData();
    }

    // UI thread: the page's fullscreen view goes away (the page left fullscreen, or we are leaving it).
    private void hideFull() {
        if (fullView != null && fullView.getParent() instanceof ViewGroup) ((ViewGroup) fullView.getParent()).removeView(fullView);
        fullView = null;
        fullCallback = null;
        fullscreen = false;
    }

    // What the player sees and touches: the page's fullscreen view while it has one, otherwise the WebView.
    private View pageView() {
        return fullView != null ? fullView : webView;
    }

    // UI thread: a fresh reader and surface for the kind of canvas wanted.
    private void rebuildSurface(boolean wantHardware) {
        retire(reader, surface);
        reader = Build.VERSION.SDK_INT >= 29
            ? ImageReader.newInstance(width, height, PixelFormat.RGBA_8888, 2,
                HardwareBuffer.USAGE_CPU_READ_OFTEN | (wantHardware ? HardwareBuffer.USAGE_GPU_COLOR_OUTPUT : 0))
            : ImageReader.newInstance(width, height, PixelFormat.RGBA_8888, 2);
        reader.setOnImageAvailableListener(this::copyFrame, readerHandler);
        surface = reader.getSurface();
        surfaceHardware = wantHardware;
        blackSince = 0;
        Log.i(TAG, "Picture: " + (wantHardware ? "GPU" : "software"));
    }

    // An old reader is closed on the reader thread, after any frame it is still copying, never under it.
    private void retire(final ImageReader oldReader, final Surface oldSurface) {
        if (oldReader == null) return;
        oldReader.setOnImageAvailableListener(null, null);
        Runnable close = () -> {
            oldReader.close();
            if (oldSurface != null) oldSurface.release();
        };
        if (readerHandler == null || !readerHandler.post(close)) close.run();
    }

    // UI thread: draw the page into the reader's surface. The GPU canvas draws video too; a software canvas shows pages
    // on phones whose GPU canvas fails or stays black (video may stay black there).
    private void draw() {
        if (webView == null || surface == null || !surface.isValid()) return;
        Canvas canvas = null;
        try {
            if (surfaceHardware) {
                try {
                    canvas = surface.lockHardwareCanvas();
                } catch (RuntimeException e) {
                    Log.w(TAG, "No GPU canvas on this phone, drawing in software", e);
                    hardware = false;   // the next tick rebuilds the surface for software
                    return;
                }
            } else canvas = surface.lockCanvas(null);
            canvas.drawColor(Color.BLACK);
            // A view draws its content at its scroll position; drawn by hand, the canvas has to undo the scroll,
            // or a scrolled page slides off the TV.
            View page = pageView();
            if (page == webView) canvas.translate(-webView.getScrollX(), -webView.getScrollY());
            page.draw(canvas);
        } catch (RuntimeException e) {
            // A surface that went away mid-frame: skip this frame.
        } finally {
            if (canvas != null) {
                try {
                    surface.unlockCanvasAndPost(canvas);
                } catch (RuntimeException ignored) { }
            }
        }
    }

    // Reader thread: copy the newest picture, row by row (rows can be padded), into the buffer Unity reads.
    private void copyFrame(ImageReader source) {
        Image image;
        try {
            image = source.acquireLatestImage();
        } catch (RuntimeException e) {
            return;
        }
        if (image == null) return;
        try {
            countFrame();
            if (!frameLock.tryLock()) return;   // the game is uploading the last one; this frame is dropped
            try {
                copyPixels(image);
            } catch (RuntimeException e) {
                // The reader closed under the image (a picture-mode switch): skip this frame.
            } finally {
                frameLock.unlock();
            }
        } finally {
            image.close();
        }
    }

    private void copyPixels(Image image) {
        Image.Plane plane = image.getPlanes()[0];
        ByteBuffer pixels = plane.getBuffer();
        int rowStride = plane.getRowStride(), rowBytes = width * 4;
        frame.clear();
        for (int y = 0; y < height; y++) {
            int start = y * rowStride;
            if (start + rowBytes > pixels.capacity()) break;
            pixels.limit(start + rowBytes);
            pixels.position(start);
            frame.put(pixels);
        }
        frameSerial++;
        watchForBlank();
    }

    private void countFrame() {
        long now = SystemClock.uptimeMillis();
        framesThisSecond++;
        if (now - secondStart >= 1000) {
            framesPerSecond = framesThisSecond;
            framesThisSecond = 0;
            secondStart = now;
        }
    }

    // Some phones give a GPU canvas that WebView can't draw into: every frame comes out pure black. Once a page has shown
    // and a grid of samples has stayed pure black for a few seconds, draw in software instead.
    private void watchForBlank() {
        if (!surfaceHardware || pictureMode != PICTURE_AUTO || !pageShown) { blackSince = 0; return; }
        boolean black = true;
        for (int gy = 1; gy <= 6 && black; gy++)
            for (int gx = 1; gx <= 8; gx++) {
                int at = ((height * gy / 7) * width + (width * gx / 9)) * 4;
                if (frame.get(at) != 0 || frame.get(at + 1) != 0 || frame.get(at + 2) != 0) { black = false; break; }
            }
        long now = SystemClock.uptimeMillis();
        if (!black) { blackSince = 0; return; }
        if (blackSince == 0) { blackSince = now; return; }
        if (now - blackSince >= BLACK_FALLBACK_MILLIS) {
            Log.w(TAG, "The GPU picture stayed black; drawing in software");
            hardware = false;
            blackSince = 0;
        }
    }

    // ------------------------------------------------------------------ the pop-up blocker

    private void block(String what, String url) {
        blocked++;
        lastBlocked = what;
        Log.i(TAG, "Blocked " + what + ": " + url);
    }

    private String pageHost() {
        String url = webView != null ? webView.getUrl() : null;
        return url != null ? Uri.parse(url).getHost() : null;
    }

    private final class TvClient extends WebViewClient {
        @Override
        public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
            Uri target = request.getUrl();
            // Only web pages: no app links, intents, store pages, files or phone numbers leave the TV.
            if (!HangoutTvSites.webScheme(target.getScheme())) {
                block("app link", target.toString());
                return true;
            }
            // Security, whatever the pop-up switch says: nothing on this phone's network, and whole pages only over HTTPS.
            if (!HangoutTvSites.publicHost(target.getHost())) {
                block("local address", target.toString());
                return true;
            }
            if (request.isForMainFrame() && "http".equalsIgnoreCase(target.getScheme())) {
                view.loadUrl(HangoutTvSites.upgraded(target.toString()));
                return true;
            }
            if (!request.isForMainFrame() || !blockPopups) return false;
            if (remoteLoad && request.isRedirect()) return false;   // the remote's own redirects go wherever they go
            String here = pageHost();
            if (here == null || HangoutTvSites.sameSite(here, target.getHost())) return false;
            block("jump to another site", target.toString());
            return true;
        }

        // Every request a page makes, not only its navigations: an image or a script can't reach the phone's network either.
        // Runs on a background thread, and only looks at the text of the host.
        @Override
        public WebResourceResponse shouldInterceptRequest(WebView view, WebResourceRequest request) {
            Uri target = request.getUrl();
            if (!HangoutTvSites.webScheme(target.getScheme()) || HangoutTvSites.publicHost(target.getHost())) return null;
            block("local address", target.toString());
            return new WebResourceResponse("text/plain", "utf-8", new ByteArrayInputStream(new byte[0]));
        }

        // A bad certificate: refused, with no way past it.
        @Override
        public void onReceivedSslError(WebView view, SslErrorHandler handler, SslError error) {
            handler.cancel();
            block("bad certificate", error.getUrl());
        }

        // Google Safe Browsing found phishing or malware: back to the last safe page, without sending a report.
        @Override
        public void onSafeBrowsingHit(WebView view, WebResourceRequest request, int threatType, SafeBrowsingResponse callback) {
            callback.backToSafety(false);
            block("dangerous site", request.getUrl().toString());
        }

        // A page's renderer died (out of memory, or a page built to crash it). Unhandled, that takes the whole game down: only the
        // TV goes, it gets a fresh WebView, and the page gets one more try unless it keeps doing it.
        @Override
        public boolean onRenderProcessGone(WebView view, RenderProcessGoneDetail detail) {
            Log.w(TAG, "The page's renderer died: " + currentUrl);
            block("crashed page", currentUrl);
            hideFull();
            if (view.getParent() instanceof ViewGroup) ((ViewGroup) view.getParent()).removeView(view);
            view.destroy();
            webView = null;
            if (destroyed) return true;
            makeWebView();
            long now = SystemClock.uptimeMillis();
            if (!currentUrl.isEmpty() && now - lastRendererReload > RENDERER_RETRY_MILLIS) {
                lastRendererReload = now;
                pageShown = false;
                webView.loadUrl(currentUrl);
            }
            return true;
        }

        @Override
        public void onPageCommitVisible(WebView view, String url) {
            remoteLoad = false;
            pageShown = true;
            view.evaluateJavascript(EDIT_SCRIPT, null);
        }

        @Override
        public void onPageFinished(WebView view, String url) {
            remoteLoad = false;
            pageShown = true;
            view.evaluateJavascript(EDIT_SCRIPT, null);
            Log.i(TAG, "Page shown: " + url + (surfaceHardware ? " (GPU)" : " (software)"));
        }

        @Override
        public void doUpdateVisitedHistory(WebView view, String url, boolean isReload) {
            if (isReload || url == null) return;
            currentUrl = url;
            navigationSerial++;
        }
    }

    private final class TvChrome extends WebChromeClient {
        @Override
        public void onReceivedTitle(WebView view, String text) {
            title = text != null ? text : "";
        }

        // A page's own fullscreen button (YouTube's): the WebView gives us a view that shows the page from now on. It stays in the
        // hidden host, drawn into the TV's picture and touched in the WebView's place; the game makes its picture fill the screen.
        @Override
        public void onShowCustomView(View view, CustomViewCallback callback) {
            if (fullView != null || host == null) {
                callback.onCustomViewHidden();
                return;
            }
            fullView = view;
            fullCallback = callback;
            host.addView(view, new FrameLayout.LayoutParams(width, height));
            view.measure(View.MeasureSpec.makeMeasureSpec(width, View.MeasureSpec.EXACTLY), View.MeasureSpec.makeMeasureSpec(height, View.MeasureSpec.EXACTLY));
            view.layout(0, 0, width, height);
            fullscreen = true;
            Log.i(TAG, "Page went fullscreen");
        }

        @Override
        public void onHideCustomView() {
            hideFull();
            Log.i(TAG, "Page left fullscreen");
        }

        /**
         * A new tab or window. With the blocker on, one the page opens by itself never opens, and one from a tap opens
         * in place only when it's on the same site. A throwaway view catches where it was going, then goes away.
         */
        @Override
        public boolean onCreateWindow(WebView view, boolean isDialog, boolean isUserGesture, Message resultMsg) {
            if (blockPopups && !isUserGesture) {
                block("pop-up", "(opened by the page)");
                return false;
            }
            final String from = pageHost();
            final WebView probe = new WebView(activity);
            final boolean[] decided = { false };
            final Runnable giveUp = () -> {
                if (decided[0]) return;
                decided[0] = true;
                block("pop-up", "(no address)");
                probe.destroy();
            };
            probe.setWebViewClient(new WebViewClient() {
                private void decide(WebView v, Uri target) {
                    if (decided[0]) return;
                    decided[0] = true;
                    ui.removeCallbacks(giveUp);
                    v.stopLoading();
                    ui.post(v::destroy);
                    boolean web = target != null && HangoutTvSites.webScheme(target.getScheme());
                    if (web && (!blockPopups || HangoutTvSites.sameSite(from, target.getHost()))) {
                        if (webView != null) webView.loadUrl(target.toString());
                    } else block("new tab", String.valueOf(target));
                }

                @Override
                public boolean shouldOverrideUrlLoading(WebView v, WebResourceRequest request) {
                    decide(v, request.getUrl());
                    return true;
                }

                @Override
                public void onPageStarted(WebView v, String url, android.graphics.Bitmap favicon) {
                    if (url != null && !"about:blank".equals(url)) decide(v, Uri.parse(url));
                }
            });
            WebView.WebViewTransport transport = (WebView.WebViewTransport) resultMsg.obj;
            transport.setWebView(probe);
            resultMsg.sendToTarget();
            ui.postDelayed(giveUp, POPUP_PROBE_MILLIS);
            return true;
        }

        // Alert / confirm / prompt loops are a favourite of pop-up pages; with the blocker on they're answered "no".
        @Override
        public boolean onJsAlert(WebView view, String url, String message, JsResult result) {
            if (!blockPopups) return false;
            block("alert", url);
            result.cancel();
            return true;
        }

        @Override
        public boolean onJsConfirm(WebView view, String url, String message, JsResult result) {
            if (!blockPopups) return false;
            block("confirm box", url);
            result.cancel();
            return true;
        }

        @Override
        public boolean onJsPrompt(WebView view, String url, String message, String defaultValue, JsPromptResult result) {
            if (!blockPopups) return false;
            block("prompt box", url);
            result.cancel();
            return true;
        }

        // "Are you sure you want to leave?" never traps the TV on a page.
        @Override
        public boolean onJsBeforeUnload(WebView view, String url, String message, JsResult result) {
            result.confirm();
            return true;
        }

        // The TV never shares a camera, microphone, location or notifications, whatever a page asks.
        @Override
        public void onPermissionRequest(PermissionRequest request) {
            request.deny();
        }

        @Override
        public void onGeolocationPermissionsShowPrompt(String origin, GeolocationPermissions.Callback callback) {
            callback.invoke(origin, false, false);
        }
    }

    // ------------------------------------------------------------------ called from Unity's thread

    /** The RGBA pixels, top row first. Read only between beginFrame() returning true and endFrame(). */
    public ByteBuffer frameBuffer() { return frame; }

    /** True (and the buffer locked) when there is a picture Unity hasn't uploaded yet; then call endFrame(). */
    public boolean beginFrame() {
        frameLock.lock();
        if (frameSerial == readSerial) {
            frameLock.unlock();
            return false;
        }
        readSerial = frameSerial;
        return true;
    }

    public void endFrame() {
        if (frameLock.isHeldByCurrentThread()) frameLock.unlock();
    }

    public String currentUrl() { return currentUrl; }
    public String title() { return title; }
    public int navigationSerial() { return navigationSerial; }
    /** What the sync script last reported: the video's position in seconds, or -1 no video, -2 live, -3 embedded player. */
    public double mediaTime() { return mediaTime; }
    /** True while the GPU draws the picture; false once in software (by choice, or after a failed or black GPU picture). */
    public boolean hardwareRendering() { return surfaceHardware; }
    public int framesPerSecond() { return framesPerSecond; }
    /** False from a remote load until that page first shows (the TV says LOADING meanwhile). */
    public boolean pageShown() { return pageShown; }
    /** How many pop-ups, new tabs, site jumps, dialogs, app links and downloads were stopped, and what the last one was. */
    public int blockedCount() { return blocked; }
    public String lastBlocked() { return lastBlocked; }

    public void setPopupBlocking(boolean on) {
        if (blockPopups != on) Log.i(TAG, "Pop-up blocker " + (on ? "on" : "off"));
        blockPopups = on;
    }

    /** PICTURE_AUTO or PICTURE_COMPATIBLE. Going back to auto gives the GPU another try. */
    public void setPictureMode(int mode) {
        int next = mode == PICTURE_COMPATIBLE ? PICTURE_COMPATIBLE : PICTURE_AUTO;
        if (next == pictureMode) return;
        pictureMode = next;
        if (next == PICTURE_AUTO) hardware = true;
    }

    public void loadUrl(final String url) {
        // The room's address comes from the host. Unity checks it too, but a javascript: or home-network address must never run
        // here even if a host's build skipped that, so the phone checks it once more itself.
        if (!HangoutTvSites.roomAddress(url)) {
            Log.w(TAG, "Refused a room address that isn't a public web page");
            return;
        }
        ui.post(() -> {
            if (destroyed || webView == null) return;
            remoteLoad = true;
            pageShown = false;
            webView.loadUrl(HangoutTvSites.upgraded(url));
        });
    }

    public void goBack() {
        ui.post(() -> {
            if (!destroyed && webView != null && webView.canGoBack()) webView.goBack();
        });
    }

    /** Runs a script in the page. A numeric result is kept as the media time (the sync script returns it). */
    public void evaluate(final String script) {
        ui.post(() -> {
            if (destroyed || webView == null) return;
            webView.evaluateJavascript(script, value -> {
                try {
                    mediaTime = value == null || "null".equals(value) ? -1 : Double.parseDouble(value);
                } catch (NumberFormatException e) {
                    mediaTime = -1;
                }
            });
        });
    }

    /** Runs a script in the page and ignores what it returns (typing; the sync script's number is the other kind, see evaluate). */
    public void run(final String script) {
        ui.post(() -> {
            if (destroyed || webView == null) return;
            webView.evaluateJavascript(script, null);
        });
    }

    /** Counts up each time the player taps a text box on the page; editHint / editValue describe that box. */
    public int editSerial() { return editSerial; }
    public String editHint() { return editHint; }
    public String editValue() { return editValue; }

    /**
     * A touch on the TV screen page: action is MotionEvent.ACTION_DOWN / MOVE / UP / CANCEL, u and v the point across
     * and down the picture (0..1, from the top left).
     */
    public void touch(final int action, final float u, final float v) {
        ui.post(() -> {
            if (destroyed || webView == null) return;
            long now = SystemClock.uptimeMillis();
            if (action == MotionEvent.ACTION_DOWN) touchDownTime = now;
            float x = Math.max(0f, Math.min(1f, u)) * width, y = Math.max(0f, Math.min(1f, v)) * height;
            MotionEvent event = MotionEvent.obtain(touchDownTime, now, action, x, y, 0);
            event.setSource(InputDevice.SOURCE_TOUCHSCREEN);
            pageView().dispatchTouchEvent(event);
            event.recycle();
        });
    }

    /**
     * The mouse wheel over a point on the page (u, v as in touch). dx and dy are in wheel notches, positive for right / down. The
     * page element under the point scrolls (so inner scrollers work, not only the whole page); a page that ignores wheel events
     * is scrolled as a whole instead.
     */
    public void scroll(final float u, final float v, final float dx, final float dy) {
        ui.post(() -> {
            if (destroyed || webView == null) return;
            long now = SystemClock.uptimeMillis();
            MotionEvent.PointerProperties props = new MotionEvent.PointerProperties();
            props.id = 0;
            props.toolType = MotionEvent.TOOL_TYPE_MOUSE;
            MotionEvent.PointerCoords coords = new MotionEvent.PointerCoords();
            coords.x = Math.max(0f, Math.min(1f, u)) * width;
            coords.y = Math.max(0f, Math.min(1f, v)) * height;
            coords.setAxisValue(MotionEvent.AXIS_VSCROLL, -dy);   // a positive wheel value scrolls up
            coords.setAxisValue(MotionEvent.AXIS_HSCROLL, dx);
            MotionEvent event = MotionEvent.obtain(now, now, MotionEvent.ACTION_SCROLL, 1,
                new MotionEvent.PointerProperties[] { props }, new MotionEvent.PointerCoords[] { coords },
                0, 0, 1f, 1f, 0, 0, InputDevice.SOURCE_MOUSE, 0);
            boolean handled = pageView().dispatchGenericMotionEvent(event);
            event.recycle();
            if (!handled) webView.scrollBy(Math.round(dx * 80f), Math.round(dy * 80f));
        });
    }

    /** The mouse pointer moving over the page (hover effects, menus that open on hover). */
    public void hover(final float u, final float v) {
        ui.post(() -> {
            if (destroyed || webView == null) return;
            long now = SystemClock.uptimeMillis();
            float x = Math.max(0f, Math.min(1f, u)) * width, y = Math.max(0f, Math.min(1f, v)) * height;
            MotionEvent event = MotionEvent.obtain(now, now, MotionEvent.ACTION_HOVER_MOVE, x, y, 0);
            event.setSource(InputDevice.SOURCE_MOUSE);
            pageView().dispatchGenericMotionEvent(event);
            event.recycle();
        });
    }

    /** True while the page itself is fullscreen (its own button): the game makes the picture fill the phone. */
    public boolean isFullscreen() { return fullscreen; }

    /** Leave the page's fullscreen, as its own button would. */
    public void exitFullscreen() {
        ui.post(() -> {
            if (destroyed || fullCallback == null) return;
            WebChromeClient.CustomViewCallback callback = fullCallback;
            hideFull();
            callback.onCustomViewHidden();
        });
    }

    public void reload() {
        ui.post(() -> {
            if (!destroyed && webView != null) webView.reload();
        });
    }

    public void goForward() {
        ui.post(() -> {
            if (!destroyed && webView != null && webView.canGoForward()) webView.goForward();
        });
    }

    /** Frames drawn per second (1 to 60): the game asks for more while a video plays and fewer on a still page. */
    public void setFrameRate(int fps) {
        frameIntervalNanos = 1_000_000_000L / Math.max(1, Math.min(60, fps));
    }

    /** Stop drawing (nobody near the TV) without stopping the page, so its sound and video carry on. */
    public void setRendering(boolean on) { rendering = on; }

    /** The game went to the background: pause the page with it. */
    public void pause() {
        ui.post(() -> {
            if (destroyed || webView == null) return;
            webView.onPause();
        });
    }

    public void resume() {
        ui.post(() -> {
            if (destroyed || webView == null) return;
            webView.onResume();
        });
    }

    public void destroy() {
        destroyed = true;
        ui.post(() -> {
            Choreographer.getInstance().removeFrameCallback(tick);
            hideFull();
            if (webView != null) {
                webView.stopLoading();
                webView.loadUrl("about:blank");
                if (host != null && host.getParent() instanceof ViewGroup) ((ViewGroup) host.getParent()).removeView(host);
                // Nothing a page stored outlives the browser: cookies, site storage, cache, history and form data.
                webView.clearCache(true);
                webView.clearHistory();
                webView.clearFormData();
                wipeBrowsingData();
                webView.destroy();
                webView = null;
            }
            retire(reader, surface);
            reader = null;
            surface = null;
            if (readerThread != null) {
                readerThread.quitSafely();
                readerThread = null;
            }
        });
    }
}
