namespace Alone.World;

/// <summary>
/// The bow (21 October 2026, the user's wish to try one): holding the left button draws it: the
/// tension grows from the press over <see cref="FullSeconds"/> (the bar shows it) while the pose
/// (<see cref="PoseSeconds"/>, the drawing's gesture) nocks the arrow; letting go looses it,
/// faster and harder the more it was drawn (<see cref="Power"/>, 0 to 1), whenever it is let go, as
/// Minecraft's bow: under <see cref="LeastPower"/> drawn (some 0.14 s) nothing goes and the arrow is
/// kept, and the next can be drawn at once (22 October 2026, the user's wish: "elimina la regola che
/// impone di aspettare prima di poter scoccare la freccia. Fallo esattamente come in minecraft").
/// Until then the arrow waited for the pose (let go before it, nothing went: "la freccia viene
/// scoccata anche con un singolo brevissimo click. Non va bene") and 0.4 s were taken to nock the
/// next. Pure: the game draws the gestures and flies the arrows (<see cref="Arrows"/>).
/// </summary>
public sealed class BowDraw
{
    public const float FullSeconds = 1f, PoseSeconds = 0.55f, LeastPower = 0.1f;
    // (Metres a second of an arrow loosed at no draw and at the full one; harm as the sword's, 1 to 3.)
    // (As Minecraft's bow, on our scale (Arrows.Gravity): the speed goes as the draw, FastestArrow at
    // the full one, and the draw rises fast at first and slower to the end, (t² + 2t) / 3 of the second
    // FullSeconds; past the pose it is about half. Until 22 October 2026 the draw grew evenly and the
    // speed as its power 1.5 (16 to 48 m/s, then 12–34, 9–30, 7–24, 24 × the draw, then 42 × it^1.5);
    // SlowestArrow only keeps it from hanging still.)
    public const float SlowestArrow = 1.5f, FastestArrow = 42f;
    // (The extra draw, 24 October 2026, the user's wish: "una ulteriore extra forza, oltre quella
    // convenzionale... arrivare anche a raddoppiare la gittata": held on past the full draw, Extra grows
    // evenly over ExtraSeconds, and the speed with it up to ExtraSpeed × FastestArrow, which in the air of
    // Arrows doubles the longest shot (some 81 to 165 m, from 1 m up, simulated); harm and knock unchanged.)
    public const float ExtraSeconds = 1.5f, ExtraSpeed = 66f / 42f;
    private float _drawing = -1f;
    private bool _held, _posed;

    /// <summary>Whether the bow is drawn (the button held).</summary>
    public bool Drawing => _drawing >= 0f;
    /// <summary>How far through the drawing's gesture (seconds; past <see cref="PoseSeconds"/> once in the pose, at once in the sight).</summary>
    public float DrawnFor => !Drawing ? 0f : _posed ? MathF.Max(_drawing, PoseSeconds) : _drawing;
    /// <summary>How far it is drawn, 0 to 1 (from the press on, as Minecraft's bow: (t² + 2t) / 3, t the seconds over FullSeconds).</summary>
    public float Tension => Drawing ? Draw(_drawing / FullSeconds) : 0f;
    /// <summary>How far past the full draw, 0 to 1 (held on after <see cref="FullSeconds"/>).</summary>
    public float Extra => Drawing ? Math.Clamp((_drawing - FullSeconds) / ExtraSeconds, 0f, 1f) : 0f;
    private static float Draw(float t) { t = Math.Clamp(t, 0f, 1f); return (t * t + 2f * t) / 3f; }
    /// <summary>This update the drawing began.</summary>
    public bool Started { get; private set; }
    /// <summary>This update an arrow was loosed, with <see cref="Power"/>.</summary>
    public bool Loosed { get; private set; }
    public float Power { get; private set; }
    /// <summary>The extra draw the arrow was loosed with (<see cref="Extra"/>).</summary>
    public float ExtraPower { get; private set; }
    public float ArrowSpeed => MathF.Max(SlowestArrow, FastestArrow * Power * (1f + (ExtraSpeed - 1f) * ExtraPower));
    public float Damage => 1f + 2f * Power;

    /// <summary>A step; <paramref name="drawn"/>: in the sight, the bow is held up already (the user's
    /// wish, 22 October 2026: "quando ho lo zoom non esiste nessun delay"): a press starts the tension at
    /// once, with no pose, and still it must be drawn ("non significa che sparo le freccie come fosse
    /// una pistola": a first try loosed at the full draw on the press).</summary>
    public void Update(float dt, bool held, bool enabled, bool drawn = false)
    {
        Started = Loosed = false;
        if (!enabled) { Reset(held); return; }
        bool press = held && !_held;
        _held = held;
        if (Drawing)
        {
            _drawing += dt;
            _posed |= drawn || _drawing >= PoseSeconds;
            if (held) return;
            // (Minecraft: under a tenth drawn the bow is lowered and nothing goes.)
            (Power, ExtraPower) = (Tension, Extra);
            Loosed = Power >= LeastPower;
            _drawing = -1f;
            return;
        }
        if (press) (_drawing, _posed, Started) = (0f, drawn, true);
    }

    /// <summary>Put away, or the button pressed before the bow was taken: nothing drawn.</summary>
    public void Reset(bool held = false)
    {
        _drawing = -1f; _held = held; _posed = false;
        Started = Loosed = false;
    }
}
