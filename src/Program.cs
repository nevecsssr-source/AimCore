using System.Drawing.Drawing2D;

namespace AimCore;

static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Any(a => string.Equals(a, "--selftest", StringComparison.OrdinalIgnoreCase)))
        {
            SelfTest.Run();
            return;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetColorMode(SystemColorMode.Dark);

        using var mutex = new Mutex(true, "AimCore_SingleInstance", out bool created);
        if (!created) return;

        AppConfig.Load();
        if (AppConfig.Language.Length == 0)
        {
            using var langDialog = new LanguageDialog();
            if (langDialog.ShowDialog() != DialogResult.OK) return;
            AppConfig.Language = langDialog.SelectedLanguage;
            AppConfig.Save();
        }
        Loc.Set(AppConfig.Language);
        Application.Run(new TrayContext());
    }
}

sealed class TrayContext : ApplicationContext
{
    private MainForm _form;
    private readonly OverlayController _overlay;
    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _menu = new();
    private bool _quitting;

    public TrayContext()
    {
        _overlay = new OverlayController();
        _tray = new NotifyIcon
        {
            Icon = AppIcon.Create(),
            Text = "AimCore",
            Visible = true,
            ContextMenuStrip = _menu
        };
        _tray.DoubleClick += (_, _) => ShowForm();
        _menu.Opening += (_, _) => BuildMenuItems();
        AttachForm(new MainForm(_overlay, 0));
        _overlay.SetSwitchKeys(AppConfig.SwitchKeys);

        if (AppConfig.StartMinimized)
        {
            _form.ShowInTaskbar = false;
            _form.WindowState = FormWindowState.Minimized;
        }
        else
        {
            _form.Show();
        }

        _overlay.Start();
    }

    private void AttachForm(MainForm form)
    {
        _form = form;
        _overlay.NextSightRequested += form.SelectNextSight;
        _overlay.ProfileSightRequested += form.ApplyProfileSight;
        form.LanguageChanged += (_, _) => ReloadForLanguage();
        form.FormClosing += (_, e) =>
        {
            if (!_quitting && e.CloseReason == CloseReason.UserClosing && AppConfig.CloseToTray)
            {
                e.Cancel = true;
                form.Hide();
                form.ShowInTaskbar = false;
            }
        };
        form.FormClosed += (_, _) => { if (!_quitting && form == _form) Quit(); };
        form.Resize += (_, _) =>
        {
            if (form.WindowState == FormWindowState.Minimized && AppConfig.MinimizeToTray)
            {
                form.Hide();
                form.ShowInTaskbar = false;
            }
        };

        BuildMenuItems();
    }

    private void BuildMenuItems()
    {
        _menu.Items.Clear();
        _menu.Items.Add(Loc.T("Открыть настройки", "Open settings"), null, (_, _) => ShowForm());
        _menu.Items.Add(Loc.T("Показать / скрыть прицел", "Show / hide crosshair"), null, (_, _) => _overlay.ToggleVisible());
        var favorites = SightStore.LoadAll().Where(s => s.Settings.Favorite).OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (favorites.Count > 0)
        {
            var pick = new ToolStripMenuItem(Loc.T("Избранные прицелы", "Favorite crosshairs"));
            string current = _form?.CurrentSightFile;
            foreach (var s in favorites)
            {
                string path = s.PngPath;
                var item = new ToolStripMenuItem(s.Name)
                {
                    Checked = string.Equals(Path.GetFileName(path), current, StringComparison.OrdinalIgnoreCase)
                };
                item.Click += (_, _) => _form?.SelectSight(path);
                pick.DropDownItems.Add(item);
            }
            _menu.Items.Add(pick);
        }
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(Loc.T("Выход", "Exit"), null, (_, _) => Quit());
    }

    // Окно и меню трея пересобираются на новом языке; приложение продолжает работать.
    private void ReloadForLanguage()
    {
        var old = _form;
        bool wasVisible = old.Visible;
        _overlay.NextSightRequested -= old.SelectNextSight;
        _overlay.ProfileSightRequested -= old.ApplyProfileSight;
        Loc.Set(AppConfig.Language);
        AttachForm(new MainForm(_overlay, 2));
        old.Dispose();
        if (wasVisible)
        {
            _form.Show();
            _form.Activate();
        }
    }

    private void ShowForm()
    {
        _form.ShowInTaskbar = true;
        _form.Show();
        _form.WindowState = FormWindowState.Normal;
        _form.Activate();
    }

    private void Quit()
    {
        if (_quitting) return;
        _quitting = true;
        _tray.Visible = false;
        _tray.Dispose();
        _overlay.Dispose();
        ExitThread();
    }
}

static class AppIcon
{
    public static Icon Create()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.None;
            g.Clear(Color.Transparent);
            using var pen = new Pen(Color.White, 2f);
            g.DrawLine(pen, 16, 4, 16, 12);
            g.DrawLine(pen, 16, 20, 16, 28);
            g.DrawLine(pen, 4, 16, 12, 16);
            g.DrawLine(pen, 20, 16, 28, 16);
            using var brush = new SolidBrush(Color.White);
            g.FillRectangle(brush, 14, 14, 4, 4);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }
}

static class SelfTest
{
    public static void Run()
    {
        string logPath = Path.Combine(AppConfig.DataDir, "selftest.txt");
        var log = new List<string>();
        try
        {
            Directory.CreateDirectory(AppConfig.DataDir);
            AppConfig.Load();
            SightStore.EnsureDefaults();
            var sights = SightStore.LoadAll();
            if (sights.Count < SightStore.Defaults.Length)
                throw new Exception("defaults missing: " + sights.Count);
            log.Add("sights=" + sights.Count);

            var first = sights[0];
            first.Settings.Scale = 150;
            SightStore.SaveSettings(first);
            var reloaded = SightStore.LoadSettings(first.PngPath);
            if (reloaded.Scale != 150) throw new Exception("settings roundtrip failed");
            log.Add("settings roundtrip ok");

            using (var img = new Bitmap(first.PngPath))
            using (var frame = OverlayRenderer.Render(img, first.Settings, 512, 12))
            {
                int nonEmpty = 0;
                for (int y = 0; y < 512; y += 4)
                for (int x = 0; x < 512; x += 4)
                    if (frame.GetPixel(x, y).A > 0) nonEmpty++;
                if (nonEmpty == 0) throw new Exception("overlay render produced empty frame");
                log.Add("overlay pixels=" + nonEmpty);
                frame.Save(Path.Combine(AppConfig.DataDir, "selftest-frame.png"));
            }

            foreach (SightStyle style in Enum.GetValues<SightStyle>())
                using (var b = SightGenerator.Generate(64, style, 2, 18, 4, 3, true, Color.White, Color.White, Color.Black))
                    if (b.Width != 64) throw new Exception("generator failed for " + style);
            log.Add("generator styles ok");

            foreach (GenShape shape in Enum.GetValues<GenShape>())
                using (var b = SightGenerator.GenerateCustom(64, new GenOptions
                {
                    Shape = shape, Size = 14, Scale = 1.5f, FillColor = Color.FromArgb(0, 255, 210),
                    FillOpacity = 90, FillBlur = 1, OutlineThickness = 3, OutlineOpacity = 80, OutlineBlur = 1
                }))
                {
                    bool any = false;
                    for (int y = 0; y < 64 && !any; y++)
                    for (int x = 0; x < 64; x++)
                        if (b.GetPixel(x, y).A > 0) { any = true; break; }
                    if (!any || b.Width != 64) throw new Exception("constructor failed for " + shape);
                }
            using (var dot = SightGenerator.GenerateCustom(64, new GenOptions { Shape = GenShape.Dot, Size = 16, FillColor = Color.Cyan, OutlineColor = Color.Black, OutlineThickness = 2 }))
            {
                var center = dot.GetPixel(32, 32);
                var edge = dot.GetPixel(15, 32);
                if (center.A < 250 || center.R > 10 || center.B < 240 || edge.R > 10 || edge.A < 200)
                    throw new Exception("constructor dot/outline render failed");
            }
            log.Add("constructor generator ok");

            if (!ColorCode.TryParse("235 67 129", out var parsed) || parsed.R != 235 || parsed.G != 67 || parsed.B != 129 || parsed.A != 255)
                throw new Exception("color code triplet parse failed");
            if (!ColorCode.TryParse("#EB4381", out parsed) || parsed.R != 235 || parsed.G != 67 || parsed.B != 129)
                throw new Exception("color code hex parse failed");
            foreach (var c in new[] { Color.FromArgb(255, 255, 0, 0), Color.FromArgb(128, 235, 67, 129), Color.FromArgb(255, 10, 20, 30), Color.White, Color.Black })
            {
                var (h, sat, val) = ColorCode.ToHsv(c);
                var back = ColorCode.FromHsv(h, sat, val, c.A);
                if (Math.Abs(back.R - c.R) > 1 || Math.Abs(back.G - c.G) > 1 || Math.Abs(back.B - c.B) > 1 || back.A != c.A)
                    throw new Exception("hsv roundtrip failed for " + c);
            }
            log.Add("color code ok");

            using (var off = new Bitmap(16, 16))
            {
                using (var g = Graphics.FromImage(off))
                {
                    g.Clear(Color.Transparent);
                    using var b = new SolidBrush(Color.White);
                    g.FillRectangle(b, 11, 12, 2, 2);
                }
                using var centered = LibraryTools.CenterCrop(off);
                if (centered == null || centered.Width != 2 || centered.GetPixel(0, 0).A < 200)
                    throw new Exception("center crop failed");
            }
            var rel = Updates.ParseRelease("{\"tag_name\":\"AimCore_v9.9.9\",\"html_url\":\"https://example.invalid\"}");
            if (rel.Parts == null || rel.Parts[0] != 9 || !Updates.IsNewer(rel.Parts, AppInfo.VersionParts) || Updates.IsNewer(AppInfo.VersionParts, rel.Parts))
                throw new Exception("update version parse failed");
            string zipTest = Path.Combine(AppConfig.DataDir, "selftest-lib.zip");
            int exported = LibraryTools.ExportLibrary(zipTest);
            int imported = LibraryTools.ImportLibrary(zipTest);
            File.Delete(zipTest);
            if (exported < 1 || imported != exported) throw new Exception("library zip roundtrip failed");
            log.Add("library/update helpers ok");

            var num = new NumBox(0, 100, 20, 5);
            num.StepUp();
            if (num.Value != 25) throw new Exception("numbox step up failed");
            num.StepDown();
            if (num.Value != 20) throw new Exception("numbox step down failed");
            num.Value = 999;
            if (num.Value != 100) throw new Exception("numbox clamp max failed");
            num.Value = -50;
            if (num.Value != 0) throw new Exception("numbox clamp min failed");
            num.Reset();
            if (num.Value != 20) throw new Exception("numbox reset failed");
            var dec = new NumBox(0.1m, 8m, 1m, 0.1m, 1);
            dec.StepUp();
            if (dec.Value != 1.1m) throw new Exception("numbox decimal step failed");
            dec.Dispose();
            num.Dispose();
            log.Add("numbox ok");

            using (var src = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(src))
                {
                    g.Clear(Color.Transparent);
                    using var b = new SolidBrush(Color.FromArgb(255, 255, 0, 200));
                    g.FillRectangle(b, 14, 4, 4, 24);
                    g.FillRectangle(b, 4, 14, 24, 4);
                }
                var glowAuto = new SightSettings { GlowEnabled = true, GlowColorMode = 0, GlowLength = 24, GlowOpacity = 100, Scale = 100 };
                var auto = OverlayRenderer.ResolveGlowColor(src, glowAuto);
                if (auto.R < 220 || auto.G > 40 || auto.B < 170) throw new Exception("glow auto color failed: " + auto);
                var custom = new SightSettings
                {
                    GlowEnabled = true, GlowColorMode = 1, GlowColor = "#33CCFF", GlowLength = 24,
                    GlowOpacity = 100, GlowSaturation = 150, GlowBrightness = 110, Scale = 100
                };
                using var frame = OverlayRenderer.Render(src, custom, 256, 0);
                var center = frame.GetPixel(128, 128);
                if (center.R < 200 || center.G > 40 || center.B < 150) throw new Exception("glow covered crosshair center: " + center);
                var halo = frame.GetPixel(128 + 40, 128);
                if (halo.A < 15 || halo.B <= halo.R) throw new Exception("glow halo missing/wrong color: " + halo);
                using var noGlow = OverlayRenderer.Render(src, new SightSettings { Scale = 100 }, 256, 0);
                if (noGlow.GetPixel(128 + 40, 128).A != 0) throw new Exception("glow appeared while disabled");
            }
            log.Add("glow render ok");

            string inner = "{\"queries\":[{\"state\":{\"data\":{\"current_page\":1,\"total_pages\":2,\"total_count\":31,\"results\":[{\"publishedfileid\":\"123\",\"title\":\"test.png\",\"search_text\":\"\",\"subscriptions\":5,\"favorited\":2,\"preview_url\":\"https://example.invalid/p.png\",\"tags\":[{\"tag\":\"Cross\"}]}]}}}]}";
            string outer = "{\"renderContext\":{\"queryData\":" + System.Text.Json.JsonSerializer.Serialize(inner) + "}}";
            var wpage = SteamWorkshop.ParsePage("<script type=\"application/json\" id=\"valve-ssr-data\">" + outer + "</script>");
            if (wpage.Items.Count != 1 || wpage.Items[0].Id != "123" || wpage.Items[0].Title != "test.png" ||
                wpage.Items[0].Subs != 5 || wpage.Items[0].Tags.Length != 1 || wpage.Total != 31 || wpage.TotalPages != 2)
                throw new Exception("workshop parser failed");
            using (var tiny = new Bitmap(8, 8))
            using (var ms = new MemoryStream())
            {
                tiny.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                byte[] png = ms.ToArray();
                string ws1 = SteamWorkshop.ImportBytes(png, "ws-test", "123");
                string ws2 = SteamWorkshop.ImportBytes(png, "ws-other-name", "123");
                if (ws1 != ws2 || SightStore.LoadSettings(ws1).WorkshopId != "123")
                    throw new Exception("workshop import failed");
                SightStore.SaveSettings(ws1, new SightSettings());
                string ws3 = SteamWorkshop.ImportBytes(png, "ws-test", "456");
                if (ws3 != ws1 || SightStore.LoadSettings(ws1).WorkshopId != "456" ||
                    Directory.GetFiles(SightStore.CrosshairDir, "ws-test-*").Length != 0)
                    throw new Exception("workshop identical file adopt failed");
                File.Delete(ws1);
                File.Delete(Path.ChangeExtension(ws1, ".json"));
            }
            log.Add("workshop ok");

            string originalLanguage = AppConfig.Language;
            AppConfig.Language = Loc.English;
            AppConfig.Save();
            AppConfig.Load();
            if (AppConfig.Language != Loc.English) throw new Exception("language roundtrip failed");
            Loc.Set(AppConfig.Language);
            if (Loc.T("Выход", "Exit") != "Exit") throw new Exception("localization failed");
            Loc.Set(Loc.Russian);
            if (Loc.T("Выход", "Exit") != "Выход") throw new Exception("localization failed");
            AppConfig.Language = originalLanguage;
            AppConfig.Save();
            log.Add("config roundtrip ok");

            var originalProfiles = AppConfig.Profiles.ToList();
            AppConfig.SetProfile("selftest.exe", "cross-dot.png");
            AppConfig.Save();
            AppConfig.Load();
            bool profileOk = AppConfig.Profiles.Any(p => p.Process == "selftest.exe" && p.SightFile == "cross-dot.png");
            AppConfig.Profiles = originalProfiles;
            AppConfig.Save();
            if (!profileOk) throw new Exception("profile roundtrip failed");
            log.Add("profiles ok");

            File.WriteAllText(logPath, "SELFTEST OK\n" + string.Join('\n', log) + "\n");
        }
        catch (Exception ex)
        {
            File.WriteAllText(logPath, "SELFTEST FAIL\n" + ex + "\n");
        }
    }
}


