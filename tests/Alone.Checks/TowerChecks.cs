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
            // In the room the view goes to the eyes, outside it does not.
            Require(tower.Indoors(inside) && tower.Indoors(tower.Middle) && !tower.Indoors(before), $"seme {seed}: dentro e fuori la stanza confusi");
            // The lean-to's roof stops one (the user walked through it), and one still walks under it.
            var boards = tower.Pieces.Where(p => p.Kind == PieceKind.Leaning && p.Solid).ToArray();
            Require(boards.Length > 8, $"seme {seed}: il tetto della tettoia non è di assi");
            var roof = boards[boards.Length / 2];
            Require(architecture.Inside(roof.A), $"seme {seed}: il tetto della tettoia si attraversa");
            Near(ground.Height(roof.A.X, roof.A.Z, tower.Middle.Y + 0.5f), tower.Middle.Y + 0.06f, 0.05f, $"seme {seed}: sotto la tettoia non si cammina");
            // No two corner stones through each other (two sets in each corner made a glitch).
            // (The stones standing in the outer corners, as boxes: a leaning one as its middle and half sizes, a little askew.)
            static Vector3 Reach(Piece p) => Vector3.Abs(Vector3.TransformNormal(Vector3.UnitX, p.Turn) * p.B.X) + Vector3.Abs(Vector3.TransformNormal(Vector3.UnitY, p.Turn) * p.B.Y) + Vector3.Abs(Vector3.TransformNormal(Vector3.UnitZ, p.Turn) * p.B.Z);
            bool AtCorner(Vector3 p) => MathF.Abs(MathF.Abs(p.X - tower.Middle.X) - Tower.Half) < 0.7f && MathF.Abs(MathF.Abs(p.Z - tower.Middle.Z) - Tower.Half) < 0.7f;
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
            // Drawn near, weathered, the tower stays under 150k triangles (252k once, with cuts along every axis).
            if (seed == 1337)
            {
                int triangles = StructureRenderer.Vertices(tower.Pieces, StructureRenderer.Finish.Weathered, tower.Middle.Y - 0.25f).Length / (13 * 3);
                Require(triangles < 150_000, $"la torre vicina è di {triangles} triangoli");
            }
            // An arrow loosed at the back wall sticks in it, where it meets it (28 October 2026: it flew through).
            if (seed == 1337)
            {
                using var trees = new TreeField(terrain, seed);
                var arrows = new Arrows();
                var mark = tower.Middle - ahead * Tower.Half + new Vector3(0f, 3f, 0f);
                var from = mark - ahead * 8f;
                arrows.Loose(from, Arrows.Aim(from, mark, 42f), 1f, 1f, aided: false);
                for (int i = 0; i < 50; i++) arrows.Update(0.02f, ground, trees, null, null, null);
                var seen = new List<ArrowView>();
                arrows.Collect(seen);
                Require(seen.Count == 1 && seen[0].Stuck, $"seme {seed}: la freccia non si pianta nel muro della torre");
                float depth = Vector3.Dot(seen[0].Position - tower.Middle, -ahead);
                Require(depth > Tower.Half - Tower.Wall && depth < Tower.Half + 0.6f && MathF.Abs(seen[0].Position.Y - mark.Y) < 0.6f,
                    $"seme {seed}: la freccia è piantata a {depth:0.00} m dal centro e a {seen[0].Position.Y - mark.Y:0.00} m dal segno");
            }
            // Round it a yard of bare, pale ground, its edge wandering (28 October 2026), the meadow beyond.
            paths.Buildings = [tower];
            // Its edge near the building in some places, farther in others; a darker yard within, its own edge
            // wandering too, always inside the pale one.
            float least = float.MaxValue, most = 0f, darkLeast = float.MaxValue, darkMost = 0f;
            for (int k = 0; k < 64; k++)
            {
                var way = new Vector2(MathF.Cos(k * MathF.Tau / 64f), MathF.Sin(k * MathF.Tau / 64f));
                float r = 0f, d = 0f;
                while (r < 25f && paths.Bare(tower.Middle.X + way.X * r, tower.Middle.Z + way.Y * r) > 0.5f) r += 0.1f;
                while (d < 25f && paths.Dark(tower.Middle.X + way.X * d, tower.Middle.Z + way.Y * d) > 0.5f) d += 0.1f;
                Require(d < r - 1f, $"seme {seed}: la parte scura arriva al bordo del piazzale ({d:0.0} e {r:0.0} m)");
                (least, most) = (MathF.Min(least, r), MathF.Max(most, r));
                (darkLeast, darkMost) = (MathF.Min(darkLeast, d), MathF.Max(darkMost, d));
            }
            Console.WriteLine($"        piazzale attorno alla torre da {least:0.0} a {most:0.0} m, la parte scura da {darkLeast:0.0} a {darkMost:0.0} m");
            Require(least > 4.5f && most < 14f && most - least > 4f && darkMost - darkLeast > 2f, $"seme {seed}: il piazzale non è abbastanza irregolare");
            Require(tower.YardWear(tower.Middle.X + 20f, tower.Middle.Z) == 0f && tower.YardVerge(tower.Middle.X + 20f, tower.Middle.Z) == 1f, $"seme {seed}: il piazzale arriva a 20 m");
            paths.Buildings = [];
            // Nothing grows in it, and trees keep off.
            Require(tower.Covers(tower.Middle.X, tower.Middle.Z) && tower.Crowds(tower.Middle.X + 6f, tower.Middle.Z), $"seme {seed}: erba o alberi dentro la torre");
        }
    }
}
