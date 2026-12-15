using System.Collections.Generic;
using System.IO;
using System.Text;
using SawtakBeidak.Community.UI;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.UI;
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
    internal static class CommunityPrivacyBuilder
    {
        private const string Title = "Idak Sawtak";
        private const string CommunityScenePath = "Assets/Scenes/Community.unity";
        private const string ProfileScenePath = "Assets/Scenes/Profile.unity";
        private const string RowPrefabPath = "Assets/Prefabs/Community/FollowRow.prefab";
        private const string ProfilePublicDescription = "On: only friends see your bio and your Followers and Following lists. Off: everyone can. Your name and counts are always shown.";

        [MenuItem("Idak Sawtak/Community/Apply Two Counts + Privacy Settings (keeps your edits)", priority = 195)]
        public static void Menu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            P.LoadAssets();
            EditorUtility.DisplayDialog(Title, ApplyAll(), "OK");
        }

        internal static string ApplyAll()
        {
            var log = new StringBuilder();
            log.AppendLine(PatchRowPrefab());
            log.AppendLine(PatchCommunity());
            log.AppendLine(PatchProfile());
            return log.ToString().TrimEnd();
        }

        private static string PatchRowPrefab()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RowPrefabPath);
            if (prefab == null) return "FollowRow prefab: not found (run Apply Followers first).";
            var view = prefab.GetComponent<FollowRowView>();
            var so = new SerializedObject(view);
            var prop = so.FindProperty("followingLabel");
            if (prop == null || prop.objectReferenceValue != null) return "FollowRow prefab: already up to date.";
            var button = so.FindProperty("followingButton").objectReferenceValue as Button;
            var label = button != null ? button.GetComponentInChildren<TMP_Text>(true) : null;
            if (label == null) return "FollowRow prefab: Following button label not found (skipped).";
            prop.objectReferenceValue = label;
            so.ApplyModifiedPropertiesWithoutUndo();
            var badge = so.FindProperty("friendsBadge").objectReferenceValue as GameObject;
            if (badge != null) badge.SetActive(false);
            PrefabUtility.SavePrefabAsset(prefab);
            return "FollowRow prefab: the Following button now also shows Friends.";
        }

        private static string PatchCommunity()
        {
            if (!File.Exists(CommunityScenePath)) return "Community: scene not found.";
            var scene = FollowersBuilder.OpenForPatch(CommunityScenePath);
            var notes = new List<string>();
            foreach (var counts in All<SocialCountsView>(scene)) if (TwoCounts(counts)) notes.Add("profile card shows Followers and Following only");
            foreach (var list in All<FollowListPanel>(scene)) if (TwoTabs(list)) notes.Add("list panel has Followers and Following tabs only");

            var profile = FollowersBuilder.FindIn<UserProfilePanel>(scene);
            if (profile != null && RemoveInterestsLine(profile)) notes.Add("profile card: learning interests line removed, content moved up");

            var settings = FollowersBuilder.FindIn<CommunitySettingsPanel>(scene);
            if (settings != null) notes.AddRange(PatchSettings(settings));

            if (notes.Count == 0) return "Community: already up to date.";
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "Community: " + string.Join(", ", new HashSet<string>(notes)) + ".";
        }

        private static string PatchProfile()
        {
            if (!File.Exists(ProfileScenePath)) return "Profile: scene not found.";
            var scene = FollowersBuilder.OpenForPatch(ProfileScenePath);
            var notes = new List<string>();
            foreach (var counts in All<SocialCountsView>(scene)) if (TwoCounts(counts)) notes.Add("profile shows Followers and Following only");
            foreach (var list in All<FollowListPanel>(scene)) if (TwoTabs(list)) notes.Add("list panel has Followers and Following tabs only");
            int renamed = 0;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var label in root.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (label.text != "Let other learners see your profile") continue;
                    label.text = ProfilePublicDescription;
                    EditorUtility.SetDirty(label);
                    renamed++;
                }
            if (renamed > 0) notes.Add("Public Profile description explains what it shows");
            if (notes.Count == 0) return "Profile: already up to date.";
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "Profile: " + string.Join(", ", new HashSet<string>(notes)) + ".";
        }

        private static IEnumerable<T> All<T>(UnityEngine.SceneManagement.Scene scene) where T : Component
        {
            foreach (var root in scene.GetRootGameObjects())
                foreach (var c in root.GetComponentsInChildren<T>(true))
                    yield return c;
        }

        private static bool TwoCounts(SocialCountsView view)
        {
            var so = new SerializedObject(view);
            var friends = so.FindProperty("friendsButton").objectReferenceValue as Button;
            if (friends == null || !friends.gameObject.activeSelf) return false;
            friends.gameObject.SetActive(false);
            Halve(so.FindProperty("followersButton").objectReferenceValue as Component, 0f, 0.5f);
            Halve(so.FindProperty("followingButton").objectReferenceValue as Component, 0.5f, 1f);
            EditorUtility.SetDirty(view);
            return true;
        }

        private static bool TwoTabs(FollowListPanel panel)
        {
            var so = new SerializedObject(panel);
            var friends = so.FindProperty("friendsTab").objectReferenceValue as Button;
            if (friends == null || !friends.gameObject.activeSelf) return false;
            friends.gameObject.SetActive(false);
            Halve(so.FindProperty("followersTab").objectReferenceValue as Component, 0f, 0.5f);
            Halve(so.FindProperty("followingTab").objectReferenceValue as Component, 0.5f, 1f);
            EditorUtility.SetDirty(panel);
            return true;
        }

        private static void Halve(Component c, float xMin, float xMax)
        {
            if (c == null) return;
            var rect = (RectTransform)c.transform;
            Undo.RecordObject(rect, "Two columns");
            rect.anchorMin = new Vector2(xMin, rect.anchorMin.y);
            rect.anchorMax = new Vector2(xMax, rect.anchorMax.y);
            EditorUtility.SetDirty(rect);
        }

        private static bool RemoveInterestsLine(UserProfilePanel panel)
        {
            var so = new SerializedObject(panel);
            var interests = so.FindProperty("interestsLabel").objectReferenceValue as TMP_Text;
            if (interests == null || !interests.gameObject.activeSelf) return false;
            var interestsRect = (RectTransform)interests.transform;
            float freed = interestsRect.rect.height;
            float interestsTop = interestsRect.anchoredPosition.y + interestsRect.rect.height * (1f - interestsRect.pivot.y);
            foreach (var name in new[] { "mutualLabel", "counts" })
            {
                var c = so.FindProperty(name).objectReferenceValue as Component;
                if (c == null) continue;
                var rect = (RectTransform)c.transform;
                if (rect.parent != interestsRect.parent) continue;
                float top = rect.anchoredPosition.y + rect.rect.height * (1f - rect.pivot.y);
                if (top > interestsTop + 0.5f) continue;
                rect.anchoredPosition += new Vector2(0, freed + 8f);
                EditorUtility.SetDirty(rect);
            }
            interests.gameObject.SetActive(false);
            EditorUtility.SetDirty(interests.gameObject);
            return true;
        }

        private static List<string> PatchSettings(CommunitySettingsPanel panel)
        {
            var notes = new List<string>();
            var so = new SerializedObject(panel);
            var oldSwitch = so.FindProperty("publicSwitch").objectReferenceValue as ToggleSwitch;
            var content = oldSwitch != null ? FindAncestorRow(oldSwitch.transform)?.parent : null;
            if (content == null) { notes.Add("settings: privacy rows not found (skipped)"); return notes; }

            foreach (var name in new[] { "InterestsHeader", "Interests" })
            {
                var t = content.Find(name);
                if (t == null) continue;
                Object.DestroyImmediate(t.gameObject);
                notes.Add("Learning interests removed from Community profile");
            }

            if (so.FindProperty("searchableSwitch").objectReferenceValue == null)
            {
                var searchableRow = FindAncestorRow(oldSwitch.transform);
                var prefabs = C.EnsurePrefabs(false);
                var publicSwitch = C.SwitchRow(content, prefabs, "PublicRow", C.PublicTitle, C.PublicDescription);
                var publicRow = FindAncestorRow(publicSwitch.transform);
                publicRow.SetSiblingIndex(searchableRow.GetSiblingIndex());
                so.FindProperty("searchableSwitch").objectReferenceValue = oldSwitch;
                so.FindProperty("publicSwitch").objectReferenceValue = publicSwitch;
                so.ApplyModifiedPropertiesWithoutUndo();
                notes.Add("added a separate Public profile switch (Searchable profile now has its own setting)");
            }

            var texts = new Dictionary<string, string>
            {
                ["PublicRow"] = C.PublicDescription,
                ["SearchableRow"] = C.SearchableDescription,
                ["SuggestionsRow"] = C.SuggestionsDescription,
                ["MessagesRow"] = C.MessagesDescription,
            };
            foreach (var pair in texts)
            {
                var row = content.Find(pair.Key);
                if (row == null) continue;
                var description = (row.Find("Description") ?? row.Find("Texts/Description"))?.GetComponent<TMP_Text>();
                if (description != null && description.text != pair.Value)
                {
                    description.text = pair.Value;
                    EditorUtility.SetDirty(description);
                    notes.Add("privacy descriptions explain Public, Searchable, Suggestions and Messages");
                }
                if (C.FlowSwitchRow(row)) notes.Add("privacy rows: descriptions wrap at 28 px and never overlap the switches");
            }
            return notes;
        }

        private static Transform FindAncestorRow(Transform t)
        {
            for (; t != null; t = t.parent)
                if (t.name.EndsWith("Row") && t.GetComponent<LayoutElement>() != null) return t;
            return null;
        }
    }
}
