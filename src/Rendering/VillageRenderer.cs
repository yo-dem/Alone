using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The village's buildings (<see cref="Village"/>): every piece of the pack (<see cref="BuildingKit"/>)
/// placed into one static mesh in the object layout, drawn in one call by the object shader and
/// into the shadow map.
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
        foreach (var piece in village.Pieces)
        {
            var model = BuildingKit.Piece(piece.Name);
            Matrix4x4.Invert(piece.Place, out var inverse);
            var normals = Matrix4x4.Transpose(inverse);
            for (int i = 0; i < model.Count; i += StaticModel.Stride)
            {
                var p = Vector3.Transform(new Vector3(model[i], model[i + 1], model[i + 2]), piece.Place);
                var n = Vector3.Normalize(Vector3.TransformNormal(new Vector3(model[i + 3], model[i + 4], model[i + 5]), normals));
                vertices.AddRange([p.X, p.Y, p.Z, n.X, n.Y, n.Z, model[i + 6], model[i + 7], model[i + 8], model[i + 9]]);
            }
        }
        _count = vertices.Count / StaticModel.Stride;
        (_vao, _vbo) = StaticModel.Upload(gl, vertices);
    }

    /// <summary>Everything, with the object shader (or a shadow one) bound.</summary>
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
