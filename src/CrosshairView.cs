using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DeadTint.Core;

namespace DeadTint;

/// <summary>Draws the crosshair the way the game lays it out, enlarged, with the hit marker on top.</summary>
public sealed class CrosshairView : FrameworkElement
{
    public static readonly DependencyProperty MarkerProperty = DependencyProperty.Register(nameof(Marker), typeof(double), typeof(CrosshairView), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Marker { get => (double)GetValue(MarkerProperty); set => SetValue(MarkerProperty, value); }
    public Crosshair? Look { get; set; }
    public double Zoom { get; set; } = 3; public bool Scene { get; set; } public int Place { get; set; }
    public CrosshairView() => ClipToBounds = true;
    bool crit;

    public void Hit(bool head)
    {
        crit = head; var t = Look is { MarkerOn: true } l ? l.MarkerTime : 100;
        var a = new DoubleAnimationUsingKeyFrames(); a.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, TimeSpan.Zero)); a.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, TimeSpan.FromMilliseconds(t))); a.Duration = TimeSpan.FromMilliseconds(t + 1); BeginAnimation(MarkerProperty, a);
    }
    /// <summary>Keeps the marker on screen, for adjusting it.</summary>
    public void Hold(bool head) { crit = head; BeginAnimation(MarkerProperty, null); Marker = 1; }
    public void Release() { BeginAnimation(MarkerProperty, null); Marker = 0; }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight; if (Look is not { } c || w < 2) return;
        if (Scene)
        {
            dc.PushClip(new RectangleGeometry(new(0, 0, w, h), 12, 12));
            var (sky, ground) = Place switch { 1 => (Color.FromRgb(232, 232, 236), Color.FromRgb(200, 200, 206)), 2 => (Color.FromRgb(96, 120, 92), Color.FromRgb(122, 98, 74)), _ => (Color.FromRgb(16, 18, 26), Color.FromRgb(36, 39, 52)) };
            dc.DrawRectangle(new SolidColorBrush(sky), null, new(0, 0, w, h)); dc.DrawRectangle(new SolidColorBrush(ground), null, new(0, h * .62, w, h));
        }
        Draw(dc, c, new(Math.Round(w / 2), Math.Round(h / 2)), Zoom, true);
        if (Scene)
        {
            // The same at the size it has on a 1080p screen.
            var box = new Rect(12, 12, 104, 84); dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(Place == 1 ? (byte)30 : (byte)70, 0, 0, 0)), new Pen(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), 1), box, 8, 8);
            dc.PushClip(new RectangleGeometry(box, 8, 8)); Draw(dc, c, new(box.X + 52, box.Y + 42), 1, false); dc.Pop(); dc.Pop();
        }
    }

    void Draw(DrawingContext dc, Crosshair c, Point at, double z, bool marker)
    {
        dc.PushTransform(new TranslateTransform(at.X, at.Y)); dc.PushTransform(new ScaleTransform(z, z));
        var fill = MainWindow.Fill(c.Colour); var edge = MainWindow.Fill(c.OutlineColour); double o = c.Circle ? 0 : c.Outline;
        if (c.Lines)
        {
            dc.PushOpacity(c.Opacity / 100.0);
            for (var i = c.TopLine ? 0 : 1; i < 4; i++)
            {
                dc.PushTransform(new RotateTransform(i * 90)); var r = new Rect(-c.Thickness / 2.0, -c.Gap - c.Length, c.Thickness, c.Length);
                if (o > 0) dc.DrawRectangle(edge, null, Rect.Inflate(r, o, o)); dc.DrawRectangle(fill, null, r); dc.Pop();
            }
            dc.Pop();
        }
        if (c.Circle) { var t = c.CircleThickness; var r = Math.Max(c.CircleSize, c.DotSize / 2.0) + t / 2.0; dc.DrawEllipse(null, new Pen(fill, t), default, r, r); }
        if (c.Dot) { var r = c.DotSize / 2.0; if (o > 0) dc.DrawEllipse(edge, null, default, r + o, r + o); dc.DrawEllipse(fill, null, default, r, r); }
        if (marker && Marker > 0)
        {
            var on = c.MarkerOn; double l = on ? c.MarkerLength : 20, t = on ? c.MarkerThickness : 2, d = on ? c.MarkerDistance : 40; var tint = Rgb.Parse(crit ? on ? c.CritColour : "#FFFF00" : on ? c.MarkerColour : "#FFFFFF"); var brush = MainWindow.Fill(tint.Hex);
            foreach (var (x, y, turn) in new[] { (-d, -d, 45), (d, -d, -45), (-d, d, -45), (d, d, 45) })
            {
                dc.PushTransform(new TranslateTransform(x, y)); dc.PushTransform(new RotateTransform(turn)); var r = new Rect(-l / 2, -t / 2, l, t);
                if (crit && (!on || c.MarkerGlow)) for (var i = 4; i > 0; i--) { var g = on ? Color.FromArgb(34, tint.R, tint.G, tint.B) : Color.FromArgb(34, 255, 0, 0); dc.DrawRoundedRectangle(new SolidColorBrush(g), null, Rect.Inflate(r, i * 1.6, i * 1.6), i * 1.6, i * 1.6); }
                dc.DrawRectangle(brush, null, r); dc.Pop(); dc.Pop();
            }
        }
        dc.Pop(); dc.Pop();
    }
}
