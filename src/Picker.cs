using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeadTint.Core;

namespace DeadTint;

/// <summary>Saturation/brightness square with a hue strip. Arrow keys work on both.</summary>
public sealed class Picker : Grid
{
    double h = 120, s = 1, v = 1; bool quiet;
    readonly Area square = new() { Height = 140 }, strip = new() { Height = 18, Margin = new(0, 12, 0, 0) };
    public event Action<Rgb>? Changed;

    public Picker()
    {
        RowDefinitions.Add(new() { Height = GridLength.Auto }); RowDefinitions.Add(new() { Height = GridLength.Auto });
        SetRow(strip, 1); Children.Add(square); Children.Add(strip);
        System.Windows.Automation.AutomationProperties.SetName(square, "Saturation and brightness");
        System.Windows.Automation.AutomationProperties.SetName(strip, "Hue");
        square.Paint = (dc, w, ht) =>
        {
            var r = new Rect(0, 0, w, ht);
            dc.DrawRoundedRectangle(new SolidColorBrush(ToColour(h, 1, 1)), null, r, 6, 6);
            dc.DrawRoundedRectangle(new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0), null, r, 6, 6);
            dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90), null, r, 6, 6);
            Ring(dc, s * w, (1 - v) * ht, w, ht);
        };
        strip.Paint = (dc, w, ht) =>
        {
            var g = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0) };
            for (var i = 0; i <= 6; i++) g.GradientStops.Add(new(ToColour(i * 60 % 360, 1, 1), i / 6.0));
            dc.DrawRoundedRectangle(g, null, new(0, 0, w, ht), 6, 6); Ring(dc, h / 360 * w, ht / 2, w, ht);
        };
        square.Moved = (x, y) => { s = x; v = 1 - y; Push(); };
        strip.Moved = (x, _) => { h = Math.Min(x * 360, 359.9); Push(); };
        square.Nudged = (x, y) => { s = Math.Clamp(s + x * .02, 0, 1); v = Math.Clamp(v - y * .02, 0, 1); Push(); };
        strip.Nudged = (x, _) => { h = (h + x * 3 + 360) % 360; Push(); };
    }

    static void Ring(DrawingContext dc, double x, double y, double w, double h)
    {
        var p = new Point(Math.Clamp(x, 7, w - 7), Math.Clamp(y, 7, h - 7));
        dc.DrawEllipse(null, new Pen(Brushes.Black, 4), p, 6, 6); dc.DrawEllipse(null, new Pen(Brushes.White, 2), p, 6, 6);
    }
    void Push() { Redraw(); if (!quiet) { var c = ToColour(h, s, v); Changed?.Invoke(new(c.R, c.G, c.B)); } }
    void Redraw() { square.InvalidateVisual(); strip.InvalidateVisual(); }

    public void Set(Rgb c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), d = max - Math.Min(r, Math.Min(g, b));
        if (d > 0) h = 60 * (max == r ? ((g - b) / d + 6) % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4); // greys keep the current hue
        s = max == 0 ? 0 : d / max; v = max;
        quiet = true; Redraw(); quiet = false;
    }

    public static Color ToColour(double h, double s, double v)
    {
        double F(double n) { var k = (n + h / 60) % 6; return v - v * s * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1)); }
        return Color.FromRgb((byte)Math.Round(F(5) * 255), (byte)Math.Round(F(3) * 255), (byte)Math.Round(F(1) * 255));
    }

    sealed class Area : FrameworkElement
    {
        public Action<DrawingContext, double, double>? Paint; public Action<double, double>? Moved, Nudged;
        public Area() { Focusable = true; Cursor = Cursors.Cross; FocusVisualStyle = (Style)Application.Current.Resources["Focus"]; }
        protected override void OnRender(DrawingContext dc) => Paint?.Invoke(dc, ActualWidth, ActualHeight);
        void At(MouseEventArgs e) { var p = e.GetPosition(this); Moved?.Invoke(Math.Clamp(p.X / ActualWidth, 0, 1), Math.Clamp(p.Y / ActualHeight, 0, 1)); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); CaptureMouse(); At(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) At(e); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
        protected override void OnKeyDown(KeyEventArgs e)
        {
            var (x, y) = e.Key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), _ => (0, 0) };
            if (x != 0 || y != 0) { Nudged?.Invoke(x, y); e.Handled = true; }
        }
    }
}
