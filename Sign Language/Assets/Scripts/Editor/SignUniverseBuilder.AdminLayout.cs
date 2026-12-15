using System.Text;
using SawtakBeidak.SignUniverse.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using P = SawtakBeidak.EditorTools.ProfileBuilder;

namespace SawtakBeidak.EditorTools
{
    public static partial class SignUniverseBuilder
    {
        private static readonly string[] FullScreenPanels =
        {
            "SignedOutState", "MyNamePanel", "AdminNamesPanel", "NameSubmissionPanel", "NamePlaybackPanel",
        };

        private static void EnsureManageButtonBelowPanels(Transform safe, Button button, StringBuilder report)
        {
            if (button == null) return;
            var t = button.transform;
            int lowestPanel = int.MaxValue;
            foreach (var name in FullScreenPanels)
            {
                var panel = safe.Find(name);
                if (panel != null) lowestPanel = Mathf.Min(lowestPanel, panel.GetSiblingIndex());
            }
            if (t.GetSiblingIndex() < lowestPanel) return;
            var header = safe.Find("Header");
            t.SetSiblingIndex(header != null ? header.GetSiblingIndex() + 1 : 0);
            EditorUtility.SetDirty(t.gameObject);
            report.AppendLine("• إدارة الأسماء button moved under the full-screen panels (it was drawn on top of the management panel)");
        }

        private static void EnsureAdminPanelLayout(AdminNamesPanel panel, StringBuilder report)
        {
            if (panel == null || panel.GetComponent<VerticalLayoutGroup>() != null) return;
            var root = panel.transform;

            foreach (var name in new[] { "CloseButton", "Busy", "Confirm" })
            {
                var child = root.Find(name);
                if (child != null) Element(child.gameObject).ignoreLayout = true;
            }

            var row = root.Find("Buttons");
            if (row == null)
            {
                var go = P.UI("Buttons", root);
                row = go.transform;
                var input = root.Find("NameInput");
                row.SetSiblingIndex(input != null ? input.GetSiblingIndex() + 1 : root.childCount - 1);
                var h = go.AddComponent<HorizontalLayoutGroup>();
                h.childAlignment = TextAnchor.MiddleRight;
                h.reverseArrangement = true;
                h.spacing = 24;
                h.childControlWidth = true;
                h.childControlHeight = true;
                h.childForceExpandWidth = false;
                h.childForceExpandHeight = false;
                foreach (var (name, width) in new[] { ("SaveButton", 460f), ("CancelEditButton", 300f) })
                {
                    var b = root.Find(name);
                    if (b == null) continue;
                    b.SetParent(row, false);
                    var le = Element(b.gameObject);
                    le.preferredWidth = width;
                    le.minWidth = width * 0.6f;
                }
            }
            Height(row, 100);

            string[] order = { "Title", "Intro", "Count", "NameInput", "Buttons", "Issue", "SuggestionButton", "Empty", "NamesScroll", "Status" };
            int index = 0;
            foreach (var name in order)
            {
                var child = root.Find(name);
                if (child != null) child.SetSiblingIndex(index++);
            }

            var title = root.Find("Title")?.GetComponent<TMP_Text>();
            if (title != null)
            {
                title.margin = new Vector4(130, 0, 130, 0);
                title.enableAutoSizing = true; title.fontSizeMin = 36; title.fontSizeMax = 52;
                Height(title.transform, 130);
            }
            foreach (var name in new[] { "Intro", "Issue", "Empty" })
            {
                var text = root.Find(name)?.GetComponent<TMP_Text>();
                if (text == null) continue;
                text.textWrappingMode = TextWrappingModes.Normal;
                text.enableAutoSizing = false;
                text.overflowMode = TextOverflowModes.Overflow;
                text.alignment = name == "Empty" ? TextAlignmentOptions.Center : TextAlignmentOptions.TopRight;
            }
            Height(root.Find("Count"), 50);
            Height(root.Find("NameInput"), 125);
            Height(root.Find("SuggestionButton"), 90);
            Height(root.Find("Status"), 60);
            var scroll = root.Find("NamesScroll");
            if (scroll != null)
            {
                var le = Element(scroll.gameObject);
                le.minHeight = 240;
                le.flexibleHeight = 1;
            }

            var v = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset((int)Side, (int)Side, 30, 30);
            v.spacing = 16;
            v.childAlignment = TextAnchor.UpperCenter;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            EditorUtility.SetDirty(panel.gameObject);
            report.AppendLine("• إدارة الأسماء panel laid out top to bottom (title, text, count, name field, buttons, list): no overlap on any screen size");
        }

        private static LayoutElement Element(GameObject go)
        {
            var le = go.GetComponent<LayoutElement>();
            return le != null ? le : go.AddComponent<LayoutElement>();
        }

        private static void Height(Transform t, float height)
        {
            if (t == null) return;
            var le = Element(t.gameObject);
            le.minHeight = height;
            le.preferredHeight = height;
        }
    }
}
