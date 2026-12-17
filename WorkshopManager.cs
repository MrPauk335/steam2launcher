using System.IO;
using System.Text.Json;

namespace Steam2Launcher;

public static class WorkshopManager
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static string StatePath => Path.Combine(AppInfo.DataFolder, "workshop_state.json");
    private static string CustomCatalogPath => Path.Combine(AppInfo.DataFolder, "workshop_custom.json");

    public static string? FindCatalogFile()
    {
        var candidates = new[]
        {
            Path.Combine(AppInfo.BaseDir, "workshop.json"),
            Path.Combine(Environment.CurrentDirectory, "workshop.json"),
            Path.GetFullPath(Path.Combine(AppInfo.BaseDir, "..", "workshop.json")),
            Path.GetFullPath(Path.Combine(AppInfo.BaseDir, "..", "..", "..", "..", "workshop.json"))
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    public static List<WorkshopItem> LoadAll(string installRoot)
    {
        var entries = new List<WorkshopEntry>();
        var catalogPath = FindCatalogFile();
        if (catalogPath != null)
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<WorkshopEntry>>(File.ReadAllText(catalogPath), JsonOpts);
                if (parsed != null) entries.AddRange(parsed);
            }
            catch { }
        }

        if (File.Exists(CustomCatalogPath))
        {
            try
            {
                var custom = JsonSerializer.Deserialize<List<WorkshopEntry>>(File.ReadAllText(CustomCatalogPath), JsonOpts);
                if (custom != null) entries.AddRange(custom);
            }
            catch { }
        }

        var states = LoadStates();
        var result = new List<WorkshopItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var e in entries)
        {
            var item = WorkshopItem.FromEntry(e);
            if (!seen.Add(item.Id)) continue;

            if (states.TryGetValue(item.Id, out var st))
            {
                item.InstallDir = st.InstallDir;
                item.IsEnabled = st.IsEnabled;
                item.AppliedToGame = st.AppliedToGame;
                item.IsInstalled = st.IsInstalled && !string.IsNullOrWhiteSpace(st.InstallDir) && Directory.Exists(st.InstallDir);
            }

            if (!item.IsInstalled && !string.IsNullOrWhiteSpace(item.LocalDir))
            {
                var resolved = ResolveLocalPath(item.LocalDir);
                if (resolved != null && Directory.Exists(resolved))
                {
                    item.InstallDir = resolved;
                    item.IsInstalled = true;
                }
            }

            if (!item.IsInstalled && !string.IsNullOrWhiteSpace(installRoot))
            {
                var defaultDir = GetModInstallDir(installRoot, item);
                if (Directory.Exists(defaultDir) && Directory.EnumerateFileSystemEntries(defaultDir).Any())
                {
                    item.InstallDir = defaultDir;
                    item.IsInstalled = true;
                }
            }

            item.UpdateStatus();
            result.Add(item);
        }

        return result;
    }

    public static string? ResolveLocalPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (Path.IsPathRooted(path)) return Directory.Exists(path) ? path : null;
        var roots = new[]
        {
            AppInfo.BaseDir,
            Environment.CurrentDirectory,
            Path.GetFullPath(Path.Combine(AppInfo.BaseDir, "..")),
            Path.GetFullPath(Path.Combine(AppInfo.BaseDir, "..", ".."))
        };
        foreach (var r in roots)
        {
            try
            {
                var full = Path.GetFullPath(Path.Combine(r, path));
                if (Directory.Exists(full)) return full;
            }
            catch { }
        }
        return null;
    }

    public static string GetModInstallDir(string installRoot, WorkshopItem item)
    {
        var root = string.IsNullOrWhiteSpace(installRoot) ? Path.Combine(AppInfo.BaseDir, "Games") : installRoot;
        return Path.Combine(root, "_Workshop", GameEntry.Sanitize(item.Id));
    }

    public static Dictionary<string, WorkshopModState> LoadStates()
    {
        if (!File.Exists(StatePath)) return new(StringComparer.OrdinalIgnoreCase);
        try
        {
            var list = JsonSerializer.Deserialize<List<WorkshopModState>>(File.ReadAllText(StatePath), JsonOpts);
            if (list == null) return new(StringComparer.OrdinalIgnoreCase);
            return list.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);
        }
        catch { return new(StringComparer.OrdinalIgnoreCase); }
    }

    public static void SaveState(WorkshopModState st)
    {
        var all = LoadStates();
        all[st.Id] = st;
        Directory.CreateDirectory(AppInfo.DataFolder);
        File.WriteAllText(StatePath, JsonSerializer.Serialize(all.Values.ToList(), JsonOpts));
    }

    public static void SaveItemState(WorkshopItem item)
    {
        var all = LoadStates();
        all.TryGetValue(item.Id, out var existing);
        existing ??= new WorkshopModState { Id = item.Id };
        existing.IsInstalled = item.IsInstalled;
        existing.IsEnabled = item.IsEnabled;
        existing.InstallDir = item.InstallDir;
        existing.AppliedToGame = item.AppliedToGame;
        all[item.Id] = existing;
        Directory.CreateDirectory(AppInfo.DataFolder);
        File.WriteAllText(StatePath, JsonSerializer.Serialize(all.Values.ToList(), JsonOpts));
    }

    public static void AddCustomEntry(WorkshopEntry entry)
    {
        var list = new List<WorkshopEntry>();
        if (File.Exists(CustomCatalogPath))
        {
            try
            {
                var existing = JsonSerializer.Deserialize<List<WorkshopEntry>>(File.ReadAllText(CustomCatalogPath), JsonOpts);
                if (existing != null) list.AddRange(existing);
            }
            catch { }
        }
        list.Add(entry);
        Directory.CreateDirectory(AppInfo.DataFolder);
        File.WriteAllText(CustomCatalogPath, JsonSerializer.Serialize(list, JsonOpts));
    }

    /// <summary>
    /// Applies an installed Workshop mod to a target installed game directory.
    /// Uses Source Engine custom/&lt;modId&gt; when gameinfo.txt is present, otherwise overlays and tracks files.
    /// </summary>
    public static (bool ok, string message) ApplyToGame(WorkshopItem mod, GameItem game, string installRoot)
    {
        if (!mod.IsInstalled || string.IsNullOrWhiteSpace(mod.InstallDir) || !Directory.Exists(mod.InstallDir))
            return (false, "Мод не установлен.");

        var gameDir = game.FullInstallPath(installRoot);
        if (!Directory.Exists(gameDir))
            return (false, $"Папка игры не найдена: {gameDir}");

        // Clean up any previous application of this mod first
        RemoveFromGame(mod);

        var targetBase = FindSourceModDir(gameDir);
        string destDir;
        string modeText;
        if (targetBase != null)
        {
            var gameInfoPath = Path.Combine(targetBase, "gameinfo.txt");
            var gameInfoText = File.Exists(gameInfoPath) ? File.ReadAllText(gameInfoPath) : "";
            if (gameInfoText.Contains("custom", StringComparison.OrdinalIgnoreCase))
            {
                destDir = Path.Combine(targetBase, "custom", GameEntry.Sanitize(mod.Id));
                modeText = $"в custom/{GameEntry.Sanitize(mod.Id)}";
            }
            else if (gameInfoText.Contains("../p2008", StringComparison.OrdinalIgnoreCase))
            {
                destDir = Path.GetFullPath(Path.Combine(targetBase, "..", "p2008"));
                modeText = "в game/p2008 (Project 2008 SearchPath)";
            }
            else
            {
                destDir = targetBase;
                modeText = $"в {Path.GetFileName(targetBase)}/";
            }
        }
        else
        {
            destDir = gameDir;
            modeText = "в папку игры";
        }

        Directory.CreateDirectory(destDir);
        var backupDir = Path.Combine(AppInfo.DataFolder, "mod_backups", GameEntry.Sanitize(mod.Id));
        var copied = new List<string>();
        foreach (var srcFile in Directory.EnumerateFiles(mod.InstallDir, "*", SearchOption.AllDirectories))
        {
            var fileName = Path.GetFileName(srcFile);
            if (fileName.Equals("mod.json", StringComparison.OrdinalIgnoreCase) ||
                fileName.Equals("README.md", StringComparison.OrdinalIgnoreCase))
                continue;

            var rel = Path.GetRelativePath(mod.InstallDir, srcFile);
            var dstFile = Path.Combine(destDir, rel);
            var parent = Path.GetDirectoryName(dstFile);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

            // Backup existing game file before overwriting so RemoveFromGame restores cleanly
            if (File.Exists(dstFile))
            {
                var bakFile = Path.Combine(backupDir, rel);
                var bakParent = Path.GetDirectoryName(bakFile);
                if (!string.IsNullOrEmpty(bakParent)) Directory.CreateDirectory(bakParent);
                if (!File.Exists(bakFile)) File.Copy(dstFile, bakFile, overwrite: false);
            }

            File.Copy(srcFile, dstFile, overwrite: true);
            copied.Add(dstFile);
        }

        var st = new WorkshopModState
        {
            Id = mod.Id,
            IsInstalled = true,
            IsEnabled = true,
            InstallDir = mod.InstallDir,
            AppliedToGame = game.Name,
            AppliedTargetPath = destDir,
            AppliedFiles = copied
        };
        SaveState(st);
        mod.AppliedToGame = game.Name;
        mod.IsEnabled = true;

        return (true, $"Применено файлов: {copied.Count} ({modeText}) для «{game.Name}».");
    }

    public static void RemoveFromGame(WorkshopItem mod)
    {
        var all = LoadStates();
        if (!all.TryGetValue(mod.Id, out var st)) return;

        var backupDir = Path.Combine(AppInfo.DataFolder, "mod_backups", GameEntry.Sanitize(mod.Id));
        foreach (var f in st.AppliedFiles)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(st.AppliedTargetPath))
                {
                    var rel = Path.GetRelativePath(st.AppliedTargetPath, f);
                    var bakFile = Path.Combine(backupDir, rel);
                    if (File.Exists(bakFile))
                    {
                        File.Copy(bakFile, f, overwrite: true);
                        File.Delete(bakFile);
                        continue;
                    }
                }
                if (File.Exists(f)) File.Delete(f);
            }
            catch { }
        }
        if (Directory.Exists(backupDir))
        {
            try { Directory.Delete(backupDir, true); } catch { }
        }
        if (!string.IsNullOrWhiteSpace(st.AppliedTargetPath) &&
            st.AppliedTargetPath.Contains($"{Path.DirectorySeparatorChar}custom{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
        {
            try { if (Directory.Exists(st.AppliedTargetPath)) Directory.Delete(st.AppliedTargetPath, true); } catch { }
        }

        st.AppliedFiles.Clear();
        st.AppliedToGame = "";
        st.AppliedTargetPath = "";
        SaveState(st);
        mod.AppliedToGame = "";
    }

    private static string? FindSourceModDir(string gameDir)
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(gameDir, "gameinfo.txt", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(gameDir, f);
                if (rel.Count(c => c == '\\' || c == '/') <= 3)
                    return Path.GetDirectoryName(f);
            }
        }
        catch { }
        return null;
    }
}
