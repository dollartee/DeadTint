using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeadTint.Core;

public readonly record struct Rgb(byte R, byte G, byte B)
{
    public string Hex => $"#{R:X2}{G:X2}{B:X2}";
    public static bool TryParse(string? text, out Rgb c)
    {
        c = default;
        var s = (text ?? "").Trim().TrimStart('#');
        if (s.Length == 3) s = string.Concat(s.Select(x => $"{x}{x}"));
        if (s.Length != 6 || !int.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out var v)) return false;
        c = new((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }
    public static Rgb Parse(string? text, string fallback = "#FFFFFF") =>
        TryParse(text, out var c) || TryParse(fallback, out c) ? c : default;
}

public sealed class HitSound
{
    /// <summary>With several files the game picks one at random for every hit.</summary>
    public List<string> Files { get; set; } = [];
    /// <summary>Settings from version 1.2 and older had a single file.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? File { get => null; set { if (!string.IsNullOrEmpty(value) && !Files.Contains(value)) Files.Add(value); } }
    public const int Most = 6; // as many as the game itself uses
    public int Volume { get; set; } = 100;     // percent, 0-200
    public int Semitones { get; set; }         // -12..12
    public bool TrimSilence { get; set; } = true;
}

public sealed class Settings
{
    public bool RecolourHeroes { get; set; } = true;
    public bool EnemiesOnly { get; set; }              // your own team keeps the game's look
    // Short forms of Look, and what version 1.2 and older saved.
    public string HeroColour { get => Look.Colour; set => Look.Colour = value; }
    public bool KeepDetail { get => Look.Texture == Look.Original; set { if (value) Look.Texture = Look.Original; else if (KeepDetail) Look.Texture = Look.Solid; } }
    public Dictionary<string, string> PerHero { get; set; } = [];
    public Look Look { get; set; } = new();
    public Dictionary<string, Look> HeroLooks { get; set; } = [];
    public Look For(string hero)
    {
        if (HeroLooks.TryGetValue(hero, out var l)) return l;
        if (!PerHero.TryGetValue(hero, out var c)) return Look;
        var own = Look.Clone(); own.Colour = Rgb.Parse(c, HeroColour).Hex; return own;
    }
    /// <summary>Saved colours from version 1.2 and older.</summary>
    public Dictionary<string, string> Presets { get; set; } = [];
    public Dictionary<string, Look> SavedLooks { get; set; } = [];

    public List<Skin> Skins { get; set; } = [];
    public bool KeepSkinColours { get; set; } = true;  // the hero look stays off heroes that wear a skin

    public string MapTheme { get; set; } = "Off";
    public string CustomWall { get; set; } = "#E8E8E8";
    public string CustomGround { get; set; } = "#9A9A9A";
    public bool ReplaceSky { get; set; }
    public string SkyColour { get; set; } = "#000000";
    public bool HideClouds { get; set; } = true;

    public bool RecolourTracers { get; set; }
    public string TracerColour { get; set; } = "#FF2BD6";
    public int TracerSize { get; set; } = 200;         // percent, 50-600
    public bool TracerSolid { get; set; } = true;      // paint over the background instead of adding light to it
    public bool RecolourMuzzle { get; set; } = true;   // muzzle flashes and bullet impacts too

    public Crosshair Crosshair { get; set; } = new();
    public Tweaks Tweaks { get; set; } = new();

    public int GunVolume { get; set; } = 100;
    public HitSound Headshot { get; set; } = new();
    public HitSound Body { get; set; } = new();
    public HitSound Kill { get; set; } = new();

    /// <summary>CompLock packs that DeadTint gets from CompLock's site and loads itself, by CompLock's file name.</summary>
    public List<string> CompLock { get; set; } = [];
    /// <summary>Graphics options from a preset that are still to be written. Empty afterwards, so later changes in the game stay.</summary>
    public Dictionary<string, string> Graphics { get; set; } = [];

    public string? GameFolder { get; set; }    // ...\Deadlock\game\citadel

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, IgnoreReadOnlyProperties = true };
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeadTint", "settings.json");

    public static Settings Load(string? path = null)
    {
        try
        {
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path ?? DefaultPath)) ?? new();
            foreach (var h in s.PerHero.Keys.ToList()) { s.HeroLooks.TryAdd(h, s.For(h)); s.PerHero.Remove(h); }
            foreach (var (n, c) in s.Presets) s.SavedLooks.TryAdd(n, new() { Colour = Rgb.Parse(c).Hex });
            s.Presets.Clear(); return s;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }
    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, ToJson());
    }
    /// <summary>For packs, which people share: file names only, because folders contain the Windows user name.</summary>
    public string ToShareableJson()
    {
        var s = JsonSerializer.Deserialize<Settings>(ToJson())!; s.GameFolder = null; s.Skins.Clear(); s.CompLock.Clear(); s.Graphics.Clear(); s.Tweaks.Own.Clear();
        foreach (var h in new[] { s.Headshot, s.Body, s.Kill }) h.Files = [.. h.Files.Select(f => Path.GetFileName(f))];
        foreach (var l in s.HeroLooks.Values.Append(s.Look)) if (l.ImageFile != null) l.ImageFile = Path.GetFileName(l.ImageFile);
        s.SavedLooks.Clear(); return s.ToJson();
    }
    public string ToJson() => JsonSerializer.Serialize(this, Json);
}

public sealed record MapTheme(string Name, Rgb Wall, Rgb Ground)
{
    public static readonly MapTheme[] BuiltIn =
    [
        new("Smooth White", new(0xDC, 0xDC, 0xDC), new(0xA8, 0xA8, 0xA8)),
        new("Bright White", new(0xFF, 0xFF, 0xFF), new(0xE2, 0xE2, 0xE2)),
        new("Dark Slate",   new(0x3A, 0x42, 0x4D), new(0x23, 0x28, 0x30)),
        new("Muted Sand",   new(0xC9, 0xB8, 0x98), new(0x93, 0x83, 0x68)),
        new("Cyber Mono",   new(0x1E, 0x20, 0x2B), new(0x5B, 0x60, 0x78)),
    ];
    public static MapTheme? Resolve(Settings s) => s.MapTheme switch
    {
        "Off" => null,
        "Custom" => new("Custom", Rgb.Parse(s.CustomWall), Rgb.Parse(s.CustomGround)),
        _ => BuiltIn.FirstOrDefault(t => t.Name == s.MapTheme),
    };
}
