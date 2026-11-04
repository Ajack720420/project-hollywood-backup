package com.projecthollywood.hangout;

import android.app.Activity;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.PixelFormat;
import android.hardware.HardwareBuffer;
import android.media.Image;
import android.media.ImageReader;
import android.os.Build;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.Looper;
import android.os.SystemClock;
import android.view.Choreographer;
import android.view.InputDevice;
import android.view.MotionEvent;
import android.view.Surface;
import android.view.View;
import android.view.ViewGroup;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceRequest;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.FrameLayout;

import java.nio.ByteBuffer;
import java.util.concurrent.locks.ReentrantLock;

/**
 * The hangout TV's browser (HangoutTvBrowser.cs on the Unity side): a real Android WebView that never appears on the
 * phone's screen. It sits behind the game, attached to the window so pages, timers and video run normally, and each
 * frame it is drawn with a hardware canvas into an ImageReader. Those pixels are copied into a direct buffer that Unity
 * uploads into the TV screen's texture. Touches from the TV screen page are sent to the WebView as ordinary touch
 * events. Everything that touches the WebView runs on the UI thread; the game thread only reads the frame buffer and
 * the volatile fields.
 */
public final class HangoutTv {
    private final Activity activity;
    private final int width, height;
    private final long frameIntervalNanos;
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

    private WebView webView;
    private FrameLayout host;
    private ImageReader reader;
    private Surface surface;
    private HandlerThread readerThread;
    private long lastDrawNanos, touchDownTime;

    private final Choreographer.FrameCallback tick = new Choreographer.FrameCallback() {
        @Override
        public void doFrame(long frameTimeNanos) {
            if (destroyed) return;
            if (rendering && frameTimeNanos - lastDrawNanos >= frameIntervalNanos) {
                lastDrawNanos = frameTimeNanos;
                draw();
            }
            Choreographer.getInstance().postFrameCallback(this);
        }
    };

    /** Called from Unity (any thread). The WebView itself is built on the UI thread right after. */
    public static HangoutTv create(Activity activity, int width, int height, int fps) {
        return new HangoutTv(activity, width, height, fps);
    }

    private HangoutTv(Activity activity, int width, int height, int fps) {
        this.activity = activity;
        this.width = width;
        this.height = height;
        this.frameIntervalNanos = 1_000_000_000L / Math.max(1, Math.min(60, fps));
        this.frame = ByteBuffer.allocateDirect(width * height * 4);
        ui.post(this::build);
    }

    private void build() {
        if (destroyed) return;
        webView = new WebView(activity);
        WebSettings settings = webView.getSettings();
        settings.setJavaScriptEnabled(true);
        settings.setDomStorageEnabled(true);
        settings.setMediaPlaybackRequiresUserGesture(false);
        settings.setAllowFileAccess(false);
        settings.setAllowContentAccess(false);
        settings.setSupportMultipleWindows(false);
        settings.setJavaScriptCanOpenWindowsAutomatically(false);
        settings.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
        webView.setBackgroundColor(Color.BLACK);
        webView.setWebViewClient(new WebViewClient() {
            // Only web pages: no app links, intents, store pages, files or phone numbers leave the TV.
            @Override
            public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                String scheme = request.getUrl().getScheme();
                return !"https".equalsIgnoreCase(scheme) && !"http".equalsIgnoreCase(scheme);
            }

            @Override
            public void doUpdateVisitedHistory(WebView view, String url, boolean isReload) {
                if (isReload || url == null) return;
                currentUrl = url;
                navigationSerial++;
            }
        });
        webView.setWebChromeClient(new WebChromeClient() {
            @Override
            public void onReceivedTitle(WebView view, String text) {
                title = text != null ? text : "";
            }

            // A page's own fullscreen button would take over the phone's screen: the TV is the fullscreen.
            @Override
            public void onShowCustomView(View view, CustomViewCallback callback) {
                callback.onCustomViewHidden();
            }
        });

        // Attached to the window behind the game, but it never draws itself there and never takes a real touch.
        host = new FrameLayout(activity) {
            @Override
            protected void dispatchDraw(Canvas canvas) { }

            @Override
            public boolean dispatchTouchEvent(MotionEvent event) { return false; }
        };
        host.setFocusable(false);
        host.setClickable(false);
        host.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO_HIDE_DESCENDANTS);
        host.addView(webView, new FrameLayout.LayoutParams(width, height));
        ViewGroup content = activity.findViewById(android.R.id.content);
        content.addView(host, 0, new FrameLayout.LayoutParams(width, height));

        reader = Build.VERSION.SDK_INT >= 29
            ? ImageReader.newInstance(width, height, PixelFormat.RGBA_8888, 2,
                HardwareBuffer.USAGE_CPU_READ_OFTEN | HardwareBuffer.USAGE_GPU_COLOR_OUTPUT)
            : ImageReader.newInstance(width, height, PixelFormat.RGBA_8888, 2);
        readerThread = new HandlerThread("HangoutTvFrames");
        readerThread.start();
        reader.setOnImageAvailableListener(this::copyFrame, new Handler(readerThread.getLooper()));
        surface = reader.getSurface();
        Choreographer.getInstance().postFrameCallback(tick);
    }

    // UI thread: draw the page into the reader's surface. A hardware canvas draws video too; if this phone can't give
    // one, a software canvas still shows pages (video may stay black).
    private void draw() {
        if (webView == null || surface == null || !surface.isValid()) return;
        Canvas canvas = null;
        try {
            if (hardware) {
                try {
                    canvas = surface.lockHardwareCanvas();
                } catch (RuntimeException e) {
                    hardware = false;
                }
            }
            if (canvas == null) canvas = surface.lockCanvas(null);
            canvas.drawColor(Color.BLACK);
            webView.draw(canvas);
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
            if (!frameLock.tryLock()) return;   // the game is uploading the last one; this frame is dropped
            try {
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
            } finally {
                frameLock.unlock();
            }
        } finally {
            image.close();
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
    /** The page's video position in seconds, as last reported by evaluate(); -1 when it has no video. */
    public double mediaTime() { return mediaTime; }
    public boolean hardwareRendering() { return hardware; }

    public void loadUrl(final String url) {
        ui.post(() -> {
            if (destroyed || webView == null) return;
            webView.loadUrl(url);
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
            webView.dispatchTouchEvent(event);
            event.recycle();
        });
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
            if (webView != null) {
                webView.stopLoading();
                webView.loadUrl("about:blank");
                if (host != null && host.getParent() instanceof ViewGroup) ((ViewGroup) host.getParent()).removeView(host);
                webView.destroy();
                webView = null;
            }
            if (reader != null) {
                reader.setOnImageAvailableListener(null, null);
                reader.close();
                reader = null;
            }
            if (surface != null) {
                surface.release();
                surface = null;
            }
            if (readerThread != null) {
                readerThread.quitSafely();
                readerThread = null;
            }
        });
    }
}
