using System.Numerics;

namespace Alone.World;

/// <summary>Lighting and sky colours for one moment of the day.</summary>
public readonly record struct Atmosphere(
    Vector3 Zenith,
    Vector3 Horizon,
    Vector3 SunHorizon,
    Vector3 Ambient,
    Vector3 LightColor,
    Vector3 LightDirection,
    Vector3 SunDirection,
    Vector3 MoonDirection,
    Vector3 SunGlow,
    Vector3 GalaxyDirection,
    float GalaxyGlow,
    float Haze,
    float Night,
    float SkyAngle);

/// <summary>
/// Game clock and cosmic palette: sunrise at 05:00, sunset at 19:00, a symmetric solar arc
/// reaching the zenith at noon, and a vivid cosmic night. Time is in [0, 1): 0 = midnight.
/// The clock runs at two paces: the 14 hours of daylight and the 10 of the night each last
/// <see cref="HalfLength"/> real seconds.
/// </summary>
public sealed class DayCycle
{
    /// <summary>Real seconds from sunrise to sunset, and as many from sunset to sunrise.</summary>
    public const float HalfLength = 450f; // (900 until 6 November 2026: "fai durare giorno e notte in totale 15 minuti")
    public const float DayLength = 2f * HalfLength; // seconds for a full cycle

    public const float SunriseHour = 5f, SunsetHour = 19f;

    /// <param name="Horizon">Horizon colour away from the sun.</param>
    /// <param name="SunHorizon">Horizon colour below the sun.</param>
    /// <param name="Sun">Direct sunlight, also tints the glow around the sun.</param>
    /// <param name="Haze">0..1: how thick the coloured haze is.</param>
    private readonly record struct Keyframe(
        float Time, Vector3 Zenith, Vector3 Horizon, Vector3 SunHorizon, Vector3 Sun, Vector3 Ambient, float Haze, float Moon = 1f);

    // (The night darker by some 12% since 2 November 2026, "rendi la notte un po' più buia, più oscura. C'è troppa luce", the ambient
    // 52, 34, 104 until then; and darker still after midnight until the dawn, DeepNight: "scurisci un po' dopo la mezzanotte fino alle 5",
    // its ambient some half the night's, its moonlight half, its sky a little deeper; the stars and the galaxy as they were.)
    private static readonly Keyframe Night = new(0, Rgb(8, 4, 30), Rgb(42, 18, 84), Rgb(70, 30, 110), Vector3.Zero, Rgb(46, 30, 92), 0.3f);
    private static readonly Keyframe DeepNight = new(0, Rgb(4, 2, 17), Rgb(26, 11, 54), Rgb(44, 19, 72), Vector3.Zero, Rgb(24, 16, 50), 0.3f, 0.5f);
    private static readonly Keyframe Dawn = new(0, Rgb(30, 14, 72), Rgb(120, 48, 140), Rgb(255, 90, 130), Rgb(235, 95, 125), Rgb(88, 54, 128), 0.6f);
    private static readonly Keyframe Twilight = new(0, Rgb(48, 30, 116), Rgb(196, 92, 172), Rgb(255, 160, 95), Rgb(255, 176, 128), Rgb(126, 88, 156), 0.75f);
    // Clear blue daylight between the saturated sunrise and sunset; keep the warm sun on the land.
    private static readonly Keyframe Day = new(0, Rgb(65, 139, 207), Rgb(156, 202, 229), Rgb(190, 214, 227), Rgb(240, 211, 177), Rgb(171, 159, 151), 0.42f);
    // Noon is a calm sky blue with a pale horizon and soft, near-neutral ambient fill.
    private static readonly Keyframe Noon = new(0, Rgb(70, 151, 219), Rgb(164, 209, 237), Rgb(193, 218, 234), Rgb(245, 221, 183), Rgb(184, 178, 165), 0.3f);
    private static readonly Keyframe Dusk = new(0, Rgb(34, 14, 78), Rgb(150, 50, 150), Rgb(255, 80, 115), Rgb(245, 90, 130), Rgb(96, 56, 134), 0.65f);

    private static readonly Keyframe[] Keyframes =
    [
        Night with { Time = 0f },
        DeepNight with { Time = 1.5f / 24f },
        DeepNight with { Time = 4f / 24f },
        Dawn with { Time = SunriseHour / 24f },
        Twilight with { Time = 6f / 24f },
        Day with { Time = 8f / 24f },
        Noon with { Time = 11.5f / 24f },
        Noon with { Time = 15.5f / 24f },
        Day with { Time = 17f / 24f },
        Twilight with { Time = 18f / 24f },
        Dusk with { Time = SunsetHour / 24f },
        Night with { Time = 20f / 24f },
        Night with { Time = 1f },
    ];

    private static readonly Vector3 MoonLight = Rgb(72, 59, 135); // (80, 66, 150 until the night was darkened, 2 November 2026)

    public float TimeOfDay = 10f / 24f; // the game starts at ten in the morning (the user's wish, 14 October 2026; it used to start at the real local time)

    /// <summary>Signed game seconds since start; follows time controls (drives the clouds).</summary>
    public double Elapsed { get; private set; }

    public void Update(float seconds)
    {
        // (The pace of the half the clock is in: a step is far shorter than either.)
        float hours = Dark ? 24f - SunsetHour + SunriseHour : SunsetHour - SunriseHour;
        TimeOfDay = (TimeOfDay + seconds / HalfLength * hours / 24f) % 1f;
        if (TimeOfDay < 0f) TimeOfDay += 1f;
        Elapsed += seconds;
    }

    /// <summary>Whether it is night by the clock: from sunset to sunrise.</summary>
    public bool Dark => TimeOfDay * 24f >= SunsetHour || TimeOfDay * 24f < SunriseHour;

    public Atmosphere Sample()
    {
        // A vertical orbital plane: opposite horizon crossings and the zenith at noon.
        // The upper half takes 14 hours; the lower half closes continuously over the other 10.
        float hour = TimeOfDay * 24f;
        float solarPhase = hour >= SunriseHour && hour <= SunsetHour
            ? MathF.PI * (hour - SunriseHour) / (SunsetHour - SunriseHour)
            : MathF.PI + MathF.PI * ((hour - SunsetHour + 24f) % 24f) / (24f - SunsetHour + SunriseHour);
        float solarWave = MathF.Sin(solarPhase);
        var sun = new Vector3(MathF.Cos(solarPhase), solarWave, 0f);
        // Retain the established moon trajectory and full-night lighting.
        float azimuth = (TimeOfDay - 0.25f) * MathF.Tau;
        float wave = MathF.Sin(azimuth);
        // The moon rides opposite, high in the night sky.
        var moon = Direction(azimuth + MathF.PI, 0.2f - 0.37f * wave);
        // Stars, nebulae and the galaxy turn slowly with the elapsed time, which never wraps (an angle
        // taken from TimeOfDay would jump by a fraction of a turn every midnight). The galaxy stays
        // high, filling the sky.
        float skyAngle = (float)(Elapsed / DayLength % 8.0 * MathF.Tau);
        var galaxy = Direction(skyAngle * 0.5f + 2.2f, 0.62f + 0.08f * MathF.Sin(skyAngle * 0.5f));

        int i = 1;
        while (Keyframes[i].Time < TimeOfDay) i++;
        var a = Keyframes[i - 1];
        var b = Keyframes[i];
        float t = SmoothStep(a.Time, b.Time, TimeOfDay);

        var sunColor = Vector3.Lerp(a.Sun, b.Sun, t);
        bool sunUp = sun.Y >= 0;
        var lightDirection = sunUp ? sun : moon;
        var lightColor = (sunUp ? sunColor : MoonLight * float.Lerp(a.Moon, b.Moon, t)) * SmoothStep(sunUp ? 0f : -0.02f, 0.1f, lightDirection.Y);
        // Clear diffuse daylight without the old high-sun amplification that washed out the ground.
        if (sunUp) lightColor *= 1.15f;
        else lightColor *= 1f - SmoothStep(-0.15f, 0f, sun.Y);
        float night = SmoothStep(0.02f, -0.25f, sun.Y);

        return new Atmosphere(
            Zenith: Vector3.Lerp(a.Zenith, b.Zenith, t),
            Horizon: Vector3.Lerp(a.Horizon, b.Horizon, t),
            SunHorizon: Vector3.Lerp(a.SunHorizon, b.SunHorizon, t),
            Ambient: Vector3.Lerp(a.Ambient, b.Ambient, t) * (1f - 0.3f * SmoothStep(0.1f, 0.45f, sun.Y)),
            LightColor: lightColor,
            LightDirection: lightDirection,
            SunDirection: sun,
            MoonDirection: moon,
            SunGlow: sunColor * SmoothStep(-0.3f, 0.05f, sun.Y),
            GalaxyDirection: galaxy,
            GalaxyGlow: 0.3f + 0.7f * night,
            Haze: float.Lerp(a.Haze, b.Haze, t),
            Night: night,
            SkyAngle: skyAngle);
    }

    /// <summary>Clock time as hours and minutes, for the HUD.</summary>
    public (int Hours, int Minutes) Clock
    {
        get
        {
            int minutes = (int)(TimeOfDay * 24 * 60);
            return (minutes / 60, minutes % 60);
        }
    }

    /// <summary>Unit vector at a given azimuth (around Y, from +X toward +Z) and elevation (its Y).</summary>
    private static Vector3 Direction(float azimuth, float elevation)
    {
        float y = Math.Clamp(elevation, -0.99f, 0.99f);
        float flat = MathF.Sqrt(1 - y * y);
        return new Vector3(MathF.Cos(azimuth) * flat, y, MathF.Sin(azimuth) * flat);
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    private static Vector3 Rgb(int r, int g, int b) => new(r / 255f, g / 255f, b / 255f);
}
