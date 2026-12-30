using System.Drawing.Drawing2D;

namespace AimCore;

static class ColorCode
{
    public static string ToHex(Color c) => "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");

    // Accepts "#RRGGBB", "RRGGBB", "#AARRGGBB" and RGB triplets like "235 67 129".
    public static bool TryParse(string text, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string t = text.Trim();
        string[] parts = t.Split(new[] { ' ', ',', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 3)
        {
            if (!byte.TryParse(parts[0], out byte r) || !byte.TryParse(parts[1], out byte g) || !byte.TryParse(parts[2], out byte b))
                return false;
            color = Color.FromArgb(255, r, g, b);
            return true;
        }
        if (parts.Length != 1) return false;
        string h = t.StartsWith("#") ? t[1..] : t;
        if (!h.All(Uri.IsHexDigit)) return false;
        if (h.Length == 6)
        {
            color = Color.FromArgb(255, Convert.ToInt32(h[..2], 16), Convert.ToInt32(h[2..4], 16), Convert.ToInt32(h[4..6], 16));
            return true;
        }
        if (h.Length == 8)
        {
            color = Color.FromArgb(Convert.ToInt32(h[..2], 16), Convert.ToInt32(h[2..4], 16), Convert.ToInt32(h[4..6], 16), Convert.ToInt32(h[6..8], 16));
            return true;
        }
        return false;
    }

    public static Color FromHsv(float h, float s, float v, int a = 255)
    {
        h = ((h % 360f) + 360f) % 360f;
        s = Math.Clamp(s, 0f, 1f);
        v = Math.Clamp(v, 0f, 1f);
        float c = v * s;
        float x = c * (1f - Math.Abs((h / 60f) % 2f - 1f));
        float m = v - c;
        float r, g, b;
        switch ((int)(h / 60f))
        {
            case 0: r = c; g = x; b = 0; break;
            case 1: r = x; g = c; b = 0; break;
            case 2: r = 0; g = c; b = x; break;
            case 3: r = 0; g = x; b = c; break;
            case 4: r = x; g = 0; b = c; break;
            default: r = c; g = 0; b = x; break;
        }
        return Color.FromArgb(Math.Clamp(a, 0, 255),
            (int)Math.Round((r + m) * 255f), (int)Math.Round((g + m) * 255f), (int)Math.Round((b + m) * 255f));
    }

    public static (float H, float S, float V) ToHsv(Color c)
    {
        float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
        float max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        float d = max - min, h = 0f;
        if (d > 1e-6f)
        {
            if (max == r) h = 60f * (((g - b) / d) % 6f);
            else if (max == g) h = 60f * ((b - r) / d + 2f);
            else h = 60f * ((r - g) / d + 4f);
            if (h < 0) h += 360f;
        }
        float s = max <= 0 ? 0 : d / max;
        return (h, s, max);
    }
}

sealed class ColorSvBox : Control
{
    public float Hue, Sat, Val;
    public event Action Picked;

    public ColorSvBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Cross;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        var fill = new Rectangle(0, 0, Math.Max(2, Width), Math.Max(2, Height));
        using (var baseBrush = new LinearGradientBrush(fill, Color.White, ColorCode.FromHsv(Hue, 1f, 1f), LinearGradientMode.Horizontal))
            g.FillRectangle(baseBrush, rect);
        using (var dark = new LinearGradientBrush(fill, Color.FromArgb(0, 0, 0, 0), Color.FromArgb(255, 0, 0, 0), LinearGradientMode.Vertical))
            g.FillRectangle(dark, rect);

        int mx = (int)Math.Round(Math.Clamp(Sat, 0f, 1f) * (Width - 1));
        int my = (int)Math.Round((1f - Math.Clamp(Val, 0f, 1f)) * (Height - 1));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(Color.FromArgb(200, 0, 0, 0), 3f)) g.DrawEllipse(pen, mx - 5, my - 5, 10, 10);
        using (var pen = new Pen(Color.White, 1.5f)) g.DrawEllipse(pen, mx - 5, my - 5, 10, 10);
        g.SmoothingMode = SmoothingMode.None;
        using var border = new Pen(Theme.Border, 1f);
        g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
    }

    private void Pick(MouseEventArgs e)
    {
        Sat = Math.Clamp(e.X / (float)Math.Max(1, Width - 1), 0f, 1f);
        Val = 1f - Math.Clamp(e.Y / (float)Math.Max(1, Height - 1), 0f, 1f);
        Picked?.Invoke();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Capture = true;
        Pick(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Capture) Pick(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        Capture = false;
    }
}

sealed class ColorHueBar : Control
{
    public float Hue;
    public event Action Picked;

    public ColorHueBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        var fill = new Rectangle(0, 0, Math.Max(2, Width), Math.Max(2, Height));
        using (var brush = new LinearGradientBrush(fill, Color.Red, Color.Red, LinearGradientMode.Vertical))
        {
            brush.InterpolationColors = new ColorBlend
            {
                Colors = new[] { Color.Red, Color.Yellow, Color.Lime, Color.Cyan, Color.Blue, Color.Magenta, Color.Red },
                Positions = new[] { 0f, 1f / 6, 2f / 6, 3f / 6, 4f / 6, 5f / 6, 1f }
            };
            g.FillRectangle(brush, rect);
        }
        using var border = new Pen(Theme.Border, 1f);
        g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        int y = (int)Math.Round(Math.Clamp(Hue, 0f, 360f) / 360f * (Height - 1));
        using (var dark = new SolidBrush(Color.FromArgb(200, 0, 0, 0))) g.FillRectangle(dark, 0, y - 2, Width, 5);
        using (var white = new SolidBrush(Color.White)) g.FillRectangle(white, 1, y - 1, Width - 2, 3);
    }

    private void Pick(MouseEventArgs e)
    {
        Hue = Math.Clamp(e.Y / (float)Math.Max(1, Height - 1) * 360f, 0f, 359.999f);
        Picked?.Invoke();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Capture = true;
        Pick(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Capture) Pick(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        Capture = false;
    }
}

// HS color picker in the HudSight style: SV square, hue bar, current/original swatches, RGBA/HSV fields and text input (#RRGGBB or "235 67 129").
sealed class ColorPickerForm : Form
{
    private readonly Color _original;
    private float _h, _s, _v;
    private int _a;
    private readonly ColorSvBox _sv;
    private readonly ColorHueBar _hue;
    private readonly Panel _curSwatch;
    private readonly TextBox[] _rgb = new TextBox[4];
    private readonly TextBox[] _hsv = new TextBox[4];
    private TextBox _code;
    private bool _sync;

    public Color SelectedColor => ColorCode.FromHsv(_h, _s, _v, _a);

    public static Color? Pick(IWin32Window owner, Color initial)
    {
        using var dlg = new ColorPickerForm(initial);
        return dlg.ShowDialog(owner) == DialogResult.OK ? dlg.SelectedColor : null;
    }

    private ColorPickerForm(Color initial)
    {
        Text = Loc.T("Выбор цвета", "Color picker");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(416, 434);
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9f);

        _original = initial;
        var (h, s, v) = ColorCode.ToHsv(initial);
        _h = h;
        _s = s;
        _v = v;
        _a = initial.A;

        _sv = new ColorSvBox { Location = new Point(12, 12), Size = new Size(260, 260) };
        _hue = new ColorHueBar { Location = new Point(280, 12), Size = new Size(22, 260) };
        _sv.Picked += () => { _s = _sv.Sat; _v = _sv.Val; SyncFields(true); };
        _hue.Picked += () => { _h = _hue.Hue; _sv.Hue = _h; SyncFields(true); };
        Controls.Add(_sv);
        Controls.Add(_hue);

        Controls.Add(new Label { Text = Loc.T("Текущий", "Current"), AutoSize = true, Location = new Point(314, 12), ForeColor = Theme.Dim });
        _curSwatch = new Panel { Location = new Point(314, 32), Size = new Size(86, 44), BorderStyle = BorderStyle.FixedSingle };
        var origSwatch = new Panel
        {
            Location = new Point(314, 104), Size = new Size(86, 44), BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.FromArgb(255, initial.R, initial.G, initial.B)
        };
        Controls.Add(new Label { Text = Loc.T("Исходный", "Original"), AutoSize = true, Location = new Point(314, 84), ForeColor = Theme.Dim });
        Controls.Add(_curSwatch);
        Controls.Add(origSwatch);

        string[] rgbLabels = { "R", "G", "B", "A" };
        for (int i = 0; i < 4; i++)
            _rgb[i] = AddField(rgbLabels[i], 12 + i * 66, 284);
        string[] hsvLabels = { "H", "S", "V", "A" };
        for (int i = 0; i < 4; i++)
            _hsv[i] = AddField(hsvLabels[i], 12 + i * 66, 314);

        _code = new TextBox { Location = new Point(14, 8), Width = 262, BorderStyle = BorderStyle.None, MaxLength = 24 };
        var codeHost = new InputShell { Location = new Point(12, 344), Size = new Size(290, 32), Pill = true, Fill = Theme.Control };
        codeHost.Click += (_, _) => _code.Focus();
        codeHost.Controls.Add(_code);
        Controls.Add(codeHost);

        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            _rgb[idx].TextChanged += (_, _) => OnRgbTextChanged(idx);
            _rgb[idx].Leave += (_, _) => SyncFields();
            _rgb[idx].KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; SyncFields(true); } };
            _hsv[idx].TextChanged += (_, _) => OnHsvTextChanged(idx);
            _hsv[idx].Leave += (_, _) => SyncFields();
            _hsv[idx].KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; SyncFields(true); } };
        }
        _code.TextChanged += (_, _) => OnCodeTextChanged();
        _code.Leave += (_, _) => SyncFields();
        _code.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; SyncFields(true); } };

        var ok = new FlatButton { Text = "OK", Location = new Point(236, 388), Size = new Size(82, 32), Tag = "accent", Pill = true, DialogResult = DialogResult.OK };
        var cancel = new FlatButton { Text = Loc.T("Отмена", "Cancel"), Location = new Point(326, 388), Size = new Size(78, 32), Pill = true, DialogResult = DialogResult.Cancel };
        Controls.Add(ok);
        Controls.Add(cancel);
        CancelButton = cancel;

        Theme.Apply(this);
        SyncFields();
    }

    private TextBox AddField(string label, int x, int y)
    {
        var host = new InputShell { Location = new Point(x, y), Size = new Size(62, 28), Radius = 9, Fill = Theme.Control };
        host.Controls.Add(new Label
        {
            Text = label, AutoSize = true, ForeColor = Theme.Dim, Font = new Font("Segoe UI", 8.25f),
            Location = new Point(8, 7), BackColor = Theme.Control
        });
        var box = new TextBox { Location = new Point(23, 6), Width = 35, BorderStyle = BorderStyle.None, MaxLength = 4, TextAlign = HorizontalAlignment.Center };
        host.Controls.Add(box);
        Controls.Add(host);
        return box;
    }

    private void SyncFields(bool force = false)
    {
        _sync = true;
        try
        {
            Color c = SelectedColor;
            _sv.Hue = _h;
            _sv.Sat = _s;
            _sv.Val = _v;
            _sv.Invalidate();
            _hue.Hue = _h;
            _hue.Invalidate();
            _curSwatch.BackColor = Color.FromArgb(255, c.R, c.G, c.B);
            string[] rv = { c.R.ToString(), c.G.ToString(), c.B.ToString(), _a.ToString() };
            string[] hv =
            {
                (((int)Math.Round(_h)) % 360).ToString(),
                ((int)Math.Round(_s * 255f)).ToString(),
                ((int)Math.Round(_v * 255f)).ToString(),
                _a.ToString()
            };
            for (int i = 0; i < 4; i++)
            {
                if ((force || !_rgb[i].Focused) && _rgb[i].Text != rv[i]) _rgb[i].Text = rv[i];
                if ((force || !_hsv[i].Focused) && _hsv[i].Text != hv[i]) _hsv[i].Text = hv[i];
            }
            if ((force || !_code.Focused) && _code.Text != ColorCode.ToHex(c)) _code.Text = ColorCode.ToHex(c);
        }
        finally
        {
            _sync = false;
        }
    }

    private void OnRgbTextChanged(int i)
    {
        if (_sync) return;
        if (!int.TryParse(_rgb[i].Text.Trim(), out int value) || value < 0 || value > 255) return;
        Color cur = SelectedColor;
        int r = i == 0 ? value : cur.R;
        int g = i == 1 ? value : cur.G;
        int b = i == 2 ? value : cur.B;
        int a = i == 3 ? value : _a;
        var (h, s, v) = ColorCode.ToHsv(Color.FromArgb(255, r, g, b));
        if (s > 0.0001f && v > 0.0001f) _h = h;
        _s = s;
        _v = v;
        _a = a;
        SyncFields();
    }

    private void OnHsvTextChanged(int i)
    {
        if (_sync) return;
        if (!int.TryParse(_hsv[i].Text.Trim(), out int value) || value < 0) return;
        switch (i)
        {
            case 0:
                if (value > 360) return;
                _h = value % 360;
                break;
            case 1:
                if (value > 255) return;
                _s = value / 255f;
                break;
            case 2:
                if (value > 255) return;
                _v = value / 255f;
                break;
            default:
                if (value > 255) return;
                _a = value;
                break;
        }
        SyncFields();
    }

    private void OnCodeTextChanged()
    {
        if (_sync) return;
        if (!ColorCode.TryParse(_code.Text, out Color c)) return;
        var (h, s, v) = ColorCode.ToHsv(c);
        if (s > 0.0001f && v > 0.0001f) _h = h;
        _s = s;
        _v = v;
        _a = c.A;
        SyncFields();
    }
}
