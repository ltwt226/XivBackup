using System.Runtime.InteropServices;

namespace XivBackup.App;

internal static class WindowsDpi
{
    [DllImport("user32.dll")]
    static extern uint GetDpiForSystem();

    public static int SystemDpi()
    {
        try
        {
            uint dpi = GetDpiForSystem();
            return dpi > 0 ? (int)dpi : 96;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return 96;
        }
    }
}
