using System.Collections.Concurrent;
using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// Draws the <see cref="TerrainField"/> in square chunks. Each chunk is a grid of the land's
/// heights (every 2 m near the camera, 4, 8... farther away: level of detail). Chunk meshes are
/// built on background threads and uploaded on the main thread; a chunk keeps its old mesh until
/// the new one arrives, so nothing pops out. Skirts hang from the chunk borders to hide the cracks
/// against chunks at another level of detail.
/// Vertex layout: position (3), normal (3), slope (1: normal.y of the land, which picks the
/// material), ambient occlusion (1: always 1 since the walls between layers are gone).
/// </summary>
public sealed unsafe class TerrainRenderer : IDisposable
{
    public const float TileSize = 64f;
    public const float ViewDistance = 1300f;
    private const int FloatsPerVertex = 8;
    private const int UploadsPerFrame = 12;

    // Block size (in terrain tiles) per detail level, and how far from the camera each level is used.
    private static readonly int[] LodSteps = [1, 2, 4, 8, 16];
    private static readonly float[] LodRanges = [110f, 220f, 420f, 800f, float.MaxValue];
    // The rock spires are not part of the terrain at any distance: near they are blocks laid by
    // Blocks, farther BlockRenderer draws the same blocks as plain far meshes.

    private sealed class Tile
    {
        public uint Vao, Vbo;
        public int Lod = -1;       // detail level of the mesh currently uploaded
        public int VertexCount;
        public int WantedLod = -1; // detail level last requested
        public float MinY, MaxY;   // height range of the uploaded mesh (for culling)
        public int Revision, BuiltRevision = -1;
    }

    private readonly GL _gl;
    private readonly TerrainField _field;
    private readonly Dictionary<(int X, int Z), Tile> _tiles = new();
    private readonly HashSet<(int X, int Z)> _wanted = new();
    private readonly List<(int X, int Z)> _toRemove = new();

    private readonly BlockingCollection<(int X, int Z, int Lod, Tile Tile, int Revision, TerrainField Field)> _requests = new();
    private readonly ConcurrentQueue<(int X, int Z, int Lod, Tile Tile, int Revision, float[] Vertices)> _results = new();
    private readonly CancellationTokenSource _cancel = new();
    private readonly Thread[] _workers;

    public TerrainRenderer(GL gl, TerrainField field)
    {
        _gl = gl;
        _field = field;
        _workers = new Thread[Math.Clamp(Environment.ProcessorCount - 1, 1, 4)];
        for (int i = 0; i < _workers.Length; i++)
        {
            _workers[i] = new Thread(BuildLoop) { IsBackground = true, Name = $"Terrain {i}", Priority = ThreadPriority.BelowNormal };
            _workers[i].Start();
        }
    }

    /// <summary>Whether every tile in view has its mesh at the wanted detail (the world is loaded).</summary>
    public bool Ready => _tiles.Count > 0 && _tiles.Values.All(t => t.Lod == t.WantedLod && t.BuiltRevision == t.Revision);

    public void Invalidate(MapArea area)
    {
        foreach (var key in area.Expand(34f).Cells(TileSize))
            if (_tiles.TryGetValue(key, out var tile)) { tile.Revision++; tile.WantedLod = -1; }
    }

    /// <summary>Requests the tiles and detail levels needed around the camera and uploads finished meshes.</summary>
    public void Update(Vector3 camera)
    {
        int radius = (int)MathF.Ceiling(ViewDistance / TileSize);
        int ctx = (int)MathF.Floor(camera.X / TileSize), ctz = (int)MathF.Floor(camera.Z / TileSize);

        _wanted.Clear();
        var requests = new List<(int X, int Z, int Lod, float Dist)>();
        for (int tz = ctz - radius; tz <= ctz + radius; tz++)
        for (int tx = ctx - radius; tx <= ctx + radius; tx++)
        {
            float dist = DistanceToTile(camera, tx, tz);
            if (dist > ViewDistance) continue;
            _wanted.Add((tx, tz));

            int lod = 0;
            while (dist > LodRanges[lod]) lod++;
            if (!_tiles.TryGetValue((tx, tz), out var tile))
                _tiles[(tx, tz)] = tile = new Tile();
            if (tile.WantedLod != lod)
            {
                tile.WantedLod = lod;
                requests.Add((tx, tz, lod, dist));
            }
        }
        // Nearest first, so the ground around the player appears before the horizon.
        var field = requests.Count > 0 ? _field.Capture() : null;
        foreach (var r in requests.OrderBy(r => r.Dist))
        {
            var tile = _tiles[(r.X, r.Z)];
            _requests.Add((r.X, r.Z, r.Lod, tile, tile.Revision, field!));
        }

        _toRemove.Clear();
        foreach (var key in _tiles.Keys)
            if (!_wanted.Contains(key)) _toRemove.Add(key);
        foreach (var key in _toRemove)
        {
            DeleteMesh(_tiles[key]);
            _tiles.Remove(key);
        }

        for (int i = 0; i < UploadsPerFrame && _results.TryDequeue(out var result); i++)
        {
            // Results for tiles that left the view, or whose wanted detail changed meanwhile, are stale.
            if (!_tiles.TryGetValue((result.X, result.Z), out var tile) || !ReferenceEquals(tile, result.Tile) || tile.WantedLod != result.Lod || tile.Revision != result.Revision)
                continue;
            Upload(tile, result.Lod, result.Vertices);
            tile.BuiltRevision = result.Revision;
        }
    }

    /// <summary>Draws the tiles in view (their boxes inside the frustum of <paramref name="viewProj"/>).</summary>
    public void Draw(Matrix4x4 viewProj)
    {
        var frustum = new Frustum(viewProj);
        foreach (var (key, tile) in _tiles)
        {
            if (tile.Lod < 0) continue;
            var min = new Vector3(key.X * TileSize, tile.MinY, key.Z * TileSize);
            var max = new Vector3((key.X + 1) * TileSize, tile.MaxY, (key.Z + 1) * TileSize);
            if (frustum.Outside(min, max)) continue;
            DrawTile(tile);
        }
    }

    /// <summary>Draws only the tiles within <paramref name="radius"/> of a point (for the shadow map).</summary>
    public void DrawNear(Vector3 center, float radius)
    {
        foreach (var (key, tile) in _tiles)
            if (DistanceToTile(center, key.X, key.Z) <= radius)
                DrawTile(tile);
    }

    private void DrawTile(Tile tile)
    {
        if (tile.Lod < 0 || tile.VertexCount == 0) return;
        _gl.BindVertexArray(tile.Vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)tile.VertexCount);
    }

    /// <summary>Horizontal distance from a point to the nearest point of a tile.</summary>
    private static float DistanceToTile(Vector3 p, int tx, int tz)
    {
        float dx = MathF.Max(MathF.Max(tx * TileSize - p.X, p.X - (tx + 1) * TileSize), 0);
        float dz = MathF.Max(MathF.Max(tz * TileSize - p.Z, p.Z - (tz + 1) * TileSize), 0);
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    private void BuildLoop()
    {
        try
        {
            foreach (var (x, z, lod, tile, revision, field) in _requests.GetConsumingEnumerable(_cancel.Token))
            {
                if (Volatile.Read(ref tile.Revision) != revision) continue;
                _results.Enqueue((x, z, lod, tile, revision, BuildVertices(x, z, lod, field)));
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// A grid of the land's heights, one vertex every <see cref="TerrainField.TileSize"/> times the
    /// detail level's step, each with the land's own normal; the chunk's border hangs a skirt down
    /// to hide the cracks against chunks at another level of detail. (Heights and normals are
    /// sampled with one extra ring, for the normals at the border.)
    /// </summary>
    private float[] BuildVertices(int tx, int tz, int lod, TerrainField field)
    {
        float size = TerrainField.TileSize * LodSteps[lod];
        int n = (int)(TileSize / size);
        float x0 = tx * TileSize, z0 = tz * TileSize;

        int w = n + 3;
        var heights = new float[w * w];
        for (int j = -1; j <= n + 1; j++)
        for (int i = -1; i <= n + 1; i++)
            heights[(j + 1) * w + (i + 1)] = field.SmoothHeight(x0 + i * size, z0 + j * size);
        float H(int i, int j) => heights[(j + 1) * w + (i + 1)];
        Vector3 P(int i, int j) => new(x0 + i * size, H(i, j), z0 + j * size);
        Vector3 N(int i, int j) => Vector3.Normalize(new Vector3(H(i - 1, j) - H(i + 1, j), 2 * size, H(i, j - 1) - H(i, j + 1)));

        var v = new List<float>((n * n + 4 * n) * 6 * FloatsPerVertex);
        for (int j = 0; j < n; j++)
        for (int i = 0; i < n; i++)
        {
            // (Split along the diagonal whose ends differ less: the folds follow the land.)
            bool flip = MathF.Abs(H(i, j) - H(i + 1, j + 1)) > MathF.Abs(H(i + 1, j) - H(i, j + 1));
            if (!flip)
            {
                Triangle(v, (i, j), (i, j + 1), (i + 1, j + 1));
                Triangle(v, (i, j), (i + 1, j + 1), (i + 1, j));
            }
            else
            {
                Triangle(v, (i, j), (i, j + 1), (i + 1, j));
                Triangle(v, (i + 1, j), (i, j + 1), (i + 1, j + 1));
            }
        }

        // The skirt: from each border edge straight down, deep enough to cover a neighbour chunk at another level of detail.
        float skirt = size * 1.5f + 1f;
        for (int k = 0; k < n; k++)
        {
            Skirt(v, (k, 0), (k + 1, 0), -Vector3.UnitZ);
            Skirt(v, (k, n), (k + 1, n), Vector3.UnitZ);
            Skirt(v, (0, k), (0, k + 1), -Vector3.UnitX);
            Skirt(v, (n, k), (n, k + 1), Vector3.UnitX);
        }
        return v.ToArray();

        void Triangle(List<float> v, (int I, int J) a, (int I, int J) b, (int I, int J) c)
        {
            foreach (var (i, j) in (ReadOnlySpan<(int, int)>)[a, b, c])
            {
                var normal = N(i, j);
                Vertex(v, P(i, j), normal, normal.Y, 1f);
            }
        }

        void Skirt(List<float> v, (int I, int J) a, (int I, int J) b, Vector3 outward)
        {
            Vector3 pa = P(a.I, a.J), pb = P(b.I, b.J);
            Vector3 na = N(a.I, a.J), nb = N(b.I, b.J);
            Quad(v, pa, pb, pb - new Vector3(0, skirt, 0), pa - new Vector3(0, skirt, 0), outward, na.Y, 1f, 1f, 1f, 1f, na, nb);
        }
    }

    private static void Vertex(List<float> v, Vector3 p, Vector3 normal, float slope, float ao)
    {
        v.Add(p.X); v.Add(p.Y); v.Add(p.Z);
        v.Add(normal.X); v.Add(normal.Y); v.Add(normal.Z);
        v.Add(slope); v.Add(ao);
    }

    // A skirt's quad a-b-c-d (in order around it), wound counter-clockwise seen from `facing`; it
    // is shaded as the land at its top edge (normals na under a and d, nb under b and c), so where
    // it shows through a crack it looks like the ground beside it.
    private static void Quad(List<float> v, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing, float slope, float aoA, float aoB, float aoC, float aoD, Vector3 na, Vector3 nb)
    {
        Vector3 nd = na, nc = nb;
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), facing) < 0)
        {
            (b, d) = (d, b);
            (nb, nd) = (nd, nb);
        }
        Vertex(v, a, na, na.Y, aoA); Vertex(v, b, nb, nb.Y, aoB); Vertex(v, c, nc, nc.Y, aoC);
        Vertex(v, a, na, na.Y, aoA); Vertex(v, c, nc, nc.Y, aoC); Vertex(v, d, nd, nd.Y, aoD);
    }

    private void Upload(Tile tile, int lod, float[] vertices)
    {
        if (tile.Vao == 0)
        {
            tile.Vao = _gl.GenVertexArray();
            tile.Vbo = _gl.GenBuffer();
            _gl.BindVertexArray(tile.Vao);
            _gl.BindBuffer(BufferTargetARB.ArrayBuffer, tile.Vbo);
            uint stride = FloatsPerVertex * sizeof(float);
            _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, (void*)0);
            _gl.EnableVertexAttribArray(0);
            _gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, stride, (void*)(3 * sizeof(float)));
            _gl.EnableVertexAttribArray(1);
            _gl.VertexAttribPointer(2, 1, VertexAttribPointerType.Float, false, stride, (void*)(6 * sizeof(float)));
            _gl.EnableVertexAttribArray(2);
            _gl.VertexAttribPointer(3, 1, VertexAttribPointerType.Float, false, stride, (void*)(7 * sizeof(float)));
            _gl.EnableVertexAttribArray(3);
        }

        _gl.BindVertexArray(tile.Vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, tile.Vbo);
        fixed (float* data = vertices)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(vertices.Length * sizeof(float)), data, BufferUsageARB.StaticDraw);
        _gl.BindVertexArray(0);
        tile.Lod = lod;
        tile.VertexCount = vertices.Length / FloatsPerVertex;
        (tile.MinY, tile.MaxY) = (float.MaxValue, float.MinValue);
        for (int i = 1; i < vertices.Length; i += FloatsPerVertex)
        {
            tile.MinY = MathF.Min(tile.MinY, vertices[i]);
            tile.MaxY = MathF.Max(tile.MaxY, vertices[i]);
        }
    }

    private void DeleteMesh(Tile tile)
    {
        if (tile.Vao == 0) return;
        _gl.DeleteBuffer(tile.Vbo);
        _gl.DeleteVertexArray(tile.Vao);
    }

    public void Dispose()
    {
        _cancel.Cancel();
        _requests.CompleteAdding();
        foreach (var tile in _tiles.Values) DeleteMesh(tile);
        _tiles.Clear();
    }
}
