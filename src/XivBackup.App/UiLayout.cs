namespace XivBackup.App;

internal readonly record struct LayoutHeights(int WorkspaceRowHeight, int LogBodyHeight);

internal static class UiLayout
{
    public const int WorkspaceMinimumHeight = 312;
    public const int WorkspaceMaximumHeight = 564;
    public const int WorkspaceMarginHeight = 12;
    public const int MaxContentWidth = 1120;
    public const int LogBodyMinHeight = 72;
    public const int LogBodyMaxHeight = 144;
    public const int LogBodyTallMaxHeight = 320;
    public const int ActivityHeaderHeight = 44;
    public const int NoticeRowHeight = 60;
    public const int ProgressRowHeight = 4;

    public static int Scaled(int value, double dpiScale) => (int)Math.Round(value * dpiScale);

    public static double ScaleFactor(int deviceDpi, int zoomPercent) => deviceDpi / 96.0 * (zoomPercent / 100.0);

    public static int ExpandedLogBodyHeight(int clientHeight, bool noticeVisible, double dpiScale)
    {
        int overhead = Scaled(noticeVisible ? 256 : 196, dpiScale);
        int available = clientHeight - overhead - Scaled(WorkspaceMinimumHeight, dpiScale);
        return Math.Clamp(available, Scaled(LogBodyMinHeight, dpiScale), Scaled(LogBodyMaxHeight, dpiScale));
    }

    public static LayoutHeights CalculateHeights(int clientHeight, bool noticeVisible, bool logExpanded, double dpiScale)
    {
        int budget = Math.Max(0, clientHeight - Scaled(184 + (noticeVisible ? 60 : 0), dpiScale));
        int maxRow = Scaled(WorkspaceMaximumHeight + WorkspaceMarginHeight, dpiScale);
        if (!logExpanded) return new LayoutHeights(Math.Min(budget, maxRow), 0);
        int baseBody = ExpandedLogBodyHeight(clientHeight, noticeVisible, dpiScale);
        int workspaceBeforeCap = budget - baseBody;
        if (workspaceBeforeCap <= maxRow) return new LayoutHeights(workspaceBeforeCap, baseBody);
        int tallMax = Scaled(LogBodyTallMaxHeight, dpiScale);
        int body = baseBody + Math.Min(workspaceBeforeCap - maxRow, tallMax - baseBody);
        return new LayoutHeights(maxRow, body);
    }

    public static LayoutHeights CalculateHistoryHeights(int clientHeight, bool noticeVisible, bool historyExpanded, double dpiScale)
    {
        int budget = Math.Max(0, clientHeight - Scaled(184 + (noticeVisible ? 60 : 0), dpiScale));
        int maxRow = Scaled(WorkspaceMaximumHeight + WorkspaceMarginHeight, dpiScale);
        if (!historyExpanded) return new LayoutHeights(Math.Min(budget, maxRow), 0);
        int available = clientHeight - Scaled(196 + (noticeVisible ? 60 : 0), dpiScale) -
            Scaled(WorkspaceMinimumHeight, dpiScale);
        int body = Math.Clamp(available, Scaled(LogBodyMinHeight, dpiScale), Scaled(LogBodyTallMaxHeight, dpiScale));
        return new LayoutHeights(Math.Min(Math.Max(0, budget - body), maxRow), body);
    }
}
