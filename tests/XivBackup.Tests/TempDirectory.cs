namespace XivBackup.Tests;

internal sealed class TempDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("XivBackupTests-").FullName;
    public void Dispose() => Directory.Delete(Path, true);
}
