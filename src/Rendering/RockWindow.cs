using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// With the camera inside the rock (it goes through the blocks round a character in a dug
/// spire), the screen is the dark of the rock save for a round window onto the character, its
/// rim softened; and inside the window, whatever is seen inside the rock is dark too (the
/// terrain under a spire, its grass, the blocks' back faces: the rock has no faces inside).
/// What is solid comes from a small map of the blocks round the character (<see cref="Unit"/>:
/// one texel a column and half-metre step), rebuilt when it moves to another column or the
/// blocks change; where a pixel's point is, from the scene's depth (the water's snapshot).
/// A triangle over the whole screen, blended over the scene, no depth.
/// </summary>
public sealed unsafe class RockWindow : IDisposable
{
    public const int Unit = 14; // (13 is the stone pictures': StructureRenderer.Unit)
    private const int Across = 32, Steps = 40; // (columns each way; half-metre steps: 20 m)
    private const float Below = 8f;            // (metres of the map under the feet)

    private const string VertexSource = """
        #version 330 core
        out vec2 vNdc;
        void main()
        {
            vNdc = vec2(gl_VertexID == 1 ? 3.0 : -1.0, gl_VertexID == 2 ? 3.0 : -1.0);
            gl_Position = vec4(vNdc, 0.0, 1.0);
        }
        """;

    private const string FragmentSource = """
        #version 330 core
        in vec2 vNdc;
        uniform vec2 uCenter;   // the window's middle (NDC)
        uniform float uRadius;  // its radius (in NDC heights)
        uniform float uAspect;  // width over height
        uniform float uShade;   // 0 none, 1 the rock fully dark round the window
        uniform sampler2D uDepth;
        uniform sampler3D uRock;
        uniform mat4 uInvViewProj;
        uniform vec3 uEye;
        uniform vec3 uRockOrigin; // the map's lowest corner
        uniform vec3 uRockSize;   // and its size (metres)
        out vec4 FragColor;
        const vec3 RockInside = vec3(0.025, 0.015, 0.04);
        void main()
        {
            float d = length((vNdc - uCenter) * vec2(uAspect, 1.0));
            float dark = smoothstep(uRadius, uRadius * 1.25, d);
            if (dark < 0.997)
            {
                float depth = texture(uDepth, vNdc * 0.5 + 0.5).r;
                if (depth < 1.0)
                {
                    vec4 w = uInvViewProj * vec4(vNdc, depth * 2.0 - 1.0, 1.0);
                    vec3 p = w.xyz / w.w;
                    p += normalize(uEye - p) * 0.03; // (a hair toward the eye: a face of the rock seen from inside is in it)
                    vec3 c = (p - uRockOrigin) / uRockSize;
                    if (all(greaterThan(c, vec3(0.0))) && all(lessThan(c, vec3(1.0))) && texture(uRock, c).r > 0.5) dark = 1.0;
                }
            }
            dark *= uShade;
            if (dark < 0.003) discard;
            FragColor = vec4(RockInside, dark);
        }
        """;

    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly uint _vao, _texture;
    private readonly byte[] _data = new byte[Across * Across * Steps];
    private (int X, int Y, int Z) _origin = (int.MinValue, 0, 0);
    private int _version = -1;

    public RockWindow(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl, VertexSource, FragmentSource);
        _vao = gl.GenVertexArray();
        _texture = gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture3D, _texture);
        gl.TexParameter(TextureTarget.Texture3D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
        gl.TexParameter(TextureTarget.Texture3D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
        gl.TexParameter(TextureTarget.Texture3D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        gl.TexParameter(TextureTarget.Texture3D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        gl.TexParameter(TextureTarget.Texture3D, TextureParameterName.TextureWrapR, (int)TextureWrapMode.ClampToEdge);
        gl.BindTexture(TextureTarget.Texture3D, 0);
    }

    // The map round the feet: rebuilt when they are in another column or step, or the blocks changed.
    private void Update(Blocks blocks, Vector3 feet)
    {
        var origin = ((int)MathF.Floor(feet.X) - Across / 2, (int)MathF.Floor((feet.Y - Below) / Blocks.Step), (int)MathF.Floor(feet.Z) - Across / 2);
        if (origin == _origin && blocks.Version == _version) return;
        (_origin, _version) = (origin, blocks.Version);
        for (int z = 0; z < Across; z++)
        for (int y = 0; y < Steps; y++)
        for (int x = 0; x < Across; x++)
        {
            var at = new Vector3(origin.Item1 + x + 0.5f, (origin.Item2 + y + 0.5f) * Blocks.Step, origin.Item3 + z + 0.5f);
            _data[(z * Steps + y) * Across + x] = blocks.Inside(at) ? (byte)255 : (byte)0;
        }
        _gl.BindTexture(TextureTarget.Texture3D, _texture);
        _gl.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        fixed (byte* p = _data)
            _gl.TexImage3D(TextureTarget.Texture3D, 0, InternalFormat.R8, Across, Steps, Across, 0, PixelFormat.Red, PixelType.UnsignedByte, p);
        _gl.PixelStore(PixelStoreParameter.UnpackAlignment, 4);
    }

    /// <param name="center">The window's middle, in NDC.</param>
    /// <param name="radius">Its radius, in NDC heights (1 is half the screen's height).</param>
    /// <param name="depthUnit">The unit holding the scene's depth.</param>
    public void Draw(Blocks blocks, Vector3 feet, Vector3 eye, Matrix4x4 viewProjection, int depthUnit, Vector2 center, float radius, float aspect, float shade)
    {
        if (shade <= 0f) return;
        Update(blocks, feet);
        Matrix4x4.Invert(viewProjection, out var inverse);
        _gl.ActiveTexture(TextureUnit.Texture0 + Unit);
        _gl.BindTexture(TextureTarget.Texture3D, _texture);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.Disable(EnableCap.DepthTest);
        _gl.DepthMask(false);
        _shader.Use();
        _shader.Set("uCenter", center);
        _shader.Set("uRadius", radius);
        _shader.Set("uAspect", aspect);
        _shader.Set("uShade", shade);
        _shader.Set("uDepth", depthUnit);
        _shader.Set("uRock", Unit);
        _shader.Set("uInvViewProj", inverse);
        _shader.Set("uEye", eye);
        _shader.Set("uRockOrigin", new Vector3(_origin.X, _origin.Y * Blocks.Step, _origin.Z));
        _shader.Set("uRockSize", new Vector3(Across, Steps * Blocks.Step, Across));
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
        _gl.BindVertexArray(0);
        _gl.DepthMask(true);
        _gl.Enable(EnableCap.DepthTest);
        _gl.Disable(EnableCap.Blend);
    }

    public void Dispose()
    {
        _gl.DeleteTexture(_texture);
        _gl.DeleteVertexArray(_vao);
        _shader.Dispose();
    }
}
