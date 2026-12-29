namespace XivBackup.Core;

public interface IPreflightProbe
{
    bool DirectoryExists(string path);
    void CreateDirectory(string path);
    bool CanWriteDirectory(string path);
    long? AvailableBytes(string path);
    IReadOnlyList<string> RunningProcessNames();
}
