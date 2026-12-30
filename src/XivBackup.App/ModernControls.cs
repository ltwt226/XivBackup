using System.Drawing.Drawing2D;
using System.ComponentModel;

namespace XivBackup.App;

internal interface IZoomFactorProvider
{
    double ZoomFactor { get; }
}

internal static class UiDrawing
{
    public static int Scale(Control control, int value) =>
        Scale(control.DeviceDpi, value, control.FindForm() switch
        {
            MainForm form => form.ZoomFactor,
            IZoomFactorProvider provider => provider.ZoomFactor,
            _ => 1.0
        });

    public static int Scale(int deviceDpi, int value, double zoom = 1.0) =>
        (int)Math.Round(value * deviceDpi / 96.0 * zoom);

    public static GraphicsPath Rounded(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        if (diameter <= 1) { path.AddRectangle(bounds); return path; }
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void Icon(Graphics graphics, Rectangle bounds, ButtonIcon icon, Color color)
    {
        if (icon == ButtonIcon.None) return;
        var state = graphics.Save();
        graphics.TranslateTransform(bounds.Left, bounds.Top);
        graphics.ScaleTransform(bounds.Width / 20f, bounds.Height / 20f);
        using var pen = new Pen(color, 1.65f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        switch (icon)
        {
            case ButtonIcon.Folder:
                graphics.DrawLines(pen, [new PointF(2, 6), new(8, 6), new(10, 8), new(18, 8), new(17, 16), new(2, 16), new(2, 6)]);
                break;
            case ButtonIcon.Moon:
                // Both arcs share the same tips so the crescent outline closes cleanly.
                graphics.DrawArc(pen, 3, 3, 14, 14, 50, 260);
                graphics.DrawArc(pen, 7, 4.3333f, 11.3334f, 11.3334f, 71.13f, 217.74f);
                break;
            case ButtonIcon.Sun:
                graphics.DrawEllipse(pen, 6, 6, 8, 8);
                for (int i = 0; i < 8; i++)
                {
                    double angle = i * Math.PI / 4;
                    graphics.DrawLine(pen, 10 + 7 * (float)Math.Cos(angle), 10 + 7 * (float)Math.Sin(angle),
                        10 + 9 * (float)Math.Cos(angle), 10 + 9 * (float)Math.Sin(angle));
                }
                break;
            case ButtonIcon.Backup:
                graphics.DrawLines(pen, [new PointF(3, 10), new(3, 17), new(17, 17), new(17, 10)]);
                graphics.DrawLine(pen, 10, 3, 10, 13);
                graphics.DrawLines(pen, [new PointF(6, 9), new(10, 13), new(14, 9)]);
                break;
        }
        graphics.Restore(state);
    }
}

internal enum ButtonIcon { None, Folder, Moon, Sun, Backup }

internal sealed class RoundedSurface : Panel
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] internal Color FillColor { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] internal Color EdgeColor { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] internal bool Highlighted { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] internal int CornerRadius { get; set; } = 14;

    public RoundedSurface() => SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? BackColor);
        if (ClientSize.Width < 3 || ClientSize.Height < 3) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        using var shape = UiDrawing.Rounded(rect, UiDrawing.Scale(this, CornerRadius));
        using var fill = new SolidBrush(FillColor);
        using var edge = new Pen(Highlighted ? ForeColor : EdgeColor, UiDrawing.Scale(this, Highlighted ? 2 : 1));
        e.Graphics.FillPath(fill, shape);
        e.Graphics.DrawPath(edge, shape);
    }
}

internal sealed class BrandMark : Control
{
    Color accent, ink;
    public BrandMark() { TabStop = false; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
    public void ApplyPalette(ThemePalette p) { accent = p["Accent"]; ink = p["PrimaryText"]; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 3 || Height < 3) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = UiDrawing.Rounded(new(0, 0, Width - 1, Height - 1), UiDrawing.Scale(this, 8));
        using var fill = new SolidBrush(accent);
        g.FillPath(fill, shape);
        var state = g.Save();
        g.ScaleTransform(Width / 48f, Height / 48f);
        using var pen = new Pen(ink, 2.1f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawPolygon(pen, [new PointF(11, 19), new(24, 12), new(37, 19), new(24, 26)]);
        g.DrawLines(pen, [new PointF(11, 25), new(24, 32), new(37, 25)]);
        g.DrawLines(pen, [new PointF(11, 31), new(24, 38), new(37, 31)]);
        g.Restore(state);
    }
}

internal sealed class OptionCheckBox : CheckBox
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] internal string Detail { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] internal bool Indented { get; init; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] internal bool ConnectorBelow { get; init; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] internal bool ConnectorFromAbove { get; init; }
    ThemePalette? palette;
    double hoverAmount, focusAmount;
    UiMotionHandle? hoverMotion, focusMotion;
    internal double HoverAmount => hoverAmount;
    internal double FocusAmount => focusAmount;
    public OptionCheckBox()
    {
        AutoSize = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    public void ApplyPalette(ThemePalette p) { palette = p; Invalidate(); }
    void Animate(ref UiMotionHandle? handle, double from, double to, int durationMs,
        Func<double, double> easing, Action<double> apply)
    {
        handle?.Cancel();
        handle = UiMotion.Animate(this, from, to, durationMs, easing, apply);
    }
    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (!Enabled) return;
        Animate(ref hoverMotion, hoverAmount, 1, UiMotion.FastMs, UiMotion.Standard,
            value => { hoverAmount = value; Invalidate(); });
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        Animate(ref hoverMotion, hoverAmount, 0, UiMotion.FastMs, UiMotion.Standard,
            value => { hoverAmount = value; Invalidate(); });
    }
    protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Animate(ref focusMotion, focusAmount, 1, UiMotion.FocusMs, UiMotion.Standard,
            value => { focusAmount = value; Invalidate(); });
    }
    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Animate(ref focusMotion, focusAmount, 0, UiMotion.FocusMs, UiMotion.Standard,
            value => { focusAmount = value; Invalidate(); });
    }
    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled)
        {
            hoverMotion?.Cancel(); hoverMotion = null;
            focusMotion?.Cancel(); focusMotion = null;
            hoverAmount = focusAmount = 0;
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (palette is not { } p) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(p["Surface"]);
        int s(int n) => UiDrawing.Scale(this, n);
        int size = s(18), gap = s(10), baseLeft = s(8);
        int left = baseLeft + (Indented ? size + gap : 0), top = (Height - size) / 2;
        if (hoverAmount > 0.001 && Enabled)
        {
            using var hover = new SolidBrush(UiMotion.Lerp(p["Surface"], p["Hover"], hoverAmount));
            using var shape = UiDrawing.Rounded(new(0, 0, Width - 1, Height - 1), s(4));
            g.FillPath(hover, shape);
        }
        if (ConnectorBelow || ConnectorFromAbove)
        {
            int centerX = baseLeft + size / 2, centerY = top + size / 2, radius = s(6);
            using var pen = new Pen(p["BorderStrong"], s(1)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            if (ConnectorBelow) g.DrawLine(pen, centerX, top + size, centerX, Height);
            if (ConnectorFromAbove)
            {
                using var path = new GraphicsPath();
                path.AddLine(centerX, 0, centerX, centerY - radius);
                path.AddArc(centerX, centerY - radius * 2, radius * 2, radius * 2, 180, -90);
                path.AddLine(centerX + radius, centerY, left, centerY);
                g.DrawPath(pen, path);
            }
        }
        Color boxFill, boxEdge, checkColor;
        if (!Enabled) { boxFill = p["DisabledBack"]; boxEdge = p["DisabledText"]; checkColor = p["DisabledText"]; }
        else if (Checked) { boxFill = p["Accent"]; boxEdge = p["Accent"]; checkColor = p["PrimaryText"]; }
        else { boxFill = p["Input"]; boxEdge = p["BorderStrong"]; checkColor = p["PrimaryText"]; }
        using var box = UiDrawing.Rounded(new(left, top, size, size), s(4));
        using var fill = new SolidBrush(boxFill);
        using var edge = new Pen(boxEdge, s(1));
        g.FillPath(fill, box); g.DrawPath(edge, box);
        if (Checked)
        {
            using var check = new Pen(checkColor, s(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(check, [new PointF(left + s(4), top + s(9)), new(left + s(7), top + s(13)), new(left + s(14), top + s(6))]);
        }
        int textLeft = left + size + gap;
        var title = new Rectangle(textLeft, 0, Math.Max(0, Width - textLeft - s(4)), Height / 2 + s(3));
        var detail = new Rectangle(textLeft, title.Bottom - s(2), title.Width, Height - title.Bottom + s(2));
        TextRenderer.DrawText(g, Text, Font, title, Enabled ? p["Ink"] : p["DisabledText"], TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        using var detailFont = new Font(Font.FontFamily, Math.Max(8f, Font.Size - 1.5f), FontStyle.Regular);
        TextRenderer.DrawText(g, Detail, detailFont, detail, Enabled ? p["Muted"] : p["DisabledText"], TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (Enabled && focusAmount > 0.001 && ShowFocusCues)
        {
            int margin = s(1);
            using var focus = UiDrawing.Rounded(new(margin, margin, Width - margin * 2 - 1, Height - margin * 2 - 1), s(4));
            int alpha = (int)Math.Round(255 * Math.Clamp(focusAmount, 0, 1));
            using var pen = new Pen(Color.FromArgb(alpha, p["Accent"].R, p["Accent"].G, p["Accent"].B), s(2));
            g.DrawPath(pen, focus);
        }
    }
}

internal sealed class StatusMark : Control
{
    Color color;
    double pulseProgress;
    UiMotionHandle? pulseMotion;
    internal bool IsPulsing => pulseMotion is { Done: false };
    public StatusMark() { TabStop = false; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
    public void SetColor(Color value) { color = value; Invalidate(); }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled)
        {
            pulseMotion?.Cancel();
            pulseMotion = null;
            pulseProgress = 0;
        }
        Invalidate();
    }

    internal void Pulse()
    {
        pulseMotion?.Cancel();
        pulseMotion = null;
        pulseProgress = 0;
        if (!Enabled || !UiMotion.ShouldAnimate(this)) { Invalidate(); return; }
        var handle = UiMotion.Animate(this, 0, 1, UiMotion.PulseMs, UiMotion.Standard,
            value => { pulseProgress = value; Invalidate(); },
            () => { pulseProgress = 0; pulseMotion = null; Invalidate(); });
        pulseMotion = handle.Done ? null : handle;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int controlSize = Math.Max(1, Math.Min(Width, Height));
        float size = Math.Min(UiDrawing.Scale(this, 8), controlSize);
        float centerX = Width / 2f, centerY = Height / 2f;
        float stroke = Math.Max(1, UiDrawing.Scale(this, 1));
        if (Enabled && pulseProgress > 0.001)
        {
            float p = (float)Math.Clamp(pulseProgress, 0, 1);
            float maxDiameter = Math.Max(size, controlSize - stroke - 2);
            float diameter = size + Math.Max(0, maxDiameter - size) * p;
            if (diameter > size)
            {
                int alpha = (int)Math.Round(255 * (1 - p));
                using var ring = new Pen(Color.FromArgb(Math.Clamp(alpha, 0, 255), color.R, color.G, color.B), stroke);
                e.Graphics.DrawEllipse(ring, centerX - diameter / 2f, centerY - diameter / 2f, diameter, diameter);
            }
        }
        using var fill = new SolidBrush(color);
        e.Graphics.FillEllipse(fill, centerX - size / 2f, centerY - size / 2f, size, size);
    }
}
