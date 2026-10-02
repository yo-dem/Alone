using System.Numerics;

namespace Alone.World;

/// <summary>
/// One glowing chicken: where its feet are, which way it faces, its size, a phase that
/// desynchronises its animation (and picks its glow colours), and how much it is walking and
/// pecking (0..1 each, eased: the shader blends the poses).
/// </summary>
public struct Chicken
{
    public Vector3 Position;
    public float Heading; // radians, as atan2(z, x) of where it faces
    public float Scale;
    public float Phase;
    public float Walk;
    public float Peck;
}

/// <summary>
/// The chickens: bioluminescent fowl scratching about the short grass. For now only a debug
/// flock (ALONE_CHICKENS=1) standing ahead of the player, going through their poses in place:
/// walking, pecking, looking about.
/// </summary>
public sealed class Chickens
{
    private readonly List<Chicken> _all = new();
    private float _time;

    public IReadOnlyList<Chicken> All => _all;

    /// <summary>Debug: a few chickens round <paramref name="center"/>, standing on the ground.</summary>
    public void PlaceDemo(Vector3 center, TerrainField terrain)
    {
        _all.Clear();
        var random = new Random(5);
        for (int i = 0; i < 5; i++)
        {
            float a = i * 1.3f, r = i == 0 ? 0f : 0.9f + 0.4f * random.NextSingle();
            float x = center.X + MathF.Cos(a) * r, z = center.Z + MathF.Sin(a) * r;
            _all.Add(new Chicken
            {
                Position = new Vector3(x, terrain.Height(x, z), z),
                Heading = random.NextSingle() * MathF.Tau,
                Scale = 0.9f + 0.25f * random.NextSingle(),
                Phase = random.NextSingle() * 100f,
            });
        }
    }

    public void Update(float dt)
    {
        _time += dt;
        var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_all);
        for (int i = 0; i < span.Length; i++)
        {
            ref var c = ref span[i];
            // Each goes through walking (turning slowly, in place), pecking and standing still.
            float cycle = (_time + i * 1.7f) % 7f;
            float walk = cycle < 3f ? 1f : 0f, peck = cycle is >= 3.5f and < 5.5f ? 1f : 0f;
            float ease = 1f - MathF.Exp(-dt * 6f);
            c.Walk += (walk - c.Walk) * ease;
            c.Peck += (peck - c.Peck) * ease;
            c.Heading += c.Walk * 0.4f * dt;
        }
    }
}
