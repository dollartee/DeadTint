namespace DeadTint.Core;

/// <summary>How a hero is painted: surface, second colour and glow.</summary>
public sealed class Look
{
    public const string Solid = "Solid", Original = "Original", Image = "Image", True = "True"; // True: untouched colours, only for the preview
    public const string GlowAll = "Body", GlowEdges = "Edges", GlowPattern = "Pattern";
    public static readonly string[] Textures = [Solid, Original, "Camo", "Carbon", "Stripes", "Hex", "Lava", "Galaxy", Image];

    public string Colour { get; set; } = "#00FF00";
    public string Texture { get; set; } = Solid;
    public string Second { get; set; } = "#101018";
    public string? ImageFile { get; set; }
    public int Glow { get; set; }                     // percent, 0 = off
    public string GlowArea { get; set; } = GlowAll;
    public string? GlowColour { get; set; }           // null = same as the hero colour
    public bool Flow { get; set; }                    // the glow drifts across the body

    public Look Clone() => (Look)MemberwiseClone();
    public Rgb Main => Rgb.Parse(Colour);
    public Rgb Glowing => Rgb.Parse(GlowColour, Colour);
    public bool IsPattern => Texture is not (Solid or Original or Image or True);
    /// <summary>Lighting the pattern needs a pattern; otherwise the whole body glows.</summary>
    public string Area => GlowArea == GlowPattern && !IsPattern ? GlowAll : GlowArea;

    // The same numbers feed the game's material and the preview.
    public float Scale => Glow <= 0 ? 0 : .1f + Glow / 100f * 1.9f;
    public const float EdgeExponent = .8f, EdgeBody = .16f; // EdgeBody: how much of the glow the body keeps (sRGB)
    public string PatternKey => Texture == Image ? "img_" + Patterns.FileKey(ImageFile) : IsPattern ? $"{Texture}_{Colour[1..]}_{Second[1..]}".ToLowerInvariant() : "";
}
