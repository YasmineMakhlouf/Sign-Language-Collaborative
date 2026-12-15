using System;
using System.IO;
using System.Linq;
using SawtakBeidak.Community;
using SawtakBeidak.Community.UI;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.Roadmap;
using SawtakBeidak.Theming;
using SawtakBeidak.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using P = SawtakBeidak.EditorTools.ProfileBuilder;

namespace SawtakBeidak.EditorTools
{
    public static class CommunityBuilder
    {
        private const string Title = "Idak Sawtak";
        private const string ScenePath = "Assets/Scenes/Community.unity";
        private const string RoadmapScenePath = "Assets/Scenes/Roadmap.unity";
        private const string PrefabFolder = "Assets/Prefabs/Community";
        private const string AvatarPrefabPath = "Assets/Prefabs/Profile/Avatar.prefab";
        private const string TogglePrefabPath = "Assets/Prefabs/Profile/ToggleSwitch.prefab";
        private const float HeaderHeight = 190f;
        private const float TabsHeight = 110f;
        internal const float Side = 60f;

        internal sealed class Prefabs
        {
            public GameObject Avatar, Toggle, UserCard, ConversationRow, MessageBubble;
        }

        [MenuItem("Idak Sawtak/Community/Build Community Scene", priority = 190)]
        public static void BuildScene() => Run(false);

        [MenuItem("Idak Sawtak/Community/Rebuild Community Scene + Prefabs (Overwrite)", priority = 191)]
        public static void RebuildEverything()
        {
            if (EditorUtility.DisplayDialog(Title, "This regenerates Community.unity AND the prefabs in Assets/Prefabs/Community. Continue?", "Rebuild", "Cancel"))
                Run(true);
        }

        [MenuItem("Idak Sawtak/Community/Open Community Scene", priority = 192)]
        public static void OpenScene()
        {
            if (!File.Exists(ScenePath))
                EditorUtility.DisplayDialog(Title, "Community.unity doesn't exist yet. Use Build Community Scene first.", "OK");
            else if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        private static void Run(bool overwritePrefabs)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog(Title,
                    "Community.unity already exists and will be regenerated (manual scene edits are lost)." +
                    (overwritePrefabs ? " Prefabs are regenerated too." : " Prefabs are kept."), "Regenerate", "Cancel"))
                return;

            string step = "loading assets";
            string roadmapResult;
            try
            {
                EditorUtility.DisplayProgressBar(Title, "Preparing assets…", 0.1f);
                P.LoadAssets();

                step = "creating the scene";
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

                step = "creating prefabs";
                EditorUtility.DisplayProgressBar(Title, "Creating prefabs…", 0.4f);
                var prefabs = EnsurePrefabs(overwritePrefabs);

                step = "building the Community screen";
                EditorUtility.DisplayProgressBar(Title, "Building the Community screen…", 0.7f);
                BuildSceneContents(prefabs);

                step = "saving Community.unity";
                EditorSceneManager.SaveScene(scene, ScenePath);

                step = "updating Build Settings";
                RegisterScene();

                step = "adding Community to the bottom navigation and the message options";
                roadmapResult = CommunityPatches.ApplyAll();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.ClearProgressBar();
                EditorUtility.DisplayDialog(Title, $"Failed while {step}.\n\n{e.GetType().Name}: {e.Message}", "OK");
                return;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            EditorUtility.DisplayDialog(Title, "Community.unity is ready and in Build Settings.\n\n" + roadmapResult, "OK");
        }

        private static void RegisterScene()
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            int index = scenes.FindIndex(s => s.path == ScenePath);
            if (index >= 0) scenes[index] = new EditorBuildSettingsScene(ScenePath, true);
            else scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
        }

        [Obsolete("Community is a bottom-navigation tab now. Use CommunityPatches.ApplyAll().")]
        internal static string PatchRoadmapScene()
        {
            if (!File.Exists(RoadmapScenePath)) return "Roadmap.unity not found: the Community button was not added.";
            var scene = EditorSceneManager.OpenScene(RoadmapScenePath, OpenSceneMode.Single);
            if (Object.FindFirstObjectByType<CommunityButtonView>(FindObjectsInactive.Include) != null)
                return "Roadmap.unity already has the Community button (left as you placed it).";

            var header = Object.FindFirstObjectByType<RoadmapHeaderView>(FindObjectsInactive.Include);
            if (header == null) return "Roadmap header not found: the Community button was not added.";

            var root = P.UI("CommunityButton", header.transform);
            var rt = P.Rect(root);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1);
            rt.anchoredPosition = new Vector2(-196, -160);
            rt.sizeDelta = new Vector2(236, 76);
            var background = P.AddSliced(root, RoadmapTheme.PillBackground, 1.4f);
            background.raycastTarget = true;
            Role(background, ThemeRole.Pill);
            Role(P.Shape(root.transform, "Icon", RoadmapSpriteFactory.Chat, RoadmapTheme.CardIconCircle, new Vector2(0, 0.5f), new Vector2(44, 0), new Vector2(46, 46)), ThemeRole.AccentSoft);
            var label = P.Text(root.transform, "Label", "Community", P.bodyFont, 28, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.SetAnchors(label.gameObject, Vector2.zero, Vector2.one, new Vector2(78, 0), new Vector2(-12, 0));
            Role(label, ThemeRole.TextPrimary);

            var (badge, badgeLabel) = Badge(root.transform, "Badge", new Vector2(1, 1), new Vector2(-6, -6));
            badge.SetActive(false);

            var button = root.AddComponent<Button>();
            button.targetGraphic = background;
            button.colors = P.TintColors();
            var view = root.AddComponent<CommunityButtonView>();
            P.Set(view, ("button", button), ("badge", badge), ("badgeLabel", badgeLabel));

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "Roadmap.unity: Community button added to the header (top right, under the gems counter). Nothing else was changed.";
        }

        internal static Prefabs EnsurePrefabs(bool overwrite)
        {
            RoadmapSpriteFactory.EnsureFolder(PrefabFolder);
            var avatar = AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath);
            var toggle = AssetDatabase.LoadAssetAtPath<GameObject>(TogglePrefabPath);
            if (avatar == null || toggle == null)
                throw new InvalidOperationException("Profile prefabs not found. Run Idak Sawtak > Profile > Build Profile Scene once first.");

            var prefabs = new Prefabs { Avatar = avatar, Toggle = toggle };
            prefabs.UserCard = P.EnsurePrefab(PrefabFolder + "/UserCard.prefab", overwrite, () => BuildUserCard(prefabs));
            prefabs.ConversationRow = P.EnsurePrefab(PrefabFolder + "/ConversationRow.prefab", overwrite, () => BuildConversationRow(prefabs));
            prefabs.MessageBubble = P.EnsurePrefab(PrefabFolder + "/MessageBubble.prefab", overwrite, BuildMessageBubble);
            return prefabs;
        }

        private static GameObject BuildUserCard(Prefabs prefabs)
        {
            var root = P.UI("UserCard", null);
            P.Rect(root).sizeDelta = new Vector2(960, 170);
            var le = root.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = 170;
            var border = P.Card(root, 1.4f);
            border.raycastTarget = true;
            var open = root.AddComponent<Button>();
            open.targetGraphic = border;
            open.colors = P.TintColors();

            var avatar = P.Instantiate(prefabs.Avatar, root.transform, "Avatar");
            P.Place(avatar, new Vector2(0, 0.5f), new Vector2(100, 0), new Vector2(120, 120));

            var name = Label(root.transform, "Name", "Display Name", P.bodyFont, 36, ThemeRole.TextPrimary, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(name.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(186, -76), new Vector2(-270, -22));
            OneLine(name);
            var handle = Label(root.transform, "Handle", "@username", P.bodyFont, 28, ThemeRole.Accent, TextAlignmentOptions.MidlineLeft);
            P.SetAnchors(handle.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(186, -112), new Vector2(-270, -76));
            OneLine(handle);
            var detail = Label(root.transform, "Detail", "2 mutual friends", P.bodyFont, 25, ThemeRole.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(detail.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(186, -150), new Vector2(-270, -114));
            OneLine(detail);

            var (primary, primaryLabel) = SmallButton(root.transform, "PrimaryButton", "Add", true);
            P.Place(primary.gameObject, new Vector2(1, 0.5f), new Vector2(-132, 36), new Vector2(210, 64));
            var (secondary, secondaryLabel) = SmallButton(root.transform, "SecondaryButton", "Decline", false);
            P.Place(secondary.gameObject, new Vector2(1, 0.5f), new Vector2(-132, -36), new Vector2(210, 64));
            var busy = Spinner(root.transform, "Busy", new Vector2(1, 0.5f), new Vector2(-132, 0), 56);
            busy.SetActive(false);

            var view = root.AddComponent<UserCardView>();
            P.Set(view, ("avatar", avatar.GetComponent<AvatarView>()), ("nameLabel", name), ("handleLabel", handle), ("detailLabel", detail),
                ("openButton", open), ("primaryButton", primary), ("primaryLabel", primaryLabel),
                ("secondaryButton", secondary), ("secondaryLabel", secondaryLabel), ("busyIndicator", busy));
            return root;
        }

        private static GameObject BuildConversationRow(Prefabs prefabs)
        {
            var root = P.UI("ConversationRow", null);
            P.Rect(root).sizeDelta = new Vector2(960, 150);
            var le = root.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = 150;
            var border = P.Card(root, 1.4f);
            border.raycastTarget = true;
            var button = root.AddComponent<Button>();
            button.targetGraphic = border;
            button.colors = P.TintColors();

            var avatar = P.Instantiate(prefabs.Avatar, root.transform, "Avatar");
            P.Place(avatar, new Vector2(0, 0.5f), new Vector2(96, 0), new Vector2(112, 112));

            var name = Label(root.transform, "Name", "Display Name", P.bodyFont, 36, ThemeRole.TextPrimary, TextAlignmentOptions.BottomLeft);
            P.SetAnchors(name.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(178, 2), new Vector2(-190, -16));
            OneLine(name);
            var preview = Label(root.transform, "Preview", "Last message", P.bodyFont, 28, ThemeRole.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(preview.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(178, 16), new Vector2(-120, -4));
            OneLine(preview);
            preview.richText = false;
            var time = Label(root.transform, "Time", "14:05", P.bodyFont, 25, ThemeRole.TextSecondary, TextAlignmentOptions.BottomRight);
            P.SetAnchors(time.gameObject, new Vector2(1, 0.5f), new Vector2(1, 1), new Vector2(-200, 2), new Vector2(-34, -18));

            var badge = P.UI("UnreadBadge", root.transform);
            P.Place(badge, new Vector2(1, 0.5f), new Vector2(-70, -30), new Vector2(64, 50));
            Role(P.AddSliced(badge, RoadmapTheme.CompletedFace, 2.4f), ThemeRole.Completed);
            var badgeLabel = Label(badge.transform, "Count", "3", P.bodyFont, 26, ThemeRole.OnAccent, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(badgeLabel.gameObject);
            badge.SetActive(false);

            var view = root.AddComponent<ConversationRowView>();
            P.Set(view, ("avatar", avatar.GetComponent<AvatarView>()), ("nameLabel", name), ("previewLabel", preview), ("timeLabel", time),
                ("unreadBadge", badge), ("unreadLabel", badgeLabel), ("button", button));
            return root;
        }

        private static GameObject BuildMessageBubble()
        {
            var root = P.UI("MessageBubble", null);
            P.Rect(root).sizeDelta = new Vector2(1080, 120);
            var le = root.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = 120;

            var bubble = P.UI("Bubble", root.transform);
            P.Place(bubble, new Vector2(1, 0.5f), new Vector2(-40, 0), new Vector2(420, 108));
            P.Rect(bubble).pivot = new Vector2(1, 0.5f);
            var background = P.AddSliced(bubble, RoadmapTheme.CompletedFace, 1.6f);
            background.raycastTarget = true;
            Role(background, ThemeRole.None);
            var button = bubble.AddComponent<Button>();
            button.targetGraphic = background;
            button.transition = Selectable.Transition.None;

            var body = Label(bubble.transform, "Body", "Message", P.bodyFont, 36, ThemeRole.None, TextAlignmentOptions.TopLeft);
            P.Stretch(body.gameObject, 30, 52, 30, 18);
            body.textWrappingMode = TextWrappingModes.Normal;
            body.richText = false;
            var meta = Label(bubble.transform, "Meta", "14:05 · Sent", P.bodyFont, 22, ThemeRole.None, TextAlignmentOptions.BottomRight);
            P.SetAnchors(meta.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(30, 14), new Vector2(-30, 48));
            meta.textWrappingMode = TextWrappingModes.NoWrap;

            var view = root.AddComponent<MessageBubbleView>();
            P.Set(view, ("layout", le), ("bubble", P.Rect(bubble)), ("background", background), ("bodyLabel", body),
                ("metaLabel", meta), ("bubbleButton", button));
            return root;
        }

        private static void BuildSceneContents(Prefabs prefabs)
        {
            var cameraGo = new GameObject("Main Camera", typeof(Camera));
            cameraGo.tag = "MainCamera";
            cameraGo.transform.position = new Vector3(0, 0, -10);
            var cam = cameraGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = RoadmapTheme.Background;

            var eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            AuthScreensBuilder.AssignDefaultUIActions(eventSystem.GetComponent<InputSystemUIInputModule>());

            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)) { layer = 5 };
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referencePixelsPerUnit = 100;

            var background = P.UI("Background", canvasGo.transform);
            P.Stretch(background);
            Role(P.AddImage(background, null, RoadmapTheme.Background), ThemeRole.Background);
            var glows = P.UI("BackgroundGlows", canvasGo.transform);
            P.Stretch(glows);
            Role(P.Shape(glows.transform, "Glow", P.glow, P.WithAlpha(RoadmapTheme.CompletedFace, 0.16f), new Vector2(0.75f, 0.8f), Vector2.zero, new Vector2(1100, 1100)), ThemeRole.Completed);

            var safeArea = P.UI("SafeArea", canvasGo.transform);
            P.Stretch(safeArea);
            safeArea.AddComponent<SafeAreaFitter>();

            var header = P.UI("Header", safeArea.transform);
            var headerRt = P.Rect(header);
            headerRt.anchorMin = new Vector2(0, 1);
            headerRt.anchorMax = new Vector2(1, 1);
            headerRt.pivot = new Vector2(0.5f, 1);
            headerRt.sizeDelta = new Vector2(0, HeaderHeight);
            var backButton = CircleButton(header.transform, "BackButton", RoadmapSpriteFactory.ChevronLeft, new Vector2(0, 0.5f), new Vector2(Side + 52, 0), 104, 48);
            var title = Label(header.transform, "Title", "Community", P.headingFont, 56, ThemeRole.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 0), new Vector2(1, 1), new Vector2(196, 0), new Vector2(-420, 0));
            OneLine(title);

            var pill = P.UI("ConnectionPill", header.transform);
            P.Place(pill, new Vector2(1, 0.5f), new Vector2(-292, 0), new Vector2(240, 64));
            Role(P.AddSliced(pill, RoadmapTheme.PillBackground, 1.8f), ThemeRole.Pill);
            var dot = P.Shape(pill.transform, "Dot", P.circle, P.Hex("#FFC857"), new Vector2(0, 0.5f), new Vector2(34, 0), new Vector2(20, 20));
            Role(dot, ThemeRole.None);
            var connection = Label(pill.transform, "Label", "Connecting…", P.bodyFont, 25, ThemeRole.TextSecondary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.SetAnchors(connection.gameObject, Vector2.zero, Vector2.one, new Vector2(56, 0), new Vector2(-10, 0));
            OneLine(connection);
            var settingsButton = CircleButton(header.transform, "SettingsButton", P.gear, new Vector2(1, 0.5f), new Vector2(-Side - 52, 0), 104, 50);

            var tabs = P.UI("Tabs", safeArea.transform);
            P.SetAnchors(tabs, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -HeaderHeight - TabsHeight), new Vector2(-Side, -HeaderHeight));
            Role(P.AddSliced(tabs, RoadmapTheme.PillBackground, 1.2f), ThemeRole.Pill);
            var (chatsTab, chatsTabBg, chatsTabLabel, chatsBadge, chatsBadgeLabel) = Tab(tabs.transform, "ChatsTab", "Chats", 0f, 0.5f, true);
            var (discoverTab, discoverTabBg, discoverTabLabel, discoverBadge, discoverBadgeLabel) = Tab(tabs.transform, "DiscoverTab", "Discover", 0.5f, 1f, false);
            float pageTop = HeaderHeight + TabsHeight + 24;

            var chatsPage = P.UI("ChatsPage", safeArea.transform);
            P.Stretch(chatsPage, 0, 0, 0, pageTop);
            var chatSearch = SearchBox(chatsPage.transform, "ChatSearch", "Search chats", 50);
            var (_, conversationsRoot) = P.ScrollView(chatsPage.transform, "ChatsScroll", 0, 0, 0, 134);
            VerticalList(conversationsRoot.gameObject, 16, new RectOffset((int)Side, (int)Side, 6, 260), true);
            var chatsLoading = Spinner(chatsPage.transform, "Loading", new Vector2(0.5f, 0.62f), Vector2.zero, 90);
            var (chatsEmpty, chatsEmptyLabel, chatsEmptyButton) = EmptyState(chatsPage.transform, "EmptyState", RoadmapSpriteFactory.Chat,
                "No chats yet.\nAdd friends in Discover, then say hi!", "Find friends");
            var (chatsError, chatsErrorLabel, chatsRetry) = EmptyState(chatsPage.transform, "ErrorState", RoadmapSpriteFactory.Info, "Couldn't load your chats.", "Try again");
            chatsEmpty.SetActive(false);
            chatsError.SetActive(false);
            var newChat = P.UI("NewChatButton", chatsPage.transform);
            P.Place(newChat, new Vector2(1, 0), new Vector2(-Side - 75, 130), new Vector2(150, 150));
            var newChatBg = P.AddImage(newChat, P.circle, RoadmapTheme.CompletedFace);
            newChatBg.raycastTarget = true;
            Role(newChatBg, ThemeRole.Completed);
            Role(P.Shape(newChat.transform, "Icon", P.pencil, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(64, 64)), ThemeRole.OnAccent);
            var newChatButton = newChat.AddComponent<Button>();
            newChatButton.targetGraphic = newChatBg;
            newChatButton.colors = P.TintColors();

            var discoverPage = P.UI("DiscoverPage", safeArea.transform);
            P.Stretch(discoverPage, 0, 0, 0, pageTop);
            var userSearch = SearchBox(discoverPage.transform, "UserSearch", "Search by username", 21);
            var (_, discoverContent) = P.ScrollView(discoverPage.transform, "DiscoverScroll", 0, 0, 0, 134);
            VerticalList(discoverContent.gameObject, 26, new RectOffset((int)Side, (int)Side, 6, 200), true);

            var banner = P.Block(discoverContent, "UsernameBanner", 230);
            P.Card(banner, 1.4f, P.Hex("#4A3480"));
            Role(P.Shape(banner.transform, "Icon", RoadmapSpriteFactory.AddPerson, RoadmapTheme.CardIconCircle, new Vector2(0, 0.5f), new Vector2(90, 30), new Vector2(84, 84)), ThemeRole.AccentSoft);
            var bannerText = Label(banner.transform, "Text", "Create a username so friends can find you and chat with you.", P.bodyFont, 32, ThemeRole.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            P.SetAnchors(bannerText.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(170, -10), new Vector2(-36, -28));
            var (bannerButton, _) = SmallButton(banner.transform, "CreateUsernameButton", "Create username", true);
            P.SetAnchors(bannerButton.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(170, 24), new Vector2(-36, 92));

            var searchSection = Section(discoverContent, "SearchSection", "Results", out var searchRoot, out _);
            var searchHint = SectionNote(searchSection.transform, "Hint", "Searching…");
            searchSection.SetActive(false);
            var incomingSection = Section(discoverContent, "IncomingSection", "Follows you", out var incomingRoot, out _);
            incomingSection.SetActive(false);
            var outgoingSection = Section(discoverContent, "OutgoingSection", "You follow", out var outgoingRoot, out _);
            outgoingSection.SetActive(false);
            var suggestionsSection = Section(discoverContent, "SuggestionsSection", "Suggested for you", out var suggestionsRoot, out var suggestionsHeader);
            var suggestionsEmpty = SectionNote(suggestionsSection.transform, "Empty", "Finding learners for you…");
            var suggestionsRefresh = AddSuggestionsRefresh(suggestionsHeader);
            var friendsSection = Section(discoverContent, "FriendsSection", "Friends", out var friendsRoot, out var friendsHeader);
            var friendsEmpty = SectionNote(friendsSection.transform, "Empty", "No friends yet. Search for a username above to add someone.");

            var discoverLoading = Spinner(discoverPage.transform, "Loading", new Vector2(0.5f, 0.62f), Vector2.zero, 90);
            var (discoverError, discoverErrorLabel, discoverRetry) = EmptyState(discoverPage.transform, "ErrorState", RoadmapSpriteFactory.Info, "Couldn't load Discover.", "Try again");
            discoverError.SetActive(false);
            discoverPage.SetActive(false);

            var signedOut = P.UI("SignedOutState", safeArea.transform);
            P.Stretch(signedOut, 0, 0, 0, HeaderHeight);
            Role(P.AddImage(signedOut, null, RoadmapTheme.Background), ThemeRole.Background).raycastTarget = true;
            var signedOutText = Label(signedOut.transform, "Text", "Log in to use Community.", P.headingFont, 44, ThemeRole.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(signedOutText.gameObject, Side, 0, Side, 0);
            signedOut.SetActive(false);

            var (picker, pickerRoot, pickerEmpty, pickerClose) = BuildPicker(safeArea.transform);
            var conversation = BuildConversationPanel(safeArea.transform, prefabs);
            var profile = BuildProfilePanel(safeArea.transform, prefabs);
            var settings = BuildSettingsPanel(safeArea.transform, prefabs);
            var report = BuildReportPanel(safeArea.transform, prefabs);
            var confirm = BuildConfirmPanel(safeArea.transform);
            var toast = BuildToast(safeArea.transform);

            var controller = canvasGo.AddComponent<CommunityScreenController>();
            P.Set(controller,
                ("backButton", backButton), ("settingsButton", settingsButton), ("connectionDot", dot), ("connectionLabel", connection),
                ("chatsTab", chatsTab), ("discoverTab", discoverTab), ("chatsTabBackground", chatsTabBg), ("discoverTabBackground", discoverTabBg),
                ("chatsTabLabel", chatsTabLabel), ("discoverTabLabel", discoverTabLabel),
                ("chatsBadge", chatsBadge), ("chatsBadgeLabel", chatsBadgeLabel), ("discoverBadge", discoverBadge), ("discoverBadgeLabel", discoverBadgeLabel),
                ("chatsPage", chatsPage), ("discoverPage", discoverPage),
                ("chatSearch", chatSearch), ("conversationsRoot", conversationsRoot),
                ("conversationRowPrefab", prefabs.ConversationRow.GetComponent<ConversationRowView>()),
                ("chatsLoading", chatsLoading), ("chatsEmpty", chatsEmpty), ("chatsEmptyLabel", chatsEmptyLabel), ("chatsEmptyButton", chatsEmptyButton),
                ("chatsError", chatsError), ("chatsErrorLabel", chatsErrorLabel), ("chatsRetryButton", chatsRetry), ("newChatButton", newChatButton),
                ("userSearch", userSearch), ("usernameBanner", banner), ("usernameBannerButton", bannerButton),
                ("searchSection", searchSection), ("searchRoot", searchRoot), ("searchHint", searchHint),
                ("incomingSection", incomingSection), ("incomingRoot", incomingRoot),
                ("outgoingSection", outgoingSection), ("outgoingRoot", outgoingRoot),
                ("suggestionsSection", suggestionsSection), ("suggestionsRoot", suggestionsRoot), ("suggestionsEmpty", suggestionsEmpty), ("suggestionsRefreshButton", suggestionsRefresh),
                ("friendsSection", friendsSection), ("friendsRoot", friendsRoot), ("friendsEmpty", friendsEmpty), ("friendsHeaderLabel", friendsHeader),
                ("discoverLoading", discoverLoading), ("discoverError", discoverError), ("discoverErrorLabel", discoverErrorLabel),
                ("discoverRetryButton", discoverRetry), ("userCardPrefab", prefabs.UserCard.GetComponent<UserCardView>()),
                ("pickerPanel", picker), ("pickerRoot", pickerRoot), ("pickerEmpty", pickerEmpty), ("pickerCloseButton", pickerClose),
                ("conversationPanel", conversation), ("profilePanel", profile), ("settingsPanel", settings),
                ("reportPanel", report), ("confirmPanel", confirm), ("signedOutState", signedOut), ("toast", toast));
        }

        private static (GameObject panel, RectTransform root, TMP_Text empty, Button close) BuildPicker(Transform parent)
        {
            var (panel, card) = P.Modal(parent, "NewChatPanel", "New chat", out var close);
            var (_, root) = P.ScrollView(card.transform, "FriendsScroll", 0, 30, 0, 140);
            VerticalList(root.gameObject, 14, new RectOffset(30, 30, 6, 40), true);
            var empty = Label(card.transform, "Empty", "No friends yet. Add friends in Discover first.", P.bodyFont, 32, ThemeRole.TextSecondary, TextAlignmentOptions.Center);
            P.SetAnchors(empty.gameObject, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(60, -100), new Vector2(-60, 100));
            empty.gameObject.SetActive(false);
            panel.SetActive(false);
            return (panel, root, empty, close);
        }

        private static ConversationPanel BuildConversationPanel(Transform parent, Prefabs prefabs)
        {
            var panel = P.UI("ConversationPanel", parent);
            P.Stretch(panel);
            Role(P.AddImage(panel, null, RoadmapTheme.Background), ThemeRole.Background).raycastTarget = true;

            var header = P.UI("Header", panel.transform);
            P.SetAnchors(header, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -200), Vector2.zero);
            Role(P.AddImage(header, null, RoadmapTheme.BarBackground), ThemeRole.Bar);
            var back = CircleButton(header.transform, "BackButton", RoadmapSpriteFactory.ChevronLeft, new Vector2(0, 0.5f), new Vector2(Side + 46, 0), 96, 46);
            var avatar = P.Instantiate(prefabs.Avatar, header.transform, "Avatar");
            P.Place(avatar, new Vector2(0, 0.5f), new Vector2(232, 0), new Vector2(108, 108));
            P.RecordOverrides(avatar);
            var name = Label(header.transform, "Name", "Display Name", P.headingFont, 42, ThemeRole.TextPrimary, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(name.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(306, 0), new Vector2(-180, -40));
            OneLine(name);
            var status = Label(header.transform, "Status", "@username", P.bodyFont, 28, ThemeRole.Accent, TextAlignmentOptions.TopLeft);
            P.SetAnchors(status.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(306, 40), new Vector2(-180, -4));
            OneLine(status);
            var profileHit = P.UI("ProfileButton", header.transform);
            P.SetAnchors(profileHit, new Vector2(0, 0), new Vector2(1, 1), new Vector2(170, 20), new Vector2(-180, -20));
            P.AddImage(profileHit, null, new Color(0, 0, 0, 0)).raycastTarget = true;
            var profileButton = profileHit.AddComponent<Button>();
            profileButton.transition = Selectable.Transition.None;
            var menuButton = CircleButton(header.transform, "MenuButton", RoadmapSpriteFactory.More, new Vector2(1, 0.5f), new Vector2(-Side - 46, 0), 96, 46);

            var (scrollGo, messagesRoot) = P.ScrollView(panel.transform, "MessagesScroll", 0, 190, 0, 200);
            VerticalList(messagesRoot.gameObject, 4, new RectOffset(0, 0, 20, 30), true);
            var loadOlder = P.Block(messagesRoot, "LoadOlderButton", 96);
            var loadOlderPill = P.UI("Pill", loadOlder.transform);
            P.Place(loadOlderPill, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(460, 72));
            var loadOlderBg = P.AddSliced(loadOlderPill, RoadmapTheme.PillBackground, 1.8f);
            loadOlderBg.raycastTarget = true;
            Role(loadOlderBg, ThemeRole.Pill);
            var loadOlderLabel = Label(loadOlderPill.transform, "Label", "Load earlier messages", P.bodyFont, 28, ThemeRole.Accent, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(loadOlderLabel.gameObject);
            var loadOlderButton = loadOlder.AddComponent<Button>();
            loadOlderButton.targetGraphic = loadOlderBg;
            loadOlderButton.colors = P.TintColors();
            loadOlder.SetActive(false);

            var loading = Spinner(panel.transform, "Loading", new Vector2(0.5f, 0.55f), Vector2.zero, 90);
            var empty = Label(panel.transform, "EmptyState", "No messages yet.\nSay hi to start the conversation!", P.bodyFont, 34, ThemeRole.TextSecondary, TextAlignmentOptions.Center);
            P.SetAnchors(empty.gameObject, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(Side, -60), new Vector2(-Side, 140));
            empty.gameObject.SetActive(false);
            var (error, errorLabel, retry) = EmptyState(panel.transform, "ErrorState", RoadmapSpriteFactory.Info, "Couldn't load messages.", "Try again");
            error.SetActive(false);

            var composer = P.UI("Composer", panel.transform);
            P.SetAnchors(composer, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 180));
            Role(P.AddImage(composer, null, RoadmapTheme.BarBackground), ThemeRole.Bar).raycastTarget = true;
            var (inputGo, input) = InputBox(composer.transform, "MessageInput", "Message…", 1000, TMP_InputField.LineType.MultiLineSubmit, null);
            P.SetAnchors(inputGo, new Vector2(0, 0), new Vector2(1, 1), new Vector2(Side - 20, 30), new Vector2(-190, -40));
            var counter = Label(composer.transform, "Counter", "0 / 1000", P.bodyFont, 22, ThemeRole.TextSecondary, TextAlignmentOptions.TopRight);
            P.SetAnchors(counter.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -38), new Vector2(-190, -6));
            counter.gameObject.SetActive(false);
            var send = P.UI("SendButton", composer.transform);
            P.Place(send, new Vector2(1, 0.5f), new Vector2(-104, -4), new Vector2(124, 124));
            var sendBg = P.AddImage(send, P.circle, RoadmapTheme.CompletedFace);
            sendBg.raycastTarget = true;
            Role(sendBg, ThemeRole.Completed);
            Role(P.Shape(send.transform, "Icon", RoadmapSpriteFactory.Send, Color.white, new Vector2(0.5f, 0.5f), new Vector2(4, 0), new Vector2(56, 56)), ThemeRole.OnAccent);
            var sendButton = send.AddComponent<ChatSendButton>();
            sendButton.Configure(sendBg, P.TintColors());
            send.transform.SetParent(inputGo.transform, true);
            send.transform.SetAsLastSibling();

            var notice = P.UI("Notice", panel.transform);
            P.SetAnchors(notice, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 180));
            Role(P.AddImage(notice, null, RoadmapTheme.BarBackground), ThemeRole.Bar).raycastTarget = true;
            var noticeLabel = Label(notice.transform, "Label", "You can only message friends.", P.bodyFont, 30, ThemeRole.TextSecondary, TextAlignmentOptions.Center);
            P.Stretch(noticeLabel.gameObject, Side, 20, Side, 20);
            notice.SetActive(false);

            var menu = P.UI("Menu", panel.transform);
            P.Stretch(menu);
            var closeArea = menu.AddComponent<Image>();
            closeArea.color = new Color(0, 0, 0, 0.25f);
            closeArea.raycastTarget = true;
            Role(closeArea, ThemeRole.None);
            var menuCloseArea = menu.AddComponent<Button>();
            menuCloseArea.transition = Selectable.Transition.None;
            var menuCard = P.UI("Card", menu.transform);
            var menuRt = P.Rect(menuCard);
            menuRt.anchorMin = menuRt.anchorMax = menuRt.pivot = new Vector2(1, 1);
            menuRt.anchoredPosition = new Vector2(-Side, -190);
            menuRt.sizeDelta = new Vector2(460, 330);
            P.Card(menuCard, 1.1f, P.Hex("#2F2150"));
            var menuProfile = MenuRow(menuCard.transform, "ViewProfileRow", "View profile", RoadmapSpriteFactory.Avatar, 0, ThemeRole.TextPrimary);
            var menuReport = MenuRow(menuCard.transform, "ReportRow", "Report", RoadmapSpriteFactory.Flag, 1, ThemeRole.TextPrimary);
            var menuBlock = MenuRow(menuCard.transform, "BlockRow", "Block", RoadmapSpriteFactory.Block, 2, ThemeRole.Error);
            menu.SetActive(false);

            var view = panel.AddComponent<ConversationPanel>();
            P.Set(view, ("backButton", back), ("profileButton", profileButton), ("menuButton", menuButton),
                ("avatar", avatar.GetComponent<AvatarView>()), ("nameLabel", name), ("statusLabel", status),
                ("scroll", scrollGo.GetComponent<ScrollRect>()), ("messagesRoot", messagesRoot),
                ("bubblePrefab", prefabs.MessageBubble.GetComponent<MessageBubbleView>()), ("loadOlderButton", loadOlderButton),
                ("loadingIndicator", loading), ("emptyState", empty.gameObject), ("errorState", error), ("errorLabel", errorLabel), ("retryButton", retry),
                ("composer", composer), ("input", input), ("sendButton", sendButton), ("counterLabel", counter),
                ("notice", notice), ("noticeLabel", noticeLabel),
                ("menu", menu), ("menuProfileButton", menuProfile), ("menuReportButton", menuReport), ("menuBlockButton", menuBlock),
                ("menuCloseArea", menuCloseArea));
            panel.SetActive(false);
            return view;
        }

        private static UserProfilePanel BuildProfilePanel(Transform parent, Prefabs prefabs)
        {
            var panel = P.UI("ProfilePanel", parent);
            P.Stretch(panel);
            var dim = P.AddImage(panel, null, new Color(0.05f, 0.02f, 0.1f, 0.72f));
            dim.raycastTarget = true;
            Role(dim, ThemeRole.None);
            var backdrop = panel.AddComponent<Button>();
            backdrop.transition = Selectable.Transition.None;

            var card = P.UI("Card", panel.transform);
            P.Place(card, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960, 1380));
            P.Card(card, 1.1f, P.Hex("#2F2150")).raycastTarget = true;
            var cardBlocker = card.AddComponent<Button>();
            cardBlocker.transition = Selectable.Transition.None;
            var close = P.IconButton(card.transform, "CloseButton", P.close, RoadmapTheme.TextSecondary, 40);
            P.Place(close.gameObject, new Vector2(1, 1), new Vector2(-70, -70), new Vector2(96, 96));
            var busy = Spinner(card.transform, "Busy", new Vector2(0, 1), new Vector2(80, -70), 56);
            busy.SetActive(false);

            var avatar = P.Instantiate(prefabs.Avatar, card.transform, "Avatar");
            P.Place(avatar, new Vector2(0.5f, 1), new Vector2(0, -170), new Vector2(220, 220));
            P.RecordOverrides(avatar);

            TMP_Text Line(string objectName, string text, TMP_FontAsset font, float size, ThemeRole role, FontStyles style, float top, float height)
            {
                var label = Label(card.transform, objectName, text, font, size, role, TextAlignmentOptions.Top, style);
                P.SetAnchors(label.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, top - height), new Vector2(-60, top));
                return label;
            }

            var name = Line("Name", "Display Name", P.headingFont, 50, ThemeRole.TextPrimary, FontStyles.Bold, -300, 70);
            OneLine(name);
            var handle = Line("Handle", "@username", P.bodyFont, 34, ThemeRole.Accent, FontStyles.Normal, -372, 50);
            var relation = Line("Relation", "Not friends yet", P.bodyFont, 30, ThemeRole.TextSecondary, FontStyles.Bold, -428, 46);
            var bio = Line("Bio", "Bio", P.bodyFont, 32, ThemeRole.TextPrimary, FontStyles.Normal, -496, 200);
            bio.richText = false;
            var interests = Line("Interests", "Learning: Numbers", P.bodyFont, 30, ThemeRole.TextSecondary, FontStyles.Normal, -710, 90);
            var mutual = Line("Mutual", "1 mutual friend", P.bodyFont, 30, ThemeRole.Accent, FontStyles.Normal, -808, 50);

            var primary = P.CreatePressableButton(card.transform, "PrimaryButton", "Add friend", RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            P.SetAnchors(primary.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(60, 330), new Vector2(-60, 460));
            var secondary = P.CreatePressableButton(card.transform, "SecondaryButton", "Decline", P.Hex("#3A2860"), P.Hex("#1A1222"), RoadmapTheme.Accent, RoadmapTheme.CardBorder);
            P.SetAnchors(secondary.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(60, 180), new Vector2(-60, 310));

            var links = P.UI("Links", card.transform);
            P.SetAnchors(links, new Vector2(0, 0), new Vector2(1, 0), new Vector2(40, 50), new Vector2(-40, 150));
            var removeFriend = TextButton(links.transform, "RemoveFriendButton", "Remove friend", 0f, 0.34f, ThemeRole.TextSecondary);
            var reportButton = TextButton(links.transform, "ReportButton", "Report", 0.34f, 0.67f, ThemeRole.TextSecondary);
            var blockButton = TextButton(links.transform, "BlockButton", "Block", 0.67f, 1f, ThemeRole.Error);

            var view = panel.AddComponent<UserProfilePanel>();
            P.Set(view, ("closeButton", close), ("backdropButton", backdrop), ("avatar", avatar.GetComponent<AvatarView>()),
                ("nameLabel", name), ("handleLabel", handle), ("relationLabel", relation), ("bioLabel", bio), ("interestsLabel", interests),
                ("mutualLabel", mutual), ("primaryButton", primary), ("primaryLabel", primary.transform.Find("Face/Label").GetComponent<TMP_Text>()),
                ("secondaryButton", secondary), ("secondaryLabel", secondary.transform.Find("Face/Label").GetComponent<TMP_Text>()),
                ("removeFriendButton", removeFriend), ("reportButton", reportButton), ("blockButton", blockButton), ("busyIndicator", busy));
            panel.SetActive(false);
            return view;
        }

        internal const string PublicTitle = "Private Account";
        internal const string PublicDescription =
            "On: only friends see your bio and your Followers and Following lists. Off: everyone can. Your name and counts are always shown.";
        internal const string FollowListsTitle = "Show Followers and Following Lists";
        internal const string FollowListsDescription =
            "Let others open your Followers and Following lists (only people allowed by your account privacy). Off: only you can see them. Counts stay visible.";
        internal const string SearchableDescription =
            "On: others can find you by typing part of your username. Off: only your exact username finds you.";
        internal const string SuggestionsDescription =
            "Learners who share friends with you may see you in Suggested for you. Works only while your profile is public.";
        internal const string MessagesDescription =
            "Friends (people who follow each other) can chat with you. Off: nobody can message you and you can't send messages.";

        private static CommunitySettingsPanel BuildSettingsPanel(Transform parent, Prefabs prefabs)
        {
            var (panel, card) = P.Modal(parent, "CommunitySettingsPanel", "Community profile", out var close);
            var loading = Spinner(card.transform, "Loading", new Vector2(1, 1), new Vector2(-180, -70), 56);
            loading.SetActive(false);
            var (_, content) = P.ScrollView(card.transform, "SettingsScroll", 0, 210, 0, 130);
            VerticalList(content.gameObject, 18, new RectOffset(48, 48, 10, 40), true);

            var usernameField = P.CreateFormField(content, "Username", "Username", "e.g. Sima_Signs", 20, false);
            var usernameStatus = P.Hint(content, "UsernameStatus", "");
            Role(usernameStatus, ThemeRole.None);
            P.Hint(content, "UsernameHint", "Shown in search, requests and chats. Unique: upper/lower case doesn't matter.");

            Header(content, "PrivacyHeader", "Privacy");
            var publicSwitch = SwitchRow(content, prefabs, "PublicRow", PublicTitle, PublicDescription);
            var followListsSwitch = SwitchRow(content, prefabs, "FollowListsRow", FollowListsTitle, FollowListsDescription);
            var searchableSwitch = SwitchRow(content, prefabs, "SearchableRow", "Searchable profile", SearchableDescription);
            var suggestionsSwitch = SwitchRow(content, prefabs, "SuggestionsRow", "Show me in suggestions", SuggestionsDescription);
            var messagesSwitch = SwitchRow(content, prefabs, "MessagesRow", "Allow messages", MessagesDescription);
            foreach (var row in new[] { "PublicRow", "FollowListsRow", "SearchableRow", "SuggestionsRow", "MessagesRow" }) FlowSwitchRow(content.Find(row));

            Header(content, "BlockedHeader", "Blocked users");
            var blockedRoot = P.UI("BlockedList", content);
            VerticalList(blockedRoot, 14, new RectOffset(0, 0, 0, 0), false);
            var blockedEmpty = SectionNote(content, "BlockedEmpty", "No blocked users.");

            var status = Label(card.transform, "Status", "", P.bodyFont, 28, ThemeRole.None, TextAlignmentOptions.Center);
            P.SetAnchors(status.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(40, 166), new Vector2(-40, 206));
            var save = P.CreatePressableButton(card.transform, "SaveButton", "Save", RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            P.SetAnchors(save.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(40, 30), new Vector2(-40, 160));

            var view = panel.AddComponent<CommunitySettingsPanel>();
            P.Set(view, ("closeButton", close), ("usernameField", usernameField), ("usernameStatus", usernameStatus),
                ("publicSwitch", publicSwitch), ("followListsSwitch", followListsSwitch), ("searchableSwitch", searchableSwitch),
                ("suggestionsSwitch", suggestionsSwitch), ("messagesSwitch", messagesSwitch),
                ("blockedRoot", P.Rect(blockedRoot)), ("blockedEmptyLabel", blockedEmpty), ("saveButton", save), ("statusLabel", status),
                ("loadingIndicator", loading));
            panel.SetActive(false);
            return view;
        }

        private static ReportPanel BuildReportPanel(Transform parent, Prefabs prefabs)
        {
            var panel = P.UI("ReportPanel", parent);
            P.Stretch(panel);
            Role(P.AddImage(panel, null, new Color(0.05f, 0.02f, 0.1f, 0.72f)), ThemeRole.None).raycastTarget = true;
            var card = P.UI("Card", panel.transform);
            P.Place(card, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960, 1500));
            P.Card(card, 1.1f, P.Hex("#2F2150"));

            var body = P.UI("Body", card.transform);
            P.Stretch(body, 48, 210, 48, 40);
            VerticalList(body, 18, new RectOffset(0, 0, 0, 0), false);
            var title = Label(body.transform, "Title", "Report", P.headingFont, 50, ThemeRole.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
            var subtitle = Label(body.transform, "Subtitle", "Reports are private.", P.bodyFont, 28, ThemeRole.TextSecondary, TextAlignmentOptions.Left);
            subtitle.richText = false;
            Header(body.transform, "ReasonHeader", "Why are you reporting?");
            var reasons = P.Block(body.transform, "Reasons", 3 * 84 + 2 * 16);
            var grid = reasons.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(425, 84);
            grid.spacing = new Vector2(14, 16);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            var group = reasons.AddComponent<ToggleGroup>();
            group.allowSwitchOff = true;
            var chips = new ChipToggleView[CommunityText.ReportReasons.Length];
            for (int i = 0; i < chips.Length; i++)
            {
                var (key, label) = CommunityText.ReportReasons[i];
                chips[i] = P.Chip(reasons.transform, "Reason_" + key, label, key, group, 0);
                var chipLabel = chips[i].transform.Find("Label").GetComponent<TMP_Text>();
                chipLabel.fontSize = 28;
                chipLabel.enableAutoSizing = true;
                chipLabel.fontSizeMin = 20;
                chipLabel.fontSizeMax = 28;
            }
            var details = P.CreateFormField(body.transform, "Details", "Details (optional)", "What happened?", 500, true);
            var blockSwitch = SwitchRow(body.transform, prefabs, "AlsoBlockRow", "Also block this user", "They won't be able to find you or message you.");
            var contextSwitch = SwitchRow(body.transform, prefabs, "ShareContextRow", "Share the 5 earlier messages",
                "Optional: helps the team understand what happened. Nothing else from your chat is shared.");
            var error = Label(body.transform, "Error", "", P.bodyFont, 28, ThemeRole.Error, TextAlignmentOptions.Left);

            var (submit, cancel) = P.Footer(card.transform, "Send report");
            var view = panel.AddComponent<ReportPanel>();
            P.Set(view, ("titleLabel", title), ("subtitleLabel", subtitle), ("reasonChips", chips), ("detailsField", details),
                ("blockSwitch", blockSwitch), ("contextRow", contextSwitch.transform.parent.parent.gameObject), ("contextSwitch", contextSwitch),
                ("submitButton", submit), ("cancelButton", cancel), ("errorLabel", error));
            panel.SetActive(false);
            return view;
        }

        private static ConfirmPanel BuildConfirmPanel(Transform parent)
        {
            var panel = P.UI("ConfirmPanel", parent);
            P.Stretch(panel);
            Role(P.AddImage(panel, null, new Color(0.05f, 0.02f, 0.1f, 0.72f)), ThemeRole.None).raycastTarget = true;
            var card = P.UI("Card", panel.transform);
            P.Place(card, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(940, 760));
            P.Card(card, 1.1f, P.Hex("#2F2150"));
            var title = Label(card.transform, "Title", "Are you sure?", P.headingFont, 52, ThemeRole.TextPrimary, TextAlignmentOptions.Top, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -150), new Vector2(-60, -60));
            var message = Label(card.transform, "Message", "", P.bodyFont, 32, ThemeRole.TextSecondary, TextAlignmentOptions.Top);
            P.SetAnchors(message.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -480), new Vector2(-60, -170));
            var footer = P.UI("Footer", card.transform);
            P.SetAnchors(footer, new Vector2(0, 0), new Vector2(1, 0), new Vector2(50, 50), new Vector2(-50, 200));
            var cancel = P.CreatePressableButton(footer.transform, "CancelButton", "Cancel", P.Hex("#3A2860"), P.Hex("#1A1222"), RoadmapTheme.Accent, RoadmapTheme.CardBorder);
            P.SetAnchors(cancel.gameObject, new Vector2(0, 0), new Vector2(0.5f, 1), Vector2.zero, new Vector2(-14, 0));
            var confirm = P.CreatePressableButton(footer.transform, "ConfirmButton", "Confirm", P.Hex("#FF7A8A"), P.Hex("#B8485A"), Color.white);
            P.SetAnchors(confirm.gameObject, new Vector2(0.5f, 0), new Vector2(1, 1), new Vector2(14, 0), Vector2.zero);
            Role(confirm.transform.Find("Face").GetComponent<Graphic>(), ThemeRole.Error);
            Role(confirm.transform.Find("Face/Label").GetComponent<Graphic>(), ThemeRole.OnAccent);

            var view = panel.AddComponent<ConfirmPanel>();
            P.Set(view, ("titleLabel", title), ("messageLabel", message), ("confirmButton", confirm),
                ("confirmLabel", confirm.transform.Find("Face/Label").GetComponent<TMP_Text>()), ("cancelButton", cancel));
            panel.SetActive(false);
            return view;
        }

        private static ToastView BuildToast(Transform parent)
        {
            var toast = P.UI("Toast", parent);
            P.Place(toast, new Vector2(0.5f, 0), new Vector2(0, 260), new Vector2(940, 110));
            var bg = P.AddSliced(toast, P.Hex("#4A3480"), 1.4f);
            var group = toast.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            var label = P.Text(toast.transform, "Label", "", P.bodyFont, 32, Color.white, TextAlignmentOptions.Center);
            P.Stretch(label.gameObject, 30, 0, 30, 0);
            var view = toast.AddComponent<ToastView>();
            P.Set(view, ("group", group), ("background", bg), ("label", label));
            return view;
        }

        internal static TextMeshProUGUI Label(Transform parent, string name, string text, TMP_FontAsset font, float size, ThemeRole role,
            TextAlignmentOptions alignment, FontStyles style = FontStyles.Normal)
        {
            var label = P.Text(parent, name, text, font, size, Color.white, alignment, style);
            Role(label, role);
            return label;
        }

        internal static void OneLine(TMP_Text label)
        {
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
        }

        internal static GameObject Spinner(Transform parent, string name, Vector2 anchor, Vector2 position, float size)
        {
            var image = P.Shape(parent, name, P.spinnerArc, RoadmapTheme.CurrentGlow, anchor, position, new Vector2(size, size));
            Role(image, ThemeRole.AccentSoft);
            image.gameObject.AddComponent<SawtakBeidak.Profile.UI.Spinner>();
            return image.gameObject;
        }

        internal static Button CircleButton(Transform parent, string name, Sprite icon, Vector2 anchor, Vector2 position, float size, float iconSize)
        {
            var go = P.UI(name, parent);
            P.Place(go, anchor, position, new Vector2(size, size));
            var circle = P.AddImage(go, P.circle, RoadmapTheme.PillBackground);
            circle.raycastTarget = true;
            Role(circle, ThemeRole.Pill);
            Role(P.Shape(go.transform, "Icon", icon, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(iconSize, iconSize)), ThemeRole.TextPrimary);
            var button = go.AddComponent<Button>();
            button.targetGraphic = circle;
            button.colors = P.TintColors();
            return button;
        }

        internal static (GameObject badge, TMP_Text label) Badge(Transform parent, string name, Vector2 anchor, Vector2 position)
        {
            var badge = P.UI(name, parent);
            P.Place(badge, anchor, position, new Vector2(46, 46));
            Role(P.AddImage(badge, P.circle, P.Hex("#FF7A8A")), ThemeRole.Error);
            var label = Label(badge.transform, "Count", "1", P.bodyFont, 22, ThemeRole.OnAccent, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(label.gameObject);
            label.enableAutoSizing = true;
            label.fontSizeMin = 14;
            label.fontSizeMax = 22;
            return (badge, label);
        }

        internal static (Button, Image, TMP_Text, GameObject, TMP_Text) Tab(Transform parent, string name, string text, float xMin, float xMax, bool selected)
        {
            var tab = P.UI(name, parent);
            P.SetAnchors(tab, new Vector2(xMin, 0), new Vector2(xMax, 1), new Vector2(8, 8), new Vector2(-8, -8));
            var background = P.AddSliced(tab, selected ? RoadmapTheme.CompletedFace : new Color(0, 0, 0, 0), 1.3f);
            background.raycastTarget = true;
            Role(background, ThemeRole.None);
            var label = Label(tab.transform, "Label", text, P.headingFont, 38, ThemeRole.None, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(label.gameObject);
            label.color = selected ? Color.white : RoadmapTheme.TextSecondary;
            var (badge, badgeLabel) = Badge(tab.transform, "Badge", new Vector2(1, 0.5f), new Vector2(-46, 0));
            badge.SetActive(false);
            var button = tab.AddComponent<Button>();
            button.targetGraphic = background;
            button.transition = Selectable.Transition.None;
            return (button, background, label, badge, badgeLabel);
        }

        internal static (Button, TMP_Text) SmallButton(Transform parent, string name, string text, bool filled)
        {
            var go = P.UI(name, parent);
            var background = P.AddSliced(go, filled ? RoadmapTheme.CompletedFace : RoadmapTheme.PillBackground, 1.8f);
            background.raycastTarget = true;
            Role(background, filled ? ThemeRole.Completed : ThemeRole.Pill);
            var label = Label(go.transform, "Label", text, P.bodyFont, 28, filled ? ThemeRole.OnAccent : ThemeRole.Accent, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(label.gameObject, 8, 0, 8, 0);
            label.enableAutoSizing = true;
            label.fontSizeMin = 18;
            label.fontSizeMax = 28;
            var button = go.AddComponent<Button>();
            button.targetGraphic = background;
            button.colors = P.TintColors();
            return (button, label);
        }

        internal static Button TextButton(Transform parent, string name, string text, float xMin, float xMax, ThemeRole role)
        {
            var go = P.UI(name, parent);
            P.SetAnchors(go, new Vector2(xMin, 0), new Vector2(xMax, 1), Vector2.zero, Vector2.zero);
            P.AddImage(go, null, new Color(0, 0, 0, 0)).raycastTarget = true;
            var label = Label(go.transform, "Label", text, P.bodyFont, 32, role, TextAlignmentOptions.Center, FontStyles.Bold | FontStyles.Underline);
            P.Stretch(label.gameObject);
            var button = go.AddComponent<Button>();
            button.targetGraphic = label;
            button.colors = P.TintColors();
            return button;
        }

        internal static Button MenuRow(Transform card, string name, string text, Sprite icon, int index, ThemeRole role)
        {
            var row = P.UI(name, card);
            P.SetAnchors(row, new Vector2(0, 1), new Vector2(1, 1), new Vector2(10, -20 - (index + 1) * 96), new Vector2(-10, -20 - index * 96));
            P.AddImage(row, null, new Color(0, 0, 0, 0)).raycastTarget = true;
            Role(P.Shape(row.transform, "Icon", icon, Color.white, new Vector2(0, 0.5f), new Vector2(50, 0), new Vector2(44, 44)), role);
            var label = Label(row.transform, "Label", text, P.bodyFont, 34, role, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.SetAnchors(label.gameObject, Vector2.zero, Vector2.one, new Vector2(96, 0), new Vector2(-20, 0));
            var button = row.AddComponent<Button>();
            button.targetGraphic = label;
            button.colors = P.TintColors();
            return button;
        }

        internal static void VerticalList(GameObject go, float spacing, RectOffset padding, bool fitContent)
        {
            var layout = go.AddComponent<VerticalLayoutGroup>();
            layout.padding = padding;
            layout.spacing = spacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            if (fitContent) go.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        private static GameObject Section(Transform parent, string name, string title, out RectTransform list, out TMP_Text header)
        {
            var section = P.UI(name, parent);
            VerticalList(section, 12, new RectOffset(0, 0, 0, 0), false);
            header = Header(section.transform, "Header", title);
            var listGo = P.UI("List", section.transform);
            VerticalList(listGo, 14, new RectOffset(0, 0, 0, 0), false);
            list = P.Rect(listGo);
            return section;
        }

        internal static Button AddSuggestionsRefresh(TMP_Text header)
        {
            var block = header.transform.parent;
            var (button, _) = SmallButton(block, "RefreshButton", "Refresh", false);
            P.Place(button.gameObject, new Vector2(1, 0.5f), new Vector2(-100, 0), new Vector2(200, 64));
            P.SetAnchors(header.gameObject, Vector2.zero, Vector2.one, new Vector2(4, 0), new Vector2(-214, 0));
            button.gameObject.AddComponent<AccessibleLabel>().Text = "Refresh suggestions";
            return button;
        }

        internal static TMP_Text Header(Transform parent, string name, string text)
        {
            var block = P.Block(parent, name, 64);
            var label = Label(block.transform, "Label", text, P.headingFont, 40, ThemeRole.TextPrimary, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.Stretch(label.gameObject, 4, 4, 0, 0);
            return label;
        }

        internal static TMP_Text SectionNote(Transform parent, string name, string text)
        {
            var label = Label(parent, name, text, P.bodyFont, 30, ThemeRole.TextSecondary, TextAlignmentOptions.Left);
            label.textWrappingMode = TextWrappingModes.Normal;
            var le = label.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 50;
            return label;
        }

        internal const float SettingsTitleSize = 34f;
        internal const float SettingsDescriptionSize = 28f;

        internal static bool FlowSwitchRow(Transform row)
        {
            if (row == null) return false;
            var slot = row.Find("ToggleSlot") as RectTransform;
            var column = row.Find("Texts") as RectTransform;
            var title = row.Find("Title") ?? column?.Find("Title");
            var description = row.Find("Description") ?? column?.Find("Description");
            if (slot == null || title == null || description == null) return false;
            if (column != null && row.GetComponent<HorizontalLayoutGroup>() != null && title.parent == column && description.parent == column) return false;

            if (column == null)
            {
                column = P.Rect(P.UI("Texts", row));
                column.SetSiblingIndex(slot.GetSiblingIndex());
            }
            title.SetParent(column, false);
            description.SetParent(column, false);
            title.SetSiblingIndex(0);
            description.SetSiblingIndex(1);

            var rowLayout = row.GetComponent<HorizontalLayoutGroup>() ?? row.gameObject.AddComponent<HorizontalLayoutGroup>();
            rowLayout.padding = new RectOffset(36, 30, 26, 26);
            rowLayout.spacing = 24;
            rowLayout.childAlignment = TextAnchor.MiddleLeft;
            rowLayout.childControlWidth = rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = rowLayout.childForceExpandHeight = false;

            var columnLayout = column.GetComponent<VerticalLayoutGroup>() ?? column.gameObject.AddComponent<VerticalLayoutGroup>();
            columnLayout.spacing = 6;
            columnLayout.childAlignment = TextAnchor.UpperLeft;
            columnLayout.childControlWidth = columnLayout.childControlHeight = true;
            columnLayout.childForceExpandWidth = true;
            columnLayout.childForceExpandHeight = false;
            var columnElement = column.GetComponent<LayoutElement>() ?? column.gameObject.AddComponent<LayoutElement>();
            columnElement.flexibleWidth = 1;
            columnElement.minWidth = 0;

            var slotElement = slot.GetComponent<LayoutElement>() ?? slot.gameObject.AddComponent<LayoutElement>();
            slotElement.minWidth = slotElement.preferredWidth = 140;
            slotElement.minHeight = slotElement.preferredHeight = 76;
            slotElement.flexibleWidth = 0;

            foreach (Transform child in row)
            {
                if (child == column || child == slot) continue;
                var ignore = child.GetComponent<LayoutElement>() ?? child.gameObject.AddComponent<LayoutElement>();
                ignore.ignoreLayout = true;
            }
            var rowElement = row.GetComponent<LayoutElement>() ?? row.gameObject.AddComponent<LayoutElement>();
            rowElement.minHeight = 150;
            rowElement.preferredHeight = -1;

            foreach (var (label, size) in new[] { (title.GetComponent<TMP_Text>(), SettingsTitleSize), (description.GetComponent<TMP_Text>(), SettingsDescriptionSize) })
            {
                if (label == null) continue;
                label.enableAutoSizing = false;
                label.fontSize = size;
                label.textWrappingMode = TextWrappingModes.Normal;
                label.overflowMode = TextOverflowModes.Overflow;
                label.horizontalAlignment = HorizontalAlignmentOptions.Left;
                label.verticalAlignment = VerticalAlignmentOptions.Top;
                EditorUtility.SetDirty(label);
            }
            EditorUtility.SetDirty(row.gameObject);
            return true;
        }

        internal static ToggleSwitch SwitchRow(Transform parent, Prefabs prefabs, string name, string title, string description)
        {
            var row = P.Block(parent, name, 150);
            P.Card(row, 1.4f);
            var titleLabel = Label(row.transform, "Title", title, P.bodyFont, 34, ThemeRole.TextPrimary, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(titleLabel.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(36, 4), new Vector2(-190, -14));
            OneLine(titleLabel);
            var descriptionLabel = Label(row.transform, "Description", description, P.bodyFont, 24, ThemeRole.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(descriptionLabel.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(36, 10), new Vector2(-190, -4));
            descriptionLabel.enableAutoSizing = true;
            descriptionLabel.fontSizeMin = 18;
            descriptionLabel.fontSizeMax = 24;
            descriptionLabel.textWrappingMode = TextWrappingModes.Normal;
            var slot = P.UI("ToggleSlot", row.transform);
            P.Place(slot, new Vector2(1, 0.5f), new Vector2(-100, 0), new Vector2(140, 76));
            var toggle = P.Instantiate(prefabs.Toggle, slot.transform, "Switch");
            P.Stretch(toggle);
            P.RecordOverrides(toggle);
            return toggle.GetComponent<ToggleSwitch>();
        }

        internal static (GameObject state, TMP_Text label, Button button) EmptyState(Transform parent, string name, Sprite icon, string text, string buttonText)
        {
            var state = P.UI(name, parent);
            P.Place(state, new Vector2(0.5f, 0.58f), Vector2.zero, new Vector2(900, 620));
            Role(P.Shape(state.transform, "Icon", icon, RoadmapTheme.CardIconCircle, new Vector2(0.5f, 1), new Vector2(0, -90), new Vector2(150, 150)), ThemeRole.AccentSoft);
            var label = Label(state.transform, "Label", text, P.bodyFont, 34, ThemeRole.TextSecondary, TextAlignmentOptions.Top);
            P.SetAnchors(label.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -380), new Vector2(0, -190));
            var button = P.CreatePressableButton(state.transform, "Button", buttonText, RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            P.SetAnchors(button.gameObject, new Vector2(0.15f, 0), new Vector2(0.85f, 0), new Vector2(0, 40), new Vector2(0, 170));
            return (state, label, button);
        }

        internal static TMP_InputField SearchBox(Transform parent, string name, string placeholder, int limit)
        {
            var (go, input) = InputBox(parent, name, placeholder, limit, TMP_InputField.LineType.SingleLine, RoadmapSpriteFactory.Search);
            P.SetAnchors(go, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -110), new Vector2(-Side, 0));
            return input;
        }

        internal static (GameObject, TMP_InputField) InputBox(Transform parent, string name, string placeholder, int limit,
            TMP_InputField.LineType lineType, Sprite icon)
        {
            var box = P.UI(name, parent);
            box.SetActive(false);
            var border = P.AddSliced(box, RoadmapTheme.CardBorder, 1.3f);
            border.raycastTarget = true;
            Role(border, ThemeRole.Border);
            var fill = P.UI("Fill", box.transform);
            P.Stretch(fill, 4, 4, 4, 4);
            var fillImage = P.AddSliced(fill, P.Hex("#33263F"), 1.38f);
            fillImage.raycastTarget = true;
            Role(fillImage, ThemeRole.InputFill);
            float left = 32;
            if (icon != null)
            {
                Role(P.Shape(box.transform, "Icon", icon, RoadmapTheme.TextSecondary, new Vector2(0, 0.5f), new Vector2(54, 0), new Vector2(42, 42)), ThemeRole.Placeholder);
                left = 92;
            }

            var textArea = P.UI("Text Area", box.transform);
            P.Stretch(textArea, left, 14, 32, 14);
            textArea.AddComponent<RectMask2D>();
            bool multi = lineType != TMP_InputField.LineType.SingleLine;
            var alignment = multi ? TextAlignmentOptions.Left : TextAlignmentOptions.MidlineLeft;
            var placeholderText = P.Text(textArea.transform, "Placeholder", placeholder, P.bodyFont, 36, P.Hex("#8A7C9C"), alignment);
            P.Stretch(placeholderText.gameObject);
            placeholderText.fontStyle = FontStyles.Italic;
            Role(placeholderText, ThemeRole.Placeholder);
            var inputText = P.Text(textArea.transform, "Text", "", P.bodyFont, 36, Color.white, alignment);
            P.Stretch(inputText.gameObject);
            Role(inputText, ThemeRole.TextPrimary);
            placeholderText.textWrappingMode = inputText.textWrappingMode = multi ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            placeholderText.extraPadding = inputText.extraPadding = true;
            inputText.richText = false;

            var input = box.AddComponent<TMP_InputField>();
            var so = new SerializedObject(input);
            so.FindProperty("m_Transition").intValue = (int)Selectable.Transition.None;
            so.FindProperty("m_TargetGraphic").objectReferenceValue = fillImage;
            so.FindProperty("m_TextViewport").objectReferenceValue = P.Rect(textArea);
            so.FindProperty("m_TextComponent").objectReferenceValue = inputText;
            so.FindProperty("m_Placeholder").objectReferenceValue = placeholderText;
            so.FindProperty("m_GlobalFontAsset").objectReferenceValue = P.bodyFont;
            so.FindProperty("m_GlobalPointSize").floatValue = 36;
            so.FindProperty("m_RichText").boolValue = false;
            so.FindProperty("m_ContentType").intValue = (int)TMP_InputField.ContentType.Standard;
            so.FindProperty("m_InputType").intValue = (int)TMP_InputField.InputType.Standard;
            so.FindProperty("m_CharacterValidation").intValue = (int)TMP_InputField.CharacterValidation.None;
            so.FindProperty("m_LineType").intValue = (int)lineType;
            so.FindProperty("m_CharacterLimit").intValue = limit;
            so.FindProperty("m_CustomCaretColor").boolValue = true;
            so.FindProperty("m_CaretColor").colorValue = RoadmapTheme.CurrentGlow;
            so.FindProperty("m_CaretWidth").intValue = 4;
            so.FindProperty("m_SelectionColor").colorValue = P.WithAlpha(RoadmapTheme.CompletedFace, 0.45f);
            so.ApplyModifiedPropertiesWithoutUndo();
            box.SetActive(true);
            return (box, input);
        }

        internal static Graphic Role(Graphic graphic, ThemeRole role)
        {
            var themed = graphic.GetComponent<ThemedGraphic>();
            if (themed == null) themed = graphic.gameObject.AddComponent<ThemedGraphic>();
            P.Set(themed, ("role", (int)role), ("autoDetect", false));
            if (role != ThemeRole.None && ThemeDefaults.Dark().TryGetValue(role, out var color))
                graphic.color = new Color(color.r, color.g, color.b, graphic.color.a);
            return graphic;
        }
    }
}
