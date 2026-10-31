using System.Numerics;

namespace Alone.World;

/// <summary>
/// The furniture a blow breaks (31 October 2026: "sedie, tavoli e botti possano essere spaccati"): chairs and stools, tables,
/// barrels and kegs, struck with the view on them, never through a wall or a floor. What stands on a table goes with it.
/// </summary>
public sealed class Smashing(Structures solid, Func<Building.Furnishing, (Vector3 Min, Vector3 Max)> boxOf, Func<IReadOnlyList<Building>> buildings)
{
    /// <summary>A piece a blow would land on: how far along the view, its box, its blows (with the axe) and the wood in it.</summary>
    public readonly record struct Target(Building Building, int Index, float Distance, Vector3 Min, Vector3 Max, int Blows, int Wood);

    /// <summary>What breaks has gone from these pieces of a building: the scene takes them out.</summary>
    public Action<Building, IReadOnlyList<int>>? Gone { get; set; }

    private const float AimSlack = 0.04f, OnTableBelow = 0.1f;

    /// <summary>The blows with the axe and the wood of a piece that breaks.</summary>
    public static (int Blows, int Wood)? Worth(string model) =>
        model == "chair" || model == "stool" ? (2, 1)
        : model.StartsWith("table") ? (4, 3)
        : model == "barrel_large" || model == "barrel_small_stack" ? (4, 3)
        : model.StartsWith("barrel") || model == "keg" ? (3, 2)
        : null;

    /// <summary>The piece the view is on, within <paramref name="reach"/>.</summary>
    public Target? Aimed(Vector3 eye, Vector3 look, float reach)
    {
        Target? best = null;
        foreach (var b in buildings())
        {
            if (Vector2.Distance(new(eye.X, eye.Z), new(b.Middle.X, b.Middle.Z)) > b.Reach2D + reach) continue;
            for (int i = 0; i < b.Furniture.Count; i++)
            {
                var f = b.Furniture[i];
                if (b.IsBroken(i) || Worth(f.Model) is not { } worth) continue;
                var (min, max) = boxOf(f);
                if (Along(eye, look, min - new Vector3(AimSlack), max + new Vector3(AimSlack)) is not { } along || along > reach || along >= (best?.Distance ?? float.MaxValue)) continue;
                if (solid.Hit(eye, eye + look * along) is not null) continue;
                best = new Target(b, i, along, min, max, worth.Blows, worth.Wood);
            }
        }
        return best;
    }

    /// <summary>The piece breaks, with what stands on it.</summary>
    public void Break(in Target target)
    {
        var gone = new List<int> { target.Index };
        var b = target.Building;
        for (int i = 0; i < b.Furniture.Count; i++)
        {
            var f = b.Furniture[i];
            if (i == target.Index || b.IsBroken(i) || f.At.Y < target.Max.Y - OnTableBelow) continue;
            if (f.At.X >= target.Min.X && f.At.X <= target.Max.X && f.At.Z >= target.Min.Z && f.At.Z <= target.Max.Z && f.At.Y < target.Max.Y + 0.5f) gone.Add(i);
        }
        foreach (int i in gone) b.Break(i);
        Gone?.Invoke(b, gone);
    }

    // How far along the ray it enters the box (slabs).
    private static float? Along(Vector3 from, Vector3 way, Vector3 min, Vector3 max)
    {
        float enter = 0f, leave = float.MaxValue;
        for (int axis = 0; axis < 3; axis++)
        {
            float o = from[axis], v = way[axis], lo = min[axis], hi = max[axis];
            if (MathF.Abs(v) < 1e-7f) { if (o < lo || o > hi) return null; continue; }
            float t0 = (lo - o) / v, t1 = (hi - o) / v;
            if (t0 > t1) (t0, t1) = (t1, t0);
            enter = MathF.Max(enter, t0);
            leave = MathF.Min(leave, t1);
        }
        return enter <= leave ? enter : null;
    }
}
