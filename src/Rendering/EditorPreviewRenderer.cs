using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>A transient object mesh, rebuilt only when its model/scale/rotation changes.</summary>
public sealed unsafe class EditorPreviewRenderer(GL gl) : IDisposable
{
    private uint _vao, _vbo;
    private int _count;
    private MapObject? _shape;

    public void Draw(Shader shader, MapObject preview, List<float>? stoneVertices)
    {
        var shape = preview with { Position = Vector3.Zero };
        if (shape != _shape)
        {
            Dispose();
            var mesh = preview.Kind == MapObjectKind.Stone ? stoneVertices! : TreeModels.Build(preview.Variant, 1).ToList();
            int stride = preview.Kind == MapObjectKind.Stone ? StaticModel.Stride : TreeModels.FloatsPerVertex;
            var transform = Matrix4x4.CreateScale(preview.Scale) * Matrix4x4.CreateRotationY(preview.Yaw) * Matrix4x4.CreateRotationX(preview.Tilt);
            Matrix4x4.Invert(transform, out var inverse);
            var normals = Matrix4x4.Transpose(inverse);
            var tint = preview.Kind == MapObjectKind.Stone ? new Vector3(0.97f, 0.91f, 0.86f) * preview.Shade : Vector3.One;
            var vertices = new List<float>(mesh.Count);
            for (int i = 0; i < mesh.Count; i += stride)
            {
                var p = Vector3.Transform(new(mesh[i], mesh[i + 1], mesh[i + 2]), transform);
                var n = Vector3.Normalize(Vector3.TransformNormal(new(mesh[i + 3], mesh[i + 4], mesh[i + 5]), normals));
                var c = new Vector3(mesh[i + 6], mesh[i + 7], mesh[i + 8]) * tint;
                vertices.AddRange([p.X, p.Y, p.Z, n.X, n.Y, n.Z, c.X, c.Y, c.Z, mesh[i + 9]]);
            }
            (_vao, _vbo) = StaticModel.Upload(gl, vertices);
            _count = vertices.Count / StaticModel.Stride;
            _shape = shape;
        }
        shader.Set("uModel", Matrix4x4.CreateTranslation(preview.Position));
        gl.BindVertexArray(_vao);
        gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)_count);
        gl.BindVertexArray(0);
        shader.Set("uModel", Matrix4x4.Identity);
    }

    public void Dispose()
    {
        if (_vao != 0) gl.DeleteVertexArray(_vao);
        if (_vbo != 0) gl.DeleteBuffer(_vbo);
        _vao = _vbo = 0; _shape = null;
    }
}
