using System.Numerics;

namespace Alone.World;

/// <summary>
/// The furniture that moves (31 October 2026: "fosse possibile spostarle spingendole o tenendo il tasto E e muovendo il
/// mouse. Questo sia per i tavoli che per le sedie"): tables, chairs and stools of the buildings near by. Walked into they
/// slide before the body (<see cref="Push"/>); held with the action key they go to the point of their floor the view falls on
/// (<see cref="Grab"/>, <see cref="Carry"/>). They stay upright, on their floor, in the room, and stop at whatever is solid;
/// what stands on a table goes with it. Their boxes are <see cref="Structures.Loose"/>: this class keeps them there.
/// Pure rules: the piece's place is <see cref="Building.Furniture"/>'s, what was moved is told to <see cref="Moved"/>.
/// </summary>
public sealed class Movables(Structures solid, Func<Building.Furnishing, (Vector3 Min, Vector3 Max)> boxOf)
{
    private const float HoldFar = 2.8f, HoldClear = 0.35f; // (the most from the feet a piece is sent; how far past its half it keeps from them)
    private const float PushSpeed = 1.3f, CarrySpeed = 5f, Touch = 0.05f, Lift = 0.04f, GrabSlack = 0.12f, LetGo = Building.Reach + 1f;
    private const float FloorBelow = 0.3f, FloorAbove = 0.6f; // (the feet this near the floor a piece stands on: only then it is pushed)

    /// <summary>Whether a model of the furniture can be moved.</summary>
    public static bool Moves(string model) => model.StartsWith("chair") || model.StartsWith("table") || model.StartsWith("stool");

    private sealed class Item
    {
        public required Building Building;
        public required int Index;
        public required int[] Riders; // (what stands on it)
        public Vector3 Min, Max;
    }
    private readonly List<Item> _items = new();
    private (Building Building, int Index)? _held;
    private Vector2 _grip; // (where its middle is from the point of the floor looked at, as it was taken)

    /// <summary>A piece moved: its building and its number among the furniture (to be drawn there).</summary>
    public Action<Building, int>? Moved { get; set; }
    /// <summary>Whether something moved since last asked.</summary>
    public bool TakeChanged() { bool was = _changed; _changed = false; return was; }
    private bool _changed;
    /// <summary>Whether a piece is held with the action key.</summary>
    public bool Holding => _held is not null;

    /// <summary>The pieces of these buildings, where they are now, among what is solid.</summary>
    public void Refresh(IEnumerable<Building> buildings)
    {
        _items.Clear();
        solid.Loose.Clear();
        foreach (var b in buildings)
            for (int i = 0; i < b.Furniture.Count; i++)
            {
                if (!Moves(b.Furniture[i].Model)) continue;
                var (min, max) = boxOf(b.Furniture[i]);
                var inset = new Vector3(0.06f, 0f, 0.06f);
                (min, max) = (min + inset, max - inset);
                var riders = Enumerable.Range(0, b.Furniture.Count).Where(k => k != i && Rides(b.Furniture[k].At, min, max)).ToArray();
                _items.Add(new Item { Building = b, Index = i, Riders = riders, Min = min, Max = max });
                solid.Loose.Add(new Box(min, max));
            }
        if (_held is { } held && !_items.Any(t => t.Building == held.Building && t.Index == held.Index)) _held = null;
    }

    private static bool Rides(Vector3 at, Vector3 min, Vector3 max) =>
        at.Y > min.Y + 0.3f && at.Y < max.Y + 0.3f && at.X > min.X - 0.06f && at.X < max.X + 0.06f && at.Z > min.Z - 0.06f && at.Z < max.Z + 0.06f;

    private static Vector2 Flat(Vector3 p) => new(p.X, p.Z);
    private static Vector2 Centre(Item t) => Flat(t.Min + t.Max) / 2f;

    // Whether the piece can go by `step`: it keeps its middle in the room, and touches nothing solid but the floor it stands on.
    private bool Fits(int k, Vector2 step)
    {
        var t = _items[k];
        var by = new Vector3(step.X, 0f, step.Y);
        return t.Building.InRoom(Centre(t) + step) && !solid.Overlaps(t.Min + by + new Vector3(0f, Lift, 0f), t.Max + by, skipLoose: k);
    }

    // Goes by `step`, or along whichever of its two axes is free (sliding along a wall). Whether it moved.
    private bool Slide(int k, Vector2 step)
    {
        if (step.LengthSquared() < 1e-10f) return false;
        foreach (var way in (ReadOnlySpan<Vector2>)[step, new(step.X, 0f), new(0f, step.Y)])
        {
            if (way.LengthSquared() < 1e-10f || !Fits(k, way)) continue;
            var t = _items[k];
            var by = new Vector3(way.X, 0f, way.Y);
            (t.Min, t.Max) = (t.Min + by, t.Max + by);
            solid.Loose[k] = new Box(t.Min, t.Max);
            Shift(t, t.Index, by);
            foreach (int r in t.Riders) Shift(t, r, by);
            _changed = true;
            return true;
        }
        return false;
    }

    private void Shift(Item t, int index, Vector3 by)
    {
        t.Building.MoveFurniture(index, by);
        Moved?.Invoke(t.Building, index);
    }

    /// <summary>The body going along <paramref name="way"/> (flat, a unit vector or zero) with its feet at <paramref name="feet"/>: what it walks into slides on ahead of it.</summary>
    public void Push(Vector3 feet, Vector3 way, float radius, float dt)
    {
        var heading = Flat(way);
        if (heading == Vector2.Zero) return;
        for (int k = 0; k < _items.Count; k++)
        {
            var t = _items[k];
            if (_held == (t.Building, t.Index) || feet.Y < t.Min.Y - FloorBelow || feet.Y > t.Min.Y + FloorAbove) continue;
            var body = Flat(feet);
            var off = Vector2.Clamp(body, Flat(t.Min), Flat(t.Max)) - body;
            float away = off.Length();
            if (away > radius + Touch || away > 1e-4f && Vector2.Dot(heading, off / away) < 0.3f) continue;
            Slide(k, heading * PushSpeed * dt);
        }
    }

    /// <summary>The action key pressed: the piece the view falls on, within reach of the body, is taken hold of. Whether one was.</summary>
    public bool Grab(Vector3 feet, Vector3 eye, Vector3 look)
    {
        Item? best = null;
        float nearest = float.MaxValue;
        foreach (var t in _items)
        {
            if (Vector2.Distance(Flat(feet), Centre(t)) > Building.Reach + 0.5f || MathF.Abs(t.Min.Y - feet.Y) > Building.LampRise) continue;
            if (Along(eye, look, t.Min - new Vector3(GrabSlack), t.Max + new Vector3(GrabSlack)) is { } along && along < nearest) (best, nearest) = (t, along);
        }
        if (best is null) return false;
        _held = (best.Building, best.Index);
        _grip = Centre(best) - Aimed(feet, eye, look, best.Min.Y);
        return true;
    }

    // The point of the floor at `floor` the view falls on, within HoldFar of the feet (looking level or up: as far as that).
    private static Vector2 Aimed(Vector3 feet, Vector3 eye, Vector3 look, float floor)
    {
        var body = Flat(feet);
        var way = Flat(look);
        var point = look.Y < -0.01f && eye.Y > floor ? Flat(eye + look * ((floor - eye.Y) / look.Y)) : body + (way == Vector2.Zero ? Vector2.UnitX : Vector2.Normalize(way)) * HoldFar;
        var off = point - body;
        return off.Length() > HoldFar ? body + Vector2.Normalize(off) * HoldFar : point;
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

    /// <summary>
    /// The piece held goes to the point of its floor the view falls on (31 October 2026: "non riesco a spostare bene le sedie
    /// o il tavolo se non lateralmente": held at one distance from the body the mouse took it only round it): turning moves it
    /// aside, looking down brings it near, looking up sends it off, its height never changing. It keeps clear of the body,
    /// stops at what is solid, and is let go if left behind.
    /// </summary>
    public void Carry(Vector3 feet, Vector3 eye, Vector3 look, float dt)
    {
        if (_held is not { } held) return;
        int k = _items.FindIndex(t => t.Building == held.Building && t.Index == held.Index);
        if (k < 0) { _held = null; return; }
        var t = _items[k];
        var body = Flat(feet);
        var target = Aimed(feet, eye, look, t.Min.Y) + _grip;
        // (Clear of the body: past its own half and the body's radius; on the side it is on, if the view falls under the feet.)
        float least = MathF.Max(t.Max.X - t.Min.X, t.Max.Z - t.Min.Z) / 2f + HoldClear, from = (target - body).Length();
        if (from < least)
        {
            var side = from > 0.01f ? target - body : Centre(t) - body;
            target = body + Vector2.Normalize(side) * least;
        }
        var step = target - Centre(t);
        float length = step.Length(), most = CarrySpeed * dt;
        Slide(k, length > most ? step / length * most : step);
        if (Vector2.Distance(Centre(_items[k]), Flat(feet)) > LetGo) _held = null;
    }

    /// <summary>The action key let go.</summary>
    public void Release() => _held = null;
}
