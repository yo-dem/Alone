namespace Alone.World;

public enum SwordCut { Diagonal, Horizontal, Overhead }

/// <summary>Hold to charge, release for one complete stroke. Input during the stroke is discarded.</summary>
public sealed class SwordSwing
{
    // The enemy's simple diagonal stroke uses these same timings.
    public const float Seconds = 0.85f, ImpactAt = 0.34f;
    public const float ChargeSeconds = 1.1f, HeavyAt = 0.65f;
    private float _elapsed = -1f, _charging = -1f;
    private bool _held, _hit;
    private int _next;
    public bool Active => _elapsed >= 0f;
    public bool Charging => _charging >= 0f;
    public float Charge => Charging ? Math.Clamp(_charging / ChargeSeconds, 0f, 1f) : 0f;
    public float Power { get; private set; }
    public SwordCut Cut { get; private set; }
    public bool Heavy => Power >= HeavyAt;
    public float Damage => 1f + Power * 2f;
    public float Duration => Cut switch { SwordCut.Horizontal => 1f, SwordCut.Overhead => 1.05f, _ => Seconds };
    public float ImpactSeconds => Cut switch { SwordCut.Horizontal => 0.2f, SwordCut.Overhead => 0.58f, _ => ImpactAt };
    public float Progress => Active ? _elapsed / Duration : -1f;
    public bool Impacted => _hit;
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
            if (!_hit && _elapsed >= ImpactSeconds) { _hit = Landed = true; }
            if (_elapsed >= Duration) _elapsed = -1f;
            return;
        }
        if (Charging)
        {
            _charging = MathF.Min(ChargeSeconds, _charging + MathF.Max(0f, dt));
            if (!held) Release();
        }
        else if (press)
        {
            _charging = 0f;
            if (!held) Release(); // a complete short click between update frames
        }
    }

    private void Release()
    {
        Power = Charge;
        Cut = Heavy ? SwordCut.Overhead : (SwordCut)(_next++ % 3);
        _charging = -1f; _elapsed = 0f; _hit = false; Started = true;
    }

    public void Reset(bool held = false)
    {
        _elapsed = _charging = -1f; _held = held; _hit = false;
        Started = Landed = false;
    }
}
