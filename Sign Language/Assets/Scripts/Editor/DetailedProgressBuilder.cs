using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SawtakBeidak.Learning.Character;
using SawtakBeidak.Learning.Quiz;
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
using C = SawtakBeidak.EditorTools.CommunityBuilder;
using P = SawtakBeidak.EditorTools.ProfileBuilder;

namespace SawtakBeidak.EditorTools
{
    public static class DetailedProgressBuilder
    {
        private const string Title = "Detailed Progress";
        internal const string ScenePath = "Assets/Scenes/DetailedProgress.unity";
        private const string PrefabFolder = "Assets/Prefabs/ProgressDetails";
        private const string RowPrefabPath = PrefabFolder + "/DetailRow.prefab";
        private const string StatCardPath = "Assets/Prefabs/Progress/StatCard.prefab";
        private const string StarPath = "Assets/UI/Sprites/Roadmap/IconStar.png";
        private const float HeaderHeight = 230f;
        private const float Side = 44f;

        [MenuItem("Idak Sawtak/Progress/Apply Detailed Progress + Quiz Stars (keeps your edits)", priority = 203)]
        public static void ApplyMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var notes = new List<string>();
            try
            {
                P.LoadAssets();
                if (File.Exists(ScenePath)) notes.Add("DetailedProgress.unity already exists: kept as it is (your edits are safe).");
                else
                {
                    Build();
                    notes.Add("Created DetailedProgress.unity (Edit Mode editable) and the DetailRow prefab.");
                }
                RegisterScene();
                notes.Add("DetailedProgress is in Build Settings.");
                notes.Add(PatchQuizStars());
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog(Title, "Failed: " + e.Message, "OK");
                return;
            }
            EditorUtility.DisplayDialog(Title, string.Join("\n\n", notes) +
                "\n\nOpen it from Profile > My Progress (Units Completed card) or by tapping a unit on the Progress tab.", "OK");
        }

        [MenuItem("Idak Sawtak/Progress/Rebuild Detailed Progress Scene (Overwrite)", priority = 204)]
        public static void RebuildMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK"); return; }
            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog(Title,
                    "This REPLACES DetailedProgress.unity and the DetailRow prefab, including any edits you made to them.", "Rebuild", "Cancel"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            P.LoadAssets();
            Build(overwritePrefab: true);
            RegisterScene();
            EditorUtility.DisplayDialog(Title, "DetailedProgress.unity was rebuilt.", "OK");
        }

        [MenuItem("Idak Sawtak/Quiz/Add Result Stars (keeps your edits)", priority = 97)]
        public static void QuizStarsMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog("Quiz stars", "Exit Play mode first.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorUtility.DisplayDialog("Quiz stars", PatchQuizStars(), "OK");
        }

        internal static string PatchQuizStars()
        {
            const string quizPath = LessonSceneBuilder.QuizScenePath;
            if (!File.Exists(quizPath)) return "Quiz.unity wasn't found, so the result stars weren't added.";
            var scene = EditorSceneManager.OpenScene(quizPath, OpenSceneMode.Single);
            var screen = Object.FindFirstObjectByType<QuizScreen>(FindObjectsInactive.Include);
            if (screen == null) return "Quiz.unity has no QuizScreen, so the result stars weren't added.";
            var so = new SerializedObject(screen);
            var starsProp = so.FindProperty("resultsStars");
            if (starsProp.objectReferenceValue != null) return "Quiz result stars were already set up (nothing changed).";
            var panel = so.FindProperty("resultsPanel").objectReferenceValue as GameObject;
            var box = panel != null ? panel.transform.Find("Box") as RectTransform : null;
            if (box == null) return "The quiz ResultsPanel/Box wasn't found, so the result stars weren't added.";

            var existing = box.GetComponentInChildren<StarRatingView>(true);
            var stars = existing != null ? existing : QuizScreen.AddResultStars(box, AssetDatabase.LoadAssetAtPath<Sprite>(StarPath));
            var details = so.FindProperty("resultsDetails").objectReferenceValue as TMP_Text;
            bool moved = false;
            if (details != null)
            {
                var rect = details.rectTransform;
                if (Mathf.Approximately(rect.anchorMin.y, 0.36f) && Mathf.Approximately(rect.anchorMax.y, 0.66f) &&
                    rect.offsetMin == Vector2.zero && rect.offsetMax == Vector2.zero)
                {
                    rect.anchorMax = new Vector2(rect.anchorMax.x, 0.585f);
                    moved = true;
                }
            }
            starsProp.objectReferenceValue = stars;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "Added three star icons to the quiz results (Canvas > QuizLayout > ResultsPanel > Box > Stars)." +
                   (moved ? " The details text was moved down slightly to make room." : " Your results layout was customised, so check the Stars position in the scene.");
        }

        private static void RegisterScene()
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(s => s.path == ScenePath)) return;
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
        }

        private static void Build(bool overwritePrefab = false)
        {
            RoadmapSpriteFactory.EnsureFolder(PrefabFolder);
            var statCard = AssetDatabase.LoadAssetAtPath<GameObject>(StatCardPath);
            if (statCard == null) throw new InvalidOperationException("Assets/Prefabs/Progress/StatCard.prefab is missing. Build the Progress scene once first.");
            var rowPrefab = P.EnsurePrefab(RowPrefabPath, overwritePrefab, BuildRowPrefab);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cameraGo = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" };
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
            C.Role(P.AddImage(background, null, RoadmapTheme.Background), ThemeRole.Background);
            var safeArea = P.UI("SafeArea", canvasGo.transform);
            P.Stretch(safeArea);
            safeArea.AddComponent<SafeAreaFitter>();

            var r = new Dictionary<string, object>();
            BuildHeader(safeArea.transform, r);
            BuildOverview(safeArea.transform, statCard, rowPrefab, r);
            BuildUnitPage(safeArea.transform, rowPrefab, r);
            BuildQuizPage(safeArea.transform, statCard, r);
            BuildMistakesPage(safeArea.transform, r);
            BuildStates(safeArea.transform, r);

            var character = LessonSceneBuilder.EnsureReviewCharacterStage(scene, out var view, out var orbit);
            r["reviewPanel"] = BuildReviewPanel(safeArea.transform, character, orbit, view);
            BuildToast(safeArea.transform, r);

            r["rowPrefab"] = rowPrefab.GetComponent<DetailRowView>();
            r["unitIcon"] = P.book;
            r["unitDoneIcon"] = RoadmapSpriteFactory.Trophy;
            r["lessonIcon"] = RoadmapSpriteFactory.Hand;
            r["quizIcon"] = P.star;
            r["attemptIcon"] = RoadmapSpriteFactory.Clock;
            r["mistakeIcon"] = RoadmapSpriteFactory.Target;
            r["answerIcon"] = RoadmapSpriteFactory.Question;

            var controller = canvasGo.AddComponent<DetailedProgressController>();
            P.Set(controller, r.Select(pair => (pair.Key, pair.Value)).ToArray());
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        private static GameObject BuildRowPrefab()
        {
            var root = P.UI("DetailRow", null);
            P.Rect(root).sizeDelta = new Vector2(992, 220);
            var le = root.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = 220;
            var border = P.Card(root, 1.4f);
            border.raycastTarget = true;

            var circle = P.Shape(root.transform, "IconCircle", P.circle, RoadmapTheme.CompletedFace, new Vector2(0, 0.5f), new Vector2(84, 0), new Vector2(100, 100));
            var icon = P.Shape(circle.transform, "Icon", P.book, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(54, 54));
            C.Role(icon, ThemeRole.OnAccent);

            var title = C.Label(root.transform, "Title", "Title", P.headingFont, 36, ThemeRole.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(156, -78), new Vector2(-236, -22));
            C.OneLine(title);
            var subtitle = C.Label(root.transform, "Subtitle", "Subtitle", P.bodyFont, 26, ThemeRole.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(subtitle.gameObject, new Vector2(0, 0), new Vector2(1, 1), new Vector2(156, 50), new Vector2(-236, -84));
            subtitle.enableAutoSizing = true;
            subtitle.fontSizeMin = 18;
            subtitle.fontSizeMax = 26;

            var value = C.Label(root.transform, "Value", "100%", P.headingFont, 40, ThemeRole.TextPrimary, TextAlignmentOptions.TopRight, FontStyles.Bold);
            P.SetAnchors(value.gameObject, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-226, -82), new Vector2(-60, -24));
            value.enableAutoSizing = true;
            value.fontSizeMin = 24;
            value.fontSizeMax = 40;
            value.textWrappingMode = TextWrappingModes.NoWrap;

            var pill = P.UI("StatusPill", root.transform);
            P.TopRight(pill, new Vector2(-60, -94), new Vector2(170, 46));
            var pillImage = P.AddSliced(pill, RoadmapTheme.CompletedFace, 1.8f);
            var pillLabel = P.Text(pill.transform, "Label", "Passed", P.bodyFont, 22, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(pillLabel.gameObject, 8, 0, 8, 0);
            pillLabel.enableAutoSizing = true;
            pillLabel.fontSizeMin = 14;
            pillLabel.fontSizeMax = 22;

            var starsRow = P.UI("Stars", root.transform);
            P.SetAnchors(starsRow, new Vector2(0, 0), new Vector2(0, 0), new Vector2(156, 12), new Vector2(316, 48));
            var starsLayout = starsRow.AddComponent<HorizontalLayoutGroup>();
            starsLayout.spacing = 8;
            starsLayout.childAlignment = TextAnchor.MiddleLeft;
            starsLayout.childControlWidth = starsLayout.childControlHeight = false;
            starsLayout.childForceExpandWidth = starsLayout.childForceExpandHeight = false;
            var starImages = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                starImages[i] = P.Shape(starsRow.transform, "Star" + (i + 1), P.star, RoadmapTheme.StarOn, new Vector2(0, 0.5f), Vector2.zero, new Vector2(34, 34));
                starImages[i].preserveAspect = true;
            }
            var stars = starsRow.AddComponent<StarRatingView>();
            P.Set(stars, ("stars", starImages), ("animate", false));

            var track = P.UI("ProgressBar", root.transform);
            P.SetAnchors(track, new Vector2(0, 0), new Vector2(1, 0), new Vector2(156, 22), new Vector2(-60, 36));
            C.Role(P.AddSliced(track, P.Hex("#4A3A6E"), 4f), ThemeRole.Track);
            var fill = P.UI("Fill", track.transform);
            P.Stretch(fill);
            C.Role(P.AddSliced(fill, RoadmapTheme.CardIconCircle, 4f), ThemeRole.Completed);
            var bar = track.AddComponent<ProgressBarView>();
            P.Set(bar, ("fill", P.Rect(fill)));

            var chevron = P.Shape(root.transform, "Chevron", P.chevron, RoadmapTheme.TextSecondary, new Vector2(1, 0.5f), new Vector2(-30, 0), new Vector2(30, 30));
            C.Role(chevron, ThemeRole.TextSecondary);

            var button = root.AddComponent<Button>();
            button.targetGraphic = border;
            button.colors = P.TintColors();

            var rowView = root.AddComponent<DetailRowView>();
            P.Set(rowView, ("button", button), ("iconCircle", circle), ("icon", icon), ("titleLabel", title), ("subtitleLabel", subtitle),
                ("valueLabel", value), ("pill", pillImage), ("pillLabel", pillLabel), ("stars", stars), ("bar", bar), ("chevron", chevron.gameObject));
            return root;
        }

        private static void BuildHeader(Transform parent, Dictionary<string, object> r)
        {
            var header = P.UI("Header", parent);
            P.SetAnchors(header, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -HeaderHeight), Vector2.zero);
            C.Role(P.AddImage(header, null, RoadmapTheme.Background), ThemeRole.Background).raycastTarget = true;
            var back = C.CircleButton(header.transform, "BackButton", RoadmapSpriteFactory.ChevronLeft, new Vector2(0, 0.5f), new Vector2(Side + 48, 0), 96, 46);
            back.gameObject.AddComponent<AccessibleLabel>().Text = "Back";
            var title = C.Label(header.transform, "Title", "Detailed Progress", P.headingFont, 50, ThemeRole.TextPrimary, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(176, 0), new Vector2(-Side, -30));
            C.OneLine(title);
            title.enableAutoSizing = true;
            title.fontSizeMin = 34;
            title.fontSizeMax = 50;
            var subtitle = C.Label(header.transform, "Subtitle", "Everything you've learned so far", P.bodyFont, 30, ThemeRole.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(subtitle.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(178, 30), new Vector2(-Side, -6));
            C.OneLine(subtitle);
            r["backButton"] = back;
            r["titleLabel"] = title;
            r["subtitleLabel"] = subtitle;
        }

        private static RectTransform Page(Transform parent, string name, out ScrollRect scroll)
        {
            var (scrollGo, content) = P.ScrollView(parent, name, 0, 0, 0, HeaderHeight);
            scroll = scrollGo.GetComponent<ScrollRect>();
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset((int)Side, (int)Side, 10, 160);
            layout.spacing = 22;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return content;
        }

        private static RectTransform List(Transform content, string name)
        {
            var list = P.UI(name, content);
            var layout = list.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 18;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return P.Rect(list);
        }

        private static TMP_Text Section(Transform content, string name, string text)
        {
            var block = P.Block(content, name, 76);
            var label = C.Label(block.transform, "Label", text, P.headingFont, 38, ThemeRole.TextPrimary, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.Stretch(label.gameObject, 4, 6, 4, 0);
            C.OneLine(label);
            return label;
        }

        private static TMP_Text Note(Transform content, string name, string text, float height)
        {
            var block = P.Block(content, name, height);
            var label = C.Label(block.transform, "Label", text, P.bodyFont, 28, ThemeRole.TextSecondary, TextAlignmentOptions.TopLeft);
            P.Stretch(label.gameObject, 4, 0, 4, 0);
            label.enableAutoSizing = true;
            label.fontSizeMin = 20;
            label.fontSizeMax = 28;
            return label;
        }

        private static StatCardView[] Grid(Transform content, string name, GameObject statCard, params (string name, string caption)[] cards)
        {
            int rows = (cards.Length + 1) / 2;
            var grid = P.Block(content, name, rows * 200 + (rows - 1) * 22);
            var layout = grid.AddComponent<GridLayoutGroup>();
            layout.cellSize = new Vector2(485, 200);
            layout.spacing = new Vector2(22, 22);
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = 2;
            layout.childAlignment = TextAnchor.UpperCenter;
            var views = new StatCardView[cards.Length];
            for (int i = 0; i < cards.Length; i++)
            {
                var card = P.Instantiate(statCard, grid.transform, cards[i].name);
                views[i] = card.GetComponent<StatCardView>();
                var caption = card.transform.Find("Caption")?.GetComponent<TMP_Text>();
                if (caption != null) caption.text = cards[i].caption;
                P.RecordOverrides(card);
            }
            return views;
        }

        private static void BuildOverview(Transform parent, GameObject statCard, GameObject rowPrefab, Dictionary<string, object> r)
        {
            var content = Page(parent, "OverviewPage", out var scroll);
            r["overviewPage"] = scroll;
            var cards = Grid(content, "SummaryGrid", statCard, ("OverallCard", "Overall progress"), ("UnitsCard", "Units completed"),
                ("LessonsCard", "Lessons completed"), ("QuizzesCard", "Quizzes passed"), ("StarsCard", "Stars earned"), ("XpCard", "Total XP"));
            r["overallCard"] = cards[0];
            r["unitsCard"] = cards[1];
            r["lessonsCard"] = cards[2];
            r["quizzesCard"] = cards[3];
            r["starsCard"] = cards[4];
            r["xpCard"] = cards[5];

            var barBlock = P.Block(content, "OverallBar", 30);
            var track = P.UI("Track", barBlock.transform);
            P.Stretch(track, 0, 6, 0, 6);
            C.Role(P.AddSliced(track, P.Hex("#4A3A6E"), 4f), ThemeRole.Track);
            var fill = P.UI("Fill", track.transform);
            P.Stretch(fill);
            C.Role(P.AddSliced(fill, RoadmapTheme.CardIconCircle, 4f), ThemeRole.Completed);
            var bar = track.AddComponent<ProgressBarView>();
            P.Set(bar, ("fill", P.Rect(fill)));
            r["overallBar"] = bar;

            var entry = P.Instantiate(rowPrefab, content, "MistakesToReview");
            P.RecordOverrides(entry);
            r["mistakesEntry"] = entry.GetComponent<DetailRowView>();
            Section(content, "UnitsTitle", "Units");
            r["unitsList"] = List(content, "UnitsList");
            Section(content, "QuizzesTitle", "Quizzes");
            r["quizzesList"] = List(content, "QuizzesList");
        }

        private static void BuildUnitPage(Transform parent, GameObject rowPrefab, Dictionary<string, object> r)
        {
            var content = Page(parent, "UnitPage", out var scroll);
            r["unitPage"] = scroll;
            var summary = P.Instantiate(rowPrefab, content, "UnitSummary");
            P.RecordOverrides(summary);
            r["unitSummary"] = summary.GetComponent<DetailRowView>();
            Section(content, "LessonsTitle", "Lessons and quizzes");
            r["lessonsList"] = List(content, "LessonsList");
            scroll.gameObject.SetActive(false);
        }

        private static void BuildQuizPage(Transform parent, GameObject statCard, Dictionary<string, object> r)
        {
            var content = Page(parent, "QuizPage", out var scroll);
            r["quizPage"] = scroll;
            var cards = Grid(content, "QuizGrid", statCard, ("LatestCard", "Latest score"), ("BestCard", "Best score"), ("AttemptsCard", "Attempts"),
                ("BestStarsCard", "Best stars"), ("PassedCard", "Passed"), ("MistakesCard", "Mistakes remaining"));
            r["latestCard"] = cards[0];
            r["bestCard"] = cards[1];
            r["attemptsCard"] = cards[2];
            r["bestStarsCard"] = cards[3];
            r["passedCard"] = cards[4];
            r["quizMistakesCard"] = cards[5];
            r["quizNote"] = Note(content, "QuizNote", "Pass mark: 70% · 3 hearts per attempt", 110);
            Section(content, "AttemptsTitle", "Attempt history");
            r["attemptsList"] = List(content, "AttemptsList");
            r["answersTitle"] = Section(content, "AnswersTitle", "Answers");
            r["answersMessage"] = Note(content, "AnswersMessage", "Loading answers…", 70);
            r["answersList"] = List(content, "AnswersList");
            scroll.gameObject.SetActive(false);
        }

        private static void BuildMistakesPage(Transform parent, Dictionary<string, object> r)
        {
            var content = Page(parent, "MistakesPage", out var scroll);
            r["mistakesPage"] = scroll;
            Note(content, "MistakesIntro", "Wrong answers from your quizzes appear here. Answer the same question correctly in a later quiz and it disappears from this list.", 120);
            var toggleBlock = P.Block(content, "ShowFixedRow", 96);
            var (toggle, toggleLabel) = C.SmallButton(toggleBlock.transform, "ShowFixedButton", "Show fixed mistakes", false);
            P.SetAnchors(toggle.gameObject, new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, 8), new Vector2(420, -8));
            r["showFixedButton"] = toggle;
            r["showFixedLabel"] = toggleLabel;
            r["mistakesMessage"] = Note(content, "MistakesMessage", "Loading your mistakes…", 80);
            r["mistakesList"] = List(content, "MistakesList");
            scroll.gameObject.SetActive(false);
        }

        private static void BuildStates(Transform parent, Dictionary<string, object> r)
        {
            var loading = P.UI("LoadingState", parent);
            P.Stretch(loading, 0, 0, 0, HeaderHeight);
            C.Spinner(loading.transform, "Spinner", new Vector2(0.5f, 0.5f), new Vector2(0, 60), 110);
            var loadingLabel = C.Label(loading.transform, "Label", "Loading your progress…", P.bodyFont, 34, ThemeRole.TextSecondary, TextAlignmentOptions.Center);
            P.Place(loadingLabel.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0, -60), new Vector2(860, 60));

            var (error, errorLabel, retry) = C.EmptyState(parent, "ErrorState", RoadmapSpriteFactory.Info, "Couldn't load your progress.", "Try again");
            error.SetActive(false);
            r["loadingState"] = loading;
            r["errorState"] = error;
            r["errorLabel"] = errorLabel;
            r["retryButton"] = retry;
        }

        private static MistakeReviewPanel BuildReviewPanel(Transform parent, SignCharacterController character, CharacterOrbitCamera orbit, RenderTexture view)
        {
            var panel = P.UI("MistakeReviewPanel", parent);
            P.Stretch(panel);
            C.Role(P.AddImage(panel, null, RoadmapTheme.Background), ThemeRole.Background).raycastTarget = true;

            var header = P.UI("Header", panel.transform);
            P.SetAnchors(header, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -HeaderHeight), Vector2.zero);
            var close = C.CircleButton(header.transform, "BackButton", RoadmapSpriteFactory.ChevronLeft, new Vector2(0, 0.5f), new Vector2(Side + 48, 0), 96, 46);
            close.gameObject.AddComponent<AccessibleLabel>().Text = "Back to mistakes";
            var heading = C.Label(header.transform, "Title", "Review with Sima", P.headingFont, 46, ThemeRole.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.SetAnchors(heading.gameObject, new Vector2(0, 0), new Vector2(1, 1), new Vector2(176, 0), new Vector2(-Side, 0));
            C.OneLine(heading);

            var body = P.UI("Body", panel.transform);
            P.Stretch(body, 0, 0, 0, HeaderHeight);

            var card = P.UI("CharacterCard", body.transform);
            P.SetAnchors(card, new Vector2(0, 0.46f), new Vector2(1, 1), new Vector2(Side, 0), new Vector2(-Side, 0));
            P.Card(card, 1.4f);
            var image = P.UI("Sima", card.transform);
            P.Stretch(image, 10, 56, 10, 10);
            var raw = image.AddComponent<RawImage>();
            raw.texture = view;
            raw.raycastTarget = true;
            var fitter = image.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = 1f;
            image.AddComponent<CharacterViewInput>().SetOrbit(orbit);
            var hint = C.Label(card.transform, "Hint", "Drag to turn · pinch or scroll to zoom", P.bodyFont, 24, ThemeRole.TextSecondary, TextAlignmentOptions.Center);
            P.SetAnchors(hint.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(20, 8), new Vector2(-20, 52));

            var sign = C.Label(body.transform, "SignName", "6", P.headingFont, 72, ThemeRole.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(sign.gameObject, new Vector2(0, 0.38f), new Vector2(1, 0.455f), new Vector2(Side, 0), new Vector2(-Side, 0));
            sign.enableAutoSizing = true;
            sign.fontSizeMin = 40;
            sign.fontSizeMax = 72;
            var context = C.Label(body.transform, "Context", "Numbers · Numbers Quiz (0–10)", P.bodyFont, 26, ThemeRole.Accent, TextAlignmentOptions.Center);
            P.SetAnchors(context.gameObject, new Vector2(0, 0.345f), new Vector2(1, 0.38f), new Vector2(Side, 0), new Vector2(-Side, 0));
            C.OneLine(context);
            var answer = C.Label(body.transform, "Answer", "You were asked to sign 6 and skipped it.", P.bodyFont, 32, ThemeRole.TextPrimary, TextAlignmentOptions.Top);
            P.SetAnchors(answer.gameObject, new Vector2(0, 0.25f), new Vector2(1, 0.34f), new Vector2(Side, 0), new Vector2(-Side, 0));
            answer.enableAutoSizing = true;
            answer.fontSizeMin = 22;
            answer.fontSizeMax = 32;

            var pairRow = P.UI("PairRow", body.transform);
            P.SetAnchors(pairRow, new Vector2(0, 0.19f), new Vector2(1, 0.245f), new Vector2(Side, 0), new Vector2(-Side, 0));
            var pairLayout = pairRow.AddComponent<HorizontalLayoutGroup>();
            pairLayout.spacing = 16;
            pairLayout.childAlignment = TextAnchor.MiddleCenter;
            pairLayout.childControlWidth = pairLayout.childControlHeight = true;
            pairLayout.childForceExpandWidth = pairLayout.childForceExpandHeight = true;
            var pairButtons = new Button[4];
            var pairLabels = new TMP_Text[4];
            var pairFaces = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                var pair = P.UI("Pair" + (i + 1), pairRow.transform);
                pairFaces[i] = P.AddSliced(pair, RoadmapTheme.PillBackground, 1.8f);
                pairFaces[i].raycastTarget = true;
                pairLabels[i] = C.Label(pair.transform, "Label", (i + 1).ToString(), P.headingFont, 34, ThemeRole.OnAccent, TextAlignmentOptions.Center, FontStyles.Bold);
                P.Stretch(pairLabels[i].gameObject, 6, 0, 6, 0);
                pairButtons[i] = pair.AddComponent<Button>();
                pairButtons[i].targetGraphic = pairFaces[i];
                pairButtons[i].colors = P.TintColors();
            }
            pairRow.SetActive(false);

            var note = C.Label(body.transform, "Note", "Answer this question correctly in your next try of the quiz to clear it.", P.bodyFont, 24, ThemeRole.TextSecondary, TextAlignmentOptions.Center);
            P.SetAnchors(note.gameObject, new Vector2(0, 0.12f), new Vector2(1, 0.185f), new Vector2(Side, 0), new Vector2(-Side, 0));
            note.enableAutoSizing = true;
            note.fontSizeMin = 18;
            note.fontSizeMax = 24;

            var buttons = P.UI("Buttons", body.transform);
            P.SetAnchors(buttons, new Vector2(0, 0.015f), new Vector2(1, 0.11f), new Vector2(Side, 0), new Vector2(-Side, 0));
            var buttonsLayout = buttons.AddComponent<HorizontalLayoutGroup>();
            buttonsLayout.spacing = 20;
            buttonsLayout.childControlWidth = buttonsLayout.childControlHeight = true;
            buttonsLayout.childForceExpandWidth = buttonsLayout.childForceExpandHeight = true;
            var replay = P.CreatePressableButton(buttons.transform, "ReplayButton", "Try Again", RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            var (fullscreen, fullscreenLabel) = C.SmallButton(buttons.transform, "FullscreenButton", "Full screen", false);
            var (reset, _) = C.SmallButton(buttons.transform, "ResetViewButton", "Reset view", false);

            var area = P.UI("FullscreenArea", body.transform);
            P.SetAnchors(area, new Vector2(0, 0.12f), new Vector2(1, 1), new Vector2(Side, 0), new Vector2(-Side, 0));
            area.SetActive(false);

            var review = panel.AddComponent<MistakeReviewPanel>();
            P.Set(review, ("character", character), ("orbit", orbit), ("characterImage", raw), ("characterCard", P.Rect(card)),
                ("characterHint", hint), ("signLabel", sign), ("contextLabel", context), ("answerLabel", answer), ("noteLabel", note),
                ("pairRow", pairRow), ("pairButtons", pairButtons), ("pairLabels", pairLabels), ("pairFaces", pairFaces),
                ("closeButton", close), ("replayButton", replay), ("resetViewButton", reset), ("fullscreenButton", fullscreen),
                ("fullscreenLabel", fullscreenLabel), ("hiddenInFullscreen", new Object[] { sign.gameObject, context.gameObject, answer.gameObject, pairRow, note.gameObject }),
                ("fullscreenArea", P.Rect(area)));
            panel.SetActive(false);
            return review;
        }

        private static void BuildToast(Transform parent, Dictionary<string, object> r)
        {
            var toast = P.UI("Toast", parent);
            P.Place(toast, new Vector2(0.5f, 0), new Vector2(0, 120), new Vector2(900, 100));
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
