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
}
