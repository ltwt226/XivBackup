namespace XivBackup.Core;

public enum RestoreComponent { Penumbra, Dalamud }

public sealed record RestoreSourceFile(string EntryName, string TargetRelativePath, RestoreComponent Component);

public sealed record RestoreScope(IReadOnlyList<RestoreSourceFile> Files, IReadOnlyList<string> Errors)
{
    public int PenumbraFileCount => Files.Count(f => f.Component == RestoreComponent.Penumbra);
    public bool IncludesDalamud => Files.Any(f => f.Component == RestoreComponent.Dalamud);
    public bool IsRestorable => Errors.Count == 0 && Files.Count > 0;
}

public static class RestorePathMapper
{
    const string PenumbraConfigEntry = "penumbra/Penumbra.json";
    const string PenumbraDataPrefix = "penumbra/Penumbra/";
    const string PenumbraPrefix = "penumbra/";
    const string DalamudConfigEntry = "dalamud/dalamudConfig.json";
    const string PenumbraConfigTarget = "pluginConfigs/Penumbra.json";
    const string PenumbraDataTargetPrefix = "pluginConfigs/Penumbra/";
    const string DalamudConfigTarget = "dalamudConfig.json";

    public static RestoreScope Map(IEnumerable<string> entryNames)
    {
        var files = new List<RestoreSourceFile>();
        var errors = new List<string>();
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string entryName in entryNames)
        {
            string? target;
            RestoreComponent component;
            if (entryName == PenumbraConfigEntry)
            {
                target = PenumbraConfigTarget;
                component = RestoreComponent.Penumbra;
            }
            else if (entryName == DalamudConfigEntry)
            {
                target = DalamudConfigTarget;
                component = RestoreComponent.Dalamud;
            }
            else if (entryName.StartsWith(PenumbraDataPrefix, StringComparison.Ordinal))
            {
                string relative = entryName[PenumbraDataPrefix.Length..];
                if (!IsSafeRelativePath(relative))
                {
                    errors.Add($"Unsafe Penumbra entry path: {entryName}");
                    continue;
                }
                target = PenumbraDataTargetPrefix + relative;
                component = RestoreComponent.Penumbra;
            }
            else if (entryName.StartsWith(PenumbraPrefix, StringComparison.Ordinal))
            {
                errors.Add($"Unsupported Penumbra entry: {entryName}");
                continue;
            }
            else continue;

            if (!targets.Add(target))
            {
                errors.Add($"Duplicate restore target: {target}");
                continue;
            }
            files.Add(new RestoreSourceFile(entryName, target, component));
        }
        return new(files, errors);
    }

    public static string ResolveTarget(string xivLauncherDir, string targetRelativePath)
    {
        if (string.IsNullOrWhiteSpace(xivLauncherDir))
            throw new ArgumentException("XIVLauncher folder is empty.", nameof(xivLauncherDir));
        string root = Path.GetFullPath(xivLauncherDir);
        string combined = Path.GetFullPath(Path.Combine(root, targetRelativePath.Replace('/', Path.DirectorySeparatorChar)));
        string prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        if (!combined.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Restore target escapes the XIVLauncher folder: {targetRelativePath}");
        return combined;
    }

    public static IReadOnlyList<string> ValidateTargetTree(string xivLauncherDir, RestoreScope scope)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(xivLauncherDir) || scope.Files.Count == 0) return errors;
        foreach (var file in scope.Files)
            errors.AddRange(ValidateTarget(xivLauncherDir, file.TargetRelativePath));
        return errors;
    }

    public static IReadOnlyList<string> ValidateTarget(string xivLauncherDir, string targetRelativePath)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(xivLauncherDir)) return errors;
        string root, target;
        try { root = Path.GetFullPath(xivLauncherDir); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            errors.Add($"Invalid XIVLauncher folder: {ex.Message}");
            return errors;
        }
        try { target = ResolveTarget(root, targetRelativePath); }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotSupportedException or PathTooLongException)
        {
            errors.Add(ex.Message);
            return errors;
        }
        string relative = Path.GetRelativePath(root, target);
        string[] segments = relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);
        string current = root;
        foreach (string segment in segments)
        {
            current = Path.Combine(current, segment);
            FileAttributes attributes;
            try { attributes = File.GetAttributes(current); }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { break; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                errors.Add($"Cannot inspect restore target {current}: {ex.Message}");
                break;
            }
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                errors.Add($"Restore target is a link or junction: {current}");
                break;
            }
        }
        return errors;
    }

    static bool IsSafeRelativePath(string relative)
    {
        if (string.IsNullOrEmpty(relative)) return false;
        string[] segments = relative.Split('/');
        foreach (string segment in segments)
        {
            if (segment.Length == 0 || segment is "." or "..") return false;
            if (segment.Contains('\\') || segment.Contains(':')) return false;
            if (segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
            if (segment.EndsWith('.') || segment.EndsWith(' ')) return false;
        }
        return true;
    }
}
