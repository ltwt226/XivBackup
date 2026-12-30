using System.Text.Json;

namespace XivBackup.Core;

public static class JustBackupFinder
{
    public static JustBackupInfo? Find(BackupConfig config, string? overrideFile, DateTime now, Action<string> warn)
    {
        string? path = null;
        if (!string.IsNullOrWhiteSpace(overrideFile))
        {
            if (!File.Exists(overrideFile)) { warn($"Selected JustBackup file not found: {overrideFile}"); return null; }
            path = overrideFile;
        }
        else
        {
            List<string> dirs = [];
            if (!string.IsNullOrWhiteSpace(config.JustBackupDir)) dirs.Add(config.JustBackupDir);
            if (!string.IsNullOrWhiteSpace(config.XIVLauncherDir))
            {
                var settings = Path.Combine(config.XIVLauncherDir, "pluginConfigs", "JustBackup.json");
                if (File.Exists(settings))
                {
                    try
                    {
                        using var json = JsonDocument.Parse(File.ReadAllText(settings));
                        foreach (var key in new[] { "BackupDirectory", "BackupPath", "OutputDirectory", "Folder", "Path" })
                        {
                            var dir = JsonFields.Text(json.RootElement, key);
                            if (!string.IsNullOrWhiteSpace(dir) && !dirs.Contains(dir, StringComparer.OrdinalIgnoreCase)) dirs.Add(dir);
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                    { warn($"Cannot read {settings}: {ex.Message}"); }
                }
            }
            List<FileInfo> candidates = [];
            foreach (var dir in dirs.Where(Directory.Exists))
            {
                try
                {
                    candidates.AddRange(new DirectoryInfo(dir).EnumerateFiles().Where(f =>
                        f.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase) || f.Extension.Equals(".7z", StringComparison.OrdinalIgnoreCase)));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { warn($"Cannot scan {dir}: {ex.Message}"); }
            }
            path = candidates.OrderByDescending(f => f.LastWriteTimeUtc).ThenBy(f => f.FullName, StringComparer.Ordinal).FirstOrDefault()?.FullName;
            if (path == null) { warn("No JustBackup archive found."); return null; }
        }
        try
        {
            var file = new FileInfo(path);
            if (file.Length == 0) { warn($"Empty JustBackup archive: {path}"); return null; }
            double age = (now - file.LastWriteTime).TotalDays;
            bool stale = age > 14;
            if (stale) warn($"JustBackup archive is older than 14 days: {path}");
            return new(path, file.Name, file.Length, file.LastWriteTime, age, stale, "");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { warn($"Cannot read JustBackup archive {path}: {ex.Message}"); return null; }
    }
}
