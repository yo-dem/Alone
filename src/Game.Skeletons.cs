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
    private static readonly bool CombatCheck = Environment.GetEnvironmentVariable("ALONE_COMBAT_CHECK") is "1" or "preview";
    private static readonly bool CombatStart = CombatCheck || Environment.GetEnvironmentVariable("ALONE_COMBAT_START") == "1";
    private static readonly bool CombatPreview = Environment.GetEnvironmentVariable("ALONE_COMBAT_CHECK") == "preview";
    private bool _combatPlaced, _combatPreviewDone;
    private double _combatCheckStart = -1d;
    private int _combatCheckPulse = -1;

    private void UpdateSword(float dt, bool playing)
    {
        bool held = _input.Mice.Any(m => m.IsButtonPressed(MouseButton.Left)) || _time > AutoStrikeAt;
        bool pressed = _swordPressed;
        _swordPressed = false;
        bool enabled = playing && !_vitals.Dead && _carried.Held == Weapon.Sword && !Stowing
            && _shown == Chosen && _hands.EatProgress is null;
        if (CombatCheck && !_combatPreviewDone && IntroOver)
        {
            if (_combatCheckStart < 0d)
            {
                _combatCheckStart = _time; _skeletons.Clear(); _skeletons.Rising = false;
                var way = new Vector2(MathF.Cos(_player.Yaw), MathF.Sin(_player.Yaw));
                var at = new Vector2(_player.Position.X, _player.Position.Z) + way * 1.7f;
                var enemy = _skeletons.Summon(Skeletons.Kind.Warrior, new(at.X, _terrainField.Height(at.X, at.Y), at.Y), at);
                enemy.Heading = _player.Yaw + MathF.PI;
            }
            float t = (float)(_time - _combatCheckStart) - 2f;
            // Native host path: quick taps that restart the stroke, then a long hold, then separated clicks through the eyes.
            int pulse = t is >= 0f and < 3f ? (int)(t / 0.3f) : t >= 9f ? (int)((t - 9f) / 2.5f) + 1000 : -1;
            pressed = pulse >= 0 && pulse != _combatCheckPulse;
            _combatCheckPulse = pulse;
            held = t is >= 4f and < 5.25f;
            _eyesChosen = t is >= 10f and < 12f;
            enabled = !_vitals.Dead && _carried.Held == Weapon.Sword;
            if (CombatPreview && t >= 14f)
            {
                _combatPreviewDone = true; _combatPlaced = false;
                _skeletons.Clear(); _skeletons.Rising = true; _vitals.Reset(); Respawn();
                _eyesChosen = false; _firstView = 0f;
                pressed = held = enabled = false;
                Console.WriteLine("COMBAT preview complete; manual play, full health and three fresh skeletons");
            }
        }
        bool wasActive = _swordSwing.Active;
        _swordSwing.Update(dt, held, pressed, enabled);
        if (!enabled && wasActive) _cat.CancelStrike();
        if (_swordSwing.Started)
        {
            var foe = SkeletonsOn ? _skeletons.AssistTarget(_player.Position)?.Position : null;
            _swordHeading = foe is { } target ? MathF.Atan2(target.Z - _player.Position.Z, target.X - _player.Position.X) : _player.Yaw;
            _cat.ReleasePose();
            _cat.StrikeSpeed = 1f;
            var blow = SwordBlows[(int)_swordSwing.Cut][0];
            _cat.Strike([blow with { Seconds = _swordSwing.Duration }], through: true, replace: true);
            if (CombatStart) Console.WriteLine($"COMBAT t={_time:0.000} start cut={_swordSwing.Cut} power={_swordSwing.Power:0.00} rate={_swordSwing.Rate:0.00} seconds={_swordSwing.Duration:0.00} eyes={ThroughEyes} yaw={_player.Yaw:0.00}");
        }
        if (!_swordSwing.Landed) return;
        bool hit = SkeletonsOn && _skeletons.Strike(_player.Position, _swordHeading, SwordReach, _swordSwing.Damage, _swordSwing.Power);
        if (hit) _swordSwing.ConfirmHit();
        if (!hit) _hands.Blow(HandsNow(playing), Weapon.Sword, _swordSwing.Duration / PickaxeSeconds);
        if (CombatStart) Console.WriteLine($"COMBAT t={_time:0.000} impact hit={hit} pose={_cat.StrikeProgress:0.000} clock={_swordSwing.Progress:0.000}");
    }
    private static readonly string SkeletonFolder = Path.Combine(AppContext.BaseDirectory, "assets", "kaykit", "skeletons");
    private static readonly bool SkeletonsOn = Environment.GetEnvironmentVariable("ALONE_SKELETONS") != "0";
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
    private readonly Dictionary<Skeletons.Skeleton, (SkinnedAnimalRenderer Model, int Hits, int Attacks, Skeletons.State State)> _skeletonLooks = new();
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
        foreach (var (kind, (model, right, left, _)) in SkeletonKinds)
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
        _swordSwing.Reset(); _swordPressed = false; _combatPlaced = _combatPreviewDone = false;
        _combatCheckStart = -1d; _combatCheckPulse = -1;
        _skeletons = new Skeletons(_terrainField, _ground, _treeField, _save.Seed) { Architecture = _scene.Architecture };
        if (LogHud) _skeletons.Risen = (home, count) => Console.WriteLine(
            $"Scheletri: {count} sorgono nel bosco a {home.X:0} {home.Y:0}, a {Vector2.Distance(home, new Vector2(_player.Position.X, _player.Position.Z)):0} m");
    }

    /// <summary>A step of the night's skeletons: they move, hurt on contact, and their models follow.</summary>
    private void UpdateSkeletons(float dt)
    {
        if (!SkeletonsOn) return;
        if (CombatStart && (!CombatCheck || _combatPreviewDone) && !_combatPlaced && IntroOver)
        {
            _combatPlaced = true;
            for (int i = 0; i < 3; i++)
            {
                float a = _player.Yaw + (i - 1) * 0.7f, distance = i == 1 ? 3f : 6f;
                var at = new Vector2(_player.Position.X + MathF.Cos(a) * distance, _player.Position.Z + MathF.Sin(a) * distance);
                _skeletons.Summon(i == 0 ? Skeletons.Kind.Rogue : Skeletons.Kind.Warrior,
                    new(at.X, _ground.Height(at.X, at.Y, _player.Position.Y + 0.6f), at.Y), at).Heading = _player.Yaw + MathF.PI;
            }
        }
        // (Debug, ALONE_SKELETON=still: they do not see the player, to be looked at.)
        bool here = IntroOver && !_vitals.Dead && !_player.Flying && Environment.GetEnvironmentVariable("ALONE_SKELETON") != "still";
        float damage = _skeletons.Update(_player.Position, here, _dayCycle.Dark, dt);
        if (damage > 0f)
        {
            _vitals.Damage(damage);
            if (CombatStart) Console.WriteLine($"COMBAT t={_time:0.000} touch damage={damage:0} health={_vitals.Health:0}");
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
                model.CancelStrike();
                look = (model, 0, 0, Skeletons.State.Rising);
            }
            bool attack = s.Attacks != look.Attacks && s.State == Skeletons.State.Attacking;
            if (attack)
            {
                look.Model.CancelStrike(); look.Model.ReleasePose();
                look.Model.StrikeSpeed = 1f;
                look.Model.Strike(SwordBlows[0], through: true, replace: true);
                if (CombatStart) Console.WriteLine($"COMBAT t={_time:0.000} enemy-swing seconds={SwordSwing.Seconds:0.00}");
            }
            bool prone = s.State is Skeletons.State.KnockedDown or Skeletons.State.GettingUp or Skeletons.State.Dying;
            if (prone) look.Model.PoseAt("Death_A", s.FallPose);
            else
            {
                if (look.State is Skeletons.State.KnockedDown or Skeletons.State.GettingUp) look.Model.ReleasePose();
                if (s.Hits != look.Hits) { look.Model.CancelStrike(); look.Model.Play(s.Hits % 2 == 0 ? "Hit_B" : "Hit_A"); }
            }
            if (s.State != Skeletons.State.Attacking) look.Model.CancelStrike();
            if (CombatStart && s.State != look.State && s.State is Skeletons.State.KnockedDown or Skeletons.State.GettingUp)
                Console.WriteLine($"COMBAT t={_time:0.000} enemy={s.State}");
            _skeletonLooks[s] = (look.Model, s.Hits, s.Attacks, s.State);
            look.Model.Update(attack ? 0f : dt, s.Speed, true, false, 0f, Player.JumpSpeed, -1f, -1f, -1f);
        }
    }

    // Where a skeleton is drawn: its feet, sunk into the ground as it vanishes.
    private static Vector3 SkeletonFeet(Skeletons.Skeleton s) => s.Position + new Vector3(0f, s.Lift - 1.6f * s.Sink, 0f);

    private Matrix4x4 SkeletonGearPlaced(Skeletons.Skeleton s, SkinnedAnimalRenderer model, bool left) =>
        (!left && SkeletonKinds[s.Kind].Turned ? Matrix4x4.CreateRotationY(MathF.PI) : Matrix4x4.Identity) * model.Bone(left ? "handslot.l" : "handslot.r", SkeletonFeet(s), s.Heading);

    /// <summary>The skeletons and their weapons, with the object shader (or a shadow one) bound; those within <paramref name="reach"/> of <paramref name="near"/>.</summary>
    private void DrawSkeletons(Shader shader, Vector3 near, float reach)
    {
        foreach (var (s, look) in _skeletonLooks)
        {
            if (Vector3.DistanceSquared(s.Position, near) > reach * reach) continue;
            look.Model.Draw(shader, SkeletonFeet(s), s.Heading);
            var (_, right, left, _) = SkeletonKinds[s.Kind];
            _skeletonGear[right].Draw(shader, SkeletonGearPlaced(s, look.Model, false));
            if (left is not null) _skeletonGear[left].Draw(shader, SkeletonGearPlaced(s, look.Model, true));
        }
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
            _hud.Rect(x, y, barW * skeleton.Health / Skeletons.Health, barH, new Vector4(0.95f, 0.85f, 0.7f, 0.95f));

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
