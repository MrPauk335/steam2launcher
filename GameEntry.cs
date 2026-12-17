using System.IO;

namespace Steam2Launcher;

public enum GameStatus
{
    NotDownloaded,
    Downloading,
    Downloaded,
    Error
}

public class GameEntry
{
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public string Description { get; set; } = "";
    public string DirectUrl { get; set; } = "";
    public string Exe { get; set; } = "";
    public string LaunchArgs { get; set; } = "";
    /// <summary>Optional GitHub repo (owner/repo) that hosts delta releases + manifest.json for this game.</summary>
    public string Repo { get; set; } = "";
    /// <summary>Category: Build, Multiplayer, Mod, Reconstruction, Tool. Empty triggers auto-inference in PostParser.</summary>
    public string Category { get; set; } = "";
    public string Author { get; set; } = "";
    public string Version { get; set; } = "";
    public string DefaultMap { get; set; } = "";
    public bool IsMultiplayer { get; set; }
    /// <summary>Optional relative/absolute local path where a pre-downloaded build may already live.</summary>
    public string LocalDir { get; set; } = "";
    public List<string> Tags { get; set; } = new();
    public string InstallDir { get; set; } = "";
    public string ExePath { get; set; } = "";
    public GameStatus Status { get; set; } = GameStatus.NotDownloaded;
    public string Error { get; set; } = "";

    public string InstallFullPath =>
        string.IsNullOrWhiteSpace(InstallDir)
            ? Path.Combine(AppInfo.BaseDir, "Games", Sanitize(Name))
            : Path.IsPathRooted(InstallDir) ? InstallDir : Path.Combine(AppInfo.BaseDir, InstallDir);

    public static string Sanitize(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name.Trim();
    }
}
