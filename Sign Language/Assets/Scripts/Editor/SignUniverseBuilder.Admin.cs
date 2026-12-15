using System.IO;
using System.Text;
using SawtakBeidak.SignUniverse;
using SawtakBeidak.SignUniverse.UI;
using SawtakBeidak.Theming;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using P = SawtakBeidak.EditorTools.ProfileBuilder;

namespace SawtakBeidak.EditorTools
{
    public static partial class SignUniverseBuilder
    {
        private const string AdminRowPrefabPath = PrefabFolder + "/AdminNameRow.prefab";

        private static void EnsureAdminUi(GameObject canvas, StringBuilder report)
        {
            var safe = canvas.transform.Find("SafeArea");
            var screen = canvas.GetComponent<SignUniverseScreen>();
            if (safe == null || screen == null)
            {
                report.AppendLine("• WARNING: Canvas/SafeArea or SignUniverseScreen not found: the إدارة الأسماء panel was not added.");
                return;
            }
            var rowPrefab = EnsureAdminRowPrefab(report);

            var button = safe.Find("ManageNamesButton")?.GetComponent<Button>();
            if (button == null)
            {
                button = PillButton(safe, "ManageNamesButton", UniverseText.ManageNames, new Vector2(1, 1), new Vector2(-Side - 160, -245),
                    new Vector2(320, 88), new Color(0.12f, 0.35f, 0.45f, 1f), Color.white);
                button.gameObject.SetActive(false);
                report.AppendLine("• Added the إدارة الأسماء button (visible to the app owner only)");
            }

            var panel = safe.Find("AdminNamesPanel")?.GetComponent<AdminNamesPanel>();
            if (panel == null)
            {
                panel = BuildAdminPanel(safe, rowPrefab);
                var submission = safe.Find("NameSubmissionPanel");
                if (submission != null) panel.transform.SetSiblingIndex(submission.GetSiblingIndex());
                report.AppendLine("• Added the إدارة الأسماء panel (guest names signed in with the camera; hide, show, remove)");
            }

            EnsureManageButtonBelowPanels(safe, button, report);
            EnsureAdminPanelLayout(panel, report);
            FixAdminButtonRow(panel, report);

            int filled = FillIfEmpty(screen, ("manageNamesButton", button), ("adminNames", panel));
            filled += FillIfEmpty(panel, ("rowPrefab", rowPrefab), ("introLabel", Label(panel.transform, "Intro")));
            var submissionRoot = safe.Find("NameSubmissionPanel");
            var submissionPanel = submissionRoot != null ? submissionRoot.GetComponent<NameSubmissionPanel>() : null;
            if (submissionPanel != null)
                filled += FillIfEmpty(submissionPanel,
                    ("titleLabel", Label(submissionRoot, "Title")),
                    ("introLabel", Label(submissionRoot, "NamePage/Intro")),
                    ("successMessage", Label(submissionRoot, "SuccessPage/Message")),
                    ("seeNameLabel", Label(submissionRoot, "SuccessPage/SeeNameButton/Label")));
            if (filled > 0) report.AppendLine($"• Connected {filled} administrator reference(s)");
        }

        private static TMP_Text Label(Transform root, string path) => root.Find(path)?.GetComponent<TMP_Text>();

        private static AdminNameRowView EnsureAdminRowPrefab(StringBuilder report)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(AdminRowPrefabPath);
            if (existing != null) return existing.GetComponent<AdminNameRowView>();

            var root = P.UI("AdminNameRow", null);
            P.Rect(root).sizeDelta = new Vector2(960, 130);
            var le = root.AddComponent<LayoutElement>();
            le.preferredHeight = 130;
            le.minHeight = 130;
            Card(root, CardBorder);
            var name = ArabicTextLabel(root.transform, "Name", "", arabicBold, 44, Color.white, TextAlignmentOptions.MidlineRight);
            P.SetAnchors(name.gameObject, new Vector2(0.5f, 0), new Vector2(1, 1), new Vector2(0, 0), new Vector2(-30, 0));
            name.enableAutoSizing = true; name.fontSizeMin = 26; name.fontSizeMax = 44;
            Object.DestroyImmediate(name.GetComponent<ArabicLabel>());
            var tag = P.UI("HiddenTag", root.transform);
            P.Place(tag, new Vector2(0.5f, 1), new Vector2(60, -26), new Vector2(110, 40));
            Exclude(P.AddSliced(tag, new Color(0.5f, 0.3f, 0.35f, 1f), 3f));
            var tagText = ArabicTextLabel(tag.transform, "Text", UniverseText.HiddenTag, arabicBold, 24, Color.white, TextAlignmentOptions.Center);
            P.Stretch(tagText.gameObject);
            tag.SetActive(false);
            var unsigned = P.UI("UnsignedTag", root.transform);
            P.Place(unsigned, new Vector2(0.5f, 1), new Vector2(200, -26), new Vector2(150, 40));
            Exclude(P.AddSliced(unsigned, new Color(0.45f, 0.35f, 0.12f, 1f), 3f));
            var unsignedText = ArabicTextLabel(unsigned.transform, "Text", UniverseText.NotSignedTag, arabicBold, 22, Color.white, TextAlignmentOptions.Center);
            P.Stretch(unsignedText.gameObject);
            unsigned.SetActive(false);

            var focus = CommunityBuilder.CircleButton(root.transform, "FocusButton", RoadmapSpriteFactory.Target, new Vector2(0, 0.5f), new Vector2(60, 0), 80, 36);
            Darken(focus);
            var edit = PillButton(root.transform, "EditButton", UniverseText.Edit, new Vector2(0, 0.5f), new Vector2(175, 0), new Vector2(130, 80), DeepPurple, Color.white);
            var hide = PillButton(root.transform, "HideButton", UniverseText.Hide, new Vector2(0, 0.5f), new Vector2(315, 0), new Vector2(130, 80), new Color(0.2f, 0.14f, 0.36f, 1f), Color.white);
            var remove = PillButton(root.transform, "RemoveButton", UniverseText.Remove, new Vector2(0, 0.5f), new Vector2(455, 0), new Vector2(130, 80), new Color(0.45f, 0.14f, 0.28f, 1f), Pink);
            var view = root.AddComponent<AdminNameRowView>();
            P.Set(view, ("nameLabel", name), ("hiddenTag", tag), ("unsignedTag", unsigned), ("editButton", edit), ("hideButton", hide),
                ("hideLabel", hide.GetComponentInChildren<TMP_Text>(true)), ("removeButton", remove), ("focusButton", focus));
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, AdminRowPrefabPath);
            Object.DestroyImmediate(root);
            report.AppendLine("• Created " + AdminRowPrefabPath);
            return prefab.GetComponent<AdminNameRowView>();
        }

        private static AdminNamesPanel BuildAdminPanel(Transform parent, AdminNameRowView rowPrefab)
        {
            var panel = P.UI("AdminNamesPanel", parent);
            P.Stretch(panel);
            Exclude(P.AddImage(panel, null, new Color(Night.r, Night.g, Night.b, 0.98f))).raycastTarget = true;
            var close = CommunityBuilder.CircleButton(panel.transform, "CloseButton", RoadmapSpriteFactory.Close, new Vector2(0, 1), new Vector2(Side + 52, -95), 104, 42);
            Darken(close);
            var title = ArabicTextLabel(panel.transform, "Title", UniverseText.ManageNames, arabicBold, 52, Color.white, TextAlignmentOptions.Center);
            P.SetAnchors(title.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(190, -160), new Vector2(-Side, -30));
            var intro = ArabicTextLabel(panel.transform, "Intro", UniverseText.GuestIntro, arabicRegular, 30, Soft, TextAlignmentOptions.Right);
            P.SetAnchors(intro.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -280), new Vector2(-Side, -170));
            intro.textWrappingMode = TextWrappingModes.Normal;
            var count = ArabicTextLabel(panel.transform, "Count", UniverseText.ExtraNamesCount(0), arabicBold, 32, Cyan, TextAlignmentOptions.Right);
            P.SetAnchors(count.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -340), new Vector2(-Side, -290));

            var (box, field) = CommunityBuilder.InputBox(panel.transform, "NameInput", "", ArabicNameSpeller.MaxCharacters, TMP_InputField.LineType.SingleLine, null);
            P.SetAnchors(box, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -480), new Vector2(-Side, -355));
            field.textComponent.alignment = TextAlignmentOptions.MidlineRight;
            field.textComponent.font = arabicBold;
            var display = ArabicTextLabel(field.textViewport, "ArabicDisplay", "", arabicBold, 44, Color.white, TextAlignmentOptions.MidlineRight);
            P.Stretch(display.gameObject);
            display.overflowMode = TextOverflowModes.Ellipsis;
            Object.DestroyImmediate(display.GetComponent<ArabicLabel>());
            var mirror = box.AddComponent<ArabicInputMirror>();
            P.Set(mirror, ("display", display), ("placeholder", UniverseText.NewName));

            var save = PillButton(panel.transform, "SaveButton", UniverseText.SignGuestName, new Vector2(1, 1), new Vector2(-Side - 200, -545), new Vector2(400, 100), Purple, Color.white);
            var cancel = PillButton(panel.transform, "CancelEditButton", UniverseText.Cancel, new Vector2(0, 1), new Vector2(Side + 160, -545), new Vector2(320, 100), DeepPurple, Soft);
            cancel.gameObject.SetActive(false);
            var issue = ArabicTextLabel(panel.transform, "Issue", "", arabicRegular, 30, Pink, TextAlignmentOptions.Right);
            P.SetAnchors(issue.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -700), new Vector2(-Side, -605));
            issue.textWrappingMode = TextWrappingModes.Normal;
            var suggestion = PillButton(panel.transform, "SuggestionButton", UniverseText.UseSuggestion("…"), new Vector2(0.5f, 1), new Vector2(0, -755), new Vector2(760, 90), new Color(0.12f, 0.35f, 0.45f, 1f), Color.white);
            suggestion.gameObject.SetActive(false);

            var (_, content) = P.ScrollView(panel.transform, "NamesScroll", Side, 140, Side, 815);
            CommunityBuilder.VerticalList(content.gameObject, 14, new RectOffset(0, 0, 6, 40), true);
            var empty = ArabicTextLabel(panel.transform, "Empty", UniverseText.NoExtraNames, arabicRegular, 34, Soft, TextAlignmentOptions.Center);
            P.SetAnchors(empty.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -960), new Vector2(-Side, -860));
            var busy = CommunityBuilder.Spinner(panel.transform, "Busy", new Vector2(0.5f, 0), new Vector2(0, 80), 70);
            busy.SetActive(false);
            var status = ArabicTextLabel(panel.transform, "Status", "", arabicBold, 32, Cyan, TextAlignmentOptions.Center);
            P.SetAnchors(status.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(Side, 20), new Vector2(-Side, 120));
            status.gameObject.SetActive(false);

            var confirm = P.UI("Confirm", panel.transform);
            P.Stretch(confirm);
            Exclude(P.AddImage(confirm, null, new Color(0.02f, 0.01f, 0.06f, 0.75f))).raycastTarget = true;
            var card = P.UI("Card", confirm.transform);
            P.Place(card, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(880, 520));
            Card(card, CardBorder);
            var confirmText = ArabicTextLabel(card.transform, "Text", UniverseText.RemoveNameConfirm, arabicBold, 40, Color.white, TextAlignmentOptions.Center);
            P.SetAnchors(confirmText.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(50, -150), new Vector2(-50, -40));
            confirmText.textWrappingMode = TextWrappingModes.Normal;
            var confirmName = ArabicTextLabel(card.transform, "Name", "", arabicBold, 60, Cyan, TextAlignmentOptions.Center);
            P.SetAnchors(confirmName.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(50, -280), new Vector2(-50, -160));
            Object.DestroyImmediate(confirmName.GetComponent<ArabicLabel>());
            var yes = PillButton(card.transform, "YesButton", UniverseText.Remove, new Vector2(0.5f, 0), new Vector2(190, 110), new Vector2(330, 110), new Color(0.75f, 0.2f, 0.38f, 1f), Color.white);
            var no = PillButton(card.transform, "NoButton", UniverseText.Cancel, new Vector2(0.5f, 0), new Vector2(-190, 110), new Vector2(330, 110), DeepPurple, Color.white);
            confirm.SetActive(false);

            var component = panel.AddComponent<AdminNamesPanel>();
            P.Set(component, ("closeButton", close), ("introLabel", intro), ("countLabel", count), ("nameInput", mirror), ("saveButton", save),
                ("saveLabel", save.GetComponentInChildren<TMP_Text>(true)), ("cancelEditButton", cancel), ("issueLabel", issue),
                ("suggestionButton", suggestion), ("suggestionLabel", suggestion.GetComponentInChildren<TMP_Text>(true)),
                ("listRoot", content), ("rowPrefab", rowPrefab), ("emptyLabel", empty), ("busy", busy), ("statusLabel", status),
                ("confirm", confirm), ("confirmName", confirmName), ("confirmYes", yes), ("confirmNo", no));
            panel.SetActive(false);
            return component;
        }
    }
}
