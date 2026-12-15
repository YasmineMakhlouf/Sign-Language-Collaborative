using System.Text;
using SawtakBeidak.SignUniverse.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.EditorTools
{
    public static partial class SignUniverseBuilder
    {
        private const float AdminButtonHeight = 56f;

        private static void FixAdminButtonRow(AdminNamesPanel panel, StringBuilder report)
        {
            if (panel == null) return;
            var root = panel.transform;
            var row = root.Find("Buttons");
            if (row == null) return;
            var rowElement = Element(row.gameObject);
            if (Mathf.Approximately(rowElement.flexibleHeight, 0f)) return;

            rowElement.minHeight = AdminButtonHeight;
            rowElement.preferredHeight = AdminButtonHeight;
            rowElement.flexibleHeight = 0f;
            var h = row.GetComponent<HorizontalLayoutGroup>();
            if (h != null)
            {
                h.childControlHeight = true;
                h.childForceExpandHeight = false;
                h.childControlWidth = true;
                h.childForceExpandWidth = false;
                h.childAlignment = TextAnchor.MiddleRight;
                h.spacing = 16;
            }

            ButtonSize(row.Find("SaveButton"), flexibleWidth: 1f, preferredWidth: 460f, minWidth: 300f, fontMax: 30f);
            ButtonSize(row.Find("CancelEditButton"), flexibleWidth: 0f, preferredWidth: 220f, minWidth: 180f, fontMax: 28f);
            ButtonSize(root.Find("SuggestionButton"), flexibleWidth: -1f, preferredWidth: -1f, minWidth: -1f, fontMax: 28f);

            var v = panel.GetComponent<VerticalLayoutGroup>();
            if (v != null)
            {
                v.spacing = 14;
                v.padding = new RectOffset(v.padding.left, v.padding.right, 40, 30);
            }
            Height(root.Find("Title"), 140);
            var empty = root.Find("Empty");
            if (empty != null) Element(empty.gameObject).minHeight = 60;

            var background = panel.GetComponent<Image>();
            if (background != null && background.color.a < 1f)
            {
                var c = background.color;
                c.a = 1f;
                background.color = c;
            }
            EditorUtility.SetDirty(panel.gameObject);
            report.AppendLine("• إدارة الأسماء: signing button is a normal 56-high button under the name field (the row no longer stretches); " +
                              "opaque background, more room under the title");
        }

        private static void ButtonSize(Transform button, float flexibleWidth, float preferredWidth, float minWidth, float fontMax)
        {
            if (button == null) return;
            var le = Element(button.gameObject);
            le.minHeight = AdminButtonHeight;
            le.preferredHeight = AdminButtonHeight;
            le.flexibleHeight = 0f;
            if (flexibleWidth >= 0f) le.flexibleWidth = flexibleWidth;
            if (preferredWidth >= 0f) le.preferredWidth = preferredWidth;
            if (minWidth >= 0f) le.minWidth = minWidth;
            var label = button.Find("Label")?.GetComponent<TMP_Text>();
            if (label != null)
            {
                label.alignment = TextAlignmentOptions.Center;
                label.enableAutoSizing = true;
                label.fontSizeMin = 20;
                label.fontSizeMax = fontMax;
                label.textWrappingMode = TextWrappingModes.NoWrap;
            }
        }
    }
}
