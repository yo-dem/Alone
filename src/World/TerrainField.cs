using System.Collections.Concurrent;
using System.Numerics;

namespace Alone.World;

/// <summary>
/// The shape of the land, in metres. Pure and thread-safe, so terrain meshes can be built on
/// background threads. The land is a continuous surface of soft slopes (<see cref="Height"/>):
/// each biome's own shape (dunes in the desert, a gentle plain in the prairie, rolling hills,
/// islets in the sea, snowy hills), blended by the biomes' shares, with lakes and deep basins under
/// the water. (Until the TestPersona branch, 15 October 2026, it was cut into 2 m tiles at half-metre
/// layers, and rock spires of blocks stood on it.)
/// </summary>
public sealed class TerrainField
{
    /// <summary>Height of the sea and lakes: everything below is under water.</summary>
    public const float WaterLevel = 14.8f;

    /// <summary>The finest grid the land is drawn and planted on (metres).</summary>
    public const float TileSize = 2f;

    // Below the water the land drops this many times faster than above, so beaches stay gentle
    // but a few metres out the water is deep enough to swim.
    private const float DepthScale = 3f;

    // Lakes (see Lakes): at most one per cell of LakeCell (a share LakeChance of them, by biome),
    // on low and middling land. Each has a
    // wobbly shore LakeRadius across, banks sloping gently down to it over LakeBank metres, and a
    // floor that sinks toward its middle (then DepthScale deepens it further, like all water).
    private const float LakeCell = 400f;
    private const float LakeMinRadius = 40f, LakeMaxRadius = 120f;
    private const float LakeBank = 130f;
    private const float LakeMinDepth = 4f, LakeMaxDepth = 16f;

    private readonly PerlinNoise _continent;
    private readonly PerlinNoise _hills;
    private readonly PerlinNoise _warp;
    private readonly PerlinNoise _dunes;
    private readonly PerlinNoise _detail;
    private readonly PerlinNoise _lakes;
    private readonly PerlinNoise _mountains;
    private readonly int _seed;
    public AncientWorld? Antiquities { get; set; }
    /// <summary>
    /// A place levelled for something built on it (a village, 16 October 2026): flat at
    /// <paramref name="Level"/> within <paramref name="Inner"/> metres of (X, Z), meeting the land
    /// smoothly by <paramref name="Outer"/>.
    /// </summary>
    public readonly record struct FlatSite(float X, float Z, float Inner, float Outer, float Level);
    private FlatSite[] _sites = [];
    public IReadOnlyList<FlatSite> Sites => Volatile.Read(ref _sites);
    public void SetSites(IEnumerable<FlatSite> sites) => Volatile.Write(ref _sites, sites.ToArray());
    /// <summary>The levelled site at (x, z) besides those set, if any (the towers of the world: <see cref="TowerField.SiteAt"/>, known from the seed wherever asked).</summary>
    public Func<float, float, FlatSite?>? MoreSites { get; set; }

    /// <summary>A consistent view for a background build, independent of the next change to the world.</summary>
    public TerrainField Capture() => new(this);
    private TerrainField(TerrainField source)
    {
        _seed = source._seed;
        _continent = source._continent; _hills = source._hills; _warp = source._warp;
        _dunes = source._dunes; _detail = source._detail; _lakes = source._lakes; _mountains = source._mountains;
        _lakeCells = source._lakeCells;
        _sites = source._sites;
        MoreSites = source.MoreSites;
        Antiquities = source.Antiquities;
    }
    public TerrainField(int seed)
    {
        _seed = seed;
        _continent = new PerlinNoise(seed);
        _hills = new PerlinNoise(seed + 1);
        _warp = new PerlinNoise(seed + 2);
        _dunes = new PerlinNoise(seed + 3);
        _detail = new PerlinNoise(seed + 4);
        _lakes = new PerlinNoise(seed + 5);
        _mountains = new PerlinNoise(seed + 6);
    }

    /// <summary>Height of the land at (x, z).</summary>
    public float Height(float x, float z) => SmoothHeight(x, z);

    /// <summary>(x, z) and the height of the land there.</summary>
    public (float X, float Z, float Height) At(float x, float z) => (x, z, Height(x, z));

    /// <summary>
    /// The surface of the land: each biome has its own shape, and the land is their blend by the
    /// biomes' shares (<see cref="GroundMaterials.Biomes"/>), so one turns into the next gradually.
    /// The desert: dunes on gentle swells, raised dry above the water. The prairie: a wide, gently
    /// rolling plain. The hills: tall rolling hills. The snowy lands: hills as tall, a little higher.
    /// The islands: sea everywhere but islets (<see cref="IslandShape"/>). Lakes are scooped out of
    /// the result, mostly in the prairie and the hills.
    /// </summary>
    public float SmoothHeight(float x, float z)
    {
        float h = NaturalHeight(x, z);
        foreach (var site in Volatile.Read(ref _sites))
        {
            float dx = x - site.X, dz = z - site.Z, d2 = dx * dx + dz * dz;
            if (d2 >= site.Outer * site.Outer) continue;
            float t = Math.Clamp((MathF.Sqrt(d2) - site.Inner) / (site.Outer - site.Inner), 0f, 1f);
            h = float.Lerp(site.Level, h, t * t * (3f - 2f * t));
        }
        if (MoreSites?.Invoke(x, z) is { } more)
        {
            float dx = x - more.X, dz = z - more.Z;
            float t = Math.Clamp((MathF.Sqrt(dx * dx + dz * dz) - more.Inner) / (more.Outer - more.Inner), 0f, 1f);
            h = float.Lerp(more.Level, h, t * t * (3f - 2f * t));
        }
        return h;
    }

    /// <summary>The procedural surface, including the clearings of the antiquities.</summary>
    public float NaturalHeight(float x, float z)
    {
        float h = BaseHeight(x, z);
        if (Antiquities?.GroundAt(x, z) is { } ancient)
        {
            float distance = Vector2.Distance(new(x, z), new(ancient.X, ancient.Z));
            h = float.Lerp(ancient.Level, h, Smooth(ancient.Inner, ancient.Outer, distance));
        }
        return h;
    }

    public float BaseHeight(float x, float z)
    {
        var b = GroundMaterials.Biomes(x, z);
        // Large, slow swells of the land.
        float continent = _continent.Fractal(x * 0.0006f, z * 0.0006f, 3);
        // Hills, with their coordinates bent by another noise so they flow instead of looking like
        // a regular grid of bumps.
        float wx = _warp.Fractal(x * 0.0025f, z * 0.0025f, 2) * 90f;
        float wz = _warp.Fractal(x * 0.0025f + 31.7f, z * 0.0025f - 17.3f, 2) * 90f;
        float hills = _hills.Fractal((x + wx) * 0.004f, (z + wz) * 0.004f, 5);
        // Long rounded dune ridges.
        float duneNoise = _dunes.Fractal(x * 0.006f + hills * 0.3f, z * 0.0025f, 3);
        float dune = 1f - MathF.Sqrt(duneNoise * duneNoise + 0.02f); // rounded crest, no sharp ridge
        dune *= dune;

        float h = 0f;
        if (b.Desert > 0f) h += b.Desert * (28f + continent * 18f + hills * 14f + dune * 14f);
        if (b.Prairie > 0f) h += b.Prairie * (26f + continent * 8f + hills * 6f + dune * 1.5f); // above the shore sand (19.5 m)
        if (b.Hills > 0f) h += b.Hills * (28f + continent * 28f + hills * 36f);
        if (b.Snow > 0f) h += b.Snow * (31f + continent * 26f + hills * 36f);
        if (b.Islands > 0f) h += b.Islands * IslandShape(x, z, hills, dune);
        h += MountainLift(x, z, wx, wz);
        h = Lakes(x, z, h);

        h += _detail.Fractal(x * 0.05f, z * 0.05f, 2) * 0.4f;
        if (h < WaterLevel) h = WaterLevel - (WaterLevel - h) * DepthScale;
        return h;
    }

    // Mountains (24 October 2026, the user's wish: "delle vere e proprie montagne che rendano il paesaggio
    // più naturale", snow on the highest): ranges where a slow noise (MountainScale) rises over
    // MountainFrom, full by MountainFull, whatever the biome (out of the sea they are mountain islands:
    // tied to the biomes' borders, a few tens of metres wide, they rose in walls). Inside, the land climbs
    // MountainFoot plus up to MountainHeight of ridges: ridged noise (1 − |noise|, rounded by RidgeRound,
    // squared; RidgeOctaves of RidgeScale, each RidgeGain of the one before, bent a little by the hills'
    // warp) makes crests and valleys between them; the share squared gives long foothills. Steeper than
    // that (four octaves, narrower ridges, 230 m) the flanks were walls. Snow on the peaks is the
    // shader's (snowCover, from SnowLine up): nothing in the simulation knows of it.
    private const float MountainScale = 0.00032f, MountainFrom = 0.04f, MountainFull = 0.4f;
    private const float MountainFoot = 25f, MountainHeight = 430f, RidgeScale = 0.001f, RidgeRound = 0.03f, RidgeWarp = 0.35f, RidgeGain = 0.4f, PeakSharpness = 1.4f;
    private const int RidgeOctaves = 3;

    /// <summary>
    /// How far the life of the warm lands gives way at a point of the land (0 to 1): the climate of the
    /// heights (<see cref="GroundMaterials.Cool"/>), and in and by the mountain ranges whatever the height
    /// (25 October 2026, the user: "vedo ancora palme vicino alle montagne. Non dovrebbero essercene"),
    /// where the hills of a range grow into mountains. The rule every living thing follows.
    /// </summary>
    public float Cool(float x, float z, float y) => MathF.Max(GroundMaterials.Cool(x, z, y),
        Smooth(MountainCoolFrom, MountainCoolWhole, MountainShare(x, z)));
    // (Of a range's share: half the land has a little of one, but below MountainCoolFrom it is low hills; from
    // MountainCoolWhole on, about 30% of the land, the mountains rise.)
    private const float MountainCoolFrom = 0.1f, MountainCoolWhole = 0.25f;

    /// <summary>How much of a mountain range (x, z) is in, 0 to 1.</summary>
    public float MountainShare(float x, float z) =>
        Smooth(MountainFrom, MountainFull, _mountains.Fractal(x * MountainScale + 71.3f, z * MountainScale - 38.9f, 2));

    private float MountainLift(float x, float z, float wx, float wz)
    {
        float share = MountainShare(x, z);
        if (share <= 0f) return 0f;
        float ridges = 0f, amplitude = 1f, frequency = RidgeScale, norm = 0f, weight = 1f;
        for (int i = 0; i < RidgeOctaves; i++)
        {
            float n = _mountains.Noise((x + RidgeWarp * wx) * frequency - 13.7f, (z + RidgeWarp * wz) * frequency + 51.2f);
            float r = 1f - MathF.Sqrt(n * n + RidgeRound); // (a rounded crest: a bare |n| made a knife edge steeper than any slope)
            r = MathF.Max(r, 0f);
            r *= r;
            // (The finer crests ride on the higher ground of the coarser: the peaks are sharp, the valleys smooth.)
            ridges += r * amplitude * weight;
            weight = Math.Clamp(r * 1.3f, 0f, 1f);
            norm += amplitude;
            amplitude *= RidgeGain;
            frequency *= 2.1f;
        }
        ridges = MathF.Pow(ridges / norm, PeakSharpness); // (the peaks stand out of the ranges; the valleys stay gentle)
        return share * share * (MountainFoot + ridges * MountainHeight);
    }

    /// <summary>
    /// The islands: sea everywhere but where the island noise rises above the coast line; each
    /// islet has a shallow shelf, dune-rippled sandy shores, and rises gently to wooded hills.
    /// </summary>
    private float IslandShape(float x, float z, float hills, float dune)
    {
        float inland = GroundMaterials.Inland(x, z);
        if (inland < 0f) return WaterLevel - 0.6f + inland * 4f; // the shelf, then deep water (DepthScale below)
        float shore = 1f - Smooth(0.2f, 0.8f, inland);
        return WaterLevel - 0.6f + inland * 3.5f + (hills + 0.4f) * 7f * Smooth(0.2f, 1.2f, inland) + dune * 2.5f * shore * Smooth(0f, 0.15f, inland); // (the dunes grow from the coast line: whole there, they made a step of up to 2.5 m)
    }

    /// <summary>
    /// Normal of the smooth surface, from central differences <paramref name="epsilon"/> metres apart:
    /// how steep the land is around a point.
    /// </summary>
    public Vector3 Normal(float x, float z, float epsilon = 1f)
    {
        float dx = SmoothHeight(x + epsilon, z) - SmoothHeight(x - epsilon, z);
        float dz = SmoothHeight(x, z + epsilon) - SmoothHeight(x, z - epsilon);
        return Vector3.Normalize(new Vector3(-dx, 2 * epsilon, -dz));
    }

    /// <summary>
    /// First point where a ray meets the ground, within <paramref name="maxDistance"/>: small steps
    /// until the ray dips below the surface, then a bisection to pin the crossing down.
    /// </summary>
    public bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out Vector3 hit)
    {
        const float step = 0.1f;
        float previous = 0;
        for (float t = step; t <= maxDistance; t += step)
        {
            var p = origin + direction * t;
            if (p.Y > Height(p.X, p.Z)) { previous = t; continue; }

            float lo = previous, hi = t;
            for (int i = 0; i < 12; i++)
            {
                float mid = (lo + hi) * 0.5f;
                var m = origin + direction * mid;
                if (m.Y > Height(m.X, m.Z)) lo = mid; else hi = mid;
            }
            hit = origin + direction * hi;
            return true;
        }
        hit = default;
        return false;
    }

    /// <summary>
    /// Scoops lakes out of the land at height <paramref name="h"/>: the ground sinks gently to just
    /// under the water at the shore, then drops to a floor deeper toward the middle.
    /// </summary>
    private float Lakes(float x, float z, float h)
    {
        int cx = (int)MathF.Floor(x / LakeCell), cz = (int)MathF.Floor(z / LakeCell);
        float bank = 0, floor = 0;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            if (!MayReach(x, z, cx + dx, cz + dz, LakeCell, LakeReach)) continue;
            if (LakeIn(cx + dx, cz + dz) is not var (px, pz, hash)) continue;
            float radius = LakeMinRadius + (LakeMaxRadius - LakeMinRadius) * ((hash >> 24) & 0xF) / 15f;
            float ox = x - px, oz = z - pz;
            float r = MathF.Sqrt(ox * ox + oz * oz);
            if (r >= (radius + LakeBank) * 1.4f) continue;

            // A wobbly shore: the distance is measured against a radius that changes around the
            // lake (noise sampled on a circle, so it wraps seamlessly).
            float cos = r > 1e-3f ? ox / r : 1f, sin = r > 1e-3f ? oz / r : 0f;
            float seed = (hash & 0xFF) * 0.53f;
            float wobble = 1f + 0.3f * _lakes.Noise(cos * 1.3f + seed, sin * 1.3f - seed)
                              + 0.12f * _lakes.Noise(cos * 3.1f - seed, sin * 3.1f + seed);
            float d = r / wobble;
            float depth = LakeMinDepth + (LakeMaxDepth - LakeMinDepth) * ((hash >> 28) & 0xF) / 15f;
            bank = MathF.Max(bank, Smooth(radius + LakeBank, radius, d));
            floor = MathF.Max(floor, Smooth(radius, radius * 0.6f, d) * depth); // (deep from 60% of the radius in: 25% left most of the lake a shallow shelf)
        }
        if (bank <= 0) return h;
        // Only ever lowers the land (the sea floor stays where it is).
        float shore = WaterLevel - 1f;
        if (h > shore) h += (shore - h) * bank;
        return h - floor;
    }

    // The lake of a lake cell, if it has one: its centre and the hash its size and shape come from.
    // A share of the cells hold one, by the biomes there: many in the prairie and the hills, some in
    // the snowy lands, hardly any in the desert, none among the islands (all sea); and none up in
    // the high lands, where the banks would have to be cliffs. Cached: every height looks at nine.
    private (float X, float Z, uint Hash)? LakeIn(int cx, int cz) => _lakeCells.GetOrAdd((cx, cz), static (key, field) =>
    {
        uint hash = field.Hash(key.X + 9001, key.Z - 4507);
        float px = (key.X + 0.2f + 0.6f * ((hash >> 8) & 0xFF) / 255f) * LakeCell;
        float pz = (key.Z + 0.2f + 0.6f * ((hash >> 16) & 0xFF) / 255f) * LakeCell;
        var b = GroundMaterials.Biomes(px, pz);
        float chance = 0.6f * b.Prairie + 0.55f * b.Hills + 0.35f * b.Snow + 0.02f * b.Desert;
        if ((hash & 0xFFFF) / 65536f > chance || field._continent.Fractal(px * 0.0006f, pz * 0.0006f, 3) > 0.2f
            || field.NearMountains(px, pz)) return null; // (nor where its banks would cut into a mountain)
        return (px, pz, hash);
    }, this);

    private readonly ConcurrentDictionary<(int X, int Z), (float X, float Z, uint Hash)?> _lakeCells = new();

    // Whether any mountain is within a lake's reach of (x, z): its banks would cut cliffs into the slopes.
    private bool NearMountains(float x, float z)
    {
        if (MountainShare(x, z) > 0f) return true;
        for (int k = 0; k < 12; k++)
        for (float r = LakeReach / 3f; r <= LakeReach + 1f; r += LakeReach / 3f)
            if (MountainShare(x + MathF.Cos(k * MathF.Tau / 12f) * r, z + MathF.Sin(k * MathF.Tau / 12f) * r) > 0f) return true;
        return false;
    }

    // The farthest a lake (its banks) reaches from its centre.
    private const float LakeReach = (LakeMaxRadius + LakeBank) * 1.4f;

    // Whether something centred in cell (cx, cz) and reaching `reach` could touch (x, z): the
    // centres lie in the middle 60% of their cells (see LakeIn), so most of the neighbours need
    // not be looked up (every height looks at up to nine cells).
    private static bool MayReach(float x, float z, int cx, int cz, float cell, float reach)
    {
        float dx = MathF.Max(MathF.Max((cx + 0.2f) * cell - x, x - (cx + 0.8f) * cell), 0f);
        float dz = MathF.Max(MathF.Max((cz + 0.2f) * cell - z, z - (cz + 0.8f) * cell), 0f);
        return dx * dx + dz * dz < reach * reach;
    }

    private static float Smooth(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    private uint Hash(int x, int z)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + z * 668265263 + _seed * 144269504);
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }
    }
}
