namespace XivBackup.Core;

public sealed record LaunchOptions(string DataDir)
{
    public const string InstalledMarkerFileName = ".xivbackup-installed";

    public static string DefaultDataDir(string baseDir, string installedDataDir) =>
        File.Exists(Path.Combine(baseDir, InstalledMarkerFileName)) ? installedDataDir : baseDir;

    public static LaunchOptions Parse(string[] args, string baseDir)
    {
        if (args.Length == 0) return new(Path.GetFullPath(baseDir));
        if (args.Length == 2 && args[0] == "--data-dir" && !string.IsNullOrWhiteSpace(args[1]))
            return new(Path.GetFullPath(args[1]));
        throw new ArgumentException("Usage: XivBackup.exe [--data-dir <path>]");
    }
}
