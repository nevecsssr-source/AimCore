using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace AimCore;

static class OverlayRenderer
{
    public static Bitmap Render(Bitmap source, SightSettings s, int size, float angle)
    {
        var frame = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        float scale = Math.Clamp(s.Scale, 5, 1000) / 100f;
        using (var g = Graphics.FromImage(frame))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.None;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            float w = source.Width * scale, h = source.Height * scale;
            var state = g.Save();
            g.TranslateTransform(size / 2f, size / 2f);
            if (angle != 0) g.RotateTransform(angle);
            var dest = new[] { new PointF(-w / 2, -h / 2), new PointF(w / 2, -h / 2), new PointF(-w / 2, h / 2) };
            var srcRect = new RectangleF(0, 0, source.Width, source.Height);
            if (s.GlowEnabled) DrawGlow(g, source, s, scale);
            if (s.TintEnabled)
            {
                using var ia = TintAttributes(ParseColor(s.TintColor));
                g.DrawImage(source, dest, srcRect, GraphicsUnit.Pixel, ia);
            }
            else
            {
                g.DrawImage(source, dest, srcRect, GraphicsUnit.Pixel);
            }
            g.Restore(state);
        }
        return frame;
    }

    public static Color ParseColor(string hex)
    {
        try { return ColorTranslator.FromHtml(string.IsNullOrWhiteSpace(hex) ? "#FFFFFF" : hex); }
        catch { return Color.White; }
    }

    // Glow color: the crosshair's own (tinted) color or a custom pick, then saturation/brightness scaled in percent.
    public static Color ResolveGlowColor(Bitmap source, SightSettings s)
    {
        Color baseColor = s.GlowColorMode == 1
            ? ParseColor(s.GlowColor)
            : DominantColor(source, s.TintEnabled ? ParseColor(s.TintColor) : (Color?)null);
        float sat = Math.Clamp(s.GlowSaturation, 0, 200) / 100f;
        float val = Math.Clamp(s.GlowBrightness, 0, 200) / 100f;
        if (Math.Abs(sat - 1f) < 0.001f && Math.Abs(val - 1f) < 0.001f)
            return Color.FromArgb(255, baseColor.R, baseColor.G, baseColor.B);
        var (h, sv, v) = ColorCode.ToHsv(baseColor);
        return ColorCode.FromHsv(h, Math.Clamp(sv * sat, 0f, 1f), Math.Clamp(v * val, 0f, 1f));
    }

    private static Color DominantColor(Bitmap source, Color? tint)
    {
        double sr = 0, sg = 0, sb = 0, sum = 0;
        int step = Math.Max(1, Math.Max(source.Width, source.Height) / 96);
        for (int y = 0; y < source.Height; y += step)
        for (int x = 0; x < source.Width; x += step)
        {
            Color p = source.GetPixel(x, y);
            if (p.A < 16) continue;
            float r = p.R, g = p.G, b = p.B;
            if (tint.HasValue)
            {
                r = r * tint.Value.R / 255f;
                g = g * tint.Value.G / 255f;
                b = b * tint.Value.B / 255f;
            }
            float max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            float sat = max > 0 ? (max - min) / max : 0f;
            // Chromatic pixels outweigh white/gray core pixels so the colored part of the crosshair drives the glow.
            double w = p.A / 255.0 * (0.15 + sat);
            sr += r * w;
            sg += g * w;
            sb += b * w;
            sum += w;
        }
        if (sum <= 0) return Color.White;
        return Color.FromArgb(255, (int)Math.Round(sr / sum), (int)Math.Round(sg / sum), (int)Math.Round(sb / sum));
    }

    // Blurred silhouette of the crosshair drawn under it; blurred at source resolution and scaled with the crosshair.
    private static void DrawGlow(Graphics g, Bitmap source, SightSettings s, float scale)
    {
        int opacity = Math.Clamp(s.GlowOpacity, 0, 100);
        int length = Math.Clamp(s.GlowLength, 0, 128);
        if (opacity <= 0 || length <= 0) return;

        float rSrc = Math.Max(0.5f, length / scale);
        int pad = (int)Math.Ceiling(rSrc * 3f) + 2;
        int fullW = source.Width + pad * 2, fullH = source.Height + pad * 2;
        const int maxWork = 768;
        float down = Math.Max(fullW, fullH) > maxWork ? maxWork / (float)Math.Max(fullW, fullH) : 1f;
        int w = Math.Max(1, (int)Math.Round(fullW * down));
        int h = Math.Max(1, (int)Math.Round(fullH * down));
        int padW = Math.Max(1, (int)Math.Round(pad * down));
        int innerW = Math.Max(1, w - padW * 2), innerH = Math.Max(1, h - padW * 2);
        int blur = Math.Max(1, Math.Min(Math.Min(w, h) - 1, (int)Math.Round(rSrc * down)));

        float[] alpha = new float[w * h];
        using (var mask = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            using (var mg = Graphics.FromImage(mask))
            {
                mg.Clear(Color.Transparent);
                mg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                mg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                mg.DrawImage(source, new Rectangle(padW, padW, innerW, innerH), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel);
            }
            var rect = new Rectangle(0, 0, w, h);
            var md = mask.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] mb = new byte[md.Stride * h];
                Marshal.Copy(md.Scan0, mb, 0, mb.Length);
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    alpha[y * w + x] = mb[y * md.Stride + x * 4 + 3] / 255f;
            }
            finally
            {
                mask.UnlockBits(md);
            }
        }

        // Float box blur (3 passes ≈ gaussian); integer alpha blur loses thin shapes at large lengths.
        float[] tmp = new float[w * h];
        for (int pass = 0; pass < 3; pass++)
        {
            BoxBlurH(alpha, tmp, w, h, blur);
            BoxBlurV(tmp, alpha, w, h, blur);
        }
        float peak = 0f;
        foreach (float a in alpha) if (a > peak) peak = a;
        if (peak <= 1e-6f) return;

        Color color = ResolveGlowColor(source, s);
        using var glow = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        var gd = glow.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            byte[] gb = new byte[gd.Stride * h];
            float gain = opacity / 100f / peak;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int al = (int)Math.Min(255f, alpha[y * w + x] * gain * 255f);
                int i = y * gd.Stride + x * 4;
                gb[i] = (byte)(color.B * al / 255);
                gb[i + 1] = (byte)(color.G * al / 255);
                gb[i + 2] = (byte)(color.R * al / 255);
                gb[i + 3] = (byte)al;
            }
            Marshal.Copy(gb, 0, gd.Scan0, gb.Length);
        }
        finally
        {
            glow.UnlockBits(gd);
        }

        float totalW = fullW * scale, totalH = fullH * scale;
        g.InterpolationMode = down < 1f ? InterpolationMode.HighQualityBicubic : InterpolationMode.Bilinear;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(glow, new RectangleF(-totalW / 2f, -totalH / 2f, totalW, totalH), new RectangleF(0, 0, w, h), GraphicsUnit.Pixel);
    }

    private static void BoxBlurH(float[] src, float[] dst, int w, int h, int r)
    {
        int win = 2 * r + 1;
        for (int y = 0; y < h; y++)
        {
            int row = y * w;
            float sum = 0;
            for (int k = -r; k <= r; k++) sum += src[row + Math.Clamp(k, 0, w - 1)];
            for (int x = 0; x < w; x++)
            {
                dst[row + x] = sum / win;
                sum += src[row + Math.Clamp(x + r + 1, 0, w - 1)] - src[row + Math.Clamp(x - r, 0, w - 1)];
            }
        }
    }

    private static void BoxBlurV(float[] src, float[] dst, int w, int h, int r)
    {
        int win = 2 * r + 1;
        for (int x = 0; x < w; x++)
        {
            float sum = 0;
            for (int k = -r; k <= r; k++) sum += src[Math.Clamp(k, 0, h - 1) * w + x];
            for (int y = 0; y < h; y++)
            {
                dst[y * w + x] = sum / win;
                sum += src[Math.Clamp(y + r + 1, 0, h - 1) * w + x] - src[Math.Clamp(y - r, 0, h - 1) * w + x];
            }
        }
    }

    private static ImageAttributes TintAttributes(Color c)
    {
        var cm = new ColorMatrix(new[]
        {
            new[] { c.R / 255f, 0f, 0f, 0f, 0f },
            new[] { 0f, c.G / 255f, 0f, 0f, 0f },
            new[] { 0f, 0f, c.B / 255f, 0f, 0f },
            new[] { 0f, 0f, 0f, 1f, 0f },
            new[] { 0f, 0f, 0f, 0f, 1f }
        });
        var ia = new ImageAttributes();
        ia.SetColorMatrix(cm);
        return ia;
    }
}

sealed class OverlayWindow : Form
{
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int SW_HIDE = 0;
    private const int SW_SHOWNOACTIVATE = 4;
    private const int ULW_ALPHA = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE { public int CX, CY; public SIZE(int x, int y) { CX = x; CY = y; } }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BLENDFUNCTION
    {
        public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat;
    }

    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hDC);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hDC);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr hObj);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst,
        ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);

    private bool _shown;

    public OverlayWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        Size = new Size(1024, 1024);
        BackColor = Color.Black;
        Text = "AimCore Overlay";
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    public void ShowOverlay()
    {
        ShowWindow(Handle, SW_SHOWNOACTIVATE);
        _shown = true;
    }

    public void HideOverlay()
    {
        ShowWindow(Handle, SW_HIDE);
        _shown = false;
    }

    public void Render(Point location, Bitmap frame)
    {
        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        IntPtr hBitmap = frame.GetHbitmap(Color.FromArgb(0));
        IntPtr old = SelectObject(memDc, hBitmap);
        var size = new SIZE(frame.Width, frame.Height);
        var src = new POINT(0, 0);
        var dst = new POINT(location.X, location.Y);
        var blend = new BLENDFUNCTION
        {
            BlendOp = 0,
            BlendFlags = 0,
            SourceConstantAlpha = 255,
            AlphaFormat = 1
        };
        UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, ULW_ALPHA);
        SelectObject(memDc, old);
        DeleteObject(hBitmap);
        DeleteDC(memDc);
        ReleaseDC(IntPtr.Zero, screenDc);
    }

    protected override void Dispose(bool disposing)
    {
        if (_shown) HideOverlay();
        base.Dispose(disposing);
    }
}

sealed class OverlayController : IDisposable
{
    private const int FrameSize = 1024;

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    private readonly OverlayWindow _window;
    private readonly GlobalKeyboardHook _hook;
    private readonly System.Windows.Forms.Timer _procTimer;
    private SightInfo _sight;
    private Bitmap _bitmap;
    private DateTime _bitmapStamp;
    private Bitmap _previewBitmap;
    private bool _previewMode;
    private readonly SightSettings _previewSettings = new();

    private int[] _visKeys = Array.Empty<int>();
    private int _visMode;
    private int[] _leanLeft = Array.Empty<int>();
    private int[] _leanRight = Array.Empty<int>();
    private bool _leanEnabled;
    private int _leanAngle = 30;
    private int[] _switchKeys = Array.Empty<int>();

    private bool _toggleOn = true;
    private bool _blocked;
    private bool _shown;
    private bool _visWasDown;
    private bool _switchWasDown;
    private float _lastAngle = float.NaN;
    private bool _force = true;
    private string _lastExe = "";

    public event Action NextSightRequested;
    public event Action<string> ProfileSightRequested;

    public OverlayController()
    {
        _window = new OverlayWindow();
        _ = _window.Handle;
        _hook = new GlobalKeyboardHook();
        _hook.KeyDown += OnKeyDown;
        _hook.KeyUp += OnKeyUp;
        _procTimer = new System.Windows.Forms.Timer { Interval = 500 };
        _procTimer.Tick += (_, _) => CheckForeground();
    }

    public void Start()
    {
        _procTimer.Start();
        CheckForeground();
        Update();
    }

    public void SetSight(SightInfo sight)
    {
        _previewMode = false;
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        _sight = sight;
        LoadBitmap();
        ApplySettings();
    }

    public void SetPreviewBitmap(Bitmap image)
    {
        if (image == null)
        {
            ClearPreview();
            return;
        }
        _previewBitmap?.Dispose();
        _previewBitmap = image;
        _previewMode = true;
        _toggleOn = true;
        ApplySettings();
    }

    public void ClearPreview()
    {
        if (!_previewMode && _previewBitmap == null) return;
        _previewMode = false;
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        ApplySettings();
    }

    public void SetSwitchKeys(int[] keys) => _switchKeys = keys ?? Array.Empty<int>();

    public void ToggleVisible()
    {
        _toggleOn = !_toggleOn;
        Update();
    }

    public void ApplySettings()
    {
        var s = _previewMode ? _previewSettings : _sight?.Settings;
        if (s != null)
        {
            _visKeys = s.VisKeys ?? Array.Empty<int>();
            _visMode = Math.Clamp(s.VisMode, 0, 2);
            _leanLeft = s.LeanLeftKeys ?? Array.Empty<int>();
            _leanRight = s.LeanRightKeys ?? Array.Empty<int>();
            _leanEnabled = s.LeanEnabled;
            _leanAngle = Math.Clamp(s.LeanAngle, 0, 90);
        }
        _force = true;
        Update();
    }

    private void LoadBitmap()
    {
        _bitmap?.Dispose();
        _bitmap = null;
        if (_sight == null || !File.Exists(_sight.PngPath)) return;
        using var tmp = new Bitmap(_sight.PngPath);
        _bitmap = new Bitmap(tmp);
        _bitmapStamp = File.GetLastWriteTimeUtc(_sight.PngPath);
    }

    private void ReloadIfChanged()
    {
        if (_sight == null) return;
        try
        {
            if (File.GetLastWriteTimeUtc(_sight.PngPath) != _bitmapStamp) LoadBitmap();
        }
        catch
        {
            // File replaced mid-write: keep the previous bitmap.
        }
    }

    private void OnKeyDown(int vk)
    {
        if (_switchKeys.Length > 0 && _switchKeys.Contains(vk) && _hook.AllDown(_switchKeys) && !_switchWasDown)
        {
            _switchWasDown = true;
            NextSightRequested?.Invoke();
        }
        if (_visKeys.Contains(vk) && _hook.AllDown(_visKeys) && !_visWasDown)
        {
            _visWasDown = true;
            if (_visMode == 0) _toggleOn = !_toggleOn;
        }
        Update();
    }

    private void OnKeyUp(int vk)
    {
        if (_visKeys.Contains(vk)) _visWasDown = false;
        if (_switchKeys.Contains(vk)) _switchWasDown = false;
        Update();
    }

    private void CheckForeground()
    {
        string exe = ForegroundExe();
        bool listed = (AppConfig.WhitelistMode ? AppConfig.Whitelist : AppConfig.Blacklist).Contains(exe);
        bool blocked = AppConfig.WhitelistMode ? !listed : listed;
        if (blocked != _blocked)
        {
            _blocked = blocked;
            Update();
        }
        if (exe != _lastExe)
        {
            _lastExe = exe;
            if (exe.Length > 0 && exe != "aimcore.exe")
            {
                var profile = AppConfig.Profiles.FirstOrDefault(p => string.Equals(p.Process, exe, StringComparison.OrdinalIgnoreCase));
                if (profile != null) ProfileSightRequested?.Invoke(profile.SightFile);
            }
        }
    }

    public void RefreshProfiles()
    {
        _lastExe = "";
        CheckForeground();
    }

    private static string ForegroundExe()
    {
        try
        {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return "";
            GetWindowThreadProcessId(hwnd, out uint pid);
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            return (p.ProcessName + ".exe").ToLowerInvariant();
        }
        catch
        {
            return "";
        }
    }

    private void Update()
    {
        var source = _previewMode ? _previewBitmap : _bitmap;
        var s = _previewMode ? _previewSettings : _sight?.Settings;
        if (source == null || s == null)
        {
            Hide();
            return;
        }
        if (!_previewMode) ReloadIfChanged();

        bool visible = !_blocked && (_previewMode || (_visMode switch
        {
            0 => _toggleOn,
            1 => _hook.AllDown(_visKeys),
            _ => !_hook.AllDown(_visKeys)
        }));

        if (!visible)
        {
            Hide();
            return;
        }

        float angle = 0;
        if (_leanEnabled)
        {
            bool left = _hook.AllDown(_leanLeft);
            bool right = _hook.AllDown(_leanRight);
            if (left && !right) angle = -_leanAngle;
            else if (right && !left) angle = _leanAngle;
        }

        if (!_shown)
        {
            _window.ShowOverlay();
            _shown = true;
            _force = true;
        }

        if (!_force && Math.Abs(angle - _lastAngle) < 0.01f) return;
        _force = false;
        _lastAngle = angle;

        var screen = Screen.AllScreens[Math.Clamp(AppConfig.DisplayIndex, 0, Screen.AllScreens.Length - 1)].Bounds;
        using var frame = OverlayRenderer.Render(source, s, FrameSize, angle);
        var pos = new Point(
            screen.X + screen.Width / 2 - FrameSize / 2 + s.OffsetX,
            screen.Y + screen.Height / 2 - FrameSize / 2 + s.OffsetY);
        _window.Render(pos, frame);
    }

    private void Hide()
    {
        if (_shown)
        {
            _window.HideOverlay();
            _shown = false;
        }
        _lastAngle = float.NaN;
    }

    public void Dispose()
    {
        _procTimer.Stop();
        _procTimer.Dispose();
        _hook.Dispose();
        _window.Dispose();
        _bitmap?.Dispose();
        _previewBitmap?.Dispose();
    }
}
