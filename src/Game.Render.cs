using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using Shader = Alone.Rendering.Shader;

namespace Alone;

// Drawing a frame: the passes in order, the glass, the lights and the shaders' uniforms.
public sealed partial class Game
{
    private static readonly bool CheckGroundMap = Environment.GetEnvironmentVariable("ALONE_CHECK") == "groundmap";
    private const float GroundMapTolerance = 0.025f;

    // The small waves on the water (RippleSim): every RipplerRefresh seconds the reed clumps,
    // lotus and blocks standing in the water within RippleRange (the nearest MaxRipplers) are
    // gathered; each bobs gently, sending rings out, and the player wading or swimming pushes the
    // water as they go (a wake, a V when faster than the waves), and bobs a little keeping still.
    private const int MaxRipplers = 40;
    private const float RippleRange = 30f, RipplerRefresh = 0.2f;
    // The swimmer's strokes push the water up and down (StrokeRate a second), harder the faster
    // they go; the reeds and lotus bob at RingRate, each in its own phase. Neither takes water away.
    private const float WakePush = 0.3f, WakeRadius = 0.25f, BobPush = 0.05f, RingPush = 0.25f, StrokeRate = 9.5f, RingRate = 11f;
    private readonly Vector4[] _ripplers = new Vector4[MaxRipplers];
    private readonly Vector4[] _rippleSources = new Vector4[RippleSim.MaxSources];
    private readonly float[] _rippleFoam = new float[RippleSim.MaxSources];
    // Swimming, small patches of white foam are left behind (FoamRate per second for each metre a
    // second over FoamFrom, half a metre behind), fading as the swimmer goes on.
    private const float FoamRate = 2.2f, FoamFrom = 0.6f, FoamRadius = 0.45f;
    private readonly List<(float Distance, Vector4 Rippler)> _rippleScratch = new();
    private int _ripplerCount;
    private double _ripplersAt = double.NegativeInfinity;
    private bool _inWater;
    // Debug (ALONE_WAKE_TEST=1): something swims round in a circle ahead of the player, to watch the wake.
    private static readonly bool WakeTest = Environment.GetEnvironmentVariable("ALONE_WAKE_TEST") == "1";

    private void UpdateRipples()
    {
        if (_time - _ripplersAt >= RipplerRefresh)
        {
            _rippleScratch.Clear();
            _treeField.WaterRipplers(_player.Position, RippleRange, _rippleScratch);
            // Blocks standing in the water, through its surface.
            var center = new Vector2(_player.Position.X, _player.Position.Z);
            foreach (var (block, _) in _blocks.All)
            {
                if (block.Bottom >= TerrainField.WaterLevel || block.Top <= TerrainField.WaterLevel) continue;
                var c = new Vector2(block.X + 0.5f, block.Z + 0.5f);
                float d = Vector2.Distance(c, center);
                if (d < RippleRange) _rippleScratch.Add((d, new Vector4(c.X, c.Y, 0.6f, (block.X * 7 + block.Z * 13) % 40)));
            }
            _rippleScratch.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            _ripplerCount = Math.Min(MaxRipplers, _rippleScratch.Count);
            for (int i = 0; i < _ripplerCount; i++) _ripplers[i] = _rippleScratch[i].Rippler;
            _ripplersAt = _time;
        }
        _inWater = _player.Position.Y < TerrainField.WaterLevel - 0.1f;
    }

    // What pushes the water this frame (x, z, radius, push per second), for RippleSim.Step, and
    // the foam each leaves (_rippleFoam, per second).
    private int RippleSources()
    {
        int n = 0;
        Array.Clear(_rippleFoam);
        float t = (float)_time;
        for (int i = 0; i < _ripplerCount && n < _rippleSources.Length - 2; i++)
        {
            // Each bobs at its own pace (its phase; reed clumps have it negative).
            var r = _ripplers[i];
            float phase = MathF.Abs(r.W);
            _rippleSources[n++] = new Vector4(r.X, r.Y, MathF.Max(r.Z * 0.6f, 0.15f), RingPush * MathF.Sin(t * (RingRate + phase % 2f) + phase));
        }
        if (_inWater)
        {
            var v = new Vector2(_player.Velocity.X, _player.Velocity.Z);
            float speed = v.Length();
            var feet = new Vector2(_player.Position.X, _player.Position.Z);
            _rippleSources[n++] = new Vector4(feet, WakeRadius,
                (WakePush * speed + BobPush * MathF.Max(0f, 1f - speed)) * MathF.Sin(t * StrokeRate));
            if (speed > FoamFrom)
            {
                _rippleSources[n] = new Vector4(feet - v / speed * 0.5f, FoamRadius, 0f);
                _rippleFoam[n++] = FoamRate * (speed - FoamFrom);
            }
        }
        if (WakeTest)
        {
            var look = _player.LookDirection;
            var ahead = new Vector2(_player.Position.X, _player.Position.Z) + Vector2.Normalize(new Vector2(look.X, look.Z)) * 14f;
            float a = t * 0.45f; // 3 m/s round a circle of 6.5 m
            var p = ahead + new Vector2(MathF.Cos(a), MathF.Sin(a)) * 6.5f;
            _rippleSources[n++] = new Vector4(p.X, p.Y, WakeRadius, WakePush * 3f * MathF.Sin(t * StrokeRate));
            var behind = p - new Vector2(-MathF.Sin(a), MathF.Cos(a)) * 0.5f; // (it goes round anticlockwise)
            _rippleSources[n] = new Vector4(behind.X, behind.Y, FoamRadius, 0f);
            _rippleFoam[n++] = FoamRate * (3f - FoamFrom);
        }
        return n;
    }

    private void OnRender(double deltaTime)
    {
        _frames++;
        _shotClock += deltaTime;
        var size = _window.FramebufferSize;
        if (size.X == 0 || size.Y == 0) return; // minimised

        var eye = ViewEye();
        var look = ViewLook(eye);
        var view = Matrix4x4.CreateLookAt(eye, eye + look, Vector3.UnitY);
        Matrix4x4.Invert(view, out _viewWorld);
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(ViewAngle, (float)size.X / size.Y, NearPlane, FarPlane);
        _viewProjection = view * projection;

        _profiler.BeginFrame();
        // The terrain's slow materials around the camera (redrawn only after moving far).
        _groundMap.Update(eye);
        if (CheckGroundMap)
        {
            // Debug (ALONE_CHECK=groundmap): the GPU's ground map against its C# mirror, then quit
            // (exit code 1 if they differ by more than GroundMapTolerance).
            var (worst, compared) = _groundMap.CompareWithMirror();
            Console.WriteLine($"Mappa del suolo: {compared} texel confrontati, differenza massima {worst.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture)} (tolleranza {GroundMapTolerance})");
            Environment.ExitCode = worst <= GroundMapTolerance ? 0 : 1;
            _window.Close();
            return;
        }

        // While the opening's black covers the whole screen the world is not drawn at all: it
        // could not be seen, and drawing it while it is being built took the frames down to a
        // few a second, so the title's glow stuttered. Just the title.
        if (OpeningOpaque)
        {
            _post.BeginScene();
            _gl.ClearColor(0f, 0f, 0f, 1f);
            _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
            DrawLoadingFade(_post.SceneWidth, _post.SceneHeight);
            _post.Finish(0f, 0f, 1f);
            _profiler.EndFrame();
            SaveScreenshot(size.X, size.Y);
            return;
        }
        _profiler.Section("ombre");
        var atmosphere = _dayCycle.Sample();
        float time = (float)_time;
        _lightCount = CollectLights(eye);
        var shadowCenter = _player.Position;
        if (On("shadow")) _shadowMap.Render(shadowCenter, atmosphere.LightDirection, time, () =>
        {
            _terrain.DrawNear(shadowCenter, ShadowMap.Radius * 1.5f);
            _shadowMap.SetInstanced(true);
            _trees.DrawShadowCasters();
            _shadowMap.SetInstanced(false);
            _shadowMap.SetCasterModel(Matrix4x4.Identity);
            _blockRenderer.Draw(new Frustum(_shadowMap.LightViewProjection));
            _chickenRenderer.DrawShadow(_shadowMap.LightViewProjection, time); // remaining casters bind their own shaders
            _cat.DrawShadow(_shadowMap.LightViewProjection, CatFeet, _catHeading);
            HeldModel?.Draw(_cat.BeginShadow(_shadowMap.LightViewProjection), HeldPlaced(CatFeet));
            if (LanternShown) _lantern.Draw(_cat.BeginShadow(_shadowMap.LightViewProjection), LanternPlaced(CatFeet));
            foreach (var (herds, model) in Herds)
            {
                if (herds.All.Count == 0) continue;
                var herdShadow = model.BeginShadow(_shadowMap.LightViewProjection);
                foreach (var pig in herds.All)
                    if (Vector3.DistanceSquared(pig.Position, shadowCenter) < ShadowMap.Radius * ShadowMap.Radius)
                        model.DrawAt(herdShadow, pig.Position, pig.Heading, pig.Scale, pig.Walk, pig.Run, pig.Stride, pig.Eat, pig.EatClip);
            }
        });
        // Everything from here to the post-process goes into the HDR scene buffer.
        _post.BeginScene();
        _gl.Clear(ClearBufferMask.DepthBufferBit); // the sky covers every pixel
        _cloudNoise.Bind(SkyRenderer.CloudNoiseUnit);
        _indoor.Bind();
        _groundMap.Bind();
        var skyView = Matrix4x4.CreateLookAt(Vector3.Zero, look, Vector3.UnitY);
        var skyViewProjection = skyView * projection;

        // Nearest and most covering first: the trees and the grass fill the depth buffer, so the
        // terrain under them is rejected before its costly shading (in a meadow that took the
        // terrain from ~1.9 to ~0.3 ms at 1080p).
        _shadowMap.Bind(0);
        _profiler.Section("alberi");
        SetWorldUniforms(_treeShader, view * projection, eye, atmosphere, time);
        // The lotus ride the swell, read from the same sea floor map as the water.
        _seaFloor.Bind();
        _treeShader.Set("uSeaFloor", SeaFloorMap.Unit);
        _treeShader.Set("uSeaFloorOrigin", float.IsNaN(_seaFloor.Origin.X) ? new Vector2(1e9f) : _seaFloor.Origin);
        _treeShader.Set("uSeaFloorExtent", SeaFloorMap.Extent);
        _treeShader.Set("uWaterLevel", TerrainField.WaterLevel);
        _treeShader.Set("uWalker", _player.Position);
        var plantPath = PlantPath();
        _treeShader.Set("uPathCount", plantPath.Length);
        _treeShader.Set("uPath", plantPath);
        _treeShader.Set("uPathSwing", _plantSwing.AsSpan(0, plantPath.Length));
        if (On("trees")) _trees.Draw(look, ViewAngle, (float)size.X / size.Y, floating: f => _treeShader.Set("uFloat", f ? 1f : 0f),
            bending: v =>
            {
                _treeShader.Set("uBend", v >= 0 ? 1f : 0f);
                // (Reeds stay down a moment and rise slowly; flowers spring up at once and sway.)
                _treeShader.Set("uSpring", v >= 0 && v != TreeModels.VariantOf(TreeModels.Decoration.Reeds) ? 1f : 0f);
            });

        // Grass blades are seen from both sides.
        _profiler.Section("erba");
        SetWorldUniforms(_grassShader, view * projection, eye, atmosphere, time);
        _grassShader.Set("uGrassRadius", GrassRenderer.Radius);
        _gl.Disable(EnableCap.CullFace);
        if (On("grass")) _grass.Draw(eye, view * projection, _grassShader, _player.Position, GrassTrail(), _chickens.All);
        _gl.Enable(EnableCap.CullFace);

        _profiler.Section("terreno");
        SetWorldUniforms(_terrainShader, view * projection, eye, atmosphere, time);
        _terrainShader.Set("uGroundHay", GroundHayTexture.Unit);
        _terrainShader.Set("uGroundHayMetres", GroundHayTexture.Metres);
        _groundHay.Bind();
        if (On("terrain")) _terrain.Draw(view * projection);

        _profiler.Section("creature+blocchi");
        // Butterflies, birds and fish (fish before the water, which then refracts them).
        SetWorldUniforms(_creatureShader, view * projection, eye, atmosphere, time);
        _creatureRenderer.Draw(_creatureShader);
        // The chickens.
        SetWorldUniforms(_chickenShader, view * projection, eye, atmosphere, time);
        _chickenShader.Set("uGlass", 0f);
        _chickenShader.Set("uSnowless", 0f);
        _chickenRenderer.Draw(_chickenShader);

        // The prototype's playable cat uses the same lighting and depth as other objects.
        SetWorldUniforms(_objectShader, view * projection, eye, atmosphere, time);
        _objectShader.Set("uGlass", 0f);
        _objectShader.Set("uSnowless", 0f);
        var feet = CatFeet + new Vector3(0f, HeldHop is { Length: > 2 } ? HeldHop[2] : 0f, 0f);
        var handView = view * Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView, (float)size.X / size.Y, NearPlane, FarPlane);
        if (!ThroughEyes)
        {
            _cat.Draw(_objectShader, feet, _catHeading);
            HeldModel?.Draw(_objectShader, HeldPlaced(feet));
            if (LanternShown) _lantern.Draw(_objectShader, LanternPlaced(feet));
        }
        else
        {
            // (Over everything, as Minecraft draws the hand: in a narrow passage it would be in the wall.
            // And with a view of its own, as Minecraft's: the world's wider angle through the eyes
            // would shrink what is held and push it to the corner.)
            _gl.DepthRange(0.0, 0.02);
            _objectShader.Set("uViewProj", handView);
            if (HeldModel is { } held) held.Draw(_objectShader, HeldThroughEyes(held));
            if (LanternShown)
            {
                // The lantern on the left, in the character's own left hand: the right arm's mesh mirrored.
                _lantern.Draw(_objectShader, LanternThroughEyes());
                _gl.Disable(EnableCap.CullFace); // (mirrored, its faces turn the other way)
                _cat.DrawArm(_objectShader, Matrix4x4.CreateScale(ArmThick, ArmThick, ArmLong) * Matrix4x4.CreateRotationX(ArmDown) * Matrix4x4.CreateRotationY(ArmAside)
                    * Matrix4x4.CreateScale(-1f, 1f, 1f) * Matrix4x4.CreateTranslation(LeftLanternInEyes + ArmGrip with { X = -ArmGrip.X } + HeldSway) * _viewWorld);
                _gl.Enable(EnableCap.CullFace);
            }
            _objectShader.Set("uViewProj", view * projection);
            _gl.DepthRange(0.0, 1.0);
        }
        // The herds (pigs, rabbits, chicks): the same pack's models, one pose each.
        foreach (var (herds, model) in Herds)
        foreach (var pig in herds.All)
            model.DrawAt(_objectShader, pig.Position, pig.Heading, pig.Scale, pig.Walk, pig.Run, pig.Stride, pig.Eat, pig.EatClip);

        // What the player built (and the rock spires): crystal blocks glow steadily.
        // (The blocks with their materials' pictures; the far spires, plain, with the object shader.)
        var inView = new Frustum(view * projection);
        SetWorldUniforms(_blockShader, view * projection, eye, atmosphere, time);
        _blockAtlas.Bind();
        _blockShader.Set("uBlockAtlas", BlockAtlas.Unit);
        _blockRenderer.Draw(inView);
        SetWorldUniforms(_objectShader, view * projection, eye, atmosphere, time);
        _objectShader.Set("uModel", Matrix4x4.Identity);
        _blockRenderer.DrawFar(_blocks, inView);

        // Chips and cubes of material (the object fragment shader, with the cube vertex shader).
        _cubeList.Clear();
        _debris.Collect(_cubeList, time);
        _fruits.Collect(_treeField, _terrainField, eye, _cubeList, time);
        _walkers.Collect(_cubeList, time);
        if (HeldMaterial is { } material)
        {
            float shrink = ThroughEyes ? 1f : StowSize;
            if (ThroughEyes)
            {
                _heldCube.Clear();
                var at = Vector3.Transform(BlockInEyes + HeldSway, _viewWorld);
                var turn = Quaternion.CreateFromRotationMatrix(_viewWorld) * Quaternion.CreateFromYawPitchRoll(0.6f, -0.15f, 0f);
                _heldCube.Add(new DebrisCube(Debris.ModelOf(material), at, turn, BlockInEyesSize, Vector3.One));
                SetWorldUniforms(_cubeShader, handView, eye, atmosphere, time);
                _cubeShader.Set("uGlass", 0f);
                _gl.DepthRange(0.0, 0.02);
                _cubes.Draw(_heldCube);
                _gl.DepthRange(0.0, 1.0);
            }
            else if (shrink > 0f)
            {
                var hand = _cat.Bone("handslot.r", feet, _catHeading).Translation;
                _cubeList.Add(new DebrisCube(Debris.ModelOf(material), hand + new Vector3(0f, HeldBlockSize * 0.3f, 0f),
                    Quaternion.CreateFromYawPitchRoll(MathF.PI / 2f - _catHeading, 0f, 0f), HeldBlockSize * shrink, Vector3.One));
            }
        }
        if (_cubeList.Count > 0)
        {
            SetWorldUniforms(_cubeShader, view * projection, eye, atmosphere, time);
            _cubes.Draw(_cubeList);
        }

        // A snapshot of the opaque scene: the water shows it beneath, the clouds read its depth.
        // (Taken before the sky: where the water covers the sky, it is deep enough to hide it.)
        _profiler.Section("copia");
        _post.SnapshotForWater(colorUnit: 3, depthUnit: 4);

        // The sky last, only where nothing covers it (see SkyRenderer), over the clouds ray-marched
        // at half resolution.
        _profiler.Section("nuvole");
        Matrix4x4.Invert(skyViewProjection, out var inverseSkyViewProj);
        bool underwater = eye.Y < TerrainField.WaterLevel;
        if (On("sky") && !underwater)
        {
            _sky.DrawClouds(inverseSkyViewProj, eye, (float)_dayCycle.Elapsed, atmosphere, time, depthUnit: 4, _post.SceneWidth, _post.SceneHeight);
            _post.BindScene();
        }
        _profiler.Section("cielo");
        if (On("sky")) _sky.Draw(inverseSkyViewProj, eye, (float)_dayCycle.Elapsed, atmosphere, time);

        // The water, over the snapshot, mirroring the sky's smooth layers from a small map.
        _profiler.Section("acqua");
        if (On("water"))
        {
            _sky.DrawLayers(atmosphere, time, (float)_dayCycle.Elapsed);
            if (On("ripples") && !Paused)
            {
                int sources = RippleSources();
                _rippleSim.Step(eye, (float)deltaTime, _rippleSources.AsSpan(0, sources), _rippleFoam.AsSpan(0, sources));
            }
            _post.BindScene();
        }
        SetWorldUniforms(_waterShader, view * projection, eye, atmosphere, time);
        _waterShader.Set("uSkyLayers", SkyRenderer.LayersUnit);
        _waterShader.Set("uUnderColor", 3);
        _waterShader.Set("uUnderDepth", 4);
        _seaFloor.Bind();
        _waterShader.Set("uSeaFloor", SeaFloorMap.Unit);
        _waterShader.Set("uSeaFloorOrigin", float.IsNaN(_seaFloor.Origin.X) ? new Vector2(1e9f) : _seaFloor.Origin);
        _waterShader.Set("uSeaFloorExtent", SeaFloorMap.Extent);
        _waterShader.Set("uScreenSize", _post.SceneSize);
        _waterShader.Set("uNear", NearPlane);
        _waterShader.Set("uFar", FarPlane);
        _waterShader.Set("uWaterLevel", TerrainField.WaterLevel);
        _waterShader.Set("uRipples", RippleSim.Unit);
        _waterShader.Set("uRippleOrigin", _rippleSim.Origin);
        if (On("water")) _water.Draw();

        // Glass: glass blocks and the glass cubes lying around.
        _profiler.Section("vetro");
        // (The object and cube shaders keep this frame's world uniforms, set for the blocks and cubes.)
        _objectShader.Use();
        _objectShader.Set("uGlass", 1f);
        if (_cubeList.Count > 0)
        {
            _cubeShader.Use();
            _cubeShader.Set("uGlass", 1f);
        }
        BeginGlass();
        for (int side = 0; side < 2; side++)
        {
            _objectShader.Use();
            _blockRenderer.DrawGlass(new Frustum(view * projection));
            if (_cubeList.Count > 0)
            {
                _cubeShader.Use();
                _cubes.DrawGlass();
            }
            GlassBackFacesDone();
        }
        EndGlass();
        _objectShader.Use();
        _objectShader.Set("uGlass", 0f);
        if (_cubeList.Count > 0)
        {
            _cubeShader.Use();
            _cubeShader.Set("uGlass", 0f);
        }

        _profiler.Section("pulviscolo+pioggia");
        float heightAboveGround = eye.Y - _ground.Height(eye.X, eye.Z, eye.Y);
        float pointScale = _post.SceneHeight / (2f * MathF.Tan(ViewAngle / 2));
        _motes.Draw(view * projection, eye, atmosphere, time, heightAboveGround, pointScale, _indoor);
        if (eye.Y > TerrainField.WaterLevel) _rain.Draw(view * projection, eye, time, _weather.Rain, _weather.Storm, atmosphere.Night, pointScale, _indoor);
        if (eye.Y > TerrainField.WaterLevel) _snow.Draw(view * projection, eye, time, _weather.Snow, _weather.Blizzard, atmosphere.Night, pointScale, _indoor);

        // The first-person held item has no matching paw animation in the cat prototype.

        // The opening's title goes into the scene, so the bloom gives its letters a real glow.
        DrawLoadingFade(_post.SceneWidth, _post.SceneHeight);

        _profiler.Section("post");
        if (On("post")) _post.Finish(atmosphere.Night, MathF.Min(MathF.Max(_weather.Snow, _weather.SnowCover * 0.6f) + 0.2f * _weather.Blizzard, 1f), _blackShown);

        // (Not over the opening's black: the interface comes once it is over.)
        if (IntroOver)
        {
            DrawHud(size.X, size.Y);
        }
        _profiler.EndFrame();

        SaveScreenshot(size.X, size.Y);
    }

    /// <summary>Where the world is seen from: behind the character, or (under cover) on the way to its eyes and at them.</summary>
    private Vector3 ViewEye() => _firstView > 0f ? Vector3.Lerp(CatCameraEye(), EyesAt, FirstViewEased) : CatCameraEye();

    // What is held, seen through the eyes: how much bigger than in the hand, and how far up its handle its middle is (the model's units).
    private const float FirstViewSize = 1.5f, FirstViewGrip = 0.3f;
    private const float FirstViewLow = -0.98f, FirstViewLowAxe = -0.5f;
    // The sword is long: smaller through the eyes, lower and farther aside, its point in sight.
    private const float FirstViewSword = 0.8f, FirstViewLowSword = -0.62f, FirstViewSwordAside = 0.4f; // (how low the hand is in the eye's frame: Minecraft's -0.52 showed too much handle, the user said)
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
        float f = MathF.Sin(p * p * MathF.PI), f1 = MathF.Sin(MathF.Sqrt(p) * MathF.PI);
        float low = held == _axe ? FirstViewLowAxe : held == _sword ? FirstViewLowSword : FirstViewLow;
        if (held == _sword) size *= FirstViewSword;
        var lean = held == _sword ? Matrix4x4.CreateRotationX(-SwordLeanAhead) * Matrix4x4.CreateRotationZ(-SwordLeanOut)
            : held == _axe ? Matrix4x4.CreateRotationZ(-AxeLeanOut) * Matrix4x4.CreateRotationX(-AxeLeanDown) : Matrix4x4.Identity;
        var offset = new Vector3((held == _sword ? FirstViewSwordAside : 0.56f) - 0.4f * f1, low + 0.2f * MathF.Sin(MathF.Sqrt(p) * MathF.Tau), -0.72f - 0.2f * MathF.Sin(p * MathF.PI));
        return Matrix4x4.CreateTranslation(0f, -FirstViewGrip, 0f) * Matrix4x4.CreateRotationY(held == _pickaxe ? MathF.PI : 0f) * Matrix4x4.CreateScale(size) * Matrix4x4.CreateRotationZ(-45f * deg)
            * Matrix4x4.CreateRotationZ(25f * deg) * Matrix4x4.CreateRotationY(-90f * deg) * Matrix4x4.CreateTranslation(0.07f, 0.2f, 0.07f)
            * Matrix4x4.CreateRotationY(-45f * deg) * Matrix4x4.CreateRotationX(-80f * deg * f1) * Matrix4x4.CreateRotationZ(-20f * deg * f1) * Matrix4x4.CreateRotationY((45f - 20f * f) * deg)
            * lean * Matrix4x4.CreateTranslation(offset + HeldSway) * _viewWorld;
    }

    // How the sword and the axe lean through the eyes, as from behind (radians: out to the right, down ahead).
    private const float SwordLeanOut = 0.3f, SwordLeanAhead = 0.55f, AxeLeanOut = 0.55f, AxeLeanDown = 0.45f; // (the sword's point ahead and a little to the right, the user asked)

    /// <summary>The lantern in the left hand through the eyes: on the left, half in sight, swinging with the steps and the turns.</summary>
    private Matrix4x4 LanternThroughEyes()
    {
        var swing = LanternSwing;
        return Matrix4x4.CreateTranslation(0f, -LanternHandle, 0f) * Matrix4x4.CreateScale(_cat.UnitScale * FirstViewSize * LanternSize * LanternInEyesSize)
            * Matrix4x4.CreateRotationX(-swing.X * 0.6f) * Matrix4x4.CreateRotationZ(swing.Y - HeldSway.X * 2f)
            * Matrix4x4.CreateTranslation(LeftLanternInEyes + HeldSway) * _viewWorld;
    }

    // A block held, through the eyes: where (the eye's frame) and how big.
    private static readonly Vector3 BlockInEyes = new(0.42f, -0.36f, -0.7f);
    private const float BlockInEyesSize = 0.3f;
    private readonly List<DebrisCube> _heldCube = new();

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

    /// <summary>How far what is held through the eyes is moved by the sway (the eye's frame, metres).</summary>
    private Vector3 HeldSway
    {
        get
        {
            float s = MathF.Sin(_bobPhase), breath = Breath * MathF.Sin((float)_time * 1.7f);
            float turnX = Math.Clamp(MathF.IEEERemainder(_player.Yaw - _lagYaw, MathF.Tau) * LagReach, -LagMost, LagMost); // (turning left, what is held is left behind to the right)
            float turnY = Math.Clamp((_lagPitch - _player.Pitch) * LagReach, -LagMost, LagMost);
            // A change: what was held goes down out of sight in the first half, what is taken comes up in the second.
            float stow = (float)(_time - _stowSince) / StowSeconds, down = 0f;
            if (stow is >= 0f and < 1f)
            {
                float t = Math.Clamp(1f - MathF.Abs(stow - 0.5f) * 2f, 0f, 1f);
                down = StowDrop * t * t * (3f - 2f * t);
            }
            return new Vector3(BobSide * s * _bobWeight + turnX, -BobUp * MathF.Abs(s) * _bobWeight + breath + turnY - down, 0f);
        }
    }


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
        var look = Vector3.Normalize(_player.VisualPosition + new Vector3(0, 0.55f, 0) - eye);
        if (_aiming > 0f)
        {
            Vector3 flat = Vector3.Normalize(CameraLook with { Y = 0f });
            Vector3 aim = _player.VisualPosition + new Vector3(0f, AimHeight, 0f) + flat * AimAhead;
            look = Vector3.Normalize(Vector3.Lerp(look, Vector3.Normalize(aim - eye), AimingEased));
            // The middle of the screen (the cross, and the blow along it) never on the character:
            // never under the line from the eye over its head, however high the player looks.
            Vector3 overHead = Vector3.Normalize(_player.VisualPosition + new Vector3(0f, AimClearHead, 0f) - eye);
            float least = MathF.Asin(Math.Clamp(overHead.Y, -1f, 1f)) + AimClearAngle * AimingEased;
            float rise = MathF.Asin(Math.Clamp(look.Y, -1f, 1f));
            if (rise < least)
            {
                var level = Vector3.Normalize(look with { Y = 0f });
                look = level * MathF.Cos(least) + new Vector3(0f, MathF.Sin(least), 0f);
            }
        }
        if (CameraPitch > CameraPitchStop)
        {
            float tilt = MathF.Min(MathF.Asin(Math.Clamp(look.Y, -1f, 1f)) + CameraPitch - CameraPitchStop, 1.5f);
            float yaw = MathF.Atan2(look.Z, look.X);
            look = new Vector3(MathF.Cos(tilt) * MathF.Cos(yaw), MathF.Sin(tilt), MathF.Cos(tilt) * MathF.Sin(yaw));
        }
        // Under cover the view glides to the eyes and looks the way the player does.
        if (_firstView > 0f) look = Vector3.Normalize(Vector3.Lerp(look, _player.LookDirection, FirstViewEased));
        return look;
    }

    private const float GroundSmoothClear = 0.85f;
    private const float CameraLift = 1.2f; // how far the camera rises over ground behind the cat
    private const float MinCameraZoom = 0.65f, MaxCameraZoom = 3f; // (about 1.4 m to 6.6 m behind)
    private const float CameraZoomStep = 0.12f; // per notch of the wheel

    /// <summary>The point of the character the camera behind it aims at (the middle of the screen).</summary>
    private Vector3 CameraTarget => _player.VisualPosition + new Vector3(0f, 0.55f, 0f);

    private Vector3 CatCameraEye()
    {
        Vector3 target = CameraTarget;
        Vector3 wanted = target + (-CameraLook * 2.2f + new Vector3(0f, 1.5f, 0f)) * _cameraZoom;
        // Start a little way out and above: an eye left on the target itself has no direction to
        // look in (the frame came out black with a step right behind the cat).
        Vector3 last = target - CameraLook * 0.3f + new Vector3(0f, 0.35f, 0f);
        int samples = (int)MathF.Ceiling(12f * MathF.Max(_cameraZoom, 1f)); // (as close together when far)
        for (int i = 1; i <= samples; i++)
        {
            Vector3 point = Vector3.Lerp(target, wanted, i / (float)samples);
            // Low ground in the way (a step, a bank) lifts the camera over it; only a wall stops it.
            float clear = _ground.Height(point.X, point.Z, point.Y + 0.1f, 0f) + 0.25f;
            if (clear - point.Y > CameraLift) break;
            // The camera must not feel the steps of the ground: it keeps over the smooth surface the
            // tiles are cut from (GroundSmoothClear above it clears their half-metre steps, and the
            // thick of the grass), which has no edges to jump at; the stepped ground itself counts
            // only where it still stands higher (a steep bank, blocks).
            point.Y = MathF.Max(point.Y, MathF.Max(clear, _terrainField.SmoothHeight(point.X, point.Z) + GroundSmoothClear));
            if (_ground.Solid(point)) break;
            last = point;
        }
        return last;
    }

    // Ctrl+S: the frame being drawn is saved as a PNG once finished (everything seen, the interface
    // too), compressed and written on the thread pool so the game does not stop.
    private bool _shotWanted;
    private int _shotFrame;
    private Task _shotWriting = Task.CompletedTask;
    private double _shotClock; // runs in the menu too (the game's clock stops there), so ALONE_SHOT can show it

    private void SaveScreenshot(int width, int height)
    {
        if (_shotWanted)
        {
            _shotWanted = false;
            var pixels = Screenshot.Capture(_gl, width, height);
            string folder = Screenshot.Folder, file = Path.Combine(folder, $"Alone {DateTime.Now:yyyy-MM-dd HH.mm.ss}.png");
            Task.Run(() =>
            {
                try
                {
                    Directory.CreateDirectory(folder);
                    Screenshot.Write(pixels, width, height, file);
                }
                catch (Exception e) { Console.Error.WriteLine($"Screenshot non salvato: {e.Message}"); }
            });
            Toast("Screenshot salvato", new Vector4(0.8f, 1f, 0.9f, 1f));
            if (LogHud) Console.WriteLine($"Screenshot: {file}");
        }
        if (Screenshot.Path is { } shot && _shotClock > Screenshot.At + _shotFrame * Screenshot.Step)
        {
            // A sequence has at most one PNG encoder in flight, so verification does not stall
            // movement or build up an unbounded queue of full-resolution frame buffers.
            if (!_shotWriting.IsCompleted) return;
            _shotWriting.GetAwaiter().GetResult();
            if (_shotFrame >= Screenshot.Frames) { _window.Close(); return; }
            string file = Screenshot.Frames == 1 ? shot : Path.Combine(Path.GetDirectoryName(shot) ?? "",
                $"{Path.GetFileNameWithoutExtension(shot)}-{_shotFrame:000}{Path.GetExtension(shot)}");
            if (Screenshot.Frames == 1)
            {
                Screenshot.Save(_gl, width, height, file);
                _window.Close();
            }
            else
            {
                var pixels = Screenshot.Capture(_gl, width, height);
                _shotWriting = Task.Run(() => Screenshot.Write(pixels, width, height, file));
                if (LogHud) Console.WriteLine($"Fotogramma {_shotFrame:000} t={_time.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)}");
                _shotFrame++;
            }
        }
    }


    // See-through glass is blended (premultiplied) over what is behind it without writing depth,
    // each thing twice: its far side (front faces culled), then its near side.
    private void BeginGlass()
    {
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(false);
        _gl.CullFace(TriangleFace.Front);
    }

    private void GlassBackFacesDone() => _gl.CullFace(TriangleFace.Back);

    private void EndGlass()
    {
        _gl.CullFace(TriangleFace.Back);
        _gl.DepthMask(true);
        _gl.Disable(EnableCap.Blend);
    }

    /// <summary>The lantern in the hand, then the nearest point lights (of the flowers born of light, the crystal and glowstone blocks), into the uniform arrays.</summary>
    private int CollectLights(Vector3 eye)
    {
        _lightCandidates.Clear();
        _treeField.FlowerLights(eye, _lightCandidates);
        _blocks.Lights(eye, 64f, _lightCandidates);
        _lightCandidates.Sort((a, b) => Vector3.DistanceSquared(a.Position, eye).CompareTo(Vector3.DistanceSquared(b.Position, eye)));
        if (LanternLit() is { } lantern) _lightCandidates.Insert(0, lantern);
        int count = Math.Min(_lightCandidates.Count, _pointPos.Length);
        for (int i = 0; i < count; i++)
            (_pointPos[i], _pointColor[i], _pointRadius[i]) = (_lightCandidates[i].Position, _lightCandidates[i].Color, _lightCandidates[i].Radius);
        return count;
    }

    /// <summary>Binds a world shader and sets everything it needs for this frame.</summary>
    private void SetWorldUniforms(Shader shader, Matrix4x4 viewProjection, Vector3 eye, in Atmosphere atmosphere, float time)
    {
        const float fogEnd = TerrainRenderer.ViewDistance;
        shader.Use();
        SkyRenderer.SetUniforms(shader, atmosphere, time, (float)_dayCycle.Elapsed);
        shader.Set("uViewProj", viewProjection);
        shader.Set("uCameraPos", eye);
        // The ground map: the terrain's materials, and the snowy lands for every shader's snow.
        shader.Set("uGroundMap", GroundMap.Unit);
        shader.Set("uGroundMapOrigin", float.IsNaN(_groundMap.Origin.X) ? new Vector2(1e9f) : _groundMap.Origin);
        shader.Set("uGroundMapExtent", GroundMap.Extent);
        shader.Set("uAmbient", atmosphere.Ambient);
        shader.Set("uFlash", new Vector3(0.7f, 0.75f, 1f) * _weather.Lightning * 0.9f); // lightning lights the world (outdoors)
        _indoor.SetUniforms(shader);
        shader.Set("uUnderwater", eye.Y < TerrainField.WaterLevel ? 1f : 0f);
        shader.Set("uWaterLevel", TerrainField.WaterLevel);
        // The sea floor (for the terrain's light from the submerged rocks; the water and the lotus read it too).
        shader.Set("uSeaFloor", SeaFloorMap.Unit);
        shader.Set("uSeaFloorOrigin", float.IsNaN(_seaFloor.Origin.X) ? new Vector2(1e9f) : _seaFloor.Origin);
        shader.Set("uLightColor", atmosphere.LightColor * (1f - 0.45f * MathF.Max(_weather.Rain, 0.8f * _weather.Snow))); // rain and snow veil the sun
        shader.Set("uLightDir", atmosphere.LightDirection);
        shader.Set("uFogStart", fogEnd * 0.75f); // only the last stretch, to hide the world's edge
        shader.Set("uFogEnd", fogEnd);
        // The far veil: from 300 m the land melts toward the sky's colour, 85% at the end of the view
        // (far spires turn to pale silhouettes, and the world's edge softens).
        shader.Set("uVeil", 0.85f);
        shader.Set("uVeilStart", 300f);
        shader.Set("uMistDensity", float.Lerp(0.0012f, 0.0025f, atmosphere.Haze) * (1f + 2.5f * MathF.Max(_weather.Rain, _weather.Snow) + 6f * _weather.Blizzard + _weather.Storm)); // more at dawn, dusk, in rain and snow
        shader.Set("uShadowMap", 0);
        shader.Set("uShadowTexel", 1f / ShadowMap.Size);
        shader.Set("uShadowBias", ShadowMap.DepthBias);
        shader.Set("uLightViewProj", _shadowMap.LightViewProjection);
        shader.Set("uPointCount", _lightCount);
        shader.Set("uPointPos", _pointPos.AsSpan(0, _lightCount));
        shader.Set("uPointColor", _pointColor.AsSpan(0, _lightCount));
        shader.Set("uPointRadius", _pointRadius.AsSpan(0, _lightCount));
    }
}
