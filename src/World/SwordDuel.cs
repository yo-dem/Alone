using System.Numerics;

namespace Alone.World;

/// <summary>Device-free sword timing: deliberate buffered blows, a timed parry, and a short dodge.</summary>
public sealed class SwordDuel
{
    public enum Defense { Hit, Blocked, Parried, Evaded, GuardBroken }
    public const float ParryWindow = 0.18f, DodgeSeconds = 0.3f;
    private float _attack = -1f, _buffer, _sinceAttack = 10f, _guardAge = 10f;
    private float _dodge = -1f, _dodgeRest, _stun, _parryRest;
    private bool _attackHeld, _guardHeld, _dodgeHeld, _landed;
    private Vector2 _dodgeWay;
    public int Combo { get; private set; }
    public bool Guarding { get; private set; }
    public bool Attacking => _attack >= 0f;
    public bool Dodging => _dodge >= 0f;
    public float DodgePhase => Dodging ? _dodge / DodgeSeconds : 0f;
    public bool Invulnerable => _dodge is >= 0.04f and <= 0.23f;
    public bool StartedAttack { get; private set; }
    public bool StartedDodge { get; private set; }
    public bool Landed { get; private set; }
    public float AttackSeconds => Combo == 3 ? 0.42f : 0.34f;
    public float Damage => Combo == 3 ? 2f : 1f;
    public float MovementScale => Dodging ? 0f : _stun > 0f ? 0.2f : Guarding ? 0.45f : Attacking ? 0.55f : 1f;
    public Vector2 Travel { get; private set; }

    public void Update(float dt, bool attack, bool guard, bool dodge, Vector2 dodgeDirection, bool enabled)
    {
        StartedAttack = StartedDodge = Landed = false; Travel = Vector2.Zero;
        if (!enabled) { Reset(); return; }
        _buffer = MathF.Max(0f, _buffer - dt);
        _dodgeRest = MathF.Max(0f, _dodgeRest - dt);
        _parryRest = MathF.Max(0f, _parryRest - dt);
        _stun = MathF.Max(0f, _stun - dt); _sinceAttack += dt;
        if (attack && !_attackHeld) _buffer = 0.2f;
        if (guard && !_guardHeld) _guardAge = 0f;
        else _guardAge += dt;
        bool dodgePress = dodge && !_dodgeHeld;
        (_attackHeld, _guardHeld, _dodgeHeld) = (attack, guard, dodge);
        if (dodgePress && _dodgeRest <= 0f && _stun <= 0f)
        {
            _dodgeWay = dodgeDirection.LengthSquared() > 1e-4f ? Vector2.Normalize(dodgeDirection) : -Vector2.UnitX;
            _dodge = 0f; _dodgeRest = 0.7f; _attack = -1f; _buffer = 0f;
            StartedDodge = true;
        }
        if (Dodging)
        {
            float step = MathF.Min(dt, DodgeSeconds - _dodge);
            Travel = _dodgeWay * (7.2f * step);
            if ((_dodge += dt) >= DodgeSeconds) _dodge = -1f;
        }
        if (Attacking)
        {
            _attack += dt;
            if (!_landed && _attack >= 0.15f) { _landed = Landed = true; }
            if (_attack >= AttackSeconds) _attack = -1f;
        }
        Guarding = guard && !Dodging && !Attacking && _stun <= 0f;
        if (_buffer > 0f && !Attacking && !Dodging && !Guarding && _stun <= 0f)
        {
            Combo = _sinceAttack > 0.8f || Combo == 3 ? 1 : Combo + 1;
            _attack = 0f; _sinceAttack = 0f; _landed = false; _buffer = 0f;
            StartedAttack = true;
        }
    }

    public Defense Defend(bool heavy, bool inFront)
    {
        if (Invulnerable) return Defense.Evaded;
        if (!Guarding || !inFront) { Hurt(); return Defense.Hit; }
        if (!heavy && _guardAge <= ParryWindow && _parryRest <= 0f)
        {
            _parryRest = 0.35f;
            return Defense.Parried;
        }
        if (!heavy) return Defense.Blocked;
        Hurt();
        return Defense.GuardBroken;
    }
    public void Hurt()
    {
        _stun = 0.45f; _attack = -1f; _buffer = 0f; Guarding = false;
    }
    public void Reset()
    {
        _attack = _dodge = -1f; _buffer = _dodgeRest = _stun = _parryRest = 0f;
        _guardAge = _sinceAttack = 10f; Combo = 0; Guarding = false;
        _attackHeld = _guardHeld = _dodgeHeld = false;
    }
}
