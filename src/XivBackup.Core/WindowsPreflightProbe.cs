using System.Diagnostics;

namespace XivBackup.Core;

public sealed class WindowsPreflightProbe : IPreflightProbe
{
    public bool DirectoryExists(string path) => Directory.Exists(path);
    public void CreateDirectory(string path) => Directory.CreateDirectory(path);
    public bool CanWriteDirectory(string path)
    {
        var probe = Path.Combine(path, ".xivbackup-write-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var file = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.WriteByte(1);
            return true;
        }
        finally { if (File.Exists(probe)) File.Delete(probe); }
    }
    public long? AvailableBytes(string path)
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace; }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { return null; }
    }
    public IReadOnlyList<string> RunningProcessNames()
    {
        var processes = Process.GetProcesses();
        try { return processes.Select(p => { try { return p.ProcessName; } catch (InvalidOperationException) { return ""; } }).ToArray(); }
        finally { foreach (var process in processes) process.Dispose(); }
    }
}
