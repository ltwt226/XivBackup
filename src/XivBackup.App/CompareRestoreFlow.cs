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
                string? attemptPassword = password;
                return await Task.Run(() => BackupArchiveReader.OpenAsync(path, attemptPassword, token), token);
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
