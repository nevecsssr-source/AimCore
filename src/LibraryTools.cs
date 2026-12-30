using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AimCore;

static class LibraryTools
{
    public static string UniqueTarget(string baseName)
    {
        Directory.CreateDirectory(SightStore.CrosshairDir);
        string name = new string((baseName ?? "").Trim().Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch).ToArray());
        if (name.Length == 0) name = "crosshair";
        if (name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        string target = Path.Combine(SightStore.CrosshairDir, name + ".png");
        int n = 2;
        while (File.Exists(target)) target = Path.Combine(SightStore.CrosshairDir, name + "-" + n++ + ".png");
        return target;
    }

    public static string ImportFile(string source)
    {
        string target = UniqueTarget(Path.GetFileNameWithoutExtension(source));
        File.Copy(source, target);
        SightStore.EnsureSettings(target);
        return target;
    }

    public static string ImportBitmap(Bitmap bmp, string baseName)
    {
        string target = UniqueTarget(baseName);
        bmp.Save(target, ImageFormat.Png);
        SightStore.EnsureSettings(target);
        return target;
    }

    // Trims transparent margins and puts the visible pixels in the center of a square canvas.
    public static Bitmap CenterCrop(Bitmap src)
    {
        if (src == null) return null;
        int minX = src.Width, minY = src.Height, maxX = -1, maxY = -1;
        for (int y = 0; y < src.Height; y++)
        for (int x = 0; x < src.Width; x++)
        {
            if (src.GetPixel(x, y).A <= 8) continue;
            if (x < minX) minX = x;
            if (x > maxX) maxX = x;
            if (y < minY) minY = y;
            if (y > maxY) maxY = y;
        }
        if (maxX < 0) return null;
        int bw = maxX - minX + 1, bh = maxY - minY + 1;
        int side = Math.Max(bw, bh);
        var result = new Bitmap(side, side, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(result);
        g.Clear(Color.Transparent);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        int ox = (side - bw) / 2 - minX, oy = (side - bh) / 2 - minY;
        g.DrawImage(src, new Rectangle(ox, oy, src.Width, src.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel);
        return result;
    }

    public static bool AutoCenter(string pngPath, SightSettings settings)
    {
        Bitmap centered;
        using (var src = new Bitmap(pngPath)) centered = CenterCrop(src);
        if (centered == null) return false;
        using (centered)
        {
            string tmp = pngPath + ".tmp";
            centered.Save(tmp, ImageFormat.Png);
            File.Move(tmp, pngPath, true);
        }
        if (settings != null)
        {
            settings.OffsetX = 0;
            settings.OffsetY = 0;
            SightStore.SaveSettings(pngPath, settings);
        }
        return true;
    }

    public static int ExportLibrary(string zipPath)
    {
        if (File.Exists(zipPath)) File.Delete(zipPath);
        Directory.CreateDirectory(SightStore.CrosshairDir);
        int count = 0;
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (var f in Directory.GetFiles(SightStore.CrosshairDir))
        {
            string ext = Path.GetExtension(f).ToLowerInvariant();
            if (ext != ".png" && ext != ".json") continue;
            zip.CreateEntryFromFile(f, "crosshairs/" + Path.GetFileName(f), CompressionLevel.Optimal);
            if (ext == ".png") count++;
        }
        if (File.Exists(AppConfig.ProfilesPath))
            zip.CreateEntryFromFile(AppConfig.ProfilesPath, "profiles.txt", CompressionLevel.Optimal);
        return count;
    }

    public static int ImportLibrary(string zipPath)
    {
        Directory.CreateDirectory(SightStore.CrosshairDir);
        int count = 0;
        var importedProfiles = new List<GameProfile>();
        using (var zip = ZipFile.OpenRead(zipPath))
        {
            foreach (var entry in zip.Entries)
            {
                string name = entry.Name;
                if (name.Length == 0) continue;
                string dir = (entry.FullName ?? "").Replace('\\', '/');
                string ext = Path.GetExtension(name).ToLowerInvariant();
                if (dir.StartsWith("crosshairs/", StringComparison.OrdinalIgnoreCase) && (ext == ".png" || ext == ".json"))
                {
                    string target = Path.Combine(SightStore.CrosshairDir, Path.GetFileName(name));
                    entry.ExtractToFile(target, true);
                    if (ext == ".png") count++;
                }
                else if (string.Equals(dir, "profiles.txt", StringComparison.OrdinalIgnoreCase))
                {
                    using var reader = new StreamReader(entry.Open());
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        line = line.Trim();
                        int eq = line.IndexOf('=');
                        if (line.Length == 0 || line[0] == '#' || eq <= 0) continue;
                        string proc = line[..eq].Trim().ToLowerInvariant();
                        string sight = Path.GetFileName(line[(eq + 1)..].Trim());
                        if (proc.Length == 0 || sight.Length == 0) continue;
                        if (!proc.EndsWith(".exe")) proc += ".exe";
                        if (!sight.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) sight += ".png";
                        importedProfiles.Add(new GameProfile { Process = proc, SightFile = sight });
                    }
                }
            }
        }
        foreach (var png in Directory.GetFiles(SightStore.CrosshairDir, "*.png")) SightStore.EnsureSettings(png);
        bool profilesChanged = false;
        foreach (var p in importedProfiles)
        {
            if (AppConfig.Profiles.Any(x => string.Equals(x.Process, p.Process, StringComparison.OrdinalIgnoreCase))) continue;
            AppConfig.Profiles.Add(p);
            profilesChanged = true;
        }
        if (profilesChanged) AppConfig.Save();
        return count;
    }

    public static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
    }
}

static class Updates
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("AimCore/" + AppInfo.Version);
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    public static (int[] Parts, string Url) ParseRelease(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
        string url = root.TryGetProperty("html_url", out var u) ? u.GetString() ?? "" : "";
        var m = Regex.Match(tag, @"(\d+)\.(\d+)\.(\d+)");
        if (!m.Success) return (null, url);
        return (new[] { int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value) }, url);
    }

    public static bool IsNewer(int[] latest, int[] current)
    {
        if (latest == null || current == null) return false;
        for (int i = 0; i < 3; i++)
        {
            int a = i < latest.Length ? latest[i] : 0;
            int b = i < current.Length ? current[i] : 0;
            if (a != b) return a > b;
        }
        return false;
    }

    public static async Task<(bool ok, bool hasUpdate, string latest, string url, string error)> CheckAsync()
    {
        try
        {
            string json = await Http.GetStringAsync("https://api.github.com/repos/nevecsssr-source/AimCore/releases/latest");
            var (parts, url) = ParseRelease(json);
            if (parts == null) return (false, false, "", "", "bad release tag");
            bool newer = IsNewer(parts, AppInfo.VersionParts);
            return (true, newer, $"{parts[0]}.{parts[1]}.{parts[2]}", url, "");
        }
        catch (Exception ex)
        {
            return (false, false, "", "", ex.Message);
        }
    }
}
