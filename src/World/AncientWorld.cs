using System.Collections.Concurrent;
using System.Numerics;

namespace Alone.World;

/// <summary>Seeded trails with a destination, in independent regions throughout the world.
/// Built only from the unmodified land; lazy regions are safe to query from mesh workers.</summary>
public sealed class AncientWorld
{
    public const float CellSize = 768f, ClearingRadius = 28f;
    public sealed record Site(int X, int Z, Trail Trail, TerrainField.FlatSite Ground, IReadOnlyList<Piece> Pieces)
    {
        public Vector2 Center => new(Ground.X, Ground.Z);
    }
    private readonly TerrainField _land;
    private readonly int _seed;
    private readonly ConcurrentDictionary<(int X, int Z), Lazy<Site?>> _regions = new();
    public Site? First { get; }
    public Trail FirstTrail { get; }

    public AncientWorld(TerrainField land, Vector2 spawn, int seed)
    {
        _land = land.CaptureBase(); _seed = seed;
        var first = Trail.Lay(_land, spawn + new Vector2(4f, 0f), 0f, seed);
        First = Destination(first, int.MinValue, int.MinValue, seed);
        FirstTrail = First?.Trail ?? first;
    }

    public static int Cell(float x) => (int)MathF.Floor(x / CellSize);
    public Site? In(int x, int z) => _regions.GetOrAdd((x, z), static (key, world) =>
        new Lazy<Site?>(() => world.Generate(key.X, key.Z), LazyThreadSafetyMode.ExecutionAndPublication), this).Value;

    private Site? Generate(int x, int z)
    {
        if (R(x, z, 0) > 0.8f) return null;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            // A 260 m trail and its clearing remain inside this region: no seams or neighbour scans.
            var start = new Vector2(x + 0.42f + 0.16f * R(x, z, 1 + attempt * 3), z + 0.42f + 0.16f * R(x, z, 2 + attempt * 3)) * CellSize;
            if (_land.Height(start.X, start.Y) < TerrainField.WaterLevel + 2f) continue;
            var trail = Trail.Lay(_land, start, R(x, z, 3 + attempt * 3) * MathF.Tau, unchecked(_seed + x * 7919 + z * 104729 + attempt));
            // The introductory path owns its neighbourhood; avoid crossing its destination/route.
            if (trail.Min.X < FirstTrail.Max.X + 45f && trail.Max.X > FirstTrail.Min.X - 45f
                && trail.Min.Y < FirstTrail.Max.Y + 45f && trail.Max.Y > FirstTrail.Min.Y - 45f) continue;
            if (Destination(trail, x, z, unchecked(_seed + x * 97 + z * 193)) is { } site) return site;
        }
        return null;
    }

    private Site? Destination(Trail trail, int x, int z, int salt)
    {
        for (int i = trail.Points.Count - 1; i >= 55; i -= 5)
        {
            var center = trail.Points[i];
            float low = float.MaxValue, high = float.MinValue, sum = 0f; int count = 0;
            for (int dz = -3; dz <= 3; dz++)
            for (int dx = -3; dx <= 3; dx++)
            {
                if (dx * dx + dz * dz > 10) continue;
                float h = _land.Height(center.X + dx * 9f, center.Y + dz * 9f);
                low = MathF.Min(low, h); high = MathF.Max(high, h); sum += h; count++;
            }
            if (low < TerrainField.WaterLevel + 1.5f || high - low > 6f) continue;
            var flat = new TerrainField.FlatSite(center.X, center.Y, 15f, ClearingRadius, sum / count);
            return new Site(x, z, trail.EndAt(i), flat, Array.Empty<Piece>());
        }
        return null;
    }

    private Site? At(float x, float z) => In(Cell(x), Cell(z));
    private static bool Near(Site? site, float x, float z, float radius) => site is not null &&
        Vector2.DistanceSquared(site.Center, new Vector2(x, z)) < radius * radius;
    public TerrainField.FlatSite? GroundAt(float x, float z)
    {
        if (Near(First, x, z, ClearingRadius)) return First!.Ground;
        var site = At(x, z);
        return Near(site, x, z, ClearingRadius) ? site!.Ground : null;
    }
    public bool Cleared(float x, float z) => Near(First, x, z, ClearingRadius + 5f) || Near(At(x, z), x, z, ClearingRadius + 5f);
    public bool Covers(float x, float z) => Near(First, x, z, 13.5f) || Near(At(x, z), x, z, 13.5f);
    public float Wear(float x, float z) => At(x, z)?.Trail.Wear(x, z) ?? 0f;
    public float Bare(float x, float z) => At(x, z)?.Trail.Bare(x, z) ?? 0f;
    public float Distance(float x, float z) => At(x, z)?.Trail.Distance(x, z) ?? float.PositiveInfinity;
    public float Verge(float x, float z)
    {
        var site = Near(First, x, z, ClearingRadius) ? First : At(x, z);
        float verge = At(x, z)?.Trail.Verge(x, z) ?? 1f;
        if (site is null) return verge;
        float t = Math.Clamp((Vector2.Distance(site.Center, new(x, z)) - 16f) / 12f, 0f, 1f);
        return MathF.Min(verge, float.Lerp(0.18f, 1f, t * t * (3f - 2f * t)));
    }
    public IEnumerable<Site> Near(Vector2 eye, float radius)
    {
        if (Near(First, eye.X, eye.Y, radius)) yield return First!;
        for (int z = Cell(eye.Y - radius); z <= Cell(eye.Y + radius); z++)
        for (int x = Cell(eye.X - radius); x <= Cell(eye.X + radius); x++)
            if (In(x, z) is { } site && Near(site, eye.X, eye.Y, radius)) yield return site;
    }

    private float R(int x, int z, int salt)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + z * 668265263 + _seed * 1442695041 + salt * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            return (h ^ (h >> 16)) / 4294967296f;
        }
    }
}
