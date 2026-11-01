using System.Numerics;
using Alone;
using Alone.Rendering;
using Alone.World;

static partial class Checks
{
    // The tower near the start (26 October 2026): from the seed, on dry levelled ground, its door
    // turned to the start; the right button opens it only near and aimed at it; shut it stops one in
    // the doorway, open one walks in and stands on the cobbles.
    // Towers varied from seeds (29 October 2026): each from one of the saved models, the same from the same seed, the
    // floors within bounds, every model met; built near the start, each its own stones (not the Bastion's), under the
    // far mesh's budget.
    // The towers of the world (29 October 2026): the squares about the start, worked out from several threads at once and
    // again from scratch, give the same towers; none within TowerField.StartKeep of the start; far apart (a couple of
    // minutes at a run between neighbours); each by a path and not on it; the land levelled under it once the field
    // gives the terrain its sites; every model met.
    public static void TowersOfTheWorld()
    {
        var terrain = new TerrainField(1337);
        var start = WorldScene.FindSpawn(terrain);
        var ancient = new AncientWorld(terrain, start, 1337);
        terrain.Antiquities = ancient;
        var paths = new Footpaths(ancient.FirstTrail, ancient);
        TowerField Field() => new(terrain, ancient, (x, z) => paths.TrailBare(x, z) > 0f || ancient.Covers(x, z), paths.TrailBare, 1337, start);
        var field = Field();
        int c0x = (int)MathF.Floor(start.X / TowerField.Cell), c0z = (int)MathF.Floor(start.Y / TowerField.Cell);
        var cells = new List<(int X, int Z)>();
        for (int dz = -3; dz <= 3; dz++) for (int dx = -3; dx <= 3; dx++) cells.Add((c0x + dx, c0z + dz));
        Parallel.ForEach(cells, c => field.At(c.X, c.Z)); // (as the grass, trees and terrain ask, from their threads)
        var towers = cells.Select(c => field.At(c.X, c.Z)).OfType<Tower>().ToList();
        var again = Field();
        foreach (var c in cells)
        {
            var (a, b) = (field.At(c.X, c.Z), again.At(c.X, c.Z));
            Require(a?.Middle == b?.Middle && a?.Plan == b?.Plan && a?.Quarter == b?.Quarter, $"il quadrato {c} non dà la stessa torre");
        }
        Require(towers.Count >= 15, $"solo {towers.Count} torri in {cells.Count} quadrati");
        Vector2 Flat(Tower t) => new(t.Middle.X, t.Middle.Z);
        float nearest = towers.Min(t => towers.Where(o => o != t).Min(o => Vector2.Distance(Flat(t), Flat(o))));
        float mean = towers.Average(t => towers.Where(o => o != t).Min(o => Vector2.Distance(Flat(t), Flat(o))));
        Require(nearest > 2f * TowerField.Margin && mean is > 450f and < 950f, $"torri vicine fino a {nearest:0} m, in media {mean:0} m");
        Require(towers.All(t => Vector2.Distance(Flat(t), start) >= TowerField.StartKeep), "una torre accanto alla partenza");
        foreach (var t in towers)
        {
            var near = new List<Trail>();
            ancient.TrailsNear(Flat(t), 60f, near);
            float onPath = paths.TrailBare(t.Middle.X, t.Middle.Z), fromPath = near.SelectMany(r => r.Points).Select(p => Vector2.Distance(p, Flat(t))).DefaultIfEmpty(float.PositiveInfinity).Min();
            Require(onPath == 0f && fromPath is > 12f and < 30f, $"la torre a {Flat(t)} è a {fromPath:0.0} m dal sentiero (sul sentiero {onPath:0.00})");
        }
        terrain.MoreSites = field.SitesAt;
        foreach (var t in towers)
            Near(terrain.Height(t.Middle.X + 2f, t.Middle.Z - 1f), t.Middle.Y, 0.01f, $"il terreno non è spianato sotto la torre a {Flat(t)}");
        Require(towers.Select(t => t.Plan.Name).Distinct().Count() == TowerPlan.Models.Length, "le torri del mondo non vengono da tutti i modelli");
        terrain.MoreSites = null;
        var first = towers.MinBy(t => Vector2.Distance(Flat(t), start))!;
        Console.WriteLine($"        la più vicina alla partenza: {first.Plan.Name} a {first.Middle.X:0}, {first.Middle.Z:0} ({Vector2.Distance(Flat(first), start):0} m)");
        Console.WriteLine($"        {towers.Count} torri in {cells.Count} quadrati di {TowerField.Cell} m; fra vicine almeno {nearest:0} m, in media {mean:0} m; {string.Join(", ", towers.GroupBy(t => t.Plan.Name).Select(g => $"{g.Key} {g.Count()}"))}");
    }

    public static void TowerVariants()
    {
        var met = new HashSet<string>();
        for (int seed = 1; seed <= 200; seed++)
        {
            var plan = TowerPlan.Vary(seed);
            Require(plan == TowerPlan.Vary(seed), $"seme {seed}: la variante non è la stessa dallo stesso seme");
            Require(plan.Seed != 0 && plan.FloorTop is >= 4.8f and <= 5.8f && plan.Upper is >= 4.0f and <= 12.0f && plan.Ruin is >= 0f and <= 0.95f
                && plan.Floors >= 1 && plan.Floors <= 3 && plan.Upper / plan.Floors >= 3.6f
                && (!plan.Balcony || plan.Hoarding), $"seme {seed}: variante fuori dai limiti ({plan})");
            met.Add(plan.Name);
        }
        Require(met.SetEquals(TowerPlan.Models.Select(m => m.Name)), $"le varianti non vengono da tutti i modelli: {string.Join(", ", met)}");
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        var bastion = Tower.PlaceNear(terrain, spawn + new Vector2(34f, 0f), spawn, (_, _) => false, TowerPlan.Bastion, 24f)!;
        int most = 0;
        for (int seed = 1; seed <= 6; seed++)
        {
            var tower = Tower.PlaceNear(terrain, spawn + new Vector2(34f, 0f), spawn, (_, _) => false, TowerPlan.Vary(seed), 24f);
            Require(tower is not null, $"seme {seed}: la variante non trova posto dove sta il Bastione");
            Require(tower!.Pieces.Count != bastion.Pieces.Count || !tower.Pieces.SequenceEqual(bastion.Pieces), $"seme {seed}: la variante ha le pietre del Bastione");
            most = Math.Max(most, StructureRenderer.Vertices(tower.Pieces, StructureRenderer.Finish.WeatheredFar, tower.Middle.Y - 0.25f).Length / (13 * 3));
        }
        Require(most < 30_000, $"una variante da lontano è di {most} triangoli");
        // Every variant furnished (30 October 2026: "devono... contenere sempre almeno gli arredamenti base, anche se disposti
        // diversamente"; KayKit's furniture since 29 October 2026, "usa questi, riempi le stanze"): the wardrobe's store, a
        // bed, a table, chairs (but in a ruin), the rug and the pictures; every model there; every piece in the room, none
        // through another; and the rooms set out in more than one way.
        var layouts = new HashSet<string>();
        for (int seed = 1; seed <= 24; seed++)
        {
            var plan = TowerPlan.Vary(seed);
            var tower = Tower.PlaceNear(terrain, spawn + new Vector2(34f, 0f), spawn, (_, _) => false, plan, 24f)!;
            var cloth = tower.Pieces.Where(p => p.Prop && p.Kind == PieceKind.Box && p.Side.Stone is Stone.Wool or Stone.Canvas).ToList();
            var things = tower.Furniture;
            int Count(string model) => things.Count(f => f.Model.StartsWith(model));
            Require(tower.Stores.Count == 1 && Count("bed") >= 1 && Count("table") >= 1 && (plan.Collapsed || Count("chair") >= 2)
                && cloth.Count(p => p.Side.Stone == Stone.Canvas) >= (plan.Collapsed ? 1 : 3) && (plan.Collapsed || cloth.Count(p => p.Side.Stone == Stone.Wool) >= 2)
                && tower.Lamps.Count == 1 + plan.Floors, $"seme {seed}: la torre ({plan.Name}) non ha l'arredo di base (almeno il letto e una lanterna per piano): letti {Count("bed")}, tavoli {Count("table")}, sedie {Count("chair")}, quadri {cloth.Count(p => p.Side.Stone == Stone.Canvas)}, tappeto {cloth.Count(p => p.Side.Stone == Stone.Wool)}");
            foreach (var f in things)
            {
                Require(File.Exists(PropRenderer.FileOf(f.Model)), $"manca il modello {f.Model}");
                Require(tower.Indoors(f.At with { Y = MathF.Min(f.At.Y, tower.RoomBox.Max.Y - 1.5f) }), $"seme {seed}: {f.Model} fuori dalla stanza a {f.At}");
            }
            var blocks = WorldScene.FurnitureBlocks(tower).ToList();
            for (int i = 0; i < blocks.Count; i++)
            for (int j = i + 1; j < blocks.Count; j++)
            {
                Vector3 lo = Vector3.Max(blocks[i].A, blocks[j].A), hi = Vector3.Min(blocks[i].B, blocks[j].B);
                Require(!(hi.X - lo.X > 0.02f && hi.Y - lo.Y > 0.02f && hi.Z - lo.Z > 0.02f), $"seme {seed} ({plan.Name}): due mobili uno dentro l'altro a {(lo + hi) / 2f - tower.Middle}");
            }
            var bed = things.First(f => f.Model.StartsWith("bed"));
            var table = things.First(f => f.Model.StartsWith("table"));
            layouts.Add($"{MathF.Round(tower.InWorldAt(Vector3.Zero).X - bed.At.X)} {MathF.Round(tower.InWorldAt(Vector3.Zero).Z - bed.At.Z)} {MathF.Round(table.At.X - bed.At.X)}");
        }
        Require(layouts.Count >= 6, $"le stanze sono disposte in {layouts.Count} modi soltanto");
        Console.WriteLine($"        modelli {string.Join(", ", met)}; da lontano al massimo {most} triangoli");
    }

    public static void TowerNearTheStart()
    {
        // (And a variant, 29 October 2026: lower, taller above, drawn the other way round, without balcony or lean-to, its
        // parapet fallen more, its stones its own: the same walks.)
        // (And, since 30 October 2026, a narrow one and a wide one, their rooms furnished their own way.)
        var variant = new TowerPlan("Prova", Seed: 77, FloorTop: 4.9f, Upper: 6.8f, Flipped: true, Balcony: false, LeanTo: false, Ruin: 0.6f);
        var narrow = TowerPlan.Lookout with { Seed = 5, Half = 2.9f };
        var wide = TowerPlan.Garrison with { Seed = 9, Half = 3.9f, Flipped = true };
        foreach (var (seed, plan) in new (int, TowerPlan)[] { (1337, TowerPlan.Bastion), (42, TowerPlan.Bastion), (2026, TowerPlan.Bastion), (1337, variant), (42, narrow), (2026, wide) })
        {
            var terrain = new TerrainField(seed);
            var spawn = WorldScene.FindSpawn(terrain);
            var ancient = new AncientWorld(terrain, spawn, seed);
            terrain.Antiquities = ancient;
            var paths = new Footpaths(ancient.FirstTrail, ancient);
            bool Taken(float x, float z) => paths.Bare(x, z) > 0f || ancient.Covers(x, z);
            var tower = Tower.Place(terrain, spawn, Taken, seed, plan);
            Require(tower is not null, $"seme {seed}: nessun posto per la torre");
            var again = Tower.Place(terrain, spawn, Taken, seed, plan)!;
            Require(tower!.Middle == again.Middle && tower.Pieces.SequenceEqual(again.Pieces), $"seme {seed}: la torre non è la stessa dallo stesso seme");
            float far = Vector2.Distance(new(tower.Middle.X, tower.Middle.Z), spawn);
            Require(far is > 20f and < 45f, $"seme {seed}: la torre è a {far:0} m dalla partenza");
            terrain.SetSites([tower.Site]);
            Near(terrain.Height(tower.Middle.X, tower.Middle.Z), tower.Middle.Y, 0.01f, $"seme {seed}: il terreno non è spianato sotto la torre");
            // The door looks toward the start.
            var outward = Vector3.Normalize(tower.DoorMiddle - tower.Middle) with { Y = 0f };
            var toStart = new Vector3(spawn.X - tower.DoorMiddle.X, 0f, spawn.Y - tower.DoorMiddle.Z);
            Require(Vector3.Dot(Vector3.Normalize(outward), Vector3.Normalize(toStart)) > 0.6f, $"seme {seed}: la porta non guarda la partenza");

            var architecture = new Structures();
            void Rebuild() { architecture.Clear(); architecture.Add(tower.Pieces); architecture.Add(tower.Doors.Select(d => d.Stop)); architecture.AddGuards(tower.Guards); }
            Rebuild();
            var ground = new Ground(terrain, new Blocks(terrain), architecture);
            var ahead = Vector3.Normalize(new Vector3(outward.X, 0f, outward.Z));
            var before = tower.DoorMiddle with { Y = tower.Middle.Y } + ahead * 1.8f;
            Vector3 Eye(Vector3 feet) => feet + new Vector3(0f, 1.1f, 0f);
            // Far off, or looking away, the button does nothing.
            Require(!tower.Toggle(before + ahead * 4f, Eye(before + ahead * 4f), -ahead), $"seme {seed}: la porta si apre da lontano");
            Require(!tower.Toggle(before, Eye(before), ahead), $"seme {seed}: la porta si apre senza guardarla");
            // Shut, walking in is stopped at the doorway.
            Vector3 Walk(Vector3 feet, float seconds)
            {
                var velocity = -ahead * 2f;
                for (float t = 0f; t < seconds; t += 0.02f)
                {
                    feet += velocity * 0.02f;
                    feet.Y = ground.Height(feet.X, feet.Z, feet.Y + 0.5f);
                    architecture.ResolveCollision(ref feet, ref velocity, Player.BodyRadius, Player.Height, 0.55f);
                }
                return feet;
            }
            var stopped = Walk(before, 3f);
            Require(Vector3.Dot(stopped - tower.DoorMiddle, ahead) > 0.05f, $"seme {seed}: la porta chiusa non ferma");
            Require(tower.Toggle(before, Eye(before), Vector3.Normalize(tower.DoorMiddle - Eye(before))), $"seme {seed}: la porta non si apre col tasto azione");
            for (int i = 0; i < 60; i++) if (tower.Update(0.02f, out bool changed) && changed) Rebuild();
            Require(tower.Swing == 1f && !tower.DoorShut, $"seme {seed}: la porta non finisce di aprirsi");
            var inside = Walk(before, 1.7f);
            Require(Vector3.Dot(inside - tower.DoorMiddle, ahead) < -1.2f, $"seme {seed}: dalla porta aperta non si entra");
            Near(inside.Y, tower.Middle.Y + 0.1f, 0.05f, $"seme {seed}: dentro non si sta sul pavimento di assi");
            // Wide open, the door's leaf in the room stops one (one walked through it: 28 October 2026).
            var leaf = (tower.DoorOpenBlock.A + tower.DoorOpenBlock.B) / 2f;
            Require(architecture.Inside(leaf) && !architecture.Inside(tower.DoorMiddle), $"seme {seed}: la porta aperta si attraversa, o chiude ancora il passaggio");
            // A lamp on a shelf on each floor, lit: the action key lights one or puts it out from near by on its floor, looking at it.
            Require(tower.Lamps.Count == 1 + plan.Floors, $"seme {seed}: {tower.Lamps.Count} lanterne invece di una per piano");
            float[] floors = [0.1f, tower.FloorTop];
            for (int i = 0; i < 2; i++)
            {
                var lamp = tower.Lamps[i];
                Require(tower.Indoors(lamp with { Y = tower.Middle.Y + floors[i] }) && lamp.Y > tower.Middle.Y + floors[i] + 0.8f && tower.LampLit(i), $"seme {seed}: la lanterna {i} non è sulla mensola, o è spenta all'inizio");
                var byLamp = lamp with { Y = tower.Middle.Y + floors[i] } + Vector3.Normalize(tower.Middle - lamp with { Y = tower.Middle.Y }) * 1.4f;
                var atLamp = Vector3.Normalize(lamp + new Vector3(0f, Building.LampMiddle, 0f) - Eye(byLamp));
                Require(!tower.ToggleLamp(byLamp, Eye(byLamp), -atLamp) && tower.LampLit(i), $"seme {seed}: la lanterna {i} si spegne senza guardarla");
                var below = byLamp with { Y = tower.Middle.Y + floors[1 - i] };
                Require(!tower.ToggleLamp(below, Eye(below), Vector3.Normalize(lamp - Eye(below))), $"seme {seed}: la lanterna {i} si spegne dall'altro piano");
                Require(tower.ToggleLamp(byLamp, Eye(byLamp), atLamp) && !tower.LampLit(i) && tower.LampLit(1 - i), $"seme {seed}: la lanterna {i} non si spegne col tasto azione");
                Require(tower.ToggleLamp(byLamp, Eye(byLamp), atLamp) && tower.LampLit(i), $"seme {seed}: la lanterna {i} non si riaccende");
            }
            Require(!tower.ToggleLamp(before, Eye(before), Vector3.Normalize(tower.Lamps[0] - Eye(before))), $"seme {seed}: la lanterna si spegne da fuori");
            // The stair, outside, out from the left face (along the back until 29 October 2026): from the ground up to the landing,
            // through the doorway, onto the floor above, with room for the head all the way. In the building's frame: left is −x, the back +z.
            Vector3 Frame(float x, float z) => tower.InWorldAt(new Vector3(x, 0f, z));
            float onStair = tower.StairMidX; // (the middle of the stair across, out from the left face; it runs along z)
            var climber = Frame(onStair, tower.StairFootZ - 0.8f) with { Y = tower.Middle.Y };
            climber.Y = ground.Height(climber.X, climber.Z, climber.Y + 0.5f);
            void Climb(Vector3 goal)
            {
                for (int step = 0; step < 600; step++)
                {
                    var way = new Vector3(goal.X - climber.X, 0f, goal.Z - climber.Z);
                    if (way.Length() < 0.05f) break;
                    var velocity = Vector3.Normalize(way) * MathF.Min(1f, way.Length() / 0.02f);
                    climber += velocity * 0.02f;
                    climber.Y = ground.Height(climber.X, climber.Z, climber.Y + 0.5f);
                    architecture.ResolveCollision(ref climber, ref velocity, Player.BodyRadius, Player.Height, 0.55f);
                    Require(!architecture.Overlaps(climber + new Vector3(-0.15f, 0.6f, -0.15f), climber + new Vector3(0.15f, 1.3f, 0.15f)), $"seme {seed}: sulla scala si batte la testa a {climber.Y - tower.Middle.Y:0.00} m");
                }
            }
            var landing = Frame(onStair, tower.UpDoorZ);
            Climb(landing);
            Require(new Vector2(landing.X - climber.X, landing.Z - climber.Z).Length() < 0.1f, $"seme {seed}: sulla scala ci si ferma a {climber.Y - tower.Middle.Y:0.00} m");
            Near(climber.Y, tower.Middle.Y + tower.FloorTop, 0.05f, $"seme {seed}: la scala non porta al pianerottolo");
            // The door up there (28 October 2026): shut, it stops one; the action key from the landing opens it.
            Require(tower.Doors.Count(d => !d.Prop) == 1 + plan.Floors + (tower.Pen is null ? 0 : 1), $"seme {seed}: {tower.Doors.Count(d => !d.Prop)} porte invece di una per piano");
            var upstairs = Frame(-1f, tower.UpDoorZ);
            Climb(upstairs);
            Require(!tower.Indoors(climber), $"seme {seed}: la porta di sopra chiusa non ferma");
            var upDoor = tower.Doors[1].Middle;
            Require(tower.Toggle(climber, Eye(climber), Vector3.Normalize(upDoor - Eye(climber))) && tower.Doors[1].Open, $"seme {seed}: la porta di sopra non si apre col tasto azione");
            for (int i = 0; i < 60; i++) if (tower.Update(0.02f, out bool changed) && changed) Rebuild();
            Climb(upstairs);
            Require(new Vector2(upstairs.X - climber.X, upstairs.Z - climber.Z).Length() < 0.1f, $"seme {seed}: dalla porta di sopra aperta non si entra");
            Near(climber.Y, tower.Middle.Y + tower.FloorTop, 0.05f, $"seme {seed}: la scala non porta al secondo piano");
            Require(tower.Indoors(climber), $"seme {seed}: il secondo piano non è al coperto");
            // Running down the stair the body keeps to it (28 October 2026: "quando il personaggio scende dalle scale sembra
            // quasi che voli"): over the tread under the middle of the feet never more than half a step and a little, about
            // on it on the whole; and it comes down smoothly, never rising again, never jerking.
            {
                var runner = new Player { Position = landing with { Y = tower.Middle.Y + tower.FloorTop } };
                var down = Frame(onStair, tower.StairFootZ) - Frame(onStair, tower.LandingFrom);
                runner.Yaw = MathF.Atan2(down.Z, down.X);
                runner.Pitch = 0f;
                float highest = float.MinValue, sum = 0f, lastY = float.NaN, lastFall = float.NaN, rise = 0f, jerk = 0f;
                int frames = 0;
                for (int i = 0; i < 240 && Vector3.Dot(runner.Position - Frame(onStair, tower.StairFootZ + 0.6f), down) < 0f; i++)
                {
                    runner.Update(ground, 1f / 60f, new Vector2(0f, 1f), false, false, false);
                    if (Vector3.Dot(runner.Position - Frame(onStair, tower.LandingFrom - 0.6f), down) <= 0f) continue;
                    float y = runner.VisualPosition.Y, under = ground.Height(runner.Position.X, runner.Position.Z, runner.Position.Y + 0.1f, 0f);
                    (highest, sum, frames) = (MathF.Max(highest, y - under), sum + (y - under), frames + 1);
                    if (!float.IsNaN(lastY))
                    {
                        float fall = lastY - y;
                        rise = MathF.Max(rise, -fall);
                        if (!float.IsNaN(lastFall)) jerk = MathF.Max(jerk, MathF.Abs(fall - lastFall));
                        lastFall = fall;
                    }
                    lastY = y;
                }
                Require(frames > 20, $"seme {seed}: scendendo la scala non si arriva in fondo ({runner.Position.Y - tower.Middle.Y:0.00} m)");
                Console.WriteLine($"        scendendo la scala il corpo sta sul gradino al massimo {highest:0.00} m sopra, in media {sum / frames:0.00} m; risale {rise:0.000} m, strappi di {jerk:0.000} m a fotogramma");
                Require(highest < 0.19f && MathF.Abs(sum / frames) < 0.06f, $"seme {seed}: scendendo la scala il corpo vola ({highest:0.00} m al massimo, {sum / frames:0.00} in media)");
                Require(rise < 0.005f && jerk < 0.02f, $"seme {seed}: scendendo la scala il corpo sale o dà strappi ({rise:0.000}, {jerk:0.000} m)");
            }
            // The wardrobe upstairs is a store: the action key looking at it from near by opens its two doors, swinging
            // out into the room; things put in it stay there with the bag shut (28 October 2026).
            Require(tower.Stores.Count == 1 && tower.Doors.Count == 3 + plan.Floors + (tower.Pen is null ? 0 : 1), $"seme {seed}: l'armadio non ha ante o posti ({tower.Stores.Count} posti, {tower.Doors.Count} porte)");
            {
                var store = tower.Stores[0];
                var facing = store.Middle with { Y = tower.Middle.Y + tower.FloorTop } + Vector3.Normalize(tower.Middle - store.Middle with { Y = tower.Middle.Y }) * 1.3f;
                Require(tower.AimedStore(facing, Eye(facing), Vector3.Normalize(store.Middle - Eye(facing))) == store, $"seme {seed}: l'armadio non si apre guardandolo");
                Require(tower.AimedStore(facing, Eye(facing), -Vector3.Normalize(store.Middle - Eye(facing))) is null, $"seme {seed}: l'armadio si apre senza guardarlo");
                Require(!tower.Toggle(facing, Eye(facing), Vector3.Normalize(store.Middle - Eye(facing))) || !store.DoorIndices.Any(d => tower.Doors[d].Open), $"seme {seed}: le ante dell'armadio si aprono da sole come porte");
                tower.OpenStore(store, true);
                for (int i = 0; i < 40; i++) tower.Update(0.02f, out _);
                foreach (int d in store.DoorIndices)
                {
                    var swung = (tower.Doors[d].OpenBlock.A + tower.Doors[d].OpenBlock.B) / 2f;
                    // (In front of the wardrobe: out of its front, the frame's +x there.)
                    var front = Vector3.Normalize(tower.InWorldAt(Vector3.UnitX) - tower.InWorldAt(Vector3.Zero));
                    Require(tower.Doors[d].Wide && Vector3.Dot(swung - store.Middle, front) > 0.2f,
                        $"seme {seed}: un'anta dell'armadio non si apre verso la stanza");
                }
                tower.OpenStore(store, false);
                for (int i = 0; i < 40; i++) tower.Update(0.02f, out _);
                Require(store.DoorIndices.All(d => tower.Doors[d].Shut), $"seme {seed}: le ante dell'armadio non si richiudono");
                var things = AtHand();
                things.Attach(store.Slots);
                Require(things.Count == things.OwnCount + Building.StoreSize, $"seme {seed}: la borsa non mostra i posti dell'armadio");
                int apples = things.Find(Item.Apple), sword = things.Find(Item.Sword);
                things.Click(apples); things.Click(things.OwnCount);
                things.Click(sword); things.Click(things.OwnCount + 1);
                things.Attach(null);
                Require(things.Count == things.OwnCount && things.Total(Item.Apple) == 0 && things.Find(Item.Sword) < 0
                    && store.Slots[0] == new Slot(Item.Apple, Belongings.StartApples) && store.Slots[1] == new Slot(Item.Sword, 1), $"seme {seed}: mele e spada non restano nell'armadio");
                things.Add(Item.Apple, 2);
                Require(store.Slots[0].Count == Belongings.StartApples, $"seme {seed}: le mele raccolte finiscono nell'armadio");
                Array.Clear(store.Slots);
            }
            // The windows of the ground floor, on the right and (since 29 October 2026, the stair up the left face) at the back,
            // are open to the room; the walls whole round them.
            foreach (var (hole, whole) in (ReadOnlySpan<(Vector3, Vector3)>)[
                (new(tower.Half - Tower.Wall / 2f, Tower.SideSill + 0.5f, tower.SideWindowZ), new(tower.Half - Tower.Wall / 2f, Tower.SideSill + 0.5f, 4.6f)),
                (new(0f, Tower.SideSill + 0.5f, tower.Depth - Tower.Wall / 2f), new(2f, Tower.SideSill + 0.5f, tower.Depth - Tower.Wall / 2f)),
                (new(-(tower.Half - Tower.Wall / 2f), Tower.SideSill + 0.5f, tower.SideWindowZ), new(-(tower.Half - Tower.Wall / 2f), Tower.SideSill + 0.5f, tower.SideWindowZ))])
            {
                // (The last: where the left window was, the wall whole.)
                bool open = hole != whole;
                Require(architecture.Inside(tower.InWorldAt(hole)) != open && architecture.Inside(tower.InWorldAt(whole)), $"seme {seed}: una finestra non è aperta, o il muro è bucato, a {hole}");
            }
            // Shut again from inside.
            Require(tower.Toggle(inside, Eye(inside), Vector3.Normalize(tower.DoorMiddle - Eye(inside))), $"seme {seed}: da dentro la porta non si chiude");
            for (int i = 0; i < 60; i++) if (tower.Update(0.02f, out bool changed) && changed) Rebuild();
            Require(tower.DoorShut, $"seme {seed}: la porta non si richiude");
            // In the room the view goes to the eyes, outside it does not.
            Require(tower.Indoors(inside) && tower.Indoors(tower.Middle) && !tower.Indoors(before), $"seme {seed}: dentro e fuori la stanza confusi");
            // The lean-to's roof stops one (the user walked through it), and under it is the bare earth of the pen (29 October 2026).
            // (Its boards: the solid leaning pieces over the lean-to, left of the body; the handrail and the furniture's legs lean too.)
            if (plan.LeanTo)
            {
            var leanTo = tower.InWorldAt(new Vector3(-0.9f, 0f, tower.Depth + 1.4f)); // (behind since 29 October 2026)
            var boards = tower.Pieces.Where(p => p.Kind == PieceKind.Leaning && p.Solid && new Vector2(p.A.X - leanTo.X, p.A.Z - leanTo.Z).Length() < 2.4f && p.A.Y > tower.Middle.Y + 2f).ToArray();
            Require(boards.Length > 8, $"seme {seed}: il tetto della tettoia non è di assi");
            var roof = boards[boards.Length / 2];
            Require(architecture.Inside(roof.A), $"seme {seed}: il tetto della tettoia si attraversa");
            Near(ground.Height(roof.A.X, roof.A.Z, tower.Middle.Y + 0.5f), tower.Middle.Y, 0.05f, $"seme {seed}: sotto la tettoia non c'è la terra del recinto");
            }
            // No two corner stones through each other (two sets in each corner made a glitch).
            // (The stones standing in the outer corners, as boxes: a leaning one as its middle and half sizes, a little askew.)
            static Vector3 Reach(Piece p) => Vector3.Abs(Vector3.TransformNormal(Vector3.UnitX, p.Turn) * p.B.X) + Vector3.Abs(Vector3.TransformNormal(Vector3.UnitY, p.Turn) * p.B.Y) + Vector3.Abs(Vector3.TransformNormal(Vector3.UnitZ, p.Turn) * p.B.Z);
            bool AtCorner(Vector3 p) => MathF.Abs(MathF.Abs(p.X - tower.Middle.X) - tower.Half) < 0.7f && MathF.Abs(MathF.Abs(p.Z - tower.Middle.Z) - tower.Half) < 0.7f;
            var big = tower.Pieces.Where(p => p.Kind is PieceKind.Box or PieceKind.Leaning && p.Side.Stone is Stone.Boulder or Stone.BoulderWarm)
                .Select(p => p.Kind == PieceKind.Box ? (Min: p.A, Max: p.B) : (Min: p.A - Reach(p), Max: p.A + Reach(p)))
                .Where(b => b.Min.Y > tower.Middle.Y + 0.25f && AtCorner((b.Min + b.Max) / 2f)).ToArray();
            Require(big.Length > 40, $"seme {seed}: mancano le pietre d'angolo");
            for (int i = 0; i < big.Length; i++)
            for (int j = i + 1; j < big.Length; j++)
            {
                var (a, b) = (Vector3.Max(big[i].Min, big[j].Min), Vector3.Min(big[i].Max, big[j].Max));
                Require(!(b.X - a.X > 0.02f && b.Y - a.Y > 0.02f && b.Z - a.Z > 0.02f), $"seme {seed}: pietre d'angolo compenetrate a {a}");
            }
            // The light's room holds the room, not the shut door's outer face.
            bool InRoom(Vector3 p) => p.X > tower.RoomBox.Min.X && p.X < tower.RoomBox.Max.X && p.Y > tower.RoomBox.Min.Y && p.Y < tower.RoomBox.Max.Y && p.Z > tower.RoomBox.Min.Z && p.Z < tower.RoomBox.Max.Z;
            Require(InRoom(tower.Middle + Vector3.UnitY) && !InRoom(tower.DoorMiddle + ahead * 0.09f), $"seme {seed}: la stanza buia non è la stanza");
            // Drawn near, weathered, the tower stays under 180k triangles (252k once, with cuts along every axis; 150k until the
            // furniture, the handrail and the second door of 28 October 2026, some 28k more; the stair round to the top, 17k more).
            if (seed == 1337 && plan == TowerPlan.Bastion)
            {
                int triangles = StructureRenderer.Vertices(tower.Pieces, StructureRenderer.Finish.Weathered, tower.Middle.Y - 0.25f).Length / (13 * 3);
                Require(triangles < 180_000, $"la torre vicina è di {triangles} triangoli");
                int wooden = StructureRenderer.Vertices(tower.Pieces.Where(p => p.Side.Stone is Stone.Grain or Stone.Timber or Stone.Wool or Stone.Linen or Stone.Canvas or Stone.Iron), StructureRenderer.Finish.Weathered, tower.Middle.Y - 0.25f).Length / (13 * 3);
                Console.WriteLine($"        torre vicina: {triangles} triangoli, di cui {wooden} di legno, ferro e stoffa");
            }
            // An arrow loosed at the front wall, beside the door, sticks in it where it meets it (28 October 2026: it flew
            // through; at first shot at the back wall, where the outer stair now stands).
            if (seed == 1337 && plan == TowerPlan.Bastion)
            {
                using var trees = new TreeField(terrain, seed);
                var arrows = new Arrows();
                var mark = tower.Middle + ahead * tower.Half + new Vector3(-ahead.Z, 0f, ahead.X) * 2f + new Vector3(0f, 3f, 0f);
                var from = mark + ahead * 8f;
                arrows.Loose(from, Arrows.Aim(from, mark, 42f), 1f, 1f, aided: false);
                for (int i = 0; i < 50; i++) arrows.Update(0.02f, ground, trees, null, null, null);
                var seen = new List<ArrowView>();
                arrows.Collect(seen);
                Require(seen.Count == 1 && seen[0].Stuck, $"seme {seed}: la freccia non si pianta nel muro della torre");
                float depth = Vector3.Dot(seen[0].Position - tower.Middle, ahead);
                Require(depth > tower.Half - Tower.Wall && depth < tower.Half + 0.6f && MathF.Abs(seen[0].Position.Y - mark.Y) < 0.6f,
                    $"seme {seed}: la freccia è piantata a {depth:0.00} m dal centro e a {seen[0].Position.Y - mark.Y:0.00} m dal segno");
                // Shot from right against the wall it sticks in front of the eyes, not high up the facade (1 November 2026: the aim, stopped
                // half a metre ahead by the wall's column, lay just over the arrow's start and it flew straight up).
                var eye = mark + ahead * 0.6f;
                var near = eye - ahead * 0.5f;
                var wall = ground.Architecture(eye, eye - ahead * 4f);
                Require(wall is not null, $"seme {seed}: la vista non incontra il muro");
                var start = near - Vector3.UnitY * 0.08f;
                var close = new Arrows();
                close.Loose(start, Arrows.Aim(start, wall!.Value, 42f, -ahead), 1f, 1f, aided: false);
                for (int i = 0; i < 50; i++) close.Update(0.02f, ground, trees, null, null, null);
                close.Collect(seen);
                Require(seen.Count == 1 && seen[0].Stuck && MathF.Abs(seen[0].Position.Y - eye.Y) < 0.3f, $"seme {seed}: a bruciapelo la freccia si pianta {seen[0].Position.Y - eye.Y:0.00} m sopra gli occhi");
                // Flying close under a ceiling it stays under it (1 November 2026: "vola in alto e si conficca sul tetto o sul piano superiore":
                // anything within half a metre over the arrow counted as ground, and the arrow was set on top of it).
                var inner = tower.DoorMiddle - ahead * 1.5f;
                var ceiling = ground.Architecture(inner, inner + Vector3.UnitY * 8f);
                Require(ceiling is not null, $"seme {seed}: la stanza non ha soffitto");
                var under = inner with { Y = ceiling!.Value.Y - 0.3f };
                var low = new Arrows();
                low.Loose(under, -ahead * 42f, 1f, 1f, aided: false);
                for (int i = 0; i < 50; i++) low.Update(0.02f, ground, trees, null, null, null);
                low.Collect(seen);
                Require(seen.Count == 1 && seen[0].Stuck && seen[0].Position.Y < ceiling.Value.Y, $"seme {seed}: sotto il soffitto la freccia finisce {seen[0].Position.Y - ceiling.Value.Y:0.00} m sopra di esso");
                // And through the door standing open, just under its lintel.
                tower.Doors[0].Set(true);
                for (int i = 0; i < 200; i++) tower.Update(0.02f, out _);
                Rebuild();
                var lintel = ground.Architecture(tower.DoorMiddle, tower.DoorMiddle + Vector3.UnitY * 4f);
                Require(lintel is not null, $"seme {seed}: la porta non ha architrave");
                var porch = tower.DoorMiddle with { Y = lintel!.Value.Y - 0.25f } + ahead * 2f;
                var through = new Arrows();
                through.Loose(porch, -ahead * 42f, 1f, 1f, aided: false);
                for (int i = 0; i < 50; i++) through.Update(0.02f, ground, trees, null, null, null);
                through.Collect(seen);
                Require(seen.Count == 1 && seen[0].Stuck && seen[0].Position.Y < lintel.Value.Y, $"seme {seed}: dalla porta aperta la freccia finisce {seen[0].Position.Y - lintel.Value.Y:0.00} m sopra l'architrave");
                tower.Doors[0].Set(false);
                for (int i = 0; i < 200; i++) tower.Update(0.02f, out _);
                Rebuild();
            }
            // Round it a yard of bare, pale ground, its edge wandering (28 October 2026), the meadow beyond.
            paths.Buildings = [tower];
            // Its edge near the walls in some places, farther in others; a darker yard within, right against the
            // walls all round (its edge wandering too), always inside the pale one. Each way is walked in from far
            // off: the edges met first, then the walls' feet. (Metres from the walls.)
            float least = float.MaxValue, most = 0f, darkLeast = float.MaxValue, darkMost = 0f;
            for (int k = 0; k < 128; k++)
            {
                var way = new Vector2(MathF.Cos(k * MathF.Tau / 128f), MathF.Sin(k * MathF.Tau / 128f));
                Vector2 At(float r) => new(tower.Middle.X + way.X * r, tower.Middle.Z + way.Y * r);
                float pale = 25f, dark, foot;
                while (tower.YardBare(At(pale).X, At(pale).Y) < 0.5f) pale -= 0.05f; // (the yard alone: the footpath passes by)
                for (dark = pale; paths.Dark(At(dark).X, At(dark).Y) < 0.5f; dark -= 0.05f) { }
                for (foot = dark; tower.FromWalls(At(foot).X, At(foot).Y) > 0.15f; foot -= 0.05f) { }
                Require(paths.Dark(At(foot).X, At(foot).Y) > 0.9f, $"seme {seed}: contro il muro la terra non è scura ({paths.Dark(At(foot).X, At(foot).Y):0.00} verso {k * 360 / 128} gradi)");
                float paleOut = tower.FromWalls(At(pale).X, At(pale).Y), darkOut = tower.FromWalls(At(dark).X, At(dark).Y);
                Require(darkOut < paleOut - 0.5f, $"seme {seed}: la parte scura arriva al bordo del piazzale ({darkOut:0.0} e {paleOut:0.0} m dal muro)");
                (least, most) = (MathF.Min(least, paleOut), MathF.Max(most, paleOut));
                (darkLeast, darkMost) = (MathF.Min(darkLeast, darkOut), MathF.Max(darkMost, darkOut));
            }
            Console.WriteLine($"        piazzale da {least:0.0} a {most:0.0} m dai muri, la parte scura da {darkLeast:0.0} a {darkMost:0.0} m");
            Require(least > 1.2f && most < 9f && most - least > 2.5f && darkLeast > 1f && darkMost < 3.8f, $"seme {seed}: il piazzale non è come deve");
            // (28 m: round the outer stair, out some 10 m to the left since 29 October 2026, the yard goes farther.)
            Require(tower.YardWear(tower.Middle.X + 28f, tower.Middle.Z) == 0f && tower.YardVerge(tower.Middle.X + 28f, tower.Middle.Z) == 1f, $"seme {seed}: il piazzale arriva a 28 m");
            // Tufts in patches where the walls meet the ground: by the walls only, never in the stone (the rough
            // base and the threshold, only seen, count), in the room or in front of the door.
            var atFoot = new List<Box>();
            foreach (var piece in tower.Pieces) (piece with { Solid = true }).Colliders(atFoot);
            atFoot.RemoveAll(b => b.Min.Y > tower.Middle.Y + 0.6f);
            int tufted = 0, byWalls = 0;
            for (float x = tower.Middle.X - 15f; x < tower.Middle.X + 15f; x += 0.1f)
            for (float z = tower.Middle.Z - 15f; z < tower.Middle.Z + 15f; z += 0.1f)
            {
                float walls = tower.FromWalls(x, z), tuft = paths.WallTuft(x, z);
                if (walls is > 0.3f and < 0.8f) byWalls++;
                if (tuft <= 0f) continue;
                tufted++;
                Require(walls < 1.3f && !tower.Indoors(new Vector3(x, tower.Middle.Y, z)), $"seme {seed}: un ciuffo lontano dai muri o nella stanza a {x:0.0}, {z:0.0}");
                Require(!atFoot.Any(b => new Vector2(MathF.Max(0f, MathF.Max(b.Min.X - x, x - b.Max.X)), MathF.Max(0f, MathF.Max(b.Min.Z - z, z - b.Max.Z))).Length() < 0.25f), $"seme {seed}: un ciuffo nella pietra a {x:0.0}, {z:0.0}");
                var fromDoor = new Vector2(x - tower.DoorMiddle.X, z - tower.DoorMiddle.Z);
                Require(!(Vector2.Dot(fromDoor, new(ahead.X, ahead.Z)) is > 0f and < 2.5f && MathF.Abs(Vector2.Dot(fromDoor, new(-ahead.Z, ahead.X))) < 1.4f),
                    $"seme {seed}: un ciuffo davanti alla porta a {x:0.0}, {z:0.0}");
            }
            Require(tufted > byWalls / 5 && tufted < byWalls * 2, $"seme {seed}: {tufted} punti con ciuffi lungo i muri ({byWalls} vicini ai muri)");
            paths.Buildings = [];
            // Nothing grows in it, and trees keep off.
            Require(tower.Covers(tower.Middle.X, tower.Middle.Z) && tower.Crowds(tower.Middle.X + 6f, tower.Middle.Z), $"seme {seed}: erba o alberi dentro la torre");
        }
    }
}
