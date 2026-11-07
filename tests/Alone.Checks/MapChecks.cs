using System.Numerics;
using Alone.Rendering;
using Alone.World;

static partial class Checks
{
    // The map (7 November 2026): each cell worked out on the thread pool, water where the ground is under the water, the same from the same
    // seed; explored about where the player went, kept across a save.
    public static void WorldMapCells()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        var ancient = new AncientWorld(terrain, spawn, 1337);
        terrain.Antiquities = ancient;
        var paths = new Footpaths(ancient.FirstTrail, ancient);
        using var trees = new TreeField(terrain, 1337);
        var map = new WorldMap(terrain, paths, trees);
        var probes = new List<Vector2>();
        for (int i = 0; i < 400; i++) probes.Add(spawn + new Vector2((i % 20 - 10) * 13.7f, (i / 20 - 10) * 13.7f));
        foreach (var p in probes) map.At(p.X, p.Y);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (probes.Any(p => map.At(p.X, p.Y) == 0) && watch.Elapsed.TotalSeconds < 20) Thread.Sleep(20);
        Require(probes.All(p => map.At(p.X, p.Y) != 0), "la mappa non calcola le celle attorno alla partenza in 20 s");
        int water = 0, wrong = 0;
        var kinds = new HashSet<WorldMap.Kind>();
        foreach (var p in probes)
        {
            var kind = (WorldMap.Kind)(map.At(p.X, p.Y) & 63);
            kinds.Add(kind);
            // The cell's middle decides it: the probe's own height only where the cell is wholly on one side of the water.
            var mid = (new Vector2(MathF.Floor(p.X / WorldMap.CellSize), MathF.Floor(p.Y / WorldMap.CellSize)) + new Vector2(0.5f)) * WorldMap.CellSize;
            bool under = terrain.Height(mid.X, mid.Y) < TerrainField.WaterLevel;
            if (under) water++;
            if (under != kind is WorldMap.Kind.Water or WorldMap.Kind.DeepWater) wrong++;
        }
        Require(wrong == 0, $"{wrong} celle della mappa d'acqua sulla terra o di terra nell'acqua");
        Require(kinds.Count >= 3, $"la mappa attorno alla partenza ha solo {kinds.Count} tipi di cella ({string.Join(", ", kinds)})");
        var start = new Vector3(spawn.X, 0f, spawn.Y);
        Require(!map.Explored(spawn.X, spawn.Y) && map.Reveal(start) && map.Explored(spawn.X, spawn.Y) && map.Explored(spawn.X + 180f, spawn.Y)
            && !map.Explored(spawn.X + 260f, spawn.Y), "la mappa non segna esplorato attorno al giocatore (entro 200 m), o lo segna oltre");
        var saved = map.Save();
        var again = new WorldMap(terrain, paths, trees);
        again.Load(saved);
        Require(again.Explored(spawn.X + 180f, spawn.Y) && !again.Explored(spawn.X + 260f, spawn.Y), "le zone esplorate non tornano dal salvataggio");
        Console.WriteLine($"        {probes.Count} celle attorno alla partenza: {water} d'acqua, tipi {string.Join(", ", kinds)}; {saved.Count} quadretti esplorati");
    }
}
