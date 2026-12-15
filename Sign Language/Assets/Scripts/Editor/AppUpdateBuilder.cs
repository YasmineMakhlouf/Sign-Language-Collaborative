using System.Collections.Generic;
using System.IO;
using System.Text;
using SawtakBeidak.Community.UI;
using SawtakBeidak.Learning.Character;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.Roadmap;
using SawtakBeidak.Theming;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using P = SawtakBeidak.EditorTools.ProfileBuilder;
using C = SawtakBeidak.EditorTools.CommunityBuilder;

namespace SawtakBeidak.EditorTools
{
    internal static class AppUpdateBuilder
    {
        private const string Title = "Idak Sawtak";
        private const string RevealPath = "Assets/Resources/UI/SignReveal.prefab";
        private const string FreezePath = "Assets/Resources/UI/StreakFreezeDialog.prefab";
        private const string PopupPath = "Assets/Resources/UI/AchievementPopup.prefab";
        private const string RoadmapScene = "Assets/Scenes/Roadmap.unity";
        private const string CommunityScene = "Assets/Scenes/Community.unity";
        private const string ProfileScene = "Assets/Scenes/Profile.unity";
        private const string SettingsScene = "Assets/Scenes/Settings.unity";
        private const string ProfilePrivateShort = "On: only friends see your bio and lists";
        private const string ProfilePrivateLong =
            "On: only friends see your bio and your Followers and Following lists. Off: everyone can. Your name and counts are always shown.";

        [MenuItem("Idak Sawtak/Apply App Update (gems, streak freeze, privacy, sign reveal) (keeps your edits)", priority = 189)]
        public static void Menu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string reopen = EditorSceneManager.GetActiveScene().path;
            P.LoadAssets();
            string report = ApplyAll();
            if (!string.IsNullOrEmpty(reopen) && File.Exists(reopen) && EditorSceneManager.GetActiveScene().path != reopen)
                EditorSceneManager.OpenScene(reopen, OpenSceneMode.Single);
            EditorUtility.DisplayDialog(Title, report, "OK");
        }

        internal static string ApplyAll()
        {
            var log = new StringBuilder();
            log.AppendLine(EnsurePrefab(RevealPath, BuildReveal, "Sign reveal prefab (Sima shows the correct sign)"));
            log.AppendLine(EnsurePrefab(FreezePath, BuildFreezeDialog, "Streak freeze dialog prefab"));
            log.AppendLine(PatchPopup());
            log.AppendLine(PatchRoadmap());
            log.AppendLine(PatchCommunity());
            log.AppendLine(PatchTexts(ProfileScene, "Profile", new Dictionary<string, string>
            {
                ["Public Profile"] = "Private Account",
                ["Let other learners see your profile"] = ProfilePrivateShort,
                ["Show your bio and your Followers and Following lists to everyone. Your name and counts are always shown."] = ProfilePrivateLong,
            }));
            log.AppendLine(PatchTexts(SettingsScene, "Settings", new Dictionary<string, string>
            {
                ["Public profile"] = "Private account",
            }));
            AssetDatabase.SaveAssets();
            return log.ToString().TrimEnd();
        }

        private static string EnsurePrefab(string path, System.Func<GameObject> build, string label)
        {
            if (File.Exists(path)) return label + ": already there (kept, with your edits).";
            P.EnsurePrefab(path, false, build);
            return label + ": created at " + path + ".";
        }

        private static GameObject BuildReveal()
        {
            var root = P.UI("SignReveal", null);
            P.Rect(root).sizeDelta = new Vector2(1000, 900);
            var group = root.AddComponent<CanvasGroup>();
            var card = P.UI("Card", root.transform);
            P.Stretch(card, 8, 8, 8, 8);
            C.Role(P.Card(card, 1.1f, P.Hex("#2F2150")), ThemeRole.SurfaceElevated);
            var title = C.Label(card.transform, "Title", "Here's the correct sign", P.bodyFont, 32, ThemeRole.Accent, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(30, -82), new Vector2(-30, -22));
            C.OneLine(title);
            var answer = C.Label(card.transform, "Answer", "Fever", P.headingFont, 60, ThemeRole.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(answer.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(30, -170), new Vector2(-30, -84));
            answer.enableAutoSizing = true;
            answer.fontSizeMin = 34;
            answer.fontSizeMax = 60;
            var sima = P.UI("Sima", card.transform);
            P.SetAnchors(sima, new Vector2(0.06f, 0), new Vector2(0.94f, 1), new Vector2(0, 96), new Vector2(0, -178));
            var raw = sima.AddComponent<RawImage>();
            raw.raycastTarget = false;
            var fitter = sima.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = 1f;
            var caption = C.Label(card.transform, "Caption", "Watch Sima sign it, then continue", P.bodyFont, 26, ThemeRole.TextSecondary, TextAlignmentOptions.Center);
            P.SetAnchors(caption.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(30, 22), new Vector2(-30, 90));
            caption.textWrappingMode = TextWrappingModes.Normal;
            var view = root.AddComponent<SignRevealView>();
            P.Set(view, ("group", group), ("card", P.Rect(card)), ("simaImage", raw), ("titleLabel", title), ("answerLabel", answer), ("captionLabel", caption));
            return root;
        }

        private static GameObject BuildFreezeDialog()
        {
            var root = P.UI("StreakFreezeDialog", null);
            P.Rect(root).sizeDelta = P.ReferenceResolution;
            var group = root.AddComponent<CanvasGroup>();
            root.AddComponent<UI.ModalAccessibilityRoot>();
            var dim = P.AddImage(root, null, new Color(0.05f, 0.02f, 0.1f, 0.75f));
            dim.raycastTarget = true;
            var backdrop = root.AddComponent<Button>();
            backdrop.transition = Selectable.Transition.None;

            var card = P.UI("Card", root.transform);
            P.Place(card, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900, 1000));
            C.Role(P.Card(card, 1.1f, P.Hex("#2F2150")), ThemeRole.SurfaceElevated).raycastTarget = true;
            var cardBlock = card.AddComponent<Button>();
            cardBlock.transition = Selectable.Transition.None;

            P.Shape(card.transform, "Glow", P.glow, P.WithAlpha(P.Hex("#7FD3FF"), 0.45f), new Vector2(0.5f, 1), new Vector2(0, -190), new Vector2(380, 380));
            P.Shape(card.transform, "Flame", P.flame, P.Hex("#7FD3FF"), new Vector2(0.5f, 1), new Vector2(0, -190), new Vector2(170, 170));
            var title = C.Label(card.transform, "Title", "Your streak is frozen", P.headingFont, 54, ThemeRole.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -400), new Vector2(-40, -320));
            title.enableAutoSizing = true;
            title.fontSizeMin = 34;
            title.fontSizeMax = 54;
            var message = C.Label(card.transform, "Message", "You missed a day. Spend 5 gems to protect your streak.", P.bodyFont, 32, ThemeRole.TextSecondary, TextAlignmentOptions.Top);
            P.SetAnchors(message.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -590), new Vector2(-60, -410));
            message.textWrappingMode = TextWrappingModes.Normal;
            var gems = C.Label(card.transform, "Gems", "You have 0 gems", P.bodyFont, 32, ThemeRole.Accent, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(gems.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -650), new Vector2(-40, -598));
            var status = C.Label(card.transform, "Status", "", P.bodyFont, 26, ThemeRole.Error, TextAlignmentOptions.Center);
            P.SetAnchors(status.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(40, 320), new Vector2(-40, 380));
            status.textWrappingMode = TextWrappingModes.Normal;
            var confirm = P.CreatePressableButton(card.transform, "ConfirmButton", "Use 5 gems", RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            P.SetAnchors(confirm.gameObject, new Vector2(0.1f, 0), new Vector2(0.9f, 0), new Vector2(0, 180), new Vector2(0, 300));
            var cancel = P.CreatePressableButton(card.transform, "CancelButton", "Not now", RoadmapTheme.PillBackground, RoadmapTheme.CompletedShadow, Color.white);
            P.SetAnchors(cancel.gameObject, new Vector2(0.1f, 0), new Vector2(0.9f, 0), new Vector2(0, 40), new Vector2(0, 150));
            var loading = C.Spinner(card.transform, "Loading", new Vector2(0.5f, 0), new Vector2(0, 410), 64);
            loading.SetActive(false);

            var view = root.AddComponent<StreakFreezeDialogView>();
            P.Set(view, ("group", group), ("card", P.Rect(card)), ("titleLabel", title), ("messageLabel", message), ("gemsLabel", gems),
                ("statusLabel", status), ("confirmButton", confirm), ("confirmLabel", confirm.GetComponentInChildren<TMP_Text>(true)),
                ("cancelButton", cancel), ("backdropButton", backdrop), ("loadingIndicator", loading));
            return root;
        }

        private static string PatchPopup()
        {
            if (!File.Exists(PopupPath)) return "Achievement popup: not found (run Gamification > Build first).";
            var root = PrefabUtility.LoadPrefabContents(PopupPath);
            var notes = new List<string>();
            try
            {
                var close = root.transform.Find("Card/CloseButton")?.GetComponentInChildren<TMP_Text>(true);
                if (close != null && close.text == "Awesome!") { close.text = "Continue"; notes.Add("button says Continue"); }
                var pill = root.transform.Find("Card/XpPill");
                var pillImage = pill != null ? pill.GetComponent<Image>() : null;
                var pillLabel = pill != null ? pill.GetComponentInChildren<TMP_Text>(true) : null;
                if (pillLabel != null && pillLabel.text.Contains("XP"))
                {
                    pillLabel.text = "+5 Gems";
                    pillLabel.color = Color.white;
                    if (pillImage != null) pillImage.color = RoadmapTheme.Gem;
                    var rect = (RectTransform)pill;
                    if (rect.sizeDelta.x < 520f) rect.sizeDelta = new Vector2(520f, rect.sizeDelta.y);
                    notes.Add("reward pill shows gems");
                }
                if (notes.Count > 0) PrefabUtility.SaveAsPrefabAsset(root, PopupPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            return notes.Count == 0 ? "Achievement popup: already up to date." : "Achievement popup: " + string.Join(", ", notes) + ".";
        }

        private static string PatchRoadmap()
        {
            if (!File.Exists(RoadmapScene)) return "Roadmap: scene not found.";
            var scene = FollowersBuilder.OpenForPatch(RoadmapScene);
            var header = FollowersBuilder.FindIn<RoadmapHeaderView>(scene);
            if (header == null) return "Roadmap: header not found (skipped).";
            var so = new SerializedObject(header);
            var prop = so.FindProperty("streakButton");
            if (prop == null || prop.objectReferenceValue != null) return "Roadmap: already up to date.";
            var counter = header.transform.Find("StreakCounter");
            if (counter == null) return "Roadmap: StreakCounter not found (skipped).";
            var graphic = counter.GetComponent<Graphic>();
            if (graphic == null)
            {
                var hit = counter.gameObject.AddComponent<Image>();
                hit.color = new Color(0, 0, 0, 0);
                graphic = hit;
            }
            graphic.raycastTarget = true;
            var button = counter.GetComponent<Button>() ?? counter.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = graphic;
            prop.objectReferenceValue = button;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(header);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "Roadmap: the streak counter is tappable (streak freeze).";
        }

        private static string PatchCommunity()
        {
            if (!File.Exists(CommunityScene)) return "Community: scene not found.";
            var scene = FollowersBuilder.OpenForPatch(CommunityScene);
            var panel = FollowersBuilder.FindIn<CommunitySettingsPanel>(scene);
            if (panel == null) return "Community: settings panel not found (skipped).";
            var notes = new List<string>();
            var so = new SerializedObject(panel);
            var publicSwitch = so.FindProperty("publicSwitch").objectReferenceValue as ToggleSwitch;
            var publicRow = AncestorRow(publicSwitch != null ? publicSwitch.transform : null);
            if (publicRow == null) return "Community: privacy rows not found (skipped).";
            var content = publicRow.parent;

            if (SetText(publicRow.Find("Title") ?? publicRow.Find("Texts/Title"), C.PublicTitle)) notes.Add("Public profile renamed Private Account");
            if (SetText(publicRow.Find("Description") ?? publicRow.Find("Texts/Description"), C.PublicDescription)) notes.Add("Private Account description");

            var listsProp = so.FindProperty("followListsSwitch");
            if (listsProp != null && listsProp.objectReferenceValue == null)
            {
                var prefabs = C.EnsurePrefabs(false);
                var toggle = C.SwitchRow(content, prefabs, "FollowListsRow", C.FollowListsTitle, C.FollowListsDescription);
                var row = AncestorRow(toggle.transform);
                row.SetSiblingIndex(publicRow.GetSiblingIndex() + 1);
                C.FlowSwitchRow(row);
                listsProp.objectReferenceValue = toggle;
                so.ApplyModifiedPropertiesWithoutUndo();
                notes.Add("added Show Followers and Following Lists");
            }
            foreach (var name in new[] { "PublicRow", "FollowListsRow", "SearchableRow", "SuggestionsRow", "MessagesRow" })
            {
                var row = content.Find(name);
                if (row != null && C.FlowSwitchRow(row)) notes.Add("privacy rows wrap and keep switches aligned");
            }
            if (notes.Count == 0) return "Community: already up to date.";
            EditorUtility.SetDirty(panel);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "Community: " + string.Join(", ", new HashSet<string>(notes)) + ".";
        }

        private static string PatchTexts(string path, string label, Dictionary<string, string> replacements)
        {
            if (!File.Exists(path)) return label + ": scene not found.";
            var scene = FollowersBuilder.OpenForPatch(path);
            int changed = 0;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
                    if (replacements.TryGetValue(text.text ?? string.Empty, out var replacement))
                    {
                        text.text = replacement;
                        EditorUtility.SetDirty(text);
                        changed++;
                    }
            if (changed == 0) return label + ": already up to date.";
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return label + ": " + changed + " privacy label(s) now say Private Account.";
        }

        private static bool SetText(Transform t, string value)
        {
            var label = t != null ? t.GetComponent<TMP_Text>() : null;
            if (label == null || label.text == value) return false;
            label.text = value;
            EditorUtility.SetDirty(label);
            return true;
        }

        private static Transform AncestorRow(Transform t)
        {
            for (; t != null; t = t.parent)
                if (t.name.EndsWith("Row") && t.GetComponent<LayoutElement>() != null) return t;
            return null;
        }
    }
}
