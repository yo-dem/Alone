namespace Alone.World;

/// <summary>The player's health, as saved.</summary>
public readonly record struct VitalsSave(float Health);

/// <summary>
/// The player's health, 0..<see cref="Max"/>. Injuries take it away; eating fruit restores it.
/// It never drains or regenerates with time. At zero health the player is <see cref="Dead"/>.
/// And the breath for sprinting (<see cref="Stamina"/>, 1 to 0): spent in <see cref="SprintSeconds"/>
/// of sprint, back by itself in <see cref="RestSeconds"/>, and at once by eating a fruit. Spent
/// to the last, there is no sprinting again (<see cref="Winded"/>) until it is all back.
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

    public const float SprintSeconds = 6f, RestSeconds = 30f;
    /// <summary>How much breath is left for sprinting, 1 (full) to 0 (none: only the ordinary run).</summary>
    public float Stamina { get; private set; } = 1f;
    /// <summary>Out of breath: no sprint until the breath is full again.</summary>
    public bool Winded { get; private set; }

    /// <summary>
    /// One step of running: sprinting (if <paramref name="wanted"/> and there is breath left) spends
    /// it, anything else lets it come back slowly. Returns whether the sprint is on.
    /// </summary>
    public bool Sprint(float dt, bool wanted)
    {
        if (wanted && !Dead && !Winded)
        {
            Stamina = MathF.Max(0f, Stamina - dt / SprintSeconds);
            if (Stamina <= 0f) Winded = true;
            return true;
        }
        Stamina = MathF.Min(1f, Stamina + dt / RestSeconds);
        if (Stamina >= 1f) Winded = false;
        return false;
    }

    /// <summary>Debug: the breath left, set outright.</summary>
    public void Tire(float left) => (Stamina, Winded) = (Math.Clamp(left, 0f, 1f), left <= 0f);

    /// <summary>Only the brief damage flash fades with time.</summary>
    public void Update(float dt) => Hurt = MathF.Max(0f, Hurt - dt * 2f);

    /// <summary>Takes health away at once.</summary>
    public void Damage(float amount)
    {
        if (amount <= 0f || Dead) return;
        Health = MathF.Max(0f, Health - amount);
        Hurt = 1f;
    }

    /// <summary>
    /// The body's temperature, -1 frozen, 0 well, 1 overheated: it goes towards the cold end in <see cref="BodyTurnSeconds"/> in cold air,
    /// towards the hot one as long running in the day's warmth or in hot air, and back to 0 as long out of both; only at an end, still
    /// pulled there, does it take health (5 November 2026: "Finché il corpo è ancora caldo non subiamo danno. Dopo un minuto però sotto la
    /// neve o sotto la pioggia, il danno deve iniziare"; the same day, a bar for it, and "se corro troppo inizio a surriscaldarmi").
    /// </summary>
    public float BodyHeat { get; private set; }
    public const float BodyTurnSeconds = 60f;
    /// <summary>What the cold or the heat takes goes in bites of this much health (7 November 2026: "la vita deve scendere di 5 punti percentuali per volta
    /// durante il freddo o il caldo estremi"): it is owed little by little, at the same pace as before, and taken when a bite is due.</summary>
    public const float ExposureBite = 5f;
    private float _owed;

    /// <summary>
    /// A step pulled towards the cold (<paramref name="pull"/> below 0) or the heat (above 0), or neither (0), as fast as the pull is strong
    /// (7 November 2026: "la barra di temperatura del corpo deve crescere o diminuire proporzionalmente alla quantità di freddo/caldo c'è
    /// nell'ambiente"; until then always <see cref="BodyTurnSeconds"/> from well to an end): a pull of 1 takes that long, 2 half of it.
    /// At an end, still pulled there, it takes <paramref name="harm"/> health a second. Returns whether health went.
    /// </summary>
    public bool Expose(float dt, float pull, float harm)
    {
        float step = dt / BodyTurnSeconds;
        BodyHeat = pull != 0f ? Math.Clamp(BodyHeat + pull * step, -1f, 1f) : MathF.Sign(BodyHeat) * MathF.Max(0f, MathF.Abs(BodyHeat) - step);
        if (pull == 0f || BodyHeat != MathF.Sign(pull) || harm <= 0f) { _owed = 0f; return false; }
        _owed += harm * dt;
        if (_owed >= ExposureBite) { Wear(ExposureBite); _owed -= ExposureBite; }
        return true;
    }

    /// <summary>Takes health away little by little (the cold, the heat): no flash.</summary>
    public void Wear(float amount)
    {
        if (amount <= 0f || Dead) return;
        Health = MathF.Max(0f, Health - amount);
    }

    /// <summary>Hitting the ground at <paramref name="speed"/> m/s: harmless up to <see cref="SafeLanding"/>.</summary>
    public void Land(float speed) => Damage((speed - SafeLanding) * FallDamage);

    /// <summary>Whether a fruit would do any good (alive, and short of health or of breath).</summary>
    public bool CanEat => !Dead && (Health < Max || Stamina < 1f);

    /// <summary>Eats a fruit: some health back, and all the breath at once; false (and nothing eaten) when it would do no good.</summary>
    public bool Eat()
    {
        if (!CanEat) return false;
        Health = MathF.Min(Max, Health + FruitHealth);
        (Stamina, Winded) = (1f, false);
        return true;
    }

    /// <summary>Waking up after dying: half health.</summary>
    public void Revive() => (Health, Hurt, Stamina, Winded, BodyHeat, _owed) = (Max / 2, 0f, 1f, false, 0f, 0f);

    public void Reset() => (Health, Hurt, Stamina, Winded, BodyHeat, _owed) = (Max, 0f, 1f, false, 0f, 0f);

    public VitalsSave Save() => new(Health);

    public void Load(VitalsSave saved)
    {
        Health = Math.Clamp(saved.Health, 0f, Max);
        if (Dead) Revive();
    }
}
