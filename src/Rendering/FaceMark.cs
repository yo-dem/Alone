using System.Numerics;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The face of a block the next blow would land on, lit: a pale veil over it with a brighter
/// edge, drawn over the scene (depth tested, a hair off the face, no depth written).
/// </summary>
public sealed unsafe class FaceMark : IDisposable
{
    private const string VertexSource = """
        #version 330 core
        layout(location = 0) in vec2 aCorner;
        uniform mat4 uViewProj;
        uniform vec3 uOrigin, uAlong, uUp;
        out vec2 vAt;
        void main()
        {
            vAt = aCorner;
            gl_Position = uViewProj * vec4(uOrigin + uAlong * aCorner.x + uUp * aCorner.y, 1.0);
        }
        """;

    private const string FragmentSource = """
        #version 330 core
        in vec2 vAt;
        uniform vec2 uSize;   // the face, in metres
        uniform vec4 uColor;  // linear HDR, and how much of the veil
        out vec4 FragColor;
        void main()
        {
            vec2 metres = min(vAt, 1.0 - vAt) * uSize;
            float edge = 1.0 - smoothstep(0.035, 0.05, min(metres.x, metres.y));
            FragColor = vec4(uColor.rgb, mix(uColor.a, 0.9, edge));
        }
        """;

    private const float Off = 0.004f; // (metres off the face: no fighting with it for the depth)
    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly uint _vao, _vbo;

    public FaceMark(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl, VertexSource, FragmentSource);
        _vao = gl.GenVertexArray();
        _vbo = gl.GenBuffer();
        gl.BindVertexArray(_vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        ReadOnlySpan<float> corners = [0, 0, 1, 0, 1, 1, 0, 0, 1, 1, 0, 1];
        fixed (float* data = corners)
            gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(corners.Length * sizeof(float)), data, BufferUsageARB.StaticDraw);
        gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 2 * sizeof(float), (void*)0);
        gl.EnableVertexAttribArray(0);
        gl.BindVertexArray(0);
    }

    /// <summary>The face of the box <paramref name="min"/>–<paramref name="max"/> that looks along <paramref name="normal"/> (an axis).</summary>
    public void Draw(Matrix4x4 viewProjection, Vector3 min, Vector3 max, Vector3 normal, Vector4 color)
    {
        int axis = MathF.Abs(normal.X) > 0.5f ? 0 : MathF.Abs(normal.Y) > 0.5f ? 1 : 2;
        int a = (axis + 1) % 3, b = (axis + 2) % 3;
        Vector3 origin = min, along = default, up = default;
        origin[axis] = (normal[axis] > 0f ? max[axis] : min[axis]) + MathF.Sign(normal[axis]) * Off;
        along[a] = max[a] - min[a];
        up[b] = max[b] - min[b];

        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(false);
        _gl.Disable(EnableCap.CullFace);
        _shader.Use();
        _shader.Set("uViewProj", viewProjection);
        _shader.Set("uOrigin", origin);
        _shader.Set("uAlong", along);
        _shader.Set("uUp", up);
        _shader.Set("uSize", new Vector2(along[a], up[b]));
        _shader.Set("uColor", color);
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 6);
        _gl.BindVertexArray(0);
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
