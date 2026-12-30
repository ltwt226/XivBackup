using XivBackup.Core;

namespace XivBackup.App;

internal sealed partial class MainForm
{
    string? PromptCreateBackupPassword()
    {
        using var dialog = new BackupPasswordDialog(palette, fonts, ZoomFactor, PasswordDialogMode.Create,
            "Encrypt backup",
            "Enter a password for this backup. It is not saved and cannot be recovered.",
            "Create Backup");
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.ResultPassword : null;
    }

    string? PromptArchivePassword(string title, string message, string acceptText, string? error = null)
    {
        using var dialog = new BackupPasswordDialog(palette, fonts, ZoomFactor, PasswordDialogMode.Prompt,
            title, message, acceptText, error);
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.ResultPassword : null;
    }
}
