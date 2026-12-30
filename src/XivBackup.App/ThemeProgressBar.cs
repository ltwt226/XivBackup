using System.Globalization;

namespace XivBackup.App;

internal sealed class ThemeProgressBar : Control
{
    readonly System.Windows.Forms.Timer timer = new() { Interval = 30 };
    Color track = SystemColors.Control, border = SystemColors.ControlDark, fill = SystemColors.Highlight;
    bool running, complete;
    double? fraction;
    int step;
    public bool Running => running;
    internal string AccessibleValue => complete ? "100%" : fraction is double value
        ? ((int)Math.Round(value * 100, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture) + "%"
        : running ? "In progress" : "0%";

    public ThemeProgressBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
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
        track = palette["Input"]; border = palette["Border"]; fill = palette["Accent"]; Invalidate();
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
        using var background = new SolidBrush(track);
        using var edge = new Pen(border, UiDrawing.Scale(this, 1));
        using var accent = new SolidBrush(fill);
        e.Graphics.FillRectangle(background, ClientRectangle);
        int inset = UiDrawing.Scale(this, 1);
        var inner = new Rectangle(inset, inset, Math.Max(0, ClientSize.Width - inset * 2), Math.Max(0, ClientSize.Height - inset * 2));
        if (complete) e.Graphics.FillRectangle(accent, inner);
        else if (fraction is double value)
        {
            var filled = inner; filled.Width = (int)(inner.Width * value);
            if (filled.Width > 0) e.Graphics.FillRectangle(accent, filled);
        }
        else if (running)
        {
            int width = Math.Max(UiDrawing.Scale(this, 12), inner.Width / 4);
            int x = inner.Left + (inner.Width + width) * step / 100 - width;
            var segment = Rectangle.Intersect(inner, new Rectangle(x, inner.Top, width, inner.Height));
            if (segment.Width > 0) e.Graphics.FillRectangle(accent, segment);
        }
        e.Graphics.DrawRectangle(edge, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }
}
