namespace Alone.World;

public enum SwordCut { Diagonal, Horizontal, Overhead, Stab, Backhand }

/// <summary>
/// The left button's hold/release stroke: a click is a light cut of the chain, a full charge a heavy one.
/// A new click once the stroke has played <see cref="RestartAt"/> of itself cuts its tail short and starts
/// the next from the top at once; a click earlier than that is let go (no continuous spam of blows).
/// A press held there (made during the stroke or then) charges instead, so holding always charges.
/// The blow that fells takes the full bar, which fills in <see cref="ChargeSeconds"/>, and is any of the
/// broad cuts at random (<see cref="NextHeavy"/>). Light strokes one
/// after another (a restart, or within <see cref="ChainGap"/> of the last one's end) go through the
/// chain: broad horizontal (left to right), backhand (high right to low left), thrust, diagonal from high, and
/// round again; after a pause it starts over.
/// </summary>
public sealed class SwordSwing
{
    // The enemy's simple diagonal stroke uses these same timings.
    public const float Seconds = 0.85f, ImpactAt = 0.34f;
    public const float ChargeSeconds = 0.6f, HeavyAt = 1f;
    public const float BaseRate = 1.2f, HitRate = 1.6f, FollowUpSeconds = 1.25f;
    public const float RestartAt = 0.8f, ChainGap = 0.6f;
    private static readonly SwordCut[] Chain = [SwordCut.Horizontal, SwordCut.Backhand, SwordCut.Stab, SwordCut.Diagonal];
    private int _link = -1;
    private float _sinceEnd = float.MaxValue;
    private float _elapsed = -1f, _charging = -1f, _followLeft;
    private bool _held, _hit, _confirmed, _holding;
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
    /// <summary>Which of the chain's strokes this one is (0 to 3), or -1 for the overhead cut.</summary>
    public int Link => Heavy ? -1 : _link;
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
        if (Active)
        {
            _elapsed += dt;
            if (!_hit && _elapsed >= ImpactSeconds) _hit = Landed = true;
            // A press during the stroke counts while the button stays down; a short click before RestartAt is let go.
            _holding = held && (_holding || press);
            // (Never two impacts in one update: the impact comes well before RestartAt.)
            if (_hit && !Landed && _elapsed >= RestartAt * Duration && (press || _holding))
            {
                if (held) { _elapsed = -1f; _charging = 0f; _holding = false; _sinceEnd = 0f; }
                else Release(0f);
                return;
            }
            if (_elapsed >= Duration) { _elapsed = -1f; _sinceEnd = 0f; }
            return;
        }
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
        // (Chained: a restart, or pressed within ChainGap of the last stroke's end; the time since counts the charge too.)
        bool chained = Active || _sinceEnd - MathF.Max(0f, _charging) <= ChainGap;
        _link = Heavy ? -1 : chained && _link >= 0 ? (_link + 1) % Chain.Length : 0;
        Cut = Heavy ? NextHeavy() : Chain[_link];
        _sinceEnd = float.MaxValue;
        _charging = -1f; _elapsed = 0f; _hit = _confirmed = _holding = false; Started = true;
    }

    // The full charge's cut, at random among the broad ones, never the same twice running (the
    // user's wish: it had always been the overhead one). Its own small generator: a gesture, not the world.
    private static readonly SwordCut[] HeavyCuts = [SwordCut.Overhead, SwordCut.Horizontal, SwordCut.Backhand, SwordCut.Diagonal];
    private uint _dice = 2463534242u;
    private SwordCut _lastHeavy = SwordCut.Stab;
    private SwordCut NextHeavy()
    {
        SwordCut cut;
        do
        {
            _dice ^= _dice << 13; _dice ^= _dice >> 17; _dice ^= _dice << 5;
            cut = HeavyCuts[_dice % (uint)HeavyCuts.Length];
        } while (cut == _lastHeavy);
        return _lastHeavy = cut;
    }

    public void Reset(bool held = false)
    {
        _elapsed = _charging = -1f;
        _followLeft = 0f; Rate = BaseRate; _link = -1; _sinceEnd = float.MaxValue;
        _held = held; _hit = _confirmed = _holding = false;
        Started = Landed = false;
    }
}
