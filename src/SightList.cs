using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace AimCore;

// Owner-painted library grid: rounded cards, hover state, thin custom scrollbar and an empty-state hint.
sealed class SightList : Control
{
    public const int ScrollbarWidth = 8;
    private const int MinCell = 92;
    private const int CellHeight = 102;
    private const int CardInset = 6;

    private readonly List<SightInfo> _items = new();
    private Dictionary<string, Bitmap> _images = new();
    private int _selected = -1;
    private int _hover = -1;
    private int _hoverAnimIndex = -1;
    private float _hoverAmount;
    private float _selProgress = 1f;
    private readonly System.Windows.Forms.Timer _fx = new() { Interval = 15 };
    private int _scroll;
    private bool _dragging;
    private int _dragGrab;

    public string EmptyText = "";
    public event EventHandler SelectedIndexChanged;

    public SightList()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Theme.Bg;
        TabStop = true;
        _fx.Tick += (_, _) => TickFx();
    }

    private void StartFx()
    {
        if (!_fx.Enabled) _fx.Start();
    }

    private void TickFx()
    {
        bool active = false;
        if (_hover == -1)
        {
            if (_hoverAmount > 0f)
            {
                _hoverAmount = Math.Max(0f, _hoverAmount - 0.16f);
                active = true;
            }
            else
            {
                _hoverAnimIndex = -1;
            }
        }
        else if (_hoverAnimIndex == _hover && _hoverAmount < 1f)
        {
            _hoverAmount = Math.Min(1f, _hoverAmount + 0.18f);
            active = true;
        }
        if (_selProgress < 1f)
        {
            _selProgress = Math.Min(1f, _selProgress + 0.16f);
            active = true;
        }
        if (!active) _fx.Stop();
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _fx.Stop();
            _fx.Dispose();
        }
        base.Dispose(disposing);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Dictionary<string, Bitmap> Images
    {
        get => _images;
        set { _images = value ?? new Dictionary<string, Bitmap>(); Invalidate(); }
    }

    public int Count => _items.Count;
    public IReadOnlyList<SightInfo> Items => _items;
    public SightInfo SelectedItem => _selected >= 0 && _selected < _items.Count ? _items[_selected] : null;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selected;
        set
        {
            if (value < -1) value = -1;
            if (value >= _items.Count) value = -1;
            if (_selected == value) return;
            _selected = value;
            _selProgress = 0f;
            StartFx();
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SetItems(IReadOnlyList<SightInfo> items, string emptyText)
    {
        _items.Clear();
        _items.AddRange(items);
        EmptyText = emptyText ?? "";
        _selected = -1;
        _hover = -1;
        _scroll = 0;
        Invalidate();
    }

    private int RowWidth => Math.Max(1, ClientSize.Width - ScrollbarWidth);
    private int Columns => Math.Max(1, RowWidth / MinCell);
    private int CellWidth => Math.Max(1, RowWidth / Columns);
    private int RowCount => _items.Count == 0 ? 0 : (_items.Count + Columns - 1) / Columns;
    private int TotalHeight => RowCount * CellHeight;
    private int MaxScroll => Math.Max(0, TotalHeight - ClientSize.Height);

    private Rectangle TileRect(int index)
    {
        int cols = Columns, cw = CellWidth;
        int row = index / cols, col = index % cols;
        return new Rectangle(col * cw + CardInset, row * CellHeight + CardInset - _scroll, cw - CardInset * 2, CellHeight - CardInset * 2);
    }

    private int ItemIndexAt(Point p)
    {
        if (_items.Count == 0 || p.X < 0 || p.X >= RowWidth || p.Y < 0 || p.Y >= ClientSize.Height) return -1;
        int cols = Columns, cw = CellWidth;
        int col = p.X / cw;
        if (col >= cols) return -1;
        int y = p.Y + _scroll;
        int row = y / CellHeight;
        int idx = row * cols + col;
        return idx >= 0 && idx < _items.Count ? idx : -1;
    }

    private Rectangle ScrollThumb()
    {
        int track = Math.Max(1, ClientSize.Height);
        int th = TotalHeight <= 0 ? ClientSize.Height : Math.Max(28, (int)((long)track * ClientSize.Height / Math.Max(1, TotalHeight)));
        int y = MaxScroll > 0 ? (int)Math.Round((double)_scroll / MaxScroll * (track - th)) : 0;
        return new Rectangle(ClientSize.Width - ScrollbarWidth + 1, y, ScrollbarWidth - 2, th);
    }

    private void ScrollTo(int value)
    {
        value = Math.Clamp(value, 0, MaxScroll);
        if (_scroll == value) return;
        _scroll = value;
        _hover = -1;
        Invalidate();
    }

    public void EnsureVisible(int index)
    {
        if (index < 0 || index >= _items.Count) return;
        int row = index / Columns;
        int top = row * CellHeight, bottom = top + CellHeight;
        int s = _scroll;
        if (top < s) s = top;
        if (bottom > s + ClientSize.Height) s = bottom - ClientSize.Height;
        s = Math.Clamp(s, 0, MaxScroll);
        if (s != _scroll) { _scroll = s; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        if (_items.Count == 0)
        {
            if (!string.IsNullOrEmpty(EmptyText))
                TextRenderer.DrawText(g, EmptyText, Font, new Rectangle(12, 12, Math.Max(0, Width - 24), Math.Max(0, Height - 24)), Theme.Dim,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return;
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var clip = e.ClipRectangle;
        int firstRow = Math.Max(0, (_scroll + clip.Top) / CellHeight);
        int lastRow = Math.Min(RowCount - 1, (_scroll + clip.Bottom) / CellHeight);
        for (int i = firstRow * Columns; i < _items.Count && i / Columns <= lastRow; i++)
        {
            var r = TileRect(i);
            if (r.IntersectsWith(clip)) DrawTile(g, i, r);
        }
        if (MaxScroll > 0)
        {
            using var thumbPath = Theme.RoundRect(ScrollThumb(), 3);
            using var thumb = new SolidBrush(Color.FromArgb(72, 72, 82));
            g.FillPath(thumb, thumbPath);
        }
        g.SmoothingMode = SmoothingMode.None;
    }

    private void DrawTile(Graphics g, int index, Rectangle r)
    {
        if (r.Bottom < 0 || r.Y > ClientSize.Height) return;
        bool selected = index == _selected;
        float hoverT = index == _hoverAnimIndex ? Theme.EaseOut(_hoverAmount) : 0f;
        float selT = selected ? Theme.EaseOut(_selProgress) : 0f;
        using var path = Theme.RoundRect(r, 14);
        if (selected)
        {
            using var fill = new SolidBrush(Color.FromArgb((int)(24 * selT), 255, 255, 255));
            g.FillPath(fill, path);
        }
        else if (hoverT > 0f)
        {
            using var fill = new SolidBrush(Color.FromArgb((int)(12 * hoverT), 255, 255, 255));
            g.FillPath(fill, path);
        }
        Color borderColor = selected
            ? Theme.Blend(Color.FromArgb(120, 255, 255, 255), Color.FromArgb(225, 255, 255, 255), selT)
            : Theme.Blend(Theme.Border, Theme.BorderHover, hoverT);
        using (var border = new Pen(borderColor, 1f)) g.DrawPath(border, path);
        var s = _items[index];
        if (_images.TryGetValue(s.PngPath, out var img))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(img, r.X + (r.Width - img.Width) / 2, r.Y + 8, img.Width, img.Height);
        }
        string label = (s.Settings.Favorite ? "★ " : "") + s.Name;
        TextRenderer.DrawText(g, label, Font, new Rectangle(r.X + 6, r.Bottom - 22, Math.Max(0, r.Width - 12), 16),
            selected ? Theme.Text : Theme.Dim,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        _scroll = Math.Clamp(_scroll, 0, MaxScroll);
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        if (MaxScroll > 0 && e.X >= ClientSize.Width - ScrollbarWidth)
        {
            var tr = ScrollThumb();
            if (tr.Contains(e.Location))
            {
                _dragging = true;
                _dragGrab = e.Y - tr.Top;
                Capture = true;
            }
            else
            {
                ScrollTo(_scroll + (e.Y < tr.Top ? -1 : 1) * Math.Max(48, ClientSize.Height - 40));
            }
            return;
        }
        int idx = ItemIndexAt(e.Location);
        if (idx >= 0) SelectedIndex = idx;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            int track = ClientSize.Height - ScrollThumb().Height;
            if (track <= 0) return;
            int y = Math.Clamp(e.Y - _dragGrab, 0, track);
            ScrollTo((int)Math.Round((double)y / track * MaxScroll));
            return;
        }
        int idx = ItemIndexAt(e.Location);
        if (idx == _hover) return;
        _hover = idx;
        if (idx >= 0)
        {
            _hoverAnimIndex = idx;
            _hoverAmount = 0f;
        }
        Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
        StartFx();
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover == -1) return;
        _hover = -1;
        Cursor = Cursors.Default;
        StartFx();
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_dragging) return;
        _dragging = false;
        Capture = false;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        ScrollTo(_scroll - (e.Delta / 120) * CellHeight);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Up: case Keys.Down: case Keys.Left: case Keys.Right:
            case Keys.PageUp: case Keys.PageDown: case Keys.Home: case Keys.End:
                return true;
        }
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_items.Count == 0) return;
        int cols = Columns;
        int page = Math.Max(CellHeight, ClientSize.Height - CellHeight);
        switch (e.KeyCode)
        {
            case Keys.Left:
                SelectedIndex = _selected < 0 ? 0 : Math.Max(0, _selected - 1);
                e.Handled = true;
                break;
            case Keys.Right:
                SelectedIndex = _selected < 0 ? 0 : Math.Min(_items.Count - 1, _selected + 1);
                e.Handled = true;
                break;
            case Keys.Up:
                SelectedIndex = _selected < 0 ? 0 : Math.Max(0, _selected - cols);
                e.Handled = true;
                break;
            case Keys.Down:
                SelectedIndex = _selected < 0 ? 0 : Math.Min(_items.Count - 1, _selected + cols);
                e.Handled = true;
                break;
            case Keys.PageUp:
                ScrollTo(_scroll - page);
                e.Handled = true;
                break;
            case Keys.PageDown:
                ScrollTo(_scroll + page);
                e.Handled = true;
                break;
            case Keys.Home:
                ScrollTo(0);
                SelectedIndex = 0;
                e.Handled = true;
                break;
            case Keys.End:
                ScrollTo(MaxScroll);
                SelectedIndex = _items.Count - 1;
                e.Handled = true;
                break;
        }
        if (e.Handled && _selected >= 0) EnsureVisible(_selected);
    }
}
