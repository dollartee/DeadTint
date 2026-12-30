using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DeadTint.Core;

/// <summary>A whole setup in one file for a friend: a zip with the settings, the sounds and the pictures in use.</summary>
public static class Preset
{
    public const string Extension = ".deadtint";
    const long LargestFile = 40L << 20;
    static readonly string[] Sounds = [".ogg", ".wav", ".mp3"], Pictures = [".png", ".jpg", ".jpeg", ".webp", ".bmp"];

    /// <summary>Everything that makes up this setup, including what CompLock changed. Nothing about the PC or its user.</summary>
    public static Settings Capture(Settings from, GameInstall? game, string? video)
    {
        var s = JsonSerializer.Deserialize<Settings>(from.ToJson())!; s.GameFolder = null; s.Skins.Clear(); s.SavedLooks.Clear();
        if (game != null)
        {
            s.CompLock = [.. CompLock.Installed(game.Addons).Concat(s.CompLock).Distinct()];
            foreach (var (k, v) in game.OtherEngine()) if (k != "r_aspectratio" || s.Tweaks.ViewRatio <= Tweaks.Stock) s.Tweaks.Own[k] = v;
            s.Tweaks.FogOff |= game.FogIsOff();
        }
        if (video != null && File.Exists(video)) s.Graphics = Graphics.Read(File.ReadAllText(video));
        return s;
    }

    public static void Save(Settings captured, string file)
    {
        var s = JsonSerializer.Deserialize<Settings>(captured.ToJson())!; var tmp = file + ".part";
        try
        {
            using (var z = new ZipArchive(File.Create(tmp), ZipArchiveMode.Create))
            {
                var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string Pack(string f, string dir)
                {
                    if (names.TryGetValue(f, out var n)) return n; if (!File.Exists(f)) throw new FileNotFoundException($"{Path.GetFileName(f)} is missing, so the preset would not be complete. Choose the file again or remove it.");
                    n = Path.GetFileName(f); for (var i = 2; names.ContainsValue(n); i++) n = $"{Path.GetFileNameWithoutExtension(f)}-{i}{Path.GetExtension(f)}";
                    z.CreateEntryFromFile(f, dir + "/" + n); return names[f] = n;
                }
                foreach (var h in new[] { s.Headshot, s.Body, s.Kill }) h.Files = [.. h.Files.Select(f => Pack(f, "sounds"))];
                foreach (var l in s.HeroLooks.Values.Append(s.Look)) l.ImageFile = l.Texture == Look.Image && l.ImageFile != null ? Pack(l.ImageFile, "pictures") : null;
                using var w = new StreamWriter(z.CreateEntry("settings.json").Open()); w.Write(s.ToJson());
            }
            File.Move(tmp, file, true);
        }
        finally { File.Delete(tmp); }
    }

    /// <summary>Reads a preset and unpacks its files below the folder. The file may come from anyone, so names and types are checked.</summary>
    public static Settings Open(string file, string folder)
    {
        try
        {
            using var z = ZipFile.OpenRead(file); var e = z.GetEntry("settings.json"); if (e == null || e.Length > 4 << 20) throw new InvalidDataException("That file is not a DeadTint preset.");
            Settings s; using (var r = new StreamReader(e.Open())) s = JsonSerializer.Deserialize<Settings>(r.ReadToEnd()) ?? throw new InvalidDataException("That preset is empty.");
            var to = Path.Combine(folder, "Presets", Regex.Replace(Path.GetFileNameWithoutExtension(file), @"[^\w\- ]", "_").Trim() + "-" + CompLock.Hash(file)[..8]); Directory.CreateDirectory(to);
            string Take(string name, string dir, string[] types)
            {
                name = Path.GetFileName(name); var x = z.GetEntry(dir + "/" + name);
                if (x == null || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !types.Contains(Path.GetExtension(name).ToLowerInvariant()) || x.Length > LargestFile) throw new InvalidDataException($"{name} in that preset cannot be used.");
                var path = Path.Combine(to, name); using var i = x.Open(); using var o = File.Create(path); CompLock.Copy(i, o, LargestFile); return path;
            }
            foreach (var h in new[] { s.Headshot, s.Body, s.Kill }) h.Files = [.. h.Files.Take(HitSound.Most).Select(f => Take(f, "sounds", Sounds))];
            foreach (var l in s.HeroLooks.Values.Append(s.Look)) l.ImageFile = l.ImageFile == null ? null : Take(l.ImageFile, "pictures", Pictures);
            s.GameFolder = null; s.Skins.Clear(); s.SavedLooks.Clear(); return s;
        }
        catch (Exception e) when (e is JsonException or NullReferenceException or NotSupportedException) { throw new InvalidDataException("That preset is damaged."); }
    }

    /// <summary>The preset's setup with what belongs to this PC: game folder, own skins (switched off) and saved looks.</summary>
    public static Settings Use(Settings preset, Settings mine)
    {
        var s = JsonSerializer.Deserialize<Settings>(preset.ToJson())!; s.GameFolder = mine.GameFolder;
        s.Skins = JsonSerializer.Deserialize<List<Skin>>(JsonSerializer.Serialize(mine.Skins))!; foreach (var k in s.Skins) k.On = false;
        foreach (var (n, l) in mine.SavedLooks) s.SavedLooks[n] = l; return s;
    }
}
