using System.Collections.Generic;
using System.IO;
using System.Text;
using SawtakBeidak.Community.UI;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.Roadmap;
using SawtakBeidak.Theming;
using SawtakBeidak.UI;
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
    internal static class FollowersBuilder
    {
        private const string Title = "Idak Sawtak";
        private const string CommunityScenePath = "Assets/Scenes/Community.unity";
        private const string ProfileScenePath = "Assets/Scenes/Profile.unity";
        private const string RowPrefabPath = "Assets/Prefabs/Community/FollowRow.prefab";
        private const float CountsHeight = 130f;

        [MenuItem("Idak Sawtak/Community/Apply Followers (keeps your edits)", priority = 194)]
        public static void Menu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            P.LoadAssets();
            EditorUtility.DisplayDialog(Title, ApplyAll(), "OK");
        }

        internal static bool Additive;
        private static readonly List<UnityEngine.SceneManagement.Scene> additiveScenes = new List<UnityEngine.SceneManagement.Scene>();

        internal static UnityEngine.SceneManagement.Scene OpenForPatch(string path)
        {
            if (!Additive) return EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var loaded = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(path);
            if (loaded.IsValid() && loaded.isLoaded) return loaded;
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            additiveScenes.Add(scene);
            return scene;
        }

        internal static void CloseAdditiveScenes()
        {
            foreach (var scene in additiveScenes)
                if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
            additiveScenes.Clear();
        }

        internal static T FindIn<T>(UnityEngine.SceneManagement.Scene scene) where T : Component
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var found = root.GetComponentInChildren<T>(true);
                if (found != null) return found;
            }
            return null;
        }

        private static IEnumerable<TMP_Text> LabelsIn(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
                foreach (var label in root.GetComponentsInChildren<TMP_Text>(true))
                    yield return label;
        }

        internal static string ApplyAll()
        {
            var log = new StringBuilder();
            var prefabs = C.EnsurePrefabs(false);
            bool created = AssetDatabase.LoadAssetAtPath<GameObject>(RowPrefabPath) == null;
            var row = P.EnsurePrefab(RowPrefabPath, false, () => BuildRow(prefabs)).GetComponent<FollowRowView>();
            log.AppendLine(created ? "FollowRow prefab: created." : "FollowRow prefab: kept as you edited it.");
            log.AppendLine(PatchCommunity(row));
            log.AppendLine(PatchProfile(row));
            log.AppendLine(PatchNotificationSettings());
            return log.ToString().TrimEnd();
        }

        private static string PatchCommunity(FollowRowView rowPrefab)
        {
            if (!File.Exists(CommunityScenePath)) return "Community: scene not found (build it first).";
            var scene = OpenForPatch(CommunityScenePath);
            var controller = FindIn<CommunityScreenController>(scene);
            if (controller == null) return "Community: screen controller not found (skipped).";
            var notes = new List<string>();
            var so = new SerializedObject(controller);
            var profilePanel = so.FindProperty("profilePanel").objectReferenceValue as UserProfilePanel;

            if (profilePanel != null && new SerializedObject(profilePanel).FindProperty("counts").objectReferenceValue == null)
            {
                var card = profilePanel.transform.Find("Card") as RectTransform;
                if (card == null) notes.Add("profile card not found, counts skipped");
                else
                {
                    var counts = BuildProfilePanelCounts(card);
                    P.Set(profilePanel, ("counts", counts));
                    notes.Add("added Followers / Following / Friends to the profile card");
                }
            }

            var list = so.FindProperty("followListPanel").objectReferenceValue as FollowListPanel;
            if (list == null && profilePanel != null)
            {
                list = BuildListPanel(profilePanel.transform.parent, rowPrefab, "FollowListPanel");
                list.transform.SetSiblingIndex(profilePanel.transform.GetSiblingIndex() + 1);
                P.Set(controller, ("followListPanel", list));
                notes.Add("added the followers list panel");
            }

            var removeLabel = profilePanel != null ? profilePanel.transform.Find("Card/Links/RemoveFriendButton/Label")?.GetComponent<TMP_Text>() : null;
            if (removeLabel != null && removeLabel.text == "Remove friend")
            {
                removeLabel.text = "Unfollow";
                EditorUtility.SetDirty(removeLabel);
                notes.Add("renamed Remove friend to Unfollow");
            }
            var primaryLabel = profilePanel != null ? profilePanel.transform.Find("Card/PrimaryButton/Face/Label")?.GetComponent<TMP_Text>() : null;
            if (primaryLabel != null && primaryLabel.text == "Add friend")
            {
                primaryLabel.text = "Follow";
                EditorUtility.SetDirty(primaryLabel);
            }
            var relationLabel = profilePanel != null ? profilePanel.transform.Find("Card/Relation")?.GetComponent<TMP_Text>() : null;
            if (relationLabel != null && relationLabel.text == "Not friends yet")
            {
                relationLabel.text = "You don't follow each other";
                EditorUtility.SetDirty(relationLabel);
            }

            var renames = new Dictionary<string, string>
            {
                ["Friend requests"] = "Follows you",
                ["Sent requests"] = "You follow",
            };
            int renamed = 0;
            foreach (var label in LabelsIn(scene))
            {
                if (!renames.TryGetValue(label.text, out var text) || label.GetComponentInParent<FollowListPanel>(true) != null) continue;
                label.text = text;
                EditorUtility.SetDirty(label);
                renamed++;
            }
            if (renamed > 0) notes.Add("renamed the request sections to Follows you / You follow");

            if (notes.Count == 0) return "Community: already up to date.";
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "Community: " + string.Join(", ", notes) + ".";
        }

        private static string PatchProfile(FollowRowView rowPrefab)
        {
            if (!File.Exists(ProfileScenePath)) return "Profile: scene not found (build it first).";
            var scene = OpenForPatch(ProfileScenePath);
            var controller = FindIn<ProfileScreenController>(scene);
            if (controller == null) return "Profile: screen controller not found (skipped).";
            var notes = new List<string>();
            var so = new SerializedObject(controller);

            if (so.FindProperty("socialCounts").objectReferenceValue == null)
            {
                var profileCard = FindDeep(controller.transform.root, "ProfileCard");
                if (profileCard == null) notes.Add("ProfileCard not found, counts skipped");
                else
                {
                    var block = P.Block(profileCard.parent, "SocialCard", 170);
                    block.transform.SetSiblingIndex(profileCard.GetSiblingIndex() + 1);
                    P.Card(block, 1.4f);
                    var counts = BuildCounts(block.transform, "SocialCounts");
                    P.Stretch(counts.gameObject, 20, 16, 20, 16);
                    P.Set(controller, ("socialCounts", counts));
                    notes.Add("added the Followers / Following / Friends card under your profile");
                }
            }

            if (so.FindProperty("followListPanel").objectReferenceValue == null)
            {
                var editPanel = so.FindProperty("editPanel").objectReferenceValue as Component;
                var parent = editPanel != null ? editPanel.transform.parent : controller.transform;
                var list = BuildListPanel(parent, rowPrefab, "FollowListPanel");
                if (editPanel != null) list.transform.SetSiblingIndex(editPanel.transform.GetSiblingIndex());
                P.Set(controller, ("followListPanel", list));
                notes.Add("added the followers list panel");
            }

            if (notes.Count == 0) return "Profile: already up to date.";
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "Profile: " + string.Join(", ", notes) + ".";
        }

        private static string PatchNotificationSettings()
        {
            const string path = "Assets/Scenes/NotificationSettings.unity";
            if (!File.Exists(path)) return "Notification Settings: scene not found (skipped).";
            var scene = OpenForPatch(path);
            int changed = 0;
            foreach (var label in LabelsIn(scene))
            {
                if (label.text != "Friend requests and accepted requests.") continue;
                label.text = "New followers and new friends.";
                EditorUtility.SetDirty(label);
                changed++;
            }
            if (changed == 0) return "Notification Settings: already up to date.";
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "Notification Settings: Friends row now describes followers and friends.";
        }

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            foreach (var go in root.gameObject.scene.GetRootGameObjects())
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                    if (t.name == name) return t;
            return null;
        }

        private static SocialCountsView BuildProfilePanelCounts(RectTransform card)
        {
            float cardTop = card.rect.yMax;
            float below = 0f;
            foreach (var childName in new[] { "Mutual", "Interests", "Bio", "Relation", "Handle", "Name" })
            {
                var child = card.Find(childName) as RectTransform;
                if (child == null || !child.gameObject.activeSelf) continue;
                below = cardTop - CardSpaceBottom(card, child);
                break;
            }
            float top = below + 16f;
            float lowestTopOfBottom = float.MaxValue;
            foreach (var childName in new[] { "PrimaryButton", "SecondaryButton", "Links" })
            {
                var child = card.Find(childName) as RectTransform;
                if (child == null) continue;
                lowestTopOfBottom = Mathf.Min(lowestTopOfBottom, cardTop - CardSpaceTop(card, child));
            }
            float needed = top + CountsHeight + 24f;
            if (lowestTopOfBottom != float.MaxValue && needed > lowestTopOfBottom)
                card.sizeDelta = new Vector2(card.sizeDelta.x, card.sizeDelta.y + (needed - lowestTopOfBottom));

            var counts = BuildCounts(card, "SocialCounts");
            P.SetAnchors(counts.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -top - CountsHeight), new Vector2(-60, -top));
            return counts;
        }

        private static float CardSpaceBottom(RectTransform card, RectTransform child)
        {
            var corners = new Vector3[4];
            child.GetWorldCorners(corners);
            return card.InverseTransformPoint(corners[0]).y;
        }

        private static float CardSpaceTop(RectTransform card, RectTransform child)
        {
            var corners = new Vector3[4];
            child.GetWorldCorners(corners);
            return card.InverseTransformPoint(corners[1]).y;
        }

        private static SocialCountsView BuildCounts(Transform parent, string name)
        {
            var root = P.UI(name, parent);
            var refs = new List<(string, object)>();
            var items = new[] { ("Followers", "followers"), ("Following", "following"), ("Friends", "friends") };
            for (int i = 0; i < items.Length; i++)
            {
                var (title, key) = items[i];
                var cell = P.UI(title + "Button", root.transform);
                P.SetAnchors(cell, new Vector2(i / 3f, 0), new Vector2((i + 1) / 3f, 1), new Vector2(6, 0), new Vector2(-6, 0));
                var background = P.AddSliced(cell, RoadmapTheme.PillBackground, 1.6f);
                background.raycastTarget = true;
                C.Role(background, ThemeRole.Pill);
                var count = C.Label(cell.transform, "Count", "0", P.headingFont, 46, ThemeRole.TextPrimary, TextAlignmentOptions.Bottom, FontStyles.Bold);
                P.SetAnchors(count.gameObject, new Vector2(0, 0.45f), new Vector2(1, 1), new Vector2(8, 0), new Vector2(-8, -8));
                C.OneLine(count);
                var caption = C.Label(cell.transform, "Title", title, P.bodyFont, 26, ThemeRole.TextSecondary, TextAlignmentOptions.Top, FontStyles.Bold);
                P.SetAnchors(caption.gameObject, new Vector2(0, 0), new Vector2(1, 0.45f), new Vector2(8, 8), new Vector2(-8, 0));
                caption.enableAutoSizing = true;
                caption.fontSizeMin = 18;
                caption.fontSizeMax = 26;
                C.OneLine(caption);
                var button = cell.AddComponent<Button>();
                button.targetGraphic = background;
                button.colors = P.TintColors();
                cell.AddComponent<AccessibleLabel>().Text = "Show " + title.ToLowerInvariant();
                refs.Add((key + "Button", button));
                refs.Add((key + "Count", count));
            }
            var view = root.AddComponent<SocialCountsView>();
            P.Set(view, refs.ToArray());
            return view;
        }

        private static FollowListPanel BuildListPanel(Transform parent, FollowRowView rowPrefab, string name)
        {
            var panel = P.UI(name, parent);
            P.Stretch(panel);
            var dim = P.AddImage(panel, null, new Color(0.05f, 0.02f, 0.1f, 0.72f));
            dim.raycastTarget = true;
            C.Role(dim, ThemeRole.None);
            var backdrop = panel.AddComponent<Button>();
            backdrop.transition = Selectable.Transition.None;

            var card = P.UI("Card", panel.transform);
            P.SetAnchors(card, new Vector2(0, 0), new Vector2(1, 1), new Vector2(40, 140), new Vector2(-40, -160));
            P.Card(card, 1.1f, P.Hex("#2F2150")).raycastTarget = true;
            card.AddComponent<Button>().transition = Selectable.Transition.None;

            var title = C.Label(card.transform, "Title", "Followers", P.headingFont, 48, ThemeRole.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(140, -130), new Vector2(-140, -30));
            C.OneLine(title);
            var close = P.IconButton(card.transform, "CloseButton", P.close, RoadmapTheme.TextSecondary, 40);
            P.Place(close.gameObject, new Vector2(1, 1), new Vector2(-70, -80), new Vector2(96, 96));
            close.gameObject.AddComponent<AccessibleLabel>().Text = "Close";

            var tabs = P.UI("Tabs", card.transform);
            P.SetAnchors(tabs, new Vector2(0, 1), new Vector2(1, 1), new Vector2(30, -250), new Vector2(-30, -140));
            var tabNames = new[] { "Followers", "Following", "Friends" };
            var tabButtons = new Button[3];
            var highlights = new GameObject[3];
            for (int i = 0; i < 3; i++)
            {
                var (button, _, label, badge, _) = C.Tab(tabs.transform, tabNames[i] + "Tab", tabNames[i], i / 3f, (i + 1) / 3f, false);
                Object.DestroyImmediate(badge);
                label.fontSize = 34;
                C.Role(label, ThemeRole.TextSecondary);
                var underline = P.UI("Selected", button.transform);
                P.SetAnchors(underline, new Vector2(0.15f, 0), new Vector2(0.85f, 0), new Vector2(0, 0), new Vector2(0, 8));
                C.Role(P.AddImage(underline, null, RoadmapTheme.CompletedFace), ThemeRole.Completed);
                underline.SetActive(i == 0);
                tabButtons[i] = button;
                highlights[i] = underline;
            }

            var (searchGo, search) = C.InputBox(card.transform, "Search", "Search by name or @username", 40, TMP_InputField.LineType.SingleLine, RoadmapSpriteFactory.Search);
            P.SetAnchors(searchGo, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -380), new Vector2(-40, -270));

            var (_, listRoot) = P.ScrollView(card.transform, "ListScroll", 30, 150, 30, 400);
            C.VerticalList(listRoot.gameObject, 14, new RectOffset(0, 0, 4, 20), true);

            var state = C.Label(card.transform, "State", "", P.bodyFont, 32, ThemeRole.TextSecondary, TextAlignmentOptions.Center);
            P.SetAnchors(state.gameObject, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(80, -120), new Vector2(-80, 120));
            state.gameObject.SetActive(false);
            var loading = C.Spinner(card.transform, "Loading", new Vector2(0.5f, 0.5f), new Vector2(0, 160), 72);
            loading.SetActive(false);

            var total = C.Label(card.transform, "Total", "", P.bodyFont, 28, ThemeRole.TextSecondary, TextAlignmentOptions.MidlineLeft);
            P.SetAnchors(total.gameObject, new Vector2(0, 0), new Vector2(0.5f, 0), new Vector2(50, 40), new Vector2(0, 120));
            C.OneLine(total);
            var (more, _) = C.SmallButton(card.transform, "LoadMoreButton", "Show more", false);
            P.Place(more.gameObject, new Vector2(1, 0), new Vector2(-180, 80), new Vector2(280, 72));
            more.gameObject.SetActive(false);

            var view = panel.AddComponent<FollowListPanel>();
            P.Set(view, ("closeButton", close), ("backdropButton", backdrop), ("titleLabel", title),
                ("followersTab", tabButtons[0]), ("followingTab", tabButtons[1]), ("friendsTab", tabButtons[2]), ("tabHighlights", highlights),
                ("searchInput", search), ("listRoot", listRoot), ("rowPrefab", rowPrefab), ("loadMoreButton", more),
                ("loadingIndicator", loading), ("stateLabel", state), ("totalLabel", total));
            panel.SetActive(false);
            return view;
        }

        private static GameObject BuildRow(CommunityBuilder.Prefabs prefabs)
        {
            var root = P.UI("FollowRow", null);
            P.Rect(root).sizeDelta = new Vector2(940, 150);
            var le = root.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = 150;
            var border = P.Card(root, 1.4f);
            border.raycastTarget = true;
            var open = root.AddComponent<Button>();
            open.targetGraphic = border;
            open.colors = P.TintColors();

            var avatar = P.Instantiate(prefabs.Avatar, root.transform, "Avatar");
            P.Place(avatar, new Vector2(0, 0.5f), new Vector2(90, 0), new Vector2(110, 110));

            var name = C.Label(root.transform, "Name", "Display Name", P.bodyFont, 34, ThemeRole.TextPrimary, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(name.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(170, 2), new Vector2(-260, -18));
            C.OneLine(name);
            var handle = C.Label(root.transform, "Handle", "@username", P.bodyFont, 27, ThemeRole.Accent, TextAlignmentOptions.TopLeft);
            P.SetAnchors(handle.gameObject, new Vector2(0, 0), new Vector2(0.62f, 0.5f), new Vector2(170, 14), new Vector2(0, -4));
            C.OneLine(handle);

            var badge = P.UI("FriendsBadge", root.transform);
            P.SetAnchors(badge, new Vector2(0.62f, 0), new Vector2(1, 0.5f), new Vector2(6, 18), new Vector2(-260, -6));
            C.Role(P.AddSliced(badge, RoadmapTheme.CompletedFace, 2.4f), ThemeRole.AccentSoft);
            var badgeLabel = C.Label(badge.transform, "Label", "Friends", P.bodyFont, 22, ThemeRole.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(badgeLabel.gameObject, 6, 0, 6, 0);
            badgeLabel.enableAutoSizing = true;
            badgeLabel.fontSizeMin = 14;
            badgeLabel.fontSizeMax = 22;
            badge.SetActive(false);

            var (follow, followLabel) = C.SmallButton(root.transform, "FollowButton", "Follow", true);
            P.Place(follow.gameObject, new Vector2(1, 0.5f), new Vector2(-130, 0), new Vector2(220, 70));
            var (following, _) = C.SmallButton(root.transform, "FollowingButton", "Following", false);
            P.Place(following.gameObject, new Vector2(1, 0.5f), new Vector2(-130, 0), new Vector2(220, 70));
            following.gameObject.AddComponent<AccessibleLabel>().Text = "Following. Tap to unfollow";
            following.gameObject.SetActive(false);
            var busy = C.Spinner(root.transform, "Busy", new Vector2(1, 0.5f), new Vector2(-130, 0), 50);
            busy.SetActive(false);

            var view = root.AddComponent<FollowRowView>();
            P.Set(view, ("avatar", avatar.GetComponent<AvatarView>()), ("nameLabel", name), ("handleLabel", handle), ("friendsBadge", badge),
                ("openButton", open), ("followButton", follow), ("followLabel", followLabel), ("followingButton", following), ("busyIndicator", busy));
            return root;
        }
    }
}
