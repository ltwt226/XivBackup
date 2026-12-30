using System.Drawing.Drawing2D;
using System.Globalization;

namespace XivBackup.App;

internal sealed class ThemeProgressBar : Control
{
    readonly System.Windows.Forms.Timer timer = new() { Interval = 30 };
    Color track = SystemColors.Control, fill = SystemColors.Highlight;
    bool running, complete;
    double? fraction;
    int step;
    public bool Running => running;
    internal string AccessibleValue => complete ? "100%" : fraction is double value
        ? ((int)Math.Round(value * 100, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture) + "%"
        : running ? "In progress" : "0%";

    public ThemeProgressBar()
    {
        TabStop = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AccessibleRole = AccessibleRole.ProgressBar;
        timer.Tick += (_, _) => { step = (step + 1) % 100; Invalidate(); };
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ProgressAccessibleObject(this);

    sealed class ProgressAccessibleObject(ThemeProgressBar owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleRole Role => AccessibleRole.ProgressBar;
        public override string? Value { get => owner.AccessibleValue; set { } }
    }

    public void ApplyPalette(ThemePalette palette)
    {
        track = palette["Border"]; fill = palette["Accent"]; Invalidate();
    }

    public void SetState(bool isRunning, bool isComplete = false)
    {
        running = isRunning; complete = isComplete; fraction = null; step = 0;
        if (running) timer.Start(); else timer.Stop();
        Invalidate();
    }

    public void SetFraction(double? value)
    {
        if (value is null)
        {
            if (!running) SetState(true);
            return;
        }
        timer.Stop(); running = complete = false;
        fraction = Math.Clamp(value.Value, 0, 1);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int radius = Math.Max(1, Height / 2);
        using var trackPath = UiDrawing.Rounded(new(0, 0, Width, Height), radius);
        using var trackBrush = new SolidBrush(track);
        using var accent = new SolidBrush(fill);
        g.FillPath(trackBrush, trackPath);
        var state = g.Save();
        g.SetClip(trackPath);
        if (complete) g.FillRectangle(accent, ClientRectangle);
        else if (fraction is double value)
        {
            int width = (int)(Width * value);
            if (width > 0) g.FillRectangle(accent, 0, 0, width, Height);
        }
        else if (running)
        {
            int width = Math.Max(UiDrawing.Scale(this, 12), Width / 4);
            int x = (Width + width) * step / 100 - width;
            var segment = Rectangle.Intersect(ClientRectangle, new Rectangle(x, 0, width, Height));
            if (segment.Width > 0) g.FillRectangle(accent, segment);
        }
        g.Restore(state);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }
}
