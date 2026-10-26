using System.Numerics;
using Alone;
using Alone.Rendering;
using Alone.World;

static partial class Checks
{
    // The tower near the start (26 October 2026): from the seed, on dry levelled ground, its door
    // turned to the start; the right button opens it only near and aimed at it; shut it stops one in
    // the doorway, open one walks in and stands on the cobbles.
    public static void TowerNearTheStart()
    {
        foreach (int seed in new[] { 1337, 42, 2026 })
        {
            var terrain = new TerrainField(seed);
            var spawn = WorldScene.FindSpawn(terrain);
            var ancient = new AncientWorld(terrain, spawn, seed);
            terrain.Antiquities = ancient;
            var paths = new Footpaths(ancient.FirstTrail, ancient);
            bool Taken(float x, float z) => paths.Bare(x, z) > 0f || ancient.Covers(x, z);
            var tower = Tower.Place(terrain, spawn, Taken, seed);
            Require(tower is not null, $"seme {seed}: nessun posto per la torre");
            var again = Tower.Place(terrain, spawn, Taken, seed)!;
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
            void Rebuild() { architecture.Clear(); architecture.Add(tower.Pieces); if (tower.DoorShut) architecture.Add([tower.DoorBlock]); }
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
            Require(tower.Toggle(before, Eye(before), Vector3.Normalize(tower.DoorMiddle - Eye(before))), $"seme {seed}: la porta non si apre col destro");
            for (int i = 0; i < 60; i++) if (tower.Update(0.02f, out bool changed) && changed) Rebuild();
            Require(tower.Swing == 1f && !tower.DoorShut, $"seme {seed}: la porta non finisce di aprirsi");
            var inside = Walk(before, 1.7f);
            Require(Vector3.Dot(inside - tower.DoorMiddle, ahead) < -1.2f, $"seme {seed}: dalla porta aperta non si entra");
            Near(inside.Y, tower.Middle.Y + 0.1f, 0.05f, $"seme {seed}: dentro non si sta sull'acciottolato");
            // Shut again from inside.
            Require(tower.Toggle(inside, Eye(inside), Vector3.Normalize(tower.DoorMiddle - Eye(inside))), $"seme {seed}: da dentro la porta non si chiude");
            for (int i = 0; i < 60; i++) if (tower.Update(0.02f, out bool changed) && changed) Rebuild();
            Require(tower.DoorShut, $"seme {seed}: la porta non si richiude");
            // Nothing grows in it, and trees keep off.
            Require(tower.Covers(tower.Middle.X, tower.Middle.Z) && tower.Crowds(tower.Middle.X + 6f, tower.Middle.Z), $"seme {seed}: erba o alberi dentro la torre");
        }
    }
}
