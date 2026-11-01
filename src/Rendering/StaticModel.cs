using System.Numerics;
using System.Text.Json;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// A thing that does not bend (a sword of the KayKit pack): a .gltf file with its .bin beside it,
/// its colours read from the pack's picture where each vertex points into it and baked into the
/// vertices, drawn by the object shader wherever a matrix puts it. Each part is moved to where
/// its node puts it (the lantern's handle), and the parts of the material named
/// <c>glow</c> shine by themselves (the lantern's glass).
/// </summary>
public sealed unsafe class StaticModel : IDisposable
{
    private readonly GL _gl;
    private readonly uint _vao, _vbo;
    private readonly int _count;

    public StaticModel(GL gl, string file, string? glow = null) : this(gl, ReadVertices(file, glow)) { }

    /// <summary>A model from its triangles (<see cref="ReadVertices"/>' layout).</summary>
    public StaticModel(GL gl, List<float> vertices)
    {
        _gl = gl;
        _count = vertices.Count / Stride;
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        for (int i = 0; i < vertices.Count; i += Stride)
        {
            var at = new Vector3(vertices[i], vertices[i + 1], vertices[i + 2]);
            (low, high) = (Vector3.Min(low, at), Vector3.Max(high, at));
        }
        Bounds = (low, high);
        (_vao, _vbo) = Upload(gl, vertices);
    }

    /// <summary>
    /// A model's triangles in the object layout (position, normal, colour, glow: <see cref="Stride"/>
    /// floats a vertex), its colours read from the pack's picture, for whoever wants to place copies
    /// of it in one mesh (<see cref="StoneRenderer"/>).
    /// </summary>
    public static List<float> ReadVertices(string file, string? glow = null)
    {
        string directory = Path.GetDirectoryName(file)!;
        using var document = JsonDocument.Parse(File.ReadAllBytes(file));
        var root = document.RootElement;
        byte[] buffer = File.ReadAllBytes(Path.Combine(directory, root.GetProperty("buffers")[0].GetProperty("uri").GetString()!));
        var views = root.GetProperty("bufferViews");
        var accessors = root.GetProperty("accessors");
        byte[] texture = PngRgba.Read(Path.Combine(directory, root.GetProperty("images")[0].GetProperty("uri").GetString()!), out int texWidth, out int texHeight);

        (int Offset, int Count, int Stride) Accessor(int index, int bytes)
        {
            var accessor = accessors[index];
            var view = views[accessor.GetProperty("bufferView").GetInt32()];
            int offset = (view.TryGetProperty("byteOffset", out var a) ? a.GetInt32() : 0) + (accessor.TryGetProperty("byteOffset", out var b) ? b.GetInt32() : 0);
            return (offset, accessor.GetProperty("count").GetInt32(), view.TryGetProperty("byteStride", out var stride) ? stride.GetInt32() : bytes);
        }
        float[] Floats(int index, int components)
        {
            var (offset, count, stride) = Accessor(index, components * 4);
            var values = new float[count * components];
            for (int i = 0; i < count; i++)
            for (int c = 0; c < components; c++) values[i * components + c] = BitConverter.ToSingle(buffer, offset + i * stride + c * 4);
            return values;
        }

        var vertices = new List<float>();
        foreach (var node in root.GetProperty("nodes").EnumerateArray())
        {
            if (!node.TryGetProperty("mesh", out var meshIndex)) continue;
            Vector3 moved = node.TryGetProperty("translation", out var t) ? new Vector3(t[0].GetSingle(), t[1].GetSingle(), t[2].GetSingle()) : Vector3.Zero;
            foreach (var primitive in root.GetProperty("meshes")[meshIndex.GetInt32()].GetProperty("primitives").EnumerateArray())
            {
                bool shines = glow is not null && primitive.TryGetProperty("material", out var material)
                    && root.GetProperty("materials")[material.GetInt32()].TryGetProperty("name", out var named) && named.GetString() == glow;
                var attributes = primitive.GetProperty("attributes");
                float[] positions = Floats(attributes.GetProperty("POSITION").GetInt32(), 3);
                float[] normals = Floats(attributes.GetProperty("NORMAL").GetInt32(), 3);
                float[] uv = Floats(attributes.GetProperty("TEXCOORD_0").GetInt32(), 2);
                var (offset, count, _) = Accessor(primitive.GetProperty("indices").GetInt32(), 2);
                for (int i = 0; i < count; i++)
                {
                    int v = BitConverter.ToUInt16(buffer, offset + i * 2);
                    vertices.AddRange([positions[v * 3] + moved.X, positions[v * 3 + 1] + moved.Y, positions[v * 3 + 2] + moved.Z, normals[v * 3], normals[v * 3 + 1], normals[v * 3 + 2]]);
                    int x = Math.Clamp((int)(uv[v * 2] * texWidth), 0, texWidth - 1), y = Math.Clamp((int)(uv[v * 2 + 1] * texHeight), 0, texHeight - 1);
                    int pixel = (y * texWidth + x) * 4;
                    vertices.AddRange([texture[pixel] / 255f, texture[pixel + 1] / 255f, texture[pixel + 2] / 255f, shines ? 1f : 0f]);
                }
            }
        }
        return vertices;
    }

    public const int Stride = 10;

    /// <summary>Vertices in the object layout into a new vertex array (and its buffer).</summary>
    public static (uint Vao, uint Vbo) Upload(GL gl, List<float> vertices)
    {
        uint vao = gl.GenVertexArray(), vbo = gl.GenBuffer();
        gl.BindVertexArray(vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);
        var data = vertices.ToArray();
        fixed (float* p = data) gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(data.Length * sizeof(float)), p, BufferUsageARB.StaticDraw);
        for (uint attribute = 0; attribute < 4; attribute++)
        {
            int size = attribute == 3 ? 1 : 3;
            gl.VertexAttribPointer(attribute, size, VertexAttribPointerType.Float, false, Stride * sizeof(float), (void*)((attribute == 3 ? 9 : attribute * 3) * sizeof(float)));
            gl.EnableVertexAttribArray(attribute);
        }
        gl.BindVertexArray(0);
        return (vao, vbo);
    }

    /// <summary>The model's box (its own units).</summary>
    public (Vector3 Min, Vector3 Max) Bounds { get; }

    /// <summary>Its triangles, with whatever shader is bound (the icons: <see cref="IconRenderer.Draw(StaticModel, float, float, float, float)"/>).</summary>
    public void DrawVertices()
    {
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)_count);
        _gl.BindVertexArray(0);
    }

    public void Draw(Shader shader, Matrix4x4 model)
    {
        shader.Set("uModel", model);
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)_count);
        _gl.BindVertexArray(0);
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
    }
}
