using System.Drawing.Drawing2D;
using System.ComponentModel;

namespace XivBackup.App;

internal sealed class ThemeButton : Button
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] internal ButtonIcon Icon { get; set; }
    ThemePalette? palette;
    bool hovered, pressed;

    public ThemeButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        FlatStyle = FlatStyle.Flat; Cursor = Cursors.Hand;
    }

    public void ApplyPalette(ThemePalette p) { palette = p; Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = pressed = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) pressed = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); pressed = false; Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); }

    protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(Parent?.BackColor ?? BackColor);

    protected override void OnPaint(PaintEventArgs e)
    {
        if (palette is not { } p || Width < 4 || Height < 4) return;
        bool primary = Tag as string == "primary";
        Color back = !Enabled ? p["DisabledBack"] : primary
            ? (hovered || pressed ? p["PrimaryHover"] : p["Accent"])
            : (hovered || pressed ? p["Hover"] : p["Surface"]);
        Color text = !Enabled ? p["DisabledText"] : primary ? p["PrimaryText"] : p["Ink"];
        Color edge = primary && Enabled ? back : p["BorderStrong"];
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = UiDrawing.Rounded(new(0, 0, Width - 1, Height - 1), UiDrawing.Scale(this, 8));
        using var fill = new SolidBrush(back);
        using var border = new Pen(edge, UiDrawing.Scale(this, 1));
        g.FillPath(fill, shape); g.DrawPath(border, shape);
        int iconSize = UiDrawing.Scale(this, 16), gap = UiDrawing.Scale(this, 7);
        var flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
        int textWidth = TextRenderer.MeasureText(g, Text, Font, Size.Empty, flags | TextFormatFlags.NoPadding).Width;
        int total = textWidth + (Icon == ButtonIcon.None ? 0 : iconSize + gap);
        int left = Math.Max(UiDrawing.Scale(this, 4), (Width - total) / 2);
        if (Icon != ButtonIcon.None)
        {
            UiDrawing.Icon(g, new(left, (Height - iconSize) / 2, iconSize, iconSize), Icon, text);
            left += iconSize + gap;
        }
        TextRenderer.DrawText(g, Text, Font, new Rectangle(left, 0, Math.Max(0, Width - left - UiDrawing.Scale(this, 3)), Height), text, flags | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        if (Focused && ShowFocusCues)
        {
            int inset = UiDrawing.Scale(this, 2);
            using var focus = UiDrawing.Rounded(new(inset, inset, Width - inset * 2 - 1, Height - inset * 2 - 1), UiDrawing.Scale(this, 6));
            using var pen = new Pen(primary ? text : p["Accent"], UiDrawing.Scale(this, 2));
            g.DrawPath(pen, focus);
        }
    }
}
