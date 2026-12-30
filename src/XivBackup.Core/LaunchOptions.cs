namespace XivBackup.Core;

public sealed record LaunchOptions(string DataDir)
{
    public const string InstalledMarkerFileName = ".xivbackup-installed";

    public static string DefaultDataDir(string baseDir, string installedDataDir) =>
        File.Exists(Path.Combine(baseDir, InstalledMarkerFileName)) ? installedDataDir : baseDir;

    const string Usage = "Usage: XivBackup.exe [--data-dir <path>]";
    static readonly char[] InvalidNameChars = [.. Path.GetInvalidFileNameChars(), '<', '>', ':', '"', '|', '?', '*', '\\', '/'];
    static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    public static LaunchOptions Parse(string[] args, string baseDir)
    {
        if (args.Length == 0) return new(Resolve(baseDir));
        if (args.Length == 2 && args[0] == "--data-dir" && !string.IsNullOrWhiteSpace(args[1]))
            return new(Resolve(args[1]));
        throw new ArgumentException(Usage);
    }

    static string Resolve(string path)
    {
        string full;
        try { full = Path.GetFullPath(path); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
        {
            throw new ArgumentException(Usage, ex);
        }
        if (!IsValidPath(full)) throw new ArgumentException(Usage);
        return full;
    }

    static bool IsValidPath(string fullPath)
    {
        var root = Path.GetPathRoot(fullPath) ?? "";
        foreach (var segment in fullPath[root.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment is "." or ".." || segment.EndsWith('.') || segment.EndsWith(' ')) return false;
            if (segment.Any(c => c < 32 || InvalidNameChars.Contains(c))) return false;
            var dot = segment.IndexOf('.');
            var stem = (dot >= 0 ? segment[..dot] : segment).TrimEnd(' ');
            if (ReservedNames.Contains(stem)) return false;
        }
        return true;
    }
}
