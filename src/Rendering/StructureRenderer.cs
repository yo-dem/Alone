using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// Draws authored architecture pieces: one mesh, built once from its
/// <see cref="Piece"/>s, in the blocks' vertex layout and with the block shader (so it is lit,
/// shadowed, snowed on and veiled by the distance like everything else), its pictures
/// (<see cref="StonePictures"/>) the layers of a texture of its own on <see cref="Unit"/>. Level
/// and upright faces take the picture by where they are in the world (so courses run on from one
/// piece to the next); round ones wrap it. Curved faces are shaded smooth, the rest flat. Tall
/// pieces darken a little toward their foot.
/// </summary>
public sealed unsafe class StructureRenderer : IDisposable
{
    public const int Unit = 13; // (12 is the blocks' pictures: BlockAtlas.Unit)
    /// <summary>How many metres the pictures' height (their alpha, StonePictures) stands for, from a joint's bottom to a stone's crown.</summary>
    public const float Relief = 0.08f;
    private const int Floats = 13;
    private const int Sides = 20; // of a drum

    private readonly GL _gl;
    private readonly uint _texture;
    private uint _vao, _vbo;
    private int _count;
    private Vector3 _min, _max;

    private float[] _built = []; // (the mesh as built, which Place turns: a door on its hinges)

    /// <param name="pictures">Whether it uploads the stone pictures (one that draws with another's, bound by it, does not).</param>
    public StructureRenderer(GL gl, bool pictures = true)
    {
        _gl = gl;
        if (!pictures) return;
        const int size = StonePictures.Size;
        var stones = Enum.GetValues<Stone>();
        var data = new byte[size * size * 4 * stones.Length];
        foreach (var stone in stones)
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            var (color, emissive) = StonePictures.Texel(stone, x, y);
            int i = (((int)stone * size + y) * size + x) * 4;
            data[i] = Byte(color.X);
            data[i + 1] = Byte(color.Y);
            data[i + 2] = Byte(color.Z);
            data[i + 3] = Byte(emissive);
        }
        _texture = gl.GenTexture();
        gl.ActiveTexture(TextureUnit.Texture0 + Unit);
        gl.BindTexture(TextureTarget.Texture2DArray, _texture);
        fixed (byte* p = data)
            gl.TexImage3D(TextureTarget.Texture2DArray, 0, InternalFormat.Rgba8, size, size, (uint)stones.Length, 0, PixelFormat.Rgba, PixelType.UnsignedByte, p);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapS, (int)TextureWrapMode.Repeat);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapT, (int)TextureWrapMode.Repeat);
        gl.GenerateMipmap(TextureTarget.Texture2DArray);
        gl.ActiveTexture(TextureUnit.Texture0);
    }

    private static byte Byte(float value) => (byte)Math.Clamp(MathF.Round(value * 255f), 0f, 255f);

    /// <summary>Binds the stone pictures to their unit (the block shader's <c>uBlockAtlas</c> is then pointed at it).</summary>
    public void Bind()
    {
        _gl.ActiveTexture(TextureUnit.Texture0 + Unit);
        _gl.BindTexture(TextureTarget.Texture2DArray, _texture);
        _gl.ActiveTexture(TextureUnit.Texture0);
    }

    /// <summary>Builds the mesh of a world's architecture (replacing the last world's).</summary>
    public void Build(IEnumerable<Piece> pieces)
    {
        var m = new Mesh();
        foreach (var piece in pieces) Add(m, piece);
        if (_vao != 0)
        {
            _gl.DeleteBuffer(_vbo);
            _gl.DeleteVertexArray(_vao);
            _vao = 0;
        }
        _count = m.Vertices.Count / Floats;
        _built = [.. m.Vertices];
        if (_count == 0) return;
        _vao = _gl.GenVertexArray();
        _vbo = _gl.GenBuffer();
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        Upload(_built);
        uint stride = Floats * sizeof(float);
        ReadOnlySpan<(uint Index, int Size, int Offset)> layout = [(0, 3, 0), (1, 3, 3), (2, 3, 6), (3, 1, 9), (4, 3, 10)];
        foreach (var (index, size, offset) in layout)
        {
            _gl.VertexAttribPointer(index, size, VertexAttribPointerType.Float, false, stride, (void*)(offset * sizeof(float)));
            _gl.EnableVertexAttribArray(index);
        }
        _gl.BindVertexArray(0);
    }

    // (The array buffer bound.)
    private void Upload(float[] data)
    {
        (_min, _max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        for (int i = 0; i < data.Length; i += Floats)
        {
            var p = new Vector3(data[i], data[i + 1], data[i + 2]);
            (_min, _max) = (Vector3.Min(_min, p), Vector3.Max(_max, p));
        }
        fixed (float* p = data)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(data.Length * sizeof(float)), p, BufferUsageARB.DynamicDraw);
    }

    /// <summary>
    /// The mesh as built moved by <paramref name="transform"/> (a door turned on its hinges): its
    /// points and normals, the pictures staying where they were on it.
    /// </summary>
    public void Place(Matrix4x4 transform)
    {
        if (_count == 0) return;
        var moved = (float[])_built.Clone();
        for (int i = 0; i < moved.Length; i += Floats)
        {
            var p = Vector3.Transform(new Vector3(moved[i], moved[i + 1], moved[i + 2]), transform);
            var n = Vector3.Normalize(Vector3.TransformNormal(new Vector3(moved[i + 3], moved[i + 4], moved[i + 5]), transform));
            (moved[i], moved[i + 1], moved[i + 2], moved[i + 3], moved[i + 4], moved[i + 5]) = (p.X, p.Y, p.Z, n.X, n.Y, n.Z);
        }
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        Upload(moved);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, 0);
    }

    /// <summary>How many triangles the architecture is drawn with.</summary>
    public int Triangles => _count / 3;

    /// <summary>Draws it, unless it is wholly outside <paramref name="view"/> (the camera's, or the light's for the shadow map).</summary>
    public void Draw(Frustum? view = null)
    {
        if (_count == 0 || (view is { } frustum && frustum.Outside(_min, _max))) return;
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)_count);
    }

    // ---- The pieces' shapes ------------------------------------------------------------------

    private sealed class Mesh
    {
        public readonly List<float> Vertices = new();

        public void Vertex(Vector3 p, Vector3 normal, float tint, Vector2 uv, Stone stone)
        {
            Vertices.Add(p.X); Vertices.Add(p.Y); Vertices.Add(p.Z);
            Vertices.Add(normal.X); Vertices.Add(normal.Y); Vertices.Add(normal.Z);
            Vertices.Add(tint); Vertices.Add(tint); Vertices.Add(tint);
            Vertices.Add(0f);
            Vertices.Add(uv.X); Vertices.Add(uv.Y); Vertices.Add((float)stone);
        }

        /// <summary>A flat face looking toward <paramref name="outward"/>, the picture laid on it by where it is in the world.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Surface s, Func<Vector3, float>? shade = null)
        {
            Flat(a, b, c, outward, s, shade);
            Flat(a, c, d, outward, s, shade);
        }

        public void Flat(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Surface s, Func<Vector3, float>? shade = null)
        {
            var normal = Vector3.Cross(b - a, c - a);
            if (normal.LengthSquared() < 1e-12f) return;
            if (Vector3.Dot(normal, outward) < 0) ((b, c), normal) = ((c, b), -normal);
            normal = Vector3.Normalize(normal);
            foreach (var p in (ReadOnlySpan<Vector3>)[a, b, c])
                Vertex(p, normal, s.Tint * (shade?.Invoke(p) ?? 1f), Planar(p, normal, s.Scale), s.Stone);
        }

        /// <summary>A face of a curved surface: each corner with its own normal and its place in the picture.</summary>
        public void Smooth(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd, Vector2 ta, Vector2 tb, Vector2 tc, Vector2 td, Surface s)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), na + nb + nc) < 0) ((b, nb, tb), (d, nd, td)) = ((d, nd, td), (b, nb, tb));
            Vertex(a, na, s.Tint, ta, s.Stone); Vertex(b, nb, s.Tint, tb, s.Stone); Vertex(c, nc, s.Tint, tc, s.Stone);
            Vertex(a, na, s.Tint, ta, s.Stone); Vertex(c, nc, s.Tint, tc, s.Stone); Vertex(d, nd, s.Tint, td, s.Stone);
        }

        // Where a point of a flat face is in its picture: by the two world axes the face lies along.
        private static Vector2 Planar(Vector3 p, Vector3 n, float scale)
        {
            float ax = MathF.Abs(n.X), ay = MathF.Abs(n.Y), az = MathF.Abs(n.Z);
            var uv = ay >= ax && ay >= az ? new Vector2(p.X, p.Z) : ax >= az ? new Vector2(p.Z, p.Y) : new Vector2(p.X, p.Y);
            return uv / scale;
        }
    }

    private static void Add(Mesh m, in Piece piece)
    {
        switch (piece.Kind)
        {
            case PieceKind.Box: Box(m, piece); break;
            case PieceKind.Drum: Drum(m, piece); break;
            case PieceKind.ArchWall or PieceKind.RoundWall: Opening(m, piece); break;
            case PieceKind.Ring or PieceKind.HalfRing: Ring(m, piece); break;
            case PieceKind.Tilted or PieceKind.Leaning: Tilted(m, piece); break;
        }
    }

    private static void Box(Mesh m, in Piece piece)
    {
        Vector3 min = piece.A, max = piece.B;
        // A tall piece is a little darker toward its foot, as walls are.
        float height = max.Y - min.Y, low = min.Y;
        Func<Vector3, float>? shade = height >= 4f ? p => p.Y <= low + 0.01f ? 0.84f : 1f : null;
        Vector3 C(int x, int y, int z) => new(x == 0 ? min.X : max.X, y == 0 ? min.Y : max.Y, z == 0 ? min.Z : max.Z);
        m.Quad(C(1, 0, 0), C(1, 1, 0), C(1, 1, 1), C(1, 0, 1), Vector3.UnitX, piece.Side, shade);
        m.Quad(C(0, 0, 0), C(0, 1, 0), C(0, 1, 1), C(0, 0, 1), -Vector3.UnitX, piece.Side, shade);
        m.Quad(C(0, 0, 1), C(1, 0, 1), C(1, 1, 1), C(0, 1, 1), Vector3.UnitZ, piece.Side, shade);
        m.Quad(C(0, 0, 0), C(1, 0, 0), C(1, 1, 0), C(0, 1, 0), -Vector3.UnitZ, piece.Side, shade);
        m.Quad(C(0, 1, 0), C(1, 1, 0), C(1, 1, 1), C(0, 1, 1), Vector3.UnitY, piece.Top);
        m.Quad(C(0, 0, 0), C(1, 0, 0), C(1, 0, 1), C(0, 0, 1), -Vector3.UnitY, piece.Side with { Tint = piece.Side.Tint * 0.8f });
    }

    private static void Drum(Mesh m, in Piece piece)
    {
        var along = piece.Axis == 0 ? Vector3.UnitX : piece.Axis == 1 ? Vector3.UnitY : Vector3.UnitZ;
        var (e1, e2) = piece.Axis == 1 ? (Vector3.UnitX, Vector3.UnitZ) : piece.Axis == 0 ? (Vector3.UnitY, Vector3.UnitZ) : (Vector3.UnitX, Vector3.UnitY);
        float length = piece.B.X, r0 = piece.R0, r1 = piece.R1;
        // (A lying drum rests on its side: its base is given where it touches the ground.)
        var from = piece.Axis == 1 ? piece.A : piece.A + Vector3.UnitY * MathF.Max(r0, r1);
        var to = from + along * length;
        var s = piece.Side;
        // The picture goes a whole number of times round (a fluted shaft: three, twenty-four flutes).
        float turns = s.Stone == Stone.Fluted ? 3f : MathF.Max(1f, MathF.Round(MathF.Tau * MathF.Max(r0, r1) / s.Scale));
        float v0 = Vector3.Dot(from, along) / s.Scale, v1 = v0 + length / s.Scale;
        for (int i = 0; i < Sides; i++)
        {
            float a0 = i * MathF.Tau / Sides, a1 = (i + 1) * MathF.Tau / Sides;
            Vector3 n0 = e1 * MathF.Cos(a0) + e2 * MathF.Sin(a0), n1 = e1 * MathF.Cos(a1) + e2 * MathF.Sin(a1);
            float u0 = i * turns / Sides, u1 = (i + 1) * turns / Sides;
            m.Smooth(from + n0 * r0, from + n1 * r0, to + n1 * r1, to + n0 * r1, n0, n1, n1, n0,
                new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1), s);
            if (r1 > 0.01f) m.Flat(to, to + n0 * r1, to + n1 * r1, along, piece.Top);
            if (piece.Axis != 1 && r0 > 0.01f) m.Flat(from, from + n0 * r0, from + n1 * r0, -along, piece.Top);
        }
    }

    // A stretch of wall round an opening: the two faces, cut in slices from the opening's edge out
    // to the wall's, the curved inside of the opening, and the wall's top, bottom and ends.
    private static void Opening(Mesh m, in Piece piece)
    {
        bool round = piece.Kind == PieceKind.RoundWall;
        Vector3 right = piece.Axis == 2 ? Vector3.UnitX : Vector3.UnitZ, depth = piece.Axis == 2 ? Vector3.UnitZ : Vector3.UnitX, up = Vector3.UnitY;
        float half = piece.B.X / 2, thick = piece.B.Z / 2, radius = piece.R0;
        float low = round ? -piece.B.Y / 2 : 0f, high = round ? piece.B.Y / 2 : piece.B.Y;
        var s = piece.Side;
        var center = piece.A;

        // The angles to cut at: evenly round the opening, and through the wall's corners.
        float sweep = round ? MathF.Tau : MathF.PI;
        var angles = new List<float>();
        int cuts = round ? 40 : 24;
        for (int i = 0; i <= cuts; i++) angles.Add(i * sweep / cuts);
        float corner = MathF.Atan2(high, half);
        angles.Add(corner);
        angles.Add(MathF.PI - corner);
        if (round)
        {
            float under = MathF.Atan2(-low, half);
            angles.Add(MathF.PI + under);
            angles.Add(MathF.Tau - under);
        }
        angles.Sort();

        // Where the ray at an angle leaves the wall.
        Vector2 Edge(float a)
        {
            float c = MathF.Cos(a), sn = MathF.Sin(a);
            float t = MathF.Abs(c) > 1e-5f ? half / MathF.Abs(c) : float.MaxValue;
            if (sn > 1e-5f) t = MathF.Min(t, high / sn);
            else if (sn < -1e-5f) t = MathF.Min(t, low / sn);
            return new Vector2(c, sn) * t;
        }
        Vector3 At(Vector2 p, float side) => center + right * p.X + up * p.Y + depth * (side * thick);
        float shift = round ? 0f : MathF.Max(piece.R1, radius) - radius;
        Vector3 Inward(Vector2 p)
        {
            var toward = new Vector2(p.X >= 0f ? -shift : shift, 0f) - p;
            toward = toward.LengthSquared() > 1e-8f ? Vector2.Normalize(toward) : -Vector2.UnitY;
            return right * toward.X + up * toward.Y;
        }

        for (int i = 0; i + 1 < angles.Count; i++)
        {
            float a0 = angles[i], a1 = angles[i + 1];
            if (a1 - a0 < 1e-5f) continue;
            Vector2 d0 = new(MathF.Cos(a0), MathF.Sin(a0)), d1 = new(MathF.Cos(a1), MathF.Sin(a1));
            float r0 = round ? radius : piece.ArchReach(a0), r1 = round ? radius : piece.ArchReach(a1);
            Vector2 i0 = d0 * r0, i1 = d1 * r1, o0 = Edge(a0), o1 = Edge(a1);
            foreach (int side in (ReadOnlySpan<int>)[-1, 1])
                m.Quad(At(i0, side), At(i1, side), At(o1, side), At(o0, side), depth * side, s);
            // The inside of the opening looks toward the middle of its arc (of a pointed arch, the
            // other side's: each half is drawn from a centre on the far side of the middle).
            Vector3 n0 = Inward(i0), n1 = Inward(i1);
            float u0 = a0 * r0 / s.Scale, u1 = a1 * r1 / s.Scale, w = 2 * thick / s.Scale;
            m.Smooth(At(i0, -1), At(i1, -1), At(i1, 1), At(i0, 1), n0, n1, n1, n0, new Vector2(u0, 0), new Vector2(u1, 0), new Vector2(u1, w), new Vector2(u0, w), s with { Tint = s.Tint * 0.9f });
        }
        Vector3 P(float x, float y, float side) => center + right * x + up * y + depth * (side * thick);
        m.Quad(P(-half, high, -1), P(half, high, -1), P(half, high, 1), P(-half, high, 1), up, piece.Top);
        m.Quad(P(-half, low, -1), P(-half, high, -1), P(-half, high, 1), P(-half, low, 1), -right, s);
        m.Quad(P(half, low, -1), P(half, high, -1), P(half, high, 1), P(half, low, 1), right, s);
        if (round) m.Quad(P(-half, low, -1), P(half, low, -1), P(half, low, 1), P(-half, low, 1), -up, s);
        else
        {
            m.Quad(P(-half, low, -1), P(-radius, low, -1), P(-radius, low, 1), P(-half, low, 1), -up, s);
            m.Quad(P(radius, low, -1), P(half, low, -1), P(half, low, 1), P(radius, low, 1), -up, s);
        }
    }

    private static void Ring(Mesh m, in Piece piece)
    {
        bool whole = piece.Kind == PieceKind.Ring;
        Vector3 right = piece.Axis == 2 ? Vector3.UnitX : Vector3.UnitZ, depth = piece.Axis == 2 ? Vector3.UnitZ : Vector3.UnitX, up = Vector3.UnitY;
        float thick = piece.B.X / 2, inner = piece.R0, outer = piece.R1;
        var s = piece.Side;
        var center = piece.A;
        int cuts = whole ? 48 : 24;
        float sweep = whole ? MathF.Tau : MathF.PI;
        Vector3 At(float a, float r, float side) => center + (right * MathF.Cos(a) + up * MathF.Sin(a)) * r + depth * (side * thick);
        for (int i = 0; i < cuts; i++)
        {
            float a0 = i * sweep / cuts, a1 = (i + 1) * sweep / cuts;
            foreach (int side in (ReadOnlySpan<int>)[-1, 1])
            {
                if (inner > 0.01f) m.Quad(At(a0, inner, side), At(a1, inner, side), At(a1, outer, side), At(a0, outer, side), depth * side, s);
                else m.Flat(At(a0, 0, side), At(a0, outer, side), At(a1, outer, side), depth * side, s);
            }
            Vector3 n0 = right * MathF.Cos(a0) + up * MathF.Sin(a0), n1 = right * MathF.Cos(a1) + up * MathF.Sin(a1);
            float w = 2 * thick / s.Scale;
            m.Smooth(At(a0, outer, -1), At(a1, outer, -1), At(a1, outer, 1), At(a0, outer, 1), n0, n1, n1, n0,
                new Vector2(a0 * outer / s.Scale, 0), new Vector2(a1 * outer / s.Scale, 0), new Vector2(a1 * outer / s.Scale, w), new Vector2(a0 * outer / s.Scale, w), s);
            if (inner > 0.01f)
                m.Smooth(At(a0, inner, -1), At(a1, inner, -1), At(a1, inner, 1), At(a0, inner, 1), -n0, -n1, -n1, -n0,
                    new Vector2(a0 * inner / s.Scale, 0), new Vector2(a1 * inner / s.Scale, 0), new Vector2(a1 * inner / s.Scale, w), new Vector2(a0 * inner / s.Scale, w), s with { Tint = s.Tint * 0.9f });
        }
        if (whole) return;
        // A half ring's two feet.
        foreach (float a in (ReadOnlySpan<float>)[0f, MathF.PI])
            m.Quad(At(a, inner, -1), At(a, outer, -1), At(a, outer, 1), At(a, inner, 1), -up, s);
    }

    private static void Tilted(Mesh m, in Piece piece)
    {
        var turn = piece.Turn;
        Vector3 x = Vector3.TransformNormal(Vector3.UnitX, turn) * piece.B.X, y = Vector3.TransformNormal(Vector3.UnitY, turn) * piece.B.Y,
            z = Vector3.TransformNormal(Vector3.UnitZ, turn) * piece.B.Z;
        foreach (var (n, u, v) in (ReadOnlySpan<(Vector3, Vector3, Vector3)>)[(x, y, z), (-x, y, z), (y, x, z), (-y, x, z), (z, x, y), (-z, x, y)])
        {
            var c = piece.A + n;
            m.Quad(c - u - v, c + u - v, c + u + v, c - u + v, n, piece.Side);
        }
    }

    public void Dispose()
    {
        if (_texture != 0) _gl.DeleteTexture(_texture);
        if (_vao == 0) return;
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
    }
}
