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
            // (The village of the start has its torches lit at a new game, 3 November 2026; the save keeps those put out.)
            foreach (var b in buildings) { b.TorchesLit = true; b.Reset(); }
            Require(buildings.All(b => b.Torches.All(t => t.Lit == t.Flue is null)) && buildings.Sum(b => b.Torches.Count) > 20, $"seme {seed}: fiaccole del borgo non tutte accese, o un camino acceso");
            // A hearth in each house of two storeys only, on its back half (away from the door), its smoke out over the roof; lit with the torch as a torch (5 November 2026).
            foreach (var h in houses)
            {
                var fires = h.Torches.Where(t => t.Flue is not null).ToList();
                Require(fires.Count == (h.Plan.Floors == 2 ? 1 : 0), $"seme {seed}: {fires.Count} camini in una casa a {h.Plan.Floors} piani");
                if (fires.Count == 0) continue;
                var fire = fires[0];
                Require(Vector2.Distance(new(fire.Head.X, fire.Head.Z), h.Threshold(0f)) > 4f, $"seme {seed}: il camino vicino alla porta");
                Require(fire.Flue!.Value.Y > h.RoomBox.Max.Y + 1f, $"seme {seed}: il comignolo non esce sopra il tetto ({fire.Flue.Value.Y:0.0} sulla stanza a {h.RoomBox.Max.Y:0.0})");
                Require(!h.Warmed, $"seme {seed}: il camino acceso a una partita nuova");
                var by = fire.Head + Vector3.Normalize((h.Middle - fire.Head) with { Y = 0f }) * 1.6f;
                by.Y = fire.Head.Y - 0.1f;
                var look = Vector3.Normalize(fire.Head - (by + new Vector3(0f, 1.2f, 0f)));
                Require(h.SetTorch(by, by + new Vector3(0f, 1.2f, 0f), look, true) == fire && h.Warmed, $"seme {seed}: il camino non si accende con la torcia");
                var mouth = fire.Head + Vector3.Normalize((h.Middle - fire.Head) with { Y = 0f }) * 0.6f;
                Require(h.FireTouched(mouth with { Y = fire.Head.Y - 0.1f }) && !h.FireTouched(by), $"seme {seed}: il fuoco non scotta alla bocca del camino, o scotta a 1,6 m");
                h.Reset();
                if (seed == 1337) Console.WriteLine($"        camino a {fire.Head.X:0.0} {fire.Head.Y:0.0} {fire.Head.Z:0.0}, fumo da {fire.Flue.Value.X:0.0} {fire.Flue.Value.Y:0.0} {fire.Flue.Value.Z:0.0}");
            }
            houses[0].Torches[0].Lit = false;
            Require(houses[0].ChangedTorches.SequenceEqual([0]) && buildings.Skip(2).All(b => !b.ChangedTorches.Any()), $"seme {seed}: il salvataggio non tiene la fiaccola spenta");
            houses[0].Reset();
            houses[0].ChangeTorch(0);
            Require(!houses[0].Torches[0].Lit, $"seme {seed}: la fiaccola spenta non torna spenta dal salvataggio");
            // Every bed is slept in with the action key, looking at it from near by on its floor; not looking away, not from the doorway (4 November 2026).
            int beds = 0;
            foreach (var b in buildings)
                foreach (var f in b.Furniture.Where(f => f.Model.StartsWith("bed_")))
                {
                    beds++;
                    var by = f.At + Vector3.Normalize((b.Middle - f.At) with { Y = 0f }) * 1.3f;
                    var eye = by + new Vector3(0f, 1.1f, 0f);
                    var at = Vector3.Normalize(f.At + new Vector3(0f, 0.4f, 0f) - eye);
                    Require(b.AimsBed(by, eye, at), $"seme {seed}: il letto a {f.At.X:0.0} {f.At.Z:0.0} non si usa guardandolo");
                    Require(!b.AimsBed(by, eye, -at), $"seme {seed}: il letto si usa senza guardarlo");
                    var sill = b.Threshold(1.5f);
                    var outside = new Vector3(sill.X, f.At.Y, sill.Y);
                    Require(!b.AimsBed(outside, outside + new Vector3(0f, 1.1f, 0f), Vector3.Normalize(f.At - outside)), $"seme {seed}: il letto si usa da fuori");
                }
            Require(beds >= buildings.Length, $"seme {seed}: {beds} letti in {buildings.Length} edifici");
            // A door open, the room's air goes to the air out of doors in ChillSeconds; shut, it comes back in WarmSeconds (4 November 2026).
            {
                var b = houses[0];
                var before = new Vector3(b.Threshold(1.5f).X, b.DoorMiddle.Y - 1f, b.Threshold(1.5f).Y);
                var eye = before + new Vector3(0f, 1.1f, 0f);
                Require(b.Chill == 0f && b.Toggle(before, eye, Vector3.Normalize(b.DoorMiddle - eye)), $"seme {seed}: la porta non si apre");
                for (float t = 0f; t < Building.ChillSeconds / 2f; t += 0.1f) b.Update(0.1f, out _);
                Require(b.Chill is > 0.4f and < 0.6f, $"seme {seed}: a metà del tempo con la porta aperta la stanza è a {b.Chill:0.00}");
                for (float t = 0f; t < Building.ChillSeconds; t += 0.1f) b.Update(0.1f, out _);
                Require(b.Chill == 1f && b.Toggle(before, eye, Vector3.Normalize(b.DoorMiddle - eye)), $"seme {seed}: la stanza non arriva all'aria di fuori, o la porta non si chiude");
                for (float t = 0f; t < Building.WarmSeconds + 1f; t += 0.1f) b.Update(0.1f, out _);
                Require(b.Chill == 0f && b.DoorShut, $"seme {seed}: chiusa la porta la stanza non torna calda");
            }
            // Every house has a chest, a store opened from before it, its lid up in LidSeconds and down again (5 November 2026).
            foreach (var h in houses)
            {
                var chest = h.Stores.SingleOrDefault(k => k.Lid >= 0);
                Require(chest is not null && h.Furniture[chest.Lid].Model == "chest", $"seme {seed}: una casa senza baule");
                var at = h.Furniture[chest!.Lid];
                var feet = at.At + new Vector3(MathF.Sin(at.Yaw), 0f, MathF.Cos(at.Yaw)) * 1.4f;
                var eye = feet + new Vector3(0f, 1.1f, 0f);
                Require(h.AimedStore(feet, eye, Vector3.Normalize(chest.Middle - eye)) == chest, $"seme {seed}: il baule a {at.At.X:0.0} {at.At.Z:0.0} non si apre guardandolo");
                h.OpenStore(chest, true);
                for (float t = 0f; t < Building.LidSeconds + 0.05f; t += 0.05f) h.Update(0.05f, out _);
                Require(chest.LidSwing == 1f, $"seme {seed}: il coperchio del baule non si alza");
                h.OpenStore(chest, false);
                for (float t = 0f; t < Building.LidSeconds + 0.05f; t += 0.05f) h.Update(0.05f, out _);
                Require(chest.LidSwing == 0f, $"seme {seed}: il coperchio del baule non si abbassa");
            }
            // Every floor is in the room box, where no rain or snow falls (a lamp on each, 4 November 2026: "piove e nevica anche dentro le case").
            foreach (var b in buildings)
                foreach (var lamp in b.Lamps)
                    Require(Vector3.Clamp(lamp + new Vector3(0f, 0.5f, 0f), b.RoomBox.Min, b.RoomBox.Max) == lamp + new Vector3(0f, 0.5f, 0f), $"seme {seed}: un piano fuori dalla stanza a {lamp.X:0.0} {lamp.Y:0.0} {lamp.Z:0.0}: ci piove");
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
            // Stones along the lanes' edges, never on them, of all sizes, not evenly spaced, most in the corners where the ways meet.
            var edge = walk.EdgeStones;
            Require(edge.Count > 40, $"seme {seed}: solo {edge.Count} sassi ai bordi dei sentieri");
            Require(edge.Count(e => walk.Bare(e.At.X, e.At.Y) > 0.9f) < edge.Count / 10, $"seme {seed}: sassi in mezzo al sentiero");
            Require(edge.Max(e => e.Size) > 2.5f * edge.Min(e => e.Size), $"seme {seed}: sassi tutti della stessa misura");
            var gaps = edge.Zip(edge.Skip(1), (a, b) => Vector2.Distance(a.At, b.At)).Where(d => d < 6f).ToList();
            Require(gaps.Max() > 2.5f * gaps.Min(), $"seme {seed}: sassi a passo regolare");
            // (And drawn: the land's loose stones take them, off the paths and the buildings.)
            paths.Walk = walk;
            paths.Buildings = buildings; // (their yards: bare ground all round the lanes)
            var field = new Stones(terrain, null, seed, 4) { Paths = paths, Excluded = (x, z) => buildings.Any(b => b.Covers(x, z)) };
            var cells = edge.Select(e => (Stones.Cell(e.At.X), Stones.Cell(e.At.Y))).Distinct();
            int drawn = cells.Sum(c => field.In(c.Item1, c.Item2).Count(st => edge.Any(e => Vector2.Distance(e.At, new(st.At.X, st.At.Z)) < 0.01f)));
            Require(drawn > edge.Count / 2, $"seme {seed}: disegnati {drawn} sassi dei {edge.Count} ai bordi");
            Console.WriteLine($"        {edge.Count} sassi ai bordi dei sentieri, {drawn} disegnati, da {edge.Min(e => e.Size):0.00} a {edge.Max(e => e.Size):0.00} m");
            float length = walls.Sum(w => MathF.Max(w.Max.X - w.Min.X, w.Max.Y - w.Min.Y));
            Console.WriteLine($"        seme {seed}: {posts.Count} pali, {walls.Count} tratti di muretto, {length:0} m, {tower.Pieces.Count} pezzi della torre");
        }
    }
}
