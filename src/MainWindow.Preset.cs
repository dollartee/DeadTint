using System.IO;
using System.Windows;
using DeadTint.Core;
using Microsoft.Win32;

namespace DeadTint;

public partial class MainWindow
{
    bool replaced; List<string> mods = []; Settings? offered;
    string Data => Path.GetDirectoryName(Path.GetFullPath(settingsPath ?? Settings.DefaultPath))!;

    void SharePreset_Click(object s, RoutedEventArgs e)
    {
        var d = new SaveFileDialog { Title = "Save preset", FileName = "My DeadTint setup" + Preset.Extension, Filter = $"DeadTint preset (*{Preset.Extension})|*{Preset.Extension}" }; if (d.ShowDialog(this) != true) return;
        try { var p = Preset.Capture(set, game, PlayerSettings.Detect()?.Video); Preset.Save(p, d.FileName); Say($"Saved {Path.GetFileName(d.FileName)}. Send it to a friend, who opens it with Open Preset." + (set.Skins.Any(x => x.On) ? " Skins stay out, because they belong to their makers." : "")); }
        catch (Exception x) when (x is IOException or InvalidDataException or UnauthorizedAccessException) { Say("The preset was not saved: " + x.Message); }
    }
    void OpenPreset_Click(object s, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Title = "Open preset", Filter = $"DeadTint preset (*{Preset.Extension})|*{Preset.Extension}" }; if (d.ShowDialog(this) == true) Offer(d.FileName);
    }
    /// <summary>Shows what a preset contains. Nothing changes before the button is pressed.</summary>
    public void Offer(string file)
    {
        try { offered = Preset.Open(file, Data); }
        catch (Exception x) when (x is IOException or InvalidDataException or UnauthorizedAccessException) { Say("The preset was not opened: " + x.Message); return; }
        var p = offered; var has = new List<string>(); var sounds = new[] { p.Headshot, p.Body, p.Kill }.SelectMany(h => h.Files).Distinct().Count(); var engine = p.Tweaks.Engine().Count;
        has.Add("•  Looks, tracers, map, sky and crosshair"); if (sounds > 0) has.Add(sounds == 1 ? "•  1 hit sound" : $"•  {sounds} hit sounds");
        if (engine > 0) has.Add(engine == 1 ? "•  1 engine setting" : $"•  {engine} engine settings"); if (p.Graphics.Count > 0) has.Add("•  Graphics options. Your resolution and window mode stay as they are.");
        if (p.CompLock.Count > 0) has.Add($"•  {p.CompLock.Count} mods by CompLock, downloaded from deadlockconfig.com");
        PresetTitle.Text = Path.GetFileNameWithoutExtension(file);
        PresetText.Text = string.Join("\n", has) + "\nThis replaces your current setup. DeadTint saves yours as a preset first, so you can go back." + (game == null ? "\nSet your Deadlock folder on the Game Folder page first." : "");
        PresetBox.Visibility = Visibility.Visible; NavHome.IsChecked = true; Scroller.ScrollToTop(); UsePreset.IsEnabled = game != null && !busy; UsePreset.Focus();
    }
    void CancelPreset_Click(object s, RoutedEventArgs e) { offered = null; PresetBox.Visibility = Visibility.Collapsed; }
    void UsePreset_Click(object s, RoutedEventArgs e)
    {
        if (offered == null || busy) return;
        try
        {
            var before = Path.Combine(Data, "Presets"); Directory.CreateDirectory(before); var back = Path.Combine(before, $"Before preset {DateTime.Now:yyyy-MM-dd HH-mm-ss}{Preset.Extension}");
            try { Preset.Save(Preset.Capture(set, null, PlayerSettings.Detect()?.Video), back); }
            catch (FileNotFoundException) { File.WriteAllText(Path.ChangeExtension(back, ".json"), set.ToJson()); } // a sound was deleted, so keep at least the settings
            saveTimer.Stop(); Preset.Use(offered, set).Save(settingsPath);
        }
        catch (Exception x) when (x is IOException or InvalidDataException or UnauthorizedAccessException) { Say("The preset was not used: " + x.Message); return; }
        // Every control reads its value when the window opens, so a fresh window shows the new setup.
        replaced = true; var w = new MainWindow(settingsPath) { WindowStartupLocation = WindowStartupLocation.Manual, Left = Left, Top = Top, Width = ActualWidth, Height = ActualHeight, ShowActivated = ShowActivated, ShowInTaskbar = ShowInTaskbar };
        w.Loaded += (_, _) => w.Apply_Click(w, new()); w.Show(); if (WindowState == WindowState.Maximized) w.WindowState = WindowState.Maximized; Application.Current.MainWindow = w; Close();
    }

    void ShowOwn()
    {
        var t = set.Tweaks; OwnBox.Visibility = t.Own.Count > 0 || set.CompLock.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        OwnText.Text = $"{t.Own.Count} engine settings and {set.CompLock.Count} mods from CompLock. The options above win over them.";
    }
    void ClearOwn_Click(object s, RoutedEventArgs e) { set.Tweaks.Own.Clear(); set.CompLock.Clear(); ShowOwn(); Touch(); Say("Removed. Press Apply to update Deadlock."); }

    string SyncGraphics()
    {
        var g = set.Graphics; if (g.Count == 0) return "";
        try { if (PlayerSettings.Detect() is not { } p) return " The graphics options were not changed, because no Steam account that played Deadlock was found."; Graphics.Apply(p.Video, g); set.Graphics = []; Dispatcher.Invoke(SaveNow); return ""; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return " The graphics options were not changed: " + e.Message; }
    }
    static string RestoreGraphics()
    {
        try { if (PlayerSettings.Detect() is { } p) Graphics.Restore(p.Video); return ""; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return " The graphics options were not put back: " + e.Message; }
    }
}
