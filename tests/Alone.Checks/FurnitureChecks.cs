using System.Numerics;
using Alone;
using Alone.Rendering;
using Alone.World;

static partial class Checks
{
    private static Movables MovablesOf(Tower tower, Structures architecture)
    {
        architecture.Add(tower.Pieces);
        architecture.Add(tower.Doors.Select(d => d.Stop));
        architecture.AddGuards(WorldScene.FurnitureBlocks(tower).Where(p => !p.Prop));
        var movables = new Movables(architecture, f => PropRenderer.Bounds(PropRenderer.FileOf(f.Model), f.At, f.Yaw, f.Size, f.ByLength));
        movables.Refresh([tower]);
        return movables;
    }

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

    // Moving the furniture: walked into, a chair slides on and stops at the wall, inside the room; a table takes what stands
    // on it along; held, a piece follows the view round the body; a new game puts all back; the moves are saved.
    public static void FurnitureMoves()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        var tower = Tower.PlaceNear(terrain, spawn + new Vector2(34f, 0f), spawn, (_, _) => false, TowerPlan.Bastion, 24f)!;
        terrain.SetSites([tower.Site]);
        var architecture = new Structures();
        var movables = MovablesOf(tower, architecture);
        var room = (tower.RoomBox.Min + tower.RoomBox.Max) / 2f;
        int chairAt = tower.Furniture.ToList().FindIndex(f => f.Model == "chair");
        Vector3 Chair() => tower.Furniture[chairAt].At;
        // Pushed toward the far wall.
        var box = PropRenderer.Bounds(PropRenderer.FileOf("chair"), Chair(), tower.Furniture[chairAt].Yaw, tower.Furniture[chairAt].Size);
        var start = Chair();
        var way3 = Vector3.Normalize((room - start) with { Y = 0f });
        var way = MathF.Abs(way3.X) > MathF.Abs(way3.Z) ? new Vector3(MathF.Sign(way3.X), 0f, 0f) : new Vector3(0f, 0f, MathF.Sign(way3.Z));
        var feet = start - way * (0.32f + Player.BodyRadius);
        for (int i = 0; i < 1200; i++)
        {
            var velocity = way * 2f;
            feet += velocity * (1f / 60f);
            architecture.ResolveCollision(ref feet, ref velocity, Player.BodyRadius, Player.Height, 0.55f);
            movables.Push(feet, way, Player.BodyRadius, 1f / 60f);
        }
        float went = Vector3.Dot(Chair() - start, way);
        Require(went > 1f, $"spinta, la sedia si sposta di {went:0.00} m soltanto");
        Require(tower.InRoom(new(Chair().X, Chair().Z)), $"la sedia spinta esce dalla stanza");
        Require(Chair().Y == start.Y, "la sedia spinta cambia altezza");
        // Not pushed from the side, nor with the feet on another floor.
        var there = Chair();
        movables.Push(there + new Vector3(0f, 3f, 0f) - way * 0.5f, way, Player.BodyRadius, 0.1f);
        Require(Chair() == there, "si spinge una sedia dal piano di sopra");
        // Held: the view turned a quarter, the piece goes a quarter round the body.
        int tableAt = tower.Furniture.ToList().FindIndex(f => f.Model == "table_medium");
        var table = tower.Furniture[tableAt];
        var riders = tower.Furniture.Select((f, i) => (f, i)).Where(p => p.f.Model.StartsWith("plate") || p.f.Model.StartsWith("bottle") || p.f.Model.StartsWith("candle_lit") && p.f.At.Y > table.At.Y + 0.3f).Where(p => Vector3.Distance(p.f.At, table.At) < 1f).ToList();
        Require(riders.Count >= 3, $"sul tavolo ci sono {riders.Count} oggetti");
        var inward = Vector3.Normalize((room - table.At) with { Y = 0f });
        var stand = table.At + inward * 1.5f;
        var eye = stand + new Vector3(0f, 1.1f, 0f);
        Require(movables.Grab(stand, eye, Vector3.Normalize(table.At + new Vector3(0f, 0.5f, 0f) - eye)), "il tavolo guardato non si prende");
        // Held, it goes to the point of the floor looked at, nearer, farther and aside, at one height.
        Vector2 Flat(Vector3 p) => new(p.X, p.Z);
        float Off() => Vector2.Distance(Flat(tower.Furniture[tableAt].At), Flat(stand));
        var toTable = Vector3.Normalize((table.At - stand) with { Y = 0f });
        var aside = new Vector3(-toTable.Z, 0f, toTable.X);
        void Hold(Vector3 point) { for (int i = 0; i < 120; i++) movables.Carry(stand, eye, Vector3.Normalize(point - eye), 1f / 60f); }
        float was = Off();
        Hold((stand + toTable * 0.2f) with { Y = table.At.Y });
        float nearer = Off();
        Require(nearer < was - 0.1f, $"guardando più in basso il tavolo non si avvicina (da {was:0.00} a {nearer:0.00} m)");
        Require(nearer > Player.BodyRadius, "il tavolo tenuto entra nel personaggio");
        Require(tower.Furniture[tableAt].At.Y == table.At.Y, "il tavolo tenuto si stacca dal pavimento");
        Hold((stand + toTable * 2.5f) with { Y = table.At.Y + 2f });
        Require(tower.Furniture[tableAt].At.Y == table.At.Y, "guardando in alto il tavolo si stacca dal pavimento");
        Require(Off() > nearer + 0.1f, $"guardando più in alto il tavolo non si allontana (da {nearer:0.00} a {Off():0.00} m)");
        var before = tower.Furniture[tableAt].At;
        Hold((stand + (toTable + aside) * 1.1f) with { Y = table.At.Y });
        Require(MathF.Abs(Vector3.Dot(tower.Furniture[tableAt].At - before, aside)) > 0.1f, "il tavolo tenuto non si sposta di lato");
        var moved = tower.Furniture[tableAt].At - table.At;
        foreach (var (f, i) in riders)
            Require(Vector3.Distance(tower.Furniture[i].At - f.At, moved) < 1e-3f, $"{f.Model} resta indietro quando il tavolo si sposta");
        movables.Release();
        Require(!movables.Holding, "il tavolo resta preso");
        // Saved, put back.
        var saved = tower.MovedFurniture().ToList();
        Require(saved.Count >= riders.Count + 2, $"{saved.Count} mobili da salvare");
        tower.Reset();
        Require(!tower.MovedFurniture().Any(), "una nuova partita lascia i mobili spostati");
        foreach (var (index, at) in saved) tower.PlaceFurniture(index, at);
        Require(tower.MovedFurniture().Count() == saved.Count && tower.Furniture[chairAt].At == there, "i mobili salvati non tornano dov'erano");
        var back = System.Text.Json.JsonSerializer.Deserialize<WorldSave>(System.Text.Json.JsonSerializer.Serialize(new WorldSave { Moved = [new MovedSave(-1, 3, 1f, 2f, 3f, "torre 1 2")] }))!;
        Require(back.Moved.Single() == new MovedSave(-1, 3, 1f, 2f, 3f, "torre 1 2"), "un mobile spostato non si rilegge dal salvataggio");
        Require(System.Text.Json.JsonSerializer.Deserialize<WorldSave>("{}")!.Moved.Count == 0, "un salvataggio vecchio non legge i mobili spostati");
        tower.Reset();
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
