using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The models of the materials as held in hand (<see cref="ItemMeshes.Carried"/>), drawn with the
/// object shader. Vertex layout: position (3), normal (3), colour (3), emissive (1).
/// </summary>
public sealed unsafe class ObjectRenderer : IDisposable
{
    private const int FloatsPerVertex = 10;

    private readonly GL _gl;
    private readonly (uint Vao, uint Vbo, int Count)[] _items;
    private readonly (uint Vao, uint Vbo, int Count)?[] _itemGlass; // the see-through part of each (ItemMeshes.GlassOf)

    public ObjectRenderer(GL gl)
    {
        _gl = gl;
        // Per material and jar level (only the seeds' jars change with it).
        _items = Enum.GetValues<Resource>().SelectMany(r => Enumerable.Range(0, ItemMeshes.JarLevels).Select(level => Upload(ItemMeshes.Carried(r, level)))).ToArray();
        _itemGlass = Enum.GetValues<Resource>().Select(r => ItemMeshes.GlassOf(r, carried: true) is { } glass ? Upload(glass) : ((uint, uint, int)?)null).ToArray();
    }

    /// <summary>Whether a material's held model has a see-through part (drawn by <see cref="DrawItem"/> with <c>glass</c>).</summary>
    public bool HasGlass(Resource resource) => _itemGlass[(int)resource] is not null;

    /// <summary>
    /// Draws the model of a material as held (one unit across, centred on the origin: see
    /// <see cref="ItemMeshes.Carried"/>; a jar of seeds as full as <paramref name="count"/> makes it):
    /// its solid part, or with <paramref name="glass"/> its see-through part.
    /// </summary>
    public void DrawItem(Resource resource, int count, bool glass = false)
    {
        int index = (int)resource * ItemMeshes.JarLevels + ItemMeshes.JarLevel(count);
        if ((glass ? _itemGlass[(int)resource] : _items[index]) is not var (vao, _, vertices)) return;
        _gl.BindVertexArray(vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)vertices);
    }

    private (uint, uint, int) Upload(List<float> vertices)
    {
        uint vao = _gl.GenVertexArray(), vbo = _gl.GenBuffer();
        _gl.BindVertexArray(vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);
        var data = vertices.ToArray();
        fixed (float* p = data)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(data.Length * sizeof(float)), p, BufferUsageARB.StaticDraw);

        uint stride = FloatsPerVertex * sizeof(float);
        _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, (void*)0);
        _gl.EnableVertexAttribArray(0);
        _gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, stride, (void*)(3 * sizeof(float)));
        _gl.EnableVertexAttribArray(1);
        _gl.VertexAttribPointer(2, 3, VertexAttribPointerType.Float, false, stride, (void*)(6 * sizeof(float)));
        _gl.EnableVertexAttribArray(2);
        _gl.VertexAttribPointer(3, 1, VertexAttribPointerType.Float, false, stride, (void*)(9 * sizeof(float)));
        _gl.EnableVertexAttribArray(3);
        _gl.BindVertexArray(0);
        return (vao, vbo, data.Length / FloatsPerVertex);
    }

    public void Dispose()
    {
        foreach (var (vao, vbo, _) in _items.Concat(_itemGlass.OfType<(uint, uint, int)>()))
        {
            _gl.DeleteBuffer(vbo);
            _gl.DeleteVertexArray(vao);
        }
    }
}
