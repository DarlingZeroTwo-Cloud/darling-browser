using CardboardXR.Demos;
using CardboardXR.Demos.Browser;
using UnityEditor;
using UnityEngine;

namespace ProjectBootstrap
{
    // Browser: a virtual window showing a live web page, with a Chinese toolbar and hand/touch input.
    // The window and its toolbar are built at runtime by BrowserDemo.
    class BrowserSetup : DemoSetup
    {
        public override string Name => "Browser";
        public override int Order => 10;

        public override DemoCatalog.Entry Entry => new()
        {
            Id = "browser",
            Title = "浏览器",
            Description = "在虚拟大屏上浏览网页。支持中文显示、地址栏、前进后退，可用手势点按、拖动和滚动，也可直接触屏操作。",
            Tagline = "在虚拟大屏上浏览网页",
            Icon = "language",
            Tint = new Color(0.20f, 0.42f, 0.69f),
            // The browser runs in 3DoF: it needs no ARCore, no passthrough and no room scan. Hand
            // pinches come from the pinch sensor (rear camera), which works without ARCore.
            Requirements = new DemoRequirements { SixDof = Need.Off, Passthrough = Need.Off, Hands = Need.Off },
        };

        public override void BuildScene(string folder)
        {
            var demo = new GameObject("Browser Demo").AddComponent<BrowserDemo>();
            // The WebView texture size. 1280x800 is a desktop-ish viewport that renders most sites
            // well and stays cheap enough to re-render several times a second.
            var serialized = new SerializedObject(demo);
            serialized.FindProperty("m_SurfaceWidth").intValue = 1280;
            serialized.FindProperty("m_SurfaceHeight").intValue = 800;
            serialized.FindProperty("m_StartUrl").stringValue = "https://www.baidu.com";
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
