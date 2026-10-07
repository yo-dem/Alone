using System.Numerics;

namespace Alone.World;

/// <summary>
/// The walkers of the night: solid figures made of blocks (like the zombies of block games) that
/// rise from the ground in the dark away from the lights, a few at a time, walk slowly toward the
/// player with their arms out and strike again and again once they reach them: they do not draw
/// back. They walk on the ground and on blocks, and walls stop them. They fear the light of
/// crystal and glowstone blocks: they never come within <see cref="LightRadius"/> of one, and sink
/// back into the ground if they find themselves there, as they all do at dawn. They are slower
/// than a walk, so one can always get away, but not stand still. Nothing of them is saved: every
/// night brings its own. Pure rules; <see cref="Collect"/> gives their cubes to draw.
/// (They replaced the veiled ghosts of light, which the user did not like.)
/// </summary>
public sealed class Walkers
{
    public const int Max = 4;
    /// <summary>How far from the player they appear (between the two).</summary>
    public const float SpawnNear = 30f, SpawnFar = 40f;
    public const float Speed = 2f;
    /// <summary>Health taken by a blow, how near (on the ground) a walker must be to strike, and the seconds between its blows.</summary>
    public const float Damage = 10f, Reach = 1.2f, StrikeEvery = 1.2f;
    /// <summary>How far a crystal or glowstone block keeps them away.</summary>
    public const float LightRadius = 8f;
    /// <summary>A walker left this far behind gives up and sinks away.</summary>
    public const float LostBeyond = 70f;
    private const float SpawnEvery = 4f, RiseSeconds = 2f, SinkSeconds = 1.5f;
    private const float BodyRadius = 0.3f, Tall = 2f, Climb = 0.55f;

    private sealed class Walker
    {
        public Vector3 Position; // the feet
        public float Risen, Yaw, Stride, Cooldown, Phase;
        public bool Sinking;
    }

    private readonly Ground _ground;
    private readonly Blocks _blocks;
    private readonly Random _random;
    private readonly List<Walker> _walkers = new();
    private float _untilSpawn = SpawnEvery;

    public Walkers(Ground ground, Blocks blocks, int seed = 7331)
    {
        _ground = ground;
        _blocks = blocks;
        _random = new Random(seed);
    }

    public int Count => _walkers.Count;

    /// <summary>Where the walkers' feet are.</summary>
    public IEnumerable<Vector3> Positions => _walkers.Select(w => w.Position);

    /// <summary>
    /// One step. <paramref name="night"/>: between sunset and sunrise; <paramref name="sheltered"/>:
    /// the player is under a roof (none appear then); <paramref name="lights"/>: the lit blocks
    /// around. Returns the health their blows took from the player in this step.
    /// </summary>
    public float Update(Vector3 player, bool night, bool sheltered, IReadOnlyList<Vector3> lights, float dt)
    {
        float damage = 0f;
        bool playerLit = Lit(player, lights);

        _untilSpawn = MathF.Max(0f, _untilSpawn - dt);
        if (night && !sheltered && !playerLit && _untilSpawn <= 0f && _walkers.Count < Max)
        {
            _untilSpawn = SpawnEvery;
            float angle = _random.NextSingle() * MathF.Tau, distance = float.Lerp(SpawnNear, SpawnFar, _random.NextSingle());
            float x = player.X + MathF.Cos(angle) * distance, z = player.Z + MathF.Sin(angle) * distance;
            // (Not out of the water, nor into the light.)
            var at = Standing(x, z);
            if (!Lit(at, lights) && at.Y > TerrainField.WaterLevel) Summon(x, z);
        }

        for (int i = _walkers.Count - 1; i >= 0; i--)
        {
            var walker = _walkers[i];
            var toPlayer = new Vector2(player.X - walker.Position.X, player.Z - walker.Position.Z);
            float distance = toPlayer.Length();
            if (!night || distance > LostBeyond || Lit(walker.Position, lights)) walker.Sinking = true;

            if (walker.Sinking)
            {
                walker.Risen -= dt / SinkSeconds;
                if (walker.Risen <= 0f) _walkers.RemoveAt(i);
                continue;
            }
            walker.Risen = MathF.Min(1f, walker.Risen + dt / RiseSeconds);
            walker.Cooldown = MathF.Max(0f, walker.Cooldown - dt);
            if (walker.Risen < 1f) continue; // still coming out of the ground

            // Toward the player, up to arm's length; over steps, round nothing (walls stop it), never into the light.
            var heading = distance > 1e-3f ? toPlayer / distance : Vector2.UnitX;
            walker.Yaw = MathF.Atan2(heading.X, heading.Y);
            if (distance > Reach * 0.7f)
            {
                var next = walker.Position + new Vector3(heading.X, 0, heading.Y) * Speed * dt;
                next.Y = _ground.Height(next.X, next.Z, walker.Position.Y + Climb);
                var still = Vector3.Zero;
                _blocks.ResolveCollision(ref next, ref still, BodyRadius, Tall, Climb);
                if (!Lit(next, lights))
                {
                    walker.Stride += new Vector2(next.X - walker.Position.X, next.Z - walker.Position.Z).Length();
                    walker.Position = next;
                }
            }

            // A blow: near on the ground and about the player's height; then again, without drawing back.
            if (walker.Cooldown <= 0f && !playerLit && distance < Reach && MathF.Abs(player.Y - walker.Position.Y) < 2f)
            {
                damage += Damage;
                walker.Cooldown = StrikeEvery;
            }
        }
        return damage;
    }

    /// <summary>A walker rises at once at (x, z), wherever that is (for trying them out).</summary>
    public void Summon(float x, float z) => _walkers.Add(new Walker { Position = Standing(x, z), Phase = _random.NextSingle() * 100f });

    /// <summary>They all vanish (the player died).</summary>
    public void Clear()
    {
        _walkers.Clear();
        _untilSpawn = SpawnEvery;
    }

    /// <summary>Whether a point is within the reach of one of the lights.</summary>
    public static bool Lit(Vector3 p, IReadOnlyList<Vector3> lights)
    {
        foreach (var light in lights)
            if (Vector3.DistanceSquared(p, light) < LightRadius * LightRadius) return true;
        return false;
    }

    private Vector3 Standing(float x, float z) => new(x, _ground.Height(x, z, 10000f), z);

    // The figure, in cubes of a quarter of a metre: legs and trunk three high, arms three long, a head of half a metre.
    private const float Unit = 0.25f;
    private static readonly Vector3 Skin = new(0.36f, 0.62f, 0.5f), Shirt = new(0.22f, 0.2f, 0.5f), Trousers = new(0.16f, 0.11f, 0.26f);
    private static readonly Vector3 EyeGlow = new(1.6f, 0.5f, 0.9f);

    /// <summary>
    /// The walkers as cubes for the cube renderer: tinted chips for the body (legs swinging with
    /// the stride, arms held out ahead and bobbing, jerking up at a blow), two small glowing
    /// cubes for eyes. Rising and sinking, the whole figure is lower in the ground.
    /// </summary>
    public void Collect(List<DebrisCube> into, float time)
    {
        int eyes = Debris.ModelOf(Resource.Crystal);
        foreach (var walker in _walkers)
        {
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, walker.Yaw);
            var feet = walker.Position - new Vector3(0, (1f - Math.Clamp(walker.Risen, 0f, 1f)) * (Tall + 0.1f), 0);
            void Cube(Vector3 local, Quaternion bend, float size, Vector3 tint, int model = Debris.ChipModel) =>
                into.Add(new DebrisCube(model, feet + Vector3.Transform(local, turn), Quaternion.Concatenate(bend, turn), size, tint));
            // A limb of three cubes hanging from a pivot, swung round the figure's side-to-side axis.
            void Limb(Vector3 pivot, float angle, Vector3 upper, Vector3 lower)
            {
                var bend = Quaternion.CreateFromAxisAngle(Vector3.UnitX, angle);
                for (int k = 0; k < 3; k++)
                    Cube(pivot + Vector3.Transform(new Vector3(0, -(k + 0.5f) * Unit, 0), bend), bend, Unit, k < 2 ? upper : lower);
            }

            float step = MathF.Sin(walker.Stride * 3.2f) * 0.55f;
            float bob = 0.07f * MathF.Sin(time * 1.7f + walker.Phase);
            float strike = walker.Cooldown > StrikeEvery - 0.25f ? 0.6f : 0f;
            Limb(new Vector3(-0.5f * Unit, 3 * Unit, 0), step, Trousers, Trousers * 0.8f);
            Limb(new Vector3(0.5f * Unit, 3 * Unit, 0), -step, Trousers, Trousers * 0.8f);
            for (int y = 0; y < 3; y++)
            for (int x = 0; x < 2; x++)
                Cube(new Vector3((x - 0.5f) * Unit, (3.5f + y) * Unit, 0), Quaternion.Identity, Unit, Shirt * (0.9f + 0.1f * ((x + y) & 1)));
            // (Arms: straight ahead from the shoulders.)
            Limb(new Vector3(-1.5f * Unit, 5.5f * Unit, 0), -MathF.PI / 2f + bob - strike, Shirt * 0.85f, Skin);
            Limb(new Vector3(1.5f * Unit, 5.5f * Unit, 0), -MathF.PI / 2f - bob - strike, Shirt * 0.85f, Skin);
            Cube(new Vector3(0, 7 * Unit, 0), Quaternion.Identity, 2 * Unit, Skin);
            foreach (float side in (ReadOnlySpan<float>)[-1f, 1f])
                Cube(new Vector3(side * 0.11f, 7.15f * Unit, 0.25f), Quaternion.Identity, 0.07f, EyeGlow, eyes);
        }
    }
}
