using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using Shader = Alone.Rendering.Shader;

namespace Alone;

public sealed partial class Game
{
    /// <summary>The air's temperature out of doors (Climate), in degrees: following what the hour and the weather say at Climate.AirPerSecond (7 November 2026, "progressivamente").</summary>
    private float Outdoors => float.IsNaN(_outdoors) ? OutdoorsNow : _outdoors;
    private float OutdoorsNow => Climate.Outside(_dayCycle.TimeOfDay, _dayCycle.Elapsed / DayCycle.DayLength, _weather.Rain, _weather.Storm, _weather.Snow);
    private float _outdoors = float.NaN;
    private float _burnWait; // (seconds to the fire's next bite, while the fire is touched)
    /// <summary>The air about the player: a room's (Climate.Indoors) in a building, else out of doors.</summary>
    private float Temperature => _scene.Buildings.FirstOrDefault(b => b.Indoors(_player.Position)) is { } room ? Climate.Indoors(Outdoors, room.Chill, room.FireAway(_player.Position)) : Outdoors;

    // How hard the air is hurting the player, 0..1, eased in and out (the red vignette, DrawHud): full at SufferFull health a second.
    private float _suffering;
    private const float SufferFull = 0.3f, SufferEase = 1.5f;

    /// <summary>
    /// The damage flash fades; a hard landing hurts. Debug flight has no fall damage.
    /// </summary>
    private void UpdateVitals(float dt)
    {
        float now = OutdoorsNow;
        _outdoors = float.IsNaN(_outdoors) ? now : _outdoors + Math.Clamp(now - _outdoors, -Climate.AirPerSecond * dt, Climate.AirPerSecond * dt);
        if (!IntroOver) return;
        _vitals.Update(dt);
        // The body's temperature (Vitals.BodyHeat): cold air pulls it down, hot air or running in the day's warmth up, as hard as the air is far from comfort (Climate.Pull).
        float air = Temperature;
        bool still = Dying || Sleeping || _player.Flying, running = _player.Running && !_player.Swimming, runningWarm = running && air >= Climate.RunHeatFrom;
        float pull = still ? 0f : Climate.Pull(air, runningWarm);
        if (!still && _vitals.BodyHeat < 0f && _scene.Buildings.FirstOrDefault(b => b.Indoors(_player.Position)) is { } hearthRoom)
            pull = MathF.Max(pull, Climate.HearthPull * Climate.Before(hearthRoom.FireAway(_player.Position))); // (a cold body warms back fast in front of a fire)
        float harm = pull == 0f ? 0f : Climate.Harm(air) + (pull > 0f && runningWarm ? Climate.RunHarm : 0f);
        bool hurting = _vitals.Expose(dt, pull, harm);
        float aim = hurting ? Math.Clamp(harm / SufferFull, 0.4f, 1f) : 0f;
        _suffering += Math.Clamp(aim - _suffering, -dt / SufferEase, dt / SufferEase);
        if (_player.Flying) return;
        // Touching a hearth's fire burns: a bite at once, then one every Climate.BurnEvery while still against it.
        if (!still && _scene.Buildings.Any(b => b.FireTouched(_player.Position)))
        {
            _burnWait -= dt;
            if (_burnWait <= 0f) { _vitals.Damage(Climate.BurnBite); _burnWait = Climate.BurnEvery; _dirty = true; }
        }
        else _burnWait = 0f;
        float healthBefore = _vitals.Health;
        _vitals.Land(_player.Impact);
        if (_vitals.Health != healthBefore) _dirty = true;
        if (_vitals.Dead) Die();
    }

    /// <summary>
    /// The walkers of the night come for the player (not during the opening, nor in debug flight);
    /// the lit blocks around keep them away. Out of the game for now (the user's choice, while the
    /// direction of the nights is rethought): WalkersOn brings them back.
    /// </summary>
    private void UpdateWalkers(float dt)
    {
        if (!WalkersOn || !IntroOver || _player.Flying) return;
        _walkerLights.Clear();
        _blocks.LightsNear(_player.Position, Walkers.LostBeyond + Walkers.LightRadius, _walkerLights);
        float damage = _walkers.Update(_player.Position, _dayCycle.Dark, _blocks.Indoors(_player.Eye), _walkerLights, dt);
        if (damage <= 0f) return;
        _vitals.Damage(damage);
        _dirty = true;
        if (_vitals.Dead) Die();
    }

    /// <summary>
    /// Dying: the player wakes up where the game starts at half health, the screen coming back
    /// from black. Nothing is carried, so nothing is lost.
    /// </summary>
    private void Die()
    {
        if (Dying) return;
        if (LogHud) Console.WriteLine($"Morte a {_player.Position.X:0} {_player.Position.Y:0} {_player.Position.Z:0}");
        // As the skeletons die (the user's wish, 20 October 2026): the body falls on its back and lies
        // there; then the screen fades to black and the player wakes at the start (UpdateDeath).
        _diedAt = _time;
        _swordSwing.Reset(); _swordPressed = false; _guarding = false; _player.Guarding = false;
        _cat.CancelStrike();
        _player.Velocity = _player.Velocity with { X = 0f, Z = 0f };
    }

    // After the fall (Skeletons.FallSeconds) the screen fades to black over DeathFadeSeconds; at
    // the black the player wakes at the start, and the screen comes back (WakeSeconds).
    private const float DeathFadeSeconds = 1.5f;
    private static float DeathFadeEnd => Skeletons.FallSeconds + DeathFadeSeconds;
    /// <summary>How dark the screen is from dying: 0 alive, 1 at the black it wakes from.</summary>
    private float DeathBlack => Dying ? Math.Clamp((DeathTime - Skeletons.FallSeconds) / DeathFadeSeconds, 0f, 1f) : 0f;

    /// <summary>A step of dying: the fall's pose, and at its end waking at the start.</summary>
    private void UpdateDeath()
    {
        if (!Dying) return;
        _cat.PoseAt("Death_A", MathF.Min(DeathTime, Skeletons.FallSeconds));
        if (DeathTime < DeathFadeEnd) return;
        Respawn(afterDeath: true);
        _walkers.Clear();
        _vitals.Revive();
        _wokeAt = _time;
        _dirty = true;
    }

    // Sleeping (4 November 2026: "quando mi sveglio è l'alba. Se dormo di giorno quando mi sveglio è il tramonto. Da quel momento alla morte
    // nasco lì"): the screen fades to black over DozeSeconds, stays black DozeHold, the clock leaps to the dawn (or, slept by day, to the
    // sunset) and the screen comes back as from dying (WakeSeconds). Where one stood by the bed is where one wakes after dying. Slept by day,
    // one wakes at DayWakeHour (6 November 2026: "Quando invece è giorno ci si sveglia alle 20 di sera"; the sunset, 19, until then).
    private const float DozeSeconds = 1.2f, DozeHold = 0.6f, DayWakeHour = 20f;
    private double _sleptAt = -1d; // (when the player lay down; negative while awake)
    private float _wakeHour;
    private Vector3? _bed;
    private bool Sleeping => _sleptAt >= 0d;
    // (And while the screen comes back after sleeping, WakeSeconds, nothing answers either: 6 November 2026, "per il tempo dell'animazione
    // (fade out e fade in) rendi impossibili i movimenti".)
    private double _wokeFromBed = double.NegativeInfinity;
    private bool InBed => Sleeping || _time - _wokeFromBed < WakeSeconds;
    /// <summary>How dark the screen is from falling asleep: 0 awake, 1 asleep.</summary>
    private float DozeBlack => Sleeping ? Math.Clamp((float)(_time - _sleptAt) / DozeSeconds, 0f, 1f) : 0f;

    private void Sleep()
    {
        _sleptAt = _time;
        _wakeHour = _dayCycle.Dark ? DayCycle.SunriseHour : DayWakeHour;
        _bed = _player.Position;
        _player.Velocity = _player.Velocity with { X = 0f, Z = 0f };
        _dirty = true;
    }

    /// <summary>A step of sleep: at its end, the clock at the hour of waking.</summary>
    private void UpdateSleep()
    {
        if (!Sleeping || _time - _sleptAt < DozeSeconds + DozeHold) return;
        _dayCycle.TimeOfDay = _wakeHour / 24f;
        _sleptAt = -1d;
        _wokeAt = _wokeFromBed = _time;
    }

    private void OnUpdate(double deltaTime)
    {
        PlaceTestBag();
        UpdateStoreOpening();
        if (_bagOpen && _vitals.Dead) CloseBag(); // (the world goes on with the bag open: dying shuts it)
        if (_mapOpen && (_vitals.Dead || Dying || InBed)) CloseMap();
        if (IntroOver && !_player.Flying && _map.Reveal(_player.Position)) _dirty = true; // (what the minimap shows becomes explored)
        PlaceTestMap();
        _mapGrow = Math.Clamp(_mapGrow + (_mapOpen ? 1f : -1f) * (float)deltaTime / MapGrowSeconds, 0f, 1f);
        if (Paused)
        {
            UpdateTitle(deltaTime); // keep menu statistics current while the world is frozen
            return;
        }
        _time += deltaTime;
        _opening += Math.Min(deltaTime, MaxOpeningStep);
        float dt = (float)Math.Min(deltaTime, 0.05); // avoid huge steps after a hitch

        var move = Vector2.Zero;
        bool playing = _mouseCaptured && IntroOver && !_menu.Open && !Dying && !InBed; // nothing answers the player during the opening, in the menu, dying or asleep (and waking)
        if (playing)
        {
            if (_keyboard.IsKeyPressed(Key.W)) move.Y += 1;
            if (_keyboard.IsKeyPressed(Key.S) && !Ctrl) move.Y -= 1; // (Ctrl+S takes a screenshot)
            if (_keyboard.IsKeyPressed(Key.D)) move.X += 1;
            if (_keyboard.IsKeyPressed(Key.A)) move.X -= 1;
        }

        bool sneak = playing && !_player.Flying && _keyboard.IsKeyPressed(Key.ShiftLeft);
        // The run: two quick taps of W, kept while W is held. (It never runs out of breath: the breath in Vitals, its bar and the wait
        // once spent were tried on 11 October 2026 and set aside; the body heats instead, Vitals.BodyHeat.)
        if (move.Y <= 0 || sneak || !playing) _dashing = false;

        bool scoping = Scoping, atEyes = (_eyesChosen || scoping) && !_vitals.Dead;
        if (scoping && !_wasScoping)
        {
            var toAim = _bowAim - EyesAt;
            _scopeReach = toAim.Length();
            if (_scopeReach > 0.3f)
            {
                toAim /= _scopeReach;
                _player.Yaw = MathF.Atan2(toAim.Z, toAim.X);
                _player.Pitch = MathF.Asin(Math.Clamp(toAim.Y, -1f, 1f));
            }
        }
        _wasScoping = scoping;
        // (Into the bow's sight and out of it quickly: the slow glide back is for the chosen first person.)
        bool quickly = scoping || _scope > 0f;
        _firstView = Math.Clamp(_firstView + (atEyes ? dt / (quickly ? ScopeSeconds : FirstViewSeconds) : -dt / (quickly ? ScopeSeconds : FirstViewOutSeconds)), 0f, 1f);
        _scope = Math.Clamp(_scope + (scoping ? dt : -dt) / ScopeSeconds, 0f, 1f);
        // (Gone in looking lower than the eyes may, the view is brought up to it, quickly but not in a jump.)
        if (ThroughEyes && _player.Pitch < LowestEyesPitch)
            _player.Pitch = float.Lerp(_player.Pitch, LowestEyesPitch, 1f - MathF.Exp(-12f * dt));
        float stride = new Vector2(_player.Velocity.X, _player.Velocity.Z).Length();
        bool walking = !_player.Flying && !_player.Swimming && _player.OnGround && stride > 0.3f;
        _bobPhase += stride * dt * BobPerMetre;
        _bobWeight = float.Lerp(_bobWeight, walking ? 1f : 0f, 1f - MathF.Exp(-8f * dt));
        float follow = 1f - MathF.Exp(-LagRate * dt);
        _lagYaw += MathF.IEEERemainder(_player.Yaw - _lagYaw, MathF.Tau) * follow;
        _lagPitch += (_player.Pitch - _lagPitch) * follow;
        // (Whatever is in the hand: the framing changing with it, on taking the lantern, was a jolt;
        // and in the water too: going in and out of it changed the framing, the user said.)
        bool aiming = !_vitals.Dead;
        _aiming = Math.Clamp(_aiming + (aiming ? dt : -dt) / AimSeconds, 0f, 1f);
        if (!FreeLook)
        {
            // (The shorter way round, for a camera turned more than half a circle.)
            float back = 1f - MathF.Exp(-OrbitReturn * dt);
            _orbitYaw = MathF.IEEERemainder(_orbitYaw, MathF.Tau) * (1f - back);
            _orbitPitch *= 1f - back;
        }
        // In the water the hands are empty: what was held is put away, and stays so on coming out
        // (the lantern too).
        if (_player.Swimming && _carried.HeldIndex >= 0) _carried.Empty();
        _player.Update(_ground, dt, move,
            up: playing && _keyboard.IsKeyPressed(Key.Space),
            down: playing && _keyboard.IsKeyPressed(Key.ShiftLeft),
            // (On foot the double W runs; in the water and flying Left Ctrl hurries.)
            sprint: !_player.Swimming && !_player.Flying ? _dashing : _keyboard.IsKeyPressed(Key.ControlLeft));

        UpdateVitals(dt);
        UpdateDeath();
        UpdateSleep();

        bool fastTime = playing && _keyboard.IsKeyPressed(Key.T);
        bool reverseTime = playing && _keyboard.IsKeyPressed(Key.R);
        float timeScale = fastTime || reverseTime
            ? ((fastTime ? 1f : 0f) - (reverseTime ? 1f : 0f)) * FastTimeScale : 1f;
        _dayCycle.Update((float)deltaTime * timeScale);
        _scene.UpdateWeather(dt, _player.Position);

        _seaFloor.Update(_player.Eye);
        _scene.UpdateBuildings(dt, _player.Position);
        // (The right button that opened or shut the door is the door's until it is let go.)
        _treeField.Update(_player.Position);
        _treeField.ResolveCollision(ref _player.Position, Player.BodyRadius);
        _scene.Architecture.ResolveCollision(ref _player.Position, ref _player.Velocity, Player.BodyRadius, Player.Height, 0.55f);
        _blocks.ResolveCollision(ref _player.Position, ref _player.Velocity, Player.BodyRadius, Player.Height, 0.55f);
        float eyesTop = _player.VisualPosition.Y + FirstViewEyes + EyesClear;
        float eyesDown = eyesTop - _scene.CameraWalls.Headroom(_player.VisualPosition + new Vector3(0f, Player.Height, 0f), eyesTop, EyesSpread);
        _eyesDown = eyesDown >= _eyesDown ? eyesDown : float.Lerp(_eyesDown, eyesDown, 1f - MathF.Exp(-EyesBackRate * dt));
        var catMotion = new Vector2(_player.Velocity.X, _player.Velocity.Z);
        // Striking, the tree the blow will land on (the aim is helped to one near
        // by) is faced before anything else: also while walking, as when leaning on the keys to stay
        // against the trunk, which used to leave the character askew to it.
        if (_cat.StrikeProgress < 0f) _stowGesture = false;
        bool swinging = _cat.StrikeProgress >= 0f && !Stowing && !_stowGesture;
        // (Or the block ahead: not one under the feet or over the head, which the character faces already.)
        // (With the sword, a skeleton near comes first.)
        Vector3? trunk = swinging && _carried.Held != Weapon.Sword && Interaction.Breaks(_carried.Held) ? _hands.AimedTree(HandsNow(playing))
            ?? (_aimedBlock is { } ahead && new Vector2(ahead.Point.X - _player.Position.X, ahead.Point.Z - _player.Position.Z).Length() > 0.4f ? ahead.Block.Center : null) : null;
        if (_swordSwing.Active && !_swordSwing.Impacted)
        {
            _catHeading += MathF.IEEERemainder(_swordHeading - _catHeading, MathF.Tau) * (1f - MathF.Exp(-20f * dt));
        }
        else if (_guarding || _bow.Drawing)
        {
            // On guard, or drawing the bow, it faces where the player looks (and walks sideways and back so).
            float target = MathF.Atan2(_player.LookDirection.Z, _player.LookDirection.X);
            _catHeading += MathF.IEEERemainder(target - _catHeading, MathF.Tau) * (1f - MathF.Exp(-16f * dt));
        }
        else if (trunk is { } tree && new Vector2(tree.X - _player.Position.X, tree.Z - _player.Position.Z).LengthSquared() > 0.01f)
        {
            float target = MathF.Atan2(tree.Z - _player.Position.Z, tree.X - _player.Position.X);
            _catHeading += MathF.IEEERemainder(target - _catHeading, MathF.Tau) * (1f - MathF.Exp(-18f * dt));
        }
        else if (_player.MoveDirection.LengthSquared() > 0f && catMotion.LengthSquared() > 0.04f)
        {
            float target = MathF.Atan2(_player.MoveDirection.Z, _player.MoveDirection.X);
            _catHeading += MathF.IEEERemainder(target - _catHeading, MathF.Tau) * (1f - MathF.Exp(-12f * dt));
        }
        else if (swinging && _carried.Held != Weapon.Sword)
        {
            // Standing to strike at nothing in particular, it turns to where the player looks.
            float target = MathF.Atan2(_player.LookDirection.Z, _player.LookDirection.X);
            _catHeading += MathF.IEEERemainder(target - _catHeading, MathF.Tau) * (1f - MathF.Exp(-14f * dt));
        }
        else if (_hands.EatingAt is { } fruitAt && Vector2.DistanceSquared(new Vector2(fruitAt.X, fruitAt.Z), new Vector2(_player.Position.X, _player.Position.Z)) > 0.01f)
        {
            // Standing to eat, it turns its nose to the fruit.
            float target = MathF.Atan2(fruitAt.Z - _player.Position.Z, fruitAt.X - _player.Position.X);
            _catHeading += MathF.IEEERemainder(target - _catHeading, MathF.Tau) * (1f - MathF.Exp(-10f * dt));
        }
        _cat.Update(dt, catMotion.Length(), _player.OnGround, !_player.OnGround && !_player.Swimming && !_player.Flying, _player.Velocity.Y, Player.JumpSpeed,
            _player.StepHopPhase, _player.StepDropPhase, _hands.EatProgress ?? -1f);
        _scene.UpdateRenderers(_player.Eye);
        if (TestPrints && !_testPrintsLaid && IntroOver) { _testPrintsLaid = true; LayTestPrints(); }
        // Prints in the snow: where a foot comes down (its middle, between ankle and toes).
        LeavePrints(-1, _cat, CatFeet, _catHeading, PlayerPrint, catMotion.Length() > 0.3f && _player.OnGround && !_player.Swimming && !_player.Flying && !_vitals.Dead);
        UpdateCamera(dt, _scene.Buildings.Any(b => b.Indoors(_player.Position)));
        // (Where the view looks: the butterflies come and go only out of it.)
        var viewEye = ThroughEyes ? EyesAt : ViewEye();
        _scene.Creatures.View = (viewEye, ThroughEyes ? _player.LookDirection : ViewLook(viewEye));
        _scene.UpdateCreatures(_player.Position, dt);
        UpdateWalkers(dt);
        UpdateSword(dt, playing);
        UpdateBow(dt, playing);
        UpdateSkeletons(dt);
        _scene.UpdateRipples(_player.Position, _time);
        // (A swimmer pushes the surface; one diving deep, the head well under, leaves it be.)
        _inWater = _player.Position.Y < TerrainField.WaterLevel - 0.1f && _player.Position.Y > TerrainField.WaterLevel - WakeDeepest;
        // The left button held keeps the blows coming; each blow lands at ToolLandsAt of its way
        // on what stands before the character. Sword presses are handled once in UpdateSword.
        // What the wheel chose is put away and taken out with a gesture, once the blow under way
        // is over: half-way through it, behind the back, the hand changes what it shows.
        bool changing = _shown != Wanted;
        if (changing && !Stowing && _cat.StrikeProgress < 0f && _hands.EatProgress is null)
        {
            _stowSince = _time;
            _cat.Strike(StowGesture, through: true);
            _stowGesture = true;
        }
        if (changing && _time - _stowSince >= StowSeconds / 2f && Stowing) _shown = Wanted;
        _lanternUp = Math.Clamp(_lanternUp + (LanternShown ? dt : -dt) / (StowSeconds / 2f), 0f, 1f);
        // (Under the surface the pace counts the way down and up too: a dive is swum, not trodden.)
        _cat.Submerged = Math.Clamp((TerrainField.WaterLevel - Player.FloatDepth - _player.VisualPosition.Y) / SurfaceFade, 0f, 1f);
        _cat.SwimSpeed = (_player.Swimming ? float.Lerp(new Vector2(_player.Velocity.X, _player.Velocity.Z).Length(), _player.Velocity.Length(), _cat.Submerged) : -1f);
        if (_player.OnGround && (_trail.Count == 0 || Vector3.DistanceSquared(_trail[^1].At, _player.Position) >= TrailStep * TrailStep))
            _trail.Add((_player.Position, _time));
        _trail.RemoveAll(p => _time - p.Time >= TrailSeconds || _time < p.Time);
        _afloat = float.Lerp(_afloat, _player.Swimming ? 1f : 0f, 1f - MathF.Exp(-6f * dt));
        _cat.CarryOut = (_shown.Tool is null or Weapon.Bow) && !HeldTorch || _guarding ? 0f : HeldTorch && _shown.Tool is null ? TorchHoldOut : HeldOut; // (the bow is in the left hand; the torch carried ahead, a little out)
        // (The pack's own Melee_Blocking raises the left arm, a shield's, and leaves the sword down.)
        // (An apple in the hand: the arm a little ahead and the elbow bent, the apple held before the
        // waist, on top of what the arm does, so it swings with the run (26 October 2026: held in the
        // idle's arm it stayed still while running); it looked like the idle with an apple stuck to the
        // hand, the user said, 25 October 2026. Not while eating: that has its own moves.)
        bool appleHeld = _shown.Thing is Item.Apple or Item.Wood && _hands.EatProgress is null && !_player.Swimming; // (the wood as the apple)
        _cat.Carry = _guarding ? GuardPose : null;
        _cat.CarryAt = GuardPoseAt;
        _cat.CarryTurn = GuardTurn;
        _cat.RightBend = appleHeld || MapInHand ? AppleBend : HeldTorch ? float.Lerp(TorchHoldBend, 0.3f, _torchReach) : 0f; // (the torch carried before the body, the forearm ahead; pushed out, the arm nearly straight)
        _cat.Crouch = _guarding ? GuardCrouch : 0f;
        _cat.Lean = _guarding ? GuardLean : 0f;
        _guardShown = float.Lerp(_guardShown, _guarding ? 1f : 0f, 1f - MathF.Exp(-14f * dt));
        // (Drawing the bow the left hand pulls the string: the lantern goes with it, the arm not raised, or the pose would break.)
        bool bowPose = _shown.Tool == Weapon.Bow && (_bow.Drawing || _cat.StrikeProgress >= 0f);
        _cat.LeftLift = LanternShown && !bowPose ? LanternLeftLift : 0f;
        _cat.RightOut = _shown.Tool == Weapon.Bow && !_bow.Drawing && _cat.StrikeProgress < 0f ? BowArmOut : 0f; // (the bow in the right hand held off the legs)
        // (Standing still with the pickaxe, the arm a little raised: hanging at rest its point went a hair into the ground.)
        bool still = new Vector2(_player.Velocity.X, _player.Velocity.Z).LengthSquared() < 0.09f && _cat.StrikeProgress < 0f;
        _cat.CarryLift = _shown.Tool is Weapon.Pickaxe ? (still ? PickaxeRestLift : PickaxeLift) : appleHeld || MapInHand ? AppleLift : HeldTorch ? float.Lerp(TorchHoldLift, TorchReachLift, _torchReach) : 0f;
        _pickaxeTilt = float.Lerp(_pickaxeTilt, _shown.Tool is Weapon.Pickaxe && still ? PickaxeRestTilt : 0f, 1f - MathF.Exp(-12f * dt));
        bool striking = playing && !_mapOpen && !changing && !Stowing && (_mouseCaptured && _input.Mice.Any(m => m.IsButtonPressed(MouseButton.Left)));
        // (Axe and pickaxe are swung only at what they can break: a tree, a block, or at a skeleton in reach, as what else is held that
        // can hit one. The sword is a gesture.)
        bool fighter = _carried.HeldItem is not Item.Sword && Skeletons.Harm(_carried.HeldItem) > 0f;
        bool foeNear = fighter && _skeletons.Nearest(_player.Position, ToolReach) is not null;
        if (striking && !foeNear && (_carried.Held is not (Weapon.Pickaxe or Weapon.Axe) ? fighter : !_hands.CanStrike(HandsNow(playing), _carried.Held.Value))) striking = false;
        _cat.StrikeHeld = striking && fighter && _hands.EatProgress is null || BowAiming;
        // (Through the eyes the swings are quick, each worth as much less: the time to break a thing stays what it was.
        // From behind the pickaxe and the axe keep the same pace, so digging goes as it does under cover: the user's wish,
        // 15 October 2026. The sword's slashes and the gesture of putting away keep their own.)
        float usual = PickaxeSeconds;
        bool quick = ThroughEyes || fighter && !changing && !Stowing;
        _cat.StrikeSpeed = _carried.Held == Weapon.Sword ? 1f : quick ? usual / MineSwing : 1f;
        if (striking && _carried.Held != Weapon.Sword) Strike();
        float strike = _cat.StrikeProgress;
        float lands = ThroughEyes ? MineLandsAt : ToolLandsAt;
        if (foeNear && _strikeWas < 0f && strike >= 0f && _skeletons.Nearest(_player.Position, ToolReach) is { } seen)
            _skeletons.PlayerSwings(_player.Position, MathF.Atan2(seen.Position.Z - _player.Position.Z, seen.Position.X - _player.Position.X));
        if (fighter && !Stowing && !_stowGesture && _strikeWas < lands && strike >= lands && _strikeWas >= 0f && !ToolStrikesFoe() && _carried.Held is Weapon.Pickaxe or Weapon.Axe)
            _hands.Blow(HandsNow(playing), _carried.Held!.Value, 1f / _cat.StrikeSpeed);
        // The block a blow from here would land on, with something to break it in the hand: it shows a little brighter.
        _aimedBlock = playing && Interaction.Breaks(_carried.Held) && !changing && !Stowing && _hands.EatProgress is null ? _hands.AimedBlock(HandsNow(playing)) : null;
        bool bow = playing && _carried.Held == Weapon.Bow && _hands.EatProgress is null && !_player.Swimming;
        // (With the bow, where the arrow would go. The cross is always there, whole, whatever is in the hand: "si è persa la
        // crocetta/mirino che mi piaceva tanto", 31 October 2026, when through the eyes it was faint with nothing in reach.)
        _strikeMark = bow ? _bowAim : playing ? _hands.SightPoint(HandsNow(playing)) : null;
        _strikeWas = strike;
        _hands.Update(HandsNow(playing));
        if (_hands.TakeChanged()) _dirty = true;
        // An apple walked over goes into the objects' column (24 October 2026: gathered, then eaten from the hand).
        // (No room on the belt or in the bag: it stays where it lies.)
        if (playing && !_vitals.Dead && !_player.Flying && _fruits.Nearest(_treeField, _scene.TerrainField, _player.Position, AppleGatherReach, out var apple)
            && _carried.Things.Add(Item.Apple) == 0)
        {
            _fruits.Eat(apple);
            _dirty = true;
        }
        // (And what was thrown out of the bag, once it has landed and lain a moment.)
        if (playing && !_vitals.Dead && !_player.Flying && _dropped.Gather(_player.Position, AppleGatherReach, _carried.Things)) _dirty = true;
        _fruits.Held = _shown.Thing == Item.Apple && !_vitals.Dead && _cat.HasArm && !ThroughEyes ? (AppleInHand(), _hands.Bitten) : null; // (through the eyes: AppleInEyes)
        // The cat speaks with its head: no to a fruit it has no need of, yes to one eaten up.
        if (_hands.BalkedAt != _balkSeen)
        {
            _balkSeen = _hands.BalkedAt;
            _cat.Gesture(positive: false);
        }
        if (_hands.AteAt != _ateSeen)
        {
            _ateSeen = _hands.AteAt;
            _cat.Gesture(positive: true);
        }
        _debris.Update(dt, _ground);
        _dropped.Update(dt, _ground);
        _blockRenderer.Update(_blocks);
        _blocks.Update();
        _indoor.Update(_blocks, _player.Eye, _time);
        if (double.IsNaN(_loadedAt) && (_scene.Ready || Opening > LoadingMaxSeconds))
        {
            _loadedAt = Opening;
            if (LogHud) Console.WriteLine($"Mondo caricato in {Opening:0.0} s");
        }
        _toasts.RemoveAll(t => t.Until < _time);
        _sinceSave += deltaTime;
        if (_dirty && _sinceSave > AutosaveSeconds) SaveState();
        UpdateTitle(deltaTime);
    }

    /// <summary>Where the cat stands and whether the game is being played, for <see cref="Interaction"/>.</summary>

    private Hands HandsNow(bool playing)
    {
        var ahead = new Vector3(MathF.Cos(_catHeading), 0f, MathF.Sin(_catHeading));
        Vector3 hand = _cat.Bone("handslot.r", CatFeet, _catHeading).Translation;
        Vector3 mouth = _cat.Bone("head", CatFeet, _catHeading).Translation + new Vector3(0f, 0.16f, 0f) + ahead * 0.24f;
        // The blow goes along the view, where the cross is: through the eyes from the eyes; from
        // behind from the point the camera aims at (in the character: nothing between camera and
        // character counts), along the middle of the screen (the user's wish, 14 October 2026:
        // "anche da fuori in terza persona... devo vedere il + che si muove a seconda dello sguardo").
        if (ThroughEyes) return new(_player.Position, playing, _time, hand, mouth, EyesAt, _player.LookDirection, _player.Pitch, Sighted: true);
        // (From behind: along the middle of the screen, from the point of it abreast of the character.)
        Vector3 eye = ViewEye(), view = ViewLook(eye);
        return new(_player.Position, playing, _time, hand, mouth, eye + view * MathF.Max(0f, Vector3.Dot(CameraTarget - eye, view)), view, _player.Pitch, Sighted: true);
    }

    /// <summary>Where the tool in the right hand goes: on the bone of the hand (the pickaxe and the axe turned round, point and blade ahead).</summary>
    private Matrix4x4 HeldPlaced(Vector3 feet, bool shrink = true)
    {
        float size = shrink ? StowSize : 1f;
        // (The pickaxe held higher up its handle than its model has it: it seemed gripped by the very end.)
        var grip = _shown.Tool == Weapon.Pickaxe ? Matrix4x4.CreateTranslation(0f, -PickaxeGrip, 0f) : Matrix4x4.Identity;
        var placed = grip * Matrix4x4.CreateScale(size) * (_shown.Tool is Weapon.Pickaxe or Weapon.Axe ? Matrix4x4.CreateRotationY(MathF.PI) : _shown.Tool == Weapon.Bow ? BowCarried : Matrix4x4.Identity)
            * _cat.Bone("handslot.r", feet, _catHeading);
        if (_shown.Tool != Weapon.Pickaxe || _pickaxeTilt < 1e-3f) return placed;
        // (Tilted up round the hand, about the level line square to the handle: the handle's far end, the head, goes up.)
        var handle = Vector3.TransformNormal(Vector3.UnitY, placed);
        var axis = Vector3.Cross(handle, Vector3.UnitY);
        if (axis.LengthSquared() < 1e-6f) return placed;
        var hand = placed.Translation;
        return placed * Matrix4x4.CreateTranslation(-hand) * Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(axis), _pickaxeTilt) * Matrix4x4.CreateTranslation(hand);
    }

    /// <summary>
    /// The lantern in the left hand (F): it hangs from the hand by its handle, upright whatever the
    /// arm does, and swings with the steps (<see cref="LanternSwing"/>).
    /// </summary>
    private Matrix4x4 LanternPlaced(Vector3 feet)
    {
        var hand = _cat.Bone("handslot.l", feet, _catHeading);
        float scale = new Vector3(hand.M11, hand.M12, hand.M13).Length() * LanternSize;
        var swing = LanternSwing;
        return Matrix4x4.CreateTranslation(0f, -LanternHandle, 0f) * Matrix4x4.CreateScale(scale)
            * Matrix4x4.CreateRotationX(swing.X) * Matrix4x4.CreateRotationZ(swing.Y)
            * Matrix4x4.CreateRotationY(-_catHeading) * Matrix4x4.CreateTranslation(hand.Translation);
    }

    /// <summary>The light of the lantern in the left hand, if it is there.</summary>
    private PointLight? LanternLit()
    {
        if (!LanternShown) return null;
        return new PointLight(Vector3.Transform(new Vector3(0f, LanternFlame, 0f), LanternPlaced(CatFeet)), LanternLight, LanternRadius);
    }

    private StaticModel? ToolModel(Weapon? tool) => tool switch
    {
        Weapon.Sword => _sword,
        Weapon.Pickaxe => _pickaxe,
        Weapon.Axe => _axe,
        Weapon.Lantern => _lantern,
        Weapon.Bow => _bowModel,
        _ => null,
    };

    /// <summary>
    /// Repeated axe/pickaxe blows while held, unless busy with food. Sword clicks use UpdateSword.
    /// </summary>
    private const float AppleGatherReach = 0.9f; // (metres from the feet: walked over)
    // The arm holding an apple: raised ahead from the shoulder and the elbow bent (radians, as CarryLift and RightBend).
    private const float AppleLift = -0.3f, AppleBend = 1.1f;
    // Where the apple is held: its middle that far along the hand's grip (the way a tool's handle goes
    // out of the fist), so the fingers close under it (26 October 2026: at the grip itself it swallowed
    // the hand, "non mi sembra nella posizione giusta rispetto alla mano").
    private const float AppleOverFist = 0.12f;

    private Vector3 AppleInHand()
    {
        var hand = _cat.Bone("handslot.r", CatFeet, _catHeading);
        var grip = new Vector3(hand.M21, hand.M22, hand.M23);
        return hand.Translation + (grip.LengthSquared() > 1e-8f ? Vector3.Normalize(grip) : Vector3.UnitY) * AppleOverFist;
    }

    private void Strike()
    {
        if (_hands.EatProgress is not null || _vitals.Dead) return;
        if (_carried.HeldItem == Item.Wood) _cat.Strike(AxeBlow);
        else if (_carried.Held == Weapon.Pickaxe) _cat.Strike(AxeBlow); // (the axe's blow: the pickaxe's own clip looked unnatural beside it, the user said)
        else if (_carried.Held == Weapon.Axe) _cat.Strike(AxeBlow);
    }

    private const float PlayerPrint = 0.17f, SkeletonPrint = 0.18f; // (metres across)

    // A walker's two feet, from its model as last posed, to the prints (Footprints.Feet).
    private void LeavePrints(int who, SkinnedAnimalRenderer model, Vector3 feet, float heading, float size, bool moving)
    {
        var terrain = _scene.TerrainField;
        (Vector3 On, float Up) Foot(string side)
        {
            var at = Vector3.Lerp(model.Bone("foot." + side, feet, heading).Translation, model.Bone("toes." + side, feet, heading).Translation, 0.5f);
            float ground = terrain.Height(at.X, at.Z);
            return (at with { Y = ground }, at.Y - ground);
        }
        var (left, leftUp) = Foot("l");
        var (right, rightUp) = Foot("r");
        _scene.Footprints.Feet(who, left, leftUp, right, rightUp, size, Footprints.Kind.Boot, moving);
    }

    // ALONE_PRINTS=1: once the opening is over, prints already laid ahead in the snow, as if walked: the
    // player's boots straight on, a pig's hooves on the right and a rabbit's paws curving on the left.
    private static readonly bool TestPrints = Environment.GetEnvironmentVariable("ALONE_PRINTS") == "1";
    private bool _testPrintsLaid;

    private void LayTestPrints()
    {
        var ahead = new Vector3(MathF.Cos(_catHeading), 0f, MathF.Sin(_catHeading));
        var side = new Vector3(-ahead.Z, 0f, ahead.X);
        var terrain = _scene.TerrainField;
        Vector3 On(Vector3 p) => p with { Y = terrain.Height(p.X, p.Z) };
        for (float d = 0f; d < 14f; d += 0.05f)
        {
            float bend = 0.4f * MathF.Sin(d * 0.35f);
            _scene.Footprints.Walk(-2, On(_player.Position + ahead * (1.2f + d)), _catHeading, 0.45f, 0.09f, Footprints.Kind.Boot, PlayerPrint, PlayerPrint, true);
            _scene.Footprints.Walk(-3, On(_player.Position + ahead * (2f + d) + side * 1.4f), _catHeading, 0.5f * 0.6f, 0.17f * 0.6f, Footprints.Kind.Hoof, 0.32f * 0.6f, 0.3f * 0.6f, true);
            _scene.Footprints.Walk(-4, On(_player.Position + ahead * (2f + d) - side * (1.4f + 2f * bend * bend)), _catHeading + 0.4f * MathF.Cos(d * 0.35f), 0.7f * 0.36f, 0.2f * 0.36f, Footprints.Kind.Paw, 0.55f * 0.36f, 0.38f * 0.36f, true);
        }
    }
}
