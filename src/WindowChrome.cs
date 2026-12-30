using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace AimCore;

// Frameless window with a custom Arkion-style title strip (drag, double-click maximize, edge resize).
class BorderlessForm : Form
{
    private const int WM_NCHITTEST = 0x0084;
    private const int HTCLIENT = 1, HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;
    private const int CS_DROPSHADOW = 0x20000;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public bool Resizable = true;
    public bool FadeOnShow = true;
    private System.Windows.Forms.Timer _fade;

    public BorderlessForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (StartPosition is FormStartPosition.CenterParent or FormStartPosition.CenterScreen && WindowState == FormWindowState.Normal)
        {
            var wa = Screen.FromControl(this).WorkingArea;
            if (Width > wa.Width) Width = wa.Width;
            if (Height > wa.Height) Height = wa.Height;
        }
        if (FadeOnShow) Opacity = 0;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!FadeOnShow || Opacity >= 1) return;
        _fade = new System.Windows.Forms.Timer { Interval = 15 };
        _fade.Tick += (_, _) =>
        {
            Opacity = Math.Min(1, Opacity + 0.12);
            if (Opacity >= 1)
            {
                _fade?.Stop();
                _fade?.Dispose();
                _fade = null;
            }
        };
        _fade.Start();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _fade?.Stop();
        _fade?.Dispose();
        _fade = null;
        base.OnFormClosed(e);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= CS_DROPSHADOW;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int round = 2;
            DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
        }
        catch
        {
            // Old Windows without DWM corner preferences: square corners are fine.
        }
    }

    public void UpdateMaximizedBounds()
    {
        MaximizedBounds = Screen.FromControl(this).WorkingArea;
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (!Resizable || m.Msg != WM_NCHITTEST || (int)m.Result != HTCLIENT || WindowState != FormWindowState.Normal) return;
        long lp = (long)m.LParam;
        var screen = new Point(unchecked((short)(lp & 0xFFFF)), unchecked((short)((lp >> 16) & 0xFFFF)));
        var p = PointToClient(screen);
        int edge = 6;
        bool left = p.X < edge, right = p.X >= ClientSize.Width - edge, top = p.Y < edge, bottom = p.Y >= ClientSize.Height - edge;
        if (left && top) m.Result = (IntPtr)HTTOPLEFT;
        else if (right && top) m.Result = (IntPtr)HTTOPRIGHT;
        else if (left && bottom) m.Result = (IntPtr)HTBOTTOMLEFT;
        else if (right && bottom) m.Result = (IntPtr)HTBOTTOMRIGHT;
        else if (left) m.Result = (IntPtr)HTLEFT;
        else if (right) m.Result = (IntPtr)HTRIGHT;
        else if (top) m.Result = (IntPtr)HTTOP;
        else if (bottom) m.Result = (IntPtr)HTBOTTOM;
    }
}

static class WindowChrome
{
    // Wraps existing form controls into a content panel and adds a custom title bar above them.
    public static TitleBar Attach(BorderlessForm form, string title, bool minimize = true, bool maximize = true, bool close = true, bool pill = false)
    {
        var titleBar = new TitleBar { Title = title, ShowMinimize = minimize, ShowMaximize = maximize, ShowClose = close, Pill = pill };
        var content = new Panel { Dock = DockStyle.Fill, BackColor = form.BackColor };
        var existing = form.Controls.Cast<Control>().ToArray();
        form.SuspendLayout();
        form.Controls.Clear();
        form.Controls.Add(content);
        foreach (var c in existing) content.Controls.Add(c);
        form.Controls.Add(titleBar);
        if (form.MinimumSize != Size.Empty)
            form.MinimumSize = new Size(form.MinimumSize.Width, form.MinimumSize.Height + titleBar.Height);
        form.ClientSize = new Size(form.ClientSize.Width, form.ClientSize.Height + titleBar.Height);
        form.ResumeLayout();
        return titleBar;
    }
}

sealed class WindowButton : Control
{
    public enum Kind { Minimize, Maximize, Restore, Close }
    public Kind ButtonKind;
    public Action Activated;
    private bool _hover;
    private bool _down;
    private bool _hoverTarget;
    private float _hoverAmount;
    private System.Windows.Forms.Timer _anim;

    public WindowButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
                 | ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, true);
        Cursor = Cursors.Hand;
        TabStop = false;
    }

    private void StartAnim()
    {
        if (_anim == null)
        {
            _anim = new System.Windows.Forms.Timer { Interval = 15 };
            _anim.Tick += (_, _) =>
            {
                float target = _hoverTarget ? 1f : 0f;
                if (_hoverAmount < target) _hoverAmount = Math.Min(target, _hoverAmount + 0.2f);
                else if (_hoverAmount > target) _hoverAmount = Math.Max(target, _hoverAmount - 0.2f);
                if (Math.Abs(_hoverAmount - target) < 0.001f) { _hoverAmount = target; _anim?.Stop(); }
                Invalidate();
            };
        }
        if (!_anim.Enabled) _anim.Start();
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; _hoverTarget = true; StartAnim(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; _hoverTarget = false; StartAnim(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; _hoverTarget = true; StartAnim(); Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        bool fire = _down && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location);
        _down = false;
        _hoverTarget = _hover;
        StartAnim();
        base.OnMouseUp(e);
        if (fire) Activated?.Invoke();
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
        g.Clear(Parent?.BackColor ?? Theme.TopBar);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool close = ButtonKind == Kind.Close;
        float t = Theme.EaseOut(_hoverAmount);
        if (t > 0.01f)
        {
            var r = new Rectangle((Width - 30) / 2, (Height - 28) / 2, 30, 28);
            using var path = Theme.RoundRect(r, 8);
            Color fillColor = close
                ? Theme.Blend(Theme.TopBar, _down ? Theme.AccentDown : Theme.Accent, t)
                : Theme.Blend(Theme.TopBar, _down ? Theme.ControlHover : Theme.Control, t);
            using var fill = new SolidBrush(fillColor);
            g.FillPath(fill, path);
        }
        Color ink = close ? Theme.Blend(Theme.Dim, Theme.AccentText, t) : Theme.Blend(Theme.Dim, Theme.Text, t);
        float cx = Width / 2f, cy = Height / 2f;
        using var pen = new Pen(ink, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        switch (ButtonKind)
        {
            case Kind.Minimize:
                g.DrawLine(pen, cx - 5, cy, cx + 5, cy);
                break;
            case Kind.Maximize:
                g.DrawRectangle(pen, cx - 4.5f, cy - 4.5f, 9f, 9f);
                break;
            case Kind.Restore:
                g.DrawRectangle(pen, cx - 5.5f, cy - 2.5f, 8f, 8f);
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 2.5f, cy - 4.5f), new PointF(cx + 4.5f, cy - 4.5f), new PointF(cx + 4.5f, cy + 2.5f)
                });
                break;
            default:
                g.DrawLine(pen, cx - 4.5f, cy - 4.5f, cx + 4.5f, cy + 4.5f);
                g.DrawLine(pen, cx + 4.5f, cy - 4.5f, cx - 4.5f, cy + 4.5f);
                break;
        }
    }
}

sealed class TitleBar : Control
{
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int HTCAPTION = 2;

    public bool ShowMinimize = true;
    public bool ShowMaximize = true;
    public bool ShowClose = true;
    public bool Pill;
    private string _title = "";
    private readonly WindowButton _min, _max, _close;
    private Form _form;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Title
    {
        get => _title;
        set { _title = value ?? ""; Invalidate(); }
    }

    public TitleBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
                 | ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, true);
        Height = 40;
        Dock = DockStyle.Top;
        BackColor = Theme.TopBar;
        _min = new WindowButton { ButtonKind = WindowButton.Kind.Minimize, Size = new Size(40, 40), Visible = ShowMinimize };
        _max = new WindowButton { ButtonKind = WindowButton.Kind.Maximize, Size = new Size(40, 40), Visible = ShowMaximize };
        _close = new WindowButton { ButtonKind = WindowButton.Kind.Close, Size = new Size(40, 40), Visible = ShowClose };
        _min.Activated = () => { if (_form != null) _form.WindowState = FormWindowState.Minimized; };
        _max.Activated = ToggleMaximize;
        _close.Activated = () => _form?.Close();
        Controls.Add(_min);
        Controls.Add(_max);
        Controls.Add(_close);
        MouseDown += OnDrag;
        MouseDoubleClick += (_, _) => { if (ShowMaximize) ToggleMaximize(); };
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        if (_form != null) _form.Resize -= OnFormResize;
        _form = FindForm();
        if (_form != null) _form.Resize += OnFormResize;
        SyncState();
    }

    private void OnFormResize(object sender, EventArgs e) => SyncState();

    public void SyncState()
    {
        if (_max == null) return;
        bool maximized = _form != null && _form.WindowState == FormWindowState.Maximized;
        _min.Visible = ShowMinimize;
        _max.Visible = ShowMaximize;
        _close.Visible = ShowClose;
        _max.ButtonKind = maximized ? WindowButton.Kind.Restore : WindowButton.Kind.Maximize;
        _max.Invalidate();
        PerformLayout();
    }

    private void ToggleMaximize()
    {
        if (_form is not BorderlessForm bf) return;
        if (bf.WindowState == FormWindowState.Maximized)
        {
            bf.WindowState = FormWindowState.Normal;
        }
        else
        {
            bf.UpdateMaximizedBounds();
            bf.WindowState = FormWindowState.Maximized;
        }
        SyncState();
    }

    private void OnDrag(object sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || _form == null) return;
        if (_form.WindowState == FormWindowState.Maximized)
        {
            double ratio = Width > 0 ? e.X / (double)Width : 0.5;
            _form.WindowState = FormWindowState.Normal;
            int newX = Cursor.Position.X - (int)(ratio * _form.Width);
            int newY = Cursor.Position.Y - e.Y;
            _form.Location = new Point(newX, newY);
        }
        ReleaseCapture();
        SendMessage(_form.Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_min == null || _max == null || _close == null) return;
        int x = Width - 4;
        if (ShowClose) { x -= 40; _close.SetBounds(x, 0, 40, 40); }
        if (ShowMaximize) { x -= 40; _max.SetBounds(x, 0, 40, 40); }
        if (ShowMinimize) { x -= 40; _min.SetBounds(x, 0, 40, 40); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var line = new Pen(Color.FromArgb(20, 20, 24), 1f))
            g.DrawLine(line, 0, Height - 1, Width, Height - 1);
        if (string.IsNullOrEmpty(Title)) return;
        if (Pill)
        {
            using var font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
            var size = TextRenderer.MeasureText(g, Title, font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            var rect = new Rectangle(12, (Height - 22) / 2, size.Width + 26, 22);
            using var path = Theme.RoundRect(rect, 11);
            using var fill = new SolidBrush(Theme.Control);
            g.FillPath(fill, path);
            using var border = new Pen(Theme.Border, 1f);
            g.DrawPath(border, path);
            using var dot = new SolidBrush(Theme.Text);
            g.FillEllipse(dot, rect.X + 8, rect.Y + 8, 5, 5);
            TextRenderer.DrawText(g, Title, font, new Rectangle(rect.X + 18, rect.Y, rect.Width - 20, rect.Height), Theme.Dim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
        else
        {
            using var font = new Font("Segoe UI Semibold", 9f);
            TextRenderer.DrawText(g, Title, font, new Rectangle(16, 0, Math.Max(0, Width - 140), Height), Theme.Dim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}
