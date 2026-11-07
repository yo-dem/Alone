using System.Numerics;
using Alone.World;

namespace Alone;

/// <summary>
/// Player on the layered terrain: gravity, jumping and
/// inertia; steps of one layer prompt a small automatic hop, higher walls block the way (or must be
/// jumped); in deep water the player swims, moving in 3D like flying but slowly, held back by
/// the water, and floats back up to the surface when idle.
/// </summary>
public sealed class Player
{
    // Prototype-sized body for the Kenney cat. Position is at its feet.
    public const float Height = 0.9f;
    public const float BodyRadius = 0.27f;
    public const float EyeHeight = 0.68f;
    public const float SneakEyeHeight = 0.5f;

    private const float Gravity = 28f;
    public const float JumpSpeed = 8f; // (the top of the jump 1.14 m up: over a 1 m block, the user's wish; 6.5 reached 0.75 m)
    private const float MaxFallSpeed = 50f;
    // (3 until 6 November 2026: "aumenta un po' la velocità di base. Falla poco più lenta della corsa attuale", then 5.5; the same day "mi sembra
    // troppo veloce la camminata... Fai che questa attuale sia lo sprint mentre il 20% meno è la camminata": the run 5.5, the walk a fifth less,
    // 4.4. The skeletons chase at 4.5: walking they gain on one a little, running one leaves them.)
    public const float WalkSpeed = 0.8f * RunSpeed;
    private const float SneakSpeed = 0.9f;
    // The run, two taps of W (5 November 2026: "Abbassa la velocità di camminata e rendila uguale sia che abbia un arma sia che non la
    // abbia, reintroduci lo scatto col doppio w"); WalkSpeed otherwise. (Until then the character always ran, 5 m/s with something in the
    // hand, 6.8 with none, and the double W was 1.6 times that; 6.5 until the day after, then the walk's 5.5.)
    public const float RunSpeed = 6f; // (5.5 until 7 November 2026: "aumenta leggermente la velocità di crociera e di conseguenza quella dello scatto": the walk 4.8)
    private const float FlySpeed = 30f;
    private const float FlySprintSpeed = 50f;
    private const float EyeLerpRate = 15f; // how fast the camera drops/rises when sneaking

    // Inertia: how fast the velocity approaches the target (1/s, higher = snappier).
    private const float GroundAccel = 10f;  // ~95% of top speed in 0.3 s
    private const float GroundFriction = 8f; // stops in ~0.4 s
    private const float AirAccel = 2.5f;     // limited control mid-jump
    private const float AirFriction = 0.5f;  // momentum is mostly kept while airborne
    private const float FlyAccel = 4f;
    private const float FlyFriction = 3f;

    // A half-metre step triggers a short automatic hop; higher walls need a manual jump.
    private const float StepHeight = 0.55f;
    // The hop is a drawn arc rather than a throw: it starts StepHopLead seconds of travel before
    // the edge, rises quickly to clear it, floats StepHopArc above the step and settles onto it.
    private const float StepHopAirTime = 0.38f;
    private const float StepHopLandingTime = 0.16f;
    private const float StepHopArc = 0.14f;
    private const float StepHopLead = 0.4f * StepHopAirTime; // when the arc first clears the edge
    private const float StepHopCarrySpeed = 2.4f;            // kept up if the keys are released mid-hop
    // Stepping off a drop of at least StepDropMin (and under GroundSnap) the feet take the lower
    // ground at once, as for any step down, while the visible cat hops down: a slight lift off the
    // edge, then a fall that quickens, lasting StepDropTime for half a metre (longer from higher).
    private const float StepDropMin = 0.3f;
    private const float StepDropTime = 0.26f;
    private const float StepDropLift = 0.05f;
    private const float Radius = 0.3f;        // how far ahead of the feet walls are felt
    private const float StepSmoothRate = 10f; // how fast the camera catches up after a step
    // While walking, stay glued to ground that drops away by less than this in one frame
    // (two layers), so walking down steps never turns into a short fall.
    private const float GroundSnap = 1.05f;
    // For this long after leaving the ground, still climb steps like when walking: stepping off one
    // layer onto the next must not count as being airborne.
    private const float GroundGrace = 0.15f;

    // Swimming: at the surface a brisk pace (SwimSpeed, SwimSprintSpeed), with heavy drag; idle swimmers float up to rest with the head
    // above water. Wholly under the water (the eyes DiveDepth under) swimmers go as fast as
    // walking (DiveSpeed, DiveSprintSpeed), picking up speed sooner (DiveAccel), easing from the
    // surface's pace over the first DiveDepth.
    private const float SwimSpeed = 4f;
    private const float SwimSprintSpeed = 6.5f;
    private const float SwimAccel = 2.8f;
    private const float DiveSpeed = 3f, DiveSprintSpeed = 8.5f, DiveAccel = 3.5f, DiveDepth = 0.5f;
    private const float SwimDrag = 1.2f;
    private const float SwimDepth = 0.75f;   // feet this far below the surface: swimming
    private const float DiveDownSpeed = 2.5f; // (m/s down with Shift)
    private const float DiveStop = 4f;        // (how fast the swimmer stops going up or down, let alone under the water: per second)
    private const float FloatBand = 0.6f;     // (how far under the floating depth the swimmer still floats up by itself)
    public const float FloatDepth = 0.85f;   // where idle swimmers rest: head and shoulders of the 1.25 m character out (1.7 m, from the 2 m body of old, left it wholly under)
    private const float SwimClimb = 1.6f;    // swimmers can pull themselves onto ledges this high

    public Vector3 Position; // feet
    public Vector3 Velocity;
    public float Yaw;
    public float Pitch;
    public bool Flying;
    /// <summary>Running on foot (the last update's sprint, not sneaking nor guarding, nor flying).</summary>
    public bool Running { get; private set; }
    /// <summary>The sword raised to guard (the right button): the character only walks, at <see cref="GuardSpeed"/>.</summary>
    public bool Guarding;
    public const float GuardSpeed = 2.2f;
    // Slopes (25 October 2026, the user: "le salite ripide siano più faticose e quindi mi rallentino.
    // Viceversa se scendo devo aumentare la velocità"): the ground's rise along the way (metres a metre,
    // measured SlopeReach either side of the feet), past a SlopeIgnored either way, slows going up
    // (1 / (1 + UphillToll × rise)) and speeds going down (1 + DownhillGain × fall), between SlowestUphill
    // and FastestDownhill: a slope of 0.57 (one in ten of the mountains' is steeper) is run at about half
    // the speed up, a third faster down.
    private const float SlopeReach = 0.6f, SlopeIgnored = 0.05f, UphillToll = 2.2f, DownhillGain = 0.8f, SlowestUphill = 0.35f, FastestDownhill = 1.4f;

    /// <summary>How much faster (above 1) or slower the ground's slope makes a walk or a run along <paramref name="way"/> (a unit vector, flat) from <paramref name="feet"/>.</summary>
    public static float SlopePace(Ground ground, Vector3 feet, Vector3 way)
    {
        if (way == Vector3.Zero) return 1f;
        float rise = (ground.Land(feet.X + way.X * SlopeReach, feet.Z + way.Z * SlopeReach) - ground.Land(feet.X - way.X * SlopeReach, feet.Z - way.Z * SlopeReach)) / (2f * SlopeReach);
        float pace = rise > SlopeIgnored ? 1f / (1f + UphillToll * (rise - SlopeIgnored)) : rise < -SlopeIgnored ? 1f + DownhillGain * (-rise - SlopeIgnored) : 1f;
        return Math.Clamp(pace, SlowestUphill, FastestDownhill);
    }
    private Vector3 _shove;
    private const float ShoveDecay = 7f; // (a shove of v m/s carries the body v / ShoveDecay metres, most of it in a quarter of a second)

    /// <summary>A blow throws the body <paramref name="distance"/> metres along <paramref name="way"/>, slowing down; collisions as walking.</summary>
    public void Shove(Vector2 way, float distance)
    {
        if (way.LengthSquared() < 1e-6f || Flying) return;
        way = Vector2.Normalize(way) * distance * ShoveDecay;
        _shove += new Vector3(way.X, 0f, way.Y);
    }
    public bool OnGround { get; private set; }
    public bool Sneaking { get; private set; }
    public bool Swimming { get; private set; }
    /// <summary>Requested horizontal travel direction, before terrain and block collisions.</summary>
    public Vector3 MoveDirection { get; private set; }
    /// <summary>Automatic step-hop pose: 0 at takeoff, 0.75 at landing, 1 when settled; -1 otherwise.</summary>
    public float StepHopPhase => _autoHopping ? MathF.Min(_hopTime / StepHopAirTime * 0.75f, 0.75f)
        : _hopLandingTime > 0f ? 1f - _hopLandingTime / StepHopLandingTime * 0.25f : -1f;
    /// <summary>How fast (m/s, downward) the ground was hit in the last step; 0 when nothing was hit.</summary>
    /// <summary>Hop down a step, like <see cref="StepHopPhase"/>: 0 leaving the edge, 0.75 at landing, 1 when settled; -1 otherwise.</summary>
    public float StepDropPhase => _dropDuration > 0f ? MathF.Min(_dropTime / _dropDuration, 1f) * 0.75f
        : _dropLandingTime > 0f ? 1f - _dropLandingTime / StepHopLandingTime * 0.25f : -1f;
    public float Impact { get; private set; }

    private float _eyeHeight = EyeHeight;

    /// <summary>
    /// Steps are taken with a little hop up and a hop down (the kitten's way). Off, as the game
    /// plays now, the run simply goes on over them: the feet take the step at once and what is seen
    /// (character and camera, <see cref="VisualPosition"/>) eases after them.
    /// </summary>
    public bool HopsSteps;

    private float _stepOffset; // visual offset right after a step (up: negative, down: positive), eased to 0
    private float _sinceGround = float.MaxValue;
    // With the jump key held, three short steps are run between one jump and the next (a new press jumps at once).
    public const float JumpRest = 0.5f;
    private float _groundTime;
    private bool _upHeld;
    // Running at a step up, what is seen starts to rise before the feet reach it (they take it only
    // when the middle of the body is over the edge, by when the front would be inside the step): a
    // ramp from StepRampTime of travel before the body touches the step's face to its top there.
    private const float StepRampTime = 0.14f;
    private const float StepRampRise = 6f;  // m/s: the most the lift climbs (the ramp itself asks for less; a step met suddenly must not jerk)
    private const float StepRampFall = 12f; // how fast it lets go, turning away from the step
    private float _stepLift; // (visual, like _stepOffset; handed over to it when the feet take the step)
    private bool _autoHopping;
    private float _hopTime;
    private float _hopLandingTime;
    private float _hopFrom, _hopTo;
    private Vector3 _hopDirection;
    private float _dropHeight, _dropTime, _dropDuration, _dropLandingTime; // (duration 0: not hopping down)

    public Vector3 VisualPosition => Position + new Vector3(0, float.Lerp(_stepOffset, _stairY - Position.Y, _stairBlend) + _stepLift + DropOffset, 0);

    // How far above the feet the hop down still shows the cat.
    private float DropOffset
    {
        get
        {
            if (_dropDuration <= 0f) return 0f;
            float u = MathF.Min(_dropTime / _dropDuration, 1f);
            return _dropHeight * (1f - u * u) + StepDropLift * MathF.Sin(MathF.PI * u);
        }
    }

    // Something else takes over (a hop up, a jump, water): what is left of the descent just eases out.
    private void EndDrop()
    {
        _stepOffset += DropOffset;
        _dropDuration = 0f;
        _dropLandingTime = 0f;
    }
    public Vector3 Eye => VisualPosition + new Vector3(0, _eyeHeight, 0);

    public Vector3 LookDirection => new(
        MathF.Cos(Pitch) * MathF.Cos(Yaw),
        MathF.Sin(Pitch),
        MathF.Cos(Pitch) * MathF.Sin(Yaw));

    public void Look(float deltaYaw, float deltaPitch)
    {
        const float limit = 89f * MathF.PI / 180f;
        Yaw += deltaYaw;
        Pitch = Math.Clamp(Pitch + deltaPitch, -limit, limit);
    }

    /// <param name="move">x = strafe right, y = forward, both in [-1, 1].</param>
    /// <param name="down">Descends while flying, sneaks while walking.</param>
    public void Update(Ground ground, float dt, Vector2 move, bool up, bool down, bool sprint)
    {
        Impact = 0f;
        Running = false;
        Swimming = !Flying && Position.Y < TerrainField.WaterLevel - SwimDepth;
        Sneaking = down && !Flying && !Swimming;
        float eyeTarget = Sneaking ? SneakEyeHeight : EyeHeight;
        _eyeHeight = eyeTarget + (_eyeHeight - eyeTarget) * MathF.Exp(-EyeLerpRate * dt);
        _stepOffset *= MathF.Exp(-StepSmoothRate * dt);
        _hopLandingTime = MathF.Max(0f, _hopLandingTime - dt);
        _dropLandingTime = MathF.Max(0f, _dropLandingTime - dt);
        if (_dropDuration > 0f && (_dropTime += dt) >= _dropDuration)
        {
            _dropDuration = 0f;
            _dropLandingTime = StepHopLandingTime;
        }
        bool jump = up && OnGround && (!_upHeld || _groundTime >= JumpRest);
        _upHeld = up;
        if (Flying || Swimming || jump) EndDrop();

        var forward = new Vector3(MathF.Cos(Yaw), 0, MathF.Sin(Yaw));
        var right = new Vector3(-MathF.Sin(Yaw), 0, MathF.Cos(Yaw));
        var wish = forward * move.Y + right * move.X;
        if (wish.LengthSquared() > 0) wish = Vector3.Normalize(wish);
        MoveDirection = wish;

        if (Flying)
        {
            _autoHopping = false;
            _hopLandingTime = 0f;
            float speed = sprint ? FlySprintSpeed : FlySpeed;
            var target = wish * speed;
            target.Y = ((up ? 1 : 0) - (down ? 1 : 0)) * speed;
            Velocity = Approach(Velocity, target, target == Vector3.Zero ? FlyFriction : FlyAccel, dt);
        }
        else if (Swimming)
        {
            _autoHopping = false;
            _hopLandingTime = 0f;
            float under = Math.Clamp((TerrainField.WaterLevel - Eye.Y) / DiveDepth, 0f, 1f);
            float speed = float.Lerp(sprint ? SwimSprintSpeed : SwimSpeed, sprint ? DiveSprintSpeed : DiveSpeed, under);
            float accel = float.Lerp(SwimAccel, DiveAccel, under);
            var target = wish * speed;
            // Diving (the user's wish, 15 October 2026): Shift goes down toward the floor, Space back
            // up. Left alone near the surface (within FloatBand of the floating depth) the swimmer
            // floats there, head and shoulders out; deeper, it stays where it is, to look round the floor.
            float rest = TerrainField.WaterLevel - FloatDepth;
            bool hovering = !up && !down && Position.Y <= rest - FloatBand;
            target.Y = up ? speed : down ? -DiveDownSpeed : hovering ? 0f : Math.Clamp((rest - Position.Y) * 4f, -0.6f, 3f);
            Velocity = Approach(Velocity, target, target == Vector3.Zero ? SwimDrag : accel, dt);
            // (Shift or Space let go down there, the swimmer stops within half a metre or so, not drifting on for two.)
            if (hovering) Velocity.Y *= MathF.Exp(-DiveStop * dt);
        }
        else
        {
            Running = sprint && !Sneaking && !Guarding && move != Vector2.Zero;
            float speed = Sneaking ? SneakSpeed : sprint ? RunSpeed : WalkSpeed;
            if (Guarding) speed = MathF.Min(speed, GuardSpeed);
            if (OnGround) speed *= SlopePace(ground, Position, wish);
            var target = wish * speed;
            // A hop once begun is carried through: letting go of the keys must not drop the cat at the foot of the step.
            if (_autoHopping && wish == Vector3.Zero) target = _hopDirection * StepHopCarrySpeed;
            bool moving = target.LengthSquared() > 0;
            float rate = OnGround || _autoHopping ? (moving ? GroundAccel : GroundFriction) : (moving ? AirAccel : AirFriction);
            var horizontal = Approach(new Vector3(Velocity.X, 0, Velocity.Z), target, rate, dt);
            Velocity.X = horizontal.X;
            Velocity.Z = horizontal.Z;
            Velocity.Y = MathF.Max(Velocity.Y - Gravity * dt, -MaxFallSpeed);
            if (jump)
            {
                Velocity.Y = JumpSpeed;
                _autoHopping = false;
                _hopLandingTime = 0f;
            }
        }

        Move(ground, (Velocity + _shove) * dt, dt);
        _shove *= MathF.Exp(-ShoveDecay * dt);
        if (_autoHopping && (_hopTime += dt) >= StepHopAirTime)
        {
            // The arc ended without ground under the feet (stopped by something on the way): fall from here.
            _autoHopping = false;
            Velocity.Y = 0f;
        }
        TrackGround(dt);
        float lift = !HopsSteps && OnGround && !Flying && !Swimming ? StepRamp(ground) : 0f;
        _stepLift = lift > _stepLift ? MathF.Min(lift, _stepLift + StepRampRise * dt) : lift + (_stepLift - lift) * MathF.Exp(-StepRampFall * dt);
        // (Down a stair the body is shown on its line, StairDown: blended in and out over 1 / StairBlendRate s.)
        _stairBlend = Math.Clamp(_stairBlend + (StairDown(ground) ? dt : -dt) * StairBlendRate, 0f, 1f);
        if (MathF.Abs(_stairY - Position.Y) > 2f * StepHeight) _stairBlend = 0f; // (carried far from it: a fall, the start again)
    }

    // Down a stair (28 October 2026: "quando il personaggio scende dalle scale sembra quasi che voli"). The feet keep to a
    // step until the middle is BodyRadius past its edge (the ground is felt over a disc), and each step down was eased
    // at StepSmoothRate: running down twenty steps the body hung over the steps, some 0.2 m on the whole. On a stair (an
    // edge down within StairLook ahead and another past it, or a step behind) the body is now shown on the line through
    // the middles of the treads, found at the middle of the feet: half a step over the tread at the edge behind, on it at
    // its middle, half a step under at the edge ahead, where the next tread takes over; the camera goes with it.
    private const float StairLook = 0.9f, StairProbe = 0.02f, StairBlendRate = 8f;
    private float _stairY, _stairBlend; // (where on the line the body is shown, and how much of it shows)

    private bool StairDown(Ground surface)
    {
        if (!OnGround || Flying || Swimming || HopsSteps) return false; // (hopping, the steps down have their own leap)
        var way = new Vector2(Velocity.X, Velocity.Z);
        if (way.LengthSquared() < 0.25f) return false;
        way = Vector2.Normalize(way);
        // (Over the slope of the land: going down a hill is no stair.)
        float land = surface.Land(Position.X, Position.Z);
        float Top(float along, float over)
        {
            float x = Position.X + way.X * along, z = Position.Z + way.Y * along;
            return surface.Height(x, z, over + 0.1f, 0f) - (surface.Land(x, z) - land);
        }
        float tread = Top(0f, Position.Y);
        // The first edge down ahead, and the next past it (the tread's length); or a step up behind.
        float edge = -1f, next = -1f, drop = 0f;
        for (float along = StairProbe; along <= StairLook; along += StairProbe)
        {
            float below = Top(along, tread);
            if (edge < 0f)
            {
                if (tread - below > 0.1f && tread - below <= StepHeight) (edge, drop) = (along, tread - below);
                else if (MathF.Abs(below - tread) > 0.1f) return false; // (a step up, or a drop too deep: no stair)
            }
            else if (tread - drop - Top(along, tread - drop) > 0.1f) { next = along; break; }
        }
        if (edge < 0f) return false;
        // (Each edge found to a millimetre or so between its sample and the one before: found to the sample, the body went
        // down in uneven jerks of a few centimetres.)
        float Refine(float clear, float over, float level)
        {
            for (int k = 0; k < 5; k++)
            {
                float middle = (clear + over) / 2f;
                if (level - Top(middle, level) > 0.1f) over = middle; else clear = middle;
            }
            return over;
        }
        edge = Refine(MathF.Max(0f, edge - StairProbe), edge, tread);
        if (next > 0f) next = Refine(MathF.Max(edge, next - StairProbe), next, tread - drop);
        float length = next > 0f ? next - edge : -1f;
        bool above = false;
        if (length > 0f)
            for (float back = StairProbe; back <= length - edge + 0.12f && !above; back += StairProbe)
                above = Top(-back, tread + drop) - tread > 0.1f;
        if (length < 0f)
        {
            // (The last step: its tread's length from the step behind, if there is one; else no stair, a single drop.)
            for (float back = StairProbe; back <= StairLook; back += StairProbe)
                if (Top(-back, tread + drop) - tread > 0.1f) { length = edge + back; above = true; break; }
            if (length < 0f) return false;
        }
        float share = Math.Clamp(edge / MathF.Max(length, 0.05f), 0f, above ? 1f : 0.5f);
        _stairY = tread + drop * (share - 0.5f);
        return true;
    }

    /// <summary>How far up the step ahead (in the way of the run) the body is seen already; 0 with none near.</summary>
    private float StepRamp(Ground surface)
    {
        var way = new Vector2(Velocity.X, Velocity.Z);
        float speed = way.Length();
        if (speed < 0.5f) return 0f;
        way /= speed;
        float far = BodyRadius + speed * StepRampTime;
        // (A step is what rises over the slope of the land: going up a hill is no step.)
        float here = surface.Land(Position.X, Position.Z);
        float Rise(float along)
        {
            float x = Position.X + way.X * along, z = Position.Z + way.Y * along;
            float rise = surface.Height(x, z, Position.Y + StepHeight) - Position.Y - MathF.Max(surface.Land(x, z) - here, 0f);
            return rise > 0.1f && rise <= StepHeight ? rise : 0f;
        }
        const int Samples = 6;
        for (int i = 1; i <= Samples; i++)
        {
            float rise = Rise(far * i / Samples);
            if (rise == 0f) continue;
            // The edge is between this sample and the one before: found to a centimetre or so.
            float clear = far * (i - 1) / Samples, over = far * i / Samples;
            for (int k = 0; k < 4; k++)
            {
                float middle = (clear + over) / 2f;
                if (Rise(middle) > 0f) over = middle; else clear = middle;
            }
            float t = Math.Clamp((far - over) / (far - BodyRadius), 0f, 1f);
            return rise * t * t * (3f - 2f * t);
        }
        return 0f;
    }

    private void Move(Ground surface, Vector3 delta, float dt)
    {
        bool wasOnGround = OnGround || _sinceGround < GroundGrace;
        if (!Flying && !Swimming && OnGround && Velocity.Y <= 0f && (delta.X != 0f || delta.Z != 0f))
        {
            // Felt where the walls are (one axis at a time, and at the corner), but further ahead the
            // faster the cat goes, so the arc is already over the edge on reaching it.
            float reachX = MathF.Sign(delta.X) * Radius, reachZ = MathF.Sign(delta.Z) * Radius;
            float leadX = Velocity.X * StepHopLead, leadZ = Velocity.Z * StepHopLead;
            float here = surface.Land(Position.X, Position.Z);
            float Rise(float x, float z)
            {
                float rise = surface.Height(x, z, Position.Y + StepHeight) - Position.Y - MathF.Max(surface.Land(x, z) - here, 0f);
                return rise > 0.1f && rise <= StepHeight ? rise : 0f;
            }
            float ahead = Rise(Position.X + delta.X + reachX, Position.Z + delta.Z + reachZ);
            if (delta.X != 0f) ahead = MathF.Max(ahead, Rise(Position.X + delta.X + reachX + leadX, Position.Z));
            if (delta.Z != 0f) ahead = MathF.Max(ahead, Rise(Position.X, Position.Z + delta.Z + reachZ + leadZ));
            if (ahead > 0f && HopsSteps)
            {
                EndDrop();
                _autoHopping = true;
                _hopTime = 0f;
                _hopLandingTime = 0f;
                _hopFrom = Position.Y;
                _hopTo = Position.Y + ahead;
                _hopDirection = Vector3.Normalize(new Vector3(delta.X, 0f, delta.Z));
                OnGround = false;
                wasOnGround = false;
            }
        }
        if (_autoHopping)
        {
            float u = MathF.Min((_hopTime + dt) / StepHopAirTime, 1f);
            float y = u >= 1f ? _hopTo : _hopFrom + (_hopTo - _hopFrom) * (1f - (1f - u) * (1f - u)) + StepHopArc * 4f * u * (1f - u);
            delta.Y = y - Position.Y;
            Velocity.Y = dt > 0f ? delta.Y / dt : 0f;
        }
        // How high a wall ahead can be and still let the player through: a step when walking, a
        // ledge when swimming. (Without the hop a step is simply walked up, from the ground, and in
        // the air too: the land is all soft slopes, and landing on one going up must not stop the
        // run dead, as it did when a wall of a twentieth of a metre was all the air let through.
        // With the hop, nothing while airborne unless the feet are already above it.)
        float landBefore = surface.Land(Position.X, Position.Z);
        float climb = Flying ? float.MaxValue : Swimming ? SwimClimb : !HopsSteps ? StepHeight : 0.05f;

        Position.X += delta.X;
        if (delta.X != 0 && surface.Height(Position.X + MathF.Sign(delta.X) * Radius, Position.Z, Position.Y + climb) - Position.Y > climb)
        {
            Position.X -= delta.X;
            if (!_autoHopping) Velocity.X = 0; // a hop waits for its arc to clear the edge, then goes on
        }
        Position.Z += delta.Z;
        if (delta.Z != 0 && surface.Height(Position.X, Position.Z + MathF.Sign(delta.Z) * Radius, Position.Y + climb) - Position.Y > climb)
        {
            Position.Z -= delta.Z;
            if (!_autoHopping) Velocity.Z = 0;
        }

        float startY = Position.Y;
        float slope = surface.Land(Position.X, Position.Z) - landBefore; // (how much the land itself rose under the feet this frame)
        Position.Y += delta.Y;
        // (Flying, only what is at the feet counts as ground: not the top of an arch or a roof flown under.)
        float ground = surface.Height(Position.X, Position.Z, Position.Y + (Flying ? StepHeight : climb));

        OnGround = false;
        if (Position.Y <= ground)
        {
            // A step is how far the ground rose over where the feet were, not over where this
            // frame's fall took them: after a long frame (a garbage collection) gravity sinks the
            // feet several centimetres into the ground, which must not ease the camera up like a step.
            // (What the slope of the land accounts for is no step.)
            float rise = ground - startY - MathF.Max(slope, 0f);
            if (rise > 0.05f && !Flying)
            {
                // The camera eases up the step (less what was climbed already on the way to it).
                _stepOffset += MathF.Min(_stepLift, rise) - rise;
                _stepLift = 0f;
            }
            Position.Y = ground;
            if (Velocity.Y < 0 && !Flying && !Swimming) Impact = -Velocity.Y;
            if (Velocity.Y < 0) Velocity.Y = 0;
            OnGround = !Flying && !Swimming;
            if (OnGround && _autoHopping)
            {
                _hopLandingTime = StepHopLandingTime;
                _autoHopping = false;
                Velocity.Y = 0;
            }
        }
        else if (!Flying && !Swimming && !_autoHopping && wasOnGround && Velocity.Y <= 0 && Position.Y - ground < GroundSnap)
        {
            // Walking down a step: follow the ground instead of hopping off it, the camera easing down.
            // (Again, what the land's slope accounts for is no step: going down a hill the body keeps to it.)
            float drop = Position.Y - ground - MathF.Max(-slope, 0f);
            if (drop >= StepDropMin && HopsSteps)
            {
                // (A second step met before the first hop is over carries on from where the cat is seen.)
                _dropHeight = drop + DropOffset;
                _dropTime = 0f;
                _dropDuration = StepDropTime * MathF.Sqrt(_dropHeight / 0.5f);
                _dropLandingTime = 0f;
            }
            else _stepOffset += MathF.Max(drop, 0f);
            Position.Y = ground;
            Velocity.Y = 0;
            OnGround = true;
        }
    }

    /// <summary>Call once per frame after moving: tracks how long ago the player last touched the ground.</summary>
    private void TrackGround(float dt) =>
        (_sinceGround, _groundTime) = OnGround ? (0f, _groundTime + dt) : (_sinceGround + dt, 0f);

    /// <summary>Exponential approach, independent of frame rate.</summary>
    private static Vector3 Approach(Vector3 current, Vector3 target, float rate, float dt) =>
        target + (current - target) * MathF.Exp(-rate * dt);
}
