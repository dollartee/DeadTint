using System.IO;
using System.Numerics;
using SkiaSharp;
using ValveResourceFormat.Blocks;
using ValveResourceFormat.ResourceTypes;

namespace DeadTint.Core;

/// <summary>Triangles and surface info for one hero.</summary>
public sealed class HeroMesh
{
    public sealed class Paint
    {
        public bool Hidden, KeepsTexture, CanGlow = true; public SKColor[]? Pixels; public int Width, Height;
        public SKColor Sample(Vector2 uv)
        {
            if (Pixels == null) return SKColors.White;
            int x = (int)((uv.X - MathF.Floor(uv.X)) * Width), y = (int)((uv.Y - MathF.Floor(uv.Y)) * Height);
            return Pixels[Math.Min(y, Height - 1) * Width + Math.Min(x, Width - 1)];
        }
    }
    public Vector3[] Positions = [], Normals = []; public Vector2[] Uvs = []; public int[] Indices = []; public byte[] TriangleMaterial = []; public Paint[] Materials = [];
    public Vector3 Centre; public float Height, Width;

    const int MostTriangles = 90_000;

    public static HeroMesh Load(Model model, Func<string, Paint?> material)
    {
        var shown = ulong.Parse(model.Data["m_nDefaultMeshGroupMask"].ToString()!); var masks = model.Data["m_refMeshGroupMasks"].Elements.Select(e => ulong.Parse(e.ToString()!)).ToArray();
        List<Mesh> meshes = [];
        for (var lod = 0; lod < 4; lod++) // the most detailed version that still turns smoothly
        {
            var l = model.GetEmbeddedMeshesForLod(lod).Where(m => m.MeshIndex >= masks.Length || (masks[m.MeshIndex] & shown) != 0).Select(m => m.Mesh).ToList();
            if (l.Count == 0) break; meshes = l; if (l.Sum(m => Calls(m).Sum(c => c["m_nIndexCount"].ToInt64())) / 3 <= MostTriangles) break;
        }
        if (meshes.Count == 0) throw new InvalidDataException("This hero has no model to preview");

        // The stored pose leaves guns and other props lying at the feet. Hide them, they get the same look as the body anyway.
        var boxes = meshes.ToDictionary(m => m, Box); var body = meshes.MaxBy(m => boxes[m].Hi.Z - boxes[m].Lo.Z)!; float tall = boxes[body].Hi.Z - boxes[body].Lo.Z;
        meshes.RemoveAll(m => m != body && (boxes[m].Lo.Z + boxes[m].Hi.Z) / 2 - boxes[body].Lo.Z < tall * .16f);

        var pos = new List<Vector3>(); var nor = new List<Vector3>(); var uv = new List<Vector2>(); var idx = new List<int>(); var tri = new List<byte>(); var mats = new List<Paint>(); var known = new Dictionary<string, int>();
        foreach (var mesh in meshes)
        {
            var bases = new Dictionary<int, int>();
            foreach (var c in Calls(mesh))
            {
                var name = Mesh.GetMaterialName(c); if (string.IsNullOrEmpty(name)) continue;
                if (!known.TryGetValue(name, out var mi)) { known[name] = mi = mats.Count; mats.Add(material(name) ?? new() { Hidden = true }); }
                if (mats[mi].Hidden) continue;
                var vb = c["m_vertexBuffers"].Elements.First()["m_hBuffer"].ToInt32(); var ib = mesh.VBIB.IndexBuffers[c["m_indexBuffer"]["m_hBuffer"].ToInt32()];
                if (!bases.TryGetValue(vb, out var start)) { bases[vb] = start = pos.Count; AddVertices(mesh.VBIB.VertexBuffers[vb], pos, nor, uv); }
                int first = c["m_nStartIndex"].ToInt32(), n = c["m_nIndexCount"].ToInt32(), size = (int)ib.ElementSizeInBytes, off = start + c["m_nBaseVertex"].ToInt32();
                for (var i = first; i < first + n; i++) idx.Add(off + (size == 2 ? BitConverter.ToUInt16(ib.Data, i * 2) : BitConverter.ToInt32(ib.Data, i * 4)));
                for (var i = 0; i < n / 3; i++) tri.Add((byte)mi);
            }
        }
        if (idx.Count == 0) throw new InvalidDataException("This hero has no model to preview");
        var h = new HeroMesh { Positions = [.. pos], Normals = [.. nor], Uvs = [.. uv], Indices = [.. idx], TriangleMaterial = [.. tri], Materials = [.. mats] };
        var used = h.Indices.Select(i => h.Positions[i]).ToArray(); Vector3 lo = used.Aggregate(Vector3.Min), hi = used.Aggregate(Vector3.Max);
        h.Centre = (lo + hi) / 2; h.Height = hi.Z - lo.Z; h.Width = 2 * used.Max(p => new Vector2(p.X - h.Centre.X, p.Y - h.Centre.Y).Length()); return h;
    }
    static (Vector3 Lo, Vector3 Hi) Box(Mesh m)
    {
        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        foreach (var b in m.VBIB.VertexBuffers) foreach (var f in b.InputLayoutFields) if (f.SemanticName == "POSITION") foreach (var p in VBIB.GetVector3AttributeArray(b, f)) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
        return (lo, hi);
    }
    static IEnumerable<ValveKeyValue.KVObject> Calls(Mesh m) => m.Data["m_sceneObjects"].Elements.SelectMany(o => o["m_drawCalls"].Elements);
    static void AddVertices(VBIB.OnDiskBufferData b, List<Vector3> pos, List<Vector3> nor, List<Vector2> uv)
    {
        VBIB.RenderInputLayoutField? F(string n) { foreach (var f in b.InputLayoutFields) if (f.SemanticName == n && f.SemanticIndex == 0) return f; return null; }
        var p = VBIB.GetVector3AttributeArray(b, F("POSITION") ?? throw new InvalidDataException("Mesh without positions")); pos.AddRange(p);
        if (F("NORMAL") is { } nf) nor.AddRange(nf.Format.ToString().StartsWith("R32G32B32") ? VBIB.GetVector3AttributeArray(b, nf) : VBIB.GetNormalTangentArray(b, nf).Item1); else nor.AddRange(new Vector3[p.Length]);
        if (F("TEXCOORD") is { } tf) uv.AddRange(VBIB.GetVector2AttributeArray(b, tf)); else uv.AddRange(new Vector2[p.Length]);
    }
}
