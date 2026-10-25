using System.Numerics;

namespace Alone.World;

/// <summary>A small cube to draw: which model (<see cref="Debris.ChipModel"/> or a material's), where, how turned, how big, how tinted.</summary>
public readonly record struct DebrisCube(int Model, Vector3 Position, Quaternion Rotation, float Size, Vector3 Tint);

/// <summary>
/// What flies off the things the player breaks: chips (tiny tinted cubes that spray from where the
/// blow lands, bounce and shrink away), dust and crumbs. (Until 15 October 2026, TestPersona, a
/// broken thing also spilled cubes of its material that flew into the inventory; it is gone.)
/// </summary>
public sealed class Debris
{
    public const int ChipModel = 0;
    public static int ModelOf(Resource resource) => 1 + (int)resource;

    internal const float Gravity = 14f;
    private struct Chip
    {
        public Vector3 Position, Velocity, Axis, Color;
        public float Angle, Spin, Size, Life, Age;
    }

    private readonly List<Chip> _chips = new();
    private readonly Random _random = new();

    private Vector3 RandomUnit()
    {
        var v = new Vector3(_random.NextSingle() * 2 - 1, _random.NextSingle() * 2 - 1, _random.NextSingle() * 2 - 1);
        return v.LengthSquared() > 1e-4f ? Vector3.Normalize(v) : Vector3.UnitY;
    }

    private Vector3 Horizontal()
    {
        float a = _random.NextSingle() * MathF.Tau;
        return new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
    }

    /// <summary>A spray of chips from where a blow lands, mostly back toward <paramref name="toward"/> (the player).</summary>
    /// <param name="scale">How big the chips are, beside the usual (blocks being dug throw bigger ones).</param>
    public void Chips(Vector3 at, Vector3 toward, int count, Vector3 color, Vector3 color2, float scale = 1f)
    {
        for (int i = 0; i < count; i++)
        {
            var direction = Vector3.Normalize(toward * 1.1f + RandomUnit() * 0.9f + Vector3.UnitY * 0.7f);
            AddChip(at, direction * (2f + 3f * _random.NextSingle()), (0.035f + 0.05f * _random.NextSingle()) * scale,
                0.5f + 0.6f * _random.NextSingle(), _random.NextSingle() < 0.35f ? color2 : color);
        }
    }

    /// <summary>
    /// A handful of chips thrown from <paramref name="from"/> to land about <paramref name="to"/>
    /// after <paramref name="seconds"/>, in an arc (sown seeds).
    /// </summary>
    public void Throw(Vector3 from, Vector3 to, float seconds, int count, Vector3 color, Vector3 color2)
    {
        for (int i = 0; i < count; i++)
        {
            var landing = to + Horizontal() * 0.9f * MathF.Sqrt(_random.NextSingle());
            float t = seconds * (0.85f + 0.3f * _random.NextSingle());
            var velocity = (landing - from) / t + Vector3.UnitY * (0.5f * Gravity * t);
            AddChip(from, velocity, 0.03f + 0.03f * _random.NextSingle(), t + 0.4f + 0.4f * _random.NextSingle(),
                _random.NextSingle() < 0.5f ? color2 : color);
        }
    }

    /// <summary>A puff of dust from where a blow lands: many tiny grains drifting out over a face (<paramref name="across"/> wide) and soon gone.</summary>
    /// <param name="scale">How big the grains are, beside the usual (a skeleton bursting throws a cloud).</param>
    public void Dust(Vector3 at, Vector3 toward, float across, int count, Vector3 color, float scale = 1f)
    {
        for (int i = 0; i < count; i++)
        {
            var spread = RandomUnit() * across * 0.5f;
            var velocity = toward * (0.6f + 1.2f * _random.NextSingle()) + RandomUnit() * 0.6f + Vector3.UnitY * (0.6f + 0.8f * _random.NextSingle());
            AddChip(at + spread - Vector3.Dot(spread, toward) * toward, velocity, (0.012f + 0.016f * _random.NextSingle()) * scale, 0.35f + 0.35f * _random.NextSingle(),
                Vector3.Lerp(color, Vector3.One, 0.35f));
        }
    }

    /// <summary>Crumbs of something bitten: tiny chips from around <paramref name="at"/>, thrown gently outward and soon gone.</summary>
    public void Crumbs(Vector3 at, float radius, int count, Vector3 color, Vector3 color2)
    {
        for (int i = 0; i < count; i++)
        {
            var outward = RandomUnit();
            var velocity = outward * (0.5f + 0.9f * _random.NextSingle()) + Vector3.UnitY * (0.4f + 0.7f * _random.NextSingle());
            AddChip(at + outward * radius, velocity, 0.01f + 0.014f * _random.NextSingle(), 0.45f + 0.35f * _random.NextSingle(),
                _random.NextSingle() < 0.4f ? color2 : color);
        }
    }

    /// <summary>The burst of a whole thing breaking: chips thrown out from its body (from the foot up to <paramref name="height"/>).</summary>
    public void Burst(Vector3 foot, float height, float radius, int count, Vector3 color, Vector3 color2)
    {
        for (int i = 0; i < count; i++)
        {
            var outward = Horizontal();
            var at = foot + outward * radius * _random.NextSingle() + Vector3.UnitY * height * _random.NextSingle();
            var velocity = outward * (2f + 3f * _random.NextSingle()) + Vector3.UnitY * (2f + 4f * _random.NextSingle());
            AddChip(at, velocity, 0.05f + 0.09f * _random.NextSingle(), 0.8f + 0.8f * _random.NextSingle(),
                _random.NextSingle() < 0.5f ? color2 : color);
        }
    }

    private void AddChip(Vector3 at, Vector3 velocity, float size, float life, Vector3 color) => _chips.Add(new Chip
    {
        Position = at,
        Velocity = velocity,
        Axis = RandomUnit(),
        Spin = 6f + 10f * _random.NextSingle(),
        Size = size,
        Life = life,
        Color = color * (0.85f + 0.3f * _random.NextSingle()),
    });

    /// <summary>Moves everything.</summary>
    public void Update(float dt, Ground ground)
    {
        for (int i = _chips.Count - 1; i >= 0; i--)
        {
            var c = _chips[i];
            c.Age += dt;
            if (c.Age >= c.Life)
            {
                _chips.RemoveAt(i);
                continue;
            }
            Fall(ref c.Position, ref c.Velocity, c.Size, ground, dt, out _);
            c.Angle += c.Spin * dt;
            _chips[i] = c;
        }
    }

    // Gravity, bounces off the blocks' sides and ceilings, and bounces on the ground that sap the speed.
    internal static void Fall(ref Vector3 position, ref Vector3 velocity, float size, Ground ground, float dt, out bool landed)
    {
        velocity.Y -= Gravity * dt;
        // Sideways first: into a block's side, it bounces back off it.
        var moved = position + new Vector3(velocity.X, 0, velocity.Z) * dt;
        if (!ground.Solid(position) && ground.Solid(moved))
        {
            velocity.X *= -0.3f;
            velocity.Z *= -0.3f;
        }
        else position = moved;
        // Then up or down: rising into a block, it stops under it (falling, the ground catches it).
        float y = position.Y + velocity.Y * dt;
        if (velocity.Y > 0 && !ground.Solid(position) && ground.Solid(position with { Y = y + size / 2 })) velocity.Y = 0;
        else position.Y = y;
        // Only blocks under the cube hold it up (one whose bottom is above it is a wall or a ceiling:
        // standing it on that block's top would lift it through the rock).
        float floor = ground.Height(position.X, position.Z, position.Y, blockRadius: 0f) + size / 2;
        landed = position.Y <= floor;
        if (!landed) return;
        position.Y = floor;
        if (velocity.Y < 0) velocity.Y *= -0.3f;
        velocity.X *= 0.55f;
        velocity.Z *= 0.55f;
    }

    /// <summary>Everything to draw now: chips shrink away at the end of their life.</summary>
    public void Collect(List<DebrisCube> cubes, float time)
    {
        foreach (var c in _chips)
        {
            float shrink = MathF.Min(1f, (c.Life - c.Age) / (c.Life * 0.3f));
            cubes.Add(new DebrisCube(ChipModel, c.Position, Quaternion.CreateFromAxisAngle(c.Axis, c.Angle), c.Size * shrink, c.Color));
        }
    }
}
