using System;

namespace SawtakBeidak.SignUniverse
{
    public sealed class LabelSelector
    {
        public int Budget = 150;
        public float FacingMin = 0.25f;
        public float CellPixels = 16f;
        public float CharPixels = 22f;
        public float LabelPixels = 46f;
        public float MarkerPixels = 30f;
        public float PaddingPixels = 6f;

        public int[] Selected = new int[0];
        public float[] ScreenX = new float[0], ScreenY = new float[0], HalfWidth = new float[0];
        public int SelectedCount { get; private set; }
        public int CandidateCount { get; private set; }

        private int[] candidates = new int[0];
        private float[] keys = new float[0];
        private bool[] grid = new bool[0];
        private int gridW, gridH;

        public int Select(UniverseStore store, float[] mvp, float camX, float camY, float camZ, int screenWidth, int screenHeight,
                          int highlightSlot = -1)
        {
            EnsureSize(store.SlotEnd, screenWidth, screenHeight);
            int n = 0;
            for (int i = 0; i < store.SlotEnd; i++)
            {
                if (!store.IsAlive(i)) continue;
                float facing = store.X(i) * camX + store.Y(i) * camY + store.Z(i) * camZ;
                bool priority = i == highlightSlot || store.IsMine(i);
                if (facing < FacingMin && !(priority && facing > 0f)) continue;
                candidates[n] = i;
                keys[n] = -(facing + (store.IsMine(i) ? 2f : 0f) + (i == highlightSlot ? 4f : 0f));
                n++;
            }
            CandidateCount = n;
            if (n > 1) Array.Sort(keys, candidates, 0, n);

            Array.Clear(grid, 0, gridW * gridH);
            int chosen = 0;
            for (int k = 0; k < n && chosen < Budget; k++)
            {
                int i = candidates[k];
                float x = store.X(i), y = store.Y(i), z = store.Z(i);
                float cx = mvp[0] * x + mvp[1] * y + mvp[2] * z + mvp[3];
                float cy = mvp[4] * x + mvp[5] * y + mvp[6] * z + mvp[7];
                float cw = mvp[12] * x + mvp[13] * y + mvp[14] * z + mvp[15];
                if (cw <= 1e-4f) continue;
                float sx = (cx / cw * 0.5f + 0.5f) * screenWidth;
                float sy = (cy / cw * 0.5f + 0.5f) * screenHeight;
                string label = store.ShapedName(i);
                float halfW = ((label != null ? label.Length : 0) * CharPixels + MarkerPixels) * 0.5f + PaddingPixels;
                float halfH = LabelPixels * 0.5f + PaddingPixels;
                if (sx + halfW < 0 || sx - halfW > screenWidth || sy + halfH < 0 || sy - halfH > screenHeight) continue;
                if (!Claim(sx - halfW, sy - halfH, sx + halfW, sy + halfH)) continue;
                Selected[chosen] = i;
                ScreenX[chosen] = sx;
                ScreenY[chosen] = sy;
                HalfWidth[chosen] = halfW;
                chosen++;
            }
            SelectedCount = chosen;
            return chosen;
        }

        public int Pick(float x, float y, float extraPixels = 12f)
        {
            int best = -1;
            float bestD = float.MaxValue;
            float halfH = LabelPixels * 0.5f + PaddingPixels + extraPixels;
            for (int k = 0; k < SelectedCount; k++)
            {
                float dx = Math.Abs(x - ScreenX[k]), dy = Math.Abs(y - ScreenY[k]);
                if (dx > HalfWidth[k] + extraPixels || dy > halfH) continue;
                float d = dx * dx + dy * dy;
                if (d < bestD) { bestD = d; best = Selected[k]; }
            }
            return best;
        }

        private bool Claim(float x0, float y0, float x1, float y1)
        {
            int a = Clamp((int)(x0 / CellPixels), gridW), b = Clamp((int)(x1 / CellPixels), gridW);
            int c = Clamp((int)(y0 / CellPixels), gridH), d = Clamp((int)(y1 / CellPixels), gridH);
            for (int gy = c; gy <= d; gy++)
                for (int gx = a; gx <= b; gx++)
                    if (grid[gy * gridW + gx]) return false;
            for (int gy = c; gy <= d; gy++)
                for (int gx = a; gx <= b; gx++)
                    grid[gy * gridW + gx] = true;
            return true;
        }

        private static int Clamp(int v, int size) => v < 0 ? 0 : v >= size ? size - 1 : v;

        private void EnsureSize(int slots, int width, int height)
        {
            if (candidates.Length < slots) { candidates = new int[slots]; keys = new float[slots]; }
            if (Selected.Length < Budget)
            {
                Selected = new int[Budget]; ScreenX = new float[Budget]; ScreenY = new float[Budget]; HalfWidth = new float[Budget];
            }
            int w = Math.Max(1, (int)(width / CellPixels) + 1), h = Math.Max(1, (int)(height / CellPixels) + 1);
            if (w * h > grid.Length) grid = new bool[w * h];
            gridW = w; gridH = h;
        }
    }
}
