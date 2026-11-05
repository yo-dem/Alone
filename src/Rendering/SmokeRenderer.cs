using System.Numerics;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The smoke of the hearths lit (5 November 2026: "fai uscire un fumo dal comignolo"): out of each chimney's top, a stream of soft grey
/// puffs that rise, slow, swell, drift with the wind and fade. As the rain there is no particle data: each puff takes its age and its way
/// from its index and the time, so the stream never stops nor jumps; drawn as round soft quads facing the camera, blended over the scene
/// (premultiplied), hidden by what stands before them, lit by the sky's light of the moment.
/// </summary>
public sealed class SmokeRenderer : IDisposable
{
    public const int MostFlues = 8;
    private const int Puffs = 48; // (each flue's, alive at once)

    private const string VertexSource = "#version 330 core\n" + SkyRenderer.Hash + """
        uniform mat4 uViewProj;
        uniform vec3 uCameraPos;
        uniform float uTime;
        uniform vec3 uFlues[8];
        uniform vec3 uWind;

        out vec2 vAt;
        out float vAlpha;

        const float Life = 9.0, Rise = 7.0;

        void main()
        {
            int puff = gl_VertexID / 6, corner = gl_VertexID % 6;
            int flue = clamp(puff / 48, 0, 7); // (never past uFlues, whatever is drawn)
            float id = float(puff);
            vec3 seed = vec3(hash13(vec3(id, 1.0, 9.0)), hash13(vec3(id, 2.0, 4.0)), hash13(vec3(id, 3.0, 6.0)));
            // (Its age: evenly spread along the stream, a little off, so the puffs come one by one.)
            float age = fract(uTime / Life + float(puff % 48) / 48.0 + 0.3 * seed.x / 48.0);
            vec3 pos = uFlues[flue] + vec3(0.0, Rise * sqrt(age), 0.0) + uWind * pow(age, 1.4) * 5.0
                + (seed - 0.5) * vec3(0.9, 0.4, 0.9) * age;
            float size = 0.2 + 1.3 * age * (0.8 + 0.4 * seed.z);
            vec2 at = vec2((corner == 1 || corner == 2 || corner == 4) ? 1.0 : -1.0, (corner == 2 || corner == 4 || corner == 5) ? 1.0 : -1.0);
            vec3 toCamera = normalize(uCameraPos - pos);
            vec3 right = normalize(cross(vec3(0.0, 1.0, 0.0), toCamera));
            vec3 up = cross(toCamera, right);
            pos += (right * at.x + up * at.y) * size;
            vAt = at;
            // (Thickening at once at the top, thinning as it goes; none very near the eyes.)
            vAlpha = smoothstep(0.0, 0.06, age) * pow(1.0 - age, 1.6) * (0.55 + 0.3 * seed.y) * smoothstep(0.5, 2.0, distance(pos, uCameraPos));
            gl_Position = uViewProj * vec4(pos, 1.0);
        }
        """;

    private const string FragmentSource = """
        #version 330 core
        in vec2 vAt;
        in float vAlpha;
        uniform vec3 uColor;
        out vec4 FragColor;

        void main()
        {
            float d = dot(vAt, vAt);
            float a = vAlpha * smoothstep(1.0, 0.15, d) * 0.5;
            FragColor = vec4(uColor * a, a);
        }
        """;

    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly uint _vao;

    public SmokeRenderer(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl, VertexSource, FragmentSource);
        _vao = gl.GenVertexArray();
    }

    /// <summary>Draws the smoke of <paramref name="flues"/> (at most <see cref="MostFlues"/>), its grey lit by <paramref name="light"/>, drifting with <paramref name="wind"/>.</summary>
    public void Draw(Matrix4x4 viewProjection, Vector3 camera, float time, IReadOnlyList<Vector3> flues, Vector3 light, Vector3 wind)
    {
        int count = Math.Min(flues.Count, MostFlues);
        if (count == 0) return;
        _shader.Use();
        _shader.Set("uViewProj", viewProjection);
        _shader.Set("uCameraPos", camera);
        _shader.Set("uTime", time);
        _shader.Set("uWind", wind);
        _shader.Set("uColor", light);
        for (int i = 0; i < count; i++) _shader.Set($"uFlues[{i}]", flues[i]);

        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(false);
        _gl.Disable(EnableCap.CullFace);
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)(count * Puffs * 6));
        _gl.Enable(EnableCap.CullFace);
        _gl.DepthMask(true);
        _gl.Disable(EnableCap.Blend);
    }

    public void Dispose()
    {
        _gl.DeleteVertexArray(_vao);
        _shader.Dispose();
    }
}
