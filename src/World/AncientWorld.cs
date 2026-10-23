using System.Collections.Concurrent;
using System.Numerics;

namespace Alone.World;

/// <summary>
/// The old paths of the world: a network over every region of <see cref="CellSize"/> metres. Each
/// region has a joining point (seeded, on grass and dry land). A path runs from each joining point to
/// the next one along its row, so every row is a line of paths; and every other joining point has a
/// path down to the row below, so the rows are joined by a ladder. No joining point has more than
/// three paths and none fewer than two, so no path ends in nothing and no star forms. The paths keep
/// to ground with grass or trees, keep off water and the shores of lakes, and a path that cannot go
/// on is left out rather than cut across water. Some joining points are empty clearings
/// (<see cref="Site"/>). The introductory path (<see cref="FirstTrail"/>) is apart from the network.
/// Built only from the unmodified land: regions and paths are lazy, and safe to query from mesh
/// workers. A path reaches at most one region past its ends, so a point is shaped by the paths of
/// its own region and the eight round it.
/// </summary>
public sealed class AncientWorld
{
    public const float CellSize = 512f, ClearingRadius = 28f;
    private const float ClearingChance = 0.3f, DownChance = 0.6f;
    // The bows a path to a joining point tries in turn: its own first, then the other side, then wider and none.
    private static readonly float[] BowTries = [1f, -1f, 2.2f, -2.2f, 0f];
    // The paths of a joining point: along its row to the right, and down to the row below.
    private static readonly (int Dx, int Dz)[] Links = [(1, 0), (0, 1)];

    public sealed record Site(int X, int Z, Trail Trail, TerrainField.FlatSite Ground, IReadOnlyList<Piece> Pieces)
    {
        public Vector2 Center => new(Ground.X, Ground.Z);
    }

    // The paths touching a region's joining point (the four leaving it and the four arriving), and its clearing.
    private sealed record Region(IReadOnlyList<Trail> Trails, Site? Clearing);

    private readonly TerrainField _land;
    private readonly int _seed;
    private readonly ConcurrentDictionary<(int X, int Z, int Link), Lazy<Trail?>> _links = new();
    private readonly ConcurrentDictionary<(int X, int Z), Lazy<Region>> _regions = new();
    /// <summary>The introductory path has no clearing of its own now (it joins the network or fades out).</summary>
    public Site? First => null;
    public Trail FirstTrail { get; }

    public AncientWorld(TerrainField land, Vector2 spawn, int seed)
    {
        _land = land.Capture(); _seed = seed;
        // The introductory path keeps its shape, and is carried on at both ends to the nearest joining points
        // (a different one each way), fading out where it cannot get there.
        var intro = Trail.Lay(_land, spawn + new Vector2(4f, 0f), 0f, seed);
        var endJoint = NearestJoint(intro.Points[^1]);
        FirstTrail = intro.Extended(_land, NearestJoint(intro.Points[0], endJoint), endJoint, Passable, seed);
    }

    public static int Cell(float x) => (int)MathF.Floor(x / CellSize);

    /// <summary>The joining point of a region: the first of a few seeded spots that is on grass and dry land, or null (a region with none has no paths).</summary>
    private Vector2? FindJoint(int x, int z)
    {
        for (int k = 0; k < 8; k++)
        {
            var at = new Vector2(x + 0.15f + 0.7f * R(x, z, 100 + 2 * k), z + 0.15f + 0.7f * R(x, z, 101 + 2 * k)) * CellSize;
            if (Passable(at)) return at;
        }
        return null;
    }

    /// <summary>The joining point nearest a point, within two regions of it, other than <paramref name="except"/> (null: none).</summary>
    private Vector2? NearestJoint(Vector2 p, Vector2? except = null)
    {
        Vector2? best = null;
        float bestDistance = float.PositiveInfinity;
        for (int z = Cell(p.Y) - 2; z <= Cell(p.Y) + 2; z++)
        for (int x = Cell(p.X) - 2; x <= Cell(p.X) + 2; x++)
            if (FindJoint(x, z) is { } joint && joint != except && Vector2.Distance(joint, p) < bestDistance)
                (best, bestDistance) = (joint, Vector2.Distance(joint, p));
        return best;
    }

    /// <summary>Whether a region has a joining point (and so paths).</summary>
    public bool HasJoint(int x, int z) => FindJoint(x, z) is not null;

    /// <summary>The joining point of a region (for a region without one: the middle, where no path goes).</summary>
    public Vector2 Joint(int x, int z) => FindJoint(x, z) ?? new Vector2(x + 0.5f, z + 0.5f) * CellSize;

    // Passability is asked for many points that lie close together: it is kept per 2 m square (judged at its middle).
    private readonly ConcurrentDictionary<(int X, int Z), bool> _passable = new();

    /// <summary>Whether a path may go over a point (see <see cref="PassableAt"/>), from the kept answer of its 2 m square.</summary>
    private bool Passable(Vector2 p) => _passable.GetOrAdd(((int)MathF.Floor(p.X / 2f), (int)MathF.Floor(p.Y / 2f)),
        static (key, world) => world.PassableAt(new Vector2((key.X + 0.5f) * 2f, (key.Z + 0.5f) * 2f)), this);

    /// <summary>Whether a path may go over a point: dry well above the water, round it too, with grass or trees.</summary>
    private bool PassableAt(Vector2 p)
    {
        if (_land.Height(p.X, p.Y) < TerrainField.WaterLevel + 4f) return false;
        // A path's wear reaches about 7 m from its line: the ground that far round must be dry too.
        for (int k = 0; k < 8; k++)
        {
            float a = k * MathF.PI * 0.25f;
            if (_land.Height(p.X + 8f * MathF.Cos(a), p.Y + 8f * MathF.Sin(a)) < TerrainField.WaterLevel + 1.5f) return false;
        }
        return GroundMaterials.GrassDensity(p.X, p.Y) > 0.6f && GroundMaterials.GrassCover(p.X, p.Y) > 0.35f;
    }

    /// <summary>Whether this region's joining point has a path down to the row below (every other one, as a matching).</summary>
    private bool HasDown(int x, int z) => ((x + z) & 1) == 0 && R(x, z, 60) < DownChance;

    /// <summary>The paths touching a region's joining point (each path is also in its neighbour's list).</summary>
    public IReadOnlyList<Trail> TrailsIn(int x, int z) => RegionAt(x, z).Trails;

    private Region RegionAt(int x, int z) => _regions.GetOrAdd((x, z), static (key, world) =>
        new Lazy<Region>(() => world.Generate(key.X, key.Z), LazyThreadSafetyMode.ExecutionAndPublication), this).Value;

    // A path from a joining point (link 0: along the row; link 1: down), or null where it is not there.
    private Trail? LinkAt(int x, int z, int link)
    {
        if (link == 1 && !HasDown(x, z)) return null;
        return _links.GetOrAdd((x, z, link), static (key, world) =>
            new Lazy<Trail?>(() => world.LayLink(key.X, key.Z, key.Link), LazyThreadSafetyMode.ExecutionAndPublication), this).Value;
    }

    private Trail? LayLink(int x, int z, int link)
    {
        var (dx, dz) = Links[link];
        var own = FindJoint(x, z);
        var next = FindJoint(x + dx, z + dz);
        if (own is null && next is null) return null;
        // A path between two joining points runs from one to the other. Next to a cell without one, the path
        // starts at the joining point it has and fades out towards the middle of that cell, where the ground
        // gives out: it never ends in the open.
        bool reaches = own is not null && next is not null;
        var from = own ?? next!.Value;
        var to = own is not null ? next ?? Joint(x + dx, z + dz) : Joint(x, z);
        // Its own width and seed, so no two paths are alike.
        float scale = float.Lerp(0.7f, 1.4f, R(x, z, 40 + link));
        // Where the straight way is blocked (a lake, bare ground), other bows of the same path are tried, to
        // the other side and wider or none. A path that still cannot reach its point stays as far as it got,
        // fading out into the ground there: it never ends in the open, nor on the water.
        float heading = MathF.Atan2(to.Y - from.Y, to.X - from.X);
        int seed = unchecked(_seed + x * 7919 + z * 104729 + link * 31);
        Trail? furthest = null;
        foreach (float bow in BowTries)
        {
            var trail = Trail.Lay(_land, from, heading, seed, Vector2.Distance(from, to) * 1.6f + 40f, 0.25f, scale, to, Passable, bow, reachesJoint: reaches);
            if (trail.Reached) return trail;
            if (furthest is null || trail.Points.Count > furthest.Points.Count) furthest = trail;
        }
        return furthest;
    }

    private Region Generate(int x, int z)
    {
        var trails = new List<Trail>();
        // Along the row: to the right, and from the left. Down: from here, and from above.
        AddIfPresent(trails, LinkAt(x, z, 0));
        AddIfPresent(trails, LinkAt(x - 1, z, 0));
        AddIfPresent(trails, LinkAt(x, z, 1));
        AddIfPresent(trails, LinkAt(x, z - 1, 1));
        Site? clearing = null;
        if (trails.Count > 0 && R(x, z, 50) < ClearingChance && Flat(Joint(x, z)) is { } ground)
            clearing = new Site(x, z, trails[0], ground, Array.Empty<Piece>());
        return new Region(trails, clearing);
    }

    private static void AddIfPresent(List<Trail> trails, Trail? trail)
    {
        if (trail is not null) trails.Add(trail);
    }

    private TerrainField.FlatSite? Flat(Vector2 at)
    {
        float low = float.MaxValue, high = float.MinValue, sum = 0f; int count = 0;
        for (int dz = -3; dz <= 3; dz++)
        for (int dx = -3; dx <= 3; dx++)
        {
            if (dx * dx + dz * dz > 10) continue;
            float h = _land.Height(at.X + dx * 9f, at.Y + dz * 9f);
            low = MathF.Min(low, h); high = MathF.Max(high, h); sum += h; count++;
        }
        if (low < TerrainField.WaterLevel + 1.5f || high - low > 6f) return null;
        return new TerrainField.FlatSite(at.X, at.Y, 15f, ClearingRadius, sum / count);
    }

    // The regions round a point: a path reaches at most one region from the point's own, so these hold them all.
    // The map asks for points that lie in the same few cells one after another, so the last nine are kept
    // per thread (the cache is only trusted for the same world).
    private sealed class Around9
    {
        public AncientWorld? Owner;
        public int X, Z;
        public readonly Region[] Regions = new Region[9];
    }
    [ThreadStatic] private static Around9? _around;

    private Region[] Around(float x, float z)
    {
        int cx = Cell(x), cz = Cell(z);
        var cache = _around ??= new Around9();
        if (cache.Owner == this && cache.X == cx && cache.Z == cz) return cache.Regions;
        int i = 0;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
            cache.Regions[i++] = RegionAt(cx + dx, cz + dz);
        (cache.Owner, cache.X, cache.Z) = (this, cx, cz);
        return cache.Regions;
    }

    private static bool Near(Site? site, float x, float z, float radius) => site is not null &&
        Vector2.DistanceSquared(site.Center, new Vector2(x, z)) < radius * radius;

    private bool AnyClearing(float x, float z, float radius)
    {
        if (Near(First, x, z, radius)) return true;
        foreach (var region in Around(x, z))
            if (Near(region.Clearing, x, z, radius)) return true;
        return false;
    }

    public TerrainField.FlatSite? GroundAt(float x, float z)
    {
        if (Near(First, x, z, ClearingRadius)) return First!.Ground;
        foreach (var region in Around(x, z))
            if (Near(region.Clearing, x, z, ClearingRadius)) return region.Clearing!.Ground;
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
                if (Inside(trail, x, z)) distance = MathF.Min(distance, trail.Distance(x, z));
        return distance;
    }

    public float Verge(float x, float z)
    {
        float verge = 1f;
        foreach (var region in Around(x, z))
            foreach (var trail in region.Trails)
                if (Inside(trail, x, z)) verge = MathF.Min(verge, trail.Verge(x, z));
        // Next to a clearing the meadow stays short, as the clearing's own ground.
        Site? site = Near(First, x, z, ClearingRadius) ? First : null;
        foreach (var region in Around(x, z))
            if (site is null && Near(region.Clearing, x, z, ClearingRadius)) site = region.Clearing;
        if (site is null) return verge;
        float t = Math.Clamp((Vector2.Distance(site.Center, new(x, z)) - 16f) / 12f, 0f, 1f);
        return MathF.Min(verge, float.Lerp(0.18f, 1f, t * t * (3f - 2f * t)));
    }

    /// <summary>The paths (the introductory one too) that come within <paramref name="radius"/> of a point, by their boxes, into <paramref name="into"/>.</summary>
    public void TrailsNear(Vector2 p, float radius, List<Trail> into)
    {
        into.Clear();
        if (Reaches(FirstTrail)) into.Add(FirstTrail);
        // (A path reaches at most one region past its ends: the regions round the box are enough.)
        for (int z = Cell(p.Y - radius) - 1; z <= Cell(p.Y + radius) + 1; z++)
        for (int x = Cell(p.X - radius) - 1; x <= Cell(p.X + radius) + 1; x++)
            foreach (var trail in RegionAt(x, z).Trails)
                if (Reaches(trail) && !into.Contains(trail)) into.Add(trail);

        bool Reaches(Trail t) => p.X >= t.Min.X - radius && p.X <= t.Max.X + radius && p.Y >= t.Min.Y - radius && p.Y <= t.Max.Y + radius;
    }

    private static bool Inside(Trail t, float x, float z) => x >= t.Min.X && x <= t.Max.X && z >= t.Min.Y && z <= t.Max.Y;

    /// <summary>The clearings whose centre is within <paramref name="radius"/> of a point.</summary>
    public IEnumerable<Site> Near(Vector2 eye, float radius)
    {
        if (Near(First, eye.X, eye.Y, radius)) yield return First!;
        for (int z = Cell(eye.Y - radius); z <= Cell(eye.Y + radius); z++)
        for (int x = Cell(eye.X - radius); x <= Cell(eye.X + radius); x++)
            if (RegionAt(x, z).Clearing is { } site && Near(site, eye.X, eye.Y, radius)) yield return site;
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
