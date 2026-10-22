using System.Numerics;

namespace Alone.World;

/// <summary>An arrow to draw: where it is, the way it points, whether it has stuck (and in which pig, 0 none).</summary>
public readonly record struct ArrowView(int Id, Vector3 Position, Vector3 Direction, bool Stuck, int Pig = 0);

/// <summary>
/// The bow's arrows (21 October 2026): they fly under gravity and the air's drag (<see cref="Drag"/>), in short steps so none passes
/// through a body; the first skeleton on the way takes the shot (<see cref="Skeletons.Shot"/>: harm,
/// recoil, its guard, as the sword's), the ground, a trunk or a block holds them, stuck (for 12 s at first).
/// Pure; not saved (a gesture of the moment, as the sparks).
/// Since the same day's evening (the user's wish) the quiver holds <see cref="QuiverSize"/> 10: an
/// arrow loosed is one fewer, one stuck stays where it is until the player passes within
/// <see cref="GatherReach"/>, when it flies to them and back into the quiver (as the cubes of the
/// broken blocks once did); one that strikes a skeleton drops off it to the ground, one lost in
/// the sky comes back on its own; one that strikes a pig sticks in it, at a set place by the part
/// struck (<see cref="Pigs.ArrowSpot"/>), and goes with it as it bolts (<see cref="Pigs.Shot"/>) until gathered.
/// </summary>
public sealed class Arrows
{
    public const float Gravity = 9.8f, FlyingSeconds = 20f;
    public const int QuiverSize = 10;
    public const float GatherReach = 2f, GatherSpeed = 9f, GatherHeight = 2.5f; // (metres round and up or down; metres a second, at the start of the flight back)
    public const float GatherAfter = 1f; // (seconds stuck before it can be gathered: one dropped at the feet is seen there first)
    private const float Step = 0.3f;   // (metres at most an arrow goes in one test)
    private const float Sink = 0.12f;  // (how far the point goes into what it strikes)
    private struct Arrow { public Vector3 Position, Velocity, Direction; public float Age, Damage, Power; public bool Stuck, Spent, Gathering, Aided; public int Id;
        public int Pig; public Vector3 OnPig, PigWay; } // (Pig: the pig it is stuck in, 0 none; where and which way, in the pig's frame: Pigs.ArrowSpot)
    private int _serial;
    private readonly List<Arrow> _arrows = new();
    // The aid to the aim (the user's wish, 22 October 2026: "un meccanismo di aiuto alla mira che
    // permette alla freccia di conficcarsi meglio... su un maialino o su uno scheletro, in maniera quasi
    // assistita"), discreet and not always ("troppo forte... lasciamo ai giocatori l'idea di essere
    // bravi": at first 1.6 rad/s within 9 degrees, every arrow drawn a fifth): an arrow loosed at least
    // AssistLeast drawn is aided one time in two (AssistChance, by its number), and then turns, at
    // AssistTurn radians a second at most, toward the skeleton's chest or the pig's middle it would miss
    // by no more than AssistMiss (its line passing that near), AssistNear to AssistReach metres ahead.
    private const float AssistLeast = 0.5f, AssistChance = 0.5f, AssistTurn = 0.6f, AssistMiss = 0.6f, AssistNear = 1f, AssistReach = 40f;
    private readonly List<Vector3> _marks = new();

    public int Count => _arrows.Count;
    /// <summary>How many arrows have struck a pig (for the checks).</summary>
    public int PigsStruck { get; private set; }

    /// <summary>Half an arrow's length, metres (the game sets it from the model): one stuck in a pig stays with its point just in.</summary>
    public float HalfLength { get; set; } = 0.3f;
    /// <summary>The arrows in the quiver, ready to loose.</summary>
    public int Quiver { get; private set; } = QuiverSize;
    /// <summary>Skeletons struck this update and where (for sparks).</summary>
    public List<(Skeletons.Skeleton Struck, Vector3 At, bool Blocked)> Hits { get; } = new();

    /// <summary>An arrow loosed from <paramref name="from"/> with <paramref name="velocity"/>; it harms <paramref name="damage"/>, knocking down at full <paramref name="power"/>.</summary>
    public bool Loose(Vector3 from, Vector3 velocity, float damage, float power, bool? aided = null)
    {
        if (velocity.LengthSquared() < 1e-4f || Quiver <= 0) return false;
        Quiver--;
        _arrows.Add(new Arrow { Position = from, Velocity = velocity, Direction = Vector3.Normalize(velocity), Damage = damage, Power = power, Id = ++_serial });
        var loosed = _arrows[^1];
        loosed.Aided = aided ?? Aids(loosed.Id, power);
        _arrows[^1] = loosed;
        return true;
    }

    /// <summary>
    /// The velocity that sends an arrow at <paramref name="speed"/> from <paramref name="from"/>
    /// straight at <paramref name="target"/>, the point under the cross: gravity and the air can only
    /// bring it down from that line, never lift it over the cross (the user's wish, 22 October 2026:
    /// "se la croce è esattamente su un bersaglio, non devo mai vedere la freccia salire oltre la
    /// croce"). Until then it was lifted, up to 12 degrees, so that a full shot came down on the cross:
    /// it was seen to rise over it. Far off, the archer aims higher.
    /// </summary>
    public static Vector3 Aim(Vector3 from, Vector3 target, float speed)
    {
        var d = target - from;
        return d.LengthSquared() < 1e-6f ? Vector3.UnitY * speed : Vector3.Normalize(d) * speed;
    }

    /// <summary>The air's hold on a flying arrow: it slows by Drag × speed² (a full shot carries some 40 m at most, 15 loosed level; a click under a metre).</summary>
    public const float Drag = 0.04f;

    /// <summary>Whether arrow number <paramref name="id"/>, loosed <paramref name="power"/> drawn, is aided (by a hash of its number).</summary>
    public static bool Aids(int id, float power)
    {
        unchecked
        {
            uint h = (uint)id * 2654435761u;
            h = (h ^ (h >> 15)) * 2246822519u;
            return power >= AssistLeast && ((h ^ (h >> 13)) & 0xFFFF) / 65536f < AssistChance;
        }
    }

    // The velocity turned toward the mark its line passes nearest (within AssistMiss), as much as dt allows.
    private Vector3 Assisted(Vector3 at, Vector3 velocity, float dt)
    {
        float speed = velocity.Length();
        if (speed < 1e-3f) return velocity;
        var way = velocity / speed;
        Vector3? best = null;
        float nearest = AssistMiss;
        foreach (var mark in _marks)
        {
            var to = mark - at;
            float ahead = Vector3.Dot(to, way), d = to.Length();
            if (ahead <= 0f || d < AssistNear || d > AssistReach) continue;
            float miss = (to - way * ahead).Length();
            if (miss < nearest) (best, nearest) = (to / d, miss);
        }
        if (best is not { } toward) return velocity;
        float angle = MathF.Acos(Math.Clamp(Vector3.Dot(way, toward), -1f, 1f));
        if (angle < 1e-4f) return velocity;
        float turn = MathF.Min(angle, AssistTurn * dt);
        var turned = (way * MathF.Sin(angle - turn) + toward * MathF.Sin(turn)) / MathF.Sin(angle);
        return Vector3.Normalize(turned) * speed;
    }

    // The velocity after h seconds of gravity (times weight) and air.
    private static Vector3 Slowed(Vector3 v, float h, float weight = 1f) => v - (new Vector3(0f, Gravity * weight, 0f) + v * (Drag * v.Length())) * h;

    /// <summary>
    /// How much gravity holds an arrow <paramref name="age"/> seconds in flight, loosed
    /// <paramref name="power"/> drawn: none for the first StraightSeconds × power, then growing over
    /// StraightEase × power to all of it (the user's wish, 22 October 2026: "la freccia quando parte deve sempre
    /// seguire la crocetta... per un po' segue la crocetta POI scende per gravità"; it fell from the start).
    /// A full shot goes straight some 10 m; a click barely drawn falls at once.
    /// </summary>
    public static float Weight(float age, float power)
    {
        if (power <= 0f) return 1f;
        float t = Math.Clamp((age - StraightSeconds * power) / (StraightEase * power), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
    private const float StraightSeconds = 0.3f, StraightEase = 0.15f;

    /// <summary>A step: the arrows fly, strike, stick; those stuck near <paramref name="gatherer"/> (the player's chest; null: none gathered) come back.</summary>
    public void Update(float dt, Ground ground, TreeField trees, Blocks? blocks, Skeletons? skeletons, Vector3? gatherer, Pigs? pigs = null)
    {
        Hits.Clear();
        _marks.Clear();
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
                a.Position = Pigs.OnBody(pig, a.OnPig);
                a.Direction = Pigs.OnBodyWay(pig, a.PigWay);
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
            if (!a.Spent && a.Aided)
            {
                if (_marks.Count == 0) { skeletons?.ArrowMarks(_marks); pigs?.ArrowMarks(_marks); }
                a.Velocity = Assisted(a.Position, a.Velocity, dt);
            }
            int steps = Math.Max(1, (int)MathF.Ceiling(a.Velocity.Length() * dt / Step));
            float h = dt / steps;
            for (int k = 0; k < steps && !a.Stuck; k++)
            {
                var next = a.Position + a.Velocity * h;
                a.Velocity = Slowed(a.Velocity, h, a.Spent ? 1f : Weight(a.Age - dt + k * h, a.Power));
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
                    // Into a pig it sticks and stays, at the set place for the part struck (beside those
                    // already in it), carried off as it bolts.
                    int already = 0;
                    foreach (var other in _arrows) if (other.Pig == shot.Id && other.Stuck && !other.Gathering) already++;
                    (a.OnPig, a.PigWay) = Pigs.ArrowSpot(struckPig, shot.At, HalfLength, already);
                    a.Pig = shot.Id;
                    a.Position = Pigs.OnBody(struckPig, a.OnPig);
                    a.Direction = Pigs.OnBodyWay(struckPig, a.PigWay);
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
        foreach (var a in _arrows) into.Add(new ArrowView(a.Id, a.Position, a.Direction, a.Stuck && !a.Gathering, a.Gathering ? 0 : a.Pig));
    }

    /// <summary>No arrow in the world, the quiver full (a new world).</summary>
    public void Clear() { _arrows.Clear(); Quiver = QuiverSize; }
}
