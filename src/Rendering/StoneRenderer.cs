using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The loose stones (<see cref="Stones"/>): the round rocks of the KayKit Forest Nature Pack 1.0
/// (CC0, assets/kaykit/forest), every copy placed, turned, tilted and tinted into one static mesh
/// per cell of <see cref="Stones.CellSize"/>, made when the cell comes within <see cref="Near"/>
/// of the eye and let go past <see cref="Far"/>; drawn by the object shader and into the shadow map.
/// Each model is brought to a metre across, so a stone's scale is its size in metres.
/// </summary>
public sealed unsafe class StoneRenderer : IDisposable
{
    private static readonly string[] Models = ["Rock_3_A", "Rock_3_B", "Rock_3_C", "Rock_3_D", "Rock_3_E", "Rock_3_F", "Rock_3_G", "Rock_3_H", "Rock_3_I", "Rock_3_J"];
    private const string Folder = "assets/kaykit/forest";
    private static readonly Vector3 Tint = new(0.97f, 0.91f, 0.86f); // (the pack's grey, toward the warm grey of the footpath's stones)
    private static readonly Vector3 MossGreen = new(0.085f, 0.15f, 0.045f);
    private const float Near = 140f, Far = 190f;
    private const int BuildsPerFrame = 4;

    public static int VariantCount => Models.Length;

    private readonly GL _gl;
    private readonly Stones _stones;
    private readonly List<float>[] _models;
    private readonly Dictionary<(int X, int Z), (uint Vao, uint Vbo, int Count)> _cells = new();

    public StoneRenderer(GL gl, Stones stones)
    {
        _gl = gl;
        _stones = stones;
        string root = Path.Combine(AppContext.BaseDirectory, Folder);
        _models = Models.Select(name =>
        {
            var model = StaticModel.ReadVertices(Path.Combine(root, name + "_Color1.gltf"));
            float extent = 1e-3f;
            for (int i = 0; i < model.Count; i += StaticModel.Stride)
                extent = MathF.Max(extent, MathF.Max(MathF.Abs(model[i]), MathF.Max(MathF.Abs(model[i + 1]), MathF.Abs(model[i + 2]))));
            for (int i = 0; i < model.Count; i += StaticModel.Stride)
                for (int c = 0; c < 3; c++) model[i + c] *= 0.5f / extent;
            return model;
        }).Concat(Enumerable.Range(0, Stones.FlagVariants).Select(Flag)).ToArray();
    }

    // A square flag of a metre across and high, each of its own corners gone (the lane's, Cobbled: "non devono essere complete e perfette").
    private static List<float> Flag(int variant)
    {
        ReadOnlySpan<float> cuts = [0.3f, 0f, 0.16f, 0f, 0f, 0.34f, 0f, 0.2f, 0.12f, 0.24f, 0.3f, 0f, 0.36f, 0f, 0.1f, 0.22f];
        var outline = new List<Vector2>();
        for (int c = 0; c < 4; c++)
        {
            // (Each corner, going round, cut by its amount: two points where it is cut.)
            float cut = cuts[variant * 4 + c], a = c * MathF.PI / 2f;
            Vector2 corner = new Vector2(MathF.Cos(a) - MathF.Sin(a), MathF.Sin(a) + MathF.Cos(a)) * 0.5f, from = new(MathF.Sin(a), -MathF.Cos(a)), to = new(-MathF.Cos(a), -MathF.Sin(a));
            if (cut <= 0f) outline.Add(corner);
            else { outline.Add(corner + from * cut * 1.1f); outline.Add(corner + to * cut * 0.8f); }
        }
        var flag = new List<float>();
        void Vertex(Vector3 p, Vector3 n) => flag.AddRange([p.X, p.Y, p.Z, n.X, n.Y, n.Z, 0.34f, 0.335f, 0.31f, 0f]);
        for (int i = 0; i < outline.Count; i++)
        {
            Vector2 a = outline[i], b = outline[(i + 1) % outline.Count];
            Vertex(new(0f, 0.5f, 0f), Vector3.UnitY); Vertex(new(b.X, 0.5f, b.Y), Vector3.UnitY); Vertex(new(a.X, 0.5f, a.Y), Vector3.UnitY);
            var side = Vector3.Normalize(new Vector3(a.X + b.X, 0.12f, a.Y + b.Y));
            Vertex(new(a.X, 0.5f, a.Y), side); Vertex(new(b.X, 0.5f, b.Y), side); Vertex(new(b.X, -0.5f, b.Y), side);
            Vertex(new(a.X, 0.5f, a.Y), side); Vertex(new(b.X, -0.5f, b.Y), side); Vertex(new(a.X, -0.5f, a.Y), side);
        }
        return flag;
    }

    /// <summary>Makes the cells come near the eye (a few a frame) and lets go of those left far behind.</summary>
    public void Update(Vector3 eye)
    {
        int built = 0;
        int x0 = Stones.Cell(eye.X - Near), x1 = Stones.Cell(eye.X + Near);
        int z0 = Stones.Cell(eye.Z - Near), z1 = Stones.Cell(eye.Z + Near);
        for (int z = z0; z <= z1 && built < BuildsPerFrame; z++)
        for (int x = x0; x <= x1 && built < BuildsPerFrame; x++)
        {
            if (_cells.ContainsKey((x, z)) || Distance(x, z, eye) > Near) continue;
            _cells[(x, z)] = Build(_stones.In(x, z));
            built++;
        }
        foreach (var key in _cells.Keys.Where(k => Distance(k.X, k.Z, eye) > Far).ToList())
        {
            Delete(_cells[key]);
            _cells.Remove(key);
        }
    }

    // How far the eye is from the nearest point of a cell (on the ground plane).
    private static float Distance(int x, int z, Vector3 eye)
    {
        float dx = MathF.Max(MathF.Max(x * Stones.CellSize - eye.X, eye.X - (x + 1) * Stones.CellSize), 0f);
        float dz = MathF.Max(MathF.Max(z * Stones.CellSize - eye.Z, eye.Z - (z + 1) * Stones.CellSize), 0f);
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    private (uint, uint, int) Build(List<Stones.Stone> stones)
    {
        if (stones.Count == 0) return (0, 0, 0);
        var vertices = new List<float>();
        foreach (var stone in stones)
        {
            var model = _models[stone.Variant];
            var turn = Matrix4x4.CreateRotationY(stone.Yaw) * Matrix4x4.CreateRotationX(stone.Tilt);
            var place = Matrix4x4.CreateScale(stone.Scale) * turn * Matrix4x4.CreateTranslation(stone.At);
            Matrix4x4.Invert(place, out var inverse);
            var normals = Matrix4x4.Transpose(inverse);
            var tint = Tint * stone.Shade;
            for (int i = 0; i < model.Count; i += StaticModel.Stride)
            {
                var p = Vector3.Transform(new Vector3(model[i], model[i + 1], model[i + 2]), place);
                var n = Vector3.Normalize(Vector3.TransformNormal(new Vector3(model[i + 3], model[i + 4], model[i + 5]), normals));
                var c = stone.Moss ? MossGreen * stone.Shade : new Vector3(model[i + 6], model[i + 7], model[i + 8]) * tint;
                vertices.AddRange([p.X, p.Y, p.Z, n.X, n.Y, n.Z, c.X, c.Y, c.Z, model[i + 9]]);
            }
        }
        var (vao, vbo) = StaticModel.Upload(_gl, vertices);
        return (vao, vbo, vertices.Count / StaticModel.Stride);
    }

    /// <summary>The cells within <paramref name="reach"/> of <paramref name="center"/>, with the object shader (or the shadow one) bound.</summary>
    public void Draw(Shader shader, Vector3 center, float reach)
    {
        shader.Set("uModel", Matrix4x4.Identity);
        foreach (var (key, cell) in _cells)
        {
            if (cell.Count == 0 || Distance(key.X, key.Z, center) > reach) continue;
            _gl.BindVertexArray(cell.Vao);
            _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)cell.Count);
        }
        _gl.BindVertexArray(0);
    }

    private void Delete((uint Vao, uint Vbo, int Count) cell)
    {
        if (cell.Count == 0) return;
        _gl.DeleteBuffer(cell.Vbo);
        _gl.DeleteVertexArray(cell.Vao);
    }

    public void Dispose()
    {
        foreach (var cell in _cells.Values) Delete(cell);
        _cells.Clear();
    }
}
