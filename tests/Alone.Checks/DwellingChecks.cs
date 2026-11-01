using System.Numerics;
using Alone;
using Alone.Rendering;
using Alone.World;

static partial class Checks
{
    // The houses of the set (1 November 2026): beside the first tower, the way of cobbles between the doors; in by the door, past the
    // furniture; up the outer stair and in by the door above when there is a floor above; a bed, a table with two chairs, a lamp a floor.
    public static void DwellingsByTheTower()
    {
        int two = 0, one = 0, verandas = 0;
        foreach (int seed in (ReadOnlySpan<int>)[1337, 7, 42, 2024])
        foreach (var plan in new[] { DwellingPlan.Trial, DwellingPlan.Trial with { Floors = 1, Veranda = false }, DwellingPlan.Vary(seed), DwellingPlan.Vary(seed + 1) })
        {
            var terrain = new TerrainField(seed);
            var spawn = WorldScene.FindSpawn(terrain);
            var ancient = new AncientWorld(terrain, spawn, seed);
            terrain.Antiquities = ancient;
            var paths = new Footpaths(ancient.FirstTrail, ancient);
            bool Taken(float x, float z) => paths.Bare(x, z) > 0f || ancient.Covers(x, z);
            var tower = Tower.Place(terrain, spawn, Taken, seed);
            if (tower is null) continue;
            var home = Dwelling.Place(terrain, tower, spawn, Taken, seed, plan);
            Require(home is not null, $"seme {seed}: nessun posto per la casa accanto alla torre");
            terrain.SetSites([tower.Site, home!.Site]);
            if (seed == 1337 && plan == DwellingPlan.Trial)
                Console.WriteLine($"        casa di prova: mezzo {home.Middle} quarto {home.Quarter} porta {home.Threshold(0f)} davanti {home.Threshold(4f)} torre {tower.Threshold(0f)} partenza {spawn}");
            Require(Vector3.Distance(home.Middle, tower.Middle) < 30f, $"seme {seed}: la casa è lontana dalla torre");
            Near(home.Middle.Y, tower.Middle.Y, 0.01f, $"seme {seed}: la casa non è alla quota della torre");
            var walk = home.Walk(tower, seed);
            Require(walk.Stones > 40, $"seme {seed}: il vialetto ha {walk.Stones} ciottoli");
            Require(walk.Bare(walk.Points[walk.Points.Count / 2].X, walk.Points[walk.Points.Count / 2].Y) > 0.5f, $"seme {seed}: il vialetto non consuma il terreno");
            Require(Vector2.Distance(walk.Points[0], tower.Threshold(0f)) < 1f && Vector2.Distance(walk.Points[^1], home.Threshold(0f)) < 1f, $"seme {seed}: il vialetto non arriva alle porte");

            var architecture = new Structures();
            void Rebuild()
            {
                architecture.Clear(); architecture.Add(home.Pieces); architecture.Add(home.Doors.Select(d => d.Stop));
                architecture.AddGuards(home.Guards); architecture.AddGuards(WorldScene.FurnitureBlocks(home));
            }
            Rebuild();
            var ground = new Ground(terrain, new Blocks(terrain), architecture);
            float level = home.Middle.Y;
            var at = (float x, float y, float z) => home.InWorldAt(new Vector3(x, y, z));
            Require(architecture.Inside(home.DoorMiddle), $"seme {seed}: la porta chiusa si attraversa");
            bool upper = plan.Floors == 2;
            Require(home.Doors.Count == (upper ? 2 : 1) && home.Lamps.Count == plan.Floors, $"seme {seed}: {home.Doors.Count} porte e {home.Lamps.Count} lampade su {plan.Floors} piani");
            Require(home.Furniture.Count(f => f.Model == "chair") == 2 && home.Furniture.Count(f => f.Model.StartsWith("table")) == 1 && home.Furniture.Count(f => f.Model.StartsWith("bed")) == 1,
                $"seme {seed}: mancano letto, tavolo o le due sedie");
            Require(home.Furniture.Any(f => f.Model.StartsWith("banner")), $"seme {seed}: nessun drappo");
            foreach (var d in home.Doors) d.Set(true);
            for (int i = 0; i < 40; i++) home.Update(0.02f, out _);
            Rebuild();

            var body = at(Dwelling.DoorX, 0f, -1.5f);
            void Walk(Vector3 goal, string what)
            {
                for (int step = 0; step < 900; step++)
                {
                    var way = new Vector3(goal.X - body.X, 0f, goal.Z - body.Z);
                    if (way.Length() < 0.05f) break;
                    var velocity = Vector3.Normalize(way) * MathF.Min(1f, way.Length() / 0.02f);
                    body += velocity * 0.02f;
                    body.Y = ground.Height(body.X, body.Z, body.Y + 0.5f);
                    architecture.ResolveCollision(ref body, ref velocity, Player.BodyRadius, Player.Height, 0.55f);
                    Require(!architecture.Overlaps(body + new Vector3(-0.15f, 0.6f, -0.15f), body + new Vector3(0.15f, 1.15f, 0.15f)), $"seme {seed}, {what}: si batte la testa a {body.Y - level:0.00} m");
                }
                Require(new Vector2(goal.X - body.X, goal.Z - body.Z).Length() < 0.15f, $"seme {seed}, {what}: fermi a {body - goal}, quota {body.Y - level:0.00}");
            }
            body.Y = ground.Height(body.X, body.Z, level + 0.5f);
            Walk(at(Dwelling.DoorX, 0f, 1.2f), "dalla porta");
            Walk(at(0f, 0f, 2.6f), "in mezzo alla stanza");
            Require(home.Indoors(body), $"seme {seed}: la stanza non conta come interno");
            if (upper)
            {
                body = at(-plan.Half - Dwelling.StairWide / 2f, 0f, home.StairFootZ - 1f);
                body.Y = ground.Height(body.X, body.Z, level + 0.5f);
                Walk(at(-plan.Half - Dwelling.StairWide / 2f, 0f, home.UpDoorZ), "sulla scala");
                Near(body.Y, level + Dwelling.FloorTop, 0.05f, $"seme {seed}: la scala non porta al pianerottolo");
                Walk(at(-1.2f, 0f, home.UpDoorZ), "dalla porta di sopra");
                Walk(at(-0.3f, 0f, 2.6f), "nella stanza di sopra");
                Near(body.Y, level + Dwelling.FloorTop, 0.06f, $"seme {seed}: la stanza di sopra è a un'altra quota");
                Require(home.Indoors(body), $"seme {seed}: la stanza di sopra non conta come interno");
                two++;
            }
            else one++;
            if (plan.Veranda)
            {
                verandas++;
                Require(architecture.Inside(at(plan.Half + 1f, 0.08f, plan.Depth / 2f)), $"seme {seed}: la veranda non ha pavimento");
            }
            if (seed == 1337 && plan == DwellingPlan.Trial)
            {
                int triangles = StructureRenderer.Vertices(home.Pieces, StructureRenderer.Finish.Weathered, home.Middle.Y - 0.25f).Length / (13 * 3);
                Console.WriteLine($"        casa vicina: {triangles} triangoli, {walk.Stones} ciottoli");
                Require(triangles < 150_000, $"la casa vicina è di {triangles} triangoli");
            }
        }
        Require(two > 0 && one > 0 && verandas > 0, "il gruppo di case non varia");
        Console.WriteLine($"        {two} case a due piani, {one} a uno, {verandas} con veranda");
    }
}
