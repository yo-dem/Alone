namespace Alone.World;

/// <summary>One complete slash per press. Presses during a slash are discarded, never queued.</summary>
public sealed class SwordSwing
{
    public const float Seconds = 0.85f, ImpactAt = 0.34f;
    private float _elapsed = -1f;
    private bool _held, _hit;
    public bool Active => _elapsed >= 0f;
    public float Progress => Active ? _elapsed / Seconds : -1f;
    public bool Started { get; private set; }
    public bool Landed { get; private set; }

    public void Update(float dt, bool held, bool pressed, bool enabled)
    {
        Started = Landed = false;
        if (!enabled) { Reset(held); return; }
        bool press = pressed || held && !_held;
        _held = held;
        if (Active)
        {
            _elapsed += MathF.Max(0f, dt);
            if (!_hit && _elapsed >= ImpactAt) { _hit = Landed = true; }
            if (_elapsed >= Seconds) _elapsed = -1f;
            return;
        }
        if (!press) return;
        _elapsed = 0f; _hit = false; Started = true;
    }

    public void Reset(bool held = false)
    {
        _elapsed = -1f; _held = held; _hit = false;
        Started = Landed = false;
    }
}
