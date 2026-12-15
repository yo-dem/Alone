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
    /// <summary>How the pieces are finished (<see cref="Build"/>).</summary>
    public enum Finish { Plain, Weathered, WeatheredFar }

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
        // (One layer a number, up to the last: the numbers of the pictures taken out are left empty, Stone.)
        var stones = Enum.GetValues<Stone>();
        int layers = (int)stones.Max() + 1;
        var data = new byte[size * size * 4 * layers];
        // (Each picture painted on a worker of its own: one after another they held up the start for half a second.)
        Parallel.ForEach(stones, stone =>
        {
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
        });
        _texture = gl.GenTexture();
        gl.ActiveTexture(TextureUnit.Texture0 + Unit);
        gl.BindTexture(TextureTarget.Texture2DArray, _texture);
        fixed (byte* p = data)
            gl.TexImage3D(TextureTarget.Texture2DArray, 0, InternalFormat.Rgba8, size, size, (uint)layers, 0, PixelFormat.Rgba, PixelType.UnsignedByte, p);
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
    /// <param name="finish">Plain; weathered (the tower near: blocks with rounded edges, everything cut and bent a little, <see cref="Weather"/>); or weathered for the distance (plain blocks, cut coarse and bent by the same field, so the change from one to the other hardly shows).</param>
    /// <param name="below">Nothing wholly lower than this is drawn (the walls' feet in the ground).</param>
    public void Build(IEnumerable<Piece> pieces, Finish finish = Finish.Plain, float below = float.NegativeInfinity) => Set(Vertices(pieces, finish, below));

    /// <summary>A mesh made elsewhere (<see cref="Vertices"/>, on a worker thread: the towers of the world) taken in.</summary>
    public void Set(float[] vertices)
    {
        if (_vao != 0)
        {
            _gl.DeleteBuffer(_vbo);
            _gl.DeleteVertexArray(_vao);
            _vao = 0;
        }
        _count = vertices.Length / Floats;
        _built = vertices;
        if (_count == 0) return;
        _vao = _gl.GenVertexArray();
        _vbo = _gl.GenBuffer();
        BuildGl();
    }

    // (The grid of what covers what, finer than the colliders' 4 m: a wall of a thousand stones was asked of hundreds of boxes a point, and
    // La Torre's hamlet took some two seconds a mesh to cut, 15 December 2026.)
    private const float CoverCell = 1f;
    /// <summary>The mesh of <see cref="Build"/> without drawing anything (13 floats a point, three points a triangle): the checks count it.</summary>
    public static float[] Vertices(IEnumerable<Piece> pieces, Finish finish = Finish.Plain, float below = float.NegativeInfinity, bool swell = true)
    {
        bool soft = finish == Finish.Weathered;
        var m = new Mesh { Soft = soft, Below = below };
        if (soft)
        {
            // (What stands where: an edge with more of the walling beyond it is not rounded, and a
            // stretch of face inside other walling is not drawn. Walls and blocks only: what leans
            // or lies askew is too roughly boxed to tell.)
            var cover = new Structures(CoverCell);
            cover.Add(pieces.Where(p => p.Kind is PieceKind.Box or PieceKind.ArchWall or PieceKind.RoundWall).Select(p => p with { Solid = true }));
            m.Covered = cover.Inside;
        }
        var list = pieces as IReadOnlyList<Piece> ?? pieces.ToList();
        var swells = swell ? Swells(list) : new float[list.Count];
        for (int i = 0; i < list.Count; i++) Add(m, Swollen(list[i], swells[i]));
        if (finish != Finish.Plain) Weather(m.Vertices, soft ? LongestEdge : FarEdge, below);
        return [.. m.Vertices];
    }

    // No two pieces' faces on one plane (3 November 2026: a house's band across its upper threshold flickered in stripes, "fa in modo che
    // non possano mai capitare glitch con superfici che si alternano o si compenetrano"; a stone laid flush on a wall, a board on a board: the
    // depth cannot tell which is in front, its step some 0.5 mm at 20 m): every piece is drawn swollen by steps of SwellStep, by its size
    // first (its longest side: 2 m or more, 0 to 5 steps; half a metre or more, 6 to 11; less, 12 to 17: the smaller always in front of the
    // bigger), then, within its size's range, by the least of SwellTries values a tenth of a millimetre apart that stands SwellApart off
    // the swell of every touching piece of its size, and, for a block, leaves each of its faces as far off the like face of every touching
    // block (taken in the list's order). At most 8.5 mm: unseen. (Their colliders and what covers what are the pieces as made.)
    private const float SwellStep = 0.0005f;
    private const int SwellColours = 6;
    /// <summary>How much each piece is swollen when drawn (the checks mesh them one by one as drawn).</summary>
    public static float[] Swells(IReadOnlyList<Piece> pieces)
    {
        var swell = new float[pieces.Count];
        var tiers = new int[pieces.Count];
        var bounds = new (Vector3 Min, Vector3 Max)[pieces.Count];
        var grid = new Dictionary<(int, int, int), List<int>>();
        var faces = new SwellFace[]?[pieces.Count];
        var seen = new int[pieces.Count]; // (the piece last found near each, plus one)
        var near = new List<int>();
        var spans = new List<(int J, float Low, float High)>();
        static int Cell(float v) => (int)MathF.Floor(v);
        for (int i = 0; i < pieces.Count; i++)
        {
            var p = pieces[i];
            (Vector3 size, Vector3 min, Vector3 max) = p.Kind switch
            {
                PieceKind.Box => (p.B - p.A, p.A, p.B),
                PieceKind.Tilted or PieceKind.Leaning => (p.B * 2f, p.A - new Vector3(p.B.Length()), p.A + new Vector3(p.B.Length())),
                PieceKind.Drum => (new Vector3(p.B.X, 2f * MathF.Max(p.R0, p.R1), 0f), p.A - new Vector3(p.B.X + MathF.Max(p.R0, p.R1)), p.A + new Vector3(p.B.X + MathF.Max(p.R0, p.R1))),
                _ => (Vector3.Zero, Vector3.Zero, Vector3.Zero),
            };
            if (size == Vector3.Zero) { tiers[i] = -1; continue; }
            float longest = MathF.Max(size.X, MathF.Max(size.Y, size.Z));
            tiers[i] = longest >= 2f ? 0 : longest >= 0.5f ? 1 : 2;
            bounds[i] = (min - new Vector3(0.01f), max + new Vector3(0.01f));
            faces[i] = Faces(p);
            near.Clear();
            var (lo, hi) = bounds[i];
            for (int x = Cell(lo.X); x <= Cell(hi.X); x++)
            for (int y = Cell(lo.Y); y <= Cell(hi.Y); y++)
            for (int z = Cell(lo.Z); z <= Cell(hi.Z); z++)
            {
                if (!grid.TryGetValue((x, y, z), out var cell)) grid[(x, y, z)] = cell = [];
                foreach (int j in cell)
                {
                    var (jl, jh) = bounds[j];
                    if (jl.X <= hi.X && jh.X >= lo.X && jl.Y <= hi.Y && jh.Y >= lo.Y && jl.Z <= hi.Z && jh.Z >= lo.Z && seen[j] != i + 1) { seen[j] = i + 1; near.Add(j); }
                }
                cell.Add(i);
            }
            // (A stone 2 mm off a board came flush with it, swollen 2 mm less: so the faces themselves. For each touching piece, its faces all
            // but parallel to one of this one's and overlapping it: how far this one's lies before the other's, from corner to corner, before
            // swelling (a tilted stone's face lies at a slant: a span). Swollen by s against its s', the span moves by s - s'; it must keep
            // SwellApart clear of naught, neither crossing nor flush. Pieces without faces, drums, keep SwellApart off the swell of their size.
            // Failing all, the value leaving most.)
            spans.Clear();
            var mine = faces[i];
            foreach (int j in near)
            {
                var theirs = faces[j];
                if (mine is null || theirs is null) { if (tiers[j] == tiers[i]) spans.Add((j, 0f, 0f)); continue; }
                foreach (var f in mine)
                foreach (var g in theirs)
                {
                    if (Vector3.Dot(f.N, g.N) < SwellParallel || !Overlap(f, g)) continue;
                    float low = float.MaxValue, high = float.MinValue;
                    foreach (var c in f.Corners) { float d = Vector3.Dot(c - g.Corners[0], g.N); (low, high) = (MathF.Min(low, d), MathF.Max(high, d)); }
                    foreach (var c in g.Corners) { float d = -Vector3.Dot(c - f.Corners[0], f.N); (low, high) = (MathF.Min(low, d), MathF.Max(high, d)); }
                    spans.Add((j, low, high));
                }
            }
            float best = 0f, bestGap = -1f;
            for (int t = 0; t < SwellTries; t++)
            {
                float s = SwellStep * SwellColours * tiers[i] + 0.0001f * t, gap = float.MaxValue;
                foreach (var (j, low, high) in spans)
                {
                    float shift = s - swell[j], l = low + shift, h = high + shift;
                    gap = MathF.Min(gap, l > 0f ? l : h < 0f ? -h : 0f);
                }
                if (gap > bestGap) (best, bestGap) = (s, gap);
                if (gap >= SwellApart) break;
            }
            swell[i] = best;
        }
        return swell;
    }
    private const float SwellApart = 0.0009f, SwellParallel = 0.99985f; // (within a degree)
    private const int SwellTries = 26; // (0 to 2.5 mm over its size's least)

    private readonly record struct SwellFace(Vector3 N, Vector3[] Corners, Vector3 Min, Vector3 Max);
    // A block's six faces, or a leaning or tilted one's, as made; null for what has none to speak of.
    private static SwellFace[]? Faces(in Piece p)
    {
        Vector3 middle, half;
        Matrix4x4 turn;
        switch (p.Kind)
        {
            case PieceKind.Box: (middle, half, turn) = ((p.A + p.B) / 2f, (p.B - p.A) / 2f, Matrix4x4.Identity); break;
            case PieceKind.Tilted or PieceKind.Leaning: (middle, half, turn) = (p.A, p.B, p.Turn); break;
            default: return null;
        }
        Span<Vector3> axes = [Vector3.TransformNormal(Vector3.UnitX, turn), Vector3.TransformNormal(Vector3.UnitY, turn), Vector3.TransformNormal(Vector3.UnitZ, turn)];
        Span<float> halves = [half.X, half.Y, half.Z];
        var faces = new SwellFace[6];
        for (int k = 0; k < 3; k++)
        for (int side = 0; side < 2; side++)
        {
            int a = (k + 1) % 3, b = (k + 2) % 3;
            var n = axes[k] * (side == 0 ? -1f : 1f);
            var c = middle + n * halves[k];
            var corners = new[] { c - axes[a] * halves[a] - axes[b] * halves[b], c + axes[a] * halves[a] - axes[b] * halves[b], c + axes[a] * halves[a] + axes[b] * halves[b], c - axes[a] * halves[a] + axes[b] * halves[b] };
            Vector3 min = corners[0], max = corners[0];
            foreach (var q in corners) (min, max) = (Vector3.Min(min, q), Vector3.Max(max, q));
            faces[k * 2 + side] = new(n, corners, min, max);
        }
        return faces;
    }
    // Whether two faces all but parallel may come to overlap: their boxes within 2 cm of each other every way (swollen, two pieces a
    // millimetre apart overlap: 3 November 2026, two blocks side by side came together face to face at their feet).
    private static bool Overlap(in SwellFace f, in SwellFace g)
    {
        for (int axis = 0; axis < 3; axis++)
        {
            float lo = MathF.Max(Get(f.Min, axis), Get(g.Min, axis)), hi = MathF.Min(Get(f.Max, axis), Get(g.Max, axis));
            if (hi - lo < -0.02f) return false; // (two centimetres apart, swollen they may meet)
        }
        return true;
    }
    private static float Get(Vector3 v, int axis) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;
    /// <summary>A piece swollen by <paramref name="d"/> all round.</summary>
    public static Piece Swollen(in Piece piece, float d)
    {
        if (d <= 0f) return piece;
        return piece.Kind switch
        {
            PieceKind.Box => piece with { A = piece.A - new Vector3(d), B = piece.B + new Vector3(d) },
            PieceKind.Tilted or PieceKind.Leaning => piece with { B = piece.B + new Vector3(d) },
            _ => piece with { R0 = piece.R0 + d, R1 = piece.R1 + d },
        };
    }

    private void BuildGl()
    {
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
        public bool Soft;
        public float Below = float.NegativeInfinity;
        public Func<Vector3, bool> Covered = _ => false;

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
        public static Vector2 Planar(Vector3 p, Vector3 n, float scale)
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
            case PieceKind.Box when m.Soft: SoftBox(m, (piece.A + piece.B) / 2f, Matrix4x4.Identity, (piece.B - piece.A) / 2f, piece.Side, piece.Top, piece.Side with { Tint = piece.Side.Tint * 0.8f }); break;
            case PieceKind.Tilted or PieceKind.Leaning when m.Soft: SoftBox(m, piece.A, piece.Turn, piece.B, piece.Side, piece.Side, piece.Side); break;
            case PieceKind.Box: Box(m, piece); break;
            case PieceKind.Drum: Drum(m, piece); break;
            case PieceKind.ArchWall or PieceKind.RoundWall: Opening(m, piece); break;
            case PieceKind.Ring or PieceKind.HalfRing: Ring(m, piece); break;
            case PieceKind.Tilted or PieceKind.Leaning: Tilted(m, piece); break;
            case PieceKind.Ridge: Ridge(m, piece); break;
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
        Vector2 Toward(Vector2 p)
        {
            var toward = new Vector2(p.X >= 0f ? -shift : shift, 0f) - p;
            return toward.LengthSquared() > 1e-8f ? Vector2.Normalize(toward) : -Vector2.UnitY;
        }
        Vector3 Inward(Vector2 p) => right * Toward(p).X + up * Toward(p).Y;
        float bevel = m.Soft ? MathF.Min(0.08f, MathF.Min(0.35f * radius, 0.3f * thick)) : 0f;

        for (int i = 0; i + 1 < angles.Count; i++)
        {
            float a0 = angles[i], a1 = angles[i + 1];
            if (a1 - a0 < 1e-5f) continue;
            Vector2 d0 = new(MathF.Cos(a0), MathF.Sin(a0)), d1 = new(MathF.Cos(a1), MathF.Sin(a1));
            float r0 = round ? radius : piece.ArchReach(a0), r1 = round ? radius : piece.ArchReach(a1);
            Vector2 i0 = d0 * r0, i1 = d1 * r1, o0 = Edge(a0), o1 = Edge(a1);
            // The inside of the opening looks toward the middle of its arc (of a pointed arch, the
            // other side's: each half is drawn from a centre on the far side of the middle).
            Vector3 n0 = Inward(i0), n1 = Inward(i1);
            float u0 = a0 * r0 / s.Scale, u1 = a1 * r1 / s.Scale, w = 2 * thick / s.Scale;
            if (bevel > 0f)
            {
                // Weathered: the edges between the faces and the inside of the opening rounded off
                // (the faces start `bevel` back from the opening, a strip turns from one to the other).
                Vector2 f0 = i0 - Toward(i0) * bevel, f1 = i1 - Toward(i1) * bevel;
                Vector3 In(Vector2 p, float side) => At(p, side) - depth * (side * bevel);
                foreach (int side in (ReadOnlySpan<int>)[-1, 1])
                {
                    m.Quad(At(f0, side), At(f1, side), At(o1, side), At(o0, side), depth * side, s);
                    m.Smooth(At(f0, side), At(f1, side), In(i1, side), In(i0, side), depth * side, depth * side, n1, n0,
                        new Vector2(u0, side < 0 ? 0f : w), new Vector2(u1, side < 0 ? 0f : w), new Vector2(u1, side < 0 ? bevel / s.Scale : w - bevel / s.Scale), new Vector2(u0, side < 0 ? bevel / s.Scale : w - bevel / s.Scale), s);
                }
                m.Smooth(In(i0, -1), In(i1, -1), In(i1, 1), In(i0, 1), n0, n1, n1, n0, new Vector2(u0, bevel / s.Scale), new Vector2(u1, bevel / s.Scale), new Vector2(u1, w - bevel / s.Scale), new Vector2(u0, w - bevel / s.Scale), s with { Tint = s.Tint * 0.9f });
                continue;
            }
            foreach (int side in (ReadOnlySpan<int>)[-1, 1])
                m.Quad(At(i0, side), At(i1, side), At(o1, side), At(o0, side), depth * side, s);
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

    // A stretch of ruined wall with a wandering top (Piece.RidgeTop): cut across every quarter metre,
    // each cut the wall's section: up the near face, over the top and down the far one; weathered,
    // the top's two edges rounded and the far end drawn in by as much, so it ends rounded off too.
    private static void Ridge(Mesh m, Piece piece)
    {
        Vector3 way = Piece.Way(piece.Axis), across = new(-way.Z, 0f, way.X), up = Vector3.UnitY;
        float length = piece.B.X, half = piece.B.Z / 2f;
        float r = m.Soft ? MathF.Min(Rounding, 0.4f * half) : 0f;
        const int Arc = 3; // (steps round each rounded edge)
        // The section at `along`: points (across, up from the foot) and their normals, from the near face's foot round to the far one's.
        List<(Vector2 P, Vector2 N)> Section(float along)
        {
            float inset = MathF.Max(0f, along - (length - r)); // (drawn in toward the far end)
            float top = piece.RidgeTop(along) - inset, w = half - inset;
            var points = new List<(Vector2, Vector2)> { (new(-w, 0f), -Vector2.UnitX) };
            if (r > 0f)
                for (int i = 0; i <= Arc; i++)
                {
                    float a = MathF.PI - i * MathF.PI / 2f / Arc;
                    var n = new Vector2(MathF.Cos(a), MathF.Sin(a));
                    points.Add((new Vector2(-w + r, top - r) + n * r, n));
                }
            else { points.Add((new(-w, top), -Vector2.UnitX)); points.Add((new(-w, top), Vector2.UnitY)); }
            if (r > 0f)
                for (int i = 0; i <= Arc; i++)
                {
                    float a = MathF.PI / 2f - i * MathF.PI / 2f / Arc;
                    var n = new Vector2(MathF.Cos(a), MathF.Sin(a));
                    points.Add((new Vector2(w - r, top - r) + n * r, n));
                }
            else { points.Add((new(w, top), Vector2.UnitY)); points.Add((new(w, top), Vector2.UnitX)); }
            points.Add((new(w, 0f), Vector2.UnitX));
            return points;
        }
        Vector3 World(float along, Vector2 p) => piece.A + way * along + across * p.X + up * p.Y;
        Vector3 Normal(Vector2 n) => Vector3.Normalize(across * n.X + up * n.Y);
        int steps = Math.Max(1, (int)MathF.Ceiling(length / 0.25f));
        var last = Section(0f);
        for (int s = 1; s <= steps; s++)
        {
            float a0 = length * (s - 1) / steps, a1 = length * s / steps;
            var next = Section(a1);
            for (int i = 0; i + 1 < last.Count; i++)
            {
                var (p0, n0) = last[i]; var (p1, n1) = last[i + 1]; var (q1, m1) = next[i + 1]; var (q0, m0) = next[i];
                if (Vector2.DistanceSquared(p0, p1) < 1e-8f) continue;
                var face = n0 + n1;
                var surface = face.Y > 0.9f * face.Length() ? piece.Top : piece.Side;
                Vector3 w00 = World(a0, p0), w01 = World(a0, p1), w11 = World(a1, q1), w10 = World(a1, q0);
                var flat = Normal(face);
                m.Smooth(w00, w01, w11, w10, Normal(n0), Normal(n1), Normal(m1), Normal(m0),
                    Mesh.Planar(w00, flat, surface.Scale), Mesh.Planar(w01, flat, surface.Scale), Mesh.Planar(w11, flat, surface.Scale), Mesh.Planar(w10, flat, surface.Scale), surface);
            }
            last = next;
        }
        // The two ends.
        foreach (var (along, outward) in (ReadOnlySpan<(float, Vector3)>)[(0f, -way), (length, way)])
        {
            var section = Section(along);
            var centre = World(along, new Vector2(0f, section.Max(p => p.P.Y) / 2f));
            for (int i = 0; i + 1 < section.Count; i++)
                m.Flat(centre, World(along, section[i].P), World(along, section[i + 1].P), outward, piece.Side);
        }
    }

    // ---- Weathered (the tower, 26 October 2026: "esistono spigoli vivi in ogni dove. Nulla deve
    // essere perfettamente dritto mai. Nessuno spigolo, nessun angolo. nessuno scalino") ----------

    private const float Rounding = 0.12f; // the most a block's edges are rounded by (less on thin ones)
    // How fine faces are cut, so the bending shows: near, at most GridStep between cuts (closer in the
    // rounded bands) and LongestEdge for any edge; for the distance, FarEdge. (0.35 and 0.5 m at first:
    // 181k triangles; the bending's finer reach went with them.)
    private const float GridStep = 0.8f, LongestEdge = 1.2f, FarEdge = 2.5f;
    private const float BendFar = 0.05f, BendNear = 0.02f; // the bending's reach: over some 2 m, and over some 1.3 m
    private const float BendUp = 0.5f; // (less up and down: floors and ledges stay where one stands on them)

    // A block (its middle, turned by `turn`, `half` its half sizes) with every edge and corner rounded:
    // each face cut in a grid, a point of it pulled onto the rounded block (toward the inner block
    // `Rounding` smaller, at that distance), its normal pointing away from there. The pictures stay
    // where they would lie on the flat face.
    private static void SoftBox(Mesh m, Vector3 middle, Matrix4x4 turn, Vector3 half, Surface side, Surface top, Surface bottom)
    {
        Vector3 ax = Vector3.TransformNormal(Vector3.UnitX, turn), ay = Vector3.TransformNormal(Vector3.UnitY, turn), az = Vector3.TransformNormal(Vector3.UnitZ, turn);
        float r = MathF.Min(Rounding, 0.45f * MathF.Min(half.X, MathF.Min(half.Y, half.Z)));
        // (A thin piece, a strap or a stud, stays a plain block: its rounding would not show, and it
        // cost as many triangles as a wall.)
        if (r < 0.015f)
        {
            Vector3 x = Vector3.TransformNormal(Vector3.UnitX, turn) * half.X, y = Vector3.TransformNormal(Vector3.UnitY, turn) * half.Y, z = Vector3.TransformNormal(Vector3.UnitZ, turn) * half.Z;
            foreach (var (n, u, v, s) in (ReadOnlySpan<(Vector3, Vector3, Vector3, Surface)>)[(x, y, z, side), (-x, y, z, side), (y, x, z, top), (-y, x, z, bottom), (z, x, y, side), (-z, x, y, side)])
                m.Quad(middle + n - u - v, middle + n + u - v, middle + n + u + v, middle + n - u + v, n, s);
            return;
        }
        bool fine = r >= 0.05f; // (a band cut in two only where the rounding is wide enough to show it)
        var inner = half - new Vector3(r);
        Vector3 Out(Vector3 l) => ax * l.X + ay * l.Y + az * l.Z;
        static float Get(Vector3 v, int k) => k == 0 ? v.X : k == 1 ? v.Y : v.Z;
        static Vector3 Set(Vector3 v, int k, float value) => k == 0 ? v with { X = value } : k == 1 ? v with { Y = value } : v with { Z = value };
        // Where to cut along an axis: closer in the rounded bands (an arc of 45° each side), evenly between.
        // Between, at whole steps of the world along that axis (`at`, the middle's place along it):
        // two faces side by side are cut at the same heights along the edge they share, so the
        // bending moves both alike and no crack opens between them (cut evenly each on its own, they
        // parted by a centimetre or two).
        List<float> Cuts(float h, float i, float at)
        {
            var cuts = new List<float> { -h };
            if (fine) cuts.Add(-i - 0.4f * r);
            cuts.Add(-i);
            for (int k = (int)MathF.Ceiling((at - i) / GridStep); k * GridStep - at < i - 0.05f; k++)
                if (k * GridStep - at > -i + 0.05f) cuts.Add(k * GridStep - at);
            cuts.Add(i);
            if (fine) cuts.Add(i + 0.4f * r);
            cuts.Add(h);
            return cuts;
        }
        // Whether the walling goes on past the block toward `i` from the point `l` of its surface (then
        // it is not rounded that way). Probed just past the face, where the point is: an edge of the
        // block it lies on is probed a hair either side of it, so a lower block's top does not round
        // off against a taller one beside it, leaving a dark notch down the joint (the ruined wall).
        bool Beyond(Vector3 l, int i)
        {
            var probe = Set(l, i, MathF.Sign(Get(l, i)) * (Get(half, i) + 0.05f));
            int j0 = (i + 1) % 3, j1 = (i + 2) % 3;
            bool edge0 = MathF.Abs(Get(l, j0)) >= Get(half, j0) - 1e-4f, edge1 = MathF.Abs(Get(l, j1)) >= Get(half, j1) - 1e-4f;
            foreach (float s0 in edge0 ? (ReadOnlySpan<float>)[-0.01f, 0.01f] : [0f])
            foreach (float s1 in edge1 ? (ReadOnlySpan<float>)[-0.01f, 0.01f] : [0f])
            {
                var p = Set(Set(probe, j0, Get(probe, j0) + MathF.Sign(Get(l, j0)) * s0), j1, Get(probe, j1) + MathF.Sign(Get(l, j1)) * s1);
                if (m.Covered(middle + Out(p))) return true;
            }
            return false;
        }
        // Which ways a point in the rounded bands is held flat (as Point decides).
        int Held(Vector3 l)
        {
            int key = 0;
            for (int i = 0; i < 3; i++)
                if (MathF.Abs(Get(l, i)) > Get(inner, i) + 1e-6f && Beyond(l, i)) key |= 1 << i;
            return key;
        }
        // Cut also where, along a face's edges, the walling beyond begins or ends (the top of a lower
        // block beside a taller one): there the rounding starts sharp, not gradually from the cut
        // before, which drew the taller block's corner back from the lower one and left a light line
        // down the joint. (Both faces meeting at an edge find the same places along it.)
        void Turns(List<float> cuts, int k, float sign, int along, int across)
        {
            float h = Get(half, along);
            foreach (float e in (ReadOnlySpan<float>)[-1f, 1f])
            {
                int last = -1;
                for (float t = -h; t <= h + 1e-4f; t += 0.05f)
                {
                    int key = Held(Set(Set(Set(default, k, sign * Get(half, k)), across, e * Get(half, across)), along, MathF.Min(t, h)));
                    if (last >= 0 && key != last) { cuts.Add(t - 0.045f); cuts.Add(t - 0.005f); }
                    last = key;
                }
            }
            cuts.RemoveAll(c => c < -h || c > h);
            cuts.Sort();
            for (int i = cuts.Count - 1; i > 0; i--)
                if (cuts[i] - cuts[i - 1] < 0.003f) cuts.RemoveAt(i);
        }
        for (int k = 0; k < 3; k++)
        foreach (float sign in (ReadOnlySpan<float>)[-1f, 1f])
        {
            int a = (k + 1) % 3, b = (k + 2) % 3;
            var s = k == 1 ? (sign > 0 ? top : bottom) : side;
            var faceNormal = Vector3.Normalize(Out(Set(default, k, sign)));
            Vector3 axisA = Out(Set(default, a, 1f)), axisB = Out(Set(default, b, 1f));
            List<float> us = Cuts(Get(half, a), Get(inner, a), Vector3.Dot(middle, axisA)), vs = Cuts(Get(half, b), Get(inner, b), Vector3.Dot(middle, axisB));
            // (Only up the upright edges: the joints between blocks of differing heights side by side;
            // along every axis the cuts more than doubled the triangles.)
            if (a == 1 && turn.IsIdentity) Turns(us, k, sign, a, b);
            if (b == 1 && turn.IsIdentity) Turns(vs, k, sign, b, a);
            (Vector3 P, Vector3 N, Vector2 Uv) Point(float u, float v)
            {
                var l = Set(Set(Set(default, k, sign * Get(half, k)), a, u), b, v);
                // Not rounded toward a side the walling goes on past (two blocks side by side make
                // one face, not a groove between two rounded edges).
                var limit = inner;
                for (int i = 0; i < 3; i++)
                {
                    float li = Get(l, i);
                    if (MathF.Abs(li) <= Get(inner, i) + 1e-6f) continue;
                    if (Beyond(l, i)) limit = Set(limit, i, Get(half, i));
                }
                var q = Vector3.Clamp(l, -limit, limit);
                var d = l - q;
                float len = d.Length();
                var p = len > 1e-6f ? q + d / len * r : l;
                var n = len > 1e-6f ? Vector3.Normalize(Out(d)) : faceNormal;
                return (middle + Out(p), n, Mesh.Planar(middle + Out(l), faceNormal, s.Scale));
            }
            for (int i = 0; i + 1 < us.Count; i++)
            for (int j = 0; j + 1 < vs.Count; j++)
            {
                if (us[i + 1] - us[i] < 1e-5f || vs[j + 1] - vs[j] < 1e-5f) continue;
                // (A stretch of face inside other walling is never seen.)
                // (Its middle and its four corners: a stretch only partly inside would leave a hole.)
                bool Inside(float u, float v) => m.Covered(middle + Out(Set(Set(Set(default, k, sign * Get(half, k)), a, u), b, v)) + faceNormal * 0.04f);
                float um = (us[i] + us[i + 1]) / 2f, vm = (vs[j] + vs[j + 1]) / 2f;
                if (Inside(um, vm) && Inside(us[i], vs[j]) && Inside(us[i + 1], vs[j]) && Inside(us[i + 1], vs[j + 1]) && Inside(us[i], vs[j + 1])) continue;
                // (Nor one wholly in the ground.)
                float Height(float u, float v) => (middle + Out(Set(Set(Set(default, k, sign * Get(half, k)), a, u), b, v))).Y;
                if (MathF.Max(MathF.Max(Height(us[i], vs[j]), Height(us[i + 1], vs[j])), MathF.Max(Height(us[i + 1], vs[j + 1]), Height(us[i], vs[j + 1]))) < m.Below) continue;
                var (p0, p1, p2, p3) = (Point(us[i], vs[j]), Point(us[i + 1], vs[j]), Point(us[i + 1], vs[j + 1]), Point(us[i], vs[j + 1]));
                m.Smooth(p0.P, p1.P, p2.P, p3.P, p0.N, p1.N, p2.N, p3.N, p0.Uv, p1.Uv, p2.Uv, p3.Uv, s);
            }
        }
    }

    // Everything cut until no edge is longer than LongestEdge, then every point moved by a slow,
    // smooth field of the world's position (two reaches of value noise): walls bulge, edges and
    // courses wander, nothing runs straight. One field for all, so pieces that touch stay touching.
    // (An edge is cut or not by its own length alone, so the triangles either side of it agree.)
    private static void Weather(List<float> vertices, float longest, float below)
    {
        var cut = new List<float>(vertices.Count * 2);
        var stack = new Stack<float[]>();
        for (int t = 0; t + 3 * Floats <= vertices.Count; t += 3 * Floats)
        {
            // (A triangle wholly in the ground is left out.)
            if (MathF.Max(vertices[t + 1], MathF.Max(vertices[t + Floats + 1], vertices[t + 2 * Floats + 1])) < below) continue;
            stack.Push(vertices.GetRange(t, 3 * Floats).ToArray());
            while (stack.Count > 0)
            {
                var tri = stack.Pop();
                Vector3 P(int i) => new(tri[i * Floats], tri[i * Floats + 1], tri[i * Floats + 2]);
                bool l01 = Vector3.Distance(P(0), P(1)) > longest, l12 = Vector3.Distance(P(1), P(2)) > longest, l20 = Vector3.Distance(P(2), P(0)) > longest;
                if (!l01 && !l12 && !l20) { cut.AddRange(tri); continue; }
                float[] V(int i) => tri[(i * Floats)..((i + 1) * Floats)];
                static float[] Mid(float[] a, float[] b) { var m = new float[Floats]; for (int i = 0; i < Floats; i++) m[i] = (a[i] + b[i]) / 2f; return m; }
                static float[] Tri(float[] a, float[] b, float[] c) => [.. a, .. b, .. c];
                float[] a0 = V(0), a1 = V(1), a2 = V(2);
                // (Turned so the cut edges come first: one, two or all three.)
                int longs = (l01 ? 1 : 0) + (l12 ? 1 : 0) + (l20 ? 1 : 0);
                if (longs == 1)
                {
                    if (l12) (a0, a1, a2) = (a1, a2, a0);
                    else if (l20) (a0, a1, a2) = (a2, a0, a1);
                    var m01 = Mid(a0, a1);
                    stack.Push(Tri(a0, m01, a2)); stack.Push(Tri(m01, a1, a2));
                }
                else if (longs == 2)
                {
                    // (The short edge last: a0→a1 and a1→a2 long.)
                    if (!l01) (a0, a1, a2) = (a1, a2, a0);
                    else if (!l12) (a0, a1, a2) = (a2, a0, a1);
                    var m01 = Mid(a0, a1); var m12 = Mid(a1, a2);
                    stack.Push(Tri(m01, a1, m12)); stack.Push(Tri(a0, m01, m12)); stack.Push(Tri(a0, m12, a2));
                }
                else
                {
                    var m01 = Mid(a0, a1); var m12 = Mid(a1, a2); var m20 = Mid(a2, a0);
                    stack.Push(Tri(a0, m01, m20)); stack.Push(Tri(m01, a1, m12)); stack.Push(Tri(m20, m12, a2)); stack.Push(Tri(m01, m12, m20));
                }
            }
        }
        for (int i = 0; i < cut.Count; i += Floats)
        {
            var p = Bent(new Vector3(cut[i], cut[i + 1], cut[i + 2]));
            (cut[i], cut[i + 1], cut[i + 2]) = (p.X, p.Y, p.Z);
        }
        vertices.Clear();
        vertices.AddRange(cut);
    }

    /// <summary>Where the walls' bending puts a point of the world (what hangs on them goes with them: <see cref="PropRenderer"/>).</summary>
    public static Vector3 Bent(Vector3 p) => p + new Vector3(Bend(p, 0), Bend(p, 1) * BendUp, Bend(p, 2));

    // One axis of the bending field at p, in metres.
    // (Slow up and down, some 8 m: two blocks side by side, cut at different heights along the edge
    // they share, are bent alike along it; with the field as quick upright as across, a lower block's
    // corner and the straight edge of the taller one beside it parted by centimetres, cracks to the sky
    // down the ruined wall.)
    private static float Bend(Vector3 p, int axis) =>
        BendFar * (2f * Noise(p / new Vector3(2f, 8f, 2f), 801 + axis) - 1f) + BendNear * (2f * Noise(p / new Vector3(1.3f, 8f, 1.3f), 811 + axis) - 1f);

    // Smooth value noise in three dimensions, 0..1.
    private static float Noise(Vector3 p, int seed)
    {
        int x0 = (int)MathF.Floor(p.X), y0 = (int)MathF.Floor(p.Y), z0 = (int)MathF.Floor(p.Z);
        float tx = p.X - x0, ty = p.Y - y0, tz = p.Z - z0;
        tx *= tx * (3f - 2f * tx); ty *= ty * (3f - 2f * ty); tz *= tz * (3f - 2f * tz);
        float H(int i, int j, int k)
        {
            unchecked
            {
                uint h = (uint)((x0 + i) * 374761393 + (y0 + j) * 668265263 + (z0 + k) * 2147483647 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }
        float Row(int j, int k) => float.Lerp(H(0, j, k), H(1, j, k), tx);
        return float.Lerp(float.Lerp(Row(0, 0), Row(1, 0), ty), float.Lerp(Row(0, 1), Row(1, 1), ty), tz);
    }

    public void Dispose()
    {
        if (_texture != 0) _gl.DeleteTexture(_texture);
        if (_vao == 0) return;
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
    }
}
