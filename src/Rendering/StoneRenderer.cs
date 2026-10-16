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
    private const float Near = 140f, Far = 190f;
    private const int BuildsPerFrame = 4;

    public static int VariantCount => Models.Length;
    public bool Loaded(int x, int z) => _cells.ContainsKey((x, z));
    public List<float> IconVertices(int variant) => _models[variant];
    public void Invalidate(MapArea area)
    {
        foreach (var key in area.Expand(Stones.CellSize).Cells(Stones.CellSize))
            if (_cells.Remove(key, out var cell)) Delete(cell);
    }

    /// <summary>Only the cells touched by either map need a new mesh. Natural clusters can cross a cell edge.</summary>
    public void MapChanged(MapSnapshot? previous, MapSnapshot next)
    {
        var touched = next.TouchedCells(MapObjectKind.Stone).Concat(previous?.TouchedCells(MapObjectKind.Stone) ?? []).Distinct();
        foreach (var key in touched)
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
            if (_cells.Remove((key.X + dx, key.Z + dz), out var cell)) Delete(cell);
    }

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
        }).ToArray();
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
                var c = new Vector3(model[i + 6], model[i + 7], model[i + 8]) * tint;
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
