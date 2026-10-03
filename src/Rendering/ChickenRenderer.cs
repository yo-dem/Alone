using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// Draws the chickens, instanced: a Minecraft chicken made of boxes (body, head, beak, wattle,
/// wings, thin legs with flat feet), wholly bioluminescent like the deep fish: the body glows
/// softly in the chicken's own colour, the wings a little brighter, beak, wattle and legs in its
/// second colour, the eyes pale. Its parts are animated in
/// <see cref="TerrainShaders.ChickenVertex"/> (legs stepping, head bobbing and pecking, wings
/// flapping in a hop) and lit by the object fragment shader. It stands on its feet at the origin,
/// facing +X, about 0.56 m tall at scale 1 (they are drawn at 1.3–1.6).
/// Vertex layout: position (3), normal (3), colour (3), emissive (1), part (1). The colour holds
/// how much of each glow colour a vertex takes (r: the body's, g: the second, b: the eyes' pale
/// light); the shader picks the colours.
/// </summary>
public sealed unsafe class ChickenRenderer : IDisposable
{
    private const int FloatsPerVertex = 11;
    private const int FloatsPerInstance = 10;

    // Parts (the shader animates each about its pivot: see ChickenVertex).
    private const float Body = 0, Head = 1, LegLeft = 2, LegRight = 3, Wing = 4;
    // The comb, on the head: every chicken has one of the two (the shader drops the other).
    private const float CombSmooth = 5, CombSpiky = 6;

    private readonly GL _gl;
    private readonly Shader _shadowShader; // the chicken vertex shader, writing depth only: shadows move with them
    private readonly uint _vao, _meshVbo, _instanceVbo;
    private readonly int _vertexCount;
    private int _instanceCount;
    private readonly List<float> _scratch = new();

    public ChickenRenderer(GL gl)
    {
        _gl = gl;
        _shadowShader = new Shader(gl, TerrainShaders.ChickenVertex, "#version 330 core\nvoid main() { }\n");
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

    /// <summary>
    /// Draws them into the shadow map (inside <see cref="ShadowMap.Render"/>'s callback; it leaves
    /// its own shader unbound, so draw them last there).
    /// </summary>
    public void DrawShadow(Matrix4x4 lightViewProjection, float time)
    {
        if (_instanceCount == 0) return;
        _shadowShader.Use();
        _shadowShader.Set("uViewProj", lightViewProjection);
        _shadowShader.Set("uTime", time);
        Draw();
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

        // A box from min to max (in pixels of the model, Minecraft style), one glow for the whole of it.
        const float Px = 0.043f; // one pixel of the model, in metres at scale 1 (15 pixels tall: ~0.65 m)
        void Box(float x0, float y0, float z0, float x1, float y1, float z1, (Vector3, float) look, float part)
        {
            Vector3 lo = new Vector3(x0, y0, z0) * Px, hi = new Vector3(x1, y1, z1) * Px, mid = (lo + hi) / 2;
            Vector3 C(int x, int y, int z) => new(x == 0 ? lo.X : hi.X, y == 0 ? lo.Y : hi.Y, z == 0 ? lo.Z : hi.Z);
            foreach (var (a, b, c, d) in (ReadOnlySpan<(Vector3, Vector3, Vector3, Vector3)>)[
                (C(1, 0, 0), C(1, 1, 0), C(1, 1, 1), C(1, 0, 1)), (C(0, 0, 0), C(0, 1, 0), C(0, 1, 1), C(0, 0, 1)),
                (C(0, 1, 0), C(1, 1, 0), C(1, 1, 1), C(0, 1, 1)), (C(0, 0, 0), C(1, 0, 0), C(1, 0, 1), C(0, 0, 1)),
                (C(0, 0, 1), C(1, 0, 1), C(1, 1, 1), C(0, 1, 1)), (C(0, 0, 0), C(1, 0, 0), C(1, 1, 0), C(0, 1, 0))])
            {
                Tri(a, b, c, mid, look, look, look, part);
                Tri(a, c, d, mid, look, look, look, part);
            }
        }

        // The whole creature glows, as the deep fish do: its body softly in its own colour, the
        // wings a little brighter, the beak, wattle and legs in its second colour, the eyes pale.
        // (The colour holds the weights of the glow colours: see the summary.)
        var body = (new Vector3(0.6f, 0, 0), 0.45f);
        var wing = (new Vector3(0.85f, 0, 0), 0.6f);
        var accent = (new Vector3(0, 1, 0), 0.9f);
        // The beak orange and the wattle red, whatever the chicken's glow colours: a negative glow
        // marks a fixed colour (the colour itself, glowing that much: see ChickenVertex).
        var beak = (new Vector3(1.0f, 0.45f, 0.08f), -0.6f);
        var wattle = (new Vector3(0.95f, 0.08f, 0.10f), -0.6f);
        var legs = beak; // the legs and feet orange like the beak
        var eye = (new Vector3(0.02f, 0.02f, 0.03f), 0f); // black, not glowing

        // A Minecraft chicken: body 8 long, 6 wide, 6 tall on short legs 3 high; a head 5 deep, 4
        // wide, 6 tall at the front, a red comb on top (smooth or pointed); an orange beak, a red wattle under it; black eyes; orange legs; a
        // little cube of a tail at the back; wings flat on the flanks.
        // (The first version, on legs 5 high and all of a glow, is tagged polli-blocchi-v1.)
        Box(-4, 3, -3, 4, 9, 3, body, Body);
        Box(-5.5f, 6, -1, -4, 8, 1, wing, Body); // a little tail, a cube at the back like a rabbit's
        foreach (float side in new[] { 1f, -1f })
            Box(-3, 5, side > 0 ? 3 : -4, 3, 9, side > 0 ? 4 : -3, wing, Wing);
        Box(1, 7, -2, 6, 13, 2, body, Head); // (5 deep: drawn back over the nape, nearly a cube)
        Box(6, 9, -2, 8, 11, 2, beak, Head);
        Box(6, 7, -1, 7, 9, 1, wattle, Head);
        foreach (float side in new[] { 1f, -1f })
            Box(5.9f, 11, side > 0 ? 1 : -2, 6.1f, 12, side > 0 ? 2 : -1, eye, Head);
        // A red comb, a thin strip along the middle of the head: smooth on some chickens, on others
        // with points like a rooster's.
        Box(1.5f, 13, -0.5f, 5.5f, 14, 0.5f, wattle, CombSmooth);
        Box(1.5f, 13, -0.5f, 5.5f, 13.6f, 0.5f, wattle, CombSpiky);
        Box(1.8f, 13.6f, -0.5f, 2.6f, 14.6f, 0.5f, wattle, CombSpiky);
        Box(3.1f, 13.6f, -0.5f, 3.9f, 15.2f, 0.5f, wattle, CombSpiky);
        Box(4.4f, 13.6f, -0.5f, 5.2f, 14.8f, 0.5f, wattle, CombSpiky);
        foreach (float side in new[] { 1f, -1f })
        {
            float part = side > 0 ? LegLeft : LegRight, z = 1.5f * side;
            Box(-0.5f, 0.5f, z - 0.5f, 0.5f, 3, z + 0.5f, legs, part);
            Box(-1, 0, z - 1.5f, 2, 0.5f, z + 1.5f, legs, part);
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
        _shadowShader.Dispose();
        _gl.DeleteBuffer(_meshVbo);
        _gl.DeleteBuffer(_instanceVbo);
        _gl.DeleteVertexArray(_vao);
    }
}
