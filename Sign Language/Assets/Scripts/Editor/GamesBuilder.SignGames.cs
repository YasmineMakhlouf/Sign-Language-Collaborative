using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SawtakBeidak.Games;
using SawtakBeidak.Learning;
using SawtakBeidak.Roadmap;
using SawtakBeidak.Theming;
using SawtakBeidak.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using P = SawtakBeidak.EditorTools.ProfileBuilder;

namespace SawtakBeidak.EditorTools
{
    public static partial class GamesBuilder
    {
        private const string ScenePathForFix = "Assets/Scenes/Games.unity";

        [MenuItem("Idak Sawtak/Fixes/Apply Sign Games (keeps your edits)", priority = 231)]
        public static void ApplySignGamesMenu()
        {
            const string title = "Apply Sign Games";
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog(title, "Exit Play mode first.", "OK"); return; }
            if (!File.Exists(ScenePathForFix)) { EditorUtility.DisplayDialog(title, "Games.unity not found. Run Idak Sawtak > Games > Build Games Scene.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string returnTo = SceneManager.GetActiveScene().path;
            var report = new StringBuilder();
            try
            {
                var scene = EditorSceneManager.OpenScene(ScenePathForFix, OpenSceneMode.Single);
                if (UpgradeSignGames(scene, report))
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }
                AssetDatabase.SaveAssets();
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                report.AppendLine("\nFAILED: " + e.Message);
            }
            if (!string.IsNullOrEmpty(returnTo) && File.Exists(returnTo) && SceneManager.GetActiveScene().path != returnTo)
                EditorSceneManager.OpenScene(returnTo, OpenSceneMode.Single);
            Debug.Log("[Apply Sign Games]\n" + report);
            EditorUtility.DisplayDialog(title, report.ToString(), "OK");
        }

        internal static bool UpgradeSignGames(Scene scene, StringBuilder report)
        {
            EnsureLoaded();
            bool changed = false;
            var stage = LessonSceneBuilder.EnsureGamesCharacterStage(scene);
            if (stage == null) report.AppendLine("• Sima's prefab wasn't found: the sign games can't show her.");
            var games = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<SignGameBase>(true)).ToList();
            if (games.Count == 0) { report.AppendLine("• No sign game panels in Games.unity (run Build Games Scene)."); return false; }
            var memoryPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/MemoryCard.prefab");
            foreach (var game in games)
            {
                var data = new SerializedObject(game);
                var steps = new List<string>();
                if (stage != null && data.FindProperty("snapshots").objectReferenceValue != stage)
                {
                    data.FindProperty("snapshots").objectReferenceValue = stage;
                    steps.Add("Sima");
                }
                if (data.FindProperty("setupPanel").objectReferenceValue == null)
                {
                    Assign(data, BuildSignSetupPanel(game.transform, game.Game, game is MemoryGame));
                    steps.Add("setup panel");
                }
                switch (game)
                {
                    case GuessSignGame _:
                    case SpeedChallengeGame _:
                        if (data.FindProperty("simaView").objectReferenceValue == null)
                        {
                            var picture = data.FindProperty("signImage").objectReferenceValue as Image;
                            var card = picture != null ? picture.transform.parent : game.transform;
                            Assign(data, BuildSimaView(card, 20));
                            if (picture != null) picture.gameObject.SetActive(false);
                            steps.Add("Sima's view");
                        }
                        break;
                    case MatchSignsGame _:
                        if (data.FindProperty("simaView").objectReferenceValue == null)
                        {
                            var area = ((GameObject)data.FindProperty("playArea").objectReferenceValue).transform;
                            var simaCard = TopCard(area, "SimaCard", 0, 470);
                            Assign(data, BuildSimaView(simaCard.transform, 16));
                            LayoutMatchTiles(data, area);
                            steps.Add("Sima's view and card layout");
                        }
                        break;
                    case MemoryGame _:
                        if (data.FindProperty("simaView").objectReferenceValue == null)
                        {
                            var area = ((GameObject)data.FindProperty("playArea").objectReferenceValue).transform;
                            var simaCard = TopCard(area, "SimaCard", 72, 380);
                            Assign(data, BuildSimaView(simaCard.transform, 14));
                            steps.Add("Sima's view");
                        }
                        if (data.FindProperty("cards").arraySize < MemoryGame.MaxCards && memoryPrefab != null)
                        {
                            LayoutMemoryCards(data, memoryPrefab);
                            steps.Add($"{MemoryGame.MaxCards} cards (4 × 4)");
                        }
                        break;
                    case CameraChallengeGame _:
                        if (data.FindProperty("deviceCamera").objectReferenceValue == null)
                        {
                            Assign(data, BuildChallengeCamera(data));
                            steps.Add("camera, Try again / Skip");
                        }
                        break;
                }
                if (steps.Count == 0) continue;
                data.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(game);
                changed = true;
                report.AppendLine($"• {GamesHomeController.DisplayName(game.Game)}: {string.Join(", ", steps)}.");
            }
            if (!changed) report.AppendLine("• The five sign games are already up to date.");
            return changed;
        }

        private static void Assign(SerializedObject data, Dictionary<string, object> refs)
        {
            foreach (var pair in refs)
            {
                var property = data.FindProperty(pair.Key);
                if (property == null) { Debug.LogWarning($"[Apply Sign Games] {data.targetObject.GetType().Name} has no field {pair.Key}"); continue; }
                if (pair.Value is Object[] array)
                {
                    property.arraySize = array.Length;
                    for (int i = 0; i < array.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = array[i];
                }
                else property.objectReferenceValue = pair.Value as Object;
            }
        }

        private static string Intro(GameId game)
        {
            switch (game)
            {
                case GameId.GuessTheSign: return "Sima signs a number or a letter. Pick what it means!";
                case GameId.MatchTheSigns: return "Tap a sign card to watch Sima sign it, then tap its meaning.";
                case GameId.CameraChallenge: return "Sign the number or letter you see to the camera.";
                case GameId.SpeedChallenge: return "60 seconds! Pick the meaning of as many of Sima's signs as you can.";
                case GameId.MemoryGame: return "Find each sign and its meaning. Remember where the cards are!";
                default: return "";
            }
        }

        private static Dictionary<string, object> BuildSignSetupPanel(Transform gameRoot, GameId game, bool difficulty)
        {
            var root = P.UI("SetupPanel", gameRoot);
            P.Stretch(root, 0, 30, 0, TopBarHeight);
            var playArea = gameRoot.Find("PlayArea");
            if (playArea != null) root.transform.SetSiblingIndex(playArea.GetSiblingIndex() + 1);

            var intro = TopCard(root.transform, "IntroCard", 20, 190);
            var introText = P.Text(intro.transform, "Text", Intro(game), P.bodyFont, 34, Color.white, TextAlignmentOptions.Center);
            P.Stretch(introText.gameObject, 40, 20, 40, 20);
            introText.enableAutoSizing = true;
            introText.fontSizeMin = 26;
            introText.fontSizeMax = 34;
            introText.textWrappingMode = TextWrappingModes.Normal;

            float top = 240;
            var difficultyButtons = new Object[3];
            if (difficulty)
            {
                Instruction(root.transform, "DifficultyLabel", "Difficulty", top, 50);
                string[] names = { "Easy\n<size=70%>4 pairs</size>", "Medium\n<size=70%>6 pairs</size>", "Hard\n<size=70%>8 pairs</size>" };
                for (int i = 0; i < 3; i++)
                {
                    var b = P.CreatePressableButton(root.transform, new[] { "EasyButton", "MediumButton", "HardButton" }[i], names[i],
                        RoadmapTheme.PillBackground, RoadmapTheme.LockedShadow, Color.white);
                    P.Place(b.gameObject, new Vector2(0.5f, 1), new Vector2((i - 1) * 320, -(top + 60) - 70), new Vector2(300, 140));
                    var label = b.GetComponentInChildren<TMP_Text>();
                    if (label != null) { label.fontSize = 36; label.enableAutoSizing = true; label.fontSizeMin = 22; label.fontSizeMax = 36; }
                    difficultyButtons[i] = b;
                }
                top += 230;
            }

            Instruction(root.transform, "ChooseLabel", "Choose what to practise", top, 56);
            var numbers = P.CreatePressableButton(root.transform, "NumbersButton", "Numbers  0–10", RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            P.Place(numbers.gameObject, new Vector2(0.5f, 1), new Vector2(0, -(top + 70) - 75), new Vector2(760, 150));
            var letters = P.CreatePressableButton(root.transform, "LettersButton", InlineArabic.Fix("Letters  ا ب ت", Games.ArabicShaper.Shape),
                RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            P.Place(letters.gameObject, new Vector2(0.5f, 1), new Vector2(0, -(top + 250) - 75), new Vector2(760, 150));

            var best = Instruction(root.transform, "BestLabel", "Play a round to set your first best score!", top + 440, 60);
            var status = P.Text(root.transform, "StatusLabel", "", P.bodyFont, 32, RoadmapTheme.StarOn, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(status.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -(top + 600)), new Vector2(-60, -(top + 510)));
            status.enableAutoSizing = true;
            status.fontSizeMin = 22;
            status.fontSizeMax = 32;
            ThemedGraphic.Exclude(status.gameObject);
            status.gameObject.SetActive(false);

            root.SetActive(false);
            var hud = gameRoot.Find("Hud");
            var refs = new Dictionary<string, object>
            {
                ["setupPanel"] = root, ["hud"] = hud != null ? hud.gameObject : null, ["numbersButton"] = numbers,
                ["lettersButton"] = letters, ["bestLabel"] = best, ["setupStatus"] = status,
            };
            if (difficulty) refs["difficultyButtons"] = difficultyButtons;
            return refs;
        }

        private static Dictionary<string, object> BuildSimaView(Transform card, float inset)
        {
            var viewGo = P.UI("SimaView", card);
            P.Stretch(viewGo, inset, inset, inset, inset);
            var view = viewGo.AddComponent<RawImage>();
            view.texture = AssetDatabase.LoadAssetAtPath<RenderTexture>("Assets/Art/Games/GamesCharacterView.renderTexture");
            view.raycastTarget = false;
            var fitter = viewGo.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = 1f;
            ThemedGraphic.Exclude(viewGo);
            var replay = P.IconButton(card, "ReplaySignButton", RoadmapSpriteFactory.Play, Color.white, 46);
            P.Place(replay.gameObject, new Vector2(1, 0), new Vector2(-62, 62), new Vector2(96, 96));
            var circle = replay.gameObject.GetComponent<Image>();
            circle.sprite = P.circle;
            circle.color = RoadmapTheme.CompletedFace;
            replay.gameObject.AddComponent<AccessibleLabel>().Text = "Show the sign again";
            return new Dictionary<string, object> { ["simaView"] = view, ["replaySignButton"] = replay };
        }

        private static void LayoutMatchTiles(SerializedObject data, Transform area)
        {
            for (int side = 0; side < 2; side++)
            {
                var tiles = data.FindProperty(side == 0 ? "leftTiles" : "rightTiles");
                for (int i = 0; i < tiles.arraySize; i++)
                {
                    var tile = tiles.GetArrayElementAtIndex(i).objectReferenceValue as Component;
                    if (tile == null) continue;
                    P.Place(tile.gameObject, new Vector2(0.5f, 1), new Vector2(side == 0 ? -240 : 240, -490 - i * 220 - 100), new Vector2(450, 200));
                }
            }
            var instruction = area.Find("Instruction");
            if (instruction != null)
                P.SetAnchors(instruction.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -1430), new Vector2(-60, -1370));
        }

        private static void LayoutMemoryCards(SerializedObject data, GameObject prefab)
        {
            var area = ((GameObject)data.FindProperty("playArea").objectReferenceValue).transform;
            var property = data.FindProperty("cards");
            var cards = new List<Object>();
            for (int i = 0; i < property.arraySize; i++)
                if (property.GetArrayElementAtIndex(i).objectReferenceValue != null) cards.Add(property.GetArrayElementAtIndex(i).objectReferenceValue);
            while (cards.Count < MemoryGame.MaxCards)
            {
                var go = P.Instantiate(prefab, area, "Card" + (cards.Count + 1));
                P.RecordOverrides(go);
                cards.Add(go.GetComponent<MemoryCardView>());
            }
            for (int i = 0; i < cards.Count; i++)
            {
                int row = i / 4, col = i % 4;
                var go = ((Component)cards[i]).gameObject;
                P.Place(go, new Vector2(0.5f, 1), new Vector2(-360 + col * 240, -470 - row * 250 - 115), new Vector2(226, 230));
                P.RecordOverrides(go);
            }
            Assign(data, new Dictionary<string, object> { ["cards"] = cards.ToArray() });
        }

        private static Dictionary<string, object> BuildChallengeCamera(SerializedObject data)
        {
            var oldPreview = data.FindProperty("preview").objectReferenceValue as RawImage;
            var frame = oldPreview != null ? oldPreview.transform.parent.parent : null;
            var area = ((GameObject)data.FindProperty("playArea").objectReferenceValue).transform;
            if (frame == null) frame = TopCard(area, "CameraFrame", 190, 860).transform;
            if (oldPreview != null) oldPreview.transform.parent.gameObject.SetActive(false);

            var viewport = P.UI("Viewport", frame);
            P.Stretch(viewport, 12, 12, 12, 12);
            viewport.AddComponent<RectMask2D>();
            var placeholder = P.UI("CameraPlaceholder", viewport.transform);
            P.Stretch(placeholder);
            P.AddSliced(placeholder, Track, 4f);
            P.Shape(placeholder.transform, "Icon", RoadmapSpriteFactory.Camera, RoadmapTheme.TextSecondary, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(120, 120));
            var previewGo = P.UI("Preview", viewport.transform);
            P.Stretch(previewGo);
            var preview = previewGo.AddComponent<RawImage>();
            preview.raycastTarget = false;
            preview.enabled = false;
            ThemedGraphic.Exclude(previewGo);
            var camera = frame.gameObject.AddComponent<Learning.CameraInput.DeviceCameraController>();
            camera.Configure(preview, P.Rect(viewport));

            var target = data.FindProperty("targetLabel").objectReferenceValue as TMP_Text;
            if (target != null)
            {
                var bold = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(ArabicBoldFontPath);
                if (bold != null) target.font = bold;
                target.fontStyle = FontStyles.Normal;
                target.enableAutoSizing = true;
                target.fontSizeMin = 40;
                target.fontSizeMax = 90;
                target.alignment = TextAlignmentOptions.Center;
                P.SetAnchors(target.gameObject, new Vector2(0, 0), new Vector2(1, 1), new Vector2(190, 10), new Vector2(-30, -10));
                var caption = target.transform.parent.Find("Caption");
                if (caption != null) P.SetAnchors(caption.gameObject, new Vector2(0, 0), new Vector2(0, 1), new Vector2(30, 0), new Vector2(190, 0));
                var caption2 = caption != null ? caption.GetComponent<TMP_Text>() : null;
                if (caption2 != null) { caption2.alignment = TextAlignmentOptions.MidlineLeft; caption2.text = "Sign this:"; }
            }

            var retry = P.CreatePressableButton(area, "RetryButton", "Try again", RoadmapTheme.PillBackground, RoadmapTheme.LockedShadow, Color.white);
            P.Place(retry.gameObject, new Vector2(0.5f, 0), new Vector2(-165, 260), new Vector2(310, 120));
            var skip = P.CreatePressableButton(area, "SkipButton", "Skip (−1 heart)", RoadmapTheme.PillBackground, RoadmapTheme.LockedShadow, Color.white);
            P.Place(skip.gameObject, new Vector2(0.5f, 0), new Vector2(165, 260), new Vector2(310, 120));
            skip.gameObject.SetActive(false);
            return new Dictionary<string, object>
            {
                ["deviceCamera"] = camera, ["cameraPlaceholder"] = placeholder, ["retryButton"] = retry, ["skipButton"] = skip,
            };
        }
    }
}
