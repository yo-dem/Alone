namespace Alone.World;

public enum SwordCut { Diagonal, Horizontal, Overhead }

/// <summary>
/// The left button's hold/release stroke: a click is a broad horizontal cut, a full charge an overhead one.
/// A new click while a stroke plays cuts it short and starts the next from the top at once, as soon as
/// the blade has passed (a click before the impact waits for it: every click is a blow, none is lost).
/// </summary>
public sealed class SwordSwing
{
    // The enemy's simple diagonal stroke uses these same timings.
    public const float Seconds = 0.85f, ImpactAt = 0.34f;
    public const float ChargeSeconds = 1.1f, HeavyAt = 0.65f;
    public const float BaseRate = 1.2f, HitRate = 1.6f, FollowUpSeconds = 1.25f;
    private float _elapsed = -1f, _charging = -1f, _followLeft;
    private bool _held, _hit, _confirmed, _again;
    public bool Active => _elapsed >= 0f;
    public bool Charging => _charging >= 0f;
    public float Charge => Charging ? Math.Clamp(_charging / ChargeSeconds, 0f, 1f) : 0f;
    public float Power { get; private set; }
    public SwordCut Cut { get; private set; } = SwordCut.Horizontal;
    public bool Heavy => Power >= HeavyAt;
    public float Damage => 1f + Power * 2f;
    public float Rate { get; private set; } = BaseRate;
    public float Duration => (Cut == SwordCut.Overhead ? 1.05f : 1f) / Rate;
    // The broad horizontal pass is retimed in Blow.ClipPhase, crossing the target at 26%.
    public float ImpactSeconds => (Cut == SwordCut.Overhead ? 0.58f : 0.26f) / Rate;
    public bool AcceptsPress => !Charging;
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
        bool press = pressed || held && !_held;
        _held = held;
        if (Active)
        {
            _elapsed += dt;
            if (!_hit && _elapsed >= ImpactSeconds) _hit = Landed = true;
            if (press) _again = true;
            // Never two impacts in one update: a click on the impact's frame restarts on the next.
            if (_again && _hit && !Landed) { Release(0f); return; }
            if (_elapsed >= Duration) _elapsed = -1f;
            return;
        }
        if (_again) { Release(0f); return; }
        if (Charging)
        {
            _charging = MathF.Min(ChargeSeconds, _charging + dt);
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

    private void Release(float power)
    {
        Power = power;
        Rate = _followLeft > 0f ? HitRate : BaseRate;
        _followLeft = 0f;
        Cut = Heavy ? SwordCut.Overhead : SwordCut.Horizontal;
        _charging = -1f; _elapsed = 0f; _hit = _confirmed = _again = false; Started = true;
    }

    public void Reset(bool held = false)
    {
        _elapsed = _charging = -1f;
        _followLeft = 0f; Rate = BaseRate;
        _held = held; _hit = _confirmed = _again = false;
        Started = Landed = false;
    }
}
