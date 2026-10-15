using System.Numerics;

namespace Alone.World;

/// <summary>
/// Loose stones lying about the land (asked for on 15 October 2026 with the footpath: "qualche sasso",
/// and they must not seem to exist only along it). Every <see cref="CellSize"/> cell holds a few
/// little clusters, from the seed: mostly small stones, now and then a bigger one, tilted and half
/// sunk; a few more lie on the footpath's frayed edges, kicked aside by feet. None in the water or
/// on the trodden middle of the path. Pure and thread-safe once made.
/// </summary>
public sealed class Stones
{
    public const float CellSize = 48f;
    private const float ClustersInCell = 2.2f;   // (on average)
    private const float BigChance = 0.12f;       // (of a cluster's first stone being a big one)
    private const float EdgeEvery = 1.3f, EdgeChance = 0.45f; // (metres along the path; share of places with a stone on each side)

    /// <summary>A stone: which model, where (its middle, about on the ground: half of it is sunk), turned, tilted, how big each way (metres across), how light its colour.</summary>
    public readonly record struct Stone(int Variant, Vector3 At, float Yaw, float Tilt, Vector3 Scale, float Shade);

    private readonly TerrainField _terrain;
    private readonly Trail? _trail;
    private readonly int _seed, _variants;
    private readonly Dictionary<(int X, int Z), List<Stone>> _edges = new(); // the path's, by cell

    public Stones(TerrainField terrain, Trail? trail, int seed, int variants)
    {
        _terrain = terrain;
        _trail = trail;
        _seed = seed;
        _variants = variants;
        if (trail is null) return;
        var points = trail.Points;
        float along = 0f, next = 1f;
        for (int i = 1; i < points.Count; i++)
        {
            var a = points[i - 1];
            var b = points[i];
            float length = Vector2.Distance(a, b);
            var way = (b - a) / MathF.Max(length, 1e-4f);
            var across = new Vector2(-way.Y, way.X);
            for (; next <= along + length; next += EdgeEvery)
            for (int side = 0; side < 2; side++)
            {
                int key = (int)(next * 10f) * 2 + side;
                float R(int k) => Hash(key, k, _seed + 41);
                if (R(0) > EdgeChance) continue;
                var at = Vector2.Lerp(a, b, (next - along) / MathF.Max(length, 1e-4f)) + way * (R(1) - 0.5f) * EdgeEvery
                       + across * (side == 0 ? -1f : 1f) * (1.05f + R(2) * 0.75f);
                float size = 0.18f + 0.3f * R(3) * R(3);
                if (Place(at, size, R(4), R(5), R(6), R(7)) is not { } stone || trail.Wear(at.X, at.Y) > 0.9f) continue;
                var cell = (Cell(at.X), Cell(at.Y));
                if (!_edges.TryGetValue(cell, out var list)) _edges[cell] = list = new List<Stone>();
                list.Add(stone);
            }
            along += length;
        }
    }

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
                if (_trail is not null && _trail.Wear(at.X, at.Y) > 0.1f) continue;
                if (Place(at, size, R(k + 4), R(k + 5), R(k + 6), R(k + 2)) is { } stone) stones.Add(stone);
            }
        }
        if (_edges.TryGetValue((x, z), out var edge)) stones.AddRange(edge);
        return stones;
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
