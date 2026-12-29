using System.Drawing;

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
        ["Background"]="#070B10", ["Surface"]="#101822", ["Input"]="#0A1119", ["Ink"]="#F2F6FC",
        ["Muted"]="#BDCBD9", ["Border"]="#566A82", ["Accent"]="#43D5C5", ["PrimaryText"]="#08211E",
        ["Hover"]="#26384A", ["PrimaryHover"]="#75E4D8", ["Header"]="#0E1621", ["Stripe"]="#43D5C5",
        ["HeaderText"]="#FFFFFF", ["HeaderMuted"]="#BDCBD9", ["HeaderButton"]="#223247",
        ["DisabledBack"]="#192432", ["DisabledText"]="#B3C3D4", ["Log"]="#05080D", ["LogText"]="#E2EDF7",
        ["ReadyBack"]="#1F3042", ["ReadyText"]="#F2F6FC", ["SuccessBack"]="#143729", ["SuccessText"]="#A6F0BE",
        ["WarningBack"]="#3B2E13", ["WarningText"]="#FFE29A", ["FailedBack"]="#402029", ["FailedText"]="#FFC0C9",
        ["RunningBack"]="#172F46", ["RunningText"]="#B9E2FF"
    }) : new("Light", new()
    {
        ["Background"]="#F2F5F8", ["Surface"]="#FFFFFF", ["Input"]="#FFFFFF", ["Ink"]="#1C2B3D",
        ["Muted"]="#4E6072", ["Border"]="#D1DBE4", ["Accent"]="#006F79", ["PrimaryText"]="#FFFFFF",
        ["Hover"]="#E2EEF1", ["PrimaryHover"]="#005B64", ["Header"]="#1C2B3D", ["Stripe"]="#2CC5BE",
        ["HeaderText"]="#FFFFFF", ["HeaderMuted"]="#B9CCDA", ["HeaderButton"]="#304457",
        ["DisabledBack"]="#EDF1F5", ["DisabledText"]="#526578", ["Log"]="#1C2B3D", ["LogText"]="#DCE8F1",
        ["ReadyBack"]="#E1E9EF", ["ReadyText"]="#1C2B3D", ["SuccessBack"]="#DCF5E0", ["SuccessText"]="#185C26",
        ["WarningBack"]="#FFF3CD", ["WarningText"]="#856404", ["FailedBack"]="#F8D7DA", ["FailedText"]="#721C24",
        ["RunningBack"]="#D9EDF7", ["RunningText"]="#145380"
    });
}
