using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;
using SharpCompress.Archives;

namespace Steam2Launcher;

/// <summary>
/// Extracts zip / rar / 7z / tar / gz archives with progress, cancellation, pause, and 7-Zip fallback.
/// </summary>
public static class ArchiveExtractor
{
    private static readonly HashSet<string> ArchiveExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".zip", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".xz"
    };

    public static bool IsArchive(string path, string? contentType = null)
    {
        var ext = Path.GetExtension(path);
        if (!string.IsNullOrEmpty(ext) && ArchiveExts.Contains(ext)) return true;
        if (!string.IsNullOrEmpty(contentType))
        {
            var ct = contentType.ToLowerInvariant();
            if (ct.Contains("zip") || ct.Contains("rar") || ct.Contains("7z")
                || ct.Contains("compressed") || ct.Contains("x-tar") || ct.Contains("gzip"))
                return true;
        }
        return false;
    }

    public static async Task ExtractAsync(string archivePath, string destDir, IProgress<string>? progress,
        CancellationToken ct, PauseTokenSource? pause = null)
    {
        Directory.CreateDirectory(destDir);
        var ext = Path.GetExtension(archivePath).ToLowerInvariant();

        if (ext == ".zip")
        {
            try
            {
                await Task.Run(() => ExtractZipFast(archivePath, destDir, progress, ct, pause), ct);
                return;
            }
            catch (InvalidDataException)
            {
                // fall through to SharpCompress / 7-Zip
            }
        }

        try
        {
            await Task.Run(() => ExtractSharpCompress(archivePath, destDir, progress, ct, pause), ct);
            return;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var sevenZip = FindSevenZip();
            if (sevenZip == null) throw;
            progress?.Report("SharpCompress не справился — запускаю 7-Zip…");
            await ExtractWithSevenZipAsync(sevenZip, archivePath, destDir, ct);
            progress?.Report("Распаковано через 7-Zip");
        }
    }

    private static void ExtractZipFast(string archivePath, string destDir, IProgress<string>? progress,
        CancellationToken ct, PauseTokenSource? pause)
    {
        var destRoot = Path.GetFullPath(destDir);
        if (!destRoot.EndsWith(Path.DirectorySeparatorChar)) destRoot += Path.DirectorySeparatorChar;

        using var zip = ZipFile.OpenRead(archivePath);
        var total = zip.Entries.Count;
        var idx = 0;
        foreach (var e in zip.Entries)
        {
            ct.ThrowIfCancellationRequested();
            pause?.Wait(ct);
            idx++;
            if (string.IsNullOrEmpty(e.Name)) continue;

            var target = Path.GetFullPath(Path.Combine(destDir, e.FullName));
            if (!target.StartsWith(destRoot, StringComparison.OrdinalIgnoreCase)) continue;

            var dir = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            if (idx % 5 == 0 || idx == total)
                progress?.Report($"Распаковка: {idx}/{total} — {e.Name}");

            using var src = e.Open();
            using var dst = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 131072);
            src.CopyTo(dst);
        }
        progress?.Report($"Распаковано файлов: {idx}");
    }

    private static void ExtractSharpCompress(string archivePath, string destDir, IProgress<string>? progress,
        CancellationToken ct, PauseTokenSource? pause)
    {
        var destRoot = Path.GetFullPath(destDir);
        if (!destRoot.EndsWith(Path.DirectorySeparatorChar)) destRoot += Path.DirectorySeparatorChar;

        using var archive = ArchiveFactory.OpenArchive(archivePath);
        var entries = archive.Entries.Where(e => !e.IsDirectory).ToList();
        var total = entries.Count;
        var idx = 0;

        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();
            pause?.Wait(ct);
            idx++;

            var key = (entry.Key ?? "").Replace('\\', '/').TrimStart('/');
            if (string.IsNullOrWhiteSpace(key)) continue;

            var target = Path.GetFullPath(Path.Combine(destDir, key.Replace('/', Path.DirectorySeparatorChar)));
            if (!target.StartsWith(destRoot, StringComparison.OrdinalIgnoreCase)) continue;

            var dir = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            if (idx % 5 == 0 || idx == total)
                progress?.Report($"Распаковка: {idx}/{total} — {Path.GetFileName(key)}");

            using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 131072);
            entry.WriteTo(output);
            ct.ThrowIfCancellationRequested();
        }

        progress?.Report($"Распаковано файлов: {idx}");
    }

    private static async Task ExtractWithSevenZipAsync(string sevenZip, string archivePath, string destDir, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = sevenZip,
            Arguments = $"x \"{archivePath}\" -o\"{destDir}\" -y",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        using var proc = Process.Start(psi) ?? throw new Exception("Не удалось запустить 7-Zip.");
        var errTask = proc.StandardError.ReadToEndAsync(ct);
        var outTask = proc.StandardOutput.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);
        var msg = await outTask + await errTask;
        if (proc.ExitCode != 0)
            throw new Exception("7-Zip ошибка: " + msg);
    }

    private static string? FindSevenZip()
    {
        var local = Path.Combine(AppContext.BaseDirectory, "7z.exe");
        if (File.Exists(local)) return local;
        var x64 = @"C:\Program Files\7-Zip\7z.exe";
        var x86 = @"C:\Program Files (x86)\7-Zip\7z.exe";
        if (File.Exists(x64)) return x64;
        if (File.Exists(x86)) return x86;
        return null;
    }
}
