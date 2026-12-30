using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace AimCore;

sealed class ComboItems
{
    private readonly AimCombo _owner;
    public ComboItems(AimCombo owner) { _owner = owner; }
    public int Count => _owner.ItemCount;
    public void Add(object item) => _owner.AddItem(item?.ToString() ?? "");
    public void AddRange(object[] items) { if (items != null) foreach (var i in items) _owner.AddItem(i?.ToString() ?? ""); }
    public void AddRange(IEnumerable<string> items) { if (items != null) foreach (var i in items) _owner.AddItem(i ?? ""); }
    public void Clear() => _owner.ClearItems();
}

// Owner-drawn dark dropdown with rounded border and a custom popup list (replaces the stock grey ComboBox chrome).
sealed class AimCombo : Control
{
    private readonly List<string> _items = new();
    private int _selected = -1;
    private bool _hoverTarget;
    private float _hoverAmount;
    private System.Windows.Forms.Timer _anim;
    private bool _open;
    private AimComboPopup _popup;

    public ComboItems Items { get; }
    public event EventHandler SelectedIndexChanged;

    public AimCombo()
    {
        Items = new ComboItems(this);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Theme.Control;
        ForeColor = Theme.Text;
        Cursor = Cursors.Hand;
        TabStop = true;
        Height = 28;
        Width = 140;
    }

    internal int ItemCount => _items.Count;
    internal IReadOnlyList<string> RawItems => _items;
    internal void AddItem(string s) { _items.Add(s); Invalidate(); }
    internal void ClearItems() { _items.Clear(); _selected = -1; Invalidate(); }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selected;
        set
        {
            int v = _items.Count == 0 ? -1 : Math.Clamp(value, -1, _items.Count - 1);
            if (_selected == v) return;
            _selected = v;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public object SelectedItem => _selected >= 0 && _selected < _items.Count ? _items[_selected] : null;

    protected override void OnMouseEnter(EventArgs e) { _hoverTarget = true; StartAnim(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hoverTarget = false; StartAnim(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Enabled) { Focus(); OpenPopup(); }
        base.OnMouseDown(e);
    }
    protected override void OnEnabledChanged(EventArgs e) { if (!Enabled) { _hoverTarget = false; ClosePopup(); } Invalidate(); base.OnEnabledChanged(e); }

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
        float target = _hoverTarget && Enabled ? 1f : 0f;
        if (_hoverAmount < target) _hoverAmount = Math.Min(target, _hoverAmount + 0.18f);
        else if (_hoverAmount > target) _hoverAmount = Math.Max(target, _hoverAmount - 0.18f);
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
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override bool IsInputKey(Keys keyData)
        => keyData is Keys.Up or Keys.Down or Keys.Left or Keys.Right ? true : base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!Enabled) return;
        if (e.KeyCode is Keys.Down or Keys.Space or Keys.Enter)
        {
            OpenPopup();
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Up && _items.Count > 0)
        {
            SelectedIndex = _selected <= 0 ? _items.Count - 1 : _selected - 1;
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    internal void OpenPopup()
    {
        if (_open || !Enabled || _items.Count == 0) return;
        var form = FindForm();
        if (form == null) return;
        _open = true;
        Invalidate();
        _popup = new AimComboPopup(this);
        _popup.FormClosed += (_, _) => { _open = false; _popup = null; Invalidate(); };
        _popup.Show(form);
    }

    internal void SelectFromPopup(int index) => SelectedIndex = index;
    internal void ClosePopup() { if (_popup != null && !_popup.IsDisposed) _popup.Close(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.RoundRect(rect, 9);
        using (var fill = new SolidBrush(Enabled ? Theme.Control : Theme.Surface)) g.FillPath(fill, path);
        float hoverT = Theme.EaseOut(_hoverAmount);
        Color borderColor = _open ? Theme.BorderHover : Theme.Blend(Theme.Border, Theme.BorderHover, hoverT);
        using (var border = new Pen(borderColor, 1f)) g.DrawPath(border, path);
        string text = SelectedItem as string ?? "";
        TextRenderer.DrawText(g, text, Font, new Rectangle(12, 0, Math.Max(0, Width - 34), Height), Enabled ? ForeColor : Theme.Dim,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        float cx = Width - 15f, cy = Height / 2f;
        Color arrowColor = Enabled ? Theme.Blend(Theme.Dim, Theme.Text, hoverT) : Theme.Border;
        using var pen = new Pen(arrowColor, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(pen, new[]
        {
            new PointF(cx - 4f, cy - 2f), new PointF(cx, cy + 2.5f), new PointF(cx + 4f, cy - 2f)
        });
    }
}

sealed class AimComboPopup : Form
{
    private readonly PopupList _list;
    private readonly System.Windows.Forms.Timer _fade = new() { Interval = 15 };

    public AimComboPopup(AimCombo owner)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Theme.Border;
        Padding = new Padding(1);
        DoubleBuffered = true;
        Opacity = 0;
        var items = owner.RawItems.ToList();
        int visible = Math.Min(items.Count, 10);
        int height = visible * PopupList.ItemHeight + PopupList.Pad * 2 + 2;
        int width = Math.Max(owner.Width, 130);
        Point screen = owner.PointToScreen(Point.Empty);
        var wa = Screen.FromControl(owner).WorkingArea;
        int x = screen.X;
        if (x + width > wa.Right) x = wa.Right - width;
        int y = screen.Y + owner.Height + 4;
        if (y + height > wa.Bottom) y = Math.Max(wa.Top, screen.Y - height - 4);
        Bounds = new Rectangle(x, y, width, height);
        _list = new PopupList(items, owner.SelectedIndex) { Dock = DockStyle.Fill };
        _list.ItemPicked += i => { owner.SelectFromPopup(i); Close(); };
        Controls.Add(_list);
        Deactivate += (_, _) => Close();
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        _fade.Tick += (_, _) =>
        {
            Opacity = Math.Min(1, Opacity + 0.2);
            if (Opacity >= 1) _fade.Stop();
        };
        Shown += (_, _) => { _list.Focus(); _fade.Start(); };
        FormClosed += (_, _) => { _fade.Stop(); _fade.Dispose(); };
    }
}

sealed class PopupList : Control
{
    public const int ItemHeight = 30;
    public const int Pad = 5;
    private const int ScrollW = 6;

    private readonly List<string> _items;
    private readonly int _selected;
    private int _hover;
    private int _scroll;
    private bool _dragging;
    private int _dragGrab;
    private int _dragStart;

    public event Action<int> ItemPicked;

    public PopupList(List<string> items, int selected)
    {
        _items = items;
        _selected = selected;
        _hover = selected;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        BackColor = Theme.Surface;
    }

    private int ViewHeight => ClientSize.Height - Pad * 2;
    private int ContentHeight => _items.Count * ItemHeight;
    private int MaxScroll => Math.Max(0, ContentHeight - ViewHeight);
    private bool HasScroll => MaxScroll > 0;

    private Rectangle ScrollThumb()
    {
        int track = Math.Max(1, ViewHeight);
        int th = Math.Max(24, (int)((long)track * ViewHeight / Math.Max(1, ContentHeight)));
        int y = Pad + (MaxScroll > 0 ? (int)Math.Round((double)_scroll / MaxScroll * (track - th)) : 0);
        return new Rectangle(ClientSize.Width - Pad - ScrollW, y, ScrollW, th);
    }

    private int IndexAt(Point p)
    {
        if (p.X < Pad || p.X >= ClientSize.Width - Pad) return -1;
        if (HasScroll && p.X >= ClientSize.Width - Pad - ScrollW - 3) return -1;
        int y = p.Y - Pad + _scroll;
        if (y < 0) return -1;
        int idx = y / ItemHeight;
        return idx >= 0 && idx < _items.Count ? idx : -1;
    }

    private void EnsureVisible(int index)
    {
        int top = index * ItemHeight, bottom = top + ItemHeight;
        if (top < _scroll) _scroll = top;
        else if (bottom > _scroll + ViewHeight) _scroll = bottom - ViewHeight;
        _scroll = Math.Clamp(_scroll, 0, MaxScroll);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int textRight = HasScroll ? ScrollW + 4 : 0;
        for (int i = 0; i < _items.Count; i++)
        {
            int y = Pad - _scroll + i * ItemHeight;
            if (y + ItemHeight <= 0 || y >= ClientSize.Height) continue;
            var row = new Rectangle(Pad, y, Math.Max(10, ClientSize.Width - Pad * 2 - textRight), ItemHeight - 2);
            if (i == _hover)
            {
                using var path = Theme.RoundRect(row, 7);
                using var fill = new SolidBrush(i == _selected ? Theme.Accent : Theme.Control);
                g.FillPath(fill, path);
            }
            Color color = i == _hover ? (i == _selected ? Theme.AccentText : Theme.Text) : (i == _selected ? Theme.Text : Theme.Dim);
            TextRenderer.DrawText(g, _items[i], Font, new Rectangle(row.X + 10, row.Y, Math.Max(0, row.Width - 16), row.Height), color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        if (HasScroll)
        {
            using var thumbPath = Theme.RoundRect(ScrollThumb(), 3);
            using var thumb = new SolidBrush(Color.FromArgb(86, 86, 96));
            g.FillPath(thumb, thumbPath);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            int track = Math.Max(1, ViewHeight - ScrollThumb().Height);
            int y = Math.Clamp(e.Y - _dragGrab, Pad, Pad + track);
            _scroll = (int)Math.Round((double)(y - Pad) / track * MaxScroll);
            Invalidate();
            return;
        }
        int idx = IndexAt(e.Location);
        if (idx != _hover) { _hover = idx; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        if (HasScroll && ScrollThumb().Contains(e.Location))
        {
            _dragging = true;
            _dragGrab = e.Y - ScrollThumb().Top;
            _dragStart = _scroll;
            Capture = true;
            return;
        }
        int idx = IndexAt(e.Location);
        if (idx >= 0) ItemPicked?.Invoke(idx);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragging = false;
        Capture = false;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_dragging) return;
        _hover = -1;
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!HasScroll) return;
        _scroll = Math.Clamp(_scroll - (e.Delta / 120) * ItemHeight * 2, 0, MaxScroll);
        _hover = IndexAt(PointToClient(Cursor.Position));
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData)
        => keyData is Keys.Up or Keys.Down ? true : base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_items.Count == 0) return;
        if (e.KeyCode == Keys.Down) { _hover = Math.Min(_items.Count - 1, Math.Max(0, _hover) + 1); EnsureVisible(_hover); Invalidate(); e.Handled = true; }
        else if (e.KeyCode == Keys.Up) { _hover = Math.Max(0, (_hover < 0 ? _items.Count : _hover) - 1); EnsureVisible(_hover); Invalidate(); e.Handled = true; }
        else if (e.KeyCode == Keys.Enter && _hover >= 0 && _hover < _items.Count) { ItemPicked?.Invoke(_hover); e.Handled = true; }
    }
}
