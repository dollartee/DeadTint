using System.IO;

namespace DeadTint.Core;

/// <summary>Turns the game's own 4x4 textures into solid colours by swapping their compressed blocks.</summary>
public static class FlatTexture
{
    ref struct Bits(Span<byte> b)
    {
        readonly Span<byte> b = b; int p = 0;
        public void Put(uint v, int n) { for (var i = 0; i < n; i++, p++) if ((v >> i & 1) != 0) b[p >> 3] |= (byte)(1 << (p & 7)); }
    }

    /// <summary>BC7 mode 5, every pixel on index 1 so each channel can be hit exactly.</summary>
    public static byte[] Bc7(byte r, byte g, byte b, byte a)
    {
        static (uint, uint) Ends(byte v)
        {
            (uint, uint) best = default; var err = int.MaxValue;
            for (uint lo = 0; lo < 128; lo++) for (uint hi = lo; hi < 128 && hi <= lo + 3; hi++)
            {
                int x = (int)(lo << 1 | lo >> 6), y = (int)(hi << 1 | hi >> 6);
                var e = Math.Abs(((64 - 21) * x + 21 * y + 32 >> 6) - v);
                if (e < err) { err = e; best = (lo, hi); }
            }
            return best;
        }
        var block = new byte[16]; var w = new Bits(block);
        w.Put(1u << 5, 6); w.Put(0, 2);
        foreach (var c in new[] { r, g, b }) { var (lo, hi) = Ends(c); w.Put(lo, 7); w.Put(hi, 7); }
        w.Put(a, 8); w.Put(a, 8);
        for (var n = 0; n < 2; n++) { w.Put(1, 1); for (var i = 1; i < 16; i++) w.Put(1, 2); }
        return block;
    }

    /// <summary>BC6H unsigned, mode 11, solid linear colour.</summary>
    public static byte[] Bc6(float r, float g, float b)
    {
        static uint End(float v)
        {
            int want = BitConverter.HalfToUInt16Bits((Half)Math.Max(0, v)), err = int.MaxValue; uint best = 0;
            for (uint q = 0; q < 1024; q++)
            {
                var u = q == 0 ? 0 : q == 1023 ? 0xFFFF : (q << 16) + 0x8000 >> 10;
                var e = Math.Abs((int)(u * 31 >> 6) - want);
                if (e < err) { err = e; best = q; }
            }
            return best;
        }
        var block = new byte[16]; var w = new Bits(block);
        uint er = End(r), eg = End(g), eb = End(b);
        w.Put(3, 5);
        for (var i = 0; i < 2; i++) { w.Put(er, 10); w.Put(eg, 10); w.Put(eb, 10); }
        return block;
    }

    public static float Linear(byte v) { var x = v / 255f; return x <= .04045f ? x / 12.92f : MathF.Pow((x + .055f) / 1.055f, 2.4f); }

    /// <summary>Template: a 4x4 BC7 texture with a 1024-byte fallback image made of the same block.</summary>
    public static byte[] Colour(byte[] template, byte r, byte g, byte b, byte a = 255)
    {
        var f = (byte[])template.Clone();
        var block = Bc7(r, g, b, a);
        block.CopyTo(f, f.Length - 16);
        // DATA layout: extra-data table at +32 (offset, count), entries of (type, offset, size). Type 1 is the fallback image.
        var d = DataOffset(f); var found = false;
        int table = d + 32 + BitConverter.ToInt32(f, d + 32), count = BitConverter.ToInt32(f, d + 36);
        for (var i = 0; i < count; i++)
        {
            var e = table + 12 * i;
            if (BitConverter.ToInt32(f, e) != 1) continue;
            int start = e + 4 + BitConverter.ToInt32(f, e + 4), size = BitConverter.ToInt32(f, e + 8);
            for (var o = 0; o + 16 <= size; o += 16) block.CopyTo(f, start + o);
            found = true;
        }
        if (!found) throw new InvalidDataException("The flat texture template changed in a game update");
        // reflectivity floats sit 12 bytes into the DATA block
        BitConverter.GetBytes(Linear(r)).CopyTo(f, d + 4);
        BitConverter.GetBytes(Linear(g)).CopyTo(f, d + 8);
        BitConverter.GetBytes(Linear(b)).CopyTo(f, d + 12);
        return f;
    }

    /// <summary>Template: a 4x4 BC6H cubemap, six blocks at the end of the file.</summary>
    public static byte[] SkyCube(byte[] template, Rgb c)
    {
        var f = (byte[])template.Clone(); var block = Bc6(Linear(c.R), Linear(c.G), Linear(c.B));
        for (var i = 1; i <= 6; i++) block.CopyTo(f, f.Length - 16 * i);
        return f;
    }

    internal static int DataOffset(byte[] f)
    {
        int table = 8 + BitConverter.ToInt32(f, 8), n = BitConverter.ToInt32(f, 12);
        for (var i = 0; i < n; i++)
        {
            var p = table + 12 * i;
            if (f[p] == 'D' && f[p + 1] == 'A' && f[p + 2] == 'T' && f[p + 3] == 'A') return p + 4 + BitConverter.ToInt32(f, p + 4);
        }
        throw new InvalidDataException("No DATA block");
    }
}

/// <summary>Writes full-size pictures in the game's texture format, using one of its own small textures as the frame.</summary>
public static class PictureTexture
{
    static readonly int[] W = [0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64];

    /// <summary>BC7 mode 6: one colour line per 4x4 block, 16 steps.</summary>
    static void Block(ReadOnlySpan<SkiaSharp.SKColor> px, Span<byte> o)
    {
        float mr = 0, mg = 0, mb = 0; foreach (var c in px) { mr += c.Red; mg += c.Green; mb += c.Blue; } mr /= 16; mg /= 16; mb /= 16;
        float rr = 0, gg = 0, bb = 0, rg = 0, rb = 0, gb = 0;
        foreach (var c in px) { float r = c.Red - mr, g = c.Green - mg, b = c.Blue - mb; rr += r * r; gg += g * g; bb += b * b; rg += r * g; rb += r * b; gb += g * b; }
        float x = rr >= gg && rr >= bb ? 1 : 0, y = x == 0 && gg >= bb ? 1 : 0, z = x == 0 && y == 0 ? 1 : 0;
        for (var i = 0; i < 6; i++) { float a = rr * x + rg * y + rb * z, b = rg * x + gg * y + gb * z, c = rb * x + gb * y + bb * z, l = MathF.Sqrt(a * a + b * b + c * c); if (l < 1e-6f) break; x = a / l; y = b / l; z = c / l; }
        float lo = float.MaxValue, hi = float.MinValue; Span<float> t = stackalloc float[16];
        for (var i = 0; i < 16; i++) { t[i] = (px[i].Red - mr) * x + (px[i].Green - mg) * y + (px[i].Blue - mb) * z; lo = Math.Min(lo, t[i]); hi = Math.Max(hi, t[i]); }
        if (rr + gg + bb < .5f) lo = hi = 0;
        Span<int> idx = stackalloc int[16]; var span = hi - lo;
        for (var i = 0; i < 16; i++) { var w = span <= 0 ? 0 : (t[i] - lo) / span * 64; var best = 0; for (var k = 1; k < 16; k++) if (Math.Abs(W[k] - w) < Math.Abs(W[best] - w)) best = k; idx[i] = best; }
        if (idx[0] > 7) { (lo, hi) = (hi, lo); for (var i = 0; i < 16; i++) idx[i] = 15 - idx[i]; } // the first index has only three bits
        Span<int> e0 = stackalloc int[4], e1 = stackalloc int[4];
        int p0 = End(mr + x * lo, mg + y * lo, mb + z * lo, e0), p1 = End(mr + x * hi, mg + y * hi, mb + z * hi, e1);
        ulong a0 = 1UL << 6, a1 = 0; var pos = 7;
        void Put(ref ulong l, ref ulong h, uint v, int n) { for (var i = 0; i < n; i++, pos++) if ((v >> i & 1) != 0) { if (pos < 64) l |= 1UL << pos; else h |= 1UL << pos - 64; } }
        for (var c = 0; c < 4; c++) { Put(ref a0, ref a1, (uint)e0[c], 7); Put(ref a0, ref a1, (uint)e1[c], 7); }
        Put(ref a0, ref a1, (uint)p0, 1); Put(ref a0, ref a1, (uint)p1, 1);
        for (var i = 0; i < 16; i++) Put(ref a0, ref a1, (uint)idx[i], i == 0 ? 3 : 4);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(o, a0); System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(o[8..], a1);

        static int End(float r, float g, float b, Span<int> e)
        {
            // Every channel shares the lowest bit, so try both and keep the closer one.
            int best = 0; var err = float.MaxValue;
            for (var p = 0; p < 2; p++) { var s = 0f; foreach (var v in (ReadOnlySpan<float>)[r, g, b]) { var q = Math.Clamp((int)MathF.Round((v - p) / 2), 0, 127); s += MathF.Abs(q * 2 + p - Math.Clamp(v, 0, 255)); } if (s < err) { err = s; best = p; } }
            float[] all = [r, g, b, 255]; for (var i = 0; i < 4; i++) e[i] = Math.Clamp((int)MathF.Round((all[i] - best) / 2), 0, 127); return best;
        }
    }
    static byte[] Encode(SkiaSharp.SKColor[] px, int size)
    {
        var n = size / 4; var o = new byte[n * n * 16];
        Parallel.For(0, n, y => { Span<SkiaSharp.SKColor> b = stackalloc SkiaSharp.SKColor[16]; for (var x = 0; x < n; x++) { for (var i = 0; i < 16; i++) b[i] = px[(y * 4 + i / 4) * size + x * 4 + i % 4]; Block(b, o.AsSpan((y * n + x) * 16, 16)); } });
        return o;
    }
    static SkiaSharp.SKColor[] Half(SkiaSharp.SKColor[] p, int size)
    {
        var n = size / 2; var o = new SkiaSharp.SKColor[n * n];
        for (var y = 0; y < n; y++) for (var x = 0; x < n; x++)
        { SkiaSharp.SKColor a = p[2 * y * size + 2 * x], b = p[2 * y * size + 2 * x + 1], c = p[(2 * y + 1) * size + 2 * x], d = p[(2 * y + 1) * size + 2 * x + 1]; o[y * n + x] = new((byte)(a.Red + b.Red + c.Red + d.Red + 2 >> 2), (byte)(a.Green + b.Green + c.Green + d.Green + 2 >> 2), (byte)(a.Blue + b.Blue + c.Blue + d.Blue + 2 >> 2)); }
        return o;
    }

    public static byte[] Build(byte[] template, SkiaSharp.SKColor[] pixels, int size)
    {
        // Average colour first: it fills the header and doubles as a check that the template still has the known layout.
        long r = 0, g = 0, b = 0; foreach (var c in pixels) { r += c.Red; g += c.Green; b += c.Blue; }
        var f = FlatTexture.Colour(template, (byte)(r / pixels.Length), (byte)(g / pixels.Length), (byte)(b / pixels.Length));
        int head = BitConverter.ToInt32(f, 0), d = FlatTexture.DataOffset(f);
        if (f.Length != head + 16 || BitConverter.ToUInt16(f, d + 20) != 4 || BitConverter.ToUInt16(f, d + 22) != 4 || f[d + 27] != 1) throw new InvalidDataException("The texture template changed in a game update");
        var mips = new List<byte[]>(); byte[]? small = null;
        for (var (p, s) = (pixels, size); ; (p, s) = (Half(p, s), s / 2)) { var e = Encode(p, s); mips.Add(e); if (s == 32) small = e; if (s == 4) break; }
        BitConverter.GetBytes((ushort)size).CopyTo(f, d + 20); BitConverter.GetBytes((ushort)size).CopyTo(f, d + 22); f[d + 27] = (byte)mips.Count;
        int table = d + 32 + BitConverter.ToInt32(f, d + 32), count = BitConverter.ToInt32(f, d + 36);
        for (var i = 0; i < count; i++) { var e = table + 12 * i; if (BitConverter.ToInt32(f, e) == 1 && BitConverter.ToInt32(f, e + 8) == small!.Length) small.CopyTo(f, e + 4 + BitConverter.ToInt32(f, e + 4)); }
        mips.Reverse(); // the file stores the smallest size first
        return [.. f.AsSpan(0, head), .. mips.SelectMany(m => m)];
    }
}
