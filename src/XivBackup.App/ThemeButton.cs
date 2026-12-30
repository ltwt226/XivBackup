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
        string tag = Tag as string ?? "";
        string variant = tag == "primary" ? "primary" : tag == "secondary" ? "secondary" : "ghost";
        bool primary = variant == "primary";
        bool secondary = variant == "secondary";
        bool active = hovered || pressed;
        Color text = !Enabled ? p["DisabledText"] : primary ? p["PrimaryText"] : p["Ink"];
        Color? fill = primary
            ? (!Enabled ? p["DisabledBack"] : active ? p["PrimaryHover"] : p["Accent"])
            : secondary
                ? (!Enabled ? p["DisabledBack"] : active ? p["Hover"] : p["Surface"])
                : (Enabled && active ? p["Hover"] : null);
        Color? edge = secondary ? (Enabled ? p["BorderStrong"] : p["DisabledText"]) : null;

        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = UiDrawing.Rounded(new(0, 0, Width - 1, Height - 1), UiDrawing.Scale(this, 4));
        if (fill is { } fillColor)
        {
            using var brush = new SolidBrush(fillColor);
            g.FillPath(brush, shape);
        }
        if (edge is { } edgeColor)
        {
            using var border = new Pen(edgeColor, UiDrawing.Scale(this, 1));
            g.DrawPath(border, shape);
        }

        int iconSize = UiDrawing.Scale(this, 16), gap = UiDrawing.Scale(this, 6);
        var flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
        int textWidth = string.IsNullOrEmpty(Text) ? 0 : TextRenderer.MeasureText(g, Text, Font, Size.Empty, flags).Width;
        int iconBlock = Icon == ButtonIcon.None ? 0 : iconSize + (textWidth > 0 ? gap : 0);
        int total = textWidth + iconBlock;
        int left = Math.Max(UiDrawing.Scale(this, 4), (Width - total) / 2);
        if (Icon != ButtonIcon.None)
        {
            UiDrawing.Icon(g, new(left, (Height - iconSize) / 2, iconSize, iconSize), Icon, text);
            left += iconBlock;
        }
        if (textWidth > 0)
            TextRenderer.DrawText(g, Text, Font, new Rectangle(left, 0, Math.Max(0, Width - left - UiDrawing.Scale(this, 4)), Height), text, flags | TextFormatFlags.EndEllipsis);
        if (Focused && ShowFocusCues)
        {
            int inset = UiDrawing.Scale(this, 2);
            using var focus = UiDrawing.Rounded(new(inset, inset, Width - inset * 2 - 1, Height - inset * 2 - 1), UiDrawing.Scale(this, 3));
            using var pen = new Pen(primary ? p["PrimaryText"] : p["Accent"], UiDrawing.Scale(this, 2));
            g.DrawPath(pen, focus);
        }
    }
}
