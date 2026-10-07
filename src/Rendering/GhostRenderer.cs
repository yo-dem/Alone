using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The ghosts of the night (<see cref="Ghosts"/>): each an upright sheet turned toward the camera,
/// on which the fragment shader paints a veiled figure of light (a round head with two hollows for
/// eyes, a veil widening to a wavy, fading hem, folds running down it, a glow at the heart),
/// swaying; blended additively into the HDR scene after the opaque geometry, which hides them.
/// There are a handful at most, so each is its own draw call.
/// </summary>
public sealed class GhostRenderer : IDisposable
{
    private const float Width = 1.5f, Height = 2.3f;

    private const string VertexSource = """
        #version 330 core
        layout(location = 0) in vec2 aCorner; // x -1..1, y 0..1

        uniform mat4 uViewProj;
        uniform vec3 uCameraPos;
        uniform vec3 uPosition; // the hem's middle
        uniform vec2 uSize;     // width, height
        uniform float uTime;
        uniform float uPhase;

        out vec2 vUv;

        void main()
        {
            vec3 toCamera = uCameraPos - uPosition;
            vec2 facing = length(toCamera.xz) > 0.001 ? normalize(toCamera.xz) : vec2(1.0, 0.0);
            vec3 right = vec3(-facing.y, 0.0, facing.x);
            // The whole figure bobs; the head leans from side to side over the hem.
            float bob = 0.12 * sin(uTime * 1.3 + uPhase);
            float lean = 0.1 * sin(uTime * 0.9 + uPhase * 1.7) * aCorner.y;
            vec3 world = uPosition + right * (aCorner.x * uSize.x * 0.5 + lean) + vec3(0.0, aCorner.y * uSize.y + bob, 0.0);
            vUv = aCorner;
            gl_Position = uViewProj * vec4(world, 1.0);
        }
        """;

    private const string FragmentSource = """
        #version 330 core
        in vec2 vUv;

        uniform float uTime;
        uniform float uPhase;
        uniform float uFade;

        out vec4 FragColor;

        void main()
        {
            float x = vUv.x, y = vUv.y;
            // Half the figure's width at this height: a round head on a veil widening downward.
            float up = (y - 0.8) / 0.2;
            float head = sqrt(max(1.0 - up * up, 0.0)) * 0.3;
            float veil = 0.3 + 0.5 * smoothstep(0.8, 0.0, y);
            float half_ = y > 0.8 ? head : veil;
            // The hem hangs in waves that travel along it.
            float hem = 0.1 + 0.07 * sin(x * 9.0 + uTime * 2.2 + uPhase) + 0.04 * sin(x * 17.0 - uTime * 3.1);
            float body = smoothstep(half_, half_ * 0.55, abs(x)) * smoothstep(hem, hem + 0.3, y) * step(y, 1.0);
            // Folds running down the veil, and a brighter heart.
            float folds = 0.72 + 0.28 * sin(x * 15.0 + sin(y * 5.0 - uTime * 1.6 + uPhase) * 1.5);
            float heart = exp(-(x * x * 14.0 + (y - 0.55) * (y - 0.55) * 22.0));
            // Two hollows for eyes.
            vec2 e = vec2(abs(x) - 0.11, (y - 0.82) * 0.75);
            float eyes = smoothstep(0.03, 0.075, length(e));
            // (Faint: the scene is dark, and the bloom and the night's exposure do the rest.)
            vec3 color = vec3(0.3, 0.55, 1.0) * folds * 0.4 + vec3(0.75, 0.9, 1.0) * heart * 0.7;
            FragColor = vec4(color * body * eyes * uFade, 1.0);
        }
        """;

    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly uint _vao, _vbo;

    public unsafe GhostRenderer(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl, VertexSource, FragmentSource);
        _vao = gl.GenVertexArray();
        _vbo = gl.GenBuffer();
        gl.BindVertexArray(_vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        ReadOnlySpan<float> corners = [-1f, 0f, 1f, 0f, 1f, 1f, -1f, 0f, 1f, 1f, -1f, 1f];
        fixed (float* p = corners)
            gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(corners.Length * sizeof(float)), p, BufferUsageARB.StaticDraw);
        gl.EnableVertexAttribArray(0);
        gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 2 * sizeof(float), (void*)0);
        gl.BindVertexArray(0);
    }

    /// <summary>Draws the ghosts into the HDR scene (after the opaque geometry and the water).</summary>
    public void Draw(IReadOnlyList<GhostView> ghosts, Matrix4x4 viewProjection, Vector3 camera, float time)
    {
        if (ghosts.Count == 0) return;
        _shader.Use();
        _shader.Set("uViewProj", viewProjection);
        _shader.Set("uCameraPos", camera);
        _shader.Set("uSize", new Vector2(Width, Height));
        _shader.Set("uTime", time);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.One, BlendingFactor.One);
        _gl.DepthMask(false);
        _gl.Disable(EnableCap.CullFace);
        _gl.BindVertexArray(_vao);
        foreach (var ghost in ghosts)
        {
            _shader.Set("uPosition", ghost.Position);
            _shader.Set("uPhase", ghost.Phase);
            _shader.Set("uFade", ghost.Fade);
            _gl.DrawArrays(PrimitiveType.Triangles, 0, 6);
        }
        _gl.BindVertexArray(0);
        _gl.Enable(EnableCap.CullFace);
        _gl.DepthMask(true);
        _gl.Disable(EnableCap.Blend);
    }

    public void Dispose()
    {
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteBuffer(_vbo);
        _shader.Dispose();
    }
}
