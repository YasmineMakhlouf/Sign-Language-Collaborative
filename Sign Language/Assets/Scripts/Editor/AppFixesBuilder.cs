using System;
using System.IO;
using System.Linq;
using System.Text;
using SawtakBeidak.Community.UI;
using SawtakBeidak.Games;
using SawtakBeidak.Learning.Recognition;
using SawtakBeidak.Notifications;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using P = SawtakBeidak.EditorTools.ProfileBuilder;

namespace SawtakBeidak.EditorTools
{
    public static class AppFixesBuilder
    {
        private const string Title = "App fixes";
        private const string GamesScene = "Assets/Scenes/Games.unity";
        private const string NotificationsScene = "Assets/Scenes/Notifications.unity";
        private const string CommunityScene = "Assets/Scenes/Community.unity";

        [MenuItem("Idak Sawtak/Fixes/Apply App Fixes (keeps your edits)", priority = 230)]
        public static void ApplyMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string returnTo = SceneManager.GetActiveScene().path;
            var report = new StringBuilder();
            try
            {
                P.LoadAssets();
                int sprites = VocabularySpriteImporter.ReimportAll();
                report.AppendLine(sprites > 0 ? $"• Vocabulary: {sprites} illustrations imported as sprites (Assets/Resources/Vocabulary)."
                                              : "• Vocabulary: no illustrations found in Assets/Resources/Vocabulary.");
                PatchMissingLetter(report);
                PatchNotifications(report);
                PatchCommunity(report);
                PatchTextAndTouchTargets(report);
                PatchLettersCardIcon(report);
                AssetDatabase.SaveAssets();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                report.AppendLine("\nFAILED: " + e.Message);
            }
            if (!string.IsNullOrEmpty(returnTo) && File.Exists(returnTo) && SceneManager.GetActiveScene().path != returnTo)
                EditorSceneManager.OpenScene(returnTo, OpenSceneMode.Single);
            Debug.Log("[App fixes] " + report);
            EditorUtility.DisplayDialog(Title, report.ToString(), "OK");
        }

        private const string DiagnosticsMenu = "Idak Sawtak/Developer/Show Recognition Diagnostics";

        [MenuItem(DiagnosticsMenu, priority = 400)]
        private static void ToggleDiagnostics()
        {
            bool on = !RecognitionDiagnostics.Enabled;
            PlayerPrefs.SetInt(RecognitionDiagnostics.PrefKey, on ? 1 : 0);
            PlayerPrefs.Save();
            Debug.Log("[Recognition] Developer diagnostics " + (on ? "ON (model, confidence, hand points)" : "OFF (learner view)") + ".");
        }

        [MenuItem(DiagnosticsMenu, true)]
        private static bool ToggleDiagnosticsValidate()
        {
            Menu.SetChecked(DiagnosticsMenu, RecognitionDiagnostics.Enabled);
            return true;
        }

        private static void PatchMissingLetter(StringBuilder report)
        {
            if (!File.Exists(GamesScene)) { report.AppendLine("• Games.unity not found (run Idak Sawtak > Games > Build Games Scene)."); return; }
            var scene = EditorSceneManager.OpenScene(GamesScene, OpenSceneMode.Single);
            var game = Object.FindFirstObjectByType<MissingLetterGame>(FindObjectsInactive.Include);
            if (game == null) { report.AppendLine("• Games.unity has no Missing Letter game."); return; }
            var data = new SerializedObject(game);
            var word = data.FindProperty("wordLabel").objectReferenceValue as TMP_Text;
            var picture = data.FindProperty("picture").objectReferenceValue as Image;
            var hint = data.FindProperty("hintLabel").objectReferenceValue as TMP_Text;
            if (word == null || picture == null) { report.AppendLine("• Missing Letter: word or picture isn't assigned; nothing changed."); return; }
            GamesBuilder.EnsureLoaded();
            bool changed = false;

            if (data.FindProperty("deviceCamera").objectReferenceValue == null)
            {
                int removed = 0;
                foreach (var grid in game.GetComponentsInChildren<ChoiceGrid>(true).ToList()) { Object.DestroyImmediate(grid.gameObject); removed++; }
                var card = word.transform.parent.gameObject;
                Assign(data, GamesBuilder.BuildMissingLetterCameraParts(card.transform.parent, card, picture, word, hint));
                report.AppendLine($"• Missing Letter: added the camera, status line and Try again / Skip; removed {removed} letter-choice grid(s).");
                changed = true;
            }

            if (data.FindProperty("levelLabel").objectReferenceValue == null)
            {
                var cam = data.FindProperty("deviceCamera").objectReferenceValue as Component;
                Assign(data, GamesBuilder.BuildMissingLetterLevelBar(word.transform.parent.parent));
                GamesBuilder.LayoutMissingLetter(word.transform.parent.gameObject, picture, word, hint,
                    cam != null ? cam.gameObject : null, data.FindProperty("statusLabel").objectReferenceValue as TMP_Text);
                report.AppendLine("• Missing Letter: added the level title and a larger picture.");
                changed = true;
            }

            int hidden = 0;
            foreach (var t in game.GetComponentsInChildren<Transform>(true))
                if ((t.name == "PreviousLevelButton" || t.name == "NextLevelButton") && t.gameObject.activeSelf) { t.gameObject.SetActive(false); hidden++; }
            if (hidden > 0) { report.AppendLine($"• Missing Letter: hid the old ◀ ▶ level buttons ({hidden})."); changed = true; }

            if (data.FindProperty("levelSelect").objectReferenceValue == null)
            {
                var old = game.transform.Find("LevelSelect");
                if (old != null) Object.DestroyImmediate(old.gameObject);
                Assign(data, GamesBuilder.BuildMissingLetterLevelSelect(game.transform));
                report.AppendLine("• Missing Letter: added the level selection (6 picture cards, gold locks, stars when completed).");
                changed = true;
            }

            if (data.FindProperty("leaveDialog").objectReferenceValue == null)
            {
                var old = game.transform.Find("LeaveDialog");
                if (old != null) Object.DestroyImmediate(old.gameObject);
                Assign(data, GamesBuilder.BuildMissingLetterLeaveDialog(game.transform));
                report.AppendLine("• Missing Letter: added the \"Leave this level?\" dialog.");
                changed = true;
            }

            var boldFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(GamesBuilder.ArabicBoldFontPath);
            bool wordStyled = data.FindProperty("wordPanel").objectReferenceValue != null
                              && (word.fontStyle & FontStyles.Bold) == 0 && (boldFont == null || word.font == boldFont)
                              && !word.fontFeatures.Contains(OTL_FeatureTag.kern);
            if (!wordStyled)
            {
                Assign(data, GamesBuilder.StyleMissingLetterWord(word));
                EditorUtility.SetDirty(word);
                report.AppendLine("• Missing Letter: the Arabic word uses Almarai Bold (no simulated bold, no kerning) on a light panel.");
                changed = true;
            }

            if (!changed) { report.AppendLine("• Missing Letter: camera, level selection, leave dialog and word style already there."); return; }
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static void Assign(SerializedObject data, System.Collections.Generic.Dictionary<string, object> refs)
        {
            foreach (var pair in refs)
            {
                var property = data.FindProperty(pair.Key);
                if (property == null) { Debug.LogWarning("[App fixes] MissingLetterGame has no field " + pair.Key); continue; }
                if (pair.Value is Object[] array)
                {
                    property.arraySize = array.Length;
                    for (int i = 0; i < array.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = array[i];
                }
                else property.objectReferenceValue = pair.Value as Object;
            }
        }

        private static void PatchNotifications(StringBuilder report)
        {
            if (File.Exists(NotificationsScene))
            {
                var scene = EditorSceneManager.OpenScene(NotificationsScene, OpenSceneMode.Single);
                var panels = Object.FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Where(r => r != null && r.name == "PreferencesPanel").ToList();
                foreach (var panel in panels) Object.DestroyImmediate(panel.gameObject);
                if (panels.Count > 0)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                    report.AppendLine("• Notification center: removed the old settings overlay (the gear opens Notification settings).");
                }
                else report.AppendLine("• Notification center: already separate from settings.");
            }
            else report.AppendLine("• Notifications.unity not found (run Idak Sawtak > Gamification > Build Leaderboard + Notifications Scenes).");

            if (!File.Exists(GamificationBuilder.NotificationSettingsScene))
            {
                GamificationBuilder.BuildNotificationSettingsScene();
                report.AppendLine("• Notification settings: created NotificationSettings.unity and added it to Build Settings.");
            }
            else
            {
                var scenes = EditorBuildSettings.scenes.ToList();
                if (scenes.All(s => s.path != GamificationBuilder.NotificationSettingsScene))
                {
                    scenes.Add(new EditorBuildSettingsScene(GamificationBuilder.NotificationSettingsScene, true));
                    EditorBuildSettings.scenes = scenes.ToArray();
                    report.AppendLine("• Notification settings: added to Build Settings.");
                }
                else report.AppendLine("• Notification settings: already there.");
            }
        }

        private static void PatchTextAndTouchTargets(StringBuilder report)
        {
            string[] reactionNames = { "Like", "Love", "Haha", "Wow", "Sad", "Bravo" };
            foreach (var path in new[] { "Assets/Scenes/Quiz.unity", CommunityScene })
            {
                if (!File.Exists(path)) continue;
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                int hearts = 0, small = 0;
                foreach (var text in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (text.text != null && text.text.Contains("♥"))
                    {
                        text.text = text.text.Replace("♥", "heart");
                        EditorUtility.SetDirty(text);
                        hearts++;
                    }
                    if (!text.enableAutoSizing && text.fontSize < 20f && Array.IndexOf(reactionNames, text.text) >= 0)
                    {
                        text.fontSize = 22f;
                        EditorUtility.SetDirty(text);
                        small++;
                    }
                }
                if (hearts + small == 0) continue;
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                report.AppendLine($"• {Path.GetFileNameWithoutExtension(path)}: " +
                                  string.Join(", ", new[] { hearts > 0 ? $"{hearts} '♥' label(s) now read 'heart'" : null,
                                                            small > 0 ? $"{small} reaction caption(s) 18 → 22 pt" : null }.Where(x => x != null)) + ".");
            }
        }

        private static void PatchLettersCardIcon(StringBuilder report)
        {
            const string roadmap = "Assets/Scenes/Roadmap.unity";
            if (!File.Exists(roadmap)) return;
            var scene = EditorSceneManager.OpenScene(roadmap, OpenSceneMode.Single);
            foreach (var card in Object.FindObjectsByType<Roadmap.UnitCardView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var data = new SerializedObject(card);
                var icon = data.FindProperty("iconText");
                if (card.UnitNumber != 2 || icon == null || icon.stringValue == null || icon.stringValue.IndexOf('أ') < 0) continue;
                icon.stringValue = Learning.InlineArabic.Fix("اب", Games.ArabicShaper.Shape);
                data.ApplyModifiedPropertiesWithoutUndo();
                card.Apply();
                PrefabUtility.RecordPrefabInstancePropertyModifications(card);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                report.AppendLine("• Roadmap: the Letters card icon reads اب (aleff is ا).");
            }
        }

        private static void PatchCommunity(StringBuilder report)
        {
            if (!File.Exists(CommunityScene)) { report.AppendLine("• Community.unity not found."); return; }
            var scene = EditorSceneManager.OpenScene(CommunityScene, OpenSceneMode.Single);
            var controller = Object.FindFirstObjectByType<CommunityScreenController>(FindObjectsInactive.Include);
            if (controller == null) { report.AppendLine("• Community.unity has no CommunityScreenController."); return; }
            var data = new SerializedObject(controller);
            if (data.FindProperty("suggestionsRefreshButton").objectReferenceValue != null) { report.AppendLine("• Suggested friends: Refresh already there."); return; }
            var section = data.FindProperty("suggestionsSection").objectReferenceValue as GameObject;
            var header = section != null ? section.transform.Find("Header/Label")?.GetComponent<TMP_Text>() : null;
            if (header == null) { report.AppendLine("• Suggested friends: section header not found; nothing changed."); return; }
            var refresh = CommunityBuilder.AddSuggestionsRefresh(header);
            data.FindProperty("suggestionsRefreshButton").objectReferenceValue = refresh;
            if (data.FindProperty("suggestionsEmpty").objectReferenceValue is TMP_Text empty) empty.text = "Finding learners for you…";
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            report.AppendLine("• Suggested friends: added a Refresh button to \"Suggested for you\".");
        }
    }
}
