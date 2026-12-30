using System.Drawing.Text;

namespace XivBackup.App;

internal readonly record struct UiFontFamilies(string Display, string Text, string Mono);

internal enum UiFontRole { Title, Section, Body, BodyStrong, Caption, Path, Log }

internal static class UiFontCatalog
{
    public static UiFontFamilies Resolve(IReadOnlySet<string> installed) => new(
        installed.Contains("Segoe UI Variable Display") ? "Segoe UI Variable Display" : "Segoe UI",
        installed.Contains("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI",
        installed.Contains("Cascadia Mono") ? "Cascadia Mono" : "Consolas");
}

internal sealed class UiFonts : IDisposable
{
    readonly Font[] fonts;
    public Font Title => Get(UiFontRole.Title);
    public Font Section => Get(UiFontRole.Section);
    public Font Body => Get(UiFontRole.Body);
    public Font BodyStrong => Get(UiFontRole.BodyStrong);
    public Font Caption => Get(UiFontRole.Caption);
    public Font Path => Get(UiFontRole.Path);
    public Font Log => Get(UiFontRole.Log);

    public UiFonts(double zoom = 1.0)
    {
        using var installed = new InstalledFontCollection();
        var families = UiFontCatalog.Resolve(
            installed.Families.Select(family => family.Name).ToHashSet(StringComparer.OrdinalIgnoreCase));
        float At(float points) => (float)(points * zoom);
        fonts =
        [
            Make(families.Display, At(15f), FontStyle.Bold),
            Make(families.Text, At(10.5f), FontStyle.Bold),
            Make(families.Text, At(10.5f), FontStyle.Regular),
            Make(families.Text, At(10.5f), FontStyle.Bold),
            Make(families.Text, At(9f), FontStyle.Regular),
            Make(families.Mono, At(9.75f), FontStyle.Regular),
            Make(families.Mono, At(9f), FontStyle.Regular)
        ];
    }

    public static double PointScale(int zoomPercent, int deviceDpi, int systemDpi) =>
        (zoomPercent / 100.0) * (deviceDpi / (double)Math.Max(1, systemDpi));

    public Font Get(UiFontRole role) => fonts[(int)role];

    static Font Make(string family, float size, FontStyle style) =>
        new(family, size, style, GraphicsUnit.Point);

    public void Dispose()
    {
        foreach (var font in fonts) font.Dispose();
    }
}
