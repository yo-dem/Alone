using System.Numerics;
using Alone.Rendering;
using Alone.World;

static partial class Checks
{
    // Every kind of tower and of house, on the first world's ground.
    private static IEnumerable<Building> BuildingsToCheck()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        var ancient = new AncientWorld(terrain, spawn, 1337);
        terrain.Antiquities = ancient;
        var paths = new Footpaths(ancient.FirstTrail, ancient);
        bool Taken(float x, float z) => paths.Bare(x, z) > 0f || ancient.Covers(x, z);
        for (int seed = 0; seed < 30; seed++)
            if (Tower.Place(terrain, spawn, Taken, 1337, seed == 0 ? null : TowerPlan.Vary(seed)) is { } tower) yield return tower;
        var first = Tower.Place(terrain, spawn, Taken, 1337)!;
        foreach (var plan in new[] { DwellingPlan.Trial, DwellingPlan.Trial with { Floors = 1, Veranda = false } })
            foreach (var home in Dwelling.Hamlet(terrain, first, spawn, Taken, paths.TrailBare, 1337, plan)!.Value.Houses) yield return home;
    }

    // Nothing of the walling through the cloth; each lamp's light within its room and on its own floor.
    public static void HangingsAndLamps()
    {
        int hangings = 0, lamps = 0;
        foreach (var b in BuildingsToCheck())
        {
            foreach (var f in b.Furniture.Where(Building.Hangs))
            {
                hangings++;
                Require(!b.Pieces.Any(p => Building.Pierces(p, f)), $"{b.Name}: una pietra trapassa un drappo");
            }
            var rooms = Enumerable.Range(0, b.Lamps.Count).Select(b.LampRoom).OrderBy(r => r.Min.Y).ToList();
            for (int i = 0; i < b.Lamps.Count; i++)
            {
                lamps++;
                var (min, max) = b.LampRoom(i);
                var p = b.Lamps[i];
                Require(p.X > min.X && p.X < max.X && p.Y > min.Y && p.Y < max.Y && p.Z > min.Z && p.Z < max.Z, $"{b.Name}: una lampada fuori dalla sua stanza");
                // (Out of the door: the threshold outside is past the box.)
                var outside = b.DoorMiddle + Vector3.Normalize(new Vector3(b.DoorMiddle.X - b.Middle.X, 0f, b.DoorMiddle.Z - b.Middle.Z)) * 0.8f;
                Require(outside.X < min.X || outside.X > max.X || outside.Z < min.Z || outside.Z > max.Z, $"{b.Name}: la luce di una lampada esce dal muro");
            }
            for (int i = 1; i < rooms.Count; i++) Require(rooms[i - 1].Max.Y <= rooms[i].Min.Y + 0.01f, $"{b.Name}: due lampade illuminano lo stesso piano");
        }
        Require(hangings > 20 && lamps > 40, $"solo {hangings} drappi e {lamps} lampade");
        Console.WriteLine($"        {hangings} drappi, {lamps} lampade");
    }

    // Every tower of the world has a house or two: by its lane, on its level, on dry ground, not on a path; the worlds still have their towers.
    public static void TowersHaveHouses()
    {
        foreach (int seed in (ReadOnlySpan<int>)[1337, 7, 42])
        {
            var terrain = new TerrainField(seed);
            var spawn = WorldScene.FindSpawn(terrain);
            var ancient = new AncientWorld(terrain, spawn, seed);
            terrain.Antiquities = ancient;
            var paths = new Footpaths(ancient.FirstTrail, ancient);
            var field = new TowerField(terrain, ancient, (x, z) => paths.TrailBare(x, z) > 0f || ancient.Covers(x, z), paths.TrailBare, seed, spawn);
            terrain.MoreSites = field.SitesAt;
            int towers = 0, one = 0, two = 0;
            for (int cz = -3; cz < 3; cz++)
            for (int cx = -3; cx < 3; cx++)
            {
                if (field.At(cx, cz) is not { } tower) continue;
                towers++;
                var s = field.SettlementAt(tower.Middle.X, tower.Middle.Z)!;
                Require(s.Houses.Count is 1 or 2, $"seme {seed}: {s.Houses.Count} case accanto a una torre");
                if (s.Houses.Count == 1) one++; else two++;
                foreach (var h in s.Houses)
                {
                    float apart = Vector3.Distance(h.Middle, tower.Middle);
                    Require(apart < 33f && h.Key is not null, $"seme {seed}: una casa lontana dalla sua torre ({apart:0} m)");
                    Near(h.Middle.Y, tower.Middle.Y, 0.001f, $"seme {seed}: una casa non è alla quota della torre");
                    Require(!tower.Covers(h.Middle.X, h.Middle.Z), $"seme {seed}: una casa nella torre");
                    Near(terrain.Height(h.Threshold(0.3f).X, h.Threshold(0.3f).Y), h.Middle.Y, 0.15f, $"seme {seed}: la porta di una casa non è a terra");
                }
                if (s.Houses.Count == 2) Require(Vector3.Distance(s.Houses[0].Middle, s.Houses[1].Middle) >= 16f, $"seme {seed}: le due case troppo vicine");
                Require(s.Lane.Points.Count > 5, $"seme {seed}: una torre senza viale");
            }
            Console.WriteLine($"        seme {seed}: {towers} torri, {one} con una casa, {two} con due");
            Require(towers > 10, $"seme {seed}: solo {towers} torri");
        }
    }

    // The torches: on every tower and house, within reach from the ground, out at the start; posts along the lane; the torch in the bag at a new game and given to an old save.
    public static void TorchesAndTheTorchHeld()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        var ancient = new AncientWorld(terrain, spawn, 1337);
        terrain.Antiquities = ancient;
        var paths = new Footpaths(ancient.FirstTrail, ancient);
        bool Taken(float x, float z) => paths.Bare(x, z) > 0f || ancient.Covers(x, z);
        var tower = Tower.Place(terrain, spawn, Taken, 1337)!;
        var (houses, _, flat) = Dwelling.Hamlet(terrain, tower, spawn, Taken, paths.TrailBare, 1337, DwellingPlan.Trial)!.Value;
        terrain.SetSites(new[] { tower.Site }.Concat(houses.Select(h => h.Site)).Concat(flat));
        Require(tower.Torches.Count == 2, "la torre senza torce ai lati della porta");
        Require(houses.Sum(h => h.Torches.Count) >= 3 * 2 + 3, $"{houses.Sum(h => h.Torches.Count)} torce sulle case e sui paletti");
        foreach (var h in houses.Where(h => h.Plan.Floors == 2))
            Require(h.Torches.Any(t => t.Head.Y - h.Middle.Y > Dwelling.FloorTop + 1f), "una casa a due piani senza torcia di sopra");
        foreach (var b in houses.Cast<Building>().Append(tower))
            foreach (var t in b.Torches)
            {
                Require(!t.Lit, "una torcia accesa a inizio partita");
                if (t.Flue is not null) continue; // (a hearth's fire, on the hearth: the hamlet's checks)
                // (From the ground, or, a house's by the door above, from the landing at the stair's top.)
                float over = t.Head.Y - terrain.Height(t.Head.X, t.Head.Z), aboveLanding = t.Head.Y - b.Middle.Y - Dwelling.FloorTop;
                Require(over is > 1.5f and < 2.3f || b is Dwelling && aboveLanding is > 1.5f and < 2.3f, $"{b.Name}: una torcia a {over:0.00} m da terra: non si raggiunge");
            }
        var things = new Belongings();
        Require(things.Find(Item.Torch) >= Belongings.BeltSize && things[0].Item == Item.Bow, "a inizio partita la torcia non è nella borsa");
        // The mouse with the torch held: the left button lights the torch looked at, near by, the right one puts it out; from far off, or looking away, nothing.
        var one = tower.Torches[0];
        var eye = one.Head + new Vector3(0.5f, -0.8f, -0.8f);
        var feet = eye - new Vector3(0f, 1.1f, 0f);
        var look = Vector3.Normalize(one.Head - eye);
        Require(tower.SetTorch(feet, eye, look, false) is null && !one.Lit, "il tasto destro cambia una torcia spenta");
        Require(tower.SetTorch(feet, eye, -look, true) is null && !one.Lit, "una torcia si accende guardando altrove");
        Require(tower.SetTorch(feet + new Vector3(6f, 0f, 6f), eye + new Vector3(6f, 0f, 6f), look, true) is null && !one.Lit, "una torcia si accende da lontano");
        Require(tower.SetTorch(feet, eye, look, true) == one && one.Lit, "il tasto sinistro non accende la torcia guardata");
        Require(tower.SetTorch(feet, eye, look, true) is null && one.Lit, "il tasto sinistro spegne una torcia accesa");
        Require(tower.SetTorch(feet, eye, look, false) == one && !one.Lit, "il tasto destro non spegne la torcia guardata");
        var older = new Belongings();
        older.Load([new Slot(Item.Bow, 1), new Slot(Item.Sword, 1)]);
        Require(older.Find(Item.Torch) >= 0, "un vecchio salvataggio resta senza torcia");
    }
}
