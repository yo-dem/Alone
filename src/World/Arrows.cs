using System.Numerics;

namespace Alone.World;

/// <summary>An arrow to draw: where it is, the way it points, whether it has stuck.</summary>
public readonly record struct ArrowView(int Id, Vector3 Position, Vector3 Direction, bool Stuck);

/// <summary>
/// The bow's arrows (21 October 2026): they fly under gravity and the air's drag (<see cref="Drag"/>), in short steps so none passes
/// through a body; the first skeleton on the way takes the shot (<see cref="Skeletons.Shot"/>: harm,
/// recoil, its guard, as the sword's), the ground, a trunk or a block holds them, stuck (for 12 s at first).
/// Pure; not saved (a gesture of the moment, as the sparks).
/// Since the same day's evening (the user's wish) the quiver holds <see cref="QuiverSize"/> 10: an
/// arrow loosed is one fewer, one stuck stays where it is until the player passes within
/// <see cref="GatherReach"/>, when it flies to them and back into the quiver (as the cubes of the
/// broken blocks once did); one that strikes a skeleton drops off it to the ground, one lost in
/// the sky comes back on its own; one that strikes a pig sticks in it and goes with it as it
/// bolts (<see cref="Pigs.Shot"/>) until gathered.
/// </summary>
public sealed class Arrows
{
    public const float Gravity = 9.8f, FlyingSeconds = 20f;
    public const int QuiverSize = 10;
    public const float GatherReach = 2f, GatherSpeed = 9f, GatherHeight = 2.5f; // (metres round and up or down; metres a second, at the start of the flight back)
    public const float GatherAfter = 1f; // (seconds stuck before it can be gathered: one dropped at the feet is seen there first)
    private const float Step = 0.3f;   // (metres at most an arrow goes in one test)
    private const float Sink = 0.12f;  // (how far the point goes into what it strikes)
    private struct Arrow { public Vector3 Position, Velocity, Direction; public float Age, Damage, Power; public bool Stuck, Spent, Gathering; public int Id;
        public int Pig; public Vector3 OnPig, PigWay; } // (Pig: the pig it is stuck in, 0 none; where and which way, in the pig's frame)
    private int _serial;
    private readonly List<Arrow> _arrows = new();

    public int Count => _arrows.Count;
    /// <summary>How many arrows have struck a pig (for the checks).</summary>
    public int PigsStruck { get; private set; }

    // A pig's frame: ahead along its heading, and to its side (with up, the three axes).
    private static (Vector3 Ahead, Vector3 Side) PigFrame(float heading) =>
        (new(MathF.Cos(heading), 0f, MathF.Sin(heading)), new(-MathF.Sin(heading), 0f, MathF.Cos(heading)));
    /// <summary>The arrows in the quiver, ready to loose.</summary>
    public int Quiver { get; private set; } = QuiverSize;
    /// <summary>Skeletons struck this update and where (for sparks).</summary>
    public List<(Skeletons.Skeleton Struck, Vector3 At, bool Blocked)> Hits { get; } = new();

    /// <summary>An arrow loosed from <paramref name="from"/> with <paramref name="velocity"/>; it harms <paramref name="damage"/>, knocking down at full <paramref name="power"/>.</summary>
    public bool Loose(Vector3 from, Vector3 velocity, float damage, float power)
    {
        if (velocity.LengthSquared() < 1e-4f || Quiver <= 0) return false;
        Quiver--;
        _arrows.Add(new Arrow { Position = from, Velocity = velocity, Direction = Vector3.Normalize(velocity), Damage = damage, Power = power, Id = ++_serial });
        return true;
    }

    /// <summary>
    /// The velocity that sends an arrow at <paramref name="speed"/> from <paramref name="from"/>
    /// toward <paramref name="target"/>: along the line to it, lifted by what an arrow at
    /// <paramref name="sighted"/> (the full draw's; by default the same) needs to come down there,
    /// gravity and the air allowed for (found by flying it, <see cref="DropAt"/>), at most
    /// <see cref="MostLift"/>. So a full shot lands where the middle of the screen was, a weaker one
    /// on the same rise falls short of it rather than flying up (the user's wish: "la direzione deve
    /// essere data dal mio sguardo e dalla crocetta"), and past its reach the arrow falls short too.
    /// </summary>
    public static Vector3 Aim(Vector3 from, Vector3 target, float speed, float sighted = 0f)
    {
        if (sighted <= 0f) sighted = speed;
        var d = target - from;
        float distance = d.Length();
        if (distance < 1e-3f) return Vector3.UnitY * speed;
        var straight = d / distance;
        // (Lifting turns the line toward the sky in its upright plane; straight up, nothing to lift.)
        var flat = new Vector3(straight.X, 0f, straight.Z);
        if (flat.LengthSquared() < 1e-6f) return straight * speed;
        var up = Vector3.Normalize(Vector3.UnitY - straight * straight.Y);
        Vector3 Lifted(float lift) => straight * MathF.Cos(lift) + up * MathF.Sin(lift);
        float reach = MathF.Sqrt(d.X * d.X + d.Z * d.Z);
        float low = 0f, high = MostLift;
        if (DropAt(Lifted(high) * sighted, reach) < d.Y) low = high;
        else
            for (int k = 0; k < 16; k++)
            {
                float mid = 0.5f * (low + high);
                if (DropAt(Lifted(mid) * sighted, reach) < d.Y) low = mid; else high = mid;
            }
        return Lifted(low) * speed;
    }

    public const float MostLift = 12f * MathF.PI / 180f;
    /// <summary>The air's hold on a flying arrow: it slows by Drag × speed² (a full shot carries some 40 m at most, 15 loosed level; a click under a metre).</summary>
    public const float Drag = 0.04f;

    // How high over its start an arrow loosed with velocity v is when it has gone `reach` metres
    // across (flown as Update flies it, without striking anything); far below if it never gets there.
    private static float DropAt(Vector3 v, float reach)
    {
        var p = Vector3.Zero;
        const float h = 1f / 120f;
        for (int k = 0; k < 1200; k++)
        {
            var next = p + v * h;
            if (next.X * next.X + next.Z * next.Z >= reach * reach)
            {
                float across = MathF.Sqrt(p.X * p.X + p.Z * p.Z), nextAcross = MathF.Sqrt(next.X * next.X + next.Z * next.Z);
                return float.Lerp(p.Y, next.Y, nextAcross > across ? (reach - across) / (nextAcross - across) : 1f);
            }
            p = next;
            v = Slowed(v, h);
            if (v.X * v.X + v.Z * v.Z < 1e-4f) break;
        }
        return -1e6f;
    }

    // The velocity after h seconds of gravity and air.
    private static Vector3 Slowed(Vector3 v, float h) => v - (new Vector3(0f, Gravity, 0f) + v * (Drag * v.Length())) * h;

    /// <summary>A step: the arrows fly, strike, stick; those stuck near <paramref name="gatherer"/> (the player's chest; null: none gathered) come back.</summary>
    public void Update(float dt, Ground ground, TreeField trees, Blocks? blocks, Skeletons? skeletons, Vector3? gatherer, Pigs? pigs = null)
    {
        Hits.Clear();
        for (int i = _arrows.Count - 1; i >= 0; i--)
        {
            var a = _arrows[i];
            a.Age += dt;
            if (!a.Stuck && a.Age > FlyingSeconds) { _arrows.RemoveAt(i); Quiver++; continue; }
            if (a.Stuck && a.Pig != 0)
            {
                // Stuck in a pig, it goes where the pig goes; a pig gone from the world (its herd
                // forgotten far behind) gives it back to the quiver.
                if (pigs?.Find(a.Pig) is not { } pig) { _arrows.RemoveAt(i); Quiver++; continue; }
                var (ahead, side) = PigFrame(pig.Heading);
                a.Position = pig.Position + ahead * a.OnPig.X + Vector3.UnitY * a.OnPig.Y + side * a.OnPig.Z;
                a.Direction = ahead * a.PigWay.X + Vector3.UnitY * a.PigWay.Y + side * a.PigWay.Z;
            }
            if (a.Stuck && !a.Gathering && a.Age > GatherAfter && gatherer is { } near
                && Vector2.DistanceSquared(new(a.Position.X, a.Position.Z), new(near.X, near.Z)) < GatherReach * GatherReach && MathF.Abs(a.Position.Y - near.Y) < GatherHeight)
                (a.Gathering, a.Age) = (true, 0f);
            if (a.Gathering)
            {
                // To the chest ever faster; there, into the quiver (lost sight of, it is back anyway).
                var to = (gatherer ?? a.Position) - a.Position;
                float step = (GatherSpeed + 20f * a.Age) * dt;
                if (gatherer is null || to.LengthSquared() <= step * step || a.Age > 2f) { _arrows.RemoveAt(i); Quiver++; continue; }
                a.Position += Vector3.Normalize(to) * step;
                _arrows[i] = a;
                continue;
            }
            if (a.Stuck) { _arrows[i] = a; continue; }
            int steps = Math.Max(1, (int)MathF.Ceiling(a.Velocity.Length() * dt / Step));
            float h = dt / steps;
            for (int k = 0; k < steps && !a.Stuck; k++)
            {
                var next = a.Position + a.Velocity * h;
                a.Velocity = Slowed(a.Velocity, h);
                if (a.Velocity.LengthSquared() > 1e-6f) a.Direction = Vector3.Normalize(a.Velocity);
                if (!a.Spent && skeletons?.Shot(a.Position, next, a.Damage, a.Power) is { } struck)
                {
                    // It drops off the body, turning, to the ground, where it can be picked up.
                    Hits.Add((struck, next, skeletons.LastBlocked));
                    a.Spent = true;
                    a.Velocity = new Vector3(-a.Velocity.X, 0f, -a.Velocity.Z) * 0.04f + new Vector3(0f, 1.5f, 0f);
                    break;
                }
                if (!a.Spent && pigs?.Shot(a.Position, next) is { } shot && pigs.Find(shot.Id) is { } struckPig)
                {
                    // Into a pig it sticks and stays, carried off as it bolts.
                    var (ahead, side) = PigFrame(struckPig.Heading);
                    var rel = shot.At + a.Direction * Sink - struckPig.Position;
                    (a.Pig, a.OnPig, a.PigWay) = (shot.Id, new(Vector3.Dot(rel, ahead), rel.Y, Vector3.Dot(rel, side)),
                        new(Vector3.Dot(a.Direction, ahead), a.Direction.Y, Vector3.Dot(a.Direction, side)));
                    a.Position = shot.At + a.Direction * Sink;
                    a.Stuck = true;
                    a.Age = 0f;
                    PigsStruck++;
                    break;
                }
                // A trunk or a block on the way holds it where it meets it (the user's wish: they must stick
                // in trees too; testing whether the end of the step was inside a trunk let thin trunks
                // slip between two steps); else the ground under the step's end.
                Vector3? met = trees.TrunkHit(a.Position, next);
                if (blocks?.Raycast(a.Position, a.Direction, Vector3.Distance(a.Position, next)) is { } block
                    && (met is null || Vector3.DistanceSquared(a.Position, block.Point) < Vector3.DistanceSquared(a.Position, met.Value)))
                    met = block.Point;
                float floor = ground.Height(next.X, next.Z, a.Position.Y + 0.5f);
                if (met is null && next.Y <= floor) met = next with { Y = floor };
                if (met is { } at)
                {
                    a.Position = at + a.Direction * Sink;
                    a.Stuck = true;
                    a.Age = 0f;
                    break;
                }
                a.Position = next;
            }
            _arrows[i] = a;
        }
    }

    public void Collect(List<ArrowView> into)
    {
        into.Clear();
        foreach (var a in _arrows) into.Add(new ArrowView(a.Id, a.Position, a.Direction, a.Stuck && !a.Gathering));
    }

    /// <summary>No arrow in the world, the quiver full (a new world).</summary>
    public void Clear() { _arrows.Clear(); Quiver = QuiverSize; }
}
