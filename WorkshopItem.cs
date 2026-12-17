using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace Steam2Launcher;

public class WorkshopEntry
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Author { get; set; } = "Community";
    public string Version { get; set; } = "1.0";
    /// <summary>Multiplayer, Mod, Map, Fix, Reconstruction</summary>
    public string Category { get; set; } = "Mod";
    /// <summary>Target game family: Portal 2, F-STOP, CS / CS:GO, TF2, L4D / L4D2, HL2 / GMod, Universal</summary>
    public string TargetGame { get; set; } = "Universal";
    public string Url { get; set; } = "";
    public string DirectUrl { get; set; } = "";
    public string Exe { get; set; } = "";
    public string LaunchArgs { get; set; } = "";
    public string DefaultMap { get; set; } = "";
    public string LocalDir { get; set; } = "";
    public bool IsStandalone { get; set; }
    public bool IsMultiplayer { get; set; }
    public string InstallHint { get; set; } = "";
    public List<string> Tags { get; set; } = new();
}

public class WorkshopModState
{
    public string Id { get; set; } = "";
    public bool IsInstalled { get; set; }
    public bool IsEnabled { get; set; } = true;
    public string InstallDir { get; set; } = "";
    public string AppliedToGame { get; set; } = "";
    public string AppliedTargetPath { get; set; } = "";
    public List<string> AppliedFiles { get; set; } = new();
}

public class WorkshopItem : INotifyPropertyChanged
{
    private bool _isInstalled;
    private bool _isEnabled = true;
    private bool _isBusy;
    private string _installDir = "";
    private string _appliedToGame = "";
    private string _statusText = "Не установлен";

    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Author { get; set; } = "Community";
    public string Version { get; set; } = "1.0";
    public string Category { get; set; } = "Mod";
    public string TargetGame { get; set; } = "Universal";
    public string Url { get; set; } = "";
    public string DirectUrl { get; set; } = "";
    public string Exe { get; set; } = "";
    public string LaunchArgs { get; set; } = "";
    public string DefaultMap { get; set; } = "";
    public string LocalDir { get; set; } = "";
    public bool IsStandalone { get; set; }
    public bool IsMultiplayer { get; set; }
    public string InstallHint { get; set; } = "";
    public List<string> Tags { get; set; } = new();

    public bool IsInstalled
    {
        get => _isInstalled;
        set { _isInstalled = value; UpdateStatus(); OnProp(); OnProp(nameof(StateTextBrush)); }
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set { _isEnabled = value; UpdateStatus(); OnProp(); OnProp(nameof(StateTextBrush)); }
    }

    public bool IsBusy
    {
        get => _isBusy;
        set { _isBusy = value; OnProp(); }
    }

    public string InstallDir
    {
        get => _installDir;
        set { _installDir = value; OnProp(); }
    }

    public string AppliedToGame
    {
        get => _appliedToGame;
        set { _appliedToGame = value; UpdateStatus(); OnProp(); }
    }

    public string StatusText
    {
        get => _statusText;
        set { _statusText = value; OnProp(); }
    }

    public void UpdateStatus()
    {
        if (!_isInstalled)
            StatusText = "Не установлен";
        else if (!string.IsNullOrWhiteSpace(_appliedToGame))
            StatusText = _isEnabled ? $"Включён · {_appliedToGame}" : $"Выключен · {_appliedToGame}";
        else
            StatusText = _isEnabled ? "Установлен" : "Выключен";
    }

    public string CategoryLabel => Category switch
    {
        "Multiplayer" => "МП-ПАК",
        "Mod" => "МОД",
        "Map" => "КАРТЫ",
        "Fix" => "ФИКС",
        "Reconstruction" => "F-STOP",
        _ => "МОД"
    };

    public string HostLabel
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Url)) return "Локальный";
            try { return new Uri(Url).Host.Replace("www.", "", StringComparison.OrdinalIgnoreCase); }
            catch { return "Локальный"; }
        }
    }

    public System.Windows.Media.Brush CategoryTextBrush => MakeBrush(Category switch
    {
        "Multiplayer" => "#FF60A5FA",
        "Mod" => "#FFC084FC",
        "Map" => "#FF2DD4BF",
        "Fix" => "#FF34D399",
        "Reconstruction" => "#FFF59E0B",
        _ => "#FFA1A1AA"
    });

    public System.Windows.Media.Brush StateTextBrush => MakeBrush(
        !_isInstalled ? "#FF71717A"
        : _isEnabled ? "#FF3FB96B" : "#FFE5A024");

    public string MetaLine => $"{TargetGame} · v{Version} · {Author}";

    private static System.Windows.Media.Brush MakeBrush(string hex)
    {
        var b = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    public static WorkshopItem FromEntry(WorkshopEntry e) => new()
    {
        Id = string.IsNullOrWhiteSpace(e.Id) ? GameEntry.Sanitize(e.Name).ToLowerInvariant().Replace(' ', '_') : e.Id,
        Name = e.Name,
        Description = e.Description,
        Author = string.IsNullOrWhiteSpace(e.Author) ? "Community" : e.Author,
        Version = string.IsNullOrWhiteSpace(e.Version) ? "1.0" : e.Version,
        Category = string.IsNullOrWhiteSpace(e.Category) ? "Mod" : e.Category,
        TargetGame = string.IsNullOrWhiteSpace(e.TargetGame) ? "Universal" : e.TargetGame,
        Url = e.Url,
        DirectUrl = e.DirectUrl,
        Exe = e.Exe,
        LaunchArgs = e.LaunchArgs,
        DefaultMap = e.DefaultMap,
        LocalDir = e.LocalDir,
        IsStandalone = e.IsStandalone,
        IsMultiplayer = e.IsMultiplayer || string.Equals(e.Category, "Multiplayer", StringComparison.OrdinalIgnoreCase),
        InstallHint = e.InstallHint,
        Tags = e.Tags ?? new List<string>()
    };

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnProp([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
