using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using SawtakBeidak.Games;
using SawtakBeidak.Roadmap;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using P = SawtakBeidak.EditorTools.ProfileBuilder;

namespace SawtakBeidak.EditorTools
{
    public static class MissingLetterWordPreview
    {
        private const string ScenePath = "Assets/Scenes/Editing/MissingLetterPreview.unity";
        private const string SqlPath = "../Supabase/manual/apply_missing_letter_vocabulary_levels_v2.sql";
        private const float RowHeight = 230f;

        private sealed class Item { public int Level, Order, Hidden; public string Key, Word, English, Missing, Label; }

        [MenuItem("Idak Sawtak/Games/Preview Missing Letter Words (all 48)", priority = 226)]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog("Preview", "Exit Play mode first.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var items = LoadItems(out string error);
            if (items == null) { EditorUtility.DisplayDialog("Preview", error, "OK"); return; }

            P.LoadAssets();
            GamesBuilder.EnsureLoaded();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)) { layer = 5 };
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var bg = P.UI("Background", canvasGo.transform);
            P.Stretch(bg);
            P.AddImage(bg, null, RoadmapTheme.Background);
            var (_, content) = P.ScrollView(canvasGo.transform, "Rows", 20, 20, 20, 20);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 16;
            layout.childControlHeight = false;
            layout.childForceExpandHeight = false;
            layout.childControlWidth = true;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var labels = new List<(Item item, string kind, TMP_Text label, MissingLetterQuestion q)>();
            foreach (var item in items)
            {
                var q = MissingLetterQuestion.FromItem(item.Word, item.Hidden, item.Missing, item.Label, out string problem);
                var row = P.UI($"L{item.Level}.{item.Order}_{item.Key}", content);
                ((RectTransform)row.transform).sizeDelta = new Vector2(0, RowHeight);
                row.AddComponent<LayoutElement>().preferredHeight = RowHeight;
                P.Card(row, 1.4f);

                var pic = P.UI("Picture", row.transform);
                P.SetAnchors(pic, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(16, -95), new Vector2(206, 95));
                var picImage = P.AddImage(pic, AssetDatabase.LoadAssetAtPath<Sprite>(VocabularySpriteImporter.Folder + item.Key + ".png"), Color.white);
                picImage.preserveAspect = true;
                var caption = P.Text(row.transform, "Caption", $"L{item.Level}.{item.Order}  {item.English}  ·  hide {item.Hidden} ({item.Label})",
                    P.bodyFont, 24, RoadmapTheme.TextSecondary, TextAlignmentOptions.TopLeft);
                P.SetAnchors(caption.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(222, -44), new Vector2(-16, -8));
                if (q == null)
                {
                    caption.text += "  — INVALID: " + problem;
                    continue;
                }
                labels.Add((item, "masked", WordLabel(row.transform, "Masked", 222, 0.58f), q));
                labels.Add((item, "completed", WordLabel(row.transform, "Completed", 0.58f, 1f), q));
            }
            foreach (var (_, kind, label, q) in labels)
                ArabicText.Apply(label, kind == "masked" ? q.MaskedWord("#8A4DFF", MissingLetterQuestion.SlotRaiseEm) : q.Word);

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            var report = Validate(items.Count, labels);
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("[Missing Letter preview]\n" + report);
            EditorUtility.DisplayDialog("Missing Letter words", report.Length > 1500 ? report.Substring(0, 1500) + "\n… (full report in the Console)" : report, "OK");
        }

        private static TMP_Text WordLabel(Transform row, string name, float leftOrAnchor, float rightAnchor)
        {
            var holder = P.UI(name, row);
            if (leftOrAnchor > 1f) P.SetAnchors(holder, new Vector2(0, 0), new Vector2(rightAnchor, 1), new Vector2(leftOrAnchor, 12), new Vector2(-8, -52));
            else P.SetAnchors(holder, new Vector2(leftOrAnchor, 0), new Vector2(rightAnchor, 1), new Vector2(8, 12), new Vector2(-16, -52));
            var label = P.Text(holder.transform, "Word", "", null, 110, Color.white, TextAlignmentOptions.Center);
            P.Stretch(label.gameObject);
            GamesBuilder.StyleMissingLetterWord(label);
            return label;
        }

        private static string Validate(int itemCount, List<(Item item, string kind, TMP_Text label, MissingLetterQuestion q)> labels)
        {
            var sb = new StringBuilder();
            int problems = 0;
            foreach (var (item, kind, label, q) in labels)
            {
                label.ForceMeshUpdate(true, true);
                var info = label.textInfo;
                var issues = new List<string>();
                if (label.font == null) issues.Add("no font");
                else
                {
                    string plain = Regex.Replace(label.text, "<[^>]+>", "");
                    if (!label.font.HasCharacters(plain, out uint[] missing, true, true) && missing != null && missing.Length > 0)
                        issues.Add("missing glyphs " + string.Join(" ", missing.Select(u => "U+" + u.ToString("X4"))));
                }
                if (info.lineCount != 1) issues.Add(info.lineCount + " lines");
                var rect = ((RectTransform)label.transform).rect;
                float available = rect.width - label.margin.x - label.margin.z;
                if (label.textBounds.size.x > available + 1f) issues.Add($"wider than its panel ({label.textBounds.size.x:0} > {available:0})");
                float em = label.fontSize;
                int slots = 0;
                TMP_CharacterInfo? previous = null;
                for (int i = 0; i < info.characterCount; i++)
                {
                    var c = info.characterInfo[i];
                    if (c.character == '_') slots++;
                    if (!c.isVisible) continue;
                    if (previous.HasValue)
                    {
                        var p = previous.Value;
                        if (c.origin > p.origin + 1f) issues.Add($"U+{(int)c.character:X4} is out of right-to-left order");
                        float overlap = c.topRight.x - p.bottomLeft.x;
                        if (overlap > 0.06f * em) issues.Add($"U+{(int)c.character:X4} overlaps U+{(int)p.character:X4} by {overlap / em:0.00} em");
                        bool slotPair = (c.character == '_' && p.character == 'ـ') || (c.character == 'ـ' && p.character == '_');
                        if (slotPair && -overlap > 0.05f * em) issues.Add($"gap of {-overlap / em:0.00} em beside the slot");
                        if (slotPair)
                        {
                            var slot = c.character == '_' ? c : p;
                            var line = c.character == '_' ? p : c;
                            float dy = (slot.bottomLeft.y + slot.topRight.y) / 2f - (line.bottomLeft.y + line.topRight.y) / 2f;
                            if (Mathf.Abs(dy) > 0.08f * em) issues.Add($"slot is {dy / em:+0.00;-0.00} em off the joining line");
                        }
                    }
                    previous = c;
                }
                if (kind == "masked" && slots != 1) issues.Add(slots + " slots");
                if (kind == "completed" && slots != 0) issues.Add("slot left in the completed word");
                if (issues.Count > 0)
                {
                    problems++;
                    sb.AppendLine($"✗ L{item.Level}.{item.Order} {item.English} ({kind}): {string.Join("; ", issues)}");
                }
            }
            sb.Insert(0, $"{itemCount} words, {labels.Count} labels laid out with TextMesh Pro: {(problems == 0 ? "no layout problems found" : problems + " with problems")}.\n" +
                         "Now LOOK at the scene (Game view, 1080 × 1920; scroll): letters joined, one purple _ on the joining line, nothing overlapping.\n\n");
            return sb.ToString();
        }

        private static List<Item> LoadItems(out string error)
        {
            error = null;
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", SqlPath));
            if (!File.Exists(path)) { error = "Not found: " + path; return null; }
            string sql;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(stream, Encoding.UTF8)) sql = reader.ReadToEnd();
            var words = Regex.Matches(sql, @"\('([a-z_]+)', '([^']+)', '([^']+)', '([^']+)', (\d+)\)").Cast<Match>()
                .ToDictionary(m => m.Groups[1].Value, m => (word: m.Groups[2].Value, english: m.Groups[3].Value));
            var items = Regex.Matches(sql, @"\((\d), (\d), '([a-z_]+)', (\d+), '(.)', '([a-z]+)'\)").Cast<Match>()
                .Where(m => words.ContainsKey(m.Groups[3].Value))
                .Select(m => new Item
                {
                    Level = int.Parse(m.Groups[1].Value), Order = int.Parse(m.Groups[2].Value), Key = m.Groups[3].Value,
                    Hidden = int.Parse(m.Groups[4].Value), Missing = m.Groups[5].Value, Label = m.Groups[6].Value,
                    Word = words[m.Groups[3].Value].word, English = words[m.Groups[3].Value].english,
                }).ToList();
            if (items.Count == 0) { error = "No items found in " + path; return null; }
            return items;
        }
    }
}
