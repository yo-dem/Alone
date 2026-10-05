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
/// higher walls, water and trunks turn them back. Each bird has its own personal space: it runs
/// from an approach, eases down once clear, then turns to watch before resuming its activities.
/// </summary>
public sealed class Chickens
{
    private const int FlockCount = 4, MinFlock = 3, MaxFlock = 6;
    private const float SpawnMin = 22f, SpawnMax = 45f, ForgetDistance = 60f;
    private const float WalkSpeed = 0.55f, RunSpeed = 4f;
    private const float FlockRoam = 6f, FlockSpread = 2.5f; // how far a centre wanders at a time; how far round it they walk
    private const float HopSeconds = 0.32f, HopSpeed = 1.3f, MaxUp = 0.55f, MaxDown = 1.05f;

    private enum Doing { Idle, Walk, Peck, Flee, Alert }

    private static readonly ChickenStyle? ForcedStyle =
        Enum.TryParse<ChickenStyle>(Environment.GetEnvironmentVariable("ALONE_CHICKEN_STYLE"), true, out var s)
        && Enum.IsDefined(s) ? s : null;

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
        public float EscapeSpeed, EscapeTurn, EscapeSide, RetryAt;
        public float EscapeNext, EscapePace, EscapeHeading, Speed;
        public float StartleDistance, SafeDistance, SettleSeconds;
        public float WatchSide, WatchOffset;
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
    private readonly List<Chicken> _shown = new(FlockCount * MaxFlock);
    private float _time;
    private Vector2 _previousPlayer, _playerVelocity;
    private bool _hasPlayer;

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
        if (dt <= 0f) return;
        var me = new Vector2(player.X, player.Z);
        var velocity = _hasPlayer ? (me - _previousPlayer) / dt : Vector2.Zero;
        if (velocity.LengthSquared() > 144f) velocity = Vector2.Zero; // teleport, not pursuit
        _playerVelocity = Vector2.Lerp(_playerVelocity, velocity, 1f - MathF.Exp(-6f * dt));
        _previousPlayer = me;
        _hasPlayer = true;
        // Bound movement per collision check even when a rendering frame stalls.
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
        for (int f = 0; f < FlockCount; f++)
        {
            ref var flock = ref _flocks[f];
            if (flock.Active && Vector2.DistanceSquared(flock.Center, me) > ForgetDistance * ForgetDistance)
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
        int paceOffset = _random.Next(count);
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
            // Spread speeds across the flock so random draws cannot make everyone equally fast.
            float pace = ((k + paceOffset) % count + 0.15f + 0.7f * _random.NextSingle()) / count;
            _birds[i].EscapeSpeed = RunSpeed + 4f * pace;
            _birds[i].EscapeTurn = (_random.NextSingle() - 0.5f) * 0.8f;
            _birds[i].EscapeSide = _random.NextSingle() < 0.5f ? -1f : 1f;
            _birds[i].StartleDistance = 2.6f + 1.2f * _random.NextSingle();
            _birds[i].SafeDistance = _birds[i].StartleDistance + 1.8f + 1.2f * _random.NextSingle();
            _birds[i].SettleSeconds = 0.6f + 1.4f * _random.NextSingle();
            _birds[i].WatchSide = _random.NextSingle() < 0.5f ? -1f : 1f;
            if (!Fits(_chickens[i], at, y, _chickens[i].Heading)) _birds[i].Active = false;
        }
    }

    private void UpdateBird(ref Bird b, ref Chicken c, Vector2 player, float dt)
    {
        var pos = new Vector2(c.Position.X, c.Position.Z);
        var away = pos - player;
        float distance = away.Length();
        float approach = distance > 0.01f ? MathF.Max(0f, Vector2.Dot(_playerVelocity, away / distance)) : 0f;
        float startle = b.StartleDistance + MathF.Min(approach * 0.3f, 1.1f);
        float safe = b.SafeDistance + MathF.Min(approach * 0.35f, 1.3f);
        if (distance < startle && b.Doing != Doing.Flee)
        {
            Begin(ref b, Doing.Flee, 0.35f + 0.4f * _random.NextSingle(), pos);
            b.EscapeHeading = MathF.Atan2(away.Y, away.X) + b.EscapeTurn;
            RedirectEscape(ref b, c, pos, player);
        }
        if (b.Doing == Doing.Flee && distance >= safe - 0.12f && b.Speed < 0.3f && !b.Hopping && _time >= b.Until)
        {
            _flocks[b.Flock].Center = Vector2.Lerp(_flocks[b.Flock].Center, pos, 0.25f);
            // Usually inspect sideways with one eye; keep the chosen pose for this whole glance.
            b.WatchOffset = _random.NextSingle() < 0.08f
                ? (_random.NextSingle() - 0.5f) * 0.3f
                : b.WatchSide * (1.15f + 0.4f * _random.NextSingle());
            Begin(ref b, Doing.Alert, b.SettleSeconds + _random.NextSingle(), pos);
        }
        if (b.Doing == Doing.Alert)
        {
            // Once clear, present one eye rather than squaring the body toward the player.
            if (b.Speed < 0.4f && !b.Hopping)
            {
                float want = MathF.Atan2(-away.Y, -away.X) + b.WatchOffset
                    + 0.08f * MathF.Sin(_time * 1.3f + c.Phase);
                float turn = Math.Clamp(MathF.IEEERemainder(want - c.Heading, MathF.Tau), -2.5f * dt, 2.5f * dt);
                if (Fits(c, pos, c.Position.Y, c.Heading + turn)) c.Heading += turn;
            }
            if (_time >= b.Until && distance > startle + 0.6f && approach < 0.4f) Choose(ref b, pos);
        }
        else if (b.Doing != Doing.Flee && _time >= b.Until) Choose(ref b, pos);
        if (b.Doing == Doing.Flee && !b.Hopping && _time >= MathF.Max(b.EscapeNext, b.RetryAt))
            RedirectEscape(ref b, c, pos, player);

        // Walking or running toward the target: turning first, then going.
        float speed = 0f;
        if (b.Doing is Doing.Walk or Doing.Flee)
        {
            var to = b.Target - pos;
            if (to.LengthSquared() < 0.15f * 0.15f && !b.Hopping)
            {
                if (b.Doing == Doing.Flee)
                {
                    if (_time >= b.RetryAt) RedirectEscape(ref b, c, pos, player, reconsider: false);
                }
                else Choose(ref b, pos);
            }
            else
            {
                float want = MathF.Atan2(to.Y, to.X);
                float turn = MathF.IEEERemainder(want - c.Heading, MathF.Tau);
                float rate = b.Doing == Doing.Flee ? 7.5f : 5f;
                float heading = c.Heading + Math.Clamp(turn, -rate * dt, rate * dt);
                if (Fits(c, pos, c.Position.Y, heading)) c.Heading = heading;
                speed = (b.Doing == Doing.Flee ? b.EscapePace : WalkSpeed) * MathF.Max(0f, MathF.Cos(turn));
                if (b.Doing == Doing.Flee)
                    speed *= Math.Clamp((safe - distance) / 2f, 0f, 1f);
            }
        }
        // Each runner changes pace in its own bursts, with acceleration rather than instant jumps.
        speed = b.Speed + Math.Clamp(speed - b.Speed, -18f * dt, (b.Doing == Doing.Flee ? 22f : 5f) * dt);
        var facing = new Vector2(MathF.Cos(c.Heading), MathF.Sin(c.Heading));
        if (b.Hopping) speed = MathF.Max(speed, HopSpeed); // a hop carries it over the edge

        if (speed > 0f)
        {
            var next = pos + facing * speed * dt;
            if (!b.Hopping)
            {
                // A step just ahead: hop it if it is low enough, else turn back.
                var probe = pos + facing * MathF.Max(0.25f, 0.38f * c.Scale);
                float ahead = GroundAt(probe, b.GroundY);
                float rise = ahead - b.GroundY;
                bool blocked = rise > MaxUp || rise < -MaxDown || ahead < TerrainField.WaterLevel + 0.2f
                    || TrunkIn?.Invoke(probe - new Vector2(0.15f), probe + new Vector2(0.15f)) == true;
                if (blocked)
                {
                    speed = 0f;
                    if (_time >= b.RetryAt) Detour(ref b, c, pos, player);
                }
                else if (MathF.Abs(rise) > 0.05f)
                {
                    b.Hopping = true;
                    (b.HopFrom, b.HopTo, b.HopT) = (b.GroundY, ahead, 0f);
                }
            }
            // The entire body, including its forward head and rear tail, must stay outside walls.
            // A hop can rise in place until the body clears a low ledge; it never disables collision.
            float nextY = b.Hopping ? HopHeight(b, dt) : GroundAt(next, b.GroundY);
            if (speed > 0f && Fits(c, next, nextY, c.Heading)) pos = next;
            else
            {
                speed = 0f;
                if (!b.Hopping && _time >= b.RetryAt) Detour(ref b, c, pos, player);
            }
        }

        float y;
        if (b.Hopping)
        {
            y = HopHeight(b, dt);
            b.HopT += dt / HopSeconds;
            float u = MathF.Min(b.HopT, 1f);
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
        if (!Fits(c, pos, y, c.Heading))
        {
            // Reject vertical contact too (e.g. hopping under a low roof).
            pos = new Vector2(c.Position.X, c.Position.Z);
            y = c.Position.Y;
            b.Hopping = false;
            b.GroundY = GroundAt(pos, y);
            c.Hop = 0f;
            speed = 0f;
            if (_time >= b.RetryAt) Detour(ref b, c, pos, player);
        }
        c.Position = new Vector3(pos.X, y, pos.Y);
        b.Speed = speed;

        // The poses, eased; the legs step with the ground covered (faster when running).
        float ease = 1f - MathF.Exp(-dt * 7f);
        c.Walk += ((speed > 0.05f && !b.Hopping ? 1f : 0f) - c.Walk) * ease;
        float previousPeck = c.Peck;
        c.Peck += ((b.Doing == Doing.Peck ? 1f : 0f) - c.Peck) * ease;
        if (c.Peck > previousPeck && !Fits(c, pos, y, c.Heading)) c.Peck = previousPeck;
        if (speed > 0.05f) c.Stride += dt * (4f + 6f * speed);
    }

    // What next: walk to a spot near the flock's centre, peck, or stand looking about.
    private void Choose(ref Bird b, Vector2 pos)
    {
        float roll = _random.NextSingle();
        if (roll < 0.4f)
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

    private static float HopHeight(Bird b, float dt)
    {
        float u = MathF.Min(b.HopT + dt / HopSeconds, 1f);
        float arc = 0.12f + 0.5f * MathF.Max(0f, b.HopTo - b.HopFrom);
        return float.Lerp(b.HopFrom, b.HopTo, u * u * (3f - 2f * u)) + 4f * u * (1f - u) * arc;
    }

    // Conservative bounds contain the head, flank and tail even while looking around or pecking.
    private bool Fits(Chicken c, Vector2 pos, float y, float heading)
    {
        float rear = c.Style == ChickenStyle.Rooster ? 0.64f : 0.36f;
        float front = 0.43f + 0.22f * c.Peck;
        const float halfWidth = 0.21f;
        float cos = MathF.Cos(heading), sin = MathF.Sin(heading);
        float halfLength = (rear + front) * 0.5f * c.Scale;
        var centre = pos + new Vector2(cos, sin) * ((front - rear) * 0.5f * c.Scale);
        var extent = new Vector2(MathF.Abs(cos) * halfLength + MathF.Abs(sin) * halfWidth * c.Scale,
            MathF.Abs(sin) * halfLength + MathF.Abs(cos) * halfWidth * c.Scale) + new Vector2(0.015f);
        return !_ground.Blocked(new Vector3(centre.X - extent.X, y + 0.02f, centre.Y - extent.Y),
            new Vector3(centre.X + extent.X, y + 0.72f * c.Scale, centre.Y + extent.Y))
            && TrunkIn?.Invoke(centre - extent, centre + extent) != true;
    }

    private bool RouteClear(Chicken c, Vector2 from, Vector2 to, float y)
    {
        Vector2 delta = to - from;
        float heading = MathF.Atan2(delta.Y, delta.X);
        if (!Fits(c, from, y, heading)) return false;
        int steps = Math.Max(1, (int)MathF.Ceiling(delta.Length() / 0.4f));
        for (int i = 1; i <= steps; i++)
        {
            var point = from + delta * (i / (float)steps);
            float nextY = GroundAt(point, y), rise = nextY - y;
            if (rise > MaxUp || rise < -MaxDown || nextY < TerrainField.WaterLevel + 0.2f
                || !Fits(c, point, nextY, heading)) return false;
            y = nextY;
        }
        return true;
    }

    private void RedirectEscape(ref Bird b, Chicken c, Vector2 pos, Vector2 player, bool reconsider = true)
    {
        Vector2 fromPlayer = pos - player;
        float distance = fromPlayer.Length();
        float approach = distance > 0.01f ? MathF.Max(0f, Vector2.Dot(_playerVelocity, fromPlayer / distance)) : 0f;
        float pressure = Math.Clamp((b.SafeDistance - distance) / 2f, 0f, 1f)
            * Math.Clamp(approach / 4f, 0f, 1f);
        // Look ahead while being chased and veer consistently to one side. Each bird keeps its
        // own side, so it avoids the pursuer without reversing direction every few steps.
        float lookAhead = MathF.Min(0.25f + 0.2f * pressure,
            distance / (2f * _playerVelocity.Length() + 0.01f));
        Vector2 threat = player + _playerVelocity * lookAhead;
        Vector2 awayVector = pos - threat;
        if (awayVector.LengthSquared() < 0.01f) awayVector = fromPlayer;
        float away = MathF.Atan2(awayVector.Y, awayVector.X);
        float angle = b.EscapeHeading;
        if (reconsider)
        {
            // Reconsider sooner under pursuit; relax back to the usual short retreat once clear.
            b.EscapeNext = _time + float.Lerp(1.1f + 1.7f * _random.NextSingle(),
                0.4f + 0.35f * _random.NextSingle(), pressure);
            b.EscapePace = Math.Clamp(b.EscapeSpeed * (0.95f + 0.12f * _random.NextSingle()), 4f, 8f);
            angle = away + b.EscapeTurn * (1f - pressure)
                + b.EscapeSide * (0.6f + 0.25f * MathF.Abs(b.EscapeTurn)) * pressure;
            if (_random.NextSingle() < 0.15f)
                angle += (_random.NextSingle() < 0.5f ? -1f : 1f) * (0.2f + 0.2f * _random.NextSingle());
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            Vector2 separate = Vector2.Zero;
            for (int i = b.Flock * MaxFlock; i < (b.Flock + 1) * MaxFlock; i++)
            {
                if (!_birds[i].Active) continue;
                Vector2 delta = pos - new Vector2(_chickens[i].Position.X, _chickens[i].Position.Z);
                float distance2 = delta.LengthSquared();
                if (distance2 < 1e-6f || distance2 >= 2.2f * 2.2f) continue;
                float neighborDistance = MathF.Sqrt(distance2);
                separate += delta / neighborDistance * (1f - neighborDistance / 2.2f);
            }
            direction += separate * 0.55f;
            angle = MathF.Atan2(direction.Y, direction.X);
            // A small sideways spread, rather than a large panicked swerve.
            angle = away + Math.Clamp(MathF.IEEERemainder(angle - away, MathF.Tau), -0.95f, 0.95f);
        }
        foreach (float turn in (ReadOnlySpan<float>)[0f, 0.45f, -0.45f, 0.9f, -0.9f])
        {
            var target = pos + new Vector2(MathF.Cos(angle + turn), MathF.Sin(angle + turn)) * 2.4f;
            if (!Open(target, b.GroundY) || !RouteClear(c, pos, target, b.GroundY)) continue;
            b.Target = target;
            b.EscapeHeading = angle + turn;
            return;
        }
        Detour(ref b, c, pos, player);
    }

    private void Detour(ref Bird b, Chicken c, Vector2 pos, Vector2 player)
    {
        b.RetryAt = _time + 0.3f; // do not repeat the route search every frame against a wall
        float heading = b.Doing == Doing.Flee
            ? MathF.Atan2(pos.Y - player.Y, pos.X - player.X) + b.EscapeTurn : c.Heading;
        float side = b.EscapeTurn < 0f ? -1f : 1f;
        foreach (float turn in (ReadOnlySpan<float>)[0.6f, -0.6f, 1.2f, -1.2f, 1.8f, -1.8f, 2.4f, -2.4f, MathF.PI])
        {
            float angle = heading + turn * side;
            var target = pos + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 1.5f;
            if (!RouteClear(c, pos, target, b.GroundY)) continue;
            b.Target = target;
            if (b.Doing == Doing.Flee) b.EscapeHeading = angle;
            else Begin(ref b, Doing.Walk, 4f, target);
            return;
        }
        b.Target = pos; // cornered: stay outside the wall and try again after the cooldown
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
