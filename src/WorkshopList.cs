using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace AimCore;

// owner-painted double-buffered tile grid: rows animate height while the action panel slides out
sealed class WorkshopList : Control
{
    public const int ThumbSize = 192;
    public const int ScrollbarWidth = 10;
    private const int TileGap = 8;
    private const int TitleStrip = 20;
    private const int MinCols = 5;
    private const int MaxCols = 8;

    private static readonly Color RowBack = Theme.Surface;
    private static readonly Color SelectedBack = Color.FromArgb(52, 48, 110);
    private static readonly Color LineCol = Color.FromArgb(48, 48, 56);
    private static readonly Color ThumbBack = Color.FromArgb(28, 28, 34);

    private readonly List<WorkshopItem> _items = new();
    private int _selected = -1;
    private int _hover = -1;
    private int _scroll;
    private int _expandedIndex = -1;
    private int _expandedExtra;
    private bool _dragging;
    private int _dragGrab;

    public Dictionary<string, Bitmap> Images;
    public HashSet<string> Library = new();
    public event EventHandler SelectedIndexChanged;

    public WorkshopList()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardDoubleClick, true);
        BackColor = RowBack;
        TabStop = true;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Count => _items.Count;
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
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public WorkshopItem SelectedItem => _selected >= 0 && _selected < _items.Count ? _items[_selected] : null;

    public void SetItems(IReadOnlyList<WorkshopItem> items)
    {
        _items.Clear();
        _items.AddRange(items);
        _selected = -1;
        _hover = -1;
        _scroll = 0;
        _expandedIndex = -1;
        _expandedExtra = 0;
        Invalidate();
    }

    public void SetExpanded(int index, int extra)
    {
        if (extra < 0) extra = 0;
        if (index < 0 || index >= _items.Count) { index = -1; extra = 0; }
        if (_expandedIndex == index && _expandedExtra == extra) return;
        _expandedIndex = index;
        _expandedExtra = extra;
        ClampScroll();
        Invalidate();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int RowWidth => Math.Max(1, ClientSize.Width - ScrollbarWidth);

    // 5..8 квадратов в ряд в зависимости от ширины
    private int Columns => Math.Clamp(RowWidth / 130, MinCols, MaxCols);

    private int CellSize => Math.Max(1, RowWidth / Columns);

    private int RowHeight => CellSize;

    private int RowCount => _items.Count == 0 ? 0 : (_items.Count + Columns - 1) / Columns;

    private int ExpandedRow => _expandedIndex >= 0 && _expandedIndex < _items.Count ? _expandedIndex / Columns : -1;

    private int RowContentTop(int row)
    {
        int expRow = ExpandedRow;
        int y = 0;
        for (int r = 0; r < row; r++) y += RowHeight + (r == expRow ? _expandedExtra : 0);
        return y;
    }

    private int RowTop(int row) => RowContentTop(row) - _scroll;

    public Rectangle GetTileRectangle(int index)
    {
        if (index < 0 || index >= _items.Count) return Rectangle.Empty;
        int cols = Columns, cell = CellSize;
        int row = index / cols, col = index % cols;
        int side = cell - TileGap;
        return new Rectangle(col * cell + TileGap / 2, RowTop(row) + TileGap / 2, side, side);
    }

    public void EnsureVisible(int index, int extraAfter)
    {
        if (index < 0 || index >= _items.Count) return;
        int row = index / Columns;
        int top = RowContentTop(row);
        int h = RowHeight + extraAfter;
        int scroll = _scroll;
        if (top < scroll) scroll = top;
        if (top + h > scroll + ClientSize.Height) scroll = top + h - ClientSize.Height;
        scroll = Math.Clamp(scroll, 0, Math.Max(0, TotalHeight() + extraAfter - ClientSize.Height));
        if (scroll != _scroll) { _scroll = scroll; Invalidate(); }
    }

    private int TotalHeight() => RowCount * RowHeight + (ExpandedRow >= 0 ? _expandedExtra : 0);

    private int MaxScroll => Math.Max(0, TotalHeight() - ClientSize.Height);

    private void ClampScroll()
    {
        int max = MaxScroll;
        if (_scroll > max) _scroll = max;
        if (_scroll < 0) _scroll = 0;
    }

    private void ScrollTo(int value)
    {
        value = Math.Clamp(value, 0, MaxScroll);
        if (_scroll == value) return;
        _scroll = value;
        _hover = -1;
        Invalidate();
    }

    private int RowAtY(int y)
    {
        int rowCount = RowCount;
        int expRow = ExpandedRow;
        int top = -_scroll;
        for (int r = 0; r < rowCount; r++)
        {
            int h = RowHeight + (r == expRow ? _expandedExtra : 0);
            if (y >= top && y < top + h) return y < top + RowHeight ? r : -1;
            top += h;
        }
        return -1;
    }

    private int ItemIndexAt(Point p)
    {
        if (_items.Count == 0 || p.X < 0 || p.X >= RowWidth) return -1;
        int row = RowAtY(p.Y);
        if (row < 0) return -1;
        int col = p.X / CellSize;
        if (col >= Columns) return -1;
        int idx = row * Columns + col;
        return idx < _items.Count ? idx : -1;
    }

    private int ThumbHeight()
    {
        int total = TotalHeight();
        return total <= 0 ? ClientSize.Height : Math.Max(28, (int)((long)ClientSize.Height * ClientSize.Height / total));
    }

    private Rectangle ScrollThumbRect()
    {
        int max = MaxScroll;
        int th = ThumbHeight();
        int track = Math.Max(0, ClientSize.Height - th);
        int y = max > 0 ? (int)Math.Round((double)_scroll / max * track) : 0;
        return new Rectangle(ClientSize.Width - ScrollbarWidth + 2, y, ScrollbarWidth - 4, th);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(RowBack);
        int cols = Columns;
        int cell = CellSize;
        int expRow = ExpandedRow;
        int viewH = ClientSize.Height;
        int y = -_scroll;
        for (int r = 0; r < RowCount && y < viewH; r++)
        {
            if (y + cell > 0) DrawTileRow(g, r, y, cols, cell);
            y += cell + (r == expRow ? _expandedExtra : 0);
        }
        if (MaxScroll > 0)
        {
            using var track = new SolidBrush(Theme.Bg);
            g.FillRectangle(track, ClientSize.Width - ScrollbarWidth, 0, ScrollbarWidth, viewH);
            using var thumb = new SolidBrush(Color.FromArgb(78, 78, 92));
            g.FillRectangle(thumb, ScrollThumbRect());
        }
    }

    private void DrawTileRow(Graphics g, int row, int rowTop, int cols, int cell)
    {
        int side = cell - TileGap;
        for (int c = 0; c < cols; c++)
        {
            int index = row * cols + c;
            if (index >= _items.Count) break;
            var cellRect = new Rectangle(c * cell, rowTop, cell, cell);
            var tileRect = new Rectangle(cellRect.X + TileGap / 2, rowTop + TileGap / 2, side, side);
            DrawTile(g, cellRect, tileRect, index);
        }
    }

    private void DrawTile(Graphics g, Rectangle cellRect, Rectangle tileRect, int index)
    {
        var it = _items[index];
        bool selected = index == _selected;
        bool hover = index == _hover && !selected;
        if (selected)
        {
            using var sel = new SolidBrush(SelectedBack);
            g.FillRectangle(sel, cellRect);
        }
        using (var ph = new SolidBrush(ThumbBack))
            g.FillRectangle(ph, tileRect);
        if (Images != null && Images.TryGetValue(it.Id, out var thumb))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(thumb, tileRect);
        }
        int stripH = Math.Min(TitleStrip, tileRect.Height);
        var strip = new Rectangle(tileRect.X, tileRect.Bottom - stripH, tileRect.Width, stripH);
        using (var sb = new SolidBrush(Color.FromArgb(190, 18, 18, 22)))
            g.FillRectangle(sb, strip);
        string title = (Library.Contains(it.Id) ? "✓ " : "") + (it.Title.Length > 0 ? it.Title : Loc.T("Без названия", "Untitled"));
        TextRenderer.DrawText(g, title, Font, new Rectangle(strip.X + 5, strip.Y, strip.Width - 10, strip.Height),
            selected ? Color.White : Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        using var border = new Pen(selected ? Theme.Accent : hover ? Color.FromArgb(96, 96, 112) : LineCol, selected ? 2f : 1f);
        g.DrawRectangle(border, tileRect.X, tileRect.Y, tileRect.Width - 1, tileRect.Height - 1);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        if (MaxScroll > 0 && e.X >= ClientSize.Width - ScrollbarWidth)
        {
            var tr = ScrollThumbRect();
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
            int track = ClientSize.Height - ThumbHeight();
            if (track <= 0) return;
            int y = Math.Clamp(e.Y - _dragGrab, 0, track);
            ScrollTo((int)Math.Round((double)y / track * MaxScroll));
            return;
        }
        int idx = ItemIndexAt(e.Location);
        if (idx == _hover) return;
        _hover = idx;
        Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover == -1) return;
        _hover = -1;
        Cursor = Cursors.Default;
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
        ScrollTo(_scroll - (e.Delta / 120) * RowHeight);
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
        int cols = Columns;
        int page = Math.Max(RowHeight, ClientSize.Height - RowHeight);
        switch (e.KeyCode)
        {
            case Keys.Up:
                if (_items.Count > 0) SelectedIndex = _selected < 0 ? 0 : Math.Max(0, _selected - cols);
                e.Handled = true;
                break;
            case Keys.Down:
                if (_items.Count > 0) SelectedIndex = _selected < 0 ? 0 : Math.Min(_items.Count - 1, _selected + cols);
                e.Handled = true;
                break;
            case Keys.Left:
                if (_items.Count > 0) SelectedIndex = _selected < 0 ? 0 : Math.Max(0, _selected - 1);
                e.Handled = true;
                break;
            case Keys.Right:
                if (_items.Count > 0) SelectedIndex = _selected < 0 ? 0 : Math.Min(_items.Count - 1, _selected + 1);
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
                if (_items.Count > 0) SelectedIndex = 0;
                e.Handled = true;
                break;
            case Keys.End:
                ScrollTo(MaxScroll);
                if (_items.Count > 0) SelectedIndex = _items.Count - 1;
                e.Handled = true;
                break;
        }
        if (e.Handled && _selected >= 0) EnsureVisible(_selected, 0);
    }
}
