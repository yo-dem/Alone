using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The block the next blow would land on, a little brighter than the others: its boxes drawn
/// again over the scene, multiplying what is there (so it reads the same by day and by night),
/// with no edge. Depth tested, pulled a hair toward the eye, no depth written.
/// </summary>
public sealed unsafe class BlockMark : IDisposable
{
    private const string VertexSource = """
        #version 330 core
        layout(location = 0) in vec3 aCorner;
        uniform mat4 uViewProj;
        uniform vec3 uMin, uSize;
        void main() { gl_Position = uViewProj * vec4(uMin + uSize * aCorner, 1.0); }
        """;

    private const string FragmentSource = """
        #version 330 core
        uniform float uGain; // how much brighter (0.3: by three tenths)
        out vec4 FragColor;
        void main() { FragColor = vec4(vec3(uGain), 1.0); }
        """;

    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly uint _vao, _vbo;

    public BlockMark(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl, VertexSource, FragmentSource);
        _vao = gl.GenVertexArray();
        _vbo = gl.GenBuffer();
        gl.BindVertexArray(_vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        // The six faces of the unit cube, two triangles each (drawn without culling: the far ones fail the depth test).
        var corners = new List<float>();
        Span<float> corner = stackalloc float[3];
        for (int axis = 0; axis < 3; axis++)
        for (int side = 0; side < 2; side++)
        {
            int a = (axis + 1) % 3, b = (axis + 2) % 3;
            foreach (var (u, v) in new[] { (0, 0), (1, 0), (1, 1), (0, 0), (1, 1), (0, 1) })
            {
                (corner[axis], corner[a], corner[b]) = (side, u, v);
                corners.AddRange(corner);
            }
        }
        fixed (float* data = corners.ToArray())
            gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(corners.Count * sizeof(float)), data, BufferUsageARB.StaticDraw);
        gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 3 * sizeof(float), (void*)0);
        gl.EnableVertexAttribArray(0);
        gl.BindVertexArray(0);
    }

    public void Draw(Matrix4x4 viewProjection, ReadOnlySpan<Box> boxes, float gain)
    {
        if (boxes.Length == 0) return;
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.DstColor, BlendingFactor.One); // (what is there, times 1 + gain)
        _gl.DepthMask(false);
        _gl.Disable(EnableCap.CullFace);
        _gl.Enable(EnableCap.PolygonOffsetFill);
        _gl.PolygonOffset(-1f, -1f);
        _shader.Use();
        _shader.Set("uViewProj", viewProjection);
        _shader.Set("uGain", gain);
        _gl.BindVertexArray(_vao);
        foreach (var box in boxes)
        {
            _shader.Set("uMin", box.Min);
            _shader.Set("uSize", box.Max - box.Min);
            _gl.DrawArrays(PrimitiveType.Triangles, 0, 36);
        }
        _gl.BindVertexArray(0);
        _gl.Disable(EnableCap.PolygonOffsetFill);
        _gl.Enable(EnableCap.CullFace);
        _gl.DepthMask(true);
        _gl.Disable(EnableCap.Blend);
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
        _shader.Dispose();
    }
}
