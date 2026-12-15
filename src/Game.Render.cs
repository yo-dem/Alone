using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using Shader = Alone.Rendering.Shader;

namespace Alone;

// Drawing a frame: the camera behind the character (or at its eyes), what the game adds to the
// world's passes (WorldScene.Render: the character, what it holds, its lantern), and screenshots.
public sealed partial class Game
{
    // One wading or swimming pushes the water (WorldScene's wake): not one diving deep, the head well under.
    private bool _inWater;
    private const float WakeDeepest = 1.6f; // (feet under the surface: the head of the 1.25 m character goes under past this)
    private readonly WorldScene.Frame _frame = new();

    /// <summary>The opening's title and bar on black, nothing of the world (loading, or the world not yet built round the start).</summary>
    private void DrawOpeningOnly(Vector2D<int> size)
    {
        _post.BeginScene();
        _gl.ClearColor(0f, 0f, 0f, 1f);
        _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        DrawLoadingFade(_post.SceneWidth, _post.SceneHeight);
        _post.Finish(0f, 0f, 1f);
        SaveScreenshot(size.X, size.Y);
    }

    private void OnRender(double deltaTime)
    {
        _frames++;
        _shots.Clock += deltaTime;
        var size = _window.FramebufferSize;
        if (size.X == 0 || size.Y == 0) return; // minimised
        if (!StepLoading())
        {
            // Still loading: the title alone (the pieces of Loading made this frame, then it is drawn).
            DrawOpeningOnly(size);
            return;
        }

        var eye = ViewEye();
        var look = ViewLook(eye);
        var view = Matrix4x4.CreateLookAt(eye, eye + look, Vector3.UnitY);
        Matrix4x4.Invert(view, out _viewWorld);
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(ViewAngle, (float)size.X / size.Y, NearPlane, FarPlane);
        _viewProjection = view * projection;

        _profiler.BeginFrame();
        if (_scene.PrepareFrame(eye))
        {
            _window.Close(); // (ALONE_CHECK=groundmap: checked, quit)
            return;
        }

        // While the opening's black covers the whole screen the world is not drawn at all: it
        // could not be seen, and drawing it while it is being built took the frames down to a
        // few a second, so the title's glow stuttered. Just the title.
        if (OpeningOpaque)
        {
            DrawOpeningOnly(size);
            _profiler.EndFrame();
            return;
        }

        var f = _frame;
        (f.Eye, f.Look, f.View, f.Projection, f.FieldOfView, f.Width, f.Height) = (eye, look, view, projection, ViewAngle, size.X, size.Y);
        (f.HeldCube, f.HandCube) = (null, null);
        if (AppleInEyes)
        {
            // Raised toward the mouth while eaten, and smaller at every bite (as from behind, Fruits.Held).
            float toMouth = _hands.EatProgress is { } eat ? MathF.Sin(MathF.PI * eat) : 0f;
            var at = Vector3.Lerp(BlockInEyes + HeldSway + ThingBlow, AppleAtMouth, toMouth);
            f.HeldCube = new DebrisCube(Debris.ModelOf(Resource.Fruit), Vector3.Transform(at, _viewWorld),
                Quaternion.CreateFromRotationMatrix(_viewWorld) * Quaternion.CreateFromYawPitchRoll(0.6f, -0.15f, 0f), AppleInEyesSize * (1f - 0.27f * _hands.Bitten), Vector3.One);
            f.HandViewProjection = view * Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView, (float)size.X / size.Y, NearPlane, FarPlane);
        }
        else if (HeldWood)
        {
            if (ThroughEyes)
            {
                f.HeldCube = new DebrisCube(Debris.ModelOf(Resource.Wood), Vector3.Transform(BlockInEyes + HeldSway + ThingBlow, _viewWorld),
                    Quaternion.CreateFromRotationMatrix(_viewWorld) * Quaternion.CreateFromYawPitchRoll(0.6f, -0.15f, 0f), BlockInEyesSize, Vector3.One);
                f.HandViewProjection = view * Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView, (float)size.X / size.Y, NearPlane, FarPlane);
            }
            else f.HandCube = new DebrisCube(Debris.ModelOf(Resource.Wood), _cat.Bone("handslot.r", CatFeet, _catHeading).Translation + new Vector3(0f, HeldBlockSize * 0.3f, 0f),
                Quaternion.CreateFromYawPitchRoll(MathF.PI / 2f - _catHeading, 0f, 0f), HeldBlockSize, Vector3.One);
        }
        (f.Time, f.DeltaTime, f.Ripples) = (_time, deltaTime, !Paused);
        f.ShadowCenter = f.Walker = _player.Position;
        f.GrassTrail = GrassTrail();
        f.PlantCount = PlantPath().Length;
        (f.PlantPath, f.PlantSwing) = (_plantPath, _plantSwing);
        f.Light = LanternLit();
        SkeletonLights(f.Lights);
        UpdateBlade(CatFeet, (float)deltaTime * (Paused ? 0f : 1f), f.Lights);
        LampLights(f.Lights, eye, look, (float)size.X / size.Y);
        _arrowStreaksNow = ArrowStreaks();
        f.Wake = _inWater ? (new Vector2(_player.Position.X, _player.Position.Z), new Vector2(_player.Velocity.X, _player.Velocity.Z)) : null;
        f.ShadowCasters = DrawCharacterShadow;
        f.Actors = shader => DrawCharacter(shader, view, size.X, size.Y);
        // (The opening's title goes into the scene, and says how black the frame is for the grade.)
        f.BeforePost = () =>
        {
            DrawSlash(f.Eye);
            DrawLoadingFade(_post.SceneWidth, _post.SceneHeight);
            f.Black = _blackShown;
            f.Scope = ScopeEased;
        };
        _scene.Render(f);

        // (Not over the opening's black: the interface comes once it is over.)
        RenderTrace.Mark("interfaccia");
        if (IntroOver)
        {
            DrawHud(size.X, size.Y);
        }
        _profiler.EndFrame();

        SaveScreenshot(size.X, size.Y);
    }

    /// <summary>The character and what it holds, into the shadow map.</summary>
    private void DrawCharacterShadow(Matrix4x4 lightViewProjection)
    {
        _cat.DrawShadow(lightViewProjection, CatFeet, _catHeading);
        DrawSkeletons(_cat.BeginShadow(lightViewProjection), _player.Position, ShadowMap.Radius);
        HeldModel?.Draw(_cat.BeginShadow(lightViewProjection), HeldPlaced(CatFeet));
        if (LanternShown) _lantern.Draw(_cat.BeginShadow(lightViewProjection), LanternPlaced(CatFeet));
        DrawLamps(_cat.BeginShadow(lightViewProjection));
    }

    /// <summary>
    /// The character and what it holds, with the world's object shader (bound, its uniforms set);
    /// through the eyes only what is held, over everything.
    /// </summary>
    private void DrawCharacter(Shader objectShader, Matrix4x4 view, int width, int height)
    {
        DrawSkeletons(objectShader, _player.Position, SkeletonDrawn);
        objectShader.Set("uModel", Matrix4x4.Identity);
        DrawArrows(objectShader);
        DrawLamps(objectShader);
        var feet = CatFeet;
        if (!ThroughEyes)
        {
            _cat.Draw(objectShader, feet, _catHeading);
            HeldModel?.Draw(objectShader, HeldPlaced(feet));
            if (HeldTorch) _torchModel.Draw(objectShader, TorchInHand);
            if (LanternShown) (LanternGlows ? _lantern : _lanternDark).Draw(objectShader, LanternPlaced(feet));
            return;
        }
        // (Over everything, as Minecraft draws the hand: in a narrow passage it would be in the wall.
        // And with a view of its own, as Minecraft's: the world's wider angle through the eyes
        // would shrink what is held and push it to the corner.)
        var handView = view * Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView, (float)width / height, NearPlane, FarPlane);
        _gl.DepthRange(0.0, 0.02);
        objectShader.Set("uViewProj", handView);
        // (In the bow's sight too, since 24 October 2026: "quando... premo il tasto destro che zooma,
        // voglio vedere anche la mano"; until then the bow was hidden there.)
        if (HeldModel is { } held)
        {
            if (held == _bowModel) DrawBowThroughEyes(objectShader);
            else held.Draw(objectShader, HeldThroughEyes(held));
        }
        if (HeldTorch) _torchModel.Draw(objectShader, TorchInEyes * _viewWorld);
        if (_lanternUp > 0f)
        {
            // The lantern on the left, in the character's own left hand: the right arm's mesh mirrored.
            (LanternGlows ? _lantern : _lanternDark).Draw(objectShader, LanternThroughEyes()); // (its glass shines only once it is up, with its light)
            _gl.Disable(EnableCap.CullFace); // (mirrored, its faces turn the other way)
            _cat.DrawArm(objectShader, Matrix4x4.CreateScale(ArmThick, ArmThick, ArmLong) * Matrix4x4.CreateRotationX(ArmDown) * Matrix4x4.CreateRotationY(ArmAside)
                * Matrix4x4.CreateScale(-1f, 1f, 1f) * Matrix4x4.CreateTranslation(LeftLanternInEyes + ArmGrip with { X = -ArmGrip.X } + LanternSway) * _viewWorld);
            _gl.Enable(EnableCap.CullFace);
        }
        objectShader.Set("uViewProj", _viewProjection);
        _gl.DepthRange(0.0, 1.0);
    }

    /// <summary>Where the world is seen from: behind the character, or (under cover) on the way to its eyes and at them.</summary>
    private Vector3 ViewEye() => _firstView > 0f ? Vector3.Lerp(CatCameraEye(), EyesAt, FirstViewEased) : CatCameraEye();

    // The cube of wood in the hand: as the blocks were held until 15 October 2026, the same sizes and place, big enough to hide
    // that no hand is drawn, drawn over everything with the tools' own view and sway (31 October 2026: "proprio come era tempo fa").
    private bool HeldWood => _shown.Thing == Item.Wood && !_vitals.Dead && _cat.HasArm && _hands.EatProgress is null;
    // The apple in the hand, through the eyes: where the wood is, as the tools and the torch are seen (7 November 2026: "quando ho una mela in mano in
    // prima persona voglio vederla come si vedono i tools o la torcia"; until then it was drawn at the hand, under the view). From behind, Fruits.Held.
    private bool AppleInEyes => ThroughEyes && _shown.Thing == Item.Apple && !_vitals.Dead && _cat.HasArm;
    private static readonly Vector3 AppleAtMouth = new(0.08f, -0.22f, -0.45f);
    private const float AppleInEyesSize = 0.24f;
    // The torch in the hand burns as soon as it is out (not in the water) and lights what is about. Its fire is the walls' torches' (Flames: "molto
    // meglio quella che usi sulle vere torce"; a mesh of its own until then), but kept about its top as it moves (UpdateTorches, DrawSlash).
    private bool HeldTorch => _shown.Thing == Item.Torch && !_vitals.Dead && _cat.HasArm && _hands.EatProgress is null && !_player.Swimming;
    private static readonly Vector3 TorchHandInEyes = new(0.62f, -0.45f, -1f); // (0.5 across until 6 November 2026: "trasla la torcia che ho in mano leggermente più a destra")
    // (Pushed out toward a torch to light it, ReachWithTorch: through the eyes forward toward the middle of the view, its top leaning ahead;
    // from behind the arm raised before the chest, Game.Update, and the torch leaning the way one looks.)
    // (Pushed out its foot stays under the screen's edge, or it would show that no hand holds it: "non si deve vedere la sua fine".)
    private static readonly Vector3 TorchReachInEyes = new(0.2f, -0.52f, -1.3f);
    private const float TorchReachLean = 0.45f, TorchReachLift = -1.2f, TorchHoldLift = -0.35f, TorchHoldBend = 1.0f, TorchHoldOut = -0.25f; // (radians: the torch leaning ahead; the arm raised, as CarryLift)
    private Matrix4x4 TorchInEyes => Matrix4x4.CreateRotationZ(-0.16f * (1f - _torchReach)) * Matrix4x4.CreateRotationX(-0.12f - TorchReachLean * _torchReach)
        * Matrix4x4.CreateTranslation(Vector3.Lerp(TorchHandInEyes, TorchReachInEyes, _torchReach) + HeldSway + ThingBlow); // (in the eye's frame)
    // From behind it stands in the fist, upright in the body's frame, leaning a little ahead and out, the arm out and a little raised (Game.Update:
    // CarryOut, CarryLift TorchHoldLift); the hand's position alone, upright, went through the arm hanging at rest ("la posa della torcia è
    // orribile. Il braccio è a riposo come non tenesse niente", 2 November 2026), and the hand's own frame, as the sword's, held it level.
    // Pushed out, it leans the farther ahead.
    private const float TorchHeldAhead = 0.3f, TorchHeldOut = 0.25f; // (radians)
    private Matrix4x4 TorchInHand
    {
        get
        {
            var at = _cat.Bone("handslot.r", CatFeet, _catHeading).Translation;
            var ahead = new Vector3(MathF.Cos(_catHeading), 0f, MathF.Sin(_catHeading));
            var right = Vector3.Cross(ahead, Vector3.UnitY);
            var up = Vector3.Normalize(Vector3.UnitY + ahead * MathF.Tan(TorchHeldAhead + TorchReachLean * _torchReach) + right * MathF.Tan(TorchHeldOut));
            var axis = Vector3.Cross(Vector3.UnitY, up);
            var lean = axis.LengthSquared() > 1e-8f ? Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(Math.Clamp(up.Y, -1f, 1f))) : Matrix4x4.Identity;
            return Matrix4x4.CreateTranslation(0f, TorchGripUp, 0f) * Matrix4x4.CreateScale(TorchBehindSize) * lean * Matrix4x4.CreateTranslation(at);
        }
    }
    // What is held is drawn with a narrower view than the world's (DrawCharacter): how much bigger a thing in the world must be, through the eyes, to look as it.
    private float TorchFireSize => ThroughEyes ? MathF.Tan(ViewAngle / 2f) / MathF.Tan(FieldOfView / 2f) : TorchBehindSize;
    // (From behind smaller, and held near its foot rather than its middle: "in terza persona la torcia è troppo grande e agganciata alla mano da
    // troppo in basso", 2 November 2026; the model's units, before the size.)
    private const float TorchBehindSize = 0.55f, TorchGripUp = 0.24f;
    // Where the fire shows, in the world: over the head on the screen, through the eyes.
    private Vector3 TorchFireAt()
    {
        var top = new Vector3(0f, TorchModel.Top - 0.04f, 0f);
        if (!ThroughEyes) return Vector3.Transform(top, TorchInHand);
        var seen = Vector3.Transform(top, TorchInEyes);
        return Vector3.Transform(seen * new Vector3(TorchFireSize, TorchFireSize, 1f), _viewWorld);
    }
    private static readonly Vector3 BlockInEyes = new(0.42f, -0.36f, -0.7f);
    // (A blow with it, through the eyes: forward and in, and back.)
    private Vector3 ThingBlow => new Vector3(-0.14f, 0.1f, -0.32f) * (_cat.StrikeProgress >= 0f ? MathF.Sin(_cat.StrikeProgress * MathF.PI) : 0f);
    private const float BlockInEyesSize = 0.3f, HeldBlockSize = 0.22f;

    // What is held, seen through the eyes: how much bigger than in the hand, and how far up its handle its middle is (the model's units).
    private const float FirstViewSize = 1.5f, FirstViewGrip = 0.3f;
    private const float FirstViewLow = -0.98f, FirstViewLowAxe = -0.5f;
    // The sword is long: smaller through the eyes, lower and farther aside, its point in sight.
    // (24 October 2026, "si vede il manico e non si riesce... a nascondere il fatto che non ho una mano": as the
    // bow, larger, 1.15 for 0.8, and lower, -0.9 for -0.62: the guard under the screen's lower edge, only the blade rises.)
    private const float FirstViewSword = 1.15f, FirstViewLowSword = -0.9f, FirstViewSwordAside = 0.4f; // (how low the hand is in the eye's frame: Minecraft's -0.52 showed too much handle, the user said)
    private Matrix4x4 _viewWorld = Matrix4x4.Identity; // from the eye's own frame (X right, Y up, looking down -Z; metres) to the world

    /// <summary>
    /// Where what is held goes through the eyes, placed and swung as Minecraft does a tool in the
    /// first person: low on the right, leaning, its flat side half turned to the eye; a swing brings
    /// it down toward the middle of the screen and back (the numbers of its ItemInHandRenderer, as
    /// tried on 13 October 2026). Then leaning as the character holds it from behind (the user's
    /// wish of 15 October 2026, "mantenere continuità tra versione terza persona e prima"): the
    /// sword out to the right (<see cref="SwordLeanOut"/>), the axe out and down (<see cref="AxeLeanOut"/>,
    /// <see cref="AxeLeanDown"/>). (Taking the hand's very pose from behind was tried: seen from the
    /// eyes the tools pointed away, foreshortened.)
    /// </summary>
    private Matrix4x4 HeldThroughEyes(StaticModel held)
    {
        const float deg = MathF.PI / 180f;
        // (Through the eyes a change does not shrink what is held nor swing it: it goes down out of sight, see HeldSway.)
        float size = _cat.UnitScale * FirstViewSize;
        float p = Stowing ? 0f : Math.Clamp(_cat.StrikeProgress, 0f, 1f);
        if (held == _sword)
        {
            float hit = _swordSwing.ImpactSeconds / _swordSwing.Duration;
            return SwordThroughEyes(p < hit ? p / hit * 0.4f : 0.4f + (p - hit) / (1f - hit) * 0.6f, _swordSwing.Cut, p <= 0f ? _guardShown : 0f);
        }
        float f = MathF.Sin(p * p * MathF.PI), f1 = MathF.Sin(MathF.Sqrt(p) * MathF.PI);
        float low = held == _axe ? FirstViewLowAxe : FirstViewLow;
        var lean = held == _axe ? Matrix4x4.CreateRotationZ(-AxeLeanOut) * Matrix4x4.CreateRotationX(-AxeLeanDown) : Matrix4x4.Identity;
        var offset = new Vector3(0.56f - 0.4f * f1, low + 0.2f * MathF.Sin(MathF.Sqrt(p) * MathF.Tau), -0.72f - 0.2f * MathF.Sin(p * MathF.PI));
        const float down = 80f, across = 20f;
        return Matrix4x4.CreateTranslation(0f, -FirstViewGrip, 0f) * Matrix4x4.CreateRotationY(held == _pickaxe ? MathF.PI : 0f) * Matrix4x4.CreateScale(size) * Matrix4x4.CreateRotationZ(-45f * deg)
            * Matrix4x4.CreateRotationZ(25f * deg) * Matrix4x4.CreateRotationY(-90f * deg) * Matrix4x4.CreateTranslation(0.07f, 0.2f, 0.07f)
            * Matrix4x4.CreateRotationY(-45f * deg) * Matrix4x4.CreateRotationX(-down * deg * f1) * Matrix4x4.CreateRotationZ(-across * deg * f1) * Matrix4x4.CreateRotationY((45f - 20f * f) * deg)
            * lean * Matrix4x4.CreateTranslation(offset + HeldSway) * _viewWorld;
    }

    /// <summary>
    /// The sword through the eyes (31 October 2026: "voglio sempre far capire che la mano che opera la spada è la destra quindi è da li
    /// che deve arrivare ogni colpo ed è da li che dovrebbe essere centrata la spada"; until then the hand itself crossed to the left of
    /// the screen, as Minecraft's tools). The hand stays low on the right, moving only a little; the blade turns about it: from
    /// where the stroke starts, through the middle of the screen as it lands, to where it ends, and back. <paramref name="q"/> is 0.4 on impact.
    /// </summary>
    private Matrix4x4 SwordThroughEyes(float q, SwordCut cut, float guard)
    {
        const float deg = MathF.PI / 180f;
        var rest = Matrix4x4.CreateTranslation(0f, -FirstViewGrip, 0f) * Matrix4x4.CreateScale(_cat.UnitScale * FirstViewSize * FirstViewSword)
            * Matrix4x4.CreateRotationZ(-20f * deg) * Matrix4x4.CreateRotationY(-90f * deg) * Matrix4x4.CreateTranslation(0.07f, 0.2f, 0.07f)
            * Matrix4x4.CreateRotationX(-SwordLeanAhead) * Matrix4x4.CreateRotationZ(-SwordLeanOut) * Matrix4x4.CreateTranslation(FirstViewSwordAside, FirstViewLowSword, -0.72f);
        var hand = Vector3.Transform(new Vector3(0f, FirstViewGrip, 0f), rest);
        var blade = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitY, rest));
        var (from, to, handFrom, handTo) = SwordStroke(cut, hand);
        float S(float t) { t = Math.Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }
        float wind = S(q / StrokeStart), sweep = S((q - StrokeStart) / (StrokeEnd - StrokeStart)), back = S((q - StrokeBack) / (1f - StrokeBack));
        Quaternion turnFrom = Between(blade, from), turnTo = Between(blade, to);
        var turn = Quaternion.Slerp(Quaternion.Slerp(Quaternion.Slerp(Quaternion.Identity, turnFrom, wind), turnTo, sweep), Quaternion.Identity, back);
        var move = Vector3.Lerp(Vector3.Lerp(Vector3.Lerp(Vector3.Zero, handFrom, wind), handTo, sweep), Vector3.Zero, back);
        if (guard > 0.001f)
        {
            // On guard: the blade raised across before the eyes, the hand still on the right.
            turn = Quaternion.Slerp(turn, Between(blade, Vector3.Normalize(new Vector3(-0.85f, 0.42f, -0.3f))), guard);
            move += new Vector3(-0.04f, 0.14f, -0.05f) * guard;
        }
        return rest * Matrix4x4.CreateTranslation(-hand) * Matrix4x4.CreateFromQuaternion(turn) * Matrix4x4.CreateTranslation(hand + move + HeldSway) * _viewWorld;
    }

    // Each stroke: where the blade points at its start and end (in the eye's frame), and how far the hand has moved there, never across the screen.
    private static (Vector3 From, Vector3 To, Vector3 HandFrom, Vector3 HandTo) SwordStroke(SwordCut cut, Vector3 hand) => cut switch
    {
        SwordCut.Horizontal => (Vector3.Normalize(new(0.9f, 0.3f, -0.35f)), Vector3.Normalize(new(-0.85f, 0.35f, -0.5f)), new(0.04f, 0.12f, 0.05f), new(-0.08f, 0.16f, -0.12f)),
        SwordCut.Backhand => (Vector3.Normalize(new(-0.85f, 0.4f, -0.5f)), Vector3.Normalize(new(0.9f, 0.25f, -0.35f)), new(-0.08f, 0.16f, -0.1f), new(0.04f, 0.12f, 0.04f)),
        SwordCut.Overhead => (Vector3.Normalize(new(0.3f, 0.95f, 0.1f)), Vector3.Normalize(new(-0.5f, 0.05f, -0.85f)), new(0f, 0.2f, 0.08f), new(-0.08f, 0.08f, -0.15f)),
        SwordCut.Stab => (Vector3.Normalize(new Vector3(0f, 0.1f, -2.2f) - hand), Vector3.Normalize(new Vector3(0f, 0.1f, -3f) - hand), new(0.03f, 0.06f, 0.2f), new(-0.08f, 0.16f, -0.32f)),
        _ => (Vector3.Normalize(new(0.75f, 0.75f, -0.05f)), Vector3.Normalize(new(-0.7f, 0.0f, -0.7f)), new(0.02f, 0.18f, 0.05f), new(-0.08f, 0.1f, -0.12f)),
    };
    private const float StrokeStart = 0.18f, StrokeEnd = 0.52f, StrokeBack = 0.58f; // (of the stroke, 0.4 on impact)

    // The shortest turn from one direction to another.
    private static Quaternion Between(Vector3 from, Vector3 to)
    {
        var axis = Vector3.Cross(from, to);
        return Quaternion.Normalize(new Quaternion(axis, 1f + Vector3.Dot(from, to)));
    }

    // How the sword and the axe lean through the eyes, as from behind (radians: out to the right, down ahead).
    private const float SwordLeanOut = 0.3f, SwordLeanAhead = 0.55f, AxeLeanOut = 0.55f, AxeLeanDown = 0.45f; // (the sword's point ahead and a little to the right, the user asked)

    // The buildings' lamps (Building.Lamp): the lantern carried, as big, standing on its foot; lit, its glass shines
    // and it lights the room as the lantern in the hand does.
    private const float LampDrawn = 60f; // (metres: past this it is neither drawn nor lit, LampLit)
    private Matrix4x4 LampPlaced(Vector3 foot) => Matrix4x4.CreateScale(_cat.UnitScale * LanternSize) * Matrix4x4.CreateTranslation(foot);

    private void DrawLamps(Shader shader)
    {
        foreach (var b in _scene.Buildings)
            for (int i = 0; i < b.Lamps.Count; i++)
                if (Vector3.Distance(b.Lamps[i], _player.Position) < LampDrawn)
                    (b.LampLit(i) ? _lantern : _lanternDark).Draw(shader, LampPlaced(b.Lamps[i]));
    }

    // (The lights cast no shadows: each lamp's stays in its room, Building.LampRoom. The few that light are those the view can see, nearest the
    // eye first: until 2 November 2026 the nearest to the player, even behind, cut off past 40 then 90 m, and the user saw the light round the
    // torches go out walking away. A light fades over the last LightFade of its reach, and, past MostLamps, the farthest taken fade out as the
    // first left out comes within RankFade of them, so none goes out at once. The rest of the 32 are the world's.)
    private const int MostLamps = 28; // (12 until 3 November 2026: of a hamlet's twenty torches those past the twelfth went dark, "vedo spegnersi improvvisamente l'illuminazione attorno alle fiaccole")
    private static readonly Vector3 TorchLight = new(1.75f, 0.88f, 0.36f); // (2.7, 1.35, 0.55 until 2 November 2026: "rendi meno forte la luce delle fiaccole")
    private const float TorchRadius = 10f;
    private static readonly Vector3 HearthLight = new(2.2f, 1.0f, 0.38f);
    private const float HearthRadius = 7f;
    private readonly List<(float Away, PointLight Light)> _lampsNear = new();
    private const float LampLit = 60f, TorchLit = 250f, LightFade = 0.35f, RankFade = 4f;
    private static float Faded(float away, float reach) => Math.Clamp((reach - away) / (reach * LightFade), 0f, 1f);
    private void LampLights(List<PointLight> into, Vector3 eye, Vector3 look, float aspect)
    {
        // (Whether a light's sphere comes into the view: within the cone round the view's diagonal, widened by the sphere.)
        float halfView = MathF.Atan(MathF.Tan(ViewAngle / 2f) * MathF.Sqrt(1f + aspect * aspect));
        bool Seen(Vector3 at, float radius)
        {
            var to = at - eye;
            float d = to.Length();
            if (d <= radius) return true;
            float angle = MathF.Acos(Math.Clamp(Vector3.Dot(to / d, look), -1f, 1f));
            return angle < halfView + MathF.Asin(Math.Min(radius / d, 1f));
        }
        _lampsNear.Clear();
        foreach (var b in _scene.Buildings)
            for (int i = 0; i < b.Lamps.Count; i++)
            {
                if (!b.LampLit(i)) continue;
                var at = Vector3.Transform(new Vector3(0f, LanternFlame, 0f), LampPlaced(b.Lamps[i]));
                float away = Vector3.Distance(at, eye);
                if (away >= LampLit || !Seen(at, LanternRadius)) continue;
                var (min, max) = b.LampRoom(i);
                _lampsNear.Add((away, new PointLight(at, LanternLight * Faded(away, LampLit), LanternRadius, min, max)));
            }
        // (The torches' stays out of their building's rooms: the box inside out. Out of doors, they light from far.)
        foreach (var b in _scene.Buildings)
            foreach (var t in b.Torches)
            {
                if (!t.Lit) continue;
                if (t.Flue is not null)
                {
                    // (A hearth's fire lights its own rooms, as a lamp: the box the right way round.)
                    var fire = t.Head + new Vector3(0f, 0.35f, 0f);
                    float off = Vector3.Distance(fire, eye);
                    if (off >= LampLit || !Seen(fire, HearthRadius)) continue;
                    float flame = 0.85f + 0.15f * MathF.Sin((float)_time * 9f + t.Head.X) * MathF.Sin((float)_time * 5.7f + t.Head.Z);
                    _lampsNear.Add((off, new PointLight(fire, HearthLight * flame * Faded(off, LampLit), HearthRadius, b.RoomBox.Min, b.RoomBox.Max)));
                    continue;
                }
                var at = t.Head + new Vector3(0f, 0.2f, 0f);
                float away = Vector3.Distance(at, eye);
                if (away >= TorchLit || !Seen(at, TorchRadius)) continue;
                float flicker = 0.9f + 0.1f * MathF.Sin((float)_time * 11f + t.Head.X) * MathF.Sin((float)_time * 7.3f + t.Head.Z);
                _lampsNear.Add((away, new PointLight(at, TorchLight * flicker * Faded(away, TorchLit), TorchRadius, b.RoomBox.Max, b.RoomBox.Min)));
            }
        _lampsNear.Sort((a, b) => a.Away.CompareTo(b.Away));
        float cut = _lampsNear.Count > MostLamps ? _lampsNear[MostLamps].Away : float.MaxValue;
        for (int i = Math.Min(_lampsNear.Count, MostLamps) - 1; i >= 0; i--)
        {
            var (away, light) = _lampsNear[i];
            into.Insert(0, light with { Color = light.Color * Math.Clamp((cut - away) / RankFade, 0f, 1f) });
        }
        if (HeldTorch) into.Insert(0, new PointLight(TorchFireAt() + new Vector3(0f, 0.15f, 0f), TorchLight * (0.9f + 0.1f * MathF.Sin((float)_time * 11f)), TorchRadius));
    }

    /// <summary>The lantern in the left hand through the eyes: on the left, half in sight, swinging with the steps and the turns.</summary>
    private Matrix4x4 LanternThroughEyes()
    {
        var swing = LanternSwing;
        return Matrix4x4.CreateTranslation(0f, -LanternHandle, 0f) * Matrix4x4.CreateScale(_cat.UnitScale * FirstViewSize * LanternSize * LanternInEyesSize)
            * Matrix4x4.CreateRotationX(-swing.X * 0.6f) * Matrix4x4.CreateRotationZ(swing.Y - Sway.X * 2f)
            * Matrix4x4.CreateTranslation(LeftLanternInEyes + LanternSway) * _viewWorld;
    }

    // Where the lantern's handle is through the eyes (the eye's frame), and the hand holding it.
    private static readonly Vector3 LanternInEyes = new(0.56f, 0.02f, -0.7f); // (toward the corner: half of it in sight, the user asked; in the right hand, as it was)
    private static readonly Vector3 LeftLanternInEyes = new(-LanternInEyes.X, -0.2f, LanternInEyes.Z); // (in the left hand since 15 October 2026; lower, little of it in sight, as from behind)
    private const float StowDrop = 0.8f; // (how far down what is held goes, through the eyes, to change it)
    private const float LanternInEyesSize = 0.765f; // (of the lantern in the hand: bigger through the eyes, the user asked; 0.6 at first)
    // The character's own right arm holding it (SkinnedAnimalRenderer.DrawArm: the hand at the
    // handle, the arm running back down to the corner of the screen, tilted ArmDown and turned ArmAside).
    private const float ArmDown = 0.4f, ArmAside = 0.3f; // (the arm comes back nearly straight toward the eye, so that little more than the hand shows)
    private const float ArmThick = 1.15f, ArmLong = 1.7f; // (the model's arm is thin for a hand seen so near: thicker round, and long enough that its cut end is off the screen)
    private static readonly Vector3 ArmGrip = new(0.02f, 0.04f, 0f); // (where the hand is, from the handle)

    /// <summary>How far what is held through the eyes is moved by the steps, the breath and the turns (the eye's frame, metres).</summary>
    private Vector3 Sway
    {
        get
        {
            float s = MathF.Sin(_bobPhase), breath = Breath * MathF.Sin((float)_time * 1.7f);
            float turnX = Math.Clamp(MathF.IEEERemainder(_player.Yaw - _lagYaw, MathF.Tau) * LagReach, -LagMost, LagMost); // (turning left, what is held is left behind to the right)
            float turnY = Math.Clamp((_lagPitch - _player.Pitch) * LagReach, -LagMost, LagMost);
            return new Vector3(BobSide * s * _bobWeight + turnX, -BobUp * MathF.Abs(s) * _bobWeight + breath + turnY, 0f);
        }
    }

    /// <summary>The right hand's: the sway, and a change: what was held goes down out of sight in the first half, what is taken comes up in the second.</summary>
    private Vector3 HeldSway
    {
        get
        {
            float stow = (float)(_time - _stowSince) / StowSeconds, down = 0f;
            if (stow is >= 0f and < 1f)
            {
                float t = Math.Clamp(1f - MathF.Abs(stow - 0.5f) * 2f, 0f, 1f);
                down = StowDrop * t * t * (3f - 2f * t);
            }
            return Sway - new Vector3(0f, down, 0f);
        }
    }

    /// <summary>The left hand's: the sway, and the lantern coming up when taken and going down when put away; a change in the right hand leaves it where it is.</summary>
    private Vector3 LanternSway => Sway - new Vector3(0f, StowDrop * (1f - _lanternUp * _lanternUp * (3f - 2f * _lanternUp)), 0f);

    /// <summary>
    /// The way the view looks from <paramref name="eye"/>. It aims at the character. Looking up,
    /// the camera first swings down behind it, as ever; past CameraPitchStop it stays where it is
    /// and the view itself tilts up, by exactly as much as the player looks higher: the same feel
    /// of the mouse all the way to the sky. (A first version turned the view toward the sky over a
    /// narrow range, some sixty degrees for twenty of the mouse: a small move upward left the
    /// horizon for the stars.)
    /// </summary>
    private Vector3 ViewLook(Vector3 eye)
    {
        // (The camera lifted over the head by a wall behind looks ahead of the character, not down at it.)
        float ahead = LiftAhead * Math.Clamp(_shownLift, 0f, 1f);
        var look = Vector3.Normalize(_player.VisualPosition + new Vector3(0, 0.55f, 0) + Vector3.Normalize(CameraLook with { Y = 0f }) * ahead - eye);
        if (_aiming > 0f)
        {
            Vector3 flat = Vector3.Normalize(CameraLook with { Y = 0f });
            Vector3 aim = Vector3.Normalize(_player.VisualPosition + new Vector3(0f, AimHeight, 0f) + flat * AimAhead - eye);
            // The middle of the screen (the cross, and the blow along it) never on the character:
            // never under the line from the eye over its head, however high the player looks.
            Vector3 overHead = Vector3.Normalize(_player.VisualPosition + new Vector3(0f, AimClearHead, 0f) - eye);
            float least = MathF.Asin(Math.Clamp(overHead.Y, -1f, 1f)) + AimClearAngle;
            float rise = MathF.Asin(Math.Clamp(aim.Y, -1f, 1f));
            if (rise < least)
            {
                var level = Vector3.Normalize(aim with { Y = 0f });
                aim = level * MathF.Cos(least) + new Vector3(0f, MathF.Sin(least), 0f);
            }
            // (The aimed way, kept over the head, blended in whole: the limit applied to the blend
            // instead made the view jump the moment the blend reached nothing, going into the water.)
            look = Vector3.Normalize(Vector3.Lerp(look, aim, AimingEased));
        }
        if (CameraPitch > CameraPitchStop)
        {
            float tilt = MathF.Min(MathF.Asin(Math.Clamp(look.Y, -1f, 1f)) + CameraPitch - CameraPitchStop, 1.5f);
            float yaw = MathF.Atan2(look.Z, look.X);
            look = new Vector3(MathF.Cos(tilt) * MathF.Cos(yaw), MathF.Sin(tilt), MathF.Cos(tilt) * MathF.Sin(yaw));
        }
        // Under cover the view glides to the eyes and looks the way the player does.
        if (_firstView > 0f) look = Vector3.Normalize(Vector3.Lerp(look, _player.LookDirection, FirstViewEased));
        // Into the bow's sight: at the point that was under the cross, wherever the eye is on its way.
        if (_wasScoping && _scopeReach > 0.3f)
        {
            var toward = EyesAt + _player.LookDirection * _scopeReach - eye;
            if (toward.LengthSquared() > 1e-4f) look = Vector3.Normalize(toward);
        }
        return look;
    }

    private const float GroundSmoothClear = 0.85f;
    private const float CameraLift = 1.2f; // how far the camera rises over ground behind the cat
    // How far behind and over the target the camera stands at zoom 1 (24 October 2026: 2.2 m behind,
    // "più visibile il personaggio e non venga facilmente sporcato dal menu": farther, the character
    // is smaller and its feet higher, clear of the bar at the bottom; the zoom's range stays as it was;
    // 25 October 2026, with a screenshot of the view he wanted at the start: one notch of Ctrl + wheel
    // farther, 2.8 and 1.5 times exp(CameraZoomStep)).
    private const float CameraBack = 3.157f, CameraUp = 1.691f;
    private const float MinCameraZoom = 0.4825f, MaxCameraZoom = 2.226f; // (about 1.7 m to 8 m from the target, as 0.65 and 3 were at 2.2 m behind)
    private const float CameraZoomStep = 0.12f; // per notch of the wheel

    /// <summary>The point of the character the camera behind it aims at (the middle of the screen).</summary>
    private Vector3 CameraTarget => _player.VisualPosition + new Vector3(0f, 0.55f, 0f);

    // In a room (the tower's: Tower.Indoors) the camera comes close behind, the body still in sight
    // ("non devo entrare proprio in prima persona ma quasi. Voglio ancora vedere il mio corpo",
    // 26 October 2026; going to the eyes was tried first, the same day).
    private const float IndoorZoom = 0.5f, IndoorSeconds = 0.6f;
    private float IndoorEased => _inRoom * _inRoom * (3f - 2f * _inRoom);
    // Against what stands behind (the same day: "se sono vicino a un muro e ruoto la visuale non
    // devono esserci glitch o attraversamenti del mio corpo o della struttura"): the camera is a ball
    // of CameraProbe that stops short of walls (a point stopped at a wall still saw through it, the
    // near plane past the stone); pushed nearer the target than BodyGap it rises over the head
    // instead of entering the body (the boom lifted, BoomLift); and it comes in at once but goes back
    // out, and down, smoothly (_cameraReach, _cameraLift, kept by UpdateCamera), so no jumps.
    private const float CameraProbe = 0.14f, BodyGap = 1.4f, MostLift = 1.5f, BoomStep = 0.12f;
    private const float ReachBackRate = 4f, LiftBackRate = 3f;
    // (Lifted, the boom rises up to MostRise, all but straight up: backed against a tall wall there is no
    // room behind, only over the head; and the view looks ahead of the character by LiftAhead as the
    // lift grows, not down at its hood.)
    private const float MostRise = 1.5f, LiftAhead = 2.5f;
    private float _shownLift; // the lift of the camera last placed (ViewLook)

    private (Vector3 Way, float Length) Boom()
    {
        Vector3 boom = -CameraLook * CameraBack + new Vector3(0f, CameraUp, 0f);
        float length = boom.Length();
        return (boom / length, length * float.Lerp(_cameraZoom, IndoorZoom, IndoorEased));
    }

    // The boom turned up by `lift` (radians), keeping its heading.
    private static Vector3 Lifted(Vector3 way, float lift)
    {
        if (lift <= 0f) return way;
        float rise = MathF.Min(MathF.Asin(Math.Clamp(way.Y, -1f, 1f)) + lift, MostRise), heading = MathF.Atan2(way.Z, way.X);
        return new(MathF.Cos(rise) * MathF.Cos(heading), MathF.Sin(rise), MathF.Cos(rise) * MathF.Sin(heading));
    }

    // How far the boom must be lifted for the camera to stay BodyGap from the target (none if it can).
    private float BoomLift(Vector3 target, Vector3 way, float length)
    {
        float need = MathF.Min(BodyGap, length);
        if (BoomEnd(target, way, length, out _) >= need - 1e-3f) return 0f;
        float low = 0f;
        for (float lift = 0.1f; lift <= MostLift + 1e-3f; lift += 0.1f)
        {
            if (BoomEnd(target, Lifted(way, lift), length, out _) < need - 1e-3f) { low = lift; continue; }
            float high = lift;
            for (int i = 0; i < 5; i++)
            {
                float mid = (low + high) / 2f;
                if (BoomEnd(target, Lifted(way, mid), length, out _) >= need - 1e-3f) high = mid; else low = mid;
            }
            return high;
        }
        return MostLift;
    }

    /// <summary>Once an update: the camera's reach and lift follow what is behind (in at once, back out slowly), and the room's close view.</summary>
    private void UpdateCamera(float dt, bool indoors)
    {
        _inRoom = Math.Clamp(_inRoom + (indoors ? dt : -dt) / IndoorSeconds, 0f, 1f);
        var (way, length) = Boom();
        Vector3 target = CameraTarget;
        float lift = BoomLift(target, way, length);
        _cameraLift = lift >= _cameraLift ? lift : float.Lerp(_cameraLift, lift, 1f - MathF.Exp(-LiftBackRate * dt));
        float reach = BoomEnd(target, Lifted(way, MathF.Max(lift, _cameraLift)), length, out _);
        _cameraReach = reach <= _cameraReach ? reach : float.Lerp(_cameraReach, reach, 1f - MathF.Exp(-ReachBackRate * dt));
    }

    private Vector3 CatCameraEye()
    {
        Vector3 target = CameraTarget;
        var (way, length) = Boom();
        // (Lifted and reaching as far as wanted now or as the last updates left it, whichever is
        // nearer the wall: turning between two updates never takes it through.)
        float lift = MathF.Max(BoomLift(target, way, length), _cameraLift);
        _shownLift = lift;
        BoomEnd(target, Lifted(way, lift), MathF.Min(length, MathF.Max(_cameraReach, 0.05f)), out var eye);
        return eye;
    }

    // From the target out along `way` up to `length`: how far the camera goes clear, and where it ends.
    private float BoomEnd(Vector3 target, Vector3 way, float length, out Vector3 last)
    {
        // Start a little way out and above: an eye left on the target itself has no direction to
        // look in (the frame came out black with a step right behind the cat).
        last = target - CameraLook * 0.3f + new Vector3(0f, 0.35f, 0f);
        float reached = 0f;
        int samples = Math.Max(1, (int)MathF.Ceiling(length / BoomStep));
        var probe = new Vector3(CameraProbe);
        for (int i = 1; i <= samples; i++)
        {
            float along = length * i / samples;
            Vector3 point = target + way * along;
            // Low ground in the way (a step, a bank) lifts the camera over it; only a wall stops it.
            float clear = _scene.CameraGround.Height(point.X, point.Z, point.Y + 0.1f, 0f) + 0.25f;
            if (clear - point.Y > CameraLift) break;
            // The camera must not feel the steps of the ground: it keeps over the smooth surface the
            // tiles are cut from (GroundSmoothClear above it clears their half-metre steps, and the
            // thick of the grass), which has no edges to jump at; the stepped ground itself counts
            // only where it still stands higher (a steep bank, blocks).
            point.Y = MathF.Max(point.Y, MathF.Max(clear, _terrainField.SmoothHeight(point.X, point.Z) + GroundSmoothClear));
            if (_scene.CameraGround.Blocked(point - probe, point + probe)) break;
            (last, reached) = (point, along);
        }
        return reached;
    }

    // Ctrl+S: the frame being drawn is saved as a PNG once finished (everything seen, the interface
    // too); and the debug screenshots (ALONE_SHOT), after which the game closes.
    private readonly FrameShots _shots = new("Alone");

    private void SaveScreenshot(int width, int height)
    {
        var (close, saved) = _shots.AfterFrame(_gl, width, height, _time, LogHud);
        if (saved is not null) Toast("Screenshot salvato", new Vector4(0.8f, 1f, 0.9f, 1f));
        if (close) _window.Close();
    }

}
