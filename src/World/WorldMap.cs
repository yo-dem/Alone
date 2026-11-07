using System.Collections.Concurrent;
using System.Numerics;

namespace Alone.World;

/// <summary>
/// The map (7 November 2026: "una minimappa in alto a sinistra che fa vedere un triangolino al centro e una versione stilizzata del mondo
/// attorno... Premendo il tasto M la minimappa diventa una mappa che occupa tutto lo schermo... mostra in chiaro le zone esplorate e in nero
/// le parti da esplorare... prendi spunto dalla mappa di fallout 3 ma rendere il tutto un po' più pixel art"; the world's own colours, few of
/// them: the user's choice). The world in cells of <see cref="CellSize"/> metres, each one of a few flat colours (<see cref="Kind"/>) in three
/// shades of light from the north-west; worked out a chunk at a time on the thread pool, from the seed as everything else (nothing is stored
/// but what was explored). Explored: cells of <see cref="ExploreCell"/> within <see cref="RevealRadius"/> of where the player went (what the
/// minimap showed), kept in the save.
/// </summary>
public sealed class WorldMap
{
    public const float CellSize = 4f;
    public const int ChunkCells = 64;
    public const float ExploreCell = 16f, RevealRadius = 200f; // (96, what the minimap shows, until the evening of 7 November 2026: "vorrei che vedesse un area più grande sbloccata")

    /// <summary>What a cell shows.</summary>
    public enum Kind : byte { Pending, DeepWater, Water, Beach, Sand, Hay, Meadow, WoodsIndigo, WoodsPink, WoodsTeal, Rock, Snow, Path }

    private readonly TerrainField _terrain;
    private readonly Footpaths _paths;
    private readonly TreeField _trees;
    private readonly ConcurrentDictionary<(int, int), byte[]> _chunks = new();
    private readonly ConcurrentDictionary<(int, int), bool> _asked = new();
    private readonly HashSet<long> _explored = new();
    private (int X, int Z) _lastReveal = (int.MinValue, int.MinValue);

    public WorldMap(TerrainField terrain, Footpaths paths, TreeField trees) => (_terrain, _paths, _trees) = (terrain, paths, trees);

    /// <summary>
    /// A cell's look at a point of the world: its kind (low 6 bits) and its shade (high 2: 0 lit, 1 plain, 2 in shadow);
    /// <see cref="Kind.Pending"/> while its chunk is being worked out (asked for here).
    /// </summary>
    public byte At(float x, float z)
    {
        int cx = (int)MathF.Floor(x / CellSize), cz = (int)MathF.Floor(z / CellSize);
        int kx = FloorDiv(cx, ChunkCells), kz = FloorDiv(cz, ChunkCells);
        if (!_chunks.TryGetValue((kx, kz), out var chunk))
        {
            if (_asked.TryAdd((kx, kz), true)) ThreadPool.QueueUserWorkItem(_ =>
            {
                try { _chunks[(kx, kz)] = Work(kx, kz); }
                catch (Exception e) { Console.Error.WriteLine($"mappa: pezzo {kx},{kz} non calcolato: {e.Message}"); } // (it stays pending: never a crash for the map)
            });
            return 0;
        }
        return chunk[(cz - kz * ChunkCells) * ChunkCells + cx - kx * ChunkCells];
    }

    public bool Explored(float x, float z) => _explored.Contains(Key((int)MathF.Floor(x / ExploreCell), (int)MathF.Floor(z / ExploreCell)));

    /// <summary>The player at <paramref name="at"/> (the feet): the cells about them become explored. Returns whether any did.</summary>
    public bool Reveal(Vector3 at)
    {
        int ex = (int)MathF.Floor(at.X / ExploreCell), ez = (int)MathF.Floor(at.Z / ExploreCell);
        if ((ex, ez) == _lastReveal) return false;
        _lastReveal = (ex, ez);
        int reach = (int)MathF.Ceiling(RevealRadius / ExploreCell);
        bool any = false;
        for (int dz = -reach; dz <= reach; dz++)
        for (int dx = -reach; dx <= reach; dx++)
        {
            float mx = (ex + dx + 0.5f) * ExploreCell - at.X, mz = (ez + dz + 0.5f) * ExploreCell - at.Z;
            if (mx * mx + mz * mz <= RevealRadius * RevealRadius) any |= _explored.Add(Key(ex + dx, ez + dz));
        }
        return any;
    }

    public List<long> Save() => [.. _explored];
    public void Load(IEnumerable<long> explored)
    {
        _explored.Clear();
        _explored.UnionWith(explored);
        _lastReveal = (int.MinValue, int.MinValue);
    }

    private static long Key(int x, int z) => ((long)x << 32) | (uint)z;
    private static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);

    // A chunk: the heights over it and a cell more each side (for the light), then each cell's kind and shade.
    private byte[] Work(int kx, int kz)
    {
        int n = ChunkCells, x0 = kx * n, z0 = kz * n;
        var heights = new float[(n + 1) * (n + 1)];
        for (int j = 0; j <= n; j++)
        for (int i = 0; i <= n; i++)
            heights[j * (n + 1) + i] = _terrain.Height((x0 + i - 0.5f) * CellSize, (z0 + j - 0.5f) * CellSize);
        var cells = new byte[n * n];
        for (int j = 0; j < n; j++)
        for (int i = 0; i < n; i++)
        {
            float x = (x0 + i + 0.5f) * CellSize, z = (z0 + j + 0.5f) * CellSize;
            float h = heights[(j + 1) * (n + 1) + i + 1], nw = heights[j * (n + 1) + i];
            var kind = KindAt(x, z, h, MathF.Abs(h - heights[(j + 1) * (n + 1) + i]) + MathF.Abs(h - heights[j * (n + 1) + i + 1]));
            // Lit facing the north-west, in shadow facing away (water flat).
            int shade = kind is Kind.DeepWater or Kind.Water ? 1 : h - nw > Relief ? 0 : nw - h > Relief ? 2 : 1;
            cells[j * n + i] = (byte)((int)kind | shade << 6);
        }
        return cells;
    }

    private const float Relief = 0.9f, Steep = 4.5f;

    private Kind KindAt(float x, float z, float h, float rise)
    {
        float water = TerrainField.WaterLevel;
        if (h < water - 3f) return Kind.DeepWater;
        if (h < water) return Kind.Water;
        if (_paths.Bare(x, z) > 0.5f) return Kind.Path;
        if (rise > Steep) return Kind.Rock;
        if (GroundMaterials.Snow(x, z, h) > 0.5f) return Kind.Snow;
        if (GroundMaterials.Desert(x, z, h) > 0.5f) return Kind.Sand;
        if (h < water + 1.2f) return Kind.Beach;
        if (_trees.Wooded(x, z, h))
        {
            var family = GroundMaterials.Biome(x, z, h);
            return family.Y >= family.X && family.Y >= family.Z ? Kind.WoodsPink : family.Z >= family.X ? Kind.WoodsTeal : Kind.WoodsIndigo;
        }
        var grass = GroundMaterials.GrassColor(x, z);
        return grass.Y > grass.X * 1.05f ? Kind.Meadow : Kind.Hay;
    }
}
