using System.Runtime.CompilerServices;
using SawtakBeidak.Games;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Learning.Lessons
{
    public static class SignBadgeLayout
    {
        private const float WordHeightScale = 0.74f;
        private const float WordFontScale = 0.6f;
        private const float HorizontalPadding = 30f;
        private const float MaxWidthOfCard = 0.46f;

        private sealed class Original
        {
            public Sprite Sprite;
            public Image.Type Type;
            public float PixelsPerUnit;
            public Vector2 Size, Pivot, Position;
            public float FontSize, FontMin, FontMax;
            public bool AutoSize;
            public TextWrappingModes Wrapping;
        }

        private static readonly ConditionalWeakTable<TMP_Text, Original> Originals = new ConditionalWeakTable<TMP_Text, Original>();

        public static void Show(TMP_Text label, string sign, Sprite pillSprite)
        {
            if (label == null) return;
            var badge = label.transform.parent as RectTransform;
            var image = badge != null ? badge.GetComponent<Image>() : null;
            if (image == null)
            {
                ArabicText.ApplyAuto(label, sign);
                return;
            }
            var original = Originals.GetValue(label, _ => new Original
            {
                Sprite = image.sprite, Type = image.type, PixelsPerUnit = image.pixelsPerUnitMultiplier,
                Size = badge.sizeDelta, Pivot = badge.pivot, Position = badge.anchoredPosition,
                FontSize = label.fontSize, FontMin = label.fontSizeMin, FontMax = label.fontSizeMax,
                AutoSize = label.enableAutoSizing, Wrapping = label.textWrappingMode,
            });

            Restore(label, badge, image, original);
            ArabicText.ApplyAuto(label, sign);
            if (!HealthCatalog.IsHealthSign(sign) || pillSprite == null) return;

            float height = Mathf.Round(original.Size.y * WordHeightScale);
            float font = Mathf.Round(original.FontSize * WordFontScale);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.fontSize = font;
            float width = label.GetPreferredValues(label.text, 10000f, height).x + HorizontalPadding * 2f;

            var card = badge.parent as RectTransform;
            float left = original.Position.x - original.Size.x * original.Pivot.x;
            float maxWidth = card != null && card.rect.width > 1f ? card.rect.width * MaxWidthOfCard : 380f;
            if (width > maxWidth)
            {
                label.enableAutoSizing = true;
                label.fontSizeMax = font;
                label.fontSizeMin = Mathf.Max(20f, font * 0.6f);
                width = maxWidth;
            }
            width = Mathf.Max(width, height);

            float centerY = original.Position.y + (0.5f - original.Pivot.y) * original.Size.y;
            badge.pivot = new Vector2(0f, 0.5f);
            badge.sizeDelta = new Vector2(width, height);
            badge.anchoredPosition = new Vector2(left, centerY);
            image.sprite = pillSprite;
            image.type = Image.Type.Sliced;
            float border = Mathf.Max(1f, pillSprite.border.x);
            image.pixelsPerUnitMultiplier = border * 100f / (Mathf.Max(1f, pillSprite.pixelsPerUnit) * height * 0.5f);
        }

        private static void Restore(TMP_Text label, RectTransform badge, Image image, Original original)
        {
            image.sprite = original.Sprite;
            image.type = original.Type;
            image.pixelsPerUnitMultiplier = original.PixelsPerUnit;
            badge.pivot = original.Pivot;
            badge.sizeDelta = original.Size;
            badge.anchoredPosition = original.Position;
            label.fontSize = original.FontSize;
            label.fontSizeMin = original.FontMin;
            label.fontSizeMax = original.FontMax;
            label.enableAutoSizing = original.AutoSize;
            label.textWrappingMode = original.Wrapping;
        }
    }
}
