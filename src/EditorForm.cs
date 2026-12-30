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
        BackColor = Color.FromArgb(8, 8, 10);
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
        using var path = Theme.RoundRect(rect, 10);
        using var fill = new SolidBrush(Selected ? Theme.Accent : _hover ? Theme.ControlHover : Theme.Control);
        g.FillPath(fill, path);
        if (!Selected)
        {
            using var border = new Pen(_hover ? Theme.BorderHover : Theme.Border, 1f);
            g.DrawPath(border, path);
        }
        SightGenerator.DrawShape(g, Shape, Width / 2f, Height / 2f, 8f, 1.6f, Selected ? Theme.AccentText : Theme.Text);
    }
}

sealed class EditorForm : BorderlessForm
{
    private string _initialPath;
    private PixelCanvas _canvas;
    private TextBox _nameBox;
    private AimCombo _sizeCombo;
    private NumBox _size, _scale, _offsetX, _offsetY;
    private NumBox _fillOpacity, _fillBlur, _outlineOpacity, _outlineThickness, _outlineBlur;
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

    private static (GenShape Shape, string Name)[] ShapeDefs => new[]
    {
        (GenShape.Cross, Loc.T("Крест", "Cross")),
        (GenShape.CrossArrows, Loc.T("Крест со стрелками", "Cross with arrows")),
        (GenShape.FourDots, Loc.T("Четыре точки", "Four dots")),
        (GenShape.Diamond, Loc.T("Ромб", "Diamond")),
        (GenShape.Star, Loc.T("Звезда", "Star")),
        (GenShape.Circle, Loc.T("Круг", "Circle")),
        (GenShape.DashedSquare, Loc.T("Пунктирный квадрат", "Dashed square")),
        (GenShape.Square, Loc.T("Квадрат", "Square")),
        (GenShape.Ring, Loc.T("Кольцо", "Ring")),
        (GenShape.Dot, Loc.T("Точка", "Dot")),
        (GenShape.Arc, Loc.T("Дуга", "Arc"))
    };

    public EditorForm(string path)
    {
        _initialPath = path;
        Text = path == null ? Loc.T("AimCore — редактор", "AimCore — editor") : Loc.T("AimCore — редактор: ", "AimCore — editor: ") + Path.GetFileName(path);
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(1060, 760);
        MinimumSize = new Size(920, 640);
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
            c = Color.FromArgb(255, c.R, c.G, c.B);
            _color1.BackColor = c;
            _color1.Tag = c;
            _fillHex.Text = ColorCode.ToHex(c);
            _canvas.PenColor = c;
            SelectTool(EditorTool.Pen);
        };

        var top = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 48, BackColor = Theme.TopBar,
            Padding = new Padding(14, 9, 14, 9), WrapContents = false
        };
        _toolButtons = new List<(FlatButton Button, EditorTool Tool)>();
        AddTool(top, Loc.T("Кисть", "Pen"), EditorTool.Pen);
        AddTool(top, Loc.T("Ластик", "Eraser"), EditorTool.Eraser);
        AddTool(top, Loc.T("Пипетка", "Picker"), EditorTool.Picker);
        SelectTool(EditorTool.Pen);

        _undoBtn = AddButton(top, Loc.T("Отменить", "Undo"), Undo);
        _redoBtn = AddButton(top, Loc.T("Повторить", "Redo"), Redo);
        AddButton(top, "−", () => { _canvas.SetZoom(_canvas.Zoom - 2); _zoomLabel.Text = Loc.T("Масштаб: ", "Zoom: ") + _canvas.Zoom + "x"; });
        AddButton(top, "+", () => { _canvas.SetZoom(_canvas.Zoom + 2); _zoomLabel.Text = Loc.T("Масштаб: ", "Zoom: ") + _canvas.Zoom + "x"; });
        _zoomLabel = new Label { Text = Loc.T("Масштаб: 10x", "Zoom: 10x"), AutoSize = true, ForeColor = Theme.Dim, Margin = new Padding(8, 9, 8, 0) };
        top.Controls.Add(_zoomLabel);

        var canvasBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 46, BackColor = Theme.TopBar,
            Padding = new Padding(14, 9, 14, 9), WrapContents = false
        };
        canvasBar.Controls.Add(new Label { Text = Loc.T("Холст:", "Canvas:"), AutoSize = true, ForeColor = Theme.Dim, Margin = new Padding(0, 7, 8, 0) });
        _sizeCombo = new AimCombo { Width = 76, Height = 28, Margin = new Padding(0, 0, 8, 0) };
        _sizeCombo.Items.AddRange(new object[] { "32", "64", "128", "256" });
        _sizeCombo.SelectedIndex = 1;
        canvasBar.Controls.Add(_sizeCombo);
        AddButton(canvasBar, Loc.T("Применить размер", "Resize"), ResizeCanvas);
        AddButton(canvasBar, Loc.T("По центру", "Center"), CenterCanvas);
        AddButton(canvasBar, Loc.T("Вставить PNG", "Insert PNG"), InsertImage);
        AddButton(canvasBar, Loc.T("Очистить", "Clear"), NewCanvas);

        var canvasPanel = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg, Padding = new Padding(16) };
        _canvas.Location = new Point(16, 16);
        canvasPanel.Controls.Add(_canvas);

        var gen = BuildGeneratorPanel();

        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, Height = 58, FlowDirection = FlowDirection.LeftToRight,
            BackColor = Theme.TopBar, Padding = new Padding(14, 12, 14, 12), WrapContents = false
        };
        bottom.Controls.Add(new Label { Text = Loc.T("Имя:", "Name:"), AutoSize = true, ForeColor = Theme.Dim, Margin = new Padding(0, 9, 8, 0) });
        var nameShell = new InputShell { Width = 240, Height = 34, Radius = 10, Fill = Theme.Control, Margin = new Padding(0, 0, 8, 0) };
        _nameBox = new TextBox { Location = new Point(12, 8), Width = 216, BorderStyle = BorderStyle.None, Text = path == null ? "new-crosshair" : Path.GetFileNameWithoutExtension(path) };
        nameShell.Click += (_, _) => _nameBox.Focus();
        nameShell.Controls.Add(_nameBox);
        bottom.Controls.Add(nameShell);
        AddButton(bottom, Loc.T("Сохранить", "Save"), () => Save(true), accent: true);
        AddButton(bottom, Loc.T("Отмена", "Cancel"), () => { _dirty = false; DialogResult = DialogResult.Cancel; Close(); });

        Controls.Add(canvasPanel);
        Controls.Add(new Panel { Dock = DockStyle.Right, Width = 1, BackColor = Theme.Border });
        Controls.Add(gen);
        Controls.Add(bottom);
        Controls.Add(canvasBar);
        Controls.Add(top);

        Theme.Apply(this);
        WindowChrome.Attach(this, Text, true, true, true);
        Theme.ApplyModernScroll(this);
        UpdateUndoButtons();
    }

    private List<(FlatButton Button, EditorTool Tool)> _toolButtons;

    private void AddTool(FlowLayoutPanel parent, string text, EditorTool tool)
    {
        var b = new FlatButton { Text = text, Width = 80, Height = 30, Margin = new Padding(0, 0, 6, 0), Radius = 10 };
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
            Text = text, AutoSize = true, MinimumSize = new Size(0, 30),
            Padding = new Padding(12, 2, 12, 2), Margin = new Padding(6, 0, 0, 0), Radius = accent ? 15 : 10
        };
        if (accent) b.Tag = "accent";
        b.Click += (_, _) => click();
        parent.Controls.Add(b);
        return b;
    }

    private Panel BuildGeneratorPanel()
    {
        const int W = 326;
        var panel = new Panel { Dock = DockStyle.Right, Width = 380, BackColor = Theme.Surface, Padding = new Padding(16, 12, 16, 12) };
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Theme.Surface };
        panel.Controls.Add(flow);

        flow.Controls.Add(new Label { Text = Loc.T("Конструктор", "Constructor"), AutoSize = true, ForeColor = Theme.Text, Font = Theme.Display(12.5f), Margin = new Padding(0, 0, 0, 4) });
        _shapeLabel = new Label { Text = Loc.T("Форма: Точка", "Shape: Dot"), AutoSize = true, ForeColor = Theme.Dim, Margin = new Padding(0, 0, 0, 6) };
        flow.Controls.Add(_shapeLabel);

        var grid = new Panel { Width = W, Height = 126, Margin = new Padding(0, 0, 0, 4), BackColor = Theme.Surface };
        var shapeDefs = ShapeDefs;
        for (int i = 0; i < shapeDefs.Length; i++)
        {
            var def = shapeDefs[i];
            var b = new ShapeButton
            {
                Shape = def.Shape,
                AccessibleName = def.Name,
                Size = new Size(54, 38),
                Location = new Point((i % 5) * ((W - 54) / 4), (i / 5) * 42)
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
        flow.Controls.Add(Row(Loc.T("Размер", "Size"), _size, W, "px"));

        flow.Controls.Add(Section(Loc.T("Заливка", "Fill")));
        AddColorRow(flow, Loc.T("Цвет", "Color"), Color.White, true, W);
        _fillOpacity = Number(0, 100, 100);
        flow.Controls.Add(Row(Loc.T("Непрозрачность", "Opacity"), _fillOpacity, W, "%"));
        _fillBlur = Number(0, 32, 0);
        flow.Controls.Add(Row(Loc.T("Размытие", "Blur"), _fillBlur, W, "px"));

        flow.Controls.Add(Section(Loc.T("Контур", "Outline")));
        AddColorRow(flow, Loc.T("Цвет", "Color"), Color.Black, false, W);
        _outlineOpacity = Number(0, 100, 100);
        flow.Controls.Add(Row(Loc.T("Непрозрачность", "Opacity"), _outlineOpacity, W, "%"));
        _outlineThickness = Number(0, 32, 2);
        flow.Controls.Add(Row(Loc.T("Толщина", "Thickness"), _outlineThickness, W, "px"));
        _outlineBlur = Number(0, 32, 0);
        flow.Controls.Add(Row(Loc.T("Размытие", "Blur"), _outlineBlur, W, "px"));

        flow.Controls.Add(Section(Loc.T("Трансформ", "Transform")));
        _offsetX = Number(-256, 256, 0);
        flow.Controls.Add(Row(Loc.T("Поз. X", "Pos. X"), _offsetX, W));
        _offsetY = Number(-256, 256, 0);
        flow.Controls.Add(Row(Loc.T("Поз. Y", "Pos. Y"), _offsetY, W));
        _scale = new NumBox(0.1m, 8m, 1m, 0.1m, 1) { Width = 150 };
        flow.Controls.Add(Row(Loc.T("Масштаб", "Scale"), _scale, W, "x"));

        var genBtn = new FlatButton { Text = Loc.T("Сгенерировать", "Generate"), Width = W, Height = 34, Margin = new Padding(0, 10, 0, 0), Tag = "accent", Radius = 12 };
        genBtn.Click += (_, _) => Generate();
        flow.Controls.Add(genBtn);

        flow.Controls.Add(new Label
        {
            Text = Loc.T("ЛКМ — рисовать, ПКМ — стирать.\nCtrl+Z / Ctrl+Y — отмена и повтор.\nЗелёный крест — центр экрана.", "LMB — draw, RMB — erase.\nCtrl+Z / Ctrl+Y — undo and redo.\nGreen cross — screen center."),
            AutoSize = false, Width = W, Height = 56, ForeColor = Theme.Dim, Margin = new Padding(0, 14, 0, 0)
        });

        SelectShape(GenShape.Dot, Loc.T("Точка", "Dot"), false);
        foreach (var n in new[] { _size, _scale, _offsetX, _offsetY, _fillOpacity, _fillBlur, _outlineOpacity, _outlineThickness, _outlineBlur })
            n.ValueChanged += (_, _) => { if (!_genBusy) Generate(); };
        return panel;
    }

    private static Label Section(string text) => new()
    {
        Text = text, AutoSize = true, ForeColor = Theme.Text,
        Font = Theme.Display(9.5f), Margin = new Padding(0, 12, 0, 4)
    };

    private static NumBox Number(int min, int max, int value)
        => new(min, max, Math.Clamp(value, min, max), 1) { Width = 150 };

    private static Panel Row(string label, Control c, int width, string suffix = null)
    {
        var p = new Panel { Width = width, Height = 28, Margin = new Padding(0, 0, 0, 2), BackColor = Theme.Surface };
        p.Controls.Add(new Label
        {
            Text = label, AutoSize = false, Width = 102, Height = 23, ForeColor = Theme.Dim,
            TextAlign = ContentAlignment.MiddleLeft, Location = new Point(0, 2)
        });
        c.Location = new Point(104, c is NumBox ? 1 : 2);
        c.Width = width - 104 - (suffix == null ? 0 : 20);
        p.Controls.Add(c);
        if (suffix != null)
            p.Controls.Add(new Label
            {
                Text = suffix, AutoSize = false, Width = 20, Height = 23, ForeColor = Theme.Dim,
                TextAlign = ContentAlignment.MiddleLeft, Location = new Point(width - 20, 2)
            });
        return p;
    }

    private void AddColorRow(FlowLayoutPanel flow, string label, Color color, bool fill, int width)
    {
        var swatch = new FlatButton { Width = 52, Height = 23, Radius = 7, BackColor = color, Tag = color };
        var hex = new Label
        {
            Text = ColorCode.ToHex(color), AutoSize = false, Width = 100, Height = 23, ForeColor = Theme.Dim,
            TextAlign = ContentAlignment.MiddleLeft, Location = new Point(60, 0)
        };
        var holder = new Panel { Width = width - 104, Height = 23 };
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
            var picked = ColorPickerForm.Pick(this, (Color)(swatch.Tag ?? Color.White));
            if (picked == null) return;
            Color pickedColor = picked.Value;
            Color opaque = Color.FromArgb(255, pickedColor.R, pickedColor.G, pickedColor.B);
            swatch.BackColor = opaque;
            swatch.Tag = opaque;
            hex.Text = ColorCode.ToHex(opaque);
            if (fill) _canvas.PenColor = pickedColor;
            Generate();
        };
        flow.Controls.Add(Row(label, holder, width));
    }

    private void SelectShape(GenShape shape, string name, bool generate)
    {
        _shape = shape;
        _shapeLabel.Text = Loc.T("Форма: ", "Shape: ") + name;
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

    private void ResizeCanvas()
    {
        int size = int.Parse((string)_sizeCombo.SelectedItem);
        if (_canvas.Canvas != null && _canvas.Canvas.Width == size && _canvas.Canvas.Height == size) return;
        PushUndo();
        var next = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(next))
        {
            g.Clear(Color.Transparent);
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            if (_canvas.Canvas != null)
                g.DrawImage(_canvas.Canvas, new Rectangle((size - _canvas.Canvas.Width) / 2, (size - _canvas.Canvas.Height) / 2, _canvas.Canvas.Width, _canvas.Canvas.Height));
        }
        _canvas.SetBitmap(next);
        _genBusy = true;
        int max = Math.Max(1, size / 2 - 1);
        _size.Maximum = max;
        _size.Value = Math.Clamp((int)_size.Value, 1, max);
        _genBusy = false;
        _dirty = true;
    }

    private void CenterCanvas()
    {
        if (_canvas.Canvas == null) return;
        var centered = LibraryTools.CenterCrop(_canvas.Canvas);
        if (centered == null)
        {
            MessageBox.Show(this, Loc.T("На холсте нет видимых пикселей.", "The canvas has no visible pixels."), "AimCore", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        PushUndo();
        _canvas.SetBitmap(centered);
        FitSizeToCanvas(centered.Width);
        _dirty = true;
    }

    private void InsertImage()
    {
        using var ofd = new OpenFileDialog { Filter = Loc.T("PNG изображение|*.png", "PNG image|*.png") };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        Bitmap img;
        try
        {
            using var tmp = new Bitmap(ofd.FileName);
            img = new Bitmap(tmp);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.T("Не удалось открыть изображение: ", "Could not open the image: ") + ex.Message, "AimCore", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        using (img)
        {
            int cur = _canvas.Canvas?.Width ?? 64;
            int side = Math.Max(cur, Math.Max(img.Width, img.Height));
            PushUndo();
            var next = new Bitmap(side, side, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(next))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                if (_canvas.Canvas != null)
                    g.DrawImage(_canvas.Canvas, new Rectangle((side - _canvas.Canvas.Width) / 2, (side - _canvas.Canvas.Height) / 2, _canvas.Canvas.Width, _canvas.Canvas.Height));
                g.DrawImage(img, new Rectangle((side - img.Width) / 2, (side - img.Height) / 2, img.Width, img.Height));
            }
            _canvas.SetBitmap(next);
            FitSizeToCanvas(side);
            _dirty = true;
        }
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
                MessageBox.Show(this, Loc.T("Введите корректное имя файла.", "Enter a valid file name."), "AimCore",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            Directory.CreateDirectory(SightStore.CrosshairDir);
            string target = Path.Combine(SightStore.CrosshairDir, name + ".png");
            if (File.Exists(target) && !string.Equals(target, _initialPath, StringComparison.OrdinalIgnoreCase))
            {
                if (MessageBox.Show(this, Loc.T("Файл уже существует. Перезаписать?", "The file already exists. Overwrite?"), "AimCore",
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
            var r = MessageBox.Show(this, Loc.T("Сохранить изменения?", "Save changes?"), "AimCore",
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) { e.Cancel = true; return; }
            if (r == DialogResult.Yes && !Save(false)) { e.Cancel = true; return; }
        }
        base.OnFormClosing(e);
    }
}

sealed class InputDialog : BorderlessForm
{
    private TextBox _box;

    private InputDialog(string title, string label, string initial)
    {
        Text = title;
        Resizable = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(360, 140);
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9f);

        Controls.Add(new Label { Text = label, AutoSize = true, Location = new Point(16, 14), ForeColor = Theme.Dim });
        var shell = new InputShell { Location = new Point(16, 40), Size = new Size(328, 36), Radius = 10, Fill = Theme.Control };
        _box = new TextBox { Text = initial, Location = new Point(12, 9), Width = 304, BorderStyle = BorderStyle.None };
        shell.Click += (_, _) => _box.Focus();
        shell.Controls.Add(_box);
        Controls.Add(shell);
        var ok = new FlatButton { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(178, 94), Width = 78, Height = 32, Tag = "accent", Pill = true };
        var cancel = new FlatButton { Text = Loc.T("Отмена", "Cancel"), DialogResult = DialogResult.Cancel, Location = new Point(264, 94), Width = 80, Height = 32, Pill = true };
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;
        Theme.Apply(this);
        WindowChrome.Attach(this, title, false, false, true);
        _box.SelectAll();
    }

    public static string Show(IWin32Window owner, string title, string label, string initial)
    {
        using var d = new InputDialog(title, label, initial);
        return d.ShowDialog(owner) == DialogResult.OK ? d._box.Text.Trim() : null;
    }
}

