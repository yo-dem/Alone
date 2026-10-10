namespace Alone.World;

/// <summary>The player's health, as saved.</summary>
public readonly record struct VitalsSave(float Health);

/// <summary>
/// The player's health, 0..<see cref="Max"/>. Injuries take it away; eating fruit restores it.
/// It never drains or regenerates with time. At zero health the player is <see cref="Dead"/>.
/// Pure state and rules: no clock, no world, so the same steps can run on a server.
/// </summary>
public sealed class Vitals
{
    public const float Max = 100f;
    /// <summary>Health restored by one fruit.</summary>
    public const float FruitHealth = 20f;
    /// <summary>Landings slower than this are harmless (a fall of about 4 m); each m/s over it costs <see cref="FallDamage"/>.</summary>
    public const float SafeLanding = 15f, FallDamage = 6f;

    public float Health { get; private set; } = Max;
    /// <summary>1 right after being hurt, fading to 0 in half a second (for the interface).</summary>
    public float Hurt { get; private set; }
    public bool Dead => Health <= 0f;

    /// <summary>Only the brief damage flash fades with time.</summary>
    public void Update(float dt) => Hurt = MathF.Max(0f, Hurt - dt * 2f);

    /// <summary>Takes health away at once.</summary>
    public void Damage(float amount)
    {
        if (amount <= 0f || Dead) return;
        Health = MathF.Max(0f, Health - amount);
        Hurt = 1f;
    }

    /// <summary>Hitting the ground at <paramref name="speed"/> m/s: harmless up to <see cref="SafeLanding"/>.</summary>
    public void Land(float speed) => Damage((speed - SafeLanding) * FallDamage);

    /// <summary>Whether a fruit would do any good (alive and not at full health).</summary>
    public bool CanEat => !Dead && Health < Max;

    /// <summary>Eats a fruit; false (and nothing eaten) when already full.</summary>
    public bool Eat()
    {
        if (Dead || Health >= Max) return false;
        Health = MathF.Min(Max, Health + FruitHealth);
        return true;
    }

    /// <summary>Health given back by something found (never past <see cref="Max"/>; nothing for the dead).</summary>
    public void Heal(float amount)
    {
        if (!Dead && amount > 0f) Health = MathF.Min(Max, Health + amount);
    }

    /// <summary>Waking up after dying: half health.</summary>
    public void Revive() => (Health, Hurt) = (Max / 2, 0f);

    public void Reset() => (Health, Hurt) = (Max, 0f);

    public VitalsSave Save() => new(Health);

    public void Load(VitalsSave saved)
    {
        Health = Math.Clamp(saved.Health, 0f, Max);
        if (Dead) Revive();
    }
}
