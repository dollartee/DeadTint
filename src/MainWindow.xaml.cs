using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeadTint.Core;
using Microsoft.Win32;
using NAudio.Wave;

namespace DeadTint;

public partial class MainWindow : Window
{
    readonly string? settingsPath; readonly Settings set; GameInstall? game; List<Hero> heroes = [];
    readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    bool loading = true, busy; WaveOut? player; int page;
    static readonly string[] QuickColours = ["#FF0000", "#FF6A00", "#FFD400", "#00FF00", "#00FFC8", "#00A2FF", "#4040FF", "#B026FF", "#FF1FA8", "#FFFFFF"];

    public MainWindow(string? path)
    {
        settingsPath = path; set = Settings.Load(path);
        InitializeComponent();
        SourceInitialized += (_, _) => { if (ShowActivated && Glass.Enable(this)) Base.Opacity = .8; };
        StateChanged += (_, _) => { var max = WindowState == WindowState.Maximized; Root.Margin = new(max ? 7 : 0); MaxBtn.Content = max ? "\uE923" : "\uE922"; AutomationProperties.SetName(MaxBtn, max ? "Restore" : "Maximise"); };
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); SaveNow(); };
        Activated += (_, _) => { if (!loading) ShowRestart(); };
        Closing += (_, _) => { if (!replaced) SaveNow(); player?.Dispose(); };
        SourceInitialized += (_, _) => View3D.Offscreen = !ShowActivated; // the layout check draws without a visible window
        View3D.SkinChanged += () => ShowFlow(); View3D.Failed += Say;
        HeroPicker.Changed += c => Edit(l => l.Colour = c.Hex, From.Picker); TracerPicker.Changed += c => SetTracer(c.Hex, From.Picker);
        foreach (var c in QuickColours) { Quick.Children.Add(SwatchButton(c, () => Edit(l => l.Colour = c))); TracerQuick.Children.Add(SwatchButton(c, () => SetTracer(c))); }
        HeroOn.IsChecked = set.RecolourHeroes; SkyOn.IsChecked = set.ReplaceSky; CloudsOn.IsChecked = set.HideClouds; Gun.Value = set.GunVolume; TracerOn.IsChecked = set.RecolourTracers; FlashOn.IsChecked = set.RecolourMuzzle; EnemyOn.IsChecked = set.EnemiesOnly; SolidOn.IsChecked = set.TracerSolid; SizeSlider.Value = set.TracerSize;
        Hits.Children.Add(HitCard("Headshot", set.Headshot)); Hits.Children.Add(HitCard("Body Shot", set.Body)); Hits.Children.Add(HitCard("Kills and Last Hits", set.Kill));
        LoadLibrary();
        CustomRow.Children.Add(new ColourButton("Walls", () => set.CustomWall, c => { set.CustomWall = c; ShowMap(); Touch(); }) { Margin = new(0, 0, 8, 0) }); CustomRow.Children.Add(new ColourButton("Ground", () => set.CustomGround, c => { set.CustomGround = c; ShowMap(); Touch(); }));
        SkyButtons.Children.Add(new ColourButton("Sky", () => set.SkyColour, c => { set.SkyColour = c; ShowMap(); Touch(); }) { Margin = new(0, 0, 8, 0) }); var black = new Button { Content = "Pitch Black" }; black.Click += (_, _) => { set.SkyColour = "#000000"; ShowMap(); Touch(); }; SkyButtons.Children.Add(black);
        BuildSpeed(); BuildAim(); SkinView.Offscreen = !ShowActivated; SkinView.Wear(new Look { Texture = Look.True }, false); SkinColours.IsChecked = set.KeepSkinColours;
        UseGame(GameInstall.Normalise(set.GameFolder) ?? GameInstall.Detect());
        loading = false;
        ShowSaved(); ShowMap(); ShowLook(); ShowGun(); ShowTracer(); NavHome.IsChecked = true;
    }

    // ---------- shared ----------
    void Touch() { if (loading) return; ShowLights(); saveTimer.Stop(); saveTimer.Start(); }
    void SaveNow() { try { set.Save(settingsPath); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("Could not save your settings: " + e.Message); } }
    void Say(string text) => Status.Text = text;
    internal static Brush Fill(string hex) { var c = Rgb.Parse(hex); var b = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B)); b.Freeze(); return b; }
    Brush Res(string key) => (Brush)FindResource(key);
    void ShowLights()
    {
        var l = Now; Rgb grey = new(120, 128, 160), sky = Rgb.Parse(set.SkyColour), tracer = Rgb.Parse(set.TracerColour); static bool Dark(Rgb c) => c.R + c.G + c.B < 90;
        var main = set.RecolourHeroes ? l.Main : grey; var second = set.RecolourHeroes && l.Glow > 0 ? l.Glowing : set.RecolourTracers ? tracer : set.ReplaceSky && !Dark(sky) ? sky : main;
        Lights.Set(Dark(main) ? grey : main, second, set.RecolourTracers ? tracer : main);
    }
    void Min_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Max_Click(object s, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void Close_Click(object s, RoutedEventArgs e) => Close();

    Button SwatchButton(string hex, Action click)
    {
        var b = new Button { Width = 24, Height = 24, Padding = new(0), Margin = new(0, 0, 4, 6), Background = Fill(hex), ToolTip = hex };
        AutomationProperties.SetName(b, hex); b.Click += (_, _) => click(); return b;
    }

    void Nav_Checked(object sender, RoutedEventArgs e)
    {
        (RadioButton Nav, FrameworkElement Page)[] all = [(NavHome, PageHome), (NavHeroes, PageHeroes), (NavSkins, PageSkins), (NavTracers, PageTracers), (NavAim, PageAim), (NavMap, PageMap), (NavSound, PageSound), (NavSpeed, PageSpeed), (NavFolder, PageFolder)];
        var to = Array.FindIndex(all, a => a.Nav == sender); foreach (var (_, p) in all) p.Visibility = p == all[to].Page ? Visibility.Visible : Visibility.Collapsed;
        Scroller.Visibility = sender == NavHeroes ? Visibility.Collapsed : Visibility.Visible; Scroller.ScrollToTop();
        PillMove.BeginAnimation(TranslateTransform.YProperty, Motion.To(to * 42, 260)); if (to != page) Motion.Arrive(all[to].Page, Math.Sign(to - page)); page = to;
        if (sender == NavHome) ShowHome(); if (sender == NavFolder) ShowFolder(); if (sender == NavTracers) ShowTracer(); if (sender == NavSound) LoadLibrary(); if (sender == NavSpeed) ShowSpeed(); if (sender == NavAim) ShowAimNote(); if (sender == NavSkins) ShowSkins(); ShowLights();
    }

    // ---------- game folder ----------
    void UseGame(string? citadel)
    {
        game = citadel == null ? null : new(citadel); set.GameFolder = citadel; heroes = [];
        if (citadel != null) try { using var b = new PackBuilder(citadel); heroes = b.Heroes(); } catch (Exception e) { Say("Could not read the hero list: " + e.Message); }
        ShowHeroList(); ShowFolder(); Touch(); LoadHero();
    }
    void ShowFolder()
    {
        FolderState.Text = game == null ? "Deadlock not found" : "Deadlock found";
        FolderPath.Text = game?.Addons ?? "Deadlock was not found. Browse to its folder, usually steamapps\\common\\Deadlock.";
        OpenBtn.IsEnabled = game != null; ApplyBtn.IsEnabled = SaveBtn.IsEnabled = CheckBtn.IsEnabled = game != null && !busy; UsePreset.IsEnabled = game != null && !busy; OpenPresetBtn.IsEnabled = SavePresetBtn.IsEnabled = !busy;
        try { GameInfoText.Text = game == null ? "Unknown until Deadlock is found." : game.PackEnabled ? "On. DeadTint loads before other packs." : "Off. Apply will switch it on."; }
        catch (IOException e) { GameInfoText.Text = "Could not read gameinfo.gi: " + e.Message; }
    }
    void Browse_Click(object s, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = "Choose your Deadlock folder" }; if (d.ShowDialog(this) != true) return;
        if (GameInstall.Normalise(d.FolderName) is { } p) { UseGame(p); Say("Deadlock folder set."); } else Say("That folder is not Deadlock. Choose the one that contains the game folder.");
    }
    void Detect_Click(object s, RoutedEventArgs e) { var p = GameInstall.Detect(); if (p != null) UseGame(p); Say(p != null ? "Deadlock found." : "Deadlock was not found in your Steam libraries."); }
    void Open_Click(object s, RoutedEventArgs e) { var p = Directory.Exists(game!.Addons) ? game.Addons : game.Citadel; Process.Start(new ProcessStartInfo("explorer.exe", $"\"{p}\"")); }

    // ---------- home ----------
    static string Describe(Look l) => $"{l.Colour.ToUpperInvariant()}, {SurfaceName(l.Texture).ToLowerInvariant()}{(l.Glow > 0 ? $", {l.Glow}% glow" : "")}";
    void ShowHome()
    {
        Summary.Children.Clear(); Summary.RowDefinitions.Clear();
        static string Hit(string n, HitSound h) => h.Files.Count == 0 ? "" : h.Files.Count == 1 ? $"{n}: {Path.GetFileName(h.Files[0])} ({h.Volume}%)" : $"{n}: {h.Files.Count} sounds ({h.Volume}%)";
        var own = set.HeroLooks.Count(p => heroes.Any(h => h.Id == p.Key));
        Row("Heroes", !set.RecolourHeroes ? "Original" : Describe(set.Look) + (set.EnemiesOnly ? ", enemies only" : "") + (own == 0 ? "" : $" (+{own} with their own look)"), set.RecolourHeroes ? set.Look.Colour : null);
        Row("Tracers", set.RecolourTracers ? $"{set.TracerColour.ToUpperInvariant()}, {set.TracerSize}% size" + (set.RecolourMuzzle ? ", with flashes and impacts" : "") : "Original", set.RecolourTracers ? set.TracerColour : null);
        var worn = set.Skins.Where(x => x.On).ToList(); Row("Skins", worn.Count switch { 0 => "None", 1 => worn[0].Name, var n => $"{n} skins" });
        Row("Crosshair", (set.Crosshair.On, set.Crosshair.MarkerOn) switch { (true, var m) => set.Crosshair.Colour.ToUpperInvariant() + (m ? ", own hit marker" : ""), (_, true) => "Own hit marker", _ => "Original" }, set.Crosshair.On ? set.Crosshair.Colour : null);
        Row("Map", set.MapTheme == "Off" ? "Original" : set.MapTheme);
        Row("Sky", !set.ReplaceSky ? "Original" : Rgb.Parse(set.SkyColour, "#000000") == default ? "Pitch black" : set.SkyColour.ToUpperInvariant());
        var hits = new[] { Hit("Headshot", set.Headshot), Hit("Body", set.Body), Hit("Kill", set.Kill) }.Where(x => x != "").ToArray();
        Row("Hit sounds", hits.Length == 0 ? "Original" : string.Join("\n", hits));
        Row("Gun volume", set.GunVolume == 0 ? "Silent" : $"{set.GunVolume}%");
        var on = speedRows.Count(r => r.Get()); Row("Performance", (on, set.Tweaks.ViewRatio > Tweaks.Stock) switch { (0, false) => "Original", (0, true) => View(), (_, false) => Count(), _ => $"{View()}, {Count()}" });
        string View() => $"{Tweaks.Degrees(set.Tweaks.ViewRatio):0}° view"; string Count() => on == 1 ? "1 option on" : $"{on} options on";
        if (set.CompLock.Count > 0 || set.Tweaks.Own.Count > 0) Row("CompLock", $"{set.CompLock.Count} mods, {set.Tweaks.Own.Count} engine settings from a preset");
        string state; string? mine = null;
        try { mine = game?.Installed(); state = mine == null ? "Not installed" : game!.IsActive() ? "Installed" : "Installed, but not switched on"; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { state = e.Message; }
        Row("In Deadlock", state); RemoveBtn.IsEnabled = mine != null && !busy; ShowRestart();

        void Row(string k, string v, string? swatch = null)
        {
            var i = Summary.RowDefinitions.Count; Summary.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var a = new TextBlock { Text = k, Foreground = Res("Dim"), Margin = new(0, 4, 0, 4) };
            var p = new DockPanel { Margin = new(0, 4, 0, 4) };
            if (swatch != null) p.Children.Add(new Border { Width = 18, Height = 14, CornerRadius = new(4), Background = Fill(swatch), Margin = new(0, 1, 9, 0), VerticalAlignment = VerticalAlignment.Top });
            p.Children.Add(new TextBlock { Text = v, TextWrapping = TextWrapping.Wrap });
            Grid.SetRow(a, i); Grid.SetRow(p, i); Grid.SetColumn(p, 1); Summary.Children.Add(a); Summary.Children.Add(p);
        }
    }

    (string Title, string Text)? problem; // the last failure, kept on screen until the next action
    void Banner(string? title, string text = "") { if (title != null && RestartBox.Visibility != Visibility.Visible) Motion.Arrive(RestartBox, -1); RestartBox.Visibility = title == null ? Visibility.Collapsed : Visibility.Visible; BannerTitle.Text = title; BannerText.Text = text; }
    void ShowRestart()
    {
        if (busy) return;
        try
        {
            if (problem is { } p) Banner(p.Title, p.Text);
            else if (game?.Installed() is not null && !game.IsActive()) Banner("Your pack is not switched on", "Press Apply to finish installing it.");
            else if (game?.NeedsRestart() == true) Banner("Restart Deadlock to see your pack", "The game only loads packs when it starts, so close it fully and open it again.");
            else Banner(null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    async Task Work(string start, Func<PackBuilder, string> job, bool build = true, bool layered = true, bool needsClosed = false)
    {
        if (busy || game == null) return;
        busy = true; problem = null; Banner(null); ShowFolder(); RemoveBtn.IsEnabled = false; SaveNow();
        if (needsClosed) while (GameInstall.Running()) { NavHome.IsChecked = true; Banner("Close Deadlock to continue", "The game locks its files while it is open. DeadTint is waiting and will finish by itself once you close it."); Say("Waiting for Deadlock to close…"); await Task.Delay(1000); }
        Banner(null); Say(start);
        var snapshot = System.Text.Json.JsonSerializer.Deserialize<Settings>(set.ToJson())!; var folder = game.Citadel; var progress = new Progress<string>(Say);
        string result;
        try { result = await Task.Run(() => { mods = build && layered ? CompLock.Get(snapshot.CompLock, game.Addons, progress) : []; using var b = new PackBuilder(folder, build && layered ? mods.Concat(game.OtherPacks()) : null, build && layered ? Skin.Active(snapshot) : null); if (build) b.Build(snapshot, progress); var r = job(b); return b.Warnings.Count == 0 ? r : r + " " + string.Join(" ", b.Warnings); }); }
        catch (UnauthorizedAccessException) { result = "Windows blocked writing to the Deadlock folder. Try running DeadTint as administrator."; problem = ("That did not work", result); }
        catch (Exception e) { result = e.Message; problem = ("That did not work", result); }
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background); // let queued progress text land first
        busy = false; ShowFolder(); ShowHome(); Say(result); if (problem != null) NavHome.IsChecked = true; // the explanation is there
    }

    async void Apply_Click(object s, RoutedEventArgs e) => await Work("Building your pack…", b =>
    {
        game!.Install(b, set.Tweaks.Engine(), mods); var others = game.Conflicts(b.Files.Keys);
        Dispatcher.Invoke(() => ShowConflicts(others));
        return "Installed and switched on. Start Deadlock to see it." + SyncAim(set.Crosshair, game.Citadel) + SyncGraphics();
    }, needsClosed: true);
    async void SaveAs_Click(object s, RoutedEventArgs e)
    {
        var d = new SaveFileDialog { Title = "Save pack", FileName = "pak01_dir.vpk", Filter = "Valve pack (*.vpk)|*.vpk" }; if (d.ShowDialog(this) != true) return;
        await Work("Building your pack…", b => { b.Write(d.FileName); return $"Saved {Path.GetFileName(d.FileName)}." + (set.Tweaks.Engine().Count > 0 ? " Field of view and engine settings are not part of a pack file, only Apply sets them." : "") + (set.Crosshair.On ? " The crosshair is not part of it either." : "") + (set.Skins.Any(x => x.On) ? " Skins stay out, because they belong to their makers." : ""); }, layered: false);
    }
    async void Remove_Click(object s, RoutedEventArgs e) => await Work("Removing…", _ => (game!.Remove() ? "Removed. Restart Deadlock if it is open." : "No DeadTint pack is installed.") + SyncAim(new(), game.Citadel) + RestoreGraphics(), build: false, needsClosed: true);
    async void Check_Click(object s, RoutedEventArgs e) => await Work("Checking other packs…", b => { var o = game!.Conflicts(b.Files.Keys); Dispatcher.Invoke(() => ShowConflicts(o)); return "Addon check finished."; });
    void ShowConflicts(List<(string Pack, int Files)> l) => ConflictText.Text = l.Count == 0 ? "No other addon packs change the same files."
        : "These packs change some of the same files. DeadTint goes first and keeps their changes where it can:\n" + string.Join("\n", l.Select(x => x.Files == 0 ? $"•  {x.Pack}" : $"•  {x.Pack}: {x.Files} shared files")) + "\nIf you change these packs, press Apply again.";
    void Start_Click(object s, RoutedEventArgs e) { if (GameInstall.Running()) { Say("Deadlock is already open. Close it first, then start it again."); return; } try { Process.Start(new ProcessStartInfo("steam://rungameid/1422450") { UseShellExecute = true }); Say("Starting Deadlock through Steam…"); } catch (Exception x) { Say("Could not start Steam: " + x.Message); } }

    // ---------- heroes ----------
    enum From { Click, Picker, Text, Slider }
    string? HeroId => (HeroList.SelectedItem as ListBoxItem)?.Tag as string;
    Look Now => HeroId is { } id && set.HeroLooks.TryGetValue(id, out var l) ? l : set.Look;
    static string SurfaceName(string t) => t switch { Look.Original => "Original detail", Look.Image => "Your picture", _ => t };

    void ShowHeroList()
    {
        var keep = HeroId; HeroList.Items.Clear(); Add(null, "All Heroes"); foreach (var h in heroes) Add(h.Id, h.Name);
        HeroList.SelectedItem = HeroList.Items.Cast<ListBoxItem>().FirstOrDefault(i => (string?)i.Tag == keep) ?? HeroList.Items[0]; ShowDots();
        void Add(string? id, string name)
        {
            var p = new DockPanel(); var dot = new Border { Width = 12, Height = 12, CornerRadius = new(6), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(dot, Dock.Right); p.Children.Add(dot); p.Children.Add(new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = id == null ? FontWeights.SemiBold : FontWeights.Normal });
            var item = new ListBoxItem { Tag = id, Content = p }; AutomationProperties.SetName(item, name); HeroList.Items.Add(item);
        }
    }
    void ShowDots() // only heroes with their own look get a dot
    {
        foreach (ListBoxItem i in HeroList.Items) { var own = i.Tag is not string id ? set.Look : set.HeroLooks.GetValueOrDefault(id); ((Border)((DockPanel)i.Content).Children[0]).Background = own == null ? Brushes.Transparent : Fill(own.Colour); }
    }

    bool OwnSkin(Hero? h) => h != null && set.KeepSkinColours && set.Skins.Any(k => k.On && k.Heroes.Contains(h.Id));
    /// <summary>"All Heroes" needs someone to wear the look, and not a hero whose skin hides it.</summary>
    Hero? Model => heroes.FirstOrDefault(x => x.Id == HeroId) ?? heroes.FirstOrDefault(x => x.Id == "hero_viper" && !OwnSkin(x)) ?? heroes.FirstOrDefault(x => !OwnSkin(x)) ?? heroes.FirstOrDefault();
    int loadNumber;
    async void LoadHero()
    {
        var h = Model; var n = ++loadNumber;
        if (h == null || game == null) { View3D.Show(null); StageNote.Text = "Choose your Deadlock folder to see the 3D preview."; return; }
        StageNote.Text = ""; View3D.Label = $"3D preview of {h.Name}. Arrow keys turn it, plus and minus zoom."; var folder = game.Citadel; var worn = Skin.Active(set); var slow = Task.Delay(500);
        var work = Task.Run(() => { using var b = new PackBuilder(folder, null, worn); return b.LoadMesh(h); });
        if (await Task.WhenAny(work, slow) == slow && n == loadNumber) { View3D.Show(null); StageNote.Text = $"Loading {h.Name}…"; }
        try { var m = await work; if (n == loadNumber) { StageNote.Text = ""; View3D.Show(m); } }
        catch (Exception e) { if (n == loadNumber) { View3D.Show(null); StageNote.Text = $"No preview for {h.Name}: {e.Message}"; } }
    }
    void Hero_Selected(object s, SelectionChangedEventArgs e) { if (loading || HeroList.SelectedItem == null) return; ShowLook(sweep: false); LoadHero(); ShowLights(); }

    /// <summary>Changes the look being edited. The first change to a single hero gives them their own copy.</summary>
    void Edit(Action<Look> change, From from = From.Click)
    {
        if (loading) return; if (HeroId is { } id && !set.HeroLooks.ContainsKey(id)) set.HeroLooks[id] = set.Look.Clone();
        change(Now); ShowLook(from, from is From.Click or From.Text); Touch();
    }
    Look? tilesFor;
    void ShowLook(From from = From.Click, bool sweep = true)
    {
        var l = Now; var was = loading; loading = true;
        if (from != From.Picker) HeroPicker.Set(l.Main); if (from != From.Text) HeroHex.Text = l.Colour.ToUpperInvariant(); if (from != From.Slider) GlowSlider.Value = l.Glow;
        FlowOn.IsChecked = l.Flow; GlowPattern.IsEnabled = l.IsPattern; GlowAll.IsChecked = l.Area == Look.GlowAll; GlowEdges.IsChecked = l.Area == Look.GlowEdges; GlowPattern.IsChecked = l.Area == Look.GlowPattern; loading = was;
        GlowText.Text = l.Glow == 0 ? "Off" : $"{l.Glow}%"; GlowBody.IsEnabled = l.Glow > 0; GlowBody.Opacity = l.Glow > 0 ? 1 : .45;
        var hero = heroes.FirstOrDefault(h => h.Id == HeroId); var own = hero != null && set.HeroLooks.ContainsKey(hero.Id);
        Editing.Text = hero?.Name ?? "All Heroes"; EditingNote.Text = OwnSkin(hero) ? "Wears a skin with its own colours" : hero == null ? $"Shown on {Model?.Name ?? "Vyper"}" : own ? "Has their own look" : "Wears the All Heroes look"; ClearHero.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
        LookBody.IsEnabled = set.RecolourHeroes; LookBody.Opacity = set.RecolourHeroes ? 1 : .45; ShowDots();
        if (from is not (From.Picker or From.Slider) || tilesFor?.Texture != l.Texture) ShowSurfaces(l); else tilesLater.Restart();
        if (l.Texture == Look.Image && !File.Exists(l.ImageFile)) { l = l.Clone(); l.Texture = Look.Solid; } // until a picture is chosen
        View3D.Wear(OwnSkin(Model) ? new Look { Texture = Look.True } : set.RecolourHeroes ? l : new Look { Colour = "#B9BAC4", Texture = Look.Original }, sweep);
    }
    readonly Later tilesLater = new(250);
    sealed class Later { readonly DispatcherTimer t; public Action? Do; public Later(int ms) { t = new() { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { t.Stop(); Do?.Invoke(); }; } public void Restart() { t.Stop(); t.Start(); } }

    void ShowSurfaces(Look l)
    {
        tilesFor = l.Clone(); tilesLater.Do = () => ShowSurfaces(Now); var focused = Surfaces.IsKeyboardFocusWithin; Surfaces.Children.Clear(); SurfaceRow.Children.Clear();
        foreach (var t in Look.Textures)
        {
            var on = l.Texture == t; var tile = new Border { Width = 62, Height = 44, CornerRadius = new(8), Background = Swatch(t, l) };
            if (t == Look.Image && !File.Exists(l.ImageFile)) tile.Child = new TextBlock { Text = "\uE8B9", FontFamily = (FontFamily)FindResource("Icons"), FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var name = t switch { Look.Original => "Detail", Look.Image => "Picture", _ => t };
            var b = new Button { Padding = new(3), BorderThickness = new(2), BorderBrush = on ? Brushes.White : Brushes.Transparent, Background = Brushes.Transparent, Content = tile, ToolTip = t == Look.Original ? "Keep the original texture and tint it" : null };
            AutomationProperties.SetName(b, name + (on ? ", selected" : "")); b.Click += (_, _) => { if (t == Look.Image && !File.Exists(Now.ImageFile) && !ChoosePicture()) return; Edit(x => { x.Texture = t; if (t is "Lava" or "Galaxy" && x.GlowArea == Look.GlowAll) x.GlowArea = Look.GlowPattern; }); }; // a glow on the whole body would hide these two if (on && focused) b.Loaded += (_, _) => b.Focus();
            Surfaces.Children.Add(new StackPanel { Margin = new(0, 0, 21, 8), Children = { b, new TextBlock { Text = name, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 3, 0, 0), Foreground = on ? Res("Fg") : Res("Dim"), FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal } } });
        }
        if (l.IsPattern) SurfaceRow.Children.Add(new ColourButton("Second colour", () => Now.Second, c => Edit(x => x.Second = c, From.Slider)));
        if (l.Texture == Look.Image) { var b = new Button { Content = "Choose Another Picture…" }; b.Click += (_, _) => ChoosePicture(); SurfaceRow.Children.Add(b); }
        GlowRow.Children.Clear(); GlowRow.Children.Add(new ColourButton("Glow", () => Now.GlowColour ?? Now.Colour, c => Edit(x => x.GlowColour = c, From.Slider)) { Margin = new(0, 0, 8, 0) });
        if (l.GlowColour != null) { var b = new Button { Content = "Match Hero" }; b.Click += (_, _) => Edit(x => x.GlowColour = null); GlowRow.Children.Add(b); }
    }
    Brush Swatch(string t, Look l)
    {
        if (t == Look.Solid) return Fill(l.Colour);
        if (t == Look.Original) { var c = l.Main; Color K(double k) => Color.FromRgb((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k)); return new LinearGradientBrush([new(K(.35), 0), new(K(1), .45), new(K(.6), .55), new(K(.9), 1)], 35); }
        if (t == Look.Image && !File.Exists(l.ImageFile)) return Res("Ctl");
        try
        {
            const int w = 124, h = 88; var px = new int[w * h]; SkiaSharp.SKColor[]? pic = t == Look.Image ? Patterns.FromFile(l.ImageFile) : null; Rgb a = l.Main, b = Rgb.Parse(l.Second);
            for (var y = 0; y < h; y++) for (var x = 0; x < w; x++)
                if (pic != null) { var c = pic[y * 512 / w * 512 + x * 512 / w]; px[y * w + x] = c.Red << 16 | c.Green << 8 | c.Blue; }
                else { var v = Patterns.Value(t, x / 380f, y / 380f); int L(byte p, byte q) => (int)(p + (q - p) * v); px[y * w + x] = L(b.R, a.R) << 16 | L(b.G, a.G) << 8 | L(b.B, a.B); }
            var i = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4); i.Freeze(); return new ImageBrush(i) { Stretch = Stretch.UniformToFill };
        }
        catch (Exception) { return Res("Ctl"); }
    }
    bool ChoosePicture()
    {
        var d = new OpenFileDialog { Title = "Choose a picture", Filter = "Pictures (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp" }; if (d.ShowDialog(this) != true) return false;
        try { Patterns.FromFile(d.FileName); } catch (Exception e) { Say(e.Message); return false; }
        Edit(l => { l.ImageFile = d.FileName; l.Texture = Look.Image; }); return true;
    }
    void HeroHex_Changed(object s, TextChangedEventArgs e) { if (!loading && Rgb.TryParse(HeroHex.Text, out var c)) Edit(l => l.Colour = c.Hex, From.Text); }
    void Random_Click(object s, RoutedEventArgs e) { var c = Picker.ToColour(Random.Shared.NextDouble() * 360, .65 + Random.Shared.NextDouble() * .35, .8 + Random.Shared.NextDouble() * .2); Edit(l => l.Colour = new Rgb(c.R, c.G, c.B).Hex); }
    void ClearHero_Click(object s, RoutedEventArgs e) { if (HeroId is { } id) set.HeroLooks.Remove(id); ShowLook(); Touch(); }
    void HeroOn_Click(object s, RoutedEventArgs e) { set.RecolourHeroes = HeroOn.IsChecked == true; ShowLook(); Touch(); }
    void EnemyOn_Click(object s, RoutedEventArgs e) { set.EnemiesOnly = EnemyOn.IsChecked == true; Touch(); }
    void Glow_Changed(object s, RoutedPropertyChangedEventArgs<double> e) { if (!loading) Edit(l => l.Glow = (int)GlowSlider.Value, From.Slider); }
    void GlowArea_Click(object s, RoutedEventArgs e) => Edit(l => l.GlowArea = s == GlowEdges ? Look.GlowEdges : s == GlowPattern ? Look.GlowPattern : Look.GlowAll);
    void FlowOn_Click(object s, RoutedEventArgs e) => Edit(l => l.Flow = FlowOn.IsChecked == true);
    void ResetView_Click(object s, RoutedEventArgs e) => View3D.Reset();
    void Flow_Click(object s, RoutedEventArgs e) { View3D.Playing = !View3D.Playing; ShowFlow(); }
    void ShowFlow()
    {
        FlowBtn.Visibility = View3D.HasFlow && Motion.On ? Visibility.Visible : Visibility.Collapsed; FlowBtn.Content = View3D.Playing ? "\uE769" : "\uE768"; var n = View3D.Playing ? "Pause the glow" : "Play the glow"; FlowBtn.ToolTip = n; AutomationProperties.SetName(FlowBtn, n);
    }
    void SavePreset_Click(object s, RoutedEventArgs e) { var n = PresetName.Text.Trim(); if (n == "") { Say("Type a name for this look first."); PresetName.Focus(); return; } set.SavedLooks[n] = Now.Clone(); PresetName.Clear(); ShowSaved(); Touch(); Say($"Saved {n}."); }
    void ShowSaved()
    {
        Saved.Children.Clear();
        if (set.SavedLooks.Count == 0) Saved.Children.Add(new TextBlock { Text = "Type a name above to keep the current look for later.", Style = (Style)FindResource("Hint") });
        foreach (var (n, look) in set.SavedLooks)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 0, 8, 8) }; var inner = new StackPanel { Orientation = Orientation.Horizontal, Children = { new Border { Width = 20, Height = 20, CornerRadius = new(5), Background = Swatch(look.Texture, look), Margin = new(0, 0, 8, 0) }, new TextBlock { Text = n, MaxWidth = 150, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center } } };
            var use = new Button { Padding = new(8, 6, 12, 6), Content = inner }; AutomationProperties.SetName(use, "Use " + n); use.Click += (_, _) => Edit(l => Copy(look, l));
            var del = new Button { Style = (Style)FindResource("IconBtn"), Content = "\uE74D", Margin = new(3, 0, 0, 0), ToolTip = "Delete " + n }; AutomationProperties.SetName(del, "Delete " + n);
            del.Click += (_, _) => { if (del.Tag == null) { del.Tag = 1; del.Content = "\uE73E"; del.ToolTip = "Press again to delete " + n; AutomationProperties.SetName(del, "Confirm deleting " + n); Say($"Press again to delete {n}."); return; } set.SavedLooks.Remove(n); ShowSaved(); Touch(); Say($"Deleted {n}."); };
            row.Children.Add(use); row.Children.Add(del); Saved.Children.Add(row);
        }
        static void Copy(Look a, Look b) { b.Colour = a.Colour; b.Texture = a.Texture; b.Second = a.Second; b.ImageFile = a.ImageFile; b.Glow = a.Glow; b.GlowArea = a.GlowArea; b.GlowColour = a.GlowColour; b.Flow = a.Flow; }
    }

    // ---------- tracers ----------
    void SetTracer(string hex, From from = From.Click) { set.TracerColour = Rgb.Parse(hex).Hex; ShowTracer(from); Touch(); }
    void TracerHex_Changed(object s, TextChangedEventArgs e) { if (!loading && Rgb.TryParse(TracerHex.Text, out var c)) SetTracer(c.Hex, From.Text); }
    void Tracer_Toggle(object s, RoutedEventArgs e) { set.RecolourTracers = TracerOn.IsChecked == true; set.RecolourMuzzle = FlashOn.IsChecked == true; set.TracerSolid = SolidOn.IsChecked == true; ShowTracer(); Touch(); }
    void Size_Changed(object s, RoutedPropertyChangedEventArgs<double> e) { if (loading) return; set.TracerSize = (int)Math.Round(SizeSlider.Value / 10) * 10; ShowTracer(From.Picker); Touch(); }
    void Fire_Click(object s, RoutedEventArgs e) => Lane.Fire();
    void ShowTracer(From from = From.Click)
    {
        var c = Rgb.Parse(set.TracerColour); var was = loading; loading = true; if (from != From.Picker) TracerPicker.Set(c); if (from != From.Text) TracerHex.Text = c.Hex; loading = was;
        TracerBody.IsEnabled = set.RecolourTracers; TracerBody.Opacity = set.RecolourTracers ? 1 : .45; Lane.Tint = Color.FromRgb(c.R, c.G, c.B); Lane.Flashes = set.RecolourMuzzle; Lane.Size = set.TracerSize / 100.0; Lane.Solid = set.TracerSolid; var map = MapTheme.Resolve(set); Lane.Wall = map == null ? null : Color.FromRgb(map.Wall.R, map.Wall.G, map.Wall.B); SizeText.Text = set.TracerSize == 100 ? "100% (original)" : $"{set.TracerSize}%"; if (from == From.Picker) Lane.InvalidateVisual(); else Lane.Fire();
    }

    // ---------- map ----------
    void ShowMap()
    {
        Themes.Children.Clear();
        Add("Off", "Original", null); foreach (var t in MapTheme.BuiltIn) Add(t.Name, t.Name, t);
        Add("Custom", "Custom", new("Custom", Rgb.Parse(set.CustomWall), Rgb.Parse(set.CustomGround)));
        CustomRow.Visibility = set.MapTheme == "Custom" ? Visibility.Visible : Visibility.Collapsed; SkyRow.Visibility = set.ReplaceSky ? Visibility.Visible : Visibility.Collapsed;
        foreach (var b in CustomRow.Children.OfType<ColourButton>().Concat(SkyButtons.Children.OfType<ColourButton>())) b.Refresh();
        void Add(string id, string name, MapTheme? t)
        {
            var on = set.MapTheme == id; var p = new StackPanel();
            p.Children.Add(new Image { Source = Preview(t), Width = 176, Height = 100 }); p.Children.Add(new TextBlock { Text = name, Margin = new(0, 8, 0, 2), HorizontalAlignment = HorizontalAlignment.Center, Foreground = on ? Res("Fg") : Res("Dim"), FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal });
            var b = new Button { Content = p, Padding = new(6), BorderThickness = new(2), BorderBrush = on ? Brushes.White : Brushes.Transparent, Background = on ? Res("Ctl") : Brushes.Transparent, Margin = new(0, 0, 8, 8) }; AutomationProperties.SetName(b, name + (on ? ", selected" : "")); b.Click += (_, _) => { set.MapTheme = id; ShowMap(); Touch(); }; Themes.Children.Add(b);
        }
    }
    ImageSource Preview(MapTheme? t)
    {
        var g = new DrawingGroup(); using (var dc = g.Open())
        {
            static Brush B(Rgb c, double k) => new SolidColorBrush(Color.FromRgb((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k)));
            static Geometry P(params double[] p) { var f = new StreamGeometry(); using var c = f.Open(); c.BeginFigure(new(p[0], p[1]), true, true); for (var i = 2; i < p.Length; i += 2) c.LineTo(new(p[i], p[i + 1]), true, false); return f; }
            Rgb wall = t?.Wall ?? new(0x8A, 0x5A, 0x44), ground = t?.Ground ?? new(0x4B, 0x4A, 0x4E), hero = Rgb.Parse(set.RecolourHeroes ? set.HeroColour : "#C8A070");
            dc.PushClip(new RectangleGeometry(new(0, 0, 148, 84), 5, 5));
            dc.DrawRectangle(set.ReplaceSky ? Fill(set.SkyColour) : new LinearGradientBrush(Color.FromRgb(0x3C, 0x4A, 0x6B), Color.FromRgb(0xD0, 0x8A, 0x5E), 90), null, new(0, 0, 148, 84));
            dc.DrawGeometry(B(ground, 1), null, P(0, 84, 58, 50, 92, 50, 148, 84));
            dc.DrawGeometry(B(wall, .72), null, P(0, 0, 58, 30, 58, 50, 0, 84)); dc.DrawGeometry(B(wall, .95), null, P(148, 4, 92, 32, 92, 50, 148, 84)); dc.DrawRectangle(B(wall, .84), null, new(58, 36, 34, 14));
            if (t == null) // the original has windows and brick lines
            {
                var pen = new Pen(B(wall, .5), 1); for (var i = 1; i < 7; i++) dc.DrawLine(pen, new(0, i * 12), new(58, 30 + i * 2.9));
                foreach (var x in new[] { 104, 118, 133 }) dc.DrawRectangle(B(new(0xF2, 0xC8, 0x6B), 1), null, new(x, 38 - (x - 104) * .2, 6, 9));
            }
            dc.DrawEllipse(Fill(hero.Hex), null, new(76, 47), 3.4, 3.4); dc.DrawRoundedRectangle(Fill(hero.Hex), null, new(71.5, 51, 9, 16), 3, 3); dc.Pop();
        }
        g.Freeze(); return new DrawingImage(g);
    }
    void Sky_Toggle(object s, RoutedEventArgs e) { set.ReplaceSky = SkyOn.IsChecked == true; set.HideClouds = CloudsOn.IsChecked == true; ShowMap(); Touch(); }

    // ---------- performance ----------
    readonly List<(CheckBox Box, TextBlock Note, Func<bool> Get, string? Engine, string Value)> speedRows = [];
    void BuildSpeed()
    {
        var t = set.Tweaks; ViewSlider.Value = t.ViewRatio;
        Row(EngineRows, "Freeze cloth", "Coats, capes and skirts stop moving.", () => t.ClothOff, v => t.ClothOff = v, "cloth_update", "false");
        Row(EngineRows, "No ragdolls", "Heroes and troopers don't tumble when they die.", () => t.RagdollsOff, v => t.RagdollsOff = v, "cl_disable_ragdolls", "true");
        Row(EngineRows, "Skip small details", "No grass, clutter, ropes, wind, splashes, breaking pieces or foot placement.", () => t.LighterEngine, v => t.LighterEngine = v, "sc_clutter_enable", "false");
        Row(EngineRows, "Sound update cap", "Playing sounds update about 60 times a second instead of every frame.", () => t.SoundCap, v => t.SoundCap = v);
        Row(EffectRows, "No distance fog", "Far parts of the map stay clear instead of fading out.", () => t.FogOff, v => t.FogOff = v);
        Row(EffectRows, "Fewer particles", "Drops sparks, dust, debris, embers and blood. Smoke, rings and beams stay so you can still read abilities.", () => t.FewerParticles, v => t.FewerParticles = v);
        Row(EffectRows, "Low-detail map", "Uses the game's own small texture sizes. Does little with a map theme on, because that already replaces most of them.", () => t.LowDetailMap, v => t.LowDetailMap = v);
        Row(EffectRows, "Brighter lighting", "Brighter picture without dark corners, lamp glow or storm glow.", () => t.BrighterLight, v => t.BrighterLight = v);
        Row(ReadRows, "Add up damage numbers", "One growing number per target instead of one per bullet.", () => t.CumulativeDamage, v => t.CumulativeDamage = v, "citadel_damage_text_cumulative_mode", "1");
        Row(ReadRows, "No health tick lines", "Health bars without the small dividing lines.", () => t.HealthTicksOff, v => t.HealthTicksOff = v, "citadel_unit_status_breakpoint_line_small_amt", "1000000");
        Row(ReadRows, "Enemy health numbers", "Shows the number on enemy heroes' health bars.", () => t.HealthNumbers, v => t.HealthNumbers = v);
        Row(ReadRows, "Health bar colours", "Your own colours for allied and enemy heroes.", () => t.HealthBars, v => { t.HealthBars = v; HealthRow.Visibility = v ? Visibility.Visible : Visibility.Collapsed; });
        HealthRow.Children.Add(new ColourButton("Allies", () => t.AllyHealth, c => { t.AllyHealth = c; Touch(); }) { Margin = new(0, 0, 8, 0) }); HealthRow.Children.Add(new ColourButton("Enemies", () => t.EnemyHealth, c => { t.EnemyHealth = c; Touch(); }));
        HealthRow.Visibility = t.HealthBars ? Visibility.Visible : Visibility.Collapsed;

        void Row(Panel to, string name, string what, Func<bool> get, Action<bool> put, string? engine = null, string value = "")
        {
            var note = new TextBlock { Text = what, Style = (Style)FindResource("Hint") };
            var box = new CheckBox { IsChecked = get(), Margin = new(0, 0, 0, 12), HorizontalAlignment = HorizontalAlignment.Left, Content = new StackPanel { MaxWidth = 800, Children = { new TextBlock { Text = name }, note } } }; AutomationProperties.SetName(box, name); AutomationProperties.SetHelpText(box, what);
            box.Click += (_, _) => { put(box.IsChecked == true); Touch(); }; to.Children.Add(box); speedRows.Add((box, note, get, engine, value));
        }
    }
    void ShowSpeed()
    {
        ShowView(); ShowOwn();
        foreach (var r in speedRows)
        {
            const string extra = " Another mod already does this."; var other = false; if (r.Engine != null) try { other = game?.OtherEngineValue(r.Engine) == r.Value; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            r.Note.Text = r.Note.Text.Replace(extra, "") + (other ? extra : "");
        }
    }
    void View_Changed(object s, RoutedPropertyChangedEventArgs<double> e) { if (loading) return; set.Tweaks.ViewRatio = (int)ViewSlider.Value; ShowView(); Touch(); }
    void ShowView()
    {
        var r = set.Tweaks.ViewRatio; var d = Tweaks.Degrees(r); ViewDegrees.Text = $"{d:0}°"; string? other = null; try { other = game?.OtherEngineValue("r_aspectratio"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        ViewNote.Text = r > Tweaks.Stock ? $"+{d - Tweaks.Degrees(Tweaks.Stock):0}° over the original" : double.TryParse(other, System.Globalization.CultureInfo.InvariantCulture, out var o) ? $"Not changed by DeadTint. Another mod sets {Tweaks.Degrees((int)Math.Round(o * 100)):0}°" : "Original";
        Cone.Show(d);
    }
    void Builder_Click(object s, RoutedEventArgs e) { try { Process.Start(new ProcessStartInfo("https://deadlockconfig.com/") { UseShellExecute = true }); } catch (Exception x) { Say("Could not open the browser: " + x.Message); } }

    // ---------- sound ----------
    void Gun_Changed(object s, RoutedPropertyChangedEventArgs<double> e) { if (loading) return; set.GunVolume = (int)Gun.Value; ShowGun(); Touch(); }
    void ShowGun() => GunText.Text = set.GunVolume == 0 ? "Silent" : set.GunVolume == 100 ? "100% (original)" : $"{set.GunVolume}%";

    // The library is simply the Sounds folder next to the program, so anyone can add to it.
    static string LibraryPath => Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "Sounds");
    List<LibrarySound> library = []; readonly List<(HitSound Hit, Action Refresh, Action<string[]> Use)> cards = [];
    void LoadLibrary()
    {
        try { library = !Directory.Exists(LibraryPath) ? [] : [.. Directory.EnumerateFiles(LibraryPath, "*", SearchOption.AllDirectories).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".ogg" or ".wav" or ".mp3").Select(f => new LibrarySound(f, set)).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("Could not read the Sounds folder: " + e.Message); }
        ShowLibrary();
    }
    void ShowLibrary()
    {
        var q = LibrarySearch.Text.Trim(); LibraryHint.Visibility = LibrarySearch.Text == "" ? Visibility.Visible : Visibility.Collapsed; var hits = library.Where(x => x.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)).ToList(); LibraryList.ItemsSource = hits;
        LibraryCount.Text = library.Count == 0 ? "Empty. Put OGG, WAV or MP3 files into the folder." : q == "" ? $"{library.Count} sounds" : $"{hits.Count} of {library.Count}";
    }
    void LibrarySearch_Changed(object s, TextChangedEventArgs e) => ShowLibrary();
    void LibraryFolder_Click(object s, RoutedEventArgs e) { try { Directory.CreateDirectory(LibraryPath); Process.Start(new ProcessStartInfo(LibraryPath) { UseShellExecute = true }); } catch (Exception x) { Say("Could not open the folder: " + x.Message); } }
    void LibraryPlay_Click(object s, RoutedEventArgs e) { if ((e.OriginalSource as FrameworkElement)?.DataContext is LibrarySound x && !(s == LibraryList && e.OriginalSource is not TextBlock and not Border)) PlaySound(new(), x.Path); }
    void LibraryUse_Click(object s, RoutedEventArgs e)
    {
        var b = (FrameworkElement)s; var x = (LibrarySound)b.DataContext; var (hit, refresh, use) = cards[int.Parse((string)b.Tag)];
        if (hit.Files.Remove(x.Path)) { refresh(); Touch(); } else use([x.Path]); x.Changed(); PlaySound(hit, x.Path);
    }
    void PlaySound(HitSound h, string f)
    {
        if (!ShowActivated) return; // the layout check stays quiet
        try { var p = Audio.Finish(h, f, true); player?.Dispose(); player = new(); player.Init(new RawSourceWaveStream(new MemoryStream(p.Bytes()), new WaveFormat(p.Rate, 16, p.Channels))); player.Play(); }
        catch (Exception x) { Say("Could not play the sound: " + x.Message); }
    }

    Border HitCard(string title, HitSound h)
    {
        Button Btn(string t) { var b = new Button { Content = t, Margin = new(8, 0, 0, 0), Padding = new(12, 6, 12, 6) }; AutomationProperties.SetName(b, $"{t}: {title}"); return b; }
        Button add = Btn("Add Sounds…"), play = Btn("Play One"); var top = new DockPanel(); foreach (var b in new[] { add, play }) { DockPanel.SetDock(b, Dock.Right); top.Children.Add(b); }
        var count = new TextBlock { Foreground = Res("Dim"), VerticalAlignment = VerticalAlignment.Center }; top.Children.Add(new TextBlock { Text = title, Style = (Style)FindResource("H2"), Margin = new(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center }); top.Children.Add(count);
        var list = new StackPanel { Margin = new(0, 10, 0, 0) };
        var row = new Grid { Margin = new(0, 12, 0, 0) }; foreach (var w in new[] { new GridLength(1, GridUnitType.Star), new(1, GridUnitType.Star), GridLength.Auto }) row.ColumnDefinitions.Add(new() { Width = w });
        AddSlider(0, "Volume", 0, 200, 5, h.Volume, v => $"{v}%", v => h.Volume = v); AddSlider(1, "Pitch", -12, 12, 1, h.Semitones, v => v == 0 ? "original" : $"{v:+0;-0} semitones", v => h.Semitones = v);
        var trim = new CheckBox { Content = "Start instantly", IsChecked = h.TrimSilence, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 2), ToolTip = "Skip silence and quiet build-up at the start. The game cuts a sound off at the next hit, so a slow start is rarely heard." };
        trim.Click += (_, _) => { h.TrimSilence = trim.IsChecked == true; Touch(); }; Grid.SetColumn(trim, 2); row.Children.Add(trim);
        var card = new Border { Style = (Style)FindResource("CardBox"), AllowDrop = true, Child = new StackPanel { Children = { top, list, row } } };

        void AddSlider(int col, string label, int min, int max, int tick, int value, Func<int, string> text, Action<int> setTo)
        {
            var t = new TextBlock { Text = $"{label}: {text(value)}", FontSize = 12 }; var sl = new Slider { Minimum = min, Maximum = max, TickFrequency = tick, SmallChange = tick, LargeChange = tick * 2, Value = value };
            AutomationProperties.SetName(sl, $"{title} {label.ToLowerInvariant()}"); sl.ValueChanged += (_, _) => { var v = (int)sl.Value; setTo(v); t.Text = $"{label}: {text(v)}"; Touch(); };
            var p = new StackPanel { Margin = new(0, 0, 24, 0), Children = { t, sl } }; Grid.SetColumn(p, col); row.Children.Add(p);
        }
        void Refresh(string? added = null)
        {
            var n = h.Files.Count; count.Text = n switch { 0 => "Original game sound", 1 => "", _ => "One at random per hit" }; play.IsEnabled = n > 0; add.IsEnabled = n < HitSound.Most; row.IsEnabled = n > 0; row.Opacity = n > 0 ? 1 : .4; list.Children.Clear(); list.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var f in h.Files.ToArray())
            {
                Button Icon(string glyph, string what) { var b = new Button { Style = (Style)FindResource("IconBtn"), Width = 30, Height = 30, Content = glyph, ToolTip = what, Margin = new(6, 0, 0, 0) }; AutomationProperties.SetName(b, $"{what} {Path.GetFileName(f)}"); DockPanel.SetDock(b, Dock.Right); return b; }
                Button del = Icon("\uE711", "Remove"), one = Icon("\uE768", "Play"); del.Click += (_, _) => { h.Files.Remove(f); Refresh(); foreach (var x in library) x.Changed(); Touch(); }; one.Click += (_, _) => Play(f);
                var missing = !File.Exists(f); var line = new DockPanel { Margin = new(0, 0, 0, 4), Children = { del, one, new TextBlock { Text = Path.GetFileName(f) + (missing ? " (file not found)" : ""), ToolTip = f, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center } } }; list.Children.Add(line); if (f == added) Motion.Arrive(line, -1);
            }
        }
        void Use(string[] files)
        {
            var bad = new List<string>(); var full = false; string? last = null;
            foreach (var f in files)
            {
                if (h.Files.Contains(f)) continue; if (h.Files.Count >= HitSound.Most) { full = true; break; }
                try { Audio.Prepare(new(), f); h.Files.Add(f); last = f; } catch (Exception x) { bad.Add($"Could not use {Path.GetFileName(f)}: {x.Message}"); }
            }
            Refresh(last); Touch(); Say(bad.Count > 0 ? string.Join(" ", bad) : full ? $"{title} is full. It can hold {HitSound.Most} sounds." : $"{title}: {h.Files.Count} {(h.Files.Count == 1 ? "sound" : "sounds")}");
        }
        void Play(string f) => PlaySound(h, f);
        add.Click += (_, _) => { var d = new OpenFileDialog { Title = $"Add sounds: {title}", Multiselect = true, Filter = "Sounds (*.ogg;*.wav;*.mp3)|*.ogg;*.wav;*.mp3" }; if (d.ShowDialog(this) == true) Use(d.FileNames); };
        play.Click += (_, _) => { if (h.Files.Count > 0) Play(h.Files[Random.Shared.Next(h.Files.Count)]); };
        card.Drop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } f) Use(f); };
        cards.Add((h, () => Refresh(), Use)); Refresh(); return card;
    }

    // ---------- layout check ----------
    public async Task Shots(string dir)
    {
        foreach (var (n, nav) in new[] { ("home", NavHome), ("heroes", NavHeroes), ("skins", NavSkins), ("tracers", NavTracers), ("crosshair", NavAim), ("map", NavMap), ("sound", NavSound), ("performance", NavSpeed), ("folder", NavFolder) })
        {
            nav.IsChecked = true; await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); await Task.Delay(700); if (nav == NavHeroes) await View3D.Settle(); if (nav == NavSkins) { await Task.Delay(1500); await SkinView.Settle(); } if (nav == NavAim) { Aim.Hold(true); await Task.Delay(100); }
            Save(n); if (Scroller.IsVisible && Scroller.ScrollableHeight > 1) { Scroller.ScrollToBottom(); await Task.Delay(200); Save(n + "-end"); }
            if (nav != NavSound || library.Count == 0) continue;
            // Use the first result as a headshot sound, the way a click would.
            LibrarySearch.Text = "bell"; await Task.Delay(250); IEnumerable<DependencyObject> In(DependencyObject o) { for (var i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var c = VisualTreeHelper.GetChild(o, i); yield return c; foreach (var d in In(c)) yield return d; } }
            if (In(LibraryList).OfType<System.Windows.Controls.Primitives.ToggleButton>().FirstOrDefault() is { } chip) { chip.RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await Task.Delay(250); Save("sound-search"); }
        }
        Close();
        void Save(string n)
        {
            var root = (FrameworkElement)Content; var bmp = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32); bmp.Render(root);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp)); using var f = File.Create(Path.Combine(dir, n + ".png")); enc.Save(f);
        }
    }
}

/// <summary>One file in the Sounds folder and where it is used.</summary>
public sealed class LibrarySound(string path, Settings set) : System.ComponentModel.INotifyPropertyChanged
{
    public string Path { get; } = path; public string Name { get; } = System.IO.Path.GetFileNameWithoutExtension(path);
    public bool Head => set.Headshot.Files.Contains(Path); public bool Body => set.Body.Files.Contains(Path); public bool Kill => set.Kill.Files.Contains(Path);
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged; public void Changed() => PropertyChanged?.Invoke(this, new(null));
    public override string ToString() => Name;
}

/// <summary>A button that shows a colour and opens a picker right below itself. Changes show while you drag.</summary>
sealed class ColourButton : Button
{
    readonly string label; readonly Func<string> get; readonly Border chip = new() { Width = 20, Height = 20, CornerRadius = new(5), BorderThickness = new(1), Margin = new(0, 0, 9, 0) }; readonly TextBlock text = new() { VerticalAlignment = VerticalAlignment.Center };
    public ColourButton(string label, Func<string> get, Action<string> done)
    {
        this.label = label; this.get = get; Style = (Style)Application.Current.Resources[typeof(Button)]; Padding = new(9, 6, 12, 6); chip.BorderBrush = (Brush)Application.Current.Resources["Line"]; Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { chip, text } }; Refresh();
        Click += (_, _) =>
        {
            var picker = new Picker(); var box = new TextBox { Text = get().ToUpperInvariant(), MaxLength = 7, Margin = new(0, 12, 0, 0) }; AutomationProperties.SetName(box, label + " as hex"); var self = false; picker.Set(Rgb.Parse(get()));
            var pop = new Popup { PlacementTarget = this, Placement = PlacementMode.Bottom, VerticalOffset = 6, StaysOpen = false, AllowsTransparency = true, PopupAnimation = Motion.On ? PopupAnimation.Fade : PopupAnimation.None };
            pop.Child = new Border { Background = (Brush)Application.Current.Resources["Sheet"], BorderBrush = (Brush)Application.Current.Resources["Rim"], BorderThickness = new(1), CornerRadius = new(14), Padding = new(16), Width = 280, Child = new StackPanel { Children = { picker, box } } };
            void Use(string hex) { done(hex); Refresh(); }
            picker.Changed += c => { self = true; box.Text = c.Hex; self = false; Use(c.Hex); }; box.TextChanged += (_, _) => { if (!self && Rgb.TryParse(box.Text, out var c)) { picker.Set(c); Use(c.Hex); } };
            pop.PreviewKeyDown += (_, e) => { if (e.Key is System.Windows.Input.Key.Escape or System.Windows.Input.Key.Enter) { pop.IsOpen = false; Focus(); e.Handled = true; } }; pop.Opened += (_, _) => { box.Focus(); box.SelectAll(); }; pop.IsOpen = true;
        };
    }
    public void Refresh() { var hex = get().ToUpperInvariant(); chip.Background = MainWindow.Fill(hex); text.Text = label; ToolTip = hex; AutomationProperties.SetName(this, $"{label}: {hex}"); }
}
