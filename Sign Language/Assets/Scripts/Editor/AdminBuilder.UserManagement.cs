using System.Collections.Generic;
using System.IO;
using SawtakBeidak.Admin.UI;
using SawtakBeidak.Theming;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using P = SawtakBeidak.EditorTools.ProfileBuilder;
using C = SawtakBeidak.EditorTools.CommunityBuilder;

namespace SawtakBeidak.EditorTools
{
    public static partial class AdminBuilder
    {
        private static readonly (string, string)[] StatusOptions = { ("All", "all"), ("Active", "active"), ("Suspended", "suspended"), ("Banned", "banned") };
        private static readonly (string, string)[] JoinedOptions = { ("Any time", "all"), ("Today", "today"), ("Last 7 days", "last_7"), ("Last 30 days", "last_30"), ("Custom dates", "custom") };
        private static readonly (string, string)[] RoleOptions = { ("All roles", "all"), ("Users", "learner"), ("Admins", "admin"), ("Owner", "owner") };
        private static readonly (string, string)[] ActivityOptions = { ("Any activity", "all"), ("Active in last 7 days", "recent"), ("Inactive", "inactive"), ("Never learned", "never") };
        private static readonly (string, string)[] SortOptions =
        {
            ("Newest", "joined_desc"), ("Oldest", "joined_asc"), ("Username A–Z", "username_asc"), ("Username Z–A", "username_desc"),
            ("Most XP", "xp_desc"), ("Least XP", "xp_asc"), ("Most followers", "followers_desc"), ("Most following", "following_desc"),
            ("Most friends", "friends_desc"), ("Recently active", "activity_desc"), ("Least recently active", "activity_asc"),
        };
        private static readonly (string, string)[] PageSizeOptions = { ("10 per page", "10"), ("25 per page", "25"), ("50 per page", "50"), ("100 per page", "100") };

        [MenuItem("Idak Sawtak/Admin/Apply User Management (keeps your edits)", priority = 204)]
        public static void UserManagementMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            P.LoadAssets();
            EditorUtility.DisplayDialog(Title, PatchUserManagement(), "OK");
        }

        internal static string PatchUserManagement()
        {
            if (!File.Exists(DashboardPath)) return "Admin Dashboard: scene not found (build it first).";
            var scene = FollowersBuilder.OpenForPatch(DashboardPath);
            var view = FollowersBuilder.FindIn<UsersSection>(scene);
            if (view == null) return "Admin Dashboard: Users section not found (skipped).";
            var notes = AddUserManagement(view);
            if (notes.Count == 0) return "Admin Dashboard: User Management is already up to date.";
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "Admin Dashboard: " + string.Join(", ", notes) + ".";
        }

        private static List<string> AddUserManagement(UsersSection view)
        {
            var notes = new List<string>();
            var so = new SerializedObject(view);
            if (so.FindProperty("previousButton").objectReferenceValue != null) return notes;
            var listRoot = so.FindProperty("listRoot").objectReferenceValue as RectTransform;
            var status = so.FindProperty("statusChips").objectReferenceValue as AdminChipGroup;
            var joined = so.FindProperty("joinedChips").objectReferenceValue as AdminChipGroup;
            var search = so.FindProperty("searchInput").objectReferenceValue as TMP_InputField;
            if (listRoot == null || status == null || joined == null) { notes.Add("Users section is missing its list or chips (skipped)"); return notes; }
            var content = listRoot.parent;

            if (search != null)
            {
                var placeholder = search.placeholder as TMP_Text;
                if (placeholder != null && placeholder.text == "Search username, name, id or email")
                {
                    placeholder.text = "Search username, display name or exact user ID";
                    EditorUtility.SetDirty(placeholder);
                }
            }

            int index = joined.transform.GetSiblingIndex() + 1;
            if (HasValue(status, "staff"))
            {
                var replacement = ChipStrip(content, "StatusFilter", StatusOptions);
                replacement.transform.SetSiblingIndex(status.transform.GetSiblingIndex());
                status.gameObject.name = "StatusFilter (old)";
                status.gameObject.SetActive(false);
                status = replacement;
                index++;
                notes.Add("status filter now Active / Suspended / Banned (old strip hidden)");
            }
            if (!HasValue(joined, "custom"))
            {
                var replacement = ChipStrip(content, "JoinedFilter", JoinedOptions);
                replacement.transform.SetSiblingIndex(joined.transform.GetSiblingIndex());
                joined.gameObject.name = "JoinedFilter (old)";
                joined.gameObject.SetActive(false);
                joined = replacement;
                index++;
                notes.Add("registration filter now Today / 7 days / 30 days / Custom (old strip hidden)");
            }
            index = joined.transform.GetSiblingIndex() + 1;

            var custom = P.UI("CustomDates", content);
            custom.transform.SetSiblingIndex(index++);
            Row(custom, 150);
            var from = LabeledInput(custom.transform, "From", "Joined from", "YYYY-MM-DD", 10, false);
            var to = LabeledInput(custom.transform, "To", "Joined until", "YYYY-MM-DD", 10, false);
            custom.SetActive(false);

            var bar = P.Block(content, "FiltersBar", 90);
            bar.transform.SetSiblingIndex(index++);
            var (filtersButton, filtersLabel) = C.SmallButton(bar.transform, "FiltersButton", "Filters", false);
            P.SetAnchors(filtersButton.gameObject, new Vector2(0, 0), new Vector2(0.48f, 1), new Vector2(0, 8), new Vector2(0, -8));
            var (clearButton, _) = C.SmallButton(bar.transform, "ClearFiltersButton", "Clear filters", false);
            P.SetAnchors(clearButton.gameObject, new Vector2(0.52f, 0), new Vector2(1, 1), new Vector2(0, 8), new Vector2(0, -8));

            var filters = P.UI("MoreFilters", content);
            filters.transform.SetSiblingIndex(index++);
            C.VerticalList(filters, 12, new RectOffset(0, 0, 0, 6), false);
            C.Header(filters.transform, "RoleHeader", "Role");
            var role = ChipStrip(filters.transform, "RoleFilter", RoleOptions);
            C.Header(filters.transform, "ActivityHeader", "Learning activity");
            var activity = ChipStrip(filters.transform, "ActivityFilter", ActivityOptions);
            var xpRow = P.UI("XpRange", filters.transform);
            Row(xpRow, 150);
            var xpMin = LabeledInput(xpRow.transform, "XpMin", "Min XP", "0", 9, true);
            var xpMax = LabeledInput(xpRow.transform, "XpMax", "Max XP", "Any", 9, true);
            var socialRow = P.UI("SocialMinimums", filters.transform);
            Row(socialRow, 150);
            var followersMin = LabeledInput(socialRow.transform, "FollowersMin", "Min followers", "0", 6, true);
            var followingMin = LabeledInput(socialRow.transform, "FollowingMin", "Min following", "0", 6, true);
            var friendsMin = LabeledInput(socialRow.transform, "FriendsMin", "Min friends", "0", 6, true);
            filters.SetActive(false);

            var sortHeader = C.Header(content, "SortHeader", "Sort by");
            sortHeader.transform.parent.SetSiblingIndex(index++);
            var sort = ChipStrip(content, "SortOrder", SortOptions);
            sort.transform.SetSiblingIndex(index++);
            var pageSize = ChipStrip(content, "PageSize", PageSizeOptions, 84, 1);
            pageSize.transform.SetSiblingIndex(index++);

            var pager = P.Block(content, "Pager", 100);
            pager.transform.SetSiblingIndex(listRoot.GetSiblingIndex() + 1);
            var (previous, _) = C.SmallButton(pager.transform, "PreviousButton", "Previous", false);
            P.SetAnchors(previous.gameObject, new Vector2(0, 0), new Vector2(0.28f, 1), new Vector2(0, 12), new Vector2(0, -12));
            var (next, _) = C.SmallButton(pager.transform, "NextButton", "Next", true);
            P.SetAnchors(next.gameObject, new Vector2(0.72f, 0), new Vector2(1, 1), new Vector2(0, 12), new Vector2(0, -12));
            var pageLabel = C.Label(pager.transform, "PageLabel", "", P.bodyFont, 26, ThemeRole.TextSecondary, TextAlignmentOptions.Center, FontStyles.Bold);
            P.SetAnchors(pageLabel.gameObject, new Vector2(0.28f, 0), new Vector2(0.72f, 1), new Vector2(10, 0), new Vector2(-10, 0));
            pageLabel.enableAutoSizing = true;
            pageLabel.fontSizeMin = 16;
            pageLabel.fontSizeMax = 26;

            P.Set(view, ("statusChips", status), ("joinedChips", joined), ("filtersButton", filtersButton), ("filtersButtonLabel", filtersLabel),
                ("filtersRoot", filters), ("clearFiltersButton", clearButton), ("roleChips", role), ("activityChips", activity),
                ("customDatesRoot", custom), ("joinedFromInput", from), ("joinedToInput", to), ("xpMinInput", xpMin), ("xpMaxInput", xpMax),
                ("followersMinInput", followersMin), ("followingMinInput", followingMin), ("friendsMinInput", friendsMin),
                ("sortChips", sort), ("pageSizeChips", pageSize), ("previousButton", previous), ("nextButton", next), ("pageLabel", pageLabel));
            notes.Add("added role / activity / XP / followers filters, custom dates, sorting, page size and Previous / Next");
            return notes;
        }

        private static bool HasValue(AdminChipGroup chips, string value)
        {
            var values = new SerializedObject(chips).FindProperty("values");
            for (int i = 0; i < values.arraySize; i++)
                if (values.GetArrayElementAtIndex(i).stringValue == value) return true;
            return false;
        }

        private static void Row(GameObject go, float height)
        {
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = height;
            var layout = go.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 16;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;
        }

        private static TMP_InputField LabeledInput(Transform parent, string name, string caption, string placeholder, int limit, bool numeric)
        {
            var cell = P.UI(name, parent);
            var label = C.Label(cell.transform, "Caption", caption, P.bodyFont, 24, ThemeRole.TextSecondary, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            P.SetAnchors(label.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(4, -40), new Vector2(0, 0));
            C.OneLine(label);
            var (box, input) = C.InputBox(cell.transform, "Input", placeholder, limit, TMP_InputField.LineType.SingleLine, null);
            P.SetAnchors(box, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, 0), new Vector2(0, -46));
            if (numeric)
            {
                var so = new SerializedObject(input);
                so.FindProperty("m_ContentType").intValue = (int)TMP_InputField.ContentType.IntegerNumber;
                so.FindProperty("m_CharacterValidation").intValue = (int)TMP_InputField.CharacterValidation.Integer;
                so.FindProperty("m_KeyboardType").intValue = (int)TouchScreenKeyboardType.NumberPad;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            return input;
        }
    }
}
