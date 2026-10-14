using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// Draws the blocks (into the shadow map too): one mesh per chunk of <see cref="Blocks.ChunkSize"/>²
/// columns, rebuilt only when a block in or next to it changes, with only the faces not covered by
/// a neighbour. A placed block's face is one square carrying its material's picture
/// (<see cref="BlockPatterns"/>, 16 texels to the metre, looked up by the block shader in
/// <see cref="BlockAtlas"/>); the shapes that are not whole cubes (<see cref="BlockForm"/>) are drawn
/// box by box with the part of the picture where each face lies in its cell, so a material looks
/// the same in every shape, and the sloping ones (wedges) as slopes.
/// The natural stone of the rock spires is the terrain's sandstone with its strata, in plain
/// colours: a 2×2 grid of squares a face (spires are big: this keeps their meshes light); a block
/// of a vein has a 4×4 grid, half its squares nuggets (<see cref="Vein"/>: cold pale glass, or
/// glowing violet crystal in violet-stained rock), and so has glowstone. Glass blocks go into a
/// second mesh per chunk, drawn in the see-through pass (<see cref="DrawGlass"/>, not into the
/// shadow map): a clear pane in each face within a slightly frosted, faintly glowing border, so a
/// wall of glass reads as panes; glass hides no face of the blocks behind it, and faces between
/// glass blocks are left out.
/// </summary>
public sealed unsafe class BlockRenderer : IDisposable
{
    private const int FloatsPerVertex = 10; // glass and the far spires: the object layout
    private const int BlockFloats = 13;     // the blocks: the same, then u, v and the picture's layer (−1: plain colour)
    private const int Grid = 4;        // squares per face side
    private const int NaturalGrid = 2; // the same for the rock of the spires

    private readonly GL _gl;
    // Each mesh with the box round it, to leave out those wholly out of view (Draw).
    private readonly Dictionary<(int X, int Z), (uint Vao, uint Vbo, int Count, Vector3 Min, Vector3 Max)> _chunks = new();
    private readonly Dictionary<(int X, int Z), (uint Vao, uint Vbo, int Count, Vector3 Min, Vector3 Max)> _glassChunks = new();

    public BlockRenderer(GL gl) => _gl = gl;

    /// <summary>Remeshes the chunks that changed.</summary>
    public void Update(Blocks blocks)
    {
        foreach (var chunk in blocks.TakeDirtyChunks())
        {
            var m = new BlockMesh();
            var glass = new MeshBuilder();
            foreach (var (p, resource) in blocks.InChunk(chunk))
            {
                var form = blocks.FormAt(p);
                if (blocks.IsNatural(p)) Block(m, p, blocks.VeinAt(p), (face, half) => !Covered(blocks, p, face, half, false), blocks.GlowstoneAt(p));
                else if (form.Shape != BlockShape.Cube) Shaped(m, glass, blocks, p, resource, form);
                else if (resource == Resource.Glass) GlassBlock(glass, blocks, p);
                else Cube(m, blocks, p, resource);
            }
            Store(_chunks, chunk, m.Vertices, BlockFloats);
            Store(_glassChunks, chunk, glass.Vertices, FloatsPerVertex);
        }
    }

    /// <summary>
    /// A chunk's mesh in the making, in the blocks' vertex layout: plain coloured triangles (the
    /// natural rock) and triangles carrying a material's picture.
    /// </summary>
    private sealed class BlockMesh
    {
        public readonly List<float> Vertices = new();

        private void Vertex(Vector3 p, Vector3 normal, Vector3 color, float emissive, Vector2 t, float layer)
        {
            Vertices.Add(p.X); Vertices.Add(p.Y); Vertices.Add(p.Z);
            Vertices.Add(normal.X); Vertices.Add(normal.Y); Vertices.Add(normal.Z);
            Vertices.Add(color.X); Vertices.Add(color.Y); Vertices.Add(color.Z);
            Vertices.Add(emissive);
            Vertices.Add(t.X); Vertices.Add(t.Y); Vertices.Add(layer);
        }

        public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 color, float emissive = 0f)
        {
            var normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            Vertex(a, normal, color, emissive, default, -1f);
            Vertex(b, normal, color, emissive, default, -1f);
            Vertex(c, normal, color, emissive, default, -1f);
        }

        public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector2 ta, Vector2 tb, Vector2 tc, int layer)
        {
            var normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            Vertex(a, normal, Vector3.One, 0f, ta, layer);
            Vertex(b, normal, Vector3.One, 0f, tb, layer);
            Vertex(c, normal, Vector3.One, 0f, tc, layer);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ta, Vector2 tb, Vector2 tc, Vector2 td, int layer)
        {
            Triangle(a, b, c, ta, tb, tc, layer);
            Triangle(a, c, d, ta, tc, td, layer);
        }
    }

    private void Store<TKey>(Dictionary<TKey, (uint Vao, uint Vbo, int Count, Vector3 Min, Vector3 Max)> chunks, TKey chunk, List<float> vertices, int floats) where TKey : notnull
    {
        if (!chunks.TryGetValue(chunk, out var buffers))
        {
            if (vertices.Count == 0) return;
            var (vao, vbo) = CreateBuffers(floats);
            buffers = (vao, vbo, 0, default, default);
        }
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        for (int i = 0; i < vertices.Count; i += floats)
        {
            var p = new Vector3(vertices[i], vertices[i + 1], vertices[i + 2]);
            (min, max) = (Vector3.Min(min, p), Vector3.Max(max, p));
        }
        chunks[chunk] = buffers with { Count = Upload(buffers.Vbo, vertices, floats), Min = min, Max = max };
    }

    /// <summary>The glass blocks, for the see-through pass (those in <paramref name="view"/>, if given).</summary>
    public void DrawGlass(Frustum? view = null) => Draw(_glassChunks.Values, view);

    /// <summary>The blocks; with <paramref name="view"/> (the camera's, or the light's for the shadow map), only the chunks in it.</summary>
    public void Draw(Frustum? view = null) => Draw(_chunks.Values, view);

    private void Draw(IEnumerable<(uint Vao, uint Vbo, int Count, Vector3 Min, Vector3 Max)> meshes, Frustum? view)
    {
        foreach (var (vao, _, count, min, max) in meshes)
        {
            if (count == 0 || (view is { } frustum && frustum.Outside(min, max))) continue;
            _gl.BindVertexArray(vao);
            _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)count);
        }
    }

    // A face is hidden when a block sits right against it or when it is buried. A side face is
    // judged by halves (a block is two steps tall and its neighbours may sit a step higher or lower):
    // a half is hidden by a block in the next column spanning it, or by that column's ground reaching
    // its top; otherwise faces a step apart would lie in one plane and flicker (z-fighting, seen
    // through glass). The top and bottom (half ignored) only by the block right above or below, the
    // bottom also by the ground. Glass hides only glass faces (a solid block's face shows through it).
    // Slabs and stairs hide only what they wholly cover (Blocks.SideFill, Blocks.Under).
    private static bool Covered(Blocks blocks, BlockPos p, int face, int half, bool glass)
    {
        bool Hides(Resource? r) => r is { } material && (glass || material != Resource.Glass);
        if (face == 2) return Hides(blocks.Above(p.X, p.Y + Blocks.Tall, p.Z));
        if (face == 3) return Hides(blocks.Under(p)) || blocks.GroundAt(p.X, p.Z) >= p.Bottom;
        var (dx, dz) = face switch { 0 => (1, 0), 1 => (-1, 0), 4 => (0, 1), _ => (0, -1) };
        int x = p.X + dx, z = p.Z + dz, y = p.Y + half; // the half spans steps y..y+1
        return Hides(blocks.SideFill(x, y, z, -dx, -dz)) || blocks.GroundAt(x, z) >= (y + 1) * Blocks.Step - 0.001f;
    }

    /// <summary>A whole block of a material: its visible faces, each one square of its picture (a side face half hidden, the other half).</summary>
    private static void Cube(BlockMesh m, Blocks blocks, BlockPos p, Resource resource)
    {
        var center = p.Center;
        const float half = Blocks.Size / 2;
        for (int f = 0; f < 6; f++)
        {
            bool lower = !Covered(blocks, p, f, 0, false), upper = !Covered(blocks, p, f, 1, false);
            if (!lower && !upper) continue;
            var (n, u, v) = Faces[f];
            float v0 = lower ? 0f : 0.5f, v1 = upper ? 1f : 0.5f; // (v is up on the sides)
            var corner = center + n * half - u * half - v * half;
            m.Quad(corner + v * v0, corner + u + v * v0, corner + u + v * v1, corner + v * v1,
                new Vector2(0, v0), new Vector2(1, v0), new Vector2(1, v1), new Vector2(0, v1), BlockPatterns.Layer(resource, f is 2 or 3));
        }
    }

    /// <summary>
    /// The visible faces of a block that is not a whole cube, box by box, each face with the part
    /// of the material's picture where it lies in its cell (the top of a stair turned so its rows
    /// run across the step: roofs of stairs keep their courses level); for glass, a pane within its
    /// rim on each face. A face on the cell's side, top or bottom is hidden by what wholly covers it
    /// there, like a whole block's. Wedges are drawn as slopes (<see cref="Sloped"/>).
    /// </summary>
    private static void Shaped(BlockMesh m, MeshBuilder glassMesh, Blocks blocks, BlockPos p, Resource resource, BlockForm form)
    {
        bool glass = resource == Resource.Glass;
        bool Hides(Resource? r) => r is { } material && (glass || material != Resource.Glass);
        if (!glass && form.Shape is BlockShape.Wedge or BlockShape.WedgeCorner)
        {
            Sloped(m, blocks, p, resource, form);
            return;
        }
        Span<Box> boxes = stackalloc Box[2];
        int count = form.Boxes(p, boxes);
        var cell = new Vector3(p.X + 0.5f, p.Bottom + 0.5f, p.Z + 0.5f);
        for (int b = 0; b < count; b++)
        {
            var box = boxes[b];
            Vector3 center = (box.Min + box.Max) / 2, extent = (box.Max - box.Min) / 2;
            float Half(Vector3 axis) => MathF.Abs(axis.X) * extent.X + MathF.Abs(axis.Y) * extent.Y + MathF.Abs(axis.Z) * extent.Z;
            int step = (int)MathF.Round(box.Min.Y / Blocks.Step), above = (int)MathF.Ceiling(box.Max.Y / Blocks.Step - 0.01f); // (a paving slab ends inside its step)
            for (int f = 0; f < 6; f++)
            {
                var (n, u, v) = Faces[f];
                bool hidden;
                if (f == 2) hidden = Hides(blocks.Above(p.X, above, p.Z));
                else if (f == 3) hidden = Hides(blocks.Under(p with { Y = step })) || blocks.GroundAt(p.X, p.Z) >= box.Min.Y;
                else
                {
                    // Only a face on the cell's side can be covered, and only if every step of it is.
                    int dx = (int)n.X, dz = (int)n.Z;
                    hidden = MathF.Abs(Vector3.Dot(center + n * Half(n) - cell, n) - 0.5f) < 0.01f;
                    for (int at = step; hidden && at < above; at++)
                        hidden = Hides(blocks.SideFill(p.X + dx, at, p.Z + dz, -dx, -dz))
                            || blocks.GroundAt(p.X + dx, p.Z + dz) >= (at + 1) * Blocks.Step - 0.001f;
                }
                if (hidden) continue;

                var corner = center + n * Half(n) - u * Half(u) - v * Half(v);
                float lengthU = 2 * Half(u), lengthV = 2 * Half(v);
                if (glass)
                {
                    ReadOnlySpan<float> cutsU = [0, GlassBorder, lengthU - GlassBorder, lengthU], cutsV = [0, GlassBorder, lengthV - GlassBorder, lengthV];
                    for (int j = 0; j < 3; j++)
                    for (int i = 0; i < 3; i++)
                    {
                        float glow = i == 1 && j == 1 ? 0f : GlassRim;
                        var ga = corner + u * cutsU[i] + v * cutsV[j];
                        var gc = corner + u * cutsU[i + 1] + v * cutsV[j + 1];
                        glassMesh.Triangle(ga, corner + u * cutsU[i + 1] + v * cutsV[j], gc, GlassTint, glow);
                        glassMesh.Triangle(ga, gc, corner + u * cutsU[i] + v * cutsV[j + 1], GlassTint, glow);
                    }
                    continue;
                }
                // Where the face lies in its cell, along its own axes.
                float u0 = Vector3.Dot(corner - cell, u) + 0.5f, v0 = Vector3.Dot(corner - cell, v) + 0.5f;
                bool turned = f == 2 && form.Shape == BlockShape.Stair;
                Vector2 T(float tu, float tv) => !turned ? new Vector2(tu, tv) : (form.Facing & 3) switch
                {
                    0 => new Vector2(tv, tu), 1 => new Vector2(tu, 1f - tv), 2 => new Vector2(tv, 1f - tu), _ => new Vector2(tu, tv),
                };
                m.Quad(corner, corner + u * lengthU, corner + u * lengthU + v * lengthV, corner + v * lengthV,
                    T(u0, v0), T(u0 + lengthU, v0), T(u0 + lengthU, v0 + lengthV), T(u0, v0 + lengthV), BlockPatterns.Layer(resource, f is 2 or 3));
            }
        }
    }

    /// <summary>
    /// A wedge (a slope rising a block in a block toward its facing: a roof's pitch) or a wedge
    /// corner (where two pitches meet at the corner of a hipped roof, rising toward its facing and
    /// the next): half a metre thick, measured upright, so from below it is a sloping soffit too.
    /// The slopes carry the picture with its rows running level across them. A wedge standing on
    /// a whole top (a wall, a gable's step, the course under the eaves) is closed underneath with
    /// that block's material, as if the wall went on up to the roof: a gable meets its tiles with
    /// no gap. The faces between two wedges side by side are left out. The shape is written rising
    /// toward +x (and +z) and turned.
    /// </summary>
    private static void Sloped(BlockMesh m, Blocks blocks, BlockPos p, Resource resource, BlockForm form)
    {
        bool Hides(Resource? r) => r is { } material && material != Resource.Glass;
        var origin = new Vector3(p.X, p.Bottom, p.Z);
        int turn = form.Facing & 3;
        Vector3 P(float x, float y, float z)
        {
            for (int i = 0; i < turn; i++) (x, z) = (1f - z, x);
            return origin + new Vector3(x, y, z);
        }
        static Vector2 T(float u, float v) => new(u, v);
        // Whether the upright back (the upper half of the side toward a facing) is against something that covers it.
        bool Covered(int facing)
        {
            var (dx, dz) = BlockForm.Toward(facing);
            return Hides(blocks.SideFill(p.X + dx, p.Y + 1, p.Z + dz, -dx, -dz));
        }
        int side = BlockPatterns.Layer(resource, false), top = BlockPatterns.Layer(resource, true);
        const float t = 0.5f; // how thick the slope is
        bool grounded = Hides(blocks.Under(p)) || blocks.GroundAt(p.X, p.Z) >= p.Bottom;
        if (form.Shape == BlockShape.Wedge)
        {
            // In section: (0,0) up to (1,1), down the back to (1,1−t), and the soffit back to (t,0);
            // under the soffit, the wall it stands on (if it stands on one) goes on up to it.
            var wall = blocks.Under(p);
            bool filled = Hides(wall);
            int fill = filled ? BlockPatterns.Layer(wall!.Value, false) : 0;
            // The wedge next along the roof, toward a facing: the same one, and whether it too is closed underneath.
            (bool Same, bool Filled) Next(int facing)
            {
                var (dx, dz) = BlockForm.Toward(facing);
                var q = new BlockPos(p.X + dx, p.Y, p.Z + dz);
                bool same = blocks.At(q) is { } r && r != Resource.Glass && blocks.FormAt(q) == form;
                return (same, same && Hides(blocks.Under(q)));
            }
            var (before, after) = (Next(turn + 3), Next(turn + 1)); // toward the shape's −z and +z
            m.Quad(P(0, 0, 0), P(0, 0, 1), P(1, 1, 1), P(1, 1, 0), T(0, 0), T(1, 0), T(1, 1), T(0, 1), top);
            if (!filled) m.Quad(P(t, 0, 0), P(1, 1 - t, 0), P(1, 1 - t, 1), P(t, 0, 1), T(0, t), T(0, 1), T(1, 1), T(1, t), top);
            if (!grounded) m.Quad(P(0, 0, 0), P(t, 0, 0), P(t, 0, 1), P(0, 0, 1), T(0, 0), T(t, 0), T(t, 1), T(0, 1), top);
            if (!Covered(turn)) m.Quad(P(1, 1 - t, 0), P(1, 1, 0), P(1, 1, 1), P(1, 1 - t, 1), T(0, 1 - t), T(0, 1), T(1, 1), T(1, 1 - t), side);
            if (!before.Same)
            {
                m.Triangle(P(0, 0, 0), P(1, 1, 0), P(1, 1 - t, 0), T(0, 0), T(1, 1), T(1, 1 - t), side);
                m.Triangle(P(0, 0, 0), P(1, 1 - t, 0), P(t, 0, 0), T(0, 0), T(1, 1 - t), T(t, 0), side);
            }
            if (!after.Same)
            {
                m.Triangle(P(0, 0, 1), P(t, 0, 1), P(1, 1 - t, 1), T(0, 0), T(t, 0), T(1, 1 - t), side);
                m.Triangle(P(0, 0, 1), P(1, 1 - t, 1), P(1, 1, 1), T(0, 0), T(1, 1 - t), T(1, 1), side);
            }
            if (!filled) return;
            if (!before.Filled) m.Triangle(P(t, 0, 0), P(1, 1 - t, 0), P(1, 0, 0), T(t, 0), T(1, 1 - t), T(1, 0), fill);
            if (!after.Filled) m.Triangle(P(t, 0, 1), P(1, 0, 1), P(1, 1 - t, 1), T(t, 0), T(1, 0), T(1, 1 - t), fill);
            var (bx, bz) = BlockForm.Toward(turn);
            if (!Hides(blocks.SideFill(p.X + bx, p.Y, p.Z + bz, -bx, -bz)))
                m.Quad(P(1, 0, 0), P(1, 1 - t, 0), P(1, 1 - t, 1), P(1, 0, 1), T(0, 0), T(0, 1 - t), T(1, 1 - t), T(1, 0), fill);
            return;
        }
        // The corner: the two slopes, their soffits, the flat rim under the low sides, the two upright ends.
        m.Triangle(P(0, 0, 0), P(0, 0, 1), P(1, 1, 1), T(0, 0), T(1, 0), T(1, 1), top);
        m.Triangle(P(0, 0, 0), P(1, 1, 1), P(1, 0, 0), T(0, 0), T(1, 1), T(1, 0), top);
        m.Triangle(P(t, 0, t), P(1, 1 - t, 1), P(t, 0, 1), T(t, t), T(1, 1), T(1, t), top);
        m.Triangle(P(t, 0, t), P(1, 0, t), P(1, 1 - t, 1), T(t, t), T(1, t), T(1, 1), top);
        if (!grounded)
        {
            m.Quad(P(0, 0, 0), P(t, 0, 0), P(t, 0, 1), P(0, 0, 1), T(0, 0), T(t, 0), T(t, 1), T(0, 1), top);
            m.Quad(P(t, 0, 0), P(1, 0, 0), P(1, 0, t), P(t, 0, t), T(t, 0), T(1, 0), T(1, t), T(t, t), top);
        }
        m.Triangle(P(1, 0, 0), P(1, 1, 1), P(1, 1 - t, 1), T(0, 0), T(1, 1), T(1, 1 - t), side);
        m.Triangle(P(1, 0, 0), P(1, 1 - t, 1), P(1, 0, t), T(0, 0), T(1, 1 - t), T(t, 0), side);
        m.Triangle(P(0, 0, 1), P(t, 0, 1), P(1, 1 - t, 1), T(0, 0), T(t, 0), T(1, 1 - t), side);
        m.Triangle(P(0, 0, 1), P(1, 1 - t, 1), P(1, 1, 1), T(0, 0), T(1, 1 - t), T(1, 1), side);
    }

    // A face is shown if any part of it is.
    private static bool Covered(Blocks blocks, BlockPos p, int face, bool glass) =>
        Covered(blocks, p, face, 0, glass) && Covered(blocks, p, face, 1, glass);

    private static readonly Vector3 GlassTint = new(0.82f, 0.93f, 1.0f);
    private const float GlassBorder = 0.07f; // the frosted rim round each pane
    private const float GlassRim = 0.22f;    // and how much it glows

    /// <summary>
    /// A glass block's visible faces: a clear pane within a frosted, faintly glowing rim. Where the
    /// face goes on flush into the same face of a neighbouring glass block, that side has no rim, so
    /// glass blocks joined together read as one piece of glass (breaking one brings the rims back:
    /// the chunks around a change are remeshed).
    /// </summary>
    private static void GlassBlock(MeshBuilder m, Blocks blocks, BlockPos p)
    {
        var center = p.Center;
        const float half = Blocks.Size / 2, b = GlassBorder, s = Blocks.Size, rim = GlassRim;
        // Each face as a 3×3 layout: the rim's strips and corners round the pane in the middle.
        // Rows split at mid-height too, so each half of a side face can be left out on its own.
        ReadOnlySpan<float> cuts = [0, b, s - b, s], rows = [0, b, s / 2, s - b, s];
        for (int f = 0; f < 6; f++)
        {
            var (n, u, v) = Faces[f];
            var corner = center + n * half - u * half - v * half;
            // Whether the face goes on into the neighbour at (du, dv) steps along u and v.
            bool Joins(int du, int dv)
            {
                var d = u * du + v * dv;
                var q = new BlockPos(p.X + (int)d.X, p.Y + (int)d.Y * Blocks.Tall, p.Z + (int)d.Z);
                return blocks.At(q) == Resource.Glass && blocks.FormAt(q).Shape == BlockShape.Cube && !Covered(blocks, q, f, true);
            }
            for (int j = 0; j < 4; j++)
            for (int i = 0; i < 3; i++)
            {
                if (Covered(blocks, p, f, j / 2, true)) continue; // the lower or upper half (v is up on the sides)
                int du = i - 1, dv = j == 0 ? -1 : j == 3 ? 1 : 0;
                // The pane in the middle; a side strip is rim unless the face goes on that way; a
                // corner is rim unless the face goes on along both sides and across the corner.
                bool isRim = (du, dv) switch
                {
                    (0, 0) => false,
                    (0, _) => !Joins(0, dv),
                    (_, 0) => !Joins(du, 0),
                    _ => !(Joins(du, 0) && Joins(0, dv) && Joins(du, dv)),
                };
                var a = corner + u * cuts[i] + v * rows[j];
                var bb = corner + u * cuts[i + 1] + v * rows[j];
                var c = corner + u * cuts[i + 1] + v * rows[j + 1];
                var d = corner + u * cuts[i] + v * rows[j + 1];
                float glow = isRim ? rim : 0f;
                m.Triangle(a, bb, c, GlassTint, glow);
                m.Triangle(a, c, d, GlassTint, glow);
            }
        }
    }

    // The six faces as (normal, u axis, v axis): +x, -x, +y, -y, +z, -z.
    private static readonly (Vector3 N, Vector3 U, Vector3 V)[] Faces =
    [
        (Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY), (-Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY),
        (Vector3.UnitY, Vector3.UnitX, -Vector3.UnitZ), (-Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ),
        (Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY), (-Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitY),
    ];

    // The terrain's rock (TerrainShaders: `rock`), dark and light strata.
    private static readonly Vector3 RockDark = new(0.30f, 0.23f, 0.36f), RockLight = new(0.46f, 0.35f, 0.50f);

    /// <summary>A natural block's visible faces (the spires' rock, a vein, glowstone), each a grid of little shaded squares.</summary>
    private const float NaturalLift = 0.004f; // (metres: see Block)

    private static void Block(BlockMesh m, BlockPos p, Resource? vein, Func<int, int, bool> visible, int? glowstone = null)
    {
        var center = p.Center;
        const float half = Blocks.Size / 2;
        int grid = vein is null && glowstone is null ? NaturalGrid : Grid; // veins and glowstone in the fine grid: their nuggets and cracks are small
        float size = Blocks.Size / grid;
        // The spires' strata: bands a couple of metres tall, wavering around the spire.
        float strata = 0.5f + 0.5f * MathF.Sin(p.Bottom * 0.45f + 0.6f * MathF.Sin(p.X * 0.11f) + 0.6f * MathF.Sin(p.Z * 0.13f));
        for (int f = 0; f < 6; f++)
        {
            if (!visible(f, 0) && !visible(f, 1)) continue;
            var (n, u, v) = Faces[f];
            // (A hair outward: a spire's lowest blocks go down under the terrain's top, and where a
            // dug neighbour's ground is lower the terrain's half-metre step face lies in the very
            // plane of the rock's face; the two fought for the pixels, "texture che vibrano".)
            var corner = center + n * (half + NaturalLift) - u * half - v * half;
            for (int j = 0; j < grid; j++)
            for (int i = 0; i < grid; i++)
            {
                if (!visible(f, 2 * j / grid)) continue; // the lower or upper half (v is up on the sides)
                float h = Hash(p.X * 7 + f * 131 + i * 17, p.Y * 13 + j * 29, p.Z * 11 + i * j);
                var rock = Vector3.Lerp(RockDark, RockLight, 0.3f + 0.45f * strata) * (0.86f + 0.22f * h) * (f == 2 ? 1.08f : 1f);
                var (color, emissive) = glowstone is { } glow ? Glowstone(Blocks.GlowstoneColors[glow], i, j, f, p)
                    : vein is { } ore ? Vein(ore, rock, Hash(p.X * 5 + f * 97 + i * 31, p.Y * 19 + j * 43, p.Z * 3 + i * 7 + j), h)
                    : (rock, 0f);
                // (The face is as much wider at its rim, or a gap would open along a jutting edge.)
                float Along(int k) => k == 0 ? -NaturalLift : k == grid ? Blocks.Size + NaturalLift : k * size;
                var a = corner + u * Along(i) + v * Along(j);
                var b = corner + u * Along(i + 1) + v * Along(j);
                var c = corner + u * Along(i + 1) + v * Along(j + 1);
                var d = corner + u * Along(i) + v * Along(j + 1);
                m.Triangle(a, b, c, color, emissive);
                m.Triangle(a, c, d, color, emissive);
            }
        }
    }

    // Veins, told apart at a glance: glass is cold, clear and lit only by the world (pale cyan
    // nuggets, some catching a white glint, in a paler, greyer rock); crystal glows (hot violet
    // nuggets shining in the dark, the rock around them stained violet and glowing faintly).
    private static readonly Vector3 GlassNugget = new(0.62f, 0.86f, 0.95f), GlassGlint = new(0.95f, 0.98f, 1.0f);
    private static readonly Vector3 CrystalNugget = new(0.80f, 0.36f, 1.0f), CrystalStain = new(0.42f, 0.20f, 0.55f);

    /// <summary>A little square of a vein block: a nugget of its mineral (<paramref name="pick"/> under its share) or the rock around it.</summary>
    private static (Vector3 Color, float Emissive) Vein(Resource ore, Vector3 rock, float pick, float h)
    {
        if (ore == Resource.Crystal)
            return pick < 0.55f ? (CrystalNugget * (0.85f + 0.3f * h), 1.3f) : (Vector3.Lerp(rock, CrystalStain, 0.6f), 0.12f);
        if (pick < 0.12f) return (GlassGlint, 0.05f);
        return pick < 0.5f ? (GlassNugget * (0.8f + 0.25f * h), 0f) : (Vector3.Lerp(rock, new Vector3(0.62f), 0.3f), 0f);
    }

    // Glowstone, found only on the lake and sea floors and nothing like the blocks the player
    // carries: near-black rock split by cracks that glow in its colour (two crooked lines across
    // each face, a different pair on each), the rock beside them faintly lit.
    private static readonly Vector3 GlowstoneRock = new(0.07f, 0.05f, 0.10f);

    private static (Vector3 Color, float Emissive) Glowstone(Vector3 light, int i, int j, int face, BlockPos p)
    {
        int seed = (int)(Hash(p.X * 3 + face * 41, p.Y * 7, p.Z * 5) * 4);
        bool crack = i == (j + seed) % Grid || (i + j) == (seed + 2) % (2 * Grid - 1);
        bool near = Math.Abs(i - (j + seed) % Grid) == 1;
        if (crack) return (light, 1.6f);
        return (Vector3.Lerp(GlowstoneRock, light * 0.4f, near ? 0.35f : 0.1f), near ? 0.25f : 0.06f);
    }

    // ---- Far spires ------------------------------------------------------------------------
    // Beyond the blocks Blocks lays (Blocks.SpireRadius), each spire within the view is drawn as the
    // very same blocks (Blocks.SpireLayout: columns, dug blocks, veins), one plain quad per visible
    // face in the rock's colours, so nothing changes shape when the real blocks take over. Meshes are
    // built on the thread pool, uploaded a few a frame, and drawn while their spire is not laid.

    private const float FarRadius = TerrainRenderer.ViewDistance, FarForget = FarRadius + 150f, FarRecheck = 32f;
    private const int FarUploadsPerFrame = 2;
    private readonly Dictionary<(float X, float Z), (uint Vao, uint Vbo, int Count, Vector3 Min, Vector3 Max)> _far = new();
    private readonly HashSet<(float X, float Z)> _farBuilding = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<((float X, float Z) Key, List<float> Vertices)> _farDone = new();
    private Vector2? _farCheckedAt;

    /// <summary>Builds the meshes of the spires coming into view and drops those left far behind.</summary>
    public void UpdateFar(Vector3 camera, Blocks blocks, TerrainField terrain)
    {
        for (int i = 0; i < FarUploadsPerFrame && _farDone.TryDequeue(out var done); i++)
        {
            _farBuilding.Remove(done.Key);
            Store(_far, done.Key, done.Vertices, FloatsPerVertex);
        }

        var at = new Vector2(camera.X, camera.Z);
        if (_farCheckedAt is { } last && Vector2.Distance(last, at) < FarRecheck) return;
        _farCheckedAt = at;
        foreach (var key in _far.Keys.Where(k => Vector2.Distance(new Vector2(k.X, k.Z), at) > FarForget).ToList())
        {
            var (vao, vbo, _, _, _) = _far[key];
            _gl.DeleteBuffer(vbo);
            _gl.DeleteVertexArray(vao);
            _far.Remove(key);
        }
        foreach (var spire in terrain.SpiresNear(at.X, at.Y, FarRadius))
        {
            var key = (spire.X, spire.Z);
            if (_far.ContainsKey(key) || !_farBuilding.Add(key)) continue;
            var dug = blocks.DugIn(spire);
            Task.Run(() => _farDone.Enqueue((key, FarMesh(Blocks.SpireLayout(terrain, spire, dug), terrain))));
        }
    }

    /// <summary>The far spires (those not laid as blocks now).</summary>
    public void DrawFar(Blocks blocks, Frustum? view = null)
    {
        foreach (var (key, (vao, _, count, min, max)) in _far)
        {
            if (count == 0 || blocks.SpireLaid(key) || (view is { } frustum && frustum.Outside(min, max))) continue;
            _gl.BindVertexArray(vao);
            _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)count);
        }
    }

    // A spire's blocks with the faces BlockRenderer would show (Covered, for natural blocks alone).
    private static List<float> FarMesh(List<(BlockPos Position, Resource? Vein)> layout, TerrainField terrain)
    {
        var present = layout.Select(b => b.Position).ToHashSet();
        var ground = new Dictionary<(int, int), float>();
        float GroundAt(int x, int z)
        {
            if (!ground.TryGetValue((x, z), out float g)) ground[(x, z)] = g = terrain.Height(x + 0.5f, z + 0.5f);
            return g;
        }
        var m = new MeshBuilder();
        foreach (var (p, vein) in layout)
            FarBlock(m, p, vein, face => face switch
            {
                0 => !present.Contains(p with { X = p.X + 1 }) && GroundAt(p.X + 1, p.Z) < p.Top,
                1 => !present.Contains(p with { X = p.X - 1 }) && GroundAt(p.X - 1, p.Z) < p.Top,
                2 => !present.Contains(p with { Y = p.Y + Blocks.Tall }),
                3 => !present.Contains(p with { Y = p.Y - Blocks.Tall }) && GroundAt(p.X, p.Z) < p.Bottom,
                4 => !present.Contains(p with { Z = p.Z + 1 }) && GroundAt(p.X, p.Z + 1) < p.Top,
                _ => !present.Contains(p with { Z = p.Z - 1 }) && GroundAt(p.X, p.Z - 1) < p.Top,
            });
        return m.Vertices;
    }

    /// <summary>A natural block seen from afar: one quad per visible face, coloured like its little squares on average.</summary>
    private static void FarBlock(MeshBuilder m, BlockPos p, Resource? vein, Func<int, bool> visible)
    {
        var center = p.Center;
        const float half = Blocks.Size / 2;
        float strata = 0.5f + 0.5f * MathF.Sin(p.Bottom * 0.45f + 0.6f * MathF.Sin(p.X * 0.11f) + 0.6f * MathF.Sin(p.Z * 0.13f));
        for (int f = 0; f < 6; f++)
        {
            if (!visible(f)) continue;
            var (n, u, v) = Faces[f];
            // The mean of the near block's 2×2 squares (see Block), so the far rock is no noisier.
            float h = 0;
            for (int j = 0; j < NaturalGrid; j++)
            for (int i = 0; i < NaturalGrid; i++)
                h += Hash(p.X * 7 + f * 131 + i * 17, p.Y * 13 + j * 29, p.Z * 11 + i * j) / (NaturalGrid * NaturalGrid);
            var rock =Vector3.Lerp(RockDark, RockLight, 0.3f + 0.45f * strata) * (0.86f + 0.22f * h) * (f == 2 ? 1.08f : 1f);
            var (color, emissive) = (rock, 0f);
            if (vein is { } ore)
            {
                // The average of a vein face's squares (see Vein).
                (color, emissive) = (Vector3.Zero, 0f);
                for (int k = 0; k < 8; k++)
                {
                    var (c, e) = Vein(ore, rock, (k + 0.5f) / 8, 0.5f);
                    color += c / 8;
                    emissive += e / 8;
                }
            }
            var a = center + n * half - u * half - v * half;
            var b = a + u * Blocks.Size;
            var c2 = b + v * Blocks.Size;
            var d = a + v * Blocks.Size;
            m.Triangle(a, b, c2, color, emissive);
            m.Triangle(a, c2, d, color, emissive);
        }
    }

    private static float Hash(int x, int y, int z)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }
    }

    private (uint, uint) CreateBuffers(int floats)
    {
        uint vao = _gl.GenVertexArray(), vbo = _gl.GenBuffer();
        _gl.BindVertexArray(vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);
        uint stride = (uint)floats * sizeof(float);
        if (floats == BlockFloats)
        {
            _gl.VertexAttribPointer(4, 3, VertexAttribPointerType.Float, false, stride, (void*)(10 * sizeof(float)));
            _gl.EnableVertexAttribArray(4);
        }
        _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, (void*)0);
        _gl.EnableVertexAttribArray(0);
        _gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, stride, (void*)(3 * sizeof(float)));
        _gl.EnableVertexAttribArray(1);
        _gl.VertexAttribPointer(2, 3, VertexAttribPointerType.Float, false, stride, (void*)(6 * sizeof(float)));
        _gl.EnableVertexAttribArray(2);
        _gl.VertexAttribPointer(3, 1, VertexAttribPointerType.Float, false, stride, (void*)(9 * sizeof(float)));
        _gl.EnableVertexAttribArray(3);
        _gl.BindVertexArray(0);
        return (vao, vbo);
    }

    private int Upload(uint vbo, List<float> vertices, int floats)
    {
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);
        var data = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(vertices);
        fixed (float* p = data)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(data.Length * sizeof(float)), p, BufferUsageARB.DynamicDraw);
        return data.Length / floats;
    }

    public void Dispose()
    {
        foreach (var (vao, vbo, _, _, _) in _chunks.Values.Concat(_glassChunks.Values).Concat(_far.Values))
        {
            _gl.DeleteBuffer(vbo);
            _gl.DeleteVertexArray(vao);
        }
    }
}
