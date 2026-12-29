using System.IO;
using System.Text.RegularExpressions;
using SharpCompress.Archives;
using ValvePak;
using ValveResourceFormat.ResourceTypes;

namespace DeadTint.Core;

/// <summary>A hero skin someone else made. DeadTint keeps its own cleaned copy, so the download can be deleted.</summary>
public sealed class Skin
{
    public string Name { get; set; } = "";
    public string File { get; set; } = "";
    public bool On { get; set; }
    public List<string> Heroes { get; set; } = [];     // hero ids
    public int Files { get; set; }
    public long Size { get; set; }
    public int LeftOut { get; set; }                   // scripts, game data and settings that a skin has no use for

    /// <summary>Only things that change how a hero looks or sounds. No scripts, stats, menus, maps or sound rules.</summary>
    static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase) { "vmdl_c", "vmesh_c", "vmat_c", "vtex_c", "vphys_c", "vmorf_c", "vanim_c", "vagrp_c", "vseq_c", "vnmskel_c", "vnmclip_c", "vnmgraph_c", "vpcf_c", "vsnap_c", "vsnd_c" };
    const long Largest = 1500L << 20;

    public static List<string> Active(Settings s) => [.. s.Skins.Where(x => x.On).Select(x => x.File)];

    /// <summary>Takes a .vpk, .zip, .rar or .7z as downloaded. An archive can hold several versions of a skin.</summary>
    public static List<Skin> Import(string file, string folder, IReadOnlyList<Hero> heroes)
    {
        Directory.CreateDirectory(folder); var title = Path.GetFileNameWithoutExtension(file);
        if (Path.GetExtension(file).Equals(".vpk", StringComparison.OrdinalIgnoreCase)) return [Clean(file, title, folder, heroes)];
        var tmp = Directory.CreateTempSubdirectory("deadtint-skin").FullName;
        try
        {
            var packs = new List<(string Path, string Name)>();
            try
            {
                using var a = ArchiveFactory.Open(file); var n = 0; long total = 0;
                foreach (var e in a.Entries.Where(e => !e.IsDirectory && (e.Key ?? "").EndsWith(".vpk", StringComparison.OrdinalIgnoreCase)))
                {
                    if ((total += e.Size) > Largest) throw new InvalidDataException("That skin is too large.");
                    // Every folder of the archive gets its own numbered folder, so names inside it can never point somewhere else.
                    var parts = e.Key!.Split('/', '\\'); var dir = Path.Combine(tmp, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join('/', parts[..^1])))[..6])); Directory.CreateDirectory(dir);
                    var to = Path.Combine(dir, Regex.Replace(parts[^1], @"[^\w\-. ()]", "_")); using (var i = e.OpenEntryStream()) using (var o = System.IO.File.Create(to)) i.CopyTo(o); n++;
                    if (!Regex.IsMatch(to, @"_\d{3}\.vpk$", RegexOptions.IgnoreCase)) packs.Add((to, parts.Length > 1 && Regex.IsMatch(parts[^1], @"^pak\d+_dir", RegexOptions.IgnoreCase) ? parts[^2] : Path.GetFileNameWithoutExtension(parts[^1])));
                }
            }
            catch (Exception e) when (e is not (IOException or InvalidDataException or UnauthorizedAccessException)) { throw new InvalidDataException("That file could not be opened. It may be damaged or have a password."); }
            if (packs.Count == 0) throw new InvalidDataException("There is no finished Deadlock pack (.vpk) in that file.");
            var made = new List<Skin>(); Exception? last = null;
            foreach (var (p, name) in packs) try { made.Add(Clean(p, packs.Count == 1 ? title : $"{title} - {name}", folder, heroes)); } catch (InvalidDataException e) { last = e; }
            return made.Count > 0 ? made : throw last!;
        }
        finally { try { Directory.Delete(tmp, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }

    static Skin Clean(string vpk, string name, string folder, IReadOnlyList<Hero> heroes)
    {
        using var from = new Package(); try { from.Read(vpk); } catch (Exception e) when (e is not (IOException or UnauthorizedAccessException) || e is InvalidDataException) { throw new InvalidDataException("That pack is damaged and could not be read."); }
        var all = from.Entries!.Values.SelectMany(x => x).ToList(); var use = all.Where(e => Allowed.Contains(e.TypeName) && !e.GetFullPath().StartsWith("maps/")).ToList();
        if (use.Sum(e => (long)e.TotalLength) > Largest) throw new InvalidDataException("That skin is too large.");
        var paths = use.Select(e => e.GetFullPath()).ToHashSet(StringComparer.OrdinalIgnoreCase); var who = Who(paths, heroes);
        if (who.Count == 0) throw new InvalidDataException("This pack does not change any hero's model or materials, so it is not a hero skin.");
        using var to = new Package();
        foreach (var e in use)
        {
            byte[] b; try { from.ReadEntry(e, out b); } catch (Exception x) when (x is InvalidDataException or IOException) { throw new InvalidDataException("That pack is damaged or incomplete. If it came as several files, add the whole download."); }
            if (e.TypeName is "vmdl_c" or "vmat_c")
                try { using var r = new ValveResourceFormat.Resource(); r.Read(new MemoryStream(b)); if (r.DataBlock is Material m && m.IntParams.GetValueOrDefault("F_DISABLE_Z_BUFFERING") != 0 && m.ShaderName == "pbr.vfx") throw new NotSupportedException(); }
                catch (NotSupportedException) { throw new InvalidDataException("This pack makes heroes visible through walls, so DeadTint does not add it."); }
                catch (Exception) { throw new InvalidDataException("That pack has a model or material that cannot be read. It is probably made for an older version of the game."); }
            to.AddFile(e.GetFullPath(), b);
        }
        name = Regex.Replace(name, @"[^\w\-. ()&']", " ").Trim(); if (name.Length == 0) name = "Skin"; if (name.Length > 70) name = name[..70].Trim();
        var file = Path.Combine(folder, name.TrimEnd('.') + ".vpk"); to.Write(file + ".tmp"); System.IO.File.Move(file + ".tmp", file, true);
        return new() { Name = name, File = file, Heroes = who, Files = use.Count, Size = new FileInfo(file).Length, LeftOut = all.Count(e => !use.Contains(e) && e.TypeName is not ("txt" or "json" or "md" or "png" or "jpg")) };
    }

    /// <summary>Heroes whose model is replaced, or else heroes whose folder has changed files.</summary>
    static List<string> Who(HashSet<string> paths, IReadOnlyList<Hero> heroes)
    {
        var exact = heroes.Where(h => h.Models.Any(m => paths.Contains(m + "_c"))).Select(h => h.Id).ToList(); if (exact.Count > 0) return exact;
        return [.. heroes.Where(h => h.Models.Select(m => m[..(m.LastIndexOf('/') + 1)]).Any(d => d.Count(c => c == '/') > 2 && paths.Any(p => p.StartsWith(d, StringComparison.OrdinalIgnoreCase)))).Select(h => h.Id)];
    }
    /// <summary>Files both skins change. The game can only use one of them.</summary>
    public int Shares(Skin other)
    {
        try { using Package a = new(), b = new(); a.Read(File); b.Read(other.File); var set = a.Entries!.Values.SelectMany(x => x).Select(e => e.GetFullPath()).ToHashSet(); return b.Entries!.Values.SelectMany(x => x).Count(e => set.Contains(e.GetFullPath())); }
        catch (IOException) { return 0; }
    }
}

public sealed partial class PackBuilder
{
    void BuildSkins()
    {
        foreach (var p in skins) foreach (var e in p.Entries!.Values.SelectMany(x => x)) if (!output.ContainsKey(e.GetFullPath())) { p.ReadEntry(e, out byte[] b, false); output[e.GetFullPath()] = b; }
    }
    bool InSkin(string file) => skins.Any(p => p.FindEntry(file) != null);
}
