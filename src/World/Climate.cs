namespace Alone.World;

/// <summary>
/// The air's temperature out of doors, in degrees (4 November 2026: "tra 20 e 28 gradi il personaggio sta bene... La notte deve
/// abbassare le temperature ma se non piove non scende sotto i 17 gradi. Di giorno in genere ci saranno 27 o 28 gradi"), and what it
/// costs the player out of <see cref="ComfortLow"/>..<see cref="ComfortHigh"/>. Pure rules: the clock and the weather come in.
/// </summary>
public static class Climate
{
    public const float Night = 17f, ComfortLow = 20f, ComfortHigh = 28f;
    /// <summary>The day's warmth: between DayLow and DayHigh, drifting slowly from one day to the next.</summary>
    public const float DayLow = 27f, DayHigh = 28f;
    // (The air warms from sunrise, 5, to WarmBy and cools from CoolFrom to ColdBy, the night's from then to sunrise.)
    private const float WarmBy = 10f, CoolFrom = 17f, ColdBy = 22f;
    /// <summary>Degrees the rain takes away at its heaviest, the storm more; falling snow brings the air to <see cref="SnowAir"/>.</summary>
    public const float RainChill = 4f, StormChill = 2f, SnowAir = 2f;
    /// <summary>Health a second for each degree out of comfort: the cold twice the heat (5 November 2026: "il freddo deve abbassare il livello di salute in modo più forte che adesso, facciamo il doppio").</summary>
    public const float HarmPerDegree = 0.01f, ColdPerDegree = 2f * HarmPerDegree;

    /// <param name="timeOfDay">0 midnight, 0.5 noon (<see cref="DayCycle.TimeOfDay"/>).</param>
    /// <param name="days">Days gone by (<see cref="DayCycle.Elapsed"/> over its length): the day's warmth drifts with them.</param>
    /// <param name="rain">0..1, as <see cref="Weather.Rain"/>; <paramref name="storm"/> and <paramref name="snow"/> the same.</param>
    public static float Outside(float timeOfDay, double days, float rain, float storm, float snow)
    {
        float hour = timeOfDay * 24f;
        float warm = SmoothStep(DayCycle.SunriseHour, WarmBy, hour) * (1f - SmoothStep(CoolFrom, ColdBy, hour));
        float day = float.Lerp(DayLow, DayHigh, 0.5f + 0.5f * MathF.Sin((float)(days * 2.3)));
        float air = float.Lerp(Night, day, warm) - RainChill * rain - StormChill * storm;
        return float.Lerp(air, SnowAir, snow);
    }

    // In a room, shut (4 November 2026: "dentro le case la temperatura in caso di neve o pioggia deve essere superiore di come sarebbe fuori.
    // Anche la notte"): the air out of doors brought IndoorKeep of the way up to IndoorAim when colder (17 at night is near 21 inside, the
    // snow's 2 about 17); the day's warmth as out of doors. A door open, it goes to the air out of doors (Building.Chill).
    public const float IndoorAim = 22f, IndoorKeep = 0.75f;
    /// <summary>The air in a room, <paramref name="outside"/> the air out of doors, <paramref name="chill"/> how far it has gone to it (<see cref="Building.Chill"/>).</summary>
    public static float Indoors(float outside, float chill)
    {
        float shut = outside < IndoorAim ? float.Lerp(outside, IndoorAim, IndoorKeep) : outside;
        return float.Lerp(shut, outside, chill);
    }

    /// <summary>Health lost a second at <paramref name="temperature"/>: none within comfort, more the farther from it.</summary>
    public static float Harm(float temperature) =>
        ColdPerDegree * MathF.Max(0f, ComfortLow - temperature) + HarmPerDegree * MathF.Max(0f, temperature - ComfortHigh);

    private static float SmoothStep(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
