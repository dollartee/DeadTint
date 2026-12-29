using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace DeadTint.Core;

/// <summary>Rewrites single blocks of a compiled Source 2 file and leaves every other byte alone.</summary>
public static class ResourceFile
{
    public static byte[] Rebuild(byte[] file, IReadOnlyDictionary<string, byte[]> replace, byte[]? trailing = null)
    {
        var size = BinaryPrimitives.ReadUInt32LittleEndian(file);
        var table = 8 + (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(8));
        var count = (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(12));
        var blocks = new List<(byte[] Tag, byte[] Data)>();
        for (var i = 0; i < count; i++)
        {
            var p = table + i * 12;
            var tag = file[p..(p + 4)];
            var off = p + 4 + (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(p + 4));
            var len = (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(p + 8));
            blocks.Add((tag, replace.TryGetValue(Encoding.ASCII.GetString(tag), out var d) ? d : file[off..(off + len)]));
        }
        foreach (var k in replace.Keys)
            if (!blocks.Any(b => Encoding.ASCII.GetString(b.Tag) == k)) throw new InvalidDataException($"File has no {k} block");

        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(0u);
        w.Write(file.AsSpan(4, 4));
        w.Write(8u);
        w.Write((uint)count);
        w.Write(new byte[12 * count]);
        for (var i = 0; i < count; i++)
        {
            while (ms.Length % 16 != 0) w.Write((byte)0);
            var pos = (int)ms.Length;
            w.Write(blocks[i].Data);
            ms.Position = 16 + i * 12;
            w.Write(blocks[i].Tag);
            w.Write((uint)(pos - (16 + i * 12 + 4)));
            w.Write((uint)blocks[i].Data.Length);
            ms.Position = ms.Length;
        }
        ms.Position = 0;
        w.Write((uint)ms.Length);
        ms.Position = ms.Length;
        w.Write(trailing ?? file[(int)Math.Min(size, file.Length)..]);
        return ms.ToArray();
    }

    /// <summary>MurmurHash64B, the id Source 2 uses for referenced resources.</summary>
    public static ulong ResourceId(string name)
    {
        const uint m = 0x5bd1e995;
        var k = Encoding.UTF8.GetBytes(name);
        int l = k.Length, i = 0;
        uint h1 = 0xEDABCDEF ^ (uint)l, h2 = 0;
        static uint Mix(uint x) { unchecked { x *= m; x ^= x >> 24; return x * m; } }
        uint Next() { var v = BinaryPrimitives.ReadUInt32LittleEndian(k.AsSpan(i)); i += 4; l -= 4; return v; }
        unchecked
        {
            while (l >= 8) { h1 = h1 * m ^ Mix(Next()); h2 = h2 * m ^ Mix(Next()); }
            if (l >= 4) h1 = h1 * m ^ Mix(Next());
            if (l > 0)
            {
                uint t = 0;
                for (var j = 0; j < l; j++) t |= (uint)k[i + j] << (8 * j);
                h2 = (h2 ^ t) * m;
            }
            h1 = (h1 ^ h2 >> 18) * m; h2 = (h2 ^ h1 >> 22) * m;
            h1 = (h1 ^ h2 >> 17) * m; h2 = (h2 ^ h1 >> 19) * m;
        }
        return (ulong)h1 << 32 | h2;
    }
}
