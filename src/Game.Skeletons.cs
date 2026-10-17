using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;
using Shader = Alone.Rendering.Shader;

namespace Alone;

// The skeletons of the night (World/Skeletons: what they do), drawn and fought: a model of the
// KayKit Skeletons pack each, with its weapons in its hands; the sword strikes them.
public sealed partial class Game
{
    private Skeletons _skeletons = null!;
    private readonly SwordDuel _duel = new();
    private bool _dueling, _wasGuarding;
    private Vector2 _duelStep;
    private float _duelFlash;
    private SwordDuel.Defense _lastDefense;
    private static readonly bool DuelCheck = Environment.GetEnvironmentVariable("ALONE_DUEL_CHECK") == "1";
    private bool _duelCheckSpawned;
    private bool DuelNear => SkeletonsOn && _skeletons is not null && _carried.Held == Weapon.Sword
        && !_player.Swimming && !_player.Flying && !_vitals.Dead && _skeletons.Nearest(_player.Position, 8f) is not null;

    private void PrepareDuel(float dt, bool playing, Vector2 move)
    {
        if (DuelCheck && IntroOver && !_duelCheckSpawned)
        {
            _duelCheckSpawned = true; _skeletons.Clear(); _skeletons.Rising = false;
            var summonWay = new Vector2(MathF.Cos(_player.Yaw), MathF.Sin(_player.Yaw));
            for (int i = 0; i < 3; i++)
            {
                var at = new Vector2(_player.Position.X, _player.Position.Z) + summonWay * (4f + i) + new Vector2(-summonWay.Y, summonWay.X) * (i - 1) * 3f;
                _skeletons.Summon((Skeletons.Kind)i, new(at.X, _terrainField.Height(at.X, at.Y), at.Y), at).Heading = _player.Yaw + MathF.PI;
            }
        }
        _dueling = DuelNear && playing && !Stowing && _shown == Chosen && _hands.EatProgress is null;
        bool attack = playing && (_input.Mice.Any(m => m.IsButtonPressed(MouseButton.Left)) || _time > AutoStrikeAt);
        bool guard = playing && _input.Mice.Any(m => m.IsButtonPressed(MouseButton.Right));
        bool dodge = playing && _keyboard.IsKeyPressed(Key.Space);
        var ahead = new Vector2(MathF.Cos(_player.Yaw), MathF.Sin(_player.Yaw));
        var direction = ahead * move.Y + new Vector2(-ahead.Y, ahead.X) * move.X;
        if (direction.LengthSquared() < 1e-4f) direction = -ahead;
        if (DuelCheck && IntroOver)
        {
            playing = true; _dueling = DuelNear;
            var enemy = _skeletons.ActiveFighter;
            guard = enemy is { Heavy: false, AttackTime: >= 0f } && enemy.AttackTime >= enemy.Preparation - 0.02f;
            dodge = enemy is { Heavy: true, AttackTime: >= 0f } && enemy.AttackTime >= enemy.Preparation - 0.02f;
            attack = _skeletons.Nearest(_player.Position, SwordReach) is { Exposed: > 0f };
            if (dodge) direction = new(-ahead.Y, ahead.X);
        }
        _duel.Update(dt, attack, guard, dodge, direction, _dueling);
        _duelStep = _duel.Travel;
        _duelFlash = MathF.Max(0f, _duelFlash - dt);
        _player.MovementScale = _dueling ? _duel.MovementScale : 1f;
        _cat.CombatGuard = _duel.Guarding;
        float duck = MathF.Sin(_duel.DodgePhase * MathF.PI);
        _cat.CombatPose = Matrix4x4.CreateRotationX(duck * 0.3f) * Matrix4x4.CreateTranslation(0f, -duck * 0.22f, 0f);
        if (_duel.StartedDodge || _duel.Guarding && !_wasGuarding) _cat.CancelStrike();
        _wasGuarding = _duel.Guarding;
        if (_duel.StartedAttack)
        {
            _cat.CancelStrike();
            _cat.ReleasePose();
            var blow = SwordBlows[(_duel.Combo - 1) % SwordBlows.Length] with { Seconds = _duel.AttackSeconds };
            _cat.Strike([blow], through: true);
            // A small approach, never teleporting through a body or pulling the camera to a target.
            if (SwordFoe() is { } foe)
            {
                var offset = new Vector2(foe.X - _player.Position.X, foe.Z - _player.Position.Z);
                if (offset.Length() > 1.6f) _duelStep += Vector2.Normalize(offset) * MathF.Min(0.32f, offset.Length() - 1.6f);
            }
        }
    }

    private void DuelLands(bool playing)
    {
        if (!_dueling || !_duel.Landed) return;
        if (!_skeletons.Strike(_player.Position, _catHeading, SwordReach, _duel.Damage))
            _hands.Blow(HandsNow(playing), Weapon.Sword, SwordWorth);
    }

    private SwordDuel.Defense DefendSword(Skeletons.Skeleton enemy)
    {
        var to = new Vector2(enemy.Position.X - _player.Position.X, enemy.Position.Z - _player.Position.Z);
        bool front = to.LengthSquared() < 1e-4f || Vector2.Dot(Vector2.Normalize(to), new(MathF.Cos(_catHeading), MathF.Sin(_catHeading))) > 0.25f;
        var result = _dueling ? _duel.Defend(enemy.Heavy, front) : SwordDuel.Defense.Hit;
        if (DuelCheck) Console.WriteLine($"DUEL t={_time:0.00} {enemy.Kind} heavy={enemy.Heavy} defense={result} hp={enemy.Health:0} active={_skeletons.All.Count(s => s.AttackTime >= 0f)}");
        _lastDefense = result; _duelFlash = 0.4f;
        if (result is SwordDuel.Defense.Hit or SwordDuel.Defense.GuardBroken)
        {
            _cat.CancelStrike(); _cat.Play("Hit_A");
        }
        else if (result is SwordDuel.Defense.Blocked or SwordDuel.Defense.Parried)
            _cat.Play("Melee_Block_Hit");
        return result;
    }
    private static readonly string SkeletonFolder = Path.Combine(AppContext.BaseDirectory, "assets", "kaykit", "skeletons");
    private static readonly bool SkeletonsOn = Environment.GetEnvironmentVariable("ALONE_SKELETONS") != "0";
    // Each kind: its model, what it holds in the right hand and in the left (the axe turned round,
    // as the player's: blade ahead), and its blow.
    private static readonly Dictionary<Skeletons.Kind, (string Model, string Right, string? Left, bool Turned, string Blow)> SkeletonKinds = new()
    {
        [Skeletons.Kind.Minion] = ("Skeleton_Minion", "Skeleton_Axe", null, true, "Melee_1H_Attack_Chop"),
        [Skeletons.Kind.Warrior] = ("Skeleton_Warrior", "Skeleton_Blade", "Skeleton_Shield_Large_A", false, "Melee_1H_Attack_Slice_Diagonal"),
        [Skeletons.Kind.Rogue] = ("Skeleton_Rogue", "Skeleton_Blade", "Skeleton_Shield_Small_B", false, "Melee_1H_Attack_Stab"),
        [Skeletons.Kind.Mage] = ("Skeleton_Mage", "Skeleton_Staff", null, false, "Melee_2H_Attack_Slice"),
    };
    private readonly Dictionary<string, StaticModel> _skeletonGear = new();
    // The models not in use, by kind (one of each made at the start; more when a group needs them),
    // and the one each skeleton wears with what of it has been shown (its blows and hits, its death).
    private readonly Dictionary<Skeletons.Kind, Stack<SkinnedAnimalRenderer>> _skeletonSpare = new();
    private readonly Dictionary<Skeletons.Skeleton, (SkinnedAnimalRenderer Model, int Blows, int Hits, int Dodges, bool Dying)> _skeletonLooks = new();
    private const float SkeletonDrawn = 130f; // (metres: farther ones are not drawn; they rise up to 110 m away)
    // Each gives a faint, ghostly light round itself (the user could not find them in the dark:
    // "così, ma visibili"), and its eyes shine (SkinnedAnimalRenderer.Profile.Glow).
    private static readonly Vector3 SkeletonLight = new(0.7f, 1.4f, 0.95f);
    private const float SkeletonLightRadius = 9f, SkeletonLightHeight = 1.6f;

    /// <summary>The lights of the skeletons still standing (the nearest first: those far off are lost among the lights' places).</summary>
    private void SkeletonLights(List<PointLight> into)
    {
        into.Clear();
        if (!SkeletonsOn) return;
        foreach (var s in _skeletons.All.OrderBy(s => Vector3.DistanceSquared(s.Position, _player.Position)))
            if (s.Alive && Vector3.Distance(s.Position, _player.Position) < SkeletonDrawn)
                into.Add(new PointLight(SkeletonFeet(s) + new Vector3(0f, SkeletonLightHeight, 0f), SkeletonLight * (1f - s.Sink), SkeletonLightRadius));
    }
    private const float SwordReach = 2.3f;   // (how far the sword reaches a skeleton from the character's feet)

    private void LoadSkeletons()
    {
        foreach (var (kind, (model, right, left, _, _)) in SkeletonKinds)
        {
            foreach (var gear in new[] { right, left })
                if (gear is not null && !_skeletonGear.ContainsKey(gear))
                    _skeletonGear[gear] = new StaticModel(_gl, Path.Combine(SkeletonFolder, gear + ".gltf"));
            _skeletonSpare[kind] = new Stack<SkinnedAnimalRenderer>();
            _skeletonSpare[kind].Push(new SkinnedAnimalRenderer(_gl, SkeletonFolder, SkinnedAnimalRenderer.Skeleton(model)));
        }
    }

    /// <summary>The skeletons of the world being built (none with ALONE_SKELETONS=0).</summary>
    private void BuildSkeletons()
    {
        foreach (var (skeleton, look) in _skeletonLooks) _skeletonSpare[skeleton.Kind].Push(look.Model);
        _skeletonLooks.Clear();
        _duel.Reset();
        _duelCheckSpawned = false;
        _skeletons = new Skeletons(_terrainField, _ground, _treeField, _save.Seed) { Architecture = _scene.Architecture };
        if (LogHud) _skeletons.Risen = (home, count) => Console.WriteLine(
            $"Scheletri: {count} sorgono nel bosco a {home.X:0} {home.Y:0}, a {Vector2.Distance(home, new Vector2(_player.Position.X, _player.Position.Z)):0} m");
    }

    /// <summary>A step of the night's skeletons: they move and strike (the player is hurt), and their models follow.</summary>
    private void UpdateSkeletons(float dt)
    {
        if (!SkeletonsOn) return;
        // (Debug, ALONE_SKELETON=still: they do not see the player, to be looked at.)
        bool here = IntroOver && !_vitals.Dead && !_player.Flying && Environment.GetEnvironmentVariable("ALONE_SKELETON") != "still";
        float damage = _skeletons.Update(_player.Position, here, _dayCycle.Dark, dt, DefendSword);
        if (damage > 0f)
        {
            _vitals.Damage(damage);
            _dirty = true;
            if (_vitals.Dead) Die();
        }
        _skeletons.ResolveCollision(ref _player.Position, Player.BodyRadius);
        // Their models: one taken for each that rose, given back for each gone.
        foreach (var gone in _skeletonLooks.Keys.Where(s => !_skeletons.All.Contains(s)).ToList())
        {
            _skeletonSpare[gone.Kind].Push(_skeletonLooks[gone].Model);
            _skeletonLooks.Remove(gone);
        }
        foreach (var s in _skeletons.All)
        {
            if (!_skeletonLooks.TryGetValue(s, out var look))
            {
                var model = _skeletonSpare[s.Kind].Count > 0 ? _skeletonSpare[s.Kind].Pop()
                    : new SkinnedAnimalRenderer(_gl, SkeletonFolder, SkinnedAnimalRenderer.Skeleton(SkeletonKinds[s.Kind].Model));
                model.Play("Spawn_Ground");
                look = (model, s.Blows, s.Hits, s.Dodges, false);
            }
            if (s.Blows != look.Blows)
            {
                look.Model.CancelStrike();
                look.Model.ReleasePose();
                look.Model.Strike([
                    new(SkeletonKinds[s.Kind].Blow, 0f, 0.42f, s.Preparation),
                    new(SkeletonKinds[s.Kind].Blow, 0.42f, 0.9f, Skeletons.Swing),
                    new(SkeletonKinds[s.Kind].Blow, 0.9f, 1.15f, Skeletons.Recovery)], through: true);
            }
            if (s.Hits != look.Hits && s.Alive && s.State == Skeletons.State.Staggered)
            { look.Model.CancelStrike(); look.Model.Play("Hit_A"); }
            if (s.Dodges != look.Dodges && s.Alive)
            {
                if (s.Exposed > 0f) { look.Model.CancelStrike(); look.Model.Play("Hit_B"); }
                else look.Model.Play("Melee_Block");
            }
            if (!s.Alive && !look.Dying) { look.Model.CancelStrike(); look.Model.Play("Death_A", hold: true); }
            look.Model.CombatGuard = s.State == Skeletons.State.Chasing && s.AttackTime < 0f;
            _skeletonLooks[s] = (look.Model, s.Blows, s.Hits, s.Dodges, !s.Alive);
            look.Model.Update(dt, s.Speed, true, false, 0f, Player.JumpSpeed, -1f, -1f, -1f);
        }
    }

    /// <summary>A blow of the sword lands: on a skeleton before the character, if one is in reach (then on nothing else).</summary>
    private bool SwordLands() => SkeletonsOn && _skeletons.Strike(_player.Position, _catHeading, SwordReach);

    /// <summary>The skeleton the sword turns to while it swings (the nearest, within a little more than its reach), if any.</summary>
    private Vector3? SwordFoe()
    {
        if (!SkeletonsOn || _carried.Held != Weapon.Sword) return null;
        var foe = _skeletons.ActiveFighter is { Alive: true } active && Vector3.Distance(active.Position, _player.Position) < 4f
            ? active : _skeletons.Nearest(_player.Position, SwordReach + 0.7f);
        if (foe is null) return null;
        var d = new Vector2(foe.Position.X - _player.Position.X, foe.Position.Z - _player.Position.Z);
        return d.LengthSquared() < 1e-4f || Vector2.Dot(Vector2.Normalize(d), new(MathF.Cos(_player.Yaw), MathF.Sin(_player.Yaw))) > -0.25f ? foe.Position : null;
    }

    // Where a skeleton is drawn: its feet, sunk into the ground as it vanishes.
    private static Vector3 SkeletonFeet(Skeletons.Skeleton s) => s.Position - new Vector3(0f, 1.6f * s.Sink, 0f);

    private Matrix4x4 SkeletonGearPlaced(Skeletons.Skeleton s, SkinnedAnimalRenderer model, bool left) =>
        (!left && SkeletonKinds[s.Kind].Turned ? Matrix4x4.CreateRotationY(MathF.PI) : Matrix4x4.Identity) * model.Bone(left ? "handslot.l" : "handslot.r", SkeletonFeet(s), s.Heading);

    /// <summary>The skeletons and their weapons, with the object shader (or a shadow one) bound; those within <paramref name="reach"/> of <paramref name="near"/>.</summary>
    private void DrawSkeletons(Shader shader, Vector3 near, float reach)
    {
        foreach (var (s, look) in _skeletonLooks)
        {
            if (Vector3.DistanceSquared(s.Position, near) > reach * reach) continue;
            look.Model.Draw(shader, SkeletonFeet(s), s.Heading);
            var (_, right, left, _, _) = SkeletonKinds[s.Kind];
            _skeletonGear[right].Draw(shader, SkeletonGearPlaced(s, look.Model, false));
            if (left is not null) _skeletonGear[left].Draw(shader, SkeletonGearPlaced(s, look.Model, true));
        }
    }

    /// <summary>Over the skeletons struck: a small bar of what is left of them.</summary>
    private void DrawSkeletonBars(int width, int height, int s)
    {
        if (_duelFlash > 0f && _lastDefense is SwordDuel.Defense.Parried or SwordDuel.Defense.GuardBroken)
            _hud.TextCentered(_lastDefense == SwordDuel.Defense.Parried ? "PARATA" : "GUARDIA SPEZZATA", width / 2f, height * 0.65f, s,
                _lastDefense == SwordDuel.Defense.Parried ? new(0.6f, 1f, 0.9f, _duelFlash / 0.4f) : new(1f, 0.4f, 0.3f, _duelFlash / 0.4f));
        foreach (var skeleton in _skeletons.All)
        {
            if (!skeleton.Alive || skeleton.Health >= Skeletons.Health && !skeleton.Preparing && skeleton.Exposed <= 0f) continue;
            var clip = Vector4.Transform(new Vector4(skeleton.Position + new Vector3(0f, 1.75f, 0f), 1f), _viewProjection);
            if (clip.W < 0.1f || clip.W > 40f) continue;
            float barW = 30 * s, barH = 3 * s;
            float x = (clip.X / clip.W * 0.5f + 0.5f) * width - barW / 2f, y = (0.5f - clip.Y / clip.W * 0.5f) * height;
            _hud.Rect(x - s, y - s, barW + 2 * s, barH + 2 * s, new Vector4(0.08f, 0.05f, 0.14f, 0.7f));
            _hud.Rect(x, y, barW * skeleton.Health / Skeletons.Health, barH, new Vector4(0.95f, 0.85f, 0.7f, 0.95f));
            if (skeleton.Preparing)
            {
                var cue = skeleton.Heavy ? new Vector4(1f, 0.25f, 0.2f, 1f) : new Vector4(1f, 0.78f, 0.25f, 1f);
                _hud.Rect(x, y - 5 * s, barW * Math.Clamp(skeleton.AttackTime / skeleton.Preparation, 0f, 1f), 2 * s, cue);
                // A red cross distinguishes the heavy attack even without colour perception.
                if (skeleton.Heavy)
                {
                    _hud.Rect(x + barW / 2f - s, y - 14 * s, 2 * s, 7 * s, cue);
                    _hud.Rect(x + barW / 2f - 3 * s, y - 12 * s, 6 * s, 2 * s, cue);
                }
            }
            else if (skeleton.Exposed > 0f)
                _hud.Rect(x, y - 5 * s, barW * MathF.Min(1f, skeleton.Exposed / 1.3f), 2 * s, new(0.5f, 1f, 0.85f, 1f));
        }
    }

    private void DisposeSkeletons()
    {
        foreach (var look in _skeletonLooks.Values) look.Model.Dispose();
        foreach (var spare in _skeletonSpare.Values)
            foreach (var model in spare) model.Dispose();
        foreach (var gear in _skeletonGear.Values) gear.Dispose();
    }
}
