using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The blocks the next blow would break (or, one day, the place a block would go): the twelve
/// edges of their box, drawn as thin bright bars a hair outside it (glowing a little, so they read
/// by day and by night). Depth tested, pulled a hair toward the eye, no depth written.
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
        uniform vec3 uColor;
        out vec4 FragColor;
        void main() { FragColor = vec4(uColor, 1.0); }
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

    /// <summary>How thick the edges are (metres), and how far outside the box they stand.</summary>
    public const float EdgeWidth = 0.035f, EdgeOut = 0.012f;

    /// <summary>The edges of <paramref name="box"/>, in <paramref name="color"/> (linear HDR: over 1 it glows).</summary>
    public void DrawEdges(Matrix4x4 viewProjection, Box box, Vector3 color)
    {
        _gl.DepthMask(false);
        _gl.Disable(EnableCap.CullFace);
        _gl.Enable(EnableCap.PolygonOffsetFill);
        _gl.PolygonOffset(-1f, -1f);
        _shader.Use();
        _shader.Set("uViewProj", viewProjection);
        _shader.Set("uColor", color);
        _gl.BindVertexArray(_vao);
        Vector3 min = box.Min - new Vector3(EdgeOut), max = box.Max + new Vector3(EdgeOut), half = new(EdgeWidth / 2);
        // Each edge runs along one axis, at one of the four corners across it.
        for (int axis = 0; axis < 3; axis++)
        for (int corner = 0; corner < 4; corner++)
        {
            Vector3 from = min, size = new(EdgeWidth);
            int a = (axis + 1) % 3, b = (axis + 2) % 3;
            from[a] = (corner & 1) == 0 ? min[a] : max[a];
            from[b] = (corner & 2) == 0 ? min[b] : max[b];
            from -= half;
            from[axis] = min[axis] - half[axis];
            size[axis] = max[axis] - min[axis] + EdgeWidth;
            _shader.Set("uMin", from);
            _shader.Set("uSize", size);
            _gl.DrawArrays(PrimitiveType.Triangles, 0, 36);
        }
        _gl.BindVertexArray(0);
        _gl.Disable(EnableCap.PolygonOffsetFill);
        _gl.Enable(EnableCap.CullFace);
        _gl.DepthMask(true);
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
        _shader.Dispose();
    }
}
