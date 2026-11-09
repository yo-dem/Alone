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
    private readonly SwordSwing _swordSwing = new();
    private bool _swordPressed;
    private float _swordHeading;
    private bool _guarding; // (the sword raised on guard)

    private void UpdateSword(float dt, bool playing)
    {
        bool held = _input.Mice.Any(m => m.IsButtonPressed(MouseButton.Left));
        bool pressed = _swordPressed;
        _swordPressed = false;
        bool enabled = playing && !_vitals.Dead && _carried.Held == Weapon.Sword && !Stowing
            && _shown == Chosen && _hands.EatProgress is null;
        // The right button guards (once a stroke is over): the left does nothing meanwhile.
        bool guard = _mouseCaptured && RightHeld && enabled;
        _guarding = guard && (_guarding || !_swordSwing.Active && !_swordSwing.Charging);
        _player.Guarding = _guarding;
        if (_guarding) { held = pressed = false; }
        bool wasActive = _swordSwing.Active;
        _swordSwing.Update(dt, held, pressed, enabled && !_guarding);
        if (!enabled && wasActive) _cat.CancelStrike();
        if (_swordSwing.Started)
        {
            var foe = _skeletons.AssistTarget(_player.Position)?.Position;
            _swordHeading = foe is { } target ? MathF.Atan2(target.Z - _player.Position.Z, target.X - _player.Position.X) : _player.Yaw;
            _cat.ReleasePose();
            _cat.StrikeSpeed = 1f;
            var blow = SwordBlows[(int)_swordSwing.Cut][0];
            _cat.Strike([blow with { Seconds = _swordSwing.Duration }], through: true, replace: true);
            _skeletons.PlayerSwings(_player.Position, _swordHeading);
        }
        if (!_swordSwing.Landed) return;
        bool hit = _skeletons.Strike(_player.Position, _swordHeading, SwordReach, _swordSwing.Damage, _swordSwing.Power);
        if (hit) { _swordSwing.ConfirmHit(); StrikeSparks(_skeletons.LastStruck!, _swordSwing.Power, _skeletons.LastBlocked); }
        if (!hit) _hands.Blow(HandsNow(playing), Weapon.Sword, _swordSwing.Duration / PickaxeSeconds);
    }
    // A blow of what else is held, landing on the nearest skeleton in reach. Each worth as much less as the swing is quick, as
    // against trees: through the eyes an axe swings in 0.3 s, a sword in 0.85, and would otherwise be the better weapon.
    private const float ToolReach = 2f;
    private bool ToolStrikesFoe()
    {
        if (_skeletons.Nearest(_player.Position, ToolReach) is not { } foe) return false;
        float heading = MathF.Atan2(foe.Position.Z - _player.Position.Z, foe.Position.X - _player.Position.X);
        if (!_skeletons.Strike(_player.Position, heading, ToolReach, Skeletons.Harm(_carried.HeldItem) / _cat.StrikeSpeed)) return false;
        StrikeSparks(_skeletons.LastStruck!, 0f, _skeletons.LastBlocked, _carried.Held is null ? ThingSparks : 1f);
        return true;
    }

    // The light of the strokes (20 October 2026, the user's wish): the blade leaves a trail of
    // light through the air and lights what is round it while it moves fast; a hit on a skeleton
    // throws sparks and a short warm flash. With the axe too, and through the eyes since 31 October 2026 ("in prima persona non vedo
    // gli effetti di luce della spada"): there what is held is drawn apart, over everything, so the trail is kept in the eye's frame,
    // turning with the view, and widened to the world's angle of view so that it lies on the blade drawn at the tools' own.
    private readonly Sparks _sparks = new();
    private SlashRenderer _slash = null!;
    private readonly List<(double At, Vector3 Root, Vector3 Tip, float Speed)> _bladePath = new();
    private readonly List<SlashRenderer.TrailPoint> _bladeTrail = new();
    private readonly List<Spark> _sparkList = new();
    private float _bladeGlow, _flashLeft;
    private Vector3 _flashAt;
    private const float BladeTrailSeconds = 0.14f;            // (how long a place of the blade stays lit behind it)
    private const float BladeRoot = 0.45f, BladeTip = 1.38f; // (along the sword model's blade, its own units)
    private const float AxeHead = 0.62f; // (of the axe's length, where its head starts)
    private const float ThingSparks = 0.35f; // (a piece of wood on bone: fewer sparks)
    private bool _bladeInEyes;
    private const float GlowFrom = 2f, GlowFull = 7f;    // (metres a second of the tip: slower, no trail)
    private const float FlashSeconds = 0.14f, FlashRadius = 5f, BladeLightRadius = 4f;
    private static readonly Vector3 BladeLight = new(0.55f, 0.75f, 1.25f), FlashLight = new(3.2f, 2f, 1f);

    /// <summary>Sparks and a flash where the sword met <paramref name="foe"/>: on its body, toward the player.</summary>
    private void StrikeSparks(Skeletons.Skeleton foe, float power, bool blocked = false, float share = 1f)
    {
        var toMe = new Vector3(_player.Position.X - foe.Position.X, 0f, _player.Position.Z - foe.Position.Z);
        toMe = toMe.LengthSquared() > 1e-4f ? Vector3.Normalize(toMe) : Vector3.UnitX;
        float height = _carried.Held == Weapon.Sword && _swordSwing.Cut == SwordCut.Overhead ? 1.05f : 0.8f;
        var at = foe.Position + toMe * 0.3f + new Vector3(0f, height + foe.Lift, 0f);
        // (On its guard: blade on blade, fewer sparks, a little higher.)
        if (blocked) at += new Vector3(0f, 0.15f, 0f);
        _sparks.Burst(at, toMe, (int)((22 + (int)(24f * power)) * (blocked ? 0.6f : 1f) * share), power);
        (_flashAt, _flashLeft) = (at, FlashSeconds * (1f + power));
    }

    /// <summary>
    /// Where the blade is this frame (drawn), into its trail; the trail's glow follows the tip's
    /// speed, so the fast pass of a stroke shines and its slow return hardly; and the lights of it.
    /// </summary>
    private void UpdateBlade(Vector3 feet, float dt, List<PointLight> lights)
    {
        _bladePath.RemoveAll(p => _time - p.At > BladeTrailSeconds);
        float speed = 0f;
        bool eyes = ThroughEyes;
        if (eyes != _bladeInEyes) { _bladePath.Clear(); _bladeInEyes = eyes; }
        var blade = HeldModel is { } held && (held == _sword && _swordSwing.Active || held == _axe && _cat.StrikeProgress >= 0f) ? held : null;
        Matrix4x4.Invert(_viewWorld, out var toEye);
        if (blade is not null)
        {
            var m = eyes ? HeldThroughEyes(blade) * toEye : HeldPlaced(feet);
            float along = blade == _axe ? blade.Bounds.Max.Y : 1f;
            Vector3 root = Vector3.Transform(new Vector3(0f, blade == _axe ? along * AxeHead : BladeRoot, 0f), m), tip = Vector3.Transform(new Vector3(0f, blade == _axe ? along : BladeTip, 0f), m);
            if (eyes)
            {
                float wider = MathF.Tan(ViewAngle / 2f) / MathF.Tan(FieldOfView / 2f);
                root *= new Vector3(wider, wider, 1f);
                tip *= new Vector3(wider, wider, 1f);
            }
            if (_bladePath.Count == 0 || _time > _bladePath[^1].At + 1e-4)
            {
                if (_bladePath.Count > 0) speed = Vector3.Distance(tip, _bladePath[^1].Tip) / (float)(_time - _bladePath[^1].At);
                _bladePath.Add((_time, root, tip, speed));
            }
        }
        else _bladePath.Clear();
        float glow = Math.Clamp((speed - GlowFrom) / (GlowFull - GlowFrom), 0f, 1f);
        _bladeGlow = MathF.Max(glow, _bladeGlow - dt * 6f);
        _bladeTrail.Clear();
        foreach (var (at, root, tip, s) in _bladePath)
        {
            float fade = 1f - (float)(_time - at) / BladeTrailSeconds;
            float bright = Math.Clamp((s - GlowFrom) / (GlowFull - GlowFrom), 0f, 1f);
            _bladeTrail.Add(new SlashRenderer.TrailPoint(eyes ? Vector3.Transform(root, _viewWorld) : root, eyes ? Vector3.Transform(tip, _viewWorld) : tip, fade * fade * bright));
        }
        _flashLeft = MathF.Max(0f, _flashLeft - dt);
        if (_flashLeft > 0f) lights.Insert(0, new PointLight(_flashAt, FlashLight * MathF.Min(1f, _flashLeft / FlashSeconds), FlashRadius));
        if (_bladeGlow > 0.02f && _bladePath.Count > 0)
            {
            var middle = (_bladePath[^1].Root + _bladePath[^1].Tip) * 0.5f;
            lights.Insert(0, new PointLight(eyes ? Vector3.Transform(middle, _viewWorld) : middle, BladeLight * _bladeGlow, BladeLightRadius));
        }
    }

    /// <summary>The trail of the blade and the sparks, into the HDR scene (after everything else).</summary>
    private void DrawSlash(Vector3 eye)
    {
        _sparks.Collect(_sparkList);
        _flames.Collect(_flameList);
        if (HeldTorch)
        {
            // (Those of the torch held, kept about it, from a list of their own.)
            _heldFlames.Collect(_heldFlameList);
            float size = TorchFireSize;
            var at = TorchFireAt();
            foreach (var f in _heldFlameList) _flameList.Add(f with { Position = at + f.Position * size, Size = f.Size * size });
        }
        _slash.Draw(_viewProjection, eye, _bladeTrail, _sparkList, _arrowStreaksNow, _flameList);
    }

    private static readonly string SkeletonFolder = Path.Combine(AppContext.BaseDirectory, "assets", "kaykit", "skeletons");
    // Each kind: its model, what it holds in the right hand and in the left (the axe turned round,
    // as the player's: blade ahead).
    private static readonly Dictionary<Skeletons.Kind, (string Model, string Right, string? Left, bool Turned)> SkeletonKinds = new()
    {
        [Skeletons.Kind.Minion] = ("Skeleton_Minion", "Skeleton_Axe", null, true),
        [Skeletons.Kind.Warrior] = ("Skeleton_Warrior", "Skeleton_Blade", "Skeleton_Shield_Large_A", false),
        [Skeletons.Kind.Rogue] = ("Skeleton_Rogue", "Skeleton_Blade", "Skeleton_Shield_Small_B", false),
        [Skeletons.Kind.Mage] = ("Skeleton_Mage", "Skeleton_Staff", null, false),
    };
    private readonly Dictionary<string, StaticModel> _skeletonGear = new();
    // The models not in use, by kind (one of each made at the start; more when a group needs them),
    // and the one each skeleton wears with what has been shown (its hits and death).
    private readonly Dictionary<Skeletons.Kind, Stack<SkinnedAnimalRenderer>> _skeletonSpare = new();
    private readonly Dictionary<Skeletons.Skeleton, (SkinnedAnimalRenderer Model, int Hits, int Attacks, int Blocks, Skeletons.State State)> _skeletonLooks = new();
    private const float SkeletonDrawn = 130f; // (metres: farther ones are not drawn; they rise up to 110 m away)
    // Each gives a faint, ghostly light round itself (the user could not find them in the dark:
    // "così, ma visibili"), and its eyes shine (SkinnedAnimalRenderer.Profile.Glow).
    private static readonly Vector3 SkeletonLight = new(0.7f, 1.4f, 0.95f);
    private const float SkeletonLightRadius = 9f, SkeletonLightHeight = 1.6f;
    // (Those come onto the paths far off in the view light up slowly: a light the size of a meadow coming on at once would show them.)
    private const float SkeletonLightIn = 3f;

    /// <summary>The lights of the skeletons still standing (the nearest first: those far off are lost among the lights' places).</summary>
    private void SkeletonLights(List<PointLight> into)
    {
        into.Clear();
        foreach (var s in _skeletons.All.OrderBy(s => Vector3.DistanceSquared(s.Position, _player.Position)))
            if (s.Alive && Vector3.Distance(s.Position, _player.Position) < SkeletonDrawn)
                into.Add(new PointLight(SkeletonFeet(s) + new Vector3(0f, SkeletonLightHeight, 0f),
                    (OnFire(s) ? BurningLight * (0.8f + 0.2f * MathF.Sin((float)_time * 17f + s.Position.X)) : SkeletonLight) * (1f - s.Sink) * (s.Path is null ? 1f : MathF.Min(1f, s.Age / SkeletonLightIn)), SkeletonLightRadius));
    }
    private const float SwordReach = 2.3f;   // (how far the sword reaches a skeleton from the character's feet)

    private void LoadSkeletons()
    {
        _slash = new SlashRenderer(_gl);
        foreach (var (kind, (model, right, left, _)) in SkeletonKinds)
        {
            foreach (var gear in new[] { right, left })
                if (gear is not null && !_skeletonGear.ContainsKey(gear))
                    _skeletonGear[gear] = new StaticModel(_gl, Path.Combine(SkeletonFolder, gear + ".gltf"));
            _skeletonSpare[kind] = new Stack<SkinnedAnimalRenderer>();
            _skeletonSpare[kind].Push(SkeletonModel(kind));
        }
    }

    // A skeleton's model, its steps kept to its speed (walking a path slowly its feet slid).
    private SkinnedAnimalRenderer SkeletonModel(Skeletons.Kind kind)
    {
        var model = new SkinnedAnimalRenderer(_gl, SkeletonFolder, SkinnedAnimalRenderer.Skeleton(SkeletonKinds[kind].Model)) { MatchWalk = true };
        if (TestSkeletons is not null) Console.WriteLine($"Scheletro {kind}: la camminata va a {model.WalkGroundSpeed:0.00} m/s ({model.WalkMeasure})");
        return model;
    }

    /// <summary>The skeletons of the world being built.</summary>
    private void BuildSkeletons()
    {
        foreach (var (skeleton, look) in _skeletonLooks) _skeletonSpare[skeleton.Kind].Push(look.Model);
        _skeletonLooks.Clear();
        _swordSwing.Reset(); _swordPressed = false;
        _sparks.Clear(); _flames.Clear(); _bladePath.Clear(); _flashLeft = 0f; _arrows.Clear();
        _skeletons = new Skeletons(_terrainField, _ground, _treeField, _save.Seed) { Architecture = _scene.Architecture, Paths = _scene.Antiquities };
        BuildGate();
        if (LogHud) _skeletons.Risen = (home, count) => Console.WriteLine(
            $"Scheletri: {count} arrivano sul sentiero a {home.X:0} {home.Y:0}, a {Vector2.Distance(home, new Vector2(_player.Position.X, _player.Position.Z)):0} m");
    }

    // The torches lit burn. With the torch in the hand the left button held pushes it forward, toward the torch looked at (2 November 2026:
    // "la mia mano deve spingere la torcia verso l'innesco, una animazione semplice, che resta in posa finché tengo il pulsante premuto"),
    // and once it is out (TorchReachLights) lights that torch; the right button puts one out, whatever is in the hand (OnMouseDown).
    private const float TorchFlames = 250f, TorchRate = 26f, TorchFlame = 0.26f, TorchRise = 0.4f;
    private const float HearthRate = 70f, HearthFlame = 0.3f, HearthRise = 0.45f, HearthFlameHigh = 0.12f, HearthFlameWide = 0.24f;
    private const float TorchReachRate = 9f, TorchReachLights = 0.85f;
    private float _torchReach; // (0 at rest, 1 pushed out)
    private void ReachWithTorch(float dt)
    {
        bool pushing = HeldTorch && _shown == Chosen && !Dying && _mouseCaptured && _input.Mice.Any(m => m.IsButtonPressed(MouseButton.Left));
        _torchReach = float.Lerp(_torchReach, pushing ? 1f : 0f, 1f - MathF.Exp(-TorchReachRate * dt));
        if (!pushing || _torchReach < TorchReachLights) return;
        var hands = HandsNow(playing: true);
        foreach (var b in _scene.Buildings)
            if (b.SetTorch(_player.Position, hands.Eye, hands.Look, true) is { } torch)
            {
                _dirty = true;
                _sparks.Burst(torch.Head, hands.Eye - torch.Head, 18, 0.3f);
                return;
            }
    }
    private static readonly bool TestTorches = Environment.GetEnvironmentVariable("ALONE_TORCHES") == "lit", TestTorch = Environment.GetEnvironmentVariable("ALONE_HAND_TORCH") == "1"; // (test views: all lit; the fire steel in the hand)
    private void UpdateTorches(float dt)
    {
        ReachWithTorch(dt);
        _heldFlames.Update(dt);
        if (HeldTorch) _heldFlames.Wrap(Vector3.Zero, 0.08f, 0.05f, (int)(TorchRate * dt + Random.Shared.NextSingle()), TorchFlame, TorchRise);
        else _heldFlames.Clear();
        if (TestTorch && _carried.HeldItem != Item.Torch)
        {
            _carried.Things.Load([new Slot(Item.Bow, 1), default, default, default, new Slot(Item.Torch, 1)]);
            _carried.Hold(Belongings.HandPlace);
        }
        var eye = EyesAt;
        foreach (var b in _scene.Buildings)
        {
            foreach (var t in b.Torches)
            {
                float away = Vector3.Distance(t.Head, eye);
                if (TestTorches) t.Lit = true;
                if (!t.Lit || away >= TorchFlames) continue;
                // (A hearth's fire: a bed of tongues over the logs, wider and taller than a torch's.)
                if (t.Flue is not null) _flames.Wrap(t.Head, HearthFlameHigh, HearthFlameWide, (int)(HearthRate * dt + Random.Shared.NextSingle()), HearthFlame, HearthRise);
                else _flames.Wrap(t.Head + new Vector3(0f, 0.05f, 0f), 0.08f, 0.05f, (int)(TorchRate * dt + Random.Shared.NextSingle()), TorchFlame, TorchRise);
            }
        }
    }

    /// <summary>A step of the night's skeletons: they move, hurt on contact, and their models follow.</summary>
    private void UpdateSkeletons(float dt)
    {
        _sparks.Update(dt, _ground);
        bool here = IntroOver && !_vitals.Dead && !_player.Flying;
        (_skeletons.Guarding, _skeletons.GuardFacing, _skeletons.PlayerFacing) = (_guarding, _catHeading, _catHeading);
        // (Where the view looks: none rises or goes there.)
        _skeletons.ViewFacing = MathF.Atan2(_player.LookDirection.Z, _player.LookDirection.X);
        int parried = _skeletons.Parries;
        // (The lights no skeleton rises by: the lantern in the hand; the arrows no longer glow.)
        _skeletons.Lights.Clear();
        if (LanternGlows) _skeletons.Lights.Add((new(_player.Position.X, _player.Position.Z), LanternRadius));
        if (TestSkeletons is "1" or "2" && !_testSkeletonsPlaced && IntroOver) PlaceTestSkeletons();
        float damage = _skeletons.Update(_player.Position, here, _dayCycle.Dark, dt);
        if (_skeletons.Parries != parried && _skeletons.LastParried is { } striker)
        {
            // The blades meet: a few sparks between them and a flash.
            var toMe = new Vector3(_player.Position.X - striker.Position.X, 0f, _player.Position.Z - striker.Position.Z);
            toMe = toMe.LengthSquared() > 1e-4f ? Vector3.Normalize(toMe) : Vector3.UnitX;
            var at = _player.Position - toMe * 0.45f + new Vector3(0f, 0.95f, 0f);
            _sparks.Burst(at, -toMe, 14, 0.3f);
            (_flashAt, _flashLeft) = (at, FlashSeconds);
        }
        if (_skeletons.PlayerShove != Vector2.Zero)
        {
            _player.Shove(_skeletons.PlayerShove, _skeletons.PlayerShove.Length());
            // (Struck off guard and not striking, the body takes the blow.)
            if (damage > 0f && !_guarding && !_swordSwing.Active && !ThroughEyes)
                _cat.Strike([new("Hit_A", 0f, 0.5f, 0.4f)], through: true, replace: true);
        }
        if (damage > 0f)
        {
            _vitals.Damage(damage);
            _dirty = true;
            if (_vitals.Dead) Die();
        }
        _skeletons.ResolveCollision(ref _player.Position, Player.BodyRadius);
        // Burnt out by the sun: a puff of earth and bones where it stood.
        foreach (var at in _skeletons.Crumbled)
        {
            var burnt = Vector3.Lerp(BoneColor, CharredColor, 0.55f);
            _debris.Burst(at, 1.6f, 0.35f, 60, burnt, CharredColor);
            _debris.Burst(at, 0.5f, 0.5f, 40, EarthColor, EarthColor * 0.7f);
            for (int i = 0; i < 6; i++)
                _debris.Dust(at + new Vector3(0f, 0.25f + 0.28f * i, 0f), Vector3.UnitY, 1.2f, 30, i % 2 == 0 ? EarthColor : burnt, scale: 3f);
        }
        // Those on fire are wrapped in flames, a few embers flying off them.
        _flames.Update(dt);
        _emberWait -= dt;
        bool embers = _emberWait <= 0f;
        if (embers) _emberWait = 0.15f;
        foreach (var s in _skeletons.All)
        {
            if (!OnFire(s) || Vector3.DistanceSquared(s.Position, _player.Position) > SkeletonDrawn * SkeletonDrawn) continue;
            var feet = SkeletonFeet(s);
            _flames.Wrap(feet, FlameHeight, FlameRadius, (int)(FlameRate * dt + Random.Shared.NextSingle()), FlameSize);
            if (embers) _sparks.Burst(feet + new Vector3(0f, 0.6f + 0.7f * Random.Shared.NextSingle(), 0f), Vector3.UnitY, 2, 0f);
        }
        UpdateTorches(dt);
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
                    : SkeletonModel(s.Kind);
                // (Only those summoned rise from the ground; those of the paths are found already walking.)
                if (s.State == Skeletons.State.Rising) model.Play("Spawn_Ground");
                else model.ReleasePose();
                model.CancelStrike();
                look = (model, 0, 0, 0, s.State);
            }
            bool attack = s.Attacks != look.Attacks && s.State == Skeletons.State.Attacking;
            if (attack)
            {
                look.Model.CancelStrike(); look.Model.ReleasePose();
                look.Model.StrikeSpeed = 1f;
                look.Model.Strike(SwordBlows[0], through: true, replace: true);
            }
            bool prone = s.State is Skeletons.State.KnockedDown or Skeletons.State.GettingUp or Skeletons.State.Dying;
            if (prone) look.Model.PoseAt("Death_A", s.FallPose);
            else
            {
                if (look.State is Skeletons.State.KnockedDown or Skeletons.State.GettingUp) look.Model.ReleasePose();
                if (s.Hits != look.Hits) { look.Model.CancelStrike(); look.Model.Play(s.Hits % 2 == 0 ? "Hit_B" : "Hit_A"); }
                // Their guard (the shield, or the empty left hand, raised: the pack's block), its blows
                // taken; the hop of a dodge.
                if (s.State == Skeletons.State.Guarding)
                {
                    if (look.State != Skeletons.State.Guarding) look.Model.Play("Melee_Block");
                    else if (s.Blocks != look.Blocks) look.Model.Play("Melee_Block_Hit");
                    else if (!look.Model.Playing) look.Model.Play("Melee_Blocking", hold: true);
                }
                else if (look.State == Skeletons.State.Guarding) look.Model.ReleasePose();
                if (s.State == Skeletons.State.Dodging && look.State != Skeletons.State.Dodging) look.Model.Play("Jump_Start");
            }
            if (s.State != Skeletons.State.Attacking) look.Model.CancelStrike();
            _skeletonLooks[s] = (look.Model, s.Hits, s.Attacks, s.Blocks, s.State);
            look.Model.Update(attack ? 0f : dt, s.Speed, true, false, 0f, Player.JumpSpeed, -1f, -1f, -1f);
            // (Their prints too, where their feet come down; not sinking or falling.)
            LeavePrints(-1000 - s.Serial, look.Model, SkeletonFeet(s), s.Heading, SkeletonPrint, s.Speed > 0.3f && s.Sink <= 0f && s.Lift <= 0.01f);
        }
        UpdateGate(dt);
    }

    // Test views (ALONE_SKELETONS), once the opening is over: 1, four standing 9.5 m ahead, facing
    // the view, the sun's burn at four stages; 2, a pack of four walking the path nearest 14 m ahead.
    private static readonly string? TestSkeletons = Environment.GetEnvironmentVariable("ALONE_SKELETONS");
    private bool _testSkeletonsPlaced;

    private void PlaceTestSkeletons()
    {
        _testSkeletonsPlaced = true;
        var look = Vector2.Normalize(new Vector2(_player.LookDirection.X, _player.LookDirection.Z));
        var feet = new Vector2(_player.Position.X, _player.Position.Z);
        if (TestSkeletons == "2")
        {
            if (!_skeletons.OnPath(feet + look * 14f, feet, 4)) Console.WriteLine("Scheletri di prova: nessun sentiero vicino");
            return;
        }
        for (int i = 0; i < 4; i++)
        {
            var at = feet + look * 9.5f + new Vector2(-look.Y, look.X) * ((i - 1.5f) * 1.9f);
            var s = _skeletons.Summon((Skeletons.Kind)i, new Vector3(at.X, _terrainField.Height(at.X, at.Y), at.Y), at);
            (s.State, s.Aware, s.Heading) = (Skeletons.State.Burning, false, MathF.Atan2(feet.Y - at.Y, feet.X - at.X));
            s.Burn = 0.15f + 0.27f * i;
            s.Health = Skeletons.Health * (1f - s.Burn);
        }
    }

    // Where a skeleton is drawn: its feet, sunk into the ground as it vanishes; trembling, charred, before it bursts.
    private Vector3 SkeletonFeet(Skeletons.Skeleton s)
    {
        var feet = s.Position + new Vector3(0f, s.Lift - Skeletons.SinkDepth * s.Sink, 0f);
        if (s.State != Skeletons.State.Burnt) return feet;
        float shake = 0.035f * MathF.Min(1f, s.StateTime / Skeletons.CharSeconds);
        return feet + new Vector3(MathF.Sin((float)_time * 47f), 0f, MathF.Cos((float)_time * 41f)) * shake;
    }

    // On fire (23 October 2026, the user's wish after the glowing and charring colours were rejected:
    // "avvolgerli tra fiamme, e poi scurirli ma mantenendo sempre la leggibilità"): flames all over
    // (FlameRate tongues a second, FlameSize tall, round the body up to FlameHeight), and the bones
    // darken with the burn (Charred, the object shader's uCharred) to a quarter of their light at most,
    // the eyes still shining.
    private static bool OnFire(Skeletons.Skeleton s) => s.State is Skeletons.State.Burning or Skeletons.State.Burnt;
    private static float Charred(float burn) => Smooth(0.05f, 1f, burn);
    private static float Smooth(float a, float b, float x) { float t = Math.Clamp((x - a) / (b - a), 0f, 1f); return t * t * (3f - 2f * t); }
    private readonly Flames _flames = new();
    private readonly List<Flame> _flameList = new(), _heldFlameList = new();
    private readonly Flames _heldFlames = new();
    private const float FlameRate = 180f, FlameSize = 0.5f, FlameHeight = 1.15f, FlameRadius = 0.28f;
    private float _emberWait;
    private static readonly Vector3 BoneColor = new(0.82f, 0.78f, 0.68f), CharredColor = new(0.12f, 0.1f, 0.09f), EarthColor = new(0.36f, 0.27f, 0.18f);
    // (The light of one on fire turns from the ghostly green to the fire's, flickering. At 2.4 it
    // yellowed the path round it by day.)
    private static readonly Vector3 BurningLight = new(1.2f, 0.55f, 0.16f);

    private Matrix4x4 SkeletonGearPlaced(Skeletons.Skeleton s, SkinnedAnimalRenderer model, bool left) =>
        (!left && SkeletonKinds[s.Kind].Turned ? Matrix4x4.CreateRotationY(MathF.PI) : Matrix4x4.Identity) * model.Bone(left ? "handslot.l" : "handslot.r", SkeletonFeet(s), s.Heading);

    /// <summary>The skeletons and their weapons, with the object shader (or a shadow one) bound; those within <paramref name="reach"/> of <paramref name="near"/>.</summary>
    private void DrawSkeletons(Shader shader, Vector3 near, float reach)
    {
        foreach (var (s, look) in _skeletonLooks)
        {
            if (Vector3.DistanceSquared(s.Position, near) > reach * reach) continue;
            // (Glowing and charring in the sun, its weapons with it.)
            shader.Set("uCharred", Charred(s.Burn));
            look.Model.Draw(shader, SkeletonFeet(s), s.Heading);
            var (_, right, left, _) = SkeletonKinds[s.Kind];
            _skeletonGear[right].Draw(shader, SkeletonGearPlaced(s, look.Model, false));
            if (left is not null) _skeletonGear[left].Draw(shader, SkeletonGearPlaced(s, look.Model, true));
        }
        shader.Set("uCharred", 0f);
        DrawGate(shader, near, reach);
    }

    /// <summary>Over the skeletons struck: a small bar of what is left of them.</summary>
    private void DrawSkeletonBars(int width, int height, int s)
    {
        foreach (var skeleton in _skeletons.All)
        {
            if (!skeleton.Alive || skeleton.Health >= Skeletons.Health) continue;
            var clip = Vector4.Transform(new Vector4(SkeletonFeet(skeleton) + new Vector3(0f, 1.75f, 0f), 1f), _viewProjection);
            if (clip.W < 0.1f || clip.W > 40f) continue;
            float barW = 30 * s, barH = 3 * s;
            float x = (clip.X / clip.W * 0.5f + 0.5f) * width - barW / 2f, y = (0.5f - clip.Y / clip.W * 0.5f) * height;
            _hud.Rect(x - s, y - s, barW + 2 * s, barH + 2 * s, new Vector4(0.08f, 0.05f, 0.14f, 0.7f));
            // (Burning, the bar turns the fire's colour.)
            var fill = Vector4.Lerp(new Vector4(0.95f, 0.85f, 0.7f, 0.95f), new Vector4(1f, 0.45f, 0.12f, 0.95f), Smooth(0f, 0.15f, skeleton.Burn));
            _hud.Rect(x, y, barW * skeleton.Health / Skeletons.Health, barH, fill);
        }
    }

    // La Torre's two skeletons at its door (World/Gatekeepers: the password, said the right way round), their models and
    // their words over their heads, each in its colour (as the adventure games of old: no balloon), coming a letter at a time.
    private Gatekeepers? _gate;
    private readonly SkinnedAnimalRenderer?[] _gateLooks = new SkinnedAnimalRenderer?[2];
    private static readonly Vector4[] GateColors = [new(1f, 0.86f, 0.5f, 1f), new(0.78f, 0.66f, 1f, 1f)];
    private const float GateLetters = 32f, GateWordsHeight = 1.95f; // (letters a second; metres over the feet)
    private const int GateLineLetters = 30;
    private static readonly string? TestGate = Environment.GetEnvironmentVariable("ALONE_GATE");
    private bool _testGateSet;

    private void BuildGate()
    {
        _gate = _scene.Tower is { } t
            ? new Gatekeepers(t.DoorMiddle, new Vector2(t.DoorMiddle.X - t.Middle.X, t.DoorMiddle.Z - t.Middle.Z), _ground, open: false)
            : null;
        for (int i = 0; i < _gateLooks.Length && _gate is not null; i++)
        {
            _gateLooks[i] ??= SkeletonModel(_gate.Keepers[i].Kind);
            _gateLooks[i]!.ReleasePose();
        }
    }

    private void UpdateGate(float dt)
    {
        if (_gate is not { } gate) return;
        if (TestGate is not null && !_testGateSet && IntroOver) PlaceTestGate(gate);
        gate.Update(dt, _player.Position);
        _scene.Tower!.Doors[0].Locked = !gate.Open;
        gate.Push(ref _player.Position, Player.BodyRadius);
        for (int i = 0; i < _gateLooks.Length; i++)
            _gateLooks[i]?.Update(dt, gate.Keepers[i].Speed, true, false, 0f, Player.JumpSpeed, -1f, -1f, -1f);
    }

    // Test view (ALONE_GATE), once the opening is over: 4.5 m out of La Torre's door looking at the warden, who is spoken to
    // (1); the same with the mage heard, so the password is among the answers (2); the password said long ago (open).
    private void PlaceTestGate(Gatekeepers gate)
    {
        _testGateSet = true;
        if (TestGate == "open") { gate.OpenAtOnce(); return; }
        var door = _scene.Tower!.DoorMiddle;
        var outward = Vector2.Normalize(new Vector2(door.X - _scene.Tower.Middle.X, door.Z - _scene.Tower.Middle.Z));
        var at = new Vector2(door.X, door.Z) + outward * 4.5f;
        _player.Position = new Vector3(at.X, _ground.Height(at.X, at.Y, door.Y + 1f), at.Y);
        var warden = gate.Keepers[Gatekeepers.Warden].Position;
        _player.Yaw = MathF.Atan2(warden.Z - at.Y, warden.X - at.X);
        _player.Pitch = 0f;
        var hands = HandsNow(playing: true);
        var chest = gate.Keepers[TestGate == "2" ? Gatekeepers.Mage : Gatekeepers.Warden].Position + new Vector3(0f, 1f, 0f);
        gate.Talk(_player.Position, hands.Eye, Vector3.Normalize(chest - hands.Eye));
        if (TestGate == "2")
        {
            while (gate.Saying is not null) gate.Talk(_player.Position, hands.Eye, hands.Look);
            gate.Talk(_player.Position, hands.Eye, Vector3.Normalize(gate.Keepers[Gatekeepers.Warden].Position + new Vector3(0f, 1f, 0f) - hands.Eye));
            while (gate.Saying is not null) gate.Talk(_player.Position, hands.Eye, hands.Look);
        }
    }

    private void DrawGate(Shader shader, Vector3 near, float reach)
    {
        if (_gate is not { } gate) return;
        for (int i = 0; i < _gateLooks.Length; i++)
        {
            var k = gate.Keepers[i];
            if (_gateLooks[i] is not { } model || Vector3.DistanceSquared(k.Position, near) > reach * reach) continue;
            model.Draw(shader, k.Position, k.Heading);
            var (_, right, left, turned) = SkeletonKinds[k.Kind];
            _skeletonGear[right].Draw(shader, (turned ? Matrix4x4.CreateRotationY(MathF.PI) : Matrix4x4.Identity) * model.Bone("handslot.r", k.Position, k.Heading));
            if (left is not null) _skeletonGear[left].Draw(shader, model.Bone("handslot.l", k.Position, k.Heading));
        }
    }

    /// <summary>The line being said, over the head of who says it (kept on the screen's edge if it is out of the view); the answers at the bottom.</summary>
    private void DrawGateWords(int width, int height, int s)
    {
        if (_gate is not { } gate || _menu.Open) return;
        if (gate.Saying is { } line)
        {
            var k = gate.Keepers[line.Speaker];
            var clip = Vector4.Transform(new Vector4(k.Position + new Vector3(0f, GateWordsHeight, 0f), 1f), _viewProjection);
            float x = width / 2f, y = height * 0.3f;
            if (clip.W > 0.1f) (x, y) = ((clip.X / clip.W * 0.5f + 0.5f) * width, (0.5f - clip.Y / clip.W * 0.5f) * height);
            int shown = Math.Min(line.Text.Length, (int)(gate.SaidFor * GateLetters));
            var rows = Wrapped(line.Text, GateLineLetters);
            float rowHeight = 10 * s, top = y - rows.Count * rowHeight;
            float widest = rows.Max(r => Hud.TextWidth(r, s));
            x = Math.Clamp(x, widest / 2f + 8 * s, width - widest / 2f - 8 * s);
            top = Math.Clamp(top, 8 * s, height - rows.Count * rowHeight - 60 * s);
            int left = shown;
            foreach (var row in rows)
            {
                // (Each row laid out whole, so the letters do not slide as they come.)
                string part = row[..Math.Clamp(left, 0, row.Length)];
                left -= row.Length + 1;
                _hud.Text(part, x - Hud.TextWidth(row, s) / 2f, top, s, GateColors[line.Speaker]);
                top += rowHeight;
            }
        }
        var choices = gate.Choices;
        if (choices.Count == 0) return;
        float rowsTop = height - (choices.Count + 1) * 11 * s - 20 * s;
        float wide = choices.Max(c => Hud.TextWidth("1  " + c, s));
        for (int i = 0; i < choices.Count; i++)
        {
            float at = width / 2f - wide / 2f;
            _hud.Text($"{i + 1}", at, rowsTop + i * 11 * s, s, new Vector4(1f, 0.55f, 0.85f, 1f));
            _hud.Text(choices[i], at + Hud.TextWidth("1  ", s), rowsTop + i * 11 * s, s, new Vector4(1f, 0.97f, 1f, 0.95f));
        }
    }

    private static List<string> Wrapped(string text, int most)
    {
        var rows = new List<string>();
        var row = "";
        foreach (var word in text.Split(' '))
        {
            if (row.Length > 0 && row.Length + 1 + word.Length > most) { rows.Add(row); row = word; }
            else row = row.Length == 0 ? word : row + " " + word;
        }
        rows.Add(row);
        return rows;
    }

    private void DisposeSkeletons()
    {
        foreach (var look in _gateLooks) look?.Dispose();
        _slash.Dispose();
        foreach (var look in _skeletonLooks.Values) look.Model.Dispose();
        foreach (var spare in _skeletonSpare.Values)
            foreach (var model in spare) model.Dispose();
        foreach (var gear in _skeletonGear.Values) gear.Dispose();
    }
}
