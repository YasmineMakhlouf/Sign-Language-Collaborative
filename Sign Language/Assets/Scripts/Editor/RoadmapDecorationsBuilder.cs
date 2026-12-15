using System;
using System.Collections.Generic;
using System.IO;
using SawtakBeidak.Roadmap;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace SawtakBeidak.EditorTools
{
    public static class RoadmapDecorationsBuilder
    {
        private const string ScenePath = "Assets/Scenes/Roadmap.unity";
        private const string GroupName = "ExtraDecorations";
        private const string Title = "Idak Sawtak";
        private const int UILayer = 5;
        private const float MaxX = 490f;
        private const float RoadClearance = 118f;
        private const float ObstacleMargin = 26f;

        private static readonly Color Lavender = Hex("#C9B2FF");
        private static readonly Color SoftWhite = Hex("#F3E9FF");
        private static readonly Color Gold = RoadmapTheme.Gold;
        private static readonly Color Firefly = Hex("#FFD27A");
        private static readonly Color Leaf = Hex("#2C5866");
        private static readonly Color LeafLight = Hex("#356A78");
        private static readonly Color[] Petals = { Hex("#F2A7D8"), Hex("#C9B2FF"), Hex("#FFC94A"), Hex("#E9A8F0") };

        private static Sprite circle, glow, rounded, triangle, sparkle, moon, hand;

        private sealed class Layout
        {
            public RectTransform Content;
            public float Height;
            public readonly List<Rect> Obstacles = new List<Rect>();
            public readonly List<Rect> Decorations = new List<Rect>();
            public readonly List<Rect> Placed = new List<Rect>();
            public readonly List<Vector2> Road = new List<Vector2>();
            public readonly List<Rect> Plants = new List<Rect>();
            public readonly List<Rect> Grounds = new List<Rect>();
        }

        [MenuItem("Idak Sawtak/Roadmap/Add Small Decorations (keeps your edits)", priority = 103)]
        public static void AddDecorations()
        {
            if (!OpenRoadmap()) return;
            var layout = Measure();
            if (layout == null) return;
            var existing = layout.Content.Find(GroupName);
            if (existing != null &&
                !EditorUtility.DisplayDialog(Title, "The roadmap already has small decorations.\n\nReplace only the " + GroupName +
                                                    " group? Nothing else in the scene changes.", "Replace", "Cancel"))
                return;
            var scene = layout.Content.gameObject.scene;
            bool hadUnsavedEdits = scene.isDirty;
            if (existing != null) Undo.DestroyObjectImmediate(existing.gameObject);

            LoadSprites();
            var group = CreateGroup(layout.Content);
            int count = Populate(group, layout);
            Undo.RegisterCreatedObjectUndo(group.gameObject, "Add roadmap decorations");
            EditorSceneManager.MarkSceneDirty(scene);
            if (!hadUnsavedEdits) EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = group.gameObject;
            EditorUtility.DisplayDialog(Title, $"Added {count} small decorations to the roadmap in the {GroupName} group (behind the path).\n\n" +
                                               "Levels, buttons, the path and your existing decorations were not changed. " +
                                               "Each piece can be moved, recoloured or deleted in the Hierarchy." +
                                               (hadUnsavedEdits ? "\n\nThe scene had other unsaved edits, so it wasn't saved automatically. Save it with Ctrl+S." : ""), "OK");
        }

        [MenuItem("Idak Sawtak/Roadmap/Remove Small Decorations", priority = 104)]
        public static void RemoveDecorations()
        {
            if (!OpenRoadmap()) return;
            var layout = Measure();
            var existing = layout?.Content.Find(GroupName);
            if (existing == null)
            {
                EditorUtility.DisplayDialog(Title, "There are no small decorations to remove.", "OK");
                return;
            }
            Undo.DestroyObjectImmediate(existing.gameObject);
            EditorSceneManager.MarkSceneDirty(layout.Content.gameObject.scene);
            EditorSceneManager.SaveScene(layout.Content.gameObject.scene);
        }

        private static bool OpenRoadmap()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK");
                return false;
            }
            if (!File.Exists(ScenePath))
            {
                EditorUtility.DisplayDialog(Title, "Roadmap.unity doesn't exist yet.", "OK");
                return false;
            }
            var active = EditorSceneManager.GetActiveScene();
            if (active.path == ScenePath) return true;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            return true;
        }

        private static Layout Measure()
        {
            var controller = Object.FindFirstObjectByType<RoadmapController>(FindObjectsInactive.Include);
            ScrollRect scroll = null;
            if (controller != null) scroll = new SerializedObject(controller).FindProperty("scrollRect").objectReferenceValue as ScrollRect;
            if (scroll == null) scroll = Object.FindFirstObjectByType<ScrollRect>(FindObjectsInactive.Include);
            if (scroll == null || scroll.content == null)
            {
                EditorUtility.DisplayDialog(Title, "Couldn't find the roadmap's scroll content in Roadmap.unity.", "OK");
                return null;
            }

            Canvas.ForceUpdateCanvases();
            var layout = new Layout { Content = scroll.content, Height = scroll.content.rect.height };
            foreach (var groupName in new[] { "LevelNodes", "UnitCards", "Decorations" })
            {
                var g = layout.Content.Find(groupName);
                if (g == null) continue;
                foreach (Transform child in g)
                {
                    if (!child.gameObject.activeSelf || !(child is RectTransform rt)) continue;
                    var r = LocalRect(layout.Content, rt);
                    if (groupName != "Decorations") { layout.Obstacles.Add(Inflate(r, ObstacleMargin)); continue; }
                    string n = child.name;
                    if (n.StartsWith("Ground")) { layout.Grounds.Add(r); continue; }
                    layout.Decorations.Add(r);
                    if (!n.StartsWith("HelloSign") && !n.StartsWith("Signpost")) layout.Plants.Add(r);
                }
            }
            var points = layout.Content.Find("Road/Points");
            if (points != null)
                foreach (Transform p in points)
                    if (p is RectTransform prt) layout.Road.Add(LocalRect(layout.Content, prt).center);
            return layout;
        }

        private static RectTransform CreateGroup(RectTransform content)
        {
            var go = new GameObject(GroupName, typeof(RectTransform), typeof(CanvasGroup)) { layer = UILayer };
            var rt = (RectTransform)go.transform;
            rt.SetParent(content, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0f);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var cg = go.GetComponent<CanvasGroup>();
            cg.interactable = false;
            cg.blocksRaycasts = false;
            var decorations = content.Find("Decorations");
            var road = content.Find("Road");
            if (decorations != null) rt.SetSiblingIndex(decorations.GetSiblingIndex() + 1);
            else if (road != null) rt.SetSiblingIndex(road.GetSiblingIndex());
            return rt;
        }

        private static int Populate(RectTransform group, Layout layout)
        {
            var random = new Random(2026);
            int count = 0;
            float h = layout.Height;

            var moonSpot = FindSpot(layout, random, new Vector2(140, 140), h - 900f, h - 240f, 260f, 120, preferEdge: true);
            if (moonSpot.HasValue) { Moon(group, moonSpot.Value); Claim(layout, moonSpot.Value, new Vector2(150, 150)); count++; }

            int fireflies = 0;
            foreach (var plant in Shuffle(layout.Plants, random))
            {
                if (fireflies >= 8) break;
                for (int attempt = 0; attempt < 14; attempt++)
                {
                    var p = new Vector2(plant.center.x + RandomRange(random, -150f, 150f), plant.yMax + RandomRange(random, -40f, 90f));
                    if (!Free(layout, p, new Vector2(40, 40), 60f)) continue;
                    FireflyAt(group, p, fireflies);
                    Claim(layout, p, new Vector2(40, 40));
                    fireflies++;
                    count++;
                    break;
                }
            }

            int flowers = 0;
            var flowerSize = new Vector2(70, 50);
            foreach (var b in Shuffle(layout.Plants, random))
            {
                if (flowers >= 10) break;
                for (int attempt = 0; attempt < 10; attempt++)
                {
                    float side = random.Next(2) == 0 ? -1f : 1f;
                    var p = new Vector2(b.center.x + side * (b.width * 0.5f + RandomRange(random, 8f, 40f)), b.yMin + RandomRange(random, 4f, 22f));
                    if (!Free(layout, p, flowerSize, 70f, decorationMargin: -30f, overGround: true)) continue;
                    Flowers(group, p, flowers);
                    Claim(layout, p, flowerSize);
                    flowers++;
                    count++;
                    break;
                }
            }

            int bubbles = 0;
            for (int third = 0; third < 3; third++)
            {
                float y0 = 500f + third * (h - 900f) / 3f, y1 = 500f + (third + 1) * (h - 900f) / 3f;
                var spot = FindSpot(layout, random, new Vector2(104, 92), y0, y1, 120f, 80, preferEdge: false);
                if (!spot.HasValue) continue;
                HandBubble(group, spot.Value, bubbles++);
                Claim(layout, spot.Value, new Vector2(104, 92));
                count++;
            }

            int sparkles = Mathf.Clamp(Mathf.RoundToInt(h / 430f), 6, 18);
            for (int i = 0; i < sparkles; i++)
            {
                float size = RandomRange(random, 26f, 46f);
                var spot = FindSpot(layout, random, new Vector2(size, size), 320f, h - 160f, 150f, 60, preferEdge: false);
                if (!spot.HasValue) continue;
                var color = i % 3 == 0 ? WithAlpha(Gold, 0.7f) : WithAlpha(Lavender, RandomRange(random, 0.5f, 0.75f));
                SparkleAt(group, $"Sparkle_{i + 1:00}", spot.Value, size, color, i % 2 == 0 ? 0f : 45f);
                Claim(layout, spot.Value, new Vector2(size, size));
                count++;
            }

            int dots = Mathf.Clamp(Mathf.RoundToInt(h / 360f), 8, 22);
            for (int i = 0; i < dots; i++)
            {
                float size = RandomRange(random, 8f, 14f);
                var spot = FindSpot(layout, random, new Vector2(size, size), 320f, h - 160f, 90f, 60, preferEdge: false);
                if (!spot.HasValue) continue;
                Img(group, $"StarDot_{i + 1:00}", circle, WithAlpha(SoftWhite, RandomRange(random, 0.25f, 0.5f)), spot.Value, new Vector2(size, size));
                Claim(layout, spot.Value, new Vector2(size, size));
                count++;
            }
            return count;
        }

        private static Vector2? FindSpot(Layout layout, Random random, Vector2 size, float yMin, float yMax, float spacing, int tries, bool preferEdge)
        {
            yMin = Mathf.Max(yMin, 260f);
            yMax = Mathf.Min(yMax, layout.Height - 140f);
            if (yMax <= yMin) return null;
            for (int i = 0; i < tries; i++)
            {
                float x = preferEdge
                    ? (random.Next(2) == 0 ? -1f : 1f) * RandomRange(random, 300f, MaxX - size.x * 0.5f)
                    : RandomRange(random, -MaxX + size.x * 0.5f, MaxX - size.x * 0.5f);
                var p = new Vector2(x, RandomRange(random, yMin, yMax));
                if (Free(layout, p, size, spacing)) return p;
            }
            return null;
        }

        private static bool Free(Layout layout, Vector2 center, Vector2 size, float spacing,
                                 float decorationMargin = ObstacleMargin, bool overGround = false)
        {
            if (Mathf.Abs(center.x) + size.x * 0.5f > MaxX) return false;
            if (center.y - size.y * 0.5f < 220f || center.y + size.y * 0.5f > layout.Height - 120f) return false;
            var r = new Rect(center - size * 0.5f, size);
            foreach (var o in layout.Obstacles) if (o.Overlaps(r)) return false;
            foreach (var o in layout.Decorations) if (Inflate(o, decorationMargin).Overlaps(r)) return false;
            if (!overGround)
                foreach (var o in layout.Grounds) if (Inflate(o, ObstacleMargin).Overlaps(r)) return false;
            foreach (var o in layout.Placed) if (Inflate(o, spacing * 0.5f).Overlaps(Inflate(r, spacing * 0.5f))) return false;
            float clearance = RoadClearance + Mathf.Max(size.x, size.y) * 0.5f;
            for (int i = 1; i < layout.Road.Count; i++)
                if (DistanceToSegment(center, layout.Road[i - 1], layout.Road[i]) < clearance) return false;
            return true;
        }

        private static void Claim(Layout layout, Vector2 center, Vector2 size) => layout.Placed.Add(new Rect(center - size * 0.5f, size));

        private static void Moon(RectTransform group, Vector2 pos)
        {
            var root = Holder(group, "Moon", pos, new Vector2(140, 140));
            Img(root, "Glow", glow, WithAlpha(Lavender, 0.22f), Vector2.zero, new Vector2(260, 260));
            Img(root, "Crescent", moon, WithAlpha(SoftWhite, 0.9f), Vector2.zero, new Vector2(104, 104), -18f);
            SparkleAt(root, "Twinkle", new Vector2(64, 46), 26f, WithAlpha(Gold, 0.75f), 0f);
        }

        private static void FireflyAt(RectTransform group, Vector2 pos, int index)
        {
            var root = Holder(group, $"Firefly_{index + 1:00}", pos, new Vector2(40, 40));
            Img(root, "Glow", glow, WithAlpha(Firefly, 0.38f), Vector2.zero, new Vector2(78, 78));
            Img(root, "Light", circle, WithAlpha(Hex("#FFE9B0"), 0.95f), Vector2.zero, new Vector2(11, 11));
        }

        private static void Flowers(RectTransform group, Vector2 pos, int index)
        {
            var root = Holder(group, $"Flowers_{index + 1:00}", pos, new Vector2(70, 50));
            Img(root, "LeafLeft", rounded, LeafLight, new Vector2(-12, -14), new Vector2(26, 11), 28f, 8f);
            Img(root, "LeafRight", rounded, Leaf, new Vector2(14, -15), new Vector2(26, 11), -28f, 8f);
            float[] xs = { -20f, 2f, 22f };
            float[] heights = { 24f, 33f, 20f };
            for (int i = 0; i < 3; i++)
            {
                float stem = heights[i];
                Img(root, $"Stem{i + 1}", rounded, Leaf, new Vector2(xs[i], -25 + stem * 0.5f), new Vector2(4, stem), 0f, 14f);
                var petal = Petals[(index + i) % Petals.Length];
                Img(root, $"Bloom{i + 1}", circle, WithAlpha(petal, 0.95f), new Vector2(xs[i], -25 + stem), new Vector2(16, 16));
                Img(root, $"Centre{i + 1}", circle, Hex("#FFF3C4"), new Vector2(xs[i], -25 + stem), new Vector2(6, 6));
            }
        }

        private static void HandBubble(RectTransform group, Vector2 pos, int index)
        {
            var root = Holder(group, $"HandBubble_{index + 1:00}", pos, new Vector2(104, 92));
            bool flip = index % 2 == 1;
            Img(root, "Border", rounded, WithAlpha(RoadmapTheme.CardBorder, 0.85f), new Vector2(0, 8), new Vector2(104, 78), 0f, 5f);
            Img(root, "Tail", triangle, WithAlpha(RoadmapTheme.CardBorder, 0.85f), new Vector2(flip ? 26 : -26, -34), new Vector2(26, 22), 180f);
            Img(root, "Bubble", rounded, RoadmapTheme.CardFill, new Vector2(0, 8), new Vector2(96, 70), 0f, 5f);
            Img(root, "Hand", hand, WithAlpha(Lavender, 0.95f), new Vector2(0, 8), new Vector2(46, 46));
        }

        private static void SparkleAt(RectTransform parent, string name, Vector2 pos, float size, Color color, float rotation)
        {
            var root = Holder(parent, name, pos, new Vector2(size, size));
            Img(root, "Glow", glow, WithAlpha(color, color.a * 0.35f), Vector2.zero, new Vector2(size * 2.2f, size * 2.2f));
            Img(root, "Shape", sparkle, color, Vector2.zero, new Vector2(size, size), rotation);
        }

        private static RectTransform Holder(RectTransform parent, string name, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = UILayer };
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = parent.name == GroupName ? new Vector2(0.5f, 0f) : new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        private static Image Img(RectTransform parent, string name, Sprite sprite, Color color, Vector2 pos, Vector2 size,
                                 float rotation = 0f, float sliced = 0f)
        {
            var rt = Holder(parent, name, pos, size);
            rt.localRotation = Quaternion.Euler(0f, 0f, rotation);
            var image = rt.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            image.preserveAspect = sliced <= 0f;
            if (sliced > 0f)
            {
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = sliced;
            }
            return image;
        }

        private static void LoadSprites()
        {
            circle = RoadmapSpriteFactory.Circle;
            glow = RoadmapSpriteFactory.SoftGlow;
            rounded = RoadmapSpriteFactory.RoundedRect;
            triangle = RoadmapSpriteFactory.Triangle;
            sparkle = RoadmapSpriteFactory.Sparkle;
            moon = RoadmapSpriteFactory.Moon;
            hand = RoadmapSpriteFactory.Hand;
        }

        private static Rect LocalRect(RectTransform content, RectTransform rt)
        {
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            foreach (var c in corners)
            {
                Vector2 p = content.InverseTransformPoint(c);
                p.y += content.rect.height * content.pivot.y;
                p.x += content.rect.width * (content.pivot.x - 0.5f);
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude < 1e-4f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        private static List<T> Shuffle<T>(List<T> source, Random random)
        {
            var list = new List<T>(source);
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
            return list;
        }

        private static Rect Inflate(Rect r, float by) => Rect.MinMaxRect(r.xMin - by, r.yMin - by, r.xMax + by, r.yMax + by);
        private static float RandomRange(Random random, float min, float max) => min + (float)random.NextDouble() * (max - min);
        private static Color WithAlpha(Color c, float a) { c.a = a; return c; }

        private static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }
    }
}
