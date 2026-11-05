using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The buildings' furniture from KayKit Dungeon Remastered (CC0; 29 October 2026, chosen after a trial against Quaternius'
/// Fantasy Props: "kaikit decisamente. Usa questi, riempi le stanze"): the models of a building's <see cref="Building.Furniture"/>
/// (.glb or .gltf, read once for all) placed in the world, their vertices in the block layout (as the tower's mesh,
/// <see cref="StructureRenderer"/>), their pictures layers of an array on <see cref="Unit"/>, drawn through the block shader
/// with the buildings. (The pictures, not colours baked into the vertices: Quaternius' trim sheets, in the trial, would
/// have lost their grain.)
/// </summary>
public sealed unsafe class PropRenderer : IDisposable
{
    public const int Unit = 15; // (the inactive village's KitAtlas unit)
    private const int Size = 1024; // (each picture's side in the array)
    /// <summary>Where a model named in <see cref="Building.Furnishing"/> is.</summary>
    public static string FileOf(string model) => model.Contains('/')
        ? Path.Combine(AppContext.BaseDirectory, "assets", model + ".glb") // (from another pack: its path under assets, "quaternius/fireplace/Fireplace")
        : Path.Combine(AppContext.BaseDirectory, "assets", "kaykit", "dungeon", model + ".glb");
    private readonly GL _gl;
    private readonly List<float> _vertices = new();
    private static readonly List<byte[]> _layers = new(); // (shared by all: the models are read once, their pictures numbered once)
    private static readonly Dictionary<string, int> _layerOf = new();
    private uint _vao, _vbo, _texture;
    private int _count;

    public PropRenderer(GL gl) => _gl = gl;
    private readonly List<(int Start, int Count)> _ranges = new(); // (each piece's floats among the vertices)

    /// <summary>Piece number <paramref name="index"/> of the building no longer drawn (it was broken).</summary>
    public void Hide(int index)
    {
        var (start, count) = _ranges[index];
        if (count == 0) return;
        var empty = new float[count];
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        fixed (float* p = empty) _gl.BufferSubData(BufferTargetARB.ArrayBuffer, (nint)(start * sizeof(float)), (nuint)(count * sizeof(float)), p);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, 0);
    }

    /// <summary>A building's furniture, ready to draw (none: null).</summary>
    public static PropRenderer? Of(GL gl, Building building)
    {
        if (building.Furniture.Count == 0) return null;
        var props = new PropRenderer(gl);
        for (int i = 0; i < building.Furniture.Count; i++)
        {
            var f = building.Furniture[i];
            int start = props._vertices.Count;
            if (!building.IsBroken(i)) props.Add(FileOf(f.Model), f.At, f.Yaw, f.Size, f.ByLength);
            props._ranges.Add((start, props._vertices.Count - start));
        }
        props.Upload();
        return props;
    }

    // A model's triangles in its own frame: position, normal, picture (u, v, layer).
    private static readonly Dictionary<string, List<(Vector3 P, Vector3 N, Vector3 Uvw)>> _models = new();
    // Its triangles' colours, one each, where a material has a colour and no picture (Quaternius' fireplace, 5 November 2026); none: white.
    private static readonly Dictionary<string, List<Vector3>> _tints = new();

    // How a model is put with its feet at `feet`, its front (+z) turned by `yaw` about the upright, scaled so that its height
    // (or, by length, its length along the ground) is `size`; a long piece lies with its length along its z (turned a
    // quarter if it was made the other way). Centred over its feet by its box.
    private static Matrix4x4 Placing(List<(Vector3 P, Vector3 N, Vector3 Uvw)> model, Vector3 feet, float yaw, float size, bool byLength)
    {
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        foreach (var v in model) (low, high) = (Vector3.Min(low, v.P), Vector3.Max(high, v.P));
        var extent = high - low;
        var lay = byLength && extent.X > extent.Z ? Matrix4x4.CreateRotationY(MathF.PI / 2f) : Matrix4x4.Identity;
        float scale = size / MathF.Max(1e-4f, byLength ? MathF.Max(extent.X, extent.Z) : extent.Y);
        var middle = new Vector3((low.X + high.X) / 2f, low.Y, (low.Z + high.Z) / 2f);
        return Matrix4x4.CreateTranslation(-middle) * lay * Matrix4x4.CreateScale(scale) * Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(feet);
    }

    /// <summary>Where a piece put so would stand, in the world (its box: what stops one walking into it), without drawing it.</summary>
    public static (Vector3 Min, Vector3 Max) Bounds(string file, Vector3 feet, float yaw, float size, bool byLength = false)
    {
        var model = Load(file);
        var place = Placing(model, feet, yaw, size, byLength);
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var v in model) { var at = Vector3.Transform(v.P, place); (min, max) = (Vector3.Min(min, at), Vector3.Max(max, at)); }
        return (min, max);
    }

    // A model's lid (a part named "…_lid": the chest's, 5 November 2026): its triangles among the model's, and its node's frame, the hinge
    // along its x through its origin. Turned up by LidOpen radians at the most (the front of the lid, +z, rising).
    private static readonly Dictionary<string, (int Start, int Count, Matrix4x4 Frame)> _lids = new();
    private const float LidOpen = 1.2f; // (about 70 degrees: wider, the domed lid went into the wall behind)
    private readonly Dictionary<int, float> _posed = new(); // (the lids as drawn now, by piece)

    /// <summary>Piece <paramref name="index"/> (<paramref name="f"/>) drawn again with its lid turned up <paramref name="lid"/> of the way (0 shut, 1 open), if it is not so already.</summary>
    public void Pose(int index, Building.Furnishing f, float lid)
    {
        if (_posed.GetValueOrDefault(index) == lid) return;
        _posed[index] = lid;
        var (start, count) = _ranges[index];
        if (count == 0) return;
        int from = _vertices.Count;
        Add(FileOf(f.Model), f.At, f.Yaw, f.Size, f.ByLength, lid);
        var data = _vertices.GetRange(from, _vertices.Count - from).ToArray();
        _vertices.RemoveRange(from, _vertices.Count - from);
        if (data.Length != count) return;
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        fixed (float* p = data) _gl.BufferSubData(BufferTargetARB.ArrayBuffer, (nint)(start * sizeof(float)), (nuint)(count * sizeof(float)), p);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, 0);
    }

    /// <summary>Puts the model of <paramref name="file"/> so (as <see cref="Bounds"/>), its lid if any turned up <paramref name="lid"/> of the way. Its bounds, in the world.</summary>
    public (Vector3 Min, Vector3 Max) Add(string file, Vector3 feet, float yaw, float size, bool byLength = false, float lid = 0f)
    {
        var model = Load(file);
        var place = Placing(model, feet, yaw, size, byLength);
        if (lid > 0f && _lids.TryGetValue(file, out var part) && Matrix4x4.Invert(part.Frame, out var into))
        {
            float t = lid * lid * (3f - 2f * lid);
            var turn = into * Matrix4x4.CreateRotationX(-LidOpen * t) * part.Frame;
            model = [.. model];
            for (int i = part.Start; i < part.Start + part.Count; i++)
            {
                var (p, n, uvw) = model[i];
                model[i] = (Vector3.Transform(p, turn), Vector3.Normalize(Vector3.TransformNormal(n, turn)), uvw);
            }
        }
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var (p, n, uvw) in model)
        {
            var at = Vector3.Transform(p, place);
            (min, max) = (Vector3.Min(min, at), Vector3.Max(max, at));
        }
        bool hung = Hung(file);
        var tints = _tints.GetValueOrDefault(file);
        for (int i = 0; i + 2 < model.Count; i += 3)
        {
            (Vector3 At, Vector3 N, Vector3 Uvw) Placed((Vector3 P, Vector3 N, Vector3 Uvw) v) => (Vector3.Transform(v.P, place), Vector3.Normalize(Vector3.TransformNormal(v.N, place)), v.Uvw);
            Triangle(Placed(model[i]), Placed(model[i + 1]), Placed(model[i + 2]), hung, tints?[i / 3] ?? Vector3.One);
        }
        return (min, max);
    }

    /// <summary>Whether a piece hangs on a wall: it is bent with the wall, or the wall's bulges come through it.</summary>
    public static bool Hung(string file)
    {
        string name = Path.GetFileNameWithoutExtension(file);
        return name.StartsWith("banner") || name.StartsWith("sword_shield");
    }

    // (Cut small enough to follow the wall, HungEdge: the field turns over some 1.3 m and a banner's faces are longer.)
    private const float HungEdge = 0.2f;
    private void Triangle((Vector3 At, Vector3 N, Vector3 Uvw) a, (Vector3 At, Vector3 N, Vector3 Uvw) b, (Vector3 At, Vector3 N, Vector3 Uvw) c, bool hung, Vector3 tint)
    {
        static (Vector3, Vector3, Vector3) Mid((Vector3 At, Vector3 N, Vector3 Uvw) p, (Vector3 At, Vector3 N, Vector3 Uvw) q) =>
            ((p.At + q.At) / 2f, Vector3.Normalize(p.N + q.N), (p.Uvw + q.Uvw) / 2f);
        if (hung && MathF.Max(Vector3.Distance(a.At, b.At), MathF.Max(Vector3.Distance(b.At, c.At), Vector3.Distance(c.At, a.At))) > HungEdge)
        {
            var ab = Mid(a, b); var bc = Mid(b, c); var ca = Mid(c, a);
            Triangle(a, ab, ca, true, tint); Triangle(ab, b, bc, true, tint); Triangle(ca, bc, c, true, tint); Triangle(ab, bc, ca, true, tint);
            return;
        }
        foreach (var (at, n, uvw) in (ReadOnlySpan<(Vector3 At, Vector3 N, Vector3 Uvw)>)[a, b, c])
        {
            var p = hung ? StructureRenderer.Bent(at) : at;
            _vertices.AddRange([p.X, p.Y, p.Z, n.X, n.Y, n.Z, tint.X, tint.Y, tint.Z, 0f, uvw.X, uvw.Y, uvw.Z]);
        }
    }

    /// <summary>Where the high part of a model stands, put so, in the world (the back of a chair: the checks).</summary>
    public static Vector3 HighPart(string file, Vector3 feet, float yaw, float size)
    {
        var model = Load(file);
        var place = Placing(model, feet, yaw, size, false);
        float top = model.Max(v => v.P.Y), low = model.Min(v => v.P.Y), from = low + 0.7f * (top - low);
        var high = model.Where(v => v.P.Y > from).Select(v => Vector3.Transform(v.P, place)).ToList();
        return high.Aggregate(Vector3.Zero, (a, b) => a + b) / high.Count;
    }

    /// <summary>Everything added, onto the GPU.</summary>
    public void Upload()
    {
        _vao = _gl.GenVertexArray();
        _vbo = _gl.GenBuffer();
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        var data = _vertices.ToArray();
        fixed (float* p = data) _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(data.Length * sizeof(float)), p, BufferUsageARB.StaticDraw);
        const int stride = 13;
        foreach (var (location, size, offset) in (ReadOnlySpan<(uint, int, int)>)[(0u, 3, 0), (1u, 3, 3), (2u, 3, 6), (3u, 1, 9), (4u, 3, 10)])
        {
            _gl.VertexAttribPointer(location, size, VertexAttribPointerType.Float, false, stride * sizeof(float), (void*)(offset * sizeof(float)));
            _gl.EnableVertexAttribArray(location);
        }
        _gl.BindVertexArray(0);
        _count = data.Length / stride;

        _texture = _gl.GenTexture();
        _gl.ActiveTexture(TextureUnit.Texture0 + Unit);
        _gl.BindTexture(TextureTarget.Texture2DArray, _texture);
        var all = new byte[Size * Size * 4 * Math.Max(1, _layers.Count)];
        for (int i = 0; i < _layers.Count; i++) _layers[i].CopyTo(all, i * Size * Size * 4);
        fixed (byte* p = all)
            _gl.TexImage3D(TextureTarget.Texture2DArray, 0, InternalFormat.Rgba8, Size, Size, (uint)Math.Max(1, _layers.Count), 0, PixelFormat.Rgba, PixelType.UnsignedByte, p);
        _gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
        _gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        _gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapS, (int)TextureWrapMode.Repeat);
        _gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapT, (int)TextureWrapMode.Repeat);
        _gl.GenerateMipmap(TextureTarget.Texture2DArray);
        _gl.ActiveTexture(TextureUnit.Texture0);
    }

    /// <summary>Binds the pictures to their unit (the block shader's <c>uBlockAtlas</c> is then pointed at it).</summary>
    public void Bind()
    {
        _gl.ActiveTexture(TextureUnit.Texture0 + Unit);
        _gl.BindTexture(TextureTarget.Texture2DArray, _texture);
        _gl.ActiveTexture(TextureUnit.Texture0);
    }

    public void Draw()
    {
        if (_count == 0) return;
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)_count);
        _gl.BindVertexArray(0);
    }

    // ---- Reading a model --------------------------------------------------------------------

    private static List<(Vector3 P, Vector3 N, Vector3 Uvw)> Load(string file)
    {
        if (_models.TryGetValue(file, out var known)) return known;
        string directory = Path.GetDirectoryName(file)!;
        byte[] buffer;
        JsonDocument document;
        if (file.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
        {
            // (A binary glTF: a header, a chunk of JSON, a chunk of the buffer.)
            byte[] glb = File.ReadAllBytes(file);
            int jsonLength = BinaryPrimitives.ReadInt32LittleEndian(glb.AsSpan(12));
            document = JsonDocument.Parse(glb.AsMemory(20, jsonLength));
            int bin = 20 + jsonLength;
            int binLength = BinaryPrimitives.ReadInt32LittleEndian(glb.AsSpan(bin));
            buffer = glb.AsSpan(bin + 8, binLength).ToArray();
        }
        else
        {
            document = JsonDocument.Parse(File.ReadAllBytes(file));
            buffer = File.ReadAllBytes(Path.Combine(directory, document.RootElement.GetProperty("buffers")[0].GetProperty("uri").GetString()!));
        }
        using (document)
        {
            var root = document.RootElement;
            var views = root.GetProperty("bufferViews");
            var accessors = root.GetProperty("accessors");
            (int Offset, int Count, int Stride, int Type) Accessor(int index, int bytes)
            {
                var accessor = accessors[index];
                var view = views[accessor.GetProperty("bufferView").GetInt32()];
                int offset = (view.TryGetProperty("byteOffset", out var a) ? a.GetInt32() : 0) + (accessor.TryGetProperty("byteOffset", out var b) ? b.GetInt32() : 0);
                return (offset, accessor.GetProperty("count").GetInt32(), view.TryGetProperty("byteStride", out var stride) ? stride.GetInt32() : bytes, accessor.GetProperty("componentType").GetInt32());
            }
            float[] Floats(int index, int components)
            {
                var (offset, count, stride, _) = Accessor(index, components * 4);
                var values = new float[count * components];
                for (int i = 0; i < count; i++)
                for (int c = 0; c < components; c++) values[i * components + c] = BitConverter.ToSingle(buffer, offset + i * stride + c * 4);
                return values;
            }
            // The layer of a material's colour picture (registered once by where it comes from).
            int LayerOf(int material)
            {
                if (material < 0) return -1;
                var m = root.GetProperty("materials")[material];
                if (!m.TryGetProperty("pbrMetallicRoughness", out var pbr) || !pbr.TryGetProperty("baseColorTexture", out var bct)) return -1;
                int image = root.GetProperty("textures")[bct.GetProperty("index").GetInt32()].GetProperty("source").GetInt32();
                var img = root.GetProperty("images")[image];
                string key;
                byte[] png;
                if (img.TryGetProperty("uri", out var uri))
                {
                    key = Path.GetFullPath(Path.Combine(directory, uri.GetString()!));
                    if (_layerOf.TryGetValue(key, out int seen)) return seen;
                    png = File.ReadAllBytes(key);
                }
                else
                {
                    var view = views[img.GetProperty("bufferView").GetInt32()];
                    int offset = view.TryGetProperty("byteOffset", out var o) ? o.GetInt32() : 0, length = view.GetProperty("byteLength").GetInt32();
                    png = buffer.AsSpan(offset, length).ToArray();
                    key = $"{Path.GetFileName(directory)}#{png.Length}:{BitConverter.ToString(png, png.Length / 2, 8)}";
                    if (_layerOf.TryGetValue(key, out int seen)) return seen;
                }
                var pixels = PngRgba.Read(png, out int width, out int height);
                _layers.Add(Resized(pixels, width, height));
                return _layerOf[key] = _layers.Count - 1;
            }

            var triangles = new List<(Vector3, Vector3, Vector3)>();
            var tints = new List<Vector3>();
            bool tinted = false;
            // A material's colour, where it has no picture.
            Vector3 TintOf(int material)
            {
                if (material < 0 || !root.GetProperty("materials")[material].TryGetProperty("pbrMetallicRoughness", out var pbr)
                    || pbr.TryGetProperty("baseColorTexture", out _) || !pbr.TryGetProperty("baseColorFactor", out var c)) return Vector3.One;
                tinted = true;
                return new(c[0].GetSingle(), c[1].GetSingle(), c[2].GetSingle());
            }
            foreach (var node in root.GetProperty("nodes").EnumerateArray())
            {
                if (!node.TryGetProperty("mesh", out var meshIndex)) continue;
                var local = Matrix4x4.Identity;
                if (node.TryGetProperty("scale", out var s)) local *= Matrix4x4.CreateScale(s[0].GetSingle(), s[1].GetSingle(), s[2].GetSingle());
                if (node.TryGetProperty("rotation", out var r)) local *= Matrix4x4.CreateFromQuaternion(new Quaternion(r[0].GetSingle(), r[1].GetSingle(), r[2].GetSingle(), r[3].GetSingle()));
                if (node.TryGetProperty("translation", out var t)) local *= Matrix4x4.CreateTranslation(t[0].GetSingle(), t[1].GetSingle(), t[2].GetSingle());
                int partStart = triangles.Count;
                foreach (var primitive in root.GetProperty("meshes")[meshIndex.GetInt32()].GetProperty("primitives").EnumerateArray())
                {
                    int material = primitive.TryGetProperty("material", out var mat) ? mat.GetInt32() : -1;
                    int layer = LayerOf(material);
                    var tint = TintOf(material);
                    var attributes = primitive.GetProperty("attributes");
                    float[] positions = Floats(attributes.GetProperty("POSITION").GetInt32(), 3);
                    float[] normals = Floats(attributes.GetProperty("NORMAL").GetInt32(), 3);
                    float[] uv = attributes.TryGetProperty("TEXCOORD_0", out var tc) ? Floats(tc.GetInt32(), 2) : new float[positions.Length / 3 * 2];
                    var (offset, count, _, type) = Accessor(primitive.GetProperty("indices").GetInt32(), 2);
                    for (int i = 0; i < count; i++)
                    {
                        int v = type == 5125 ? (int)BitConverter.ToUInt32(buffer, offset + i * 4) : type == 5121 ? buffer[offset + i] : BitConverter.ToUInt16(buffer, offset + i * 2);
                        var p = Vector3.Transform(new Vector3(positions[v * 3], positions[v * 3 + 1], positions[v * 3 + 2]), local);
                        var n = Vector3.Normalize(Vector3.TransformNormal(new Vector3(normals[v * 3], normals[v * 3 + 1], normals[v * 3 + 2]), local));
                        triangles.Add((p, n, new Vector3(uv[v * 2], uv[v * 2 + 1], layer)));
                        if (i % 3 == 0) tints.Add(tint);
                    }
                }
                if (node.TryGetProperty("name", out var name) && name.GetString()!.EndsWith("_lid")) _lids[file] = (partStart, triangles.Count - partStart, local);
            }
            if (tinted) _tints[file] = tints;
            return _models[file] = triangles;
        }
    }

    // A picture to Size × Size (box-averaged down, nearest up).
    private static byte[] Resized(byte[] pixels, int width, int height)
    {
        if (width == Size && height == Size) return pixels;
        var result = new byte[Size * Size * 4];
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            int x0 = x * width / Size, x1 = Math.Max(x0 + 1, (x + 1) * width / Size), y0 = y * height / Size, y1 = Math.Max(y0 + 1, (y + 1) * height / Size);
            for (int c = 0; c < 4; c++)
            {
                int sum = 0;
                for (int j = y0; j < y1; j++)
                for (int i = x0; i < x1; i++) sum += pixels[(j * width + i) * 4 + c];
                result[(y * Size + x) * 4 + c] = (byte)(sum / ((x1 - x0) * (y1 - y0)));
            }
        }
        return result;
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteTexture(_texture);
    }
}
