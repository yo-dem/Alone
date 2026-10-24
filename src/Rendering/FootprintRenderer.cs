using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// Draws the footprints (<see cref="Footprints"/>) within <see cref="Reach"/> of the eye: each a small
/// quad laid on the ground along its normal, the print's shape cut out in the fragment shader (a boot's
/// sole and heel, a cloven hoof, a paw with three toes) and multiplied over what is there: the snow
/// turns a shadowed blue in it. Only where snow is seen (the shaders' snowCover), so a print where the
/// snow has melted is gone too. Drawn right after the terrain, with the depth test and no depth writes,
/// pulled a little toward the eye so it lies on the ground mesh.
/// </summary>
public sealed class FootprintRenderer : IDisposable
{
    public const float Reach = 70f;
    private const int Floats = 11; // position, heading, length, width, kind, normal, freshness

    private readonly GL _gl;
    private readonly uint _vao, _vbo;
    private float[] _data = new float[Footprints.Most * Floats];
    private int _count;

    public FootprintRenderer(GL gl)
    {
        _gl = gl;
        _vao = gl.GenVertexArray();
        _vbo = gl.GenBuffer();
        gl.BindVertexArray(_vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        unsafe
        {
            gl.EnableVertexAttribArray(0);
            gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, Floats * sizeof(float), (void*)0);
            gl.VertexAttribDivisor(0, 1);
            gl.EnableVertexAttribArray(1);
            gl.VertexAttribPointer(1, 4, VertexAttribPointerType.Float, false, Floats * sizeof(float), (void*)(3 * sizeof(float)));
            gl.VertexAttribDivisor(1, 1);
            gl.EnableVertexAttribArray(2);
            gl.VertexAttribPointer(2, 4, VertexAttribPointerType.Float, false, Floats * sizeof(float), (void*)(7 * sizeof(float)));
            gl.VertexAttribDivisor(2, 1);
        }
        gl.BindVertexArray(0);
    }

    /// <summary>Draws the prints near <paramref name="eye"/> with <paramref name="shader"/> (its world uniforms already set).</summary>
    public void Draw(Shader shader, Footprints prints, Vector3 eye)
    {
        _count = 0;
        foreach (var p in prints.All)
        {
            if (Vector3.DistanceSquared(p.Position, eye) > Reach * Reach) continue;
            int o = _count++ * Floats;
            _data[o] = p.Position.X; _data[o + 1] = p.Position.Y; _data[o + 2] = p.Position.Z;
            _data[o + 3] = p.Heading; _data[o + 4] = p.Length; _data[o + 5] = p.Width; _data[o + 6] = (float)p.Kind;
            _data[o + 7] = p.Normal.X; _data[o + 8] = p.Normal.Y; _data[o + 9] = p.Normal.Z; _data[o + 10] = Footprints.Fresh(p);
        }
        if (_count == 0) return;
        shader.Use();
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BufferData<float>(BufferTargetARB.ArrayBuffer, _data.AsSpan(0, _count * Floats), BufferUsageARB.StreamDraw);
        bool culled = _gl.IsEnabled(EnableCap.CullFace);
        _gl.Disable(EnableCap.CullFace);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.DstColor, BlendingFactor.Zero); // (multiplied over the snow)
        _gl.DepthMask(false);
        _gl.Enable(EnableCap.PolygonOffsetFill);
        _gl.PolygonOffset(-2f, -4f);
        _gl.DrawArraysInstanced(PrimitiveType.TriangleStrip, 0, 4, (uint)_count);
        _gl.Disable(EnableCap.PolygonOffsetFill);
        _gl.DepthMask(true);
        _gl.Disable(EnableCap.Blend);
        if (culled) _gl.Enable(EnableCap.CullFace);
        _gl.BindVertexArray(0);
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
    }
}
