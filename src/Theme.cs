using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace AimCore;

// Monochrome "Arkion" look: near-black surfaces, thin grey outlines, white pill accents, wide-tracked display type.
static class Theme
{
    public static readonly Color Bg = Color.FromArgb(6, 6, 8);
    public static readonly Color TopBar = Color.FromArgb(10, 10, 12);
    public static readonly Color Surface = Color.FromArgb(15, 15, 18);
    public static readonly Color Control = Color.FromArgb(22, 22, 26);
    public static readonly Color ControlHover = Color.FromArgb(33, 33, 38);
    public static readonly Color ControlDown = Color.FromArgb(44, 44, 50);
    public static readonly Color Border = Color.FromArgb(40, 40, 46);
    public static readonly Color BorderHover = Color.FromArgb(84, 84, 94);
    public static readonly Color Text = Color.FromArgb(245, 245, 247);
    public static readonly Color Dim = Color.FromArgb(142, 142, 152);
    public static readonly Color Accent = Color.FromArgb(245, 245, 247);
    public static readonly Color AccentHover = Color.White;
    public static readonly Color AccentDown = Color.FromArgb(206, 206, 212);
    public static readonly Color AccentText = Color.FromArgb(8, 8, 10);
    public static readonly Color Danger = Color.FromArgb(255, 118, 118);
    public static readonly Color CenterGuide = Color.FromArgb(200, 80, 220, 120);

    private static readonly Lazy<string> DisplayFamily = new(() =>
    {
        using var fonts = new InstalledFontCollection();
        return fonts.Families.Any(f => f.Name == "Bahnschrift") ? "Bahnschrift" : "Segoe UI";
    });

    public static Font Display(float size, FontStyle style = FontStyle.Bold) => new(DisplayFamily.Value, size, style);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr hwnd, string appName, string idList);

    // Modern dark Explorer-style scrollbars for the remaining AutoScroll panels and list boxes.
    public static void ApplyModernScroll(Control root)
    {
        void Apply(Control c)
        {
            if ((c is ScrollableControl sc && sc.AutoScroll) || c is ListBox || c is ComboBox)
            {
                if (c.IsHandleCreated) SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
                else c.HandleCreated += (_, _) => SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
            }
            foreach (Control ch in c.Controls) Apply(ch);
        }
        Apply(root);
    }

    public static void Apply(Control root)
    {
        foreach (Control c in root.Controls)
        {
            switch (c)
            {
                case Button b:
                    StyleButton(b);
                    break;
                case TextBox tb:
                    tb.BackColor = Control;
                    tb.ForeColor = Text;
                    tb.BorderStyle = BorderStyle.None;
                    break;
                case ComboBox cb:
                    cb.FlatStyle = FlatStyle.Flat;
                    cb.BackColor = Control;
                    cb.ForeColor = Text;
                    break;
                case NumericUpDown n:
                    n.BackColor = Control;
                    n.ForeColor = Text;
                    n.BorderStyle = BorderStyle.None;
                    break;
                case ListBox lb:
                    lb.BackColor = Control;
                    lb.ForeColor = Text;
                    lb.BorderStyle = BorderStyle.None;
                    break;
                case CheckBox cb:
                    cb.BackColor = cb.Parent?.BackColor ?? Bg;
                    cb.ForeColor = Text;
                    break;
                case RadioButton rb:
                    rb.BackColor = rb.Parent?.BackColor ?? Bg;
                    rb.ForeColor = Text;
                    break;
            }
            Apply(c);
        }
    }

    public static void StyleButton(Button b)
    {
        b.Cursor = Cursors.Hand;
        b.UseVisualStyleBackColor = false;
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        var fb = b as FlatButton;
        if (b.Tag is Color col)
        {
            b.BackColor = col;
            b.ForeColor = Text;
            if (fb != null) { fb.HoverColor = Color.Empty; fb.DownColor = Color.Empty; }
        }
        else if (b.Tag as string == "accent")
        {
            b.BackColor = Accent;
            b.ForeColor = AccentText;
            if (fb != null) { fb.HoverColor = AccentHover; fb.DownColor = AccentDown; }
        }
        else if (b.Tag as string == "nav")
        {
            b.BackColor = TopBar;
            b.ForeColor = Dim;
            if (fb != null) { fb.HoverColor = Control; fb.DownColor = ControlHover; }
        }
        else
        {
            b.BackColor = Control;
            b.ForeColor = Text;
            if (fb != null) { fb.HoverColor = ControlHover; fb.DownColor = ControlDown; }
        }
    }

    public static GraphicsPath RoundRect(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        if (radius <= 0) { p.AddRectangle(r); return p; }
        int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static Color Blend(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)Math.Round(a.A + (b.A - a.A) * t),
            (int)Math.Round(a.R + (b.R - a.R) * t),
            (int)Math.Round(a.G + (b.G - a.G) * t),
            (int)Math.Round(a.B + (b.B - a.B) * t));
    }

    public static float EaseOut(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return 1f - (1f - t) * (1f - t) * (1f - t);
    }

    public static int MeasureSpaced(Graphics g, string text, Font font, int spacing)
    {
        int w = 0;
        foreach (char ch in text)
            w += TextRenderer.MeasureText(g, ch.ToString(), font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + spacing;
        return Math.Max(0, w - spacing);
    }

    public static void DrawSpaced(Graphics g, string text, Font font, Color color, int x, int y, int spacing)
    {
        int cx = x;
        foreach (char ch in text)
        {
            string s = ch.ToString();
            TextRenderer.DrawText(g, s, font, new Point(cx, y), color, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            cx += TextRenderer.MeasureText(g, s, font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + spacing;
        }
    }
}

// owner-drawn because dark mode draws a 1px outline around stock flat buttons; hover fades smoothly
sealed class FlatButton : Button
{
    public int Radius = 10;
    public Color HoverColor = Color.Empty;
    public Color DownColor = Color.Empty;
    public bool Selected;
    public bool ShowBorder = true;
    public bool Pill;
    public ContentAlignment ContentAlign = ContentAlignment.MiddleCenter;
    public Padding TextPadding = Padding.Empty;
    private bool _down;
    private bool _hoverTarget;
    private float _hoverAmount;
    private System.Windows.Forms.Timer _anim;

    public FlatButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Control;
        ForeColor = Theme.Text;
    }

    protected override void OnMouseEnter(EventArgs e) { _hoverTarget = true; StartAnim(); Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hoverTarget = false; _down = false; StartAnim(); Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { if (!Enabled) { _hoverTarget = false; _down = false; } Invalidate(); base.OnEnabledChanged(e); }

    private void StartAnim()
    {
        if (_anim == null)
        {
            _anim = new System.Windows.Forms.Timer { Interval = 15 };
            _anim.Tick += (_, _) => TickAnim();
        }
        if (!_anim.Enabled) _anim.Start();
    }

    private void TickAnim()
    {
        float target = _hoverTarget ? 1f : 0f;
        float step = 0.18f;
        if (_hoverAmount < target) _hoverAmount = Math.Min(target, _hoverAmount + step);
        else if (_hoverAmount > target) _hoverAmount = Math.Max(target, _hoverAmount - step);
        if (Math.Abs(_hoverAmount - target) < 0.001f)
        {
            _hoverAmount = target;
            _anim?.Stop();
        }
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _anim?.Stop();
            _anim?.Dispose();
        }
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.RoundRect(rect, Pill ? Height / 2 : Math.Min(Radius, Math.Min(Width, Height) / 2));
        bool accent = Selected || Tag as string == "accent";
        bool active = Enabled;
        float hoverT = Theme.EaseOut(_hoverAmount);
        Color normal = !active && accent ? Theme.Control : accent ? Theme.Accent : BackColor;
        Color hover = !active ? normal : accent ? Theme.AccentHover : HoverColor.IsEmpty ? ControlPaint.Light(BackColor, 0.22f) : HoverColor;
        Color down = !active ? normal : accent ? Theme.AccentDown : DownColor.IsEmpty ? ControlPaint.Dark(BackColor, 0.08f) : DownColor;
        Color fillColor = _down ? down : Theme.Blend(normal, hover, hoverT);
        using var fill = new SolidBrush(fillColor);
        g.FillPath(fill, path);
        bool swatch = Tag is Color;
        if (ShowBorder && (!accent || !active))
        {
            Color border = !active ? Color.FromArgb(28, 28, 32)
                : swatch ? Theme.Blend(Color.FromArgb(90, 255, 255, 255), Color.White, hoverT)
                : Theme.Blend(Theme.Border, Theme.BorderHover, hoverT);
            using var pen = new Pen(border, 1f);
            g.DrawPath(pen, path);
        }
        if (Focused && ShowFocusCues && active && !accent)
        {
            using var pen = new Pen(Color.FromArgb(140, 255, 255, 255), 1f);
            g.DrawPath(pen, path);
        }
        var textColor = accent && active ? Theme.AccentText : active ? ForeColor : Theme.Dim;
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        if (ContentAlign == ContentAlignment.MiddleLeft) flags |= TextFormatFlags.Left;
        else if (ContentAlign == ContentAlignment.MiddleRight) flags |= TextFormatFlags.Right;
        else flags |= TextFormatFlags.HorizontalCenter;
        var textRect = new Rectangle(TextPadding.Left, TextPadding.Top,
            Math.Max(0, Width - TextPadding.Horizontal), Math.Max(0, Height - TextPadding.Vertical));
        TextRenderer.DrawText(g, Text, Font, textRect, textColor, flags);
    }
}

// Rounded input background: border is painted by the shell, the borderless text box inside shares its fill.
class InputShell : Panel
{
    public int Radius = 10;
    public bool Pill;
    public bool ShowBorder = true;
    public Color Fill = Theme.Control;

    public InputShell()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.RoundRect(rect, Pill ? Height / 2 : Radius);
        using var fill = new SolidBrush(Fill);
        g.FillPath(fill, path);
        if (ShowBorder)
        {
            using var pen = new Pen(Theme.Border, 1f);
            g.DrawPath(pen, path);
        }
    }
}

sealed class FlatCheck : CheckBox
{
    private bool _hover;

    public FlatCheck()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = true;
        Cursor = Cursors.Hand;
        ForeColor = Theme.Text;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var ts = TextRenderer.MeasureText(Text ?? "", Font);
        return new Size(16 + 7 + ts.Width + 2, Math.Max(22, ts.Height + 4));
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int box = 16;
        var r = new Rectangle(1, (Height - box) / 2, box - 1, box - 1);
        using var path = Theme.RoundRect(r, 5);
        if (Checked)
        {
            using var fill = new SolidBrush(Enabled ? Theme.Accent : Theme.BorderHover);
            g.FillPath(fill, path);
            using var pen = new Pen(Theme.AccentText, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, new[]
            {
                new Point(r.X + 4, r.Y + 8),
                new Point(r.X + 7, r.Y + 11),
                new Point(r.X + 12, r.Y + 5)
            });
        }
        else
        {
            using var pen = new Pen(_hover && Enabled ? Theme.Text : Theme.BorderHover, 1.2f);
            g.DrawPath(pen, path);
        }
        var textRect = new Rectangle(box + 7, 0, Math.Max(0, Width - box - 7), Height);
        TextRenderer.DrawText(g, Text, Font, textRect, Enabled ? ForeColor : Theme.Dim,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

sealed class FlatRadio : RadioButton
{
    private bool _hover;

    public FlatRadio()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = true;
        Cursor = Cursors.Hand;
        ForeColor = Theme.Text;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var ts = TextRenderer.MeasureText(Text ?? "", Font);
        return new Size(16 + 7 + ts.Width + 2, Math.Max(22, ts.Height + 4));
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int box = 16;
        var r = new Rectangle(1, (Height - box) / 2, box - 1, box - 1);
        if (Checked)
        {
            using var fill = new SolidBrush(Enabled ? Theme.Accent : Theme.BorderHover);
            g.FillEllipse(fill, r);
            using var dot = new SolidBrush(Theme.AccentText);
            g.FillEllipse(dot, r.X + 5, r.Y + 5, r.Width - 10, r.Height - 10);
        }
        else
        {
            using var pen = new Pen(_hover && Enabled ? Theme.Text : Theme.BorderHover, 1.2f);
            g.DrawEllipse(pen, r);
        }
        var textRect = new Rectangle(box + 7, 0, Math.Max(0, Width - box - 7), Height);
        TextRenderer.DrawText(g, Text, Font, textRect, Enabled ? ForeColor : Theme.Dim,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

// Wide-tracked wordmark ("ARKION"-style) used in the sidebar, About page and language dialog.
sealed class BrandMark : Control
{
    public string Title = "AIMCORE";
    public string Subtitle = "CROSSHAIR OVERLAY";
    public float TitleSize = 17f;
    public bool Centered;

    public BrandMark()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        using var titleFont = Theme.Display(TitleSize, FontStyle.Bold);
        using var subFont = Theme.Display(6.5f, FontStyle.Bold);
        int tw = Theme.MeasureSpaced(g, Title, titleFont, 3);
        int sw = Theme.MeasureSpaced(g, Subtitle, subFont, 2);
        int x = Centered ? (Width - tw) / 2 : 0;
        int sx = Centered ? (Width - sw) / 2 : 0;
        Theme.DrawSpaced(g, Title, titleFont, Theme.Text, x, 2, 3);
        Theme.DrawSpaced(g, Subtitle, subFont, Theme.Dim, sx, (int)Math.Ceiling(titleFont.GetHeight(g)) + 8, 2);
    }
}

sealed class CardBox : GroupBox
{
    public CardBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
        Margin = new Padding(0, 0, 0, 12);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.RoundRect(rect, 14);
        using var fill = new SolidBrush(Theme.Surface);
        g.FillPath(fill, path);
        using var border = new Pen(Theme.Border, 1f);
        g.DrawPath(border, path);
        using var font = Theme.Display(Font.Size + 1f, FontStyle.Bold);
        TextRenderer.DrawText(g, Text, font, new Rectangle(16, 10, Math.Max(0, Width - 32), 20), Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}
