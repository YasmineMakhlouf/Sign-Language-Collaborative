using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SawtakBeidak.Profile;
using SawtakBeidak.Profile.UI;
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
    public static class ProfileBuilder
    {
        private const string Title = "Idak Sawtak";
        private const string ScenePath = "Assets/Scenes/Profile.unity";
        private const string RoadmapScenePath = "Assets/Scenes/Roadmap.unity";
        private const string PrefabFolder = "Assets/Prefabs/Profile";
        private const string NavButtonPrefabPath = "Assets/Prefabs/Roadmap/NavButton.prefab";
        private const string BushPrefabPath = "Assets/Prefabs/Roadmap/Decorations/Bush_Placeholder.prefab";
        private const string AvatarFolder = "Assets/Art/Avatars";
        private const string PlaceholderAvatarFolder = AvatarFolder + "/Placeholders";
        private const string CatalogPath = "Assets/Resources/AvatarCatalog.asset";
        private const string OldCatalogPath = AvatarFolder + "/AvatarCatalog.asset";
        private const string FredokaPath = "Assets/Fonts/Fredoka-VariableFont_wdth,wght SDF.asset";
        private const string LogoPath = "Assets/Scripts/Logo/SignLanguageLogo.png";

        private const int UILayer = 5;
        internal static readonly Vector2 ReferenceResolution = new Vector2(1080, 1920);
        private const float HeaderHeight = 250f;
        private const float NavHeight = 190f;
        private const float Side = 60f;

        internal static TMP_FontAsset headingFont, bodyFont;
        internal static Sprite logo, rounded, circle, glow, star, flame, gem, lockIcon, people, gear, chevron, avatarIcon,
            camera, pencil, gradCap, target, close, book, spinnerArc;

        internal sealed class Prefabs
        {
            public GameObject Avatar, StatItem, AchievementCard, AvatarOption, ToggleSwitch, NavButton, Bush;
        }

        [MenuItem("Idak Sawtak/Profile/Build Profile Scene", priority = 120)]
        public static void BuildScene() => Run(false);

        [MenuItem("Idak Sawtak/Profile/Rebuild Profile Scene + Prefabs (Overwrite)", priority = 121)]
        public static void RebuildEverything()
        {
            if (EditorUtility.DisplayDialog(Title,
                    "This regenerates Profile.unity AND every prefab in Assets/Prefabs/Profile (manual edits are lost).\n\n" +
                    "Avatars, the avatar catalog and the Roadmap scene are not touched. Continue?", "Rebuild", "Cancel"))
                Run(true);
        }

        [MenuItem("Idak Sawtak/Profile/Open Profile Scene", priority = 122)]
        public static void OpenScene()
        {
            if (!File.Exists(ScenePath))
                EditorUtility.DisplayDialog(Title, "Profile.unity doesn't exist yet. Use Build Profile Scene first.", "OK");
            else if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        [MenuItem("Idak Sawtak/Profile/Refresh Avatar Catalog", priority = 140)]
        public static void RefreshCatalogMenu()
        {
            var catalog = EnsureAvatarCatalog(refresh: true);
            var missing = MissingAvatarFiles();
            EditorUtility.DisplayDialog(Title,
                $"Avatar catalog updated: {catalog.Avatars.Count} avatar(s).\n{CatalogPath}\n\n" +
                (missing.Count == 0 ? "All requested avatars are present."
                    : "Still missing in Assets/Art/Avatars:\n" + string.Join("\n", missing)), "OK");
            Selection.activeObject = catalog;
        }

        [MenuItem("Idak Sawtak/Profile/Add Roadmap + Profile to Build Settings", priority = 141)]
        public static void RegisterScenesMenu()
        {
            RegisterScenes();
            EditorUtility.DisplayDialog(Title, "Scene list:\n\n" +
                string.Join("\n", EditorBuildSettings.scenes.Select((s, i) => $"{i}. {s.path}{(s.enabled ? "" : " (disabled)")}")), "OK");
        }

        internal static void Run(bool overwritePrefabs)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!overwritePrefabs && File.Exists(ScenePath) && !EditorUtility.DisplayDialog(Title,
                    "Profile.unity already exists and will be regenerated (manual scene edits are lost). Prefabs are kept.",
                    "Regenerate", "Cancel"))
                return;

            string step = "loading assets";
            try
            {
                EditorUtility.DisplayProgressBar(Title, "Preparing assets…", 0.1f);
                LoadAssets();

                step = "preparing avatars";
                var catalog = EnsureAvatarCatalog(refresh: false);

                step = "creating the scene";
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

                step = "creating prefabs";
                EditorUtility.DisplayProgressBar(Title, "Creating prefabs…", 0.35f);
                var prefabs = EnsurePrefabs(overwritePrefabs);

                step = "building the Profile screen";
                EditorUtility.DisplayProgressBar(Title, "Building the Profile screen…", 0.7f);
                catalog = AssetDatabase.LoadAssetAtPath<AvatarCatalog>(CatalogPath);
                if (catalog == null) throw new InvalidOperationException("Avatar catalog not found at " + CatalogPath);
                BuildSceneContents(prefabs, catalog);

                step = "saving Profile.unity";
                EditorSceneManager.SaveScene(scene, ScenePath);

                step = "updating Build Settings";
                RegisterScenes();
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

            EditorUtility.DisplayDialog(Title,
                "Profile.unity is ready and Roadmap + Profile are in Build Settings.\n\n" +
                "Login / Sign Up / Splash are unchanged (AppFlow.AuthOpensRoadmap is off).\n\n" +
                "Press Play in Profile.unity (or Roadmap.unity and tap Profile) to test.", "OK");
        }

        internal static void RegisterScenes()
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            foreach (var path in new[] { RoadmapScenePath, ScenePath })
            {
                if (!File.Exists(path)) continue;
                int index = scenes.FindIndex(s => s.path == path);
                if (index >= 0) scenes[index] = new EditorBuildSettingsScene(path, true);
                else scenes.Add(new EditorBuildSettingsScene(path, true));
            }
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
        }

        internal static void LoadAssets()
        {
            headingFont = FindPoppins("SemiBold", "Bold", "Medium", "Regular") ?? AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FredokaPath);
            bodyFont = FindPoppins("Medium", "Regular", "SemiBold") ?? headingFont;
            if (headingFont == null) throw new InvalidOperationException("No font found (expected " + FredokaPath + ").");

            logo = AssetDatabase.LoadAssetAtPath<Sprite>(LogoPath);
            rounded = RoadmapSpriteFactory.RoundedRect;
            circle = RoadmapSpriteFactory.Circle;
            glow = RoadmapSpriteFactory.SoftGlow;
            star = RoadmapSpriteFactory.Star;
            flame = RoadmapSpriteFactory.Flame;
            gem = RoadmapSpriteFactory.Gem;
            lockIcon = RoadmapSpriteFactory.Lock;
            people = RoadmapSpriteFactory.People;
            gear = RoadmapSpriteFactory.Gear;
            chevron = RoadmapSpriteFactory.ChevronRight;
            avatarIcon = RoadmapSpriteFactory.Avatar;
            camera = RoadmapSpriteFactory.Camera;
            pencil = RoadmapSpriteFactory.Pencil;
            gradCap = RoadmapSpriteFactory.GraduationCap;
            target = RoadmapSpriteFactory.Target;
            close = RoadmapSpriteFactory.Close;
            book = RoadmapSpriteFactory.Book;
            spinnerArc = RoadmapSpriteFactory.SpinnerArc;
        }

        internal static TMP_FontAsset FindPoppins(params string[] weights)
        {
            var fonts = AssetDatabase.FindAssets("Poppins t:TMP_FontAsset")
                .Select(g => AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(f => f != null).ToList();
            foreach (var w in weights)
            {
                var match = fonts.FirstOrDefault(f => f.name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
                if (match != null) return match;
            }
            return fonts.FirstOrDefault();
        }

        internal static AvatarCatalog EnsureAvatarCatalog(bool refresh)
        {
            RoadmapSpriteFactory.EnsureFolder(AvatarFolder);
            RoadmapSpriteFactory.EnsureFolder("Assets/Resources");

            if (AssetDatabase.LoadAssetAtPath<AvatarCatalog>(CatalogPath) == null &&
                AssetDatabase.LoadAssetAtPath<AvatarCatalog>(OldCatalogPath) != null)
            {
                string error = AssetDatabase.MoveAsset(OldCatalogPath, CatalogPath);
                if (!string.IsNullOrEmpty(error)) Debug.LogWarning("[ProfileBuilder] Couldn't move avatar catalog: " + error);
                refresh = true;
            }

            var catalog = AssetDatabase.LoadAssetAtPath<AvatarCatalog>(CatalogPath);
            bool created = catalog == null;
            if (created)
            {
                catalog = ScriptableObject.CreateInstance<AvatarCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }

            if (created || refresh)
            {
                var images = AssetDatabase.FindAssets("t:Sprite", new[] { AvatarFolder })
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .Where(p => !p.StartsWith(PlaceholderAvatarFolder, StringComparison.Ordinal))
                    .Distinct()
                    .ToList();

                var options = new List<AvatarCatalog.AvatarOption>();
                foreach (var (file, displayName) in AvatarCatalog.ExpectedAvatars)
                {
                    var path = images.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p).Equals(file, StringComparison.OrdinalIgnoreCase));
                    if (path == null) continue;
                    images.Remove(path);
                    AddOption(options, path, file, displayName);
                }
                foreach (var path in images.OrderBy(p => p))
                {
                    string id = Path.GetFileNameWithoutExtension(path);
                    AddOption(options, path, id, ObjectNames.NicifyVariableName(id.Replace("avatar_", "")));
                }

                catalog.SetAvatars(options);
                if (catalog.DefaultAvatar == null) catalog.SetDefaultAvatar(AssetDatabase.LoadAssetAtPath<Sprite>(LogoPath));
                EditorUtility.SetDirty(catalog);
                AssetDatabase.SaveAssets();
            }
            return catalog;
        }

        internal static void AddOption(List<AvatarCatalog.AvatarOption> options, string path, string id, string displayName)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite != null) options.Add(new AvatarCatalog.AvatarOption { id = id, displayName = displayName, sprite = sprite });
        }

        internal static List<string> MissingAvatarFiles()
        {
            var present = new HashSet<string>(AssetDatabase.FindAssets("t:Sprite", new[] { AvatarFolder })
                .Select(g => Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(g)).ToLowerInvariant()));
            return AvatarCatalog.ExpectedAvatars.Where(a => !present.Contains(a.file)).Select(a => a.file + ".png").ToList();
        }

        internal static Prefabs EnsurePrefabs(bool overwrite)
        {
            RoadmapSpriteFactory.EnsureFolder(PrefabFolder);
            var navButton = AssetDatabase.LoadAssetAtPath<GameObject>(NavButtonPrefabPath);
            if (navButton == null)
                throw new InvalidOperationException("NavButton prefab not found. Run Idak Sawtak > Roadmap > Build Roadmap Scene once first.");

            return new Prefabs
            {
                NavButton = navButton,
                Bush = AssetDatabase.LoadAssetAtPath<GameObject>(BushPrefabPath),
                Avatar = EnsurePrefab(PrefabFolder + "/Avatar.prefab", overwrite, BuildAvatarPrefab),
                StatItem = EnsurePrefab(PrefabFolder + "/StatItem.prefab", overwrite, BuildStatItemPrefab),
                AchievementCard = EnsurePrefab(PrefabFolder + "/AchievementCard.prefab", overwrite, BuildAchievementCardPrefab),
                AvatarOption = EnsurePrefab(PrefabFolder + "/AvatarOption.prefab", overwrite, BuildAvatarOptionPrefab),
                ToggleSwitch = EnsurePrefab(PrefabFolder + "/ToggleSwitch.prefab", overwrite, BuildToggleSwitchPrefab),
            };
        }

        internal static GameObject EnsurePrefab(string path, bool overwrite, Func<GameObject> build)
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

        internal static GameObject BuildAvatarPrefab()
        {
            var root = UI("Avatar", null);
            Rect(root).sizeDelta = new Vector2(300, 300);

            var ring = UI("Ring", root.transform);
            Stretch(ring);
            AddImage(ring, circle, RoadmapTheme.CardIconCircle);

            var inner = UI("Inner", root.transform);
            Stretch(inner, 10, 10, 10, 10);
            AddImage(inner, circle, Hex("#3A2860"));

            var mask = UI("Mask", root.transform);
            Stretch(mask, 12, 12, 12, 12);
            AddImage(mask, circle, Color.white);
            mask.AddComponent<Mask>().showMaskGraphic = false;

            var placeholder = UI("Placeholder", mask.transform);
            Stretch(placeholder, 20, 0, 20, 30);
            var placeholderImage = AddImage(placeholder, avatarIcon, RoadmapTheme.CardIconCircle);
            placeholderImage.preserveAspect = true;

            var image = UI("Image", mask.transform);
            Stretch(image);
            var avatarImage = AddImage(image, null, Color.white);
            avatarImage.enabled = false;

            var loading = UI("Loading", root.transform);
            Place(loading, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(90, 90));
            AddImage(loading, spinnerArc, Color.white);
            loading.AddComponent<Spinner>();
            loading.SetActive(false);

            var view = root.AddComponent<AvatarView>();
            Set(view, ("image", avatarImage), ("placeholder", placeholder), ("loadingIndicator", loading));
            return root;
        }

        internal static GameObject BuildStatItemPrefab()
        {
            var root = UI("StatItem", null);
            Rect(root).sizeDelta = new Vector2(280, 200);
            Shape(root.transform, "Icon", star, RoadmapTheme.StarOn, new Vector2(0.5f, 1), new Vector2(0, -42), new Vector2(64, 64));
            var value = Text(root.transform, "Value", "0", headingFont, 54, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            Place(value.gameObject, new Vector2(0.5f, 1), new Vector2(0, -112), new Vector2(270, 64));
            var caption = Text(root.transform, "Caption", "Caption", bodyFont, 30, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center);
            Place(caption.gameObject, new Vector2(0.5f, 1), new Vector2(0, -162), new Vector2(270, 40));

            var view = root.AddComponent<StatItemView>();
            Set(view, ("valueLabel", value), ("captionLabel", caption));
            return root;
        }

        internal static GameObject BuildAchievementCardPrefab()
        {
            var root = UI("AchievementCard", null);
            Rect(root).sizeDelta = new Vector2(210, 236);
            Card(root, 1.6f);
            var group = root.AddComponent<CanvasGroup>();

            var iconCircle = Shape(root.transform, "IconCircle", circle, RoadmapTheme.CompletedShadow, new Vector2(0.5f, 1), new Vector2(0, -78), new Vector2(110, 110));
            var icon = Shape(iconCircle.transform, "Icon", star, RoadmapTheme.StarOn, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(64, 64));
            var title = Text(root.transform, "Title", "Achievement", bodyFont, 28, Color.white, TextAlignmentOptions.Top, FontStyles.Bold);
            SetAnchors(title.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(10, 14), new Vector2(-10, 90));
            title.enableAutoSizing = true;
            title.fontSizeMin = 20;
            title.fontSizeMax = 28;

            root.AddComponent<LayoutElement>().flexibleWidth = 1;
            var view = root.AddComponent<AchievementCardView>();
            Set(view, ("iconCircle", iconCircle), ("icon", icon), ("title", title), ("canvasGroup", group));
            return root;
        }

        internal static GameObject BuildAvatarOptionPrefab()
        {
            var root = UI("AvatarOption", null);
            Rect(root).sizeDelta = new Vector2(190, 190);
            var hit = root.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);

            var ringGo = UI("SelectedRing", root.transform);
            Stretch(ringGo);
            AddImage(ringGo, circle, RoadmapTheme.CurrentGlow);
            ringGo.SetActive(false);

            var bg = UI("Background", root.transform);
            Stretch(bg, 10, 10, 10, 10);
            AddImage(bg, circle, Hex("#3A2860"));

            var mask = UI("Mask", root.transform);
            Stretch(mask, 14, 14, 14, 14);
            AddImage(mask, circle, Color.white);
            mask.AddComponent<Mask>().showMaskGraphic = false;
            var image = UI("Image", mask.transform);
            Stretch(image);
            var avatarImage = AddImage(image, null, Color.white);

            var button = root.AddComponent<Button>();
            button.targetGraphic = avatarImage;
            button.colors = TintColors();
            var view = root.AddComponent<AvatarOptionView>();
            Set(view, ("image", avatarImage), ("selectedRing", ringGo));
            return root;
        }

        internal static GameObject BuildToggleSwitchPrefab()
        {
            var root = UI("ToggleSwitch", null);
            Rect(root).sizeDelta = new Vector2(140, 76);
            var track = UI("Track", root.transform);
            Stretch(track);
            var trackImage = AddSliced(track, Hex("#4B3F66"), 1.26f);
            trackImage.raycastTarget = true;

            var knob = UI("Knob", root.transform);
            Place(knob, new Vector2(0.5f, 0.5f), new Vector2(-32, 0), new Vector2(62, 62));
            AddImage(knob, circle, Color.white);

            var toggle = root.AddComponent<Toggle>();
            toggle.transition = Selectable.Transition.None;
            toggle.targetGraphic = trackImage;
            toggle.isOn = false;
            var view = root.AddComponent<ToggleSwitch>();
            Set(view, ("track", trackImage), ("knob", Rect(knob)));
            return root;
        }

        internal static void BuildSceneContents(Prefabs prefabs, AvatarCatalog catalog)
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

            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)) { layer = UILayer };
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referencePixelsPerUnit = 100;

            var background = UI("Background", canvasGo.transform);
            Stretch(background);
            AddImage(background, null, RoadmapTheme.Background);
            var glows = UI("BackgroundGlows", canvasGo.transform);
            Stretch(glows);
            Shape(glows.transform, "GlowTop", glow, WithAlpha(RoadmapTheme.CompletedFace, 0.16f), new Vector2(0.3f, 0.8f), Vector2.zero, new Vector2(1100, 1100));
            Shape(glows.transform, "GlowBottom", glow, WithAlpha(RoadmapTheme.CurrentGlow, 0.10f), new Vector2(0.8f, 0.25f), Vector2.zero, new Vector2(1000, 1000));

            var safeArea = UI("SafeArea", canvasGo.transform);
            Stretch(safeArea);
            safeArea.AddComponent<SafeAreaFitter>();

            var refs = new Dictionary<string, object>();

            BuildDecorations(safeArea.transform, prefabs);
            BuildHeader(safeArea.transform, refs);
            BuildScrollContent(safeArea.transform, prefabs, refs);
            BuildStates(safeArea.transform, refs);
            BuildBottomNavigation(safeArea.transform, prefabs);
            BuildToast(safeArea.transform, refs);
            var editPanel = BuildEditPanel(safeArea.transform, prefabs);
            var avatarPanel = BuildAvatarPanel(safeArea.transform, prefabs, catalog);

            var controller = canvasGo.AddComponent<ProfileScreenController>();
            var values = refs.Select(pair => (pair.Key, pair.Value)).ToList();
            values.Add(("editPanel", editPanel));
            values.Add(("avatarPanel", avatarPanel));
            values.Add(("achievementCardPrefab", prefabs.AchievementCard.GetComponent<AchievementCardView>()));
            values.Add(("starIcon", star));
            values.Add(("flameIcon", flame));
            values.Add(("gemIcon", gem));
            values.Add(("lockIcon", lockIcon));
            Set(controller, values.ToArray());
        }

        internal static void BuildDecorations(Transform parent, Prefabs prefabs)
        {
            var decorations = UI("Decorations", parent);
            Stretch(decorations);
            if (prefabs.Bush == null) return;

            void Bush(string name, Vector2 anchor, Vector2 position, float scale)
            {
                var bush = Instantiate(prefabs.Bush, decorations.transform, name);
                var rt = Rect(bush);
                rt.anchorMin = rt.anchorMax = anchor;
                rt.anchoredPosition = position;
                rt.localScale = new Vector3(scale, scale, 1);
                RecordOverrides(bush);
            }

            Bush("Plant_BottomLeft", new Vector2(0, 0), new Vector2(70, NavHeight - 30), 1.3f);
            Bush("Plant_BottomLeftSmall", new Vector2(0, 0), new Vector2(210, NavHeight - 40), 0.7f);
            Bush("Plant_BottomRight", new Vector2(1, 0), new Vector2(-70, NavHeight - 30), 1.3f);
            Bush("Plant_BottomRightSmall", new Vector2(1, 0), new Vector2(-210, NavHeight - 40), 0.7f);
        }

        internal static void BuildHeader(Transform parent, Dictionary<string, object> refs)
        {
            var header = UI("Header", parent);
            var rt = Rect(header);
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = new Vector2(0, HeaderHeight);
            rt.anchoredPosition = Vector2.zero;
            AddImage(header, null, RoadmapTheme.Background).raycastTarget = true;

            var logoImage = Shape(header.transform, "Logo", logo, Color.white, new Vector2(0, 1), new Vector2(108, -96), new Vector2(120, 120));
            logoImage.preserveAspect = true;
            var title = Text(header.transform, "Title", "Sign\nLanguage", headingFont, 50, Color.white, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            TopLeft(title.gameObject, new Vector2(182, -32), new Vector2(360, 130));
            title.lineSpacing = -22;
            var tagline = Text(header.transform, "Tagline", "LEARN  •  PRACTICE  •  CONNECT", bodyFont, 24, RoadmapTheme.Accent, TextAlignmentOptions.TopLeft);
            TopLeft(tagline.gameObject, new Vector2(52, -178), new Vector2(560, 40));
            tagline.characterSpacing = 8;

            var pill = UI("StreakCounter", header.transform);
            TopRight(pill, new Vector2(-196, -64), new Vector2(160, 84));
            AddSliced(pill, RoadmapTheme.PillBackground, 1.2f);
            Shape(pill.transform, "FlameIcon", flame, RoadmapTheme.Flame, new Vector2(0, 0.5f), new Vector2(46, 2), new Vector2(50, 50));
            Shape(pill.transform, "FlameInner", flame, RoadmapTheme.FlameInner, new Vector2(0, 0.5f), new Vector2(46, -6), new Vector2(26, 26));
            var streak = Text(pill.transform, "Value", "–", headingFont, 40, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            SetAnchors(streak.gameObject, Vector2.zero, Vector2.one, new Vector2(84, 0), new Vector2(-12, 0));

            var settings = UI("SettingsButton", header.transform);
            TopRight(settings, new Vector2(-44, -50), new Vector2(110, 110));
            var ring = AddImage(settings, circle, RoadmapTheme.CardBorder);
            ring.raycastTarget = true;
            Shape(settings.transform, "Inner", circle, RoadmapTheme.PillBackground, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(102, 102));
            Shape(settings.transform, "GearIcon", gear, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(58, 58));
            var settingsButton = settings.AddComponent<Button>();
            settingsButton.targetGraphic = ring;
            settingsButton.colors = TintColors();

            refs["headerStreakLabel"] = streak;
            refs["settingsButton"] = settingsButton;
        }

        internal static void BuildScrollContent(Transform parent, Prefabs prefabs, Dictionary<string, object> refs)
        {
            var (scrollGo, content) = ScrollView(parent, "ProfileScrollView", 0, NavHeight, 0, HeaderHeight);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset((int)Side, (int)Side, 90, 230);
            layout.spacing = 30;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            refs["contentRoot"] = scrollGo;

            var banner = Block(content, "PreviewBanner", 70);
            AddSliced(banner, WithAlpha(Hex("#8A6A1F"), 0.9f), 1.6f);
            var bannerText = Text(banner.transform, "Label", "PREVIEW DATA · not signed in (Editor only)", bodyFont, 28, Hex("#FFE7A8"), TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(bannerText.gameObject);
            banner.SetActive(false);
            refs["previewBanner"] = banner;

            var profileCard = Block(content, "ProfileCard", 330);
            Shape(profileCard.transform, "AvatarGlow", glow, WithAlpha(RoadmapTheme.CurrentGlow, 0.45f), new Vector2(0, 0.5f), new Vector2(150, 0), new Vector2(480, 480));
            var avatar = Instantiate(prefabs.Avatar, profileCard.transform, "Avatar");
            var avatarRt = Rect(avatar);
            avatarRt.anchorMin = avatarRt.anchorMax = new Vector2(0, 0.5f);
            avatarRt.pivot = new Vector2(0, 0.5f);
            avatarRt.anchoredPosition = Vector2.zero;
            avatarRt.sizeDelta = new Vector2(300, 300);
            RecordOverrides(avatar);

            var cameraButton = UI("ChangeAvatarButton", profileCard.transform);
            Place(cameraButton, new Vector2(0, 0.5f), new Vector2(252, -104), new Vector2(92, 92));
            var cameraRing = AddImage(cameraButton, circle, Hex("#2A1B45"));
            cameraRing.raycastTarget = true;
            Shape(cameraButton.transform, "Fill", circle, RoadmapTheme.CompletedFace, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(80, 80));
            Shape(cameraButton.transform, "CameraIcon", camera, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(46, 46));
            var cameraBtn = cameraButton.AddComponent<Button>();
            cameraBtn.targetGraphic = cameraRing;
            cameraBtn.colors = TintColors();

            var displayName = Text(profileCard.transform, "DisplayName", "Display Name", headingFont, 64, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            TopLeft(displayName.gameObject, new Vector2(340, -36), new Vector2(300, 84));
            displayName.enableAutoSizing = true;
            displayName.fontSizeMin = 34;
            displayName.fontSizeMax = 64;
            displayName.textWrappingMode = TextWrappingModes.NoWrap;
            displayName.overflowMode = TextOverflowModes.Ellipsis;

            var username = Text(profileCard.transform, "Username", "@username", bodyFont, 40, RoadmapTheme.TextSecondary, TextAlignmentOptions.MidlineLeft);
            TopLeft(username.gameObject, new Vector2(340, -122), new Vector2(560, 56));
            username.textWrappingMode = TextWrappingModes.NoWrap;
            username.overflowMode = TextOverflowModes.Ellipsis;

            var roleBadge = UI("RoleBadge", profileCard.transform);
            TopLeft(roleBadge, new Vector2(340, -196), new Vector2(240, 78));
            AddSliced(roleBadge, RoadmapTheme.PillBackground, 1.3f);
            Shape(roleBadge.transform, "Icon", gradCap, RoadmapTheme.Accent, new Vector2(0, 0.5f), new Vector2(46, 0), new Vector2(50, 50));
            var role = Text(roleBadge.transform, "Label", "Learner", bodyFont, 34, Color.white, TextAlignmentOptions.MidlineLeft);
            SetAnchors(role.gameObject, Vector2.zero, Vector2.one, new Vector2(84, 0), new Vector2(-12, 0));

            var editButton = OutlinePillButton(profileCard.transform, "EditProfileButton", "Edit Profile", pencil);
            TopRight(editButton.gameObject, new Vector2(0, -36), new Vector2(300, 96));

            refs["avatarView"] = avatar.GetComponent<AvatarView>();
            refs["changeAvatarButton"] = cameraBtn;
            refs["displayNameLabel"] = displayName;
            refs["usernameLabel"] = username;
            refs["roleLabel"] = role;
            refs["editProfileButton"] = editButton;

            var bioCard = Block(content, "BioCard", 130);
            Card(bioCard, 1.4f);
            var bio = Text(bioCard.transform, "Bio", "Your bio appears here.", bodyFont, 36, Color.white, TextAlignmentOptions.MidlineLeft);
            SetAnchors(bio.gameObject, Vector2.zero, Vector2.one, new Vector2(40, 10), new Vector2(-110, -10));
            bio.enableAutoSizing = true;
            bio.fontSizeMin = 24;
            bio.fontSizeMax = 36;
            var bioEdit = IconButton(bioCard.transform, "EditBioButton", pencil, RoadmapTheme.Accent, 44);
            Place(bioEdit.gameObject, new Vector2(1, 0.5f), new Vector2(-60, 0), new Vector2(84, 84));
            refs["bioCard"] = bioCard;
            refs["bioLabel"] = bio;
            refs["editBioButton"] = bioEdit;

            var statsCard = Block(content, "StatsCard", 230);
            Card(statsCard, 1.4f);
            var streakStat = StatItem(statsCard.transform, prefabs, "StreakStat", 1f / 6f, flame, RoadmapTheme.Flame, "Day Streak");
            var xpStat = StatItem(statsCard.transform, prefabs, "XpStat", 0.5f, star, RoadmapTheme.StarOn, "XP");
            var lessonsStat = StatItem(statsCard.transform, prefabs, "LessonsStat", 5f / 6f, book, RoadmapTheme.Accent, "Lessons");
            Divider(statsCard.transform, 1f / 3f);
            Divider(statsCard.transform, 2f / 3f);
            refs["streakStat"] = streakStat;
            refs["xpStat"] = xpStat;
            refs["lessonsStat"] = lessonsStat;

            var progressTitle = Block(content, "MyProgressTitle", 70);
            var progressHeading = Text(progressTitle.transform, "Label", "My Progress", headingFont, 52, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            Stretch(progressHeading.gameObject);

            var progressCard = Block(content, "ProgressCard", 170);
            var progressBorder = Card(progressCard, 1.4f);
            var progressButton = progressCard.AddComponent<Button>();
            progressButton.targetGraphic = progressBorder;
            progressButton.colors = TintColors();
            progressBorder.raycastTarget = true;
            Shape(progressCard.transform, "TargetIcon", target, RoadmapTheme.CardIconCircle, new Vector2(0, 0.5f), new Vector2(90, 0), new Vector2(104, 104));
            var unitsTitle = Text(progressCard.transform, "Title", "Units Completed", bodyFont, 38, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            SetAnchors(unitsTitle.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(178, -80), new Vector2(-240, -24));
            var unitsCount = Text(progressCard.transform, "Count", "0 / 0", headingFont, 38, Color.white, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            SetAnchors(unitsCount.gameObject, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-240, -80), new Vector2(-96, -24));
            var track = UI("ProgressBar", progressCard.transform);
            SetAnchors(track, new Vector2(0, 0), new Vector2(1, 0), new Vector2(178, 36), new Vector2(-96, 66));
            AddSliced(track, Hex("#4A3A6E"), 3f);
            var fill = UI("Fill", track.transform);
            Stretch(fill);
            AddSliced(fill, RoadmapTheme.CardIconCircle, 3f);
            var bar = track.AddComponent<ProgressBarView>();
            Set(bar, ("fill", Rect(fill)));
            Shape(progressCard.transform, "Chevron", chevron, Color.white, new Vector2(1, 0.5f), new Vector2(-48, 0), new Vector2(40, 40));
            refs["progressTitleLabel"] = unitsTitle;
            refs["unitsCountLabel"] = unitsCount;
            refs["unitsProgressBar"] = bar;
            refs["progressDetailsButton"] = progressButton;

            var achievementsHeader = Block(content, "AchievementsHeader", 70);
            var achievementsTitle = Text(achievementsHeader.transform, "Label", "Achievements", headingFont, 52, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            Stretch(achievementsTitle.gameObject);
            var viewAll = Text(achievementsHeader.transform, "ViewAllButton", "View All", bodyFont, 36, RoadmapTheme.Accent, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            SetAnchors(viewAll.gameObject, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-220, 0), Vector2.zero);
            viewAll.raycastTarget = true;
            var viewAllButton = viewAll.gameObject.AddComponent<Button>();
            viewAllButton.targetGraphic = viewAll;
            viewAllButton.colors = TintColors();

            var achievementsSection = Block(content, "AchievementsSection", 240);
            var row = UI("AchievementsRow", achievementsSection.transform);
            Stretch(row);
            var rowLayout = row.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 24;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = false;
            rowLayout.childForceExpandHeight = true;
            rowLayout.childAlignment = TextAnchor.MiddleLeft;
            AddSampleCard(row.transform, prefabs, "Sample_FirstLesson", "First Lesson", star, RoadmapTheme.StarOn, true);
            AddSampleCard(row.transform, prefabs, "Sample_7DayStreak", "7-Day Streak", flame, RoadmapTheme.Flame, true);
            AddSampleCard(row.transform, prefabs, "Sample_100XP", "100 XP", gem, RoadmapTheme.Gem, true);
            AddSampleCard(row.transform, prefabs, "Sample_ComingSoon", "Coming Soon", lockIcon, Color.white, false);
            var empty = Text(achievementsSection.transform, "EmptyLabel", "No achievements yet.", bodyFont, 32, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center);
            Stretch(empty.gameObject);
            empty.gameObject.SetActive(false);
            refs["achievementsRow"] = Rect(row);
            refs["achievementsEmptyLabel"] = empty;
            refs["viewAllButton"] = viewAllButton;

            var notice = Block(content, "OtherProfileNotice", 130);
            Card(notice, 1.4f);
            var noticeText = Text(notice.transform, "Label", "Progress and achievements are private.", bodyFont, 32, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center);
            Stretch(noticeText.gameObject, 30, 0, 30, 0);
            notice.SetActive(false);
            refs["otherProfileNotice"] = notice;

            refs["ownProfileOnly"] = new GameObject[] { statsCard, progressTitle, progressCard, achievementsHeader, achievementsSection };
        }

        internal static void BuildStates(Transform parent, Dictionary<string, object> refs)
        {
            var states = UI("States", parent);
            Stretch(states, 0, NavHeight, 0, HeaderHeight);

            var loading = UI("LoadingState", states.transform);
            Stretch(loading);
            var spinner = Shape(loading.transform, "Spinner", spinnerArc, RoadmapTheme.CardIconCircle, new Vector2(0.5f, 0.5f), new Vector2(0, 60), new Vector2(120, 120));
            spinner.gameObject.AddComponent<Spinner>();
            var loadingText = Text(loading.transform, "Label", "Loading profile…", bodyFont, 36, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center);
            Place(loadingText.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0, -60), new Vector2(800, 60));

            var error = UI("ErrorState", states.transform);
            Stretch(error);
            var errorText = Text(error.transform, "Message", "Couldn't load the profile.", bodyFont, 36, Color.white, TextAlignmentOptions.Center);
            Place(errorText.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0, 80), new Vector2(860, 160));
            var retry = CreatePressableButton(error.transform, "RetryButton", "Try Again", RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            Place(retry.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0, -80), new Vector2(460, 150));
            error.SetActive(false);

            var signedOut = UI("SignedOutState", states.transform);
            Stretch(signedOut);
            Shape(signedOut.transform, "Icon", avatarIcon, RoadmapTheme.CardIconCircle, new Vector2(0.5f, 0.5f), new Vector2(0, 120), new Vector2(160, 160));
            var signedOutText = Text(signedOut.transform, "Message", "Please log in to see your profile.", bodyFont, 36, Color.white, TextAlignmentOptions.Center);
            Place(signedOutText.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0, -40), new Vector2(860, 140));
            signedOut.SetActive(false);

            refs["loadingState"] = loading;
            refs["errorState"] = error;
            refs["errorLabel"] = errorText;
            refs["retryButton"] = retry;
            refs["signedOutState"] = signedOut;
            refs["signedOutLabel"] = signedOutText;
        }

        internal static void BuildBottomNavigation(Transform parent, Prefabs prefabs)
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
            AddSliced(bg, RoadmapTheme.BarBackground, 1f).raycastTarget = true;

            var buttons = UI("Buttons", nav.transform);
            Stretch(buttons);
            var layout = buttons.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 14, 16);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;

            var items = new (string label, Sprite icon)[]
            {
                ("Learn", RoadmapSpriteFactory.Home), ("Games", RoadmapSpriteFactory.Gamepad), ("Community", RoadmapSpriteFactory.Chat),
                ("Progress", RoadmapSpriteFactory.BarChart), ("Profile", avatarIcon),
            };
            var views = new NavButtonView[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                var button = Instantiate(prefabs.NavButton, buttons.transform, items[i].label + "Button");
                views[i] = button.GetComponent<NavButtonView>();
                Set(views[i], ("label", items[i].label), ("icon", items[i].icon), ("selected", i == 4));
                views[i].Apply();
                RecordOverrides(button);
            }

            var view = nav.AddComponent<BottomNavigationView>();
            Set(view, ("buttons", views), ("selectedIndex", 4));
        }

        internal static void BuildToast(Transform parent, Dictionary<string, object> refs)
        {
            var toast = UI("Toast", parent);
            Place(toast, new Vector2(0.5f, 0), new Vector2(0, NavHeight + 80), new Vector2(900, 100));
            var bg = AddSliced(toast, Hex("#4A3480"), 1.4f);
            var group = toast.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            var label = Text(toast.transform, "Label", "", bodyFont, 32, Color.white, TextAlignmentOptions.Center);
            Stretch(label.gameObject, 30, 0, 30, 0);
            var view = toast.AddComponent<ToastView>();
            Set(view, ("group", group), ("background", bg), ("label", label));
            refs["toast"] = view;
        }

        internal static EditProfilePanel BuildEditPanel(Transform parent, Prefabs prefabs)
        {
            var (panel, card) = Modal(parent, "EditProfilePanel", "Edit Profile", out var closeButton);
            var (_, content) = ScrollView(card.transform, "Body", 0, 220, 0, 130);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(48, 48, 10, 40);
            layout.spacing = 26;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var avatarRow = Block(content, "AvatarRow", 170);
            var avatar = Instantiate(prefabs.Avatar, avatarRow.transform, "AvatarPreview");
            var avatarRt = Rect(avatar);
            avatarRt.anchorMin = avatarRt.anchorMax = avatarRt.pivot = new Vector2(0, 0.5f);
            avatarRt.anchoredPosition = Vector2.zero;
            avatarRt.sizeDelta = new Vector2(160, 160);
            RecordOverrides(avatar);
            var changeAvatar = OutlinePillButton(avatarRow.transform, "ChangeAvatarButton", "Change Avatar", camera);
            Place(changeAvatar.gameObject, new Vector2(0, 0.5f), new Vector2(200 + 170, 0), new Vector2(340, 96));

            var displayName = CreateFormField(content, "DisplayName", "Display Name", "Your name", 50, multiline: false);
            var username = CreateFormField(content, "Username", "Username", "e.g. lina_sb", 20, multiline: false);
            Hint(content, "UsernameHint", "3–20 lowercase letters, numbers or underscores. Must be unique.");
            var bio = CreateFormField(content, "Bio", "Bio", "Tell others a little about yourself", 0, multiline: true);
            var counter = Hint(content, "BioCounter", "0/160");
            counter.alignment = TextAlignmentOptions.MidlineRight;

            var ageLabel = Block(content, "AgeGroupLabel", 50);
            Stretch(Text(ageLabel.transform, "Label", "Age Group", bodyFont, 38, RoadmapTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold).gameObject);
            var ageRow = Block(content, "AgeGroupRow", 90);
            var group = ageRow.AddComponent<ToggleGroup>();
            group.allowSwitchOff = true;
            var teen = Chip(ageRow.transform, "AgeTeen", "13–17", ProfileValidator.AgeGroupTeen, group, 0);
            var adult = Chip(ageRow.transform, "AgeAdult", "18+", ProfileValidator.AgeGroupAdult, group, 250);

            var publicRow = Block(content, "PublicRow", 110);
            var publicTitle = Text(publicRow.transform, "Title", "Private Account", bodyFont, 38, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            SetAnchors(publicTitle.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), Vector2.zero, new Vector2(-180, 0));
            var publicSub = Text(publicRow.transform, "Subtitle", "On: only friends see your bio and lists", bodyFont, 28, RoadmapTheme.TextSecondary, TextAlignmentOptions.TopLeft);
            SetAnchors(publicSub.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), Vector2.zero, new Vector2(-180, 0));
            var publicSwitch = Instantiate(prefabs.ToggleSwitch, publicRow.transform, "PublicSwitch");
            Place(publicSwitch, new Vector2(1, 0.5f), new Vector2(-70, 0), new Vector2(140, 76));
            RecordOverrides(publicSwitch);
            publicRow.SetActive(false);

            var status = Text(card.transform, "Status", "", bodyFont, 30, RoadmapTheme.Accent, TextAlignmentOptions.Center);
            SetAnchors(status.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(40, 176), new Vector2(-40, 220));
            status.gameObject.SetActive(false);

            var (save, cancel) = Footer(card.transform, "Save");

            var view = panel.AddComponent<EditProfilePanel>();
            Set(view,
                ("displayNameField", displayName), ("usernameField", username), ("bioField", bio), ("bioCounter", counter),
                ("ageTeenChip", teen), ("ageAdultChip", adult), ("publicSwitch", publicSwitch.GetComponent<ToggleSwitch>()),
                ("avatarPreview", avatar.GetComponent<AvatarView>()), ("changeAvatarButton", changeAvatar),
                ("saveButton", save), ("cancelButton", cancel), ("closeButton", closeButton), ("statusLabel", status));
            panel.SetActive(false);
            return view;
        }

        internal static AvatarSelectionPanel BuildAvatarPanel(Transform parent, Prefabs prefabs, AvatarCatalog catalog)
        {
            var (panel, card) = Modal(parent, "AvatarSelectionPanel", "Choose Avatar", out var closeButton);

            var preview = Instantiate(prefabs.Avatar, card.transform, "Preview");
            Place(preview, new Vector2(0.5f, 1), new Vector2(0, -280), new Vector2(260, 260));
            RecordOverrides(preview);
            var hint = Text(card.transform, "Hint", "Pick an avatar, then tap Save.", bodyFont, 30, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center);
            SetAnchors(hint.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -480), new Vector2(-40, -430));

            var (_, grid) = ScrollView(card.transform, "AvatarGrid", 30, 240, 30, 500);
            var gridLayout = grid.gameObject.AddComponent<GridLayoutGroup>();
            gridLayout.cellSize = new Vector2(190, 190);
            gridLayout.spacing = new Vector2(30, 30);
            gridLayout.padding = new RectOffset(10, 10, 10, 10);
            gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            gridLayout.constraintCount = 4;
            gridLayout.childAlignment = TextAnchor.UpperCenter;
            grid.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var empty = Text(card.transform, "EmptyLabel", "No avatars yet. Add images to Assets/Art/Avatars and refresh the catalog.",
                bodyFont, 30, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center);
            SetAnchors(empty.gameObject, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(60, -100), new Vector2(-60, 0));
            empty.gameObject.SetActive(false);

            var status = Text(card.transform, "Status", "", bodyFont, 30, RoadmapTheme.Accent, TextAlignmentOptions.Center);
            SetAnchors(status.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(40, 176), new Vector2(-40, 226));
            status.gameObject.SetActive(false);

            var (save, cancel) = Footer(card.transform, "Save");

            var view = panel.AddComponent<AvatarSelectionPanel>();
            Set(view,
                ("catalog", catalog), ("optionPrefab", prefabs.AvatarOption.GetComponent<AvatarOptionView>()),
                ("grid", grid), ("preview", preview.GetComponent<AvatarView>()),
                ("saveButton", save), ("cancelButton", cancel), ("closeButton", closeButton),
                ("statusLabel", status), ("emptyLabel", empty));
            panel.SetActive(false);
            return view;
        }

        internal static (GameObject panel, GameObject card) Modal(Transform parent, string name, string title, out Button closeButton)
        {
            var panel = UI(name, parent);
            Stretch(panel);
            AddImage(panel, null, new Color(0.05f, 0.02f, 0.1f, 0.72f)).raycastTarget = true;

            var card = UI("Card", panel.transform);
            Stretch(card, 36, 40, 36, 40);
            Card(card, 1.1f, Hex("#2F2150"));

            var heading = Text(card.transform, "Title", title, headingFont, 54, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            SetAnchors(heading.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(48, -120), new Vector2(-140, -20));
            closeButton = IconButton(card.transform, "CloseButton", close, RoadmapTheme.TextSecondary, 40);
            Place(closeButton.gameObject, new Vector2(1, 1), new Vector2(-70, -70), new Vector2(96, 96));
            return (panel, card);
        }

        internal static (Button save, Button cancel) Footer(Transform card, string saveLabel)
        {
            var footer = UI("Footer", card);
            SetAnchors(footer, new Vector2(0, 0), new Vector2(1, 0), new Vector2(40, 30), new Vector2(-40, 170));
            var cancel = CreatePressableButton(footer.transform, "CancelButton", "Cancel", Hex("#3A2860"), Hex("#1A1222"), RoadmapTheme.Accent, RoadmapTheme.CardBorder);
            SetAnchors(cancel.gameObject, new Vector2(0, 0), new Vector2(0.5f, 1), Vector2.zero, new Vector2(-14, 0));
            var save = CreatePressableButton(footer.transform, "SaveButton", saveLabel, RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            SetAnchors(save.gameObject, new Vector2(0.5f, 0), new Vector2(1, 1), new Vector2(14, 0), Vector2.zero);
            return (save, cancel);
        }

        internal static GameObject Block(Transform parent, string name, float height)
        {
            var go = UI(name, parent);
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            return go;
        }

        internal static Image Card(GameObject go, float ppu, Color? fillColor = null)
        {
            var border = AddSliced(go, WithAlpha(RoadmapTheme.CardBorder, 0.85f), ppu);
            var fill = UI("Fill", go.transform);
            fill.transform.SetAsFirstSibling();
            Stretch(fill, 4, 4, 4, 4);
            AddSliced(fill, fillColor ?? WithAlpha(RoadmapTheme.CardFill, 0.92f), ppu * 1.05f);
            return border;
        }

        internal static StatItemView StatItem(Transform parent, Prefabs prefabs, string name, float x, Sprite icon, Color iconColor, string caption)
        {
            var go = Instantiate(prefabs.StatItem, parent, name);
            Place(go, new Vector2(x, 0.5f), Vector2.zero, new Vector2(280, 200));
            var iconImage = go.transform.Find("Icon").GetComponent<Image>();
            iconImage.sprite = icon;
            iconImage.color = iconColor;
            var view = go.GetComponent<StatItemView>();
            view.Set("0", caption);
            RecordOverrides(go);
            return view;
        }

        internal static void Divider(Transform parent, float x)
        {
            var d = Shape(parent, "Divider", rounded, WithAlpha(RoadmapTheme.CardBorder, 0.7f), new Vector2(x, 0.5f), Vector2.zero, new Vector2(4, 130));
            d.type = Image.Type.Sliced;
            d.pixelsPerUnitMultiplier = 20;
        }

        internal static void AddSampleCard(Transform row, Prefabs prefabs, string name, string title, Sprite icon, Color color, bool earned)
        {
            var go = Instantiate(prefabs.AchievementCard, row, name);
            go.GetComponent<AchievementCardView>().Set(title, icon, color, earned);
            RecordOverrides(go);
        }

        internal static Button OutlinePillButton(Transform parent, string name, string label, Sprite icon)
        {
            var root = UI(name, parent);
            var border = AddSliced(root, RoadmapTheme.CardBorder, 1.2f);
            border.raycastTarget = true;
            var fill = UI("Fill", root.transform);
            Stretch(fill, 3, 3, 3, 3);
            AddSliced(fill, Hex("#3A2860"), 1.26f);
            Shape(root.transform, "Icon", icon, Color.white, new Vector2(0, 0.5f), new Vector2(54, 0), new Vector2(42, 42));
            var text = Text(root.transform, "Label", label, bodyFont, 34, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            SetAnchors(text.gameObject, Vector2.zero, Vector2.one, new Vector2(90, 0), new Vector2(-20, 0));
            var button = root.AddComponent<Button>();
            button.targetGraphic = border;
            button.colors = TintColors();
            return button;
        }

        internal static Button IconButton(Transform parent, string name, Sprite icon, Color color, float iconSize)
        {
            var root = UI(name, parent);
            var hit = AddImage(root, null, new Color(0, 0, 0, 0));
            hit.raycastTarget = true;
            var image = Shape(root.transform, "Icon", icon, color, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(iconSize, iconSize));
            var button = root.AddComponent<Button>();
            button.targetGraphic = image;
            button.colors = TintColors();
            return button;
        }

        internal static Button CreatePressableButton(Transform parent, string name, string label, Color face, Color shadow, Color textColor, Color? border = null)
        {
            const float depth = 12f;
            var root = UI(name, parent);
            root.AddComponent<CanvasGroup>();
            var shadowGo = UI("Shadow", root.transform);
            Stretch(shadowGo);
            AddSliced(shadowGo, shadow, 1f).raycastTarget = true;
            var faceGo = UI("Face", root.transform);
            Stretch(faceGo, 0, depth, 0, 0);
            Image faceImage;
            if (border.HasValue)
            {
                faceImage = AddSliced(faceGo, border.Value, 1f);
                var fill = UI("Fill", faceGo.transform);
                Stretch(fill, 4, 4, 4, 4);
                AddSliced(fill, face, 1.05f);
            }
            else faceImage = AddSliced(faceGo, face, 1f);
            var text = Text(faceGo.transform, "Label", label, headingFont, 46, textColor, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(text.gameObject, 16, 0, 16, 0);

            var button = root.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = faceImage;
            var pressable = root.AddComponent<PressableButton>();
            Set(pressable, ("face", Rect(faceGo)), ("pressDepth", depth));
            return button;
        }

        internal static ChipToggleView Chip(Transform parent, string name, string label, string value, ToggleGroup group, float x)
        {
            var root = UI(name, parent);
            var rt = Rect(root);
            rt.anchorMin = new Vector2(0, 0.5f);
            rt.anchorMax = new Vector2(0, 0.5f);
            rt.pivot = new Vector2(0, 0.5f);
            rt.anchoredPosition = new Vector2(x, 0);
            rt.sizeDelta = new Vector2(220, 84);
            var bg = AddSliced(root, Hex("#3A2860"), 1.2f);
            bg.raycastTarget = true;
            var text = Text(root.transform, "Label", label, bodyFont, 36, RoadmapTheme.TextSecondary, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(text.gameObject);

            var toggle = root.AddComponent<Toggle>();
            toggle.transition = Selectable.Transition.None;
            toggle.targetGraphic = bg;
            toggle.group = group;
            toggle.isOn = false;
            var view = root.AddComponent<ChipToggleView>();
            Set(view, ("value", value), ("background", bg), ("label", text));
            return view;
        }

        internal static TextMeshProUGUI Hint(Transform parent, string name, string text)
        {
            var block = Block(parent, name, 40);
            var label = Text(block.transform, "Label", text, bodyFont, 26, RoadmapTheme.TextSecondary, TextAlignmentOptions.MidlineLeft);
            Stretch(label.gameObject);
            return label;
        }

        internal static FormField CreateFormField(Transform parent, string name, string label, string placeholder, int characterLimit, bool multiline)
        {
            float inputHeight = multiline ? 210 : 120;
            var root = Block(parent, name + "Field", 0);
            var le = root.GetComponent<LayoutElement>();
            le.minHeight = -1;
            le.preferredHeight = -1;
            var vertical = root.AddComponent<VerticalLayoutGroup>();
            vertical.spacing = 10;
            vertical.childControlWidth = true;
            vertical.childControlHeight = true;
            vertical.childForceExpandWidth = true;
            vertical.childForceExpandHeight = false;

            Text(root.transform, "Label", label, bodyFont, 38, RoadmapTheme.TextSecondary, TextAlignmentOptions.Left, FontStyles.Bold);

            var box = UI("InputBox", root.transform);
            box.SetActive(false);
            var boxLe = box.AddComponent<LayoutElement>();
            boxLe.preferredHeight = inputHeight;
            boxLe.minHeight = inputHeight;
            var border = AddSliced(box, RoadmapTheme.CardBorder, 1.3f);
            border.raycastTarget = true;
            var fill = UI("Fill", box.transform);
            Stretch(fill, 4, 4, 4, 4);
            var fillImage = AddSliced(fill, Hex("#33263F"), 1.38f);
            fillImage.raycastTarget = true;

            var textArea = UI("Text Area", box.transform);
            Stretch(textArea, 32, 14, 32, 14);
            textArea.AddComponent<RectMask2D>();
            var alignment = multiline ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.MidlineLeft;
            var placeholderText = Text(textArea.transform, "Placeholder", placeholder, bodyFont, 40, Hex("#8A7C9C"), alignment);
            Stretch(placeholderText.gameObject);
            placeholderText.fontStyle = FontStyles.Italic;
            var inputText = Text(textArea.transform, "Text", "", bodyFont, 40, Color.white, alignment);
            Stretch(inputText.gameObject);
            placeholderText.textWrappingMode = inputText.textWrappingMode = multiline ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            placeholderText.extraPadding = inputText.extraPadding = true;
            inputText.richText = false;

            var input = box.AddComponent<TMP_InputField>();
            var so = new SerializedObject(input);
            so.FindProperty("m_Transition").intValue = (int)Selectable.Transition.None;
            so.FindProperty("m_TargetGraphic").objectReferenceValue = fillImage;
            so.FindProperty("m_TextViewport").objectReferenceValue = Rect(textArea);
            so.FindProperty("m_TextComponent").objectReferenceValue = inputText;
            so.FindProperty("m_Placeholder").objectReferenceValue = placeholderText;
            so.FindProperty("m_GlobalFontAsset").objectReferenceValue = bodyFont;
            so.FindProperty("m_GlobalPointSize").floatValue = 40;
            so.FindProperty("m_RichText").boolValue = false;
            so.FindProperty("m_ContentType").intValue = (int)TMP_InputField.ContentType.Standard;
            so.FindProperty("m_InputType").intValue = (int)TMP_InputField.InputType.Standard;
            so.FindProperty("m_CharacterValidation").intValue = (int)TMP_InputField.CharacterValidation.None;
            so.FindProperty("m_LineType").intValue = (int)(multiline ? TMP_InputField.LineType.MultiLineNewline : TMP_InputField.LineType.SingleLine);
            so.FindProperty("m_CharacterLimit").intValue = characterLimit;
            so.FindProperty("m_CustomCaretColor").boolValue = true;
            so.FindProperty("m_CaretColor").colorValue = RoadmapTheme.CurrentGlow;
            so.FindProperty("m_CaretWidth").intValue = 4;
            so.FindProperty("m_SelectionColor").colorValue = WithAlpha(RoadmapTheme.CompletedFace, 0.45f);
            so.ApplyModifiedPropertiesWithoutUndo();

            var error = Text(root.transform, "Error", "", bodyFont, 30, Hex("#FF7A8A"), TextAlignmentOptions.Left);
            error.gameObject.SetActive(false);

            var field = root.AddComponent<FormField>();
            Set(field, ("input", input), ("border", border), ("errorLabel", error));
            box.SetActive(true);
            return field;
        }

        internal static (GameObject scroll, RectTransform content) ScrollView(Transform parent, string name, float left, float bottom, float right, float top)
        {
            var scrollGo = UI(name, parent);
            Stretch(scrollGo, left, bottom, right, top);
            var scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.scrollSensitivity = 40;

            var viewport = UI("Viewport", scrollGo.transform);
            Stretch(viewport);
            viewport.AddComponent<RectMask2D>();
            AddImage(viewport, null, new Color(0, 0, 0, 0)).raycastTarget = true;

            var content = UI("Content", viewport.transform);
            var rt = Rect(content);
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = Vector2.zero;
            rt.anchoredPosition = Vector2.zero;

            scroll.viewport = Rect(viewport);
            scroll.content = rt;
            return (scrollGo, rt);
        }

        internal static GameObject UI(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = UILayer };
            if (parent != null) go.transform.SetParent(parent, false);
            return go;
        }

        internal static RectTransform Rect(GameObject go) => (RectTransform)go.transform;

        internal static GameObject Instantiate(GameObject prefab, Transform parent, string name)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name;
            return go;
        }

        internal static void RecordOverrides(GameObject instance)
        {
            foreach (var t in instance.GetComponentsInChildren<Transform>(true))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(t.gameObject);
                foreach (var component in t.GetComponents<Component>())
                    if (component != null) PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            }
        }

        internal static void Stretch(GameObject go, float left = 0, float bottom = 0, float right = 0, float top = 0)
        {
            var rt = Rect(go);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        internal static void SetAnchors(GameObject go, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            var rt = Rect(go);
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        internal static void Place(GameObject go, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rt = Rect(go);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
        }

        internal static void TopLeft(GameObject go, Vector2 position, Vector2 size)
        {
            var rt = Rect(go);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
        }

        internal static void TopRight(GameObject go, Vector2 position, Vector2 size)
        {
            var rt = Rect(go);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
        }

        internal static Image AddImage(GameObject go, Sprite sprite, Color color)
        {
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        internal static Image AddSliced(GameObject go, Color color, float pixelsPerUnitMultiplier)
        {
            var image = AddImage(go, rounded, color);
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = pixelsPerUnitMultiplier;
            return image;
        }

        internal static Image Shape(Transform parent, string name, Sprite sprite, Color color, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var go = UI(name, parent);
            Place(go, anchor, position, size);
            var image = AddImage(go, sprite, color);
            image.preserveAspect = sprite != rounded && sprite != circle && sprite != glow;
            return image;
        }

        internal static TextMeshProUGUI Text(Transform parent, string name, string text, TMP_FontAsset font, float size,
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

        internal static ColorBlock TintColors()
        {
            var colors = ColorBlock.defaultColorBlock;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.95f, 0.95f, 0.95f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(1f, 1f, 1f, 0.45f);
            colors.fadeDuration = 0.08f;
            return colors;
        }

        internal static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        internal static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }

        internal static void Set(Object target, params (string name, object value)[] values)
        {
            var so = new SerializedObject(target);
            foreach (var (name, value) in values)
            {
                var prop = so.FindProperty(name);
                if (prop == null)
                {
                    Debug.LogError($"[ProfileBuilder] Field '{name}' not found on {target.GetType().Name}.");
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
                    default: throw new ArgumentException($"Unsupported value for '{name}': {value.GetType()}");
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
