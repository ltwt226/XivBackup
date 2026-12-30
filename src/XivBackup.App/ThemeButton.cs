using System.Drawing.Drawing2D;
using System.ComponentModel;

namespace XivBackup.App;

internal sealed class ThemeButton : Button
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] internal ButtonIcon Icon { get; set; }
    ThemePalette? palette;
    double hoverAmount, pressAmount, focusAmount, emphasisAmount;
    UiMotionHandle? hoverMotion, pressMotion, focusMotion, emphasisMotion;

    internal double HoverAmount => hoverAmount;
    internal double PressAmount => pressAmount;
    internal double FocusAmount => focusAmount;
    internal double EmphasisAmount => emphasisAmount;

    public ThemeButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        FlatStyle = FlatStyle.Flat; Cursor = Cursors.Hand;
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
        Animate(ref pressMotion, pressAmount, 0, UiMotion.PressMs, UiMotion.Standard,
            value => { pressAmount = value; Invalidate(); });
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Animate(ref pressMotion, pressAmount, 1, UiMotion.PressMs, UiMotion.Standard,
            value => { pressAmount = value; Invalidate(); });
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        Animate(ref pressMotion, pressAmount, 0, UiMotion.PressMs, UiMotion.Standard,
            value => { pressAmount = value; Invalidate(); });
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Animate(ref focusMotion, focusAmount, 1, UiMotion.FocusMs, UiMotion.Standard,
            value => { focusAmount = value; Invalidate(); });
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Animate(ref pressMotion, pressAmount, 0, UiMotion.PressMs, UiMotion.Standard,
            value => { pressAmount = value; Invalidate(); });
        Animate(ref focusMotion, focusAmount, 0, UiMotion.FocusMs, UiMotion.Standard,
            value => { focusAmount = value; Invalidate(); });
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        if (!Enabled)
        {
            hoverMotion?.Cancel(); hoverMotion = null;
            pressMotion?.Cancel(); pressMotion = null;
            focusMotion?.Cancel(); focusMotion = null;
            emphasisMotion?.Cancel(); emphasisMotion = null;
            hoverAmount = pressAmount = focusAmount = emphasisAmount = 0;
        }
        Invalidate();
    }

    internal void Flash()
    {
        emphasisMotion?.Cancel();
        emphasisMotion = null;
        if (!Enabled || !UiMotion.ShouldAnimate(this))
        {
            emphasisAmount = 0;
            Invalidate();
            return;
        }
        emphasisAmount = 1;
        emphasisMotion = UiMotion.Animate(this, 1, 0, UiMotion.ZoomPulseMs, UiMotion.Standard,
            value => { emphasisAmount = value; Invalidate(); },
            () => { emphasisAmount = 0; emphasisMotion = null; Invalidate(); });
    }

    protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(Parent?.BackColor ?? BackColor);

    protected override void OnPaint(PaintEventArgs e)
    {
        if (palette is not { } p || Width < 4 || Height < 4) return;
        string tag = Tag as string ?? "";
        bool primary = tag == "primary";
        bool enabled = Enabled;
        Color restFill = !enabled ? p["DisabledBack"] : primary ? p["Accent"] : p["Surface"];
        Color activeFill = !enabled ? p["DisabledBack"] : primary ? p["PrimaryHover"] : p["Hover"];
        Color fill = UiMotion.Lerp(restFill, activeFill, enabled ? hoverAmount : 0);
        Color text = !enabled ? p["DisabledText"] : primary ? p["PrimaryText"] : p["Ink"];
        Color? edge = primary ? null : (enabled ? p["BorderStrong"] : p["Border"]);

        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = UiDrawing.Rounded(new(0, 0, Width - 1, Height - 1), UiDrawing.Scale(this, 4));
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, shape);
        if (edge is { } edgeColor)
        {
            using var border = new Pen(edgeColor, UiDrawing.Scale(this, 1));
            g.DrawPath(border, shape);
        }
        if (enabled && emphasisAmount > 0.001)
        {
            int alpha = (int)Math.Round(255 * Math.Clamp(emphasisAmount, 0, 1));
            using var flash = new Pen(Color.FromArgb(alpha, p["Accent"]), UiDrawing.Scale(this, 1));
            g.DrawPath(flash, shape);
        }

        int pressOffset = enabled ? (int)Math.Round(pressAmount * UiDrawing.Scale(this, 1)) : 0;
        int iconSize = UiDrawing.Scale(this, 16), gap = UiDrawing.Scale(this, 6);
        var flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
        int textWidth = string.IsNullOrEmpty(Text) ? 0 : TextRenderer.MeasureText(g, Text, Font, Size.Empty, flags).Width;
        int iconBlock = Icon == ButtonIcon.None ? 0 : iconSize + (textWidth > 0 ? gap : 0);
        int total = textWidth + iconBlock;
        int left = Math.Max(UiDrawing.Scale(this, 4), (Width - total) / 2);
        if (Icon != ButtonIcon.None)
        {
            UiDrawing.Icon(g, new(left, (Height - iconSize) / 2 + pressOffset, iconSize, iconSize), Icon, text);
            left += iconBlock;
        }
        if (textWidth > 0)
            TextRenderer.DrawText(g, Text, Font, new Rectangle(left, pressOffset, Math.Max(0, Width - left - UiDrawing.Scale(this, 4)), Height), text, flags | TextFormatFlags.EndEllipsis);
        if (enabled && focusAmount > 0.001 && ShowFocusCues)
        {
            int inset = UiDrawing.Scale(this, 2);
            using var focus = UiDrawing.Rounded(new(inset, inset, Width - inset * 2 - 1, Height - inset * 2 - 1), UiDrawing.Scale(this, 3));
            Color ring = primary ? text : p["Accent"];
            int alpha = (int)Math.Round(255 * Math.Clamp(focusAmount, 0, 1));
            using var pen = new Pen(Color.FromArgb(alpha, ring.R, ring.G, ring.B), UiDrawing.Scale(this, 2));
            g.DrawPath(pen, focus);
        }
    }
}
