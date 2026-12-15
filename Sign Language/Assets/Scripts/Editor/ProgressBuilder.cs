using System;
using System.IO;
using System.Linq;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.ProgressPage;
using SawtakBeidak.Roadmap;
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
    public static class ProgressBuilder
    {
        private const string Title = "Idak Sawtak";
        private const string ScenePath = "Assets/Scenes/Progress.unity";
        private const string PrefabFolder = "Assets/Prefabs/Progress";
        private const float HeaderHeight = 270f;
        private const float NavHeight = 190f;

        private sealed class Prefabs
        {
            public GameObject StatCard, UnitCard, BadgeRow, Avatar, StatItem, NavButton;
        }

        [MenuItem("Idak Sawtak/Progress/Build Progress Scene", priority = 200)]
        public static void BuildScene() => Run(false);

        [MenuItem("Idak Sawtak/Progress/Rebuild Progress Scene + Prefabs (Overwrite)", priority = 201)]
        public static void RebuildEverything()
        {
            if (EditorUtility.DisplayDialog(Title, "This regenerates Progress.unity AND the prefabs in Assets/Prefabs/Progress. Continue?", "Rebuild", "Cancel"))
                Run(true);
        }

        [MenuItem("Idak Sawtak/Progress/Open Progress Scene", priority = 202)]
        public static void OpenScene()
        {
            if (!File.Exists(ScenePath))
                EditorUtility.DisplayDialog(Title, "Progress.unity doesn't exist yet. Use Build Progress Scene first.", "OK");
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
            if (!overwritePrefabs && File.Exists(ScenePath) && !EditorUtility.DisplayDialog(Title,
                    "Progress.unity already exists and will be regenerated (manual scene edits are lost). Prefabs are kept.",
                    "Regenerate", "Cancel"))
                return;

            string step = "loading assets";
            try
            {
                EditorUtility.DisplayProgressBar(Title, "Preparing…", 0.1f);
                P.LoadAssets();

                step = "creating the scene";
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

                step = "creating prefabs";
                EditorUtility.DisplayProgressBar(Title, "Creating prefabs…", 0.35f);
                var prefabs = EnsurePrefabs(overwritePrefabs);

                step = "building the Progress screen";
                EditorUtility.DisplayProgressBar(Title, "Building the Progress screen…", 0.7f);
                BuildSceneContents(prefabs);

                step = "saving Progress.unity";
                EditorSceneManager.SaveScene(scene, ScenePath);

                step = "updating Build Settings";
                RegisterScene();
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

            EditorUtility.DisplayDialog(Title, "Progress.unity is ready and in Build Settings.\n\n" +
                "The Progress tab in Roadmap and Profile now opens it. Press Play (signed in) to test.", "OK");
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

        private static Prefabs EnsurePrefabs(bool overwrite)
        {
            RoadmapSpriteFactory.EnsureFolder(PrefabFolder);
            var prefabs = new Prefabs
            {
                Avatar = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Profile/Avatar.prefab"),
                StatItem = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Profile/StatItem.prefab"),
                NavButton = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Roadmap/NavButton.prefab"),
            };
            if (prefabs.Avatar == null || prefabs.StatItem == null || prefabs.NavButton == null)
                throw new InvalidOperationException("Profile/Roadmap prefabs not found. Build the Roadmap and Profile scenes once first.");

            prefabs.StatCard = P.EnsurePrefab(PrefabFolder + "/StatCard.prefab", overwrite, BuildStatCard);
            prefabs.UnitCard = P.EnsurePrefab(PrefabFolder + "/UnitProgressCard.prefab", overwrite, BuildUnitCard);
            prefabs.BadgeRow = P.EnsurePrefab(PrefabFolder + "/BadgeRow.prefab", overwrite, BuildBadgeRow);
            return prefabs;
        }

        private static GameObject BuildStatCard()
        {
            var root = P.UI("StatCard", null);
            P.Rect(root).sizeDelta = new Vector2(478, 200);
            P.Card(root, 1.4f);
            var circle = P.Shape(root.transform, "IconCircle", P.circle, RoadmapTheme.PillBackground, new Vector2(0, 0.5f), new Vector2(76, 0), new Vector2(96, 96));
            P.Shape(circle.transform, "Icon", P.star, RoadmapTheme.StarOn, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(56, 56));
            var value = P.Text(root.transform, "Value", "0", P.headingFont, 58, Color.white, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(value.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(146, -6), new Vector2(-20, -16));
            value.enableAutoSizing = true;
            value.fontSizeMin = 36;
            value.fontSizeMax = 58;
            value.textWrappingMode = TextWrappingModes.NoWrap;
            var caption = P.Text(root.transform, "Caption", "Caption", P.bodyFont, 28, RoadmapTheme.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(caption.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(146, 14), new Vector2(-20, 0));
            caption.enableAutoSizing = true;
            caption.fontSizeMin = 20;
            caption.fontSizeMax = 28;

            var view = root.AddComponent<StatCardView>();
            P.Set(view, ("valueLabel", value), ("captionLabel", caption));
            return root;
        }

        private static GameObject BuildUnitCard()
        {
            var root = P.UI("UnitProgressCard", null);
            P.Rect(root).sizeDelta = new Vector2(980, 196);
            var le = root.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = 196;
            var border = P.Card(root, 1.4f);
            border.raycastTarget = true;

            var iconCircle = P.Shape(root.transform, "IconCircle", P.circle, RoadmapTheme.CompletedFace, new Vector2(0, 0.5f), new Vector2(84, 10), new Vector2(100, 100));
            var icon = P.Shape(iconCircle.transform, "Icon", P.book, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(54, 54));

            var title = P.Text(root.transform, "Title", "Unit", P.headingFont, 40, Color.white, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(160, 6), new Vector2(-230, -22));
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.overflowMode = TextOverflowModes.Ellipsis;
            var count = P.Text(root.transform, "Count", "0 / 0 lessons", P.bodyFont, 30, RoadmapTheme.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(count.gameObject, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(160, -44), new Vector2(-230, 0));

            var pill = P.UI("StatusPill", root.transform);
            P.TopRight(pill, new Vector2(-30, -28), new Vector2(190, 52));
            var pillImage = P.AddSliced(pill, RoadmapTheme.CompletedFace, 1.8f);
            var status = P.Text(pill.transform, "Label", "In progress", P.bodyFont, 24, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(status.gameObject);
            var percent = P.Text(root.transform, "Percent", "0%", P.headingFont, 40, Color.white, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            P.SetAnchors(percent.gameObject, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-220, -54), new Vector2(-30, 0));

            var track = P.UI("ProgressBar", root.transform);
            P.SetAnchors(track, new Vector2(0, 0), new Vector2(1, 0), new Vector2(160, 30), new Vector2(-30, 54));
            P.AddSliced(track, P.Hex("#4A3A6E"), 4f);
            var fill = P.UI("Fill", track.transform);
            P.Stretch(fill);
            P.AddSliced(fill, RoadmapTheme.CardIconCircle, 4f);
            var bar = track.AddComponent<ProgressBarView>();
            P.Set(bar, ("fill", P.Rect(fill)));

            var button = root.AddComponent<Button>();
            button.targetGraphic = border;
            button.colors = P.TintColors();

            var view = root.AddComponent<UnitProgressCardView>();
            P.Set(view, ("titleLabel", title), ("countLabel", count), ("percentLabel", percent), ("statusLabel", status),
                ("statusPill", pillImage), ("icon", icon), ("iconCircle", iconCircle), ("bar", bar), ("button", button),
                ("completedIcon", RoadmapSpriteFactory.Trophy), ("inProgressIcon", P.book));
            return root;
        }

        private static GameObject BuildBadgeRow()
        {
            var root = P.UI("BadgeRow", null);
            P.Rect(root).sizeDelta = new Vector2(980, 150);
            var le = root.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = 150;
            P.Card(root, 1.4f);
            var group = root.AddComponent<CanvasGroup>();

            var iconCircle = P.Shape(root.transform, "IconCircle", P.circle, RoadmapTheme.CompletedShadow, new Vector2(0, 0.5f), new Vector2(80, 0), new Vector2(96, 96));
            var icon = P.Shape(iconCircle.transform, "Icon", P.star, RoadmapTheme.StarOn, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(54, 54));
            var title = P.Text(root.transform, "Title", "Badge", P.bodyFont, 36, Color.white, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(156, 0), new Vector2(-210, -18));
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.overflowMode = TextOverflowModes.Ellipsis;
            var description = P.Text(root.transform, "Description", "", P.bodyFont, 28, RoadmapTheme.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(description.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(156, 14), new Vector2(-30, -4));
            description.enableAutoSizing = true;
            description.fontSizeMin = 20;
            description.fontSizeMax = 28;
            var status = P.Text(root.transform, "Status", "Locked", P.bodyFont, 26, RoadmapTheme.Accent, TextAlignmentOptions.TopRight, FontStyles.Bold);
            P.SetAnchors(status.gameObject, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-260, -60), new Vector2(-30, -22));

            var view = root.AddComponent<BadgeRowView>();
            P.Set(view, ("iconCircle", iconCircle), ("icon", icon), ("titleLabel", title), ("descriptionLabel", description),
                ("statusLabel", status), ("group", group));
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
            P.AddImage(background, null, RoadmapTheme.Background);
            var glows = P.UI("BackgroundGlows", canvasGo.transform);
            P.Stretch(glows);
            P.Shape(glows.transform, "GlowTop", P.glow, P.WithAlpha(RoadmapTheme.CompletedFace, 0.16f), new Vector2(0.75f, 0.85f), Vector2.zero, new Vector2(1100, 1100));
            P.Shape(glows.transform, "GlowBottom", P.glow, P.WithAlpha(RoadmapTheme.CurrentGlow, 0.10f), new Vector2(0.2f, 0.3f), Vector2.zero, new Vector2(1000, 1000));

            var safeArea = P.UI("SafeArea", canvasGo.transform);
            P.Stretch(safeArea);
            safeArea.AddComponent<SafeAreaFitter>();

            var r = new System.Collections.Generic.Dictionary<string, object>();
            BuildHeader(safeArea.transform, prefabs, r);
            BuildContent(safeArea.transform, prefabs, r);
            BuildStates(safeArea.transform, r);
            BuildBottomNavigation(safeArea.transform, prefabs);
            BuildToast(safeArea.transform, r);

            r["unitCardPrefab"] = prefabs.UnitCard.GetComponent<UnitProgressCardView>();
            r["badgeRowPrefab"] = prefabs.BadgeRow.GetComponent<BadgeRowView>();
            r["starIcon"] = P.star;
            r["flameIcon"] = P.flame;
            r["gemIcon"] = P.gem;
            r["lockIcon"] = P.lockIcon;

            var controller = canvasGo.AddComponent<ProgressScreenController>();
            P.Set(controller, r.Select(pair => (pair.Key, pair.Value)).ToArray());
        }

        private static void BuildHeader(Transform parent, Prefabs prefabs, System.Collections.Generic.Dictionary<string, object> r)
        {
            var header = P.UI("Header", parent);
            var rt = P.Rect(header);
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = new Vector2(0, HeaderHeight);
            P.AddImage(header, null, RoadmapTheme.Background).raycastTarget = true;

            var title = P.Text(header.transform, "Title", "My Progress", P.headingFont, 64, Color.white, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            P.TopLeft(title.gameObject, new Vector2(56, -46), new Vector2(620, 90));
            var subtitle = P.Text(header.transform, "Subtitle", "See how far you've come!", P.bodyFont, 34, RoadmapTheme.TextSecondary, TextAlignmentOptions.TopLeft);
            P.TopLeft(subtitle.gameObject, new Vector2(58, -140), new Vector2(620, 50));

            var avatar = P.Instantiate(prefabs.Avatar, header.transform, "Avatar");
            P.TopRight(avatar, new Vector2(-50, -40), new Vector2(150, 150));
            var hit = avatar.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            var avatarButton = avatar.AddComponent<Button>();
            avatarButton.targetGraphic = hit;
            P.RecordOverrides(avatar);

            var pill = P.UI("StreakCounter", header.transform);
            P.TopRight(pill, new Vector2(-224, -74), new Vector2(160, 84));
            P.AddSliced(pill, RoadmapTheme.PillBackground, 1.2f);
            P.Shape(pill.transform, "FlameIcon", P.flame, RoadmapTheme.Flame, new Vector2(0, 0.5f), new Vector2(46, 2), new Vector2(50, 50));
            P.Shape(pill.transform, "FlameInner", P.flame, RoadmapTheme.FlameInner, new Vector2(0, 0.5f), new Vector2(46, -6), new Vector2(26, 26));
            var streak = P.Text(pill.transform, "Value", "–", P.headingFont, 40, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.SetAnchors(streak.gameObject, Vector2.zero, Vector2.one, new Vector2(84, 0), new Vector2(-12, 0));

            r["avatar"] = avatar.GetComponent<AvatarView>();
            r["avatarButton"] = avatarButton;
            r["headerStreakLabel"] = streak;
        }

        private static void BuildContent(Transform parent, Prefabs prefabs, System.Collections.Generic.Dictionary<string, object> r)
        {
            var (scroll, content) = P.ScrollView(parent, "ProgressScrollView", 0, NavHeight, 0, HeaderHeight);
            var group = scroll.AddComponent<CanvasGroup>();
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(50, 50, 10, 240);
            layout.spacing = 26;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            r["contentRoot"] = scroll;
            r["contentGroup"] = group;

            var grid = P.Block(content, "OverviewCards", 424);
            var gridLayout = grid.AddComponent<GridLayoutGroup>();
            gridLayout.cellSize = new Vector2(478, 200);
            gridLayout.spacing = new Vector2(24, 24);
            gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            gridLayout.constraintCount = 2;
            gridLayout.childAlignment = TextAnchor.UpperCenter;
            r["totalXpCard"] = StatCard(grid.transform, prefabs, "TotalXpCard", "Total XP", P.star, RoadmapTheme.StarOn);
            r["streakCard"] = StatCard(grid.transform, prefabs, "StreakCard", "Day Streak", P.flame, RoadmapTheme.Flame);
            r["lessonsCard"] = StatCard(grid.transform, prefabs, "LessonsCard", "Lessons Completed", P.book, RoadmapTheme.CardIconCircle);
            r["unitsCard"] = StatCard(grid.transform, prefabs, "UnitsCard", "Units Completed", RoadmapSpriteFactory.Trophy, RoadmapTheme.StarOn);

            SectionTitle(content, "WeeklyActivityTitle", "XP Earned per Day");
            BuildChart(content, r);
            var tzNote = P.Text(P.Block(content, "TimeZoneNote", 40).transform, "Label", "", P.bodyFont, 24, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center);
            P.Stretch(tzNote.gameObject);
            r["timeZoneNote"] = tzNote;

            SectionTitle(content, "JourneyTitle", "Your Learning Journey");
            var journey = P.Block(content, "JourneyCard", 300);
            P.Card(journey, 1.4f);
            var ring = P.UI("ProgressRing", journey.transform);
            P.Place(ring, new Vector2(0, 0.5f), new Vector2(170, 0), new Vector2(220, 220));
            var ringSprite = RoadmapSpriteFactory.ProgressRing;
            P.AddImage(ring, ringSprite, P.Hex("#4A3A6E"));
            var ringFillGo = P.UI("Fill", ring.transform);
            P.Stretch(ringFillGo);
            var ringFill = P.AddImage(ringFillGo, ringSprite, RoadmapTheme.CompletedFace);
            ringFill.type = Image.Type.Filled;
            ringFill.fillMethod = Image.FillMethod.Radial360;
            ringFill.fillOrigin = (int)Image.Origin360.Top;
            ringFill.fillClockwise = true;
            ringFill.fillAmount = 0f;
            var percent = P.Text(ring.transform, "Percent", "–", P.headingFont, 54, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(percent.gameObject);
            var ringView = ring.AddComponent<CircularProgressView>();
            P.Set(ringView, ("fill", ringFill), ("percentLabel", percent));
            var journeyTitle = P.Text(journey.transform, "Headline", "Your journey starts here", P.headingFont, 42, Color.white, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(journeyTitle.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(320, 0), new Vector2(-40, -40));
            journeyTitle.enableAutoSizing = true;
            journeyTitle.fontSizeMin = 28;
            journeyTitle.fontSizeMax = 42;
            var journeyDetail = P.Text(journey.transform, "Detail", "", P.bodyFont, 32, RoadmapTheme.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(journeyDetail.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(320, 40), new Vector2(-40, -12));
            r["journeyRing"] = ringView;
            r["journeyTitle"] = journeyTitle;
            r["journeyDetail"] = journeyDetail;

            SectionTitle(content, "UnitsTitle", "Unit Progress");
            r["unitsList"] = List(content, "UnitsList", 18);
            r["unitsMessage"] = Message(content, "UnitsMessage", "No units are published yet.");

            var achievementsHeader = P.Block(content, "AchievementsTitle", 70);
            var achievementsTitle = P.Text(achievementsHeader.transform, "Label", "Achievements", P.headingFont, 46, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.Stretch(achievementsTitle.gameObject);
            var summary = P.Text(achievementsHeader.transform, "Summary", "", P.bodyFont, 30, RoadmapTheme.Accent, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            P.Stretch(summary.gameObject);
            r["badgesSummary"] = summary;
            r["badgesList"] = List(content, "BadgesList", 16);
            r["badgesMessage"] = Message(content, "BadgesMessage", "No achievements available yet.");

            SectionTitle(content, "ConsistencyTitle", "Learning Consistency");
            BuildHeatmap(content, r);

            SectionTitle(content, "PersonalBestsTitle", "Personal Bests");
            var bests = P.Block(content, "PersonalBestsCard", 230);
            P.Card(bests, 1.4f);
            r["longestStreakBest"] = Best(bests.transform, prefabs, "LongestStreak", 1f / 6f, P.flame, RoadmapTheme.Flame, "Longest Streak");
            r["bestScoreBest"] = Best(bests.transform, prefabs, "BestScore", 0.5f, P.star, RoadmapTheme.StarOn, "Best Lesson Score");
            r["badgesBest"] = Best(bests.transform, prefabs, "BadgesEarned", 5f / 6f, RoadmapSpriteFactory.Trophy, RoadmapTheme.StarOn, "Badges Earned");
        }

        private static void BuildChart(Transform content, System.Collections.Generic.Dictionary<string, object> r)
        {
            var card = P.Block(content, "WeeklyChartCard", 620);
            P.Card(card, 1.4f);

            var previous = P.IconButton(card.transform, "PreviousWeekButton", RoadmapSpriteFactory.ChevronLeft, RoadmapTheme.TextSecondary, 40);
            P.Place(previous.gameObject, new Vector2(0, 1), new Vector2(70, -64), new Vector2(90, 90));
            var next = P.IconButton(card.transform, "NextWeekButton", P.chevron, RoadmapTheme.TextSecondary, 40);
            P.Place(next.gameObject, new Vector2(1, 1), new Vector2(-70, -64), new Vector2(90, 90));
            var range = P.Text(card.transform, "Range", "Last 7 days", P.bodyFont, 32, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(range.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(130, -100), new Vector2(-130, -28));
            var total = P.Text(card.transform, "WeekTotal", "0 XP in these 7 days", P.headingFont, 36, RoadmapTheme.Accent, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(total.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -160), new Vector2(-40, -104));

            var bars = P.UI("Bars", card.transform);
            P.SetAnchors(bars, new Vector2(0, 0), new Vector2(1, 1), new Vector2(40, 110), new Vector2(-40, -180));
            var fills = new RectTransform[7];
            var images = new Image[7];
            var labels = new TMP_Text[7];
            var buttons = new Button[7];
            for (int i = 0; i < 7; i++)
            {
                var column = P.UI("Day" + (i + 1), bars.transform);
                P.SetAnchors(column, new Vector2(i / 7f, 0), new Vector2((i + 1) / 7f, 1), Vector2.zero, Vector2.zero);
                var hit = P.AddImage(column, null, new Color(0, 0, 0, 0));
                hit.raycastTarget = true;

                var area = P.UI("BarArea", column.transform);
                P.SetAnchors(area, new Vector2(0.5f, 0), new Vector2(0.5f, 1), new Vector2(-30, 52), new Vector2(30, 0));
                P.Stretch(P.AddSliced(P.UI("Track", area.transform), P.Hex("#4A3A6E"), 2.4f).gameObject);
                var fill = P.UI("Fill", area.transform);
                P.SetAnchors(fill, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, Vector2.zero);
                images[i] = P.AddSliced(fill, RoadmapTheme.CompletedFace, 2.4f);
                fills[i] = P.Rect(fill);

                labels[i] = P.Text(column.transform, "DayLabel", "Mon", P.bodyFont, 26, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center);
                P.SetAnchors(labels[i].gameObject, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 44));

                buttons[i] = column.AddComponent<Button>();
                buttons[i].targetGraphic = hit;
                buttons[i].transition = Selectable.Transition.None;
            }

            var selected = P.Text(card.transform, "Selected", "", P.bodyFont, 32, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(selected.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(40, 30), new Vector2(-40, 90));

            var chart = card.AddComponent<WeeklyActivityChart>();
            P.Set(chart, ("barFills", fills), ("barImages", images), ("dayLabels", labels), ("barButtons", buttons),
                ("rangeLabel", range), ("totalLabel", total), ("selectedLabel", selected),
                ("previousButton", previous), ("nextButton", next));
            r["weeklyChart"] = chart;
        }

        private static void BuildHeatmap(Transform content, System.Collections.Generic.Dictionary<string, object> r)
        {
            var card = P.Block(content, "ConsistencyCard", 690);
            P.Card(card, 1.4f);
            const float cell = 100f, gap = 18f;
            float width = 7 * cell + 6 * gap;

            var weekdays = new TMP_Text[7];
            for (int c = 0; c < 7; c++)
            {
                float x = -width / 2f + cell / 2f + c * (cell + gap);
                weekdays[c] = P.Text(card.transform, "Weekday" + (c + 1), "Mo", P.bodyFont, 26, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center);
                P.Place(weekdays[c].gameObject, new Vector2(0.5f, 1), new Vector2(x, -56), new Vector2(cell, 40));
            }

            var cells = new Image[28];
            var buttons = new Button[28];
            for (int i = 0; i < 28; i++)
            {
                int row = i / 7, col = i % 7;
                float x = -width / 2f + cell / 2f + col * (cell + gap);
                float y = -130 - row * (cell + gap);
                var go = P.UI("Day" + (i + 1), card.transform);
                P.Place(go, new Vector2(0.5f, 1), new Vector2(x, y), new Vector2(cell, cell));
                cells[i] = P.AddSliced(go, P.Hex("#4A3A6E"), 2.2f);
                cells[i].raycastTarget = true;
                buttons[i] = go.AddComponent<Button>();
                buttons[i].targetGraphic = cells[i];
                buttons[i].transition = Selectable.Transition.None;
            }

            var marker = P.UI("SelectedMarker", cells[27].transform);
            P.Place(marker, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(22, 22));
            P.AddImage(marker, P.circle, Color.white);
            marker.SetActive(false);

            var summary = P.Text(card.transform, "Summary", "", P.bodyFont, 28, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center);
            P.SetAnchors(summary.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(40, 90), new Vector2(-40, 150));
            var selected = P.Text(card.transform, "Selected", "", P.bodyFont, 32, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(selected.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(40, 30), new Vector2(-40, 86));

            var heatmap = card.AddComponent<ActivityHeatmap>();
            P.Set(heatmap, ("cells", cells), ("cellButtons", buttons), ("weekdayLabels", weekdays), ("todayMarker", marker),
                ("selectedLabel", selected), ("summaryLabel", summary));
            r["heatmap"] = heatmap;
        }

        private static StatCardView StatCard(Transform parent, Prefabs prefabs, string name, string caption, Sprite icon, Color iconColor)
        {
            var go = P.Instantiate(prefabs.StatCard, parent, name);
            var iconImage = go.transform.Find("IconCircle/Icon").GetComponent<Image>();
            iconImage.sprite = icon;
            iconImage.color = iconColor;
            go.transform.Find("Caption").GetComponent<TMP_Text>().text = caption;
            go.transform.Find("Value").GetComponent<TMP_Text>().text = "–";
            P.RecordOverrides(go);
            return go.GetComponent<StatCardView>();
        }

        private static StatItemView Best(Transform parent, Prefabs prefabs, string name, float x, Sprite icon, Color iconColor, string caption)
        {
            var go = P.Instantiate(prefabs.StatItem, parent, name);
            P.Place(go, new Vector2(x, 0.5f), Vector2.zero, new Vector2(300, 200));
            var iconImage = go.transform.Find("Icon").GetComponent<Image>();
            iconImage.sprite = icon;
            iconImage.color = iconColor;
            var view = go.GetComponent<StatItemView>();
            view.Set("–", caption);
            P.RecordOverrides(go);
            return view;
        }

        private static void SectionTitle(Transform content, string name, string text)
        {
            var block = P.Block(content, name, 70);
            var label = P.Text(block.transform, "Label", text, P.headingFont, 46, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.Stretch(label.gameObject);
        }

        private static RectTransform List(Transform content, string name, float spacing)
        {
            var list = P.UI(name, content);
            var layout = list.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return P.Rect(list);
        }

        private static TMP_Text Message(Transform content, string name, string text)
        {
            var block = P.Block(content, name, 90);
            P.Card(block, 1.4f);
            var label = P.Text(block.transform, "Label", text, P.bodyFont, 30, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center);
            P.Stretch(label.gameObject, 30, 0, 30, 0);
            block.SetActive(false);
            return label;
        }

        private static void BuildStates(Transform parent, System.Collections.Generic.Dictionary<string, object> r)
        {
            var states = P.UI("States", parent);
            P.Stretch(states, 0, NavHeight, 0, HeaderHeight);

            var loading = P.UI("LoadingState", states.transform);
            P.Stretch(loading);
            var spinner = P.Shape(loading.transform, "Spinner", P.spinnerArc, RoadmapTheme.CardIconCircle, new Vector2(0.5f, 0.5f), new Vector2(0, 60), new Vector2(120, 120));
            spinner.gameObject.AddComponent<Spinner>();
            var loadingText = P.Text(loading.transform, "Label", "Loading your progress…", P.bodyFont, 36, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center);
            P.Place(loadingText.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0, -60), new Vector2(800, 60));

            var error = P.UI("ErrorState", states.transform);
            P.Stretch(error);
            var errorText = P.Text(error.transform, "Message", "Couldn't load your progress.", P.bodyFont, 36, Color.white, TextAlignmentOptions.Center);
            P.Place(errorText.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0, 80), new Vector2(860, 160));
            var retry = P.CreatePressableButton(error.transform, "RetryButton", "Try Again", RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            P.Place(retry.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0, -80), new Vector2(460, 150));
            error.SetActive(false);

            var signedOut = P.UI("SignedOutState", states.transform);
            P.Stretch(signedOut);
            P.Shape(signedOut.transform, "Icon", P.avatarIcon, RoadmapTheme.CardIconCircle, new Vector2(0.5f, 0.5f), new Vector2(0, 120), new Vector2(160, 160));
            var signedOutText = P.Text(signedOut.transform, "Message", "Log in to see your progress.", P.bodyFont, 36, Color.white, TextAlignmentOptions.Center);
            P.Place(signedOutText.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0, -40), new Vector2(860, 140));
            signedOut.SetActive(false);

            r["loadingState"] = loading;
            r["errorState"] = error;
            r["errorLabel"] = errorText;
            r["retryButton"] = retry;
            r["signedOutState"] = signedOut;
            r["signedOutLabel"] = signedOutText;
        }

        private static void BuildBottomNavigation(Transform parent, Prefabs prefabs)
        {
            var nav = P.UI("BottomNavigation", parent);
            var rt = P.Rect(nav);
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.sizeDelta = new Vector2(0, NavHeight);
            var bg = P.UI("Background", nav.transform);
            P.Stretch(bg, 0, -60, 0, 0);
            P.AddSliced(bg, RoadmapTheme.BarBackground, 1f).raycastTarget = true;

            var buttons = P.UI("Buttons", nav.transform);
            P.Stretch(buttons);
            var layout = buttons.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 14, 16);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;

            var items = new (string label, Sprite icon)[]
            {
                ("Learn", RoadmapSpriteFactory.Home), ("Games", RoadmapSpriteFactory.Gamepad), ("Community", RoadmapSpriteFactory.Chat),
                ("Progress", RoadmapSpriteFactory.BarChart), ("Profile", P.avatarIcon),
            };
            var views = new NavButtonView[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                var button = P.Instantiate(prefabs.NavButton, buttons.transform, items[i].label + "Button");
                views[i] = button.GetComponent<NavButtonView>();
                P.Set(views[i], ("label", items[i].label), ("icon", items[i].icon), ("selected", i == 3));
                views[i].Apply();
                P.RecordOverrides(button);
            }
            var view = nav.AddComponent<BottomNavigationView>();
            P.Set(view, ("buttons", views), ("selectedIndex", 3));
        }

        private static void BuildToast(Transform parent, System.Collections.Generic.Dictionary<string, object> r)
        {
            var toast = P.UI("Toast", parent);
            P.Place(toast, new Vector2(0.5f, 0), new Vector2(0, NavHeight + 80), new Vector2(900, 100));
            var bg = P.AddSliced(toast, P.Hex("#4A3480"), 1.4f);
            var group = toast.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            var label = P.Text(toast.transform, "Label", "", P.bodyFont, 32, Color.white, TextAlignmentOptions.Center);
            P.Stretch(label.gameObject, 30, 0, 30, 0);
            var view = toast.AddComponent<ToastView>();
            P.Set(view, ("group", group), ("background", bg), ("label", label));
            r["toast"] = view;
        }
    }
}
