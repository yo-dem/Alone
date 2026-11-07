using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

// Drawing a frame: the passes in order, the glass, the lights, the small waves and the shaders' uniforms.
public sealed partial class WorldScene
{
    /// <summary>
    /// What a host asks of a frame: the camera, the clock, and what it adds to the scene (all
    /// optional): the casters of its own shadows, the things it draws with the object shader (the
    /// character, what it holds), a light of its own, what it draws into the
    /// scene before the post-processing (the opening's title), who walks through the grass and the
    /// plants and what pushes the water.
    /// </summary>
    private readonly List<Vector3> _flues = new();
    private const float SmokeSeen = 400f;
    private static readonly Vector3 SmokeGrey = new(0.8f, 0.8f, 0.82f); // (lit by the ambient and the horizon's colour, not the sun's: by the sun's warm light it read brown)

    public sealed class Frame
    {
        public Vector3 Eye, Look;
        public Matrix4x4 View, Projection;
        public float FieldOfView;
        public int Width, Height;
        public double Time, DeltaTime;
        /// <summary>Whether the small waves move this frame (not in a paused menu).</summary>
        public bool Ripples = true;
        /// <summary>Where the shadow map is centred (the player).</summary>
        public Vector3 ShadowCenter;
        /// <summary>Who walks through the grass and bends the plants (far away: nobody).</summary>
        public Vector3 Walker = new(1e8f);
        public IReadOnlyList<Vector4> GrassTrail = [];
        public Vector4[] PlantPath = [];
        public float[] PlantSwing = [];
        public int PlantCount;
        public PointLight? Light;
        /// <summary>More lights of the host's (the skeletons' glow), after <see cref="Light"/> and before the world's own.</summary>
        public List<PointLight> Lights = new();
        /// <summary>One wading or swimming: where its feet are and how it moves (it pushes the water).</summary>
        public (Vector2 Feet, Vector2 Velocity)? Wake;
        public Action<Matrix4x4>? ShadowCasters;
        public Action<Shader>? Actors;
        /// <summary>A cube held through the eyes (over everything, with the view of <see cref="HandViewProjection"/>), or in the hand from behind.</summary>
        public DebrisCube? HeldCube, HandCube;
        public Matrix4x4 HandViewProjection;
        public Action? BeforePost;
        /// <summary>How opaque the black over everything is (the opening's), which the grade keeps black.</summary>
        public float Black;
        /// <summary>How far into the bow's sight the view is (0 to 1): the edges dark and blurred.</summary>
        public float Scope;
    }

    // The small waves on the water (RippleSim): every RipplerRefresh seconds the reed clumps,
    // lotus and blocks standing in the water within RippleRange (the nearest MaxRipplers) are
    // gathered; each bobs gently, sending rings out, and one wading or swimming pushes the water as
    // they go (a wake, a V when faster than the waves), and bobs a little keeping still.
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

    private static readonly bool CheckGroundMap = Environment.GetEnvironmentVariable("ALONE_CHECK") == "groundmap";
    private const float GroundMapTolerance = 0.025f;

    // The point lights sent this frame (CollectLights), as the shaders' uniform arrays.
    private readonly List<PointLight> _lightCandidates = new();
    private readonly Vector3[] _pointPos = new Vector3[TerrainShaders.MaxPointLights];
    private readonly Vector3[] _pointColor = new Vector3[TerrainShaders.MaxPointLights];
    private readonly float[] _pointRadius = new float[TerrainShaders.MaxPointLights];
    private readonly Vector3[] _pointMin = new Vector3[TerrainShaders.MaxPointLights];
    private readonly Vector3[] _pointMax = new Vector3[TerrainShaders.MaxPointLights];
    private int _lightCount;
    // The rooms kept dim this frame (CollectShelters).
    private readonly Vector3[] _shelterMin = new Vector3[TerrainShaders.MaxShelters];
    private readonly Vector3[] _shelterMax = new Vector3[TerrainShaders.MaxShelters];
    private readonly Vector3[] _shelterDoor = new Vector3[TerrainShaders.MaxShelters];
    private readonly float[] _shelterOpen = new float[TerrainShaders.MaxShelters];
    private readonly float[] _shelterChill = new float[TerrainShaders.MaxShelters];
    private int _shelterCount;
    private Vector3 _sheltersLow, _sheltersHigh;
    private readonly List<DebrisCube> _cubeList = new();

    /// <summary>Gathers what bobs in the water round <paramref name="focus"/> (every <see cref="RipplerRefresh"/> seconds).</summary>
    public void UpdateRipples(Vector3 focus, double time)
    {
        if (time - _ripplersAt < RipplerRefresh) return;
        _rippleScratch.Clear();
        TreeField.WaterRipplers(focus, RippleRange, _rippleScratch);
        // Blocks standing in the water, through its surface.
        var center = new Vector2(focus.X, focus.Z);
        foreach (var (block, _) in Blocks.All)
        {
            if (block.Bottom >= TerrainField.WaterLevel || block.Top <= TerrainField.WaterLevel) continue;
            var c = new Vector2(block.X + 0.5f, block.Z + 0.5f);
            float d = Vector2.Distance(c, center);
            if (d < RippleRange) _rippleScratch.Add((d, new Vector4(c.X, c.Y, 0.6f, (block.X * 7 + block.Z * 13) % 40)));
        }
        _rippleScratch.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        _ripplerCount = Math.Min(MaxRipplers, _rippleScratch.Count);
        for (int i = 0; i < _ripplerCount; i++) _ripplers[i] = _rippleScratch[i].Rippler;
        _ripplersAt = time;
    }

    // What pushes the water this frame (x, z, radius, push per second), for RippleSim.Step, and
    // the foam each leaves (_rippleFoam, per second).
    private int RippleSources(Frame frame)
    {
        int n = 0;
        Array.Clear(_rippleFoam);
        float t = (float)frame.Time;
        for (int i = 0; i < _ripplerCount && n < _rippleSources.Length - 2; i++)
        {
            // Each bobs at its own pace (its phase; reed clumps have it negative).
            var r = _ripplers[i];
            float phase = MathF.Abs(r.W);
            _rippleSources[n++] = new Vector4(r.X, r.Y, MathF.Max(r.Z * 0.6f, 0.15f), RingPush * MathF.Sin(t * (RingRate + phase % 2f) + phase));
        }
        if (frame.Wake is var (feet, v))
        {
            float speed = v.Length();
            _rippleSources[n++] = new Vector4(feet, WakeRadius,
                (WakePush * speed + BobPush * MathF.Max(0f, 1f - speed)) * MathF.Sin(t * StrokeRate));
            if (speed > FoamFrom)
            {
                _rippleSources[n] = new Vector4(feet - v / speed * 0.5f, FoamRadius, 0f);
                _rippleFoam[n++] = FoamRate * (speed - FoamFrom);
            }
        }
        return n;
    }

    /// <summary>
    /// The terrain's slow materials around the camera (redrawn only after moving far). With
    /// ALONE_CHECK=groundmap, instead, the GPU's ground map against its C# mirror: true when the
    /// host should quit (the exit code is 1 if they differ by more than the tolerance).
    /// </summary>
    public bool PrepareFrame(Vector3 eye)
    {
        GroundMap.Update(eye);
        TrailMap.Update(eye);
        if (!CheckGroundMap) return false;
        var (worst, compared) = GroundMap.CompareWithMirror();
        Console.WriteLine($"Mappa del suolo: {compared} texel confrontati, differenza massima {worst.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture)} (tolleranza {GroundMapTolerance})");
        Environment.ExitCode = worst <= GroundMapTolerance ? 0 : 1;
        return true;
    }

    /// <summary>
    /// The world's passes, into the HDR scene buffer and through the post-processing to the screen
    /// (the host draws its interface after, then calls <see cref="GpuProfiler.EndFrame"/>).
    /// </summary>
    public void Render(Frame frame)
    {
        var (eye, look, view, projection) = (frame.Eye, frame.Look, frame.View, frame.Projection);
        var viewProjection = view * projection;
        Profiler.Section("ombre");
        var atmosphere = DayCycle.Sample();
        float time = (float)frame.Time;
        _lightCount = CollectLights(eye, frame.Light, frame.Lights);
        CollectShelters(eye);
        foreach (var d in _drawn)
        {
            float away = Vector3.Distance(eye, d.Building.Middle);
            d.Close = away < BuildingNear || (d.Close && away < BuildingFar);
        }
        foreach (var p in _parts)
        {
            float away = Vector3.Distance(eye, p.At);
            p.Close = away < PartNear || (p.Close && away < PartFar);
        }
        void DrawBuildings(Frustum view, bool coarse = false)
        {
            foreach (var d in _drawn)
            {
                (!coarse && d.Close && d.Near is { } near ? near : d.Far).Draw(view); // (a tower of the world far until its near mesh is made)
                foreach (var door in !coarse && d.Close ? d.Doors : d.DoorsFar) door.Draw(view);
            }
            foreach (var p in _parts) (!coarse && p.Close ? p.Near : p.Far).Draw(view);
        }
        var shadowCenter = frame.ShadowCenter;
        if (On("shadow")) ShadowMap.Render(shadowCenter, atmosphere.LightDirection, time, () =>
        {
            RenderTrace.Mark("ombre: terreno");
            Terrain.DrawNear(shadowCenter, ShadowMap.Radius * 1.5f);
            RenderTrace.Mark("ombre: alberi");
            ShadowMap.SetInstanced(true);
            Trees.DrawShadowCasters();
            ShadowMap.SetInstanced(false);
            ShadowMap.SetCasterModel(Matrix4x4.Identity);
            RenderTrace.Mark("ombre: blocchi");
            BlockRenderer.Draw(new Frustum(ShadowMap.LightViewProjection));
            if (On("tower"))
            {
                // (Their shadows from the far meshes, 3 November 2026: the near ones, rounded stone by stone, are some 400 thousand points a house and
                // 1.3 million La Torre with its walls, and the shadow map cannot tell the rounding; with seven houses near they cost a quarter of the frame.)
                RenderTrace.Mark("ombre: costruzioni");
                DrawBuildings(new Frustum(ShadowMap.LightViewProjection), coarse: true);
                RenderTrace.Mark("ombre: mobili");
                foreach (var d in _drawn) if (d.Close) d.Furniture?.Draw();
            }
            RenderTrace.Mark("ombre: polli, personaggio, sassi, animali");
            ChickenRenderer.DrawShadow(ShadowMap.LightViewProjection, time); // remaining casters bind their own shaders
            frame.ShadowCasters?.Invoke(ShadowMap.LightViewProjection);
            Stones.Draw(PigModel.BeginShadow(ShadowMap.LightViewProjection), shadowCenter, ShadowMap.Radius);
            foreach (var (herds, model) in Herds)
            {
                if (herds.All.Count == 0) continue;
                var herdShadow = model.BeginShadow(ShadowMap.LightViewProjection);
                foreach (var pig in herds.All)
                    if (Vector3.DistanceSquared(pig.Position, shadowCenter) < ShadowMap.Radius * ShadowMap.Radius)
                        model.DrawAt(herdShadow, pig.Position, pig.Heading, pig.Scale, pig.Walk, pig.Run, pig.Stride, pig.Eat, pig.EatClip, pig.Tilt, pig.Hop);
            }
        });
        // Everything from here to the post-process goes into the HDR scene buffer.
        RenderTrace.Mark("inizio della scena");
        Post.BeginScene();
        _gl.Clear(ClearBufferMask.DepthBufferBit); // the sky covers every pixel
        CloudNoise.Bind(SkyRenderer.CloudNoiseUnit);
        Indoor.Bind();
        GroundMap.Bind();
        var skyView = Matrix4x4.CreateLookAt(Vector3.Zero, look, Vector3.UnitY);
        var skyViewProjection = skyView * projection;

        // Nearest and most covering first: the trees and the grass fill the depth buffer, so the
        // terrain under them is rejected before its costly shading (in a meadow that took the
        // terrain from ~1.9 to ~0.3 ms at 1080p).
        ShadowMap.Bind(0);
        Profiler.Section("alberi");
        SetWorldUniforms(TreeShader, viewProjection, eye, atmosphere, time);
        // The lotus ride the swell, read from the same sea floor map as the water.
        SeaFloor.Bind();
        TreeShader.Set("uSeaFloor", SeaFloorMap.Unit);
        TreeShader.Set("uSeaFloorOrigin", float.IsNaN(SeaFloor.Origin.X) ? new Vector2(1e9f) : SeaFloor.Origin);
        TreeShader.Set("uSeaFloorExtent", SeaFloorMap.Extent);
        TreeShader.Set("uWaterLevel", TerrainField.WaterLevel);
        TreeShader.Set("uWalker", frame.Walker);
        TreeShader.Set("uPathCount", frame.PlantCount);
        TreeShader.Set("uPath", frame.PlantPath.AsSpan(0, frame.PlantCount));
        TreeShader.Set("uPathSwing", frame.PlantSwing.AsSpan(0, frame.PlantCount));
        if (On("trees")) Trees.Draw(look, frame.FieldOfView, (float)frame.Width / frame.Height, floating: f => TreeShader.Set("uFloat", f ? 1f : 0f),
            bending: v =>
            {
                TreeShader.Set("uBend", v >= 0 ? 1f : 0f);
                // (Reeds stay down a moment and rise slowly; flowers spring up at once and sway.)
                TreeShader.Set("uSpring", v >= 0 && v != TreeModels.VariantOf(TreeModels.Decoration.Reeds) ? 1f : 0f);
            });

        // The loose stones, before the grass and the terrain for the same reason as the trees.
        SetWorldUniforms(ObjectShader, viewProjection, eye, atmosphere, time);
        ObjectShader.Set("uGlass", 0f);
        ObjectShader.Set("uSnowless", 0f);
        RenderTrace.Mark("sassi");
        if (On("stones")) Stones.Draw(ObjectShader, eye, float.PositiveInfinity);

        // Grass blades are seen from both sides.
        Profiler.Section("erba");
        SetWorldUniforms(GrassShader, viewProjection, eye, atmosphere, time);
        GrassShader.Set("uGrassRadius", GrassRenderer.Radius);
        _gl.Disable(EnableCap.CullFace);
        if (On("grass")) Grass.Draw(eye, viewProjection, GrassShader, frame.Walker, frame.GrassTrail, Chickens.All);
        _gl.Enable(EnableCap.CullFace);

        Profiler.Section("terreno");
        SetWorldUniforms(TerrainShader, viewProjection, eye, atmosphere, time);
        TerrainShader.Set("uGroundHay", GroundHayTexture.Unit);
        TerrainShader.Set("uGroundHayMetres", GroundHayTexture.Metres);
        GroundHay.Bind();
        TerrainShader.Set("uTrail", TrailMap.Unit);
        TerrainShader.Set("uTrailOrigin", TrailMap.Origin);
        TerrainShader.Set("uTrailSize", TrailMap.Size);
        TrailMap.Bind();
        if (On("terrain")) Terrain.Draw(viewProjection);
        // The footprints in the snow, on the ground just drawn.
        RenderTrace.Mark("impronte");
        if (On("footprints") && Footprints.All.Count > 0)
        {
            SetWorldUniforms(FootprintShader, viewProjection, eye, atmosphere, time);
            FootprintRenderer.Draw(FootprintShader, Footprints, eye);
        }

        Profiler.Section("creature+blocchi");
        // Butterflies, birds and fish (fish before the water, which then refracts them).
        SetWorldUniforms(CreatureShader, viewProjection, eye, atmosphere, time);
        CreatureRenderer.Draw(CreatureShader);
        // The chickens.
        SetWorldUniforms(ChickenShader, viewProjection, eye, atmosphere, time);
        ChickenShader.Set("uGlass", 0f);
        ChickenShader.Set("uSnowless", 0f);
        RenderTrace.Mark("polli");
        ChickenRenderer.Draw(ChickenShader);
        RenderTrace.Mark("animali");

        // The herds (pigs, rabbits, chicks): the same pack's models, one pose each; then what the
        // host draws (the character and what it holds), with the same lighting.
        SetWorldUniforms(ObjectShader, viewProjection, eye, atmosphere, time);
        ObjectShader.Set("uGlass", 0f);
        ObjectShader.Set("uSnowless", 0f);
        foreach (var (herds, model) in Herds)
        foreach (var pig in herds.All)
            model.DrawAt(ObjectShader, pig.Position, pig.Heading, pig.Scale, pig.Walk, pig.Run, pig.Stride, pig.Eat, pig.EatClip, pig.Tilt, pig.Hop);
        RenderTrace.Mark("personaggio e attrezzi");
        if (frame.Actors is { } actors)
        {
            ObjectShader.Use();
            actors(ObjectShader);
        }

        // What the player built (and the rock spires): crystal blocks glow steadily.
        // (The blocks with their materials' pictures; the far spires, plain, with the object shader.)
        var inView = new Frustum(viewProjection);
        SetWorldUniforms(BlockShader, viewProjection, eye, atmosphere, time);
        BlockAtlas.Bind();
        BlockShader.Set("uBlockAtlas", BlockAtlas.Unit);
        RenderTrace.Mark("blocchi");
        BlockRenderer.Draw(inView);
        // The buildings, with their own pictures (StructureRenderer.Unit) through the same shader.
        if (On("tower") && _pictures is not null)
        {
            _pictures.Bind();
            BlockShader.Set("uBlockAtlas", StructureRenderer.Unit);
            BlockShader.Set("uRelief", StructureRenderer.Relief);
            // (Both sides: the rounded and bent edges of stones part by millimetres, and faces inside the walling are left out; through such a
            // crack the sky showed, right through the wall, 31 October 2026: "buchi". Seen from behind a face stops the view, dark.)
            _gl.Disable(EnableCap.CullFace);
            RenderTrace.Mark("costruzioni", !RenderTrace.Enabled ? "" : $"({_drawn.Count(d => d.Close)} vicine, {_lightCount} luci)");
            DrawBuildings(inView);
            RenderTrace.Mark("mobili");
            _gl.Enable(EnableCap.CullFace);
            // (Their furniture, KayKit's, with its own pictures: PropRenderer.)
            BlockShader.Set("uBlockAtlas", PropRenderer.Unit);
            foreach (var d in _drawn)
                if (d.Close && d.Furniture is { } furniture) { furniture.Bind(); furniture.Draw(); }
            BlockShader.Set("uBlockAtlas", BlockAtlas.Unit);
            BlockShader.Set("uRelief", 0f);
        }
        SetWorldUniforms(ObjectShader, viewProjection, eye, atmosphere, time);
        ObjectShader.Set("uModel", Matrix4x4.Identity);

        // Chips, the fruit, what was thrown out of the bag and the walkers (the object fragment shader, with the cube vertex shader).
        _cubeList.Clear();
        Debris.Collect(_cubeList, time);
        Fruits.Collect(TreeField, TerrainField, eye, _cubeList, time);
        Dropped.Collect(_cubeList, time);
        Walkers.Collect(_cubeList, time);
        if (frame.HandCube is { } handCube) _cubeList.Add(handCube);
        if (frame.HeldCube is { } heldCube)
        {
            CubeShader.Use();
            SetWorldUniforms(CubeShader, frame.HandViewProjection, eye, atmosphere, time);
            CubeShader.Set("uGlass", 0f);
            _gl.DepthRange(0.0, 0.02);
            Cubes.Draw([heldCube]);
            _gl.DepthRange(0.0, 1.0);
        }
        RenderTrace.Mark("cubetti");
        if (_cubeList.Count > 0)
        {
            SetWorldUniforms(CubeShader, viewProjection, eye, atmosphere, time);
            Cubes.Draw(_cubeList);
        }

        // A snapshot of the opaque scene: the water shows it beneath, the clouds read its depth.
        // (Taken before the sky: where the water covers the sky, it is deep enough to hide it.)
        Profiler.Section("copia");
        Post.SnapshotForWater(colorUnit: 3, depthUnit: 4);

        // The sky last, only where nothing covers it (see SkyRenderer), over the clouds ray-marched
        // at half resolution.
        Profiler.Section("nuvole");
        Matrix4x4.Invert(skyViewProjection, out var inverseSkyViewProj);
        bool underwater = eye.Y < TerrainField.WaterLevel;
        if (On("sky") && !underwater)
        {
            Sky.DrawClouds(inverseSkyViewProj, eye, (float)DayCycle.Elapsed, atmosphere, time, depthUnit: 4, Post.SceneWidth, Post.SceneHeight);
            Post.BindScene();
        }
        Profiler.Section("cielo");
        if (On("sky")) Sky.Draw(inverseSkyViewProj, eye, (float)DayCycle.Elapsed, atmosphere, time);

        // The water, over the snapshot, mirroring the sky's smooth layers from a small map.
        Profiler.Section("acqua");
        if (On("water"))
        {
            Sky.DrawLayers(atmosphere, time, (float)DayCycle.Elapsed);
            if (On("ripples") && frame.Ripples)
            {
                int sources = RippleSources(frame);
                RippleSim.Step(eye, (float)frame.DeltaTime, _rippleSources.AsSpan(0, sources), _rippleFoam.AsSpan(0, sources));
            }
            Post.BindScene();
        }
        SetWorldUniforms(WaterShader, viewProjection, eye, atmosphere, time);
        WaterShader.Set("uSkyLayers", SkyRenderer.LayersUnit);
        WaterShader.Set("uUnderColor", 3);
        WaterShader.Set("uUnderDepth", 4);
        SeaFloor.Bind();
        WaterShader.Set("uSeaFloor", SeaFloorMap.Unit);
        WaterShader.Set("uSeaFloorOrigin", float.IsNaN(SeaFloor.Origin.X) ? new Vector2(1e9f) : SeaFloor.Origin);
        WaterShader.Set("uSeaFloorExtent", SeaFloorMap.Extent);
        WaterShader.Set("uScreenSize", Post.SceneSize);
        WaterShader.Set("uNear", NearPlane);
        WaterShader.Set("uFar", FarPlane);
        WaterShader.Set("uWaterLevel", TerrainField.WaterLevel);
        WaterShader.Set("uRipples", RippleSim.Unit);
        WaterShader.Set("uRippleOrigin", RippleSim.Origin);
        if (On("water")) Water.Draw();

        // Glass: glass blocks and the glass cubes lying around.
        Profiler.Section("vetro");
        // (The object and cube shaders keep this frame's world uniforms, set for the blocks and cubes.)
        ObjectShader.Use();
        ObjectShader.Set("uGlass", 1f);
        if (_cubeList.Count > 0)
        {
            CubeShader.Use();
            CubeShader.Set("uGlass", 1f);
        }
        BeginGlass();
        for (int side = 0; side < 2; side++)
        {
            ObjectShader.Use();
            BlockRenderer.DrawGlass(new Frustum(viewProjection));
            if (_cubeList.Count > 0)
            {
                CubeShader.Use();
                Cubes.DrawGlass();
            }
            GlassBackFacesDone();
        }
        EndGlass();
        ObjectShader.Use();
        ObjectShader.Set("uGlass", 0f);
        if (_cubeList.Count > 0)
        {
            CubeShader.Use();
            CubeShader.Set("uGlass", 0f);
        }

        Profiler.Section("pulviscolo+pioggia");
        float heightAboveGround = eye.Y - Ground.Height(eye.X, eye.Z, eye.Y);
        float pointScale = Post.SceneHeight / (2f * MathF.Tan(frame.FieldOfView / 2));
        RenderTrace.Mark("pulviscolo");
        Motes.Draw(viewProjection, eye, atmosphere, time, heightAboveGround, pointScale, Indoor);
        RenderTrace.Mark("pioggia");
        if (eye.Y > TerrainField.WaterLevel) Rain.Draw(viewProjection, eye, time, Weather.Rain, Weather.Storm, atmosphere.Night, pointScale, Indoor);
        RenderTrace.Mark("neve");
        if (eye.Y > TerrainField.WaterLevel) Snow.Draw(viewProjection, eye, time, Weather.Snow, Weather.Blizzard, atmosphere.Night, pointScale, Indoor);
        // The smoke of the hearths lit, the nearest; grey lit by the sky's light, drifting with the wind (harder in a storm).
        _flues.Clear();
        foreach (var b in Buildings)
            foreach (var t in b.Torches)
                if (t.Lit && t.Flue is { } flue && Vector3.Distance(flue, eye) < SmokeSeen) _flues.Add(flue);
        _flues.Sort((a, b) => Vector3.DistanceSquared(a, eye).CompareTo(Vector3.DistanceSquared(b, eye)));
        RenderTrace.Mark("fumo", !RenderTrace.Enabled ? "" : $"({_flues.Count} camini)");
        Smoke.Draw(viewProjection, eye, time, _flues, SmokeGrey * (atmosphere.Ambient + atmosphere.Horizon * 0.5f),
            new Vector3(0.35f, 0f, 0.15f) * (1f + 2f * Weather.Storm));

        // (The opening's title goes into the scene, so the bloom gives its letters a real glow.)
        RenderTrace.Mark("titolo");
        frame.BeforePost?.Invoke();

        Profiler.Section("post");
        if (On("post")) Post.Finish(atmosphere.Night, MathF.Min(MathF.Max(Weather.Snow, Weather.SnowCover * 0.6f) + 0.2f * Weather.Blizzard, 1f), frame.Black, frame.Scope);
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

    /// <summary>The host's own light (the lantern in the hand) first, then the nearest point lights (of the flowers born of light, the crystal and glowstone blocks), into the uniform arrays.</summary>
    private Vector3 _pointsLow, _pointsHigh; // (the box round every light's reach: the shader looks at none past it)
    private int CollectLights(Vector3 eye, PointLight? first, List<PointLight> more)
    {
        _lightCandidates.Clear();
        TreeField.FlowerLights(eye, _lightCandidates);
        Blocks.Lights(eye, 64f, _lightCandidates);
        _lightCandidates.Sort((a, b) => Vector3.DistanceSquared(a.Position, eye).CompareTo(Vector3.DistanceSquared(b.Position, eye)));
        _lightCandidates.InsertRange(0, more);
        if (first is { } light) _lightCandidates.Insert(0, light);
        int count = Math.Min(_lightCandidates.Count, _pointPos.Length);
        for (int i = 0; i < count; i++)
        {
            var l = _lightCandidates[i];
            (_pointPos[i], _pointColor[i], _pointRadius[i]) = (l.Position, l.Color, l.Radius);
            (_pointMin[i], _pointMax[i]) = l.Min == l.Max ? (new Vector3(-1e7f), new Vector3(1e7f)) : (l.Min, l.Max); // (no box: everywhere)
        }
        (_pointsLow, _pointsHigh) = (new Vector3(1e7f), new Vector3(-1e7f));
        for (int i = 0; i < count; i++)
            (_pointsLow, _pointsHigh) = (Vector3.Min(_pointsLow, _pointPos[i] - new Vector3(_pointRadius[i])), Vector3.Max(_pointsHigh, _pointPos[i] + new Vector3(_pointRadius[i])));
        return count;
    }

    /// <summary>The rooms of the buildings nearest the eye, each dim inside (TerrainShaders: sheltered), into the uniform arrays.</summary>
    private void CollectShelters(Vector3 eye)
    {
        (_shelterCount, _sheltersLow, _sheltersHigh) = (0, new Vector3(1e7f), new Vector3(-1e7f));
        foreach (var b in Buildings.Where(b => b.RoomBox.Max.X > b.RoomBox.Min.X)
                     .OrderBy(b => Vector3.DistanceSquared(eye, (b.RoomBox.Min + b.RoomBox.Max) / 2f)).Take(TerrainShaders.MaxShelters))
        {
            int i = _shelterCount++;
            (_shelterMin[i], _shelterMax[i], _shelterDoor[i]) = (b.RoomBox.Min, b.RoomBox.Max, b.DoorMiddle);
            _shelterOpen[i] = b.Swing * b.Swing * (3f - 2f * b.Swing);
            _shelterChill[i] = b.Chill;
            (_sheltersLow, _sheltersHigh) = (Vector3.Min(_sheltersLow, b.RoomBox.Min), Vector3.Max(_sheltersHigh, b.RoomBox.Max));
        }
        Indoor.SetRooms(_shelterMin, _shelterMax, _shelterCount, _sheltersLow, _sheltersHigh); // (no rain, snow or motes in them)
    }

    /// <summary>Binds a world shader and sets everything it needs for this frame.</summary>
    public void SetWorldUniforms(Shader shader, Matrix4x4 viewProjection, Vector3 eye, in Atmosphere atmosphere, float time)
    {
        const float fogEnd = TerrainRenderer.ViewDistance;
        shader.Use();
        SkyRenderer.SetUniforms(shader, atmosphere, time, (float)DayCycle.Elapsed);
        shader.Set("uViewProj", viewProjection);
        shader.Set("uCameraPos", eye);
        // The ground map: the terrain's materials, and the snowy lands for every shader's snow.
        shader.Set("uGroundMap", GroundMap.Unit);
        shader.Set("uGroundMapOrigin", float.IsNaN(GroundMap.Origin.X) ? new Vector2(1e9f) : GroundMap.Origin);
        shader.Set("uGroundMapExtent", GroundMap.Extent);
        shader.Set("uAmbient", atmosphere.Ambient);
        shader.Set("uFlash", new Vector3(0.7f, 0.75f, 1f) * Weather.Lightning * 0.9f); // lightning lights the world (outdoors)
        Indoor.SetUniforms(shader);
        // The rooms where the sky's light hardly reaches (TerrainShaders: sheltered), CollectShelters.
        shader.Set("uShelterCount", _shelterCount);
        shader.Set("uSheltersLow", _sheltersLow);
        shader.Set("uSheltersHigh", _sheltersHigh);
        shader.Set("uShelterMin", _shelterMin.AsSpan(0, _shelterCount));
        shader.Set("uShelterMax", _shelterMax.AsSpan(0, _shelterCount));
        shader.Set("uShelterDoor", _shelterDoor.AsSpan(0, _shelterCount));
        shader.Set("uShelterOpen", _shelterOpen.AsSpan(0, _shelterCount));
        shader.Set("uShelterChill", _shelterChill.AsSpan(0, _shelterCount));
        shader.Set("uUnderwater", eye.Y < TerrainField.WaterLevel ? 1f : 0f);
        shader.Set("uWaterLevel", TerrainField.WaterLevel);
        // The sea floor (the water and the lotus read it).
        shader.Set("uSeaFloor", SeaFloorMap.Unit);
        shader.Set("uSeaFloorOrigin", float.IsNaN(SeaFloor.Origin.X) ? new Vector2(1e9f) : SeaFloor.Origin);
        shader.Set("uLightColor", atmosphere.LightColor * (1f - 0.45f * MathF.Max(Weather.Rain, 0.8f * Weather.Snow))); // rain and snow veil the sun
        shader.Set("uLightDir", atmosphere.LightDirection);
        shader.Set("uFogStart", fogEnd * 0.75f); // only the last stretch, to hide the world's edge
        shader.Set("uFogEnd", fogEnd);
        // The far veil: from 300 m the land melts toward the sky's colour, 85% at the end of the view
        // (far spires turn to pale silhouettes, and the world's edge softens).
        shader.Set("uVeil", 0.85f);
        shader.Set("uVeilStart", 300f);
        shader.Set("uMistDensity", float.Lerp(0.0012f, 0.0025f, atmosphere.Haze) * (1f + 2.5f * MathF.Max(Weather.Rain, Weather.Snow) + 6f * Weather.Blizzard + Weather.Storm)); // more at dawn, dusk, in rain and snow
        shader.Set("uShadowMap", 0);
        shader.Set("uShadowTexel", 1f / ShadowMap.Size);
        shader.Set("uShadowBias", ShadowMap.DepthBias);
        shader.Set("uLightViewProj", ShadowMap.LightViewProjection);
        shader.Set("uPointCount", _lightCount);
        shader.Set("uPointsLow", _pointsLow);
        shader.Set("uPointsHigh", _pointsHigh);
        shader.Set("uPointPos", _pointPos.AsSpan(0, _lightCount));
        shader.Set("uPointColor", _pointColor.AsSpan(0, _lightCount));
        shader.Set("uPointRadius", _pointRadius.AsSpan(0, _lightCount));
        shader.Set("uPointMin", _pointMin.AsSpan(0, _lightCount));
        shader.Set("uPointMax", _pointMax.AsSpan(0, _lightCount));
    }
}
