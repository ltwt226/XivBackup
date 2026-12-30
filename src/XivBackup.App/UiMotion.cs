using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;

namespace XivBackup.App;

internal static class UiMotion
{
    public const int FastMs = 120;
    public const int PressMs = 90;
    public const int FocusMs = 100;
    public const int BaseMs = 200;
    public const int DialogMs = 170;
    public const int ExitMs = 150;
    public const int PulseMs = 300;
    public const int ZoomPulseMs = 140;
    public const int SlideDistance = 8;

    const uint SpiGetClientAreaAnimation = 0x1042;

    internal static bool? AnimationsEnabledOverride { get; set; }
    public static bool AnimationsEnabled => AnimationsEnabledOverride ?? ReadClientAreaAnimation();

    static readonly List<Track> Active = [];
    static System.Windows.Forms.Timer? timer;

    public static bool ShouldAnimate(Control? owner) =>
        AnimationsEnabled && owner is { IsDisposed: false, Disposing: false, IsHandleCreated: true, Visible: true };

    public static double Standard(double t) => Bezier(t, 0.4, 0, 0.2, 1);
    public static double Emphasized(double t) => Bezier(t, 0.22, 1, 0.36, 1);
    public static double Exit(double t) => Bezier(t, 0.4, 0, 1, 1);

    static double Bezier(double t, double x1, double y1, double x2, double y2)
    {
        t = Math.Clamp(t, 0, 1);
        if (t <= 0) return 0;
        if (t >= 1) return 1;
        double low = 0, high = 1;
        for (int i = 0; i < 24; i++)
        {
            double mid = (low + high) / 2;
            double x = Cubic(mid, x1, x2);
            if (x < t) low = mid; else high = mid;
        }
        return Cubic((low + high) / 2, y1, y2);
    }

    static double Cubic(double t, double a, double b)
    {
        double inverse = 1 - t;
        return 3 * inverse * inverse * t * a + 3 * inverse * t * t * b + t * t * t;
    }

    public static Color Lerp(Color from, Color to, double t)
    {
        t = Math.Clamp(t, 0, 1);
        byte Blend(byte a, byte b) => (byte)Math.Round(a + (b - a) * t);
        return Color.FromArgb(Blend(from.A, to.A), Blend(from.R, to.R), Blend(from.G, to.G), Blend(from.B, to.B));
    }

    public static UiMotionHandle Animate(Control? owner, double from, double to, int durationMs,
        Func<double, double> easing, Action<double> apply, Action? completed = null)
    {
        bool ownerReady = owner is null ? AnimationsEnabled : ShouldAnimate(owner);
        if (!ownerReady || durationMs <= 0 || Math.Abs(to - from) < 0.000001)
        {
            apply(to);
            completed?.Invoke();
            return UiMotionHandle.Completed;
        }

        var track = new Track
        {
            Start = Stopwatch.GetTimestamp(),
            DurationMs = durationMs,
            From = from,
            To = to,
            Easing = easing,
            Apply = apply,
            Completed = completed,
            Owner = owner
        };
        if (owner is not null)
        {
            track.DisposedHandler = (_, _) => Cancel(track);
            owner.Disposed += track.DisposedHandler;
        }
        Active.Add(track);
        EnsureTimerRunning();
        return new UiMotionHandle(track);
    }

    public static Bitmap? Capture(Control control)
    {
        if (!control.IsHandleCreated || control.IsDisposed || control.Disposing ||
            control.Width <= 0 || control.Height <= 0) return null;
        try
        {
            var bitmap = new Bitmap(control.Width, control.Height);
            control.DrawToBitmap(bitmap, new Rectangle(0, 0, control.Width, control.Height));
            return bitmap;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or
            System.ComponentModel.Win32Exception or ExternalException)
        {
            return null;
        }
    }

    public static void PrepareDialog(Form form)
    {
        if (AnimationsEnabled) form.Opacity = 0;
    }

    public static void PlayDialogEntrance(Form form)
    {
        if (form.IsDisposed || form.Disposing) return;
        if (!AnimationsEnabled || !form.Visible || !form.IsHandleCreated)
        {
            form.Opacity = 1;
            return;
        }
        var target = form.Location;
        int offset = UiDrawing.Scale(form, SlideDistance);
        form.Opacity = 0;
        form.Location = new Point(target.X, Math.Max(0, target.Y + offset));
        _ = Animate(form, 0, 1, DialogMs, Emphasized, t =>
        {
            if (form.IsDisposed) return;
            form.Opacity = Math.Clamp(t, 0, 1);
            form.Location = new Point(target.X, target.Y + (int)Math.Round((1 - t) * offset));
        }, () =>
        {
            if (form.IsDisposed) return;
            form.Opacity = 1;
            form.Location = target;
        });
    }

    static void EnsureTimerRunning()
    {
        if (timer is null)
        {
            timer = new System.Windows.Forms.Timer { Interval = 15 };
            timer.Tick += (_, _) => OnTick();
        }
        if (!timer.Enabled) timer.Start();
    }

    static void OnTick()
    {
        if (Active.Count == 0) { timer?.Stop(); return; }
        if (!AnimationsEnabled)
        {
            foreach (var track in Active.ToArray())
            {
                if (track.Done) continue;
                track.Apply(track.To);
                Complete(track);
            }
            if (Active.Count == 0) timer?.Stop();
            return;
        }
        long now = Stopwatch.GetTimestamp();
        foreach (var track in Active.ToArray())
        {
            if (track.Done) continue;
            double elapsed = (now - track.Start) * 1000.0 / Stopwatch.Frequency;
            double t = Math.Clamp(elapsed / track.DurationMs, 0, 1);
            double eased = track.Easing(t);
            track.Apply(track.From + (track.To - track.From) * eased);
            if (t >= 1) Complete(track);
        }
        if (Active.Count == 0) timer?.Stop();
    }

    static void Complete(Track track)
    {
        if (track.Done) return;
        track.Done = true;
        Active.Remove(track);
        Detach(track);
        track.Completed?.Invoke();
    }

    static void Cancel(Track track)
    {
        if (track.Done) return;
        track.Done = true;
        Active.Remove(track);
        Detach(track);
        if (Active.Count == 0) timer?.Stop();
    }

    static void Detach(Track track)
    {
        if (track.Owner is null || track.DisposedHandler is null) return;
        if (!track.Owner.IsDisposed && !track.Owner.Disposing)
        {
            try { track.Owner.Disposed -= track.DisposedHandler; }
            catch (ObjectDisposedException) { }
        }
        track.Owner = null;
        track.DisposedHandler = null;
    }

    static bool ReadClientAreaAnimation()
    {
        try
        {
            if (!SystemParametersInfo(SpiGetClientAreaAnimation, 0, out int enabled, 0)) return true;
            return enabled != 0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return true;
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SystemParametersInfo(uint action, uint param, out int value, uint winIni);

    internal static void CancelTrack(Track? track)
    {
        if (track is not null) Cancel(track);
    }

    internal sealed class Track
    {
        public long Start;
        public int DurationMs;
        public double From, To;
        public Func<double, double> Easing = Standard;
        public Action<double> Apply = _ => { };
        public Action? Completed;
        public Control? Owner;
        public EventHandler? DisposedHandler;
        public bool Done;
    }
}

internal sealed class UiMotionHandle : IDisposable
{
    internal static readonly UiMotionHandle Completed = new((UiMotion.Track?)null);
    UiMotion.Track? track;

    internal UiMotionHandle(UiMotion.Track? track) => this.track = track;

    public bool Done => track is null || track.Done;

    public void Cancel()
    {
        if (track is null) return;
        UiMotion.CancelTrack(track);
        track = null;
    }

    public void Dispose() => Cancel();
}
