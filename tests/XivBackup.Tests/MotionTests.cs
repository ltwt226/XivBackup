using System.Drawing;
using System.Windows.Forms;
using XivBackup.App;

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
