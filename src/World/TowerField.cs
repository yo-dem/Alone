using System.Collections.Concurrent;
using System.Numerics;

namespace Alone.World;

/// <summary>
/// The towers of the world (29 October 2026, step 3 of the user's plan: "varianti di questa torre sparse nella mappa",
/// "una ogni pochi minuti di cammino"): the world is cut into squares of <see cref="Cell"/> metres and the seed says
/// which of them holds a tower (<see cref="Chance"/>), of which model and variation (<see cref="TowerPlan.Vary"/>), and
/// where: beside an old path crossing the square (<see cref="Aside"/> off it, its door toward the path), on dry ground
/// gentle enough to level, kept <see cref="Margin"/> inside the square so all of it (site, yard, trees kept off) is
/// the square's own; none within <see cref="StartKeep"/> of the start (its own tower stands there). A square's tower is
/// worked out the first time anything asks about it, from any thread, and kept: the land levels itself under it
/// (<see cref="SiteAt"/>), the yards, grass, trees and stones know of it (<see cref="At"/>) whenever they are made, so
/// nothing grows inside one met later. Pure rules: drawing is the renderer's (WorldScene, near ones only). Every tower has a house or two by it
/// along a short lane ("attorno alle torri ci deve essere sempre almeno una o due casette": <see cref="Dwelling.Hamlet"/>, <see cref="HamletRule.Beside"/>):
/// a place with no room for one is passed over.
/// </summary>
public sealed class TowerField
{
    public const float Cell = 800f, Chance = 0.7f, Margin = 80f, StartKeep = 220f; // (560, 0.75 and 40 at first: one every 420 m or so, a minute and a little at a run; the user wanted one "ogni pochi minuti di cammino")
    private const float Aside = 17f, AsideMore = 7f; // (metres from the path's middle to the tower's, and up to this more)
    private const int Tries = 14;
    private readonly TerrainField _terrain;
    private readonly AncientWorld? _ancient;
    private readonly Func<float, float, bool> _taken;
    private readonly Func<float, float, float> _trail;
    private readonly int _seed;
    private readonly Vector2 _start;
    private readonly ConcurrentDictionary<(int X, int Z), Lazy<Settlement?>> _cells = new();
    private readonly ConcurrentQueue<Building> _made = new();

    /// <summary>A tower, its house or two, their lane and the ground levelled for them.</summary>
    public sealed record Settlement(Tower Tower, IReadOnlyList<Dwelling> Houses, Cobbled Lane, IReadOnlyList<TerrainField.FlatSite> Sites)
    {
        /// <summary>The tower and its houses.</summary>
        public IReadOnlyList<Building> Buildings { get; } = [Tower, .. Houses];
    }

    /// <param name="taken">Where none may stand (the paths, the clearings), as the ground is made.</param>
    /// <param name="trail">How bare a path is at a point (the lanes end on them).</param>
    public TowerField(TerrainField terrain, AncientWorld? ancient, Func<float, float, bool> taken, Func<float, float, float> trail, int seed, Vector2 start)
        => (_terrain, _ancient, _taken, _trail, _seed, _start) = (terrain, ancient, taken, trail, seed, start);

    /// <summary>Called once for each tower and house as it is worked out (from whichever thread asked): the game gives it what its stores kept.</summary>
    public Action<Building>? Made { get; set; }
    /// <summary>The towers and houses worked out so far.</summary>
    public IEnumerable<Building> Known => _made;

    /// <summary>The tower of the square (<paramref name="cx"/>, <paramref name="cz"/>), if it has one.</summary>
    public Tower? At(int cx, int cz) => Of(cx, cz)?.Tower;

    private Settlement? Of(int cx, int cz) =>
        _cells.GetOrAdd((cx, cz), key => new Lazy<Settlement?>(() => Make(key.X, key.Z), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
    private Settlement? Of(float x, float z) => Of((int)MathF.Floor(x / Cell), (int)MathF.Floor(z / Cell));
    /// <summary>The settlement of the square (x, z) is in, if any.</summary>
    public Settlement? SettlementAt(float x, float z) => Of(x, z);
    /// <summary>The tower and houses of the square (x, z) is in, if any.</summary>
    public IReadOnlyList<Building>? BuildingsAt(float x, float z) => Of(x, z)?.Buildings;

    /// <summary>The levelled sites of the tower and houses about (x, z), if any.</summary>
    public IReadOnlyList<TerrainField.FlatSite>? SitesAt(float x, float z) => Of(x, z)?.Sites;

    /// <summary>The towers whose middle is within <paramref name="reach"/> of (x, z) (those of the squares about it).</summary>
    public IEnumerable<Tower> Near(float x, float z, float reach)
    {
        for (int cz = (int)MathF.Floor((z - reach) / Cell); cz <= (int)MathF.Floor((z + reach) / Cell); cz++)
        for (int cx = (int)MathF.Floor((x - reach) / Cell); cx <= (int)MathF.Floor((x + reach) / Cell); cx++)
            if (At(cx, cz) is { } t && Vector2.DistanceSquared(new(t.Middle.X, t.Middle.Z), new(x, z)) < reach * reach)
                yield return t;
    }

    /// <summary>The towers and houses of the settlements whose tower is within <paramref name="reach"/> of (x, z).</summary>
    public IEnumerable<Building> BuildingsNear(float x, float z, float reach) => Near(x, z, reach).SelectMany(t => BuildingsAt(t.Middle.X, t.Middle.Z)!);

    private float Hash(int x, int z, int salt)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + z * 668265263 + _seed * 1274126177 + salt * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }
    }

    private Settlement? Make(int cx, int cz)
    {
        if (Hash(cx, cz, 1) >= Chance || _ancient is null) return null;
        float x0 = cx * Cell + Margin, z0 = cz * Cell + Margin, x1 = (cx + 1) * Cell - Margin, z1 = (cz + 1) * Cell - Margin;
        var middle = new Vector2((x0 + x1) / 2f, (z0 + z1) / 2f);
        var trails = new List<Trail>();
        _ancient.TrailsNear(middle, Cell / 2f, trails);
        var points = new List<(Vector2 At, Vector2 Along)>();
        foreach (var trail in trails)
            for (int i = 1; i < trail.Points.Count; i++)
            {
                var p = trail.Points[i];
                if (p.X > x0 && p.X < x1 && p.Y > z0 && p.Y < z1) points.Add((p, trail.Points[i] - trail.Points[i - 1]));
            }
        if (points.Count == 0) return null; // (only by the paths: where the skeletons walk, where one goes)
        var plan = TowerPlan.Vary((int)(Hash(cx, cz, 2) * 1_000_000f) + 1);
        for (int k = 0; k < Tries; k++)
        {
            var (on, along) = points[(int)(Hash(cx, cz, 10 + k) * points.Count) % points.Count];
            if (along.LengthSquared() < 1e-6f) continue;
            var across = Vector2.Normalize(new Vector2(-along.Y, along.X)) * (Hash(cx, cz, 40 + k) < 0.5f ? 1f : -1f);
            var at = on + across * (Aside + AsideMore * Hash(cx, cz, 70 + k));
            if (at.X < x0 || at.X > x1 || at.Y < z0 || at.Y > z1 || Vector2.Distance(at, _start) < StartKeep) continue;
            if (Tower.PlaceNear(_terrain, at, on, _taken, plan, search: 0f, natural: true, key: $"torre {cx} {cz}") is not { } tower) continue;
            int seed = (int)(Hash(cx, cz, 3) * 1_000_000f) + 1;
            if (Dwelling.Hamlet(_terrain, tower, _start, _taken, _trail, seed, DwellingPlan.Vary(seed), HamletRule.Beside) is not { } hamlet) continue;
            var settlement = new Settlement(tower, hamlet.Houses, hamlet.Lane, [tower.Site, .. hamlet.Houses.Select(h => h.Site), .. hamlet.Ground]);
            foreach (var b in settlement.Buildings)
            {
                _made.Enqueue(b);
                Made?.Invoke(b);
            }
            return settlement;
        }
        return null;
    }
}
