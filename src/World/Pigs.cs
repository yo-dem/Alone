using System.Numerics;

namespace Alone.World;

/// <summary>
/// One pig as it is drawn: where its feet are, which way it faces (radians, as atan2(z, x)), its
/// size, how much it is walking, trotting and grazing (0..1 each, eased: the renderer blends the
/// model's clips), how far through a stride it is and through one dip of the snout (0..1 each).
/// </summary>
public struct Pig
{
    public Vector3 Position;
    public float Heading;
    public float Scale;
    public float Walk, Run, Eat;
    public float Stride, EatClip;
    /// <summary>Which pig this is, while its herd is awake (an arrow stuck in it follows it).</summary>
    public int Id;
    /// <summary>Bucking, struck by an arrow: how far its nose is turned down (radians; up when less than 0, about its front feet) and how high it hops (metres).</summary>
    public float Tilt, Hop;
}

/// <summary>
/// The pigs: small herds that belong to places. The world is cut into squares of <see cref="Cell"/>
/// metres and the seed says which of them hold a herd, where its home is and how many it counts
/// (<see cref="HerdAt"/>), so a herd is found again where it was. A herd wakes when the player
/// comes within WakeDistance of its home and is forgotten past SleepDistance (it starts again
/// from home: only where herds live is the world's, not what each pig was doing). Its centre
/// wanders about the home and each pig goes its own way round it: walking to a spot, grazing,
/// standing. Pigs are calm: they only trot a few metres off when the player is nearly on them.
/// Steps of half a metre are walked over; higher walls, water and trunks turn them back.
/// The same herds serve other animals of the pack (<see cref="Kind"/>: rabbits, chicks), each with
/// its own squares, numbers, sizes and paces.
/// </summary>
public sealed class Pigs
{
    /// <summary>
    /// What kind of animal a herd is made of. <paramref name="Salt"/> sets its herds apart from the
    /// other kinds' (other squares, other homes); a herd counts <paramref name="MinHerd"/> to
    /// <paramref name="MaxHerd"/>, the first <paramref name="Grown"/> full grown (their size, as the
    /// model is scaled, and how much it varies) and the rest young; <paramref name="HerdRoam"/> is how
    /// far a herd's centre strays from home and <paramref name="HerdSpread"/> how far round it they
    /// walk; <paramref name="Open"/> keeps the herd out of the tall grass (which would hide a small
    /// animal); <paramref name="Desert"/> is how much desert it bears, <paramref name="Cool"/> how cool a climate
    /// (TerrainField.Cool: up and by the mountains, and the snowy lands for what bears it all; 25 October 2026,
    /// "conigli più adatti alle altitudini elevate"), and <paramref name="Mountains"/> how much likelier a herd
    /// is in a mountain range ("non trovo coniglietti tra le montagne").
    /// </summary>
    public sealed record Kind(int Salt, float HerdChance, int MinHerd, int MaxHerd, int Grown, float GrownSize, float GrownVary,
        float YoungSize, float YoungVary, float WalkSpeed, float TrotSpeed, float HerdRoam, float HerdSpread, float ShyDistance, bool Open, float Desert, float Cool = 1f, float Mountains = 0f);

    public static readonly Kind Pig = new(0, 0.85f, 3, 6, 2, 0.56f, 0.06f, 0.36f, 0.1f, 0.6f, 2.8f, 9f, 3f, 1.5f, true, 0.4f, Cool: 0.3f); // (the lowlands: up a mountain, rabbits)
    /// <summary>Rabbits: small, a few together, quick to bolt (they keep their distance from the player).</summary>
    public static readonly Kind Rabbit = new(303, 0.6f, 2, 5, 2, 0.34f, 0.06f, 0.22f, 0.06f, 0.9f, 4.5f, 10f, 3.5f, 3f, true, 0.4f, Mountains: 0.35f); // (in the ranges nearly every square: 0.95)
    /// <summary>Chicks: broods of tiny ones close together, where the hens used to live.</summary>
    public static readonly Kind Chick = new(404, 0.7f, 4, 8, 8, 0.2f, 0.08f, 0.2f, 0.08f, 0.5f, 2.2f, 6f, 2f, 1.2f, true, 0.4f, Cool: 0.3f);

    public const float Cell = 64f;
    private const float WakeDistance = 85f, SleepDistance = 110f;
    private readonly Kind _kind;
    private float HerdChance => _kind.HerdChance;
    private int MinHerd => _kind.MinHerd;
    private int MaxHerd => _kind.MaxHerd;
    private float WalkSpeed => _kind.WalkSpeed;
    private float TrotSpeed => _kind.TrotSpeed;
    private float HerdRoam => _kind.HerdRoam;
    private float HerdSpread => _kind.HerdSpread;
    private float ShyDistance => _kind.ShyDistance;
    private const float MaxUp = 0.55f, MaxDown = 1.05f;
    private const float DipSeconds = 0.9f;

    private enum Doing { Idle, Walk, Graze, Trot, Look, Creep }
    private enum Startle { None, Leap, Glance, Skitter }

    private struct Mind
    {
        public Doing Doing;
        public float Until;    // when what it is doing ends
        public Vector2 Target; // where it walks (or trots) to
        public float GroundY;  // the height of the ground under it (the pig seen eases onto it)
        public float Speed;
        public float Buck;     // seconds of bucking left (struck by an arrow)
        public Startle Startle; // an arrow fell near: how it will start (at StartleAt), looking at Arrow
        public float StartleAt;
        public Vector2 Arrow;
        public float Leap;      // seconds of the jump back left, at LeapWay metres a second
        public Vector2 LeapWay;
        public int Then;        // what follows (Follow): 3 a look at the arrow, 2 creeping up to it, 1 sniffing it
        public bool Curious;    // after the look, it goes up to the arrow
    }

    private sealed class Herd
    {
        public Vector2 Home, Center;
        public float MoveAt;
        public required Random Random;
        public Pig[] Pigs = [];
        public Mind[] Minds = [];
        public (Vector2 Min, Vector2 Max)? Pen; // (kept inside it: a tower's pen)
    }

    /// <summary>
    /// The pens near a point, within a reach (their insides, in the world): a herd lives in each, two or three, one of them
    /// young (29 October 2026, the tower's lean-to made a pen: "2 maialini massimo 3, di cui uno piccolo"), never leaving it.
    /// </summary>
    public Func<Vector2, float, IEnumerable<(Vector2 Min, Vector2 Max)>>? Pens { get; set; }
    private const float PenKeep = 0.35f; // (how far from the fence a pig's middle keeps)

    private readonly TerrainField _terrain;
    private readonly Ground _ground;
    private readonly int _seed;
    // The squares looked at so far round the player (null: no herd lives there).
    private readonly Dictionary<(int X, int Z), Herd?> _cells = new();
    private readonly List<(int, int)> _gone = new();
    private readonly List<Pig> _shown = new();
    private float _time, _lookAt;
    private int _serial; // (from the kind's Salt millions: an arrow stuck in one knows it among all the herds)
    // An arrow's hit (22 October 2026, the user's wish): the pig bolts away from the shot, farther
    // than from the player's feet (BoltFar metres and up to BoltMore more, BoltSeconds at most).
    private const float BoltFar = 14f, BoltMore = 6f, BoltSeconds = 9f;
    // Bucking as it bolts ("fallo imbizzarrire un po'"): BuckSeconds of hops, one every BuckCycle, each
    // BuckHop × size high with the nose up BuckRear, then a kick, the rump up as the nose goes down
    // BuckKick about the front feet (BuckPivot, the model's units ahead and up); at each hop it swerves
    // BuckSwerve to one side and the other.
    private const float BuckCycle = 0.45f, BuckSeconds = 4f * BuckCycle, BuckHop = 0.35f, BuckRear = 0.3f, BuckKick = 0.45f, BuckSwerve = 0.7f;
    public static readonly Vector2 BuckPivot = new(0.45f, 0.2f);
    // An arrow that falls near without striking (the user's wish, 24 October 2026: "un salto indietro e
    // uno sguardo curioso alla freccia a terra", not all of a herd alike, "altrimenti sembra finto"):
    // within NearMiss metres plus the kind's ShyDistance, each of its own mind after a moment of its own
    // (the farther, the later). Near ones mostly jump back (LeapSeconds, LeapReach x size away with a hop
    // of LeapHop x size, the nose up LeapRear, turning to face it) and stare; farther ones mostly turn to
    // look, and some take no notice; now and then one trots a few metres off first and looks back; one of
    // a herd at most then creeps up to the arrow and sniffs it.
    private const float NearMiss = 2f, LeapSeconds = 0.38f, LeapReach = 1.3f, LeapHop = 0.5f, LeapRear = 0.35f;
    // Its body for the arrows, as the Kenney pig is (one rounded cube with the face on its front, in the
    // model's units, times the size): BodySide each way across, BodyBack behind to BodyFront ahead
    // (the snout), BodyLow (the legs below are left out) to BodyTop (the ears above too). The first
    // guess, a capsule thinner and lower than the cube, missed the arrows aimed at its back.
    private const float BodySide = 0.625f, BodyBack = -0.625f, BodyFront = 0.72f, BodyLow = 0.2f, BodyTop = 1.3f;
    // Where an arrow stays in it, whatever the point struck (the user's wish, 22 October 2026, against
    // strange skewerings): from behind, the outer rump on that side; on the body, the flank on that
    // side; in the face or the head, the back. Points on the cube's faces (ahead, up, aside to the side
    // struck) and the way the arrow went in, its point ArrowDepth deep: always forward into the body,
    // the tail trailing behind as on an arrow in flight ("sempre con la coda verso dietro"; the back's
    // first way, tail forward and up, looked wrong). U and V lie along the face: the arrows after the
    // first in a pig spread on it (SpreadStep apart, at most SpreadMost) and fan out by SpreadFan, or
    // two at one place looked like one.
    private const float ArrowDepth = 0.25f, SpreadStep = 0.13f, SpreadMost = 0.26f, SpreadFan = 0.22f;
    private static readonly (Vector3 At, Vector3 Way, Vector3 U, Vector3 V) Rump = (new(BodyBack, 1f, 0.33f), Vector3.Normalize(new(0.8f, -0.3f, -0.35f)), Vector3.UnitY, Vector3.UnitZ),
        Flank = (new(-0.05f, 0.85f, BodySide), Vector3.Normalize(new(0.6f, -0.35f, -0.72f)), Vector3.UnitX, Vector3.UnitY),
        Back = (new(-0.2f, 1.43f, 0.1f), Vector3.Normalize(new(0.55f, -0.8f, -0.15f)), Vector3.UnitX, Vector3.UnitZ);

    public Pigs(TerrainField terrain, Ground ground, int seed, Kind? kind = null)
    {
        _kind = kind ?? Pig;
        _serial = _kind.Salt * 1_000_000;
        _terrain = terrain;
        _ground = ground;
        _seed = seed;
    }

    /// <summary>Whether a trunk stands in the rectangle min..max (xz): pigs walk round them.</summary>
    public Func<Vector2, Vector2, bool>? TrunkIn { get; set; }
    /// <summary>Where nothing of the herds goes (31 October 2026: "gli animali non avessero la possibilità di salire le scale o di entrare negli ambienti della torre"): what the buildings stand on. A pen's herd is at home there.</summary>
    public Func<Vector2, bool>? KeptOut { get; set; }
    private bool _penned; // (the herd being moved lives in a pen)

    /// <summary>The pigs about, this frame.</summary>
    public IReadOnlyList<Pig> All => _shown;

    /// <summary>The pig <paramref name="id"/>, if its herd is still awake.</summary>
    public Pig? Find(int id)
    {
        foreach (var herd in _cells.Values)
            if (herd is not null)
                foreach (var pig in herd.Pigs)
                    if (pig.Id == id) return pig;
        return null;
    }

    // A pig's frame: ahead along its heading, and to its side (with up, the three axes).
    private static (Vector3 Ahead, Vector3 Side) Frame(float heading) =>
        (new(MathF.Cos(heading), 0f, MathF.Sin(heading)), new(-MathF.Sin(heading), 0f, MathF.Cos(heading)));

    /// <summary>A point in a pig's frame (metres ahead, up from the feet, aside) where it stands now, bucking as it bucks.</summary>
    public static Vector3 OnBody(in Pig p, Vector3 local)
    {
        var pivot = Pivot(p);
        return p.Position + Frame(p.Heading).Ahead * pivot.X + Vector3.UnitY * (pivot.Y + p.Hop) + Turned(p, local - pivot);
    }
    /// <summary>A way in a pig's frame, as the pig is turned now.</summary>
    public static Vector3 OnBodyWay(in Pig p, Vector3 local) => Turned(p, local);

    private static Vector3 Pivot(in Pig p) => new(BuckPivot.X * p.Scale, BuckPivot.Y * p.Scale, 0f);
    // (Nose down by Tilt about the side axis, as the renderer turns the model; then into the world.)
    private static Vector3 Turned(in Pig p, Vector3 v)
    {
        float c = MathF.Cos(p.Tilt), s = MathF.Sin(p.Tilt);
        var (ahead, side) = Frame(p.Heading);
        return ahead * (v.X * c + v.Y * s) + Vector3.UnitY * (v.Y * c - v.X * s) + side * v.Z;
    }

    /// <summary>
    /// Where an arrow that struck the pig <paramref name="p"/> at <paramref name="at"/> stays, in its
    /// frame (metres ahead, up, aside): its middle, for an arrow <paramref name="half"/> metres long
    /// each way of it, and its way, at one of the set places (<see cref="Rump"/>, <see cref="Flank"/>,
    /// <see cref="Back"/>) by the part struck; <paramref name="already"/> arrows in it before this
    /// one move it aside on a spiral round the place, its tail fanned out.
    /// </summary>
    public static (Vector3 Middle, Vector3 Way) ArrowSpot(in Pig p, Vector3 at, float half, int already = 0)
    {
        var (ahead, side) = Frame(p.Heading);
        var rel = (at - p.Position) / MathF.Max(p.Scale, 1e-3f);
        float along = Vector3.Dot(rel, ahead), aside = Vector3.Dot(rel, side);
        var (spot, way, u, v) = rel.Y >= BodyTop ? Back : along < -0.35f ? Rump : along > 0.3f ? Back : Flank;
        if (already > 0)
        {
            // (The golden angle: each on its own side of those before.)
            float turn = already * 2.4f, reach = MathF.Min(SpreadMost, SpreadStep * MathF.Sqrt(already));
            var outward = u * MathF.Cos(turn) + v * MathF.Sin(turn);
            (spot, way) = (spot + outward * reach, Vector3.Normalize(way - outward * SpreadFan));
        }
        var flip = new Vector3(1f, 1f, aside < 0f ? -1f : 1f);
        (spot, way) = (spot * flip * p.Scale, way * flip);
        return (spot + way * (ArrowDepth * p.Scale - half), way);
    }

    /// <summary>Where the arrows' aid draws them (<see cref="Arrows"/>): the middle of each pig's body.</summary>
    public void ArrowMarks(List<Vector3> into)
    {
        foreach (var herd in _cells.Values)
            if (herd is not null)
                foreach (var p in herd.Pigs) into.Add(p.Position + new Vector3(0f, 0.5f * (BodyLow + BodyTop) * p.Scale + p.Hop, 0f));
    }

    /// <summary>
    /// The pig an arrow flying from <paramref name="from"/> to <paramref name="to"/> meets first (in
    /// pieces of 5 cm against its body), and where; it bolts away along the shot, far, bucking. Null if none.
    /// </summary>
    public (int Id, Vector3 At)? Shot(Vector3 from, Vector3 to)
    {
        float length = Vector3.Distance(from, to);
        int pieces = Math.Max(1, (int)MathF.Ceiling(length / 0.05f));
        foreach (var herd in _cells.Values)
        {
            if (herd is null) continue;
            for (int i = 0; i < herd.Pigs.Length; i++)
            {
                ref var p = ref herd.Pigs[i];
                if (Vector3.DistanceSquared(p.Position, from) > (length + 2f * p.Scale + 1f) * (length + 2f * p.Scale + 1f)) continue;
                var (ahead, side) = Frame(p.Heading);
                for (int k = 0; k <= pieces; k++)
                {
                    var at = Vector3.Lerp(from, to, k / (float)pieces);
                    var rel = (at - p.Position - Vector3.UnitY * p.Hop) / p.Scale;
                    float along = Vector3.Dot(rel, ahead);
                    if (rel.Y < BodyLow || rel.Y > BodyTop || along < BodyBack || along > BodyFront || MathF.Abs(Vector3.Dot(rel, side)) > BodySide) continue;
                    var flight = new Vector2(to.X - from.X, to.Z - from.Z);
                    flight = flight.LengthSquared() > 1e-8f ? Vector2.Normalize(flight) : new Vector2(MathF.Cos(p.Heading), MathF.Sin(p.Heading));
                    float angle = MathF.Atan2(flight.Y, flight.X) + (herd.Random.NextSingle() - 0.5f) * 0.8f;
                    var pos = new Vector2(p.Position.X, p.Position.Z);
                    Begin(ref herd.Minds[i], Doing.Trot, BoltSeconds, pos + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (BoltFar + BoltMore * herd.Random.NextSingle()));
                    herd.Minds[i].Buck = BuckSeconds;
                    (herd.Minds[i].Startle, herd.Minds[i].Leap, herd.Minds[i].Then) = (Startle.None, 0f, 0);
                    return (p.Id, at);
                }
            }
        }
        return null;
    }

    /// <summary>An arrow came down at <paramref name="at"/> without striking: those near start and look at it.</summary>
    public void Startled(Vector3 at)
    {
        var spot = new Vector2(at.X, at.Z);
        float reach = NearMiss + ShyDistance;
        foreach (var herd in _cells.Values)
        {
            if (herd is null) continue;
            var random = herd.Random;
            int reacting = 0, first = -1;
            bool alike = true, curious = false;
            for (int i = 0; i < herd.Pigs.Length; i++)
            {
                ref var m = ref herd.Minds[i];
                var pos = new Vector2(herd.Pigs[i].Position.X, herd.Pigs[i].Position.Z);
                float distance = Vector2.Distance(pos, spot);
                if (distance > reach || m.Buck > 0f || (m.Doing == Doing.Trot && m.Then == 0)) continue;
                float near = 1f - distance / reach;
                if (random.NextSingle() < 0.35f * (1f - near)) continue; // (it takes no notice)
                float roll = random.NextSingle();
                m.Startle = near > 0.45f ? (roll < 0.7f ? Startle.Leap : roll < 0.85f ? Startle.Skitter : Startle.Glance)
                    : (roll < 0.55f ? Startle.Glance : roll < 0.85f ? Startle.Leap : Startle.Skitter);
                m.StartleAt = _time + 0.04f + 0.3f * random.NextSingle() + 0.4f * (1f - near);
                m.Arrow = spot;
                m.Curious = !curious && random.NextSingle() < 0.45f;
                curious |= m.Curious;
                if (first < 0) first = i;
                else alike &= m.Startle == herd.Minds[first].Startle;
                reacting++;
            }
            // (Never all of them the same way.)
            if (reacting > 1 && alike)
            {
                ref var m = ref herd.Minds[first];
                m.Startle = m.Startle == Startle.Leap ? Startle.Glance : Startle.Leap;
            }
        }
    }

    /// <summary>
    /// Whether a herd lives in the square (cellX, cellZ), where its home is and how many pigs it
    /// counts: from the seed and the square alone.
    /// </summary>
    public bool HerdAt(int cellX, int cellZ, out Vector2 home, out int count)
    {
        home = default;
        count = MinHerd + Math.Min((int)(Hash(cellX, cellZ, 1) * (MaxHerd - MinHerd + 1)), MaxHerd - MinHerd);
        float chance = HerdChance + _kind.Mountains * _terrain.MountainShare((cellX + 0.5f) * Cell, (cellZ + 0.5f) * Cell);
        if (Hash(cellX, cellZ, 0) >= chance) return false;
        // A few places in the square are tried in turn for pasture in the open: short grass or
        // bare ground only (in the tall grass a herd cannot be seen: the user found none).
        for (int attempt = 0; attempt < 12; attempt++)
        {
            var at = new Vector2(cellX + 0.1f + 0.8f * Hash(cellX, cellZ, 2 + attempt * 2), cellZ + 0.1f + 0.8f * Hash(cellX, cellZ, 3 + attempt * 2)) * Cell;
            if (!Pasture(at) || (_kind.Open && !Open(at))) continue;
            home = at;
            return true;
        }
        return false;
    }

    public void Update(Vector3 player, float dt)
    {
        if (dt <= 0f) return;
        // Bound movement per ground check even when a rendering frame stalls.
        while (dt > 0f)
        {
            float step = MathF.Min(dt, 1f / 60f);
            Step(player, step);
            dt -= step;
        }
    }

    private void Step(Vector3 player, float dt)
    {
        _time += dt;
        var me = new Vector2(player.X, player.Z);
        if (_time >= _lookAt)
        {
            _lookAt = _time + 0.5f;
            LookAround(me);
        }

        _shown.Clear();
        foreach (var herd in _cells.Values)
        {
            if (herd is null) continue;
            if (_time >= herd.MoveAt && herd.Pen is null)
            {
                // The centre wanders on, never far from home.
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    float a = herd.Random.NextSingle() * MathF.Tau;
                    var to = herd.Home + new Vector2(MathF.Cos(a), MathF.Sin(a)) * HerdRoam * MathF.Sqrt(herd.Random.NextSingle());
                    if (!Pasture(to) || (_kind.Open && !Open(to))) continue;
                    herd.Center = to;
                    break;
                }
                herd.MoveAt = _time + 12f + 14f * herd.Random.NextSingle();
            }
            for (int i = 0; i < herd.Pigs.Length; i++) UpdatePig(herd, i, me, dt);
            KeepApart(herd, dt);
            _shown.AddRange(herd.Pigs);
        }
    }

    // Herds wake in the squares near the player and are forgotten in those left behind.
    private void LookAround(Vector2 me)
    {
        int x0 = (int)MathF.Floor((me.X - WakeDistance) / Cell), x1 = (int)MathF.Floor((me.X + WakeDistance) / Cell);
        int z0 = (int)MathF.Floor((me.Y - WakeDistance) / Cell), z1 = (int)MathF.Floor((me.Y + WakeDistance) / Cell);
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
        {
            if (_cells.ContainsKey((x, z))) continue;
            if (!HerdAt(x, z, out var home, out int count)) _cells[(x, z)] = null;
            else if (Vector2.DistanceSquared(home, me) < WakeDistance * WakeDistance)
                _cells[(x, z)] = Wake(home, count, unchecked(x * 73856093 ^ z * 19349663 ^ _seed ^ _kind.Salt * 83492791));
        }
        // (The pens' herds, under keys of their own: the pen's middle to the decimetre.)
        foreach (var (min, max) in Pens?.Invoke(me, WakeDistance) ?? [])
        {
            var home = (min + max) / 2f;
            var key = (int.MinValue, unchecked((int)MathF.Round(home.X * 10f) * 1_000_003 ^ (int)MathF.Round(home.Y * 10f)));
            if (_cells.ContainsKey(key) || Vector2.DistanceSquared(home, me) > WakeDistance * WakeDistance) continue;
            int seed = unchecked(key.Item1 * 73856093 ^ key.Item2 * 19349663 ^ _seed ^ 0x5EED);
            int count = new Random(seed).NextSingle() < 0.5f ? 2 : 3;
            var herd = Wake(home, count, seed, grown: count - 1, pen: (min, max));
            _cells[key] = herd;
        }
        _gone.Clear();
        foreach (var (key, herd) in _cells)
        {
            var at = herd?.Home ?? new Vector2(key.X + 0.5f, key.Z + 0.5f) * Cell;
            if (key.X == int.MaxValue) at = herd!.Center; // (the debug herd)
            if (Vector2.DistanceSquared(at, me) > (SleepDistance + Cell) * (SleepDistance + Cell)
                || (herd is not null && Vector2.DistanceSquared(at, me) > SleepDistance * SleepDistance)) _gone.Add(key);
        }
        foreach (var key in _gone) _cells.Remove(key);
    }

    private Herd Wake(Vector2 home, int count, int seed, int? grown = null, (Vector2 Min, Vector2 Max)? pen = null)
    {
        var random = new Random(seed);
        var herd = new Herd { Home = home, Center = home, Random = random, MoveAt = _time + 6f + 10f * random.NextSingle(), Pen = pen };
        var pigs = new List<Pig>(count);
        var minds = new List<Mind>(count);
        float homeY = pen is null ? _terrain.Height(home.X, home.Y) : GroundAt(home, _terrain.Height(home.X, home.Y) + 0.5f);
        _penned = pen is not null;
        for (int k = 0; k < count; k++)
        {
            float a = random.NextSingle() * MathF.Tau, r = 0.8f + 2.2f * MathF.Sqrt(random.NextSingle());
            var at = Kept(herd, home + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r);
            float y = GroundAt(at, homeY);
            float heading = random.NextSingle() * MathF.Tau, stride = random.NextSingle(), wait = 3f * random.NextSingle();
            // (The first are grown; the rest of a herd are young ones of various sizes.)
            float scale = k < (grown ?? _kind.Grown) ? _kind.GrownSize + _kind.GrownVary * random.NextSingle() : _kind.YoungSize + _kind.YoungVary * random.NextSingle();
            if (!Standable(at, y) || MathF.Abs(y - homeY) > 1.1f) continue;
            pigs.Add(new Pig { Position = new Vector3(at.X, y, at.Y), Heading = heading, Scale = scale, Stride = stride, Id = ++_serial });
            minds.Add(new Mind { Doing = Doing.Idle, Until = _time + wait, GroundY = y });
        }
        herd.Pigs = pigs.ToArray();
        herd.Minds = minds.ToArray();
        return herd;
    }

    // A point kept inside the herd's pen, if it has one.
    private static Vector2 Kept(Herd herd, Vector2 p) =>
        herd.Pen is { } pen ? Vector2.Clamp(p, pen.Min + new Vector2(PenKeep), Vector2.Max(pen.Min + new Vector2(PenKeep), pen.Max - new Vector2(PenKeep))) : p;

    private void UpdatePig(Herd herd, int index, Vector2 player, float dt)
    {
        _penned = herd.Pen is not null;
        ref var p = ref herd.Pigs[index];
        ref var m = ref herd.Minds[index];
        var random = herd.Random;
        var pos = new Vector2(p.Position.X, p.Position.Z);
        var away = pos - player;
        float distance = away.Length();
        if (distance < ShyDistance && m.Doing != Doing.Trot)
        {
            // Nearly stepped on: a short trot aside, each to its own side.
            float angle = MathF.Atan2(away.Y, away.X) + (random.NextSingle() - 0.5f) * 1.4f;
            Begin(ref m, Doing.Trot, 1.2f + 0.8f * random.NextSingle(), pos + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (3f + 2f * random.NextSingle()));
            (m.Startle, m.Then) = (Startle.None, 0);
        }
        if (m.Startle != Startle.None && _time >= m.StartleAt) React(herd, ref p, ref m, pos);
        if (_time >= m.Until) Choose(herd, ref m, pos, p);
        m.Target = Kept(herd, m.Target); // (in a pen, wherever it would go: a bolt, a trot aside, ends at the fence)

        // Walking or trotting toward the target: turning as it goes.
        float speed = 0f;
        if (m.Doing is Doing.Walk or Doing.Trot or Doing.Creep)
        {
            var to = m.Target - pos;
            if (to.LengthSquared() < 0.2f * 0.2f) Choose(herd, ref m, pos, p);
            else
            {
                float turn = MathF.IEEERemainder(MathF.Atan2(to.Y, to.X) - p.Heading, MathF.Tau);
                float rate = m.Doing == Doing.Trot ? 6f : 2.5f;
                p.Heading += Math.Clamp(turn, -rate * dt, rate * dt);
                speed = (m.Doing == Doing.Trot ? TrotSpeed : WalkSpeed * (0.6f + 0.8f * p.Scale) * (m.Doing == Doing.Creep ? 0.55f : 1f)) * MathF.Max(0f, MathF.Cos(turn));
            }
        }
        else if (m.Doing == Doing.Look || m.Leap > 0f)
        {
            // Turning to face the arrow (quick in the jump, then slower, each at its own pace).
            var to = m.Arrow - pos;
            if (to.LengthSquared() > 1e-4f)
            {
                float turn = MathF.IEEERemainder(MathF.Atan2(to.Y, to.X) - p.Heading, MathF.Tau);
                float rate = m.Leap > 0f ? 9f : 3f + 2f * p.Scale;
                p.Heading += Math.Clamp(turn, -rate * dt, rate * dt);
            }
        }
        speed = m.Speed + Math.Clamp(speed - m.Speed, -8f * dt, (m.Doing == Doing.Trot ? 10f : 2.5f) * dt);

        if (speed > 0f)
        {
            var facing = new Vector2(MathF.Cos(p.Heading), MathF.Sin(p.Heading));
            var next = pos + facing * speed * dt;
            var probe = pos + facing * MathF.Max(0.25f, 0.75f * p.Scale);
            float ahead = GroundAt(probe, m.GroundY), rise = ahead - m.GroundY;
            if (rise > MaxUp || rise < -MaxDown || !Standable(probe, ahead))
            {
                // Something in the way: stop and think of something else.
                speed = 0f;
                Begin(ref m, Doing.Idle, 0.5f + random.NextSingle(), pos);
            }
            else pos = next;
        }
        m.Speed = speed;
        float leapt = 0f;
        if (m.Leap > 0f)
        {
            // The jump back, away from the arrow, if the ground lets it.
            m.Leap = MathF.Max(0f, m.Leap - dt);
            leapt = MathF.Sin(MathF.PI * (1f - m.Leap / LeapSeconds));
            var next = pos + m.LeapWay * dt;
            float landing = GroundAt(next, m.GroundY);
            if (MathF.Abs(landing - m.GroundY) < MaxUp && Standable(next, landing)) pos = next;
        }
        if (m.Buck > 0f)
        {
            // Hop with the nose up, then kick the rump up; at each hop a swerve, one side then the other.
            int hops = (int)((BuckSeconds - m.Buck) / BuckCycle);
            m.Buck = MathF.Max(0f, m.Buck - dt);
            float through = (BuckSeconds - m.Buck) / BuckCycle;
            if ((int)through != hops && m.Buck > 0f)
            {
                float swerve = ((int)through % 2 == 0 ? 1f : -1f) * BuckSwerve, c = MathF.Cos(swerve), s = MathF.Sin(swerve);
                var off = m.Target - pos;
                m.Target = pos + new Vector2(off.X * c - off.Y * s, off.X * s + off.Y * c);
            }
            float wave = MathF.Sin(through % 1f * MathF.Tau);
            p.Hop = BuckHop * p.Scale * MathF.Max(0f, wave);
            p.Tilt = -(wave > 0f ? BuckRear : BuckKick) * wave;
        }
        else if (leapt > 0f)
        {
            p.Hop = LeapHop * p.Scale * leapt;
            p.Tilt = -LeapRear * leapt;
        }
        else p.Hop = p.Tilt = 0f;
        pos = Kept(herd, pos);
        m.GroundY = GroundAt(pos, m.GroundY);
        float y = float.Lerp(p.Position.Y, m.GroundY, 1f - MathF.Exp(-14f * dt));
        p.Position = new Vector3(pos.X, y, pos.Y);

        // The poses, eased; the gait quickens into the trot.
        float ease = 1f - MathF.Exp(-7f * dt);
        p.Walk += ((speed > 0.05f ? 1f : 0f) - p.Walk) * ease;
        p.Run += (Math.Clamp((speed - 1.2f) / 1.4f, 0f, 1f) - p.Run) * ease;
        p.Eat += ((m.Doing == Doing.Graze ? 1f : 0f) - p.Eat) * ease;
        p.Stride = (p.Stride + dt * float.Lerp(1.3f, 3.3f, p.Run)) % 1f;
        if (p.Eat > 0.01f) p.EatClip = (p.EatClip + dt / DipSeconds) % 1f;
        else p.EatClip = 0f;
    }

    // An arrow fell near: it starts as it was set to (Startled).
    private void React(Herd herd, ref Pig p, ref Mind m, Vector2 pos)
    {
        var random = herd.Random;
        var away = pos - m.Arrow;
        away = away.LengthSquared() > 1e-4f ? Vector2.Normalize(away) : -new Vector2(MathF.Cos(p.Heading), MathF.Sin(p.Heading));
        var startle = m.Startle;
        m.Startle = Startle.None;
        m.Speed = 0f;
        if (startle == Startle.Skitter)
        {
            // A few metres off at a trot, then a look back.
            float angle = MathF.Atan2(away.Y, away.X) + (random.NextSingle() - 0.5f) * 1.2f;
            Begin(ref m, Doing.Trot, 1.6f, pos + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (2f + 2.5f * random.NextSingle()));
            m.Then = 3;
            return;
        }
        if (startle == Startle.Leap)
        {
            float swerve = (random.NextSingle() - 0.5f) * 0.9f, c = MathF.Cos(swerve), s = MathF.Sin(swerve);
            m.Leap = LeapSeconds;
            m.LeapWay = new Vector2(away.X * c - away.Y * s, away.X * s + away.Y * c) * (LeapReach * p.Scale * (0.8f + 0.5f * random.NextSingle()) / LeapSeconds);
        }
        Begin(ref m, Doing.Look, m.Leap + 1.2f + 2.6f * random.NextSingle(), pos);
        m.Then = m.Curious ? 2 : 0;
    }

    // What follows a start: a look at the arrow, creeping up to it, sniffing it.
    private void Follow(Herd herd, ref Mind m, in Pig p, Vector2 pos)
    {
        var random = herd.Random;
        int then = m.Then;
        m.Then = 0;
        if (then == 3)
        {
            Begin(ref m, Doing.Look, 1f + 2.4f * random.NextSingle(), pos);
            m.Then = m.Curious ? 2 : 0;
            return;
        }
        var to = m.Arrow - pos;
        float stop = 0.25f + 0.9f * p.Scale;
        if (then == 2 && to.Length() > stop + 0.2f)
        {
            Begin(ref m, Doing.Creep, 8f, m.Arrow - Vector2.Normalize(to) * stop);
            m.Then = 1;
            return;
        }
        Begin(ref m, Doing.Graze, 1.5f + 1.8f * random.NextSingle(), pos);
    }

    // What next (after a start, what follows it): walk to a spot near the herd's centre, graze, or stand.
    private void Choose(Herd herd, ref Mind m, Vector2 pos, in Pig p)
    {
        if (m.Then > 0) { Follow(herd, ref m, p, pos); return; }
        var random = herd.Random;
        float roll = random.NextSingle();
        // (A pig left behind by its herd's centre goes after it rather than grazing on.)
        if (roll < 0.35f || Vector2.DistanceSquared(pos, herd.Center) > (HerdSpread + 2f) * (HerdSpread + 2f))
        {
            float a = random.NextSingle() * MathF.Tau, r = HerdSpread * MathF.Sqrt(random.NextSingle());
            Begin(ref m, Doing.Walk, 14f, herd.Center + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r);
        }
        else if (roll < 0.75f) Begin(ref m, Doing.Graze, 2.5f + 4f * random.NextSingle(), pos);
        else Begin(ref m, Doing.Idle, 1f + 2.5f * random.NextSingle(), pos);
    }

    private void Begin(ref Mind m, Doing doing, float seconds, Vector2 target)
    {
        m.Doing = doing;
        m.Until = _time + seconds;
        m.Target = target;
    }

    // Two pigs of a herd standing in one another ease apart.
    private void KeepApart(Herd herd, float dt)
    {
        _penned = herd.Pen is not null;
        for (int i = 0; i < herd.Pigs.Length; i++)
        for (int j = i + 1; j < herd.Pigs.Length; j++)
        {
            ref var a = ref herd.Pigs[i];
            ref var b = ref herd.Pigs[j];
            var delta = new Vector2(a.Position.X - b.Position.X, a.Position.Z - b.Position.Z);
            float room = 0.7f * (a.Scale + b.Scale), distance = delta.Length();
            if (distance >= room || distance < 1e-4f) continue;
            var push = delta / distance * MathF.Min(room - distance, 1.5f * dt) * 0.5f;
            Nudge(ref a, ref herd.Minds[i], push);
            Nudge(ref b, ref herd.Minds[j], -push);
        }
    }

    private void Nudge(ref Pig p, ref Mind m, Vector2 by)
    {
        var to = new Vector2(p.Position.X + by.X, p.Position.Z + by.Y);
        float y = GroundAt(to, m.GroundY);
        if (MathF.Abs(y - m.GroundY) > 0.05f || !Standable(to, y)) return;
        p.Position = new Vector3(to.X, p.Position.Y, to.Y);
    }

    // The ground under a point for a pig at about height y: the terrain, or a block it stands on.
    private float GroundAt(Vector2 p, float y) => _ground.Height(p.X, p.Y, y + 0.6f, 0f);

    // Dry ground clear of trunks, at height y.
    private bool Standable(Vector2 p, float y) =>
        y > TerrainField.WaterLevel + 0.25f && TrunkIn?.Invoke(p - new Vector2(0.2f), p + new Vector2(0.2f)) != true && (_penned || KeptOut?.Invoke(p) != true);

    // Where a herd may live and its centre wander: dry, gentle ground out of the snow and the
    // desert, with no spire, nothing built and no trunk on it.
    private bool Pasture(Vector2 p)
    {
        float h = _terrain.Height(p.X, p.Y);
        return h > TerrainField.WaterLevel + 1f
            && (GroundMaterials.Snow(p.X, p.Y) < 0.3f || _kind.Cool >= 1f) // (the snowy lands only for what bears all the cool: the rabbits)
            && _terrain.Cool(p.X, p.Y, h) <= _kind.Cool
            && GroundMaterials.Desert(p.X, p.Y, h) < _kind.Desert
            && _terrain.Normal(p.X, p.Y).Y > 0.9f
            && GroundAt(p, h) - h < 0.05f
            && KeptOut?.Invoke(p) != true
            && TrunkIn?.Invoke(p - new Vector2(0.5f), p + new Vector2(0.5f)) != true;
    }

    // Where the grass does not hide a pig: short, or hardly any.
    private static bool Open(Vector2 p) =>
        GroundMaterials.ShortGrass(p.X, p.Y) > 0.5f || GroundMaterials.GrassCover(p.X, p.Y) < 0.3f;

    private float Hash(int x, int z, int salt)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + z * 668265263 + (_seed + (salt + _kind.Salt) * 7919) * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65536f;
        }
    }
}
