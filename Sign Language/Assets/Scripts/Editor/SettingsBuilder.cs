using System;
using System.IO;
using System.Linq;
using SawtakBeidak.AppSettings;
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
    public static class SettingsBuilder
    {
        private const string Title = "Idak Sawtak";
        private const string ScenePath = "Assets/Scenes/Settings.unity";
        private const string RoadmapScenePath = "Assets/Scenes/Roadmap.unity";
        private const string PrefabFolder = "Assets/Prefabs/Settings";
        private const string ThemeFolder = "Assets/Resources/Themes";
        private const string AvatarPrefabPath = "Assets/Prefabs/Profile/Avatar.prefab";
        private const string TogglePrefabPath = "Assets/Prefabs/Profile/ToggleSwitch.prefab";
        private const float HeaderHeight = 200f;

        private sealed class Prefabs
        {
            public GameObject SectionHeader, Row, ThemeSelector, Avatar, Toggle;
        }

        [MenuItem("Idak Sawtak/Settings/Build Settings Scene", priority = 160)]
        public static void BuildScene() => Run(false);

        [MenuItem("Idak Sawtak/Settings/Rebuild Settings Scene + Prefabs (Overwrite)", priority = 161)]
        public static void RebuildEverything()
        {
            if (EditorUtility.DisplayDialog(Title, "This regenerates Settings.unity AND the prefabs in Assets/Prefabs/Settings. Continue?", "Rebuild", "Cancel"))
                Run(true);
        }

        [MenuItem("Idak Sawtak/Settings/Open Settings Scene", priority = 162)]
        public static void OpenScene()
        {
            if (!File.Exists(ScenePath))
                EditorUtility.DisplayDialog(Title, "Settings.unity doesn't exist yet. Use Build Settings Scene first.", "OK");
            else if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        [MenuItem("Idak Sawtak/Settings/Create or Open Theme Colors", priority = 180)]
        public static void OpenThemeColors()
        {
            EnsureThemeAssets();
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<ThemeDefinition>(ThemeFolder + "/LightTheme.asset");
            EditorGUIUtility.PingObject(Selection.activeObject);
        }

        [MenuItem("Idak Sawtak/Roadmap/Apply Header + Navigation Fixes (keeps your edits)", priority = 110)]
        public static void PatchRoadmapMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string result = PatchRoadmapScene();
            EditorUtility.DisplayDialog(Title, result, "OK");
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
                    "Settings.unity already exists and will be regenerated (manual scene edits are lost). Prefabs are kept.",
                    "Regenerate", "Cancel"))
                return;

            string step = "loading assets";
            string roadmapResult = string.Empty;
            try
            {
                EditorUtility.DisplayProgressBar(Title, "Preparing assets…", 0.1f);
                P.LoadAssets();
                EnsureThemeAssets();

                step = "updating the avatar catalog";
                P.EnsureAvatarCatalog(refresh: true);

                step = "updating the Roadmap scene (icons only)";
                roadmapResult = PatchRoadmapScene();

                step = "creating the scene";
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

                step = "creating prefabs";
                EditorUtility.DisplayProgressBar(Title, "Creating prefabs…", 0.4f);
                var prefabs = EnsurePrefabs(overwritePrefabs);

                step = "building the Settings screen";
                EditorUtility.DisplayProgressBar(Title, "Building the Settings screen…", 0.7f);
                BuildSceneContents(prefabs);

                step = "saving Settings.unity";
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

            var missing = P.MissingAvatarFiles();
            EditorUtility.DisplayDialog(Title,
                "Settings.unity is ready and in Build Settings.\n\n" + roadmapResult + "\n\n" +
                (missing.Count == 0 ? "All requested avatars are in the catalog."
                    : $"Avatar images still needed in Assets/Art/Avatars ({missing.Count}):\n" + string.Join("\n", missing)),
                "OK");
        }

        private static void EnsureThemeAssets()
        {
            RoadmapSpriteFactory.EnsureFolder(ThemeFolder);
            foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light })
            {
                string path = $"{ThemeFolder}/{mode}Theme.asset";
                if (AssetDatabase.LoadAssetAtPath<ThemeDefinition>(path) != null) continue;
                var definition = ScriptableObject.CreateInstance<ThemeDefinition>();
                definition.ResetToDefaults(mode);
                AssetDatabase.CreateAsset(definition, path);
            }
            AssetDatabase.SaveAssets();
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

        internal static string PatchRoadmapScene()
        {
            if (!File.Exists(RoadmapScenePath)) return "Roadmap.unity not found: skipped Roadmap fixes.";

            var scene = EditorSceneManager.OpenScene(RoadmapScenePath, OpenSceneMode.Single);
            var changes = 0;
            var avatarIcon = RoadmapSpriteFactory.Avatar;

            foreach (var nav in Object.FindObjectsByType<NavButtonView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var so = new SerializedObject(nav);
                if (so.FindProperty("label").stringValue != "Profile") continue;
                var icon = so.FindProperty("icon");
                if (icon.objectReferenceValue == avatarIcon) continue;
                icon.objectReferenceValue = avatarIcon;
                so.ApplyModifiedPropertiesWithoutUndo();
                nav.Apply();
                P.RecordOverrides(nav.gameObject);
                changes++;
            }

            var header = Object.FindFirstObjectByType<RoadmapHeaderView>(FindObjectsInactive.Include);
            if (header != null)
            {
                var so = new SerializedObject(header);
                var image = so.FindProperty("avatarImage");
                var button = so.FindProperty("avatarButton").objectReferenceValue as Button;
                var child = button != null ? button.transform.Find("AvatarPlaceholder") : null;
                if (image.objectReferenceValue == null && child != null)
                {
                    image.objectReferenceValue = child.GetComponent<Image>();
                    so.ApplyModifiedPropertiesWithoutUndo();
                    changes++;
                }
            }

            if (changes == 0) return "Roadmap.unity was already up to date.";
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "Roadmap.unity updated (Profile tab icon, header avatar). Nothing else was changed.";
        }

        private static Prefabs EnsurePrefabs(bool overwrite)
        {
            RoadmapSpriteFactory.EnsureFolder(PrefabFolder);
            var avatar = AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath);
            var toggle = AssetDatabase.LoadAssetAtPath<GameObject>(TogglePrefabPath);
            if (avatar == null || toggle == null)
                throw new InvalidOperationException("Profile prefabs not found. Run Idak Sawtak > Profile > Build Profile Scene once first.");

            return new Prefabs
            {
                Avatar = avatar,
                Toggle = toggle,
                SectionHeader = P.EnsurePrefab(PrefabFolder + "/SectionHeader.prefab", overwrite, BuildSectionHeader),
                Row = P.EnsurePrefab(PrefabFolder + "/SettingsRow.prefab", overwrite, BuildRow),
                ThemeSelector = P.EnsurePrefab(PrefabFolder + "/ThemeSelector.prefab", overwrite, BuildThemeSelector),
            };
        }

        private static GameObject BuildSectionHeader()
        {
            var root = P.UI("SectionHeader", null);
            P.Rect(root).sizeDelta = new Vector2(960, 70);
            var le = root.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = 70;
            var label = P.Text(root.transform, "Label", "Section", P.headingFont, 40, Color.white, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.Stretch(label.gameObject, 8, 6, 0, 0);
            Role(label, ThemeRole.TextPrimary);
            return root;
        }

        private static GameObject BuildRow()
        {
            var root = P.UI("SettingsRow", null);
            P.Rect(root).sizeDelta = new Vector2(960, 130);
            var le = root.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = 130;
            var border = P.Card(root, 1.4f);
            border.raycastTarget = true;
            var group = root.AddComponent<CanvasGroup>();

            var iconCircle = P.Shape(root.transform, "IconCircle", P.circle, RoadmapTheme.PillBackground, new Vector2(0, 0.5f), new Vector2(80, 0), new Vector2(86, 86));
            Role(iconCircle, ThemeRole.Pill);
            var icon = P.Shape(iconCircle.transform, "Icon", P.gear, RoadmapTheme.CardIconCircle, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(48, 48));
            Role(icon, ThemeRole.AccentSoft);

            var title = P.Text(root.transform, "Title", "Setting", P.bodyFont, 38, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 0), new Vector2(1, 1), new Vector2(150, 0), new Vector2(-190, 0));
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.overflowMode = TextOverflowModes.Ellipsis;
            Role(title, ThemeRole.TextPrimary);

            var subtitle = P.Text(root.transform, "Subtitle", "", P.bodyFont, 28, RoadmapTheme.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(subtitle.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(150, 10), new Vector2(-190, -4));
            subtitle.enableAutoSizing = true;
            subtitle.fontSizeMin = 20;
            subtitle.fontSizeMax = 28;
            Role(subtitle, ThemeRole.TextSecondary);
            subtitle.gameObject.SetActive(false);

            var chevron = P.Shape(root.transform, "Chevron", P.chevron, RoadmapTheme.TextSecondary, new Vector2(1, 0.5f), new Vector2(-56, 0), new Vector2(38, 38));
            Role(chevron, ThemeRole.TextSecondary);

            var value = P.Text(root.transform, "Value", "", P.bodyFont, 34, RoadmapTheme.TextSecondary, TextAlignmentOptions.MidlineRight);
            P.SetAnchors(value.gameObject, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-300, 0), new Vector2(-40, 0));
            Role(value, ThemeRole.TextSecondary);
            value.gameObject.SetActive(false);

            var badge = P.UI("Badge", root.transform);
            P.Place(badge, new Vector2(1, 0.5f), new Vector2(-110, 0), new Vector2(150, 56));
            Role(P.AddSliced(badge, RoadmapTheme.PillBackground, 1.6f), ThemeRole.Pill);
            var badgeLabel = P.Text(badge.transform, "Label", "Soon", P.bodyFont, 26, RoadmapTheme.Accent, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(badgeLabel.gameObject);
            Role(badgeLabel, ThemeRole.Accent);
            badge.SetActive(false);

            var toggleSlot = P.UI("ToggleSlot", root.transform);
            P.Place(toggleSlot, new Vector2(1, 0.5f), new Vector2(-104, 0), new Vector2(140, 76));

            var button = root.AddComponent<Button>();
            button.targetGraphic = border;
            button.colors = P.TintColors();

            var view = root.AddComponent<SettingsRowView>();
            P.Set(view, ("button", button), ("iconImage", icon), ("titleLabel", title), ("subtitleLabel", subtitle),
                ("valueLabel", value), ("canvasGroup", group));
            return root;
        }

        private static GameObject BuildThemeSelector()
        {
            var root = P.UI("ThemeSelector", null);
            P.Rect(root).sizeDelta = new Vector2(900, 104);
            Role(P.AddSliced(root, RoadmapTheme.PillBackground, 1.2f), ThemeRole.Pill);

            (Button, Image, TMP_Text, Image) Segment(string name, string label, Sprite icon, float xMin, float xMax)
            {
                var segment = P.UI(name, root.transform);
                P.SetAnchors(segment, new Vector2(xMin, 0), new Vector2(xMax, 1), new Vector2(8, 8), new Vector2(-8, -8));
                var background = P.AddSliced(segment, RoadmapTheme.CompletedFace, 1.3f);
                background.raycastTarget = true;
                var iconImage = P.Shape(segment.transform, "Icon", icon, Color.white, new Vector2(0.5f, 0.5f), new Vector2(-70, 0), new Vector2(44, 44));
                var text = P.Text(segment.transform, "Label", label, P.bodyFont, 36, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                P.Place(text.gameObject, new Vector2(0.5f, 0.5f), new Vector2(40, 0), new Vector2(180, 60));
                foreach (var g in new Graphic[] { background, iconImage, text }) Role(g, ThemeRole.None);
                var button = segment.AddComponent<Button>();
                button.targetGraphic = background;
                button.transition = Selectable.Transition.None;
                return (button, background, text, iconImage);
            }

            var (darkButton, darkBg, darkLabel, darkIcon) = Segment("DarkSegment", "Dark", RoadmapSpriteFactory.Moon, 0f, 0.5f);
            var (lightButton, lightBg, lightLabel, lightIcon) = Segment("LightSegment", "Light", RoadmapSpriteFactory.Sun, 0.5f, 1f);

            var view = root.AddComponent<ThemeSelectorView>();
            P.Set(view, ("darkButton", darkButton), ("lightButton", lightButton), ("darkBackground", darkBg), ("lightBackground", lightBg),
                ("darkLabel", darkLabel), ("lightLabel", lightLabel), ("darkIcon", darkIcon), ("lightIcon", lightIcon));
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
            Role(P.Shape(glows.transform, "Glow", P.glow, P.WithAlpha(RoadmapTheme.CompletedFace, 0.16f), new Vector2(0.3f, 0.75f), Vector2.zero, new Vector2(1100, 1100)), ThemeRole.Completed);

            var safeArea = P.UI("SafeArea", canvasGo.transform);
            P.Stretch(safeArea);
            safeArea.AddComponent<SafeAreaFitter>();

            var header = P.UI("Header", safeArea.transform);
            var headerRt = P.Rect(header);
            headerRt.anchorMin = new Vector2(0, 1);
            headerRt.anchorMax = new Vector2(1, 1);
            headerRt.pivot = new Vector2(0.5f, 1);
            headerRt.sizeDelta = new Vector2(0, HeaderHeight);
            Role(P.AddImage(header, null, RoadmapTheme.Background), ThemeRole.Background);

            var back = P.UI("BackButton", header.transform);
            P.Place(back, new Vector2(0, 0.5f), new Vector2(60 + 56, 0), new Vector2(112, 112));
            var backCircle = P.AddImage(back, P.circle, RoadmapTheme.PillBackground);
            backCircle.raycastTarget = true;
            Role(backCircle, ThemeRole.Pill);
            Role(P.Shape(back.transform, "Icon", RoadmapSpriteFactory.ChevronLeft, Color.white, new Vector2(0.5f, 0.5f), new Vector2(-3, 0), new Vector2(50, 50)), ThemeRole.TextPrimary);
            var backButton = back.AddComponent<Button>();
            backButton.targetGraphic = backCircle;
            backButton.colors = P.TintColors();

            var title = P.Text(header.transform, "Title", "Settings", P.headingFont, 58, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(title.gameObject, 200, 0, 200, 0);
            Role(title, ThemeRole.TextPrimary);

            var (_, content) = P.ScrollView(safeArea.transform, "SettingsScrollView", 0, 0, 0, HeaderHeight);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(60, 60, 10, 160);
            layout.spacing = 20;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var summary = P.Block(content, "AccountSummary", 200);
            P.Card(summary, 1.4f);
            var avatar = P.Instantiate(prefabs.Avatar, summary.transform, "Avatar");
            P.Place(avatar, new Vector2(0, 0.5f), new Vector2(40 + 70, 0), new Vector2(140, 140));
            P.RecordOverrides(avatar);
            var name = P.Text(summary.transform, "DisplayName", "Display Name", P.headingFont, 46, Color.white, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(name.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(210, 0), new Vector2(-40, -20));
            name.textWrappingMode = TextWrappingModes.NoWrap;
            name.overflowMode = TextOverflowModes.Ellipsis;
            Role(name, ThemeRole.TextPrimary);
            var email = P.Text(summary.transform, "Email", "email", P.bodyFont, 30, RoadmapTheme.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(email.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(210, 20), new Vector2(-40, -6));
            email.textWrappingMode = TextWrappingModes.NoWrap;
            email.overflowMode = TextOverflowModes.Ellipsis;
            Role(email, ThemeRole.TextSecondary);

            Section(prefabs, content, "AppearanceHeader", "Appearance");
            var themeCard = P.Block(content, "ThemeCard", 150);
            P.Card(themeCard, 1.4f);
            var selector = P.Instantiate(prefabs.ThemeSelector, themeCard.transform, "ThemeSelector");
            P.Stretch(selector, 22, 22, 22, 22);
            P.RecordOverrides(selector);

            Section(prefabs, content, "AccountHeader", "Account");
            var editRow = Row(prefabs, content, "EditProfileRow", "Edit Profile", "Name, username, bio and avatar", P.pencil, Accessory.Chevron);
            var privacyRow = Row(prefabs, content, "PrivacyRow", "Privacy", "Private account", P.people, Accessory.Toggle);
            var logoutRow = Row(prefabs, content, "LogOutRow", "Log Out", "", RoadmapSpriteFactory.Logout, Accessory.None);
            Role(logoutRow.transform.Find("Title").GetComponent<Graphic>(), ThemeRole.Error);
            Role(logoutRow.transform.Find("IconCircle/Icon").GetComponent<Graphic>(), ThemeRole.Error);
            P.RecordOverrides(logoutRow);

            Section(prefabs, content, "PreferencesHeader", "Preferences");
            var notificationsRow = Row(prefabs, content, "NotificationsRow", "Notifications", "Coming soon", RoadmapSpriteFactory.Bell, Accessory.Badge);
            var soundRow = Row(prefabs, content, "SoundEffectsRow", "Sound Effects", "For lessons and games · saved on this device", RoadmapSpriteFactory.Sound, Accessory.Toggle);

            Section(prefabs, content, "AboutHeader", "About");
            var aboutRow = Row(prefabs, content, "AboutRow", "About Idak Sawtak", "", RoadmapSpriteFactory.Info, Accessory.Chevron);
            var versionRow = Row(prefabs, content, "VersionRow", "App Version", "", P.star, Accessory.Value);

            var toast = P.UI("Toast", safeArea.transform);
            P.Place(toast, new Vector2(0.5f, 0), new Vector2(0, 140), new Vector2(900, 100));
            var toastBg = P.AddSliced(toast, P.Hex("#4A3480"), 1.4f);
            var toastGroup = toast.AddComponent<CanvasGroup>();
            toastGroup.alpha = 0f;
            toastGroup.blocksRaycasts = false;
            var toastLabel = P.Text(toast.transform, "Label", "", P.bodyFont, 32, Color.white, TextAlignmentOptions.Center);
            P.Stretch(toastLabel.gameObject, 30, 0, 30, 0);
            var toastView = toast.AddComponent<ToastView>();
            P.Set(toastView, ("group", toastGroup), ("background", toastBg), ("label", toastLabel));

            var (aboutPanel, aboutCard) = SmallModal(safeArea.transform, "AboutPanel", 1100);
            var logo = P.Shape(aboutCard.transform, "Logo", P.logo, Color.white, new Vector2(0.5f, 1), new Vector2(0, -150), new Vector2(180, 180));
            logo.preserveAspect = true;
            Role(logo, ThemeRole.None);
            ModalText(aboutCard.transform, "Title", "Idak Sawtak", P.headingFont, 54, ThemeRole.TextPrimary, FontStyles.Bold, -290, 70);
            var aboutVersion = ModalText(aboutCard.transform, "Version", "Version", P.bodyFont, 32, ThemeRole.Accent, FontStyles.Bold, -360, 50);
            ModalText(aboutCard.transform, "Description",
                "Idak Sawtak (\"your hands are your voice\") helps you learn Lebanese Sign Language with " +
                "bite-sized lessons, playful practice and progress you can see.",
                P.bodyFont, 34, ThemeRole.TextSecondary, FontStyles.Normal, -430, 330);
            var aboutClose = P.CreatePressableButton(aboutCard.transform, "CloseButton", "Close", RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            P.SetAnchors(aboutClose.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(60, 50), new Vector2(-60, 200));
            aboutPanel.SetActive(false);

            var (logoutPanel, logoutCard) = SmallModal(safeArea.transform, "LogOutConfirmPanel", 700);
            ModalText(logoutCard.transform, "Title", "Log out?", P.headingFont, 56, ThemeRole.TextPrimary, FontStyles.Bold, -70, 80);
            ModalText(logoutCard.transform, "Message", "You'll need to log in again to continue learning.", P.bodyFont, 34, ThemeRole.TextSecondary, FontStyles.Normal, -170, 160);
            var footer = P.UI("Footer", logoutCard.transform);
            P.SetAnchors(footer, new Vector2(0, 0), new Vector2(1, 0), new Vector2(50, 50), new Vector2(-50, 200));
            var cancel = P.CreatePressableButton(footer.transform, "CancelButton", "Cancel", P.Hex("#3A2860"), P.Hex("#1A1222"), RoadmapTheme.Accent, RoadmapTheme.CardBorder);
            P.SetAnchors(cancel.gameObject, new Vector2(0, 0), new Vector2(0.5f, 1), Vector2.zero, new Vector2(-14, 0));
            var confirm = P.CreatePressableButton(footer.transform, "LogOutButton", "Log Out", P.Hex("#FF7A8A"), P.Hex("#B8485A"), Color.white);
            P.SetAnchors(confirm.gameObject, new Vector2(0.5f, 0), new Vector2(1, 1), new Vector2(14, 0), Vector2.zero);
            Role(confirm.transform.Find("Face").GetComponent<Graphic>(), ThemeRole.Error);
            Role(confirm.transform.Find("Face/Label").GetComponent<Graphic>(), ThemeRole.OnAccent);
            logoutPanel.SetActive(false);

            var controller = canvasGo.AddComponent<SettingsScreenController>();
            P.Set(controller,
                ("backButton", backButton),
                ("avatar", avatar.GetComponent<AvatarView>()), ("nameLabel", name), ("emailLabel", email),
                ("editProfileRow", editRow.GetComponent<SettingsRowView>()),
                ("privacyRow", privacyRow.GetComponent<SettingsRowView>()),
                ("privacySwitch", privacyRow.GetComponentInChildren<ToggleSwitch>(true)),
                ("logoutRow", logoutRow.GetComponent<SettingsRowView>()),
                ("notificationsRow", notificationsRow.GetComponent<SettingsRowView>()),
                ("soundSwitch", soundRow.GetComponentInChildren<ToggleSwitch>(true)),
                ("aboutRow", aboutRow.GetComponent<SettingsRowView>()),
                ("versionRow", versionRow.GetComponent<SettingsRowView>()),
                ("aboutPanel", aboutPanel), ("aboutCloseButton", aboutClose), ("aboutVersionLabel", aboutVersion),
                ("logoutPanel", logoutPanel), ("confirmLogoutButton", confirm), ("cancelLogoutButton", cancel),
                ("toast", toastView));
        }

        private enum Accessory { None, Chevron, Toggle, Badge, Value }

        private static void Section(Prefabs prefabs, Transform parent, string name, string label)
        {
            var go = P.Instantiate(prefabs.SectionHeader, parent, name);
            go.transform.Find("Label").GetComponent<TMP_Text>().text = label;
            P.RecordOverrides(go);
        }

        private static GameObject Row(Prefabs prefabs, Transform parent, string name, string title, string subtitle, Sprite icon, Accessory accessory)
        {
            var go = P.Instantiate(prefabs.Row, parent, name);
            var view = go.GetComponent<SettingsRowView>();
            P.Set(view, ("title", title), ("subtitle", subtitle), ("icon", icon));
            view.Apply();

            go.transform.Find("Chevron").gameObject.SetActive(accessory == Accessory.Chevron);
            go.transform.Find("Badge").gameObject.SetActive(accessory == Accessory.Badge);
            go.transform.Find("Value").gameObject.SetActive(accessory == Accessory.Value);
            if (accessory == Accessory.Toggle)
            {
                var toggle = P.Instantiate(prefabs.Toggle, go.transform.Find("ToggleSlot"), "Switch");
                P.Stretch(toggle);
                P.RecordOverrides(toggle);
            }
            P.RecordOverrides(go);
            return go;
        }

        private static (GameObject panel, GameObject card) SmallModal(Transform parent, string name, float height)
        {
            var panel = P.UI(name, parent);
            P.Stretch(panel);
            P.AddImage(panel, null, new Color(0.05f, 0.02f, 0.1f, 0.72f)).raycastTarget = true;
            var card = P.UI("Card", panel.transform);
            P.Place(card, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(940, height));
            P.Card(card, 1.1f, P.Hex("#2F2150"));
            return (panel, card);
        }

        private static TMP_Text ModalText(Transform card, string name, string text, TMP_FontAsset font, float size, ThemeRole role,
            FontStyles style, float top, float height)
        {
            var label = P.Text(card, name, text, font, size, Color.white, TextAlignmentOptions.Top, style);
            P.SetAnchors(label.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, top - height), new Vector2(-60, top));
            Role(label, role);
            return label;
        }

        private static void Role(Graphic graphic, ThemeRole role)
        {
            var themed = graphic.GetComponent<ThemedGraphic>();
            if (themed == null) themed = graphic.gameObject.AddComponent<ThemedGraphic>();
            P.Set(themed, ("role", (int)role), ("autoDetect", false));
            if (role != ThemeRole.None && ThemeDefaults.Dark().TryGetValue(role, out var color))
                graphic.color = new Color(color.r, color.g, color.b, graphic.color.a);
        }
    }
}
