using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

public static class GhibliCursorBuilder
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadImageW(IntPtr hInst, string name, uint type, int cx, int cy, uint fuLoad);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool DestroyCursor(IntPtr hCursor);

    const uint IMAGE_CURSOR = 2;
    const uint LR_LOADFROMFILE = 0x0010;

    static readonly Color InkSepia = Color.FromArgb(255, 62, 46, 36);
    static readonly Color CreamWarm = Color.FromArgb(255, 255, 249, 232);
    static readonly Color BlushPink = Color.FromArgb(140, 244, 148, 142);
    static readonly Color GoldSoft = Color.FromArgb(255, 252, 224, 128);
    static readonly Color SageSoft = Color.FromArgb(255, 178, 212, 122);

    static byte ClampB(double v) { return v < 0 ? (byte)0 : (v > 255 ? (byte)255 : (byte)Math.Round(v)); }

    public enum EyeStyle { Original, Blink, Sparkle, Spiral, WideStartled, SquintBoth, SniperWink, HappyArc }
    public enum MouthStyle { Original, TinyO, HappyOpen, DeterminedTeeth }

    public class Pose
    {
        public float AnchorX = 132f;   // bottom center of character in 256x256
        public float AnchorY = 248f;
        public float Scale = 0.415f;   // 560 * 0.415 => 232px tall => prominent ~58px hero at 64px!
        public float RotDeg = 0f;
        public float SquashX = 1f;
        public float SquashY = 1f;
        public float ShearX = 0f;
        public float BeretLiftY = 0f;
        public float BeretLiftX = 0f;
        public float BeretTiltDeg = 0f;
        public bool ShowSeparatedBeret = false;
        public EyeStyle Eye = EyeStyle.Original;
        public float SpiralPhase = 0f;
        public MouthStyle Mouth = MouthStyle.Original;
        public float ExtraBlush = 0f;   // 0..1 soft rosy watercolor blush boost
        public float GlassesGlint = -1f; // 0..1 warm anime glint across glasses
        public float GlassesTiltDeg = 0f;
        public bool HideOriginalEyeColor = false;
        public bool ShiftTipToHotspot = false;
        // Interactive grass bend parameters (when rendering charHoldBase + bent canonGrass)
        public bool UseSeparateGrass = false;
        public float GrassBend = 0f;       // perpendicular bow in 256-canvas px (negative bows out-left/up, positive whips toward face)
        public float GrassSWave = 0f;      // subtle elastic vibration
        public float GrassTipShiftX = 0f;  // extra tip displacement (e.g., stuck tip resisting backward pull!)
        public float GrassTipShiftY = 0f;
        public float GrassScaleLen = 1f;
    }

    public class GrassSplit
    {
        public Bitmap CharHoldBase;      // master with upper grass cleanly removed & healed
        public Bitmap BodyHoldNoBeret;   // charHoldBase with beret removed & furry dome drawn
        public Bitmap BeretClean;        // beret isolated cleanly
        public Bitmap CanonGrass;        // straight vertical upper grass (tip at top u=0, paw grip at bottom u=1)
        public float GripX, GripY;       // exact stem-in-paw coordinate in master coords
        public float TipX, TipY;         // exact grass tip coordinate in master coords
        public float GrassLen;           // distance Tip->Grip in master coords
        public float GrassWidth;         // width of extracted canonGrass
    }

    // Surgically separates the protruding upper foxtail grass from the gripping top paw,
    // heals the small 10px stem track across the shoulder/fur behind it, and builds a straight canonical strip!
    static GrassSplit SeparateUpperGrass(Bitmap master, string cutDir)
    {
        int w = master.Width, h = master.Height;
        float tipX = 10f, tipY = 19f;
        float gripX = 225f, gripY = 301f;

        var sbd = master.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int stride = sbd.Stride;
        byte[] src = new byte[stride * h];
        Marshal.Copy(sbd.Scan0, src, 0, src.Length);
        master.UnlockBits(sbd);

        bool[] isGrass = new bool[w * h];
        // 1. Upper fuzzy grass head (left upper region x < 215, y < 226)
        for (int y = 0; y < 226; y++)
        {
            for (int x = 0; x < 215; x++)
            {
                int i = y * stride + x * 4;
                if (src[i + 3] < 16) continue;
                int b = src[i], g = src[i + 1], r = src[i + 2];
                if (y > 140 && x > 185 && (g < r - 12 || g < b + 16)) continue;
                if (y > 205 && x > 180) continue;
                isGrass[y * w + x] = true;
            }
        }
        // 2. Clean surgical stem mask from y=200 down to exact top paw entry y=303 along measured line
        for (int y = 200; y <= 303; y++)
        {
            double cx = 185.0 + (y - 230.0) * (225.0 - 185.0) / (300.0 - 230.0);
            for (int x = (int)(cx - 10); x <= (int)(cx + 10); x++)
            {
                if (x < 0 || x >= w) continue;
                int i = y * stride + x * 4;
                if (src[i + 3] < 16) continue;
                int b = src[i], g = src[i + 1], r = src[i + 2];
                bool isGreen = (g > r - 18 && g > b + 14);
                bool nearCenter = Math.Abs(x - cx) <= 6.2;
                double lum = 0.299 * r + 0.587 * g + 0.114 * b;
                if (isGreen || (nearCenter && lum < 120))
                {
                    isGrass[y * w + x] = true;
                }
            }
        }

        var upperGrass = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var charHold = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        byte[] gBuf = new byte[src.Length];
        byte[] cBuf = new byte[src.Length];
        Array.Copy(src, cBuf, src.Length);

        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int idx = y * w + x;
                int i = y * stride + x * 4;
                if (isGrass[idx])
                {
                    gBuf[i] = src[i]; gBuf[i + 1] = src[i + 1]; gBuf[i + 2] = src[i + 2]; gBuf[i + 3] = src[i + 3];
                    cBuf[i + 3] = 0;
                }
            }

        // Heal erased thin stem stripe on charHoldBase (y = 205..303) using horizontal neighbor interpolation!
        for (int y = 205; y <= 303; y++)
        {
            double cx = 185.0 + (y - 230.0) * (225.0 - 185.0) / (300.0 - 230.0);
            int lx = Math.Max(0, (int)(cx - 12));
            int rx = Math.Min(w - 1, (int)(cx + 12));
            while (lx > 0 && cBuf[y * stride + lx * 4 + 3] < 200) lx--;
            while (rx < w - 1 && cBuf[y * stride + rx * 4 + 3] < 200) rx++;
            bool hasL = cBuf[y * stride + lx * 4 + 3] >= 200 && (cx - lx) < 26;
            bool hasR = cBuf[y * stride + rx * 4 + 3] >= 200 && (rx - cx) < 26;
            if (hasL && hasR)
            {
                for (int x = lx + 1; x < rx; x++)
                {
                    if (!isGrass[y * w + x]) continue;
                    double t = (double)(x - lx) / (rx - lx);
                    int ii = y * stride + x * 4;
                    int il = y * stride + lx * 4;
                    int ir = y * stride + rx * 4;
                    cBuf[ii]     = ClampB(cBuf[il]     * (1 - t) + cBuf[ir]     * t);
                    cBuf[ii + 1] = ClampB(cBuf[il + 1] * (1 - t) + cBuf[ir + 1] * t);
                    cBuf[ii + 2] = ClampB(cBuf[il + 2] * (1 - t) + cBuf[ir + 2] * t);
                    cBuf[ii + 3] = 255;
                }
            }
        }

        var ubd = upperGrass.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(gBuf, 0, ubd.Scan0, gBuf.Length);
        upperGrass.UnlockBits(ubd);

        var cbd = charHold.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(cBuf, 0, cbd.Scan0, cBuf.Length);
        charHold.UnlockBits(cbd);

        float dx = gripX - tipX;
        float dy = gripY - tipY;
        float grassLen = (float)Math.Sqrt(dx * dx + dy * dy);
        float grassAngDeg = (float)(Math.Atan2(dy, dx) * 180.0 / Math.PI);
        float rotToVert = 90f - grassAngDeg;
        int canonW = 148;
        int canonH = (int)Math.Ceiling(grassLen) + 28;
        var canon = new Bitmap(canonW, canonH, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(canon))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TranslateTransform(canonW * 0.5f, canonH - 12f);
            g.RotateTransform(rotToVert);
            g.DrawImage(upperGrass, -gripX, -gripY, w, h);
        }
        upperGrass.Dispose();

        Bitmap beretClean;
        Bitmap bodyHoldNoBeret = CleanGhibliBodyNoBeret(charHold, out beretClean);

        return new GrassSplit
        {
            CharHoldBase = charHold,
            BodyHoldNoBeret = bodyHoldNoBeret,
            BeretClean = beretClean,
            CanonGrass = canon,
            GripX = gripX,
            GripY = gripY,
            TipX = tipX,
            TipY = tipY,
            GrassLen = grassLen,
            GrassWidth = canonW
        };
    }

    static PointF TransformMasterPoint(int mw, int mh, Pose p, float mx, float my)
    {
        float dw = mw * p.Scale, dh = mh * p.Scale;
        float lx = (mx * p.Scale) - dw * 0.62f;
        float ly = (my * p.Scale) - dh;
        float sx = p.SquashX * lx + p.ShearX * ly;
        float sy = p.SquashY * ly;
        double rad = p.RotDeg * Math.PI / 180.0;
        float c = (float)Math.Cos(rad), s = (float)Math.Sin(rad);
        float rx = c * sx - s * sy;
        float ry = s * sx + c * sy;
        return new PointF(p.AnchorX + rx, p.AnchorY + ry);
    }

    static void DrawBentGhibliGrass(Graphics g, GrassSplit split, PointF tipW, PointF gripW, float scale, float bend, float sWave)
    {
        float dx = gripW.X - tipW.X;
        float dy = gripW.Y - tipW.Y;
        float len = (float)Math.Sqrt(dx * dx + dy * dy);
        if (len < 12f) return;

        float ux = dx / len, uy = dy / len;
        float nx = -uy, ny = ux;
        float drawW = split.GrassWidth * scale;
        int gw = split.CanonGrass.Width, gh = split.CanonGrass.Height;
        int slices = 40;

        Func<float, PointF> eval = (u) =>
        {
            float bx = tipW.X + ux * (len * u);
            float by = tipW.Y + uy * (len * u);
            float bow = (float)Math.Pow(1f - u, 1.35) * 4f * u * 1.45f * bend;
            float vib = (float)Math.Sin(u * Math.PI * 2.2) * (1f - u) * sWave;
            return new PointF(bx + nx * (bow + vib), by + ny * (bow + vib));
        };

        for (int s = slices - 1; s >= 0; s--)
        {
            float u0 = Math.Max(0f, (float)s / slices - 0.015f);
            float u1 = Math.Min(1f, (float)(s + 1) / slices + 0.015f);
            PointF p0 = eval(u0);
            PointF p1 = eval(u1);
            float tx = p1.X - p0.X, ty = p1.Y - p0.Y;
            float sl = (float)Math.Sqrt(tx * tx + ty * ty);
            if (sl < 0.25f) continue;
            float pnx = -ty / sl, pny = tx / sl;
            float hw = drawW * 0.5f;
            var dest = new[]
            {
                new PointF(p0.X - pnx * hw, p0.Y - pny * hw),
                new PointF(p0.X + pnx * hw, p0.Y + pny * hw),
                new PointF(p1.X - pnx * hw, p1.Y - pny * hw)
            };
            float srcY0 = u0 * (gh - 12);
            float srcH = Math.Max(1f, (u1 - u0) * (gh - 12));
            g.DrawImage(split.CanonGrass, dest, new RectangleF(0f, srcY0, gw, srcH), GraphicsUnit.Pixel);
        }
    }

    static readonly int[] AniSizes = { 96, 64, 48, 32 };

    public class MultiFrame : IDisposable
    {
        public readonly Dictionary<int, Bitmap> Sizes = new Dictionary<int, Bitmap>();
        public Bitmap Bmp64 { get { return Sizes[64]; } }
        public Bitmap BmpMax { get { return Sizes[96]; } }
        public void Dispose()
        {
            foreach (var bmp in Sizes.Values)
            {
                if (bmp != null) bmp.Dispose();
            }
            Sizes.Clear();
        }
    }

    public class Spec
    {
        public string FileName, Slot, Name, Gimmick;
        public int HotX, HotY;
        public int[] Rates;
        public List<MultiFrame> Frames = new List<MultiFrame>();
    }

    // Refine beret-less body dome so zero dark brim sliver remains on the right side when beret pops off!
    static Bitmap CleanGhibliBodyNoBeret(Bitmap master, out Bitmap beretClean)
    {
        int w = master.Width, h = master.Height;
        beretClean = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var bodyClean = new Bitmap(w, h, PixelFormat.Format32bppArgb);

        var sbd = master.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] src = new byte[sbd.Stride * h];
        Marshal.Copy(sbd.Scan0, src, 0, src.Length);
        master.UnlockBits(sbd);

        byte[] bBuf = new byte[src.Length];
        byte[] dBuf = new byte[src.Length];
        Array.Copy(src, dBuf, src.Length);

        for (int y = 0; y < (int)(0.30 * h); y++)
        {
            double yf = (double)y / h;
            for (int x = (int)(0.36 * w); x < w; x++)
            {
                double xf = (double)x / w;
                int i = y * sbd.Stride + x * 4;
                if (src[i + 3] == 0) continue;
                double lum = 0.299 * src[i + 2] + 0.587 * src[i + 1] + 0.114 * src[i];
                // Follows tilted beret rim all the way across right edge too!
                double rimY = 0.206 + (xf - 0.50) * 0.17;
                if (yf > rimY) continue;
                if (yf < 0.105 && (xf < 0.52 || xf > 0.80) && lum > 100) continue; // protect ears
                if (lum < 105)
                {
                    bBuf[i] = src[i]; bBuf[i + 1] = src[i + 1]; bBuf[i + 2] = src[i + 2]; bBuf[i + 3] = src[i + 3];
                    dBuf[i + 3] = 0;
                }
            }
        }

        var bbd = beretClean.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(bBuf, 0, bbd.Scan0, bBuf.Length);
        beretClean.UnlockBits(bbd);

        using (var tmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            var tbd = tmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(dBuf, 0, tbd.Scan0, dBuf.Length);
            tmp.UnlockBits(tbd);

            using (var g = Graphics.FromImage(bodyClean))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                // Cute round warm-taupe Ghibli head dome behind ears & beret with soft ink outline!
                var st = g.Save();
                g.TranslateTransform(w * 0.675f, h * 0.205f);
                g.RotateTransform(11f);
                var dome = new RectangleF(-w * 0.195f, -h * 0.115f, w * 0.39f, h * 0.215f);
                using (var br = new SolidBrush(Color.FromArgb(255, 174, 158, 138)))
                using (var hi = new SolidBrush(Color.FromArgb(145, 206, 192, 174)))
                using (var ink = new Pen(InkSepia, 3.6f))
                {
                    g.FillEllipse(br, dome);
                    g.FillEllipse(hi, -w * 0.105f, -h * 0.095f, w * 0.20f, h * 0.095f);
                    g.DrawArc(ink, dome, 182, 176);
                }
                // Adorable cowlick fur tufts popping up when beret floats off!
                using (var pen = new Pen(InkSepia, 3.2f))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    g.DrawCurve(pen, new[] { new PointF(-4, -h * 0.108f), new PointF(-12, -h * 0.142f), new PointF(-24, -h * 0.132f) });
                    g.DrawCurve(pen, new[] { new PointF(2, -h * 0.110f), new PointF(10, -h * 0.148f), new PointF(22, -h * 0.136f) });
                }
                g.Restore(st);
                g.DrawImage(tmp, 0, 0);
            }
        }
        return bodyClean;
    }

    static void DrawSpiral(Graphics g, float cx, float cy, float maxR, float phase, Color color, float lineW)
    {
        int steps = 38;
        var pts = new PointF[steps];
        for (int i = 0; i < steps; i++)
        {
            float t = (float)i / (steps - 1);
            float ang = phase + t * (float)(Math.PI * 5.0);
            float r = maxR * (0.10f + 0.90f * t);
            pts[i] = new PointF(cx + (float)Math.Cos(ang) * r, cy + (float)Math.Sin(ang) * r);
        }
        using (var pen = new Pen(color, lineW))
        {
            pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
            g.DrawLines(pen, pts);
        }
    }

    // Eyes that visibly STARE at (target): cream sclera + sepia rim + iris shifted toward target + glossy catchlight
    static void DrawTrackingEye(Graphics g, PointF c, float r, PointF target)
    {
        float er = r * 1.18f;
        float dx = target.X - c.X, dy = target.Y - c.Y;
        float len = (float)Math.Sqrt(dx * dx + dy * dy);
        float ux = len < 0.001f ? 0f : dx / len, uy = len < 0.001f ? 0f : dy / len;
        float off = er * 0.42f;
        float pr = r * 0.66f;
        float px = c.X + ux * off, py = c.Y + uy * off;
        using (var wb = new SolidBrush(Color.FromArgb(255, 255, 252, 244)))
        using (var rim = new Pen(InkSepia, 2.0f))
        using (var pb = new SolidBrush(Color.FromArgb(255, 58, 38, 28)))
        using (var hi = new SolidBrush(Color.White))
        {
            g.FillEllipse(wb, c.X - er, c.Y - er * 1.05f, er * 2f, er * 2.1f);
            g.DrawEllipse(rim, c.X - er, c.Y - er * 1.05f, er * 2f, er * 2.1f);
            g.FillEllipse(pb, px - pr, py - pr, pr * 2f, pr * 2f);
            g.FillEllipse(hi, px - pr * 0.1f, py - pr * 0.75f, pr * 0.55f, pr * 0.55f);
        }
    }

    // Feathered oval crop of the clasped paws so a swinging stem passes physically INSIDE both hands
    static Bitmap MakePawOverlay(Bitmap src, float cx, float cy, float rx, float ry)
    {
        int w = src.Width, h = src.Height;
        var outBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var sbd = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] buf = new byte[sbd.Stride * h];
        Marshal.Copy(sbd.Scan0, buf, 0, buf.Length);
        src.UnlockBits(sbd);
        int stride = sbd.Stride;
        byte[] ob = new byte[buf.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float nx = (x - cx) / rx, ny = (y - cy) / ry;
                float d = (float)Math.Sqrt(nx * nx + ny * ny);
                if (d >= 1f) continue;
                float wgt = d < 0.7f ? 1f : (1f - d) / 0.3f;
                int i = y * stride + x * 4;
                ob[i] = buf[i]; ob[i + 1] = buf[i + 1]; ob[i + 2] = buf[i + 2];
                ob[i + 3] = ClampB(buf[i + 3] * wgt);
            }
        var obd = outBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(ob, 0, obd.Scan0, ob.Length);
        outBmp.UnlockBits(obd);
        return outBmp;
    }

    static void DrawEye(Graphics g, float cx, float cy, float r, EyeStyle style, float spiralPhase, bool isLeft)
    {
        if (style == EyeStyle.Original) return;

        if (style == EyeStyle.Blink)
        {
            using (var bg = new SolidBrush(Color.FromArgb(255, 224, 210, 192)))
            using (var pen = new Pen(InkSepia, 3.6f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                g.FillEllipse(bg, cx - r * 1.1f, cy - r * 0.95f, r * 2.2f, r * 1.9f);
                g.DrawArc(pen, cx - r * 0.85f, cy - r * 0.2f, r * 1.7f, r * 0.9f, 195, 150);
            }
        }
        else if (style == EyeStyle.HappyArc)
        {
            using (var bg = new SolidBrush(Color.FromArgb(255, 224, 210, 192)))
            using (var pen = new Pen(InkSepia, 3.8f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                g.FillEllipse(bg, cx - r * 1.1f, cy - r * 0.95f, r * 2.2f, r * 1.9f);
                g.DrawArc(pen, cx - r * 0.8f, cy - r * 0.25f, r * 1.6f, r * 1.0f, 185, 170);
            }
        }
        else if (style == EyeStyle.Sparkle)
        {
            float er = r * 1.18f;
            using (var wb = new SolidBrush(Color.FromArgb(255, 255, 252, 244)))
            using (var rim = new Pen(InkSepia, 2.2f))
            using (var pb = new SolidBrush(Color.FromArgb(255, 58, 38, 28)))
            {
                g.FillEllipse(wb, cx - er, cy - er * 1.05f, er * 2, er * 2.1f);
                g.DrawEllipse(rim, cx - er, cy - er * 1.05f, er * 2, er * 2.1f);
                float pr = r * 0.72f;
                g.FillEllipse(pb, cx - pr - 1.5f, cy - pr - 1f, pr * 2, pr * 2);
                DrawSparkle(g, cx - pr * 0.45f, cy - pr * 0.45f, pr * 0.72f, Color.FromArgb(255, 255, 246, 175));
                using (var hi = new SolidBrush(Color.White))
                    g.FillEllipse(hi, cx + pr * 0.15f, cy + pr * 0.15f, pr * 0.42f, pr * 0.42f);
            }
        }
        else if (style == EyeStyle.Spiral)
        {
            float er = r * 1.42f;
            using (var wb = new SolidBrush(Color.FromArgb(255, 255, 251, 242)))
            using (var rim = new Pen(InkSepia, 2.6f))
            {
                g.FillEllipse(wb, cx - er, cy - er, er * 2, er * 2);
                g.DrawEllipse(rim, cx - er, cy - er, er * 2, er * 2);
            }
            DrawSpiral(g, cx, cy, er * 0.85f, isLeft ? spiralPhase : -spiralPhase, InkSepia, Math.Max(3.2f, r * 0.34f));
        }
        else if (style == EyeStyle.WideStartled)
        {
            float er = r * 1.38f;
            using (var wb = new SolidBrush(Color.White))
            using (var rim = new Pen(InkSepia, 2.6f))
            using (var pb = new SolidBrush(InkSepia))
            using (var hi = new SolidBrush(Color.White))
            {
                g.FillEllipse(wb, cx - er, cy - er * 1.08f, er * 2, er * 2.16f);
                g.DrawEllipse(rim, cx - er, cy - er * 1.08f, er * 2, er * 2.16f);
                float pr = r * 0.36f;
                g.FillEllipse(pb, cx - pr - 2, cy - pr - 1, pr * 2, pr * 2);
                g.FillEllipse(hi, cx - pr - 2.5f, cy - pr - 1.5f, pr * 0.65f, pr * 0.65f);
            }
        }
        else if (style == EyeStyle.SquintBoth)
        {
            using (var bg = new SolidBrush(Color.FromArgb(255, 224, 210, 192)))
            using (var pen = new Pen(InkSepia, Math.Max(3.6f, r * 0.36f)))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                g.FillEllipse(bg, cx - r * 1.1f, cy - r * 1.0f, r * 2.2f, r * 2.0f);
                if (isLeft)
                    g.DrawLines(pen, new[] { new PointF(cx - r * 0.65f, cy - r * 0.5f), new PointF(cx + r * 0.45f, cy), new PointF(cx - r * 0.65f, cy + r * 0.5f) });
                else
                    g.DrawLines(pen, new[] { new PointF(cx + r * 0.65f, cy - r * 0.5f), new PointF(cx - r * 0.45f, cy), new PointF(cx + r * 0.65f, cy + r * 0.5f) });
            }
        }
        else if (style == EyeStyle.SniperWink)
        {
            if (isLeft)
            {
                using (var bg = new SolidBrush(Color.FromArgb(255, 224, 210, 192)))
                using (var pen = new Pen(InkSepia, Math.Max(3.4f, r * 0.34f)))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    g.FillEllipse(bg, cx - r * 1.1f, cy - r * 1.0f, r * 2.2f, r * 2.0f);
                    g.DrawLines(pen, new[] { new PointF(cx - r * 0.6f, cy - r * 0.45f), new PointF(cx + r * 0.45f, cy), new PointF(cx - r * 0.6f, cy + r * 0.45f) });
                }
            }
        }
    }

    static void DrawMouth(Graphics g, float mx, float my, float mw, float mh, MouthStyle style)
    {
        if (style == MouthStyle.Original) return;

        if (style == MouthStyle.TinyO)
        {
            // Cute childlike startled "O" mouth ("诶?!")
            float rx = mw * 0.32f, ry = mh * 1.05f;
            using (var dark = new SolidBrush(Color.FromArgb(255, 86, 42, 40)))
            using (var tongue = new SolidBrush(Color.FromArgb(255, 232, 134, 132)))
            using (var teeth = new SolidBrush(CreamWarm))
            using (var rim = new Pen(InkSepia, 2.8f))
            {
                g.FillEllipse(dark, mx - rx, my - ry * 0.35f, rx * 2, ry * 1.35f);
                g.FillEllipse(tongue, mx - rx * 0.6f, my + ry * 0.45f, rx * 1.2f, ry * 0.48f);
                g.FillRectangle(teeth, mx - rx * 0.36f, my - ry * 0.3f, rx * 0.34f, ry * 0.34f);
                g.FillRectangle(teeth, mx + rx * 0.02f, my - ry * 0.3f, rx * 0.34f, ry * 0.34f);
                g.DrawEllipse(rim, mx - rx, my - ry * 0.35f, rx * 2, ry * 1.35f);
            }
        }
        else if (style == MouthStyle.HappyOpen)
        {
            float rx = mw * 0.42f, ry = mh * 0.90f;
            using (var dark = new SolidBrush(Color.FromArgb(255, 96, 48, 44)))
            using (var tongue = new SolidBrush(Color.FromArgb(255, 238, 140, 138)))
            using (var teeth = new SolidBrush(CreamWarm))
            using (var rim = new Pen(InkSepia, 2.6f))
            {
                var r = new RectangleF(mx - rx, my - ry * 0.35f, rx * 2, ry * 1.55f);
                g.FillPie(dark, r.X, r.Y, r.Width, r.Height, 0, 180);
                g.FillEllipse(tongue, mx - rx * 0.48f, my + ry * 0.62f, rx * 0.96f, ry * 0.46f);
                g.FillRectangle(teeth, mx - rx * 0.30f, my + ry * 0.42f, rx * 0.28f, ry * 0.32f);
                g.FillRectangle(teeth, mx + rx * 0.02f, my + ry * 0.42f, rx * 0.28f, ry * 0.32f);
                g.DrawArc(rim, r.X, r.Y, r.Width, r.Height, 0, 180);
            }
        }
        else if (style == MouthStyle.DeterminedTeeth)
        {
            float rx = mw * 0.44f, ry = mh * 0.50f;
            using (var teeth = new SolidBrush(CreamWarm))
            using (var rim = new Pen(InkSepia, 2.6f))
            {
                var r = new RectangleF(mx - rx, my - ry * 0.1f, rx * 2, ry * 1.25f);
                g.FillRectangle(teeth, r);
                g.DrawRectangle(rim, r.X, r.Y, r.Width, r.Height);
                g.DrawLine(rim, r.Left, r.Top + r.Height * 0.5f, r.Right, r.Top + r.Height * 0.5f);
                g.DrawLine(rim, mx, r.Top, mx, r.Bottom);
            }
        }
    }

    static void DrawSparkle(Graphics g, float cx, float cy, float r, Color fill)
    {
        float ir = r * 0.26f;
        var pts = new[]
        {
            new PointF(cx, cy - r), new PointF(cx + ir, cy - ir),
            new PointF(cx + r, cy), new PointF(cx + ir, cy + ir),
            new PointF(cx, cy + r), new PointF(cx - ir, cy + ir),
            new PointF(cx - r, cy), new PointF(cx - ir, cy - ir)
        };
        using (var br = new SolidBrush(fill)) g.FillPolygon(br, pts);
    }

    static void DrawSoftStar(Graphics g, float cx, float cy, float outerR, float innerR, float rotDeg, Color fill, Color stroke)
    {
        var pts = new PointF[10];
        for (int i = 0; i < 10; i++)
        {
            float a = (float)((rotDeg + i * 36.0) * Math.PI / 180.0);
            float r = (i % 2 == 0) ? outerR : innerR;
            pts[i] = new PointF(cx + (float)Math.Cos(a) * r, cy + (float)Math.Sin(a) * r);
        }
        using (var br = new SolidBrush(fill))
        using (var pen = new Pen(stroke, 2.2f))
        {
            pen.LineJoin = LineJoin.Round;
            g.FillPolygon(br, pts);
            g.DrawPolygon(pen, pts);
        }
    }

    static void DrawPollenMote(Graphics g, float x, float y, float r, float alpha)
    {
        int a = (int)(Math.Max(0, Math.Min(1, alpha)) * 255);
        using (var glow = new SolidBrush(Color.FromArgb(a / 2, 255, 248, 195)))
        using (var core = new SolidBrush(Color.FromArgb(a, 255, 252, 224)))
        {
            g.FillEllipse(glow, x - r * 1.8f, y - r * 1.8f, r * 3.6f, r * 3.6f);
            g.FillEllipse(core, x - r, y - r, r * 2, r * 2);
        }
    }

    static void DrawSoftSweatDrop(Graphics g, float x, float y, float s)
    {
        using (var gp = new GraphicsPath())
        {
            gp.AddBezier(x, y - s, x + s * 0.85f, y + s * 0.2f, x + s * 0.65f, y + s, x, y + s);
            gp.AddBezier(x, y + s, x - s * 0.65f, y + s, x - s * 0.85f, y + s * 0.2f, x, y - s);
            using (var br = new SolidBrush(Color.FromArgb(245, 162, 224, 248)))
            using (var pen = new Pen(Color.FromArgb(240, 74, 128, 158), 2.4f))
            {
                g.FillPath(br, gp);
                g.DrawPath(pen, gp);
            }
            using (var hi = new SolidBrush(Color.White))
                g.FillEllipse(hi, x - s * 0.25f, y + s * 0.1f, s * 0.28f, s * 0.36f);
        }
    }

    // Delicate warm cream & sepia hand-drawn Ghibli mini-arrows (NO garish neon triangles!)
    static void DrawGhibliResizeArrows(Graphics g, float cx, float cy, float angleDeg, float span)
    {
        var st = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(angleDeg);
        using (var fill = new SolidBrush(CreamWarm))
        using (var pen = new Pen(InkSepia, 3.0f))
        {
            pen.LineJoin = LineJoin.Round;
            foreach (float dir in new[] { -1f, 1f })
            {
                float ex = dir * span;
                var pts = new[]
                {
                    new PointF(ex, 0),
                    new PointF(ex - dir * 18, -12),
                    new PointF(ex - dir * 13, 0),
                    new PointF(ex - dir * 18, 12)
                };
                g.FillPolygon(fill, pts);
                g.DrawPolygon(pen, pts);
            }
        }
        g.Restore(st);
    }

    static void DrawScene(Graphics g, Bitmap master, Bitmap bodyClean, Bitmap beretClean,
        float lmLX, float lmLY, float lmRX, float lmRY, float tipX, float tipY, Pose p, GrassSplit split = null)
    {
        int mw = master.Width, mh = master.Height;

        if (p.UseSeparateGrass && split != null)
        {
            PointF gripW = TransformMasterPoint(mw, mh, p, split.GripX, split.GripY);
            PointF baseTipW = TransformMasterPoint(mw, mh, p, split.TipX, split.TipY);
            PointF tipW = new PointF(baseTipW.X + p.GrassTipShiftX, baseTipW.Y + p.GrassTipShiftY);
            if (Math.Abs(p.GrassScaleLen - 1f) > 0.01f)
            {
                tipW = new PointF(
                    gripW.X + (tipW.X - gripW.X) * p.GrassScaleLen,
                    gripW.Y + (tipW.Y - gripW.Y) * p.GrassScaleLen
                );
            }
            DrawBentGhibliGrass(g, split, tipW, gripW, p.Scale, p.GrassBend, p.GrassSWave);
        }

        var st = g.Save();

        float dw = mw * p.Scale;
        float dh = mh * p.Scale;
        float pivLocalX = dw * 0.62f;
        float pivLocalY = dh;

        g.TranslateTransform(p.AnchorX, p.AnchorY);
        g.RotateTransform(p.RotDeg);
        using (var m = new Matrix(p.SquashX, 0f, p.ShearX, p.SquashY, 0f, 0f))
        {
            g.MultiplyTransform(m);
        }

        float ox = -pivLocalX;
        float oy = -pivLocalY;

        bool useSep = (p.ShowSeparatedBeret || Math.Abs(p.BeretLiftY) > 0.5f || Math.Abs(p.BeretTiltDeg) > 0.5f);
        Bitmap drawBody = (p.UseSeparateGrass && split != null)
            ? (useSep ? split.BodyHoldNoBeret : split.CharHoldBase)
            : (useSep ? bodyClean : master);
        Bitmap drawBeret = (p.UseSeparateGrass && split != null) ? split.BeretClean : beretClean;
        g.DrawImage(drawBody, ox, oy, dw, dh);

        float lx = ox + lmLX * p.Scale;
        float ly = oy + lmLY * p.Scale;
        float rx = ox + lmRX * p.Scale;
        float ry = oy + lmRY * p.Scale;
        float er = mw * 0.044f * p.Scale;

        // Extra warm watercolor rosy cheek blush!
        if (p.ExtraBlush > 0.01f)
        {
            int a = (int)(Math.Min(1f, p.ExtraBlush) * 115);
            using (var br = new SolidBrush(Color.FromArgb(a, 244, 134, 128)))
            {
                g.FillEllipse(br, lx - er * 1.45f, ly + er * 1.05f, er * 1.9f, er * 0.95f);
                g.FillEllipse(br, rx - er * 0.35f, ry + er * 1.05f, er * 1.9f, er * 0.95f);
            }
        }

        DrawEye(g, lx, ly, er, p.Eye, p.SpiralPhase, true);
        DrawEye(g, rx, ry, er, p.Eye, p.SpiralPhase, false);

        // Mouth center (approx midway between eyes, slightly lower)
        float mx = (lx + rx) * 0.5f - er * 0.35f;
        float my = (ly + ry) * 0.5f + er * 2.85f;
        DrawMouth(g, mx, my, er * 4.2f, er * 1.55f, p.Mouth);

        // Subtle anime white lens glint sweep across round glasses!
        if (p.GlassesGlint >= 0f && p.GlassesGlint <= 1f)
        {
            float gr = er * 1.65f;
            foreach (var pt in new[] { new PointF(lx, ly), new PointF(rx, ry) })
            {
                var s2 = g.Save();
                using (var gp = new GraphicsPath())
                {
                    gp.AddEllipse(pt.X - gr, pt.Y - gr, gr * 2, gr * 2);
                    g.SetClip(gp);
                    float gx = pt.X - gr + p.GlassesGlint * (gr * 2.3f);
                    using (var shine = new SolidBrush(Color.FromArgb(220, 255, 255, 245)))
                    {
                        g.FillPolygon(shine, new[]
                        {
                            new PointF(gx - 6, pt.Y - gr),
                            new PointF(gx + 9, pt.Y - gr),
                            new PointF(gx - 5, pt.Y + gr),
                            new PointF(gx - 20, pt.Y + gr)
                        });
                    }
                    g.ResetClip();
                }
                g.Restore(s2);
            }
        }

        // Detached bouncing/floating beret layer!
        if (useSep)
        {
            var bs = g.Save();
            float bcx = ox + dw * 0.675f + p.BeretLiftX;
            float bcy = oy + dh * 0.16f + p.BeretLiftY;
            g.TranslateTransform(bcx, bcy);
            g.RotateTransform(p.BeretTiltDeg);
            g.DrawImage(drawBeret, -dw * 0.675f, -dh * 0.16f, dw, dh);
            g.Restore(bs);
        }

        g.Restore(st);
    }

    static Bitmap DownsampleToSize(Bitmap src256, int size)
    {
        var dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(dst))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.DrawImage(src256, 0, 0, size, size);
        }
        // Subtle size-adaptive crispness boost preserving delicate Ghibli sepia ink lines!
        var bd = dst.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        int stride = bd.Stride;
        byte[] src = new byte[stride * size];
        byte[] outb = new byte[stride * size];
        Marshal.Copy(bd.Scan0, src, 0, src.Length);
        Array.Copy(src, outb, src.Length);
        float amount = size <= 48 ? 0.42f : (size <= 64 ? 0.35f : 0.22f);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int i = y * stride + x * 4;
                if (src[i + 3] == 0)
                {
                    // Zero out stray RGB garbage on fully transparent pixels (cleaner scaling & tighter binary!)
                    outb[i] = 0; outb[i + 1] = 0; outb[i + 2] = 0; outb[i + 3] = 0;
                    continue;
                }
                if (y == 0 || y == size - 1 || x == 0 || x == size - 1 || src[i + 3] < 24) continue;
                for (int c = 0; c < 3; c++)
                {
                    float blur = (src[i - stride + c] + src[i + stride + c] + src[i - 4 + c] + src[i + 4 + c] + src[i + c] * 2f) / 6f;
                    outb[i + c] = ClampB(src[i + c] + (src[i + c] - blur) * amount);
                }
            }
        Marshal.Copy(outb, 0, bd.Scan0, outb.Length);
        dst.UnlockBits(bd);
        return dst;
    }

    static MultiFrame Render(Action<Graphics> draw)
    {
        using (var canvas = new Bitmap(256, 256, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(canvas))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            draw(g);
            var mf = new MultiFrame();
            foreach (int sz in AniSizes)
                mf.Sizes[sz] = DownsampleToSize(canvas, sz);
            return mf;
        }
    }

    static byte[] BuildDibBytes(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] bgra = new byte[bd.Stride * h];
        Marshal.Copy(bd.Scan0, bgra, 0, bgra.Length);
        int stride = bd.Stride;
        bmp.UnlockBits(bd);

        int xorSize = w * h * 4;
        int maskRowBytes = ((w + 31) / 32) * 4;
        int andSize = maskRowBytes * h;

        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms))
        {
            bw.Write((uint)40); bw.Write(w); bw.Write(h * 2);
            bw.Write((ushort)1); bw.Write((ushort)32); bw.Write((uint)0);
            bw.Write((uint)(xorSize + andSize));
            bw.Write(0); bw.Write(0); bw.Write((uint)0); bw.Write((uint)0);
            for (int y = h - 1; y >= 0; y--) bw.Write(bgra, y * stride, w * 4);
            byte[] maskRow = new byte[maskRowBytes];
            for (int y = h - 1; y >= 0; y--)
            {
                Array.Clear(maskRow, 0, maskRowBytes);
                int off = y * stride;
                for (int x = 0; x < w; x++)
                    if (bgra[off + x * 4 + 3] == 0) maskRow[x >> 3] |= (byte)(0x80 >> (x & 7));
                bw.Write(maskRow);
            }
            return ms.ToArray();
        }
    }

    static byte[] BuildMultiCurBytes(MultiFrame mf, int hotX64, int hotY64)
    {
        int count = AniSizes.Length;
        var dibs = new byte[count][];
        for (int i = 0; i < count; i++)
            dibs[i] = BuildDibBytes(mf.Sizes[AniSizes[i]]);

        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms))
        {
            bw.Write((ushort)0);
            bw.Write((ushort)2);
            bw.Write((ushort)count);

            uint dataOffset = (uint)(6 + 16 * count);
            for (int i = 0; i < count; i++)
            {
                int s = AniSizes[i];
                int hx = Math.Max(0, Math.Min(s - 1, (int)Math.Round(hotX64 * (s / 64.0))));
                int hy = Math.Max(0, Math.Min(s - 1, (int)Math.Round(hotY64 * (s / 64.0))));
                bw.Write((byte)(s >= 256 ? 0 : s));
                bw.Write((byte)(s >= 256 ? 0 : s));
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((ushort)hx);
                bw.Write((ushort)hy);
                bw.Write((uint)dibs[i].Length);
                bw.Write(dataOffset);
                dataOffset += (uint)dibs[i].Length;
            }
            for (int i = 0; i < count; i++)
                bw.Write(dibs[i]);
            return ms.ToArray();
        }
    }

    static void DeduplicateFrames(List<MultiFrame> frames, out List<MultiFrame> uniqueFrames, out int[] seqIndices)
    {
        uniqueFrames = new List<MultiFrame>();
        seqIndices = new int[frames.Count];
        var hashToIdx = new Dictionary<string, int>();
        using (var sha = System.Security.Cryptography.SHA256.Create())
        {
            for (int fi = 0; fi < frames.Count; fi++)
            {
                var f = frames[fi].BmpMax;
                var bd = f.LockBits(new Rectangle(0, 0, f.Width, f.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                byte[] buf = new byte[bd.Stride * f.Height];
                Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
                f.UnlockBits(bd);
                string key = Convert.ToBase64String(sha.ComputeHash(buf));
                int uIdx;
                if (!hashToIdx.TryGetValue(key, out uIdx))
                {
                    uIdx = uniqueFrames.Count;
                    hashToIdx[key] = uIdx;
                    uniqueFrames.Add(frames[fi]);
                }
                seqIndices[fi] = uIdx;
            }
        }
    }

    static void WriteAni(string path, Spec sp, List<MultiFrame> uniqueFrames, int[] seqIndices)
    {
        int n = uniqueFrames.Count;
        var blobs = new List<byte[]>(n);
        foreach (var f in uniqueFrames) blobs.Add(BuildMultiCurBytes(f, sp.HotX, sp.HotY));

        byte[] fram;
        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms))
        {
            bw.Write(Encoding.ASCII.GetBytes("fram"));
            foreach (var b in blobs)
            {
                bw.Write(Encoding.ASCII.GetBytes("icon"));
                bw.Write((uint)b.Length);
                bw.Write(b);
                if ((b.Length & 1) == 1) bw.Write((byte)0);
            }
            fram = ms.ToArray();
        }
        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms))
        {
            bw.Write(Encoding.ASCII.GetBytes("ACON"));
            bw.Write(Encoding.ASCII.GetBytes("anih"));
            bw.Write((uint)36); bw.Write((uint)36);
            bw.Write((uint)n); bw.Write((uint)sp.Rates.Length);
            bw.Write((uint)0); bw.Write((uint)0); bw.Write((uint)0); bw.Write((uint)0);
            bw.Write((uint)sp.Rates[0]); bw.Write((uint)0x03);
            bw.Write(Encoding.ASCII.GetBytes("rate"));
            bw.Write((uint)(sp.Rates.Length * 4));
            foreach (var r in sp.Rates) bw.Write((uint)r);
            bw.Write(Encoding.ASCII.GetBytes("seq "));
            bw.Write((uint)(seqIndices.Length * 4));
            for (int i = 0; i < seqIndices.Length; i++) bw.Write((uint)seqIndices[i]);
            bw.Write(Encoding.ASCII.GetBytes("LIST"));
            bw.Write((uint)fram.Length);
            bw.Write(fram);
            byte[] acon = ms.ToArray();
            using (var fs = File.Create(path))
            using (var fbw = new BinaryWriter(fs))
            {
                fbw.Write(Encoding.ASCII.GetBytes("RIFF"));
                fbw.Write((uint)acon.Length);
                fbw.Write(acon);
            }
        }
    }

    // Removes the tiny remaining lower green stem stub (y=340..468) on CharHoldBase via horizontal interpolation
    // so we get a spotless grass-free Ghibli character (CharNoGrass) for 05_text.ani & 03_wait.ani!
    static Bitmap BuildCharNoGrass(Bitmap charHoldBase, out Rectangle charBbox)
    {
        int w = charHoldBase.Width, h = charHoldBase.Height;
        var outBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(outBmp)) g.DrawImage(charHoldBase, 0, 0);

        var bd = outBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        int stride = bd.Stride;
        byte[] buf = new byte[stride * h];
        Marshal.Copy(bd.Scan0, buf, 0, buf.Length);

        // Heal thin lower stem strip (y=330..468, centered around x=246 at y=358 -> x=284 at y=458)
        for (int y = 330; y <= 468; y++)
        {
            double cx = 246.0 + (y - 358.0) * (284.0 - 246.0) / (458.0 - 358.0);
            int x0 = Math.Max(0, (int)(cx - 12));
            int x1 = Math.Min(w - 1, (int)(cx + 12));
            bool[] hit = new bool[x1 - x0 + 1];
            int minH = int.MaxValue, maxH = -1;
            for (int x = x0; x <= x1; x++)
            {
                int i = y * stride + x * 4;
                if (buf[i + 3] < 120) continue;
                int b = buf[i], g = buf[i + 1], r = buf[i + 2];
                double lum = 0.299 * r + 0.587 * g + 0.114 * b;
                bool isGreen = (g > r - 12 && g > b + 16);
                bool nearAxis = Math.Abs(x - cx) <= 6.5;
                if (isGreen || (nearAxis && lum < 115 && y > 350))
                {
                    hit[x - x0] = true;
                    if (x < minH) minH = x;
                    if (x > maxH) maxH = x;
                }
            }
            if (maxH >= minH)
            {
                int lx = Math.Max(0, minH - 3);
                int rx = Math.Min(w - 1, maxH + 3);
                if (buf[y * stride + lx * 4 + 3] > 200 && buf[y * stride + rx * 4 + 3] > 200)
                {
                    int il = y * stride + lx * 4, ir = y * stride + rx * 4;
                    for (int x = lx + 1; x < rx; x++)
                    {
                        double t = (double)(x - lx) / (rx - lx);
                        int ii = y * stride + x * 4;
                        buf[ii]     = ClampB(buf[il]     * (1 - t) + buf[ir]     * t);
                        buf[ii + 1] = ClampB(buf[il + 1] * (1 - t) + buf[ir + 1] * t);
                        buf[ii + 2] = ClampB(buf[il + 2] * (1 - t) + buf[ir + 2] * t);
                        buf[ii + 3] = 255;
                    }
                }
            }
        }

        // Compute tight bounding box of the grass-free character (x >= 152 skips any microscopic speck left by upper stem edge)
        int minX = w, minY = h, maxX = 0, maxY = 0;
        for (int y = 0; y < h; y++)
            for (int x = 152; x < w; x++)
                if (buf[y * stride + x * 4 + 3] > 28)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
        charBbox = new Rectangle(minX, minY, Math.Max(1, maxX - minX + 1), Math.Max(1, maxY - minY + 1));

        Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
        outBmp.UnlockBits(bd);
        return outBmp;
    }

    // Splits frontTight into a circling head layer (beret + ears + glasses + snout + goatee)
    // and a stationary torso layer (with a soft warm neck-fill dome so circling the head never reveals a gap!).
    static void SplitHeadTorso(Bitmap frontTight, out Bitmap headBmp, out Bitmap torsoBmp)
    {
        int w = frontTight.Width, h = frontTight.Height;
        headBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        torsoBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);

        var sbd = frontTight.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int stride = sbd.Stride;
        byte[] src = new byte[stride * h];
        Marshal.Copy(sbd.Scan0, src, 0, src.Length);
        frontTight.UnlockBits(sbd);

        byte[] hBuf = new byte[src.Length];
        byte[] tBuf = new byte[src.Length];
        Array.Copy(src, tBuf, src.Length);

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                double xf = (double)x / w;
                double dx = (xf - 0.50) / 0.36;
                // Curved chin/neck boundary: lower around goatee center (0.52), higher at outer cheeks (0.455)
                double cutY = h * (0.455 + 0.065 * Math.Max(0.0, 1.0 - dx * dx));
                double feather = 6.0;
                double hw = 0.0;
                if (y <= cutY - feather) hw = 1.0;
                else if (y < cutY + feather) hw = (cutY + feather - y) / (2.0 * feather);

                int i = y * stride + x * 4;
                if (hw > 0.0 && src[i + 3] > 0)
                {
                    hBuf[i] = src[i]; hBuf[i + 1] = src[i + 1]; hBuf[i + 2] = src[i + 2];
                    hBuf[i + 3] = ClampB(src[i + 3] * hw);
                }
                // Trim torso slightly below top of head edge so circling head stays cleanly in front
                if (y < cutY - 12.0)
                {
                    tBuf[i + 3] = 0;
                }
            }
        }

        var hbd = headBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(hBuf, 0, hbd.Scan0, hBuf.Length);
        headBmp.UnlockBits(hbd);

        using (var rawTorso = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            var tbd = rawTorso.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(tBuf, 0, tbd.Scan0, tBuf.Length);
            rawTorso.UnlockBits(tbd);

            using (var g = Graphics.FromImage(torsoBmp))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                // Soft warm-taupe plush neck collar fill behind chin so head circles smoothly with zero gap!
                using (var neckBr = new SolidBrush(Color.FromArgb(255, 166, 150, 132)))
                using (var creamBr = new SolidBrush(Color.FromArgb(255, 224, 212, 192)))
                {
                    g.FillEllipse(neckBr, w * 0.14f, h * 0.38f, w * 0.72f, h * 0.25f);
                    g.FillEllipse(creamBr, w * 0.28f, h * 0.44f, w * 0.44f, h * 0.18f);
                }
                g.DrawImage(rawTorso, 0, 0);
            }
        }
    }

    static void DrawMeadowTuft(Graphics g, float x, float y, float wobble, bool poppedEmpty)
    {
        var st = g.Save();
        g.TranslateTransform(x + wobble, y);
        // Cute hand-drawn Ghibli earth mound
        using (var soil = new SolidBrush(Color.FromArgb(255, 118, 92, 68)))
        using (var soilHi = new SolidBrush(Color.FromArgb(200, 148, 118, 86)))
        using (var ink = new Pen(InkSepia, 3.0f))
        {
            var mound = new RectangleF(-26f, -10f, 52f, 22f);
            g.FillEllipse(soil, mound);
            g.FillEllipse(soilHi, -16f, -8f, 24f, 10f);
            g.DrawArc(ink, mound, 185, 170);
        }
        if (poppedEmpty)
        {
            // Small dark hole in mound right after foxtail pops completely out!
            using (var hole = new SolidBrush(Color.FromArgb(255, 58, 42, 30)))
                g.FillEllipse(hole, -9f, -7f, 18f, 9f);
        }
        // Little fresh meadow grass blades hugging the mound
        using (var blade = new Pen(Color.FromArgb(255, 134, 172, 78), 4.2f))
        using (var bladeInk = new Pen(InkSepia, 1.8f))
        {
            blade.StartCap = LineCap.Round; blade.EndCap = LineCap.Round;
            bladeInk.StartCap = LineCap.Round; bladeInk.EndCap = LineCap.Round;
            g.DrawCurve(blade, new[] { new PointF(-18, -2), new PointF(-24, -14), new PointF(-28, -20) });
            g.DrawCurve(blade, new[] { new PointF(16, -2),  new PointF(22, -13),  new PointF(26, -18) });
            g.DrawCurve(bladeInk, new[] { new PointF(-18, -2), new PointF(-24, -14), new PointF(-28, -20) });
            g.DrawCurve(bladeInk, new[] { new PointF(16, -2),  new PointF(22, -13),  new PointF(26, -18) });
        }
        g.Restore(st);
    }

    static void DrawOrbitingBreezeSegment(Graphics g, float cx, float cy, float rx, float ry, float tiltDeg, float startDeg, float sweepDeg, bool frontHalf)
    {
        // Splits any rotating orbital swoosh cleanly into back (behind body) vs front (in front of body)!
        int steps = 28;
        double tiltRad = tiltDeg * Math.PI / 180.0;
        float ct = (float)Math.Cos(tiltRad), st = (float)Math.Sin(tiltRad);
        var pts = new List<PointF>(steps + 1);
        var leadPt = PointF.Empty;
        bool hasLead = false;

        Action flush = () =>
        {
            if (pts.Count >= 2)
            {
                Color c = frontHalf ? Color.FromArgb(215, 206, 232, 152) : Color.FromArgb(135, 174, 208, 118);
                using (var pen = new Pen(c, frontHalf ? 7.0f : 6.0f))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    g.DrawLines(pen, pts.ToArray());
                }
            }
            pts.Clear();
        };

        for (int k = 0; k <= steps; k++)
        {
            float deg = startDeg + sweepDeg * k / steps;
            double rad = deg * Math.PI / 180.0;
            float sinA = (float)Math.Sin(rad);
            bool inFront = (sinA >= 0f);
            float lx = (float)Math.Cos(rad) * rx;
            float ly = sinA * ry;
            var pt = new PointF(cx + lx * ct - ly * st, cy + lx * st + ly * ct);
            if (k == steps && inFront == frontHalf) { leadPt = pt; hasLead = true; }
            if (inFront == frontHalf) pts.Add(pt);
            else flush();
        }
        flush();

        if (hasLead)
        {
            using (var dot = new SolidBrush(frontHalf ? CreamWarm : Color.FromArgb(200, 238, 248, 200)))
            using (var rim = new Pen(InkSepia, 1.8f))
            {
                g.FillEllipse(dot, leadPt.X - 4.5f, leadPt.Y - 4.5f, 9f, 9f);
                g.DrawEllipse(rim, leadPt.X - 4.5f, leadPt.Y - 4.5f, 9f, 9f);
            }
        }
    }

    public static void BuildAll(string rootDir)
    {
        string cutDir = Path.Combine(rootDir, "cutouts");
        string curDir = Path.Combine(rootDir, "cursors");
        string prevDir = Path.Combine(rootDir, "previews");
        Directory.CreateDirectory(curDir);
        Directory.CreateDirectory(prevDir);

        using (var master = new Bitmap(Path.Combine(cutDir, "master_ghibli_holding.png")))
        using (var pointBmp = new Bitmap(Path.Combine(cutDir, "ghibli_precision_point.png")))
        using (var waitBackBmp = new Bitmap(Path.Combine(cutDir, "ghibli_wait_back.png")))
        using (var tugHeadBmp = new Bitmap(Path.Combine(cutDir, "ghibli_tug_head.png")))
        using (var linkHandBmp = new Bitmap(Path.Combine(cutDir, "ghibli_link_win_hand.png")))
        using (var centerTwoHandBmp = new Bitmap(Path.Combine(cutDir, "ghibli_center_twohand.png")))
        using (var pawOverlay = MakePawOverlay(centerTwoHandBmp, 172f, 398f, 46f, 58f))
        {
            Bitmap beret;
            using (var body = CleanGhibliBodyNoBeret(master, out beret))
            {
                GrassSplit split = SeparateUpperGrass(master, cutDir);
                Rectangle charBbox;
                Bitmap charNoGrass = BuildCharNoGrass(split.CharHoldBase, out charBbox);
                Bitmap beretNoGrass;
                Bitmap charNoGrassNoBeret = CleanGhibliBodyNoBeret(charNoGrass, out beretNoGrass);
                // Save clean grass-free character for debugging inspection too!
                charNoGrass.Save(Path.Combine(cutDir, "ghibli_char_no_grass.png"), ImageFormat.Png);

                // Also crop tight grass-free char & back view for dead-centered 360 turntable spin!
                Bitmap frontTight = new Bitmap(charBbox.Width, charBbox.Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(frontTight))
                    g.DrawImage(charNoGrass, new Rectangle(0, 0, charBbox.Width, charBbox.Height), charBbox, GraphicsUnit.Pixel);
                Bitmap frontHead, frontTorso;
                SplitHeadTorso(frontTight, out frontHead, out frontTorso);

                // Exact landmarks from ghibli_landmarks.json (482x560)
                float lmLX = 269.5f, lmLY = 157.4f, lmRX = 345.6f, lmRY = 170.2f;
                float tipX = 10f, tipY = 19f;
                // Eye coords relative to frontTight
                float ftLX = lmLX - charBbox.X, ftLY = lmLY - charBbox.Y;
                float ftRX = lmRX - charBbox.X, ftRY = lmRY - charBbox.Y;

                var specs = new List<Spec>();

                // Helper to position master so grass tip lands cleanly near (16, 16) => (4, 4) hotspot!
                Func<float, float, Pose> basePointer = (scale, rotDeg) => new Pose
                {
                    Scale = scale,
                    RotDeg = rotDeg,
                    AnchorX = 16f + (482f * 0.62f - tipX) * scale,
                    AnchorY = 20f + (560f - tipY) * scale
                };

                // 1. 01_normal.ani (Arrow — 森林小步探险)
                {
                    var sp = new Spec { FileName = "01_normal.ani", Slot = "Arrow", Name = "默认指针 (森林小步探险)", Gimmick = "双手稳握狗尾巴草 + 轻快小踮脚 + 温柔眨眼 + 金色花粉", HotX = 4, HotY = 4, Rates = new[] { 8, 6, 8, 6, 8, 6, 12, 6 } };
                    for (int i = 0; i < 8; i++)
                    {
                        float ph = (float)(i * Math.PI * 2.0 / 8.0);
                        float bob = (float)Math.Sin(ph);
                        var p = basePointer(0.415f, bob * 2.4f);
                        p.AnchorX = 158f + bob * 1.5f;
                        p.AnchorY = 248f + Math.Abs(bob) * 2.5f;
                        p.SquashX = 1f - bob * 0.025f;
                        p.SquashY = 1f + bob * 0.025f;
                        p.BeretLiftY = -Math.Max(0f, (float)Math.Sin(ph - 0.5)) * 4.5f;
                        p.Eye = (i == 6) ? EyeStyle.Blink : EyeStyle.Original;
                        sp.Frames.Add(Render(g =>
                        {
                            DrawScene(g, master, body, beret, lmLX, lmLY, lmRX, lmRY, tipX, tipY, p);
                            // Gentle sunlit Ghibli floating pollen motes!
                            DrawPollenMote(g, 38f + (i * 5f) % 28f, 18f + (float)Math.Sin(ph) * 6f, 3.5f, 0.72f);
                            DrawPollenMote(g, 88f - (i * 4f) % 20f, 64f + (float)Math.Cos(ph) * 8f, 2.8f, 0.55f);
                        }));
                    }
                    specs.Add(sp);
                }

                // 2. 02_link.ani (Hand — 经典毛绒指手: 纯静态单帧, 无动画/无涟漪, 模仿 Windows 默认指向手型并保留人物元素)
                {
                    // Measure the index-fingertip of the cutout (avg X of the top opaque rows)
                    var lbd = linkHandBmp.LockBits(new Rectangle(0, 0, linkHandBmp.Width, linkHandBmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    byte[] lbuf = new byte[lbd.Stride * linkHandBmp.Height];
                    Marshal.Copy(lbd.Scan0, lbuf, 0, lbuf.Length);
                    linkHandBmp.UnlockBits(lbd);
                    int topY = -1;
                    for (int y = 0; y < linkHandBmp.Height && topY < 0; y++)
                        for (int x = 0; x < linkHandBmp.Width; x++)
                            if (lbuf[y * lbd.Stride + x * 4 + 3] > 180) { topY = y; break; }
                    double sumX = 0; int cntX = 0;
                    for (int y = topY; y < Math.Min(linkHandBmp.Height, topY + 6); y++)
                        for (int x = 0; x < linkHandBmp.Width; x++)
                            if (lbuf[y * lbd.Stride + x * 4 + 3] > 180) { sumX += x; cntX++; }
                    float tipPx = (float)(sumX / Math.Max(1, cntX));

                    float hsc = 232f / linkHandBmp.Height;
                    float hdw = linkHandBmp.Width * hsc, hdh = linkHandBmp.Height * hsc;
                    float hox = (256f - hdw) * 0.5f, hoy = 12f;
                    int hotX = (int)Math.Round((hox + tipPx * hsc) / 4.0);
                    int hotY = (int)Math.Round((hoy + topY * hsc) / 4.0);

                    var sp = new Spec { FileName = "02_link.ani", Slot = "Hand", Name = "悬停可点击 (经典毛绒指手)", Gimmick = "模仿 Windows 默认指向手型（纯静态无动态/无涟漪），融合毛绒小手、贝雷帽、圆框眼镜与奶油斑点袖口", HotX = hotX, HotY = hotY, Rates = new[] { 60 } };
                    sp.Frames.Add(Render(g =>
                    {
                        g.DrawImage(linkHandBmp, hox, hoy, hdw, hdh);
                    }));
                    specs.Add(sp);
                }

                // 3. 03_wait.ani (Wait — 晃头蚊香眼 + 环绕圈流动旋转 + 身体重心跟着头动!)
                {
                    var sp = new Spec { FileName = "03_wait.ani", Slot = "Wait", Name = "加载等待 (晃头蚊香眼)", Gimmick = "身体重心随头晃动 + 正面小脑袋画圈蚊香眼 + 流动环绕微风圈与星星", HotX = 32, HotY = 32, Rates = new[] { 10, 10, 10, 10, 10, 10, 10, 10 } };
                    for (int i = 0; i < 8; i++)
                    {
                        double rad = i * Math.PI * 2.0 / 8.0;
                        float cx = 128f, footY = 244f;
                        float scale = 0.382f;
                        float dw = frontTight.Width * scale, dh = frontTight.Height * scale;

                        // Synchronized organic torso weight-shift following the circling head!
                        float torsoLean = (float)Math.Cos(rad) * 4.5f;
                        float torsoShearX = (float)Math.Cos(rad) * 0.045f;
                        float torsoSqX = 1f + (float)Math.Sin(rad) * 0.032f;
                        float torsoSqY = 1f - (float)Math.Sin(rad) * 0.032f;

                        // Rotating orbiting ring angles!
                        float ringStartA = i * 45f;
                        float ringStartB = i * 45f + 180f;
                        float ringTilt = (float)Math.Sin(rad) * 5.0f;

                        sp.Frames.Add(Render(g =>
                        {
                            // Back portions of BOTH moving orbital breeze arcs
                            DrawOrbitingBreezeSegment(g, cx, 174f, 94f, 30f, ringTilt, ringStartA, 104f, false);
                            DrawOrbitingBreezeSegment(g, cx, 174f, 94f, 30f, ringTilt, ringStartB, 86f, false);
                            for (int sIdx = 0; sIdx < 2; sIdx++)
                            {
                                double sa = rad + sIdx * Math.PI;
                                if (Math.Sin(sa) < 0)
                                    DrawSoftStar(g, cx + (float)Math.Cos(sa) * 76f, 44f + (float)Math.Sin(sa) * 14f, 13.5f, 5.8f, i * 24f + sIdx * 40f, GoldSoft, InkSepia);
                            }

                            // 1) Torso shifting weight organically around planted chunky feet!
                            var ts = g.Save();
                            g.TranslateTransform(cx, footY);
                            g.RotateTransform(torsoLean);
                            using (var m = new Matrix(torsoSqX, 0f, torsoShearX, torsoSqY, 0f, 0f))
                                g.MultiplyTransform(m);
                            g.DrawImage(frontTorso, -dw * 0.5f, -dh, dw, dh);
                            g.Restore(ts);

                            // Compute shifted neck pivot directly from exact torso matrix so head rides seamlessly!
                            float nlx = 0f, nly = -dh * 0.51f;
                            float nsx = torsoSqX * nlx + torsoShearX * nly;
                            float nsy = torsoSqY * nly;
                            double tr = torsoLean * Math.PI / 180.0;
                            float neckX = cx + (float)(Math.Cos(tr) * nsx - Math.Sin(tr) * nsy);
                            float neckY = footY + (float)(Math.Sin(tr) * nsx + Math.Cos(tr) * nsy);

                            // 2) Circling front-facing head + bold spiral dizzy eyes!
                            float headOX = (float)Math.Cos(rad) * 8.5f;
                            float headOY = (float)Math.Sin(rad) * 5.2f;
                            float headTilt = (float)Math.Cos(rad) * 7.5f;

                            var hs = g.Save();
                            g.TranslateTransform(neckX + headOX, neckY + headOY);
                            g.RotateTransform(headTilt);
                            float hox = -dw * 0.5f, hoy = -dh * 0.49f;
                            g.DrawImage(frontHead, hox, hoy, dw, dh);

                            float lx = hox + ftLX * scale, ly = hoy + ftLY * scale;
                            float rx = hox + ftRX * scale, ry = hoy + ftRY * scale;
                            float er = 482f * 0.044f * scale;
                            using (var br = new SolidBrush(Color.FromArgb(105, 244, 134, 128)))
                            {
                                g.FillEllipse(br, lx - er * 1.4f, ly + er * 1.0f, er * 1.85f, er * 0.95f);
                                g.FillEllipse(br, rx - er * 0.3f, ry + er * 1.0f, er * 1.85f, er * 0.95f);
                            }
                            DrawEye(g, lx, ly, er, EyeStyle.Spiral, (float)rad * 1.25f, true);
                            DrawEye(g, rx, ry, er, EyeStyle.Spiral, (float)rad * 1.25f, false);
                            float mx = (lx + rx) * 0.5f - er * 0.35f;
                            float my = (ly + ry) * 0.5f + er * 2.85f;
                            DrawMouth(g, mx, my, er * 4.2f, er * 1.55f, MouthStyle.HappyOpen);
                            g.Restore(hs);

                            // Front portions of BOTH moving orbital breeze arcs
                            DrawOrbitingBreezeSegment(g, cx, 174f, 94f, 30f, ringTilt, ringStartA, 104f, true);
                            DrawOrbitingBreezeSegment(g, cx, 174f, 94f, 30f, ringTilt, ringStartB, 86f, true);
                            for (int sIdx = 0; sIdx < 2; sIdx++)
                            {
                                double sa = rad + sIdx * Math.PI;
                                if (Math.Sin(sa) >= 0)
                                    DrawSoftStar(g, cx + (float)Math.Cos(sa) * 76f, 44f + (float)Math.Sin(sa) * 14f, 14.5f, 6.2f, i * 24f + sIdx * 40f, GoldSoft, InkSepia);
                            }
                            DrawSoftStar(g, cx + (float)Math.Cos(rad + 1.0) * 34f, 16f + (float)Math.Sin(rad + 1.0) * 4f, 10.5f, 4.6f, -i * 22f, CreamWarm, InkSepia);
                        }));
                    }
                    specs.Add(sp);
                }

                // 4. 04_working.ani (AppStarting — 边带路边吹小微风，放慢速度更治愈!)
                {
                    var sp = new Spec { FileName = "04_working.ani", Slot = "AppStarting", Name = "后台忙 (微风转圈)", Gimmick = "正常可点草尖 + 右上角舒缓嫩绿微风圈", HotX = 4, HotY = 4, Rates = new[] { 9, 9, 9, 9, 9, 9, 9, 9 } };
                    for (int i = 0; i < 8; i++)
                    {
                        float ph = (float)(i * Math.PI * 2.0 / 8.0);
                        var p = new Pose
                        {
                            AnchorX = 154f, AnchorY = 248f + Math.Abs((float)Math.Sin(ph)) * 2f,
                            Scale = 0.40f, RotDeg = (float)Math.Sin(ph) * 2.5f,
                            BeretLiftY = -Math.Abs((float)Math.Sin(ph)) * 3.5f,
                            UseSeparateGrass = true, GrassBend = (float)Math.Sin(ph) * 8f
                        };
                        sp.Frames.Add(Render(g =>
                        {
                            DrawScene(g, master, body, beret, lmLX, lmLY, lmRX, lmRY, tipX, tipY, p, split);
                            float bx = 218f, by = 40f, br = 24f;
                            using (var bg = new SolidBrush(Color.FromArgb(235, 250, 246, 232)))
                            using (var rim = new Pen(InkSepia, 3.2f))
                            using (var arc = new Pen(Color.FromArgb(255, 134, 174, 78), 6f))
                            {
                                arc.StartCap = LineCap.Round; arc.EndCap = LineCap.Round;
                                g.FillEllipse(bg, bx - br, by - br, br * 2, br * 2);
                                g.DrawEllipse(rim, bx - br, by - br, br * 2, br * 2);
                                g.DrawArc(arc, bx - br + 7, by - br + 7, (br - 7) * 2, (br - 7) * 2, i * 45f, 155f);
                            }
                            DrawSoftStar(g, bx, by, 7.5f, 3.5f, i * 25f, GoldSoft, InkSepia);
                        }));
                    }
                    specs.Add(sp);
                }

                // 5. 05_text.ani (IBeam — 竖直狗尾巴草在左侧当指示线！小家伙温柔靠在草的右侧!)
                {
                    var sp = new Spec { FileName = "05_text.ani", Slot = "IBeam", Name = "文本输入 (靠草右侧审阅)", Gimmick = "竖直狗尾巴草当指示线 + 小家伙靠在右侧温柔眨眼闪光", HotX = 16, HotY = 32, Rates = new[] { 12, 8, 8, 12, 8, 8, 10, 8 } };
                    float[] glint = { -1f, -1f, 0.25f, 0.62f, 0.90f, -1f, -1f, -1f };
                    float[] nod = { 0f, 0f, -2f, -1f, 0f, 3.5f, 1f, 0f };
                    float[] swayArr = { 0f, 0f, 1.4f, 1.0f, 0f, -1.0f, -1.4f, 0f };
                    for (int i = 0; i < 8; i++)
                    {
                        float sway = swayArr[i];
                        sp.Frames.Add(Render(g =>
                        {
                            // Pure grass-free Ghibli character leaning gently LEFT against the vertical foxtail grass!
                            float scale = 0.355f;
                            float dw = frontTight.Width * scale, dh = frontTight.Height * scale;
                            var st = g.Save();
                            g.TranslateTransform(166f, 246f + nod[i]);
                            g.RotateTransform(-4.5f + sway * 0.4f);
                            float ox = -dw * 0.5f, oy = -dh;
                            g.DrawImage(frontTight, ox, oy, dw, dh);
                            float lx = ox + ftLX * scale, ly = oy + ftLY * scale;
                            float rx = ox + ftRX * scale, ry = oy + ftRY * scale;
                            float er = 482f * 0.044f * scale;
                            if (i == 6)
                            {
                                DrawEye(g, lx, ly, er, EyeStyle.Blink, 0f, true);
                                DrawEye(g, rx, ry, er, EyeStyle.Blink, 0f, false);
                            }
                            if (glint[i] >= 0f && glint[i] <= 1f)
                            {
                                float gr = er * 1.65f;
                                foreach (var pt in new[] { new PointF(lx, ly), new PointF(rx, ry) })
                                {
                                    var s2 = g.Save();
                                    using (var gp = new GraphicsPath())
                                    {
                                        gp.AddEllipse(pt.X - gr, pt.Y - gr, gr * 2, gr * 2);
                                        g.SetClip(gp);
                                        float gx = pt.X - gr + glint[i] * (gr * 2.3f);
                                        using (var shine = new SolidBrush(Color.FromArgb(225, 255, 255, 245)))
                                            g.FillPolygon(shine, new[] { new PointF(gx - 5, pt.Y - gr), new PointF(gx + 8, pt.Y - gr), new PointF(gx - 4, pt.Y + gr), new PointF(gx - 18, pt.Y + gr) });
                                        g.ResetClip();
                                    }
                                    g.Restore(s2);
                                }
                            }
                            g.Restore(st);

                            // Straight vertical FOXTAIL GRASS itself on the LEFT (x=64 => HotX=16@64)!
                            float grassH = 228f;
                            float gScale = grassH / split.CanonGrass.Height;
                            float gW = split.CanonGrass.Width * gScale;
                            g.DrawImage(split.CanonGrass, 64f - gW * 0.5f + sway * 0.5f, 14f, gW, grassH);
                            if (glint[i] > 0.1f && glint[i] < 0.85f) DrawSparkle(g, 198f, 114f, 13f, CreamWarm);
                        }));
                    }
                    specs.Add(sp);
                }

                // 6. 06_no.ani (No — 哎呀懵懵鼓嘴，温柔可爱不暴力!)
                {
                    var sp = new Spec { FileName = "06_no.ani", Slot = "No", Name = "禁止 / 不可用 (哎呀浮帽)", Gimmick = "小孩子软萌一惊 + 可爱小 O 嘴 + 贝雷帽轻飘半空", HotX = 4, HotY = 4, Rates = new[] { 6, 4, 5, 5, 5, 10, 6, 8 } };
                    float[] beretLift = { 0f, -14f, -30f, -38f, -34f, -28f, -12f, 0f };
                    float[] beretTilt = { 0f, 10f, 18f, 14f, 20f, 12f, 5f, 0f };
                    float[] hopX = { 0f, 6f, 10f, 9f, 10f, 7f, 3f, 0f };
                    float[] sqX = { 1f, 1.07f, 0.96f, 0.97f, 0.98f, 1.01f, 1.04f, 1f };
                    float[] sqY = { 1f, 0.93f, 1.04f, 1.03f, 1.02f, 0.99f, 0.96f, 1f };
                    for (int i = 0; i < 8; i++)
                    {
                        bool surp = (i >= 1 && i <= 6);
                        var p = new Pose
                        {
                            AnchorX = 158f + hopX[i], AnchorY = 248f, Scale = 0.40f,
                            RotDeg = surp ? 6f : 0f,
                            SquashX = sqX[i], SquashY = sqY[i],
                            BeretLiftY = beretLift[i], BeretLiftX = surp ? 4f : 0f, BeretTiltDeg = beretTilt[i],
                            ShowSeparatedBeret = surp,
                            Eye = surp ? EyeStyle.WideStartled : EyeStyle.Original,
                            Mouth = surp ? MouthStyle.TinyO : MouthStyle.Original,
                            ExtraBlush = surp ? 0.55f : 0f
                        };
                        sp.Frames.Add(Render(g =>
                        {
                            DrawScene(g, master, body, beret, lmLX, lmLY, lmRX, lmRY, tipX, tipY, p);
                            if (i == 1 || i == 2)
                            {
                                // Soft playful exclamation bubble puff (NOT violent red slash!)
                                using (var br = new SolidBrush(CreamWarm))
                                using (var pen = new Pen(InkSepia, 3.0f))
                                {
                                    g.FillEllipse(br, 66, 20, 26, 26);
                                    g.DrawEllipse(pen, 66, 20, 26, 26);
                                }
                                using (var f = new Font("Microsoft YaHei UI", 16f, FontStyle.Bold))
                                using (var tb = new SolidBrush(Color.FromArgb(255, 224, 118, 92)))
                                    g.DrawString("!", f, tb, 71, 18);
                            }
                        }));
                    }
                    specs.Add(sp);
                }

                // 7. 07_move.ani (SizeAll — 人物拽着狗尾巴草毛茸茸的头用力拔出地面!)
                {
                    var sp = new Spec { FileName = "07_move.ani", Slot = "SizeAll", Name = "拖拽移动 (拔草头较量)", Gimmick = "双手死死拽住毛茸茸草头用力拔 → 泥土松动冒汗 → 波呦整根拔出土!", HotX = 32, HotY = 32, Rates = new[] { 11, 9, 8, 9, 8, 10, 11, 12 } };
                    float rootX = 6f, rootY = 526f;
                    float tuftX = 38f, tuftY = 232f;
                    float[] sxOff = { 0f,  4f,  9f, 12f, 10f, 19f, 14f, 4f };
                    float[] syOff = { 0f, -2f, -5f, -9f, -7f, -24f, -15f, -3f };
                    float[] rot   = { -5f, 1f,  4f,  6f,  5f,   9f,   3f, -2f };
                    float[] sqX   = { 0.99f, 1.02f, 1.04f, 1.06f, 1.05f, 0.95f, 1.03f, 1.0f };
                    float[] sqY   = { 1.01f, 0.98f, 0.96f, 0.95f, 0.96f, 1.05f, 0.97f, 1.0f };
                    float[] tWob  = { 0f, -2.5f, 2.5f, -3.5f, 3.0f, 0f, 0f, 0f };
                    for (int i = 0; i < 8; i++)
                    {
                        float jit = (i == 3 ? -2.2f : (i == 4 ? 2.2f : 0f));
                        bool popped = (i >= 5);
                        sp.Frames.Add(Render(g =>
                        {
                            // Back half of cozy Ghibli meadow earth-and-grass tuft
                            DrawMeadowTuft(g, tuftX, tuftY, tWob[i], popped);

                            // Draw the genuine hand-drawn Ghibli head-tugging figurine!
                            float scale = 0.365f;
                            var st = g.Save();
                            g.TranslateTransform(tuftX + sxOff[i] + jit, tuftY + syOff[i]);
                            g.RotateTransform(rot[i]);
                            g.ScaleTransform(sqX[i], sqY[i]);
                            g.DrawImage(tugHeadBmp, -rootX * scale, -rootY * scale, tugHeadBmp.Width * scale, tugHeadBmp.Height * scale);
                            g.Restore(st);

                            // Redraw front lip of tuft while stem is still rooted (F0-F4) so stem truly emerges from the earth!
                            if (!popped)
                            {
                                using (var soil = new SolidBrush(Color.FromArgb(255, 118, 92, 68)))
                                using (var ink = new Pen(InkSepia, 2.8f))
                                {
                                    var frontLip = new RectangleF(tuftX + tWob[i] - 24f, tuftY - 4f, 48f, 14f);
                                    g.FillEllipse(soil, frontLip);
                                    g.DrawArc(ink, frontLip, 10, 160);
                                }
                            }

                            // Soft struggle arcs & vibrating soil specks while pulling hard (F2-F4)
                            if (i >= 2 && i <= 4)
                            {
                                using (var sHalo = new Pen(Color.FromArgb(190, CreamWarm), 5.5f))
                                using (var sPen = new Pen(Color.FromArgb(230, InkSepia), 2.8f))
                                {
                                    sHalo.StartCap = LineCap.Round; sHalo.EndCap = LineCap.Round;
                                    sPen.StartCap = LineCap.Round; sPen.EndCap = LineCap.Round;
                                    g.DrawLine(sHalo, 16, 200, 8, 190); g.DrawLine(sPen, 16, 200, 8, 190);
                                    g.DrawLine(sHalo, 60, 204, 70, 194); g.DrawLine(sPen, 60, 204, 70, 194);
                                }
                                using (var crumb = new SolidBrush(Color.FromArgb(255, 126, 98, 70)))
                                {
                                    g.FillEllipse(crumb, tuftX - 28f, tuftY - 14f - (i % 2) * 5f, 7f, 6f);
                                    g.FillEllipse(crumb, tuftX + 20f, tuftY - 12f - (i % 3) * 4f, 6f, 5f);
                                }
                            }
                            if (i == 3 || i == 4) DrawSoftSweatDrop(g, 218f + jit, 58f + (i % 2) * 6f, 13f);

                            // POP!! Soil clods & golden sparkles burst out when the whole grass pulls FREE on F5!
                            if (i == 5)
                            {
                                using (var crumb = new SolidBrush(Color.FromArgb(255, 126, 98, 70)))
                                {
                                    g.FillEllipse(crumb, tuftX - 24f, tuftY - 28f, 8f, 7f);
                                    g.FillEllipse(crumb, tuftX + 18f, tuftY - 34f, 7f, 6f);
                                    g.FillEllipse(crumb, tuftX - 6f,  tuftY - 40f, 6f, 5f);
                                }
                                DrawSparkle(g, 48f, 198f, 13f, GoldSoft);
                                DrawSparkle(g, 24f, 182f, 10f, CreamWarm);
                            }
                            if (i == 6) DrawSparkle(g, 42f, 194f, 11f, GoldSoft);
                        }));
                    }

                    specs.Add(sp);
                }

                // 8. 08_help.ani (Help — 歪头冒问号“嗯？”)
                {
                    var sp = new Spec { FileName = "08_help.ani", Slot = "Help", Name = "帮助 (歪头问号)", Gimmick = "好奇歪头眨眼 + 柔和手绘奶油小问号飘呀飘", HotX = 4, HotY = 4, Rates = new[] { 9, 6, 6, 10, 7, 6, 8, 6 } };
                    for (int i = 0; i < 8; i++)
                    {
                        float ph = (float)(i * Math.PI * 2.0 / 8.0);
                        float sw = (float)Math.Sin(ph);
                        var p = new Pose
                        {
                            AnchorX = 156f, AnchorY = 248f, Scale = 0.415f,
                            RotDeg = -3f + sw * 6f,
                            BeretLiftY = -Math.Max(0f, sw) * 4f, BeretTiltDeg = sw * 6f,
                            Eye = (i == 5) ? EyeStyle.Blink : EyeStyle.Original,
                            ExtraBlush = 0.35f
                        };
                        sp.Frames.Add(Render(g =>
                        {
                            DrawScene(g, master, body, beret, lmLX, lmLY, lmRX, lmRY, tipX, tipY, p);
                            // Soft hand-drawn Ghibli "?" floating above his left shoulder!
                            float qx = 92f, qy = 22f + sw * 5f;
                            using (var br = new SolidBrush(CreamWarm))
                            using (var pen = new Pen(InkSepia, 3.2f))
                            {
                                g.FillEllipse(br, qx - 18, qy - 4, 38, 42);
                                g.DrawEllipse(pen, qx - 18, qy - 4, 38, 42);
                            }
                            using (var f = new Font("Microsoft YaHei UI", 22f, FontStyle.Bold))
                            using (var tb = new SolidBrush(Color.FromArgb(255, 118, 152, 74)))
                                g.DrawString("?", f, tb, qx - 9, qy - 3);
                        }));
                    }
                    specs.Add(sp);
                }

                // 9. 09_precision.ani (Crosshair — 无狗尾巴草无准星！眯起一只眼 + 放大可爱胖手指指向!)
                {
                    var sp = new Spec { FileName = "09_precision.ani", Slot = "Crosshair", Name = "精准指向 (眯眼手指)", Gimmick = "去掉草与准星！眯起一只眼 + 放大可爱胖手指精准指向左上角", HotX = 4, HotY = 16, Rates = new[] { 11, 10, 12, 11, 10, 12 } };
                    float ptTipX = 6f, ptTipY = 161f;
                    float[] brVals = { 0f, 0.7f, 1f, 0.7f, 0f, -0.7f };
                    float[] pokes = { 0f, 0f, -4f, 0f, 0f, 0f };
                    for (int i = 0; i < 6; i++)
                    {
                        float br = brVals[i];
                        float poke = pokes[i];
                        sp.Frames.Add(Render(g =>
                        {
                            float scale = 0.42f;
                            var st = g.Save();
                            // Lock pointing fingertip cleanly to (16, 16) => (4, 4) hotspot, gentle natural lean!
                            g.TranslateTransform(16f + poke * 0.4f, 66f + poke * 0.4f);
                            g.RotateTransform(2f + br * 1.4f);
                            g.ScaleTransform(1f + br * 0.015f, 1f - br * 0.015f);
                            g.DrawImage(pointBmp, -ptTipX * scale, -ptTipY * scale, pointBmp.Width * scale, pointBmp.Height * scale);
                            g.Restore(st);
                        }));
                    }
                    specs.Add(sp);
                }

                // 10–13. Resize NS / EW / NWSE / NESW (狗尾巴草作无遮挡伸缩缩放轴! 人物站在一旁完全不遮挡!)
                var res = new[]
                {
                    new { File="10_resize_ns.ani",   Slot="SizeNS",   Name="垂直缩放 (狗尾巴草伸缩)", Deg=90f,  AxisX=62f,  AxisY=128f, CharX=186f, CharY=246f, CharSc=0.285f, BaseLen=168f, HotX=16, HotY=32 },
                    new { File="11_resize_ew.ani",   Slot="SizeWE",   Name="水平缩放 (狗尾巴草伸缩)", Deg=0f,   AxisX=128f, AxisY=54f,  CharX=128f, CharY=248f, CharSc=0.275f, BaseLen=168f, HotX=32, HotY=14 },
                    new { File="12_resize_nwse.ani", Slot="SizeNWSE", Name="斜向缩放 (左上-右下)",   Deg=45f,  AxisX=150f, AxisY=94f,  CharX=64f,  CharY=248f, CharSc=0.265f, BaseLen=156f, HotX=38, HotY=24 },
                    new { File="13_resize_nesw.ani", Slot="SizeNESW", Name="斜向缩放 (右上-左下)",   Deg=-45f, AxisX=106f, AxisY=94f,  CharX=192f, CharY=248f, CharSc=0.265f, BaseLen=156f, HotX=26, HotY=24 }
                };
                float[] lenFac = { 0.86f, 1.02f, 1.16f, 1.16f, 1.02f, 0.86f };
                foreach (var rd in res)
                {
                    var sp = new Spec { FileName = rd.File, Slot = rd.Slot, Name = rd.Name, Gimmick = "狗尾巴草完整无遮挡弹性伸缩 + 小家伙一旁萌萌应援", HotX = rd.HotX, HotY = rd.HotY, Rates = new[] { 8, 7, 10, 8, 7, 8 } };
                    for (int i = 0; i < 6; i++)
                    {
                        float lf = lenFac[i];
                        float wf = (float)(1.0 / Math.Sqrt(lf));
                        float gLen = rd.BaseLen * lf;
                        float gW = split.CanonGrass.Width * (rd.BaseLen / split.CanonGrass.Height) * wf * 0.95f;
                        float bob = (lf - 1f) * 14f;

                        sp.Frames.Add(Render(g =>
                        {
                            // 1) Completely unobstructed elastic-stretching FOXTAIL GRASS resize axis!
                            var gs = g.Save();
                            g.TranslateTransform(rd.AxisX, rd.AxisY);
                            g.RotateTransform(rd.Deg - 90f); // CanonGrass is vertical (90 deg) -> rotate to rd.Deg!
                            g.DrawImage(split.CanonGrass, -gW * 0.5f, -gLen * 0.5f, gW, gLen);
                            g.Restore(gs);

                            // Delicate warm cream & sepia mini arrowheads hugging outside both stretching grass tips
                            DrawGhibliResizeArrows(g, rd.AxisX, rd.AxisY, rd.Deg, gLen * 0.5f + 16f);

                            // 2) Grass-free cute buddy watching cleanly from the side/corner — ZERO overlap with the axis!
                            float dw = frontTight.Width * rd.CharSc, dh = frontTight.Height * rd.CharSc;
                            var cs = g.Save();
                            g.TranslateTransform(rd.CharX, rd.CharY - Math.Max(0f, bob) * 0.5f);
                            g.ScaleTransform(1f - (lf - 1f) * 0.12f, 1f + (lf - 1f) * 0.12f);
                            float ox = -dw * 0.5f, oy = -dh;
                            g.DrawImage(frontTight, ox, oy, dw, dh);
                            if (lf > 1.10f)
                            {
                                float lx = ox + ftLX * rd.CharSc, ly = oy + ftLY * rd.CharSc;
                                float rx = ox + ftRX * rd.CharSc, ry = oy + ftRY * rd.CharSc;
                                float er = 482f * 0.044f * rd.CharSc;
                                DrawEye(g, lx, ly, er, EyeStyle.Sparkle, 0f, true);
                                DrawEye(g, rx, ry, er, EyeStyle.Sparkle, 0f, false);
                            }
                            g.Restore(cs);
                        }));
                    }
                    specs.Add(sp);
                }

                // 14. 14_alt.ani (UpArrow — 举草欢呼“耶！”)
                {
                    var sp = new Spec { FileName = "14_alt.ani", Slot = "UpArrow", Name = "备选向上 (举草欢呼)", Gimmick = "弯弯笑眼 + 脸红蹦跳欢呼", HotX = 28, HotY = 4, Rates = new[] { 6, 5, 8, 5, 6, 8 } };
                    float[] bVals = { 0f, 0.55f, 1f, 0.55f, 0f, 0f };
                    for (int i = 0; i < 6; i++)
                    {
                        float b = bVals[i];
                        var p = new Pose
                        {
                            AnchorX = 132f, AnchorY = 248f - b * 8f, Scale = 0.405f,
                            RotDeg = 20f,
                            SquashX = 1f - b * 0.04f, SquashY = 1f + b * 0.04f,
                            BeretLiftY = -b * 5f,
                            Eye = EyeStyle.HappyArc, Mouth = MouthStyle.HappyOpen, ExtraBlush = 0.70f
                        };
                        sp.Frames.Add(Render(g =>
                        {
                            DrawScene(g, master, body, beret, lmLX, lmLY, lmRX, lmRY, tipX, tipY, p);
                            if (b > 0.6f) DrawSparkle(g, 114f, 20f, 12f, GoldSoft);
                        }));
                    }
                    specs.Add(sp);
                }

                // 15. 15_pen.ani (NWPen — 拿草在地上涂鸦)
                {
                    var sp = new Spec { FileName = "15_pen.ani", Slot = "NWPen", Name = "手写笔 (执草涂鸦)", Gimmick = "像小孩拿小草枝一样开心轻轻划画", HotX = 4, HotY = 4, Rates = new[] { 6, 5, 6, 5, 6, 8 } };
                    float[] dx = { 0f, 7f, 2f, 9f, 4f, 0f };
                    float[] dy = { 0f, 2f, 6f, 3f, 7f, 0f };
                    for (int i = 0; i < 6; i++)
                    {
                        var p = new Pose
                        {
                            AnchorX = 156f + dx[i], AnchorY = 248f + dy[i] * 0.6f, Scale = 0.415f,
                            RotDeg = -3f + dx[i] * 0.4f,
                            ExtraBlush = 0.35f
                        };
                        sp.Frames.Add(Render(g =>
                        {
                            DrawScene(g, master, body, beret, lmLX, lmLY, lmRX, lmRY, tipX, tipY, p);
                            // Soft tiny hand-drawn doodle swirl right beside grass tip!
                            using (var pen = new Pen(Color.FromArgb(165, 118, 152, 74), 4.5f))
                            {
                                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                                g.DrawArc(pen, 10, 14, 34 + i * 3, 24, 170, 130);
                            }
                        }));
                    }
                    specs.Add(sp);
                }

                // 16. 16_click.ani (LeftClick — 双手居中握草大幅左右摆动 + 眼神紧盯草头! 文本输入框内自动不触发)
                {
                    var sp = new Spec { FileName = "16_click.ani", Slot = "LeftClick", Name = "左键点击 (双手居中大幅摆草)", Gimmick = "鼠标左键点击时双手居中抱着狗尾巴草大幅度左右摆动，眼神紧盯摆动的草头（文本输入框内自动不触发）", HotX = 4, HotY = 4, Rates = new[] { 6, 9, 7, 5, 9, 7, 7, 8 } };
                    float[] grassDeg  = { -26f, -42f, -34f,   0f,  42f,  34f, -18f,   0f };
                    float[] grassBend = {  14f,  26f, -10f, -18f, -26f,  10f,  12f,   0f };
                    float[] bodyDeg   = { -2.5f, -5.0f, -3.5f, 0f, 5.0f, 3.5f, -2.0f, 0f };
                    const float sc = 0.395f, anchorX = 128f, anchorY = 250f;
                    const float cgripX = 172f, cgripY = 398f;       // clasped-paws grip pivot (cutout coords)
                    const float cLEX = 110f, cLEY = 155f, cREX = 213f, cREY = 153f, cEyeR = 19f;
                    float dw = centerTwoHandBmp.Width * sc, dh = centerTwoHandBmp.Height * sc;
                    const float grassLen = 128f;

                    for (int i = 0; i < 8; i++)
                    {
                        float gd = grassDeg[i], bRot = bodyDeg[i], gb = grassBend[i];
                        double bRad = bRot * Math.PI / 180.0;
                        Func<float, float, PointF> W = (x, y) =>
                        {
                            float lx = x * sc - dw * 0.5f, ly = y * sc - dh;
                            float rx = (float)(lx * Math.Cos(bRad) - ly * Math.Sin(bRad));
                            float ry = (float)(lx * Math.Sin(bRad) + ly * Math.Cos(bRad));
                            return new PointF(anchorX + rx, anchorY + ry);
                        };
                        PointF gripW = W(cgripX, cgripY);
                        double gRad = gd * Math.PI / 180.0;
                        float ux = (float)Math.Sin(gRad), uy = -(float)Math.Cos(gRad);
                        PointF tipW = new PointF(gripW.X + ux * grassLen, gripW.Y + uy * grassLen);
                        PointF headW = new PointF(gripW.X + ux * grassLen * 0.74f, gripW.Y + uy * grassLen * 0.74f);

                        sp.Frames.Add(Render(g =>
                        {
                            // 1) Centered front-facing body + eyes that LIVE-TRACK the swinging fluffy grass head!
                            var st = g.Save();
                            g.TranslateTransform(anchorX, anchorY);
                            g.RotateTransform(bRot);
                            g.DrawImage(centerTwoHandBmp, -dw * 0.5f, -dh, dw, dh);
                            g.Restore(st);
                            DrawTrackingEye(g, W(cLEX, cLEY), cEyeR * sc, headW);
                            DrawTrackingEye(g, W(cREX, cREY), cEyeR * sc, headW);

                            // 2) Short lower stem stub below the clasped paws (opposite the swing direction)
                            using (var rim = new Pen(InkSepia, 6.2f))
                            using (var stem = new Pen(Color.FromArgb(255, 134, 152, 82), 3.6f))
                            {
                                rim.StartCap = LineCap.Round; rim.EndCap = LineCap.Round;
                                stem.StartCap = LineCap.Round; stem.EndCap = LineCap.Round;
                                g.DrawLine(rim, gripW.X, gripW.Y, gripW.X - ux * 16f, gripW.Y - uy * 16f);
                                g.DrawLine(stem, gripW.X, gripW.Y, gripW.X - ux * 16f, gripW.Y - uy * 16f);
                            }

                            // 3) Elastic bending real foxtail grass swinging widely around the centered grip
                            DrawBentGhibliGrass(g, split, tipW, gripW, 0.36f, gb, 0f);

                            // 4) Both clasped paws overlay on top so the stem physically passes through BOTH hands
                            var st2 = g.Save();
                            g.TranslateTransform(anchorX, anchorY);
                            g.RotateTransform(bRot);
                            g.DrawImage(pawOverlay, -dw * 0.5f, -dh, dw, dh);
                            g.Restore(st2);

                            // Delicate golden pollen motes at wide swing peaks
                            if (i == 1) DrawPollenMote(g, 20f, 44f, 4.2f, 0.78f);
                            else if (i == 3) DrawPollenMote(g, 40f, 30f, 3.6f, 0.70f);
                            else if (i == 4) DrawPollenMote(g, 232f, 44f, 4.2f, 0.78f);
                        }));
                    }
                    specs.Add(sp);
                }

                // Write multi-res .ani (128/96/64/48/32 + seq frame deduplication!), strips, metadata JSON, and verify across all sizes!
                var meta = new StringBuilder();
                meta.AppendLine("[");
                int pass = 0;
                long totalBytes = 0;
                int totalUnique = 0, totalSteps = 0;
                int[] verifySizes = { 0, 32, 48, 64, 96, 128 };
                for (int si = 0; si < specs.Count; si++)
                {
                    var sp = specs[si];
                    List<MultiFrame> uniqueFrames;
                    int[] seqIndices;
                    DeduplicateFrames(sp.Frames, out uniqueFrames, out seqIndices);
                    totalUnique += uniqueFrames.Count;
                    totalSteps += seqIndices.Length;

                    string aniPath = Path.Combine(curDir, sp.FileName);
                    WriteAni(aniPath, sp, uniqueFrames, seqIndices);

                    long bytes = new FileInfo(aniPath).Length;
                    totalBytes += bytes;
                    bool ok = (bytes > 10000);
                    string failSz = "";
                    foreach (int vs in verifySizes)
                    {
                        IntPtr h = LoadImageW(IntPtr.Zero, aniPath, IMAGE_CURSOR, vs, vs, LR_LOADFROMFILE);
                        if (h == IntPtr.Zero) { ok = false; failSz += vs + ","; }
                        else DestroyCursor(h);
                    }
                    if (ok) pass++;
                    Console.WriteLine(string.Format("ANI {0,-18} bytes={1,8} hot64=({2,2},{3,2}) uniq={4}/{5} sizes=4 LoadImageW={6}",
                        sp.FileName, bytes, sp.HotX, sp.HotY, uniqueFrames.Count, seqIndices.Length, ok ? "PASS" : ("FAIL:" + failSz)));

                    string stripName = Path.GetFileNameWithoutExtension(sp.FileName) + "_strip.png";
                    using (var strip = new Bitmap(uniqueFrames.Count * 64, 64, PixelFormat.Format32bppArgb))
                    using (var sg = Graphics.FromImage(strip))
                    {
                        sg.Clear(Color.Transparent);
                        for (int fi = 0; fi < uniqueFrames.Count; fi++)
                            sg.DrawImage(uniqueFrames[fi].Bmp64, fi * 64, 0, 64, 64);
                        strip.Save(Path.Combine(prevDir, stripName), ImageFormat.Png);
                    }

                    var msArr = new StringBuilder("[");
                    for (int ri = 0; ri < sp.Rates.Length; ri++)
                    {
                        if (ri > 0) msArr.Append(",");
                        msArr.Append((int)Math.Round(sp.Rates[ri] * 1000.0 / 60.0));
                    }
                    msArr.Append("]");

                    var seqArr = new StringBuilder("[");
                    for (int ri = 0; ri < seqIndices.Length; ri++)
                    {
                        if (ri > 0) seqArr.Append(",");
                        seqArr.Append(seqIndices[ri]);
                    }
                    seqArr.Append("]");

                    meta.Append(string.Format(
                        "  {{\"file\":\"{0}\",\"slot\":\"{1}\",\"name\":\"{2}\",\"gimmick\":\"{3}\",\"strip\":\"previews/{4}\",\"frames\":{5},\"hotX\":{6},\"hotY\":{7},\"durationsMs\":{8},\"seq\":{9}}}{10}\n",
                        sp.FileName, sp.Slot, sp.Name, sp.Gimmick, stripName, uniqueFrames.Count, sp.HotX, sp.HotY, msArr.ToString(), seqArr.ToString(),
                        si < specs.Count - 1 ? "," : ""
                    ));
                    foreach (var f in sp.Frames) f.Dispose();
                }
                meta.AppendLine("]");
                File.WriteAllText(Path.Combine(prevDir, "cursors_meta.json"), meta.ToString(), new UTF8Encoding(false));
                Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "GHIBLI_BUILD_SUMMARY {0}/{1} PASSED | UNIQUE={2}/{3} | TOTAL_ANI_KB={4:F1} ({5:F2} MB)",
                    pass, specs.Count, totalUnique, totalSteps, totalBytes / 1024.0, totalBytes / (1024.0 * 1024.0)));
                if (pass != specs.Count) throw new Exception("Some Ghibli .ani files failed LoadImageW!");
                frontHead.Dispose();
                frontTorso.Dispose();
                frontTight.Dispose();
                charNoGrassNoBeret.Dispose();
                beretNoGrass.Dispose();
                charNoGrass.Dispose();
                split.CharHoldBase.Dispose();
                split.BodyHoldNoBeret.Dispose();
                split.BeretClean.Dispose();
                split.CanonGrass.Dispose();
            }
            beret.Dispose();
        }
    }
}
