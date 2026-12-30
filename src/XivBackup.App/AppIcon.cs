using System.Drawing;

namespace XivBackup.App;

internal static class AppIcon
{
    public static Icon Load()
    {
        using var stream = typeof(AppIcon).Assembly.GetManifestResourceStream("XivBackup.ico")
            ?? throw new InvalidOperationException("Embedded application icon is missing.");
        return new Icon(stream);
    }
}
