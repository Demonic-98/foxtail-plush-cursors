using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

public static class GhibliCutout
{
    static byte ClampB(double v) { return v < 0 ? (byte)0 : (v > 255 ? (byte)255 : (byte)Math.Round(v)); }

    public static Bitmap ExtractFromMagenta(string path, int targetMaxSide)
    {
        using (var srcRaw = new Bitmap(path))
        {
            var bmp = new Bitmap(srcRaw.Width, srcRaw.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp)) g.DrawImage(srcRaw, 0, 0, srcRaw.Width, srcRaw.Height);

            int w = bmp.Width, h = bmp.Height;
            var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            int stride = bd.Stride;
            byte[] buf = new byte[stride * h];
            Marshal.Copy(bd.Scan0, buf, 0, buf.Length);

            // Flood-fill exterior definite magenta pixels (mScore = min(R,B) - G)
            // Blush cheeks & peach inner ears have R > G > B => mScore < 0, 100% protected!
            bool[] isBg = new bool[w * h];
            var q = new Queue<int>(w * 8);
            Func<int, bool> isMag = (i) =>
            {
                int b = buf[i], g = buf[i + 1], r = buf[i + 2];
                int m = Math.Min(r, b) - g;
                return (m > 75 && r > 125 && b > 120);
            };
            for (int x = 0; x < w; x++)
            {
                int i0 = x * 4;
                if (!isBg[x] && isMag(i0)) { isBg[x] = true; q.Enqueue(x); }
                int idxB = (h - 1) * w + x;
                int i1 = (h - 1) * stride + x * 4;
                if (!isBg[idxB] && isMag(i1)) { isBg[idxB] = true; q.Enqueue(idxB); }
            }
            for (int y = 0; y < h; y++)
            {
                int idxL = y * w;
                if (!isBg[idxL] && isMag(y * stride)) { isBg[idxL] = true; q.Enqueue(idxL); }
                int idxR = y * w + w - 1;
                if (!isBg[idxR] && isMag(y * stride + (w - 1) * 4)) { isBg[idxR] = true; q.Enqueue(idxR); }
            }
            while (q.Count > 0)
            {
                int p = q.Dequeue();
                int x = p % w, y = p / w;
                if (x > 0 && !isBg[p - 1] && isMag(y * stride + (x - 1) * 4)) { isBg[p - 1] = true; q.Enqueue(p - 1); }
                if (x < w - 1 && !isBg[p + 1] && isMag(y * stride + (x + 1) * 4)) { isBg[p + 1] = true; q.Enqueue(p + 1); }
                if (y > 0 && !isBg[p - w] && isMag((y - 1) * stride + x * 4)) { isBg[p - w] = true; q.Enqueue(p - w); }
                if (y < h - 1 && !isBg[p + w] && isMag((y + 1) * stride + x * 4)) { isBg[p + w] = true; q.Enqueue(p + w); }
            }

            // Second pass: catch tiny enclosed magenta pockets between fuzzy grass hairs!
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    int i = y * stride + x * 4;
                    int b = buf[i], g = buf[i + 1], r = buf[i + 2];
                    int m = Math.Min(r, b) - g;
                    if (isBg[idx] || (m > 110 && r > 165 && b > 160))
                    {
                        isBg[idx] = true;
                        buf[i + 3] = 0;
                        continue;
                    }
                    // Soft feather & despill for boundary / fuzzy grass hair pixels
                    bool nearBg = false;
                    for (int dy = -4; dy <= 4 && !nearBg; dy += 2)
                    {
                        int yy = y + dy;
                        if (yy < 0 || yy >= h) continue;
                        for (int dx = -4; dx <= 4; dx += 2)
                        {
                            int xx = x + dx;
                            if (xx >= 0 && xx < w && isBg[yy * w + xx]) { nearBg = true; break; }
                        }
                    }
                    if (nearBg && m > 12)
                    {
                        // Soft alpha ramp based on magenta dominance
                        double a = 1.0 - Math.Max(0, Math.Min(1, (m - 12.0) / 88.0));
                        buf[i + 3] = ClampB(a * 255.0);
                        // VFX magenta despill: push R & B away from magenta toward neutral/warm
                        double maxB = g + 10.0;
                        double maxR = Math.Max(g + 22.0, r - (b - Math.Min(b, maxB)) * 0.8);
                        if (b > maxB) buf[i] = ClampB(b * 0.15 + maxB * 0.85);
                        if (r > maxR) buf[i + 2] = ClampB(r * 0.25 + maxR * 0.75);
                    }
                    else if (m > 28 && b > g + 26)
                    {
                        // Subtle global magenta bounce kill on hair tips
                        double excess = Math.Min(r - g, b - g) * 0.75;
                        buf[i] = ClampB(b - excess);
                        buf[i + 2] = ClampB(r - excess * 0.6);
                    }
                }
            }

            // Remove stray 1-10px floating specks
            KeepMainAndGrass(buf, w, h, stride);

            Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
            bmp.UnlockBits(bd);

            // Trim tight
            int minX = w, minY = h, maxX = 0, maxY = 0;
            var bd2 = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(bd2.Scan0, buf, 0, buf.Length);
            bmp.UnlockBits(bd2);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (buf[y * stride + x * 4 + 3] > 28)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
            int pad = 8;
            minX = Math.Max(0, minX - pad);
            minY = Math.Max(0, minY - pad);
            maxX = Math.Min(w - 1, maxX + pad);
            maxY = Math.Min(h - 1, maxY + pad);
            var crop = new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
            float sc = (float)targetMaxSide / Math.Max(crop.Width, crop.Height);
            int nw = Math.Max(1, (int)Math.Round(crop.Width * sc));
            int nh = Math.Max(1, (int)Math.Round(crop.Height * sc));
            var outBmp = new Bitmap(nw, nh, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(outBmp))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.DrawImage(bmp, new Rectangle(0, 0, nw, nh), crop, GraphicsUnit.Pixel);
            }
            bmp.Dispose();
            return outBmp;
        }
    }

    static void KeepMainAndGrass(byte[] buf, int w, int h, int stride)
    {
        int[] comp = new int[w * h];
        var sizes = new List<int> { 0 };
        var q = new Queue<int>(1024);
        int cid = 0;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int idx = y * w + x;
                if (comp[idx] != 0 || buf[y * stride + x * 4 + 3] <= 24) continue;
                cid++; int sz = 0; comp[idx] = cid; q.Enqueue(idx);
                while (q.Count > 0)
                {
                    int p = q.Dequeue(); sz++;
                    int px = p % w, py = p / w;
                    if (px > 0 && comp[p - 1] == 0 && buf[py * stride + (px - 1) * 4 + 3] > 24) { comp[p - 1] = cid; q.Enqueue(p - 1); }
                    if (px < w - 1 && comp[p + 1] == 0 && buf[py * stride + (px + 1) * 4 + 3] > 24) { comp[p + 1] = cid; q.Enqueue(p + 1); }
                    if (py > 0 && comp[p - w] == 0 && buf[(py - 1) * stride + px * 4 + 3] > 24) { comp[p - w] = cid; q.Enqueue(p - w); }
                    if (py < h - 1 && comp[p + w] == 0 && buf[(py + 1) * stride + px * 4 + 3] > 24) { comp[p + w] = cid; q.Enqueue(p + w); }
                }
                sizes.Add(sz);
            }
        }
        int best = 0;
        for (int i = 1; i < sizes.Count; i++) if (sizes[i] > best) best = sizes[i];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int idx = y * w + x;
                if (comp[idx] != 0 && sizes[comp[idx]] < Math.Max(40, best / 200))
                    buf[y * stride + x * 4 + 3] = 0;
            }
    }

    public static void Run(string srcJpg, string outDir, string artDir)
    {
        Directory.CreateDirectory(outDir);
        using (var master = ExtractFromMagenta(srcJpg, 560))
        {
            string masterPath = Path.Combine(outDir, "master_ghibli_holding.png");
            master.Save(masterPath, ImageFormat.Png);
            if (!string.IsNullOrEmpty(artDir))
                master.Save(Path.Combine(artDir, "master_ghibli_holding.png"), ImageFormat.Png);

            int w = master.Width, h = master.Height;
            var bd = master.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            byte[] buf = new byte[bd.Stride * h];
            Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
            master.UnlockBits(bd);

            // Detect dark pupils inside glasses & grass tip
            Func<double, double, double, double, PointF> findIris = (x0f, x1f, y0f, y1f) =>
            {
                double sx = 0, sy = 0, sw = 0;
                for (int y = (int)(y0f * h); y < (int)(y1f * h); y++)
                    for (int x = (int)(x0f * w); x < (int)(x1f * w); x++)
                    {
                        int i = y * bd.Stride + x * 4;
                        if (buf[i + 3] < 220) continue;
                        double lum = 0.299 * buf[i + 2] + 0.587 * buf[i + 1] + 0.114 * buf[i];
                        if (lum < 72)
                        {
                            double wt = (72 - lum) / 72.0;
                            sx += x * wt; sy += y * wt; sw += wt;
                        }
                    }
                return sw < 1 ? new PointF((float)(0.5 * (x0f + x1f) * w), (float)(0.5 * (y0f + y1f) * h))
                              : new PointF((float)(sx / sw), (float)(sy / sw));
            };

            // Based on visual inspection of ghibli_creature_foxtail_cursor_1798609701194.jpg:
            // Character is on the right half (x ~ 0.42..0.98), eyes ~ y=0.25..0.38
            var le = findIris(0.51, 0.62, 0.24, 0.36);
            var re = findIris(0.67, 0.78, 0.26, 0.38);

            // Find top-leftmost grass tip pixel
            int tipX = w, tipY = h;
            int bestDiag = int.MaxValue;
            for (int y = 0; y < (int)(h * 0.45); y++)
                for (int x = 0; x < (int)(w * 0.45); x++)
                {
                    if (buf[y * bd.Stride + x * 4 + 3] > 180)
                    {
                        int d = x + y;
                        if (d < bestDiag) { bestDiag = d; tipX = x; tipY = y; }
                    }
                }

            // Build beret cutout + clean body dome (Ghibli warm ink & watercolor!)
            var beret = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var body = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            byte[] bBuf = new byte[buf.Length];
            byte[] bdBuf = new byte[buf.Length];
            Array.Copy(buf, bdBuf, buf.Length);

            for (int y = 0; y < (int)(0.275 * h); y++)
            {
                double yf = (double)y / h;
                for (int x = (int)(0.36 * w); x < w; x++)
                {
                    double xf = (double)x / w;
                    int i = y * bd.Stride + x * 4;
                    if (buf[i + 3] == 0) continue;
                    double lum = 0.299 * buf[i + 2] + 0.587 * buf[i + 1] + 0.114 * buf[i];
                    // Charcoal beret tilted slightly down-right matching illustration!
                    double rimY = 0.215 + (xf - 0.55) * 0.11;
                    if (yf > rimY) continue;
                    if (yf < 0.10 && (xf < 0.52 || xf > 0.80) && lum > 105) continue; // protect ears
                    if (lum < 105)
                    {
                        bBuf[i] = buf[i]; bBuf[i + 1] = buf[i + 1]; bBuf[i + 2] = buf[i + 2]; bBuf[i + 3] = buf[i + 3];
                        bdBuf[i + 3] = 0;
                    }
                }
            }
            var rbd = beret.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(bBuf, 0, rbd.Scan0, bBuf.Length);
            beret.UnlockBits(rbd);
            beret.Save(Path.Combine(outDir, "ghibli_beret.png"), ImageFormat.Png);

            using (var tmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                var tbd = tmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                Marshal.Copy(bdBuf, 0, tbd.Scan0, bdBuf.Length);
                tmp.UnlockBits(tbd);
                using (var g = Graphics.FromImage(body))
                {
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    // Draw cute soft warm-taupe Ghibli head dome behind beret with sepia ink outline!
                    var st = g.Save();
                    g.TranslateTransform(w * 0.675f, h * 0.205f);
                    g.RotateTransform(10f);
                    var dome = new RectangleF(-w * 0.18f, -h * 0.11f, w * 0.36f, h * 0.20f);
                    using (var br = new SolidBrush(Color.FromArgb(255, 168, 152, 134)))
                    using (var hi = new SolidBrush(Color.FromArgb(140, 198, 184, 165)))
                    using (var ink = new Pen(Color.FromArgb(255, 68, 52, 42), 3.2f))
                    {
                        g.FillEllipse(br, dome);
                        g.FillEllipse(hi, -w * 0.10f, -h * 0.09f, w * 0.19f, h * 0.09f);
                        g.DrawArc(ink, dome, 185, 170);
                    }
                    // Adorable tiny cowlick fur tufts when beret pops off!
                    using (var pen = new Pen(Color.FromArgb(255, 68, 52, 42), 3.0f))
                    {
                        pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                        g.DrawCurve(pen, new[] { new PointF(-4, -h * 0.10f), new PointF(-12, -h * 0.135f), new PointF(-22, -h * 0.125f) });
                        g.DrawCurve(pen, new[] { new PointF(2, -h * 0.102f), new PointF(10, -h * 0.14f), new PointF(20, -h * 0.13f) });
                    }
                    g.Restore(st);
                    g.DrawImage(tmp, 0, 0);
                }
            }
            body.Save(Path.Combine(outDir, "ghibli_body.png"), ImageFormat.Png);

            // Save debug_ghibli_cutout.png
            using (var dbg = new Bitmap(1220, 460, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(dbg))
            using (var f = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold))
            using (var wb = new SolidBrush(Color.White))
            {
                g.Clear(Color.FromArgb(255, 24, 28, 36));
                Action<string, Bitmap, int, Color> drawCard = (label, img, x, bg) =>
                {
                    var r = new Rectangle(x, 38, 286, 404);
                    using (var br = new SolidBrush(bg)) g.FillRectangle(br, r);
                    float sc = Math.Min(270f / img.Width, 388f / img.Height);
                    float dw = img.Width * sc, dh = img.Height * sc;
                    g.DrawImage(img, r.X + (r.Width - dw) * 0.5f, r.Y + (r.Height - dh) * 0.5f, dw, dh);
                    g.DrawString(label, f, wb, x + 4, 10);
                };
                drawCard("Master (Dark)", master, 16, Color.FromArgb(255, 16, 18, 24));
                drawCard("Master (Light)", master, 316, Color.FromArgb(255, 248, 249, 252));
                drawCard("Body No-Beret", body, 616, Color.FromArgb(255, 42, 48, 58));

                // Landmarks overlay
                var lr = new Rectangle(916, 38, 286, 404);
                using (var br = new SolidBrush(Color.FromArgb(255, 28, 32, 40))) g.FillRectangle(br, lr);
                float lsc = Math.Min(270f / w, 388f / h);
                float lox = lr.X + (lr.Width - w * lsc) * 0.5f;
                float loy = lr.Y + (lr.Height - h * lsc) * 0.5f;
                g.DrawImage(master, lox, loy, w * lsc, h * lsc);
                using (var pE = new Pen(Color.Lime, 2.2f))
                using (var pT = new Pen(Color.Red, 2.5f))
                {
                    float er = w * 0.045f * lsc;
                    g.DrawEllipse(pE, lox + le.X * lsc - er, loy + le.Y * lsc - er, er * 2, er * 2);
                    g.DrawEllipse(pE, lox + re.X * lsc - er, loy + re.Y * lsc - er, er * 2, er * 2);
                    g.DrawEllipse(pT, lox + tipX * lsc - 7, loy + tipY * lsc - 7, 14, 14);
                }
                g.DrawString("Landmarks", f, wb, 920, 10);
                dbg.Save(Path.Combine(outDir, "debug_ghibli_cutout.png"), ImageFormat.Png);
            }

            beret.Dispose();
            body.Dispose();

            string json = string.Format(CultureInfo.InvariantCulture,
                "{{\"w\":{0},\"h\":{1},\"leftEyeX\":{2:F1},\"leftEyeY\":{3:F1},\"rightEyeX\":{4:F1},\"rightEyeY\":{5:F1},\"tipX\":{6},\"tipY\":{7}}}",
                w, h, le.X, le.Y, re.X, re.Y, tipX, tipY);
            File.WriteAllText(Path.Combine(outDir, "ghibli_landmarks.json"), json);
            Console.WriteLine("GHIBLI_CUTOUT_OK " + json);
        }
    }
}
