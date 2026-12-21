using System.Diagnostics;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AimCore;

sealed class WorkshopItem
{
    public string Id = "", Title = "", Description = "", PreviewUrl = "", Creator = "";
    public long Subs, Favs, Views;
    public string[] Tags = Array.Empty<string>();
    public override string ToString() => Title;
}

sealed class WorkshopPage
{
    public List<WorkshopItem> Items = new();
    public int Total, TotalPages, Page;
}

// Steam Workshop for HudSight (app 1477830): the public catalog is read from the community site;
// the uploaded file is served as the item preview, so download works without a Steam login.
static class SteamWorkshop
{
    public const int AppId = 1477830;
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
        c.DefaultRequestHeaders.AcceptLanguage.ParseAdd("ru-RU,ru;q=0.9,en;q=0.8");
        return c;
    }

    public static async Task<WorkshopPage> BrowseAsync(string search, string sort, int page, CancellationToken ct = default)
    {
        string url = $"https://steamcommunity.com/workshop/browse/?appid={AppId}&browsesort={Uri.EscapeDataString(sort)}" +
                     $"&section=readytouseitems&actualsort={Uri.EscapeDataString(sort)}&p={page}";
        if (!string.IsNullOrWhiteSpace(search)) url += "&searchtext=" + Uri.EscapeDataString(search.Trim());
        string html = await Http.GetStringAsync(url, ct).ConfigureAwait(false);
        return ParsePage(html);
    }

    public static WorkshopPage ParsePage(string html)
    {
        var page = new WorkshopPage();
        int idIdx = html.IndexOf("id=\"valve-ssr-data\"", StringComparison.Ordinal);
        if (idIdx < 0) throw new InvalidDataException(Loc.T("Steam вернул неожиданную страницу.", "Steam returned an unexpected page."));
        int start = html.IndexOf('>', idIdx);
        int end = start < 0 ? -1 : html.IndexOf("</script>", start, StringComparison.Ordinal);
        if (start < 0 || end < 0) throw new InvalidDataException(Loc.T("Steam вернул неожиданную страницу.", "Steam returned an unexpected page."));

        using var doc = JsonDocument.Parse(html[(start + 1)..end]);
        if (!doc.RootElement.TryGetProperty("renderContext", out var rc) ||
            !rc.TryGetProperty("queryData", out var qdEl) || qdEl.ValueKind != JsonValueKind.String)
            throw new InvalidDataException(Loc.T("В ответе Steam нет данных каталога.", "Steam response has no catalog data."));

        using var qdoc = JsonDocument.Parse(qdEl.GetString()!);
        if (!qdoc.RootElement.TryGetProperty("queries", out var queries)) return page;
        foreach (var q in queries.EnumerateArray())
        {
            if (!q.TryGetProperty("state", out var st) || !st.TryGetProperty("data", out var data) ||
                data.ValueKind != JsonValueKind.Object) continue;
            if (!data.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array) continue;

            if (data.TryGetProperty("total_count", out var tc) && tc.TryGetInt32(out int total)) page.Total = total;
            if (data.TryGetProperty("total_pages", out var tp) && tp.TryGetInt32(out int pages)) page.TotalPages = pages;
            if (data.TryGetProperty("current_page", out var cp) && cp.TryGetInt32(out int cur)) page.Page = cur;
            foreach (var r in results.EnumerateArray())
            {
                var item = new WorkshopItem
                {
                    Id = Str(r, "publishedfileid"),
                    Title = Str(r, "title"),
                    Description = Str(r, "short_description"),
                    PreviewUrl = Str(r, "preview_url"),
                    Creator = Str(r, "creator"),
                    Subs = Long(r, "subscriptions"),
                    Favs = Long(r, "favorited"),
                    Views = Long(r, "views")
                };
                if (r.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array)
                {
                    var list = new List<string>();
                    foreach (var t in tags.EnumerateArray())
                    {
                        string tag = t.ValueKind == JsonValueKind.Object ? Str(t, "tag") : "";
                        if (tag.Length > 0) list.Add(tag);
                    }
                    item.Tags = list.ToArray();
                }
                if (item.Id.Length > 0) page.Items.Add(item);
            }
            break;
        }
        return page;
    }

    private static string Str(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static long Long(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v)) return 0;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long n)) return n;
        if (v.ValueKind == JsonValueKind.String &&
            long.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return n;
        return 0;
    }

    public static async Task<Image> FetchImageAsync(string url, CancellationToken ct = default)
    {
        byte[] bytes = await Http.GetByteArrayAsync(url, ct).ConfigureAwait(false);
        using var ms = new MemoryStream(bytes);
        using var img = Image.FromStream(ms);
        return new Bitmap(img);
    }

    public static List<string> SteamRoots()
    {
        var roots = new List<string>();
        void Add(string p)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(p)) return;
                p = Path.GetFullPath(p);
                if (Directory.Exists(p) && !roots.Contains(p, StringComparer.OrdinalIgnoreCase)) roots.Add(p);
            }
            catch { }
        }

        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (k?.GetValue("SteamPath") is string sp) Add(sp.Replace('/', '\\'));
        }
        catch { }
        Add(@"C:\Program Files (x86)\Steam");
        Add(@"C:\Program Files\Steam");

        foreach (var root in roots.ToArray())
        {
            try
            {
                string vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
                if (!File.Exists(vdf)) continue;
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    Add(m.Groups[1].Value.Replace("\\\\", "\\"));
            }
            catch { }
        }
        return roots;
    }

    public static List<string> DownloadedPngs(string id) => DownloadedPngs(id, SteamRoots());

    public static List<string> DownloadedPngs(string id, IEnumerable<string> roots)
    {
        var res = new List<string>();
        if (string.IsNullOrEmpty(id) || !id.All(char.IsDigit)) return res;
        foreach (var root in roots)
        {
            try
            {
                string dir = Path.Combine(root, "steamapps", "workshop", "content", AppId.ToString(), id);
                if (Directory.Exists(dir)) res.AddRange(Directory.GetFiles(dir, "*.png", SearchOption.AllDirectories));
            }
            catch { }
        }
        return res;
    }

    public static List<(string Id, string Png)> AllDownloaded() => AllDownloaded(SteamRoots());

    public static List<(string Id, string Png)> AllDownloaded(IEnumerable<string> roots)
    {
        var res = new List<(string, string)>();
        foreach (var root in roots)
        {
            try
            {
                string baseDir = Path.Combine(root, "steamapps", "workshop", "content", AppId.ToString());
                if (!Directory.Exists(baseDir)) continue;
                foreach (var dir in Directory.GetDirectories(baseDir))
                {
                    string id = Path.GetFileName(dir);
                    if (id.Length == 0 || !id.All(char.IsDigit)) continue;
                    foreach (var png in Directory.GetFiles(dir, "*.png", SearchOption.AllDirectories)) res.Add((id, png));
                }
            }
            catch { }
        }
        return res;
    }

    public static bool OpenInSteam(string id)
    {
        try
        {
            Process.Start(new ProcessStartInfo("steam://url/CommunityFilePage/" + id) { UseShellExecute = true });
            return true;
        }
        catch
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://steamcommunity.com/sharedfiles/filedetails/?id=" + id) { UseShellExecute = true });
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public static string SafeName(string title, string fallback)
    {
        string name = (title ?? "").Trim();
        if (name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        name = name.Trim().TrimEnd('.');
        if (name.Length > 60) name = name[..60].Trim();
        if (name.Length == 0) name = fallback;
        return name;
    }

    // Downloads the item (local Steam copy when subscribed, otherwise the public preview file).
    public static async Task<string> ImportItemAsync(WorkshopItem item, CancellationToken ct = default)
    {
        string local = DownloadedPngs(item.Id).FirstOrDefault();
        if (local != null) return ImportFile(local, item.Title, item.Id);
        if (string.IsNullOrWhiteSpace(item.PreviewUrl))
            throw new InvalidOperationException(Loc.T("У элемента нет изображения для скачивания.", "This item has no image to download."));
        byte[] bytes = await Http.GetByteArrayAsync(item.PreviewUrl, ct).ConfigureAwait(false);
        return ImportBytes(bytes, item.Title, item.Id);
    }

    public static List<string> ImportDownloaded()
    {
        var res = new List<string>();
        foreach (var g in AllDownloaded().GroupBy(x => x.Id))
        {
            try
            {
                string png = g.Select(x => x.Png).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).First();
                res.Add(ImportFile(png, Path.GetFileNameWithoutExtension(png), g.Key));
            }
            catch
            {
                // A broken workshop file must not stop the rest of the import.
            }
        }
        return res;
    }

    public static string ImportFile(string src, string baseName, string workshopId)
        => ImportBytes(File.ReadAllBytes(src), baseName, workshopId);

    public static string ImportBytes(byte[] data, string baseName, string workshopId)
    {
        Directory.CreateDirectory(SightStore.CrosshairDir);
        var existing = SightStore.LoadAll().FirstOrDefault(s => s.Settings.WorkshopId == workshopId);
        string target;
        if (existing != null)
        {
            target = existing.PngPath;
        }
        else
        {
            string name = SafeName(baseName, "workshop-" + workshopId);
            string candidate = Path.Combine(SightStore.CrosshairDir, name + ".png");
            if (File.Exists(candidate) && SamePixels(candidate, data))
            {
                var adopted = SightStore.LoadSettings(candidate);
                adopted.WorkshopId = workshopId;
                SightStore.SaveSettings(candidate, adopted);
                return candidate;
            }
            target = candidate;
            int n = 2;
            while (File.Exists(target) || File.Exists(Path.ChangeExtension(target, ".json")))
                target = Path.Combine(SightStore.CrosshairDir, name + "-" + n++ + ".png");
        }

        string tmp = target + ".tmp";
        try
        {
            using (var ms = new MemoryStream(data))
            using (var img = Image.FromStream(ms))
                img.Save(tmp, ImageFormat.Png);
            File.Move(tmp, target, true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }

        var settings = existing?.Settings ?? new SightSettings();
        settings.WorkshopId = workshopId;
        SightStore.SaveSettings(target, settings);
        return target;
    }

    private static bool SamePixels(string path, byte[] data)
    {
        try
        {
            using var a = new Bitmap(path);
            using var ms = new MemoryStream(data);
            using var b = new Bitmap(ms);
            if (a.Width != b.Width || a.Height != b.Height) return false;
            var rect = new Rectangle(0, 0, a.Width, a.Height);
            var da = a.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var db = b.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    int len = Math.Abs(da.Stride) * a.Height;
                    byte[] ra = new byte[len], rb = new byte[len];
                    Marshal.Copy(da.Scan0, ra, 0, len);
                    Marshal.Copy(db.Scan0, rb, 0, len);
                    return ra.AsSpan().SequenceEqual(rb);
                }
                finally
                {
                    b.UnlockBits(db);
                }
            }
            finally
            {
                a.UnlockBits(da);
            }
        }
        catch
        {
            return false;
        }
    }
}
