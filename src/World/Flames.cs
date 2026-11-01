using System.Numerics;

namespace Alone.World;

/// <summary>A tongue of fire to draw: where its foot is, how big it is, and how much of its life is left (1 to 0).</summary>
public readonly record struct Flame(Vector3 Position, float Size, float Life);

/// <summary>
/// The flames that wrap a skeleton burning in the sun (23 October 2026, the user's wish: "avvolgerli
/// tra fiamme"): tongues born all over its body that rise, sway and die out in about half a second,
/// staying where they were born, so one running leaves its fire behind it. What they look like is the
/// renderer's (SlashRenderer); this only moves them. (A visual effect: it is not saved, and its
/// randomness need not come from the seed.)
/// </summary>
public sealed class Flames
{
    private struct Tongue { public Vector3 Position, Velocity; public float Size, Life, Age, Sway; }
    private readonly List<Tongue> _tongues = new();
    private readonly Random _random = new();

    public int Count => _tongues.Count;

    /// <summary>
    /// <paramref name="count"/> tongues over a body standing at <paramref name="feet"/>, up to
    /// <paramref name="height"/> and <paramref name="radius"/> round; <paramref name="size"/> about how tall each is.
    /// </summary>
    /// <param name="rise">How fast they go up, of a body on fire's (a torch's are short).</param>
    public void Wrap(Vector3 feet, float height, float radius, int count, float size, float rise = 1f)
    {
        for (int i = 0; i < count; i++)
        {
            float a = _random.NextSingle() * MathF.Tau, r = radius * MathF.Sqrt(_random.NextSingle());
            // (More over the trunk and the skull than at the feet.)
            float y = height * (0.08f + 0.92f * MathF.Sqrt(_random.NextSingle()));
            _tongues.Add(new Tongue
            {
                Position = feet + new Vector3(MathF.Cos(a) * r, y, MathF.Sin(a) * r),
                Velocity = new Vector3((_random.NextSingle() - 0.5f) * 0.4f, (1.1f + 1.1f * _random.NextSingle()) * rise, (_random.NextSingle() - 0.5f) * 0.4f),
                Size = size * (0.6f + 0.7f * _random.NextSingle()),
                Life = 0.3f + 0.35f * _random.NextSingle(),
                Sway = _random.NextSingle() * MathF.Tau,
            });
        }
    }

    /// <summary>Moves them: up, swaying a little, slowing as they die out.</summary>
    public void Update(float dt)
    {
        for (int i = _tongues.Count - 1; i >= 0; i--)
        {
            var t = _tongues[i];
            t.Age += dt;
            if (t.Age >= t.Life) { _tongues.RemoveAt(i); continue; }
            t.Position += (t.Velocity + new Vector3(MathF.Sin(t.Sway + t.Age * 14f) * 0.35f, 0f, MathF.Cos(t.Sway + t.Age * 11f) * 0.35f)) * dt;
            _tongues[i] = t;
        }
    }

    public void Collect(List<Flame> into)
    {
        into.Clear();
        foreach (var t in _tongues)
        {
            float age = t.Age / t.Life;
            // (Swelling as it catches, shrinking as it dies.)
            float size = t.Size * MathF.Min(1f, age * 5f) * (1f - 0.55f * age);
            into.Add(new Flame(t.Position, size, 1f - age));
        }
    }

    public void Clear() => _tongues.Clear();
}
