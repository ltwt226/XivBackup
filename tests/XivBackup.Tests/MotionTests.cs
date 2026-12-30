using System.ComponentModel;
using System.Drawing;
using System.Net;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using XivBackup.App;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class MotionTests
{
    static bool Near(double a, double b, double epsilon = 0.0001) => Math.Abs(a - b) <= epsilon;

    public static Task TokensAndEasingCurves()
    {
        Assert.Equal(120, UiMotion.FastMs);
        Assert.Equal(90, UiMotion.PressMs);
        Assert.Equal(100, UiMotion.FocusMs);
        Assert.Equal(200, UiMotion.BaseMs);
        Assert.Equal(170, UiMotion.DialogMs);
        Assert.Equal(150, UiMotion.ExitMs);
        Assert.Equal(300, UiMotion.PulseMs);
        Assert.Equal(140, UiMotion.ZoomPulseMs);
        Assert.Equal(8, UiMotion.SlideDistance);

        foreach (var ease in new Func<double, double>[] { UiMotion.Standard, UiMotion.Emphasized, UiMotion.Exit })
        {
            Assert.True(Near(ease(0), 0));
            Assert.True(Near(ease(1), 1));
            Assert.True(Near(ease(-1), 0));
            Assert.True(Near(ease(2), 1));
            double previous = 0;
            for (int i = 1; i <= 10; i++)
            {
                double value = ease(i / 10.0);
                Assert.True(value >= previous - 0.000001);
                previous = value;
            }
        }
        Assert.True(UiMotion.Emphasized(0.25) > UiMotion.Standard(0.25));
        Assert.True(UiMotion.Standard(0.5) > 0.5);
        return Task.CompletedTask;
    }

    public static Task ColorLerpInterpolatesAndClamps()
    {
        var from = Color.FromArgb(255, 0, 10, 20);
        var to = Color.FromArgb(255, 100, 110, 120);
        var mid = UiMotion.Lerp(from, to, 0.5);
        Assert.Equal(255, mid.A);
        Assert.True(Math.Abs(mid.R - 50) <= 1);
        Assert.True(Math.Abs(mid.G - 60) <= 1);
        Assert.True(Math.Abs(mid.B - 70) <= 1);
        Assert.Equal(from.ToArgb(), UiMotion.Lerp(from, to, -1).ToArgb());
        Assert.Equal(to.ToArgb(), UiMotion.Lerp(from, to, 2).ToArgb());
        var transparent = UiMotion.Lerp(Color.FromArgb(0, 0, 0, 0), to, 0.5);
        Assert.True(Math.Abs(transparent.A - 128) <= 1);
        return Task.CompletedTask;
    }

    public static Task ReducedMotionSnapsAnimationsSynchronously()
    {
        var previous = UiMotion.AnimationsEnabledOverride;
        try
        {
            UiMotion.AnimationsEnabledOverride = false;
            double applied = -1;
            bool completed = false;
            using var handle = UiMotion.Animate(null, 0, 100, UiMotion.BaseMs, UiMotion.Standard,
                value => applied = value, () => completed = true);
            Assert.True(handle.Done);
            Assert.True(Near(applied, 100));
            Assert.True(completed);
        }
        finally { UiMotion.AnimationsEnabledOverride = previous; }
        return Task.CompletedTask;
    }

    public static Task TimerAnimatesCompletesAndCancelStops()
    {
        var previous = UiMotion.AnimationsEnabledOverride;
        try
        {
            UiMotion.AnimationsEnabledOverride = true;
            double applied = -1;
            bool completed = false;
            using var handle = UiMotion.Animate(null, 0, 100, 60, UiMotion.Standard,
                value => applied = value, () => completed = true);
            Assert.True(!handle.Done);
            Assert.True(PumpUntil(() => handle.Done, 1500));
            Assert.True(Near(applied, 100));
            Assert.True(completed);

            double cancelledValue = 0;
            bool cancelledCompleted = false;
            var cancelHandle = UiMotion.Animate(null, 0, 100, 1000, UiMotion.Standard,
                value => cancelledValue = value, () => cancelledCompleted = true);
            Application.DoEvents();
            cancelHandle.Cancel();
            Assert.True(cancelHandle.Done);
            Assert.True(cancelledValue < 100);
            Thread.Sleep(60);
            Application.DoEvents();
            Assert.True(!cancelledCompleted);
            cancelHandle.Dispose();
        }
        finally { UiMotion.AnimationsEnabledOverride = previous; }
        return Task.CompletedTask;
    }

    static int MotionActiveCount()
    {
        var field = typeof(UiMotion).GetField("Active", BindingFlags.Static | BindingFlags.NonPublic)!;
        return ((System.Collections.ICollection)field.GetValue(null)!).Count;
    }

    static bool MotionTimerRunning()
    {
        var field = typeof(UiMotion).GetField("timer", BindingFlags.Static | BindingFlags.NonPublic)!;
        return field.GetValue(null) is System.Windows.Forms.Timer { Enabled: true };
    }

    static void InvokeMotionTick() =>
        typeof(UiMotion).GetMethod("OnTick", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);

    public static Task ReducedMotionMidAnimationSnapsCompletesAndStops()
    {
        var previous = UiMotion.AnimationsEnabledOverride;
        UiMotionHandle? first = null, second = null;
        try
        {
            UiMotion.AnimationsEnabledOverride = true;
            double firstValue = -1, secondValue = -1;
            int firstCompleted = 0, secondCompleted = 0;
            var sequence = new List<string>();
            first = UiMotion.Animate(null, 0, 100, 10_000, UiMotion.Standard,
                value => { firstValue = value; sequence.Add("apply1"); },
                () => { firstCompleted++; sequence.Add("done1"); });
            second = UiMotion.Animate(null, 50, 25, 10_000, UiMotion.Standard,
                value => { secondValue = value; sequence.Add("apply2"); },
                () => { secondCompleted++; sequence.Add("done2"); });
            Assert.True(!first.Done);
            Assert.True(!second.Done);
            Assert.Equal(2, MotionActiveCount());
            Assert.True(MotionTimerRunning());

            UiMotion.AnimationsEnabledOverride = false;
            InvokeMotionTick();
            Assert.True(Near(firstValue, 100));
            Assert.True(Near(secondValue, 25));
            Assert.Equal(1, firstCompleted);
            Assert.Equal(1, secondCompleted);
            Assert.True(first.Done);
            Assert.True(second.Done);
            Assert.Equal(0, MotionActiveCount());
            Assert.True(!MotionTimerRunning());
            Assert.Equal(4, sequence.Count);

            InvokeMotionTick();
            Assert.Equal(1, firstCompleted);
            Assert.Equal(1, secondCompleted);
            Assert.Equal(4, sequence.Count);
            Assert.True(Near(firstValue, 100));
            Assert.True(Near(secondValue, 25));
        }
        finally
        {
            first?.Cancel();
            second?.Cancel();
            UiMotion.AnimationsEnabledOverride = previous;
        }
        return Task.CompletedTask;
    }

    public static Task ShouldAnimateRequiresVisibleHandledControlAndEnabled()
    {
        var previous = UiMotion.AnimationsEnabledOverride;
        try
        {
            UiMotion.AnimationsEnabledOverride = true;
            using var panel = new Panel();
            Assert.True(!UiMotion.ShouldAnimate(panel));
            using var form = new Form();
            Assert.True(!UiMotion.ShouldAnimate(form));
            UiMotion.AnimationsEnabledOverride = false;
            Assert.True(!UiMotion.ShouldAnimate(null));
            Assert.True(!UiMotion.AnimationsEnabled);
        }
        finally { UiMotion.AnimationsEnabledOverride = previous; }
        return Task.CompletedTask;
    }

    public static Task CaptureReturnsNullForUnavailableControls()
    {
        using var panel = new Panel { Size = new Size(100, 60) };
        Assert.True(UiMotion.Capture(panel) is null);
        return Task.CompletedTask;
    }

    static void Invoke(object target, string method, params object[] args)
    {
        var info = target.GetType().GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?? throw new Exception($"Missing method {method}");
        info.Invoke(target, args);
    }

    static FieldInfo FindField(object target, string name)
    {
        for (var type = target.GetType(); type is not null; type = type.BaseType)
        {
            var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (field is not null) return field;
        }
        throw new Exception($"Missing field {name}");
    }

    static void SetField(object target, string name, object value) => FindField(target, name).SetValue(target, value);

    static T GetField<T>(object target, string name) => (T)FindField(target, name).GetValue(target)!;

    static Bitmap PaintWithMargin(Control control, int margin, Color background)
    {
        var bitmap = new Bitmap(control.Width + margin * 2, control.Height + margin * 2);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(background);
        graphics.TranslateTransform(margin, margin);
        var args = new PaintEventArgs(graphics, new Rectangle(Point.Empty, control.Size));
        control.GetType().GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(control, [args]);
        return bitmap;
    }

    static Bitmap RenderControl(Control control)
    {
        var bitmap = new Bitmap(control.Width, control.Height);
        using var graphics = Graphics.FromImage(bitmap);
        var args = new PaintEventArgs(graphics, new Rectangle(Point.Empty, control.Size));
        control.GetType().GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(control, [args]);
        return bitmap;
    }

    static void AssertBitmapsEqual(Bitmap expected, Bitmap actual)
    {
        if (expected.Size != actual.Size) throw new Exception("Bitmap sizes differ");
        for (int y = 0; y < expected.Height; y++)
            for (int x = 0; x < expected.Width; x++)
                if (expected.GetPixel(x, y).ToArgb() != actual.GetPixel(x, y).ToArgb())
                    throw new Exception($"Paint differs at ({x}, {y})");
    }

    static void ShowControlHost(Form host, params Control[] controls)
    {
        host.ShowInTaskbar = false;
        host.StartPosition = FormStartPosition.Manual;
        host.Location = new Point(-3000, -3000);
        host.Opacity = 0;
        host.ClientSize = new Size(420, 220);
        foreach (var control in controls) host.Controls.Add(control);
        host.Show();
        Application.DoEvents();
    }

    static void ForceShowFocusCues(Control control)
    {
        var field = typeof(Control).GetField("_uiCuesState", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new Exception("Missing _uiCuesState");
        field.SetValue(control, Enum.Parse(field.FieldType, "FocusShow"));
    }

    static void AssertNoPaintOutsideControl(Bitmap bitmap, int margin, Size controlSize, Color background)
    {
        for (int y = 0; y < bitmap.Height; y++)
            for (int x = 0; x < bitmap.Width; x++)
            {
                bool inside = x >= margin && x < margin + controlSize.Width &&
                    y >= margin && y < margin + controlSize.Height;
                if (!inside && bitmap.GetPixel(x, y).ToArgb() != background.ToArgb())
                    throw new Exception($"Paint escaped control bounds at ({x}, {y})");
            }
    }

    static (int Left, int Right, int Top, int Bottom)? PaintBoundsInside(Bitmap bitmap, int margin, Size controlSize, Color background)
    {
        int left = int.MaxValue, right = -1, top = int.MaxValue, bottom = -1;
        for (int y = margin; y < margin + controlSize.Height; y++)
            for (int x = margin; x < margin + controlSize.Width; x++)
            {
                if (bitmap.GetPixel(x, y).ToArgb() == background.ToArgb()) continue;
                left = Math.Min(left, x - margin);
                right = Math.Max(right, x - margin);
                top = Math.Min(top, y - margin);
                bottom = Math.Max(bottom, y - margin);
            }
        return right < 0 ? null : (left, right, top, bottom);
    }

    sealed class ZoomHost : Form, IZoomFactorProvider
    {
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public double ZoomFactor { get; set; } = 1.0;
    }

    sealed class UpdateStubHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"tag_name":"v1.0.0","html_url":"https://github.com/ltwt226/XivBackup/releases/tag/v1.0.0","assets":[]}""",
                    Encoding.UTF8, "application/json")
            });
    }

    public static Task ThemeButtonTransitionsSnapAndFlash()
    {
        var previous = UiMotion.AnimationsEnabledOverride;
        try
        {
            UiMotion.AnimationsEnabledOverride = false;
            var palette = ThemePalette.For("Light");
            using var button = new ThemeButton { Text = "Browse", Size = new Size(120, 36) };
            button.ApplyPalette(palette);
            Assert.True(Near(button.HoverAmount, 0));
            Invoke(button, "OnMouseEnter", EventArgs.Empty);
            Assert.True(Near(button.HoverAmount, 1));
            Invoke(button, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0));
            Assert.True(Near(button.PressAmount, 1));
            Invoke(button, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0));
            Assert.True(Near(button.PressAmount, 0));
            Invoke(button, "OnGotFocus", EventArgs.Empty);
            Assert.True(Near(button.FocusAmount, 1));
            Invoke(button, "OnLostFocus", EventArgs.Empty);
            Assert.True(Near(button.FocusAmount, 0));
            Invoke(button, "OnMouseLeave", EventArgs.Empty);
            Assert.True(Near(button.HoverAmount, 0));
            button.Flash();
            Assert.True(Near(button.EmphasisAmount, 0));
            button.Enabled = false;
            Invoke(button, "OnMouseEnter", EventArgs.Empty);
            Assert.True(Near(button.HoverAmount, 0));
            button.Enabled = true;
        }
        finally { UiMotion.AnimationsEnabledOverride = previous; }
        return Task.CompletedTask;
    }

    public static Task OptionCheckBoxTransitionsSnap()
    {
        var previous = UiMotion.AnimationsEnabledOverride;
        try
        {
            UiMotion.AnimationsEnabledOverride = false;
            using var box = new OptionCheckBox { Text = "Mod manifest", Size = new Size(320, 90) };
            box.ApplyPalette(ThemePalette.For("Light"));
            Invoke(box, "OnMouseEnter", EventArgs.Empty);
            Assert.True(Near(box.HoverAmount, 1));
            Invoke(box, "OnGotFocus", EventArgs.Empty);
            Assert.True(Near(box.FocusAmount, 1));
            Invoke(box, "OnLostFocus", EventArgs.Empty);
            Assert.True(Near(box.FocusAmount, 0));
            Invoke(box, "OnMouseLeave", EventArgs.Empty);
            Assert.True(Near(box.HoverAmount, 0));
            box.Enabled = false;
            Invoke(box, "OnMouseEnter", EventArgs.Empty);
            Assert.True(Near(box.HoverAmount, 0));
        }
        finally { UiMotion.AnimationsEnabledOverride = previous; }
        return Task.CompletedTask;
    }

    public static Task ThemeButtonDisabledClearsFocusAndEmphasis()
    {
        var previous = UiMotion.AnimationsEnabledOverride;
        try
        {
            UiMotion.AnimationsEnabledOverride = true;
            using var host = new Form();
            var button = new ThemeButton { Text = "Browse", Size = new Size(120, 36), Location = new Point(8, 8) };
            ShowControlHost(host, button);
            button.ApplyPalette(ThemePalette.For("Light"));
            ForceShowFocusCues(button);
            Invoke(button, "OnGotFocus", EventArgs.Empty);
            button.Flash();
            SetField(button, "focusAmount", 0.6);
            SetField(button, "emphasisAmount", 0.7);
            Assert.True(GetField<UiMotionHandle?>(button, "focusMotion") is { Done: false });
            Assert.True(GetField<UiMotionHandle?>(button, "emphasisMotion") is { Done: false });

            button.Enabled = false;
            Assert.True(Near(button.FocusAmount, 0));
            Assert.True(Near(button.EmphasisAmount, 0));
            Assert.True(GetField<UiMotionHandle?>(button, "focusMotion") is null);
            Assert.True(GetField<UiMotionHandle?>(button, "emphasisMotion") is null);
            Thread.Sleep(30);
            Application.DoEvents();
            Assert.True(Near(button.FocusAmount, 0));
            Assert.True(Near(button.EmphasisAmount, 0));

            using var baseline = RenderControl(button);
            SetField(button, "focusAmount", 0.85);
            SetField(button, "emphasisAmount", 0.85);
            using var stale = RenderControl(button);
            AssertBitmapsEqual(baseline, stale);
        }
        finally { UiMotion.AnimationsEnabledOverride = previous; }
        return Task.CompletedTask;
    }

    public static Task OptionCheckBoxDisabledClearsFocus()
    {
        var previous = UiMotion.AnimationsEnabledOverride;
        try
        {
            UiMotion.AnimationsEnabledOverride = true;
            using var host = new Form();
            var box = new OptionCheckBox { Text = "Mod manifest", Size = new Size(320, 90), Location = new Point(8, 8) };
            ShowControlHost(host, box);
            box.ApplyPalette(ThemePalette.For("Light"));
            ForceShowFocusCues(box);
            Invoke(box, "OnGotFocus", EventArgs.Empty);
            SetField(box, "focusAmount", 0.6);
            Assert.True(GetField<UiMotionHandle?>(box, "focusMotion") is { Done: false });

            box.Enabled = false;
            Assert.True(Near(box.FocusAmount, 0));
            Assert.True(GetField<UiMotionHandle?>(box, "focusMotion") is null);
            Thread.Sleep(30);
            Application.DoEvents();
            Assert.True(Near(box.FocusAmount, 0));

            using var baseline = RenderControl(box);
            SetField(box, "focusAmount", 0.85);
            using var stale = RenderControl(box);
            AssertBitmapsEqual(baseline, stale);
        }
        finally { UiMotion.AnimationsEnabledOverride = previous; }
        return Task.CompletedTask;
    }

    public static Task ViewZoomMenuHoverSnapsAndClears()
    {
        var previous = UiMotion.AnimationsEnabledOverride;
        try
        {
            UiMotion.AnimationsEnabledOverride = false;
            using var menu = new ViewZoomMenu(ThemePalette.For("Light"), 100);
            var item = menu.Items[0]!;
            Assert.True(Near(menu.HoverAmount(item), 0));
            menu.AnimateHover(item, 1);
            Assert.True(Near(menu.HoverAmount(item), 1));
            menu.AnimateHover(item, 0);
            Assert.True(Near(menu.HoverAmount(item), 0));
        }
        finally { UiMotion.AnimationsEnabledOverride = previous; }
        return Task.CompletedTask;
    }

    static bool OwnVisible(Control control)
    {
        var stateType = typeof(Control).GetNestedType("States", BindingFlags.NonPublic)!;
        var getState = typeof(Control).GetMethod("GetState", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (bool)getState.Invoke(control, [Enum.Parse(stateType, "Visible")])!;
    }

    public static Task UpdateNoticeSnapsWithoutMotion()
    {
        var previous = UiMotion.AnimationsEnabledOverride;
        try
        {
            UiMotion.AnimationsEnabledOverride = false;
            using var temp = new TempDirectory();
            using var form = new MainForm(BackupConfig.Defaults(temp.Path), new BackupService(), temp.Path,
                null, new Version(1, 0, 0, 0), _ => true, () => false);
            form.ClientSize = new Size(1080, 760);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var root = (TableLayoutPanel)typeof(MainForm).GetField("rootLayout", flags)!.GetValue(form)!;
            var surface = (RoundedSurface)typeof(MainForm).GetField("updateSurface", flags)!.GetValue(form)!;
            var scale = UiLayout.ScaleFactor(form.DeviceDpi, form.ZoomPercent);
            int header = (int)Math.Round(UiLayout.ActivityHeaderHeight * scale);
            int notice = (int)Math.Round(UiLayout.NoticeRowHeight * scale);
            var showNotice = typeof(MainForm).GetMethod("ShowUpdateNotice", flags)!;

            typeof(MainForm).GetField("availableUpdate", flags)!
                .SetValue(form, new UpdateRelease(new Version(1, 2, 0), new Uri("https://example.com/releases/1.2.0"), null));
            showNotice.Invoke(form, null);
            Assert.True(OwnVisible(surface));
            Assert.Equal(notice, (int)root.RowStyles[1].Height);
            var shown = UiLayout.CalculateHeights(form.ClientSize.Height, true, false, scale);
            Assert.Equal(shown.WorkspaceRowHeight, (int)root.RowStyles[2].Height);
            Assert.Equal(header, (int)root.RowStyles[4].Height);
            Assert.True(!form.IsAnimatingLayout);

            typeof(MainForm).GetField("availableUpdate", flags)!.SetValue(form, null);
            showNotice.Invoke(form, null);
            Assert.True(!OwnVisible(surface));
            Assert.Equal(0, (int)root.RowStyles[1].Height);
            var hidden = UiLayout.CalculateHeights(form.ClientSize.Height, false, false, scale);
            Assert.Equal(hidden.WorkspaceRowHeight, (int)root.RowStyles[2].Height);
            Assert.Equal(header, (int)root.RowStyles[4].Height);
            Assert.True(!form.IsAnimatingLayout);
        }
        finally { UiMotion.AnimationsEnabledOverride = previous; }
        return Task.CompletedTask;
    }

    public static Task ActivityToggleSnapsWithoutMotion()
    {
        var previous = UiMotion.AnimationsEnabledOverride;
        try
        {
            UiMotion.AnimationsEnabledOverride = false;
            using var temp = new TempDirectory();
            using var form = new MainForm(BackupConfig.Defaults(temp.Path), new BackupService(), temp.Path,
                null, new Version(1, 0, 0, 0), _ => true, () => false);
            form.ClientSize = new Size(1080, 760);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var root = (TableLayoutPanel)typeof(MainForm).GetField("rootLayout", flags)!.GetValue(form)!;
            var activityBody = (TableLayoutPanel)typeof(MainForm).GetField("activityBody", flags)!.GetValue(form)!;
            var toggle = typeof(MainForm).GetMethod("SetActivityExpanded", flags)!;
            var scale = UiLayout.ScaleFactor(form.DeviceDpi, form.ZoomPercent);
            int header = (int)Math.Round(UiLayout.ActivityHeaderHeight * scale);

            toggle.Invoke(form, [true]);
            var expanded = UiLayout.CalculateHeights(form.ClientSize.Height, false, true, scale);
            Assert.True(OwnVisible(activityBody));
            Assert.Equal(expanded.WorkspaceRowHeight, (int)root.RowStyles[2].Height);
            Assert.Equal(header + expanded.LogBodyHeight, (int)root.RowStyles[4].Height);
            Assert.True(!form.IsAnimatingLayout);

            toggle.Invoke(form, [false]);
            var collapsed = UiLayout.CalculateHeights(form.ClientSize.Height, false, false, scale);
            Assert.True(!OwnVisible(activityBody));
            Assert.Equal(collapsed.WorkspaceRowHeight, (int)root.RowStyles[2].Height);
            Assert.Equal(header, (int)root.RowStyles[4].Height);
            Assert.True(!form.IsAnimatingLayout);
        }
        finally { UiMotion.AnimationsEnabledOverride = previous; }
        return Task.CompletedTask;
    }

    static Bitmap RenderOverlay(UiMotionOverlay overlay)
    {
        var bitmap = new Bitmap(overlay.Width, overlay.Height);
        using var graphics = Graphics.FromImage(bitmap);
        var args = new PaintEventArgs(graphics, new Rectangle(Point.Empty, overlay.Size));
        typeof(UiMotionOverlay).GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(overlay, [args]);
        return bitmap;
    }

    static Bitmap SolidBitmap(Color color, int width = 100, int height = 80)
    {
        var bitmap = new Bitmap(width, height);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(color);
        return bitmap;
    }

    public static Task OverlayCrossfadesAndSlides()
    {
        var oldFrame = SolidBitmap(Color.Red);
        var newFrame = SolidBitmap(Color.Blue);
        using var overlay = new UiMotionOverlay(oldFrame, newFrame, Color.White, 0, 0);
        overlay.Size = new Size(100, 80);
        overlay.Progress = 0;
        using (var first = RenderOverlay(overlay))
        {
            var pixel = first.GetPixel(50, 40);
            Assert.True(pixel.R > 200 && pixel.B < 50);
        }
        overlay.Progress = 0.5;
        using (var middle = RenderOverlay(overlay))
        {
            var pixel = middle.GetPixel(50, 40);
            Assert.True(pixel.R > 100 && pixel.R < 160 && pixel.B > 100 && pixel.B < 160);
        }
        overlay.Progress = 1;
        using (var last = RenderOverlay(overlay))
        {
            var pixel = last.GetPixel(50, 40);
            Assert.True(pixel.B > 200 && pixel.R < 50);
        }

        var oldSlide = SolidBitmap(Color.Red);
        var newSlide = SolidBitmap(Color.Blue);
        using var slid = new UiMotionOverlay(oldSlide, newSlide, Color.White, 1, 8);
        slid.Size = new Size(100, 80);
        slid.Progress = 0;
        using (var first = RenderOverlay(slid))
        {
            var leading = first.GetPixel(2, 40);
            var center = first.GetPixel(50, 40);
            Assert.True(leading.B > 200 && leading.R < 50);
            Assert.True(center.R > 200 && center.B < 50);
        }
        slid.Progress = 1;
        using (var last = RenderOverlay(slid))
        {
            var center = last.GetPixel(50, 40);
            Assert.True(center.B > 200 && center.R < 50);
        }

        var args = new object[] { new Message { HWnd = IntPtr.Zero, Msg = 0x0084 } };
        typeof(UiMotionOverlay).GetMethod("WndProc", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(slid, args);
        Assert.Equal((IntPtr)(-1), ((Message)args[0]).Result);
        return Task.CompletedTask;
    }

    public static Task ViewSwitchSnapsWithoutMotionAndCleansOverlay()
    {
        var previous = UiMotion.AnimationsEnabledOverride;
        try
        {
            using var temp = new TempDirectory();
            using var form = new MainForm(BackupConfig.Defaults(temp.Path), new BackupService(), temp.Path,
                null, new Version(1, 0, 0, 0), _ => true, () => false);
            form.ClientSize = new Size(1080, 760);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var root = (TableLayoutPanel)typeof(MainForm).GetField("rootLayout", flags)!.GetValue(form)!;
            var scale = UiLayout.ScaleFactor(form.DeviceDpi, form.ZoomPercent);
            int header = (int)Math.Round(UiLayout.ActivityHeaderHeight * scale);

            UiMotion.AnimationsEnabledOverride = false;
            form.ShowRecentBackups();
            Assert.True(form.RecentBackupsMode);
            Assert.True(!form.IsAnimatingViewTransition);
            Assert.True(!form.HasViewOverlay);
            var history = UiLayout.CalculateHistoryHeights(form.ClientSize.Height, false, true, scale);
            Assert.Equal(history.WorkspaceRowHeight, (int)root.RowStyles[2].Height);
            Assert.Equal(header + history.LogBodyHeight, (int)root.RowStyles[4].Height);

            form.ShowActivityLog();
            Assert.True(!form.RecentBackupsMode);
            Assert.True(!form.IsAnimatingViewTransition);
            Assert.True(!form.HasViewOverlay);
            var normal = UiLayout.CalculateHeights(form.ClientSize.Height, false, true, scale);
            Assert.Equal(normal.WorkspaceRowHeight, (int)root.RowStyles[2].Height);
            Assert.Equal(header + normal.LogBodyHeight, (int)root.RowStyles[4].Height);

            UiMotion.AnimationsEnabledOverride = true;
            form.ShowRecentBackups();
            Assert.True(form.RecentBackupsMode);
            Assert.True(!form.IsAnimatingViewTransition);
            Assert.True(!form.HasViewOverlay);
            form.ShowActivityLog();
            Assert.True(!form.RecentBackupsMode);
            Assert.True(!form.IsAnimatingViewTransition);
            Assert.True(!form.HasViewOverlay);
        }
        finally { UiMotion.AnimationsEnabledOverride = previous; }
        return Task.CompletedTask;
    }

    public static Task DialogEntranceFallsBackWithoutMotion()
    {
        var previous = UiMotion.AnimationsEnabledOverride;
        try
        {
            using var fonts = new UiFonts();
            var palette = ThemePalette.For("Light");
            UiMotion.AnimationsEnabledOverride = false;
            using (var dialog = new BackupPasswordDialog(palette, fonts, 1.0, PasswordDialogMode.Prompt,
                "Title", "Message", "OK"))
            {
                UiMotion.PrepareDialog(dialog);
                Assert.True(Math.Abs(dialog.Opacity - 1.0) < 0.001);
                UiMotion.PlayDialogEntrance(dialog);
                Assert.True(Math.Abs(dialog.Opacity - 1.0) < 0.001);
            }
            UiMotion.AnimationsEnabledOverride = true;
            using (var dialog = new BackupPasswordDialog(palette, fonts, 1.0, PasswordDialogMode.Prompt,
                "Title", "Message", "OK"))
            {
                UiMotion.PrepareDialog(dialog);
                Assert.True(Math.Abs(dialog.Opacity) < 0.001);
                UiMotion.PlayDialogEntrance(dialog);
                Assert.True(Math.Abs(dialog.Opacity - 1.0) < 0.001);
            }
        }
        finally { UiMotion.AnimationsEnabledOverride = previous; }
        return Task.CompletedTask;
    }

    public static Task StatusMarkPulseFallsBackWithoutMotion()
    {
        var previous = UiMotion.AnimationsEnabledOverride;
        try
        {
            UiMotion.AnimationsEnabledOverride = false;
            using var mark = new StatusMark { Size = new Size(24, 24) };
            mark.SetColor(Color.Red);
            mark.Pulse();
            Assert.True(!mark.IsPulsing);

            UiMotion.AnimationsEnabledOverride = true;
            using var standalone = new StatusMark { Size = new Size(24, 24) };
            standalone.SetColor(Color.Red);
            standalone.Pulse();
            Assert.True(!standalone.IsPulsing);
        }
        finally { UiMotion.AnimationsEnabledOverride = previous; }
        return Task.CompletedTask;
    }

    public static Task StatusMarkPulseRingStaysWithinControlBounds()
    {
        var previous = UiMotion.AnimationsEnabledOverride;
        try
        {
            var background = Color.Lime;
            foreach (double zoom in new[] { 0.8, 1.0, 1.5 })
            {
                using var host = new ZoomHost { ZoomFactor = zoom };
                using var mark = new StatusMark();
                host.Controls.Add(mark);
                mark.Size = new Size(Math.Max(12, UiDrawing.Scale(mark, 16)),
                    Math.Max(24, UiDrawing.Scale(mark, 32)));
                mark.SetColor(Color.Red);
                foreach (double progress in new[] { 0.001, 0.1, 0.35, 0.6, 0.9, 0.99, 0.999, 1.0 })
                {
                    SetField(mark, "pulseProgress", progress);
                    using var bitmap = PaintWithMargin(mark, 6, background);
                    AssertNoPaintOutsideControl(bitmap, 6, mark.Size, background);
                }

                SetField(mark, "pulseProgress", 0.0);
                using (var rest = PaintWithMargin(mark, 6, background))
                {
                    AssertNoPaintOutsideControl(rest, 6, mark.Size, background);
                    var bounds = PaintBoundsInside(rest, 6, mark.Size, background)
                        ?? throw new Exception("Status dot was not painted");
                    double center = (bounds.Left + bounds.Right) / 2.0;
                    Assert.True(Math.Abs(center - (mark.Width - 1) / 2.0) <= 1.0);
                }

                UiMotion.AnimationsEnabledOverride = false;
                SetField(mark, "pulseProgress", 0.65);
                using (var reduced = PaintWithMargin(mark, 6, background))
                    AssertNoPaintOutsideControl(reduced, 6, mark.Size, background);
                mark.Pulse();
                Assert.True(!mark.IsPulsing);
                UiMotion.AnimationsEnabledOverride = previous;

                mark.Enabled = false;
                SetField(mark, "pulseProgress", 0.65);
                using (var disabled = PaintWithMargin(mark, 6, background))
                    AssertNoPaintOutsideControl(disabled, 6, mark.Size, background);
                mark.Enabled = true;
            }
        }
        finally { UiMotion.AnimationsEnabledOverride = previous; }
        return Task.CompletedTask;
    }

    static MainForm CreateMotionMainForm(TempDirectory temp, HttpClient updateClient)
    {
        var form = new MainForm(BackupConfig.Defaults(temp.Path), new BackupService(), temp.Path,
            new UpdateChecker(updateClient), new Version(1, 0, 0, 0), _ => true, () => false);
        form.ClientSize = new Size(1080, 760);
        return form;
    }

    static void ShowForMotion(MainForm form)
    {
        form.ShowInTaskbar = false;
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-3000, -3000);
        form.Opacity = 0;
        form.Show();
        Application.DoEvents();
        var updateWork = typeof(MainForm).GetField("updateWork", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Assert.True(PumpUntil(() => updateWork.GetValue(form) is null, 1500));
    }

    public static Task ReducedMotionMidFlightCompletesLayoutAndViewTransitions()
    {
        var previous = UiMotion.AnimationsEnabledOverride;
        try
        {
            UiMotion.AnimationsEnabledOverride = true;
            using var temp = new TempDirectory();
            using var updateClient = new HttpClient(new UpdateStubHandler());
            using var form = CreateMotionMainForm(temp, updateClient);
            ShowForMotion(form);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var root = (TableLayoutPanel)typeof(MainForm).GetField("rootLayout", flags)!.GetValue(form)!;
            var toggle = typeof(MainForm).GetMethod("SetActivityExpanded", flags)!;
            var scale = UiLayout.ScaleFactor(form.DeviceDpi, form.ZoomPercent);
            int header = (int)Math.Round(UiLayout.ActivityHeaderHeight * scale);

            toggle.Invoke(form, [true]);
            Assert.True(form.IsAnimatingLayout);
            UiMotion.AnimationsEnabledOverride = false;
            InvokeMotionTick();
            Assert.True(!form.IsAnimatingLayout);
            var expanded = UiLayout.CalculateHeights(form.ClientSize.Height, false, true, scale);
            Assert.Equal(expanded.WorkspaceRowHeight, (int)root.RowStyles[2].Height);
            Assert.Equal(header + expanded.LogBodyHeight, (int)root.RowStyles[4].Height);

            UiMotion.AnimationsEnabledOverride = true;
            form.ShowRecentBackups();
            Assert.True(form.IsAnimatingViewTransition);
            Assert.True(form.HasViewOverlay);
            UiMotion.AnimationsEnabledOverride = false;
            InvokeMotionTick();
            Assert.True(!form.IsAnimatingViewTransition);
            Assert.True(!form.HasViewOverlay);
            var history = UiLayout.CalculateHistoryHeights(form.ClientSize.Height, false, true, scale);
            Assert.Equal(history.WorkspaceRowHeight, (int)root.RowStyles[2].Height);
            Assert.Equal(header + history.LogBodyHeight, (int)root.RowStyles[4].Height);
            form.Close();
        }
        finally { UiMotion.AnimationsEnabledOverride = previous; }
        return Task.CompletedTask;
    }

    public static Task LayoutAnimationCancelsActiveViewTransition()
    {
        var previous = UiMotion.AnimationsEnabledOverride;
        try
        {
            UiMotion.AnimationsEnabledOverride = true;
            using var temp = new TempDirectory();
            using var updateClient = new HttpClient(new UpdateStubHandler());
            using var form = CreateMotionMainForm(temp, updateClient);
            ShowForMotion(form);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var root = (TableLayoutPanel)typeof(MainForm).GetField("rootLayout", flags)!.GetValue(form)!;
            var surface = (RoundedSurface)typeof(MainForm).GetField("updateSurface", flags)!.GetValue(form)!;
            var showNotice = typeof(MainForm).GetMethod("ShowUpdateNotice", flags)!;
            var toggle = typeof(MainForm).GetMethod("SetActivityExpanded", flags)!;
            var scale = UiLayout.ScaleFactor(form.DeviceDpi, form.ZoomPercent);
            int notice = (int)Math.Round(UiLayout.NoticeRowHeight * scale);
            int header = (int)Math.Round(UiLayout.ActivityHeaderHeight * scale);

            typeof(MainForm).GetField("availableUpdate", flags)!
                .SetValue(form, new UpdateRelease(new Version(1, 2, 0), new Uri("https://example.com/releases/1.2.0"), null));
            showNotice.Invoke(form, null);
            Assert.True(PumpUntil(() => !form.IsAnimatingLayout, 1500));
            Assert.True(OwnVisible(surface));
            Assert.Equal(notice, (int)root.RowStyles[1].Height);

            toggle.Invoke(form, [true]);
            Assert.True(PumpUntil(() => !form.IsAnimatingLayout, 1500));

            form.ShowRecentBackups();
            Assert.True(form.IsAnimatingViewTransition);
            Assert.True(form.HasViewOverlay);

            typeof(MainForm).GetField("availableUpdate", flags)!.SetValue(form, null);
            showNotice.Invoke(form, null);
            Assert.True(!form.IsAnimatingViewTransition);
            Assert.True(!form.HasViewOverlay);
            Assert.True(PumpUntil(() => !form.IsAnimatingLayout && !form.IsAnimatingViewTransition, 1500));

            var expected = UiLayout.CalculateHistoryHeights(form.ClientSize.Height, false, true, scale);
            Assert.Equal(0, (int)root.RowStyles[1].Height);
            Assert.Equal(expected.WorkspaceRowHeight, (int)root.RowStyles[2].Height);
            Assert.Equal(header + expected.LogBodyHeight, (int)root.RowStyles[4].Height);
            Assert.True(!OwnVisible(surface));
            form.Close();
        }
        finally { UiMotion.AnimationsEnabledOverride = previous; }
        return Task.CompletedTask;
    }

    public static Task SupersededBannerHideHidesSurface()
    {
        var previous = UiMotion.AnimationsEnabledOverride;
        try
        {
            UiMotion.AnimationsEnabledOverride = true;
            using var temp = new TempDirectory();
            using var updateClient = new HttpClient(new UpdateStubHandler());
            using var form = CreateMotionMainForm(temp, updateClient);
            ShowForMotion(form);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var root = (TableLayoutPanel)typeof(MainForm).GetField("rootLayout", flags)!.GetValue(form)!;
            var surface = (RoundedSurface)typeof(MainForm).GetField("updateSurface", flags)!.GetValue(form)!;
            var showNotice = typeof(MainForm).GetMethod("ShowUpdateNotice", flags)!;
            var toggle = typeof(MainForm).GetMethod("SetActivityExpanded", flags)!;

            typeof(MainForm).GetField("availableUpdate", flags)!
                .SetValue(form, new UpdateRelease(new Version(1, 2, 0), new Uri("https://example.com/releases/1.2.0"), null));
            showNotice.Invoke(form, null);
            Assert.True(PumpUntil(() => !form.IsAnimatingLayout, 1500));
            Assert.True(OwnVisible(surface));

            typeof(MainForm).GetField("availableUpdate", flags)!.SetValue(form, null);
            showNotice.Invoke(form, null);
            toggle.Invoke(form, [true]);
            Assert.True(!OwnVisible(surface));
            Assert.True(PumpUntil(() => !form.IsAnimatingLayout, 1500));
            Assert.True(!OwnVisible(surface));
            Assert.Equal(0, (int)root.RowStyles[1].Height);
            Assert.True(!form.IsAnimatingViewTransition);
            form.Close();
        }
        finally { UiMotion.AnimationsEnabledOverride = previous; }
        return Task.CompletedTask;
    }

    static bool PumpUntil(Func<bool> condition, int timeoutMs)
    {
        long deadline = Environment.TickCount64 + timeoutMs;
        while (!condition() && Environment.TickCount64 < deadline)
        {
            Application.DoEvents();
            Thread.Sleep(5);
        }
        return condition();
    }
}
