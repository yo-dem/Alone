using System.Collections.Concurrent;
using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// Grass blades around the camera, drawn with instancing. The ground is cut into 8 m tiles;
/// each tile's blades are grouped in tufts (a few blades sharing one root and fanning out from
/// it) scattered on the thread pool (standing on the flat terrain tiles,
/// kept only where the ground is painted as grass, coloured like it) and uploaded as one
/// instance buffer. Every blade is the same 7-vertex strip, shaped and swayed in the vertex
/// shader, which also thins the blades out with distance.
/// </summary>
public sealed unsafe class GrassRenderer : IDisposable
{
    public const float Radius = 70f;
    // Small tiles: Draw sends only the blades that can survive the thinning at a tile's nearest
    // point, so the smaller the tile the fewer are sent in vain (32 m tiles sent 2.2 times the
    // survivors, 8 m ones 1.26 times).
    private const float TileSize = 8f;
    private const float BladesPerSquareMetre = 42f;
    // Every blade is at least this tall; the tallest reach MaxHeight on ordinary ground, and much
    // more in the tall grass meadows (see GroundMaterials.TallGrass).
    private const float MinHeight = 0.6f;
    private const float MaxHeight = 1.45f, ThighHeight = 1.7f, GiantHeight = 2.6f;
    // ...and in the short meadows (GroundMaterials.ShortGrass) between these.
    private const float ShortMinHeight = 0.25f, ShortMaxHeight = 0.6f;
    // Blades per tuft, and tufts per clump (tufts crowd together, a hand's width apart).
    private const int MinTuft = 3, MaxTuft = 9, MaxTuftsPerClump = 3;
    private const float ClumpRadius = 0.3f;
    // Short, spreading tufts that carpet the ground between the taller ones.
    private const float CarpetMin = 0.25f, CarpetMax = 0.5f;
    // The verge's tufts (Verge): candidate places a square metre, a clump's spread, the short
    // tufts' and the tall ones' heights, and the share of tall clumps.
    private const float VergeClumpsPerSquareMetre = 1.6f, VergeClumpRadius = 0.22f;
    private const float VergeShortMin = 0.25f, VergeShortMax = 0.55f, VergeTallMin = 1.0f, VergeTallMax = 1.5f, VergeTallChance = 0.2f;
    // The marker tufts (Markers): how many tufts crowd in one, over what spread, how tall.
    private const int MarkerTuftsMin = 5, MarkerTuftsMax = 8;
    private const float MarkerRadius = 0.35f, MarkerMin = 1.2f, MarkerMax = 1.8f;
    private const int FloatsPerBlade = 15;
    private const int UploadsPerFrame = 4;
    // Immutable, shared noise makes complementary species gather in irregular patches.
    private static readonly PerlinNoise SpeciesNoise = new(9281);

    private sealed class Tile
    {
        public uint Vao, Vbo;
        public int Count;
        public bool Ready, Building;
        public int Revision;
        public long BuiltAt;
        public float GrowthElapsed;
        // Which of the tile's 1 m columns hold blades (bit (z * 8 + x) of the 8 x 8): what can be mown.
        public ulong Columns;
        // The blades are sorted by thinning key: Keys[i] is blade i's, so the blades that survive
        // the thinning at a given distance are a prefix (see Draw).
        public float[] Keys = [];
        public float MinY, MaxY; // from the lowest root to the highest tip (for frustum culling)
    }

    private readonly GL _gl;
    private readonly TerrainField _terrain;
    private readonly Dictionary<(int X, int Z), Tile> _tiles = new();
    private readonly record struct BuildResult((int X, int Z) Key, Tile Tile, int Revision, long BuiltAt,
        (float[] Blades, float[] Keys, ulong Columns) Built);
    private readonly ConcurrentQueue<BuildResult> _done = new();
    private volatile bool _disposed;
    private readonly List<(int X, int Z)> _toRemove = new();

    public GrassRenderer(GL gl, TerrainField terrain)
    {
        _gl = gl;
        _terrain = terrain;
    }

    /// <summary>
    /// How grown the grass is at (x, z): 0 where a building cleared it, up to 1 as it grows back
    /// (shorter and sparser meanwhile). Called from worker threads.
    /// </summary>
    public Func<float, float, (float Growth, float Rate)>? GrowthState { get; set; }

    /// <summary>Whether grass was planted at (x, z): it grows there whatever the ground (sand, bare earth).</summary>
    public Func<float, float, bool>? Planted { get; set; }
    /// <summary>
    /// How thick the extra tufts are at (x, z), 0 to 1 (by the footpath: <see cref="Trail.Verge"/>):
    /// dense little tufts and now and then a tall one, besides the meadow's own grass.
    /// </summary>
    public Func<float, float, float>? Verge { get; set; }
    /// <summary>Where a tall, thick tuft stands out to mark the footpath (<see cref="Trail.Markers"/>).</summary>
    public IReadOnlyList<Vector2>? Markers { get; set; }

    // At most one job per tile. Changes during a job invalidate its result and schedule the latest
    // revision when it finishes. Tile identity also rejects results from evicted/recreated tiles.
    private void QueueBuild((int X, int Z) key, Tile tile)
    {
        if (_disposed || tile.Building) return;
        tile.Building = true;
        int revision = tile.Revision;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            var priority = Thread.CurrentThread.Priority;
            try
            {
                Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;
                if (_disposed) return;
                long builtAt = Environment.TickCount64;
                var built = BuildBlades(key.X, key.Z, builtAt);
                if (!_disposed) _done.Enqueue(new BuildResult(key, tile, revision, builtAt, built));
            }
            finally { Thread.CurrentThread.Priority = priority; }
        });
    }

    // This decision runs on the main thread, before any OpenGL calls.
    private Tile? FinishBuild(BuildResult result)
    {
        if (_disposed || !_tiles.TryGetValue(result.Key, out var tile) || !ReferenceEquals(tile, result.Tile))
            return null;
        tile.Building = false;
        if (result.Revision == tile.Revision) return tile;
        QueueBuild(result.Key, tile);
        return null;
    }

    /// <summary>Rebuilds the tile and its bordering tufts; keeps the old mesh until the latest job completes.</summary>
    public void Invalidate(float x, float z)
    {
        // Include the changed 1 m column and the 0.3 m reach of neighbouring clumps.
        int x0 = (int)MathF.Floor((x - 0.85f) / TileSize), x1 = (int)MathF.Floor((x + 0.85f) / TileSize);
        int z0 = (int)MathF.Floor((z - 0.85f) / TileSize), z1 = (int)MathF.Floor((z + 0.85f) / TileSize);
        for (int tz = z0; tz <= z1; tz++)
        for (int tx = x0; tx <= x1; tx++)
        {
            var key = (tx, tz);
            if (!_tiles.TryGetValue(key, out var tile)) continue;
            tile.Revision++;
            QueueBuild(key, tile);
        }
    }

    /// <summary>Rebuilds every grass tile in the square <paramref name="cell"/> metres wide holding (x, z).</summary>
    public void InvalidateCell(float x, float z, float cell)
    {
        float x0 = MathF.Floor(x / cell) * cell, z0 = MathF.Floor(z / cell) * cell;
        for (float tz = z0 + TileSize / 2; tz < z0 + cell; tz += TileSize)
        for (float tx = x0 + TileSize / 2; tx < x0 + cell; tx += TileSize)
            Invalidate(tx, tz);
    }

    public void Update(Vector3 camera)
    {
        int radius = (int)MathF.Ceiling(Radius / TileSize);
        int ctx = (int)MathF.Floor(camera.X / TileSize), ctz = (int)MathF.Floor(camera.Z / TileSize);
        for (int tz = ctz - radius; tz <= ctz + radius; tz++)
        for (int tx = ctx - radius; tx <= ctx + radius; tx++)
        {
            if (_tiles.ContainsKey((tx, tz)) || DistanceToTile(camera, tx, tz) > Radius) continue;
            var tile = new Tile();
            _tiles[(tx, tz)] = tile;
            QueueBuild((tx, tz), tile);
        }

        for (int i = 0; i < UploadsPerFrame && _done.TryDequeue(out var result); i++)
        {
            var tile = FinishBuild(result);
            if (tile is null) continue;
            Upload(tile, result.Built.Blades, result.Built.Keys);
            tile.Columns = result.Built.Columns;
            tile.BuiltAt = result.BuiltAt;
        }
        long now = Environment.TickCount64;
        foreach (var tile in _tiles.Values)
            tile.GrowthElapsed = Math.Max(0f, (now - tile.BuiltAt) / 1000f);

        _toRemove.Clear();
        foreach (var (key, tile) in _tiles)
            if (DistanceToTile(camera, key.X, key.Z) > Radius + TileSize) _toRemove.Add(key);
        foreach (var key in _toRemove)
        {
            var tile = _tiles[key];
            if (tile.Ready)
            {
                _gl.DeleteBuffer(tile.Vbo);
                _gl.DeleteVertexArray(tile.Vao);
            }
            _tiles.Remove(key);
        }
    }

    /// <summary>Whether every grass tile around the camera has its blades.</summary>
    public bool Ready => _tiles.Count > 0 && _tiles.Values.All(t => t.Ready);

    /// <summary>
    /// Whether blades grow in the 1 m column (x, z), as last built (so whatever grass is seen can
    /// be mown); null where the grass is not built (beyond <see cref="Radius"/>).
    /// </summary>
    public bool? HasBlades(int x, int z)
    {
        int tx = (int)MathF.Floor(x / TileSize), tz = (int)MathF.Floor(z / TileSize);
        if (!_tiles.TryGetValue((tx, tz), out var tile) || !tile.Ready) return null;
        int i = x - tx * (int)TileSize, j = z - tz * (int)TileSize;
        return (tile.Columns >> (j * (int)TileSize + i) & 1) != 0;
    }

    /// <summary>How many blades the last <see cref="Draw"/> sent to the GPU (for measuring).</summary>
    public int DrawnBlades { get; private set; }

    private readonly List<(float Distance, Tile Tile, (int X, int Z) Key)> _order = new();

    // End distances of the shader morphs (10-16 m and 26-34 m): only switch vertex count
    // once its extra rows have collapsed. Keep these values in sync with GrassVertex.
    private const float FiveVertexDistance = 16f, ThreeVertexDistance = 34f;

    // Conservative bounds include the tallest blades, wind and contact displacement.
    private const float LeanMargin = 5f;
    // (As many as GrassVertex's arrays hold: the player, the trail it left, a few chickens.)
    private readonly Vector3[] _interactors = new Vector3[16];
    private readonly float[] _interactionRadii = new float[16], _interactionStrength = new float[16];
    // (No wider than the body brushes: grass that parted before the player reached it looked wrong.)
    private const float PlayerRadius = 0.8f, TrailRadius = 0.65f;
    private const int MaxTrailPerTile = 11;

    /// <param name="trail">Where the player walked lately, newest last: the place and how flat the grass still lies there (1 to 0).</param>
    public void Draw(Vector3 camera, Matrix4x4 viewProj, Shader shader, Vector3 player, IReadOnlyList<Vector4> trail, IReadOnlyList<Chicken> chickens)
    {
        var frustum = new Frustum(viewProj);
        // Nearest tiles first: the near blades fill the depth buffer, so the fragments of the far
        // ones behind them are rejected before shading.
        _order.Clear();
        foreach (var (key, tile) in _tiles) _order.Add((DistanceToTile(camera, key.X, key.Z), tile, key));
        _order.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        DrawnBlades = 0;
        int lastVertices = 0;
        foreach (var (distance, tile, key) in _order)
        {
            if (!tile.Ready || tile.Count == 0 || distance > Radius) continue;
            var min = new Vector3(key.X * TileSize - LeanMargin, tile.MinY, key.Z * TileSize - LeanMargin);
            var max = new Vector3((key.X + 1) * TileSize + LeanMargin, tile.MaxY, (key.Z + 1) * TileSize + LeanMargin);
            if (frustum.Outside(min, max)) continue;
            // The vertex shader drops the blades whose key is above the share kept at their distance
            // (the same formula as there): none nearer than the tile's nearest point survives, so
            // only that prefix of the sorted blades is drawn. Far tiles skip most of their blades.
            float kept = float.Lerp(1f, 0.07f, SmoothStep(8f, Radius * 0.85f, distance));
            int count = UpperBound(tile.Keys, kept);
            if (count == 0) continue;
            DrawnBlades += count;
            int vertices = distance < FiveVertexDistance ? 7 : distance < ThreeVertexDistance ? 5 : 3;
            if (vertices != lastVertices) shader.Set("uBladeVertices", lastVertices = vertices);
            shader.Set("uGrowthElapsed", tile.GrowthElapsed);
            int interactions = 0;
            if (DistanceToTile(player, key.X, key.Z) < PlayerRadius)
            {
                _interactors[interactions] = player;
                _interactionStrength[interactions] = 1f;
                _interactionRadii[interactions++] = PlayerRadius;
            }
            // The path behind the player: the newest places first, as many as fit.
            for (int i = trail.Count - 1, taken = 0; i >= 0 && taken < MaxTrailPerTile; i--)
            {
                var at = new Vector3(trail[i].X, trail[i].Y, trail[i].Z);
                if (DistanceToTile(at, key.X, key.Z) >= TrailRadius) continue;
                _interactors[interactions] = at;
                _interactionStrength[interactions] = trail[i].W;
                _interactionRadii[interactions++] = TrailRadius;
                taken++;
            }
            shader.Set("uPlayerInteractor", interactions);
            foreach (var chicken in chickens)
            {
                if (interactions == _interactors.Length) break;
                if (DistanceToTile(chicken.Position, key.X, key.Z) >= 0.65f) continue;
                _interactors[interactions] = chicken.Position;
                _interactionStrength[interactions] = 1f;
                _interactionRadii[interactions++] = 0.65f;
            }
            shader.Set("uInteractorCount", interactions);
            if (interactions > 0)
            {
                shader.Set("uInteractors", _interactors.AsSpan(0, interactions));
                shader.Set("uInteractionRadii", _interactionRadii.AsSpan(0, interactions));
                shader.Set("uInteractionStrength", _interactionStrength.AsSpan(0, interactions));
            }
            _gl.BindVertexArray(tile.Vao);
            _gl.DrawArraysInstanced(PrimitiveType.TriangleStrip, 0, (uint)vertices, (uint)count);
        }
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    // How many of the ascending keys are at most `value`.
    private static int UpperBound(float[] keys, float value)
    {
        int lo = 0, hi = keys.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) >>> 1;
            if (keys[mid] <= value) lo = mid + 1; else hi = mid;
        }
        return lo;
    }

    // Independent streams per clump keep untouched grass stable when planting changes eligibility.
    // A small value-type generator avoids allocating hundreds of Random instances per sector.
    private struct ClumpRandom(uint seed)
    {
        private uint _state = seed == 0 ? 0x9e3779b9u : seed;
        public float NextSingle()
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return (_state >> 8) * (1f / 16777216f);
        }
        public int Next(int max) => (int)(NextSingle() * max);
    }

    private (float[] Blades, float[] Keys, ulong Columns) BuildBlades(int tx, int tz, long builtAt)
    {
        // The height at the centre of every 2 m square under this grass tile (plus a ring, for
        // slopes): blades stand on the land between them, and the slope picks the material.
        const float t = TerrainField.TileSize;
        const int n = (int)(TileSize / t) + 2;
        float x0 = tx * TileSize, z0 = tz * TileSize;
        int i0 = (int)MathF.Floor(x0 / t), j0 = (int)MathF.Floor(z0 / t);
        var smooth = new float[n * n];
        for (int j = 0; j < n; j++)
        for (int i = 0; i < n; i++)
            smooth[j * n + i] = _terrain.SmoothHeight((i0 + i - 1 + 0.5f) * t, (j0 + j - 1 + 0.5f) * t);
        float S(int i, int j) => smooth[(j + 1) * n + (i + 1)];

        uint seed = unchecked((uint)(tx * 73856093 ^ tz * 19349663));
        // Tall meadows are a little denser: more attempts everywhere, some dropped on ordinary ground.
        const float averageClump = 11f; // blades per clump on average: ~2 tufts of ~5.5 blades
        // The biomes thin the grass (GroundMaterials.GrassDensity, up to MaxDensity on the prairie);
        // they change over hundreds of metres, so once per tile is enough. Planted grass grows full.
        const float MaxDensity = 1.15f;
        float density = GroundMaterials.GrassDensity(x0 + TileSize / 2, z0 + TileSize / 2) / MaxDensity;
        int count = (int)(TileSize * TileSize * BladesPerSquareMetre * MaxDensity * 1.6f / averageClump);
        var blades = new List<float>((int)(count * averageClump * 0.7f) * FloatsPerBlade);
        for (int b = 0; b < count; b++)
        {
            var random = new ClumpRandom(seed ^ unchecked((uint)(b + 1) * 0x9e3779b9u));
            float lx = random.NextSingle() * TileSize, lz = random.NextSingle() * TileSize;
            float keep = random.NextSingle();
            float tall = GroundMaterials.TallGrass(x0 + lx, z0 + lz);
            if (random.NextSingle() > 0.9f + 0.1f * tall) continue;
            int i = (int)(lx / t), j = (int)(lz / t);
            // (Between the four nearest centres: the land is smooth, a few centimetres off at most.)
            float fx = (x0 + lx) / t - 0.5f - i0, fz = (z0 + lz) / t - 0.5f - j0;
            int ci = (int)MathF.Floor(fx), cj = (int)MathF.Floor(fz);
            float ux = fx - ci, uz = fz - cj;
            float y = float.Lerp(float.Lerp(S(ci, cj), S(ci + 1, cj), ux), float.Lerp(S(ci, cj + 1), S(ci + 1, cj + 1), ux), uz);
            float gx = (S(i + 1, j) - S(i - 1, j)) / (2 * t), gz = (S(i, j + 1) - S(i, j - 1)) / (2 * t);
            float normalY = 1f / MathF.Sqrt(1 + gx * gx + gz * gz);
            var center = new Vector3(x0 + lx, y - 0.02f, z0 + lz);
            const float water = TerrainField.WaterLevel; // shores and shallows hold reed clumps instead (TreeField)
            bool planted = Planted?.Invoke(center.X, center.Z) == true;
            // (The clearings thin the meadows out by the same key, so they fray at their edges.)
            if (!planted && keep > density * GroundMaterials.GrassCover(center.X, center.Z) * GroundMaterials.GrassDetailCover(center.X, center.Z)) continue;
            if (!planted && (normalY < 0.6f || y < water + 1f)) continue; // certainly rock, sand or water: skip early
            if (!planted && GroundMaterials.GrassWeight(center, normalY) < 0.35f) continue;
            var color = GroundMaterials.SurfaceColor(center + new Vector3(0, 0.02f, 0), normalY);

            float maxHeight = tall <= 0.5f
                ? float.Lerp(MaxHeight, ThighHeight, tall * 2f)
                : float.Lerp(ThighHeight, GiantHeight, (tall - 0.5f) * 2f);
            // In the short meadows the tufts stay low, and more of them carpet the ground.
            float low = GroundMaterials.ShortGrass(center.X, center.Z);
            maxHeight = float.Lerp(maxHeight, ShortMaxHeight, low);
            float minHeight = float.Lerp(MinHeight, ShortMinHeight, low);
            // A clump: a few tufts crowded together, each root on the slope of the land.
            int tufts = 1 + random.Next(MaxTuftsPerClump);
            for (int q = 0; q < tufts; q++)
            {
                float a = random.NextSingle() * MathF.Tau, d = ClumpRadius * MathF.Sqrt(random.NextSingle());
                float ox = MathF.Cos(a) * d, oz = MathF.Sin(a) * d;
                var root = new Vector3(center.X + ox, center.Y + gx * ox + gz * oz, center.Z + oz);
                // One tuft: its blades spring from (almost) the same root, fanned out all around it
                // (each leans the way it faces) and share the thinning key, so a whole tuft thins out
                // together. The middle blades stand tallest and straightest, the outer ones bow out.
                // Some tufts are short and spreading, carpeting the ground (fewer in tall meadows).
                bool carpet = random.NextSingle() < (0.25f + 0.25f * low) * (1f - tall);
                float size = random.NextSingle();
                int bladeCount = Math.Min(MinTuft + (int)((MaxTuft - MinTuft + 1) * size), MaxTuft);
                float r = random.NextSingle();
                float variety = random.NextSingle();
                float flexibility = 0.55f + 0.45f * random.NextSingle();
                float tuftHeight = carpet
                    ? CarpetMin + (CarpetMax - CarpetMin) * r
                    : minHeight + (maxHeight - minHeight) * (0.6f * r + 0.4f * r * r);
                float thinning = random.NextSingle();
                float spin = random.NextSingle() * MathF.Tau;
                int tuftStart = blades.Count;
                for (int k = 0; k < bladeCount; k++)
                {
                    float facing = spin + (k + 0.4f * random.NextSingle()) * MathF.Tau / bladeCount;
                    float outer = k / (float)(bladeCount - 1);
                    var jitter = new Vector2(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 0.05f;
                    float bend = carpet ? 0.5f + 0.5f * random.NextSingle() : 0.05f + 0.5f * outer + 0.15f * random.NextSingle();
                    blades.Add(root.X + jitter.X);
                    blades.Add(root.Y);
                    blades.Add(root.Z + jitter.Y);
                    blades.Add(bend);
                    blades.Add(facing);
                    blades.Add(tuftHeight * (1f - 0.4f * outer) * (0.85f + 0.3f * random.NextSingle()));
                    blades.Add(thinning);                                   // thinning key
                    blades.Add(random.NextSingle() * random.NextSingle());  // colour variation
                    blades.Add(color.X);
                    blades.Add(color.Y);
                    blades.Add(color.Z);
                    blades.Add(variety);
                    blades.Add(flexibility);
                    blades.Add(1f); // growth at build time
                    blades.Add(0f); // growth per second
                }
                // Where a building cleared the ground, no tuft; where the grass grows back, shorter
                // tufts, fewer of them (the thinning key picks which come first). The tuft is changed
                // after drawing its random numbers, so the rest of the tile stays exactly as it was.
                // (Planted grass: the clump's own place, so tufts spilling past the patch grow with it.)
                var growAt = planted ? center : root;
                var state = GrowthState?.Invoke(growAt.X, growAt.Z) ?? (Growth: 1f, Rate: 0f);
                if (state.Growth <= 0f && state.Rate <= 0f)
                    blades.RemoveRange(tuftStart, blades.Count - tuftStart);
                else
                {
                    float elapsed = (Environment.TickCount64 - builtAt) / 1000f;
                    for (int at = tuftStart; at < blades.Count; at += FloatsPerBlade)
                    {
                        blades[at + 13] = state.Growth - elapsed * state.Rate;
                        blades[at + 14] = state.Rate;
                    }
                }
            }
            // Extra species use their own stream: adding them never rearranges existing grass.
            var extra = new ClumpRandom(seed ^ unchecked((uint)(b + 1) * 0x85ebca6bu));
            float patch = SpeciesNoise.Noise(center.X * 0.085f, center.Z * 0.085f);
            if (extra.NextSingle() > 0.16f + 0.12f * SmoothStep(-0.4f, 0.4f, patch)) continue;
            bool rosette = extra.NextSingle() < 0.6f + 0.2f * patch;
            int leaves = rosette ? 5 + extra.Next(3) : 4 + extra.Next(3);
            float spinExtra = extra.NextSingle() * MathF.Tau;
            float keyExtra = extra.NextSingle();
            float shapeExtra = (rosette ? 1f : 2f) + extra.NextSingle();
            // Short clearings keep both additions low; tall meadows retain the old canopy.
            float heightExtra = (rosette ? 0.55f : 0.9f) * (0.8f + extra.NextSingle() * 0.4f) * float.Lerp(1f, 0.55f, low);
            var growthExtra = GrowthState?.Invoke(center.X, center.Z) ?? (Growth: 1f, Rate: 0f);
            if (growthExtra.Growth <= 0f && growthExtra.Rate <= 0f) continue;
            float elapsedExtra = (Environment.TickCount64 - builtAt) / 1000f;
            for (int k = 0; k < leaves; k++)
            {
                float facing = spinExtra + (k + extra.NextSingle() * 0.35f) * MathF.Tau / leaves;
                blades.Add(center.X);
                blades.Add(center.Y);
                blades.Add(center.Z);
                blades.Add(0.6f + extra.NextSingle() * 0.35f);
                blades.Add(facing);
                blades.Add(heightExtra * (0.8f + extra.NextSingle() * 0.3f));
                blades.Add(keyExtra);
                blades.Add(extra.NextSingle());
                blades.Add(color.X);
                blades.Add(color.Y);
                blades.Add(color.Z);
                blades.Add(shapeExtra);
                blades.Add(rosette ? 0.55f : 0.95f);
                blades.Add(growthExtra.Growth - elapsedExtra * growthExtra.Rate);
                blades.Add(growthExtra.Rate);
            }
        }
        // The verge's tufts (Verge), on their own stream so the meadow's grass stays as it was: a
        // few candidate places a square metre, kept as the verge is thick; each a crowd of short
        // tufts, a few of them tall.
        if (Verge is { } verge)
        {
            var random = new ClumpRandom(seed ^ 0x27d4eb2fu);
            int candidates = (int)(TileSize * TileSize * VergeClumpsPerSquareMetre);
            for (int b = 0; b < candidates; b++)
            {
                float lx = random.NextSingle() * TileSize, lz = random.NextSingle() * TileSize;
                float keep = random.NextSingle(), tallRoll = random.NextSingle(), sizeRoll = random.NextSingle();
                float strength = verge(x0 + lx, z0 + lz);
                if (keep >= strength) continue;
                int i = (int)(lx / t), j = (int)(lz / t);
                float fx = (x0 + lx) / t - 0.5f - i0, fz = (z0 + lz) / t - 0.5f - j0;
                int ci = (int)MathF.Floor(fx), cj = (int)MathF.Floor(fz);
                float ux = fx - ci, uz = fz - cj;
                float y = float.Lerp(float.Lerp(S(ci, cj), S(ci + 1, cj), ux), float.Lerp(S(ci, cj + 1), S(ci + 1, cj + 1), ux), uz);
                float gx = (S(i + 1, j) - S(i - 1, j)) / (2 * t), gz = (S(i, j + 1) - S(i, j - 1)) / (2 * t);
                float normalY = 1f / MathF.Sqrt(1 + gx * gx + gz * gz);
                var center = new Vector3(x0 + lx, y - 0.02f, z0 + lz);
                if (normalY < 0.6f || y < TerrainField.WaterLevel + 1f) continue;
                var color = GroundMaterials.SurfaceColor(center + new Vector3(0, 0.02f, 0), normalY);
                bool tall = tallRoll < VergeTallChance;
                // Thicker where the verge is thick: more tufts, crowded closer.
                int tufts = tall ? 1 + random.Next(2) : 2 + (int)(sizeRoll * (2f + 4f * strength));
                for (int q = 0; q < tufts; q++)
                {
                    float a = random.NextSingle() * MathF.Tau, d = VergeClumpRadius * MathF.Sqrt(random.NextSingle());
                    float ox = MathF.Cos(a) * d, oz = MathF.Sin(a) * d;
                    var root = new Vector3(center.X + ox, center.Y + gx * ox + gz * oz, center.Z + oz);
                    float r = random.NextSingle();
                    float tuftHeight = tall ? float.Lerp(VergeTallMin, VergeTallMax, r) : float.Lerp(VergeShortMin, VergeShortMax, r * r);
                    int bladeCount = tall ? MaxTuft : MinTuft + 2 + random.Next(MaxTuft - MinTuft - 1);
                    float variety = random.NextSingle(), flexibility = 0.55f + 0.45f * random.NextSingle();
                    float thinning = random.NextSingle(), spin = random.NextSingle() * MathF.Tau;
                    // Full grown where any grass grows (the path's fade shortens the meadow round them,
                    // so they stand out and frame it), none on the bare middle.
                    var state = GrowthState?.Invoke(root.X, root.Z) ?? (Growth: 1f, Rate: 0f);
                    bool gone = state.Growth <= 0f && state.Rate <= 0f;
                    state = (1f, 0f);
                    float elapsed = (Environment.TickCount64 - builtAt) / 1000f;
                    for (int k = 0; k < bladeCount; k++)
                    {
                        float facing = spin + (k + 0.4f * random.NextSingle()) * MathF.Tau / bladeCount;
                        float outer = k / (float)(bladeCount - 1);
                        var jitter = new Vector2(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 0.04f;
                        float bend = 0.05f + 0.45f * outer + 0.15f * random.NextSingle();
                        float height = tuftHeight * (1f - 0.35f * outer) * (0.85f + 0.3f * random.NextSingle());
                        float shade = random.NextSingle() * random.NextSingle();
                        if (gone) continue;
                        blades.AddRange([root.X + jitter.X, root.Y, root.Z + jitter.Y, bend, facing, height, thinning, shade,
                            color.X, color.Y, color.Z, variety, flexibility, state.Growth - elapsed * state.Rate, state.Rate]);
                    }
                }
            }
        }
        // The marker tufts (Markers): a thick crowd of tall tufts, full grown whatever the path's
        // wear, and the last to go when the grass thins with distance.
        if (Markers is { } markers)
            foreach (var marker in markers)
            {
                float lx = marker.X - x0, lz = marker.Y - z0;
                if (lx < 0f || lx >= TileSize || lz < 0f || lz >= TileSize) continue;
                int i = (int)(lx / t), j = (int)(lz / t);
                float fx = (x0 + lx) / t - 0.5f - i0, fz = (z0 + lz) / t - 0.5f - j0;
                int ci = (int)MathF.Floor(fx), cj = (int)MathF.Floor(fz);
                float ux = fx - ci, uz = fz - cj;
                float y = float.Lerp(float.Lerp(S(ci, cj), S(ci + 1, cj), ux), float.Lerp(S(ci, cj + 1), S(ci + 1, cj + 1), ux), uz);
                float gx = (S(i + 1, j) - S(i - 1, j)) / (2 * t), gz = (S(i, j + 1) - S(i, j - 1)) / (2 * t);
                float normalY = 1f / MathF.Sqrt(1 + gx * gx + gz * gz);
                if (normalY < 0.6f || y < TerrainField.WaterLevel + 1f) continue;
                var center = new Vector3(marker.X, y - 0.02f, marker.Y);
                var color = GroundMaterials.SurfaceColor(center + new Vector3(0, 0.02f, 0), normalY);
                var random = new ClumpRandom(unchecked((uint)((int)MathF.Floor(marker.X * 10f) * 73856093 ^ (int)MathF.Floor(marker.Y * 10f) * 19349663)) | 1u);
                int tufts = MarkerTuftsMin + random.Next(MarkerTuftsMax - MarkerTuftsMin + 1);
                for (int q = 0; q < tufts; q++)
                {
                    float a = random.NextSingle() * MathF.Tau, d = MarkerRadius * MathF.Sqrt(random.NextSingle());
                    float ox = MathF.Cos(a) * d, oz = MathF.Sin(a) * d;
                    var root = new Vector3(center.X + ox, center.Y + gx * ox + gz * oz, center.Z + oz);
                    // Tallest in the middle of the crowd.
                    float tuftHeight = float.Lerp(MarkerMin, MarkerMax, random.NextSingle()) * (1f - 0.35f * d / MarkerRadius);
                    int bladeCount = MaxTuft + 2;
                    float variety = random.NextSingle(), flexibility = 0.55f + 0.45f * random.NextSingle();
                    float thinning = random.NextSingle() * 0.1f, spin = random.NextSingle() * MathF.Tau;
                    for (int k = 0; k < bladeCount; k++)
                    {
                        float facing = spin + (k + 0.4f * random.NextSingle()) * MathF.Tau / bladeCount;
                        float outer = k / (float)(bladeCount - 1);
                        var jitter = new Vector2(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 0.04f;
                        float bend = 0.05f + 0.45f * outer + 0.15f * random.NextSingle();
                        float height = tuftHeight * (1f - 0.35f * outer) * (0.85f + 0.3f * random.NextSingle());
                        blades.AddRange([root.X + jitter.X, root.Y, root.Z + jitter.Y, bend, facing, height, thinning,
                            random.NextSingle() * random.NextSingle(), color.X, color.Y, color.Z, variety, flexibility, 1f, 0f]);
                    }
                }
            }
        // The columns the tufts stand in.
        ulong columns = 0;
        for (int at = 0; at < blades.Count; at += FloatsPerBlade)
        {
            int i = Math.Clamp((int)MathF.Floor(blades[at] - x0), 0, (int)TileSize - 1), j = Math.Clamp((int)MathF.Floor(blades[at + 2] - z0), 0, (int)TileSize - 1);
            columns |= 1UL << (j * (int)TileSize + i);
        }
        // Sorted by thinning key (see Draw).
        int total = blades.Count / FloatsPerBlade;
        var keys = new float[total];
        var order = new int[total];
        for (int i = 0; i < total; i++) (keys[i], order[i]) = (blades[i * FloatsPerBlade + 6], i);
        Array.Sort(keys, order);
        var sorted = new float[blades.Count];
        for (int i = 0; i < total; i++)
            for (int f = 0; f < FloatsPerBlade; f++)
                sorted[i * FloatsPerBlade + f] = blades[order[i] * FloatsPerBlade + f];
        return (sorted, keys, columns);
    }

    private void Upload(Tile tile, float[] blades, float[] keys)
    {
        if (tile.Ready)
        {
            // A rebuilt tile: its new blades replace the old ones.
            _gl.DeleteBuffer(tile.Vbo);
            _gl.DeleteVertexArray(tile.Vao);
        }
        tile.Vao = _gl.GenVertexArray();
        tile.Vbo = _gl.GenBuffer();
        _gl.BindVertexArray(tile.Vao);

        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, tile.Vbo);
        fixed (float* p = blades)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(blades.Length * sizeof(float)), p, BufferUsageARB.StaticDraw);
        uint stride = FloatsPerBlade * sizeof(float);
        _gl.VertexAttribPointer(1, 4, VertexAttribPointerType.Float, false, stride, (void*)0);
        _gl.EnableVertexAttribArray(1);
        _gl.VertexAttribPointer(2, 4, VertexAttribPointerType.Float, false, stride, (void*)(4 * sizeof(float)));
        _gl.EnableVertexAttribArray(2);
        _gl.VertexAttribPointer(3, 3, VertexAttribPointerType.Float, false, stride, (void*)(8 * sizeof(float)));
        _gl.EnableVertexAttribArray(3);
        _gl.VertexAttribDivisor(1, 1);
        _gl.VertexAttribDivisor(2, 1);
        _gl.VertexAttribDivisor(3, 1);

        _gl.VertexAttribPointer(4, 4, VertexAttribPointerType.Float, false, stride, (void*)(11 * sizeof(float)));
        _gl.EnableVertexAttribArray(4);
        _gl.VertexAttribDivisor(4, 1);

        _gl.BindVertexArray(0);
        tile.Count = blades.Length / FloatsPerBlade;
        tile.Keys = keys;
        tile.MinY = float.MaxValue;
        tile.MaxY = float.MinValue;
        for (int at = 0; at < blades.Length; at += FloatsPerBlade)
        {
            tile.MinY = MathF.Min(tile.MinY, blades[at + 1]);
            tile.MaxY = MathF.Max(tile.MaxY, blades[at + 1] + blades[at + 5]);
        }
        tile.Ready = true;
    }

    private static float DistanceToTile(Vector3 p, int tx, int tz)
    {
        float dx = MathF.Max(MathF.Max(tx * TileSize - p.X, p.X - (tx + 1) * TileSize), 0);
        float dz = MathF.Max(MathF.Max(tz * TileSize - p.Z, p.Z - (tz + 1) * TileSize), 0);
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    public void Dispose()
    {
        _disposed = true;
        foreach (var tile in _tiles.Values)
        {
            if (!tile.Ready) continue;
            _gl.DeleteBuffer(tile.Vbo);
            _gl.DeleteVertexArray(tile.Vao);
        }
        _tiles.Clear();
        while (_done.TryDequeue(out _)) { }
    }
}
