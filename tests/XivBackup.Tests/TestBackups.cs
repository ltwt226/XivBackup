using System.Text;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class TestBackups
{
    public static ArchiveItem Text(string entry, string content) =>
        new(entry, Content: Encoding.UTF8.GetBytes(content), Required: true);

    public static Task<string> WriteAsync(string path, params ArchiveItem[] items) =>
        WriteAsync(path, null, items);

    public static Task<string> WriteEncryptedAsync(string path, string password, params ArchiveItem[] items) =>
        WriteAsync(path, password, items);

    static async Task<string> WriteAsync(string path, string? password, ArchiveItem[] items)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var writer = new VerifiedZipWriter { EncryptionIterationsOverride = 1000 };
        var result = await writer.WriteAsync(path, items, _ => "Synthetic report", default,
            password is null ? null : new BackupEncryption(password));
        return result.Path;
    }
}
