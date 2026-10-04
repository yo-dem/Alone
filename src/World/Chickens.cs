using System.Numerics;

namespace Alone.World;

/// <summary>
/// One glowing chicken: where its feet are, which way it faces, its size, a phase that
/// desynchronises its animation (and picks its glow colours), how much it is walking and pecking
/// (0..1 each, eased: the shader blends the poses), how far its legs have stepped (radians) and
/// how far through a hop it is (0 on the ground, up to 1 at the top of the arc).
/// </summary>
public struct Chicken
{
    public Vector3 Position;
    public float Heading; // radians, as atan2(z, x) of where it faces
    public float Scale;
    public float Phase;
    public float Walk;
    public float Peck;
    public float Stride;
    public float Hop;
    public ChickenStyle Style;
}

/// <summary>How a chicken is made: of blocks (Minecraft style), or folded of paper (origami): a hen or a rooster.</summary>
public enum ChickenStyle { Blocks, Origami, Rooster, KraftHen }

/// <summary>
/// The chickens: bioluminescent fowl scratching about the short grass in small flocks round the
/// player. A flock is born where the grass is short (FlockCount of them at most, SpawnMin..SpawnMax
/// metres away, forgotten past ForgetDistance); its centre wanders slowly over the short grass,
/// and each chicken goes its own way about it: walking to a spot near the centre, pecking,
/// standing and looking about. A terrace step is a little hop (up to MaxUp, down to MaxDown);
/// higher walls, water and trunks turn them back. One that the player comes within FleeRadius of
/// runs off.
/// </summary>
public sealed class Chickens
{
    private const int FlockCount = 4, MinFlock = 3, MaxFlock = 6;
    private const float SpawnMin = 22f, SpawnMax = 45f, ForgetDistance = 60f;
    private const float WalkSpeed = 0.55f, RunSpeed = 2.6f, FleeRadius = 3.5f, FleeSeconds = 2.2f;
    private const float FlockRoam = 6f, FlockSpread = 2.5f; // how far a centre wanders at a time; how far round it they walk
    private const float HopSeconds = 0.32f, HopSpeed = 1.3f, MaxUp = 0.55f, MaxDown = 1.05f;

    private enum Doing { Idle, Walk, Peck, Flee }

    private static readonly ChickenStyle? ForcedStyle =
        Enum.TryParse<ChickenStyle>(Environment.GetEnvironmentVariable("ALONE_CHICKEN_STYLE"), true, out var s) ? s : null;

    private struct Bird
    {
        public bool Active;
        public int Flock;
        public Doing Doing;
        public float Until;     // when what it is doing ends
        public Vector2 Target;  // where it walks (or runs) to
        public float GroundY;   // the height of the ground under it (between hops)
        public bool Hopping;
        public float HopFrom, HopTo, HopT;
    }

    private struct Flock
    {
        public bool Active;
        public Vector2 Center;
        public float MoveAt; // when the centre wanders on
    }

    private readonly TerrainField _terrain;
    private readonly Ground _ground;
    private readonly Random _random = new(4242);
    private readonly Flock[] _flocks = new Flock[FlockCount];
    private readonly Bird[] _birds = new Bird[FlockCount * MaxFlock];
    private readonly Chicken[] _chickens = new Chicken[FlockCount * MaxFlock];
    private readonly List<Chicken> _shown = new();
    private float _time;

    public Chickens(TerrainField terrain, Ground ground)
    {
        _terrain = terrain;
        _ground = ground;
    }

    /// <summary>Whether grass grows at (x, z) (not torn up): chickens are born only there.</summary>
    public Func<float, float, bool>? GrassFor { get; set; }

    /// <summary>Whether a trunk stands in the rectangle min..max (xz): chickens walk round them.</summary>
    public Func<Vector2, Vector2, bool>? TrunkIn { get; set; }

    /// <summary>The chickens about, this frame.</summary>
    public IReadOnlyList<Chicken> All => _shown;

    /// <summary>Debug (ALONE_CHICKENS=1): a flock right here, wherever it is.</summary>
    public void PlaceFlock(Vector2 center) => SpawnFlock(0, center);

    public void Update(Vector3 player, float dt)
    {
        _time += dt;
        var me = new Vector2(player.X, player.Z);
        for (int f = 0; f < FlockCount; f++)
        {
            ref var flock = ref _flocks[f];
            if (flock.Active && Vector2.Distance(flock.Center, me) > ForgetDistance)
            {
                flock.Active = false;
                for (int i = f * MaxFlock; i < (f + 1) * MaxFlock; i++) _birds[i].Active = false;
            }
            if (!flock.Active)
            {
                // A few tries a frame for a place with short grass.
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    float a = _random.NextSingle() * MathF.Tau, r = SpawnMin + (SpawnMax - SpawnMin) * _random.NextSingle();
                    var at = me + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
                    if (!Meadow(at, 0.5f)) continue;
                    SpawnFlock(f, at);
                    break;
                }
                continue;
            }
            if (_time >= flock.MoveAt)
            {
                // The centre wanders on over the short grass.
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    float a = _random.NextSingle() * MathF.Tau;
                    var to = flock.Center + new Vector2(MathF.Cos(a), MathF.Sin(a)) * FlockRoam * (0.4f + 0.6f * _random.NextSingle());
                    if (!Meadow(to, 0.3f)) continue;
                    flock.Center = to;
                    break;
                }
                flock.MoveAt = _time + 8f + 10f * _random.NextSingle();
            }
        }

        _shown.Clear();
        for (int i = 0; i < _birds.Length; i++)
        {
            if (!_birds[i].Active) continue;
            UpdateBird(ref _birds[i], ref _chickens[i], me, dt);
            _shown.Add(_chickens[i]);
        }
    }

    private void SpawnFlock(int f, Vector2 center)
    {
        _flocks[f] = new Flock { Active = true, Center = center, MoveAt = _time + 6f + 8f * _random.NextSingle() };
        int count = MinFlock + _random.Next(MaxFlock - MinFlock + 1);
        // For now every flock is a kraft rooster with his kraft hens (the user's favourite); the
        // chickens of blocks and the white paper hens are kept but left out.
        // (ALONE_CHICKEN_STYLE=blocks|origami|rooster|krafthen: only that one.)
        var style = ForcedStyle ?? ChickenStyle.KraftHen;
        for (int k = 0; k < MaxFlock; k++)
        {
            int i = f * MaxFlock + k;
            _birds[i].Active = false;
            if (k >= count) continue;
            float a = _random.NextSingle() * MathF.Tau, r = 1.6f * MathF.Sqrt(_random.NextSingle());
            var at = center + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
            float y = GroundAt(at, _terrain.Height(center.X, center.Y));
            if (y < TerrainField.WaterLevel + 0.3f) continue;
            _birds[i] = new Bird { Active = true, Flock = f, Doing = Doing.Idle, Until = _time + 2f * _random.NextSingle(), GroundY = y };
            _chickens[i] = new Chicken
            {
                Position = new Vector3(at.X, y, at.Y),
                Heading = _random.NextSingle() * MathF.Tau,
                // (The hens a little smaller than their rooster.)
                Scale = 1.15f * (1.3f + 0.3f * _random.NextSingle()) * (k > 0 && style == ChickenStyle.KraftHen ? 0.88f : 1f),
                Phase = _random.NextSingle() * 100f,
                // (A flock of paper hens has its rooster.)
                Style = k == 0 && ForcedStyle is null ? ChickenStyle.Rooster : style,
            };
        }
    }

    private void UpdateBird(ref Bird b, ref Chicken c, Vector2 player, float dt)
    {
        var pos = new Vector2(c.Position.X, c.Position.Z);
        var away = pos - player;
        if (away.Length() < FleeRadius && b.Doing != Doing.Flee)
        {
            // Off, away from the player (a little to one side), toward open ground: the first way
            // that leads somewhere it can stand, trying straight away first, then more and more to
            // the sides, then not so far. The flock settles there, away from the player; with
            // nowhere to go (cornered), it just steps back.
            float a = MathF.Atan2(away.Y, away.X) + (_random.NextSingle() - 0.5f) * 0.8f;
            Vector2? refuge = null;
            foreach (float reach in (ReadOnlySpan<float>)[6f, 3f])
            {
                foreach (float turn in (ReadOnlySpan<float>)[0f, 0.5f, -0.5f, 1f, -1f, 1.5f, -1.5f])
                {
                    var to = pos + new Vector2(MathF.Cos(a + turn), MathF.Sin(a + turn)) * reach;
                    if (Open(to, b.GroundY)) { refuge = to; break; }
                }
                if (refuge is not null) break;
            }
            Begin(ref b, Doing.Flee, FleeSeconds, refuge ?? pos + Vector2.Normalize(away + new Vector2(1e-4f)) * 1.5f);
            if (refuge is { } safe) _flocks[b.Flock].Center = safe;
        }
        if (_time >= b.Until) Choose(ref b, pos);

        // Walking or running toward the target: turning first, then going.
        float speed = 0f;
        if (b.Doing is Doing.Walk or Doing.Flee)
        {
            var to = b.Target - pos;
            if (to.Length() < 0.15f && !b.Hopping) Choose(ref b, pos);
            else
            {
                float want = MathF.Atan2(to.Y, to.X);
                float turn = MathF.IEEERemainder(want - c.Heading, MathF.Tau);
                float rate = b.Doing == Doing.Flee ? 10f : 5f;
                c.Heading += Math.Clamp(turn, -rate * dt, rate * dt);
                speed = (b.Doing == Doing.Flee ? RunSpeed : WalkSpeed) * MathF.Max(0f, MathF.Cos(turn));
            }
        }
        var facing = new Vector2(MathF.Cos(c.Heading), MathF.Sin(c.Heading));
        if (b.Hopping) speed = MathF.Max(speed, HopSpeed); // a hop carries it over the edge

        if (speed > 0f)
        {
            var next = pos + facing * speed * dt;
            if (!b.Hopping)
            {
                // A step just ahead: hop it if it is low enough, else turn back.
                var probe = pos + facing * 0.25f;
                float ahead = GroundAt(probe, b.GroundY);
                float rise = ahead - b.GroundY;
                bool blocked = rise > MaxUp || rise < -MaxDown || ahead < TerrainField.WaterLevel + 0.2f
                    || TrunkIn?.Invoke(probe - new Vector2(0.15f), probe + new Vector2(0.15f)) == true;
                if (blocked)
                {
                    speed = 0f;
                    Choose(ref b, pos, turnedBack: true);
                }
                else if (MathF.Abs(rise) > 0.05f)
                {
                    b.Hopping = true;
                    (b.HopFrom, b.HopTo, b.HopT) = (b.GroundY, ahead, 0f);
                }
            }
            if (speed > 0f) pos = next;
        }

        float y;
        if (b.Hopping)
        {
            b.HopT += dt / HopSeconds;
            float u = MathF.Min(b.HopT, 1f);
            float arc = 0.12f + 0.5f * MathF.Max(0f, b.HopTo - b.HopFrom);
            y = float.Lerp(b.HopFrom, b.HopTo, u * u * (3f - 2f * u)) + 4f * u * (1f - u) * arc;
            c.Hop = MathF.Sin(MathF.PI * u);
            if (b.HopT >= 1f)
            {
                b.Hopping = false;
                b.GroundY = GroundAt(pos, b.HopTo);
                y = b.GroundY;
                c.Hop = 0f;
            }
        }
        else
        {
            b.GroundY = GroundAt(pos, b.GroundY);
            y = b.GroundY;
        }
        c.Position = new Vector3(pos.X, y, pos.Y);

        // The poses, eased; the legs step with the ground covered (faster when running).
        float ease = 1f - MathF.Exp(-dt * 7f);
        c.Walk += ((speed > 0.05f && !b.Hopping ? 1f : 0f) - c.Walk) * ease;
        c.Peck += ((b.Doing == Doing.Peck ? 1f : 0f) - c.Peck) * ease;
        if (speed > 0.05f) c.Stride += dt * (4f + 6f * speed);
    }

    // What next: walk to a spot near the flock's centre, peck, or stand looking about.
    private void Choose(ref Bird b, Vector2 pos, bool turnedBack = false)
    {
        float roll = _random.NextSingle();
        if (turnedBack || roll < 0.4f)
        {
            var center = _flocks[b.Flock].Center;
            float a = _random.NextSingle() * MathF.Tau, r = FlockSpread * MathF.Sqrt(_random.NextSingle());
            Begin(ref b, Doing.Walk, 6f, center + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r);
        }
        else if (roll < 0.75f) Begin(ref b, Doing.Peck, 1.5f + 2.5f * _random.NextSingle(), pos);
        else Begin(ref b, Doing.Idle, 1f + 2f * _random.NextSingle(), pos);
    }

    private void Begin(ref Bird b, Doing doing, float seconds, Vector2 target)
    {
        b.Doing = doing;
        b.Until = _time + seconds;
        b.Target = target;
    }

    // The ground under a point for a chicken at about height y: the terrain, or a block it stands on.
    private float GroundAt(Vector2 p, float y) => _ground.Height(p.X, p.Y, y + 0.6f, 0f);

    // Ground a chicken at about height y could run to and stand on: dry, gentle, no spire or trunk,
    // and no higher or lower than a few hops.
    private bool Open(Vector2 p, float y)
    {
        float h = GroundAt(p, y);
        return h > TerrainField.WaterLevel + 0.3f && MathF.Abs(h - y) < 2f
            && _terrain.Normal(p.X, p.Y).Y > 0.8f
            && _terrain.SpireHeight(p.X, p.Y) <= 0f
            && TrunkIn?.Invoke(p - new Vector2(0.4f), p + new Vector2(0.4f)) != true;
    }

    // Short grass, dry, gentle ground with nothing built on it and no spire.
    private bool Meadow(Vector2 p, float shortGrass)
    {
        float h = _terrain.Height(p.X, p.Y);
        return h > TerrainField.WaterLevel + 1f
            && GroundMaterials.ShortGrass(p.X, p.Y) > shortGrass
            && GroundMaterials.Snow(p.X, p.Y) < 0.3f
            && _terrain.Normal(p.X, p.Y).Y > 0.9f
            && _terrain.SpireHeight(p.X, p.Y) <= 0f
            && GrassFor?.Invoke(p.X, p.Y) != false
            && GroundAt(p, h) - h < 0.05f;
    }
}
