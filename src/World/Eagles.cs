using System.Numerics;

namespace Alone.World;

/// <summary>Simulation poses used unchanged by scene and shadow rendering.</summary>
public readonly record struct Eagle(Vector3 Position, float Heading, float Bank, float Scale, float Phase,
    float Grounded, float Flap, float Pitch, float Walk, float Peck, float Stride, float Alert, float AirHeight,
    Vector4 Wings, Vector4 Life, Vector3 LeftFoot, Vector3 RightFoot);

/// <summary>Faceted raptors with inertial flight, flared approaches and planted, articulated feet.</summary>
public sealed class Eagles
{
    private const int Count = 2;
    private const float FearRadius = 13f, Clearance = 38f;
    public const float StandingHeight = 1.15f;
    private enum Doing { Soar, Land, Idle, Walk, Peck, Launch, Takeoff }
    private struct Bird
    {
        public Doing Doing;
        public Vector3 Position, Velocity, LeftFoot, RightFoot, LeftFrom, RightFrom;
        public Vector2 Center, Target;
        public Vector4 Wings, WingSpeed;
        public bool LeftStance, RightStance, FeetReady;
        public float Heading, TurnSpeed, Bank, BankSpeed, Scale, Phase, Radius, Angle, Direction;
        public float Until, LeaveAt, Grounded, Flap, Pitch, PitchSpeed, Walk, Peck, Stride, Alert;
        public float WingPhase, BeatUntil, RestUntil, LaunchAt, GroundSpeed;
        public float Body, BodySpeed, Impact, Look, LookSpeed, LookTarget, LookAt, PeckAt, PeckClock, PeckSpeed;
        public float Fold, FoldSpeed;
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
        _terrain = terrain; _ground = ground;
        for (int i = 0; i < Count; i++)
            _birds[i] = new Bird {
                Scale = 2.2f + 0.6f * _random.NextSingle(), Phase = _random.NextSingle() * 100f,
                Radius = 42f + 23f * _random.NextSingle(), Angle = _random.NextSingle() * MathF.Tau,
                Direction = i % 2 == 0 ? 1f : -1f, PeckClock = 10f };
    }

    public void Update(Vector3 player, float dt, float time)
    {
        // Small simulation steps also keep the spring poses stable after a long rendering frame.
        if (dt <= 0f) return;
        int steps = Math.Max(1, (int)MathF.Ceiling(dt / (1f / 60f)));
        for (int s = 0; s < steps; s++) Step(player, dt / steps, time - dt + (s + 1) * dt / steps);
    }

    private void Step(Vector3 player, float dt, float time)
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
                b.WingPhase = b.Phase;
                b.Wings = new(-0.12f, -0.08f, -0.12f, -0.08f);
                b.RestUntil = time + 1f + i;
                Begin(ref b, Doing.Soar, 9f + i * 14f);
                if (_demo && i == 0 && FindLanding(ref b, me, player, near: true))
                {
                    b.Position = Standing(b.Target, b.Scale); b.Grounded = 1f; b.Velocity = Vector3.Zero;
                    b.Fold = 1f;
                    b.Heading = MathF.Atan2(me.Y - b.Target.Y, me.X - b.Target.X);
                    b.LeaveAt = time + 30f;
                    Begin(ref b, Doing.Idle, 3f);
                }
            }
            float distance = Vector3.Distance(b.Position - Vector3.UnitY * StandingHeight * b.Scale, player);
            bool onGround = b.Doing is Doing.Idle or Doing.Walk or Doing.Peck;
            bool afraid = distance < FearRadius && b.Doing is not (Doing.Takeoff or Doing.Launch);
            if (afraid || (onGround && (time >= b.LeaveAt || !Open(Xz(b.Position), b.Scale))))
                Depart(ref b, me, afraid, onGround);

            float walk = 0f, ground = 0f, motor = 0f, crouch = 0f;
            if (b.Doing == Doing.Launch)
            {
                float t = time - b.LaunchAt;
                // Load the legs first, unfold the wings, then push off; no immediate upward slide.
                ground = 1f; // the feet support the weight until the push, even as the wings open
                crouch = t < 0.23f ? Smooth(t / 0.23f) : 1f - Smooth((t - 0.23f) / 0.25f);
                motor = 1f;
                if (t >= 0.48f)
                {
                    var away = Vector2.Normalize(b.Target - Xz(b.Position));
                    b.Velocity = new(away.X * 4f, 7f, away.Y * 4f);
                    ground = 0f;
                    b.WingPhase = MathF.PI * 0.35f; // the push is followed by a power stroke
                    Begin(ref b, Doing.Takeoff, 7f);
                }
            }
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
                    wanted = new(orbit.X, AirFloor(orbit) + Clearance + 6f * MathF.Sin(time * 0.11f + b.Phase), orbit.Y);
                    speed = 11f;
                    if (time >= b.RestUntil && time >= b.BeatUntil)
                    {
                        b.BeatUntil = time + 1.3f + _random.NextSingle();
                        b.RestUntil = b.BeatUntil + 3f + 4f * _random.NextSingle();
                    }
                    motor = time < b.BeatUntil ? 0.6f : 0f;
                    if (time >= b.Until)
                    {
                        if (FindLanding(ref b, me, player)) Begin(ref b, Doing.Land, 32f);
                        else b.Until = time + 8f;
                    }
                }
                else if (b.Doing == Doing.Land)
                {
                    float remaining = Vector2.Distance(at, b.Target);
                    var contact = Standing(b.Target, b.Scale);
                    // A sloping approach with a short flare, not a vertical descent over the target.
                    wanted = contact + Vector3.UnitY * MathF.Max(0f, remaining - 1f) * 0.4f;
                    speed = Math.Clamp(remaining * 0.65f, 0f, 12f);
                    motor = remaining < 12f ? 0.8f : 0.15f;
                    if (!Open(b.Target, b.Scale) || time >= b.Until) Depart(ref b, me, false, false);
                    else if (remaining < 0.35f && MathF.Abs(b.Position.Y - contact.Y) < 0.14f && MathF.Abs(b.Velocity.Y) < 1.2f)
                    {
                        b.Impact = Math.Clamp(MathF.Abs(b.Velocity.Y) * 0.4f + 0.15f, 0f, 1f);
                        b.Position = contact; b.Velocity = Vector3.Zero;
                        b.LeaveAt = time + 18f + 22f * _random.NextSingle();
                        b.FeetReady = false;
                        Begin(ref b, Doing.Idle, 2f + _random.NextSingle());
                    }
                }
                else
                {
                    wanted = new(b.Target.X, MathF.Max(AirFloor(b.Target), AirFloor(at)) + Clearance, b.Target.Y);
                    speed = 16f; motor = 1f;
                    if (time >= b.Until && b.Position.Y > AirFloor(at) + 22f)
                    {
                        b.Center = Xz(b.Position) - Facing(b.Angle) * b.Radius;
                        b.RestUntil = time + 2f;
                        Begin(ref b, Doing.Soar, 24f + 18f * _random.NextSingle());
                    }
                }
                if (b.Doing is Doing.Soar or Doing.Land or Doing.Takeoff) Fly(ref b, wanted, speed, dt);
            }
            if (b.Doing is Doing.Idle or Doing.Walk or Doing.Peck)
            {
                ground = 1f; motor = 0f;
                if (time >= b.Until) Choose(ref b);
                var at = Xz(b.Position);
                float desiredSpeed = 0f;
                if (distance < 24f)
                {
                    Begin(ref b, Doing.Idle, 0.6f);
                    var intruder = me - at;
                    Turn(ref b, MathF.Atan2(intruder.Y, intruder.X), dt, 1.7f);
                }
                else if (b.Doing == Doing.Walk)
                {
                    var to = b.Target - at;
                    float turn = Turn(ref b, MathF.Atan2(to.Y, to.X), dt, 1.7f);
                    desiredSpeed = MathF.Min(1.4f, to.Length() * 1.5f) * MathF.Max(0, MathF.Cos(turn));
                    if (to.Length() < 0.25f) Begin(ref b, Doing.Idle, 1f);
                }
                else b.TurnSpeed *= MathF.Exp(-dt * 5f);
                b.GroundSpeed = Approach(b.GroundSpeed, desiredSpeed, dt * 2.4f);
                var next = at + Facing(b.Heading) * b.GroundSpeed * dt;
                if (!Open(next, b.Scale) || MathF.Abs(_terrain.Height(next.X, next.Y) - _terrain.Height(at.X, at.Y)) > 0.55f)
                {
                    b.GroundSpeed = 0f; Begin(ref b, Doing.Idle, 1f);
                }
                else { at = next; walk = b.GroundSpeed / 1.4f; }
                b.Stride += (b.GroundSpeed / (1.03f * b.Scale) + MathF.Abs(b.TurnSpeed) * 0.18f) * MathF.Tau * dt;
                var standing = Standing(at, b.Scale);
                b.Position = new(at.X, float.Lerp(b.Position.Y, standing.Y, 1f - MathF.Exp(-dt * 10f)), at.Y);
                b.Velocity = Vector3.Zero;
            }
            float ease = 1f - MathF.Exp(-dt * 5f);
            b.Grounded = float.Lerp(b.Grounded, ground, ease);
            b.Flap = float.Lerp(b.Flap, motor, ease);
            b.Walk = float.Lerp(b.Walk, walk, ease);
            b.Alert = float.Lerp(b.Alert, distance < 24f ? 1f : 0f, ease);
            Animate(ref b, player, crouch, dt);
            UpdateFeet(ref b);
            SettleOverFeet(ref b);
            _eagles[i] = new(b.Position, b.Heading, b.Bank, b.Scale, b.Phase,
                b.Grounded, b.Flap, b.Pitch, b.Walk, b.Peck, b.Stride, b.Alert,
                (b.Position.Y - AirFloor(Xz(b.Position))) / b.Scale, b.Wings,
                new(b.Body, b.Look, -b.Pitch * 0.35f + b.Bank * 0.1f, b.Fold),
                FootLocal(b, b.LeftFoot, 1), FootLocal(b, b.RightFoot, -1));
        }
        _started = true;
    }

    private void Animate(ref Bird b, Vector3 player, float crouch, float dt)
    {
        float speed = Xz(b.Velocity).Length();
        float pitch = MathF.Atan2(b.Velocity.Y, MathF.Max(6f, speed));
        if (b.Doing == Doing.Land)
            pitch += 0.35f * (1f - Math.Clamp(Vector2.Distance(Xz(b.Position), b.Target) / 14f, 0f, 1f));
        Spring(ref b.Pitch, ref b.PitchSpeed, pitch * (1f - b.Grounded), 10f, 0.9f, dt);
        float bank = -MathF.Atan(b.TurnSpeed * speed / 14f) * (1f - b.Grounded);
        Spring(ref b.Bank, ref b.BankSpeed, Math.Clamp(bank, -0.65f, 0.65f), 8f, 0.85f, dt);
        b.WingPhase += dt * (5.5f + 0.35f * MathF.Sin(_time * 0.17f + b.Phase));
        float beat = Stroke(b.WingPhase), delayed = Stroke(b.WingPhase - 0.65f);
        float airHeight = (b.Position.Y - AirFloor(Xz(b.Position))) / b.Scale;
        float room = Smooth((airHeight - StandingHeight) / 4f);
        float shoulder = -0.12f + b.Flap * beat;
        float elbow = -0.08f + b.Flap * delayed * 0.65f;
        shoulder = float.Lerp(MathF.Min(shoulder, 0f), shoulder, room);
        elbow = float.Lerp(MathF.Min(elbow, 0f), elbow, room);
        float asymmetry = MathF.Sin(_time * 1.13f + b.Phase) * 0.025f + b.Bank * 0.12f;
        // Ground wings fold with rigid hinges. During the launch they unfold before the impulse.
        float fold = b.Doing == Doing.Launch ? 1f - Smooth((_time - b.LaunchAt) / 0.40f) : b.Grounded;
        Spring(ref b.Fold, ref b.FoldSpeed, fold, 18f, 0.9f, dt);
        b.Fold = Math.Clamp(b.Fold, 0f, 1f);
        Vector4 target = new(shoulder + asymmetry, elbow, shoulder - asymmetry, elbow + asymmetry);
        for (int i = 0; i < 2; i++)
        {
            float h = dt * 0.5f;
            b.WingSpeed += (target - b.Wings) * (18f * 18f * h) - b.WingSpeed * (2f * 0.85f * 18f * h);
            b.Wings += b.WingSpeed * h;
        }
        b.Impact *= MathF.Exp(-dt * 5f);
        float body = -0.16f * crouch - b.Impact * 0.10f + b.Grounded * b.Walk * 0.035f * MathF.Cos(b.Stride * 2f);
        Spring(ref b.Body, ref b.BodySpeed, body, 15f, 0.7f, dt);
        if (_time >= b.LookAt)
        {
            b.LookTarget = (_random.NextSingle() - 0.5f) * 0.7f;
            b.LookAt = _time + 0.8f + _random.NextSingle() * 2.2f;
        }
        float look = b.LookTarget;
        if (b.Alert > 0.5f)
        {
            var to = Xz(player - b.Position);
            look = Math.Clamp(MathF.IEEERemainder(MathF.Atan2(to.Y, to.X) - b.Heading, MathF.Tau), -0.7f, 0.7f);
        }
        Spring(ref b.Look, ref b.LookSpeed, look - b.TurnSpeed * 0.12f, 14f, 0.85f, dt);
        b.PeckClock += dt;
        if (b.Doing == Doing.Peck && _time >= b.PeckAt)
        {
            b.PeckClock = 0f; b.PeckAt = _time + 0.8f + _random.NextSingle() * 0.8f;
        }
        float jab = b.PeckClock < 0.18f ? Smooth(b.PeckClock / 0.18f)
            : 1f - Smooth((b.PeckClock - 0.18f) / 0.35f);
        Spring(ref b.Peck, ref b.PeckSpeed, (b.Doing == Doing.Peck ? jab : 0f) * b.Grounded, 24f, 0.8f, dt);
        b.Peck = Math.Clamp(b.Peck, 0f, 1f);
    }

    // Feet are fixed world points during stance, then lift through a curved swing to the next step.
    private void UpdateFeet(ref Bird b)
    {
        if (b.Grounded < 0.02f) { b.FeetReady = false; return; }
        if (!b.FeetReady)
        {
            b.LeftFoot = FootPoint(b, 0.14f, 1); b.RightFoot = FootPoint(b, 0.14f, -1);
            b.LeftFrom = b.LeftFoot; b.RightFrom = b.RightFoot;
            b.LeftStance = b.RightStance = true; b.FeetReady = true;
        }
        if (b.Grounded < 0.1f) { b.FeetReady = false; return; }
        UpdateFoot(ref b, 1, ref b.LeftFoot, ref b.LeftFrom, ref b.LeftStance);
        UpdateFoot(ref b, -1, ref b.RightFoot, ref b.RightFrom, ref b.RightStance);
    }
    private void UpdateFoot(ref Bird b, float side, ref Vector3 foot, ref Vector3 from, ref bool stance)
    {
        float phase = b.Stride / MathF.Tau + (side < 0 ? 0.5f : 0f);
        phase -= MathF.Floor(phase);
        bool planted = phase < 0.62f;
        if (b.Walk < 0.03f && MathF.Abs(b.TurnSpeed) < 0.03f) planted = true;
        if (planted)
        {
            if (!stance) foot = FootPoint(b, 0.36f, side);
            from = foot;
        }
        else
        {
            float u = (phase - 0.62f) / 0.38f;
            foot = Vector3.Lerp(from, FootPoint(b, 0.36f, side), Smooth(u))
                + Vector3.UnitY * MathF.Sin(u * MathF.PI) * 0.22f * b.Scale;
        }
        // A turn in place must eventually shuffle the supporting foot as well.
        if (Vector2.Distance(Xz(foot), Xz(b.Position)) > 0.65f * b.Scale) foot = FootPoint(b, 0.14f, side);
        stance = planted;
    }
    private Vector3 FootPoint(Bird b, float x, float side)
    {
        var forward = Facing(b.Heading); var right = new Vector2(-forward.Y, forward.X);
        var at = Xz(b.Position) + (forward * x + right * 0.24f * side) * b.Scale;
        return new(at.X, _ground.Height(at.X, at.Y, b.Position.Y, 0f) + 0.13f * b.Scale, at.Y);
    }
    private static void SettleOverFeet(ref Bird b)
    {
        if (b.Grounded < 0.99f) return;
        // The two bones reach 0.823 at scale 1. A supporting foot on the lower terrace must
        // lower the hips; clamping the IK alone would leave the rendered talon above its target.
        const float reach = 0.812f;
        float limit = float.PositiveInfinity;
        foreach (float side in (ReadOnlySpan<float>)[1f, -1f])
        {
            var foot = FootLocal(b, side > 0 ? b.LeftFoot : b.RightFoot, side);
            float dx = foot.X - 0.1f, dz = foot.Z - side * 0.24f;
            float height = MathF.Sqrt(MathF.Max(0f, reach * reach - dx * dx - dz * dz));
            limit = MathF.Min(limit, foot.Y + height + 0.30f);
        }
        if (b.Body > limit) { b.Body = limit; b.BodySpeed = MathF.Min(0f, b.BodySpeed); }
    }
    private static Vector3 FootLocal(Bird b, Vector3 foot, float side)
    {
        var delta = (foot - b.Position) / b.Scale;
        float c = MathF.Cos(b.Heading), s = MathF.Sin(b.Heading);
        var local = new Vector3(c * delta.X + s * delta.Z, delta.Y, -s * delta.X + c * delta.Z);
        return Vector3.Lerp(new(-0.28f, -0.62f, side * 0.24f), local, b.Grounded);
    }

    private void Fly(ref Bird b, Vector3 target, float speed, float dt)
    {
        var delta = target - b.Position; var flat = Xz(delta);
        float turn = flat.LengthSquared() > 0.01f ? Turn(ref b, MathF.Atan2(flat.Y, flat.X), dt, 1.05f) : 0f;
        var forward = Facing(b.Heading);
        float horizontal = MathF.Min(speed, flat.Length() * 1.5f) * MathF.Max(0f, MathF.Cos(turn));
        float climb = Math.Clamp(delta.Y * 0.85f, -7f, 9f);
        var desired = new Vector3(forward.X * horizontal, climb, forward.Y * horizontal);
        // Acceleration is bounded: a turn, flare or climb cannot instantly redirect the mass.
        var change = desired - b.Velocity;
        float maxChange = (b.Doing == Doing.Takeoff ? 12f : 8f) * dt;
        if (change.Length() > maxChange) change = Vector3.Normalize(change) * maxChange;
        b.Velocity += change;
        var next = b.Position + b.Velocity * dt; var at = Xz(next);
        float floor = AirFloor(at) + StandingHeight * b.Scale;
        bool ridge = floor > b.Position.Y + 0.6f;
        bool obstacle = NearBlock?.Invoke(next, b.Scale * 2f) == true
            || (TrunkIn?.Invoke(at - new Vector2(b.Scale), at + new Vector2(b.Scale)) == true && next.Y < AirFloor(at) + 22f);
        if (ridge || obstacle)
        {
            next.X = b.Position.X; next.Z = b.Position.Z;
            floor = AirFloor(Xz(b.Position)) + StandingHeight * b.Scale;
            b.Target = Xz(b.Position) + Facing(b.Heading + 0.8f) * 45f;
            Begin(ref b, Doing.Takeoff, 7f);
            b.Velocity.X *= MathF.Exp(-dt * 12f); b.Velocity.Z *= MathF.Exp(-dt * 12f);
            b.Velocity.Y = Approach(b.Velocity.Y, 9f, dt * 12f);
        }
        if (next.Y < floor) { next.Y = floor; b.Velocity.Y = MathF.Max(0, b.Velocity.Y); }
        b.Position = next;
    }
    private void Depart(ref Bird b, Vector2 player, bool afraid, bool grounded)
    {
        var away = Xz(b.Position) - player;
        if (away.LengthSquared() < 0.01f) away = Facing(b.Heading);
        b.Target = Xz(b.Position) + (afraid ? Vector2.Normalize(away) : Facing(b.Heading)) * 65f;
        b.LaunchAt = _time;
        Begin(ref b, grounded ? Doing.Launch : Doing.Takeoff, grounded ? 0.48f : 7f);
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
            b.Target = p; return true;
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
    private Vector3 Standing(Vector2 p, float scale) => new(p.X, _terrain.Height(p.X, p.Y) + StandingHeight * scale, p.Y);
    private float AirFloor(Vector2 p) => MathF.Max(_terrain.Height(p.X, p.Y) + _terrain.SpireHeight(p.X, p.Y), TerrainField.WaterLevel);
    private void Begin(ref Bird b, Doing doing, float seconds) { b.Doing = doing; b.Until = _time + seconds; }
    private static Vector2 Xz(Vector3 p) => new(p.X, p.Z);
    private static Vector2 Facing(float a) => new(MathF.Cos(a), MathF.Sin(a));
    private static float Turn(ref Bird b, float heading, float dt, float maxRate)
    {
        float turn = MathF.IEEERemainder(heading - b.Heading, MathF.Tau);
        float desired = Math.Clamp(turn * 2.8f, -maxRate, maxRate);
        b.TurnSpeed = Approach(b.TurnSpeed, desired, dt * 4f);
        float step = b.TurnSpeed * dt;
        if (MathF.Abs(step) > MathF.Abs(turn) && MathF.Sign(step) == MathF.Sign(turn)) step = turn;
        b.Heading += step; return turn;
    }
    private static float Approach(float value, float target, float amount) => value + Math.Clamp(target - value, -amount, amount);
    private static float Smooth(float u) { u = Math.Clamp(u, 0f, 1f); return u * u * (3f - 2f * u); }
    private static float Stroke(float phase)
    {
        float u = phase / MathF.Tau; u -= MathF.Floor(u);
        return u < 0.42f ? float.Lerp(-0.8f, 0.65f, Smooth(u / 0.42f)) : float.Lerp(0.65f, -0.8f, Smooth((u - 0.42f) / 0.58f));
    }
    private static void Spring(ref float value, ref float speed, float target, float omega, float damping, float dt)
    {
        for (int i = 0; i < 2; i++)
        {
            float h = dt * 0.5f;
            speed += ((target - value) * omega * omega - speed * 2f * damping * omega) * h;
            value += speed * h;
        }
    }
}
