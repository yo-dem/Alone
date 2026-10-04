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
/// peaking at 60 degrees at noon, and a vivid cosmic night. Time is in [0, 1): 0 = midnight.
/// </summary>
public sealed class DayCycle
{
    public const float DayLength = 1200f; // seconds for a full cycle

    public const float SunriseHour = 5f, SunsetHour = 19f;

    /// <param name="Horizon">Horizon colour away from the sun.</param>
    /// <param name="SunHorizon">Horizon colour below the sun.</param>
    /// <param name="Sun">Direct sunlight, also tints the glow around the sun.</param>
    /// <param name="Haze">0..1: how thick the coloured haze is.</param>
    private readonly record struct Keyframe(
        float Time, Vector3 Zenith, Vector3 Horizon, Vector3 SunHorizon, Vector3 Sun, Vector3 Ambient, float Haze);

    private static readonly Keyframe Night = new(0, Rgb(8, 4, 30), Rgb(42, 18, 84), Rgb(70, 30, 110), Vector3.Zero, Rgb(52, 34, 104), 0.3f);
    private static readonly Keyframe Dawn = new(0, Rgb(30, 14, 72), Rgb(120, 48, 140), Rgb(255, 90, 130), Rgb(235, 95, 125), Rgb(88, 54, 128), 0.6f);
    private static readonly Keyframe Twilight = new(0, Rgb(48, 30, 116), Rgb(196, 92, 172), Rgb(255, 160, 95), Rgb(255, 176, 128), Rgb(126, 88, 156), 0.75f);
    // The bright hours around noon: warm light under a still violet sky, never a plain blue noon.
    private static readonly Keyframe Day = new(0, Rgb(70, 62, 165), Rgb(214, 128, 176), Rgb(255, 190, 125), Rgb(235, 214, 197), Rgb(154, 142, 166), 0.5f);
    // Noon, the sun high: clearer violet sky, thinner haze, and warm golden sunlight (a white sun
    // with the blue sky's fill read as a cold, bluish light).
    private static readonly Keyframe Noon = new(0, Rgb(88, 96, 205), Rgb(225, 165, 205), Rgb(255, 215, 170), Rgb(240, 224, 210), Rgb(174, 164, 179), 0.35f);
    private static readonly Keyframe Dusk = new(0, Rgb(34, 14, 78), Rgb(150, 50, 150), Rgb(255, 80, 115), Rgb(245, 90, 130), Rgb(96, 56, 134), 0.65f);

    private static readonly Keyframe[] Keyframes =
    [
        Night with { Time = 0f },
        Night with { Time = 4f / 24f },
        Dawn with { Time = SunriseHour / 24f },
        Twilight with { Time = 6f / 24f },
        Day with { Time = 8f / 24f },
        Noon with { Time = 11.5f / 24f },
        Noon with { Time = 12.5f / 24f },
        Day with { Time = 16f / 24f },
        Twilight with { Time = 18f / 24f },
        Dusk with { Time = SunsetHour / 24f },
        Night with { Time = 20f / 24f },
        Night with { Time = 1f },
    ];

    private static readonly Vector3 MoonLight = Rgb(80, 66, 150);

    public float TimeOfDay = (float)DateTime.Now.TimeOfDay.TotalDays; // the game starts at the real local time (then runs at its own pace)

    /// <summary>Game seconds since start; runs faster while time is sped up (drives the clouds).</summary>
    public double Elapsed { get; private set; }

    public void Update(float seconds)
    {
        TimeOfDay = (TimeOfDay + seconds / DayLength) % 1f;
        Elapsed += seconds;
    }

    public Atmosphere Sample()
    {
        // A single tilted orbital plane: opposite horizon crossings and a centred noon summit.
        // The upper half takes 14 hours; the lower half closes continuously over the other 10.
        float hour = TimeOfDay * 24f;
        float solarPhase = hour >= SunriseHour && hour <= SunsetHour
            ? MathF.PI * (hour - SunriseHour) / (SunsetHour - SunriseHour)
            : MathF.PI + MathF.PI * ((hour - SunsetHour + 24f) % 24f) / (24f - SunsetHour + SunriseHour);
        float solarWave = MathF.Sin(solarPhase);
        var sun = new Vector3(MathF.Cos(solarPhase), solarWave * MathF.Sqrt(0.75f), solarWave * 0.5f);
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
        var lightColor = (sunUp ? sunColor : MoonLight) * SmoothStep(sunUp ? 0f : -0.02f, 0.1f, lightDirection.Y);
        // Clear diffuse daylight without the old high-sun amplification that washed out the ground.
        if (sunUp) lightColor *= 0.7f;
        else lightColor *= 1f - SmoothStep(-0.15f, 0f, sun.Y);
        float night = SmoothStep(0.02f, -0.25f, sun.Y);

        return new Atmosphere(
            Zenith: Vector3.Lerp(a.Zenith, b.Zenith, t),
            Horizon: Vector3.Lerp(a.Horizon, b.Horizon, t),
            SunHorizon: Vector3.Lerp(a.SunHorizon, b.SunHorizon, t),
            Ambient: Vector3.Lerp(a.Ambient, b.Ambient, t),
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
