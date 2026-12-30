using System.Drawing.Text;

namespace XivBackup.App;

internal readonly record struct UiFontFamilies(string Display, string Text, string Mono);

internal static class UiFontCatalog
{
    public static UiFontFamilies Resolve(IReadOnlySet<string> installed) => new(
        installed.Contains("Segoe UI Variable Display") ? "Segoe UI Variable Display" : "Segoe UI",
        installed.Contains("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI",
        installed.Contains("Cascadia Mono") ? "Cascadia Mono" : "Consolas");
}

internal sealed class UiFonts : IDisposable
{
    readonly Font[] owned;
    public Font Title { get; }
    public Font Section { get; }
    public Font Body { get; }
    public Font BodyStrong { get; }
    public Font Caption { get; }
    public Font Path { get; }
    public Font Log { get; }

    public UiFonts()
    {
        using var installed = new InstalledFontCollection();
        var families = UiFontCatalog.Resolve(
            installed.Families.Select(family => family.Name).ToHashSet(StringComparer.OrdinalIgnoreCase));
        Title = Make(families.Display, 15f, FontStyle.Bold);
        Section = Make(families.Text, 10.5f, FontStyle.Bold);
        Body = Make(families.Text, 10.5f, FontStyle.Regular);
        BodyStrong = Make(families.Text, 10.5f, FontStyle.Bold);
        Caption = Make(families.Text, 9f, FontStyle.Regular);
        Path = Make(families.Mono, 9.75f, FontStyle.Regular);
        Log = Make(families.Mono, 9f, FontStyle.Regular);
        owned = [Title, Section, Body, BodyStrong, Caption, Path, Log];
    }

    static Font Make(string family, float size, FontStyle style) =>
        new(family, size, style, GraphicsUnit.Point);

    public void Dispose()
    {
        foreach (var font in owned) font.Dispose();
    }
}
