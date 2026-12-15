using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SawtakBeidak.AppSettings;
using SawtakBeidak.Localization;
using TMPro;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using P = SawtakBeidak.EditorTools.ProfileBuilder;

namespace SawtakBeidak.EditorTools
{
    /// <summary>
    /// Idak Sawtak > Localization > Prepare App (keeps your edits). Run it once (again any time; it only adds what is
    /// missing). Translation and right-to-left layout happen automatically at runtime on every screen
    /// (LocalizationRuntime); this menu saves the few things that must live in the project:
    ///  - Settings > Preferences > Language row (cloned from the existing row prefab);
    ///  - the app's name: label texts that still show an earlier name become "Idak Sawtak", shown as "Idak Sawtak" in
    ///    English and "إيدك صوتك" in Arabic at runtime, and Player Settings > Product Name becomes "Idak Sawtak" (the
    ///    Android / iOS package ids are kept exactly as they are);
    ///  - Assets/Resources/Localization/LocalizationSettings.asset (Almarai fonts for Arabic);
    ///  - a report of labels whose text has no Arabic translation yet.
    /// Nothing else is changed: positions, colours, fonts, components and your own texts stay as they are.
    /// </summary>
    public static class LocalizationBuilder
    {
        private const string Folder = "Assets/Resources/Localization";
        private const string SettingsAsset = Folder + "/LocalizationSettings.asset";
        private const string ArabicTablePath = Folder + "/ar.json";
        private const string AlmaraiRegular = "Assets/Fonts/Almarai-Regular SDF.asset";
        private const string AlmaraiBold = "Assets/Fonts/Almarai-Bold SDF.asset";
        private const string SettingsRowPrefab = "Assets/Prefabs/Settings/SettingsRow.prefab";
        private const string SceneAppName = Loc.EnglishAppName;

        private static readonly System.Text.RegularExpressions.Regex OldName =
            new System.Text.RegularExpressions.Regex(@"Sawtak\s+(?:Bi\s+Idak|Beidak)|Sawt\s+Al-Aydeen", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        private static readonly System.Text.RegularExpressions.Regex OldTitle =
            new System.Text.RegularExpressions.Regex(@"^\s*(?:Sawtak|Sign\s+Language)\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        [MenuItem("Idak Sawtak/Localization/Prepare App (keeps your edits)", priority = 260)]
        public static void PrepareApp()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var report = new StringBuilder();
            var missing = new SortedDictionary<string, SortedSet<string>>();

            var table = LoadArabicTable(report);
            EnsureSettingsAsset(report);
            RenameProduct(report);

            int renamed = 0;
            foreach (var path in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" }).Select(AssetDatabase.GUIDToAssetPath))
            {
                if (path.Contains("/Editing/")) continue;
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                bool changed = false;
                int n = 0;
                foreach (var root in scene.GetRootGameObjects()) n += RenameInTexts(root);
                changed |= n > 0;
                if (scene.name == "Settings") changed |= EnsureLanguageRow(report);
                if (table != null) foreach (var root in scene.GetRootGameObjects()) Collect(root, table, scene.name, missing);
                if (changed)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }
                if (n > 0) report.AppendLine($"• {scene.name}: app name updated in {n} text(s)");
                renamed += n;
            }

            foreach (var path in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs", "Assets/Resources" }).Select(AssetDatabase.GUIDToAssetPath))
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    int n = RenameInTexts(root);
                    if (table != null) Collect(root, table, Path.GetFileNameWithoutExtension(path), missing);
                    if (n > 0)
                    {
                        PrefabUtility.SaveAsPrefabAsset(root, path);
                        report.AppendLine($"• {Path.GetFileName(path)}: app name updated in {n} text(s)");
                        renamed += n;
                    }
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }

            if (setup != null && setup.Length > 0 && setup.All(s => !string.IsNullOrEmpty(s.path)))
                EditorSceneManager.RestoreSceneManagerSetup(setup);

            if (missing.Count > 0)
            {
                report.AppendLine();
                report.AppendLine("Labels without an Arabic translation (shown in English; add them to ar.json if they are interface text):");
                foreach (var pair in missing)
                    foreach (var text in pair.Value) report.AppendLine($"   [{pair.Key}] \"{text}\"");
            }
            Debug.Log("[Localization] Prepare App\n" + report);
            EditorUtility.DisplayDialog("Localization",
                $"Done. App name updated in {renamed} text(s); Language row and Arabic fonts are in place.\n" +
                "Translation and right-to-left layout are automatic in Play mode. Details are in the Console.", "OK");
        }

        private static LocTable LoadArabicTable(StringBuilder report)
        {
            if (!File.Exists(ArabicTablePath)) { report.AppendLine("• ERROR: " + ArabicTablePath + " is missing."); return null; }
            try { return LocTable.Parse(File.ReadAllText(ArabicTablePath, Encoding.UTF8)); }
            catch (System.FormatException e) { report.AppendLine("• ERROR: ar.json is not valid JSON: " + e.Message); return null; }
        }

        private static void EnsureSettingsAsset(StringBuilder report)
        {
            var settings = AssetDatabase.LoadAssetAtPath<LocalizationSettings>(SettingsAsset);
            bool created = false;
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<LocalizationSettings>();
                AssetDatabase.CreateAsset(settings, SettingsAsset);
                created = true;
            }
            if (settings.IsConfigured) return;
            var regular = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AlmaraiRegular);
            var bold = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AlmaraiBold);
            settings.Configure(regular, bold);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            report.AppendLine(regular == null && bold == null
                ? "• WARNING: Almarai fonts not found in Assets/Fonts: Arabic uses each label's own font."
                : $"• {(created ? "Created" : "Configured")} {SettingsAsset} (Almarai Regular / Bold)");
        }

        /// <summary>
        /// Player Settings > Product Name becomes "Idak Sawtak" (the localized launcher names come from BrandingBuildSetup). The Android and iOS
        /// application ids are read first and written back unchanged, so the installed app, its saved sign-in and its
        /// data stay the same app.
        /// </summary>
        private static void RenameProduct(StringBuilder report)
        {
            if (PlayerSettings.productName == Loc.EnglishAppName) return;
            string android = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            string ios = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.iOS);
            string old = PlayerSettings.productName;
            if (!string.IsNullOrEmpty(android)) PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, android);
            if (!string.IsNullOrEmpty(ios)) PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, ios);
            PlayerSettings.productName = Loc.EnglishAppName;
            AssetDatabase.SaveAssets();
            report.AppendLine($"• Player Settings: Product Name \"{old}\" → \"{Loc.EnglishAppName}\" (Android id kept: {android}; iOS id kept: {ios})");
        }

        /// <summary>Replaces earlier app names in label texts (and settings row titles). Returns how many texts changed.</summary>
        private static int RenameInTexts(GameObject root)
        {
            int changed = 0;
            foreach (var label in root.GetComponentsInChildren<TMP_Text>(true))
            {
                string t = label.text;
                string n = Rename(t);
                if (n == t) continue;
                Undo.RecordObject(label, "App name");
                label.text = n;
                EditorUtility.SetDirty(label);
                if (PrefabUtility.IsPartOfPrefabInstance(label)) PrefabUtility.RecordPrefabInstancePropertyModifications(label);
                changed++;
            }
            foreach (var row in root.GetComponentsInChildren<SettingsRowView>(true))
            {
                var so = new SerializedObject(row);
                bool any = false;
                foreach (var field in new[] { "title", "subtitle" })
                {
                    var prop = so.FindProperty(field);
                    if (prop == null) continue;
                    string n = Rename(prop.stringValue);
                    if (n == prop.stringValue) continue;
                    prop.stringValue = n;
                    any = true;
                }
                if (!any) continue;
                so.ApplyModifiedPropertiesWithoutUndo();
                row.Apply();
                changed++;
            }
            return changed;
        }

        private static string Rename(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            if (OldTitle.IsMatch(text)) return SceneAppName;
            return OldName.Replace(text, SceneAppName).Replace("صوتك بإيدك", SceneAppName).Replace("صوت الإيدين", SceneAppName);
        }

        private static void Collect(GameObject root, LocTable table, string where, SortedDictionary<string, SortedSet<string>> missing)
        {
            foreach (var label in root.GetComponentsInChildren<TMP_Text>(true))
            {
                string text = label.text;
                if (string.IsNullOrWhiteSpace(text) || !text.Any(c => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))) continue;
                bool typed = label.GetComponentsInParent<TMP_InputField>(true).Any(i => i.textComponent == label);
                if (typed || table.Contains(text) || table.TryMatchPattern(text, v => v, out _)) continue;
                if (!missing.TryGetValue(where, out var set)) missing[where] = set = new SortedSet<string>();
                set.Add(text.Replace("\n", "\\n"));
            }
        }

        /// <summary>Settings > Preferences > "Language" row (value: العربية / English), just above Sound Effects.</summary>
        private static bool EnsureLanguageRow(StringBuilder report)
        {
            var controller = Object.FindFirstObjectByType<SettingsScreenController>(FindObjectsInactive.Include);
            if (controller == null) { report.AppendLine("• Settings: SettingsScreenController not found — Language row not added."); return false; }
            var so = new SerializedObject(controller);
            var prop = so.FindProperty("languageRow");
            if (prop == null || prop.objectReferenceValue != null) return false;

            var sound = so.FindProperty("soundSwitch").objectReferenceValue as Component;
            var soundRow = sound != null ? sound.GetComponentInParent<SettingsRowView>(true) : null;
            var rowPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SettingsRowPrefab);
            if (soundRow == null || rowPrefab == null)
            {
                report.AppendLine("• Settings: the Sound Effects row or SettingsRow.prefab wasn't found — Language row not added.");
                return false;
            }
            var content = soundRow.transform.parent;
            var existing = content.Find("LanguageRow");
            GameObject row = existing != null ? existing.gameObject : null;
            if (row == null)
            {
                row = P.Instantiate(rowPrefab, content, "LanguageRow");
                row.transform.SetSiblingIndex(soundRow.transform.GetSiblingIndex());
                var view = row.GetComponent<SettingsRowView>();
                P.Set(view, ("title", "Language"), ("subtitle", "App language. Signs and Arabic letters stay the same."),
                      ("icon", RoadmapSpriteFactory.Chat));
                view.Apply();
                SetActive(row.transform, "Chevron", false);
                SetActive(row.transform, "Badge", false);
                SetActive(row.transform, "Value", true);
                P.RecordOverrides(row);
                Undo.RegisterCreatedObjectUndo(row, "Language row");
            }
            prop.objectReferenceValue = row.GetComponent<SettingsRowView>();
            so.ApplyModifiedPropertiesWithoutUndo();
            report.AppendLine("• Settings: Language row added (Preferences, above Sound Effects)");
            return true;
        }

        private static void SetActive(Transform parent, string child, bool on)
        {
            var t = parent.Find(child);
            if (t != null) t.gameObject.SetActive(on);
        }
    }
}
