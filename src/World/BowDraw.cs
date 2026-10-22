namespace Alone.World;

/// <summary>
/// The bow (21 October 2026, the user's wish to try one): holding the left button draws it: the
/// tension grows from the press over <see cref="FullSeconds"/> (the bar shows it) while the pose
/// (<see cref="PoseSeconds"/>, the drawing's gesture) nocks the arrow; letting go looses it,
/// faster and harder the more it was drawn (<see cref="Power"/>, 0 to 1); after a shot it takes
/// <see cref="RecoverSeconds"/> to nock the next. Let go before the pose, nothing goes: the bow is
/// lowered, the arrow kept (the user's wish, 22 October 2026: "la freccia viene scoccata anche con un
/// singolo brevissimo click. Non va bene"; a first answer, the same day, had the arrow wait for the
/// pose and go then). The tension grew only from the pose on until the user asked, the same day,
/// "la forza cosa c'entra? Quella parte subito senza ritardi": only the arrow waits for the pose.
/// Pure: the game draws the gestures and flies the arrows (<see cref="Arrows"/>).
/// </summary>
public sealed class BowDraw
{
    public const float FullSeconds = 1f, RecoverSeconds = 0.4f, PoseSeconds = 0.55f;
    // (Metres a second of an arrow loosed at no draw and at the full one; harm as the sword's, 1 to 3.)
    // (As Minecraft's bow, on our scale (Arrows.Gravity): the speed goes as the draw, FastestArrow at
    // the full one, and the draw rises fast at first and slower to the end, (t² + 2t) / 3 of the second
    // FullSeconds; past the pose it is about half. Until 22 October 2026 the draw grew evenly and the
    // speed as its power 1.5 (16 to 48 m/s, then 12–34, 9–30, 7–24, 24 × the draw, then 42 × it^1.5);
    // SlowestArrow only keeps it from hanging still.)
    public const float SlowestArrow = 1.5f, FastestArrow = 42f;
    private float _drawing = -1f, _recover;
    private bool _held, _pending, _posed;

    /// <summary>Whether the bow is drawn (the button held).</summary>
    public bool Drawing => _drawing >= 0f;
    /// <summary>How far through the drawing's gesture (seconds; past <see cref="PoseSeconds"/> once in the pose, at once in the sight).</summary>
    public float DrawnFor => !Drawing ? 0f : _posed ? MathF.Max(_drawing, PoseSeconds) : _drawing;
    /// <summary>How far it is drawn, 0 to 1 (from the press on, as Minecraft's bow: (t² + 2t) / 3, t the seconds over FullSeconds).</summary>
    public float Tension => Drawing ? Draw(_drawing / FullSeconds) : 0f;
    private static float Draw(float t) { t = Math.Clamp(t, 0f, 1f); return (t * t + 2f * t) / 3f; }
    /// <summary>This update the drawing began.</summary>
    public bool Started { get; private set; }
    /// <summary>This update an arrow was loosed, with <see cref="Power"/>.</summary>
    public bool Loosed { get; private set; }
    public float Power { get; private set; }
    public float ArrowSpeed => MathF.Max(SlowestArrow, FastestArrow * Power);
    public float Damage => 1f + 2f * Power;

    /// <summary>A step; <paramref name="drawn"/>: in the sight, the bow is held up already (the user's
    /// wish, 22 October 2026: "quando ho lo zoom non esiste nessun delay"): a press starts the tension at
    /// once, with no pose, and still it must be drawn ("non significa che sparo le freccie come fosse
    /// una pistola": a first try loosed at the full draw on the press).</summary>
    public void Update(float dt, bool held, bool enabled, bool drawn = false)
    {
        Started = Loosed = false;
        if (!enabled) { Reset(held); return; }
        _recover = MathF.Max(0f, _recover - dt);
        bool press = held && !_held;
        _held = held;
        if (Drawing)
        {
            _drawing += dt;
            _posed |= drawn || _drawing >= PoseSeconds;
            if (held) return;
            if (!_posed) { _drawing = -1f; return; }
            Power = Tension;
            Loosed = true;
            _drawing = -1f;
            _recover = RecoverSeconds;
            return;
        }
        // (A press while the last shot is recovered from waits for it, as long as it is held.)
        _pending = held && (_pending || press);
        if (_pending && _recover <= 0f)
        {
            _pending = false;
            (_drawing, _posed, Started) = (0f, drawn, true);
        }
    }

    /// <summary>Put away, or the button pressed before the bow was taken: nothing drawn.</summary>
    public void Reset(bool held = false)
    {
        _drawing = -1f; _recover = 0f; _held = held; _pending = _posed = false;
        Started = Loosed = false;
    }
}
