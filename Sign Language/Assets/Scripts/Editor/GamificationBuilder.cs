using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SawtakBeidak.AppSettings;
using SawtakBeidak.Community.UI;
using SawtakBeidak.Core;
using SawtakBeidak.Gamification;
using SawtakBeidak.Leaderboard;
using SawtakBeidak.Notifications;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.ProgressPage;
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
using C = SawtakBeidak.EditorTools.CommunityBuilder;

namespace SawtakBeidak.EditorTools
{
    internal static class GamificationBuilder
    {
        private const string Title = "Idak Sawtak";
        private const string LeaderboardScene = "Assets/Scenes/Leaderboard.unity";
        private const string NotificationsScene = "Assets/Scenes/Notifications.unity";
        private const string LeaderboardPrefabs = "Assets/Prefabs/Leaderboard";
        private const string NotificationPrefabs = "Assets/Prefabs/Notifications";
        private const string ResourcesUI = "Assets/Resources/UI";
        private const string PopupPath = ResourcesUI + "/AchievementPopup.prefab";
        private const string ReactionCatalogPath = ResourcesUI + "/ReactionCatalog.asset";
        private const string IconSetPath = ResourcesUI + "/AchievementIcons.asset";
        private const string AvatarPrefabPath = "Assets/Prefabs/Profile/Avatar.prefab";
        private const string TogglePrefabPath = "Assets/Prefabs/Profile/ToggleSwitch.prefab";
        private const string BubblePrefabPath = "Assets/Prefabs/Community/MessageBubble.prefab";
        private const string BadgeRowPath = "Assets/Prefabs/Progress/BadgeRow.prefab";
        private const string SettingsRowPath = "Assets/Prefabs/Settings/SettingsRow.prefab";
        private const string SectionHeaderPath = "Assets/Prefabs/Settings/SectionHeader.prefab";
        private const float HeaderHeight = 190f;
        private const float Side = 60f;

        [MenuItem("Idak Sawtak/Gamification/Build Leaderboard + Notifications Scenes", priority = 200)]
        public static void BuildScenesMenu()
        {
            if (!CanRun()) return;
            foreach (var path in new[] { LeaderboardScene, NotificationsScene })
                if (File.Exists(path) && !EditorUtility.DisplayDialog(Title,
                        Path.GetFileName(path) + " already exists and will be regenerated (manual edits in it are lost).", "Regenerate", "Cancel"))
                    return;
            string result;
            try
            {
                P.LoadAssets();
                EnsureAssets();
                BuildLeaderboardScene();
                BuildNotificationsScene();
                result = "Leaderboard.unity and Notifications.unity are ready and in Build Settings.\n\n" + ApplyPatches();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog(Title, "Failed: " + e.Message, "OK");
                return;
            }
            EditorUtility.DisplayDialog(Title, result, "OK");
        }

        [MenuItem("Idak Sawtak/Gamification/Apply Patches (keeps your edits)", priority = 201)]
        public static void PatchMenu()
        {
            if (!CanRun()) return;
            string result;
            try
            {
                P.LoadAssets();
                EnsureAssets();
                result = ApplyPatches();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog(Title, "Failed: " + e.Message, "OK");
                return;
            }
            EditorUtility.DisplayDialog(Title, result, "OK");
        }

        private static bool CanRun()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK"); return false; }
            return EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo();
        }

        internal static string ApplyPatches()
        {
            var log = new StringBuilder();
            log.AppendLine(PatchBubblePrefab());
            log.AppendLine(PatchBadgeRowPrefab());
            log.AppendLine(PatchScene("Assets/Scenes/Community.unity", PatchCommunity));
            log.AppendLine(PatchScene("Assets/Scenes/Roadmap.unity", PatchRoadmap));
            log.AppendLine(PatchScene("Assets/Scenes/Progress.unity", PatchProgress));
            log.AppendLine(PatchScene("Assets/Scenes/Profile.unity", PatchProfile));
            log.AppendLine(PatchScene("Assets/Scenes/Settings.unity", PatchSettings));
            AssetDatabase.SaveAssets();
            return log.ToString().TrimEnd();
        }

        internal static void EnsureAssets()
        {
            RoadmapSpriteFactory.EnsureFolder(ResourcesUI);
            RoadmapSpriteFactory.EnsureFolder(LeaderboardPrefabs);
            RoadmapSpriteFactory.EnsureFolder(NotificationPrefabs);

            if (AssetDatabase.LoadAssetAtPath<ReactionCatalog>(ReactionCatalogPath) == null)
            {
                var catalog = ScriptableObject.CreateInstance<ReactionCatalog>();
                var reactions = ReactionCatalog.Defaults();
                var icons = new[] { RoadmapSpriteFactory.ReactLike, RoadmapSpriteFactory.Heart, RoadmapSpriteFactory.ReactLaugh,
                                    RoadmapSpriteFactory.ReactWow, RoadmapSpriteFactory.ReactSad, RoadmapSpriteFactory.ReactClap };
                for (int i = 0; i < reactions.Length; i++) reactions[i].icon = icons[i];
                catalog.reactions = reactions;
                AssetDatabase.CreateAsset(catalog, ReactionCatalogPath);
            }

            if (AssetDatabase.LoadAssetAtPath<AchievementIconSet>(IconSetPath) == null)
            {
                var set = ScriptableObject.CreateInstance<AchievementIconSet>();
                set.icons = new[]
                {
                    Icon("steps", RoadmapSpriteFactory.Play, "#7EE2A8"), Icon("numbers", RoadmapSpriteFactory.Hand, "#7EC8FF"),
                    Icon("trophy", RoadmapSpriteFactory.Trophy, "#FFC94A"), Icon("star", RoadmapSpriteFactory.Star, "#FFC94A"),
                    Icon("flame", RoadmapSpriteFactory.Flame, "#FF8A3D"), Icon("camera", RoadmapSpriteFactory.Camera, "#C9B2FF"),
                    Icon("hand", RoadmapSpriteFactory.Hand, "#FF9ACB"), Icon("book", RoadmapSpriteFactory.Book, "#9FB7FF"),
                    Icon("medal", RoadmapSpriteFactory.Gem, "#B07CFF"),
                };
                set.fallbackIcon = RoadmapSpriteFactory.Star;
                set.lockedIcon = RoadmapSpriteFactory.Lock;
                AssetDatabase.CreateAsset(set, IconSetPath);
            }

            P.EnsurePrefab(PopupPath, false, BuildAchievementPopup);
            AssetDatabase.SaveAssets();
        }

        private static AchievementIconSet.Entry Icon(string key, Sprite sprite, string hex) =>
            new AchievementIconSet.Entry { key = key, icon = sprite, color = P.Hex(hex) };

        private static GameObject BuildAchievementPopup()
        {
            var root = P.UI("AchievementPopup", null);
            P.Rect(root).sizeDelta = P.ReferenceResolution;
            var group = root.AddComponent<CanvasGroup>();
            root.AddComponent<ModalAccessibilityRoot>();
            var dim = P.AddImage(root, null, new Color(0.05f, 0.02f, 0.1f, 0.75f));
            dim.raycastTarget = true;
            var backdrop = root.AddComponent<Button>();
            backdrop.transition = Selectable.Transition.None;

            var card = P.UI("Card", root.transform);
            P.Place(card, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(880, 980));
            P.Card(card, 1.1f, P.Hex("#2F2150")).raycastTarget = true;
            var cardBlock = card.AddComponent<Button>();
            cardBlock.transition = Selectable.Transition.None;

            var burst = P.Shape(card.transform, "Burst", RoadmapSpriteFactory.Star, P.WithAlpha(RoadmapTheme.Gold, 0.22f), new Vector2(0.5f, 1), new Vector2(0, -250), new Vector2(460, 460));
            P.Shape(card.transform, "Glow", P.glow, P.WithAlpha(RoadmapTheme.CompletedFace, 0.55f), new Vector2(0.5f, 1), new Vector2(0, -250), new Vector2(520, 520));
            var circle = P.Shape(card.transform, "IconCircle", P.circle, RoadmapTheme.CompletedShadow, new Vector2(0.5f, 1), new Vector2(0, -250), new Vector2(230, 230));
            var icon = P.Shape(circle.transform, "Icon", RoadmapSpriteFactory.Trophy, RoadmapTheme.Gold, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(130, 130));

            var header = P.Text(card.transform, "Header", "Achievement unlocked!", P.bodyFont, 36, RoadmapTheme.Accent, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(header.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -470), new Vector2(-40, -410));
            var title = P.Text(card.transform, "Title", "First Steps", P.headingFont, 60, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -560), new Vector2(-40, -475));
            title.enableAutoSizing = true;
            title.fontSizeMin = 36;
            title.fontSizeMax = 60;
            var description = P.Text(card.transform, "Description", "Complete your first lesson.", P.bodyFont, 34, RoadmapTheme.TextSecondary, TextAlignmentOptions.Top);
            P.SetAnchors(description.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -690), new Vector2(-60, -570));
            description.textWrappingMode = TextWrappingModes.Normal;

            var pill = P.UI("XpPill", card.transform);
            P.Place(pill, new Vector2(0.5f, 0), new Vector2(0, 290), new Vector2(520, 84));
            P.AddSliced(pill, RoadmapTheme.Gem, 1.6f);
            var xp = P.Text(pill.transform, "Label", "+5 Gems", P.headingFont, 38, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(xp.gameObject);

            var close = P.CreatePressableButton(card.transform, "CloseButton", "Continue", RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            P.SetAnchors(close.gameObject, new Vector2(0.12f, 0), new Vector2(0.88f, 0), new Vector2(0, 60), new Vector2(0, 190));

            var view = root.AddComponent<AchievementPopupView>();
            P.Set(view, ("group", group), ("card", P.Rect(card)), ("burst", burst.rectTransform), ("iconCircle", circle), ("icon", icon),
                ("headerLabel", header), ("titleLabel", title), ("descriptionLabel", description), ("xpPill", pill), ("xpLabel", xp),
                ("closeButton", close), ("backdropButton", backdrop));
            return root;
        }

        private static (GameObject safe, GameObject header) Scaffold(string title, out Button back, out GameObject canvasRoot)
        {
            var cameraGo = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" };
            cameraGo.transform.position = new Vector3(0, 0, -10);
            var cam = cameraGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = RoadmapTheme.Background;
            var eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            AuthScreensBuilder.AssignDefaultUIActions(eventSystem.GetComponent<InputSystemUIInputModule>());

            canvasRoot = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)) { layer = 5 };
            canvasRoot.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = P.ReferenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referencePixelsPerUnit = 100;

            var background = P.UI("Background", canvasRoot.transform);
            P.Stretch(background);
            C.Role(P.AddImage(background, null, RoadmapTheme.Background), ThemeRole.Background);
            var glows = P.UI("BackgroundGlows", canvasRoot.transform);
            P.Stretch(glows);
            C.Role(P.Shape(glows.transform, "Glow", P.glow, P.WithAlpha(RoadmapTheme.CompletedFace, 0.16f), new Vector2(0.7f, 0.8f), Vector2.zero, new Vector2(1100, 1100)), ThemeRole.Completed);
            var safe = P.UI("SafeArea", canvasRoot.transform);
            P.Stretch(safe);
            safe.AddComponent<SafeAreaFitter>();

            var header = P.UI("Header", safe.transform);
            P.SetAnchors(header, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -HeaderHeight), Vector2.zero);
            back = C.CircleButton(header.transform, "BackButton", RoadmapSpriteFactory.ChevronLeft, new Vector2(0, 0.5f), new Vector2(Side + 52, 0), 104, 48);
            back.gameObject.AddComponent<AccessibleLabel>().Text = "Back";
            var titleLabel = C.Label(header.transform, "Title", title, P.headingFont, 54, ThemeRole.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.SetAnchors(titleLabel.gameObject, Vector2.zero, Vector2.one, new Vector2(196, 0), new Vector2(-300, 0));
            C.OneLine(titleLabel);
            return (safe, header);
        }

        private static void Register(string path)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.All(s => s.path != path)) scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static ToastView Toast(Transform parent)
        {
            var refs = new Dictionary<string, object>();
            P.BuildToast(parent, refs);
            var toast = (ToastView)refs["toast"];
            ((RectTransform)toast.transform).anchoredPosition = new Vector2(0, 120);
            return toast;
        }

        private static Button LoadMore(RectTransform content, string text)
        {
            var (button, _) = C.SmallButton(content, "LoadMoreButton", text, false);
            var le = button.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = 88;
            button.gameObject.SetActive(false);
            return button;
        }

        private static GameObject BuildLeaderboardRow()
        {
            var avatarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath);
            var root = P.UI("LeaderboardRow", null);
            P.Rect(root).sizeDelta = new Vector2(960, 150);
            var le = root.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = 150;
            var border = P.Card(root, 1.4f);
            var fill = root.transform.Find("Fill").GetComponent<Image>();

            var medal = P.Shape(root.transform, "Medal", P.circle, RoadmapTheme.Gold, new Vector2(0, 0.5f), new Vector2(76, 0), new Vector2(84, 84));
            C.Role(medal, ThemeRole.None);
            var rank = C.Label(root.transform, "Rank", "1", P.headingFont, 40, ThemeRole.None, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Place(rank.gameObject, new Vector2(0, 0.5f), new Vector2(76, 0), new Vector2(110, 84));
            rank.enableAutoSizing = true;
            rank.fontSizeMin = 22;
            rank.fontSizeMax = 40;
            var avatar = P.Instantiate(avatarPrefab, root.transform, "Avatar");
            P.Place(avatar, new Vector2(0, 0.5f), new Vector2(196, 0), new Vector2(104, 104));
            var name = C.Label(root.transform, "Name", "Display Name", P.bodyFont, 34, ThemeRole.TextPrimary, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(name.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(270, 0), new Vector2(-220, -16));
            C.OneLine(name);
            var detail = C.Label(root.transform, "Detail", "@username", P.bodyFont, 26, ThemeRole.Accent, TextAlignmentOptions.TopLeft);
            P.SetAnchors(detail.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(270, 16), new Vector2(-220, -4));
            C.OneLine(detail);
            var xp = C.Label(root.transform, "Xp", "120 XP", P.headingFont, 36, ThemeRole.TextPrimary, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            P.SetAnchors(xp.gameObject, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-210, 0), new Vector2(-34, 0));

            var view = root.AddComponent<LeaderboardRowView>();
            P.Set(view, ("background", fill), ("border", border), ("medal", medal), ("rankLabel", rank), ("avatar", avatar.GetComponent<AvatarView>()),
                ("nameLabel", name), ("detailLabel", detail), ("xpLabel", xp));
            return root;
        }

        private static void BuildLeaderboardScene()
        {
            var rowPrefab = P.EnsurePrefab(LeaderboardPrefabs + "/LeaderboardRow.prefab", false, BuildLeaderboardRow);
            var togglePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TogglePrefabPath);
            var avatarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath);
            if (togglePrefab == null || avatarPrefab == null) throw new InvalidOperationException("Profile prefabs missing: run Idak Sawtak > Profile > Build Profile Scene first.");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var (safe, _) = Scaffold("Weekly Leaderboard", out var back, out var canvas);

            var tabs = P.UI("Tabs", safe.transform);
            P.SetAnchors(tabs, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -HeaderHeight - 110), new Vector2(-Side, -HeaderHeight));
            C.Role(P.AddSliced(tabs, RoadmapTheme.PillBackground, 1.2f), ThemeRole.Pill);
            var (thisTab, thisBg, thisLabel, thisBadge, _) = C.Tab(tabs.transform, "ThisWeekTab", "This week", 0f, 0.5f, true);
            var (lastTab, lastBg, lastLabel, lastBadge, _) = C.Tab(tabs.transform, "LastWeekTab", "Last week", 0.5f, 1f, false);
            Object.DestroyImmediate(thisBadge);
            Object.DestroyImmediate(lastBadge);

            var countdown = C.Label(safe.transform, "Countdown", "New week in 3d 4h 12m", P.bodyFont, 30, ThemeRole.TextSecondary, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(countdown.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -HeaderHeight - 180), new Vector2(-Side, -HeaderHeight - 120));

            var me = P.UI("MyPosition", safe.transform);
            P.SetAnchors(me, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -HeaderHeight - 400), new Vector2(-Side, -HeaderHeight - 196));
            P.Card(me, 1.4f, P.Hex("#4A3480"));
            var myAvatar = P.Instantiate(avatarPrefab, me.transform, "Avatar");
            P.Place(myAvatar, new Vector2(0, 0.5f), new Vector2(110, 0), new Vector2(130, 130));
            P.RecordOverrides(myAvatar);
            var yourRank = C.Label(me.transform, "Caption", "Your rank", P.bodyFont, 28, ThemeRole.TextSecondary, TextAlignmentOptions.BottomLeft);
            P.SetAnchors(yourRank.gameObject, new Vector2(0, 0.5f), new Vector2(0.6f, 1), new Vector2(206, 0), new Vector2(0, -26));
            var myRank = C.Label(me.transform, "Rank", "#4", P.headingFont, 64, ThemeRole.TextPrimary, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            P.SetAnchors(myRank.gameObject, new Vector2(0.6f, 0.2f), new Vector2(1, 0.8f), Vector2.zero, new Vector2(-40, 0));
            var myXp = C.Label(me.transform, "Xp", "120 XP this week", P.bodyFont, 28, ThemeRole.Accent, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            P.SetAnchors(myXp.gameObject, new Vector2(0, 0), new Vector2(0.75f, 0.5f), new Vector2(206, 20), new Vector2(0, -4));
            myXp.textWrappingMode = TextWrappingModes.Normal;
            myXp.enableAutoSizing = true;
            myXp.fontSizeMin = 20;
            myXp.fontSizeMax = 28;

            var vis = P.UI("Visibility", safe.transform);
            P.SetAnchors(vis, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -HeaderHeight - 530), new Vector2(-Side, -HeaderHeight - 416));
            P.Card(vis, 1.4f);
            var visTitle = C.Label(vis.transform, "Title", "Show me on the leaderboard", P.bodyFont, 30, ThemeRole.TextPrimary, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(visTitle.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(36, 0), new Vector2(-190, -10));
            C.OneLine(visTitle);
            var visLabel = C.Label(vis.transform, "State", "Shown to other learners", P.bodyFont, 24, ThemeRole.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(visLabel.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(36, 8), new Vector2(-190, -2));
            var slot = P.UI("ToggleSlot", vis.transform);
            P.Place(slot, new Vector2(1, 0.5f), new Vector2(-100, 0), new Vector2(140, 76));
            var toggle = P.Instantiate(togglePrefab, slot.transform, "Switch");
            P.Stretch(toggle);
            P.RecordOverrides(toggle);

            float listTop = HeaderHeight + 550;
            var (_, content) = P.ScrollView(safe.transform, "RankingScroll", 0, 0, 0, listTop);
            C.VerticalList(content.gameObject, 14, new RectOffset((int)Side, (int)Side, 6, 200), true);
            var loadMore = LoadMore(content, "Load more");
            var loading = C.Spinner(safe.transform, "Loading", new Vector2(0.5f, 0.4f), Vector2.zero, 90);
            var (empty, emptyLabel, emptyButton) = C.EmptyState(safe.transform, "EmptyState", RoadmapSpriteFactory.Trophy, "No one has earned XP this week yet.", "x");
            Object.DestroyImmediate(emptyButton.gameObject);
            P.Place(empty, new Vector2(0.5f, 0.35f), Vector2.zero, new Vector2(900, 520));
            empty.SetActive(false);
            var (error, errorLabel, retry) = C.EmptyState(safe.transform, "ErrorState", RoadmapSpriteFactory.Info, "Couldn't load the leaderboard.", "Try again");
            P.Place(error, new Vector2(0.5f, 0.35f), Vector2.zero, new Vector2(900, 620));
            error.SetActive(false);
            var toast = Toast(safe.transform);

            var controller = canvas.AddComponent<LeaderboardScreenController>();
            P.Set(controller, ("backButton", back), ("thisWeekTab", thisTab), ("lastWeekTab", lastTab), ("thisWeekBackground", thisBg),
                ("lastWeekBackground", lastBg), ("thisWeekLabel", thisLabel), ("lastWeekLabel", lastLabel), ("countdownLabel", countdown),
                ("myRankLabel", myRank), ("myXpLabel", myXp), ("myAvatar", myAvatar.GetComponent<AvatarView>()),
                ("visibleSwitch", toggle.GetComponent<ToggleSwitch>()), ("visibleLabel", visLabel),
                ("listRoot", content), ("rowPrefab", rowPrefab.GetComponent<LeaderboardRowView>()), ("loadMoreButton", loadMore),
                ("loadingState", loading), ("emptyState", empty), ("emptyLabel", emptyLabel), ("errorState", error), ("errorLabel", errorLabel),
                ("retryButton", retry), ("toast", toast));
            EditorSceneManager.SaveScene(scene, LeaderboardScene);
            Register(LeaderboardScene);
        }

        private static GameObject BuildNotificationRow()
        {
            var avatarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath);
            var root = P.UI("NotificationRow", null);
            P.Rect(root).sizeDelta = new Vector2(960, 170);
            var le = root.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = 170;
            var border = P.Card(root, 1.4f);
            border.raycastTarget = true;
            var fill = root.transform.Find("Fill").GetComponent<Image>();
            C.Role(fill, ThemeRole.None);
            var button = root.AddComponent<Button>();
            button.targetGraphic = border;
            button.colors = P.TintColors();

            var circle = P.Shape(root.transform, "IconCircle", P.circle, RoadmapTheme.CompletedShadow, new Vector2(0, 0.5f), new Vector2(96, 0), new Vector2(100, 100));
            C.Role(circle, ThemeRole.CompletedShadow);
            var icon = P.Shape(circle.transform, "Icon", RoadmapSpriteFactory.Bell, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(54, 54));
            C.Role(icon, ThemeRole.OnAccent);
            var avatar = P.Instantiate(avatarPrefab, root.transform, "Avatar");
            P.Place(avatar, new Vector2(0, 0.5f), new Vector2(96, 0), new Vector2(104, 104));
            avatar.SetActive(false);
            var dot = P.Shape(root.transform, "UnreadDot", P.circle, RoadmapTheme.Accent, new Vector2(0, 0.5f), new Vector2(26, 0), new Vector2(18, 18));
            C.Role(dot, ThemeRole.Accent);

            var title = C.Label(root.transform, "Title", "Sima", P.bodyFont, 32, ThemeRole.TextPrimary, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 0.55f), new Vector2(1, 1), new Vector2(170, 0), new Vector2(-150, -16));
            C.OneLine(title);
            var body = C.Label(root.transform, "Body", "sent you a friend request", P.bodyFont, 27, ThemeRole.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(body.gameObject, new Vector2(0, 0), new Vector2(1, 0.55f), new Vector2(170, 14), new Vector2(-40, -2));
            body.textWrappingMode = TextWrappingModes.Normal;
            body.overflowMode = TextOverflowModes.Ellipsis;
            body.enableAutoSizing = true;
            body.fontSizeMin = 20;
            body.fontSizeMax = 27;
            var time = C.Label(root.transform, "Time", "5 min", P.bodyFont, 24, ThemeRole.TextSecondary, TextAlignmentOptions.TopRight);
            P.SetAnchors(time.gameObject, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-150, -60), new Vector2(-34, -20));

            var view = root.AddComponent<NotificationRowView>();
            P.Set(view, ("button", button), ("background", fill), ("iconCircle", circle), ("icon", icon), ("avatar", avatar.GetComponent<AvatarView>()),
                ("titleLabel", title), ("bodyLabel", body), ("timeLabel", time), ("unreadDot", dot),
                ("achievementIcon", RoadmapSpriteFactory.Trophy), ("friendIcon", RoadmapSpriteFactory.AddPerson), ("messageIcon", RoadmapSpriteFactory.Chat),
                ("reactionIcon", RoadmapSpriteFactory.Heart), ("leaderboardIcon", RoadmapSpriteFactory.BarChart), ("reminderIcon", RoadmapSpriteFactory.Clock),
                ("systemIcon", RoadmapSpriteFactory.Bell));
            return root;
        }

        private static void BuildNotificationsScene()
        {
            var rowPrefab = P.EnsurePrefab(NotificationPrefabs + "/NotificationRow.prefab", false, BuildNotificationRow);
            var prefabs = C.EnsurePrefabs(false);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var (safe, header) = Scaffold("Notifications", out var back, out var canvas);
            var gear = C.CircleButton(header.transform, "PreferencesButton", P.gear, new Vector2(1, 0.5f), new Vector2(-Side - 52, 0), 104, 50);
            gear.gameObject.AddComponent<AccessibleLabel>().Text = "Notification settings";
            var (markAll, _) = C.SmallButton(header.transform, "MarkAllButton", "Mark all read", false);
            P.Place(markAll.gameObject, new Vector2(1, 0.5f), new Vector2(-300, 0), new Vector2(250, 76));

            var (_, content) = P.ScrollView(safe.transform, "NotificationsScroll", 0, 0, 0, HeaderHeight + 10);
            C.VerticalList(content.gameObject, 14, new RectOffset((int)Side, (int)Side, 6, 200), true);
            var loadMore = LoadMore(content, "Load more");
            var loading = C.Spinner(safe.transform, "Loading", new Vector2(0.5f, 0.55f), Vector2.zero, 90);
            var (empty, _, emptyButton) = C.EmptyState(safe.transform, "EmptyState", RoadmapSpriteFactory.Bell,
                "You're all caught up!\nNew friend requests, messages and achievements show up here.", "x");
            Object.DestroyImmediate(emptyButton.gameObject);
            empty.SetActive(false);
            var (error, errorLabel, retry) = C.EmptyState(safe.transform, "ErrorState", RoadmapSpriteFactory.Info, "Couldn't load notifications.", "Try again");
            error.SetActive(false);
            var toast = Toast(safe.transform);

            var controller = canvas.AddComponent<NotificationsScreenController>();
            P.Set(controller, ("backButton", back), ("markAllButton", markAll), ("preferencesButton", gear),
                ("listRoot", content), ("rowPrefab", rowPrefab.GetComponent<NotificationRowView>()), ("loadMoreButton", loadMore),
                ("loadingState", loading), ("emptyState", empty), ("errorState", error), ("errorLabel", errorLabel), ("retryButton", retry),
                ("toast", toast));
            EditorSceneManager.SaveScene(scene, NotificationsScene);
            Register(NotificationsScene);
            BuildNotificationSettingsScene();
        }

        internal const string NotificationSettingsScene = "Assets/Scenes/NotificationSettings.unity";

        internal static void BuildNotificationSettingsScene()
        {
            var prefabs = C.EnsurePrefabs(false);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var (safe, _) = Scaffold("Notification settings", out var back, out var canvas);
            var (_, content) = P.ScrollView(safe.transform, "SettingsScroll", 0, 0, 0, HeaderHeight + 10);
            C.VerticalList(content.gameObject, 18, new RectOffset((int)Side, (int)Side, 6, 200), true);
            var enabled = C.SwitchRow(content, prefabs, "EnabledRow", "All notifications", "Turn off to pause every notification.");
            C.SectionNote(content, "Note", "Choose what you want to hear about:");
            ToggleSwitch Row(string name, string title, string description)
            {
                var toggle = C.SwitchRow(content, prefabs, name, title, description);
                toggle.GetComponentInParent<LayoutElement>().gameObject.AddComponent<CanvasGroup>();
                return toggle;
            }
            var achievements = Row("AchievementsRow", "Achievements", "Badges you unlock and bonus XP.");
            var friends = Row("FriendsRow", "Friends", "New followers and new friends.");
            var messages = Row("MessagesRow", "Messages", "New messages and replies.");
            var reactions = Row("ReactionsRow", "Reactions", "When someone reacts to your message.");
            var leaderboard = Row("LeaderboardRow", "Weekly results", "Your rank when a new week starts.");
            var reminders = Row("RemindersRow", "Learning reminders", "A nudge in the evening if you haven't practiced.");
            C.SectionNote(content, "InAppNote", "These notifications appear inside the app.");
            var loading = C.Spinner(safe.transform, "Loading", new Vector2(0.5f, 0.55f), Vector2.zero, 90);
            loading.SetActive(false);
            var toast = Toast(safe.transform);

            var controller = canvas.AddComponent<NotificationSettingsScreenController>();
            P.Set(controller, ("backButton", back), ("enabledSwitch", enabled), ("achievementsSwitch", achievements),
                ("friendsSwitch", friends), ("messagesSwitch", messages), ("reactionsSwitch", reactions),
                ("leaderboardSwitch", leaderboard), ("remindersSwitch", reminders), ("loadingState", loading), ("toast", toast));
            EditorSceneManager.SaveScene(scene, NotificationSettingsScene);
            Register(NotificationSettingsScene);
        }

        private static string PatchBubblePrefab()
        {
            if (!File.Exists(BubblePrefabPath)) return "MessageBubble prefab: not found (build Community first).";
            var root = PrefabUtility.LoadPrefabContents(BubblePrefabPath);
            try
            {
                var view = root.GetComponent<MessageBubbleView>();
                var so = new SerializedObject(view);
                if (so.FindProperty("replyBox").objectReferenceValue != null) return "MessageBubble prefab: already up to date.";
                var bubble = root.transform.Find("Bubble");

                var reply = P.UI("ReplyQuote", bubble);
                P.SetAnchors(reply, new Vector2(0, 1), new Vector2(1, 1), new Vector2(20, -112), new Vector2(-20, -12));
                var replyBg = P.AddSliced(reply, new Color(0, 0, 0, 0.2f), 2f);
                replyBg.raycastTarget = true;
                C.Role(replyBg, ThemeRole.None);
                var accent = P.UI("Accent", reply.transform);
                P.SetAnchors(accent, new Vector2(0, 0), new Vector2(0, 1), new Vector2(8, 12), new Vector2(16, -12));
                C.Role(P.AddImage(accent, null, RoadmapTheme.Accent), ThemeRole.Accent);
                var sender = C.Label(reply.transform, "Sender", "You", P.bodyFont, 24, ThemeRole.None, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
                P.SetAnchors(sender.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(32, 0), new Vector2(-16, -8));
                C.OneLine(sender);
                var body = C.Label(reply.transform, "Body", "Original message", P.bodyFont, 24, ThemeRole.None, TextAlignmentOptions.TopLeft);
                P.SetAnchors(body.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(32, 8), new Vector2(-16, 0));
                C.OneLine(body);
                body.richText = false;
                var replyButton = reply.AddComponent<Button>();
                replyButton.targetGraphic = replyBg;
                replyButton.colors = P.TintColors();
                reply.AddComponent<AccessibleLabel>().Text = "Go to the original message";
                reply.SetActive(false);

                var pill = P.UI("Reactions", root.transform);
                P.Place(pill, new Vector2(1, 0.5f), new Vector2(-60, -40), new Vector2(160, 52));
                var pillBg = P.AddSliced(pill, RoadmapTheme.PillBackground, 2.4f);
                pillBg.raycastTarget = true;
                C.Role(pillBg, ThemeRole.SurfaceElevated);
                var icons = new List<Object>();
                for (int i = 0; i < 3; i++)
                {
                    var icon = P.Shape(pill.transform, "Icon" + i, RoadmapSpriteFactory.Heart, Color.white, new Vector2(0, 0.5f), new Vector2(34 + i * 40, 0), new Vector2(34, 34));
                    C.Role(icon, ThemeRole.None);
                    icons.Add(icon);
                }
                var count = C.Label(pill.transform, "Count", "2", P.bodyFont, 24, ThemeRole.TextPrimary, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
                P.Stretch(count.gameObject, 0, 0, 16, 0);
                var pillButton = pill.AddComponent<Button>();
                pillButton.targetGraphic = pillBg;
                pillButton.colors = P.TintColors();
                pill.AddComponent<AccessibleLabel>().Text = "Reactions: see who reacted";
                pill.SetActive(false);

                P.Set(view, ("replyBox", P.Rect(reply)), ("replyBackground", replyBg), ("replySenderLabel", sender), ("replyBodyLabel", body),
                    ("replyButton", replyButton), ("reactionsPill", P.Rect(pill)), ("reactionIcons", icons.ToArray()),
                    ("reactionsCountLabel", count), ("reactionsButton", pillButton));
                PrefabUtility.SaveAsPrefabAsset(root, BubblePrefabPath);
                return "MessageBubble prefab: added the reply quote and the reactions pill.";
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static string PatchBadgeRowPrefab()
        {
            if (!File.Exists(BadgeRowPath)) return "BadgeRow prefab: not found (build Progress first).";
            var root = PrefabUtility.LoadPrefabContents(BadgeRowPath);
            try
            {
                var view = root.GetComponent<BadgeRowView>();
                if (new SerializedObject(view).FindProperty("progressBar").objectReferenceValue != null) return "BadgeRow prefab: already up to date.";
                var track = P.UI("ProgressBar", root.transform);
                P.SetAnchors(track, new Vector2(0, 0), new Vector2(1, 0), new Vector2(156, 8), new Vector2(-30, 20));
                C.Role(P.AddSliced(track, P.Hex("#4A3A6E"), 6f), ThemeRole.Track);
                var fill = P.UI("Fill", track.transform);
                P.Stretch(fill);
                C.Role(P.AddSliced(fill, RoadmapTheme.CardIconCircle, 6f), ThemeRole.AccentSoft);
                var bar = track.AddComponent<ProgressBarView>();
                P.Set(bar, ("fill", P.Rect(fill)));
                P.Set(view, ("progressBar", bar));
                PrefabUtility.SaveAsPrefabAsset(root, BadgeRowPath);
                return "BadgeRow prefab: added the progress bar.";
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static string PatchScene(string path, Func<List<string>, bool> patch)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (!File.Exists(path)) return name + ": scene not found (skipped).";
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var notes = new List<string>();
            if (!patch(notes) || notes.Count == 0) return name + ": " + (notes.Count == 0 ? "already up to date." : string.Join(", ", notes) + ".");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return name + ": " + string.Join(", ", notes) + ".";
        }

        private static bool PatchCommunity(List<string> notes)
        {
            var conversation = Object.FindFirstObjectByType<ConversationPanel>(FindObjectsInactive.Include);
            if (conversation == null) { notes.Add("conversation panel not found"); return false; }
            var cso = new SerializedObject(conversation);

            var sheet = cso.FindProperty("messageOptions").objectReferenceValue as MessageOptionsSheet;
            if (sheet != null && new SerializedObject(sheet).FindProperty("replyButton").objectReferenceValue == null)
            {
                var card = sheet.transform.Find("Card") as RectTransform;
                var list = card != null ? card.Find("Options") : null;
                if (list != null)
                {
                    card.offsetMax = new Vector2(card.offsetMax.x, card.offsetMax.y + 250);
                    var catalog = AssetDatabase.LoadAssetAtPath<ReactionCatalog>(ReactionCatalogPath);
                    var row = P.Block(list, "ReactionsRow", 120);
                    row.transform.SetSiblingIndex(1);
                    var layout = row.AddComponent<HorizontalLayoutGroup>();
                    layout.spacing = 12;
                    layout.childControlWidth = layout.childControlHeight = true;
                    layout.childForceExpandWidth = layout.childForceExpandHeight = true;
                    var buttons = new List<Object>();
                    var selections = new List<Object>();
                    foreach (var reaction in catalog.reactions)
                    {
                        var go = P.UI(reaction.key, row.transform);
                        var bg = P.AddSliced(go, RoadmapTheme.PillBackground, 1.8f);
                        bg.raycastTarget = true;
                        C.Role(bg, ThemeRole.Pill);
                        var selected = P.UI("Selected", go.transform);
                        P.Stretch(selected);
                        var selectedImage = P.AddSliced(selected, P.WithAlpha(RoadmapTheme.CompletedFace, 0.55f), 1.8f);
                        C.Role(selectedImage, ThemeRole.None);
                        selectedImage.enabled = false;
                        var icon = P.Shape(go.transform, "Icon", reaction.icon, reaction.color, new Vector2(0.5f, 0.62f), Vector2.zero, new Vector2(54, 54));
                        C.Role(icon, ThemeRole.None);
                        var word = C.Label(go.transform, "Label", reaction.label, P.bodyFont, 18, ThemeRole.TextSecondary, TextAlignmentOptions.Bottom);
                        P.Stretch(word.gameObject, 2, 6, 2, 0);
                        var button = go.AddComponent<Button>();
                        button.targetGraphic = bg;
                        button.colors = P.TintColors();
                        go.AddComponent<AccessibleLabel>().Text = "React " + reaction.label;
                        buttons.Add(button);
                        selections.Add(selectedImage);
                    }
                    var replyBlock = P.Block(list, "ReplyRow", 100);
                    replyBlock.transform.SetSiblingIndex(2);
                    var (reply, _) = C.SmallButton(replyBlock.transform, "ReplyButton", "Reply", false);
                    P.Stretch(reply.gameObject);
                    P.Set(sheet, ("replyButton", reply), ("reactionsRow", row), ("reactionButtons", buttons.ToArray()),
                        ("reactionSelections", selections.ToArray()));
                    var keys = new SerializedObject(sheet);
                    var keysProp = keys.FindProperty("reactionKeys");
                    keysProp.arraySize = catalog.reactions.Length;
                    for (int i = 0; i < catalog.reactions.Length; i++) keysProp.GetArrayElementAtIndex(i).stringValue = catalog.reactions[i].key;
                    keys.ApplyModifiedPropertiesWithoutUndo();
                    notes.Add("added Reply and reactions to the message options");
                }
            }

            if (cso.FindProperty("replyBar").objectReferenceValue == null)
            {
                var bar = P.UI("ReplyBar", conversation.transform);
                P.SetAnchors(bar, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 180), new Vector2(0, 290));
                C.Role(P.AddImage(bar, null, RoadmapTheme.BarBackground), ThemeRole.Bar).raycastTarget = true;
                var accent = P.UI("Accent", bar.transform);
                P.SetAnchors(accent, new Vector2(0, 0), new Vector2(0, 1), new Vector2(Side - 20, 16), new Vector2(Side - 12, -16));
                C.Role(P.AddImage(accent, null, RoadmapTheme.Accent), ThemeRole.Accent);
                var sender = C.Label(bar.transform, "Sender", "Replying to Sima", P.bodyFont, 26, ThemeRole.Accent, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
                P.SetAnchors(sender.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(Side + 4, 0), new Vector2(-140, -8));
                C.OneLine(sender);
                var body = C.Label(bar.transform, "Body", "Message", P.bodyFont, 26, ThemeRole.TextSecondary, TextAlignmentOptions.TopLeft);
                P.SetAnchors(body.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(Side + 4, 8), new Vector2(-140, 0));
                C.OneLine(body);
                var cancel = C.CircleButton(bar.transform, "CancelReplyButton", RoadmapSpriteFactory.Close, new Vector2(1, 0.5f), new Vector2(-Side - 30, 0), 80, 34);
                cancel.gameObject.AddComponent<AccessibleLabel>().Text = "Cancel reply";
                bar.SetActive(false);
                var composer = cso.FindProperty("composer").objectReferenceValue as GameObject;
                if (composer != null) bar.transform.SetSiblingIndex(composer.transform.GetSiblingIndex() + 1);
                P.Set(conversation, ("replyBar", bar), ("replyBarSender", sender), ("replyBarBody", body), ("replyCancelButton", cancel));
                notes.Add("added the reply bar");
            }
            return true;
        }

        private static bool PatchRoadmap(List<string> notes)
        {
            if (Object.FindFirstObjectByType<NotificationBellView>(FindObjectsInactive.Include) != null) return true;
            var header = Object.FindFirstObjectByType<RoadmapHeaderView>(FindObjectsInactive.Include);
            if (header == null) { notes.Add("header not found"); return false; }

            var bell = C.CircleButton(header.transform, "NotificationsButton", RoadmapSpriteFactory.Bell, new Vector2(1, 1), new Vector2(-110, -160), 88, 44);
            var (badge, badgeLabel) = C.Badge(bell.transform, "Badge", new Vector2(1, 1), new Vector2(-8, -8));
            badge.SetActive(false);
            bell.gameObject.AddComponent<AccessibleLabel>().Text = "Notifications";
            var view = bell.gameObject.AddComponent<NotificationBellView>();
            P.Set(view, ("button", bell), ("badge", badge), ("badgeLabel", badgeLabel));

            var trophy = C.CircleButton(header.transform, "LeaderboardButton", RoadmapSpriteFactory.Trophy, new Vector2(1, 1), new Vector2(-212, -160), 88, 44);
            trophy.gameObject.AddComponent<AccessibleLabel>().Text = "Weekly leaderboard";
            var open = trophy.gameObject.AddComponent<OpenSceneButton>();
            P.Set(open, ("sceneName", SceneNames.Leaderboard), ("push", true));
            notes.Add("added the notification bell and the leaderboard button to the header (move them in Edit Mode if you like)");
            return true;
        }

        private static bool PatchProgress(List<string> notes)
        {
            if (Object.FindObjectsByType<OpenSceneButton>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length > 0) return true;
            var anchor = Object.FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(t => t.name == "AchievementsTitle");
            if (anchor == null) { notes.Add("achievements section not found"); return false; }

            var card = P.Block(anchor.parent, "LeaderboardCard", 160);
            card.transform.SetSiblingIndex(anchor.GetSiblingIndex());
            var border = P.Card(card, 1.4f, P.Hex("#4A3480"));
            border.raycastTarget = true;
            var circle = P.Shape(card.transform, "IconCircle", P.circle, RoadmapTheme.CompletedShadow, new Vector2(0, 0.5f), new Vector2(86, 0), new Vector2(100, 100));
            P.Shape(circle.transform, "Icon", RoadmapSpriteFactory.Trophy, RoadmapTheme.Gold, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(56, 56));
            var title = P.Text(card.transform, "Title", "Weekly leaderboard", P.headingFont, 38, Color.white, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(160, 0), new Vector2(-90, -18));
            var subtitle = P.Text(card.transform, "Subtitle", "See where you rank this week", P.bodyFont, 28, RoadmapTheme.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(subtitle.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(160, 18), new Vector2(-90, -4));
            P.Shape(card.transform, "Chevron", P.chevron, RoadmapTheme.TextSecondary, new Vector2(1, 0.5f), new Vector2(-50, 0), new Vector2(40, 40));
            var button = card.AddComponent<Button>();
            button.targetGraphic = border;
            button.colors = P.TintColors();
            var open = card.AddComponent<OpenSceneButton>();
            P.Set(open, ("sceneName", SceneNames.Leaderboard), ("push", true));
            notes.Add("added the Weekly leaderboard card above Achievements");
            return true;
        }

        private static bool PatchProfile(List<string> notes)
        {
            var controller = Object.FindFirstObjectByType<ProfileScreenController>(FindObjectsInactive.Include);
            if (controller == null) { notes.Add("profile controller not found"); return false; }
            var so = new SerializedObject(controller);
            if (so.FindProperty("achievementsSummaryLabel").objectReferenceValue != null) return true;
            var viewAll = so.FindProperty("viewAllButton").objectReferenceValue as Button;
            if (viewAll == null) { notes.Add("achievements header not found"); return false; }
            var summary = P.Text(viewAll.transform.parent, "Summary", "3 of 10 · 30%", P.bodyFont, 28, RoadmapTheme.TextSecondary, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            P.SetAnchors(summary.gameObject, new Vector2(0.42f, 0), new Vector2(0.72f, 1), Vector2.zero, Vector2.zero);
            C.Role(summary, ThemeRole.TextSecondary);
            P.Set(controller, ("achievementsSummaryLabel", summary));
            var label = viewAll.GetComponent<TMP_Text>();
            if (label != null) label.text = "View All";
            notes.Add("added the achievements completion summary (View All now opens Progress)");
            return true;
        }

        private static bool PatchSettings(List<string> notes)
        {
            var controller = Object.FindFirstObjectByType<SettingsScreenController>(FindObjectsInactive.Include);
            if (controller == null) { notes.Add("settings controller not found"); return false; }
            var so = new SerializedObject(controller);
            if (so.FindProperty("textSizeRow").objectReferenceValue != null) return true;

            var rowPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SettingsRowPath);
            var sectionPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SectionHeaderPath);
            var togglePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TogglePrefabPath);
            var sound = so.FindProperty("soundSwitch").objectReferenceValue as ToggleSwitch;
            var notifications = so.FindProperty("notificationsRow").objectReferenceValue as SettingsRowView;
            if (rowPrefab == null || sectionPrefab == null || togglePrefab == null || sound == null) { notes.Add("settings prefabs not found"); return false; }

            var soundRow = sound.GetComponentInParent<SettingsRowView>(true).transform;
            var content = soundRow.parent;
            int index = soundRow.GetSiblingIndex() + 1;

            var section = P.Instantiate(sectionPrefab, content, "AccessibilityHeader");
            section.transform.Find("Label").GetComponent<TMP_Text>().text = "Accessibility";
            section.transform.SetSiblingIndex(index++);
            P.RecordOverrides(section);

            GameObject Row(string name, string title, string subtitle, Sprite icon, string accessory)
            {
                var go = P.Instantiate(rowPrefab, content, name);
                go.transform.SetSiblingIndex(index++);
                var view = go.GetComponent<SettingsRowView>();
                P.Set(view, ("title", title), ("subtitle", subtitle), ("icon", icon));
                view.Apply();
                go.transform.Find("Chevron").gameObject.SetActive(accessory == "chevron");
                go.transform.Find("Badge").gameObject.SetActive(false);
                go.transform.Find("Value").gameObject.SetActive(accessory == "value");
                if (accessory == "toggle")
                {
                    var toggle = P.Instantiate(togglePrefab, go.transform.Find("ToggleSlot"), "Switch");
                    P.Stretch(toggle);
                    P.RecordOverrides(toggle);
                }
                P.RecordOverrides(go);
                return go;
            }
            var textSize = Row("TextSizeRow", "Text size", "Tap to change: Default, Large, Larger", RoadmapSpriteFactory.Book, "value");

            if (notifications != null)
            {
                notifications.transform.Find("Badge")?.gameObject.SetActive(false);
                notifications.transform.Find("Chevron")?.gameObject.SetActive(true);
                P.Set(notifications, ("subtitle", "Choose what you're notified about"));
                notifications.Apply();
                P.RecordOverrides(notifications.gameObject);
            }

            P.Set(controller, ("textSizeRow", textSize.GetComponent<SettingsRowView>()));
            notes.Add("added Accessibility (Text size) and enabled Notifications");
            return true;
        }
    }
}
