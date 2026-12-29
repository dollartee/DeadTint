using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DeadTint.Core;
using Microsoft.Win32;

namespace DeadTint;

public partial class MainWindow
{
    static string SkinFolder => Path.Combine(Path.GetDirectoryName(Settings.DefaultPath)!, "Skins");
    Skin? shownSkin; int skinNumber;

    void ShowSkins()
    {
        SkinList.Children.Clear();
        if (set.Skins.Count == 0) SkinList.Children.Add(new Border { Style = (Style)FindResource("CardBox"), Child = new TextBlock { Text = "No skins yet. Drop a downloaded file anywhere on this page.", Foreground = Res("Dim"), TextWrapping = TextWrapping.Wrap } });
        foreach (var k in set.Skins)
        {
            var there = File.Exists(k.File); var who = string.Join(", ", k.Heroes.Select(id => heroes.FirstOrDefault(h => h.Id == id)?.Name ?? id[5..]));
            var on = new CheckBox { IsChecked = k.On, IsEnabled = there, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 4, 0) }; AutomationProperties.SetName(on, "Use " + k.Name); on.Click += (_, _) => Use(k, on.IsChecked == true);
            var look = new Button { Content = "Preview", IsEnabled = there && k != shownSkin, Margin = new(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(look, "Preview " + k.Name); look.Click += (_, _) => { ShowSkin(k); ShowSkins(); };
            var del = new Button { Style = (Style)FindResource("IconBtn"), Content = "\uE711", ToolTip = "Remove from DeadTint. Your download stays.", Margin = new(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(del, "Remove " + k.Name); del.Click += (_, _) => Forget(k);
            foreach (var x in new[] { del, look }) DockPanel.SetDock(x, Dock.Right); DockPanel.SetDock(on, Dock.Left);
            var note = there ? $"{who}  ·  {k.Size / 1048576.0:0.#} MB" + (k.LeftOut > 0 ? $"  ·  {k.LeftOut} files left out that a skin does not need" : "") : "The file is gone. Add the skin again.";
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = k.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = k.Name }, new TextBlock { Text = note, Style = (Style)FindResource("Hint"), TextWrapping = TextWrapping.Wrap } } };
            SkinList.Children.Add(new Border { Style = (Style)FindResource("CardBox"), Margin = new(0, 0, 0, 8), Padding = new(16, 12, 12, 12), Child = new DockPanel { Children = { on, del, look, text } } });
        }
        if (shownSkin == null || !set.Skins.Contains(shownSkin)) ShowSkin(set.Skins.FirstOrDefault(k => k.On && File.Exists(k.File)) ?? set.Skins.FirstOrDefault(k => File.Exists(k.File)));
    }

    /// <summary>Two skins that change the same files cannot both be worn, so the newer choice wins.</summary>
    void Use(Skin k, bool on)
    {
        k.On = on; var off = on ? set.Skins.Where(o => o != k && o.On && o.Shares(k) > 0).ToList() : []; foreach (var o in off) o.On = false;
        Say(off.Count > 0 ? $"{k.Name} is on. {string.Join(", ", off.Select(o => o.Name))} changes the same hero and was switched off." : $"{k.Name} is {(on ? "on" : "off")}. Press Apply to use it in the game."); if (on) shownSkin = null; ShowSkins(); if (on) ShowSkin(k); SkinsChanged();
    }
    void Forget(Skin k)
    {
        if (MessageBox.Show(this, $"Remove {k.Name} from DeadTint? The file you downloaded stays where it is.", "Remove skin", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        set.Skins.Remove(k); try { if (Path.GetFullPath(k.File).StartsWith(Path.GetFullPath(SkinFolder), StringComparison.OrdinalIgnoreCase)) File.Delete(k.File); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        ShowSkins(); SkinsChanged();
    }
    void SkinsChanged() { Touch(); ShowLook(sweep: false); LoadHero(); }

    async void ShowSkin(Skin? k)
    {
        shownSkin = k; var n = ++skinNumber; SkinName.Text = k?.Name ?? ""; SkinView.Show(null); if (k == null || game == null) { SkinNote.Text = "Your skin appears here in 3D."; return; }
        var h = heroes.FirstOrDefault(x => k.Heroes.Contains(x.Id)); if (h == null) { SkinNote.Text = "No preview for this skin."; return; }
        SkinNote.Text = "Loading…"; SkinView.Label = $"3D preview of {k.Name}. Arrow keys turn it, plus and minus zoom."; var folder = game.Citadel;
        try { var m = await Task.Run(() => { using var b = new PackBuilder(folder, null, [k.File]); return b.LoadMesh(h); }); if (n == skinNumber) { SkinNote.Text = ""; SkinView.Show(m); } }
        catch (Exception e) { if (n == skinNumber) SkinNote.Text = "No preview for this skin: " + e.Message; }
    }

    async Task AddSkins(string[] files)
    {
        if (!AddSkin.IsEnabled) return; if (heroes.Count == 0) { Say("Choose your Deadlock folder first."); return; }
        AddSkin.IsEnabled = false; var all = heroes; var said = new List<string>(); Skin? first = null;
        foreach (var f in files)
        {
            Say($"Adding {Path.GetFileName(f)}…");
            try
            {
                var made = await Task.Run(() => Skin.Import(f, SkinFolder, all));
                foreach (var m in made) set.Skins.RemoveAll(o => string.Equals(o.File, m.File, StringComparison.OrdinalIgnoreCase)); set.Skins.InsertRange(0, made); first ??= made[0];
                said.Add(made.Count == 1 ? $"Added {made[0].Name}." : $"{Path.GetFileName(f)} has {made.Count} versions. The first one is on, choose the one you like.");
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { said.Add($"{Path.GetFileName(f)}: {e.Message}"); }
        }
        AddSkin.IsEnabled = true; if (first != null) Use(first, true); else ShowSkins(); Say(string.Join(" ", said) + (first != null ? " Press Apply to use it in the game." : ""));
    }
    async void AddSkin_Click(object s, RoutedEventArgs e) { var d = new OpenFileDialog { Title = "Add a skin", Multiselect = true, Filter = "Deadlock skins|*.zip;*.rar;*.7z;*.vpk" }; if (d.ShowDialog(this) == true) await AddSkins(d.FileNames); }
    void Skins_DragOver(object s, DragEventArgs e) { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }
    async void Skins_Drop(object s, DragEventArgs e) { if (e.Data.GetData(DataFormats.FileDrop) is string[] f) await AddSkins(f); }
    void SkinColours_Click(object s, RoutedEventArgs e) { set.KeepSkinColours = SkinColours.IsChecked == true; SkinsChanged(); }
    void Banana_Click(object s, RoutedEventArgs e) { try { Process.Start(new ProcessStartInfo("https://gamebanana.com/mods/cats/33295") { UseShellExecute = true }); } catch (Exception x) { Say("Could not open the browser: " + x.Message); } }
}
