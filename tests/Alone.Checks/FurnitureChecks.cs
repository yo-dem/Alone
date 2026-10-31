using System.Numerics;
using Alone;
using Alone.Rendering;
using Alone.World;

static partial class Checks
{
    // The tables' chairs (31 October 2026: "i tavoli dentro le stanze avessero al massimo 2 sedie ed entrambe devono sempre
    // essere messe in modo tale da rivolgersi verso il tavolo"): on every kind of tower, the chair's back (read off the model)
    // away from the table, its front toward it; no stool beside a whole table.
    public static void ChairsFaceTheirTable()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        int chairs = 0;
        foreach (var plan in TowerPlan.Models.Concat(Enumerable.Range(1, 40).Select(TowerPlan.Vary)))
        {
            var tower = Tower.PlaceNear(terrain, spawn + new Vector2(34f, 0f), spawn, (_, _) => false, plan, 24f)!;
            foreach (var table in tower.Furniture.Where(f => f.Model == "table_medium"))
            {
                bool Near(Building.Furnishing f) => MathF.Abs(f.At.Y - table.At.Y) < 0.2f && Vector3.Distance(f.At, table.At) < 2f;
                var near = tower.Furniture.Where(f => f.Model == "chair" && Near(f)).ToList();
                Require(near.Count is > 0 and <= 2, $"{plan.Name}: {near.Count} sedie al tavolo");
                Require(!tower.Furniture.Any(f => f.Model == "stool" && Near(f)), $"{plan.Name}: uno sgabello accanto al tavolo");
                foreach (var chair in near)
                {
                    var back = PropRenderer.HighPart(PropRenderer.FileOf(chair.Model), chair.At, chair.Yaw, chair.Size) - chair.At;
                    var front = Vector2.Normalize(new Vector2(-back.X, -back.Z));
                    var toTable = new Vector2(table.At.X - chair.At.X, table.At.Z - chair.At.Z);
                    // (Straight ahead of it, the table: side by side at one against the wall, each stands a little aside of its middle; the back is a little off the model's axis.)
                    float ahead = Vector2.Dot(front, toTable), aside = MathF.Abs(front.X * toTable.Y - front.Y * toTable.X);
                    Require(ahead > 0.5f && aside < 0.9f, $"{plan.Name}: una sedia non guarda il tavolo ({ahead:0.00} avanti, {aside:0.00} di lato)");
                    chairs++;
                }
            }
        }
        Console.WriteLine($"        {chairs} sedie tutte rivolte al tavolo");
    }

    // The rooms left walkable (31 October 2026: "Inseriamo i mobili in modo da non impedire il passaggio del personaggio"):
    // on every floor of every kind of tower one walks from the door to all the floor left free, by
    // passages WayFree wide; outside the ruins each piece stands square by a wall (or by its table).
    private const float WayFree = 0.6f;
    public static void FurnitureLeavesTheWayFree()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        int rooms = 0;
        foreach (var plan in TowerPlan.Models.Concat(Enumerable.Range(1, 60).Select(TowerPlan.Vary)))
        {
            var tower = Tower.PlaceNear(terrain, spawn + new Vector2(34f, 0f), spawn, (_, _) => false, plan, 24f)!;
            var walls = new Structures();
            walls.Add(tower.Pieces);
            if (!plan.Collapsed)
                foreach (var f in tower.Furniture)
                {
                    if (f.Model.StartsWith("banner") || f.Model.StartsWith("sword") || f.Model.StartsWith("candle") || f.Model.StartsWith("bottle") || f.Model.StartsWith("plate") || f.Model == "chair") continue;
                    var (a, b) = PropRenderer.Bounds(PropRenderer.FileOf(f.Model), f.At, f.Yaw, f.Size, f.ByLength);
                    var by = new Vector3(0.3f, 0f, 0.3f);
                    Require(walls.Overlaps((a - by) with { Y = a.Y + 0.05f }, b + by), $"{plan.Name} (seme {plan.Seed}): {f.Model} in mezzo alla stanza");
                    bool round = f.Model.StartsWith("barrel") || f.Model.StartsWith("keg");
                    float off = MathF.IEEERemainder(f.Yaw, MathF.PI / 2f);
                    Require(round || MathF.Abs(off) < 1e-3f, $"{plan.Name} (seme {plan.Seed}): {f.Model} storto");
                }
            var solid = new Structures();
            solid.Add(tower.Pieces);
            solid.AddGuards(tower.Guards);
            solid.AddGuards(WorldScene.FurnitureBlocks(tower));
            foreach (var door in tower.Doors.Where(d => !d.Prop))
                foreach (var f in tower.Furniture.Where(f => !f.Model.StartsWith("banner")))
                {
                    var (a, b) = PropRenderer.Bounds(PropRenderer.FileOf(f.Model), f.At, f.Yaw, f.Size, f.ByLength);
                    Vector3 lo = Vector3.Max(door.OpenBlock.A, a), hi = Vector3.Min(door.OpenBlock.B, b);
                    Require(!(hi.X > lo.X && hi.Y > lo.Y && hi.Z > lo.Z), $"{plan.Name} (seme {plan.Seed}): la porta aperta entra in {f.Model} a {f.At.Y - tower.Middle.Y:0.0} m");
                }
            foreach (var door in tower.Doors.Where(d => !d.Prop && tower.Indoors(d.Middle with { Y = MathF.Min(d.Middle.Y, tower.RoomBox.Max.Y - 1.5f) })))
            {
                float y = tower.Furniture.Select(f => f.At.Y).Where(h => h <= door.Middle.Y).DefaultIfEmpty(door.Middle.Y - 1f).Max();
                y = tower.Furniture.Where(f => MathF.Abs(f.At.Y - y) < 2.5f && !f.Model.StartsWith("banner") && !f.Model.StartsWith("sword")).Select(f => f.At.Y).DefaultIfEmpty(y).Min();
                const float Grain = 0.1f;
                var (low, high) = tower.RoomBox;
                bool Free(Vector2 p) => !solid.Overlaps(new Vector3(p.X - WayFree / 2f, y + 0.56f, p.Y - WayFree / 2f), new Vector3(p.X + WayFree / 2f, y + Player.Height, p.Y + WayFree / 2f));
                bool In(Vector2 p) => tower.Indoors(new Vector3(p.X, MathF.Min(y, high.Y - 1.5f), p.Y));
                int nx = (int)((high.X - low.X) / Grain) + 1, nz = (int)((high.Z - low.Z) / Grain) + 1;
                Vector2 Cell(int i, int j) => new(low.X + i * Grain, low.Z + j * Grain);
                var open = new HashSet<(int, int)>();
                for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++) if (In(Cell(i, j)) && Free(Cell(i, j))) open.Add((i, j));
                Require(open.Count > 0, $"{plan.Name}: stanza senza posto libero");
                var from = open.MinBy(c => Vector2.Distance(Cell(c.Item1, c.Item2), new(door.Middle.X, door.Middle.Z)));
                var seen = new HashSet<(int, int)> { from };
                var queue = new Queue<(int, int)>(seen);
                while (queue.Count > 0)
                {
                    var (i, j) = queue.Dequeue();
                    foreach (var next in (ReadOnlySpan<(int, int)>)[(i + 1, j), (i - 1, j), (i, j + 1), (i, j - 1)])
                        if (open.Contains(next) && seen.Add(next)) queue.Enqueue(next);
                }
                int cut = open.Count - seen.Count;
                Require(cut * Grain * Grain < 0.1f, $"{plan.Name} (seme {plan.Seed}): {cut * Grain * Grain:0.0} m² di stanza tagliati fuori dalla porta a {y - tower.Middle.Y:0.0} m");
                rooms++;
            }
        }
        Console.WriteLine($"        {rooms} stanze percorribili dalla porta");
    }

    // What hangs on a wall stands clear of it (31 October 2026, a banner half inside the stones): on its box no wall, on every
    // kind of tower; and drawn it bends as the walls do (PropRenderer.Hung).
    public static void HungThingsClearTheWalls()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        int hung = 0;
        float most = 0f;
        foreach (var plan in TowerPlan.Models.Concat(Enumerable.Range(1, 60).Select(TowerPlan.Vary)))
        {
            var tower = Tower.PlaceNear(terrain, spawn + new Vector2(34f, 0f), spawn, (_, _) => false, plan, 24f)!;
            var walls = new Structures();
            walls.Add(tower.Pieces);
            foreach (var f in tower.Furniture.Where(f => PropRenderer.Hung(PropRenderer.FileOf(f.Model))))
            {
                var (a, b) = PropRenderer.Bounds(PropRenderer.FileOf(f.Model), f.At, f.Yaw, f.Size, f.ByLength);
                var clear = new Vector3(0.03f, 0f, 0.03f);
                Require(!walls.Overlaps(a - clear, b + clear), $"{plan.Name} (seme {plan.Seed}): {f.Model} entra nel muro");
                most = MathF.Max(most, MathF.Min(b.X - a.X, b.Z - a.Z));
                hung++;
            }
        }
        Console.WriteLine($"        {hung} cose appese, tutte fuori dai muri (spessore massimo {most:0.00} m)");
    }

    // Jumping before a door the eyes stay out of the stones over the arch (31 October 2026: "riesco a vedere l'interno della
    // torre, come se penetrassi nel muro"); an arrow stuck in the door swings with it ("resta appesa nel nulla").
    public static void DoorKeepsEyesAndArrows()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        var tower = Tower.PlaceNear(terrain, spawn + new Vector2(34f, 0f), spawn, (_, _) => false, TowerPlan.Bastion, 24f)!;
        terrain.SetSites([tower.Site]);
        var walls = new Structures();
        walls.Add(tower.Pieces);
        walls.Add(tower.Doors.Where(d => !d.Prop).Select(d => d.Stop));
        var door = tower.Doors[0];
        var outward = Vector3.Normalize(new Vector3(door.Middle.X - tower.Middle.X, 0f, door.Middle.Z - tower.Middle.Z));
        // (Against the boards, on the outer side, the body's radius off them, at the top of the jump.)
        var shut = (door.Block.A + door.Block.B) / 2f;
        float boards = MathF.Abs(Vector3.Dot(door.Block.B - door.Block.A, outward)) / 2f;
        var feet = (shut + outward * (boards + Player.BodyRadius + 0.01f)) with { Y = tower.Middle.Y + 1.14f };
        const float Eyes = 1.5f;
        float top = feet.Y + Eyes + 0.15f;
        Require(walls.Inside(feet + new Vector3(0f, Eyes, 0f)), "la prova non mette gli occhi nel muro sopra la porta: non riproduce il difetto");
        float room = walls.Headroom(feet + new Vector3(0f, Player.Height, 0f), top, 0.2f);
        Require(room < top && !walls.Inside(new Vector3(feet.X, room - 0.15f, feet.Z)), $"gli occhi restano nel muro sopra la porta ({top:0.00} contro {room:0.00})");
        // Loosed at the door from outside, then the door opened.
        var solid = new Structures();
        solid.Add(tower.Pieces);
        solid.Add(tower.Doors.Where(d => !d.Prop).Select(d => d.Stop));
        var ground = new Ground(terrain, new Blocks(terrain), solid);
        using var trees = new TreeField(terrain, 1337);
        var arrows = new Arrows();
        var mark = shut + new Vector3(0.2f * outward.Z, 0f, -0.2f * outward.X);
        var from = mark + outward * 3f;
        arrows.Loose(from, Arrows.Aim(from, mark, 42f), 1f, 1f, aided: false);
        Building.Doorway? DoorAt(Vector3 at) => tower.Doors.FirstOrDefault(d => d.Holds(at, 0.2f));
        for (int i = 0; i < 30; i++) arrows.Update(0.02f, ground, trees, null, null, null, null, DoorAt);
        var seen = new List<ArrowView>();
        arrows.Collect(seen);
        Require(seen.Count == 1 && seen[0].Stuck, "la freccia non si pianta nella porta");
        var before = seen[0].Position;
        float hinge = Vector2.Distance(new(before.X, before.Z), new(door.Hinge.X, door.Hinge.Z));
        var stand = shut + outward * 1.5f;
        Require(tower.Toggle(stand, stand + new Vector3(0f, 1.1f, 0f), Vector3.Normalize(door.Middle - (stand + new Vector3(0f, 1.1f, 0f)))), "la porta non si apre");
        for (int i = 0; i < 60; i++) { tower.Update(0.02f, out _); arrows.Update(0.02f, ground, trees, null, null, null, null, DoorAt); }
        seen.Clear();
        arrows.Collect(seen);
        Require(door.Wide && Vector3.Distance(seen[0].Position, before) > 0.3f, $"la freccia resta dov'era, a {Vector3.Distance(seen[0].Position, before):0.00} m");
        Require(MathF.Abs(Vector2.Distance(new(seen[0].Position.X, seen[0].Position.Z), new(door.Hinge.X, door.Hinge.Z)) - hinge) < 0.01f, "la freccia si stacca dalla porta che gira");
        tower.Reset();
    }

    // Trees give wood again and furniture breaks (31 October 2026: "abbattere alberi per procurare legna... sedie, tavoli e
    // botti possano essere spaccati"): chips at every blow, the cubes on the ground, walked over into the bag; never through a wall.
    public static void TreesAndFurnitureGiveWood()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        var tower = Tower.PlaceNear(terrain, spawn + new Vector2(34f, 0f), spawn, (_, _) => false, TowerPlan.Bastion, 24f)!;
        terrain.SetSites([tower.Site]);
        var solid = new Structures();
        solid.Add(tower.Pieces);
        solid.Add(tower.Doors.Where(d => !d.Prop).Select(d => d.Stop));
        solid.AddGuards(WorldScene.FurnitureBlocks(tower));
        var ground = new Ground(terrain, new Blocks(terrain), solid);
        var blocks = new Blocks(terrain);
        var debris = new Debris();
        using var trees = new TreeField(terrain, 1337);
        var dropped = new Dropped();
        var gone = new List<int>();
        var smashing = new Smashing(solid, f => PropRenderer.Bounds(PropRenderer.FileOf(f.Model), f.At, f.Yaw, f.Size, f.ByLength), () => [tower]) { Gone = (_, pieces) => gone.AddRange(pieces) };
        var hands = new Interaction(terrain, blocks, debris, new Fruits(), trees, new Vitals()) { Furniture = smashing, Spilled = (item, n, at, high) => dropped.Spill(item, n, at, high) };
        Hands Aim(Vector3 eye, Vector3 at, double time) => new(eye with { Y = eye.Y - 1.5f }, true, time, eye, eye, eye, Vector3.Normalize(at - eye), -0.5f, Sighted: true);
        var room = (tower.RoomBox.Min + tower.RoomBox.Max) / 2f;
        // The table, with what stands on it.
        int table = tower.Furniture.ToList().FindIndex(f => f.Model == "table_medium");
        var top = tower.Furniture[table].At + new Vector3(0f, 0.6f, 0f);
        var eye = top + Vector3.Normalize((room - top) with { Y = 0f }) * 1.6f + new Vector3(0f, 0.8f, 0f);
        int blows = 0;
        while (!tower.IsBroken(table) && blows < 12) { Require(hands.Blow(Aim(eye, top, blows * 0.5), Weapon.Axe), "il colpo non arriva al tavolo"); blows++; }
        Require(tower.IsBroken(table) && blows == 4, $"il tavolo si rompe in {blows} colpi d'ascia");
        Require(gone.Count >= 4, $"col tavolo vanno via {gone.Count} pezzi: restano candela, piatto o bottiglia per aria");
        Require(!WorldScene.FurnitureBlocks(tower).Any(p => Vector3.Distance(((p.A + p.B) / 2f) with { Y = top.Y }, top) < 0.1f), "il tavolo rotto è ancora solido");
        var things = new Belongings();
        var feet = tower.Furniture[table].At;
        for (int i = 0; i < 120; i++) dropped.Update(1f / 60f, ground);
        Require(dropped.Count == 3 && dropped.Gather(feet, 3f, things) && things.Find(Item.Wood) >= 0 && things[things.Find(Item.Wood)].Count == 3, "dal tavolo non si raccolgono 3 di legno");
        // Not through the wall.
        int chair = tower.Furniture.ToList().FindIndex(f => f.Model == "chair");
        var seat = tower.Furniture[chair].At + new Vector3(0f, 0.3f, 0f);
        var outside = seat + (seat - room) with { Y = 0f } * 3f;
        Require(smashing.Aimed(outside, Vector3.Normalize(seat - outside), 30f) is null, "un mobile si colpisce attraverso il muro");
        // What is not wood-work stays.
        Require(Smashing.Worth("banner_red") is null && Smashing.Worth("bed_decorated") is null, "si rompe ciò che non doveva");
        // A tree gives its wood.
        var tree = TreeNear(trees, spawn);
        var yield = TreeModels.YieldOf(tree.Variant, tree.Scale)!.Value;
        var at = tree.Position + new Vector3(0f, 1.2f, 0f);
        var from = at + new Vector3(1f, 0.3f, 0f);
        int before = dropped.Count;
        for (int i = 0; i < 60 && dropped.Count == before; i++) hands.Blow(Aim(from, at, 10 + i * 0.5), Weapon.Axe);
        Require(dropped.Count > before, "l'albero abbattuto non lascia legna");
        Console.WriteLine($"        tavolo in {blows} colpi; {yield.Name}: {yield.Amount.Count} di legno");
    }

    private static TreeInstance TreeNear(TreeField trees, Vector2 at)
    {
        for (float r = 5f; r < 400f; r += 5f)
            for (float a = 0f; a < MathF.Tau; a += 0.1f)
            {
                var p = at + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
                var o = new Vector3(p.X, 0f, p.Y);
                trees.Update(o);
                if (trees.Pick(o + new Vector3(0f, 500f, 0f), -Vector3.UnitY, 1000f) is { } hit && TreeModels.YieldOf(hit.Tree.Variant, hit.Tree.Scale)?.Amount.Resource == Resource.Wood) return hit.Tree;
            }
        throw new InvalidOperationException("nessun albero per la prova");
    }

    // The pen's gate (31 October 2026): the action key near by opens it; shut it stops one, open one walks in.
    public static void PenGateOpens()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        var tower = Tower.PlaceNear(terrain, spawn + new Vector2(34f, 0f), spawn, (_, _) => false, TowerPlan.Bastion, 24f)!;
        terrain.SetSites([tower.Site]);
        var pen = tower.Pen!.Value;
        var middle = (pen.Min + pen.Max) / 2f;
        var away = Vector2.Normalize(middle - new Vector2(tower.Middle.X, tower.Middle.Z));
        var gate = tower.Doors.Last();
        Require(gate.Middle.Y - tower.Middle.Y < 1f && Vector2.Distance(new(gate.Middle.X, gate.Middle.Z), middle + away * 1.3f) < 0.8f, $"il cancelletto non sta nella staccionata esterna ({new Vector2(gate.Middle.X, gate.Middle.Z) - middle})");
        float Walk()
        {
            var architecture = new Structures();
            architecture.Add(tower.Pieces);
            architecture.Add(tower.Doors.Select(d => d.Stop));
            var ground = new Ground(terrain, new Blocks(terrain), architecture);
            var walker = new Vector3(gate.Middle.X + away.X * 3f, tower.Middle.Y, gate.Middle.Z + away.Y * 3f);
            for (float t = 0f; t < 2.2f; t += 0.02f)
            {
                var velocity = new Vector3(-away.X, 0f, -away.Y) * 2f;
                walker += velocity * 0.02f;
                walker.Y = ground.Height(walker.X, walker.Z, walker.Y + 0.5f);
                architecture.ResolveCollision(ref walker, ref velocity, Player.BodyRadius, Player.Height, 0.55f);
            }
            return Vector2.Dot(new Vector2(walker.X, walker.Z) - new Vector2(gate.Middle.X, gate.Middle.Z), away); // (past it if negative)
        }
        Require(Walk() > 0.1f, "il cancelletto chiuso non ferma");
        var feet = new Vector3(gate.Middle.X + away.X * 1.5f, tower.Middle.Y, gate.Middle.Z + away.Y * 1.5f);
        var eye = feet + new Vector3(0f, 1.1f, 0f);
        Require(!tower.Toggle(feet + new Vector3(away.X, 0f, away.Y) * 3f, eye, Vector3.Normalize(gate.Middle - eye)), "il cancelletto si apre da lontano");
        Require(tower.Toggle(feet, eye, Vector3.Normalize(gate.Middle - eye)) && gate.Open, "il tasto azione non apre il cancelletto");
        for (int i = 0; i < 40; i++) tower.Update(0.02f, out _);
        Require(gate.Wide, "il cancelletto non si spalanca");
        Require(Walk() < -0.3f, "dal cancelletto aperto non si entra");
        Vector2 leaf = (new Vector2(gate.OpenBlock.A.X + gate.OpenBlock.B.X, gate.OpenBlock.A.Z + gate.OpenBlock.B.Z) / 2f) - new Vector2(gate.Middle.X, gate.Middle.Z);
        Require(Vector2.Dot(leaf, away) > 0.2f, "il cancelletto si apre verso i maialini");
        tower.Reset();
    }

    // The animals keep out of the buildings (31 October 2026: "non avessero la possibilità di salire le scale o di entrare
    // negli ambienti della torre. Nemmeno le farfalline"): a herd driven at the tower from behind, and butterflies about it.
    public static void AnimalsKeepOutOfBuildings()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        var finder = new Pigs(terrain, new Ground(terrain, new Blocks(terrain), new Structures()), 1337, Pigs.Rabbit);
        Vector2? home = null;
        for (int z = -4; z <= 4 && home is null; z++)
        for (int x = -4; x <= 4 && home is null; x++)
            if (finder.HerdAt((int)MathF.Floor(spawn.X / Pigs.Cell) + x, (int)MathF.Floor(spawn.Y / Pigs.Cell) + z, out var h, out _)) home = h;
        Require(home is not null, "nessun branco per la prova");
        var tower = Tower.PlaceNear(terrain, home!.Value + new Vector2(9f, 0f), home.Value, (_, _) => false, TowerPlan.Bastion, 24f)!;
        terrain.SetSites([tower.Site]);
        var architecture = new Structures();
        architecture.Add(tower.Pieces);
        var ground = new Ground(terrain, new Blocks(terrain), architecture);
        var centre = new Vector2(tower.Middle.X, tower.Middle.Z);
        int Entered(bool kept, out int seen)
        {
            var herd = new Pigs(terrain, ground, 1337, Pigs.Rabbit with { HerdChance = 1f });
            if (kept) herd.KeptOut = p => tower.Covers(p.X, p.Y);
            int inside = 0;
            seen = 0;
            for (int i = 0; i < 6000; i++)
            {
                // (The player keeps behind the nearest animal, on the far side from the tower, and drives it on.)
                var at = herd.All.Count == 0 ? centre + new Vector2(12f, 0f) : herd.All.Select(p => new Vector2(p.Position.X, p.Position.Z)).MinBy(p => Vector2.Distance(p, centre));
                var off = at - centre;
                var behind = at + (off.Length() > 0.01f ? Vector2.Normalize(off) : Vector2.UnitX) * 1.6f;
                herd.Update(new Vector3(behind.X, tower.Middle.Y, behind.Y), 1f / 20f);
                foreach (var p in herd.All)
                {
                    seen = Math.Max(seen, 1);
                    if (tower.Covers(p.Position.X, p.Position.Z)) inside++;
                }
            }
            return inside;
        }
        int without = Entered(false, out _), with = Entered(true, out int any);
        Require(any > 0, "nessun animale vicino alla torre per la prova");
        Require(with == 0, $"animali dentro o sulle scale della torre: {with} fotogrammi");
        var creatures = new Creatures(terrain) { Indoors = p => tower.Covers(p.X, p.Z) };
        var noon = new DayCycle { TimeOfDay = 0.5f }.Sample();
        int flying = 0;
        for (int i = 0; i < 7200; i++)
        {
            float a = i * 0.002f;
            creatures.Update(new Vector3(centre.X + 5f * MathF.Cos(a), tower.Middle.Y + 1f, centre.Y + 5f * MathF.Sin(a)), noon, 1f / 30f);
            foreach (var b in creatures.Of(CreatureKind.Butterfly))
            {
                if (!b.Active) continue;
                flying++;
                Require(!tower.Covers(b.Position.X, b.Position.Z), "una farfalla dentro la torre");
            }
        }
        Require(flying > 1000, $"poche farfalle per la prova ({flying})");
        Console.WriteLine($"        senza la regola {without} fotogrammi di animali sulla torre, con la regola 0");
    }
}
