using System.Numerics;

namespace Alone.World;

/// <summary>A spark to draw: where, how it flies (its streak), and how much of its life is left (1 to 0).</summary>
public readonly record struct Spark(Vector3 Position, Vector3 Velocity, float Life);

/// <summary>
/// The sparks of the sword striking a skeleton (20 October 2026, the user's wish): a spray of hot
/// specks thrown from where the blade lands, mostly back toward the player and up, that fall,
/// bounce once or twice off the ground and die out in a fraction of a second. What they look like
/// is the renderer's (SlashRenderer); this only moves them. (A visual effect: it is not saved, and
/// its randomness need not come from the seed.)
/// </summary>
public sealed class Sparks
{
    private const float Gravity = 9.8f, Drag = 1.6f;
    private struct Speck { public Vector3 Position, Velocity; public float Life, Age; }
    private readonly List<Speck> _specks = new();
    private readonly Random _random = new();

    public int Count => _specks.Count;

    /// <summary>
    /// A spray from <paramref name="at"/>, mostly along <paramref name="toward"/> (the player's way)
    /// and up, of <paramref name="count"/> sparks; <paramref name="power"/> (0 to 1) throws them faster.
    /// </summary>
    public void Burst(Vector3 at, Vector3 toward, int count, float power = 0f)
    {
        toward = toward.LengthSquared() > 1e-6f ? Vector3.Normalize(toward) : Vector3.UnitY;
        for (int i = 0; i < count; i++)
        {
            var random = new Vector3(_random.NextSingle() * 2 - 1, _random.NextSingle() * 2 - 1, _random.NextSingle() * 2 - 1);
            var direction = Vector3.Normalize(toward * 0.9f + random + Vector3.UnitY * 0.6f);
            float speed = (1.8f + 3.2f * _random.NextSingle()) * (1f + 0.5f * power);
            _specks.Add(new Speck
            {
                Position = at + random * 0.05f,
                Velocity = direction * speed,
                Life = 0.25f + 0.4f * _random.NextSingle() * (1f + power),
            });
        }
    }

    /// <summary>Moves them: gravity, a little drag, bounces on the ground that sap the speed.</summary>
    public void Update(float dt, Ground ground)
    {
        for (int i = _specks.Count - 1; i >= 0; i--)
        {
            var s = _specks[i];
            s.Age += dt;
            if (s.Age >= s.Life) { _specks.RemoveAt(i); continue; }
            s.Velocity.Y -= Gravity * dt;
            s.Velocity *= MathF.Exp(-Drag * dt);
            s.Position += s.Velocity * dt;
            float floor = ground.Height(s.Position.X, s.Position.Z, s.Position.Y + 0.3f) + 0.01f;
            if (s.Position.Y < floor)
            {
                s.Position.Y = floor;
                if (s.Velocity.Y < 0f) s.Velocity = new Vector3(s.Velocity.X * 0.5f, -s.Velocity.Y * 0.35f, s.Velocity.Z * 0.5f);
            }
            _specks[i] = s;
        }
    }

    public void Collect(List<Spark> into)
    {
        into.Clear();
        foreach (var s in _specks) into.Add(new Spark(s.Position, s.Velocity, 1f - s.Age / s.Life));
    }

    public void Clear() => _specks.Clear();
}
