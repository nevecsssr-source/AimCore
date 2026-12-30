using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace AimCore;

sealed class PreviewBox : Control
{
    public SightSettings Settings;
    private Bitmap _source;

    public PreviewBox()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Theme.Bg;
    }

    public void SetSight(string path, SightSettings settings)
    {
        _source?.Dispose();
        _source = null;
        try
        {
            if (File.Exists(path))
            {
                using var tmp = new Bitmap(path);
                _source = new Bitmap(tmp);
            }
        }
        catch
        {
            _source = null;
        }
        Settings = settings;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var card = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.RoundRect(card, 16);
        using (var bg = new SolidBrush(Color.FromArgb(10, 10, 13))) g.FillPath(bg, path);
        var oldClip = g.Clip;
        g.SetClip(path, CombineMode.Intersect);
        using (var a = new SolidBrush(Color.FromArgb(13, 13, 16)))
        using (var b = new SolidBrush(Color.FromArgb(17, 17, 21)))
        {
            for (int y = 0; y < Height; y += 8)
            for (int x = 0; x < Width; x += 8)
                g.FillRectangle(((x / 8 + y / 8) & 1) == 0 ? a : b, x, y, 8, 8);
        }
        if (_source != null && Settings != null)
        {
            int side = Math.Min(Width, Height);
            using var frame = OverlayRenderer.Render(_source, Settings, side, 0);
            g.DrawImage(frame, new Rectangle(0, 0, side, side));
            using var center = new Pen(Color.FromArgb(46, 255, 255, 255), 1f);
            g.DrawLine(center, side / 2, 0, side / 2, side - 1);
            g.DrawLine(center, 0, side / 2, side - 1, side / 2);
        }
        g.Clip = oldClip;
        using var border = new Pen(Theme.Border, 1f);
        g.DrawPath(border, path);
    }
}

sealed class MainForm : BorderlessForm
{
    private static readonly Color Bg = Theme.Bg;
    private static readonly Color PanelBg = Theme.Surface;
    private static readonly Color TextCol = Theme.Text;
    private static readonly Color Dim = Theme.Dim;

    private readonly OverlayController _overlay;
    private SightList _sightList;
    private Dictionary<string, Bitmap> _thumbs = new();
    private CheckBox _favOnly;
    private TextBox _sightSearch;
    private AimCombo _sightSort;
    private PreviewBox _preview;
    private Label _title;
    private NumBox _scale, _offX, _offY, _leanAngle;
    private CheckBox _tint, _lean, _glow;
    private Button _tintBtn;
    private AimCombo _glowColorMode;
    private FlatButton _glowColorBtn;
    private NumBox _glowLength, _glowSaturation, _glowBrightness, _glowOpacity;
    private AimCombo _visMode, _displayCombo;
    private HotkeyBox _visKeys, _leanLeft, _leanRight, _switchKeys;
    private ListBox _procList;
    private ComboBox _procCombo;
    private RadioButton _rbBlack, _rbWhite;
    private Label _procLabel;
    private SplitContainer _split;
    private Button _favBtn;
    private Control[] _pages;
    private Button[] _navButtons;
    private TitleBar _titleBar;
    private bool _startMaximized;
    private Panel _host;
    private int _currentPage = -1;
    private bool _shownOnce;
    private Control _animPage;
    private DateTime _pageAnimStart;
    private readonly System.Windows.Forms.Timer _pageTimer = new() { Interval = 12 };
    private const int PageSlidePx = 28;
    private const double PageAnimMs = 180;

    private List<SightInfo> _sights = new();
    private SightInfo _current;
    private bool _loading;
    private bool _refreshing;

    private ListBox _profileList;
    private ComboBox _profileProcCombo;
    private AimCombo _profileSightCombo;
    private Label _updStatus;
    private FlatButton _updBtn, _updDownload;
    private string _updUrl = "";

    private WorkshopList _wsList;
    private readonly Dictionary<string, Bitmap> _wsImages = new();
    private HashSet<string> _wsLibrary = new();
    private TextBox _wsSearch;
    private AimCombo _wsSort;
    private FlatButton _wsPrev, _wsNext, _wsGo, _wsDownload, _wsOpen, _wsImportSteam;
    private TextBox _wsPageBox;
    private Label _wsPage, _wsInfo, _wsStatus;
    private WorkshopPage _wsData;
    private CancellationTokenSource _wsCts;
    private int _wsVersion;
    private bool _wsLoaded;

    private const int WorkshopActionsHeight = 100;
    private static readonly Color WsSelectedBack = Color.FromArgb(19, 19, 23);
    private readonly System.Windows.Forms.Timer _wsActionsTimer = new() { Interval = 15 };
    private Panel _wsActionsPanel;
    private int _wsActionIndex = -1;
    private float _wsActionHeight;
    private bool _wsActionOpen;
    private bool _wsFilling;
    private bool _applyingSplit;
    private bool _splitReady;
    private bool _splitDragging;
    private CancellationTokenSource _wsPreviewCts;

    public event EventHandler LanguageChanged;
    public string CurrentSightFile => _current == null ? null : Path.GetFileName(_current.PngPath);

    public MainForm(OverlayController overlay, int startPage = 0)
    {
        _overlay = overlay;
        Text = "AimCore";
        ClientSize = new Size(1000, 700);
        MinimumSize = new Size(920, 600);
        BackColor = Bg;
        ForeColor = TextCol;
        Font = new Font("Segoe UI", 9f);
        Icon = AppIcon.Create();

        _pages = new Control[] { BuildSightTab(), BuildWorkshopTab(), BuildOptionsTab(), BuildInfoTab() };
        _host = new Panel { Dock = DockStyle.Fill, BackColor = Bg };
        foreach (var p in _pages)
        {
            p.Dock = DockStyle.Fill;
            p.Visible = false;
            _host.Controls.Add(p);
        }
        Controls.Add(_host);
        Controls.Add(BuildSidebar());
        _pageTimer.Tick += (_, _) => TickPageAnim();
        ShowPage(startPage);

        RefreshSights(AppConfig.SightName);
        _switchKeys.Value = AppConfig.SwitchKeys;
        _overlay.SetSwitchKeys(AppConfig.SwitchKeys);
        Theme.Apply(this);
        _titleBar = WindowChrome.Attach(this, "v" + AppInfo.Version, true, true, true, pill: true);
        Theme.ApplyModernScroll(this);
        RestoreWindowState();
        EnableImageDrop(this);
    }

    private FlowLayoutPanel BuildSightActions()
    {
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true, BackColor = Bg, Padding = new Padding(0, 4, 0, 6)
        };
        AddToolBtn(actions, Loc.T("Создать", "Create"), true, () => RunEditor(null));
        AddToolBtn(actions, Loc.T("Вставить", "Paste"), false, ImportClipboard);
        AddToolBtn(actions, Loc.T("Импорт", "Import"), false, ImportSight);
        AddToolBtn(actions, Loc.T("Изменить", "Edit"), false, () => { if (_current != null) RunEditor(_current.PngPath); });
        AddToolBtn(actions, Loc.T("Удалить", "Delete"), false, DeleteSight);
        AddToolBtn(actions, Loc.T("Переименовать", "Rename"), false, RenameSight);
        _favBtn = AddToolBtn(actions, Loc.T("В избранное", "Add to favorites"), false, ToggleFavorite);
        AddToolBtn(actions, Loc.T("По центру", "Center"), false, AutoCenterSight);
        AddToolBtn(actions, Loc.T("Стандартные", "Defaults"), false, () => { SightStore.EnsureDefaults(); RefreshSights(_current?.PngPath); });
        return actions;
    }

    private Control BuildSidebar()
    {
        _navButtons = new FlatButton[4];
        var side = new Panel { Dock = DockStyle.Left, Width = 210, BackColor = Theme.TopBar };
        var stack = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoScroll = false, BackColor = Theme.TopBar, Padding = new Padding(14, 20, 14, 12)
        };

        stack.Controls.Add(new BrandMark { Width = 182, Height = 62, Margin = new Padding(0, 0, 0, 16) });
        stack.Controls.Add(SectionLabel(Loc.T("БИБЛИОТЕКА", "LIBRARY")));
        stack.Controls.Add(NavButton(Loc.T("Прицел", "Crosshair"), 0));
        stack.Controls.Add(Divider());
        stack.Controls.Add(SectionLabel("STEAM"));
        stack.Controls.Add(NavButton(Loc.T("Мастерская", "Workshop"), 1));
        stack.Controls.Add(Divider());
        stack.Controls.Add(SectionLabel(Loc.T("ПРИЛОЖЕНИЕ", "APPLICATION")));
        stack.Controls.Add(NavButton(Loc.T("Опции", "Options"), 2));
        stack.Controls.Add(NavButton(Loc.T("Информация", "About"), 3));

        side.Controls.Add(stack);
        side.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 1, BackColor = Color.FromArgb(20, 20, 24) });
        return side;
    }

    private static Label SectionLabel(string text) => new()
    {
        Text = text, Width = 182, Height = 24, Margin = new Padding(14, 10, 0, 4),
        Font = Theme.Display(7.5f), ForeColor = Color.FromArgb(104, 104, 114),
        TextAlign = ContentAlignment.MiddleLeft
    };

    private static Panel Divider() => new()
    {
        Width = 182, Height = 1, BackColor = Color.FromArgb(24, 24, 28), Margin = new Padding(0, 8, 0, 8)
    };

    private FlatButton NavButton(string text, int index)
    {
        var b = new FlatButton
        {
            Text = text, Width = 182, Height = 38, Margin = new Padding(0, 2, 0, 2), Tag = "nav",
            Radius = 12, ShowBorder = false, ContentAlign = ContentAlignment.MiddleLeft,
            TextPadding = new Padding(14, 0, 0, 0), Font = new Font("Segoe UI Semibold", 9.5f)
        };
        b.Click += (_, _) => ShowPage(index);
        _navButtons[index] = b;
        return b;
    }

    private static FlatButton AddToolBtn(FlowLayoutPanel panel, string text, bool accent, Action click)
    {
        var b = new FlatButton
        {
            Text = text, AutoSize = true, MinimumSize = new Size(0, 32),
            Padding = new Padding(12, 2, 12, 2), Margin = new Padding(0, 0, 6, 6), Radius = 10
        };
        if (accent) b.Tag = "accent";
        b.Click += (_, _) => click();
        panel.Controls.Add(b);
        return b;
    }

    private void RunEditor(string path)
    {
        try
        {
            using var ed = new EditorForm(path);
            if (ed.ShowDialog(this) == DialogResult.OK) RefreshSights(ed.SavedPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.T("Не удалось открыть редактор:\n", "Could not open the editor:\n") + ex.Message, "AimCore",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ShowPage(int index)
    {
        int prev = _currentPage;
        _currentPage = index;
        for (int i = 0; i < _pages.Length; i++) _pages[i].Visible = i == index;
        if (index == 0) ApplySightSplit();
        for (int i = 0; i < _navButtons.Length; i++)
        {
            _navButtons[i].Tag = i == index ? "accent" : "nav";
            Theme.StyleButton(_navButtons[i]);
        }
        if (index == 1)
        {
            if (!_wsLoaded) LoadWorkshopPage(1);
            else
            {
                UpdateWorkshopPreview();
                SyncWorkshopActions();
            }
        }
        else
        {
            CancelWorkshopPreview(true);
            SyncWorkshopActions();
        }
        if (_shownOnce && prev >= 0 && prev != index) StartPageAnim(_pages[index]);
    }

    private void StartPageAnim(Control page)
    {
        FinishPageAnim();
        if (page == null || _host == null || !_host.IsHandleCreated) return;
        _animPage = page;
        _pageAnimStart = DateTime.UtcNow;
        page.Dock = DockStyle.None;
        page.Bounds = new Rectangle(PageSlidePx, 0, _host.ClientSize.Width, _host.ClientSize.Height);
        page.BringToFront();
        _pageTimer.Start();
    }

    private void TickPageAnim()
    {
        if (_animPage == null || _host == null || _host.IsDisposed)
        {
            _pageTimer.Stop();
            _animPage = null;
            return;
        }
        double t = Math.Min(1, (DateTime.UtcNow - _pageAnimStart).TotalMilliseconds / PageAnimMs);
        int offset = (int)Math.Round(PageSlidePx * (1 - Theme.EaseOut((float)t)));
        var b = _host.ClientRectangle;
        b.X += offset;
        _animPage.Bounds = b;
        if (t >= 1) FinishPageAnim();
    }

    private void FinishPageAnim()
    {
        _pageTimer.Stop();
        if (_animPage != null)
        {
            _animPage.Dock = DockStyle.Fill;
            _animPage = null;
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (_startMaximized)
        {
            UpdateMaximizedBounds();
            WindowState = FormWindowState.Maximized;
        }
        _shownOnce = true;
        _splitReady = true;
        ApplySightSplit();
    }

    private void RestoreWindowState()
    {
        if (AppConfig.WindowW >= 900 && AppConfig.WindowH >= 600 && AppConfig.WindowX != int.MinValue)
        {
            var b = new Rectangle(AppConfig.WindowX, AppConfig.WindowY, AppConfig.WindowW, AppConfig.WindowH);
            if (Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(b)))
            {
                StartPosition = FormStartPosition.Manual;
                Bounds = b;
            }
        }
        _startMaximized = AppConfig.WindowMaximized;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        AppConfig.WindowX = b.X;
        AppConfig.WindowY = b.Y;
        AppConfig.WindowW = b.Width;
        AppConfig.WindowH = b.Height;
        AppConfig.WindowMaximized = WindowState == FormWindowState.Maximized;
        AppConfig.Save();
        base.OnFormClosing(e);
    }

    [DllImport("user32.dll")] private static extern IntPtr GetFocus();

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.V))
        {
            var focused = Control.FromHandle(GetFocus());
            if (!(focused is TextBoxBase) && !(focused is ComboBox))
            {
                ImportClipboard();
                return true;
            }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // Правая панель настроек держит сохранённую долю ширины; сплиттер остаётся перетаскиваемым.
    private void ApplySightSplit()
    {
        if (_split == null) return;
        int usable = _split.Width - _split.SplitterWidth;
        if (usable <= 0) return;
        int minLeft = _split.Panel1MinSize;
        // вкладка прицела может быть ещё не разложена (старт с другой страницы), тогда ширины для Panel2MinSize нет
        if (usable < minLeft + 410) return;
        int maxLeft = Math.Max(minLeft, usable - 410);
        int dist = Math.Clamp((int)Math.Round(usable * AppConfig.SightSplitRatio), minLeft, maxLeft);
        _applyingSplit = true;
        try
        {
            if (_split.SplitterDistance != dist) _split.SplitterDistance = dist;
            if (_split.Panel2MinSize != 410) _split.Panel2MinSize = 410;
        }
        catch { }
        finally { _applyingSplit = false; }
    }

    private void SaveSightSplit()
    {
        int usable = _split.Width - _split.SplitterWidth;
        if (usable <= 0) return;
        double ratio = Math.Clamp(_split.SplitterDistance / (double)usable, 0.25, 0.8);
        if (Math.Abs(ratio - AppConfig.SightSplitRatio) < 0.005) return;
        AppConfig.SightSplitRatio = ratio;
        AppConfig.Save();
    }

    public void SelectNextSight()
    {
        if (_sightList == null || _sightList.Count == 0) return;
        int next = (_sightList.SelectedIndex + 1) % _sightList.Count;
        _sightList.SelectedIndex = next;
        _sightList.EnsureVisible(next);
    }

    public void SelectSight(string path)
    {
        if (!string.IsNullOrEmpty(path)) RefreshSights(path);
    }

    // Called from the overlay timer when the foreground process matches a game profile.
    public void ApplyProfileSight(string sightFile)
    {
        if (string.IsNullOrEmpty(sightFile)) return;
        if (_pages != null && _pages.Length > 1 && _pages[1].Visible) return;
        if (_current != null && string.Equals(Path.GetFileName(_current.PngPath), sightFile, StringComparison.OrdinalIgnoreCase)) return;
        var match = SightStore.LoadAll().FirstOrDefault(s => string.Equals(Path.GetFileName(s.PngPath), sightFile, StringComparison.OrdinalIgnoreCase));
        if (match == null) return;
        bool visible = _sightList.Items.Any(i => string.Equals(i.PngPath, match.PngPath, StringComparison.OrdinalIgnoreCase));
        if (!visible)
        {
            _favOnly.Checked = false;
            _sightSearch.Text = "";
            _sightSort.SelectedIndex = 0;
        }
        RefreshSights(match.PngPath);
    }

    private Panel BuildSightTab()
    {
        var page = new Panel { BackColor = Bg, Padding = new Padding(18, 16, 18, 16) };
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            SplitterDistance = 340,
            Panel1MinSize = 260,
            BackColor = Bg,
            SplitterWidth = 10
        };
        _split = split;
        split.SizeChanged += (_, _) => { if (_splitReady) ApplySightSplit(); };
        split.SplitterMoving += (_, _) => _splitDragging = true;
        split.SplitterMoved += (_, _) =>
        {
            if (!_splitDragging) return;
            _splitDragging = false;
            if (!_applyingSplit) SaveSightSplit();
        };
        split.Panel1.BackColor = Bg;
        split.Panel2.BackColor = Bg;

        var left = new Panel { Dock = DockStyle.Fill, BackColor = Bg, Padding = new Padding(0, 0, 6, 0) };
        _sightList = new SightList { Dock = DockStyle.Fill };
        _sightList.SelectedIndexChanged += (_, _) => OnSightSelected();
        _favOnly = new FlatCheck
        {
            Text = Loc.T("Только избранные", "Favorites only"),
            Dock = DockStyle.Top,
            Height = 28,
            AutoSize = false
        };
        _favOnly.CheckedChanged += (_, _) => RefreshSights(_current?.PngPath);

        var filterRow = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = Bg };
        var searchShell = new InputShell { Location = new Point(0, 4), Size = new Size(180, 34), Pill = true };
        _sightSearch = new TextBox
        {
            Location = new Point(14, 8), Width = 152, BorderStyle = BorderStyle.None,
            AccessibleName = "sight-search",
            PlaceholderText = Loc.T("Поиск по прицелам…", "Search crosshairs…")
        };
        searchShell.Click += (_, _) => _sightSearch.Focus();
        searchShell.Controls.Add(_sightSearch);
        _sightSort = new AimCombo { Location = new Point(188, 7), Size = new Size(120, 28) };
        _sightSort.Items.AddRange(new object[] { Loc.T("А–Я", "A–Z"), Loc.T("Я–А", "Z–A"), Loc.T("Избранные", "Favorites") });
        _sightSort.SelectedIndex = 0;
        filterRow.Controls.Add(searchShell);
        filterRow.Controls.Add(_sightSort);
        void layoutFilter()
        {
            int w = filterRow.ClientSize.Width;
            int sortW = Math.Min(128, Math.Max(80, w / 3));
            _sightSort.SetBounds(Math.Max(0, w - sortW), 7, sortW, 28);
            int searchW = Math.Max(60, w - sortW - 8);
            searchShell.SetBounds(0, 4, searchW, 34);
            _sightSearch.Width = Math.Max(20, searchW - 28);
        }
        filterRow.Resize += (_, _) => layoutFilter();
        layoutFilter();
        _sightSearch.TextChanged += (_, _) => RefreshSights(_current?.PngPath);
        _sightSort.SelectedIndexChanged += (_, _) => RefreshSights(_current?.PngPath);

        left.Controls.Add(_sightList);
        left.Controls.Add(_favOnly);
        left.Controls.Add(filterRow);
        left.Controls.Add(BuildSightActions());

        var right = new Panel { Dock = DockStyle.Fill, BackColor = Bg, AutoScroll = true, Padding = new Padding(10, 0, 0, 0) };
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            BackColor = Bg
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        _scale = Num(10, 1000, 100, 5);
        _offX = Num(-2000, 2000, 0, 1);
        _offY = Num(-2000, 2000, 0, 1);
        _leanAngle = Num(0, 90, 30, 1);

        _tint = new FlatCheck { Text = Loc.T("Включить", "Enable"), AutoSize = true, ForeColor = TextCol };
        _tintBtn = new FlatButton { Width = 34, Height = 24, Radius = 7, BackColor = Color.White, Tag = Color.White };
        _tintBtn.Click += (_, _) => PickTint();
        var tintRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = PanelBg };
        tintRow.Controls.Add(_tint);
        tintRow.Controls.Add(_tintBtn);

        _glow = new FlatCheck { Text = Loc.T("Включить", "Enable"), AutoSize = true, ForeColor = TextCol };
        _glowColorMode = new AimCombo { Width = 150 };
        _glowColorMode.Items.AddRange(new object[] { Loc.T("Цвет прицела", "Crosshair color"), Loc.T("Свой цвет", "Custom color") });
        _glowColorMode.SelectedIndex = 0;
        _glowColorBtn = new FlatButton { Width = 34, Height = 24, Radius = 7, BackColor = Color.White, Tag = Color.White };
        _glowColorBtn.Click += (_, _) => PickGlowColor();
        var glowColorRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = PanelBg };
        glowColorRow.Controls.Add(_glowColorMode);
        glowColorRow.Controls.Add(_glowColorBtn);
        _glowLength = Num(0, 128, 20, 1);
        _glowSaturation = Num(0, 200, 100, 5);
        _glowBrightness = Num(0, 200, 100, 5);
        _glowOpacity = Num(0, 100, 85, 5);

        _visKeys = new HotkeyBox { Width = 190 };
        _visMode = new AimCombo { Width = 190 };
        _visMode.Items.AddRange(new object[] { Loc.T("По нажатию", "Toggle"), Loc.T("Удержание", "Hold"), Loc.T("Инверсия удержания", "Inverse hold") });
        _visMode.SelectedIndex = 0;

        _lean = new FlatCheck { Text = Loc.T("Наклон прицела", "Tilt crosshair"), AutoSize = true, ForeColor = TextCol };
        _leanLeft = new HotkeyBox { Width = 190 };
        _leanRight = new HotkeyBox { Width = 190 };

        Row(table, Loc.T("Масштаб, %", "Scale, %"), _scale);
        Row(table, Loc.T("Смещение X", "Offset X"), _offX);
        Row(table, Loc.T("Смещение Y", "Offset Y"), _offY);
        Row(table, Loc.T("Цветовая маска", "Color tint"), tintRow);
        Row(table, Loc.T("Свечение", "Glow"), _glow);
        Row(table, Loc.T("Цвет свечения", "Glow color"), glowColorRow);
        Row(table, Loc.T("Длина свечения, px", "Glow length, px"), _glowLength);
        Row(table, Loc.T("Насыщенность, %", "Saturation, %"), _glowSaturation);
        Row(table, Loc.T("Яркость, %", "Brightness, %"), _glowBrightness);
        Row(table, Loc.T("Непрозрачность свечения, %", "Glow opacity, %"), _glowOpacity);
        Row(table, Loc.T("Клавиша видимости", "Visibility key"), _visKeys);
        Row(table, Loc.T("Режим видимости", "Visibility mode"), _visMode);
        Row(table, "", _lean);
        Row(table, Loc.T("Угол наклона", "Tilt angle"), _leanAngle);
        Row(table, Loc.T("Наклон влево", "Tilt left"), _leanLeft);
        Row(table, Loc.T("Наклон вправо", "Tilt right"), _leanRight);
        var reset = new FlatButton { Text = Loc.T("Сбросить настройки прицела", "Reset crosshair settings"), AutoSize = true, MinimumSize = new Size(0, 32), Padding = new Padding(12, 2, 12, 2), Radius = 10 };
        reset.Click += (_, _) => ResetSightSettings();
        Row(table, "", reset);

        _title = new Label
        {
            Dock = DockStyle.Top,
            Height = 36,
            Font = Theme.Display(15f),
            ForeColor = TextCol,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(2, 0, 0, 0),
            Text = "—"
        };
        var previewHost = new Panel { Dock = DockStyle.Top, Height = 234, BackColor = Bg, Padding = new Padding(0, 4, 0, 6) };
        _preview = new PreviewBox { Dock = DockStyle.Left, Width = 224, BackColor = Bg };
        previewHost.Controls.Add(_preview);

        right.Controls.Add(table);
        right.Controls.Add(previewHost);
        right.Controls.Add(_title);

        split.Panel1.Controls.Add(left);
        split.Panel2.Controls.Add(right);
        page.Controls.Add(split);

        _scale.ValueChanged += (_, _) => ApplyFromControls();
        _offX.ValueChanged += (_, _) => ApplyFromControls();
        _offY.ValueChanged += (_, _) => ApplyFromControls();
        _tint.CheckedChanged += (_, _) => ApplyFromControls();
        _glow.CheckedChanged += (_, _) => { EnableGlow(); ApplyFromControls(); };
        _glowColorMode.SelectedIndexChanged += (_, _) => { EnableGlow(); ApplyFromControls(); };
        _glowLength.ValueChanged += (_, _) => ApplyFromControls();
        _glowSaturation.ValueChanged += (_, _) => ApplyFromControls();
        _glowBrightness.ValueChanged += (_, _) => ApplyFromControls();
        _glowOpacity.ValueChanged += (_, _) => ApplyFromControls();
        _visKeys.KeysChanged += (_, _) => ApplyFromControls();
        _visMode.SelectedIndexChanged += (_, _) => ApplyFromControls();
        _lean.CheckedChanged += (_, _) => { EnableLean(); ApplyFromControls(); };
        _leanAngle.ValueChanged += (_, _) => ApplyFromControls();
        _leanLeft.KeysChanged += (_, _) => ApplyFromControls();
        _leanRight.KeysChanged += (_, _) => ApplyFromControls();

        return page;
    }

    private void EnableLean()
    {
        bool on = _lean.Checked;
        _leanAngle.Enabled = on;
        _leanLeft.Enabled = on;
        _leanRight.Enabled = on;
    }

    private void EnableGlow()
    {
        bool on = _glow.Checked;
        _glowColorMode.Enabled = on;
        _glowLength.Enabled = on;
        _glowSaturation.Enabled = on;
        _glowBrightness.Enabled = on;
        _glowOpacity.Enabled = on;
        _glowColorBtn.Enabled = on && _glowColorMode.SelectedIndex == 1;
    }

    private void PickTint()
    {
        if (_current == null) return;
        var picked = ColorPickerForm.Pick(this, OverlayRenderer.ParseColor(_current.Settings.TintColor));
        if (picked == null) return;
        Color c = Color.FromArgb(255, picked.Value.R, picked.Value.G, picked.Value.B);
        _current.Settings.TintColor = ColorCode.ToHex(c);
        _tintBtn.BackColor = c;
        _tintBtn.Tag = c;
        SightStore.SaveSettings(_current);
        _overlay.ApplySettings();
        _preview.Invalidate();
    }

    private void PickGlowColor()
    {
        if (_current == null) return;
        var picked = ColorPickerForm.Pick(this, OverlayRenderer.ParseColor(_current.Settings.GlowColor));
        if (picked == null) return;
        Color c = Color.FromArgb(255, picked.Value.R, picked.Value.G, picked.Value.B);
        _current.Settings.GlowColor = ColorCode.ToHex(c);
        _loading = true;
        _glowColorMode.SelectedIndex = 1;
        _glowColorBtn.BackColor = c;
        _glowColorBtn.Tag = c;
        _loading = false;
        EnableGlow();
        ApplyFromControls();
    }

    private void ResetSightSettings()
    {
        if (_current == null) return;
        bool fav = _current.Settings.Favorite;
        _current.Settings = new SightSettings { Favorite = fav };
        SightStore.SaveSettings(_current);
        LoadControls();
        _overlay.ApplySettings();
        _preview.Invalidate();
    }

    private void ApplyFromControls()
    {
        if (_loading || _current == null) return;
        var s = _current.Settings;
        s.Scale = (int)_scale.Value;
        s.OffsetX = (int)_offX.Value;
        s.OffsetY = (int)_offY.Value;
        s.TintEnabled = _tint.Checked;
        s.GlowEnabled = _glow.Checked;
        s.GlowColorMode = Math.Max(0, _glowColorMode.SelectedIndex);
        s.GlowLength = (int)_glowLength.Value;
        s.GlowSaturation = (int)_glowSaturation.Value;
        s.GlowBrightness = (int)_glowBrightness.Value;
        s.GlowOpacity = (int)_glowOpacity.Value;
        s.VisKeys = _visKeys.Value;
        s.VisMode = Math.Max(0, _visMode.SelectedIndex);
        s.LeanEnabled = _lean.Checked;
        s.LeanAngle = (int)_leanAngle.Value;
        s.LeanLeftKeys = _leanLeft.Value;
        s.LeanRightKeys = _leanRight.Value;
        SightStore.SaveSettings(_current);
        _overlay.ApplySettings();
        _preview.Invalidate();
    }

    private void LoadControls()
    {
        if (_current == null) return;
        _loading = true;
        var s = _current.Settings;
        _scale.Value = Math.Clamp(s.Scale, (int)_scale.Minimum, (int)_scale.Maximum);
        _offX.Value = Math.Clamp(s.OffsetX, (int)_offX.Minimum, (int)_offX.Maximum);
        _offY.Value = Math.Clamp(s.OffsetY, (int)_offY.Minimum, (int)_offY.Maximum);
        _tint.Checked = s.TintEnabled;
        var tintColor = OverlayRenderer.ParseColor(s.TintColor);
        _tintBtn.BackColor = tintColor;
        _tintBtn.Tag = tintColor;
        _glow.Checked = s.GlowEnabled;
        _glowColorMode.SelectedIndex = Math.Clamp(s.GlowColorMode, 0, 1);
        var glowColor = OverlayRenderer.ParseColor(s.GlowColor);
        _glowColorBtn.BackColor = glowColor;
        _glowColorBtn.Tag = glowColor;
        _glowLength.Value = Math.Clamp(s.GlowLength, (int)_glowLength.Minimum, (int)_glowLength.Maximum);
        _glowSaturation.Value = Math.Clamp(s.GlowSaturation, (int)_glowSaturation.Minimum, (int)_glowSaturation.Maximum);
        _glowBrightness.Value = Math.Clamp(s.GlowBrightness, (int)_glowBrightness.Minimum, (int)_glowBrightness.Maximum);
        _glowOpacity.Value = Math.Clamp(s.GlowOpacity, (int)_glowOpacity.Minimum, (int)_glowOpacity.Maximum);
        EnableGlow();
        _visKeys.Value = s.VisKeys;
        _visMode.SelectedIndex = Math.Clamp(s.VisMode, 0, 2);
        _lean.Checked = s.LeanEnabled;
        _leanAngle.Value = Math.Clamp(s.LeanAngle, (int)_leanAngle.Minimum, (int)_leanAngle.Maximum);
        _leanLeft.Value = s.LeanLeftKeys;
        _leanRight.Value = s.LeanRightKeys;
        EnableLean();
        _loading = false;
    }

    private void OnSightSelected()
    {
        if (_refreshing) return;
        var s = _sightList?.SelectedItem;
        if (s == null) return;
        _current = s;
        AppConfig.SightName = s.Name + ".png";
        AppConfig.Save();
        _title.Text = s.Name;
        if (_favBtn != null) _favBtn.Text = s.Settings.Favorite ? Loc.T("Из избранного", "Remove from favorites") : Loc.T("В избранное", "Add to favorites");
        LoadControls();
        _overlay.SetSight(s);
        _preview.SetSight(s.PngPath, s.Settings);
    }

    private void RefreshSights(string select)
    {
        _refreshing = true;
        string wanted = select ?? _current?.PngPath ?? AppConfig.SightName;
        _sights = SightStore.LoadAll();
        string query = _sightSearch?.Text?.Trim() ?? "";
        bool favOnly = _favOnly?.Checked ?? false;
        int sort = _sightSort?.SelectedIndex ?? 0;
        IEnumerable<SightInfo> q = _sights;
        if (favOnly) q = q.Where(s => s.Settings.Favorite);
        if (query.Length > 0) q = q.Where(s => s.Name.Contains(query, StringComparison.OrdinalIgnoreCase));
        q = sort switch
        {
            1 => q.OrderByDescending(s => s.Name, StringComparer.OrdinalIgnoreCase),
            2 => q.OrderByDescending(s => s.Settings.Favorite).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase),
            _ => q.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
        };
        var visible = q.ToList();
        var newThumbs = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in visible)
        {
            try
            {
                using var src = new Bitmap(s.PngPath);
                newThumbs[s.PngPath] = new Bitmap(src, 64, 64);
            }
            catch
            {
                // Broken PNG: keep the item visible with an empty tile.
            }
        }
        var oldThumbs = _thumbs;
        _thumbs = newThumbs;
        _sightList.Images = newThumbs;
        string empty = _sights.Count == 0
            ? Loc.T("Библиотека пуста.\nНажмите «Создать», «Вставить» или перетащите PNG сюда.", "Library is empty.\nClick \"Create\", \"Paste\" or drop a PNG here.")
            : Loc.T("Ничего не найдено.", "Nothing found.");
        _sightList.SetItems(visible, empty);
        if (oldThumbs != null)
            foreach (var b in oldThumbs.Values) b.Dispose();

        int idx = visible.FindIndex(s => string.Equals(s.PngPath, wanted, StringComparison.OrdinalIgnoreCase)
                                         || string.Equals(s.Name + ".png", wanted, StringComparison.OrdinalIgnoreCase));
        if (idx < 0 && visible.Count > 0) idx = 0;
        if (idx >= 0) _sightList.SelectedIndex = idx;
        _refreshing = false;
        if (idx >= 0)
        {
            _sightList.EnsureVisible(idx);
            OnSightSelected();
        }
        else
        {
            _current = null;
            _title.Text = _sights.Count == 0 ? Loc.T("Нет прицелов", "No crosshairs") : Loc.T("Ничего не найдено", "Nothing found");
            _preview.SetSight(null, null);
        }
        FillProfileSights();
    }

    private void ImportSight()
    {
        using var ofd = new OpenFileDialog { Filter = Loc.T("PNG изображение|*.png", "PNG image|*.png"), Multiselect = true };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        ImportFiles(ofd.FileNames);
    }

    private void ImportClipboard()
    {
        try
        {
            if (!Clipboard.ContainsImage())
            {
                MessageBox.Show(this, Loc.T("В буфере обмена нет изображения.", "There is no image in the clipboard."), "AimCore", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using var img = Clipboard.GetImage();
            if (img == null) return;
            string path = LibraryTools.ImportBitmap(new Bitmap(img), "clipboard-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            RefreshSights(path);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.T("Не удалось вставить изображение: ", "Could not paste the image: ") + ex.Message, "AimCore", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ImportFiles(IEnumerable<string> paths)
    {
        string last = null;
        foreach (var p in paths)
        {
            if (!string.Equals(Path.GetExtension(p), ".png", StringComparison.OrdinalIgnoreCase) || !File.Exists(p)) continue;
            try { last = LibraryTools.ImportFile(p); } catch { }
        }
        if (last != null) RefreshSights(last);
    }

    private void EnableImageDrop(Control root)
    {
        if (root is TextBoxBase) return;
        if (!(root is ComboBox)) root.AllowDrop = true;
        root.DragEnter += (_, e) =>
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files
                && files.Any(f => string.Equals(Path.GetExtension(f), ".png", StringComparison.OrdinalIgnoreCase)))
                e.Effect = DragDropEffects.Copy;
        };
        root.DragDrop += (_, e) =>
        {
            if (e.Data != null && e.Data.GetData(DataFormats.FileDrop) is string[] files) ImportFiles(files);
        };
        foreach (Control c in root.Controls) EnableImageDrop(c);
    }

    private void AutoCenterSight()
    {
        if (_current == null) return;
        if (MessageBox.Show(this, Loc.T("Выровнять «" + _current.Name + "» по центру?\nПрозрачные поля будут обрезаны, смещение сброшено.", "Center \"" + _current.Name + "\"?\nTransparent margins will be trimmed and offset reset."), "AimCore",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        string path = _current.PngPath;
        try
        {
            if (!LibraryTools.AutoCenter(path, _current.Settings))
                MessageBox.Show(this, Loc.T("На изображении нет видимых пикселей.", "The image has no visible pixels."), "AimCore", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.T("Не удалось выровнять: ", "Could not center: ") + ex.Message, "AimCore", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        RefreshSights(path);
    }

    private void DeleteSight()
    {
        if (_current == null) return;
        if (MessageBox.Show(this, Loc.T("Удалить прицел \"" + _current.Name + "\"?", "Delete crosshair \"" + _current.Name + "\"?"), "AimCore",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        string deletedFile = Path.GetFileName(_current.PngPath);
        try
        {
            File.Delete(_current.PngPath);
            if (File.Exists(_current.SettingsPath)) File.Delete(_current.SettingsPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.T("Не удалось удалить: ", "Could not delete: ") + ex.Message, "AimCore",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        if (AppConfig.Profiles.RemoveAll(p => string.Equals(p.SightFile, deletedFile, StringComparison.OrdinalIgnoreCase)) > 0) AppConfig.Save();
        _current = null;
        RefreshSights(null);
    }

    private void RenameSight()
    {
        if (_current == null) return;
        string name = InputDialog.Show(this, Loc.T("Переименовать", "Rename"), Loc.T("Новое имя:", "New name:"), _current.Name);
        if (string.IsNullOrWhiteSpace(name) || name == _current.Name) return;
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            MessageBox.Show(this, Loc.T("Недопустимое имя.", "Invalid name."), "AimCore", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        string target = Path.Combine(SightStore.CrosshairDir, name + ".png");
        if (File.Exists(target))
        {
            MessageBox.Show(this, Loc.T("Такое имя уже занято.", "That name is already taken."), "AimCore", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        string oldFile = Path.GetFileName(_current.PngPath);
        try
        {
            File.Move(_current.PngPath, target);
            if (File.Exists(_current.SettingsPath))
                File.Move(_current.SettingsPath, Path.ChangeExtension(target, ".json"));
            SightStore.EnsureSettings(target);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.T("Не удалось переименовать: ", "Could not rename: ") + ex.Message, "AimCore",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        string newFile = Path.GetFileName(target);
        foreach (var p in AppConfig.Profiles)
            if (string.Equals(p.SightFile, oldFile, StringComparison.OrdinalIgnoreCase)) p.SightFile = newFile;
        AppConfig.SightName = newFile;
        AppConfig.Save();
        RefreshSights(target);
    }

    private void ToggleFavorite()
    {
        if (_current == null) return;
        _current.Settings.Favorite = !_current.Settings.Favorite;
        SightStore.SaveSettings(_current);
        RefreshSights(_current.PngPath);
    }

    private static NumBox Num(int min, int max, int value, int step)
        => new(min, max, Math.Clamp(value, min, max), step) { Width = 300 };

    private static void Row(TableLayoutPanel table, string label, Control c)
    {
        int row = table.RowCount;
        table.RowCount = row + 1;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(new Label
        {
            Text = label,
            AutoSize = true,
            ForeColor = Dim,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 9, 10, 0)
        }, 0, row);
        c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        c.Margin = new Padding(0, 4, 0, 4);
        table.Controls.Add(c, 1, row);
    }

    private Panel BuildWorkshopTab()
    {
        var page = new Panel { BackColor = Bg, Padding = new Padding(18, 16, 18, 16) };

        var top = new Panel { Dock = DockStyle.Top, Height = 46, BackColor = Bg };
        var searchBox = new InputShell { Location = new Point(0, 6), Size = new Size(260, 34), Fill = Theme.Control, Pill = true };
        _wsSearch = new TextBox { Location = new Point(16, 8), Width = 228, BorderStyle = BorderStyle.None, PlaceholderText = Loc.T("Поиск по названию…", "Search by name…") };
        searchBox.Click += (_, _) => _wsSearch.Focus();
        searchBox.Controls.Add(_wsSearch);
        _wsSearch.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            LoadWorkshopPage(1);
        };
        var find = new FlatButton { Text = Loc.T("Найти", "Search"), Location = new Point(266, 6), Size = new Size(80, 34), Tag = "accent", Pill = true };
        find.Click += (_, _) => LoadWorkshopPage(1);
        _wsSort = new AimCombo { Location = new Point(354, 10), Width = 180, Height = 28 };
        _wsSort.Items.AddRange(new object[] { Loc.T("Популярные за неделю", "Popular this week"), Loc.T("Лучшие за всё время", "Top of all time"), Loc.T("Новые", "Newest") });
        _wsSort.SelectedIndex = 0;
        _wsSort.SelectedIndexChanged += (_, _) => { if (_wsLoaded) LoadWorkshopPage(1); };
        _wsStatus = new Label
        {
            Dock = DockStyle.Right, Width = 170, ForeColor = Dim, BackColor = Bg,
            TextAlign = ContentAlignment.MiddleRight, AutoEllipsis = true
        };
        top.Controls.Add(searchBox);
        top.Controls.Add(find);
        top.Controls.Add(_wsSort);
        top.Controls.Add(_wsStatus);

        _wsList = new WorkshopList { Dock = DockStyle.Fill, Images = _wsImages, Library = _wsLibrary };
        _wsList.SelectedIndexChanged += (_, _) => OnWorkshopSelectionChanged();
        _wsList.DoubleClick += (_, _) => { if (_wsDownload.Enabled) DownloadSelectedWorkshop(); };

        _wsInfo = new Label
        {
            Dock = DockStyle.Bottom, Height = 22, ForeColor = Dim, BackColor = Bg,
            AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Text = Loc.T("Выберите прицел в каталоге.", "Select a crosshair in the catalog.")
        };

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 46, BackColor = Bg };
        _wsPrev = new FlatButton { Text = "◀", Location = new Point(0, 6), Size = new Size(34, 34), Pill = true };
        var pageBox = new InputShell { Location = new Point(40, 6), Size = new Size(60, 34), Pill = true };
        _wsPageBox = new TextBox
        {
            Location = new Point(15, 8), Size = new Size(30, 20), BorderStyle = BorderStyle.None,
            TextAlign = HorizontalAlignment.Center, MaxLength = 6
        };
        pageBox.Click += (_, _) => _wsPageBox.Focus();
        _wsPageBox.Click += (_, _) => _wsPageBox.SelectAll();
        _wsPageBox.KeyPress += (_, e) => { if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true; };
        _wsPageBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            GoToTypedWorkshopPage();
        };
        pageBox.Controls.Add(_wsPageBox);
        _wsPage = new Label
        {
            Location = new Point(108, 6), Size = new Size(146, 34), ForeColor = Dim,
            TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Text = Loc.T("из —", "of —")
        };
        _wsNext = new FlatButton { Text = "▶", Location = new Point(258, 6), Size = new Size(34, 34), Pill = true };
        _wsGo = new FlatButton { Text = Loc.T("Перейти", "Go"), Location = new Point(298, 6), Size = new Size(84, 34), Pill = true };
        _wsPrev.Click += (_, _) => { if (_wsData != null && _wsData.Page > 1) LoadWorkshopPage(_wsData.Page - 1); };
        _wsNext.Click += (_, _) => { if (_wsData != null && _wsData.Page < _wsData.TotalPages) LoadWorkshopPage(_wsData.Page + 1); };
        _wsGo.Click += (_, _) => GoToTypedWorkshopPage();
        bottom.Controls.Add(_wsPrev);
        bottom.Controls.Add(pageBox);
        bottom.Controls.Add(_wsPage);
        bottom.Controls.Add(_wsNext);
        bottom.Controls.Add(_wsGo);

        _wsActionsPanel = new Panel { Visible = false, BackColor = WsSelectedBack };
        var actions = new FlowLayoutPanel
        {
            Location = new Point(4, 4), Size = new Size(120, 92), FlowDirection = FlowDirection.TopDown,
            WrapContents = false, BackColor = WsSelectedBack
        };
        var actionFont = new Font("Segoe UI", 8.25f);
        _wsImportSteam = new FlatButton { Text = Loc.T("Импорт из Steam", "Import from Steam"), Size = new Size(120, 28), Font = actionFont, Margin = new Padding(0, 0, 0, 4), Radius = 9 };
        _wsOpen = new FlatButton { Text = Loc.T("Открыть в Steam", "Open in Steam"), Size = new Size(120, 28), Font = actionFont, Margin = new Padding(0, 0, 0, 4), Radius = 9, Enabled = false };
        _wsDownload = new FlatButton { Text = Loc.T("Скачать в библиотеку", "Download to library"), Size = new Size(120, 28), Font = actionFont, Margin = new Padding(0, 0, 0, 4), Tag = "accent", Radius = 9, Enabled = false };
        _wsImportSteam.Click += (_, _) => ImportFromSteam();
        _wsOpen.Click += (_, _) => OpenSelectedInSteam();
        _wsDownload.Click += (_, _) => DownloadSelectedWorkshop();
        actions.Controls.Add(_wsImportSteam);
        actions.Controls.Add(_wsOpen);
        actions.Controls.Add(_wsDownload);
        _wsActionsPanel.Controls.Add(actions);
        _wsActionsPanel.Resize += (_, _) =>
        {
            int bw = Math.Max(40, _wsActionsPanel.Width - 8);
            actions.Width = bw;
            foreach (Control c in actions.Controls) c.Width = bw;
        };
        _wsActionsTimer.Tick += (_, _) => TickWorkshopActions();

        page.Controls.Add(_wsList);
        page.Controls.Add(_wsInfo);
        page.Controls.Add(bottom);
        page.Controls.Add(top);
        page.Controls.Add(_wsActionsPanel);
        _wsActionsPanel.BringToFront();
        return page;
    }

    private async void LoadWorkshopPage(int page)
    {
        if (page < 1) page = 1;
        _wsCts?.Cancel();
        var cts = new CancellationTokenSource();
        _wsCts = cts;
        int version = ++_wsVersion;
        _wsLoaded = true;
        string search = _wsSearch.Text.Trim();
        string sort = _wsSort.SelectedIndex == 1 ? "toprated" : _wsSort.SelectedIndex == 2 ? "mostrecent" : "trend";
        _wsList.SetLoading(true);
        SetWorkshopStatus(Loc.T("Загрузка каталога…", "Loading catalog…"), false);
        _wsSearch.Enabled = false;
        _wsSort.Enabled = false;
        _wsPageBox.Enabled = false;
        _wsGo.Enabled = false;
        _wsPrev.Enabled = false;
        _wsNext.Enabled = false;
        try
        {
            var data = await SteamWorkshop.BrowseAsync(search, sort, page, cts.Token);
            if (IsDisposed || version != _wsVersion) return;
            _wsData = data;
            ShowWorkshopItems(data, cts.Token);
            UpdateWorkshopNav();
            SetWorkshopStatus(data.Items.Count == 0 ? Loc.T("Ничего не найдено", "Nothing found") : "", false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            if (IsDisposed || version != _wsVersion) return;
            _wsList.SetLoading(false);
            SetWorkshopStatus(Loc.T("Не удалось загрузить: ", "Failed to load: ") + ex.Message, true);
            if (_wsData == null) _wsInfo.Text = Loc.T("Каталог недоступен. Проверьте подключение к интернету и нажмите «Найти».", "Catalog is unavailable. Check your internet connection and click \"Search\".");
        }
        finally
        {
            if (!IsDisposed && version == _wsVersion)
            {
                _wsSearch.Enabled = true;
                _wsSort.Enabled = true;
                _wsPageBox.Enabled = true;
                _wsGo.Enabled = true;
                UpdateWorkshopNav();
            }
        }
    }

    private void ShowWorkshopItems(WorkshopPage data, CancellationToken ct)
    {
        _wsFilling = true;
        _wsActionsTimer.Stop();
        _wsActionIndex = -1;
        _wsActionOpen = false;
        _wsActionHeight = 0f;
        if (_wsActionsPanel != null) _wsActionsPanel.Visible = false;
        try
        {
            ClearWorkshopThumbs();
            _wsLibrary = LibraryWorkshopIds();
            _wsList.Library = _wsLibrary;
            _wsList.SetItems(data.Items);
        }
        finally
        {
            _wsFilling = false;
        }
        CancelWorkshopPreview(true);
        OnWorkshopSelected();
        if (data.Items.Count > 0) _ = LoadWorkshopThumbsAsync(data.Items, _wsVersion, ct);
    }

    private void OnWorkshopSelectionChanged()
    {
        if (_wsFilling) return;
        OnWorkshopSelected();
        _wsActionHeight = 0f;
        _wsActionIndex = _wsList.SelectedIndex;
        _wsActionOpen = _wsActionIndex >= 0;
        UpdateWorkshopPreview();
        _wsList.SetExpanded(_wsActionIndex, 0);
        if (_wsActionIndex >= 0) _wsList.EnsureVisible(_wsActionIndex, WorkshopActionsHeight);
        ApplyWorkshopActions();
        _wsActionsTimer.Start();
    }

    private void UpdateWorkshopPreview()
    {
        CancelWorkshopPreview(true);
        if (_wsList.SelectedItem is WorkshopItem it && !string.IsNullOrWhiteSpace(it.PreviewUrl))
        {
            var cts = new CancellationTokenSource();
            _wsPreviewCts = cts;
            _ = PreviewWorkshopItemAsync(it, cts);
        }
    }

    private async Task PreviewWorkshopItemAsync(WorkshopItem it, CancellationTokenSource cts)
    {
        try
        {
            using var img = await SteamWorkshop.FetchImageAsync(it.PreviewUrl, cts.Token);
            if (IsDisposed || cts.IsCancellationRequested || _wsList.SelectedItem != it) return;
            _overlay.SetPreviewBitmap(new Bitmap(img));
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
            // No preview image: the library sight stays on screen.
        }
    }

    private void CancelWorkshopPreview(bool clearOverlay)
    {
        if (_wsPreviewCts != null)
        {
            _wsPreviewCts.Cancel();
            _wsPreviewCts.Dispose();
            _wsPreviewCts = null;
        }
        if (clearOverlay) _overlay.ClearPreview();
    }

    private void SyncWorkshopActions()
    {
        if (_wsActionsPanel == null || _wsList == null) return;
        _wsActionsTimer.Stop();
        bool onPage = _pages != null && _pages[1].Visible;
        _wsActionIndex = onPage ? _wsList.SelectedIndex : -1;
        _wsActionOpen = _wsActionIndex >= 0;
        _wsActionHeight = _wsActionOpen ? WorkshopActionsHeight : 0f;
        ApplyWorkshopActions();
        // без перезапуска таймера после возврата на вкладку мини-панель не следует за прокруткой
        if (_wsActionOpen) _wsActionsTimer.Start();
    }

    private void TickWorkshopActions()
    {
        if (_wsActionsPanel == null || _wsList == null) return;
        if (_pages == null || !_pages[1].Visible)
        {
            SyncWorkshopActions();
            return;
        }
        float target = _wsActionOpen && _wsActionIndex >= 0 ? WorkshopActionsHeight : 0f;
        float diff = target - _wsActionHeight;
        if (Math.Abs(diff) < 0.5f) _wsActionHeight = target;
        else _wsActionHeight += diff * 0.3f;
        ApplyWorkshopActions();
        if (!_wsActionOpen || _wsActionIndex < 0) _wsActionsTimer.Stop();
    }

    private void ApplyWorkshopActions()
    {
        if (_wsActionsPanel == null || _wsList == null) return;
        int extra = _wsActionIndex >= 0 ? Math.Max(0, (int)Math.Round(_wsActionHeight)) : 0;
        _wsList.SetExpanded(_wsActionIndex, extra);
        if (_wsActionIndex < 0 || _wsActionIndex >= _wsList.Count || extra <= 0)
        {
            if (_wsActionsPanel.Visible) _wsActionsPanel.Visible = false;
            return;
        }
        var tile = _wsList.GetTileRectangle(_wsActionIndex);
        int top = tile.Bottom + 4;
        if (tile.IsEmpty || tile.Top < 0 || top + extra > _wsList.ClientSize.Height)
        {
            if (_wsActionsPanel.Visible) _wsActionsPanel.Visible = false;
            return;
        }
        var bounds = new Rectangle(_wsList.Left + tile.X, _wsList.Top + top, tile.Width, extra);
        if (_wsActionsPanel.Bounds != bounds) _wsActionsPanel.Bounds = bounds;
        if (!_wsActionsPanel.Visible)
        {
            _wsActionsPanel.Visible = true;
            _wsActionsPanel.BringToFront();
        }
    }

    private void ClearWorkshopThumbs()
    {
        foreach (var img in _wsImages.Values) img.Dispose();
        _wsImages.Clear();
    }

    private async Task LoadWorkshopThumbsAsync(List<WorkshopItem> items, int version, CancellationToken ct)
    {
        using var gate = new SemaphoreSlim(4);
        var tasks = items.Where(i => i.PreviewUrl.Length > 0).Select(async it =>
        {
            try
            {
                await gate.WaitAsync(ct);
                try
                {
                    using var img = await SteamWorkshop.FetchImageAsync(it.PreviewUrl, ct);
                    return (it.Id, Thumb: MakeWorkshopThumb(img, WorkshopList.ThumbSize));
                }
                finally
                {
                    gate.Release();
                }
            }
            catch
            {
                return (it.Id, Thumb: (Bitmap)null);
            }
        }).ToList();
        var result = await Task.WhenAll(tasks);
        if (IsDisposed || version != _wsVersion)
        {
            foreach (var (_, thumb) in result) thumb?.Dispose();
            return;
        }
        foreach (var (id, thumb) in result)
        {
            if (thumb == null) continue;
            if (_wsImages.Remove(id, out var old)) old.Dispose();
            _wsImages[id] = thumb;
        }
        _wsList.Invalidate();
    }

    private static Bitmap MakeWorkshopThumb(Image src, int size)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.FromArgb(10, 10, 13));
        float scale = Math.Min((float)size / src.Width, (float)size / src.Height);
        int w = Math.Max(1, (int)Math.Round(src.Width * scale));
        int h = Math.Max(1, (int)Math.Round(src.Height * scale));
        g.InterpolationMode = scale >= 1 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = scale >= 1 ? PixelOffsetMode.Half : PixelOffsetMode.Default;
        g.DrawImage(src, new Rectangle((size - w) / 2, (size - h) / 2, w, h));
        return bmp;
    }

    private void UpdateWorkshopNav()
    {
        bool has = _wsData != null;
        _wsPrev.Enabled = has && _wsData.Page > 1;
        _wsNext.Enabled = has && _wsData.Page < _wsData.TotalPages;
        if (!has)
        {
            _wsPageBox.Text = "";
            _wsPage.Text = Loc.T("из —", "of —");
        }
        else if (_wsData.Total == 0)
        {
            _wsPageBox.Text = "";
            _wsPage.Text = Loc.T("Ничего не найдено", "Nothing found");
        }
        else
        {
            _wsPageBox.Text = Math.Max(1, _wsData.Page).ToString();
            int pages = Math.Max(1, _wsData.TotalPages);
            _wsPage.Text = Loc.T($"из {pages}  ({_wsData.Total:N0})", $"of {pages}  ({_wsData.Total:N0})");
        }
    }

    private void GoToTypedWorkshopPage()
    {
        if (_wsData == null)
        {
            UpdateWorkshopNav();
            return;
        }
        if (!int.TryParse(_wsPageBox.Text.Trim(), out int page))
        {
            UpdateWorkshopNav();
            return;
        }
        page = Math.Clamp(page, 1, Math.Max(1, _wsData.TotalPages));
        if (page == Math.Max(1, _wsData.Page))
        {
            UpdateWorkshopNav();
            return;
        }
        LoadWorkshopPage(page);
    }

    private void SetWorkshopStatus(string text, bool error)
    {
        _wsStatus.Text = text;
        _wsStatus.ForeColor = error ? Theme.Danger : Dim;
    }

    private static HashSet<string> LibraryWorkshopIds()
    {
        var ids = new HashSet<string>();
        foreach (var s in SightStore.LoadAll())
            if (!string.IsNullOrEmpty(s.Settings.WorkshopId)) ids.Add(s.Settings.WorkshopId);
        return ids;
    }

    private void OnWorkshopSelected()
    {
        var it = _wsList.SelectedItem as WorkshopItem;
        bool has = it != null;
        _wsDownload.Enabled = has;
        _wsOpen.Enabled = has;
        if (!has)
        {
            _wsInfo.Text = _wsData != null && _wsData.Items.Count == 0 ? "" : Loc.T("Выберите прицел в каталоге.", "Select a crosshair in the catalog.");
            return;
        }
        var parts = new List<string> { it.Title, Loc.T("Подписок: ", "Subscriptions: ") + it.Subs.ToString("N0"), Loc.T("В избранном: ", "Favorites: ") + it.Favs.ToString("N0") };
        if (it.Tags.Length > 0) parts.Add(Loc.T("Теги: ", "Tags: ") + string.Join(", ", it.Tags));
        if (_wsLibrary.Contains(it.Id)) parts.Add(Loc.T("Уже в библиотеке", "Already in library"));
        _wsInfo.Text = string.Join("  ·  ", parts);
    }

    private void ApplyWorkshopMarks()
    {
        _wsLibrary = LibraryWorkshopIds();
        _wsList.Library = _wsLibrary;
        _wsList.Invalidate();
    }

    private async void DownloadSelectedWorkshop()
    {
        if (_wsList.SelectedItem is not WorkshopItem it) return;
        _wsDownload.Enabled = false;
        SetWorkshopStatus(Loc.T("Скачивание: ", "Downloading: ") + it.Title, false);
        try
        {
            string path = await SteamWorkshop.ImportItemAsync(it);
            if (IsDisposed) return;
            RefreshSights(path);
            ApplyWorkshopMarks();
            OnWorkshopSelected();
            SetWorkshopStatus(Loc.T("Добавлено в библиотеку: ", "Added to library: ") + Path.GetFileNameWithoutExtension(path), false);
        }
        catch (Exception ex)
        {
            if (!IsDisposed) SetWorkshopStatus(Loc.T("Не удалось скачать: ", "Download failed: ") + ex.Message, true);
        }
        finally
        {
            if (!IsDisposed) _wsDownload.Enabled = _wsList.SelectedItem != null;
        }
    }

    private void OpenSelectedInSteam()
    {
        if (_wsList.SelectedItem is not WorkshopItem it) return;
        if (!SteamWorkshop.OpenInSteam(it.Id)) SetWorkshopStatus(Loc.T("Не удалось открыть Steam.", "Could not open Steam."), true);
    }

    private void ImportFromSteam()
    {
        var paths = SteamWorkshop.ImportDownloaded();
        if (paths.Count == 0)
        {
            SetWorkshopStatus(Loc.T("В Steam нет скачанных прицелов HudSight.", "No downloaded HudSight crosshairs found in Steam."), false);
            return;
        }
        RefreshSights(paths[^1]);
        ApplyWorkshopMarks();
        OnWorkshopSelected();
        SetWorkshopStatus(Loc.T("Импортировано из Steam: ", "Imported from Steam: ") + paths.Count, false);
    }

    private Panel BuildOptionsTab()
    {
        var page = new Panel { BackColor = Bg, Padding = new Padding(22, 18, 22, 18) };
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            BackColor = Bg
        };

        var langGroup = Group(Loc.T("Язык", "Language"), 560);
        langGroup.Height = 78;
        langGroup.Controls.Add(new Label { Text = Loc.T("Язык интерфейса:", "Interface language:"), AutoSize = true, ForeColor = Dim, Location = new Point(16, 40) });
        var langCombo = new AimCombo { Width = 210, Location = new Point(186, 36) };
        langCombo.Items.AddRange(new object[] { "Русский", "English" });
        langCombo.SelectedIndex = Loc.IsEnglish ? 1 : 0;
        langCombo.SelectedIndexChanged += (_, _) =>
        {
            string lang = langCombo.SelectedIndex == 1 ? Loc.English : Loc.Russian;
            if (lang == Loc.Lang) return;
            AppConfig.Language = lang;
            AppConfig.Save();
            // отложенно: пересборка окна уничтожает сам ComboBox, который сейчас в обработчике
            BeginInvoke(new Action(() => LanguageChanged?.Invoke(this, EventArgs.Empty)));
        };
        langGroup.Controls.Add(langCombo);
        flow.Controls.Add(langGroup);

        var launch = Group(Loc.T("Запуск", "Startup"), 560);
        var cbAuto = Check(Loc.T("Запускать вместе с Windows", "Launch with Windows"), AppConfig.Autostart);
        cbAuto.CheckedChanged += (_, _) =>
        {
            AppConfig.Autostart = cbAuto.Checked;
            AppConfig.ApplyAutostart();
            AppConfig.Save();
        };
        var cbMin = Check(Loc.T("Запускать свёрнутым", "Start minimized"), AppConfig.StartMinimized);
        cbMin.CheckedChanged += (_, _) => { AppConfig.StartMinimized = cbMin.Checked; AppConfig.Save(); };
        var cbMinTray = Check(Loc.T("Сворачивать в трей", "Minimize to tray"), AppConfig.MinimizeToTray);
        cbMinTray.CheckedChanged += (_, _) => { AppConfig.MinimizeToTray = cbMinTray.Checked; AppConfig.Save(); };
        var cbCloseTray = Check(Loc.T("Закрывать в трей", "Close to tray"), AppConfig.CloseToTray);
        cbCloseTray.CheckedChanged += (_, _) => { AppConfig.CloseToTray = cbCloseTray.Checked; AppConfig.Save(); };
        launch.Controls.Add(cbAuto);
        launch.Controls.Add(cbMin);
        launch.Controls.Add(cbMinTray);
        launch.Controls.Add(cbCloseTray);
        int ly = 38;
        foreach (var cb in new[] { cbAuto, cbMin, cbMinTray, cbCloseTray })
        {
            cb.Location = new Point(16, ly);
            cb.Margin = Padding.Empty;
            ly += 28;
        }
        launch.Height = 158;

        var screenGroup = Group(Loc.T("Экран", "Display"), 560);
        screenGroup.Height = 78;
        screenGroup.Controls.Add(new Label { Text = Loc.T("Монитор для оверлея:", "Overlay monitor:"), AutoSize = true, ForeColor = Dim, Location = new Point(16, 40) });
        _displayCombo = new AimCombo { Width = 230, Location = new Point(186, 36) };
        for (int i = 0; i < Screen.AllScreens.Length; i++)
        {
            var b = Screen.AllScreens[i].Bounds;
            _displayCombo.Items.Add(Loc.T("Экран ", "Display ") + (i + 1) + " (" + b.Width + "x" + b.Height + ")");
        }
        _displayCombo.SelectedIndex = Math.Clamp(AppConfig.DisplayIndex, 0, Math.Max(0, _displayCombo.Items.Count - 1));
        _displayCombo.SelectedIndexChanged += (_, _) =>
        {
            AppConfig.DisplayIndex = Math.Max(0, _displayCombo.SelectedIndex);
            AppConfig.Save();
            _overlay.ApplySettings();
        };
        screenGroup.Controls.Add(_displayCombo);

        var switchGroup = Group(Loc.T("Смена прицела", "Crosshair switching"), 560);
        _switchKeys = new HotkeyBox { Width = 280 };
        _switchKeys.KeysChanged += (_, _) =>
        {
            AppConfig.SwitchKeys = _switchKeys.Value;
            AppConfig.Save();
            _overlay.SetSwitchKeys(AppConfig.SwitchKeys);
        };
        switchGroup.Controls.Add(new Label { Text = Loc.T("Горячая клавиша переключения на следующий прицел:", "Hotkey to switch to the next crosshair:"), AutoSize = true, ForeColor = Dim, Location = new Point(16, 36) });
        _switchKeys.Location = new Point(16, 60);
        switchGroup.Controls.Add(_switchKeys);
        switchGroup.Height = 100;

        var profilesGroup = Group(Loc.T("Профили игр", "Game profiles"), 560);
        profilesGroup.Controls.Add(new Label
        {
            Text = Loc.T("Прицел и его настройки включаются автоматически, когда активна игра (по процессу).", "Crosshair and its settings switch automatically when the game process is active."),
            AutoSize = true, ForeColor = Dim, Location = new Point(16, 36)
        });
        _profileProcCombo = new ComboBox { Location = new Point(16, 62), Width = 180, DropDownStyle = ComboBoxStyle.DropDown, AccessibleName = "profile-process" };
        _profileSightCombo = new AimCombo { Location = new Point(204, 63), Width = 196, Height = 28 };
        var addProfileBtn = new FlatButton { Text = Loc.T("Добавить", "Add"), Location = new Point(410, 62), Width = 134, Height = 28, Radius = 9 };
        addProfileBtn.Click += (_, _) => AddProfile();
        var profileShell = new InputShell { Location = new Point(16, 98), Size = new Size(528, 112), Fill = Theme.Control, Radius = 12, Padding = new Padding(6) };
        _profileList = new ListBox { Dock = DockStyle.Fill, BackColor = Theme.Control, ForeColor = TextCol, BorderStyle = BorderStyle.None };
        profileShell.Controls.Add(_profileList);
        var removeProfileBtn = new FlatButton { Text = Loc.T("Удалить", "Remove"), Location = new Point(16, 218), Width = 130, Height = 28, Radius = 9 };
        removeProfileBtn.Click += (_, _) => RemoveProfile();
        var refreshProcBtn = new FlatButton { Text = Loc.T("Обновить процессы", "Refresh processes"), Location = new Point(154, 218), Width = 170, Height = 28, Radius = 9 };
        refreshProcBtn.Click += (_, _) => FillProfileProcs();
        profilesGroup.Controls.Add(_profileProcCombo);
        profilesGroup.Controls.Add(_profileSightCombo);
        profilesGroup.Controls.Add(addProfileBtn);
        profilesGroup.Controls.Add(profileShell);
        profilesGroup.Controls.Add(removeProfileBtn);
        profilesGroup.Controls.Add(refreshProcBtn);
        profilesGroup.Height = 258;

        var procGroup = Group(Loc.T("Списки процессов", "Process lists"), 560);
        _rbBlack = new FlatRadio { Text = Loc.T("Чёрный список", "Blacklist"), AutoSize = true, Checked = !AppConfig.WhitelistMode, Location = new Point(16, 36), ForeColor = TextCol };
        _rbWhite = new FlatRadio { Text = Loc.T("Белый список", "Whitelist"), AutoSize = true, Checked = AppConfig.WhitelistMode, Location = new Point(176, 36), ForeColor = TextCol };
        _rbBlack.CheckedChanged += (_, _) => { if (_rbBlack.Checked) { AppConfig.WhitelistMode = false; AppConfig.Save(); ReloadProcList(); _overlay.ApplySettings(); } };
        _rbWhite.CheckedChanged += (_, _) => { if (_rbWhite.Checked) { AppConfig.WhitelistMode = true; AppConfig.Save(); ReloadProcList(); _overlay.ApplySettings(); } };
        _procLabel = new Label { AutoSize = true, ForeColor = Dim, Location = new Point(16, 64) };
        var listShell = new InputShell { Location = new Point(16, 88), Size = new Size(528, 150), Fill = Theme.Control, Radius = 12, Padding = new Padding(6) };
        _procList = new ListBox { Dock = DockStyle.Fill, BackColor = Theme.Control, ForeColor = TextCol, BorderStyle = BorderStyle.None };
        listShell.Controls.Add(_procList);
        _procCombo = new ComboBox { Location = new Point(16, 248), Width = 300, DropDownStyle = ComboBoxStyle.DropDown };
        AddOptBtn(procGroup, Loc.T("Добавить", "Add"), 328, 248, AddProc);
        AddOptBtn(procGroup, Loc.T("Удалить", "Remove"), 420, 248, RemoveProc);
        AddOptBtn(procGroup, Loc.T("Обновить", "Refresh"), 328, 286, FillProcCombo);
        procGroup.Controls.Add(_rbBlack);
        procGroup.Controls.Add(_rbWhite);
        procGroup.Controls.Add(_procLabel);
        procGroup.Controls.Add(listShell);
        procGroup.Controls.Add(_procCombo);
        procGroup.Height = 328;

        var libGroup = Group(Loc.T("Библиотека", "Library"), 560);
        libGroup.Height = 98;
        libGroup.Controls.Add(new Label
        {
            Text = Loc.T("Резервная копия прицелов и настроек (ZIP), папка data\\crosshairs.", "Backup of crosshairs and settings (ZIP), data\\crosshairs folder."),
            AutoSize = true, ForeColor = Dim, Location = new Point(16, 36)
        });
        AddOptBtn(libGroup, Loc.T("Экспорт ZIP", "Export ZIP"), 16, 58, ExportLibrary, 132);
        AddOptBtn(libGroup, Loc.T("Импорт ZIP", "Import ZIP"), 156, 58, ImportLibrary, 132);
        AddOptBtn(libGroup, Loc.T("Открыть папку", "Open folder"), 296, 58, () => LibraryTools.OpenFolder(SightStore.CrosshairDir), 150);

        flow.Controls.Add(launch);
        flow.Controls.Add(screenGroup);
        flow.Controls.Add(switchGroup);
        flow.Controls.Add(profilesGroup);
        flow.Controls.Add(procGroup);
        flow.Controls.Add(libGroup);
        page.Controls.Add(flow);
        ReloadProcList();
        FillProcCombo();
        ReloadProfiles();
        return page;
    }

    private void AddOptBtn(Control parent, string text, int x, int y, Action click, int width = 84)
    {
        var b = new FlatButton { Text = text, Location = new Point(x, y), Width = width, Height = 28, Radius = 9 };
        b.Click += (_, _) => click();
        parent.Controls.Add(b);
    }

    private void FillProfileProcs()
    {
        if (_profileProcCombo == null) return;
        string current = _profileProcCombo.Text;
        _profileProcCombo.Items.Clear();
        try
        {
            foreach (var name in System.Diagnostics.Process.GetProcesses()
                         .Select(p => { try { return p.ProcessName + ".exe"; } catch { return null; } })
                         .Where(n => !string.IsNullOrEmpty(n))
                         .Distinct(StringComparer.OrdinalIgnoreCase)
                         .OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
                _profileProcCombo.Items.Add(name);
        }
        catch
        {
            // Protected processes can fail enumeration; keep the partial list.
        }
        _profileProcCombo.Text = current;
    }

    private void FillProfileSights()
    {
        if (_profileSightCombo == null) return;
        string current = _profileSightCombo.SelectedItem as string;
        var names = SightStore.LoadAll().Select(s => s.Name).ToList();
        _profileSightCombo.Items.Clear();
        _profileSightCombo.Items.AddRange(names);
        int idx = names.FindIndex(n => string.Equals(n, current, StringComparison.OrdinalIgnoreCase));
        _profileSightCombo.SelectedIndex = names.Count == 0 ? -1 : (idx >= 0 ? idx : 0);
    }

    private void ReloadProfiles()
    {
        if (_profileList == null) return;
        FillProfileSights();
        FillProfileProcs();
        _profileList.BeginUpdate();
        _profileList.Items.Clear();
        foreach (var p in AppConfig.Profiles.OrderBy(p => p.Process, StringComparer.OrdinalIgnoreCase))
            _profileList.Items.Add(p.Process + "  →  " + p.SightName);
        _profileList.EndUpdate();
    }

    private void AddProfile()
    {
        string proc = (_profileProcCombo?.Text ?? "").Trim();
        string sight = _profileSightCombo?.SelectedItem as string;
        if (proc.Length == 0 || string.IsNullOrEmpty(sight)) return;
        AppConfig.SetProfile(proc, sight + ".png");
        AppConfig.Save();
        ReloadProfiles();
        _overlay.RefreshProfiles();
    }

    private void RemoveProfile()
    {
        if (_profileList?.SelectedItem == null) return;
        int idx = _profileList.SelectedIndex;
        var ordered = AppConfig.Profiles.OrderBy(p => p.Process, StringComparer.OrdinalIgnoreCase).ToList();
        if (idx < 0 || idx >= ordered.Count) return;
        AppConfig.Profiles.Remove(ordered[idx]);
        AppConfig.Save();
        ReloadProfiles();
        _overlay.RefreshProfiles();
    }

    private void ExportLibrary()
    {
        using var sfd = new SaveFileDialog
        {
            Filter = Loc.T("ZIP архив|*.zip", "ZIP archive|*.zip"),
            FileName = "AimCore-library-" + DateTime.Now.ToString("yyyyMMdd") + ".zip"
        };
        if (sfd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            int n = LibraryTools.ExportLibrary(sfd.FileName);
            MessageBox.Show(this, Loc.T("Экспортировано прицелов: ", "Exported crosshairs: ") + n, "AimCore", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.T("Не удалось экспортировать: ", "Export failed: ") + ex.Message, "AimCore", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ImportLibrary()
    {
        using var ofd = new OpenFileDialog { Filter = Loc.T("ZIP архив|*.zip", "ZIP archive|*.zip") };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        if (MessageBox.Show(this, Loc.T("Импорт заменит одноимённые прицелы в библиотеке. Продолжить?", "Import will overwrite same-named crosshairs in the library. Continue?"), "AimCore",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try
        {
            int n = LibraryTools.ImportLibrary(ofd.FileName);
            ReloadProfiles();
            _overlay.RefreshProfiles();
            RefreshSights(_current?.PngPath);
            MessageBox.Show(this, Loc.T("Импортировано прицелов: ", "Imported crosshairs: ") + n, "AimCore", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.T("Не удалось импортировать: ", "Import failed: ") + ex.Message, "AimCore", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static CardBox Group(string title, int width)
        => new() { Text = title, Width = width, Height = 120 };

    private static CheckBox Check(string text, bool value)
        => new FlatCheck { Text = text, AutoSize = true, Checked = value, ForeColor = TextCol, Margin = new Padding(8, 6, 0, 0) };

    private void ReloadProcList()
    {
        var list = AppConfig.WhitelistMode ? AppConfig.Whitelist : AppConfig.Blacklist;
        _procLabel.Text = AppConfig.WhitelistMode
            ? Loc.T("Прицел виден только в перечисленных процессах:", "Crosshair is visible only in the listed processes:")
            : Loc.T("Прицел скрыт в перечисленных процессах:", "Crosshair is hidden in the listed processes:");
        _procList.BeginUpdate();
        _procList.Items.Clear();
        foreach (var p in list) _procList.Items.Add(p);
        _procList.EndUpdate();
    }

    private void FillProcCombo()
    {
        string current = _procCombo.Text;
        _procCombo.Items.Clear();
        try
        {
            foreach (var name in System.Diagnostics.Process.GetProcesses()
                         .Select(p => { try { return p.ProcessName + ".exe"; } catch { return null; } })
                         .Where(n => !string.IsNullOrEmpty(n))
                         .Distinct(StringComparer.OrdinalIgnoreCase)
                         .OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
                _procCombo.Items.Add(name);
        }
        catch
        {
            // Process enumeration can fail on protected processes; partial list is fine.
        }
        _procCombo.Text = current;
    }

    private void AddProc()
    {
        string name = (_procCombo.Text ?? "").Trim().ToLowerInvariant();
        if (name.Length == 0) return;
        if (!name.EndsWith(".exe")) name += ".exe";
        var list = AppConfig.WhitelistMode ? AppConfig.Whitelist : AppConfig.Blacklist;
        if (!list.Contains(name)) list.Add(name);
        AppConfig.Save();
        ReloadProcList();
        _overlay.ApplySettings();
    }

    private void RemoveProc()
    {
        if (_procList.SelectedItem == null) return;
        string name = _procList.SelectedItem.ToString();
        var list = AppConfig.WhitelistMode ? AppConfig.Whitelist : AppConfig.Blacklist;
        list.Remove(name);
        AppConfig.Save();
        ReloadProcList();
        _overlay.ApplySettings();
    }

    private Panel BuildInfoTab()
    {
        var page = new Panel { BackColor = Bg, Padding = new Padding(26, 22, 26, 22) };
        var brand = new BrandMark { Dock = DockStyle.Top, Height = 78, TitleSize = 22f, Subtitle = "CROSSHAIR OVERLAY" };
        var updatePanel = new Panel { Dock = DockStyle.Top, Height = 66, BackColor = Bg };
        var verLabel = new Label { Text = Loc.T("Версия ", "Version ") + AppInfo.Version, AutoSize = true, ForeColor = Dim, Location = new Point(2, 7) };
        _updBtn = new FlatButton { Text = Loc.T("Проверить обновления", "Check for updates"), Location = new Point(120, 0), Width = 190, Height = 30, Radius = 15 };
        _updBtn.Click += async (_, _) => await CheckUpdatesAsync();
        _updDownload = new FlatButton { Text = Loc.T("Скачать", "Download"), Location = new Point(320, 0), Width = 110, Height = 30, Radius = 15, Tag = "accent", Visible = false };
        _updDownload.Click += (_, _) => OpenUpdate();
        _updStatus = new Label { Text = "", AutoSize = false, Location = new Point(2, 38), Size = new Size(700, 20), ForeColor = Dim, AutoEllipsis = true };
        updatePanel.Controls.Add(verLabel);
        updatePanel.Controls.Add(_updBtn);
        updatePanel.Controls.Add(_updDownload);
        updatePanel.Controls.Add(_updStatus);
        var text = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            UseMnemonic = false,
            ForeColor = Dim,
            Font = new Font("Segoe UI", 9.5f),
            Text =
                "made by Cryx & OpenCode\n\n" +
                Loc.T(
                    "Свободная реализация оверлея прицела без демо-ограничений и водяных знаков.\n\n" +
                    "Возможности:\n" +
                    "  • прозрачный оверлей поверх окон и безрамочных игр;\n" +
                    "  • библиотека прицелов, импорт PNG, избранное;\n" +
                    "  • каталог Steam Workshop: поиск, скачивание и импорт прицелов;\n" +
                    "  • редактор пикселей с разметкой центра экрана и генератор прицелов;\n" +
                    "  • масштаб, смещение, цветовая маска, наклон;\n" +
                    "  • горячие клавиши видимости и смены прицела;\n" +
                    "  • чёрный и белый списки процессов;\n" +
                    "  • автозапуск, трей, выбор монитора.\n\n" +
                    "Оверлей работает в оконном и безрамочном режиме, а также в полноэкранном режиме\n" +
                    "с включёнными оптимизациями полноэкранного режима (Fullscreen Optimizations).\n" +
                    "Для эксклюзивного полноэкранного режима переключите игру в безрамочное окно.\n\n" +
                    "Файлы настроек и прицелов находятся в папке data рядом с программой.",
                    "A free crosshair overlay with no demo limits and no watermarks.\n\n" +
                    "Features:\n" +
                    "  • transparent overlay over windows and borderless games;\n" +
                    "  • crosshair library, PNG import, favorites;\n" +
                    "  • Steam Workshop catalog: search, download and import crosshairs;\n" +
                    "  • pixel editor with a screen center guide and a crosshair generator;\n" +
                    "  • scale, offset, color tint, tilt;\n" +
                    "  • visibility hotkeys and crosshair switching;\n" +
                    "  • black and white process lists;\n" +
                    "  • autostart, tray, monitor selection.\n\n" +
                    "The overlay works in windowed and borderless modes, and in fullscreen mode\n" +
                    "with Fullscreen Optimizations enabled.\n" +
                    "For exclusive fullscreen, switch the game to borderless windowed mode.\n\n" +
                    "Settings and crosshair files are stored in the data folder next to the program.")
        };
        page.Controls.Add(text);
        page.Controls.Add(updatePanel);
        page.Controls.Add(brand);
        return page;
    }

    private async Task CheckUpdatesAsync()
    {
        if (_updBtn == null) return;
        _updBtn.Enabled = false;
        _updStatus.ForeColor = Dim;
        _updStatus.Text = Loc.T("Проверка обновлений…", "Checking for updates…");
        _updDownload.Visible = false;
        var r = await Updates.CheckAsync();
        if (IsDisposed) return;
        _updBtn.Enabled = true;
        if (!r.ok)
        {
            _updStatus.Text = Loc.T("Не удалось проверить: ", "Check failed: ") + r.error;
            return;
        }
        if (r.hasUpdate)
        {
            _updUrl = r.url;
            _updStatus.ForeColor = TextCol;
            _updStatus.Text = Loc.T("Доступна версия ", "Update available: ") + "v" + r.latest;
            _updDownload.Visible = true;
        }
        else
        {
            _updStatus.Text = Loc.T("Установлена последняя версия.", "You have the latest version.");
        }
    }

    private void OpenUpdate()
    {
        if (string.IsNullOrEmpty(_updUrl)) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_updUrl) { UseShellExecute = true });
        }
        catch
        {
            // Browser launch is best effort.
        }
    }
}


