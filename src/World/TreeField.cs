using System.Collections.Concurrent;
using System.Numerics;
using Alone.Rendering;

namespace Alone.World;

/// <summary>A tree in the world: where it stands, how it is turned and sized, and which model it uses.</summary>
public readonly record struct TreeInstance(Vector3 Position, float Yaw, float Scale, int Variant);

/// <summary>
/// Where the trees grow (forests and lone trees, placed deterministically per 32 m cell on gentle,
/// grassy ground) and where the glowing decorations sit: lotus flowers floating in the shallows,
/// palms along the shores, glowing bells in patches on the meadows. The
/// biomes pick how much grows (<see cref="GroundMaterials.Biomes"/>: thick woods in the hills, open
/// prairie with lone trees, dry shrubs and palms in the desert, pines in the snow) and the colour
/// families (<see cref="GroundMaterials.Biome"/>) the family of tree models and the flowers of a
/// region: indigo woods, pink woods, turquoise woods, dry shrubs in the desert, pines in the snow. Cells around the player are
/// generated on the thread pool; <see cref="Version"/> changes whenever the set of trees does.
/// Trees, palms and rocks can be broken (<see cref="Pick"/>, <see cref="Gather"/>): they are
/// remembered by position and never come back; nothing without a trunk grows where a floor covers the ground.
/// </summary>
public sealed class TreeField : IDisposable
{
    public const float CellSize = 32f;
    private const float GroveSize = 80f;        // groves are Voronoi regions around points jittered on this grid
    private const float OtherSpeciesChance = 0.1f;
    public const float Radius = 950f;
    private const int CellsPerTask = 48;

    // Families of models (see TreeModels) for each biome, in the order of GroundMaterials.Biome:
    // the trees of the canopy and those of the undergrowth.
    // Indices: 0 indigo, 1 cypress, 2 pink, 3 teal, 4 lilac blossom, 5 fireflies, 6 blue orbs,
    // 7 umbrella, 8 giant, 9 willow, 10 pine, 11 sapling, 12 shrub, 13 dry, 14 gnarled, 15 dry shrub.
    private static readonly int[][] Canopy =
    [
        [0, 0, 1, 10, 10, 8, 5], // indigo woods
        [2, 2, 4, 4, 7],         // pink woods
        [3, 3, 6, 9, 9],         // turquoise woods
        [15, 15, 15, 14, 13],    // desert: mostly small dry shrubs, the odd dry tree
        [10, 10, 10, 1, 10, 13], // snowy lands: pines, a cypress, a bare tree
    ];
    private static readonly int[][] Undergrowth = [[12, 12, 11], [11, 11, 12], [12, 11, 12], [15, 15, 14], [11, 10, 12]];
    private const int DesertBiome = 3, SnowBiome = 4;

    // Woods grow where the forest noise exceeds this (the same threshold for the trees, their
    // flowers and gardens), by biome: thick in the hills, patchy among the islands and in the snow,
    // few on the prairie (open land, with lone trees), none in the desert.
    private static float WoodsThreshold(in GroundMaterials.BiomeMix b) =>
        0.9f * b.Desert + 0.32f * b.Prairie - 0.02f * b.Hills + 0.08f * b.Islands + 0.1f * b.Snow;

    private static float WoodsThreshold(float x, float z, float y) => WoodsThreshold(GroundMaterials.Biomes(x, z, y));

    // How often a cell outside the woods has a lone tree or two, by biome.
    private static float LoneTrees(in GroundMaterials.BiomeMix b) => 0.45f * b.Prairie + 0.3f * b.Hills + 0.25f * b.Islands + 0.3f * b.Snow;

    private readonly TerrainField _terrain;
    private readonly PerlinNoise _forest;
    private readonly int _seed;
    private readonly Dictionary<(int X, int Z), TreeInstance[]> _cells = new();
    private readonly HashSet<(int X, int Z)> _pending = new();
    private readonly ConcurrentQueue<((int X, int Z) Key, TreeInstance[] Trees)> _done = new();
    private readonly List<(int X, int Z)> _batch = new();
    private readonly List<(int X, int Z)> _toDrop = new();
    private volatile bool _disposed;

    public int Version { get; private set; }

    /// <summary>Changes whenever the player takes something out of the world (not as cells come and go).</summary>
    public int GatheredVersion { get; private set; }

    // What the player broke, by position (generation is deterministic, so positions repeat
    // exactly): it is left out of the cells for good. Read by the worker threads.
    private readonly ConcurrentDictionary<Vector3, bool> _gathered = new();

    /// <summary>Whether a building covers the ground at (x, z): no flowers there. Called from worker threads.</summary>
    public Func<float, float, bool>? Covered { get; set; }

    /// <summary>Whether (x, z) is ground where nothing grows (under the architecture of the world). Called from worker threads.</summary>
    public Func<float, float, bool>? Cleared { get; set; }

    public TreeField(TerrainField terrain, int seed)
    {
        _terrain = terrain;
        _seed = seed;
        _forest = new PerlinNoise(seed + 20);
    }

    /// <summary>Whether every cell around the player has been generated (none waiting on the thread pool).</summary>
    public bool Ready => _cells.Count > 0 && _pending.Count == 0;

    /// <summary>Whether the trees of the cell round a point are there (generated), whatever is still waiting elsewhere.</summary>
    public bool Built(Vector2 at) => _cells.ContainsKey(((int)MathF.Floor(at.X / CellSize), (int)MathF.Floor(at.Y / CellSize)));

    public IEnumerable<TreeInstance> All => _cells.Values.SelectMany(c => c);

    /// <summary>
    /// The cells' instances as they are now: their arrays are never changed, only replaced, so the
    /// snapshot can be read on another thread (TreeRenderer sorts it on the thread pool).
    /// </summary>
    public TreeInstance[][] Snapshot() => [.. _cells.Values, PlantedNow()];

    // ---- Reeds the player planted -----------------------------------------------------------

    // Reed clumps grow from seeds the player sows (Game.Sow): from a sprout (ReedSprout of their
    // size) to full over ReedGrowSeconds, counted from when they were planted (Unix ms, so they grow
    // on while the game is closed). While any grows, the set of instances changes every
    // ReedGrowStep seconds.
    private const float ReedGrowSeconds = 120f, ReedSprout = 0.12f, ReedGrowStep = 2f;
    private readonly Dictionary<Vector3, (float Yaw, float Scale, long At)> _plantedReeds = new();
    private double _reedsGrownAt;

    private static long UnixNow => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private static float ReedGrowth(long at) => Math.Clamp(ReedSprout + (UnixNow - at) / (ReedGrowSeconds * 1000f), ReedSprout, 1f);

    private TreeInstance[] PlantedNow()
    {
        int reeds = TreeModels.VariantOf(TreeModels.Decoration.Reeds);
        return _plantedReeds.Select(r => new TreeInstance(r.Key, r.Value.Yaw, r.Value.Scale * ReedGrowth(r.Value.At), reeds)).ToArray();
    }

    /// <summary>Plants a reed clump at <paramref name="position"/> (on a tile's top), its build drawn from its place like the wild ones'.</summary>
    public void PlantReeds(Vector3 position)
    {
        var random = new Random(HashCode.Combine(position.X, position.Z));
        float roll = random.NextSingle();
        float scale = roll < 0.3f ? 0.35f + 0.3f * random.NextSingle() // as AddReeds: low, middling, towering
            : roll < 0.85f ? 0.7f + 0.4f * random.NextSingle()
            : 1.3f + 0.5f * random.NextSingle();
        _plantedReeds[position] = (random.NextSingle() * MathF.Tau, scale, UnixNow);
        Version++;
    }

    /// <summary>The reeds the player planted, for saving.</summary>
    public List<(Vector3 Position, long At)> SavePlantedReeds() => _plantedReeds.Select(r => (r.Key, r.Value.At)).ToList();

    /// <summary>Restores the reeds the player planted.</summary>
    public void LoadPlantedReeds(IEnumerable<(Vector3 Position, long At)> reeds)
    {
        _plantedReeds.Clear();
        foreach (var (position, at) in reeds)
        {
            PlantReeds(position);
            _plantedReeds[position] = _plantedReeds[position] with { At = at };
        }
    }

    public void Update(Vector3 player)
    {
        if (_disposed) return;
        int radius = (int)MathF.Ceiling(Radius / CellSize);
        int pcx = (int)MathF.Floor(player.X / CellSize), pcz = (int)MathF.Floor(player.Z / CellSize);

        // Request missing cells, nearest rings first, in batches for the thread pool.
        for (int ring = 0; ring <= radius; ring++)
        for (int cz = pcz - ring; cz <= pcz + ring; cz++)
        for (int cx = pcx - ring; cx <= pcx + ring; cx++)
        {
            if (Math.Max(Math.Abs(cx - pcx), Math.Abs(cz - pcz)) != ring) continue;
            if (_cells.ContainsKey((cx, cz)) || _pending.Contains((cx, cz)) || CellDistance(player, cx, cz) > Radius) continue;
            _pending.Add((cx, cz));
            _batch.Add((cx, cz));
            if (_batch.Count == CellsPerTask) Dispatch();
        }
        if (_batch.Count > 0) Dispatch();

        // Planted reeds growing: shown taller now and then.
        if (Environment.TickCount64 / 1000.0 - _reedsGrownAt > ReedGrowStep && _plantedReeds.Values.Any(r => ReedGrowth(r.At) < 1f))
        {
            _reedsGrownAt = Environment.TickCount64 / 1000.0;
            Version++;
        }

        while (_done.TryDequeue(out var result))
        {
            _pending.Remove(result.Key);
            _cells[result.Key] = result.Trees;
            if (result.Trees.Length > 0) Version++;
        }

        _toDrop.Clear();
        foreach (var key in _cells.Keys)
            if (CellDistance(player, key.X, key.Z) > Radius + 2 * CellSize) _toDrop.Add(key);
        foreach (var key in _toDrop)
            if (_cells.Remove(key, out var trees) && trees.Length > 0) Version++;
    }

    /// <summary>Regenerates the cell around (x, z) at once, if it is loaded (after a change there).</summary>
    public void Refresh(float x, float z)
    {
        var key = ((int)MathF.Floor(x / CellSize), (int)MathF.Floor(z / CellSize));
        if (!_cells.ContainsKey(key)) return;
        _cells[key] = Generate(key.Item1, key.Item2);
        Version++;
    }

    /// <summary>
    /// The gatherable instance the ray passes through nearest (within <paramref name="maxDistance"/>),
    /// each aimed at as a vertical capsule around its trunk or body (see <see cref="TreeModels.YieldOf"/>).
    /// </summary>
    public (TreeInstance Tree, TreeModels.Yield Yield, float Distance)? Pick(Vector3 origin, Vector3 direction, float maxDistance)
    {
        (TreeInstance, TreeModels.Yield, float)? best = null;
        float nearest = maxDistance;
        int reach = (int)MathF.Ceiling(maxDistance / CellSize);
        int cx = (int)MathF.Floor(origin.X / CellSize), cz = (int)MathF.Floor(origin.Z / CellSize);
        for (int dz = -reach; dz <= reach; dz++)
        for (int dx = -reach; dx <= reach; dx++)
        {
            if (!_cells.TryGetValue((cx + dx, cz + dz), out var trees)) continue;
            foreach (var tree in trees)
            {
                if (Vector3.DistanceSquared(tree.Position, origin) > (maxDistance + 5f) * (maxDistance + 5f)) continue;
                if (TreeModels.YieldOf(tree.Variant, tree.Scale) is not { } yield) continue;
                var (t, miss) = ClosestToSegment(origin, direction, tree.Position, yield.PickHeight);
                if (t < 0 || t > nearest || miss > yield.PickRadius) continue;
                nearest = t;
                best = (tree, yield, t);
            }
        }
        return best;
    }

    /// <summary>
    /// Closest approach between a ray and the vertical segment [bottom, bottom + height]:
    /// the ray parameter there and the distance between the two.
    /// </summary>
    private static (float T, float Distance) ClosestToSegment(Vector3 origin, Vector3 direction, Vector3 bottom, float height)
    {
        var w = origin - bottom;
        float b = direction.Y;           // dot(direction, up)
        float d = Vector3.Dot(direction, w);
        float e = w.Y;                   // dot(up, w)
        float denom = 1 - b * b;         // |direction| = |up| = 1
        float s = denom > 1e-5f ? Math.Clamp((e - b * d) / denom, 0, height) : Math.Clamp(e, 0, height);
        float t = Vector3.Dot(bottom + new Vector3(0, s, 0) - origin, direction);
        var onRay = origin + direction * MathF.Max(t, 0);
        var onSegment = bottom + new Vector3(0, Math.Clamp(onRay.Y - bottom.Y, 0, height), 0);
        return (t, Vector3.Distance(onRay, onSegment));
    }

    /// <summary>Takes a broken instance out of the world for good.</summary>
    public void Gather(TreeInstance tree) => Gather([tree]);

    /// <summary>Takes broken instances out of the world for good.</summary>
    public void Gather(IReadOnlyCollection<TreeInstance> gathered)
    {
        foreach (var tree in gathered)
        {
            if (_plantedReeds.Remove(tree.Position)) continue; // planted ones are just gone
            _gathered[tree.Position] = true;
            var key = ((int)MathF.Floor(tree.Position.X / CellSize), (int)MathF.Floor(tree.Position.Z / CellSize));
            if (_cells.TryGetValue(key, out var trees)) _cells[key] = trees.Where(t => t != tree).ToArray();
        }
        Version++;
        GatheredVersion++;
    }

    /// <summary>
    /// The reed clump the view ray passes through nearest (within <paramref name="maxDistance"/>),
    /// each aimed at as a vertical capsule as wide as its stems spread and as tall as they stand,
    /// so the stems, the base or the ground under them all aim at it; and how far along the ray.
    /// </summary>
    public (TreeInstance Reed, float Distance)? PickReed(Vector3 origin, Vector3 direction, float maxDistance)
    {
        int reeds = TreeModels.VariantOf(TreeModels.Decoration.Reeds);
        (TreeInstance, float)? best = null;
        float nearest = maxDistance;
        var near = new List<TreeInstance[]> { PlantedNow() };
        int reach = (int)MathF.Ceiling(maxDistance / CellSize);
        int ox = (int)MathF.Floor(origin.X / CellSize), oz = (int)MathF.Floor(origin.Z / CellSize);
        for (int dz = -reach; dz <= reach; dz++)
        for (int dx = -reach; dx <= reach; dx++)
            if (_cells.TryGetValue((ox + dx, oz + dz), out var cell)) near.Add(cell);
        foreach (var trees in near)
        foreach (var tree in trees)
        {
            if (tree.Variant != reeds || Vector3.DistanceSquared(tree.Position, origin) > (maxDistance + 6f) * (maxDistance + 6f)) continue;
            // (The stems spread up to 0.9 m and lean out a little more; they stand 2 to 5 m tall.)
            var (t, miss) = ClosestToSegment(origin, direction, tree.Position - new Vector3(0, 0.3f, 0), 3.5f * tree.Scale);
            if (t < 0 || t > nearest || miss > 1.0f * tree.Scale) continue;
            nearest = t;
            best = (tree, t);
        }
        return best;
    }

    /// <summary>Where the things broken stood, for saving.</summary>
    public List<Vector3> SaveGathered() => _gathered.Keys.ToList();

    /// <summary>Restores what was broken (before the cells around are generated).</summary>
    public void LoadGathered(IEnumerable<Vector3> gathered)
    {
        _gathered.Clear();
        foreach (var position in gathered) _gathered[position] = true;
    }

    /// <summary>Whether a trunk (a tree, a palm, a rock, a crystal cluster) stands in the rectangle min..max (xz).</summary>
    public bool TrunkIn(Vector2 min, Vector2 max)
    {
        int x0 = (int)MathF.Floor((min.X - 2f) / CellSize), x1 = (int)MathF.Floor((max.X + 2f) / CellSize);
        int z0 = (int)MathF.Floor((min.Y - 2f) / CellSize), z1 = (int)MathF.Floor((max.Y + 2f) / CellSize);
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
        {
            if (!_cells.TryGetValue((cx, cz), out var trees)) continue;
            foreach (var tree in trees)
            {
                float r = TreeModels.TrunkRadius(tree.Variant) * tree.Scale;
                if (r <= 0) continue;
                float nx = Math.Clamp(tree.Position.X, min.X, max.X), nz = Math.Clamp(tree.Position.Z, min.Y, max.Y);
                float ox = tree.Position.X - nx, oz = tree.Position.Z - nz;
                if (ox * ox + oz * oz < r * r) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Adds the coloured lights of the nearest flowers born of light (at most <paramref name="max"/>,
    /// within <paramref name="radius"/>) to <paramref name="into"/>. Each fades out toward a cutoff that moves smoothly with the
    /// distance of the first flower left out, so lights never pop as the player walks.
    /// </summary>
    public void FlowerLights(Vector3 center, List<PointLight> into, float radius = 14f, int max = 8)
    {
        _flowerScratch.Clear();
        int reach = (int)MathF.Ceiling(radius / CellSize);
        int cx = (int)MathF.Floor(center.X / CellSize), cz = (int)MathF.Floor(center.Z / CellSize);
        for (int dz = -reach; dz <= reach; dz++)
        for (int dx = -reach; dx <= reach; dx++)
        {
            if (!_cells.TryGetValue((cx + dx, cz + dz), out var trees)) continue;
            foreach (var tree in trees)
            {
                if (TreeModels.FlowerLight(tree.Variant) is null) continue;
                float d = Vector3.Distance(tree.Position, center);
                if (d < radius) _flowerScratch.Add((d, tree));
            }
        }
        _flowerScratch.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        float cutoff = _flowerScratch.Count > max ? _flowerScratch[max].Distance : radius;
        for (int i = 0; i < Math.Min(max, _flowerScratch.Count); i++)
        {
            var (d, tree) = _flowerScratch[i];
            float t = Math.Clamp((cutoff - d) / (cutoff * 0.4f), 0f, 1f);
            float fade = t * t * (3 - 2 * t);
            if (fade <= 0f) continue;
            var color = TreeModels.FlowerLight(tree.Variant)!.Value;
            into.Add(new PointLight(tree.Position + new Vector3(0, 0.8f * tree.Scale, 0), color * 0.7f * fade, 4f * tree.Scale));
        }
    }

    private readonly List<(float Distance, TreeInstance Tree)> _flowerScratch = new();

    /// <summary>
    /// What stands in the water and stirs rings on it (reed clumps rising out of it, lotus) within
    /// <paramref name="radius"/>, added to <paramref name="into"/> with its distance, each as x, z,
    /// the radius of what stands there and a phase of its own (negative for reed clumps).
    /// </summary>
    /// <summary>The trees and plants within <paramref name="radius"/> of a point (by the cells generated so far).</summary>
    public void Near(Vector3 center, float radius, List<TreeInstance> into)
    {
        int reach = (int)MathF.Ceiling(radius / CellSize);
        int cx = (int)MathF.Floor(center.X / CellSize), cz = (int)MathF.Floor(center.Z / CellSize);
        for (int dz = -reach; dz <= reach; dz++)
        for (int dx = -reach; dx <= reach; dx++)
        {
            if (!_cells.TryGetValue((cx + dx, cz + dz), out var cell)) continue;
            foreach (var tree in cell)
                if (Vector3.DistanceSquared(tree.Position, center) < radius * radius) into.Add(tree);
        }
    }

    public void WaterRipplers(Vector3 center, float radius, List<(float Distance, Vector4 Rippler)> into)
    {
        int reeds = TreeModels.VariantOf(TreeModels.Decoration.Reeds), lotus = TreeModels.VariantOf(TreeModels.Decoration.Lotus);
        int reach = (int)MathF.Ceiling(radius / CellSize);
        int cx = (int)MathF.Floor(center.X / CellSize), cz = (int)MathF.Floor(center.Z / CellSize);
        var near = new List<TreeInstance[]> { PlantedNow() };
        for (int dz = -reach; dz <= reach; dz++)
        for (int dx = -reach; dx <= reach; dx++)
            if (_cells.TryGetValue((cx + dx, cz + dz), out var cell)) near.Add(cell);
        foreach (var trees in near)
        {
            foreach (var tree in trees)
            {
                bool stands = tree.Variant == lotus || (tree.Variant == reeds && tree.Position.Y < TerrainField.WaterLevel - 0.05f);
                if (!stands) continue;
                float d = Vector2.Distance(new Vector2(tree.Position.X, tree.Position.Z), new Vector2(center.X, center.Z));
                if (d >= radius) continue;
                float size = tree.Variant == lotus ? 0.45f * tree.Scale : 0.3f * tree.Scale;
                float phase = MathF.Abs(MathF.Sin(tree.Position.X * 12.9898f + tree.Position.Z * 78.233f)) * 43.7f;
                // (Reed clumps are told apart by a negative phase: their rings leave each stem.)
                if (tree.Variant == reeds) phase = -1f - phase;
                into.Add((d, new Vector4(tree.Position.X, tree.Position.Z, size, phase)));
            }
        }
    }

    /// <summary>
    /// Gardens of flowers born of light (irises, poppies, lilies), the only place they grow: glowing
    /// patches under the thick woods (a garden noise picks about half of them), densest at their
    /// heart and where the trees crowd. The biome picks the kind. Switched off for now
    /// (<see cref="PlaceLightGardens"/>).
    /// </summary>
    private static readonly bool PlaceLightGardens = false;

    private void AddLightGardens(List<TreeInstance> list, int cx, int cz, Random random)
    {
        const float water = TerrainField.WaterLevel;
        TreeModels.Decoration[] kinds = [TreeModels.Decoration.Irises, TreeModels.Decoration.Poppies, TreeModels.Decoration.Lilies];
        for (int i = 0; i < 45; i++)
        {
            var (x, z, y) = _terrain.At((cx + random.NextSingle()) * CellSize, (cz + random.NextSingle()) * CellSize);
            float garden = _forest.Fractal(x * 0.012f + 300f, z * 0.012f - 200f, 2);
            // Cosmic grass patches host light gardens even outside woods; natural woods retain a few.
            float woods = Math.Clamp((Forest(x, z) - WoodsThreshold(x, z, y)) / 0.15f, 0f, 1f);
            float accent = GroundMaterials.GrassAccentWeight(x, z);
            float density = Math.Clamp(garden / 0.15f, 0f, 1f) * float.Lerp(woods * 0.04f, 1f, accent);
            if (random.NextSingle() >= density * 0.8f) continue;
            if (y < water + 2f || _terrain.Normal(x, z, 1f).Y < 0.8f) continue;
            // Each wood has its flower: irises in the indigo woods, poppies in the pink, lilies in the
            // turquoise; none in the desert or the snow.
            int biome = PickBiome(x, z, y, random);
            if (biome is DesertBiome or SnowBiome) continue;
            var kind = kinds[random.NextSingle() < 0.15f ? random.Next(kinds.Length) : biome];
            float yaw = random.NextSingle() * MathF.Tau, scale = 1.1f + 0.45f * random.NextSingle();
            // Flowers born of light are kept out of the world for now (the models stay in TreeModels);
            // the draws above are still made, so the decorations placed after them stay where they were.
            if (!PlaceLightGardens) continue;
            list.Add(new TreeInstance(new Vector3(x, y - 0.03f, z), yaw, scale, TreeModels.VariantOf(kind)));
        }
    }

    /// <summary>
    /// Flowers follow the grass palette: mostly daisies and tulips on natural meadows,
    /// mostly glowing bells, lupins and starflowers in cosmic colour islands.
    /// Deserts and snow retain their rare starflowers.
    /// </summary>
    // Points of a cell where a flower may grow (AddFlowers).
    private const int FlowerSamples = 70;

    private void AddFlowers(List<TreeInstance> list, int cx, int cz, Random random)
    {
        const float water = TerrainField.WaterLevel;
        TreeModels.Decoration[] glowing = [TreeModels.Decoration.Lupins, TreeModels.Decoration.GlowBells, TreeModels.Decoration.Starflowers];
        for (int i = 0; i < FlowerSamples; i++)
        {
            var (x, z, y) = _terrain.At((cx + random.NextSingle()) * CellSize, (cz + random.NextSingle()) * CellSize);
            float roll = random.NextSingle();
            if (y < water + 2f || _terrain.Normal(x, z, 1f).Y < 0.8f) continue;

            TreeModels.Decoration kind;
            int biome = PickBiome(x, z, y, random);
            if (biome is DesertBiome or SnowBiome)
            {
                // The odd glowing starflower in the sand, or through the snow.
                if (roll > (biome == SnowBiome ? 0.01f : 0.015f)) continue;
                kind = TreeModels.Decoration.Starflowers;
            }
            else
            {
                bool woods = Forest(x, z) > WoodsThreshold(x, z, y);
                float patch = _forest.Fractal(x * 0.015f + 90f, z * 0.015f - 30f, 2);
                if (roll > (woods ? 0.8f : 0.4f + 0.25f * Math.Clamp(patch + 0.1f, 0f, 1f))) continue;
                float accent = GroundMaterials.GrassAccentWeight(x, z);
                if (random.NextSingle() < float.Lerp(0.06f, 0.9f, accent))
                    kind = glowing[random.Next(glowing.Length)];
                else
                {
                    // Natural meadows favour daisies and tulips, including beneath the woods.
                    float species = _forest.Fractal(x * 0.008f - 70f, z * 0.008f + 55f, 2);
                    float tulips = 0.5f + 0.3f * Math.Clamp(species / 0.4f, -1f, 1f);
                    kind = random.NextSingle() < tulips ? TreeModels.Decoration.Tulips : TreeModels.Decoration.Daisies;
                }
                // The bright flowers want the warmth: up a mountain they give way to daisies (TerrainField.Cool).
                if (kind is TreeModels.Decoration.Tulips or TreeModels.Decoration.Lupins or TreeModels.Decoration.GlowBells
                    && _terrain.Cool(x, z, y) is > 0f and var cool && random.NextSingle() < cool) kind = TreeModels.Decoration.Daisies;
            }
            // Daisies, tulips and starflowers stand a little lower than the glow bells (~0.9 m on average).
            float scale = kind is TreeModels.Decoration.Daisies or TreeModels.Decoration.Tulips or TreeModels.Decoration.Starflowers
                ? 1.05f + 0.35f * random.NextSingle() : 1.05f + 0.5f * random.NextSingle();
            list.Add(new TreeInstance(new Vector3(x, y - 0.03f, z), random.NextSingle() * MathF.Tau, scale, TreeModels.VariantOf(kind)));
        }
    }

    /// <summary>
    /// Groves of palms, along the lake and sea shores and in the desert's oases: a grove noise picks
    /// where they gather, thickest just above the water and thinning out up the banks (a few also
    /// stand farther inland), anywhere in the desert; none in the snow. Palms of three builds and
    /// many sizes, leaning every way.
    /// </summary>
    private void AddPalmGroves(List<TreeInstance> list, int cx, int cz, Random random)
    {
        const float water = TerrainField.WaterLevel;
        const float start = 0.05f, ramp = 0.2f;
        for (int i = 0; i < 30; i++)
        {
            var (x, z, y) = _terrain.At((cx + random.NextSingle()) * CellSize, (cz + random.NextSingle()) * CellSize);
            float grove = _forest.Fractal(x * 0.011f - 510f, z * 0.011f + 330f, 2);
            if (grove < start) continue;
            if (y < water + 0.8f) continue;
            float shore = Math.Clamp((water + 12f - y) / 9f, 0f, 1f); // 1 up to 3 m above the water, 0 from 12 m
            var b = GroundMaterials.Biomes(x, z);
            float place = MathF.Max(shore, 0.6f * b.Desert) * (1f - b.Snow);
            float density = Math.Clamp((grove - start) / ramp, 0f, 1f) * (0.08f * (1f - b.Snow) + 0.92f * place);
            if (random.NextSingle() >= density * 0.5f || _terrain.Normal(x, z, 1f).Y < 0.8f) continue;
            list.Add(PalmOrCrown(x, y, z, random.NextSingle() * MathF.Tau, random));
        }
    }

    // A palm of a random build (mostly the middling one) and size.
    private static TreeInstance RandomPalm(float x, float y, float z, float yaw, Random random)
    {
        float roll = random.NextSingle();
        var kind = roll < 0.25f ? TreeModels.Decoration.TallPalm : roll < 0.5f ? TreeModels.Decoration.ShortPalm : TreeModels.Decoration.Palm;
        return new TreeInstance(new Vector3(x, y - 0.2f, z), yaw, 0.7f + 0.65f * random.NextSingle(), TreeModels.VariantOf(kind));
    }

    // The trees with a crown that stand where it is too cool for a palm (the broad crowns that bear fruit).
    private static readonly int[] CrownTrees = [0, 0, 0, 2, 3, 4];

    // A palm, or where it is too cool for one (up or by a mountain: TerrainField.Cool, the general rule of the
    // climate, 25 October 2026) a tree with a crown in its place.
    private TreeInstance PalmOrCrown(float x, float y, float z, float yaw, Random random)
    {
        // (No draw where it is warm: the lowlands keep the very trees and flowers they had.)
        if (_terrain.Cool(x, z, y) is not (> 0f and var cool) || random.NextSingle() >= cool) return RandomPalm(x, y, z, yaw, random);
        return new TreeInstance(new Vector3(x, y - 0.05f, z), yaw, 0.75f + 0.6f * random.NextSingle(), CrownTrees[random.Next(CrownTrees.Length)]);
    }

    /// <summary>
    /// Scattered reed clumps in the reed beds along the shores, on the dry ground, of very different
    /// heights: mostly middling, some low, the odd one towering over the rest.
    /// </summary>
    private const float ReedsAbove = 0.1f, ReedsHighest = 1.4f; // (metres over the water: the band of the shore they grow in)

    private void AddReeds(List<TreeInstance> list, int cx, int cz, Random random)
    {
        if (GroundMaterials.Snow((cx + 0.5f) * CellSize, (cz + 0.5f) * CellSize) > 0.6f) return; // not in the snow
        const float water = TerrainField.WaterLevel;
        const float t = TerrainField.TileSize;
        for (float tz = cz * CellSize; tz < (cz + 1) * CellSize; tz += t)
        for (float tx = cx * CellSize; tx < (cx + 1) * CellSize; tx += t)
        {
            var center = new Vector3(tx + t / 2, _terrain.Height(tx + t / 2, tz + t / 2), tz + t / 2);
            if (center.Y < water + ReedsAbove || center.Y > water + ReedsHighest) continue; // (on the dry shore only: the user's wish, 15 October 2026; they grew out of the shallows too)
            float bed = GroundMaterials.Reeds(center.X, center.Z);
            if (random.NextSingle() > bed * 0.3f) continue;
            float roll = random.NextSingle();
            float scale = roll < 0.3f ? 0.35f + 0.3f * random.NextSingle()   // low
                : roll < 0.85f ? 0.7f + 0.4f * random.NextSingle()            // middling
                : 1.3f + 0.5f * random.NextSingle();                          // towering
            list.Add(new TreeInstance(center, random.NextSingle() * MathF.Tau, scale,
                TreeModels.VariantOf(TreeModels.Decoration.Reeds)));
        }
    }

    /// <summary>
    /// The species of the grove a point belongs to: the nearest of a set of points jittered on a
    /// <see cref="GroveSize"/> grid (so groves have irregular, organic borders) picks it from the family.
    /// </summary>
    private int GroveSpecies(float x, float z, int[] family)
    {
        int gx = (int)MathF.Floor(x / GroveSize), gz = (int)MathF.Floor(z / GroveSize);
        float best = float.MaxValue;
        uint bestHash = 0;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            uint h = Hash(gx + dx + 7919, gz + dz - 104729);
            float px = (gx + dx + (h & 0xFF) / 255f) * GroveSize;
            float pz = (gz + dz + ((h >> 8) & 0xFF) / 255f) * GroveSize;
            float d = (px - x) * (px - x) + (pz - z) * (pz - z);
            if (d < best) { best = d; bestHash = h; }
        }
        return family[(int)((bestHash >> 16) % (uint)family.Length)];
    }

    /// <summary>
    /// Where the segment from <paramref name="from"/> to <paramref name="to"/> first meets a tree's
    /// trunk, as it is drawn (<see cref="TreeModels.TrunkAxis"/>: curved, leaning, tapering; the wind's
    /// sway, a few centimetres, left out), or null. For the arrows: the segment is short (a step of a
    /// flight), walked in pieces of <see cref="TrunkProbe"/>, thinner than any trunk.
    /// </summary>
    public Vector3? TrunkHit(Vector3 from, Vector3 to)
    {
        float length = Vector3.Distance(from, to);
        int pieces = Math.Max(1, (int)MathF.Ceiling(length / TrunkProbe));
        float nearest = float.MaxValue;
        Vector3? hit = null;
        int cx = (int)MathF.Floor(from.X / CellSize), cz = (int)MathF.Floor(from.Z / CellSize);
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            if (!_cells.TryGetValue((cx + dx, cz + dz), out var trees)) continue;
            foreach (var tree in trees)
            {
                var axis = TreeModels.TrunkAxis(tree.Variant);
                if (axis.Length < 2) continue;
                // Into the model's frame (the inverse of the shader's treeRotate, then the scale).
                float c = MathF.Cos(tree.Yaw), s = MathF.Sin(tree.Yaw);
                Vector3 Local(Vector3 p)
                {
                    var v = (p - tree.Position) / tree.Scale;
                    return new Vector3(c * v.X + s * v.Z, v.Y, -s * v.X + c * v.Z);
                }
                Vector3 a = Local(from), b = Local(to);
                var top = axis[^1].At;
                float reach = MathF.Max(top.Y, MathF.Abs(top.X) + MathF.Abs(top.Z)) + 1f;
                if (a.Y < -1f && b.Y < -1f || new Vector2(a.X, a.Z).Length() > reach && new Vector2(b.X, b.Z).Length() > reach) continue;
                for (int k = 0; k <= pieces; k++)
                {
                    float t = k / (float)pieces;
                    if (t >= nearest) break;
                    var p = Vector3.Lerp(a, b, t);
                    if (!InTrunk(axis, p)) continue;
                    (nearest, hit) = (t, Vector3.Lerp(from, to, t));
                    break;
                }
            }
        }
        return hit;
    }

    private const float TrunkProbe = 0.05f; // (metres between the points of a step tested against the trunks)

    private static bool InTrunk((Vector3 At, float Radius)[] axis, Vector3 p)
    {
        for (int i = 0; i + 1 < axis.Length; i++)
        {
            var (a, ra) = axis[i];
            var (b, rb) = axis[i + 1];
            var ab = b - a;
            float t = Math.Clamp(Vector3.Dot(p - a, ab) / ab.LengthSquared(), 0f, 1f);
            float r = float.Lerp(ra, rb, t);
            if (Vector3.DistanceSquared(p, a + ab * t) <= r * r) return true;
        }
        return false;
    }

    private const float TrunkTop = 4f; // (metres of trunk, times the tree's scale, that block the way and hold arrows)

    /// <summary>Pushes a point (the player's feet) out of any tree trunk it overlaps.</summary>
    public void ResolveCollision(ref Vector3 position, float radius)
    {
        int cx = (int)MathF.Floor(position.X / CellSize), cz = (int)MathF.Floor(position.Z / CellSize);
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            if (!_cells.TryGetValue((cx + dx, cz + dz), out var trees)) continue;
            foreach (var tree in trees) PushOut(ref position, radius, tree);
        }
    }

    private static void PushOut(ref Vector3 position, float radius, in TreeInstance tree)
    {
        // Only the lower trunk blocks the way; flying over the crowns (or under them) is fine.
        if (position.Y > tree.Position.Y + TrunkTop * tree.Scale || position.Y < tree.Position.Y - 2f) return;
        float trunk = TreeModels.TrunkRadius(tree.Variant);
        if (trunk <= 0) return; // flowers do not block the way
        float reach = trunk * tree.Scale + radius;
        var offset = new Vector2(position.X - tree.Position.X, position.Z - tree.Position.Z);
        float distance = offset.Length();
        if (distance >= reach || distance < 1e-4f) return;
        offset *= reach / distance;
        position.X = tree.Position.X + offset.X;
        position.Z = tree.Position.Z + offset.Y;
    }

    private void Dispatch()
    {
        var keys = _batch.ToArray();
        _batch.Clear();
        ThreadPool.QueueUserWorkItem(_ =>
        {
            var priority = Thread.CurrentThread.Priority;
            try
            {
                Thread.CurrentThread.Priority = ThreadPriority.BelowNormal; // below the main thread (see Game)
                foreach (var key in keys)
                {
                    if (_disposed) break;
                    var trees = Generate(key.X, key.Z);
                    if (!_disposed) _done.Enqueue((key, trees));
                }
            }
            finally { Thread.CurrentThread.Priority = priority; }
        });
    }

    public void Dispose()
    {
        _disposed = true;
        while (_done.TryDequeue(out _)) { }
    }

    /// <summary>
    /// The forest noise at (x, z), which decides where the woods are. Among the islands it rises
    /// toward the middle of each, so their hearts are thickly wooded.
    /// </summary>
    /// <summary>Whether (x, z), at height <paramref name="y"/>, lies in the woods (the map's woods: WorldMap).</summary>
    public bool Wooded(float x, float z, float y) => Forest(x, z) > WoodsThreshold(x, z, y);

    private float Forest(float x, float z)
    {
        float forest = _forest.Fractal(x * 0.0025f, z * 0.0025f, 3);
        float islands = GroundMaterials.Biomes(x, z).Islands;
        if (islands > 0f) forest += 0.4f * islands * Math.Clamp((GroundMaterials.Inland(x, z) - 0.8f) / 1.2f, 0f, 1f);
        return forest;
    }

    private TreeInstance[] Generate(int cx, int cz)
    {
        float centerX = (cx + 0.5f) * CellSize, centerZ = (cz + 0.5f) * CellSize;
        float forest = Forest(centerX, centerZ);
        var random = new Random((int)Hash(cx, cz));
        var biomes = GroundMaterials.Biomes(centerX, centerZ, _terrain.Height(centerX, centerZ));
        float threshold = WoodsThreshold(biomes);

        // Thick woods where the forest noise is high, the odd lone tree elsewhere; in the desert,
        // small dry shrubs scattered over the sand and the odd dry tree. Under the canopy, shrubs
        // and saplings.
        int count = forest > threshold ? 8 + (int)((forest - threshold) * 55) : random.NextSingle() < 0.3f * LoneTrees(biomes) ? 1 + random.Next(2) : 0;
        count = (int)MathF.Round(float.Lerp(count, random.Next(4), biomes.Desert));
        int undergrowth = forest > threshold ? count / 2 : 0;

        var trees = new List<TreeInstance>(count + undergrowth);
        for (int i = 0; i < count + undergrowth; i++)
        {
            bool under = i >= count;
            var (x, z, y) = _terrain.At((cx + random.NextSingle()) * CellSize, (cz + random.NextSingle()) * CellSize);
            // Gentle ground only, and not on the shore sand or the rock (see the terrain materials).
            if (y < TerrainField.WaterLevel + 5f || _terrain.Normal(x, z, 1f).Y < 0.86f) continue;
            // Tall grass meadows are open land.
            if (GroundMaterials.TallGrass(x, z) > 0.2f) continue;
            int biome = PickBiome(x, z, y, random);
            int variant;
            float scale;
            if (under)
            {
                var family = Undergrowth[biome];
                variant = family[random.Next(family.Length)];
                scale = 0.7f + 0.6f * random.NextSingle();
            }
            else
            {
                // One species rules each grove; now and then another one grows among it.
                var family = Canopy[biome];
                variant = random.NextSingle() < OtherSpeciesChance ? family[random.Next(family.Length)] : GroveSpecies(x, z, family);
                scale = 0.75f + 0.6f * random.NextSingle();
            }
            trees.Add(new TreeInstance(new Vector3(x, y - 0.05f, z), random.NextSingle() * MathF.Tau, scale, variant));
        }

        AddDecorations(trees, cx, cz, random);
        // What the player broke is gone for good.
        if (!_gathered.IsEmpty) trees.RemoveAll(t => _gathered.ContainsKey(t.Position));
        // Nothing grows through the architecture of the world.
        if (Cleared is { } cleared) trees.RemoveAll(t => cleared(t.Position.X, t.Position.Z));
        // No flowers or reeds through the floors.
        if (Covered is { } covered)
            trees.RemoveAll(t => TreeModels.TrunkRadius(t.Variant) <= 0 && covered(t.Position.X, t.Position.Z));
        return trees.ToArray();
    }

    /// <summary>
    /// The biome at a point, drawn at random by the biomes' weights there: inside a biome it is
    /// always that one, and across a border the two mix, thinning out into each other. Its height counts
    /// (GroundMaterials.Warmth): up a desert's mountain it turns mild, high on any mountain snowy (pines).
    /// </summary>
    private static int PickBiome(float x, float z, float y, Random random)
    {
        var w = GroundMaterials.Biome(x, z, y); // the snowy lands are counted in the indigo share
        float snow = GroundMaterials.Snow(x, z, y);
        float roll = random.NextSingle();
        if ((roll -= snow) < 0) return SnowBiome;
        if ((roll -= w.X - snow) < 0) return 0;
        if ((roll -= w.Y) < 0) return 1;
        if ((roll -= w.Z) < 0) return 2;
        return DesertBiome;
    }

    /// <summary>Samples a few points of the cell and decorates each according to the ground there.</summary>
    private void AddDecorations(List<TreeInstance> list, int cx, int cz, Random random)
    {
        AddReeds(list, cx, cz, random);
        AddPalmGroves(list, cx, cz, random);
        AddFlowers(list, cx, cz, random);
        AddLightGardens(list, cx, cz, random);
        const float water = TerrainField.WaterLevel;
        bool desert = GroundMaterials.Desert((cx + 0.5f) * CellSize, (cz + 0.5f) * CellSize) > 0.5f;
        bool snowy = GroundMaterials.Snow((cx + 0.5f) * CellSize, (cz + 0.5f) * CellSize) > 0.5f;
        for (int i = 0; i < 20; i++)
        {
            var (x, z, y) = _terrain.At((cx + random.NextSingle()) * CellSize, (cz + random.NextSingle()) * CellSize);
            float roll = random.NextSingle();
            float yaw = random.NextSingle() * MathF.Tau;

            if (y < water - 0.3f && y > water - 2.5f)
            {
                // Shallow water: lotus flowers floating on the surface.
                if (roll < 0.22f && !snowy)
                    list.Add(new TreeInstance(new Vector3(x, water + 0.02f, z), yaw, 0.7f + 0.6f * random.NextSingle(),
                        TreeModels.VariantOf(TreeModels.Decoration.Lotus)));
            }
            else if (y >= water - 1f && y < water + 4f)
            {
                // The shore: palms.
                if (roll < 0.03f && y > water + 0.8f && !snowy)
                    list.Add(PalmOrCrown(x, y, z, yaw, random));
            }
            else if (y >= water + 2f && !desert && !snowy && roll < 0.3f && _terrain.Normal(x, z, 1f).Y >= 0.75f
                && _forest.Fractal(x * 0.02f + 40f, z * 0.02f, 2) > 0.0f
                && random.NextSingle() < float.Lerp(0.04f, 1f, GroundMaterials.GrassAccentWeight(x, z)))
            {
                // Meadows: glowing bells, in patches; up a mountain, daisies in their place (the bright flowers want the warmth).
                var bell = _terrain.Cool(x, z, y) is > 0f and var cool && random.NextSingle() < cool ? TreeModels.Decoration.Daisies : TreeModels.Decoration.GlowBells;
                list.Add(new TreeInstance(new Vector3(x, y - 0.05f, z), yaw, 0.8f + 0.6f * random.NextSingle(), TreeModels.VariantOf(bell)));
            }
        }
    }

    private static float CellDistance(Vector3 p, int cx, int cz)
    {
        float dx = (cx + 0.5f) * CellSize - p.X, dz = (cz + 0.5f) * CellSize - p.Z;
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    private uint Hash(int x, int z)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + z * 668265263 + _seed * 144269504 + 977);
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }
    }
}
