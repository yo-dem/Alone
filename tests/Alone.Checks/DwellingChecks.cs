using System.Numerics;
using Alone;
using Alone.Rendering;
using Alone.World;

static partial class Checks
{
    // The hamlet (1 November 2026): at least three houses square to a lane straight out from the tower's door, their doors to it; in by
    // the door, past the furniture; up the outer stair and in by the door above; a bed, a table with two chairs, a lamp a floor.
    public static void DwellingsByTheTower()
    {
        int two = 0, one = 0, verandas = 0;
        foreach (int seed in (ReadOnlySpan<int>)[1337, 7, 42, 2024])
        foreach (var first in new[] { DwellingPlan.Trial, DwellingPlan.Trial with { Floors = 1, Veranda = false } })
        {
            var terrain = new TerrainField(seed);
            var spawn = WorldScene.FindSpawn(terrain);
            var ancient = new AncientWorld(terrain, spawn, seed);
            terrain.Antiquities = ancient;
            var paths = new Footpaths(ancient.FirstTrail, ancient);
            bool Taken(float x, float z) => paths.Bare(x, z) > 0f || ancient.Covers(x, z);
            var tower = Tower.Place(terrain, spawn, Taken, seed);
            if (tower is null) continue;
            var hamlet = Dwelling.Hamlet(terrain, tower, spawn, Taken, paths.TrailBare, seed, first);
            Require(hamlet is not null, $"seme {seed}: nessun posto per il borgo accanto alla torre");
            var (houses, walk) = hamlet!.Value;
            Console.WriteLine($"        seme {seed}: {houses.Count} case, {walk.Stones} ciottoli");
            Require(houses.Count >= 3, $"seme {seed}: solo {houses.Count} case lungo il viale");
            terrain.SetSites(new[] { tower.Site }.Concat(houses.Select(h => h.Site)));
            // The lane: from the tower's door, nearly straight along the way it looks, worn, cobbled.
            Vector2 door = tower.Threshold(0f), ahead = Vector2.Normalize(tower.Threshold(1f) - door), across = new(-ahead.Y, ahead.X);
            Require(Vector2.Distance(walk.Points[0], door) < 1f, $"seme {seed}: il viale non parte dalla porta della torre");
            foreach (var p in walk.Points) Require(MathF.Abs(Vector2.Dot(p - door, across)) < 0.6f, $"seme {seed}: il viale non è dritto");
            Require(walk.Bare(walk.Points[walk.Points.Count / 2].X, walk.Points[walk.Points.Count / 2].Y) > 0.5f, $"seme {seed}: il viale non consuma il terreno");
            Require(walk.Stones > 200, $"seme {seed}: il viale ha {walk.Stones} ciottoli");
            foreach (var p in walk.Points) Require(!tower.Covers(p.X, p.Y) && !houses.Any(h => h.Covers(p.X, p.Y)) || Vector2.Distance(p, door) < 1f, $"seme {seed}: il viale passa sotto una costruzione");
            foreach (var home in houses)
            {
            var plan = home.Plan;
            // Square to the lane, its door to it.
            var look = Vector2.Normalize(home.Threshold(1f) - home.Threshold(0f));
            var off = new Vector2(home.Middle.X, home.Middle.Z) - door;
            Require(MathF.Abs(Vector2.Dot(look, ahead)) < 0.01f && Vector2.Dot(look, across) * Vector2.Dot(off, across) < 0f, $"seme {seed}: una casa non guarda il viale");
            foreach (var other in houses) Require(other == home || Vector3.Distance(other.Middle, home.Middle) > 10f, $"seme {seed}: due case troppo vicine");
            Near(terrain.Height(home.Threshold(0.3f).X, home.Threshold(0.3f).Y), home.Middle.Y, 0.15f, $"seme {seed}: la porta non è a livello del terreno");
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
            if (seed == 1337 && home == houses[0] && first == DwellingPlan.Trial)
            {
                int triangles = StructureRenderer.Vertices(home.Pieces, StructureRenderer.Finish.Weathered, home.Middle.Y - 0.25f).Length / (13 * 3);
                Console.WriteLine($"        casa vicina: {triangles} triangoli");
                Require(triangles < 150_000, $"la casa vicina è di {triangles} triangoli");
            }
            }
        }
        Require(two > 0 && one > 0 && verandas > 0, "il gruppo di case non varia");
        Console.WriteLine($"        {two} case a due piani, {one} a uno, {verandas} con veranda");
    }
}
