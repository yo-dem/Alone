using System.Numerics;
using Alone;
using Alone.Rendering;
using Alone.World;

static partial class Checks
{
    // The stair to the top (29 October 2026: "creando una scala che possa arrivare anche nell'ultimo piano"; "rendi ben
    // variabili le altre torri, sia nella disposizione delle scale che nel numero di piani che nell'arredamento"): on the
    // Bastion and on varied towers, walked from its foot along its middle, landing by landing, with room for the head all
    // the way, onto the top through the gap in the parapet (under a roof, to the last door); a door and a lamp for every
    // floor above; the stairs laid out in several ways, with one floor above or two.
    public static void TowerStairs()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        var kinds = new HashSet<string>();
        var kindsMet = new HashSet<string>();
        int tops = 0, two = 0;
        var plans = new List<TowerPlan> { TowerPlan.Bastion };
        for (int seed = 1; seed <= 60; seed++) plans.Add(TowerPlan.Vary(seed));
        foreach (var plan in plans)
        {
            var tower = Tower.PlaceNear(terrain, spawn + new Vector2(34f, 0f), spawn, (_, _) => false, plan, 24f)!;
            terrain.SetSites([tower.Site]);
            var architecture = new Structures();
            architecture.Add(tower.Pieces);
            architecture.Add(tower.Doors.Select(d => d.Stop));
            architecture.AddGuards(tower.Guards);
            var ground = new Ground(terrain, new Blocks(terrain), architecture);
            string name = $"{plan.Name} {plan.Seed}";
            Require(tower.Doors.Count(d => !d.Prop) == 1 + plan.Floors + (tower.Pen is null ? 0 : 1) && tower.Lamps.Count == 1 + plan.Floors, $"{name}: non una porta e una lanterna per piano");
            var path = tower.StairPath;
            var climber = path[0] with { Y = ground.Height(path[0].X, path[0].Z, path[0].Y + 0.5f) };
            foreach (var goal in path.Skip(1))
            {
                for (int step = 0; step < 900; step++)
                {
                    var way = new Vector3(goal.X - climber.X, 0f, goal.Z - climber.Z);
                    if (way.Length() < 0.05f) break;
                    var velocity = Vector3.Normalize(way) * MathF.Min(1f, way.Length() / 0.02f);
                    climber += velocity * 0.02f;
                    climber.Y = ground.Height(climber.X, climber.Z, climber.Y + 0.5f);
                    architecture.ResolveCollision(ref climber, ref velocity, Player.BodyRadius, Player.Height, 0.55f);
                    Require(!architecture.Overlaps(climber + new Vector3(-0.15f, 0.6f, -0.15f), climber + new Vector3(0.15f, 1.3f, 0.15f)), $"{name}: sulla scala si batte la testa a {climber.Y - tower.Middle.Y:0.00} m");
                }
                Require(new Vector2(goal.X - climber.X, goal.Z - climber.Z).Length() < 0.15f, $"{name}: sulla scala ci si ferma a {climber.Y - tower.Middle.Y:0.00} m, prima di {goal - tower.Middle}");
            }
            if (tower.Terrace is not null)
            {
                Near(climber.Y, tower.Middle.Y + tower.Top, 0.05f, $"{name}: la scala non porta in cima");
                tops++;
            }
            else Near(climber.Y, tower.Middle.Y + tower.FloorAt(plan.Floors), 0.05f, $"{name}: la scala non porta all'ultimo piano");
            Require(tower.Terrace is not null || plan.Roof || plan.Collapsed, $"{name}: senza tetto, la scala non arriva in cima");
            // Off the stair one does not fall (the same evening: "è possibile cadere nonostante ci sia la protezione"): from
            // the middle of every stretch, walking away from the tower, or pushed off at the top of a jump, one stays on it.
            int stretches = path.Count - (tower.Terrace is null ? 1 : 4);
            for (int i = 0; i < stretches; i++)
            {
                var middle = (path[i] + path[i + 1]) / 2f;
                middle.Y = ground.Height(middle.X, middle.Z, MathF.Max(path[i].Y, path[i + 1].Y) + 0.3f);
                var off = new Vector3(middle.X - tower.Middle.X, 0f, middle.Z - tower.Middle.Z);
                off = MathF.Abs(off.X) > MathF.Abs(off.Z) ? new Vector3(MathF.Sign(off.X), 0f, 0f) : new Vector3(0f, 0f, MathF.Sign(off.Z));
                foreach (float lift in (ReadOnlySpan<float>)[0f, Player.JumpSpeed * Player.JumpSpeed / (2f * 28f)])
                {
                    var feet = middle + Vector3.UnitY * lift;
                    for (int step = 0; step < 100; step++)
                    {
                        var velocity = off * 3f;
                        feet += velocity * 0.02f;
                        if (lift == 0f) feet.Y = ground.Height(feet.X, feet.Z, feet.Y + 0.5f);
                        architecture.ResolveCollision(ref feet, ref velocity, Player.BodyRadius, Player.Height, 0.55f);
                    }
                    float landed = ground.Height(feet.X, feet.Z, feet.Y + 0.1f);
                    Require(landed > middle.Y - 0.6f, $"{name}: dalla scala si cade a {middle.Y - tower.Middle.Y:0.00} m ({(lift > 0f ? "saltando" : "camminando")}), fino a {landed - tower.Middle.Y:0.00} m");
                }
            }
            // Each kind as it should be (the same evening: "Vedetta, Fattoria, Presidio, Rudere", the Bastion a fifth).
            var linen = tower.Furniture.Count(f => f.Model.StartsWith("bed")); // (the beds)
            Require(plan.Name switch
            {
                "Vedetta" => plan.Floors is 2 or 3 && !plan.Roof && tower.Terrace is not null,
                "Fattoria" => plan.Floors == 1 && plan.Roof && tower.Pen is not null && tower.Pieces.Any(p => p.Side.Stone == Stone.Hay),
                "Presidio" => plan.Floors == 2 && linen >= 2 && tower.Furniture.Count(f => f.Model.StartsWith("sword_shield")) >= 2,
                "Rudere" => plan.Floors is 1 or 2 && tower.Terrace is null && linen >= 1,
                _ => plan.Floors is 1 or 2,
            }, $"{name}: non è come il suo tipo ({plan.Floors} piani sopra, tetto {plan.Roof}, letti {linen})");
            if (plan.Floors == 2) two++;
            kindsMet.Add(plan.Name);
            kinds.Add($"{plan.Floors} {plan.StairForward} {plan.Flipped}");
        }
        Require(kindsMet.Count == TowerPlan.Models.Length, $"tipi di torre mancanti: {string.Join(", ", kindsMet)}");
        Require(kinds.Count >= 6 && two >= 8 && two <= plans.Count - 8, $"le scale e i piani variano poco: {kinds.Count} modi, {two} torri su {plans.Count} con due piani sopra");
        Console.WriteLine($"        {plans.Count} torri salite: {tops} fino in cima, le altre fino all'ultimo piano (sotto un tetto, o in un rudere); {two} con due piani sopra; {kinds.Count} disposizioni");
    }

    // The pen behind the Bastion (29 October 2026: "in questa verandina sotto ci sia un recinto con dei maialini, e che quindi
    // il pavimento sia di terra brulla (2 maialini massimo 3, di cui uno piccolo)"): bare earth (the dark yard, no grass, no
    // tuft); the fence stops one walking in; two or three pigs, one young, never out of it, startled or not.
    public static void TowerPen()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        var tower = Tower.PlaceNear(terrain, spawn + new Vector2(34f, 0f), spawn, (_, _) => false, TowerPlan.Bastion, 24f)!;
        terrain.SetSites([tower.Site]);
        var architecture = new Structures();
        architecture.Add(tower.Pieces);
        architecture.Add(tower.Doors.Select(d => d.Stop)); // (the gate, shut)
        var ground = new Ground(terrain, new Blocks(terrain), architecture);
        var pen = tower.Pen!.Value;
        var middle = (pen.Min + pen.Max) / 2f;
        Require(tower.YardDark(middle.X, middle.Y) == 1f && tower.WallTuft(middle.X, middle.Y) == 0f && tower.Covers(middle.X, middle.Y), "nel recinto la terra non è nuda e scura");
        bool In(Vector3 p, float slack) => p.X > pen.Min.X - slack && p.X < pen.Max.X + slack && p.Z > pen.Min.Y - slack && p.Z < pen.Max.Y + slack;
        // From outside, past the fence away from the tower, walking in is stopped.
        var away = Vector2.Normalize(middle - new Vector2(tower.Middle.X, tower.Middle.Z));
        var walker = new Vector3(middle.X + away.X * 3.5f, tower.Middle.Y, middle.Y + away.Y * 3.5f);
        for (float t = 0f; t < 4f; t += 0.02f)
        {
            var velocity = new Vector3(-away.X, 0f, -away.Y) * 2f;
            walker += velocity * 0.02f;
            walker.Y = ground.Height(walker.X, walker.Z, walker.Y + 0.5f);
            architecture.ResolveCollision(ref walker, ref velocity, Player.BodyRadius, Player.Height, 0.55f);
        }
        Require(!In(walker, -0.3f), $"nel recinto si entra camminando ({walker.X - middle.X:0.0}, {walker.Z - middle.Y:0.0} dal mezzo)");
        // Its pigs (the pigs' kind with no herd of its own anywhere: only the pen's).
        var pigs = new Pigs(terrain, ground, 1337, Pigs.Pig with { HerdChance = 0f }) { Pens = (_, _) => [pen] };
        float moved = 0f;
        var last = new Dictionary<int, Vector3>();
        for (int i = 0; i < 1800; i++)
        {
            float a = i * 0.01f;
            var player = new Vector3(middle.X + 3.4f * MathF.Cos(a), tower.Middle.Y, middle.Y + 3.4f * MathF.Sin(a));
            if (i == 600) pigs.Startled(new Vector3(middle.X + 0.4f, tower.Middle.Y, middle.Y));
            if (i == 900 && pigs.All.Count > 0) pigs.Shot(pigs.All[0].Position + new Vector3(-2f, 0.4f, 0f), pigs.All[0].Position + new Vector3(2f, 0.4f, 0f));
            pigs.Update(player, 0.05f);
            foreach (var p in pigs.All)
            {
                Require(In(p.Position, 0.01f), $"un maialino esce dal recinto ({p.Position.X - middle.X:0.0}, {p.Position.Z - middle.Y:0.0} dal mezzo)");
                if (last.TryGetValue(p.Id, out var was)) moved += Vector3.Distance(was, p.Position);
                last[p.Id] = p.Position;
            }
        }
        int young = pigs.All.Count(p => p.Scale < Pigs.Pig.GrownSize);
        Require(pigs.All.Count is 2 or 3 && young == 1, $"nel recinto {pigs.All.Count} maialini, {young} piccoli");
        Require(moved > 3f, $"i maialini del recinto non si muovono ({moved:0.0} m)");
        Console.WriteLine($"        nel recinto {pigs.All.Count} maialini, uno piccolo; in 90 s hanno fatto {moved:0} m senza uscirne");
    }
}
