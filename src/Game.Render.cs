using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using Shader = Alone.Rendering.Shader;

namespace Alone;

// Drawing a frame: the passes in order, the held item, the glass, the lights and the shaders' uniforms.
public sealed partial class Game
{
    private static readonly bool CheckGroundMap = Environment.GetEnvironmentVariable("ALONE_CHECK") == "groundmap";
    private const float GroundMapTolerance = 0.025f;
    private const float FlickSeconds = 0.35f, BalkSeconds = 0.22f; // the jar's flick when seeds are thrown, or cannot be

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

        var eye = CatCameraEye();
        var look = Vector3.Normalize(_player.Position + new Vector3(0, 0.55f, 0) - eye);
        var view = Matrix4x4.CreateLookAt(eye, eye + look, Vector3.UnitY);
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView, (float)size.X / size.Y, NearPlane, FarPlane);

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
            _cat.DrawShadow(_shadowMap.LightViewProjection, _player.Position, _catHeading);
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
        if (On("trees")) _trees.Draw(look, FieldOfView, (float)size.X / size.Y, floating: f => _treeShader.Set("uFloat", f ? 1f : 0f));

        // Grass blades are seen from both sides.
        _profiler.Section("erba");
        SetWorldUniforms(_grassShader, view * projection, eye, atmosphere, time);
        _grassShader.Set("uGrassRadius", GrassRenderer.Radius);
        _gl.Disable(EnableCap.CullFace);
        if (On("grass")) _grass.Draw(eye, view * projection, _grassShader, _player.Position, _chickens.All);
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
        _cat.Draw(_objectShader, _player.Position, _catHeading);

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
        _fruits.Collect(_treeField, eye, _cubeList, time);
        _walkers.Collect(_cubeList, time);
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
        float pointScale = _post.SceneHeight / (2f * MathF.Tan(FieldOfView / 2));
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

    private Vector3 CatCameraEye()
    {
        Vector3 target = _player.Position + new Vector3(0f, 0.55f, 0f);
        Vector3 wanted = target - _player.LookDirection * 2.7f + new Vector3(0f, 1.8f, 0f);
        Vector3 last = target;
        for (int i = 1; i <= 12; i++)
        {
            Vector3 point = Vector3.Lerp(target, wanted, i / 12f);
            if (point.Y < _ground.Height(point.X, point.Z, point.Y + 0.1f, 0f) + 0.25f || _ground.Solid(point)) break;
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

    /// <summary>
    /// The material in hand, low on the right of the view, swaying as the player walks and chopping
    /// while gathering. Drawn big, so the block fills the corner where a hand would be.
    /// </summary>
    // Switching what is in hand, the item held sinks out of the view below (SwapOutSeconds), as if
    // put back in a pocket, and the new one rises from there (SwapInSeconds), overshooting its place a
    // little. _swapOut goes 0 (in place) .. 1 (out of view); _shownItem is the one drawn meanwhile.
    private const float SwapOutSeconds = 0.14f, SwapInSeconds = 0.26f, SwapDrop = 0.6f;
    private Resource? _shownItem;
    private int _shownCount; // how much of it there is (a jar of seeds shows how full it is)
    private float _swapOut = 1f;
    private bool _swapComing;

    private double _ateSeen = double.NegativeInfinity;

    private void UpdateHeldSwap(float dt)
    {
        // A fruit just finished is gone at the mouth: the next one (if any) rises from below.
        if (_hands.AteAt != _ateSeen)
        {
            _ateSeen = _hands.AteAt;
            _swapOut = 1f;
        }
        if (Held != _shownItem && _shownItem is not null)
        {
            _swapComing = false;
            _swapOut = MathF.Min(1f, _swapOut + dt / SwapOutSeconds);
            if (_swapOut < 1f) return;
        }
        if (Held != _shownItem)
        {
            _shownItem = Held;
            _swapOut = 1f;
        }
        if (_shownItem is null) return;
        _shownCount = _inventory[_slot]?.Count ?? 0;
        _swapComing = _swapOut > 0f;
        _swapOut = MathF.Max(0f, _swapOut - dt / SwapInSeconds);
    }

    private void DrawHeldItem(Matrix4x4 view, float time)
    {
        if (_shownItem is not { } resource) return;
        // Going out it speeds up as it sinks; coming in it slows down, rising a touch past its place (ease out back).
        float swap;
        if (_swapComing)
        {
            float t = 1f - _swapOut - 1f;
            swap = -(2.2f * t * t * t + 1.2f * t * t); // 1 - easeOutBack(1 - _swapOut)
        }
        else swap = _swapOut * _swapOut;
        Matrix4x4.Invert(view, out var cameraToWorld);
        float bobX = MathF.Cos(_bobPhase) * 0.012f, bobY = -MathF.Abs(MathF.Sin(_bobPhase)) * 0.018f;
        float chop = _hands.Hitting ? 0.5f + 0.5f * MathF.Sin(time * 14f) : 0f;
        // The seed jar is big and low, its bottom out of the view (so no hand is missed).
        bool jar = resource.IsSeeds();
        float lift = jar ? 0.06f : 0f;
        // Throwing seeds, the jar flicks forward and up, tipping its mouth toward the ground aimed at,
        // and swings back.
        float since = (float)(_time - _hands.ThrownAt) / FlickSeconds;
        float flick = jar && since is >= 0f and < 1f ? MathF.Sin(MathF.PI * since) * (1f - 0.3f * since) : 0f;
        // Where nothing can be sown (grass there already), the flick is cut short: a small start, and back.
        float balked = (float)(_time - _hands.BalkedAt) / BalkSeconds;
        if ((jar || resource == Resource.Fruit) && balked is >= 0f and < 1f) flick = MathF.Max(flick, 0.28f * MathF.Sin(MathF.PI * MathF.Sqrt(balked)));
        var local = Matrix4x4.CreateScale(jar ? 0.6f : 0.34f) * Matrix4x4.CreateRotationY(-0.55f)
                    * Matrix4x4.CreateRotationX(0.2f + chop * 0.5f - flick * 0.75f + swap * 0.5f) * Matrix4x4.CreateRotationZ(flick * 0.2f - swap * 0.35f)
                    * Matrix4x4.CreateTranslation(0.42f + bobX - flick * 0.04f + swap * 0.08f, -0.38f + lift + bobY - chop * 0.05f + flick * 0.07f - swap * SwapDrop,
                        -0.72f - chop * 0.06f - flick * 0.12f);
        if (resource == Resource.Fruit && _hands.EatProgress is { } eating)
        {
            // Eaten: raised in front of the mouth, pushed up at it at each bite (a quick dip between,
            // chewing), turned a little so each bite takes another side, smaller after each; the last
            // mouthful comes at the head, growing, and passes out of sight behind the view.
            static float Smooth(float t) { t = Math.Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }
            float raise = Smooth(eating / 0.2f), bite = 0f, bitten = 0f;
            for (int i = 0; i < Interaction.Bites; i++)
            {
                float d = (eating - Interaction.BiteAt(i)) / 0.05f;
                bite += MathF.Exp(-d * d);
                bitten += Smooth((eating - Interaction.BiteAt(i)) / 0.04f);
            }
            float chew = raise * 0.012f * MathF.Sin(time * 22f) * (1f - MathF.Min(bite, 1f));
            float gulp = Math.Clamp((eating - 0.84f) / 0.16f, 0f, 1f);
            gulp *= gulp; // (speeding up as it comes)
            float left = (1f - 0.16f * bitten) * (1f + 0.5f * gulp);
            var mouth = Matrix4x4.CreateScale(0.22f * left) * Matrix4x4.CreateRotationY(-0.55f + 2.2f * eating + 0.5f * bitten)
                        * Matrix4x4.CreateRotationX(0.25f - bite * 0.5f)
                        * Matrix4x4.CreateTranslation(0.02f, -0.23f + bite * 0.06f + chew + gulp * 0.16f, -0.6f + bite * 0.1f + gulp * 0.85f);
            local = Matrix4x4.Lerp(local, mouth, raise);
        }

        // Over everything, never cut by a wall the player stands against.
        _gl.DepthMask(true);
        _gl.Clear(ClearBufferMask.DepthBufferBit);
        _objectShader.Use();
        _objectShader.Set("uSnowless", 1f);
        // A block shows the shape it will be placed in: its cube squashed into a slab, into a post,
        // or into the two boxes of a stair or a corbel (the half block on the far side, as it will stand).
        // (A wedge in four thin steps, its corner in four shrinking squares: the hand has only cubes to show.)
        float up = _shape == BlockShape.Corbel ? -1f : 1f;
        static Matrix4x4 Part(float sx, float sy, float sz, float x, float y, float z) => Matrix4x4.CreateScale(sx, sy, sz) * Matrix4x4.CreateTranslation(x, y, z);
        ReadOnlySpan<Matrix4x4> parts = !resource.IsPlaceable() ? [Matrix4x4.Identity] : _shape switch
        {
            BlockShape.Slab => [Part(1f, 0.5f, 1f, 0f, 0f, 0f)],
            BlockShape.Post => [Part(0.5f, 1f, 0.5f, 0f, 0f, 0f)],
            BlockShape.Pane => [Part(1f, 1f, 0.25f, 0f, 0f, 0f)],
            BlockShape.Beam => [Part(1f, 0.5f, 0.5f, 0f, 0f, 0f)],
            BlockShape.Stair or BlockShape.Corbel => [Part(1f, 0.5f, 1f, 0f, -0.25f * up, 0f), Part(1f, 0.5f, 0.5f, 0f, 0.25f * up, -0.25f)],
            BlockShape.Wedge => [Part(1f, 0.25f, 1f, 0f, -0.375f, 0f), Part(1f, 0.25f, 0.75f, 0f, -0.125f, -0.125f),
                Part(1f, 0.25f, 0.5f, 0f, 0.125f, -0.25f), Part(1f, 0.25f, 0.25f, 0f, 0.375f, -0.375f)],
            BlockShape.WedgeCorner => [Part(1f, 0.25f, 1f, 0f, -0.375f, 0f), Part(0.75f, 0.25f, 0.75f, 0.125f, -0.125f, -0.125f),
                Part(0.5f, 0.25f, 0.5f, 0.25f, 0.125f, -0.25f), Part(0.25f, 0.25f, 0.25f, 0.375f, 0.375f, -0.375f)],
            _ => [Matrix4x4.Identity],
        };
        void DrawParts(ReadOnlySpan<Matrix4x4> parts, bool glass)
        {
            foreach (var part in parts)
            {
                _objectShader.Set("uModel", part * local * cameraToWorld);
                _objectRenderer.DrawItem(resource, _shownCount, glass);
            }
        }
        DrawParts(parts, glass: false);
        if (!_objectRenderer.HasGlass(resource))
        {
            _objectShader.Set("uSnowless", 0f);
            return;
        }

        // Glass (the seed jar's, a glass block's panes) over the rest.
        _objectShader.Set("uGlass", 1f);
        BeginGlass();
        DrawParts(parts, glass: true);
        GlassBackFacesDone();
        DrawParts(parts, glass: true);
        EndGlass();
        _objectShader.Set("uGlass", 0f);
        _objectShader.Set("uSnowless", 0f);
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

    /// <summary>The nearest point lights (of the flowers born of light, the crystal and glowstone blocks), into the uniform arrays.</summary>
    private int CollectLights(Vector3 eye)
    {
        _lightCandidates.Clear();
        _treeField.FlowerLights(eye, _lightCandidates);
        _blocks.Lights(eye, 64f, _lightCandidates);
        _lightCandidates.Sort((a, b) => Vector3.DistanceSquared(a.Position, eye).CompareTo(Vector3.DistanceSquared(b.Position, eye)));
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
