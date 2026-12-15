using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SawtakBeidak.Games;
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
        private const string OptionCardPrefabPath = PrefabFolder + "/SetupOptionCard.prefab";
        private const string TimerPrefabPath = PrefabFolder + "/GameTimer.prefab";
        private const float OptionCardHeight = 200f, OptionCardSpacing = 26f, OptionsTop = 240f;

        [MenuItem("Idak Sawtak/Fixes/Apply Mixed Sign Games (keeps your edits)", priority = 232)]
        public static void ApplyMixedSignGamesMenu()
        {
            const string title = "Apply Mixed Sign Games";
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog(title, "Exit Play mode first.", "OK"); return; }
            if (!File.Exists(ScenePathForFix)) { EditorUtility.DisplayDialog(title, "Games.unity not found. Run Idak Sawtak > Games > Build Games Scene.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string returnTo = SceneManager.GetActiveScene().path;
            var report = new StringBuilder();
            try
            {
                var scene = EditorSceneManager.OpenScene(ScenePathForFix, OpenSceneMode.Single);
                bool changed = UpgradeSignGames(scene, report);
                changed |= UpgradeMixedSignGames(scene, report);
                if (changed)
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
            report.AppendLine("\nTimers, pairs and answer choices: Assets/Resources/Games/SignGameSettings.asset.");
            Debug.Log("[Apply Mixed Sign Games]\n" + report);
            EditorUtility.DisplayDialog(title, report.ToString(), "OK");
        }

        internal static bool UpgradeMixedSignGames(Scene scene, StringBuilder report)
        {
            EnsureLoaded();
            var cardPrefab = P.EnsurePrefab(OptionCardPrefabPath, false, BuildOptionCardPrefab);
            var timerPrefab = P.EnsurePrefab(TimerPrefabPath, false, BuildTimerPrefab);
            var tilePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/MatchTile.prefab");
            var games = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<SignGameBase>(true)).ToList();
            bool changed = false;
            foreach (var game in games)
            {
                var data = new SerializedObject(game);
                var steps = new List<string>();
                var setup = data.FindProperty("setupPanel").objectReferenceValue as GameObject;
                if (setup != null && data.FindProperty("optionCards").arraySize == 0)
                {
                    BuildOptionCards(data, setup.transform, game, cardPrefab);
                    steps.Add(game is SpeedChallengeGame ? "Watch and Guess / See and Sign mode cards" : "Easy / Medium / Hard cards");
                }
                if (data.FindProperty("timer").objectReferenceValue == null)
                {
                    var timerView = AddTimer(data, game, timerPrefab);
                    if (timerView != null) { data.FindProperty("timer").objectReferenceValue = timerView; steps.Add("timer"); }
                }
                switch (game)
                {
                    case MatchSignsGame _ when data.FindProperty("leftTiles").arraySize < 5 && tilePrefab != null:
                        LayoutMatchColumns(data, tilePrefab, 5);
                        steps.Add("5 tile rows in editable columns");
                        break;
                    case MemoryGame _ when !InGrid(data):
                        LayoutMemoryGrid(data);
                        steps.Add("card grid (fits 3 to 8 pairs)");
                        break;
                    case SpeedChallengeGame _ when data.FindProperty("seeGroup").objectReferenceValue == null:
                        BuildSeeAndSign(data);
                        steps.Add("See and Sign camera");
                        break;
                }
                if (steps.Count == 0) continue;
                data.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(game);
                changed = true;
                report.AppendLine($"• {GamesHomeController.DisplayName(game.Game)}: {string.Join(", ", steps)}.");
            }
            if (!changed) report.AppendLine("• The mixed sign games are already set up. Nothing was changed.");
            return changed;
        }

        private static string NewIntro(GameId game)
        {
            switch (game)
            {
                case GameId.GuessTheSign: return "Sima signs a number, a letter or a health word. Pick what it means before time runs out!";
                case GameId.MatchTheSigns: return "Tap a sign card to watch Sima sign it, then tap its meaning. Numbers, letters and health signs!";
                case GameId.CameraChallenge: return "Sign the number, letter or health word you see to the camera.";
                case GameId.SpeedChallenge: return "Pick a mode, then get as many signs right as you can before time runs out!";
                case GameId.MemoryGame: return "Find each sign and its meaning: numbers, letters and health. Remember where the cards are!";
                default: return "";
            }
        }

        private static (string option, string title, string detail, Sprite icon)[] Options(SignGameBase game)
        {
            var s = SignGameSettings.Current;
            if (game is SpeedChallengeGame)
                return new[]
                {
                    (SpeedChallengeGame.WatchAndGuess, "Watch and Guess", $"{s.watchAndGuessSeconds} s · pick the meaning of Sima's signs", RoadmapSpriteFactory.Play),
                    (SpeedChallengeGame.SeeAndSign, "See and Sign", $"{s.seeAndSignSeconds} s · sign each target to the camera", RoadmapSpriteFactory.Camera),
                };
            string Detail(string d)
            {
                switch (game)
                {
                    case GuessSignGame _: var g = s.guessTheSign.Get(d); return $"{g.questionSeconds} s per question · {Mathf.Min(g.choices, 4)} choices";
                    case MatchSignsGame _: var m = s.matchTheSigns.Get(d); return $"{Mathf.Clamp(m.pairs, 2, 5)} pairs · {m.roundSeconds} s";
                    case MemoryGame _: var y = s.memoryGame.Get(d); return $"{Mathf.Clamp(y.pairs, 2, 8)} pairs · {y.roundSeconds} s";
                    default: return $"{s.CameraSeconds(d)} s per sign";
                }
            }
            return new[]
            {
                ("easy", "Easy", Detail("easy"), RoadmapSpriteFactory.Star),
                ("medium", "Medium", Detail("medium"), RoadmapSpriteFactory.Bolt),
                ("hard", "Hard", Detail("hard"), RoadmapSpriteFactory.Flame),
            };
        }

        private static void BuildOptionCards(SerializedObject data, Transform setup, SignGameBase game, GameObject prefab)
        {
            foreach (var name in new[] { "NumbersButton", "LettersButton", "ChooseLabel", "DifficultyLabel", "EasyButton", "MediumButton", "HardButton" })
            {
                var old = setup.Find(name);
                if (old != null) old.gameObject.SetActive(false);
            }

            var intro = setup.Find("IntroCard/Text")?.GetComponent<TMP_Text>();
            if (intro != null && intro.text == Intro(game.Game)) intro.text = NewIntro(game.Game);

            var options = Options(game);
            float height = options.Length * OptionCardHeight + (options.Length - 1) * OptionCardSpacing;
            var list = P.UI("Options", setup);
            P.SetAnchors(list, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -OptionsTop - height), new Vector2(-60, -OptionsTop));
            var layout = list.AddComponent<VerticalLayoutGroup>();
            layout.spacing = OptionCardSpacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.childAlignment = TextAnchor.UpperCenter;
            var intro2 = setup.Find("IntroCard");
            if (intro2 != null) list.transform.SetSiblingIndex(intro2.GetSiblingIndex() + 1);

            var cards = new Object[options.Length];
            for (int i = 0; i < options.Length; i++)
            {
                var (option, title, detail, icon) = options[i];
                var go = P.Instantiate(prefab, list.transform, title.Replace(" ", "") + "Card");
                var view = go.GetComponent<SetupOptionCardView>();
                var so = new SerializedObject(view);
                so.FindProperty("option").stringValue = option;
                so.ApplyModifiedPropertiesWithoutUndo();
                var titleLabel = go.transform.Find("Title")?.GetComponent<TMP_Text>();
                if (titleLabel != null) titleLabel.text = title;
                var detailLabel = go.transform.Find("Detail")?.GetComponent<TMP_Text>();
                if (detailLabel != null) detailLabel.text = detail;
                var iconImage = go.transform.Find("IconCircle/Icon")?.GetComponent<Image>();
                if (iconImage != null) iconImage.sprite = icon;
                var accessible = go.GetComponent<AccessibleLabel>();
                if (accessible != null) accessible.Text = title;
                P.RecordOverrides(go);
                cards[i] = view;
            }

            float below = OptionsTop + height + 30;
            var best = setup.Find("BestLabel");
            if (best != null) P.SetAnchors(best.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -below - 60), new Vector2(-60, -below));
            var status = setup.Find("StatusLabel");
            if (status != null) P.SetAnchors(status.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -below - 170), new Vector2(-60, -below - 80));
            Assign(data, new Dictionary<string, object> { ["optionCards"] = cards });
        }

        private static GameObject BuildOptionCardPrefab()
        {
            var root = P.UI("SetupOptionCard", null);
            P.Rect(root).sizeDelta = new Vector2(960, OptionCardHeight);
            var border = P.Card(root, 1.4f);
            border.raycastTarget = true;
            var element = root.AddComponent<LayoutElement>();
            element.preferredHeight = OptionCardHeight;
            element.minHeight = 150;

            var circle = P.Shape(root.transform, "IconCircle", P.circle, RoadmapTheme.CompletedFace, new Vector2(0, 0.5f), new Vector2(100, 0), new Vector2(124, 124));
            P.Shape(circle.transform, "Icon", RoadmapSpriteFactory.Star, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(66, 66));
            var title = P.Text(root.transform, "Title", "Easy", P.headingFont, 46, Color.white, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 0.52f), new Vector2(1, 1), new Vector2(190, 0), new Vector2(-90, -18));
            title.enableAutoSizing = true; title.fontSizeMin = 28; title.fontSizeMax = 46;
            var detail = P.Text(root.transform, "Detail", "20 s per question · 3 choices", P.bodyFont, 30, RoadmapTheme.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(detail.gameObject, new Vector2(0, 0.22f), new Vector2(1, 0.52f), new Vector2(190, 0), new Vector2(-90, -4));
            detail.enableAutoSizing = true; detail.fontSizeMin = 20; detail.fontSizeMax = 30;
            var best = P.Text(root.transform, "Best", "", P.bodyFont, 26, RoadmapTheme.StarOn, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            P.SetAnchors(best.gameObject, new Vector2(0, 0), new Vector2(1, 0.24f), new Vector2(190, 10), new Vector2(-90, 0));
            best.enableAutoSizing = true; best.fontSizeMin = 18; best.fontSizeMax = 26;
            ThemedGraphic.Exclude(best.gameObject);
            best.gameObject.SetActive(false);
            P.Shape(root.transform, "Chevron", P.chevron, RoadmapTheme.TextSecondary, new Vector2(1, 0.5f), new Vector2(-50, 0), new Vector2(40, 40));

            var button = root.AddComponent<Button>();
            button.targetGraphic = border;
            button.colors = P.TintColors();
            root.AddComponent<PressableButton>();
            root.AddComponent<AccessibleLabel>().Text = "Easy";
            var view = root.AddComponent<SetupOptionCardView>();
            P.Set(view, ("titleLabel", title), ("detailLabel", detail), ("bestLabel", best),
                  ("icon", circle.transform.Find("Icon").GetComponent<Image>()));
            return root;
        }

        private static GameObject BuildTimerPrefab()
        {
            var root = P.UI("GameTimer", null);
            P.Rect(root).sizeDelta = new Vector2(190, 76);
            P.AddSliced(root, P.WithAlpha(SecondaryShadow, 0.82f), 2.2f);
            var icon = P.Shape(root.transform, "Icon", RoadmapSpriteFactory.Clock, RoadmapTheme.StarOn, new Vector2(0, 0.5f), new Vector2(40, 4), new Vector2(42, 42));
            var label = P.Text(root.transform, "Label", "20 s", P.headingFont, 38, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.SetAnchors(label.gameObject, new Vector2(0, 0), new Vector2(1, 1), new Vector2(72, 10), new Vector2(-14, 0));
            label.enableAutoSizing = true; label.fontSizeMin = 24; label.fontSizeMax = 38;
            var track = P.UI("Track", root.transform);
            P.SetAnchors(track, new Vector2(0, 0), new Vector2(1, 0), new Vector2(16, 8), new Vector2(-16, 16));
            P.AddSliced(track, Track, 6f);
            var fillGo = P.UI("Fill", track.transform);
            P.Stretch(fillGo);
            var fill = P.AddImage(fillGo, P.rounded, RoadmapTheme.StarOn);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.fillAmount = 1f;
            var view = root.AddComponent<GameTimerView>();
            P.Set(view, ("label", label), ("fill", fill), ("tinted", new Object[] { icon }));
            return root;
        }

        private static GameTimerView AddTimer(SerializedObject data, SignGameBase game, GameObject prefab)
        {
            if (game is SpeedChallengeGame)
            {
                var label = data.FindProperty("timerLabel").objectReferenceValue as TMP_Text;
                var row = label != null ? label.transform.parent : null;
                if (row == null) return null;
                var view = row.gameObject.AddComponent<GameTimerView>();
                var icon = row.Find("Icon")?.GetComponent<Graphic>();
                P.Set(view, ("label", label), ("fill", data.FindProperty("timerFill").objectReferenceValue),
                      ("tinted", icon != null ? new Object[] { icon } : new Object[0]));
                return view;
            }
            Transform host = null;
            if (game is CameraChallengeGame)
            {
                var camera = data.FindProperty("deviceCamera").objectReferenceValue as Component;
                host = camera != null ? camera.transform : null;
            }
            else
            {
                var sima = data.FindProperty("simaView").objectReferenceValue as Component;
                host = sima != null ? sima.transform.parent : null;
            }
            if (host == null || prefab == null) return null;
            var go = P.Instantiate(prefab, host, "Timer");
            P.Place(go, new Vector2(0, 1), new Vector2(24 + 95, -24 - 38), new Vector2(190, 76));
            go.transform.SetAsLastSibling();
            P.RecordOverrides(go);
            return go.GetComponent<GameTimerView>();
        }

        private static void LayoutMatchColumns(SerializedObject data, GameObject tilePrefab, int rows)
        {
            var area = ((GameObject)data.FindProperty("playArea").objectReferenceValue).transform;
            const float top = 490f, tileHeight = 180f, spacing = 20f;
            float height = rows * tileHeight + (rows - 1) * spacing;
            for (int side = 0; side < 2; side++)
            {
                var column = P.UI(side == 0 ? "SignColumn" : "MeaningColumn", area);
                P.Place(column, new Vector2(0.5f, 1), new Vector2(side == 0 ? -240 : 240, -top - height / 2), new Vector2(450, height));
                var layout = column.AddComponent<VerticalLayoutGroup>();
                layout.spacing = spacing;
                layout.childControlWidth = true;
                layout.childControlHeight = true;
                layout.childForceExpandWidth = true;
                layout.childForceExpandHeight = false;
                layout.childAlignment = TextAnchor.UpperCenter;

                var property = data.FindProperty(side == 0 ? "leftTiles" : "rightTiles");
                var tiles = new List<Object>();
                for (int i = 0; i < property.arraySize; i++)
                    if (property.GetArrayElementAtIndex(i).objectReferenceValue is Component c) tiles.Add(c);
                while (tiles.Count < rows)
                {
                    var go = P.Instantiate(tilePrefab, column.transform, (side == 0 ? "SignTile" : "MeaningTile") + (tiles.Count + 1));
                    tiles.Add(go.GetComponent<MatchTileView>());
                }
                foreach (Component tile in tiles)
                {
                    tile.transform.SetParent(column.transform, false);
                    var element = tile.GetComponent<LayoutElement>() ?? tile.gameObject.AddComponent<LayoutElement>();
                    element.preferredHeight = tileHeight;
                    P.RecordOverrides(tile.gameObject);
                }
                Assign(data, new Dictionary<string, object> { [side == 0 ? "leftTiles" : "rightTiles"] = tiles.ToArray() });
            }
            var instruction = area.Find("Instruction");
            if (instruction != null)
                P.SetAnchors(instruction.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -top - height - 80), new Vector2(-60, -top - height - 20));
        }

        private static bool InGrid(SerializedObject data)
        {
            var cards = data.FindProperty("cards");
            if (cards.arraySize == 0) return true;
            var first = cards.GetArrayElementAtIndex(0).objectReferenceValue as Component;
            return first == null || first.transform.parent.GetComponent<GridLayoutGroup>() != null;
        }

        private static void LayoutMemoryGrid(SerializedObject data)
        {
            var area = ((GameObject)data.FindProperty("playArea").objectReferenceValue).transform;
            var grid = P.UI("CardGrid", area);
            P.SetAnchors(grid, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -470 - 1000), new Vector2(-40, -470));
            var layout = grid.AddComponent<GridLayoutGroup>();
            layout.cellSize = new Vector2(226, 230);
            layout.spacing = new Vector2(14, 20);
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = 4;
            layout.childAlignment = TextAnchor.UpperCenter;
            var cards = data.FindProperty("cards");
            for (int i = 0; i < cards.arraySize; i++)
                if (cards.GetArrayElementAtIndex(i).objectReferenceValue is Component card)
                {
                    card.transform.SetParent(grid.transform, false);
                    P.RecordOverrides(card.gameObject);
                }
        }

        private static void BuildSeeAndSign(SerializedObject data)
        {
            var area = ((GameObject)data.FindProperty("playArea").objectReferenceValue).transform;
            var group = P.UI("SeeAndSign", area);
            P.Stretch(group, 0, 0, 0, 110);

            var targetCard = TopCard(group.transform, "TargetCard", 0, 170);
            var caption = P.Text(targetCard.transform, "Caption", "Sign this:", P.bodyFont, 32, RoadmapTheme.TextSecondary, TextAlignmentOptions.MidlineLeft);
            P.SetAnchors(caption.gameObject, new Vector2(0, 0), new Vector2(0, 1), new Vector2(30, 0), new Vector2(230, 0));
            var target = P.Text(targetCard.transform, "Target", "7", AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(ArabicBoldFontPath) ?? P.headingFont,
                                90, Color.white, TextAlignmentOptions.Center);
            P.SetAnchors(target.gameObject, new Vector2(0, 0), new Vector2(1, 1), new Vector2(230, 10), new Vector2(-30, -10));
            target.enableAutoSizing = true; target.fontSizeMin = 40; target.fontSizeMax = 90;

            var frame = TopCard(group.transform, "CameraFrame", 190, 860);
            var viewport = P.UI("Viewport", frame.transform);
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
            var camera = frame.AddComponent<Learning.CameraInput.DeviceCameraController>();
            camera.Configure(preview, P.Rect(viewport));

            var status = Instruction(group.transform, "Status", "Show your hand to the camera", 1070);
            var skip = P.CreatePressableButton(group.transform, "SkipButton", "Skip", RoadmapTheme.PillBackground, RoadmapTheme.LockedShadow, Color.white);
            P.Place(skip.gameObject, new Vector2(0.5f, 0), new Vector2(0, 90), new Vector2(420, 120));
            group.SetActive(false);

            var watch = new List<Object>();
            foreach (var name in new[] { "SignCard", "Choices" })
            {
                var part = area.Find(name);
                if (part != null) watch.Add(part.gameObject);
            }
            Assign(data, new Dictionary<string, object>
            {
                ["seeGroup"] = group, ["seeTargetLabel"] = target, ["seeStatusLabel"] = status, ["seeCamera"] = camera,
                ["seeCameraPlaceholder"] = placeholder, ["seeSkipButton"] = skip, ["watchObjects"] = watch.ToArray(),
            });
        }
    }
}
