using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// Draws the chickens, instanced, in two kinds (<see cref="ChickenStyle"/>), each its own mesh with
/// its own pivots, animated alike by <see cref="TerrainShaders.ChickenVertex"/> (legs stepping,
/// head bobbing and pecking, wings flapping in a hop) and lit by the object fragment shader:
/// <list type="bullet">
/// <item>of blocks (<see cref="BuildBlocks"/>): a Minecraft chicken, glowing in its own colours,
/// orange beak and legs, red wattle and comb, black eyes (tagged polli-blocchi-v2);</item>
/// <item>of paper (<see cref="BuildOrigami"/>): an origami hen, flat folded faces like the fish's,
/// pale paper tinged with its colour, a red zigzag comb and wattle, black eyes;</item>
/// <item>the origami rooster (<see cref="BuildRooster"/>): kraft paper, a great tail of orange
/// paper blades, a tall red comb; one in every flock;</item>
/// <item>his hen (<see cref="BuildRooster"/> with hen): the same kraft body, a low comb, a short
/// fan of a tail.</item>
/// </list>
/// Both stand on their feet at the origin, facing +X, about 0.6 m tall at scale 1 (drawn at about 1.5–1.84, hens 12% smaller).
/// Vertex layout: position (3), normal (3), colour (3), emissive (1), part (1). The colour holds
/// how much of each glow colour a vertex takes (r: the body's, g: the second, b: a pale light),
/// or, with a negative emissive, a fixed colour; the shader picks the colours.
/// </summary>
public sealed unsafe class ChickenRenderer : IDisposable
{
    private const int FloatsPerVertex = 11;
    private const int FloatsPerInstance = 10;

    // Parts (the shader animates each about its pivot: see ChickenVertex).
    private const float Body = 0, Head = 1, LegLeft = 2, LegRight = 3, Wing = 4;
    // The comb, on the head: every chicken has one of the two (the shader drops the other).
    private const float CombSmooth = 5, CombSpiky = 6;

    // A mesh, its instances and its pivots: hip (the legs), neck (the head), the wings' hinge
    // (height, how far out), in metres at scale 1.
    private sealed class Model
    {
        public uint Vao, MeshVbo, InstanceVbo;
        public int VertexCount, InstanceCount;
        public readonly List<float> Scratch = new();
        public Vector3 Hip, Neck;
        public Vector2 Shoulder;
        public Vector3 Peck;
    }

    private readonly GL _gl;
    private readonly Shader _shadowShader; // the chicken vertex shader, writing depth only: shadows move with them
    private readonly Model[] _models;

    public ChickenRenderer(GL gl)
    {
        _gl = gl;
        _shadowShader = new Shader(gl, TerrainShaders.ChickenVertex, "#version 330 core\nvoid main() { }\n");
        _models = new Model[4];
        _models[(int)ChickenStyle.Blocks] = Create(BuildBlocks(), new Vector3(0, 0.129f, 0), new Vector3(0.13f, 0.30f, 0), new Vector2(0.387f, 0.129f));
        _models[(int)ChickenStyle.Origami] = Create(BuildOrigami(out var shoulder), new Vector3(0, 0.13f, 0), new Vector3(0.10f, 0.30f, 0), shoulder);
        _models[(int)ChickenStyle.Rooster] = Create(BuildRooster(), new Vector3(0, 0.16f, 0), new Vector3(0.11f, 0.35f, 0), new Vector2(0.37f, WingTop), RoosterPeck);
        _models[(int)ChickenStyle.KraftHen] = Create(BuildRooster(hen: true), new Vector3(0, 0.16f, 0), new Vector3(0.11f, 0.35f, 0), new Vector2(0.37f, HenWingTop), RoosterPeck);
    }

    // How a peck bends: the body tipping forward about the hip, the neck turning down, and its jab
    // (radians). The rooster's neck rises from the breast, so it bows deep enough to reach the ground.
    private static readonly Vector3 BlockPeck = new(0.4f, 0.9f, 0.5f), RoosterPeck = new(0.5f, 1.4f, 0.25f);

    private Model Create(List<float> vertices, Vector3 hip, Vector3 neck, Vector2 shoulder, Vector3? peck = null)
    {
        var mesh = vertices.ToArray();
        var model = new Model
        {
            VertexCount = mesh.Length / FloatsPerVertex,
            Vao = _gl.GenVertexArray(), MeshVbo = _gl.GenBuffer(), InstanceVbo = _gl.GenBuffer(),
            Hip = hip, Neck = neck, Shoulder = shoulder, Peck = peck ?? BlockPeck,
        };
        _gl.BindVertexArray(model.Vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, model.MeshVbo);
        fixed (float* p = mesh)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(mesh.Length * sizeof(float)), p, BufferUsageARB.StaticDraw);
        uint stride = FloatsPerVertex * sizeof(float);
        Attribute(0, 3, stride, 0);
        Attribute(1, 3, stride, 3);
        Attribute(2, 3, stride, 6);
        Attribute(3, 1, stride, 9);
        Attribute(4, 1, stride, 10);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, model.InstanceVbo);
        uint instanceStride = FloatsPerInstance * sizeof(float);
        Attribute(5, 4, instanceStride, 0); // position, heading
        Attribute(6, 4, instanceStride, 4); // scale, phase, walk, peck
        Attribute(7, 2, instanceStride, 8); // stride, hop
        _gl.VertexAttribDivisor(5, 1);
        _gl.VertexAttribDivisor(6, 1);
        _gl.VertexAttribDivisor(7, 1);
        _gl.BindVertexArray(0);
        return model;
    }

    public void Update(IReadOnlyList<Chicken> chickens)
    {
        foreach (var model in _models) model.Scratch.Clear();
        foreach (var c in chickens)
        {
            var s = _models[(int)c.Style].Scratch;
            s.Add(c.Position.X); s.Add(c.Position.Y); s.Add(c.Position.Z); s.Add(c.Heading);
            s.Add(c.Scale); s.Add(c.Phase); s.Add(c.Walk); s.Add(c.Peck);
            s.Add(c.Stride); s.Add(c.Hop);
        }
        foreach (var model in _models)
        {
            model.InstanceCount = model.Scratch.Count / FloatsPerInstance;
            if (model.InstanceCount == 0) continue;
            _gl.BindBuffer(BufferTargetARB.ArrayBuffer, model.InstanceVbo);
            var data = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(model.Scratch);
            fixed (float* p = data)
                _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(data.Length * sizeof(float)), p, BufferUsageARB.StreamDraw);
        }
    }

    /// <summary>Draws them with <paramref name="shader"/> (the chicken shader, bound, its world uniforms set).</summary>
    public void Draw(Shader shader)
    {
        foreach (var model in _models)
        {
            if (model.InstanceCount == 0) continue;
            shader.Set("uHip", model.Hip);
            shader.Set("uNeck", model.Neck);
            shader.Set("uShoulder", model.Shoulder);
            shader.Set("uPeck", model.Peck);
            _gl.BindVertexArray(model.Vao);
            _gl.DrawArraysInstanced(PrimitiveType.Triangles, 0, (uint)model.VertexCount, (uint)model.InstanceCount);
        }
    }

    /// <summary>
    /// Draws them into the shadow map (inside <see cref="ShadowMap.Render"/>'s callback; it leaves
    /// its own shader bound, so draw them last there).
    /// </summary>
    public void DrawShadow(Matrix4x4 lightViewProjection, float time)
    {
        _shadowShader.Use();
        _shadowShader.Set("uViewProj", lightViewProjection);
        _shadowShader.Set("uTime", time);
        Draw(_shadowShader);
    }

    // A flat-shaded triangle, wound to face away from `inside`, with colour and glow per vertex.
    private static void Tri(List<float> m, Vector3 a, Vector3 b, Vector3 c, Vector3 inside, (Vector3 Color, float Glow) look, float part)
    {
        var n = Vector3.Cross(b - a, c - a);
        if (n.LengthSquared() < 1e-12f) return;
        n = Vector3.Normalize(n);
        if (Vector3.Dot(n, (a + b + c) / 3f - inside) < 0) { (b, c) = (c, b); n = -n; }
        foreach (var p in (ReadOnlySpan<Vector3>)[a, b, c])
        {
            m.Add(p.X); m.Add(p.Y); m.Add(p.Z);
            m.Add(n.X); m.Add(n.Y); m.Add(n.Z);
            m.Add(look.Color.X); m.Add(look.Color.Y); m.Add(look.Color.Z);
            m.Add(look.Glow); m.Add(part);
        }
    }

    /// <summary>The chicken of blocks (Minecraft style).</summary>
    private static List<float> BuildBlocks()
    {
        var m = new List<float>();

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
                Tri(m, a, b, c, mid, look, part);
                Tri(m, a, c, d, mid, look, part);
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

    /// <summary>
    /// The origami hen: folded of paper, flat faces only (like the fish). The body is a tent of two
    /// sheets meeting along a ridge that rises to the tail's point at the back, closed below; the
    /// neck a flattened prism rising at the front, the head at its top with a paper beak, a red
    /// wattle, black eyes and a red comb (smooth or zigzag); a triangular flap on each flank for a
    /// wing; short legs of folded orange paper. <paramref name="shoulder"/>: the wings' hinge.
    /// </summary>
    private static List<float> BuildOrigami(out Vector2 shoulder)
    {
        var m = new List<float>();
        // Pale paper tinged with the chicken's colour, the wings a little more; faint glow at most.
        var paper = (new Vector3(0.22f, 0, 0.8f), 0.12f);
        var flap = (new Vector3(0.38f, 0, 0.7f), 0.16f);
        var red = (new Vector3(0.92f, 0.10f, 0.12f), -0.35f);
        var orange = (new Vector3(1.0f, 0.5f, 0.12f), -0.2f);
        var eye = (new Vector3(0.02f, 0.02f, 0.03f), 0f);
        static Vector3 V(float x, float y, float z = 0) => new(x, y, z);

        // The body: the tail's point T, the back and front of its foot B and F (spread to ±w), the
        // chest C where the ridge comes down to the neck.
        const float w = 0.13f;
        Vector2 T = new(-0.27f, 0.52f), B = new(-0.16f, 0.13f), F = new(0.18f, 0.13f), C = new(0.10f, 0.34f);
        var inside = V(0, 0.24f);
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
        {
            Tri(m, V(T.X, T.Y), V(B.X, B.Y, w * s), V(F.X, F.Y, w * s), inside, paper, Body);
            Tri(m, V(T.X, T.Y), V(F.X, F.Y, w * s), V(C.X, C.Y), inside, paper, Body);
        }
        Tri(m, V(B.X, B.Y, w), V(F.X, F.Y, w), V(F.X, F.Y, -w), inside, paper, Body);    // the bottom
        Tri(m, V(B.X, B.Y, w), V(F.X, F.Y, -w), V(B.X, B.Y, -w), inside, paper, Body);
        Tri(m, V(F.X, F.Y, w), V(F.X, F.Y, -w), V(C.X, C.Y), inside, paper, Body);       // the front
        Tri(m, V(B.X, B.Y, w), V(B.X, B.Y, -w), V(T.X, T.Y), inside, paper, Body);       // the back

        // The flank's sheet (T, B, F on the +z side) as z of x and y, to lay the wing on it.
        var n = Vector3.Cross(V(B.X, B.Y, w) - V(T.X, T.Y), V(F.X, F.Y, w) - V(T.X, T.Y));
        float SheetZ(float x, float y) => -(n.X * (x - T.X) + n.Y * (y - T.Y)) / n.Z;
        // The wings: a triangular flap on each flank, its top edge the hinge, lying just off the sheet.
        Vector2 w0 = new(-0.15f, 0.34f), w1 = new(0.06f, 0.30f), w2 = new(-0.10f, 0.19f);
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
        {
            Vector3 P(Vector2 q) => V(q.X, q.Y, s * (SheetZ(q.X, q.Y) + 0.012f));
            Tri(m, P(w0), P(w1), P(w2), V(-0.05f, 0.28f), flap, Wing);
            Tri(m, P(w0), P(w2), P(w1), V(-0.05f, 0.28f, s * 1f), flap, Wing); // (its inner side)
        }
        shoulder = new Vector2((w0.Y + w1.Y) / 2, SheetZ((w0.X + w1.X) / 2, (w0.Y + w1.Y) / 2) + 0.012f);

        // The neck and head: a flattened prism, its side G (back, foot), H (front, foot), I (front,
        // top), J (back, top), thicker at the foot.
        Vector2 G = new(0.04f, 0.30f), H = new(0.17f, 0.28f), I = new(0.20f, 0.57f), J = new(0.10f, 0.59f);
        const float foot = 0.06f, top = 0.04f;
        Vector3 N(Vector2 q, float s) => V(q.X, q.Y, s * (q.Y < 0.4f ? foot : top));
        var neckInside = V(0.12f, 0.44f);
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
        {
            Tri(m, N(G, s), N(H, s), N(I, s), neckInside, paper, Head);
            Tri(m, N(G, s), N(I, s), N(J, s), neckInside, paper, Head);
        }
        foreach (var (a, b) in (ReadOnlySpan<(Vector2, Vector2)>)[(H, I), (J, G), (I, J), (G, H)])
        {
            Tri(m, N(a, 1), N(b, 1), N(b, -1), neckInside, paper, Head);
            Tri(m, N(a, 1), N(b, -1), N(a, -1), neckInside, paper, Head);
        }
        // The beak: a little paper pyramid from the front of the head; the wattle a red flap under it.
        var beakTip = V(0.30f, 0.49f);
        Vector3[] beakBase = [V(0.19f, 0.51f, 0.026f), V(0.19f, 0.51f, -0.026f), V(0.188f, 0.47f, -0.026f), V(0.188f, 0.47f, 0.026f)];
        for (int i = 0; i < 4; i++)
            Tri(m, beakBase[i], beakBase[(i + 1) % 4], beakTip, V(0.2f, 0.49f), paper, Head);
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
            Tri(m, V(0.19f, 0.47f, 0.003f * s), V(0.235f, 0.47f, 0.003f * s), V(0.205f, 0.415f, 0.003f * s), V(0.21f, 0.45f, -s), red, Head);
        // The eyes: small black squares on the head's sides.
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
        {
            float z = s * 0.048f;
            Tri(m, V(0.14f, 0.49f, z), V(0.165f, 0.49f, z), V(0.165f, 0.515f, z), V(0.15f, 0.5f), eye, Head);
            Tri(m, V(0.14f, 0.49f, z), V(0.165f, 0.515f, z), V(0.14f, 0.515f, z), V(0.15f, 0.5f), eye, Head);
        }
        // The comb along the top edge J-I: a smooth red band, or a zigzag of points (a rooster's),
        // a flat piece of paper seen from both sides.
        float TopY(float x) => J.Y + (I.Y - J.Y) * (x - J.X) / (I.X - J.X);
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
        {
            var side = V(0.15f, 0.6f, -s);
            float z = 0.003f * s;
            Tri(m, V(0.085f, TopY(0.085f) - 0.01f, z), V(0.19f, TopY(0.19f) - 0.01f, z), V(0.17f, TopY(0.17f) + 0.05f, z), side, red, CombSmooth);
            Tri(m, V(0.085f, TopY(0.085f) - 0.01f, z), V(0.17f, TopY(0.17f) + 0.035f, z), V(0.105f, TopY(0.105f) + 0.05f, z), side, red, CombSmooth);
            float[] points = [0.085f, 0.11f, 0.135f, 0.16f, 0.19f];
            for (int k = 0; k + 1 < points.Length; k++)
            {
                float x0 = points[k], x1 = points[k + 1], xm = (x0 + x1) / 2;
                Tri(m, V(x0, TopY(x0) - 0.01f, z), V(x1, TopY(x1) - 0.01f, z), V(xm, TopY(xm) + 0.085f - 0.012f * MathF.Abs(k - 1.5f), z), side, red, CombSpiky);
            }
        }
        // The legs: a strip of folded orange paper each, a little triangular foot.
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
        {
            float part = s > 0 ? LegLeft : LegRight, z = 0.05f * s;
            var legInside = V(0, 0.07f, z);
            Vector3[] q = [V(-0.012f, 0.14f, z - 0.006f), V(0.012f, 0.14f, z - 0.006f), V(0.012f, 0.14f, z + 0.006f), V(-0.012f, 0.14f, z + 0.006f)];
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = q[i], b = q[(i + 1) % 4];
                Tri(m, a, b, b with { Y = 0.005f }, legInside, orange, part);
                Tri(m, a, b with { Y = 0.005f }, a with { Y = 0.005f }, legInside, orange, part);
            }
            Tri(m, V(-0.02f, 0.006f, z - 0.035f), V(-0.02f, 0.006f, z + 0.035f), V(0.07f, 0.006f, z), V(0, -1f, z), orange, part);
        }
        return m;
    }

    /// <summary>
    /// The origami rooster (after a photo the user shared): folded of kraft paper, flat faces only.
    /// An upright faceted body (a kite of paper bulging at the flanks) on two legs that are long
    /// pointed folds reaching forward to the ground; a neck rising at the front with the head on
    /// top, a little beak, a red wattle and a tall red zigzag comb, black eyes; a small flap on each
    /// flank for a wing; and a great symmetric tail of seven orange paper blades, each folded along its
    /// middle, arching back and down.
    /// </summary>
    /// <remarks>
    /// With <paramref name="hen"/>, his hen (the user's favourite body, made female): a fuller body,
    /// neck and legs, but a low comb of three small points, a smaller wattle, and instead of the
    /// great orange tail a short symmetric fan of five caramel paper blades rising behind.
    /// </remarks>
    /// <summary>
    /// A convex piece of paper given thickness (folded paper is never one sheet): the polygon
    /// <paramref name="face"/> and its copy moved by <paramref name="through"/>, joined by its edges.
    /// </summary>
    private static void Slab(List<float> m, ReadOnlySpan<Vector3> face, Vector3 through, (Vector3, float) look, (Vector3, float) edge, float part)
    {
        var centre = Vector3.Zero;
        foreach (var p in face) centre += p;
        centre = centre / face.Length + through / 2;
        for (int i = 1; i + 1 < face.Length; i++)
        {
            Tri(m, face[0], face[i], face[i + 1], centre, look, part);
            Tri(m, face[0] + through, face[i] + through, face[i + 1] + through, centre, look, part);
        }
        for (int i = 0; i < face.Length; i++)
        {
            Vector3 a = face[i], b = face[(i + 1) % face.Length];
            Tri(m, a, b, b + through, centre, edge, part);
            Tri(m, a, b + through, a + through, centre, edge, part);
        }
    }

    // How far the rooster's and hen's flanks bulge out (half the bust's width), in metres at scale 1.
    private const float Plump = 0.135f, HenPlump = Plump * 1.25f;
    // How far out the wing's hinge (at 0.37 m) and its tip (at 0.23 m) lie: just off the flank there.
    private const float WingTop = Plump * 0.5f + 0.012f, WingTip = Plump * 0.62f + 0.012f;
    private const float HenWingTop = HenPlump * 0.5f + 0.012f, HenWingTip = HenPlump * 0.62f + 0.012f;

    private static List<float> BuildRooster(bool hen = false)
    {
        var m = new List<float>();
        var kraft = (new Vector3(0.84f, 0.70f, 0.54f), -0.12f);
        var kraftDark = (new Vector3(0.72f, 0.59f, 0.45f), -0.1f);
        var tailPaper = hen ? (new Vector3(0.80f, 0.56f, 0.34f), -0.12f) : (new Vector3(1.0f, 0.52f, 0.14f), -0.15f);
        var tailEdge = hen ? (new Vector3(0.68f, 0.46f, 0.28f), -0.1f) : (new Vector3(0.86f, 0.42f, 0.10f), -0.12f);
        var red = (new Vector3(0.92f, 0.10f, 0.12f), -0.35f);
        var eye = (new Vector3(0.02f, 0.02f, 0.03f), 0f);
        static Vector3 V(float x, float y, float z = 0) => new(x, y, z);

        // The body, shaped like a real bird's: an egg lying almost level, high at the back where the
        // tail rises, low at the front where the breast is; the neck grows out of the breast, not
        // off the back (mounted on the back it looked broken off, and the head sat behind the
        // chest). A kite: A (the back, up by the tail), N (where the neck's back leaves the body), C
        // (the breast, low and forward), D (the belly), bulging out to E on each flank.
        Vector3 A = V(-0.17f, 0.45f), N = V(0.04f, 0.42f), C = V(0.20f, 0.27f), D = V(0.02f, 0.13f);
        if (hen)
        {
            A.X -= 0.025f; A.Y += 0.015f;
            C.X += 0.015f;
            D.X -= 0.005f;
        }
        var inside = V(0.02f, 0.30f);
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
        {
            var e = V(0.0f, 0.30f, (hen ? HenPlump : Plump) * s);
            Tri(m, A, N, e, inside, kraft, Body);
            Tri(m, N, C, e, inside, kraftDark, Body);
            Tri(m, C, D, e, inside, kraft, Body);
            Tri(m, D, A, e, inside, kraftDark, Body);
        }

        // The wings: a small flap on each flank, its top edge the hinge.
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
        {
            // (Lying just off the flank: it is narrower up at the hinge than down at the tip.)
            // (A layer of folded paper with some thickness, its inner face against the flank.)
            float z = (hen ? HenWingTop : WingTop) * s, tipZ = (hen ? HenWingTip : WingTip) * s;
            Slab(m, [V(-0.09f, 0.37f, z), V(0.06f, 0.36f, z), V(-0.04f, 0.23f, tipZ)], V(0, 0, 0.018f * s), kraftDark, kraft, Wing);
        }

        // The neck and head: a flattened prism, its side G (back, foot, inside the body by N), H
        // (front, foot: on the breast, so the neck's front goes on from the breast's line), I (front,
        // top), J (back, top): it rises forward from the breast, the head ahead of the body.
        Vector2 G = new(0.03f, 0.40f), H = new(0.18f, 0.29f), I = new(0.26f, 0.605f), J = new(0.18f, 0.635f);
        Vector3 Q(Vector2 q, float s) => V(q.X, q.Y, s * (q.Y < 0.5f ? 0.06f : 0.03f));
        var neckInside = V(0.17f, 0.48f);
        // The head's features (beak, wattle, eyes, comb) are drawn about the head's first place and
        // moved with it to the top of the neck.
        static Vector3 Hd(float x, float y, float z = 0) => new(x + 0.11f, y - 0.035f, z);
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
        {
            Tri(m, Q(G, s), Q(H, s), Q(I, s), neckInside, kraft, Head);
            Tri(m, Q(G, s), Q(I, s), Q(J, s), neckInside, kraft, Head);
        }
        foreach (var (a, b) in (ReadOnlySpan<(Vector2, Vector2)>)[(H, I), (J, G), (I, J)])
        {
            Tri(m, Q(a, 1), Q(b, 1), Q(b, -1), neckInside, kraftDark, Head);
            Tri(m, Q(a, 1), Q(b, -1), Q(a, -1), neckInside, kraftDark, Head);
        }
        // The beak, pointing forward and a little down; the wattle a red flap under it.
        var tip = Hd(0.215f, 0.605f);
        Vector3[] beak = [Hd(0.15f, 0.64f, 0.02f), Hd(0.15f, 0.64f, -0.02f), Hd(0.145f, 0.60f, -0.02f), Hd(0.145f, 0.60f, 0.02f)];
        for (int i = 0; i < 4; i++)
            Tri(m, beak[i], beak[(i + 1) % 4], tip, Hd(0.16f, 0.62f), kraft, Head);
        var wattleShape = hen ? (ReadOnlySpan<Vector3>)[Hd(0.145f, 0.60f, -0.011f), Hd(0.18f, 0.597f, -0.011f), Hd(0.155f, 0.56f, -0.011f)]
            : [Hd(0.14f, 0.60f, -0.013f), Hd(0.19f, 0.595f, -0.013f), Hd(0.15f, 0.53f, -0.013f)];
        Slab(m, wattleShape, V(0, 0, hen ? 0.022f : 0.026f), red, red, Head);
        // The eyes.
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
        {
            float z = s * 0.033f;
            Tri(m, Hd(0.10f, 0.615f, z), Hd(0.12f, 0.615f, z), Hd(0.12f, 0.635f, z), Hd(0.11f, 0.62f), eye, Head);
            Tri(m, Hd(0.10f, 0.615f, z), Hd(0.12f, 0.635f, z), Hd(0.10f, 0.635f, z), Hd(0.11f, 0.62f), eye, Head);
        }
        // The comb: a tall red zigzag of five points along the top, flat paper seen from both sides.
        float TopY(float x) => 0.67f + (0.64f - 0.67f) * (x - 0.07f) / 0.08f; // (the head's top, before Hd moves it)
        // (The hen's: a low one of three small points.)
        float[] points = hen ? [0.075f, 0.105f, 0.135f, 0.165f] : [0.045f, 0.07f, 0.095f, 0.12f, 0.145f, 0.17f];
        float combHeight = hen ? 0.045f : 0.10f, combMiddle = (points.Length - 2) / 2f;
        // (Each point a red wedge of some thickness, sunk a little into the head.)
        float combHalf = hen ? 0.011f : 0.014f;
        for (int k = 0; k + 1 < points.Length; k++)
        {
            float x0 = points[k], x1 = points[k + 1], xm = (x0 + x1) / 2;
            Slab(m, [Hd(x0, TopY(x0) - 0.015f, -combHalf), Hd(x1, TopY(x1) - 0.015f, -combHalf),
                     Hd(xm + 0.006f, TopY(xm) + combHeight - (hen ? 0.01f : 0.018f) * MathF.Abs(k - combMiddle), -combHalf)],
                V(0, 0, 2 * combHalf), red, red, Head);
        }

        // The tail: seven symmetric blades of orange paper fanned behind, each from the back of the body
        // up to a crest and down to a point, folded along its middle (a raised crease), seen from
        // both sides.
        // Keep every original profile, mirrored around a single central blade.
        int layers = hen ? 3 : 4, blades = 2 * layers - 1;
        for (int k = 0; k < blades; k++)
        {
            int layer = Math.Abs(k - (layers - 1));
            float z = (k - (layers - 1)) * 0.03f;
            // (The hen's: short, rising up and back from the body to a point, fanned.)
            Vector3[] path = hen
                ? [V(-0.08f, 0.40f - 0.02f * layer, z), V(-0.18f, 0.52f - 0.02f * layer, z), V(-0.25f - 0.03f * layer, 0.60f - 0.05f * layer, z)]
                : [V(-0.08f, 0.40f - 0.03f * layer, z), V(-0.24f, 0.54f - 0.035f * layer, z), V(-0.40f - 0.03f * layer, 0.36f - 0.02f * layer, z), V(-0.47f - 0.04f * layer, 0.06f + 0.05f * layer, z)];
            float[] widths = hen ? [0.045f, 0.035f, 0.0f] : [0.045f, 0.04f, 0.028f, 0.0f];
            for (int i = 0; i + 1 < path.Length; i++)
            {
                Vector3 p0 = path[i], p1 = path[i + 1];
                var d = Vector3.Normalize(p1 - p0);
                var across = new Vector3(-d.Y, d.X, 0);
                // (Each blade a strip of folded paper with some thickness, thinning to its point.)
                var half = new Vector3(0, 0, 0.011f);
                Vector3 l0 = p0 + across * widths[i] - half, r0 = p0 - across * widths[i] - half, l1 = p1 + across * widths[i + 1] - half, r1 = p1 - across * widths[i + 1] - half;
                Slab(m, widths[i + 1] > 0 ? [l0, r0, r1, l1] : [l0, r0, r1], 2 * half, tailPaper, tailEdge, Body);
            }
        }

        // The legs: a long pointed fold each, from the bottom of the body forward to the ground.
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
        {
            // (A wedge of folded paper, as thick seen from the front as a toe is wide: it reads
            // from every side, not only in profile.)
            float part = s > 0 ? LegLeft : LegRight, z = 0.05f * s;
            const float legHalf = 0.022f;
            Slab(m, [V(0.0f, 0.18f, z - legHalf), V(0.15f, 0.0f, z - legHalf), V(-0.02f, 0.0f, z - legHalf)], V(0, 0, 2 * legHalf), kraft, kraftDark, part);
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
        foreach (var model in _models)
        {
            _gl.DeleteBuffer(model.MeshVbo);
            _gl.DeleteBuffer(model.InstanceVbo);
            _gl.DeleteVertexArray(model.Vao);
        }
    }
}
