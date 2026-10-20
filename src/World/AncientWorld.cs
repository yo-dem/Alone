using System.Collections.Concurrent;
using System.Numerics;

namespace Alone.World;

/// <summary>
/// The old paths of the world: in every region of <see cref="CellSize"/> metres, a few trails
/// of their own, each with its start, heading, length (up to <see cref="MaxLength"/>), wander and
/// width drawn from the seed. Some start on a path already laid in their region, so the two meet and
/// cross; some end in an empty clearing (<see cref="Site"/>). A trail can reach at most one region
/// beyond its own, so a point is shaped by the trails of its region and the eight round it.
/// Built only from the unmodified land; lazy regions are safe to query from mesh workers.
/// </summary>
public sealed class AncientWorld
{
    public const float CellSize = 512f, ClearingRadius = 28f;
    public const float MinLength = 60f, MaxLength = 400f, MinKept = 20f;
    private const float EmptyChance = 0.08f, ClearingChance = 0.35f, JunctionChance = 0.35f;

    public sealed record Site(int X, int Z, Trail Trail, TerrainField.FlatSite Ground, IReadOnlyList<Piece> Pieces)
    {
        public Vector2 Center => new(Ground.X, Ground.Z);
    }

    private sealed record Region(IReadOnlyList<Trail> Trails, IReadOnlyList<Site> Sites);

    private readonly TerrainField _land;
    private readonly int _seed;
    private readonly ConcurrentDictionary<(int X, int Z), Lazy<Region>> _regions = new();
    /// <summary>The introductory path's clearing, if its trail reaches one (the first destination).</summary>
    public Site? First { get; }
    public Trail FirstTrail { get; }

    public AncientWorld(TerrainField land, Vector2 spawn, int seed)
    {
        _land = land.Capture(); _seed = seed;
        var first = Trail.Lay(_land, spawn + new Vector2(4f, 0f), 0f, seed);
        First = Destination(first, int.MinValue, int.MinValue);
        FirstTrail = First?.Trail ?? first;
    }

    public static int Cell(float x) => (int)MathF.Floor(x / CellSize);

    /// <summary>The trails of one region (their own only, not the neighbours').</summary>
    public IReadOnlyList<Trail> TrailsIn(int x, int z) => RegionAt(x, z).Trails;

    private Region RegionAt(int x, int z) => _regions.GetOrAdd((x, z), static (key, world) =>
        new Lazy<Region>(() => world.Generate(key.X, key.Z), LazyThreadSafetyMode.ExecutionAndPublication), this).Value;

    private Region Generate(int x, int z)
    {
        var trails = new List<Trail>();
        var sites = new List<Site>();
        if (R(x, z, 0) < EmptyChance) return new Region(trails, sites);
        int count = 2 + (int)(R(x, z, 9) * 3f); // 2 to 4 paths a region
        for (int k = 0; k < count; k++)
        {
            int salt = 20 + k * 16;
            var start = new Vector2(x + 0.1f + 0.8f * R(x, z, salt), z + 0.1f + 0.8f * R(x, z, salt + 1)) * CellSize;
            float heading = R(x, z, salt + 2) * MathF.Tau;
            // Some start on a path already laid here: they meet, then cross or part again.
            if (trails.Count > 0 && R(x, z, salt + 3) < JunctionChance)
            {
                var host = trails[(int)(R(x, z, salt + 4) * trails.Count) % trails.Count];
                int at = (int)(host.Points.Count * float.Lerp(0.2f, 0.8f, R(x, z, salt + 5)));
                var along = host.Points[Math.Min(at + 1, host.Points.Count - 1)] - host.Points[Math.Max(at - 1, 0)];
                start = host.Points[at];
                heading = MathF.Atan2(along.Y, along.X) + (R(x, z, salt + 6) - 0.5f) * 2f;
            }
            if (_land.Height(start.X, start.Y) < TerrainField.WaterLevel + 2f) continue;
            float length = float.Lerp(MinLength, MaxLength, R(x, z, salt + 7));
            float drift = float.Lerp(0.15f, 1.05f, R(x, z, salt + 8));
            float scale = float.Lerp(0.6f, 1.6f, R(x, z, salt + 10));
            var trail = Trail.Lay(_land, start, heading, unchecked(_seed + x * 7919 + z * 104729 + k * 31), length, drift, scale);
            // Too short to be a path: the ground ahead was not walkable for long.
            if (trail.Points.Count * Trail.Step < MinKept) continue;
            // The introductory path owns its neighbourhood.
            if (Overlaps(trail, FirstTrail, 45f)) continue;
            if (R(x, z, salt + 11) < ClearingChance && Destination(trail, x, z) is { } site)
            {
                sites.Add(site);
                trail = site.Trail;
            }
            trails.Add(trail);
        }
        return new Region(trails, sites);
    }

    private static bool Overlaps(Trail a, Trail b, float margin) =>
        a.Min.X < b.Max.X + margin && a.Max.X > b.Min.X - margin && a.Min.Y < b.Max.Y + margin && a.Max.Y > b.Min.Y - margin;

    /// <summary>The first place along the trail (from its far end, back) with dry, nearly flat ground round it: a clearing there.</summary>
    private Site? Destination(Trail trail, int x, int z)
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

    // The regions round a point: a trail reaches at most MaxLength, less than one region.
    private IEnumerable<Region> Around(float x, float z)
    {
        for (int cz = Cell(z) - 1; cz <= Cell(z) + 1; cz++)
        for (int cx = Cell(x) - 1; cx <= Cell(x) + 1; cx++)
            yield return RegionAt(cx, cz);
    }

    private static bool Near(Site? site, float x, float z, float radius) => site is not null &&
        Vector2.DistanceSquared(site.Center, new Vector2(x, z)) < radius * radius;

    private bool AnyClearing(float x, float z, float radius)
    {
        if (Near(First, x, z, radius)) return true;
        foreach (var region in Around(x, z))
            foreach (var site in region.Sites)
                if (Near(site, x, z, radius)) return true;
        return false;
    }

    public TerrainField.FlatSite? GroundAt(float x, float z)
    {
        if (Near(First, x, z, ClearingRadius)) return First!.Ground;
        foreach (var region in Around(x, z))
            foreach (var site in region.Sites)
                if (Near(site, x, z, ClearingRadius)) return site.Ground;
        return null;
    }

    public bool Cleared(float x, float z) => AnyClearing(x, z, ClearingRadius + 5f);
    public bool Covers(float x, float z) => AnyClearing(x, z, 13.5f);

    public float Wear(float x, float z)
    {
        float wear = 0f;
        foreach (var region in Around(x, z))
            foreach (var trail in region.Trails)
                if (Inside(trail, x, z)) wear = MathF.Max(wear, trail.Wear(x, z));
        return wear;
    }

    public float Bare(float x, float z)
    {
        float bare = 0f;
        foreach (var region in Around(x, z))
            foreach (var trail in region.Trails)
                if (Inside(trail, x, z)) bare = MathF.Max(bare, trail.Bare(x, z));
        return bare;
    }

    public float Distance(float x, float z)
    {
        float distance = float.PositiveInfinity;
        foreach (var region in Around(x, z))
            foreach (var trail in region.Trails)
                distance = MathF.Min(distance, trail.Distance(x, z));
        return distance;
    }

    public float Verge(float x, float z)
    {
        float verge = 1f;
        foreach (var region in Around(x, z))
            foreach (var trail in region.Trails)
                if (Inside(trail, x, z)) verge = MathF.Min(verge, trail.Verge(x, z));
        // Next to a clearing the meadow stays short, as the clearing's own ground.
        var site = Near(First, x, z, ClearingRadius) ? First : null;
        foreach (var region in Around(x, z))
            foreach (var s in region.Sites)
                if (site is null && Near(s, x, z, ClearingRadius)) site = s;
        if (site is null) return verge;
        float t = Math.Clamp((Vector2.Distance(site.Center, new(x, z)) - 16f) / 12f, 0f, 1f);
        return MathF.Min(verge, float.Lerp(0.18f, 1f, t * t * (3f - 2f * t)));
    }

    private static bool Inside(Trail t, float x, float z) => x >= t.Min.X && x <= t.Max.X && z >= t.Min.Y && z <= t.Max.Y;

    /// <summary>The clearings whose centre is within <paramref name="radius"/> of a point.</summary>
    public IEnumerable<Site> Near(Vector2 eye, float radius)
    {
        if (Near(First, eye.X, eye.Y, radius)) yield return First!;
        for (int z = Cell(eye.Y - radius); z <= Cell(eye.Y + radius); z++)
        for (int x = Cell(eye.X - radius); x <= Cell(eye.X + radius); x++)
            foreach (var site in RegionAt(x, z).Sites)
                if (Near(site, eye.X, eye.Y, radius)) yield return site;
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
