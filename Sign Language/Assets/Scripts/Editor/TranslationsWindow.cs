using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SawtakBeidak.Games;
using SawtakBeidak.Learning;
using SawtakBeidak.Localization;
using UnityEditor;
using UnityEngine;

namespace SawtakBeidak.EditorTools
{
    public class TranslationsWindow : EditorWindow
    {
        private static readonly string[] Paths = { "Assets/Resources/Localization/ar.json", "Assets/Resources/Localization/en.json" };
        private static readonly string[] TableNames = { "English → Arabic (ar.json)", "Arabic → English (en.json)" };
        private const int PageSize = 40;

        [Serializable]
        private class Row
        {
            public string key;
            public string value;
            public bool Note => key != null && key.StartsWith("__", StringComparison.Ordinal);
        }

        [SerializeField] private int table;
        [SerializeField] private List<Row> rows = new List<Row>();
        [SerializeField] private string search = "";
        [SerializeField] private bool dirty, showNotes, onlyProblems;
        [SerializeField] private int page;
        [SerializeField] private string newKey = "", newValue = "";
        private Vector2 scroll;
        private string message;
        private MessageType messageType;
        private GUIStyle wrap;

        [MenuItem("Idak Sawtak/Localization/Translations", priority = 261)]
        public static void Open()
        {
            var window = GetWindow<TranslationsWindow>("Translations");
            window.minSize = new Vector2(720f, 420f);
            if (window.rows.Count == 0) window.Load();
        }

        private void Load()
        {
            rows.Clear();
            dirty = false;
            page = 0;
            message = null;
            try
            {
                foreach (var pair in LocTable.ReadPairs(File.ReadAllText(Paths[table])))
                    rows.Add(new Row { key = pair.Key, value = pair.Value });
            }
            catch (Exception e)
            {
                Show($"{Paths[table]} could not be read: {e.Message}", MessageType.Error);
            }
        }

        private void Show(string text, MessageType type)
        {
            message = text;
            messageType = type;
        }

        private static bool PlaceholdersMatch(Row row) =>
            row.Note || LocTable.Placeholders(row.key).SetEquals(LocTable.Placeholders(row.value));

        private bool IsProblem(Row row, HashSet<string> duplicates) =>
            !row.Note && (string.IsNullOrWhiteSpace(row.key) || string.IsNullOrWhiteSpace(row.value) || !PlaceholdersMatch(row)
                          || duplicates.Contains(row.key));

        private HashSet<string> Duplicates() =>
            new HashSet<string>(rows.Where(r => !r.Note).GroupBy(r => r.key).Where(g => g.Count() > 1).Select(g => g.Key));

        private void OnGUI()
        {
            if (wrap == null) wrap = new GUIStyle(EditorStyles.textArea) { wordWrap = true };
            var duplicates = Duplicates();

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                int chosen = EditorGUILayout.Popup(table, TableNames, EditorStyles.toolbarPopup, GUILayout.Width(220f));
                if (chosen != table && ConfirmDiscard()) { table = chosen; Load(); }
                GUILayout.Space(8f);
                string typed = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField, GUILayout.MinWidth(160f));
                if (typed != search) { search = typed; page = 0; }
                bool problems = GUILayout.Toggle(onlyProblems, "Problems only", EditorStyles.toolbarButton, GUILayout.Width(100f));
                if (problems != onlyProblems) { onlyProblems = problems; page = 0; }
                showNotes = GUILayout.Toggle(showNotes, "Notes", EditorStyles.toolbarButton, GUILayout.Width(50f));
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(!dirty))
                {
                    if (GUILayout.Button("Revert", EditorStyles.toolbarButton, GUILayout.Width(60f)) && ConfirmDiscard()) Load();
                    if (GUILayout.Button(dirty ? "Save*" : "Save", EditorStyles.toolbarButton, GUILayout.Width(60f))) Save();
                }
            }

            EditorGUILayout.HelpBox(
                "Left: the text exactly as written in the app (a scene label or a script). Right: what is shown instead. " +
                "Keep placeholders such as {0} and {1}. A key with placeholders also matches finished text, so \"{0} XP\" " +
                "covers \"120 XP\". Letters, names and sign labels are never translated.", MessageType.None);
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, messageType);

            var visible = rows.Where(r => (showNotes || !r.Note)
                                          && (!onlyProblems || IsProblem(r, duplicates))
                                          && (search.Length == 0
                                              || (r.key ?? "").IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0
                                              || (r.value ?? "").IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0))
                              .ToList();
            int pages = Mathf.Max(1, (visible.Count + PageSize - 1) / PageSize);
            page = Mathf.Clamp(page, 0, pages - 1);

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"{visible.Count} of {rows.Count(r => !r.Note)} entries", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(page == 0))
                    if (GUILayout.Button("◀", EditorStyles.miniButtonLeft, GUILayout.Width(28f))) { page--; scroll = Vector2.zero; }
                GUILayout.Label($"{page + 1} / {pages}", EditorStyles.miniLabel, GUILayout.Width(52f));
                using (new EditorGUI.DisabledScope(page >= pages - 1))
                    if (GUILayout.Button("▶", EditorStyles.miniButtonRight, GUILayout.Width(28f))) { page++; scroll = Vector2.zero; }
            }

            Row remove = null;
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var row in visible.Skip(page * PageSize).Take(PageSize))
            {
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    EditorGUI.BeginChangeCheck();
                    string key = EditorGUILayout.TextArea(row.key, wrap, GUILayout.Width((position.width - 70f) * 0.5f));
                    using (new EditorGUILayout.VerticalScope())
                    {
                        string value = EditorGUILayout.TextArea(row.value, wrap);
                        if (ArabicShaper.ContainsArabic(value))
                            GUILayout.Label(InlineArabic.Fix(value, ArabicShaper.Shape), EditorStyles.wordWrappedMiniLabel);
                        if (!PlaceholdersMatch(row))
                            EditorGUILayout.LabelField("Placeholders differ from the left side.", EditorStyles.miniBoldLabel);
                        else if (!row.Note && duplicates.Contains(row.key))
                            EditorGUILayout.LabelField("This text is listed more than once.", EditorStyles.miniBoldLabel);
                        if (EditorGUI.EndChangeCheck())
                        {
                            row.key = key;
                            row.value = value;
                            dirty = true;
                        }
                    }
                    if (GUILayout.Button("✕", GUILayout.Width(24f))) remove = row;
                }
            }
            EditorGUILayout.EndScrollView();
            if (remove != null) { rows.Remove(remove); dirty = true; }

            EditorGUILayout.Space(4f);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Add", GUILayout.Width(30f));
                newKey = EditorGUILayout.TextField(newKey);
                newValue = EditorGUILayout.TextField(newValue);
                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(newKey) || string.IsNullOrWhiteSpace(newValue)))
                {
                    if (GUILayout.Button("Add", GUILayout.Width(50f)))
                    {
                        var existing = rows.FirstOrDefault(r => r.key == newKey);
                        if (existing != null)
                        {
                            Show($"\"{newKey}\" is already in the table; it is shown below the search box.", MessageType.Warning);
                            search = newKey;
                        }
                        else
                        {
                            rows.Add(new Row { key = newKey, value = newValue });
                            dirty = true;
                            search = newKey;
                            newKey = newValue = "";
                            GUI.FocusControl(null);
                        }
                    }
                }
            }
        }

        private bool ConfirmDiscard() =>
            !dirty || EditorUtility.DisplayDialog("Translations", "Discard the changes you have not saved?", "Discard", "Keep editing");

        private void Save()
        {
            var duplicates = Duplicates();
            var problems = rows.Where(r => IsProblem(r, duplicates)).Select(r => "• " + r.key).Take(12).ToList();
            if (problems.Count > 0)
            {
                Show("Not saved. Fix these first (empty text, different placeholders or a duplicate):\n" + string.Join("\n", problems),
                     MessageType.Error);
                onlyProblems = true;
                return;
            }

            string json = LocTable.Write(rows.Select(r => new KeyValuePair<string, string>(r.key, r.value)));
            try { LocTable.Parse(json); }
            catch (FormatException e) { Show("Not saved: " + e.Message, MessageType.Error); return; }

            File.WriteAllText(Paths[table], json, new System.Text.UTF8Encoding(false));
            AssetDatabase.ImportAsset(Paths[table]);
            if (Application.isPlaying) Loc.ReloadTables();
            dirty = false;
            Show($"Saved {Paths[table]}." + (Application.isPlaying ? " The running app now uses it." : ""), MessageType.Info);
        }
    }
}
