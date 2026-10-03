using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// Draws the great origami eagles (<see cref="Eagles"/>), instanced: a huge bird folded of dark
/// paper (about 10 m across the wings at scale 1), flat faces with thickness like the kraft
/// rooster's: an angular body, a hooked golden beak, small glowing red eyes, broad wings in two
/// panels (the outer one fingered into long pointed feathers) and a fanned tail. Animated in
/// <see cref="Vertex"/>: wings beat in flight and fold along the flanks on land; the head looks
/// and pecks, talons step with distance travelled, and the body pitches and banks in flight.
/// Lit by the object fragment shader (and drawn into the shadow map: its shadow sweeps over the land).
/// Vertex layout: position (3), normal (3), colour (3), emissive (1), part (1: 0 body, 1 inner
/// wing, 2 outer wing, 3 head, 4/5 legs, 6 tail).
/// </summary>
public sealed unsafe class EagleRenderer : IDisposable
{
    private const int FloatsPerVertex = 11;
    private const int FloatsPerInstance = 15;
    private const float Body = 0, InnerWing = 1, OuterWing = 2, Head = 3, LeftLeg = 4, RightLeg = 5, Tail = 6;
    // The wings: the shoulder's hinge and the elbow (how far out along z), and their height.
    private const float Shoulder = 0.35f, Elbow = 2.4f, WingY = 0.12f;

    private const string Vertex = """
        #version 330 core
        layout(location = 0) in vec3 aPos;
        layout(location = 1) in vec3 aNormal;
        layout(location = 2) in vec3 aColor;
        layout(location = 3) in float aEmissive;
        layout(location = 4) in float aPart;
        layout(location = 5) in vec4 aInstance; // position, heading
        layout(location = 6) in vec4 aState;    // bank, scale, phase, grounded
        layout(location = 7) in vec4 aPose;     // flap, pitch, walk, peck
        layout(location = 8) in vec3 aMotion;   // stride, alert, height above ground / scale

        uniform mat4 uViewProj;
        uniform float uTime;

        out vec3 vWorldPos;
        out vec3 vNormal;
        out vec3 vColor;
        out float vEmissive;

        const float Shoulder = 0.35, Elbow = 2.4, WingY = 0.12; // EagleRenderer

        mat2 rot(float a) { float c = cos(a), s = sin(a); return mat2(c, s, -s, c); }

        void main()
        {
            vec3 p = aPos, n = aNormal;
            float t = uTime + aState.z;
            float ground = aState.w, peck = aPose.w * ground;
            int part = int(aPart + 0.5);
            if (part == 1 || part == 2)
            {
                // Mostly gliding; now and then a few slow, deep beats. The wing turns about the
                // shoulder (in y and |z|), the outer panel further about the elbow, a little after.
                float flapping = aPose.x;
                float beat = sin(t * 4.3);
                float a1 = -0.12 + flapping * 0.65 * beat;
                float a2 = -0.08 + flapping * 0.5 * sin(t * 4.3 - 0.65);
                // Near touchdown/launch, keep the downstroke above the floor. Positive hinge
                // angles lower the wings in this yz convention.
                float room = smoothstep(1.0, 5.0, aMotion.z);
                a1 = mix(min(a1, 0.0), a1, room);
                a2 = mix(min(a2, 0.0), a2, room);
                float side = sign(p.z);
                vec2 yz = vec2(p.y, abs(p.z)), nyz = vec2(n.y, n.z * side);
                vec2 hinge = vec2(WingY, Shoulder);
                if (part == 2)
                {
                    vec2 elbow = vec2(WingY, Elbow);
                    yz = elbow + rot(a2) * (yz - elbow);
                    nyz = rot(a2) * nyz;
                }
                yz = hinge + rot(a1) * (yz - hinge);
                nyz = rot(a1) * nyz;
                p.y = yz.x; p.z = yz.y * side;
                n.y = nyz.x; n.z = nyz.y * side;
                // Fold the paper panels back along the flanks. Grounded wings neither keep
                // flapping nor penetrate the terrain; the blend unfolds them during launch.
                vec3 folded = vec3(-0.6 + aPos.x * 0.35 - abs(aPos.z) * 0.35,
                    0.15 + abs(aPos.z) * 0.05, side * (0.4 + (abs(aPos.z) - Shoulder) * 0.10));
                p = mix(p, folded, ground);
                vec3 foldedNormal = normalize(vec3(aNormal.x / 0.35, aNormal.y,
                    (aNormal.z + side * aNormal.x) / 0.10));
                n = normalize(mix(n, foldedNormal, ground));
            }
            else if (part == 3)
            {
                vec3 pivot = vec3(1.15, 0.12, 0.0);
                float nod = -peck * (0.55 + 0.12 * sin(t * 7.0))
                    + ground * aPose.z * 0.05 * sin(aMotion.x * 2.0);
                p.xy = pivot.xy + rot(nod) * (p.xy - pivot.xy);
                n.xy = rot(nod) * n.xy;
                float look = ground * (1.0 - peck) * sin(t * 1.2) * (0.10 + 0.14 * aMotion.y);
                p.xz = pivot.xz + rot(look) * (p.xz - pivot.xz);
                n.xz = rot(look) * n.xz;
            }
            else if (part == 4 || part == 5)
            {
                // Extend the legs from the hip rather than detach them from the belly.
                p.y -= ground * 0.4 * (1.0 - smoothstep(-0.55, -0.2, aPos.y));
                vec2 hip = vec2(0.1, -0.3);
                float step = sin(aMotion.x + (part == 4 ? 0.0 : 3.141593));
                float swing = ground * aPose.z * step * 0.3;
                p.xy = hip + rot(swing) * (p.xy - hip);
                n.xy = rot(swing) * n.xy;
                p.y += ground * aPose.z * max(step, 0.0) * 0.12;
            }
            else if (part == 6)
            {
                float fan = sin(t * 1.6) * 0.06 + aState.x * 0.25;
                p.xz = vec2(-0.95, 0.0) + rot(fan) * (p.xz - vec2(-0.95, 0.0));
                n.xz = rot(fan) * n.xz;
            }
            // A grounded bird bows from the hips to forage; feet keep their contact point.
            if (part < 4 || part == 6)
            {
                float bow = -peck * 0.25;
                p.xy = vec2(0.1, -0.45) + rot(bow) * (p.xy - vec2(0.1, -0.45));
                n.xy = rot(bow) * n.xy;
                p.y += ground * aPose.z * abs(sin(aMotion.x)) * 0.035;
            }
            float pitch = aPose.y * (1.0 - ground);
            p.xy = rot(pitch) * p.xy;
            n.xy = rot(pitch) * n.xy;
            // Banked into the turn (about its length), then turned to its heading.
            mat2 bank = rot(aState.x * smoothstep(2.0, 6.0, aMotion.z));
            p.yz = bank * p.yz;
            n.yz = bank * n.yz;
            float c = cos(aInstance.w), s = sin(aInstance.w);
            p *= aState.y;
            vec3 world = aInstance.xyz + vec3(c * p.x - s * p.z, p.y, s * p.x + c * p.z);
            vWorldPos = world;
            vNormal = vec3(c * n.x - s * n.z, n.y, s * n.x + c * n.z);
            vColor = aColor;
            vEmissive = aEmissive * (1.0 + aMotion.y * 0.25);
            gl_Position = uViewProj * vec4(world, 1.0);
        }
        """;

    private readonly GL _gl;
    private readonly Shader _shader, _shadowShader;
    private readonly uint _vao, _meshVbo, _instanceVbo;
    private readonly int _vertexCount;
    private int _instanceCount;
    private readonly List<float> _scratch = new();

    public EagleRenderer(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl, Vertex, TerrainShaders.ObjectFragment);
        _shadowShader = new Shader(gl, Vertex, "#version 330 core\nvoid main() { }\n");
        var mesh = BuildMesh().ToArray();
        _vertexCount = mesh.Length / FloatsPerVertex;
        _vao = gl.GenVertexArray();
        _meshVbo = gl.GenBuffer();
        _instanceVbo = gl.GenBuffer();
        gl.BindVertexArray(_vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _meshVbo);
        fixed (float* p = mesh)
            gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(mesh.Length * sizeof(float)), p, BufferUsageARB.StaticDraw);
        uint stride = FloatsPerVertex * sizeof(float);
        Attribute(0, 3, stride, 0);
        Attribute(1, 3, stride, 3);
        Attribute(2, 3, stride, 6);
        Attribute(3, 1, stride, 9);
        Attribute(4, 1, stride, 10);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instanceVbo);
        uint instanceStride = FloatsPerInstance * sizeof(float);
        Attribute(5, 4, instanceStride, 0);
        Attribute(6, 4, instanceStride, 4);
        Attribute(7, 4, instanceStride, 8);
        Attribute(8, 3, instanceStride, 12);
        gl.VertexAttribDivisor(5, 1);
        gl.VertexAttribDivisor(6, 1);
        gl.VertexAttribDivisor(7, 1);
        gl.VertexAttribDivisor(8, 1);
        gl.BindVertexArray(0);
    }

    /// <summary>The shader to set the world uniforms on before <see cref="Draw"/> (the object fragment shader's).</summary>
    public Shader Shader => _shader;

    public void Update(IReadOnlyList<Eagle> eagles)
    {
        _scratch.Clear();
        foreach (var e in eagles)
        {
            _scratch.Add(e.Position.X); _scratch.Add(e.Position.Y); _scratch.Add(e.Position.Z); _scratch.Add(e.Heading);
            _scratch.Add(e.Bank); _scratch.Add(e.Scale); _scratch.Add(e.Phase); _scratch.Add(e.Grounded);
            _scratch.Add(e.Flap); _scratch.Add(e.Pitch); _scratch.Add(e.Walk); _scratch.Add(e.Peck);
            _scratch.Add(e.Stride); _scratch.Add(e.Alert);
            _scratch.Add(e.AirHeight);
        }
        _instanceCount = eagles.Count;
        if (_instanceCount == 0) return;
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instanceVbo);
        var data = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_scratch);
        fixed (float* p = data)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(data.Length * sizeof(float)), p, BufferUsageARB.StreamDraw);
    }

    /// <summary>Draws them (the shader bound with the world uniforms set: see <see cref="Shader"/>).</summary>
    public void Draw()
    {
        if (_instanceCount == 0) return;
        _shader.Set("uGlass", 0f);
        _shader.Set("uSnowless", 1f); // (no snow settles on them up there)
        _gl.Disable(EnableCap.CullFace); // (thin paper: seen from both sides)
        _gl.BindVertexArray(_vao);
        _gl.DrawArraysInstanced(PrimitiveType.Triangles, 0, (uint)_vertexCount, (uint)_instanceCount);
        _gl.Enable(EnableCap.CullFace);
        _shader.Set("uSnowless", 0f);
    }

    /// <summary>Draws them into the shadow map (inside its callback; it binds its own shader, so draw them last there).</summary>
    public void DrawShadow(Matrix4x4 lightViewProjection, float time)
    {
        if (_instanceCount == 0) return;
        _shadowShader.Use();
        _shadowShader.Set("uViewProj", lightViewProjection);
        _shadowShader.Set("uTime", time);
        _gl.Disable(EnableCap.CullFace);
        _gl.BindVertexArray(_vao);
        _gl.DrawArraysInstanced(PrimitiveType.Triangles, 0, (uint)_vertexCount, (uint)_instanceCount);
        _gl.Enable(EnableCap.CullFace);
    }

    // A flat-shaded triangle, wound to face away from `inside`.
    private static void Tri(List<float> m, Vector3 a, Vector3 b, Vector3 c, Vector3 inside, Vector3 color, float emissive, float part)
    {
        var n = Vector3.Cross(b - a, c - a);
        if (n.LengthSquared() < 1e-12f) return;
        n = Vector3.Normalize(n);
        if (Vector3.Dot(n, (a + b + c) / 3f - inside) < 0) { (b, c) = (c, b); n = -n; }
        foreach (var p in (ReadOnlySpan<Vector3>)[a, b, c])
        {
            m.Add(p.X); m.Add(p.Y); m.Add(p.Z);
            m.Add(n.X); m.Add(n.Y); m.Add(n.Z);
            m.Add(color.X); m.Add(color.Y); m.Add(color.Z);
            m.Add(emissive); m.Add(part);
        }
    }

    // A piece of paper with thickness: the polygon (star-shaped from its first point) and its copy
    // moved by `through`, joined by its edges.
    private static void Slab(List<float> m, ReadOnlySpan<Vector3> face, Vector3 through, Vector3 color, Vector3 edge, float emissive, float part)
    {
        var centre = Vector3.Zero;
        foreach (var p in face) centre += p;
        centre = centre / face.Length + through / 2;
        for (int i = 1; i + 1 < face.Length; i++)
        {
            Tri(m, face[0], face[i], face[i + 1], centre - through, color, emissive, part);
            Tri(m, face[0] + through, face[i] + through, face[i + 1] + through, centre + through, color, emissive, part);
        }
        for (int i = 0; i < face.Length; i++)
        {
            Vector3 a = face[i], b = face[(i + 1) % face.Length];
            Tri(m, a, b, b + through, centre, edge, emissive, part);
            Tri(m, a, b + through, a + through, centre, edge, emissive, part);
        }
    }

    private static List<float> BuildMesh()
    {
        var m = new List<float>();
        // Dark violet-black paper, its folds a shade lighter; a golden beak and feet, red eyes.
        var paper = new Vector3(0.16f, 0.12f, 0.22f);
        var fold = new Vector3(0.26f, 0.20f, 0.34f);
        var edge = new Vector3(0.10f, 0.08f, 0.14f);
        var gold = new Vector3(0.85f, 0.62f, 0.22f);
        var eyeRed = new Vector3(1.0f, 0.12f, 0.08f);
        static Vector3 V(float x, float y, float z = 0) => new(x, y, z);

        // The body: a long faceted diamond, the breast low, the back ridged; forward along +X.
        Vector3 nose = V(1.15f, 0.12f), back = V(-1.15f, 0.08f), top = V(0.15f, 0.42f), belly = V(0.25f, -0.32f);
        var inside = V(0.1f, 0.06f);
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
        {
            var flank = V(0.25f, 0.04f, 0.42f * s);
            Tri(m, nose, top, flank, inside, fold, 0, Body);
            Tri(m, nose, flank, belly, inside, paper, 0, Body);
            Tri(m, back, top, flank, inside, paper, 0, Body);
            Tri(m, back, flank, belly, inside, fold, 0, Body);
        }

        // The head: a pyramid ahead of the body, a hooked golden beak, small glowing red eyes.
        Vector3 crown = V(1.3f, 0.5f), chin = V(1.3f, -0.05f), headTip = V(1.75f, 0.24f);
        var headInside = V(1.35f, 0.22f);
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
        {
            var cheek = V(1.3f, 0.22f, 0.24f * s);
            Tri(m, nose, crown, cheek, headInside, fold, 0, Head);
            Tri(m, nose, cheek, chin, headInside, paper, 0, Head);
            Tri(m, crown, headTip, cheek, headInside, paper, 0, Head);
            Tri(m, cheek, headTip, chin, headInside, fold, 0, Head);
        }
        Slab(m, [V(1.68f, 0.34f, -0.07f), V(2.05f, 0.22f, -0.07f), V(1.98f, -0.04f, -0.07f), V(1.86f, 0.10f, -0.07f), V(1.66f, 0.08f, -0.07f)],
            V(0, 0, 0.14f), gold, gold * 0.8f, 0.05f, Head);
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
        {
            float z = 0.19f * s;
            Vector3 a = V(1.5f, 0.31f, z), b = V(1.58f, 0.36f, z * 0.9f), c = V(1.64f, 0.31f, z * 0.85f), d = V(1.57f, 0.27f, z * 0.9f);
            Tri(m, a, b, c, V(1.4f, 0.3f), eyeRed, 1.2f, Head);
            Tri(m, a, c, d, V(1.4f, 0.3f), eyeRed, 1.2f, Head);
            // A sharp dark brow shades the red eye: a watchful, predatory expression.
            Slab(m, [V(1.40f, 0.41f, 0.18f * s), V(1.66f, 0.34f, 0.15f * s), V(1.63f, 0.43f, 0.15f * s)],
                V(0, 0.03f, 0.015f * s), edge, paper, 0, Head);
        }

        // The tail: a fan of three pointed blades of paper behind.
        for (int k = -1; k <= 1; k++)
        {
            float z = k * 0.32f;
            Slab(m, [V(-0.95f, 0.06f, z * 0.3f - 0.18f), V(-2.05f, 0.0f, z - 0.25f), V(-2.3f, -0.02f, z), V(-2.05f, 0.0f, z + 0.25f), V(-0.95f, 0.06f, z * 0.3f + 0.18f)],
                V(0, 0.05f, 0), k == 0 ? fold : paper, edge, 0, Tail);
        }

        // The wings, each in two panels of paper with some thickness: the inner one from the
        // shoulder to the elbow, the outer one from the elbow to the tip, fingered into long pointed
        // feathers along its trailing edge.
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
        {
            Vector3 W(float x, float z) => V(x, WingY + 0.03f * MathF.Max(z - Shoulder, 0f), z * s);
            var through = V(0, 0.07f, 0);
            Slab(m, [W(0.55f, Shoulder), W(0.35f, Elbow), W(-0.65f, Elbow - 0.1f), W(-0.75f, Shoulder)], through, paper, edge, 0, InnerWing);
            // (Its folds: a lighter crease along the inner panel.)
            Slab(m, [W(0.35f, Elbow), W(-0.6f, 5.1f), W(-1.3f, 4.6f), W(-1.0f, 4.3f), W(-1.55f, 3.9f), W(-1.15f, 3.55f),
                     W(-1.6f, 3.1f), W(-1.05f, 2.85f), W(-0.65f, Elbow - 0.1f)], through, fold, edge, 0, OuterWing);
        }

        // The feet: two golden hooked talons tucked under the belly.
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
            Slab(m, [V(0.1f, -0.2f, 0.12f * s - 0.04f), V(0.45f, -0.45f, 0.12f * s - 0.04f), V(0.3f, -0.55f, 0.12f * s - 0.04f), V(0.0f, -0.3f, 0.12f * s - 0.04f)],
                V(0, 0, 0.08f), gold * 0.9f, gold * 0.7f, 0.05f, s > 0 ? LeftLeg : RightLeg);
        return m;
    }

    private void Attribute(uint index, int size, uint stride, int offsetFloats)
    {
        _gl.VertexAttribPointer(index, size, VertexAttribPointerType.Float, false, stride, (void*)(offsetFloats * sizeof(float)));
        _gl.EnableVertexAttribArray(index);
    }

    public void Dispose()
    {
        _shader.Dispose();
        _shadowShader.Dispose();
        _gl.DeleteBuffer(_meshVbo);
        _gl.DeleteBuffer(_instanceVbo);
        _gl.DeleteVertexArray(_vao);
    }
}
