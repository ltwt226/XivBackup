using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using XivBackup.Core;

namespace XivBackup.App;

internal sealed record BackupHistoryListRow(BackupHistoryEntry Entry, BackupVerificationResult? Verification);

internal sealed class BackupHistoryList : Control
{
    readonly List<BackupHistoryListRow> rows = [];
    readonly ToolTip rowTips = new();
    ThemePalette? palette;
    string emptyText = "";
    int selectedIndex = -1;
    int topIndex;
    int hoveredIndex = -1;
    bool draggingThumb;
    int dragOffset;

    public event EventHandler? SelectionChanged;

    public BackupHistoryList()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.List;
    }

    public void ApplyPalette(ThemePalette value)
    {
        palette = value;
        Invalidate();
    }

    public void SetRows(IReadOnlyList<BackupHistoryListRow> items, string emptyTextValue)
    {
        int previous = selectedIndex;
        rows.Clear();
        rows.AddRange(items);
        emptyText = emptyTextValue;
        topIndex = 0;
        hoveredIndex = -1;
        selectedIndex = rows.Count > 0 ? 0 : -1;
        UpdateAccessibleDescription();
        if (selectedIndex != previous) SelectionChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => selectedIndex;
        set
        {
            int clamped = rows.Count == 0 ? -1 : Math.Clamp(value, -1, rows.Count - 1);
            if (clamped == selectedIndex) return;
            selectedIndex = clamped;
            EnsureSelectedVisible();
            UpdateAccessibleDescription();
            Invalidate();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public BackupHistoryListRow? SelectedRow =>
        selectedIndex >= 0 && selectedIndex < rows.Count ? rows[selectedIndex] : null;

    public string? SelectedPath => SelectedRow?.Entry.Path;

    public bool SelectPath(string? path)
    {
        if (path is null) return false;
        int index = rows.FindIndex(row => string.Equals(row.Entry.Path, path, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return false;
        SelectedIndex = index;
        return true;
    }

    public static string FormatDate(DateTime timestamp) =>
        timestamp.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    public static string FormatSize(long bytes)
    {
        if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " KB";
        return (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
    }

    public static string ReportText(BackupHistoryEntry entry) => entry.Status switch
    {
        BackupReportStatus.Ok => "OK",
        BackupReportStatus.Warnings => $"Warnings ({entry.WarningCount})",
        BackupReportStatus.Failed => "Failed",
        BackupReportStatus.Encrypted => "Encrypted",
        _ => "Unknown"
    };

    public static string ChecksText(BackupChecksumState state) => state switch
    {
        BackupChecksumState.Sha256 => "SHA-256",
        BackupChecksumState.Legacy => "Legacy",
        BackupChecksumState.Encrypted => "Encrypted",
        _ => "Unknown"
    };

    public static string VerifyText(BackupVerificationResult? result) => result?.Outcome switch
    {
        null => "—",
        BackupVerificationOutcome.Verified => "Verified",
        BackupVerificationOutcome.LegacyVerified => "Legacy OK",
        _ => "Failed"
    };

    public static string AccessibleSummary(BackupHistoryListRow row) =>
        $"{row.Entry.FileName}, {FormatDate(row.Entry.Timestamp)}, {FormatSize(row.Entry.SizeBytes)}, " +
        $"report {ReportText(row.Entry)}, checksums {ChecksText(row.Entry.Checksums)}, " +
        $"verification {VerifyText(row.Verification)}" +
        (string.IsNullOrWhiteSpace(row.Entry.Detail) ? "" : $", {row.Entry.Detail}");

    void UpdateAccessibleDescription() =>
        AccessibleDescription = SelectedRow is { } row ? AccessibleSummary(row) : emptyText;

    int Scale(int value) => UiDrawing.Scale(this, value);
    internal int HeaderHeight => Math.Max(Scale(20), Font.Height + Scale(4));
    internal int RowHeight => Math.Max(Scale(26), Font.Height + Scale(8));
    internal int HoveredIndex => hoveredIndex;
    int ScrollbarWidth => Scale(10);
    bool Overflow => rows.Count > VisibleRowCount;
    int VisibleRowCount => Math.Max(1, (ClientSize.Height - HeaderHeight) / Math.Max(1, RowHeight));

    internal int RowIndexAt(Point point)
    {
        if (rows.Count == 0 || point.Y < HeaderHeight) return -1;
        int display = (point.Y - HeaderHeight) / Math.Max(1, RowHeight);
        if (display < 0 || display >= VisibleRowCount) return -1;
        int index = topIndex + display;
        return index < rows.Count ? index : -1;
    }

    void EnsureSelectedVisible()
    {
        if (selectedIndex < 0)
        {
            topIndex = 0;
            return;
        }
        int visible = VisibleRowCount;
        if (selectedIndex < topIndex) topIndex = selectedIndex;
        else if (selectedIndex >= topIndex + visible) topIndex = selectedIndex - visible + 1;
        topIndex = Math.Clamp(topIndex, 0, Math.Max(0, rows.Count - visible));
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (palette is { } p) e.Graphics.Clear(p["Surface"]);
        else e.Graphics.Clear(Parent?.BackColor ?? BackColor);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (palette is not { } p) return;
        var g = e.Graphics;
        g.Clear(p["Surface"]);
        if (rows.Count == 0)
        {
            var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
            var bounds = new Rectangle(Scale(8), Scale(4), Math.Max(1, ClientSize.Width - Scale(16)),
                Math.Max(1, ClientSize.Height - Scale(8)));
            TextRenderer.DrawText(g, emptyText, Font, bounds, p["Muted"], flags);
            DrawFocus(g, p);
            return;
        }

        int header = HeaderHeight;
        int rowHeight = RowHeight;
        int visible = VisibleRowCount;
        topIndex = Math.Clamp(topIndex, 0, Math.Max(0, rows.Count - visible));
        bool overflow = Overflow;
        int scrollReserve = overflow ? ScrollbarWidth : 0;

        var headerFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        var area = ColumnBounds(0, header, scrollReserve);
        DrawHeaderColumn(g, "Date", area, p, headerFlags, 0);
        DrawHeaderColumn(g, "Size", area, p, headerFlags, 1);
        DrawHeaderColumn(g, "Report", area, p, headerFlags, 2);
        DrawHeaderColumn(g, "Checks", area, p, headerFlags, 3);
        DrawHeaderColumn(g, "Verify", area, p, headerFlags, 4);
        using (var border = new Pen(p["Border"], Math.Max(1, Scale(1))))
            g.DrawLine(border, 0, header - 1, ClientSize.Width, header - 1);

        var rowFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        for (int display = 0; display < visible && topIndex + display < rows.Count; display++)
        {
            int index = topIndex + display;
            var row = rows[index];
            int y = header + display * rowHeight;
            if (index == selectedIndex || index == hoveredIndex)
            {
                using var selectedBrush = new SolidBrush(p["Hover"]);
                g.FillRectangle(selectedBrush, 0, y, ClientSize.Width, rowHeight);
                using var marker = new SolidBrush(p["Accent"]);
                g.FillRectangle(marker, 0, y, Math.Max(1, Scale(3)), rowHeight);
            }
            var rowArea = ColumnBounds(y, rowHeight, scrollReserve);
            Color reportColor = row.Entry.Status switch
            {
                BackupReportStatus.Ok => p["SuccessText"],
                BackupReportStatus.Warnings => p["WarningText"],
                BackupReportStatus.Failed => p["FailedText"],
                BackupReportStatus.Encrypted => p["Ink"],
                _ => p["Muted"]
            };
            Color verifyColor = row.Verification?.Outcome switch
            {
                null => p["Muted"],
                BackupVerificationOutcome.Failed => p["FailedText"],
                _ => p["SuccessText"]
            };
            DrawCell(g, FormatDate(row.Entry.Timestamp), rowArea[0], rowFlags, p["Ink"]);
            DrawCell(g, FormatSize(row.Entry.SizeBytes), rowArea[1], rowFlags, p["Ink"]);
            DrawCell(g, ReportText(row.Entry), rowArea[2], rowFlags, reportColor);
            DrawCell(g, ChecksText(row.Entry.Checksums), rowArea[3], rowFlags, p["Ink"]);
            DrawCell(g, VerifyText(row.Verification), rowArea[4], rowFlags, verifyColor);
            using var separator = new Pen(p["Border"], Math.Max(1, Scale(1)));
            g.DrawLine(separator, 0, y + rowHeight - 1, ClientSize.Width, y + rowHeight - 1);
        }
        if (overflow) DrawScrollbar(g, p, visible);
        DrawFocus(g, p);
    }

    static int[] ColumnWidths(Rectangle area)
    {
        double[] fractions = [0.27, 0.14, 0.22, 0.15, 0.22];
        var result = new int[5];
        int used = 0;
        for (int i = 0; i < 4; i++)
        {
            result[i] = (int)Math.Round(area.Width * fractions[i]);
            used += result[i];
        }
        result[4] = Math.Max(0, area.Width - used);
        return result;
    }

    Rectangle[] ColumnBounds(int y, int height, int scrollReserve)
    {
        int left = Scale(8);
        int width = Math.Max(1, ClientSize.Width - left - scrollReserve - Scale(4));
        var area = new Rectangle(left, y, width, height);
        var widths = ColumnWidths(area);
        var columns = new Rectangle[5];
        int x = left;
        for (int i = 0; i < 5; i++)
        {
            columns[i] = new Rectangle(x, y, Math.Max(1, widths[i]), height);
            x += widths[i];
        }
        return columns;
    }

    void DrawHeaderColumn(Graphics g, string text, Rectangle[] columns, ThemePalette p, TextFormatFlags flags, int index) =>
        TextRenderer.DrawText(g, text, Font, columns[index], p["Muted"], flags);

    void DrawCell(Graphics g, string text, Rectangle bounds, TextFormatFlags flags, Color color) =>
        TextRenderer.DrawText(g, text, Font, bounds, color, flags);

    void DrawFocus(Graphics g, ThemePalette p)
    {
        if (!Focused || !ShowFocusCues) return;
        int inset = Scale(1);
        using var pen = new Pen(p["Accent"], Math.Max(1, Scale(2)));
        g.DrawRectangle(pen, inset, inset, Math.Max(0, ClientSize.Width - inset * 2 - 1),
            Math.Max(0, ClientSize.Height - inset * 2 - 1));
    }

    Rectangle ScrollbarThumb(int visible)
    {
        if (rows.Count <= visible || ClientSize.Height < Scale(8)) return Rectangle.Empty;
        int width = Math.Max(2, Scale(4));
        int height = Math.Clamp(ClientSize.Height * visible / rows.Count, Math.Min(Scale(18), ClientSize.Height), ClientSize.Height);
        int travel = Math.Max(0, ClientSize.Height - height);
        int maxTop = Math.Max(1, rows.Count - visible);
        int top = travel * Math.Clamp(topIndex, 0, maxTop) / maxTop;
        return new Rectangle(ClientSize.Width - width - Scale(2), top, width, height);
    }

    void DrawScrollbar(Graphics g, ThemePalette p, int visible)
    {
        var thumb = ScrollbarThumb(visible);
        if (thumb.IsEmpty) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = UiDrawing.Rounded(thumb, Math.Max(1, thumb.Width / 2));
        using var brush = new SolidBrush(draggingThumb ? p["Accent"] : p["BorderStrong"]);
        g.FillPath(brush, path);
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        EnsureSelectedVisible();
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        EnsureSelectedVisible();
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        int visible = VisibleRowCount;
        if (Overflow)
        {
            var thumb = ScrollbarThumb(visible);
            if (thumb.Contains(e.Location))
            {
                draggingThumb = true;
                dragOffset = e.Y - thumb.Top;
                Capture = true;
                Invalidate();
                return;
            }
            if (e.X >= ClientSize.Width - ScrollbarWidth)
            {
                int delta = e.Y < (thumb.IsEmpty ? 0 : thumb.Top) ? -visible : visible;
                topIndex = Math.Clamp(topIndex + delta, 0, Math.Max(0, rows.Count - visible));
                Invalidate();
                return;
            }
        }
        int row = RowIndexAt(e.Location);
        if (row >= 0) SelectedIndex = row;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (draggingThumb)
        {
            if (!Overflow) return;
            int visible = VisibleRowCount;
            var thumb = ScrollbarThumb(visible);
            if (thumb.IsEmpty) return;
            int travel = Math.Max(1, ClientSize.Height - thumb.Height);
            int position = Math.Clamp(e.Y - dragOffset, 0, travel);
            int maxTop = Math.Max(0, rows.Count - visible);
            topIndex = (int)Math.Round(maxTop * (double)position / travel);
            Invalidate();
            return;
        }
        int row = RowIndexAt(e.Location);
        if (row == hoveredIndex) return;
        hoveredIndex = row;
        if (IsHandleCreated)
        {
            if (row >= 0 && row < rows.Count)
            {
                string summary = AccessibleSummary(rows[row]);
                rowTips.SetToolTip(this, summary);
                rowTips.Show(summary, this, e.X + Scale(14), e.Y + Scale(18), 8000);
            }
            else rowTips.Hide(this);
        }
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hoveredIndex == -1) return;
        hoveredIndex = -1;
        if (IsHandleCreated) rowTips.Hide(this);
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) rowTips.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!draggingThumb) return;
        draggingThumb = false;
        Capture = false;
        Invalidate();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && draggingThumb)
        {
            draggingThumb = false;
            Invalidate();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        int visible = VisibleRowCount;
        if (rows.Count <= visible) return;
        int delta = -Math.Sign(e.Delta) * Math.Max(1, Math.Min(3, visible - 1));
        topIndex = Math.Clamp(topIndex + delta, 0, Math.Max(0, rows.Count - visible));
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End ||
        base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (rows.Count == 0) { base.OnKeyDown(e); return; }
        int current = selectedIndex >= 0 ? selectedIndex : 0;
        int visible = VisibleRowCount;
        int? target = e.KeyCode switch
        {
            Keys.Up => Math.Max(0, current - 1),
            Keys.Down => Math.Min(rows.Count - 1, current + 1),
            Keys.PageUp => Math.Max(0, current - visible),
            Keys.PageDown => Math.Min(rows.Count - 1, current + visible),
            Keys.Home => 0,
            Keys.End => rows.Count - 1,
            _ => null
        };
        if (target is { } index)
        {
            SelectedIndex = index;
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        base.OnKeyDown(e);
    }
}
