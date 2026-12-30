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
        ["Background"]="#161615", ["Surface"]="#1E1E1C", ["Input"]="#252422",
        ["Ink"]="#F3F1EC", ["Muted"]="#B4AFA6", ["Border"]="#302E2B", ["BorderStrong"]="#888379",
        ["Accent"]="#DCA8E8", ["PrimaryText"]="#1C1020", ["Hover"]="#2B2A27", ["PrimaryHover"]="#E8C2F2",
        ["DisabledBack"]="#252421", ["DisabledText"]="#959087",
        ["Log"]="#121211", ["LogText"]="#E7E5DF",
        ["ReadyText"]="#DCA8E8", ["SuccessText"]="#84D6A7", ["WarningText"]="#EDCF7B",
        ["FailedText"]="#FF9E97", ["RunningText"]="#DCA8E8"
    }) : new("Light", new()
    {
        ["Background"]="#F5F4F1", ["Surface"]="#FFFFFF", ["Input"]="#FAF9F7",
        ["Ink"]="#1C1B19", ["Muted"]="#636059", ["Border"]="#E2DFD9", ["BorderStrong"]="#8A857B",
        ["Accent"]="#6F3A78", ["PrimaryText"]="#FFFFFF", ["Hover"]="#EFECE7", ["PrimaryHover"]="#5E3065",
        ["DisabledBack"]="#F0EEE9", ["DisabledText"]="#6B6760",
        ["Log"]="#FAF9F7", ["LogText"]="#2A2825",
        ["ReadyText"]="#6F3A78", ["SuccessText"]="#1E6B47", ["WarningText"]="#7A5200",
        ["FailedText"]="#B3261E", ["RunningText"]="#6F3A78"
    });
}
