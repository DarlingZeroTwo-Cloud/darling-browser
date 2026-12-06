using System;
using UnityEngine;

namespace CardboardXR.Browser
{
    // Unity-side wrapper around the offscreen Android WebView (Plugins/Android/DarlingBrowser.java).
    // Owns the texture the page is rendered into and talks to the Java plugin through AndroidJavaClass.
    //
    // The page is re-rendered on demand at RefreshRate, not every frame: a browser does not need the
    // full refresh rate, and each frame costs a full render plus a copy across the JNI boundary. Input
    // goes the other way: TouchToPage converts a point in this panel's local space to page pixels and
    // injects it as an Android touch, so taps and drags on the virtual window drive the real page.
    public class DarlingBrowserView : MonoBehaviour
    {
        [Tooltip("WebView surface size in pixels. Larger is sharper but costs more per frame.")]
        [SerializeField] Vector2Int surfaceSize = new(1024, 768);
        [Tooltip("How many times a second the page is re-rendered into the texture.")]
        [SerializeField, Range(1f, 60f)] float refreshRate = 20f;
        [Tooltip("Start page loaded when the view is created.")]
        [SerializeField] string startUrl = "https://www.baidu.com";

        // Fires when the page finishes loading, with the page title.
        public event Action<string> PageFinished;
        public event Action<int> ProgressChanged;
        public event Action<string> UrlChanged;

        Texture2D texture;
        AndroidJavaObject browser;
        bool created;
        float nextRefresh;
        string lastNotifiedUrl = "";

        public Texture2D Texture => texture;
        public int SurfaceWidth => surfaceSize.x;
        public int SurfaceHeight => surfaceSize.y;
        public bool IsAvailable => created && browser != null;

        // Whether the current page is still loading, for the toolbar's progress state.
        public bool IsLoading
        {
            get
            {
                if (!IsAvailable) return false;
                try { return browser.CallStatic<bool>("IsLoading"); }
                catch { return false; }
            }
        }

        void Start()
        {
            CreateSurface();
        }

        void CreateSurface()
        {
            if (created) return;
            try
            {
                var plugin = new AndroidJavaClass("com.darling.browser.DarlingBrowser");
                plugin.CallStatic("Create", surfaceSize.x, surfaceSize.y);
                browser = plugin;
                created = true;

                texture = new Texture2D(surfaceSize.x, surfaceSize.y, TextureFormat.RGBA32, false);
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Bilinear;

                // Give the page a moment to exist, then load the start page.
                Invoke(nameof(LoadStart), 0.5f);
            }
            catch (Exception e)
            {
                Debug.LogError($"[Browser] Failed to create the WebView: {e.Message}");
                created = false;
            }
        }

        void LoadStart()
        {
            if (!string.IsNullOrEmpty(startUrl))
                LoadUrl(startUrl);
        }

        void Update()
        {
            if (!created || browser == null) return;

            // Re-render the page into the texture at RefreshRate.
            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + 1f / refreshRate;
                RefreshTexture();
                PollNavigation();
            }
        }

        void RefreshTexture()
        {
            try
            {
                byte[] rgba = browser.CallStatic<byte[]>("GetFrameRgba");
                if (rgba == null || rgba.Length != surfaceSize.x * surfaceSize.y * 4)
                    return;
                texture.LoadRawTextureData(rgba);
                texture.Apply(false, false);
            }
            catch (Exception e)
            {
                // The plugin throws if the activity is gone (app backgrounded); drop to a stopped state.
                Debug.LogWarning($"[Browser] Frame fetch failed: {e.Message}");
            }
        }

        void PollNavigation()
        {
            try
            {
                string url = browser.CallStatic<string>("GetCurrentUrl");
                if (!string.IsNullOrEmpty(url) && url != lastNotifiedUrl)
                {
                    lastNotifiedUrl = url;
                    UrlChanged?.Invoke(url);
                }
                int progress = browser.CallStatic<int>("GetLoadProgress");
                ProgressChanged?.Invoke(progress);
                if (browser.CallStatic<bool>("IsPageFinished"))
                {
                    string title = browser.CallStatic<string>("GetPageTitle");
                    if (!string.IsNullOrEmpty(title)) PageFinished?.Invoke(title);
                }
            }
            catch { /* navigation polling is best-effort */ }
        }

        void OnDestroy()
        {
            if (browser != null)
            {
                try { browser.CallStatic("Destroy"); } catch { }
                browser.Dispose();
                browser = null;
            }
            created = false;
        }

        // --- Navigation API used by the browser UI ---

        public void LoadUrl(string url)
        {
            if (!IsAvailable) return;
            try { browser.CallStatic("LoadUrl", url); } catch (Exception e) { Debug.LogWarning(e.Message); }
        }

        public void GoBack()
        {
            if (!IsAvailable) return;
            try { browser.CallStatic("GoBack"); } catch { }
        }

        public void GoForward()
        {
            if (!IsAvailable) return;
            try { browser.CallStatic("GoForward"); } catch { }
        }

        public void Reload()
        {
            if (!IsAvailable) return;
            try { browser.CallStatic("Reload"); } catch { }
        }

        public void Stop()
        {
            if (!IsAvailable) return;
            try { browser.CallStatic("Stop"); } catch { }
        }

        public void ScrollBy(int dx, int dy)
        {
            if (!IsAvailable) return;
            try { browser.CallStatic("ScrollBy", dx, dy); } catch { }
        }

        public string GetCurrentUrl()
        {
            if (!IsAvailable) return "";
            try { return browser.CallStatic<string>("GetCurrentUrl"); } catch { return ""; }
        }

        public string GetPageTitle()
        {
            if (!IsAvailable) return "";
            try { return browser.CallStatic<string>("GetPageTitle"); } catch { return ""; }
        }

        // Injects an Android touch at page pixel coordinates. action is a MotionEvent ACTION_* value.
        public void InjectTouch(int action, float pageX, float pageY)
        {
            if (!IsAvailable) return;
            try
            {
                long now = (long)(Time.realtimeSinceStartup * 1000f);
                browser.CallStatic("InjectMotionEvent", action, pageX, pageY, now);
            }
            catch { }
        }

        // Converts a point in this panel's local space (0..1 across the surface) to page pixels.
        public Vector2 PanelPointToPage(Vector2 normalizedPoint)
        {
            return new Vector2(
                Mathf.Clamp01(normalizedPoint.x) * surfaceSize.x,
                (1f - Mathf.Clamp01(normalizedPoint.y)) * surfaceSize.y);
        }
    }
}
