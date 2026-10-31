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
        // Held, the mouse moves it straight back and aside, at one height, and it stays clear of the body.
        var toTable = Vector3.Normalize((table.At - stand) with { Y = 0f });
        void Run() { for (int i = 0; i < 60; i++) movables.Carry(stand, Player.BodyRadius, 1f / 60f); }
        movables.Drag(new Vector2(0f, 40f)); // (down the screen: 0.2 m toward the body)
        Run();
        var drawn = tower.Furniture[tableAt].At - table.At;
        Require(Vector3.Dot(drawn, -toTable) > 0.15f, $"il mouse in basso non avvicina il tavolo ({Vector3.Dot(drawn, -toTable):0.00} m)");
        Require(MathF.Abs(drawn.Y) < 1e-4f, "il tavolo tenuto si stacca dal pavimento");
        Require(MathF.Abs(Vector3.Dot(drawn, new Vector3(-toTable.Z, 0f, toTable.X))) < 0.01f, $"il tavolo tenuto non va dritto ({drawn})");
        movables.Drag(new Vector2(0f, 2000f));
        Run();
        var body = new Vector2(stand.X, stand.Z);
        var solidTable = WorldScene.FurnitureBlocks(tower).First(p => Vector3.Distance(((p.A + p.B) / 2f) with { Y = tower.Furniture[tableAt].At.Y }, tower.Furniture[tableAt].At) < 0.1f);
        Require(Vector2.Distance(Vector2.Clamp(body, new(solidTable.A.X, solidTable.A.Z), new(solidTable.B.X, solidTable.B.Z)), body) >= Player.BodyRadius, "il tavolo tenuto entra nel personaggio");
        var moved = tower.Furniture[tableAt].At - table.At;
        foreach (var (f, i) in riders)
            Require(Vector3.Distance(tower.Furniture[i].At - f.At, moved) < 1e-3f, $"{f.Model} resta indietro quando il tavolo si sposta");
        movables.Release();
        Require(!movables.Holding, "il tavolo resta preso");
        // A chair in the open goes in a straight line aside, not round the body.
        var freeAt = Chair();
        var chairStand = (room with { Y = freeAt.Y }) + Vector3.Normalize((room - freeAt) with { Y = 0f }) * 0.3f;
        var chairEye = chairStand + new Vector3(0f, 1.2f, 0f);
        Require(movables.Grab(chairStand, chairEye, Vector3.Normalize(freeAt + new Vector3(0f, 0.4f, 0f) - chairEye)), "la sedia guardata non si prende");
        var ahead = Vector3.Normalize((freeAt - chairStand) with { Y = 0f });
        var side = new Vector3(-ahead.Z, 0f, ahead.X);
        // (First off the wall it was pushed to: against one it slides along the wall, as it should.)
        for (int i = 0; i < 40; i++) { movables.Drag(new Vector2(0f, 2f)); movables.Carry(chairStand, Player.BodyRadius, 1f / 60f); }
        foreach (float way2 in (ReadOnlySpan<float>)[1f, -2f])
        {
            var from = Chair();
            for (int i = 0; i < 30; i++) { movables.Drag(new Vector2(way2 * 2f, 0f)); movables.Carry(chairStand, Player.BodyRadius, 1f / 60f); }
            var off = Chair() - from;
            Require(MathF.Abs(Vector3.Dot(off, ahead)) < 0.02f, $"la sedia tenuta segue un arco ({Vector3.Dot(off, ahead):0.00} m avanti su {Vector3.Dot(off, side):0.00} di lato)");
        }
        Require(Vector3.Distance(Chair(), freeAt) > 0.1f, "la sedia tenuta non si sposta di lato");
        movables.Release();
        there = Chair();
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

    // Everything that stands on a floor is taken with the cross on it, from close by, looking down at it, and moves from
    // there; nothing through a wall (31 October 2026: "devo poter cliccare precisamente l'oggetto che è anche sotto di me...
    // devo poter spostare tutto, anche le botti, sgabelli, sedie").
    public static void AllFurnitureIsTaken()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        int taken = 0, moved = 0;
        var shut = new List<string>();
        var models = new HashSet<string>();
        foreach (var plan in TowerPlan.Models.Concat(Enumerable.Range(1, 12).Select(TowerPlan.Vary)))
        {
            var tower = Tower.PlaceNear(terrain, spawn + new Vector2(34f, 0f), spawn, (_, _) => false, plan, 24f)!;
            var architecture = new Structures();
            var movables = MovablesOf(tower, architecture);
            for (int i = 0; i < tower.Furniture.Count; i++)
            {
                var f = tower.Furniture[i];
                if (!Movables.Moves(f.Model)) continue;
                var (min, max) = PropRenderer.Bounds(PropRenderer.FileOf(f.Model), f.At, f.Yaw, f.Size, f.ByLength);
                float half = MathF.Max(max.X - min.X, max.Z - min.Z) / 2f;
                var top = ((min + max) / 2f) with { Y = max.Y - 0.05f };
                // (Standing right beside it, on whichever side is free, the eyes over the feet, looking down at its top.)
                bool held = false;
                Vector3 feet = default;
                for (int side = 0; side < 16 && !held; side++)
                {
                    float a = side * MathF.PI / 4f;
                    feet = f.At + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * (half + Player.BodyRadius + (side < 8 ? 0.02f : 1f));
                    var eye = feet + new Vector3(0f, 1.5f, 0f);
                    if (architecture.Inside(feet + new Vector3(0f, 0.5f, 0f)) || !tower.InRoom(new(feet.X, feet.Z), 0f)) continue;
                    held = movables.Grab(feet, eye, Vector3.Normalize(top - eye)) && Vector2.Distance(new(movables.HeldAt!.Value.X, movables.HeldAt.Value.Z), new((min.X + max.X) / 2f, (min.Z + max.Z) / 2f)) < 0.05f;
                    if (!held) movables.Release();
                }
                Require(held, $"{plan.Name}: {f.Model} non si prende da nessun lato");
                models.Add(f.Model);
                var start = tower.Furniture[i].At;
                float most = 0f;
                // (Close by the body may be all the way free, as a barrel in a corner: then a step back, from a side where it is in view.)
                var middle = new Vector2((min.X + max.X) / 2f, (min.Z + max.Z) / 2f);
                for (int side = 0; side < 16 && most < 0.05f; side++)
                {
                    float a = side * MathF.PI / 8f, off = half + Player.BodyRadius + (side < 8 ? 0.02f : 1f);
                    var from = f.At + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * off;
                    var eye = from + new Vector3(0f, 1.5f, 0f);
                    movables.Release();
                    if (architecture.Inside(from + new Vector3(0f, 0.5f, 0f)) || !tower.InRoom(new(from.X, from.Z), 0f)) continue;
                    if (!movables.Grab(from, eye, Vector3.Normalize(top - eye)) || Vector2.Distance(new(movables.HeldAt!.Value.X, movables.HeldAt.Value.Z), middle) > 0.05f) continue;
                    foreach (var drag in (ReadOnlySpan<Vector2>)[new(0f, -100f), new(0f, 100f), new(100f, 0f), new(-100f, 0f)])
                    {
                        movables.Drag(drag);
                        for (int k = 0; k < 30; k++) movables.Carry(from, Player.BodyRadius, 1f / 60f);
                        most = MathF.Max(most, Vector3.Distance(tower.Furniture[i].At, start));
                    }
                }
                // (A barrel in the corner behind others waits for those to be moved first.)
                if (most > 0.05f) moved++; else shut.Add(f.Model);
                movables.Release();
                tower.Reset();
                movables.Refresh([tower]);
                taken++;
            }
            // From outside, through the front wall, at the piece behind it.
            var outside = tower.InWorldAt(new Vector3(1.2f, 0f, -0.9f));
            var inside = tower.Furniture.Where(f => Movables.Moves(f.Model) && f.At.Y - tower.Middle.Y < 0.5f).MinBy(f => Vector3.Distance(f.At, outside));
            var beyond = outside + new Vector3(0f, 1.2f, 0f);
            Require(!movables.Grab(outside, beyond, Vector3.Normalize(inside.At + new Vector3(0f, 0.3f, 0f) - beyond)), $"{plan.Name}: un mobile si prende attraverso il muro");
        }
        Require(moved >= taken * 0.85f, $"si spostano {moved} mobili su {taken}: {string.Join(", ", shut.GroupBy(m => m).Select(g => $"{g.Key} {g.Count()}"))}");
        Console.WriteLine($"        {taken} mobili di {models.Count} modelli presi guardandoli, {moved} spostati subito (gli altri dietro ai vicini: {string.Join(", ", shut.GroupBy(m => m).Select(g => $"{g.Key} {g.Count()}"))})");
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
