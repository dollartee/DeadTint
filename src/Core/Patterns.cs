using System.IO;
using SkiaSharp;

namespace DeadTint.Core;

/// <summary>Tiling surface patterns, drawn in code so no artwork has to be shipped.</summary>
public static class Patterns
{
    public const int Size = 512;

    /// <summary>0 = second colour, 1 = main colour. Repeats every 1.0 in both directions.</summary>
    public static float Value(string name, float u, float v)
    {
        u -= MathF.Floor(u); v -= MathF.Floor(v);
        switch (name)
        {
            case "Camo": return Step(Noise(u, v, 10, 11) * .65f + Noise(u, v, 20, 23) * .35f, .5f, .02f);
            case "Carbon":
            {
                // Twill weave: threads alternate over and under, two cells at a time.
                const int n = 64; float x = u * n, y = v * n; int cx = (int)x, cy = (int)y; var over = ((cx + cy) & 3) < 2;
                var t = over ? x - cx : y - cy; return .18f + (over ? .62f : .34f) * MathF.Sin(t * MathF.PI);
            }
            case "Stripes": { var t = (u + v) * 10; t -= MathF.Floor(t); return Step(MathF.Abs(t - .5f), .25f, .03f); }
            case "Hex":
            {
                // 21 x 24 cells is within 1% of regular hexagons and tiles exactly.
                float x = u * 21, y = v * 24 * .8660254f, best = 9, second = 9;
                for (var j = (int)(v * 24) - 1; j <= (int)(v * 24) + 2; j++) for (var i = (int)x - 1; i <= (int)x + 2; i++)
                { float dx = x - (i + ((j & 1) == 0 ? 0 : .5f)), dy = y - j * .8660254f, d = dx * dx + dy * dy; if (d < best) { second = best; best = d; } else if (d < second) second = d; }
                return 1 - Step(MathF.Sqrt(second) - MathF.Sqrt(best), .13f, .05f);
            }
            case "Lava":
            {
                var n = Noise(u, v, 9, 3) * .55f + Noise(u, v, 18, 7) * .3f + Noise(u, v, 36, 9) * .15f; var ridge = 1 - MathF.Abs(n - .5f) * 7;
                return Math.Clamp(ridge, 0, 1) * Math.Clamp(ridge, 0, 1);
            }
            case "Galaxy":
            {
                var n = Noise(u, v, 8, 31) * .6f + Noise(u, v, 17, 37) * .4f; var cloud = Math.Clamp((n - .42f) * 2.6f, 0, 1) * .75f;
                const int c = 40; int gx = (int)(u * c), gy = (int)(v * c); float sx = u * c - gx - .2f - .6f * Hash(gx, gy, 41), sy = v * c - gy - .2f - .6f * Hash(gx, gy, 43);
                var star = Hash(gx, gy, 47) > .72f ? Math.Clamp(1 - (sx * sx + sy * sy) * 60, 0, 1) : 0; return Math.Max(cloud, star);
            }
            case "Energy": return .3f + .7f * Math.Clamp((Noise(u, v, 4, 51) * .7f + Noise(u, v, 8, 53) * .3f - .35f) * 2.8f, 0, 1);
            default: return 1;
        }
    }
    static float Step(float x, float edge, float soft) { var t = Math.Clamp((x - edge + soft) / (2 * soft), 0, 1); return t * t * (3 - 2 * t); }
    static float Hash(int x, int y, int seed) { unchecked { var h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177); h = (h ^ h >> 13) * 1274126177; return ((h ^ h >> 16) & 0xFFFFFF) / 16777215f; } }
    static float Noise(float u, float v, int cells, int seed)
    {
        float x = u * cells, y = v * cells; int ix = (int)x, iy = (int)y; float fx = x - ix, fy = y - iy; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        float H(int a, int b) => Hash(a % cells, b % cells, seed);
        return (H(ix, iy) * (1 - fx) + H(ix + 1, iy) * fx) * (1 - fy) + (H(ix, iy + 1) * (1 - fx) + H(ix + 1, iy + 1) * fx) * fy;
    }

    public static SKColor[] Pixels(string name, Rgb main, Rgb second)
    {
        var p = new SKColor[Size * Size];
        Parallel.For(0, Size, y =>
        {
            for (var x = 0; x < Size; x++)
            {
                var t = Value(name, (x + .5f) / Size, (y + .5f) / Size); byte L(byte a, byte b) => (byte)MathF.Round(a + (b - a) * t);
                p[y * Size + x] = new(L(second.R, main.R), L(second.G, main.G), L(second.B, main.B));
            }
        });
        return p;
    }
    public static SKColor[] Mask(string name, float strength = 1)
    {
        var p = new SKColor[Size * Size];
        Parallel.For(0, Size, y => { for (var x = 0; x < Size; x++) { var t = (byte)MathF.Round(255 * strength * Value(name, (x + .5f) / Size, (y + .5f) / Size)); p[y * Size + x] = new(t, t, t); } });
        return p;
    }

    /// <summary>A picture chosen by the user, cropped to a square.</summary>
    public static SKColor[] FromFile(string? path)
    {
        if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("Choose a picture for the Image surface first.");
        if (!File.Exists(path)) throw new FileNotFoundException($"Picture not found: {path}");
        using var src = SKBitmap.Decode(path) ?? throw new InvalidDataException("That picture could not be read. Use a PNG, JPG or WEBP file.");
        var side = Math.Min(src.Width, src.Height);
        using var dst = new SKBitmap(new SKImageInfo(Size, Size, SKColorType.Bgra8888, SKAlphaType.Opaque)); using var c = new SKCanvas(dst); c.Clear(SKColors.Black);
        using var img = SKImage.FromBitmap(src); int ox = (src.Width - side) / 2, oy = (src.Height - side) / 2;
        c.DrawImage(img, new SKRect(ox, oy, ox + side, oy + side), new SKRect(0, 0, Size, Size), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        return dst.Pixels;
    }
    public static string FileKey(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "none";
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)))[..12].ToLowerInvariant();
    }
}
