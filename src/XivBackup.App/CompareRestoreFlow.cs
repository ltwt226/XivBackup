using XivBackup.Core;

namespace XivBackup.App;

internal static class CompareRestoreFlow
{
    public static async Task<BackupArchive?> OpenArchiveAsync(string path,
        Func<string, string?, string?> promptPassword, CancellationToken token)
    {
        string? password = null;
        string? error = null;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                return await BackupArchiveReader.OpenAsync(path, password, token);
            }
            catch (BackupPasswordRequiredException)
            {
                error = null;
            }
            catch (BackupPasswordException ex)
            {
                error = ex.Message;
            }
            token.ThrowIfCancellationRequested();
            string? entered = promptPassword(path, error);
            if (entered is null) return null;
            password = entered;
        }
    }
}
