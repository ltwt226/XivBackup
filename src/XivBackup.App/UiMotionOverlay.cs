using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace XivBackup.App;

internal sealed class UiMotionOverlay : Control
{
    readonly Bitmap oldFrame, newFrame;
    readonly Color background;
    readonly int direction, slidePixels;
    double progress;

    public UiMotionOverlay(Bitmap oldFrame, Bitmap newFrame, Color background, int direction, int slidePixels)
    {
        this.oldFrame = oldFrame;
        this.newFrame = newFrame;
        this.background = background;
        this.direction = direction;
        this.slidePixels = slidePixels;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, false);
        TabStop = false;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal double Progress
    {
        get => progress;
        set
        {
            progress = Math.Clamp(value, 0, 1);
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(background);
        if (newFrame is not null) g.DrawImageUnscaled(newFrame, 0, 0);
        double alpha = 1 - Math.Clamp(progress, 0, 1);
        if (alpha <= 0.001) return;
        int offset = (int)Math.Round(alpha * slidePixels * direction);
        using var attributes = new ImageAttributes();
        var matrix = new ColorMatrix(
        [
            [1, 0, 0, 0, 0],
            [0, 1, 0, 0, 0],
            [0, 0, 1, 0, 0],
            [0, 0, 0, (float)alpha, 0],
            [0, 0, 0, 0, 1]
        ]);
        attributes.SetColorMatrix(matrix);
        var dest = new Rectangle(offset, 0, oldFrame.Width, oldFrame.Height);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(oldFrame, dest, 0, 0, oldFrame.Width, oldFrame.Height, GraphicsUnit.Pixel, attributes);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0084)
        {
            m.Result = (IntPtr)(-1);
            return;
        }
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            oldFrame.Dispose();
            newFrame.Dispose();
        }
        base.Dispose(disposing);
    }
}
