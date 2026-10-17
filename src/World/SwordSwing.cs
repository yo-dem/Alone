namespace Alone.World;

public enum SwordCut { Diagonal, Horizontal, Overhead }

/// <summary>Hold/release strokes, with a bounded faster follow-up after a confirmed hit.</summary>
public sealed class SwordSwing
{
    // The enemy's simple diagonal stroke uses these same timings.
    public const float Seconds = 0.85f, ImpactAt = 0.34f;
    public const float ChargeSeconds = 1.1f, HeavyAt = 0.65f;
    public const float BaseRate = 1.2f, HitRate = 1.6f, FollowUpSeconds = 1.25f, InputBufferSeconds = 0.35f;
    private float _elapsed = -1f, _charging = -1f;
    private float _followLeft, _bufferLeft, _bufferPower = -1f;
    private bool _held, _hit, _confirmed;
    private int _next;
    public bool Active => _elapsed >= 0f;
    public bool Charging => _charging >= 0f;
    public float Charge => Charging ? Math.Clamp(_charging / ChargeSeconds, 0f, 1f) : 0f;
    public float Power { get; private set; }
    public SwordCut Cut { get; private set; }
    public bool Heavy => Power >= HeavyAt;
    public float Damage => 1f + Power * 2f;
    public float Rate { get; private set; } = BaseRate;
    public float Duration => (Cut switch { SwordCut.Horizontal => 1f, SwordCut.Overhead => 1.05f, _ => Seconds }) / Rate;
    public float ImpactSeconds => (Cut switch { SwordCut.Horizontal => 0.2f, SwordCut.Overhead => 0.58f, _ => ImpactAt }) / Rate;
    public bool AcceptsPress => !Active || _confirmed && _elapsed >= Duration - InputBufferSeconds && _bufferPower < 0f && !Charging;
    public float Progress => Active ? _elapsed / Duration : -1f;
    public bool Impacted => _hit;
    public bool Started { get; private set; }
    public bool Landed { get; private set; }

    public void Update(float dt, bool held, bool pressed, bool enabled)
    {
        Started = Landed = false;
        if (!enabled) { Reset(held); return; }
        dt = MathF.Max(0f, dt);
        _followLeft = MathF.Max(0f, _followLeft - dt);
        _bufferLeft = MathF.Max(0f, _bufferLeft - dt);
        if (_bufferLeft <= 0f) _bufferPower = -1f;
        bool press = pressed || held && !_held;
        _held = held;
        if (Active)
        {
            _elapsed += dt;
            if (!_hit && _elapsed >= ImpactSeconds) { _hit = Landed = true; }
            if (_confirmed && _elapsed >= Duration - InputBufferSeconds)
            {
                if (Charging)
                {
                    _charging = MathF.Min(ChargeSeconds, _charging + dt);
                    if (!held) Buffer();
                }
                else if (press && _bufferPower < 0f)
                {
                    _charging = 0f;
                    if (!held) Buffer();
                }
            }
            if (_elapsed >= Duration) _elapsed = -1f;
            return;
        }
        if (_bufferPower >= 0f)
        {
            float power = _bufferPower; _bufferPower = -1f;
            Release(power);
            return;
        }
        if (Charging)
        {
            _charging = MathF.Min(ChargeSeconds, _charging + MathF.Max(0f, dt));
            if (!held) Release(Charge);
        }
        else if (press)
        {
            _charging = 0f;
            if (!held) Release(0f); // a complete short click between update frames
        }
    }

    /// <summary>Only a real landed hit grants the next stroke a short-lived rate bonus.</summary>
    public void ConfirmHit()
    {
        if (!Landed || _confirmed) return;
        _confirmed = true; _followLeft = FollowUpSeconds;
    }

    private void Buffer()
    {
        _bufferPower = Charge;
        // Allow the current recovery to finish, plus a short grace for the next update.
        _bufferLeft = MathF.Max(0f, Duration - _elapsed) + InputBufferSeconds;
        _charging = -1f;
    }

    private void Release(float power)
    {
        Power = power;
        Rate = _followLeft > 0f ? HitRate : BaseRate;
        _followLeft = 0f;
        Cut = Heavy ? SwordCut.Overhead : (SwordCut)(_next++ % 3);
        _charging = -1f; _elapsed = 0f; _hit = _confirmed = false; Started = true;
    }

    public void Reset(bool held = false)
    {
        _elapsed = _charging = _bufferPower = -1f;
        _followLeft = _bufferLeft = 0f; Rate = BaseRate;
        _held = held; _hit = _confirmed = false;
        Started = Landed = false;
    }
}
