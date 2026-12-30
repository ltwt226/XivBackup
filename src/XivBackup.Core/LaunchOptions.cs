namespace XivBackup.Core;

public sealed record LaunchOptions(string DataDir)
{
    public const string InstalledMarkerFileName = ".xivbackup-installed";

    public static string DefaultDataDir(string baseDir, string installedDataDir) =>
        File.Exists(Path.Combine(baseDir, InstalledMarkerFileName)) ? installedDataDir : baseDir;

    const string Usage = "Usage: XivBackup.exe [--data-dir <path>]";

    public static LaunchOptions Parse(string[] args, string baseDir)
    {
        if (args.Length == 0) return new(Resolve(baseDir));
        if (args.Length == 2 && args[0] == "--data-dir" && !string.IsNullOrWhiteSpace(args[1]))
            return new(Resolve(args[1]));
        throw new ArgumentException(Usage);
    }

    static string Resolve(string path)
    {
        try { return Path.GetFullPath(path); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
        {
            throw new ArgumentException(Usage, ex);
        }
    }
}
