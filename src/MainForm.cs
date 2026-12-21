using System.Drawing.Drawing2D;

namespace AimCore;

sealed class PreviewBox : Control
{
    public SightSettings Settings;
    private Bitmap _source;

    public PreviewBox()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Color.FromArgb(30, 30, 34);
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
        g.Clear(BackColor);
        for (int y = 0; y < Height; y += 8)
        for (int x = 0; x < Width; x += 8)
        {
            using var b = new SolidBrush(((x / 8 + y / 8) & 1) == 0
                ? Color.FromArgb(38, 38, 42)
                : Color.FromArgb(46, 46, 50));
            g.FillRectangle(b, x, y, 8, 8);
        }
        if (_source == null || Settings == null) return;
        int side = Math.Min(Width, Height);
        using var frame = OverlayRenderer.Render(_source, Settings, side, 0);
        g.DrawImage(frame, new Rectangle(0, 0, side, side));
        using var center = new Pen(Color.FromArgb(140, 80, 220, 120), 1f);
        g.DrawLine(center, side / 2, 0, side / 2, side - 1);
        g.DrawLine(center, 0, side / 2, side - 1, side / 2);
    }
}

sealed class MainForm : Form
{
    private static readonly Color Bg = Theme.Bg;
    private static readonly Color PanelBg = Theme.Surface;
    private static readonly Color TextCol = Theme.Text;
    private static readonly Color Dim = Theme.Dim;

    private readonly OverlayController _overlay;
    private ListView _list;
    private ImageList _thumbs;
    private CheckBox _favOnly;
    private PreviewBox _preview;
    private Label _title;
    private NumericUpDown _scale, _offX, _offY, _leanAngle;
    private CheckBox _tint, _lean;
    private Button _tintBtn;
    private ComboBox _visMode, _displayCombo;
    private HotkeyBox _visKeys, _leanLeft, _leanRight, _switchKeys;
    private ListBox _procList;
    private ComboBox _procCombo;
    private RadioButton _rbBlack, _rbWhite;
    private Label _procLabel;
    private SplitContainer _split;
    private Button _favBtn;
    private Control[] _pages;
    private Button[] _navButtons;

    private List<SightInfo> _sights = new();
    private SightInfo _current;
    private bool _loading;
    private bool _refreshing;

    private WorkshopList _wsList;
    private readonly Dictionary<string, Bitmap> _wsImages = new();
    private HashSet<string> _wsLibrary = new();
    private TextBox _wsSearch;
    private ComboBox _wsSort;
    private FlatButton _wsPrev, _wsNext, _wsDownload, _wsOpen, _wsImportSteam;
    private Label _wsPage, _wsInfo, _wsStatus;
    private WorkshopPage _wsData;
    private CancellationTokenSource _wsCts;
    private int _wsVersion;
    private bool _wsLoaded;

    private const int WorkshopActionsHeight = 100;
    private static readonly Color WsSelectedBack = Color.FromArgb(52, 48, 110);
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

    public MainForm(OverlayController overlay)
    {
        _overlay = overlay;
        Text = "AimCore";
        ClientSize = new Size(960, 660);
        MinimumSize = new Size(900, 560);
        BackColor = Bg;
        ForeColor = TextCol;
        Font = new Font("Segoe UI", 9f);
        Icon = AppIcon.Create();

        _pages = new Control[] { BuildSightTab(), BuildWorkshopTab(), BuildOptionsTab(), BuildInfoTab() };
        var host = new Panel { Dock = DockStyle.Fill, BackColor = Bg };
        foreach (var p in _pages)
        {
            p.Dock = DockStyle.Fill;
            p.Visible = false;
            host.Controls.Add(p);
        }
        Controls.Add(host);
        Controls.Add(BuildSidebar());
        ShowPage(0);

        RefreshSights(AppConfig.SightName);
        _switchKeys.Value = AppConfig.SwitchKeys;
        _overlay.SetSwitchKeys(AppConfig.SwitchKeys);
        Theme.Apply(this);
    }

    private FlowLayoutPanel BuildSightActions()
    {
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true, BackColor = Bg, Padding = new Padding(4, 4, 4, 0)
        };
        AddToolBtn(actions, "Создать", true, () => RunEditor(null));
        AddToolBtn(actions, "Импорт", false, ImportSight);
        AddToolBtn(actions, "Изменить", false, () => { if (_current != null) RunEditor(_current.PngPath); });
        AddToolBtn(actions, "Удалить", false, DeleteSight);
        AddToolBtn(actions, "Переименовать", false, RenameSight);
        _favBtn = AddToolBtn(actions, "В избранное", false, ToggleFavorite);
        AddToolBtn(actions, "Стандартные", false, () => { SightStore.EnsureDefaults(); RefreshSights(_current?.PngPath); });
        return actions;
    }

    private Control BuildSidebar()
    {
        _navButtons = new FlatButton[4];
        var side = new Panel { Dock = DockStyle.Left, Width = 190, BackColor = Theme.TopBar, Padding = new Padding(10, 12, 10, 10) };
        var stack = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoScroll = false, BackColor = Theme.TopBar
        };

        stack.Controls.Add(new Label
        {
            Text = "AimCore", Width = 168, Height = 36, Margin = new Padding(0, 0, 0, 8),
            Font = new Font("Segoe UI Semibold", 12f), ForeColor = TextCol,
            TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(4, 0, 0, 0)
        });
        stack.Controls.Add(SectionLabel("БИБЛИОТЕКА"));
        stack.Controls.Add(NavButton("Прицел", 0));
        stack.Controls.Add(Divider());
        stack.Controls.Add(SectionLabel("STEAM"));
        stack.Controls.Add(NavButton("Мастерская", 1));
        stack.Controls.Add(Divider());
        stack.Controls.Add(SectionLabel("ПРИЛОЖЕНИЕ"));
        stack.Controls.Add(NavButton("Опции", 2));
        stack.Controls.Add(NavButton("Информация", 3));

        side.Controls.Add(stack);
        return side;
    }

    private static Label SectionLabel(string text) => new()
    {
        Text = text, Width = 168, Height = 24, Margin = new Padding(4, 8, 0, 2),
        Font = new Font("Segoe UI Semibold", 8f), ForeColor = Dim,
        TextAlign = ContentAlignment.MiddleLeft
    };

    private static Panel Divider() => new()
    {
        Width = 168, Height = 1, BackColor = Theme.Control, Margin = new Padding(4, 6, 0, 6)
    };

    private FlatButton NavButton(string text, int index)
    {
        var b = new FlatButton
        {
            Text = text, Width = 168, Height = 34, Margin = new Padding(0, 2, 0, 2), Tag = "nav"
        };
        b.Click += (_, _) => ShowPage(index);
        _navButtons[index] = b;
        return b;
    }

    private static FlatButton AddToolBtn(FlowLayoutPanel panel, string text, bool accent, Action click)
    {
        var b = new FlatButton
        {
            Text = text, AutoSize = true, MinimumSize = new Size(0, 30),
            Padding = new Padding(7, 2, 7, 2), Margin = new Padding(0, 0, 4, 4)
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
            MessageBox.Show(this, "Не удалось открыть редактор:\n" + ex.Message, "AimCore",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ShowPage(int index)
    {
        for (int i = 0; i < _pages.Length; i++) _pages[i].Visible = i == index;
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
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _split.Panel2MinSize = 410;
        _splitReady = true;
        ApplySightSplit();
    }

    // Правая панель настроек держит сохранённую долю ширины; сплиттер остаётся перетаскиваемым.
    private void ApplySightSplit()
    {
        if (_split == null) return;
        int usable = _split.Width - _split.SplitterWidth;
        if (usable <= 0) return;
        int minLeft = _split.Panel1MinSize;
        int maxLeft = Math.Max(minLeft, usable - _split.Panel2MinSize);
        int dist = Math.Clamp((int)Math.Round(usable * AppConfig.SightSplitRatio), minLeft, maxLeft);
        if (_split.SplitterDistance == dist) return;
        _applyingSplit = true;
        try { _split.SplitterDistance = dist; } catch { }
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
        if (_list == null || _list.Items.Count == 0) return;
        int idx = _list.SelectedIndices.Count > 0 ? _list.SelectedIndices[0] : -1;
        int next = (idx + 1) % _list.Items.Count;
        _list.Items[next].Selected = true;
        _list.Items[next].Focused = true;
        _list.EnsureVisible(next);
    }

    private Panel BuildSightTab()
    {
        var page = new Panel { BackColor = Bg, Padding = new Padding(8) };
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            SplitterDistance = 340,
            Panel1MinSize = 260,
            BackColor = Bg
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

        var left = new Panel { Dock = DockStyle.Fill, BackColor = Bg };
        _thumbs = new ImageList { ImageSize = new Size(64, 64), ColorDepth = ColorDepth.Depth32Bit };
        _list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.LargeIcon,
            MultiSelect = false,
            HideSelection = false,
            BackColor = PanelBg,
            ForeColor = TextCol,
            BorderStyle = BorderStyle.None,
            LargeImageList = _thumbs
        };
        _list.SelectedIndexChanged += (_, _) => OnSightSelected();
        _favOnly = new CheckBox
        {
            Text = "Только избранные",
            Dock = DockStyle.Top,
            Height = 26,
            ForeColor = TextCol
        };
        _favOnly.CheckedChanged += (_, _) => RefreshSights(_current?.PngPath);

        left.Controls.Add(_list);
        left.Controls.Add(_favOnly);
        left.Controls.Add(BuildSightActions());

        var right = new Panel { Dock = DockStyle.Fill, BackColor = Bg, AutoScroll = true };
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            BackColor = Bg
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        _scale = Num(10, 1000, 100, 5);
        _offX = Num(-2000, 2000, 0, 1);
        _offY = Num(-2000, 2000, 0, 1);
        _leanAngle = Num(0, 90, 30, 1);

        _tint = new CheckBox { Text = "Включить", AutoSize = true, ForeColor = TextCol };
        _tintBtn = new FlatButton { Width = 32, Height = 22, Radius = 4, BackColor = Color.White, Tag = Color.White };
        _tintBtn.Click += (_, _) => PickTint();
        var tintRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = PanelBg };
        tintRow.Controls.Add(_tint);
        tintRow.Controls.Add(_tintBtn);

        _visKeys = new HotkeyBox { Width = 190 };
        _visMode = new ComboBox { Width = 190, DropDownStyle = ComboBoxStyle.DropDownList };
        _visMode.Items.AddRange(new object[] { "По нажатию", "Удержание", "Инверсия удержания" });
        _visMode.SelectedIndex = 0;

        _lean = new CheckBox { Text = "Наклон прицела", AutoSize = true, ForeColor = TextCol };
        _leanLeft = new HotkeyBox { Width = 190 };
        _leanRight = new HotkeyBox { Width = 190 };

        Row(table, "Масштаб, %", _scale);
        Row(table, "Смещение X", _offX);
        Row(table, "Смещение Y", _offY);
        Row(table, "Цветовая маска", tintRow);
        Row(table, "Клавиша видимости", _visKeys);
        Row(table, "Режим видимости", _visMode);
        Row(table, "", _lean);
        Row(table, "Угол наклона", _leanAngle);
        Row(table, "Наклон влево", _leanLeft);
        Row(table, "Наклон вправо", _leanRight);
        var reset = new FlatButton { Text = "Сбросить настройки прицела", AutoSize = true, MinimumSize = new Size(0, 28), Padding = new Padding(8, 2, 8, 2) };
        reset.Click += (_, _) => ResetSightSettings();
        Row(table, "", reset);

        _title = new Label
        {
            Dock = DockStyle.Top,
            Height = 30,
            Font = new Font("Segoe UI Semibold", 11f),
            ForeColor = TextCol,
            Text = "—"
        };
        var previewHost = new Panel { Dock = DockStyle.Top, Height = 220, BackColor = Bg };
        _preview = new PreviewBox { Dock = DockStyle.Left, Width = 220, BackColor = PanelBg };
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

    private void PickTint()
    {
        if (_current == null) return;
        using var dlg = new ColorDialog { Color = OverlayRenderer.ParseColor(_current.Settings.TintColor), FullOpen = true };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        _current.Settings.TintColor = "#" + dlg.Color.R.ToString("X2") + dlg.Color.G.ToString("X2") + dlg.Color.B.ToString("X2");
        _tintBtn.BackColor = dlg.Color;
        _tintBtn.Tag = dlg.Color;
        SightStore.SaveSettings(_current);
        _overlay.ApplySettings();
        _preview.Invalidate();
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
        if (_refreshing || _list.SelectedItems.Count == 0) return;
        var s = (SightInfo)_list.SelectedItems[0].Tag;
        _current = s;
        AppConfig.SightName = s.Name + ".png";
        AppConfig.Save();
        _title.Text = s.Name;
        if (_favBtn != null) _favBtn.Text = s.Settings.Favorite ? "Из избранного" : "В избранное";
        LoadControls();
        _overlay.SetSight(s);
        _preview.SetSight(s.PngPath, s.Settings);
    }

    private void RefreshSights(string select)
    {
        _refreshing = true;
        string wanted = select ?? _current?.PngPath ?? AppConfig.SightName;
        _sights = SightStore.LoadAll();

        var oldThumbs = _thumbs;
        _thumbs = new ImageList { ImageSize = new Size(64, 64), ColorDepth = ColorDepth.Depth32Bit };
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var s in _sights)
        {
            if (_favOnly.Checked && !s.Settings.Favorite) continue;
            try
            {
                using var src = new Bitmap(s.PngPath);
                _thumbs.Images.Add(s.PngPath, new Bitmap(src, 64, 64));
            }
            catch
            {
                continue;
            }
            var item = new ListViewItem(s.Settings.Favorite ? "★ " + s.Name : s.Name)
            {
                ImageKey = s.PngPath,
                Tag = s,
                ToolTipText = s.Name
            };
            _list.Items.Add(item);
        }
        _list.LargeImageList = _thumbs;
        _list.EndUpdate();
        oldThumbs?.Dispose();

        ListViewItem target = _list.Items.Cast<ListViewItem>()
            .FirstOrDefault(i => string.Equals(((SightInfo)i.Tag).PngPath, wanted, StringComparison.OrdinalIgnoreCase)
                                 || string.Equals(((SightInfo)i.Tag).Name + ".png", wanted, StringComparison.OrdinalIgnoreCase))
            ?? _list.Items.Cast<ListViewItem>().FirstOrDefault();

        _refreshing = false;
        if (target != null)
        {
            target.Selected = true;
            target.Focused = true;
            _list.EnsureVisible(target.Index);
            OnSightSelected();
        }
        else
        {
            _current = null;
            _title.Text = "Нет прицелов";
            _preview.SetSight(null, null);
        }
    }

    private void ImportSight()
    {
        using var ofd = new OpenFileDialog { Filter = "PNG изображение|*.png" };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        Directory.CreateDirectory(SightStore.CrosshairDir);
        string name = Path.GetFileNameWithoutExtension(ofd.FileName);
        string target = Path.Combine(SightStore.CrosshairDir, name + ".png");
        int n = 2;
        while (File.Exists(target))
            target = Path.Combine(SightStore.CrosshairDir, name + "-" + n++ + ".png");
        File.Copy(ofd.FileName, target);
        SightStore.EnsureSettings(target);
        RefreshSights(target);
    }

    private void DeleteSight()
    {
        if (_current == null) return;
        if (MessageBox.Show(this, "Удалить прицел \"" + _current.Name + "\"?", "AimCore",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try
        {
            File.Delete(_current.PngPath);
            if (File.Exists(_current.SettingsPath)) File.Delete(_current.SettingsPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Не удалось удалить: " + ex.Message, "AimCore",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        _current = null;
        RefreshSights(null);
    }

    private void RenameSight()
    {
        if (_current == null) return;
        string name = InputDialog.Show(this, "Переименовать", "Новое имя:", _current.Name);
        if (string.IsNullOrWhiteSpace(name) || name == _current.Name) return;
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            MessageBox.Show(this, "Недопустимое имя.", "AimCore", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        string target = Path.Combine(SightStore.CrosshairDir, name + ".png");
        if (File.Exists(target))
        {
            MessageBox.Show(this, "Такое имя уже занято.", "AimCore", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        try
        {
            File.Move(_current.PngPath, target);
            if (File.Exists(_current.SettingsPath))
                File.Move(_current.SettingsPath, Path.ChangeExtension(target, ".json"));
            SightStore.EnsureSettings(target);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Не удалось переименовать: " + ex.Message, "AimCore",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        AppConfig.SightName = name + ".png";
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

    private static NumericUpDown Num(int min, int max, int value, int step)
        => new() { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), Increment = step, Width = 190 };

    private static void Row(TableLayoutPanel table, string label, Control c)
    {
        int row = table.RowCount;
        table.RowCount = row + 1;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(new Label
        {
            Text = label,
            AutoSize = true,
            ForeColor = TextCol,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 8, 8, 0)
        }, 0, row);
        c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        c.Margin = new Padding(0, 4, 0, 4);
        table.Controls.Add(c, 1, row);
    }

    private Panel BuildWorkshopTab()
    {
        var page = new Panel { BackColor = Bg, Padding = new Padding(10) };

        var top = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = Bg };
        var searchBox = new Panel { Location = new Point(0, 6), Size = new Size(230, 28), BackColor = Theme.Control };
        _wsSearch = new TextBox { Location = new Point(8, 5), Width = 214, BorderStyle = BorderStyle.None, PlaceholderText = "Поиск по названию…" };
        searchBox.Click += (_, _) => _wsSearch.Focus();
        searchBox.Controls.Add(_wsSearch);
        _wsSearch.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            LoadWorkshopPage(1);
        };
        var find = new FlatButton { Text = "Найти", Location = new Point(238, 5), Size = new Size(76, 30), Tag = "accent" };
        find.Click += (_, _) => LoadWorkshopPage(1);
        _wsSort = new ComboBox { Location = new Point(326, 8), Width = 190, DropDownStyle = ComboBoxStyle.DropDownList };
        _wsSort.Items.AddRange(new object[] { "Популярные за неделю", "Лучшие за всё время", "Новые" });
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
            AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Text = "Выберите прицел в каталоге."
        };

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 42, BackColor = Bg };
        _wsPrev = new FlatButton { Text = "◀", Location = new Point(0, 6), Size = new Size(36, 30) };
        _wsNext = new FlatButton { Text = "▶", Location = new Point(226, 6), Size = new Size(36, 30) };
        _wsPage = new Label
        {
            Location = new Point(42, 6), Size = new Size(178, 30), ForeColor = Dim,
            TextAlign = ContentAlignment.MiddleCenter, Text = "Стр. —"
        };
        _wsPrev.Click += (_, _) => { if (_wsData != null && _wsData.Page > 1) LoadWorkshopPage(_wsData.Page - 1); };
        _wsNext.Click += (_, _) => { if (_wsData != null && _wsData.Page < _wsData.TotalPages) LoadWorkshopPage(_wsData.Page + 1); };
        bottom.Controls.Add(_wsPrev);
        bottom.Controls.Add(_wsPage);
        bottom.Controls.Add(_wsNext);

        _wsActionsPanel = new Panel { Visible = false, BackColor = WsSelectedBack };
        var actions = new FlowLayoutPanel
        {
            Location = new Point(4, 4), Size = new Size(120, 92), FlowDirection = FlowDirection.TopDown,
            WrapContents = false, BackColor = WsSelectedBack
        };
        var actionFont = new Font("Segoe UI", 8.25f);
        _wsImportSteam = new FlatButton { Text = "Импорт из Steam", Size = new Size(120, 28), Font = actionFont, Margin = new Padding(0, 0, 0, 4) };
        _wsOpen = new FlatButton { Text = "Открыть в Steam", Size = new Size(120, 28), Font = actionFont, Margin = new Padding(0, 0, 0, 4), Enabled = false };
        _wsDownload = new FlatButton { Text = "Скачать в библиотеку", Size = new Size(120, 28), Font = actionFont, Margin = new Padding(0, 0, 0, 4), Tag = "accent", Enabled = false };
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
        SetWorkshopStatus("Загрузка каталога…", false);
        _wsSearch.Enabled = false;
        _wsSort.Enabled = false;
        _wsPrev.Enabled = false;
        _wsNext.Enabled = false;
        try
        {
            var data = await SteamWorkshop.BrowseAsync(search, sort, page, cts.Token);
            if (IsDisposed || version != _wsVersion) return;
            _wsData = data;
            ShowWorkshopItems(data, cts.Token);
            UpdateWorkshopNav();
            SetWorkshopStatus(data.Items.Count == 0 ? "Ничего не найдено" : "", false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            if (IsDisposed || version != _wsVersion) return;
            SetWorkshopStatus("Не удалось загрузить: " + ex.Message, true);
            if (_wsData == null) _wsInfo.Text = "Каталог недоступен. Проверьте подключение к интернету и нажмите «Найти».";
        }
        finally
        {
            if (!IsDisposed && version == _wsVersion)
            {
                _wsSearch.Enabled = true;
                _wsSort.Enabled = true;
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
        g.Clear(Color.FromArgb(24, 24, 28));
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
        _wsPage.Text = !has ? "Стр. —"
            : _wsData.Total == 0 ? "Ничего не найдено"
            : $"Стр. {Math.Max(1, _wsData.Page)} из {Math.Max(1, _wsData.TotalPages)}  ({_wsData.Total:N0})";
    }

    private void SetWorkshopStatus(string text, bool error)
    {
        _wsStatus.Text = text;
        _wsStatus.ForeColor = error ? Color.FromArgb(240, 120, 120) : Dim;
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
            _wsInfo.Text = _wsData != null && _wsData.Items.Count == 0 ? "" : "Выберите прицел в каталоге.";
            return;
        }
        var parts = new List<string> { it.Title, "Подписок: " + it.Subs.ToString("N0"), "В избранном: " + it.Favs.ToString("N0") };
        if (it.Tags.Length > 0) parts.Add("Теги: " + string.Join(", ", it.Tags));
        if (_wsLibrary.Contains(it.Id)) parts.Add("Уже в библиотеке");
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
        SetWorkshopStatus("Скачивание: " + it.Title, false);
        try
        {
            string path = await SteamWorkshop.ImportItemAsync(it);
            if (IsDisposed) return;
            RefreshSights(path);
            ApplyWorkshopMarks();
            OnWorkshopSelected();
            SetWorkshopStatus("Добавлено в библиотеку: " + Path.GetFileNameWithoutExtension(path), false);
        }
        catch (Exception ex)
        {
            if (!IsDisposed) SetWorkshopStatus("Не удалось скачать: " + ex.Message, true);
        }
        finally
        {
            if (!IsDisposed) _wsDownload.Enabled = _wsList.SelectedItem != null;
        }
    }

    private void OpenSelectedInSteam()
    {
        if (_wsList.SelectedItem is not WorkshopItem it) return;
        if (!SteamWorkshop.OpenInSteam(it.Id)) SetWorkshopStatus("Не удалось открыть Steam.", true);
    }

    private void ImportFromSteam()
    {
        var paths = SteamWorkshop.ImportDownloaded();
        if (paths.Count == 0)
        {
            SetWorkshopStatus("В Steam нет скачанных прицелов HudSight.", false);
            return;
        }
        RefreshSights(paths[^1]);
        ApplyWorkshopMarks();
        OnWorkshopSelected();
        SetWorkshopStatus("Импортировано из Steam: " + paths.Count, false);
    }

    private Panel BuildOptionsTab()
    {
        var page = new Panel { BackColor = Bg, Padding = new Padding(12) };
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            BackColor = Bg
        };

        var launch = Group("Запуск", 420);
        var cbAuto = Check("Запускать вместе с Windows", AppConfig.Autostart);
        cbAuto.CheckedChanged += (_, _) =>
        {
            AppConfig.Autostart = cbAuto.Checked;
            AppConfig.ApplyAutostart();
            AppConfig.Save();
        };
        var cbMin = Check("Запускать свёрнутым", AppConfig.StartMinimized);
        cbMin.CheckedChanged += (_, _) => { AppConfig.StartMinimized = cbMin.Checked; AppConfig.Save(); };
        var cbMinTray = Check("Сворачивать в трей", AppConfig.MinimizeToTray);
        cbMinTray.CheckedChanged += (_, _) => { AppConfig.MinimizeToTray = cbMinTray.Checked; AppConfig.Save(); };
        var cbCloseTray = Check("Закрывать в трей", AppConfig.CloseToTray);
        cbCloseTray.CheckedChanged += (_, _) => { AppConfig.CloseToTray = cbCloseTray.Checked; AppConfig.Save(); };
        launch.Controls.Add(cbAuto);
        launch.Controls.Add(cbMin);
        launch.Controls.Add(cbMinTray);
        launch.Controls.Add(cbCloseTray);
        int ly = 28;
        foreach (var cb in new[] { cbAuto, cbMin, cbMinTray, cbCloseTray })
        {
            cb.Location = new Point(12, ly);
            cb.Margin = Padding.Empty;
            ly += 26;
        }
        launch.Height = 138;

        var screenGroup = Group("Экран", 420);
        screenGroup.Height = 68;
        screenGroup.Controls.Add(new Label { Text = "Монитор для оверлея:", AutoSize = true, ForeColor = Dim, Location = new Point(10, 34) });
        _displayCombo = new ComboBox { Width = 240, DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(170, 30) };
        for (int i = 0; i < Screen.AllScreens.Length; i++)
        {
            var b = Screen.AllScreens[i].Bounds;
            _displayCombo.Items.Add("Экран " + (i + 1) + " (" + b.Width + "x" + b.Height + ")");
        }
        _displayCombo.SelectedIndex = Math.Clamp(AppConfig.DisplayIndex, 0, Math.Max(0, _displayCombo.Items.Count - 1));
        _displayCombo.SelectedIndexChanged += (_, _) =>
        {
            AppConfig.DisplayIndex = Math.Max(0, _displayCombo.SelectedIndex);
            AppConfig.Save();
            _overlay.ApplySettings();
        };
        screenGroup.Controls.Add(_displayCombo);

        var switchGroup = Group("Смена прицела", 420);
        _switchKeys = new HotkeyBox { Width = 260 };
        _switchKeys.KeysChanged += (_, _) =>
        {
            AppConfig.SwitchKeys = _switchKeys.Value;
            AppConfig.Save();
            _overlay.SetSwitchKeys(AppConfig.SwitchKeys);
        };
        switchGroup.Controls.Add(new Label { Text = "Горячая клавиша переключения на следующий прицел:", AutoSize = true, ForeColor = Dim, Location = new Point(10, 28) });
        _switchKeys.Location = new Point(10, 52);
        switchGroup.Controls.Add(_switchKeys);
        switchGroup.Height = 90;

        var procGroup = Group("Списки процессов", 560);
        _rbBlack = new RadioButton { Text = "Чёрный список", AutoSize = true, Checked = !AppConfig.WhitelistMode, Location = new Point(10, 28), ForeColor = TextCol };
        _rbWhite = new RadioButton { Text = "Белый список", AutoSize = true, Checked = AppConfig.WhitelistMode, Location = new Point(150, 28), ForeColor = TextCol };
        _rbBlack.CheckedChanged += (_, _) => { if (_rbBlack.Checked) { AppConfig.WhitelistMode = false; AppConfig.Save(); ReloadProcList(); _overlay.ApplySettings(); } };
        _rbWhite.CheckedChanged += (_, _) => { if (_rbWhite.Checked) { AppConfig.WhitelistMode = true; AppConfig.Save(); ReloadProcList(); _overlay.ApplySettings(); } };
        _procLabel = new Label { AutoSize = true, ForeColor = Dim, Location = new Point(10, 54) };
        _procList = new ListBox { Location = new Point(10, 76), Size = new Size(520, 150), BackColor = Bg, ForeColor = TextCol, BorderStyle = BorderStyle.None };
        _procCombo = new ComboBox { Location = new Point(10, 234), Width = 300, DropDownStyle = ComboBoxStyle.DropDown };
        AddOptBtn(procGroup, "Добавить", 320, 234, AddProc);
        AddOptBtn(procGroup, "Удалить", 410, 234, RemoveProc);
        AddOptBtn(procGroup, "Обновить", 320, 270, FillProcCombo);
        procGroup.Controls.Add(_rbBlack);
        procGroup.Controls.Add(_rbWhite);
        procGroup.Controls.Add(_procLabel);
        procGroup.Controls.Add(_procList);
        procGroup.Controls.Add(_procCombo);
        procGroup.Height = 308;

        flow.Controls.Add(launch);
        flow.Controls.Add(screenGroup);
        flow.Controls.Add(switchGroup);
        flow.Controls.Add(procGroup);
        page.Controls.Add(flow);
        ReloadProcList();
        FillProcCombo();
        return page;
    }

    private void AddOptBtn(Control parent, string text, int x, int y, Action click)
    {
        var b = new FlatButton { Text = text, Location = new Point(x, y), Width = 84, Height = 28 };
        b.Click += (_, _) => click();
        parent.Controls.Add(b);
    }

    private static CardBox Group(string title, int width)
        => new() { Text = title, Width = width, Height = 120 };

    private static CheckBox Check(string text, bool value)
        => new() { Text = text, AutoSize = true, Checked = value, ForeColor = TextCol, Margin = new Padding(8, 6, 0, 0) };

    private void ReloadProcList()
    {
        var list = AppConfig.WhitelistMode ? AppConfig.Whitelist : AppConfig.Blacklist;
        _procLabel.Text = AppConfig.WhitelistMode
            ? "Прицел виден только в перечисленных процессах:"
            : "Прицел скрыт в перечисленных процессах:";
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
        var page = new Panel { BackColor = Bg, Padding = new Padding(18) };
        var text = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            UseMnemonic = false,
            ForeColor = TextCol,
            Text =
                "AimCore\n" +
                "made by Cryx & OpenCode\n\n" +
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
                "Файлы настроек и прицелов находятся в папке data рядом с программой."
        };
        page.Controls.Add(text);
        return page;
    }
}


