using System.Numerics;
using SkiaSharp;

namespace DeadTint.Core;

/// <summary>
/// Draws a hero on the processor. The glow uses the same formula and numbers as the game's own shader (see PackBuilder.AddGlow);
/// the room lighting is a simple stand-in.
/// </summary>
public sealed class Renderer
{
    /// <summary>A look with its pictures ready to sample.</summary>
    public sealed class Skin
    {
        public readonly Look Look; readonly SKColor[]? picture; readonly float[]? mask;
        public Skin(Look l)
        {
            Look = l.Clone();
            if (l.Texture == Look.Image) picture = Patterns.FromFile(l.ImageFile); else if (l.IsPattern) picture = Patterns.Pixels(l.Texture, l.Main, Rgb.Parse(l.Second));
            var m = l.Glow <= 0 ? null : l.Area == Look.GlowPattern ? l.Texture : l.Flow ? "Energy" : null;
            if (m != null) mask = [.. Patterns.Mask(m).Select(c => c.Red / 255f)];
            Body = Lin(l.Main); GlowTint = Lin(l.Glowing);
        }
        internal readonly Vector3 Body, GlowTint;
        internal Vector3 Albedo(Vector2 uv) => picture == null ? Body : Lin(picture[At(uv)]);
        internal float Mask(Vector2 uv, float time) => mask == null ? 1 : mask[At(uv + (Look.Flow ? new Vector2(.06f, .14f) * time : default))];
        static int At(Vector2 uv) { const int n = Patterns.Size; return Math.Min((int)((uv.Y - MathF.Floor(uv.Y)) * n), n - 1) * n + Math.Min((int)((uv.X - MathF.Floor(uv.X)) * n), n - 1); }
    }

    static readonly float[] ToLinear = [.. Enumerable.Range(0, 256).Select(i => FlatTexture.Linear((byte)i))];
    static readonly byte[] ToSrgb = [.. Enumerable.Range(0, 4097).Select(i => { var x = i / 4096f; return (byte)MathF.Round(255 * (x <= .0031308f ? x * 12.92f : 1.055f * MathF.Pow(x, 1 / 2.4f) - .055f)); })];
    static Vector3 Lin(SKColor c) => new(ToLinear[c.Red], ToLinear[c.Green], ToLinear[c.Blue]);
    static Vector3 Lin(Rgb c) => new(ToLinear[c.R], ToLinear[c.G], ToLinear[c.B]);
    static readonly float EdgeBody = FlatTexture.Linear((byte)(Look.EdgeBody * 255));
    static readonly Vector3 Key = Vector3.Normalize(new(-.45f, .6f, .66f)), Fill = Vector3.Normalize(new(.8f, .15f, .45f));

    const int SS = 2, Bands = 32;
    Vector3[] view = [], normal = []; float[] depth = []; int[] hit = []; Vector2[] bary = []; Vector3[] small = [], blur = [];

    /// <param name="old">Skin above the paint line, or null when nothing is being repainted.</param>
    /// <param name="line">Paint line from 0 (feet) to 1 (head).</param>
    public void Render(HeroMesh m, Skin skin, Skin? old, float line, float yaw, float pitch, float zoom, float time, int w, int h, Span<int> output)
    {
        int W = w * SS, H = h * SS, n = W * H; if (output.Length < w * h) throw new ArgumentException("Output is too small");
        if (depth.Length != n) { depth = new float[n]; hit = new int[n]; bary = new Vector2[n]; }
        if (view.Length != m.Positions.Length) { view = new Vector3[m.Positions.Length]; normal = new Vector3[m.Positions.Length]; }
        Array.Clear(depth); Array.Fill(hit, -1);

        // Camera space: x right, y up, z towards the camera. Heroes face +X in the game.
        float sy = MathF.Sin(yaw), cy = MathF.Cos(yaw), sp = MathF.Sin(pitch), cp = MathF.Cos(pitch);
        Vector3 Turn(Vector3 v) { float f = v.X * cy - v.Y * sy, r = v.X * sy + v.Y * cy; return new(r, v.Z * cp - f * sp, f * cp + v.Z * sp); }
        float dist = m.Height * 3.4f, focal = dist * zoom * Math.Min(.8f * H / m.Height, 1.05f * W / m.Width);
        Parallel.For(0, 16, k =>
        {
            for (int i = (int)((long)m.Positions.Length * k / 16), e = (int)((long)m.Positions.Length * (k + 1) / 16); i < e; i++)
            { var p = Turn(m.Positions[i] - m.Centre); var iz = 1 / (dist - p.Z); view[i] = new(W * .5f + p.X * focal * iz, H * .5f - p.Y * focal * iz, iz); normal[i] = Turn(m.Normals[i]); }
        });

        int[] ix = m.Indices; Vector3[] v = view;
        Parallel.For(0, Bands, b =>
        {
            int top = H * b / Bands, bottom = H * (b + 1) / Bands;
            for (var t = 0; t < ix.Length; t += 3)
            {
                ref var a = ref v[ix[t]]; ref var q = ref v[ix[t + 1]]; ref var c = ref v[ix[t + 2]];
                float y0 = Math.Min(a.Y, Math.Min(q.Y, c.Y)), y1 = Math.Max(a.Y, Math.Max(q.Y, c.Y)); if (y1 < top || y0 >= bottom) continue;
                var area = (q.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (q.Y - a.Y); if (area == 0) continue; var inv = 1 / area;
                int xa = Math.Max(0, (int)Math.Min(a.X, Math.Min(q.X, c.X))), xb = Math.Min(W - 1, (int)Math.Max(a.X, Math.Max(q.X, c.X)) + 1), ya = Math.Max(top, (int)y0), yb = Math.Min(bottom - 1, (int)y1 + 1);
                for (var y = ya; y <= yb; y++) for (var x = xa; x <= xb; x++)
                {
                    float px = x + .5f, py = y + .5f, w1 = ((px - a.X) * (c.Y - a.Y) - (c.X - a.X) * (py - a.Y)) * inv, w2 = ((q.X - a.X) * (py - a.Y) - (px - a.X) * (q.Y - a.Y)) * inv, w0 = 1 - w1 - w2;
                    if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                    var z = w0 * a.Z + w1 * q.Z + w2 * c.Z; var o = y * W + x; if (z <= depth[o]) continue;
                    var mat = m.Materials[m.TriangleMaterial[t / 3]];
                    if (mat.KeepsTexture && mat.Sample(Mix(m.Uvs, ix, t, w0, w1, w2)).Alpha < 110) continue; // holes in cut-out parts
                    depth[o] = z; hit[o] = t; bary[o] = new(w1, w2);
                }
            }
        });

        // Shade, then average the samples of every pixel.
        const int G = 8; int gw = w / G + 2, gh = h / G + 2; if (small.Length != gw * gh) { small = new Vector3[gw * gh]; blur = new Vector3[gw * gh]; } Array.Clear(small);
        var pixels = new Vector4[w * h]; var lit = new Vector3[w * h]; float feet = m.Centre.Z - m.Height / 2, paint = feet + line * m.Height * 1.08f;
        Parallel.For(0, h, y =>
        {
            for (var x = 0; x < w; x++)
            {
                Vector3 sum = default, em = default; var cover = 0;
                for (var s = 0; s < SS * SS; s++)
                {
                    var o = (y * SS + s / SS) * W + x * SS + s % SS; var t = hit[o]; if (t < 0) continue; cover++;
                    float b1 = bary[o].X, b2 = bary[o].Y, b0 = 1 - b1 - b2; var uv = Mix(m.Uvs, ix, t, b0, b1, b2); var mat = m.Materials[m.TriangleMaterial[t / 3]];
                    var nn = normal[ix[t]] * b0 + normal[ix[t + 1]] * b1 + normal[ix[t + 2]] * b2; nn = nn.LengthSquared() < 1e-6f ? Vector3.UnitZ : Vector3.Normalize(nn); if (nn.Z < 0) nn = -nn;
                    var use = skin; var seam = 0f;
                    if (old != null) { var z = m.Positions[ix[t]].Z * b0 + m.Positions[ix[t + 1]].Z * b1 + m.Positions[ix[t + 2]].Z * b2; if (z > paint) use = old; else seam = Math.Clamp(1 - (paint - z) / (m.Height * .05f), 0, 1); }
                    var (c, e) = Shade(use, mat, uv, nn, time); if (seam > 0) e += seam * seam * 1.2f * (skin.Body * .6f + new Vector3(.4f)); sum += c + e; em += e;
                }
                if (cover == 0) continue;
                pixels[y * w + x] = new(sum / (SS * SS), cover / (float)(SS * SS)); lit[y * w + x] = em / (SS * SS);
            }
        });
        for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) { var e = lit[y * w + x]; if (e != default) small[(y / G + 1) * gw + x / G + 1] += Vector3.Min(e, new(3)) / (G * G); }
        for (var pass = 0; pass < 3; pass++) { Blur(small, blur, gw, gh, 1, 0); Blur(blur, small, gw, gh, 0, 1); }

        var ptr = output[..(w * h)].ToArray();
        Parallel.For(0, h, y =>
        {
            for (var x = 0; x < w; x++)
            {
                float fx = (x + .5f) / G + .5f, fy = (y + .5f) / G + .5f; int gx = (int)fx, gy = (int)fy; fx -= gx; fy -= gy; var i = gy * gw + gx;
                var halo = Vector3.Lerp(Vector3.Lerp(small[i], small[Math.Min(i + 1, small.Length - 1)], fx), Vector3.Lerp(small[Math.Min(i + gw, small.Length - 1)], small[Math.Min(i + gw + 1, small.Length - 1)], fx), fy) * .55f;
                var p = pixels[y * w + x]; var c = Tone(new Vector3(p.X, p.Y, p.Z) + halo); int r = Out(c.X), g = Out(c.Y), b = Out(c.Z);
                var al = Math.Max((int)(p.W * 255), Math.Max(r, Math.Max(g, b))); ptr[y * w + x] = al << 24 | r << 16 | g << 8 | b;
            }
        });
        ptr.CopyTo(output);
        // Bright colours keep their hue and only drift a little towards white.
        static Vector3 Tone(Vector3 c) { var max = Math.Max(c.X, Math.Max(c.Y, c.Z)); return max <= 1 ? c : Vector3.Lerp(c / max, Vector3.One, Math.Min(.35f, (max - 1) * .16f)); }
        static int Out(float v) { return ToSrgb[(int)(Math.Clamp(v, 0, 1) * 4096)]; }
    }
    static Vector2 Mix(Vector2[] u, int[] ix, int t, float a, float b, float c) => u[ix[t]] * a + u[ix[t + 1]] * b + u[ix[t + 2]] * c;

    static (Vector3 Colour, Vector3 Light) Shade(Skin s, HeroMesh.Paint mat, Vector2 uv, Vector3 n, float time)
    {
        var l = s.Look; Vector3 albedo;
        if (l.Texture == Look.True) albedo = Lin(mat.Sample(uv)); else if (l.Texture == Look.Original || mat.KeepsTexture) { var t = Lin(mat.Sample(uv)); albedo = s.Body * Math.Min(1, 1.6f * Vector3.Dot(t, new(.2126f, .7152f, .0722f))); }
        else albedo = s.Albedo(uv);
        float mask = 0, scale = 0;
        if (l.Glow > 0 && mat.CanGlow)
        {
            mask = s.Mask(uv, time); scale = l.Scale; var f = 1f;
            if (l.Area == Look.GlowEdges) f = float.Lerp(EdgeBody, 1, Math.Clamp(1 - MathF.Pow(Math.Max(0, n.Z), Look.EdgeExponent), 0, 1));
            albedo = Vector3.Lerp(albedo * float.Lerp(1, f, mask), s.GlowTint * f, mask * Math.Min(1, scale));
        }
        // Soft two-step light like the game's, plus a cool fill and a thin rim.
        float k = Vector3.Dot(n, Key) * .5f + .5f, step = Math.Clamp((k - .42f) / .22f, 0, 1); step = step * step * (3 - 2 * step);
        var light = new Vector3(.34f, .36f, .44f) + new Vector3(.72f, .69f, .64f) * step + new Vector3(.10f, .13f, .2f) * Math.Max(0, Vector3.Dot(n, Fill)); var rim = MathF.Pow(1 - Math.Max(0, n.Z), 4) * .16f * step;
        return (albedo * light + new Vector3(rim), albedo * (mask * scale));
    }
    static void Blur(Vector3[] a, Vector3[] b, int w, int h, int dx, int dy)
    {
        ReadOnlySpan<float> k = [.4f, .24f, .06f];
        for (var y = 0; y < h; y++) for (var x = 0; x < w; x++)
        { var s = a[y * w + x] * k[0]; for (var i = 1; i < 3; i++) s += (a[Math.Min(y + dy * i, h - 1) * w + Math.Min(x + dx * i, w - 1)] + a[Math.Max(y - dy * i, 0) * w + Math.Max(x - dx * i, 0)]) * k[i]; b[y * w + x] = s; }
    }
}
