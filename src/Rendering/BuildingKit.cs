using System.Numerics;
using System.Text.Json;

namespace Alone.Rendering;

/// <summary>
/// The pieces of Quaternius' Medieval Village MegaKit (CC0, assets/quaternius/village: walls,
/// floors, roofs, doors...) read in the block layout (<see cref="Stride"/> floats a vertex: the
/// object layout, then u, v and the layer of its material's picture in <see cref="KitAtlas"/>), so
/// the block shader draws them with their textures: the stonework, the plaster, the grain of the
/// beams and the tiles, which gave the houses their character (with a single colour a triangle,
/// tried first, "un giocattolo", the user said). See-through materials (window glass, leaves) are
/// left out. Pieces are read once.
/// </summary>
public static class BuildingKit
{
    public static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "assets", "quaternius", "village");
    public const int Stride = StaticModel.Stride + 3;
    private static readonly Dictionary<string, List<float>> Pieces = new();

    /// <summary>The piece called <paramref name="name"/> (the pack's file name), in its own units: metres for a figure of about 1.8 m.</summary>
    public static List<float> Piece(string name)
    {
        lock (Pieces)
        {
            if (!Pieces.TryGetValue(name, out var piece)) Pieces[name] = piece = Read(Path.Combine(Folder, name + ".gltf"));
            return piece;
        }
    }

    private static List<float> Read(string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(file));
        var root = document.RootElement;
        byte[] buffer = File.ReadAllBytes(Path.Combine(Folder, root.GetProperty("buffers")[0].GetProperty("uri").GetString()!));
        var views = root.GetProperty("bufferViews");
        var accessors = root.GetProperty("accessors");
        (int Offset, int Count, int Stride, int Type) Accessor(int index, int bytes)
        {
            var accessor = accessors[index];
            var view = views[accessor.GetProperty("bufferView").GetInt32()];
            int offset = (view.TryGetProperty("byteOffset", out var a) ? a.GetInt32() : 0) + (accessor.TryGetProperty("byteOffset", out var b) ? b.GetInt32() : 0);
            return (offset, accessor.GetProperty("count").GetInt32(), view.TryGetProperty("byteStride", out var stride) ? stride.GetInt32() : bytes,
                accessor.GetProperty("componentType").GetInt32());
        }
        Vector3 Vec3(int index, int i) { var (o, _, s, _) = Accessor(index, 12); return new(BitConverter.ToSingle(buffer, o + i * s), BitConverter.ToSingle(buffer, o + i * s + 4), BitConverter.ToSingle(buffer, o + i * s + 8)); }
        Vector2 Vec2(int index, int i) { var (o, _, s, _) = Accessor(index, 8); return new(BitConverter.ToSingle(buffer, o + i * s), BitConverter.ToSingle(buffer, o + i * s + 4)); }

        var vertices = new List<float>();
        var materials = root.GetProperty("materials");
        foreach (var mesh in root.GetProperty("meshes").EnumerateArray())
        foreach (var primitive in mesh.GetProperty("primitives").EnumerateArray())
        {
            var material = materials[primitive.GetProperty("material").GetInt32()];
            if (material.TryGetProperty("alphaMode", out var alpha) && alpha.GetString() is "BLEND" or "MASK") continue;
            var pbr = material.GetProperty("pbrMetallicRoughness");
            var factor = Vector3.One;
            if (pbr.TryGetProperty("baseColorFactor", out var f)) factor = new(f[0].GetSingle(), f[1].GetSingle(), f[2].GetSingle());
            var attributes = primitive.GetProperty("attributes");
            int position = attributes.GetProperty("POSITION").GetInt32(), normal = attributes.GetProperty("NORMAL").GetInt32();
            int? uv = attributes.TryGetProperty("TEXCOORD_0", out var t) ? t.GetInt32() : null;
            int count = accessors[position].GetProperty("count").GetInt32();
            List<int> indices = [];
            if (primitive.TryGetProperty("indices", out var ix))
            {
                var (o, n, _, type) = Accessor(ix.GetInt32(), 0);
                for (int i = 0; i < n; i++)
                    indices.Add(type == 5123 ? BitConverter.ToUInt16(buffer, o + i * 2) : type == 5125 ? (int)BitConverter.ToUInt32(buffer, o + i * 4) : buffer[o + i]);
            }
            else indices.AddRange(Enumerable.Range(0, count));
            int layer = -1;
            if (pbr.TryGetProperty("baseColorTexture", out var texture))
            {
                int source = root.GetProperty("textures")[texture.GetProperty("index").GetInt32()].GetProperty("source").GetInt32();
                layer = KitAtlas.Layer(root.GetProperty("images")[source].GetProperty("uri").GetString()!);
            }
            foreach (int v in indices)
            {
                var at = Vec3(position, v);
                var n = Vec3(normal, v);
                var picture = uv is { } u ? Vec2(u, v) : Vector2.Zero;
                vertices.AddRange([at.X, at.Y, at.Z, n.X, n.Y, n.Z, factor.X, factor.Y, factor.Z, 0f, picture.X, picture.Y, layer]);
            }
        }
        return vertices;
    }
}
