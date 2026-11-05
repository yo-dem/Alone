using System.Numerics;
using Alone;
using Alone.Rendering;
using Alone.World;

static partial class Checks
{
    // No holes in the towers (31 October 2026, with a screenshot of the sky through the side of a doorway: "controlla sia tra le
    // porte sia sui soffitti o i pavimenti o le pareti tutte"). Rays are shot through the drawn mesh, both sides of its triangles
    // as they are drawn, from the rooms, the top and all round, at the edges and faces of every wall: one that gets
    // out where it crosses solid walling, with drawn stone either side of it, went through a crack.
    public static void TowerHoles()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        var plans = new List<TowerPlan> { TowerPlan.Bastion, TowerPlan.Lookout, TowerPlan.Garrison, TowerPlan.Farm, TowerPlan.Ruined };
        
        const int Grazes = 4;
        long rays = 0;
        int holes = 0;
        var report = new List<string>();
        foreach (var plan in plans)
        {
            var tower = Tower.PlaceNear(terrain, spawn + new Vector2(34f, 0f), spawn, (_, _) => false, plan, 24f)!;
            var bare = new Structures();
            bare.Add(tower.Pieces.Where(p => p.Kind == PieceKind.Box && p.Solid && p.Side.Stone is not (Stone.Grain or Stone.Timber) && p.B.X - p.A.X >= 0.2f && p.B.Y - p.A.Y >= 0.2f && p.B.Z - p.A.Z >= 0.2f)); // (the walling, not fences and rails, between which rays do pass)
            var mesh = new DrawnMesh(StructureRenderer.Vertices(tower.Pieces, StructureRenderer.Finish.Weathered, tower.Middle.Y - 0.25f));
            var eyes = new List<Vector3>();
            for (int floor = 0; floor <= plan.Floors; floor++)
            {
                float y = tower.Middle.Y + tower.FloorAt(floor) + 1.5f;
                foreach (var (dx, dz) in (ReadOnlySpan<(float, float)>)[(0f, 0f), (-1f, 0f), (1f, 0f), (0f, -1f), (0f, 1f)])
                    eyes.Add(tower.Middle + new Vector3(dx, 0f, dz) with { Y = 0f } + Vector3.UnitY * (y - tower.Middle.Y));
            }
            if (tower.Terrace is { } terrace) eyes.Add(terrace + Vector3.UnitY * 1.5f);
            for (int i = 0; i < 8; i++)
            {
                float a = i * MathF.Tau / 8f, far = tower.Half + 3f;
                foreach (float y in (ReadOnlySpan<float>)[1.5f, tower.Top * 0.6f])
                    eyes.Add(tower.Middle + new Vector3(far * MathF.Cos(a), y, far * MathF.Sin(a)));
            }
            var everything = new Structures();
            everything.Add(tower.Pieces.Select(p => p with { Solid = true }));
            eyes.RemoveAll(e => everything.Overlaps(e - new Vector3(0.3f), e + new Vector3(0.3f))); // (from inside a stair or a wall nothing is seen)
            var aims = new List<Vector3>();
            foreach (var piece in tower.Pieces)
            {
                if (piece.Kind != PieceKind.Box || !piece.Solid) continue;
                Vector3 min = piece.A, max = piece.B, size = max - min;
                if (MathF.Max(size.X, MathF.Max(size.Y, size.Z)) < 0.4f) continue;
                // (Its edges, closely, a hair out of them.)
                for (int axis = 0; axis < 3; axis++)
                    for (int c = 0; c < 4; c++)
                    {
                        int a1 = (axis + 1) % 3, a2 = (axis + 2) % 3, steps = Math.Min(60, (int)(size[axis] / 0.1f) + 1);
                        for (int s = 0; s <= steps; s++)
                        {
                            var p = min;
                            p[axis] = min[axis] + size[axis] * s / steps;
                            p[a1] = (c & 1) == 0 ? min[a1] + 0.015f : max[a1] - 0.015f;
                            p[a2] = (c & 2) == 0 ? min[a2] + 0.015f : max[a2] - 0.015f;
                            aims.Add(p);
                        }
                    }
            }
            var found = new Dictionary<(int, int, int), int>();
            rays += eyes.Count * aims.Count;
            var escaped = new System.Collections.Concurrent.ConcurrentBag<(Vector3 Eye, Vector3 Way)>();
            Parallel.ForEach(eyes, eye =>
            {
                foreach (var aim in aims)
                {
                    var way = Vector3.Normalize(aim - eye);
                    if (!mesh.Stops(eye, way)) escaped.Add((eye, way));
                }
            });
            foreach (var (eye, way) in escaped)
                {
                    if (way.Y < -0.3f) continue; // (down into the ground, where the mesh stops: the land is there)
                    // (Deep in the walling, 1.5 cm clear of its faces every way: a ray grazing the side of a pier along the open fence beside it,
                    // 7 mm inside the pier's box, saw the sky past the fence rightly, 5 November 2026.)
                    if (bare.Hit(eye, eye + way * 60f) is not { } wall || wall.Y < tower.Middle.Y + 0.45f || !DeepIn(bare, wall + way * 0.3f + Vector3.UnitY * 0.15f)) continue;
                    var u = Vector3.Normalize(Vector3.Cross(way, MathF.Abs(way.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY)) * 0.05f;
                    var v = Vector3.Normalize(Vector3.Cross(way, u)) * 0.05f;
                    // (At least 6 mm wide: a hair between two faces that share an edge does not show.)
                    var (u1, v1) = (u * 0.06f, v * 0.06f);
                    if (mesh.Stops(eye + u1, way) && mesh.Stops(eye - u1, way) || mesh.Stops(eye + v1, way) && mesh.Stops(eye - v1, way)) continue;
                    if (!(mesh.Stops(eye + u, way) && mesh.Stops(eye - u, way)) && !(mesh.Stops(eye + v, way) && mesh.Stops(eye - v, way))) continue;
                    var at = wall - tower.Middle;
                    var key = ((int)MathF.Floor(at.X * 2f), (int)MathF.Floor(at.Y * 2f), (int)MathF.Floor(at.Z * 2f));
                    found[key] = found.GetValueOrDefault(key) + 1;
                }
            foreach (var key in found.Keys.Where(k => found[k] < Grazes).ToList()) found.Remove(key); // (a crack lets many rays through; one alone grazed a bent corner)
            holes += found.Count;
            foreach (var (key, count) in found.OrderByDescending(f => f.Value).Take(6))
                report.Add($"{plan.Name} {plan.Seed}: a {key.Item1 / 2f:0.0} {key.Item2 / 2f:0.0} {key.Item3 / 2f:0.0}, {count} raggi");
        }
        foreach (string line in report.Take(40)) Console.WriteLine("      " + line);
        Console.WriteLine($"      {rays / 1000000f:0.0} milioni di raggi, {holes} punti con un buco");
        Require(holes == 0, $"{holes} punti delle torri con un buco");
    }

    private static bool DeepIn(Structures walling, Vector3 q)
    {
        const float m = 0.015f;
        return walling.Inside(q) && walling.Inside(q + new Vector3(m, 0f, 0f)) && walling.Inside(q - new Vector3(m, 0f, 0f))
            && walling.Inside(q + new Vector3(0f, 0f, m)) && walling.Inside(q - new Vector3(0f, 0f, m));
    }

    /// <summary>In the houses, from the middle of each room: the floor reaches the walls, and nothing shows through the ceiling or along its edges.</summary>
    public static void DwellingsWhole()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        var ancient = new AncientWorld(terrain, spawn, 1337);
        terrain.Antiquities = ancient;
        var paths = new Footpaths(ancient.FirstTrail, ancient);
        bool Taken(float x, float z) => paths.Bare(x, z) > 0f || ancient.Covers(x, z);
        var tower = Tower.Place(terrain, spawn, Taken, 1337)!;
        foreach (var plan in new[] { DwellingPlan.Trial, DwellingPlan.Trial with { Floors = 1, Veranda = false } })
        {
            var home = Dwelling.Hamlet(terrain, tower, spawn, Taken, paths.TrailBare, 1337, plan)!.Value.Houses[0];
            var mesh = new DrawnMesh(StructureRenderer.Vertices(home.Pieces, StructureRenderer.Finish.Weathered, home.Middle.Y - 0.25f));
            float inX = plan.Half - Dwelling.Wall, near = Dwelling.Wall, far = plan.Depth - Dwelling.Wall;
            for (int k = 0; k < plan.Floors; k++)
            {
                float floor = k == 0 ? 0.1f : Dwelling.FloorTop, ceiling = k == 0 && plan.Floors == 2 ? Dwelling.FloorTop - 0.09f : home.Eaves;
                var eye = home.InWorldAt(new Vector3(0f, floor + 1.5f, plan.Depth / 2f));
                void Sees(float x, float y, float z, float slack, string what)
                {
                    var way = home.InWorldAt(new Vector3(x, y, z)) - eye;
                    float length = way.Length(), hit = mesh.Nearest(eye, way / length);
                    Require(hit < length + slack, $"{what}, piano {k}, a {x:0.00} {z:0.00}: {hit - length:0.00} m oltre");
                }
                for (float a = -inX + 0.15f; a < inX - 0.1f; a += 0.1f)
                    foreach (float z in (ReadOnlySpan<float>)[near, far])
                    {
                        if (!(k == 0 && z == near && MathF.Abs(a - Dwelling.DoorX) < 0.9f)) Sees(a, floor - 0.005f, z, 0.025f, "il pavimento non arriva al muro");
                        Sees(a, ceiling + 0.02f, z, 0.06f, "si vede oltre il soffitto, lungo il muro");
                    }
                for (float a = near + 0.15f; a < far - 0.1f; a += 0.1f)
                    foreach (float x in (ReadOnlySpan<float>)[-inX, inX])
                    {
                        if (!(k == 1 && x < 0f && MathF.Abs(a - home.UpDoorZ) < 0.7f)) Sees(x, floor - 0.005f, a, 0.025f, "il pavimento non arriva al muro");
                        Sees(x, ceiling + 0.02f, a, 0.06f, "si vede oltre il soffitto, lungo il muro");
                    }
                for (float x = -inX + 0.05f; x < inX; x += 0.043f)
                    for (float z = near + 0.05f; z < far; z += 0.11f)
                        Sees(x, ceiling + 0.02f, z, 0.06f, "si vede oltre il soffitto");
            }
        }
    }

    /// <summary>Round every room above, what is seen at the foot of a wall is the floor's own edge, never past the wall's face (the ledge or the joint under it).</summary>
    public static void FloorsReachTheWalls()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        foreach (var plan in new[] { TowerPlan.Bastion, TowerPlan.Lookout, TowerPlan.Garrison, TowerPlan.Farm, TowerPlan.Ruined })
        {
            var tower = Tower.PlaceNear(terrain, spawn + new Vector2(34f, 0f), spawn, (_, _) => false, plan, 24f)!;
            var mesh = new DrawnMesh(StructureRenderer.Vertices(tower.Pieces, StructureRenderer.Finish.Weathered, tower.Middle.Y - 0.25f));
            float face = tower.Half - 0.8f; // (the rooms' inner faces, from the middle; past them by up to 1.6 cm with the stones' bending, by 4.5 without the floor's edge)
            for (int k = 1; k <= plan.Floors; k++)
            {
                float y = tower.Middle.Y + tower.FloorAt(k);
                var eye = tower.Middle with { Y = y + 1.5f };
                for (float a = -face + 0.2f; a < face - 0.1f; a += 0.1f)
                    foreach (var foot in (ReadOnlySpan<Vector2>)[new(a, face), new(a, -face), new(face, a), new(-face, a)])
                    {
                        var aim = new Vector3(tower.Middle.X + foot.X, y - 0.005f, tower.Middle.Z + foot.Y);
                        var way = aim - eye;
                        float length = way.Length(), hit = mesh.Nearest(eye, way / length);
                        Require(hit < length + 0.025f, $"{plan.Name}, piano {k}: a {foot.X:0.0} {foot.Y:0.0} il pavimento non arriva al muro ({hit - length:0.00} m oltre)");
                    }
            }
        }
    }

    // The triangles in cells of half a metre, the rays walked through them.
    private sealed class DrawnMesh
    {
        private const int Floats = 13;
        private const float Cell = 0.5f;
        private readonly Vector3[] _points;
        private readonly Dictionary<(int, int, int), List<int>> _cells = new();
        private readonly Vector3 _min = new(float.MaxValue), _max = new(float.MinValue);

        public DrawnMesh(float[] vertices)
        {
            _points = new Vector3[vertices.Length / Floats];
            for (int i = 0; i < _points.Length; i++)
            {
                _points[i] = new Vector3(vertices[i * Floats], vertices[i * Floats + 1], vertices[i * Floats + 2]);
                (_min, _max) = (Vector3.Min(_min, _points[i]), Vector3.Max(_max, _points[i]));
            }
            for (int t = 0; t + 2 < _points.Length; t += 3)
            {
                var lo = Vector3.Min(_points[t], Vector3.Min(_points[t + 1], _points[t + 2]));
                var hi = Vector3.Max(_points[t], Vector3.Max(_points[t + 1], _points[t + 2]));
                var (a, b) = (Key(lo), Key(hi));
                for (int x = a.Item1; x <= b.Item1; x++)
                    for (int y = a.Item2; y <= b.Item2; y++)
                        for (int z = a.Item3; z <= b.Item3; z++)
                        {
                            if (!_cells.TryGetValue((x, y, z), out var list)) _cells[(x, y, z)] = list = new List<int>();
                            list.Add(t);
                        }
            }
        }

        private static (int, int, int) Key(Vector3 p) => ((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Y / Cell), (int)MathF.Floor(p.Z / Cell));

        /// <summary>How far along a ray the first triangle is, of them all (slow: for a few rays).</summary>
        public float Nearest(Vector3 from, Vector3 way)
        {
            float best = float.MaxValue;
            for (int t = 0; t + 2 < _points.Length; t += 3)
            {
                Vector3 a = _points[t], e1 = _points[t + 1] - a, e2 = _points[t + 2] - a, h = Vector3.Cross(way, e2);
                float det = Vector3.Dot(e1, h);
                if (MathF.Abs(det) < 1e-9f) continue;
                var s = from - a;
                float u = Vector3.Dot(s, h) / det;
                if (u is < 0f or > 1f) continue;
                var q = Vector3.Cross(s, e1);
                float v = Vector3.Dot(way, q) / det, d = Vector3.Dot(e2, q) / det;
                if (v >= 0f && u + v <= 1f && d > 0f) best = MathF.Min(best, d);
            }
            return best;
        }

        /// <summary>Whether a ray meets a triangle.</summary>
        public bool Stops(Vector3 from, Vector3 way)
        {
            // (Enters the mesh's box, then cell by cell, none skipped.)
            float enter = 0f, leave = 100f;
            for (int axis = 0; axis < 3; axis++)
            {
                if (MathF.Abs(way[axis]) < 1e-7f) { if (from[axis] < _min[axis] || from[axis] > _max[axis]) return false; continue; }
                float t0 = (_min[axis] - from[axis]) / way[axis], t1 = (_max[axis] - from[axis]) / way[axis];
                if (t0 > t1) (t0, t1) = (t1, t0);
                (enter, leave) = (MathF.Max(enter, t0), MathF.Min(leave, t1));
            }
            if (enter > leave) return false;
            var at = from + way * (enter + 1e-4f);
            var (x, y, z) = Key(at);
            Vector3 step = new(MathF.Sign(way.X), MathF.Sign(way.Y), MathF.Sign(way.Z)), next = default, delta = default;
            int[] cell = [x, y, z];
            for (int axis = 0; axis < 3; axis++)
            {
                if (step[axis] == 0f) { next[axis] = float.MaxValue; delta[axis] = float.MaxValue; continue; }
                float border = (cell[axis] + (step[axis] > 0f ? 1 : 0)) * Cell;
                next[axis] = enter + (border - at[axis]) / way[axis];
                delta[axis] = Cell / MathF.Abs(way[axis]);
            }
            for (float t = enter; t <= leave;)
            {
                if (_cells.TryGetValue((cell[0], cell[1], cell[2]), out var list))
                    foreach (int i in list) if (Front(from, way, _points[i], _points[i + 1], _points[i + 2])) return true;
                int axis = next.X < next.Y ? (next.X < next.Z ? 0 : 2) : (next.Y < next.Z ? 1 : 2);
                t = next[axis];
                next[axis] += delta[axis];
                cell[axis] += (int)step[axis];
            }
            return false;
        }

        private static bool Front(Vector3 from, Vector3 way, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 e1 = b - a, e2 = c - a, h = Vector3.Cross(way, e2);
            float det = Vector3.Dot(e1, h);
            if (MathF.Abs(det) < 1e-9f) return false; // (both sides: StructureRenderer draws them)
            float f = 1f / det;
            var s = from - a;
            float u = f * Vector3.Dot(s, h);
            if (u < -1e-4f || u > 1.0001f) return false;
            var q = Vector3.Cross(s, e1);
            float v = f * Vector3.Dot(way, q);
            if (v < -1e-4f || u + v > 1.0001f) return false;
            return f * Vector3.Dot(e2, q) > 0f;
        }
    }
}
