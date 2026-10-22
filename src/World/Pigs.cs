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
    /// animal); <paramref name="Desert"/> is how much desert it bears.
    /// </summary>
    public sealed record Kind(int Salt, float HerdChance, int MinHerd, int MaxHerd, int Grown, float GrownSize, float GrownVary,
        float YoungSize, float YoungVary, float WalkSpeed, float TrotSpeed, float HerdRoam, float HerdSpread, float ShyDistance, bool Open, float Desert);

    public static readonly Kind Pig = new(0, 0.85f, 3, 6, 2, 0.56f, 0.06f, 0.36f, 0.1f, 0.6f, 2.8f, 9f, 3f, 1.5f, true, 0.4f);
    /// <summary>Rabbits: small, a few together, quick to bolt (they keep their distance from the player).</summary>
    public static readonly Kind Rabbit = new(303, 0.6f, 2, 5, 2, 0.34f, 0.06f, 0.22f, 0.06f, 0.9f, 4.5f, 10f, 3.5f, 3f, true, 0.4f);
    /// <summary>Chicks: broods of tiny ones close together, where the hens used to live.</summary>
    public static readonly Kind Chick = new(404, 0.7f, 4, 8, 8, 0.2f, 0.08f, 0.2f, 0.08f, 0.5f, 2.2f, 6f, 2f, 1.2f, true, 0.4f);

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

    private enum Doing { Idle, Walk, Graze, Trot }

    private struct Mind
    {
        public Doing Doing;
        public float Until;    // when what it is doing ends
        public Vector2 Target; // where it walks (or trots) to
        public float GroundY;  // the height of the ground under it (the pig seen eases onto it)
        public float Speed;
    }

    private sealed class Herd
    {
        public Vector2 Home, Center;
        public float MoveAt;
        public required Random Random;
        public Pig[] Pigs = [];
        public Mind[] Minds = [];
    }

    private readonly TerrainField _terrain;
    private readonly Ground _ground;
    private readonly int _seed;
    // The squares looked at so far round the player (null: no herd lives there).
    private readonly Dictionary<(int X, int Z), Herd?> _cells = new();
    private readonly List<(int, int)> _gone = new();
    private readonly List<Pig> _shown = new();
    private float _time, _lookAt;
    private int _serial;
    // An arrow's hit (22 October 2026, the user's wish): the pig bolts away from the shot, farther
    // than from the player's feet (BoltFar metres and up to BoltMore more, BoltSeconds at most).
    private const float BoltFar = 14f, BoltMore = 6f, BoltSeconds = 9f;
    // Its body for the arrows: a capsule along its heading, BodyHalf × size from its middle each way,
    // BodyRadius × size round, its axis BodyHigh × size over the feet.
    private const float BodyHalf = 0.3f, BodyRadius = 0.42f, BodyHigh = 0.45f;

    public Pigs(TerrainField terrain, Ground ground, int seed, Kind? kind = null)
    {
        _kind = kind ?? Pig;
        _terrain = terrain;
        _ground = ground;
        _seed = seed;
    }

    /// <summary>Whether a trunk stands in the rectangle min..max (xz): pigs walk round them.</summary>
    public Func<Vector2, Vector2, bool>? TrunkIn { get; set; }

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

    /// <summary>
    /// The pig an arrow flying from <paramref name="from"/> to <paramref name="to"/> meets first (in
    /// pieces of 5 cm against its body), and where; it bolts away along the shot, far. Null if none.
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
                var middle = p.Position + new Vector3(0f, BodyHigh * p.Scale, 0f);
                if (Vector3.DistanceSquared(middle, from) > (length + p.Scale + 1f) * (length + p.Scale + 1f)) continue;
                var along = new Vector3(MathF.Cos(p.Heading), 0f, MathF.Sin(p.Heading)) * (BodyHalf * p.Scale);
                float radius = BodyRadius * p.Scale;
                for (int k = 0; k <= pieces; k++)
                {
                    var at = Vector3.Lerp(from, to, k / (float)pieces);
                    var rel = at - (middle - along);
                    float t = Math.Clamp(Vector3.Dot(rel, along * 2f) / (4f * along.LengthSquared()), 0f, 1f);
                    if (Vector3.DistanceSquared(rel, along * 2f * t) > radius * radius) continue;
                    var flight = new Vector2(to.X - from.X, to.Z - from.Z);
                    flight = flight.LengthSquared() > 1e-8f ? Vector2.Normalize(flight) : new Vector2(MathF.Cos(p.Heading), MathF.Sin(p.Heading));
                    float angle = MathF.Atan2(flight.Y, flight.X) + (herd.Random.NextSingle() - 0.5f) * 0.8f;
                    var pos = new Vector2(p.Position.X, p.Position.Z);
                    Begin(ref herd.Minds[i], Doing.Trot, BoltSeconds, pos + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (BoltFar + BoltMore * herd.Random.NextSingle()));
                    return (p.Id, at);
                }
            }
        }
        return null;
    }

    /// <summary>
    /// Whether a herd lives in the square (cellX, cellZ), where its home is and how many pigs it
    /// counts: from the seed and the square alone.
    /// </summary>
    public bool HerdAt(int cellX, int cellZ, out Vector2 home, out int count)
    {
        home = default;
        count = MinHerd + Math.Min((int)(Hash(cellX, cellZ, 1) * (MaxHerd - MinHerd + 1)), MaxHerd - MinHerd);
        if (Hash(cellX, cellZ, 0) >= HerdChance) return false;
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
            if (_time >= herd.MoveAt)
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

    private Herd Wake(Vector2 home, int count, int seed)
    {
        var random = new Random(seed);
        var herd = new Herd { Home = home, Center = home, Random = random, MoveAt = _time + 6f + 10f * random.NextSingle() };
        var pigs = new List<Pig>(count);
        var minds = new List<Mind>(count);
        float homeY = _terrain.Height(home.X, home.Y);
        for (int k = 0; k < count; k++)
        {
            float a = random.NextSingle() * MathF.Tau, r = 0.8f + 2.2f * MathF.Sqrt(random.NextSingle());
            var at = home + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
            float y = GroundAt(at, homeY);
            float heading = random.NextSingle() * MathF.Tau, stride = random.NextSingle(), wait = 3f * random.NextSingle();
            // (The first are grown; the rest of a herd are young ones of various sizes.)
            float scale = k < _kind.Grown ? _kind.GrownSize + _kind.GrownVary * random.NextSingle() : _kind.YoungSize + _kind.YoungVary * random.NextSingle();
            if (!Standable(at, y) || MathF.Abs(y - homeY) > 1.1f) continue;
            pigs.Add(new Pig { Position = new Vector3(at.X, y, at.Y), Heading = heading, Scale = scale, Stride = stride, Id = ++_serial });
            minds.Add(new Mind { Doing = Doing.Idle, Until = _time + wait, GroundY = y });
        }
        herd.Pigs = pigs.ToArray();
        herd.Minds = minds.ToArray();
        return herd;
    }

    private void UpdatePig(Herd herd, int index, Vector2 player, float dt)
    {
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
        }
        if (_time >= m.Until) Choose(herd, ref m, pos);

        // Walking or trotting toward the target: turning as it goes.
        float speed = 0f;
        if (m.Doing is Doing.Walk or Doing.Trot)
        {
            var to = m.Target - pos;
            if (to.LengthSquared() < 0.2f * 0.2f) Choose(herd, ref m, pos);
            else
            {
                float turn = MathF.IEEERemainder(MathF.Atan2(to.Y, to.X) - p.Heading, MathF.Tau);
                float rate = m.Doing == Doing.Trot ? 6f : 2.5f;
                p.Heading += Math.Clamp(turn, -rate * dt, rate * dt);
                speed = (m.Doing == Doing.Trot ? TrotSpeed : WalkSpeed * (0.6f + 0.8f * p.Scale)) * MathF.Max(0f, MathF.Cos(turn));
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

    // What next: walk to a spot near the herd's centre, graze, or stand.
    private void Choose(Herd herd, ref Mind m, Vector2 pos)
    {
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
        y > TerrainField.WaterLevel + 0.25f && TrunkIn?.Invoke(p - new Vector2(0.2f), p + new Vector2(0.2f)) != true;

    // Where a herd may live and its centre wander: dry, gentle ground out of the snow and the
    // desert, with no spire, nothing built and no trunk on it.
    private bool Pasture(Vector2 p)
    {
        float h = _terrain.Height(p.X, p.Y);
        return h > TerrainField.WaterLevel + 1f
            && GroundMaterials.Snow(p.X, p.Y) < 0.3f
            && GroundMaterials.Desert(p.X, p.Y) < _kind.Desert
            && _terrain.Normal(p.X, p.Y).Y > 0.9f
            && GroundAt(p, h) - h < 0.05f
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
