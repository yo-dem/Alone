using System.Numerics;
using Alone;
using Alone.Rendering;
using Alone.World;

static partial class Checks
{
    // "La Casa" (27 October 2026): beside the tower, levelled to the tower's own level, its door
    // turned to the tower, clear of it; shut, the door stops one; open, one walks into the room.
    public static void HouseByTheTower()
    {
        int found = 0;
        foreach (int seed in new[] { 1337, 42, 2026 })
        {
            var terrain = new TerrainField(seed);
            var spawn = WorldScene.FindSpawn(terrain);
            var ancient = new AncientWorld(terrain, spawn, seed);
            terrain.Antiquities = ancient;
            var paths = new Footpaths(ancient.FirstTrail, ancient);
            bool Taken(float x, float z) => paths.Bare(x, z) > 0f || ancient.Covers(x, z);
            var tower = Tower.Place(terrain, spawn, Taken, seed)!;
            var house = House.Place(terrain, tower, spawn, Taken, seed);
            if (house is null) continue;
            found++;
            var again = House.Place(terrain, tower, spawn, Taken, seed)!;
            Require(house.Middle == again.Middle && house.Pieces.SequenceEqual(again.Pieces), $"seme {seed}: la casa non è la stessa dallo stesso seme");
            float apart = Vector2.Distance(new(house.Middle.X, house.Middle.Z), new(tower.Middle.X, tower.Middle.Z));
            Require(apart is > 14f and < 22f, $"seme {seed}: la casa è a {apart:0} m dalla torre");
            Near(house.Middle.Y, tower.Middle.Y, 0.001f, $"seme {seed}: la casa non è alla quota della torre");
            terrain.SetSites([tower.Site, house.Site]);
            Near(terrain.Height(house.Middle.X, house.Middle.Z), house.Middle.Y, 0.01f, $"seme {seed}: il terreno non è spianato sotto la casa");
            Near(terrain.Height(tower.Middle.X, tower.Middle.Z), tower.Middle.Y, 0.01f, $"seme {seed}: la casa ha guastato lo spiazzo della torre");
            // Clear of the tower, its door toward it.
            for (float z = -3f; z <= 3f; z += 0.5f)
            for (float x = -3f; x <= 3f; x += 0.5f)
                Require(!tower.Covers(house.Middle.X + x, house.Middle.Z + z), $"seme {seed}: la casa tocca la torre");
            var outward = Vector3.Normalize((house.DoorMiddle - house.Middle) with { Y = 0f });
            var toTower = Vector3.Normalize((tower.Middle - house.DoorMiddle) with { Y = 0f });
            Require(Vector3.Dot(outward, toTower) > 0.5f, $"seme {seed}: la porta della casa non guarda la torre");

            var architecture = new Structures();
            void Rebuild() { architecture.Clear(); architecture.Add(house.Pieces); if (house.DoorShut) architecture.Add([house.DoorBlock]); }
            Rebuild();
            var ground = new Ground(terrain, new Blocks(terrain), architecture);
            var before = house.DoorMiddle with { Y = house.Middle.Y } + outward * 1.8f;
            Vector3 Walk(Vector3 feet, float seconds)
            {
                var velocity = -outward * 2f;
                for (float t = 0f; t < seconds; t += 0.02f)
                {
                    feet += velocity * 0.02f;
                    feet.Y = ground.Height(feet.X, feet.Z, feet.Y + 0.5f);
                    architecture.ResolveCollision(ref feet, ref velocity, Player.BodyRadius, Player.Height, 0.55f);
                }
                return feet;
            }
            var stopped = Walk(before, 3f);
            Require(Vector3.Dot(stopped - house.DoorMiddle, outward) > 0.05f, $"seme {seed}: la porta chiusa della casa non ferma");
            var eye = before + new Vector3(0f, 1.1f, 0f);
            Require(house.Toggle(before, eye, Vector3.Normalize(house.DoorMiddle - eye)), $"seme {seed}: la porta della casa non si apre col destro");
            for (int i = 0; i < 60; i++) if (house.Update(0.02f, out bool changed) && changed) Rebuild();
            var inside = Walk(before, 1.7f);
            Require(house.Indoors(inside), $"seme {seed}: dalla porta aperta non si entra nella casa (a {Vector3.Dot(inside - house.DoorMiddle, outward):0.00} m dalla porta)");
            Require(house.Covers(house.Middle.X, house.Middle.Z) && house.Crowds(house.Middle.X + 5f, house.Middle.Z), $"seme {seed}: erba o alberi dentro la casa");
        }
        Require(found >= 2, $"la casa trova posto solo in {found} mondi su 3");
    }
}
