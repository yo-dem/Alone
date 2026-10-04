using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// Instanced, faceted eagles modeled after the user's reference: a substantial brown torso,
/// pale head and tail, hooked golden beak, articulated legs and hooked toes, broad jointed
/// wings with four separate primaries. CPU spring poses drive rigid hinges in <see cref="Vertex"/>;
/// leg IK keeps the feet planted and the torso absorbs contact before launching.
/// Lit by the object fragment shader (and drawn into the shadow map: its shadow sweeps over the land).
/// Vertex layout: position (3), normal (3), colour (3), emissive (1), part (1: 0 body, 1 inner
/// wing, 2 outer wing, 3 head, 4/5 thighs, 6 tail, 7/8 shins, 9/10 feet, 11 primaries).
/// </summary>
public sealed unsafe class EagleRenderer : IDisposable
{
    private const int FloatsPerVertex = 11;
    private const int FloatsPerInstance = 29;
    private const float Body = 0, InnerWing = 1, OuterWing = 2, Head = 3, LeftLeg = 4, RightLeg = 5, Tail = 6;
    private const float LeftShin = 7, RightShin = 8, LeftFoot = 9, RightFoot = 10, Primaries = 11;
    // The wings: the shoulder's hinge and the elbow (how far out along z), and their height.
    private const float Shoulder = 0.46f, Elbow = 1.8f, WingY = 0.2f;

    private const string Vertex = """
        #version 330 core
        layout(location = 0) in vec3 aPos;
        layout(location = 1) in vec3 aNormal;
        layout(location = 2) in vec3 aColor;
        layout(location = 3) in float aEmissive;
        layout(location = 4) in float aPart;
        layout(location = 5) in vec4 aInstance;
        layout(location = 6) in vec4 aState; // bank, scale, phase, grounded
        layout(location = 7) in vec4 aPose;  // flap, pitch, walk, peck
        layout(location = 8) in vec3 aMotion; // stride, alert, clearance / scale
        layout(location = 9) in vec4 aWings; // left shoulder/elbow, right shoulder/elbow
        layout(location = 10) in vec4 aLife; // body recoil, head look, tail pitch, wing folding
        layout(location = 11) in vec3 aLeftFoot; // ankle target, relative to root
        layout(location = 12) in vec3 aRightFoot;
        uniform mat4 uViewProj;
        uniform float uTime;
        out vec3 vWorldPos;
        out vec3 vNormal;
        out vec3 vColor;
        out float vEmissive;
        mat2 rot(float a) { float c = cos(a), s = sin(a); return mat2(c, s, -s, c); }
        void xy(inout vec3 p, inout vec3 n, vec3 pivot, float a)
        { p.xy = pivot.xy + rot(a) * (p.xy - pivot.xy); n.xy = rot(a) * n.xy; }
        void xz(inout vec3 p, inout vec3 n, vec3 pivot, float a)
        { p.xz = pivot.xz + rot(a) * (p.xz - pivot.xz); n.xz = rot(a) * n.xz; }
        void yz(inout vec3 p, inout vec3 n, vec3 pivot, float a)
        { p.yz = pivot.yz + rot(a) * (p.yz - pivot.yz); n.yz = rot(a) * n.yz; }
        mat3 align(vec3 from, vec3 to)
        {
            from = normalize(from); to = normalize(to);
            vec3 v = cross(from, to);
            float c = dot(from, to);
            // Leg constraints keep the segment away from a 180 degree reversal.
            mat3 k = mat3(0.0, v.z, -v.y, -v.z, 0.0, v.x, v.y, -v.x, 0.0);
            return mat3(1.0) + k + k * k / max(1.0 + c, 0.001);
        }
        void bone(inout vec3 p, inout vec3 n, vec3 from, vec3 to, vec3 newFrom, vec3 newTo)
        {
            mat3 r = align(to - from, newTo - newFrom);
            p = newFrom + r * (p - from); n = r * n;
        }
        void main()
        {
            vec3 p = aPos, n = aNormal;
            float ground = aState.w, t = uTime + aState.z;
            int part = int(floor(aPart + 0.001));
            float peck = aPose.w;
            if (part == 1 || part == 2 || part == 11)
            {
                float side = sign(aPos.z);
                p.z *= side; n.z *= side;
                vec2 joints = side > 0.0 ? aWings.xy : aWings.zw;
                vec3 shoulder = vec3(0.1, 0.2, 0.46), elbow = vec3(0.15, 0.2, 1.8);
                if (part == 11)
                {
                    float finger = floor(fract(aPart) * 20.0 + 0.5);
                    // Close the feather fan about each feather's own base, then fold the arm.
                    const float closedFan[4] = float[4](0.075, -0.211, -0.547, -0.931);
                    vec3 base = vec3(0.04 - finger * 0.25, 0.20, 2.70 - finger * 0.04);
                    xz(p, n, base, closedFan[int(finger)] * aLife.w);
                    // Primaries lag behind the elbow under air load instead of remaining one board.
                    float flex = (1.0 - aLife.w) * (joints.x - joints.y) * 0.22
                        + (1.0 - aLife.w) * aPose.x * sin(t * 7.3 - finger * 0.5) * 0.025;
                    yz(p, n, vec3(-0.1, 0.2, 2.8), flex);
                }
                if (part == 2 || part == 11)
                {
                    xz(p, n, elbow, 2.65 * aLife.w);
                    yz(p, n, elbow, joints.y * (1.0 - aLife.w));
                }
                xz(p, n, shoulder, -1.3 * aLife.w);
                yz(p, n, shoulder, joints.x * (1.0 - aLife.w) + aLife.w * 1.1);
                p.z *= side; n.z *= side;
            }
            else if (part == 3)
            {
                vec3 neck = vec3(0.70, 0.27, 0.0);
                // Short purposeful jabs and a spring-delayed gaze; counterturn stabilizes the head.
                xy(p, n, neck, -peck * 0.78 - aPose.y * 0.25 * (1.0 - ground));
                xz(p, n, neck, aLife.y * (1.0 - peck));
            }
            else if (part == 6)
            {
                vec3 root = vec3(-0.75, 0.08, 0.0);
                xy(p, n, root, aLife.z + aLife.w * 0.20);
                xz(p, n, root, -aState.x * 0.25);
            }
            if (part == 4 || part == 5 || part == 7 || part == 8 || part == 9 || part == 10)
            {
                float side = (part == 4 || part == 7 || part == 9) ? 1.0 : -1.0;
                vec3 hip = vec3(0.1, -0.30, side * 0.24);
                vec3 knee = vec3(-0.08, -0.64, side * 0.24);
                vec3 ankle = vec3(0.14, -1.02, side * 0.24);
                vec3 newHip = hip + vec3(0.0, aLife.x, 0.0);
                vec3 target = side > 0.0 ? aLeftFoot : aRightFoot;
                float upper = length(knee - hip), lower = length(ankle - knee);
                vec3 to = target - newHip;
                float distance = clamp(length(to), abs(upper - lower) + 0.02, upper + lower - 0.01);
                vec3 direction = normalize(to);
                vec3 bend = normalize(vec3(1.0, 0.0, 0.0) - direction * direction.x);
                float along = (upper * upper - lower * lower + distance * distance) / (2.0 * distance);
                vec3 newKnee = newHip + direction * along - bend * sqrt(max(upper * upper - along * along, 0.0));
                vec3 newAnkle = newHip + direction * distance;
                if (part == 4 || part == 5) bone(p, n, hip, knee, newHip, newKnee);
                else if (part == 7 || part == 8) bone(p, n, knee, ankle, newKnee, newAnkle);
                else
                {
                    p += newAnkle - ankle;
                    xy(p, n, newAnkle, (1.0 - ground) * 0.65);
                }
            }
            else
            {
                // The torso settles over the planted feet, absorbing contact and the leg push.
                xy(p, n, vec3(0.1, -0.30, 0.0), -peck * 0.42);
                p.y += aLife.x;
                yz(p, n, vec3(0.1, -0.30, 0.0), ground * aPose.z * cos(aMotion.x) * 0.025);
            }
            float pitch = aPose.y * (1.0 - ground);
            xy(p, n, vec3(0.0), pitch);
            yz(p, n, vec3(0.0), aState.x * smoothstep(2.0, 6.0, aMotion.z));
            float c = cos(aInstance.w), s = sin(aInstance.w);
            p *= aState.y;
            vWorldPos = aInstance.xyz + vec3(c * p.x - s * p.z, p.y, s * p.x + c * p.z);
            vNormal = normalize(vec3(c * n.x - s * n.z, n.y, s * n.x + c * n.z));
            vColor = aColor; vEmissive = aEmissive;
            gl_Position = uViewProj * vec4(vWorldPos, 1.0);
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
        Attribute(9, 4, instanceStride, 15);
        Attribute(10, 4, instanceStride, 19);
        Attribute(11, 3, instanceStride, 23);
        Attribute(12, 3, instanceStride, 26);
        gl.VertexAttribDivisor(5, 1);
        gl.VertexAttribDivisor(6, 1);
        gl.VertexAttribDivisor(7, 1);
        gl.VertexAttribDivisor(8, 1);
        gl.VertexAttribDivisor(9, 1);
        gl.VertexAttribDivisor(10, 1);
        gl.VertexAttribDivisor(11, 1);
        gl.VertexAttribDivisor(12, 1);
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
            _scratch.Add(e.Wings.X); _scratch.Add(e.Wings.Y); _scratch.Add(e.Wings.Z); _scratch.Add(e.Wings.W);
            _scratch.Add(e.Life.X); _scratch.Add(e.Life.Y); _scratch.Add(e.Life.Z); _scratch.Add(e.Life.W);
            _scratch.Add(e.LeftFoot.X); _scratch.Add(e.LeftFoot.Y); _scratch.Add(e.LeftFoot.Z);
            _scratch.Add(e.RightFoot.X); _scratch.Add(e.RightFoot.Y); _scratch.Add(e.RightFoot.Z);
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
        var brown = new Vector3(0.20f, 0.135f, 0.085f);
        var light = new Vector3(0.31f, 0.225f, 0.14f);
        var dark = new Vector3(0.09f, 0.065f, 0.055f);
        var white = new Vector3(0.82f, 0.81f, 0.73f);
        var gray = new Vector3(0.53f, 0.54f, 0.51f);
        var gold = new Vector3(0.90f, 0.56f, 0.10f);
        var claw = new Vector3(0.12f, 0.095f, 0.06f);
        static Vector3 V(float x, float y, float z = 0) => new(x, y, z);

        // Hexagonal rings make substantial, irregular facets rather than a flat paper diamond.
        void Hull((float X, float Y, float Width, float Height)[] sections, Vector3 color, float part)
        {
            Vector3 At(int ring, int face)
            {
                var r = sections[ring]; float a = face * MathF.Tau / 6f;
                return V(r.X, r.Y + MathF.Cos(a) * r.Height, MathF.Sin(a) * r.Width);
            }
            for (int r = 0; r < sections.Length - 1; r++)
            for (int f = 0; f < 6; f++)
            {
                var inside = V((sections[r].X + sections[r + 1].X) * 0.5f,
                    (sections[r].Y + sections[r + 1].Y) * 0.5f);
                Vector3 a = At(r, f), b = At(r + 1, f), c = At(r + 1, (f + 1) % 6), d = At(r, (f + 1) % 6);
                var tint = color * (0.82f + ((f + r * 3) % 4) * 0.075f);
                Tri(m, a, b, c, inside, tint, 0, part);
                Tri(m, a, c, d, inside, tint * 1.06f, 0, part);
            }
            foreach (int r in (ReadOnlySpan<int>)[0, sections.Length - 1])
            for (int f = 0; f < 6; f++)
                Tri(m, V(sections[r].X, sections[r].Y), At(r, f), At(r, (f + 1) % 6),
                    V(sections[r].X + (r == 0 ? 0.1f : -0.1f), sections[r].Y), color, 0, part);
        }
        Hull([(-1.0f, 0.0f, 0.18f, 0.22f), (-0.50f, 0.02f, 0.37f, 0.36f),
            (0.20f, 0.06f, 0.48f, 0.52f), (0.60f, 0.12f, 0.40f, 0.43f), (0.82f, 0.28f, 0.23f, 0.28f)], brown, Body);
        Hull([(0.70f, 0.30f, 0.24f, 0.27f), (1.10f, 0.43f, 0.30f, 0.30f),
            (1.42f, 0.37f, 0.22f, 0.20f), (1.48f, 0.31f, 0.13f, 0.12f)], white, Head);

        // The white-headed, hooked-beak silhouette of the user's reference.
        Slab(m, [V(1.42f, 0.40f, -0.105f), V(1.83f, 0.28f, -0.07f), V(1.72f, -0.06f, -0.04f),
            V(1.61f, 0.18f, -0.07f), V(1.43f, 0.18f, -0.10f)], V(0, 0, 0.16f), gold, gold * 0.75f, 0, Head);
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
        {
            var eye = new Vector3(0.015f, 0.012f, 0.01f);
            Vector3 a = V(1.16f, 0.54f, 0.26f * s), b = V(1.29f, 0.55f, 0.235f * s), c = V(1.27f, 0.48f, 0.25f * s);
            Tri(m, a, b, c, V(1.2f, 0.4f), eye, 0, Head);
            // A pale brow gives a severe expression without luminous lamps for eyes.
            Slab(m, [V(1.10f, 0.61f, 0.245f * s), V(1.34f, 0.56f, 0.22f * s), V(1.31f, 0.63f, 0.21f * s)],
                V(0, 0.025f, 0.02f * s), gray, white, 0, Head);
        }

        // A convex panel with a raised crease. All triangles belong to one rigid wing segment.
        void Panel(Vector3[] face, Vector3 ridge, Vector3 color, float part)
        {
            Vector3 through = V(0, -0.07f), inside = ridge + through;
            for (int j = 0; j < face.Length; j++)
            {
                var a = face[j]; var b = face[(j + 1) % face.Length];
                Tri(m, a, b, ridge, inside, color * (j % 2 == 0 ? 1f : 0.78f), 0, part);
                Tri(m, a + through, b + through, ridge + through * 2f, ridge, color * 0.68f, 0, part);
                Tri(m, a, b, b + through, inside, dark, 0, part);
                Tri(m, a, b + through, a + through, inside, dark, 0, part);
            }
        }
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
        {
            Vector3 W(float x, float y, float z) => V(x, y, z * s);
            Panel([W(0.60f, WingY, Shoulder), W(0.60f, 0.24f, 1.3f), W(0.15f, 0.22f, Elbow),
                W(-0.70f, 0.10f, 1.82f), W(-0.80f, 0.04f, 0.60f)], W(0.10f, 0.36f, 1.15f), light, InnerWing);
            Panel([W(0.15f, 0.22f, Elbow), W(0.20f, 0.22f, 2.45f), W(-0.18f, 0.22f, 2.95f),
                W(-0.90f, 0.12f, 3.0f), W(-0.70f, 0.10f, 1.82f)], W(-0.15f, 0.32f, 2.35f), brown, OuterWing);
            // Four broad primaries: separated tips and different brown facets, not a sawtooth sheet.
            for (int k = 0; k < 4; k++)
            {
                float x = 0.04f - k * 0.25f, z = 2.70f - k * 0.04f;
                float tipX = -0.45f - k * 0.39f, tipZ = 4.25f - k * 0.24f;
                Panel([W(x + 0.19f, 0.20f, z), W(tipX, 0.16f, tipZ), W(x - 0.20f, 0.14f, z)],
                    W((x + tipX) * 0.5f, 0.23f, (z + tipZ) * 0.5f), k % 2 == 0 ? brown : dark * 1.5f, Primaries + k * 0.05f);
            }
        }
        // Short pale fan, with a dark root; its separate pieces keep their volume on both sides.
        for (int k = -2; k <= 2; k++)
        {
            float z = k * 0.18f;
            Slab(m, [V(-0.75f, 0.04f, z * 0.4f - 0.12f), V(-1.72f, -0.06f, z - 0.15f),
                V(-1.94f, -0.06f, z + 0.08f), V(-0.75f, 0.04f, z * 0.4f + 0.12f)],
                V(0, 0.065f), k % 2 == 0 ? white : gray, gray * 0.7f, 0, Tail);
        }

        // Thick faceted bone segments and four individually hooked toes per foot.
        void Tube(Vector3 from, Vector3 to, float radius, float endRadius, Vector3 color, float part)
        {
            var axis = Vector3.Normalize(to - from);
            var u = Vector3.Normalize(Vector3.Cross(axis, Vector3.UnitZ)); var v = Vector3.Cross(axis, u);
            var inside = (from + to) * 0.5f;
            for (int j = 0; j < 4; j++)
            {
                float a = j * MathF.PI / 2f, b = (j + 1) * MathF.PI / 2f;
                var da = u * MathF.Cos(a) + v * MathF.Sin(a); var db = u * MathF.Cos(b) + v * MathF.Sin(b);
                Vector3 p = from + da * radius, q = from + db * radius, r = to + db * endRadius, t = to + da * endRadius;
                Tri(m, p, q, r, inside, color, 0, part); Tri(m, p, r, t, inside, color * 0.85f, 0, part);
                Tri(m, from, q, p, inside, color, 0, part); Tri(m, to, t, r, inside, color, 0, part);
            }
        }
        foreach (float s in (ReadOnlySpan<float>)[1f, -1f])
        {
            float z = s * 0.24f;
            float thigh = s > 0 ? LeftLeg : RightLeg, shin = s > 0 ? LeftShin : RightShin, foot = s > 0 ? LeftFoot : RightFoot;
            Tube(V(0.1f, -0.30f, z), V(-0.08f, -0.64f, z), 0.105f, 0.07f, brown, thigh);
            Tube(V(-0.08f, -0.64f, z), V(0.14f, -1.02f, z), 0.060f, 0.040f, gold, shin);
            for (int toe = -1; toe <= 1; toe++)
            {
                float offset = toe * 0.085f;
                Vector3 a = V(0.14f, -1.02f, z), b = V(0.29f, -1.04f, z + offset), c = V(0.42f, -1.08f, z + offset * 1.4f), d = V(0.44f, -1.15f, z + offset * 1.5f);
                Tube(a, b, 0.038f, 0.03f, gold, foot); Tube(b, c, 0.03f, 0.022f, gold, foot);
                Tube(c, d, 0.024f, 0.003f, claw, foot);
            }
            Tube(V(0.14f, -1.02f, z), V(-0.05f, -1.08f, z), 0.03f, 0.021f, gold, foot);
            Tube(V(-0.05f, -1.08f, z), V(-0.11f, -1.15f, z), 0.023f, 0.002f, claw, foot);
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
        _shader.Dispose();
        _shadowShader.Dispose();
        _gl.DeleteBuffer(_meshVbo);
        _gl.DeleteBuffer(_instanceVbo);
        _gl.DeleteVertexArray(_vao);
    }
}
