namespace Alone.World;

/// <summary>The player's needs, as saved.</summary>
public readonly record struct VitalsSave(float Health, float Hunger);

/// <summary>
/// The player's needs: health and hunger, both 0..<see cref="Max"/> (hunger counts how fed the
/// player is: 100 is full). Hunger falls slowly with time and faster with effort (running,
/// swimming); fruit brings it back. Well fed, health comes back by itself; starving, it slowly
/// goes; a hard landing takes some at once. At zero health the player is <see cref="Dead"/>.
/// Pure state and rules: no clock, no world, so the same steps can run on a server.
/// </summary>
public sealed class Vitals
{
    public const float Max = 100f;
    /// <summary>Seconds from full to starving standing still (two days of the world), and how much faster under effort.</summary>
    public const float HungerSeconds = 2400f, EffortFactor = 2.5f;
    /// <summary>Seconds a starving player lasts from full health.</summary>
    public const float StarveSeconds = 300f;
    /// <summary>Above this hunger health comes back, from nothing to full in <see cref="HealSeconds"/>.</summary>
    public const float HealAbove = 50f, HealSeconds = 240f;
    /// <summary>What a fruit gives.</summary>
    public const float FruitHunger = 20f, FruitHealth = 4f;
    /// <summary>Landings slower than this are harmless (a fall of about 4 m); each m/s over it costs <see cref="FallDamage"/>.</summary>
    public const float SafeLanding = 15f, FallDamage = 6f;

    public float Health { get; private set; } = Max;
    public float Hunger { get; private set; } = Max;
    /// <summary>1 right after being hurt, fading to 0 in half a second (for the interface).</summary>
    public float Hurt { get; private set; }
    public bool Dead => Health <= 0f;

    /// <summary>One step of time; <paramref name="effort"/> 0 (still, walking) to 1 (running, swimming).</summary>
    public void Update(float dt, float effort)
    {
        Hurt = MathF.Max(0f, Hurt - dt * 2f);
        if (Dead) return;
        Hunger = MathF.Max(0f, Hunger - dt * Max / HungerSeconds * float.Lerp(1f, EffortFactor, Math.Clamp(effort, 0f, 1f)));
        if (Hunger <= 0f) Health = MathF.Max(0f, Health - dt * Max / StarveSeconds);
        else if (Hunger > HealAbove) Health = MathF.Min(Max, Health + dt * Max / HealSeconds);
    }

    /// <summary>Takes health away at once.</summary>
    public void Damage(float amount)
    {
        if (amount <= 0f || Dead) return;
        Health = MathF.Max(0f, Health - amount);
        Hurt = 1f;
    }

    /// <summary>Hitting the ground at <paramref name="speed"/> m/s: harmless up to <see cref="SafeLanding"/>.</summary>
    public void Land(float speed) => Damage((speed - SafeLanding) * FallDamage);

    /// <summary>Eats a fruit; false (and nothing eaten) when already full.</summary>
    public bool Eat()
    {
        if (Dead || Hunger >= Max - 1f) return false;
        Hunger = MathF.Min(Max, Hunger + FruitHunger);
        Health = MathF.Min(Max, Health + FruitHealth);
        return true;
    }

    /// <summary>Waking up after dying: half health, half fed.</summary>
    public void Revive() => (Health, Hunger, Hurt) = (Max / 2, Max / 2, 0f);

    public void Reset() => (Health, Hunger, Hurt) = (Max, Max, 0f);

    public VitalsSave Save() => new(Health, Hunger);

    public void Load(VitalsSave saved)
    {
        (Health, Hunger) = (Math.Clamp(saved.Health, 0f, Max), Math.Clamp(saved.Hunger, 0f, Max));
        if (Dead) Revive();
    }
}
