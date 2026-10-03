using System.Numerics;

namespace Alone.World;

/// <summary>One great eagle in the sky: where it is, which way it flies, how far it banks into the turn, its size and a phase of its own.</summary>
public readonly record struct Eagle(Vector3 Position, float Heading, float Bank, float Scale, float Phase);

/// <summary>
/// The great origami eagles (a test of the creatures of the sky in docs/DESIGN.md): a few huge
/// birds of folded dark paper circling slowly, high over the land around the player. Each wheels
/// about a centre that drifts after the player, at its own radius, speed, height and direction,
/// banking into the turn, rising and falling a little; it keeps well above the ground and the rock
/// spires. They do not attack yet.
/// </summary>
public sealed class Eagles
{
    private const int Count = 2;
    private const float Follow = 0.05f;      // how fast a centre drifts after the player (per second)
    private const float Clearance = 45f;     // metres above the ground (or a spire) under it, at least

    private readonly TerrainField _terrain;
    private readonly (Vector2 Center, float Radius, float Speed, float Angle, float Height, float Scale, float Phase, float Y)[] _birds;
    private readonly Eagle[] _eagles = new Eagle[Count];
    private bool _started;

    public Eagles(TerrainField terrain)
    {
        _terrain = terrain;
        var random = new Random(777);
        _birds = new (Vector2, float, float, float, float, float, float, float)[Count];
        for (int i = 0; i < Count; i++)
        {
            float direction = i % 2 == 0 ? 1f : -1f;
            float radius = 40f + 25f * random.NextSingle();
            // Slow for their size: 9-12 m/s along the circle.
            float speed = direction * (9f + 3f * random.NextSingle()) / radius;
            _birds[i] = (Vector2.Zero, radius, speed, random.NextSingle() * MathF.Tau, 15f * random.NextSingle(),
                2.2f + 0.6f * random.NextSingle(), random.NextSingle() * 100f, float.NaN); // (about 25 m across the wings)
        }
    }

    /// <summary>The eagles this frame.</summary>
    public IReadOnlyList<Eagle> All => _eagles;

    public void Update(Vector3 player, float dt, float time)
    {
        var me = new Vector2(player.X, player.Z);
        for (int i = 0; i < Count; i++)
        {
            ref var b = ref _birds[i];
            // Each circles a centre of its own, a little off the player, drifting after them.
            var wanted = me + new Vector2(MathF.Cos(i * 2.4f), MathF.Sin(i * 2.4f)) * 25f;
            b.Center = _started ? Vector2.Lerp(b.Center, wanted, 1f - MathF.Exp(-dt * Follow)) : wanted;
            b.Angle += b.Speed * dt;
            var at = b.Center + new Vector2(MathF.Cos(b.Angle), MathF.Sin(b.Angle)) * b.Radius;

            // Well clear of the ground and the spires below, easing up and down, with a slow swell.
            float ground = MathF.Max(_terrain.SmoothHeight(at.X, at.Y) + _terrain.SpireHeight(at.X, at.Y), TerrainField.WaterLevel);
            float target = ground + Clearance + b.Height + 6f * MathF.Sin(time * 0.13f + b.Phase);
            b.Y = float.IsNaN(b.Y) ? target : b.Y + (target - b.Y) * (1f - MathF.Exp(-dt * 0.4f));

            // Flying along the circle (the tangent), banked into the turn.
            float heading = b.Angle + MathF.Sign(b.Speed) * MathF.PI / 2;
            float bank = MathF.Sign(b.Speed) * (0.32f + 0.06f * MathF.Sin(time * 0.3f + b.Phase));
            _eagles[i] = new Eagle(new Vector3(at.X, b.Y, at.Y), heading, bank, b.Scale, b.Phase);
        }
        _started = true;
    }
}
