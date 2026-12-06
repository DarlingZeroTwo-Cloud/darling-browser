using CardboardXR.Browser;
using UnityEngine.InputSystem;
using CardboardXR.Demos;
using CardboardXR.Hands;
using CardboardXR.Stereo;
using CardboardXR.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CardboardXR.Demos.Browser
{
    // Browser: a virtual window showing a live web page, with a Chinese toolbar. The window is a
    // Material panel carrying a RawImage of the offscreen WebView's texture (DarlingBrowserView); the
    // toolbar above it is Chinese Material UI. Touches and hand pinches on the window are turned into
    // Android touch events on the page, and a drag scrolls it.
    //
    // Runs in 3DoF: it needs no ARCore, no passthrough and no room scan, so it works on phones
    // without Google Play Services for AR. The head tracker's gyro fusion aims the window.
    public class BrowserDemo : Demo
    {
        // Window geometry, in dp (the panel is laid out in dp at its distance). The page is drawn
        // into a texture of m_SurfaceWidth x m_SurfaceHeight and stretched over the window.
        [SerializeField] int m_SurfaceWidth = 1280;
        [SerializeField] int m_SurfaceHeight = 800;
        [SerializeField] string m_StartUrl = "https://www.baidu.com";

        // Where the window sits and how big it is, in the head's frame.
        const float k_WindowDistance = 2.2f;
        const float k_WindowPitch = -6f;
        static readonly Vector2 k_WindowSize = new(900f, 560f);
        // Steps for the bottom bar's move and tilt buttons.
        const float k_DistanceStep = 0.25f;
        const float k_MoveStep = 0.06f;
        const float k_TiltStep = 5f;

        // The window's current placement, changed by the bottom bar.
        float m_Distance = k_WindowDistance;
        float m_HeightOffset;
        float m_Tilt;
        float m_Scale = 1f;

        DarlingBrowserView m_Browser;
        CoreServices m_Core;
        RectTransform m_Window;
        RawImage m_PageImage;
        RectTransform m_AddressBarRect;
        TMP_InputField m_AddressField;
        VRKeyboard m_Keyboard;
        M3Button m_Back;
        M3Button m_Forward;
        M3Button m_Reload;
        M3Button m_Home;
        TMP_Text m_Status;
        HandMeshView m_HandMesh;

        // Touch state for the page, so a drag scrolls and a tap clicks.
        bool m_PointerDown;
        Vector2 m_PointerPagePos;
        Vector2 m_PointerDownPos;
        Vector2 m_PointerDownScreen;
        float m_PointerDownTime;
        bool m_Moved;

        // A fast downward flick on the page reloads it (pull-to-refresh). These set how fast and how
        // far down a release has to be, in screen pixels and seconds, to count as a swipe and not a
        // scroll drag.
        const float k_SwipeDownMinPixels = 180f;
        const float k_SwipeDownMaxSeconds = 0.45f;
        const float k_SwipeDownStraightness = 1.6f; // |dy| must beat |dx| by this to read as "down".

        public override void OnDemoEnter(CoreServices core)
        {
            m_Core = core;
            m_Browser = GetComponent<DarlingBrowserView>();
            if (m_Browser == null)
                m_Browser = gameObject.AddComponent<DarlingBrowserView>();

            m_Browser.PageFinished += OnPageFinished;
            m_Browser.UrlChanged += OnUrlChanged;

            BuildWindow();
            BuildHandMesh();
            Debug.Log("[Browser] Entered");
        }

        public override void OnDemoExit(CoreServices core)
        {
            if (m_Browser != null)
            {
                m_Browser.PageFinished -= OnPageFinished;
                m_Browser.UrlChanged -= OnUrlChanged;
            }
            Debug.Log("[Browser] Exited");
        }

        // Builds the virtual window: a Material panel with the page texture filling it, and a Chinese
        // toolbar above the page.
        void BuildWindow()
        {
            m_Window = WorldUi.Panel("浏览器窗口", transform, k_WindowSize, k_WindowDistance, M3Theme.Surface);
            WorldUi.PlaceInFront(m_Window, m_Core.Head, k_WindowDistance, k_WindowPitch);

            // The page itself: a RawImage showing the WebView texture, filling the window below the
            // toolbar. It is the raycast target, so touches and gaze on it become page input.
            var pageRect = WorldUi.CreateGroup("页面", m_Window);
            pageRect.anchorMin = new Vector2(0f, 0f);
            pageRect.anchorMax = new Vector2(1f, 1f);
            pageRect.offsetMin = new Vector2(0f, 0f);
            pageRect.offsetMax = new Vector2(0f, -56f);

            m_PageImage = pageRect.gameObject.AddComponent<RawImage>();
            m_PageImage.texture = m_Browser.Texture;
            m_PageImage.raycastTarget = true;

            BuildToolbar();
            BuildBottomBar();
            BuildResizeArc();

            // The floating keyboard, built below the window and shown when the address bar is tapped.
            m_Keyboard = gameObject.AddComponent<VRKeyboard>();
            m_Keyboard.Build(m_Window, m_AddressField, () =>
            {
                var address = m_AddressField.text;
                if (!string.IsNullOrWhiteSpace(address))
                    m_Browser.LoadUrl(address);
            });
            // Tapping the address bar opens the floating keyboard instead of the system one.
            m_AddressField.onSelect.AddListener(_ => m_Keyboard.Show());

            m_Status = M3.Text("状态", m_Window, "正在加载…", M3Theme.Type.BodyMedium,
                new Vector2(0f, -20f), new Vector2(600f, 18f), M3Theme.OnSurfaceVariant);
        }

        // The bottom navigation bar: move the window nearer or farther, raise or lower it, and tilt
        // it. Each button nudges the window; the user can drag repeatedly to keep adjusting.
        void BuildBottomBar()
        {
            var bar = WorldUi.CreateGroup("下方导航条", m_Window);
            bar.anchorMin = new Vector2(0f, 0f);
            bar.anchorMax = new Vector2(1f, 0f);
            bar.offsetMin = new Vector2(0f, 0f);
            bar.offsetMax = new Vector2(0f, 48f);

            float x = -360f;
            M3.IconButton("拉远", bar, "zoom_out", M3Button.Variant.Text, new Vector2(x, 0f), () => MoveWindow(0f, 0f, k_DistanceStep));
            x += 56f;
            M3.IconButton("拉近", bar, "zoom_in", M3Button.Variant.Text, new Vector2(x, 0f), () => MoveWindow(0f, 0f, -k_DistanceStep));
            x += 72f;
            M3.IconButton("上移", bar, "arrow_upward", M3Button.Variant.Text, new Vector2(x, 0f), () => MoveWindow(0f, k_MoveStep, 0f));
            x += 56f;
            M3.IconButton("下移", bar, "arrow_downward", M3Button.Variant.Text, new Vector2(x, 0f), () => MoveWindow(0f, -k_MoveStep, 0f));
            x += 72f;
            M3.IconButton("上倾", bar, "rotate_left", M3Button.Variant.Text, new Vector2(x, 0f), () => TiltWindow(k_TiltStep));
            x += 56f;
            M3.IconButton("下倾", bar, "rotate_right", M3Button.Variant.Text, new Vector2(x, 0f), () => TiltWindow(-k_TiltStep));
        }

        // The bottom-right resize arc: a quarter-arc of size dots the user drags across to scale the
        // window. The dot under the pointer sets the size, so one drag sweeps from small to large.
        // Inner dots are smaller, outer dots larger, laid out along an arc in the window's corner.
        void BuildResizeArc()
        {
            var arc = WorldUi.CreateGroup("缩放弧", m_Window);
            arc.anchorMin = new Vector2(1f, 0f);
            arc.anchorMax = new Vector2(1f, 0f);
            arc.pivot = new Vector2(1f, 0f);
            arc.anchoredPosition = new Vector2(-24f, 56f);

            // Five dots along a quarter arc, from nearest (smallest) to farthest (largest).
            const int steps = 5;
            const float radius = 132f;
            const float startAngle = 90f;   // straight up from the corner
            const float sweep = 90f;        // to straight left, hugging the corner
            for (var i = 0; i < steps; i++)
            {
                var t = steps == 1 ? 0f : i / (float)(steps - 1);
                var angle = (startAngle - sweep * t) * Mathf.Deg2Rad;
                var dotPos = new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
                var target = 0.6f + 0.2f * i; // 0.6x .. 1.4x
                M3.Button($"缩放 {target:F1}x", arc, "·", M3Button.Variant.Tonal,
                    dotPos, () => ScaleWindow(target), null, 44f);
            }

            // A label so the control's purpose is clear at a glance.
            M3.Text("缩放标签", arc, "拖动调大小", M3Theme.Type.LabelLarge,
                new Vector2(-96f, 150f), new Vector2(150f, 20f), M3Theme.OnSurfaceVariant);
        }

        // Sets the window's size to a multiple of its base. The page texture stretches with it.
        void ScaleWindow(float scale)
        {
            m_Scale = Mathf.Clamp(scale, 0.5f, 1.8f);
            m_Window.localScale = Vector3.one * m_Scale;
            WorldUi.PlaceInFront(m_Window, m_Core.Head, m_Distance, k_WindowPitch + m_Tilt, 0f);
            m_Window.localPosition += Vector3.up * m_HeightOffset;
        }

        // Builds the 3DoF hand mesh: a PinchHandSource turns the rear-camera pinch sensor's landmarks
        // into 3D joints, and a HandMeshView draws them as a smooth mesh in front of the user. This is
        // what gives the browser a visible, skinned-looking hand without ARCore.
        void BuildHandMesh()
        {
            var pinchInput = m_Core.PinchInput;
            var sensor = pinchInput != null ? pinchInput.Sensor : null;
            if (sensor == null)
            {
                Debug.LogWarning("[Browser] No pinch sensor; hand mesh disabled");
                return;
            }
            var camera = m_Core.Head != null && m_Core.Head.GetComponent<Camera>() != null
                ? m_Core.Head.GetComponent<Camera>() : Camera.main;

            var source = gameObject.AddComponent<PinchHandSource>();
            source.Configure(sensor, camera);

            m_HandMesh = gameObject.AddComponent<HandMeshView>();
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            if (material.shader == null || !material.shader.isSupported)
                material = new Material(Shader.Find("Sprites/Default"));
            // URP's unlit colors by _BaseColor; the legacy fallback colors by _Color.
            var skin = new Color(1f, 0.82f, 0.66f, 0.85f); // A warm skin tone.
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", skin);
            else material.color = skin;
            m_HandMesh.Configure(source, m_Core.Passthrough, material);
        }

        // Moves the window nearer (+) or farther (-) and up (+) or down (-), and tilts it.
        void MoveWindow(float yaw, float up, float distance)
        {
            m_Distance = Mathf.Clamp(m_Distance + distance, 1f, 4f);
            m_HeightOffset = Mathf.Clamp(m_HeightOffset + up, -0.6f, 0.6f);
            WorldUi.PlaceInFront(m_Window, m_Core.Head, m_Distance, k_WindowPitch + m_Tilt, 0f);
            m_Window.localPosition += Vector3.up * m_HeightOffset;
        }

        void TiltWindow(float tilt)
        {
            m_Tilt = Mathf.Clamp(m_Tilt + tilt, -30f, 30f);
            WorldUi.PlaceInFront(m_Window, m_Core.Head, m_Distance, k_WindowPitch + m_Tilt, 0f);
        }

        // The Chinese toolbar across the top of the window: back, forward, refresh, home, and the
        // address bar.
        void BuildToolbar()
        {
            var toolbar = WorldUi.CreateGroup("工具栏", m_Window);
            toolbar.anchorMin = new Vector2(0f, 1f);
            toolbar.anchorMax = new Vector2(1f, 1f);
            toolbar.offsetMin = new Vector2(0f, -56f);
            toolbar.offsetMax = new Vector2(0f, 0f);

            float x = -420f;
            m_Back = M3.IconButton("后退", toolbar, "arrow_back", M3Button.Variant.Text, new Vector2(x, 0f), () =>
            {
                m_Browser.GoBack();
            });
            x += 48f;
            m_Forward = M3.IconButton("前进", toolbar, "arrow_forward", M3Button.Variant.Text, new Vector2(x, 0f), () =>
            {
                m_Browser.GoForward();
            });
            x += 48f;
            m_Reload = M3.IconButton("刷新", toolbar, "refresh", M3Button.Variant.Text, new Vector2(x, 0f), () =>
            {
                m_Browser.Reload();
            });
            x += 48f;
            m_Home = M3.IconButton("主页", toolbar, "home", M3Button.Variant.Text, new Vector2(x, 0f), () =>
            {
                m_Browser.LoadUrl(m_Browser.GetCurrentUrl().Length > 0 ? "https://www.baidu.com" : m_StartUrl);
            });

            // The address bar: a rounded field the user can type a URL or a search into.
            m_AddressBarRect = M3.Group("地址栏", toolbar, new Vector2(150f, 0f), new Vector2(500f, 40f));
            M3.Surface("地址栏背景", m_AddressBarRect, Vector2.zero, new Vector2(500f, 40f),
                M3Theme.SurfaceContainerHighest, M3Theme.k_ShapeFull);

            m_AddressField = CreateAddressField("地址输入", m_AddressBarRect, new Vector2(0f, 0f), new Vector2(480f, 36f));
            m_AddressField.text = m_Browser.GetCurrentUrl();
            m_AddressField.onEndEdit.AddListener(address =>
            {
                if (!string.IsNullOrWhiteSpace(address))
                    m_Browser.LoadUrl(address);
            });
        }

        // Builds a Material-style text field for the address bar. M3 has no input field, so this
        // assembles one from a transparent TextMeshProUGUI over the field's surface.
        TMP_InputField CreateAddressField(string name, RectTransform parent, Vector2 position, Vector2 size)
        {
            var rect = M3.Group(name, parent, position, size);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            var assets = M3Assets.Instance;
            if (assets != null && assets.Regular != null)
                text.font = assets.Regular;
            text.fontSize = 14f;
            text.color = M3Theme.OnSurface;
            text.alignment = TextAlignmentOptions.Left;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.raycastTarget = true;
            text.margin = new Vector4(16f, 0f, 16f, 0f);

            var field = rect.gameObject.AddComponent<TMP_InputField>();
            field.textComponent = text;
            field.targetGraphic = null;
            field.textViewport = rect;
            field.text = "";
            field.characterLimit = 512;
            // Read-only: the floating keyboard edits it, and a read-only field does not summon the
            // system keyboard that would cover the stereo view.
            field.readOnly = true;
            return field;
        }

        void OnPageFinished(string title)
        {
            if (m_Status != null)
                m_Status.text = title;
            if (m_AddressField != null && !m_Browser.IsLoading)
                m_AddressField.text = m_Browser.GetCurrentUrl();
        }

        void OnUrlChanged(string url)
        {
            if (m_AddressField != null)
                m_AddressField.text = url;
            if (m_Back != null) m_Back.Interactable = true;
            if (m_Forward != null) m_Forward.Interactable = true;
        }

        void Update()
        {
            if (m_Core == null || m_Browser == null || !m_Browser.IsAvailable)
                return;

            HandlePageInput();
        }

        // Turns touches on the page into Android touch events at the matching page pixel. A tap
        // clicks, a drag scrolls. Uses the Input System (the project's active input handling), not
        // the legacy UnityEngine.Input, which throws when the Input System package is active.
        void HandlePageInput()
        {
            var touchscreen = Touchscreen.current;
            if (touchscreen != null)
            {
                var primary = touchscreen.primaryTouch;
                if (!primary.press.isPressed)
                {
                    if (m_PointerDown)
                    {
                        // A fast downward flick reloads the page (pull-to-refresh), ahead of the tap
                        // and drag cases.
                        if (IsSwipeDown(primary.position.ReadValue()))
                        {
                            m_Browser.Reload();
                            m_PointerDown = false;
                            return;
                        }
                        // A tap (press and release without much movement) clicks the page.
                        if (!m_Moved && PagePointFromScreen(primary.position.ReadValue(), out var tapPoint))
                            m_Browser.InjectTouch(MotionEventActionUp, tapPoint.x, tapPoint.y);
                        m_PointerDown = false;
                    }
                    return;
                }

                var position = primary.position.ReadValue();
                if (!PagePointFromScreen(position, out var pagePoint)) return;

                if (primary.press.wasPressedThisFrame)
                {
                    m_PointerDown = true;
                    m_PointerDownPos = pagePoint;
                    m_PointerPagePos = pagePoint;
                    m_PointerDownScreen = position;
                    m_PointerDownTime = Time.unscaledTime;
                    m_Moved = false;
                    m_Browser.InjectTouch(MotionEventActionDown, pagePoint.x, pagePoint.y);
                }
                else if (m_PointerDown)
                {
                    var delta = pagePoint - m_PointerPagePos;
                    if (delta.sqrMagnitude > 4f)
                    {
                        m_Moved = true;
                        // Dragging scrolls the page. Cancel the down first so the page doesn't click.
                        m_Browser.InjectTouch(MotionEventActionCancel, m_PointerPagePos.x, m_PointerPagePos.y);
                    }
                    if (m_Moved)
                        m_Browser.ScrollBy((int)delta.x, (int)delta.y);
                    m_PointerPagePos = pagePoint;
                }
                return;
            }

            // No touch: mouse input, mapped the same way, for testing in the editor.
            var mouse = Mouse.current;
            if (mouse == null) return;
            var mp = mouse.position.ReadValue();
            if (!PagePointFromScreen(mp, out var mousePoint)) { m_PointerDown = false; return; }

            if (mouse.leftButton.wasPressedThisFrame)
            {
                m_PointerDown = true;
                m_PointerDownPos = mousePoint;
                m_PointerPagePos = mousePoint;
                m_PointerDownScreen = mp;
                m_PointerDownTime = Time.unscaledTime;
                m_Moved = false;
                m_Browser.InjectTouch(MotionEventActionDown, mousePoint.x, mousePoint.y);
            }
            else if (mouse.leftButton.isPressed && m_PointerDown)
            {
                var delta = mousePoint - m_PointerPagePos;
                if (delta.sqrMagnitude > 4f)
                {
                    if (!m_Moved)
                    {
                        m_Moved = true;
                        m_Browser.InjectTouch(MotionEventActionCancel, m_PointerPagePos.x, m_PointerPagePos.y);
                    }
                }
                if (m_Moved)
                {
                    m_Browser.ScrollBy((int)delta.x, (int)delta.y);
                    m_PointerPagePos = mousePoint;
                }
            }
            else if (mouse.leftButton.wasReleasedThisFrame && m_PointerDown)
            {
                // A fast downward flick reloads the page, matching the touch path.
                if (IsSwipeDown(mp))
                    m_Browser.Reload();
                else if (!m_Moved)
                    m_Browser.InjectTouch(MotionEventActionUp, mousePoint.x, mousePoint.y);
                m_PointerDown = false;
            }
        }

        // Converts a screen point to a page pixel, if it lands on the page image. Returns false when
        // the point is off the window (on the toolbar or elsewhere).
        bool PagePointFromScreen(Vector3 screenPoint, out Vector2 pagePoint)
        {
            pagePoint = Vector2.zero;
            if (m_PageImage == null) return false;

            var camera = m_Core.Head != null && m_Core.Head.GetComponent<Camera>() != null
                ? m_Core.Head.GetComponent<Camera>() : Camera.main;
            if (camera == null) return false;

            var results = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
            var eventData = new UnityEngine.EventSystems.PointerEventData(
                UnityEngine.EventSystems.EventSystem.current)
            {
                position = new Vector2(screenPoint.x, screenPoint.y)
            };
            UnityEngine.EventSystems.EventSystem.current.RaycastAll(eventData, results);
            foreach (var result in results)
            {
                if (result.gameObject != m_PageImage.gameObject) continue;
                Vector2 local;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    m_PageImage.rectTransform, screenPoint, camera, out local);
                var rect = m_PageImage.rectTransform.rect;
                var normalized = new Vector2(
                    (local.x - rect.x) / rect.width,
                    (local.y - rect.y) / rect.height);
                pagePoint = m_Browser.PanelPointToPage(normalized);
                return true;
            }
            return false;
        }

        // Android MotionEvent ACTION_* constants.
        const int MotionEventActionDown = 0;
        const int MotionEventActionUp = 1;
        const int MotionEventActionCancel = 3;

        // Whether a release was a fast downward flick from where the pointer went down. Touchscreen
        // and mouse screen positions both have y increasing upward, so "down" is a negative dy.
        bool IsSwipeDown(Vector2 releaseScreen)
        {
            var delta = releaseScreen - m_PointerDownScreen;
            var elapsed = Time.unscaledTime - m_PointerDownTime;
            return delta.y <= -k_SwipeDownMinPixels
                && elapsed <= k_SwipeDownMaxSeconds
                && -delta.y >= Mathf.Abs(delta.x) * k_SwipeDownStraightness;
        }
    }
}
