using System.Numerics;

namespace Alone.World;

/// <summary>
/// Loose stones lying about the land (asked for on 15 October 2026 with the footpath: "qualche sasso",
/// and they must not seem to exist only along it). Every <see cref="CellSize"/> cell holds a few
/// little clusters, from the seed: mostly small stones, now and then a bigger one, tilted and half
/// sunk; more lie past the footpath's edges, fewer and fewer outward (Trail.Border). None in the water or
/// on the trodden middle of the path. Pure and thread-safe once made.
/// </summary>
public sealed class Stones
{
    public const float CellSize = 48f;
    private const float ClustersInCell = 2.2f;   // (on average)
    private const float BigChance = 0.12f;       // (of a cluster's first stone being a big one)

    /// <summary>A stone: which model, where (its middle, about on the ground: half of it is sunk), turned, tilted, how big each way (metres across), how light its colour.</summary>
    /// <param name="Moss">A patch of moss, green, not a stone.</param>
    public readonly record struct Stone(int Variant, Vector3 At, float Yaw, float Tilt, Vector3 Scale, float Shade, bool Moss = false);
    /// <summary>The squared flags among the models, after the round rocks (each with its own corners gone: StoneRenderer).</summary>
    public const int FlagVariants = 4;

    private readonly TerrainField _terrain;
    private readonly Trail? _trail;
    private readonly int _seed, _variants;
    public Footpaths? Paths { get; set; }
    /// <summary>Where no natural stone lies (under a building: Village.Covers).</summary>
    public Func<float, float, bool>? Excluded { get; set; }
    /// <summary>A way of cobbles to lay among them.</summary>
    public Cobbled? Walk { get; set; }
    /// <summary>The lane of the buildings of the world about a point, if any.</summary>
    public Func<float, float, Cobbled?>? NearbyWalk { get; set; }
    private readonly Dictionary<(int X, int Z), List<Stone>> _edges = new(); // the path's, by cell

    public Stones(TerrainField terrain, Trail? trail, int seed, int variants)
    {
        _terrain = terrain;
        _trail = trail;
        _seed = seed;
        _variants = variants;
        if (trail is null) return;
        // The stones in the path's border: candidates every BorderEvery metres along it on each
        // side, anywhere across the border, kept as the border is thick (fewer and fewer outward).
        for (int strand = 0; strand < trail.Strands.Count; strand++)
        {
        var points = trail.Strands[strand];
        for (int i = 1; i < points.Count; i++)
        {
            var a = points[i - 1];
            var b = points[i];
            float length = Vector2.Distance(a, b);
            var way = (b - a) / MathF.Max(length, 1e-4f);
            var across = new Vector2(-way.Y, way.X);
            int steps = Math.Max(1, (int)(length / BorderEvery));
            for (int k = 0; k < steps; k++)
            for (int side = 0; side < 2; side++)
            {
                int key = (strand * 4096 + i) * 64 + k * 2 + side;
                float R(int n) => Hash(key, n, _seed + 41);
                var at = Vector2.Lerp(a, b, (k + R(1)) / steps) + across * (side == 0 ? -1f : 1f) * (BorderNear + R(2) * BorderFar);
                float border = trail.Border(at.X, at.Y);
                if (R(0) > border * BorderStones) continue;
                // Mostly small, now and then a bigger one.
                float size = R(3) < 0.1f ? 0.3f + 0.2f * R(4) : 0.08f + 0.22f * R(4) * R(4);
                if (Place(at, size, R(5), R(6), R(7), R(8)) is not { } stone || trail.Bare(at.X, at.Y) > 0.5f) continue;
                var cell = (Cell(at.X), Cell(at.Y));
                if (!_edges.TryGetValue(cell, out var list)) _edges[cell] = list = new List<Stone>();
                list.Add(stone);
            }
        }
        }
    }

    // The border's stones: a candidate every BorderEvery metres of path on each side, BorderNear to
    // BorderNear + BorderFar metres from its line, kept in BorderStones of the places at the edge.
    private const float BorderEvery = 0.5f, BorderNear = 1.6f, BorderFar = 3.2f, BorderStones = 0.5f;

    public static int Cell(float v) => (int)MathF.Floor(v / CellSize);

    /// <summary>The stones in cell (x, z) (cells of <see cref="CellSize"/> metres).</summary>
    public List<Stone> In(int x, int z)
    {
        var stones = new List<Stone>();
        float R(int k) => Hash(x * 7919 + k, z, _seed + 37);
        // A few clusters; how many varies from cell to cell (none in some).
        int clusters = (int)(R(0) * (ClustersInCell * 2f + 1f));
        for (int c = 0; c < clusters; c++)
        {
            int salt = 100 + c * 50;
            var middle = new Vector2((x + R(salt)) * CellSize, (z + R(salt + 1)) * CellSize);
            int count = 1 + (int)(R(salt + 2) * R(salt + 2) * 6f);
            float spread = 0.5f + R(salt + 3) * 2f;
            for (int s = 0; s < count; s++)
            {
                int k = salt + 4 + s * 7;
                float angle = R(k) * MathF.Tau, reach = spread * MathF.Sqrt(R(k + 1));
                var at = middle + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * reach;
                // Mostly small, a few middling, and the first one of a cluster now and then big.
                float size = s == 0 && R(k + 2) < BigChance ? 0.45f + R(k + 3) * 0.55f : 0.1f + 0.3f * R(k + 3) * R(k + 3);
                if ((Paths?.Bare(at.X, at.Y) ?? _trail?.Bare(at.X, at.Y) ?? 0f) > 0.1f) continue;
                if (Place(at, size, R(k + 4), R(k + 5), R(k + 6), R(k + 2)) is { } stone) stones.Add(stone);
            }
        }
        if (_edges.TryGetValue((x, z), out var edge)) stones.AddRange(edge);
        if (Paths is { } paths) stones.RemoveAll(s => paths.Bare(s.At.X, s.At.Z) > 0.5f);
        // (The lane's flags, low in the ground, and the moss flat on it.)
        if (Walk is { } walk) stones.AddRange(Laid(walk, x, z));
        if (NearbyWalk?.Invoke((x + 0.5f) * CellSize, (z + 0.5f) * CellSize) is { } lane) stones.AddRange(Laid(lane, x, z));
        if (Excluded is { } excluded) stones.RemoveAll(s => excluded(s.At.X, s.At.Z));
        return stones;
    }

    private IEnumerable<Stone> Laid(Cobbled walk, int x, int z)
    {
        foreach (var l in walk.In(x, z))
        {
            float y = _terrain.Height(l.At.X, l.At.Y);
            if (y < TerrainField.WaterLevel + 0.25f) continue;
            yield return l.Flag
                ? new Stone(_variants + (int)(l.R1 * FlagVariants) % FlagVariants, new Vector3(l.At.X, y + 0.015f + 0.02f * l.R3, l.At.Y), l.Yaw, 0.04f * (l.R2 - 0.5f), new Vector3(l.Size, 0.1f, l.Size * (0.85f + 0.3f * l.R2)), 0.68f + 0.34f * l.R3)
                : new Stone((int)(l.R1 * _variants) % _variants, new Vector3(l.At.X, y + 0.012f, l.At.Y), l.R2 * MathF.Tau, 0f, new Vector3(l.Size, 0.035f, l.Size * (0.7f + 0.5f * l.R3)), 0.75f + 0.4f * l.R2, Moss: true);
        }
    }

    // A stone about `size` metres across at `at`, flattened and tilted a little, sunk more on a slope.
    private Stone? Place(Vector2 at, float size, float r1, float r2, float r3, float r4)
    {
        float y = _terrain.Height(at.X, at.Y);
        if (y < TerrainField.WaterLevel + 0.25f) return null;
        float slope = 1f - _terrain.Normal(at.X, at.Y).Y;
        var scale = new Vector3(size * (0.85f + 0.4f * r1), size * (0.5f + 0.35f * r2), size * (0.85f + 0.4f * r3));
        return new Stone(Math.Min((int)(r4 * _variants), _variants - 1), new Vector3(at.X, y + scale.Y * (0.15f - slope * 1.5f), at.Y),
            r1 * MathF.Tau * 7f % MathF.Tau, (r2 - 0.5f) * 0.5f, scale, 0.82f + 0.3f * r3);
    }

    private static float Hash(int x, int z, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + z * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            h *= 2246822519u;
            return ((h ^ (h >> 13)) & 0xFFFF) / 65535f;
        }
    }
}
