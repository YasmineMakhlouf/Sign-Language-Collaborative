using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SawtakBeidak.Games;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.Roadmap;
using SawtakBeidak.Theming;
using SawtakBeidak.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using P = SawtakBeidak.EditorTools.ProfileBuilder;

namespace SawtakBeidak.EditorTools
{
    public static partial class GamesBuilder
    {
        private const string Title = "Idak Sawtak";
        private const string ScenePath = "Assets/Scenes/Games.unity";
        private const string PrefabFolder = "Assets/Prefabs/Games";
        private const string SignLibraryPath = "Assets/Resources/SignLibrary.asset";
        private const string WordLibraryPath = "Assets/Resources/ArabicWords.asset";
        private const string ArabicFontPath = "Assets/Fonts/Almarai-Regular SDF.asset";
        private const float HeaderHeight = 300f;
        private const float NavHeight = 190f;
        private const float TopBarHeight = 190f;
        private const float HudHeight = 100f;

        private static TMP_FontAsset arabicFont;
        private static readonly Color SecondaryShadow = P.Hex("#1A1222");
        private static readonly Color Track = P.Hex("#4A3A6E");

        private sealed class Prefabs
        {
            public GameObject Avatar, NavButton, GameCard, ChoiceButton, MatchTile, MemoryCard, Results, Unavailable, Feedback;
        }

        [MenuItem("Idak Sawtak/Games/Build Games Scene", priority = 220)]
        public static void BuildScene() => Run(false);

        [MenuItem("Idak Sawtak/Games/Rebuild Games Scene + Prefabs (Overwrite)", priority = 221)]
        public static void RebuildEverything()
        {
            if (EditorUtility.DisplayDialog(Title, "This regenerates Games.unity AND the prefabs in Assets/Prefabs/Games. " +
                    "Game content (SignLibrary / ArabicWords) is kept. Continue?", "Rebuild", "Cancel"))
                Run(true);
        }

        [MenuItem("Idak Sawtak/Games/Open Games Scene", priority = 222)]
        public static void OpenScene()
        {
            if (!File.Exists(ScenePath))
                EditorUtility.DisplayDialog(Title, "Games.unity doesn't exist yet. Use Build Games Scene first.", "OK");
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
                    "Games.unity already exists and will be regenerated (manual scene edits are lost). Prefabs and content are kept.",
                    "Regenerate", "Cancel"))
                return;

            string step = "creating the scene";
            try
            {
                EditorUtility.DisplayProgressBar(Title, "Preparing…", 0.1f);
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

                step = "loading assets";
                P.LoadAssets();
                arabicFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(ArabicFontPath);
                if (arabicFont == null) throw new InvalidOperationException("Arabic font not found: " + ArabicFontPath);

                step = "creating game content assets";
                EnsureContentAssets();

                step = "creating prefabs";
                EditorUtility.DisplayProgressBar(Title, "Creating prefabs…", 0.35f);
                var prefabs = EnsurePrefabs(overwritePrefabs);

                step = "building the Games screen";
                EditorUtility.DisplayProgressBar(Title, "Building the Games screen…", 0.7f);
                BuildSceneContents(prefabs);

                step = "saving Games.unity";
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

            EditorUtility.DisplayDialog(Title, "Games.unity is ready and in Build Settings.\n\n" +
                "The Games tab now opens it. Sign games stay unavailable until sign pictures are added to " +
                "Assets/Resources/SignLibrary.asset.", "OK");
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

        private static void EnsureContentAssets()
        {
            RoadmapSpriteFactory.EnsureFolder("Assets/Resources");
            if (AssetDatabase.LoadAssetAtPath<SignLibrary>(SignLibraryPath) == null)
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<SignLibrary>(), SignLibraryPath);

            if (AssetDatabase.LoadAssetAtPath<ArabicWordLibrary>(WordLibraryPath) == null)
            {
                var library = ScriptableObject.CreateInstance<ArabicWordLibrary>();
                library.words = new List<ArabicWordEntry>
                {
                    Word("قطة", "Cat", "avatar_purple_cat", new[] { 0 }, "بخش"),
                    Word("أرنب", "Rabbit", "avatar_lavender_bunny", new[] { 1, 2, 3 }, ""),
                    Word("ثعلب", "Fox", "avatar_baby_fox", new[] { 0, 1, 2, 3 }, "ت"),
                    Word("باندا", "Panda", "avatar_panda", new[] { 0, 2, 3 }, ""),
                    Word("تنين", "Dragon", "avatar_little_dragon", new[] { 0, 1, 3 }, "ب"),
                    Word("بومة", "Owl", "avatar_owl", new[] { 2 }, "صل"),
                };
                AssetDatabase.CreateAsset(library, WordLibraryPath);
            }
            AssetDatabase.SaveAssets();
        }

        private static ArabicWordEntry Word(string word, string english, string avatarFile, int[] hideable, string blocked)
        {
            var image = AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/Art/Avatars/{avatarFile}.png");
            if (image == null) Debug.LogWarning($"[GamesBuilder] Picture for {english} not found (Assets/Art/Avatars/{avatarFile}.png).");
            return new ArabicWordEntry
            {
                word = word, english = english, category = "Animals", image = image,
                hideableIndices = hideable, blockedChoices = blocked,
            };
        }

        private static Prefabs EnsurePrefabs(bool overwrite)
        {
            RoadmapSpriteFactory.EnsureFolder(PrefabFolder);
            var prefabs = new Prefabs
            {
                Avatar = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Profile/Avatar.prefab"),
                NavButton = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Roadmap/NavButton.prefab"),
            };
            if (prefabs.Avatar == null || prefabs.NavButton == null)
                throw new InvalidOperationException("Profile/Roadmap prefabs not found. Build the Roadmap and Profile scenes once first.");

            prefabs.GameCard = P.EnsurePrefab(PrefabFolder + "/GameCard.prefab", overwrite, BuildGameCard);
            prefabs.ChoiceButton = P.EnsurePrefab(PrefabFolder + "/ChoiceButton.prefab", overwrite, BuildChoiceButton);
            prefabs.MatchTile = P.EnsurePrefab(PrefabFolder + "/MatchTile.prefab", overwrite, BuildMatchTile);
            prefabs.MemoryCard = P.EnsurePrefab(PrefabFolder + "/MemoryCard.prefab", overwrite, BuildMemoryCard);
            prefabs.Feedback = P.EnsurePrefab(PrefabFolder + "/FeedbackBanner.prefab", overwrite, BuildFeedback);
            prefabs.Results = P.EnsurePrefab(PrefabFolder + "/ResultsPanel.prefab", overwrite, BuildResults);
            prefabs.Unavailable = P.EnsurePrefab(PrefabFolder + "/UnavailablePanel.prefab", overwrite, BuildUnavailable);
            return prefabs;
        }

        private static GameObject BuildGameCard()
        {
            var root = P.UI("GameCard", null);
            P.Rect(root).sizeDelta = new Vector2(478, 420);
            var border = P.Card(root, 1.4f);
            border.raycastTarget = true;
            var cardButton = root.AddComponent<Button>();
            cardButton.targetGraphic = border;
            cardButton.colors = P.TintColors();

            var art = P.UI("Art", root.transform);
            P.Stretch(art);
            var artGroup = art.AddComponent<CanvasGroup>();
            artGroup.blocksRaycasts = false;
            var circle = P.Shape(art.transform, "IconCircle", P.circle, RoadmapTheme.CompletedFace, new Vector2(0, 1), new Vector2(96, -92), new Vector2(124, 124));
            var icon = P.Shape(circle.transform, "Icon", RoadmapSpriteFactory.Hand, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(70, 70));
            ThemedGraphic.Exclude(circle.gameObject);
            ThemedGraphic.Exclude(icon.gameObject);

            var title = P.Text(art.transform, "Title", "Game", P.headingFont, 36, Color.white, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(30, -264), new Vector2(-24, -170));
            title.enableAutoSizing = true;
            title.fontSizeMin = 26;
            title.fontSizeMax = 36;
            var description = P.Text(art.transform, "Description", "", P.bodyFont, 25, RoadmapTheme.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(description.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(30, -320), new Vector2(-24, -266));
            description.enableAutoSizing = true;
            description.fontSizeMin = 18;
            description.fontSizeMax = 25;

            var pill = P.UI("StatusPill", root.transform);
            P.TopRight(pill, new Vector2(-24, -30), new Vector2(200, 52));
            var pillImage = P.AddSliced(pill, RoadmapTheme.LockedShadow, 1.8f);
            ThemedGraphic.Exclude(pill);
            var status = P.Text(pill.transform, "Label", "Ready", P.bodyFont, 22, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(status.gameObject, 8, 0, 8, 0);
            status.enableAutoSizing = true;
            status.fontSizeMin = 16;
            status.fontSizeMax = 22;
            ThemedGraphic.Exclude(status.gameObject);

            var lockBadge = P.Shape(root.transform, "LockBadge", P.circle, RoadmapTheme.LockedFace, new Vector2(0, 1), new Vector2(144, -138), new Vector2(50, 50));
            P.Shape(lockBadge.transform, "Icon", P.lockIcon, RoadmapTheme.LockedIcon, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(30, 30));

            var play = P.CreatePressableButton(root.transform, "PlayButton", "Play", RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            P.SetAnchors(play.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(30, 26), new Vector2(-30, 114));
            var playLabel = play.transform.Find("Face/Label").GetComponent<TMP_Text>();
            playLabel.fontSize = 36;

            var view = root.AddComponent<GameCardView>();
            P.Set(view, ("playButton", play), ("cardButton", cardButton), ("playLabel", playLabel), ("statusLabel", status),
                ("statusPill", pillImage), ("lockBadge", lockBadge.gameObject), ("artGroup", artGroup));
            return root;
        }

        private static GameObject BuildChoiceButton()
        {
            var root = P.UI("ChoiceButton", null);
            P.Rect(root).sizeDelta = new Vector2(470, 150);
            var background = P.AddSliced(root, RoadmapTheme.CardFill, 1.4f);
            background.raycastTarget = true;
            var label = P.Text(root.transform, "Label", "", arabicFont, 52, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(label.gameObject, 20, 8, 20, 8);
            label.enableAutoSizing = true;
            label.fontSizeMin = 24;
            label.fontSizeMax = 56;
            ThemedGraphic.Exclude(root);
            ThemedGraphic.Exclude(label.gameObject);

            var button = root.AddComponent<Button>();
            button.targetGraphic = background;
            button.colors = P.TintColors();
            var view = root.AddComponent<ChoiceButtonView>();
            P.Set(view, ("background", background), ("label", label));
            return root;
        }

        private static GameObject BuildMatchTile()
        {
            var root = P.UI("MatchTile", null);
            P.Rect(root).sizeDelta = new Vector2(440, 230);
            var background = P.AddSliced(root, RoadmapTheme.CardFill, 1.4f);
            background.raycastTarget = true;
            var picture = P.UI("Picture", root.transform);
            P.Stretch(picture, 18, 18, 18, 18);
            var pictureImage = P.AddImage(picture, null, Color.white);
            pictureImage.preserveAspect = true;
            var label = P.Text(root.transform, "Label", "", arabicFont, 48, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(label.gameObject, 20, 10, 20, 10);
            label.enableAutoSizing = true;
            label.fontSizeMin = 22;
            label.fontSizeMax = 48;
            ThemedGraphic.Exclude(root);
            ThemedGraphic.Exclude(picture);
            ThemedGraphic.Exclude(label.gameObject);

            var button = root.AddComponent<Button>();
            button.targetGraphic = background;
            button.colors = P.TintColors();
            var view = root.AddComponent<MatchTileView>();
            P.Set(view, ("background", background), ("picture", pictureImage), ("label", label));
            return root;
        }

        private static GameObject BuildMemoryCard()
        {
            var root = P.UI("MemoryCard", null);
            P.Rect(root).sizeDelta = new Vector2(440, 250);
            var hit = P.AddImage(root, null, new Color(0, 0, 0, 0));
            hit.raycastTarget = true;

            var back = P.UI("Back", root.transform);
            P.Stretch(back);
            var backImage = P.AddSliced(back, RoadmapTheme.CompletedFace, 1.4f);
            P.Shape(back.transform, "Icon", RoadmapSpriteFactory.Question, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(110, 110));

            var front = P.UI("Front", root.transform);
            P.Stretch(front);
            var frontImage = P.AddSliced(front, RoadmapTheme.CardFill, 1.4f);
            ThemedGraphic.Exclude(front);
            var picture = P.UI("Picture", front.transform);
            P.Stretch(picture, 16, 16, 16, 16);
            var pictureImage = P.AddImage(picture, null, Color.white);
            pictureImage.preserveAspect = true;
            ThemedGraphic.Exclude(picture);
            var label = P.Text(front.transform, "Label", "", arabicFont, 46, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(label.gameObject, 18, 10, 18, 10);
            label.enableAutoSizing = true;
            label.fontSizeMin = 22;
            label.fontSizeMax = 46;
            ThemedGraphic.Exclude(label.gameObject);
            front.SetActive(false);

            var button = root.AddComponent<Button>();
            button.targetGraphic = backImage;
            button.colors = P.TintColors();
            var view = root.AddComponent<MemoryCardView>();
            P.Set(view, ("back", back), ("front", front), ("frontBackground", frontImage), ("picture", pictureImage), ("label", label));
            return root;
        }

        private static GameObject BuildFeedback()
        {
            var root = P.UI("FeedbackBanner", null);
            P.Rect(root).sizeDelta = new Vector2(860, 110);
            var background = P.AddSliced(root, P.Hex("#2E9B6A"), 1.4f);
            var group = root.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            var label = P.Text(root.transform, "Label", "", arabicFont, 40, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(label.gameObject, 24, 6, 24, 6);
            label.enableAutoSizing = true;
            label.fontSizeMin = 24;
            label.fontSizeMax = 40;
            ThemedGraphic.Exclude(root);
            ThemedGraphic.Exclude(label.gameObject);
            var view = root.AddComponent<FeedbackView>();
            P.Set(view, ("background", background), ("label", label), ("group", group));
            root.SetActive(false);
            return root;
        }

        private static GameObject BuildResults()
        {
            var root = P.UI("ResultsPanel", null);
            P.Stretch(root);
            var dim = P.AddImage(root, null, new Color(0.06f, 0.03f, 0.12f, 0.72f));
            dim.raycastTarget = true;

            var card = P.UI("Card", root.transform);
            P.Place(card, new Vector2(0.5f, 0.5f), new Vector2(0, 40), new Vector2(940, 1240));
            P.Card(card, 1.4f, RoadmapTheme.CardFill);

            var trophyCircle = P.Shape(card.transform, "TrophyCircle", P.circle, RoadmapTheme.PillBackground, new Vector2(0.5f, 1), new Vector2(0, -150), new Vector2(180, 180));
            P.Shape(trophyCircle.transform, "Icon", RoadmapSpriteFactory.Trophy, RoadmapTheme.StarOn, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(110, 110));
            var title = P.Text(card.transform, "Title", "Nice job!", P.headingFont, 60, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -350), new Vector2(-40, -260));
            var subtitle = P.Text(card.transform, "Subtitle", "", P.bodyFont, 34, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center);
            P.SetAnchors(subtitle.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -410), new Vector2(-40, -355));

            var score = Stat(card.transform, "ScoreStat", 0.27f, -520, P.star, RoadmapTheme.StarOn, "Score");
            var accuracy = Stat(card.transform, "AccuracyStat", 0.73f, -520, RoadmapSpriteFactory.Target, RoadmapTheme.CardIconCircle, "Accuracy");
            var correct = Stat(card.transform, "CorrectStat", 0.27f, -720, RoadmapSpriteFactory.Heart, P.Hex("#7EE2A8"), "Correct");
            var mistakes = Stat(card.transform, "MistakesStat", 0.73f, -720, RoadmapSpriteFactory.BrokenHeart, P.Hex("#FF7A8A"), "Mistakes");

            var note = P.Text(card.transform, "Note", MiniGameBase.PracticeNote, P.bodyFont, 26, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center);
            P.SetAnchors(note.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(50, 360), new Vector2(-50, 440));

            var replay = P.CreatePressableButton(card.transform, "ReplayButton", "Play Again", RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            P.SetAnchors(replay.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(70, 196), new Vector2(-70, 336));
            var back = P.CreatePressableButton(card.transform, "BackButton", "Back to Games", RoadmapTheme.CardFill, SecondaryShadow, Color.white, RoadmapTheme.CardBorder);
            P.SetAnchors(back.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(70, 40), new Vector2(-70, 172));

            var view = root.AddComponent<ResultsPanelView>();
            P.Set(view, ("titleLabel", title), ("subtitleLabel", subtitle), ("scoreLabel", score), ("accuracyLabel", accuracy),
                ("correctLabel", correct), ("mistakesLabel", mistakes), ("noteLabel", note), ("replayButton", replay), ("backButton", back));
            root.SetActive(false);
            return root;
        }

        private static TMP_Text Stat(Transform card, string name, float x, float y, Sprite icon, Color iconColor, string caption)
        {
            var cell = P.UI(name, card);
            P.Place(cell, new Vector2(x, 1), new Vector2(0, y), new Vector2(400, 180));
            P.Card(cell, 1.4f, RoadmapTheme.PillBackground);
            var iconImage = P.Shape(cell.transform, "Icon", icon, iconColor, new Vector2(0, 0.5f), new Vector2(66, 0), new Vector2(64, 64));
            ThemedGraphic.Exclude(iconImage.gameObject);
            var value = P.Text(cell.transform, "Value", "0", P.headingFont, 56, Color.white, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(value.gameObject, new Vector2(0, 0.45f), new Vector2(1, 1), new Vector2(124, 0), new Vector2(-16, -14));
            var label = P.Text(cell.transform, "Caption", caption, P.bodyFont, 28, RoadmapTheme.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(label.gameObject, new Vector2(0, 0), new Vector2(1, 0.45f), new Vector2(124, 14), new Vector2(-16, 0));
            return value;
        }

        private static GameObject BuildUnavailable()
        {
            var root = P.UI("UnavailablePanel", null);
            P.Stretch(root);
            var card = P.UI("Card", root.transform);
            P.SetAnchors(card, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(60, -420), new Vector2(-60, 420));
            P.Card(card, 1.4f);
            var circle = P.Shape(card.transform, "IconCircle", P.circle, RoadmapTheme.LockedShadow, new Vector2(0.5f, 1), new Vector2(0, -150), new Vector2(170, 170));
            P.Shape(circle.transform, "Icon", P.lockIcon, RoadmapTheme.LockedIcon, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(96, 96));
            var title = P.Text(card.transform, "Title", "Not available yet", P.headingFont, 52, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -340), new Vector2(-40, -258));
            var reason = P.Text(card.transform, "Reason", "", P.bodyFont, 32, RoadmapTheme.TextSecondary, TextAlignmentOptions.Top);
            P.SetAnchors(reason.gameObject, new Vector2(0, 0), new Vector2(1, 1), new Vector2(60, 220), new Vector2(-60, -370));
            reason.enableAutoSizing = true;
            reason.fontSizeMin = 22;
            reason.fontSizeMax = 32;
            var back = P.CreatePressableButton(card.transform, "BackButton", "Back to Games", RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            P.SetAnchors(back.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(80, 50), new Vector2(-80, 190));

            var view = root.AddComponent<UnavailablePanelView>();
            P.Set(view, ("reasonLabel", reason), ("backButton", back));
            root.SetActive(false);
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
            P.Shape(glows.transform, "GlowTop", P.glow, P.WithAlpha(RoadmapTheme.CompletedFace, 0.16f), new Vector2(0.8f, 0.85f), Vector2.zero, new Vector2(1100, 1100));
            P.Shape(glows.transform, "GlowBottom", P.glow, P.WithAlpha(RoadmapTheme.CurrentGlow, 0.10f), new Vector2(0.15f, 0.3f), Vector2.zero, new Vector2(1000, 1000));

            var safeArea = P.UI("SafeArea", canvasGo.transform);
            P.Stretch(safeArea);
            safeArea.AddComponent<SafeAreaFitter>();

            var r = new Dictionary<string, object>();
            var home = P.UI("Home", safeArea.transform);
            P.Stretch(home);
            r["homeRoot"] = home;
            BuildHeader(home.transform, prefabs, r);
            BuildHomeContent(home.transform, prefabs, r);
            r["bottomNavigation"] = BuildBottomNavigation(safeArea.transform, prefabs);

            var games = new List<MiniGameBase>
            {
                BuildGuessSign(safeArea.transform, prefabs),
                BuildMatchSigns(safeArea.transform, prefabs),
                BuildCameraChallenge(safeArea.transform, prefabs),
                BuildSpeedChallenge(safeArea.transform, prefabs),
                BuildMemory(safeArea.transform, prefabs),
                BuildMissingLetter(safeArea.transform, prefabs),
            };
            foreach (var game in games) game.gameObject.SetActive(false);
            r["games"] = games.Cast<UnityEngine.Object>().ToArray();

            BuildToast(safeArea.transform, r);

            var controller = canvasGo.AddComponent<GamesHomeController>();
            P.Set(controller, r.Select(pair => (pair.Key, pair.Value)).ToArray());

            var report = new System.Text.StringBuilder();
            UpgradeSignGames(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), report);
            Debug.Log("[Games] Sign games: " + report);
        }

        private static void BuildHeader(Transform parent, Prefabs prefabs, Dictionary<string, object> r)
        {
            var header = P.UI("Header", parent);
            var rt = P.Rect(header);
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = new Vector2(0, HeaderHeight);
            P.AddImage(header, null, RoadmapTheme.Background).raycastTarget = true;

            var title = P.Text(header.transform, "Title", "Let's Play!", P.headingFont, 66, Color.white, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            P.TopLeft(title.gameObject, new Vector2(56, -40), new Vector2(700, 90));
            var subtitle = P.Text(header.transform, "Subtitle", "Practice your signs and challenge yourself!", P.bodyFont, 32, RoadmapTheme.TextSecondary, TextAlignmentOptions.TopLeft);
            P.TopLeft(subtitle.gameObject, new Vector2(58, -132), new Vector2(760, 50));
            subtitle.enableAutoSizing = true;
            subtitle.fontSizeMin = 24;
            subtitle.fontSizeMax = 32;

            var avatar = P.Instantiate(prefabs.Avatar, header.transform, "Avatar");
            P.TopRight(avatar, new Vector2(-50, -36), new Vector2(150, 150));
            var hit = avatar.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            var avatarButton = avatar.AddComponent<Button>();
            avatarButton.targetGraphic = hit;
            P.RecordOverrides(avatar);

            r["xpLabel"] = Pill(header.transform, "XpCounter", new Vector2(56, -200), 250, P.star, RoadmapTheme.StarOn, "– XP");
            r["streakLabel"] = Pill(header.transform, "StreakCounter", new Vector2(326, -200), 170, P.flame, RoadmapTheme.Flame, "–");
            r["avatar"] = avatar.GetComponent<AvatarView>();
            r["avatarButton"] = avatarButton;
        }

        private static TMP_Text Pill(Transform parent, string name, Vector2 position, float width, Sprite icon, Color iconColor, string text)
        {
            var pill = P.UI(name, parent);
            P.TopLeft(pill, position, new Vector2(width, 76));
            P.AddSliced(pill, RoadmapTheme.PillBackground, 1.2f);
            P.Shape(pill.transform, "Icon", icon, iconColor, new Vector2(0, 0.5f), new Vector2(42, 0), new Vector2(44, 44));
            var label = P.Text(pill.transform, "Value", text, P.headingFont, 34, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.SetAnchors(label.gameObject, Vector2.zero, Vector2.one, new Vector2(76, 0), new Vector2(-12, 0));
            label.enableAutoSizing = true;
            label.fontSizeMin = 22;
            label.fontSizeMax = 34;
            return label;
        }

        private static void BuildHomeContent(Transform parent, Prefabs prefabs, Dictionary<string, object> r)
        {
            var (_, content) = P.ScrollView(parent, "GamesScrollView", 0, NavHeight, 0, HeaderHeight);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(50, 50, 10, 120);
            layout.spacing = 26;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var featured = P.Block(content, "FeaturedChallenge", 340);
            P.Card(featured, 1.4f, RoadmapTheme.CompletedShadow);
            P.Shape(featured.transform, "Glow", P.glow, P.WithAlpha(RoadmapTheme.CurrentGlow, 0.35f), new Vector2(1, 0.5f), new Vector2(-150, 0), new Vector2(420, 420));
            var bolt = P.Shape(featured.transform, "Bolt", RoadmapSpriteFactory.Bolt, RoadmapTheme.StarOn, new Vector2(1, 0.5f), new Vector2(-150, 20), new Vector2(190, 190));
            ThemedGraphic.Exclude(bolt.gameObject);
            var tag = P.Text(featured.transform, "Tag", "FEATURED CHALLENGE", P.bodyFont, 26, RoadmapTheme.StarOn, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            P.SetAnchors(tag.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(44, -76), new Vector2(-300, -36));
            ThemedGraphic.Exclude(tag.gameObject);
            var featuredTitle = P.Text(featured.transform, "Title", "Challenge", P.headingFont, 44, Color.white, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            P.SetAnchors(featuredTitle.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(44, -140), new Vector2(-300, -80));
            featuredTitle.enableAutoSizing = true;
            featuredTitle.fontSizeMin = 30;
            featuredTitle.fontSizeMax = 44;
            var featuredDescription = P.Text(featured.transform, "Description", "", P.bodyFont, 28, Color.white, TextAlignmentOptions.TopLeft);
            P.SetAnchors(featuredDescription.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(44, -226), new Vector2(-300, -144));
            featuredDescription.enableAutoSizing = true;
            featuredDescription.fontSizeMin = 20;
            featuredDescription.fontSizeMax = 28;
            var featuredButton = P.CreatePressableButton(featured.transform, "PlayButton", "Play now", RoadmapTheme.CurrentFace, RoadmapTheme.CurrentShadow, Color.white);
            P.SetAnchors(featuredButton.gameObject, new Vector2(0, 0), new Vector2(0, 0), new Vector2(44, 30), new Vector2(364, 120));
            var featuredButtonLabel = featuredButton.transform.Find("Face/Label").GetComponent<TMP_Text>();
            featuredButtonLabel.fontSize = 36;
            r["featuredTitle"] = featuredTitle;
            r["featuredDescription"] = featuredDescription;
            r["featuredButton"] = featuredButton;
            r["featuredButtonLabel"] = featuredButtonLabel;

            var titleBlock = P.Block(content, "AllGamesTitle", 70);
            var sectionTitle = P.Text(titleBlock.transform, "Label", "All Games", P.headingFont, 46, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.Stretch(sectionTitle.gameObject);

            var grid = P.Block(content, "GameCards", 3 * 420 + 2 * 24);
            var gridLayout = grid.AddComponent<GridLayoutGroup>();
            gridLayout.cellSize = new Vector2(478, 420);
            gridLayout.spacing = new Vector2(24, 24);
            gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            gridLayout.constraintCount = 2;
            gridLayout.childAlignment = TextAnchor.UpperCenter;

            var cards = new[]
            {
                Card(grid.transform, prefabs, GameId.GuessTheSign, "See a sign and pick its meaning.", RoadmapSpriteFactory.Hand, P.Hex("#9B6BF2")),
                Card(grid.transform, prefabs, GameId.MatchTheSigns, "Pair each sign with its meaning.", RoadmapSpriteFactory.Link, P.Hex("#4FB3F0")),
                Card(grid.transform, prefabs, GameId.CameraChallenge, "Sign in front of your camera.", P.camera, P.Hex("#FF8A3D")),
                Card(grid.transform, prefabs, GameId.SpeedChallenge, "Beat the clock: 60 seconds!", RoadmapSpriteFactory.Bolt, P.Hex("#F2B33D")),
                Card(grid.transform, prefabs, GameId.MemoryGame, "Flip the cards and find the pairs.", RoadmapSpriteFactory.Cards, P.Hex("#F0668A")),
                Card(grid.transform, prefabs, GameId.MissingLetter, "Complete the Arabic word.", P.pencil, P.Hex("#3DBE8B")),
            };
            r["cards"] = cards.Cast<UnityEngine.Object>().ToArray();
        }

        private static GameCardView Card(Transform parent, Prefabs prefabs, GameId game, string description, Sprite icon, Color color)
        {
            var go = P.Instantiate(prefabs.GameCard, parent, game + "Card");
            go.transform.Find("Art/IconCircle").GetComponent<Image>().color = color;
            go.transform.Find("Art/IconCircle/Icon").GetComponent<Image>().sprite = icon;
            go.transform.Find("Art/Title").GetComponent<TMP_Text>().text = GamesHomeController.DisplayName(game);
            go.transform.Find("Art/Description").GetComponent<TMP_Text>().text = description;
            var view = go.GetComponent<GameCardView>();
            P.Set(view, ("game", (int)game));
            P.RecordOverrides(go);
            return view;
        }

        private static GameObject BuildBottomNavigation(Transform parent, Prefabs prefabs)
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
                P.Set(views[i], ("label", items[i].label), ("icon", items[i].icon), ("selected", i == 1));
                views[i].Apply();
                P.RecordOverrides(button);
            }
            var view = nav.AddComponent<BottomNavigationView>();
            P.Set(view, ("buttons", views), ("selectedIndex", 1));
            return nav;
        }

        private static void BuildToast(Transform parent, Dictionary<string, object> r)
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

        private sealed class Shell
        {
            public GameObject Root;
            public Transform PlayArea;
            public readonly Dictionary<string, object> Refs = new Dictionary<string, object>();

            public T Finish<T>() where T : MiniGameBase
            {
                var controller = Root.AddComponent<T>();
                P.Set(controller, Refs.Select(pair => (pair.Key, pair.Value)).ToArray());
                return controller;
            }
        }

        private static Shell BuildShell(Transform parent, Prefabs prefabs, GameId game, bool withHearts, float feedbackY)
        {
            var shell = new Shell { Root = P.UI(game + "Game", parent) };
            var root = shell.Root;
            P.Stretch(root);
            string title = GamesHomeController.DisplayName(game);

            var top = P.UI("TopBar", root.transform);
            P.SetAnchors(top, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -TopBarHeight), Vector2.zero);
            var back = P.IconButton(top.transform, "BackButton", RoadmapSpriteFactory.ChevronLeft, Color.white, 52);
            P.Place(back.gameObject, new Vector2(0, 0.5f), new Vector2(84, 0), new Vector2(120, 120));
            var titleLabel = P.Text(top.transform, "Title", title, P.headingFont, 44, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(titleLabel.gameObject, new Vector2(0, 0), new Vector2(1, 1), new Vector2(160, 0), new Vector2(-250, 0));
            titleLabel.enableAutoSizing = true;
            titleLabel.fontSizeMin = 28;
            titleLabel.fontSizeMax = 44;
            var scorePill = P.UI("ScorePill", top.transform);
            P.Place(scorePill, new Vector2(1, 0.5f), new Vector2(-136, 0), new Vector2(200, 76));
            P.AddSliced(scorePill, RoadmapTheme.PillBackground, 1.2f);
            P.Shape(scorePill.transform, "Icon", P.star, RoadmapTheme.StarOn, new Vector2(0, 0.5f), new Vector2(40, 0), new Vector2(44, 44));
            var score = P.Text(scorePill.transform, "Value", "0", P.headingFont, 36, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.SetAnchors(score.gameObject, Vector2.zero, Vector2.one, new Vector2(74, 0), new Vector2(-12, 0));

            var hud = P.UI("Hud", root.transform);
            P.SetAnchors(hud, new Vector2(0, 1), new Vector2(1, 1), new Vector2(50, -TopBarHeight - HudHeight), new Vector2(-50, -TopBarHeight));
            var progressLabel = P.Text(hud.transform, "ProgressLabel", "", P.bodyFont, 30, RoadmapTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.SetAnchors(progressLabel.gameObject, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(260, 0));
            progressLabel.enableAutoSizing = true;
            progressLabel.fontSizeMin = 20;
            progressLabel.fontSizeMax = 30;
            float barRight = withHearts ? 230 : 0;
            var track = P.UI("ProgressBar", hud.transform);
            P.SetAnchors(track, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(276, -14), new Vector2(-barRight, 14));
            P.AddSliced(track, Track, 4f);
            var fillGo = P.UI("Fill", track.transform);
            P.Stretch(fillGo);
            var fill = P.AddImage(fillGo, P.rounded, RoadmapTheme.CompletedFace);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.fillAmount = 0f;

            var heartsGo = P.UI("Hearts", hud.transform);
            P.SetAnchors(heartsGo, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-210, 0), Vector2.zero);
            var heartImages = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                heartImages[i] = P.Shape(heartsGo.transform, "Heart" + (i + 1), RoadmapSpriteFactory.Heart, P.Hex("#FF7A8A"),
                    new Vector2(0, 0.5f), new Vector2(35 + i * 70, 0), new Vector2(58, 58));
                ThemedGraphic.Exclude(heartImages[i].gameObject);
            }
            var hearts = heartsGo.AddComponent<HeartsView>();
            P.Set(hearts, ("hearts", heartImages), ("fullHeart", RoadmapSpriteFactory.Heart), ("brokenHeart", RoadmapSpriteFactory.BrokenHeart));
            heartsGo.SetActive(withHearts);

            var play = P.UI("PlayArea", root.transform);
            P.Stretch(play, 0, 30, 0, TopBarHeight + HudHeight + 20);
            shell.PlayArea = play.transform;

            var feedback = P.Instantiate(prefabs.Feedback, play.transform, "FeedbackBanner");
            P.Place(feedback, new Vector2(0.5f, 0), new Vector2(0, feedbackY), new Vector2(860, 110));
            P.RecordOverrides(feedback);

            var unavailable = P.Instantiate(prefabs.Unavailable, root.transform, "UnavailablePanel");
            P.Stretch(unavailable, 0, 30, 0, TopBarHeight);
            P.RecordOverrides(unavailable);
            var results = P.Instantiate(prefabs.Results, root.transform, "ResultsPanel");
            P.Stretch(results);
            P.RecordOverrides(results);

            var refs = shell.Refs;
            refs["game"] = (int)game;
            refs["title"] = title;
            refs["backButton"] = back;
            refs["playArea"] = play;
            refs["unavailable"] = unavailable.GetComponent<UnavailablePanelView>();
            refs["results"] = results.GetComponent<ResultsPanelView>();
            refs["feedback"] = feedback.GetComponent<FeedbackView>();
            refs["progressLabel"] = progressLabel;
            refs["progressFill"] = fill;
            refs["scoreLabel"] = score;
            refs["hearts"] = hearts;
            return shell;
        }

        private static GameObject TopCard(Transform area, string name, float top, float height, float side = 60)
        {
            var go = P.UI(name, area);
            P.SetAnchors(go, new Vector2(0, 1), new Vector2(1, 1), new Vector2(side, -top - height), new Vector2(-side, -top));
            P.Card(go, 1.4f);
            return go;
        }

        private static Image Picture(Transform parent, float inset)
        {
            var go = P.UI("Picture", parent);
            P.Stretch(go, inset, inset, inset, inset);
            var image = P.AddImage(go, null, Color.white);
            image.preserveAspect = true;
            ThemedGraphic.Exclude(go);
            return image;
        }

        private static ChoiceGrid Choices(Transform area, Prefabs prefabs, float top)
        {
            var go = P.UI("Choices", area);
            P.SetAnchors(go, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -top - 330), new Vector2(-60, -top));
            var layout = go.AddComponent<GridLayoutGroup>();
            layout.cellSize = new Vector2(465, 150);
            layout.spacing = new Vector2(30, 30);
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = 2;
            layout.childAlignment = TextAnchor.UpperCenter;
            var buttons = new ChoiceButtonView[4];
            for (int i = 0; i < 4; i++)
            {
                var button = P.Instantiate(prefabs.ChoiceButton, go.transform, "Choice" + (i + 1));
                buttons[i] = button.GetComponent<ChoiceButtonView>();
            }
            var grid = go.AddComponent<ChoiceGrid>();
            P.Set(grid, ("buttons", buttons.Cast<UnityEngine.Object>().ToArray()));
            return grid;
        }

        private static Button BottomButton(Transform area, string name, string label, float bottom = 20)
        {
            var button = P.CreatePressableButton(area, name, label, RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            P.Place(button.gameObject, new Vector2(0.5f, 0), new Vector2(0, bottom + 70), new Vector2(640, 140));
            return button;
        }

        private static TMP_Text Instruction(Transform area, string name, string text, float top, float height = 64)
        {
            var label = P.Text(area, name, text, P.bodyFont, 32, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center);
            P.SetAnchors(label.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -top - height), new Vector2(-60, -top));
            label.enableAutoSizing = true;
            label.fontSizeMin = 22;
            label.fontSizeMax = 32;
            return label;
        }

        private static MiniGameBase BuildGuessSign(Transform parent, Prefabs prefabs)
        {
            var shell = BuildShell(parent, prefabs, GameId.GuessTheSign, true, 300);
            var area = shell.PlayArea;
            var card = TopCard(area, "SignCard", 0, 640);
            var image = Picture(card.transform, 30);
            var prompt = Instruction(area, "Prompt", "What does this sign mean?", 660);
            var choices = Choices(area, prefabs, 750);
            var next = BottomButton(area, "NextButton", "Next");
            next.gameObject.SetActive(false);
            shell.Refs["signImage"] = image;
            shell.Refs["promptLabel"] = prompt;
            shell.Refs["choices"] = choices;
            shell.Refs["nextButton"] = next;
            return shell.Finish<GuessSignGame>();
        }

        private static MiniGameBase BuildSpeedChallenge(Transform parent, Prefabs prefabs)
        {
            var shell = BuildShell(parent, prefabs, GameId.SpeedChallenge, false, 120);
            var area = shell.PlayArea;

            var timerRow = P.UI("Timer", area);
            P.SetAnchors(timerRow, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -90), new Vector2(-60, 0));
            P.Shape(timerRow.transform, "Icon", RoadmapSpriteFactory.Clock, RoadmapTheme.StarOn, new Vector2(0, 0.5f), new Vector2(34, 0), new Vector2(60, 60));
            var timerLabel = P.Text(timerRow.transform, "Label", "60s", P.headingFont, 44, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.SetAnchors(timerLabel.gameObject, new Vector2(0, 0), new Vector2(0, 1), new Vector2(80, 0), new Vector2(220, 0));
            var timerTrack = P.UI("Track", timerRow.transform);
            P.SetAnchors(timerTrack, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(230, -16), new Vector2(0, 16));
            P.AddSliced(timerTrack, Track, 4f);
            var timerFillGo = P.UI("Fill", timerTrack.transform);
            P.Stretch(timerFillGo);
            var timerFill = P.AddImage(timerFillGo, P.rounded, RoadmapTheme.StarOn);
            timerFill.type = Image.Type.Filled;
            timerFill.fillMethod = Image.FillMethod.Horizontal;
            timerFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            timerFill.fillAmount = 1f;
            ThemedGraphic.Exclude(timerFillGo);

            var card = TopCard(area, "SignCard", 120, 640);
            var image = Picture(card.transform, 30);
            var choices = Choices(area, prefabs, 800);
            shell.Refs["signImage"] = image;
            shell.Refs["choices"] = choices;
            shell.Refs["timerLabel"] = timerLabel;
            shell.Refs["timerFill"] = timerFill;
            return shell.Finish<SpeedChallengeGame>();
        }

        private static MiniGameBase BuildMatchSigns(Transform parent, Prefabs prefabs)
        {
            var shell = BuildShell(parent, prefabs, GameId.MatchTheSigns, false, 60);
            var area = shell.PlayArea;
            Instruction(area, "Instruction", "Tap a sign, then tap its meaning.", 0);
            var left = new MatchTileView[MatchSignsGame.Pairs];
            var right = new MatchTileView[MatchSignsGame.Pairs];
            for (int i = 0; i < MatchSignsGame.Pairs; i++)
            {
                float y = -100 - i * 260 - 115;
                var l = P.Instantiate(prefabs.MatchTile, area, "SignTile" + (i + 1));
                P.Place(l, new Vector2(0.5f, 1), new Vector2(-240, y), new Vector2(450, 230));
                left[i] = l.GetComponent<MatchTileView>();
                var rgo = P.Instantiate(prefabs.MatchTile, area, "MeaningTile" + (i + 1));
                P.Place(rgo, new Vector2(0.5f, 1), new Vector2(240, y), new Vector2(450, 230));
                right[i] = rgo.GetComponent<MatchTileView>();
            }
            shell.Refs["leftTiles"] = left.Cast<UnityEngine.Object>().ToArray();
            shell.Refs["rightTiles"] = right.Cast<UnityEngine.Object>().ToArray();
            return shell.Finish<MatchSignsGame>();
        }

        private static MiniGameBase BuildMemory(Transform parent, Prefabs prefabs)
        {
            var shell = BuildShell(parent, prefabs, GameId.MemoryGame, false, 60);
            var area = shell.PlayArea;
            var attempts = Instruction(area, "Attempts", "Attempts: 0", 0);
            var cards = new MemoryCardView[8];
            for (int i = 0; i < cards.Length; i++)
            {
                int row = i / 2, col = i % 2;
                var go = P.Instantiate(prefabs.MemoryCard, area, "Card" + (i + 1));
                P.Place(go, new Vector2(0.5f, 1), new Vector2(col == 0 ? -240 : 240, -100 - row * 280 - 125), new Vector2(450, 250));
                cards[i] = go.GetComponent<MemoryCardView>();
            }
            shell.Refs["cards"] = cards.Cast<UnityEngine.Object>().ToArray();
            shell.Refs["attemptsLabel"] = attempts;
            return shell.Finish<MemoryGame>();
        }

        private static MiniGameBase BuildMissingLetter(Transform parent, Prefabs prefabs)
        {
            var shell = BuildShell(parent, prefabs, GameId.MissingLetter, true, 300);
            var area = shell.PlayArea;
            var card = TopCard(area, "WordCard", 0, 720);
            var picture = P.UI("Picture", card.transform);
            P.SetAnchors(picture, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-220, -470), new Vector2(220, -30));
            var pictureImage = P.AddImage(picture, null, Color.white);
            pictureImage.preserveAspect = true;
            ThemedGraphic.Exclude(picture);
            var word = P.Text(card.transform, "Word", "", arabicFont, 120, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(word.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(30, 40), new Vector2(-30, 230));
            word.enableAutoSizing = true;
            word.fontSizeMin = 60;
            word.fontSizeMax = 120;
            word.textWrappingMode = TextWrappingModes.NoWrap;
            ThemedGraphic.Exclude(word.gameObject);
            var hint = Instruction(area, "Hint", "Sign the missing letter", 740);
            var next = BottomButton(area, "NextButton", "Next");
            next.gameObject.SetActive(false);
            shell.Refs["picture"] = pictureImage;
            shell.Refs["wordLabel"] = word;
            shell.Refs["hintLabel"] = hint;
            shell.Refs["nextButton"] = next;
            foreach (var pair in BuildMissingLetterCameraParts(area, card, pictureImage, word, hint)) shell.Refs[pair.Key] = pair.Value;
            foreach (var pair in StyleMissingLetterWord(word)) shell.Refs[pair.Key] = pair.Value;
            foreach (var pair in BuildMissingLetterLevelSelect(shell.Root.transform)) shell.Refs[pair.Key] = pair.Value;
            foreach (var pair in BuildMissingLetterLeaveDialog(shell.Root.transform)) shell.Refs[pair.Key] = pair.Value;
            return shell.Finish<MissingLetterGame>();
        }

        internal static Dictionary<string, object> BuildMissingLetterCameraParts(Transform area, GameObject card, Image picture, TMP_Text word, TMP_Text hint)
        {
            var frame = TopCard(area, "CameraFrame", 534, 516);
            var viewportGo = P.UI("Viewport", frame.transform);
            P.Stretch(viewportGo, 12, 12, 12, 12);
            viewportGo.AddComponent<RectMask2D>();
            var placeholder = P.UI("CameraPlaceholder", viewportGo.transform);
            P.Stretch(placeholder);
            P.AddSliced(placeholder, Track, 4f);
            P.Shape(placeholder.transform, "Icon", RoadmapSpriteFactory.Camera, RoadmapTheme.TextSecondary,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(120, 120));
            var previewGo = P.UI("Preview", viewportGo.transform);
            P.Stretch(previewGo);
            var preview = previewGo.AddComponent<RawImage>();
            preview.raycastTarget = false;
            preview.enabled = false;
            ThemedGraphic.Exclude(previewGo);
            var camera = frame.AddComponent<Learning.CameraInput.DeviceCameraController>();
            camera.Configure(preview, P.Rect(viewportGo));

            var status = Instruction(area, "Status", "Show your hand to the camera", 1060);
            var retry = P.CreatePressableButton(area, "RetryButton", "Try again", RoadmapTheme.PillBackground, RoadmapTheme.LockedShadow, Color.white);
            P.Place(retry.gameObject, new Vector2(0.5f, 0), new Vector2(-165, 260), new Vector2(310, 120));
            var skip = P.CreatePressableButton(area, "SkipButton", "Skip (−1 heart)", RoadmapTheme.PillBackground, RoadmapTheme.LockedShadow, Color.white);
            P.Place(skip.gameObject, new Vector2(0.5f, 0), new Vector2(165, 260), new Vector2(310, 120));
            skip.gameObject.SetActive(false);

            var refs = new Dictionary<string, object>
            {
                ["deviceCamera"] = camera, ["cameraPlaceholder"] = placeholder, ["statusLabel"] = status,
                ["retryButton"] = retry, ["skipButton"] = skip,
            };
            foreach (var pair in BuildMissingLetterLevelBar(area)) refs[pair.Key] = pair.Value;
            LayoutMissingLetter(card, picture, word, hint, frame, status);
            return refs;
        }

        internal static Dictionary<string, object> BuildMissingLetterLevelBar(Transform area)
        {
            var bar = P.UI("LevelBar", area);
            P.SetAnchors(bar, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -80), new Vector2(-60, 0));
            var label = P.Text(bar.transform, "LevelLabel", "Level 1 · Home", P.headingFont, 36, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(label.gameObject, Vector2.zero, Vector2.one, new Vector2(20, 0), new Vector2(-20, 0));
            label.enableAutoSizing = true;
            label.fontSizeMin = 24;
            label.fontSizeMax = 36;
            return new Dictionary<string, object> { ["levelLabel"] = label };
        }

        public const int MissingLetterLevelCards = 6;
        private static readonly Color LockGold = P.Hex("#FFC83D");
        private static readonly Color LockBadgeFill = P.Hex("#2A1D45");
        private static readonly Color PictureBackdrop = P.Hex("#F6F1FF");

        internal static Dictionary<string, object> BuildMissingLetterLevelSelect(Transform gameRoot)
        {
            var root = P.UI("LevelSelect", gameRoot);
            P.Stretch(root, 0, 30, 0, TopBarHeight);
            var playArea = gameRoot.Find("PlayArea");
            if (playArea != null) root.transform.SetSiblingIndex(playArea.GetSiblingIndex() + 1);

            var heading = P.Text(root.transform, "Heading", "Choose a level", P.headingFont, 48, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(heading.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -70), new Vector2(-60, 0));
            var sub = P.Text(root.transform, "Subheading", "Complete a level to unlock the next one", P.bodyFont, 30, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center);
            P.SetAnchors(sub.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -122), new Vector2(-60, -74));
            sub.enableAutoSizing = true;
            sub.fontSizeMin = 22;
            sub.fontSizeMax = 30;

            var (scroll, content) = P.ScrollView(root.transform, "LevelScroll", 0, 0, 0, 140);
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(480, 560);
            grid.spacing = new Vector2(40, 40);
            grid.padding = new RectOffset(0, 0, 10, 200);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            grid.childAlignment = TextAnchor.UpperCenter;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var cards = new UnityEngine.Object[MissingLetterLevelCards];
            string[] titles = { "Home", "Kitchen & Bathroom", "School", "Nature", "Animals", "Fruits & Vegetables" };
            string[] covers = { "house", "fridge", "school", "tree", "cat", "apple" };
            for (int i = 0; i < MissingLetterLevelCards; i++)
                cards[i] = BuildLevelCard(content, i + 1, titles[i], covers[i], i == 0);

            var status = P.Text(root.transform, "SelectStatus", "Loading levels…", P.bodyFont, 34, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center);
            P.SetAnchors(status.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(80, -420), new Vector2(-80, -200));
            status.enableAutoSizing = true;
            status.fontSizeMin = 24;
            status.fontSizeMax = 34;
            status.gameObject.SetActive(false);
            var retry = P.CreatePressableButton(root.transform, "SelectRetryButton", "Try again", RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            P.Place(retry.gameObject, new Vector2(0.5f, 1), new Vector2(0, -510), new Vector2(560, 130));
            retry.gameObject.SetActive(false);
            var practice = P.CreatePressableButton(root.transform, "PracticeButton", "Practice words", RoadmapTheme.CardFill, SecondaryShadow, Color.white, RoadmapTheme.CardBorder);
            P.Place(practice.gameObject, new Vector2(0.5f, 1), new Vector2(0, -670), new Vector2(560, 130));
            practice.gameObject.SetActive(false);

            var banner = P.UI("LockedBanner", root.transform);
            P.Place(banner, new Vector2(0.5f, 0), new Vector2(0, 110), new Vector2(940, 130));
            P.AddSliced(banner, LockBadgeFill, 1.2f);
            ThemedGraphic.Exclude(banner);
            var bannerLock = P.Shape(banner.transform, "LockIcon", RoadmapSpriteFactory.Lock, LockGold, new Vector2(0, 0.5f), new Vector2(70, 0), new Vector2(60, 60));
            ThemedGraphic.Exclude(bannerLock.gameObject);
            var bannerText = P.Text(banner.transform, "Label", MissingLetterGame.LockedMessage, P.bodyFont, 32, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.SetAnchors(bannerText.gameObject, Vector2.zero, Vector2.one, new Vector2(120, 0), new Vector2(-30, 0));
            bannerText.enableAutoSizing = true;
            bannerText.fontSizeMin = 22;
            bannerText.fontSizeMax = 32;
            ThemedGraphic.Exclude(bannerText.gameObject);
            banner.SetActive(false);

            root.SetActive(false);
            var hud = gameRoot.Find("Hud");
            return new Dictionary<string, object>
            {
                ["levelSelect"] = root, ["hud"] = hud != null ? hud.gameObject : null, ["levelGrid"] = scroll,
                ["levelCards"] = cards, ["selectStatus"] = status, ["selectRetryButton"] = retry, ["practiceButton"] = practice,
                ["lockedBanner"] = banner, ["lockedBannerLabel"] = bannerText,
            };
        }

        private static MissingLetterLevelCardView BuildLevelCard(Transform parent, int level, string title, string cover, bool unlocked)
        {
            var go = P.UI("LevelCard" + level, parent);
            var border = P.Card(go, 1.4f);
            border.raycastTarget = true;
            var button = go.AddComponent<Button>();
            button.targetGraphic = border;
            button.colors = P.TintColors();
            go.AddComponent<AccessibleLabel>().Text = $"Level {level}, {title}";

            var frame = P.UI("PictureFrame", go.transform);
            P.SetAnchors(frame, new Vector2(0, 1), new Vector2(1, 1), new Vector2(20, -360), new Vector2(-20, -20));
            P.AddSliced(frame, PictureBackdrop, 1.6f).raycastTarget = false;
            ThemedGraphic.Exclude(frame);
            var pictureGo = P.UI("Picture", frame.transform);
            P.Stretch(pictureGo, 24, 24, 24, 24);
            var picture = P.AddImage(pictureGo, AssetDatabase.LoadAssetAtPath<Sprite>(VocabularySpriteImporter.Folder + cover + ".png"), Color.white);
            picture.preserveAspect = true;
            picture.raycastTarget = false;
            ThemedGraphic.Exclude(pictureGo);

            var dim = P.UI("LockedDim", frame.transform);
            P.Stretch(dim);
            P.AddSliced(dim, new Color(0.10f, 0.05f, 0.20f, 0.45f), 1.6f).raycastTarget = false;
            ThemedGraphic.Exclude(dim);

            var badge = P.Shape(go.transform, "LockBadge", P.circle, LockBadgeFill, new Vector2(1, 1), new Vector2(-72, -72), new Vector2(104, 104));
            badge.raycastTarget = false;
            ThemedGraphic.Exclude(badge.gameObject);
            var lockIcon = P.Shape(badge.transform, "LockIcon", RoadmapSpriteFactory.Lock, LockGold, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(60, 60));
            lockIcon.raycastTarget = false;
            ThemedGraphic.Exclude(lockIcon.gameObject);

            var stars = P.UI("Stars", go.transform);
            P.Place(stars, new Vector2(0.5f, 1), new Vector2(0, -322), new Vector2(210, 66));
            P.AddSliced(stars, LockBadgeFill, 1.2f).raycastTarget = false;
            ThemedGraphic.Exclude(stars);
            for (int i = 0; i < 3; i++)
            {
                var star = P.Shape(stars.transform, "Star" + (i + 1), RoadmapSpriteFactory.Star, LockGold, new Vector2(0.5f, 0.5f), new Vector2((i - 1) * 60, 0), new Vector2(50, 50));
                star.raycastTarget = false;
                ThemedGraphic.Exclude(star.gameObject);
            }

            var texts = P.UI("Texts", go.transform);
            P.SetAnchors(texts, new Vector2(0, 0), new Vector2(1, 0), new Vector2(20, 16), new Vector2(-20, 196));
            var group = texts.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            var levelLabel = P.Text(texts.transform, "LevelLabel", "Level " + level, P.headingFont, 40, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(levelLabel.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -56), Vector2.zero);
            var titleLabel = P.Text(texts.transform, "TitleLabel", title, P.bodyFont, 34, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(titleLabel.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -110), new Vector2(0, -58));
            titleLabel.enableAutoSizing = true;
            titleLabel.fontSizeMin = 22;
            titleLabel.fontSizeMax = 34;
            var statusLabel = P.Text(texts.transform, "StatusLabel", unlocked ? "Play" : "Locked", P.bodyFont, 28, RoadmapTheme.CompletedFace, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(statusLabel.gameObject, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 52));
            statusLabel.enableAutoSizing = true;
            statusLabel.fontSizeMin = 20;
            statusLabel.fontSizeMax = 28;

            dim.SetActive(!unlocked);
            badge.gameObject.SetActive(!unlocked);
            stars.SetActive(false);
            var view = go.AddComponent<MissingLetterLevelCardView>();
            P.Set(view, ("button", button), ("picture", picture), ("lockedDim", dim), ("lockBadge", badge.gameObject), ("stars", stars),
                ("levelLabel", levelLabel), ("titleLabel", titleLabel), ("statusLabel", statusLabel), ("textGroup", group));
            return view;
        }

        internal static Dictionary<string, object> BuildMissingLetterLeaveDialog(Transform gameRoot)
        {
            var root = P.UI("LeaveDialog", gameRoot);
            P.Stretch(root);
            P.AddImage(root, null, new Color(0.06f, 0.03f, 0.12f, 0.72f)).raycastTarget = true;
            var card = P.UI("Card", root.transform);
            P.Place(card, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900, 620));
            P.Card(card, 1.4f, RoadmapTheme.CardFill);
            var title = P.Text(card.transform, "Title", "Leave this level?", P.headingFont, 52, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -140), new Vector2(-40, -50));
            var body = P.Text(card.transform, "Body", "Your answers in this level won't be saved.", P.bodyFont, 34, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center);
            P.SetAnchors(body.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -250), new Vector2(-60, -150));
            body.enableAutoSizing = true;
            body.fontSizeMin = 24;
            body.fontSizeMax = 34;
            var keep = P.CreatePressableButton(card.transform, "KeepPlayingButton", "Keep playing", RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            P.SetAnchors(keep.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(70, 190), new Vector2(-70, 320));
            var leave = P.CreatePressableButton(card.transform, "LeaveButton", "Leave", RoadmapTheme.CardFill, SecondaryShadow, Color.white, RoadmapTheme.CardBorder);
            P.SetAnchors(leave.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(70, 40), new Vector2(-70, 166));
            root.SetActive(false);
            return new Dictionary<string, object> { ["leaveDialog"] = root, ["keepPlayingButton"] = keep, ["leaveButton"] = leave };
        }

        internal static void LayoutMissingLetter(GameObject card, Image picture, TMP_Text word, TMP_Text hint, GameObject cameraFrame, TMP_Text status)
        {
            P.SetAnchors(card, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -456), new Vector2(-60, -96));
            P.SetAnchors(picture.gameObject, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(24, -155), new Vector2(334, 155));
            picture.preserveAspect = true;
            P.SetAnchors(word.gameObject, new Vector2(0, 0), new Vector2(1, 1), new Vector2(350, 20), new Vector2(-24, -20));
            word.fontSizeMax = 110;
            word.fontSizeMin = 56;
            word.textWrappingMode = TextWrappingModes.NoWrap;
            if (hint != null) P.SetAnchors(hint.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -522), new Vector2(-60, -466));
            if (cameraFrame != null) P.SetAnchors(cameraFrame, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -1050), new Vector2(-60, -534));
            if (status != null) P.SetAnchors(status.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -1124), new Vector2(-60, -1060));
        }

        public const string ArabicBoldFontPath = "Assets/Fonts/Almarai-Bold SDF.asset";
        private static readonly Color WordPanelFill = P.Hex("#F6F1FF");
        private static readonly Color WordInk = P.Hex("#2E1A5C");

        /// <summary>
        /// The Missing Letter word: a light rounded panel behind it (same rect as the word, on the right of the picture)
        /// and the label in the real Almarai Bold font asset with FontStyles.Normal. TMP's simulated bold must not be used
        /// on Arabic: it adds the font's boldSpacing after every glyph and pulls the joined letters apart. Dark purple ink,
        /// one line, centred, auto-sized 56–110 so long words (بندورة, برتقال) fit the panel. Returns "wordPanel".
        /// Safe to run again: an existing panel is reused.
        /// </summary>
        internal static Dictionary<string, object> StyleMissingLetterWord(TMP_Text word)
        {
            var parent = word.transform.parent;
            var panelTransform = parent.Find("WordPanel");
            Image panel;
            if (panelTransform == null)
            {
                var go = P.UI("WordPanel", parent);
                panel = P.AddSliced(go, WordPanelFill, 1.6f);
                panel.raycastTarget = false;
                ThemedGraphic.Exclude(go);
                go.transform.SetSiblingIndex(word.transform.GetSiblingIndex());
            }
            else panel = panelTransform.GetComponent<Image>();
            var wordRect = (RectTransform)word.transform;
            var panelRect = (RectTransform)panel.transform;
            panelRect.anchorMin = wordRect.anchorMin;
            panelRect.anchorMax = wordRect.anchorMax;
            panelRect.offsetMin = wordRect.offsetMin;
            panelRect.offsetMax = wordRect.offsetMax;

            var bold = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(ArabicBoldFontPath);
            if (bold != null) word.font = bold;
            word.fontStyle = FontStyles.Normal;
            word.characterSpacing = 0;
            word.wordSpacing = 0;
            // No pair kerning: Almarai's ر / ز pairs are applied to the wrong glyph in TMP's right-to-left mode and make
            // ر overlap the next letter (رة, رن, رت, رآ). See ArabicText.UseShapedArabicFeatures.
            word.fontFeatures = new List<OTL_FeatureTag>();
            word.color = WordInk;
            word.alignment = TextAlignmentOptions.Center;
            word.textWrappingMode = TextWrappingModes.NoWrap;
            word.overflowMode = TextOverflowModes.Overflow;
            word.enableAutoSizing = true;
            word.fontSizeMin = 56;
            word.fontSizeMax = 110;
            word.margin = new Vector4(24, 12, 24, 12);
            ThemedGraphic.Exclude(word.gameObject);
            return new Dictionary<string, object> { ["wordPanel"] = panel };
        }

        internal static void EnsureLoaded()
        {
            P.LoadAssets();
            if (arabicFont == null) arabicFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(ArabicFontPath);
        }

        private static MiniGameBase BuildCameraChallenge(Transform parent, Prefabs prefabs)
        {
            var shell = BuildShell(parent, prefabs, GameId.CameraChallenge, true, 420);
            var area = shell.PlayArea;

            var target = TopCard(area, "TargetCard", 0, 170);
            var targetImageGo = P.UI("TargetImage", target.transform);
            P.Place(targetImageGo, new Vector2(0, 0.5f), new Vector2(100, 0), new Vector2(130, 130));
            var targetImage = P.AddImage(targetImageGo, null, Color.white);
            targetImage.preserveAspect = true;
            ThemedGraphic.Exclude(targetImageGo);
            var targetCaption = P.Text(target.transform, "Caption", "Sign this:", P.bodyFont, 28, RoadmapTheme.TextSecondary, TextAlignmentOptions.BottomLeft);
            P.SetAnchors(targetCaption.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(190, 0), new Vector2(-30, -16));
            var targetLabel = P.Text(target.transform, "Label", "", arabicFont, 52, Color.white, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            P.SetAnchors(targetLabel.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(190, 10), new Vector2(-30, 0));

            var frame = TopCard(area, "CameraFrame", 190, 860);
            var mask = P.UI("Mask", frame.transform);
            P.Stretch(mask, 12, 12, 12, 12);
            mask.AddComponent<RectMask2D>();
            var previewGo = P.UI("Preview", mask.transform);
            P.Place(previewGo, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960, 720));
            var preview = previewGo.AddComponent<RawImage>();
            preview.raycastTarget = false;
            var fitter = previewGo.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = 4f / 3f;
            ThemedGraphic.Exclude(previewGo);

            var status = Instruction(area, "Status", "", 1060);
            var check = BottomButton(area, "CheckButton", "Check my sign", 190);
            var next = BottomButton(area, "NextButton", "Next");
            next.gameObject.SetActive(false);
            shell.Refs["preview"] = preview;
            shell.Refs["previewFitter"] = fitter;
            shell.Refs["targetImage"] = targetImage;
            shell.Refs["targetLabel"] = targetLabel;
            shell.Refs["statusLabel"] = status;
            shell.Refs["checkButton"] = check;
            shell.Refs["nextButton"] = next;
            return shell.Finish<CameraChallengeGame>();
        }
    }
}
