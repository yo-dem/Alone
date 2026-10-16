using System.Numerics;
using System.Text.Json;

namespace Alone.Rendering;

/// <summary>
/// The pieces of Quaternius' Medieval Village MegaKit (CC0, assets/quaternius/village: walls,
/// floors, roofs, doors... textured in the original) read in the object layout (<see cref="StaticModel.Stride"/>
/// floats a vertex): each triangle takes one colour, its material's picture where the triangle
/// lies (the mean of its corners and middle), so the shapes and materials (plaster, beams, tiles)
/// read as in the pack while the surface stays as plain as the rest of the world. See-through
/// materials (window glass, leaves) are left out. Pieces and pictures are read once.
/// </summary>
public static class BuildingKit
{
    public static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "assets", "quaternius", "village");
    private static readonly Dictionary<string, List<float>> Pieces = new();
    private static readonly Dictionary<string, (byte[] Pixels, int Width, int Height)> Pictures = new();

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
            (byte[] Pixels, int Width, int Height)? picture = null;
            if (pbr.TryGetProperty("baseColorTexture", out var texture))
            {
                int source = root.GetProperty("textures")[texture.GetProperty("index").GetInt32()].GetProperty("source").GetInt32();
                picture = Picture(root.GetProperty("images")[source].GetProperty("uri").GetString()!);
            }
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
            for (int i = 0; i + 2 < indices.Count; i += 3)
            {
                int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                var colour = factor;
                if (picture is { } p && uv is { } u)
                {
                    Vector2 ua = Vec2(u, a), ub = Vec2(u, b), uc = Vec2(u, c);
                    colour *= (Sample(p, ua) + Sample(p, ub) + Sample(p, uc) + 2f * Sample(p, (ua + ub + uc) / 3f)) / 5f;
                }
                foreach (int v in (ReadOnlySpan<int>)[a, b, c])
                {
                    var at = Vec3(position, v);
                    var n = Vec3(normal, v);
                    vertices.AddRange([at.X, at.Y, at.Z, n.X, n.Y, n.Z, colour.X, colour.Y, colour.Z, 0f]);
                }
            }
        }
        return vertices;
    }

    private static (byte[] Pixels, int Width, int Height) Picture(string name)
    {
        lock (Pictures)
        {
            if (!Pictures.TryGetValue(name, out var picture))
            {
                var pixels = PngRgba.Read(Path.Combine(Folder, name), out int width, out int height);
                Pictures[name] = picture = (pixels, width, height);
            }
            return picture;
        }
    }

    // The picture's colour at uv (repeating, as the pack's textures do), its top row first as glTF has it.
    private static Vector3 Sample((byte[] Pixels, int Width, int Height) p, Vector2 uv)
    {
        float u = uv.X - MathF.Floor(uv.X), v = uv.Y - MathF.Floor(uv.Y);
        int x = Math.Clamp((int)(u * p.Width), 0, p.Width - 1), y = Math.Clamp((int)(v * p.Height), 0, p.Height - 1);
        int i = (y * p.Width + x) * 4;
        return new Vector3(p.Pixels[i], p.Pixels[i + 1], p.Pixels[i + 2]) / 255f;
    }
}
