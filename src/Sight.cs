using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace AimCore;

sealed class SightSettings
{
    public int Scale { get; set; } = 100;
    public int OffsetX { get; set; }
    public int OffsetY { get; set; }
    public bool TintEnabled { get; set; }
    public string TintColor { get; set; } = "#FFFFFF";
    public bool GlowEnabled { get; set; }
    public int GlowColorMode { get; set; } // 0 = crosshair color, 1 = custom
    public string GlowColor { get; set; } = "#FF4FD8";
    public int GlowLength { get; set; } = 20;
    public int GlowSaturation { get; set; } = 100;
    public int GlowBrightness { get; set; } = 100;
    public int GlowOpacity { get; set; } = 85;
    public int[] VisKeys { get; set; } = { 0xDC };
    public int VisMode { get; set; } // 0 toggle, 1 hold, 2 inverse hold
    public bool LeanEnabled { get; set; }
    public int LeanAngle { get; set; } = 30;
    public int[] LeanLeftKeys { get; set; } = Array.Empty<int>();
    public int[] LeanRightKeys { get; set; } = Array.Empty<int>();
    public bool Favorite { get; set; }
    public string WorkshopId { get; set; } = "";

    public SightSettings Copy()
    {
        var s = (SightSettings)MemberwiseClone();
        s.VisKeys = VisKeys.ToArray();
        s.LeanLeftKeys = LeanLeftKeys.ToArray();
        s.LeanRightKeys = LeanRightKeys.ToArray();
        return s;
    }
}

sealed class SightInfo
{
    public string PngPath;
    public SightSettings Settings;

    public string Name => Path.GetFileNameWithoutExtension(PngPath);
    public string SettingsPath => Path.ChangeExtension(PngPath, ".json");
}

static class SightStore
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static string CrosshairDir => Path.Combine(AppConfig.DataDir, "crosshairs");

    public static readonly (string Name, SightStyle Style, int Thickness, int Arm, int Gap, int Dot)[] Defaults =
    {
        ("cross-dot", SightStyle.Cross, 2, 18, 4, 3),
        ("cross-thin", SightStyle.Cross, 1, 14, 3, 0),
        ("tiny-cross", SightStyle.Cross, 1, 6, 0, 0),
        ("dot-2", SightStyle.Dot, 1, 1, 0, 2),
        ("dot-4", SightStyle.Dot, 1, 1, 0, 4),
        ("circle-dot", SightStyle.Circle, 2, 12, 0, 2),
        ("t-dot", SightStyle.TShape, 2, 16, 0, 2),
        ("chevron-small", SightStyle.Chevron, 2, 10, 0, 0),
        ("chevron-big", SightStyle.Chevron, 3, 18, 0, 0),
        ("diag-dot", SightStyle.CrossDiag, 2, 14, 3, 2),
        ("three-ray", SightStyle.ThreeRay, 2, 16, 0, 0),
        ("predator", SightStyle.Predator, 1, 16, 0, 3),
        ("two-dots", SightStyle.TwoDots, 1, 1, 6, 3),
        ("square-dot", SightStyle.Square, 2, 10, 0, 2),
    };

    public static void EnsureDefaults()
    {
        Directory.CreateDirectory(CrosshairDir);
        foreach (var d in Defaults)
        {
            string path = Path.Combine(CrosshairDir, d.Name + ".png");
            if (File.Exists(path)) continue;
            using var bmp = SightGenerator.Generate(64, d.Style, d.Thickness, d.Arm, d.Gap, d.Dot,
                false, Color.White, Color.White, Color.Black);
            bmp.Save(path, ImageFormat.Png);
        }
    }

    public static List<SightInfo> LoadAll()
    {
        Directory.CreateDirectory(CrosshairDir);
        var list = new List<SightInfo>();
        foreach (var file in Directory.GetFiles(CrosshairDir, "*.png").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            list.Add(new SightInfo
            {
                PngPath = file,
                Settings = LoadSettings(file)
            });
        }
        return list;
    }

    public static SightSettings LoadSettings(string pngPath)
    {
        string json = Path.ChangeExtension(pngPath, ".json");
        if (!File.Exists(json)) return new SightSettings();
        try
        {
            return JsonSerializer.Deserialize<SightSettings>(File.ReadAllText(json)) ?? new SightSettings();
        }
        catch
        {
            // A corrupted settings file falls back to defaults instead of killing the library.
            return new SightSettings();
        }
    }

    public static void SaveSettings(SightInfo info) => SaveSettings(info.PngPath, info.Settings);

    public static void SaveSettings(string pngPath, SightSettings settings)
        => File.WriteAllText(Path.ChangeExtension(pngPath, ".json"),
            JsonSerializer.Serialize(settings, JsonOpts));

    public static void EnsureSettings(string pngPath)
    {
        if (!File.Exists(Path.ChangeExtension(pngPath, ".json")))
            SaveSettings(pngPath, new SightSettings());
    }
}

enum SightStyle
{
    Cross,
    TShape,
    CrossDiag,
    Chevron,
    ThreeRay,
    Predator,
    TwoDots,
    Dot,
    Circle,
    Square
}

enum GenShape
{
    Cross,
    CrossArrows,
    FourDots,
    Diamond,
    Star,
    Circle,
    DashedSquare,
    Square,
    Ring,
    Dot,
    Arc
}

sealed class GenOptions
{
    public GenShape Shape = GenShape.Dot;
    public int Size = 14;
    public float Scale = 1f;
    public int OffsetX, OffsetY;
    public Color FillColor = Color.White;
    public int FillOpacity = 100;
    public int FillBlur;
    public Color OutlineColor = Color.Black;
    public int OutlineOpacity = 100;
    public int OutlineThickness = 2;
    public int OutlineBlur;
}

static class SightGenerator
{
    public static Bitmap GenerateCustom(int canvas, GenOptions o)
    {
        canvas = Math.Clamp(canvas, 8, 512);
        float size = Math.Clamp(o.Size, 1, canvas / 2f);
        float scale = Math.Clamp(o.Scale, 0.1f, 8f);
        float cx = canvas / 2f + Math.Clamp(o.OffsetX, -canvas, canvas);
        float cy = canvas / 2f + Math.Clamp(o.OffsetY, -canvas, canvas);
        float r = size * scale;
        float stroke = Math.Max(1f, size * 0.16f) * scale;
        var result = new Bitmap(canvas, canvas, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(result))
        {
            g.Clear(Color.Transparent);
            int outline = Math.Clamp(o.OutlineThickness, 0, 32);
            if (outline > 0 && o.OutlineOpacity > 0)
            {
                using var mask = RenderMask(canvas, o.Shape, cx, cy, r, stroke, outline);
                BlurAlpha(mask, Math.Clamp(o.OutlineBlur, 0, 32));
                using var layer = Colorize(mask, o.OutlineColor, Math.Clamp(o.OutlineOpacity, 0, 100));
                g.DrawImageUnscaled(layer, 0, 0);
            }
            if (o.FillOpacity > 0)
            {
                using var mask = RenderMask(canvas, o.Shape, cx, cy, r, stroke, 0);
                BlurAlpha(mask, Math.Clamp(o.FillBlur, 0, 32));
                using var layer = Colorize(mask, o.FillColor, Math.Clamp(o.FillOpacity, 0, 100));
                g.DrawImageUnscaled(layer, 0, 0);
            }
        }
        return result;
    }

    private static Bitmap RenderMask(int canvas, GenShape shape, float cx, float cy, float r, float stroke, float grow)
    {
        var bmp = new Bitmap(canvas, canvas, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        DrawShape(g, shape, cx, cy, r, stroke, Color.White, grow);
        return bmp;
    }

    public static void DrawShape(Graphics g, GenShape shape, float cx, float cy, float r, float stroke, Color color, float grow = 0f)
    {
        float rr = Math.Max(0.5f, r + grow);
        float sw = Math.Max(1f, stroke + grow * 2f);
        using var brush = new SolidBrush(color);
        using var pen = new Pen(color, sw) { LineJoin = LineJoin.Miter, StartCap = LineCap.Flat, EndCap = LineCap.Flat };
        switch (shape)
        {
            case GenShape.Cross:
            {
                float a = rr * 0.85f;
                g.DrawLine(pen, cx - a, cy, cx + a, cy);
                g.DrawLine(pen, cx, cy - a, cx, cy + a);
                break;
            }
            case GenShape.CrossArrows:
            {
                float a = rr * 0.72f;
                float head = Math.Max(2f, r * 0.28f) + grow;
                float hw = Math.Max(1.5f, r * 0.18f) + grow;
                g.DrawLine(pen, cx - a, cy, cx + a, cy);
                g.DrawLine(pen, cx, cy - a, cx, cy + a);
                g.FillPolygon(brush, new[] { new PointF(cx + a + head, cy), new PointF(cx + a, cy - hw), new PointF(cx + a, cy + hw) });
                g.FillPolygon(brush, new[] { new PointF(cx - a - head, cy), new PointF(cx - a, cy - hw), new PointF(cx - a, cy + hw) });
                g.FillPolygon(brush, new[] { new PointF(cx, cy + a + head), new PointF(cx - hw, cy + a), new PointF(cx + hw, cy + a) });
                g.FillPolygon(brush, new[] { new PointF(cx, cy - a - head), new PointF(cx - hw, cy - a), new PointF(cx + hw, cy - a) });
                break;
            }
            case GenShape.FourDots:
            {
                float off = Math.Max(1f, r * 0.5f);
                float dr = Math.Max(1f, r * 0.22f) + grow;
                foreach (int sx in new[] { -1, 1 })
                foreach (int sy in new[] { -1, 1 })
                    g.FillEllipse(brush, cx + sx * off - dr, cy + sy * off - dr, dr * 2, dr * 2);
                break;
            }
            case GenShape.Diamond:
            {
                float d = rr * 0.85f;
                g.DrawPolygon(pen, new[] { new PointF(cx, cy - d), new PointF(cx + d, cy), new PointF(cx, cy + d), new PointF(cx - d, cy) });
                break;
            }
            case GenShape.Star:
            {
                float a = rr * 0.9f;
                for (int i = 0; i < 4; i++)
                {
                    double ang = i * Math.PI / 4;
                    float dx = (float)Math.Cos(ang) * a, dy = (float)Math.Sin(ang) * a;
                    g.DrawLine(pen, cx - dx, cy - dy, cx + dx, cy + dy);
                }
                break;
            }
            case GenShape.Circle:
            {
                float cr = rr * 0.78f;
                g.DrawEllipse(pen, cx - cr, cy - cr, cr * 2, cr * 2);
                break;
            }
            case GenShape.DashedSquare:
            {
                float h = rr * 0.7f;
                float seg = h * 2f / 5f;
                for (int k = 0; k < 3; k++)
                {
                    float p0 = -h + k * 2 * seg, p1 = p0 + seg;
                    g.DrawLine(pen, cx + p0, cy - h, cx + p1, cy - h);
                    g.DrawLine(pen, cx + p0, cy + h, cx + p1, cy + h);
                    g.DrawLine(pen, cx - h, cy + p0, cx - h, cy + p1);
                    g.DrawLine(pen, cx + h, cy + p0, cx + h, cy + p1);
                }
                break;
            }
            case GenShape.Square:
            {
                float h = rr * 0.72f;
                g.DrawRectangle(pen, cx - h, cy - h, h * 2, h * 2);
                break;
            }
            case GenShape.Ring:
            {
                float cr = rr * 0.66f;
                using var ringPen = new Pen(color, Math.Max(sw, r * 0.28f + grow * 2f));
                g.DrawEllipse(ringPen, cx - cr, cy - cr, cr * 2, cr * 2);
                break;
            }
            case GenShape.Dot:
                g.FillEllipse(brush, cx - rr, cy - rr, rr * 2, rr * 2);
                break;
            case GenShape.Arc:
            {
                float ar = rr * 0.85f;
                using var arcPen = new Pen(color, sw) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawArc(arcPen, cx - ar, cy - ar * 0.25f, ar * 2, ar * 1.4f, 200, 140);
                break;
            }
        }
    }

    private static void BlurAlpha(Bitmap bmp, int radius)
    {
        if (radius <= 0) return;
        int w = bmp.Width, h = bmp.Height;
        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            int stride = data.Stride;
            byte[] buf = new byte[stride * h];
            Marshal.Copy(data.Scan0, buf, 0, buf.Length);
            byte[] a = new byte[w * h], tmp = new byte[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                a[y * w + x] = buf[y * stride + x * 4 + 3];
            int r = Math.Min(radius, Math.Max(1, Math.Min(w, h) - 1));
            for (int pass = 0; pass < 3; pass++)
            {
                BoxBlurH(a, tmp, w, h, r);
                BoxBlurV(tmp, a, w, h, r);
            }
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * stride + x * 4;
                buf[i] = buf[i + 1] = buf[i + 2] = 255;
                buf[i + 3] = a[y * w + x];
            }
            Marshal.Copy(buf, 0, data.Scan0, buf.Length);
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    private static void BoxBlurH(byte[] src, byte[] dst, int w, int h, int r)
    {
        int win = 2 * r + 1;
        for (int y = 0; y < h; y++)
        {
            int row = y * w, sum = 0;
            for (int k = -r; k <= r; k++) sum += src[row + Math.Clamp(k, 0, w - 1)];
            for (int x = 0; x < w; x++)
            {
                dst[row + x] = (byte)(sum / win);
                sum += src[row + Math.Clamp(x + r + 1, 0, w - 1)] - src[row + Math.Clamp(x - r, 0, w - 1)];
            }
        }
    }

    private static void BoxBlurV(byte[] src, byte[] dst, int w, int h, int r)
    {
        int win = 2 * r + 1;
        for (int x = 0; x < w; x++)
        {
            int sum = 0;
            for (int k = -r; k <= r; k++) sum += src[Math.Clamp(k, 0, h - 1) * w + x];
            for (int y = 0; y < h; y++)
            {
                dst[y * w + x] = (byte)(sum / win);
                sum += src[Math.Clamp(y + r + 1, 0, h - 1) * w + x] - src[Math.Clamp(y - r, 0, h - 1) * w + x];
            }
        }
    }

    private static Bitmap Colorize(Bitmap mask, Color color, int opacity)
    {
        int w = mask.Width, h = mask.Height;
        var src = mask.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var dst = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        var dd = dst.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            byte[] sb = new byte[src.Stride * h], db = new byte[dd.Stride * h];
            Marshal.Copy(src.Scan0, sb, 0, sb.Length);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int al = sb[y * src.Stride + x * 4 + 3] * opacity / 100;
                int i = y * dd.Stride + x * 4;
                db[i] = (byte)(color.B * al / 255);
                db[i + 1] = (byte)(color.G * al / 255);
                db[i + 2] = (byte)(color.R * al / 255);
                db[i + 3] = (byte)al;
            }
            Marshal.Copy(db, 0, dd.Scan0, db.Length);
        }
        finally
        {
            mask.UnlockBits(src);
            dst.UnlockBits(dd);
        }
        return dst;
    }

    public static Bitmap Generate(int canvas, SightStyle style, int thickness, int arm, int gap, int dot,
        bool outline, Color main, Color second, Color outlineColor)
    {
        thickness = Math.Clamp(thickness, 1, Math.Max(1, canvas / 4));
        arm = Math.Clamp(arm, 1, Math.Max(1, canvas / 2 - 2));
        gap = Math.Clamp(gap, 0, arm);
        dot = Math.Clamp(dot, 0, Math.Max(0, canvas / 2 - 1));
        int c = canvas / 2;

        using var shape = new Bitmap(canvas, canvas);
        using (var g = Graphics.FromImage(shape))
        {
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            switch (style)
            {
                case SightStyle.Cross:
                    Fill(g, c - gap - arm, c - thickness / 2, arm, thickness, main);
                    Fill(g, c + gap, c - thickness / 2, arm, thickness, main);
                    Fill(g, c - thickness / 2, c - gap - arm, thickness, arm, main);
                    Fill(g, c - thickness / 2, c + gap, thickness, arm, main);
                    break;

                case SightStyle.TShape:
                    Fill(g, c - arm, c - arm / 2, arm * 2, thickness, main);
                    Fill(g, c - thickness / 2, c - arm / 2, thickness, arm + arm / 2, main);
                    break;

                case SightStyle.CrossDiag:
                    if (gap > 0)
                    {
                        float d = gap * 0.7071f, a = arm * 0.7071f;
                        Bar(g, c - a, c - a, c - d, c - d, thickness, main);
                        Bar(g, c + d, c + d, c + a, c + a, thickness, main);
                        Bar(g, c - a, c + a, c - d, c + d, thickness, main);
                        Bar(g, c + d, c - d, c + a, c - a, thickness, main);
                    }
                    else
                    {
                        Bar(g, c - arm, c - arm, c + arm, c + arm, thickness, main);
                        Bar(g, c - arm, c + arm, c + arm, c - arm, thickness, main);
                    }
                    break;

                case SightStyle.Chevron:
                    Bar(g, c - arm, c + arm / 2f, c, c - arm / 2f, thickness, main);
                    Bar(g, c, c - arm / 2f, c + arm, c + arm / 2f, thickness, main);
                    break;

                case SightStyle.ThreeRay:
                    Bar(g, c, c, c, c - arm, thickness, main);
                    Bar(g, c, c, c - arm * 0.866f, c + arm * 0.5f, thickness, main);
                    Bar(g, c, c, c + arm * 0.866f, c + arm * 0.5f, thickness, main);
                    break;

                case SightStyle.Predator:
                    Fill(g, c - dot / 2, c - (int)(arm * 0.6f) - dot / 2, dot, dot, main);
                    Fill(g, c - (int)(arm * 0.6f) - dot / 2, c + (int)(arm * 0.4f) - dot / 2, dot, dot, main);
                    Fill(g, c + (int)(arm * 0.6f) - dot / 2, c + (int)(arm * 0.4f) - dot / 2, dot, dot, main);
                    break;

                case SightStyle.TwoDots:
                    Fill(g, c - gap - dot, c - dot / 2, dot, dot, main);
                    Fill(g, c + gap, c - dot / 2, dot, dot, main);
                    break;

                case SightStyle.Dot:
                    Fill(g, c - dot / 2, c - dot / 2, dot, dot, main);
                    break;

                case SightStyle.Circle:
                    using (var pen = new Pen(main, thickness))
                        g.DrawEllipse(pen, c - arm, c - arm, arm * 2, arm * 2);
                    break;

                case SightStyle.Square:
                    using (var pen = new Pen(main, thickness))
                        g.DrawRectangle(pen, c - arm, c - arm, arm * 2, arm * 2);
                    break;
            }

            if (dot > 0 && style is SightStyle.Cross or SightStyle.TShape or SightStyle.CrossDiag
                or SightStyle.Chevron or SightStyle.Circle or SightStyle.Square)
                Fill(g, c - dot / 2, c - dot / 2, dot, dot, second);
        }

        var result = new Bitmap(canvas, canvas);
        using (var g = Graphics.FromImage(result))
        {
            g.SmoothingMode = SmoothingMode.None;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            if (outline)
            {
                using var colored = Tint(shape, outlineColor);
                for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if (dx != 0 || dy != 0)
                        g.DrawImageUnscaled(colored, dx, dy);
            }
            g.DrawImageUnscaled(shape, 0, 0);
        }
        return result;
    }

    private static void Fill(Graphics g, int x, int y, int w, int h, Color color)
    {
        if (w <= 0 || h <= 0) return;
        using var b = new SolidBrush(color);
        g.FillRectangle(b, x, y, w, h);
    }

    private static void Bar(Graphics g, float x1, float y1, float x2, float y2, int thickness, Color color)
    {
        using var p = new Pen(color, thickness) { StartCap = LineCap.Flat, EndCap = LineCap.Flat };
        g.DrawLine(p, x1, y1, x2, y2);
    }

    private static Bitmap Tint(Bitmap src, Color color)
    {
        var dst = new Bitmap(src.Width, src.Height);
        using var g = Graphics.FromImage(dst);
        var cm = new ColorMatrix(new[]
        {
            new[] { 0f, 0f, 0f, 0f, 0f },
            new[] { 0f, 0f, 0f, 0f, 0f },
            new[] { 0f, 0f, 0f, 0f, 0f },
            new[] { 0f, 0f, 0f, 1f, 0f },
            new[] { color.R / 255f, color.G / 255f, color.B / 255f, 0f, 1f }
        });
        using var ia = new ImageAttributes();
        ia.SetColorMatrix(cm);
        g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height),
            0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
        return dst;
    }
}
