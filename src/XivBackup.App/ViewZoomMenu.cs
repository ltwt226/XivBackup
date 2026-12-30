using System.Drawing.Drawing2D;
using XivBackup.Core;

namespace XivBackup.App;

internal sealed class ViewZoomMenu : ContextMenuStrip
{
    ThemePalette palette;
    double zoomFactor = 1.0;
    readonly Dictionary<ToolStripItem, double> itemHover = new();
    readonly Dictionary<ToolStripItem, UiMotionHandle> itemHoverMotion = new();

    public event Action<int>? ZoomSelected;

    public ViewZoomMenu(ThemePalette palette, int zoomPercent)
    {
        this.palette = palette;
        AutoSize = true;
        ShowCheckMargin = true;
        ShowImageMargin = false;
        foreach (int percent in BackupConfig.ZoomPresets)
        {
            var item = new ToolStripMenuItem($"{percent}%")
            {
                CheckOnClick = false,
                Checked = percent == zoomPercent,
                AccessibleName = $"Zoom {percent}%",
                Tag = percent
            };
            item.Click += (_, _) => ZoomSelected?.Invoke((int)item.Tag!);
            item.MouseEnter += (_, _) => AnimateHover(item, 1);
            item.MouseLeave += (_, _) => AnimateHover(item, 0);
            Items.Add(item);
        }
        Closed += (_, _) => ResetHover();
        ApplyPalette(palette);
        ApplyScale(1.0);
    }

    public void SetZoom(int zoomPercent)
    {
        foreach (ToolStripItem entry in Items)
            if (entry is ToolStripMenuItem item) item.Checked = (int)item.Tag! == zoomPercent;
    }

    public void ApplyPalette(ThemePalette palette)
    {
        this.palette = palette;
        BackColor = palette["Surface"];
        ForeColor = palette["Ink"];
        Renderer = new ThemeMenuRenderer(palette, this);
    }

    public void ApplyScale(double zoomFactor)
    {
        this.zoomFactor = zoomFactor;
        foreach (ToolStripItem entry in Items)
        {
            if (entry is not ToolStripMenuItem item) continue;
            int horizontal = ScaleValue(10), vertical = ScaleValue(4);
            item.Padding = new Padding(horizontal, vertical, horizontal, vertical);
        }
    }

    internal int ScaleValue(int value) => UiDrawing.Scale(DeviceDpi, value, zoomFactor);

    internal double HoverAmount(ToolStripItem item) =>
        itemHover.TryGetValue(item, out double value) ? value : (item.Selected || item.Pressed ? 1 : 0);

    internal void AnimateHover(ToolStripItem item, double target)
    {
        if (itemHoverMotion.TryGetValue(item, out var existing))
        {
            existing.Cancel();
            itemHoverMotion.Remove(item);
        }
        double from = itemHover.TryGetValue(item, out double current)
            ? current
            : target > 0 ? 0 : (item.Selected || item.Pressed ? 1 : 0);
        var handle = UiMotion.Animate(this, from, target, UiMotion.FastMs, UiMotion.Standard,
            value => { itemHover[item] = value; Invalidate(); },
            () =>
            {
                if (target <= 0 && !item.Selected && !item.Pressed) itemHover.Remove(item);
                itemHoverMotion.Remove(item);
                Invalidate();
            });
        if (!handle.Done) itemHoverMotion[item] = handle;
    }

    void ResetHover()
    {
        foreach (var handle in itemHoverMotion.Values) handle.Cancel();
        itemHoverMotion.Clear();
        itemHover.Clear();
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ResetHover();
        base.Dispose(disposing);
    }
}

internal sealed class ThemeMenuRenderer(ThemePalette palette, ViewZoomMenu menu) : ToolStripRenderer
{
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) =>
        e.Graphics.Clear(palette["Surface"]);

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(palette["Border"], Math.Max(1, menu.ScaleValue(1)));
        e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(palette["Surface"]);
        double amount = menu.HoverAmount(e.Item);
        if (amount <= 0.001) return;
        int inset = menu.ScaleValue(2);
        using var hover = new SolidBrush(UiMotion.Lerp(palette["Surface"], palette["Hover"], amount));
        using var shape = UiDrawing.Rounded(
            new Rectangle(inset, inset, Math.Max(0, e.Item.Width - inset * 2), Math.Max(0, e.Item.Height - inset * 2)),
            menu.ScaleValue(4));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillPath(hover, shape);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? palette["Ink"] : palette["DisabledText"];
        base.OnRenderItemText(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        int size = menu.ScaleValue(12);
        int left = menu.ScaleValue(7);
        int top = Math.Max(menu.ScaleValue(2), (e.Item.Height - size) / 2);
        using var pen = new Pen(palette["Accent"], Math.Max(1, menu.ScaleValue(2)))
        {
            StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round
        };
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawLines(pen,
        [
            new PointF(left, top + size * 0.55f),
            new PointF(left + size * 0.35f, top + size * 0.85f),
            new PointF(left + size, top + size * 0.1f)
        ]);
    }
}
