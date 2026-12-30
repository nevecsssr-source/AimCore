using System.Globalization;
using System.Text;
using Microsoft.Win32;

namespace AimCore;

sealed class IniFile
{
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);

    public string Get(string key, string def = "")
        => _values.TryGetValue(key, out var v) ? v : def;

    public int GetInt(string key, int def)
        => int.TryParse(Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : def;

    public bool GetBool(string key, bool def) => GetInt(key, def ? 1 : 0) != 0;

    public void Set(string key, string value) => _values[key] = value ?? "";
    public void Set(string key, int value) => _values[key] = value.ToString(CultureInfo.InvariantCulture);
    public void Set(string key, bool value) => _values[key] = value ? "1" : "0";

    public static IniFile Load(string path)
    {
        var ini = new IniFile();
        if (!File.Exists(path)) return ini;
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            ini.Set(line[..eq].Trim(), line[(eq + 1)..].Trim());
        }
        return ini;
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var sb = new StringBuilder();
        foreach (var kv in _values.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            sb.Append(kv.Key).Append(" = ").Append(kv.Value).Append('\n');
        File.WriteAllText(path, sb.ToString());
    }
}

static class AppInfo
{
    public const string Version = "1.3.0";
    public static readonly int[] VersionParts = { 1, 3, 0 };
}

sealed class GameProfile
{
    public string Process = "";
    public string SightFile = "";
    public string SightName => Path.GetFileNameWithoutExtension(SightFile);
}

static class AppConfig
{
    public static string DataDir => Path.Combine(AppContext.BaseDirectory, "data");
    public static string ConfigPath => Path.Combine(DataDir, "config.ini");
    public static string BlacklistPath => Path.Combine(DataDir, "blacklist.txt");
    public static string WhitelistPath => Path.Combine(DataDir, "whitelist.txt");
    public static string ProfilesPath => Path.Combine(DataDir, "profiles.txt");

    public static bool Autostart;
    public static bool StartMinimized;
    public static bool MinimizeToTray;
    public static bool CloseToTray = true;
    public static int DisplayIndex;
    public static bool WhitelistMode;
    public static string Language = "";
    public static double SightSplitRatio = 0.63;
    public static string SightName = "cross-dot.png";
    public static int[] SwitchKeys = Array.Empty<int>();
    public static List<string> Blacklist = new();
    public static List<string> Whitelist = new();
    public static List<GameProfile> Profiles = new();
    public static int WindowX = int.MinValue;
    public static int WindowY = int.MinValue;
    public static int WindowW;
    public static int WindowH;
    public static bool WindowMaximized;

    private static readonly string[] DefaultBlacklist =
    {
        "chrome.exe", "firefox.exe", "msedge.exe", "opera.exe", "obs64.exe",
        "winword.exe", "excel.exe", "powerpnt.exe", "photoshop.exe", "setup.exe",
        "skype.exe", "battle.net.exe", "launcher.exe", "updaterui.exe",
        "bethesdanetlauncher.exe", "gtavlauncher.exe", "gamenet.ui.exe",
        "mpc-hc64.exe", "adobe premiere pro.exe"
    };

    public static void Load()
    {
        Directory.CreateDirectory(DataDir);
        var ini = IniFile.Load(ConfigPath);
        Autostart = ini.GetBool("app.autostart", false);
        StartMinimized = ini.GetBool("app.start_minimized", false);
        MinimizeToTray = ini.GetBool("app.minimize_tray", false);
        CloseToTray = ini.GetBool("app.close_to_tray", true);
        DisplayIndex = ini.GetInt("app.display_num", 0);
        WhitelistMode = ini.GetBool("app.whitelist_mode", false);
        Language = ini.Get("app.language", "");
        if (double.TryParse(ini.Get("ui.sight_split", "0.63"), NumberStyles.Float, CultureInfo.InvariantCulture, out double split)
            && split >= 0.25 && split <= 0.8)
            SightSplitRatio = split;
        SightName = ini.Get("sight.name", "cross-dot.png");
        SwitchKeys = ParseKeys(ini.Get("hotkey.switch", ""));
        WindowX = ini.GetInt("ui.window_x", int.MinValue);
        WindowY = ini.GetInt("ui.window_y", int.MinValue);
        WindowW = ini.GetInt("ui.window_w", 0);
        WindowH = ini.GetInt("ui.window_h", 0);
        WindowMaximized = ini.GetBool("ui.window_max", false);
        Blacklist = ReadList(BlacklistPath, DefaultBlacklist);
        Whitelist = ReadList(WhitelistPath, Array.Empty<string>());
        Profiles = LoadProfiles();
    }

    public static void Save()
    {
        var ini = new IniFile();
        ini.Set("app.autostart", Autostart);
        ini.Set("app.start_minimized", StartMinimized);
        ini.Set("app.minimize_tray", MinimizeToTray);
        ini.Set("app.close_to_tray", CloseToTray);
        ini.Set("app.display_num", DisplayIndex);
        ini.Set("app.whitelist_mode", WhitelistMode);
        ini.Set("app.language", Language);
        ini.Set("ui.sight_split", SightSplitRatio.ToString("0.###", CultureInfo.InvariantCulture));
        ini.Set("sight.name", SightName);
        ini.Set("hotkey.switch", string.Join(",", SwitchKeys));
        ini.Set("ui.window_x", WindowX);
        ini.Set("ui.window_y", WindowY);
        ini.Set("ui.window_w", WindowW);
        ini.Set("ui.window_h", WindowH);
        ini.Set("ui.window_max", WindowMaximized);
        ini.Save(ConfigPath);
        File.WriteAllLines(BlacklistPath, Blacklist);
        File.WriteAllLines(WhitelistPath, Whitelist);
        SaveProfiles();
    }

    private static List<GameProfile> LoadProfiles()
    {
        var list = new List<GameProfile>();
        if (!File.Exists(ProfilesPath)) return list;
        foreach (var raw in File.ReadAllLines(ProfilesPath))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            string proc = line[..eq].Trim().ToLowerInvariant();
            string sight = line[(eq + 1)..].Trim();
            if (proc.Length == 0 || sight.Length == 0) continue;
            if (!proc.EndsWith(".exe")) proc += ".exe";
            if (!sight.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) sight += ".png";
            list.RemoveAll(p => string.Equals(p.Process, proc, StringComparison.OrdinalIgnoreCase));
            list.Add(new GameProfile { Process = proc, SightFile = sight });
        }
        return list;
    }

    private static void SaveProfiles()
    {
        var lines = Profiles
            .Where(p => p.Process.Length > 0 && p.SightFile.Length > 0)
            .Select(p => p.Process + "=" + p.SightFile);
        File.WriteAllLines(ProfilesPath, lines);
    }

    public static void SetProfile(string process, string sightFile)
    {
        process = (process ?? "").Trim().ToLowerInvariant();
        if (process.Length == 0) return;
        if (!process.EndsWith(".exe")) process += ".exe";
        sightFile = Path.GetFileName((sightFile ?? "").Trim());
        if (sightFile.Length == 0) return;
        if (!sightFile.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) sightFile += ".png";
        Profiles.RemoveAll(p => string.Equals(p.Process, process, StringComparison.OrdinalIgnoreCase));
        Profiles.Add(new GameProfile { Process = process, SightFile = sightFile });
    }

    public static void ApplyAutostart()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            if (key == null) return;
            if (Autostart)
                key.SetValue("AimCore", "\"" + Application.ExecutablePath + "\"");
            else
                key.DeleteValue("AimCore", throwOnMissingValue: false);
            key.DeleteValue("MyHudSight", throwOnMissingValue: false);
        }
        catch
        {
            // Autostart is best effort; a locked registry key must not kill the app.
        }
    }

    public static int[] ParseKeys(string s)
        => (s ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => int.TryParse(p.Trim(), out var v) ? v : -1)
            .Where(v => v > 0).ToArray();

    private static List<string> ReadList(string path, IEnumerable<string> defaults)
    {
        if (!File.Exists(path))
            File.WriteAllLines(path, defaults);
        return File.ReadAllLines(path)
            .Select(l => l.Trim().ToLowerInvariant())
            .Where(l => l.Length > 0)
            .Distinct()
            .ToList();
    }
}
