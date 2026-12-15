using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

public static class SheetSplitter
{
    public static string Run(string sheetPath, string outDir, string[] names, int cols, int rows,
        int alphaLow, int alphaHigh, int keepRadius, double fill, string previewPath)
    {
        var log = new StringBuilder();
        int w, h;
        int[] px = Read(sheetPath, out w, out h);

        var a = new float[w * h];
        for (int i = 0; i < px.Length; i++)
        {
            double t = (((px[i] >> 24) & 255) - alphaLow) / (double)(alphaHigh - alphaLow);
            t = Math.Max(0, Math.Min(1, t));
            a[i] = (float)(t * t * (3 - 2 * t));
        }

        var label = new int[w * h];
        var sizes = new List<int> { 0 };
        var sumX = new List<double> { 0 };
        var sumY = new List<double> { 0 };
        var stack = new Stack<int>();
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] < 0.5f || label[i] != 0) continue;
            int id = sizes.Count; sizes.Add(0); sumX.Add(0); sumY.Add(0);
            label[i] = id; stack.Push(i);
            while (stack.Count > 0)
            {
                int j = stack.Pop();
                int x = j % w, y = j / w;
                sizes[id]++; sumX[id] += x; sumY[id] += y;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int k = ny * w + nx;
                    if (label[k] == 0 && a[k] >= 0.5f) { label[k] = id; stack.Push(k); }
                }
            }
        }

        double cellW = w / (double)cols, cellH = h / (double)rows;
        var results = new List<Bitmap>();
        var boxes = new List<Rectangle>();

        for (int c = 0; c < cols * rows; c++)
        {
            int cx = c % cols, cy = c / cols;
            int best = 0;
            for (int id = 1; id < sizes.Count; id++)
            {
                double mx = sumX[id] / sizes[id], my = sumY[id] / sizes[id];
                if ((int)(mx / cellW) == cx && (int)(my / cellH) == cy && sizes[id] > (best == 0 ? 0 : sizes[best])) best = id;
            }
            if (best == 0) { log.AppendLine(names[c] + ": NO CHARACTER FOUND"); results.Add(null); boxes.Add(Rectangle.Empty); continue; }

            int x0 = 0, x1 = w, y0 = 0, y1 = h;
            var dist = new int[w * h];
            for (int i = 0; i < dist.Length; i++) dist[i] = int.MaxValue;
            var queue = new Queue<int>();
            for (int i = 0; i < label.Length; i++)
                if (label[i] == best) { dist[i] = 0; queue.Enqueue(i); }
            while (queue.Count > 0)
            {
                int j = queue.Dequeue();
                if (dist[j] >= keepRadius) continue;
                int x = j % w, y = j / w;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < x0 || ny < y0 || nx >= x1 || ny >= y1) continue;
                    int k = ny * w + nx;
                    if (dist[k] != int.MaxValue || a[k] <= 0f) continue;
                    if (label[k] != 0 && label[k] != best && sizes[label[k]] > 2000) continue;
                    dist[k] = label[k] != 0 ? 0 : dist[j] + 1;
                    queue.Enqueue(k);
                }
            }

            int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            var cellPx = new int[(x1 - x0) * (y1 - y0)];
            int cw = x1 - x0;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int i = y * w + x;
                    float alpha = dist[i] != int.MaxValue ? a[i] : 0f;
                    if (alpha <= 0.004f) continue;
                    int rgb = alpha < 0.98f ? Decontaminate(px, a, label, dist, w, h, x, y) : px[i] & 0xFFFFFF;
                    cellPx[(y - y0) * cw + (x - x0)] = ((int)Math.Round(alpha * 255) << 24) | rgb;
                    if (alpha > 0.5f)
                    {
                        if (x < minX) minX = x; if (x > maxX) maxX = x;
                        if (y < minY) minY = y; if (y > maxY) maxY = y;
                    }
                }

            var bmp = new Bitmap(cw, y1 - y0, PixelFormat.Format32bppArgb);
            Write(bmp, cellPx);
            results.Add(bmp);
            boxes.Add(new Rectangle(minX - x0, minY - y0, maxX - minX + 1, maxY - minY + 1));
            bool touchesCellEdge = minX <= (int)(cx * cellW) || maxX >= (int)((cx + 1) * cellW) - 1;
            log.AppendLine(string.Format("{0}: component {1} px, box {2}x{3} at ({4},{5}){6}", names[c], sizes[best],
                maxX - minX + 1, maxY - minY + 1, minX, minY, touchesCellEdge ? " (extends past its cell)" : ""));
        }

        int maxSide = 0;
        foreach (var b in boxes) maxSide = Math.Max(maxSide, Math.Max(b.Width, b.Height));
        double scale = 512 * fill / maxSide;
        log.AppendLine(string.Format("shared scale {0:F3} (largest side {1}px -> {2:P0} of 512)", scale, maxSide, fill));

        var finals = new List<Bitmap>();
        for (int c = 0; c < results.Count; c++)
        {
            if (results[c] == null) { finals.Add(null); continue; }
            var box = boxes[c];
            var output = ScaleCentered(results[c], box, scale, 512);
            output.Save(System.IO.Path.Combine(outDir, names[c] + ".png"), ImageFormat.Png);
            finals.Add(output);
            results[c].Dispose();
        }

        if (previewPath != null)
        {
            SavePreview(finals, previewPath);
            SaveDetail(finals.GetRange(0, 4), previewPath.Replace(".png", "_detail_a.png"));
            SaveDetail(finals.GetRange(4, 4), previewPath.Replace(".png", "_detail_b.png"));
        }
        return log.ToString();
    }

    private static void SaveDetail(List<Bitmap> avatars, string path)
    {
        using (var sheet = new Bitmap(avatars.Count * 512, 1024, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(sheet))
        {
            using (var b = new SolidBrush(Color.FromArgb(0x2A, 0x1B, 0x45))) g.FillRectangle(b, 0, 0, sheet.Width, 512);
            using (var b = new SolidBrush(Color.FromArgb(0xF4, 0xEF, 0xFC))) g.FillRectangle(b, 0, 512, sheet.Width, 512);
            for (int i = 0; i < avatars.Count; i++)
            {
                if (avatars[i] == null) continue;
                g.DrawImageUnscaled(avatars[i], i * 512, 0);
                g.DrawImageUnscaled(avatars[i], i * 512, 512);
            }
            sheet.Save(path, ImageFormat.Png);
        }
    }

    private static int Decontaminate(int[] px, float[] a, int[] label, int[] dist, int w, int h, int x, int y)
    {
        for (int r = 1; r <= 4; r++)
        {
            double sr = 0, sg = 0, sb = 0, n = 0;
            for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
            {
                int nx = x + dx, ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                int k = ny * w + nx;
                if (a[k] < 0.98f || dist[k] == int.MaxValue) continue;
                sr += (px[k] >> 16) & 255; sg += (px[k] >> 8) & 255; sb += px[k] & 255; n++;
            }
            if (n > 0) return ((int)(sr / n) << 16) | ((int)(sg / n) << 8) | (int)(sb / n);
        }
        return px[y * w + x] & 0xFFFFFF;
    }

    private static Bitmap ScaleCentered(Bitmap src, Rectangle box, double scale, int size)
    {
        using (var premul = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppPArgb))
        {
            using (var g = Graphics.FromImage(premul))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(src, 0, 0, src.Width, src.Height);
            }
            var dest = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(dest))
            using (var attrs = new ImageAttributes())
            {
                g.Clear(Color.Transparent);
                g.CompositingMode = CompositingMode.SourceOver;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                attrs.SetWrapMode(WrapMode.TileFlipXY);
                float dw = (float)(box.Width * scale), dh = (float)(box.Height * scale);
                var target = new RectangleF((size - dw) / 2f, size - dh, dw, dh);
                g.DrawImage(premul, Rectangle.Round(target), box.X, box.Y, box.Width, box.Height, GraphicsUnit.Pixel, attrs);
            }
            var straight = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(straight))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(dest, 0, 0, size, size);
            }
            dest.Dispose();
            return straight;
        }
    }

    private static void SavePreview(List<Bitmap> avatars, string path)
    {
        int tile = 220, pad = 10;
        int n = avatars.Count;
        var dark = Color.FromArgb(0x2A, 0x1B, 0x45);
        var light = Color.FromArgb(0xF4, 0xEF, 0xFC);
        using (var sheet = new Bitmap(n * (tile + pad) + pad, 3 * (tile + pad) + pad, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(sheet))
        {
            g.Clear(Color.FromArgb(0x55, 0x55, 0x55));
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < n; i++)
            {
                if (avatars[i] == null) continue;
                int x = pad + i * (tile + pad);
                using (var b = new SolidBrush(dark)) g.FillRectangle(b, x, pad, tile, tile);
                g.DrawImage(avatars[i], x, pad, tile, tile);
                using (var b = new SolidBrush(light)) g.FillRectangle(b, x, pad * 2 + tile, tile, tile);
                g.DrawImage(avatars[i], x, pad * 2 + tile, tile, tile);

                int y = pad * 3 + tile * 2;
                using (var b = new SolidBrush(dark)) g.FillRectangle(b, x, y, tile, tile);
                using (var ring = new SolidBrush(Color.FromArgb(0xB4, 0x8C, 0xFF))) g.FillEllipse(ring, x + 8, y + 8, tile - 16, tile - 16);
                using (var inner = new SolidBrush(Color.FromArgb(0x3A, 0x28, 0x60))) g.FillEllipse(inner, x + 16, y + 16, tile - 32, tile - 32);
                using (var clip = new GraphicsPath())
                {
                    clip.AddEllipse(x + 18, y + 18, tile - 36, tile - 36);
                    var old = g.Clip;
                    g.SetClip(clip);
                    g.DrawImage(avatars[i], x + 18, y + 18, tile - 36, tile - 36);
                    g.Clip = old;
                }
            }
            sheet.Save(path, ImageFormat.Png);
        }
    }

    private static int[] Read(string path, out int w, out int h)
    {
        using (var bmp = new Bitmap(path))
        {
            w = bmp.Width; h = bmp.Height;
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var px = new int[w * h];
            Marshal.Copy(data.Scan0, px, 0, px.Length);
            bmp.UnlockBits(data);
            return px;
        }
    }

    private static void Write(Bitmap bmp, int[] px)
    {
        var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(px, 0, data.Scan0, px.Length);
        bmp.UnlockBits(data);
    }
}
