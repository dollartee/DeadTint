using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DeadTint.Core;

namespace DeadTint;

public partial class MainWindow
{
    readonly List<Action> aimRows = []; readonly List<(CrosshairView View, Action<Crosshair> Use)> shapeTiles = []; bool showingAim;

    void BuildAim()
    {
        var c = set.Crosshair; Aim.Look = c; AimOn.IsChecked = c.On; MarkerOn.IsChecked = c.MarkerOn;
        foreach (var (name, use) in Crosshair.Shapes) Tile(AimShapes, name, name, use);
        foreach (var (game, name, use) in Crosshair.Pros) Tile(game == "CS2" ? AimCs : AimVal, name, $"{name}, {game}", use);
        void Tile(Panel to, string name, string spoken, Action<Crosshair> use)
        {
            var v = new CrosshairView { Width = 84, Height = 56, Zoom = 1.6, IsHitTestVisible = false }; shapeTiles.Add((v, use));
            var b = new Button { Padding = new(4, 6, 4, 8), Margin = new(0, 0, 8, 8), Width = 100, Content = new StackPanel { Children = { v, new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12 } } } }; AutomationProperties.SetName(b, spoken);
            b.Click += (_, _) => { use(c); AimChanged(); }; to.Children.Add(b);
        }
        var colour = Colour("Crosshair", () => c.Colour, x => c.Colour = x); var edge = Colour("Outline", () => c.OutlineColour, x => c.OutlineColour = x); AimColours.Children.Add(colour); AimColours.Children.Add(edge); aimRows.Add(() => edge.IsEnabled = !c.Circle && c.Outline > 0);
        Check(AimSet, "Lines", () => c.Lines, v => c.Lines = v); bool Lines() => c.Lines;
        Slide(AimSet, "Length", 1, 50, "px", () => c.Length, v => c.Length = v, Lines); Slide(AimSet, "Thickness", 1, 50, "px", () => c.Thickness, v => c.Thickness = v, Lines); Slide(AimSet, "Gap", 0, 57, "px", () => c.Gap, v => c.Gap = v, Lines); Slide(AimSet, "Opacity", 10, 100, "%", () => c.Opacity, v => c.Opacity = v, Lines);
        Check(AimSet, "Top line", () => c.TopLine, v => c.TopLine = v, Lines); Check(AimSet, "Lines spread while you shoot", () => c.Spread, v => c.Spread = v, Lines);
        Check(AimSet, "Dot", () => c.Dot, v => c.Dot = v, null, 14); Slide(AimSet, "Dot size", 1, 100, "px", () => c.DotSize, v => c.DotSize = v, () => c.Dot);
        Check(AimSet, "Circle", () => c.Circle, v => c.Circle = v, null, 14); Slide(AimSet, "Circle size", 2, 100, "px", () => c.CircleSize, v => c.CircleSize = v, () => c.Circle); Slide(AimSet, "Circle thickness", 1, 10, "px", () => c.CircleThickness, v => c.CircleThickness = v, () => c.Circle);
        Slide(AimSet, "Outline", 0, 10, "px", () => c.Outline, v => c.Outline = v, () => !c.Circle, 14); AimSet.Children.Add(new TextBlock { Text = "With a circle on, the game has no separate outline.", Style = (Style)FindResource("Hint"), TextWrapping = TextWrapping.Wrap });

        MarkerColours.Children.Add(Colour("Hit", () => c.MarkerColour, x => { c.MarkerColour = x; Aim.Hit(false); })); MarkerColours.Children.Add(Colour("Headshot", () => c.CritColour, x => { c.CritColour = x; Aim.Hit(true); }));
        Slide(MarkerSet, "Length", 2, 80, "px", () => c.MarkerLength, v => c.MarkerLength = v, null, 0, true); Slide(MarkerSet, "Thickness", 1, 20, "px", () => c.MarkerThickness, v => c.MarkerThickness = v, null, 0, true); Slide(MarkerSet, "Distance", 2, 80, "px", () => c.MarkerDistance, v => c.MarkerDistance = v, null, 0, true); Slide(MarkerSet, "Time on screen", 50, 1000, "ms", () => c.MarkerTime, v => c.MarkerTime = v, null, 0, true);
        Check(MarkerSet, "Glow on headshots", () => c.MarkerGlow, v => { c.MarkerGlow = v; Aim.Hit(true); });
        ShowAim();

        ColourButton Colour(string name, Func<string> get, Action<string> put) => new(name, get, x => { put(x); AimChanged(); }) { Margin = new(0, 0, 8, 0) };
        void Check(Panel to, string name, Func<bool> get, Action<bool> put, Func<bool>? when = null, double above = 6)
        {
            var b = new CheckBox { Content = name, Margin = new(0, above, 0, 4), HorizontalAlignment = HorizontalAlignment.Left }; b.Click += (_, _) => { put(b.IsChecked == true); AimChanged(); }; to.Children.Add(b); aimRows.Add(() => { b.IsChecked = get(); Dimmed(b, when?.Invoke() != false); });
        }
        void Slide(Panel to, string name, int min, int max, string unit, Func<int> get, Action<int> put, Func<bool>? when = null, double above = 6, bool marker = false)
        {
            var value = new TextBlock { Foreground = Res("Dim") }; DockPanel.SetDock(value, Dock.Right); var s = new Slider { Minimum = min, Maximum = max, TickFrequency = 1, SmallChange = max > 200 ? 10 : 1, LargeChange = max > 200 ? 50 : 5 }; AutomationProperties.SetName(s, name);
            var row = new StackPanel { Margin = new(0, above, 0, 0), Children = { new DockPanel { Children = { value, new TextBlock { Text = name } } }, s } }; to.Children.Add(row);
            s.ValueChanged += (_, _) => { if (showingAim) return; put((int)Math.Round(s.Value)); if (marker) Aim.Hit(false); AimChanged(); }; aimRows.Add(() => { s.Value = get(); value.Text = $"{get()} {unit}"; Dimmed(row, when?.Invoke() != false); });
        }
        static void Dimmed(FrameworkElement e, bool on) { e.IsEnabled = on; e.Opacity = on ? 1 : .45; }
    }
    void AimChanged() { ShowAim(); Touch(); }
    void ShowAim()
    {
        var c = set.Crosshair; showingAim = true; foreach (var r in aimRows) r(); showingAim = false;
        AimBody.IsEnabled = c.On; AimBody.Opacity = AimShapeBox.Opacity = c.On ? 1 : .45; AimShapeBox.IsEnabled = c.On; MarkerBody.IsEnabled = c.MarkerOn; MarkerBody.Opacity = c.MarkerOn ? 1 : .45; CopyAim.IsEnabled = c.On || c.MarkerOn; Aim.InvalidateVisual();
        foreach (var (v, use) in shapeTiles) { var s = c.Clone(); use(s); if (s.Outline > 1) s.Outline = 1; v.Look = s; v.Zoom = Math.Min(shapeTiles.FindIndex(t => t.View == v) >= Crosshair.Shapes.Length ? 3 : 1.6, 26.0 / Math.Max(1, Math.Max(s.Lines ? s.Gap + s.Length + s.Outline : 0, Math.Max(s.Circle ? s.CircleSize + s.CircleThickness : 0, s.Dot ? s.DotSize / 2 + s.Outline : 0)))); v.InvalidateVisual(); }
    }
    void ShowAimNote()
    {
        var other = false; try { other = game?.OtherPackHas("panorama/scripts/hudpp_crosshair.vjs_c") == true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        AimNote.Visibility = other ? Visibility.Visible : Visibility.Collapsed;
    }
    void Aim_Toggle(object s, RoutedEventArgs e) { set.Crosshair.On = AimOn.IsChecked == true; set.Crosshair.MarkerOn = MarkerOn.IsChecked == true; AimChanged(); }
    void AimPlace_Click(object s, RoutedEventArgs e) { Aim.Place = int.Parse((string)((FrameworkElement)s).Tag); Aim.InvalidateVisual(); }
    void AimHit_Click(object s, RoutedEventArgs e) => Aim.Hit(s == AimHead);
    void CopyAim_Click(object s, RoutedEventArgs e) { try { Clipboard.SetText(set.Crosshair.Commands()); Say("Copied. In Deadlock, press F7 and paste it to see the crosshair right away."); } catch (System.Runtime.InteropServices.ExternalException) { Say("Another program is using the clipboard. Try again."); } }

    /// <summary>Saves or restores the crosshair in the player's own game settings. Returns a sentence for the status line when it could not.</summary>
    internal static string SyncAim(Crosshair c, string citadel)
    {
        try { var p = PlayerSettings.Detect(); if (p == null) return c.On || c.MarkerOn ? " The crosshair was not changed, because no Steam account that played Deadlock was found." : ""; p.Apply(c, citadel); return ""; }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException) { return " The crosshair was not changed: " + e.Message; }
    }
}
