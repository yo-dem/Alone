using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// Draws the chickens, instanced: one faceted low-poly mesh (a dark violet body with glowing comb,
/// wattle, eyes, wing spots and tail tips), its parts animated in
/// <see cref="TerrainShaders.ChickenVertex"/> (legs stepping, head bobbing and pecking, tail
/// wagging) and lit by the object fragment shader. The chicken stands on its feet at the origin,
/// facing +X, about half a metre tall.
/// Vertex layout: position (3), normal (3), colour (3), emissive (1), part (1). Glowing vertices
/// carry in their colour how much of each of the chicken's two glow colours they take (r: comb
/// and wattle, g: wing spots and tail tips, b: the eyes' pale light); the shader picks the colours.
/// </summary>
public sealed unsafe class ChickenRenderer : IDisposable
{
    private const int FloatsPerVertex = 11;
    private const int FloatsPerInstance = 10;

    // Parts (the shader animates each about its pivot: see ChickenVertex).
    private const float Body = 0, Head = 1, LegLeft = 2, LegRight = 3, Tail = 4;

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

        // Colours: a deep violet-indigo body, darker on the back, a touch lighter underneath; the
        // glow groups (see the summary).
        var dark = new Vector3(0.09f, 0.06f, 0.16f);
        var breast = new Vector3(0.16f, 0.1f, 0.24f);
        var wing = new Vector3(0.07f, 0.05f, 0.14f);
        var beak = new Vector3(0.55f, 0.42f, 0.25f);
        var leg = new Vector3(0.3f, 0.2f, 0.18f);
        var combGlow = (new Vector3(1, 0, 0), 1f);
        var spotGlow = (new Vector3(0, 1, 0), 1f);
        var eyeGlow = (new Vector3(0, 0, 1), 1f);
        (Vector3, float) BodyShade(Vector3 d) => (Vector3.Lerp(dark, breast, Math.Clamp(0.5f - 0.6f * d.Y + 0.4f * d.X, 0f, 1f)), 0f);

        // Body: a round body, rear raised, with a fuller breast in front.
        Ellipsoid(new(-0.02f, 0.27f, 0), new(0.17f, 0.12f, 0.12f), 0.2f, 10, 6, BodyShade, Body);
        Ellipsoid(new(0.08f, 0.25f, 0), new(0.1f, 0.11f, 0.095f), -0.3f, 8, 5, BodyShade, Body);
        // Wings folded on the flanks, a row of glowing spots along their lower edge.
        foreach (float side in new[] { 1f, -1f })
        {
            var wc = new Vector3(-0.03f, 0.285f, 0.105f * side);
            Ellipsoid(wc, new(0.13f, 0.065f, 0.03f), 0.22f, 8, 4, _ => (wing, 0f), Body);
            for (int k = 0; k < 5; k++)
            {
                float x = 0.07f - k * 0.045f;
                var p = new Vector3(x, 0.252f + 0.012f * k, 0.134f * side);
                Spindle(p + new Vector3(0.02f, 0, 0), p - new Vector3(0.02f, 0, 0), 0.5f, Vector3.UnitY, 0.022f, 0.012f, spotGlow, spotGlow, spotGlow, Body);
            }
        }

        // Neck and head (they peck together), beak, comb, wattle, eyes.
        Ellipsoid(new(0.12f, 0.35f, 0), new(0.05f, 0.09f, 0.05f), -0.35f, 8, 4, BodyShade, Head);
        var headCenter = new Vector3(0.155f, 0.445f, 0);
        Ellipsoid(headCenter, new(0.06f, 0.052f, 0.048f), 0f, 8, 5, BodyShade, Head);
        Spindle(new(0.2f, 0.448f, 0), new(0.255f, 0.438f, 0), 0.15f, Vector3.UnitZ, 0.03f, 0.022f, (beak, 0.1f), (beak, 0.1f), (beak, 0.2f), Head);
        for (int k = 0; k < 3; k++)
        {
            // The comb: three glowing points standing on the crown, the middle one tallest.
            float x = 0.12f + 0.035f * k, h = k == 1 ? 0.06f : 0.045f;
            var foot = new Vector3(x, 0.488f, 0);
            Spindle(foot - new Vector3(0, 0.01f, 0), foot + new Vector3(0.008f, h, 0), 0.35f, Vector3.UnitX, 0.032f, 0.014f, combGlow, combGlow, combGlow, Head);
        }
        Ellipsoid(new(0.195f, 0.4f, 0), new(0.016f, 0.03f, 0.011f), 0.2f, 6, 3, _ => combGlow, Head);
        foreach (float side in new[] { 1f, -1f })
            Ellipsoid(new(0.185f, 0.46f, 0.043f * side), new(0.009f, 0.009f, 0.006f), 0f, 6, 3, _ => eyeGlow, Head);

        // Tail: a fan of feathers rising up and back, dark at the root, glowing at the tips.
        for (int k = 0; k < 5; k++)
        {
            float f = (k - 2) / 2f; // -1 .. 1 across the fan
            var root = new Vector3(-0.15f, 0.31f, f * 0.025f);
            var tip = new Vector3(-0.29f + 0.03f * MathF.Abs(f), 0.5f - 0.06f * f * f, f * 0.075f);
            Spindle(root, tip, 0.55f, Vector3.UnitZ, 0.045f, 0.012f, (dark, 0f), (Vector3.Lerp(wing, new Vector3(0, 1, 0), 0.5f), 0.5f), spotGlow, Tail);
        }

        // Legs: a thigh in the body, a thin shank, three toes forward and one back.
        foreach (float side in new[] { 1f, -1f })
        {
            float part = side > 0 ? LegLeft : LegRight, z = 0.05f * side;
            Spindle(new(0, 0.19f, z), new(-0.005f, 0.012f, z), 0.5f, Vector3.UnitZ, 0.022f, 0.022f, (leg, 0f), (leg, 0f), (leg, 0f), part);
            var heel = new Vector3(-0.005f, 0.01f, z);
            foreach (float toe in new[] { -0.45f, 0f, 0.45f })
                Spindle(heel, heel + new Vector3(MathF.Cos(toe) * 0.06f, -0.008f, MathF.Sin(toe) * 0.06f), 0.3f, Vector3.UnitY, 0.012f, 0.008f, (leg, 0f), (leg, 0f), (leg, 0f), part);
            Spindle(heel, heel + new Vector3(-0.035f, -0.006f, 0), 0.3f, Vector3.UnitY, 0.01f, 0.008f, (leg, 0f), (leg, 0f), (leg, 0f), part);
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
