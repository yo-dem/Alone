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
        uniform float uSpread;   // outlines only (see Outline): how far each copy is moved along its normal
        out vec3 vNormal;
        out vec3 vColor;
        out float vEmissive;
        out float vAcross;
        void main()
        {
            vAcross = aPos.x;
            vNormal = mat3(uTurn) * aNormal;
            vColor = aColor;
            vEmissive = aEmissive;
            gl_Position = uTransform * vec4(aPos + aNormal * uSpread, 1.0);
        }
        """;

    private const string FragmentSource = """
        #version 330 core
        in vec3 vNormal;
        in vec3 vColor;
        in float vEmissive;
        in float vAcross;
        uniform float uGlass; // 1 for glass: see-through, brighter at its edges (premultiplied alpha)
        uniform float uFill;  // the model is itself left of this x (its own space), a dark grey shape of itself right of it
        uniform float uBlack; // 1: plain black (the outline drawn round a heart or an apple)
        out vec4 FragColor;
        void main()
        {
            if (uBlack > 0.5) { FragColor = vec4(0.0, 0.0, 0.0, 1.0); return; }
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
            if (vAcross > uFill) color = vec3(0.25, 0.24, 0.27) * (0.55 + 0.6 * light);
            FragColor = vec4(min(color, vec3(1.0)), 1.0);
        }
        """;

    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly (uint Vao, uint Vbo, int Count)[] _models;
    private readonly (uint Vao, uint Vbo, int Count)?[] _glass; // see-through parts (ItemMeshes.GlassOf)
    private readonly (uint Vao, uint Vbo, int Count)[] _needs;  // the heart and the apple
    private readonly (uint Vao, uint Vbo, int Count)[] _needOutlines; // and their outlines (Outline)

    /// <summary>The icons of the player's needs (<see cref="DrawNeed"/>).</summary>
    public enum Need { Heart, Apple }

    public IconRenderer(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl, VertexSource, FragmentSource);
        // Per material and jar level (only the seeds' jars change with it).
        _models = Enum.GetValues<Resource>().SelectMany(r => Enumerable.Range(0, ItemMeshes.JarLevels).Select(level => Upload(ItemMeshes.Carried(r, level)))).ToArray();
        _glass = Enum.GetValues<Resource>().Select(r => ItemMeshes.GlassOf(r, carried: true) is { } glass ? Upload(glass) : ((uint, uint, int)?)null).ToArray();
        _needs = [Upload(ItemMeshes.Heart()), Upload(ItemMeshes.Apple())];
        _needOutlines = [Upload(Outline(ItemMeshes.HeartShape())), Upload(Outline(ItemMeshes.AppleShape()))];
    }

    /// <summary>
    /// A heart or an apple centred on (x, y), <paramref name="size"/> pixels across, seen from the
    /// front (turned by <paramref name="tilt"/>, in radians, while it hops): itself
    /// in the left <paramref name="fill"/> (0..1) of its width, a dark shape of itself in the rest.
    /// </summary>
    /// <summary>
    /// The black outline of a heart or an apple, <paramref name="width"/> pixels wide: its shape
    /// in black moved that far eight ways (one mesh holding the eight copies, <see cref="Outline"/>:
    /// one draw), without writing depth, so the icon drawn afterwards with <see cref="DrawNeed"/>
    /// covers all but the rim. Draw every outline of a row before its icons.
    /// </summary>
    public void DrawNeedOutline(Need need, float x, float y, float size, float tilt, float width)
    {
        var turn = Matrix4x4.CreateRotationY(NeedTurnY + tilt) * Matrix4x4.CreateRotationX(NeedTurnX);
        // (The copies are OutlineReach apart in the model's space: scaled here to the width asked for.)
        float reach = width / (size * OutlineReach);
        var (vao, _, vertices) = _needOutlines[(int)need];
        _shader.Set("uBlack", 1f);
        _shader.Set("uTransform", turn * Matrix4x4.CreateScale(size, -size, size) * Matrix4x4.CreateTranslation(x, y, 0) * _screen);
        _shader.Set("uSpread", reach);
        _gl.DepthMask(false);
        _gl.BindVertexArray(vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)vertices);
        _gl.DepthMask(true);
        _shader.Set("uBlack", 0f);
        _shader.Set("uSpread", 0f);
    }

    private const float NeedTurnY = 0f, NeedTurnX = 0f, OutlineReach = 1f; // seen from the front (a little in profile was tried)

    // Eight copies of a model in one mesh, each carrying in its normal which way it is moved (a
    // unit step on the screen, turned back into the model's space for the icons' usual tilt): the
    // vertex shader adds uSpread times it to the position.
    private static List<float> Outline(List<float> model)
    {
        Matrix4x4.Invert(Matrix4x4.CreateRotationY(NeedTurnY) * Matrix4x4.CreateRotationX(NeedTurnX), out var back);
        var mesh = new List<float>(model.Count * 8);
        for (int i = 0; i < 8; i++)
        {
            float a = i * MathF.Tau / 8;
            var step = Vector3.TransformNormal(new Vector3(MathF.Cos(a), MathF.Sin(a), 0f), back) * OutlineReach;
            for (int v = 0; v < model.Count; v += FloatsPerVertex)
            {
                mesh.Add(model[v]); mesh.Add(model[v + 1]); mesh.Add(model[v + 2]);
                mesh.Add(step.X); mesh.Add(step.Y); mesh.Add(step.Z);
                for (int k = 6; k < FloatsPerVertex; k++) mesh.Add(model[v + k]);
            }
        }
        return mesh;
    }

    public void DrawNeed(Need need, float x, float y, float size, float fill, float tilt)
    {
        _shader.Set("uBlack", 0f);
        var turn = Matrix4x4.CreateRotationY(NeedTurnY + tilt) * Matrix4x4.CreateRotationX(NeedTurnX);
        _shader.Set("uTransform", turn * Matrix4x4.CreateScale(size, -size, size) * Matrix4x4.CreateTranslation(x, y, 0) * _screen);
        _shader.Set("uTurn", turn);
        _shader.Set("uFill", fill >= 1f ? 10f : fill - 0.5f);
        var (vao, _, vertices) = _needs[(int)need];
        _gl.BindVertexArray(vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)vertices);
        _shader.Set("uFill", 10f);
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
        _shader.Set("uFill", 10f);
        _shader.Set("uBlack", 0f);
        _shader.Set("uSpread", 0f);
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
        foreach (var (vao, vbo, _) in _models.Concat(_glass.OfType<(uint, uint, int)>()).Concat(_needs).Concat(_needOutlines))
        {
            _gl.DeleteBuffer(vbo);
            _gl.DeleteVertexArray(vao);
        }
        _shader.Dispose();
    }
}
