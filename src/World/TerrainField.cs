using System.Collections.Concurrent;
using System.Numerics;

namespace Alone.World;

/// <summary>
/// The shape of the land, in metres. Pure and thread-safe, so terrain meshes can be built on
/// background threads. The land is made of layers: square tiles <see cref="TileSize"/> wide, each
/// flat at a height that is a multiple of <see cref="LayerHeight"/>, with vertical walls between.
/// <see cref="SmoothHeight"/> is the continuous surface they are cut from: each biome's own shape
/// (dunes in the desert, a gentle plain in the prairie, rolling hills, islets in the sea, snowy
/// hills), blended by the biomes' shares, with lakes and deep basins under the water. Slopes are kept gentle
/// enough that neighbouring tiles almost always differ by one layer at most (walkable); larger steps
/// are rare. The rare rock spires are not part of it: they are built of stone blocks that can be dug
/// (see <see cref="SpireHeight"/> and Blocks.UpdateSpires), drawn far away by BlockRenderer as the same blocks.
/// </summary>
public sealed class TerrainField
{
    /// <summary>Height of the sea and lakes: everything below is under water. Between two layers,
    /// so no tile top lies exactly at the surface.</summary>
    public const float WaterLevel = 14.8f;

    public const float TileSize = 2f;
    public const float LayerHeight = 0.5f;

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

    private const float SpireCell = 180f;      // at most one spire per cell of this size
    private const float SpireChance = 0.45f; // in the heart of the desert

    private readonly PerlinNoise _continent;
    private readonly PerlinNoise _hills;
    private readonly PerlinNoise _warp;
    private readonly PerlinNoise _dunes;
    private readonly PerlinNoise _detail;
    private readonly PerlinNoise _lakes;
    private readonly int _seed;
    public TerrainField(int seed)
    {
        _seed = seed;
        _continent = new PerlinNoise(seed);
        _hills = new PerlinNoise(seed + 1);
        _warp = new PerlinNoise(seed + 2);
        _dunes = new PerlinNoise(seed + 3);
        _detail = new PerlinNoise(seed + 4);
        _lakes = new PerlinNoise(seed + 5);
    }

    // Along the shores the tiles are finer, so the waterline is less square: a 2 m tile whose
    // smooth height at its centre is within the half band of the water (HalfBelow under it,
    // HalfAbove over it: the land drops faster under the water, and its first steps show through)
    // is split into four half tiles (1 m), and a half tile within the quarter band into four
    // quarter tiles (0.5 m). Each takes the layer of the smooth height at its own centre. Pure,
    // like everything here. (Mirrored by fineTile in the terrain shader.)
    public const float HalfBelow = 4f, HalfAbove = 1f, QuarterBelow = 1.5f, QuarterAbove = 0.5f;

    private static bool Within(float smooth, float below, float above) => smooth > WaterLevel - below && smooth < WaterLevel + above;

    /// <summary>A flat tile of the land: its corner (x, z), its side and its height.</summary>
    public readonly record struct Tile(float X, float Z, float Size, float Height)
    {
        public Vector3 Center => new(X + Size / 2, Height, Z + Size / 2);
    }

    /// <summary>The tile (2 m, or finer by the shores) under (x, z).</summary>
    public Tile TileAt(float x, float z)
    {
        float x0 = MathF.Floor(x / TileSize) * TileSize, z0 = MathF.Floor(z / TileSize) * TileSize;
        return TileAt(x, z, SmoothHeight(x0 + TileSize / 2, z0 + TileSize / 2));
    }

    /// <summary>The tile under (x, z), given the smooth height at the centre of the 2 m tile there.</summary>
    public Tile TileAt(float x, float z, float smooth)
    {
        float x0 = MathF.Floor(x / TileSize) * TileSize, z0 = MathF.Floor(z / TileSize) * TileSize;
        if (!Within(smooth, HalfBelow, HalfAbove)) return new Tile(x0, z0, TileSize, Layer(smooth));
        const float half = TileSize / 2, quarter = TileSize / 4;
        if (x - x0 >= half) x0 += half;
        if (z - z0 >= half) z0 += half;
        smooth = SmoothHeight(x0 + quarter, z0 + quarter);
        if (!Within(smooth, QuarterBelow, QuarterAbove)) return new Tile(x0, z0, half, Layer(smooth));
        if (x - x0 >= quarter) x0 += quarter;
        if (z - z0 >= quarter) z0 += quarter;
        return new Tile(x0, z0, quarter, Layer(SmoothHeight(x0 + quarter / 2, z0 + quarter / 2)));
    }

    /// <summary>Height of the tile under (x, z): the smooth height at its centre, snapped to a layer.</summary>
    public float Height(float x, float z) => TileAt(x, z).Height;

    /// <summary>
    /// (x, z) moved inside its tile, away from the tile's edges by <paramref name="margin"/> (for a
    /// 2 m tile; less on the finer tiles of the shores), so what stands there sits on its flat top;
    /// and the tile's height.
    /// </summary>
    public (float X, float Z, float Height) InsideTile(float x, float z, float margin)
    {
        var tile = TileAt(x, z);
        margin *= tile.Size / TileSize;
        return (Math.Clamp(x, tile.X + margin, tile.X + tile.Size - margin), Math.Clamp(z, tile.Z + margin, tile.Z + tile.Size - margin), tile.Height);
    }

    /// <summary>The centre of the tile containing (x, z), at the tile's height.</summary>
    public Vector3 TileCenter(float x, float z) => TileAt(x, z).Center;

    /// <summary>A height snapped to the nearest layer.</summary>
    public static float Layer(float height) => MathF.Round(height / LayerHeight) * LayerHeight;

    /// <summary>
    /// The continuous surface the tiles are cut from: each biome has its own shape, and the land is their blend by the
    /// biomes' shares (<see cref="GroundMaterials.Biomes"/>), so one turns into the next gradually.
    /// The desert: dunes on gentle swells, raised dry above the water. The prairie: a wide, gently
    /// rolling plain. The hills: tall rolling hills. The snowy lands: hills as tall, a little higher.
    /// The islands: sea everywhere but islets (<see cref="IslandShape"/>). Lakes are scooped out of
    /// the result, mostly in the prairie and the hills. Under a rock spire, and a little round it,
    /// the land is level (<see cref="Spire.Base"/>, see <see cref="Levelled"/>).
    /// </summary>
    public float SmoothHeight(float x, float z) => Levelled(x, z, RawHeight(x, z));

    // How far round a spire's reach the land is level, and over how much more it eases back to its own shape.
    private const float SpireLevel = 4f, SpireEase = 10f;

    /// <summary>
    /// The land levelled under the rock spires (the user's wish, 14 October 2026: "i pinnacoli
    /// devono nascere su superfici perfettamente a livello, senza scalini"): within the spire's
    /// reach and <see cref="SpireLevel"/> beyond it, exactly at its base (a whole layer, so the
    /// tiles there are one flat floor); over <see cref="SpireEase"/> more, back to the land's shape.
    /// </summary>
    private float Levelled(float x, float z, float h)
    {
        int cx = (int)MathF.Floor(x / SpireCell), cz = (int)MathF.Floor(z / SpireCell);
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            if (!MayReach(x, z, cx + dx, cz + dz, SpireCell, SpireReach + SpireLevel + SpireEase) || SpireIn(cx + dx, cz + dz) is not { } spire) continue;
            float d = MathF.Sqrt((x - spire.X) * (x - spire.X) + (z - spire.Z) * (z - spire.Z)) - spire.Reach - SpireLevel;
            if (d >= SpireEase) continue;
            float t = Math.Clamp(d / SpireEase, 0f, 1f);
            h = float.Lerp(spire.Base, h, t * t * (3f - 2f * t));
        }
        return h;
    }

    // The land's own shape (before the spires level it).
    private float RawHeight(float x, float z)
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
        h = Lakes(x, z, h);

        h += _detail.Fractal(x * 0.05f, z * 0.05f, 2) * 0.4f;
        if (h < WaterLevel) h = WaterLevel - (WaterLevel - h) * DepthScale;
        return h;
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
        return WaterLevel - 0.6f + inland * 3.5f + (hills + 0.4f) * 7f * Smooth(0.2f, 1.2f, inland) + dune * 2.5f * shore;
    }

    /// <summary>
    /// Normal of the smooth surface, from central differences <paramref name="epsilon"/> metres apart:
    /// how steep the land is around a point (tile tops themselves are flat).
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
        if ((hash & 0xFFFF) / 65536f > chance || field._continent.Fractal(px * 0.0006f, pz * 0.0006f, 3) > 0.2f) return null;
        return (px, pz, hash);
    }, this);

    private readonly ConcurrentDictionary<(int X, int Z), (float X, float Z, uint Hash)?> _lakeCells = new();

    /// <summary>A rock spire: its centre, its reach (no rock beyond it) and the hash its shape comes from.</summary>
    public readonly record struct Spire(float X, float Z, float Reach, uint Hash, float Base = 0f);

    /// <summary>
    /// The level the land is brought to under a spire centred at (x, z): its own height there, kept
    /// out of the water, to a whole metre (so the spire's blocks stand right on it, none half sunk).
    /// </summary>
    private float SpireBase(float x, float z) => MathF.Round(MathF.Max(RawHeight(x, z), WaterLevel + 1.5f));

    /// <summary>
    /// How tall the rock spires stand over the land at (x, z) (0 away from them; none in flat worlds).
    /// Pure and thread-safe.
    /// </summary>
    public float SpireHeight(float x, float z)
    {
        int cx = (int)MathF.Floor(x / SpireCell), cz = (int)MathF.Floor(z / SpireCell);
        float total = 0;
        // A spire can lean over the border of its cell, so check the neighbours too.
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
            if (MayReach(x, z, cx + dx, cz + dz, SpireCell, SpireReach) && SpireIn(cx + dx, cz + dz) is { } spire)
                total = MathF.Max(total, SpireHeight(spire, x, z));
        return total;
    }

    // The farthest a lake (its banks) and a spire (its rock) reach from their centre.
    private const float LakeReach = (LakeMaxRadius + LakeBank) * 1.4f, SpireReach = 16f * 1.4f;

    // Whether something centred in cell (cx, cz) and reaching `reach` could touch (x, z): the
    // centres lie in the middle 60% of their cells (see LakeIn, SpireIn), so most of the
    // neighbours need not be looked up (every height looks at up to nine cells of each).
    private static bool MayReach(float x, float z, int cx, int cz, float cell, float reach)
    {
        float dx = MathF.Max(MathF.Max((cx + 0.2f) * cell - x, x - (cx + 0.8f) * cell), 0f);
        float dz = MathF.Max(MathF.Max((cz + 0.2f) * cell - z, z - (cz + 0.8f) * cell), 0f);
        return dx * dx + dz * dz < reach * reach;
    }

    /// <summary>The spires whose rock comes within <paramref name="radius"/> of (x, z).</summary>
    public IEnumerable<Spire> SpiresNear(float x, float z, float radius)
    {
        int x0 = (int)MathF.Floor((x - radius) / SpireCell) - 1, x1 = (int)MathF.Floor((x + radius) / SpireCell) + 1;
        int z0 = (int)MathF.Floor((z - radius) / SpireCell) - 1, z1 = (int)MathF.Floor((z + radius) / SpireCell) + 1;
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
        {
            if (SpireIn(cx, cz) is not { } spire) continue;
            float dx = spire.X - x, dz = spire.Z - z, reach = radius + spire.Reach;
            if (dx * dx + dz * dz < reach * reach) yield return spire;
        }
    }

    // At most one spire per cell: the desert is full of them, the hills and snowy lands have a few
    // (by the biomes where it stands; cached, since every height query looks at nine cells).
    private Spire? SpireIn(int cx, int cz) => _spires.GetOrAdd((cx, cz), static (key, field) =>
    {
        uint h = field.Hash(key.X, key.Z);
        float px = (key.X + 0.2f + 0.6f * ((h >> 8) & 0xFF) / 255f) * SpireCell;
        float pz = (key.Z + 0.2f + 0.6f * ((h >> 16) & 0xFF) / 255f) * SpireCell;
        var b = GroundMaterials.Biomes(px, pz);
        float chance = SpireChance * b.Desert + 0.04f * b.Hills + 0.03f * b.Snow;
        if ((h & 0xFFFF) / 65536f > chance) return null;
        return new Spire(px, pz, SpireReachOf(h), h, field.SpireBase(px, pz));
    }, this);

    private readonly ConcurrentDictionary<(int X, int Z), Spire?> _spires = new();

    /// <summary>
    /// Puts a spire at (x, z) in place of whatever its cell holds (for tests: one by the start).
    /// The centre is pulled into the middle 60% of its cell (where MayReach looks for it); the
    /// spire's shape comes from <paramref name="hash"/> as for any other. Call it before anything
    /// built from the terrain (trees, blocks) looks at that ground.
    /// </summary>
    public void PlaceSpire(float x, float z, uint hash)
    {
        var at = SpireCentre(x, z);
        _spires[((int)MathF.Floor(at.X / SpireCell), (int)MathF.Floor(at.Y / SpireCell))] = new Spire(at.X, at.Y, SpireReachOf(hash), hash, SpireBase(at.X, at.Y));
    }

    /// <summary>Where <see cref="PlaceSpire"/> would put a spire asked for at (x, z).</summary>
    public static Vector2 SpireCentre(float x, float z)
    {
        int cx = (int)MathF.Floor(x / SpireCell), cz = (int)MathF.Floor(z / SpireCell);
        return new(Math.Clamp(x, (cx + 0.2f) * SpireCell, (cx + 0.8f) * SpireCell), Math.Clamp(z, (cz + 0.2f) * SpireCell, (cz + 0.8f) * SpireCell));
    }

    /// <summary>How far from its centre a spire of this shape can have rock.</summary>
    public static float SpireReachOf(uint hash) => (7f + 9f * ((hash >> 24) & 0xF) / 15f) * 1.4f;

    /// <summary>A tall rock needle with a steep flank and a rounded top: how tall this one spire stands at (x, z).</summary>
    public float SpireHeight(Spire spire, float x, float z)
    {
        uint h = spire.Hash;
        float radius = 7f + 9f * ((h >> 24) & 0xF) / 15f;
        float height = 35f + 55f * ((h >> 28) & 0xF) / 15f;

        // A ragged outline: the radius wobbles around the spire (noise sampled on a circle,
        // so it wraps seamlessly), and narrows toward the top.
        float ox = x - spire.X, oz = z - spire.Z;
        float r = MathF.Sqrt(ox * ox + oz * oz);
        if (r >= spire.Reach) return 0f;
        float cos = r > 1e-3f ? ox / r : 1f, sin = r > 1e-3f ? oz / r : 0f;
        float seed = (h & 0xFF) * 0.37f;
        float wobble = 1f + 0.35f * _detail.Noise(cos * 1.4f + seed, sin * 1.4f - seed);
        float d = r / (radius * wobble);
        if (d >= 1f) return 0f;
        float profile = MathF.Pow(1f - d, 1.6f);
        return height * profile * (1f - 0.35f * profile * profile);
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
