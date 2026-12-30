using Microsoft.Win32;
using System.Security;
using XivBackup.Core;

namespace XivBackup.App;

internal static class WindowsTheme
{
    const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static bool? IsDarkAppTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key is null ? null : ThemeResolver.InterpretRegistryValue(key.GetValue("AppsUseLightTheme"));
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            return null;
        }
    }
}
