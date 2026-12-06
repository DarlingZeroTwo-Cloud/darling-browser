package com.darling.browser;

import android.app.Activity;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.os.Handler;
import android.os.Looper;
import android.view.MotionEvent;
import android.view.View;
import android.webkit.CookieManager;
import android.webkit.WebChromeClient;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;

import com.unity3d.player.UnityPlayer;

// An offscreen Android WebView that renders web pages into a byte buffer Unity can turn into a
// texture, so a web page can be shown on a virtual window inside the stereo view. Unity calls the
// static methods here through AndroidJavaClass; everything that touches the WebView runs on the
// main (UI) thread via a Handler, because WebView is not thread-safe.
//
// Frames are produced on demand: Unity calls getFrameRgba() at whatever rate it wants (a browser
// does not need 60 Hz), and that call renders the current page into a bitmap and copies it out as
// RGBA. Input is injected back the other way: Unity maps where the user is looking or touching on
// the virtual window to a point in the page and calls injectMotionEvent.
public class DarlingBrowser
{
    static WebView webView;
    static Bitmap bitmap;
    static Canvas canvas;
    static Handler mainHandler;
    static int width = 1024;
    static int height = 1024;
    static int contentHeight = 0;
    static String currentUrl = "";
    static String pageTitle = "";
    static boolean isLoading;
    static int loadProgress;
    static boolean canGoBackFlag;
    static boolean canGoForwardFlag;
    static boolean pageFinished = true;
    static String lastConsoleMessage = "";

    // The WebView must be created on the UI thread, so this is called once from Unity with the
    // activity Unity hands out through UnityPlayer.currentActivity.
    public static void Create(final int w, final int h)
    {
        width = w;
        height = h;
        final Activity activity = UnityPlayer.currentActivity;
        mainHandler = new Handler(Looper.getMainLooper());
        mainHandler.post(new Runnable()
        {
            public void run()
            {
                webView = new WebView(activity);
                WebSettings settings = webView.getSettings();
                settings.setJavaScriptEnabled(true);
                settings.setDomStorageEnabled(true);
                settings.setDatabaseEnabled(true);
                settings.setLoadWithOverviewMode(true);
                settings.setUseWideViewPort(true);
                settings.setBuiltInZoomControls(false);
                settings.setSupportZoom(false);
                settings.setMediaPlaybackRequiresUserGesture(false);
                settings.setCacheMode(WebSettings.LOAD_DEFAULT);
                // A desktop-ish user agent keeps sites from serving their bare mobile layouts,
                // which read better on a big virtual window.
                settings.setUserAgentString(settings.getUserAgentString() + " Desktop/VR");

                webView.setWebViewClient(new WebViewClient()
                {
                    public boolean shouldOverrideUrlLoading(WebView view, String url)
                    {
                        currentUrl = url;
                        return false;
                    }

                    public void onPageStarted(WebView view, String url, android.graphics.Bitmap favicon)
                    {
                        currentUrl = url;
                        isLoading = true;
                        pageFinished = false;
                    }

                    public void onPageFinished(WebView view, String url)
                    {
                        currentUrl = url;
                        isLoading = false;
                        pageFinished = true;
                        updateNav();
                    }
                });

                webView.setWebChromeClient(new WebChromeClient()
                {
                    public void onProgressChanged(WebView view, int newProgress)
                    {
                        loadProgress = newProgress;
                    }

                    public void onReceivedTitle(WebView view, String title)
                    {
                        pageTitle = title;
                    }

                    public boolean onConsoleMessage(android.webkit.ConsoleMessage message)
                    {
                        lastConsoleMessage = message.message();
                        return true;
                    }
                });

                CookieManager.getInstance().setAcceptCookie(true);
                CookieManager.getInstance().setAcceptThirdPartyCookies(webView, true);

                // Lay the WebView out at the fixed size without attaching it to a window, so
                // draw(Canvas) renders the full page rather than an empty view.
                webView.measure(View.MeasureSpec.makeMeasureSpec(width, View.MeasureSpec.EXACTLY),
                                View.MeasureSpec.makeMeasureSpec(height, View.MeasureSpec.EXACTLY));
                webView.layout(0, 0, width, height);
                bitmap = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888);
                canvas = new Canvas(bitmap);
                contentHeight = height;
                updateNav();
            }
        });
    }

    static void updateNav()
    {
        if (webView == null) return;
        canGoBackFlag = webView.canGoBack();
        canGoForwardFlag = webView.canGoForward();
        contentHeight = (int)(webView.getContentHeight() * webView.getScale());
        if (contentHeight <= 0) contentHeight = height;
    }

    public static void Destroy()
    {
        if (mainHandler == null) return;
        mainHandler.post(new Runnable()
        {
            public void run()
            {
                if (webView != null)
                {
                    webView.destroy();
                    webView = null;
                }
                if (bitmap != null)
                {
                    bitmap.recycle();
                    bitmap = null;
                }
            }
        });
    }

    public static void LoadUrl(final String url)
    {
        final String target = normalizeUrl(url);
        mainHandler.post(new Runnable()
        {
            public void run()
            {
                if (webView == null) return;
                isLoading = true;
                pageFinished = false;
                webView.loadUrl(target);
            }
        });
    }

    public static void GoBack()
    {
        mainHandler.post(new Runnable()
        {
            public void run()
            {
                if (webView != null && webView.canGoBack()) webView.goBack();
            }
        });
    }

    public static void GoForward()
    {
        mainHandler.post(new Runnable()
        {
            public void run()
            {
                if (webView != null && webView.canGoForward()) webView.goForward();
            }
        });
    }

    public static void Reload()
    {
        mainHandler.post(new Runnable()
        {
            public void run()
            {
                if (webView != null) webView.reload();
            }
        });
    }

    public static void Stop()
    {
        mainHandler.post(new Runnable()
        {
            public void run()
            {
                if (webView != null) webView.stopLoading();
            }
        });
    }

    // Scrolls the page by a fraction of its height. dy is in Unity window pixels; it is converted to
    // page pixels so scrolling speed does not depend on how big the virtual window is drawn.
    public static void ScrollBy(final int dx, final int dy)
    {
        mainHandler.post(new Runnable()
        {
            public void run()
            {
                if (webView == null) return;
                float scale = width > 0 ? (float)webView.getWidth() / width : 1f;
                if (scale <= 0) scale = 1f;
                webView.scrollBy((int)(dx * scale), (int)(dy * scale));
            }
        });
    }

    // Injects a touch at page coordinates. action is a MotionEvent ACTION_* constant. Unity sends
    // the point in its own window space; Unity converts that to page pixels before calling.
    public static void InjectMotionEvent(final int action, final float x, final float y, final long timeMs)
    {
        mainHandler.post(new Runnable()
        {
            public void run()
            {
                if (webView == null) return;
                // The WebView's own coordinate space is its laid-out size, which equals width/height.
                MotionEvent event = MotionEvent.obtain(timeMs, timeMs, action, x, y, 0);
                webView.dispatchTouchEvent(event);
                event.recycle();
            }
        });
    }

    // Renders the current page and returns it as RGBA bytes, row-major, top to bottom. The array is
    // exactly width * height * 4 bytes. Returns an empty array before the WebView exists.
    public static byte[] GetFrameRgba()
    {
        if (webView == null || bitmap == null) return new byte[0];
        final Object lockObj = new Object();
        final boolean[] done = { false };
        mainHandler.post(new Runnable()
        {
            public void run()
            {
                try
                {
                    canvas.drawColor(android.graphics.Color.WHITE);
                    webView.draw(canvas);
                    updateNav();
                }
                catch (Exception e)
                {
                    lastConsoleMessage = "draw failed: " + e.getMessage();
                }
                synchronized (lockObj) { done[0] = true; lockObj.notifyAll(); }
            }
        });
        synchronized (lockObj)
        {
            long deadline = android.os.SystemClock.uptimeMillis() + 200;
            while (!done[0])
            {
                try { lockObj.wait(250); }
                catch (InterruptedException e) { break; }
                if (android.os.SystemClock.uptimeMillis() > deadline) break;
            }
        }
        if (bitmap == null) return new byte[0];
        java.nio.ByteBuffer buffer = java.nio.ByteBuffer.allocate(width * height * 4);
        bitmap.copyPixelsToBuffer(buffer);
        // copyPixelsToBuffer writes BGRA (Android's ARGB_8888 is really RGBA in memory as R,G,B,A
        // when read little-endian, but Bitmap config ARGB_8888 packs as R,G,B,A bytes). Swap to RGBA.
        byte[] bgra = buffer.array();
        byte[] rgba = new byte[bgra.length];
        for (int p = 0; p < bgra.length; p += 4)
        {
            rgba[p]     = bgra[p + 2];
            rgba[p + 1] = bgra[p + 1];
            rgba[p + 2] = bgra[p];
            rgba[p + 3] = bgra[p + 3];
        }
        return rgba;
    }

    public static int GetWidth() { return width; }
    public static int GetHeight() { return height; }
    public static int GetContentHeight() { return contentHeight; }
    public static String GetCurrentUrl() { return currentUrl; }
    public static String GetPageTitle() { return pageTitle; }
    public static boolean IsLoading() { return isLoading; }
    public static int GetLoadProgress() { return loadProgress; }
    public static boolean CanGoBack() { return canGoBackFlag; }
    public static boolean CanGoForward() { return canGoForwardFlag; }
    public static boolean IsPageFinished() { return pageFinished; }
    public static String GetLastError() { return lastConsoleMessage; }

    static String normalizeUrl(String input)
    {
        if (input == null || input.isEmpty()) return "about:blank";
        String trimmed = input.trim();
        if (trimmed.contains("://") || trimmed.startsWith("about:") || trimmed.startsWith("data:"))
            return trimmed;
        // Bare text the user typed: treat a single word as a search, anything with a dot as a host.
        if (trimmed.contains(".") && !trimmed.contains(" "))
            return "https://" + trimmed;
        return "https://www.bing.com/search?q=" + android.net.Uri.encode(trimmed);
    }
}
