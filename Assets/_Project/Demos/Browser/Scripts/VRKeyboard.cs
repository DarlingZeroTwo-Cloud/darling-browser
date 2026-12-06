using CardboardXR.Demos;
using CardboardXR.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CardboardXR.Browser
{
    // A floating keyboard that lives in the VR view, so the user can type into the address bar
    // without the phone's system keyboard taking over the screen. A QWERTY layout plus a number row,
    // built with the Material kit. Each key is a button; presses append to a target input field.
    // Shown when the address bar is focused, hidden otherwise.
    public class VRKeyboard : MonoBehaviour
    {
        [SerializeField] TMP_InputField m_Target;
        RectTransform m_Panel;
        TMP_Text[] m_KeyLabels;

        const string k_Rows =
            "qwertyuiop\nasdfghjkl\nzxcvbnm";

        public bool IsShown => m_Panel != null && m_Panel.gameObject.activeSelf;

        System.Action m_OnDone;

        // Builds the keyboard panel. parent is the browser window; the keyboard sits below it.
        // onDone runs when the user presses 完成, so the browser can load the typed address.
        public void Build(RectTransform parent, TMP_InputField target, System.Action onDone)
        {
            m_Target = target;
            m_OnDone = onDone;
            m_Panel = WorldUi.Panel("悬浮键盘", parent, new Vector2(760f, 300f), 1.6f, M3Theme.SurfaceContainer);
            m_Panel.gameObject.SetActive(false);

            var keys = "1234567890\nqwertyuiop\nasdfghjkl\nzxcvbnm";
            BuildRows(keys);
        }

        // Builds the key rows. Each row is a horizontal group of key buttons.
        void BuildRows(string rows)
        {
            var lines = rows.Split('\n');
            var y = 110f;
            foreach (var line in lines)
            {
                var rowGroup = M3.Group("按键行", m_Panel, new Vector2(0f, y), new Vector2(700f, 60f));
                var chars = line.ToCharArray();
                var startX = -(chars.Length * 62f) / 2f;
                for (var i = 0; i < chars.Length; i++)
                {
                    var ch = chars[i].ToString();
                    var key = i;
                    M3.Button($"键 {ch}", rowGroup, ch, M3Button.Variant.Filled,
                        new Vector2(startX + i * 62f, 0f), () => TypeChar(ch), null, 56f);
                }
                y -= 66f;
            }

            // Bottom row: space, backspace, done.
            var bottom = M3.Group("功能键", m_Panel, new Vector2(0f, y), new Vector2(700f, 60f));
            M3.Button("空格", bottom, "空格", M3Button.Variant.Tonal, new Vector2(-160f, 0f), () => TypeChar(" "), null, 160f);
            M3.IconButton("退格", bottom, "backspace", M3Button.Variant.Tonal, new Vector2(40f, 0f), Backspace);
            M3.Button("完成", bottom, "完成", M3Button.Variant.Filled, new Vector2(200f, 0f), () =>
            {
                Hide();
                m_OnDone?.Invoke();
            }, null, 140f);
        }

        void TypeChar(string ch)
        {
            if (m_Target == null) return;
            m_Target.text += ch;
            m_Target.caretPosition = m_Target.text.Length;
        }

        void Backspace()
        {
            if (m_Target == null || m_Target.text.Length == 0) return;
            m_Target.text = m_Target.text.Substring(0, m_Target.text.Length - 1);
            m_Target.caretPosition = m_Target.text.Length;
        }

        public void Show()
        {
            if (m_Panel != null)
                m_Panel.gameObject.SetActive(true);
        }

        public void Hide()
        {
            if (m_Panel != null)
                m_Panel.gameObject.SetActive(false);
        }

        public void Toggle()
        {
            if (IsShown) Hide();
            else Show();
        }
    }
}
