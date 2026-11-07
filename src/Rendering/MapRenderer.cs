using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// Draws the map (<see cref="WorldMap"/>) as pixel art: a small picture worked out on the CPU each frame, a texel a cell of the map
/// (sampled at its middle, so turning the minimap steps its pixels rather than blurring them), shown over the screen in big square
/// pixels with nearest filtering. The minimap turns with the view (the player's way up); the full map has the north (−z) up and the
/// player's triangle turns. On texture unit 0 while drawn, as the HUD's atlas (both are bound again by their own passes every frame).
/// </summary>
public sealed unsafe class MapRenderer : IDisposable
{
    private const string VertexSource = """
        #version 330 core
        layout(location = 0) in vec2 aPos;
        uniform vec4 uRect; // x, y, w, h in pixels, top left origin
        uniform vec2 uScreen;
        uniform float uTop; // the far (top) edge's width over the near one's: 1 flat, less a tray seen in perspective
        uniform float uSkew; // pixels the far edge stands aside from the near one (the tray swaying)
        out vec2 vUv;
        void main()
        {
            vUv = aPos;
            float across = mix(uTop, 1.0, aPos.y);
            vec2 p = vec2(uRect.x + uRect.z * (0.5 + (aPos.x - 0.5) * across) + uSkew * (1.0 - aPos.y), uRect.y + aPos.y * uRect.w);
            // (w the inverse of the width there: the picture drawn across the trapezoid as a plane going away, its far rows closer together.)
            float w = 1.0 / across;
            gl_Position = vec4(vec2(p.x / uScreen.x * 2.0 - 1.0, 1.0 - p.y / uScreen.y * 2.0) * w, 0.0, w);
        }
        """;

    private const string FragmentSource = """
        #version 330 core
        in vec2 vUv;
        uniform sampler2D uMap;
        uniform float uAlpha;
        out vec4 FragColor;
        void main() { vec4 c = texture(uMap, vUv); FragColor = vec4(c.rgb, c.a * uAlpha); }
        """;

    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly uint _vao, _vbo, _texture;
    private uint[] _pixels = [];
    private int _texWidth, _texHeight;

    // The palette (sRGB, as the HUD's colours), by WorldMap.Kind: few flat colours, as the world's own.
    private static readonly Vector3[] Palette =
    [
        new(24, 20, 36),    // pending
        new(40, 36, 92),    // deep water
        new(66, 72, 142),   // water
        new(150, 120, 162), // beach (the violet sand)
        new(198, 152, 122), // desert sand
        new(178, 160, 98),  // hay
        new(118, 132, 72),  // green meadow
        new(54, 52, 100),   // indigo woods
        new(150, 88, 122),  // pink woods
        new(42, 112, 112),  // turquoise woods
        new(112, 98, 124),  // rock
        new(222, 224, 238), // snow
        new(242, 232, 204), // path (paler since the unexplored went beige, 8 November 2026; 216, 198, 152 before)
    ];
    private static readonly float[] Shades = [1.16f, 1f, 0.78f];
    private static readonly uint Unexplored = Rgba(214, 192, 142), Dark = Rgba(10, 8, 18), Building = Rgba(156, 150, 168), BuildingEdge = Rgba(44, 38, 56),
        Arrow = Rgba(255, 244, 200), ArrowEdge = Rgba(20, 14, 30), Ink = Rgba(74, 54, 38), Paper = Rgba(234, 218, 178), Char = Rgba(40, 22, 14), Scorch = Rgba(128, 76, 38);
    private static readonly Vector3 Browned = new(186, 146, 96);
    private const int Margin = 5; // (texels of ragged paper outside the neat line)
    private static readonly Vector3 GridInk = new(96, 74, 52);
    private const int GridTexels = 16, BorderStep = 4;

    public MapRenderer(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl, VertexSource, FragmentSource);
        _vao = gl.GenVertexArray();
        _vbo = gl.GenBuffer();
        gl.BindVertexArray(_vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        float[] quad = [0, 0, 1, 0, 1, 1, 0, 0, 1, 1, 0, 1];
        fixed (float* p = quad)
            gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(quad.Length * sizeof(float)), p, BufferUsageARB.StaticDraw);
        gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 2 * sizeof(float), (void*)0);
        gl.EnableVertexAttribArray(0);
        gl.BindVertexArray(0);
        _texture = gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture2D, _texture);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
    }

    /// <summary>A building on the map: its box across the floor (x, z), from <see cref="Building.RoomBox"/> and a wall more.</summary>
    public readonly record struct Mark(Vector2 Min, Vector2 Max);

    /// <summary>
    /// A picture <paramref name="texels"/> wide and <paramref name="rows"/> high, centred on <paramref name="center"/> (x, z), each texel
    /// <paramref name="metres"/> across, its up the way <paramref name="up"/> (a unit vector across the ground); drawn at (x, y) on a screen
    /// <paramref name="screen"/> in pixels <paramref name="pixel"/> wide. <paramref name="fog"/>: the unexplored black.
    /// The player's triangle in the middle, pointing <paramref name="facing"/>.
    /// </summary>
    public void Draw(WorldMap map, Vector2 center, Vector2 up, float metres, int texels, int rows, bool fog, IReadOnlyList<Mark> marks,
        Vector2 facing, float x, float y, float pixel, Vector2 screen, float opacity = 1f, float top = 1f, float tall = -1f, bool rim = false, float skew = 0f)
    {
        if (_pixels.Length < texels * rows) _pixels = new uint[texels * rows];
        var right = new Vector2(-up.Y, up.X);
        float midX = (texels - 1) / 2f, midY = (rows - 1) / 2f;
        for (int row = 0; row < rows; row++)
        for (int col = 0; col < texels; col++)
        {
            var at = center + right * ((col - midX) * metres) + up * ((midY - row) * metres);
            uint look = Look(map, at, fog, marks, rim ? Unexplored : Dark); // (the chart's unexplored savanna beige, the open minimap's dark: "con le zone oscurate", 8 November 2026)
            // As a chart (rim): a grid of lines fixed on the world, every GridTexels texels (they go with it as one walks), over land and sea.
            if (rim) { float span = GridTexels * metres; if (Mod(at.X, span) < metres || Mod(at.Y, span) < metres) look = Blend(look, GridInk, 0.38f); }
            _pixels[row * texels + col] = look;
        }
        // The triangle: the way it points as seen on the picture (its up toward `up`), drawn over in the picture's own pixels.
        var dir = Vector2.Normalize(new Vector2(Vector2.Dot(facing, right), Vector2.Dot(facing, up)));
        for (int row = 0; row < rows; row++)
        for (int col = 0; col < texels; col++)
        {
            float u = col - midX, v = midY - row;
            if (MathF.Abs(u) > 5f || MathF.Abs(v) > 5f) continue;
            // In the triangle's frame: along its way, and across.
            float along = u * dir.X + v * dir.Y, across = -u * dir.Y + v * dir.X;
            if (InTriangle(along, across, 1f)) _pixels[row * texels + col] = Arrow;
            else if (InTriangle(along, across, 1.6f)) _pixels[row * texels + col] = ArrowEdge;
        }
        // The border of a chart (8 November 2026: "fai i bordi in modo da sembrare una cartina geografica"), drawn in the picture so it leans with the
        // tray. Its outside a margin of paper, ragged and burnt as an old map's ("rendi un po' irregolari i bordi e bruciaticci come nelle vere mappe
        // antiche"): cut away by a wandering depth (clear there), charred, scorched, then the paper browning toward it. Inside it the neat line:
        // an ink line, a band of paper with a chequer of ink every BorderStep along its middle, an ink line in.
        if (rim)
            for (int row = 0; row < rows; row++)
            for (int col = 0; col < texels; col++)
            {
                int fromSide = Math.Min(col, texels - 1 - col), fromEnd = Math.Min(row, rows - 1 - row), ring = Math.Min(fromSide, fromEnd);
                if (ring >= Margin + 5) continue;
                bool across = fromEnd <= fromSide; // (on the top or the foot: along the columns)
                int along = across ? col : row, side = across ? (row < rows / 2 ? 0 : 1) : (col < texels / 2 ? 2 : 3);
                if (ring >= Margin)
                {
                    int band = ring - Margin;
                    _pixels[row * texels + col] = band is 0 or 4 ? Ink : band == 2 && along / BorderStep % 2 == 0 ? Ink : Paper;
                    continue;
                }
                float cut = 0.6f + 2.4f * Wander(along * 0.11f, side) + (Hash(along, side) < 0.06f ? 1f : 0f); // (a nick here and there)
                float into = ring + 0.5f - cut;
                _pixels[row * texels + col] = into < 0f ? 0u : into < 1f ? Char : into < 2f ? Scorch : Blend(Paper, Browned, Math.Clamp(1f - (into - 2f) / 3f, 0f, 1f) * 0.7f);
            }
        Upload(texels, rows);
        _shader.Use();
        _shader.Set("uScreen", screen);
        _shader.Set("uRect", new Vector4(x, y, texels * pixel, tall > 0f ? tall : rows * pixel));
        _shader.Set("uTop", top);
        _shader.Set("uSkew", skew);
        _shader.Set("uMap", 0);
        _shader.Set("uAlpha", opacity);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.Disable(EnableCap.DepthTest);
        _gl.Disable(EnableCap.CullFace);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2D, _texture);
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 6);
        _gl.Disable(EnableCap.Blend);
        _gl.Enable(EnableCap.CullFace);
        _gl.Enable(EnableCap.DepthTest);
    }

    // A small triangle: its tip 3.2 texels ahead, its back 2.4 behind and as wide each side; grown by `grow` for its outline.
    private static bool InTriangle(float along, float across, float grow)
    {
        const float tip = 3.2f, back = -2.4f, half = 2.6f;
        if (along > tip * grow || along < back * grow) return false;
        float t = (tip * grow - along) / ((tip - back) * grow); // 0 at the tip, 1 at the back
        return MathF.Abs(across) <= half * grow * t;
    }

    private static uint Look(WorldMap map, Vector2 at, bool fog, IReadOnlyList<Mark> marks, uint unexplored)
    {
        if (fog && !map.Explored(at.X, at.Y)) return unexplored;
        foreach (var m in marks)
            if (at.X >= m.Min.X && at.X <= m.Max.X && at.Y >= m.Min.Y && at.Y <= m.Max.Y)
                return at.X - m.Min.X < WorldMap.CellSize || m.Max.X - at.X < WorldMap.CellSize || at.Y - m.Min.Y < WorldMap.CellSize || m.Max.Y - at.Y < WorldMap.CellSize
                    ? BuildingEdge : Building;
        byte cell = map.At(at.X, at.Y);
        int kind = cell & 63, shade = cell >> 6;
        var c = Palette[Math.Min(kind, Palette.Length - 1)] * Shades[Math.Min(shade, 2)];
        return Rgba((int)c.X, (int)c.Y, (int)c.Z);
    }

    // A smooth wandering 0..1 along an edge (value noise from the project's kind of hash), and a hash 0..1.
    private static float Wander(float t, int side)
    {
        int i = (int)MathF.Floor(t);
        float f = t - i, a = Hash(i, side), b = Hash(i + 1, side);
        return float.Lerp(a, b, f * f * (3f - 2f * f));
    }
    private static float Hash(int i, int side)
    {
        uint h = (uint)i * 374761393u + (uint)side * 668265263u;
        h = (h ^ (h >> 13)) * 1274126177u;
        return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
    }

    private static float Mod(float a, float m) => a - m * MathF.Floor(a / m);
    private static uint Blend(uint c, Vector3 to, float t) =>
        Rgba((int)float.Lerp(c & 255, to.X, t), (int)float.Lerp(c >> 8 & 255, to.Y, t), (int)float.Lerp(c >> 16 & 255, to.Z, t));

    private static uint Rgba(int r, int g, int b) => (uint)Math.Clamp(r, 0, 255) | (uint)Math.Clamp(g, 0, 255) << 8 | (uint)Math.Clamp(b, 0, 255) << 16 | 0xFF000000u;

    private void Upload(int width, int height)
    {
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2D, _texture);
        _gl.PixelStore(PixelStoreParameter.UnpackAlignment, 4);
        fixed (uint* p = _pixels)
        {
            if (width != _texWidth || height != _texHeight)
            {
                _gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba8, (uint)width, (uint)height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, p);
                (_texWidth, _texHeight) = (width, height);
            }
            else _gl.TexSubImage2D(TextureTarget.Texture2D, 0, 0, 0, (uint)width, (uint)height, PixelFormat.Rgba, PixelType.UnsignedByte, p);
        }
    }

    public void Dispose()
    {
        _gl.DeleteTexture(_texture);
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
        _shader.Dispose();
    }
}
