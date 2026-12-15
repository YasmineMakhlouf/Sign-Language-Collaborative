using System;
using System.IO;
using System.Linq;
using SawtakBeidak.Admin.UI;
using SawtakBeidak.AppSettings;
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
using C = SawtakBeidak.EditorTools.CommunityBuilder;

namespace SawtakBeidak.EditorTools
{
    public static partial class AdminBuilder
    {
        private const string Title = "Idak Sawtak";
        private const string DashboardPath = "Assets/Scenes/AdminDashboard.unity";
        private const string NoticePath = "Assets/Scenes/AccountNotice.unity";
        private const string SettingsScenePath = "Assets/Scenes/Settings.unity";
        private const string RoadmapScenePath = "Assets/Scenes/Roadmap.unity";
        private const string CommunityScenePath = "Assets/Scenes/Community.unity";
        private const string PrefabFolder = "Assets/Prefabs/Admin";
        private const string SettingsRowPrefabPath = "Assets/Prefabs/Settings/SettingsRow.prefab";
        private const string AvatarPrefabPath = "Assets/Prefabs/Profile/Avatar.prefab";
        private const string TogglePrefabPath = "Assets/Prefabs/Profile/ToggleSwitch.prefab";
        private const float HeaderHeight = 200f;
        private const float NavHeight = 104f;
        private const float Side = 40f;

        private sealed class Prefabs
        {
            public GameObject Avatar, Toggle, Row, TextCard, StatCard, Meter;
        }

        [MenuItem("Idak Sawtak/Admin/Build Admin Dashboard + Account Notice Scenes", priority = 200)]
        public static void BuildScenes() => Run(false);

        [MenuItem("Idak Sawtak/Admin/Rebuild Scenes + Prefabs (Overwrite)", priority = 201)]
        public static void RebuildEverything()
        {
            if (EditorUtility.DisplayDialog(Title, "This regenerates AdminDashboard.unity, AccountNotice.unity AND the prefabs in Assets/Prefabs/Admin. Continue?", "Rebuild", "Cancel"))
                Run(true);
        }

        [MenuItem("Idak Sawtak/Admin/Apply Integration Patches (keeps your edits)", priority = 202)]
        public static void PatchMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            P.LoadAssets();
            EditorUtility.DisplayDialog(Title, ApplyPatches(), "OK");
        }

        [MenuItem("Idak Sawtak/Admin/Open Admin Dashboard Scene", priority = 203)]
        public static void OpenScene()
        {
            if (!File.Exists(DashboardPath)) EditorUtility.DisplayDialog(Title, "Build the Admin scenes first.", "OK");
            else if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(DashboardPath, OpenSceneMode.Single);
        }

        private static void Run(bool overwritePrefabs)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if ((File.Exists(DashboardPath) || File.Exists(NoticePath)) && !EditorUtility.DisplayDialog(Title,
                    "AdminDashboard.unity / AccountNotice.unity already exist and will be regenerated (manual edits in those two scenes are lost).",
                    "Regenerate", "Cancel"))
                return;

            string step = "loading assets";
            string patches;
            try
            {
                EditorUtility.DisplayProgressBar(Title, "Preparing…", 0.1f);
                P.LoadAssets();
                step = "creating prefabs";
                var prefabs = EnsurePrefabs(overwritePrefabs);

                step = "building the Admin Dashboard";
                EditorUtility.DisplayProgressBar(Title, "Building the Admin Dashboard…", 0.4f);
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                BuildDashboard(prefabs);
                EditorSceneManager.SaveScene(scene, DashboardPath);

                step = "building the Account Notice screen";
                EditorUtility.DisplayProgressBar(Title, "Building the Account Notice screen…", 0.6f);
                scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                BuildNotice(prefabs);
                EditorSceneManager.SaveScene(scene, NoticePath);

                step = "updating Build Settings";
                Register(DashboardPath);
                Register(NoticePath);

                step = "patching Settings / Roadmap / Community";
                EditorUtility.DisplayProgressBar(Title, "Applying integration patches…", 0.8f);
                patches = ApplyPatches();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.ClearProgressBar();
                EditorUtility.DisplayDialog(Title, $"Failed while {step}.\n\n{e.GetType().Name}: {e.Message}", "OK");
                return;
            }
            finally { EditorUtility.ClearProgressBar(); }
            EditorUtility.DisplayDialog(Title, "AdminDashboard.unity and AccountNotice.unity are ready and in Build Settings.\n\n" + patches, "OK");
        }

        private static void Register(string path)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.All(s => s.path != path)) scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
        }

        internal static string ApplyPatches()
        {
            var log = new System.Text.StringBuilder();
            log.AppendLine(PatchSettings());
            log.AppendLine(PatchRoadmap());
            log.AppendLine(PatchCommunity());
            return log.ToString().TrimEnd();
        }

        private static string PatchSettings()
        {
            if (!File.Exists(SettingsScenePath)) return "Settings.unity not found: no dashboard entry added.";
            var rowPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SettingsRowPrefabPath);
            if (rowPrefab == null) return "SettingsRow prefab not found: no dashboard entry added.";
            var scene = EditorSceneManager.OpenScene(SettingsScenePath, OpenSceneMode.Single);
            if (Object.FindFirstObjectByType<AdminEntryView>(FindObjectsInactive.Include) != null) return "Settings: Owner Dashboard row already present.";
            var anchor = Object.FindObjectsByType<SettingsRowView>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(r => r.name == "PrivacyRow") ??
                Object.FindFirstObjectByType<SettingsRowView>(FindObjectsInactive.Include);
            if (anchor == null) return "Settings: no settings rows found; entry not added.";

            var row = P.Instantiate(rowPrefab, anchor.transform.parent, "OwnerDashboardRow");
            row.transform.SetSiblingIndex(anchor.transform.GetSiblingIndex() + 1);
            var view = row.GetComponent<SettingsRowView>();
            P.Set(view, ("title", "Owner Dashboard"), ("subtitle", "Users, reports, moderation and analytics"), ("icon", RoadmapSpriteFactory.Shield));
            view.Apply();
            row.transform.Find("Chevron")?.gameObject.SetActive(true);
            row.transform.Find("Badge")?.gameObject.SetActive(false);
            row.transform.Find("Value")?.gameObject.SetActive(false);
            var entry = row.AddComponent<AdminEntryView>();
            P.Set(entry, ("button", view.Button));
            P.RecordOverrides(row);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "Settings: added the Owner Dashboard row (visible only to the owner / admins).";
        }

        private static string PatchRoadmap()
        {
            if (!File.Exists(RoadmapScenePath)) return "Roadmap.unity not found: no account gate added.";
            var scene = EditorSceneManager.OpenScene(RoadmapScenePath, OpenSceneMode.Single);
            if (Object.FindFirstObjectByType<AccountStatusGate>(FindObjectsInactive.Include) != null) return "Roadmap: account gate already present.";
            new GameObject("AccountStatusGate", typeof(AccountStatusGate));
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "Roadmap: added the account-status gate (shows warnings / suspension screen). Nothing else changed.";
        }

        private static string PatchCommunity()
        {
            if (!File.Exists(CommunityScenePath)) return "Community.unity not found: report context switch not added.";
            var toggle = AssetDatabase.LoadAssetAtPath<GameObject>(TogglePrefabPath);
            var scene = EditorSceneManager.OpenScene(CommunityScenePath, OpenSceneMode.Single);
            var panel = Object.FindFirstObjectByType<ReportPanel>(FindObjectsInactive.Include);
            if (panel == null) return "Community: report form not found.";
            var so = new SerializedObject(panel);
            if (so.FindProperty("contextSwitch").objectReferenceValue != null) return "Community: report context switch already present.";
            var blockSwitch = so.FindProperty("blockSwitch").objectReferenceValue as ToggleSwitch;
            var blockRow = blockSwitch != null ? blockSwitch.transform.parent?.parent : null;
            if (blockRow == null || toggle == null) return "Community: 'Also block' row not found; context switch not added.";

            var row = SwitchRow(blockRow.parent, toggle, "ShareContextRow", "Share the 5 earlier messages",
                "Optional: helps the team understand what happened. Nothing else from your chat is shared.", out var contextSwitch);
            row.transform.SetSiblingIndex(blockRow.GetSiblingIndex() + 1);
            P.Set(panel, ("contextRow", row), ("contextSwitch", contextSwitch));
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "Community: added the optional 'share earlier messages' switch to the report form.";
        }

        private static Prefabs EnsurePrefabs(bool overwrite)
        {
            RoadmapSpriteFactory.EnsureFolder(PrefabFolder);
            var p = new Prefabs
            {
                Avatar = AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath),
                Toggle = AssetDatabase.LoadAssetAtPath<GameObject>(TogglePrefabPath),
            };
            if (p.Avatar == null || p.Toggle == null) throw new InvalidOperationException("Profile prefabs not found. Build the Profile scene once first.");
            p.Row = P.EnsurePrefab(PrefabFolder + "/AdminListRow.prefab", overwrite, BuildRow);
            p.TextCard = P.EnsurePrefab(PrefabFolder + "/AdminTextCard.prefab", overwrite, BuildTextCard);
            p.StatCard = P.EnsurePrefab(PrefabFolder + "/AdminStatCard.prefab", overwrite, BuildStatCard);
            p.Meter = P.EnsurePrefab(PrefabFolder + "/AdminMeterRow.prefab", overwrite, BuildMeter);
            return p;
        }

        private static GameObject BuildRow()
        {
            var root = P.UI("AdminListRow", null);
            P.Rect(root).sizeDelta = new Vector2(1000, 170);
            var le = root.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = 170;
            var border = P.Card(root, 1.4f);
            border.raycastTarget = true;
            var button = root.AddComponent<Button>();
            button.targetGraphic = border;
            button.colors = P.TintColors();

            var title = C.Label(root.transform, "Title", "Title", P.bodyFont, 32, ThemeRole.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(30, -62), new Vector2(-260, -16));
            C.OneLine(title);
            var subtitle = C.Label(root.transform, "Subtitle", "Subtitle", P.bodyFont, 24, ThemeRole.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(subtitle.gameObject, new Vector2(0, 0), new Vector2(1, 1), new Vector2(30, 10), new Vector2(-260, -64));
            subtitle.overflowMode = TextOverflowModes.Ellipsis;
            var meta = C.Label(root.transform, "Meta", "", P.bodyFont, 22, ThemeRole.TextSecondary, TextAlignmentOptions.TopRight);
            P.SetAnchors(meta.gameObject, new Vector2(1, 0.5f), new Vector2(1, 1), new Vector2(-250, 0), new Vector2(-26, -18));
            meta.enableAutoSizing = true;
            meta.fontSizeMin = 16;
            meta.fontSizeMax = 22;

            var badge = P.UI("Badge", root.transform);
            P.Place(badge, new Vector2(1, 0.5f), new Vector2(-138, -34), new Vector2(220, 54));
            var badgeBg = P.AddSliced(badge, AdminDashboardController.ActiveColor, 2.4f);
            C.Role(badgeBg, ThemeRole.None);
            var badgeLabel = C.Label(badge.transform, "Label", "Active", P.bodyFont, 24, ThemeRole.None, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(badgeLabel.gameObject, 8, 0, 8, 0);
            badgeLabel.color = Color.white;
            badgeLabel.enableAutoSizing = true;
            badgeLabel.fontSizeMin = 14;
            badgeLabel.fontSizeMax = 24;

            var (action, actionLabel) = C.SmallButton(root.transform, "ActionButton", "Publish", true);
            P.Place(action.gameObject, new Vector2(1, 0.5f), new Vector2(-132, 0), new Vector2(210, 70));
            action.gameObject.SetActive(false);

            var view = root.AddComponent<AdminListRowView>();
            P.Set(view, ("titleLabel", title), ("subtitleLabel", subtitle), ("metaLabel", meta), ("badge", badge), ("badgeBackground", badgeBg),
                ("badgeLabel", badgeLabel), ("button", button), ("actionButton", action), ("actionLabel", actionLabel));
            return root;
        }

        private static GameObject BuildTextCard()
        {
            var root = P.UI("AdminTextCard", null);
            P.Rect(root).sizeDelta = new Vector2(1000, 140);
            var bg = P.AddSliced(root, P.Hex("#3A2860"), 1.4f);
            C.Role(bg, ThemeRole.None);
            var layout = root.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(30, 30, 22, 24);
            layout.spacing = 8;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var header = C.Label(root.transform, "Header", "Header", P.bodyFont, 25, ThemeRole.Accent, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            var body = C.Label(root.transform, "Body", "Body", P.bodyFont, 30, ThemeRole.TextPrimary, TextAlignmentOptions.TopLeft);
            body.textWrappingMode = TextWrappingModes.Normal;
            body.richText = false;
            var view = root.AddComponent<AdminTextCardView>();
            P.Set(view, ("headerLabel", header), ("bodyLabel", body), ("background", bg));
            return root;
        }

        private static GameObject BuildStatCard()
        {
            var root = P.UI("AdminStatCard", null);
            P.Rect(root).sizeDelta = new Vector2(480, 190);
            P.Card(root, 1.4f);
            var title = C.Label(root.transform, "Title", "Metric", P.bodyFont, 25, ThemeRole.TextSecondary, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(26, -56), new Vector2(-20, -16));
            C.OneLine(title);
            var value = C.Label(root.transform, "Value", "–", P.headingFont, 60, ThemeRole.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.SetAnchors(value.gameObject, new Vector2(0, 0), new Vector2(1, 1), new Vector2(26, 44), new Vector2(-20, -56));
            C.OneLine(value);
            var caption = C.Label(root.transform, "Caption", "", P.bodyFont, 21, ThemeRole.Accent, TextAlignmentOptions.BottomLeft);
            P.SetAnchors(caption.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(26, 14), new Vector2(-20, 48));
            C.OneLine(caption);
            var view = root.AddComponent<AdminStatCardView>();
            P.Set(view, ("titleLabel", title), ("valueLabel", value), ("captionLabel", caption));
            return root;
        }

        private static GameObject BuildMeter()
        {
            var root = P.UI("AdminMeterRow", null);
            P.Rect(root).sizeDelta = new Vector2(1000, 96);
            var le = root.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = 96;
            var label = C.Label(root.transform, "Label", "Label", P.bodyFont, 28, ThemeRole.TextPrimary, TextAlignmentOptions.BottomLeft);
            P.SetAnchors(label.gameObject, new Vector2(0, 0.45f), new Vector2(0.7f, 1), Vector2.zero, Vector2.zero);
            C.OneLine(label);
            var value = C.Label(root.transform, "Value", "0", P.bodyFont, 26, ThemeRole.Accent, TextAlignmentOptions.BottomRight, FontStyles.Bold);
            P.SetAnchors(value.gameObject, new Vector2(0.7f, 0.45f), new Vector2(1, 1), Vector2.zero, Vector2.zero);
            C.OneLine(value);
            var track = P.UI("Track", root.transform);
            P.SetAnchors(track, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 10), new Vector2(0, 32));
            C.Role(P.AddSliced(track, RoadmapTheme.PillBackground, 4f), ThemeRole.Track);
            var fillGo = P.UI("Fill", track.transform);
            P.Stretch(fillGo);
            var fill = P.AddImage(fillGo, P.rounded, RoadmapTheme.CompletedFace);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillAmount = 0.4f;
            C.Role(fill, ThemeRole.Completed);
            var view = root.AddComponent<AdminMeterRowView>();
            P.Set(view, ("label", label), ("valueLabel", value), ("fill", fill));
            return root;
        }

        private static void BuildDashboard(Prefabs prefabs)
        {
            var (canvas, safe) = Canvas();

            var header = P.UI("Header", safe.transform);
            P.SetAnchors(header, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -HeaderHeight), Vector2.zero);
            var back = C.CircleButton(header.transform, "BackButton", RoadmapSpriteFactory.ChevronLeft, new Vector2(0, 0.5f), new Vector2(Side + 52, 0), 104, 48);
            var title = C.Label(header.transform, "Title", "Owner Dashboard", P.headingFont, 50, ThemeRole.TextPrimary, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(190, -6), new Vector2(-170, -30));
            C.OneLine(title);
            var role = C.Label(header.transform, "Role", "Owner", P.bodyFont, 26, ThemeRole.Accent, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            P.SetAnchors(role.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(190, 30), new Vector2(-170, -4));
            C.OneLine(role);
            var refresh = C.CircleButton(header.transform, "RefreshButton", P.target, new Vector2(1, 0.5f), new Vector2(-Side - 52, 0), 104, 50);

            var keys = new[] { "overview", "users", "reports", "community", "content", "analytics", "audit", "settings" };
            var nav = ChipStrip(safe.transform, "Navigation", new[]
            {
                ("Overview", keys[0]), ("Users", keys[1]), ("Reports", keys[2]), ("Community", keys[3]),
                ("Content", keys[4]), ("Analytics", keys[5]), ("Audit log", keys[6]), ("Settings", keys[7]),
            }, 92);
            P.SetAnchors(nav.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -HeaderHeight - NavHeight), new Vector2(-Side, -HeaderHeight));
            nav.GetComponent<LayoutElement>().ignoreLayout = true;

            var area = P.UI("Sections", safe.transform);
            P.Stretch(area, 0, 0, 0, HeaderHeight + NavHeight + 12);
            var sections = new AdminSection[]
            {
                BuildOverview(area.transform, prefabs), BuildUsers(area.transform), BuildReports(area.transform), BuildCommunity(area.transform, prefabs),
                BuildContent(area.transform, prefabs), BuildAnalytics(area.transform, prefabs), BuildAudit(area.transform), BuildSettings(area.transform),
            };

            var denied = P.UI("AccessDenied", safe.transform);
            P.Stretch(denied, 0, 0, 0, HeaderHeight);
            C.Role(P.AddImage(denied, null, RoadmapTheme.Background), ThemeRole.Background).raycastTarget = true;
            C.Role(P.Shape(denied.transform, "Icon", RoadmapSpriteFactory.Shield, RoadmapTheme.CardIconCircle, new Vector2(0.5f, 0.62f), Vector2.zero, new Vector2(180, 180)), ThemeRole.AccentSoft);
            var deniedLabel = C.Label(denied.transform, "Label", "This area is only for the app owner.", P.headingFont, 40, ThemeRole.TextPrimary, TextAlignmentOptions.Top, FontStyles.Bold);
            P.SetAnchors(deniedLabel.gameObject, new Vector2(0, 0.3f), new Vector2(1, 0.52f), new Vector2(Side * 2, 0), new Vector2(-Side * 2, 0));
            denied.SetActive(false);
            var startup = C.Spinner(safe.transform, "StartupLoading", new Vector2(0.5f, 0.55f), Vector2.zero, 100);

            var userPanel = BuildUserPanel(safe.transform, prefabs);
            var reportPanel = BuildReportPanel(safe.transform);
            var dialog = BuildDialog(safe.transform, prefabs);
            var toast = Toast(safe.transform);

            var controller = canvas.AddComponent<AdminDashboardController>();
            P.Set(controller, ("backButton", back), ("roleLabel", role), ("refreshButton", refresh), ("navigation", nav),
                ("sections", sections.Cast<Object>().ToArray()),
                ("rowPrefab", prefabs.Row.GetComponent<AdminListRowView>()), ("textCardPrefab", prefabs.TextCard.GetComponent<AdminTextCardView>()),
                ("meterPrefab", prefabs.Meter.GetComponent<AdminMeterRowView>()),
                ("userPanel", userPanel), ("reportPanel", reportPanel), ("dialog", dialog), ("toast", toast),
                ("accessDenied", denied), ("accessDeniedLabel", deniedLabel), ("startupLoading", startup));
            var so = new SerializedObject(controller);
            var keyProp = so.FindProperty("sectionKeys");
            keyProp.arraySize = keys.Length;
            for (int i = 0; i < keys.Length; i++) keyProp.GetArrayElementAtIndex(i).stringValue = keys[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static (GameObject root, RectTransform content) Section(Transform parent, string name)
        {
            var root = P.UI(name, parent);
            P.Stretch(root);
            var (_, content) = P.ScrollView(root.transform, "Scroll", 0, 0, 0, 0);
            C.VerticalList(content.gameObject, 18, new RectOffset((int)Side, (int)Side, 8, 200), true);
            return (root, content);
        }

        private static AdminSection BuildOverview(Transform parent, Prefabs prefabs)
        {
            var (root, content) = Section(parent, "OverviewSection");
            var period = ChipStrip(content, "Period", new[] { ("Last 7 days", "7"), ("Last 30 days", "30"), ("Last 90 days", "90") }, 84, 1);
            var (loading, state) = States(content);
            var grid = P.Block(content, "Stats", 6 * 190 + 5 * 20);
            var layout = grid.AddComponent<GridLayoutGroup>();
            layout.cellSize = new Vector2(480, 190);
            layout.spacing = new Vector2(20, 20);
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = 2;
            var stats = new (string key, string title)[]
            {
                ("total_users", "Registered users"), ("new_users", "New registrations"), ("active_users", "Active users"),
                ("restricted", "Suspended / banned"), ("friendships", "Friendships"), ("conversations", "Conversations"),
                ("messages", "Messages"), ("reports_pending", "Pending reports"), ("reports_resolved", "Reports resolved"),
                ("appeals_pending", "Pending appeals"), ("lessons_completed", "Completed lessons"), ("learning_activity", "Learning activity"),
            };
            var cards = new AdminStatCardView[stats.Length];
            for (int i = 0; i < stats.Length; i++)
            {
                var go = P.Instantiate(prefabs.StatCard, grid.transform, "Stat_" + stats[i].key);
                cards[i] = go.GetComponent<AdminStatCardView>();
                go.transform.Find("Title").GetComponent<TMP_Text>().text = stats[i].title;
                P.Set(cards[i], ("key", stats[i].key));
                P.RecordOverrides(go);
            }
            var reg = Chart(content, "RegistrationsChart", "New users per day");
            var msg = Chart(content, "MessagesChart", "Messages per day");
            var definitions = TextCard(content, prefabs, "Definitions");
            var view = root.AddComponent<OverviewSection>();
            P.Set(view, ("loadingIndicator", loading), ("stateLabel", state), ("periodChips", period), ("cards", cards),
                ("registrationsChart", reg), ("messagesChart", msg), ("definitions", definitions));
            return view;
        }

        private static AdminSection BuildUsers(Transform parent)
        {
            var (root, content) = Section(parent, "UsersSection");
            var search = Search(content, "Search", "Search username, display name or exact user ID", 60);
            var status = ChipStrip(content, "StatusFilter", StatusOptions);
            var joined = ChipStrip(content, "JoinedFilter", JoinedOptions);
            var total = Total(content);
            var (loading, state) = States(content);
            var list = List(content, "List");
            var more = LoadMore(content);
            var view = root.AddComponent<UsersSection>();
            P.Set(view, ("loadingIndicator", loading), ("stateLabel", state), ("searchInput", search), ("statusChips", status),
                ("joinedChips", joined), ("listRoot", list), ("loadMoreButton", more), ("totalLabel", total));
            AddUserManagement(view);
            root.SetActive(false);
            return view;
        }

        private static AdminSection BuildReports(Transform parent)
        {
            var (root, content) = Section(parent, "ReportsSection");
            var mode = ChipStrip(content, "Mode", new[] { ("Reports", "reports"), ("Appeals", "appeals") });
            var status = ChipStrip(content, "StatusFilter", new[] { ("Pending", "pending"), ("Under review", "under_review"), ("Actioned", "actioned"),
                ("Resolved", "resolved"), ("Dismissed", "dismissed"), ("All", "all") });
            var kind = ChipStrip(content, "KindFilter", new[] { ("All types", "all"), ("Messages", "message"), ("Users", "user") });
            var appeals = ChipStrip(content, "AppealFilter", new[] { ("Pending", "pending"), ("Accepted", "accepted"), ("Rejected", "rejected"), ("All", "all") });
            var search = Search(content, "Search", "Search reported username", 30);
            var total = Total(content);
            var (loading, state) = States(content);
            var list = List(content, "List");
            var more = LoadMore(content);
            var view = root.AddComponent<ReportsSection>();
            P.Set(view, ("loadingIndicator", loading), ("stateLabel", state), ("modeChips", mode), ("statusChips", status), ("kindChips", kind),
                ("appealChips", appeals), ("searchInput", search), ("listRoot", list), ("loadMoreButton", more), ("totalLabel", total));
            root.SetActive(false);
            return view;
        }

        private static AdminSection BuildCommunity(Transform parent, Prefabs prefabs)
        {
            var (root, content) = Section(parent, "CommunitySection");
            var privacy = TextCard(content, prefabs, "PrivacyNote");
            var mode = ChipStrip(content, "Mode", new[] { ("Reported messages", "reported"), ("Conversations", "conversations"), ("With reports", "reported_conversations") });
            var search = Search(content, "Search", "Search by username", 30);
            var total = Total(content);
            var (loading, state) = States(content);
            var list = List(content, "List");
            var more = LoadMore(content);
            var view = root.AddComponent<CommunitySection>();
            P.Set(view, ("loadingIndicator", loading), ("stateLabel", state), ("modeChips", mode), ("searchInput", search),
                ("listRoot", list), ("loadMoreButton", more), ("totalLabel", total), ("privacyNote", privacy));
            root.SetActive(false);
            return view;
        }

        private static AdminSection BuildContent(Transform parent, Prefabs prefabs)
        {
            var (root, content) = Section(parent, "ContentSection");
            var info = TextCard(content, prefabs, "Info");
            var (loading, state) = States(content);
            var list = List(content, "List");
            var view = root.AddComponent<ContentSection>();
            P.Set(view, ("loadingIndicator", loading), ("stateLabel", state), ("listRoot", list), ("info", info));
            root.SetActive(false);
            return view;
        }

        private static AdminSection BuildAnalytics(Transform parent, Prefabs prefabs)
        {
            var (root, content) = Section(parent, "AnalyticsSection");
            var period = ChipStrip(content, "Period", new[] { ("Last 7 days", "7"), ("Last 30 days", "30"), ("Last 90 days", "90") }, 84, 1);
            var (loading, state) = States(content);
            C.Header(content, "UserHeader", "Users");
            var active = Chart(content, "ActiveChart", "Daily active users");
            var reg = Chart(content, "RegistrationsChart", "New users");
            C.Header(content, "CommunityHeader", "Community");
            var messages = Chart(content, "MessagesChart", "Messages sent");
            var reports = Chart(content, "ReportsChart", "Reports submitted");
            C.Header(content, "CategoriesHeader", "Report categories");
            var categories = List(content, "Categories");
            C.Header(content, "LearningHeader", "Learning");
            var lessons = Chart(content, "LessonsChart", "Lessons completed");
            var quiz = TextCard(content, prefabs, "Quiz");
            C.Header(content, "UnitsHeader", "Progress by unit");
            var units = List(content, "Units");
            var definitions = TextCard(content, prefabs, "Definitions");
            var view = root.AddComponent<AnalyticsSection>();
            P.Set(view, ("loadingIndicator", loading), ("stateLabel", state), ("periodChips", period), ("activeChart", active),
                ("registrationsChart", reg), ("lessonsChart", lessons), ("messagesChart", messages), ("reportsChart", reports),
                ("categoriesRoot", categories), ("unitsRoot", units), ("quizCard", quiz), ("definitions", definitions));
            root.SetActive(false);
            return view;
        }

        private static AdminSection BuildAudit(Transform parent)
        {
            var (root, content) = Section(parent, "AuditSection");
            var actions = ChipStrip(content, "ActionFilter", new[] { ("All", ""), ("Users", "user."), ("Reports", "report."), ("Messages", "message."),
                ("Appeals", "appeal."), ("Lessons", "lesson."), ("Units", "unit."), ("Categories", "category.") });
            var search = Search(content, "Search", "Search target id, action or reason", 60);
            var total = Total(content);
            var (loading, state) = States(content);
            var list = List(content, "List");
            var more = LoadMore(content);
            var view = root.AddComponent<AuditSection>();
            P.Set(view, ("loadingIndicator", loading), ("stateLabel", state), ("actionChips", actions), ("searchInput", search),
                ("listRoot", list), ("loadMoreButton", more), ("totalLabel", total));
            root.SetActive(false);
            return view;
        }

        private static AdminSection BuildSettings(Transform parent)
        {
            var (root, content) = Section(parent, "SettingsSection");
            var (loading, state) = States(content);
            var cards = List(content, "Cards");
            C.Header(content, "CategoriesHeader", "Report categories");
            var categories = List(content, "Categories");
            var block = P.Block(content, "NewCategory", 100);
            var (newCategory, _) = C.SmallButton(block.transform, "NewCategoryButton", "New category", true);
            P.Place(newCategory.gameObject, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(420, 76));
            var view = root.AddComponent<SettingsSection>();
            P.Set(view, ("loadingIndicator", loading), ("stateLabel", state), ("cardsRoot", cards), ("categoriesRoot", categories),
                ("newCategoryButton", newCategory));
            root.SetActive(false);
            return view;
        }

        private static UserDetailPanel BuildUserPanel(Transform parent, Prefabs prefabs)
        {
            var panel = Overlay(parent, "UserDetailPanel");
            var close = C.CircleButton(panel.transform, "CloseButton", RoadmapSpriteFactory.ChevronLeft, new Vector2(0, 1), new Vector2(Side + 52, -92), 104, 48);
            var avatar = P.Instantiate(prefabs.Avatar, panel.transform, "Avatar");
            P.Place(avatar, new Vector2(0, 1), new Vector2(232, -100), new Vector2(150, 150));
            P.RecordOverrides(avatar);
            var name = C.Label(panel.transform, "Name", "Display name", P.headingFont, 42, ThemeRole.TextPrimary, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(name.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(330, -100), new Vector2(-Side, -30));
            C.OneLine(name);
            var handle = C.Label(panel.transform, "Handle", "@username", P.bodyFont, 28, ThemeRole.Accent, TextAlignmentOptions.TopLeft);
            P.SetAnchors(handle.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(330, -150), new Vector2(-Side, -104));
            C.OneLine(handle);
            var (statusBadge, statusLabel) = Pill(panel.transform, "Status", new Vector2(0, 1), new Vector2(330 + 170, -186), new Vector2(340, 54));
            var (_, content) = P.ScrollView(panel.transform, "Scroll", 0, 190, 0, 230);
            C.VerticalList(content.gameObject, 16, new RectOffset((int)Side, (int)Side, 10, 40), true);
            var loading = C.Spinner(panel.transform, "Loading", new Vector2(0.5f, 0.55f), Vector2.zero, 90);
            var error = C.Label(panel.transform, "Error", "", P.bodyFont, 30, ThemeRole.Error, TextAlignmentOptions.Center);
            P.SetAnchors(error.gameObject, new Vector2(0, 0.4f), new Vector2(1, 0.5f), new Vector2(Side, 0), new Vector2(-Side, 0));

            var footer = Footer(panel.transform, 190);
            var (warn, _) = FooterButton(footer, "TakeActionButton", "Take action", true);
            var (reactivate, _) = FooterButton(footer, "ReactivateButton", "Reactivate", false);
            var (delete, deleteLabel) = FooterButton(footer, "DeleteButton", "Delete", false);
            deleteLabel.color = P.Hex("#FF7A8A");
            C.Role(deleteLabel, ThemeRole.Error);
            var note = C.Label(panel.transform, "ProtectedNote", "Owner and staff accounts are protected.", P.bodyFont, 24, ThemeRole.TextSecondary, TextAlignmentOptions.Center);
            P.SetAnchors(note.gameObject, new Vector2(0, 0), new Vector2(1, 0), new Vector2(Side, 150), new Vector2(-Side, 186));

            var view = panel.AddComponent<UserDetailPanel>();
            P.Set(view, ("closeButton", close), ("avatar", avatar.GetComponent<AvatarView>()), ("nameLabel", name), ("handleLabel", handle),
                ("statusLabel", statusLabel), ("statusBadge", statusBadge), ("contentRoot", content), ("loadingIndicator", loading),
                ("errorLabel", error), ("warnButton", warn), ("reactivateButton", reactivate), ("deleteButton", delete), ("protectedNote", note));
            panel.SetActive(false);
            return view;
        }

        private static ReportDetailPanel BuildReportPanel(Transform parent)
        {
            var panel = Overlay(parent, "ReportDetailPanel");
            var close = C.CircleButton(panel.transform, "CloseButton", RoadmapSpriteFactory.ChevronLeft, new Vector2(0, 1), new Vector2(Side + 52, -92), 104, 48);
            var title = C.Label(panel.transform, "Title", "Report", P.headingFont, 40, ThemeRole.TextPrimary, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(title.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(190, -100), new Vector2(-Side, -30));
            C.OneLine(title);
            var (statusBadge, statusLabel) = Pill(panel.transform, "Status", new Vector2(0, 1), new Vector2(190 + 140, -136), new Vector2(280, 54));
            var (reporter, _) = C.SmallButton(panel.transform, "ReporterButton", "Reporter", false);
            P.SetAnchors(reporter.gameObject, new Vector2(0, 1), new Vector2(0.5f, 1), new Vector2(Side, -260), new Vector2(-8, -186));
            var (reported, _) = C.SmallButton(panel.transform, "ReportedButton", "Reported user", false);
            P.SetAnchors(reported.gameObject, new Vector2(0.5f, 1), new Vector2(1, 1), new Vector2(8, -260), new Vector2(-Side, -186));

            var (_, content) = P.ScrollView(panel.transform, "Scroll", 0, 580, 0, 276);
            C.VerticalList(content.gameObject, 14, new RectOffset((int)Side, (int)Side, 8, 30), true);
            var loading = C.Spinner(panel.transform, "Loading", new Vector2(0.5f, 0.6f), Vector2.zero, 90);
            var error = C.Label(panel.transform, "Error", "", P.bodyFont, 30, ThemeRole.Error, TextAlignmentOptions.Center);
            P.SetAnchors(error.gameObject, new Vector2(0, 0.5f), new Vector2(1, 0.6f), new Vector2(Side, 0), new Vector2(-Side, 0));

            var footer = P.UI("Footer", panel.transform);
            P.SetAnchors(footer, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 580));
            C.Role(P.AddImage(footer, null, RoadmapTheme.BarBackground), ThemeRole.Bar).raycastTarget = true;
            C.VerticalList(footer, 12, new RectOffset((int)Side, (int)Side, 16, 24), false);
            var note = P.CreateFormField(footer.transform, "Note", "Internal note (moderators only)", "Write a note about this report…", 2000, true);
            var row1 = ButtonRow(footer.transform, "Row1");
            var (saveNote, _) = FooterButton(row1, "SaveNoteButton", "Save note", false);
            var (review, _) = FooterButton(row1, "ReviewButton", "Under review", false);
            var (message, messageLabel) = FooterButton(row1, "MessageButton", "Remove message", false);
            var row2 = ButtonRow(footer.transform, "Row2");
            var (dismiss, _) = FooterButton(row2, "DismissButton", "Dismiss", false);
            var (resolve, _) = FooterButton(row2, "ResolveButton", "Resolve", false);
            var (action, _) = FooterButton(row2, "ActionButton", "Take action", true);

            var view = panel.AddComponent<ReportDetailPanel>();
            P.Set(view, ("closeButton", close), ("titleLabel", title), ("statusLabel", statusLabel), ("statusBadge", statusBadge),
                ("contentRoot", content), ("loadingIndicator", loading), ("errorLabel", error), ("noteField", note), ("saveNoteButton", saveNote),
                ("reviewButton", review), ("dismissButton", dismiss), ("resolveButton", resolve), ("actionButton", action),
                ("messageButton", message), ("messageButtonLabel", messageLabel), ("reporterButton", reporter), ("reportedButton", reported));
            panel.SetActive(false);
            return view;
        }

        private static AdminDialog BuildDialog(Transform parent, Prefabs prefabs)
        {
            var panel = P.UI("Dialog", parent);
            P.Stretch(panel);
            C.Role(P.AddImage(panel, null, new Color(0.05f, 0.02f, 0.1f, 0.75f)), ThemeRole.None).raycastTarget = true;
            var card = P.UI("Card", panel.transform);
            P.Stretch(card, 30, 110, 30, 110);
            P.Card(card, 1.1f, P.Hex("#2F2150")).raycastTarget = true;

            var (_, content) = P.ScrollView(card.transform, "Scroll", 0, 200, 0, 20);
            C.VerticalList(content.gameObject, 16, new RectOffset(44, 44, 24, 30), true);
            var title = C.Label(content, "Title", "Title", P.headingFont, 44, ThemeRole.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            var body = C.Label(content, "Body", "Body", P.bodyFont, 30, ThemeRole.TextSecondary, TextAlignmentOptions.TopLeft);
            body.textWrappingMode = TextWrappingModes.Normal;
            body.richText = false;
            var f1 = P.CreateFormField(content, "Field1", "Reason", "", 1000, true);
            var f2 = P.CreateFormField(content, "Field2", "Field", "", 200, false);
            var f3 = P.CreateFormField(content, "Field3", "Field", "", 200, false);

            var options = P.Block(content, "Options", 3 * 80 + 2 * 14);
            var grid = options.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(290, 80);
            grid.spacing = new Vector2(14, 14);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 3;
            var group = options.AddComponent<ToggleGroup>();
            var chips = new ChipToggleView[9];
            for (int i = 0; i < chips.Length; i++)
            {
                chips[i] = P.Chip(options.transform, "Option" + i, "Option", "option" + i, group, 0);
                var label = chips[i].transform.Find("Label").GetComponent<TMP_Text>();
                label.enableAutoSizing = true;
                label.fontSizeMin = 18;
                label.fontSizeMax = 30;
            }

            var toggleRow = SwitchRow(content, prefabs.Toggle, "ToggleRow", "Active", "", out var toggle);
            var toggleLabel = toggleRow.transform.Find("Title").GetComponent<TMP_Text>();
            var error = C.Label(content, "Error", "", P.bodyFont, 28, ThemeRole.Error, TextAlignmentOptions.TopLeft);

            var footer = P.UI("Footer", card.transform);
            P.SetAnchors(footer, new Vector2(0, 0), new Vector2(1, 0), new Vector2(40, 30), new Vector2(-40, 170));
            var cancel = P.CreatePressableButton(footer.transform, "CancelButton", "Cancel", P.Hex("#3A2860"), P.Hex("#1A1222"), RoadmapTheme.Accent, RoadmapTheme.CardBorder);
            P.SetAnchors(cancel.gameObject, new Vector2(0, 0), new Vector2(0.5f, 1), Vector2.zero, new Vector2(-14, 0));
            var confirm = P.CreatePressableButton(footer.transform, "ConfirmButton", "Confirm", RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            P.SetAnchors(confirm.gameObject, new Vector2(0.5f, 0), new Vector2(1, 1), new Vector2(14, 0), Vector2.zero);
            var confirmFace = confirm.transform.Find("Face").GetComponent<Image>();
            C.Role(confirmFace, ThemeRole.None);
            var busy = C.Spinner(card.transform, "Busy", new Vector2(1, 1), new Vector2(-70, -70), 56);
            busy.SetActive(false);

            var view = panel.AddComponent<AdminDialog>();
            P.Set(view, ("titleLabel", title), ("bodyLabel", body),
                ("field1", f1), ("field1Label", f1.transform.Find("Label").GetComponent<TMP_Text>()),
                ("field2", f2), ("field2Label", f2.transform.Find("Label").GetComponent<TMP_Text>()),
                ("field3", f3), ("field3Label", f3.transform.Find("Label").GetComponent<TMP_Text>()),
                ("optionsRow", options), ("optionChips", chips), ("toggleRow", toggleRow), ("toggleLabel", toggleLabel), ("toggle", toggle),
                ("errorLabel", error), ("confirmButton", confirm), ("confirmLabel", confirm.transform.Find("Face/Label").GetComponent<TMP_Text>()),
                ("confirmFace", confirmFace), ("cancelButton", cancel), ("cancelLabel", cancel.transform.Find("Face/Label").GetComponent<TMP_Text>()),
                ("busyIndicator", busy));
            panel.SetActive(false);
            return view;
        }

        private static void BuildNotice(Prefabs prefabs)
        {
            var (canvas, safe) = Canvas();
            var header = P.UI("Header", safe.transform);
            P.SetAnchors(header, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -160), Vector2.zero);
            var headerTitle = C.Label(header.transform, "Title", "Your account", P.headingFont, 48, ThemeRole.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            P.Stretch(headerTitle.gameObject, 160, 0, 160, 0);
            var refresh = C.CircleButton(header.transform, "RefreshButton", P.target, new Vector2(1, 0.5f), new Vector2(-Side - 52, 0), 104, 50);

            var (_, content) = P.ScrollView(safe.transform, "Scroll", 0, 0, 0, 160);
            C.VerticalList(content.gameObject, 22, new RectOffset(60, 60, 20, 200), true);
            var iconBlock = P.Block(content, "Icon", 200);
            C.Role(P.Shape(iconBlock.transform, "Shield", RoadmapSpriteFactory.Shield, RoadmapTheme.CardIconCircle, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(180, 180)), ThemeRole.AccentSoft);
            var title = C.Label(content, "Title", "Your account", P.headingFont, 50, ThemeRole.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            title.textWrappingMode = TextWrappingModes.Normal;
            var message = C.Label(content, "Message", "", P.bodyFont, 32, ThemeRole.TextSecondary, TextAlignmentOptions.Center);
            message.textWrappingMode = TextWrappingModes.Normal;
            message.richText = false;
            var warnings = List(content, "Warnings");

            var appeal = P.UI("AppealSection", content);
            C.VerticalList(appeal, 14, new RectOffset(0, 0, 10, 0), false);
            C.Header(appeal.transform, "AppealHeader", "Appeal");
            var appealStatus = C.SectionNote(appeal.transform, "AppealStatus", "");
            var appealField = P.CreateFormField(appeal.transform, "Appeal", "Your explanation", "What happened? Why should we restore your account?", 1000, true);
            var submitBlock = P.Block(appeal.transform, "SubmitBlock", 140);
            var submit = P.CreatePressableButton(submitBlock.transform, "SubmitAppealButton", "Send appeal", RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white);
            P.Stretch(submit.gameObject, 0, 0, 0, 0);

            Button BigButton(string name, string label, bool primary)
            {
                var block = P.Block(content, name + "Block", 140);
                var b = primary
                    ? P.CreatePressableButton(block.transform, name, label, RoadmapTheme.CompletedFace, RoadmapTheme.CompletedShadow, Color.white)
                    : P.CreatePressableButton(block.transform, name, label, P.Hex("#3A2860"), P.Hex("#1A1222"), RoadmapTheme.Accent, RoadmapTheme.CardBorder);
                P.Stretch(b.gameObject);
                return b;
            }
            var acknowledge = BigButton("AcknowledgeButton", "I understand", true);
            var cont = BigButton("ContinueButton", "Continue", true);
            var logout = BigButton("LogOutButton", "Log out", false);
            logout.gameObject.AddComponent<LogoutButton>();
            var loading = C.Spinner(safe.transform, "Loading", new Vector2(0.5f, 0.5f), Vector2.zero, 90);

            var controller = canvas.AddComponent<AccountNoticeController>();
            P.Set(controller, ("titleLabel", title), ("messageLabel", message), ("warningsRoot", warnings),
                ("cardPrefab", prefabs.TextCard.GetComponent<AdminTextCardView>()), ("appealSection", appeal), ("appealField", appealField),
                ("submitAppealButton", submit), ("appealStatusLabel", appealStatus), ("acknowledgeButton", acknowledge),
                ("continueButton", cont), ("refreshButton", refresh), ("logoutButton", logout.transform.parent.gameObject),
                ("loadingIndicator", loading));
        }

        private static (GameObject canvas, GameObject safe) Canvas()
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
            C.Role(P.AddImage(background, null, RoadmapTheme.Background), ThemeRole.Background);
            var glows = P.UI("BackgroundGlows", canvasGo.transform);
            P.Stretch(glows);
            C.Role(P.Shape(glows.transform, "Glow", P.glow, P.WithAlpha(RoadmapTheme.CompletedFace, 0.14f), new Vector2(0.2f, 0.85f), Vector2.zero, new Vector2(1100, 1100)), ThemeRole.Completed);
            var safe = P.UI("SafeArea", canvasGo.transform);
            P.Stretch(safe);
            safe.AddComponent<SafeAreaFitter>();
            return (canvasGo, safe);
        }

        private static GameObject Overlay(Transform parent, string name)
        {
            var panel = P.UI(name, parent);
            P.Stretch(panel);
            C.Role(P.AddImage(panel, null, RoadmapTheme.Background), ThemeRole.Background).raycastTarget = true;
            return panel;
        }

        private static AdminChipGroup ChipStrip(Transform parent, string name, (string label, string value)[] items, float height = 84, int selected = 0)
        {
            var root = P.UI(name, parent);
            var le = root.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = height;
            var scroll = root.AddComponent<ScrollRect>();
            scroll.horizontal = true;
            scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            var viewport = P.UI("Viewport", root.transform);
            P.Stretch(viewport);
            viewport.AddComponent<RectMask2D>();
            P.AddImage(viewport, null, new Color(0, 0, 0, 0)).raycastTarget = true;
            var content = P.UI("Chips", viewport.transform);
            var rt = P.Rect(content);
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 0.5f);
            rt.sizeDelta = Vector2.zero;
            var layout = content.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 12;
            layout.padding = new RectOffset(0, 0, 6, 6);
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            content.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = P.Rect(viewport);
            scroll.content = rt;

            var buttons = new Button[items.Length];
            var backgrounds = new Image[items.Length];
            var labels = new TMP_Text[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                var chip = P.UI("Chip_" + (string.IsNullOrEmpty(items[i].value) ? "all" : items[i].value.TrimEnd('.')), content.transform);
                var chipLe = chip.AddComponent<LayoutElement>();
                chipLe.preferredWidth = 56 + items[i].label.Length * 19;
                chipLe.preferredHeight = height - 12;
                var bg = P.AddSliced(chip, i == selected ? RoadmapTheme.CompletedFace : RoadmapTheme.PillBackground, 1.8f);
                bg.raycastTarget = true;
                C.Role(bg, ThemeRole.None);
                var label = C.Label(chip.transform, "Label", items[i].label, P.bodyFont, 28, ThemeRole.None, TextAlignmentOptions.Center, FontStyles.Bold);
                P.Stretch(label.gameObject, 10, 0, 10, 0);
                label.color = i == selected ? Color.white : RoadmapTheme.TextSecondary;
                C.OneLine(label);
                var button = chip.AddComponent<Button>();
                button.targetGraphic = bg;
                button.transition = Selectable.Transition.None;
                buttons[i] = button;
                backgrounds[i] = bg;
                labels[i] = label;
            }
            var group = root.AddComponent<AdminChipGroup>();
            P.Set(group, ("buttons", buttons.Cast<Object>().ToArray()), ("backgrounds", backgrounds.Cast<Object>().ToArray()),
                ("labels", labels.Cast<Object>().ToArray()), ("selectedIndex", selected));
            var so = new SerializedObject(group);
            var values = so.FindProperty("values");
            values.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++) values.GetArrayElementAtIndex(i).stringValue = items[i].value;
            so.ApplyModifiedPropertiesWithoutUndo();
            return group;
        }

        private static TMP_InputField Search(Transform parent, string name, string placeholder, int limit)
        {
            var block = P.Block(parent, name, 104);
            var (go, input) = C.InputBox(block.transform, "Input", placeholder, limit, TMP_InputField.LineType.SingleLine, RoadmapSpriteFactory.Search);
            P.Stretch(go);
            return input;
        }

        private static TMP_Text Total(Transform parent)
        {
            var block = P.Block(parent, "Total", 44);
            var label = C.Label(block.transform, "Label", "", P.bodyFont, 26, ThemeRole.TextSecondary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            P.Stretch(label.gameObject, 4, 0, 0, 0);
            return label;
        }

        private static (GameObject loading, TMP_Text state) States(Transform parent)
        {
            var block = P.Block(parent, "Loading", 100);
            C.Spinner(block.transform, "Spinner", new Vector2(0.5f, 0.5f), Vector2.zero, 70);
            var state = C.SectionNote(parent, "State", "");
            state.alignment = TextAlignmentOptions.Center;
            state.gameObject.SetActive(false);
            return (block, state);
        }

        private static RectTransform List(Transform parent, string name)
        {
            var go = P.UI(name, parent);
            C.VerticalList(go, 14, new RectOffset(0, 0, 0, 0), false);
            return P.Rect(go);
        }

        private static Button LoadMore(Transform parent)
        {
            var block = P.Block(parent, "LoadMore", 100);
            var (button, _) = C.SmallButton(block.transform, "LoadMoreButton", "Load more", false);
            P.Place(button.gameObject, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(420, 76));
            block.SetActive(true);
            button.gameObject.SetActive(false);
            return button;
        }

        private static AdminTextCardView TextCard(Transform parent, Prefabs prefabs, string name)
        {
            var go = P.Instantiate(prefabs.TextCard, parent, name);
            P.RecordOverrides(go);
            return go.GetComponent<AdminTextCardView>();
        }

        private static AdminBarChart Chart(Transform parent, string name, string title)
        {
            var root = P.Block(parent, name, 430);
            P.Card(root, 1.4f);
            var titleLabel = C.Label(root.transform, "Title", title, P.bodyFont, 28, ThemeRole.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            P.SetAnchors(titleLabel.gameObject, new Vector2(0, 1), new Vector2(0.6f, 1), new Vector2(28, -64), new Vector2(0, -20));
            C.OneLine(titleLabel);
            var total = C.Label(root.transform, "Total", "0", P.bodyFont, 26, ThemeRole.Accent, TextAlignmentOptions.TopRight, FontStyles.Bold);
            P.SetAnchors(total.gameObject, new Vector2(0.6f, 1), new Vector2(1, 1), new Vector2(0, -64), new Vector2(-28, -20));
            C.OneLine(total);
            var max = C.Label(root.transform, "Max", "", P.bodyFont, 21, ThemeRole.TextSecondary, TextAlignmentOptions.TopRight);
            P.SetAnchors(max.gameObject, new Vector2(0.5f, 1), new Vector2(1, 1), new Vector2(0, -96), new Vector2(-28, -64));

            var bars = P.UI("Bars", root.transform);
            P.SetAnchors(bars, new Vector2(0, 0), new Vector2(1, 1), new Vector2(28, 60), new Vector2(-28, -104));
            var layout = bars.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 3;
            layout.childAlignment = TextAnchor.LowerCenter;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var template = P.UI("BarTemplate", bars.transform);
            var bar = P.AddSliced(template, RoadmapTheme.CompletedFace, 8f);
            C.Role(bar, ThemeRole.Completed);
            var barLe = template.AddComponent<LayoutElement>();
            barLe.preferredHeight = 4;
            barLe.flexibleWidth = 1;
            template.SetActive(false);

            var start = C.Label(root.transform, "Start", "", P.bodyFont, 21, ThemeRole.TextSecondary, TextAlignmentOptions.BottomLeft);
            P.SetAnchors(start.gameObject, new Vector2(0, 0), new Vector2(0.5f, 0), new Vector2(28, 16), new Vector2(0, 52));
            var end = C.Label(root.transform, "End", "", P.bodyFont, 21, ThemeRole.TextSecondary, TextAlignmentOptions.BottomRight);
            P.SetAnchors(end.gameObject, new Vector2(0.5f, 0), new Vector2(1, 0), new Vector2(0, 16), new Vector2(-28, 52));
            var empty = C.Label(root.transform, "Empty", "No activity in this period", P.bodyFont, 26, ThemeRole.TextSecondary, TextAlignmentOptions.Center);
            P.SetAnchors(empty.gameObject, new Vector2(0, 0.3f), new Vector2(1, 0.6f), Vector2.zero, Vector2.zero);
            empty.gameObject.SetActive(false);

            var chart = root.AddComponent<AdminBarChart>();
            P.Set(chart, ("titleLabel", titleLabel), ("totalLabel", total), ("barsRoot", P.Rect(bars)), ("barTemplate", P.Rect(template)),
                ("maxLabel", max), ("startLabel", start), ("endLabel", end), ("emptyLabel", empty));
            return chart;
        }

        private static (Image badge, TMP_Text label) Pill(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var go = P.UI(name, parent);
            P.Place(go, anchor, position, size);
            var bg = P.AddSliced(go, AdminDashboardController.ActiveColor, 2.4f);
            C.Role(bg, ThemeRole.None);
            var label = C.Label(go.transform, "Label", "Active", P.bodyFont, 25, ThemeRole.None, TextAlignmentOptions.Center, FontStyles.Bold);
            label.color = Color.white;
            P.Stretch(label.gameObject, 12, 0, 12, 0);
            C.OneLine(label);
            label.enableAutoSizing = true;
            label.fontSizeMin = 16;
            label.fontSizeMax = 25;
            return (bg, label);
        }

        private static Transform Footer(Transform parent, float height)
        {
            var footer = P.UI("Footer", parent);
            P.SetAnchors(footer, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, height));
            C.Role(P.AddImage(footer, null, RoadmapTheme.BarBackground), ThemeRole.Bar).raycastTarget = true;
            var row = P.UI("Buttons", footer.transform);
            P.SetAnchors(row, new Vector2(0, 0), new Vector2(1, 0), new Vector2(Side, 30), new Vector2(-Side, 140));
            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 16;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;
            return row.transform;
        }

        private static Transform ButtonRow(Transform parent, string name)
        {
            var row = P.Block(parent, name, 96);
            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 14;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;
            return row.transform;
        }

        private static (Button, TMP_Text) FooterButton(Transform parent, string name, string text, bool filled)
        {
            var (button, label) = C.SmallButton(parent, name, text, filled);
            return (button, label);
        }

        private static GameObject SwitchRow(Transform parent, GameObject togglePrefab, string name, string title, string description, out ToggleSwitch toggle)
        {
            var row = P.Block(parent, name, 150);
            P.Card(row, 1.4f);
            var titleLabel = C.Label(row.transform, "Title", title, P.bodyFont, 32, ThemeRole.TextPrimary, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(titleLabel.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(36, 4), new Vector2(-190, -14));
            C.OneLine(titleLabel);
            var descriptionLabel = C.Label(row.transform, "Description", description, P.bodyFont, 22, ThemeRole.TextSecondary, TextAlignmentOptions.TopLeft);
            P.SetAnchors(descriptionLabel.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(36, 10), new Vector2(-190, -4));
            descriptionLabel.enableAutoSizing = true;
            descriptionLabel.fontSizeMin = 16;
            descriptionLabel.fontSizeMax = 22;
            var slot = P.UI("ToggleSlot", row.transform);
            P.Place(slot, new Vector2(1, 0.5f), new Vector2(-100, 0), new Vector2(140, 76));
            var instance = P.Instantiate(togglePrefab, slot.transform, "Switch");
            P.Stretch(instance);
            P.RecordOverrides(instance);
            toggle = instance.GetComponent<ToggleSwitch>();
            return row;
        }

        private static ToastView Toast(Transform parent)
        {
            var toast = P.UI("Toast", parent);
            P.Place(toast, new Vector2(0.5f, 0), new Vector2(0, 240), new Vector2(940, 110));
            var bg = P.AddSliced(toast, P.Hex("#4A3480"), 1.4f);
            var group = toast.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            var label = P.Text(toast.transform, "Label", "", P.bodyFont, 30, Color.white, TextAlignmentOptions.Center);
            P.Stretch(label.gameObject, 30, 0, 30, 0);
            var view = toast.AddComponent<ToastView>();
            P.Set(view, ("group", group), ("background", bg), ("label", label));
            return view;
        }
    }
}
