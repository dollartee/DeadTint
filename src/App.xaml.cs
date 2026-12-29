using System.IO;
using System.Windows;

namespace DeadTint;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, x) => { MessageBox.Show(x.Exception.Message, "DeadTint", MessageBoxButton.OK, MessageBoxImage.Error); x.Handled = true; };
        // --shots <folder> [settings.json]: render every page to PNG off-screen, for checking the layout.
        if (e.Args is ["--shots", var dir, ..])
        {
            var w = new MainWindow(e.Args.Length > 2 ? e.Args[2] : Path.Combine(dir, "settings.json")) { Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
            w.Show(); _ = w.Shots(dir);
        }
        // --build <settings.json> <out.vpk>: make a pack without opening the window. Never touches the game folder.
        else if (e.Args is ["--build", var json, var vpk])
        {
            try
            {
                var s = Core.Settings.Load(json); var game = Core.GameInstall.Normalise(s.GameFolder) ?? Core.GameInstall.Detect() ?? throw new IOException("Deadlock was not found");
                using var b = new Core.PackBuilder(game); b.Build(s); b.Write(Path.GetFullPath(vpk)); Shutdown(0);
            }
            catch (Exception x) { File.WriteAllText(vpk + ".error.txt", x.ToString()); Shutdown(1); }
        }
        // --apply: same as pressing Apply with the saved settings. Exit code 0 means the pack is installed and switched on.
        else if (e.Args is ["--apply"])
        {
            var log = Path.Combine(Path.GetDirectoryName(Core.Settings.DefaultPath)!, "last-apply.txt");
            try
            {
                if (Core.GameInstall.Running()) throw new IOException("Deadlock is running");
                var s = Core.Settings.Load(); var game = new Core.GameInstall(Core.GameInstall.Normalise(s.GameFolder) ?? Core.GameInstall.Detect() ?? throw new IOException("Deadlock was not found"));
                using var b = new Core.PackBuilder(game.Citadel, game.OtherPacks(), Core.Skin.Active(s)); b.Build(s); game.Install(b, s.Tweaks.Engine());
                File.WriteAllText(log, $"ok, {b.Files.Count} files" + DeadTint.MainWindow.SyncAim(s.Crosshair, game.Citadel)); Shutdown(0);
            }
            catch (Exception x) { File.WriteAllText(log, x.ToString()); Shutdown(1); }
        }
        // --settings <settings.json>: the normal window with another settings file.
        else new MainWindow(e.Args is ["--settings", var file] ? file : null).Show();
    }
}
