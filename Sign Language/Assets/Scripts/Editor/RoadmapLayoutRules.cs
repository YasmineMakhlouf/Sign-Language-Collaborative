using UnityEngine;

namespace SawtakBeidak.EditorTools
{
    internal static class RoadmapLayoutRules
    {
        public static readonly int[] LevelsPerUnit = { 3, 7, 2, 4 };

        public const int BuiltUnits = 3;

        public static bool LastLevelIsQuiz(int unit) => unit >= 1 && unit <= BuiltUnits;

        public const float NodeStep = 200f;
        public const float ZigzagAmplitude = 150f;
        public const float ZigzagFrequency = 1.15f;
        public const float CardOffsetX = 255f;
        public const float CardWidth = 560f;
        public const float CardHeight = 170f;

        public const float HalfRoad = 66f;
        public const float Margin = 10f;

        public static float CardSide(float xBefore, float xAfter) => xBefore + xAfter >= 0f ? -1f : 1f;

        public static float ClearanceShift(Vector2 before, Vector2 after, float cardX, float cardY, float cardWidth, float cardHeight)
        {
            float side = Mathf.Sign(cardX == 0f ? 1f : cardX);
            float inner = Mathf.Abs(cardX) - cardWidth * 0.5f;
            float need = HalfRoad - inner + Margin;
            float worst = 0f;
            for (int i = 0; i <= 20; i++)
            {
                float y = cardY - cardHeight * 0.5f + cardHeight * i / 20f;
                float t = Mathf.Approximately(after.y, before.y) ? 0.5f : (y - before.y) / (after.y - before.y);
                float x = Mathf.Lerp(before.x, after.x, t);
                worst = Mathf.Max(worst, need + side * x);
            }
            return worst > 0f ? -side * worst : 0f;
        }
    }
}
