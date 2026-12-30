using System.Text;
using System.Text.RegularExpressions;
using ValveKeyValue;
using ValveResourceFormat;
using ValveResourceFormat.ResourceTypes;

namespace DeadTint.Core;

/// <summary>Everything on the Performance page. Off means "leave as it is", so other mods keep their own values.</summary>
public sealed class Tweaks
{
    public int ViewRatio { get; set; } = Stock;        // r_aspectratio in percent, 178 = 16:9 = the game's own view
    public bool CumulativeDamage { get; set; }
    public bool ClothOff { get; set; }
    public bool RagdollsOff { get; set; }
    public bool HealthTicksOff { get; set; }
    public bool LighterEngine { get; set; }
    public bool SoundCap { get; set; }
    public bool FewerParticles { get; set; }
    public bool LowDetailMap { get; set; }
    public bool BrighterLight { get; set; }
    public bool HealthBars { get; set; }
    public string AllyHealth { get; set; } = "#2F9BFF";
    public string EnemyHealth { get; set; } = "#FFD400";
    public bool HealthNumbers { get; set; }

    public bool FogOff { get; set; }
    /// <summary>Engine lines taken over from another tool. The options above win over them.</summary>
    public Dictionary<string, string> Own { get; set; } = [];
    static readonly Regex OwnName = new(@"^[A-Za-z_][\w.]{1,80}$"), OwnValue = new(@"^[^\s""{}\\/]{1,60}$"), Refused = new(@"^(sv_|rcon|net_|con_)|cheat|wireframe|fullbright|drawothermodels", RegexOptions.IgnoreCase);
    /// <summary>Presets come from other people, so nothing for servers, networking or seeing more than the game shows.</summary>
    public static bool Allowed(string name, string value) => OwnName.IsMatch(name) && OwnValue.IsMatch(value) && !Refused.IsMatch(name);

    public const int Stock = 178, Widest = 260;
    /// <summary>Horizontal view in degrees for an aspect ratio in percent. The game shows 106 degrees at 16:9.</summary>
    public static double Degrees(int ratio) => 2 * Math.Atan(Math.Tan(53 * Math.PI / 180) * ratio / Stock) * 180 / Math.PI;

    public bool ChangesFiles => SoundCap || FewerParticles || LowDetailMap || BrighterLight || HealthBars || HealthNumbers;

    /// <summary>Lines for the ConVars part of gameinfo.gi.</summary>
    public SortedDictionary<string, string> Engine()
    {
        var d = new SortedDictionary<string, string>(StringComparer.Ordinal); foreach (var (k, v) in Own) if (Allowed(k, v)) d[k] = v; if (FogOff) d[GameInstall.Fog] = "0";
        if (ViewRatio > Stock) d["r_aspectratio"] = (Math.Min(ViewRatio, Widest) / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        if (CumulativeDamage) d["citadel_damage_text_cumulative_mode"] = "1";
        if (ClothOff) d["cloth_update"] = "false";
        if (RagdollsOff) d["cl_disable_ragdolls"] = "true";
        if (HealthTicksOff) d["citadel_unit_status_breakpoint_line_small_amt"] = "1000000";
        if (LighterEngine) foreach (var (k, v) in Lighter) d[k] = v;
        return d;
    }
    static readonly (string, string)[] Lighter =
    [
        ("r_drawropes", "false"), ("sc_clutter_enable", "false"), ("r_grass_quality", "0"), ("r_grass_start_fade", "0"), ("r_grass_end_fade", "0"), ("r_world_wind_strength", "0"),
        ("cl_show_splashes", "0"), ("fx_drawmetalspark", "false"), ("props_break_max_pieces_perframe", "0"), ("r_character_decal_resolution", "4"), ("ik_enable", "false"), ("animgraph_footlock_enabled", "false"),
    ];
}

public sealed partial class PackBuilder
{
    void BuildTweaks(Tweaks t, IProgress<string>? progress)
    {
        if (t.FewerParticles) { progress?.Report("Thinning out effects…"); BuildParticles(); }
        if (t.LowDetailMap) { progress?.Report("Shrinking map textures…"); BuildLowDetail(); }
        if (t.BrighterLight) BuildLight();
        if (t.SoundCap) BuildSoundCap();
        if (t.HealthBars || t.HealthNumbers) BuildHealthBars(t);
    }

    // Only decoration. Smoke, clouds, rings and beams stay, because they show where an ability is or block the view on purpose.
    static readonly Regex Decoration = new(@"(^|_)(sparks?|dust|debris|embers?|blood|gibs?|kickup|motes?|pebbles?|specks?|flecks?|chunks?)(_|\d|$)", RegexOptions.IgnoreCase);
    void BuildParticles()
    {
        var files = pak.Entries!["vpcf_c"].Select(e => e.GetFullPath()).Where(f => Regex.IsMatch(f, "^particles/(abilities|weapon_fx|upgrades|generic|npc|trooper|items|modifiers)/")).ToList(); var gate = new object(); var n = 0;
        Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2) }, f =>
        {
            byte[] b; lock (gate) b = Bytes(f);
            using var r = Open(b); if (!Refs(r).Any(IsDecoration)) return;
            if (r.DataBlock is not KeyValuesOrNTRO d || !d.Data.TryGetValue("m_Children", out var kids) || !kids.IsArray) return;
            var hit = false; foreach (var k in kids.Elements) if (Str(k, "m_ChildRef") is { } c && IsDecoration(c)) { k["m_bDisableChild"] = new KVObject(true); hit = true; }
            if (!hit) return; var done = SaveKv(b, r); lock (gate) { output[f] = done; n++; }
        });
        if (n == 0) Warnings.Add("No effects to thin out were found.");
        static bool IsDecoration(string f) => f.EndsWith(".vpcf") && Decoration.IsMatch(System.IO.Path.GetFileNameWithoutExtension(f));
    }

    /// <summary>Drops the largest sizes of map textures. The game's own smaller versions are already in the file.</summary>
    void BuildLowDetail()
    {
        var done = new HashSet<string>();
        foreach (var mat in MapMaterials())
        {
            if (KeepOnMap.IsMatch(mat) || output.ContainsKey(mat + "_c") || TryBytes(mat + "_c") is not { } mb) continue; // a map theme already replaced these
            using var r = Open(mb); if (r.DataBlock is not Material m) continue;
            foreach (var (slot, tex) in m.TextureParams)
            {
                if (!Regex.IsMatch(slot, "^g_t(Color|NormalRoughness)") || tex == "" || !done.Add(tex) || TryBytes(tex + "_c") is not { } tb) continue;
                if (TextureShrink.To(tb, slot.StartsWith("g_tColor") ? 256 : 128) is { } small) output[tex + "_c"] = small;
            }
        }
        if (!done.Any(t => output.ContainsKey(t + "_c"))) Warnings.Add("No map textures needed shrinking.");
    }

    void BuildLight()
    {
        const string f = "postprocessing/basepostprocess_deadlock.vpost_c";
        // Always from the game's own file: brightening another pack's brighter version would wash the picture out.
        var b = StockBytes(f); using var r = Open(b); var root = ((KeyValuesOrNTRO)r.DataBlock!).Data; var tone = root["m_toneMapParams"];
        root["m_bHasVignetteParams"] = new KVObject(false);
        tone["m_flExposureBias"] = new KVObject(tone["m_flExposureBias"].ToDouble() + .5);
        output[f] = SaveKv(b, r);
        foreach (var g in new[] { "lamp_glow_01", "storm_glow_01" }) if (TryBytes($"particles/environmental/{g}.vpcf_c") != null) output[$"particles/environmental/{g}.vpcf_c"] = StockBytes("particles/empty.vpcf_c");
    }

    void BuildSoundCap()
    {
        const string f = "soundstacks/soundstacks_citadel_base_3d.vsndstck_c"; var b = Bytes(f); using var r = Open(b);
        if (!Root(r).TryGetValue("citadel_base_3d", out var stack) || !stack.TryGetValue("operators", out var ops) || !ops.IsArray) { Warnings.Add("The sound system changed, so the update cap was left out."); return; }
        var list = ops.Elements.ToList(); if (list.Any(o => o.ContainsKey("input_wait_time") && !o.ContainsKey("input_execute") && Str(o, "operator") == "soundevent_control")) return; // another pack already does this (the game only waits for sounds out of range)
        var at = list.FindIndex(o => Str(o, "name") == "set_layer"); if (at < 0) { Warnings.Add("The sound system changed, so the update cap was left out."); return; }
        var cap = KVObject.Collection(); cap["name"] = new KVObject("deadtint_update_cap"); cap["operator"] = new KVObject("soundevent_control"); cap["input_wait_time"] = new KVObject("0.016000");
        list.Insert(at, cap); stack["operators"] = KVObject.Array(list); output[f] = SaveKv(b, r);
    }

    void BuildHealthBars(Tweaks t)
    {
        const string f = "panorama/styles/unit_status_v2.vcss_c"; var css = new StringBuilder();
        void Rule(string side, string part, string body) => css.Append($".player.{side} {part},.player .{side} {part},.{side} .player {part}{{{body}}}"); // heroes only
        if (t.HealthBars) { Rule("friend", "#unit_healthbar_lagging", $"wash-color: {Rgb.Parse(t.AllyHealth).Hex};"); Rule("enemy", "#unit_healthbar_lagging", $"wash-color: {Rgb.Parse(t.EnemyHealth).Hex};"); }
        if (t.HealthNumbers) Rule("enemy", "#UnitHealthbarValue", "visibility: visible;opacity: 1;");
        output[f] = AppendCss(Bytes(f), css.ToString());
    }
    /// <summary>A compiled stylesheet is a checksum, a name table and then the plain text.</summary>
    static byte[] AppendCss(byte[] file, string css)
    {
        using var r = Open(file); var p = (Panorama)r.DataBlock!; var data = file.AsSpan((int)p.Offset, (int)p.Size).ToArray(); var old = p.Data;
        var start = data.Length - old.Length; if (start < 6 || !data.AsSpan(start).SequenceEqual(old)) throw new System.IO.InvalidDataException("The game's stylesheet format changed.");
        byte[] text = [.. old, .. Encoding.UTF8.GetBytes(css)]; byte[] now = [.. data.AsSpan(0, start), .. text]; BitConverter.GetBytes(Crc(text)).CopyTo(now, 0);
        return ResourceFile.Rebuild(file, new Dictionary<string, byte[]> { ["DATA"] = now });
    }
    internal static uint Crc(ReadOnlySpan<byte> d) { var c = ~0u; foreach (var b in d) { c ^= b; for (var i = 0; i < 8; i++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320 : c >> 1; } return ~c; }
}

public static class TextureShrink
{
    /// <summary>Returns null when the texture is small enough already or stored in a way this does not handle.</summary>
    public static byte[]? To(byte[] file, int most)
    {
        using var r = new Resource(); r.Read(new System.IO.MemoryStream(file)); if (r.DataBlock is not Texture t) return null;
        int w = t.Width, h = t.Height, mips = t.NumMipLevels, d = FlatTexture.DataOffset(file), head = BitConverter.ToInt32(file, 0);
        var block = t.Format.ToString() switch { "DXT1" or "BC4" or "ATI1N" => 8, "DXT5" or "BC5" or "ATI2N" or "BC7" or "BC6H" => 16, _ => 0 };
        if (block == 0 || t.Depth != 1 || Math.Max(w, h) <= most || (t.Flags & VTexFlags.CUBE_TEXTURE) != 0) return null;
        int Size(int m) => Math.Max(1, (Math.Max(1, w >> m) + 3) / 4) * Math.Max(1, (Math.Max(1, h >> m) + 3) / 4) * block;
        if (Enumerable.Range(0, mips).Sum(Size) != file.Length - head) return null;
        var drop = 0; while (Math.Max(w, h) >> drop > most) drop++; if (drop >= mips) return null;
        var o = file[..(head + Enumerable.Range(drop, mips - drop).Sum(Size))]; // the smallest sizes come first
        BitConverter.GetBytes((ushort)Math.Max(1, w >> drop)).CopyTo(o, d + 20); BitConverter.GetBytes((ushort)Math.Max(1, h >> drop)).CopyTo(o, d + 22); o[d + 27] = (byte)(mips - drop); return o;
    }
}
