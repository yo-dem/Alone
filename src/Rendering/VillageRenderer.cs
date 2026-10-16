using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The village's buildings (<see cref="Village"/>): every piece of the pack (<see cref="BuildingKit"/>)
/// placed into one static mesh in the block layout, drawn in one call by the block shader with the
/// pack's pictures (<see cref="KitAtlas"/>), and into the shadow map.
/// </summary>
public sealed unsafe class VillageRenderer : IDisposable
{
    private readonly GL _gl;
    private readonly uint _vao, _vbo;
    private readonly int _count;

    public VillageRenderer(GL gl, Village village)
    {
        _gl = gl;
        var vertices = new List<float>();
        const int stride = BuildingKit.Stride;
        foreach (var piece in village.Pieces)
        {
            var model = BuildingKit.Piece(piece.Name);
            Matrix4x4.Invert(piece.Place, out var inverse);
            var normals = Matrix4x4.Transpose(inverse);
            for (int i = 0; i < model.Count; i += stride)
            {
                var p = Vector3.Transform(new Vector3(model[i], model[i + 1], model[i + 2]), piece.Place);
                var n = Vector3.Normalize(Vector3.TransformNormal(new Vector3(model[i + 3], model[i + 4], model[i + 5]), normals));
                vertices.AddRange([p.X, p.Y, p.Z, n.X, n.Y, n.Z, model[i + 6], model[i + 7], model[i + 8], model[i + 9], model[i + 10], model[i + 11], model[i + 12]]);
            }
        }
        _count = vertices.Count / stride;
        _vao = gl.GenVertexArray();
        _vbo = gl.GenBuffer();
        gl.BindVertexArray(_vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        var data = vertices.ToArray();
        fixed (float* d = data)
            gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(data.Length * sizeof(float)), d, BufferUsageARB.StaticDraw);
        // Position, normal, colour, glow (the object layout), then u, v and the picture's layer.
        (uint Index, int Size, int Offset)[] attributes = [(0, 3, 0), (1, 3, 3), (2, 3, 6), (3, 1, 9), (4, 3, 10)];
        foreach (var (index, size, offset) in attributes)
        {
            gl.EnableVertexAttribArray(index);
            gl.VertexAttribPointer(index, size, VertexAttribPointerType.Float, false, stride * sizeof(float), (void*)(offset * sizeof(float)));
        }
        gl.BindVertexArray(0);
    }

    /// <summary>Everything, with the block shader (its atlas set to <see cref="KitAtlas.Unit"/>) or a shadow shader bound.</summary>
    public void Draw(Shader shader)
    {
        if (_count == 0) return;
        shader.Set("uModel", Matrix4x4.Identity);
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
