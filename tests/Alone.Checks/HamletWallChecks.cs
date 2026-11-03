using System.Numerics;
using Alone.Rendering;
using Alone.World;

static partial class Checks
{
    // Before every door of a hamlet nothing stands, no post, no wall (3 November 2026); under La Torre walls round the hamlet, the lane out by their gate.
    public static void HamletDoorsAndWalls()
    {
        foreach (int seed in (ReadOnlySpan<int>)[1337, 7, 42, 2024])
        {
            var terrain = new TerrainField(seed);
            var spawn = WorldScene.FindSpawn(terrain);
            var ancient = new AncientWorld(terrain, spawn, seed);
            terrain.Antiquities = ancient;
            var paths = new Footpaths(ancient.FirstTrail, ancient);
            bool Taken(float x, float z) => paths.Bare(x, z) > 0f || ancient.Covers(x, z);
            if (Tower.Place(terrain, spawn, Taken, seed) is not { } tower) continue;
            var (houses, walk, _) = Dwelling.Hamlet(terrain, tower, spawn, Taken, paths.TrailBare, seed, DwellingPlan.Trial)!.Value;
            Building[] buildings = [tower, .. houses];
            var posts = houses.SelectMany(h => h.PostFeet).ToList();
            var walls = tower.OutworkFeet;
            foreach (var b in buildings)
            {
                Vector2 sill = b.Threshold(0f), way = Vector2.Normalize(b.Threshold(1f) - sill);
                bool Before(Vector2 p) { var d = p - sill; return Vector2.Dot(d, way) is > -0.3f and < 7f && MathF.Abs(d.X * way.Y - d.Y * way.X) < 1.4f; }
                foreach (var p in posts) Require(!Before(p), $"seme {seed}: un palo davanti a una porta, a {p.X:0.0} {p.Y:0.0}");
                foreach (var (min, max) in walls)
                    for (float x = min.X; x <= max.X; x += 0.1f)
                        for (float z = min.Y; z <= max.Y; z += 0.1f)
                            Require(!Before(new(x, z)), $"seme {seed}: un muretto davanti a una porta, a {x:0.0} {z:0.0}");
            }
            Require(tower.Pieces.All(p => !float.IsNaN(p.A.X + p.A.Y + p.A.Z + p.B.X + p.B.Y + p.B.Z + p.R0 + p.R1)), $"seme {seed}: un pezzo della torre senza misura (NaN)");
            Require(walls.Count > 40, $"seme {seed}: solo {walls.Count} tratti di muretto attorno al borgo");
            foreach (var p in walk.Points)
                Require(!walls.Any(w => p.X > w.Min.X - 0.3f && p.X < w.Max.X + 0.3f && p.Y > w.Min.Y - 0.3f && p.Y < w.Max.Y + 0.3f), $"seme {seed}: il viale passa sotto un muretto a {p.X:0.0} {p.Y:0.0}");
            foreach (var h in houses)
                Require(!walls.Any(w => h.Covers((w.Min.X + w.Max.X) / 2f, (w.Min.Y + w.Max.Y) / 2f)), $"seme {seed}: un muretto dentro una casa");
            // Paved inside the walls, in patches with the meadow between; none outside; no grass where it is paved.
            int inside = 0, paved = 0;
            var (lo, hi) = (tower.Enclosure.Aggregate(Vector2.Min), tower.Enclosure.Aggregate(Vector2.Max));
            for (float x = lo.X - 6f; x <= hi.X + 6f; x += 0.7f)
                for (float z = lo.Y - 6f; z <= hi.Y + 6f; z += 0.7f)
                {
                    float p = walk.Paved(x, z);
                    if (p > 0f) inside++;
                    if (p > 0.6f) { paved++; Require(walk.Bare(x, z) > 0.5f, $"seme {seed}: erba fra le pietre a {x:0.0} {z:0.0}"); }
                    if (x < lo.X - 0.5f || x > hi.X + 0.5f || z < lo.Y - 0.5f || z > hi.Y + 0.5f) Require(p == 0f, $"seme {seed}: lastricato fuori dalle mura a {x:0.0} {z:0.0}");
                }
            Require(paved > inside * 0.3f && paved < inside * 0.85f, $"seme {seed}: lastricato {paved} punti su {inside} dentro le mura");
            Console.WriteLine($"        lastricato: {100f * paved / inside:0}% del borgo");
            float length = walls.Sum(w => MathF.Max(w.Max.X - w.Min.X, w.Max.Y - w.Min.Y));
            Console.WriteLine($"        seme {seed}: {posts.Count} pali, {walls.Count} tratti di muretto, {length:0} m, {tower.Pieces.Count} pezzi della torre");
        }
    }
}
