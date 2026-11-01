using System.Numerics;

namespace Alone.World;

/// <summary>An arrow to draw: where it is, the way it points, whether it has stuck (for how long, seconds), and in which pig it stuck (0 none; kept while it is gathered).</summary>
public readonly record struct ArrowView(int Id, Vector3 Position, Vector3 Direction, bool Stuck, int Pig = 0, float StuckFor = 0f);

/// <summary>
/// The bow's arrows (21 October 2026): they fly under gravity and the air's drag (<see cref="Drag"/>), in short steps so none passes
/// through a body; the first skeleton on the way takes the shot (<see cref="Skeletons.Shot"/>: harm,
/// recoil, its guard, as the sword's), the ground, a trunk or a block holds them, stuck (for 12 s at first).
/// Pure; not saved (a gesture of the moment, as the sparks).
/// Since the same day's evening (the user's wish) the quiver holds <see cref="QuiverSize"/> 10: an
/// arrow loosed is one fewer, one stuck stays where it is until the player passes within
/// <see cref="GatherReach"/>, when it flies to them and back into the quiver (as the cubes of the
/// broken blocks once did); one that strikes a skeleton drops off it to the ground, one lost in
/// the sky comes back on its own; one that strikes a pig (or a rabbit: any of the herds given) sticks in it, at a set place by the part
/// struck (<see cref="Pigs.ArrowSpot"/>), and goes with it as it bolts (<see cref="Pigs.Shot"/>) until gathered.
/// </summary>
public sealed class Arrows
{
    // (Minecraft's arrows, as the character's size to Steve's, 1.25 m to 1.8: lengths × 0.7 at the
    // same times, so its 20 blocks a second² of gravity are 14 m and its 60 a second at full draw 42,
    // BowDraw.FastestArrow; they carry and fall as there, on our scale.)
    public const float Gravity = 14f, FlyingSeconds = 20f;
    public const int QuiverSize = 10;
    public const float GatherReach = 2f, GatherSpeed = 9f, GatherHeight = 2.5f; // (metres round and up or down; metres a second, at the start of the flight back)
    public const float GatherAfter = 1f; // (seconds stuck before it can be gathered: one dropped at the feet is seen there first)
    private const float Step = 0.3f;   // (metres at most an arrow goes in one test)
    public const float Sink = 0.12f;  // (how far past the place it strikes an arrow stuck there is kept)
    private struct Arrow { public Vector3 Position, Velocity, Direction; public float Age, Damage, Power; public bool Stuck, Spent, Gathering, Aided; public int Id;
        public int Pig; public Vector3 OnPig, PigWay;
        public Building.Doorway? Door; public Vector3 OnDoor, DoorWay; } // (Pig: the pig it is stuck in, 0 none; where and which way, in the pig's frame: Pigs.ArrowSpot)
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
    /// <summary>The arrows in the quiver, ready to loose (the player's, when there is a <see cref="Store"/>).</summary>
    public int Quiver => Store?.Arrows ?? _quiver;
    private int _quiver = QuiverSize;
    /// <summary>Whose arrows they are (<see cref="Carried.Arrows"/>: a count, no longer among what is collected); none: a quiver of its own.</summary>
    public Carried? Store { get; set; }
    private void Spend() { if (Store is { } store) store.Arrows--; else _quiver--; }
    private void GiveBack() { if (Store is { } store) store.Arrows++; else _quiver++; }
    /// <summary>Skeletons struck this update and where (for sparks).</summary>
    public List<(Skeletons.Skeleton Struck, Vector3 At, bool Blocked)> Hits { get; } = new();

    /// <summary>An arrow loosed from <paramref name="from"/> with <paramref name="velocity"/> (a little off it if <paramref name="scattered"/>: <see cref="Scattered"/>); it harms <paramref name="damage"/>, knocking down at full <paramref name="power"/>.</summary>
    public bool Loose(Vector3 from, Vector3 velocity, float damage, float power, bool? aided = null, bool scattered = false)
    {
        if (velocity.LengthSquared() < 1e-4f || Quiver <= 0) return false;
        Spend();
        if (scattered) velocity = Scattered(velocity, _serial + 1);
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

    /// <summary>As <see cref="Aim(Vector3, Vector3, float)"/>, but a target not ahead of the start, or almost at it, gives no line: it goes along <paramref name="look"/>.</summary>
    public static Vector3 Aim(Vector3 from, Vector3 target, float speed, Vector3 look) =>
        Vector3.Dot(target - from, look) < AimLeast ? look * speed : Aim(from, target, speed);
    private const float AimLeast = 0.3f;

    /// <summary>
    /// The air's hold on a flying arrow: it loses Drag of its speed a second (Minecraft's 1% a tick,
    /// -ln 0.99 × 20). Until 22 October 2026 it slowed by 0.04 × speed², and gravity was off for the
    /// first 0.3 s × the draw: any shot went straight to the cross within some 10 m, whatever its
    /// strength ("a che serve la barra della forza se... si conficca esattamente dove si trova la
    /// crocetta?"), and the user asked for Minecraft's arrows.
    /// </summary>
    public const float Drag = 0.2f;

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

    // The velocity after h seconds of gravity and air.
    private static Vector3 Slowed(Vector3 v, float h) => (v - new Vector3(0f, Gravity * h, 0f)) * MathF.Exp(-Drag * h);

    /// <summary>
    /// The velocity of an arrow loosed at <paramref name="velocity"/>, turned a little off its line
    /// as a bow's shots are (Minecraft's 0.0075 × a normal draw on each axis: some 10 cm at 15 m),
    /// by a hash of <paramref name="seed"/> (an arrow's number), so the same shot goes the same way.
    /// </summary>
    public static Vector3 Scattered(Vector3 velocity, int seed)
    {
        float speed = velocity.Length();
        if (speed < 1e-4f) return velocity;
        unchecked
        {
            uint h = (uint)seed * 747796405u + 2891336453u;
            float Next() { h ^= h >> 16; h *= 2246822519u; h ^= h >> 13; h *= 3266489917u; h ^= h >> 16; return (h & 0xFFFFFF) / 16777216f; }
            // (Box–Muller: two normal draws from two even ones, a third pair for the third axis.)
            float r1 = MathF.Sqrt(-2f * MathF.Log(1f - Next())), a1 = MathF.Tau * Next();
            float r2 = MathF.Sqrt(-2f * MathF.Log(1f - Next())), a2 = MathF.Tau * Next();
            var off = new Vector3(r1 * MathF.Cos(a1), r1 * MathF.Sin(a1), r2 * MathF.Cos(a2)) * Spread;
            return Vector3.Normalize(velocity / speed + off) * speed;
        }
    }
    public const float Spread = 0.0075f;

    // The animal of that id in any of the herds (their ids never meet: Pigs numbers each kind apart),
    // and the first an arrow's step meets.
    private static Pig? FindIn(IReadOnlyList<Pigs>? herds, int id)
    {
        if (herds is not null) foreach (var h in herds) if (h.Find(id) is { } p) return p;
        return null;
    }
    private static (int Id, Vector3 At)? ShotIn(IReadOnlyList<Pigs>? herds, Vector3 from, Vector3 to)
    {
        if (herds is not null) foreach (var h in herds) if (h.Shot(from, to) is { } shot) return shot;
        return null;
    }

    /// <summary>A step: the arrows fly, strike, stick; those stuck near <paramref name="gatherer"/> (the player's chest; null: none gathered) come back.</summary>
    public void Update(float dt, Ground ground, TreeField trees, Blocks? blocks, Skeletons? skeletons, Vector3? gatherer, IReadOnlyList<Pigs>? herds = null, Func<Vector3, Building.Doorway?>? doorAt = null)
    {
        Hits.Clear();
        _marks.Clear();
        for (int i = _arrows.Count - 1; i >= 0; i--)
        {
            var a = _arrows[i];
            a.Age += dt;
            if (!a.Stuck && a.Age > FlyingSeconds) { _arrows.RemoveAt(i); GiveBack(); continue; }
            if (a.Stuck && a.Pig != 0 && !a.Gathering)
            {
                // Stuck in a pig, it goes where the pig goes; a pig gone from the world (its herd
                // forgotten far behind) gives it back to the quiver. (Gathered, it leaves the pig: held
                // there, it stayed on it until it was given back after 2 s.)
                if (FindIn(herds, a.Pig) is not { } pig) { _arrows.RemoveAt(i); GiveBack(); continue; }
                a.Position = Pigs.OnBody(pig, a.OnPig);
                a.Direction = Pigs.OnBodyWay(pig, a.PigWay);
            }
            // (Stuck in a door, it swings with the door: "la freccia resta appesa nel nulla", 31 October 2026.)
            if (a.Stuck && a.Door is { } door && !a.Gathering)
            {
                a.Position = Vector3.Transform(a.OnDoor, door.Turn);
                a.Direction = Vector3.Normalize(Vector3.TransformNormal(a.DoorWay, door.Turn));
            }
            if (a.Stuck && !a.Gathering && a.Age > GatherAfter && gatherer is { } near
                && Vector2.DistanceSquared(new(a.Position.X, a.Position.Z), new(near.X, near.Z)) < GatherReach * GatherReach && MathF.Abs(a.Position.Y - near.Y) < GatherHeight)
                (a.Gathering, a.Age) = (true, 0f);
            if (a.Gathering)
            {
                // To the chest ever faster; there, into the quiver (lost sight of, it is back anyway).
                var to = (gatherer ?? a.Position) - a.Position;
                float step = (GatherSpeed + 20f * a.Age) * dt;
                if (gatherer is null || to.LengthSquared() <= step * step || a.Age > 2f) { _arrows.RemoveAt(i); GiveBack(); continue; }
                a.Position += Vector3.Normalize(to) * step;
                _arrows[i] = a;
                continue;
            }
            if (a.Stuck) { _arrows[i] = a; continue; }
            if (!a.Spent && a.Aided)
            {
                if (_marks.Count == 0) { skeletons?.ArrowMarks(_marks); if (herds is not null) foreach (var herd in herds) herd.ArrowMarks(_marks); }
                a.Velocity = Assisted(a.Position, a.Velocity, dt);
            }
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
                if (!a.Spent && ShotIn(herds, a.Position, next) is { } shot && FindIn(herds, shot.Id) is { } struckPig)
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
                // The tower's walls too (the user's wish, 28 October 2026: "sulla torre permetti alle frecce di
                // conficcarsi nei muri"). Whatever stands on the land is met along the way, by those tests: under the step alone there is the land (1 November 2026:
                // the ground asked with some room overhead, an arrow near a ceiling was set on top of it, on the floor above or the roof).
                if (ground.Architecture(a.Position, next) is { } wall
                    && (met is null || Vector3.DistanceSquared(a.Position, wall) < Vector3.DistanceSquared(a.Position, met.Value)))
                    met = wall;
                float floor = ground.Land(next.X, next.Z);
                if (met is null && next.Y <= floor) met = next with { Y = floor };
                if (met is { } at)
                {
                    a.Position = at + a.Direction * Sink;
                    a.Stuck = true;
                    if (doorAt?.Invoke(at) is { } leaf && Matrix4x4.Invert(leaf.Turn, out var back))
                        (a.Door, a.OnDoor, a.DoorWay) = (leaf, Vector3.Transform(a.Position, back), Vector3.TransformNormal(a.Direction, back));
                    // (Come down near animals, it startles them: Pigs.Startled.)
                    if (herds is not null) foreach (var herd in herds) herd.Startled(at);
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
        foreach (var a in _arrows) into.Add(new ArrowView(a.Id, a.Position, a.Direction, a.Stuck && !a.Gathering, a.Pig, a.Age));
    }

    /// <summary>No arrow in the world: those about come back (to the store; without one, the quiver full).</summary>
    public void Clear()
    {
        if (Store is not null) foreach (var _ in _arrows) GiveBack();
        _arrows.Clear();
        _quiver = QuiverSize;
    }
}
