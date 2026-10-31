using System.Numerics;

namespace Alone.World;

/// <summary>
/// The furniture that moves (31 October 2026: "fosse possibile spostarle spingendole o tenendo il tasto E e muovendo il
/// mouse. Questo sia per i tavoli che per le sedie"): tables, chairs and stools of the buildings near by. Walked into they
/// slide before the body (<see cref="Push"/>); held with the action key the body stands still and the mouse moves them
/// (<see cref="Grab"/>, <see cref="Drag"/>, <see cref="Carry"/>). They stay upright, on their floor, in the room, and stop at whatever is solid;
/// what stands on a table goes with it. Their boxes are <see cref="Structures.Loose"/>: this class keeps them there.
/// Pure rules: the piece's place is <see cref="Building.Furniture"/>'s, what was moved is told to <see cref="Moved"/>.
/// </summary>
public sealed class Movables(Structures solid, Func<Building.Furnishing, (Vector3 Min, Vector3 Max)> boxOf)
{
    private const float PushSpeed = 1.3f, CarrySpeed = 5f, Touch = 0.05f, Lift = 0.04f, GrabSlack = 0.12f;
    private const float NearGrab = 2.2f, BehindCost = 0.5f; // (how far from the body a piece is taken without aiming; what being behind counts for, in metres at the most twice)
    private const float PerPixel = 0.005f, Slack = 0.2f, BodyClear = 0.08f, InFront = 0.3f; // (metres a pixel of the mouse; how far the mouse may run ahead of a piece stopped; how far it keeps from the body; how far ahead of the feet its middle stays)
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
    private Vector2 _wanted, _ahead, _right; // (where the mouse has taken it; the two ways it goes, fixed as it was taken: ahead of the body and to the right)

    /// <summary>A piece moved: its building and its number among the furniture (to be drawn there).</summary>
    public Action<Building, int>? Moved { get; set; }
    /// <summary>Whether something moved since last asked.</summary>
    public bool TakeChanged() { bool was = _changed; _changed = false; return was; }
    private bool _changed;
    /// <summary>Whether a piece is held with the action key.</summary>
    public bool Holding => _held is not null;
    /// <summary>The middle of the piece held, on its floor (none held: nothing).</summary>
    public Vector3? HeldAt => HeldIndex() is var k and >= 0 ? (_items[k].Min + _items[k].Max with { Y = _items[k].Min.Y }) / 2f : null;
    private int HeldIndex() => _held is { } held ? _items.FindIndex(t => t.Building == held.Building && t.Index == held.Index) : -1;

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
        if (_body is { } body)
        {
            // (What is already too near may still go away: only drawing nearer is refused, or a piece touching the body stuck.)
            float now = Vector2.Distance(Vector2.Clamp(body.At, Flat(t.Min), Flat(t.Max)), body.At);
            float then = Vector2.Distance(Vector2.Clamp(body.At, Flat(t.Min) + step, Flat(t.Max) + step), body.At);
            if (then < body.Radius && then < now) return false;
            float front = Vector2.Dot(Centre(t) - body.At, body.Ahead), after = Vector2.Dot(Centre(t) + step - body.At, body.Ahead);
            if (after < InFront && after < front) return false;
        }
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
        Take(best, feet);
        return true;
    }

    /// <summary>
    /// The action key pressed with nothing else at hand: the piece of the room nearest the body is taken hold of, without
    /// aiming at it, those on the side one looks at first (31 October 2026: "a causa dell'ambiente stretto continuo a non
    /// riuscire a toccare le sedie o gli oggetti che sono sotto un certo valore"). Whether one was.
    /// </summary>
    public bool GrabNear(Vector3 feet, Vector3 look)
    {
        var body = Flat(feet);
        var view = Flat(look);
        view = view == Vector2.Zero ? Vector2.UnitX : Vector2.Normalize(view);
        Item? best = null;
        float least = float.MaxValue;
        foreach (var t in _items)
        {
            // (On this floor, from inside the room: not through a wall or a ceiling.)
            if (MathF.Abs(t.Min.Y - feet.Y) > FloorAbove || !t.Building.InRoom(body, 0f)) continue;
            float away = Vector2.Distance(Vector2.Clamp(body, Flat(t.Min), Flat(t.Max)), body);
            if (away > NearGrab) continue;
            var off = Centre(t) - body;
            float behind = off.LengthSquared() > 1e-4f ? 1f - Vector2.Dot(view, Vector2.Normalize(off)) : 0f, score = away + BehindCost * behind;
            if (score < least) (best, least) = (t, score);
        }
        if (best is null) return false;
        Take(best, feet);
        return true;
    }

    private void Take(Item best, Vector3 feet)
    {
        _held = (best.Building, best.Index);
        _wanted = Centre(best);
        var off = Centre(best) - Flat(feet);
        _ahead = off.LengthSquared() > 1e-4f ? Vector2.Normalize(off) : Vector2.UnitX;
        _right = new Vector2(-_ahead.Y, _ahead.X);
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
    /// The mouse moved by <paramref name="pixels"/> with a piece held (31 October 2026: "si sposta seguendo un arco e non
    /// verticalmente o orizzontalmente a seconda del mio movimento"): up and down the screen ahead and back, left and right
    /// aside, in straight lines fixed as it was taken (it followed the view at first, and the view turns round the body).
    /// </summary>
    public void Drag(Vector2 pixels)
    {
        if (Holding) _wanted += (_right * pixels.X - _ahead * pixels.Y) * PerPixel;
    }

    /// <summary>The piece held goes where the mouse took it, stopping at what is solid and at the body, always ahead of it.</summary>
    public void Carry(Vector3 feet, float radius, float dt)
    {
        int k = HeldIndex();
        if (k < 0) { _held = null; return; }
        _body = (Flat(feet), radius + BodyClear, _ahead);
        var step = _wanted - Centre(_items[k]);
        float length = step.Length(), most = CarrySpeed * dt;
        Slide(k, length > most ? step / length * most : step);
        _body = null;
        // (Stopped by something, the mouse does not run on: turning back it answers at once.)
        var left = _wanted - Centre(_items[k]);
        if (left.Length() > Slack) _wanted = Centre(_items[k]) + Vector2.Normalize(left) * Slack;
    }
    private (Vector2 At, float Radius, Vector2 Ahead)? _body; // (the body a piece held keeps clear of)

    /// <summary>The action key let go.</summary>
    public void Release() => _held = null;
}
