using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DeadTint.Core;

namespace DeadTint;

/// <summary>Windows 11's own frosted glass behind the window, where available.</summary>
static partial class Glass
{
    [LibraryImport("dwmapi.dll")] private static partial int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static partial nint GetWindowLongPtr(nint window, int index);
    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static partial nint SetWindowLongPtr(nint window, int index, nint value);

    public static bool Enable(Window w)
    {
        var h = new WindowInteropHelper(w).Handle; if (h == 0) return false;
        int dark = 1; DwmSetWindowAttribute(h, 20, ref dark, 4);
        if (Environment.OSVersion.Version.Build < 22621 || SystemParameters.HighContrast) return false;
        int acrylic = 3; if (DwmSetWindowAttribute(h, 38, ref acrylic, 4) != 0) return false;
        SetWindowLongPtr(h, -16, GetWindowLongPtr(h, -16) & ~0x80000); // Windows would draw its own buttons behind ours
        HwndSource.FromHwnd(h)!.CompositionTarget!.BackgroundColor = Colors.Transparent; return true;
    }
}

static class Motion
{
    /// <summary>Follows Windows' "Animation effects" switch.</summary>
    public static bool On => SystemParameters.ClientAreaAnimation;
    public static readonly IEasingFunction Out = Frozen(new ExponentialEase { Exponent = 6, EasingMode = EasingMode.EaseOut });
    static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
    public static DoubleAnimation To(double to, int ms, double? from = null) => new() { To = to, From = from, Duration = TimeSpan.FromMilliseconds(On ? ms : 0), EasingFunction = Out };

    /// <summary>A page arrives from the direction its menu entry lies in.</summary>
    public static void Arrive(FrameworkElement e, int direction)
    {
        var t = new TranslateTransform(); e.RenderTransform = t; e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(On ? 0 : .6, 1, TimeSpan.FromMilliseconds(180)));
        if (On) t.BeginAnimation(TranslateTransform.YProperty, To(0, 280, direction * 18));
    }
}

/// <summary>Soft lights behind the glass. They take their colours from the current setup, so the app looks like what it makes.</summary>
sealed class LightField : FrameworkElement
{
    readonly (GradientStop Core, GradientStop Edge, RadialGradientBrush Brush)[] lights = [.. Enumerable.Range(0, 3).Select(_ =>
    {
        GradientStop a = new(Colors.Transparent, 0), b = new(Colors.Transparent, 1); return (a, b, new RadialGradientBrush([a, b]));
    })];
    // Centre and radius as fractions of the window.
    static readonly (double X, double Y, double R)[] Places = [(.5, .42, .62), (1.0, 1.02, .55), (.02, .98, .45)];

    public void Set(params Rgb[] colours)
    {
        for (var i = 0; i < lights.Length; i++)
        {
            var c = colours[i]; var lum = (.2126 * c.R + .7152 * c.G + .0722 * c.B) / 255; var alpha = (i == 0 ? .34 : .26) * (1 - .6 * lum); // bright colours are dimmed so text stays readable
            var to = Color.FromArgb((byte)(alpha * 255), c.R, c.G, c.B); var time = TimeSpan.FromMilliseconds(420);
            lights[i].Core.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(to, time) { EasingFunction = Motion.Out });
            lights[i].Edge.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(Color.FromArgb(0, c.R, c.G, c.B), time));
        }
    }
    protected override void OnRender(DrawingContext dc)
    {
        for (var i = 0; i < lights.Length; i++) { var (x, y, r) = Places[i]; var s = Math.Max(ActualWidth, ActualHeight) * r; dc.DrawEllipse(lights[i].Brush, null, new(x * ActualWidth, y * ActualHeight), s, s * .8); }
    }
}
