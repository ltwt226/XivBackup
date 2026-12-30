namespace XivBackup.App;

internal sealed class ThemePalette
{
    public string Name { get; }
    readonly Dictionary<string, Color> colors;
    ThemePalette(string name, Dictionary<string, string> values)
    { Name = name; colors = values.ToDictionary(p => p.Key, p => ColorTranslator.FromHtml(p.Value)); }
    public Color this[string key] => colors[key];

    public static ThemePalette For(string theme) => theme == "Dark" ? new("Dark", new()
    {
        ["Background"]="#10111B", ["Surface"]="#191B29", ["Input"]="#131521",
        ["Ink"]="#F1F0FF", ["Muted"]="#B3B6CD", ["Border"]="#303449", ["BorderStrong"]="#6B7395",
        ["Accent"]="#AAA5FF", ["PrimaryText"]="#171330", ["Hover"]="#292B43", ["PrimaryHover"]="#C0BCFF",
        ["BrandStart"]="#514BC6", ["BrandEnd"]="#8276E8",
        ["DisabledBack"]="#202235", ["DisabledText"]="#A9ADC7",
        ["Log"]="#10121D", ["LogText"]="#D8DBF2",
        ["ReadyText"]="#BDB9FF", ["SuccessText"]="#8DE2B1", ["WarningText"]="#F4CF82",
        ["FailedText"]="#FFA9B8", ["RunningText"]="#BDB9FF"
    }) : new("Light", new()
    {
        ["Background"]="#F3F4F9", ["Surface"]="#FFFFFF", ["Input"]="#F8F9FD",
        ["Ink"]="#24243B", ["Muted"]="#555A75", ["Border"]="#DFE2EE", ["BorderStrong"]="#757D9E",
        ["Accent"]="#514BC6", ["PrimaryText"]="#FFFFFF", ["Hover"]="#ECEBFF", ["PrimaryHover"]="#423BB1",
        ["BrandStart"]="#514BC6", ["BrandEnd"]="#8276E8",
        ["DisabledBack"]="#EEF0F6", ["DisabledText"]="#626780",
        ["Log"]="#202238", ["LogText"]="#E0E2F8",
        ["ReadyText"]="#514BC6", ["SuccessText"]="#207348", ["WarningText"]="#855600",
        ["FailedText"]="#A72740", ["RunningText"]="#514BC6"
    });
}
