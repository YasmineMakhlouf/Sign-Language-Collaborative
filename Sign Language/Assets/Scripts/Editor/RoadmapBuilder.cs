using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

namespace SawtakBeidak.EditorTools
{
    public static class RoadmapBuilder
    {
        private const string ScenePath = "Assets/Scenes/Roadmap.unity";
        private const string PrefabFolder = "Assets/Prefabs/Roadmap";
        private const string DecorationFolder = PrefabFolder + "/Decorations";
        private const string FredokaPath = "Assets/Fonts/Fredoka-VariableFont_wdth,wght SDF.asset";
        private const string LogoPath = "Assets/Scripts/Logo/SignLanguageLogo.png";
        private const string Title = "Idak Sawtak";

        private const int UILayer = 5;
        private static readonly Vector2 ReferenceResolution = new Vector2(1080, 1920);
        private const float HeaderHeight = 250f;
        private const float NavHeight = 190f;

        private const float FirstNodeY = 400f;
        private const float NodeStep = 200f;
        private const float UnitGap = 150f;
        private const float ZigzagAmplitude = 150f;
        private const float ZigzagFrequency = 1.15f;
        private const float DecorationX = 395f;

        private static TMP_FontAsset headingFont, bodyFont;
        private static Sprite logo, rounded, circle, glow, triangle, star, play, lockIcon, trophy, flame, gem,
            pin, bag, people, home, gamepad, bars, gear, chevron, avatar;

        private sealed class Unit
        {
            public string Subtitle;
            public int Levels;
            public Sprite Icon;
            public string IconText;
            public bool Unlocked;
        }

        private sealed class Prefabs
        {
            public GameObject LevelNode, GoalNode, UnitCard, NavButton;
            public readonly Dictionary<string, GameObject> Decorations = new Dictionary<string, GameObject>();
        }

        [MenuItem("Idak Sawtak/Roadmap/Build Roadmap Scene", priority = 100)]
        public static void BuildScene() => Run(overwritePrefabs: false);

        [MenuItem("Idak Sawtak/Roadmap/Rebuild Roadmap Scene + Prefabs (Overwrite)", priority = 101)]
        public static void RebuildEverything()
        {
            if (!EditorUtility.DisplayDialog(Title,
                    "This regenerates Roadmap.unity AND every prefab in Assets/Prefabs/Roadmap.\n\n" +
                    "Manual edits to those prefabs and to the scene will be lost. " +
                    "Sprites in Assets/UI/Sprites/Roadmap are kept. Continue?", "Rebuild", "Cancel"))
                return;
            Run(overwritePrefabs: true);
        }

        [MenuItem("Idak Sawtak/Roadmap/Open Roadmap Scene", priority = 102)]
        public static void OpenScene()
        {
            if (!File.Exists(ScenePath))
            {
                EditorUtility.DisplayDialog(Title, "Roadmap.unity doesn't exist yet. Use Build Roadmap Scene first.", "OK");
                return;
            }
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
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
                    "Roadmap.unity already exists and will be regenerated (manual edits to the scene are lost).\n\n" +
                    "Prefabs in Assets/Prefabs/Roadmap are kept as they are.", "Regenerate", "Cancel"))
                return;

            string step = "loading assets";
            try
            {
                EditorUtility.DisplayProgressBar(Title, "Preparing sprites and fonts…", 0.1f);
                LoadAssets();

                step = "creating the scene";
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

                step = "creating prefabs";
                EditorUtility.DisplayProgressBar(Title, "Creating prefabs…", 0.35f);
                var prefabs = EnsurePrefabs(overwritePrefabs);

                step = "building the roadmap";
                EditorUtility.DisplayProgressBar(Title, "Building the roadmap…", 0.7f);
                BuildSceneContents(prefabs);

                step = "saving Roadmap.unity";
                EditorSceneManager.SaveScene(scene, ScenePath);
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

            bool poppins = headingFont != null && headingFont.name.IndexOf("Poppins", StringComparison.OrdinalIgnoreCase) >= 0;
            EditorUtility.DisplayDialog(Title,
                "Roadmap.unity is ready (Assets/Scenes). Press Play to test it.\n\n" +
                "It was NOT added to Build Settings, so Login / Sign Up / Splash stay disconnected from it.\n\n" +
                (poppins ? "Font: " + headingFont.name : "Font: Fredoka (no Poppins TMP font asset found in the project)."),
                "OK");
        }

        private static void LoadAssets()
        {
            headingFont = FindPoppins("SemiBold", "Bold", "Medium", "Regular") ?? AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FredokaPath);
            bodyFont = FindPoppins("Medium", "Regular", "SemiBold") ?? headingFont;
            if (headingFont == null) throw new InvalidOperationException("No font found (expected " + FredokaPath + ").");

            logo = AssetDatabase.LoadAssetAtPath<Sprite>(LogoPath);

            rounded = RoadmapSpriteFactory.RoundedRect;
            circle = RoadmapSpriteFactory.Circle;
            glow = RoadmapSpriteFactory.SoftGlow;
            triangle = RoadmapSpriteFactory.Triangle;
            star = RoadmapSpriteFactory.Star;
            play = RoadmapSpriteFactory.Play;
            lockIcon = RoadmapSpriteFactory.Lock;
            trophy = RoadmapSpriteFactory.Trophy;
            flame = RoadmapSpriteFactory.Flame;
            gem = RoadmapSpriteFactory.Gem;
            pin = RoadmapSpriteFactory.Pin;
            bag = RoadmapSpriteFactory.Bag;
            people = RoadmapSpriteFactory.People;
            home = RoadmapSpriteFactory.Home;
            gamepad = RoadmapSpriteFactory.Gamepad;
            bars = RoadmapSpriteFactory.BarChart;
            gear = RoadmapSpriteFactory.Gear;
            chevron = RoadmapSpriteFactory.ChevronRight;
            avatar = RoadmapSpriteFactory.Avatar;
        }

        private static TMP_FontAsset FindPoppins(params string[] preferredWeights)
        {
            var fonts = AssetDatabase.FindAssets("Poppins t:TMP_FontAsset")
                .Select(g => AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(f => f != null)
                .ToList();
            if (fonts.Count == 0) return null;
            foreach (var weight in preferredWeights)
            {
                var match = fonts.FirstOrDefault(f => f.name.IndexOf(weight, StringComparison.OrdinalIgnoreCase) >= 0);
                if (match != null) return match;
            }
            return fonts[0];
        }

        private static Prefabs EnsurePrefabs(bool overwrite)
        {
            RoadmapSpriteFactory.EnsureFolder(PrefabFolder);
            RoadmapSpriteFactory.EnsureFolder(DecorationFolder);

            var prefabs = new Prefabs
            {
                LevelNode = EnsurePrefab(PrefabFolder + "/LevelNode.prefab", overwrite, BuildLevelNode),
                GoalNode = EnsurePrefab(PrefabFolder + "/GoalNode.prefab", overwrite, BuildGoalNode),
                UnitCard = EnsurePrefab(PrefabFolder + "/UnitCard.prefab", overwrite, BuildUnitCard),
                NavButton = EnsurePrefab(PrefabFolder + "/NavButton.prefab", overwrite, BuildNavButton),
            };

            var decorations = new (string name, Func<GameObject> build)[]
            {
                ("Tree", BuildTree), ("House", BuildHouse), ("Shop", BuildShop), ("Streetlight", BuildStreetlight),
                ("Signpost", BuildSignpost), ("HelloSign", BuildHelloSign), ("Bush", BuildBush), ("Rock", BuildRock),
                ("GroundPatch", BuildGroundPatch),
            };
            foreach (var (name, build) in decorations)
                prefabs.Decorations[name] = EnsurePrefab($"{DecorationFolder}/{name}_Placeholder.prefab", overwrite, build);

            return prefabs;
        }

        private static GameObject EnsurePrefab(string path, bool overwrite, Func<GameObject> build)
        {
            if (!overwrite)
            {
                var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (existing != null) return existing;
            }
            var root = build();
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            if (prefab == null) throw new InvalidOperationException("Couldn't save prefab " + path);
            return prefab;
        }

        private static GameObject BuildLevelNode()
        {
            var root = UI("LevelNode", null);
            Rect(root).sizeDelta = new Vector2(160, 174);

            var glowImage = Shape(root.transform, "Glow", glow, WithAlpha(RoadmapTheme.CurrentGlow, 0.6f),
                new Vector2(0.5f, 1), new Vector2(0, -80), new Vector2(340, 340));
            var shadow = Shape(root.transform, "Shadow", circle, RoadmapTheme.CompletedShadow,
                new Vector2(0.5f, 0), new Vector2(0, 80), new Vector2(160, 160));
            var face = Shape(root.transform, "Face", circle, RoadmapTheme.CompletedFace,
                new Vector2(0.5f, 1), new Vector2(0, -80), new Vector2(160, 160));
            face.raycastTarget = true;

            Shape(face.transform, "Sheen", circle, new Color(1, 1, 1, 0.14f),
                new Vector2(0.5f, 1), new Vector2(0, -44), new Vector2(116, 60));
            var number = Text(face.transform, "Number", "1", headingFont, 76, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(number.gameObject);
            var playImage = Shape(face.transform, "PlayIcon", play, Color.white,
                new Vector2(0.5f, 0.5f), new Vector2(5, 0), new Vector2(78, 78));
            var lockImage = Shape(face.transform, "LockIcon", lockIcon, RoadmapTheme.LockedIcon,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(70, 70));

            var starsGroup = UI("Stars", root.transform);
            Place(starsGroup, new Vector2(0.5f, 0), new Vector2(0, -6), new Vector2(160, 60));
            var stars = new[]
            {
                Shape(starsGroup.transform, "Star1", star, RoadmapTheme.StarOn, new Vector2(0.5f, 0.5f), new Vector2(-46, -2), new Vector2(46, 46), 12),
                Shape(starsGroup.transform, "Star2", star, RoadmapTheme.StarOn, new Vector2(0.5f, 0.5f), new Vector2(0, 8), new Vector2(54, 54)),
                Shape(starsGroup.transform, "Star3", star, RoadmapTheme.StarOn, new Vector2(0.5f, 0.5f), new Vector2(46, -2), new Vector2(46, 46), -12),
            };

            var quizBadge = AddQuizBadge(face.transform, circle, trophy);

            var button = root.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = face;
            var pressable = root.AddComponent<PressableButton>();
            Set(pressable, ("face", face.rectTransform), ("pressDepth", 14f), ("disabledAlpha", 1f));

            var view = root.AddComponent<LevelNodeView>();
            Set(view,
                ("button", button), ("face", face), ("shadow", shadow), ("glow", glowImage),
                ("numberLabel", number), ("playIcon", playImage.gameObject), ("lockIcon", lockImage.gameObject),
                ("starsGroup", starsGroup), ("starImages", stars), ("quizBadge", quizBadge));
            view.Apply();
            return root;
        }

        internal static GameObject AddQuizBadge(Transform face, Sprite circleSprite, Sprite trophySprite)
        {
            var badge = new GameObject("QuizBadge", typeof(RectTransform)) { layer = UILayer };
            badge.transform.SetParent(face, false);
            var rect = (RectTransform)badge.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(-18f, -18f);
            rect.sizeDelta = new Vector2(66f, 66f);
            var ring = badge.AddComponent<Image>();
            ring.sprite = circleSprite;
            ring.color = RoadmapTheme.Gold;
            ring.raycastTarget = false;
            var icon = new GameObject("TrophyIcon", typeof(RectTransform)) { layer = UILayer };
            icon.transform.SetParent(badge.transform, false);
            var iconRect = (RectTransform)icon.transform;
            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.sizeDelta = new Vector2(42f, 42f);
            var iconImage = icon.AddComponent<Image>();
            iconImage.sprite = trophySprite;
            iconImage.color = Color.white;
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = false;
            badge.SetActive(false);
            return badge;
        }

        private static GameObject BuildGoalNode()
        {
            var root = UI("GoalNode", null);
            Rect(root).sizeDelta = new Vector2(190, 204);

            Shape(root.transform, "Glow", glow, WithAlpha(RoadmapTheme.CurrentGlow, 0.65f),
                new Vector2(0.5f, 1), new Vector2(0, -95), new Vector2(420, 420));
            Shape(root.transform, "Shadow", circle, RoadmapTheme.CompletedShadow,
                new Vector2(0.5f, 0), new Vector2(0, 95), new Vector2(190, 190));
            var face = Shape(root.transform, "Face", circle, RoadmapTheme.CurrentFace,
                new Vector2(0.5f, 1), new Vector2(0, -95), new Vector2(190, 190));
            face.raycastTarget = true;
            Shape(face.transform, "Ring", circle, WithAlpha(RoadmapTheme.Gold, 0.35f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(150, 150));
            Shape(face.transform, "TrophyIcon", trophy, RoadmapTheme.Gold,
                new Vector2(0.5f, 0.5f), new Vector2(0, 2), new Vector2(104, 104));
            return root;
        }

        private static GameObject BuildUnitCard()
        {
            var root = UI("UnitCard", null);
            Rect(root).sizeDelta = new Vector2(560, 170);
            var border = AddSliced(root, RoadmapTheme.CardBorder, 1.4f);
            border.raycastTarget = true;

            var fill = UI("Fill", root.transform);
            Stretch(fill, 4, 4, 4, 4);
            AddSliced(fill, RoadmapTheme.CardFill, 1.5f);

            var iconCircle = Shape(root.transform, "IconCircle", circle, RoadmapTheme.CardIconCircle,
                new Vector2(0, 0.5f), new Vector2(24 + 59, 0), new Vector2(118, 118));
            var iconImage = Shape(iconCircle.transform, "IconImage", people, Color.white,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(66, 66));
            var iconText = Text(iconCircle.transform, "IconText", "", headingFont, 44, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(iconText.gameObject);

            var title = Text(root.transform, "Title", "Unit 1", headingFont, 46, RoadmapTheme.TextPrimary,
                TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            SetAnchors(title.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(164, 2), new Vector2(-84, -22));
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.overflowMode = TextOverflowModes.Ellipsis;

            var subtitle = Text(root.transform, "Subtitle", "Numbers", bodyFont, 34, RoadmapTheme.TextSecondary,
                TextAlignmentOptions.TopLeft);
            SetAnchors(subtitle.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(164, 18), new Vector2(-84, -2));
            subtitle.textWrappingMode = TextWrappingModes.NoWrap;
            subtitle.enableAutoSizing = true;
            subtitle.fontSizeMin = 24;
            subtitle.fontSizeMax = 34;

            var lockImage = Shape(root.transform, "LockIcon", lockIcon, RoadmapTheme.TextSecondary,
                new Vector2(1, 0.5f), new Vector2(-50, 0), new Vector2(44, 44));
            var chevronImage = Shape(root.transform, "Chevron", chevron, Color.white,
                new Vector2(1, 0.5f), new Vector2(-50, 0), new Vector2(40, 40));

            var button = root.AddComponent<Button>();
            button.targetGraphic = border;
            button.colors = TintColors();

            var view = root.AddComponent<UnitCardView>();
            Set(view,
                ("button", button), ("titleLabel", title), ("subtitleLabel", subtitle),
                ("iconImage", iconImage), ("iconLabel", iconText),
                ("lockIcon", lockImage.gameObject), ("chevron", chevronImage.gameObject));
            view.Apply();
            return root;
        }

        private static GameObject BuildNavButton()
        {
            var root = UI("NavButton", null);
            Rect(root).sizeDelta = new Vector2(240, 160);
            var hit = root.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);

            var background = UI("SelectedBackground", root.transform);
            Place(background, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(210, 150));
            AddSliced(background, RoadmapTheme.NavSelectedBackground, 1.6f);

            var icon = Shape(root.transform, "Icon", home, RoadmapTheme.NavNormal,
                new Vector2(0.5f, 0.5f), new Vector2(0, 24), new Vector2(66, 66));
            var label = Text(root.transform, "Label", "Learn", bodyFont, 32, RoadmapTheme.NavNormal, TextAlignmentOptions.Center);
            Place(label.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0, -44), new Vector2(230, 44));

            root.AddComponent<LayoutElement>().flexibleWidth = 1;
            var button = root.AddComponent<Button>();
            button.targetGraphic = hit;
            button.transition = Selectable.Transition.None;

            var view = root.AddComponent<NavButtonView>();
            Set(view, ("iconImage", icon), ("labelText", label), ("selectedBackground", background), ("icon", home));
            view.Apply();
            return root;
        }

        private static GameObject Decoration(string name, Vector2 size, Action<Transform> draw)
        {
            var root = UI(name + "_Placeholder", null);
            var rt = Rect(root);
            rt.sizeDelta = size;
            rt.pivot = new Vector2(0.5f, 0);

            var spriteSlot = UI("Sprite", root.transform);
            Stretch(spriteSlot);
            var spriteImage = spriteSlot.AddComponent<Image>();
            spriteImage.raycastTarget = false;
            spriteImage.preserveAspect = true;
            spriteImage.enabled = false;

            var placeholder = UI("Placeholder", root.transform);
            Stretch(placeholder);
            draw(placeholder.transform);

            var view = root.AddComponent<DecorationView>();
            Set(view, ("spriteImage", spriteImage), ("placeholder", placeholder));
            return root;
        }

        private static GameObject BuildTree() => Decoration("Tree", new Vector2(240, 320), p =>
        {
            Part(p, "Trunk", rounded, Hex("#7A4E3D"), new Vector2(0, 62), new Vector2(34, 124), sliced: 4);
            Part(p, "CanopyLeft", circle, Hex("#2A5262"), new Vector2(-62, 152), new Vector2(140, 140));
            Part(p, "CanopyRight", circle, Hex("#2A5262"), new Vector2(62, 152), new Vector2(140, 140));
            Part(p, "CanopyTop", circle, Hex("#2E5D6C"), new Vector2(0, 205), new Vector2(200, 200));
            Part(p, "Highlight", circle, WithAlpha(Hex("#4B8796"), 0.6f), new Vector2(-32, 236), new Vector2(80, 80));
        });

        private static GameObject BuildHouse() => Decoration("House", new Vector2(300, 290), p =>
        {
            Part(p, "WindowGlowLeft", glow, WithAlpha(Hex("#FFC86B"), 0.35f), new Vector2(-62, 98), new Vector2(120, 120));
            Part(p, "WindowGlowRight", glow, WithAlpha(Hex("#FFC86B"), 0.35f), new Vector2(62, 98), new Vector2(120, 120));
            Part(p, "Body", rounded, Hex("#A0685A"), new Vector2(0, 82), new Vector2(232, 164), sliced: 3);
            Part(p, "Roof", triangle, Hex("#5B3F88"), new Vector2(0, 214), new Vector2(286, 128));
            Part(p, "Door", rounded, Hex("#5E3A36"), new Vector2(0, 42), new Vector2(50, 84), sliced: 4);
            Part(p, "WindowLeft", rounded, Hex("#FFC86B"), new Vector2(-62, 98), new Vector2(48, 48), sliced: 5);
            Part(p, "WindowRight", rounded, Hex("#FFC86B"), new Vector2(62, 98), new Vector2(48, 48), sliced: 5);
        });

        private static GameObject BuildShop() => Decoration("Shop", new Vector2(320, 270), p =>
        {
            Part(p, "WindowGlow", glow, WithAlpha(Hex("#FFC86B"), 0.35f), new Vector2(-62, 76), new Vector2(150, 120));
            Part(p, "Body", rounded, Hex("#B37766"), new Vector2(0, 86), new Vector2(256, 172), sliced: 3);
            Part(p, "RoofTrim", rounded, Hex("#6A4A8E"), new Vector2(0, 178), new Vector2(278, 28), sliced: 4);
            var awning = UI("Awning", p);
            Place(awning, new Vector2(0.5f, 0), new Vector2(0, 140), new Vector2(264, 56));
            for (int i = 0; i < 6; i++)
            {
                var stripe = Part(awning.transform, "Stripe" + (i + 1), rounded,
                    i % 2 == 0 ? Hex("#E86F7A") : Hex("#F6E3E6"), new Vector2(-110 + i * 44, 0), new Vector2(44, 56), sliced: 6);
                stripe.rectTransform.anchorMin = stripe.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            }
            Part(p, "Window", rounded, Hex("#FFC86B"), new Vector2(-62, 74), new Vector2(84, 62), sliced: 5);
            Part(p, "Door", rounded, Hex("#5E3A36"), new Vector2(58, 52), new Vector2(54, 100), sliced: 4);
        });

        private static GameObject BuildStreetlight() => Decoration("Streetlight", new Vector2(120, 300), p =>
        {
            Part(p, "LightGlow", glow, WithAlpha(Hex("#FFD27A"), 0.45f), new Vector2(0, 252), new Vector2(210, 210));
            Part(p, "Pole", rounded, Hex("#3B2E57"), new Vector2(0, 130), new Vector2(14, 250), sliced: 6);
            Part(p, "Lamp", rounded, Hex("#FFD27A"), new Vector2(0, 256), new Vector2(46, 42), sliced: 4);
            Part(p, "Base", rounded, Hex("#3B2E57"), new Vector2(0, 8), new Vector2(46, 16), sliced: 6);
        });

        private static GameObject BuildSignpost() => Decoration("Signpost", new Vector2(280, 340), p =>
        {
            Part(p, "Pole", rounded, Hex("#7A4E3D"), new Vector2(0, 150), new Vector2(24, 300), sliced: 5);
            SignBoard(p, "BoardPeople", "PEOPLE", new Vector2(20, 290), -4);
            SignBoard(p, "BoardPlaces", "PLACES", new Vector2(-12, 220), 3);
            SignBoard(p, "BoardDailyLife", "DAILY LIFE", new Vector2(14, 150), -3);
        });

        private static GameObject BuildHelloSign() => Decoration("HelloSign", new Vector2(200, 220), p =>
        {
            Part(p, "Pole", rounded, Hex("#7A4E3D"), new Vector2(0, 70), new Vector2(18, 140), sliced: 5);
            var board = Part(p, "Board", rounded, Hex("#D98A70"), new Vector2(0, 150), new Vector2(180, 90), 6, sliced: 3);
            var label = Text(board.transform, "Label", "Hello!", headingFont, 40, Hex("#5A2C28"), TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(label.gameObject);
        });

        private static GameObject BuildBush() => Decoration("Bush", new Vector2(220, 120), p =>
        {
            Part(p, "Left", circle, Hex("#2C5866"), new Vector2(-58, 46), new Vector2(96, 92));
            Part(p, "Right", circle, Hex("#2C5866"), new Vector2(70, 42), new Vector2(90, 84));
            Part(p, "Middle", circle, Hex("#356A78"), new Vector2(8, 58), new Vector2(124, 116));
        });

        private static GameObject BuildRock() => Decoration("Rock", new Vector2(160, 90), p =>
        {
            Part(p, "Body", circle, Hex("#5E4F7E"), new Vector2(0, 38), new Vector2(150, 76));
            Part(p, "Highlight", circle, WithAlpha(Hex("#7A6A9E"), 0.7f), new Vector2(-18, 52), new Vector2(70, 30));
        });

        private static GameObject BuildGroundPatch() => Decoration("GroundPatch", new Vector2(420, 130), p =>
        {
            Part(p, "Ground", circle, WithAlpha(Hex("#34245E"), 0.9f), new Vector2(0, 65), new Vector2(420, 130));
        });

        private static void SignBoard(Transform parent, string name, string text, Vector2 center, float rotation)
        {
            var board = Part(parent, name, rounded, Hex("#D98A70"), center, new Vector2(220, 62), rotation, sliced: 3);
            var label = Text(board.transform, "Label", text, headingFont, 30, Hex("#5A2C28"), TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(label.gameObject);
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

            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster))
            {
                layer = UILayer,
            };
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referencePixelsPerUnit = 100;

            var background = UI("Background", canvasGo.transform);
            Stretch(background);
            background.AddComponent<Image>().color = RoadmapTheme.Background;
            background.GetComponent<Image>().raycastTarget = false;

            var safeArea = UI("SafeArea", canvasGo.transform);
            Stretch(safeArea);
            safeArea.AddComponent<SafeAreaFitter>();

            var header = BuildHeader(safeArea.transform);
            var scroll = BuildScrollView(safeArea.transform, prefabs, out var content, out var levelNodes, out var unitCards);
            BuildBottomNavigation(safeArea.transform, prefabs);

            var controller = canvasGo.AddComponent<RoadmapController>();
            Set(controller, ("scrollRect", scroll), ("levelNodesRoot", Rect(levelNodes)), ("unitCardsRoot", Rect(unitCards)));
            _ = header;
            _ = content;
        }

        private static GameObject BuildHeader(Transform parent)
        {
            var header = UI("Header", parent);
            var rt = Rect(header);
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = new Vector2(0, HeaderHeight);
            rt.anchoredPosition = Vector2.zero;
            var bg = header.AddComponent<Image>();
            bg.color = RoadmapTheme.Background;

            var logoImage = Shape(header.transform, "Logo", logo, Color.white, new Vector2(0, 1), new Vector2(48 + 60, -36 - 60), new Vector2(120, 120));
            logoImage.preserveAspect = true;
            var title = Text(header.transform, "Title", "Sign\nLanguage", headingFont, 50, Color.white, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            SetTopLeft(title.gameObject, new Vector2(182, -32), new Vector2(360, 130));
            title.lineSpacing = -22;
            var tagline = Text(header.transform, "Tagline", "LEARN  •  PRACTICE  •  CONNECT", bodyFont, 24, RoadmapTheme.Accent, TextAlignmentOptions.TopLeft);
            SetTopLeft(tagline.gameObject, new Vector2(52, -178), new Vector2(560, 40));
            tagline.characterSpacing = 8;

            var streakLabel = StatPill(header.transform, "StreakCounter", new Vector2(-392, -64), new Vector2(160, 84), "12", pill =>
            {
                Shape(pill, "FlameIcon", flame, RoadmapTheme.Flame, new Vector2(0, 0.5f), new Vector2(46, 2), new Vector2(50, 50));
                Shape(pill, "FlameInner", flame, RoadmapTheme.FlameInner, new Vector2(0, 0.5f), new Vector2(46, -6), new Vector2(26, 26));
            });
            var gemsLabel = StatPill(header.transform, "GemsCounter", new Vector2(-196, -64), new Vector2(180, 84), "320", pill =>
            {
                Shape(pill, "GemIcon", gem, RoadmapTheme.Gem, new Vector2(0, 0.5f), new Vector2(48, 0), new Vector2(52, 52));
            });

            var avatarRoot = UI("AvatarButton", header.transform);
            SetTopRight(avatarRoot, new Vector2(-44, -40), new Vector2(132, 132));
            var ring = AddImage(avatarRoot, circle, RoadmapTheme.CardIconCircle);
            ring.raycastTarget = true;
            Shape(avatarRoot.transform, "Inner", circle, Hex("#F1E8FF"), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(116, 116));
            var avatarImage = Shape(avatarRoot.transform, "AvatarPlaceholder", avatar, RoadmapTheme.CompletedShadow, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(112, 112));
            var avatarButton = avatarRoot.AddComponent<Button>();
            avatarButton.targetGraphic = ring;
            avatarButton.colors = TintColors();

            var view = header.AddComponent<RoadmapHeaderView>();
            Set(view, ("streakLabel", streakLabel), ("gemsLabel", gemsLabel), ("avatarButton", avatarButton), ("avatarImage", avatarImage));
            view.Apply();
            return header;
        }

        private static TMP_Text StatPill(Transform parent, string name, Vector2 topRight, Vector2 size, string value, Action<Transform> drawIcon)
        {
            var pill = UI(name, parent);
            SetTopRight(pill, topRight, size);
            AddSliced(pill, RoadmapTheme.PillBackground, 1.2f);
            drawIcon(pill.transform);
            var label = Text(pill.transform, "Value", value, headingFont, 40, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            SetAnchors(label.gameObject, Vector2.zero, Vector2.one, new Vector2(84, 0), new Vector2(-12, 0));
            return label;
        }

        private static ScrollRect BuildScrollView(Transform parent, Prefabs prefabs,
            out GameObject content, out GameObject levelNodesRoot, out GameObject unitCardsRoot)
        {
            var scrollGo = UI("RoadmapScrollView", parent);
            Stretch(scrollGo, 0, NavHeight, 0, HeaderHeight);
            var scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.inertia = true;
            scroll.scrollSensitivity = 40;

            var viewport = UI("Viewport", scrollGo.transform);
            Stretch(viewport);
            viewport.AddComponent<RectMask2D>();
            viewport.AddComponent<Image>().color = new Color(0, 0, 0, 0);

            content = UI("Content", viewport.transform);
            var contentRt = Rect(content);
            contentRt.anchorMin = new Vector2(0, 0);
            contentRt.anchorMax = new Vector2(1, 0);
            contentRt.pivot = new Vector2(0.5f, 0);
            contentRt.anchoredPosition = Vector2.zero;

            scroll.viewport = Rect(viewport);
            scroll.content = contentRt;

            var units = new[]
            {
                new Unit { Subtitle = "Numbers", Levels = RoadmapLayoutRules.LevelsPerUnit[0], IconText = "123", Unlocked = true },
                new Unit { Subtitle = "Letters", Levels = RoadmapLayoutRules.LevelsPerUnit[1],
                           IconText = SawtakBeidak.Learning.InlineArabic.Fix("اب", SawtakBeidak.Games.ArabicShaper.Shape) },
                new Unit { Subtitle = "Health", Levels = RoadmapLayoutRules.LevelsPerUnit[2], Icon = RoadmapSpriteFactory.HealthCross },
                new Unit { Subtitle = "Places & Directions", Levels = RoadmapLayoutRules.LevelsPerUnit[3], Icon = pin },
            };
            var unit1Progress = new[] { (LevelNodeState.Completed, 3), (LevelNodeState.Completed, 3), (LevelNodeState.Completed, 2), (LevelNodeState.Current, 0) };

            var nodePositions = new List<Vector2>();
            var nodeUnit = new List<int>();
            int k = 0;
            for (int u = 0; u < units.Length; u++)
            for (int l = 0; l < units[u].Levels; l++, k++)
            {
                nodePositions.Add(new Vector2(ZigzagAmplitude * Mathf.Sin(k * ZigzagFrequency), FirstNodeY + k * NodeStep + u * UnitGap));
                nodeUnit.Add(u);
            }
            var goalPosition = new Vector2(0, nodePositions[nodePositions.Count - 1].y + 270);
            float contentHeight = goalPosition.y + 330;
            contentRt.sizeDelta = new Vector2(0, contentHeight);

            var ambience = Group(content.transform, "Ambience");
            var decorations = Group(content.transform, "Decorations");
            var road = Group(content.transform, "Road");
            unitCardsRoot = Group(content.transform, "UnitCards");
            levelNodesRoot = Group(content.transform, "LevelNodes");

            for (float y = 500; y < contentHeight; y += 1100)
            {
                Shape(ambience.transform, "Glow", glow, WithAlpha(RoadmapTheme.CompletedFace, 0.12f), new Vector2(0.5f, 0), new Vector2(-260, y), new Vector2(900, 900));
                Shape(ambience.transform, "Glow", glow, WithAlpha(RoadmapTheme.CurrentGlow, 0.08f), new Vector2(0.5f, 0), new Vector2(300, y + 550), new Vector2(800, 800));
            }

            var cardPositions = new List<(Vector2 pos, float side)>();
            int firstOfUnit = 0;
            for (int u = 0; u < units.Length; u++)
            {
                Vector2 pos;
                Vector2 size;
                float side = 0;
                if (u == 0)
                {
                    pos = new Vector2(0, 175);
                    size = new Vector2(900, 170);
                }
                else
                {
                    Vector2 before = nodePositions[firstOfUnit - 1];
                    Vector2 after = nodePositions[firstOfUnit];
                    side = RoadmapLayoutRules.CardSide(before.x, after.x);
                    pos = new Vector2(side * RoadmapLayoutRules.CardOffsetX, (before.y + after.y) * 0.5f);
                    size = new Vector2(RoadmapLayoutRules.CardWidth, RoadmapLayoutRules.CardHeight);
                    float dx = RoadmapLayoutRules.ClearanceShift(before, after, pos.x, pos.y, size.x, size.y);
                    nodePositions[firstOfUnit - 1] = before + new Vector2(dx, 0f);
                    nodePositions[firstOfUnit] = after + new Vector2(dx, 0f);
                }
                cardPositions.Add((pos, side));

                var card = Instantiate(prefabs.UnitCard, unitCardsRoot.transform, $"Unit{u + 1}Card");
                PlaceBottom(card, pos, size);
                var view = card.GetComponent<UnitCardView>();
                view.SetData(u + 1, $"Unit {u + 1}", units[u].Subtitle, units[u].Unlocked, units[u].Icon, units[u].IconText ?? "");
                RecordOverrides(card);
                firstOfUnit += units[u].Levels;
            }

            k = 0;
            for (int u = 0; u < units.Length; u++)
            for (int l = 0; l < units[u].Levels; l++, k++)
            {
                var node = Instantiate(prefabs.LevelNode, levelNodesRoot.transform, $"Unit{u + 1}_Level{l + 1}");
                PlaceBottom(node, nodePositions[k], new Vector2(160, 174));
                var state = LevelNodeState.Locked;
                int stars = 0;
                if (u == 0 && l < unit1Progress.Length) (state, stars) = unit1Progress[l];
                var nodeView = node.GetComponent<LevelNodeView>();
                nodeView.SetQuiz(RoadmapLayoutRules.LastLevelIsQuiz(u + 1) && l == units[u].Levels - 1);
                nodeView.SetData(u + 1, l + 1, state, stars);
                RecordOverrides(node);
            }
            var goal = Instantiate(prefabs.GoalNode, levelNodesRoot.transform, "Goal_Trophy");
            PlaceBottom(goal, goalPosition, new Vector2(190, 204));
            RecordOverrides(goal);

            BuildRoad(road, nodePositions, goalPosition);

            PlaceDecorations(decorations.transform, prefabs, nodePositions, cardPositions);

            return scroll;
        }

        private static void BuildRoad(GameObject road, List<Vector2> nodes, Vector2 goal)
        {
            var points = Group(road.transform, "Points");
            var allPoints = new List<Vector2> { new Vector2(nodes[0].x * 0.4f, 270) };
            allPoints.AddRange(nodes);
            allPoints.Add(goal);
            for (int i = 0; i < allPoints.Count; i++)
            {
                var point = UI($"RoadPoint_{i:00}", points.transform);
                PlaceBottom(point, allPoints[i], new Vector2(24, 24));
            }

            var path = road.AddComponent<RoadPath>();
            Set(path, ("pointsRoot", Rect(points)));

            Stroke(road.transform, "Edge", path, RoadmapTheme.RoadEdge, 132, dashed: false);
            Stroke(road.transform, "Surface", path, RoadmapTheme.RoadSurface, 112, dashed: false);
            Stroke(road.transform, "CenterDashes", path, WithAlpha(RoadmapTheme.RoadDashes, 0.8f), 9, dashed: true);
        }

        private static void Stroke(Transform parent, string name, RoadPath path, Color color, float width, bool dashed)
        {
            var go = UI(name, parent);
            Stretch(go);
            var stroke = go.AddComponent<RoadStroke>();
            stroke.color = color;
            stroke.raycastTarget = false;
            Set(stroke, ("path", path), ("width", width), ("dashed", dashed));
        }

        private static void PlaceDecorations(Transform parent, Prefabs prefabs, List<Vector2> nodes, List<(Vector2 pos, float side)> cards)
        {
            string[] cycle = { "Tree", "House", "Bush", "Streetlight", "Shop", "Tree", "Rock", "Tree", "House",
                               "Streetlight", "Bush", "Shop", "Tree", "Rock", "House", "Tree", "Bush" };

            for (int k = 0; k < nodes.Count; k++)
            {
                Vector2 node = nodes[k];
                float side = node.x >= 0 ? -1 : 1;
                if (cards.Any(c => c.side == side && Mathf.Abs(c.pos.y - node.y) < 240)) continue;

                string type = k == 1 ? "HelloSign" : k == 9 ? "Signpost" : cycle[k % cycle.Length];
                Vector2 basePos = new Vector2(side * DecorationX, node.y - 80);

                if (type == "House" || type == "Shop" || type == "Tree")
                    AddDecoration(parent, prefabs, "GroundPatch", $"Ground_{k:00}", basePos + new Vector2(0, -30), new Vector2(380, 118));

                AddDecoration(parent, prefabs, type, $"{type}_{k:00}", basePos, null);

                if (k % 3 == 2)
                    AddDecoration(parent, prefabs, k % 2 == 0 ? "Rock" : "Bush", $"Small_{k:00}",
                        new Vector2(side * 290, node.y - 150), new Vector2(130, 75));
            }
        }

        private static void AddDecoration(Transform parent, Prefabs prefabs, string type, string name, Vector2 pos, Vector2? size)
        {
            var go = Instantiate(prefabs.Decorations[type], parent, name);
            var rt = Rect(go);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0);
            rt.anchoredPosition = pos;
            if (size.HasValue)
            {
                float scale = size.Value.x / rt.sizeDelta.x;
                rt.localScale = new Vector3(scale, scale, 1);
            }
            RecordOverrides(go);
        }

        private static void BuildBottomNavigation(Transform parent, Prefabs prefabs)
        {
            var nav = UI("BottomNavigation", parent);
            var rt = Rect(nav);
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.sizeDelta = new Vector2(0, NavHeight);
            rt.anchoredPosition = Vector2.zero;

            var bg = UI("Background", nav.transform);
            Stretch(bg, 0, -60, 0, 0);
            AddSliced(bg, RoadmapTheme.BarBackground, 1.0f).raycastTarget = true;

            var buttons = UI("Buttons", nav.transform);
            Stretch(buttons);
            var layout = buttons.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 14, 16);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;

            var items = new (string label, Sprite icon)[] { ("Learn", home), ("Games", gamepad), ("Community", RoadmapSpriteFactory.Chat), ("Progress", bars), ("Profile", avatar) };
            var views = new NavButtonView[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                var button = Instantiate(prefabs.NavButton, buttons.transform, items[i].label + "Button");
                views[i] = button.GetComponent<NavButtonView>();
                Set(views[i], ("label", items[i].label), ("icon", items[i].icon), ("selected", i == 0));
                views[i].Apply();
                RecordOverrides(button);
            }

            var view = nav.AddComponent<BottomNavigationView>();
            Set(view, ("buttons", views), ("selectedIndex", 0));
        }

        private static GameObject UI(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = UILayer };
            if (parent != null) go.transform.SetParent(parent, false);
            return go;
        }

        private static RectTransform Rect(GameObject go) => (RectTransform)go.transform;

        private static GameObject Group(Transform parent, string name)
        {
            var go = UI(name, parent);
            Stretch(go);
            return go;
        }

        private static GameObject Instantiate(GameObject prefab, Transform parent, string name)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name;
            return go;
        }

        /// <summary>
        /// Script changes to a prefab instance (positions, texts, colors, active states) must be recorded as
        /// overrides, or Unity may drop them when the scene is saved.
        /// </summary>
        private static void RecordOverrides(GameObject instance)
        {
            foreach (var t in instance.GetComponentsInChildren<Transform>(true))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(t.gameObject);
                foreach (var component in t.GetComponents<Component>())
                    if (component != null) PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            }
        }

        private static void Stretch(GameObject go, float left = 0, float bottom = 0, float right = 0, float top = 0)
        {
            var rt = Rect(go);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        private static void SetAnchors(GameObject go, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            var rt = Rect(go);
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        private static void Place(GameObject go, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rt = Rect(go);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
        }

        private static void PlaceBottom(GameObject go, Vector2 position, Vector2 size)
        {
            var rt = Rect(go);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
        }

        private static void SetTopLeft(GameObject go, Vector2 position, Vector2 size)
        {
            var rt = Rect(go);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
        }

        private static void SetTopRight(GameObject go, Vector2 position, Vector2 size)
        {
            var rt = Rect(go);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
        }

        private static Image AddImage(GameObject go, Sprite sprite, Color color)
        {
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static Image AddSliced(GameObject go, Color color, float pixelsPerUnitMultiplier)
        {
            var image = AddImage(go, rounded, color);
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = pixelsPerUnitMultiplier;
            return image;
        }

        private static Image Shape(Transform parent, string name, Sprite sprite, Color color, Vector2 anchor,
            Vector2 position, Vector2 size, float rotation = 0)
        {
            var go = UI(name, parent);
            Place(go, anchor, position, size);
            go.transform.localEulerAngles = new Vector3(0, 0, rotation);
            var image = AddImage(go, sprite, color);
            image.preserveAspect = sprite != rounded && sprite != circle && sprite != glow && sprite != triangle;
            return image;
        }

        private static Image Part(Transform parent, string name, Sprite sprite, Color color, Vector2 center, Vector2 size,
            float rotation = 0, float sliced = 0)
        {
            var image = Shape(parent, name, sprite, color, new Vector2(0.5f, 0), center, size, rotation);
            if (sliced > 0)
            {
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = sliced;
            }
            return image;
        }

        private static TextMeshProUGUI Text(Transform parent, string name, string text, TMP_FontAsset font, float size,
            Color color, TextAlignmentOptions alignment, FontStyles style = FontStyles.Normal)
        {
            var go = UI(name, parent);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.font = font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.fontStyle = style;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static ColorBlock TintColors()
        {
            var colors = ColorBlock.defaultColorBlock;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.95f, 0.95f, 0.95f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
            colors.selectedColor = Color.white;
            colors.fadeDuration = 0.08f;
            return colors;
        }

        private static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        private static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }

        private static void Set(Object target, params (string name, object value)[] values)
        {
            var so = new SerializedObject(target);
            foreach (var (name, value) in values)
            {
                var prop = so.FindProperty(name);
                if (prop == null)
                {
                    Debug.LogError($"[RoadmapBuilder] Field '{name}' not found on {target.GetType().Name}.");
                    continue;
                }

                switch (value)
                {
                    case null: prop.objectReferenceValue = null; break;
                    case Object[] array:
                        prop.arraySize = array.Length;
                        for (int i = 0; i < array.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = array[i];
                        break;
                    case Object obj: prop.objectReferenceValue = obj; break;
                    case bool b: prop.boolValue = b; break;
                    case int i: prop.intValue = i; break;
                    case float f: prop.floatValue = f; break;
                    case string s: prop.stringValue = s; break;
                    case Color c: prop.colorValue = c; break;
                    case Enum e: prop.intValue = Convert.ToInt32(e); break;
                    default: throw new ArgumentException($"Unsupported value type for '{name}': {value.GetType()}");
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
