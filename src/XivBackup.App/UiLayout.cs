namespace XivBackup.App;

internal static class UiLayout
{
    public const int WorkspaceMinimumHeight = 312;
    public const int LogBodyMinHeight = 72;
    public const int LogBodyMaxHeight = 144;
    public const int ActivityHeaderHeight = 44;
    public const int NoticeRowHeight = 60;
    public const int ProgressRowHeight = 4;

    public static int Scaled(int value, double dpiScale) => (int)Math.Round(value * dpiScale);

    public static int ExpandedLogBodyHeight(int clientHeight, bool noticeVisible, double dpiScale)
    {
        int overhead = Scaled(noticeVisible ? 256 : 196, dpiScale);
        int available = clientHeight - overhead - Scaled(WorkspaceMinimumHeight, dpiScale);
        return Math.Clamp(available, Scaled(LogBodyMinHeight, dpiScale), Scaled(LogBodyMaxHeight, dpiScale));
    }
}
