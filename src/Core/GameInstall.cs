using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using ValvePak;

namespace DeadTint.Core;

/// <summary>
/// Finds Deadlock, looks after gameinfo.gi and owns one pack. The pack lives in its own folder, listed ahead of
/// citadel/addons, so it wins over other packs without renaming or renumbering them.
/// </summary>
public sealed class GameInstall(string citadel)
{
    public string Citadel { get; } = citadel;
    public string Addons => Path.Combine(Citadel, "addons");
    public string Folder => Path.Combine(Citadel, "deadtint");
    public string PackPath => Path.Combine(Folder, "pak01_dir.vpk");
    public string GameInfo => Path.Combine(Citadel, "gameinfo.gi");

    public static bool IsValid(string? citadel) => citadel != null && File.Exists(Path.Combine(citadel, "pak01_dir.vpk")) && File.Exists(Path.Combine(citadel, "gameinfo.gi"));

    /// <summary>Accepts the Deadlock, game, citadel or addons folder.</summary>
    public static string? Normalise(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return null;
        foreach (var c in new[] { folder, Path.Combine(folder, "citadel"), Path.Combine(folder, "game", "citadel"), Path.GetDirectoryName(folder.TrimEnd('\\', '/')) })
            if (IsValid(c)) return Path.GetFullPath(c!);
        return null;
    }

    public static string? Detect()
    {
        var steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
                 ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
        if (steam == null) return null;
        var libs = new List<string> { steam };
        var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf)) libs.AddRange(Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\"").Select(m => m.Groups[1].Value.Replace(@"\\", @"\")));
        return libs.Select(l => Normalise(Path.Combine(l, "steamapps", "common", "Deadlock"))).FirstOrDefault(x => x != null);
    }

    // ---------- gameinfo.gi ----------
    static readonly Regex AddonLine = new(@"^[ \t]*Game[ \t]+""?citadel/addons""?[ \t]*\r?$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
    static readonly Regex OwnLine = new(@"^[ \t]*Game[ \t]+""?citadel/deadtint""?[ \t]*\r?(\n|$)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
    static readonly Regex GameLine = new(@"^(?<i>[ \t]*)Game[ \t]+""?citadel""?[ \t]*(?<nl>\r?)$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
    static readonly Regex ModLine = new(@"^[ \t]*Mod[ \t]+\S+", RegexOptions.Multiline | RegexOptions.IgnoreCase);
    static readonly Regex WriteLine = new(@"^[ \t]*Write[ \t]+\S+", RegexOptions.Multiline | RegexOptions.IgnoreCase);

    public bool AddonsEnabled => AddonLine.IsMatch(File.ReadAllText(GameInfo));
    /// <summary>True when gameinfo.gi loads our folder before every other pack.</summary>
    public bool PackEnabled { get { var t = File.ReadAllText(GameInfo); return PatchGameInfo(t) == t; } }

    public static string PatchGameInfo(string text)
    {
        if (!AddonLine.IsMatch(text))
        {
            // Without Mod and Write the engine would treat the first Game path as its own mod and write folder.
            var add = new List<string>();
            if (!ModLine.IsMatch(text)) add.Add("Mod\t\t\t\t\tcitadel");
            if (!WriteLine.IsMatch(text)) add.Add("Write\t\t\t\tcitadel");
            add.Add("Game\t\t\t\tcitadel/addons");
            text = InsertBefore(GameLine, text, add);
        }
        var own = OwnLine.Match(text); var addon = AddonLine.Match(text);
        if (own.Success && own.Index < addon.Index) return text;
        text = OwnLine.Replace(text, "");
        return InsertBefore(AddonLine, text, ["Game\t\t\t\tcitadel/deadtint"]);
    }

    static string InsertBefore(Regex line, string text, IEnumerable<string> add)
    {
        var m = line.Match(text);
        if (!m.Success) throw new InvalidDataException("gameinfo.gi has no \"Game citadel\" line. A Deadlock update changed it.");
        var indent = Regex.Match(m.Value, @"^[ \t]*").Value; var end = m.Value.EndsWith('\r') ? "\r\n" : "\n";
        return text.Insert(m.Index, string.Concat(add.Select(l => indent + l + end)));
    }

    // Engine settings go into the ConVars part as one marked block. Lines from other tools that set the same thing are
    // commented out while ours are on, and come back when they are turned off.
    const string Start = "// DeadTint settings start", End = "// DeadTint settings end", Parked = "//DeadTint off: ";
    static readonly Regex Block = new($@"^[ \t]*{Regex.Escape(Start)}.*?{Regex.Escape(End)}[ \t]*\r?\n", RegexOptions.Multiline | RegexOptions.Singleline);
    public static string PatchEngine(string text, IReadOnlyDictionary<string, string> set)
    {
        text = Block.Replace(text, "").Replace(Parked, ""); if (set.Count == 0) return text;
        if (set.ContainsKey(Fog)) { text = PatchFog(text); set = set.Where(x => x.Key != Fog).ToDictionary(); if (set.Count == 0) return text; }
        var m = Regex.Match(text, @"^(?<i>[ \t]*)""?ConVars""?[ \t]*(//[^\n]*)?\r?\n[ \t]*\{[^\n]*?(?<nl>\r?\n)", RegexOptions.Multiline | RegexOptions.IgnoreCase); if (!m.Success) throw new InvalidDataException("gameinfo.gi has no ConVars part. A Deadlock update changed it.");
        var at = m.Index + m.Length; var tail = text[at..];
        foreach (var k in set.Keys) tail = Regex.Replace(tail, $@"^(?=[ \t]*""?{Regex.Escape(k)}""?[ \t]+""?[^\s""{{]+""?[ \t]*(//[^\n]*)?\r?$)", Parked, RegexOptions.Multiline);
        var pad = m.Groups["i"].Value + "\t"; var nl = m.Groups["nl"].Value;
        return text[..at] + pad + Start + nl + string.Concat(set.Select(x => $"{pad}\"{x.Key}\" \"{x.Value}\"{nl}")) + pad + End + nl + tail;
    }
    // Distance fog is switched in another part of the file than the engine settings.
    public const string Fog = "@fog"; static readonly string[] FogNames = ["NonTexturedGradientFog", "CubemapFog", "VolumetricFog"];
    static Regex FogLine(string v) => new($@"^(?<i>[ \t]*)""?(?<n>{string.Join('|', FogNames)})""?[ \t]+""?{v}""?[ \t]*(//[^\n]*)?(?<nl>\r?\n)", RegexOptions.Multiline);
    static string PatchFog(string text)
    {
        var all = FogLine("1").Matches(text); if (all.Count == 0) return text; var (at, pad, nl) = (all[0].Index, all[0].Groups["i"].Value, all[0].Groups["nl"].Value);
        var block = pad + Start + nl + string.Concat(all.Select(m => m.Groups["n"].Value).Distinct().Select(n => $"{pad}\"{n}\" \"0\"{nl}")) + pad + End + nl;
        return text[..at] + block + FogLine("1").Replace(text[at..], m => Parked + m.Value);
    }
    public bool FogIsOff() => FogLine("0").Matches(PatchEngine(File.ReadAllText(GameInfo), new Dictionary<string, string>())).Select(m => m.Groups["n"].Value).Distinct().Count() == FogNames.Length;

    /// <summary>Plain name and value lines of the ConVars part. When a name comes up twice, the last one counts.</summary>
    static Dictionary<string, string> ConVars(string text)
    {
        var d = new Dictionary<string, string>(); var m = Regex.Match(text, @"^[ \t]*""?ConVars""?[ \t]*(//[^\n]*)?\r?\n[ \t]*\{", RegexOptions.Multiline | RegexOptions.IgnoreCase); if (!m.Success) return d; var depth = 1;
        foreach (var raw in text[(m.Index + m.Length)..].Split('\n'))
        {
            var l = Regex.Replace(raw, @"//.*$", "").Trim();
            if (depth == 1 && Regex.Match(l, @"^""?(?<k>[A-Za-z_][\w.]*)""?[ \t]+""?(?<v>[^\s""{}]+)""?$") is { Success: true } x) d[x.Groups["k"].Value] = x.Groups["v"].Value;
            depth += l.Count(c => c == '{') - l.Count(c => c == '}'); if (depth <= 0) break;
        }
        return d;
    }
    /// <summary>Engine lines other tools changed, compared with the unmodded gameinfo.gi that they or DeadTint kept. Empty without one.</summary>
    public Dictionary<string, string> OtherEngine()
    {
        var plain = new[] { ".complock-bak", ".deadtint-backup" }.Select(x => GameInfo + x).Where(File.Exists).Select(File.ReadAllText).FirstOrDefault(t => !AddonLine.IsMatch(t)); if (plain == null) return [];
        var was = ConVars(plain); return ConVars(PatchEngine(File.ReadAllText(GameInfo), new Dictionary<string, string>())).Where(x => was.GetValueOrDefault(x.Key) != x.Value && Tweaks.Allowed(x.Key, x.Value)).ToDictionary();
    }

    /// <summary>What other tools have set, ignoring our own block.</summary>
    public string? OtherEngineValue(string name)
    {
        var t = PatchEngine(File.ReadAllText(GameInfo), new Dictionary<string, string>()); var m = Regex.Match(t, $@"^[ \t]*""?{Regex.Escape(name)}""?[ \t]+""?(?<v>[^\s""{{]+)""?", RegexOptions.Multiline); return m.Success ? m.Groups["v"].Value : null;
    }

    /// <summary>Returns true if the file had to be changed. The untouched original is kept beside it.</summary>
    public bool EnableAddons(IReadOnlyDictionary<string, string>? engine = null)
    {
        var old = File.ReadAllText(GameInfo); var text = PatchEngine(PatchGameInfo(old), engine ?? new Dictionary<string, string>());
        if (text == old) return false;
        // Never overwrite the untouched original with a file that already has our lines.
        if (!OwnLine.IsMatch(old) || !File.Exists(GameInfo + ".deadtint-backup")) File.Copy(GameInfo, GameInfo + ".deadtint-backup", true);
        File.WriteAllText(GameInfo, text);
        return true;
    }

    // ---------- packs ----------
    static bool IsOurs(string vpk)
    {
        try { using var p = new Package(); p.Read(vpk); return p.FindEntry(PackBuilder.Marker) != null; }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return false; }
    }
    IEnumerable<string> Packs() => Directory.Exists(Addons) ? Directory.EnumerateFiles(Addons, "*_dir.vpk").Order(StringComparer.OrdinalIgnoreCase) : [];
    /// <summary>Everyone else's packs, lowest number first.</summary>
    public List<string> OtherPacks() => [.. Packs().Where(p => !IsOurs(p))];
    public bool OtherPackHas(string file) => OtherPacks().Any(f => { try { using var p = new Package(); p.Read(f); return p.FindEntry(file) != null; } catch (Exception e) when (e is IOException or InvalidDataException) { return false; } });
    /// <summary>Version 1.0 put its pack in the addons folder.</summary>
    IEnumerable<string> OldPacks() => Packs().Where(IsOurs);
    public string? Installed() => IsOurs(PackPath) ? PackPath : OldPacks().FirstOrDefault();

    /// <summary>Writes the pack and turns it on. Returns true if gameinfo.gi had to be changed.</summary>
    public bool Install(PackBuilder b, IReadOnlyDictionary<string, string>? engine = null, IReadOnlyList<string>? mods = null)
    {
        // Deadlock keeps these open while it runs. Find out before changing anything, so an install is never left half done.
        var old = OldPacks().ToList();
        foreach (var f in old.Concat(OwnMods()).Append(GameInfo).Append(PackPath).Where(File.Exists))
            using (File.Open(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        PatchEngine(PatchGameInfo(File.ReadAllText(GameInfo)), engine ?? new Dictionary<string, string>());
        Directory.CreateDirectory(Folder);
        b.Write(PackPath); PutMods(mods ?? []);
        var changed = EnableAddons(engine);
        foreach (var f in old) File.Delete(f);
        if (!IsActive()) throw new IOException("The pack was written but gameinfo.gi did not keep the change. Another mod tool may be resetting it.");
        return changed;
    }

    // CompLock packs live beside ours as pak02 and up, so nothing in the addons folder is touched.
    string ModList => Path.Combine(Folder, "mods.txt");
    IEnumerable<string> OwnMods() => File.Exists(ModList) ? File.ReadAllLines(ModList).Where(l => Regex.IsMatch(l, @"^pak(0[2-9]|[1-9]\d)_dir\.vpk$")).Select(l => Path.Combine(Folder, l)).Where(File.Exists).ToList() : [];
    void PutMods(IReadOnlyList<string> mods)
    {
        var to = mods.Select((m, i) => (From: m, To: Path.Combine(Folder, $"pak{i + 2:00}_dir.vpk"))).ToList();
        foreach (var f in OwnMods()) if (!to.Any(t => t.To == f)) File.Delete(f);
        if (to.Count == 0) { File.Delete(ModList); return; }
        File.WriteAllLines(ModList, to.Select(t => Path.GetFileName(t.To)));
        foreach (var (from, dest) in to) if (!File.Exists(dest) || new FileInfo(dest).Length != new FileInfo(from).Length || CompLock.Hash(dest) != CompLock.Hash(from)) File.Copy(from, dest, true);
    }

    /// <summary>The pack exists and gameinfo.gi loads it first.</summary>
    public bool IsActive() => Installed() == PackPath && PackEnabled;

    public static bool Running()
    {
        var all = System.Diagnostics.Process.GetProcessesByName("deadlock"); foreach (var p in all) p.Dispose(); return all.Length > 0;
    }

    public bool Remove()
    {
        var mine = OldPacks().ToList(); if (IsOurs(PackPath)) mine.Add(PackPath);
        foreach (var f in mine.Concat(OwnMods())) File.Delete(f); if (File.Exists(ModList)) File.Delete(ModList);
        var text = File.ReadAllText(GameInfo); var clean = PatchEngine(OwnLine.Replace(text, ""), new Dictionary<string, string>());
        if (clean != text) File.WriteAllText(GameInfo, clean);
        if (Directory.Exists(Folder) && !Directory.EnumerateFileSystemEntries(Folder).Any()) Directory.Delete(Folder);
        return mine.Count > 0;
    }

    /// <summary>Packs are only read when the game starts, so a game older than the pack cannot show it.</summary>
    public bool NeedsRestart()
    {
        if (Installed() is not { } pack) return false;
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("deadlock"))
            using (p)
                try { if (p.StartTime < File.GetLastWriteTime(pack)) return true; }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        return false;
    }

    /// <summary>Other packs that contain files this app also writes.</summary>
    public List<(string Pack, int Files)> Conflicts(IEnumerable<string> ours)
    {
        var set = ours.Where(f => f != PackBuilder.Marker).ToHashSet(StringComparer.OrdinalIgnoreCase); var found = new List<(string, int)>();
        foreach (var f in Packs())
        {
            try
            {
                using var p = new Package(); p.Read(f);
                if (p.FindEntry(PackBuilder.Marker) != null) continue;
                var n = p.Entries!.SelectMany(e => e.Value).Count(e => set.Contains(e.GetFullPath()));
                if (n > 0) found.Add((Path.GetFileName(f), n));
            }
            catch (Exception e) when (e is IOException or InvalidDataException) { found.Add((Path.GetFileName(f) + " (unreadable)", 0)); }
        }
        return found;
    }
}
