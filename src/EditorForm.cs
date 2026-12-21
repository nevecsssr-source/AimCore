using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace AimCore;

enum EditorTool { Pen, Eraser, Picker }

sealed class PixelCanvas : Control
{
    public Bitmap Canvas;
    public int Zoom = 10;
    public EditorTool Tool = EditorTool.Pen;
    public Color PenColor = Color.White;

    public event Action StrokeStarted;
    public event Action<Color> Picked;

    private bool _drawing;
    private bool _erase;

    public PixelCanvas()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Color.FromArgb(24, 24, 26);
    }

    public void SetBitmap(Bitmap bmp)
    {
        Canvas?.Dispose();
        Canvas = bmp;
        Size = new Size(bmp.Width * Zoom, bmp.Height * Zoom);
        Invalidate();
    }

    public void SetZoom(int zoom)
    {
        Zoom = Math.Clamp(zoom, 2, 24);
        if (Canvas != null) Size = new Size(Canvas.Width * Zoom, Canvas.Height * Zoom);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        if (Canvas == null) return;
        int w = Canvas.Width, h = Canvas.Height;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(Canvas, new Rectangle(0, 0, w * Zoom, h * Zoom));
        if (Zoom >= 6)
        {
            using var grid = new Pen(Color.FromArgb(28, 255, 255, 255));
            for (int x = 0; x <= w; x++) g.DrawLine(grid, x * Zoom, 0, x * Zoom, h * Zoom);
            for (int y = 0; y <= h; y++) g.DrawLine(grid, 0, y * Zoom, w * Zoom, y * Zoom);
        }
        // green cross = where the screen center will be, so off-center sights can be drawn deliberately
        int cx = w * Zoom / 2, cy = h * Zoom / 2;
        using (var center = new Pen(Theme.CenterGuide, 1f))
        {
            g.DrawLine(center, cx, 0, cx, h * Zoom - 1);
            g.DrawLine(center, 0, cy, w * Zoom - 1, cy);
        }
        using var border = new Pen(Color.FromArgb(90, 255, 255, 255));
        g.DrawRectangle(border, 0, 0, w * Zoom - 1, h * Zoom - 1);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (Canvas == null) return;
        if (Tool == EditorTool.Picker)
        {
            var c = GetPixel(e.Location);
            if (c != null) Picked?.Invoke(c.Value);
            return;
        }
        if (e.Button is not (MouseButtons.Left or MouseButtons.Right)) return;
        _drawing = true;
        _erase = e.Button == MouseButtons.Right || Tool == EditorTool.Eraser;
        StrokeStarted?.Invoke();
        PaintAt(e.Location);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drawing) PaintAt(e.Location);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _drawing = false;
    }

    private void PaintAt(Point p)
    {
        if (Canvas == null) return;
        int px = p.X / Zoom, py = p.Y / Zoom;
        if (px < 0 || py < 0 || px >= Canvas.Width || py >= Canvas.Height) return;
        using (var g = Graphics.FromImage(Canvas))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            using var b = new SolidBrush(_erase ? Color.Transparent : PenColor);
            g.FillRectangle(b, px, py, 1, 1);
        }
        Invalidate(new Rectangle(px * Zoom, py * Zoom, Zoom, Zoom));
    }

    private Color? GetPixel(Point p)
    {
        int px = p.X / Zoom, py = p.Y / Zoom;
        if (Canvas == null || px < 0 || py < 0 || px >= Canvas.Width || py >= Canvas.Height) return null;
        return Canvas.GetPixel(px, py);
    }
}

sealed class ShapeButton : Control
{
    public GenShape Shape;
    public bool Selected;
    private bool _hover;

    public ShapeButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.StandardClick | ControlStyles.Selectable, true);
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.PushButton;
        TabStop = false;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.RoundRect(rect, 6);
        using var fill = new SolidBrush(Selected ? Theme.Accent : _hover ? Theme.ControlHover : Theme.Control);
        g.FillPath(fill, path);
        SightGenerator.DrawShape(g, Shape, Width / 2f, Height / 2f, 8f, 1.6f, Selected ? Color.White : Color.FromArgb(220, 220, 230));
    }
}

sealed class EditorForm : Form
{
    private string _initialPath;
    private PixelCanvas _canvas;
    private TextBox _nameBox;
    private ComboBox _sizeCombo;
    private NumericUpDown _size, _scale, _offsetX, _offsetY;
    private NumericUpDown _fillOpacity, _fillBlur, _outlineOpacity, _outlineThickness, _outlineBlur;
    private Button _color1;
    private Button _outlineColor;
    private Label _fillHex, _outlineHex, _shapeLabel;
    private Button _undoBtn;
    private Button _redoBtn;
    private Label _zoomLabel;
    private Stack<Bitmap> _undoStack = new();
    private Stack<Bitmap> _redoStack = new();
    private bool _dirty;
    private bool _saving;
    private bool _genBusy;
    private GenShape _shape = GenShape.Dot;
    private readonly List<ShapeButton> _shapeButtons = new();
    private readonly ToolTip _tip = new();

    public string SavedPath { get; private set; }
    public string SavedName => SavedPath == null ? null : Path.GetFileName(SavedPath);

    private static readonly (GenShape Shape, string Name)[] ShapeDefs =
    {
        (GenShape.Cross, "Крест"),
        (GenShape.CrossArrows, "Крест со стрелками"),
        (GenShape.FourDots, "Четыре точки"),
        (GenShape.Diamond, "Ромб"),
        (GenShape.Star, "Звезда"),
        (GenShape.Circle, "Круг"),
        (GenShape.DashedSquare, "Пунктирный квадрат"),
        (GenShape.Square, "Квадрат"),
        (GenShape.Ring, "Кольцо"),
        (GenShape.Dot, "Точка"),
        (GenShape.Arc, "Дуга")
    };

    public EditorForm(string path)
    {
        _initialPath = path;
        Text = path == null ? "AimCore — редактор" : "AimCore — редактор: " + Path.GetFileName(path);
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(1040, 740);
        MinimumSize = new Size(820, 580);
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9f);

        Bitmap start;
        if (path != null && File.Exists(path))
        {
            using var tmp = new Bitmap(path);
            start = new Bitmap(tmp);
            _dirty = false;
        }
        else
        {
            start = new Bitmap(64, 64);
            _dirty = true;
        }
        _canvas = new PixelCanvas();
        _canvas.SetBitmap(start);
        _canvas.StrokeStarted += PushUndo;
        _canvas.Picked += c =>
        {
            _color1.BackColor = c;
            _color1.Tag = c;
            _fillHex.Text = Hex(c);
            _canvas.PenColor = c;
            SelectTool(EditorTool.Pen);
        };

        var top = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 42, BackColor = Theme.TopBar,
            Padding = new Padding(8, 7, 8, 7), WrapContents = false
        };
        _toolButtons = new List<(FlatButton Button, EditorTool Tool)>();
        AddTool(top, "Кисть", EditorTool.Pen);
        AddTool(top, "Ластик", EditorTool.Eraser);
        AddTool(top, "Пипетка", EditorTool.Picker);
        SelectTool(EditorTool.Pen);

        _undoBtn = AddButton(top, "Отменить", Undo);
        _redoBtn = AddButton(top, "Повторить", Redo);
        AddButton(top, "−", () => { _canvas.SetZoom(_canvas.Zoom - 2); _zoomLabel.Text = "Масштаб: " + _canvas.Zoom + "x"; });
        AddButton(top, "+", () => { _canvas.SetZoom(_canvas.Zoom + 2); _zoomLabel.Text = "Масштаб: " + _canvas.Zoom + "x"; });
        _zoomLabel = new Label { Text = "Масштаб: 10x", AutoSize = true, ForeColor = Theme.Dim, Margin = new Padding(4, 8, 8, 0) };
        top.Controls.Add(_zoomLabel);

        _sizeCombo = new ComboBox { Width = 70, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(8, 6, 4, 0) };
        _sizeCombo.Items.AddRange(new object[] { "32", "64", "128", "256" });
        _sizeCombo.SelectedIndex = 1;
        top.Controls.Add(_sizeCombo);
        AddButton(top, "Новый холст", NewCanvas);

        var canvasPanel = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg, Padding = new Padding(10) };
        _canvas.Location = new Point(10, 10);
        canvasPanel.Controls.Add(_canvas);

        var gen = BuildGeneratorPanel();

        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.LeftToRight,
            BackColor = Theme.TopBar, Padding = new Padding(10, 8, 10, 8), WrapContents = false
        };
        bottom.Controls.Add(new Label { Text = "Имя:", AutoSize = true, ForeColor = Theme.Dim, Margin = new Padding(0, 7, 6, 0) });
        _nameBox = new TextBox { Width = 220, Margin = new Padding(0, 4, 8, 0), Text = path == null ? "new-crosshair" : Path.GetFileNameWithoutExtension(path) };
        bottom.Controls.Add(_nameBox);
        AddButton(bottom, "Сохранить", () => Save(true), accent: true);
        AddButton(bottom, "Отмена", () => { _dirty = false; DialogResult = DialogResult.Cancel; Close(); });

        Controls.Add(canvasPanel);
        Controls.Add(gen);
        Controls.Add(bottom);
        Controls.Add(top);

        Theme.Apply(this);
        UpdateUndoButtons();
    }

    private List<(FlatButton Button, EditorTool Tool)> _toolButtons;

    private void AddTool(FlowLayoutPanel parent, string text, EditorTool tool)
    {
        var b = new FlatButton { Text = text, Width = 76, Height = 28, Margin = new Padding(0, 0, 4, 0) };
        b.Click += (_, _) => SelectTool(tool);
        _toolButtons.Add((b, tool));
        parent.Controls.Add(b);
    }

    private void SelectTool(EditorTool tool)
    {
        _canvas.Tool = tool;
        foreach (var (button, t) in _toolButtons)
        {
            button.Selected = t == tool;
            button.Invalidate();
        }
    }

    private Button AddButton(Control parent, string text, Action click, bool accent = false)
    {
        var b = new FlatButton
        {
            Text = text, AutoSize = true, MinimumSize = new Size(0, 28),
            Padding = new Padding(8, 2, 8, 2), Margin = new Padding(4, 0, 0, 0)
        };
        if (accent) b.Tag = "accent";
        b.Click += (_, _) => click();
        parent.Controls.Add(b);
        return b;
    }

    private Panel BuildGeneratorPanel()
    {
        const int W = 288;
        var panel = new Panel { Dock = DockStyle.Right, Width = 320, BackColor = Theme.Surface, Padding = new Padding(12, 8, 12, 8) };
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Theme.Surface };
        panel.Controls.Add(flow);

        flow.Controls.Add(new Label { Text = "Конструктор", AutoSize = true, ForeColor = Theme.Text, Font = new Font("Segoe UI Semibold", 10f), Margin = new Padding(0, 0, 0, 2) });
        _shapeLabel = new Label { Text = "Форма: Точка", AutoSize = true, ForeColor = Theme.Dim, Margin = new Padding(0, 0, 0, 4) };
        flow.Controls.Add(_shapeLabel);

        var grid = new Panel { Width = W, Height = 120, Margin = new Padding(0, 0, 0, 2), BackColor = Theme.Surface };
        for (int i = 0; i < ShapeDefs.Length; i++)
        {
            var def = ShapeDefs[i];
            var b = new ShapeButton
            {
                Shape = def.Shape,
                AccessibleName = def.Name,
                Size = new Size(51, 36),
                Location = new Point((i % 5) * 56, (i / 5) * 40)
            };
            _tip.SetToolTip(b, def.Name);
            b.Click += (_, _) => SelectShape(def.Shape, def.Name, true);
            _shapeButtons.Add(b);
            grid.Controls.Add(b);
        }
        flow.Controls.Add(grid);

        int canvas = _canvas.Canvas?.Width ?? 64;
        int maxSize = Math.Max(1, canvas / 2 - 1);
        _size = Number(1, maxSize, Math.Clamp(canvas / 5, 1, maxSize));
        flow.Controls.Add(Row("Размер", _size, W, "px"));

        flow.Controls.Add(Section("Заливка"));
        AddColorRow(flow, "Цвет", Color.White, true, W);
        _fillOpacity = Number(0, 100, 100);
        flow.Controls.Add(Row("Непрозрачность", _fillOpacity, W, "%"));
        _fillBlur = Number(0, 32, 0);
        flow.Controls.Add(Row("Размытие", _fillBlur, W, "px"));

        flow.Controls.Add(Section("Контур"));
        AddColorRow(flow, "Цвет", Color.Black, false, W);
        _outlineOpacity = Number(0, 100, 100);
        flow.Controls.Add(Row("Непрозрачность", _outlineOpacity, W, "%"));
        _outlineThickness = Number(0, 32, 2);
        flow.Controls.Add(Row("Толщина", _outlineThickness, W, "px"));
        _outlineBlur = Number(0, 32, 0);
        flow.Controls.Add(Row("Размытие", _outlineBlur, W, "px"));

        flow.Controls.Add(Section("Трансформ"));
        _offsetX = Number(-256, 256, 0);
        flow.Controls.Add(Row("Поз. X", _offsetX, W));
        _offsetY = Number(-256, 256, 0);
        flow.Controls.Add(Row("Поз. Y", _offsetY, W));
        _scale = new NumericUpDown { Minimum = 0.1m, Maximum = 8m, DecimalPlaces = 1, Increment = 0.1m, Value = 1m, Width = 150 };
        flow.Controls.Add(Row("Масштаб", _scale, W, "x"));

        var genBtn = new FlatButton { Text = "Сгенерировать", Width = W, Height = 30, Margin = new Padding(0, 8, 0, 0) };
        genBtn.Click += (_, _) => Generate();
        flow.Controls.Add(genBtn);

        flow.Controls.Add(new Label
        {
            Text = "ЛКМ — рисовать, ПКМ — стирать.\nCtrl+Z / Ctrl+Y — отмена и повтор.\nЗелёный крест — центр экрана.",
            AutoSize = false, Width = W, Height = 56, ForeColor = Theme.Dim, Margin = new Padding(0, 10, 0, 0)
        });

        SelectShape(GenShape.Dot, "Точка", false);
        foreach (var n in new[] { _size, _scale, _offsetX, _offsetY, _fillOpacity, _fillBlur, _outlineOpacity, _outlineThickness, _outlineBlur })
            n.ValueChanged += (_, _) => { if (!_genBusy) Generate(); };
        return panel;
    }

    private static string Hex(Color c) => "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");

    private static Label Section(string text) => new()
    {
        Text = text, AutoSize = true, ForeColor = Theme.Text,
        Font = new Font("Segoe UI Semibold", 9f), Margin = new Padding(0, 8, 0, 3)
    };

    private static NumericUpDown Number(int min, int max, int value)
        => new() { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), Width = 150 };

    private static Panel Row(string label, Control c, int width, string suffix = null)
    {
        var p = new Panel { Width = width, Height = 27, Margin = new Padding(0, 0, 0, 2), BackColor = Theme.Surface };
        p.Controls.Add(new Label
        {
            Text = label, AutoSize = false, Width = 120, Height = 23, ForeColor = Color.FromArgb(200, 200, 208),
            TextAlign = ContentAlignment.MiddleLeft, Location = new Point(0, 2)
        });
        c.Location = new Point(124, 2);
        c.Width = width - 124 - (suffix == null ? 0 : 26);
        p.Controls.Add(c);
        if (suffix != null)
            p.Controls.Add(new Label
            {
                Text = suffix, AutoSize = false, Width = 24, Height = 23, ForeColor = Theme.Dim,
                TextAlign = ContentAlignment.MiddleLeft, Location = new Point(width - 24, 2)
            });
        return p;
    }

    private void AddColorRow(FlowLayoutPanel flow, string label, Color color, bool fill, int width)
    {
        var swatch = new FlatButton { Width = 52, Height = 23, Radius = 4, BackColor = color, Tag = color };
        var hex = new Label
        {
            Text = Hex(color), AutoSize = false, Width = 100, Height = 23, ForeColor = Theme.Dim,
            TextAlign = ContentAlignment.MiddleLeft, Location = new Point(60, 0)
        };
        var holder = new Panel { Width = width - 124, Height = 23 };
        holder.Controls.Add(swatch);
        holder.Controls.Add(hex);
        if (fill)
        {
            _color1 = swatch;
            _fillHex = hex;
            _canvas.PenColor = color;
        }
        else
        {
            _outlineColor = swatch;
            _outlineHex = hex;
        }
        swatch.Click += (_, _) =>
        {
            using var dlg = new ColorDialog { Color = (Color)(swatch.Tag ?? Color.White), FullOpen = true };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            swatch.BackColor = dlg.Color;
            swatch.Tag = dlg.Color;
            hex.Text = Hex(dlg.Color);
            if (fill) _canvas.PenColor = dlg.Color;
            Generate();
        };
        flow.Controls.Add(Row(label, holder, width));
    }

    private void SelectShape(GenShape shape, string name, bool generate)
    {
        _shape = shape;
        _shapeLabel.Text = "Форма: " + name;
        foreach (var b in _shapeButtons)
        {
            b.Selected = b.Shape == shape;
            b.Invalidate();
        }
        if (generate) Generate();
    }

    private void Generate()
    {
        if (_genBusy || _canvas.Canvas == null) return;
        var o = new GenOptions
        {
            Shape = _shape,
            Size = (int)_size.Value,
            Scale = (float)_scale.Value,
            OffsetX = (int)_offsetX.Value,
            OffsetY = (int)_offsetY.Value,
            FillColor = (Color)(_color1.Tag ?? Color.White),
            FillOpacity = (int)_fillOpacity.Value,
            FillBlur = (int)_fillBlur.Value,
            OutlineColor = (Color)(_outlineColor.Tag ?? Color.Black),
            OutlineOpacity = (int)_outlineOpacity.Value,
            OutlineThickness = (int)_outlineThickness.Value,
            OutlineBlur = (int)_outlineBlur.Value
        };
        PushUndo();
        _canvas.SetBitmap(SightGenerator.GenerateCustom(_canvas.Canvas.Width, o));
        _dirty = true;
    }

    private void FitSizeToCanvas(int canvas)
    {
        _genBusy = true;
        int max = Math.Max(1, canvas / 2 - 1);
        _size.Maximum = max;
        _size.Value = Math.Clamp(canvas / 5, 1, max);
        _genBusy = false;
    }

    private void NewCanvas()
    {
        PushUndo();
        int size = int.Parse((string)_sizeCombo.SelectedItem);
        _canvas.SetBitmap(new Bitmap(size, size));
        FitSizeToCanvas(size);
        _dirty = true;
    }

    private void PushUndo()
    {
        if (_canvas.Canvas == null) return;
        _undoStack.Push((Bitmap)_canvas.Canvas.Clone());
        while (_undoStack.Count > 60) _undoStack.Pop()?.Dispose();
        _redoStack.Clear();
        UpdateUndoButtons();
    }

    private void Undo()
    {
        if (_undoStack.Count == 0 || _canvas.Canvas == null) return;
        _redoStack.Push((Bitmap)_canvas.Canvas.Clone());
        _canvas.SetBitmap(_undoStack.Pop());
        _dirty = true;
        UpdateUndoButtons();
    }

    private void Redo()
    {
        if (_redoStack.Count == 0 || _canvas.Canvas == null) return;
        _undoStack.Push((Bitmap)_canvas.Canvas.Clone());
        _canvas.SetBitmap(_redoStack.Pop());
        _dirty = true;
        UpdateUndoButtons();
    }

    private void UpdateUndoButtons()
    {
        _undoBtn.Enabled = _undoStack.Count > 0;
        _redoBtn.Enabled = _redoStack.Count > 0;
    }

    private bool Save(bool closeAfter)
    {
        if (_saving) return false;
        _saving = true;
        try
        {
            string name = _nameBox.Text.Trim();
            if (name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
            if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                MessageBox.Show(this, "Введите корректное имя файла.", "AimCore",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            Directory.CreateDirectory(SightStore.CrosshairDir);
            string target = Path.Combine(SightStore.CrosshairDir, name + ".png");
            if (File.Exists(target) && !string.Equals(target, _initialPath, StringComparison.OrdinalIgnoreCase))
            {
                if (MessageBox.Show(this, "Файл уже существует. Перезаписать?", "AimCore",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return false;
            }
            _canvas.Canvas.Save(target, ImageFormat.Png);
            SightStore.EnsureSettings(target);
            SavedPath = target;
            _dirty = false;
            if (closeAfter)
            {
                DialogResult = DialogResult.OK;
                Close();
            }
            return true;
        }
        finally
        {
            _saving = false;
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.Z)) { Undo(); return true; }
        if (keyData == (Keys.Control | Keys.Y)) { Redo(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_dirty && !_saving && DialogResult != DialogResult.OK)
        {
            var r = MessageBox.Show(this, "Сохранить изменения?", "AimCore",
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) { e.Cancel = true; return; }
            if (r == DialogResult.Yes && !Save(false)) { e.Cancel = true; return; }
        }
        base.OnFormClosing(e);
    }
}

sealed class InputDialog : Form
{
    private TextBox _box;

    private InputDialog(string title, string label, string initial)
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(340, 120);
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9f);

        Controls.Add(new Label { Text = label, AutoSize = true, Location = new Point(12, 12) });
        _box = new TextBox { Text = initial, Location = new Point(12, 36), Width = 316 };
        Controls.Add(_box);
        var ok = new FlatButton { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(172, 76), Width = 74, Height = 28, Tag = "accent" };
        var cancel = new FlatButton { Text = "Отмена", DialogResult = DialogResult.Cancel, Location = new Point(254, 76), Width = 74, Height = 28 };
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;
        Theme.Apply(this);
        _box.SelectAll();
    }

    public static string Show(IWin32Window owner, string title, string label, string initial)
    {
        using var d = new InputDialog(title, label, initial);
        return d.ShowDialog(owner) == DialogResult.OK ? d._box.Text.Trim() : null;
    }
}

