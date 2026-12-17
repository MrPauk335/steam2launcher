using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;

namespace Steam2Launcher;

public class GameItem : INotifyPropertyChanged
{
    private string _name;
    private string _description;
    private string _url;
    private string _directUrl;
    private string _launchArgs;
    private string _repo;
    private string _category = "Build";
    private string _author = "";
    private string _version = "";
    private string _defaultMap = "";
    private bool _isMultiplayer;
    private int _baseVersion;
    private int _installedVersion;
    private string _installDir;
    private string _exePath;
    private string _statusText;
    private GameStatus _status;
    private bool _isBusy;
    private bool _isInstalled;
    private bool _upToDate = true;
    private string _suggestedExe = "";
    public string SuggestedExe { get => _suggestedExe; set { _suggestedExe = value; OnProp(); } }

    public GameItem(string name, string url, string installDir, string exePath, bool installed) :
        this(name, "", url, installDir, exePath, installed) { }

    public GameItem(string name, string description, string url, string installDir, string exePath, bool installed)
    {
        _name = name;
        _description = description;
        _url = url;
        _directUrl = "";
        _launchArgs = "";
        _repo = "";
        _installDir = installDir;
        _exePath = exePath;
        _isInstalled = installed;
        _status = installed ? GameStatus.Downloaded : GameStatus.NotDownloaded;
        _statusText = installed ? "Установлена" : "Не скачано";
    }

    public string Name { get => _name; set { _name = value; OnProp(); } }
    public string Description { get => _description; set { _description = value; OnProp(); } }
    public string Url { get => _url; set { _url = value; OnProp(); OnProp(nameof(HostLabel)); OnProp(nameof(SubtitleLine)); } }
    public string DirectUrl { get => _directUrl; set { _directUrl = value; OnProp(); } }
    public string LaunchArgs { get => _launchArgs; set { _launchArgs = value; OnProp(); } }
    public string Repo { get => _repo; set { _repo = value; OnProp(); OnProp(nameof(HasUpdates)); } }
    public string Category { get => _category; set { _category = value; OnProp(); OnProp(nameof(CategoryLabel)); OnProp(nameof(CategoryTextBrush)); } }
    public string Author { get => _author; set { _author = value; OnProp(); } }
    public string Version { get => _version; set { _version = value; OnProp(); } }
    public string DefaultMap { get => _defaultMap; set { _defaultMap = value; OnProp(); } }
    public bool IsMultiplayer { get => _isMultiplayer; set { _isMultiplayer = value; OnProp(); } }
    public int BaseVersion { get => _baseVersion; set { _baseVersion = value; OnProp(); } }
    public int InstalledVersion { get => _installedVersion; set { _installedVersion = value; OnProp(); } }
    public bool HasUpdates => !string.IsNullOrWhiteSpace(_repo);
    public bool HasPendingUpdate => HasUpdates && !_upToDate && _isInstalled;

    public string InstallDir
    {
        get => _installDir;
        set { _installDir = value; OnProp(nameof(InstallDir)); }
    }

    public string ExePath
    {
        get => _exePath;
        set { _exePath = value; OnProp(nameof(ExeName)); OnProp(); }
    }

    public bool IsInstalled
    {
        get => _isInstalled;
        set { _isInstalled = value; OnProp(); OnProp(nameof(StatusTextBrush)); OnProp(nameof(StatusBrush)); }
    }

    public GameStatus Status
    {
        get => _status;
        set
        {
            _status = value;
            OnProp();
            OnProp(nameof(StatusText));
            OnProp(nameof(StatusColour));
            OnProp(nameof(StatusBrush));
            OnProp(nameof(StatusTextBrush));
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        set { _isBusy = value; OnProp(nameof(IsDownloading)); }
    }

    public bool IsDownloading => _isBusy;

    public bool UpToDate
    {
        get => _upToDate;
        set { _upToDate = value; OnProp(); OnProp(nameof(HasUpdates)); OnProp(nameof(HasPendingUpdate)); }
    }

    public string StatusText
    {
        get => _statusText;
        set { _statusText = value; OnProp(); }
    }

    public string ExeName =>
        string.IsNullOrEmpty(_exePath) ? "" : Path.GetFileName(_exePath.Replace('\\', '/'));

    public string CardLetter =>
        string.IsNullOrWhiteSpace(_name) ? "?" : _name.Trim()[..1].ToUpperInvariant();

    /// <summary>Short 2-4 char franchise monogram for clean Valve-style artwork tiles.</summary>
    public string CardCode
    {
        get
        {
            var s = (_name ?? "").ToLowerInvariant();
            if (s.Contains("f-stop") || s.Contains("project 2008")) return "F-STOP";
            if (s.Contains("portal 2")) return "P2";
            if (s.Contains("portal")) return "P1";
            if (s.Contains("half-life 2") || s.Contains("hl2")) return "HL2";
            if (s.Contains("left 4 dead 2") || s.Contains("l4d2")) return "L4D2";
            if (s.Contains("left 4 dead") || s.Contains("l4d")) return "L4D";
            if (s.Contains("cs:go") || s.Contains("csgo")) return "CS:GO";
            if (s.Contains("counter-strike") || s.Contains("terror strike")) return "CS";
            if (s.Contains("team fortress") || s.Contains("tf2")) return "TF2";
            if (s.Contains("garry") || s.Contains("gmod")) return "GMOD";
            if (s.Contains("minecraft")) return "MC";
            if (s.Contains("smartsteam")) return "SSE";
            return CardLetter;
        }
    }

    public string HostLabel
    {
        get
        {
            if (string.IsNullOrWhiteSpace(_url)) return "Локально";
            try
            {
                var host = new Uri(_url).Host.Replace("www.", "", StringComparison.OrdinalIgnoreCase);
                return host;
            }
            catch { return "Ссылка"; }
        }
    }

    public string CategoryLabel => _category switch
    {
        "Multiplayer" => "МП",
        "Mod" => "МОД",
        "Reconstruction" => "F-STOP",
        "Tool" => "УТИЛИТА",
        _ => _isMultiplayer ? "МП" : "БИЛД"
    };

    public System.Windows.Media.Brush StatusTextBrush => MakeBrush(
        _status == GameStatus.Downloaded ? "#FF3FB96B"
        : _status == GameStatus.Error ? "#FFDC4C4C"
        : "#FF71717A");

    public System.Windows.Media.Brush CategoryTextBrush => MakeBrush(_category switch
    {
        "Multiplayer" => "#FF60A5FA",
        "Mod" => "#FFC084FC",
        "Reconstruction" => "#FFF59E0B",
        "Tool" => "#FF34D399",
        _ => _isMultiplayer ? "#FF60A5FA" : "#FFA1A1AA"
    });

    public string SubtitleLine
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(_version)) parts.Add(_version);
            if (!string.IsNullOrWhiteSpace(HostLabel)) parts.Add(HostLabel);
            return string.Join(" · ", parts);
        }
    }

    private static System.Windows.Media.Brush MakeBrush(string hex)
    {
        var b = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    public System.Windows.Media.Brush StatusBrush => StatusTextBrush;

    public string StatusColour =>
        _status == GameStatus.Downloaded ? "#FF3FB96B"
        : _status == GameStatus.Error ? "#FFDC4C4C" : "#FF52525B";

    public void AutoFindExe(string installRoot)
    {
        var full = FullInstallPath(installRoot);
        if (!Directory.Exists(full)) return;

        if (!string.IsNullOrWhiteSpace(SuggestedExe))
        {
            var direct = Path.Combine(full, SuggestedExe);
            if (File.Exists(direct))
            {
                var relDirect = Path.GetRelativePath(installRoot, direct);
                ExePath = relDirect.StartsWith("..") ? direct : relDirect;
                return;
            }
            var targetFileName = Path.GetFileName(SuggestedExe.Replace('\\', '/'));
            foreach (var f in Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories))
            {
                if (string.Equals(Path.GetFileName(f), targetFileName, StringComparison.OrdinalIgnoreCase))
                {
                    var relF = Path.GetRelativePath(installRoot, f);
                    ExePath = relF.StartsWith("..") ? f : relF;
                    return;
                }
            }
        }

        var preferred = new[] { "p2008", "fstop", "portal2", "portal", "hl2", "garrysmod", "left4dead2",
            "left4dead", "csgo", "cstrike", "tf", "run", "p2008_run_game" };

        var found = new List<(string path, int depth, string name, string ext)>();
        foreach (var f in Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories))
        {
            var ext = Path.GetExtension(f).ToLowerInvariant();
            if (ext != ".exe" && ext != ".bat" && ext != ".cmd" && ext != ".reg") continue;
            var rel = Path.GetRelativePath(full, f);
            var depth = rel.Count(c => c == '\\' || c == '/');
            if (depth > 5) continue;
            if (f.Contains("\\bin\\", StringComparison.OrdinalIgnoreCase)) continue;
            found.Add((f, depth, Path.GetFileNameWithoutExtension(f).ToLowerInvariant(), ext));
        }
        if (found.Count == 0) return;

        var best = found
            .OrderBy(x => x.depth)
            .ThenBy(x => x.ext != ".exe" ? 1 : 0)
            .ThenBy(x => preferred.Contains(x.name) ? 0 : 1)
            .First();
        var chosen = best.path;
        var chosenRel = Path.GetRelativePath(installRoot, chosen);
        ExePath = chosenRel.StartsWith("..") ? chosen : chosenRel;

        if (string.IsNullOrWhiteSpace(LaunchArgs))
            AutoDetectLaunchArgs(installRoot);
    }

    public void AutoDetectLaunchArgs(string installRoot)
    {
        var full = FullInstallPath(installRoot);
        if (!Directory.Exists(full)) return;
        var exeName = Path.GetFileName(ExePath.Replace('\\', '/')).ToLowerInvariant();
        if (exeName != "hl2.exe" && exeName != "hl.exe" && exeName != "portal.exe"
            && exeName != "portal2.exe" && exeName != "svencoop.exe" && exeName != "steamapps.exe"
            && exeName != "clientserver.exe" && exeName != "left4dead2.exe" && exeName != "left4dead.exe"
            && exeName != "p2008.exe")
            return;

        var mod = FindSourceMod(full);
        if (mod == null) return;
        LaunchArgs = "-game " + mod;
    }

    private static string? FindSourceMod(string installRoot)
    {
        string? best = null;
        var bestDepth = int.MaxValue;
        try
        {
            foreach (var f in Directory.EnumerateFiles(installRoot, "gameinfo.txt", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(installRoot, f);
                var depth = rel.Count(c => c == '\\' || c == '/');
                if (depth >= bestDepth || depth > 4) continue;
                var dir = Path.GetDirectoryName(f);
                if (dir == null || string.Equals(dir.TrimEnd('\\', '/'), installRoot.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) continue;
                var folder = Path.GetFileName(dir);
                if (string.IsNullOrWhiteSpace(folder) || folder.Length > 32) continue;
                best = folder;
                bestDepth = depth;
            }
        }
        catch { }
        return best;
    }

    /// <summary>
    /// Normalizes Source engine <c>-game &lt;dir&gt;</c> parameter relative to the exe's working directory.
    /// Fixes cases like <c>Exe="game/p2008.exe"</c> with <c>-game game/aperture</c> (resolving to <c>-game aperture</c>).
    /// </summary>
    public static string ResolveLaunchArgs(string? launchArgs, string? installDir, string? fullExePath)
    {
        if (string.IsNullOrWhiteSpace(launchArgs)) return "";
        if (string.IsNullOrWhiteSpace(fullExePath)) return launchArgs;

        var workDir = Path.GetDirectoryName(fullExePath);
        if (string.IsNullOrWhiteSpace(workDir) || !Directory.Exists(workDir)) return launchArgs;

        return System.Text.RegularExpressions.Regex.Replace(
            launchArgs,
            @"(?i)(^|\s)-game\s+(?:""([^""]+)""|(\S+))",
            m =>
            {
                var prefix = m.Groups[1].Value;
                var val = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
                if (string.IsNullOrWhiteSpace(val) || Path.IsPathRooted(val)) return m.Value;

                if (HasGameInfo(Path.Combine(workDir, val))) return m.Value;

                if (!string.IsNullOrWhiteSpace(installDir))
                {
                    var fromInstall = Path.Combine(installDir, val);
                    if (HasGameInfo(fromInstall))
                    {
                        var rel = Path.GetRelativePath(workDir, fromInstall).Replace('\\', '/');
                        var formatted = rel.Contains(' ') ? $"\"{rel}\"" : rel;
                        return $"{prefix}-game {formatted}";
                    }
                }
                return m.Value;
            });
    }

    private static bool HasGameInfo(string dir)
    {
        if (!Directory.Exists(dir)) return false;
        return File.Exists(Path.Combine(dir, "gameinfo.txt"))
            || File.Exists(Path.Combine(dir, "GameInfo.txt"));
    }

    public string FullInstallPath(string installRoot)
    {
        if (!string.IsNullOrWhiteSpace(_installDir))
        {
            if (Path.IsPathRooted(_installDir)) return _installDir;
            return Path.Combine(installRoot, _installDir);
        }
        return Path.Combine(installRoot, GameEntry.Sanitize(_name));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnProp([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
