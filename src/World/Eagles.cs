using System.Numerics;

namespace Alone.World;

/// <summary>World transform and continuous poses, shared by scene and shadow passes.</summary>
public readonly record struct Eagle(Vector3 Position, float Heading, float Bank, float Scale, float Phase,
    float Grounded, float Flap, float Pitch, float Walk, float Peck, float Stride, float Alert, float AirHeight);

/// <summary>Dark origami raptors that soar, land on open ground, forage, watch and take flight again.</summary>
public sealed class Eagles
{
    private const int Count = 2;
    private const float FearRadius = 13f, Clearance = 38f, Feet = 0.95f;
    private enum Doing { Soar, Land, Idle, Walk, Peck, Takeoff }
    private struct Bird
    {
        public Doing Doing;
        public Vector3 Position, Velocity;
        public Vector2 Center, Target;
        public float Heading, Bank, Scale, Phase, Radius, Angle, Direction;
        public float Until, LeaveAt, Grounded, Flap, Pitch, Walk, Peck, Stride, Alert;
    }
    private readonly TerrainField _terrain;
    private readonly Ground _ground;
    private readonly Random _random = new(777);
    private readonly Bird[] _birds = new Bird[Count];
    private readonly Eagle[] _eagles = new Eagle[Count];
    private bool _started;
    private float _time;
    private readonly bool _demo = Environment.GetEnvironmentVariable("ALONE_EAGLES") == "1";
    public Func<Vector2, Vector2, bool>? TrunkIn { get; set; }
    public Func<Vector3, float, bool>? NearBlock { get; set; }
    public IReadOnlyList<Eagle> All => _eagles;
    public string DebugState => string.Join("; ", _birds.Select(b =>
        $"{b.Doing} ({b.Position.X:0.0}, {b.Position.Y:0.0}, {b.Position.Z:0.0})"));

    public Eagles(TerrainField terrain, Ground ground)
    {
        _terrain = terrain;
        _ground = ground;
        for (int i = 0; i < Count; i++)
            _birds[i] = new Bird {
                Scale = 2.2f + 0.6f * _random.NextSingle(), Phase = _random.NextSingle() * 100f,
                Radius = 42f + 23f * _random.NextSingle(), Angle = _random.NextSingle() * MathF.Tau,
                Direction = i % 2 == 0 ? 1f : -1f };
    }

    public void Update(Vector3 player, float dt, float time)
    {
        _time = time;
        var me = Xz(player);
        for (int i = 0; i < Count; i++)
        {
            ref var b = ref _birds[i];
            if (!_started)
            {
                b.Center = me + Facing(i * 2.4f) * 25f;
                var at = b.Center + Facing(b.Angle) * b.Radius;
                b.Position = new(at.X, AirFloor(at) + Clearance, at.Y);
                b.Heading = b.Angle + b.Direction * MathF.PI / 2f;
                b.Velocity = new Vector3(MathF.Cos(b.Heading), 0, MathF.Sin(b.Heading)) * 11f;
                Begin(ref b, Doing.Soar, 9f + i * 14f);
                // A reproducible view using the normal behavior and poses.
                if (_demo && i == 0 && FindLanding(ref b, me, player, near: true))
                {
                    b.Position = Standing(b.Target, b.Scale);
                    b.Grounded = 1f;
                    b.Velocity = Vector3.Zero;
                    b.Heading = MathF.Atan2(me.Y - b.Target.Y, me.X - b.Target.X);
                    b.LeaveAt = time + 30f;
                    Begin(ref b, Doing.Idle, 3f);
                }
            }
            float distance = Vector3.Distance(b.Position - Vector3.UnitY * Feet * b.Scale, player);
            bool onGround = b.Doing is Doing.Idle or Doing.Walk or Doing.Peck;
            bool afraid = distance < FearRadius && b.Doing != Doing.Takeoff;
            if (afraid || (onGround && (time >= b.LeaveAt || !Open(Xz(b.Position), b.Scale))))
                Takeoff(ref b, me, afraid);

            float walk = 0f, peck = 0f, grounded = 0f, flap = 0f, pitch = 0f;
            if (b.Doing is Doing.Soar or Doing.Land or Doing.Takeoff)
            {
                var at = Xz(b.Position);
                Vector3 wanted;
                float speed;
                if (b.Doing == Doing.Soar)
                {
                    b.Center = Vector2.Lerp(b.Center, me, 1f - MathF.Exp(-dt * 0.035f));
                    b.Angle += b.Direction * dt * 11f / b.Radius;
                    var orbit = b.Center + Facing(b.Angle) * b.Radius;
                    wanted = new(orbit.X, AirFloor(orbit) + Clearance + 8f * MathF.Sin(time * 0.19f + b.Phase), orbit.Y);
                    speed = 11f;
                    flap = 0.15f + 0.35f * MathF.Max(0, MathF.Sin(time * 0.45f + b.Phase));
                    if (time >= b.Until)
                    {
                        if (FindLanding(ref b, me, player)) Begin(ref b, Doing.Land, 24f);
                        else b.Until = time + 8f;
                    }
                }
                else if (b.Doing == Doing.Land)
                {
                    wanted = Standing(b.Target, b.Scale);
                    float remaining = Vector2.Distance(at, b.Target);
                    speed = Math.Clamp(remaining * 0.7f, 2f, 10f);
                    flap = 0.65f;
                    pitch = 0.25f * (1f - Math.Clamp(remaining / 16f, 0f, 1f));
                    if (!Open(b.Target, b.Scale) || time >= b.Until) Takeoff(ref b, me, false);
                    else if (remaining < 0.65f && MathF.Abs(b.Position.Y - wanted.Y) < 0.35f)
                    {
                        b.Position = wanted;
                        b.Velocity = Vector3.Zero;
                        b.LeaveAt = time + 18f + 22f * _random.NextSingle();
                        Begin(ref b, Doing.Idle, 2f + _random.NextSingle());
                    }
                }
                else
                {
                    wanted = new(b.Target.X, MathF.Max(AirFloor(b.Target), AirFloor(at)) + Clearance, b.Target.Y);
                    speed = 17f;
                    flap = 1f;
                    pitch = 0.32f;
                    if (time >= b.Until && b.Position.Y > AirFloor(at) + 22f)
                    {
                        b.Center = Xz(b.Position) - Facing(b.Angle) * b.Radius;
                        Begin(ref b, Doing.Soar, 24f + 18f * _random.NextSingle());
                    }
                }
                if (b.Doing is Doing.Soar or Doing.Land or Doing.Takeoff) Fly(ref b, wanted, speed, dt);
            }
            if (b.Doing is Doing.Idle or Doing.Walk or Doing.Peck)
            {
                grounded = 1f;
                flap = pitch = 0f;
                if (time >= b.Until) Choose(ref b);
                var at = Xz(b.Position);
                // Stop foraging and face an approaching intruder before taking flight.
                // The gap between watching and escaping gives the player a readable warning.
                if (distance < 24f)
                {
                    Begin(ref b, Doing.Idle, 0.6f);
                    var intruder = me - at;
                    Turn(ref b, MathF.Atan2(intruder.Y, intruder.X), dt * 3f);
                }
                if (b.Doing == Doing.Walk)
                {
                    var to = b.Target - at;
                    float turn = Turn(ref b, MathF.Atan2(to.Y, to.X), dt * 2.5f);
                    float speed = 1.1f * MathF.Max(0, MathF.Cos(turn));
                    var next = at + Facing(b.Heading) * MathF.Min(speed * dt, to.Length());
                    if (to.Length() < 0.2f || !Open(next, b.Scale)
                        || MathF.Abs(_terrain.Height(next.X, next.Y) - _terrain.Height(at.X, at.Y)) > 0.55f)
                        Begin(ref b, Doing.Idle, 1f);
                    else { at = next; walk = speed; b.Stride += dt * speed * 3.5f; }
                }
                peck = b.Doing == Doing.Peck ? 1f : 0f;
                var standing = Standing(at, b.Scale);
                b.Position = new(at.X, float.Lerp(b.Position.Y, standing.Y, 1f - MathF.Exp(-dt * 12f)), at.Y);
            }
            float ease = 1f - MathF.Exp(-dt * 6f);
            b.Grounded = float.Lerp(b.Grounded, grounded, ease);
            b.Flap = float.Lerp(b.Flap, flap, ease);
            b.Pitch = float.Lerp(b.Pitch, pitch, ease);
            b.Walk = float.Lerp(b.Walk, walk, ease);
            b.Peck = float.Lerp(b.Peck, peck, ease);
            b.Alert = float.Lerp(b.Alert, distance < 24f ? 1f : 0f, ease);
            b.Bank *= 1f - grounded * ease;
            _eagles[i] = new(b.Position, b.Heading, b.Bank, b.Scale, b.Phase,
                b.Grounded, b.Flap, b.Pitch, b.Walk, b.Peck, b.Stride, b.Alert,
                (b.Position.Y - AirFloor(Xz(b.Position))) / b.Scale);
        }
        _started = true;
    }

    private void Fly(ref Bird b, Vector3 target, float speed, float dt)
    {
        Vector3 delta = target - b.Position;
        var flat = Xz(delta);
        float turn = flat.LengthSquared() > 0.01f ? Turn(ref b, MathF.Atan2(flat.Y, flat.X), dt * 1.4f) : 0f;
        var forward = Facing(b.Heading);
        float horizontal = MathF.Min(speed, flat.Length() * 1.5f) * MathF.Max(0.15f, MathF.Cos(turn));
        var velocity = new Vector3(forward.X * horizontal, Math.Clamp(delta.Y * 1.1f, -10f, 13f), forward.Y * horizontal);
        b.Velocity = Vector3.Lerp(b.Velocity, velocity, 1f - MathF.Exp(-dt * 3f));
        var next = b.Position + b.Velocity * dt;
        var at = Xz(next);
        float floor = AirFloor(at) + Feet * b.Scale;
        if (floor > b.Position.Y + 0.6f)
        {
            // A ridge or spire must cause a climb, never a vertical teleport.
            next.X = b.Position.X; next.Z = b.Position.Z;
            floor = AirFloor(Xz(b.Position)) + Feet * b.Scale;
            b.Target = at + Facing(b.Heading + 0.8f) * 45f;
            Begin(ref b, Doing.Takeoff, 6f);
            b.Velocity = Vector3.UnitY * 13f;
        }
        if (next.Y < floor) { next.Y = floor; b.Velocity.Y = MathF.Max(0, b.Velocity.Y); }
        if (NearBlock?.Invoke(next, b.Scale * 2f) == true
            || (TrunkIn?.Invoke(at - new Vector2(b.Scale), at + new Vector2(b.Scale)) == true && next.Y < AirFloor(at) + 22f))
        {
            // Stop before an obstacle, climb and steer around it.
            next.X = b.Position.X; next.Z = b.Position.Z;
            b.Target = at + Facing(b.Heading + 0.8f) * 45f;
            Begin(ref b, Doing.Takeoff, 6f);
            b.Velocity = Vector3.UnitY * 13f;
        }
        b.Position = next;
        b.Bank = float.Lerp(b.Bank, Math.Clamp(turn * -0.6f, -0.55f, 0.55f), 1f - MathF.Exp(-dt * 3f));
    }
    private void Takeoff(ref Bird b, Vector2 player, bool afraid)
    {
        var away = Xz(b.Position) - player;
        if (away.LengthSquared() < 0.01f) away = Facing(b.Heading);
        b.Target = Xz(b.Position) + (afraid ? Vector2.Normalize(away) : Facing(b.Heading)) * 65f;
        Begin(ref b, Doing.Takeoff, 6f);
    }
    private void Choose(ref Bird b)
    {
        float roll = _random.NextSingle();
        if (roll < 0.45f)
        {
            b.Target = Xz(b.Position) + Facing(_random.NextSingle() * MathF.Tau) * (3f + 5f * _random.NextSingle());
            Begin(ref b, Doing.Walk, 5f + 3f * _random.NextSingle());
        }
        else Begin(ref b, roll < 0.75f ? Doing.Peck : Doing.Idle, 2f + 3f * _random.NextSingle());
    }
    private bool FindLanding(ref Bird b, Vector2 player, Vector3 player3, bool near = false)
    {
        for (int j = 0; j < 28; j++)
        {
            float a = near && j == 0 ? 0f : _random.NextSingle() * MathF.Tau;
            float r = near ? 18f + 8f * _random.NextSingle() : 22f + 35f * _random.NextSingle();
            var p = player + Facing(a) * r;
            if (!Open(p, b.Scale) || Vector3.Distance(Standing(p, b.Scale), player3) < FearRadius + 4f) continue;
            bool occupied = false;
            foreach (var other in _birds)
                if (other.Doing != Doing.Soar && Vector2.Distance(other.Target, p) < 12f) occupied = true;
            if (occupied) continue;
            b.Target = p;
            return true;
        }
        return false;
    }
    private bool Open(Vector2 p, float scale)
    {
        float h = _terrain.Height(p.X, p.Y), radius = scale * 1.5f;
        if (h < TerrainField.WaterLevel + 1f || _terrain.Normal(p.X, p.Y).Y < 0.9f
            || _terrain.SpireHeight(p.X, p.Y) > 0f
            || TrunkIn?.Invoke(p - new Vector2(radius), p + new Vector2(radius)) == true
            || NearBlock?.Invoke(new Vector3(p.X, h + scale, p.Y), radius) == true) return false;
        foreach (var offset in (ReadOnlySpan<Vector2>)[new(radius, 0), new(-radius, 0), new(0, radius), new(0, -radius)])
        {
            var q = p + offset;
            if (MathF.Abs(_terrain.Height(q.X, q.Y) - h) > 0.55f || _terrain.SpireHeight(q.X, q.Y) > 0f) return false;
        }
        return _ground.Height(p.X, p.Y, h + 1f, 0f) - h < 0.05f;
    }
    private Vector3 Standing(Vector2 p, float scale) => new(p.X, _terrain.Height(p.X, p.Y) + Feet * scale, p.Y);
    private float AirFloor(Vector2 p) => MathF.Max(_terrain.Height(p.X, p.Y) + _terrain.SpireHeight(p.X, p.Y), TerrainField.WaterLevel);
    private void Begin(ref Bird b, Doing doing, float seconds) { b.Doing = doing; b.Until = _time + seconds; }
    private static Vector2 Xz(Vector3 p) => new(p.X, p.Z);
    private static Vector2 Facing(float a) => new(MathF.Cos(a), MathF.Sin(a));
    private static float Turn(ref Bird b, float heading, float step)
    {
        float turn = MathF.IEEERemainder(heading - b.Heading, MathF.Tau);
        b.Heading += Math.Clamp(turn, -step, step);
        return turn;
    }
}
