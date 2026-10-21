using System.Numerics;

namespace Alone.World;

/// <summary>An arrow to draw: where it is, the way it points, whether it has stuck.</summary>
public readonly record struct ArrowView(int Id, Vector3 Position, Vector3 Direction, bool Stuck);

/// <summary>
/// The bow's arrows (21 October 2026): they fly under gravity, in short steps so none passes
/// through a body; the first skeleton on the way takes the shot (<see cref="Skeletons.Shot"/>: harm,
/// recoil, its guard, as the sword's), the ground or a trunk holds them, stuck, for
/// <see cref="StuckSeconds"/>. Pure; not saved (a gesture of the moment, as the sparks).
/// </summary>
public sealed class Arrows
{
    public const float Gravity = 9.8f, StuckSeconds = 12f, FlyingSeconds = 6f;
    private const float Step = 0.3f;   // (metres at most an arrow goes in one test)
    private const float Sink = 0.12f;  // (how far the point goes into what it strikes)
    private struct Arrow { public Vector3 Position, Velocity, Direction; public float Age, Damage, Power; public bool Stuck; public int Id; }
    private int _serial;
    private readonly List<Arrow> _arrows = new();

    public int Count => _arrows.Count;
    /// <summary>Skeletons struck this update and where (for sparks).</summary>
    public List<(Skeletons.Skeleton Struck, Vector3 At, bool Blocked)> Hits { get; } = new();

    /// <summary>An arrow loosed from <paramref name="from"/> with <paramref name="velocity"/>; it harms <paramref name="damage"/>, knocking down at full <paramref name="power"/>.</summary>
    public void Loose(Vector3 from, Vector3 velocity, float damage, float power)
    {
        if (velocity.LengthSquared() < 1e-4f) return;
        _arrows.Add(new Arrow { Position = from, Velocity = velocity, Direction = Vector3.Normalize(velocity), Damage = damage, Power = power, Id = ++_serial });
    }

    /// <summary>
    /// The velocity that sends an arrow at <paramref name="speed"/> from <paramref name="from"/>
    /// toward <paramref name="target"/>: along the line to it, lifted for gravity (the flight's time
    /// from the distance) by at most <see cref="MostLift"/>, so a hard shot lands where the middle of
    /// the screen was and a weak one falls short of it rather than flying up (the user's wish:
    /// "la direzione deve essere data dal mio sguardo e dalla crocetta").
    /// </summary>
    public static Vector3 Aim(Vector3 from, Vector3 target, float speed)
    {
        var d = target - from;
        float distance = d.Length();
        if (distance < 1e-3f) return Vector3.UnitY * speed;
        var straight = d / distance;
        float time = distance / speed;
        var lifted = Vector3.Normalize(d / time + new Vector3(0f, 0.5f * Gravity * time, 0f));
        float cos = Math.Clamp(Vector3.Dot(lifted, straight), -1f, 1f);
        if (cos < MathF.Cos(MostLift))
        {
            var up = lifted - straight * cos;
            lifted = up.LengthSquared() > 1e-8f ? straight * MathF.Cos(MostLift) + Vector3.Normalize(up) * MathF.Sin(MostLift) : straight;
        }
        return lifted * speed;
    }

    public const float MostLift = 3f * MathF.PI / 180f;

    public void Update(float dt, Ground ground, TreeField trees, Skeletons? skeletons)
    {
        Hits.Clear();
        for (int i = _arrows.Count - 1; i >= 0; i--)
        {
            var a = _arrows[i];
            a.Age += dt;
            if (a.Stuck ? a.Age > StuckSeconds : a.Age > FlyingSeconds) { _arrows.RemoveAt(i); continue; }
            if (a.Stuck) { _arrows[i] = a; continue; }
            int steps = Math.Max(1, (int)MathF.Ceiling(a.Velocity.Length() * dt / Step));
            float h = dt / steps;
            bool gone = false;
            for (int k = 0; k < steps && !a.Stuck && !gone; k++)
            {
                var next = a.Position + a.Velocity * h;
                a.Velocity.Y -= Gravity * h;
                if (a.Velocity.LengthSquared() > 1e-6f) a.Direction = Vector3.Normalize(a.Velocity);
                if (skeletons?.Shot(a.Position, next, a.Damage, a.Power) is { } struck)
                {
                    Hits.Add((struck, next, skeletons.LastBlocked));
                    gone = true;
                    break;
                }
                float floor = ground.Height(next.X, next.Z, a.Position.Y + 0.5f);
                var inTrunk = next;
                trees.ResolveCollision(ref inTrunk, 0.02f);
                if (next.Y <= floor || Vector2.DistanceSquared(new(inTrunk.X, inTrunk.Z), new(next.X, next.Z)) > 1e-8f)
                {
                    a.Position = next.Y <= floor ? next with { Y = floor } + a.Direction * Sink : next + a.Direction * Sink;
                    a.Stuck = true;
                    a.Age = 0f;
                    break;
                }
                a.Position = next;
            }
            if (gone) _arrows.RemoveAt(i);
            else _arrows[i] = a;
        }
    }

    public void Collect(List<ArrowView> into)
    {
        into.Clear();
        foreach (var a in _arrows) into.Add(new ArrowView(a.Id, a.Position, a.Direction, a.Stuck));
    }

    public void Clear() => _arrows.Clear();
}
