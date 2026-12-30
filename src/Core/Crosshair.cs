using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DeadTint.Core;

/// <summary>The crosshair and hit marker. Sizes are the game's own HUD pixels and stay inside the limits of its settings page.</summary>
public sealed class Crosshair
{
    public bool On { get; set; }
    public string Colour { get; set; } = "#00FFF4";
    public bool Lines { get; set; } = true;
    public bool TopLine { get; set; } = true;
    public int Length { get; set; } = 8;            // 1-50
    public int Thickness { get; set; } = 2;         // 1-50
    public int Gap { get; set; } = 4;               // from the middle, 0-57
    public int Opacity { get; set; } = 100;         // lines, percent
    public bool Dot { get; set; }
    public int DotSize { get; set; } = 4;           // 1-100
    public bool Circle { get; set; }
    public int CircleSize { get; set; } = 14;       // radius
    public int CircleThickness { get; set; } = 2;   // 1-10
    public int Outline { get; set; } = 1;           // 0-10
    public string OutlineColour { get; set; } = "#000000";
    public bool Spread { get; set; }                // the lines move apart with the gun's spread

    public bool MarkerOn { get; set; }
    public string MarkerColour { get; set; } = "#FFFFFF";
    public string CritColour { get; set; } = "#FFFF00";
    public int MarkerLength { get; set; } = 20;
    public int MarkerThickness { get; set; } = 2;
    public int MarkerDistance { get; set; } = 40;
    public int MarkerTime { get; set; } = 100;      // milliseconds
    public bool MarkerGlow { get; set; } = true;    // around headshot markers

    /// <summary>The game measures the gap from 7 pixels out.</summary>
    const int GapStart = 7;
    public const string Time = "citadel_crosshair_hit_marker_duration";
    public bool ChangesFiles => On && Lines && !TopLine || MarkerOn;

    static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    /// <summary>What the game's own settings page would save, without the "citadel_" in front.</summary>
    public SortedDictionary<string, string> Values()
    {
        Rgb c = Rgb.Parse(Colour), o = Circle ? c : Rgb.Parse(OutlineColour); int size = Math.Clamp(DotSize, 1, 100), edge = Circle ? 0 : Math.Clamp(Outline, 0, 10); // a circle is the outline of the dot, so they share a colour
        return new(StringComparer.Ordinal)
        {
            ["crosshair_pip_width"] = N(Math.Clamp(Thickness, 1, 50)), ["crosshair_pip_height"] = N(Math.Clamp(Length, 1, 50)), ["crosshair_pip_gap"] = N(Math.Clamp(Gap - GapStart, -40, 50)), ["crosshair_pip_opacity"] = N(Lines ? Math.Clamp(Opacity, 0, 100) / 100.0 : 0),
            ["crosshair_pip_outline_border"] = N(edge), ["crosshair_pip_outline_gap"] = "0", ["crosshair_pip_outline_opacity"] = Lines && edge > 0 ? "1" : "0",
            ["crosshair_dot_size"] = N(size), ["crosshair_dot_opacity"] = Dot ? "1" : "0",
            ["crosshair_dot_outline_border"] = N(Circle ? Math.Clamp(CircleThickness, 1, 10) : edge), ["crosshair_dot_outline_gap"] = N(Circle ? Math.Clamp(CircleSize - size / 2.0, 0, 100) : 0), ["crosshair_dot_outline_opacity"] = Circle || Dot && edge > 0 ? "1" : "0",
            ["crosshair_color_r"] = N(c.R), ["crosshair_color_g"] = N(c.G), ["crosshair_color_b"] = N(c.B), ["crosshair_outline_color_r"] = N(o.R), ["crosshair_outline_color_g"] = N(o.G), ["crosshair_outline_color_b"] = N(o.B),
            ["crosshair_pip_gap_static"] = Spread ? "false" : "true", ["crosshair_themed"] = "false",
        };
    }
    /// <summary>The same as commands for the game's console, to see a change while playing.</summary>
    public string Commands()
    {
        var l = On ? Values().Select(v => v.Key == "crosshair_themed" ? "citadel_crosshair_disable_hero_specific_crosshairs true" : $"citadel_{v.Key} {v.Value}").ToList() : [];
        if (MarkerOn) l.Add($"{Time} {N(Math.Clamp(MarkerTime, 50, 1000) / 1000.0)}"); return string.Join("; ", l);
    }
    public string Seconds => N(Math.Clamp(MarkerTime, 50, 1000) / 1000.0);

    public string Css()
    {
        var css = new StringBuilder(); if (On && Lines && !TopLine) css.Append("#TopPip,#TopPipOutline,#TopPipBlack{visibility: collapse;}"); if (!MarkerOn) return css.ToString();
        int w = Math.Clamp(MarkerLength, 2, 80), h = Math.Clamp(MarkerThickness, 1, 20), d = Math.Clamp(MarkerDistance, 2, 80);
        css.Append($".show_hit_marker .hit_marker{{background-color: {Rgb.Parse(MarkerColour).Hex};width: {w}px;height: {h}px;}}.show_crit_hit_marker .hit_marker{{background-color: {Rgb.Parse(CritColour).Hex};width: {w}px;height: {h}px;box-shadow: 0px 0px {(MarkerGlow ? 10 : 0)}px {(MarkerGlow ? Rgb.Parse(CritColour).Hex : "#00000000")};}}");
        foreach (var (id, turn, x, y) in new[] { ("TopLeft", 45, -d, -d), ("TopRight", -45, d, -d), ("BottomLeft", -45, -d, d), ("BottomRight", 45, d, d) }) css.Append($"#{id}HitMarker.hit_marker{{transform: rotateZ({turn}deg) translateX({x}px) translateY({y}px);}}");
        return css.ToString();
    }

    /// <summary>Ready-made shapes. Colours stay as they are.</summary>
    public static readonly (string Name, Action<Crosshair> Use)[] Shapes =
    [
        ("Cross", c => c.Shape(8, 2, 4)), ("Cross + Dot", c => c.Shape(8, 2, 5, dot: 3)), ("Small Cross", c => c.Shape(4, 2, 2)), ("T Shape", c => c.Shape(8, 2, 4, top: false)),
        ("Dot", c => c.Shape(0, 0, 0, dot: 6)), ("Circle", c => c.Shape(0, 0, 0, circle: 14)), ("Circle + Dot", c => c.Shape(0, 0, 0, dot: 4, circle: 14)), ("Long Lines", c => c.Shape(20, 1, 8)),
    ];
    /// <summary>
    /// What professional players use, from public lists. CS2: sizes and gaps in pixels as listed by tradeit.gg (28 Dec 2026), colours from
    /// turbosmurfs.gg (13 Oct 2026) and share codes. Valorant: read out of the players' own profile codes on wecoach.gg (18 Jul 2026).
    /// </summary>
    public static readonly (string Game, string Name, Action<Crosshair> Use)[] Pros =
    [
        ("CS2", "donk", c => c.Pro("#FFFF00", 2, 2, 1)), ("CS2", "ZywOo", c => c.Pro("#00FFFF", 2, 2, 2)), ("CS2", "m0NESY", c => c.Pro("#00FFFF", 2, 1, 1)),
        ("CS2", "NiKo", c => c.Pro("#00FFA9", 2, 3, 2)), ("CS2", "s1mple", c => c.Pro("#00E5FF", 2, 2, 1)), ("CS2", "ropz", c => c.Pro("#00FF00", 4, 1, 2)),
        ("Valorant", "TenZ", c => c.Pro("#00FFFF", 2, 2, 1)), ("Valorant", "aspas", c => c.Pro("#FFFFFF", 0, 0, 0, 1, 2)), ("Valorant", "Demon1", c => c.Pro("#FFFFFF", 3, 1, 2, 1)),
        ("Valorant", "Jinggg", c => c.Pro("#FF99FF", 3, 2, 2, 1)), ("Valorant", "Alfajer", c => c.Pro("#FFFFFF", 2, 2, 2)), ("Valorant", "f0rsakeN", c => c.Pro("#FFFFFF", 3, 2, 0)),
    ];
    void Pro(string colour, int length, int thick, int gap, int outline = 0, int dot = 0) { Shape(length, thick, gap, dot); Colour = colour; Opacity = 100; Outline = outline; OutlineColour = "#000000"; Spread = false; }
    void Shape(int length, int thick, int gap, int dot = 0, int circle = 0, bool top = true)
    {
        Lines = length > 0; TopLine = top; if (Lines) { Length = length; Thickness = thick; Gap = gap; }
        Dot = dot > 0; if (Dot) DotSize = dot; Circle = circle > 0; if (Circle) { CircleSize = circle; CircleThickness = 2; }
    }
    public Crosshair Clone() => (Crosshair)MemberwiseClone();
}

public sealed partial class PackBuilder
{
    void BuildCrosshair(Crosshair c)
    {
        const string f = "panorama/styles/ability_hud_elements/element_gun.vcss_c"; if (!c.ChangesFiles) return;
        try { output[f] = AppendCss(Bytes(f), c.Css()); } catch (InvalidDataException) { Warnings.Add("The game's crosshair style changed, so the hit marker was left as it is."); }
    }
}

/// <summary>
/// The player's own settings for Deadlock, kept by Steam per account. Only crosshair values are touched. What was there
/// before is written down first, and put back when the crosshair is switched off or DeadTint is removed.
/// </summary>
public sealed class PlayerSettings(string folder, string memory)
{
    public string Shapes => Path.Combine(folder, "remote", "cfg", "citadel_hero_settings.lst");
    public string Video => Path.Combine(folder, "local", "cfg", "video.txt");
    public string Machine => Path.Combine(folder, "local", "cfg", "machine_convars.vcfg");
    public static string DefaultMemory => Path.Combine(Path.GetDirectoryName(Settings.DefaultPath)!, "crosshair-before.json");

    /// <summary>The account that is signed in to Steam, or else the one that played last.</summary>
    public static PlayerSettings? Detect()
    {
        if (Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is not string steam || !Directory.Exists(Path.Combine(steam, "userdata"))) return null;
        var user = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess", "ActiveUser", null) is int id && id != 0 ? Path.Combine(steam, "userdata", ((uint)id).ToString(), "1422450") : null;
        user = Directory.Exists(user) ? user : Directory.GetDirectories(Path.Combine(steam, "userdata")).Select(d => Path.Combine(d, "1422450")).Where(Directory.Exists).OrderByDescending(d => File.GetLastWriteTimeUtc(Path.Combine(d, "local", "cfg", "machine_convars.vcfg"))).FirstOrDefault();
        return user == null ? null : new(Path.GetFullPath(user), DefaultMemory);
    }

    /// <summary>Call only while the game is closed, because it writes these files when it exits.</summary>
    public void Apply(Crosshair c, string citadel)
    {
        var want = new Dictionary<string, string>(); if (c.On) foreach (var (k, v) in c.Values()) want[k] = v; if (c.MarkerOn) want[Crosshair.Time] = c.Seconds;
        var all = Remembered(); var before = all.GetValueOrDefault(folder) ?? []; if (want.Count == 0 && before.Count == 0) return;
        var shapes = File.Exists(Shapes) ? File.ReadAllText(Shapes) : null; var stock = Path.Combine(citadel, "cfg", "citadel_hero_settings.lst"); if (shapes == null && c.On && File.Exists(stock)) shapes = File.ReadAllText(stock);
        var machine = File.Exists(Machine) ? File.ReadAllText(Machine) : null;
        if (c.On && shapes == null) throw new IOException("Deadlock has not saved any settings yet. Start the game once, close it, then press Apply again.");

        foreach (var k in want.Keys) if (!before.ContainsKey(k) && Read(k) is { } old) before[k] = old;
        if (before.Count > 0) { all[folder] = before; Remember(all); } // written down before anything changes
        foreach (var (k, v) in want) Put(k, v);
        foreach (var (k, v) in before.Where(b => !want.ContainsKey(b.Key)).ToList()) { Put(k, v); before.Remove(k); }
        if (shapes != null) Save(Shapes, shapes); if (machine != null) Save(Machine, machine);
        if (before.Count == 0) all.Remove(folder); Remember(all);

        string? Read(string k) => k == Crosshair.Time ? machine is null ? null : Regex.Match(machine, Line(k)) is { Success: true } m ? m.Groups["v"].Value : null : shapes is null ? null : ReadShape(shapes, k);
        void Put(string k, string v)
        {
            if (k != Crosshair.Time) { if (shapes != null) shapes = PutShape(shapes, k, v); return; }
            if (machine == null) return; machine = Regex.IsMatch(machine, Line(k)) ? Regex.Replace(machine, Line(k), m => m.Groups["a"].Value + v + "\"") : Regex.Replace(machine, @"(""convars""\s*\{[^\S\r\n]*)(\r?\n)", m => $"{m.Value}\t\t\"{k}\"\t\t\"{v}\"{m.Groups[2].Value}");
        }
    }
    public void Restore() => Apply(new(), "");

    static string Line(string k) => $@"(?<a>""{Regex.Escape(k)}""[ \t]+"")(?<v>[^""]*)""";
    // Heroes can have their own values further down, so only the shared "base" part counts.
    static (int From, int To) Base(string t)
    {
        var m = Regex.Match(t, @"^\s*base\s*=\s*\{[^\S\r\n]*\r?\n", RegexOptions.Multiline); var end = m.Success ? t.IndexOf('}', m.Index + m.Length) : -1;
        return end < 0 ? throw new InvalidDataException("Deadlock's crosshair file has a new format, so the crosshair was not changed.") : (m.Index + m.Length, end);
    }
    static string Value(string k) => $@"(?<a>^[ \t]*{Regex.Escape(k)} = "")(?<v>[^""]*)""";
    public static string? ReadShape(string t, string k) { var (a, b) = Base(t); return Regex.Match(t[a..b], Value(k), RegexOptions.Multiline) is { Success: true } m ? m.Groups["v"].Value : null; }
    public static string PutShape(string t, string k, string v)
    {
        var (a, b) = Base(t); var part = t[a..b]; var nl = t.Contains("\r\n") ? "\r\n" : "\n";
        return t[..a] + (ReadShape(t, k) == null ? $"\t\t{k} = \"{v}\"{nl}{part}" : Regex.Replace(part, Value(k), m => m.Groups["a"].Value + v + "\"", RegexOptions.Multiline)) + t[b..];
    }
    static void Save(string path, string text) { if (File.Exists(path) && File.ReadAllText(path) == text) return; Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, text, new UTF8Encoding(false)); }
    Dictionary<string, Dictionary<string, string>> Remembered() => File.Exists(memory) ? JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(memory)) ?? [] : [];
    void Remember(Dictionary<string, Dictionary<string, string>> all) { if (all.Count == 0) { File.Delete(memory); return; } Directory.CreateDirectory(Path.GetDirectoryName(memory)!); File.WriteAllText(memory, JsonSerializer.Serialize(all)); }
}
