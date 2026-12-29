using System.ComponentModel;

namespace XivBackup.App;

internal sealed class ThemeButton : Button
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Color DisabledBack { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Color DisabledText { get; set; }
    public ThemeButton() { FlatStyle = FlatStyle.Flat; Cursor = Cursors.Hand; }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Enabled) { base.OnPaint(e); return; }
        using var fill = new SolidBrush(DisabledBack);
        using var border = new Pen(FlatAppearance.BorderColor);
        e.Graphics.FillRectangle(fill, ClientRectangle);
        if (Width > 1 && Height > 1) e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, DisabledText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }
}
