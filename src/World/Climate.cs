namespace Alone.World;

/// <summary>
/// The air's temperature out of doors, in degrees (4 November 2026: "tra 20 e 28 gradi il personaggio sta bene... La notte deve
/// abbassare le temperature ma se non piove non scende sotto i 17 gradi. Di giorno in genere ci saranno 27 o 28 gradi"), and what it
/// costs the player out of <see cref="ComfortLow"/>..<see cref="ComfortHigh"/>. Pure rules: the clock and the weather come in.
/// </summary>
public static class Climate
{
    // (ComfortLow was 20 until 5 November 2026: "la notte di per se non deve dare danno. quindi abbassiamo la soglia di danno da freddo a sotto i 17 gradi".)
    public const float Night = 17f, ComfortLow = 17f, ComfortHigh = 28f;
    /// <summary>The day's warmth: between DayLow and DayHigh, drifting slowly from one day to the next.</summary>
    public const float DayLow = 27f, DayHigh = 28f;
    // (The air warms from sunrise, 5, to WarmBy and cools from CoolFrom to ColdBy, the night's from then to sunrise.)
    private const float WarmBy = 10f, CoolFrom = 17f, ColdBy = 22f;
    /// <summary>Degrees the rain takes away at its heaviest, the storm more; falling snow brings the air to <see cref="SnowAir"/>.</summary>
    public const float RainChill = 4f, StormChill = 2f, SnowAir = 2f;
    /// <summary>Running (the double W) in air at least this warm heats the body (the day's 27-28, not the night's 17 nor a rainy day's); overheated, it costs <see cref="RunHarm"/> health a second.</summary>
    public const float RunHeatFrom = 24f, RunHarm = 0.4f; // (0.2 until 7 November 2026, with the air's harm: "Quando si sente freddo fai scendere più velocemente il livello di salute (o quando si ha caldo)")
    /// <summary>Health a second for each degree out of comfort: the cold twice the heat (5 November 2026: "il freddo deve abbassare il livello di salute in modo più forte che adesso, facciamo il doppio").</summary>
    public const float HarmPerDegree = 0.02f, ColdPerDegree = 2f * HarmPerDegree; // (0.01 and 0.02 until 7 November 2026: twice as fast)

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

    // In a room, shut, always IndoorShut (5 November 2026: "dentro casa se la porta è chiusa i gradi devono essere 21"; before, the air out
    // of doors brought most of the way to 22 when colder). A door open, it goes to the air out of doors (Building.Chill).
    // A fire in the hearth (the same day: "se acceso aumenta la temperatura della stanza") adds HearthWarmth to the whole room, the door
    // open or shut, and up to HearthNear more close to it (6 November 2026: "vicino a un camino acceso la temperatura può superare i 28
    // gradi. Nella stessa stanza se ti allontani la temperatura diminuisce un po'"): all of it within HearthClose of the fire, none from
    // HearthFar on. Shut, 30 degrees at the fire (a little over ComfortHigh), 25 across the room.
    public const float IndoorShut = 21f, HearthWarmth = 4f, HearthNear = 5f, HearthClose = 1.2f, HearthFar = 3.5f;
    /// <summary>The air in a room, <paramref name="outside"/> the air out of doors, <paramref name="chill"/> how far it has gone to it (<see cref="Building.Chill"/>), <paramref name="fireAway"/> how far a fire burns in its hearth (<see cref="Building.FireAway"/>; infinity: none).</summary>
    public static float Indoors(float outside, float chill, float fireAway = float.PositiveInfinity) =>
        float.Lerp(IndoorShut, outside, chill) + (float.IsFinite(fireAway) ? HearthWarmth + HearthNear * (1f - SmoothStep(HearthClose, HearthFar, fireAway)) : 0f);

    /// <summary>Health lost a second at <paramref name="temperature"/>: none within comfort, more the farther from it.</summary>
    public static float Harm(float temperature) =>
        ColdPerDegree * MathF.Max(0f, ComfortLow - temperature) + HarmPerDegree * MathF.Max(0f, temperature - ComfortHigh);

    private static float SmoothStep(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
