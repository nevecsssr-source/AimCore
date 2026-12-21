using System.Drawing.Drawing2D;

namespace AimCore;

static class Theme
{
    public static readonly Color Bg = Color.FromArgb(26, 26, 30);
    public static readonly Color TopBar = Color.FromArgb(20, 20, 24);
    public static readonly Color Surface = Color.FromArgb(38, 38, 44);
    public static readonly Color Control = Color.FromArgb(46, 46, 54);
    public static readonly Color ControlHover = Color.FromArgb(60, 60, 70);
    public static readonly Color ControlDown = Color.FromArgb(72, 72, 84);
    public static readonly Color Text = Color.FromArgb(232, 232, 238);
    public static readonly Color Dim = Color.FromArgb(156, 156, 168);
    public static readonly Color Accent = Color.FromArgb(104, 96, 232);
    public static readonly Color AccentHover = Color.FromArgb(122, 114, 246);
    public static readonly Color AccentDown = Color.FromArgb(86, 79, 210);
    public static readonly Color CenterGuide = Color.FromArgb(200, 80, 220, 120);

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
                    lb.BackColor = Bg;
                    lb.ForeColor = Text;
                    lb.BorderStyle = BorderStyle.None;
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
            b.ForeColor = Color.White;
            if (fb != null) { fb.HoverColor = AccentHover; fb.DownColor = AccentDown; }
        }
        else if (b.Tag as string == "nav")
        {
            b.BackColor = TopBar;
            b.ForeColor = Dim;
            if (fb != null) { fb.HoverColor = Surface; fb.DownColor = Control; }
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
}

// owner-drawn because dark mode draws a 1px outline around stock flat buttons
sealed class FlatButton : Button
{
    public int Radius = 6;
    public Color HoverColor = Color.Empty;
    public Color DownColor = Color.Empty;
    public bool Selected;
    private bool _hover;
    private bool _down;

    public FlatButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Control;
        ForeColor = Theme.Text;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.RoundRect(rect, Math.Min(Radius, Math.Min(Width, Height) / 2));
        Color normal = Selected ? Theme.Accent : BackColor;
        Color hover = Selected ? Theme.AccentHover : HoverColor.IsEmpty ? ControlPaint.Light(BackColor, 0.22f) : HoverColor;
        Color down = Selected ? Theme.AccentDown : DownColor.IsEmpty ? ControlPaint.Dark(BackColor, 0.08f) : DownColor;
        using var fill = new SolidBrush(_down ? down : _hover ? hover : normal);
        g.FillPath(fill, path);
        if (Focused && ShowFocusCues && Enabled)
        {
            using var pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1f);
            g.DrawPath(pen, path);
        }
        var textColor = Selected ? Color.White : Enabled ? ForeColor : Theme.Dim;
        TextRenderer.DrawText(g, Text, Font, rect, textColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

sealed class CardBox : GroupBox
{
    public CardBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
        Margin = new Padding(0, 0, 0, 10);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        using var font = new Font(Font, FontStyle.Bold);
        TextRenderer.DrawText(g, Text, font, new Point(10, 6), Theme.Text);
    }
}
