namespace Alone.World;

public enum SwordCut { Diagonal, Horizontal, Overhead, Stab, Backhand }

/// <summary>
/// The left button's hold/release stroke: a click is a light cut of the chain, a full charge a heavy one.
/// A click during a stroke is kept and, once the stroke has played <see cref="RestartAt"/> of itself,
/// cuts its tail short and starts the next from the top: clicking on and on gives a steady flow of
/// quick blows, never faster than that. Only a press held <see cref="HoldToCharge"/> starts to charge,
/// and only then the bar shows (the user's wish: the bar got in the way of quick clicking); let go
/// sooner, it is a light blow. The blow that fells takes the full bar, which fills in <see cref="ChargeSeconds"/> after that, and is any of the
/// broad cuts at random (<see cref="Pick"/>). Light strokes are
/// assorted at random (broad horizontal left to right, backhand from high right to low left, thrust,
/// diagonal from high), never the same twice running; one after another (a restart, or within
/// <see cref="ChainGap"/> of the last one's end) goes at <see cref="HitRate"/>.
/// </summary>
public sealed class SwordSwing
{
    // The enemy's simple diagonal stroke uses these same timings.
    public const float Seconds = 0.85f, ImpactAt = 0.34f;
    public const float ChargeSeconds = 0.6f, HeavyAt = 1f;
    public const float BaseRate = 1.2f, HitRate = 1.6f, FollowUpSeconds = 1.25f;
    public const float RestartAt = 0.8f, ChainGap = 0.6f, HoldToCharge = 0.5f;
    private static readonly SwordCut[] LightCuts = [SwordCut.Horizontal, SwordCut.Backhand, SwordCut.Stab, SwordCut.Diagonal];
    private float _sinceEnd = float.MaxValue;
    private float _elapsed = -1f, _charging = -1f, _followLeft;
    private float _heldFor = -1f; // (how long the press not yet spent on a charge has been held; negative for none)
    private bool _held, _hit, _confirmed, _queued;
    public bool Active => _elapsed >= 0f;
    public bool Charging => _charging >= 0f;
    public float Charge => Charging ? Math.Clamp(_charging / ChargeSeconds, 0f, 1f) : 0f;
    public float Power { get; private set; }
    public SwordCut Cut { get; private set; } = SwordCut.Horizontal;
    public bool Heavy => Power >= HeavyAt;
    public float Damage => 1f + Power * 2f;
    public float Rate { get; private set; } = BaseRate;
    public float Duration => Cut switch { SwordCut.Overhead => 1.05f, SwordCut.Diagonal => Seconds, SwordCut.Stab => 0.9f, SwordCut.Backhand => 0.7f, _ => 1f } / Rate;
    // The broad horizontal pass is retimed in Blow.ClipPhase, crossing the target at 26%; the
    // diagonal's edge crosses at 40% of its clip, the thrust is at its farthest at about a third, the
    // backhand (high right to low left) comes down across at half its way.
    public float ImpactSeconds => Cut switch { SwordCut.Overhead => 0.58f, SwordCut.Diagonal => ImpactAt, SwordCut.Stab => 0.3f, SwordCut.Backhand => 0.35f, _ => 0.26f } / Rate;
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
        if (!Active) _sinceEnd += dt;
        bool press = pressed || held && !_held;
        _held = held;
        if (press) _heldFor = 0f;
        else if (held && _heldFor >= 0f) _heldFor += dt;
        bool charges = held && _heldFor >= HoldToCharge;
        if (Active)
        {
            _elapsed += dt;
            if (!_hit && _elapsed >= ImpactSeconds) _hit = Landed = true;
            // A press during the stroke is kept for RestartAt: then a light blow, or the charge if held long.
            _queued |= press;
            // (Never two impacts in one update: the impact comes well before RestartAt.)
            if (_hit && !Landed && _elapsed >= RestartAt * Duration)
            {
                if (charges) { _elapsed = -1f; _charging = 0f; _queued = false; _sinceEnd = 0f; return; }
                if (_queued) { Release(0f); return; }
            }
            if (_elapsed >= Duration) { _elapsed = -1f; _sinceEnd = 0f; }
            return;
        }
        if (Charging)
        {
            _charging = MathF.Min(ChargeSeconds, _charging + dt);
            if (!held) Release(Charge);
            return;
        }
        _queued |= press;
        if (charges) { _charging = 0f; _queued = false; }
        else if (_queued && !held) Release(0f); // a click, let go before the bar would show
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
        // (Chained: a restart, or pressed within ChainGap of the last stroke's end; the time since counts the charge too.)
        bool chained = Active || _sinceEnd - MathF.Max(0f, _heldFor) <= ChainGap;
        Rate = _followLeft > 0f || chained && !Heavy ? HitRate : BaseRate;
        _followLeft = 0f;
        Cut = Pick(Heavy ? HeavyCuts : LightCuts);
        _sinceEnd = float.MaxValue;
        _charging = -1f; _elapsed = 0f; _hit = _confirmed = _queued = false; Started = true;
        if (!_held) _heldFor = -1f; // (still held, it may yet charge)
    }

    // The full charge's cut, at random among the broad ones (the user's wish: it had always been the
    // overhead one); every cut at random, never the same twice running. Its own small generator: a gesture, not the world.
    private static readonly SwordCut[] HeavyCuts = [SwordCut.Overhead, SwordCut.Horizontal, SwordCut.Backhand, SwordCut.Diagonal];
    private uint _dice = 2463534242u;
    private SwordCut Pick(SwordCut[] cuts)
    {
        SwordCut cut;
        do
        {
            _dice ^= _dice << 13; _dice ^= _dice >> 17; _dice ^= _dice << 5;
            cut = cuts[_dice % (uint)cuts.Length];
        } while (cut == Cut);
        return cut;
    }

    public void Reset(bool held = false)
    {
        _elapsed = _charging = -1f;
        _followLeft = 0f; Rate = BaseRate; _sinceEnd = float.MaxValue;
        _held = held; _hit = _confirmed = _queued = false; _heldFor = -1f;
        Started = Landed = false;
    }
}
