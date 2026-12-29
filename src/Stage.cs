using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeadTint.Core;

namespace DeadTint;

/// <summary>The hero on a turntable. New looks are painted on from the feet up.</summary>
public sealed class Stage : FrameworkElement
{
    readonly Renderer renderer = new(); WriteableBitmap? bitmap; int[] buffer = [];
    HeroMesh? mesh; Renderer.Skin? skin, old; Look? wanted; bool wantSweep, building, drawing, dirty; Task work = Task.CompletedTask;
    double yaw = .5, pitch = .08, zoom = 1, targetYaw = .5, targetZoom = 1, line = 1, time, nextFlow; TimeSpan last; Point grab;
    public bool Playing { get; set; } = true;
    /// <summary>True while there is moving glow the user can pause.</summary>
    public bool HasFlow => skin?.Look is { Flow: true, Glow: > 0 };
    public event Action? SkinChanged; public event Action<string>? Failed;
    public string Label { set => AutomationProperties.SetName(this, value); }

    public Stage()
    {
        Focusable = true; Cursor = Cursors.SizeAll; ClipToBounds = true; FocusVisualStyle = (Style)Application.Current.Resources["Focus"];
        Loaded += (_, _) => CompositionTarget.Rendering += Tick; Unloaded += (_, _) => CompositionTarget.Rendering -= Tick; IsVisibleChanged += (_, _) => dirty = true;
    }

    public void Show(HeroMesh? m)
    {
        mesh = m; dirty = true; old = null; line = 1; if (m == null) { bitmap = null; InvalidateVisual(); return; }
        if (Motion.On && !Offscreen) yaw = targetYaw - 1.1; // turns in to face the user
    }
    public bool Offscreen { get; set; }

    /// <param name="sweep">Paint the change on visibly. Off while a slider or the picker is moving, so it follows the hand.</param>
    public async void Wear(Look look, bool sweep)
    {
        wanted = look.Clone(); wantSweep = sweep; if (building) return; building = true;
        while (wanted is { } next)
        {
            wanted = null; var s = wantSweep; Renderer.Skin made;
            try { made = await (Task<Renderer.Skin>)(work = Task.Run(() => new Renderer.Skin(next))); }
            catch (Exception e) { Failed?.Invoke(e.Message); continue; }
            if (s && skin != null && Motion.On && !Offscreen && mesh != null) { old = skin; line = 0; } else { old = null; line = 1; }
            skin = made; dirty = true; SkinChanged?.Invoke();
        }
        building = false;
    }

    public void Reset() { targetYaw = .5; pitch = .08; targetZoom = 1; dirty = true; }
    void Tick(object? s, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime; var dt = Math.Min(.1, (now - last).TotalSeconds); if (dt <= 0) return; last = now;
        if (!IsVisible || mesh == null || skin == null || ActualWidth < 10) return;
        if (Math.Abs(targetYaw - yaw) > .002 || Math.Abs(targetZoom - zoom) > .002) { var k = Motion.On ? 1 - Math.Exp(-dt * 7) : 1; yaw += (targetYaw - yaw) * k; zoom += (targetZoom - zoom) * k; dirty = true; }
        if (old != null) { line += dt / .65; if (line >= 1) { line = 1; old = null; } dirty = true; }
        if (HasFlow && Playing && Motion.On && Window.GetWindow(this)?.IsActive == true) {
            // The glow drifts slowly, so 20 pictures a second look smooth and save power.
            time = (time + dt) % 1000; if (time < nextFlow - 1 || time >= nextFlow) { nextFlow = time + .05; dirty = true; }
        }
        if (dirty && !drawing) Draw();
    }
    async void Draw()
    {
        var dpi = VisualTreeHelper.GetDpi(this); int w = (int)(ActualWidth * dpi.DpiScaleX), h = (int)(ActualHeight * dpi.DpiScaleY); if (w < 8 || h < 8) return;
        var q = Math.Min(1, Math.Sqrt(900_000.0 / (w * h))); w = (int)(w * q); h = (int)(h * q); // very large windows are drawn slightly smaller and scaled up
        drawing = true; dirty = false; var (m, s, o) = (mesh!, skin!, old); var ease = 1 - Math.Pow(1 - line, 2.2); if (buffer.Length != w * h) buffer = new int[w * h];
        try
        {
            float y = (float)yaw, p = (float)pitch, z = (float)zoom, t = (float)time; await (work = Task.Run(() => renderer.Render(m, s, o, (float)ease, y, p, z, t, w, h, buffer)));
            if (mesh != m) { dirty = true; return; }
            var fresh = bitmap == null || bitmap.PixelWidth != w || bitmap.PixelHeight != h; if (fresh) bitmap = new(w, h, 96, 96, PixelFormats.Pbgra32, null);
            bitmap!.WritePixels(new(0, 0, w, h), buffer, w * 4, 0); if (fresh) InvalidateVisual();
        }
        catch (Exception e) { Failed?.Invoke("Preview: " + e.Message); }
        finally { drawing = false; }
    }
    public async Task Settle() { for (var i = 0; i < 100 && (mesh == null || building || drawing || dirty || bitmap == null); i++) await Task.Delay(50); await work; }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new(0, 0, ActualWidth, ActualHeight)); // catches the mouse everywhere
        if (bitmap != null) dc.DrawImage(bitmap, new(0, 0, ActualWidth, ActualHeight));
    }
    protected override void OnRenderSizeChanged(SizeChangedInfo i) { base.OnRenderSizeChanged(i); dirty = true; }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); if (e.ClickCount == 2) { Reset(); return; } grab = e.GetPosition(this); CaptureMouse(); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!IsMouseCaptured) return; var p = e.GetPosition(this); targetYaw = yaw += (p.X - grab.X) * .01; pitch = Math.Clamp(pitch + (p.Y - grab.Y) * .006, -.6, .9); grab = p; dirty = true;
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
    protected override void OnMouseWheel(MouseWheelEventArgs e) { targetZoom = Math.Clamp(targetZoom * Math.Pow(1.0012, e.Delta), .8, 4); e.Handled = true; }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Left: targetYaw -= .3; break; case Key.Right: targetYaw += .3; break;
            case Key.Up: pitch = Math.Min(.9, pitch + .1); break; case Key.Down: pitch = Math.Max(-.6, pitch - .1); break;
            case Key.OemPlus or Key.Add: targetZoom = Math.Min(4, targetZoom * 1.2); break; case Key.OemMinus or Key.Subtract: targetZoom = Math.Max(.8, targetZoom / 1.2); break;
            case Key.Home: Reset(); break; default: return;
        }
        dirty = true; e.Handled = true;
    }
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
    sealed class Peer(Stage s) : FrameworkElementAutomationPeer(s) { protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image; protected override bool IsControlElementCore() => true; }
}

/// <summary>One shot across a dark street, fired whenever the colour changes.</summary>
public sealed class TracerLane : FrameworkElement
{
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(nameof(Progress), typeof(double), typeof(TracerLane), new FrameworkPropertyMetadata(.62, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public Color Tint { get; set; } = Colors.White; public bool Flashes { get; set; } = true; public double Size { get; set; } = 2; public bool Solid { get; set; } = true; public Color? Wall { get; set; }
    public void Fire()
    {
        InvalidateVisual(); if (!Motion.On) return;
        BeginAnimation(ProgressProperty, new System.Windows.Media.Animation.DoubleAnimation(0, .62, TimeSpan.FromMilliseconds(520)) { EasingFunction = Motion.Out });
    }
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight; dc.PushClip(new RectangleGeometry(new(0, 0, w, h), 12, 12));
        dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(150, 6, 7, 12), Color.FromArgb(90, 22, 24, 34), 90), null, new(0, 0, w, h));
        if (Wall is { } back) dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(235, back.R, back.G, back.B)), null, new(0, 0, w, h));
        // Added light can only make the background brighter, so on white nothing is left of it.
        Color Seen(Color c) { if (Solid || Wall is not { } b) return c; static byte Add(byte x, byte y) => (byte)Math.Min(255, x + y); return Color.FromRgb(Add(c.R, b.R), Add(c.G, b.G), Add(c.B, b.B)); }
        var lit = Seen(Tint); var wall = new SolidColorBrush(Wall is { } v && v.R + v.G + v.B > 380 ? Color.FromArgb(30, 0, 0, 0) : Color.FromArgb(26, 255, 255, 255)); double hx = w * .82, hy = h * .42;
        void Quad(params Point[] p) { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(p[0], true, true); c.PolyLineTo(p[1..], true, false); } dc.DrawGeometry(wall, null, g); }
        Quad(new(0, 0), new(hx, hy - h * .1), new(hx, hy + h * .06), new(0, h)); Quad(new(w, 0), new(hx + w * .05, hy - h * .1), new(hx + w * .05, hy + h * .06), new(w, h));
        Point from = new(w * .06, h * .8), to = new(hx + w * .02, hy); Point At(double t) => from + (to - from) * t;
        void Line(double a, double b, double width, byte alpha, Color c)
        {
            Point p = At(a), q = At(b); if ((q - p).Length < 1) return;
            var br = new LinearGradientBrush(Color.FromArgb(0, c.R, c.G, c.B), Color.FromArgb(alpha, c.R, c.G, c.B), p, q) { MappingMode = BrushMappingMode.Absolute }; dc.DrawLine(new Pen(br, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, p, q);
        }
        for (var i = 0; i < 3; i++) // three shots in a row
        {
            var head = Progress * 1.5 - i * .3; if (head <= 0) continue; head = Math.Min(head, .97 - i * .3); var tail = Math.Max(0, head - .24); var s = (1.25 - head * .75) * Size * .6;
            Line(tail, head, 16 * s, 38, lit); Line(tail, head, 9 * s, 90, lit); Line(tail + .02, head, 4 * s, 255, lit);
        }
        if (Flashes)
        {
            void Glow(Point c, double r, byte a) => dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(a, lit.R, lit.G, lit.B), Color.FromArgb(0, lit.R, lit.G, lit.B)), null, c, r, r);
            Glow(from, h * .42, 170); Glow(from, h * .16, 230); if (Progress > .5) Glow(to, h * .2, 200);
        }
        dc.Pop();
    }
}

/// <summary>The view from above: the original angle inside the chosen one.</summary>
public sealed class ViewCone : FrameworkElement
{
    public static readonly DependencyProperty AngleProperty = DependencyProperty.Register(nameof(Angle), typeof(double), typeof(ViewCone), new FrameworkPropertyMetadata(106.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Angle { get => (double)GetValue(AngleProperty); set => SetValue(AngleProperty, value); }
    public void Show(double degrees) => BeginAnimation(AngleProperty, Motion.To(degrees, 180));
    protected override void OnRender(DrawingContext dc)
    {
        var eye = new Point(ActualWidth / 2, ActualHeight - 8); var r = Math.Min(ActualHeight - 14, ActualWidth / 2);
        void Wedge(double a, Brush? fill, Pen? pen)
        {
            Point P(double d) => new(eye.X + r * Math.Sin(d * Math.PI / 180), eye.Y - r * Math.Cos(d * Math.PI / 180)); var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(eye, true, true); c.LineTo(P(-a / 2), true, true); c.ArcTo(P(a / 2), new Size(r, r), 0, a > 180, SweepDirection.Clockwise, true, true); } dc.DrawGeometry(fill, pen, g);
        }
        Wedge(Angle, new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), new Pen(Brushes.White, 1.5) { LineJoin = PenLineJoin.Round });
        Wedge(106, null, new Pen(new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), 1) { DashStyle = new([4, 4], 0) }); dc.DrawEllipse(Brushes.White, null, eye, 5, 5);
    }
}
