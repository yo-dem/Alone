using System.Numerics;
using Alone.Rendering;
using Alone.World;

static partial class Checks
{
    // No two faces of a building fighting for the same place (3 November 2026, the band of a house's upper floor across the threshold of its door,
    // flickering in stripes: "fa in modo che non possano mai capitare glitch con superfici che si alternano o si compenetrano"): of two pieces, no
    // faces looking the same way, all but parallel, overlapping, that lie within a few millimetres of each other or cross where they overlap,
    // unless what overlaps is buried in the walling. Every kind of tower and house, its doors shut, the hamlets' houses with their details.
    public static void NoFightingFaces()
    {
        int buildings = 0, total = 0;
        foreach (var b in SurfaceBuildings())
        {
            var hits = FightingFaces([b.Pieces, .. b.Doors.Select(d => d.Pieces)], b.Middle.Y - 0.25f);
            buildings++;
            total += hits.Count;
            foreach (var (at, a, c) in hits.Take(Environment.GetEnvironmentVariable("ALONE_CHECK_ALL") == "1" ? 1000 : 3))
                Console.WriteLine($"        {b.GetType().Name} a {b.Middle.X:0} {b.Middle.Z:0}, {at.X:0.00} {at.Y:0.00} {at.Z:0.00}: {a} | {c}");
        }
        Console.WriteLine($"        {buildings} edifici guardati");
        Require(total == 0, $"{total} punti con due superfici sovrapposte in {buildings} edifici");
    }

    private static IEnumerable<Building> SurfaceBuildings()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        var ancient = new AncientWorld(terrain, spawn, 1337);
        terrain.Antiquities = ancient;
        var paths = new Footpaths(ancient.FirstTrail, ancient);
        bool Taken(float x, float z) => paths.Bare(x, z) > 0f || ancient.Covers(x, z);
        var first = Tower.Place(terrain, spawn, Taken, 1337)!;
        var under = Dwelling.Hamlet(terrain, first, spawn, Taken, paths.TrailBare, 1337, DwellingPlan.Trial)!.Value;
        yield return first; // (with the hamlet's walls)
        foreach (var h in under.Houses) yield return h;
        foreach (var plan in TowerPlan.Models.Concat(Enumerable.Range(1, 24).Select(TowerPlan.Vary)))
            if (Tower.Place(terrain, spawn, Taken, 1337, plan) is { } tower) yield return tower;
        for (int seed = 1; seed <= 16; seed++)
            if (Dwelling.Hamlet(terrain, first, spawn, Taken, paths.TrailBare, seed, DwellingPlan.Vary(seed), HamletRule.Beside) is { } beside)
                foreach (var h in beside.Houses) yield return h;
    }

    private readonly record struct Face3(Vector3 A, Vector3 B, Vector3 C, Vector3 N, int Piece, float Tint, int Stone, Vector2 Ua, Vector2 Ub, Vector2 Uc)
    {
        // (The picture's place at a point of the face.)
        public Vector2 Uv(Vector3 p)
        {
            Vector3 e0 = B - A, e1 = C - A, d = p - A;
            float d00 = Vector3.Dot(e0, e0), d01 = Vector3.Dot(e0, e1), d11 = Vector3.Dot(e1, e1), d20 = Vector3.Dot(d, e0), d21 = Vector3.Dot(d, e1), den = d00 * d11 - d01 * d01;
            float v = (d11 * d20 - d01 * d21) / den, w = (d00 * d21 - d01 * d20) / den;
            return Ua * (1f - v - w) + Ub * v + Uc * w;
        }
    }

    // The places where two pieces' faces fight: where, and the two pieces' kinds.
    private static List<(Vector3 At, string A, string B)> FightingFaces(List<IReadOnlyList<Piece>> groups, float below)
    {
        const float Cell = 0.5f, MostAngle = 0.99985f, LeastArea = 0.0004f, Near = 0.0004f;
        var faces = new List<Face3>();
        // (Each piece on its own, swollen as drawn, StructureRenderer.Swells; the plain mesh: the rounding near and the coarse cut far follow it.)
        var pieces = new List<Piece>();
        foreach (var g in groups)
        {
            var swells = StructureRenderer.Swells(g);
            for (int gi = 0; gi < g.Count; gi++)
            {
            int i = pieces.Count;
            pieces.Add(g[gi]);
            var v = StructureRenderer.Vertices([StructureRenderer.Swollen(g[gi], swells[gi])], Environment.GetEnvironmentVariable("SURF_NEAR") == "1" ? StructureRenderer.Finish.Weathered : StructureRenderer.Finish.Plain, below, swell: false);
            for (int k = 0; k + 39 <= v.Length; k += 39)
            {
                Vector3 a = new(v[k], v[k + 1], v[k + 2]), b = new(v[k + 13], v[k + 14], v[k + 15]), c = new(v[k + 26], v[k + 27], v[k + 28]);
                var n = Vector3.Cross(b - a, c - a);
                if (n.Length() < 1e-6f) continue;
                faces.Add(new(a, b, c, Vector3.Normalize(n), i, v[k + 6], (int)v[k + 12], new(v[k + 10], v[k + 11]), new(v[k + 23], v[k + 24]), new(v[k + 36], v[k + 37])));
            }
            }
        }
        var grid = new Dictionary<(int, int, int), List<int>>();
        for (int f = 0; f < faces.Count; f++)
        {
            var (lo, hi) = Bounds(faces[f]);
            for (int x = (int)MathF.Floor(lo.X / Cell); x <= (int)MathF.Floor(hi.X / Cell); x++)
            for (int y = (int)MathF.Floor(lo.Y / Cell); y <= (int)MathF.Floor(hi.Y / Cell); y++)
            for (int z = (int)MathF.Floor(lo.Z / Cell); z <= (int)MathF.Floor(hi.Z / Cell); z++)
            {
                if (!grid.TryGetValue((x, y, z), out var list)) grid[(x, y, z)] = list = [];
                list.Add(f);
            }
        }
        var cover = new Structures();
        cover.Add(groups[0].Where(p => p.Kind is PieceKind.Box or PieceKind.ArchWall or PieceKind.RoundWall).Select(p => p with { Solid = true }));
        bool Blocked(Vector3 from, Vector3 way)
        {
            const float Reach = 1f;
            var tested = new HashSet<int>();
            for (float t = 0f; t <= Reach + Cell; t += Cell * 0.5f)
            {
                var c = from + way * MathF.Min(t, Reach);
                if (!grid.TryGetValue(((int)MathF.Floor(c.X / Cell), (int)MathF.Floor(c.Y / Cell), (int)MathF.Floor(c.Z / Cell)), out var near)) continue;
                foreach (int f in near)
                {
                    if (!tested.Add(f)) continue;
                    var g = faces[f];
                    // (Möller-Trumbore, either side.)
                    Vector3 e1 = g.B - g.A, e2 = g.C - g.A, h = Vector3.Cross(way, e2);
                    float det = Vector3.Dot(e1, h);
                    if (MathF.Abs(det) < 1e-9f) continue;
                    var s = from - g.A;
                    float uu = Vector3.Dot(s, h) / det;
                    if (uu < 0f || uu > 1f) continue;
                    var qq = Vector3.Cross(s, e1);
                    float vv = Vector3.Dot(way, qq) / det;
                    if (vv < 0f || uu + vv > 1f) continue;
                    float hit = Vector3.Dot(e2, qq) / det;
                    if (hit > 0f && hit < Reach) return true;
                }
            }
            return false;
        }
        var hits = new List<(Vector3, string, string)>();
        var seen = new HashSet<(int, int)>();
        var places = new HashSet<(int, int, int)>();
        foreach (var list in grid.Values)
            for (int i = 0; i < list.Count; i++)
            for (int j = i + 1; j < list.Count; j++)
            {
                Face3 p = faces[list[i]], q = faces[list[j]];
                if (p.Piece == q.Piece || p.Stone == q.Stone || Vector3.Dot(p.N, q.N) < MostAngle || !seen.Add((Math.Min(list[i], list[j]), Math.Max(list[i], list[j])))) continue;
                var (plo, phi) = Bounds(p); var (qlo, qhi) = Bounds(q);
                if (plo.X > qhi.X + Near || qlo.X > phi.X + Near || plo.Y > qhi.Y + Near || qlo.Y > phi.Y + Near || plo.Z > qhi.Z + Near || qlo.Z > phi.Z + Near) continue;
                // (On p's plane: q's triangle cut by p's, then how far q lies off p over what they share.)
                var u = Vector3.Normalize(p.B - p.A); var w = Vector3.Cross(p.N, u);
                Vector2 Flat(Vector3 r) => new(Vector3.Dot(r - p.A, u), Vector3.Dot(r - p.A, w));
                var shared = Clip([Flat(q.A), Flat(q.B), Flat(q.C)], [Flat(p.A), Flat(p.B), Flat(p.C)]);
                if (shared.Count < 3 || Area(shared) < LeastArea) continue;
                float dq = Vector3.Dot(q.N, q.A), lowest = float.MaxValue, highest = float.MinValue, nearest = float.MaxValue;
                foreach (var s in shared)
                {
                    var on = p.A + u * s.X + w * s.Y;
                    float off = (dq - Vector3.Dot(q.N, on)) / Vector3.Dot(q.N, p.N);
                    (lowest, highest, nearest) = (MathF.Min(lowest, off), MathF.Max(highest, off), MathF.Min(nearest, MathF.Abs(off)));
                }
                // (Within a degree of each other and crossing where they overlap: the rounding cuts the two differently and they weave in and out; or
                // closer than Near, where the depth cannot tell them apart from some 20 m.)
                if (nearest > Near && (lowest > 0f || highest < 0f)) continue;
                var middle = shared.Aggregate(Vector2.Zero, (m, s) => m + s) / shared.Count;
                var at = p.A + u * middle.X + w * middle.Y;
                if (cover.Inside(at + p.N * 0.02f)) continue; // (buried)
                if (p.N.Y < -0.9f && at.Y < below + 0.01f) continue; // (the feet cut in the levelled ground)
                // (Covered: something else stands within a metre before it, a roof's slates over its boards.)
                if (Blocked(at + p.N * (MathF.Max(MathF.Abs(lowest), MathF.Abs(highest)) + 0.005f), p.N)) continue;
                // (Of one picture, slates over slates and boards over boards, laid overlapping a hair askew on purpose, are left be: what weaves
                // there is a shade of the same picture. Between two pictures, wood on stone, stone on another stone, it shows.)
                if (p.Piece == q.Piece || p.Stone == q.Stone) continue; // (one piece's own faces; the same picture, see above)
                if (places.Add(((int)MathF.Round(at.X * 5f), (int)MathF.Round(at.Y * 5f), (int)MathF.Round(at.Z * 5f))))
                    hits.Add((at, $"{Show(pieces[p.Piece])} (faccia verso {p.N.X:0.00} {p.N.Y:0.00} {p.N.Z:0.00}, scarto {lowest * 1000f:0.0}..{highest * 1000f:0.0} mm)", Show(pieces[q.Piece])));
            }
        return hits;
    }

    private static string Show(Piece x) => $"{x.Kind} {x.Side.Stone} A {x.A.X:0.000} {x.A.Y:0.000} {x.A.Z:0.000} B {x.B.X:0.000} {x.B.Y:0.000} {x.B.Z:0.000} r {x.R0:0.00} {x.R1:0.00} ax {x.Axis} solid {x.Solid}";
    private static (Vector3, Vector3) Bounds(Face3 f) => (Vector3.Min(f.A, Vector3.Min(f.B, f.C)), Vector3.Max(f.A, Vector3.Max(f.B, f.C)));

    // A convex polygon cut by a convex polygon (Sutherland-Hodgman), either turning.
    private static List<Vector2> Clip(List<Vector2> subject, List<Vector2> by)
    {
        float turn = MathF.Sign(Cross(by[1] - by[0], by[2] - by[0]));
        var output = subject;
        for (int e = 0; e < by.Count && output.Count > 0; e++)
        {
            Vector2 a = by[e], b = by[(e + 1) % by.Count];
            var input = output;
            output = [];
            for (int i = 0; i < input.Count; i++)
            {
                Vector2 cur = input[i], prev = input[(i + input.Count - 1) % input.Count];
                float dc = turn * Cross(b - a, cur - a), dp = turn * Cross(b - a, prev - a);
                if (dc >= 0f)
                {
                    if (dp < 0f) output.Add(prev + (cur - prev) * (dp / (dp - dc)));
                    output.Add(cur);
                }
                else if (dp >= 0f) output.Add(prev + (cur - prev) * (dp / (dp - dc)));
            }
        }
        return output;
    }
    private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;
    private static float Area(List<Vector2> poly)
    {
        float sum = 0f;
        for (int i = 0; i < poly.Count; i++) sum += Cross(poly[i], poly[(i + 1) % poly.Count]);
        return MathF.Abs(sum) / 2f;
    }
}
