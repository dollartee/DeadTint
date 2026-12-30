using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace DeadTint.Core;

/// <summary>The quality options in Deadlock's video.txt. Resolution, window mode and graphics card stay untouched.</summary>
public static class Graphics
{
    static readonly string[] Keys = [.. "r_citadel_shader_quality r_citadel_ssao_quality r_effects_bloom r_post_bloom r_citadel_antialiasing r_citadel_upscaling r_depth_of_field r_texture_stream_mip_bias r_dashboard_render_quality r_citadel_fog_quality r_citadel_motion_blur r_citadel_shadow_quality mat_viewportscale shaderquality r_arealights".Split(' ')];
    static Regex Line(string k) => new($@"(?m)^(?<a>[ \t]*""setting\.{Regex.Escape(k)}""[ \t]+"")(?<v>[^""\r\n]*)""");

    public static Dictionary<string, string> Read(string text) => Keys.Select(k => (k, m: Line(k).Match(text))).Where(x => x.m.Success).ToDictionary(x => x.k, x => x.m.Groups["v"].Value);
    public static string Put(string text, IReadOnlyDictionary<string, string> set)
    {
        foreach (var k in Keys)
        {
            if (!set.TryGetValue(k, out var v) || !Regex.IsMatch(v, @"^(true|false|-?\d{1,4}(\.\d{1,10})?)$")) continue;
            if (Line(k).IsMatch(text)) { text = Line(k).Replace(text, m => m.Groups["a"].Value + v + "\"", 1); continue; }
            var end = text.LastIndexOf('}'); if (end >= 0) text = text.Insert(end, $"\t\"setting.{k}\"\t\t\"{v}\"{(text.Contains("\r\n") ? "\r\n" : "\n")}");
        }
        return text;
    }
    public static void Apply(string file, IReadOnlyDictionary<string, string> set)
    {
        if (!File.Exists(file)) throw new FileNotFoundException("Deadlock has not saved any graphics settings yet. Start the game once first.");
        var old = File.ReadAllText(file); var now = Put(old, set); if (now == old) return;
        if (!File.Exists(file + ".deadtint-backup")) File.Copy(file, file + ".deadtint-backup");
        File.WriteAllText(file, now, new UTF8Encoding(false));
    }
    /// <summary>Puts back the quality options from before the first preset.</summary>
    public static void Restore(string file)
    {
        var b = file + ".deadtint-backup"; if (!File.Exists(b) || !File.Exists(file)) return;
        File.WriteAllText(file, Put(File.ReadAllText(file), Read(File.ReadAllText(b))), new UTF8Encoding(false)); File.Delete(b);
    }
}
