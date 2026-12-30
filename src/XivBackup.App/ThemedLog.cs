using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace XivBackup.App;

internal sealed class ThemedLogTextBox : TextBox
{
    const int GetFirstVisibleLine = 0x00CE, GetLineCount = 0x00BA, LineScroll = 0x00B6;
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    static extern nint SendMessage(nint hwnd, int message, nint wparam, nint lparam);

    public event EventHandler? ScrollChanged;
    public int FirstLine => IsHandleCreated ? (int)SendMessage(Handle, GetFirstVisibleLine, 0, 0) : 0;
    public int LineCount => IsHandleCreated ? Math.Max(1, (int)SendMessage(Handle, GetLineCount, 0, 0)) : 1;
    public int VisibleLines => Math.Max(1, ClientSize.Height / Math.Max(1, Font.Height));

    public void ScrollToLine(int line)
    {
        if (!IsHandleCreated) return;
        int delta = Math.Clamp(line, 0, Math.Max(0, LineCount - VisibleLines)) - FirstLine;
        if (delta != 0) SendMessage(Handle, LineScroll, 0, delta);
        ScrollChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); ScrollChanged?.Invoke(this, e); }
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); ScrollChanged?.Invoke(this, e); }
    protected override void WndProc(ref Message m)
    {
        int message = m.Msg;
        base.WndProc(ref m);
        if (message is 0x020A or 0x0115 or 0x0101 or 0x0202 or 0x0007)
            ScrollChanged?.Invoke(this, EventArgs.Empty);
    }
}

internal sealed class LogScrollBar : Control
{
    readonly ThemedLogTextBox log;
    ThemePalette? palette;
    bool dragging, hovered;
    int dragOffset;

    public LogScrollBar(ThemedLogTextBox log)
    {
        this.log = log;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        AccessibleRole = AccessibleRole.ScrollBar; AccessibleName = "Activity log scroll bar";
        AccessibleDescription = "Scroll the activity log with arrow keys or Page Up and Page Down.";
        TabStop = false;
        log.ScrollChanged += LogChanged;
    }
    void LogChanged(object? sender, EventArgs e) { TabStop = log.LineCount > log.VisibleLines; Invalidate(); }
    public void ApplyPalette(ThemePalette p) { palette = p; Invalidate(); }
    protected override AccessibleObject CreateAccessibilityInstance() => new ScrollAccessibleObject(this);

    sealed class ScrollAccessibleObject(LogScrollBar owner) : ControlAccessibleObject(owner)
    {
        public override string? Name { get => "Activity log scroll bar"; set { } }
        public override AccessibleRole Role => AccessibleRole.ScrollBar;
        public override string? Value
        {
            get => (100 * owner.log.FirstLine / Math.Max(1, owner.log.LineCount - owner.log.VisibleLines)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            set
            {
                if (int.TryParse(value, out int percent))
                    owner.log.ScrollToLine(Math.Clamp(percent, 0, 100) * Math.Max(0, owner.log.LineCount - owner.log.VisibleLines) / 100);
            }
        }
    }

    Rectangle Thumb()
    {
        int count = log.LineCount, visible = log.VisibleLines;
        if (count <= visible || Height < 8) return Rectangle.Empty;
        int width = Math.Max(1, UiDrawing.Scale(this, 4));
        int height = Math.Clamp(Height * visible / count, Math.Min(UiDrawing.Scale(this, 18), Height), Height);
        int top = (Height - height) * Math.Clamp(log.FirstLine, 0, count - visible) / Math.Max(1, count - visible);
        return new((Width - width) / 2, top, width, height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (palette is not { } p) return;
        var g = e.Graphics;
        g.Clear(p["Log"]); g.SmoothingMode = SmoothingMode.AntiAlias;
        var thumb = Thumb();
        if (thumb.IsEmpty) return;
        using var track = new SolidBrush(Color.FromArgb(45, p["LogText"]));
        using var fill = new SolidBrush(hovered || dragging ? p["Accent"] : Color.FromArgb(150, p["LogText"]));
        int radius = (thumb.Width + 1) / 2;
        using var trackPath = UiDrawing.Rounded(new(thumb.Left, 0, thumb.Width, Height), radius);
        using var thumbPath = UiDrawing.Rounded(thumb, radius);
        g.FillPath(track, trackPath); g.FillPath(fill, thumbPath);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle);
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        var thumb = Thumb();
        if (thumb.IsEmpty) return;
        Focus();
        dragging = true; Capture = true;
        dragOffset = thumb.Contains(thumb.Left + 1, e.Y) ? e.Y - thumb.Top : thumb.Height / 2;
        MoveThumb(e.Y); Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (dragging) MoveThumb(e.Y); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; Capture = false; Invalidate(); }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) { dragging = false; Invalidate(); } }
    protected override void OnMouseWheel(MouseEventArgs e)
    { base.OnMouseWheel(e); log.ScrollToLine(log.FirstLine - Math.Sign(e.Delta) * 3); }
    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        int? line = e.KeyCode switch
        {
            Keys.Up => log.FirstLine - 1, Keys.Down => log.FirstLine + 1,
            Keys.PageUp => log.FirstLine - log.VisibleLines, Keys.PageDown => log.FirstLine + log.VisibleLines,
            Keys.Home => 0, Keys.End => log.LineCount, _ => null
        };
        if (line is { } target) { log.ScrollToLine(target); e.Handled = true; e.SuppressKeyPress = true; }
        base.OnKeyDown(e);
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    void MoveThumb(int y)
    {
        var thumb = Thumb();
        if (thumb.IsEmpty) return;
        int travel = Math.Max(1, Height - thumb.Height);
        int position = Math.Clamp(y - dragOffset, 0, travel);
        log.ScrollToLine((int)Math.Round((log.LineCount - log.VisibleLines) * (double)position / travel));
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) log.ScrollChanged -= LogChanged;
        base.Dispose(disposing);
    }
}
