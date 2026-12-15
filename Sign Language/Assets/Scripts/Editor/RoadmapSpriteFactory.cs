using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SawtakBeidak.EditorTools
{
    internal static class RoadmapSpriteFactory
    {
        public const string Folder = "Assets/UI/Sprites/Roadmap";
        private const int Size = 128;

        public static Sprite RoundedRect => Make("RoundedRect", d => Box(d, C, new Vector2(64, 64), 48), new Vector4(48, 48, 48, 48));
        public static Sprite Circle => Make("Circle", d => CircleSd(d, C, 63));
        public static Sprite SoftGlow => Make("SoftGlow", null, Vector4.zero, GlowAlpha);
        public static Sprite Triangle => Make("Triangle", d => Polygon(d, V(2, 2), V(126, 2), V(64, 126)));

        public static Sprite Star => Make("IconStar", d => Star5(d - C - V(0, -4), 60, 0.5f) - 2f);
        public static Sprite Sparkle => Make("Sparkle", d => Polygon(d, V(64, 4), V(72, 56), V(124, 64), V(72, 72), V(64, 124), V(56, 72), V(4, 64), V(56, 56)) - 1f);
        public static Sprite Play => Make("IconPlay", d => Polygon(d, V(44, 34), V(44, 94), V(96, 64)) - 6f);
        public static Sprite ChevronRight => Make("IconChevronRight",
            d => Mathf.Min(Segment(d, V(46, 20), V(88, 64), 9), Segment(d, V(88, 64), V(46, 108), 9)));

        public static Sprite Lock => Make("IconLock", d =>
        {
            float body = Box(d, V(64, 46), V(38, 30), 10);
            float shackle = Mathf.Max(Ring(d, V(64, 80), 24, 6.5f), 80 - d.y);
            float legs = Mathf.Min(Segment(d, V(40, 80), V(40, 66), 6.5f), Segment(d, V(88, 80), V(88, 66), 6.5f));
            float keyhole = Mathf.Min(CircleSd(d, V(64, 50), 7), Segment(d, V(64, 50), V(64, 34), 3.5f));
            return Subtract(Mathf.Min(body, Mathf.Min(shackle, legs)), keyhole);
        });

        public static Sprite Trophy => Make("IconTrophy", d =>
        {
            float bowl = Box(d, V(64, 84), V(28, 28), 14);
            float handles = Mathf.Min(Ring(d, V(34, 88), 14, 5), Ring(d, V(94, 88), 14, 5));
            float stem = Segment(d, V(64, 58), V(64, 40), 7);
            float bowlBase = Box(d, V(64, 30), V(26, 8), 4);
            return Mathf.Min(Mathf.Min(bowl, handles), Mathf.Min(stem, bowlBase));
        });

        public static Sprite Flame => Make("IconFlame", d =>
            SmoothUnion(CircleSd(d, V(64, 46), 32), Polygon(d, V(34, 56), V(64, 122), V(94, 56)), 10));

        public static Sprite Gem => Make("IconGem", d => Polygon(d, V(20, 80), V(42, 104), V(86, 104), V(108, 80), V(64, 20)) - 2f);

        public static Sprite Pin => Make("IconPin", d =>
            Subtract(SmoothUnion(CircleSd(d, V(64, 80), 32), Polygon(d, V(36, 70), V(92, 70), V(64, 12)), 6),
                     CircleSd(d, V(64, 82), 13)));

        public static Sprite HealthCross => Make("IconHealthCross", d =>
            Mathf.Min(Box(d, V(64, 64), V(17, 44), 7), Box(d, V(64, 64), V(44, 17), 7)));

        public static Sprite Bag => Make("IconBag", d =>
        {
            float body = Box(d, V(64, 50), V(40, 34), 10);
            float handle = Mathf.Max(Ring(d, V(64, 86), 18, 6), 84 - d.y);
            float legs = Mathf.Min(Segment(d, V(46, 86), V(46, 76), 6), Segment(d, V(82, 86), V(82, 76), 6));
            return Mathf.Min(body, Mathf.Min(handle, legs));
        });

        public static Sprite People => Make("IconPeople", d =>
        {
            float front = Mathf.Min(CircleSd(d, V(48, 84), 17), Box(d, V(48, 38), V(28, 22), 20));
            float back = Mathf.Min(CircleSd(d, V(88, 90), 14), Box(d, V(90, 48), V(22, 18), 16));
            return Mathf.Min(front, Subtract(back, front - 6));
        });

        public static Sprite Home => Make("IconHome", d =>
        {
            float roof = Polygon(d, V(14, 64), V(64, 110), V(114, 64)) - 2;
            float body = Box(d, V(64, 40), V(34, 28), 6);
            float door = Box(d, V(64, 28), V(10, 16), 3);
            return Subtract(Mathf.Min(roof, body), door);
        });

        public static Sprite Gamepad => Make("IconGamepad", d =>
        {
            float body = Box(d, V(64, 62), V(56, 30), 28);
            float dpad = Mathf.Min(Box(d, V(38, 62), V(13, 4.5f), 2), Box(d, V(38, 62), V(4.5f, 13), 2));
            float buttons = Mathf.Min(CircleSd(d, V(86, 70), 6.5f), CircleSd(d, V(98, 56), 6.5f));
            return Subtract(Subtract(body, dpad), buttons);
        });

        public static Sprite BarChart => Make("IconBarChart", d =>
            Mathf.Min(Box(d, V(34, 40), V(11, 22), 5), Mathf.Min(Box(d, V(64, 52), V(11, 34), 5), Box(d, V(94, 64), V(11, 46), 5))));

        public static Sprite Gear => Make("IconGear", d =>
        {
            float shape = CircleSd(d, C, 36);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4f;
                Vector2 q = Rotate(d - C, -angle);
                shape = Mathf.Min(shape, Box(q, V(0, 42), V(9, 10), 3));
            }
            return Subtract(shape, CircleSd(d, C, 14));
        });

        public static Sprite Avatar => Make("IconAvatar", d =>
            Mathf.Max(Mathf.Min(CircleSd(d, V(64, 80), 24), CircleSd(d, V(64, 14), 46)), CircleSd(d, C, 62)));

        public static Sprite Camera => Make("IconCamera", d =>
        {
            float body = Mathf.Min(Box(d, V(64, 56), V(50, 34), 12), Box(d, V(52, 92), V(18, 10), 4));
            return Subtract(body, Ring(d, V(64, 56), 17, 6));
        });

        public static Sprite Pencil => Make("IconPencil", d =>
        {
            Vector2 q = Rotate(d - C, -Mathf.PI / 4f);
            float body = Box(q, V(0, 12), V(13, 42), 4);
            float tip = Polygon(q, V(-13, -30), V(13, -30), V(0, -56));
            return Mathf.Min(body, tip);
        });

        public static Sprite GraduationCap => Make("IconGraduationCap", d =>
        {
            float top = Polygon(d, V(10, 80), V(64, 104), V(118, 80), V(64, 56));
            float cap = Box(d, V(64, 52), V(30, 16), 8);
            float tassel = Mathf.Min(Segment(d, V(108, 82), V(108, 48), 3.5f), CircleSd(d, V(108, 44), 6));
            return Mathf.Min(top, Mathf.Min(cap, tassel));
        });

        public static Sprite Target => Make("IconTarget", d =>
        {
            float rings = Mathf.Min(Ring(d, C, 50, 7), Mathf.Min(Ring(d, C, 28, 7), CircleSd(d, C, 10)));
            float arrow = Mathf.Min(Segment(d, C, V(108, 108), 5), Polygon(d, V(96, 120), V(122, 122), V(120, 96)));
            return Mathf.Min(rings, arrow);
        });

        public static Sprite Close => Make("IconClose",
            d => Mathf.Min(Segment(d, V(30, 30), V(98, 98), 8), Segment(d, V(30, 98), V(98, 30), 8)));

        public static Sprite Book => Make("IconBook", d =>
            Mathf.Min(Box(d, V(38, 64), V(26, 40), 6), Box(d, V(90, 64), V(26, 40), 6)));

        public static Sprite SpinnerArc => Make("IconSpinnerArc", d =>
            Subtract(Ring(d, C, 52, 9), Polygon(d, V(64, 64), V(128, 64), V(128, 128), V(64, 128))));

        public static Sprite ProgressRing => Make("ProgressRing", d => Ring(d, C, 54, 9));

        public static Sprite ChevronLeft => Make("IconChevronLeft",
            d => Mathf.Min(Segment(d, V(82, 20), V(40, 64), 9), Segment(d, V(40, 64), V(82, 108), 9)));

        public static Sprite Moon => Make("IconMoon", d => Subtract(CircleSd(d, C, 46), CircleSd(d, V(88, 84), 40)));

        public static Sprite Sun => Make("IconSun", d =>
        {
            float shape = CircleSd(d, C, 26);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4f;
                var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                shape = Mathf.Min(shape, Segment(d, C + dir * 40, C + dir * 54, 6));
            }
            return shape;
        });

        public static Sprite Bell => Make("IconBell", d =>
        {
            float body = SmoothUnion(CircleSd(d, V(64, 76), 30), Box(d, V(64, 52), V(34, 20), 6), 8);
            float rim = Box(d, V(64, 34), V(44, 6), 6);
            float clapper = CircleSd(d, V(64, 20), 10);
            return Mathf.Min(Mathf.Min(body, rim), clapper);
        });

        public static Sprite Sound => Make("IconSound", d =>
        {
            float speaker = Mathf.Min(Box(d, V(34, 64), V(14, 18), 4), Polygon(d, V(40, 64), V(72, 100), V(72, 28)));
            float waveSmall = Mathf.Max(Ring(d, V(72, 64), 20, 5), 76 - d.x);
            float waveLarge = Mathf.Max(Ring(d, V(72, 64), 38, 5), 80 - d.x);
            return Mathf.Min(speaker, Mathf.Min(waveSmall, waveLarge));
        });

        public static Sprite Logout => Make("IconLogout", d =>
        {
            float door = Subtract(Box(d, V(44, 64), V(30, 46), 8), Box(d, V(50, 64), V(18, 34), 4));
            float arrow = Mathf.Min(Segment(d, V(60, 64), V(112, 64), 7),
                                    Polygon(d, V(98, 86), V(122, 64), V(98, 42)));
            return Mathf.Min(door, arrow);
        });

        public static Sprite Info => Make("IconInfo", d =>
            Subtract(CircleSd(d, C, 56), Mathf.Min(CircleSd(d, V(64, 92), 8), Segment(d, V(64, 34), V(64, 70), 7))));

        private static float HeartSd(Vector2 d) =>
            SmoothUnion(Mathf.Min(CircleSd(d, V(44, 80), 26), CircleSd(d, V(84, 80), 26)), Polygon(d, V(20, 72), V(108, 72), V(64, 18)), 6);

        public static Sprite Heart => Make("IconHeart", HeartSd);

        public static Sprite BrokenHeart => Make("IconBrokenHeart", d =>
            Subtract(HeartSd(d), Mathf.Min(Segment(d, V(62, 112), V(72, 80), 4), Mathf.Min(Segment(d, V(72, 80), V(56, 58), 4), Segment(d, V(56, 58), V(66, 20), 4)))));

        public static Sprite Bolt => Make("IconBolt", d => Polygon(d, V(74, 122), V(30, 58), V(60, 58), V(50, 6), V(98, 74), V(68, 74)) - 1f);

        public static Sprite Cards => Make("IconCards", d =>
        {
            float back = Box(Rotate(d - V(52, 66), 0.25f), Vector2.zero, V(26, 38), 7);
            float front = Box(Rotate(d - V(78, 60), -0.15f), Vector2.zero, V(26, 38), 7);
            return Mathf.Min(Subtract(back, front - 5), front);
        });

        public static Sprite Link => Make("IconLink", d =>
            Mathf.Min(Mathf.Abs(Box(Rotate(d - V(48, 48), -Mathf.PI / 4), Vector2.zero, V(17, 30), 17)) - 6,
                      Mathf.Abs(Box(Rotate(d - V(80, 80), -Mathf.PI / 4), Vector2.zero, V(17, 30), 17)) - 6));

        public static Sprite Clock => Make("IconClock", d =>
            Mathf.Min(Ring(d, C, 50, 7), Mathf.Min(Segment(d, C, V(64, 98), 6), Segment(d, C, V(88, 64), 6))));

        public static Sprite Hand => Make("IconHand", d =>
        {
            float palm = Box(d, V(62, 44), V(32, 30), 14);
            float fingers = Mathf.Min(Mathf.Min(Segment(d, V(40, 60), V(40, 100), 8), Segment(d, V(56, 62), V(56, 114), 8)),
                                      Mathf.Min(Segment(d, V(72, 62), V(72, 110), 8), Segment(d, V(88, 58), V(88, 96), 8)));
            float thumb = Segment(d, V(86, 34), V(112, 62), 9);
            return Mathf.Min(palm, Mathf.Min(fingers, thumb));
        });

        public static Sprite Question => Make("IconQuestion", d =>
        {
            float hook = Subtract(Ring(d, V(64, 84), 24, 8), Mathf.Max(d.x - 64, d.y - 84));
            float stem = Segment(d, V(64, 60), V(64, 44), 8);
            float dot = CircleSd(d, V(64, 20), 9);
            return Mathf.Min(Mathf.Min(hook, stem), dot);
        });

        public static Sprite Chat => Make("IconChat", d =>
        {
            float bubble = SmoothUnion(Box(d, V(64, 72), V(52, 38), 24), Polygon(d, V(34, 48), V(60, 48), V(26, 14)), 4);
            float dots = Mathf.Min(CircleSd(d, V(40, 72), 8), Mathf.Min(CircleSd(d, V(64, 72), 8), CircleSd(d, V(88, 72), 8)));
            return Subtract(bubble, dots);
        });

        public static Sprite Search => Make("IconSearch", d =>
            Mathf.Min(Ring(d, V(54, 74), 30, 8), Segment(d, V(76, 52), V(108, 20), 10)));

        public static Sprite Send => Make("IconSend", d =>
            Polygon(d, V(14, 112), V(118, 64), V(14, 16), V(34, 64)) - 2f);

        public static Sprite AddPerson => Make("IconAddPerson", d =>
        {
            float head = CircleSd(d, V(50, 84), 21);
            float body = Box(d, V(50, 34), V(36, 22), 18);
            float plus = Mathf.Min(Segment(d, V(102, 66), V(102, 106), 6.5f), Segment(d, V(82, 86), V(122, 86), 6.5f));
            return Mathf.Min(Mathf.Min(head, body), plus);
        });

        public static Sprite More => Make("IconMore", d =>
            Mathf.Min(CircleSd(d, V(30, 64), 11), Mathf.Min(CircleSd(d, V(64, 64), 11), CircleSd(d, V(98, 64), 11))));

        public static Sprite Flag => Make("IconFlag", d =>
            Mathf.Min(Segment(d, V(30, 14), V(30, 114), 6), Polygon(d, V(30, 114), V(106, 114), V(86, 89), V(106, 64), V(30, 64))));

        public static Sprite Block => Make("IconBlock", d =>
            Mathf.Min(Ring(d, C, 46, 8), Segment(d, V(33, 33), V(95, 95), 8)));

        public static Sprite Shield => Make("IconShield", d =>
            Subtract(SmoothUnion(Box(d, V(64, 84), V(44, 30), 10), Polygon(d, V(20, 80), V(108, 80), V(64, 10)), 8),
                     Mathf.Min(Segment(d, V(44, 66), V(58, 52), 6), Segment(d, V(58, 52), V(86, 82), 6))));

        private static float FaceSd(Vector2 d, float eyesY = 76) =>
            Mathf.Min(Ring(d, C, 54, 5), Mathf.Min(CircleSd(d, V(46, eyesY), 7), CircleSd(d, V(82, eyesY), 7)));

        public static Sprite ReactLike => Make("ReactLike", d =>
            Mathf.Min(Mathf.Min(Box(d, V(74, 48), V(30, 30), 12), Segment(d, V(60, 76), V(70, 112), 10)), Box(d, V(26, 48), V(10, 32), 4)));

        public static Sprite ReactLaugh => Make("ReactLaugh", d =>
            Mathf.Min(Mathf.Min(Ring(d, C, 54, 5), Mathf.Min(Segment(d, V(38, 78), V(54, 72), 4), Segment(d, V(74, 72), V(90, 78), 4))),
                      Subtract(CircleSd(d, V(64, 56), 26), Box(d, V(64, 76), V(32, 18), 0))));

        public static Sprite ReactWow => Make("ReactWow", d => Mathf.Min(FaceSd(d, 78), Ring(d, V(64, 40), 13, 5)));

        public static Sprite ReactSad => Make("ReactSad", d =>
            Mathf.Min(Mathf.Min(FaceSd(d), Subtract(Ring(d, V(64, 26), 24, 4), Box(d, V(64, 16), V(34, 18), 0))), CircleSd(d, V(90, 58), 6)));

        public static Sprite ReactClap => Make("ReactClap", d =>
            Mathf.Min(Star5(d - V(64, 58), 44, 0.45f) - 2f, Mathf.Min(Star5(d - V(22, 106), 14, 0.45f), Star5(d - V(106, 106), 14, 0.45f))));

        private static readonly Vector2 C = new Vector2(64, 64);
        private static Vector2 V(float x, float y) => new Vector2(x, y);

        private static Sprite Make(string name, Func<Vector2, float> sdf, Vector4 border = default,
            Func<Vector2, float> alphaOverride = null)
        {
            string path = $"{Folder}/{name}.png";
            if (!File.Exists(path))
            {
                EnsureFolder(Folder);
                var pixels = new Color32[Size * Size];
                for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float a = alphaOverride != null ? alphaOverride(p) : Mathf.Clamp01(0.5f - sdf(p));
                    pixels[y * Size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255));
                }

                var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
                texture.SetPixels32(pixels);
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 100;
                importer.spriteBorder = border;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.filterMode = FilterMode.Bilinear;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static float GlowAlpha(Vector2 p)
        {
            float t = Mathf.Clamp01((p - C).magnitude / 64f);
            float a = 1f - Mathf.SmoothStep(0f, 1f, t);
            return a * a;
        }

        private static float CircleSd(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;

        private static float Ring(Vector2 p, Vector2 c, float r, float halfThickness) =>
            Mathf.Abs((p - c).magnitude - r) - halfThickness;

        private static float Box(Vector2 p, Vector2 c, Vector2 half, float radius)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - half + new Vector2(radius, radius);
            return new Vector2(Mathf.Max(q.x, 0), Mathf.Max(q.y, 0)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) - radius;
        }

        private static float Segment(Vector2 p, Vector2 a, Vector2 b, float r)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude - r;
        }

        private static float Polygon(Vector2 p, params Vector2[] v)
        {
            float d = Vector2.Dot(p - v[0], p - v[0]);
            float s = 1f;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                Vector2 e = v[j] - v[i];
                Vector2 w = p - v[i];
                Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
                d = Mathf.Min(d, Vector2.Dot(b, b));
                bool c1 = p.y >= v[i].y, c2 = p.y < v[j].y, c3 = e.x * w.y > e.y * w.x;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
            }
            return s * Mathf.Sqrt(d);
        }

        private static float Star5(Vector2 p, float r, float rf)
        {
            Vector2 k1 = new Vector2(0.809016994375f, -0.587785252292f);
            Vector2 k2 = new Vector2(-k1.x, k1.y);
            p.x = Mathf.Abs(p.x);
            p -= 2f * Mathf.Max(Vector2.Dot(k1, p), 0f) * k1;
            p -= 2f * Mathf.Max(Vector2.Dot(k2, p), 0f) * k2;
            p.x = Mathf.Abs(p.x);
            p.y -= r;
            Vector2 ba = rf * new Vector2(-k1.y, k1.x) - new Vector2(0, 1);
            float h = Mathf.Clamp(Vector2.Dot(p, ba) / Vector2.Dot(ba, ba), 0f, r);
            return (p - ba * h).magnitude * Mathf.Sign(p.y * ba.x - p.x * ba.y);
        }

        private static float Subtract(float a, float b) => Mathf.Max(a, -b);

        private static float SmoothUnion(float a, float b, float k)
        {
            float h = Mathf.Clamp01(0.5f + 0.5f * (b - a) / k);
            return Mathf.Lerp(b, a, h) - k * h * (1f - h);
        }

        private static Vector2 Rotate(Vector2 p, float angle)
        {
            float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
            return new Vector2(c * p.x - s * p.y, s * p.x + c * p.y);
        }
    }
}
