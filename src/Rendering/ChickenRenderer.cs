using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// Draws the "chickens", instanced: alien fowl made in the manner of the deep-sea fish, one
/// low-poly mesh (a smooth near-black body on long thin legs, a row of glowing photophores along
/// each flank, pectoral fins, a tall dorsal sail and a forked tail glowing at their edges, big
/// glowing eyes, and an anglerfish's lure: a stalk bending forward from the crown to a glowing
/// bulb), its parts animated in <see cref="TerrainShaders.ChickenVertex"/> (legs stepping, head
/// bobbing and pecking, tail wagging, the lure swaying) and lit by the object fragment shader. It
/// stands on its feet at the origin, facing +X, about 0.65 m tall at scale 1.
/// Vertex layout: position (3), normal (3), colour (3), emissive (1), part (1). Glowing vertices
/// carry in their colour how much of each of the creature's two glow colours they take (r: the
/// lure, g: photophores and fin edges, b: the eyes' pale light); the shader picks the colours.
/// </summary>
public sealed unsafe class ChickenRenderer : IDisposable
{
    private const int FloatsPerVertex = 11;
    private const int FloatsPerInstance = 10;

    // Parts (the shader animates each about its pivot: see ChickenVertex).
    private const float Body = 0, Head = 1, LegLeft = 2, LegRight = 3, Tail = 4, Lure = 5;

    private readonly GL _gl;
    private readonly uint _vao, _meshVbo, _instanceVbo;
    private readonly int _vertexCount;
    private int _instanceCount;
    private readonly List<float> _scratch = new();

    public ChickenRenderer(GL gl)
    {
        _gl = gl;
        var mesh = BuildMesh().ToArray();
        _vertexCount = mesh.Length / FloatsPerVertex;
        _vao = _gl.GenVertexArray();
        _meshVbo = _gl.GenBuffer();
        _instanceVbo = _gl.GenBuffer();
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _meshVbo);
        fixed (float* p = mesh)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(mesh.Length * sizeof(float)), p, BufferUsageARB.StaticDraw);
        uint stride = FloatsPerVertex * sizeof(float);
        Attribute(0, 3, stride, 0);
        Attribute(1, 3, stride, 3);
        Attribute(2, 3, stride, 6);
        Attribute(3, 1, stride, 9);
        Attribute(4, 1, stride, 10);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instanceVbo);
        uint instanceStride = FloatsPerInstance * sizeof(float);
        Attribute(5, 4, instanceStride, 0); // position, heading
        Attribute(6, 4, instanceStride, 4); // scale, phase, walk, peck
        Attribute(7, 2, instanceStride, 8); // stride, hop
        _gl.VertexAttribDivisor(5, 1);
        _gl.VertexAttribDivisor(6, 1);
        _gl.VertexAttribDivisor(7, 1);
        _gl.BindVertexArray(0);
    }

    public void Update(IReadOnlyList<Chicken> chickens)
    {
        _scratch.Clear();
        foreach (var c in chickens)
        {
            _scratch.Add(c.Position.X); _scratch.Add(c.Position.Y); _scratch.Add(c.Position.Z); _scratch.Add(c.Heading);
            _scratch.Add(c.Scale); _scratch.Add(c.Phase); _scratch.Add(c.Walk); _scratch.Add(c.Peck);
            _scratch.Add(c.Stride); _scratch.Add(c.Hop);
        }
        _instanceCount = chickens.Count;
        if (_instanceCount == 0) return;
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instanceVbo);
        var data = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_scratch);
        fixed (float* p = data)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(data.Length * sizeof(float)), p, BufferUsageARB.StreamDraw);
    }

    /// <summary>Draws them with the chicken shader, which must be bound.</summary>
    public void Draw()
    {
        if (_instanceCount == 0) return;
        _gl.BindVertexArray(_vao);
        _gl.DrawArraysInstanced(PrimitiveType.Triangles, 0, (uint)_vertexCount, (uint)_instanceCount);
    }

    private static List<float> BuildMesh()
    {
        var m = new List<float>();

        // A flat-shaded triangle, wound to face away from `inside`, with colour and glow per vertex.
        void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 inside, (Vector3 Color, float Glow) va, (Vector3 Color, float Glow) vb, (Vector3 Color, float Glow) vc, float part)
        {
            var n = Vector3.Cross(b - a, c - a);
            if (n.LengthSquared() < 1e-12f) return;
            n = Vector3.Normalize(n);
            if (Vector3.Dot(n, (a + b + c) / 3f - inside) < 0) { (b, c) = (c, b); (vb, vc) = (vc, vb); n = -n; }
            foreach (var (p, (color, glow)) in (ReadOnlySpan<(Vector3, (Vector3, float))>)[(a, va), (b, vb), (c, vc)])
            {
                m.Add(p.X); m.Add(p.Y); m.Add(p.Z);
                m.Add(n.X); m.Add(n.Y); m.Add(n.Z);
                m.Add(color.X); m.Add(color.Y); m.Add(color.Z);
                m.Add(glow); m.Add(part);
            }
        }

        // A faceted ellipsoid (segs around, rings from top to bottom), tilted by `pitch` about Z;
        // `shade` colours each point (by its unit-sphere direction).
        void Ellipsoid(Vector3 center, Vector3 radii, float pitch, int segs, int rings, Func<Vector3, (Vector3, float)> shade, float part)
        {
            var rot = Matrix4x4.CreateRotationZ(pitch);
            Vector3 Dir(int ring, int seg)
            {
                float th = MathF.PI * ring / rings, ph = MathF.Tau * seg / segs;
                return new Vector3(MathF.Sin(th) * MathF.Cos(ph), MathF.Cos(th), MathF.Sin(th) * MathF.Sin(ph));
            }
            Vector3 P(Vector3 d) => center + Vector3.Transform(d * radii, rot);
            for (int r = 0; r < rings; r++)
            for (int s = 0; s < segs; s++)
            {
                Vector3 d00 = Dir(r, s), d01 = Dir(r, s + 1), d10 = Dir(r + 1, s), d11 = Dir(r + 1, s + 1);
                if (r > 0) Tri(P(d00), P(d10), P(d01), center, shade(d00), shade(d10), shade(d01), part);
                if (r < rings - 1) Tri(P(d01), P(d10), P(d11), center, shade(d01), shade(d10), shade(d11), part);
            }
        }

        // A spindle from a to b (a feather, a toe, a leg): four points round its middle, `width`
        // across (along `side`) and `thick` deep; colours from a to b.
        void Spindle(Vector3 a, Vector3 b, float at, Vector3 side, float width, float thick, (Vector3, float) ca, (Vector3, float) cm, (Vector3, float) cb, float part)
        {
            var axis = Vector3.Normalize(b - a);
            var s = Vector3.Normalize(side - axis * Vector3.Dot(side, axis));
            var u = Vector3.Cross(axis, s);
            var mid = Vector3.Lerp(a, b, at);
            Vector3[] ring = [mid + s * width / 2, mid + u * thick / 2, mid - s * width / 2, mid - u * thick / 2];
            for (int i = 0; i < 4; i++)
            {
                Tri(a, ring[i], ring[(i + 1) % 4], mid, ca, cm, cm, part);
                Tri(b, ring[(i + 1) % 4], ring[i], mid, cb, cm, cm, part);
            }
        }

        // A flat fin, seen from both sides (two triangles back to back).
        void Fin(Vector3 a, Vector3 b, Vector3 c, (Vector3, float) ca, (Vector3, float) cb, (Vector3, float) cc, float part)
        {
            var n = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            var mid = (a + b + c) / 3f;
            Tri(a, b, c, mid - n, ca, cb, cc, part);
            Tri(a, c, b, mid + n, ca, cc, cb, part);
        }

        // Colours: a near-black indigo body, a touch lighter underneath (as deep-sea fish are); the
        // glow groups (see the summary).
        var dark = new Vector3(0.06f, 0.045f, 0.12f);
        var belly = new Vector3(0.13f, 0.09f, 0.21f);
        var fin = new Vector3(0.08f, 0.06f, 0.16f);
        var leg = new Vector3(0.1f, 0.07f, 0.16f);
        var lureGlow = (new Vector3(1, 0, 0), 1f);
        var spotGlow = (new Vector3(0, 1, 0), 1f);
        var eyeGlow = (new Vector3(0, 0, 1), 1f);
        var finRoot = (fin, 0f);
        var finEdge = (Vector3.Lerp(fin, new Vector3(0, 1, 0), 0.6f), 0.6f);
        (Vector3, float) BodyShade(Vector3 d) => (Vector3.Lerp(dark, belly, Math.Clamp(0.45f - 0.7f * d.Y, 0f, 1f)), 0f);

        // Body: one smooth, slightly tipped body on long legs.
        Ellipsoid(new(0, 0.33f, 0), new(0.19f, 0.12f, 0.11f), 0.12f, 7, 5, BodyShade, Body);
        // A row of glowing photophores along each flank.
        foreach (float side in new[] { 1f, -1f })
            for (int k = 0; k < 5; k++)
            {
                float x = 0.13f - k * 0.06f;
                float z = (0.11f * MathF.Sqrt(MathF.Max(0f, 1f - x * x / (0.19f * 0.19f))) * 0.9f + 0.006f) * side;
                var p = new Vector3(x, 0.28f + 0.012f * (x < 0 ? -x : 0) * 2f, z);
                Ellipsoid(p, new(0.014f, 0.014f, 0.008f), 0f, 5, 3, _ => spotGlow, Body);
            }
        // Pectoral fins on the flanks, glowing toward their edges.
        foreach (float side in new[] { 1f, -1f })
            Fin(new(0.07f, 0.3f, 0.095f * side), new(-0.08f, 0.23f, 0.19f * side), new(-0.04f, 0.32f, 0.18f * side), finRoot, finEdge, finEdge, Body);
        // A tall dorsal sail, glowing along its crest.
        Fin(new(0.08f, 0.43f, 0), new(-0.07f, 0.6f, 0), new(-0.15f, 0.41f, 0), finRoot, finEdge, finRoot, Body);

        // Neck and a blunt head with big glowing eyes, and the lure: a thin stalk bending forward
        // from the crown to a glowing bulb.
        Ellipsoid(new(0.13f, 0.4f, 0), new(0.05f, 0.075f, 0.05f), -0.5f, 6, 4, BodyShade, Head);
        Ellipsoid(new(0.19f, 0.47f, 0), new(0.075f, 0.06f, 0.06f), -0.1f, 6, 4, BodyShade, Head);
        foreach (float side in new[] { 1f, -1f })
            Ellipsoid(new(0.232f, 0.49f, 0.045f * side), new(0.017f, 0.017f, 0.01f), 0f, 6, 3, _ => eyeGlow, Head);
        var stalk = (Vector3.Lerp(fin, new Vector3(1, 0, 0), 0.3f), 0.3f);
        Spindle(new(0.19f, 0.51f, 0), new(0.22f, 0.635f, 0), 0.5f, Vector3.UnitZ, 0.012f, 0.012f, (fin, 0f), stalk, stalk, Lure);
        Spindle(new(0.22f, 0.63f, 0), new(0.31f, 0.645f, 0), 0.5f, Vector3.UnitZ, 0.01f, 0.01f, stalk, stalk, lureGlow, Lure);
        Ellipsoid(new(0.32f, 0.635f, 0), new(0.026f, 0.026f, 0.026f), 0f, 6, 4, _ => lureGlow, Lure);

        // Tail: a forked fin like the deep fish's, glowing at its tips.
        Fin(new(-0.17f, 0.36f, 0), new(-0.37f, 0.52f, 0), new(-0.3f, 0.37f, 0), finRoot, spotGlow, finEdge, Tail);
        Fin(new(-0.17f, 0.34f, 0), new(-0.3f, 0.35f, 0), new(-0.36f, 0.22f, 0), finRoot, finEdge, spotGlow, Tail);

        // Legs: long and thin, a small pointed foot.
        foreach (float side in new[] { 1f, -1f })
        {
            float part = side > 0 ? LegLeft : LegRight, z = 0.055f * side;
            Spindle(new(0, 0.29f, z), new(-0.01f, 0.012f, z), 0.4f, Vector3.UnitZ, 0.024f, 0.024f, (leg, 0f), (leg, 0f), (leg, 0f), part);
            Spindle(new(-0.03f, 0.012f, z), new(0.06f, 0.004f, z), 0.3f, Vector3.UnitY, 0.018f, 0.01f, (leg, 0f), (leg, 0f), (leg, 0f), part);
        }
        return m;
    }

    private void Attribute(uint index, int size, uint stride, int offsetFloats)
    {
        _gl.VertexAttribPointer(index, size, VertexAttribPointerType.Float, false, stride, (void*)(offsetFloats * sizeof(float)));
        _gl.EnableVertexAttribArray(index);
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_meshVbo);
        _gl.DeleteBuffer(_instanceVbo);
        _gl.DeleteVertexArray(_vao);
    }
}
