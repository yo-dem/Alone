using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The light of the sword's strokes (20 October 2026): the trail the blade leaves through the air
/// (a ribbon through the last places of its edge, bright at the tip and fading with age, given by
/// the host as <see cref="TrailPoint"/>s) and the sparks of its hits (<see cref="Spark"/>s, streaks
/// along their flight). Both are added into the HDR scene after everything else, so the bloom makes
/// them glow; they write no depth and hide behind what is in front. And the flames of skeletons
/// burning in the sun (<see cref="Flame"/>s). Built on the CPU each frame: a few thousand vertices at most.
/// </summary>
public sealed unsafe class SlashRenderer : IDisposable
{
    /// <summary>One place of the blade: its root and its tip, and how bright the trail is there (0 to 1).</summary>
    public readonly record struct TrailPoint(Vector3 Root, Vector3 Tip, float Glow);

    /// <summary>One place of a streak of light (an arrow's way): where, and how bright (0 to 1, the newest 1).</summary>
    public readonly record struct GlowPoint(Vector3 At, float Glow);

    private const string VertexSource = """
        #version 330 core
        layout(location = 0) in vec3 aPosition;
        layout(location = 1) in vec3 aColor;
        uniform mat4 uViewProj;
        out vec3 vColor;
        void main()
        {
            vColor = aColor;
            gl_Position = uViewProj * vec4(aPosition, 1.0);
        }
        """;

    private const string FragmentSource = """
        #version 330 core
        in vec3 vColor;
        out vec4 FragColor;
        void main() { FragColor = vec4(vColor, 1.0); }
        """;

    // (Linear HDR colours: a pale moonlit blue-white for the blade's trail, white-hot to orange for the sparks.)
    private static readonly Vector3 TrailTip = new(1.0f, 1.35f, 1.9f), TrailRoot = new(0.15f, 0.2f, 0.35f);
    private static readonly Vector3 SparkHot = new(7f, 4.6f, 2.2f), SparkCool = new(2.2f, 0.7f, 0.15f);
    private const float SparkWidth = 0.022f, SparkStreak = 0.035f, SparkLongest = 0.22f;
    // (The arrows' streaks: a pale cyan, bright at the arrow and fading
    // behind it. White-gold burning to orange, 0.06 m wide, looked like fire: "visibili ma non con fuoco".)
    private static readonly Vector3 StreakHead = new(1.4f, 2.4f, 2.6f), StreakTail = new(0.08f, 0.25f, 0.35f);
    private const float StreakWidth = 0.035f;
    // (The flames of a skeleton burning: yellow at birth, orange, then a dim red as they die out.)
    // (Saturated, so they read as fire in full sun too: softer, they looked like puffs of light.)
    private static readonly Vector3 FlameYoung = new(3.4f, 2f, 0.45f), FlameMiddle = new(3f, 0.9f, 0.08f), FlameOld = new(0.9f, 0.14f, 0.01f);
    // The outline of a tongue (across, up: its height is 1), round at the foot and drawn out to a
    // point at the top; its heart, the bright middle, a quarter of the way up.
    private static readonly Vector2[] FlameRim =
    [
        new(0f, 1.25f), new(0.09f, 0.85f), new(0.18f, 0.5f), new(0.23f, 0.24f), new(0.19f, 0.06f), new(0.1f, -0.02f),
        new(0f, -0.04f), new(-0.1f, -0.02f), new(-0.19f, 0.06f), new(-0.23f, 0.24f), new(-0.18f, 0.5f), new(-0.09f, 0.85f),
    ];
    private static readonly Vector2 FlameHeart = new(0f, 0.24f);

    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly uint _vao, _vbo;
    private readonly List<float> _vertices = new();

    public SlashRenderer(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl, VertexSource, FragmentSource);
        _vao = gl.GenVertexArray();
        _vbo = gl.GenBuffer();
        gl.BindVertexArray(_vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 6 * sizeof(float), (void*)0);
        gl.EnableVertexAttribArray(0);
        gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, 6 * sizeof(float), (void*)(3 * sizeof(float)));
        gl.EnableVertexAttribArray(1);
        gl.BindVertexArray(0);
    }

    /// <summary>The trail (oldest first) and the sparks, into the HDR scene being drawn.</summary>
    public void Draw(Matrix4x4 viewProjection, Vector3 eye, IReadOnlyList<TrailPoint> trail, IReadOnlyList<Spark> sparks,
        IReadOnlyList<IReadOnlyList<GlowPoint>>? streaks = null, IReadOnlyList<Flame>? flames = null)
    {
        _vertices.Clear();
        // Flames: upright tongues turned to the eye, a fan from the bright heart to a dark rim (added
        // into the scene, so they fade softly at their edges and glow through the bloom).
        if (flames is not null)
            foreach (var f in flames)
            {
                var side = Vector3.Cross(Vector3.UnitY, eye - f.Position);
                if (side.LengthSquared() < 1e-8f) continue;
                side = Vector3.Normalize(side) * f.Size;
                var up = Vector3.UnitY * f.Size;
                var heart = f.Life > 0.6f ? Vector3.Lerp(FlameMiddle, FlameYoung, (f.Life - 0.6f) / 0.4f) : Vector3.Lerp(FlameOld, FlameMiddle, f.Life / 0.6f);
                heart *= MathF.Min(1f, f.Life * 3f);
                var centre = f.Position + side * FlameHeart.X + up * FlameHeart.Y;
                for (int i = 0; i < FlameRim.Length; i++)
                {
                    Vector2 a = FlameRim[i], b = FlameRim[(i + 1) % FlameRim.Length];
                    Vertex(centre, heart); Vertex(f.Position + side * a.X + up * a.Y, Vector3.Zero); Vertex(f.Position + side * b.X + up * b.Y, Vector3.Zero);
                }
            }
        // Streaks: camera-facing ribbons along each way, narrowing and dimming toward the tail.
        if (streaks is not null)
            foreach (var streak in streaks)
                for (int i = 1; i < streak.Count; i++)
                {
                    var (a, b) = (streak[i - 1], streak[i]);
                    var side = Vector3.Cross(b.At - a.At, eye - b.At);
                    if (side.LengthSquared() < 1e-10f) continue;
                    side = Vector3.Normalize(side) * StreakWidth;
                    Vector3 ca = Vector3.Lerp(StreakTail, StreakHead, a.Glow * a.Glow) * a.Glow, cb = Vector3.Lerp(StreakTail, StreakHead, b.Glow * b.Glow) * b.Glow;
                    Quad(a.At - side * a.Glow, ca, b.At - side * b.Glow, cb, b.At + side * b.Glow, cb, a.At + side * a.Glow, ca);
                }
        for (int i = 1; i < trail.Count; i++)
        {
            var (a, b) = (trail[i - 1], trail[i]);
            if (a.Glow <= 0.001f && b.Glow <= 0.001f) continue;
            Vector3 aTip = TrailTip * a.Glow, bTip = TrailTip * b.Glow, aRoot = TrailRoot * a.Glow, bRoot = TrailRoot * b.Glow;
            Quad(a.Root, aRoot, a.Tip, aTip, b.Tip, bTip, b.Root, bRoot);
        }
        foreach (var s in sparks)
        {
            float speed = s.Velocity.Length();
            if (speed < 1e-3f) continue;
            var along = s.Velocity / speed;
            var tail = s.Position - along * MathF.Min(SparkLongest, speed * SparkStreak);
            var side = Vector3.Cross(along, eye - s.Position);
            if (side.LengthSquared() < 1e-8f) continue;
            side = Vector3.Normalize(side) * SparkWidth;
            float life = s.Life * s.Life;
            var head = Vector3.Lerp(SparkCool, SparkHot, s.Life) * life;
            var end = SparkCool * (0.3f * life);
            Quad(tail - side, end, s.Position - side, head, s.Position + side, head, tail + side, end);
        }
        if (_vertices.Count == 0) return;

        _shader.Use();
        _shader.Set("uViewProj", viewProjection);
        bool cull = _gl.IsEnabled(EnableCap.CullFace);
        _gl.Disable(EnableCap.CullFace);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.One, BlendingFactor.One);
        _gl.DepthMask(false);
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        var data = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_vertices);
        fixed (float* p = data)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(data.Length * sizeof(float)), p, BufferUsageARB.StreamDraw);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)(data.Length / 6));
        _gl.BindVertexArray(0);
        _gl.DepthMask(true);
        _gl.Disable(EnableCap.Blend);
        if (cull) _gl.Enable(EnableCap.CullFace);
    }

    private void Quad(Vector3 p0, Vector3 c0, Vector3 p1, Vector3 c1, Vector3 p2, Vector3 c2, Vector3 p3, Vector3 c3)
    {
        Vertex(p0, c0); Vertex(p1, c1); Vertex(p2, c2);
        Vertex(p0, c0); Vertex(p2, c2); Vertex(p3, c3);
    }

    private void Vertex(Vector3 p, Vector3 c)
    {
        _vertices.Add(p.X); _vertices.Add(p.Y); _vertices.Add(p.Z);
        _vertices.Add(c.X); _vertices.Add(c.Y); _vertices.Add(c.Z);
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
        _shader.Dispose();
    }
}
