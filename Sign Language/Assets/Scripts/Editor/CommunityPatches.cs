using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SawtakBeidak.Community.UI;
using SawtakBeidak.Roadmap;
using SawtakBeidak.Theming;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using P = SawtakBeidak.EditorTools.ProfileBuilder;
using C = SawtakBeidak.EditorTools.CommunityBuilder;

namespace SawtakBeidak.EditorTools
{
    internal static class CommunityPatches
    {
        private const string Title = "Idak Sawtak";
        private const string NavButtonPrefabPath = "Assets/Prefabs/Roadmap/NavButton.prefab";
        private const string CommunityScenePath = "Assets/Scenes/Community.unity";
        private const float NavHeight = 190f;
        private static readonly string[] TabScenes =
        {
            "Assets/Scenes/Roadmap.unity", "Assets/Scenes/Games.unity", "Assets/Scenes/Progress.unity", "Assets/Scenes/Profile.unity",
        };

        [MenuItem("Idak Sawtak/Community/Apply Navigation + Message Options Patches (keeps your edits)", priority = 193)]
        public static void Menu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            P.LoadAssets();
            EditorUtility.DisplayDialog(Title, ApplyAll(), "OK");
        }

        internal static string ApplyAll()
        {
            var log = new StringBuilder();
            foreach (var path in TabScenes) log.AppendLine(PatchTabScene(path));
            log.AppendLine(PatchCommunityScene());
            return log.ToString().TrimEnd();
        }

        private static string PatchTabScene(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (!File.Exists(path)) return name + ": scene not found (skipped).";
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var notes = new List<string>();

            foreach (var old in Object.FindObjectsByType<CommunityButtonView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (old.GetComponentInParent<BottomNavigationView>(true) != null) continue;
                Object.DestroyImmediate(old.gameObject);
                notes.Add("removed the header Community button");
            }

            var nav = Object.FindFirstObjectByType<BottomNavigationView>(FindObjectsInactive.Include);
            if (nav == null) notes.Add("no bottom navigation found");
            else if (AddCommunityTab(nav)) notes.Add("added the Community tab between Games and Progress");

            if (notes.Count == 0) return name + ": already up to date.";
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return name + ": " + string.Join(", ", notes) + ".";
        }

        private static bool AddCommunityTab(BottomNavigationView nav)
        {
            var so = new SerializedObject(nav);
            var prop = so.FindProperty("buttons");
            var buttons = new List<NavButtonView>();
            for (int i = 0; i < prop.arraySize; i++) buttons.Add(prop.GetArrayElementAtIndex(i).objectReferenceValue as NavButtonView);
            if (buttons.Any(b => b != null && b.Label == "Community")) return false;
            var first = buttons.FirstOrDefault(b => b != null);
            if (first == null) return false;

            int games = buttons.FindIndex(b => b != null && b.Label == "Games");
            int insertAt = games >= 0 ? games + 1 : Mathf.Min(2, buttons.Count);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(NavButtonPrefabPath);
            var go = prefab != null
                ? P.Instantiate(prefab, first.transform.parent, "CommunityButton")
                : Object.Instantiate(first.gameObject, first.transform.parent);
            go.name = "CommunityButton";
            var anchor = insertAt > 0 && buttons[insertAt - 1] != null ? buttons[insertAt - 1].transform : null;
            go.transform.SetSiblingIndex(anchor != null ? anchor.GetSiblingIndex() + 1 : insertAt);

            var view = go.GetComponent<NavButtonView>();
            P.Set(view, ("label", "Community"), ("icon", RoadmapSpriteFactory.Chat), ("selected", false));
            var label = go.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                label.enableAutoSizing = true;
                label.fontSizeMax = label.fontSize;
                label.fontSizeMin = Mathf.Max(14f, label.fontSize * 0.7f);
            }
            view.Apply();
            AddBadge(go);
            if (PrefabUtility.IsPartOfPrefabInstance(go)) P.RecordOverrides(go);

            buttons.Insert(insertAt, view);
            int selected = so.FindProperty("selectedIndex").intValue;
            if (selected >= insertAt) selected++;
            P.Set(nav, ("buttons", buttons.Cast<Object>().ToArray()), ("selectedIndex", selected));
            for (int i = 0; i < buttons.Count; i++)
                if (buttons[i] != null) { buttons[i].SetSelected(i == selected); EditorUtility.SetDirty(buttons[i]); }
            return true;
        }

        private static void AddBadge(GameObject navButton)
        {
            var (badge, badgeLabel) = C.Badge(navButton.transform, "Badge", new Vector2(0.5f, 1f), new Vector2(34, -24));
            badge.SetActive(false);
            var view = navButton.AddComponent<CommunityButtonView>();
            P.Set(view, ("button", navButton.GetComponent<Button>()), ("badge", badge), ("badgeLabel", badgeLabel), ("opensCommunity", false));
        }

        private static string PatchCommunityScene()
        {
            if (!File.Exists(CommunityScenePath)) return "Community: scene not found (build it first).";
            var scene = EditorSceneManager.OpenScene(CommunityScenePath, OpenSceneMode.Single);
            var notes = new List<string>();
            var controller = Object.FindFirstObjectByType<CommunityScreenController>(FindObjectsInactive.Include);
            if (controller == null) return "Community: screen controller not found (skipped).";
            var so = new SerializedObject(controller);
            var chatsPage = so.FindProperty("chatsPage").objectReferenceValue as GameObject;
            var discoverPage = so.FindProperty("discoverPage").objectReferenceValue as GameObject;
            var backButton = so.FindProperty("backButton").objectReferenceValue as Button;

            if (Object.FindFirstObjectByType<BottomNavigationView>(FindObjectsInactive.Include) == null && discoverPage != null)
            {
                BuildBottomNavigation(discoverPage.transform.parent, discoverPage.transform.GetSiblingIndex() + 1);
                foreach (var page in new[] { chatsPage, discoverPage })
                {
                    if (page == null) continue;
                    var rt = (RectTransform)page.transform;
                    rt.offsetMin = new Vector2(rt.offsetMin.x, Mathf.Max(rt.offsetMin.y, NavHeight));
                }
                if (backButton != null)
                {
                    backButton.gameObject.SetActive(false);
                    var title = backButton.transform.parent.Find("Title") as RectTransform;
                    if (title != null) title.offsetMin = new Vector2(60, title.offsetMin.y);
                }
                notes.Add("added the bottom navigation (Community selected) and hid the back button");
            }

            var conversation = Object.FindFirstObjectByType<ConversationPanel>(FindObjectsInactive.Include);
            if (conversation != null)
            {
                var cso = new SerializedObject(conversation);
                if (cso.FindProperty("messageOptions").objectReferenceValue == null)
                {
                    var sheet = BuildMessageOptions(conversation.transform);
                    P.Set(conversation, ("messageOptions", sheet));
                    notes.Add("added the message options (report / delete for me / delete for everyone)");
                }
            }

            if (notes.Count == 0) return "Community: already up to date.";
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "Community: " + string.Join(", ", notes) + ".";
        }

        private static void BuildBottomNavigation(Transform parent, int siblingIndex)
        {
            var nav = P.UI("BottomNavigation", parent);
            nav.transform.SetSiblingIndex(siblingIndex);
            var rt = P.Rect(nav);
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.sizeDelta = new Vector2(0, NavHeight);
            rt.anchoredPosition = Vector2.zero;
            var bg = P.UI("Background", nav.transform);
            P.Stretch(bg, 0, -60, 0, 0);
            C.Role(P.AddSliced(bg, RoadmapTheme.BarBackground, 1f), ThemeRole.Bar).raycastTarget = true;

            var row = P.UI("Buttons", nav.transform);
            P.Stretch(row);
            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 14, 16);
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(NavButtonPrefabPath);
            var items = new (string label, Sprite icon)[]
            {
                ("Learn", RoadmapSpriteFactory.Home), ("Games", RoadmapSpriteFactory.Gamepad), ("Community", RoadmapSpriteFactory.Chat),
                ("Progress", RoadmapSpriteFactory.BarChart), ("Profile", RoadmapSpriteFactory.Avatar),
            };
            var views = new NavButtonView[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                var button = P.Instantiate(prefab, row.transform, items[i].label + "Button");
                views[i] = button.GetComponent<NavButtonView>();
                P.Set(views[i], ("label", items[i].label), ("icon", items[i].icon), ("selected", i == 2));
                if (items[i].label == "Community")
                {
                    var label = button.GetComponentInChildren<TMP_Text>(true);
                    if (label != null) { label.enableAutoSizing = true; label.fontSizeMax = label.fontSize; label.fontSizeMin = Mathf.Max(14f, label.fontSize * 0.7f); }
                    AddBadge(button);
                }
                views[i].Apply();
                P.RecordOverrides(button);
            }
            var view = nav.AddComponent<BottomNavigationView>();
            P.Set(view, ("buttons", views.Cast<Object>().ToArray()), ("selectedIndex", 2));
        }

        private static MessageOptionsSheet BuildMessageOptions(Transform parent)
        {
            var sheet = P.UI("MessageOptions", parent);
            P.Stretch(sheet);
            var dim = P.AddImage(sheet, null, new Color(0.05f, 0.02f, 0.1f, 0.6f));
            dim.raycastTarget = true;
            C.Role(dim, ThemeRole.None);
            var backdrop = sheet.AddComponent<Button>();
            backdrop.transition = Selectable.Transition.None;

            var card = P.UI("Card", sheet.transform);
            P.SetAnchors(card, new Vector2(0, 0), new Vector2(1, 0), new Vector2(24, 24), new Vector2(-24, 24 + 760));
            P.Card(card, 1.1f, P.Hex("#2F2150")).raycastTarget = true;
            var blocker = card.AddComponent<Button>();
            blocker.transition = Selectable.Transition.None;

            var list = P.UI("Options", card.transform);
            P.Stretch(list);
            C.VerticalList(list, 14, new RectOffset(30, 30, 30, 30), false);
            var previewBlock = P.Block(list.transform, "Preview", 90);
            var preview = C.Label(previewBlock.transform, "Label", "Message", P.bodyFont, 28, ThemeRole.TextSecondary, TextAlignmentOptions.MidlineLeft, FontStyles.Italic);
            P.Stretch(preview.gameObject, 8, 0, 8, 0);
            preview.overflowMode = TextOverflowModes.Ellipsis;
            preview.richText = false;

            Button Row(string name, string text, bool filled, ThemeRole? labelRole = null)
            {
                var block = P.Block(list.transform, name + "Row", 100);
                var (button, label) = C.SmallButton(block.transform, name, text, filled);
                P.Stretch(button.gameObject);
                label.fontSizeMax = 32;
                if (labelRole.HasValue) C.Role(label, labelRole.Value);
                return button;
            }
            var report = Row("ReportButton", "Report message", false);
            var retry = Row("RetryButton", "Try sending again", false);
            var forMe = Row("DeleteForMeButton", "Delete for me", false);
            var forEveryone = Row("DeleteForEveryoneButton", "Delete for everyone", false, ThemeRole.Error);
            var cancel = Row("CancelButton", "Cancel", true);

            var view = sheet.AddComponent<MessageOptionsSheet>();
            P.Set(view, ("previewLabel", preview), ("reportButton", report), ("retryButton", retry), ("deleteForMeButton", forMe),
                ("deleteForEveryoneButton", forEveryone), ("cancelButton", cancel), ("backdropButton", backdrop));
            sheet.SetActive(false);
            return view;
        }
    }
}
