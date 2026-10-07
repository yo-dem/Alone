using System.Numerics;

namespace Alone.World;

/// <summary>A ghost as it is drawn: where it hovers (its hem), how solid it is (0..1), and a number of its own for its sway.</summary>
public readonly record struct GhostView(Vector3 Position, float Fade, float Phase);

/// <summary>
/// The ghosts of the night: veiled figures of light that appear in the dark away from the lights,
/// a few at a time, drift slowly toward the player and take health at a touch, then draw back a
/// little before returning. They fear the light of crystal and glowstone blocks: they never come
/// within <see cref="LightRadius"/> of one, and dissolve if they find themselves there, as they all
/// do at dawn. They are slower than a walk, so one can always get away, but not stand still.
/// Nothing of them is saved: every night brings its own. Pure rules, no drawing.
/// </summary>
public sealed class Ghosts
{
    public const int Max = 4;
    /// <summary>How far from the player they appear (between the two).</summary>
    public const float SpawnNear = 30f, SpawnFar = 40f;
    public const float Speed = 2f, RetreatSpeed = 3f;
    /// <summary>Health taken by a touch, and how near (on the ground) a ghost must come to touch.</summary>
    public const float Damage = 10f, TouchRadius = 1.1f;
    /// <summary>How far a crystal or glowstone block keeps them away.</summary>
    public const float LightRadius = 8f;
    private const float SpawnEvery = 4f, AppearSeconds = 2f, DissolveSeconds = 1.5f, RetreatSeconds = 2.5f;
    private const float Hover = 0.5f;
    /// <summary>A ghost left this far behind gives up and dissolves.</summary>
    public const float LostBeyond = 70f;

    private sealed class Ghost
    {
        public Vector3 Position;
        public float Fade, Retreat, Phase;
        public bool Dissolving;
    }

    private readonly TerrainField _terrain;
    private readonly Random _random;
    private readonly List<Ghost> _ghosts = new();
    private readonly List<GhostView> _views = new();
    private float _untilSpawn = SpawnEvery;

    public Ghosts(TerrainField terrain, int seed = 7331)
    {
        _terrain = terrain;
        _random = new Random(seed);
    }

    /// <summary>The ghosts about now, for drawing.</summary>
    public IReadOnlyList<GhostView> All => _views;

    /// <summary>
    /// One step. <paramref name="night"/>: between sunset and sunrise; <paramref name="sheltered"/>:
    /// the player is under a roof (none appear then); <paramref name="lights"/>: the lit blocks
    /// around. Returns the health their touches took from the player in this step.
    /// </summary>
    public float Update(Vector3 player, bool night, bool sheltered, IReadOnlyList<Vector3> lights, float dt)
    {
        float damage = 0f;
        bool playerLit = Lit(player, lights);

        _untilSpawn = MathF.Max(0f, _untilSpawn - dt);
        if (night && !sheltered && !playerLit && _untilSpawn <= 0f && _ghosts.Count < Max)
        {
            _untilSpawn = SpawnEvery;
            float angle = _random.NextSingle() * MathF.Tau, distance = float.Lerp(SpawnNear, SpawnFar, _random.NextSingle());
            var at = Hovering(player.X + MathF.Cos(angle) * distance, player.Z + MathF.Sin(angle) * distance);
            if (!Lit(at, lights)) _ghosts.Add(new Ghost { Position = at, Phase = _random.NextSingle() * 100f });
        }

        for (int i = _ghosts.Count - 1; i >= 0; i--)
        {
            var ghost = _ghosts[i];
            var toPlayer = new Vector2(player.X - ghost.Position.X, player.Z - ghost.Position.Z);
            float distance = toPlayer.Length();
            if (!night || distance > LostBeyond || Lit(ghost.Position, lights)) ghost.Dissolving = true;

            if (ghost.Dissolving)
            {
                ghost.Fade -= dt / DissolveSeconds;
                if (ghost.Fade <= 0f) _ghosts.RemoveAt(i);
                continue;
            }
            ghost.Fade = MathF.Min(1f, ghost.Fade + dt / AppearSeconds);

            // Toward the player, or away for a while after a touch; never into the light.
            var heading = distance > 1e-3f ? toPlayer / distance : Vector2.UnitX;
            float speed = Speed;
            if (ghost.Retreat > 0f)
            {
                ghost.Retreat -= dt;
                (heading, speed) = (-heading, RetreatSpeed);
            }
            else if (distance < TouchRadius * 0.5f) speed = 0f;
            var next = Hovering(ghost.Position.X + heading.X * speed * dt, ghost.Position.Z + heading.Y * speed * dt);
            if (!Lit(next, lights)) ghost.Position = next;

            // A touch: solid enough, near on the ground and about the player's height.
            if (ghost.Retreat <= 0f && ghost.Fade > 0.8f && !playerLit && distance < TouchRadius && MathF.Abs(player.Y - ghost.Position.Y) < 2.5f)
            {
                damage += Damage;
                ghost.Retreat = RetreatSeconds;
            }
        }

        _views.Clear();
        foreach (var ghost in _ghosts) _views.Add(new GhostView(ghost.Position, Math.Clamp(ghost.Fade, 0f, 1f), ghost.Phase));
        return damage;
    }

    /// <summary>A ghost appears at once at (x, z), wherever that is (for trying them out).</summary>
    public void Summon(float x, float z) => _ghosts.Add(new Ghost { Position = Hovering(x, z), Phase = _random.NextSingle() * 100f });

    /// <summary>They all vanish (the player died).</summary>
    public void Clear()
    {
        _ghosts.Clear();
        _views.Clear();
        _untilSpawn = SpawnEvery;
    }

    /// <summary>Whether a point is within the reach of one of the lights.</summary>
    public static bool Lit(Vector3 p, IReadOnlyList<Vector3> lights)
    {
        foreach (var light in lights)
            if (Vector3.DistanceSquared(p, light) < LightRadius * LightRadius) return true;
        return false;
    }

    // Just over the ground, or over the water.
    private Vector3 Hovering(float x, float z) => new(x, MathF.Max(_terrain.Height(x, z), TerrainField.WaterLevel) + Hover, z);
}
