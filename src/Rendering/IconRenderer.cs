using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The inventory's icons: each material's model (<see cref="ItemMeshes"/>) turning slowly in its
/// slot, drawn over the finished image in pixels (origin top left) with a simple fixed light. The
/// materials show as they are held (<see cref="ItemMeshes.Carried"/>: the seeds in their glass jar),
/// their glass parts see-through.
/// </summary>
public sealed unsafe class IconRenderer : IDisposable
{
    private const int FloatsPerVertex = 10;

    private const string VertexSource = """
        #version 330 core
        layout(location = 0) in vec3 aPos;
        layout(location = 1) in vec3 aNormal;
        layout(location = 2) in vec3 aColor;
        layout(location = 3) in float aEmissive;
        uniform mat4 uTransform; // model to screen
        uniform mat4 uTurn;      // the model's rotation, for the normals (in screen space, y down)
        out vec3 vNormal;
        out vec3 vColor;
        out float vEmissive;
        void main()
        {
            vNormal = mat3(uTurn) * aNormal;
            vColor = aColor;
            vEmissive = aEmissive;
            gl_Position = uTransform * vec4(aPos, 1.0);
        }
        """;

    private const string FragmentSource = """
        #version 330 core
        in vec3 vNormal;
        in vec3 vColor;
        in float vEmissive;
        uniform float uGlass; // 1 for glass: see-through, brighter at its edges (premultiplied alpha)
        out vec4 FragColor;
        void main()
        {
            vec3 n = normalize(vNormal);
            if (uGlass > 0.5)
            {
                float edge = pow(1.0 - abs(n.z), 2.0);
                float alpha = mix(0.12, 0.65, edge) + 0.5 * vEmissive;
                FragColor = vec4(vColor * alpha, min(alpha, 1.0));
                return;
            }
            float light = 0.45 + 0.75 * max(dot(n, normalize(vec3(-0.4, 0.8, 0.5))), 0.0);
            vec3 color = mix(vColor * light * 1.2, vColor * 1.7, vEmissive * 0.6);
            FragColor = vec4(min(color, vec3(1.0)), 1.0);
        }
        """;

    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly (uint Vao, uint Vbo, int Count)[] _models;
    private readonly (uint Vao, uint Vbo, int Count)?[] _glass; // see-through parts (ItemMeshes.GlassOf)
    private readonly (uint Vao, uint Vbo, int Count) _thermometer; // beside the temperature's bar (Game.DrawHud)

    public IconRenderer(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl, VertexSource, FragmentSource);
        // Per material and jar level (only the seeds' jars change with it).
        _models = Enum.GetValues<Resource>().SelectMany(r => Enumerable.Range(0, ItemMeshes.JarLevels).Select(level => Upload(ItemMeshes.Carried(r, level)))).ToArray();
        _glass = Enum.GetValues<Resource>().Select(r => ItemMeshes.GlassOf(r, carried: true) is { } glass ? Upload(glass) : ((uint, uint, int)?)null).ToArray();
        _thermometer = Upload(ItemMeshes.Thermometer());
    }

    /// <summary>Starts drawing icons over a screen of this size (depth cleared, so each model sorts its own faces).</summary>
    public void Begin(int width, int height)
    {
        _gl.Viewport(0, 0, (uint)width, (uint)height);
        _gl.DepthMask(true);
        _gl.Clear(ClearBufferMask.DepthBufferBit);
        _gl.Enable(EnableCap.DepthTest);
        _gl.Disable(EnableCap.CullFace); // the screen's y points down: faces come out mirrored
        _shader.Use();
        _screen = Matrix4x4.CreateOrthographicOffCenter(0, width, height, 0, -1000, 1000);
    }

    private Matrix4x4 _screen;

    /// <summary>
    /// A material's model centred on (x, y), <paramref name="size"/> pixels across, turned by
    /// <paramref name="angle"/>; a jar of seeds as full as <paramref name="count"/> makes it.
    /// </summary>
    public void Draw(Resource resource, int count, float x, float y, float size, float angle)
    {
        var turn = Matrix4x4.CreateRotationY(angle) * Matrix4x4.CreateRotationX(0.45f);
        var transform = turn * Matrix4x4.CreateScale(size, -size, size) * Matrix4x4.CreateTranslation(x, y, 0) * _screen;
        _shader.Set("uTransform", transform);
        _shader.Set("uTurn", turn);
        var (vao, _, vertices) = _models[(int)resource * ItemMeshes.JarLevels + ItemMeshes.JarLevel(count)];
        _gl.BindVertexArray(vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)vertices);
        if (_glass[(int)resource] is not var (glassVao, _, glassCount)) return;

        // The glass over the rest (the jar's over its grains), blended without writing depth.
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(false);
        _shader.Set("uGlass", 1f);
        _gl.BindVertexArray(glassVao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)glassCount);
        _shader.Set("uGlass", 0f);
        _gl.DepthMask(true);
        _gl.Disable(EnableCap.Blend);
    }

    private const float ThermometerLean = 0.6f; // (radians, about 35 degrees)
    /// <summary>The thermometer (ItemMeshes.Thermometer) centred on (x, y), <paramref name="size"/> pixels tall, turned about its length by <paramref name="angle"/>, leaning across the screen.</summary>
    public void DrawThermometer(float x, float y, float size, float angle)
    {
        // (Turning about its own length, leaning ThermometerLean across the screen: 7 November 2026, "prova a farlo più inclinato, forse è troppo dritto"; upright until then.)
        var turn = Matrix4x4.CreateRotationY(angle) * Matrix4x4.CreateRotationZ(ThermometerLean) * Matrix4x4.CreateRotationX(0.3f);
        _shader.Set("uTransform", turn * Matrix4x4.CreateScale(size, -size, size) * Matrix4x4.CreateTranslation(x, y, 0) * _screen);
        _shader.Set("uTurn", turn);
        _shader.Set("uGlass", 0f);
        _gl.BindVertexArray(_thermometer.Vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)_thermometer.Count);
    }

    /// <summary>A model (a tool's) centred on (x, y), its longest side <paramref name="size"/> pixels, turned by <paramref name="angle"/> and leaning.</summary>
    /// <param name="spin">A turn round the screen's upright, after the tilt (a model turning slowly on a turntable).</param>
    /// <param name="lay">A turn of the model before the rest (one lying flat, as the bow, stood up to face the screen).</param>
    public void Draw(StaticModel model, float x, float y, float size, float angle, float spin = 0f, Matrix4x4? lay = null)
    {
        var (low, high) = model.Bounds;
        Vector3 middle = (low + high) / 2, extent = high - low;
        float fit = 1f / MathF.Max(extent.X, MathF.Max(extent.Y, extent.Z));
        var turn = (lay ?? Matrix4x4.Identity) * Matrix4x4.CreateRotationY(angle) * Matrix4x4.CreateRotationZ(0.6f) * Matrix4x4.CreateRotationX(0.3f) * Matrix4x4.CreateRotationY(spin);
        var transform = Matrix4x4.CreateTranslation(-middle) * Matrix4x4.CreateScale(fit) * turn * Matrix4x4.CreateScale(size, -size, size) * Matrix4x4.CreateTranslation(x, y, 0) * _screen;
        _shader.Set("uTransform", transform);
        _shader.Set("uTurn", turn);
        _shader.Set("uGlass", 0f);
        model.DrawVertices();
    }

    /// <summary>
    /// A model (a tool's) still and in full profile, its flat side to the screen and turned by
    /// <paramref name="roll"/> in it (a long tool across the box), its longest side <paramref name="size"/> pixels:
    /// as things lie in the bag, to be known at a glance (25 October 2026).
    /// </summary>
    public void DrawProfile(StaticModel model, float x, float y, float size, float roll, Matrix4x4? lay = null)
    {
        var (low, high) = model.Bounds;
        Vector3 middle = (low + high) / 2, extent = high - low;
        float fit = 1f / MathF.Max(extent.X, MathF.Max(extent.Y, extent.Z));
        var turn = (lay ?? Matrix4x4.Identity) * Matrix4x4.CreateRotationZ(roll);
        var transform = Matrix4x4.CreateTranslation(-middle) * Matrix4x4.CreateScale(fit) * turn * Matrix4x4.CreateScale(size, -size, size) * Matrix4x4.CreateTranslation(x, y, 0) * _screen;
        _shader.Set("uTransform", transform);
        _shader.Set("uTurn", turn);
        _shader.Set("uGlass", 0f);
        model.DrawVertices();
    }

    public void End() => _gl.Enable(EnableCap.CullFace);

    private (uint, uint, int) Upload(List<float> vertices)
    {
        uint vao = _gl.GenVertexArray(), vbo = _gl.GenBuffer();
        _gl.BindVertexArray(vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);
        var data = vertices.ToArray();
        fixed (float* p = data)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(data.Length * sizeof(float)), p, BufferUsageARB.StaticDraw);
        uint stride = FloatsPerVertex * sizeof(float);
        for (uint i = 0; i < 4; i++)
        {
            int size = i == 3 ? 1 : 3;
            _gl.VertexAttribPointer(i, size, VertexAttribPointerType.Float, false, stride, (void*)(new[] { 0, 3, 6, 9 }[i] * sizeof(float)));
            _gl.EnableVertexAttribArray(i);
        }
        _gl.BindVertexArray(0);
        return (vao, vbo, data.Length / FloatsPerVertex);
    }

    public void Dispose()
    {
        foreach (var (vao, vbo, _) in _models.Concat(_glass.OfType<(uint, uint, int)>()).Append(_thermometer))
        {
            _gl.DeleteBuffer(vbo);
            _gl.DeleteVertexArray(vao);
        }
        _shader.Dispose();
    }
}
